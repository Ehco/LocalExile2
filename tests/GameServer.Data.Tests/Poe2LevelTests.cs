using System.Text;
using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>What the PoE2 Gateway serves from its own generation (<see cref="Poe2Level"/>, <see cref="Poe2Objects"/>):
/// the league filter, the exit rooms' connection indexes, the comparison with a capture, and the .tmd version 6
/// records, on made-up data (the end-to-end check against the captures is `lg.ps1 poe2 level`).</summary>
public class Poe2LevelTests
{
    static readonly Dictionary<string, string> Ot = new()
    {
        ["Metadata/MiscellaneousObjects/DoodadNoBlocking.ot"] = "version 3\nextends \"nothing\"\n",
        ["Metadata/MiscellaneousObjects/Abyss/AbyssLeagueDoodadNoBlocking.ot"] =
            "version 3\nextends \"Metadata/MiscellaneousObjects/DoodadNoBlocking\"\n\nBaseEvents\n{\n\tleague_category = \"Abyss\"\n}\n",
        ["Metadata/NPC/League/Expedition/FarrowChild.ot"] = "version 3\nextends \"Metadata/NPC/League/Expedition/FarrowTown_Sitting\"\n",
        ["Metadata/NPC/League/Expedition/FarrowTown_Sitting.ot"] =
            "version 3\nextends \"Metadata/NPC/NPC\"\nBaseEvents\n{\n\ton_construction_complete = { }\n\tleague_category = \"Expedition2\"\n}\n",
        ["Metadata/NPC/NPC.ot"] = "version 3\nextends \"nothing\"\n",
        // An Expedition object without the key (the Grelwood's FarrowTreeOfSoulsSummon is captured), and one whose key is
        // only in the client part.
        ["Metadata/NPC/League/Expedition/Farrow/FarrowTreeOfSoulsSummon.ot"] = "version 3\nextends \"nothing\"\nBaseEvents\n{\n\tserver_only = true\n}\n",
        ["Metadata/Test/ClientLeague.ot"] = "version 3\nextends \"nothing\"\n\nclient\n{\n\tBaseEvents\n\t{\n\t\tleague_category = \"Abyss\"\n\t}\n}\n",
    };

    static string? Text(string path) => Ot.GetValueOrDefault(path);

    [Theory]
    [InlineData("Metadata/MiscellaneousObjects/Abyss/AbyssLeagueDoodadNoBlocking", "Abyss")]
    [InlineData("Metadata/NPC/League/Expedition/FarrowTown_Sitting", "Expedition2")]
    [InlineData("Metadata/NPC/League/Expedition/FarrowChild", "Expedition2")]
    [InlineData("Metadata/NPC/League/Expedition/Farrow/FarrowTreeOfSoulsSummon", null)]
    [InlineData("Metadata/Test/ClientLeague", null)]
    [InlineData("Metadata/NPC/NPC", null)]
    [InlineData("Metadata/Unknown/NoOtFile", null)]
    public void A_league_object_is_known_by_its_or_a_parents_league_category(string type, string? league)
    {
        Assert.Equal(league, Poe2Objects.LeagueCategory(Text, type));
        Assert.Equal(league is null, Poe2Objects.IsServerType(type, Text));
    }

    [Fact]
    public void Client_only_types_are_not_server_objects()
    {
        Assert.False(Poe2Objects.IsServerType("Metadata/MiscellaneousObjects/Doodad", Text));
        Assert.False(Poe2Objects.IsServerType("Metadata/MiscellaneousObjects/AreaTransitionBlockage", Text));
        Assert.True(Poe2Objects.IsServerType("Metadata/MiscellaneousObjects/AreaTransition_Animate", Text));
        Assert.Equal("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", Poe2Objects.Bare("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed@0"));
    }

    static (string, IReadOnlyList<string>) Room(string path, params string[] descriptions) => (path, descriptions);

    [Fact]
    public void An_exit_room_takes_the_index_of_its_nodes_entrance_description()
    {
        var entrances = Poe2Level.FindEntrances([
            Room("1_2/Rooms/Unique/lumbermill_exteriorN.arm", "entrance1", "default", "killzone=6"),
            Room("1_2/Rooms/Unique/exit_woods.arm", "entrance3", "killzone=4"),
            Room("1_14/Rooms/Unique/entrance_1.arm", "entrance1disabled", "default"),
            Room("1_2/Rooms/fill.arm"),
            // The camp's one room holds all five entrances: no index.
            Room("town_1.arm", "default", "entrance1disabled", "entrance2south", "entrance3east"),
            // Placed twice with different entrances: no index either.
            Room("twice.arm", "entrance1"), Room("twice.arm", "entrance2"),
        ]);

        Assert.Equal(new Dictionary<string, Poe2Entrance>
        {
            ["1_2/Rooms/Unique/lumbermill_exteriorN.arm"] = new(1),
            ["1_2/Rooms/Unique/exit_woods.arm"] = new(3),
            ["1_14/Rooms/Unique/entrance_1.arm"] = new(1),
        }, entrances);
    }

