using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

/// <summary>PoE2 exits and the change of area (PORTING-POE2.md, wave 19).</summary>
public class AreaTransitionPoe2Tests
{
    const ushort Clearfell = 0x9875, Town = 0x3f70;

    [Fact]
    public void An_exit_is_its_flags_place_model_destination_and_the_fixed_tail()
    {
        byte[] blob = new AreaTransitionObjectPoe2(1001, 474, Town).Blob();

        Assert.Equal(0x02, blob[0]);                                                 // in the wake zone
        Assert.Equal(0, blob[1]);                                                    // no base data
        Assert.Equal(1001, BitConverter.ToInt32(blob, 2));
        Assert.Equal(474, BitConverter.ToInt32(blob, 6));
        Assert.Equal(0, blob[19]);                                                   // no model
        Assert.Equal("000270" + "3F", Convert.ToHexString(blob, 20, 4));             // state 0, variant 2, HASH16 (LE)
        Assert.Equal(0x02, blob[^3]);                                                // minimap icon shown
        Assert.Equal(new byte[] { 0x08, 0, 0, 0 }, blob[^7..^3]);                    // ObjectMagicProperties: identified
        Assert.Equal(2 + 17 + 1 + 4 + 7 + 4 + 1 + 1 + 1, blob.Length);
    }

    [Fact]
    public void The_index_is_written_only_when_given()
    {
        byte[] without = new AreaTransitionObjectPoe2(324, 189, Clearfell).Blob();
        byte[] with = new AreaTransitionObjectPoe2(324, 189, Clearfell, Index: 1).Blob();

        Assert.Equal(without.Length + 1, with.Length);
        Assert.Equal(without[..24], with[..24]);
        Assert.Equal(1, with[24]);
    }

    [Fact]
    public void A_model_goes_after_its_bit()
    {
        const string model = "Metadata/Effects/Environment/area_transition/generic_cylinder.ao";
        byte[] blob = new AreaTransitionObjectPoe2(0, 0, Clearfell, Model: model).Blob();

        Assert.Equal(1, blob[19]);
        Assert.Equal(new AreaTransitionObjectPoe2(0, 0, Clearfell).Blob().Length + 4 + 2 * model.Length, blob.Length);
    }

    [Fact]
    public void Change_area_names_the_destination()
    {
        Assert.Equal("02F1" + "00" + "9875" + "00", Convert.ToHexString(InstanceProtocolPoe2.ChangeArea(Clearfell)));
    }

