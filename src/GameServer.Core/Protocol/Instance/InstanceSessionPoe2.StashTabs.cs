using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Stash tabs bought in the shop (PORTING-POE2.md, wave 57; <see cref="InstanceStashTabsPoe2"/>): a purchase (C→S 0x140)
/// of a stash tab product pays its price and appends its tabs after the free ones, each an inventory created at once
/// (0xdf) and listed again (0x14e) with its loaded bit, so the panel builds its page; the account saves the tabs and the
/// points in one write. Premium tabs (every bought type but the normal one) are renamed (C→S 0xed) and recoloured (0xee)
/// from the tab settings. The Currency tab keeps each currency in its own slot (CurrencyStashTabLayout).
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

    /// <summary>The Currency tab's slots (data/poe2/stash-layouts.json); without them nothing goes into a Currency tab.</summary>
    public Poe2StashLayouts StashLayouts { get { lock (_lock) return _stashLayouts; } set { lock (_lock) _stashLayouts = value ?? Poe2StashLayouts.Empty; } }

    // Called before InitStash, so the saved items of a bought tab find it. Every saved tab comes back (MaxTabs limits
    // purchases only, so a save is never cut short); a type the server has no size for is a 12 × 12 grid.
    private void InitStashTabs(IEnumerable<SavedStashTab>? bought, Action<IReadOnlyList<SavedStashTab>, uint?>? onStashTabs)
    {
        _onStashTabs = onStashTabs;
        foreach (var tab in bought ?? [])
            AppendStashTab(tab with { Name = string.IsNullOrEmpty(tab.Name) ? InstanceStashTabsPoe2.DefaultName(tab.Type, _stashTabs.Count) : tab.Name });
    }

    private Poe2Inventory AppendStashTab(SavedStashTab tab)
    {
        var (w, h) = InstanceStashTabsPoe2.Size(tab.Type);
        var inventory = new Poe2Inventory(InstanceStashPoe2.TabInventoryId(_stashTabs.Count), w, h);
        _stashTabs.Add(inventory);
        _boughtTabs.Add(tab);
        return inventory;
    }

    /// <summary>The StashType row of tab <paramref name="index"/>.</summary>
    private byte StashTypeOf(int index) =>
        index >= InstanceStashPoe2.TabCount && index - InstanceStashPoe2.TabCount < _boughtTabs.Count
            ? _boughtTabs[index - InstanceStashPoe2.TabCount].Type : InstanceStashPoe2.NormalStash;

    private bool IsCurrencyTab(Poe2Inventory inventory) =>
        InstanceStashPoe2.TabIndex(inventory.InventoryId, _stashTabs.Count) is int i && _stashTabs[i] == inventory
        && StashTypeOf(i) == InstanceStashTabsPoe2.CurrencyStash;

    // A purchase (C→S 0x140) of a stash tab product, or null for any other item (Buy goes on). Refused (0x141 with a
    // BackendErrors code, nothing changes) for a guild tab, a product the server does not grant, a stash already full, or a
    // price above the balance; else the price is paid and the tabs appended: their inventories (0xdf), the whole tab list
    // (0x14e: the new tabs loaded, the folders moved up), the result and the balance, all saved with the account at once.
    private IReadOnlyList<byte[]>? BuyStashTabs(InstanceShopPoe2.Purchase purchase)
    {
        var product = InstanceStashTabsPoe2.Find(purchase.ItemId);
        if (product is null && !InstanceStashTabsPoe2.NotGranted.Contains(purchase.ItemId)) return null;
        // A bundle the bundle table knows (tabs mixed with cosmetics) is the bundle code's (InstanceSessionPoe2.Bundles.cs:
        // its part grants decide), not refused here.
        if (product is null && _shopBundles.Find(purchase.ItemId) is not null) return null;
        ushort refused = purchase.Guild ? InstanceShopPoe2.NotEnoughPoints
            : product is null ? InstanceShopPoe2.DoesNotExist
            : _stashTabs.Count + product.Count > InstanceStashTabsPoe2.MaxTabs ? InstanceShopPoe2.DoesNotExist
            : purchase.Price > _shopPoints ? InstanceShopPoe2.NotEnoughPoints
            : InstanceShopPoe2.Success;
        if (refused != InstanceShopPoe2.Success)
        {
            ShopLog?.Invoke($"stash tab purchase of {purchase.ItemId} for {purchase.Price} points{(purchase.Guild ? " (guild)" : "")} refused: " +
                $"code {refused}{(product is null ? " (not granted)" : "")}, {_stashTabs.Count} tabs, balance {_shopPoints}");
            return [InstanceShopPoe2.PurchaseResult(refused)];
        }
        _shopPoints -= purchase.Price;
        var messages = new List<byte[]>();
        for (int i = 0; i < product!.Count; i++)
        {
            int index = _stashTabs.Count;
            var inventory = AppendStashTab(new(product.Type, InstanceStashTabsPoe2.DefaultName(product.Type, index)));
            messages.Add(InstanceInventoriesPoe2.AddInventory(inventory.InventoryId, InstanceStashTabsPoe2.Slot(product.Type)));
        }
        _onStashTabs?.Invoke([.. _boughtTabs], _shopPoints);
        ShopLog?.Invoke($"bought {purchase.ItemId}: {product.Count} tab(s) of StashType {product.Type} for {purchase.Price} points; " +
            $"{_stashTabs.Count} tabs, balance {_shopPoints}");
        return
        [
            .. messages,
            InstanceStashPoe2.TabList(StashTabs()),
            InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.Success),
            InstanceShopPoe2.Balance(_shopPoints, GuildPoints),
        ];
    }

    // C→S 0xed: a premium tab's name (a bought tab but a normal one), or a folder's. The client renamed its record
    // already; the list (0x14e) answers every rename, which puts a refused one back and closes the settings (PoE1, 18 §5).
    private IReadOnlyList<byte[]> RenameStashTab(byte kind, ushort tab, string name)
    {
        if (kind != InstanceStash.Personal) return [];
        name = name.Trim();
        if (name.Length is > 0 and <= InstanceStashTabsPoe2.MaxNameLength)
        {
            int bought = tab - InstanceStashPoe2.TabCount, folder = tab - _stashTabs.Count;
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
                _onStashFolders?.Invoke([.. _stashFolders]);
            }
        }
        return [InstanceStashPoe2.TabList(StashTabs())];
    }

    // C→S 0xee: a premium tab's colour, the u32 the client keeps at the record's +0x2c and is sent back there.
    private IReadOnlyList<byte[]> ColourStashTab(byte kind, ushort tab, uint colour)
    {
        if (kind != InstanceStash.Personal) return [];
        int bought = tab - InstanceStashPoe2.TabCount;
        if (bought >= 0 && bought < _boughtTabs.Count && InstanceStashTabsPoe2.IsPremium(_boughtTabs[bought].Type)
            && _boughtTabs[bought].Colour != colour)
        {
            _boughtTabs[bought] = _boughtTabs[bought] with { Colour = colour };
            _onStashTabs?.Invoke([.. _boughtTabs], null);
        }
        return [InstanceStashPoe2.TabList(StashTabs())];
    }

    // Where a held item placed on a stash tab goes, or null to refuse the placement: the cell clicked, but on a Currency
    // tab an item with a slot of its own goes there (onto what is there) wherever it is dropped, unless it is dropped on a
    // spare (Generic) slot, which takes it as it is; the crafting slot (cell 25, 2 × 4) takes any item at its corner; an
    // item without a slot goes nowhere else. Any other inventory keeps the cell.
    private (uint X, uint Y)? StashPlacement(Poe2Inventory into, Poe2Inventory.Entry held, uint x, uint y)
    {
        if (!IsCurrencyTab(into)) return (x, y);
        var own = _itemTypesByHash.GetValueOrDefault(held.Item.TypeHash) is { } type ? _stashLayouts.CurrencySlotOf(type.Id) : null;
        var at = _stashLayouts.Currency.FirstOrDefault(s => x >= s.Index && x < s.Index + s.Width && y < s.Height);
        if (at is { Id: Poe2StashLayouts.CraftingSlot } && held.Width <= at.Width && held.Height <= at.Height)
            return ((uint)at.Index, 0u);
        if (own is null || held.Width != 1 || held.Height != 1) return null;
        return at is { Item: null } && at.Id != Poe2StashLayouts.CraftingSlot ? ((uint)at.Index, 0u) : ((uint)own.Index, 0u);
    }

    // A whole stack into a Currency tab (Ctrl + click): its own slot when empty or of its type with room for all of it,
    // else the first spare slot so, else nowhere (null).
    private (byte X, byte Y)? CurrencyTarget(Poe2Inventory tab, Poe2Inventory.Entry entry, int maxStack)
    {
        if (entry.Width != 1 || entry.Height != 1
            || _itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { } type || _stashLayouts.CurrencySlotOf(type.Id) is not { } own)
            return null;
        bool Takes(Poe2StashLayouts.Slot s) => tab.Overlaps((byte)s.Index, 0, 1, 1) switch
        {
            [] => true,
            [var there] => there.Item.TypeHash == entry.Item.TypeHash && there.Item.StackSize + entry.Item.StackSize <= maxStack,
            _ => false,
        };
        var spares = _stashLayouts.Currency.Where(s => s.Item is null && s.Id != Poe2StashLayouts.CraftingSlot).ToList();
        var target = Takes(own) ? own
            : spares.FirstOrDefault(s => tab.Overlaps((byte)s.Index, 0, 1, 1) is [var e] && e.Item.TypeHash == entry.Item.TypeHash && Takes(s))
                ?? spares.FirstOrDefault(s => tab.Overlaps((byte)s.Index, 0, 1, 1).Count == 0);
        return target is null ? null : ((byte)target.Index, 0);
    }
}
