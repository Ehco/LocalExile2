using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

// The stash tabs' order, affinities, public flag and folders (InstanceStashSettingsPoe2), with a model of what client
// 1.0.1 does with its own records and sends, in its own message ids, and the account kept as JSON between two entries.
public partial class SubStashesPoe2Tests
{
    sealed partial class Client
    {
        const ushort None = InstanceStashPoe2.NoFolder;

        static byte[] Tagged(ushort id, Action<LoginWriter> body)
        {
            var w = new LoginWriter().U16(id).U8(0).U8(0);
            body(w);
            return Wire.ToWire(w.ToArray());
        }

        // The buttons as the panel lays them out (0x140ca39f0): a folder with tabs, a tab in none; by the records' +0x38.
        public List<(int Button, List<int> Tabs)> Buttons()
        {
            var tabs = Enumerable.Range(0, Tabs.Count).Where(i => Tabs[i].Key is null && Tabs[i].Type != InstanceStashPoe2.Folder).ToList();
            return [.. tabs.GroupBy(i => Tabs[i].Parent == None ? i : Tabs[i].Parent).OrderBy(g => Tabs[g.Key].Position)
                .Select(g => (g.Key, g.OrderBy(i => Tabs[i].Position).ToList()))];
        }

        /// <summary>The names on the buttons, a folder's with its tabs'.</summary>
        public string Shown() => string.Join(" ", Buttons().Select(b => Tabs[b.Button].Type == InstanceStashPoe2.Folder
            ? $"{Tabs[b.Button].Name}[{string.Join(" ", b.Tabs.Select(t => Tabs[t].Name))}]" : Tabs[b.Button].Name));

        // 0x140c9c7d0: the buttons numbered, a folder before its tabs; the records whose number changed are written and
        // sent (0xec, wire 0xfa). Nothing when none did.
        public byte[][] Renumber(IEnumerable<(int Button, List<int> Tabs)>? buttons = null)
        {
            ushort next = 0;
            var changed = new List<(int Index, ushort Position)>();
            void Number(int index)
            {
                if (Tabs[index].Position != next) changed.Add((index, next));
                Tabs[index].Position = next++;
            }
            foreach (var (button, tabs) in (buttons ?? Buttons()).ToList())
            {
                if (Tabs[button].Type == InstanceStashPoe2.Folder) Number(button);
                foreach (int tab in tabs) Number(tab);
            }
            return changed.Count == 0 ? [] : [Tagged(Poe2ClientMessages.StashTabOrderId, w =>
            {
                w.U8((byte)changed.Count);
                foreach (var (index, position) in changed) w.U16((ushort)index).U16(position);
            })];
        }

        /// <summary>A button dragged to another place among the top-level ones.</summary>
        public byte[][] Drag(string name, int place)
        {
            var buttons = Buttons();
            var moved = buttons.Single(b => Tabs[b.Button].Name == name);
            buttons.Remove(moved);
            buttons.Insert(place, moved);
            return Renumber(buttons);
        }

        public int IndexOf(string name) => Tabs.FindIndex(t => t.Key is null && t.Name == name);

        static byte[] Move(int tab, int folder) => Tagged(InstanceStashPoe2.MoveTabId, w => w.U16((ushort)tab).U16((ushort)folder));

        /// <summary>A tab into a folder the client has, or out (null): its own record changes and the panel is built anew,
        /// before the message goes (0x1424eb290).</summary>
        public byte[][] MoveTo(string tab, string? folder)
        {
            int index = IndexOf(tab), into = folder is null ? None : IndexOf(folder);
            Tabs[index].Parent = (ushort)into;
            return [.. Renumber(), Move(index, into)];
        }

        /// <summary>"Create new folder" on a tab: nothing changes here until the list.</summary>
        public byte[][] NewFolder(string tab) => [Move(IndexOf(tab), IndexOf(tab))];

        public byte[][] DeleteFolder(string folder)
        {
            int index = IndexOf(folder);
            foreach (var tab in Tabs.Where(t => t.Key is null && t.Parent == index)) tab.Parent = None;
            return [.. Renumber(), Tagged(0xf2, w => w.U16((ushort)index))];
        }

