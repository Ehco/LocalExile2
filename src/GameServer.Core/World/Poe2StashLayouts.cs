using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The stash tab types (PORTING-POE2.md, wave 57), from data/poe2/stash-layouts.json
/// (scripts/re/poe2/stash_layouts.py): each StashType row's inventory size (columns 3 and 4), which shop item adds which
/// type (ShopItemToStashId), the slotted tabs' slots (Currency, Essence, Delirium, Ritual, Socketable (Augment), Abyss,
/// Expedition, Fragment and Breach *StashTabLayout: the cell the client shows each slot at and the item it holds) and what
/// each special tab holds (StashTabAffinities).
/// <para>A slot with an item (a BaseItemTypes Id) holds that item only; a slot without one (the Currency and Essence tabs'
/// Generic rows, the Delirium tab's map slots) holds any item the tab holds; a CraftingSlot (2 × 4, Currency and Essence)
/// holds any item at all, at its corner. The general tabs (Normal, Premium, Quad, PC-bang Premium: every affinity lists
/// them) and the Merchant's tab hold anything; a special tab only what its affinities give it.</para>
/// </summary>
public sealed class Poe2StashLayouts
{
    /// <summary>One slot of a slotted tab: its cell (<paramref name="X"/>, <paramref name="Y"/>), its layout row's Id, the
    /// item it holds (null: any item the tab holds) and its size in cells.</summary>
    public sealed record Slot(int X, int Y, string Id, string? Item, byte Width, byte Height)
    {
        /// <summary>A slot of a tab whose slots fill its first row (the Currency tab's form).</summary>
        public Slot(int index, string id, string? item, byte width, byte height) : this(index, 0, id, item, width, height) { }

        public bool Covers(uint x, uint y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
    }

    /// <summary>A StashType row: its Id and its inventory's size.</summary>
    public sealed record TabType(byte Row, string Id, byte Width, byte Height);

    public const string DefaultPath = "data/poe2/stash-layouts.json";

    /// <summary>The layout row Id of the big cell (Currency and Essence tabs): any item, at its own size.</summary>
    public const string CraftingSlot = "CraftingSlot";

    /// <summary>StashType rows.</summary>
    public const byte NormalStash = 0, PremiumStash = 1, TradeStash = 2, CurrencyStash = 3, UniqueStash = 4, MapStash = 5,
        QuadStash = 7, PCBangPremiumStash = 10, Folder = 16;

    /// <summary>The general tabs: every StashTabAffinities row lists them in ShowInStashes, so they hold any item.</summary>
    public static bool IsGeneral(byte type) => type is NormalStash or PremiumStash or QuadStash or PCBangPremiumStash;

    /// <summary>
    /// Tab types whose page the client lays out its own way, which the server does not know yet, so they take nothing:
    /// the Map (Waystone) tab lists its waystones by tier (WaystoneStashTabSubgroups; PoE1's map tab showed no item saved
    /// at a grid cell, Agents/docs/protocol/18-stash.md §7) and the Unique tab keys its slots by unique (UniqueStashLayout).
    /// </summary>
    public static bool NotLaidOut(byte type) => type is MapStash or UniqueStash;

    readonly Dictionary<byte, TabType> _types;
    readonly Dictionary<string, byte> _shop;
    readonly Dictionary<byte, IReadOnlyList<Slot>> _slots;
    readonly Dictionary<byte, Dictionary<string, Slot>> _slotByItem = [];
    readonly Dictionary<byte, IReadOnlySet<string>> _holds;

