using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;
using Xunit;

namespace GameServer.Gateway.Tests;

/// <summary>The Halani Gates on the local build (Agents/docs/poe2-halani-gates.md): the switches and doors a level places,
/// and what each closed bridge door leaves within reach. Named after <see cref="RealWorldPoe2Tests"/> so its filter runs
/// both.</summary>
[Collection("Private campaign")]
public sealed class RealWorldPoe2TestsGates(LocalBundles bundles) : IClassFixture<LocalBundles>, IDisposable
{
    sealed class LocalWorldTheoryAttribute : TheoryAttribute
    {
        public LocalWorldTheoryAttribute() =>
            Skip = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LE2_STAGE"))
                ? "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md."
                : Poe2Build.Is100 ? null : "The staged data is for the PoE2 1.0 profile.";
    }

    public void Dispose()
    {
        Poe2Areas.ServeLaterActs([]);
        (Poe2Travel.Enabled, Poe2Travel.Current) = (false, null);
    }

    const string Folder = "Metadata/QuestObjects/Four_Act2/";

    // Seeds 1 and 4 run one way through the level, 2 and 6 the other.
    [LocalWorldTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void The_bridge_doors_order_the_switches_and_the_arena(uint seed)
    {
        Program.UsePoe2LaterActs(ServerLevelsPoe2.ReadGameFile);
        var level = bundles.Generate("G2_3", seed);
        var walkable = InstanceSessionPoe2.Walkable(level.Walk, level.Width, level.Height);
        Poe2PlacedObject One(string name) => Assert.Single(level.Objects, o => o.Type == Folder + name);

        var first = One("Gates_Switch");
        var second = One("Gates_Switch2");
        var arena = One("Gates_King_Telepad_1");
        foreach (string gate in new[] { "Gates_Gate1", "Gates_Gate2", "Gates_Gate3" }) One(gate);
        Assert.Single(level.Points, p => p.Name == Folder + "G2_3_Gate3Trigger");
        Assert.Equal(2, level.Objects.Count(o => o.Type == Folder + "Gates_BlockerDoor"));
        // A switch and its door are of the same bridge room.
        HashSet<int> DoorBy(Poe2PlacedObject mechanism)
        {
            var door = Assert.Single(level.Objects, o => o.Type == Folder + "Gates_BlockerDoor" && o.Room == mechanism.Room);
            var cells = new HashSet<int>();
            for (int y = door.Y; walkable(door.X, y); y++) cells.Add(y * level.Width + door.X);
            for (int y = door.Y - 1; walkable(door.X, y); y--) cells.Add(y * level.Width + door.X);
            Assert.Equal(17, cells.Count);
            return cells;
        }

        // What a walk from the waypoint reaches, to within 12 cells of each.
        var waypoint = Assert.Single(level.Objects, o => o.Type == "Metadata/MiscellaneousObjects/Waypoint");
        bool[] Reached(IReadOnlySet<int> closed)
        {
            var seen = new bool[level.Width * level.Height];
            var next = new Queue<(int X, int Y)>();
            void Visit(int x, int y)
            {
                int cell = y * level.Width + x;
                if (!walkable(x, y) || seen[cell] || closed.Contains(cell)) return;
                seen[cell] = true;
                next.Enqueue((x, y));
            }
            for (int r = 0; next.Count == 0 && r <= 20; r++)
                for (int x = -r; x <= r && next.Count == 0; x++) { Visit(waypoint.X + x, waypoint.Y - r); if (next.Count == 0) Visit(waypoint.X + x, waypoint.Y + r); }
            Assert.NotEmpty(next);
            while (next.TryDequeue(out var c)) { Visit(c.X + 1, c.Y); Visit(c.X - 1, c.Y); Visit(c.X, c.Y + 1); Visit(c.X, c.Y - 1); }
            return [.. new[] { first, second, arena }.Select(o => Enumerable.Range(-12, 25).Any(dy =>
                Enumerable.Range(-12, 25).Any(dx => seen[(o.Y + dy) * level.Width + o.X + dx])))];
        }

        var one = DoorBy(first);
        var two = DoorBy(second);
        Assert.Equal([true, true, true], Reached(new HashSet<int>()));
        Assert.Equal([true, false, false], Reached(one));
        Assert.Equal([true, true, false], Reached(two));
        Assert.Equal([true, false, false], Reached(one.Concat(two).ToHashSet()));
    }
}
