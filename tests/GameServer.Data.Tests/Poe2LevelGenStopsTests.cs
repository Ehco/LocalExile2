using System.Buffers.Binary;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>Wave 100's PoE2 level generator parts on made-up tables: the EndgameMaps lookup that replaces the town and
/// area type checks of the league rolls (<c>0x142422bf0</c>) and the generator's +0xb (<c>0x141ffe7a0</c>).</summary>
public class Poe2LevelGenStopsTests
{
    /// <summary>A .datc64 of <paramref name="rows"/> rows of <paramref name="size"/> bytes, filled by <paramref name="fill"/>.</summary>
    static byte[] Dat(int rows, int size, Action<int, byte[]> fill)
    {
        var data = new byte[4 + rows * size + 8];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)rows);
        for (int r = 0; r < rows; r++)
        {
            var row = new byte[size];
            fill(r, row);
            row.CopyTo(data, 4 + r * size);
        }
        data.AsSpan(4 + rows * size).Fill(0xbb);
        return data;
    }

    static AreaInfo Area(int row, bool town = false, int type = 6, ushort hash = 0) =>
        new AreaInfo($"Area{row}", town, [], AreaType: type, Hash16: hash, Poe2: true) { Row = row };

    static readonly byte[] Endgame = Dat(2, 0xf1, (r, b) =>
    {
        BinaryPrimitives.WriteUInt64LittleEndian(b, (ulong)(r == 0 ? 3 : 5));
        b[0xf0] = (byte)(r == 1 ? 1 : 0);
    });

    static readonly byte[] Areas = Dat(8, 0x2e0, (r, b) => b[0x12a] = (byte)(r == 7 ? 1 : 0));

    static byte[]? Read(string path) => path switch
    {
        "Data/Balance/EndgameMaps.datc64" => Endgame,
        "Data/Balance/WorldAreas.datc64" => Areas,
        _ => null,
    };

    [Fact]
    public void Endgame_row_gives_its_flag()
    {
        Assert.Equal(false, Poe2LeagueFeatures.EndgameRow(Area(3), Read));
        Assert.Equal(true, Poe2LeagueFeatures.EndgameRow(Area(5), Read));
        Assert.Null(Poe2LeagueFeatures.EndgameRow(Area(4), Read));
        Assert.Null(Poe2LeagueFeatures.EndgameRow(Area(3), _ => null));
    }

    [Fact]
    public void Endgame_row_with_flag_rolls_nothing_even_outside_towns()
    {
        var rng = new LevelRandom(1) { Log = [] };
        Assert.Empty(Poe2LeagueFeatures.Roll(Area(5), rng, Read));
        Assert.Empty(rng.Log!);
    }

    [Fact]
    public void Generator_flag_b()
    {
        Assert.False(Poe2LeagueFeatures.GeneratorFlagB(Area(3), Read));
        Assert.True(Poe2LeagueFeatures.GeneratorFlagB(Area(3, town: true), Read));
        Assert.True(Poe2LeagueFeatures.GeneratorFlagB(Area(3, type: 0x1f), Read));
        Assert.True(Poe2LeagueFeatures.GeneratorFlagB(Area(3, hash: 0x9d57), Read));
        Assert.True(Poe2LeagueFeatures.GeneratorFlagB(Area(7), Read));
    }
}
