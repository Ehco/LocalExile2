using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;

// Each set_items and set_progress call has its own connection. Keep one outstanding call per session so an old
// cursor snapshot or gold balance cannot overwrite a newer one. A null stash means unchanged, [] means emptied.
internal sealed class Poe2InventorySaves(uint ticket, Func<ControlRequest, CancellationToken, Task<ControlResponse>> send,
    Action<string> failed)
{
    readonly object _gate = new();
    Task<bool> _tail = Task.FromResult(true);

    public void Save(IReadOnlyList<SavedItem> items, IReadOnlyList<SavedItem>? stash = null,
        IReadOnlyList<SavedItem>? guild = null)
    {
        var request = new ControlRequest
        {
            Op = "set_items", Ticket = ticket, Items = [.. items],
            Stash = stash is null ? null : [.. stash], GuildStash = guild is null ? null : [.. guild],
        };
        Queue(request);
    }

    // A vendor trade: the items and the gold paid or got for them in one write.
    public void SaveTrade(IReadOnlyList<SavedItem> items, SavedProgress progress) =>
        Queue(new ControlRequest { Op = "set_items", Ticket = ticket, Items = [.. items], Progress = progress });

    // Experience and gold without an item change wait in the same line: an older balance arriving after a trade would
    // undo its price, and a newer one after a lost trade would keep the price without the item.
    public void SaveProgress(uint experience, uint gold) =>
        Queue(new ControlRequest { Op = "set_progress", Ticket = ticket, Experience = experience, Gold = gold });

    void Queue(ControlRequest request)
    {
        lock (_gate) _tail = WriteAfter(_tail, request);
    }

    public Task<bool> Drain()
    {
        lock (_gate) return _tail;
    }

    // The next area's session loads the saved inventory, so the player only moves once every queued write is saved.
    // False: a write failed and the transfer never started.
    public async Task<bool> TransferOnceSaved(Func<Task> transfer)
    {
        if (!await Drain()) return false;
        await transfer();
        return true;
    }

    async Task<bool> WriteAfter(Task<bool> previous, ControlRequest request)
    {
        // A later inventory-only snapshot may depend on an earlier transfer into or out of the stash.
        // Stop this session on the first uncertain write instead of committing partial state.
        if (!await previous) return false;
        string error;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var reply = await send(request, timeout.Token);
            if (reply.Ok) return true;
            error = reply.Error ?? "no answer";
        }
        catch (Exception e) { error = e.GetType().Name; }
        failed(error);
        return false;
    }
}
