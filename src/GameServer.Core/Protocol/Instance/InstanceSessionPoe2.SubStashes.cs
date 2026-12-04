using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The Map and Unique tabs' sub-stashes (PORTING-POE2.md, "Special stash tabs: sub-stashes"). Their pages keep no item in
/// the tab's own inventory: each sub-stash is a tab record of the same list with flag 0x20, its u64 key (+0x00) and its
/// tab's index as parent (<see cref="InstanceStashPoe2.SubStashRecords"/>), and an inventory of its own whose 0xdf carries
/// the same key (<see cref="InstanceInventoriesPoe2.SubStashFlag"/>). A Map tab has a sub-stash per tier
/// (WaystoneStashTabSubgroups) and page (<see cref="Poe2StashLayouts.MapPages"/>) and takes the waystones of that tier
/// (Maps.Tier) at any cell; a Unique tab one per UniqueStashTypes category, each unique at its UniqueStashLayout cell.
/// Every sub-stash goes out loaded with its items on entering and with a purchase, as the tabs do (wave 47); a request
/// for one (C→S 0xe7) is answered with S→C 0xe8. Game_POE2_STASH_SUBSTASHES=0 leaves them out (the tabs take nothing).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>A sub-stash: its tab's storage index, its index among the tab's sub-stashes, its key, name, colour and
    /// inventory.</summary>
    private sealed record SubStashTab(int Storage, int Sub, ulong Key, string Name, uint Colour, Poe2Inventory Inventory)
    {
        public InstanceStashPoe2.SubStash Record => new(Storage, Sub, Key, Name, Colour);
    }

    private readonly List<SubStashTab> _subStashes = [];

    /// <summary>The colour a Map page record carries: the page entry's own (0x140cfc3a3 sets +0x160 to 0xff638000), so the
    /// page keeps its colour (0x140cf7f78 recolours only on a different one). A Unique category's record colour is not
    /// read (0x140cf5510).</summary>
    public const uint MapPageColour = 0xff638000;

    /// <summary>The items of the sub-stash <paramref name="key"/> of tab <paramref name="index"/> (storage index).</summary>
    public IReadOnlyList<Poe2Inventory.Entry> SubStashItems(int index, ulong key)
    {
        lock (_lock) return [.. _subStashes.FirstOrDefault(s => s.Storage == index && s.Key == key)?.Inventory.Items ?? []];
    }

    /// <summary>The keys of tab <paramref name="index"/>'s sub-stashes, in list order.</summary>
    public IReadOnlyList<ulong> SubStashKeys(int index) { lock (_lock) return [.. _subStashes.Where(s => s.Storage == index).Select(s => s.Key)]; }

    // A tab's sub-stashes, created with the tab (each its type's size, StashType columns 3 and 4: a Map page 12 × 8, a
    // Unique category 146 × 4, which every category's UniqueStashLayout cells fit).
    private IEnumerable<SubStashTab> AppendSubStashes(int storage, byte type)
    {
        var (w, h) = InstanceStashTabsPoe2.Size(_stashLayouts, type);
        var added = new List<SubStashTab>();
        foreach (var (key, name, sub) in _stashLayouts.SubStashKeys(type))
        {
            if (sub is < 0 or >= 0x100) continue;   // its inventory id would be the next tab's

            var inventory = new Poe2Inventory(InstanceStashPoe2.SubStashInventoryId(storage, sub), w, h,
                firstItemId: InstanceStashPoe2.SubStashFirstItemId(sub));
            added.Add(new(storage, sub, key, name, type == Poe2StashLayouts.MapStash ? MapPageColour : 0, inventory));
        }
        _subStashes.AddRange(added);
        return added;
    }

    /// <summary>The 0xdf of each sub-stash (the key in the inventory, flag bit 3), of one tab or all.</summary>
    private IEnumerable<byte[]> SubStashInventories(int? storage = null) =>
        _subStashes.Where(s => storage is null || s.Storage == storage).Select(s => InstanceInventoriesPoe2.AddInventory(s.Inventory.InventoryId,
            InstanceStashTabsPoe2.Slot(_stashLayouts, StashTypeOf(s.Storage)), subStash: s.Key));

    private IReadOnlyList<InstanceStashPoe2.SubStash> SubStashRecords() => [.. _subStashes.Select(s => s.Record)];

    private SubStashTab? SubStashOf(uint inventoryId) =>
        inventoryId >= 0x10000 ? _subStashes.FirstOrDefault(s => s.Inventory.InventoryId == inventoryId) : null;

    private SubStashTab? SubStashOf(Poe2Inventory inventory) => SubStashOf(inventory.InventoryId) is { } s && s.Inventory == inventory ? s : null;

    /// <summary>
    /// The most of an item type a stack holds in an inventory: in a slotted tab, CurrencyItems.CurrencyTab_StackSize
    /// (<see cref="Poe2StashLayouts.TabStack"/>); anywhere else the item's own (CurrencyItems.StackSize).
    /// </summary>
    private int StackLimit(Poe2Inventory into, Poe2Items.ItemType? type)
    {
        int own = Math.Max(1, type?.MaxStack ?? 1);
        return type is not null && IsSlottedTab(into) ? _stashLayouts.TabStack(type.Id, own) : own;
    }

    // Where a held item goes on a sub-stash, or null to refuse: a Map page takes the waystones of its tier anywhere; a
    // Unique category a unique whose UniqueStashLayout cell is in it, at that cell wherever it is dropped.
    private (uint X, uint Y)? SubStashPlacement(SubStashTab sub, Poe2Inventory.Entry held, uint x, uint y) =>
        SubStashCellOf(sub, held.Item, held.Width, held.Height) switch
        {
            null => null,
            { Any: true } => (x, y),
            { X: var cx, Y: var cy } => (cx, cy),
        };

    private sealed record SubStashCell(bool Any, byte X = 0, byte Y = 0);

    // What a sub-stash takes of an item: any cell (a Map page and a waystone of its tier), the item's own cell (a Unique
    // category and one of its uniques), or nothing (null).
    private SubStashCell? SubStashCellOf(SubStashTab sub, Item item, byte width, byte height)
    {
        if (_itemTypesByHash.GetValueOrDefault(item.TypeHash) is not { } type) return null;
        byte tabType = StashTypeOf(sub.Storage);
        if (tabType == Poe2StashLayouts.MapStash)
            return (_stashLayouts.WaystoneTier(type.Id) ?? type.WaystoneTier) is int tier && Poe2StashLayouts.MapKey(tier, (int)(sub.Key >> 8)) == sub.Key
                ? new SubStashCell(true) : null;
        if (tabType == Poe2StashLayouts.UniqueStash && UniqueSlotOf(item) is { } slot
            && Poe2StashLayouts.UniqueKey(slot.Type) == sub.Key && width <= slot.Width && height <= slot.Height)
            return new SubStashCell(false, slot.X, slot.Y);
        return null;
    }

    /// <summary>A unique item's UniqueStashLayout cell: by its name word (the item's first name word, a Words HASH32) and
    /// its art.</summary>
    private Poe2StashLayouts.UniqueSlot? UniqueSlotOf(Item item) =>
        item.Rarity == ItemRarity.Unique && item.NameWords.Count > 0 ? _stashLayouts.UniqueSlotOf(item.NameWords[0], item.VisualIdentity) : null;

    // Ctrl + click into a Map or Unique tab: the sub-stash the item belongs to, with room for it. A Map tab: the page
    // C→S 0x101's u64 names (the page's own, 0 from another page) when it is of the waystone's tier and has a free cell,
    // else the tier's pages in order; a Unique tab: the unique's category when its cell is free. Null: no room, or not an
    // item the tab takes.
    private SubStashTab? SubStashTarget(int storage, Poe2Inventory.Entry entry, ulong shown = 0) =>
        _subStashes.Where(s => s.Storage == storage).OrderBy(s => s.Key == shown ? 0 : 1).ThenBy(s => s.Sub)
            .FirstOrDefault(s => SubStashFree(s, entry) is not null);

    // The sub-stash a tab index of the list names (a sub-stash record's index, after the tabs and the folders), or null.
    private SubStashTab? SubStashAt(byte kind, int index)
    {
        if (kind != InstanceStash.Personal) return null;
        int first = PersonalTabCount + _stashFolders.Count;
        var listed = InstanceStashPoe2.ListedTabs(_boughtTabs, kind);
        var records = _subStashes.Where(s => listed.Contains(s.Storage)).ToList();
        return index >= first && index - first < records.Count ? records[index - first] : null;
    }

    // The sub-stash of a tab's that holds an item id (each sub-stash counts its ids in its own range).
    private SubStashTab? SubStashHolding(int storage, uint itemId) =>
        _subStashes.FirstOrDefault(s => s.Storage == storage && s.Inventory.Find(itemId) is not null);

    // Where a whole stack goes in a sub-stash (Ctrl + click), or null: a free cell of a Map page of its tier, a unique's
    // own free cell.
    private (byte X, byte Y)? SubStashFree(SubStashTab sub, Poe2Inventory.Entry entry) =>
        SubStashCellOf(sub, entry.Item, entry.Width, entry.Height) switch
        {
            null => null,
            { Any: true } => sub.Inventory.FreeCell(entry.Width, entry.Height),
            { X: var x, Y: var y } => sub.Inventory.Overlaps(x, y, entry.Width, entry.Height).Count == 0 ? (x, y) : null,
        };

    // C→S 0xe7 for a sub-stash record: S→C 0xe8 with its inventory (sent on entering already, so the record is loaded:
    // a request is not expected). The page's +0x420 builds no second grid for a page that has one (0x140cfb05d).
    private IReadOnlyList<byte[]> RequestSubStash(byte kind, ushort tab) =>
        SubStashAt(kind, tab) is { } sub ? [InstanceStashPoe2.TabLoaded(kind, tab, sub.Inventory.InventoryId)] : [];
}
