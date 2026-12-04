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
    private Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>>? _onStashMove;
    private IReadOnlyList<SavedItem> _savedStash = [];

    /// <summary>The stash tabs' items as the account record keeps them (inventory id 0x800 + tab).</summary>
    public IReadOnlyList<SavedItem> SavedStash { get { lock (_lock) return SaveStash(); } }

    /// <summary>The items of stash tab <paramref name="index"/>.</summary>
    public IReadOnlyList<Poe2Inventory.Entry> StashTab(int index) { lock (_lock) return [.. _stashTabs[index].Items]; }

    /// <summary>The stash tab with this inventory id, or null.</summary>
    private Poe2Inventory? StashTabOf(uint inventoryId) =>
        InstanceStashPoe2.TabIndex(inventoryId, _stashTabs.Count) is int i ? _stashTabs[i] : null;

    private IReadOnlyList<SavedItem> SaveStash() =>
        [.. _stashTabs.SelectMany(tab => tab.Items.Select(e => Saved(tab.InventoryId, e)))];

    // The saved stash takes its cells again (0xde on entering, after the tabs' 0xdf). An item whose cell is taken goes
    // into the first free cell of its tab, then of any tab that holds it (a slotted tab takes items in its slots only);
    // items of a type the server does not know are kept out of the tabs (and so out of the next save, as the inventory
    // does). Called after InitLoot (the item types) and InitStashTabs (the bought tabs).
    private void InitStash(IEnumerable<SavedItem>? stash, Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>>? onStashMove)
    {
        _onStashMove = onStashMove;
        foreach (var saved in stash ?? [])
        {
            if (_itemTypesByHash.GetValueOrDefault(saved.TypeHash) is not { } type) continue;
            var item = Restored(type, saved);
            var tab = StashTabOf(saved.InventoryId) ?? _stashTabs[0];
            byte[]? change = tab.Restore(item, type.Width, type.Height, saved.X, saved.Y)
                ?? (IsSlottedTab(tab) || !TabHolds(tab, item.TypeHash) ? null : tab.Add(item, type.Width, type.Height, 1))
                ?? _stashTabs.Where(t => !IsSlottedTab(t) && TabHolds(t, item.TypeHash)).Select(t => t.Add(item, type.Width, type.Height, 1))
                    .FirstOrDefault(c => c is not null);
            if (change is not null) _stashChanges.Add(change);
        }
        _savedStash = SaveStash();
    }

    /// <summary>The tabs' inventories (0xdf, the 14-byte messages of the entry's inventory buffer), each its type's size.</summary>
    private IEnumerable<byte[]> StashInventories() =>
        _stashTabs.Select((tab, i) => InstanceInventoriesPoe2.AddInventory(tab.InventoryId, InstanceStashTabsPoe2.Slot(_stashLayouts, StashTypeOf(i))));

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
    // in one folder at most.
    private List<SavedStashFolder> _stashFolders = [];
    private Action<IReadOnlyList<SavedStashFolder>>? _onStashFolders;

    /// <summary>The stash folders as the account keeps them.</summary>
    public IReadOnlyList<SavedStashFolder> StashFolders { get { lock (_lock) return [.. _stashFolders]; } }

    // The saved folders, with tabs the stash does not have, tabs already in an earlier folder and empty folders left out.
    private void InitStashFolders(IEnumerable<SavedStashFolder>? folders, Action<IReadOnlyList<SavedStashFolder>>? onStashFolders)
    {
        _onStashFolders = onStashFolders;
        var placed = new HashSet<int>();
        foreach (var f in folders ?? [])
        {
            List<int> tabs = [.. (f.Tabs ?? []).Where(t => t >= 0 && t < _stashTabs.Count && StashTypeOf(t) != InstanceStashPoe2.TradeStash && placed.Add(t))];
            if (tabs.Count > 0) _stashFolders.Add(new(f.Name ?? InstanceStashPoe2.NewFolderName, tabs));
        }
    }

    /// <summary>The tab list as the client is sent it: the free tabs, the bought ones but the Merchant's, then the folders
    /// (<see cref="InstanceStashPoe2.Tabs"/>).</summary>
    private IReadOnlyList<InstanceStash.Tab> StashTabs() => InstanceStashPoe2.Tabs(_stashFolders, _boughtTabs);

    /// <summary>The trade list: the Merchant's tabs (<see cref="InstanceStashPoe2.TradeTabs"/>).</summary>
    private IReadOnlyList<InstanceStash.Tab> TradeStashTabs() => InstanceStashPoe2.TradeTabs(_boughtTabs);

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
    // itself, but for a new folder it waits, with the panel's button disabled, for a tab list that has the folder. So every
    // 0xf1 is answered with the whole list (S→C 0x14e), which also puts back a local move the server refused (a folder
    // index it does not have, a folder into a folder). A folder left empty goes: the folders after it move down one index,
    // which the list sent tells the client. Saved with the account at each change.
    private IReadOnlyList<byte[]> MoveStashTab(byte kind, ushort tab, ushort folder)
    {
        if (kind != InstanceStash.Personal) return [];
        int into = folder - PersonalTabCount;
        bool create = folder == tab, outOf = folder == InstanceStashPoe2.NoFolder, existing = into >= 0 && into < _stashFolders.Count;
        // The folders keep storage indices (the list's own while no Merchant's tab sits among the bought ones).
        if (StorageOf(kind, tab) is int stored && (create || outOf || existing))
        {
            var folders = _stashFolders.Select(f => f with { Tabs = [.. f.Tabs.Where(t => t != stored)] }).ToList();
            if (create) folders.Add(new(InstanceStashPoe2.NewFolderName, [stored]));
            else if (existing) folders[into] = folders[into] with { Tabs = [.. folders[into].Tabs, stored] };
            folders.RemoveAll(f => f.Tabs.Count == 0);
            bool changed = folders.Count != _stashFolders.Count
                || folders.Zip(_stashFolders).Any(p => p.First.Name != p.Second.Name || !p.First.Tabs.SequenceEqual(p.Second.Tabs));
            _stashFolders = folders;
            if (changed) _onStashFolders?.Invoke([.. _stashFolders]);
        }
        return [InstanceStashPoe2.TabList(StashTabs())];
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
        return [];
    }

    // C→S 0x101 / 0x102 (Ctrl + click with the stash open, wave 52): the main inventory's item goes into the tab (0x102:
    // the first of the tabs the client names), onto its stacks first, then the first free cell. What does not fit stays
    // where it is: nothing is sent. The item ids count per inventory, so 0x101 (which names no inventory) means the main
    // inventory's item, the only grid the handler sends it from.
    private IReadOnlyList<byte[]> QuickDeposit(uint itemId, byte kind, IEnumerable<ushort> tabs)
    {
        if (tabs.Select(t => StorageOf(kind, t)).FirstOrDefault(t => t is not null) is not int tab) return [];
        return MoveWhole(_mainInventory, itemId, _stashTabs[tab]);
    }

    // C→S 0x106 (Ctrl + click on a tab's item, of the kind's list): into the main inventory, onto its stacks first. The whole stack moves
    // (Ctrl + right click, bulk, is the same here: a tab stack is never bigger than an inventory stack on this server).
    private IReadOnlyList<byte[]> QuickWithdraw(byte kind, ushort tab, uint itemId) =>
        StorageOf(kind, tab) is int stored ? MoveWhole(_stashTabs[stored], itemId, _mainInventory) : [];

    // One item from an inventory into another, whole or not at all: the removal, then the addition (0xde each), saved.
    private IReadOnlyList<byte[]> MoveWhole(Poe2Inventory from, uint itemId, Poe2Inventory into)
    {
        if (from.Find(itemId) is not { } entry) return [];
        int maxStack = _itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash)?.MaxStack ?? entry.MaxStack;
        // Room first (a free cell, or stacks of the type with room for all of it), so nothing moves when it would not fit.
        // A slotted tab takes it in its own slot or a spare one only (wave 57); a special tab only what it holds.
        bool slotted = IsSlottedTab(into);
        var target = slotted ? SlotTarget(into, entry, maxStack) : null;
        bool room = slotted ? target is not null : TabHolds(into, entry.Item.TypeHash) && (into.FreeCell(entry.Width, entry.Height) is not null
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
