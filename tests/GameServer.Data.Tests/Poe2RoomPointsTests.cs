using System.Text;
using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>The named points of a PoE2 room (a boss room's "mapboss", PORTING-POE2.md wave 75) reach the room the
/// generator places (<see cref="RoomDef.Points"/>), on a made-up room laid out as Clearfell's boss_hagwitch_3.arm.</summary>
public class Poe2RoomPointsTests
{
    const string Path = "Metadata/Test/boss_room.arm";

    // version 36: the dictionary, the tag, the room key (1 × 1 tile), the point lists (each ended by -1), the slot grid,
    // then a doodad line.
    const string Room = """
        version 36
        3
        "Metadata/Terrain/Woods/Slash/slash.et"
        "Metadata/Terrain/Woods/Slash/slash.gt"
        "hagwitch"
        "boss"
        k 1 1 1 1 0 0 3 3 3 3 3 3 3 3 2 2 2 2 0 0 0 0 3
        107 135 5.41052 "mapboss"
        175 224 1.51844 "Metadata/Monsters/Wolves/RottenWolfDead"
        -1
        121 36 3.40339 "checkpoint2"
        -1
        k 1 1 1 1 0 0 3 3 3 3 3 3 3 3 2 2 2 2 0 0 0 0 3
        106 136 0 -0 0 0 0 1 0 0 0 1 "Metadata/Terrain/Doodads/Tools/invisible_marker.ao" "Metadata/Monsters/Hags/Objects/BossRoomMinimapIcon" 0
        """;

    [Fact]
    public void The_rooms_named_points_are_kept_with_their_lists()
    {
        var file = RoomFile.Parse(Room);
        Assert.Contains(file.Points, p => p is { Name: "mapboss", X: 107, Y: 135, Section: 0 });
        Assert.Contains(file.Points, p => p is { Name: "checkpoint2", Section: 1 });

        var cache = new TerrainCache(p => p == Path ? Encoding.UTF8.GetBytes(Room) : null);
        var room = cache.Room(Path);
        Assert.NotNull(room);
        Assert.Equal(file.Points, room.Points);
        Assert.Equal(new NamedPoint(107, 135, 5.41052f, "mapboss"), room.Points[0]);
    }
}
