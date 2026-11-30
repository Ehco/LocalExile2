using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>PoE2 wave 86: the rooms' "uniqueXN" graph tags that pair Ogham Manor's stairs.</summary>
public class Poe2InAreaTransitionsTests
{
    [Fact]
    public void Unique_descriptions_give_the_rooms_tags()
    {
        var tags = Poe2InAreaTransitions.RoomTags(
        [
            ("1_15/Rooms/Unique/stairs_down_1.arm", ["uniqueA1"]),
            ("1_15/Rooms/Unique/stairs_up_1.arm", ["uniqueA1"]),
            ("1_15/Rooms/Unique/stairs_up_2.arm", ["uniqueb0"]),
            ("1_15/Rooms/Unique/chapel_02.arm", ["unique1"]),
            ("1_15/Rooms/Unique/entry.arm", ["default"]),
            ("x/twice.arm", ["uniqueA1"]),
            ("x/twice.arm", ["uniqueB1"]),
            ("x/again.arm", ["uniqueC2"]),
            ("x/again.arm", ["uniqueC2"]),
        ]);

        Assert.Equal("A1", tags["1_15/Rooms/Unique/stairs_down_1.arm"]);
        Assert.Equal("A1", tags["1_15/Rooms/Unique/stairs_up_1.arm"]);
        Assert.Equal("B0", tags["1_15/Rooms/Unique/stairs_up_2.arm"]);
        Assert.Equal("1", tags["1_15/Rooms/Unique/chapel_02.arm"]);
        Assert.False(tags.ContainsKey("1_15/Rooms/Unique/entry.arm"));
        Assert.False(tags.ContainsKey("x/twice.arm"));            // two different tags: left out
        Assert.Equal("C2", tags["x/again.arm"]);
    }
}
