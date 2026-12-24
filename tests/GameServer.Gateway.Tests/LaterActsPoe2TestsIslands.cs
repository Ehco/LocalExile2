using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Gateway.Tests;

/// <summary>Where the Gateway puts a player on an Act 4 island (Agents/docs/poe2-island-travel.md), on a made-up level with
/// the objects of the Isle of Kin's way in and way on (build 27491293, seed 1).</summary>
[Collection(nameof(LaterActsPoe2Tests))]   // both change the served areas
public class LaterActsPoe2TestsIslands : IDisposable
{
    static readonly Poe2Areas.Area Port = new("G4_town", 0xd423, 53, ["G3_town", "G4_1_1"], Town: true, Act: 4),
        Isle = new("G4_1_1", 0x47a7, 46, ["G4_town", "G4_1_2"], Act: 4), Warrens = new("G4_1_2", 0x654d, 47, ["G4_1_1"], Act: 4);

    public LaterActsPoe2TestsIslands()
    {
        Poe2Areas.ServeLaterActs([Port, Isle, Warrens]);
        Poe2Travel.Enabled = true;
    }

    public void Dispose()
    {
        Poe2Areas.ServeLaterActs([]);
        Poe2Travel.Enabled = false;
    }

    [Theory]
    [InlineData("G4_town", false, 825, 649)]
    [InlineData("G4_town", true, 825, 649)]     // by its pin once its waypoint is known: it places none
    [InlineData(null, false, 825, 649)]         // a login
    [InlineData("G4_1_2", false, 1189, 1829)]   // on foot from the area behind it
    public void The_isle_is_entered_at_the_row_boat_or_by_the_exit_used(string? from, bool byWaypoint, int x, int y)
    {
        const string entry = "4_1_1/Rooms/Unique/entrance_01.arm", exit = "4_1_1/Rooms/Unique/exit_01.arm";
        var layout = ServerLevelsPoe2.From(new Poe2Level("G4_1_1", 1, 2000, 2000, Enumerable.Repeat((byte)1, 2000 * 2000).ToArray(),
        [
            new("Metadata/NPC/Four_Act4/KaruiFirstMate/KaruiFirstMateDinghyShore", null, entry, 825, 649, 0),
            new("Metadata/MiscellaneousObjects/RowBoatStart", null, entry, 727, 581, 0),
            new(Poe2Travel.LandingType, null, entry, 825, 649, 0),
            new("Metadata/MiscellaneousObjects/AreaTransition_Animate", "c.ao", exit, 1189, 1829, 0),
        ], [], new Dictionary<string, Poe2Entrance> { [exit] = new(2) }, 0, 0, []) { EntranceSets = new Dictionary<string, Poe2EntranceSet> { [exit] = new([2], []) }, Points = [] });
        var (exits, objects) = Program.Poe2Layout("test", Isle.Hash, 1, layout);
        Assert.Equal(Warrens.Hash, Assert.Single(exits).DestinationHash16);
        const uint ticket = 0xc0ffee08;
        if (from is not null) Poe2Areas.CameFrom[ticket] = new(Poe2Areas.ById(from)!.Hash, byWaypoint);

        var at = Program.Poe2Spawn("test", ticket, Isle.Hash, exits, objects, layout.Walkable);

        Assert.InRange(Math.Max(Math.Abs(at.X - x), Math.Abs(at.Y - y)), 8, 20);
    }
}