    [Fact]
    public void Connect_instance_ends_with_the_area_ticket_and_key()
    {
        byte[] key = Enumerable.Range(1, 64).Select(i => (byte)i).ToArray();

        byte[] message = InstanceProtocolPoe2.ConnectInstance("127.0.0.1", 6112, 0x1d1bd7dc, Clearfell, key);

        // 0.5.5f (wave 36): the area follows the address, then an empty length-prefixed field, the ticket, two bytes.
        Assert.Equal(103, message.Length);
        Assert.Equal("0029" + "00", Convert.ToHexString(message, 0, 3));
        Assert.Equal(key, message[^73..^9]);
        Assert.Equal(new byte[9], message[^9..]);
        Assert.Equal("9875" + "0000" + "1D1BD7DC" + "0000", Convert.ToHexString(message[^83..^73]));
        Assert.Equal("17E0" + "7F000001", Convert.ToHexString(message[^89..^83]));
    }

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] WalkEast = Convert.FromHexString("00630080B400000000"), Stop = Convert.FromHexString("0063000000000000");

    static InstanceSessionPoe2 Session(params AreaTransitionObjectPoe2[] exits) =>
        new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10, exits: exits);

    [Fact]
    public void Entering_the_world_creates_each_exit_after_the_player()
    {
        var session = Session(new(220, 200, Clearfell), new(300, 300, Town));

        var sent = session.Handle(AreaGenerated, 0);

        Assert.Equal(Poe2Build.Is101 ? 11 : 10, sent.Count);
        Assert.Equal(InstanceProtocolPoe2.CreateObject(session.ExitId(0),
            InstanceEntities.ObjectTypeHash(AreaTransitionObjectPoe2.MetadataPath), new AreaTransitionObjectPoe2(220, 200, Clearfell).Blob()), sent[^2]);
        Assert.Equal(session.PlayerId + 2, session.ExitId(1));
    }

    // An exit set into blocked ground (Clearfell's way into the Mud Burrow, 10 cells from walkable ground, live
    // 2026-11-29) is taken from the walkable cell nearest to it: the walk stops at the wall, 10 cells short.
    [Fact]
    public void An_exit_in_blocked_ground_is_taken_from_the_nearest_walkable_cell()
    {
        var exit = new AreaTransitionObjectPoe2(230, 200, Clearfell);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10,
            exits: [exit], walkable: (x, _) => x <= 220);
        session.Handle(AreaGenerated, 0);

        Assert.Empty(session.Tick(0));                       // 20 cells from the trigger at x 220
        session.Handle(WalkEast, 0);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Clearfell)], session.Tick(3));   // stopped at x 220, 10 cells short
        Assert.Same(exit, session.LeavingBy);
    }

    [Fact]
    public void Walking_into_an_exit_changes_area_once_and_waits_for_the_client()
    {
        var exit = new AreaTransitionObjectPoe2(220, 200, Clearfell);
        var session = Session(exit);
        session.Handle(AreaGenerated, 0);

        Assert.Empty(session.Tick(0));                       // 20 cells away
        session.Handle(WalkEast, 0);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Clearfell)], session.Tick(1.5));
        Assert.Same(exit, session.LeavingBy);
        Assert.Empty(session.Tick(1.6));
        Assert.False(session.LeaveAcknowledged);

        session.Handle(Convert.FromHexString("035500"), 2);

        Assert.True(session.LeaveAcknowledged);
    }

    [Fact]
    public void The_server_can_send_the_player_to_an_area_once_it_is_in_the_world()
    {
        var session = Session();
        Assert.Null(session.LeaveFor(Clearfell));            // not in the world yet
        Assert.Null(session.ClientAreaHashes);

        session.Handle(AreaGenerated, 0);

        Assert.Equal((0x3533F5D5u, 0x3A64F181u), session.ClientAreaHashes);
        Assert.Equal(InstanceProtocolPoe2.ChangeArea(Clearfell), session.LeaveFor(Clearfell));
        Assert.Equal(Clearfell, session.LeavingTo);
        Assert.Null(session.LeavingBy);
        Assert.False(session.LeavingAtWaypoint);
        Assert.Null(session.LeaveFor(Town));                 // already leaving
        Assert.Empty(session.Tick(1));
    }

    static readonly byte[] WalkWest = Convert.FromHexString("006300" + "BF4C" + "00000000");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_deliberate_first_walk_after_waiting_can_use_the_nearby_return_exit(bool waitForClient)
    {
        var session = Session(new AreaTransitionObjectPoe2(208, 200, Town));
        session.WaitForClient = waitForClient;
        session.Handle(AreaGenerated, 10);
        if (waitForClient) session.Handle(Convert.FromHexString("022100"), 12);
        Assert.Empty(session.Tick(13));
        session.Handle(WalkEast, 13);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Town)], session.Tick(13.3));
    }

    [Fact]
    public void Loading_time_and_a_brief_input_gap_do_not_rearm_a_return_exit()
    {
        var session = Session(new AreaTransitionObjectPoe2(208, 200, Town));
        session.WaitForClient = true;
        session.Handle(AreaGenerated, 0);
        Assert.Empty(session.Tick(10));
        session.Handle(Convert.FromHexString("022100"), 10);
        Assert.Empty(session.Tick(10.1));
        session.Handle(WalkEast, 10.1);
        Assert.Empty(session.Tick(10.8));
        Assert.Null(session.LeavingTo);
    }

    /// <summary>The stick is still held from the way in: the exit back, 8 cells away, does not take the player.</summary>
    [Fact]
    public void A_walk_held_from_the_arrival_does_not_take_the_exit_beside_it()
    {
        var session = Session(new AreaTransitionObjectPoe2(208, 200, Town));
        session.Handle(AreaGenerated, 0);
        session.Handle(WalkEast, 0);
        for (double t = 0; t < 0.8; t += 0.033) Assert.Empty(session.Tick(t));      // up to the exit itself
        session.Handle(Stop, 0.8);
        Assert.Empty(session.Tick(0.9));                                            // standing in it
        session.Handle(WalkEast, 1);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Town)], session.Tick(1.1));   // and on purpose
    }

    /// <summary>Stopped within reach of the exit, the player leaves it: it is not taken, however it goes away.</summary>
    [Theory]
    [InlineData(0.4)]                                                               // (204, 200)
    [InlineData(0.8)]                                                               // at the exit itself
    [InlineData(0.9)]                                                               // and behind it
    public void Who_stood_in_reach_of_the_exit_can_walk_away_from_it(double stopped)
    {
        var session = Session(new AreaTransitionObjectPoe2(208, 200, Town));
        session.Handle(AreaGenerated, 0);
        session.Handle(WalkEast, 0);
        Assert.Empty(session.Tick(0));
        Assert.Empty(session.Tick(stopped));
        session.Handle(Stop, stopped);
        Assert.Empty(session.Tick(1));
        session.Handle(WalkWest, 1.1);
        for (double t = 1.1; t < 2.5; t += 0.033) Assert.Empty(session.Tick(t));
    }

    [Fact]
    public void An_exit_beside_the_arrival_is_open_again_from_twice_its_reach()
    {
        var session = Session(new AreaTransitionObjectPoe2(208, 200, Town));
        session.Handle(AreaGenerated, 0);
        session.Handle(WalkWest, 0);
        Assert.Empty(session.Tick(0.6));                                            // (194, 200), 14 cells away
        session.Handle(WalkEast, 0.6);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Town)], session.Tick(1.7));
    }

    [Fact]
    public void An_arrival_beside_an_exit_takes_none_before_walking_out_of_reach()
    {
        var session = Session(new AreaTransitionObjectPoe2(196, 200, Town), new AreaTransitionObjectPoe2(220, 200, Clearfell));
        session.Handle(AreaGenerated, 0);

        Assert.Empty(session.Tick(0));                       // beside the exit back
        session.Handle(WalkEast, 0);
        Assert.Empty(session.Tick(0.5));                     // (205, 200): out of reach of both
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Clearfell)], session.Tick(1.5));
    }
}
