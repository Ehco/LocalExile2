using System.Buffers.Binary;
using System.Text;
using GameServer.Core.Protocol;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>The level generator's PoE2 pieces (PoE2 Steam build 26744644, Agents/docs/re/011-level-generation.md §2,
/// §3, §3b, §6): the RNG and the tile hash are the PoE1 client's, the topology variants and the extra terrain features
/// are not.</summary>
public class LevelGenerationPoe2Tests
{
    [Fact]
    public void Seed1DrawsAreStdMt19937()
    {
        // The PoE2 client seeds TLS +0x20190's mt19937 with the area seed (0x141faad90, standard init_genrand) and draws
        // with MSVC's operator() (0x140a65f30). Reference: numpy's legacy RandomState(1), an independent init_genrand.
        uint[] expected = [1791095845, 4282876139, 3093770124, 4005303368, 491263, 550290313, 1298508491, 4290846341, 630311759, 1013994432];
        var r = new LevelRandom(1);
        Assert.Equal(expected, expected.Select(_ => r.NextRaw()).ToArray());
    }

    [Fact]
    public void TopologyPickOfSeed1()
    {
        // 0x142007e70 → 0x14102ec20: Next(0xffffffff) (no rejection: only 0xffffffff is) seeds the LCG; the index takes
        // bit-length(n − 1) bits per try, the orientation 10 bits from the same seed. Values from an independent model
        // of the two functions (the levelgen2 notes).
        Assert.Equal(17, new LevelRandom(1).PickIndex(18));
        Assert.Equal(6, new LevelRandom(1).PickIndex(12));
        Assert.Equal(2, new LevelRandom(1).PickIndex(4));
        var (index, orientation) = new LevelRandom(1).PickIndexAndOrientation(12, LevelRandom.OrientationMask([0, 1, 2, 3]));
        Assert.Equal((6, 2), (index, orientation));
        Assert.Equal(6, new LevelRandom(1).PickIndexAndOrientation(12, LevelRandom.OrientationMask([4, 5, 6, 7])).Orientation);
    }

    [Fact]
    public void AreaType0x21SeedsTheLcgWithTheAreaSeed()
    {
        // 0x142007e70: for area type 0x21 the LCG seed is the area seed (params +0), and the MT does not draw.
        var r = new LevelRandom(1);
        var withSeed = r.PickIndexAndOrientation(18, _ => 0xff, lcgSeed: 1);
        Assert.Equal(0, r.Draws);
        var drawn = new LevelRandom(1).PickIndexAndOrientation(18, _ => 0xff);
        Assert.Equal((6, 6), withSeed);
        Assert.Equal(17, drawn.Index);
    }

    static AreaInfo Poe2Area(string id = "G1_2", bool town = false, int type = 2, Func<int, int>? chance = null,
        params TopologyInfo[] tops) =>
        new(id, town, tops.Length == 0 ? [new TopologyInfo("a.tgr", [0], 1)] : tops, AreaType: type, LeagueChance: chance, Poe2: true);

    [Fact]
    public void Poe2VariantFallsBackToTheClientDefaultThenOne()
    {
        // Clearfell has no default topology, so 0x141feebb0 retries with 1.
        TopologyInfo[] tops = [new("plain1.tgr", [0], 1), new("league.tgr", [0], 54), new("plain2.tgr", [0], 1)];
        var choices = LevelGenerator.Choices(Poe2Area(tops: tops), AreaInfo.Poe2DefaultVariant);
        Assert.Equal(["plain1.tgr", "plain2.tgr"], choices.Select(c => c.Graph));
        Assert.Equal(["league.tgr"], LevelGenerator.Choices(Poe2Area(tops: tops), 54).Select(c => c.Graph));
        // An unavailable variant falls back to the selected build's graphs before variant 1.
        int expected = Poe2Build.Is100 ? 58 : 57;
        Assert.Equal(expected, Poe2Level.DefaultVariant);
        TopologyInfo[] mixed = [new("a.tgr", [0], 57), new("b.tgr", [0], 58), new("plain.tgr", [0], 1)];
        var area = Poe2Area(tops: mixed);
        Assert.Equal(expected, area.DefaultVariant);
        Assert.Equal(expected, Assert.Single(LevelGenerator.Choices(area, 99)).Variant);
        // PoE1 keeps 60 as the fallback.
        var poe1 = new AreaInfo("1_1_2", false, [new TopologyInfo("x.tgr", [0], 60), new TopologyInfo("y.tgr", [0], 57)]);
        Assert.Equal(["x.tgr"], LevelGenerator.Choices(poe1, 1).Select(c => c.Graph));
    }

