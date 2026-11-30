namespace GameServer.Data.Terrain.Generation;

/// <summary>The PoE2 client's league feature rolls (Steam build 26744644, <c>0x14200b950</c>, called by the generator
/// <c>0x14200d7c0</c> at <c>0x14200dcac</c>), for an area without area stats (no map mods: every stat the client reads,
/// world +0x130, is 0). Four CoreLeagues rows (0xfe bytes a row) roll, in this order:
/// <list type="number">
/// <item>row 0 Shrines: the count goes to generator +0x188 / +0x189 (the extra room pool's shrine count);</item>
/// <item>row 2 Breach: that many BrequelExpandingEncounter rows (stat 0x60c6 would make it one BrequelHiveEncounter);</item>
/// <item>row 9 StoneCircles: one StoneCircle row (a count above one goes to +0x18b / +0x18c);</item>
/// <item>row 0xb Incursion: that many IncursionEncounter rows, and the area's Incursion2EncounterTilePerArea tile
/// (+0x10, by WorldAreas row +0) into the pool's tile store (generator +0xd0 = pool +0x90; a .tdt by
/// <c>0x141d16bb0</c>, a .tst by <c>0x141d16620</c>).</item>
/// </list>
/// Each count is <c>0x141e311a0</c> over the struct <c>0x141e30a10</c> fills ({chance +0, repeat +4, extra +8,
/// base +0xc, most +0x10}); the roll functor (vtables <c>0x143504478</c> â€¦, slot +0x10 = <c>0x142011fe0</c>) is
/// chance â‰¤ 0 false, â‰¥ 100 true without a draw, else <c>Next(100)</c> below it.</summary>
public static class Poe2LeagueFeatures
{
    // 0x141e30a10's jump table (0x141e30fbc): the WorldAreaLeagueChances offsets of each rolled row's chance and repeat.
    static readonly (int Row, int Chance, int Repeat, string? Feature)[] Rolled =
    [
        (0, 0x24, 0x28, null),
        (2, 0x40, 0, "BrequelExpandingEncounter"),
        (9, 0x64, 0, "StoneCircle"),
        (0xb, 0x68, 0, "IncursionEncounter"),
    ];

    /// <summary>The features of <c>0x14200b950</c> in roll order: "(shrines)" with the shrine count, the rows by id, and
    /// "(pool tile) &lt;path&gt;" for the Incursion tile. Nothing for towns, hideouts (+0x12a), area types 0xf, 0x13, 0x20,
    /// 0x21, 0x23, 0x27 and an area tagged with the Tags row of hash 0x939d55cf.</summary>
    public static List<ExtraTerrainFeatures.Feature> Roll(AreaInfo area, LevelRandom rng, Func<string, byte[]?> read)
    {
        var features = new List<ExtraTerrainFeatures.Feature>();
        RawDat Dat(string name) => new(read($"Data/Balance/{name}.datc64") ?? throw new FileNotFoundException($"Data/Balance/{name}.datc64"));
        // 0x14200b981: 0x140b29e50 opens Data/Balance/EndgameMaps.dat and 0x142422bf0 looks the area up in its index by
        // WorldAreas row (EndgameMaps +0). An area with a row skips every check below: its +0xf0 alone says "no rolls".
        if (EndgameRow(area, read) is { } endgame)
        {
            if (endgame) return features;
        }
        else if (area.IsTown || area.RandomnessDisabled || area.AreaType is 0xf or 0x13 or 0x20 or 0x21 or 0x23 or 0x27) return features;
        else if (area.Row >= 0)
        {
            // 0x14200ba15: WorldAreas +0x133 (count) / +0x13b, Tags rows; Tags +8 the hash.
            var areas = Dat("WorldAreas");
            var tags = Dat("Tags");
            if (areas.RefList(area.Row, 0x133).Any(t => t >= 0 && t < tags.Count && unchecked((uint)tags.I32(t, 8)) == 0x939d55cfu)) return features;
        }
        // 0x14200ba6c: the world's terrain plugins (+0xd0) get vtable +0x18 here; every plugin's +0x18 is the no-op
        // 0x14010c9b0 (TerrainPlugins.md in the wave notes), so nothing happens.
        // Generator +0xb (0x141ffe7a0) skips shrines (0x14200bb42), Breach (0x14200bc47) and Incursion (0x14200be51);
        // StoneCircles roll anyway. Area type 0x27 keeps the Breach, StoneCircle and Incursion features out.
        bool flagB = GeneratorFlagB(area, read);
        bool type27 = area.AreaType == 0x27;
        var leagues = Dat("CoreLeagues");
        foreach (var (row, chanceAt, repeatAt, name) in Rolled)
        {
            if (flagB && row != 9 || type27 && row is 2 or 0xb) continue;
            int count = Count(area, leagues, row, chanceAt, repeatAt, rng);
            if (count == 0) continue;
            if (name is null) { features.Add(new("(shrines)", count)); continue; }
            if (type27) continue;
            // StoneCircle is added once; the rest of its count goes to +0x18b / +0x18c (not used here).
            features.Add(new(name, row == 9 ? 1 : count));
            if (row == 0xb && IncursionTile(area, Dat("Incursion2EncounterTilePerArea"), Dat("SpecialTiles")) is { Length: > 0 } tile)
                features.Add(new(ExtraRoomPool.PoolTile + tile, 1));
        }
        return features;
    }

