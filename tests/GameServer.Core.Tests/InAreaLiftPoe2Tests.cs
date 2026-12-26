using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Ogham Manor's lift: an in-area transition the player clicks and rides (<see cref="InAreaLiftPoe2"/>).</summary>
public class InAreaLiftPoe2Tests
{
    const ushort Manor = 0xc351;
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;
    const string Down = "Metadata/Terrain/Gallows/Act1/1_15/Objects/BossElevatorTransitionDown";
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] WalkEast = Convert.FromHexString("00630080B400000000");
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static readonly InAreaLiftExitPoe2 Exit = new(Down + "End", 600, 600, 1.5f);

    // The lift 15 cells east of the player: 1 s to walk to 5 cells from it, 4 s of interaction, 1.5 s to the teleport.
    static AreaTransitionObjectPoe2 Lift(InAreaLiftExitPoe2? exit = null) =>
        new(215, 200, Manor, InAreaTarget: (600, 600)) { Lift = new(Down, 111, 5, 4, 1.5, exit) };

    static InstanceSessionPoe2 Session(params AreaTransitionObjectPoe2[] exits)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, exits: exits, random: new Random(1));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static List<byte[]> Ticks(InstanceSessionPoe2 session, double from, double to)
    {
        var sent = new List<byte[]>();
        for (int i = (int)Math.Round(from * 10); i <= (int)Math.Round(to * 10); i++) sent.AddRange(session.Tick(i / 10.0));
        return sent;
    }

    [Fact]
    public void A_lifts_blob_is_an_in_area_transition_with_a_name_and_a_state_machine()
    {
        byte[] exit = new AreaTransitionObjectPoe2(215, 200, Manor).Blob(), named = Lift().Blob();
        byte[] area = (Lift() with { Lift = new(Down, null, 5, 4, 1.5) }).Blob();

        Assert.Equal(exit[..20], named[..20]);                                        // up to the model
        Assert.Equal("0100" + "70000000", Convert.ToHexString(named, 20, 6));         // kind 1, variant 0, ClientStrings row + 1
        Assert.Equal("0102" + "51C3", Convert.ToHexString(area, 20, 4));              // kind 1, variant 2, the area's hash
        Assert.Equal(exit[24..^2], named[26..^4]);                                    // Stats to MinimapIcon
        // InteractionAction with bit 0, without which the client's interaction ends at once; StateMachine: 0 states,
        // 0 timers; tasks.
        Assert.Equal(new byte[] { 1, 0, 0, 0 }, named[^4..]);
        Assert.Equal(new byte[] { GameServer.Core.Protocol.Poe2Build.CanInteract, 0 }, exit[^2..]);
    }

    [Fact]
    public void A_lifts_exit_object_is_its_place_and_its_interaction()
    {
        Assert.Equal("0200" + "58020000" + "58020000" + "0000C03F" + "0000" + "000000" + "01" + "00", Convert.ToHexString(Exit.Blob()));
    }

    [Fact]
    public void Entering_creates_the_lift_under_its_own_type_and_its_exit_object()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), exits: [Lift(Exit)]);

        var sent = session.Handle(AreaGenerated, 0);

        Assert.Contains(sent, m => m.SequenceEqual(InstanceProtocolPoe2.CreateObject(session.ExitId(0), InstanceEntities.ObjectTypeHash(Down), Lift().Blob())));
        Assert.Single(sent, m => m.Length > Exit.Blob().Length && m[0] == 0x02 && m[1] == 0xf7 && m.AsSpan().EndsWith(Exit.Blob()));
    }

    [Fact]
    public void A_click_walks_up_rides_and_puts_the_player_at_the_other_end()
    {
        var session = Session(Lift(Exit));

        var answer = session.Handle(Click(session.ExitId(0)), 0);

        Assert.Equal([InstanceSkillsPoe2.ActionStarted(Player, 200, 200, 215, 200, InstanceNpcsPoe2.InteractSkillId, 0x0400, session.ExitId(0))], answer);
        Assert.Empty(Ticks(session, 0.1, 6.4));                                       // 1 s to the lift, 5.5 s on it
        var sent = Ticks(session, 6.5, 6.6);
        Assert.Equal(InstanceMovementPoe2.Teleport(Player, 600, 600), sent[0]);
        uint exitId = session.ChestId(0);                                             // the first id after the area's objects
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(Player, 600, 600, 600, 600, InstanceNpcsPoe2.InteractSkillId, 0x0400, exitId), sent[1]);
        Assert.Equal(2, sent.Count);
        Assert.Equal((600, 600), session.Walk.Cell(7));
        Assert.Equal([((210, 200), (600, 600))], session.InAreaTaken);
        Assert.Null(session.LeavingTo);
        Assert.Empty(Ticks(session, 6.7, 14));                                        // once
    }

    [Fact]
    public void Without_an_exit_object_the_ride_ends_with_the_teleport()
    {
        var session = Session(Lift());
        session.Handle(Click(session.ExitId(0)), 0);

        Assert.Equal([InstanceMovementPoe2.Teleport(Player, 600, 600)], Ticks(session, 0.1, 8));
    }

    [Fact]
    public void Walking_past_a_lift_does_not_take_it()
    {
        var session = Session(Lift(Exit));

        session.Handle(WalkEast, 0);

        Assert.DoesNotContain(Ticks(session, 0.1, 4), m => m[0] == 0x01 && m[1] == 0xdd);
        Assert.Empty(session.InAreaTaken);
        Assert.Equal((240, 200), session.Walk.Cell(4));
    }

    [Fact]
    public void Moves_and_uses_are_not_answered_until_the_ride_ends()
    {
        var session = Session(Lift(Exit));
        session.Handle(Click(session.ExitId(0)), 0);

        Assert.Empty(session.Handle(WalkEast, 0.5));                                  // on the way to the lift
        Assert.Empty(Ticks(session, 0.6, 2));
        Assert.Empty(session.Handle(WalkEast, 2));                                    // on it
        Assert.Empty(session.Handle(Click(session.ExitId(0)), 3));                    // the lift again
        Assert.Empty(session.Handle(Click(0x7777), 4));                               // something else

        Assert.Equal((200, 200), session.Walk.Cell(4));                               // the estimate moves with the teleport
        var sent = Ticks(session, 4.1, 14);                                           // at 6.5 s, as without them
        Assert.Equal(InstanceMovementPoe2.Teleport(Player, 600, 600), sent[0]);
        Assert.Equal(2, sent.Count);
        Assert.Single(session.InAreaTaken);
        Assert.NotEmpty(session.Handle(WalkEast, 14));                                // and walks again after the ride
    }

    [Fact]
    public void A_direction_held_at_the_click_walks_no_further()
    {
        var session = Session(Lift(Exit));
        session.Handle(WalkEast, 0);
        session.Handle(Click(session.ExitId(0)), 0.5);                                // 5 cells along, 10 from the lift

        Assert.Equal((205, 200), session.Walk.Cell(3));
        Assert.Contains(Ticks(session, 0.6, 7), m => m.SequenceEqual(InstanceMovementPoe2.Teleport(Player, 600, 600)));
    }

    [Fact]
    public void Choosing_the_lift_midway_to_a_portal_keeps_the_player_in_the_manor()
    {
        string who = "Lift" + Guid.NewGuid();
        ushort camp = Poe2Areas.ById("G1_town")!.Hash;
        Poe2TownPortals.Set(who, new(Manor, 7, 222, 200, camp));
        try
        {
            var session = new InstanceSessionPoe2(new(200, 200, 58), walkSpeed: 10, area: Poe2Areas.ById("G1_15"),
                exits: [Lift()]) { TownPortalOn = true, PortalCharacter = who, PortalInstance = 7 };
            session.Handle(AreaGenerated, 0);
            Ticks(session, 0, 1);
            Assert.Single(session.Handle(Click(session.TownPortal!.Value.Id), 1));   // portal due at 3 s
            Ticks(session, 1.1, 1.9);
            Assert.Single(session.Handle(Click(session.ExitId(0)), 2));             // now within reach of the lift

            Assert.Empty(Ticks(session, 2.1, 7.4));
            Assert.Equal([InstanceMovementPoe2.Teleport(Player, 600, 600)], Ticks(session, 7.5, 10));
            Assert.Equal([((210, 200), (600, 600))], session.InAreaTaken);
            Assert.Null(session.LeavingTo);
            Assert.Null(session.LeavingByPortal);
            Assert.Equal(camp, session.TownPortal!.Value.LeadsTo);
        }
        finally { Poe2TownPortals.Close(who); }
    }

    [Fact]
    public void Travelling_to_a_checkpoint_ends_the_ride()
    {
        var checkpoint = new ServerObjectPoe2(ServerObjectPoe2.CheckpointPath, 400, 400,
            ["Positioned", "BaseEvents", "Animated", "MinimapIcon", "InteractionAction", "StateMachine"]);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10,
            exits: [Lift(Exit)], serverObjects: [checkpoint], checkpoints: [0], random: new Random(1));
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(session.ExitId(0)), 0);

        Assert.NotEmpty(session.TravelToCheckpoint(0, 3));

        Assert.DoesNotContain(Ticks(session, 3.1, 14), m => m[0] == 0x01 && m[1] == 0xdd);
        Assert.Empty(session.InAreaTaken);
    }
}
