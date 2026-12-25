using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The Fragment, Breach and Relic tabs' pages, the special tabs' own InventoryType, the drop on a sub-stash by its
/// key (C→S 0x2d) and one of every special tab for an account (Game_POE2_ALL_STASH_TABS).</summary>
public partial class SubStashesPoe2Tests
{
    const byte Fragment = Poe2StashLayouts.FragmentStash, Relic = Poe2StashLayouts.RelicStash;

    static readonly Poe2Items.ItemType Splinter = new("Metadata/Items/MapFragments/Splinter", 900, "Splinter", 0x2001, 1, 1, 1, 600, ["Base", "Stack"], 10);
    static readonly Poe2Items.ItemType Tablet = new("Metadata/Items/TowerAugment/GenericAugment", 901, "Precursor Tablet", 0x2002, 1, 1, 1, 601, ["Base", "Mods"]);
    static readonly Poe2Items.ItemType BreachTablet = new("Metadata/Items/TowerAugment/BreachAugment", 902, "Breach Tablet", 0x2003, 1, 1, 1, 602, ["Base", "Mods"]);
    static readonly Poe2Items.ItemType Urn = new("Metadata/Items/Relics/SanctumRelic1x2", 903, "Urn Relic", 0x2004, 1, 2, 1, 603, ["Base", "Mods"]);
    static readonly Poe2Items.ItemType OddRelic = new("Metadata/Items/Relics/SanctumSpecialRelic1", 904, "Odd Relic", 0x2005, 1, 1, 1, 604, ["Base", "Mods"]);
    static readonly Dictionary<string, Poe2Items.ItemType> PageTypes =
        new[] { Splinter, Tablet, BreachTablet, Urn, OddRelic, Wisdom }.ToDictionary(t => t.Id);

    static Poe2StashLayouts PageLayouts(bool all = false) => new(
        [new(0, "NormalStash", 12, 12), new(3, "CurrencyStash", 53, 4, 18), new(Fragment, "FragmentStash", 18, 6, 22), new(Relic, "RelicStash", 12, 12, 72)],
        [("FragmentTab", Fragment), ("RelicTab", Relic)],
        new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.Slot>>
        {
            [3] = [new(14, Wisdom.Id, Wisdom.Id, 1, 1)], [Fragment] = [new(2, Splinter.Id, Splinter.Id, 1, 1)],
        },
        new Dictionary<byte, IReadOnlySet<string>>
        {
            [3] = new HashSet<string> { Wisdom.Id }, [Fragment] = new HashSet<string> { Splinter.Id, Tablet.Id, BreachTablet.Id },
            [Relic] = new HashSet<string> { Urn.Id, OddRelic.Id },
        },
        subGroups: new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.SubGroup>>
        {
            [Fragment] =
            [
                new(1, 0, "Tablets", new HashSet<string> { Tablet.Id }), new(1, 2, "Unique Tablets", new HashSet<string>(), true),
                new(1, 3, "Breach Tablets", new HashSet<string> { BreachTablet.Id }),
            ],
            [Relic] = [new(1, 0, "1x2", new HashSet<string> { Urn.Id }), new(1, 7, "Unique", new HashSet<string>(), true)],
        })
    { GivenTabs = all ? Poe2StashLayouts.SpecialTabs : [] };

    static InstanceSessionPoe2 PageWorld(IEnumerable<SavedItem>? items = null, Saves? saves = null, IEnumerable<SavedItem>? stash = null,
        IEnumerable<SavedStashTab>? bought = null, bool all = false, IEnumerable<SavedStashFolder>? folders = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: PageTypes,
            items: items, stash: stash, onStashMove: saves is null ? null : (_, s) => saves.Stash.Add(s), stashFolders: folders,
            stashTabs: bought ?? [new(Fragment, "Fragment"), new(Relic, "Relic")], onStashTabs: saves is null ? null : (t, p) => { Assert.Null(p); saves.Tabs.Add(t); },
            stashLayouts: PageLayouts(all));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static ulong Key(byte group, int page) => Poe2StashLayouts.GroupKey(1, group, page);
    static uint MainId(InstanceSessionPoe2 s, Poe2Items.ItemType t) => s.MainInventory.Single(e => e.Item.TypeHash == t.Hash).Id;
    static SavedItem In(Poe2Items.ItemType t, byte x, byte rarity = 0) => new(Main, x, 0, t.Hash, 1, Rarity: rarity);

