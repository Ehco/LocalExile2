// Opt in with LE2_STAGE pointing to an isolated generation from install_data.py.
// The test reads local data and drives an in-process session without launching the game.
using System.Buffers.Binary;
using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Data.Ggpk;
using GameServer.Data.Terrain.Generation;
using GgDump;
using Xunit;
using Xunit.Abstractions;
using Cell = (int X, int Y);

namespace GameServer.Gateway.Tests;

[CollectionDefinition("Private campaign", DisableParallelization = true)]
public sealed class PrivateCampaignCollection : ICollectionFixture<LocalStage> { }

[Collection("Private campaign")]
public sealed class RealWorldPoe2Tests(ITestOutputHelper output)
{
    sealed class LocalWorldFactAttribute : FactAttribute
    {
        public LocalWorldFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LE2_STAGE")))
                Skip = "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md.";
            else if (!Poe2Build.Is100)
                Skip = "The staged data is for the PoE2 1.0 profile.";
        }
    }

    static ushort Code(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m);
    static int Distance(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    [LocalWorldFact]
    public async Task Walk_from_camp_to_Clearfell_and_back_against_local_bundles()
    {
        Assert.True(Poe2Build.Is100, "Set Game_POE2_BUILD=1.0 before starting the test host.");
        string root = Directory.GetCurrentDirectory();
        string stage = Path.GetFullPath(Environment.GetEnvironmentVariable("LE2_STAGE")!);
        string bundles = Environment.GetEnvironmentVariable("Game_POE2_BUNDLES")
            ?? @"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\Bundles2";
        string worker = Path.Combine(root, "Tools/ooz/ooz_worker.mjs");
        Assert.True(File.Exists(Path.Combine(bundles, "_.index.bin")), bundles);
        Assert.True(File.Exists(worker), worker);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(stage, "manifest.json")));
        Assert.False(manifest.RootElement.GetProperty("partial").GetBoolean());
        Assert.Equal("1.0", manifest.RootElement.GetProperty("profile").GetString());
        output.WriteLine($"Local server data for Steam build {manifest.RootElement.GetProperty("steamBuild")}");
        var quests = Poe2Quests.Load(Path.Combine(stage, Poe2Quests.DefaultPath));
        var types = Poe2ServerObjects.Load(Path.Combine(stage, Poe2ServerObjects.DefaultPath));
        var varieties = Poe2Monsters.Load(Path.Combine(stage, Poe2Monsters.DefaultPath));
        var stats = Poe2Monsters.LoadLevels(Path.Combine(stage, Poe2Monsters.DefaultLevelsPath));
        var packs = Poe2MonsterPacks.Load(Path.Combine(stage, Poe2MonsterPacks.DefaultPath));
        var itemTypes = Poe2Items.Load(Path.Combine(stage, Poe2Items.DefaultPath));
        var gems = Poe2Gems.Load(Path.Combine(stage, Poe2Gems.DefaultPath));
        if (manifest.RootElement.GetProperty("steps").EnumerateArray().Any(x => x.GetString() == "client_tables"))
        {
            var catalog = gems.ClientTables;
            Assert.Equal(catalog.Counts["Quest"], quests.Definitions.Count);
            Assert.Equal(catalog.Counts["QuestStates"], quests.Definitions.Values.Sum(q => q.States.Length));
            Assert.Equal(catalog.Counts["QuestFlags"], quests.FlagCount);
            Assert.Equal(catalog.Counts["SkillGems"], gems.Count);
            using var skills = catalog.Read("SkillGems");
            using var effects = catalog.Read("GemEffects");
            foreach (var gem in gems.Gems)
            {
                var skill = skills.RootElement[gem.SkillGemsRow];
                Assert.Equal(gem.Row, skill.GetProperty("BaseItemType").GetInt32());
                Assert.Equal(gem.GemEffectsRow, skill.GetProperty("GemEffects")[0].GetInt32());
                Assert.Equal(gem.Effect.Row, effects.RootElement[gem.GemEffectsRow].GetProperty("GrantedEffect").GetInt32());
                Assert.Equal(gem.Effect.ActiveSkill, catalog.ActiveSkillFor(gem.Effect.Id));
            }
            using var offers = catalog.Read("QuestRewardOffers");
            foreach (var offer in offers.RootElement.EnumerateArray())
            {
                var loaded = quests.Offer(offer.GetProperty("Id").GetString());
                Assert.NotNull(loaded);
                Assert.All(loaded.Rewards, r => Assert.True(itemTypes.ContainsKey(r.Item), r.Item));
            }
            Assert.Equal(0, quests.CurrentStage("TheMiller", new HashSet<string> { "MillerRewardTaken" })?.Order);
            Assert.Equal(5, quests.CurrentStage("TheMiller", new HashSet<string> { "MillerSeen" })?.Order);
            Assert.NotEmpty(Poe2QuestObjects.Load(Path.Combine(stage, Poe2QuestObjects.DefaultPath)));
        }
        if (manifest.RootElement.GetProperty("steps").EnumerateArray().Any(x => x.GetString() == "server_objects_later"))
        {
            var laterTypes = Poe2ServerObjects.WithLater(types,
                Poe2ServerObjects.LoadLater(Path.Combine(stage, Poe2ServerObjects.LaterPath)), false, []);
            Assert.True(laterTypes.Count > types.Count);
            Assert.NotEmpty(Poe2Monsters.Load(Path.Combine(stage, Poe2Monsters.LaterPath)));
            Assert.NotEmpty(Poe2MonsterPacks.Load(Path.Combine(stage, Poe2MonsterPacks.LaterPath)));
        }
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        var club = Poe2Items.StartingWeapon(itemTypes, warrior.Index)!;
        CheckMillerGem(warrior, club, itemTypes, gems, quests, types);
        Assert.Equal((byte)3, club.Stance);
        var clips = Poe2PlayerClips.Load(Path.Combine(stage, Poe2PlayerClips.DefaultPath));
        var equipped = new InstanceSessionPoe2(new(200, 200, 100, ClassRow: warrior.Index,
            Skills: Poe2StartingSkills.For(warrior, club), Visible: [Poe2Items.Visible(club)]),
            itemTypes: itemTypes, weapon: club) { PlayerClips = clips };
        var hands = Assert.Single(equipped.Handle(Convert.FromHexString("009A000000000000000000"), 0),
            m => Code(m) == InstanceSkillsPoe2.WeaponRecordsId);
        var record = new LoginReader(hands.AsSpan(13));
        Assert.Equal(1, record.U8());
        Assert.Equal(13, record.U8());
        Assert.Equal(InstanceSkillsPoe2.NoWeaponType, record.U8());
        Assert.Equal("OneHandSword", record.WStr());
        var slam = gems.Gems.Single(g => g.Effect.Id == "RollingSlamPlayer");
        double seconds = AttacksPoe2.AttackSeconds(club.Weapon!.AttackMs, slam.At(1)!.Combat);
        var (timing, gap) = clips.Contact(warrior.ObjectType, slam.Effect.Id, club.Stance, null, seconds);
        Assert.True(timing is not null, gap);
        Assert.True(timing.Contacts.Length >= 2);

        // Melee alternates between clips with different contacts. Check every variant
        // in the actual stance instead of assuming a common timestamp.
        using var clipFile = JsonDocument.Parse(File.ReadAllText(Path.Combine(stage, Poe2PlayerClips.DefaultPath)));
        var data = clipFile.RootElement;
        var act = data.GetProperty("classes").GetProperty(warrior.ObjectType).GetString()!;
        var stance = data.GetProperty("characters").GetProperty(act).GetProperty("OneHandSword");
        foreach (var effect in new[] { "MeleePlayer", "Melee1HMacePlayer" })
        {
            var key = clips.KeyOf(effect)!.Value.Key;
            var chain = data.GetProperty("chains")[stance.GetProperty(key).GetInt32()];
            Assert.NotEmpty(chain.EnumerateArray());
            foreach (var part in chain.EnumerateArray())
            {
                Assert.NotEmpty(part.EnumerateArray());
                foreach (var variant in part.EnumerateArray())
                    Assert.NotEmpty(data.GetProperty("clips").GetProperty(variant.GetProperty("clip").GetString()!).GetProperty("contact").EnumerateArray());
            }
        }
        Assert.True(quests.FlagCount > 0 && types.Count > 0 && varieties.Count > 0 && stats.Count >= 2);

        // Same generator as ServerLevelsPoe2.Shared with explicit absolute paths for the test host.
        using var decoder = new NodeOodleDecoder("node", worker);
        using var files = GameFileSystem.OpenBundles(bundles, decoder);
        byte[]? Read(string path) => files.TryReadFile(path, out var data) ? data : null;
        var terrain = new TerrainCache(Read);
        var levels = new ServerLevelsPoe2(ServerLevelsPoe2.Mode.Prefer, Path.Combine(stage, "data/walkability"),
            (id, seed) => Poe2Level.Generate(terrain, Read, id, seed), line => output.WriteLine(line));
        const uint seed = 1;
        var town = Poe2Areas.ById("G1_town")!;
        var clearfell = Poe2Areas.ById("G1_2")!;
        ushort? from = null;
        InstanceSessionPoe2? previous = null;
        var bank = Poe2Areas.ById("G1_1")!;
        var bankLayout = await levels.Load(bank.Id, seed);
        var (bankExits, bankObjects) = Program.Poe2Layout("local-test", bank.Hash, seed, bankLayout);
        IReadOnlyList<ServerObjectPoe2> guides = [];
        if (File.Exists(Path.Combine(stage, Poe2ServerObjects.LaterPath)))
        {
            var guide = Program.RiverbankGuide(bankLayout, bankObjects, new HashSet<string>());
            Assert.NotNull(guide);
            Assert.Null(Program.RiverbankGuide(bankLayout, bankObjects, new HashSet<string> { "SamuelZombieAttackSeen" }));
            var catalog = Poe2ServerObjects.WithLater(types, Poe2ServerObjects.LoadLater(Path.Combine(stage, Poe2ServerObjects.LaterPath)), false, []);
            guides = Poe2ServerObjects.InArea([guide], catalog, []);
            var npc = Assert.Single(guides);
            Assert.Equal([0, 0, 0], npc.SharedStates);
            Assert.Equal([1, 1, 0], npc.ForFlags(new HashSet<string> { "SamuelZombieAttackSeen" }).SharedStates);
        }
        var bankGate = Assert.Single(bankExits, e => e.DestinationHash16 == town.Hash);
        var intro = Assert.Single(bankLayout.Points, p => p.Name == "default1" && p.Room.EndsWith("/entrance_intro.arm"));
        var start = Program.Poe2Spawn("local-test", 0x714affff, bank.Hash, bankExits, bankObjects, bankLayout.Walkable, bankLayout.Points);
        Assert.Equal((intro.X, intro.Y), start);
        Assert.True(bankLayout.Walkable!(start.X, start.Y));
        var boss = Assert.Single(bankLayout.Points, p => p.Name == "mapboss");
        var paths = new Routes(bankLayout, start, [], []);
        Assert.True(paths.CanReach((boss.X, boss.Y), 10));
        Assert.True(paths.CanReach((bankGate.GridX, bankGate.GridY), InstanceSessionPoe2.MaxExitTriggerShift));
        // Replay a ground click along the real opening route with the Gateway's collision grid.
        var here = paths.To((boss.X, boss.Y), 10)[15];
        var walker = new InstanceSessionPoe2(new(start.X, start.Y, 100), walkable: bankLayout.Walkable)
        {
            WalkArea = Poe2Pathfinder.Area.FromGrid(bankLayout.Cells!, bankLayout.Width, bankLayout.Height)
        };
        walker.Handle(Convert.FromHexString("009A000000000000000000"), 0);
        var move = Convert.FromHexString($"01A500200029090400FF00{here.X - start.X:X8}{here.Y - start.Y:X8}");
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEchoId, Code(Assert.Single(walker.Handle(move, 0))));
        walker.Handle(Convert.FromHexString("01AD002000290900"), .01);
        for (int frame = 1; frame <= 60; frame++) walker.Tick(frame / 30.0);
        Assert.Equal(here, walker.Walk.Cell(2));
        Assert.False(walker.Walk.Walking);

        var bosses = Poe2Bosses.Load(Path.Combine(stage, Poe2Bosses.DefaultPath));
        var miller = Assert.Single(bosses.InArea(bank.Id));
        // Campaign mode enables the boss serializer, including the Miller's Preload component.
        var previousExtras = MonsterObjectPoe2.AllowNoDataExtras;
        IReadOnlyList<Poe2Monster> encounter;
        try
        {
            MonsterObjectPoe2.AllowNoDataExtras = true;
            encounter = Poe2Monsters.InArea([new(miller.Id, null, null, boss.X, boss.Y, boss.Angle)],
                varieties, bank.Level, stats, []);
            Assert.Equal(Act1BossScripts.Miller, Assert.Single(encounter).VarietyId);
            var opening = new InstanceSessionPoe2(new(start.X, start.Y, 100), quests: quests, area: bank, monsters: encounter, serverObjects: guides)
                { BossTable = bosses, RequireMiller = true };
            var initial = opening.Handle(Convert.FromHexString("009A000000000000000000"), 0);
            Assert.Equal(6, opening.QuestStage("TheMiller")?.Order);
            Assert.Contains("SamuelDyingWords", opening.QuestFlags);
            Assert.Contains(initial, m => m.SequenceEqual(InstanceQuestsPoe2.PlayerQuestFlags(opening.PlayerId, quests.FlagRows(opening.QuestFlags))));
            Assert.True(opening.BossPhase(0) >= 0);
            Assert.Contains("Visited-G1_1", opening.QuestFlags);
            Assert.DoesNotContain("MillerDefeated", opening.QuestFlags);
            if (guides.Count > 0)
            {
                var man = guides[0];
                uint id = opening.ServerObjectId(0);
                Assert.True(paths.CanReach((man.GridX, man.GridY), InstanceSessionPoe2.TalkReach));
                opening.Handle(Convert.FromHexString($"01A5002000C2660400FF08{id:X8}{man.GridX:X8}{man.GridY:X8}"), 0);
                Assert.Contains(opening.Tick(2), m => m.SequenceEqual(InstanceNpcsPoe2.Talk(id)));
                opening.Handle(Convert.FromHexString("00A10000"), 2.1);
                opening.Handle(Convert.FromHexString("00A400"), 2.2);
                Assert.Contains("SamuelZombieAttackSeen", opening.QuestFlags);
                Assert.Equal(6, opening.QuestStage("TheMiller")?.Order);
            }
        }
        finally { MonsterObjectPoe2.AllowNoDataExtras = previousExtras; }

        byte[]? townGrid = null;
        uint ticket = 0x714b0000;
        foreach (var area in new[] { town, clearfell, town })
        {
            var layout = await levels.Load(area.Id, seed);
            Assert.Equal("generated", layout.Source);
            Assert.NotNull(layout.Cells);
            Assert.Equal(layout.Width * layout.Height, layout.Cells.Length);
            var walkable = layout.Walkable!;
            var (exits, objects) = Program.Poe2Layout("local-test", area.Hash, seed, layout);
            var destination = area.Town ? clearfell : town;
            var gate = Assert.Single(exits, e => e.DestinationHash16 == destination.Hash);
            foreach (var id in area.Town ? new[] { "G1_1" } : new[] { "G1_3", "G1_4" })
                Assert.Contains(exits, e => e.DestinationHash16 == Poe2Areas.ById(id)!.Hash);

            ticket++;
            if (from.HasValue) Assert.True(Poe2Areas.CameFrom.TryAdd(ticket, new(from.Value)));
            Cell spawn = Program.Poe2Spawn("local-test", ticket, area.Hash, exits, objects, walkable);
            Assert.False(Poe2Areas.CameFrom.ContainsKey(ticket));
            if (from.HasValue)
                Assert.Equal(spawn, Poe2Areas.Arrival(from.Value, exits, objects, walkable)!.Value);
            else Assert.Equal(InstanceSessionPoe2.G1TownSpawn, spawn);
            Assert.True(walkable(spawn.X, spawn.Y), $"{area.Id} spawn {spawn} is blocked");

            var notes = new List<string>();
            var npcs = Poe2ServerObjects.InArea(Poe2Areas.WithTileNpcs(objects, layout.TileNpcs), types, notes, area.Level, stats);
            if (area.Town && townGrid is null)
            {
                var back = Assert.Single(exits, e => e.DestinationHash16 == bank.Hash);
                Assert.False(walkable(back.GridX, back.GridY));
                Assert.True(Poe2Areas.CameFrom.TryAdd(++ticket, new(bank.Hash)));
                var landed = Program.Poe2Spawn("post-miller", ticket, area.Hash, exits, objects, walkable, layout.Points);
                var marker = Assert.Single(layout.Points, p => p.Name == "entrance1");
                Assert.Equal((marker.X, marker.Y), landed);
                Assert.True(walkable(landed.X, landed.Y));
                var blacksmith = Assert.Single(npcs, o => o.TypePath.EndsWith("/RenlyIntro"));
                var toForge = new Routes(layout, landed, npcs, exits)
                    .To((blacksmith.GridX, blacksmith.GridY), InstanceSessionPoe2.TalkReach);
                var arrival = new InstanceSessionPoe2(new(landed.X, landed.Y, 100), area: town, walkable: walkable,
                    exits: exits, questFlags: ["MillerDefeated"], serverObjects: npcs);
                arrival.Handle(Convert.FromHexString("009A000000000000000000"), 0);
                arrival.Tick(0);
                double time = 0;
                Walk(arrival, toForge, ref time);
                Assert.Null(arrival.LeavingTo);
                Assert.Equal(toForge[^1], arrival.Walk.Cell(time));
                Assert.True(Poe2Areas.CameFrom.TryAdd(++ticket, new(bank.Hash)));
                var fallback = Program.Poe2Spawn("no-markers", ticket, area.Hash, exits, objects, walkable);
                Assert.True(walkable(fallback.X, fallback.Y));
            }
            var rng = new Random(100);
            IReadOnlyList<Poe2Monster> monsters = [];
            if (!area.Town)
            {
                var members = Poe2MonsterPacks.Place(packs[area.Id], walkable, layout.Width, layout.Height,
                    layout.Cells.Count(c => c >= 1), [spawn, .. exits.Select(e => (e.GridX, e.GridY))], rng);
                Assert.NotEmpty(members);
                Assert.All(members, o => Assert.True(walkable(o.X, o.Y)));
                monsters = Poe2Monsters.InArea([.. objects, .. members], varieties, area.Level, stats, notes);
                Assert.Contains(monsters, m => m.Attack is not null && m.LevelStats?.Level == 2 && m.Object.Life > 0);
                output.WriteLine($"{members.Count} pack members, {monsters.Count} serialized monsters, " +
                    $"{monsters.Select(m => m.VarietyId).Distinct().Count()} varieties");
            }
            foreach (string note in notes.Select(n => n.Split(" at (")[0]).Distinct().Take(8))
                output.WriteLine($"Skipped object type {note}");
            var session = new InstanceSessionPoe2(new(spawn.X, spawn.Y, 100, Name: "Local", ClassRow: warrior.Index,
                Skills: Poe2StartingSkills.For(warrior), Experience: previous?.Experience ?? 0), walkable: walkable, itemTypes: itemTypes,
                exits: exits, monsters: monsters, serverObjects: npcs, random: rng, quests: quests, area: area,
                items: previous?.SavedItems, gold: previous?.Gold ?? 0,
                questFlags: previous?.QuestFlags, waypoints: previous?.Waypoints);
            // A simulated, already-decoded area-ready message. No client, network or hash comparison.
            var enter = session.Handle(Convert.FromHexString("009A000000000000000000"), 0);
            Assert.True(session.InWorld);
            var created = enter.Where(m => Code(m) == InstanceProtocolPoe2.CreateObjectId)
                .Select(m => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2))).ToHashSet();
            Assert.Contains(session.PlayerId, created);
            for (int i = 0; i < exits.Count; i++) Assert.Contains(session.ExitId(i), created);
            var visible = Enumerable.Range(0, npcs.Count).Where(i => created.Contains(session.ServerObjectId(i))).ToList();
            output.WriteLine($"{area.Id} spawn {spawn}, {visible.Count} visible server objects, " +
                $"exits {string.Join(", ", exits.Select(e => Poe2Areas.ByHash(e.DestinationHash16)?.Id))}");
            if (area.Town)
            {
                Assert.Contains(visible, i => npcs[i].IsStash);
                Assert.Contains(visible, i => npcs[i].IsWaypoint);
                Assert.Contains(area.Id, session.Waypoints);
                if (townGrid is not null) Assert.Same(townGrid, layout.Cells);
                townGrid = layout.Cells;
            }
            else
            {
                Assert.Contains(enter, m => Code(m) == InstanceProtocolPoe2.MonsterTypesId);
                for (int i = 0; i < monsters.Count; i++) Assert.Contains(session.MonsterId(i), created);
            }
            double now = 0;
            session.Tick(now);
            Assert.Null(session.LeavingTo);
            output.WriteLine($"Return gate at {gate.GridX}, {gate.GridY} walkable={walkable(gate.GridX, gate.GridY)}");
            var routes = new Routes(layout, spawn, npcs, exits);
            if (area.Town && from.HasValue)
            {
                // Re-enter the original generated town and walk back to its centre.
                Walk(session, routes.To(InstanceSessionPoe2.G1TownSpawn, 0), ref now);
                Assert.Null(session.LeavingTo);
                Assert.Equal(InstanceSessionPoe2.G1TownSpawn, session.Walk.Cell(now));
                Assert.True(session.Experience > 0);
                Assert.True(session.Gold > 0 || session.SavedItems.Count > 0);
                Assert.Equal(previous!.Gold, session.Gold);
                Assert.Equal(previous.SavedItems.ToArray(), session.SavedItems.ToArray());
                output.WriteLine("Return to camp and walk to the original spawn succeeded.");
                return;
            }
            List<Cell> excursion;
            if (area.Town)
            {
                var candidates = visible.Where(i => npcs[i].IsNpc && npcs[i].Talks.Count > 0 &&
                    npcs[i].TypePath.StartsWith("Metadata/NPC/Four_Act1/") &&
                    routes.CanReach((npcs[i].GridX, npcs[i].GridY), InstanceSessionPoe2.TalkReach)).ToList();
                Assert.NotEmpty(candidates);
                int index = candidates.OrderByDescending(i => npcs[i].Talks.Count).First();
                var npc = npcs[index];
                uint id = session.ServerObjectId(index);
                excursion = routes.To((npc.GridX, npc.GridY), InstanceSessionPoe2.TalkReach);
                Walk(session, excursion, ref now);
                var click = Convert.FromHexString($"01A5002000C2660400FF08{id:X8}{npc.GridX:X8}{npc.GridY:X8}");
                session.Handle(click, now);
                Assert.Contains(session.Tick(now += 0.2), m => m.SequenceEqual(InstanceNpcsPoe2.Talk(id)));
                Assert.Equal(id, session.TalkingTo);
                session.Handle(Convert.FromHexString("00A400"), now += 0.1);
                Assert.Equal(0u, session.TalkingTo);
                output.WriteLine($"Opened and closed dialogue with {npc.TypePath} ({npc.Talks.Count} options).");
            }
            else
            {
                var targets = monsters.Where(m => m.Attack is not null)
                    .Select(m => (X: m.Object.GridX, Y: m.Object.GridY))
                    .Where(p => Distance(spawn, p) >= 40 * 40 && routes.CanReach(p, 0)).OrderBy(p => Distance(spawn, p)).ToList();
                Assert.NotEmpty(targets);
                excursion = routes.To(targets[0], 0);
                Walk(session, excursion, ref now);
                Assert.Equal(targets[0], session.Walk.Cell(now));
                output.WriteLine($"Reached a monster spawn at {targets[0]} via {excursion.Count - 1} walkable steps.");
                var victim = Enumerable.Range(0, monsters.Count).Where(i => monsters[i].Attack is not null && session.MonsterLife(i) > 0)
                    .MinBy(i => Distance(targets[0], session.MonsterCell(i, now)));
                int hp = session.MonsterLife(victim), swings = 0;
                while (session.MonsterLife(victim) > 0 && session.PlayerLife > 0 && swings < 24)
                {
                    var pos = session.MonsterCell(victim, now);
                    session.Handle(Convert.FromHexString($"01A500{Poe2StartingSkills.PunchId:X8}0400FF08{session.MonsterId(victim):X8}{pos.X:X8}{pos.Y:X8}"), now);
                    session.Handle(Convert.FromHexString("01AC00"), now);
                    for (int tick = 0; tick < 31; tick++) session.Tick(now += 0.033);
                    swings++;
                }
                output.WriteLine($"Fight against {monsters[victim].VarietyId} ({swings} swings): monster HP {hp} to {session.MonsterLife(victim)}, player HP {session.PlayerLife}, experience {session.Experience}, ground items {session.GroundItems.Count}");
                Assert.Equal(0, session.MonsterLife(victim));
                Assert.True(session.PlayerLife > 0 && session.Experience > 0);
                var (id, loot) = Assert.Single(session.GroundItems);
                var dropped = itemTypes.Values.First(x => x.Hash == loot.Item.TypeHash);
                Assert.Empty(session.MainInventory);
                Assert.Equal(0u, session.Gold);
                session.Handle(Convert.FromHexString($"01A5002000C2660400FF08{id:X8}{loot.GridX:X8}{loot.GridY:X8}"), now);
                for (int step = 0; step < 40 && session.GroundItems.Count > 0; ++step) session.Tick(now += 0.033);
                Assert.Empty(session.GroundItems);
                if (dropped.Id == Poe2Items.GoldCoin) Assert.Equal(loot.Item.StackSize, session.Gold);
                else Assert.Equal(dropped.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
                output.WriteLine($"Manually picked up {loot.Item.StackSize}x {dropped.Id}. Position after combat and pickup {session.Walk.Cell(now)}.");
                // Attacking and interacting can move the character away from the first encounter cell.
                excursion = routes.To(session.Walk.Cell(now), 0);
            }
            Assert.Null(session.LeavingTo);
            excursion.Reverse();
            Walk(session, excursion, ref now);
            if (session.LeavingTo is null)
                Walk(session, new Routes(layout, spawn, npcs, []).To((gate.GridX, gate.GridY), InstanceSessionPoe2.MaxExitTriggerShift), ref now);
            Assert.Equal(destination.Hash, session.LeavingTo);
            Assert.Equal(gate, session.LeavingBy);
            session.Handle(Convert.FromHexString("0355"), now += 0.1);
            Assert.True(session.LeaveAcknowledged);
            output.WriteLine($"Walked through {area.Id} -> {destination.Id} and acknowledged the area change.");
            from = area.Hash;
            previous = session;
        }
        Assert.Fail("Did not re-enter camp.");
    }

    static void Walk(InstanceSessionPoe2 session, List<Cell> route, ref double now)
    {
        Assert.Equal(route[0], session.Walk.Cell(now));
        void Move(int dx, int dy, double time)
        {
            var w = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
            InstanceProtocol.CompactInt(w, dx * 180);
            InstanceProtocol.CompactInt(w, dy * 180);
            var replies = session.Handle(w.U8(0).U8(0).U8(0).ToArray(), time);
            Assert.Contains(replies, m => Code(m) == InstanceMovementPoe2.DirectionMoveEchoId);
        }
        for (int i = 1; i < route.Count; i++)
        {
            var (x, y) = route[i];
            Move(x - route[i - 1].X, y - route[i - 1].Y, now);
            now += 1 / session.Walk.Speed;
            var sent = session.Tick(now);
            Assert.Equal(route[i], session.Walk.Cell(now));
            if (session.LeavingTo is ushort destination)
            {
                Assert.Contains(sent, m => m.SequenceEqual(InstanceProtocolPoe2.ChangeArea(destination)));
                return;
            }
        }
        Move(0, 0, now);
    }

    static void CheckMillerGem(Poe2Classes.Row warrior, Poe2Items.ItemType club,
        IReadOnlyDictionary<string, Poe2Items.ItemType> items, Poe2Gems gems, Poe2Quests quests,
        IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types)
    {
        var renly = Poe2ServerObjects.Of(types["Metadata/NPC/Four_Act1/RenlyIntro"], 210, 200);
        var saved = new List<int>();
        var grants = Program.LoginGemGrants(campaign: true, gems: true, testUncut: true);
        Assert.Equal((false, false), grants);
        Assert.Equal((true, false), Program.LoginGemGrants(campaign: false, gems: true, testUncut: false));
        InstanceSessionPoe2 Join(string[] flags)
        {
            var basic = Poe2StartingSkills.For(warrior, club);
            var s = new InstanceSessionPoe2(new(200, 200, 100, ClassRow: warrior.Index,
                Skills: [.. basic, .. InstanceGemsPoe2.Skills(gems, saved, InstanceGemsPoe2.HandOf(basic))]),
                objectType: warrior.ObjectType, itemTypes: items, weapon: club, quests: quests, questFlags: flags,
                serverObjects: [renly], gemTable: gems, gems: saved,
                startingGem: grants.Socketed, startingUncutGem: grants.Uncut, onGems: values => saved = [.. values])
                { RewardWindow = true };
            s.Handle(Convert.FromHexString("009A000000000000000000"), 0);
            return s;
        }
        void Ask(InstanceSessionPoe2 s)
        {
            s.Handle(Convert.FromHexString($"01A5002000C2660400FF08{s.ServerObjectId(0):X8}000000D2000000C8"), 0);
            s.Tick(3);
            s.Handle(Convert.FromHexString("00A10001"), 4);
        }
        var fresh = Join([]);
        Assert.Empty(fresh.SkillSlots);
        Assert.DoesNotContain(fresh.PlayerSkills, s => s.Id == InstanceGemsPoe2.FirstGemSkillId);
        Ask(fresh);
        Assert.Empty(fresh.RewardChoices);
        Assert.Empty(saved);
        var winner = Join(["MillerDefeated"]);
        Ask(winner);
        uint reward = Assert.Single(winner.RewardChoices);
        uint inv = InstanceInventoriesPoe2.InventoryId(InstanceSessionPoe2.MainInventoryRow);
        winner.Handle(Convert.FromHexString($"00A900{reward:X8}{inv:X8}0302000000"), 5);
        Assert.Contains("MillerRewardTaken", winner.QuestFlags);
        var uncut = Assert.Single(winner.MainInventory);
        Assert.Equal(items["Metadata/Items/Gems/SkillGemUncutQuest1"].Hash, uncut.Item.TypeHash);
        Assert.Empty(winner.SkillSlots);
        var chosen = gems.StartingGem(warrior.ObjectType)!;
        winner.Handle(Convert.FromHexString($"005F00{chosen.Row:X8}{inv:X8}{uncut.Id:X8}"), 6);
        Assert.Equal(chosen.Hash, Assert.Single(winner.SkillSlots).Item.TypeHash);
        var rejoined = Join([.. winner.QuestFlags]);
        Assert.Equal(chosen.Hash, Assert.Single(rejoined.SkillSlots).Item.TypeHash);
        Ask(rejoined);
        Assert.Empty(rejoined.RewardChoices);
    }

    // Search cardinal neighbours of the real grid, avoiding the same checkpoint footprint as the server.
    sealed class Routes
    {
        readonly int width, height;
        readonly int[] parent;
        public Routes(ServerLevelsPoe2.AreaData layout, Cell spawn, IReadOnlyList<ServerObjectPoe2> objects, IReadOnlyList<AreaTransitionObjectPoe2> avoid)
        {
            (width, height) = (layout.Width, layout.Height);
            var walk = layout.Walkable!;
            parent = new int[width * height];
            Array.Fill(parent, -1);
            // The shortest path to a monster can cut across the gate back to camp.
            foreach (var gate in avoid)
            {
                int radius = InstanceSessionPoe2.ExitReach;
                // A blocked gate moves to its nearest walkable ring. Match ExitTrigger's tie order.
                int range = InstanceSessionPoe2.MaxExitTriggerShift;
                var target = (from dy in Enumerable.Range(-range, 2 * range + 1)
                              from dx in Enumerable.Range(-range, 2 * range + 1)
                              where walk(gate.GridX + dx, gate.GridY + dy)
                              orderby Math.Max(Math.Abs(dx), Math.Abs(dy)), dx * dx + dy * dy
                              select (X: gate.GridX + dx, Y: gate.GridY + dy)).FirstOrDefault((X: gate.GridX, Y: gate.GridY));
                if (Math.Max(Math.Abs(target.X - spawn.X), Math.Abs(target.Y - spawn.Y)) <= radius) continue;
                for (int y = target.Y - radius; y <= target.Y + radius; ++y)
                    for (int x = target.X - radius; x <= target.X + radius; ++x)
                        if (walk(x, y)) parent[y * width + x] = -2;
            }
            if (InstanceSessionPoe2.CheckpointsBlockWalk)
                foreach (var obj in objects.Where(o => o.IsCheckpoint))
                {
                    int r = InstanceSessionPoe2.CheckpointFootprint;
                    for (int y = obj.GridY - r; y <= obj.GridY + r; y++)
                        for (int x = obj.GridX - r; x <= obj.GridX + r; x++)
                            if (walk(x, y)) parent[y * width + x] = -2;
                }
            int start = spawn.Y * width + spawn.X;
            var todo = new Queue<int>();
            parent[start] = start;
            todo.Enqueue(start);
            while (todo.TryDequeue(out int at))
            {
                int x = at % width, y = at / width;
                void Visit(int cx, int cy)
                {
                    if (!walk(cx, cy)) return;
                    int next = cy * width + cx;
                    if (parent[next] != -1) return;
                    parent[next] = at;
                    todo.Enqueue(next);
                }
                Visit(x + 1, y); Visit(x - 1, y); Visit(x, y + 1); Visit(x, y - 1);
            }
        }
        IEnumerable<Cell> Reachable(Cell target, int r)
        {
            for (int y = Math.Max(0, target.Y - r); y <= Math.Min(height - 1, target.Y + r); y++)
                for (int x = Math.Max(0, target.X - r); x <= Math.Min(width - 1, target.X + r); x++)
                    if (parent[y * width + x] >= 0 && Distance((x, y), target) <= r * r) yield return (x, y);
        }
        public bool CanReach(Cell target, int r) => Reachable(target, r).Any();
        public List<Cell> To(Cell target, int r)
        {
            Assert.True(CanReach(target, r), $"No reachable cell within {r} of {target}.");
            var end = Reachable(target, r).MinBy(p => Distance(p, target));
            var path = new List<Cell>();
            for (int at = end.Y * width + end.X; ; at = parent[at])
            {
                path.Add((at % width, at / width));
                if (at == parent[at]) break;
            }
            path.Reverse();
            return path;
        }
    }
}
