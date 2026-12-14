using System.Text.Json;
using System.Text.RegularExpressions;
using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace LevelGenTool;

/// <summary>`lg.ps1 poe2 census [seed] [area regex] [--out file.jsonl] [--timeout s]`: every PoE2 WorldAreas row with
/// topologies run through <see cref="Poe2Level.Generate"/> (what the Gateway serves), one line per area: where it stops
/// (stage and exception) or what it made (size, walkable cells, exits with their connection index, waypoint, arrival
/// markers, checkpoints), and which of the area's WorldAreas connections no exit leads to. A generation that runs past
/// the timeout (default 60 s) is reported as a hang and left running on its thread (the census goes on).</summary>
static class Poe2Census
{
    public sealed record Row(string Id, int Act, int Type, bool Town, int Topologies, string Kinds, string Status, string? Stage,
        string? Error, long Ms, int Width, int Height, int Walkable, int Doodads, int Exits, int ExitsIndexed, int Waypoints,
        int Arrivals, int Checkpoints, int Connections, string[] Unreached, string[] ExitDetails, uint TileHash, string? DoodadNote);

    /// <summary>`poe2 tdtscan [path regex]`: every .tdt's walkability part through <see cref="TileWalk.Parse"/>, counted
    /// by version and result, with the first failures.</summary>
    public static int TdtScan(string[] args)
    {
        var fs = Poe2.Open();
        var re = new Regex(args.FirstOrDefault() ?? @"\.tdt$", RegexOptions.IgnoreCase);
        var counts = new Dictionary<string, int>();
        int shown = 0;
        foreach (var p in fs.Paths().Where(p => p.EndsWith(".tdt", StringComparison.OrdinalIgnoreCase) && re.IsMatch(p)))
        {
            var data = fs.Read(p);
            if (data is null) continue;
            int version = BitConverter.ToInt32(data, 0);
            string result;
            try { result = TileWalk.Parse(data, poe2: true) is null ? "null" : "ok"; }
            catch (Exception e) { result = e.Message; if (shown++ < 15) Console.WriteLine($"{p} v{version}: {e.Message}"); }
            string k = $"v{version} {result}";
            counts[k] = counts.GetValueOrDefault(k) + 1;
        }
        foreach (var (k, n) in counts.OrderBy(k => k.Key)) Console.WriteLine($"{n,7} {k}");
        return 0;
    }

    public static int Run(string[] args)
    {
        uint seed = args.Length > 0 && uint.TryParse(args[0], out uint s) ? s : 1;
        var rest = args.Skip(args.Length > 0 && uint.TryParse(args[0], out _) ? 1 : 0).ToList();
        string? outFile = Option(rest, "--out");
        int timeout = int.TryParse(Option(rest, "--timeout"), out int t) ? t : 60;
        var filter = rest.FirstOrDefault(a => !a.StartsWith("--")) is { } f ? new Regex(f, RegexOptions.IgnoreCase) : null;

        var read = Poe2.Open().Read;
        var areas = Poe2Area.Table(read, "WorldAreas");
        var ids = Enumerable.Range(0, areas.Count).Where(r => areas.RefList(r, 0x60).Length > 0).Select(r => areas.String(r, 0))
            .Where(id => filter is null || filter.IsMatch(id)).ToList();
        Console.Error.WriteLine($"census: {ids.Count} areas with topologies, seed {seed}");
        using var writer = outFile is null ? null : new StreamWriter(outFile, append: false);
        int hangs = 0;
        foreach (var id in ids)
        {
            var task = Task.Run(() => One(id, seed));
            Row row;
            if (!task.Wait(TimeSpan.FromSeconds(timeout)))
            {
                hangs++;
                row = Empty(id, read) with { Status = "hang", Error = $"no result after {timeout} s" };
                if (hangs >= 4) { Console.Error.WriteLine("census: 4 hangs, stopping"); Print(row, writer); break; }
            }
            else row = task.Result;
            Print(row, writer);
        }
        return 0;
    }

    static string? Option(List<string> args, string name)
    {
        int i = args.IndexOf(name);
        if (i < 0 || i + 1 >= args.Count) return null;
        string v = args[i + 1];
        args.RemoveRange(i, 2);
        return v;
    }