        public byte[][] NamedFolder(string name, params string[] tabs) =>
            [Tagged(0xf3, w => { w.WStr(name).U16((ushort)tabs.Length); foreach (string t in tabs) w.U16((ushort)IndexOf(t)); })];

        /// <summary>The settings window's affinities confirmed: "off" for each tab that had one, then this tab's.</summary>
        public byte[][] Assign(string tab, params byte[] affinities)
        {
            var sent = new List<byte[]>();
            void Send(int index, byte[] list, bool on)
            {
                foreach (byte a in list) Tabs[index].Affinities = on ? Tabs[index].Affinities | 1u << a : Tabs[index].Affinities & ~(1u << a);
                sent.Add(Tagged(0xf4, w => { w.U16((ushort)index).U8((byte)list.Length); foreach (byte a in list) w.U8(a).U8((byte)(on ? 1 : 0)); }));
            }
            var before = AffinityMap();
            foreach (var old in affinities.Where(before.ContainsKey).GroupBy(a => before[a])) Send(old.Key, [.. old], false);
            Send(IndexOf(tab), affinities, true);
            return [.. sent];
        }

        public byte[][] Rename(string tab, string name)
        {
            int index = IndexOf(tab);
            Tabs[index].Name = name;
            return [Tagged(InstanceStashTabsPoe2.RenameTabId, w => w.U16((ushort)index).RawU64(0).WStr(name))];
        }

        public byte[][] Recolour(string tab, uint colour)
        {
            int index = IndexOf(tab);
            Tabs[index].Colour = colour;
            return [Tagged(InstanceStashTabsPoe2.ColourTabId, w => w.U16((ushort)index).RawU64(0).U32(colour))];
        }

        public byte[][] SetPublic(string tab, bool on)
        {
            int index = IndexOf(tab);
            Tabs[index].Public = on;
            return [Tagged(0xef, w => w.U16((ushort)index).RawU64(0).U8((byte)(on ? 1 : 0)))];
        }

        // 0x1424ebdb0: the tabs in list order, a later one over an earlier one.
        public Dictionary<byte, int> AffinityMap()
        {
            var map = new Dictionary<byte, int>();
            for (int i = 0; i < Tabs.Count; i++)
                for (byte a = 0; a < 32; a++)
                    if ((Tabs[i].Affinities >> a & 1) != 0) map[a] = i;
            return map;
        }

        /// <summary>Ctrl + click on an inventory item with these affinities, the preferred one first (0x1418637a0).</summary>
        public byte[] CtrlClick(uint item, params byte[] affinities)
        {
            var map = AffinityMap();
            var named = affinities.Where(map.ContainsKey).Take(3).ToList();
            var w = new LoginWriter().U16(InstanceStashPoe2.QuickDepositAffinityId).U8(0).U32(item).U8(0).U8(0).U8(0).U8((byte)named.Count);
            foreach (byte a in named) w.U16((ushort)map[a]).U8(a);
            return Wire.ToWire(w.ToArray());
        }
    }

    // One account's record, kept as the save database keeps it (JSON, default options), and a client playing on it.
    sealed class Stash
    {
        public Account Account = new(Guid.Empty, "a", "", "", default);
        public InstanceSessionPoe2 Session = null!;
        public Client Client = null!;
        public double Now = 100;
        public int SettingsSaves;
        readonly Poe2StashLayouts _layouts;

        public Stash(IReadOnlyList<SavedStashTab> bought, IReadOnlyList<SavedItem> stash, IReadOnlyList<SavedItem>? items = null, Poe2StashLayouts? layouts = null)
        {
            _layouts = layouts ?? EveryTab([]);
            Account = Account with { Poe2StashTabs = bought, Poe2Stash = stash };
            Enter(items);
        }

