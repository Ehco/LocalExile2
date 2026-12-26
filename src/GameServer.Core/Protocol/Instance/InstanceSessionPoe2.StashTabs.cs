using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Stash tabs bought in the shop (PORTING-POE2.md, wave 57; <see cref="InstanceStashTabsPoe2"/>): a purchase
/// (C→S 0x140) of a stash tab item (ShopItemToStashId) or of a bundle with tab parts pays its price and appends its tabs
/// after the free ones, each an inventory created at once (0xdf) and listed again (0x14e) with its loaded bit, so the
/// panel builds its page; the account saves the tabs and the points in one write. Premium tabs (every bought type but the
/// normal one) are renamed (C→S 0xed) and recoloured (0xee) from the tab settings. A slotted tab (Currency, Essence,
/// Delirium, Ritual, Augment, Abyss, Expedition, Fragment, Breach) keeps each item type in its own slot (its
/// *StashTabLayout); a special tab holds only what its affinities give it (<see cref="Poe2StashLayouts.Holds"/>).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private readonly List<SavedStashTab> _boughtTabs = [];
    private Action<IReadOnlyList<SavedStashTab>, uint?>? _onStashTabs;
    private Poe2StashLayouts _stashLayouts = Poe2StashLayouts.Empty;

    /// <summary>The account's bought stash tabs as the session has them (tab 4 is the first).</summary>
    public IReadOnlyList<SavedStashTab> BoughtStashTabs { get { lock (_lock) return [.. _boughtTabs]; } }

    /// <summary>How many tabs the stash has: the free ones and those bought.</summary>
    public int StashTabCount { get { lock (_lock) return _stashTabs.Count; } }

    /// <summary>The stash tab types (data/poe2/stash-layouts.json): the shop's tab items, the sizes, the slots and what
    /// each special tab holds. Without them no tab can be bought and a special tab takes nothing but its slots' items. The
    /// saved tabs take their size from the constructor's table: set this one later and only the rules change.</summary>
    public Poe2StashLayouts StashLayouts { get { lock (_lock) return _stashLayouts; } set { lock (_lock) _stashLayouts = value ?? Poe2StashLayouts.Empty; } }

    // Called before InitStash, so the saved items of a bought tab find it. Every saved tab comes back (MaxTabs limits
    // purchases only, so a save is never cut short); a type the data has no size for is a 12 × 12 grid.
    private void InitStashTabs(IEnumerable<SavedStashTab>? bought, Action<IReadOnlyList<SavedStashTab>, uint?>? onStashTabs,
        Poe2StashLayouts? layouts)
    {
        _stashLayouts = layouts ?? Poe2StashLayouts.Empty;
        _onStashTabs = onStashTabs;
        foreach (var tab in bought ?? [])
            AppendStashTab(tab with { Name = string.IsNullOrEmpty(tab.Name) ? InstanceStashTabsPoe2.DefaultName(_stashLayouts, tab.Type, _stashTabs.Count) : tab.Name });
        // Game_POE2_ALL_STASH_TABS: the special tabs the account lacks, after the saved ones (whose storage indices the
        // saved items and folders name), saved at once so that they are its own from now on. The points stay as they are.
        var missing = _stashLayouts.MissingSpecialTabs(_boughtTabs.Select(t => t.Type));
        foreach (byte type in missing)
            AppendStashTab(new(type, InstanceStashTabsPoe2.DefaultName(_stashLayouts, type, _stashTabs.Count)));
        if (missing.Count > 0) _onStashTabs?.Invoke([.. _boughtTabs], null);
    }

    private Poe2Inventory AppendStashTab(SavedStashTab tab)
    {
        var (w, h) = InstanceStashTabsPoe2.Size(_stashLayouts, tab.Type);
        int storage = _stashTabs.Count;
        var inventory = new Poe2Inventory(InstanceStashPoe2.TabInventoryId(storage), w, h);
        _stashTabs.Add(inventory);
        _boughtTabs.Add(tab);
        _ = AppendSubStashes(storage, tab.Type).ToList();   // a Map or Unique tab's (InstanceSessionPoe2.SubStashes.cs)
        return inventory;
    }

    /// <summary>The StashType row of tab <paramref name="index"/>.</summary>
    private byte StashTypeOf(int index) =>
        index >= InstanceStashPoe2.TabCount && index - InstanceStashPoe2.TabCount < _boughtTabs.Count
            ? _boughtTabs[index - InstanceStashPoe2.TabCount].Type : InstanceStashPoe2.NormalStash;

    /// <summary>The StashType of a stash tab inventory, or null for any other inventory.</summary>
    private byte? StashTypeOf(Poe2Inventory inventory) =>
        InstanceStashPoe2.TabIndex(inventory.InventoryId, _stashTabs.Count) is int i && _stashTabs[i] == inventory ? StashTypeOf(i) : null;

    /// <summary>Whether the inventory is a stash tab whose type gives item types slots of their own.</summary>
    private bool IsSlottedTab(Poe2Inventory inventory) => StashTypeOf(inventory) is byte type && _stashLayouts.IsSlotted(type);

    /// <summary>Whether the inventory may take an item of this type: anything but a stash tab always; a tab as its type
    /// holds (<see cref="Poe2StashLayouts.Holds"/>).</summary>
    private bool TabHolds(Poe2Inventory inventory, uint typeHash) =>
        StashTypeOf(inventory) is not byte type
        || _itemTypesByHash.GetValueOrDefault(typeHash) is { } t && _stashLayouts.Holds(type, t.Id);

    // A purchase (C→S 0x140) of a stash tab item (ShopItemToStashId), or null for any other item (Buy goes on: a bundle of
    // tabs is a bundle). Refused (0x141 with a BackendErrors code, nothing changes) for a guild tab, a stash already full,
    // or a price above the balance; else the price is paid and the tab appended.
    private IReadOnlyList<byte[]>? BuyStashTabs(InstanceShopPoe2.Purchase purchase)
    {
        if (InstanceStashTabsPoe2.Find(_stashLayouts, purchase.ItemId) is not { } product) return null;
        ushort refused = purchase.Guild ? InstanceShopPoe2.NotEnoughPoints
            : _stashTabs.Count + product.Count > InstanceStashTabsPoe2.MaxTabs ? InstanceShopPoe2.DoesNotExist
            : purchase.Price > _shopPoints ? InstanceShopPoe2.NotEnoughPoints
            : InstanceShopPoe2.Success;
        if (refused != InstanceShopPoe2.Success)
        {
            ShopLog?.Invoke($"stash tab purchase of {purchase.ItemId} for {purchase.Price} points{(purchase.Guild ? " (guild)" : "")} refused: " +
                $"code {refused}, {_stashTabs.Count} tabs, balance {_shopPoints}");
            return [InstanceShopPoe2.PurchaseResult(refused)];
        }
        _shopPoints -= purchase.Price;
        var messages = AddBoughtTabs([product]);
        _onStashTabs?.Invoke([.. _boughtTabs], _shopPoints);
        ShopLog?.Invoke($"bought {purchase.ItemId}: {product.Count} tab(s) of StashType {product.Type} " +
            $"({_stashLayouts.Type(product.Type)?.Id ?? "?"}) for {purchase.Price} points; {_stashTabs.Count} tabs, balance {_shopPoints}");
        return InstanceShopPoe2.Completed([.. messages], _shopPoints, GuildPoints);
    }

    // Appends the tabs of the products: each tab's inventory (0xdf), then the whole tab list (0x14e: the new tabs loaded,
    // the folders moved up). The caller saves.
    //
    // With folders, the new tabs take the indices the first folders had, and the panel cannot turn a folder button into a
    // tab button: its rebuild (0x140b38d30) groups the records by index (a folder by its own, a tab in no folder by its
    // own), creates a button only for an index it has no button for (0x140c90f70 a tab's, 0x140c91130 a folder's, which
    // sets the button's +0x38 bit 0x02) and only renames, moves and recolours the button an index already has; it removes
    // the buttons whose index is no longer a group (their tabs' pages kept by index, 0x140c91860). So the old folder
    // button stayed, named after the new tab, with no tab in it: live 2026-12-01, a Currency tab bought with four
    // folders was not shown. First a list without the folders (every tab out of its folder, the new tabs not yet in
    // it) removes the folder buttons, as when the player takes each tab out (0xf1 to 0xffff); the full list then builds
    // the new tab's button and the folders' anew.
    //
    // A Merchant's tab (StashType 2) goes into the trade list instead (InstanceStashPoe2.TradeTabs): its inventory, then
    // the trade list (0x14e kind 2), which the client wraps in its own Merchant's folder; the personal list is sent only
    // when a personal tab was added.
    private List<byte[]> AddBoughtTabs(IEnumerable<InstanceStashTabsPoe2.Product> products)
    {
        var messages = new List<byte[]>();
        int boughtBefore = _boughtTabs.Count;
        foreach (var product in products)
            for (int i = 0; i < product.Count; i++)
            {
                int storage = _stashTabs.Count;
                var inventory = AppendStashTab(new(product.Type, InstanceStashTabsPoe2.DefaultName(_stashLayouts, product.Type, _stashTabs.Count)));
                messages.Add(InstanceInventoriesPoe2.AddInventory(inventory.InventoryId, InstanceStashTabsPoe2.Slot(_stashLayouts, product.Type)));
                // A Map or Unique tab's sub-stashes, before the list that names them.
                messages.AddRange(SubStashInventories(storage));
            }
        if (messages.Count == 0) return messages;
        var added = _boughtTabs.Skip(boughtBefore).ToList();
        if (added.Any(t => t.Type != InstanceStashPoe2.TradeStash))
        {
            if (_stashFolders.Count > 0)
                messages.Add(InstanceStashPoe2.TabList(InstanceStashPoe2.Tabs(bought: [.. _boughtTabs.Take(boughtBefore)],
                    subStashes: [.. SubStashRecords().Where(s => s.Storage < InstanceStashPoe2.TabCount + boughtBefore)],
                    // The order and affinities stay on this passing list too; its numbers are not kept (TakeNumbering).
                    settings: KeptTabSettings())));
            messages.Add(InstanceStashPoe2.TabList(StashTabs()));
        }
        if (added.Any(t => t.Type == InstanceStashPoe2.TradeStash))
            messages.Add(InstanceStashPoe2.TabList(TradeStashTabs(), InstanceStashPoe2.TradeKind));
        return messages;
    }

    // C→S 0xed: a premium tab's name (a bought tab but a normal one), or a folder's; kind 2 a Merchant's tab's. The client
    // renamed its record already; the list (0x14e) of that kind answers every rename, which puts a refused one back and
    // closes the settings (PoE1, 18 §5).
    private IReadOnlyList<byte[]> RenameStashTab(byte kind, ushort tab, string name, double now)
    {
        if (kind is not (InstanceStash.Personal or InstanceStashPoe2.TradeKind)) return [];
        name = name.Trim();
        if (name.Length is > 0 and <= InstanceStashTabsPoe2.MaxNameLength)
        {
            int bought = (StorageOf(kind, tab) ?? -1) - InstanceStashPoe2.TabCount;
            int folder = kind == InstanceStash.Personal ? tab - PersonalTabCount : -1;
            if (bought >= 0 && bought < _boughtTabs.Count && InstanceStashTabsPoe2.IsPremium(_boughtTabs[bought].Type))
            {
                if (_boughtTabs[bought].Name != name)
                {
                    _boughtTabs[bought] = _boughtTabs[bought] with { Name = name };
                    _onStashTabs?.Invoke([.. _boughtTabs], null);
                }
            }
            else if (folder >= 0 && folder < _stashFolders.Count && _stashFolders[folder].Name != name)
            {
                _stashFolders[folder] = _stashFolders[folder] with { Name = name };
                SaveStashLayout();
            }
        }
        return [StashList(kind, now)];
    }

    /// <summary>The list of a kind (0x14e): the personal tabs, or the Merchant's (kind 2).</summary>
    private byte[] StashList(byte kind, double now)
    {
        _stashListSentAt = now;
        return kind == InstanceStashPoe2.TradeKind
            ? InstanceStashPoe2.TabList(TradeStashTabs(), InstanceStashPoe2.TradeKind) : InstanceStashPoe2.TabList(StashTabs());
    }

    // C→S 0xee: a premium tab's or a folder's colour, the u32 the client keeps at the record's +0x2c and is sent back there.
    private IReadOnlyList<byte[]> ColourStashTab(byte kind, ushort tab, uint colour, double now)
    {
        if (kind is not (InstanceStash.Personal or InstanceStashPoe2.TradeKind)) return [];
        int bought = (StorageOf(kind, tab) ?? -1) - InstanceStashPoe2.TabCount;
        if (bought >= 0 && bought < _boughtTabs.Count && InstanceStashTabsPoe2.IsPremium(_boughtTabs[bought].Type)
            && _boughtTabs[bought].Colour != colour)
        {
            _boughtTabs[bought] = _boughtTabs[bought] with { Colour = colour };
            _onStashTabs?.Invoke([.. _boughtTabs], null);
        }
        else if (FolderOf(kind, tab) is int folder && _stashFolders[folder].Colour != colour)
        {
            _stashFolders[folder] = _stashFolders[folder] with { Colour = colour };
            SaveStashLayout();
        }
        return [StashList(kind, now)];
    }

    /// <summary>S→C 0x98 kind 0x49: the async trade stash panel (local player listeners +0x1050 → 0x140ff1820), what
    /// the NPCTalk "Manage Shop" script's <c>SendOpenScreen( AsyncTradeStashWindow )</c> sends (Ange, in the hideout).</summary>
    public const byte AsyncTradeStashUi = 0x49;

    private static bool IsMerchantCommand(string text) =>
        text.Trim().Equals("/merchant", StringComparison.OrdinalIgnoreCase);

    // The /merchant chat command (a dev way in while no hideout with Ange is served): opens the async trade stash, which
    // shows the Merchant's tabs (the trade list sent on entering and with each purchase), or says there is none.
    // With it goes the Sales History (S→C 0x2e1, not new; wave 109), which the panel's Sales History button shows.
    private IReadOnlyList<byte[]> OpenMerchantTabs() =>
        _boughtTabs.Any(t => t.Type == InstanceStashPoe2.TradeStash)
            ? [SalesHistory(), InstanceWaypointsPoe2.OpenUi(AsyncTradeStashUi)]
            : [InstanceShopPoe2.ChatLine("No Merchant's tab: buy one in the shop (Stash Tabs), then type /merchant.")];

    // Where a held item placed on a stash tab goes, or null to refuse the placement. Any other inventory, and a general
    // tab, keep the cell clicked. A special tab takes only what it holds (Poe2StashLayouts.Holds; the Map and Unique tabs
    // nothing). On a slotted tab an item with a slot of its own goes there (onto what is there) wherever it is dropped,
    // unless it is dropped on a spare slot (no item of its own), which takes it as it is; the crafting slot takes any item
    // that fits, at its corner; an item without a slot goes onto a spare slot only.
    private (uint X, uint Y)? StashPlacement(Poe2Inventory into, Poe2Inventory.Entry held, uint x, uint y)
    {
        if (SubStashOf(into) is { } sub) return SubStashPlacement(sub, held, x, y);   // a Map page, a Unique category
        if (StashTypeOf(into) is not byte type) return (x, y);
        if (BelongsInSubStash(type, held.Item)) return null;   // a page's item with no page to take it (PlaceItem redirects)
        if (!_stashLayouts.IsSlotted(type)) return TabHolds(into, held.Item.TypeHash) ? (x, y) : null;
        var at = _stashLayouts.SlotAt(type, x, y);
        bool Fits(Poe2StashLayouts.Slot s) => held.Width <= s.Width && held.Height <= s.Height;
        if (at is { Id: Poe2StashLayouts.CraftingSlot } && Fits(at)) return ((uint)at.X, (uint)at.Y);
        if (!TabHolds(into, held.Item.TypeHash)) return null;
        var own = _itemTypesByHash.GetValueOrDefault(held.Item.TypeHash) is { } t ? _stashLayouts.SlotOf(type, t.Id) : null;
        if (at is { Item: null } && at.Id != Poe2StashLayouts.CraftingSlot && Fits(at)) return ((uint)at.X, (uint)at.Y);
        return own is not null && Fits(own) ? ((uint)own.X, (uint)own.Y) : null;
    }

    // A whole stack into a slotted tab (Ctrl + click): its own slot when empty or of its type with room for all of it,
    // else a spare slot holding its type with room, else a free spare slot, else nowhere (null). Nothing goes there that
    // the tab does not hold.
    private (byte X, byte Y)? SlotTarget(Poe2Inventory tab, Poe2Inventory.Entry entry, int maxStack)
    {
        if (StashTypeOf(tab) is not byte type || !TabHolds(tab, entry.Item.TypeHash)
            || _itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { } itemType)
            return null;
        bool Takes(Poe2StashLayouts.Slot s) => entry.Width <= s.Width && entry.Height <= s.Height
            && tab.Overlaps((byte)s.X, (byte)s.Y, entry.Width, entry.Height) switch
            {
                [] => true,
                [var there] => there.Item.TypeHash == entry.Item.TypeHash && there.Item.StackSize + entry.Item.StackSize <= maxStack,
                _ => false,
            };
        var spares = _stashLayouts.SpareSlots(type);
        var target = _stashLayouts.SlotOf(type, itemType.Id) is { } own && Takes(own) ? own
            : spares.FirstOrDefault(s => tab.Overlaps((byte)s.X, (byte)s.Y, 1, 1) is [var e] && e.Item.TypeHash == entry.Item.TypeHash && Takes(s))
                ?? spares.FirstOrDefault(s => tab.Overlaps((byte)s.X, (byte)s.Y, 1, 1).Count == 0 && Takes(s));
        return target is null ? null : ((byte)target.X, (byte)target.Y);
    }
}
