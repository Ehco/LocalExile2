using GameServer.Core.World;
using GameServer.Core.Accounts;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The camp stash (PORTING-POE2.md, wave 47): the account's tabs as inventories of the player (created and
/// filled on entering, listed in 0x23), opened by a click on the Stash object (0x98 kind 1); items move in and out with
/// the inventory's own moves, and the tabs are saved with the account (<see cref="InstanceStashPoe2"/>).</summary>
public sealed partial class InstanceSessionPoe2
{
    // The free tabs, then those bought in the shop (InstanceSessionPoe2.StashTabs.cs, wave 57).
    private readonly List<Poe2Inventory> _stashTabs = [.. Enumerable.Range(0, InstanceStashPoe2.TabCount)
        .Select(i => new Poe2Inventory(InstanceStashPoe2.TabInventoryId(i), InstanceStashPoe2.TabWidth, InstanceStashPoe2.TabHeight))];
    private readonly List<byte[]> _stashChanges = [];
    private readonly List<SavedItem> _stashOverflow = [];
    private Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>>? _onStashMove;
    private IReadOnlyList<SavedItem> _savedStash = [];

    /// <summary>The stash tabs' items as the account record keeps them (inventory id 0x800 + tab).</summary>
    public IReadOnlyList<SavedItem> SavedStash { get { lock (_lock) return SaveStash(); } }

    /// <summary>The items of stash tab <paramref name="index"/>.</summary>
    public IReadOnlyList<Poe2Inventory.Entry> StashTab(int index) { lock (_lock) return [.. _stashTabs[index].Items]; }

    /// <summary>The stash tab with this inventory id, or null.</summary>
    private Poe2Inventory? StashTabOf(uint inventoryId) =>
        InstanceStashPoe2.TabIndex(inventoryId, _stashTabs.Count) is int i ? _stashTabs[i] : SubStashOf(inventoryId)?.Inventory;

    private IReadOnlyList<SavedItem> SaveStash() =>
        [.. _stashTabs.Concat(_subStashes.Select(s => s.Inventory)).SelectMany(tab => tab.Items.Select(e => Saved(tab.InventoryId, e))),
            .. _stashOverflow];

    // The saved stash takes its cells again (0xde on entering, after the tabs' 0xdf). An item whose cell is taken goes
    // into the first free cell of its tab, then of any tab that holds it. As in the guild stash, keep unresolved
    // records off the grid and retry them on the next entry.
    private void InitStash(IEnumerable<SavedItem>? stash, Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>>? onStashMove)
    {
        _onStashMove = onStashMove;
        foreach (var saved in stash ?? [])
        {
            var tab = StashTabOf(saved.InventoryId) ?? _stashTabs[0];
            if (RestorableType(saved.TypeHash) is not { } type
                || saved.Stack > Math.Min(ushort.MaxValue, StackLimit(tab, type)) || IsUnresolvedUnique(saved))
            {
                _stashOverflow.Add(saved);
                continue;
            }
            var item = Restored(type, saved);
            // The item factory caps a stack at its backpack size. A larger saved stack belongs only in its
            // slotted tab. If its cell is taken, keep the full record for the next entry.
            if (saved.Stack > item.StackSize)
            {
                var large = item with { StackSize = (ushort)saved.Stack };
                if (tab.Restore(large, type.Width, type.Height, saved.X, saved.Y) is { } restored)
                    _stashChanges.Add(restored);
                else _stashOverflow.Add(saved);
                continue;
            }
            var (x, y) = (saved.X, saved.Y);
            if (PageFor(tab, item, type.Width, type.Height) is { } page) (tab, x, y) = (page.Sub.Inventory, page.X, page.Y);
            // A sub-stash (a Map page, a Unique category) takes back only what it holds, where it was.
            var sub = SubStashOf(tab);
            byte[]? change = (sub is null || SubStashCellOf(sub, item, type.Width, type.Height) is not null
                    ? tab.Restore(item, type.Width, type.Height, x, y) : null)
                ?? (sub is not null || IsSlottedTab(tab) || !TabHolds(tab, item.TypeHash) ? null : tab.Add(item, type.Width, type.Height, 1))
                ?? _stashTabs.Where(t => !IsSlottedTab(t) && TabHolds(t, item.TypeHash)).Select(t => t.Add(item, type.Width, type.Height, 1))
                    .FirstOrDefault(c => c is not null);
            if (change is not null) _stashChanges.Add(change);
            else _stashOverflow.Add(saved);
        }
        _savedStash = SaveStash();
    }

