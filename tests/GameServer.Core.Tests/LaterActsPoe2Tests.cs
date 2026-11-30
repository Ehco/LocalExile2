using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Placed = GameServer.Core.World.Poe2Areas.PlacedObject;

namespace GameServer.Core.Tests;

/// <summary>PoE2 wave 90: the areas past Act 1 (Poe2Areas.ServeLaterActs), their exits by entrance sets and entrance
/// points, the caravan's travel (C→S 0x143) and the towns' connection travel (C→S 0x5b), with the real ids, hashes and
/// connections of WorldAreas (build 26744644). The served areas are global: the tests of this class run one at a time
/// and serve Act 1 alone again after.</summary>
[Collection(nameof(LaterActsPoe2Tests))]
public class LaterActsPoe2Tests : IDisposable
{
    static readonly Poe2Areas.Area G2Town = new("G2_town", 0x6a61, 32,
        ["G2_1", "G2_2", "G2_4_1", "G2_5_1", "G2_6", "G2_8", "G2_10_1", "G2_11", "G2_12", "G2_13", "G2_3a", "G3_1", "ExpeditionSubArea_Kalguur_Act2",
         "G2_1", "G2_2", "G2_4_1", "G2_5_1", "G2_6", "G2_8", "G2_10_1", "G2_11", "G2_12", "G2_13", "G2_3a", "G3_1", "ExpeditionSubArea_Kalguur_Act2"],
        Town: true, Act: 2);
    static readonly Poe2Areas.Area G2_1 = new("G2_1", 0xf9cf, 16, ["G1_town", "G2_town", "G2_town"], Act: 2);
    static readonly Poe2Areas.Area G2_2 = new("G2_2", 0x9539, 19, ["G2_town", "G2_3", "G2_town"], Act: 2);
    static readonly Poe2Areas.Area G3Town = new("G3_town", 0xf1ed, 44, ["G3_1", "G3_3", "G3_12", "G3_14", "G3_8", "G3_12", "G3_12"], Town: true, Act: 3);
    static readonly Poe2Areas.Area G3_1 = new("G3_1", 0x7aec, 33, ["G2_town", "G3_town"], Act: 3);
    static readonly Poe2Areas.Area G3_3 = new("G3_3", 0x9639, 34, ["G3_town", "G3_2_1", "G3_2_2", "G3_4"], Act: 3);
    static readonly Poe2Areas.Area G3_14 = new("G3_14", 0x8c3f, 43, ["G3_town", "G3_16"], Act: 3);
    static readonly Poe2Areas.Area G4Town = new("G4_town", 0xd423, 53, ["G3_town", "G4_1_1"], Town: true, Act: 4);
    static readonly Poe2Areas.Area G4_1_1 = new("G4_1_1", 0x47a7, 46, ["G4_town", "G4_1_2"], Act: 4);

    static readonly Poe2Travel.Caravan Caravan = new("G2_town",
        [new(0, "G2_1"), new(1, "G2_2", "CaravanToTraitorsPassage", ["G3_1"])]);

    public LaterActsPoe2Tests()
    {
        Poe2Areas.ServeLaterActs([G2Town, G2_1, G2_2, G3Town, G3_1, G3_3, G3_14, G4Town, G4_1_1]);
        Poe2Travel.Current = Caravan;
    }

    public void Dispose()
    {
        Poe2Areas.ServeLaterActs([]);
        Poe2Travel.Current = null;
    }

    const string Animate = "Metadata/MiscellaneousObjects/AreaTransition_Animate";
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static byte[] CaravanStop(int stop) => [0x01, 0x43, 0x00, (byte)stop];
    static byte[] TravelTo(ushort hash) => Convert.FromHexString("005B" + "00" + hash.ToString("X4") + "00001002" + "00");

