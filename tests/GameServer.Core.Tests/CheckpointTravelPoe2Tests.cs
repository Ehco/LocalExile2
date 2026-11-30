using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 wave 86: the current checkpoint (S→C 0x6b), travel between lit checkpoints, Resurrect at the current
/// one, the checkpoints' footprint on the walk estimate, and in-area transitions (Ogham Manor's stairs).</summary>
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
        bool travel = true, bool current = true, params ServerObjectPoe2[] objects)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: x, GridY: y, Life: 58,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
            walkSpeed: 10, serverObjects: objects, monsters: monsters, exits: exits, random: new Random(1),
            checkpoints: activated, onCheckpoints: list => { saved.Checkpoints = list; saved.Saves++; })
        { CheckpointTravel = travel, SendCurrentCheckpoint = current };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static bool Is(byte[] m, ushort id) => m.Length >= 2 && m[0] == id >> 8 && m[1] == (id & 0xff);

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
    public void A_click_on_a_far_lit_checkpoint_while_at_one_travels_there()
    {
        var saved = new Saved();
        var session = Session(saved, activated: [1, 0], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);

        var sent = session.Handle(Click(0x1002), 1);

        // Beside it, on the side the player came from (4 cells toward (200, 200)), then named current.
        Assert.Equal(2, sent.Count);
        Assert.Equal(InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, 597, 597), sent[0]);
        Assert.Equal(InstanceCheckpointsPoe2.CurrentCheckpoint(0x1002), sent[1]);
        Assert.Equal((597, 597), session.Walk.Cell(1));
        Assert.Equal(1, session.LastCheckpoint);
        Assert.Equal([0, 1], saved.Checkpoints);
        Assert.Empty(session.Tick(1.5));                       // already current there
    }

    [Fact]
    public void A_click_walks_up_instead_when_the_travel_does_not_apply()
    {
        // The target is not lit.
        var unlit = Session(new Saved(), activated: [0], objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        Assert.Equal("01C8", Convert.ToHexString(unlit.Handle(Click(0x1002), 1).Single(), 0, 2));

        // The player stands at no lit checkpoint.
        var away = Session(new Saved(), activated: [0, 1], x: 300, y: 300, objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        Assert.Equal("01C8", Convert.ToHexString(away.Handle(Click(0x1002), 1).Single(), 0, 2));

        // The switch is off.
        var off = Session(new Saved(), activated: [0, 1], travel: false, objects: [Checkpoint(205, 200), Checkpoint(600, 600)]);
        Assert.Equal("01C8", Convert.ToHexString(off.Handle(Click(0x1002), 1).Single(), 0, 2));

        // The target is in reach: the click on it is a plain use.
        var near = Session(new Saved(), activated: [0, 1], objects: [Checkpoint(205, 200), Checkpoint(210, 205)]);
        Assert.DoesNotContain(near.Handle(Click(0x1002), 1), m => Is(m, InstanceMovementPoe2.TeleportId));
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
        Assert.Contains(session.Handle(Click(0x1003), 0), m => Is(m, InstanceMovementPoe2.TeleportId));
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

        Assert.Equal([InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, 400, 400)], sent);
        Assert.Null(session.LeavingTo);
        Assert.Equal((400, 400), session.Walk.Cell(2.5));
        session.Handle(Convert.FromHexString("0063000000000000"), 2.5);   // stop on the far stairs
        Assert.Empty(session.Tick(3));                         // not taken back while still on them
        Assert.Single(session.InAreaTaken);
    }
}