    [Fact]
    public void Poe2ExtraTerrainFeaturesDrawNothingInAct1()
    {
        // Act 1's WorldAreaLeagueChances rows have 0 at +0x24/+0x28/+0x40/+0x64/+0x68 (their 100s are at +0x6c/+0x70,
        // Expedition and Ritual, which 0x14200b950 does not roll).
        var rng = new LevelRandom(1);
        Assert.Empty(ExtraTerrainFeatures.Roll(Poe2Area(chance: at => at is 0x6c or 0x70 ? 100 : at == 0x14 ? 4 : 0), rng));
        Assert.Equal(0, rng.Draws);
        // A nonzero chance is not ported: it throws instead of drawing differently from the client.
        Assert.Throws<NotSupportedException>(() => ExtraTerrainFeatures.Roll(Poe2Area(chance: at => at == 0x40 ? 5 : 0), new LevelRandom(1)));
        // Towns and the skipped area types roll nothing whatever their chances.
        Assert.Empty(ExtraTerrainFeatures.Roll(Poe2Area(town: true, type: 1, chance: _ => 50), new LevelRandom(1)));
        Assert.Empty(ExtraTerrainFeatures.Roll(Poe2Area(type: 0x27, chance: _ => 50), new LevelRandom(1)));
    }

    [Fact]
    public void ClientWideStringMurmurIsTheByteMurmurOfUtf16()
    {
        // 0x14041bf90 (the .tdt path hash in 0x141d21350): seed ^ 2·length, two UTF-16 units per step, an odd last
        // unit as a 2-byte tail. It equals TileHash.Murmur2 over the string's UTF-16 bytes, for even and odd lengths.
        foreach (string s in new[] { "", "a", "ab", "Metadata/Terrain/Gallows/Act1/1_town_ExileEncampment/x.tdt", "abc" })
            Assert.Equal(ClientWide(s, 0xf36b12), TileHash.Murmur2(Encoding.Unicode.GetBytes(s), 0xf36b12));
    }

    static uint ClientWide(string s, uint seed)
    {
        const uint m = 0x5bd1e995;
        uint h = (uint)(2 * s.Length) ^ seed;
        int n = s.Length, i = 0;
        for (; n >= 2; n -= 2, i += 2)
        {
            uint k = s[i] | (uint)s[i + 1] << 16;
            k *= m;
            k = (k >> 24 ^ k) * m;
            h = h * m ^ k;
        }
        if (n == 1) h = (s[i] ^ h) * m;
        h = (h >> 13 ^ h) * m;
        return h >> 15 ^ h;
    }

