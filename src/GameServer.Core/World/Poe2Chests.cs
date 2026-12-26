using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 chests and breakable containers of an area (PORTING-POE2.md, wave 68), from data/poe2/chests.json
/// (scripts/re/poe2/chests.py: the Chests rows and the captured .ot types with a Chest component, and ChestClusters).
/// Where they come from:
/// <list type="bullet">
/// <item><b>The level</b>: an .arm room line or a tile's .tmd record whose type is a chest. Clearfell's capture has one,
/// <c>Metadata/Terrain/Gallows/Act1/1_2/Objects/CampsiteChest</c> ("Abandoned Stash", room <c>campsite_03.arm</c>);
/// the Grelwood's the HagCauldron (left out: its .ot and its InheritsFrom disagree, see chests.json "ambiguous"). Act 1
/// tiles hold a few more as .tmd records (the Grim Tangle's boulders, the canopy's wicker baskets and Ezomyte chests),
/// which the capture does not record (it hooks room lines only) and the generator will give
/// (<see cref="FromLevel"/>).</item>
/// <item><b>Scattered by the server</b>: no table ties a chest or a ChestClusters row to an area (WorldAreas, MonsterPacks
/// and Environments have no such column; the woods' .ddt doodad tables hold no chest), so the real server picks them
/// itself. Ours (<see cref="Scatter"/>): the area's <see cref="Pools"/>, one chest per <see cref="CellsPerChest"/> and
/// one breakable cluster per <see cref="CellsPerCluster"/> walkable cells, on open ground away from the arrival and the
/// exits.</item>
/// </list>
/// </summary>
public static class Poe2Chests
{
    public const string DefaultPath = "data/poe2/chests.json";

    /// <summary>A chest type as chests.py writes it.</summary>
    public sealed record ChestType(string Id, string[] Components, string? Model = null, string? Name = null, int? Row = null,
        int Drops = 1, bool Breakable = false, int MinLevel = 0, int MaxLevel = 100, string? Effects = null, string? Rarity = null,
        int ObjectSize = 1, bool OpensDestroys = false, JsonElement[][]? SharedStates = null, string[]? Ambiguous = null,
        JsonElement[][]? QuestFlagStates = null)
    {
        public IReadOnlyList<(string Name, int Value)> States =>
            [.. (SharedStates ?? []).Select(s => (s[0].GetString()!, s[1].GetInt32()))];

        /// <summary>The .ot chain's per_player_quest_flag_state_&lt;state&gt;_&lt;value&gt; rules (chests.py's
        /// "questFlagStates", written since 2026-12-03), or <see cref="KnownRules"/> for a file written before.</summary>
        public IReadOnlyList<(string State, int Value, string Flag)> Rules =>
            QuestFlagStates is { } rules ? [.. rules.Select(r => (r[0].GetString()!, r[1].GetInt32(), r[2].GetString()!))]
            : KnownRules.GetValueOrDefault(Id) ?? [];
    }

    /// <summary>The quest-flag state rules of the Act 1 chests that have one, for a chests.json written before
    /// "questFlagStates": Una's Lute Box (<c>Metadata/Chests/QuestChests/Una/Lutebox.ot</c>:
    /// <c>per_player_quest_flag_state_open_1 = "UnaLuteQuestDeliveredLute"</c>). The camp's and the Blacksmith's
    /// <c>open</c> (CampsiteChest.ot, BlacksmithChest.ot) are <c>define_shared_checkpoint_state</c>s with no rule.</summary>
    public static readonly IReadOnlyDictionary<string, (string State, int Value, string Flag)[]> KnownRules =
        new Dictionary<string, (string, int, string)[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Metadata/Chests/QuestChests/Una/Lutebox"] = [("open", 1, "UnaLuteQuestDeliveredLute")],
        };

    /// <summary>A ChestClusters row: between Min and Max of its chests (by weight, equal without), within Spread cells.</summary>
    public sealed record Cluster(string Id, string[] Chests, int[]? Weights = null, int Min = 1, int Max = 1, int Spread = 8);

    public sealed record Table(IReadOnlyDictionary<string, ChestType> Types, IReadOnlyDictionary<string, Cluster> Clusters)
    {
        public static readonly Table Empty = new(new Dictionary<string, ChestType>(), new Dictionary<string, Cluster>());
    }

