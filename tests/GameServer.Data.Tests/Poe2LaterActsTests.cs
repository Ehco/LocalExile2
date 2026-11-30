using System.Text;
using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>The PoE2 file features met past Act 1 (PORTING-POE2.md wave 88), on made-up data: several entrances in one
/// room, a hull's disable_rotation and material_section keys, and a .tdt over a base tile without its own key or mesh
/// (the end-to-end run over every area is `lg.ps1 poe2 census`).</summary>
public class Poe2LaterActsTests
{
    static (string, IReadOnlyList<string>) Room(string path, params string[] descriptions) => (path, descriptions);

    [Fact]
    public void A_room_with_several_entrances_leads_where_they_agree()
    {
        // G2_2: connections [G2_town, G2_3, G2_town]; the entrance room names 1 and 3, the outro room 2.
        var sets = Poe2Exits.Sets([
            Room("2_2/Rooms/Unique/entrance_01.arm", "entrance1", "default", "entrance3"),
            Room("2_2/Rooms/Unique/exit_outro_02.arm", "entrance2"),
            // The Trading Town: the way back to Act 1 (entrance1) is disabled.
            Room("2_1/Rooms/TradingTown_01.arm", "default", "entrance1disabled", "entrance2", "entrance3"),
            Room("2_6/Rooms/Unique/centre_01.arm", "default", "entrance1", "entrance2", "entrance3disabled"),
            Room("1_14/Rooms/Unique/entrance_1.arm", "entrance1disabled"),
            Room("fill.arm", "default"),
        ]);
        string[] g2_2 = ["G2_town", "G2_3", "G2_town"];

        Assert.Equal(5, sets.Count);
        Assert.Equal([1, 3], sets["2_2/Rooms/Unique/entrance_01.arm"].Enabled);
        Assert.Equal("G2_town", Poe2Exits.Destination(sets["2_2/Rooms/Unique/entrance_01.arm"], g2_2));
        Assert.Equal("G2_3", Poe2Exits.Destination(sets["2_2/Rooms/Unique/exit_outro_02.arm"], g2_2));
        Assert.Equal("G2_town", Poe2Exits.Destination(sets["2_1/Rooms/TradingTown_01.arm"], ["G1_town", "G2_town", "G2_town"]));
        Assert.Equal([1], sets["2_1/Rooms/TradingTown_01.arm"].Disabled);
        // Only disabled entrances: those count (Act 1's rule for "entrance1disabled").
        Assert.Equal("G1_13_2", Poe2Exits.Destination(sets["1_14/Rooms/Unique/entrance_1.arm"], ["G1_13_2", "G1_15"]));
        // Entrances that name different areas, or no connection: unknown.
        Assert.Null(Poe2Exits.Destination(sets["2_2/Rooms/Unique/entrance_01.arm"], ["G2_town", "G2_3", "G2_4"]));
        Assert.Null(Poe2Exits.Destination(sets["2_2/Rooms/Unique/exit_outro_02.arm"], ["G2_town"]));
    }

    [Fact]
    public void A_hull_may_turn_rotation_off_and_name_a_material()
    {
        var files = new Dictionary<string, string>
        {
            ["Metadata/Test/rock.ao"] = "version 2\nextends \"Metadata/Parent\"\n\nHull\n{\n\tdisable_rotation = true\n" +
                "\tmaterial_section = \"Art/Textures/Misc/blackc.mat\"\n\twalk_circle = \"1 2 3\"\n\tproj_tri = \"0 0 1 0 0 1\"\n}\n",
            ["Metadata/Test/plain.ao"] = "version 2\nHull\n{\n\twalk_circle = \"0 0 1\"\n}\n",
        };

        var hull = DoodadHull.Load(p => files.GetValueOrDefault(p), "Metadata/Test/rock.ao")!;
        var plain = DoodadHull.Load(p => files.GetValueOrDefault(p), "Metadata/Test/plain.ao")!;

        Assert.True(hull.DisableRotation);
        Assert.Equal((1f, 2f, 3f), Assert.Single(hull.Sections[0].Circles[0]));
        Assert.Single(hull.Sections[0].Triangles[1]);
        Assert.False(plain.DisableRotation);
    }

    /// <summary>A version 14 .tdt over a base tile: string table, base tile offset 0, own flags, a size, the u16 flags
    /// (0x430), one hull plane, and two sub-tiles that are uniform with no byte map (F 7) and no own key byte.</summary>
    static byte[] TileOverBase(byte own)
    {
        string table = "Metadata/Base.tdt\0";
        var d = new List<byte>();
        d.AddRange(BitConverter.GetBytes(14));
        d.AddRange(BitConverter.GetBytes(table.Length));
        d.AddRange(Encoding.Unicode.GetBytes(table));
        d.AddRange(BitConverter.GetBytes(0));     // base tile: table offset 0
        d.Add(own);
        d.AddRange([1, 1]);                       // own & 0x10: the size
        d.AddRange(BitConverter.GetBytes((ushort)0x430));
        d.Add(1);                                 // one hull plane
        d.AddRange(BitConverter.GetBytes((ushort)2));
        d.AddRange([7, 0]);                       // sub-tile 0: F, G
        d.AddRange([7, 1]);                       // sub-tile 1
        return [.. d];
    }

    [Fact]
    public void A_poe2_tile_over_a_base_tile_reads_its_own_fields_only()
    {
        var walk = TileWalk.Parse(TileOverBase(0x12), poe2: true);

        Assert.NotNull(walk);
        Assert.Equal(2, walk.SubTiles.Length);
        Assert.Equal((7, 0), (walk.SubTiles[0].F, walk.SubTiles[0].G));
        Assert.Equal((7, 1), (walk.SubTiles[1].F, walk.SubTiles[1].G));
        // PoE1's reading (a key byte per sub-tile) runs off the end.
        Assert.Null(TileWalk.Parse(TileOverBase(0x12)));
    }
}
