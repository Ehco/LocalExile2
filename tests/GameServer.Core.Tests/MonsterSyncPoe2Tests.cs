using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Monster position sync (PORTING-POE2.md, wave 85): the drift bound, the resync and the body-edge melee
/// reach. The bodies are the client's now: MonsterBodiesPoe2Tests.</summary>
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
            walkable: (_, _) => true, monsters: monsters, random: new Random(1));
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
    public void Drift_grows_with_the_walk_and_a_sync_clears_it()
    {
        var walk = new MonsterWalk(0, 0, 10);
        walk.Go((100, 0), 0);
        walk.Go((100, 0), 2);                                 // 20 cells walked

        Assert.Equal(20 * MonsterCrowd.SpeedTolerance, walk.Drift, 6);
        walk.Synced(3);
        Assert.Equal(0, walk.Drift);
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
