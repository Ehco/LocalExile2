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
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        Assert.True(quests.FlagCount > 0 && types.Count > 0 && varieties.Count > 0 && stats.Count >= 2);

        // Same generator as ServerLevelsPoe2.Shared with explicit absolute paths for the test host.
        using var decoder = new NodeOodleDecoder("node", worker);
        using var files = GameFileSystem.OpenBundles(bundles, decoder);
        byte[]? Read(string path) => files.TryReadFile(path, out var data) ? data : null;
        var terrain = new TerrainCache(Read) { Poe2 = true };
        var levels = new ServerLevelsPoe2(ServerLevelsPoe2.Mode.Prefer, Path.Combine(stage, "data/walkability"),
            (id, seed) => Poe2Level.Generate(terrain, Read, id, seed), line => output.WriteLine(line));
        const uint seed = 1;
        var town = Poe2Areas.ById("G1_town")!;
        var clearfell = Poe2Areas.ById("G1_2")!;
        ushort? from = null;
        InstanceSessionPoe2? previous = null;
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
