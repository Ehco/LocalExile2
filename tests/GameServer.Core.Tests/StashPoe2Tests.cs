using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The camp stash on build 26744644 (PORTING-POE2.md, wave 47; static, not yet seen live): the tabs in 0x23,
/// their inventories on entering, the click on the Stash object, moves in and out of a tab, and the stash saved with the
/// inventory in one call.</summary>
public class StashPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Cursor = 13, Tab0 = 0x800, Tab1 = 0x801;
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType> { [Wisdom.Id] = Wisdom };

    static ServerObjectPoe2 Stash(int x, int y) => new(ServerObjectPoe2.StashPath, x, y,
        ["Positioned", "BaseEvents", "Animated", "MinimapIcon", "InteractionAction"], Model: "Metadata/Chests/Stashes/TownStash/townStash.ao");

    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static byte[] GridPickUp(uint inventory, uint item) => Convert.FromHexString("002A00" + inventory.ToString("X8") + item.ToString("X8") + "00" + "0000");

    static byte[] GridPlace(uint inventory, uint x, uint y) =>
        Convert.FromHexString("002C00" + inventory.ToString("X8") + x.ToString("X8") + y.ToString("X8") + "00" + "0000");

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem>? items = null, IEnumerable<SavedItem>? stash = null,
        List<(IReadOnlyList<SavedItem> Items, IReadOnlyList<SavedItem> Stash)>? moves = null, List<IReadOnlyList<SavedItem>>? saved = null,
        params ServerObjectPoe2[] objects)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: Types,
            serverObjects: objects, items: items, onItems: saved is null ? null : saved.Add, stash: stash,
            onStashMove: moves is null ? null : (i, s) => moves.Add((i, s)));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    [Fact]
    public void The_tab_request_is_kind_then_tab()
    {
        Assert.Equal(((byte)0, (ushort)3), InstanceStashPoe2.ReadRequestTab(Convert.FromHexString("00E7" + "00" + "00" + "0003")));
        Assert.Null(InstanceStashPoe2.ReadRequestTab(Convert.FromHexString("00E7" + "00" + "00" + "00")));
        Assert.True(InstanceSessionPoe2.CanFrame(InstanceStashPoe2.RequestTabId));
    }

    [Fact]
    public void Enter_area_lists_the_tabs_loaded_in_the_first_list()
    {
        var tabs = InstanceStashPoe2.Tabs();
        var bytes = InstanceProtocolPoe2.EnterArea(tabs, 0x1000);

        var r = new LoginReader(bytes);
        Assert.Equal(InstanceProtocolPoe2.EnterAreaId, r.U16());
        Assert.Equal(0, r.U8());              // route
        Assert.Equal(0, r.U8());              // compact 0
        Assert.Equal(0, r.U8());              // bits
        Assert.Equal(1, r.U8());              // one entry
        Assert.Equal(InstanceStashPoe2.TabCount, r.U16());
        Assert.Equal(Tab0, r.U32());          // tab 0's inventory (+0x28)
        Assert.Equal(0u, r.U32());
        Assert.Equal("1", r.WStr());
        Assert.Equal(0, r.U16());             // id string, empty
        Assert.Equal(0, r.U16());             // position
        Assert.Equal(0, r.U8());              // flags +0x3d
        Assert.Equal(0x02, r.U8());           // +0x3e: loaded
        Assert.Equal(0xffff, r.U16());        // no folder
        r.U8(); r.U8(); r.U8();
        Assert.Equal(InstanceStashPoe2.NormalStash, r.U8());
        // The rest of the message is the one without tabs, after the tabs.
        var none = InstanceProtocolPoe2.EnterArea(0x1000);
        Assert.Equal(none.Length + tabs.Sum(t => InstanceStash.WriteTab(new LoginWriter(), t).ToArray().Length), bytes.Length);
        Assert.Equal(none[^14..], bytes[^14..]);
    }

    [Fact]
    public void Entering_creates_the_tab_inventories_and_fills_them()
    {
        var session = InWorld(stash: [new(Tab1, 4, 5, Wisdom.Hash, 7)]);

        var sent = session.EnterWorld();

        var inventories = sent.Single(m => m.Length > 2 && m[1] == InstanceInventoriesPoe2.AddInventoryId);
        Assert.Equal((InstanceInventoriesPoe2.PlayerDefaults.Length + InstanceStashPoe2.TabCount) * InstanceInventoriesPoe2.AddInventoryLength,
            inventories.Length);
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(Tab0, InstanceStashPoe2.TabSlot),
            inventories[(InstanceInventoriesPoe2.PlayerDefaults.Length * InstanceInventoriesPoe2.AddInventoryLength)..][..InstanceInventoriesPoe2.AddInventoryLength]);
        Assert.Contains(sent, m => m.Length > 8 && m[1] == InstanceInventoriesPoe2.InventoryChangeId
            && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(4)) == Tab1);
        Assert.Equal(InstanceProtocolPoe2.EnterArea(InstanceStashPoe2.Tabs(), session.PlayerId), sent.Single(m => m[1] == 0x23 && m[0] == 0));
        Assert.Equal([new SavedItem(Tab1, 4, 5, Wisdom.Hash, 7)], session.SavedStash);
    }

    [Fact]
    public void A_click_on_the_stash_walks_up_and_opens_the_panel()
    {
        var session = InWorld(objects: [Stash(220, 200)]);
        uint stash = session.ServerObjectId(0);

        var started = session.Handle(Click(stash), 0);

        Assert.Equal("01C8", Convert.ToHexString(started.Single(), 0, 2));
        Assert.Equal([InstanceWaypointsPoe2.OpenUi(InstanceStashPoe2.OpenStashUi, stash, InstanceStashPoe2.NoAffinity)], session.Tick(3));
        Assert.Equal("009800010000" + stash.ToString("X4") + "00000016" + "0000000000000000", Convert.ToHexString(
            InstanceWaypointsPoe2.OpenUi(InstanceStashPoe2.OpenStashUi, stash, InstanceStashPoe2.NoAffinity)));
    }

    [Fact]
    public void An_item_goes_from_the_inventory_into_a_tab_and_both_are_saved_in_one_call()
    {
        var moves = new List<(IReadOnlyList<SavedItem> Items, IReadOnlyList<SavedItem> Stash)>();
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld(items: [new(Main, 0, 0, Wisdom.Hash, 5)], moves: moves, saved: saved);

        session.Handle(GridPickUp(Main, session.MainInventory.Single().Id), 0);
        Assert.Single(saved);                                     // inventory to cursor: the inventory alone
        Assert.Empty(moves);

        var placed = session.Handle(GridPlace(Tab0, 11, 11), 0);

        Assert.Equal(["00DE", "00DE"], Ids(placed));
        Assert.Null(session.Held);
        var (items, stash) = Assert.Single(moves);
        Assert.Empty(items);
        Assert.Equal([new SavedItem(Tab0, 11, 11, Wisdom.Hash, 5)], stash);
        Assert.Single(saved);                                     // not saved twice
    }

    [Fact]
    public void An_item_comes_out_of_a_tab_into_the_inventory()
    {
        var moves = new List<(IReadOnlyList<SavedItem> Items, IReadOnlyList<SavedItem> Stash)>();
        var session = InWorld(stash: [new(Tab1, 2, 3, Wisdom.Hash, 4)], moves: moves);
        uint id = session.SavedStash.Count == 1 ? 1u : 0u;   // the tab's first item id

        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPickUp(Tab1, id), 0)));
        Assert.Equal((Wisdom.Hash, 4), (session.Held!.Item.TypeHash, (int)session.Held.Item.StackSize));
        Assert.Equal([new SavedItem(Cursor, 0, 0, Wisdom.Hash, 4)], moves[^1].Items);
        Assert.Empty(moves[^1].Stash);

        session.Handle(GridPlace(Main, 3, 1), 0);

        Assert.Equal([new SavedItem(Main, 3, 1, Wisdom.Hash, 4)], session.SavedItems);
        Assert.Single(moves);                                     // the stash did not change again
    }

    [Fact]
    public void A_saved_item_on_a_taken_cell_moves_to_a_free_one_and_unknown_types_stay_off_the_grid()
    {
        var session = InWorld(stash: [new(Tab0, 0, 0, Wisdom.Hash, 1), new(Tab0, 0, 0, Wisdom.Hash, 2), new(Tab0, 1, 1, 0xdead, 1),
            new(0x9999, 0, 0, Wisdom.Hash, 3)]);

        Assert.Equal(3, session.StashTab(0).Count);
        Assert.Equal([new SavedItem(Tab0, 0, 0, Wisdom.Hash, 1), new SavedItem(Tab0, 1, 0, Wisdom.Hash, 2),
            new SavedItem(Tab0, 2, 0, Wisdom.Hash, 3), new SavedItem(Tab0, 1, 1, 0xdead, 1)], session.SavedStash);
    }

    // Ctrl + click with the stash open (wave 52): 0x101 into the tab shown, 0x102 into an affinity tab, 0x106 out.
    static byte[] QuickDeposit(ushort tab, uint item) =>
        Convert.FromHexString("0101" + "00" + tab.ToString("X4") + item.ToString("X8") + "00" + "A7CD" + "0000000000000000");

    static byte[] QuickWithdraw(ushort tab, uint item, bool bulk = false) =>
        Convert.FromHexString("0106" + "00" + tab.ToString("X4") + item.ToString("X8") + (bulk ? "80" : "00") + "A7CD");

    [Fact]
    public void The_ctrl_click_stash_messages_are_read_and_framed()
    {
        Assert.Equal(((ushort)2, 0x1234u, (byte)0), InstanceStashPoe2.ReadQuickDeposit(QuickDeposit(2, 0x1234)));
        Assert.Equal(((ushort)1, 7u, true), InstanceStashPoe2.ReadQuickWithdraw(QuickWithdraw(1, 7, bulk: true)));
        var affinity = Convert.FromHexString("0102" + "00" + "00000008" + "40" + "225E" + "02" + "0003" + "03" + "0001" + "05");
        var read = InstanceStashPoe2.ReadQuickDepositAffinity(affinity);
        Assert.Equal((8u, (byte)1), (read!.Value.ItemId, read.Value.Flags));
        Assert.Equal([(ushort)3, (ushort)1], read.Value.Tabs);

        var wire = QuickDeposit(0, 1).Concat(affinity).Concat(QuickWithdraw(0, 1)).Concat(Convert.FromHexString("00AE00")).ToArray();
        var split = InstanceSessionPoe2.Split(wire, out int rest);
        Assert.Equal(wire.Length, rest);
        Assert.Equal([20, 17, 12, 3], split.Select(m => m.Length));
        Assert.Empty(InstanceSessionPoe2.Split(affinity[..12], out int cut));    // cut off: wait for the rest
        Assert.Equal(0, cut);
    }

    [Fact]
    public void A_ctrl_click_puts_an_inventory_item_into_the_tab_and_takes_it_out_again()
    {
        var moves = new List<(IReadOnlyList<SavedItem> Items, IReadOnlyList<SavedItem> Stash)>();
        var session = InWorld(items: [new(Main, 0, 0, Wisdom.Hash, 5)], stash: [new(Tab1, 0, 0, Wisdom.Hash, 38)], moves: moves);

        // Onto the tab's stack first (38 + 2 of 40), the rest into a free cell.
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(QuickDeposit(1, session.MainInventory.Single().Id), 0)));
        Assert.Empty(session.MainInventory);
        var (items, stash) = Assert.Single(moves);
        Assert.Empty(items);
        Assert.Equal([40, 3], stash.Select(s => (int)s.Stack).Order().Reverse());

        // Out of the tab: the 3 back into the main inventory.
        Assert.Empty(session.Handle(QuickWithdraw(1, 999), 0));   // an unknown item: nothing
        uint three = session.StashTab(1).Single(e => e.Item.StackSize == 3).Id;
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(QuickWithdraw(1, three), 0)));
        Assert.Equal([new SavedItem(Main, 0, 0, Wisdom.Hash, 3)], session.SavedItems);
        Assert.Equal(2, moves.Count);
    }

    [Fact]
    public void A_ctrl_click_into_a_full_tab_moves_nothing()
    {
        var full = Enumerable.Range(0, 144).Select(i => new SavedItem(Tab0, (byte)(i % 12), (byte)(i / 12), Wisdom.Hash, 40));
        var session = InWorld(items: [new(Main, 0, 0, Wisdom.Hash, 5)], stash: full);

        Assert.Empty(session.Handle(QuickDeposit(0, session.MainInventory.Single().Id), 0));
        Assert.Empty(session.Handle(QuickDeposit(9, session.MainInventory.Single().Id), 0));   // no such tab
        Assert.Single(session.MainInventory);
    }

    [Fact]
    public void A_ctrl_click_to_an_affinity_tab_uses_the_first_tab_named()
    {
        var session = InWorld(items: [new(Main, 0, 0, Wisdom.Hash, 5)]);

        var affinity = Convert.FromHexString("0102" + "00" + session.MainInventory.Single().Id.ToString("X8") + "00" + "225E" + "01" + "0003" + "03");

        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(affinity, 0)));
        Assert.Equal([new SavedItem(InstanceStashPoe2.TabInventoryId(3), 0, 0, Wisdom.Hash, 5)], session.SavedStash);
    }

    [Fact]
    public void A_tab_request_gets_no_answer_and_is_kept()
    {
        var session = InWorld();

        Assert.Empty(session.Handle(Convert.FromHexString("00E7" + "00" + "00" + "0002"), 0));
        Assert.Equal([((byte)0, (ushort)2)], session.StashTabRequests);
    }

    [Fact]
    public void The_account_service_saves_the_inventory_and_the_stash_together()
    {
        var store = new MemoryStore();
        var service = new AccountService(store);
        var account = service.Register("tester", "secret").Value!;
        service.CreateCharacter(account.Id, "Hero", CharacterClass.Witch);

        var r = service.SetItemsAndStash("Hero", [new(Main, 0, 0, 1, 1)], [new(Tab0, 1, 2, 3, 4)]);

        Assert.True(r.Ok);
        Assert.Equal(1, store.Together);
        Assert.Equal([new SavedItem(Tab0, 1, 2, 3, 4)], service.GetAccount(account.Id)!.Poe2Stash);
        Assert.Equal([new SavedItem(Main, 0, 0, 1, 1)], service.FindCharacter("Hero")!.Items);
        Assert.False(service.SetItemsAndStash("Nobody", [], []).Ok);
    }

    // Folders (wave 53): C→S 0xf1. A new folder and a refused move are answered with the whole list (S→C 0x14e); a move the
    // client made itself is not (the list would undo the rest of a drag), but for one that may have crossed a list.

    static byte[] MoveTab(ushort tab, ushort folder) => Convert.FromHexString("00F1" + "00" + "00" + tab.ToString("X4") + folder.ToString("X4"));

    // The records of an S→C 0x14e: (name, type, parent, position, loaded).
    static List<(string Name, byte Type, ushort Parent, ushort Position, bool Loaded)> ReadTabList(byte[] message)
    {
        var r = new LoginReader(message);
        Assert.Equal(InstanceStashPoe2.TabListId, r.U16());
        Assert.Equal(0, r.U8());              // route
        Assert.Equal(0, r.U8());              // kind: the personal stash
        var tabs = new List<(string, byte, ushort, ushort, bool)>();
        for (int n = r.U16(), i = 0; i < n; i++)
        {
            r.U32(); r.U32();
            string name = r.WStr();
            r.Blob();                         // id string
            ushort position = r.U16();
            r.U8();
            bool loaded = (r.U8() & 0x02) != 0;
            ushort parent = r.U16();
            r.U8(); r.U8(); r.U8();
            tabs.Add((name, r.U8(), parent, position, loaded));
        }
        Assert.False(r.Short);
        Assert.Equal(message.Length, r.Position);
        return tabs;
    }

    [Fact]
    public void The_live_create_folder_message_is_tab_0_into_itself()
    {
        var live = Convert.FromHexString("00F1000000000000");   // logs/gateway.log 17:37:57.782, "Create new folder"
        Assert.Equal(((byte)0, (ushort)0, (ushort)0), InstanceStashPoe2.ReadMoveTab(live));
        Assert.True(InstanceSessionPoe2.CanFrame(InstanceStashPoe2.MoveTabId));
        Assert.Single(InstanceSessionPoe2.Split(live, out int rest));
        Assert.Equal(live.Length, rest);
        Assert.Null(InstanceStashPoe2.ReadMoveTab(live[..7]));
    }

    [Fact]
    public void Create_new_folder_answers_the_list_with_the_folder_and_saves_it()
    {
        var saved = new List<IReadOnlyList<SavedStashFolder>>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), onStashFolders: saved.Add);
        session.Handle(AreaGenerated, 0);

        var answer = Assert.Single(session.Handle(MoveTab(0, 0), 0));

        var tabs = ReadTabList(answer);
        Assert.Equal(InstanceStashPoe2.TabCount + 1, tabs.Count);
        Assert.Equal(InstanceStashPoe2.FolderIndex(0), tabs[0].Parent);      // tab 0 in the new folder
        Assert.All(tabs.Skip(1).Take(InstanceStashPoe2.TabCount - 1), t => Assert.Equal(InstanceStashPoe2.NoFolder, t.Parent));
        Assert.Equal((InstanceStashPoe2.NewFolderName, InstanceStashPoe2.Folder, InstanceStashPoe2.NoFolder, (ushort)0, false), tabs[^1]);
        var folders = Assert.Single(saved);
        Assert.Equal(InstanceStashPoe2.NewFolderName, Assert.Single(folders).Name);
        Assert.Equal([0], folders[0].Tabs);
    }

    [Fact]
    public void A_tab_goes_into_a_folder_and_out_and_the_empty_folder_goes()
    {
        var saved = new List<IReadOnlyList<SavedStashFolder>>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58),
            stashFolders: [new("Mine", [0])], onStashFolders: saved.Add);
        session.Handle(AreaGenerated, 0);
        ushort folder = InstanceStashPoe2.FolderIndex(0);

        Assert.Empty(session.Handle(MoveTab(1, folder), 0));
        Assert.Equal([0, 1], saved[^1][0].Tabs);

        Assert.Empty(session.Handle(MoveTab(0, InstanceStashPoe2.NoFolder), 0));
        Assert.Empty(session.Handle(MoveTab(1, InstanceStashPoe2.NoFolder), 0));
        Assert.Empty(saved[^1]);
        Assert.Empty(session.StashFolders);
        var last = ReadTabList(Assert.Single(session.Handle(MoveTab(1, InstanceStashPoe2.NoFolder), 0)));   // nothing to do: the list
        Assert.Equal(InstanceStashPoe2.TabCount, last.Count);                 // the empty folder is gone
        Assert.All(last, t => Assert.Equal(InstanceStashPoe2.NoFolder, t.Parent));
    }

    [Fact]
    public void A_move_the_server_refuses_gets_the_list_back_and_saves_nothing()
    {
        var saved = new List<IReadOnlyList<SavedStashFolder>>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), onStashFolders: saved.Add);
        session.Handle(AreaGenerated, 0);

        // Into tab 2 (not a folder), into a folder that does not exist, a tab out of no folder.
        foreach (var m in new[] { MoveTab(0, 2), MoveTab(0, InstanceStashPoe2.FolderIndex(3)), MoveTab(1, InstanceStashPoe2.NoFolder) })
            Assert.All(ReadTabList(Assert.Single(session.Handle(m, 0))), t => Assert.Equal(InstanceStashPoe2.NoFolder, t.Parent));
        Assert.Empty(saved);
        Assert.Empty(session.Handle(Convert.FromHexString("00F1" + "00" + "01" + "0000" + "0000"), 0));   // the guild stash
    }

    [Fact]
    public void Saved_folders_are_in_the_enter_area_list()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58),
            stashFolders: [new("A", [2, 9, -1]), new("B", [2]), new("C", [])]);   // 9, -1: no such tab; 2 already in A

        Assert.Equal([new SavedStashFolder("A", [2])], session.StashFolders, new FolderComparer());
        var enter = session.Handle(AreaGenerated, 0).Single(m => (m[0] << 8 | m[1]) == InstanceProtocolPoe2.EnterAreaId);
        var expected = InstanceProtocolPoe2.EnterArea(InstanceStashPoe2.Tabs([new("A", [2])]), session.PlayerId);
        Assert.Equal(expected, enter);
    }

    sealed class FolderComparer : IEqualityComparer<SavedStashFolder>
    {
        public bool Equals(SavedStashFolder? a, SavedStashFolder? b) => a!.Name == b!.Name && a.Tabs.SequenceEqual(b.Tabs);
        public int GetHashCode(SavedStashFolder f) => f.Name.GetHashCode();
    }

    [Fact]
    public void The_account_service_saves_the_folders_beside_the_stash()
    {
        var store = new MemoryStore();
        var service = new AccountService(store);
        var account = service.Register("tester", "secret").Value!;
        service.CreateCharacter(account.Id, "Hero", CharacterClass.Witch);
        service.SetItemsAndStash("Hero", [], [new(Tab0, 1, 2, 3, 4)]);

        Assert.True(service.SetStashFolders("Hero", [new("Mine", [0, 3])]).Ok);
        service.SetItemsAndStash("Hero", [], [new(Tab1, 1, 2, 3, 4)]);

        var kept = service.GetAccount(account.Id)!;
        Assert.Equal([new SavedItem(Tab1, 1, 2, 3, 4)], kept.Poe2Stash);
        Assert.Equal([0, 3], Assert.Single(kept.Poe2StashFolders!).Tabs);
        Assert.False(service.SetStashFolders("Nobody", []).Ok);
    }

    sealed class MemoryStore : IAccountStore
    {
        readonly List<Account> _accounts = [];
        readonly List<Character> _characters = [];
        public int Together;

        public Account? FindAccount(string name) => _accounts.FirstOrDefault(a => a.Name == name);
        public Account? GetAccount(Guid id) => _accounts.FirstOrDefault(a => a.Id == id);
        public void AddAccount(Account account) => _accounts.Add(account);
        public void UpdateAccount(Account account) => _accounts[_accounts.FindIndex(a => a.Id == account.Id)] = account;
        public IReadOnlyList<Character> CharactersOf(Guid accountId) => [.. _characters.Where(c => c.AccountId == accountId)];
        public Character? FindCharacter(string name) => _characters.FirstOrDefault(c => c.Name == name);
        public Character? GetCharacter(Guid id) => _characters.FirstOrDefault(c => c.Id == id);
        public void AddCharacter(Character character) => _characters.Add(character);
        public void UpdateCharacter(Character character) => _characters[_characters.FindIndex(c => c.Id == character.Id)] = character;
        public void DeleteCharacter(Guid id) => _characters.RemoveAll(c => c.Id == id);

        public void UpdateCharacterAndAccount(Character character, Account account)
        {
            Together++;
            UpdateCharacter(character);
            UpdateAccount(account);
        }
    }
}
