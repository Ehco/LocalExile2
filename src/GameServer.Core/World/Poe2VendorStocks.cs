namespace GameServer.Core.World;

/// <summary>
/// A character's vendor stock, by NPCShop row (PORTING-POE2.md, "Vendor stock refresh"): what each vendor rolled for
/// the character and at which level. The stock is the server's (the client only shows the inventories S→C 0xdf / 0xde
/// put in the buy window), and it belongs to the character, not to one area visit: every area is a new
/// <c>InstanceSessionPoe2</c>, and a stock kept in the session was rolled anew at each return to town, so a level up's
/// partial refresh (<see cref="Poe2Shops.Refresh"/>) was never seen. The Gateway keeps one of these per character for
/// its lifetime; a session made without one keeps its own (the stock then lasts the visit, as before).
/// <para>NPCShops' second column (build 26744644) is consistent with this: a dense index 0..30 for the shops that sell
/// rolled items (G1_weapons 0, G1_Magic 1, G2_Weapons 2 ...) and -1 for every gamble shop and the league dealers, as a
/// per-character stock slot would be. What the real server does with it is not visible in the client.</para>
/// </summary>
public sealed class Poe2VendorStocks
{
    /// <summary>One vendor's stock: the NPC type it was rolled for, the character level it was last brought to, its tabs.</summary>
    public sealed record Stock(string NpcType, int Level, IReadOnlyList<Poe2Shops.Tab> Tabs);

    /// <summary>Sales history shares the stock's character identity and Gateway lifetime. A rename preserves it,
    /// and deletion releases it together with the vendor stock.</summary>
    public Poe2MerchantLedger MerchantLedger { get; } = new();

    private readonly Dictionary<ushort, Stock> _byRow = [];
    private readonly object _lock = new();

    /// <summary>The stock kept for a NPCShop row, or null.</summary>
    public Stock? Get(ushort shopRow) { lock (_lock) return _byRow.GetValueOrDefault(shopRow); }

    public void Set(ushort shopRow, Stock stock) { lock (_lock) _byRow[shopRow] = stock; }

    /// <summary>The rows with a stock.</summary>
    public IReadOnlyCollection<ushort> Rows { get { lock (_lock) return [.. _byRow.Keys]; } }
}
