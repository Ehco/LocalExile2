using System.Text.Json;
using GameServer.Data.Terrain.Generation;

namespace LevelGenTool;

/// <summary>One record of a PoE2 generation trace's <c>draws</c> (scripts/walkmaps/poe2-gentrace.js): its index among all
/// the records (<see cref="Record"/>, what a graph snapshot's "draws so far" counts), kind, caller VA and values.
/// 'n' Next, 'u' Uniform, 'r' raw and 'l' LcgBelow are <c>[kind, caller, argument, result]</c>; 'g' Range and 'i'
/// IntRange are <c>[kind, caller, n, result − lo, lo]</c> (n = hi − lo + 1, 0 = all 2^32); 'L' is
/// <c>[L, caller of the next record, LCG before, LCG after]</c>, the LCG state moved by inlined code (no draw).</summary>
public readonly record struct TraceDraw(int Record, char Kind, string Caller, uint Arg, uint Result, uint Lo = 0)
{
    /// <summary>'u', 'g' and 'i' are one family: the same <c>_Rng_from_urng</c> over n values; the port often cannot know
    /// which wrapper the client called.</summary>
    public static char Family(char kind) => kind is 'u' or 'g' or 'i' ? 'U' : kind;

    /// <summary>A record that is a draw to compare: not 'L', and 'r' only when asked.</summary>
    public static bool IsDraw(char kind, bool raw) => kind is 'n' or 'u' or 'g' or 'i' or 'l' || raw && kind == 'r';

    public override string ToString() =>
        (Kind is 'g' or 'i' ? $"{Kind}(n={Arg}, lo={(int)Lo}) = {(int)(Lo + Result)}" : $"{Kind}({Arg}) = {Result}") + $" from {Caller}";
}

/// <summary>A graph snapshot of the trace (<c>graphs</c>: <c>[stage, records so far, nodes, edges]</c>), nodes and edges
/// as text (<see cref="Poe2Trace.NodeText(JsonElement)"/>).</summary>
public sealed record TraceGraph(string Stage, int Records, List<string> Nodes, List<string> Edges);

/// <summary>A tile grid entry of the trace (<c>tiles</c>: <c>[x, y, .tdt, height, orientation, offset x, offset y]</c>,
/// the PoE1 trace's order; the offsets count from the tile's origin).</summary>
public readonly record struct TraceTile(int X, int Y, string Tile, int Height, int Orientation, int OffsetX, int OffsetY);

/// <summary>A PoE2 generation trace (<c>&lt;area&gt;_seed&lt;seed&gt;.gen.json</c>, levelgen2/C-trace-tooling.md): what
/// <c>lg.ps1 poe2 diff</c> compares the port with.</summary>
public sealed class Poe2Trace
{
    public string Area { get; init; } = "";
    public uint Seed { get; init; }
    public uint FinalSeed { get; init; }
    public uint? TileHash { get; init; }
    public int Level { get; init; }
    public int W { get; init; }
    public int H { get; init; }
    public List<TraceDraw> Records { get; init; } = [];
    public List<TraceGraph> Graphs { get; init; } = [];
    public List<TraceTile> Tiles { get; init; } = [];
    public int Dropped { get; init; }

    static uint U(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => e.TryGetUInt32(out uint u) ? u : unchecked((uint)e.GetInt64()),
        JsonValueKind.String => uint.TryParse(e.GetString(), out uint s) ? s : unchecked((uint)long.Parse(e.GetString()!)),
        _ => 0,
    };

    static int I(JsonElement o, string name, int fallback = 0) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : fallback;

