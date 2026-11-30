using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace GameServer.Data.Terrain.Generation;

/// <summary>One file the census reached: its kind (extension), the format version it declares (a text file's
/// "version N" line, a binary .tdt's u32 header), null when it parsed, else the parser's error.</summary>
public sealed record CensusEntry(string Path, string Kind, string? Version, string? Error, bool Missing);

/// <summary>Every terrain file a set of graphs (an area's topologies) can pull into its generation, each read through
/// the port's own parsers (<see cref="TerrainCache"/>, <see cref="TileGraph"/>, <see cref="DungeonRoomSet"/>,
/// <see cref="Overlays"/>, <see cref="DoodadTable"/>, the .ecf reader), so a game build whose formats differ shows
/// which files the port cannot read. It goes over whole tile sets, room sets and fill lists, not only what one seed
/// picks. Files the generator does not read (Critters, ChestData, MaterialsList, …) are listed as present, not
/// parsed.</summary>
public static class TerrainFileCensus
{
    static readonly Regex VersionLine = new(@"^\s*version\s+(\d+)", RegexOptions.IgnoreCase);

    public static List<CensusEntry> Run(TerrainCache files, IEnumerable<string> graphs)
    {
        var seen = new Dictionary<string, CensusEntry>(StringComparer.OrdinalIgnoreCase);
        var todo = new Queue<(string Path, string Kind)>();
        void Want(string? path, string kind)
        {
            if (string.IsNullOrEmpty(path) || seen.ContainsKey(path) || todo.Any(t => t.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
            todo.Enqueue((path, kind));
        }
        foreach (var g in graphs) Want(g, "graph");
        while (todo.Count > 0)
        {
            var (path, kind) = todo.Dequeue();
            if (seen.ContainsKey(path)) continue;
            var raw = files.Raw(path);
            string ext = System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            if (raw is null) { seen[path] = new(path, ext, null, null, true); continue; }
            string? version = ext == "tdt" && raw.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(raw).ToString()
                : TextVersion(raw);
            string? error = null;
            try { Visit(files, path, ext, kind, Want); }
            catch (Exception e) { error = $"{e.GetType().Name}: {e.Message}"; }
            seen[path] = new(path, ext, version, error, false);
        }
        return [.. seen.Values.OrderBy(e => e.Kind, StringComparer.Ordinal).ThenBy(e => e.Path, StringComparer.OrdinalIgnoreCase)];
    }

    static string? TextVersion(byte[] raw)
    {
        try
        {
            var first = TerrainText.Lines(TerrainText.Decode(raw)).FirstOrDefault(l => l.Trim().Length > 0);
            return first is not null && VersionLine.Match(first) is { Success: true } m ? m.Groups[1].Value : null;
        }
        catch { return null; }
    }

    static void Visit(TerrainCache files, string path, string ext, string kind, Action<string?, string> want)
    {
        switch (ext)
        {
            case "tgr":
            case "dgr":
            {
                var g = TileGraph.Parse(files.Text(path)!);
                if (g.MasterFile.Length > 0) want(TerrainText.Resolve(path, g.MasterFile), "master");
                foreach (var gr in new[] { g.TopGround, g.DefaultGround, g.BottomGround })
                    if (gr.Length > 0) want(TerrainText.Resolve(path, gr), "ground");
                foreach (var e in g.Edges) want(e.Type, "edge");
                foreach (var e in g.Edges) if (e.Dungeon is { } d) { want(d.ExtraDoorType, "edge"); if (d.BranchType.Length > 0) want(d.BranchType, "edge"); }
                break;
            }
            case "tsi":
            {
                var master = TerrainText.KeyValues(files.Text(path)!);
                string R(string v) => TerrainText.Resolve(path, v);
                foreach (var (key, value) in master)
                {
                    if (value.Length == 0 || !value.Contains('.')) continue;
                    switch (key)
                    {
                        case "TileSet": want(R(value), "tileset"); break;
                        case "RoomSet": want(R(value), "roomset"); break;
                        case "FillTiles": want(R(value), "fill"); break;
                        case "Overlays": want(R(value), "overlays"); break;
                        case "Doodads": want(R(value), "doodads"); break;
                        case "EdgeCombination": want(R(value), "edgecombination"); break;
                        case "FileGroups": want(R(value), "filegroups"); break;
                        case "OuterGroundType": want(R(value), "ground"); break;
                        default: want(R(value), "unread"); break;
                    }
                }
                // The parsers the generator runs on the master as a whole.
                if (master.TryGetValue("RoomSet", out var rs)) _ = new DungeonRoomSet(files, R(rs));
                break;
            }
            case "tst":
            case "rs":
                foreach (var (_, p, _) in files.TileList(path)) want(p, ext == "rs" ? "room" : "tile");
                break;
            case "gft":
                foreach (var list in files.FillTiles(path).Values)
                    foreach (var (_, p, _) in list) want(p, "fill");
                foreach (var ep in files.FillEdgeTypes(path)) _ = ep;
                foreach (var name in files.FillTiles(path).Keys) _ = name;
                break;
            case "tdt":
            {
                var t = files.Tile(path) ?? throw new InvalidDataException("no tile");
                foreach (var e in t.Key.Edges) want(e, "edge");
                foreach (var g in t.KeyGrounds) want(g, "ground");
                foreach (var g in t.VertexGrounds.Distinct()) want(g, "ground");
                // The walk data (hull planes, sub-tiles) is read field by field: a format change shows as no data or
                // as a sub-tile count other than the tile's size.
                var walk = files.Walk(path) ?? throw new InvalidDataException("walk data does not parse (TileWalk.Parse)");
                if (walk.SubTiles.Length != t.Width * t.Height)
                    throw new InvalidDataException($"{walk.SubTiles.Length} sub-tiles for a {t.Width} x {t.Height} tile");
                _ = files.TileFlags(path);
                _ = files.TileObjects(t);
                _ = files.SecondObjects(t);
                if (t.Mesh is { } mesh) foreach (var part in mesh.Split(';')) want(part, "mesh");
                if (t.ObjectsFile is { } tmd) want(tmd, "objects");
                break;
            }
            case "arm":
            {
                var r = files.Room(path) ?? throw new InvalidDataException("no room");
                if (RoomFile.Parse(files.Text(path)!).Problem is { } problem) throw new InvalidDataException(problem);
                if (DungeonRoomSet.Parse(files, path, 1, 0) is null) throw new InvalidDataException("no room header");
                foreach (var e in r.Key.Edges) want(e, "edge");
                foreach (var g in r.Key.Grounds) want(g, "ground");
                foreach (var s in r.Slots)
                    if (s?.Key is { } k)
                    {
                        foreach (var e in k.Edges) want(e, "edge");
                        foreach (var g in k.Grounds) want(g, "ground");
                    }
                foreach (var g in r.VertexGrounds.Distinct()) want(g, "ground");
                break;
            }
            case "et":
            {
                var e = files.Edge(path) ?? throw new InvalidDataException("no edge type");
                want(e.Ground1, "ground");
                want(e.Ground2, "ground");
                foreach (var s in e.SubEdges) want(s, "edge");
                break;
            }
            case "gt":
                _ = files.Ground(path) ?? throw new InvalidDataException("no ground type");
                break;
            case "toy":
                _ = Overlays.Parse(files, path);
                break;
            case "ddt":
                _ = DoodadTable.Parse(files.Text(path)!);
                break;
            case "ecf":
                _ = EdgeCombiner.Parse(files.Text(path)!, path);
                break;
            case "tgt":
            case "tmd":
                // The generator takes a mesh's .tmd (tile objects, read with the tile) and only names the .tgt.
                break;
        }
    }
}
