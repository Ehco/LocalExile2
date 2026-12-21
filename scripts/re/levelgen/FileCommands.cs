using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace LevelGenTool;

/// <summary>Inspect the terrain files and topology graphs in the selected PoE2 Steam bundles.</summary>
static class FileCommands
{
    public static int Run(string[] args)
    {
        try
        {
            if (args[0] == "files")
            {
                bool list = args[^1] == "--list";
                int count = args.Length - (list ? 1 : 0);
                int level = 1;
                if (count is < 2 or > 3 || (count == 3 && (!int.TryParse(args[2], out level) || level < 1)))
                    return Usage("files <area> [level] [--list]");
                Files(args[1], level, list);
            }
            else
            {
                int index = 0;
                if (args.Length is < 2 or > 3 || (args.Length == 3 &&
                    (!int.TryParse(args[2], out index) || index < 0 || args[1].Contains('/'))))
                    return Usage("graph <area> [topology index] | graph <.tgr/.dgr path>");
                Graph(args[1], index);
            }
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }

        static int Usage(string command)
        {
            Console.Error.WriteLine($"usage: levelgen {command}");
            return 2;
        }
    }

    static void Files(string areaId, int level, bool list)
    {
        var area = Poe2Data.LoadArea(Poe2.Open().Read, areaId, level);
        Console.WriteLine($"{areaId}: town {area.IsTown}, hash16 {area.Hash16}, area type {area.AreaType}, {area.Topologies.Count} topologies");
        foreach (var t in area.Topologies)
            Console.WriteLine($"  topology {t.Graph} variant {t.Variant} orientations [{string.Join(", ", t.Orientations)}]");
        var entries = TerrainFileCensus.Run(Poe2.Files(), area.Topologies.Select(t => t.Graph));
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

    static void Graph(string path, int index)
    {
        if (!path.Contains('/'))
        {
            var area = Poe2Data.LoadArea(Poe2.Open().Read, path, 1);
            if (index >= area.Topologies.Count)
                throw new ArgumentException($"{path} has {area.Topologies.Count} topologies. Index {index} is out of range.");
            path = area.Topologies[index].Graph;
        }
        var text = Poe2.Files().Text(path) ?? throw new FileNotFoundException(path);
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
        if (Poe2.Files().Text(masterPath) is { } master)
        {
            Console.WriteLine($"  master {masterPath}:");
            foreach (var (key, value) in TerrainText.KeyValues(master)) Console.WriteLine($"    {key} = {value}");
        }
    }
}
