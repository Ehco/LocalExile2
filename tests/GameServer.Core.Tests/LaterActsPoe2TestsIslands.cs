using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Placed = GameServer.Core.World.Poe2Areas.PlacedObject;

namespace GameServer.Core.Tests;

/// <summary>Sailing from Kingsmarch to the Isle of Kin and back (Agents/docs/poe2-island-travel.md) with the ids, hashes,
/// connections and flags of build 27491293: a character new to the port, one Makoru has set sail for, and one who has been
/// there.</summary>
[Collection(nameof(LaterActsPoe2Tests))]   // both change the served areas
public class LaterActsPoe2TestsIslands : IDisposable
{
    static readonly Poe2Areas.Area Port = new("G4_town", 0xd423, 53, ["G3_town", "G4_1_1", "G4_2_1", "G4_7", "G4_13"], Town: true, Act: 4);
    static readonly Poe2Areas.Area Isle = new("G4_1_1", 0x47a7, 46, ["G4_town", "G4_1_2"], Act: 4);
    static readonly Poe2Areas.Area Warrens = new("G4_1_2", 0x654d, 47, ["G4_1_1"], Act: 4);
    static readonly Poe2Areas.Area Kedge = new("G4_2_1", 0xf03c, 46, ["G4_town", "G4_2_2"], Act: 4);
    static readonly Poe2Areas.Area Shrike = new("G4_7", 0xacd6, 46, ["G4_town"], Act: 4);
    static readonly Poe2Areas.Area Plunder = new("G4_13", 0x1c03, 53, ["G4_town"], Act: 4);
    const string SetSail = "MakoruSetSail", IsleVisit = "Visited-G4_1_1", PortVisit = "Visited-G4_Town";

    // quests.json grants Kingsmarch the visits of the islands that connect to it alone.
    static readonly Poe2Quests Quests = new([SetSail, IsleVisit, PortVisit, "Visited-G4_1_2", "Visited-G4_7", "Visited-G4_13",
            "Act4TreasureMapsTurnedIn4", "DoryaniGoToZigguratPresentSeen"],
        [.. new[] { Port, Isle, Warrens, Kedge, Shrike, Plunder }.Select(a => new Poe2Quests.WaypointArea(a.Id, a.Hash, 4, a.Town))],
        entered: new Dictionary<string, string[]>
        {
            ["G4_town"] = [PortVisit], ["G4_1_1"] = [IsleVisit], ["G4_1_2"] = ["Visited-G4_1_2"], ["G4_7"] = ["Visited-G4_7"], ["G4_13"] = ["Visited-G4_13"],
        },
        granted: new Dictionary<string, string[]>
        {
            ["G4_town"] = ["DoryaniGoToZigguratPresentSeen", "Visited-G4_7", "Visited-G4_13"],
            ["G4_1_1"] = [SetSail], ["G4_1_2"] = [SetSail], ["G4_2_1"] = [SetSail], ["G4_7"] = [SetSail], ["G4_13"] = ["Act4TreasureMapsTurnedIn4"],
        });

    public LaterActsPoe2TestsIslands() => Poe2Areas.ServeLaterActs([Port, Isle, Warrens, Kedge, Shrike, Plunder]);

    public void Dispose() => Poe2Areas.ServeLaterActs([]);

