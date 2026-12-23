using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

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
        Poe2TownPortals.Close("Exile");
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll) = (null, false, false);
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
    public void A_rare_and_unique_objective_survives_portal_travel_and_completes_only_once()
    {
        static Poe2Monster Target(string name, MonsterRarity rarity) => new(name, 1, 65,
            new MonsterObjectPoe2(201, 200, 1, MonsterObjectPoe2.BaseComponents) { Rarity = rarity });
        static void Defeat(InstanceSessionPoe2 session, int index, double at)
        {
            var punch = Convert.FromHexString($"01A500{Poe2StartingSkills.PunchId:X8}0400FF08{session.MonsterId(index):X8}000000C9000000C8");
            session.Handle(punch, at);
            session.Handle(Convert.FromHexString("01AC00"), at + 0.1);  // release before a held punch can retarget
            session.Tick(at + 0.4);
            Assert.Equal(0, session.MonsterLife(index));
        }

        var state = Poe2Endgame.StateOf("Exile")!;
        var node = state.Runnable.First(n => n.Area == Blooming.Id);
        var hub = Session(Hub, flags: ["EndGameAvailable"], items: [new SavedItem(1, 0, 0, Waystone.Hash, 1)]);
        hub.Handle(Chat($"/atlas run {node.Id}"), 0);
        var map = hub.EnteringMap!;
        var instances = new InstanceRegistry();
        var instance = instances.EnterNew(map.Hash, "Exile", seed: map.Seed);
        Poe2Endgame.Entered("Exile", map.Hash, instance.Id);
        string key = $"{instance.AreaHash:x4}|{instance.Id}";
        var saved = new List<SavedAtlasPoe2>();
        var memory = new Poe2InstanceMonsters();
        var visit = memory.Enter(key, () =>
            [Target("Normal1", MonsterRarity.Normal), Target("Normal2", MonsterRarity.Normal),
             Target("Rare", MonsterRarity.Rare), Target("Unique", MonsterRarity.Unique)]);
        var first = Session(Blooming, flags: ["EndGameAvailable"], monsters: visit.Monsters, run: map.Run, onAtlas: saved.Add,
            portalInstance: instance.Id);
        Assert.Equal(InstanceSessionPoe2.MapObjective.RareMonsters, first.Objective);
        Defeat(first, 0, 0);
        Defeat(first, 1, 1);
        Assert.False(state.IsCompleted(node.Id));
        Defeat(first, 2, 2);
        Assert.False(state.IsCompleted(node.Id));
        Assert.Empty(saved);
        // Cast and click the field portal. The Atlas device spends another portal on the way back in.
        first.Handle(Convert.FromHexString("00D000"), 3);
        first.Tick(5);
        var portal = first.TownPortal!.Value;
        Assert.Equal(Hub.Hash, portal.LeadsTo);
        first.Handle(Convert.FromHexString($"01A5002000C2660400FF08{portal.Id:X8}{portal.X:X8}{portal.Y:X8}"), 6);
        first.Tick(7);
        Assert.NotNull(first.LeavingByPortal);
        Assert.Equal(Hub.Hash, first.LeavingTo);
        Assert.Equal(instance.Id, Poe2TownPortals.Of("Exile")!.Instance);
        Assert.Equal(1, first.MonsterLife(3));
        Assert.Empty(saved);
        memory.Leave(visit, i => first.MonsterLife(i) <= 0);
        instances.Leave(instance.Id, "Exile");

        var back = Session(Hub, flags: ["EndGameAvailable"]);
        back.Handle(Chat("/atlas enter"), 0);
        Assert.Same(instance, instances.EnterExisting(back.EnteringMap!.Instance, "Exile", expectedArea: back.LeavingTo));
        Assert.Same(map.Run, back.EnteringMap.Run);
        Assert.Equal(Poe2Endgame.Portals - 2, Poe2Endgame.OpenOf("Exile")!.PortalsLeft);
        Poe2InstanceMonsters.Visit Rejoin() => memory.Enter($"{back.EnteringMap.Hash:x4}|{back.EnteringMap.Instance}",
            () => throw new InvalidOperationException("Rerolled the map"));
        var returned = Rejoin();
        Assert.Equal("Unique", Assert.Single(returned.Monsters).VarietyId);
        var second = Session(Blooming, monsters: returned.Monsters, run: back.EnteringMap.Run, onAtlas: saved.Add);
        var overlapping = Rejoin();
        var duplicate = Session(Blooming, monsters: overlapping.Monsters, run: back.EnteringMap.Run, onAtlas: saved.Add);
        Assert.Equal(InstanceSessionPoe2.MapObjective.RareMonsters, second.Objective);
        Defeat(second, 0, 0);
        Assert.True(state.IsCompleted(node.Id));
        Assert.Contains(node.Id, Assert.Single(saved).Completed);
        // Deliver the same kill from an overlapping visit whose own copy of the last target was still alive.
        Defeat(duplicate, 0, 0);
        Assert.Single(saved);
        Assert.Equal([0, node.Id], state.Completed);
        memory.Leave(returned, i => second.MonsterLife(i) <= 0);
        memory.Leave(overlapping, i => duplicate.MonsterLife(i) <= 0);
        Assert.Equal(4, memory.Killed(key));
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
            new("NonBossRare", 2, 65, new MonsterObjectPoe2(250, 250, 100, MonsterObjectPoe2.BaseComponents) { Rarity = MonsterRarity.Rare }),
            new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 65, new MonsterObjectPoe2(260, 260, 100, MonsterObjectPoe2.BaseComponents)),
        ];
        var session = Session(Blooming, monsters: monsters, run: map!.Run, onAtlas: saved.Add);

        Assert.Equal(InstanceSessionPoe2.MapObjective.MapBoss, session.Objective);
        session.Handle(Convert.FromHexString("01A500" + Poe2StartingSkills.PunchId.ToString("X8") + "0400FF00" + "00000001" + "00000000"), 0);
        session.Tick(0.4);

        Assert.Equal(100, session.MonsterLife(1));  // a named boss takes priority over every rare
        Assert.True(state.IsCompleted(node.Id));
        Assert.Contains(node.Id, Assert.Single(saved).Completed);
        Assert.True(Poe2Endgame.OpenOf("Exile")!.Completed);
    }

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();

    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));

    static InstanceSessionPoe2 Session(Poe2Areas.Area area, IEnumerable<string>? flags = null, bool on = true, ulong portalInstance = 0,
        IEnumerable<SavedItem>? items = null, IReadOnlyList<Poe2Monster>? monsters = null, Poe2Waystones.MapRun? run = null,
        Action<SavedAtlasPoe2>? onAtlas = null)
    {
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6, Skills: [.. WarriorSkills]);
        var session = new InstanceSessionPoe2(player, walkSpeed: 10, questFlags: flags, quests: Poe2Quests.Empty, area: area,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Waystone.Id] = Waystone }, items: items, monsters: monsters,
            random: new Random(1))
        {
            EndgameOn = on, EndgameCharacter = "Exile", MapRun = run, OnAtlas = onAtlas,
            TownPortalOn = portalInstance != 0, PortalCharacter = "Exile", PortalInstance = portalInstance,
        };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }
}