    [Fact]
    public void Without_entrance_descriptions_the_room_names_stand_for_the_first_two_connections()
    {
        // Ogham Manor's manor_S_3.dgr: the entrance node's room says only "default"; the stairs are in-area.
        var entrances = Poe2Level.FindEntrances([
            Room("1_15/Rooms/Unique/entry.arm", "default"), Room("1_15/Rooms/Unique/stairs_down_1.arm", "uniqueA1"),
            Room("1_6/Rooms/exit_1.arm"),
        ]);

        Assert.Equal(new Poe2Entrance(1, FromName: true), entrances["1_15/Rooms/Unique/entry.arm"]);
        Assert.Equal(new Poe2Entrance(2, FromName: true), entrances["1_6/Rooms/exit_1.arm"]);
        Assert.Equal(2, entrances.Count);
    }

    static Poe2PlacedObject Object(string type, int x, int y, string? room = "r.arm", float rotation = 0) =>
        new("Metadata/" + type, "m.ao", room, x, y, rotation);

    [Fact]
    public void The_comparison_tells_identical_from_moved_reordered_and_extra_objects()
    {
        Poe2PlacedObject[] captured = [Object("A", 1, 2), Object("B", 3, 4, rotation: MathF.PI)];

        Assert.True(Poe2Objects.Compare([Object("A", 1, 2), Object("B", 3, 4, rotation: -MathF.PI)], captured).Exact);
        var reordered = Poe2Objects.Compare([Object("B", 3, 4, rotation: MathF.PI), Object("A", 1, 2)], captured);
        Assert.False(reordered.Exact);
        Assert.False(reordered.InOrder);
        Assert.Equal(2, reordered.Same);

        var moved = Poe2Objects.Compare([Object("A", 1, 2, room: "other.arm"), Object("B", 3, 5), Object("C", 0, 0)], captured);
        Assert.Equal((1, 0), (moved.Placed, moved.Same));
        Assert.Contains("B (3, 4)", Assert.Single(moved.Missing));
        Assert.Equal(2, moved.Extra.Count);
        Assert.Contains("1 of 2 captured objects placed", moved.ToString());
    }

    static Poe2Level Level(byte[] walk, params Poe2PlacedObject[] objects) =>
        new("G1_5", 1, 3, 2, walk, objects, [], new Dictionary<string, Poe2Entrance>(), 0, 0, []);

    [Fact]
    public void The_self_check_counts_the_cells_and_objects_that_differ()
    {
        var level = Level([5, 5, 0, 1, 2, 0], Object("A", 1, 1));

        Assert.True(level.Check([5, 5, 0, 1, 2, 0], 3, 2, [Object("A", 1, 1)]).Same);
        var (same, report) = level.Check([5, 4, 0, 0, 2, 0], 3, 2, [Object("A", 1, 1)]);
        Assert.False(same);
        Assert.Contains("2 of 6 cells differ (1 walkable on one side only)", report);
        Assert.False(level.Check([5, 5, 0, 1, 2, 0, 0, 0], 4, 2, null).Same);
        Assert.False(level.Check([5, 5, 0, 1, 2, 0], 3, 2, []).Same);
    }

    [Theory]
    [InlineData("Metadata/NPC/Four_Act1/ClearfellPosting1", true)]
    [InlineData("Metadata/NPC/Four_Act1/GrimTangleGlyph1", true)]
    [InlineData("Metadata/NPC/Four_Act1/ExecutedMaleNPC.ao", false)]          // a model some records name as their type
    [InlineData("Metadata/NPC/Four_Act1/ExecutionerFemaleNPC", false)]         // Leitis: a quest tile (Poe2QuestTileTypes)
    [InlineData("Metadata/MiscellaneousObjects/DoodadNoBlocking", false)]
    public void A_tiles_npc_is_an_npc_type_of_its_tmd(string type, bool npc) => Assert.Equal(npc, AreaObjects.IsPoe2TileNpc(type));

    [Theory]
    [InlineData(-151.711f, -151.711f)]   // the camp's "Proclamation" on its post
    [InlineData(0f, null)]               // Root Hollow's "The Way Out": on the ground
    public void A_tile_npc_hangs_at_its_records_height(float z, float? height) =>
        Assert.Equal(height, Poe2PlacedObject.OfTileNpc(new PlacedTileObject("Metadata/NPC/Four_Act1/ClearfellPosting1", "a.ao", 272, 205, 1.5f, z)).Height);

