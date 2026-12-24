using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 wave 86: the current checkpoint (S→C 0x6b), travel between lit checkpoints on the area map (the
/// destination list S→C wire 0x355, the map S→C 0x98 kind 0x2a, the pick C→S wire 0x356), Resurrect at the current one,
/// the checkpoints' footprint on the walk estimate, and in-area transitions (Ogham Manor's stairs).</summary>
public class CheckpointTravelPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] WalkEast = Convert.FromHexString("00630080B400000000");
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static readonly string[] Components =
        ["Positioned", "BaseEvents", "Animated", "MinimapIcon", "StateMachine", "ControlZone", "InteractionAction"];
    static readonly Poe2ServerObjects.ObjectType Type = new(ServerObjectPoe2.CheckpointPath, Components,
        "Metadata/MiscellaneousObjects/Checkpoints/EzomytePlayerCheckpoint.ao",
        [[Json("\"checkpoint_state\""), Json("0")], [Json("\"reveal_minimap\""), Json("0")]]);

    static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    static ServerObjectPoe2 Checkpoint(int x, int y) => Poe2ServerObjects.Of(Type, x, y, model: "c.ao");

    sealed class Saved { public IReadOnlyList<int>? Checkpoints; public int Saves; }

    // The player at (x, y) walking 10 cells/s; no monsters or exits unless given, so the first server object is 0x1001.
    static InstanceSessionPoe2 Session(Saved saved, IEnumerable<int>? activated = null, int x = 200, int y = 200,
        IReadOnlyList<Poe2Monster>? monsters = null, IReadOnlyList<AreaTransitionObjectPoe2>? exits = null,
        bool travel = true, bool current = true, IEnumerable<string>? waypoints = null, params ServerObjectPoe2[] objects)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: x, GridY: y, Life: 58,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
            walkSpeed: 10, serverObjects: objects, monsters: monsters, exits: exits, random: new Random(1),
            checkpoints: activated, onCheckpoints: list => { saved.Checkpoints = list; saved.Saves++; },
            area: waypoints is null ? null : Poe2Areas.ById("G1_2"), waypoints: waypoints)
        { CheckpointTravel = travel, SendCurrentCheckpoint = current };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static bool Is(byte[] m, ushort id) => m.Length >= 2 && m[0] == id >> 8 && m[1] == (id & 0xff);

    // C→S wire 0x356 (code 0x353): the area map's node `number` picked.
    static byte[] Pick(byte number) => [0x03, 0x53, 0x00, number];

    static ServerObjectPoe2 Waypoint(int x, int y) => new("Metadata/MiscellaneousObjects/Waypoint", x, y,
        ["Positioned", "BaseEvents", "Animated", "HideoutDoodad", "MinimapIcon", "InteractionAction"]);

    [Fact]
    public void The_current_checkpoint_message_is_the_route_and_the_object_id()
    {
        Assert.Equal("006B" + "00" + "00001002", Convert.ToHexString(InstanceCheckpointsPoe2.CurrentCheckpoint(0x1002)));
        Assert.Equal(InstanceCheckpointsPoe2.CurrentCheckpointLength, InstanceCheckpointsPoe2.CurrentCheckpoint(1).Length);
    }

    [Fact]
    public void Entering_names_the_current_checkpoint_after_the_objects()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10,
            serverObjects: [Checkpoint(400, 400), Checkpoint(600, 600)], checkpoints: [1, 0]);

        var sent = session.Handle(AreaGenerated, 0).ToList();

        int current = sent.FindIndex(m => Is(m, InstanceCheckpointsPoe2.CurrentCheckpointId));
        Assert.Equal(InstanceCheckpointsPoe2.CurrentCheckpoint(0x1001), sent[current]);   // the last of the list: 0
        int created = sent.FindLastIndex(m => Is(m, 0x2f7));
        Assert.True(current > created);
    }

    [Fact]
    public void Without_a_lit_checkpoint_or_with_the_switch_off_none_is_named()
    {
        var none = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10,
            serverObjects: [Checkpoint(400, 400)]);
        Assert.DoesNotContain(none.Handle(AreaGenerated, 0), m => Is(m, InstanceCheckpointsPoe2.CurrentCheckpointId));

        var off = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10,
            serverObjects: [Checkpoint(400, 400)], checkpoints: [0]) { SendCurrentCheckpoint = false };
        Assert.DoesNotContain(off.Handle(AreaGenerated, 0), m => Is(m, InstanceCheckpointsPoe2.CurrentCheckpointId));
    }

    [Fact]
    public void Walking_by_an_older_lit_checkpoint_makes_it_current_and_saves_the_order()
    {
        var saved = new Saved();
        // Lit 0 then 1 (1 current); the player stands by 0.
        var session = Session(saved, activated: [0, 1], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);

        var sent = session.Tick(0);

        Assert.Equal([InstanceCheckpointsPoe2.CurrentCheckpoint(0x1001)], sent);
        Assert.Equal([1, 0], saved.Checkpoints);
        Assert.Equal(0, session.LastCheckpoint);
        Assert.Empty(session.Tick(0.5));                       // no change, nothing again
        Assert.Equal(1, saved.Saves);
    }

    [Fact]
    public void The_destination_list_is_the_route_a_count_and_flag_number_x_y_per_entry()
    {
        // tuple<u8 number, bool boss, Location>: the boss flag in bit 7 of the number's byte, the cell as two u16 BE.
        Assert.Equal("0352" + "00" + "03" + "00" + "0249" + "0540" + "02" + "0148" + "03F6" + "85" + "040D" + "0216",
            Convert.ToHexString(InstanceCheckpointsPoe2.List(
                [new(0, false, 585, 1344), new(2, false, 328, 1014), new(5, true, 1037, 534)])));
        Assert.Equal("035200" + "00", Convert.ToHexString(InstanceCheckpointsPoe2.List([])));
        // The area map opens with 0x98 kind 0x2a: the checkpoint's object, then its number ("You are here").
        Assert.Equal("0098" + "00" + "2A" + "00001002" + "00000003" + "00000000" + "00000000",
            Convert.ToHexString(InstanceCheckpointsPoe2.OpenMap(0x1002, 3)));
        Assert.Equal((byte)2, InstanceCheckpointsPoe2.ReadTravel(Pick(2)));
        Assert.Null(InstanceCheckpointsPoe2.ReadTravel([0x03, 0x53, 0x00]));
        Assert.True(InstanceCheckpointsPoe2.IsListRequest(Convert.FromHexString("035100")));
    }

    [Fact]
    public void The_client_wire_ids_split_into_the_list_request_and_the_pick()
    {
        // Wire 0x354 and 0x356 (build 26744644) are code 0x351 and 0x353; the pick is 4 bytes.
        var messages = InstanceSessionPoe2.Split(Convert.FromHexString("035400" + "03560002" + "035400"), out int rest,
            Poe2WireIds.Client055f);

        Assert.Equal(["035100", "03530002", "035100"], messages.Select(Convert.ToHexString));
        Assert.Equal(10, rest);
    }

    [Fact]
    public void Entering_lists_the_lit_checkpoints_and_the_activated_waypoint()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10,
            serverObjects: [Checkpoint(400, 400), Waypoint(300, 300), Checkpoint(600, 610), Checkpoint(800, 800)],
            checkpoints: [2, 0], area: Poe2Areas.ById("G1_2"), waypoints: ["G1_2"]);

        var sent = session.Handle(AreaGenerated, 0).ToList();

        // Waypoint 0, then checkpoints 1 and 3 (positions 0 and 2 + 1), in number order; checkpoint 2 is unlit.
        var list = Assert.Single(sent, m => Is(m, InstanceCheckpointsPoe2.ListId));
        Assert.Equal(InstanceCheckpointsPoe2.List([new(0, false, 300, 300), new(1, false, 400, 400), new(3, false, 800, 800)]), list);
        Assert.True(sent.IndexOf(list) > sent.FindLastIndex(m => Is(m, 0x2f7)));
        Assert.Empty(session.Tick(1));                         // unchanged: not again
    }

    [Fact]
    public void Without_a_lit_checkpoint_no_list_goes_out_but_a_request_is_answered()
    {
        var session = Session(new Saved(), objects: [Checkpoint(400, 400)]);
        Assert.DoesNotContain(session.Tick(1), m => Is(m, InstanceCheckpointsPoe2.ListId));

        Assert.Equal([InstanceCheckpointsPoe2.List([])], session.Handle(Convert.FromHexString("035100"), 1));

        // An area without checkpoints, or with the travel off: nothing to answer.
        Assert.Empty(Session(new Saved()).Handle(Convert.FromHexString("035100"), 1));
        Assert.Empty(Session(new Saved(), activated: [0], travel: false, objects: [Checkpoint(205, 200)])
            .Handle(Convert.FromHexString("035100"), 1));
    }

    [Fact]
    public void Lighting_a_checkpoint_sends_the_list_again()
    {
        var session = Session(new Saved(), activated: [1], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);

        var lit = session.Tick(0);

        Assert.Equal(InstanceCheckpointsPoe2.List([new(1, false, 205, 200), new(2, false, 600, 600)]),
            Assert.Single(lit, m => Is(m, InstanceCheckpointsPoe2.ListId)));
    }

    [Fact]
    public void A_click_on_a_lit_checkpoint_walks_up_and_opens_the_area_map_there()
    {
        var session = Session(new Saved(), activated: [0, 1], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        session.Tick(0);

        // The far one: the player walks up first (0x1c8), no travel on the click itself.
        var click = session.Handle(Click(0x1002), 1);
        Assert.Equal("01C8", Convert.ToHexString(Assert.Single(click), 0, 2));
        Assert.DoesNotContain(click, m => Is(m, InstanceMovementPoe2.TeleportId));

        // The near one: once there, the map opens with it as "You are here" (number 1).
        session = Session(new Saved(), activated: [1, 0], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        session.Handle(Click(0x1001), 1);
        var arrived = Enumerable.Range(11, 20).SelectMany(i => session.Tick(i * 0.1)).ToList();
        Assert.Contains(InstanceCheckpointsPoe2.OpenMap(0x1001, 1), arrived);

        // With the travel off a click only activates, as before.
        var off = Session(new Saved(), activated: [0], travel: false, objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        off.Handle(Click(0x1001), 1);
        Assert.DoesNotContain(Enumerable.Range(11, 20).SelectMany(i => off.Tick(i * 0.1)), m => Is(m, InstanceWaypointsPoe2.OpenUiId));
    }

    [Fact]
    public void A_pick_on_the_map_while_at_a_lit_checkpoint_travels_there()
    {
        var saved = new Saved();
        var logged = new List<string>();
        var session = Session(saved, activated: [1, 0], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        session.CheckpointLog = logged.Add;

        var sent = session.Handle(Pick(2), 1);

        // Beside it, on the side the player came from (4 cells toward (200, 200)), then named current.
        Assert.Equal([InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, 597, 597),
            InstanceCheckpointsPoe2.CurrentCheckpoint(0x1002)], sent);
        Assert.Equal((597, 597), session.Walk.Cell(1));
        Assert.Equal(1, session.LastCheckpoint);
        Assert.Equal([0, 1], saved.Checkpoints);
        Assert.Equal(["checkpoint travel to checkpoint 1 at (600, 600)"], logged);
        Assert.Empty(session.Tick(1.5));                       // already current there
    }

    [Fact]
    public void A_pick_while_walking_stops_the_walk_before_the_travel()
    {
        var session = Session(new Saved(), activated: [1, 0], objects: [Checkpoint(200, 206), Checkpoint(600, 600)]);
        session.Handle(WalkEast, 0.5);
        Assert.True(session.Walk.Walking);
        var from = session.Walk.Cell(0.8);

        var sent = session.Handle(Pick(2), 0.8);

        var to = session.Walk.Cell(0.8);
        Assert.Equal([InstanceMovementPoe2.DirectionMoveEcho(InstanceSessionPoe2.DefaultPlayerId, 0, 0, from.X, from.Y),
            InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, to.X, to.Y),
            InstanceCheckpointsPoe2.CurrentCheckpoint(0x1002)], sent);
        Assert.False(session.Walk.Walking);
    }

    [Fact]
    public void A_pick_of_number_0_travels_to_the_activated_waypoint()
    {
        var session = Session(new Saved(), activated: [0], waypoints: ["G1_2"],
            objects: [Checkpoint(205, 200), Waypoint(600, 600)]);

        var sent = session.Handle(Pick(0), 1);

        Assert.Equal([InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, 597, 597)], sent);
        Assert.Equal(0, session.LastCheckpoint);               // a waypoint is no checkpoint: the current one stays

        // Not activated: refused.
        var unlit = Session(new Saved(), activated: [0], waypoints: ["G1_town"], objects: [Checkpoint(205, 200), Waypoint(600, 600)]);
        Assert.Empty(unlit.Handle(Pick(0), 1));
    }

    [Fact]
    public void A_pick_is_refused_unless_at_a_lit_checkpoint_and_to_another_lit_one()
    {
        var logged = new List<string>();

        // The target is not lit, or not a checkpoint of the area.
        var unlit = Session(new Saved(), activated: [0], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        unlit.CheckpointLog = logged.Add;
        Assert.Empty(unlit.Handle(Pick(2), 1));
        Assert.Empty(unlit.Handle(Pick(9), 1));

        // The player stands at no lit checkpoint.
        var away = Session(new Saved(), activated: [0, 1], x: 300, y: 300, objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        away.CheckpointLog = logged.Add;
        Assert.Empty(away.Handle(Pick(2), 1));

        // The travel is off.
        Assert.Empty(Session(new Saved(), activated: [0, 1], travel: false, objects: [Checkpoint(205, 200), Checkpoint(600, 600)])
            .Handle(Pick(2), 1));

        // "You are here": the one the player stands at.
        var here = Session(new Saved(), activated: [0, 1], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        here.CheckpointLog = logged.Add;
        Assert.Empty(here.Handle(Pick(1), 1));

        Assert.Equal(["checkpoint travel to number 2 refused: not a lit checkpoint",
            "checkpoint travel to number 9 refused: not a lit checkpoint",
            "checkpoint travel to number 2 refused: the player at (300, 300) stands at no lit checkpoint",
            "checkpoint travel to number 1 refused: already at it"], logged);
    }

    [Fact]
    public void Travel_to_an_unlit_checkpoint_is_refused()
    {
        var session = Session(new Saved(), activated: [0], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);

        Assert.Empty(session.TravelToCheckpoint(1, 1));
        Assert.Empty(session.TravelToCheckpoint(7, 1));
        Assert.Equal(0, session.LastCheckpoint);
    }

    // The player (life 58) at (200, 200), a zombie at (205, 200) that kills it in one swing.
    static Poe2Monster Killer(int x, int y)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        return new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(x, y, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, new Poe2Monsters.Attack(60, 60, 2000, 7, 21391, 26777));
    }

    [Fact]
    public void Resurrect_revives_beside_the_checkpoint_travelled_to()
    {
        // The monster's id comes first: the checkpoints are 0x1002 and 0x1003. The zombie waits by the second one.
        var session = Session(new Saved(), activated: [1, 0], monsters: [Killer(603, 600)],
            objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        Assert.Contains(session.Handle(Pick(2), 0), m => Is(m, InstanceMovementPoe2.TeleportId));
        for (int i = 0; i <= 40 && session.PlayerLife > 0; i++) session.Tick(i * 0.25);
        Assert.Equal(0, session.PlayerLife);

        var revive = session.Handle(Convert.FromHexString("006C0000"), 20);

        var teleport = revive.Single(m => Is(m, InstanceMovementPoe2.TeleportId));
        var (x, y) = session.Walk.Cell(20);
        Assert.Equal(InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, x, y), teleport);
        Assert.InRange(Math.Max(Math.Abs(x - 600), Math.Abs(y - 600)), InstanceSessionPoe2.CheckpointRespawnOffset - 1,
            InstanceSessionPoe2.CheckpointRespawnOffset + 4);
        Assert.Equal(1, session.LastCheckpoint);
    }

    [Fact]
    public void A_checkpoint_blocks_the_walk_estimate_over_its_footprint()
    {
        Assert.True(InstanceSessionPoe2.CheckpointsBlockWalk);     // on unless Game_POE2_CHECKPOINT_BLOCK=0
        var session = Session(new Saved(), objects: [Checkpoint(230, 200)]);

        session.Handle(WalkEast, 0);

        // Cells 228 to 232 are the footprint (object_size 2): the walk stops in front of it.
        Assert.Equal((227, 200), session.Walk.Cell(10));
    }

    // server-objects.json rows of the three checkpoint types and one the campaign places in the Red Vale, cut to what the
    // checkpoints read. Only Checkpoint_Endgame_Boss.ot has set_boss_checkpoint; CheckpointBoss_Rustking.ot, for all its
    // name, extends the ordinary checkpoint.
    const string MapTypes = """
        [
         {"id":"Metadata/MiscellaneousObjects/Checkpoint","components":["Positioned","BaseEvents","Animated","MinimapIcon","StateMachine","ControlZone","InteractionAction"],
          "model":"c.ao","sharedStates":[["checkpoint_state",0],["reveal_minimap",0]],"baseEvents":{"serialisationStartFlag":null}},
         {"id":"Metadata/MiscellaneousObjects/CheckpointBoss_Rustking","components":["Positioned","BaseEvents","Animated","MinimapIcon","StateMachine","InteractionAction"],
          "model":"c.ao","sharedStates":[["checkpoint_state",0],["reveal_minimap",0]],"baseEvents":{"serialisationStartFlag":null}},
         {"id":"Metadata/MiscellaneousObjects/Checkpoints/Checkpoint_Endgame","components":["Positioned","BaseEvents","Animated","MinimapIcon","StateMachine","ControlZone","InteractionAction"],
          "model":"c.ao","sharedStates":[["checkpoint_state",0],["reveal_minimap",0]],"baseEvents":{"serialisationStartFlag":null}},
         {"id":"Metadata/MiscellaneousObjects/Checkpoints/Checkpoint_Endgame_Boss","components":["Positioned","BaseEvents","Animated","MinimapIcon","StateMachine","ControlZone","InteractionAction"],
          "model":"c.ao","sharedStates":[["checkpoint_state",0],["reveal_minimap",0]],"baseEvents":{"serialisationStartFlag":null,"bossCheckpoint":true}},
         {"id":"Metadata/MiscellaneousObjects/Waypoint","components":["Positioned","BaseEvents","Animated","HideoutDoodad","MinimapIcon","InteractionAction"],
          "model":"w.ao","baseEvents":{"serialisationStartFlag":null}}
        ]
        """;

    // What an area places, as the level gives it, made server objects by the types above. In this order: a checkpoint, the
    // waypoint, the boss's checkpoint, the one that only has "Boss" in its name, a map's ordinary checkpoint.
    static ServerObjectPoe2[] MixedArea()
    {
        string file = Path.Combine(Path.GetTempPath(), $"server-objects-{Guid.NewGuid():N}.json");
        File.WriteAllText(file, MapTypes);
        try
        {
            const string Folder = "Metadata/MiscellaneousObjects/";
            var notes = new List<string>();
            var objects = Poe2ServerObjects.InArea(
                [
                    new(Folder + "Checkpoint", null, "r/entry.arm", 205, 200, 0),
                    new(Folder + "Waypoint", null, "r/entry.arm", 300, 300, 0),
                    new(Folder + "Checkpoints/Checkpoint_Endgame_Boss", null, "r/boss.arm", 600, 610, 0),
                    new(Folder + "CheckpointBoss_Rustking", null, "r/other.arm", 700, 700, 0),
                    new(Folder + "Checkpoints/Checkpoint_Endgame", null, "r/middle.arm", 800, 820, 0),
                ], Poe2ServerObjects.Load(file), notes);
            Assert.Empty(notes);
            return [.. objects];
        }
        finally { File.Delete(file); }
    }

    // The mixed area's object ids: 0x1001 on, in placing order.
    const uint Ordinary = 0x1001, Boss = 0x1003, MapOrdinary = 0x1005;

    static readonly InstanceCheckpointsPoe2.Destination ToWaypoint = new(0, false, 300, 300), ToOrdinary = new(1, false, 205, 200),
        ToBoss = new(2, true, 600, 610), ToMapOrdinary = new(3, false, 800, 820);

    static List<byte[]> Lists(IEnumerable<byte[]> sent) => [.. sent.Where(m => Is(m, InstanceCheckpointsPoe2.ListId))];

    [Fact]
    public void Only_the_boss_checkpoint_of_a_mixed_area_has_the_boss_flag()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 400, GridY: 400, Life: 58), walkSpeed: 10,
            serverObjects: MixedArea(), checkpoints: [2, 1, 0], area: Poe2Areas.ById("G1_2"), waypoints: ["G1_2"]);

        var list = Assert.Single(Lists(session.Handle(AreaGenerated, 0)));

        // The numbers are the places among the area's checkpoints + 1, the boss's as any other. The Red Vale's type is
        // still no checkpoint, so it takes no number.
        Assert.Equal(InstanceCheckpointsPoe2.List([ToWaypoint, ToOrdinary, ToBoss, ToMapOrdinary]), list);
        Assert.Equal("0352" + "00" + "04" + "00" + "012C" + "012C" + "01" + "00CD" + "00C8" + "82" + "0258" + "0262" + "03" + "0320" + "0334",
            Convert.ToHexString(list));
    }

    [Fact]
    public void A_boss_checkpoint_is_listed_only_once_it_is_lit()
    {
        var saved = new Saved();
        var session = Session(saved, activated: [2, 0], x: 580, y: 610, objects: MixedArea());
        Assert.Equal([InstanceCheckpointsPoe2.List([ToOrdinary, ToMapOrdinary])], session.Handle(Convert.FromHexString("035100"), 0));
        Assert.Empty(session.Handle(Pick(2), 0));                  // no travel to it either

        // Walking up to it lights it like any other: its states, the list again, then the current checkpoint.
        session.Handle(WalkEast, 0);
        Assert.Empty(session.Tick(0.5));                           // at 585: 15 cells off
        var lit = session.Tick(1);

        Assert.Equal([0x02f9, InstanceCheckpointsPoe2.ListId, InstanceCheckpointsPoe2.CurrentCheckpointId], lit.Select(m => m[0] << 8 | m[1]));
        Assert.EndsWith("0200" + "0102" + "0102", Convert.ToHexString(lit[0]));   // 2 states: checkpoint_state 1, reveal_minimap 1
        Assert.Equal(InstanceCheckpointsPoe2.List([ToOrdinary, ToBoss, ToMapOrdinary]), lit[1]);
        Assert.Equal(InstanceCheckpointsPoe2.CurrentCheckpoint(Boss), lit[2]);
        Assert.Equal([2, 0, 1], saved.Checkpoints);
        Assert.Empty(session.Tick(1.1));
    }

    [Fact]
    public void The_map_opened_again_and_a_new_session_keep_the_boss_flag()
    {
        var all = InstanceCheckpointsPoe2.List([ToOrdinary, ToBoss, ToMapOrdinary]);
        // At the boss's checkpoint: each click opens the map there ("You are here" is number 2), the list with it.
        var session = Session(new Saved(), activated: [0, 2, 1], x: 604, y: 610, objects: MixedArea());
        for (int visit = 0; visit < 2; visit++)
        {
            session.Handle(Click(Boss), 1 + visit * 5);
            var opened = Enumerable.Range(1, 30).SelectMany(i => session.Tick(1 + visit * 5 + i * 0.1)).ToList();
            Assert.Equal([all], Lists(opened));
            Assert.Contains(InstanceCheckpointsPoe2.OpenMap(Boss, 2), opened);
        }

        // Entered again with what was saved: the same list.
        var again = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 400, GridY: 400, Life: 58), walkSpeed: 10,
            serverObjects: MixedArea(), checkpoints: session.ActivatedCheckpoints);
        Assert.Equal([all], Lists(again.Handle(AreaGenerated, 0)));
    }

    [Fact]
    public void Travel_to_the_boss_checkpoint_and_back_goes_by_its_number()
    {
        var saved = new Saved();
        var session = Session(saved, activated: [1, 2, 0], objects: MixedArea());

        var there = session.Handle(Pick(2), 1);

        Assert.Equal(2, there.Count);
        Assert.True(Is(there[0], InstanceMovementPoe2.TeleportId));
        Assert.Equal(InstanceCheckpointsPoe2.CurrentCheckpoint(Boss), there[1]);
        var (x, y) = session.Walk.Cell(1);
        Assert.InRange(Math.Max(Math.Abs(x - 600), Math.Abs(y - 610)), InstanceSessionPoe2.CheckpointFootprint + 1, InstanceSessionPoe2.CheckpointActivationReach);
        Assert.Equal([2, 0, 1], saved.Checkpoints);

        Assert.Equal(InstanceCheckpointsPoe2.CurrentCheckpoint(MapOrdinary), session.Handle(Pick(3), 2)[1]);
        Assert.Equal(InstanceCheckpointsPoe2.CurrentCheckpoint(Ordinary), session.Handle(Pick(1), 3)[1]);
        Assert.Empty(session.Handle(Pick(4), 4));                  // the Red Vale's has no number
    }

    [Fact]
    public void Resurrect_revives_beside_the_boss_checkpoint()
    {
        // The monster's id comes first, so the boss's checkpoint is 0x1004.
        var session = Session(new Saved(), activated: [1, 0], monsters: [Killer(603, 610)], objects: MixedArea());
        Assert.Contains(InstanceCheckpointsPoe2.CurrentCheckpoint(0x1004), session.Handle(Pick(2), 0));
        for (int i = 0; i <= 40 && session.PlayerLife > 0; i++) session.Tick(i * 0.25);
        Assert.Equal(0, session.PlayerLife);

        session.Handle(Convert.FromHexString("006C0000"), 20);

        var (x, y) = session.Walk.Cell(20);
        Assert.InRange(Math.Max(Math.Abs(x - 600), Math.Abs(y - 610)), InstanceSessionPoe2.CheckpointRespawnOffset - 1,
            InstanceSessionPoe2.CheckpointRespawnOffset + 4);
        Assert.Equal(1, session.LastCheckpoint);
        Assert.Equal([InstanceCheckpointsPoe2.List([ToOrdinary, ToBoss])], session.Handle(Convert.FromHexString("035100"), 21));
    }

    [Theory]
    [InlineData(9)]      // MapSanctuary's: the nearest walkable cells are 10 off
    [InlineData(6)]
    public void A_checkpoint_on_a_pedestal_puts_the_player_on_the_ground_beside_it(int pedestal)
    {
        bool Walkable(int x, int y) => Math.Abs(x - 600) > pedestal || Math.Abs(y - 610) > pedestal;
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10,
            walkable: Walkable, serverObjects: MixedArea(), checkpoints: [1, 2, 0]);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        Assert.Equal(2, session.Handle(Pick(2), 1).Count);

        var (x, y) = session.Walk.Cell(1);
        Assert.True(Walkable(x, y), $"({x}, {y}) is on the pedestal");
        Assert.InRange(Math.Max(Math.Abs(x - 600), Math.Abs(y - 610)), pedestal + 1, InstanceSessionPoe2.CheckpointActivationReach);
        Assert.Single(session.Handle(Pick(3), 2), m => Is(m, InstanceMovementPoe2.TeleportId));   // and it can go on from there
    }

    static readonly Dictionary<string, string> ManorTags = new()
    {
        ["r/stairs_down_1.arm"] = "A1", ["r/stairs_up_1.arm"] = "A1", ["r/stairs_up_2.arm"] = "B0", ["r/stairs_down_2.arm"] = "B0",
        ["r/chapel_02.arm"] = "1", ["r/lonely.arm"] = "C3",
    };

    const string Animate = "Metadata/MiscellaneousObjects/AreaTransition_Animate";

    // Ogham Manor seed 1's transitions (lg.ps1 poe2 rooms G1_15 1).
    static readonly Poe2Areas.PlacedObject[] ManorObjects =
    [
        new(Animate, "g.ao", "r/entry.arm", 1667, 1957, 3.142f),
        new(Animate, "g.ao", "r/stairs_down_1.arm", 551, 2553, 6.276f),
        new(Animate, "g.ao", "r/stairs_up_2.arm", 1664, 494, 1.571f),
        new(Animate, "g.ao", "r/stairs_down_2.arm", 572, 343, 1.571f),
        new(Animate, "g.ao", "r/stairs_up_1.arm", 390, 1305, 6.283f),
        new(Animate, "g.ao", "r/lonely.arm", 10, 10, 0),
        new("Metadata/MiscellaneousObjects/Checkpoint", null, "r/chapel_02.arm", 700, 700, 0),
    ];

    [Fact]
    public void Ogham_manors_stairs_pair_by_their_rooms_letter()
    {
        var notes = new List<string>();
        var ends = Poe2InAreaExits.Pair(ManorObjects, ManorTags, notes);

        Assert.Equal(4, ends.Count);
        Assert.Contains(ends, e => (e.X, e.Y, e.ToX, e.ToY) == (551, 2553, 390, 1305));
        Assert.Contains(ends, e => (e.X, e.Y, e.ToX, e.ToY) == (390, 1305, 551, 2553));
        Assert.Contains(ends, e => (e.X, e.Y, e.ToX, e.ToY) == (1664, 494, 572, 343));
        Assert.Contains(ends, e => (e.X, e.Y, e.ToX, e.ToY) == (572, 343, 1664, 494));
        Assert.Equal(["in-area way C: 1 transitions, not paired"], notes);   // a letter with one end
        Assert.False(Poe2InAreaExits.IsWayTag("1"));
        Assert.True(Poe2InAreaExits.IsWayTag("B0"));
    }

    [Fact]
    public void The_stairs_become_exits_into_the_area_itself()
    {
        var manor = Poe2Areas.ById("G1_15")!;
        var notes = new List<string>();

        var exits = Poe2Areas.Exits(manor, ManorObjects, notes, new Dictionary<string, int> { ["r/entry.arm"] = 1 }, ManorTags);

        var stairs = exits.Where(e => e.InAreaTarget is not null).ToList();
        Assert.Equal(4, stairs.Count);
        Assert.All(stairs, e => Assert.Equal(manor.Hash, e.DestinationHash16));
        Assert.Contains(stairs, e => (e.GridX, e.GridY) == (551, 2553) && e.InAreaTarget == (390, 1305));
        var entry = Assert.Single(exits, e => e.InAreaTarget is null);
        Assert.Equal(Poe2Areas.ById("G1_14")!.Hash, entry.DestinationHash16);
        // Without the tags the stairs stay out, as before.
        Assert.Single(Poe2Areas.Exits(manor, ManorObjects, [], new Dictionary<string, int> { ["r/entry.arm"] = 1 }));
    }

    [Fact]
    public void Walking_into_stairs_puts_the_player_at_their_partner()
    {
        var manor = Poe2Areas.ById("G1_15")!;
        AreaTransitionObjectPoe2[] exits =
        [
            new(220, 200, manor.Hash, InAreaTarget: (400, 400)),
            new(400, 400, manor.Hash, InAreaTarget: (220, 200)),
        ];
        var session = Session(new Saved(), x: 190, y: 200, exits: exits);

        session.Handle(WalkEast, 0);
        Assert.Empty(session.Tick(0.5));                       // at 195: away from both
        Assert.Empty(session.Tick(1.0));                       // at 200
        var sent = session.Tick(1.5);                          // at 205: 15 cells off; 214 at 2.4 s
        for (int i = 16; i <= 24 && sent.Count == 0; i++) sent = session.Tick(i * 0.1);

        // The walk stopped where it was (0x64), then the new cell: the client keeps a stored direction through 0x1dd.
        var from = Assert.Single(session.InAreaTaken).From;
        Assert.Equal([InstanceMovementPoe2.DirectionMoveEcho(InstanceSessionPoe2.DefaultPlayerId, 0, 0, from.X, from.Y),
            InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, 400, 400)], sent);
        Assert.Null(session.LeavingTo);
        Assert.Equal((400, 400), session.Walk.Cell(2.5));
        session.Handle(Convert.FromHexString("0063000000000000"), 2.5);   // stop on the far stairs
        Assert.Empty(session.Tick(3));                         // not taken back while still on them
        Assert.Single(session.InAreaTaken);
    }

    static byte[] RollEast => Convert.FromHexString("01A500" + Poe2StartingSkills.DodgeRollId.ToString("X8") + "0400FF00" + "00000010" + "00000000");

    [Fact]
    public void A_dodge_roll_into_stairs_ends_at_their_partner()
    {
        var manor = Poe2Areas.ById("G1_15")!;
        var session = Session(new Saved(), exits: [new(220, 200, manor.Hash, InAreaTarget: (400, 400)), new(400, 400, manor.Hash, InAreaTarget: (220, 200))]);
        session.Tick(0);
        session.Handle(RollEast, 0.1);
        Assert.True(session.Rolling(0.2));

        var sent = new List<byte[]>();
        for (int i = 2; i <= 20; i++) sent.AddRange(session.Tick(i * 0.1));

        Assert.Contains(sent, m => m.SequenceEqual(InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, 400, 400)));
        Assert.Single(session.InAreaTaken);
        Assert.Equal((400, 400), session.Walk.Cell(2));        // not at the roll's end on the old floor
    }

    [Fact]
    public void A_dodge_roll_ends_when_the_player_travels_to_a_checkpoint()
    {
        var session = Session(new Saved(), activated: [1, 0], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        session.Tick(0);
        session.Handle(RollEast, 0.1);
        session.Handle(Pick(2), 0.2);
        Assert.False(session.Rolling(0.2));
        var landed = session.Walk.Cell(0.2);
        Assert.InRange(landed.X, 590, 600);

        for (int i = 3; i <= 20; i++) session.Tick(i * 0.1);
        Assert.Equal(landed, session.Walk.Cell(2));
    }
}
