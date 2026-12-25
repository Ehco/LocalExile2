using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>What the special tabs put on the wire, read to the last byte with models of client 1.0.1's own readers (build
/// 27643583; the addresses are at each). A buffer of inventories renumbered every 14 bytes lost its place at the first
/// 22-byte sub-stash: the client stopped with "Unable to deserialise packet with pid 223. Last PID was 236".</summary>
public partial class SubStashesPoe2Tests
{
    static readonly Poe2WireIds Wire = Poe2WireIds.Client101;

    // Every type's real size and InventoryType, the 16 tiers, the 25 enabled unique categories and the page groups.
    // LE2_STASH_LAYOUTS names a generated stash-layouts.json to read instead.
    static Poe2StashLayouts EveryTab(IReadOnlyList<byte> given)
    {
        static IReadOnlyList<Poe2StashLayouts.SubGroup> Groups(params (byte Kind, byte Group, string? Item)[] groups) =>
            [.. groups.Select(g => new Poe2StashLayouts.SubGroup(g.Kind, g.Group, $"{g.Group}", new HashSet<string>(g.Item is null ? [] : [g.Item])))];
        var layouts = Environment.GetEnvironmentVariable("LE2_STASH_LAYOUTS") is { Length: > 0 } path ? Poe2StashLayouts.Load(path) : new(
            [new(0, "NormalStash", 12, 12), new(3, "CurrencyStash", 53, 4, 18), new(4, "UniqueStash", 154, 4, 24), new(5, "MapStash", 12, 8, 23),
                new(8, "EssenceStash", 90, 4, 21), new(9, "FragmentStash", 18, 6, 22), new(15, "DeliriumStash", 60, 1, 30),
                new(17, "FlaskStash", 250, 4, 46), new(18, "GemStash", 250, 2, 47), new(19, "SocketableStash", 236, 1, 60),
                new(20, "ExpeditionStash", 24, 4, 61), new(21, "RitualStash", 42, 1, 62), new(22, "BreachStash", 13, 5, 69),
                new(23, "AbyssStash", 12, 3, 71), new(24, "RelicStash", 12, 12, 72)],
            [], new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.Slot>>(),
            mapTiers: Enumerable.Range(1, 16).Select(t => new Poe2StashLayouts.MapTier(t, $"{t}", "Map")),
            waystones: new Dictionary<string, int> { [Tier1.Id] = 1, [Tier2.Id] = 2 },
            uniqueTypes: Enumerable.Range(0, 34).Select(r => new Poe2StashLayouts.UniqueType(r, $"Type{r}", $"Category {r}", 2, 2, r is > 0 and < 10)),
            subGroups: new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.SubGroup>>
            {
                [9] = Groups((1, 0, Tablet.Id), (1, 1, null), (1, 2, null), (1, 3, null), (1, 4, null), (1, 5, null), (1, 6, null), (1, 7, null),
                    (1, 8, null), (2, 0, null), (2, 1, null)),
                [22] = Groups((1, 0, null), (1, 1, null), (1, 2, null), (1, 3, null), (1, 4, null)),
                [24] = Groups((1, 0, Urn.Id), (1, 1, null), (1, 2, null), (1, 3, null), (1, 4, null), (1, 5, null), (1, 6, null), (1, 7, null)),
            });
        layouts.GivenTabs = given;
        return layouts;
    }

