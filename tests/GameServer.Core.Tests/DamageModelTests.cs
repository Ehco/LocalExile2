using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class DamageModelTests
{
    [Theory]
    [InlineData(0, 4, true)]
    [InlineData(0, 5, false)]
    [InlineData(50, 49, true)]
    [InlineData(50, 50, false)]
    [InlineData(100, 99, true)]
    public void The_hit_roll_must_be_below_the_clamped_chance(int chance, int roll, bool expected) =>
        Assert.Equal(expected, DamageModel.Hits(chance, roll));
}