    static byte[] DropOnKey(byte kind, ushort tab, ulong key, uint x, uint y) =>
        new LoginWriter().U16(InstanceItemsPoe2.SubStashPlaceId).U8(0).U8(kind).U16(tab).RawU64(key).U32(x).U32(y).ToArray();

    [Fact]
    public void A_page_key_holds_the_kind_the_group_and_the_page_in_the_top_byte()
    {
        Assert.Equal(0x0500_0000_0000_0031UL, Key(3, 5));
        Assert.Equal(0x12UL, Poe2StashLayouts.GroupKey(2, 1, 0));
        var keys = PageLayouts().SubStashKeys(Fragment);
        Assert.Equal(18, keys.Count);
        Assert.Equal((Key(2, 1), "2", 7), keys[7]);
        Assert.Equal((12, 8), PageLayouts().SubStashSize(Fragment));
        Assert.Equal((53, 4), PageLayouts().SubStashSize(3));
    }

    [Fact]
    public void Each_tab_and_its_pages_carry_the_types_own_inventory_kind()
    {
        var hex = Convert.ToHexString(PageWorld().EnterWorld().Single(m => m.Length > 2 && m[1] == InstanceInventoriesPoe2.AddInventoryId));
        Assert.Contains("00DF0000" + "00000804" + "161A1206" + "00" + "00", hex);                              // Fragment: 22, 18 × 6
        Assert.Contains("00DF0000" + "00010400" + "161A0C08" + "08" + "0100000000000000" + "00", hex);         // its first page: 22, 12 × 8
        Assert.Contains("00DF0000" + "00010501" + "481A0C08" + "08" + "0100000000000001" + "00", hex);         // Relic's second page
        Assert.Contains("00DF0000" + "00000800" + "111A0C0C", hex);                                            // a free tab keeps 17
    }

    [Fact]
    public void Ctrl_click_puts_a_tablet_on_a_page_of_its_group_and_a_slotted_item_in_its_slot()
    {
        const uint word = 0x7001;
        var before = Poe2Uniques.Current;
        Poe2Uniques.Current = new([new("Test Tablet", word, BreachTablet.Id, 602, "Tablet", 1, null, "jewel", null, false, [])]);
        try { Run(); }
        finally { Poe2Uniques.Current = before; }

        void Run()
        {
            var saves = new Saves();
            var s = PageWorld([In(Splinter, 0), In(Tablet, 1), In(BreachTablet, 2, (byte)ItemRarity.Unique) with { Name = [word] }], saves);
            foreach (var t in new[] { Splinter, Tablet, BreachTablet })
                Assert.Equal(["00DE", "00DE"], Ids(s.Handle(Deposit(FirstBought, MainId(s, t)), 1)));

            Assert.Equal((2, 0), s.StashTab(4).Select(e => ((int)e.X, (int)e.Y)).Single());
            Assert.Equal(Tablet.Hash, Assert.Single(s.SubStashItems(4, Key(0, 0))).Item.TypeHash);
            var unique = Assert.Single(s.SubStashItems(4, Key(2, 0)));             // a unique tablet of any base: the unique pages
            Assert.Equal(BreachTablet.Hash, unique.Item.TypeHash);
            Assert.Equal(["00DE", "00DE"], Ids(s.Handle(Withdraw(FirstBought, unique.Id), 1)));   // by the tab: the id names the page
            Assert.Empty(s.SubStashItems(4, Key(2, 0)));
            Assert.Equal(["00DE", "00DE"], Ids(s.Handle(Withdraw(FirstBought, s.StashTab(4).Single().Id), 1)));

            var again = PageWorld(stash: saves.Stash.Last());
            Assert.Equal(Tablet.Hash, Assert.Single(again.SubStashItems(4, Key(0, 0))).Item.TypeHash);
        }
    }

