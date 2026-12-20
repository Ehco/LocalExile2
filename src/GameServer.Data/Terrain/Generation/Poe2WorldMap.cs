using GameServer.Core.Protocol;

namespace GameServer.Data.Terrain.Generation;

/// <summary>A connection slot of an act area (the PoE2 client's 0x18-byte entry): the compass code of the neighbour's map
/// pin seen from this area's (0 S, 1 E, 2 N, 3 W, 4 SW, 5 SE, 6 NE, 7 NW, 8 none) and that neighbour's MapPins row.</summary>
public sealed class WorldMapSlot(byte code, int pin)
{
    public byte Code = code;
    public readonly int Pin = pin;

    public override string ToString() => $"{Code}->{Pin}";
}

/// <summary>The PoE2 client's world-map pre-pass and topology filter (Steam build 26744644,
/// Agents/docs/re/011-level-generation.md §3): <c>0x14200d670</c> → <c>0x141fb4670</c> places the act's map pins on its
/// world map, <c>0x141fb4ca0</c> → <c>0x141fb3b10</c> gives every act area a consistent set of connection codes, and
/// <c>0x141fb51b0</c> lists the (topology, orientation) pairs whose exit directions fit an area's codes.
/// <list type="bullet">
/// <item><c>0x141fb4670</c>: the act's world map (Acts +0x5d) topology by the LCG seeded with the world-map seed (params +0,
/// no MT draw), the RNG reseeded with that seed (<c>0x141faad90</c>), the .dgr read with its exist rolls
/// (<c>0x141fb8300</c>, the only MT draws), then <c>0x141fc7740</c>: every node with a tag and an orientation below 8 takes
/// the first room of its tag in its orientation (<c>0x141faa780</c>, callback <c>0x141fc7bb0</c>), and the room's objects
/// whose type is a MapPins MetadataId (+0x8c) are noted at ((x / 23) · (RoomUnitSize − RoomOverlap) + buffer) · 23 plus
/// the object's turned cell. No layout is run.</item>
/// <item><c>0x141fb3230</c> → <c>0x141fb2bb0</c>: a type placed more than once keeps one instance, sorted by (x, y), picked by
/// the LCG seeded with world seed ^ Murmur2(UTF-8 type, 0) (<c>0x14102ec20</c>).</item>
/// <item><c>0x141fb4160</c>: every act pin with a placed type gets that position; the list is sorted by the packed
/// position.</item>
/// <item><c>0x141fb3520</c>: an area pin's slots are its MapConnections neighbours (by pin row), each with the compass code
/// of the neighbour's position (<c>0x1421d54e0</c>'s integer angle).</item>
/// <item><c>0x141fb3b10</c>: pins (row order, then stably by slot count, most first) take in turn the first pair that fits
/// (the LCG seeded with the world seed, so index 0 when that is 0), set their slots to its directions and push the opposite
/// codes to their neighbours' slots (each change kept only while the area still has a pair). 1.0 rewrote this step
/// (<c>0x142401aa0</c>): every pin takes the candidate that keeps its neighbours closest to where they are on the map
/// (<see cref="Propagate100"/>).</item>
/// </list>
/// Not ported: "graph" subgraph nodes of a world map and a .tgr world map (<c>0x141fc8d20</c>), objects of a room's fixed
/// tiles (<c>0x141d14630</c>), the object property 0x8adef7ff that keeps every instance of a type, and the pin links that
/// clear an unpicked instance's children (they move no pin).</summary>
public sealed class Poe2WorldMap
{
    // 0x141f9b1a0's 9 × 9 table: compass code c turned by orientation o is Turn[o * 9 + c].
    static readonly byte[] Turn =
    [
        0, 1, 2, 3, 4, 5, 6, 7, 8,
        1, 2, 3, 0, 5, 6, 7, 4, 8,
        2, 3, 0, 1, 6, 7, 4, 5, 8,
        3, 0, 1, 2, 7, 4, 5, 6, 8,
        0, 3, 2, 1, 5, 4, 7, 6, 8,
        1, 0, 3, 2, 6, 5, 4, 7, 8,
        2, 1, 0, 3, 7, 6, 5, 4, 8,
        3, 2, 1, 0, 4, 7, 6, 5, 8,
        0, 1, 2, 3, 4, 5, 6, 7, 8,
    ];

    // 0x142f20078: the inverse of each orientation.
    static readonly byte[] Inverse = [0, 3, 2, 1, 4, 5, 6, 7];

    // 0x141fb58b0: the two codes next to each code (S: SW, SE; E: SE, NE; …).
    static readonly byte[] Beside = [4, 5, 5, 6, 7, 6, 4, 7, 0, 3, 0, 1, 2, 1, 2, 3];

