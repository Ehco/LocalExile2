using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The server's estimate of a monster the client walks, and the moves that keep the client on it
/// (PORTING-POE2.md, "Monster positions").</summary>
public class MonsterWalkTests
{
    [Fact]
    public void A_walk_keeps_a_fractional_position_and_stops_at_its_end()
    {
        var walk = new MonsterWalk(100, 100, 10);

        Assert.Equal(new MonsterWalk.Order(180, 0, 100, 100), walk.Go((110, 100), 0));
        Assert.Equal((102.5, 100), walk.Position(0.25));
        Assert.Equal((103, 100), walk.Cell(0.3));
        Assert.Null(walk.Tick(0.99));
        Assert.Equal(new MonsterWalk.Order(0, 0, 110, 100), walk.Tick(1));
        Assert.False(walk.Walking);
        Assert.Null(walk.Tick(2));
    }

    [Fact]
    public void Past_the_legs_end_the_client_walks_on_in_the_direction_until_the_next_move()
    {
        var walk = new MonsterWalk(100, 100, 10);
        walk.Go((110, 100), 0);

        Assert.Null(walk.Overrun(0.5));   // the leg still runs
        Assert.Equal((113.0, 100.0), walk.Overrun(1.3));
        walk.WalkOn(walk.Overrun(1.3)!.Value, 1.3);
        Assert.Equal((113, 100), walk.Cell(1.3));
        Assert.True(walk.Walking);
        // Planned on from there: no new message before the correction is due, the leg from the walked-on cell.
        Assert.Null(walk.Go((120, 100), 1.3, correction: 2));
        Assert.Equal((115, 100), walk.Cell(1.5));
        walk.Stop(2);
        Assert.Null(walk.Overrun(3));   // standing
    }

    [Fact]
    public void Re_planning_does_not_round_the_position_to_whole_cells()
    {
        var walk = new MonsterWalk(0, 0, 10);
        walk.Go((100, 0), 0);
        for (int k = 1; k <= 8; k++) walk.Go((100, 3), k * 0.04);   // 0.4 cells on each time: rounding each would stay put

        Assert.InRange(walk.Position(0.32).X, 3.1, 3.3);
    }

    [Fact]
    public void A_walking_monster_is_sent_its_move_again_as_a_correction()
    {
        var walk = new MonsterWalk(0, 0, 10);
        Assert.NotNull(walk.Go((100, 0), 0));

        Assert.Null(walk.Go((100, 0), 0.1));                                    // nothing new yet
        Assert.Equal(new MonsterWalk.Order(180, 0, 3, 0), walk.Go((100, 0), 0.3));   // due: the same direction, the cell now
        Assert.Equal(new MonsterWalk.Order(0, 180, 3, 0), walk.Go((3, 50), 0.31));  // a turn: at once
    }

    [Fact]
    public void Corrections_can_be_left_to_turns_only()
    {
        var walk = new MonsterWalk(0, 0, 10);
        walk.Go((100, 0), 0, double.PositiveInfinity);

        Assert.Null(walk.Go((100, 0), 5, double.PositiveInfinity));
    }

    [Fact]
    public void A_turn_is_sent_at_once_and_a_stop_only_when_walking()
    {
        var walk = new MonsterWalk(0, 0, 10);
        Assert.Null(walk.Stop(0));
        walk.Go((100, 0), 0);

        var turn = walk.Go((1, 50), 0.1);

        Assert.NotNull(turn);
        Assert.True(turn.Value.Dy > 170);
        Assert.Equal(new MonsterWalk.Order(0, 0, 1, 1), walk.Stop(0.2));
        Assert.Equal((1, 1), walk.Cell(5));
    }

    [Fact]
    public void A_pause_moves_the_walk_on_by_its_length()
    {
        var walk = new MonsterWalk(0, 0, 10);
        walk.Go((10, 0), 0);
        walk.Shift(5);

        Assert.Equal((0, 0), walk.Cell(5));
        Assert.Equal(new MonsterWalk.Order(0, 0, 10, 0), walk.Tick(6));
    }

    [Fact]
    public void A_route_keeps_a_body_clear_of_a_corner_it_would_graze()
    {
        // An open field with a wall block whose corner the straight line from (0, 0) to (20, 4) passes one cell from.
        bool Walkable(int x, int y) => x is >= -30 and <= 60 && y is >= -30 and <= 60 && !(x is >= 8 and <= 12 && y is >= 3 and <= 10);

        var thin = GridPath.Next(Walkable, (0, 0), (20, 4), 0);
        var wide = GridPath.Next(Walkable, (0, 0), (20, 4), 0, body: 2);

        Assert.True(Clearance(thin) < 2, $"{thin}");
        Assert.True(Clearance(wide) >= 1.5, $"{wide}");
    }

    // How near the line from (0, 0) to the cell passes the wall block.
    static double Clearance((int X, int Y) to)
    {
        double least = double.MaxValue;
        for (double t = 0; t <= 1; t += 0.01)
        {
            double x = to.X * t, y = to.Y * t, dx = Math.Max(0, Math.Max(7.5 - x, x - 12.5)), dy = Math.Max(0, Math.Max(2.5 - y, y - 10.5));
            least = Math.Min(least, Math.Sqrt(dx * dx + dy * dy));
        }
        return least;
    }

    static double Distance((int X, int Y) a, (int X, int Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    static InstanceSessionPoe2 TwoZombies((int X, int Y) a, (int X, int Y) b)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, ObjectSize: 3,
            MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(10, 10, 2000, 7, 21391, 26777);
        Poe2Monster At((int X, int Y) c) => new(variety.Id, 1736, 2, new MonsterObjectPoe2(c.X, c.Y, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), monsters: [At(a), At(b)], random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void Two_monsters_coming_the_same_way_stop_apart()
    {
        var session = TwoZombies((215, 200), (216, 201));
        for (double t = 0; t <= 4; t += 1.0 / 30) session.Tick(t);

        var a = session.MonsterCell(0, 4);
        var b = session.MonsterCell(1, 4);
        Assert.True(Distance(a, b) >= 3, $"{a} and {b}");
        Assert.True(Distance(a, (200, 200)) <= 9 && Distance(b, (200, 200)) <= 9, $"{a} and {b}");
    }

    [Fact]
    public void Each_move_sent_is_traced_with_the_estimate()
    {
        var session = TwoZombies((230, 200), (230, 230));
        var lines = new List<string>();
        session.MonsterTrace = lines.Add;
        session.MonsterSpeedScale = 2;

        session.Tick(0);

        Assert.Contains(lines, l => l.StartsWith($"move {session.MonsterId(0)} -180,0 at 230,200 pos 230,200 to ") && l.Contains(" speed 14 "));
    }
}
