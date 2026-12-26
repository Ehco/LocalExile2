using System.Text.Json;
using GameServer.Data.Ggpk;
using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;
using GgDump;

namespace LevelGenTool;

/// <summary>`lg.ps1 poe2 …`: generate from PoE2's loose Steam files
/// Bundles2/*.bundle.bin and compare against PoE2 walk-map captures
/// (data/walkability/&lt;area&gt;_seed&lt;seed&gt;.bin / .json / .objects.json, scripts/walkmaps/poe2_walkmap.py).
/// LEVELGEN_POE2_BUNDLES overrides the Bundles2 folder, LEVELGEN_POE2_CAPTURES the captures' folder (a git worktree has
/// no data/ of its own) and LEVELGEN_OOZ the Node Oodle worker (Tools/ooz/ooz_worker.mjs, which needs npm ci).</summary>
static class Poe2
{
    const string DefaultBundles = @"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\Bundles2";

    static Poe2Files? _fs;
    static TerrainCache? _files;

    static string Bundles => Environment.GetEnvironmentVariable("LEVELGEN_POE2_BUNDLES") is { Length: > 0 } b ? b
        : Environment.GetEnvironmentVariable("POE2_BUNDLES") is { Length: > 0 } shared ? shared
        : Environment.GetEnvironmentVariable("Game_POE2_BUNDLES") is { Length: > 0 } game ? game : DefaultBundles;

    static string Captures => Environment.GetEnvironmentVariable("LEVELGEN_POE2_CAPTURES") is { Length: > 0 } c ? c
        : Path.Combine(Shared.Root(), "data", "walkability");

    /// <summary>PoE2's game files, opened on first use and kept for this command.</summary>
    public static Poe2Files Open()
    {
        if (_fs is not null && _fs.Dir == Bundles) return _fs;
        _files = null;
        string ooz = Environment.GetEnvironmentVariable("LEVELGEN_OOZ") is { Length: > 0 } o ? o
            : Path.Combine(Shared.Root(), "Tools", "ooz", "ooz_worker.mjs");
        return _fs = new Poe2Files(Bundles, new NodeOodleDecoder("node", ooz));
    }

    public static TerrainCache Files()
    {
        var fs = Open();
        bool noWiggle = Environment.GetEnvironmentVariable("LEVELGEN_POE2_NOWIGGLE") is { Length: > 0 };
        if (_files is not null && _filesNoWiggle == noWiggle) return _files;
        _filesNoWiggle = noWiggle;
        return _files = new TerrainCache(noWiggle ? p => NoWiggle(p, fs.Read(p)) : fs.Read);
    }

    static bool _filesNoWiggle;

    /// <summary>LEVELGEN_POE2_NOWIGGLE: an edge type's wiggle (the number after "n0 size n2" of a non-virtual .et, as
    /// TerrainCache.Edge reads it) read as 0, so the generation runs past the unported edge wiggle (0x140df93f0) to the
    /// next stop. Diagnostics only: the draws after the first wiggled edge are not the client's.</summary>
    static byte[]? NoWiggle(string path, byte[]? data)
    {
        if (data is null || !path.EndsWith(".et", StringComparison.OrdinalIgnoreCase)) return data;
        var words = TerrainText.Decode(data).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        int at = 1;
        if (at < words.Count && words[at].StartsWith('#')) at++;
        at += 2;
        for (int i = 0; i < 3 && at < words.Count && int.TryParse(words[at], out _); i++) at++;
        if (at < words.Count && words[at] != "virtual" && int.TryParse(words[at], out _)) words[at] = "0";
        return System.Text.Encoding.UTF8.GetBytes(string.Join(" ", words));
    }