    // 0x142f247c0: the angle (0x10000 a turn) of each cosine step (−127 … 127).
    static readonly ushort[] Acos =
    [
        32768, 31458, 30914, 30496, 30143, 29831, 29549, 29289, 29046, 28818, 28601, 28395, 28197, 28007, 27824, 27647,
        27476, 27309, 27147, 26989, 26835, 26684, 26536, 26392, 26250, 26111, 25974, 25840, 25708, 25578, 25450, 25323,
        25199, 25076, 24954, 24834, 24716, 24599, 24483, 24369, 24255, 24143, 24032, 23922, 23813, 23705, 23598, 23492,
        23386, 23282, 23178, 23075, 22973, 22872, 22771, 22671, 22572, 22473, 22375, 22277, 22180, 22084, 21988, 21893,
        21798, 21704, 21610, 21516, 21423, 21331, 21239, 21147, 21056, 20965, 20874, 20784, 20694, 20605, 20516, 20427,
        20338, 20250, 20162, 20074, 19987, 19900, 19813, 19726, 19640, 19553, 19467, 19382, 19296, 19211, 19126, 19041,
        18956, 18871, 18787, 18703, 18619, 18535, 18451, 18367, 18283, 18200, 18117, 18033, 17950, 17867, 17784, 17702,
        17619, 17536, 17454, 17371, 17289, 17206, 17124, 17041, 16959, 16877, 16795, 16713, 16630, 16548, 16466, 16384,
        16302, 16220, 16138, 16055, 15973, 15891, 15809, 15727, 15644, 15562, 15479, 15397, 15314, 15232, 15149, 15066,
        14984, 14901, 14818, 14735, 14651, 14568, 14485, 14401, 14317, 14233, 14149, 14065, 13981, 13897, 13812, 13727,
        13642, 13557, 13472, 13386, 13301, 13215, 13128, 13042, 12955, 12868, 12781, 12694, 12606, 12518, 12430, 12341,
        12252, 12163, 12074, 11984, 11894, 11803, 11712, 11621, 11529, 11437, 11345, 11252, 11158, 11064, 10970, 10875,
        10780, 10684, 10588, 10491, 10393, 10295, 10196, 10097, 9997, 9896, 9795, 9693, 9590, 9486, 9382, 9276,
        9170, 9063, 8955, 8846, 8736, 8625, 8513, 8399, 8285, 8169, 8052, 7934, 7814, 7692, 7569, 7445,
        7318, 7190, 7060, 6928, 6794, 6657, 6518, 6376, 6232, 6084, 5933, 5779, 5621, 5459, 5292, 5121,
        4944, 4761, 4571, 4373, 4167, 3950, 3722, 3479, 3219, 2937, 2625, 2272, 1854, 1310, 0,
    ];

    readonly RawDat _areas, _topologies, _pins;
    readonly HashSet<(int, int)> _connections = [];
    readonly Dictionary<int, (int X, int Y)> _pinPositions = [];
    List<(int Pin, long Key)> _placed = [];

    /// <summary>The world-map seed (params +0).</summary>
    public uint Seed { get; }

    /// <summary>The world map's graph.</summary>
    public string Graph { get; }

    /// <summary>The LCG picks in the client's order, as its trace records them ('l', n, result).</summary>
    public List<(char Kind, uint Arg, uint Result)> Picks { get; } = [];

    /// <summary>The MT draws of the world map's exist rolls (<c>0x141fb8300</c>).</summary>
    public List<(char Kind, uint Arg, uint Result)> Draws { get; } = [];

    /// <summary>The pre-pass's records in the client trace's order (an area trace's first records): the world-map pick,
    /// the exist rolls, then the instance picks and the propagation picks (<see cref="Picks"/> after its first; the
    /// propagation's are added by each <see cref="AreaSlots"/>, the client runs it once a load).</summary>
    public IEnumerable<(char Kind, uint Arg, uint Result)> TraceOrder => Picks.Take(1).Concat(Draws).Concat(Picks.Skip(1));

    /// <summary>Each placed pin type's instances (sorted by (x, y)) before the pick, for diagnostics.</summary>
    public Dictionary<string, List<(int X, int Y)>> Instances { get; } = new(StringComparer.Ordinal);

    Poe2WorldMap(RawDat areas, RawDat topologies, RawDat pins, uint seed, string graph)
    {
        (_areas, _topologies, _pins, Seed, Graph) = (areas, topologies, pins, seed, graph);
    }

    static RawDat Dat(Func<string, byte[]?> read, string name) =>
        new(read($"Data/Balance/{name}.datc64") ?? throw new FileNotFoundException($"Data/Balance/{name}.datc64"));

    /// <summary><c>0x141fb4670</c>: the act's world map for a world-map seed, null when the act has none (Acts +0x5d) or
    /// its world map lists no topologies.</summary>
    public static Poe2WorldMap? Build(TerrainCache files, int act, uint seed) =>
        Build(files, act, seed, AreaInfo.Poe2DefaultVariant);

