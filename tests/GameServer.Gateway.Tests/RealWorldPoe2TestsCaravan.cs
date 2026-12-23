using System.Buffers.Binary;
using System.Text;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;
using Cell = (int X, int Y);
using static GameServer.Gateway.Tests.LaterActsPoe2TestsCaravan;

namespace GameServer.Gateway.Tests;

/// <summary>The Act 2 caravan's ramps on the local build: its own floor, blockers and scene table. Named after
/// <see cref="RealWorldPoe2Tests"/> so its filter runs both.</summary>
[Collection("Private campaign")]
public sealed class RealWorldPoe2TestsCaravan(LocalBundles bundles) : IClassFixture<LocalBundles>, IDisposable
{
    static string? SkipReason
    {
        get
        {
            string? stage = Environment.GetEnvironmentVariable("LE2_STAGE");
            return string.IsNullOrWhiteSpace(stage) ? "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md."
                : !Poe2Build.Is100 ? "The staged data is for the PoE2 1.0 profile."
                : !Poe2QuestObjects.Load(Objects(stage)).Values.Any(t => t.ClientMade) ? "The stage is older than the caravan's blockers (quest_objects.py)." : null;
        }
    }

    sealed class LocalWorldFactAttribute : FactAttribute { public LocalWorldFactAttribute() => Skip = SkipReason; }
    sealed class LocalWorldTheoryAttribute : TheoryAttribute { public LocalWorldTheoryAttribute() => Skip = SkipReason; }

    static string Objects(string stage) => Path.Combine(Path.GetFullPath(stage), Poe2QuestObjects.DefaultPath);

    public void Dispose()
    {
        Poe2Areas.ServeLaterActs([]);
        (Poe2Travel.Enabled, Poe2Travel.Current) = (false, null);
    }

    [LocalWorldTheory]
    [InlineData(1)]
    [InlineData(2)]
    public void Both_ramps_of_the_real_caravan(uint seed)
    {
        Program.UsePoe2LaterActs(ServerLevelsPoe2.ReadGameFile);
        var town = Poe2Areas.ById("G2_town")!;
        var layout = ServerLevelsPoe2.From(bundles.Generate(town.Id, seed));
        var floor = layout.Walkable!;
        var (none, objects) = Program.Poe2Layout("test", town.Hash, seed, layout);
        Assert.Empty(none);
        var types = Poe2QuestObjects.Load(Objects(Environment.GetEnvironmentVariable("LE2_STAGE")!));
        var held = Program.Poe2HeldBlockers("test", town.Hash, objects, types);
        Assert.Equal(["CaravanBlocker", "CaravanBlocker2", "CaravanUnblocker"], held.Select(b => b.Type.Split('/')[^1]).Order());
        Assert.All(held, b => Assert.Equal((386, 351, 10), (b.GridX, b.GridY, b.Keys.Size)));
        // The Hooded One stands where the side ramp leads.
        Assert.Contains(objects, o => o.Type.EndsWith("/HoodedMentorReveal", StringComparison.Ordinal) && (o.X, o.Y) == Reveal);

        foreach (var stop in Poe2Travel.Current!.Stops.Where(s => Poe2Areas.ById(s.Area) is not null && town.Connections.Contains(s.Area)))
        {
            const uint ticket = 0xc0ffee08;
            Poe2Areas.CameFrom[ticket] = new(Poe2Areas.ById(stop.Area)!.Hash);
            var exits = Program.Poe2CaravanExits("test", ticket, "RealRampTester", town.Hash, objects, none);
            Cell spawn = Program.Poe2Spawn("test", ticket, town.Hash, exits, objects, floor);
            var exit = Assert.Single(exits);
            Assert.Equal((Council, Poe2Areas.ById(stop.Area)!.Hash, stop.Index), ((exit.GridX, exit.GridY), exit.DestinationHash16, Poe2Travel.Parked["RealRampTester"]));

            foreach (var time in Times)
            {
                var (flags, open) = ((string[])time[0], (bool)time[1]);
                InstanceSessionPoe2 Enter()
                {
                    var session = new InstanceSessionPoe2(new(spawn.X, spawn.Y, 100), walkable: floor, exits: exits, questFlags: flags, area: town,
                        heldBlockers: held) { LaterActsTravel = true };
                    var entry = session.Handle(Convert.FromHexString("009A000000000000000000"), 0);
                    Assert.Equal(open, entry.Any(m => m.SequenceEqual(InstanceProtocolPoe2.TownScene(Poe2Travel.RevealScene))));
                    return session;
                }

                var leaving = Enter();
                Walk(leaving, Route(floor, spawn, Council));
                Assert.Equal(exit.DestinationHash16, leaving.LeavingTo);

                var down = Enter();
                var at = Walk(down, Route(floor, spawn, Reveal));
                Assert.Null(down.LeavingTo);
                Assert.Equal(open ? Reveal : (at.X, 340), at);
            }
            Poe2Travel.Parked.TryRemove("RealRampTester", out _);
        }

        // Closed, the blockers leave no way round: the ground below cannot be reached from the deck at all.
        Cell deck = (386, 328);
        var seen = new HashSet<Cell> { deck };
        var next = new Queue<Cell>(seen);
        while (next.TryDequeue(out var c))
            foreach (var n in new Cell[] { (c.X + 1, c.Y), (c.X - 1, c.Y), (c.X, c.Y + 1), (c.X, c.Y - 1) })
                if (floor(n.X, n.Y) && !Poe2QuestBlocking.Footprint(held[0].Keys, 386, 351, n.X, n.Y) && seen.Add(n)) next.Enqueue(n);
        Assert.Equal(340, seen.Max(c => c.Y));
        Assert.Contains(Council, seen);
    }

    // MiniQuestStates: 60-byte rows (+4 the flags a scene starts with, +0x14 the ones it ends with, +0x30 its .tsi).
    [LocalWorldFact]
    public void The_reveal_is_the_one_scene_that_lowers_the_side_ramp()
    {
        byte[] scenes = ServerLevelsPoe2.ReadGameFile("Data/Balance/MiniQuestStates.datc64")!, flags = ServerLevelsPoe2.ReadGameFile("Data/Balance/QuestFlags.datc64")!;
        int count = BitConverter.ToInt32(scenes), data = 4 + 60 * count, names = 4 + 12 * BitConverter.ToInt32(flags);
        Assert.Equal(Enumerable.Repeat((byte)0xbb, 8), scenes.Skip(data).Take(8));
        Assert.Equal(Enumerable.Repeat((byte)0xbb, 8), flags.Skip(names).Take(8));
        static string Text(byte[] file, int at)
        {
            int end = at;
            while (BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(end)) != 0) end += 2;
            return Encoding.Unicode.GetString(file, at, end - at);
        }
        int Long(int at) => checked((int)BitConverter.ToInt64(scenes, at));
        string[] Flags(int at) => [.. Enumerable.Range(0, Long(at)).Select(i =>
            Text(flags, names + (int)BitConverter.ToInt64(flags, 4 + 12 * Long(data + Long(at + 8) + 16 * i))))];

        int row = Assert.Single(Enumerable.Range(0, count), i => Text(scenes, data + Long(4 + 60 * i + 0x30)).Contains("worship", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(Poe2Travel.RevealScene, row);
        Assert.Equal([Slain], Flags(4 + 60 * row + 4));
        Assert.Equal([InActThree], Flags(4 + 60 * row + 0x14));
    }
}
