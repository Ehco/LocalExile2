namespace GameServer.Data.Terrain.Generation;

/// <summary>PoE2 terrain features selected before layout. League rolls consume the same RNG as the layout.</summary>
public static class ExtraTerrainFeatures
{
    public sealed record Feature(string Name, int Count);

    /// <summary>Shrines, Breach, Stone Circles and Incursion use the game's league tables.
    /// Without tables a nonzero chance must stop generation to avoid drifting the RNG.</summary>
    public static List<Feature> Roll(AreaInfo area, LevelRandom rng)
    {
        if (area.IsTown || area.RandomnessDisabled || area.AreaType is 0xf or 0x13 or 0x20 or 0x21 or 0x23 or 0x27) return [];
        int Chance(int at) => area.LeagueChance?.Invoke(at) ?? 0;
        if (area.Read is { } read) return Poe2LeagueFeatures.Roll(area, rng, read);
        foreach (int at in (int[])[0x24, 0x28, 0x40, 0x64, 0x68])
            if (Chance(at) != 0)
                throw new NotSupportedException($"PoE2 extra terrain features: {area.Id} has league chance +0x{at:x} = {Chance(at)} and no tables to roll them");
        return [];
    }
}
