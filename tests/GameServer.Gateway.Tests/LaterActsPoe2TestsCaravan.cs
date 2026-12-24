using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;
using Cell = (int X, int Y);

namespace GameServer.Gateway.Tests;

/// <summary>The Act 2 caravan's two ramps, walked in a session made as the Gateway makes one. The town is a made-up floor of
/// the real one's shape and cells (build 27491293): the deck, the council ramp, which ends at its doors, and the side ramp,
/// 9 cells wide, down to the ground where the Hooded One reveals himself. <see cref="RealWorldPoe2TestsCaravan"/> walks the
/// real floor.</summary>
[Collection(nameof(LaterActsPoe2Tests))]
public class LaterActsPoe2TestsCaravan : IDisposable
{
    internal const string Slain = "A2PerennialKingSlain", InActThree = "Visited-G3_1", Stopping = "CaravanStopping";
    internal static readonly Cell Council = (563, 297), Side = (386, 349), Reveal = (378, 800);

    // G2_town's own list of the 13 (WorldAreas), which it has twice, and CaravanStops: the area and the others behind it.
    static readonly string[] Destinations = ["G2_1", "G2_2", "G2_4_1", "G2_5_1", "G2_6", "G2_8", "G2_10_1", "G2_11", "G2_12", "G2_13", "G2_3a", "G3_1", "ExpeditionSubArea_Kalguur_Act2"];
    static readonly (string Area, string[] Also)[] Stops = [("G2_1", []), ("G2_2", ["G2_3"]), ("G2_3a", []), ("G2_3s", []), ("G2_4_1", ["G2_4_2", "G2_4_3"]), ("G2_5_1", ["G2_5_2"]),
        ("G2_6", ["G2_7"]), ("G2_8", ["G2_9_1", "G2_9_2"]), ("G2_10_1", ["G2_10_2"]), ("G2_12", []), ("G2_13", []), ("ExpeditionSubArea_Kalguur_Act2", [])];
    static readonly Poe2Areas.Area Town = new("G2_town", 0x6a61, 32, [.. Destinations, .. Destinations], Town: true, Act: 2);

    readonly string _file = Path.Combine(Path.GetTempPath(), $"quest-objects-{Guid.NewGuid():N}.json");
    readonly IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> _types;

    public LaterActsPoe2TestsCaravan()
    {
        Poe2Areas.ServeLaterActs([Town, .. Stops.SelectMany(s => s.Also.Append(s.Area)).Concat(Destinations).Distinct()
            .Select((id, i) => new Poe2Areas.Area(id, (ushort)(0x5100 + i), 20, ["G2_town"], Act: 2))]);
        Poe2Travel.Current = new(Town.Id, [.. Stops.Select((s, i) => new Poe2Travel.Stop(i, s.Area, Also: s.Also))]);
        Poe2Travel.Enabled = true;
        // quest_objects.py's rows on build 27491293.
        File.WriteAllText(_file, """
            [
             {"id":"Metadata/Terrain/Gallows/Act2/2_town/Objects/CaravanBlocker","components":["Positioned","BaseEvents"],"clientMade":true,"blocking":{"size":10,"block_quest_flag":"CaravanStopping"}},
             {"id":"Metadata/Terrain/Gallows/Act2/2_town/Objects/CaravanBlocker2","components":["Positioned","BaseEvents"],"clientMade":true,"blocking":{"size":10,"unblock_quest_flag":"A2PerennialKingSlain"}},
             {"id":"Metadata/Terrain/Gallows/Act2/2_town/Objects/CaravanUnblocker","components":["Positioned","BaseEvents"],"clientMade":true,"blocking":{"size":10,"block_quest_flag_all":"Visited-G3_1"}}
            ]
            """);
        _types = Poe2QuestObjects.Load(_file);
    }

    public void Dispose()
    {
        File.Delete(_file);
        Poe2Areas.ServeLaterActs([]);
        (Poe2Travel.Current, Poe2Travel.Enabled) = (null, false);
        Poe2Travel.Parked.TryRemove(Name, out _);
    }

