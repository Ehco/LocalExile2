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
    [InlineData(InstanceStashPoe2.RequestTabId, 0xf4)]
    [InlineData(InstanceStashPoe2.TabLoadedId, 0xf5)]   // 0xf6 is another message with the same fields
    [InlineData(InstanceStashTabsPoe2.RenameTabId, 0xfb)]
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

    [Theory]
    [InlineData(0x5d, 0x68)]
    [InlineData(0x6a, 0x75)]
    [InlineData(InstanceNpcsPoe2.RewardPickId, 0xb6)]
    [InlineData(0x2fa, 0x31e)]
    [InlineData(0x324, 0x352)]
    [InlineData(0x351, 0x381)]
    [InlineData(0x357, 0x387)]
    public void One_point_zero_one_maps_gamepad_and_late_messages_both_ways(ushort id, ushort wire)
    {
        Assert.Equal(wire, Poe2WireIds.Client101.ToWire(id));
        Assert.True(Poe2WireIds.Client101.TryFromWire(wire, out ushort decoded));
        Assert.Equal(id, decoded);
        Assert.False(Poe2WireIds.Client101.TryFromWire(0x351, out _));
    }

    // Both sides of each shift next to 0x10b, 0x230, 0x2bb and 0x340, paired by their layouts in the 1.0 client
    // (Agents/docs/poe2-client-messages.md, "The 1.0 boundaries").
    [Theory]
    [InlineData(InstanceBenchesPoe2.ThreeToOneMoveId, 0x118)]
    [InlineData(0x10b, 0x119)]    // CtrlClickDivinationTrade, still 14 higher
    [InlineData(0x114, 0x126)]    // the first one known to be 18 higher
    [InlineData(InstanceShopPoe2.PurchaseId, 0x152)]
    [InlineData(InstanceShopPoe2.PickCosmeticId, 0x247)]
    [InlineData(0x230, 0x24b)]    // the cosmetics panel's messages, still 27 higher
    [InlineData(0x231, 0x24c)]
    [InlineData(InstanceMysteryBoxesPoe2.RecordAddedId, 0x254)]
    [InlineData(InstanceMysteryBoxesPoe2.RecordRemovedId, 0x255)]
    [InlineData(InstanceMysteryBoxesPoe2.OpenId, 0x256)]
    [InlineData(InstanceSessionPoe2.TutorialDoneId, 0x259)]
    [InlineData(0x23e, 0x25b)]
    [InlineData(0x240, 0x25d)]
    [InlineData(InstanceMysteryBoxesPoe2.RevealId, 0x25f)]
    [InlineData(0x247, 0x264)]
    [InlineData(0x248, 0x266)]
    [InlineData(0x24c, 0x26a)]
    [InlineData(0x25c, 0x27c)]
    [InlineData(0x273, 0x293)]
    [InlineData(0x2b8, 0x2d8)]
    [InlineData(InstanceGealPoe2.CallFunctionId, 0x2da)]
    [InlineData(0x2c3, 0x2e4)]
    [InlineData(0x33d, 0x36a)]
    [InlineData(0x340, 0x36d)]    // the pair one function builds, still 45 higher
    [InlineData(0x341, 0x36e)]
    [InlineData(0x346, 0x373)]
    [InlineData(InstanceCheckpointsPoe2.ListRequestId, 0x380)]
    [InlineData(InstanceCheckpointsPoe2.ListId, 0x381)]
    [InlineData(InstanceCheckpointsPoe2.TravelId, 0x382)]
    [InlineData(InstanceProtocolPoe2.LeavingId, 0x384)]
    [InlineData(0x357, 0x386)]
    [InlineData(0x359, 0x389)]
    [InlineData(Poe2ClientMessages.ShopEventsId, 0x38f)]
    [InlineData(InstancePassivesPoe2.GenesisAllocateId, 0x391)]
    [InlineData(InstancePassivesPoe2.GenesisRefundId, 0x392)]
    [InlineData(InstancePassivesPoe2.RefundAllId, 0x44)]
    [InlineData(InstancePassivesPoe2.AtlasAllocateId, 0x4b)]
    [InlineData(InstancePassivesPoe2.AtlasRefundId, 0x4c)]
    [InlineData(InstancePassivesPoe2.AtlasRefundAllId, 0x4d)]
    [InlineData(0x36a, 0x39a)]
    [InlineData(InstanceBenchesPoe2.CloseUiId, 0x39f)]
    public void One_point_zero_boundaries_map_both_ways(ushort id, ushort wire) =>
        One_point_zero_handles_both_insertions_and_removals(id, wire);

    [Theory]
    [InlineData(0x25a)]           // u8 route, u8: added before 0x23e
    [InlineData(0x265)]           // u8 route, u16, u8: added before 0x248
    [InlineData(0x388)]           // server messages where the old map expected a client's
    [InlineData(0x39e)]
    public void Ids_one_point_zero_added_have_no_number_in_the_code(ushort wire) =>
        Assert.False(Poe2WireIds.Client100.TryFromWire(wire, out _));

    [Fact]
    public void No_two_ids_share_a_one_point_zero_wire_id()
    {
        var seen = new Dictionary<ushort, ushort>();
        for (ushort id = 1; id < 0x380; id++)
        {
            if (id is 0xab or 0xac) continue;
            ushort wire = Poe2WireIds.Client100.ToWire(id);
            Assert.True(seen.TryAdd(wire, id), $"0x{id:x} and 0x{seen[wire]:x} are both 0x{wire:x}");
            Assert.True(Poe2WireIds.Client100.TryFromWire(wire, out ushort back) && back == id, $"0x{id:x}");
        }
    }

    [Fact]
    public void One_point_zero_tree_requests_shop_log_and_close_are_split_as_themselves()
    {
        byte[] wire = [.. Convert.FromHexString("0391000F6066B9"), .. Convert.FromHexString("0392000F60"),
            .. Convert.FromHexString("038F0000021028"), .. Convert.FromHexString("039F0047"), .. Convert.FromHexString("038000")];

        var messages = InstanceSessionPoe2.Split(wire, out int rest, Poe2WireIds.Client100);

        Assert.Equal(wire.Length, rest);
        Assert.Equal(5, messages.Count);
        // The allocate was once split as the shorter refund.
        Assert.Equal(new(InstancePassivesPoe2.OtherTree.Genesis, InstancePassivesPoe2.OtherTreeAction.Allocate, 0x0f60, 0x66b9),
            InstancePassivesPoe2.ReadOtherTree(messages[0]));
        Assert.Equal(new(InstancePassivesPoe2.OtherTree.Genesis, InstancePassivesPoe2.OtherTreeAction.Refund, 0x0f60),
            InstancePassivesPoe2.ReadOtherTree(messages[1]));
        Assert.Equal([0x03, 0x5f, 0, 0, 2, 0x10, 0x28], messages[2]);
        Assert.Equal((byte)0x47, InstanceBenchesPoe2.ReadCloseUi(messages[3]));
        Assert.Equal([0x03, 0x51, 0], messages[4]);
    }

    [Fact]
    public void One_point_zero_mystery_box_reveal_goes_out_under_the_clients_id()
    {
        byte[] reveal = InstanceMysteryBoxesPoe2.Reveal(0x52A1B144);

        byte[] wire = Poe2WireIds.Client100.ToWire(reveal);

        Assert.Equal([0x02, 0x5f], wire[..2]);
        Assert.Equal(reveal[2..], wire[2..]);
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
        // 1.0 knows the pick by its own wire id only, not by the last shift.
        Assert.False(Poe2WireIds.Client100.TryFromWire((ushort)(Poe2WireIds.Client100.ToWire(pick - 1) + 1), out _));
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

        byte[] wire = Shifted.ToWire(three);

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
