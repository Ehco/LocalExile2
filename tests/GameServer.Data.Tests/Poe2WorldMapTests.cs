using System.Text;
using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>The PoE2 world-map pre-pass and topology filter (<see cref="Poe2WorldMap"/>), against the client's Act 1
/// traces (Steam build 26744644, seed 1; Agents/docs/re/011-level-generation.md §3). No game data in the repository, so the
/// whole pre-pass is checked with the levelgen harness (`lg.ps1 poe2 worldmap`); these pin its pieces.</summary>
public class Poe2WorldMapTests
{
    /// <summary>0x141fb2bb0's instance picks in the traces of G1_town / G1_2 / G1_4 (identical in all three): LCG seeded
    /// with world seed 0 ^ Murmur2(UTF-8 type, 0) (the trace's 'L' records show these seeds), among the instances.</summary>
    [Theory]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinClearfell", 2138353899u, 2, 1)]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinMudBurrow", 727575191u, 5, 1)]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinOldForest", 2324245943u, 2, 0)]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinGrimTangle", 3327740201u, 3, 0)]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinMausoleum", 1698373269u, 4, 3)]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinTomb", 964028818u, 4, 3)]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinVillage", 3576890963u, 2, 1)]
    [InlineData("Metadata/Terrain/WorldMaps/Act1/Objects/MapPinCourtyard", 2794765970u, 3, 1)]
    public void InstancePicksMatchTheClientTraces(string type, uint traceSeed, int count, int picked)
    {
        uint seed = 0 ^ TileHash.Murmur2(Encoding.UTF8.GetBytes(type), 0);
        Assert.Equal(traceSeed, seed);
        Assert.Equal(picked, Poe2WorldMap.LcgBelow(seed, count));
    }

    /// <summary>The topology picks of the traces: the LCG seeded with the first raw draw of seed 1 (1791095845), G1_2
    /// among 1 pair (index 0) and G1_4 among 4 (index 2, oldforest_S_N orientation 1); the propagation picks with world
    /// seed 0 always take index 0.</summary>
    [Fact]
    public void PairPicksMatchTheClientTraces()
    {
        Assert.Equal(0, Poe2WorldMap.LcgBelow(1791095845u, 1));
        Assert.Equal(2, Poe2WorldMap.LcgBelow(1791095845u, 4));
        foreach (int n in new[] { 8, 24, 2, 8, 1, 8, 32, 6, 1, 5, 8, 8, 96, 24, 48, 4 }) Assert.Equal(0, Poe2WorldMap.LcgBelow(0, n));
        var rng = new LevelRandom(1);
        Assert.Equal(2, rng.LcgIndex(rng.Next(uint.MaxValue), 4));
    }

    /// <summary>0x141fb3520's compass codes: straight lines exactly (y up is N), else 0x1421d54e0's sectors.</summary>
    [Theory]
    [InlineData(0, 5, 2)]
    [InlineData(0, -5, 0)]
    [InlineData(5, 0, 1)]
    [InlineData(-5, 0, 3)]
    [InlineData(0, 0, 8)]
    [InlineData(10, 9, 6)]
    [InlineData(-10, 9, 7)]
    [InlineData(10, -9, 5)]
    [InlineData(-10, -9, 4)]
    [InlineData(10, 1, 1)]
    [InlineData(1, 10, 2)]
    [InlineData(-36, -29, 4)]
    [InlineData(-25, -71, 0)]
    public void CompassCodes(int dx, int dy, int code) => Assert.Equal(code, Poe2WorldMap.Code(dx, dy));

    /// <summary>0x142403400 (1.0): a direction 8 takes the free code nearest to the neighbour's place on the ring N, NE,
    /// E, SE, S, SW, W, NW (the first on a tie), avoiding the codes chosen and then those of other slots; the first town
    /// takes only the straight ones.</summary>
    [Theory]
    [InlineData(3, false, new byte[0], new byte[0], 5)]
    [InlineData(3, false, new byte[0], new byte[] { 5 }, 1)]
    [InlineData(3, false, new byte[] { 5 }, new byte[0], 1)]
    [InlineData(3, true, new byte[0], new byte[0], 1)]
    [InlineData(3, true, new byte[0], new byte[] { 1 }, 0)]
    [InlineData(7, false, new byte[0], new byte[] { 0, 1, 2, 3, 4, 5, 6, 7 }, 7)]
    [InlineData(7, true, new byte[0], new byte[] { 0, 1, 2, 3, 4, 5, 6, 7 }, 3)]
    public void FreeCodes(int place, bool town, byte[] taken, byte[] chosen, int code) =>
        Assert.Equal(code, Poe2WorldMap.FreeCode(taken.ToHashSet(), place, town, chosen.ToHashSet()));

    /// <summary>0x141fb51b0's filters on the traces' picks: Clearfell's codes (town S, Mud Burrow N, Grelwood W) fit
    /// felling_S_N_W unturned; the Grelwood's (Clearfell E, Red Vale W, Grim Tangle W, Kalguur NE) fit oldforest_S_N
    /// turned by 1 only once its two 8s count as any (the second pass).</summary>
    [Fact]
    public void FiltersFitTheTracesPicks()
    {
        Assert.True(Poe2WorldMap.Fits([0, 2, 3], [0, 2, 3], 0, 0));
        Assert.False(Poe2WorldMap.Fits([0, 2, 3], [0, 3, 2], 0, 0));
        byte[] grelwood = [1, 3, 3, 6];
        Assert.False(Poe2WorldMap.Fits(grelwood, [0, 2, 8, 8], 1, 0));
        Assert.True(Poe2WorldMap.Fits(grelwood, [0, 2, 8, 8], 1, 1));
        Assert.False(Poe2WorldMap.Fits(grelwood, [0, 2, 8, 8], 0, 1));
        // The third pass takes a code beside the turned one: S (0) fits SW (4) and SE (5).
        Assert.True(Poe2WorldMap.Fits([0], [4], 0, 2));
        Assert.False(Poe2WorldMap.Fits([0], [4], 0, 1));
        Assert.False(Poe2WorldMap.Fits([0], [6], 0, 2));
    }
}
