using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

public class Poe2WireIdsTests
{
    private static readonly Poe2WireIds Shifted = Poe2WireIds.Parse("9b:1, 2f0:3");

    [Theory]
    [InlineData(0x0e, 0x13)]
    [InlineData(0x11, 0x16)]
    [InlineData(0x5a, 0x65)]
    [InlineData(InstanceNpcsPoe2.RewardPickId, 0xb6)]
    [InlineData(0xa9, 0xb8)]
    [InlineData(0xaa, 0xb9)]
    [InlineData(0xad, 0xba)]
    [InlineData(0xae, 0xbb)]
    [InlineData(0xe8, 0xf6)]
    [InlineData(0x14a, 0x15c)]
    [InlineData(0x2db, 0x2fc)]
    [InlineData(0x2f4, 0x318)]
    [InlineData(0x2f7, 0x31b)]
    public void One_point_zero_handles_both_insertions_and_removals(ushort id, ushort wire)
    {
        Assert.Equal(wire, Poe2WireIds.Client100.ToWire(id));
        Assert.True(Poe2WireIds.Client100.TryFromWire(wire, out ushort decoded));
        Assert.Equal(id, decoded);
    }

    [Fact]
    public void Removed_messages_cannot_alias_purchases_or_the_following_messages()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Poe2WireIds.Client100.ToWire(0xab));
        Assert.Throws<ArgumentOutOfRangeException>(() => Poe2WireIds.Client100.ToWire(0xac));
        Assert.True(Poe2WireIds.Client100.TryFromWire(0xb6, out ushort pick));
        Assert.Equal(InstanceNpcsPoe2.RewardPickId, pick);
        Assert.NotEqual(InstanceNpcsPoe2.BuyId, pick);
        Assert.False(Poe2WireIds.Client100.TryFromWire(0xb7, out _));
        Assert.Equal(0xab, Poe2WireIds.Client055f.ToWire(0xab));
        Assert.False(Poe2WireIds.Client055f.TryFromWire(0xb6, out ushort old) && old == InstanceNpcsPoe2.RewardPickId);
    }

    [Fact]
    public void One_point_zero_reward_pick_is_split_and_read_with_the_buy_layout()
    {
        // wire 0xb6, route 0, item 0x00000042, inventory 0x00000071, cell (2, 3), u8 0, flags 0, compact 0.
        byte[] fromClient = [0x00, 0xb6, 0x00, 0, 0, 0, 0x42, 0, 0, 0, 0x71, 2, 3, 0, 0, 0];

        var messages = InstanceSessionPoe2.Split(fromClient, out int rest, Poe2WireIds.Client100);

        Assert.Equal(16, rest);
        var pick = InstanceNpcsPoe2.ReadRewardPick(Assert.Single(messages));
        Assert.NotNull(pick);
        Assert.Equal(0x42u, pick.ItemId);
        Assert.Equal(0x71u, pick.InventoryId);
        Assert.Equal((2, 3), (pick.X, pick.Y));
        Assert.Null(InstanceNpcsPoe2.ReadBuy(messages[0]));   // never a shop purchase
        Assert.Empty(InstanceSessionPoe2.Split(fromClient[..15], out int shortRest, Poe2WireIds.Client100));
        Assert.Equal(0, shortRest);

        byte[] buy = [0, 0xb8, .. fromClient[2..]];
        byte[] pair = [.. fromClient, .. buy];
        var both = InstanceSessionPoe2.Split(pair, out int consumed, Poe2WireIds.Client100);
        Assert.Equal(pair.Length, consumed);
        Assert.Equal(2, both.Count);
        Assert.Equal(pick, InstanceNpcsPoe2.ReadRewardPick(both[0]));
        Assert.Equal(pick, InstanceNpcsPoe2.ReadBuy(both[1]));
        Assert.Null(InstanceNpcsPoe2.ReadRewardPick(both[1]));
    }

    [Fact]
    public void Internal_reward_number_is_never_a_shifted_wire_id()
    {
        const ushort pick = InstanceNpcsPoe2.RewardPickId;
        foreach (var ids in new[] { Poe2WireIds.Identity, Poe2WireIds.Client055f, Shifted })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ids.ToWire(pick));
            Assert.False(ids.TryFromWire((ushort)(ids.ToWire(pick - 1) + 1), out _));
        }
        Assert.False(Poe2WireIds.Client100.TryFromWire(0xfe30, out _));
    }

    [Theory]
    [InlineData(0x24, 0x24)]      // below the first inserted id
    [InlineData(0x9a, 0x9a)]
    [InlineData(0x9b, 0x9c)]
    [InlineData(0x2ef, 0x2f0)]
    [InlineData(0x2f0, 0x2f3)]
    [InlineData(0x2f7, 0x2fa)]
    public void An_id_moves_up_by_the_shift_of_its_range_and_comes_back(int id, int wire)
    {
        Assert.Equal((ushort)wire, Shifted.ToWire((ushort)id));
        Assert.True(Shifted.TryFromWire((ushort)wire, out ushort back));
        Assert.Equal((ushort)id, back);
    }

    [Theory]
    [InlineData(0x9b)]            // the id inserted before 0x9b
    [InlineData(0x2f1)]           // the two inserted before 0x2f0
    [InlineData(0x2f2)]
    public void An_id_the_update_added_has_no_number_in_the_code(int wire) =>
        Assert.False(Shifted.TryFromWire((ushort)wire, out _));

    [Theory]
    [InlineData(0x29, 0x29)]      // connect to instance
    [InlineData(0x2db, 0x2db)]    // gold
    [InlineData(0x2e8, 0x2e8)]    // the client still sends it under this id
    [InlineData(0x2f1, 0x2f4)]    // change area: the client took our frame end 0x2f4 for one
    [InlineData(0x2f4, 0x2f7)]    // frame end
    [InlineData(0x2f5, 0x2f8)]    // frame length
    [InlineData(0x2f7, 0x2fa)]    // create object
    [InlineData(0x324, 0x327)]    // weapon records
    [InlineData(0x355, 0x358)]    // the client's leaving
    [InlineData(0x357, 0x35a)]
    public void Client_055f_has_everything_from_the_world_group_up_three_ids_higher(int id, int wire)
    {
        Assert.Equal((ushort)wire, Poe2WireIds.Client055f.ToWire((ushort)id));
        Assert.True(Poe2WireIds.Client055f.TryFromWire((ushort)wire, out ushort back));
        Assert.Equal((ushort)id, back);
    }

    [Fact]
    public void Identity_changes_nothing()
    {
        Assert.Equal(0x2f7, Poe2WireIds.Identity.ToWire(0x2f7));
        Assert.True(Poe2WireIds.Identity.TryFromWire(0x2f7, out ushort id));
        Assert.Equal(0x2f7, id);
        Assert.Equal([0x02, 0xf7, 0x01], Poe2WireIds.Identity.ToWire([0x02, 0xf7, 0x01]));
    }

    [Fact]
    public void A_buffer_gets_its_id_rewritten_in_a_copy()
    {
        byte[] message = [0x02, 0xf7, 0x00, 0x9b];

        byte[] wire = Shifted.ToWire(message);

        Assert.Equal([0x02, 0xfa, 0x00, 0x9b], wire);
        Assert.Equal([0x02, 0xf7, 0x00, 0x9b], message);
    }

    [Fact]
    public void A_buffer_of_equal_messages_gets_every_id_rewritten()
    {
        byte[] three = [.. Enumerable.Repeat(InstanceInventoriesPoe2.AddInventory(1, InstanceInventoriesPoe2.PlayerDefaults[0]), 3).SelectMany(m => m)];
        Assert.Equal(3 * InstanceInventoriesPoe2.AddInventoryLength, three.Length);

        byte[] wire = Shifted.ToWire(three, InstanceInventoriesPoe2.AddInventoryLength);

        ushort expected = Shifted.ToWire(InstanceInventoriesPoe2.AddInventoryId);
        for (int at = 0; at < wire.Length; at += InstanceInventoriesPoe2.AddInventoryLength)
            Assert.Equal(expected, (ushort)(wire[at] << 8 | wire[at + 1]));
    }

    [Fact]
    public void Shifts_that_shrink_with_the_id_are_refused() =>
        Assert.Throws<ArgumentException>(() => Poe2WireIds.Parse("9b:2,2f0:1"));

    [Fact]
    public void Split_gives_back_the_codes_ids_for_a_shifted_client()
    {
        // C→S 0x1ff (pause request, 4 bytes) as a client three ids up sends it.
        var ids = Poe2WireIds.Parse("1f0:3");
        byte[] fromClient = [0x02, 0x02, 0x00, 0x01];

        var messages = InstanceSessionPoe2.Split(fromClient, out int rest, ids);

        Assert.Equal(4, rest);
        Assert.Equal([0x01, 0xff, 0x00, 0x01], Assert.Single(messages));
        Assert.Empty(InstanceSessionPoe2.Split(fromClient, out _));   // 0x202 means nothing in the code's numbering
    }
}
