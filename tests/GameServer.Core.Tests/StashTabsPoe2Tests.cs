using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>Stash tabs bought in the shop (PORTING-POE2.md, wave 57; static, not yet seen live): the purchase pays and
/// appends the tabs, creates their inventories and lists them; the tabs come back from the save with their items; premium
/// tabs are renamed and recoloured; the Currency tab keeps each currency in its slot.</summary>
public class StashTabsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Tab4 = 0x804, Tab5 = 0x805;
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Transmute = new("Metadata/Items/Currency/CurrencyUpgradeToMagic", 13, "Orb of Transmutation",
        3337263018, 1, 1, 1, 2084, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Sword = new("Metadata/Items/Weapons/OneHandWeapons/OneHandSwords/Sword1", 900, "Sword",
        1111, 1, 3, 1, 3000, ["Base"]);
    static readonly Poe2Items.ItemType Gem = new("Metadata/Items/Gems/SkillGemFireball", 1200, "Fireball",
        2222, 1, 1, 1, 4000, ["Base"]);
    static readonly Poe2Items.ItemType Omen = new("Metadata/Items/Currency/AbyssalBenchTicketWeapon", 1300, "Omen",
        3333, 1, 1, 1, 4100, ["Base", "Stack"], 10);
    static readonly Poe2Items.ItemType Key = new("Metadata/Items/Currency/Breach/BreachPinnacleKey", 1400, "Key",
        4444, 2, 2, 1, 4200, ["Base"]);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
        { [Wisdom.Id] = Wisdom, [Transmute.Id] = Transmute, [Sword.Id] = Sword, [Gem.Id] = Gem, [Omen.Id] = Omen, [Key.Id] = Key };

    // The data's shape (data/poe2/stash-layouts.json, scripts/re/poe2/stash_layouts.py): StashType sizes, a part of
    // ShopItemToStashId, a part of CurrencyStashTabLayout (Transmutation at slot 0, Wisdom at 14, the crafting slot at 25,
    // 2 × 4, Generic1 at 27), of AbyssStashTabLayout (its second row), of FragmentStashTabLayout (a 2 × 2 slot at (0, 2)),
    // and what the Gem tab holds.
    static readonly Poe2StashLayouts Layouts = new(
        [new(0, "NormalStash", 12, 12), new(1, "PremiumStash", 12, 12), new(2, "TradeStash", 12, 12), new(3, "CurrencyStash", 53, 4),
            new(4, "UniqueStash", 146, 4), new(5, "MapStash", 12, 8), new(7, "QuadStash", 24, 24), new(9, "FragmentStash", 18, 6),
            new(18, "GemStash", 250, 2), new(23, "AbyssStash", 12, 3), new(24, "RelicStash", 12, 12)],
        [("StashTab", 0), ("PremiumStashTab", 1), ("CurrencyTab", 3), ("MapTab", 5), ("PremiumQuadTab", 7), ("FragmentTab", 9),
            ("UniqueTab", 4), ("GemTab", 18), ("TradeStashTab", 2), ("AbyssTab", 23), ("RelicTab", 24), ("GuildStashTab", 1)],
        new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.Slot>>
        {
            [3] = [new(0, Transmute.Id, Transmute.Id, 1, 1), new(14, Wisdom.Id, Wisdom.Id, 1, 1),
                new(25, Poe2StashLayouts.CraftingSlot, null, 2, 4), new(27, "Generic1", null, 1, 1)],
            [23] = [new(1, 1, Omen.Id, Omen.Id, 1, 1)],
            [9] = [new(0, 2, Key.Id, Key.Id, 2, 2)],
        },
        new Dictionary<byte, IReadOnlySet<string>>
        {
            [3] = new HashSet<string> { Wisdom.Id, Transmute.Id }, [18] = new HashSet<string> { Gem.Id },
            [23] = new HashSet<string> { Omen.Id }, [9] = new HashSet<string> { Key.Id },
        });

    // A cosmetic the bundle below holds, found by its hash (a bundle part's catalogue id may differ, as wave 56 says).
    static readonly Poe2Microtransactions Otter = new([new("BundledOtterPet", 6215, 1234, "Bandit Otter Pet")]);

    static readonly Poe2ShopBundles Bundles = new([
        new("QuadTabBundle", "Quad Tab Bundle", 500, false, [new("PremiumQuadTab", 4, 0)]),
        new("StashTabBundle", "Stash Tab Bundle", 150, false, [new("StashTab", 6, 0)]),
        new("ExilesStashBundleAncients", "Exile's Stash Bundle", 605, false,
            [new("CurrencyTab", 1, 0), new("AbyssTab", 1, 0), new("BanditOtterPet", 1, 1234)]),
    ]);

    static byte[] Purchase(string item, uint price, bool guild = false) =>
        new LoginWriter().U16(InstanceShopPoe2.PurchaseId).U8(0).WStr(item).WStr("").U32(price).U8((byte)(guild ? 1 : 0)).ToArray();

    static byte[] Rename(ushort tab, string name, byte kind = 0) =>
        new LoginWriter().U16(InstanceStashTabsPoe2.RenameTabId).U8(0).U8(kind).U16(tab).U32(0).U32(0).WStr(name).ToArray();

    // Ctrl + click into the tab shown (0x101) and out of a tab (0x106), the kind in the kind byte's low bits (wave 52).
    static byte[] QuickDeposit(ushort tab, uint item, byte kind = 0) =>
        new LoginWriter().U16(InstanceStashPoe2.QuickDepositId).U8(0).U16(tab).U32(item).U8(kind).U16(0).U32(0).U32(0).ToArray();

    static byte[] QuickWithdraw(ushort tab, uint item, byte kind = 0) =>
        new LoginWriter().U16(InstanceStashPoe2.QuickWithdrawId).U8(0).U16(tab).U32(item).U8(kind).U16(0).ToArray();

    static byte[] MoveTab(ushort tab, ushort folder) =>
        new LoginWriter().U16(InstanceStashPoe2.MoveTabId).U8(0).U8(0).U16(tab).U16(folder).ToArray();

    static byte[] Colour(ushort tab, uint colour) =>
        new LoginWriter().U16(InstanceStashTabsPoe2.ColourTabId).U8(0).U8(0).U16(tab).U32(0).U32(0).U32(colour).ToArray();

    static byte[] GridPickUp(uint inventory, uint item) => Convert.FromHexString("002A00" + inventory.ToString("X8") + item.ToString("X8") + "00" + "0000");

    static byte[] GridPlace(uint inventory, uint x, uint y) =>
        Convert.FromHexString("002C00" + inventory.ToString("X8") + x.ToString("X8") + y.ToString("X8") + "00" + "0000");

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    sealed class Saves
    {
        public readonly List<(IReadOnlyList<SavedStashTab> Tabs, uint? Points)> Tabs = [];
        public readonly List<IReadOnlyList<SavedStashFolder>> Folders = [];
        public readonly List<IReadOnlyList<SavedItem>> Stash = [];
    }

    static InstanceSessionPoe2 InWorld(uint points, Saves? saves = null, IEnumerable<SavedStashTab>? bought = null,
        IEnumerable<SavedItem>? stash = null, IEnumerable<SavedItem>? items = null, IEnumerable<SavedStashFolder>? folders = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: Types,
            items: items, stash: stash, onStashMove: saves is null ? null : (_, s) => saves.Stash.Add(s),
            stashFolders: folders, onStashFolders: saves is null ? null : saves.Folders.Add,
            stashTabs: bought, onStashTabs: saves is null ? null : (t, p) => saves.Tabs.Add((t, p)), stashLayouts: Layouts);
        session.SetUpShop(points, null, Otter, null);
        session.SetUpShopBundles(Bundles);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static IReadOnlyList<(uint Inventory, string Name, byte Flags, ushort Parent, byte Type, uint Colour)> ReadTabList(byte[] m,
        byte kind = InstanceStash.Personal)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceStashPoe2.TabListId, r.U16());
        Assert.Equal(0, r.U8());   // route
        Assert.Equal(kind, r.U8());   // personal, or 2: the Merchant's tabs
        var tabs = new List<(uint, string, byte, ushort, byte, uint)>();
        for (int i = 0, n = r.U16(); i < n; i++)
        {
            uint inventory = r.U32(), colour = r.U32();
            string name = r.WStr();
            r.Blob();
            r.U16();
            byte flags = r.U8();
            r.U8();
            ushort parent = r.U16();
            r.U8(); r.U8(); r.U8();
            tabs.Add((inventory, name, flags, parent, r.U8(), colour));
        }
        Assert.False(r.Short);
        Assert.Equal(m.Length, r.Position);
        return tabs;
    }

    [Fact]
    public void A_premium_tab_is_paid_created_listed_and_saved_with_the_points()
    {
        var saves = new Saves();
        var session = InWorld(100, saves);

        var sent = session.Handle(Purchase("PremiumStashTab", 40), 1);

        Assert.Equal(["00DF", "014E", "014A", "0141"], Ids(sent));
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(Tab4, InstanceStashTabsPoe2.Slot(Layouts, InstanceStashTabsPoe2.PremiumStash)), sent[0]);
        Assert.Equal("00DF" + "00" + "00" + "00000804" + "11" + "1A" + "0C" + "0C" + "00" + "00", Convert.ToHexString(sent[0]));
        var tabs = ReadTabList(sent[1]);
        Assert.Equal(5, tabs.Count);
        Assert.Equal((Tab4, "5", (byte)InstanceStash.TabFlags.Premium, InstanceStashPoe2.NoFolder, InstanceStashTabsPoe2.PremiumStash, 0u), tabs[4]);
        Assert.Equal(InstanceShopPoe2.Balance(60), sent[2]);
        Assert.Equal(InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.Success), sent[3]);
        Assert.Equal(60u, session.ShopPoints);
        var (saved, points) = Assert.Single(saves.Tabs);
        Assert.Equal([new SavedStashTab(InstanceStashTabsPoe2.PremiumStash, "5")], saved);
        Assert.Equal(60u, points);
        Assert.Equal(5, session.StashTabCount);
    }

    [Fact]
    public void A_bundle_adds_all_its_tabs_and_a_quad_tab_is_24_by_24()
    {
        var session = InWorld(1000);

        var sent = session.Handle(Purchase("QuadTabBundle", 500), 1);

        Assert.Equal(["00DF", "00DF", "00DF", "00DF", "014E", "014A", "0141"], Ids(sent));
        Assert.All(sent.Take(4), m => Assert.Equal((24, 24), (m[10], m[11])));
        var tabs = ReadTabList(sent[4]);
        Assert.Equal(8, tabs.Count);
        Assert.Equal(["Quad", "Quad", "Quad", "Quad"], tabs.Skip(4).Select(t => t.Name));
        Assert.All(tabs.Skip(4), t => Assert.Equal(InstanceStashTabsPoe2.QuadStash, t.Type));
        Assert.Equal(500u, session.ShopPoints);
    }

    [Theory]
    [InlineData("PremiumStashTab", 40u, true, 100u, InstanceShopPoe2.NotEnoughPoints)]   // guild
    [InlineData("PremiumStashTab", 40u, false, 39u, InstanceShopPoe2.NotEnoughPoints)]
    [InlineData("GuildStashTab", 40u, true, 100u, InstanceShopPoe2.NotEnoughPoints)]     // a guild tab without a guild
    [InlineData("UpgradeToPremiumStashTab", 15u, false, 1000u, InstanceShopPoe2.DoesNotExist)]   // no ShopItemToStashId row
    public void A_refused_tab_purchase_changes_nothing(string item, uint price, bool guild, uint points, ushort code)
    {
        var saves = new Saves();
        var session = InWorld(points, saves);

        Assert.Equal([InstanceShopPoe2.PurchaseResult(code)], session.Handle(Purchase(item, price, guild), 1));
        Assert.Equal(points, session.ShopPoints);
        Assert.Equal(InstanceStashPoe2.TabCount, session.StashTabCount);
        Assert.Empty(saves.Tabs);
    }

    [Fact]
    public void The_stash_stops_at_its_most_tabs()
    {
        var session = InWorld(10_000, bought: Enumerable.Repeat(new SavedStashTab(InstanceStashTabsPoe2.NormalStash, "x"),
            InstanceStashTabsPoe2.MaxTabs - InstanceStashPoe2.TabCount - 1));

        Assert.Equal([InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.DoesNotExist)], session.Handle(Purchase("StashTabBundle", 150), 1));
        Assert.Equal("014E", Ids(session.Handle(Purchase("StashTab", 30), 1)).ElementAt(1));
        Assert.Equal(InstanceStashTabsPoe2.MaxTabs, session.StashTabCount);
    }

    [Fact]
    public void A_cosmetic_purchase_still_goes_to_the_shop()
    {
        var session = InWorld(100);
        Assert.Equal([InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.DoesNotExist)], session.Handle(Purchase("BanditOtterPet", 25), 1));
        Assert.Equal(100u, session.ShopPoints);
    }

    [Fact]
    public void Bought_tabs_come_back_with_their_items_and_folders_after_them()
    {
        var session = InWorld(0,
            bought: [new(InstanceStashTabsPoe2.PremiumStash, "Loot", 0x00ff00ff), new(InstanceStashTabsPoe2.QuadStash, "Quad")],
            stash: [new(Tab5, 20, 20, Wisdom.Hash, 7)], folders: [new("F", [1, 4])]);

        var sent = session.EnterWorld();

        var inventories = sent.Single(m => m.Length > 2 && m[1] == InstanceInventoriesPoe2.AddInventoryId);
        int at = (InstanceInventoriesPoe2.PlayerDefaults.Length + InstanceStashPoe2.TabCount) * InstanceInventoriesPoe2.AddInventoryLength;
        Assert.Equal([.. InstanceInventoriesPoe2.AddInventory(Tab4, InstanceStashTabsPoe2.Slot(Layouts, InstanceStashTabsPoe2.PremiumStash)),
            .. InstanceInventoriesPoe2.AddInventory(Tab5, InstanceStashTabsPoe2.Slot(Layouts, InstanceStashTabsPoe2.QuadStash))], inventories[at..]);
        Assert.Equal([new SavedItem(Tab5, 20, 20, Wisdom.Hash, 7)], session.SavedStash);
        var tabs = InstanceStashPoe2.Tabs([new("F", [1, 4])], session.BoughtStashTabs);
        Assert.Equal(InstanceProtocolPoe2.EnterArea(tabs, session.PlayerId), sent.Single(m => m[1] == 0x23 && m[0] == 0));
        Assert.Equal(7, tabs.Count);
        Assert.Equal((ushort)6, tabs[6].Index);                   // the folder after the six tabs
        Assert.Equal((ushort)6, tabs[1].Parent);
        Assert.Equal((ushort)6, tabs[4].Parent);
        Assert.Equal(0x00ff00ffu, tabs[4].U2c);
        Assert.Equal(InstanceStash.TabFlags.Premium, tabs[4].Flags);
    }

    [Fact]
    public void A_bought_tab_holds_items_like_the_free_ones()
    {
        var saves = new Saves();
        var session = InWorld(100, saves, items: [new(Main, 0, 0, Wisdom.Hash, 5)]);
        session.Handle(Purchase("PremiumQuadTab", 100), 1);

        session.Handle(GridPickUp(Main, session.MainInventory.Single().Id), 1);
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(Tab4, 23, 23), 1)));

        Assert.Equal([new SavedItem(Tab4, 23, 23, Wisdom.Hash, 5)], saves.Stash.Last());
    }

    // The Merchant's tab (StashType 2, TradeStashTab): the page factory 0x140cbe5a0 builds no page for it in the personal
    // list, only in the trade list (kind 2), which the 0x23 entry's second list and 0x14e kind 2 carry. Each list counts
    // its own indices; the inventories stay 0x800 + the order bought.
    [Fact]
    public void A_merchants_tab_is_in_the_trade_list_and_the_personal_list_counts_without_it()
    {
        var saves = new Saves();
        SavedStashTab[] bought = [new(InstanceStashTabsPoe2.PremiumStash, "P"), new(InstanceStashPoe2.TradeStash, "M"),
            new(InstanceStashTabsPoe2.CurrencyStash, "C")];
        const uint Tab6 = 0x806;
        var session = InWorld(0, saves, bought: bought, stash: [new(Tab5, 3, 4, Wisdom.Hash, 7)], items: [new(Main, 0, 0, Wisdom.Hash, 5)]);

        var sent = session.EnterWorld();

        var personal = InstanceStashPoe2.Tabs(null, bought);
        var trade = InstanceStashPoe2.TradeTabs(bought);
        Assert.Equal(InstanceProtocolPoe2.EnterArea(personal, trade, session.PlayerId), sent.Single(m => m[1] == 0x23 && m[0] == 0));
        Assert.Equal([0x800u, 0x801, 0x802, 0x803, Tab4, Tab6], personal.Select(t => t.Inventory));
        Assert.Equal([(ushort)0, 1, 2, 3, 4, 5], personal.Select(t => t.Position));
        var merchant = Assert.Single(trade);
        Assert.Equal((Tab5, InstanceStashPoe2.TradeStash, "M", true, (ushort)0, InstanceStashPoe2.NoFolder),
            (merchant.Inventory, merchant.Type, merchant.Name, merchant.Loaded, merchant.Position, merchant.Parent));
        // Its record's +0x3e: bit 1 (loaded) only; bit 0 would make the factory build the seller's currency page.
        var list = InstanceStashPoe2.TabList(trade, InstanceStashPoe2.TradeKind);
        var r = new LoginReader(list);
        Assert.Equal((InstanceStashPoe2.TabListId, (byte)0, InstanceStashPoe2.TradeKind, (ushort)1), (r.U16(), r.U8(), r.U8(), r.U16()));
        r.U32(); r.U32(); r.WStr(); r.Blob(); r.U16(); r.U8();   // inventory, +0x2c, name, id, position, +0x3d
        Assert.Equal(0x02, r.U8());
        // Its inventory is created with the others, at its type's size, with its item.
        Assert.Equal(new SavedItem(Tab5, 3, 4, Wisdom.Hash, 7), Assert.Single(session.SavedStash));

        // Index 5 of the personal list is the Currency tab (storage 6), index 0 of the trade list the Merchant's.
        Assert.Equal("Cur", ReadTabList(Assert.Single(session.Handle(Rename(5, "Cur"), 1)))[5].Name);
        Assert.Equal("Shop", Assert.Single(ReadTabList(Assert.Single(session.Handle(Rename(0, "Shop", InstanceStashPoe2.TradeKind), 1)),
            InstanceStashPoe2.TradeKind)).Name);
        Assert.Equal(["P", "Shop", "Cur"], session.BoughtStashTabs.Select(t => t.Name));

        // Ctrl + click out of the Merchant's tab (kind 2, tab 0) and into the personal list's tab 5 (the Currency tab).
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(QuickWithdraw(0, session.StashTab(5).Single().Id, InstanceStashPoe2.TradeKind), 1)));
        Assert.Empty(session.StashTab(5));
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(QuickDeposit(5, session.MainInventory.First().Id), 1)));
        Assert.Equal(Wisdom.Hash, Assert.Single(session.StashTab(6)).Item.TypeHash);
        Assert.Empty(session.Handle(QuickWithdraw(1, 1, InstanceStashPoe2.TradeKind), 1));   // no tab 1 in the trade list

        // A new folder on the personal list's tab 5 keeps the Currency tab's storage index; the folder is at index 6.
        var folders = ReadTabList(Assert.Single(session.Handle(MoveTab(5, 5), 1)));
        Assert.Equal((ushort)6, folders[5].Parent);
        Assert.Equal(InstanceStashPoe2.Folder, folders[6].Type);
        Assert.Equal([6], Assert.Single(Assert.Single(saves.Folders)).Tabs);
    }

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();

    [Fact]
    public void Merchant_opens_the_async_trade_stash_once_there_is_a_merchants_tab()
    {
        var none = InWorld(0);
        Assert.Equal(["0018"], Ids(none.Handle(Chat("/merchant"), 1)));
        var session = InWorld(0, bought: [new(InstanceStashPoe2.TradeStash, "M")]);
        // The Sales History (0x2e1, not new; empty: nothing sold yet), then the panel.
        Assert.Equal([InstanceAsyncTradePoe2.SoldItems([], isNew: false), InstanceWaypointsPoe2.OpenUi(0x49)], session.Handle(Chat(" /Merchant "), 1));
    }

    // Wave 109: the Merchant's tabs' prices (C→S 0x1bb / 0x1bc, the client's price dialog) and the local buyer.
    static byte[] SetPrice(uint inventory, uint item, string? note) =>
        new LoginWriter().U16(InstanceAsyncTradePoe2.SetPriceId).U8(0).U32(inventory).U32(item | (note is null ? 0 : 0x80000000u)).WStr(note ?? "").ToArray();

    static byte[] PriceAndMove(uint item, string note, uint tab, byte x, byte y) =>
        new LoginWriter().U16(InstanceAsyncTradePoe2.PriceAndMoveId).U8(0).U8(0).U32(item).WStr(note).U32(tab).U8(x).U8(y).ToArray();

    [Fact]
    public void Price_notes_are_the_dialogs_and_name_item_note_codes()
    {
        Assert.Equal("~b/o 5 exalted", InstanceAsyncTradePoe2.Note(5, "exalted"));
        Assert.Equal(new InstanceAsyncTradePoe2.Price(5, "Metadata/Items/Currency/CurrencyAddModToRare"), InstanceAsyncTradePoe2.ParseNote("~b/o 5 exalted"));
        Assert.Equal(new InstanceAsyncTradePoe2.Price(2, "Metadata/Items/Currency/CurrencyDuplicate"), InstanceAsyncTradePoe2.ParseNote("~price 2 mirror"));
        Assert.Null(InstanceAsyncTradePoe2.ParseNote("~b/o 0 chaos"));
        Assert.Null(InstanceAsyncTradePoe2.ParseNote("~b/o 1.5 chaos"));
        Assert.Null(InstanceAsyncTradePoe2.ParseNote("~b/o 3 gold"));
        Assert.Null(InstanceAsyncTradePoe2.ParseNote(null));
        Assert.Equal(24, InstanceAsyncTradePoe2.NoteCodes.Count);
        // The splitter measures both by their wide strings.
        var set = SetPrice(Tab4, 7, "~b/o 3 transmute");
        var move = PriceAndMove(7, "~b/o 3 transmute", Tab4, 1, 2);
        Assert.Equal(set.Length, InstanceAsyncTradePoe2.SetPriceLength([.. set, 0x00, 0x1c]));
        Assert.Equal(move.Length, InstanceAsyncTradePoe2.PriceAndMoveLength([.. move, 0x00]));
        Assert.Null(InstanceAsyncTradePoe2.SetPriceLength(set[..^2]));
        Assert.Equal(new InstanceAsyncTradePoe2.SetPrice(Tab4, 7, null), InstanceAsyncTradePoe2.ReadSetPrice(SetPrice(Tab4, 7, null)));
    }

    [Fact]
    public void A_note_goes_out_in_the_base_component_before_the_price()
    {
        var plain = Poe2Items.Create(Sword);
        var noted = plain with { Note = "~b/o 1 chaos" };
        byte[] a = plain.Payload(), b = noted.Payload();
        // u32 type, u16 flags, then Base: u16 visual, u8, u8, u16 flags (bit 4 the note), u8, u32 LE count, UTF-16LE.
        Assert.Equal(0x10, b[10] | b[11] << 8);
        Assert.Equal(12, BitConverter.ToInt32(b, 13));
        Assert.Equal("~b/o 1 chaos", System.Text.Encoding.Unicode.GetString(b, 17, 24));
        Assert.Equal(a.Length + 4 + 24, b.Length);
    }

    [Fact]
    public void An_item_is_priced_into_a_merchants_tab_saved_with_its_note_and_sold_to_the_local_buyer()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, bought: [new(InstanceStashPoe2.TradeStash, "M")], items: [new(Main, 0, 0, Sword.Hash, 1)]);
        session.Tick(0);   // the offline sale: nothing listed yet
        uint sword = session.MainInventory.Single().Id;

        var moved = session.Handle(PriceAndMove(sword, "~b/o 25 transmute", Tab4, 3, 4), 1);

        Assert.Equal(["00DE", "00DE"], Ids(moved));
        Assert.Empty(session.MainInventory);
        var listed = Assert.Single(session.StashTab(4));
        Assert.Equal(((byte)3, (byte)4, "~b/o 25 transmute"), (listed.X, listed.Y, listed.Item.Note));
        Assert.Equal("~b/o 25 transmute", Assert.Single(saves.Stash.Last()).Note);

        // Repriced where it is (0x1bb), then unlisted (no note), then priced again.
        Assert.Equal(["00DE"], Ids(session.Handle(SetPrice(Tab4, listed.Id, "~b/o 2 wisdom"), 1)));
        Assert.Equal("~b/o 2 wisdom", session.StashTab(4).Single().Item.Note);
        session.Handle(SetPrice(Tab4, session.StashTab(4).Single().Id, null), 1);
        Assert.Null(session.StashTab(4).Single().Item.Note);
        session.Handle(SetPrice(Tab4, session.StashTab(4).Single().Id, "~b/o 50 transmute"), 1);

        // /merchant sell: the sword leaves the tab, 50 Transmutation Orbs (stacks of 40) arrive, 0x2e1 tells it.
        var sold = session.Handle(Chat("/merchant sell"), 1);
        Assert.Equal(["00DE", "00DE", "00DE", "02E1"], Ids(sold));
        Assert.Empty(session.StashTab(4));
        Assert.Equal(50, session.MainInventory.Where(e => e.Item.TypeHash == Transmute.Hash).Sum(e => e.Item.StackSize));
        var r = new LoginReader(sold[^1]);
        Assert.Equal((InstanceAsyncTradePoe2.SoldItemsId, (byte)0, 1u), (r.U16(), r.U8(), r.CompactUInt()));
        r.RawU64();
        Assert.Equal((Transmute.Hash, 50u, (byte)1), (r.U32(), r.U32(), r.U8()));
        r.Blob();
        Assert.Equal(1, r.U8());   // new: the notification
        Assert.Single(session.MerchantLedger.Sales);

        // Nothing left to sell: a chat line.
        Assert.Equal(["0018"], Ids(session.Handle(Chat("/merchant sell"), 1)));
    }

    [Fact]
    public void The_merchant_panels_own_requests_are_read_whole_and_never_move_currency()
    {
        SavedItem listed = new(Tab4, 0, 0, Sword.Hash, 1, Note: "~b/o 3 wisdom");
        var saves = new Saves();
        var session = InWorld(0, saves, bought: [new(InstanceStashPoe2.TradeStash, "M")], stash: [listed]);
        session.Tick(0);   // sold: three scrolls in the backpack, one history entry
        int saved = saves.Stash.Count;

        // The client's bytes on the 1.0 wire: the request (0x301), a withdrawal (0x305), then the next message.
        byte[] wire = Convert.FromHexString("030100" + "0305005087FCAF0000000300FF" + "030100");
        var messages = InstanceSessionPoe2.Split(wire, out int rest, Poe2WireIds.Client100);
        Assert.Equal(wire.Length, rest);
        Assert.Equal(["02E0", "02E4", "02E0"], Ids(messages));
        Assert.Empty(InstanceSessionPoe2.Split(wire.AsSpan(3, 12), out rest, Poe2WireIds.Client100));   // cut off: waits
        Assert.Equal(0, rest);

        foreach (var message in messages) session.Handle(message, 1);
        Assert.Equal(3, session.MainInventory.Single().Item.StackSize);
        Assert.Single(session.MerchantLedger.Sales);
        Assert.Equal(saved, saves.Stash.Count);
        Assert.Equal(["02E1"], Ids(session.Handle(messages[0], 1)));
    }

    [Fact]
    public void The_offline_sale_runs_once_at_the_first_tick_and_can_be_turned_off()
    {
        SavedItem listedSword = new(Tab4, 0, 0, Sword.Hash, 1, Note: "~b/o 3 wisdom");
        var session = InWorld(0, bought: [new(InstanceStashPoe2.TradeStash, "M")], stash: [listedSword]);
        Assert.Equal("~b/o 3 wisdom", session.StashTab(4).Single().Item.Note);   // restored with its note
        Assert.Contains("02E1", Ids(session.Tick(0)));
        Assert.DoesNotContain("02E1", Ids(session.Tick(1)));
        Assert.Equal(3, session.MainInventory.Single().Item.StackSize);

        var off = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: Types,
            stash: [listedSword], stashTabs: [new(InstanceStashPoe2.TradeStash, "M")], stashLayouts: Layouts) { MerchantSales = false };
        off.Handle(AreaGenerated, 0);
        Assert.DoesNotContain("02E1", Ids(off.Tick(0)));
        Assert.Single(off.StashTab(4));
    }

    [Fact]
    public void A_delayed_sale_pays_the_backpack_once_and_reopens_with_the_same_history()
    {
        var stocks = new Poe2VendorStockStore();
        var owner = Guid.NewGuid();
        IReadOnlyList<SavedItem> items = [.. Enumerable.Range(0, 60)
            .Select(i => new SavedItem(Main, (byte)(i % 12), (byte)(i / 12), Gem.Hash, 1))];
        IReadOnlyList<SavedItem> stash = [new(Tab4, 0, 0, Sword.Hash, 1, Note: "~b/o 3 wisdom")];
        int writes = 0;
        InstanceSessionPoe2 Enter(Guid id, string name, bool enabled = true)
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58),
                walkSpeed: 10, itemTypes: Types, items: items, stash: stash,
                onStashMove: (i, s) => { items = i; stash = s; writes++; },
                stashTabs: [new(InstanceStashPoe2.TradeStash, "M")], stashLayouts: Layouts)
            {
                VendorStocks = stocks.Of(id, name), MerchantSales = enabled, MerchantClock = () => 1234,
            };
            session.Handle(AreaGenerated, 0);
            return session;
        }

        var full = Enter(owner, "First");
        Assert.DoesNotContain("02E1", Ids(full.Tick(0)));
        Assert.Equal(0, writes);
        Assert.Empty(full.MerchantLedger.Sales);

        // Free a cell by depositing a gem into a regular tab. No automatic retry in this visit.
        full.Handle(QuickDeposit(0, full.MainInventory.First().Id), 1);
        Assert.Equal(1, writes);
        Assert.DoesNotContain("02E1", Ids(full.Tick(2)));
        var disabled = Enter(owner, "First", enabled: false);
        Assert.DoesNotContain("02E1", Ids(disabled.Tick(0)));
        Assert.Equal("~b/o 3 wisdom", Assert.Single(disabled.StashTab(4)).Item.Note);
        Assert.Empty(disabled.MerchantLedger.Sales);
        Assert.Equal(1, writes);

        var buyer = Enter(owner, "First");
        var listed = Assert.Single(buyer.StashTab(4)).Item;
        var sale = new InstanceAsyncTradePoe2.Sale(1234, Wisdom.Hash, 3, listed);
        var notification = Assert.Single(buyer.Tick(0), m => Convert.ToHexString(m, 0, 2) == "02E1");
        Assert.Equal(InstanceAsyncTradePoe2.SoldItems([sale], true), notification);
        Assert.Equal(2, writes);
        Assert.Equal(Gem.Hash, Assert.Single(stash).TypeHash);
        Assert.Equal(3, Assert.Single(items, i => i.TypeHash == Wisdom.Hash).Stack);

        var again = Enter(owner, "Renamed");
        Assert.DoesNotContain("02E1", Ids(again.Tick(0)));
        Assert.Empty(again.StashTab(4));
        Assert.Equal(3, Assert.Single(again.MainInventory, e => e.Item.TypeHash == Wisdom.Hash).Item.StackSize);
        Assert.Equal(InstanceAsyncTradePoe2.SoldItems([sale], false), again.Handle(Chat("/merchant"), 1)[0]);
        Assert.Equal(["0018"], Ids(again.Handle(Chat("/merchant sell"), 2)));
        Assert.Equal(2, writes);
        Assert.Empty(Enter(Guid.NewGuid(), "First").MerchantLedger.Sales);
    }

    // The client's value (0x1426fb140) of a unique: the base + UniqueGoldPrices' Price for its name word, then quality;
    // no row for the word: the base alone.
    [Fact]
    public void A_uniques_value_adds_its_unique_gold_price()
    {
        var ring = new Poe2Items.ItemType("Metadata/Items/Rings/Ring1", 1586, "Iron Ring", 5555, 1, 1, 1, 6000, ["Base", "Mods"]) { Gold = 100 };
        var uniques = new Poe2Uniques([new("Ring of Test", 77u, ring.Id, null, null, 1, null, null, null, false, [], Gold: 9091)]);
        var unique = Poe2Items.Create(ring) with { Rarity = ItemRarity.Unique, NameWords = [77u] };
        Assert.Equal(9191, Poe2Shops.ItemValue(unique, ring, Poe2ModTable.Empty, uniques: uniques));
        Assert.Equal(9191, Poe2Shops.ItemValue(unique with { Identified = false }, ring, Poe2ModTable.Empty, uniques: uniques));
        Assert.Equal(100, Poe2Shops.ItemValue(unique with { NameWords = [78u] }, ring, Poe2ModTable.Empty, uniques: uniques));    }

    [Fact]
    public void An_item_picked_up_from_a_merchants_tab_is_unlisted()
    {
        var session = InWorld(0, bought: [new(InstanceStashPoe2.TradeStash, "M")], stash: [new(Tab4, 0, 0, Sword.Hash, 1, Note: "~b/o 3 wisdom")]);
        session.Handle(GridPickUp(Tab4, session.StashTab(4).Single().Id), 1);
        Assert.Null(session.Held!.Item.Note);
    }

    [Fact]
    public void Splitting_a_merchant_stack_does_not_copy_its_price_onto_a_second_listing()
    {
        var session = InWorld(0, bought: [new(InstanceStashPoe2.TradeStash, "M")],
            stash: [new(Tab4, 0, 0, Transmute.Hash, 3, Note: "~b/o 2 wisdom")]);
        var listed = Assert.Single(session.StashTab(4));
        var split = new LoginWriter().U16(InstanceItemsPoe2.GridStackPickUpId).U8(0).U32(Tab4)
            .U32(listed.Id).U32(1).U8(0).U16(0).ToArray();
        Assert.NotEmpty(session.Handle(split, 1));
        Assert.NotEmpty(session.Handle(GridPlace(Tab4, 1, 0), 2));
        session.Handle(Chat("/merchant sell"), 3);
        Assert.Single(session.MerchantLedger.Sales);
        var paid = Assert.Single(session.SavedItems);
        Assert.Equal((Wisdom.Hash, 2), (paid.TypeHash, paid.Stack));
        var withdrawn = Assert.Single(session.SavedStash);
        Assert.Equal((Transmute.Hash, 1), (withdrawn.TypeHash, withdrawn.Stack));
        Assert.Null(withdrawn.Note);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_merchant_item_withdrawn_by_swap_or_bulk_has_no_price_when_quick_equipped(bool bulk)
    {
        var session = InWorld(0, bought: [new(InstanceStashPoe2.TradeStash, "M")],
            stash: [new(Tab4, 0, 0, Sword.Hash, 1, Note: "~b/o 3 wisdom")], items: [new(Main, 0, 0, Wisdom.Hash, 1)]);
        if (bulk)
        {
            var listed = Assert.Single(session.StashTab(4));
            Assert.NotEmpty(session.Handle(QuickWithdraw(0, listed.Id, InstanceStashPoe2.TradeKind | 0x80), 1));
        }
        else
        {
            Assert.NotEmpty(session.Handle(GridPickUp(Main, session.MainInventory.Single().Id), 1));
            Assert.NotEmpty(session.Handle(GridPlace(Tab4, 0, 0), 2));
            Assert.NotEmpty(session.Handle(GridPlace(Main, 0, 0), 3));
        }
        var sword = Assert.Single(session.MainInventory, e => e.Item.TypeHash == Sword.Hash);
        var equip = new LoginWriter().U16(InstanceItemsPoe2.QuickEquipId).U8(0).U8(0).U32(Main)
            .U32(sword.Id).U32(Poe2Equipment.Weapon1Row + 1).ToArray();
        Assert.Equal(Poe2Build.Is100, session.Handle(equip, 4).Count > 0);
        Assert.Empty(session.Handle(equip, 5));
        var worn = Assert.Single(session.SavedItems, e => e.TypeHash == Sword.Hash);
        Assert.Equal(Poe2Build.Is100 ? Poe2Equipment.Weapon1Row + 1u : Main, worn.InventoryId);
        Assert.Null(worn.Note);
        Assert.DoesNotContain(session.SavedStash, e => e.TypeHash == Sword.Hash);
    }

    [Fact]
    public void A_merchants_tab_bought_is_listed_in_the_trade_list_only()
    {
        var session = InWorld(1000, folders: [new("F", [0])], bought: [new(InstanceStashPoe2.TradeStash, "Old")]);

        var sent = session.Handle(Purchase("TradeStashTab", 50), 1);

        // No personal list (nothing changed there, so the folders need nothing either): the inventory and the trade list.
        Assert.Equal(["00DF", "014E", "014A", "0141"], Ids(sent));
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(Tab5, InstanceStashTabsPoe2.Slot(Layouts, InstanceStashPoe2.TradeStash)), sent[0]);
        Assert.Equal([Tab4, Tab5], ReadTabList(sent[1], InstanceStashPoe2.TradeKind).Select(t => t.Inventory));
    }

    [Fact]
    public void A_premium_tab_is_renamed_and_recoloured_and_a_normal_one_is_not()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, bought: [new(InstanceStashTabsPoe2.PremiumStash, "5"), new(InstanceStashTabsPoe2.NormalStash, "6")]);

        var renamed = session.Handle(Rename(4, " Maps "), 1);
        var coloured = session.Handle(Colour(4, 0x123456), 1);
        var refused = session.Handle(Rename(5, "Nope"), 1);

        Assert.Equal("Maps", ReadTabList(Assert.Single(renamed))[4].Name);
        Assert.Equal(0x123456u, ReadTabList(Assert.Single(coloured))[4].Colour);
        Assert.Equal("6", ReadTabList(Assert.Single(refused))[5].Name);   // the list puts the client's rename back
        Assert.Equal([new SavedStashTab(InstanceStashTabsPoe2.PremiumStash, "Maps", 0x123456), new(InstanceStashTabsPoe2.NormalStash, "6")],
            session.BoughtStashTabs);
        Assert.Equal(2, saves.Tabs.Count);
        Assert.All(saves.Tabs, s => Assert.Null(s.Points));          // a rename keeps the saved points
        Assert.Equal("1", ReadTabList(Assert.Single(session.Handle(Rename(0, "Free"), 1)))[0].Name);
    }

    [Fact]
    public void A_folder_is_renamed()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, folders: [new("Folder", [0])]);

        var tabs = ReadTabList(Assert.Single(session.Handle(Rename(InstanceStashPoe2.FolderIndex(0), "Mine"), 1)));

        Assert.Equal("Mine", tabs[4].Name);
        Assert.Equal("Mine", Assert.Single(Assert.Single(saves.Folders)).Name);
    }

    [Fact]
    public void The_rename_and_colour_messages_are_framed()
    {
        var rename = Rename(4, "Ab");
        Assert.Equal(2 + 1 + 1 + 2 + 8 + 2 + 2, rename.Length);   // the compact wide string: one byte per ASCII character
        var colour = Colour(4, 0xaabbcc);
        Assert.Equal(InstanceStashTabsPoe2.ColourTabLength, colour.Length);
        var split = InstanceSessionPoe2.Split([.. rename, .. colour], out int rest);
        Assert.Equal(rename.Length + colour.Length, rest);
        Assert.Equal(((byte)0, (ushort)4, 0ul, "Ab"), InstanceStashTabsPoe2.ReadRenameTab(split[0]));
        Assert.Equal(((byte)0, (ushort)4, 0ul, 0xaabbccu), InstanceStashTabsPoe2.ReadColourTab(split[1]));
        Assert.Null(InstanceStashTabsPoe2.ReadRenameTab(rename[..^1]));
    }

    [Fact]
    public void A_currency_tab_puts_each_currency_in_its_slot()
    {
        var saves = new Saves();
        var session = InWorld(100, saves, items: [new(Main, 0, 0, Wisdom.Hash, 5), new(Main, 1, 0, Sword.Hash, 1), new(Main, 3, 0, Transmute.Hash, 2)]);
        var sent = session.Handle(Purchase("CurrencyTab", 75), 1);
        Assert.Equal((53, 4), (sent[0][10], sent[0][11]));
        Assert.Equal("Currency", ReadTabList(sent[1])[4].Name);
        uint Id(Poe2Items.ItemType t) => session.MainInventory.Single(e => e.Item.TypeHash == t.Hash).Id;

        session.Handle(GridPickUp(Main, Id(Wisdom)), 1);
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(Tab4, 3, 2), 1)));        // dropped anywhere: its slot
        Assert.Contains(new SavedItem(Tab4, 14, 0, Wisdom.Hash, 5), saves.Stash.Last());

        session.Handle(GridPickUp(Main, Id(Transmute)), 1);
        session.Handle(GridPlace(Tab4, 27, 0), 1);                                            // a spare slot takes it there
        Assert.Contains(new SavedItem(Tab4, 27, 0, Transmute.Hash, 2), saves.Stash.Last());

        session.Handle(GridPickUp(Main, Id(Sword)), 1);
        Assert.Empty(session.Handle(GridPlace(Tab4, 5, 0), 1));                               // no slot of its own
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(Tab4, 26, 2), 1)));       // the crafting slot
        Assert.Contains(new SavedItem(Tab4, 25, 0, Sword.Hash, 1), saves.Stash.Last());
    }

    [Fact]
    public void Ctrl_click_into_a_currency_tab_goes_to_the_slot_then_a_spare_one()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, bought: [new(InstanceStashTabsPoe2.CurrencyStash, "Currency")],
            stash: [new(Tab4, 14, 0, Wisdom.Hash, 38)], items: [new(Main, 0, 0, Wisdom.Hash, 5), new(Main, 1, 0, Sword.Hash, 1)]);
        uint wisdom = session.MainInventory.Single(e => e.Item.TypeHash == Wisdom.Hash).Id;
        uint sword = session.MainInventory.Single(e => e.Item.TypeHash == Sword.Hash).Id;
        byte[] Deposit(uint item) => new LoginWriter().U16(InstanceStashPoe2.QuickDepositId).U8(0).U16(4).U32(item).U8(0).U16(0).U32(0).U32(0).ToArray();

        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Deposit(wisdom), 1)));   // 38 + 5 > 40: the spare slot
        Assert.Contains(new SavedItem(Tab4, 27, 0, Wisdom.Hash, 5), saves.Stash.Last());
        Assert.Empty(session.Handle(Deposit(sword), 1));                           // a sword has no slot
    }

    [Fact]
    public void The_layouts_file_loads_and_a_wave_57_file_still_does()
    {
        string file = Path.Combine(Path.GetTempPath(), $"stash-layouts-{Guid.NewGuid():N}.json");
        try
        {
            // Lines of scripts/re/poe2/stash_layouts.py's output on build 26744644.
            File.WriteAllText(file, """
                {"types": [
                 {"row":0,"id":"NormalStash","width":12,"height":12},
                 {"row":23,"id":"AbyssStash","width":12,"height":3}
                ],
                "shop": [
                 {"id":"AbyssTab","type":23},
                 {"id":"StashTab","type":0}
                ],
                "slots": {
                 "23": [
                  {"x":0,"y":0,"id":"Metadata/Items/Currency/OmenOnAbyssRerollOptions","item":"Metadata/Items/Currency/OmenOnAbyssRerollOptions","width":1,"height":1},
                  {"x":0,"y":2,"id":"Metadata/Items/Currency/Abyss/AbyssPinnacleKey","item":"Metadata/Items/Currency/Abyss/AbyssPinnacleKey","width":1,"height":1}
                 ]
                },
                "holds": {
                 "23": ["Metadata/Items/Currency/Abyss/AbyssPinnacleKey","Metadata/Items/Currency/OmenOnAbyssRerollOptions"]
                }}
                """);
            var layouts = Poe2StashLayouts.Load(file);
            Assert.Equal((byte)23, layouts.ShopType("AbyssTab"));
            Assert.Equal((12, 3), layouts.Size(23));
            Assert.Equal((0, 2), layouts.SlotOf(23, "Metadata/Items/Currency/Abyss/AbyssPinnacleKey") is { } s ? (s.X, s.Y) : (-1, -1));
            Assert.True(layouts.Holds(23, "Metadata/Items/Currency/OmenOnAbyssRerollOptions"));
            Assert.False(layouts.Holds(23, Sword.Id));
            Assert.True(layouts.Holds(0, Sword.Id));

            File.WriteAllText(file, """
                {"types": [
                 {"row":3,"id":"CurrencyStash","width":53,"height":4}
                ],
                "currency": [
                 {"slot":14,"id":"Metadata/Items/Currency/CurrencyIdentification","item":"Metadata/Items/Currency/CurrencyIdentification","width":1,"height":1}
                ]}
                """);
            var old = Poe2StashLayouts.Load(file);
            Assert.Equal(14, old.CurrencySlotOf(Wisdom.Id)?.X);
            Assert.Null(old.ShopType("CurrencyTab"));   // no shop list: write the file again to buy tabs
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void The_products_and_sizes_come_from_the_data()
    {
        Assert.Equal(new InstanceStashTabsPoe2.Product("RelicTab", InstanceStashTabsPoe2.RelicStash, 1), InstanceStashTabsPoe2.Find(Layouts, "RelicTab"));
        Assert.Null(InstanceStashTabsPoe2.Find(Layouts, "QuadTabBundle"));                 // a bundle is a bundle
        Assert.Null(InstanceStashTabsPoe2.Find(Poe2StashLayouts.Empty, "PremiumStashTab")); // no data, no tab
        Assert.Equal((12, 12), InstanceStashTabsPoe2.Size(Layouts, InstanceStashTabsPoe2.PremiumStash));
        Assert.Equal((250, 2), InstanceStashTabsPoe2.Size(Layouts, InstanceStashTabsPoe2.GemStash));
        Assert.Equal((12, 12), InstanceStashTabsPoe2.Size(Poe2StashLayouts.Empty, InstanceStashTabsPoe2.GemStash));
        Assert.Equal("Gem", InstanceStashTabsPoe2.DefaultName(Layouts, InstanceStashTabsPoe2.GemStash, 9));
        Assert.Equal("10", InstanceStashTabsPoe2.DefaultName(Layouts, InstanceStashTabsPoe2.PremiumStash, 9));
        Assert.False(InstanceStashTabsPoe2.IsPremium(InstanceStashTabsPoe2.NormalStash));
        Assert.True(InstanceStashTabsPoe2.IsPremium(InstanceStashTabsPoe2.CurrencyStash));
    }

    // Every tab type the shop sells (ShopItemToStashId): bought, listed with its type and its StashType size, saved, and
    // back after a relog with an item in it where the type takes one.
    [Theory]
    [InlineData("StashTab", InstanceStashTabsPoe2.NormalStash, 12, 12)]
    [InlineData("PremiumStashTab", InstanceStashTabsPoe2.PremiumStash, 12, 12)]
    [InlineData("TradeStashTab", (byte)2, 12, 12)]
    [InlineData("CurrencyTab", InstanceStashTabsPoe2.CurrencyStash, 53, 4)]
    [InlineData("UniqueTab", (byte)4, 146, 4)]
    [InlineData("MapTab", (byte)5, 12, 8)]
    [InlineData("PremiumQuadTab", InstanceStashTabsPoe2.QuadStash, 24, 24)]
    [InlineData("FragmentTab", InstanceStashTabsPoe2.FragmentStash, 18, 6)]
    [InlineData("GemTab", InstanceStashTabsPoe2.GemStash, 250, 2)]
    [InlineData("AbyssTab", InstanceStashTabsPoe2.AbyssStash, 12, 3)]
    [InlineData("RelicTab", InstanceStashTabsPoe2.RelicStash, 12, 12)]
    public void Every_tab_type_is_bought_listed_saved_and_back_after_a_relog(string item, byte type, int width, int height)
    {
        var saves = new Saves();
        var session = InWorld(1000, saves);

        var sent = session.Handle(Purchase(item, 50), 1);

        Assert.Equal(["00DF", "014E", "014A", "0141"], Ids(sent));
        Assert.Equal((width, height), (sent[0][10], sent[0][11]));
        // A Merchant's tab is listed in the trade list (kind 2), every other type in the personal one.
        Assert.Equal(type, type == InstanceStashPoe2.TradeStash ? Assert.Single(ReadTabList(sent[1], InstanceStashPoe2.TradeKind)).Type
            : ReadTabList(sent[1])[4].Type);
        var (tabs, points) = saves.Tabs.Single();
        Assert.Equal(type, Assert.Single(tabs).Type);
        Assert.Equal(950u, points);

        var again = InWorld(950, bought: tabs);
        Assert.Equal(5, again.StashTabCount);
        Assert.Equal(type, again.BoughtStashTabs.Single().Type);
        var inventories = again.EnterWorld().Single(m => m.Length > 2 && m[1] == InstanceInventoriesPoe2.AddInventoryId);
        int at = (InstanceInventoriesPoe2.PlayerDefaults.Length + InstanceStashPoe2.TabCount) * InstanceInventoriesPoe2.AddInventoryLength;
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(Tab4, InstanceStashTabsPoe2.Slot(Layouts, type)), inventories[at..]);
    }

    // The stash panel's rebuild (0x140b38d30) groups a list's records by index: a tab in no folder by its own index, the
    // tabs in a folder by the folder's. It keeps the button an index already has, whatever the group now is, so a key that
    // is a folder in one list and a tab in the next keeps its folder button (the tab is never shown).
    static Dictionary<ushort, bool> PanelGroups(byte[] list)
    {
        var groups = new Dictionary<ushort, bool>();   // index → is a folder
        var records = ReadTabList(list);
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].Type == InstanceStashPoe2.Folder) continue;
            if (records[i].Parent == InstanceStashPoe2.NoFolder) groups[(ushort)i] = false;
            else groups[records[i].Parent] = true;
        }
        return groups;
    }

    static void AssertNoButtonChangesKind(Dictionary<ushort, bool> before, IEnumerable<byte[]> lists)
    {
        foreach (var list in lists)
        {
            var after = PanelGroups(list);
            foreach (var (key, folder) in after)
                if (before.TryGetValue(key, out bool was)) Assert.Equal(was, folder);
            before = after;
        }
    }

    [Theory]
    [InlineData("CurrencyTab", InstanceStashTabsPoe2.CurrencyStash)]
    [InlineData("MapTab", (byte)5)]
    [InlineData("UniqueTab", (byte)4)]
    [InlineData("FragmentTab", InstanceStashTabsPoe2.FragmentStash)]
    [InlineData("AbyssTab", InstanceStashTabsPoe2.AbyssStash)]
    [InlineData("GemTab", InstanceStashTabsPoe2.GemStash)]
    [InlineData("PremiumStashTab", InstanceStashTabsPoe2.PremiumStash)]
    [InlineData("StashTab", InstanceStashTabsPoe2.NormalStash)]
    public void A_tab_bought_with_folders_gets_its_own_button(string item, byte type)
    {
        // Live 2026-12-01: each free tab in a folder of its own (tab 0's folder made last), then a Currency tab bought.
        SavedStashFolder[] folders = [new("A", [1]), new("B", [2]), new("C", [3]), new("D", [0])];
        var session = InWorld(1000, folders: folders);
        var entry = InstanceStashPoe2.TabList(InstanceStashPoe2.Tabs(folders));

        var sent = session.Handle(Purchase(item, 75), 1);

        Assert.Equal(["00DF", "014E", "014E", "014A", "0141"], Ids(sent));
        // First every tab out of its folder and no folder: the folder buttons at 4 … 7 go.
        var without = ReadTabList(sent[1]);
        Assert.Equal(InstanceStashPoe2.TabCount, without.Count);
        Assert.All(without, t => Assert.Equal(InstanceStashPoe2.NoFolder, t.Parent));
        Assert.All(without, t => Assert.NotEqual(InstanceStashPoe2.Folder, t.Type));
        // Then the whole list: the new tab at 4 on its own, the folders after it.
        var tabs = ReadTabList(sent[2]);
        Assert.Equal(9, tabs.Count);
        Assert.Equal((Tab4, type, InstanceStashPoe2.NoFolder), (tabs[4].Inventory, tabs[4].Type, tabs[4].Parent));
        Assert.Equal([(ushort)8, 5, 6, 7], tabs.Take(4).Select(t => t.Parent));
        Assert.All(tabs.Skip(5), t => Assert.Equal(InstanceStashPoe2.Folder, t.Type));
        Assert.Equal(StashListAfter(session), sent[2]);
        AssertNoButtonChangesKind(PanelGroups(entry), [sent[1], sent[2]]);
        Assert.False(PanelGroups(sent[2])[4]);
    }

    static byte[] StashListAfter(InstanceSessionPoe2 session) =>
        InstanceStashPoe2.TabList(InstanceStashPoe2.Tabs(session.StashFolders, session.BoughtStashTabs));

    [Fact]
    public void A_bundle_bought_with_a_folder_gets_its_tabs_their_own_buttons()
    {
        SavedStashFolder[] folders = [new("F", [0, 2])];
        var session = InWorld(1000, folders: folders, bought: [new(InstanceStashTabsPoe2.PremiumStash, "P")]);
        var entry = InstanceStashPoe2.TabList(InstanceStashPoe2.Tabs(folders, session.BoughtStashTabs));

        var sent = session.Handle(Purchase("QuadTabBundle", 500), 1);

        Assert.Equal(["00DF", "00DF", "00DF", "00DF", "014E", "014E", "014A", "0141"], Ids(sent));
        Assert.Equal(5, ReadTabList(sent[4]).Count);   // the five tabs it had, in no folder
        AssertNoButtonChangesKind(PanelGroups(entry), [sent[4], sent[5]]);
        Assert.Equal((ushort)9, ReadTabList(sent[5])[0].Parent);
    }

    [Fact]
    public void Without_folders_a_bought_tab_is_listed_once()
    {
        var session = InWorld(1000);
        Assert.Equal(["00DF", "014E", "014A", "0141"], Ids(session.Handle(Purchase("CurrencyTab", 75), 1)));
    }

    [Fact]
    public void A_bundle_with_tabs_and_a_cosmetic_grants_all_of_it_before_its_result()
    {
        var saves = new Saves();
        var session = InWorld(1000, saves);

        var sent = session.Handle(Purchase("ExilesStashBundleAncients", 605), 1);

        Assert.Equal(["00DF", "00DF", "014E", "0227", "0227", "014A", "0141"], Ids(sent));
        Assert.Equal([InstanceStashTabsPoe2.CurrencyStash, InstanceStashTabsPoe2.AbyssStash], session.BoughtStashTabs.Select(t => t.Type));
        Assert.Equal([1234u], session.OwnedMicrotransactions);
        Assert.Equal(395u, session.ShopPoints);
        Assert.Equal(395u, saves.Tabs.Single().Points);
    }

    [Fact]
    public void A_special_tab_takes_only_what_it_holds_and_the_map_tab_nothing()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, bought: [new(InstanceStashTabsPoe2.GemStash, "Gem"), new(5, "Map")],
            items: [new(Main, 0, 0, Gem.Hash, 1), new(Main, 1, 0, Sword.Hash, 1)]);
        uint Id(Poe2Items.ItemType t) => session.MainInventory.Single(e => e.Item.TypeHash == t.Hash).Id;

        session.Handle(GridPickUp(Main, Id(Sword)), 1);
        Assert.Empty(session.Handle(GridPlace(Tab4, 3, 0), 1));                    // a sword is not a gem
        Assert.Empty(session.Handle(GridPlace(Tab5, 0, 0), 1));                    // the map tab is not laid out
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(Main, 1, 0), 1)));
        session.Handle(GridPickUp(Main, Id(Gem)), 1);
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(Tab4, 40, 1), 1)));   // anywhere on the gem tab
        Assert.Contains(new SavedItem(Tab4, 40, 1, Gem.Hash, 1), saves.Stash.Last());
    }

    [Fact]
    public void A_slotted_tab_with_rows_puts_an_item_in_its_cell()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, bought: [new(InstanceStashTabsPoe2.AbyssStash, "Abyss"), new(InstanceStashTabsPoe2.FragmentStash, "Fragment")],
            items: [new(Main, 0, 0, Omen.Hash, 3), new(Main, 2, 0, Key.Hash, 1)]);
        uint Id(Poe2Items.ItemType t) => session.MainInventory.Single(e => e.Item.TypeHash == t.Hash).Id;
        byte[] Deposit(ushort tab, uint item) => new LoginWriter().U16(InstanceStashPoe2.QuickDepositId).U8(0).U16(tab).U32(item).U8(0).U16(0).U32(0).U32(0).ToArray();

        session.Handle(GridPickUp(Main, Id(Omen)), 1);
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(Tab4, 7, 2), 1)));   // dropped anywhere: (1, 1)
        Assert.Contains(new SavedItem(Tab4, 1, 1, Omen.Hash, 3), saves.Stash.Last());
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Deposit(5, Id(Key)), 1)));    // Ctrl + click: the 2 × 2 slot
        Assert.Contains(new SavedItem(Tab5, 0, 2, Key.Hash, 1), saves.Stash.Last());
    }

    [Fact]
    public async Task Auth_saves_the_tabs_with_the_points_or_alone_and_resolve_returns_them()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"tabs-auth-{Guid.NewGuid():N}");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var peer = await listener.AcceptTcpClientAsync();
        var db = new SaveDatabase(Path.Combine(folder, "saves.db"));
        try
        {
            var accounts = new AccountService(new SqliteAccountStore(db));
            var account = accounts.Register("TabsAccount", "pw1234").Value!;
            accounts.CreateCharacter(account.Id, "TabsProbe", CharacterClass.Witch);
            accounts.SetShop("TabsProbe", 100, []);
            var directory = new InstanceDirectory(new InstanceRegistry(), accounts);
            InstanceDirectory.LoginLink? link = null;
            var session = new LoginServerSession(accounts) { Assign = s => directory.AssignStart(s, link!) };
            link = new InstanceDirectory.LoginLink(peer.GetStream(), session.Keyring.Ciphers(1), session, "test", LoginDialect.Poe2V100);
            session.Handle(new AccountLogin(2, account.Name, new byte[32], AccountService.ClientPasswordDigest("pw1234"),
                new byte[32], false, false, 0x40, 0));
            var info = Assert.IsType<InstanceInfoPoe2>(Assert.Single(session.Handle(new PlayPoe2(0, [new(0, 0)]))));

            var bought = directory.Handle(new() { Op = "set_stash_tabs", Ticket = info.U32_38,
                StashTabs = [new(InstanceStashTabsPoe2.PremiumStash, "5")], StashTabPoints = 60 });
            var renamed = directory.Handle(new() { Op = "set_stash_tabs", Ticket = info.U32_38,
                StashTabs = [new(InstanceStashTabsPoe2.PremiumStash, "Maps", 7)] });
            var resolved = directory.Handle(new() { Op = "resolve", Ticket = info.U32_38 });

            Assert.True(bought.Ok);
            Assert.True(renamed.Ok);
            Assert.Equal(60u, resolved.ShopPoints);                  // the rename kept the purchase's points
            Assert.Equal([new SavedStashTab(InstanceStashTabsPoe2.PremiumStash, "Maps", 7)], resolved.StashTabs);
            Assert.False(accounts.SetStashTabs("Nobody", [], null).Ok);
        }
        finally
        {
            db.Dispose();
            Directory.Delete(folder, recursive: true);
        }
    }
}