    const string Name = "RampTester";
    static ushort Hash(string id) => Poe2Areas.ById(id)!.Hash;
    static string Id(ushort hash) => Poe2Areas.ByHash(hash)?.Id ?? $"0x{hash:x4}";

    // town_Worship.arm's lines, in its order: the k-th ExitTransition is the exit to connection k.
    static Poe2PlacedObject[] Objects()
    {
        const string folder = "Metadata/Terrain/Gallows/Act2/2_town/Objects/", room = "town_Worship.arm";
        Poe2PlacedObject At(string type, Cell c) => new(type, "a.ao", room, c.X, c.Y, 0);
        var council = At(Poe2Travel.CaravanExitType, Council);
        return [.. Enumerable.Repeat(council, 7), At(Poe2Travel.CouncilRampType, (563, 305)), At(Poe2Travel.SideRampType, (386, 348)), .. Enumerable.Repeat(council, 5),
            At(Poe2Travel.CaravanExitType, (386, 344)), .. Enumerable.Repeat(At(Poe2Travel.CaravanExitType, Side), 12),
            At(folder + "CaravanBlocker", (386, 351)), At(folder + "CaravanUnblocker", (386, 351)), At(folder + "CaravanBlocker2", (386, 351)), council,
            At("Metadata/MiscellaneousObjects/Waypoint", (345, 172))];
    }

    const int Width = 700, Height = 900;

    static ServerLevelsPoe2.AreaData Layout()
    {
        var floor = new byte[Width * Height];
        void Fill(int x0, int y0, int x1, int y1)
        {
            for (int y = y0; y <= y1; y++) Array.Fill(floor, (byte)1, y * Width + x0, x1 - x0 + 1);
        }
        Fill(230, 150, 480, 332);   // the deck
        Fill(480, 150, 640, 282);
        Fill(560, 283, 568, 298);   // the council ramp
        Fill(382, 333, 390, 366);   // the side ramp
        Fill(200, 367, 640, 867);   // the ground below
        return ServerLevelsPoe2.From(new Poe2Level(Town.Id, 1, Width, Height, floor, Objects(), [], new Dictionary<string, Poe2Entrance>(), 0, 0, []));
    }

    sealed record Visit(InstanceSessionPoe2 Session, Cell Spawn, AreaTransitionObjectPoe2 Exit, IReadOnlyList<byte[]> Entry, Func<int, int, bool> Floor);

    // The caravan entered as Program.Poe2 enters it.
    Visit Enter(string? from, string[] flags, IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType>? sent = null)
    {
        const uint ticket = 0xc0ffee06;
        if (from is not null) Poe2Areas.CameFrom[ticket] = new(Hash(from));
        var layout = Layout();
        var (none, objects) = Program.Poe2Layout("test", Town.Hash, 1, layout);
        var exits = Program.Poe2CaravanExits("test", ticket, Name, Town.Hash, objects, none);
        Cell spawn = Program.Poe2Spawn("test", ticket, Town.Hash, exits, objects, layout.Walkable);
        var session = new InstanceSessionPoe2(new(spawn.X, spawn.Y, 100), walkable: layout.Walkable, exits: exits, questFlags: flags, area: Town,
            serverObjects: Poe2ServerObjects.InArea(objects, sent ?? Poe2QuestObjects.Merge(new Dictionary<string, Poe2ServerObjects.ObjectType>(), _types), []),
            heldBlockers: Program.Poe2HeldBlockers("test", Town.Hash, objects, _types)) { LaterActsTravel = Poe2Travel.Enabled };
        var entry = session.Handle(Convert.FromHexString("009A000000000000000000"), 0);
        session.Tick(0);
        return new(session, spawn, Assert.Single(exits), entry, layout.Walkable!);
    }

    /// <summary>The way over the floor from a cell to another, whatever stands on it.</summary>
    internal static List<Cell> Route(Func<int, int, bool> floor, Cell from, Cell to)
    {
        var back = new Dictionary<Cell, Cell> { [from] = from };
        var next = new Queue<Cell>([from]);
        while (next.TryDequeue(out var c) && c != to)
            foreach (var n in new Cell[] { (c.X, c.Y + 1), (c.X, c.Y - 1), (c.X + 1, c.Y), (c.X - 1, c.Y) })
                if (floor(n.X, n.Y) && back.TryAdd(n, c)) next.Enqueue(n);
        Assert.True(back.ContainsKey(to), $"no floor from {from} to {to}");
        var way = new List<Cell> { to };
        while (way[^1] != from) way.Add(back[way[^1]]);
        way.Reverse();
        return way;
    }

