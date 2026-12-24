using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using Sale = GameServer.Core.Protocol.Instance.InstanceAsyncTradePoe2.Sale;

namespace GameServer.Core.World;

/// <summary>
/// A character's Merchant's tab sales as the Sales History shows them (S→C 0x2e1 with new = 0,
/// <see cref="InstanceAsyncTradePoe2.SoldItems"/>): the last <see cref="InstanceAsyncTradePoe2.HistoryLength"/> sales,
/// newest last. Kept by the Gateway for the character across its area visits (as <see cref="Poe2VendorStocks"/>); not
/// saved with the character (a Gateway restart starts it empty).
/// </summary>
public sealed class Poe2MerchantLedger
{
    private readonly List<Sale> _sales = [];
    private readonly object _lock = new();

    public delegate void RecordBatch(IReadOnlyList<Sale> sales, IReadOnlyList<SavedItem> items, IReadOnlyList<SavedItem> stash);
    private sealed record Pending(IReadOnlyList<Sale> Sales, IReadOnlyList<SavedItem> Items, IReadOnlyList<SavedItem> Stash, Task<bool> Saved);
    private List<Pending> _pending = [];
    private ulong _generation;
    private CancellationToken _closed;

    public IReadOnlyList<Sale> Sales
    {
        get { lock (_lock) { ConfirmWrites(); return [.. _sales]; } }
    }

    // Gateway serializes inventory writes. Observe the task for the stash removal and payout without
    // blocking the simulation. On a lost reply the next authoritative load settles the outcome.
    public RecordBatch OpenVisit(IReadOnlyList<SavedItem>? loaded, IReadOnlyList<SavedItem>? stash,
        Func<Task<bool>> latestWrite, ulong generation = 0, CancellationToken closed = default)
    {
        var visit = new List<Pending>();
        lock (_lock)
        {
            // Auth increments Session when it resolves a character. Area creation can finish in the
            // opposite order. Compare only overlapping visits since restarting Auth resets its counter.
            // Cancellation starts teardown before the final write drains, so protect that write too.
            if (generation != 0 && generation < _generation &&
                (!_closed.IsCancellationRequested || _pending.Any(p => !p.Saved.IsCompleted)))
                return static (_, _, _) => { };
            _generation = generation;
            _closed = closed;
            ConfirmWrites();
            if (_pending.Count > 0)
            {
                // A later commit implies that all earlier writes in this queue succeeded. SavedItem has
                // nested lists, so compare the persisted shape, including quantities, grid positions and mods.
                string actual = JsonSerializer.Serialize(loaded), tabs = JsonSerializer.Serialize(stash);
                int through = _pending.FindLastIndex(p => JsonSerializer.Serialize(p.Items) == actual
                    && JsonSerializer.Serialize(p.Stash) == tabs);
                for (int i = 0; i <= through; i++)
                    foreach (var sale in _pending[i].Sales) Add(sale);
            }
            _pending = visit;
        }
        return (sales, items, tabs) =>
        {
            Task<bool> saved = latestWrite();
            lock (_lock)
            {
                if (visit != _pending) return; // a newer load already superseded this connection
                visit.Add(new(sales, items, tabs, saved));
                if (saved.IsCompleted) ConfirmWrites();
                // Release acknowledged snapshots even if the seller never reopens the panel.
                else _ = saved.ContinueWith(_ => { lock (_lock) ConfirmWrites(); }, TaskScheduler.Default);
            }
        };
    }

    private void ConfirmWrites()
    {
        while (_pending.Count > 0 && _pending[0].Saved.IsCompletedSuccessfully && _pending[0].Saved.Result)
        {
            foreach (var sale in _pending[0].Sales) Add(sale);
            _pending.RemoveAt(0);
        }
    }

    public void Add(Sale sale)
    {
        lock (_lock)
        {
            _sales.Add(sale);
            if (_sales.Count > InstanceAsyncTradePoe2.HistoryLength) _sales.RemoveRange(0, _sales.Count - InstanceAsyncTradePoe2.HistoryLength);
        }
    }
}
