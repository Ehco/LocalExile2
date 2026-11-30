using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Monster position sync (PORTING-POE2.md, wave 85): the bodies, the drift bound, the resync and the
/// body-edge melee reach.</summary>
public class MonsterSyncPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));

    // Rotting Guards (ObjectSize 3, MaximumAttackDistance 7, 7 cells/s) at the given cells, the player at (200, 200), an
    // open walk map.
    static InstanceSessionPoe2 InWorld(Action<InstanceSessionPoe2>? setup, params (int X, int Y)[] at)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 60,
            ObjectSize: 3);
        var attack = new Poe2Monsters.Attack(10, 10, 2000, 7, 21391, 26777);
        var monsters = at.Select(c => new Poe2Monster(variety.Id, 1736, 2,
            new MonsterObjectPoe2(c.X, c.Y, 20, MonsterObjectPoe2.BaseComponents), variety, null, attack)).ToArray();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800, Skills: WarriorSkills),
            walkable: (_, _) => true, monsters: monsters, random: new Random(1)) { MonsterCrowdEnabled = true };
        setup?.Invoke(session);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static bool IsSwing(byte[] m) => m[0] == 0x01 && m[1] == 0xc8;
    static bool IsTeleport(byte[] m) => m[0] == 0x01 && m[1] == 0xdd;

    static double Apart((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    [Fact]
    public void A_body_radius_comes_from_the_object_size()
    {
        Assert.Equal(2, MonsterCrowd.RadiusOf(3));
        Assert.Equal(0.5, MonsterCrowd.RadiusOf(0));
        Assert.Equal(MonsterCrowd.MaxRadius, MonsterCrowd.RadiusOf(20));
        // A Rotting Guard on the player: 2 + 1 + 7 units (0.64 cells) + 1.
        Assert.Equal(4.644, MonsterCrowd.MeleeReach(2, MonsterCrowd.PlayerRadius, 7, 1, InstanceSessionPoe2.UnitsPerCell), 3);
    }

    [Fact]
    public void A_walker_inside_a_standing_body_is_pushed_to_its_edge()
    {
        var crowd = new MonsterCrowd([new(0, 10, 10, 2, Movable: true), new(1, 12, 10, 2)]);

        var to = crowd.Separate(0, 10, 10, 2);

        // Touching is 4 less the tolerance apart: all of the push on the walker, away from the other's centre.
        Assert.Equal((8.5, 10.0), to);
        Assert.Null(crowd.Separate(0, 8.5, 10, 2));
    }

    [Fact]
    public void Two_walkers_inside_each_other_take_half_the_push_each_and_coincident_ones_part_along_x()
    {
        var crowd = new MonsterCrowd([new(0, 10, 10, 2, true), new(1, 10, 10, 2, true)]);

        var first = crowd.Separate(0, 10, 10, 2)!.Value;
        var second = crowd.Separate(1, 10, 10, 2)!.Value;

        Assert.Equal((8.25, 10.0), first);
        Assert.Equal((11.75, 10.0), second);
    }

    [Fact]
    public void A_push_onto_a_wall_is_shortened_or_left_out()
    {
        var crowd = new MonsterCrowd([new(0, 10, 10, 2, true), new(1, 12, 10, 2)]);

        Assert.Equal((9.25, 10.0), crowd.Separate(0, 10, 10, 2, (x, _) => x >= 9));   // 8.5 is a wall, half the push is not
        Assert.Null(crowd.Separate(0, 10, 10, 2, (x, _) => x >= 11));
    }

    [Fact]
    public void A_route_goes_round_a_body_but_not_round_the_one_it_goes_for()
    {
        // A body on the straight line from (0, 0) to (30, 0).
        var crowd = new MonsterCrowd([new(0, 0, 0, 1), new(1, 10, 0, 2), new(InstanceSessionPoe2.PlayerBodyKey, 30, 0, 1)]);
        var open = (Func<int, int, bool>)((_, _) => true);

        var around = crowd.Walkable(open, 0, 0, 0, 1, ignore: InstanceSessionPoe2.PlayerBodyKey);
        var route = GridPath.Route(around, (0, 0), (30, 0), 2);

        Assert.False(around(10, 0));
        Assert.True(around(28, 0));                                   // the player's body does not block the way to it
        Assert.All(route, c => Assert.True(Apart(c, (10, 0)) >= 2.5));
        Assert.NotEqual(0, GridPath.Next(around, (0, 0), (30, 0), 2).Y);
        // Bodies it already overlaps and bodies out of sight do not block.
        Assert.Same(open, new MonsterCrowd([new(1, 1, 0, 2), new(2, 40, 0, 2)]).Walkable(open, 0, 0, 0, 1));
    }

    [Fact]
    public void Drift_grows_with_the_walk_and_the_pushes_and_a_sync_clears_it()
    {
        var walk = new MonsterWalk(0, 0, 10);
        walk.Go((100, 0), 0);
        walk.Go((100, 0), 2);                                 // 20 cells walked

        Assert.Equal(20 * MonsterCrowd.SpeedTolerance, walk.Drift, 6);
        walk.Displace((20, 3), 2);
        Assert.Equal(1 + 3, walk.Drift, 6);
        // Still walking to (100, 0) at 10 cells/s from where it was pushed.
        Assert.True(walk.Walking);
        Assert.Equal(2 + Math.Sqrt(80 * 80 + 9) / 10, walk.Arrive, 6);
        walk.Synced(3);
        Assert.Equal(0, walk.Drift);
    }

    [Fact]
    public void A_pack_spawned_in_one_cell_does_not_stay_stacked()
    {
        var session = InWorld(null, (230, 200), (230, 200), (230, 201));

        for (double t = 0; t <= 2; t += 0.05) session.Tick(t);

        var p = Enumerable.Range(0, 3).Select(i => session.MonsterPosition(i, 2)).ToArray();
        double apart = 2 + 2 - MonsterCrowd.Tolerance - 0.6;   // touching, less the estimates' walk since the last push
        Assert.True(Apart(p[0], p[1]) >= apart, $"{p[0]} {p[1]}");
        Assert.True(Apart(p[0], p[2]) >= apart, $"{p[0]} {p[2]}");
        Assert.True(Apart(p[1], p[2]) >= apart, $"{p[1]} {p[2]}");
    }

    [Fact]
    public void Without_the_crowd_the_pack_walks_through_each_other_as_before()
    {
        var session = InWorld(s => s.MonsterCrowdEnabled = false, (230, 200), (230, 200));

        for (double t = 0; t <= 1; t += 0.05) session.Tick(t);

        // Only the decisions' stagger (a quarter of a second, 1.75 cells) keeps them apart: closer than touching.
        Assert.True(Apart(session.MonsterPosition(0, 1), session.MonsterPosition(1, 1)) < 2.5);
    }

    [Fact]
    public void With_body_reach_a_monster_swings_only_once_its_edge_is_in_reach()
    {
        var cells = InWorld(null, (206, 200));
        var bodies = InWorld(s => s.MonsterBodyReach = true, (206, 200));

        Assert.Contains(cells.Tick(0), IsSwing);                // 6 cells: in reach as 7 + 2 cells
        var walk = bodies.Tick(0);
        Assert.DoesNotContain(walk, IsSwing);                   // 6 cells: out of 4.64
        Assert.Equal(0x64, walk.Single()[1]);
        bool swung = false;
        for (double t = 0.05; t <= 1 && !swung; t += 0.05) swung = bodies.Tick(t).Any(IsSwing);
        Assert.True(swung);
        Assert.InRange(Apart(bodies.MonsterPosition(0, 1), (200, 200)), 3, 4.7);
    }

    [Fact]
    public void A_monster_that_stops_with_drift_is_teleported_onto_the_estimate_when_resync_is_on()
    {
        var off = InWorld(null, (240, 200));
        var on = InWorld(s => s.MonsterResyncCells = 1, (240, 200));

        var sentOff = new List<byte[]>();
        var sentOn = new List<byte[]>();
        for (double t = 0; t <= 6; t += 0.05)
        {
            sentOff.AddRange(off.Tick(t));
            sentOn.AddRange(on.Tick(t));
        }

        Assert.DoesNotContain(sentOff, IsTeleport);
        // 40 cells less its reach walked (about 31 cells, 1.5 cells of drift): the teleport comes right before the swing.
        int teleport = sentOn.FindIndex(IsTeleport);
        Assert.True(teleport >= 0);
        Assert.True(IsSwing(sentOn[teleport + 1]));
        var cell = on.MonsterCell(0, 6);
        Assert.Equal(InstanceMovementPoe2.Teleport(on.MonsterId(0), cell.X, cell.Y), sentOn[teleport]);
        Assert.True(on.MonsterDrift(0) < 1);
    }

    [Fact]
    public void An_on_demand_resync_teleports_the_standing_monsters()
    {
        var session = InWorld(null, (240, 200), (100, 100));
        for (double t = 0; t <= 2; t += 0.05) session.Tick(t);

        var sent = session.ResyncMonsters(2);

        // The first one walks (left to its corrections); the other, far off, stands.
        Assert.Equal([InstanceMovementPoe2.Teleport(session.MonsterId(1), 100, 100)], sent);
    }
}