    sealed record File_(ChestType[] Types, Cluster[] Clusters);

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The table, or <see cref="Table.Empty"/> without the file.</summary>
    public static Table Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Table.Empty;
        var f = JsonSerializer.Deserialize<File_>(File.ReadAllText(path), JsonOptions);
        return f is null ? Table.Empty : Parse(f.Types, f.Clusters);
    }

    public static Table Parse(IEnumerable<ChestType> types, IEnumerable<Cluster> clusters) => new(
        types.GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase),
        clusters.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First()));

    /// <summary>The chest of a type at a cell: its model the placed one when given, else the type's.</summary>
    public static ChestObjectPoe2 Of(ChestType type, int x, int y, float rotation = 0, string? model = null, byte rarity = 0) =>
        new(type.Id, x, y, type.Components, rotation, model ?? type.Model)
        {
            Breakable = type.Breakable, Drops = Math.Max(0, type.Drops), ObjectSize = Math.Max(1, type.ObjectSize),
            States = type.States, StateDefaults = type.States, Rarity = rarity, StateRules = type.Rules,
        };

    /// <summary>A type's own rarity: Magic 1, Rare 2 (the .ot's Chest rarity), a *MagicAndRare row magic or rare (70/30,
    /// ours), else normal.</summary>
    public static byte RarityOf(ChestType type, Random random) => type.Rarity?.ToLowerInvariant() switch
    {
        "magic" => 1,
        "rare" => 2,
        "magicorrare" => (byte)(random.Next(100) < 70 ? 1 : 2),
        _ => 0,
    };

    /// <summary>Whether the server writes chests of this type: its components are known, and its .ot does not disagree
    /// with its InheritsFrom (HagCauldron).</summary>
    public static bool Writable(ChestType type) => ChestObjectPoe2.CanSerialize(type.Components) && type.Ambiguous is null;

    /// <summary>The level's chests: the placed objects (a capture's room lines, or the generator's room and tile objects)
    /// whose type is a writable chest; one note per type left out.</summary>
    public static List<ChestObjectPoe2> FromLevel(IReadOnlyList<Poe2Areas.PlacedObject> objects, Table table, Random random,
        List<string>? notes = null)
    {
        var placed = new List<ChestObjectPoe2>();
        var skipped = new HashSet<string>();
        foreach (var o in objects)
        {
            if (!table.Types.TryGetValue(o.Type, out var t)) continue;
            if (!Writable(t))
            {
                if (skipped.Add(t.Id)) notes?.Add(t.Ambiguous is not null
                    ? $"{t.Id}: its .ot ({string.Join(", ", t.Ambiguous)}) and InheritsFrom disagree; left out"
                    : $"{t.Id}: components {string.Join(", ", t.Components)} not written");
                continue;
            }
            placed.Add(Of(t, o.X, o.Y, o.Rotation, o.Model, RarityOf(t, random)) with { Height = o.Height, Pose = o.Pose });
        }
        return placed;
    }

    /// <summary>A room of the generated level (cells), to scatter in: the generator's .arm rooms when it gives them.</summary>
    public sealed record Room(int X, int Y, int Width, int Height);

    /// <summary>An area's scatter pool (ours): the chests clicked open, and the breakable clusters.</summary>
    public sealed record Pool(IReadOnlyList<string> Chests, IReadOnlyList<string> Clusters);

    /// <summary>The Act 1 outdoor pool: the mossy chests and trunks (their *MagicAndRare twins one time in five), the
    /// mossy boulders and the green Ezomyte figurines (ChestClusters MossyBoulders, FigurineGreen). Ours: no table names
    /// what spawns where.</summary>
    public static readonly Pool Woods = new(
        ["Metadata/Chests/MossyChest11", "Metadata/Chests/MossyChest13", "Metadata/Chests/MossyChest14", "Metadata/Chests/MossyChest17",
         "Metadata/Chests/MossyChest20", "Metadata/Chests/MossyChest21", "Metadata/Chests/MossyChest26"],
        ["MossyBoulders", "FigurineGreen"]);

    /// <summary>The pools by WorldAreas Id (towns and areas not listed get no scattered chests).</summary>
    public static readonly IReadOnlyDictionary<string, Pool> Pools = new Dictionary<string, Pool>
    {
        ["G1_2"] = Woods, ["G1_4"] = Woods, ["G1_5"] = Woods, ["G1_6"] = Woods, ["G1_7"] = Woods,
    };

    /// <summary>Walkable cells per scattered chest and per breakable cluster, and the bounds of the counts (ours).</summary>
    public const int CellsPerChest = 100000, CellsPerCluster = 40000, MaximumChests = 8, MaximumClusters = 16;

    /// <summary>How far a scattered chest stays from the arrival and the exits, and from another one (cells).</summary>
    public const int ClearOfArrival = 40, ClearOfChests = 20;

    /// <summary>The chance (percent) of a scattered chest being its *MagicAndRare twin (ours).</summary>
    public const int MagicTwinPercent = 20;

    /// <summary>Scatters an area's pool over its walkable ground (inside <paramref name="rooms"/> when given): chests and
    /// breakable clusters, clear of <paramref name="clear"/> (the arrival, the exits) and of <paramref name="taken"/>
    /// (the level's own chests, the monsters).</summary>
    public static List<ChestObjectPoe2> Scatter(Pool pool, Table table, Func<int, int, bool> walkable, int width, int height,
        int walkableCells, IReadOnlyList<(int X, int Y)> clear, Random random, IReadOnlyList<Room>? rooms = null,
        IReadOnlyList<(int X, int Y)>? taken = null)
    {
        var placed = new List<ChestObjectPoe2>();
        if (width <= 0 || height <= 0) return placed;
        var others = new List<(int X, int Y)>(taken ?? []);
        var chestTypes = pool.Chests.Select(id => table.Types.GetValueOrDefault(id)).OfType<ChestType>().Where(Writable).ToList();
        var clusters = pool.Clusters.Select(id => table.Clusters.GetValueOrDefault(id)).OfType<Cluster>().ToList();

        (int X, int Y)? Spot(int radius, int clearOfOthers)
        {
            for (int tries = 0; tries < 400; tries++)
            {
                (int X, int Y) c;
                if (rooms is { Count: > 0 })
                {
                    var r = rooms[random.Next(rooms.Count)];
                    c = (r.X + random.Next(Math.Max(1, r.Width)), r.Y + random.Next(Math.Max(1, r.Height)));
                }
                else c = (random.Next(width), random.Next(height));
                if (!Open(walkable, c, radius) || clear.Any(p => Near(p, c, ClearOfArrival)) || others.Any(p => Near(p, c, clearOfOthers)))
                    continue;
                return c;
            }
            return null;
        }

        int chests = chestTypes.Count == 0 ? 0 : Math.Clamp(walkableCells / CellsPerChest, 1, MaximumChests);
        for (int i = 0; i < chests; i++)
        {
            if (Spot(2, ClearOfChests) is not { } c) break;
            var type = chestTypes[random.Next(chestTypes.Count)];
            if (random.Next(100) < MagicTwinPercent && table.Types.GetValueOrDefault(type.Id + "MagicAndRare") is { } twin && Writable(twin))
                type = twin;
            placed.Add(Of(type, c.X, c.Y, (float)(random.NextDouble() * Math.Tau), rarity: RarityOf(type, random)));
            others.Add(c);
        }
        int count = clusters.Count == 0 ? 0 : Math.Clamp(walkableCells / CellsPerCluster, 1, MaximumClusters);
        for (int i = 0; i < count; i++)
        {
            var cluster = clusters[random.Next(clusters.Count)];
            var members = cluster.Chests.Select(id => table.Types.GetValueOrDefault(id)).OfType<ChestType>().Where(Writable).ToList();
            if (members.Count == 0 || Spot(2, ClearOfChests) is not { } c) continue;
            others.Add(c);
            int n = random.Next(Math.Max(1, cluster.Min), Math.Max(cluster.Min, cluster.Max) + 1);
            int spread = Math.Clamp(cluster.Spread / 2, 2, 8);
            for (int m = 0, tries = 0; m < n && tries < n * 30; tries++)
            {
                var at = (X: c.X + random.Next(-spread, spread + 1), Y: c.Y + random.Next(-spread, spread + 1));
                if (!Open(walkable, at, 1) || placed.Any(p => Math.Abs(p.GridX - at.X) < 2 && Math.Abs(p.GridY - at.Y) < 2)) continue;
                var type = Pick(members, cluster, random);
                placed.Add(Of(type, at.X, at.Y, (float)(random.NextDouble() * Math.Tau), rarity: RarityOf(type, random)));
                m++;
            }
        }
        return placed;
    }

    static ChestType Pick(IReadOnlyList<ChestType> members, Cluster cluster, Random random)
    {
        // Weights line up with the cluster's chest list; a member left out (not writable) loses its weight.
        var weights = members.Select(t => cluster.Weights is { Length: > 0 } w && Array.IndexOf(cluster.Chests, t.Id) is int k && k >= 0 && k < w.Length
            ? Math.Max(0, w[k]) : 1).ToList();
        int total = weights.Sum();
        if (total <= 0) return members[random.Next(members.Count)];
        int roll = random.Next(total);
        for (int i = 0; i < members.Count; i++)
            if ((roll -= weights[i]) < 0) return members[i];
        return members[^1];
    }

    static bool Open(Func<int, int, bool> walkable, (int X, int Y) c, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
                if (!walkable(c.X + dx, c.Y + dy)) return false;
        return true;
    }

    static bool Near((int X, int Y) a, (int X, int Y) b, int distance) =>
        (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y) < (long)distance * distance;

    /// <summary>An area's chests: the level's (<see cref="FromLevel"/>), then the pool scattered round them
    /// (<see cref="Scatter"/>) when the area has one and a walk map. The entry point for the captures now and for the
    /// generator's room and tile objects (with its rooms) later.</summary>
    public static List<ChestObjectPoe2> InArea(string areaId, IReadOnlyList<Poe2Areas.PlacedObject> objects, Table table,
        Func<int, int, bool>? walkable, int width, int height, int walkableCells, IReadOnlyList<(int X, int Y)> clear, Random random,
        IReadOnlyList<Room>? rooms = null, IReadOnlyList<(int X, int Y)>? taken = null, List<string>? notes = null, bool scatter = true)
    {
        var chests = FromLevel(objects, table, random, notes);
        if (scatter && walkable is not null && Pools.TryGetValue(areaId, out var pool))
            chests.AddRange(Scatter(pool, table, walkable, width, height, walkableCells, clear, random, rooms,
                [.. taken ?? [], .. chests.Select(c => (c.GridX, c.GridY))]));
        return chests;
    }
}
