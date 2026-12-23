using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>PoE2 wave 105: the endgame's Atlas layout and progress (Poe2Atlas), waystone runs (Poe2Waystones), the
/// hub and map state (Poe2Endgame) and the session's /atlas commands and map objective, with the real ids and hashes of
/// G_Endgame_Town and two maps (build 26744644). Poe2Endgame and the served areas are global: the tests of this class
/// run one at a time and reset them after.</summary>
[Collection(nameof(LaterActsPoe2Tests))]   // both change Poe2Areas' static later-act table
public class EndgamePoe2Tests : IDisposable
{
    static readonly Poe2Areas.Area Hub = new("G_Endgame_Town", 6510, 65, [], Town: true, Act: 10);
    static readonly Poe2Areas.Area Blooming = new("MapBloomingField", 0x1234, 65, [], Act: 10);
    static readonly Poe2Areas.Area Savanna = new("MapSavanna", 0x2345, 65, [], Act: 10);
    const string CrowBell = "Metadata/Monsters/CrowBell/CrowBellBossMap_";

    static readonly Poe2Atlas.Rules Rules = new("G_Endgame_Town", ["Grass", "Forest"],
        [
            new("MapBloomingField", new Dictionary<string, int> { ["Grass"] = 25, ["Forest"] = 25 }),
            new("MapSavanna", new Dictionary<string, int> { ["Grass"] = 25 }),
            new("MapUberBoss_IronCitadel", new Dictionary<string, int> { ["Grass"] = 0 }),
        ],
        new Dictionary<string, IReadOnlyList<string>> { ["MapBloomingField"] = [CrowBell] });

    public EndgamePoe2Tests()
    {
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([Hub, Blooming, Savanna]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll) = (Rules, true, false);
    }