    public static Poe2Trace Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return Parse(doc.RootElement);
    }

    public static Poe2Trace Parse(JsonElement t)
    {
        var records = new List<TraceDraw>();
        if (t.TryGetProperty("draws", out var draws))
            foreach (var d in draws.EnumerateArray())
            {
                char kind = d[0].GetString() is { Length: > 0 } k ? k[0] : '?';
                string caller = d.GetArrayLength() > 1 && d[1].ValueKind == JsonValueKind.String ? d[1].GetString()! : "";
                uint arg = d.GetArrayLength() > 2 ? U(d[2]) : 0, result = d.GetArrayLength() > 3 ? U(d[3]) : 0;
                uint lo = kind is 'g' or 'i' && d.GetArrayLength() > 4 ? U(d[4]) : 0;
                records.Add(new TraceDraw(records.Count, kind, caller, arg, result, lo));
            }
        var graphs = new List<TraceGraph>();
        if (t.TryGetProperty("graphs", out var gs) && gs.ValueKind == JsonValueKind.Array)
            foreach (var g in gs.EnumerateArray())
                graphs.Add(new TraceGraph(g[0].GetString()!, g[1].GetInt32(),
                    g[2].EnumerateArray().Select(NodeText).ToList(), g[3].EnumerateArray().Select(EdgeText).ToList()));
        var tiles = new List<TraceTile>();
        if (t.TryGetProperty("tiles", out var ts) && ts.ValueKind == JsonValueKind.Array)
            foreach (var e in ts.EnumerateArray())
                tiles.Add(new TraceTile(e[0].GetInt32(), e[1].GetInt32(), e[2].GetString() ?? "", e[3].GetInt32(), e[4].GetInt32(),
                    e[5].GetInt32(), e[6].GetInt32()));
        return new Poe2Trace
        {
            Area = t.TryGetProperty("area", out var a) ? a.GetString() ?? "" : "",
            Seed = t.TryGetProperty("seed", out var s) ? U(s) : 0,
            FinalSeed = t.TryGetProperty("finalSeed", out var f) ? U(f) : 0,
            TileHash = t.TryGetProperty("tileHash", out var h) && h.ValueKind == JsonValueKind.Number ? U(h) : null,
            Level = I(t, "level", 1), W = I(t, "w"), H = I(t, "h"), Dropped = I(t, "dropped"),
            Records = records, Graphs = graphs, Tiles = tiles,
        };
    }

    /// <summary>The draws to compare, in order: every record but 'L' (and 'r' unless <paramref name="raw"/>).</summary>
    public List<TraceDraw> Draws(bool raw = false) => Records.Where(d => TraceDraw.IsDraw(d.Kind, raw)).ToList();

    /// <summary>A trace node <c>[x, y, tag, height, slots, placed]</c> as text (the port's side: <see cref="NodeText(TileGraph, GraphNode)"/>).</summary>
    public static string NodeText(JsonElement n) =>
        $"({n[0]}, {n[1]}) '{n[2].GetString()}' h{n[3]} slots [{string.Join(",", n[4].EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Null ? "-" : x.ToString()))}] placed {n[5]}";

    public static string EdgeText(JsonElement e)
    {
        string List(int i) => e.GetArrayLength() > i && e[i].ValueKind == JsonValueKind.Array ? string.Join(",", e[i].EnumerateArray()) : "";
        string pts = e.GetArrayLength() > 3 && e[3].ValueKind == JsonValueKind.Array
            ? string.Join(" ", e[3].EnumerateArray().Select(p => $"({p[0]}, {p[1]})")) : "";
        string type = e.GetArrayLength() > 2 && e[2].ValueKind == JsonValueKind.String ? Path.GetFileNameWithoutExtension(e[2].GetString()!) : "?";
        return $"{e[0]}->{e[1]} {type} pts [{pts}] flags [{List(4)}] v [{List(5)}] off [{List(6)}] w [{List(7)}]";
    }

    public static string NodeText(TileGraph g, GraphNode n) =>
        $"({n.X}, {n.Y}) '{n.Tag}' h{n.Height} slots [{string.Join(",", n.Slots.Select(e => e is null ? "-" : g.Edges.IndexOf(e).ToString()))}] placed {(n.Placed ? 1 : 0)}";

    public static string EdgeText(TileGraph g, GraphEdge e) =>
        $"{g.Nodes.IndexOf(e.A)}->{g.Nodes.IndexOf(e.B)} {Path.GetFileNameWithoutExtension(e.Type)} pts [{string.Join(" ", e.Points.Select(p => $"({p.X}, {p.Y})"))}] " +
        $"flags [{(e.VirtualEndSet[0] ? 1 : 0)},{(e.VirtualEndSet[1] ? 1 : 0)},{(e.Flag4a ? 1 : 0)},{(e.Split ? 1 : 0)}] " +
        $"v [{e.VirtualEnd1[0].X},{e.VirtualEnd1[0].Y},{e.VirtualEnd2[0].X},{e.VirtualEnd2[0].Y},{e.VirtualEnd1[1].X},{e.VirtualEnd1[1].Y},{e.VirtualEnd2[1].X},{e.VirtualEnd2[1].Y}] " +
        $"off [{e.StartOffset.X},{e.StartOffset.Y},{e.EndOffset.X},{e.EndOffset.Y}] w [{e.MinWidth},{e.MaxWidth}]";
}

/// <summary>The client's draws against the port's (<see cref="LevelRandom.Poe2Log"/>), one by one.</summary>
public static class DrawDiff
{
    /// <summary>The same draw: the same family (<see cref="TraceDraw.Family"/>), argument and result, and the same lo when
    /// both sides know it ('g' / 'i'; the port's 'i' is IntRange over [0, n − 1]).</summary>
    public static bool Same(TraceDraw c, Poe2Draw p)
    {
        if (TraceDraw.Family(c.Kind) != TraceDraw.Family(p.Kind) || c.Arg != p.Arg || c.Result != p.Result) return false;
        bool cLo = c.Kind is 'g' or 'i', pLo = p.Kind is 'g' or 'i';
        return !(cLo && pLo) || c.Lo == p.Lo;
    }

    public sealed record Result(int ClientStart, int PortStart, int Same, TraceDraw? Client, Poe2Draw? Port, int? FirstKindOnly);