    public static Poe2WorldMap? Build(TerrainCache files, int act, uint seed, int variant)
    {
        Func<string, byte[]?> read = files.Raw;
        var areas = Dat(read, "WorldAreas");
        var topologies = Dat(read, "Topologies");
        var pins = Dat(read, "MapPins");
        var acts = Dat(read, "Acts");
        int actRow = acts.Find(r => acts.I32(r, 0x10) == act);
        if (actRow < 0) return null;
        int mapArea = acts.Ref(actRow, 0x5d);
        if (mapArea < 0) return null;
        var choices = Choices(areas, topologies, mapArea, variant);
        if (choices.Count == 0) throw new InvalidOperationException("Invalid world map area: no topologies specified");
        var picks = new List<(char, uint, uint)>();
        int index = LcgBelow(seed, choices.Count, picks);
        string graphPath = topologies.String(choices[index], 8);
        var map = new Poe2WorldMap(areas, topologies, pins, seed, graphPath);
        map.Picks.AddRange(picks);
        var connections = Dat(read, "MapConnections");
        for (int r = 0; r < connections.Count; r++)
        {
            int a = connections.Ref(r, 0), b = connections.Ref(r, 0x10);
            if (a >= 0 && b >= 0) { map._connections.Add((a, b)); map._connections.Add((b, a)); }
        }
        if (!graphPath.EndsWith(".dgr", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"{graphPath}: a .tgr world map (0x141fc8d20) is not ported");
        map.Place(files, act, graphPath);
        return map;
    }

    /// <summary><c>0x141feebb0</c>: the area's Topologies rows of the variant, else of the client's default, else of 1.</summary>
    static List<int> Choices(RawDat areas, RawDat topologies, int area, int variant)
    {
        var all = areas.RefList(area, 0x60);
        foreach (int v in new[] { variant, AreaInfo.Poe2DefaultVariant, 1 })
        {
            var list = all.Where(t => topologies.I32(t, 0x40) == v).ToList();
            if (list.Count > 0) return list;
        }
        return [];
    }

    /// <summary><c>0x14102ec20</c> with the LCG set to <paramref name="seed"/>: bit-length(n − 1) bits (at most 15 a
    /// <c>rand()</c> step), again while not below n; 0 without a step for n &lt; 2.</summary>
    public static int LcgBelow(uint seed, int count, List<(char Kind, uint Arg, uint Result)>? log = null)
    {
        int result = 0;
        if (count >= 2)
        {
            uint state = seed;
            int bits = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)(count - 1));
            uint r;
            do
            {
                r = 0;
                for (int left = bits; left > 0;)
                {
                    int take = Math.Min(left, 15);
                    state = state * 0x41c64e6du + 0x3039u;
                    r = (r << take) + ((state >> 16) & 0x7fffu & ((1u << take) - 1));
                    left -= take;
                }
            } while (r >= (uint)count);
            result = (int)r;
        }
        log?.Add(('l', (uint)count, (uint)result));
        return result;
    }

    void Place(TerrainCache files, int act, string graphPath)
    {
        var graph = TileGraph.Parse(files.Text(graphPath) ?? throw new FileNotFoundException(graphPath));
        // 0x141fb4670 reseeds the RNG with the world-map seed; 0x141fb8300's exist rolls are its only draws.
        var rng = new LevelRandom(Seed) { Log = [] };
        TileGraphGenerator.Prepare(graph, rng, false, false, true, null);
        Draws.AddRange(rng.Log!);
        string masterPath = TerrainText.Resolve(graphPath, graph.MasterFile);
        var master = TerrainText.KeyValues(files.Text(masterPath) ?? throw new FileNotFoundException(masterPath));
        int unit = int.Parse(master.GetValueOrDefault("RoomUnitSize", "1")), overlap = int.Parse(master.GetValueOrDefault("RoomOverlap", "1"));
        int buffer = int.Parse(master.GetValueOrDefault("OuterBufferSize", "0"));
        var roomSet = new DungeonRoomSet(files, master.TryGetValue("RoomSet", out var rs) ? TerrainText.Resolve(masterPath, rs) : null);
        string? tileSet = master.TryGetValue("TileSet", out var ts) ? TerrainText.Resolve(masterPath, ts) : null;

        // 0x141fb2ff0: the act's pins' types (MapPins +0x8c). 0x141fb4540 lists MapPins by act (+0x48).
        var actPins = Enumerable.Range(0, _pins.Count).Where(r => _pins.I32(r, 0x48) == act).ToList();
        var types = actPins.Select(r => _pins.String(r, 0x8c)).Where(t => t.Length > 0).ToHashSet(StringComparer.Ordinal);
        var placed = new Dictionary<string, List<Instance>>(StringComparer.Ordinal);
        foreach (var n in graph.Nodes)
        {
            if (n.Tag.Length == 0 || n.Orientation >= 8) continue;
            if (n.Tag == "graph") throw new NotSupportedException($"{graphPath}: a world-map subgraph node (0x141fc7740) is not ported");
            foreach (var (room, o, _, _, _) in roomSet.Variants(n.Tag, _ => false))
            {
                if (o != n.Orientation) continue;
                var def = room.Def ?? throw new FileNotFoundException(room.Path);
                int bx = ((n.X / 23) * (unit - overlap) + buffer) * 23, by = ((n.Y / 23) * (unit - overlap) + buffer) * 23;
                // 0x141fc7bb0: the room's objects of a pin type, by object index; then its object links (room +0x88:
                // "a b name", name empty or "next") make b a child of a when both are pins.
                var byIndex = new Dictionary<int, Instance>();
                for (int i = 0; i < def.Doodads.Count; i++)
                {
                    var d = def.Doodads[i];
                    if (!types.Contains(d.Type)) continue;
                    var (cx, cy) = Orientation.Map(o, (int)d.X, (int)d.Y, def.Width * 23, def.Height * 23);
                    var inst = new Instance(bx + cx, by + cy);
                    byIndex[i] = inst;
                    if (!placed.TryGetValue(d.Type, out var list)) placed[d.Type] = list = [];
                    list.Add(inst);
                }
                foreach (var (a, b) in ObjectLinks(files.Text(room.Path) ?? ""))
                    if (byIndex.TryGetValue(a, out var parent) && byIndex.TryGetValue(b, out var child)) parent.Children.Add(child);
                // Then the room's tagged slots (room +0x168): the TileSet's first tile of the tag (0x141d256f0) and its
                // objects (0x141d14630, callback 0x141fc8840) at the slot's origin (the key moved by its corner). Taken
                // here unturned inside the room: the callback's turn of the tile in its slot is not mapped.
                for (int row = 0; row < def.Height; row++)
                    for (int col = 0; col < def.Width; col++)
                    {
                        if (def.Slots[col, row] is not { Tag.Length: > 0 } slot || TagTile(files, tileSet, slot.Tag) is not { } tile) continue;
                        foreach (var obj in files.TileObjects(tile).Concat(files.SecondObjects(tile)))
                        {
                            if (!types.Contains(obj.Type)) continue;
                            int lx = (col + slot.ShiftX) * 23 + obj.CellX, ly = (row + slot.ShiftY) * 23 + obj.CellY;
                            var (cx, cy) = Orientation.Map(o, lx, ly, def.Width * 23, def.Height * 23);
                            if (!placed.TryGetValue(obj.Type, out var list)) placed[obj.Type] = list = [];
                            list.Add(new Instance(bx + cx, by + cy));
                        }
                    }
                break;
            }
        }
        // 0x141fb3230 → 0x141fb2bb0, in the order of the types' first pin rows: the live instances (an unpicked
        // instance's children were cleared, 0x141fb2b20), sorted by (x, y); with more than one the LCG picks the kept one.
        foreach (var type in actPins.Select(r => _pins.String(r, 0x8c)).Distinct().Where(placed.ContainsKey))
        {
            var list = placed[type].Where(i => !i.Dead).OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
            if (list.Count > 1)
            {
                Instances[type] = [.. list.Select(i => (i.X, i.Y))];
                int k = LcgBelow(Seed ^ TileHash.Murmur2(System.Text.Encoding.UTF8.GetBytes(type), 0), list.Count, Picks);
                for (int i = 0; i < list.Count; i++)
                    if (i != k) list[i].Clear();
                list = [list[k]];
            }
            placed[type] = list;
        }
        // 0x141fb4160: each pin with a placed type, sorted by the packed position (y high, x low; unsigned).
        foreach (int r in actPins)
        {
            string type = _pins.String(r, 0x8c);
            if (type.Length == 0 || !placed.TryGetValue(type, out var at) || at.Count == 0) continue;
            _pinPositions[r] = (at[0].X, at[0].Y);
            _placed.Add((r, (long)(((ulong)(uint)at[0].Y << 32) | (uint)at[0].X)));
        }
        _placed = [.. _placed.OrderBy(p => (ulong)p.Key)];
    }

    static TileDef? TagTile(TerrainCache files, string? tileSet, string tag)
    {
        if (tileSet is null) return null;
        foreach (var (_, path, _) in files.TileList(tileSet))
            if (files.Tile(path) is { } t && t.Tag == tag) return t;
        return null;
    }

    sealed class Instance(int x, int y)
    {
        public readonly int X = x, Y = y;
        public bool Dead;
        public readonly List<Instance> Children = [];

        public void Clear()
        {
            Dead = true;
            foreach (var c in Children) if (!c.Dead) c.Clear();
        }
    }

    /// <summary>A room's object links (<c>0x142a0f3a0</c>, room +0x88, 0x28 bytes each): after the object lines and their
    /// "-1", lines "a b "name"" (object indexes); the pre-pass takes those named "" or "next".</summary>
    static IEnumerable<(int A, int B)> ObjectLinks(string text)
    {
        var lines = TerrainText.Lines(text).ToList();
        int objects = lines.FindIndex(l => l.Contains(".ao\"", StringComparison.OrdinalIgnoreCase));
        if (objects < 0) yield break;
        int end = lines.FindIndex(objects, l => l.Trim() == "-1");
        if (end < 0) yield break;
        for (int i = end + 1; i < lines.Count; i++)
        {
            var t = TerrainText.Tokenize(lines[i]);
            if (t.Count != 3 || !t[0].IsNumber || !t[1].IsNumber || !t[2].Quoted) break;
            if (t[2].Text is "" or "next") yield return (t[0].Int, t[1].Int);
        }
    }

    /// <summary>A pin's placed world-map position, if it has one.</summary>
    public (int X, int Y)? PinPosition(int pin) => _pinPositions.TryGetValue(pin, out var p) ? p : null;

    /// <summary>The MapPins row for an area (the pins table's index of WorldAreasKeys, +0x18): the first pin listing it.</summary>
    public int PinFor(int area) => _pins.Find(r => _pins.RefList(r, 0x18).Contains(area));

    int[] PinAreas(int pin) => _pins.RefList(pin, 0x18);

    /// <summary><c>0x141fb3520</c>: the pin's slots, one per MapConnections neighbour with a position, by pin row.</summary>
    List<WorldMapSlot> Slots(int pin)
    {
        if (!_pinPositions.TryGetValue(pin, out var me)) return [];
        var neighbours = new SortedDictionary<int, (int X, int Y)>();
        foreach (var (p, _) in _placed)
            if (p != pin && _connections.Contains((p, pin))) neighbours[p] = _pinPositions[p];
        return [.. neighbours.Select(kv => new WorldMapSlot(Code(kv.Value.X - me.X, kv.Value.Y - me.Y), kv.Key))];
    }

    /// <summary><c>0x141fb3520</c>'s compass code of an offset: straight lines exactly, else one of eight sectors of
    /// <c>0x1421d54e0</c>'s angle to the x axis.</summary>
    public static byte Code(int dx, int dy)
    {
        if (dx == 0) return dy > 0 ? (byte)2 : dy < 0 ? (byte)0 : (byte)8;
        if (dy == 0) return dx > 0 ? (byte)1 : (byte)3;
        int sector = (Angle(dx, dy) + 0x1000) >> 13;
        ReadOnlySpan<byte> up = [1, 6, 2, 7, 3], down = [1, 5, 0, 4, 3];
        return dy > 0 ? up[sector] : down[sector];
    }

    /// <summary><c>0x1421d54e0</c>(a, (1, 0)): the angle between the vectors from a cosine table, the cosine as
    /// 2·dot·127 / isqrt(|a|²·|b|²) / 2 in a signed byte.</summary>
    static int Angle(int dx, int dy)
    {
        int a2 = dx * dx + dy * dy;
        int root = Math.Max(1, (int)ISqrt((uint)a2));
        int dot2 = 1 - (1 - dx) * (1 - dx) - dy * dy + a2;
        int c = dot2 * 127 / root;
        int idx = (sbyte)(c / 2) + 127;
        return Acos[Math.Clamp(idx, 0, 254)];
    }

    static uint ISqrt(uint v)
    {
        uint r = (uint)Math.Sqrt(v);
        while (r * r > v) r--;
        while ((r + 1) * (r + 1) <= v) r++;
        return r;
    }

    /// <summary><c>0x141fb4ca0</c> → <c>0x141fb3b10</c>: the area's connection codes after every act area took its
    /// first fitting layout (params +0x70); none when the area has no pin.</summary>
    public List<WorldMapSlot> AreaSlots(int area, int variant)
    {
        int pin = PinFor(area);
        if (pin < 0 || _placed.Count == 0) return [];
        var all = Poe2Build.Is100 ? Propagate100(variant) : Propagate(variant);
        return all.TryGetValue(pin, out var slots) ? slots : Slots(pin);
    }

    Dictionary<int, List<WorldMapSlot>> Propagate(int variant)
    {
        var map = new Dictionary<int, List<WorldMapSlot>>();
        var order = new List<int>();
        foreach (var (p, _) in _placed)
        {
            if (PinAreas(p).Length == 0) continue;
            map[p] = Slots(p);
            order.Add(p);
        }
        // 0x141fc6af0: by pin; 0x141fc6e00: stably by slot count, most first.
        order = [.. order.OrderBy(p => p).OrderByDescending(p => map[p].Count)];
        List<WorldMapSlot> Of(int p) => map.TryGetValue(p, out var s) ? s : map[p] = [];
        foreach (int p in order)
        {
            int area = PinAreas(p)[0];
            var slots = Of(p);
            var pairs = Pairs(area, slots, variant, 8);
            if (pairs.Count > 0)
            {
                int k = LcgBelow(Seed, pairs.Count, Picks);
                var dirs = pairs[k].Topology.Directions ?? [];
                if (dirs.Any(d => d != 8) && slots.Count == dirs.Count)
                    for (int i = 0; i < slots.Count; i++)
                    {
                        byte d = (byte)dirs[i];
                        if (d == 8 || slots[i].Code == d) continue;
                        byte old = slots[i].Code;
                        slots[i].Code = d;
                        if (Pairs(area, slots, variant, 8).Count == 0) slots[i].Code = old;
                    }
            }
            foreach (var s in slots)
            {
                if (PinAreas(s.Pin).Length == 0) continue;
                byte opposite = Turn[2 * 9 + Math.Min((int)s.Code, 8)];
                var theirs = Of(s.Pin);
                var back = theirs.FirstOrDefault(t => t.Pin == p);
                if (back is null || back.Code == opposite) continue;
                byte old = back.Code;
                back.Code = opposite;
                if (Pairs(PinAreas(s.Pin)[0], theirs, variant, 8).Count == 0) back.Code = old;
            }
        }
        return map;
    }

    // 1.0: the place of each compass code on the ring N, NE, E, SE, S, SW, W, NW (0x143bda3f0, 0x143bda470; 8 for none),
    // and the code at each place (0x142403400's table).
    static readonly byte[] Ring = [4, 2, 0, 6, 5, 3, 1, 7, 8], RingCode = [2, 6, 1, 5, 0, 4, 3, 7];

    /// <summary>An area connection in 1.0's propagation: the slot it leaves by, the code a placed neighbour already fixed
    /// for it (8 for none) and the ring place of the neighbour's position.</summary>
    readonly record struct Link(WorldMapSlot Slot, byte Fixed, int Place);

    /// <summary><c>0x142401aa0</c> (1.0, in place of <c>0x141fb3b10</c>): the pins take in turn (<see cref="Order100"/>)
    /// the (topology, orientation) with the lowest <see cref="Score100"/>, ties by world seed modulo their number. The
    /// codes pushed by placed neighbours are kept; only when no candidate scores below 8 are they given up. A direction
    /// 8 takes the free code nearest to the neighbour's position (<see cref="FreeCode"/>), and each neighbour not placed
    /// yet gets the opposite code in its slot facing the pin.</summary>
    Dictionary<int, List<WorldMapSlot>> Propagate100(int variant)
    {
        var map = new Dictionary<int, List<WorldMapSlot>>();
        foreach (var (p, _) in _placed)
            if (PinAreas(p).Length > 0) map[p] = Slots(p);
        var done = new HashSet<int>();
        foreach (int pin in Order100(map, variant))
        {
            var slots = map[pin];
            var tops = Infos(PinAreas(pin)[0], variant);
            if (slots.Count > 0 && tops.Count > 0 && tops[0].Directions!.Count > 0) Settle100(pin, slots, tops, map, done);
            done.Add(pin);
        }
        return map;
    }

    void Settle100(int pin, List<WorldMapSlot> slots, List<TopologyInfo> tops, Dictionary<int, List<WorldMapSlot>> map, HashSet<int> done)
    {
        var links = Links100(pin, slots, done);
        var taken = slots.Where(s => s.Code != 8 && links.All(l => l.Slot != s)).Select(s => s.Code).ToHashSet();
        bool town = IsTownPin(pin), keep = true;
        var candidates = new List<(TopologyInfo Topology, int Orientation, int Score)>();
        void Add()
        {
            foreach (var t in tops)
                foreach (int o in t.Orientations.Contains(8) ? Enumerable.Range(0, 8) : t.Orientations)
                    if (Score100(pin, links, taken, town, map, done, t.Directions!, o, keep) is { } score) candidates.Add((t, o, score));
        }
        Add();
        if (candidates.Count == 0 || candidates.Min(c => c.Score) >= 8)
        {
            keep = false;
            Add(); // 0x14240287b: after the first pass's, which stay in the list.
        }
        if (candidates.Count == 0) return;
        int least = candidates.Min(c => c.Score);
        var best = candidates.Where(c => c.Score == least).ToList();
        var (topology, orientation, _) = best[(int)(Seed % (uint)best.Count)];
        var dirs = topology.Directions!;
        var chosen = new HashSet<byte>();
        for (int i = 0; i < links.Count; i++)
        {
            byte code = keep && links[i].Fixed != 8 ? links[i].Fixed : Turned(dirs[i], orientation);
            if (code == 8) continue;
            links[i].Slot.Code = code;
            chosen.Add(code);
        }
        for (int i = 0; i < links.Count; i++)
        {
            if ((keep && links[i].Fixed != 8) || (dirs[i] & 0xff) != 8) continue;
            links[i].Slot.Code = FreeCode(taken, links[i].Place, town, chosen);
            chosen.Add(links[i].Slot.Code);
        }
        foreach (var (slot, _, _) in links)
            if (!done.Contains(slot.Pin) && slot.Code != 8 && map.TryGetValue(slot.Pin, out var theirs)
                && theirs.FirstOrDefault(s => Faces(s, pin)) is { } back)
                back.Code = Turned(slot.Code, 2);
    }

    /// <summary>The pins with areas, sorted stably from their position order (<c>0x1424032c0</c>): those with topologies,
    /// the first town, the fewest different codes a connection can take (<c>0x1424017a0</c>), the most slots.</summary>
    List<int> Order100(Dictionary<int, List<WorldMapSlot>> map, int variant)
    {
        (bool None, int Codes) Freedom(int pin)
        {
            var tops = Infos(PinAreas(pin)[0], variant);
            if (tops.Count == 0) return (true, int.MaxValue);
            int least = 8;
            for (int i = 0; i < tops[0].Directions!.Count; i++)
            {
                var codes = new HashSet<byte>();
                foreach (var t in tops.Where(t => t.Directions!.Count == tops[0].Directions!.Count))
                {
                    if ((t.Directions![i] & 0xff) == 8) { codes = null; break; }
                    foreach (int o in t.Orientations.Contains(8) ? Enumerable.Range(0, 8) : t.Orientations)
                        codes.Add(Turned(t.Directions[i], o));
                }
                least = Math.Min(least, codes?.Count ?? 8);
            }
            return (false, least);
        }
        return [.. _placed.Select(p => p.Pin).Where(map.ContainsKey).Select(p => (Pin: p, Key: Freedom(p)))
            .OrderBy(p => p.Key.None).ThenByDescending(p => IsTownPin(p.Pin)).ThenBy(p => p.Key.Codes)
            .ThenByDescending(p => map[p.Pin].Count).Select(p => p.Pin)];
    }

    /// <summary>The pin's first area's connections (WorldAreas +0x16, each HASH16 once), each with the slot whose pin, or
    /// that pin's parent (+0x84), lists it; none for a slot of the area itself.</summary>
    List<Link> Links100(int pin, List<WorldMapSlot> slots, HashSet<int> done)
    {
        int area = PinAreas(pin)[0];
        bool Lists(WorldMapSlot s, int a) =>
            PinAreas(s.Pin).Contains(a) || (_pins.Ref8(s.Pin, 0x84) is >= 0 and var parent && PinAreas(parent).Contains(a));
        var seen = new HashSet<ushort>();
        var links = new List<Link>();
        var me = _pinPositions[pin];
        foreach (int c in _areas.RowRefList(area, 0x16))
        {
            if (c < 0 || !seen.Add(_areas.U16(c, 0x2a))) continue;
            if (slots.FirstOrDefault(s => Lists(s, c) && !Lists(s, area)) is not { } slot) continue;
            var at = _pinPositions[slot.Pin];
            links.Add(new Link(slot, done.Contains(slot.Pin) ? slot.Code : (byte)8, Ring[Code(at.X - me.X, at.Y - me.Y)]));
        }
        return links;
    }

    /// <summary><c>0x1424037b0</c>: what a topology in an orientation costs a pin; null when it has another number of
    /// directions or (<paramref name="keep"/>) turns one away from a fixed code. Each connection costs 2^d for d steps
    /// round the ring from its neighbour's position (nothing for 0, or for a fixed code), 0x200 for a code used twice and
    /// 0x80 for one of another slot; 0x40 when a placed pin already faces the neighbour from the same side; 2 in all
    /// when fixed codes are given up.</summary>
    int? Score100(int pin, List<Link> links, HashSet<byte> taken, bool town, Dictionary<int, List<WorldMapSlot>> map,
        HashSet<int> done, IReadOnlyList<int> dirs, int o, bool keep)
    {
        if (dirs.Count != links.Count) return null;
        int score = keep ? 0 : 2;
        var codes = new byte[links.Count];
        var chosen = new HashSet<byte>();
        for (int i = 0; i < links.Count; i++)
        {
            byte code = Turned(dirs[i], o);
            if (keep && links[i].Fixed != 8)
            {
                if (code != 8 && code != links[i].Fixed) return null;
                code = links[i].Fixed;
            }
            else if (code != 8) score += Cost(Ring[code], links[i].Place);
            codes[i] = code;
            if (code == 8) continue;
            if (!chosen.Add(code)) score += 0x200;
            if (taken.Contains(code)) score += 0x80;
        }
        for (int i = 0; i < links.Count; i++)
        {
            if (codes[i] != 8) continue;
            byte code = codes[i] = FreeCode(taken, links[i].Place, town, chosen);
            if (!chosen.Add(code)) score += 0x200;
            score += Cost(Ring[code], links[i].Place);
            if (taken.Contains(code)) score += 0x80;
        }
        for (int i = 0; i < links.Count; i++)
        {
            int other = links[i].Slot.Pin;
            if (done.Contains(other) || !map.TryGetValue(other, out var theirs)) continue;
            byte opposite = Turned(codes[i], 2);
            if (theirs.Any(s => s.Code == opposite && !Faces(s, pin) && done.Contains(s.Pin))) score += 0x40;
        }
        return score;
    }

    /// <summary><c>0x142403400</c>: the code not chosen yet that costs least from a ring place (0x80 more for one of
    /// another slot; the first on a tie; only the four straight ones for the first town), else the place's own.</summary>
    public static byte FreeCode(IReadOnlySet<byte> taken, int place, bool town, IReadOnlySet<byte> chosen)
    {
        int best = -1, least = int.MaxValue;
        for (int r = 0; r < 8; r += town ? 2 : 1)
        {
            if (chosen.Contains(RingCode[r])) continue;
            int cost = Cost(r, place) + (taken.Contains(RingCode[r]) ? 0x80 : 0);
            if (cost < least) (best, least) = (r, cost);
        }
        if (best >= 0) return RingCode[best];
        place %= 8;
        return RingCode[town && place % 2 == 1 ? place - 1 : place];
    }

    /// <summary>2 to the steps between two ring places, 0 for the same; eight steps when one is none.</summary>
    static int Cost(int a, int b)
    {
        int steps = a > 7 || b > 7 ? 8 : Math.Min(Math.Abs(a - b), 8 - Math.Abs(a - b));
        return steps == 0 ? 0 : 1 << steps;
    }

    static byte Turned(int code, int orientation) => Turn[Math.Min(orientation, 8) * 9 + Math.Min(code & 0xff, 8)];

    bool Faces(WorldMapSlot slot, int pin) => slot.Pin == pin || _pins.Ref8(slot.Pin, 0x84) == pin;

    // HASH16 0x3f70: G1_town.
    bool IsTownPin(int pin) => _areas.U16(PinAreas(pin)[0], 0x2a) == 0x3f70;

    List<TopologyInfo> Infos(int area, int variant) => [.. Choices(_areas, _topologies, area, variant).Select(Info)];

    TopologyInfo Info(int t) =>
        new(_topologies.String(t, 8), _topologies.I32List(t, 0x2c), _topologies.I32(t, 0x40), _topologies.I32List(t, 0x1c));

    /// <summary><c>0x141fb4ec0</c>: the codes the area's connections (WorldAreas +0x16, each HASH16 once) ask for, in
    /// their order: the slot of the connection's pin, or of a pin whose parent (+0x84) it is.</summary>
    List<byte> Required(int area, IReadOnlyList<WorldMapSlot> slots)
    {
        var seen = new HashSet<ushort>();
        var req = new List<byte>();
        foreach (int c in _areas.RowRefList(area, 0x16))
        {
            ushort hash = _areas.U16(c, 0x2a);
            if (seen.Contains(hash)) continue;
            int pin = PinFor(c);
            if (pin < 0 || PinAreas(pin).Contains(area)) continue;
            var slot = slots.FirstOrDefault(s => s.Pin == pin || _pins.Ref8(s.Pin, 0x84) == pin);
            if (slot is null) continue;
            req.Add(slot.Code);
            seen.Add(hash);
        }
        return req;
    }

    /// <summary><c>0x141fb51b0</c>: the (topology, orientation) pairs of the area (its topologies of the variant, as
    /// <c>0x141feebb0</c>) whose exit directions fit the slots' codes turned back by the orientation: exactly
    /// (<c>0x141fb56d0</c>), else with 8 for any (<c>0x141fb57c0</c>), else also with a code next to it
    /// (<c>0x141fb58b0</c>). Each topology tries its orientations (all eight when it lists 8), or only
    /// <paramref name="orientation"/> below 8.</summary>
    public List<(TopologyInfo Topology, int Orientation)> Pairs(int area, IReadOnlyList<WorldMapSlot> slots, int variant, int orientation)
    {
        var result = new List<(TopologyInfo, int)>();
        if (slots.Count == 0) return result;
        var tops = Choices(_areas, _topologies, area, variant);
        if (tops.Count == 0 || _topologies.I32List(tops[0], 0x1c).Length == 0) return result;
        var req = Required(area, slots);
        if (req.Count == 0) throw new InvalidOperationException($"{_areas.String(area, 0)}: no world-map connection fits the area's (0x141fb4ec0)");
        for (int pass = 0; pass < 3 && result.Count == 0; pass++)
            foreach (int t in tops)
            {
                var info = Info(t);
                var dirs = info.Directions!;
                IEnumerable<int> codes = orientation < 8 ? [orientation]
                    : info.Orientations.Contains(8) ? Enumerable.Range(0, 8) : info.Orientations;
                foreach (int o in codes)
                    if (Fits(req, dirs, o, pass)) result.Add((info, o));
            }
        return result;
    }

    /// <summary>One of <c>0x141fb51b0</c>'s filters: pass 0 <c>0x141fb56d0</c> (every required code turned back by the
    /// orientation's inverse is the direction), 1 <c>0x141fb57c0</c> (or the direction is 8), 2 <c>0x141fb58b0</c> (or the
    /// direction is one of the two codes beside the turned one).</summary>
    public static bool Fits(IReadOnlyList<byte> req, IReadOnlyList<int> dirs, int o, int pass)
    {
        if (o >= 8 || req.Count != dirs.Count) return false;
        int inv = Inverse[o];
        for (int i = 0; i < req.Count; i++)
        {
            byte a = Turn[inv * 9 + Math.Min((int)req[i], 8)];
            int d = dirs[i] & 0xff;
            if (a == d) continue;
            if (pass == 0) return false;
            if (d == 8) continue;
            if (pass == 1) return false;
            if (a >= 8 || d >= 8 || (d != Beside[a * 2] && d != Beside[a * 2 + 1])) return false;
        }
        return true;
    }
}