    /// <summary>The generator's +0xb as its constructor <c>0x141ffe7a0</c> sets it (at <c>0x141ffea23</c>): the area is a
    /// town (WorldAreas +0x14), a hideout (+0x12a), of area type 0xf, 0x1f, 0x20, 0x21 or 0x23, or its HASH16 (+0x2a) is
    /// one of seven listed areas.</summary>
    public static bool GeneratorFlagB(AreaInfo area, Func<string, byte[]?> read)
    {
        if (area.IsTown || area.AreaType is 0xf or 0x1f or 0x20 or 0x21 or 0x23) return true;
        if (area.Hash16 is 0xb5be or 0x3064 or 0x5074 or 0xde57 or 0x91b9 or 0x9d57 or 0xcb44) return true;
        if (area.Row < 0 || read("Data/Balance/WorldAreas.datc64") is not { } data) return area.RandomnessDisabled && area.AreaType != 0x29;
        var t = new RawDat(data);
        return t.Bool(area.Row, 0x12a);
    }

    /// <summary><c>0x142422bf0</c>: the area's EndgameMaps row (+0 WorldAreas), as its +0xf0 flag (the last column,
    /// "no league features"); null when the area has none or the table is missing or too short.</summary>
    public static bool? EndgameRow(AreaInfo area, Func<string, byte[]?> read)
    {
        if (area.Row < 0 || read("Data/Balance/EndgameMaps.datc64") is not { } data) return null;
        var t = new RawDat(data);
        if (t.RowSize <= 0xf0) return null;
        int row = t.Find(r => t.Ref(r, 0) == area.Row);
        return row < 0 ? null : t.Bool(row, 0xf0);
    }

    /// <summary><c>0x141e30a10</c> â†’ <c>0x141e30790</c>, then <c>0x141e311a0</c>, without area stats.</summary>
    static int Count(AreaInfo area, RawDat leagues, int row, int chanceAt, int repeatAt, LevelRandom rng)
    {
        if (row >= leagues.Count) return 0;
        int Field(int at) => at == 0 ? 0 : area.LeagueChance?.Invoke(at) ?? 0;
        // 0x141e30a10: chance = field Ã— (100 + stat 0x3b30) / 100 + stat 0x3b3f; repeat the second field.
        int chance = Field(chanceAt), repeat = Field(repeatAt);
        // 0x141e30790: 0x141e31000 blocks nothing without stats; +0x8e needs a chance; +0xa0 is not rolled here; the most
        // per area (+0x8a) must be above 0. The extra chance (stat at +0x3a) and the base (0x141e30680, stats) are 0.
        if (leagues.Bool(row, 0x8e) && chance <= 0) return 0;
        if (leagues.Bool(row, 0xa0)) return 0;
        int most = Math.Max(0, leagues.I32(row, 0x8a));
        if (most == 0) return 0;
        // chance Ã— (100 + stat +0x4a) Ã— (100 + stat 0x54c0) / 10 000 with every stat 0; +0xb1 set clamps only below.
        chance = leagues.Bool(row, 0xb1) ? Math.Max(0, chance) : Math.Clamp(chance, 0, 100);
        repeat = Math.Clamp(repeat, 0, 100);
        return Rolls(chance, repeat, 0, 0, most, rng);
    }

    /// <summary><c>0x141e311a0</c>: count = base; with a chance, chance / 100 more and one roll at chance % 100 when above
    /// 100, else one roll at it; then (whatever that roll gave) rolls at the repeat chance while they succeed and the count
    /// is below the most; then one roll at the extra chance.</summary>
    public static int Rolls(int chance, int repeat, int extra, int baseCount, int most, LevelRandom rng)
    {
        bool Roll(int c) => c > 0 && (c >= 100 || rng.Next(100u) < (uint)c);
        uint count = (uint)baseCount;
        if (chance != 0)
        {
            if ((uint)chance > 100)
            {
                count += (uint)chance / 100;
                if (Roll(chance % 100)) count++;
            }
            else if (Roll(chance)) count++;
            if (repeat != 0 && count < (uint)most)
                while (Roll(repeat) && ++count < (uint)most) { }
        }
        if (extra != 0 && Roll(extra)) count++;
        return (int)count;
    }

    /// <summary><c>0x14200bf3c</c>: the area's row of Incursion2EncounterTilePerArea (WorldAreas +0, tile +0x10); without
    /// one, SpecialTiles row 3 (DefaultIncursion, +8 the tile; <c>0x14163cd40</c> reads Data/Balance/SpecialTiles.dat and
    /// takes nothing when it has 3 rows or fewer).</summary>
    static string IncursionTile(AreaInfo area, RawDat table, RawDat special)
    {
        int row = table.Find(r => table.Ref(r, 0) == area.Row);
        if (row >= 0) return table.String(row, 0x10);
        return special.Count > 3 ? special.String(3, 8) : "";
    }
}