        /// <summary>A new area, a relog, another character or a restart: the record as saved, a new session, a new client.
        /// The client has nothing to put right in what it is sent.</summary>
        public void Enter(IReadOnlyList<SavedItem>? items = null)
        {
            Account = JsonSerializer.Deserialize<Account>(JsonSerializer.Serialize(Account))!;
            var types = new[] { Wisdom, Tier1, Tier2, Tablet, Urn }.ToDictionary(t => t.Id);
            Session = new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: types, items: items,
                stash: Account.Poe2Stash, onStashMove: (_, s) => Account = Account with { Poe2Stash = s },
                stashFolders: Account.Poe2StashFolders, onStashFolders: f => Account = Account with { Poe2StashFolders = f },
                stashTabs: Account.Poe2StashTabs, onStashTabs: (t, _) => Account = Account with { Poe2StashTabs = t }, stashLayouts: _layouts,
                stashSettings: Account.Poe2StashSettings, onStashSettings: s => { SettingsSaves++; Account = Account with { Poe2StashSettings = s }; });
            Session.SetUpShop(100, null, new Poe2Microtransactions([]), null);
            Client = Entered(Session);
            Assert.Empty(Client.Renumber());
        }

        /// <summary>What the client sent, in one read, to the server; the answers back to the client, which is left with the
        /// buttons it had made itself and nothing to put right. Returns the answers' count.</summary>
        public int Send(params byte[][] messages)
        {
            byte[] read = [.. messages.SelectMany(m => m)];
            var split = InstanceSessionPoe2.Split(read, out int rest, Wire);
            Assert.Equal((messages.Length, read.Length), (split.Count, rest));
            int answers = 0;
            foreach (byte[] message in split)
                foreach (byte[] answer in Session.Handle(message, Now))
                {
                    answers++;
                    if (Client.Read(Wire.ToWire(answer)) && InstanceStashPoe2.TabListId == (answer[0] << 8 | answer[1]))
                        Assert.Empty(Client.Renumber());                            // no list, not even a passing one, is put right
                }
            Client.Check();
            Assert.Empty(Client.Renumber());
            Now += 10;
            return answers;
        }

        /// <summary>Every item by its inventory and cell, as the client has them.</summary>
        public string Items() => string.Join(" ", Client.Inventories.Where(i => i.Key >= 0x800).OrderBy(i => i.Key)
            .SelectMany(i => i.Value.Items.Values.Order().Select(at => $"{i.Key:x}:{at.X},{at.Y}")));