    /// <summary>Compares from <paramref name="clientStart"/> / <paramref name="portStart"/> until the first difference.
    /// <see cref="Result.Same"/> counts the matching draws; <see cref="Result.Client"/> / <see cref="Result.Port"/> are the
    /// draws at the difference (null past the end); <see cref="Result.FirstKindOnly"/> the first matching pair whose kinds
    /// differ within the family (e.g. client 'g', port 'i'), an offset from the starts.</summary>
    public static Result Compare(IReadOnlyList<TraceDraw> client, IReadOnlyList<Poe2Draw> port, int clientStart = 0, int portStart = 0)
    {
        int same = 0;
        int? kindOnly = null;
        while (clientStart + same < client.Count && portStart + same < port.Count && Same(client[clientStart + same], port[portStart + same]))
        {
            if (kindOnly is null && client[clientStart + same].Kind != port[portStart + same].Kind) kindOnly = same;
            same++;
        }
        int ci = clientStart + same, pi = portStart + same;
        return new Result(clientStart, portStart, same, ci < client.Count ? client[ci] : null, pi < port.Count ? port[pi] : null, kindOnly);
    }

    /// <summary>Where the port's draws start in the client's, for draws the client makes before the port's first (the
    /// PoE2 world-map pre-pass, a reseed): among the client offsets (up to <paramref name="limit"/>) whose draw is the
    /// port's first, the one from which the most port draws match in a row (the earliest on a tie); null when no client
    /// draw is the port's first.</summary>
    public static int? Align(IReadOnlyList<TraceDraw> client, IReadOnlyList<Poe2Draw> port, int limit = 100_000)
    {
        if (port.Count == 0) return null;
        int? best = null;
        int bestRun = 0;
        for (int k = 0; k < Math.Min(limit, client.Count); k++)
        {
            if (!Same(client[k], port[0])) continue;
            int run = 1;
            while (k + run < client.Count && run < port.Count && Same(client[k + run], port[run])) run++;
            if (run > bestRun) (best, bestRun) = (k, run);
        }
        return best;
    }

    /// <summary>One difference block of <see cref="Blocks"/>: client draws [ClientAt, ClientAt + ClientCount) stand where the
    /// port has [PortAt, PortAt + PortCount); a count of 0 is a draw only the other side makes. Unresolved: no resync was
    /// found within the search window, the rest differs.</summary>
    public readonly record struct Block(int ClientAt, int ClientCount, int PortAt, int PortCount, bool Unresolved = false);

    /// <summary>The draws as a diff: from the starts, every block where they differ, each followed by the next run of at
    /// least <paramref name="run"/> matching draws (the resync with the fewest skipped draws, client plus port, up to
    /// <paramref name="window"/> on each side). Stops after <paramref name="most"/> blocks.</summary>
    public static List<Block> Blocks(IReadOnlyList<TraceDraw> client, IReadOnlyList<Poe2Draw> port, int clientStart = 0, int portStart = 0,
        int window = 64, int run = 4, int most = 20)
    {
        var blocks = new List<Block>();
        int ci = clientStart, pi = portStart;
        while (blocks.Count < most)
        {
            while (ci < client.Count && pi < port.Count && Same(client[ci], port[pi])) { ci++; pi++; }
            if (ci >= client.Count && pi >= port.Count) break;
            if (ci >= client.Count || pi >= port.Count)
            {
                blocks.Add(new Block(ci, client.Count - ci, pi, port.Count - pi));
                break;
            }
            (int A, int B)? best = null;
            for (int total = 1; total <= 2 * window && best is null; total++)
                for (int a = Math.Max(0, total - window); a <= Math.Min(total, window); a++)
                {
                    int b = total - a;
                    int k = 0;
                    while (k < run && ci + a + k < client.Count && pi + b + k < port.Count && Same(client[ci + a + k], port[pi + b + k])) k++;
                    // A match up to both ends counts too.
                    if (k == run || (k > 0 && (ci + a + k == client.Count || pi + b + k == port.Count))) { best = (a, b); break; }
                }
            if (best is not { } s)
            {
                blocks.Add(new Block(ci, client.Count - ci, pi, port.Count - pi, Unresolved: true));
                break;
            }
            blocks.Add(new Block(ci, s.A, pi, s.B));
            ci += s.A;
            pi += s.B;
        }
        return blocks;
    }

    /// <summary>The client records' callers in [from, to), with counts, in first-seen order ("0x141ffd890 n×24, …").</summary>
    public static string Callers(IReadOnlyList<TraceDraw> client, int from, int to, int most = 8)
    {
        var order = new List<(string Caller, char Kind)>();
        var counts = new Dictionary<(string, char), int>();
        for (int i = Math.Max(0, from); i < Math.Min(to, client.Count); i++)
        {
            var key = (client[i].Caller, client[i].Kind);
            if (!counts.ContainsKey(key)) order.Add(key);
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        return string.Join(", ", order.Take(most).Select(k => $"{k.Caller} {k.Kind}x{counts[k]}")) + (order.Count > most ? ", …" : "");
    }

    /// <summary>The number of draws among the first <paramref name="records"/> records (a graph snapshot's "draws so far"
    /// counts every record, 'L' included).</summary>
    public static int DrawsBefore(IReadOnlyList<TraceDraw> records, int count, bool raw = false) =>
        records.Take(count).Count(d => TraceDraw.IsDraw(d.Kind, raw));
}
