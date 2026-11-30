using System.Diagnostics;
using System.Text.Json;
using GameServer.Data.Terrain.Generation;

namespace LevelGenTool;

/// <summary>`lg.ps1 poe2 diff &lt;area&gt; &lt;seed&gt; [trace]`: the port's PoE2 generation (Poe2.Prepare: the same area row
/// and switches as `poe2 &lt;area&gt; &lt;seed&gt;`) with <see cref="LevelRandom.Poe2Log"/> on, against the client's
/// generation trace (default &lt;captures&gt;/&lt;area&gt;_seed&lt;seed&gt;.gen.json). Reports the first differing draw (index,
/// kind, client caller VA, argument, result; the port's caller and stage), then the graph snapshots, the tiles, the
/// tile hash, the doodads (&lt;trace stem&gt;.doodads.json) and the walk grid (&lt;captures&gt;/…​.bin).
/// Options: --from N (start at the client's draw N), --no-align (compare from draw 0; by default the client's draws
/// before the port's first, e.g. the world-map pre-pass, are skipped), --raw (compare 'r' records too), --blocks N (the first N difference blocks after
/// resyncing on 4 matching draws, 0 for none; default 12), --around N
/// (N draws of context on each side), --all (every differing doodad / tile line).</summary>
static class Poe2Diff
{
    public static int Run(string[] args)
    {
        string areaId = args[0];
        uint seed = uint.Parse(args[1]);
        var rest = args.Skip(2).ToList();
        string? Opt(string name)
        {
            int i = rest.IndexOf(name);
            if (i < 0 || i + 1 >= rest.Count) return null;
            string v = rest[i + 1];
            rest.RemoveRange(i, 2);
            return v;
        }
        bool Flag(string name) => rest.Remove(name);
        int? from = Opt("--from") is { } f ? int.Parse(f) : null;
        int around = Opt("--around") is { } a ? int.Parse(a) : 4;
        int blocksMost = Opt("--blocks") is { } bm ? int.Parse(bm) : 12;
        bool raw = Flag("--raw"), noAlign = Flag("--no-align"), all = Flag("--all");
        string tracePath = rest.FirstOrDefault() ?? Path.Combine(Poe2.CapturesDir, $"{areaId}_seed{seed}.gen.json");
        if (!File.Exists(tracePath)) { Console.WriteLine($"no trace {tracePath}"); return 1; }
        var trace = Poe2Trace.Parse(File.ReadAllText(tracePath));
        string stem = tracePath.EndsWith(".gen.json", StringComparison.OrdinalIgnoreCase) ? tracePath[..^".gen.json".Length] : Path.ChangeExtension(tracePath, null);

        var (area, rng) = Poe2.Prepare(areaId, seed);
        rng.Where = PortCaller;
        var log = rng.Poe2Log!;
        var files = Poe2.Files();
        var stages = new List<(string Name, int At, List<string> Nodes, List<string> Edges)>();
        void OnStage(string name, TileGraph g) => stages.Add((name, log.Count, g.Nodes.Select(n => Poe2Trace.NodeText(g, n)).ToList(),
            g.Edges.Select(e => Poe2Trace.EdgeText(g, e)).ToList()));
        string sw = Poe2.Switches();
        Console.WriteLine($"{areaId} seed {seed}: trace {Path.GetFileName(tracePath)} ({trace.Area} seed {trace.Seed}, final {trace.FinalSeed}, " +
            $"{trace.Records.Count} records, {trace.W}x{trace.H} tiles, tile hash {trace.TileHash?.ToString() ?? "-"}" +
            (trace.Dropped > 0 ? $", {trace.Dropped} DROPPED" : "") + ")" + (sw.Length > 0 ? $"; switches {sw}" : ""));

        var notes = new List<string>();
        GenerationResult? result = null;
        string? stop = null;
        try { result = LevelGenerator.Generate(files, area, seed, Poe2Area.DefaultVariant, rng: rng, notes: notes, onStage: OnStage); }
        catch (Exception e)
        {
            stop = $"{e.GetType().Name}: {e.Message.Split('\n')[0]}";
            if (Environment.GetEnvironmentVariable("LEVELGEN_STACK") is not null) Console.WriteLine(e);
        }
        foreach (var n in notes) Console.WriteLine("  " + n);
        int generated = log.Count;
        stages.Add(("(generated)", generated, [], []));

        // The doodad stage continues on the generator's RNG (as the client's, before the hash) and its draws follow.
        Walkability? walk = null;
        List<PlacedDoodad>? placed = null;
        if (result is not null)
            try
            {
                walk = Walkability.Build(result.Grid, t => files.Walk(t.Path));
                walk.Poe2Collision = area.Poe2 && Environment.GetEnvironmentVariable("LEVELGEN_POE1_COLLISION") is null;
                if (Environment.GetEnvironmentVariable("LEVELGEN_NODOODADS") is null)
                {
                    stages.Add(("doodads", log.Count, [], []));
                    var dn = new List<string>();
                    var stage = new DoodadStage(files, result.Random, result.Grid, walk, dn);
                    try { stage.Run(result.Records); }
                    catch (Exception e) { Console.WriteLine($"  doodad stage stops: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
                    placed = stage.Placed;
                }
            }
            catch (Exception e) { Console.WriteLine($"  walkability stops: {e.GetType().Name}: {e.Message.Split('\n')[0]}"); }
        Console.WriteLine(stop is null ? $"port: generated, {generated} draws, {log.Count} with the doodads" : $"port: stops after {generated} draws: {stop}");

        // 1. Draws.
        var client = trace.Draws(raw);
        var portAt = Enumerable.Range(0, log.Count).Where(i => TraceDraw.IsDraw(log[i].Kind, raw)).ToList();
        var port = portAt.Select(i => log[i]).ToList();
        int start = from ?? 0;
        if (from is null && !noAlign && port.Count > 0 && (client.Count == 0 || !DrawDiff.Same(client[0], port[0])))
            if (DrawDiff.Align(client, port) is int k && k > 0)
            {
                start = k;
                Console.WriteLine($"draws: the client's first {k} draws (records 0..{client[k].Record - 1}) have no port counterpart, skipped " +
                    $"(--no-align to keep them): {DrawDiff.Callers(trace.Records, 0, client[k].Record)}");
            }
        var cmp = DrawDiff.Compare(client, port, start);
        string Stage(int portIndex)
        {
            // The port draw's index in the whole log ('r' left out when not compared): the last stage boundary at or before it.
            int at = portAt[portIndex];
            var s = stages.LastOrDefault(s => s.At <= at);
            return s.Name ?? "(before the first stage)";
        }
        Console.WriteLine($"draws: {cmp.Same} of {client.Count - start} client draws match from client draw {start} (port made {port.Count})");
        if (cmp.FirstKindOnly is int ko)
            Console.WriteLine($"  first kind-only difference (same values) at client draw {start + ko}: client {client[start + ko]}, port {port[ko].Kind}" +
                $" from {port[ko].Where}");
        if (cmp.Client is { } c || cmp.Port is not null)
        {
            int ci = start + cmp.Same, pi = cmp.Same;
            Console.WriteLine($"FIRST DIVERGENCE at client draw {ci}" + (cmp.Client is { } cc ? $" (record {cc.Record}): client {cc}" : ": the client made no more draws"));
            Console.WriteLine(cmp.Port is { } pp ? $"  port draw {pi}: {Text(pp)}, stage {Stage(pi)}" : "  the port made no more draws" + (stop is null ? "" : $" (it stopped: {stop})"));
            for (int i = -around; i <= around; i++)
            {
                if (i == 0) continue;
                string cs = ci + i >= 0 && ci + i < client.Count ? client[ci + i].ToString() : "-";
                string ps = pi + i >= 0 && pi + i < port.Count ? Text(port[pi + i]) : "-";
                Console.WriteLine($"  {i,3}: client {cs,-52} port {ps}");
            }
        }
        else Console.WriteLine("draws: every draw matches");
        // The rest as a diff: each block where they differ, resynced on the next run of matching draws.
        if (blocksMost > 0 && (cmp.Client is not null || cmp.Port is not null))
        {
            var blocks = DrawDiff.Blocks(client, port, start, 0, most: blocksMost);
            for (int b = 0; b < blocks.Count; b++)
            {
                var bl = blocks[b];
                int nextC = b + 1 < blocks.Count ? blocks[b + 1].ClientAt : client.Count;
                int runAfter = bl.Unresolved ? 0 : nextC - (bl.ClientAt + bl.ClientCount);
                string cs = bl.ClientCount == 0 ? "nothing" : $"client draws {bl.ClientAt}..{bl.ClientAt + bl.ClientCount - 1} ({DrawDiff.Callers(client, bl.ClientAt, bl.ClientAt + bl.ClientCount, 4)})";
                string ps = bl.PortCount == 0 ? "nothing" : $"port draws {bl.PortAt}..{bl.PortAt + bl.PortCount - 1} ({PortCallers(port, bl.PortAt, bl.PortAt + bl.PortCount)}; stage {Stage(bl.PortAt)})";
                Console.WriteLine($"  block {b}{(bl.Unresolved ? " (no resync)" : "")}: {cs} | {ps}" + (bl.Unresolved ? "" : $"; then {runAfter} match"));
            }
        }

        // 2. Graph snapshots, by stage name and occurrence; the "draws so far" on both sides as compared-draw indices.
        var seen = new Dictionary<string, int>();
        foreach (var g in trace.Graphs)
        {
            int k = seen[g.Stage] = seen.GetValueOrDefault(g.Stage, -1) + 1;
            int cDraw = DrawDiff.DrawsBefore(trace.Records, g.Records, raw) - start;
            var m = stages.Where(s => s.Name == g.Stage).Skip(k).FirstOrDefault();
            if (m.Name is null) { Console.WriteLine($"graph {g.Stage}#{k} (client draw {cDraw}): {g.Nodes.Count} nodes, {g.Edges.Count} edges; not reached by the port"); continue; }
            int pDraw = log.Take(m.At).Count(d => TraceDraw.IsDraw(d.Kind, raw));
            var nd = Diffs(g.Nodes, m.Nodes);
            var ed = Diffs(g.Edges, m.Edges);
            Console.WriteLine($"graph {g.Stage}#{k}: client {g.Nodes.Count} nodes / {g.Edges.Count} edges at draw {cDraw}, port {m.Nodes.Count} / {m.Edges.Count} at {pDraw}" +
                (nd.Count == 0 && ed.Count == 0 ? ", same" : $", {nd.Count} nodes and {ed.Count} edges differ"));
            foreach (int i in nd.Take(all ? int.MaxValue : 4)) Console.WriteLine($"  node {i}: client {At(g.Nodes, i)}\n           port   {At(m.Nodes, i)}");
            foreach (int i in ed.Take(all ? int.MaxValue : 4)) Console.WriteLine($"  edge {i}: client {At(g.Edges, i)}\n           port   {At(m.Edges, i)}");
        }

        // 3. Tiles and the tile hash.
        if (result is not null)
        {
            var grid = result.Grid;
            if (grid.Width != trace.W || grid.Height != trace.H) Console.WriteLine($"tiles: port grid {grid.Width}x{grid.Height}, client {trace.W}x{trace.H}");
            int diffs = 0;
            foreach (var t in trace.Tiles)
            {
                var m = t.X < grid.Width && t.Y < grid.Height ? grid[t.X, t.Y] : null;
                bool same = m is { } me && me.Tile.Path.Equals(t.Tile, StringComparison.OrdinalIgnoreCase) && me.Orientation == t.Orientation &&
                    me.OffsetX == t.OffsetX && me.OffsetY == t.OffsetY && me.HeightOffset == t.Height;
                if (same) continue;
                if (diffs++ < (all ? int.MaxValue : 12))
                    Console.WriteLine($"  tile ({t.X}, {t.Y}): client {Path.GetFileName(t.Tile)} o{t.Orientation} h{t.Height} +({t.OffsetX},{t.OffsetY}), port " +
                        (m is { } p ? $"{Path.GetFileName(p.Tile.Path)} o{p.Orientation} h{p.HeightOffset} +({p.OffsetX},{p.OffsetY})" : "empty"));
            }
            int portTiles = 0;
            for (int y = 0; y < grid.Height; y++) for (int x = 0; x < grid.Width; x++) if (grid[x, y] is not null) portTiles++;
            Console.WriteLine($"tiles: {diffs} of {trace.Tiles.Count} client entries differ (port has {portTiles})");
            uint hash = grid.Hash();
            Console.WriteLine($"tile hash: port {hash}, client {trace.TileHash?.ToString() ?? "-"}" + (trace.TileHash == hash ? " (same)" : trace.TileHash is null ? "" : " (DIFFERENT)"));
        }

        // 4. Doodads, in creation order and as a set.
        string dPath = stem + ".doodads.json";
        if (placed is not null && File.Exists(dPath))
        {
            var theirs = ReadDoodads(File.ReadAllText(dPath));
            CompareDoodads(theirs, placed, all);
        }

        // 5. The walk grid against the capture (PoE2 walks on cells >= 1).
        string bin = Path.Combine(Poe2.CapturesDir, $"{areaId}_seed{seed}.bin");
        if (walk is not null && File.Exists(bin))
        {
            var theirs = File.ReadAllBytes(bin);
            if (theirs.Length != walk.Walk.Length) Console.WriteLine($"walk: capture {theirs.Length} cells, port {walk.Walk.Length}");
            else
            {
                int w = result!.Grid.Width * 23, diff = 0;
                var first = new List<string>();
                for (int i = 0; i < theirs.Length; i++)
                    if (theirs[i] != walk.Walk[i] && diff++ < 8) first.Add($"({i % w}, {i / w}) client {theirs[i]} port {walk.Walk[i]}");
                Console.WriteLine($"walk: {diff} of {theirs.Length} cells differ" + (first.Count > 0 ? ": " + string.Join("; ", first) : ""));
            }
        }
        return 0;
    }

    static string PortCallers(List<Poe2Draw> port, int from, int to, int most = 3)
    {
        var groups = port.Skip(from).Take(to - from).GroupBy(d => (d.Kind, d.Where?.Split(" < ")[0])).ToList();
        return string.Join(", ", groups.Take(most).Select(g => $"{g.Key.Item2} {g.Key.Kind}x{g.Count()}")) + (groups.Count > most ? ", ..." : "");
    }

    static string Text(Poe2Draw d) =>
        (d.Kind is 'g' or 'i' ? $"{d.Kind}(n={d.Arg}, lo={(int)d.Lo}) = {(int)(d.Lo + d.Result)}" : $"{d.Kind}({d.Arg}) = {d.Result}") + $" from {d.Where}";

    static List<int> Diffs(List<string> a, List<string> b) => Enumerable.Range(0, Math.Max(a.Count, b.Count)).Where(i => At(a, i) != At(b, i)).ToList();

    static string At(List<string> l, int i) => i < l.Count ? l[i] : "(none)";

    /// <summary>A trace's doodads (<c>{"models": [...], "doodads": [[model index, x, y, angle], ...]}</c>).</summary>
    public static List<(string Model, int X, int Y, float Angle)> ReadDoodads(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var models = doc.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetString() ?? "").ToList();
        return doc.RootElement.GetProperty("doodads").EnumerateArray()
            .Select(d => (models[d[0].GetInt32()], d[1].GetInt32(), d[2].GetInt32(), d[3].GetSingle())).ToList();
    }

    /// <summary>An angle in [0, 2π).</summary>
    public static float Norm(float a)
    {
        float t = MathF.PI * 2;
        a %= t;
        return a < 0 ? a + t : a;
    }

    /// <summary>The same model: a "model.fmt;object.ao" pair names its .ao (either side may write the pair).</summary>
    public static bool SameModel(string a, string b) =>
        a.Equals(b, StringComparison.OrdinalIgnoreCase) || a[(a.LastIndexOf(';') + 1)..].Equals(b[(b.LastIndexOf(';') + 1)..], StringComparison.OrdinalIgnoreCase);

    static bool SameAngle(float a, float b)
    {
        float d = MathF.Abs(Norm(a) - Norm(b));
        return d < 2e-3f || MathF.PI * 2 - d < 2e-3f;
    }

    static void CompareDoodads(List<(string Model, int X, int Y, float Angle)> theirs, List<PlacedDoodad> mine, bool all)
    {
        int first = -1;
        for (int i = 0; i < Math.Max(theirs.Count, mine.Count); i++)
        {
            bool same = i < theirs.Count && i < mine.Count && SameModel(theirs[i].Model, mine[i].Model) &&
                theirs[i].X == mine[i].X && theirs[i].Y == mine[i].Y && SameAngle(theirs[i].Angle, mine[i].Angle);
            if (!same) { first = i; break; }
        }
        // As a set: (model, x, y), then the angle.
        var left = mine.Select((d, i) => (d, i)).ToList();
        int exact = 0, angleOff = 0;
        var missing = new List<string>();
        var angles = new List<string>();
        foreach (var t in theirs)
        {
            int j = left.FindIndex(p => SameModel(p.d.Model, t.Model) && p.d.X == t.X && p.d.Y == t.Y);
            if (j < 0) { missing.Add($"{Path.GetFileName(t.Model)} ({t.X}, {t.Y}) {t.Angle:0.####}"); continue; }
            if (SameAngle(left[j].d.Angle, t.Angle)) exact++;
            else { angleOff++; angles.Add($"{Path.GetFileName(t.Model)} ({t.X}, {t.Y}) client {t.Angle:0.####} port {Norm(left[j].d.Angle):0.####}"); }
            left.RemoveAt(j);
        }
        Console.WriteLine($"doodads: client {theirs.Count}, port {mine.Count}; {exact} same (model, cell, angle), {angleOff} other angle, " +
            $"{missing.Count} client-only, {left.Count} port-only" + (first < 0 ? "; same order" : $"; in order the first difference is #{first}"));
        if (first >= 0)
            Console.WriteLine($"  #{first}: client " + (first < theirs.Count ? $"{Path.GetFileName(theirs[first].Model)} ({theirs[first].X}, {theirs[first].Y}) {theirs[first].Angle:0.####}" : "-") +
                ", port " + (first < mine.Count ? $"{Path.GetFileName(mine[first].Model)} ({mine[first].X}, {mine[first].Y}) {Norm(mine[first].Angle):0.####}" : "-"));
        int most = all ? int.MaxValue : 8;
        foreach (var s in angles.Take(most)) Console.WriteLine("  angle: " + s);
        foreach (var s in missing.Take(most)) Console.WriteLine("  client only: " + s);
        foreach (var (d, _) in left.Take(most)) Console.WriteLine($"  port only: {Path.GetFileName(d.Model)} ({d.X}, {d.Y}) {Norm(d.Angle):0.####}");
    }

    /// <summary>The port's caller of a draw: the first two frames outside <see cref="LevelRandom"/> ("Type.Method:line").</summary>
    static string? PortCaller()
    {
        var frames = new StackTrace(2, true).GetFrames();
        var names = new List<string>();
        foreach (var f in frames)
        {
            var m = f.GetMethod();
            var t = m?.DeclaringType;
            if (m is null || t is null || t == typeof(LevelRandom)) continue;
            while (t.DeclaringType is { } outer && t.Name.StartsWith('<')) t = outer;
            string name = m.Name;
            if (name.StartsWith('<') && name.IndexOf('>') is int gt and > 1) name = name[1..gt] + "λ";
            int line = f.GetFileLineNumber();
            names.Add($"{t.Name}.{name}" + (line > 0 ? $":{line}" : ""));
            if (names.Count == 2) break;
        }
        return names.Count == 0 ? null : string.Join(" < ", names);
    }
}
