using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// A character's Merchant's tab sales as the Sales History shows them (S→C 0x2e1 with new = 0,
/// <see cref="InstanceAsyncTradePoe2.SoldItems"/>): the last <see cref="InstanceAsyncTradePoe2.HistoryLength"/> sales,
/// newest last. Kept by the Gateway for the character across its area visits (as <see cref="Poe2VendorStocks"/>); not
/// saved with the character (a Gateway restart starts it empty).
/// </summary>
public sealed class Poe2MerchantLedger
{
    private readonly List<InstanceAsyncTradePoe2.Sale> _sales = [];
    private readonly object _lock = new();

    public IReadOnlyList<InstanceAsyncTradePoe2.Sale> Sales { get { lock (_lock) return [.. _sales]; } }

    public void Add(InstanceAsyncTradePoe2.Sale sale)
    {
        lock (_lock)
        {
            _sales.Add(sale);
            if (_sales.Count > InstanceAsyncTradePoe2.HistoryLength) _sales.RemoveRange(0, _sales.Count - InstanceAsyncTradePoe2.HistoryLength);
        }
    }
}