    static InstanceSessionPoe2 Session(Poe2Areas.Area area, bool travel = true, IEnumerable<string>? flags = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100), walkSpeed: 10,
            questFlags: flags, quests: Poe2Quests.Empty, area: area) { LaterActsTravel = travel };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void Areas_past_act_one_are_served_by_hash_and_id_after_act_ones()
    {
        Assert.Equal("G2_2", Poe2Areas.ByHash(0x9539)?.Id);
        Assert.Equal((byte)44, Poe2Areas.ById("G3_town")!.Level);
        Assert.True(Poe2Areas.ById("G4_town")!.Town);
        Assert.Same(Poe2Areas.Act1[0], Poe2Areas.ById("G1_town"));
        // Act 1's table wins: a later area with an Act 1 id or hash is left out.
        Poe2Areas.ServeLaterActs([new("G1_town", 0x1234, 1, []), new("G2_x", 0x3f70, 1, []), G2_2]);
        Assert.Null(Poe2Areas.ByHash(0x1234));
        Assert.Null(Poe2Areas.ById("G2_x"));
        Assert.Equal(["G2_2"], Poe2Areas.LaterActs.Select(a => a.Id));
    }

    [Fact]
    public void A_room_with_several_entrances_leads_where_they_agree()
    {
        // The Traitor's Passage: entrance_01.arm names entrance1 and entrance3, both the caravan.
        const string room = "Metadata/Terrain/Gallows/Act2/2_2/Rooms/Unique/entrance_01.arm";
        Placed[] objects = [new(Animate, "c.ao", room, 1084, 280, 0)];
        var notes = new List<string>();

        var exits = Poe2Areas.Exits(G2_2, objects, notes, roomDestinations: new Dictionary<string, string> { [room] = "G2_town" });

        Assert.Equal((G2Town.Hash, 1084, 280), exits.Select(e => (e.DestinationHash16, e.GridX, e.GridY)).Single());
        Assert.Null(exits[0].Index);   // not a town: no index
        Assert.Empty(notes);
    }

    [Fact]
    public void A_town_exit_leads_to_the_nearest_entrance_point_of_its_room()
    {
        // The Act 3 camp (seed 1): town_01.arm's two exits and the past town's one, with the rooms' entrance points.
        const string town = "Metadata/Terrain/Gallows/Act3/3_town/Rooms/town_01.arm", past = "Metadata/Terrain/Gallows/Act3/3_town/Rooms/past_town_01.arm";
        Placed[] objects = [new(Animate, "g.ao", town, 255, 803, 0), new(Animate, "g.ao", town, 507, 996, 0), new(Animate, "g.ao", past, 2357, 263, 0)];
        (string, int, int, int)[] points =
            [(town, 1, 287, 805), (town, 2, 495, 964), (town, 3, 424, 383), (town, 5, 425, 287), (town, 7, 289, 806), (town, 6, 430, 833), (past, 4, 2357, 286)];
        var notes = new List<string>();

        var exits = Poe2Areas.Exits(G3Town, objects, notes, entrancePoints: points);

        Assert.Equal(["G3_1", "G3_3", "G3_14"], exits.Select(e => Poe2Areas.ByHash(e.DestinationHash16)!.Id));
        Assert.Equal([0, 1, 2], exits.Select(e => e.Index));   // a town's exits carry an index
        Assert.Empty(notes);
        // A point of another room, or farther than the reach, names nothing.
        Assert.Empty(Poe2Areas.Exits(G3Town, [new(Animate, "g.ao", "other.arm", 255, 803, 0)], [], entrancePoints: points));
        Assert.Empty(Poe2Areas.Exits(G3Town, [new(Animate, "g.ao", town, 255 + Poe2Areas.EntrancePointReach + 40, 803, 0)], [], entrancePoints: points));
    }

    [Fact]
    public void The_caravan_stop_message_travels_to_the_stops_area()
    {
        Assert.Equal(1, Poe2Travel.ReadCaravanStop(CaravanStop(1)));
        Assert.Null(Poe2Travel.ReadCaravanStop([0x01, 0x43, 0x00]));
        Assert.True(InstanceSessionPoe2.CanFrame(Poe2Travel.CaravanStopId));
        var session = Session(G2Town);

        var sent = session.Handle(CaravanStop(0), 1);

        Assert.Equal([InstanceProtocolPoe2.ChangeArea(G2_1.Hash)], sent);
        Assert.Equal(G2_1.Hash, session.LeavingTo);
        Assert.False(session.LeavingAtWaypoint);
        Assert.Equal(0, session.CaravanStopTaken);
        Assert.Empty(session.Handle(CaravanStop(1), 2));   // already leaving
    }

    [Fact]
    public void A_stop_needs_its_quest_flag_the_caravan_town_and_the_switch()
    {
        var noFlag = Session(G2Town);
        Assert.Empty(noFlag.Handle(CaravanStop(1), 1));
        Assert.Contains("CaravanToTraitorsPassage", noFlag.TravelRefused);
        Assert.Null(noFlag.LeavingTo);

        var flagged = Session(G2Town, flags: ["CaravanToTraitorsPassage"]);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(G2_2.Hash)], flagged.Handle(CaravanStop(1), 1));

        Assert.Empty(Session(G2Town).Handle(CaravanStop(7), 1));          // no such stop
        Assert.Empty(Session(G2_2).Handle(CaravanStop(0), 1));            // not in the caravan
        var off = Session(G2Town, travel: false);
        Assert.Empty(off.Handle(CaravanStop(0), 1));                      // Game_POE2_LATER_ACTS off
        Assert.Null(off.LeavingTo);
    }

    [Fact]
    public void From_a_town_a_world_panel_pin_of_its_own_connection_travels_without_a_waypoint()
    {
        var port = Session(G4Town);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(G4_1_1.Hash)], port.Handle(TravelTo(G4_1_1.Hash), 1));
        Assert.Equal(G4_1_1.Hash, port.LeavingTo);

        Assert.Empty(Session(G4Town).Handle(TravelTo(G2_2.Hash), 1));     // not a connection of the port
        Assert.Empty(Session(G4_1_1).Handle(TravelTo(G4Town.Hash), 1));   // not a town
        Assert.Empty(Session(G4Town, travel: false).Handle(TravelTo(G4_1_1.Hash), 1));
    }

    [Fact]
    public void The_caravan_stops_serve_their_areas_and_the_caravan_exit_goes_where_it_is_parked()
    {
        Assert.Equal(1, Caravan.Serving("G3_1")!.Index);
        Assert.Equal(0, Caravan.Serving("G2_1")!.Index);
        Placed[] objects = [new(Poe2Travel.CaravanExitType, "generic_cylinder_red_1.ao", "town_Worship.arm", 563, 297, 0.26f)];

        var exit = Poe2Travel.CaravanExit(G2Town, objects, "G2_2")!;

        Assert.Equal((563, 297, G2_2.Hash, 0), (exit.GridX, exit.GridY, exit.DestinationHash16, exit.Index));
        Assert.Null(Poe2Travel.CaravanExit(G2Town, [], "G2_2"));
        Assert.Null(Poe2Travel.CaravanExit(G2Town, objects, "G9_nowhere"));
    }

    [Fact]
    public void Without_an_exit_back_the_arrival_is_a_marker_then_the_waypoint_then_an_exit_then_an_npc()
    {
        Placed marker = new("Metadata/MiscellaneousObjects/AreaTransition_Auto", null, "r.arm", 50, 60, 0);
        Placed waypoint = new("Metadata/MiscellaneousObjects/Waypoint", "w.ao", "r.arm", 300, 300, 0);
        Placed npc = new("Metadata/NPC/Four_Act4/AngeKingsmarch", "n.ao", "r.arm", 700, 700, 0);
        AreaTransitionObjectPoe2[] exits = [new(500, 500, G4Town.Hash)];

        Assert.Equal((50, 60), Poe2Travel.FallbackArrival([waypoint, marker], exits, null));
        Assert.Equal((308, 300), Poe2Travel.FallbackArrival([waypoint], exits, null));
        Assert.Equal((508, 500), Poe2Travel.FallbackArrival([npc], exits, null));
        Assert.Equal((708, 700), Poe2Travel.FallbackArrival([npc], [], null));
        Assert.Null(Poe2Travel.FallbackArrival([], [], null));
        // A marker off the walkable ground is passed over.
        Assert.Equal((308, 292), Poe2Travel.FallbackArrival([marker, waypoint], exits, (x, y) => x >= 300));
    }
}
