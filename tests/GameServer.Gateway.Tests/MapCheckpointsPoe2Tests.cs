using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Gateway.Tests;

/// <summary>PoE2: which checkpoints are lit when a character enters (PORTING-POE2.md, "Boss checkpoints"). A campaign
/// area's are saved with the character; an endgame map's belong to its instance, as each run is a new one. The served
/// areas are global: this class shares the endgame collection and clears them after.</summary>
[Collection(nameof(EndgamePoe2Tests))]
public class MapCheckpointsPoe2Tests : IDisposable
{
    const ushort Clearfell = 0x9875, Crypt = 0x4444;

    public MapCheckpointsPoe2Tests() => Poe2Areas.ServeEndgame([new("MapCrypt", Crypt, 65, [])]);

    public void Dispose() => Poe2Areas.ServeEndgame([]);

    static readonly SavedCheckpointsPoe2[] Saved = [new(Clearfell, [1, 0]), new(Crypt, [2])];

    [Fact]
    public void A_campaign_area_enters_with_the_instances_copy_else_the_saved_checkpoints()
    {
        Assert.True(Program.Poe2CheckpointsSaved(Clearfell));
        Assert.Equal([3], Program.Poe2LitCheckpoints(Clearfell, [3], Saved));
        Assert.Equal([1, 0], Program.Poe2LitCheckpoints(Clearfell, null, Saved));
        Assert.Null(Program.Poe2LitCheckpoints(Clearfell, null, []));
        Assert.Null(Program.Poe2LitCheckpoints(Clearfell, null, null));
    }

    [Fact]
    public void A_new_run_of_a_map_starts_unlit_and_a_return_to_the_same_run_does_not()
    {
        Assert.False(Program.Poe2CheckpointsSaved(Crypt));
        Assert.Null(Program.Poe2LitCheckpoints(Crypt, null, Saved));
        Assert.Equal([0, 1], Program.Poe2LitCheckpoints(Crypt, [0, 1], Saved));
    }
}
