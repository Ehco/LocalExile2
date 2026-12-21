using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The Grelwood's Hooded One in the Tree of Souls (Agents/docs/poe2-npcs.md): bound up the trunk at his room
/// line's fixed height until TreeOfSoulsMentorReleased, then released in place (the tree one's on_transition, the fallen
/// one's on_state_released_1), and the fallen one placed although his .ot has a Preload.</summary>
public class TreeOfSoulsReleasePoe2Tests
{
    const string InTree = "Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree";
    const string Fallen = "Metadata/NPC/Four_Act1/HoodedMentorOldForest";
    const string Farrow = "Metadata/NPC/League/Expedition/Farrow/FarrowTreeOfSoulsSummon";
    const string Released = "TreeOfSoulsMentorReleased";

    static string Write(string json)
    {
        string path = Path.Combine(Path.GetTempPath(), $"server-objects-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        return path;
    }

    // server_objects.py's rows (build 26744644), the talk left out; "baseEvents" as written since 2026-12-01.
    const string Rows = """
        [
         {"id":"Metadata/NPC/Four_Act1/HoodedMentorOldForest","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","Transitionable","StateMachine","Preload"],"model":"Metadata/NPC/Four_Act1/hoodedmentor.ao","sharedStates":[["released",0],["visible",1]],"questFlagStates":[["released",1,"TreeOfSoulsMentorReleased"],["visible",0,"TreeOfSoulsReturnToUnaInClearfell"]],"talk":[],"npcRow":301,"talkFrom":null,"baseEvents":{"serialisationStartFlag":null}},
         {"id":"Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","Transitionable"],"model":"Metadata/NPC/Four_Act1/hoodedmentor.ao","sharedStates":[],"questFlagStates":[],"talk":[],"npcRow":300,"talkFrom":null,"baseEvents":{"serialisationStartFlag":null}},
         {"id":"Metadata/NPC/League/Expedition/Farrow/FarrowTreeOfSoulsSummon","components":["Positioned","StateMachine","MinimapIcon","BaseEvents","Animated","InteractionAction","Preload"],"model":null,"sharedStates":[["activated",0],["disable",0]],"questFlagStates":[],"talk":[],"npcRow":null,"baseEvents":{"serialisationStartFlag":"ExpeditionQuestCatacombsUnlocked"}}
        ]
        """;

    // The G1_4 capture's lines of tree_of_souls.arm (seed 1), with the fixed height the generation gives the tree one.
    static readonly Poe2Areas.PlacedObject[] Captured =
    [
        new(Fallen, "Metadata/NPC/Four_Act1/hoodedmentor.ao", "Metadata/Terrain/Gallows/Act1/1_4/Rooms/tree_of_souls.arm", 1288, 558, 5.680394f),
        new(InTree, "Metadata/NPC/Four_Act1/hoodedmentor.ao", "Metadata/Terrain/Gallows/Act1/1_4/Rooms/tree_of_souls.arm", 1292, 562, 5.640887f),
        new(Farrow, "Metadata/Effects/Spells/player_portal/rig.ao", "Metadata/Terrain/Gallows/Act1/1_4/Rooms/tree_of_souls.arm", 1257, 578, 0.41888f),
    ];

    static IReadOnlyList<ServerObjectPoe2> Placed(string json, List<string> notes)
    {
        string path = Write(json);
        try
        {
            var generated = Captured.Select(o => o.Type == InTree ? o with { Height = -192 } : o).ToList();
            return Poe2ServerObjects.InArea(Poe2Areas.WithHeights(Captured, generated), Poe2ServerObjects.Load(path), notes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_capture_takes_the_generated_room_lines_heights_by_type_and_cell()
    {
        Poe2Areas.PlacedObject[] generated = [Captured[1] with { Height = -192 }, Captured[0] with { X = 1, Height = -50 }];
        var objects = Poe2Areas.WithHeights(Captured, generated);
        Assert.Equal([null, -192f, null], objects.Select(o => o.Height));
        Assert.Same(Captured, Poe2Areas.WithHeights(Captured, [Captured[0]]));
    }

    [Fact]
    public void The_tree_hooded_one_is_created_up_the_trunk_with_a_fixed_height()
    {
        var notes = new List<string>();
        var tree = Placed(Rows, notes).Single(o => o.TypePath == InTree);
        Assert.Equal(-192f, tree.Height);
        byte[] blob = tree.Blob();
        // Object flags, base data; Positioned x, y, rotation, u16, flags0 0x04 (a fixed height), flags1, flags2, then
        // Positioned's reader 0x141de6120 reads the i32 (+0x440: −z / 7.8125 = 24.576, rounded) and the f32 z (+0x48c).
        Assert.Equal(Convert.FromHexString("0200" + "0C050000" + "32020000"), blob[..10]);
        Assert.Equal(Convert.FromHexString("0000" + "04" + "00" + "00" + "19000000" + "000040C3"), blob[14..27]);
        // An object without one keeps the 17 bytes, flags0 0.
        var fallen = Placed(Rows, notes).Single(o => o.TypePath == Fallen);
        Assert.Null(fallen.Height);
        Assert.Equal(0, fallen.Blob()[16]);
        Assert.Equal(1, fallen.Blob()[19]);   // right after the 17 bytes: Animated's bit 0 (an explicit model)
    }

    [Fact]
    public void The_fallen_hooded_one_is_placed_and_farrow_waits_for_his_start_flag()
    {
        var notes = new List<string>();
        var placed = Placed(Rows, notes);
        Assert.Empty(notes);
        var fallen = placed.Single(o => o.TypePath == Fallen);
        // Preload takes no bytes; it is after the StateMachine (index 7) and has an index on 1.0 only.
        Assert.Equal(7, fallen.ComponentIndex("StateMachine"));
        Assert.Equal(GameServer.Core.Protocol.Poe2Build.Is100, fallen.ComponentIndex("Preload") >= 0);
        Assert.True(fallen.Present(new HashSet<string>()));
        var farrow = placed.Single(o => o.TypePath == Farrow);
        Assert.Equal("ExpeditionQuestCatacombsUnlocked", farrow.AppearFlag);
        Assert.False(farrow.Present(new HashSet<string>()));
    }

    [Fact]
    public void Without_base_events_in_the_file_a_preload_type_is_left_out_as_before()
    {
        var notes = new List<string>();
        var placed = Placed(Rows.Replace(",\"baseEvents\":{\"serialisationStartFlag\":null}", "")
            .Replace(",\"baseEvents\":{\"serialisationStartFlag\":\"ExpeditionQuestCatacombsUnlocked\"}", ""), notes);
        Assert.Equal([InTree], placed.Select(o => o.TypePath));
        Assert.Equal(2, notes.Count);
    }

    [Fact]
    public void The_release_is_sent_in_place_so_the_client_plays_it()
    {
        var placed = Placed(Rows, []);
        var none = new HashSet<string>();
        var released = new HashSet<string> { Released };

        var tree = placed.Single(o => o.TypePath == InTree).ForFlags(none);
        Assert.True(tree.UpdatesInPlace(tree.ForFlags(released), [Released]));
        Assert.Equal(1, tree.TransitionState);
        // The tree one's Transitionable (index 6) to 2: on_transition plays idle_tree_descend_01 and the ReleaseSin interlude.
        var update = Assert.Single(InstanceSessionPoe2.InPlaceUpdates(0x1234, tree, tree.ForFlags(released)));
        Assert.Equal(InstanceProgressionPoe2.ComponentUpdate(0x1234, 6, [2]), update);

        var fallen = placed.Single(o => o.TypePath == Fallen).ForFlags(none);
        var after = fallen.ForFlags(released);
        Assert.True(fallen.UpdatesInPlace(after, [Released]));
        Assert.Equal(1, after.State("released"));
        // The release is his transition too (on_transition: SetStateTo( released, 1 )).
        Assert.Equal((1, 2), (fallen.TransitionState, after.TransitionState));
        // The fallen one's StateMachine (index 7): on_state_released_1 shows him descending and lying down; then his
        // Transitionable (index 6).
        Assert.Equal([InstanceProgressionPoe2.ComponentUpdate(0x1235, 7, after.StateMachineData()), InstanceProgressionPoe2.ComponentUpdate(0x1235, 6, [2])],
            InstanceSessionPoe2.InPlaceUpdates(0x1235, fallen, after));

        // Nothing changes, nothing is sent; other types are still created again.
        Assert.Empty(InstanceSessionPoe2.InPlaceUpdates(0x1235, after, after));
        var farrow = placed.Single(o => o.TypePath == Farrow);
        Assert.False(farrow.UpdatesInPlace(farrow.WithState("activated", 1), [Released]));
    }

    [Fact]
    public void After_the_release_the_fallen_one_is_created_transitioned_so_he_is_drawn()
    {
        // create_untransitioned is the only event that hides him and no later create event shows him again: a visit
        // after the release creates him transitioned (create_transitioned does not hide him) with released 1
        // (create_state_released_1: idle_laying_01, untargetable).
        var fallen = Placed(Rows, []).Single(o => o.TypePath == Fallen);
        var later = fallen.ForFlags(new HashSet<string> { Released });
        Assert.Equal(((byte)2, (int?)1, (int?)1), (later.TransitionState, later.State("released"), later.State("visible")));
        // Transitionable's u8, before the StateMachine's 6 bytes (2 states, 0 timers, 1 02, 1 02) and the tasks byte.
        Assert.Equal(Convert.FromHexString("02" + "0200" + "0102" + "0102" + "00"), later.Blob()[^8..]);

        // "The Wound" (TreeOfSoulsReturnToUnaInClearfell): only visible moves, which only create_state_released_1's
        // IfState( visible, 0 … DisableRendering ) acts on: created again, not in place.
        var gone = new HashSet<string> { Released, "TreeOfSoulsReturnToUnaInClearfell" };
        Assert.False(later.UpdatesInPlace(later.ForFlags(gone), ["TreeOfSoulsReturnToUnaInClearfell"]));
        Assert.Equal(0, later.ForFlags(gone).State("visible"));
    }
}