    [Fact]
    public void Poe2RowsReadAtTheClientsOffsets()
    {
        // A WorldAreas row and a Topologies row laid out as the PoE2 tables are (row sizes 0x2e0 / 0x44): the offsets
        // LoadPoe2 reads are the ones the PoE2 client reads (0x141feebb0: +0x60 list, +0x40 variant; 0x142007e70: +0x2c
        // orientation list; 0x14200d7c0: +0x12a, +0x1b4).
        var areas = Table(0x2e0, (row, var) =>
        {
            Str(row, var, 0, "G1_2");
            BinaryPrimitives.WriteUInt16LittleEndian(row.AsSpan(0x2a), 39029);
            List(row, var, 0x60, 16, [0]);
            BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(0x1b4), 2);
            BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(0x20e), 0xfefefefefefefefe);
        });
        var topologies = Table(0x44, (row, var) =>
        {
            Str(row, var, 8, "Metadata/Terrain/Gallows/Act1/1_2/Graphs/felling_S_N_W.tgr");
            List(row, var, 0x1c, 4, [0, 2, 3]);
            List(row, var, 0x2c, 4, [0]);
            BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(0x40), 1);
        });
        var area = AreaInfo.LoadPoe2(p => p switch
        {
            "Data/Balance/WorldAreas.datc64" => areas,
            "Data/Balance/Topologies.datc64" => topologies,
            _ => null,
        }, "G1_2", 2);
        Assert.True(area.Poe2);
        Assert.False(area.IsTown);
        Assert.False(area.RandomnessDisabled);
        Assert.Equal(2, area.AreaType);
        Assert.Equal((ushort)39029, area.Hash16);
        var t = Assert.Single(area.Topologies);
        Assert.EndsWith("felling_S_N_W.tgr", t.Graph);
        Assert.Equal([0], t.Orientations);
        Assert.Equal(1, t.Variant);
        Assert.Equal([0, 2, 3], t.Directions!);
    }

    [Fact]
    public void EdgeWigglePointKeepsTheModThirteenStep()
    {
        // The edge tiling's wiggle point (0x1420c7520 calls 0x1421a6f80 for a wiggling .et with no tile beside the
        // cell): PoE1's 0x140df93f0, ((y·0x7bb + side·0x10a3 + x·0x337) mod 13) mod 3, sides 1 and 2 mirrored from the
        // neighbour's 3 and 0. Clearfell seed 1's woods.et cells then match the client's draws and tile hash. Side 3
        // at (0, 0) tells the steps apart: 12777 mod 13 = 11 → 2 (point 7), where mod 3 alone gives 0 (point 1).
        var point = typeof(LevelRandom).Assembly.GetType("GameServer.Data.Terrain.Generation.DungeonTiler")!
            .GetMethod("WigglePoint", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        byte At(int x, int y, int side, int size) => (byte)point.Invoke(null, [x, y, side, size])!;
        Assert.Equal(1, At(0, 0, 0, 3));
        Assert.Equal(7, At(0, 0, 3, 3));
        // Side 1 is the right-hand neighbour's side 3 seen from the other side: 3·size − p − 1.
        foreach (var (x, y) in new[] { (0, 0), (9, 21), (33, 6) })
        {
            Assert.Equal(3 * 3 - 1 - At(x + 3, y, 3, 3), At(x, y, 1, 3));
            Assert.Equal(3 * 3 - 1 - At(x, y + 3, 0, 3), At(x, y, 2, 3));
        }
    }

    // A one-row .datc64: u32 count, the row, then the variable section (8 × 0xbb, then strings and lists).
    static byte[] Table(int rowSize, Action<byte[], List<byte>> fill)
    {
        var row = new byte[rowSize];
        var var = new List<byte>(Enumerable.Repeat((byte)0xbb, 8));
        fill(row, var);
        return [.. BitConverter.GetBytes(1), .. row, .. var];
    }

    static void Str(byte[] row, List<byte> var, int at, string s)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(at), (ulong)var.Count);
        var.AddRange(Encoding.Unicode.GetBytes(s + "\0"));
    }

    static void List(byte[] row, List<byte> var, int at, int size, int[] values)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(at), (ulong)values.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(at + 8), (ulong)var.Count);
        foreach (int v in values)
        {
            var b = new byte[size];
            BinaryPrimitives.WriteInt32LittleEndian(b, v);
            var.AddRange(b);
        }
    }
}