        /// <summary>The names of the tabs by inventory: which button opens which contents.</summary>
        public string Contents() => string.Join(" ", Client.Tabs.Where(t => t.Key is null && t.Inventory != 0).Select(t => $"{t.Inventory:x}={t.Name}").Order());
    }

    // The special tabs at storage 4 …: Currency 4, Map 5, Fragment 6, Relic 7, a premium one 8.
    static readonly SavedStashTab[] Specials = [new(3, "Currency"), new(5, "Map"), new(9, "Fragment"), new(24, "Relic"), new(1, "Mine")];
    static readonly SavedItem[] Everywhere =
    [
        new(0x800, 0, 0, Tier1.Hash, 1), new(0x801, 3, 3, Tier2.Hash, 1), new(0x803, 11, 11, Tier1.Hash, 1), new(0x808, 2, 9, Tier2.Hash, 1),
        new(InstanceStashPoe2.SubStashInventoryId(5, 0), 1, 1, Tier1.Hash, 1), new(InstanceStashPoe2.SubStashInventoryId(5, 6 + 3), 11, 7, Tier2.Hash, 1),
        new(InstanceStashPoe2.SubStashInventoryId(6, 2), 3, 1, Tablet.Hash, 1), new(InstanceStashPoe2.SubStashInventoryId(7, 1), 4, 0, Urn.Hash, 1),
    ];

    [Fact]
    public void The_order_is_kept_and_every_item_stays_in_its_tab_over_two_entries_and_reorders()
    {
        var s = new Stash(Specials, Everywhere);
        string items = s.Items(), contents = s.Contents();
        Assert.Equal(Everywhere.Length, items.Split(' ').Length);
        Assert.Equal("1 2 3 4 Currency Map Fragment Relic Mine", s.Client.Shown());

        void Same(string shown)
        {
            Assert.Equal((shown, items, contents), (s.Client.Shown(), s.Items(), s.Contents()));
            s.Enter();
            Assert.Equal((shown, items, contents), (s.Client.Shown(), s.Items(), s.Contents()));
        }

        Assert.Equal(0, s.Send(s.Client.Drag("Map", 0)));
        Assert.Equal(0, s.Send(s.Client.Drag("Currency", 1)));
        Same("Map Currency 1 2 3 4 Fragment Relic Mine");
        s.Send(s.Client.Drag("1", 8));
        Same("Map Currency 2 3 4 Fragment Relic Mine 1");
        s.Send(s.Client.Drag("Map", 5));
        Same("Currency 2 3 4 Fragment Map Relic Mine 1");

        // The pages, by the index the client has for each.
        foreach (int i in Enumerable.Range(0, s.Client.Tabs.Count).Where(i => s.Client.Tabs[i].Key is not null))
            Assert.Equal(InstanceStashPoe2.TabLoaded(0, (ushort)i, s.Client.Tabs[i].Inventory), Assert.Single(s.Session.Handle(Request((ushort)i), s.Now)));
    }

    [Fact]
    public void Tabs_go_through_folders_and_the_order_and_the_items_stay()
    {
        var s = new Stash(Specials, Everywhere);
        string items = s.Items();
        void Same(string shown)
        {
            Assert.Equal((shown, items), (s.Client.Shown(), s.Items()));
            s.Enter();
            Assert.Equal((shown, items), (s.Client.Shown(), s.Items()));
        }

        s.Send(s.Client.Drag("Relic", 0));
        Assert.Equal(1, s.Send(s.Client.NewFolder("Map")));                       // waits for the list
        Same("Relic 1 2 3 4 Currency Folder[Map] Fragment Mine");
        s.Send(s.Client.Rename("Folder", "A"));
        Assert.Equal(0, s.Send([.. s.Client.MoveTo("1", "A"), .. s.Client.Drag("A", 0)]));
        Same("A[1 Map] Relic 2 3 4 Currency Fragment Mine");
        // Dragged out of the folder to the end: the move, then the place, in one read; a list between them would undo it.
        Assert.Equal(0, s.Send([.. s.Client.MoveTo("Map", null), .. s.Client.Drag("Map", 7)]));
        Same("A[1] Relic 2 3 4 Currency Fragment Map Mine");
        Assert.Equal(1, s.Send(s.Client.NamedFolder("B", "Mine", "Fragment")));
        Assert.Equal(1, s.Send(s.Client.Recolour("B", 0xff102030)));
        Same("A[1] Relic 2 3 4 Currency B[Fragment Mine] Map");
        Assert.Equal(0xff102030, s.Client.Tabs[s.Client.IndexOf("B")].Colour);

        // The first folder emptied: the client's records keep it, and B its index, until the next list.
        Assert.Equal(0, s.Send([.. s.Client.MoveTo("1", null), .. s.Client.Drag("B", 0)]));
        Assert.Equal(0, s.Send(s.Client.MoveTo("Relic", "B")));
        Assert.Equal(["B"], s.Session.StashFolders.Select(f => f.Name));
        int page = s.Client.Tabs.FindIndex(t => t.Inventory == InstanceStashPoe2.SubStashInventoryId(5, 9));
        Assert.Equal(InstanceStashPoe2.TabLoaded(0, (ushort)page, s.Client.Tabs[page].Inventory), Assert.Single(s.Session.Handle(Request((ushort)page), s.Now)));
        string shown = s.Client.Shown();
        Assert.StartsWith("B[", shown);
        Same(shown);

        Assert.Equal(0, s.Send(s.Client.DeleteFolder("B")));
        shown = s.Client.Shown();
        Assert.DoesNotContain("[", shown);
        Same(shown);
        Assert.Empty(s.Account.Poe2StashFolders!);
    }

    [Fact]
    public void Affinities_are_kept_and_ctrl_click_finds_their_tab_after_a_reorder()
    {
        const byte currency = 3, waystone = 5;
        var s = new Stash(Specials, []);
        Assert.Equal(0, s.Send(s.Client.Assign("3", currency)));
        Assert.Equal(0, s.Send(s.Client.Assign("Mine", waystone, 8)));
        s.Send(s.Client.Drag("Mine", 0));
        s.Send(s.Client.Drag("3", 8));

        s.Enter([In(Wisdom, 0), In(Tier1, 1)]);
        Assert.Equal([(currency, "3"), (waystone, "Mine"), ((byte)8, "Mine")],
            s.Client.AffinityMap().OrderBy(a => a.Key).Select(a => (a.Key, s.Client.Tabs[a.Value].Name)));
        s.Send(s.Client.CtrlClick(MainId(s.Session, Wisdom), currency));
        s.Send(s.Client.CtrlClick(MainId(s.Session, Tier1), waystone));
        Assert.Equal(Wisdom.Hash, Assert.Single(s.Session.StashTab(2)).Item.TypeHash);
        Assert.Equal(Tier1.Hash, Assert.Single(s.Session.StashTab(8)).Item.TypeHash);

        // Taken over by the Map tab: the tab that had it loses it, here and in the save.
        s.Send(s.Client.Assign("Map", waystone));
        s.Enter([In(Tier1, 0)]);
        Assert.Equal([1u << currency, 1u << waystone, 1u << 8], s.Client.Tabs.Select(t => t.Affinities).Where(a => a != 0));
        s.Send(s.Client.CtrlClick(MainId(s.Session, Tier1), waystone));
        Assert.Single(s.Session.SubStashItems(5, Poe2StashLayouts.MapKey(1, 0)));
    }

    [Fact]
    public void Every_list_carries_the_affinities_the_order_and_the_public_flag()
    {
        var s = new Stash(Specials, []);
        s.Send(s.Client.Assign("Mine", 3));
        s.Send(s.Client.Assign("2", 9));                                            // a free tab
        s.Send(s.Client.Drag("Mine", 0));
        Assert.Equal(1, s.Send(s.Client.SetPublic("Mine", true)));

        // One confirmed settings window: affinities, name, colour, public, folder, in one read, each with its answer
        // crossing what the client did next.
        Assert.Equal(1, s.Send(s.Client.NewFolder("4")));
        s.Send([.. s.Client.Assign("Mine", 17), .. s.Client.Rename("Mine", "Yours"), .. s.Client.Recolour("Yours", 0xff010203),
            .. s.Client.SetPublic("Yours", true), .. s.Client.MoveTo("Yours", "Folder")]);

        for (int entry = 0; entry < 2; entry++, s.Enter())
        {
            var mine = s.Client.Tabs[s.Client.IndexOf("Yours")];
            Assert.Equal((1u << 3 | 1u << 17, 0xff010203, true, "Folder"), (mine.Affinities, mine.Colour, mine.Public, s.Client.Tabs[mine.Parent].Name));
            Assert.Equal(1u << 9, s.Client.Tabs[s.Client.IndexOf("2")].Affinities);
            Assert.Equal(1, s.Client.Tabs.Count(t => t.Public));
            Assert.Contains("Folder[Yours 4]", s.Client.Shown());
        }
        s.Send(s.Client.SetPublic("Yours", false));
        s.Enter();
        Assert.DoesNotContain(s.Client.Tabs, t => t.Public);
    }

    [Fact]
    public void Of_two_tabs_with_one_affinity_the_last_of_the_list_has_it()
    {
        // Not from the client: a save changed by hand. The client's own map gives the last tab in list order the affinity,
        // whatever the buttons' order.
        SavedStashTabSettings[] saved = [new(8, 0, 1u << 3), new(4, 5, 1u << 3 | 1u << 4), new(0, 7, 1u << 4), new(77, 1, 1u << 9)];
        var s = new Stash(Specials, []);
        s.Account = s.Account with { Poe2StashSettings = saved };
        s.Enter();
        Assert.Equal((8, 4), (s.Client.AffinityMap()[3], s.Client.AffinityMap()[4]));
        Assert.Equal([(4, 1u << 4), (8, 1u << 3)], s.Session.StashTabSettings.Where(t => t.Affinities != 0).Select(t => (t.Tab, t.Affinities)));
    }

    [Fact]
    public void A_new_tab_comes_last_whatever_the_order_was()
    {
        var s = new Stash(Specials, Everywhere);
        s.Send(s.Client.Drag("Mine", 0));
        s.Send(s.Client.Drag("1", 8));
        s.Account = s.Account with { Poe2StashTabs = [.. s.Account.Poe2StashTabs!, new(1, "New")] };
        s.Enter();
        Assert.Equal("Mine 2 3 4 Currency Map Fragment Relic 1 New", s.Client.Shown());
        Assert.Equal(Everywhere.Length, s.Items().Split(' ').Length);
    }

    [Fact]
    public void A_tab_bought_with_a_folder_and_an_order_leaves_both_as_they_were()
    {
        var s = new Stash([new(5, "Map")], [new(InstanceStashPoe2.SubStashInventoryId(4, 0), 1, 1, Tier1.Hash, 1)], layouts: Layouts());
        s.Send(s.Client.NamedFolder("F", "2", "4"));
        s.Send(s.Client.Assign("Map", 5));
        s.Send(s.Client.Drag("Map", 0));
        s.Send(s.Client.Drag("F", 1));
        Assert.Equal("Map F[2 4] 1 3", s.Client.Shown());

        s.Send(Wire.ToWire(Purchase("CurrencyTab", 10)));                           // a list without the folder, then the whole one

        for (int entry = 0; entry < 2; entry++, s.Enter())
        {
            Assert.Equal("Map F[2 4] 1 3 Currency", s.Client.Shown());
            Assert.Equal("Map", s.Client.Tabs[s.Client.AffinityMap()[5]].Name);
            Assert.Equal("10400:1,1", s.Items());
        }
        s.Send(s.Client.Drag("Currency", 0));
        s.Enter();
        Assert.Equal("Currency Map F[2 4] 1 3", s.Client.Shown());
    }

    [Fact]
    public void An_old_save_loads_as_before_and_an_old_build_reads_a_new_one()
    {
        const string old = """{"Id":"00000000-0000-0000-0000-000000000000","Name":"a","PasswordHash":"","PasswordSalt":"","CreatedUtc":"2026-12-01T00:00:00+00:00", """ +
            """ "Poe2StashFolders":[{"Name":"F","Tabs":[2,4]}],"Poe2StashTabs":[{"Type":3,"Name":"Currency","Colour":7}]}""";
        var account = JsonSerializer.Deserialize<Account>(old)!;
        Assert.Null(account.Poe2StashSettings);
        var s = new Stash([], []) { Account = account };
        s.Enter();
        Assert.Equal("1 2 F[3 Currency] 4", s.Client.Shown());
        Assert.All(s.Client.Tabs, t => Assert.Equal((0u, false), (t.Affinities, t.Public)));
        Assert.Equal(0, s.SettingsSaves);

        s.Send(s.Client.Drag("4", 0));
        s.Send(s.Client.Assign("Currency", 3));
        var before = JsonSerializer.Deserialize<OldAccount>(JsonSerializer.Serialize(s.Account))!;
        Assert.Equal(("F", 3, "Currency", 7u), (before.Poe2StashFolders[0].Name, before.Poe2StashTabs[0].Type, before.Poe2StashTabs[0].Name, before.Poe2StashTabs[0].Colour));
        Assert.Equal([2, 4], before.Poe2StashFolders[0].Tabs);
    }

    // The records as the build before had them.
    sealed record OldAccount(Guid Id, string Name, IReadOnlyList<OldFolder> Poe2StashFolders, IReadOnlyList<SavedStashTab> Poe2StashTabs);
    sealed record OldFolder(string Name, IReadOnlyList<int> Tabs);

    [Theory]
    [InlineData("00FA" + "00" + "00" + "02" + "0000" + "0001" + "0001" + "0000")]
    [InlineData("00FD" + "00" + "00" + "0004" + "0000000000000000" + "01")]
    [InlineData("0100" + "00" + "00" + "0008")]
    [InlineData("0101" + "00" + "00" + "0002" + "41" + "42" + "0002" + "0001" + "0004")]
    [InlineData("0102" + "00" + "00" + "0004" + "02" + "0301" + "0500")]
    [InlineData("0102" + "00" + "00" + "FFFF" + "01" + "1701")]   // a global switch, of no tab: nothing to do
    public void Each_message_is_framed_by_its_1_0_1_id_whole_or_not_at_all(string hex)
    {
        byte[] message = Convert.FromHexString(hex), next = Convert.FromHexString("00FD" + "00" + "00" + "0001" + "0000000000000000" + "00");
        var split = InstanceSessionPoe2.Split([.. message, .. next], out int rest, Wire);
        Assert.Equal((2, message.Length + next.Length), (split.Count, rest));
        Assert.Equal(message.Length, split[0].Length);
        for (int cut = 2; cut < message.Length; cut++) Assert.Empty(InstanceSessionPoe2.Split(message.AsSpan(..cut), out _, Wire));
        var s = new Stash(Specials, Everywhere);
        foreach (byte[] m in split) s.Session.Handle(m, 1);                          // none stops the session
        byte[] guild = [.. split[0]];
        guild[3] = InstanceStash.Guild;
        var before = s.Session.StashTabSettings;
        Assert.Empty(s.Session.Handle(guild, 1));                                    // the guild's list is another
        Assert.Equal(before, s.Session.StashTabSettings);
    }

    [Fact]
    public void The_merchants_tabs_keep_their_order_in_their_own_list()
    {
        var saves = new List<IReadOnlyList<SavedStashTabSettings>>();
        SavedStashTab[] bought = [new(MerchantType, "M1"), new(3, "Currency"), new(MerchantType, "M2")];
        InstanceSessionPoe2 Session(IReadOnlyList<SavedStashTabSettings>? settings) => new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58),
            stashTabs: bought, stashLayouts: Layouts(), stashSettings: settings, onStashSettings: saves.Add);
        var s = Session(null);
        s.Handle(AreaGenerated, 0);

        // The client's own folder takes 0 and stands at index 2 of the trade list, which the server's list does not have.
        s.Handle(Convert.FromHexString("00EC" + "00" + "02" + "03" + "0002" + "0000" + "0001" + "0001" + "0000" + "0002"), 1);

        Assert.Equal([(4, 2), (6, 1)], Assert.Single(saves).Where(t => t.Tab is 4 or 6).Select(t => (t.Tab, t.Position!.Value)));
        var again = InstanceStashPoe2.TradeTabs(bought, saves[0]);
        Assert.Equal([("M1", 0x804u, (ushort)2), ("M2", 0x806u, (ushort)1)], again.Select(t => (t.Name, t.Inventory, t.Position)));
        Assert.Empty(s.StashTabPositions);
    }

    [Fact]
    public void Auth_keeps_the_settings_beside_the_stash_and_nobody_elses()
    {
        var store = new OneAccount();
        var service = new AccountService(store);
        var account = service.Register("tester", "secret").Value!;
        service.CreateCharacter(account.Id, "Hero", CharacterClass.Witch);
        service.SetItemsAndStash("Hero", [], Everywhere);
        SavedStashTabSettings[] settings = [new(0, 3), new(4, 0, 1u << 3, true)];

        Assert.True(service.SetStashSettings("Hero", settings).Ok);
        service.SetStashFolders("Hero", [new("F", [0], 5, 2)]);

        var kept = service.GetAccount(account.Id)!;
        Assert.Equal(settings, kept.Poe2StashSettings);
        Assert.Equal(Everywhere, kept.Poe2Stash);
        Assert.Equal((5u, 2), (kept.Poe2StashFolders![0].Colour, kept.Poe2StashFolders[0].Position));
        Assert.False(service.SetStashSettings("Nobody", settings).Ok);
    }

    sealed class OneAccount : IAccountStore
    {
        Account? _account;
        Character? _character;
        public Account? FindAccount(string name) => _account;
        public Account? GetAccount(Guid id) => _account;
        public void AddAccount(Account account) => _account = account;
        public void UpdateAccount(Account account) => _account = account;
        public IReadOnlyList<Character> CharactersOf(Guid accountId) => _character is null ? [] : [_character];
        public Character? FindCharacter(string name) => _character?.Name == name ? _character : null;
        public Character? GetCharacter(Guid id) => _character;
        public void AddCharacter(Character character) => _character = character;
        public void UpdateCharacter(Character character) => _character = character;
        public void DeleteCharacter(Guid id) => _character = null;
    }
}
