using GameServer.Core.Protocol.Instance;
using Xunit;

namespace GameServer.Core.Tests;

public class GridMovesPoe2Tests
{
    // Live 2026-11-29 on build 26744644: a left click on the fourth item of the main inventory.
    [Fact]
    public void A_grid_click_is_0x2a_with_the_inventory_bits_masked()
    {
        var pick = InstanceItemsPoe2.ReadGridPickUp(Convert.FromHexString("002A002780000100000004BC8693"));

        Assert.Equal((1u, 4u), (pick!.InventoryId, pick.ItemId));
    }

    [Fact]
    public void A_stack_pick_up_and_a_place_read_their_fields()
    {
        var stack = InstanceItemsPoe2.ReadGridPickUp(Convert.FromHexString("009900" + "00000001" + "00000007" + "00000014" + "00" + "0000"));
        var place = InstanceItemsPoe2.ReadGridPlace(Convert.FromHexString("002C00" + "00000003" + "00000000" + "00000000" + "00" + "0000"));

        Assert.Equal((1u, 7u), (stack!.InventoryId, stack.ItemId));
        Assert.Equal((3u, 0u, 0u), (place!.InventoryId, place.X, place.Y));
    }
}