    public static int Run(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "files":
            case "graph":
                return FileCommands.Run(args);
            case "ls":
                // poe2 ls <regex>: the PoE2 game paths that match.
                var re = new System.Text.RegularExpressions.Regex(args[1], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                foreach (var p in Open().Paths().Where(p => re.IsMatch(p))) Console.WriteLine(p);
                return 0;
            case "cat":
                // poe2 cat <path>…: a text file (UTF-16 or UTF-8) as text, else its size and first bytes.
                foreach (var p in args.Skip(1))
                {
                    var d = Open().Read(p);
                    if (d is null) { Console.WriteLine($"{p}: not found"); continue; }
                    Console.WriteLine($"== {p} ({d.Length} bytes)");
                    Console.WriteLine(LooksText(d) ? TerrainText.Decode(d) : Convert.ToHexString(d.AsSpan(0, Math.Min(d.Length, 256))));
                }
                return 0;
            case "worldmap":
                // poe2 worldmap [world seed] [area…]: the act's world-map pre-pass (Poe2WorldMap): its picks, the pins'
                // positions, and per area its connection codes and the (topology, orientation) pairs that fit them.
                WorldMap(args.Skip(1).ToArray());
                return 0;
            case "dump":
                // poe2 dump <path> <out file>: a file's bytes.
                File.WriteAllBytes(args[2], Open().Read(args[1]) ?? throw new FileNotFoundException(args[1]));
                return 0;
            case "pick":
                // poe2 pick <seed> <count>… [--skip N]: the topology pick (PickIndexAndOrientation, mask 0xff) after 0 … N
                // raw draws, for each count: which index a load would take if something drew before the pick.
                {
                    uint seed = uint.Parse(args[1]);
                    int skip = args.Contains("--skip") ? int.Parse(args[Array.IndexOf(args, "--skip") + 1]) : 8;
                    var counts = args.Skip(2).TakeWhile(a => a != "--skip").Select(int.Parse).ToList();
                    for (int k = 0; k <= skip; k++)
                    {
                        var line = new List<string>();
                        foreach (int c in counts)
                        {
                            var r = new LevelRandom(seed);
                            for (int i = 0; i < k; i++) r.NextRaw();
                            var (index, o) = r.PickIndexAndOrientation(c, 0xff);
                            line.Add($"n={c}: #{index} o{o}");
                        }
                        Console.WriteLine($"after {k} draws: " + string.Join(", ", line));
                    }
                }
                return 0;
            case "row":
                // poe2 row <Table> <Id>: the row's bytes (hex, 16 a line) and its table's row size.
                Row(args[1], args[2]);
                return 0;
            case "diff":
                // poe2 diff <area> <seed> [trace] [--from N] [--no-align] [--raw] [--around N]: the port's draws against the
                // client's generation trace, then the graphs, tiles, tile hash, doodads and walk grid (Poe2Diff.cs).
                if (args.Length < 3) { Console.Error.WriteLine("usage: poe2 diff <area> <seed> [trace .gen.json] [--from N] [--no-align] [--raw] [--around N]"); return 2; }
                try { return Poe2Diff.Run(args.Skip(1).ToArray()); }
                finally { Shared.ResetHooks(); }
            case "level":
                // poe2 level [seed] [area…]: what the PoE2 Gateway serves (Poe2Level.Generate, no switches), per area: generated
                // or where it stops, the exits' connection indexes, and the self-check against a capture when there is one.
                // Without areas: every Act 1 area.
                {
                    uint seed = args.Length > 1 && uint.TryParse(args[1], out uint s) ? s : 1;
                    var ids = args.Skip(args.Length > 1 && uint.TryParse(args[1], out _) ? 2 : 1).ToList();
                    if (ids.Count == 0) ids = [.. Act1];
                    foreach (var id in ids) Level(id, seed);
                }
                return 0;
            case "rooms":
                // poe2 rooms <area> [seed]: the placed rooms that carry graph descriptions, the area transitions with their
                // rooms, and the in-area pairs (Poe2InAreaTransitions) the Gateway would make of them (wave 86).
                {
                    uint seed = args.Length > 2 ? uint.Parse(args[2]) : 1;
                    var area = Poe2Level.LoadArea(Open().Read, args[1]);
                    var result = LevelGenerator.Generate(Files(), area, seed, Poe2Level.DefaultVariant);
                    foreach (var r in result.Records)
                        foreach (var p in r.Rooms.Where(p => p.Descriptions.Count > 0))
                            Console.WriteLine($"room {p.Room.Path} [{string.Join(", ", p.Descriptions)}]");
                    var objects = Poe2Objects.Of(Files(), result);
                    foreach (var o in objects.Where(o => o.Type.Contains("Transition") || o.Type.Contains("Stair")))
                        Console.WriteLine($"object {o.Type} ({o.X}, {o.Y}) rot {o.Rotation:0.###} room {o.Room} model {o.Model}");
                    var notes = new List<string>();
                    var placed = objects.Select(o => new GameServer.Core.World.Poe2Areas.PlacedObject(o.Type, o.Model, o.Room, o.X, o.Y, o.Rotation)).ToList();
                    foreach (var end in GameServer.Core.World.Poe2InAreaExits.Pair(placed, Poe2InAreaTransitions.RoomTags(result), notes))
                        Console.WriteLine($"in-area {end}");
                    foreach (var note in notes) Console.WriteLine(note);
                }
                Shared.ResetHooks();
                return 0;
            case "tiles":
                // poe2 tiles <.tst> [regex]: the tile set's tiles (whose path or key text matches) with weight, mask, tag and key
                // as PoE2's readers take them (wave 91).
                {
                    var cache = Files();
                    var match = args.Length > 2 ? new System.Text.RegularExpressions.Regex(args[2], System.Text.RegularExpressions.RegexOptions.IgnoreCase) : null;
                    foreach (var (weight, path, mask) in cache.TileList(args[1]))
                    {
                        if (cache.Tile(path) is not { } tile) { Console.WriteLine($"{path}: unreadable"); continue; }
                        string line = $"{weight} 0x{mask:x2} {path} tag '{tile.Tag}' {tile.Key}";
                        if (match is null || match.IsMatch(line)) Console.WriteLine(line);
                    }
                }
                return 0;
            case "objects":
                // poe2 objects <area> [seed]: what Poe2Level.Generate places (the Gateway's server objects), one line per type
                // with its count and first cell (wave 90: which NPCs, waypoints and exits a later-act area has). Without an
                // area: every Act 1 area, each after a "== <area>" line (server_objects.py reads it for the NPCs the
                // generated Act 1 areas place: Lachlann in the Cemetery, the story glyphs).
                // "later": every area Game_POE2_LATER_ACTS serves (Poe2Campaign) and the endgame hub (Poe2EndgameData's
                // Rules.Hub, G_Endgame_Town): server_objects.py's later file (POE2_EXTRA_OBJECTS=later).
                if (args.Length >= 2 && args[1] == "later")
                {
                    var (laterAreas, _) = Poe2Campaign.Load(Open().Read);
                    var hub = Poe2EndgameData.Load(Open().Read)?.Rules.Hub;
                    foreach (var id in laterAreas.Select(a => a.Id).Concat(hub is null ? [] : [hub]).Distinct())
                    {
                        Console.WriteLine($"== {id}");
                        try { Run(["objects", id]); }
                        catch (Exception e) { Console.WriteLine($"   stop: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); Shared.ResetHooks(); }
                    }
                    return 0;
                }
                if (args.Length < 2)
                {
                    foreach (var id in Act1)
                    {
                        Console.WriteLine($"== {id}");
                        try { Run(["objects", id]); }
                        catch (Exception e) { Console.WriteLine($"   stop: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); Shared.ResetHooks(); }
                    }
                    return 0;
                }
                {
                    uint seed = args.Length > 2 ? uint.Parse(args[2]) : 1;
                    var level = Poe2Level.Generate(Files(), Open().Read, args[1], seed, tileSetNpcs: true);
                    foreach (var g in level.Objects.GroupBy(o => o.Type).OrderBy(g => g.Key, StringComparer.Ordinal))
                        Console.WriteLine($"{g.Count(),4} {g.Key} first ({g.First().X}, {g.First().Y})");
                    // LEVELGEN_OBJECTS_OF=<type regex>: every object of the matching types in placing order (wave 99: the
                    // caravan's ExitTransition objects, whose order is their connection index), with the model each is
                    // created with and whether the bundles have it as a file ("virtual": a tile record's "<mesh>;<.ao>").
                    if (Environment.GetEnvironmentVariable("LEVELGEN_OBJECTS_OF") is { Length: > 0 } of)
                        foreach (var (o, i) in level.Objects.Concat(level.TileNpcs).Where(o => System.Text.RegularExpressions.Regex.IsMatch(o.Type, of)).Select((o, i) => (o, i)))
                            Console.WriteLine($"  {i,3} {o.Type} ({o.X}, {o.Y}{(o.Height is { } z ? $", z {z}" : "")}){(o.Pose is { } p ? $" tilt {p.Tilt} x{p.Scale}{(p.Mirror ? " mirrored" : "")}" : "")} {o.Model ?? "(type's model)"}" +
                                (o.Model is { } m && Open().Read(m) is null ? " (no file)" : ""));
                    // Wave 102: the quest objects tiles place (Leitis, the rune stakes), kept apart from the objects.
                    foreach (var o in level.QuestTiles) Console.WriteLine($"   quest tile {o.Type} ({o.X}, {o.Y})");
                    // The NPCs the tiles place (the story glyphs no room line places), and every NPC type a tile of the
                    // level's TileSets can place with another seed: server_objects.py reads both.
                    foreach (var o in level.TileNpcs) Console.WriteLine($"   tile npc {o.Type} ({o.X}, {o.Y})");
                    foreach (var t in level.TileSetNpcTypes) Console.WriteLine($"   tileset npc {t}");
                    foreach (var p in level.Points.Where(p => p.Name.StartsWith("Metadata/", StringComparison.Ordinal)))
                        Console.WriteLine($"   typed point {p.Name} ({p.X}, {p.Y})");
                }
                Shared.ResetHooks();
                return 0;
            case "atlas":
                // poe2 atlas [seed]: what the Gateway serves with Game_POE2_ENDGAME=1 (wave 105): the hub, the maps per biome
                // and the Atlas layout of a seed, ring by ring.
                {
                    uint seed = args.Length > 1 && uint.TryParse(args[1], out uint s) ? s : 1;
                    if (Poe2EndgameData.Load(Open().Read) is not { } endgame) { Console.WriteLine("no WorldAreas or EndgameMaps"); return 1; }
                    Console.WriteLine($"hub {endgame.Rules.Hub}; {endgame.Areas.Count} areas served; biomes {string.Join(", ", endgame.Rules.Biomes)}; " +
                        $"tiers {string.Join(" ", Enumerable.Range(1, 16).Select(t => $"{t}:{endgame.Tiers.LevelOf(t)}"))}");
                    foreach (string biome in endgame.Rules.Biomes)
                        Console.WriteLine($"  {biome}: {string.Join(", ", endgame.Rules.Maps.Where(m => m.Weights.GetValueOrDefault(biome) > 0).Select(m => $"{m.Area} {m.Weights[biome]}"))}");
                    Console.WriteLine($"  maps with a boss: {endgame.Rules.Bosses.Count}");
                    var layout = GameServer.Core.World.Poe2Atlas.Generate(endgame.Rules, seed);
                    Console.WriteLine($"seed {seed}: {layout.Nodes.Count} nodes");
                    foreach (var ring in layout.Nodes.GroupBy(n => GameServer.Core.World.Poe2Atlas.Distance(n.Q, n.R, 0, 0)).OrderBy(g => g.Key).Take(4))
                        Console.WriteLine($"  ring {ring.Key}: {string.Join(", ", ring.Select(n => $"{n.Id} {n.Area} ({n.Biome})"))}");
                }
                return 0;
            case "serve":
                // poe2 serve [seed] [area…]: what the PoE2 Gateway serves with Game_POE2_LATER_ACTS=1 (wave 90): the areas
                // Poe2Campaign reads from the game's tables, then per area its level, exits with their destinations (the
                // entrance sets' agreed area included), the caravan's way out and where a player with no exit back arrives.
                {
                    uint seed = args.Length > 1 && uint.TryParse(args[1], out uint s) ? s : 1;
                    var ids = args.Skip(args.Length > 1 && uint.TryParse(args[1], out _) ? 2 : 1).ToList();
                    var (areas, caravan) = Poe2Campaign.Load(Open().Read);
                    GameServer.Core.World.Poe2Areas.ServeLaterActs(areas);
                    (GameServer.Core.World.Poe2Travel.Current, GameServer.Core.World.Poe2Travel.Enabled) = (caravan, true);
                    Console.WriteLine($"{areas.Count} areas past Act 1; caravan {caravan?.Town ?? "none"} with {caravan?.Stops.Count ?? 0} stops: " +
                        string.Join(", ", caravan?.Stops.Select(st => $"{st.Index}={st.Area}{(st.QuestFlag is null ? "" : $" ({st.QuestFlag})")}") ?? []));
                    if (ids.Count == 0) ids = [.. areas.Select(a => a.Id)];
                    foreach (var id in ids) Serve(id, seed, caravan);
                }
                Shared.ResetHooks();
                return 0;
            case "census":
                // poe2 census [seed] [area regex] [--out file.jsonl] [--timeout s]: every WorldAreas row with topologies
                // through Poe2Level.Generate, where it stops or what exits it finds (Poe2Census.cs).
                return Poe2Census.Run(args.Skip(1).ToArray());
            case "tdtscan":
                return Poe2Census.TdtScan(args.Skip(1).ToArray());
            case "all":
                foreach (var a in new[] { "G1_town", "G1_2", "G1_3", "G1_4" })
                {
                    try { Compare(a, 1, quiet: true); }
                    catch (Exception e) { Console.WriteLine($"{a} seed 1: stop: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
                    finally { Shared.ResetHooks(); }
                }
                return 0;
            default:
                // poe2 <area> <seed>: generate and compare with the capture.
                if (args.Length < 2) { Console.Error.WriteLine("usage: poe2 <area> <seed> | poe2 all | poe2 ls <regex> | poe2 cat <path>… | poe2 row <Table> <Id> | poe2 files <area> [level] [--list] | poe2 graph <area> [index]"); return 2; }
                try { Compare(args[0], uint.Parse(args[1]), quiet: false); }
                finally { Shared.ResetHooks(); }
                return 0;
        }
    }

    /// <summary>Act 1's areas (GameServer.Core's Poe2Areas.Act1).</summary>
    static readonly string[] Act1 = ["G1_town", "G1_1", "G1_2", "G1_3", "G1_4", "G1_5", "G1_6", "G1_7", "G1_8", "G1_9", "G1_10",
        "G1_11", "G1_12", "G1_13_1", "G1_13_2", "G1_14", "G1_15"];

    static void Level(string id, uint seed)
    {
        Poe2Level level;
        try { level = Poe2Level.Generate(Files(), Open().Read, id, seed); }
        catch (Exception e)
        {
            Console.WriteLine($"{id} seed {seed}: stops: {e.GetType().Name}: {e.Message.Split('\n')[0]}" +
                (e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("GameServer.Data")) is { } at ? $" ({at.Trim()})" : ""));
            return;
        }
        string exits = string.Join(", ", level.Objects.Where(o => o.Type.EndsWith("/AreaTransition") || o.Type.EndsWith("/AreaTransition_Animate"))
            .Select(o => $"{Path.GetFileNameWithoutExtension(o.Room ?? "-")}" + (o.Room is not null && level.Entrances.TryGetValue(o.Room, out var e)
                ? $"=entrance{e.Index}{(e.FromName ? " (by name)" : "")}" : "=?")));
        string check = "";
        string stem = Path.Combine(Captures, $"{id}_seed{seed}");
        if (File.Exists(stem + ".json") && File.Exists(stem + ".bin"))
        {
            using var meta = JsonDocument.Parse(File.ReadAllText(stem + ".json"));
            int w = meta.RootElement.GetProperty("w").GetInt32(), h = meta.RootElement.GetProperty("h").GetInt32();
            List<Poe2PlacedObject>? objects = null;
            if (File.Exists(stem + ".objects.json"))
            {
                using var od = JsonDocument.Parse(File.ReadAllText(stem + ".objects.json"));
                objects = [.. od.RootElement.EnumerateArray().Select(o => new Poe2PlacedObject(o.GetProperty("type").GetString()!,
                    o.TryGetProperty("model", out var m) ? m.GetString() : null, o.GetProperty("room").GetString(),
                    o.GetProperty("x").GetInt32(), o.GetProperty("y").GetInt32(), o.TryGetProperty("rotation", out var r) ? r.GetSingle() : 0))];
            }
            var (same, report) = level.Check(File.ReadAllBytes(stem + ".bin"), w, h, objects);
            check = $"; capture {(same ? "MATCHES" : "DIFFERS")}: {report}";
        }
        Console.WriteLine($"{id} seed {seed}: generated in {level.Milliseconds} ms, {level.Width}x{level.Height}, " +
            $"{level.Walk.Count(c => c >= 1)} walkable, {level.Doodads} doodads, {level.Objects.Count} objects, tile hash {level.TileHash}; " +
            $"exits {(exits.Length == 0 ? "none" : exits)}" + check +
            string.Concat(level.Notes.Where(n => n.StartsWith("doodad stage stops")).Select(n => "; " + n)));
    }

    // One line per area for `poe2 serve` (wave 90): what Program.Poe2's Poe2Layout / Poe2CaravanExits / Poe2Spawn would make
    // of the generated level (the Gateway's ServerLevelsPoe2.Destinations is repeated here).
    static void Serve(string id, uint seed, GameServer.Core.World.Poe2Travel.Caravan? caravan)
    {
        if (GameServer.Core.World.Poe2Areas.ById(id) is not { } area) { Console.WriteLine($"{id}: not served"); return; }
        Poe2Level level;
        try { level = Poe2Level.Generate(Files(), Open().Read, id, seed); }
        catch (Exception e)
        {
            Console.WriteLine($"{id} (level {area.Level}{(area.Town ? ", town" : "")}): NOT GENERATED ({e.GetType().Name}: {e.Message.Split('\n')[0]})");
            return;
        }
        var objects = level.Objects.Select(o => new GameServer.Core.World.Poe2Areas.PlacedObject(o.Type, o.Model, o.Room, o.X, o.Y, o.Rotation)).ToList();
        var destinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (room, set) in level.EntranceSets)
            if (Poe2Exits.Destination(set, area.Connections) is { } to) destinations[room] = to;
        var notes = new List<string>();
        var exits = GameServer.Core.World.Poe2Areas.Exits(area, objects,
            notes, level.Entrances.ToDictionary(e => e.Key, e => e.Value.Index, StringComparer.OrdinalIgnoreCase), level.RoomTags, destinations,
            Poe2Campaign.EntrancePoints(level.Points)).ToList();
        if (caravan is not null && caravan.Town == id && GameServer.Core.World.Poe2Travel.CaravanExit(area, objects, caravan.At(0)?.Area) is { } door)
            exits.Add(door);
        string Name(ushort hash) => GameServer.Core.World.Poe2Areas.ByHash(hash)?.Id ?? $"0x{hash:x4}";
        bool Walkable(int x, int y) => x >= 0 && y >= 0 && x < level.Width && y < level.Height && level.Walk[y * level.Width + x] >= 1;
        var fallback = GameServer.Core.World.Poe2Travel.FallbackArrival(objects, exits, Walkable);
        var unreached = area.Connections.Distinct().Where(c => exits.All(e => Name(e.DestinationHash16) != c)).ToList();
        Console.WriteLine($"{id} (level {area.Level}{(area.Town ? ", town" : "")}): exits " +
            (exits.Count == 0 ? "none" : string.Join(", ", exits.Select(e => e.InAreaTarget is null ? $"({e.GridX}, {e.GridY})→{Name(e.DestinationHash16)}" : $"({e.GridX}, {e.GridY})→in-area"))) +
            $"; no exit to {(unreached.Count == 0 ? "-" : string.Join(" ", unreached))}; fallback arrival {(fallback is { } f ? $"({f.X}, {f.Y})" : "none")}; " +
            $"{objects.Count(o => o.Type.StartsWith("Metadata/NPC/"))} NPC objects, {objects.Count(o => o.Type.StartsWith("Metadata/Monsters/"))} monsters, " +
            $"{notes.Count} exit notes");
        foreach (var note in notes) Console.WriteLine($"    {note}");
        if (Environment.GetEnvironmentVariable("LEVELGEN_SERVE_POINTS") == "1")
            foreach (var p in level.Points.Where(p => p.Name.StartsWith("entrance", StringComparison.Ordinal)))
                Console.WriteLine($"    point {p.Name} ({p.X}, {p.Y}) {Path.GetFileName(p.Room)}");
    }

    static bool LooksText(byte[] d) => d.Length >= 2 && ((d[0] == 0xff && d[1] == 0xfe) || d.Take(64).All(b => b == 0 || b == 9 || b == 10 || b == 13 || (b >= 32 && b < 127)));

    static void WorldMap(string[] args)
    {
        uint seed = args.Length > 0 && uint.TryParse(args[0], out uint s) ? s : 0;
        var areaIds = args.Skip(args.Length > 0 && uint.TryParse(args[0], out _) ? 1 : 0).ToList();
        if (areaIds.Count == 0) areaIds = ["G1_town", "G1_2", "G1_4"];
        var files = Files();
        var areas = Poe2Area.Table(Open().Read, "WorldAreas");
        var map = Poe2WorldMap.Build(files, 1, seed) ?? throw new InvalidOperationException("no world map for act 1");
        Console.WriteLine($"world map {map.Graph}, seed {seed}; exist-roll draws {map.Draws.Count}");
        foreach (var (type, list) in map.Instances)
            Console.WriteLine($"  {type.Split('/')[^1]}: {string.Join(" ", list.Select(p => $"({p.X},{p.Y})"))}");
        var pins = Poe2Area.Table(Open().Read, "MapPins");
        Console.WriteLine("  pins: " + string.Join(", ", Enumerable.Range(0, pins.Count).Where(r => pins.I32(r, 0x48) == 1)
            .Select(r => $"{pins.String(r, 0)}{(map.PinPosition(r) is { } p ? $"({p.X},{p.Y})" : "(-)")}")));
        int before = map.Picks.Count;
        foreach (var id in areaIds)
        {
            int row = areas.Find(r => areas.String(r, 0) == id);
            int pin = map.PinFor(row);
            var slots = map.AreaSlots(row, AreaInfo.Poe2DefaultVariant);
            var pairs = map.Pairs(row, slots, AreaInfo.Poe2DefaultVariant, 8);
            Console.WriteLine($"{id}: pin {pin} at {map.PinPosition(pin)}, slots [{string.Join(", ", slots)}], {pairs.Count} pairs: " +
                string.Join(", ", pairs.Select(p => $"{Path.GetFileNameWithoutExtension(p.Topology.Graph)} o{p.Orientation}")));
        }
        // Picks: the world-map topology, the instance picks, then one propagation per area asked (the client runs it once).
        Console.WriteLine("picks (l n result): " + string.Join(" ", map.Picks.Take(before + (map.Picks.Count - before) / Math.Max(1, areaIds.Count)).Select(p => $"{p.Arg}:{p.Result}")));
    }

    static void Row(string table, string id)
    {
        var dat = Poe2Area.Table(Open().Read, table);
        int row = int.TryParse(id, out int n) ? n : dat.Find(r => dat.String(r, 0) == id);
        Console.WriteLine($"{table}: {dat.Count} rows of {dat.RowSize} bytes; row {row}");
        if (row < 0) return;
        var bytes = dat.RowBytes(row);
        for (int i = 0; i < bytes.Length; i += 16)
            Console.WriteLine($"  +0x{i:x3}: {Convert.ToHexString(bytes.AsSpan(i, Math.Min(16, bytes.Length - i)))}");
    }

    /// <summary>The area's row and a seeded generator with its draw logs (<see cref="LevelRandom.Log"/> and <see cref="LevelRandom.Poe2Log"/>),
    /// after the diagnostic switches: LEVELGEN_POE2_SKIP=n (n <c>Next(0xffffffff)</c> before the generation, a stand-in
    /// for draws PoE2 makes that the port does not), LEVELGEN_POE2_TOPOLOGY=&lt;regex&gt; (only the topologies whose graph
    /// matches), LEVELGEN_POE2_ORIENTATION=c (every topology allows only orientation c). The draws after a switch are not
    /// the client's.</summary>
    public static (AreaInfo Area, LevelRandom Rng) Prepare(string areaId, uint seed, int level = 1)
    {
        var area = Poe2Area.Load(Open().Read, areaId, level);
        var rng = new LevelRandom(seed, area.RandomnessDisabled) { Log = [], Poe2Log = [] };
        if (int.TryParse(Environment.GetEnvironmentVariable("LEVELGEN_POE2_SKIP"), out int skip))
            for (int i = 0; i < skip; i++) rng.Next(uint.MaxValue);
        if (Environment.GetEnvironmentVariable("LEVELGEN_POE2_TOPOLOGY") is { Length: > 0 } only)
            area = area with { Topologies = area.Topologies.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.Graph, only)).ToList() };
        if (int.TryParse(Environment.GetEnvironmentVariable("LEVELGEN_POE2_ORIENTATION"), out int forced))
            area = area with { Topologies = area.Topologies.Select(t => t with { Orientations = [forced] }).ToList() };
        return (area, rng);
    }

    /// <summary>The switches in force (for a report: draws after them are not the client's).</summary>
    public static string Switches() => string.Join(" ", new[] { "LEVELGEN_POE2_SKIP", "LEVELGEN_POE2_TOPOLOGY", "LEVELGEN_POE2_ORIENTATION", "LEVELGEN_POE2_NOWIGGLE", "LEVELGEN_NODOODADS" }
        .Where(v => Environment.GetEnvironmentVariable(v) is { Length: > 0 }).Select(v => $"{v}={Environment.GetEnvironmentVariable(v)}"));

    public static string CapturesDir => Captures;

    /// <summary>One area: the port's generation on PoE2's files against the capture, stage by stage, stopping at the first
    /// stage that fails (and saying which).</summary>
    static void Compare(string areaId, uint seed, bool quiet)
    {
        string stem = Path.Combine(Captures, $"{areaId}_seed{seed}");
        var fs = Open();
        var files = Files();
        void Say(string s) { if (!quiet) Console.WriteLine(s); }

        // 1. The area's row (PoE2 offsets, Poe2Area).
        var (area, rng) = Prepare(areaId, seed);
        Say($"{areaId}: town {area.IsTown}, level {area.Level}, hash16 0x{area.Hash16:x4}, topologies " +
            string.Join(", ", area.Topologies.Select(t => $"{t.Graph} [{string.Join(",", t.Orientations)}] v{t.Variant}")));

        // 2. Generation.
        var notes = new List<string>();
        GenerationResult result;
        try { result = LevelGenerator.Generate(files, area, seed, Poe2Area.DefaultVariant, rng: rng, notes: notes); }
        catch (Exception e)
        {
            foreach (var n in notes) Say("  " + n);
            Console.WriteLine($"{areaId} seed {seed}: generation stops after {rng.Log!.Count} draws: {e.GetType().Name}: {e.Message.Split('\n')[0]}");
            if (Environment.GetEnvironmentVariable("LEVELGEN_STACK") is not null) Console.WriteLine(e);
            return;
        }
        foreach (var n in notes) Say("  " + n);
        var grid = result.Grid;
        Say($"  grid {grid.Width}x{grid.Height} tiles, {rng.Log!.Count} draws, tile hash {grid.Hash()}");

        // 3. Size against the capture.
        // Without one, the walk grid and the objects are still built and counted (what the Gateway would serve).
        int cw = 0, ch = 0;
        bool captured = File.Exists(stem + ".json");
        if (captured)
        {
            using var meta = JsonDocument.Parse(File.ReadAllText(stem + ".json"));
            (cw, ch) = (meta.RootElement.GetProperty("w").GetInt32(), meta.RootElement.GetProperty("h").GetInt32());
        }
        int pw = grid.Width * 23, ph = grid.Height * 23;
        string size = captured ? $"size port {pw}x{ph} capture {cw}x{ch}" : $"size {pw}x{ph}, no capture";

        // 4. Walkability, with the doodads (the doodad stage may stop: walk without the rest).
        byte[]? walk = null;
        string walkNote;
        try
        {
            var w = Walkability.Build(grid, t => files.Walk(t.Path));
            var dn = new List<string>();
            int doodads = 0;
            if (Environment.GetEnvironmentVariable("LEVELGEN_NODOODADS") is null)
            {
                var stage = new DoodadStage(files, result.Random, grid, w, dn);
                try { stage.Run(result.Records); }
                catch (Exception e) { dn.Add($"doodad stage stops: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
                doodads = stage.Placed.Count;
                // LEVELGEN_NEAR=x,y,r: the placed doodads within r cells of (x, y), with their hulls.
                if (!quiet && Environment.GetEnvironmentVariable("LEVELGEN_NEAR") is { Length: > 0 } near && near.Split(',').Select(int.Parse).ToArray() is [var nx, var ny, var nr])
                    foreach (var p in stage.Placed.Where(p => Math.Abs(p.X - nx) <= nr && Math.Abs(p.Y - ny) <= nr))
                        Say($"  near: {p.Model} ({p.X}, {p.Y}) {p.Angle:0.###} hull {!(DoodadHull.Load(files.Text, p.Model)?.IsEmpty ?? true)}");
            }
            walk = w.Walk;
            walkNote = $"{doodads} doodads" + (dn.Count == 0 ? "" : $" ({dn.Distinct().Count()} notes: {dn.Last()})");
        }
        catch (Exception e) { walkNote = $"walkability stops: {e.GetType().Name}: {e.Message.Split('\n')[0]}"; }

        string walkResult = walk is null ? "-" : $"{walk.Count(c => c >= 1)} walkable cells";
        if (walk is not null && File.Exists(stem + ".bin"))
        {
            var theirs = File.ReadAllBytes(stem + ".bin");
            if (cw != pw || ch != ph) walkResult = "not compared (size)";
            else
            {
                // PoE2 walks on cells >= 1: count both the exact values and walkable / not.
                int exact = 0, sameWalkable = 0;
                var first = new List<string>();
                var byValue = new Dictionary<(int, int), int>();
                for (int i = 0; i < walk.Length; i++)
                {
                    if (walk[i] == theirs[i]) { exact++; sameWalkable++; continue; }
                    if ((walk[i] >= 1) == (theirs[i] >= 1)) sameWalkable++;
                    if (first.Count < 10) first.Add($"({i % pw}, {i / pw}) client {theirs[i]} port {walk[i]}");
                    byValue[(theirs[i], walk[i])] = byValue.GetValueOrDefault((theirs[i], walk[i])) + 1;
                }
                walkResult = $"{walk.Length - exact} of {walk.Length} cells differ ({100.0 * exact / walk.Length:0.00}% exact, " +
                    $"{100.0 * sameWalkable / walk.Length:0.00}% same walkable)";
                if (!quiet && first.Count > 0)
                {
                    Say("  first differing cells: " + string.Join("; ", first));
                    Say("  by value: " + string.Join(" ", byValue.OrderByDescending(p => p.Value).Take(8).Select(p => $"[client {p.Key.Item1} port {p.Key.Item2}: {p.Value}]")));
                }
            }
        }

        // 5. Objects: area transitions, waypoint, checkpoints against the capture's (type and cell).
        string objResult = "-";
        if (File.Exists(stem + ".objects.json"))
        {
            using var od = JsonDocument.Parse(File.ReadAllText(stem + ".objects.json"));
            var theirs = od.RootElement.EnumerateArray().Select(o => new Poe2PlacedObject(o.GetProperty("type").GetString()!,
                o.TryGetProperty("model", out var m) ? m.GetString() : null, o.GetProperty("room").GetString(),
                o.GetProperty("x").GetInt32(), o.GetProperty("y").GetInt32(),
                o.TryGetProperty("rotation", out var r) ? r.GetSingle() : 0)).ToList();
            try
            {
                // What the Gateway serves (Poe2Objects: the room lines and tile objects, client-only and league types out).
                var mine = Poe2Objects.Of(files, result);
                objResult = Poe2Objects.Compare(mine, theirs).ToString();
                if (!quiet)
                {
                    foreach (var g in theirs.GroupBy(t => t.Type).OrderByDescending(g => g.Count()).Take(12))
                        Say($"  capture: {g.Count()} x {g.Key}");
                    // The typed lines left out as client-only or league objects (not compared).
                    foreach (var g in Poe2Objects.RoomLines(result).Where(l => !Poe2Objects.NotServer.IsMatch(l.Object.Type))
                        .Select(l => (l.Object.Type, League: Poe2Objects.LeagueCategory(files.Text, l.Object.Type))).Where(l => l.League is not null)
                        .GroupBy(l => l))
                        Say($"  left out (league_category {g.Key.League}): {g.Count()} x {g.Key.Type}");
                }
            }
            catch (Exception e) { objResult = $"objects stop: {e.GetType().Name}: {e.Message.Split('\n')[0]}"; }
        }
        else
        {
            try
            {
                var mine = Poe2Objects.Of(files, result);
                objResult = $"{mine.Count} generated, no capture (" + string.Join(", ", mine.GroupBy(o => o.Type.Split('/')[^1])
                    .Where(g => g.Key.StartsWith("AreaTransition") || g.Key.StartsWith("Waypoint") || g.Key == "Checkpoint")
                    .Select(g => $"{g.Count()} {g.Key}")) + ")";
                if (!quiet)
                    foreach (var o in mine.Where(o => o.Type.Contains("AreaTransition") || o.Type.Contains("Waypoint")))
                        Say($"  object: {o.Type.Split('/')[^1]} {o.Model?.Split('/')[^1]} {o.Room ?? "-"} ({o.X}, {o.Y})");
            }
            catch (Exception e) { objResult = $"objects stop: {e.GetType().Name}: {e.Message.Split('\n')[0]}"; }
        }

        // The rooms placed, to line up with the capture's object rooms.
        if (!quiet)
            foreach (var r in result.Records)
            {
                Say($"  record ({r.X}, {r.Y}) {r.W}x{r.H} {r.MasterPath}: {r.Rooms.Count} rooms");
                foreach (var p in r.Rooms.Take(400)) Say($"    {p.Room.Path} at ({p.X}, {p.Y}) o{p.Orientation} [{string.Join(" ", p.Descriptions)}]");
            }
        if (!quiet && Environment.GetEnvironmentVariable("LEVELGEN_WALK") is { Length: > 0 } walkOut && walk is not null) File.WriteAllBytes(walkOut, walk);
        Console.WriteLine($"{areaId} seed {seed}: generated, {rng.Log.Count} draws, {size}; walk: {walkResult}; {walkNote}; objects: {objResult}");
    }
}

/// <summary>The loose bundles of a Steam install: the index (Bundles2/_.index.bin), each bundle read from disk (bundle
/// names are relative to the install root, Bundles2's parent) and kept in a small LRU.</summary>
sealed class Poe2Files
{
    readonly IOodleDecoder _oodle;
    readonly GameIndex _index;
    readonly Dictionary<int, byte[]> _cache = new();
    readonly LinkedList<int> _lru = new();
    long _bytes;

    public string Dir { get; }

    public Poe2Files(string dir, IOodleDecoder oodle)
    {
        Dir = dir;
        _oodle = oodle;
        _index = GameIndex.Parse(BundleFile.DecompressWhole(File.ReadAllBytes(Path.Combine(dir, "_.index.bin")), oodle));
    }

    public IEnumerable<string> Paths() => _index.Paths(BundleFile.DecompressWhole(_index.PathTableBundle, _oodle));

    public byte[]? Read(string path)
    {
        if (!_index.TryGetFile(path, out var loc)) return null;
        return BundleFile.DecompressSlice(Bundle(loc.BundleIndex), loc.Offset, loc.Size, _oodle);
    }

    byte[] Bundle(int i)
    {
        if (_cache.TryGetValue(i, out var b)) { _lru.Remove(i); _lru.AddFirst(i); return b; }
        b = File.ReadAllBytes(Path.Combine(Dir, "..", _index.BundleFiles[i]));
        _cache[i] = b;
        _lru.AddFirst(i);
        _bytes += b.Length;
        while (_bytes > 1L << 30 && _lru.Last is { } last && last.Value != i)
        {
            _lru.RemoveLast();
            if (_cache.Remove(last.Value, out var old)) _bytes -= old.Length;
        }
        return b;
    }
}

/// <summary>PoE2's WorldAreas / Topologies rows (Data/Balance/*.datc64, offsets from data/schema/schema.min.json's
/// PoE2 columns, checked on the 0.5.x tables): what <see cref="AreaInfo"/> needs.</summary>
static class Poe2Area
{
    /// <summary>The selected PoE2 build's default topology variant.</summary>
    public static int DefaultVariant => AreaInfo.Poe2DefaultVariant;

    public static RawDat Table(Func<string, byte[]?> read, string name) =>
        new(read($"Data/Balance/{name}.datc64") ?? read($"Data/{name}.datc64") ?? throw new FileNotFoundException($"Data/Balance/{name}.datc64"));

    /// <summary>Read sub-area lookups and use the area's level at +0x26 unless supplied.</summary>
    public static AreaInfo Load(Func<string, byte[]?> read, string areaId, int level = 0) => Poe2Level.LoadArea(read, areaId, level);
}