    [Fact]
    public void A_drop_goes_to_its_page_by_inventory_by_key_or_from_the_tab_and_no_other_page_takes_it()
    {
        var s = PageWorld([In(Tablet, 0)]);
        void Hold() { s.Handle(GridPickUp(Main, MainId(s, Tablet)), 1); Assert.NotNull(s.Held); }
        void Back(uint id) => Assert.Equal(["00DE", "00DE"], Ids(s.Handle(Withdraw(FirstBought, id), 1)));

        Hold();
        Assert.Empty(s.Handle(GridPlace(InstanceStashPoe2.SubStashInventoryId(4, 12), 0, 0), 1));   // a Breach Tablet page
        Assert.Empty(s.Handle(DropOnKey(0, FirstBought, Key(3, 0), 0, 0), 1));
        Assert.Empty(s.Handle(DropOnKey(0, FirstBought, Key(0, 9), 0, 0), 1));                      // no such page
        Assert.Equal(["00DE", "00DE"], Ids(s.Handle(DropOnKey(0, FirstBought, Key(0, 4), 11, 7), 1)));
        var there = Assert.Single(s.SubStashItems(4, Key(0, 4)));
        Assert.Equal((11, 7), (there.X, there.Y));

        Back(there.Id); Hold();
        Assert.Equal(["00DE", "00DE"], Ids(s.Handle(GridPlace(InstanceStashPoe2.SubStashInventoryId(4, 1), 3, 2), 1)));
        there = Assert.Single(s.SubStashItems(4, Key(0, 1)));

        Back(there.Id); Hold();
        Assert.Equal(["00DE", "00DE"], Ids(s.Handle(DropOnKey(0, FirstBought, 0, 5, 5), 1)));      // on the tab: its first page
        Assert.Single(s.SubStashItems(4, Key(0, 0)));
        Assert.Empty(s.StashTab(4));
    }

    [Fact]
    public void The_drop_by_key_is_22_bytes_and_does_not_stop_the_messages_after_it()
    {
        byte[] drop = DropOnKey(0, 7, Key(3, 5), 11, 7), next = Request(2);
        Assert.Equal(InstanceItemsPoe2.SubStashPlaceLength, drop.Length);
        Assert.Equal(((byte)0, (ushort)7, Key(3, 5), 11u, 7u), InstanceItemsPoe2.ReadSubStashPlace(drop));
        var split = InstanceSessionPoe2.Split([.. drop, .. next], out int rest);
        Assert.Equal([drop, next], split);
        Assert.Equal(drop.Length + next.Length, rest);
    }

    [Fact]
    public void A_relic_tab_keeps_relics_on_its_pages_only()
    {
        // Saved in the tab's own inventory before it had pages: moved to the first page of its size.
        var s = PageWorld([In(OddRelic, 0), In(Urn, 1)], stash: [new(0x805, 7, 7, Urn.Hash, 1)]);
        Assert.Empty(s.StashTab(5));
        Assert.Equal((0, 0), s.SubStashItems(5, Key(0, 0)).Select(e => ((int)e.X, (int)e.Y)).Single());

        Assert.Empty(s.Handle(Deposit(5, MainId(s, OddRelic)), 1));             // no page takes it, and the front page cannot show it
        Assert.Equal(["00DE", "00DE"], Ids(s.Handle(Deposit(5, MainId(s, Urn), Key(0, 2)), 1)));    // the page shown
        Assert.Single(s.SubStashItems(5, Key(0, 2)));
    }

