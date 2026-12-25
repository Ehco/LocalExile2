using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A walking monster's estimate as the client walks it: its Move's path from the client's own search
/// (<see cref="Poe2Pathfinder"/>), re-pathed every 0.25 s, standing at a short path's end (<see cref="MonsterWalk.ClientPath"/>;
/// PORTING-POE2.md, "The client's monster path search").</summary>
public class MonsterClientPathPoe2Tests
{
    // 4 × 4 tiles of open ground cut in two by a wall along x = 50.
    static Poe2Pathfinder.Area WalledArea()
    {
        int w = 4 * 23;
        var cells = new byte[w * w];
        Array.Fill(cells, (byte)5);
        for (int y = 0; y < w; y++) cells[y * w + 50] = 0;
        return Poe2Pathfinder.Area.FromGrid(cells, w, w);
    }

    static MonsterWalk Walker(Poe2Pathfinder.Area area, int x, int y, double speed, List<double>? plans = null) =>
        new(x, y, speed)
        {
            ClientPath = (t, from, aim) =>
            {
                plans?.Add(t);
                return Poe2Pathfinder.Find(area, from, aim, 1, 1).Waypoints;
            },
        };

    [Fact]
    public void The_aim_is_the_cell_plus_the_direction_floored_to_cells()
    {
        // 0x1421a36c0: 180 units × 0.092 = 16.56 → 16 cells; -127 × 0.092 = -11.68 → -12.
        Assert.Equal(16, (int)MathF.Floor(180 * MonsterWalk.UnitsToCells));
        Assert.Equal(-12, (int)MathF.Floor(-127 * MonsterWalk.UnitsToCells));
    }

    [Fact]
    public void An_open_walk_goes_straight_at_its_speed()
    {
        var walk = Walker(WalledArea(), 20, 80, 10);
        Assert.NotNull(walk.Go((40, 80), 0));
        var (x, y) = walk.Position(1);
        Assert.Equal(30, x, 6);
        Assert.Equal(80, y, 6);
    }

    [Fact]
    public void A_walk_into_a_wall_stands_at_the_end_of_the_clients_path()
    {
        var area = WalledArea();
        var walk = Walker(area, 40, 45, 10);
        walk.Go((60, 45), 0);   // the server's own leg goes through the wall in 2 s
        var (x, _) = walk.Position(1.9);
        // The aim (56, 45) is behind the wall: the jump-point search misses it, the older one (a monster's goal 16 cells
        // away) too within its 100 expansions; the client walks to the explored cell nearest the aim and stands there.
        Assert.True(x < 50, $"x {x}");
        Assert.Equal(walk.Position(1.9), walk.Position(1.5));

        var plain = new MonsterWalk(40, 45, 10);
        plain.Go((60, 45), 0);
        Assert.True(plain.Position(1.9).X > 50);
    }

    [Fact]
    public void The_client_re_paths_every_quarter_second_from_where_it_got_to()
    {
        var plans = new List<double>();
        var walk = Walker(WalledArea(), 10, 10, 8, plans);
        walk.Go((70, 10), 0, correction: double.PositiveInfinity);
        walk.Position(1.0);
        Assert.Equal([0, 0.25, 0.5, 0.75, 1.0], plans);
        walk.Position(0.6);   // an earlier time is read from the plans already made
        Assert.Equal(5, plans.Count);
    }

    [Fact]
    public void The_stop_stands_the_estimate_where_the_clients_walk_got_to()
    {
        var walk = Walker(WalledArea(), 40, 45, 10);
        walk.Go((60, 45), 0);
        var stood = walk.Position(walk.Arrive);
        var stop = walk.Tick(walk.Arrive);
        Assert.NotNull(stop);
        Assert.True(stop!.Value.IsStop);
        Assert.Equal(((int)Math.Round(stood.X), (int)Math.Round(stood.Y)), (stop.Value.X, stop.Value.Y));
        Assert.Equal(walk.Position(walk.Arrive + 5), walk.Position(walk.Arrive));
        Assert.False(walk.Walking);
    }

    [Fact]
    public void An_anchor_walks_on_from_the_clients_cell()
    {
        var walk = Walker(WalledArea(), 10, 80, 10);
        walk.Go((60, 80), 0);
        walk.Anchor((12, 80), 0.5);
        var (x, _) = walk.Position(1.0);
        Assert.Equal(17, x, 6);
    }

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_session_gives_its_monsters_the_clients_path_search(bool enabled)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 60,
            ObjectSize: 6);
        var monster = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(20, 20, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, new Poe2Monsters.Attack(10, 10, 2000, 7, 21391, 26777));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 60, GridY: 20, Life: 5800,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch))), walkable: (_, _) => true, monsters: [monster])
        {
            MonsterClientPathEnabled = enabled,
        };
        var area = WalledArea();
        session.WalkArea = area;
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        Assert.Equal(enabled, session.MonsterWalkOf(0).ClientPath is not null);
        // Terrain +0x138: the largest body + 1 (this monster's 6 + 1 over the player's 4 + 1).
        Assert.Equal(7, area.LargestBody);
    }

    [Fact]
    public void A_monster_killed_on_its_walk_stays_where_it_fell_and_searches_no_more_paths()
    {
        // 30 chaos damage a second kill it about half a second after the cast, half-way through its walk.
        var contagion = SpellsPoe2Tests.SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000,
            [new("ContagionPlayer", [], new() { ["base_skill_effect_duration"] = 5000, ["active_skill_base_area_of_effect_radius"] = 17 },
                new() { ["base_chaos_damage_to_deal_per_minute"] = 30 * 60 })]);
        var session = SpellsPoe2Tests.InWorld(contagion, 15, (220, 200));
        int searches = 0;
        var walk = session.MonsterWalkOf(0);
        walk.ClientPath = (_, from, aim) => { searches++; return [from, aim]; };
        walk.Speed = 5;
        walk.Go((240, 200), 0);
        session.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF08"
            + session.MonsterId(0).ToString("X8") + 220.ToString("X8") + 200.ToString("X8")), 0);
        double t = 0;
        while (session.MonsterLife(0) > 0 && t < 5) session.Tick(t += 0.033);
        Assert.Equal(0, session.MonsterLife(0));
        var fell = session.MonsterCell(0, t);
        Assert.InRange(fell.X, 221, 239);

        // Two minutes later (a raise asks for every corpse's cell): the walk's 0.25 s re-paths were all made up then, and
        // the corpse's cell was hundreds of cells on.
        int before = searches;
        Assert.Equal(fell, session.MonsterCell(0, t + 120));
        Assert.Equal(before, searches);
    }
}