    static InstanceSessionPoe2 Session(Poe2Areas.Area area, IEnumerable<string>? flags = null, IEnumerable<string>? waypoints = null, bool travel = true)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100), walkSpeed: 10,
            questFlags: flags, waypoints: waypoints, quests: Quests, area: area) { LaterActsTravel = travel };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    // Clicks the pin of an area on the World panel: how the player leaves, null when the server refuses.
    static bool? Leaves(InstanceSessionPoe2 session, Poe2Areas.Area to)
    {
        var sent = session.Handle(Convert.FromHexString("005B00" + to.Hash.ToString("X4") + "0000100200"), 1);
        if (session.LeavingTo is null)
        {
            Assert.Empty(sent);
            return null;
        }
        Assert.Equal(to.Hash, session.LeavingTo);
        Assert.Equal(InstanceProtocolPoe2.ChangeArea(to.Hash), Assert.Single(sent));
        return session.LeavingAtWaypoint;
    }

    [Theory]
    [InlineData("new", false)]
    [InlineData("set sail", false)]
    [InlineData("returning", false)]
    [InlineData("returning, waypoint", true)]
    public void A_character_in_the_port_reaches_the_isle_and_comes_back(string state, bool byWaypoint)
    {
        string[] flags = state switch { "new" => [], "set sail" => [PortVisit, SetSail], _ => [PortVisit, SetSail, IsleVisit] };
        string[] waypoints = byWaypoint ? ["G4_town", "G4_1_1"] : [];

        var port = Session(Port, flags, waypoints);
        Assert.Equal(state != "new", port.QuestFlags.Contains(SetSail));
        Assert.Equal(byWaypoint, Leaves(port, Isle));   // Makoru's flag is not asked for (ours)

        var isle = Session(Isle, port.QuestFlags, port.Waypoints);
        Assert.Contains(SetSail, isle.QuestFlags);   // granted by the visit
        Assert.Contains(IsleVisit, isle.QuestFlags);
        Assert.True(Leaves(isle, Port));             // the port's waypoint, active since the first visit
    }

    [Fact]
    public void A_pin_that_is_no_way_out_of_the_port_is_refused()
    {
        Assert.Null(Leaves(Session(Port, [SetSail]), Warrens));            // two steps away
        Assert.Null(Leaves(Session(Isle, [SetSail]), Kedge));              // from one island to the next
        Assert.Null(Leaves(Session(Isle, [SetSail]), Warrens));            // on foot only
        Assert.Null(Leaves(Session(Poe2Areas.ById("G1_town")!, [SetSail]), Isle));
        Assert.Null(Leaves(Session(Port, [SetSail]), Port));
        Assert.Null(Leaves(Session(Port, [SetSail], travel: false), Isle));
        // With its waypoint a pin works from anywhere.
        Assert.True(Leaves(Session(Isle, [SetSail], ["G4_2_1"]), Kedge));
    }

    [Fact]
    public void Reaching_the_port_visits_no_island()
    {
        var flags = Session(Port).QuestFlags;

        Assert.Equal(["DoryaniGoToZigguratPresentSeen", PortVisit], flags.Order(StringComparer.Ordinal));
        Assert.Contains("Visited-G4_7", Session(Shrike, flags).QuestFlags);
        // A visit already saved stays.
        Assert.Contains("Visited-G4_7", Session(Port, ["Visited-G4_7"]).QuestFlags);
    }

    [Fact]
    public void An_island_is_reached_where_the_row_boat_lands()
    {
        const string room = "4_1_1/Rooms/Unique/entrance_01.arm";
        Placed boat = new(Poe2Travel.LandingType, "b.ao", room, 825, 649, 0), waypoint = new("Metadata/MiscellaneousObjects/Waypoint", "w.ao", "town.arm", 1114, 1611, 0),
            shore = new("Metadata/NPC/Four_Act4/KaruiFirstMate/KaruiFirstMateDinghyShore", null, room, 500, 500, 0);
        AreaTransitionObjectPoe2[] exits = [new(1189, 1829, Warrens.Hash)];
        static bool Ground(int x, int y) => x >= 835 && y <= 660;

        var (x, y) = Poe2Travel.FallbackArrival([shore, boat], exits, Ground)!.Value;

        Assert.True(Ground(x, y));
        Assert.InRange(Math.Max(Math.Abs(x - boat.X), Math.Abs(y - boat.Y)), 8, 12);
        // The port has landings too, but its waypoint comes first.
        Assert.Equal((1122, 1611), Poe2Travel.FallbackArrival([boat, waypoint], exits, null));
    }
}