    /// <summary>The tabs' inventories (0xdf, part of the entry's inventory buffer), each its type's size, then the
    /// sub-stashes'.</summary>
    private IEnumerable<byte[]> StashInventories() =>
        _stashTabs.Select((tab, i) => InstanceInventoriesPoe2.AddInventory(tab.InventoryId, InstanceStashTabsPoe2.Slot(_stashLayouts, StashTypeOf(i))))
            .Concat(SubStashInventories());

    private IEnumerable<byte[]> StashMessages() => _stashChanges;

    // After a move: the inventory is saved as before; a move that changed the stash saves both in one call (the
    // Gateway's "set_items" with the stash: one transaction), so an item is never in both or in neither.
    private bool SaveWithStash()
    {
        var stash = SaveStash();
        if (_onStashMove is null || stash.SequenceEqual(_savedStash, SavedItemComparer.Instance)) return false;
        _savedStash = stash;
        _onStashMove(SaveItems(), stash);
        return true;
    }

    // The account's stash folders (wave 53): each holds at least one tab (a free or a bought one, wave 57), and a tab is
    // in one folder at most. A folder the client emptied itself stays here without tabs until the next list goes out: the
    // client's records, whose indices its messages name, still have it.
    private List<SavedStashFolder> _stashFolders = [];
    private Action<IReadOnlyList<SavedStashFolder>>? _onStashFolders;

    /// <summary>The stash folders as the account keeps them.</summary>
    public IReadOnlyList<SavedStashFolder> StashFolders { get { lock (_lock) return FilledFolders(); } }

    // The saved folders, with tabs the stash does not have, tabs already in an earlier folder and empty folders left out.
    private void InitStashFolders(IEnumerable<SavedStashFolder>? folders, Action<IReadOnlyList<SavedStashFolder>>? onStashFolders)
    {
        _onStashFolders = onStashFolders;
        var placed = new HashSet<int>();
        foreach (var f in folders ?? [])
        {
            List<int> tabs = [.. (f.Tabs ?? []).Where(t => t >= 0 && t < _stashTabs.Count && StashTypeOf(t) != InstanceStashPoe2.TradeStash && placed.Add(t))];
            if (tabs.Count > 0) _stashFolders.Add(f with { Name = f.Name ?? InstanceStashPoe2.NewFolderName, Tabs = tabs });
        }
    }

    /// <summary>The tab list as the client is sent it: the free tabs, the bought ones but the Merchant's, then the folders
    /// (<see cref="InstanceStashPoe2.Tabs"/>). From here on the session has the indices and positions of this list.</summary>
    private IReadOnlyList<InstanceStash.Tab> StashTabs()
    {
        _stashFolders.RemoveAll(f => f.Tabs.Count == 0);
        TakeNumbering(InstanceStash.Personal);
        return InstanceStashPoe2.Tabs(_stashFolders, _boughtTabs, SubStashRecords(), KeptTabSettings());
    }

    /// <summary>The trade list: the Merchant's tabs (<see cref="InstanceStashPoe2.TradeTabs"/>).</summary>
    private IReadOnlyList<InstanceStash.Tab> TradeStashTabs()
    {
        TakeNumbering(InstanceStashPoe2.TradeKind);
        return InstanceStashPoe2.TradeTabs(_boughtTabs, KeptTabSettings());
    }

    /// <summary>How many tabs the personal list shows (its folders' indices start there).</summary>
    private int PersonalTabCount => InstanceStashPoe2.ListedTabs(_boughtTabs, InstanceStash.Personal).Count;

    /// <summary>The storage index (<see cref="_stashTabs"/>) of a list's tab <paramref name="index"/>, or null for an index
    /// that list has no tab at (a folder's, or out of range); kind 0 the personal list, 2 the Merchant's tabs.</summary>
    private int? StorageOf(byte kind, int index)
    {
        if (kind is not (InstanceStash.Personal or InstanceStashPoe2.TradeKind)) return null;
        var listed = InstanceStashPoe2.ListedTabs(_boughtTabs, kind);
        return index >= 0 && index < listed.Count ? listed[index] : null;
    }

