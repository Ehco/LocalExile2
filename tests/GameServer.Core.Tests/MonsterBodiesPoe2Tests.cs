using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The client's body rule (<see cref="Poe2Bodies"/>; PORTING-POE2.md, "Monster bodies on the client"): a step
/// into a cell closer to a body than the two sizes is refused. The other monsters are bodies to a monster only with
/// Game_POE2_MONSTER_BODIES=1 (off: the client draws them overlapping).</summary>
public class MonsterBodiesPoe2Tests
{
    [Fact]
    public void A_step_is_refused_closer_than_the_two_sizes_in_whole_cells()
    {
        // 0x141e00b30: d² < (max(body + mover + 1, 1) − 1)².
        var guard = new Poe2Pathfinder.Body(10, 0, 3);
        Assert.False(Poe2Bodies.Blocks((4, 0), 3, guard));     // 6 apart: touching is allowed
        Assert.True(Poe2Bodies.Blocks((5, 0), 3, guard));
        Assert.True(Poe2Bodies.Blocks((6, 4), 3, guard));      // 16 + 16 < 36
        Assert.True(Poe2Bodies.Blocks((5, 3), 3, guard));      // 25 + 9 < 36
        Assert.False(Poe2Bodies.Blocks((4, 3), 3, guard));     // 36 + 9
        Assert.True(Poe2Bodies.Blocks((4, 3), 4, guard));      // 45 < 49
        // Sizes 0 against 0: nothing blocks, not even the same cell.
        Assert.False(Poe2Bodies.Blocks((0, 0), 0, new(0, 0, 0)));
    }

    [Fact]
    public void A_walk_stands_on_the_cell_before_the_first_refused_step()
    {
        IReadOnlyList<(int X, int Y)> path = [(0, 0), (20, 0)];
        var walked = Poe2Bodies.WalkUntilBlocked(path, 3, [new(12, 0, 3)]);
        // (7, 0) is 5 from the body: refused; it stands on (6, 0).
        Assert.Equal([(0, 0), (6, 0)], walked);
        // Nothing in the way: the path itself.
        Assert.Same(path, Poe2Bodies.WalkUntilBlocked(path, 3, [new(12, 10, 3)]));
        // A turn: the first segment is walked whole, the second up to its refused step.
        Assert.Equal([(0, 0), (10, 0), (10, 5)], Poe2Bodies.WalkUntilBlocked([(0, 0), (10, 0), (10, 20)], 2, [new(10, 9, 2)]));
    }

    [Fact]
    public void A_walker_inside_a_body_cannot_step_while_every_next_cell_is_inside_too()
    {
        Assert.Equal([(10, 0)], Poe2Bodies.WalkUntilBlocked([(10, 0), (20, 0)], 3, [new(12, 0, 3)]));
        // Walking away it is free once the next cell is outside: from (8, 0) the next, (7, 0), is 5 from (12, 0); from
        // (7, 0) the next, (6, 0), is 6.
        Assert.Equal([(8, 0)], Poe2Bodies.WalkUntilBlocked([(8, 0), (0, 0)], 3, [new(12, 0, 3)]));
        IReadOnlyList<(int X, int Y)> away = [(7, 0), (0, 0)];
        Assert.Same(away, Poe2Bodies.WalkUntilBlocked(away, 3, [new(12, 0, 3)]));
    }

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // A Rotting Guard (ObjectSize 3) at (20, 46) chasing the player at (80, 46), and a second guard without an attack (it
    // never moves) standing at (45, 46) on the straight line, on 4 × 4 tiles of open ground.
    static InstanceSessionPoe2 Chase(bool bodies)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 70,
            ObjectSize: 3);
        var attack = new Poe2Monsters.Attack(10, 10, 2000, 7, 21391, 26777);
        Poe2Monster Guard(int x, int y, Poe2Monsters.Attack? a) =>
            new(variety.Id, 1736, 2, new MonsterObjectPoe2(x, y, 20, MonsterObjectPoe2.BaseComponents), variety, null, a);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 80, GridY: 46, Life: 5800,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch))), walkable: (_, _) => true,
            monsters: [Guard(20, 46, attack), Guard(45, 46, null)])
        {
            MonsterBodiesEnabled = bodies,
        };
        int w = 4 * 23;
        var cells = new byte[w * w];
        Array.Fill(cells, (byte)5);
        session.WalkArea = Poe2Pathfinder.Area.FromGrid(cells, w, w);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static double Apart((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_monster_walks_through_another_monster_unless_the_bodies_are_on(bool bodies)
    {
        var session = Chase(bodies);
        double closest = double.MaxValue;
        for (double t = 0; t <= 8; t += 0.05)
        {
            session.Tick(t);
            closest = Math.Min(closest, Apart(session.MonsterPosition(0, t), (45, 46)));
        }

        if (bodies)
        {
            // Round the standing guard's ring (the walk is whole cells; between two waypoints the estimate is on the line).
            Assert.True(closest >= 5, $"closest {closest}");
            Assert.True(Apart(session.MonsterPosition(0, 8), (80, 46)) < 12, $"{session.MonsterPosition(0, 8)}");
        }
        // As the client draws them (track-combat1.log: two Rotting Guards on one cell): straight through.
        else Assert.True(closest < 1.5, $"closest {closest}");
    }
}
