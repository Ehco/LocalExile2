using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

public class ItemDefenceBaseRollTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(32)]
    public void Armour_preserves_the_roll_and_writes_it_only_on_profiles_that_read_it(byte roll)
    {
        var item = new Item(1, ["Armour"], 0) { DefenceBaseRoll = roll };
        Assert.Equal(roll, item.DefenceBaseRoll);
        byte[] expected = Poe2Build.Is101 ? [1, 0, 0, 0, 0, 0] : [1, 0, 0, 0, 0, 0, roll];
        Assert.Equal(expected, item.Payload());
        Assert.Equal([0, (byte)expected.Length, .. expected], item.Wire());
    }

    [Theory]
    [InlineData(33)]
    [InlineData(255)]
    public void Unrepresentable_server_rolls_are_refused(byte roll)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Item(1, ["Armour"], 0) { DefenceBaseRoll = roll });
    }

    [Fact]
    public void An_item_without_a_defence_roll_defaults_to_the_minimum()
    {
        var item = new Item(1, ["Armour"], 0);
        Assert.Equal(0, item.DefenceBaseRoll);
        Assert.Equal(Poe2Build.Is101 ? Array.Empty<byte>() : [0], item.Payload()[6..]);
    }

    [Fact]
    public void Ordinary_item_mutations_copy_the_defence_roll()
    {
        var before = new Item(1, ["Armour", "Quality"], 0) { DefenceBaseRoll = 16 };
        var after = before with { Quality = 20, Rarity = ItemRarity.Rare };
        Assert.Equal(16, after.DefenceBaseRoll);
        byte[] expected = Poe2Build.Is101 ? [20] : [16, 20];
        Assert.Equal(expected, after.Payload()[6..]);
    }
}
