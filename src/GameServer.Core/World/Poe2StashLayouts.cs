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

    /// <summary>The InventoryType of a tab whose StashType row names none (Normal, Premium, Quad ...).</summary>
    public const byte GeneralInventory = 17;

    /// <summary>A StashType row: its Id, its inventory's size and its InventoryType (column 5: Currency 18, Unique 24, Map
    /// 23, Fragment 22 ...; the general tabs name none and get <see cref="GeneralInventory"/>).</summary>
    public sealed record TabType(byte Row, string Id, byte Width, byte Height, byte Inventory = GeneralInventory);

    /// <summary>A group of sub-stash pages of a tab (<see cref="SubStashPages"/> each): its key's low nibble and its number
    /// (<see cref="GroupKey"/>), and the item types it takes, or every unique of the tab's groups of the same kind.</summary>
    public sealed record SubGroup(byte Kind, byte Group, string Name, IReadOnlySet<string> Items, bool Unique = false);

    public const string DefaultPath = "data/poe2/stash-layouts.json";

    /// <summary>The layout row Id of the big cell (Currency and Essence tabs): any item, at its own size.</summary>
    public const string CraftingSlot = "CraftingSlot";

    /// <summary>StashType rows.</summary>
    public const byte NormalStash = 0, PremiumStash = 1, TradeStash = 2, CurrencyStash = 3, UniqueStash = 4, MapStash = 5,
        QuadStash = 7, FragmentStash = 9, PCBangPremiumStash = 10, Folder = 16, BreachStash = 22, RelicStash = 24;

    /// <summary>The special tabs an account can be given (<see cref="GivenTabs"/>), in the order they are listed. Without the ones the client
    /// marks unsupported (StashAvailabilities `_1` = 1: Divination Card, Delve, Blight, Ultimatum), the PC-bang ones, and
    /// the general and Merchant's tabs.</summary>
    public static readonly IReadOnlyList<byte> SpecialTabs =
        [CurrencyStash, 8 /* Essence */, 18 /* Gem */, 19 /* Augment */, FragmentStash, MapStash, UniqueStash, 17 /* Flask */,
            BreachStash, 15 /* Delirium */, 21 /* Ritual */, 20 /* Expedition */, 23 /* Abyss */, RelicStash];

    static readonly IReadOnlyDictionary<string, byte> SpecialTabNames = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
    {
        ["Currency"] = CurrencyStash, ["Essence"] = 8, ["Gem"] = 18, ["Augment"] = 19, ["Fragment"] = FragmentStash,
        ["Map"] = MapStash, ["Unique"] = UniqueStash, ["Flask"] = 17, ["Breach"] = BreachStash, ["Delirium"] = 15,
        ["Ritual"] = 21, ["Expedition"] = 20, ["Abyss"] = 23, ["Relic"] = RelicStash,
    };

    /// <summary>Reads Game_POE2_ALL_STASH_TABS: "1" every one of <see cref="SpecialTabs"/>, a list of their names
    /// ("Currency,Essence") those, nothing or "0" none. Names that are no special tab come back in
    /// <paramref name="unknown"/>.</summary>
    public static IReadOnlyList<byte> ParseGivenTabs(string? text, out IReadOnlyList<string> unknown)
    {
        unknown = [];
        if (text?.Trim() is not { Length: > 0 } list || list == "0") return [];
        if (list == "1") return SpecialTabs;
        var names = list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        unknown = [.. names.Where(n => !SpecialTabNames.ContainsKey(n))];
        var chosen = names.Where(SpecialTabNames.ContainsKey).Select(n => SpecialTabNames[n]).ToHashSet();
        return [.. SpecialTabs.Where(chosen.Contains)];
    }

    /// <summary>The general tabs: every StashTabAffinities row lists them in ShowInStashes, so they hold any item.</summary>
    public static bool IsGeneral(byte type) => type is NormalStash or PremiumStash or QuadStash or PCBangPremiumStash;

    /// <summary>
    /// Tab types whose items live in sub-stashes, not in the tab's own inventory (PORTING-POE2.md, "Special stash tabs:
    /// sub-stashes"): the Map tab (a sub-stash per tier and page) and the Unique tab (one per category). The tab's own
    /// inventory takes nothing; <see cref="SubStashKeys"/> lists the sub-stashes.
    /// </summary>
    public static bool NotLaidOut(byte type) => type is MapStash or UniqueStash;

    /// <summary>The pages each Map tab tier has: the map page's init (0x140cfc110) creates, for each tier panel, six page
    /// entries (index 0 … 5, labelled index + 1 by 0x140255c60) and looks a sub-stash record up by (tier, page).</summary>
    public const int MapPages = 6;

    /// <summary>The pages of every other sub-stash group (0x142b6eef0 on 1.0.1: 0 ... 5), and a page's size (0x142b6ed00: any
    /// key with a kind in a Fragment, Breach or Relic tab; the tab's own size otherwise).</summary>
    public const int SubStashPages = 6;
    public const byte SubStashPageWidth = 12, SubStashPageHeight = 8;

    /// <summary>A Fragment, Breach or Relic tab sub-stash key (0x142b6e220 on 1.0.1 makes an item's): the kind in the low
    /// nibble, the group above it, the page in the top byte (0xff there, an item's own key, is any page).</summary>
    public static ulong GroupKey(byte kind, byte group, int page) => (ulong)(uint)(kind & 0xf) | (ulong)group << 4 | (ulong)(byte)page << 56;

    /// <summary>A Map tab tier (WaystoneStashTabSubgroups: Tier, Text, ItemClass Id).</summary>
    public sealed record MapTier(int Tier, string Text, string? ItemClass);

    /// <summary>A Unique tab category (UniqueStashTypes: its row, Id, Name, a unique's Width × Height, IsDisabled).</summary>
    public sealed record UniqueType(int Row, string Id, string Name, byte Width, byte Height, bool Disabled);

    /// <summary>A unique's cell in its category (UniqueStashLayout: its Words HASH32, its ItemVisualIdentity HASH16, the
    /// category row, x `_3`, y `_4`, the size, IsAlternateArt).</summary>
    public sealed record UniqueSlot(uint Word, ushort? Visual, int Type, byte X, byte Y, byte Width, byte Height, bool Alternate);

    /// <summary>
    /// A Map tab sub-stash key, as the record's u64 (+0x00, tab record flag 0x20) carries it: the tier in the low byte and
    /// the page above it. The map page's +0x420 (0x140cfaf70) splits a record's key so (<c>movzx edx, al</c>; <c>shr r8, 8</c>)
    /// and looks the page up in its (tier → page) table (0x140cfce90).
    /// </summary>
    public static ulong MapKey(int tier, int page) => (byte)tier | (ulong)(uint)page << 8;

    /// <summary>A Unique tab sub-stash key: the UniqueStashTypes row + 1 (the unique page's +0x420, 0x140cf5510, takes the
    /// key − 1 as the row of 0x35-byte UniqueStashTypes rows and skips an IsDisabled one, byte +0x34).</summary>
    public static ulong UniqueKey(int row) => (ulong)row + 1;

    readonly Dictionary<byte, TabType> _types;
    readonly Dictionary<string, byte> _shop;
    readonly Dictionary<byte, IReadOnlyList<Slot>> _slots;
    readonly Dictionary<byte, Dictionary<string, Slot>> _slotByItem = [];
    readonly Dictionary<byte, IReadOnlySet<string>> _holds;
    readonly Dictionary<string, int> _tabStacks = new(StringComparer.Ordinal);
    readonly List<MapTier> _mapTiers = [];
    readonly Dictionary<string, int> _waystones = new(StringComparer.Ordinal);
    readonly List<UniqueType> _uniqueTypes = [];
    readonly Dictionary<uint, List<UniqueSlot>> _uniqueSlots = [];
    readonly Dictionary<byte, IReadOnlyList<SubGroup>> _subGroups = [];

    /// <summary>The special types an account gets one tab of when it enters without one (Game_POE2_ALL_STASH_TABS,
    /// <see cref="ParseGivenTabs"/>; default none).</summary>
    public IReadOnlyList<byte> GivenTabs { get; set; } = [];

    /// <summary>Whether the Map and Unique tabs get their sub-stashes (Game_POE2_STASH_SUBSTASHES, default on): off, they
    /// take nothing, as before.</summary>
    public bool SubStashesOn { get; set; } = true;

    /// <summary>Whether a slotted tab's slots stack to CurrencyTab_StackSize and stacks above an item's own size split when
    /// they leave the tab (Game_POE2_TAB_STACKS, default on): off, every stack keeps the item's own size.</summary>
    public bool TabStacksOn { get; set; } = true;

    public Poe2StashLayouts(IEnumerable<TabType> types, IEnumerable<(string Id, byte Type)> shop,
        IReadOnlyDictionary<byte, IReadOnlyList<Slot>> slots, IReadOnlyDictionary<byte, IReadOnlySet<string>>? holds = null,
        IReadOnlyDictionary<string, int>? tabStacks = null, IEnumerable<MapTier>? mapTiers = null,
        IReadOnlyDictionary<string, int>? waystones = null, IEnumerable<UniqueType>? uniqueTypes = null,
        IEnumerable<UniqueSlot>? uniqueSlots = null, IReadOnlyDictionary<byte, IReadOnlyList<SubGroup>>? subGroups = null)
        : this(types, shop, slots, holds)
    {
        foreach (var (type, groups) in subGroups ?? new Dictionary<byte, IReadOnlyList<SubGroup>>()) _subGroups[type] = groups;
        foreach (var (id, n) in tabStacks ?? new Dictionary<string, int>()) if (n > 0) _tabStacks[id] = n;
        _mapTiers.AddRange(mapTiers ?? []);
        foreach (var (id, tier) in waystones ?? new Dictionary<string, int>()) _waystones[id] = tier;
        _uniqueTypes.AddRange((uniqueTypes ?? []).OrderBy(t => t.Row));
        foreach (var s in uniqueSlots ?? [])
        {
            if (!_uniqueSlots.TryGetValue(s.Word, out var list)) _uniqueSlots[s.Word] = list = [];
            list.Add(s);
        }
    }

    public Poe2StashLayouts(IEnumerable<TabType> types, IEnumerable<(string Id, byte Type)> shop,
        IReadOnlyDictionary<byte, IReadOnlyList<Slot>> slots, IReadOnlyDictionary<byte, IReadOnlySet<string>>? holds)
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

    /// <summary>A tab type's InventoryType (the 0xdf's kind), also its sub-stashes'.</summary>
    public byte Inventory(byte type) => _types.GetValueOrDefault(type)?.Inventory ?? GeneralInventory;

    /// <summary>The size of a tab type's sub-stashes: 12 × 8 for the pages of <see cref="SubGroups"/>, else the type's own
    /// (a Map page 12 × 8, a Unique category 154 × 4).</summary>
    public (byte Width, byte Height) SubStashSize(byte type) =>
        _subGroups.ContainsKey(type) ? (SubStashPageWidth, SubStashPageHeight) : Size(type);

    /// <summary>The groups of a Fragment, Breach or Relic tab's sub-stash pages, in order; none for any other type and with
    /// <see cref="SubStashesOn"/> off.</summary>
    public IReadOnlyList<SubGroup> SubGroups(byte type) => SubStashesOn ? _subGroups.GetValueOrDefault(type) ?? [] : [];

    /// <summary>The group whose pages take an item (its metadata Id; a unique has its kind's own group), or null for one the
    /// tab keeps in its own slots or not at all.</summary>
    public SubGroup? SubGroupOf(byte type, string itemId, bool unique)
    {
        var groups = SubGroups(type);
        if (groups.FirstOrDefault(g => g.Items.Contains(itemId)) is not { } own) return null;
        return unique && groups.FirstOrDefault(g => g.Unique && g.Kind == own.Kind) is { } uniques ? uniques : own;
    }

    /// <summary>The special types an account with these tabs is given (<see cref="GivenTabs"/>): those the data has and
    /// it has no tab of, in <see cref="SpecialTabs"/> order.</summary>
    public IReadOnlyList<byte> MissingSpecialTabs(IEnumerable<byte> owned)
    {
        var has = owned.ToHashSet();
        return [.. GivenTabs.Where(t => !has.Contains(t) && _types.ContainsKey(t))];
    }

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

    /// <summary>
    /// The stack an item type (its metadata Id) keeps in a slotted tab's slot: CurrencyItems.CurrencyTab_StackSize when
    /// its row has one (build 26744644: 5000 for most currency, 50 000 for the Harvest seeds, Verisium and the Perandus
    /// coin, 10 000 for gold), else <paramref name="itemStack"/> (CurrencyItems.StackSize, item-types.json maxStack).
    /// Never below the item's own size. With <see cref="TabStacksOn"/> off, always the item's own size.
    /// </summary>
    public int TabStack(string itemId, int itemStack) =>
        TabStacksOn && _tabStacks.TryGetValue(itemId, out int n) ? Math.Max(n, itemStack) : itemStack;

    /// <summary>The Map tab's tiers (WaystoneStashTabSubgroups), in row order.</summary>
    public IReadOnlyList<MapTier> MapTiers => _mapTiers;

    /// <summary>A waystone's tier (its Maps row's Tier), or null for an item that is not a waystone of a Map tab tier.</summary>
    public int? WaystoneTier(string itemId) => _waystones.TryGetValue(itemId, out int t) ? t : null;

    /// <summary>The Unique tab's categories (UniqueStashTypes), in row order.</summary>
    public IReadOnlyList<UniqueType> UniqueTypes => _uniqueTypes;

    /// <summary>The cell of a unique in its category, found by its name word (Words HASH32) and art (ItemVisualIdentity
    /// HASH16): the row with this art, else the word's row that is not an alternate art; null for a word the Unique tab
    /// does not show.</summary>
    public UniqueSlot? UniqueSlotOf(uint word, ushort visual) =>
        _uniqueSlots.TryGetValue(word, out var list)
            ? list.FirstOrDefault(s => s.Visual == visual) ?? list.FirstOrDefault(s => !s.Alternate) ?? list[0]
            : null;

    /// <summary>
    /// The sub-stashes of a tab type, in order: their keys (the record's u64), names and a stable index (it makes the
    /// sub-stash's inventory id, so saved items find it again): a Map tab has <see cref="MapPages"/> pages per tier (index
    /// tier row × 6 + page; named "1" … "6", the page's own label, so the record renames nothing); a Unique tab one per
    /// category that is not IsDisabled (index its UniqueStashTypes row; named by the category); a Fragment, Breach or Relic
    /// tab <see cref="SubStashPages"/> per group (index group × 6 + page, named as a Map page). Other types, and with
    /// <see cref="SubStashesOn"/> off, none.
    /// </summary>
    public IReadOnlyList<(ulong Key, string Name, int Sub)> SubStashKeys(byte type) =>
        !SubStashesOn ? []
        : type == MapStash ? [.. _mapTiers.SelectMany((t, row) => Enumerable.Range(0, MapPages)
            .Select(p => (MapKey(t.Tier, p), $"{p + 1}", row * MapPages + p)))]
        : type == UniqueStash ? [.. _uniqueTypes.Where(t => !t.Disabled).Select(t => (UniqueKey(t.Row), t.Name, t.Row))]
        : [.. SubGroups(type).SelectMany((g, i) => Enumerable.Range(0, SubStashPages)
            .Select(p => (GroupKey(g.Kind, g.Group, p), $"{p + 1}", i * SubStashPages + p)))];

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
                    (byte)Math.Clamp(e.GetProperty("width").GetInt32(), 0, 255), (byte)Math.Clamp(e.GetProperty("height").GetInt32(), 0, 255),
                    e.TryGetProperty("inventory", out var inv) && inv.ValueKind == JsonValueKind.Number ? (byte)inv.GetInt32() : GeneralInventory));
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
        static Dictionary<string, int> Numbers(JsonElement root, string name)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            if (root.TryGetProperty(name, out var o))
                foreach (var p in o.EnumerateObject()) d[p.Name] = p.Value.GetInt32();
            return d;
        }
        var mapTiers = new List<MapTier>();
        if (root.TryGetProperty("mapTiers", out var mt))
            foreach (var e in mt.EnumerateArray())
                mapTiers.Add(new(e.GetProperty("tier").GetInt32(), e.GetProperty("text").GetString() ?? "",
                    e.TryGetProperty("itemClass", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null));
        var uniqueTypes = new List<UniqueType>();
        if (root.TryGetProperty("uniqueTypes", out var ut))
            foreach (var e in ut.EnumerateArray())
                uniqueTypes.Add(new(e.GetProperty("row").GetInt32(), e.GetProperty("id").GetString() ?? "", e.GetProperty("name").GetString() ?? "",
                    (byte)e.GetProperty("width").GetInt32(), (byte)e.GetProperty("height").GetInt32(), e.GetProperty("disabled").GetBoolean()));
        var uniqueSlots = new List<UniqueSlot>();
        if (root.TryGetProperty("uniqueSlots", out var us))
            foreach (var e in us.EnumerateArray())
                uniqueSlots.Add(new(e.GetProperty("word").GetUInt32(),
                    e.TryGetProperty("visual", out var v) && v.ValueKind == JsonValueKind.Number ? (ushort)v.GetInt32() : null,
                    e.GetProperty("type").GetInt32(), (byte)e.GetProperty("x").GetInt32(), (byte)e.GetProperty("y").GetInt32(),
                    (byte)e.GetProperty("width").GetInt32(), (byte)e.GetProperty("height").GetInt32(),
                    e.TryGetProperty("alternate", out var a) && a.GetBoolean()));
        var subGroups = new Dictionary<byte, IReadOnlyList<SubGroup>>();
        if (root.TryGetProperty("subStashes", out var ss))
            foreach (var p in ss.EnumerateObject())
                subGroups[byte.Parse(p.Name)] = [.. p.Value.EnumerateArray().Select(e => new SubGroup((byte)e.GetProperty("kind").GetInt32(),
                    (byte)e.GetProperty("group").GetInt32(), e.GetProperty("name").GetString() ?? "",
                    new HashSet<string>(e.GetProperty("items").EnumerateArray().Select(i => i.GetString() ?? ""), StringComparer.Ordinal),
                    e.TryGetProperty("unique", out var u) && u.GetBoolean()))];
        return new(types, shop, slots, holds, Numbers(root, "tabStacks"), mapTiers, Numbers(root, "waystones"), uniqueTypes, uniqueSlots, subGroups);
    }

    static Slot ReadSlot(JsonElement e) =>
        new(e.GetProperty("x").GetInt32(), e.GetProperty("y").GetInt32(), e.GetProperty("id").GetString() ?? "", ItemOf(e),
            (byte)e.GetProperty("width").GetInt32(), (byte)e.GetProperty("height").GetInt32());

    static string? ItemOf(JsonElement e) =>
        e.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;
}
