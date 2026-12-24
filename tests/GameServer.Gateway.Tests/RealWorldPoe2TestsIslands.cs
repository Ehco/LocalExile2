using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Gateway.Tests;

/// <summary>Sailing from Kingsmarch on the local build (Agents/docs/poe2-island-travel.md): where a ship lands on the
/// islands, the way back, and what of the voyage the port serves. Named after <see cref="RealWorldPoe2Tests"/> so its
/// filter runs both.</summary>
[Collection("Private campaign")]
public sealed class RealWorldPoe2TestsIslands(LocalBundles bundles) : IClassFixture<LocalBundles>, IDisposable
{
    static string? SkipReason(bool later)
    {
        string? stage = Environment.GetEnvironmentVariable("LE2_STAGE");
        return string.IsNullOrWhiteSpace(stage) ? "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md."
            : !Poe2Build.Is100 ? "The staged data is for the PoE2 1.0 profile."
            : later && !File.Exists(Path.Combine(stage, Poe2ServerObjects.LaterPath)) ? "The stage has no server-objects-later.json (install_data.py --later-acts)."
            : null;
    }

    sealed class LocalWorldTheoryAttribute : TheoryAttribute { public LocalWorldTheoryAttribute() => Skip = SkipReason(false); }
    sealed class LaterStageFactAttribute : FactAttribute { public LaterStageFactAttribute() => Skip = SkipReason(true); }

    public void Dispose()
    {
        Poe2Areas.ServeLaterActs([]);
        (Poe2Travel.Enabled, Poe2Travel.Current) = (false, null);
    }

    static string Stage(string file) => Path.Combine(Path.GetFullPath(Environment.GetEnvironmentVariable("LE2_STAGE")!), file);

    sealed record Served(Poe2Areas.Area Area, IReadOnlyList<AreaTransitionObjectPoe2> Exits, IReadOnlyList<Poe2Areas.PlacedObject> Objects,
        ServerLevelsPoe2.AreaData Layout, Func<int, int, bool> Walkable)
    {
        // Where a player who comes from an area appears, by its pin or its exit.
        public (int X, int Y) ArriveFrom(string area, bool byWaypoint = false)
        {
            const uint ticket = 0xc0ffee07;
            Poe2Areas.CameFrom[ticket] = new(Poe2Areas.ById(area)!.Hash, byWaypoint);
            return Program.Poe2Spawn("test", ticket, Area.Hash, Exits, Objects, Layout.Walkable);
        }

        // The ground a walk from a cell reaches.
        public Func<int, int, bool> Reached((int X, int Y) from)
        {
            Assert.True(Walkable(from.X, from.Y), $"{from} is blocked");
            var seen = new HashSet<(int X, int Y)> { from };
            var next = new Queue<(int X, int Y)>(seen);
            while (next.TryDequeue(out var c))
                foreach (var to in new[] { (X: c.X + 1, c.Y), (X: c.X - 1, c.Y), (c.X, Y: c.Y + 1), (c.X, Y: c.Y - 1) })
                    if (Walkable(to.X, to.Y) && seen.Add(to)) next.Enqueue(to);
            return (x, y) => Enumerable.Range(-12, 25).Any(dx => Enumerable.Range(-12, 25).Any(dy => seen.Contains((x + dx, y + dy))));
        }
    }

    Served Open(string id, uint seed)
    {
        Program.UsePoe2LaterActs(ServerLevelsPoe2.ReadGameFile);
        var area = Poe2Areas.ById(id)!;
        var level = bundles.Generate(id, seed);
        var layout = ServerLevelsPoe2.From(level);
        var (exits, objects) = Program.Poe2Layout("test", area.Hash, seed, layout);
        return new(area, exits, objects, layout, InstanceSessionPoe2.Walkable(level.Walk, level.Width, level.Height));
    }

    static int Distance((int X, int Y) a, int x, int y) => Math.Max(Math.Abs(a.X - x), Math.Abs(a.Y - y));

    [LocalWorldTheory]
    [InlineData("G4_1_1", 1)]
    [InlineData("G4_1_1", 2)]
    [InlineData("G4_1_1", 3)]
    [InlineData("G4_1_1", 5)]
    [InlineData("G4_2_1", 1)]
    [InlineData("G4_3_1", 1)]
    [InlineData("G4_7", 1)]
    [InlineData("G4_11_1a", 1)]
    [InlineData("G4_11_1b", 1)]
    [InlineData("G4_14", 1)]
    public void A_ship_from_the_port_lands_at_the_row_boat(string id, uint seed)
    {
        var island = Open(id, seed);
        var boat = Assert.Single(island.Objects, o => o.Type == Poe2Travel.LandingType);
        Assert.DoesNotContain(island.Objects, o => o.Type.Contains("/Waypoint", StringComparison.Ordinal));   // though WorldAreas says it has one
        Assert.DoesNotContain(island.Exits, e => e.DestinationHash16 == Poe2Areas.ById("G4_town")!.Hash);

        var at = island.ArriveFrom("G4_town");

        Assert.InRange(Distance(at, boat.X, boat.Y), 0, 16);
        Assert.Equal(at, island.ArriveFrom("G4_town", byWaypoint: true));
        var reached = island.Reached(at);
        Assert.All(island.Exits, e => Assert.True(reached(e.GridX, e.GridY)));
        Assert.All(island.Objects.Where(o => o.Type.EndsWith("/Checkpoint", StringComparison.Ordinal)), o => Assert.True(reached(o.X, o.Y)));
        // On foot from the area behind it a player still comes by that exit.
        if (id != "G4_1_1") return;
        var back = island.ArriveFrom("G4_1_2");
        var exit = Assert.Single(island.Exits);
        Assert.InRange(Distance(back, exit.GridX, exit.GridY), 0, 20);
        Assert.True(Distance(back, boat.X, boat.Y) > 500);
    }

