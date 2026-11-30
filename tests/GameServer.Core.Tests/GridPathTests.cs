using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Monster routes on the walk map (GridPath) and a chase that uses them.</summary>
public class GridPathTests
{
    // Open ground 0..99 × 0..99 with a wall at x = 50 from y = 0 to y = 80: the way round is below it.
    static bool Walled(int x, int y) => x is >= 0 and < 100 && y is >= 0 and < 100 && !(x == 50 && y <= 80);

    [Fact]
    public void A_route_goes_round_a_wall_and_never_through_it()
    {
        var route = GridPath.Route(Walled, (40, 40), (60, 40), stop: 1);

        Assert.Equal((40, 40), route[0]);
        Assert.True(Math.Abs(route[^1].X - 60) <= 1 && Math.Abs(route[^1].Y - 40) <= 1, $"ends at {route[^1]}");
        Assert.All(route, c => Assert.True(Walled(c.X, c.Y), $"through the wall at {c}"));
        Assert.Contains(route, c => c.Y > 80);                       // round the end of the wall
    }

    [Fact]
    public void The_next_leg_is_a_clear_straight_line_towards_the_way_round()
    {
        var next = GridPath.Next(Walled, (40, 40), (60, 40), stop: 1);

        Assert.True(next.Y > 40 && next.X <= 50, $"next {next}");   // heads down along the wall, not into it
        Assert.Equal((40, 40), GridPath.Next(Walled, (40, 40), (41, 40), stop: 3));   // already there
    }

    [Fact]
    public void A_chasing_monster_walks_round_a_wall_on_a_walk_map()
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 60);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(40, 40, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, new Poe2Monsters.Attack(1, 1, 2000, 7, 21391, 26777));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 60, GridY: 40, Life: 58), walkable: Walled,
            monsters: [zombie], random: new Random(1));
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);

        var order = Assert.Single(session.Tick(0));

        // 0x64 for the monster from its cell (40, 40), heading down (dy > 0), not east into the wall.
        Assert.Equal(0x64, order[1]);
        var at = 13;
        Assert.True(InstanceMovementPoe2.TryReadCompactInt(order, ref at, out int dx));
        Assert.True(InstanceMovementPoe2.TryReadCompactInt(order, ref at, out int dy));
        Assert.True(dy > Math.Abs(dx), $"direction ({dx}, {dy})");
        for (int t = 1; t <= 40; t++)
        {
            session.Tick(t * 0.25);
            var cell = session.MonsterCell(0, t * 0.25);
            Assert.True(Walled(cell.X, cell.Y), $"in the wall at {cell}");
        }
    }
}