    public void Dispose()
    {
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll) = (null, false, false);
    }

    [Theory]
    [InlineData(true, false, null, false)]
    [InlineData(true, false, "Visited-G1_1", false)]
    [InlineData(true, false, "DoryaniGoToZigguratEndgameSeen", true)]
    [InlineData(true, false, "EndGameAvailable", true)]
    [InlineData(true, false, "EndGameEnabled", true)]
    [InlineData(true, false, "Visited-G_Endgame_Town", true)]
    [InlineData(true, true, null, true)]
    [InlineData(false, false, "EndGameAvailable", false)]
    [InlineData(false, true, null, false)]
    public void Walking_to_the_hub_checks_saved_progress_before_requesting_travel(bool enabled, bool openToAll,
        string? savedFlag, bool allowed)
    {
        Poe2Endgame.OpenToAll = openToAll;
        var exit = new AreaTransitionObjectPoe2(220, 200, Hub.Hash);
        string[] flags = savedFlag is null ? [] : [savedFlag];
        var session = Session(Blooming, flags: flags, on: enabled, exits: [exit]);
        Assert.Empty(session.Tick(0));
        session.Handle(Convert.FromHexString("00630080B400000000"), 0); // walk east
        var sent = session.Tick(1.5);

        if (allowed)
        {
            Assert.Equal([InstanceProtocolPoe2.ChangeArea(Hub.Hash)], sent);
            Assert.Same(exit, session.LeavingBy);
            Assert.Equal(Hub.Hash, session.LeavingTo);
        }
        else
        {
            Assert.Empty(sent);
            Assert.Null(session.LeavingBy);
            Assert.Null(session.LeavingTo);
            Assert.Empty(session.Tick(2));
        }
        Assert.True(session.QuestFlags.SetEquals(flags));
    }

    [Fact]
    public void An_ordinary_exit_still_works_with_a_locked_hub()
    {
        var exit = new AreaTransitionObjectPoe2(220, 200, Savanna.Hash);
        var session = Session(Blooming, on: false, exits: [exit]);
        Assert.Empty(session.Tick(0));
        session.Handle(Convert.FromHexString("00630080B400000000"), 0);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Savanna.Hash)], session.Tick(1.5));
        Assert.Same(exit, session.LeavingBy);
    }

    [Theory]
    [InlineData(true, true, false, null, false)]
    [InlineData(true, true, false, "Visited-G_Endgame_Town", true)]
    [InlineData(true, true, true, null, true)]
    [InlineData(true, false, false, "EndGameAvailable", false)]
    [InlineData(false, false, false, "Visited-G_Endgame_Town", false)]
    public void A_saved_hub_waypoint_does_not_grant_access(bool served, bool enabled, bool openToAll,
        string? savedFlag, bool allowed)
    {
        if (!served)
        {
            Poe2Areas.ServeEndgame([]);
            (Poe2Endgame.Rules, Poe2Endgame.Enabled) = (null, false);
        }
        Poe2Endgame.OpenToAll = openToAll;
        var town = Poe2Areas.ById("G1_town")!;
        var quests = new Poe2Quests([], [new(Hub.Id, Hub.Hash, Hub.Act, true), new(town.Id, town.Hash, town.Act, true)]);
        string[] flags = savedFlag is null ? [] : [savedFlag];
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30),
            questFlags: flags, quests: quests, waypoints: [Hub.Id, town.Id], area: Poe2Areas.ById("G1_2"))
            { EndgameOn = enabled };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        static byte[] Pin(ushort hash) => Convert.FromHexString($"005B00{hash:X4}0000100200");

        var sent = session.Handle(Pin(Hub.Hash), 1);
        if (allowed)
        {
            Assert.Equal([InstanceProtocolPoe2.ChangeArea(Hub.Hash)], sent);
            Assert.Equal(Hub.Hash, session.LeavingTo);
            Assert.True(session.LeavingAtWaypoint);
        }
        else
        {
            Assert.Empty(sent);
            Assert.Null(session.LeavingTo);
            Assert.False(session.LeavingAtWaypoint);
            Assert.Equal([InstanceProtocolPoe2.ChangeArea(town.Hash)], session.Handle(Pin(town.Hash), 2));
            Assert.Equal(town.Hash, session.LeavingTo);
        }
        Assert.True(session.QuestFlags.SetEquals(flags));
        Assert.True(session.Waypoints.SetEquals([Hub.Id, town.Id]));
    }

    // A synthetic dialogue exercises the quest-save callback without assuming how the campaign reaches the NPC.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_saved_hub_waypoint_still_requires_progress_after_reopening_sqlite(bool finish)
    {
        const string name = "HubProbe", flag = "DoryaniGoToZigguratEndgameSeen";
        var quests = new Poe2Quests([flag], [new(Hub.Id, Hub.Hash, Hub.Act, true)]);
        var npc = new ServerObjectPoe2("Test/Guide", 210, 200, ["Positioned", "NPC"])
        {
            Talks = new Dictionary<int, NpcTalk> { [0] = new(0, "Quests", Sets: [flag]) }
        };
        InstanceSessionPoe2 Connect(AccountService accounts)
        {
            var saved = accounts.FindCharacter(name);
            Assert.NotNull(saved);
            Assert.Equal([Hub.Id], saved.Waypoints);
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30),
                walkSpeed: 10, serverObjects: [npc], exits: [new(220, 200, Hub.Hash)], quests: quests,
                area: Poe2Areas.ById("G1_2"), questFlags: saved.QuestFlags, waypoints: saved.Waypoints,
                onQuestFlags: flags => Assert.True(accounts.SetQuestFlags(name, [.. flags]).Ok)) { EndgameOn = true };
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            return session;
        }

        var hubPin = Convert.FromHexString($"005B00{Hub.Hash:X4}0000100200");
        var folder = Directory.CreateTempSubdirectory("hub-access-");
        string path = Path.Combine(folder.FullName, "saves.db");
        try
        {
            using (var db = new SaveDatabase(path))
            {
                var store = new SqliteAccountStore(db);
                var account = new Account(Guid.NewGuid(), "Probe", "hash", "salt", DateTimeOffset.UtcNow);
                store.AddAccount(account);
                var accounts = new AccountService(store);
                Assert.True(accounts.CreateCharacter(account.Id, name, CharacterClass.Warrior).Ok);
                Assert.True(accounts.SetWaypoints(name, [Hub.Id]).Ok);
                var session = Connect(accounts);
                Assert.Empty(session.Handle(hubPin, 0));
                uint guide = session.ServerObjectId(0);
                session.Handle(Convert.FromHexString($"01A5002000C2660400FF08{guide:X8}000000D2000000C8"), 0);
                session.Handle(InstanceCombatPoe2Tests.Release, 0);
                session.Tick(1);
                Assert.Contains(InstanceNpcsPoe2.Talk(guide, 0), session.Handle(Convert.FromHexString("00A10000"), 1));
                Assert.False(Poe2Endgame.Unlocked(session.QuestFlags));
                if (finish) session.Handle(Convert.FromHexString("00A400"), 2);
                Assert.Equal(finish, Poe2Endgame.Unlocked(session.QuestFlags));
            }

            using var reopened = new SaveDatabase(path);
            var reloaded = new AccountService(new SqliteAccountStore(reopened));
            var pin = Connect(reloaded);
            var walk = Connect(reloaded);
            Assert.True(pin.QuestFlags.SetEquals(finish ? [flag] : []));
            Assert.Empty(walk.Tick(0));
            walk.Handle(Convert.FromHexString("00630080B400000000"), 0);
            byte[][] expected = finish ? [InstanceProtocolPoe2.ChangeArea(Hub.Hash)] : [];
            Assert.Equal(expected, walk.Tick(1.5));
            Assert.Equal(expected, pin.Handle(hubPin, 1));
            Assert.Equal(finish ? Hub.Hash : (ushort?)null, walk.LeavingTo);
            Assert.Equal(walk.LeavingTo, pin.LeavingTo);
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void The_layout_is_a_hex_grid_around_the_hub_with_maps_of_its_biomes()
    {
        var a = Poe2Atlas.Generate(Rules, 7);
        var b = Poe2Atlas.Generate(Rules, 7);

        Assert.Equal(a.Nodes.Select(n => (n.Q, n.R, n.Area, n.Biome)), b.Nodes.Select(n => (n.Q, n.R, n.Area, n.Biome)));
        Assert.Equal(("G_Endgame_Town", 0, 0), (a.Nodes[0].Area, a.Nodes[0].Q, a.Nodes[0].R));
        Assert.Equal(6, a.Nodes[0].Links.Count);   // the hub's ring is whole
        Assert.InRange(a.Nodes.Count, 200, 3 * Poe2Atlas.DefaultRings * (Poe2Atlas.DefaultRings + 1) + 1);
        // Only weighted maps, never the hub again nor a map of weight 0; Savanna only on grass.
        Assert.All(a.Nodes.Skip(1), n => Assert.Contains(n.Area, new[] { "MapBloomingField", "MapSavanna" }));
        Assert.All(a.Nodes.Where(n => n.Area == "MapSavanna"), n => Assert.Equal("Grass", n.Biome));
        // Links are mutual and between grid neighbours.
        foreach (var n in a.Nodes)
            foreach (int l in n.Links)
            {
                Assert.Contains(n.Id, a.Nodes[l].Links);
                Assert.Equal(1, Poe2Atlas.Distance(n.Q, n.R, a.Nodes[l].Q, a.Nodes[l].R));
            }
        Assert.NotEqual(a.Nodes.Select(n => n.Area), Poe2Atlas.Generate(Rules, 8).Nodes.Select(n => n.Area));
    }

    [Fact]
    public void Completing_a_node_reveals_its_neighbours()
    {
        var layout = Poe2Atlas.Generate(Rules, 7);
        var state = new Poe2Atlas.State(layout);

        Assert.Equal(layout.Nodes[0].Links.Order(), state.Runnable.Select(n => n.Id).Order());
        int first = layout.Nodes[0].Links[0];
        int far = layout.Nodes.First(n => Poe2Atlas.Distance(n.Q, n.R, 0, 0) == 3).Id;
        Assert.False(state.CanRun(far));
        Assert.Null(state.Complete(far));

        var revealed = state.Complete(first)!;

        Assert.True(state.IsCompleted(first));
        Assert.False(state.CanRun(first));
        Assert.All(revealed, id => Assert.Contains(id, layout.Nodes[first].Links));
        Assert.NotEmpty(revealed);
        Assert.Null(state.Complete(first));   // done already
        // A saved state comes back the same.
        var again = new Poe2Atlas.State(layout, Poe2Endgame.Save(state).Completed);
        Assert.Equal(state.Runnable.Select(n => n.Id), again.Runnable.Select(n => n.Id));
    }

    [Fact]
    public void A_waystone_sets_the_area_level_and_its_mods_the_rewards()
    {
        var tiers = new Poe2Waystones.Tiers(new Dictionary<int, int> { [1] = 65, [15] = 79, [16] = 80 });
        var run = Poe2Waystones.Run(15,
        [
            ("map_pack_size_+%_final_from_map", 8), ("map_item_drop_rarity_+%_final_from_map", 14),
            ("map_number_of_magic_and_rare_packs_+%_final_and_rare_monster_modifiers_chance_+%_final_from_map", 25),
            ("map_number_of_rare_packs_+%", 25), ("map_item_drop_quantity_+%", 10), ("map_map_item_drop_chance_+%_final_from_map", 15),
            ("map_monsters_damage_+%", 20),
        ], tiers);

        Assert.Equal(new Poe2Waystones.MapRun(15, 79, ItemQuantity: 10, ItemRarity: 14, PackSize: 8, MagicPacks: 25, RarePacks: 50,
            WaystoneChance: 15), run);
        Assert.Equal(80, Poe2Waystones.Run(40, [], tiers).AreaLevel);   // clamped to tier 16
        Assert.Equal(66, Poe2Waystones.Run(2, []).AreaLevel);           // without MapTiers: 64 + tier
        Assert.Equal(1080, run.PackCells(1000));
        var rules = new Poe2MonsterRarity.AreaRules(5, 5, 600, 400, [], [], new HashSet<string>());
        var adjusted = run.Adjust(rules)!;
        Assert.Equal((750, 600, 6.25), (adjusted.MagicChance, adjusted.RareChance, adjusted.MagicPacks));
        Assert.Same(rules, Poe2Waystones.Run(1, []).Adjust(rules));
    }

    [Fact]
    public void A_map_opens_with_six_portals_and_its_instance_is_kept()
    {
        var state = Poe2Endgame.StateOf("Exile")!;
        int node = state.Runnable[0].Id;
        Assert.Equal(Poe2Atlas.SeedFor("Exile"), state.Seed);
        Assert.Contains("no node", Poe2Endgame.Activate("Exile", 9999, new(1, 65)).Why);

        var (map, why) = Poe2Endgame.Activate("Exile", node, new(3, 67));

        Assert.Null(why);
        Assert.Equal((node, Poe2Endgame.Portals), (map!.Node, map.PortalsLeft));
        Assert.Equal(map, Poe2Endgame.TakePortal("Exile"));
        Poe2Endgame.Entered("Exile", map.Hash, 42);
        Assert.Equal(42ul, Poe2Endgame.TakePortal("Exile")!.Instance);
        for (int i = 2; i < Poe2Endgame.Portals; i++) Assert.NotNull(Poe2Endgame.TakePortal("Exile"));
        Assert.Null(Poe2Endgame.TakePortal("Exile"));   // spent
        Assert.Null(Poe2Endgame.Activate("Exile", node, new(3, 67)).Why);   // another waystone opens it again
        Assert.Equal(Poe2Endgame.Portals, Poe2Endgame.OpenOf("Exile")!.PortalsLeft);
        Assert.Contains("not revealed", Poe2Endgame.Activate("Exile", state.Layout.Nodes.First(n => !state.IsRevealed(n.Id)).Id, new(1, 65)).Why);
    }

    [Fact]
    public void The_hub_opens_with_the_campaigns_flags()
    {
        Assert.False(Poe2Endgame.Unlocked(["Visited-G1_1"]));
        Assert.True(Poe2Endgame.Unlocked(["DoryaniGoToZigguratEndgameSeen"]));
        Assert.True(Poe2Endgame.IsHub(6510));
        Assert.Equal(Hub, Poe2Areas.ByHash(6510));

        var locked = Session(Blooming);
        Assert.Single(locked.Handle(Chat("/atlas hub"), 1));   // a chat line: not yet
        Assert.Null(locked.LeavingTo);

        var open = Session(Blooming, flags: ["EndGameAvailable"]);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(6510)], open.Handle(Chat("/atlas hub"), 1));
        Assert.True(open.LeavingAtWaypoint);
        // The World panel's pin of the hub travels too.
        var pin = Session(Blooming, flags: ["EndGameAvailable"]);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(6510)], pin.Handle(Convert.FromHexString("005B00196E00001002" + "00"), 1));
        // Off: /atlas is any chat line.
        Assert.Empty(Session(Blooming, flags: ["EndGameAvailable"], on: false).Handle(Chat("/atlas hub"), 1));
    }

    static readonly Poe2Items.ItemType Waystone = new("Metadata/Items/MapKeys/MapKeyTier3", 803, "Waystone (Tier 3)", 0x5a5a5a5a, 1, 1, 1, 1,
        ["Base"], WaystoneTier: 3);

    [Fact]
    public void A_waystone_run_from_the_hub_takes_the_waystone_and_a_portal_into_the_node()
    {
        var hub = Session(Hub, flags: ["EndGameAvailable"], items: [new SavedItem(1, 0, 0, Waystone.Hash, 1)]);
        var state = Poe2Endgame.StateOf("Exile")!;
        var node = state.Runnable.First();

        var sent = hub.Handle(Chat($"/atlas run {node.Id}"), 1);

        Assert.Equal(InstanceProtocolPoe2.ChangeArea(Poe2Areas.ById(node.Area)!.Hash), sent[^1]);
        Assert.DoesNotContain(hub.MainInventory, e => e.Item.TypeHash == Waystone.Hash);
        Assert.Equal((node.Id, 67, Poe2Endgame.Portals - 1), (hub.EnteringMap!.Node, hub.EnteringMap.Run.AreaLevel, Poe2Endgame.OpenOf("Exile")!.PortalsLeft));
        // Without a waystone, outside the hub or for a hidden node: a chat line and no travel.
        var empty = Session(Hub, flags: ["EndGameAvailable"]);
        Assert.Single(empty.Handle(Chat($"/atlas run {node.Id}"), 1));
        Assert.Null(empty.LeavingTo);
        var away = Session(Blooming, items: [new SavedItem(1, 0, 0, Waystone.Hash, 1)]);
        Assert.Single(away.Handle(Chat($"/atlas run {node.Id}"), 1));
        Assert.Null(away.LeavingTo);
        // Back in the hub, /atlas enter takes another portal into the same map.
        var back = Session(Hub);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Poe2Areas.ById(node.Area)!.Hash)], back.Handle(Chat("/atlas enter"), 1));
        Assert.Equal(Poe2Endgame.Portals - 2, Poe2Endgame.OpenOf("Exile")!.PortalsLeft);
    }

    [Fact]
    public void Killing_the_map_boss_completes_the_node_and_saves_the_atlas()
    {
        var state = Poe2Endgame.StateOf("Exile")!;
        var node = state.Runnable.First(n => n.Area == "MapBloomingField");
        var (map, _) = Poe2Endgame.Activate("Exile", node.Id, new(1, 65));
        var saved = new List<SavedAtlasPoe2>();
        Poe2Monster[] monsters =
        [
            new(CrowBell, 1, 65, new MonsterObjectPoe2(201, 200, 1, MonsterObjectPoe2.BaseComponents)),
            new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 65, new MonsterObjectPoe2(260, 260, 100, MonsterObjectPoe2.BaseComponents)),
        ];
        var session = Session(Blooming, monsters: monsters, run: map!.Run, onAtlas: saved.Add);

        Assert.Equal(InstanceSessionPoe2.MapObjective.MapBoss, session.Objective);
        session.Handle(Convert.FromHexString("01A500" + Poe2StartingSkills.PunchId.ToString("X8") + "0400FF00" + "00000001" + "00000000"), 0);
        session.Tick(0.4);

        Assert.True(state.IsCompleted(node.Id));
        Assert.Contains(node.Id, Assert.Single(saved).Completed);
        Assert.True(Poe2Endgame.OpenOf("Exile")!.Completed);
    }

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();

    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));

    static InstanceSessionPoe2 Session(Poe2Areas.Area area, IEnumerable<string>? flags = null, bool on = true,
        IEnumerable<SavedItem>? items = null, IReadOnlyList<Poe2Monster>? monsters = null, Poe2Waystones.MapRun? run = null,
        Action<SavedAtlasPoe2>? onAtlas = null, IReadOnlyList<AreaTransitionObjectPoe2>? exits = null)
    {
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6, Skills: [.. WarriorSkills]);
        var session = new InstanceSessionPoe2(player, walkSpeed: 10, questFlags: flags, quests: Poe2Quests.Empty, area: area,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Waystone.Id] = Waystone }, items: items, monsters: monsters,
            random: new Random(1), exits: exits)
        { EndgameOn = on, EndgameCharacter = "Exile", MapRun = run, OnAtlas = onAtlas };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }
}