    [LaterStageFact]
    public void The_port_takes_a_player_back_but_cannot_set_sail()
    {
        var port = Open("G4_town", 1);
        var at = port.ArriveFrom("G4_1_1", byWaypoint: true);
        var waypoint = Assert.Single(port.Objects, o => o.Type == "Metadata/MiscellaneousObjects/Waypoint");
        Assert.InRange(Distance(at, waypoint.X, waypoint.Y), 0, 20);
        var reached = port.Reached(at);

        // The port's people as the Gateway serves them by default: Makoru is among them, on ground of its own.
        var notes = new List<string>();
        var types = Poe2ServerObjects.WithLater(Poe2ServerObjects.Load(Stage(Poe2ServerObjects.DefaultPath)),
            Poe2ServerObjects.LoadLater(Stage(Poe2ServerObjects.LaterPath)), liveLayoutsOnly: true, notes);
        var placed = Poe2ServerObjects.InArea(Poe2Areas.WithTileNpcs(port.Objects, port.Layout.TileNpcs), types, notes);
        ServerObjectPoe2 One(string name) => Assert.Single(placed, o => o.TypePath == "Metadata/NPC/Four_Act4/" + name);
        var makoru = One("LilyRothsCrew/BoatCaptainFemale");
        Assert.True(port.Walkable(makoru.GridX, makoru.GridY));
        Assert.False(reached(makoru.GridX, makoru.GridY));
        Assert.True(reached(One("KaruiWarshipCaptain").GridX, One("KaruiWarshipCaptain").GridY));

        // Her talk that sets sail asks for the Boat Charter. Those who offer it (Rog, Alva) are not served by default.
        const string charter = "FindTheSpearPiecesBoatCharter";
        Assert.Contains("BoatCharterHeld", Assert.Single(types[makoru.TypePath].Talk!, t => t.Start?.Contains("MakoruSetSail") == true).Requires!);
        Assert.Contains(Poe2ServerObjects.LoadLater(Stage(Poe2ServerObjects.LaterPath)), t => t.Talk?.Any(o => o.Offer == charter) == true);
        Assert.DoesNotContain(types.Values.SelectMany(t => t.Talk ?? []), t => t.Offer == charter);
    }

    [LaterStageFact]
    public void The_shore_crews_return_to_ship_does_nothing()
    {
        var island = Open("G4_1_1", 1);
        var notes = new List<string>();
        var types = Poe2ServerObjects.WithLater(Poe2ServerObjects.Load(Stage(Poe2ServerObjects.DefaultPath)),
            Poe2ServerObjects.LoadLater(Stage(Poe2ServerObjects.LaterPath)), liveLayoutsOnly: true, notes);
        var placed = Poe2ServerObjects.InArea(Poe2Areas.WithTileNpcs(island.Objects, island.Layout.TileNpcs), types, notes);
        var kanu = Assert.Single(placed, o => o.TypePath.EndsWith("/KaruiFirstMateDinghyShore", StringComparison.Ordinal));
        var at = island.ArriveFrom("G4_town");
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: at.X, GridY: at.Y, Life: 5000, ClassRow: 6), walkSpeed: 10,
            walkable: island.Walkable, serverObjects: placed, quests: Poe2Quests.Load(Stage(Poe2Quests.DefaultPath)), area: island.Area) { LaterActsTravel = true };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        uint id = session.ServerObjectId(placed.ToList().IndexOf(kanu));

        session.Handle(Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + kanu.GridX.ToString("X8") + kanu.GridY.ToString("X8")), 0);
        session.Handle(Convert.FromHexString("01AC00"), 0);
        Assert.Contains(session.Tick(5), m => m.AsSpan().SequenceEqual(InstanceNpcsPoe2.Talk(id)));   // the talk opens
        var beside = session.Walk.Cell(6);

        // "Return to Ship", the only option.
        Assert.Contains("DispatchRulesetEvent(returntoboat)", Assert.Single(types[kanu.TypePath].Talk!, t => t.Category == "Quests").Script);
        session.Handle(Convert.FromHexString("00A10000"), 6);
        session.Tick(12);

        Assert.Null(session.LeavingTo);
        Assert.Equal(beside, session.Walk.Cell(12));
    }

    [LaterStageFact]
    public void Entering_the_port_starts_no_islands_quest()
    {
        Program.UsePoe2LaterActs(ServerLevelsPoe2.ReadGameFile);
        var quests = Poe2Quests.Load(Stage(Poe2Quests.DefaultPath));
        InstanceSessionPoe2 Enter(string area, IEnumerable<string> flags) => new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100), walkSpeed: 10,
            questFlags: flags, quests: quests, area: Poe2Areas.ById(area)!) { LaterActsTravel = true };
        string[] islands = ["Act4ScourgeSkies", "Act4KillGoblinGiant", "Act4VisitArastas", "Act4RescueMedicineWoman", "Act4KillSiren"];

        var port = Enter("G4_town", []);
        Assert.All(islands, id => Assert.Null(port.QuestStage(id)));

        // On the first island, with the flag its visit grants, each asks to explore.
        var isle = Enter("G4_1_1", port.QuestFlags);
        Assert.Equal("Explore the Isle of Kin", isle.QuestStage("Act4KillGoblinGiant")?.Message);
        Assert.All(islands.Where(id => id != "Act4KillGoblinGiant"), id => Assert.Equal("Explore the Islands", isle.QuestStage(id)?.Message));
    }
}