    static void Print(Row r, StreamWriter? writer)
    {
        string what = r.Status switch
        {
            "ok" or "no-exits" or "partial-exits" => $"{r.Width}x{r.Height}, {r.Walkable} walkable, {r.Doodads} doodads, exits {r.ExitsIndexed}/{r.Exits} indexed, " +
                $"wp {r.Waypoints}, arrivals {r.Arrivals}, checkpoints {r.Checkpoints}, connections {r.Connections}" +
                (r.Unreached.Length > 0 ? $", unreached [{string.Join(" ", r.Unreached)}]" : "") + (r.DoodadNote is null ? "" : $"; {r.DoodadNote}"),
            _ => $"{r.Stage}: {r.Error}",
        };
        Console.WriteLine($"{r.Id,-34} act {r.Act,2} type {r.Type,3} {r.Kinds,-8} {r.Status,-13} {r.Ms,6} ms  {what}");
        writer?.WriteLine(JsonSerializer.Serialize(r));
        writer?.Flush();
    }

    static Row Empty(string id, Func<string, byte[]?> read)
    {
        var areas = Poe2Area.Table(read, "WorldAreas");
        var topologies = Poe2Area.Table(read, "Topologies");
        int row = areas.Find(r => areas.String(r, 0) == id);
        var tops = areas.RefList(row, 0x60).Select(t => topologies.String(t, 8)).ToList();
        string kinds = string.Join("+", tops.Select(g => Path.GetExtension(g).TrimStart('.').ToLowerInvariant()).Distinct().Order());
        return new Row(id, areas.I32(row, 0x10), areas.I32(row, 0x1b4), areas.Bool(row, 0x14), tops.Count, kinds, "", null, null, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, areas.RowRefList(row, 0x16).Length, [], [], 0, null);
    }

    public static Row One(string id, uint seed)
    {
        var read = Poe2.Open().Read;
        var row = Empty(id, read);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Poe2Level level;
        try { level = Poe2Level.Generate(Poe2.Files(), read, id, seed); }
        catch (Exception e)
        {
            string? stage = e.StackTrace?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains("GameServer.Data"));
            if (stage is not null) stage = Regex.Replace(stage, @"^at GameServer\.Data\.Terrain\.(Generation\.)?", "").Split(" in ")[0];
            return row with { Status = Classify(e), Stage = stage, Error = $"{e.GetType().Name}: {e.Message.Split('\n')[0]}", Ms = clock.ElapsedMilliseconds };
        }
        finally { Shared.ResetHooks(); }

        var areas = Poe2Area.Table(read, "WorldAreas");
        int r = areas.Find(x => areas.String(x, 0) == id);
        var connections = areas.RowRefList(r, 0x16).Select(c => areas.String(c, 0)).ToList();
        // Each exit's destination (Poe2Exits: a room's single entrance index, else the area its entrances agree on).
        var resolved = Poe2Exits.Resolve(level, connections);
        var exits = resolved.Select(x => x.Object).ToList();
        int indexed = resolved.Count(x => x.Destination is not null);
        var reachedAreas = resolved.Where(x => x.Destination is not null).Select(x => x.Destination!).ToHashSet();
        var details = resolved.Select(x => $"{Path.GetFileNameWithoutExtension(x.Object.Room ?? "-")}={x.How}->{x.Destination ?? "?"}").ToList();
        var unreached = connections.Distinct().Where(c => !reachedAreas.Contains(c)).ToArray();
        int walkable = level.Walk.Count(c => c >= 1);
        string status = walkable == 0 ? "empty" : exits.Count == 0 && connections.Count > 0 ? "no-exits"
            : unreached.Length > 0 ? "partial-exits" : "ok";
        return row with
        {
            Status = status, Ms = level.Milliseconds, Width = level.Width, Height = level.Height, Walkable = walkable, Doodads = level.Doodads,
            Exits = exits.Count, ExitsIndexed = indexed,
            Waypoints = level.Objects.Count(o => o.Type.EndsWith("/Waypoint")),
            Arrivals = level.Objects.Count(o => o.Type.EndsWith("/AreaTransition_Auto")),
            Checkpoints = level.Objects.Count(o => o.Type.EndsWith("/Checkpoint")),
            Unreached = unreached, ExitDetails = [.. details], TileHash = level.TileHash,
            DoodadNote = level.Notes.FirstOrDefault(n => n.StartsWith("doodad stage stops")),
        };
    }

    static string Classify(Exception e) => e switch
    {
        FileNotFoundException => "missing-file",
        NotSupportedException => "unsupported",
        InvalidOperationException when e.Message.Contains("No suitable room") || e.Message.Contains("No possible rooms") => "layout",
        InvalidOperationException => "invalid-op",
        InvalidDataException => "bad-data",
        _ => "exception",
    };
}
