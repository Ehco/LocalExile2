using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>Wave 91's PoE2 level generator parts on made-up input: the league feature count (<c>0x141e311a0</c>) and
/// its draws (the end-to-end run over every area is `lg.ps1 poe2 census`).</summary>
public class Poe2LeagueFeatureTests
{
    static (int Count, List<(char Kind, uint Arg, uint Result)> Draws) Roll(int chance, int repeat, int extra, int baseCount, int most, uint seed = 1)
    {
        var rng = new LevelRandom(seed) { Log = [] };
        int count = Poe2LeagueFeatures.Rolls(chance, repeat, extra, baseCount, most, rng);
        return (count, rng.Log!);
    }

    [Fact]
    public void No_chance_draws_nothing()
    {
        var (count, draws) = Roll(0, 50, 0, 0, 10);
        Assert.Equal(0, count);
        Assert.Empty(draws);
    }

    [Fact]
    public void A_sure_chance_counts_without_a_draw()
    {
        // Interlude 3: Incursion +0x68 = 100, no repeat, most 1.
        var (count, draws) = Roll(100, 0, 0, 0, 1);
        Assert.Equal(1, count);
        Assert.Empty(draws);
    }

    [Fact]
    public void A_chance_above_100_counts_its_hundreds_and_rolls_the_rest()
    {
        var (count, draws) = Roll(250, 0, 0, 0, 10);
        Assert.Single(draws);
        Assert.Equal(('n', 100u), (draws[0].Kind, draws[0].Arg));
        Assert.Equal(draws[0].Result < 50 ? 3 : 2, count);
        // A whole hundred leaves a roll at 0: no draw.
        Assert.Equal((3, 0), (Roll(300, 0, 0, 0, 10).Count, Roll(300, 0, 0, 0, 10).Draws.Count));
    }

    [Fact]
    public void The_repeat_rolls_follow_whatever_the_first_roll_gave_up_to_the_most()
    {
        // Shrines: chance 12, repeat 100 and most 10: one roll, then sure repeats until the most.
        var (count, draws) = Roll(12, 100, 0, 0, 10);
        Assert.Single(draws);
        Assert.Equal(10, count);
        // A repeat roll that fails ends them; every draw is Next(100).
        for (uint seed = 1; seed < 40; seed++)
        {
            var (c, d) = Roll(50, 50, 0, 0, 3, seed);
            Assert.All(d, x => Assert.Equal(100u, x.Arg));
            int expected = d[0].Result < 50 ? 1 : 0, i = 1;
            while (expected < 3 && i < d.Count && d[i].Result < 50) { expected++; i++; }
            Assert.Equal(expected, c);
        }
    }

    [Fact]
    public void The_extra_chance_rolls_last_and_the_base_adds()
    {
        var (count, draws) = Roll(0, 0, 100, 2, 10);
        Assert.Equal(3, count);
        Assert.Empty(draws);
    }
}