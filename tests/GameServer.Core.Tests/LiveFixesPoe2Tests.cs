using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>Live reports of 2026-11-29: chests gave far too much loot, the Grelwood's waypoint was never activated, and
/// lit checkpoints were lost between sessions.</summary>
public class LiveFixesPoe2Tests
{
    static ChestObjectPoe2 Chest(bool breakable = false, byte rarity = 0) =>
        new("Metadata/Chests/X", 0, 0, ["Positioned", "Chest"]) { Breakable = breakable, Rarity = rarity, Drops = 10 };

    [Fact]
    public void Chests_drop_a_few_items_and_breakables_mostly_nothing()
    {
        var random = new Random(7);
        var normal = Enumerable.Range(0, 2000).Select(_ => InstanceSessionPoe2.ChestItemCount(Chest(), random)).ToList();
        var magic = Enumerable.Range(0, 2000).Select(_ => InstanceSessionPoe2.ChestItemCount(Chest(rarity: 1), random)).ToList();
        var rare = Enumerable.Range(0, 2000).Select(_ => InstanceSessionPoe2.ChestItemCount(Chest(rarity: 2), random)).ToList();
        var urns = Enumerable.Range(0, 2000).Select(_ => InstanceSessionPoe2.ChestItemCount(Chest(breakable: true), random)).ToList();

        Assert.All(normal, n => Assert.InRange(n, 1, 2));
        Assert.All(magic, n => Assert.InRange(n, 2, 3));
        Assert.All(rare, n => Assert.InRange(n, 2, 4));
        Assert.All(urns, n => Assert.InRange(n, 0, 1));
        Assert.InRange(urns.Average(), 0.06, 0.14);   // about 10 %, whatever Chests.dat's count says
    }

    [Theory]
    [InlineData("Metadata/MiscellaneousObjects/Waypoint", true)]
    [InlineData("Metadata/MiscellaneousObjects/Waypoint_LongActivationRadius", true)]
    [InlineData("Metadata/MiscellaneousObjects/WaypointMarker", false)]
    [InlineData("Metadata/MiscellaneousObjects/Checkpoint", false)]
    public void Waypoint_variants_are_waypoints(string type, bool waypoint) =>
        Assert.Equal(waypoint, new ServerObjectPoe2(type, 0, 0, ["Positioned"]).IsWaypoint);

    [Fact]
    public void Lit_checkpoints_are_kept_per_area_with_the_character()
    {
        var accounts = new AccountService(new JsonAccountStore(null));
        var account = accounts.Register("checkpointer", "hunter2").Value!;
        accounts.CreateCharacter(account.Id, "Lighter", CharacterClass.Witch);

        accounts.SetCheckpoints("Lighter", 0x9875, [0, 2]);
        accounts.SetCheckpoints("Lighter", 0xcf6a, [1]);
        var c = accounts.SetCheckpoints("Lighter", 0x9875, [0, 2, 3]).Value!;

        Assert.Equal([new SavedCheckpointsPoe2(0xcf6a, [1]), new SavedCheckpointsPoe2(0x9875, [0, 2, 3])],
            c.Poe2Checkpoints!.Select(e => e with { Lit = [.. e.Lit] }), new CheckpointsComparer());
    }

    sealed class CheckpointsComparer : IEqualityComparer<SavedCheckpointsPoe2>
    {
        public bool Equals(SavedCheckpointsPoe2? a, SavedCheckpointsPoe2? b) => a!.Area == b!.Area && a.Lit.SequenceEqual(b.Lit);
        public int GetHashCode(SavedCheckpointsPoe2 o) => o.Area;
    }
}