    public Poe2StashLayouts(IEnumerable<TabType> types, IEnumerable<(string Id, byte Type)> shop,
        IReadOnlyDictionary<byte, IReadOnlyList<Slot>> slots, IReadOnlyDictionary<byte, IReadOnlySet<string>>? holds = null)
    {
        _types = types.ToDictionary(t => t.Row);
        _shop = new Dictionary<string, byte>(StringComparer.Ordinal);
        foreach (var (id, type) in shop) _shop.TryAdd(id, type);
        _slots = slots.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<Slot>)[.. kv.Value.OrderBy(s => s.Y).ThenBy(s => s.X)]);
        foreach (var (type, list) in _slots)
        {
            var byItem = new Dictionary<string, Slot>(StringComparer.Ordinal);
            foreach (var s in list)
                if (s.Item is { } item) byItem.TryAdd(item, s);
            _slotByItem[type] = byItem;
        }
        _holds = holds?.ToDictionary(kv => kv.Key, kv => kv.Value) ?? [];
    }

    /// <summary>The Currency tab's slots alone, sized as StashType says (53 × 4): the form of the wave 57 tests.</summary>
    public Poe2StashLayouts(IEnumerable<Slot> currency)
        : this([new(CurrencyStash, "CurrencyStash", 53, 4)], [], new Dictionary<byte, IReadOnlyList<Slot>> { [CurrencyStash] = [.. currency] }) { }

    public static readonly Poe2StashLayouts Empty = new([], [], new Dictionary<byte, IReadOnlyList<Slot>>());

    /// <summary>The StashType row, or null for a row the data does not have.</summary>
    public TabType? Type(byte type) => _types.GetValueOrDefault(type);

    /// <summary>A tab type's inventory size: StashType columns 3 and 4 (a row without a size, or without the data, is a
    /// 12 × 12 grid, the Normal tab's).</summary>
    public (byte Width, byte Height) Size(byte type) =>
        _types.TryGetValue(type, out var t) && t.Width > 0 && t.Height > 0 ? (t.Width, t.Height) : ((byte)12, (byte)12);

    /// <summary>The StashType a shop item adds (ShopItemToStashId), or null for an item that is not a stash tab.</summary>
    public byte? ShopType(string shopId) => _shop.TryGetValue(shopId, out byte t) ? t : null;

    /// <summary>The shop's stash tab items, with their StashType.</summary>
    public IReadOnlyDictionary<string, byte> ShopTabs => _shop;

    /// <summary>The slots of a slotted tab type, top to bottom and left to right (empty for any other type).</summary>
    public IReadOnlyList<Slot> Slots(byte type) => _slots.GetValueOrDefault(type) ?? [];

    /// <summary>Whether the tab type gives item types slots of their own.</summary>
    public bool IsSlotted(byte type) => _slots.ContainsKey(type);

    /// <summary>The slot of an item type (its metadata Id) in a slotted tab type, or null.</summary>
    public Slot? SlotOf(byte type, string itemId) => _slotByItem.GetValueOrDefault(type)?.GetValueOrDefault(itemId);

    /// <summary>The slot covering cell (x, y) of a slotted tab type, or null.</summary>
    public Slot? SlotAt(byte type, uint x, uint y) => Slots(type).FirstOrDefault(s => s.Covers(x, y));

    /// <summary>The spare slots of a slotted tab type (no item of their own, not the crafting slot), in screen order.</summary>
    public IReadOnlyList<Slot> SpareSlots(byte type) => [.. Slots(type).Where(s => s.Item is null && s.Id != CraftingSlot)];

    /// <summary>Whether a tab of this type may hold an item type (its metadata Id): a general tab or the Merchant's tab
    /// anything; the Map and Unique tabs nothing (<see cref="NotLaidOut"/>); a special tab what its affinities and slots
    /// give it. Without the data every tab but those two holds anything.</summary>
    public bool Holds(byte type, string itemId)
    {
        if (NotLaidOut(type)) return false;
        if (IsGeneral(type) || type == TradeStash) return true;
        if (_holds.TryGetValue(type, out var ids)) return ids.Contains(itemId);
        return _types.Count == 0 || SlotOf(type, itemId) is not null;
    }

    // Wave 57's names, the Currency tab's.
    public IReadOnlyList<Slot> Currency => Slots(CurrencyStash);
    public Slot? CurrencySlotOf(string itemId) => SlotOf(CurrencyStash, itemId);
    public Slot? CurrencySlot(int index) => Currency.FirstOrDefault(s => s.X == index && s.Y == 0);

    /// <summary>The layouts in <paramref name="path"/>, or <see cref="Empty"/> without the file. A file of wave 57 (sizes
    /// and the Currency slots alone) still loads: it has no shop list, so no tab can be bought until it is written again.</summary>
    public static Poe2StashLayouts Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var types = new List<TabType>();
        if (root.TryGetProperty("types", out var t))
            foreach (var e in t.EnumerateArray())
                types.Add(new((byte)e.GetProperty("row").GetInt32(), e.GetProperty("id").GetString() ?? "",
                    (byte)Math.Clamp(e.GetProperty("width").GetInt32(), 0, 255), (byte)Math.Clamp(e.GetProperty("height").GetInt32(), 0, 255)));
        var shop = new List<(string, byte)>();
        if (root.TryGetProperty("shop", out var s))
            foreach (var e in s.EnumerateArray())
                shop.Add((e.GetProperty("id").GetString() ?? "", (byte)e.GetProperty("type").GetInt32()));
        var slots = new Dictionary<byte, IReadOnlyList<Slot>>();
        if (root.TryGetProperty("slots", out var sl))
            foreach (var p in sl.EnumerateObject())
                slots[byte.Parse(p.Name)] = [.. p.Value.EnumerateArray().Select(ReadSlot)];
        else if (root.TryGetProperty("currency", out var currency))   // wave 57's file
            slots[CurrencyStash] = [.. currency.EnumerateArray().Select(e => new Slot(e.GetProperty("slot").GetInt32(),
                e.GetProperty("id").GetString() ?? "", ItemOf(e), (byte)e.GetProperty("width").GetInt32(), (byte)e.GetProperty("height").GetInt32()))];
        var holds = new Dictionary<byte, IReadOnlySet<string>>();
        if (root.TryGetProperty("holds", out var h))
            foreach (var p in h.EnumerateObject())
                holds[byte.Parse(p.Name)] = new HashSet<string>(p.Value.EnumerateArray().Select(e => e.GetString() ?? ""), StringComparer.Ordinal);
        return new(types, shop, slots, holds);
    }

    static Slot ReadSlot(JsonElement e) =>
        new(e.GetProperty("x").GetInt32(), e.GetProperty("y").GetInt32(), e.GetProperty("id").GetString() ?? "", ItemOf(e),
            (byte)e.GetProperty("width").GetInt32(), (byte)e.GetProperty("height").GetInt32());

    static string? ItemOf(JsonElement e) =>
        e.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;
}
