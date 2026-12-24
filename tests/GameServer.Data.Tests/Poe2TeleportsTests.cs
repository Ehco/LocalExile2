using GameServer.Data.Terrain;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>The in-area teleports a room line's <c>transition="teleportN…"</c> names (<see cref="Poe2Teleports"/>), on
/// made-up rooms written as Ogham Manor's lift rooms are.</summary>
public class Poe2TeleportsTests
{
    const string Lift = "Metadata/Test/Lift", Top = "r/top.arm", Bottom = "r/bottom.arm";

    static readonly Dictionary<string, string> Files = new()
    {
        [Lift + "Down.ot"] = $"version 3\nextends \"{Lift}\"\n\nclient\n{{\n\tInteractionAction\n\t{{\n\t\tinteraction_duration = 99\n\t}}\n}}",
        [Lift + ".ot"] = """
            version 3
            extends "Metadata/Test/Transition"
            extends "Metadata/Test/WakeGroup"

            AreaTransition
            {
                teleport_delay = 1.5
            }

            InteractionAction
            {
                // interaction_distance_override = 1
                interaction_distance_override = 5
                interaction_duration = 4.0
            }
            """,
        ["Metadata/Test/Transition.ot"] = "version 3\nextends \"nothing\"\n\nInteractionAction\n{\n\tinteraction_duration = 7\n\tother = \"far\"\n}",
        ["Metadata/Test/WakeGroup.ot"] = "version 3\nabstract\nextends \"nothing\"",
    };

    static string? Text(string path) => Files.GetValueOrDefault(path);
    static int? ClientString(string id) => id == "Arena" ? 111 : null;

    static (PlacedTileObject, string) Line(string type, string room, int x, int y, string? transition = null) =>
        (new(type, "m.ao", x, y, 1.5f, float.NaN, Transition: transition), room);

    [Theory]
    [InlineData("teleport5-Arena", 5, false, "Arena")]
    [InlineData("teleport6-%areaname%", 6, false, "%areaname%")]
    [InlineData("teleport1", 1, false, null)]
    [InlineData("teleport12disabled", 12, true, null)]
    [InlineData("teleport3disabled-Descend", 3, true, "Descend")]
    public void A_teleport_is_its_number_its_state_and_its_label(string value, int number, bool disabled, string? label) =>
        Assert.Equal((number, disabled, label), Poe2Teleports.Parse(value));

    [Theory]
    [InlineData("entrance1")]
    [InlineData("teleport")]
    [InlineData("")]
    [InlineData(null)]
    public void Other_transitions_are_no_teleport(string? value) => Assert.Null(Poe2Teleports.Parse(value));

    [Fact]
    public void A_room_line_keeps_its_transition()
    {
        var room = RoomFile.Parse("""
            version 36
            1
            "Metadata/Test/a.et"
            "boss_entry"
            k 1 1 1 1 0 0 3 3 3 3 3 3 3 3 2 2 2 2 0 0 0 0 3
            231 122 4.71239 "telepad6"
            -1
            k 1 1 1 1 0 0 3 3 3 3 3 3 3 3 2 2 2 2 0 0 0 0 3
            232 122 0 -1.5708 0 0 -0.7 0.7 0 0 0 0.65 "a.ao" "Metadata/Test/LiftDown" 1 transition="teleport5-Arena"
            231 122 0 -1.5708 0 0 -0.7 0.7 0 0 0 1 "b.ao" "Metadata/Test/LiftUpEnd" 0
            """);

        Assert.Null(room.Problem);
        Assert.Equal(["teleport5-Arena", null], room.Doodads.Select(d => d.Transition));
    }

    [Fact]
    public void A_teleport_leads_to_the_telepad_of_its_number_in_the_other_room()
    {
        var notes = new List<string>();
        var teleports = Poe2Teleports.Pair(
            [
                Line(Lift + "Down", Top, 232, 122, "teleport5-Arena"),
                Line(Lift + "UpEnd", Top, 231, 122),
                Line(Lift + "Up", Bottom, 621, 108, "teleport6-%areaname%"),
                Line(Lift + "DownEnd", Bottom, 620, 108),
                Line("Metadata/Test/Exit", Top, 1, 1, "entrance1"),
            ],
            [new("telepad6", 231, 122, 0, Top), new("telepad5", 620, 108, 0, Bottom), new("mapboss", 5, 5, 0, Bottom)],
            Text, ClientString, notes);

        Assert.Empty(notes);
        Assert.Equal(2, teleports.Count);
        var down = teleports[0];
        Assert.Equal((232, 122, 620, 108, Bottom), (down.X, down.Y, down.ToX, down.ToY, down.ToRoom));
        Assert.Equal((5, false, "Arena", 111), (down.Number, down.Disabled, down.Label, down.LabelRow));
        Assert.Equal((Lift + "DownEnd", 620, 108), (down.Exit!.Type, down.Exit.X, down.Exit.Y));
        Assert.Equal((5, 4f, 1.5f), (down.Reach, down.InteractionSeconds, down.TeleportDelay));
        var up = teleports[1];
        Assert.Equal((231, 122, Top), (up.ToX, up.ToY, up.ToRoom));
        Assert.Equal((Poe2Teleports.AreaName, null), (up.Label, up.LabelRow));
        Assert.Equal(Lift + "UpEnd", up.Exit!.Type);
    }

    [Fact]
    public void A_teleport_without_one_telepad_of_its_number_is_left_out_with_a_note()
    {
        var notes = new List<string>();
        var teleports = Poe2Teleports.Pair([Line(Lift, Top, 10, 20, "teleport1"), Line(Lift, Top, 30, 40, "teleport2")],
            [new("telepad2", 1, 1, 0, Top), new("telepad2", 2, 2, 0, Bottom)], Text, ClientString, notes);

        Assert.Empty(teleports);
        Assert.Equal(["in-area teleport1 at (10, 20) in r/top.arm: 0 telepads, left out",
            "in-area teleport2 at (30, 40) in r/top.arm: 2 telepads, left out"], notes);
    }

    [Theory]
    [InlineData("InteractionAction", "interaction_duration", "4.0")]              // the nearest type's, not the client part's
    [InlineData("InteractionAction", "interaction_distance_override", "5")]       // not the comment
    [InlineData("InteractionAction", "other", "far")]                             // inherited
    [InlineData("AreaTransition", "interaction_duration", null)]                  // another component's
    public void An_object_types_value_comes_from_the_nearest_type_that_has_it(string component, string key, string? value) =>
        Assert.Equal(value, Poe2Teleports.ObjectTypeValue(Text, Lift + "Down", component, key));
}