    /// <summary>Walks a route cell by cell until the session stands still or leaves; where it got to.</summary>
    internal static Cell Walk(InstanceSessionPoe2 session, List<Cell> route)
    {
        double now = 1;
        session.Tick(now);
        Assert.Equal(route[0], session.Walk.Cell(now));
        for (int i = 1; i < route.Count && session.LeavingTo is null; i++)
        {
            var w = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
            InstanceProtocol.CompactInt(w, (route[i].X - route[i - 1].X) * 180);
            InstanceProtocol.CompactInt(w, (route[i].Y - route[i - 1].Y) * 180);
            session.Handle(w.U8(0).U8(0).U8(0).ToArray(), now);
            now += 1 / session.Walk.Speed;
            session.Tick(now);
            if (session.Walk.Cell(now) != route[i]) break;
        }
        return session.Walk.Cell(now);
    }

    /// <summary>The character's flags along the act, and whether the way down the side ramp is open then.</summary>
    public static TheoryData<string[], bool> Times => new()
    {
        { [], false },
        { [Slain], true },
        { [Slain, Stopping], false },
        { [Slain, InActThree], false },
        { [InActThree], false },   // a character let into Act 3 early
    };

    static bool RampLowered(IEnumerable<byte[]> entry) => entry.Any(m => m.SequenceEqual(InstanceProtocolPoe2.TownScene(Poe2Travel.RevealScene)));

    [Theory]
    [MemberData(nameof(Times))]
    public void The_council_ramp_always_leads_to_the_parked_stop(string[] flags, bool _)
    {
        Poe2Travel.Parked[Name] = 1;
        var caravan = Enter(null, flags);

        var at = Walk(caravan.Session, Route(caravan.Floor, caravan.Spawn, Council));

        Assert.Equal("G2_2", Id(caravan.Session.LeavingTo!.Value));
        Assert.Equal((Council.X, Council.Y, 1), (caravan.Exit.GridX, caravan.Exit.GridY, caravan.Exit.Index));
        Assert.InRange(Math.Max(Math.Abs(at.X - Council.X), Math.Abs(at.Y - Council.Y)), 0, InstanceSessionPoe2.ExitReach);
    }

    [Theory]
    [MemberData(nameof(Times))]
    public void The_side_ramp_is_lowered_and_walked_down_only_for_the_hooded_ones_reveal(string[] flags, bool open)
    {
        Poe2Travel.Parked[Name] = 1;
        var caravan = Enter(null, flags);
        var down = Route(caravan.Floor, caravan.Spawn, Reveal);

        var at = Walk(caravan.Session, down);

        Assert.Null(caravan.Session.LeavingTo);   // nothing on the ramp takes the player away
        Assert.Equal(open ? Reveal : down.Last(c => c.Y == 340), at);
        Assert.Equal(!open, caravan.Session.QuestBlocked(Side.X, Side.Y));
        Assert.Equal(open && Poe2Build.Is100, RampLowered(caravan.Entry));   // 0.5.5's message was not read
    }

    // The scene of the 0x1e sent for an area: on 1.0 the client lowers the ramp by it on entering (seen live), and by the
    // message above only at the next flag change.
    byte SceneOf(string area, params string[] flags) => Program.Poe2AreaInstance(Hash(area), 1, 5, flags, _types).MiniQuestState;

    [Theory]
    [MemberData(nameof(Times))]
    public void The_town_is_entered_in_the_reveals_scene_only_while_the_side_ramp_is_open(string[] flags, bool open)
    {
        Assert.Equal(open && Poe2Build.Is100 ? 13 : 0, SceneOf("G2_town", flags));
        // Any other area, and its own seed, instance and hash, are what they were.
        Assert.Equal(new AreaInstancePoe2(5, Hash("G2_1"), 1, 0), Program.Poe2AreaInstance(Hash("G2_1"), 1, 5, flags, _types));
        Assert.Equal(new AreaInstancePoe2(5, Hash("G1_town"), 1, 0), Program.Poe2AreaInstance(Hash("G1_town"), 1, 5, flags, _types));
        // Both messages name the same scene.
        Assert.Equal(SceneOf("G2_town", flags) == Poe2Travel.RevealScene, RampLowered(Enter(null, flags).Entry));
    }

