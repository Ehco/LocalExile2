using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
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
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
        { [Wisdom.Id] = Wisdom, [Transmute.Id] = Transmute, [Sword.Id] = Sword };

    // A part of CurrencyStashTabLayout: Transmutation at slot 0, Wisdom at 14, the crafting slot at 25 (2 × 4), Generic1 at 27.
    static readonly Poe2StashLayouts Layouts = new([
        new(0, Transmute.Id, Transmute.Id, 1, 1), new(14, Wisdom.Id, Wisdom.Id, 1, 1),
        new(25, Poe2StashLayouts.CraftingSlot, null, 2, 4), new(27, "Generic1", null, 1, 1)]);

    static byte[] Purchase(string item, uint price, bool guild = false) =>
        new LoginWriter().U16(InstanceShopPoe2.PurchaseId).U8(0).WStr(item).WStr("").U32(price).U8((byte)(guild ? 1 : 0)).ToArray();

    static byte[] Rename(ushort tab, string name) =>
        new LoginWriter().U16(InstanceStashTabsPoe2.RenameTabId).U8(0).U8(0).U16(tab).U32(0).U32(0).WStr(name).ToArray();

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
            stashTabs: bought, onStashTabs: saves is null ? null : (t, p) => saves.Tabs.Add((t, p)))
        { StashLayouts = Layouts };
        session.SetUpShop(points, null, Poe2Microtransactions.Empty, null);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static IReadOnlyList<(uint Inventory, string Name, byte Flags, ushort Parent, byte Type, uint Colour)> ReadTabList(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceStashPoe2.TabListId, r.U16());
        Assert.Equal(0, r.U8());   // route
        Assert.Equal(0, r.U8());   // personal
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

        Assert.Equal(["00DF", "014E", "0141", "014A"], Ids(sent));
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(Tab4, InstanceStashTabsPoe2.Slot(InstanceStashTabsPoe2.PremiumStash)), sent[0]);
        Assert.Equal("00DF" + "00" + "00" + "00000804" + "11" + "1A" + "0C" + "0C" + "00" + "00", Convert.ToHexString(sent[0]));
        var tabs = ReadTabList(sent[1]);
        Assert.Equal(5, tabs.Count);
        Assert.Equal((Tab4, "5", (byte)InstanceStash.TabFlags.Premium, InstanceStashPoe2.NoFolder, InstanceStashTabsPoe2.PremiumStash, 0u), tabs[4]);
        Assert.Equal(InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.Success), sent[2]);
        Assert.Equal(InstanceShopPoe2.Balance(60), sent[3]);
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

        Assert.Equal(["00DF", "00DF", "00DF", "00DF", "014E", "0141", "014A"], Ids(sent));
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
    [InlineData("MapTab", 150u, false, 1000u, InstanceShopPoe2.DoesNotExist)]          // not granted yet
    [InlineData("UpgradeToPremiumStashTab", 15u, false, 1000u, InstanceShopPoe2.DoesNotExist)]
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
        Assert.Equal([.. InstanceInventoriesPoe2.AddInventory(Tab4, InstanceStashTabsPoe2.Slot(InstanceStashTabsPoe2.PremiumStash)),
            .. InstanceInventoriesPoe2.AddInventory(Tab5, InstanceStashTabsPoe2.Slot(InstanceStashTabsPoe2.QuadStash))], inventories[at..]);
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
    public void Every_granted_product_is_in_the_cached_catalogue_shape()
    {
        Assert.Equal(7, InstanceStashTabsPoe2.Products.Count);
        Assert.All(InstanceStashTabsPoe2.Products, p => Assert.DoesNotContain(p.Id, InstanceStashTabsPoe2.NotGranted));
        Assert.Equal((12, 12), InstanceStashTabsPoe2.Size(InstanceStashTabsPoe2.PremiumStash));
        Assert.False(InstanceStashTabsPoe2.IsPremium(InstanceStashTabsPoe2.NormalStash));
        Assert.True(InstanceStashTabsPoe2.IsPremium(InstanceStashTabsPoe2.CurrencyStash));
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
            link = new InstanceDirectory.LoginLink(peer.GetStream(), session.Keyring.Ciphers(1), session, "test");
            session.Handle(new AccountLogin(2, account.Name, new byte[32], AccountService.ClientPasswordDigest("pw1234"),
                new byte[32], false, false, 0x40, 0));
            var info = Assert.IsType<InstanceInfo>(Assert.Single(session.Handle(new U8U32(0, 0))));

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