    // C→S 0xf1: a normal tab into a folder (folder = that folder's index), out of its folder (0xffff), or into a new
    // folder (folder = the tab itself: "Create new folder"). The client moves a tab into an existing folder or out of one
    // itself, so that gets no answer: a list would put the tabs back to the positions before the drag, whose 0xec comes
    // right after the 0xf1 (AnswerApplied). For a new folder it waits, with the panel's button disabled, for a tab list that
    // has the folder; and a move the server refuses (a folder index it does not have, a folder into a folder) is put back
    // by the list too. A folder left empty goes with the next list. Saved with the account at each change.
    private IReadOnlyList<byte[]> MoveStashTab(byte kind, ushort tab, ushort folder, double now)
    {
        if (kind != InstanceStash.Personal) return [];
        int into = folder - PersonalTabCount;
        bool create = folder == tab, existing = into >= 0 && into < _stashFolders.Count;
        // The folders keep storage indices (the list's own while no Merchant's tab sits among the bought ones).
        if (StorageOf(kind, tab) is not int stored || !create && !existing && folder != InstanceStashPoe2.NoFolder)
            return [StashList(kind, now)];
        int from = _stashFolders.FindIndex(f => f.Tabs.Contains(stored));
        if (!create && from == (existing ? into : -1)) return [StashList(kind, now)];   // it is there already
        TakeOutOfFolders([stored]);
        if (existing && !create) _stashFolders[into] = _stashFolders[into] with { Tabs = [.. _stashFolders[into].Tabs, stored] };
        if (create) _stashFolders.Add(new(InstanceStashPoe2.NewFolderName, [stored]));
        IReadOnlyList<byte[]> answer = create ? [StashList(kind, now)] : AnswerApplied(kind, now);
        SaveStashLayout();
        return answer;
    }

    // The click on the Stash object, once the player is in reach: S→C 0x98 kind 1 with the object; the panel keeps its
    // own tab (NoAffinity). A second 0x98 while the panel is open closes it on PoE1 (0x140dc4db0 toggles).
    private byte[] OpenStash(uint stashObject) =>
        InstanceWaypointsPoe2.OpenUi(InstanceStashPoe2.OpenStashUi, stashObject, InstanceStashPoe2.NoAffinity);

    /// <summary>The tab requests (C→S 0xe7) the client sent, as (kind, tab): every tab goes out loaded with its contents
    /// on entering, so none is expected; the S→C answer that marks a tab loaded (PoE1's 0xc8) is not found on this build
    /// (PORTING-POE2.md, wave 47), so a request gets no answer.</summary>
    public IReadOnlyList<(byte Kind, ushort Tab)> StashTabRequests { get { lock (_lock) return [.. _stashTabRequests]; } }

    private readonly List<(byte Kind, ushort Tab)> _stashTabRequests = [];

    private IReadOnlyList<byte[]> RequestStashTab(byte kind, ushort tab)
    {
        _stashTabRequests.Add((kind, tab));
        return RequestSubStash(kind, tab);   // a sub-stash record's: 0xe8 (InstanceSessionPoe2.SubStashes.cs)
    }

    // C→S 0x101 / 0x102 (Ctrl + click with the stash open, wave 52): the main inventory's item goes into the tab (0x102:
    // the first of the tabs the client names, in its order of preference, that has room), onto its stacks first, then the
    // first free cell. What does not fit stays where it is: nothing is sent. The item ids count per inventory, so 0x101
    // (which names no inventory) means the main inventory's item, the only grid the handler sends it from. A Map or Unique
    // tab puts it in its sub-stash (0x101's u64 names the page shown).
    private IReadOnlyList<byte[]> QuickDeposit(uint itemId, byte kind, IEnumerable<ushort> tabs, ulong shown = 0)
    {
        if (_mainInventory.Find(itemId) is not { } entry) return [];
        foreach (ushort index in tabs)
        {
            if (StorageOf(kind, index) is not int tab) continue;   // 0xffff: a global affinity, of no tab
            var moved = !BelongsInSubStash(StashTypeOf(tab), entry.Item) ? MoveWhole(_mainInventory, itemId, _stashTabs[tab])
                : SubStashTarget(tab, entry, shown) is { } sub ? MoveWhole(_mainInventory, itemId, sub.Inventory) : [];
            if (moved.Count > 0) return moved;
        }
        return [];
    }

    // C→S 0x106 (Ctrl + click on a tab's item, of the kind's list): into the main inventory, onto its stacks first. A
    // Ctrl + left click takes at most one stack of the item's own size; Ctrl + right click (bulk) as much as fits, in
    // stacks of that size (a currency tab's slot holds up to CurrencyTab_StackSize). An item of a Map or Unique tab is in
    // one of its sub-stashes: the index names the sub-stash's record, or the tab (the item id names the sub-stash).
    private IReadOnlyList<byte[]> QuickWithdraw(byte kind, ushort tab, uint itemId, bool bulk = false)
    {
        var from = SubStashAt(kind, tab)?.Inventory
            ?? (StorageOf(kind, tab) is int stored ? SubStashHolding(stored, itemId)?.Inventory ?? _stashTabs[stored] : null);
        if (from is null) return [];
        if (_stashLayouts.TabStacksOn && from.Find(itemId) is { } entry && (bulk || entry.Item.StackSize > ItemStack(entry)))
            return MoveStacks(from, entry, _mainInventory, bulk ? entry.Item.StackSize : ItemStack(entry));
        return MoveWhole(from, itemId, _mainInventory);
    }