    [Fact]
    public void The_scene_comes_before_the_player_and_the_blockers_are_never_sent()
    {
        var entry = Enter("G2_1", [Slain]).Entry.ToList();
        int scene = entry.FindIndex(m => m.SequenceEqual(InstanceProtocolPoe2.TownScene(13)));
        int player = entry.FindIndex(m => (m[0] << 8 | m[1]) == InstanceProtocolPoe2.CreateObjectId);
        if (Poe2Build.Is100) Assert.InRange(scene, 0, player - 1);
        else Assert.Equal(-1, scene);

        // S→C 0x2f7: u16 id, the object header (u32 entity, u32, u8, u16), u32 type.
        string[] Sent(IEnumerable<byte[]> messages) => [.. from m in messages
            where (m[0] << 8 | m[1]) == InstanceProtocolPoe2.CreateObjectId
            from type in _types.Keys
            where m.AsSpan(13, 4).SequenceEqual(new LoginWriter().U32(InstanceEntities.ObjectTypeHash(type)).ToArray())
            select type.Split('/')[^1]];
        Assert.Empty(Sent(entry));
        // They would go out if the Gateway's types had them.
        Assert.Equal(["CaravanBlocker", "CaravanBlocker2", "CaravanUnblocker"], Sent(Enter("G2_1", [Slain], _types).Entry).Order());
    }

    [Theory]
    [MemberData(nameof(Times))]
    public void Coming_back_keeps_the_stop_the_caravan_is_parked_at(string[] flags, bool _)
    {
        for (int stop = 0; stop < Stops.Length; stop++)
        {
            // A stop's area without a door of its own (G2_3s) is left by the first one, as before.
            foreach (string from in Stops[stop].Also.Prepend(Stops[stop].Area))
            {
                var back = Enter(from, flags);
                Assert.Equal((stop, from), (Poe2Travel.Parked[Name], Id(back.Exit.DestinationHash16)));
                Assert.Equal(Council, (back.Exit.GridX, back.Exit.GridY));
            }
            // From Act 3, by no stop, and after a login: still there.
            foreach (string? from in new[] { "G3_1", null })
            {
                var again = Enter(from, flags);
                Assert.Equal((stop, Stops[stop].Area), (Poe2Travel.Parked[Name], Id(again.Exit.DestinationHash16)));
            }
        }
    }

    [Fact]
    public void Without_the_later_acts_or_an_up_to_date_file_nothing_is_held_and_no_scene_is_sent()
    {
        var (_, objects) = Program.Poe2Layout("test", Town.Hash, 1, Layout());
        Assert.Equal(3, Program.Poe2HeldBlockers("test", Town.Hash, objects, _types).Count);

        var older = Program.Poe2HeldBlockers("test", Town.Hash, objects, new Dictionary<string, Poe2ServerObjects.ObjectType>());
        Assert.Empty(older);
        Assert.False(Poe2Travel.SideRampOpen(older, new HashSet<string> { Slain }));
        Assert.Equal(0, Program.Poe2AreaInstance(Town.Hash, 1, 5, [Slain], new Dictionary<string, Poe2ServerObjects.ObjectType>()).MiniQuestState);

        Poe2Travel.Enabled = false;
        Assert.Empty(Program.Poe2HeldBlockers("test", Town.Hash, objects, _types));
        Assert.Equal(0, SceneOf("G2_town", Slain));
        Poe2Travel.Enabled = true;
        // An Act 1 area holds none, whatever its level has.
        Assert.Empty(Program.Poe2HeldBlockers("test", Hash("G1_town"), objects, _types));
        Poe2Areas.ServeLaterActs([]);
        Assert.Empty(Program.Poe2HeldBlockers("test", Town.Hash, objects, _types));
    }
}
