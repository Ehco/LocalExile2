using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Gateway.Tests;

// PoE2 wave 86: a generated level's "uniqueXN" room tags reach the area data, and the exits pair its stairs.
public class InAreaStairsPoe2Tests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("poe2stairs").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    const string Animate = "Metadata/MiscellaneousObjects/AreaTransition_Animate";

    static Poe2Level Manor(string area, uint seed) =>
        new(area, seed, 4, 4, new byte[16], [
                new(Animate, "g.ao", "r/entry.arm", 0, 0, 0),
                new(Animate, "g.ao", "r/stairs_down_1.arm", 1, 1, 0),
                new(Animate, "g.ao", "r/stairs_up_1.arm", 3, 3, 0)],
            [], new Dictionary<string, Poe2Entrance> { ["r/entry.arm"] = new(1, FromName: true) }, 7, 0, [])
        {
            RoomTags = new Dictionary<string, string> { ["r/stairs_down_1.arm"] = "A1", ["r/stairs_up_1.arm"] = "A1" },
        };

    [Fact]
    public async Task A_generated_levels_stairs_lead_within_the_area()
    {
        var levels = new ServerLevelsPoe2(ServerLevelsPoe2.Mode.Fallback, _folder, Manor, _ => { });

        var data = await levels.Load("G1_15", 1);
        var manor = Poe2Areas.ById("G1_15")!;
        var exits = Poe2Areas.Exits(manor, data.Objects!, [], data.Entrances, data.RoomTags);

        Assert.Equal("A1", data.RoomTags["r/stairs_up_1.arm"]);
        Assert.Equal(3, exits.Count);
        Assert.Contains(exits, e => (e.GridX, e.GridY) == (1, 1) && e.InAreaTarget == (3, 3) && e.DestinationHash16 == manor.Hash);
        Assert.Contains(exits, e => (e.GridX, e.GridY) == (3, 3) && e.InAreaTarget == (1, 1));
        Assert.Contains(exits, e => e.InAreaTarget is null && e.DestinationHash16 == Poe2Areas.ById("G1_14")!.Hash);
    }
}
