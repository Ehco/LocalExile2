using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

// The Map and Unique pages of a stash whose list changes: folders made, filled, emptied and removed, tabs bought, and a
// Merchant's tab stored between the two, which the personal list leaves out.
public partial class SubStashesPoe2Tests
{
    const byte MerchantType = InstanceStashPoe2.TradeStash;
    // Storage: the Map tab 4, the Merchant's 5, the Unique tab 6 (at 5 in the personal list).
    const int MapStorage = 4, MerchantStorage = 5, UniqueStorage = 6;
    const ushort MapIndex = 4, UniqueIndex = 5;
    static readonly SavedStashTab[] ThreeTabs = [new(5, "Map"), new(MerchantType, "Shop"), new(4, "Unique")];
    static readonly uint WaystonePage = InstanceStashPoe2.SubStashInventoryId(MapStorage, 7);
    static readonly uint WandPage = InstanceStashPoe2.SubStashInventoryId(UniqueStorage, 5);

    static byte[] Move(ushort tab, ushort folder) =>
        new LoginWriter().U16(InstanceStashPoe2.MoveTabId).U8(0).U8(0).U16(tab).U16(folder).ToArray();

    static SavedItem SavedQuill(uint inventory, byte x, byte y, int damage) =>
        new(inventory, x, y, Wand.Hash, 1, Rarity: (byte)ItemRarity.Unique, Name: [QuillWord], Mods: [new SavedMod(15644, [damage])]);

    static void WithQuill(Action test)
    {
        var before = Poe2Uniques.Current;
        Poe2Uniques.Current = Quill;
        try { test(); }
        finally { Poe2Uniques.Current = before; }
    }

    // The personal list among the messages, the last one sent.
    static List<Record> PersonalList(IEnumerable<byte[]> sent) =>
        ReadList(sent.Last(m => m[1] == (InstanceStashPoe2.TabListId & 0xff) && m[0] == InstanceStashPoe2.TabListId >> 8 && m[3] == InstanceStash.Personal));

    // The stash holds the waystone and the wand where they were put, and every index of the list just sent reaches its own
    // record's page: the pages answer with their inventory, anything else with nothing.
    static void Reachable(InstanceSessionPoe2 session, List<Record> list, int folders)
    {
        Assert.Equal(folders, list.Count(r => r.Type == InstanceStashPoe2.Folder));
        Assert.Equal(12 + 2, list.Count(r => r.Key is not null));
        Assert.DoesNotContain(list, r => r.Inventory == InstanceStashPoe2.TabInventoryId(MerchantStorage));
        for (int i = 0; i < list.Count; i++)
        {
            var answer = session.Handle(Request((ushort)i), 1);
            if (list[i].Key is null) Assert.Empty(answer);
            else Assert.Equal(InstanceStashPoe2.TabLoaded(0, (ushort)i, list[i].Inventory), Assert.Single(answer));
        }
        foreach (int outside in new[] { list.Count, list.Count + 1, ushort.MaxValue }) Assert.Empty(session.Handle(Request((ushort)outside), 1));

        void Holds(uint page, int storage, ulong key, uint type)
        {
            var record = Assert.Single(list, r => r.Inventory == page);
            Assert.Equal((key, InstanceStashPoe2.TabInventoryId(storage)), (record.Key!.Value, list[record.Parent].Inventory));
            var item = Assert.Single(session.SubStashItems(storage, key));
            Assert.Equal(type, item.Item.TypeHash);
            Assert.Single(session.SavedStash, s => s.InventoryId == page && (s.X, s.Y, s.TypeHash) == (item.X, item.Y, type));
        }
        Holds(WaystonePage, MapStorage, Poe2StashLayouts.MapKey(2, 1), Tier2.Hash);
        Holds(WandPage, UniqueStorage, Poe2StashLayouts.UniqueKey(5), Wand.Hash);
        Assert.Equal(2, session.SavedStash.Count);
    }