    static InstanceSessionPoe2 EveryTabWorld(IReadOnlyList<byte> given, IReadOnlyList<SavedStashTab>? saved = null,
        IEnumerable<SavedItem>? stash = null, IEnumerable<SavedItem>? items = null)
    {
        var types = new[] { Wisdom, Tier1, Tier2, Tablet, Urn }.ToDictionary(t => t.Id);
        return new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: types, items: items, stash: stash,
            stashTabs: saved, stashLayouts: EveryTab(given));
    }

    /// <summary>The client's side of the stash: its inventory manager and its tab lists.</summary>
    sealed partial class Client
    {
        public sealed record Inventory(byte Kind, byte Row, byte Width, byte Height, ulong? Key)
        {
            public Dictionary<uint, (byte X, byte Y)> Items { get; } = [];
        }

        public sealed class Tab
        {
            public uint Inventory;
            public ulong? Key;
            public ushort Parent;
            public byte Type;
            public bool Loaded;
            public string Name = "";
            public uint Colour, Affinities;
            public ushort Position;
            public bool Public;
        }

        public readonly Dictionary<uint, Inventory> Inventories = [];
        public List<Tab> Tabs = [];
        int _last;

        /// <summary>Reads one sent buffer whole; false for a message of no concern here.</summary>
        public bool Read(byte[] wire)
        {
            // Every read is checked: past the end the client waits for more bytes, and never gets them.
            int at = 0;
            byte U8() => at < wire.Length ? wire[at++] : throw new InvalidDataException($"pid {_last} is cut short");
            ushort U16() => (ushort)(U8() << 8 | U8());
            uint U32() => (uint)(U16() << 16 | U16());
            ulong Raw64() { ulong v = 0; for (int i = 0; i < 8; i++) v |= (ulong)U8() << (8 * i); return v; }
            uint Compact()   // 0x1409fbb70, its first two forms
            {
                byte b = U8();
                Assert.True(b < 0xc0);
                return b < 0x80 ? b : (uint)((b & 0x3f) << 8 | U8());
            }
            void Skip(int bytes) { for (; bytes > 0; bytes--) U8(); }
            string Text() { var r = new LoginReader(wire.AsSpan(at)); string s = r.WStr(); Skip(r.Position); return s; }

            List<Tab> List()   // 0x142574fd0, each record 0x1421375d0
            {
                var tabs = new List<Tab>();
                for (int n = U16(); n > 0; n--)
                {
                    var tab = new Tab { Inventory = U32() };
                    tab.Colour = U32();
                    tab.Name = Text();
                    Skip(U16());
                    tab.Position = U16();
                    byte flags = U8();
                    tab.Public = (flags & 8) != 0;
                    tab.Loaded = (U8() & 2) != 0;
                    tab.Parent = U16();
                    U8(); U8(); U8();
                    tab.Type = U8();
                    if ((flags & 0x20) != 0) tab.Key = Raw64();
                    if ((flags & 0x10) != 0) U8();
                    if ((flags & 0x40) != 0) tab.Affinities = BinaryPrimitives.ReverseEndianness(U32());   // raw
                    tabs.Add(tab);
                }
                return tabs;
            }

            while (at < wire.Length)
            {
                ushort pid = U16();
                switch (pid)
                {
                    case 0xec:   // 0x140e43660 → 0x1429364a0; the manager 0x142145c00
                    {
                        U8();
                        Assert.Equal(0, U8());
                        uint id = U32();
                        byte kind = U8(), row = U8(), width = U8(), height = U8(), flags = U8();
                        ulong? key = (flags & 8) != 0 ? Raw64() : null;
                        if ((flags & 0x10) != 0) { U32(); U32(); U32(); U32(); }
                        Assert.Equal(0u, Compact());
                        Assert.True(Inventories.TryAdd(id, new(kind, row, width, height, key)), $"inventory 0x{id:x} twice");
                        break;
                    }
                    case 0xeb:   // 0x142556d30 → 0x142bb31c0, an item 0x142936b30; the manager 0x142145b60 stops on an unknown inventory
                    {
                        U8(); U8();
                        var into = Inventories[U32()];
                        U32();
                        uint removed = U32();
                        if (removed == uint.MaxValue) into.Items.Clear();
                        else for (; removed > 0; removed--) into.Items.Remove(U32());
                        for (uint added = U32(); added > 0; added--)
                        {
                            uint id = U32();
                            byte x = U8(), y = U8();
                            Assert.True(x < into.Width && y < into.Height);
                            into.Items[id] = (x, y);
                            Skip(U16());
                        }
                        if (U8() != 0) { U32(); U32(); U32(); U32(); }
                        break;
                    }
                    case 0x28:   // 0x142556490, up to the first local player's tabs; the rest is the fixed tail of EnterArea
                        U8();
                        Compact();
                        U8();
                        Assert.Equal(1, U8());
                        Tabs = List();
                        Assert.Empty(List());
                        for (int n = U8(); n > 0; n--) { U32(); U32(); }
                        Text();
                        Skip(3);
                        Assert.Equal(1, U8());
                        Skip(12);
                        break;
                    case 0x160:   // 0x142556b20
                        U8();
                        Assert.Equal(0, U8());
                        Tabs = List();
                        break;
                    case 0xf5:   // 0x1421737a0; the handler 0x1424e588e
                    {
                        U8();
                        Assert.Equal(0, U8());
                        var tab = Tabs[U16()];
                        tab.Inventory = U32();
                        tab.Loaded = true;
                        break;
                    }
                    default:
                        if (at == 2) return false;
                        throw new InvalidDataException($"Unable to deserialise packet with pid {pid}. Last PID was {_last}");
                }
                _last = pid;
            }
            Assert.Equal(wire.Length, at);
            return true;
        }

        /// <summary>Every tab shows an inventory the client has; a sub-stash's has its record's key and its tab's kind.</summary>
        public void Check()
        {
            foreach (var tab in Tabs.Where(t => t.Type != InstanceStashPoe2.Folder))   // a folder has none
            {
                var inventory = Inventories[tab.Inventory];
                Assert.True(tab.Loaded);
                Assert.Equal(tab.Key, inventory.Key);
                Assert.Equal(InstanceStashPoe2.TabRow, inventory.Row);
                if (tab.Key is null) continue;
                var parent = Tabs[tab.Parent];
                Assert.Null(parent.Key);
                Assert.Equal(parent.Type, tab.Type);
                Assert.Equal(Inventories[parent.Inventory].Kind, inventory.Kind);
            }
            var inventories = Tabs.Where(t => t.Type != InstanceStashPoe2.Folder).Select(t => t.Inventory).ToList();
            Assert.Equal(inventories.Count, inventories.Distinct().Count());
        }
    }

    static Client Entered(InstanceSessionPoe2 session)
    {
        var client = new Client();
        foreach (byte[] message in session.Handle(AreaGenerated, 0)) client.Read(Wire.ToWire(message));
        client.Check();
        return client;
    }

    public static TheoryData<byte[], int> Given()
    {
        var data = new TheoryData<byte[], int> { { [], 0 }, { [.. Poe2StashLayouts.SpecialTabs], 96 + 25 + 11 * 6 + 5 * 6 + 8 * 6 } };
        foreach (byte type in Poe2StashLayouts.SpecialTabs)
            data.Add([type], type switch { 5 => 96, 4 => 25, 9 => 66, 22 => 30, 24 => 48, _ => 0 });
        return data;
    }

    [Theory]
    [MemberData(nameof(Given))]
    public void The_client_reads_a_whole_entry_with_the_given_tabs(byte[] types, int subStashes)
    {
        var session = EveryTabWorld(types);
        var client = Entered(session);

        Assert.Equal(4 + types.Length + subStashes, client.Tabs.Count);
        Assert.Equal(InstanceInventoriesPoe2.PlayerDefaults.Length + client.Tabs.Count, client.Inventories.Count);
        Assert.Equal(types, client.Tabs.Skip(4).Where(t => t.Key is null).Select(t => t.Type));

        // The next entry, the tabs saved and the switch off, is the same.
        var again = Entered(EveryTabWorld([], session.BoughtStashTabs));
        Assert.Equal(client.Inventories.Select(i => (i.Key, i.Value.Kind, i.Value.Key)), again.Inventories.Select(i => (i.Key, i.Value.Kind, i.Value.Key)));
    }

    [Fact]
    public void The_client_reads_the_items_the_lists_and_the_answers_of_every_tab()
    {
        const int map = 9, fragment = 8;   // the storage indices SpecialTabs gives them
        var saved = Poe2StashLayouts.SpecialTabs.Select(t => new SavedStashTab(t, $"Tab {t}")).ToList();
        uint tier2 = InstanceStashPoe2.SubStashInventoryId(map, 6 + 3), tablets = InstanceStashPoe2.SubStashInventoryId(fragment, 2);
        var s = EveryTabWorld([], saved, stash: [new(tier2, 11, 7, Tier2.Hash, 1), new(tablets, 3, 1, Tablet.Hash, 1)], items: [In(Tier1, 0)]);
        var client = Entered(s);
        Assert.Equal((11, 7), Assert.Single(client.Inventories[tier2].Items).Value);
        Assert.Equal((3, 1), Assert.Single(client.Inventories[tablets].Items).Value);

        void Answer(string wireId, byte[] message, int count)
        {
            byte[] sent = Wire.ToWire(message);
            Assert.Equal(wireId, Convert.ToHexString(sent, 0, 2));
            var read = Assert.Single(InstanceSessionPoe2.Split(sent, out int consumed, Wire));
            Assert.Equal(sent.Length, consumed);
            var answers = s.Handle(read, 1);
            Assert.Equal(count, answers.Count);
            Assert.All(answers, a => Assert.True(client.Read(Wire.ToWire(a))));
            client.Check();
        }

        // A page the client asks for: its record gets the inventory it had, by its index in the list.
        for (int i = 0; i < client.Tabs.Count; i++)
        {
            if (client.Tabs[i].Key is null) continue;
            uint inventory = client.Tabs[i].Inventory;
            client.Tabs[i].Inventory = 0;
            Answer("00F4", Request((ushort)i), 1);
            Assert.Equal(inventory, client.Tabs[i].Inventory);
        }

        // The held waystone put on its tier's third page by the page's key (0x142169000), and Ctrl + click out of it.
        Answer("002F", GridPickUp(Main, MainId(s, Tier1)), 2);
        Assert.NotNull(s.Held);
        Answer("0032", DropOnKey(0, map, Poe2StashLayouts.MapKey(1, 2), 5, 4), 2);
        var there = Assert.Single(client.Inventories[InstanceStashPoe2.SubStashInventoryId(map, 2)].Items);
        Assert.Equal((5, 4), there.Value);
        Answer("0114", Withdraw(map, there.Key), 2);
        Assert.Empty(client.Inventories[InstanceStashPoe2.SubStashInventoryId(map, 2)].Items);

        // The whole list again, after a rename.
        Answer("00FB", new LoginWriter().U16(InstanceStashTabsPoe2.RenameTabId).U8(0).U8(0).U16(map).RawU64(0).WStr("Maps").ToArray(), 1);
        Assert.Equal(4 + 14 + 265, client.Tabs.Count);
    }

    [Fact]
    public void A_buffer_of_inventories_of_both_lengths_is_renumbered_whole()
    {
        var slot = new InstanceInventoriesPoe2.Slot(InstanceStashPoe2.TabRow, 23, 12, 8, false, false);
        byte[] plain = InstanceInventoriesPoe2.AddInventory(0x804, slot), page = InstanceInventoriesPoe2.AddInventory(0x10400, slot, subStash: 0x0500_0000_0000_0031);
        byte[] buffer = [.. plain, .. page, .. page, .. plain];

        Assert.Equal(4, InstanceInventoriesPoe2.CountAddInventories(buffer));
        byte[] wire = Wire.ToWire(buffer);
        byte[] expected = [.. buffer];
        foreach (int at in new[] { 0, 14, 36, 58 }) (expected[at], expected[at + 1]) = (0, 0xec);
        Assert.Equal(expected, wire);
        Assert.Throws<InvalidDataException>(() => Wire.ToWire(buffer.AsSpan(..^1)));   // logged here rather than a client that stops
    }

    [Fact]
    public void The_switch_takes_one_for_every_tab_or_a_list_of_names()
    {
        Assert.Equal(Poe2StashLayouts.SpecialTabs, Poe2StashLayouts.ParseGivenTabs("1", out var unknown));
        Assert.Empty(unknown);
        foreach (string? none in new[] { null, "", " ", "0" }) Assert.Empty(Poe2StashLayouts.ParseGivenTabs(none, out unknown));
        Assert.Equal([3, 19, 5], Poe2StashLayouts.ParseGivenTabs("map, Currency,augment,Quad", out unknown).Select(t => (int)t));
        Assert.Equal(["Quad"], unknown);
        const string all = "Currency,Essence,Gem,Augment,Fragment,Map,Unique,Flask,Breach,Delirium,Ritual,Expedition,Abyss,Relic";
        Assert.Equal(Poe2StashLayouts.SpecialTabs, Poe2StashLayouts.ParseGivenTabs(all, out unknown));
    }
}
