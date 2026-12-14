using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Gateway.Tests;

public class Poe2InventorySavesTests
{
    [Fact]
    public async Task An_older_cursor_save_must_finish_before_a_stash_deposit_or_transfer()
    {
        var first = new TaskCompletionSource<ControlResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new List<ControlRequest>();
        var writes = new Poe2InventorySaves(23, (request, _) =>
        {
            calls.Add(request);
            return calls.Count == 1 ? first.Task : Task.FromResult(new ControlResponse { Ok = true });
        }, Assert.Fail);
        var item = new SavedItem(1, 0, 0, 123, 4);
        writes.Save([item]);
        var stash = new List<SavedItem> { item with { InventoryId = 0x800 } };
        writes.Save([], stash);
        stash.Clear();
        writes.Save([], [], [item]);
        var drained = writes.Drain();
        Assert.False(drained.IsCompleted);
        Assert.Null(Assert.Single(calls).Stash);
        first.SetResult(new() { Ok = true });
        Assert.True(await drained);
        Assert.Equal(3, calls.Count);
        Assert.Equal(23u, calls[1].Ticket);
        Assert.Empty(calls[1].Items!);
        Assert.Equal(4, Assert.Single(calls[1].Stash!).Stack);
        Assert.Empty(calls[2].Stash!);
        Assert.Equal(item, Assert.Single(calls[2].GuildStash!));
    }

    [Fact]
    public async Task A_failed_stash_write_stops_dependent_inventory_writes()
    {
        int count = 0;
        var errors = new List<string>();
        var writes = new Poe2InventorySaves(1, (_, _) =>
        {
            count++;
            return Task.FromResult(new ControlResponse { Ok = false, Error = "rejected" });
        }, errors.Add);
        writes.Save([], []);
        writes.Save([]);
        Assert.False(await writes.Drain());
        Assert.Equal(1, count);
        Assert.Equal("rejected", Assert.Single(errors));
    }
}
