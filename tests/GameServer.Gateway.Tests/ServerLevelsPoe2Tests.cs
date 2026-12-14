using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Gateway.Tests;

// The PoE2 Gateway's own level generation (ServerLevelsPoe2): which source serves an area under each policy, the cache,
// the exit rooms' indexes and the self-check against a capture, with a made-up generator and captures.
public class ServerLevelsPoe2Tests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("poe2levels").FullName;
    readonly List<string> _generated = [];
    readonly List<string> _log = [];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    const string Animate = "Metadata/MiscellaneousObjects/AreaTransition_Animate";
    const string RedValeRoom = "Metadata/Terrain/Gallows/Act1/1_5/Rooms/entrance_redvale.arm";

    // A 3 x 2 level with one exit room, entrance1.
    static Poe2Level MadeUp(string area, uint seed) =>
        new(area, seed, 3, 2, [5, 5, 0, 1, 2, 0], [new(Animate, "c.ao", RedValeRoom, 1, 0, 0), new("Metadata/MiscellaneousObjects/Waypoint", "w.ao", null, 2, 1, 0)],
            [], new Dictionary<string, Poe2Entrance> { [RedValeRoom] = new(1) }, 7, 0, []);

    ServerLevelsPoe2 Levels(ServerLevelsPoe2.Mode mode, Func<string, uint, Poe2Level>? generate = null) =>
        new(mode, _folder, (a, s) => { lock (_generated) _generated.Add($"{a}:{s}"); return (generate ?? MadeUp)(a, s); }, _log.Add);

    void Capture(string area, uint seed, byte[] cells, int w, int h, string objectsJson = "[]")
    {
        File.WriteAllBytes(Path.Combine(_folder, $"{area}_seed{seed}.bin"), cells);
        File.WriteAllText(Path.Combine(_folder, $"{area}_seed{seed}.json"), $$"""{"w": {{w}}, "h": {{h}}}""");
        File.WriteAllText(Path.Combine(_folder, $"{area}_seed{seed}.objects.json"), objectsJson);
    }

    [Fact]
    public async Task An_area_without_a_capture_is_generated_once_per_seed()
    {
        var levels = Levels(ServerLevelsPoe2.Mode.Fallback);

        var first = await levels.Load("G1_5", 1);
        var again = await levels.Load("G1_5", 1);
        await levels.Load("G1_5", 2);

        Assert.Equal("generated", first.Source);
        Assert.Equal(["G1_5:1", "G1_5:2"], _generated);
        Assert.Same(first.Cells, again.Cells);
        Assert.True(first.Walkable!(0, 1));
        Assert.False(first.Walkable!(2, 0));
        Assert.Equal(new Poe2Areas.PlacedObject(Animate, "c.ao", RedValeRoom, 1, 0, 0), first.Objects![0]);
        Assert.Equal(1, first.Entrances[RedValeRoom]);
        Assert.Contains(_log, l => l.StartsWith("generated G1_5 seed 1 in"));
        // The generated exit leads where its room's entrance says (the Red Vale's first connection, the Grelwood).
        var exit = Assert.Single(Poe2Areas.Exits(Poe2Areas.ById("G1_5")!, first.Objects, [], first.Entrances));
        Assert.Equal(Poe2Areas.ById("G1_4")!.Hash, exit.DestinationHash16);
    }

    [Fact]
    public async Task A_capture_wins_by_default_and_the_generator_when_preferred()
    {
        Capture("G1_2", 1, [1, 1, 1, 1], 2, 2);

        var captured = await Levels(ServerLevelsPoe2.Mode.Fallback).Load("G1_2", 1);
        Assert.Equal(("capture", 2, 2), (captured.Source, captured.Width, captured.Height));
        Assert.Empty(_generated);

        var preferred = await Levels(ServerLevelsPoe2.Mode.Prefer).Load("G1_2", 1);
        Assert.Equal(("generated", 3), (preferred.Source, preferred.Width));
        Assert.Equal(["G1_2:1"], _generated);
    }

    [Theory]
    [InlineData(".bin")]
    [InlineData(".json")]
    [InlineData(".objects.json")]
    public async Task An_incomplete_capture_uses_one_generated_layout(string missing)
    {
        Capture("G1_5", 1, [1, 1, 1, 1], 2, 2);
        File.Delete(Path.Combine(_folder, "G1_5_seed1" + missing));

        var data = await Levels(ServerLevelsPoe2.Mode.Fallback).Load("G1_5", 1);

        Assert.Equal(("generated", 3, 2), (data.Source, data.Width, data.Height));
        Assert.False(data.Walkable!(2, 0));
        Assert.Single(Poe2Areas.Exits(Poe2Areas.ById("G1_5")!, data.Objects!, [], data.Entrances));
        Assert.Equal(["G1_5:1"], _generated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_truncated_object_file_does_not_prevent_generation(bool prefer)
    {
        Capture("G1_5", 1, [1, 1, 1, 1], 2, 2, "[{");
        var mode = prefer ? ServerLevelsPoe2.Mode.Prefer : ServerLevelsPoe2.Mode.Fallback;
        var data = await Levels(mode).Load("G1_5", 1);
        Assert.Equal("generated", data.Source);
        Assert.NotEmpty(data.Objects!);
    }

    [Fact]
    public async Task A_partial_capture_is_still_usable_when_generation_fails()
    {
        Capture("G1_5", 1, [1, 0, 1, 1], 2, 2);
        File.Delete(Path.Combine(_folder, "G1_5_seed1.objects.json"));
        var levels = Levels(ServerLevelsPoe2.Mode.Fallback, (_, _) => throw new InvalidOperationException());

        var data = await levels.Load("G1_5", 1);

        Assert.Equal(["G1_5:1"], _generated);
        Assert.Equal("capture", data.Source);
        Assert.False(data.Walkable!(1, 0));
        Assert.Null(data.Objects);
    }

    [Fact]
    public async Task Turned_off_nothing_is_generated()
    {
        var none = await Levels(ServerLevelsPoe2.Mode.Off).Load("G1_5", 1);

        Assert.Equal("none", none.Source);
        Assert.Null(none.Walkable);
        Assert.Null(none.Objects);
        Assert.Empty(_generated);
        Assert.Equal(ServerLevelsPoe2.Mode.Prefer, ServerLevelsPoe2.ModeOf("1"));
        Assert.Equal(ServerLevelsPoe2.Mode.Off, ServerLevelsPoe2.ModeOf("0"));
        Assert.Equal(ServerLevelsPoe2.Mode.Fallback, ServerLevelsPoe2.ModeOf(null));
    }

    [Fact]
    public async Task A_failed_generation_leaves_the_capture_or_nothing()
    {
        Capture("G1_2", 1, [1, 1, 1, 1], 2, 2);
        var levels = Levels(ServerLevelsPoe2.Mode.Prefer, (_, _) => throw new InvalidOperationException("No suitable room found"));

        Assert.Equal("capture", (await levels.Load("G1_2", 1)).Source);
        Assert.Equal("none", (await levels.Load("G1_6", 1)).Source);
        Assert.Contains(_log, l => l.Contains("G1_6 seed 1 not generated (InvalidOperationException: No suitable room found)"));
    }

    [Fact]
    public async Task A_captured_exit_without_a_rule_takes_its_room_index_from_the_generation()
    {
        Capture("G1_5", 1, [1, 1, 1, 1, 1, 1], 3, 2, $$"""[{"type": "{{Animate}}", "model": "c.ao", "room": "{{RedValeRoom}}", "x": 1, "y": 0, "rotation": 0}]""");

        var data = await Levels(ServerLevelsPoe2.Mode.Fallback).Load("G1_5", 1);

        Assert.Equal("capture", data.Source);
        Assert.Equal(1, data.Entrances[RedValeRoom]);
        Assert.Equal(["G1_5:1"], _generated);
    }

    [Fact]
    public async Task The_self_check_compares_every_captured_act_one_area_with_its_generation()
    {
        Capture("G1_5", 1, [5, 5, 0, 1, 2, 0], 3, 2,
            $$"""[{"type": "{{Animate}}", "model": "c.ao", "room": "{{RedValeRoom}}", "x": 1, "y": 0, "rotation": 0}, {"type": "Metadata/MiscellaneousObjects/Waypoint", "model": "w.ao", "room": null, "x": 2, "y": 1, "rotation": 0}]""");
        Capture("G1_10", 3, [5, 5, 5, 1, 2, 0], 3, 2);
        Capture("Elsewhere", 1, [1], 1, 1);

        var lines = await Levels(ServerLevelsPoe2.Mode.Fallback).CheckCaptures();

        Assert.Equal(2, lines.Count);
        Assert.Contains(lines, l => l.StartsWith("self-check G1_5 seed 1: generation matches the capture"));
        Assert.Contains(lines, l => l.StartsWith("self-check G1_10 seed 3: generation DIFFERS FROM the capture") && l.Contains("1 of 6 cells differ"));
        Assert.Empty(await Levels(ServerLevelsPoe2.Mode.Off).CheckCaptures());
    }

    // The boss framework (wave 75): a generated area carries its rooms' named points; a captured one takes its
    // generation's when asked, if the grid sizes agree, and none when the generation is off.
    [Fact]
    public async Task The_room_points_come_with_a_generated_level_and_are_added_to_a_capture_on_request()
    {
        var mapboss = new Poe2RoomPoint("mapboss", 2, 1, 0.5f, "Metadata/Terrain/Gallows/Act1/1_2/Rooms/Unique/boss_hagwitch_3.arm");
        Poe2Level WithPoint(string a, uint s) => MadeUp(a, s) with { Points = [mapboss] };

        var generated = await Levels(ServerLevelsPoe2.Mode.Fallback, WithPoint).Load("G1_5", 1);
        Assert.Equal([mapboss], generated.Points);

        Capture("G1_2", 1, [1, 1, 1, 1, 1, 1], 3, 2);
        var levels = Levels(ServerLevelsPoe2.Mode.Fallback, WithPoint);
        var captured = await levels.Load("G1_2", 1);
        Assert.Empty(captured.Points);
        Assert.Equal([mapboss], (await levels.WithPoints(captured, "G1_2", 1)).Points);

        Capture("G1_4", 1, [1, 1], 2, 1);                                    // another size: the generation is not this capture
        var other = await levels.Load("G1_4", 1);
        Assert.Empty((await levels.WithPoints(other, "G1_4", 1)).Points);
        var off = Levels(ServerLevelsPoe2.Mode.Off, WithPoint);
        Assert.Empty((await off.WithPoints(await off.Load("G1_2", 1), "G1_2", 1)).Points);
    }

    [Fact]
    public async Task The_tiles_story_glyphs_come_with_a_generated_level_and_a_captures_generation()
    {
        // The camp's "Proclamation" stands on its Encampment_01 tile, which no capture records (room lines only).
        const string Posting = "Metadata/NPC/Four_Act1/ClearfellPosting1";
        // Its model is the client's name for the .tmd record's model, "<mesh>;<.ao>" (TileObject.ClientModel).
        const string Notice = "Art/Models/Terrain/Woods/Tiles/Lumbermill/Encampment_01_notice.fmt;Metadata/Terrain/Woods/Lumbermill/Encampment_01_notice.ao";
        var glyph = new Poe2PlacedObject(Posting, Notice, null, 2, 1, 1.5f);
        Poe2Level WithGlyph(string a, uint s) => MadeUp(a, s) with { TileNpcs = [glyph] };
        var expected = new Poe2Areas.PlacedObject(Posting, glyph.Model, null, 2, 1, 1.5f);

        var generated = await Levels(ServerLevelsPoe2.Mode.Fallback, WithGlyph).Load("G1_5", 1);
        Assert.Equal([expected], generated.TileNpcs);
        Assert.DoesNotContain(generated.Objects!, o => o.Type == Posting);    // apart from the compared objects

        Capture("G1_town", 1, [1, 1, 1, 1, 1, 1], 3, 2);
        var levels = Levels(ServerLevelsPoe2.Mode.Fallback, WithGlyph);
        var captured = await levels.Load("G1_town", 1);
        Assert.Empty(captured.TileNpcs);
        Assert.Equal([expected], (await levels.WithPoints(captured, "G1_town", 1)).TileNpcs);
    }

    [Fact]
    public async Task A_capture_takes_its_room_lines_fixed_heights_from_the_generation()
    {
        // The Grelwood's Hooded One bound in the Tree of Souls: tree_of_souls.arm gives his line z −192; the walk-map
        // capture records the line without it.
        const string InTree = "Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree", Room = "Metadata/Terrain/Gallows/Act1/1_4/Rooms/tree_of_souls.arm";
        Poe2Level WithTree(string a, uint s) => MadeUp(a, s) with
        {
            Objects = [new(InTree, "Metadata/NPC/Four_Act1/hoodedmentor.ao", Room, 2, 1, 5.64f, -192)],
        };
        var generated = await Levels(ServerLevelsPoe2.Mode.Fallback, WithTree).Load("G1_5", 1);
        Assert.Equal(-192f, Assert.Single(generated.Objects!).Height);

        Capture("G1_4", 1, [1, 1, 1, 1, 1, 1], 3, 2,
            $$"""[{"type": "{{InTree}}", "model": "Metadata/NPC/Four_Act1/hoodedmentor.ao", "room": "{{Room}}", "x": 2, "y": 1, "rotation": 5.64}]""");
        var levels = Levels(ServerLevelsPoe2.Mode.Fallback, WithTree);
        var captured = await levels.Load("G1_4", 1);
        Assert.Null(Assert.Single(captured.Objects!).Height);
        Assert.Equal(-192f, Assert.Single((await levels.WithHeights(captured, "G1_4", 1)).Objects!).Height);
        var off = Levels(ServerLevelsPoe2.Mode.Off, WithTree);
        Assert.Null(Assert.Single((await off.WithHeights(await off.Load("G1_4", 1), "G1_4", 1)).Objects!).Height);
    }
}