    // Part of a stack into an inventory, in stacks of the item's own size: its stacks topped up first, then free cells,
    // as much of <paramref name="amount"/> as fits; what is moved leaves the source stack (0xde each). Nothing moves
    // without room for one.
    private IReadOnlyList<byte[]> MoveStacks(Poe2Inventory from, Poe2Inventory.Entry entry, Poe2Inventory into, int amount)
    {
        int size = ItemStack(entry), moved = 0;
        amount = Math.Min(amount, entry.Item.StackSize);
        var added = new List<byte[]>();
        var withdrawn = Unlisted(from, entry.Item);
        while (moved < amount)
        {
            int chunk = Math.Min(size, amount - moved);
            if (into.Add(withdrawn with { StackSize = (ushort)chunk }, entry.Width, entry.Height, size) is not { } change) break;
            added.Add(change);
            moved += chunk;
        }
        if (moved == 0 || from.Take(entry.Id, moved) is not { } taken) return [];
        ItemsChanged();
        return [taken, .. added];
    }

    // One item from an inventory into another, whole or not at all: the removal, then the addition (0xde each), saved.
    private IReadOnlyList<byte[]> MoveWhole(Poe2Inventory from, uint itemId, Poe2Inventory into)
    {
        if (from.Find(itemId) is not { } entry) return [];
        // The stack limit where it goes: a slotted tab's slot CurrencyTab_StackSize, anywhere else the item's own.
        int maxStack = _itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is { } itemType ? StackLimit(into, itemType) : entry.MaxStack;
        // A stack bigger than one of the item's own size (from a currency tab's slot) leaves in stacks of that size.
        if (_stashLayouts.TabStacksOn && entry.Item.StackSize > maxStack)
            return MoveStacks(from, entry, into, entry.Item.StackSize);
        // Room first (a free cell, or stacks of the type with room for all of it), so nothing moves when it would not fit.
        // A slotted tab takes it in its own slot or a spare one only (wave 57); a special tab only what it holds; a
        // sub-stash (a Map page, a Unique category) only what it holds, a unique at its own cell.
        bool slotted = IsSlottedTab(into);
        var sub = SubStashOf(into);
        var target = slotted ? SlotTarget(into, entry, maxStack) : sub is not null ? SubStashFree(sub, entry) : null;
        bool room = slotted || sub is not null ? target is not null : TabHolds(into, entry.Item.TypeHash) && (into.FreeCell(entry.Width, entry.Height) is not null
            || maxStack > 1 && into.Items.Where(e => e.Item.TypeHash == entry.Item.TypeHash).Sum(e => Math.Max(0, maxStack - e.Item.StackSize)) >= entry.Item.StackSize);
        if (!room || from.Remove(itemId) is not { } removed) return [];
        var moved = IsMerchantTab(into) ? entry.Item : Unlisted(from, entry.Item);   // out of a Merchant's tab: unlisted (wave 109)
        var added = target is { } cell ? into.Place(moved, entry.Width, entry.Height, cell.X, cell.Y, maxStack)?.Change
            : into.Add(moved, entry.Width, entry.Height, maxStack);
        if (added is null)   // unreachable after the room check
            return from.Restore(entry.Item, entry.Width, entry.Height, entry.X, entry.Y) is { } back ? [removed, back] : [removed];
        ItemsChanged();
        return [removed, added];
    }

    private sealed class SavedItemComparer : IEqualityComparer<SavedItem>
    {
        public static readonly SavedItemComparer Instance = new();

        public bool Equals(SavedItem? a, SavedItem? b) =>
            ReferenceEquals(a, b) || a is not null && b is not null && a with { Mods = null } == b with { Mods = null }
                && (a.Mods ?? []).Select(m => (m.Hash, string.Join(',', m.Values)))
                    .SequenceEqual((b.Mods ?? []).Select(m => (m.Hash, string.Join(',', m.Values))));

        public int GetHashCode(SavedItem s) => HashCode.Combine(s.InventoryId, s.X, s.Y, s.TypeHash, s.Stack);
    }
}