    [Fact]
    public void The_story_glyph_tiles_name_their_npc_in_a_version_8_tmd()
    {
        // Metadata/Terrain/Woods/Lumbermill/Encampment_01.tmd (the camp's tile set: "Proclamation") and
        // Woods/GrimTangle/areatransitions/GrimtangleTransitionDown_02.tmd (the Grelwood: "Count's Sentencing", a record
        // without the trailing field), as in build 26744644.
        const string text = "version 8\r\n" +
            "277 203 0 -151.711 -1.30899 0 0 -0.608758 0.793356 0 1 \"Metadata/Terrain/Woods/Lumbermill/Encampment_01_notice.ao\" \"\" " +
            "\"Art/Models/Terrain/Woods/Tiles/Lumbermill/Encampment_01_notice.fmt\" \"Metadata/NPC/Four_Act1/ClearfellPosting1\" 0\r\n" +
            "24 46 1 266.957 509.957 -128.485 -0.33732 0.415191 -0.136035 -0.237002 0.867722 0 1 " +
            "\"Metadata/Terrain/Woods/GrimTangle/areatransitions/GrimtangleTransitionDown_02_notice.ao\" \"\" " +
            "\"Art/Models/Terrain/Woods/Tiles/GrimTangle/areatransitions/GrimtangleTransitionDown_02_notice.fmt\" \"Metadata/NPC/Four_Act1/OldForestGlyph1\"\r\n";
        byte[] data = [0xff, 0xfe, .. Encoding.Unicode.GetBytes(text)];

        var objects = TileObjectFile.Parse(data);

        Assert.Equal(["Metadata/NPC/Four_Act1/ClearfellPosting1", "Metadata/NPC/Four_Act1/OldForestGlyph1"], objects.Select(o => o.Type));
        Assert.Equal((277, 203), (objects[0].CellX, objects[0].CellY));
        Assert.Equal((24, 46), (objects[1].CellX, objects[1].CellY));
        Assert.All(objects, o => Assert.True(AreaObjects.IsPoe2TileNpc(o.Type)));
        Assert.Null(objects[0].Pose);       // upright: its quaternion is its angle
        Assert.InRange(objects[1].Pose!.Tilt.X, 0.43f, 0.44f);
    }

    [Fact]
    public void A_room_line_carries_its_tilt_size_and_mirroring()
    {
        // Clearfell's "Notice of Criminality" (campsite_01.arm, version 36) in a room of one tile, and an upright line.
        string key = "k 1 1 " + string.Join(' ', Enumerable.Repeat("0", 27));
        var room = RoomFile.Parse("version 36\r\n0\r\n\"\"\r\n" + key + "\r\n-1\r\n" + key + "\r\n" +
            "5 9 0 -2.21976 0.507858 0.53393 0.497902 0.457266 0 0 1 -41.71 0.5 \"a.ao\" \"Metadata/NPC/Four_Act1/ClearfellPosting3\" 0\r\n" +
            "5 9 0 -1.30899 0 0 -0.608758 0.793356 0 0 0 1 \"b.ao\" \"Metadata/X\" 0\r\n" +
            "5 9 0 0 0 0 0 1 1 0 0 1 \"c.ao\" \"Metadata/X\" 0\r\n");

        Assert.Equal(3, room.Doodads.Count);
        var notice = room.Doodads[0];
        Assert.Equal((-41.71f, 0.5f, false), (notice.FixedHeight, notice.Pose!.Scale, notice.Pose.Mirror));
        Assert.False(notice.Pose.Tilt.IsIdentity);
        Assert.Null(room.Doodads[1].Pose);
        Assert.Equal((1f, true, true), (room.Doodads[2].Pose!.Scale, room.Doodads[2].Pose!.Mirror, room.Doodads[2].Pose!.Tilt.IsIdentity));
    }

    [Fact]
    public void A_version_6_tmd_record_has_a_quaternion_and_a_flip_byte()
    {
        // Two records as in the Grimtangle's CvWW_01.tmd: x, y, z, (qx, qy, qz, qw), name, mesh, type, .ao offsets, a byte.
        string table = "name\0mesh.sm\0Metadata/Type\0";
        var data = new List<byte> { 6 };
        data.AddRange(BitConverter.GetBytes(2u));
        void F(float f) => data.AddRange(BitConverter.GetBytes(f));
        void U(uint u) => data.AddRange(BitConverter.GetBytes(u));
        F(333); F(97); F(-203); F(0); F(0); F(0); F(1); U(0); U(5); U(13); U(uint.MaxValue); data.Add(0);
        float half = MathF.PI / 4;
        F(23); F(46); F(8); F(0); F(0); F(MathF.Sin(half)); F(MathF.Cos(half)); U(0); U(5); U(13); U(uint.MaxValue); data.Add(1);
        U((uint)table.Length);
        data.AddRange(Encoding.Unicode.GetBytes(table));

        var objects = TileObjectFile.Parse(data.ToArray());

        Assert.Equal(2, objects.Count);
        Assert.Equal((333f, 97f, -203f, 0f), (objects[0].X, objects[0].Y, objects[0].Z, objects[0].Angle));
        Assert.Equal(("name", "mesh.sm", "Metadata/Type", (string?)null), (objects[0].Name, objects[0].Mesh, objects[0].Type, objects[0].Animation));
        Assert.False(objects[0].Mirror);
        Assert.Equal(MathF.PI / 2, objects[1].Angle, 4);
        Assert.True(objects[1].Mirror);
        Assert.Equal((2, 4), (objects[1].CellX, objects[1].CellY));
    }
}
