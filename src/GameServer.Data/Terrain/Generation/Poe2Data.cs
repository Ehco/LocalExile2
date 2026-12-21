using GameServer.Core.Protocol;

namespace GameServer.Data.Terrain.Generation;

/// <summary>PoE2 terrain tables under Data/Balance. The offsets from the 0.5.5f tables were checked
/// against the Act 1 rows. Hideouts and area type 0x29 disable randomness.</summary>
public static class Poe2Data
{
    /// <summary>The topology variant of a plain load is 57 in 0.5.5 and 58 in 1.0.0.</summary>
    public static int DefaultVariant => Poe2Build.Is100 ? 58 : 57;

    /// <summary>Resolve short table paths under Data/Balance and keep other paths unchanged.</summary>
    public static string Path(string path) =>
        path.StartsWith("Data/", StringComparison.OrdinalIgnoreCase) && path.IndexOf('/', 5) < 0
            && path.EndsWith(".datc64", StringComparison.OrdinalIgnoreCase)
            ? "Data/Balance/" + path[5..]
            : path;

    // WorldAreas (row 0x2e0). Area types include towns (1), campaign areas (2), hideouts (3),
    // Sanctum (0x1d), login (0x20), world maps (0x21) and atlas hideouts (0x29).
    const int AreaIsTown = 0x14, AreaHash16 = 0x2a, AreaTopologies = 0x60, AreaIsMap = 0xdc, AreaIsHideout = 0x12a,
        AreaType = 0x1b4, AreaLeagueChances = 0x20e;

    const int TopologyGraph = 8, TopologyOrientations = 0x2c, TopologyVariant = 0x40;

    /// <summary>Read topology and sub-area data without the league tables.
    /// Use <see cref="Poe2Level.LoadArea"/> for full generation.</summary>
    public static AreaInfo LoadArea(Func<string, byte[]?> read, string areaId, int level)
    {
        RawDat Dat(string name) => new(read(Path($"Data/{name}.datc64")) ?? throw new FileNotFoundException($"Data/Balance/{name}.datc64"));
        var areas = Dat("WorldAreas");
        var topologies = Dat("Topologies");
        int row = areas.Find(r => areas.String(r, 0) == areaId);
        if (row < 0) throw new ArgumentException($"no WorldAreas row {areaId}");
        List<TopologyInfo> Tops(int r) => areas.RefList(r, AreaTopologies)
            .Select(t => new TopologyInfo(topologies.String(t, TopologyGraph), topologies.I32List(t, TopologyOrientations),
                topologies.I32(t, TopologyVariant))).ToList();
        return new AreaInfo(areaId, areas.Bool(row, AreaIsTown), Tops(row), areas.Bool(row, AreaIsHideout) || areas.I32(row, AreaType) == 0x29, areas.U16(row, AreaHash16),
            areas.Bool(row, AreaIsMap), areas.I32(row, AreaType), level,
            SubArea: id => areas.Find(r => areas.String(r, 0) == id) is var r and >= 0 ? Tops(r) : null,
            SubAreaRow: r => r < areas.Count ? Tops(r) : null)
        { DefaultVariant = DefaultVariant };
    }

    /// <summary>The area's WorldAreaLeagueChances row (+0x20e), -1 for none; for the feature-roll port.</summary>
    public static int LeagueChancesRow(Func<string, byte[]?> read, string areaId)
    {
        var areas = new RawDat(read(Path("Data/WorldAreas.datc64")) ?? throw new FileNotFoundException("Data/Balance/WorldAreas.datc64"));
        int row = areas.Find(r => areas.String(r, 0) == areaId);
        return row < 0 ? -1 : areas.Ref(row, AreaLeagueChances);
    }
}
