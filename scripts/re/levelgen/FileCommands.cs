using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace LevelGenTool;

/// <summary>`files` and `graph`: what an area's generation reads and how the port parses it. Both work on PoE1
/// (Client/Content.ggpk) and, with LEVELGEN_POE2=1, on PoE2's Steam bundles.</summary>
static class FileCommands
{
    /// <summary>files &lt;area&gt; [level] [--list]: every file the area's topologies can pull in
    /// (<see cref="TerrainFileCensus"/>), per kind with the format versions met; files that fail to parse or are
    /// missing are always listed, --list lists all.</summary>
    public static void Files(string[] args)
    {
        string areaId = args[1];
        int level = args.Length > 2 && int.TryParse(args[2], out int l) ? l : 1;
        bool list = args.Contains("--list");
        var area = Shared.Area(areaId, level);
        Console.WriteLine($"{areaId}: town {area.IsTown}, hash16 {area.Hash16}, area type {area.AreaType}, {area.Topologies.Count} topologies");
        foreach (var t in area.Topologies)
            Console.WriteLine($"  topology {t.Graph} variant {t.Variant} orientations [{string.Join(", ", t.Orientations)}]");
        var entries = TerrainFileCensus.Run(Shared.Files(), area.Topologies.Select(t => t.Graph));
        foreach (var g in entries.GroupBy(e => e.Kind))
        {
            var versions = g.Where(e => e.Version is not null).GroupBy(e => e.Version!).OrderBy(v => v.Key)
                .Select(v => $"v{v.Key} × {v.Count()}");
            Console.WriteLine($"{g.Key,-5} {g.Count(),5} files, {g.Count(e => e.Error is not null)} fail, {g.Count(e => e.Missing)} missing" +
                (versions.Any() ? "; " + string.Join(", ", versions) : ""));
        }
        foreach (var e in entries)
            if (list || e.Error is not null || e.Missing)
                Console.WriteLine($"  {(e.Missing ? "MISSING" : e.Error is not null ? "FAIL" : "ok"),-7} {e.Path}" +
                    (e.Version is not null ? $" (v{e.Version})" : "") + (e.Error is not null ? $": {e.Error}" : ""));
    }

    /// <summary>graph &lt;.tgr / .dgr path | area [topology index]&gt;: the graph as <see cref="TileGraph.Parse"/> reads it
    /// (header, nodes, edges), and its master's keys.</summary>
    public static void Graph(string[] args)
    {
        string path = args[1];
        if (!path.Contains('/'))
        {
            var area = Shared.Area(path, 1);
            int i = args.Length > 2 && int.TryParse(args[2], out int k) ? k : 0;
            path = area.Topologies[i].Graph;
        }
        var text = Shared.Files().Text(path) ?? throw new FileNotFoundException(path);
        var g = TileGraph.Parse(text);
        Console.WriteLine($"{path}");
        Console.WriteLine($"  version {g.Version}, size {g.Width} x {g.Height} tiles ({g.CellWidth} x {g.CellHeight} cells), dungeon {g.IsDungeon}");
        Console.WriteLine($"  master {g.MasterFile}");
        Console.WriteLine($"  grounds top '{g.TopGround}' default '{g.DefaultGround}' bottom '{g.BottomGround}'");
        for (int n = 0; n < g.Nodes.Count; n++)
        {
            var node = g.Nodes[n];
            var slots = node.Slots.Where(s => s is not null).Select(s => g.Edges.IndexOf(s!));
            Console.WriteLine($"  node {n,2} ({node.X}, {node.Y}) tag '{node.Tag}' orientation {node.Orientation} exist {node.Exist} height {node.Height} " +
                $"priority {node.Priority} deletion {node.Deletion} lockOrientation {node.LockOrientation} offset ({node.OffsetX1}, {node.OffsetY1})-({node.OffsetX2}, {node.OffsetY2}) " +
                $"lock {(node.LockX ? "x" : "")}{(node.LockY ? "y" : "")} edges [{string.Join(", ", slots)}] [{string.Join(", ", node.Descriptions.Select(d => $"\"{d}\""))}]");
        }
        for (int e = 0; e < g.Edges.Count; e++)
        {
            var edge = g.Edges[e];
            Console.WriteLine($"  edge {e,2} {g.Nodes.IndexOf(edge.A)} -> {g.Nodes.IndexOf(edge.B)} points [{string.Join(" ", edge.Points.Select(p => $"({p.X}, {p.Y})"))}] " +
                $"exist {edge.Exist} chirality {edge.Chirality} priority {edge.Priority} width {edge.MinWidth}..{edge.MaxWidth} {edge.Type}");
        }
        string masterPath = TerrainText.Resolve(path, g.MasterFile);
        if (Shared.Files().Text(masterPath) is { } master)
        {
            Console.WriteLine($"  master {masterPath}:");
            foreach (var (key, value) in TerrainText.KeyValues(master)) Console.WriteLine($"    {key} = {value}");
        }
    }
}