    [Fact]
    public void A_full_group_refuses_the_item_and_nothing_moves()
    {
        var full = Enumerable.Range(0, 6 * 12 * 8).Select(i => new SavedItem(InstanceStashPoe2.SubStashInventoryId(4, i / 96),
            (byte)(i % 96 % 12), (byte)(i % 96 / 12), Tablet.Hash, 1));
        var s = PageWorld([In(Tablet, 0)], stash: full);
        Assert.Empty(s.Handle(Deposit(FirstBought, MainId(s, Tablet)), 1));
        s.Handle(GridPickUp(Main, MainId(s, Tablet)), 1);
        Assert.Empty(s.Handle(GridPlace(Tab4, 0, 0), 1));
        Assert.NotNull(s.Held);
    }

    [Fact]
    public void An_account_gets_the_special_tabs_it_lacks_once_after_its_own()
    {
        var saves = new Saves();
        SavedStashTab mine = new(Relic, "Mine", 0xff112233);
        var folder = new SavedStashFolder("F", [1, 4]);
        var s = PageWorld(saves: saves, bought: [mine], all: true, folders: [folder], stash: [new(InstanceStashPoe2.SubStashInventoryId(4, 0), 2, 0, Urn.Hash, 1)]);

        Assert.Equal([mine, new(3, "Currency"), new(Fragment, "Fragment")], s.BoughtStashTabs);
        Assert.Equal(s.BoughtStashTabs, Assert.Single(saves.Tabs));             // one save, the points untouched
        Assert.Single(s.SubStashItems(4, Key(0, 0)));                            // the items and folders keep their tabs
        Assert.Equal([1, 4], Assert.Single(s.StashFolders).Tabs);

        var next = new Saves();
        var again = PageWorld(saves: next, bought: saves.Tabs[0], all: true);
        Assert.Equal(saves.Tabs[0], again.BoughtStashTabs);
        Assert.Empty(next.Tabs);
        Assert.Equal([mine], PageWorld(bought: [mine]).BoughtStashTabs);        // off: nothing is given
    }

    [Fact]
    public void The_special_tabs_are_those_the_client_supports()
    {
        // StashAvailabilities `_1` 1 (6, 12, 13, 14) and the PC-bang types stay out, and so do the general and trade tabs.
        Assert.Equal([3, 4, 5, 8, 9, 15, 17, 18, 19, 20, 21, 22, 23, 24], Poe2StashLayouts.SpecialTabs.Order().Select(t => (int)t));
        Assert.Empty(new Poe2StashLayouts([new(3, "CurrencyStash", 53, 4)], [], new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.Slot>>()).MissingSpecialTabs([]));
    }

    [Fact]
    public void The_layouts_file_loads_the_inventory_kinds_and_the_page_groups()
    {
        string path = Path.Combine(Path.GetTempPath(), $"layouts-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"types": [{"row":1,"id":"PremiumStash","width":12,"height":12},{"row":9,"id":"FragmentStash","width":18,"height":6,"inventory":22}],
             "shop": [], "slots": {}, "holds": {},
             "subStashes": {"9": [{"kind":1,"group":0,"name":"Tablets","items":["A"]},{"kind":1,"group":2,"name":"Unique Tablets","items":[],"unique":true},
                                  {"kind":2,"group":1,"name":"Trial of Chaos","items":["B"]}]}}
            """);
        try
        {
            var l = Poe2StashLayouts.Load(path);
            Assert.Equal((22, 17, 17), (l.Inventory(9), l.Inventory(1), l.Inventory(200)));
            Assert.Equal("Tablets", l.SubGroupOf(9, "A", unique: false)!.Name);
            Assert.Equal("Unique Tablets", l.SubGroupOf(9, "A", unique: true)!.Name);
            Assert.Equal("Trial of Chaos", l.SubGroupOf(9, "B", unique: true)!.Name);   // no unique pages of its kind
            Assert.Null(l.SubGroupOf(9, "C", unique: true));
            l.SubStashesOn = false;
            Assert.Empty(l.SubStashKeys(9));
            Assert.Null(l.SubGroupOf(9, "A", unique: false));
        }
        finally { File.Delete(path); }
    }
}