    [Fact]
    public void Pages_keep_their_items_and_answer_at_their_new_index_as_folders_and_tabs_change() => WithQuill(() =>
    {
        var session = InWorld(Layouts(), 100, bought: ThreeTabs, items: [new(Main, 0, 0, Tier2.Hash, 1), SavedQuill(Main, 1, 0, 80)]);
        uint Id(Poe2Items.ItemType t) => session.MainInventory.Single(e => e.Item.TypeHash == t.Hash).Id;
        session.Handle(GridPickUp(Main, Id(Tier2)), 1);
        session.Handle(GridPlace(WaystonePage, 3, 4), 1);
        session.Handle(GridPickUp(Main, Id(Wand)), 1);
        session.Handle(GridPlace(WandPage, 0, 0), 1);
        List<Record> After(byte[] message) => PersonalList(session.Handle(message, 1));
        ushort Folder(List<Record> list, int n) => (ushort)Enumerable.Range(0, list.Count).Where(i => list[i].Type == InstanceStashPoe2.Folder).ElementAt(n);

        var list = After(Move(MapIndex, MapIndex));                               // each tab into a new folder
        Reachable(session, list, 1);
        list = After(Move(UniqueIndex, UniqueIndex));
        Reachable(session, list, 2);
        Assert.Equal([[MapStorage], [UniqueStorage]], session.StashFolders.Select(f => f.Tabs));   // by storage, past the Merchant's tab
        list = After(Move(UniqueIndex, Folder(list, 0)));                         // into the other's: its own folder goes
        Reachable(session, list, 1);
        list = After(Move(1, 1));
        Reachable(session, list, 2);
        list = After(Move(MapIndex, InstanceStashPoe2.NoFolder));
        Reachable(session, list, 2);
        list = After(Move(UniqueIndex, InstanceStashPoe2.NoFolder));              // the first folder is empty: the second moves down
        Reachable(session, list, 1);
        list = After(Move(MapIndex, Folder(list, 0)));
        Reachable(session, list, 1);

        list = After(Purchase("CurrencyTab", 10));                                // a personal tab: the folder and the pages move up
        Reachable(session, list, 1);
        var sent = session.Handle(Purchase("MerchantTab", 10), 1);                // a Merchant's tab: they stay
        Assert.DoesNotContain(sent, m => m[0] == InstanceStashPoe2.TabListId >> 8 && m[1] == (InstanceStashPoe2.TabListId & 0xff) && m[3] == InstanceStash.Personal);
        Reachable(session, list, 1);
        list = After(Move(MapIndex, InstanceStashPoe2.NoFolder));
        Reachable(session, list, 1);

        // Reopened from what is saved.
        var again = InWorld(Layouts(), bought: session.BoughtStashTabs, stash: session.SavedStash, folders: session.StashFolders);
        Reachable(again, PersonalList(again.Handle(Move(MapIndex, InstanceStashPoe2.NoFolder), 1)), 1);
        Reachable(again, PersonalList(again.Handle(Move(MapIndex, MapIndex), 1)), 2);
    });

    [Fact]
    public void A_page_index_takes_out_its_own_item_and_no_other_index_does() => WithQuill(() =>
    {
        var session = InWorld(Layouts(), bought: ThreeTabs, folders: [new("F", [1]), new("G", [UniqueStorage])],
            stash: [new(WaystonePage, 3, 4, Tier2.Hash, 1), SavedQuill(WandPage, 4, 0, 80)]);
        var list = PersonalList(session.Handle(Move(0, InstanceStashPoe2.NoFolder), 1));
        Reachable(session, list, 2);
        uint wand = session.SubStashItems(UniqueStorage, Poe2StashLayouts.UniqueKey(5)).Single().Id;
        int page = list.FindIndex(r => r.Inventory == WandPage);

        // By the page's own index, or its tab's (the item names the page).
        foreach (int index in Enumerable.Range(0, list.Count + 3).Where(i => i != page && i != UniqueIndex))
            Assert.Empty(session.Handle(Withdraw((ushort)index, wand), 1));
        Reachable(session, list, 2);

        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Withdraw((ushort)page, wand), 1)));
        Assert.Equal(Wand.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Equal(WaystonePage, Assert.Single(session.SavedStash).InventoryId);
    });

    [Fact]
    public void A_second_copy_of_a_unique_never_replaces_the_one_in_its_cell() => WithQuill(() =>
    {
        var session = InWorld(Layouts(), bought: ThreeTabs, folders: [new("F", [UniqueStorage])], items: [SavedQuill(Main, 0, 0, 90)],
            stash: [SavedQuill(WandPage, 4, 0, 80)]);
        int[] Damage(IEnumerable<SavedItem> items) => [.. items.Where(i => i.TypeHash == Wand.Hash).Select(i => i.Mods![0].Values[0])];
        int[] There() => Damage(session.SavedStash.Where(i => (i.InventoryId, i.X, i.Y) == (WandPage, 4, 0)));
        uint second = session.MainInventory.Single().Id;

        // Ctrl + click: refused, both where they were.
        Assert.Empty(session.Handle(Deposit(UniqueIndex, second, Poe2StashLayouts.UniqueKey(5)), 1));
        Assert.Equal((80, 90), (Assert.Single(There()), Assert.Single(session.MainInventory).Item.Mods[0].Values[0]));

        // By hand: an exchange, the first copy on the cursor; and back again.
        session.Handle(GridPickUp(Main, second), 1);
        session.Handle(GridPlace(WandPage, 40, 1), 1);
        Assert.Equal((90, 80), (Assert.Single(There()), session.Held!.Item.Mods[0].Values[0]));
        session.Handle(GridPlace(WandPage, 4, 0), 1);
        Assert.Equal((80, 90), (Assert.Single(There()), session.Held!.Item.Mods[0].Values[0]));
        Assert.Single(session.SavedStash);
    });
}
