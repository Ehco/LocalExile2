using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 monsters' ranged attacks: the Vile Imp's sling (PORTING-POE2.md, wave 45).</summary>
public class RangedMonstersPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level1 = new(1, 20, 10, 10, 0, 0, 0);
    const uint Imp = 0x1001;

    // SlingUrchin1 as monster_varieties.py writes it: its combo melee (five additional stat sets) and its sling,
    // UrchinSlingProjectile (GrantedEffects 1732: SlingUrchinProjectile, 2250 units/s, radius 2, −40 % action distance,
    // the shot leaving at 896 ms of its 1320 ms attack).
    static readonly Poe2Monsters.Variety SlingImp = new("Metadata/Monsters/Urchins/SlingUrchin1", 234,
        [.. MonsterObjectPoe2.BaseComponents], Name: "Vile Imp", AttackSpeed: 1320, MinimumAttackDistance: 4,
        MaximumAttackDistance: 6, MovementSpeed: 37, ObjectSize: 2, MaxAgroRange: 105, AttackEffect: 1204,
        AttackLevels: [[1, 21399, 26781, 26782, 26783, 26784, 26785, 26786]],
        Ranged: new(1732, [[1, 22044, 27480]], "Metadata/Projectiles/SlingUrchinProjectile", 2250, 2, ActionDistance: -40, ReleaseMs: 896));

    static InstanceSessionPoe2 InWorld(int x, int y = 200, Func<int, int, bool>? walkable = null, Poe2Monsters.Variety? variety = null)
    {
        var v = variety ?? SlingImp;
        var imp = new Poe2Monster(v.Id, v.Row, 1, new MonsterObjectPoe2(x, y, 20, MonsterObjectPoe2.BaseComponents), v, Level1,
            Poe2Monsters.AttackOf(v, Level1), Poe2Monsters.RangedOf(v, Level1));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            walkable: walkable, monsters: [imp], random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);    // the monsters act from time 0
        return session;
    }

    // The imp's n-th action, a throw (each action carries its own sequence).
    static byte[] Throw(int x, int y = 200, int n = 1) => InstanceSkillsPoe2.ActionStarted(Imp, x, y, 200, 200, ActorSkillsPoe2.FirstSkillId + 1,
        InstanceSessionPoe2.MonsterActionFlags, sequence: InstanceSessionPoe2.ActionSequence(n));

    static bool IsPlayerLife(byte[] m) => m[0] == 0x01 && m[1] == 0xcf;

    [Fact]
    public void The_ranged_attack_comes_from_the_projectile_skill()
    {
        var ranged = Poe2Monsters.RangedOf(SlingImp, Level1)!;

        Assert.Equal(ActorSkillsPoe2.FirstSkillId + 1, ranged.SkillId);
        Assert.Equal((22044u, 27480u), (ranged.EffectsPerLevelRow, ranged.StatSetsPerLevelRow));
        Assert.Null(ranged.AdditionalStatSetRows);
        Assert.Equal(30, ranged.Reach);                                    // 50 cells − 40 %
        Assert.Equal(896, ranged.ContactMs);
        Assert.Equal(1320, ranged.AttackMs);
        Assert.Equal("Metadata/Projectiles/SlingUrchinProjectile", ranged.Projectile!.Id);
        Assert.Equal(2250 / InstanceSessionPoe2.UnitsPerCell, ranged.Projectile.CellsPerSecond, 6);
        Assert.Equal(2 + Poe2Monsters.ShotSlack, ranged.Projectile.Width);
        // Without a melee the sling is the first skill; without one the variety has no ranged attack.
        Assert.Equal(ActorSkillsPoe2.FirstSkillId, Poe2Monsters.RangedOf(SlingImp with { AttackLevels = null }, Level1)!.SkillId);
        Assert.Null(Poe2Monsters.RangedOf(SlingImp with { Ranged = null }, Level1));
        Assert.Null(Poe2Monsters.AttackOf(SlingImp, Level1)!.Projectile);
    }

    [Fact]
    public void The_monster_gets_both_skill_records_with_the_fields_their_effects_need()
    {
        var notes = new List<string>();
        var placed = new Poe2Areas.PlacedObject(SlingImp.Id, null, null, 210, 200, 0);
        var imp = Poe2Monsters.InArea([placed], new Dictionary<string, Poe2Monsters.Variety> { [SlingImp.Id] = SlingImp }, 1, [Level1], notes).Single();

        var skills = imp.Object.Skills!;
        Assert.Equal([ActorSkillsPoe2.FirstSkillId, ActorSkillsPoe2.FirstSkillId + 1], skills.Select(s => s.Id));
        Assert.Equal(5, skills[0].AdditionalStatSetRows!.Count);           // the combo melee's five stat sets
        Assert.Null(skills[1].AdditionalStatSetRows);                      // the sling has none
        Assert.False(skills[1].Minion);
        Assert.NotNull(imp.Ranged);

        // A record's bytes: 5 more per additional stat set reference, 1 more per stats list, 1 for a minion list.
        static int Length(GrantedSkillPoe2 s) { var w = new BlobWriter(); ActorSkillsPoe2.WriteRecord(w, s); return w.ToArray().Length; }
        Assert.Equal(Length(skills[1]) + 5 * 6, Length(skills[0] with { Stats = skills[1].Stats }));
        Assert.Equal(Length(skills[1]) + 1, Length(skills[1] with { Minion = true }));
        Assert.True(Poe2Monsters.Skill(Poe2Monsters.RangedOf(SlingImp with { Ranged = SlingImp.Ranged! with { Minion = true } }, Level1)!).Minion);
        Assert.True(Poe2Monsters.Skill(Poe2Monsters.AttackOf(SlingImp with { AttackMinion = true }, Level1)!).Minion);
    }

    [Fact]
    public void The_generators_ranged_entry_loads()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                [{"id":"Metadata/Monsters/Urchins/SlingUrchin1","row":234,"components":["Positioned"],"attackSpeed":1320,
                  "attackEffect":1204,"attackLevels":[[1,21399,26781]],
                  "ranged":{"effect":1732,"levels":[[1,22044,27480]],"projectile":"Metadata/Projectiles/SlingUrchinProjectile",
                    "speed":2250,"radius":2,"actionDistance":-40,"releaseMs":896}}]
                """);
            var v = Poe2Monsters.Load(path)[SlingImp.Id];

            Assert.Equal(new Poe2Monsters.RangedSkill(1732, v.Ranged!.Levels, "Metadata/Projectiles/SlingUrchinProjectile", 2250, 2, -40, false, 896), v.Ranged);
            Assert.Equal([1, 22044, 27480], v.Ranged.Levels.Single());
            Assert.False(v.AttackMinion);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void In_range_it_throws_from_where_it_stands_and_the_shot_hits_after_its_flight()
    {
        var session = InWorld(220);                                       // 20 cells: out of melee reach (8), in range (30)

        Assert.Equal(Throw(220), session.Tick(0).Single());              // no walk: it keeps its distance
        Assert.Empty(session.Tick(0.89));                                 // the shot leaves at 0.896 s
        Assert.Empty(session.Tick(0.9));
        // 20 cells at 207 cells/s, less the shot's width: about 0.08 s of flight.
        Assert.Empty(session.Tick(0.95));
        var hit = session.Tick(1.0);

        byte angle = InstanceSkillsPoe2.HitAngle(-20, 0);
        // The stone's hit names the throw's first detached clone (kind 0x31, the throw's sequence, index 2), the action that
        // owns the client's own stone (InstanceSessionPoe2.MonsterProjectileHit).
        Assert.Equal([InstanceSkillsPoe2.ActionHit(Imp, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.MonsterShotHitFlags, angle,
                InstanceSessionPoe2.ActionSequence(1), InstanceSkillsPoe2.FirstDetachedClone),
            InstanceCombatPoe2.LifeUpdate(InstanceSessionPoe2.DefaultPlayerId, session.PlayerLife)], hit);
        Assert.True(session.PlayerLife < 58);
        Assert.Empty(session.Tick(1.31));                                 // the throw lasts 1.32 s
        Assert.Equal(Throw(220, n: 2), session.Tick(1.32).Single());
    }

    [Fact]
    public void A_shot_that_stuns_carries_the_light_stun_in_its_action_hit()
    {
        // Game_POE2_STUN: the damage is dealt first, then the shot's action hit goes out with the stun on it (flag 0x400 and
        // 500 ms), before the life update (InstanceSessionPoe2.Stun.cs).
        var imp = new Poe2Monster(SlingImp.Id, SlingImp.Row, 1, new MonsterObjectPoe2(220, 200, 20, MonsterObjectPoe2.BaseComponents),
            SlingImp, Level1, Poe2Monsters.AttackOf(SlingImp, Level1), Poe2Monsters.RangedOf(SlingImp, Level1));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 12, Skills: WarriorSkills),
            monsters: [imp], random: new Random(1)) { StunMessages = true };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        session.Tick(0);
        session.Tick(0.95);
        var hit = session.Tick(1.0);

        // 4 damage: 8 stun (physical, not melee) against 12 life: 67 %; the stun roll's first draw (seed 82) is 0.57.
        Assert.Equal(8, session.PlayerLife);
        Assert.True(session.PlayerStunned(1.0));
        byte angle = InstanceSkillsPoe2.HitAngle(-20, 0);
        var plain = InstanceSkillsPoe2.ActionHit(Imp, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.MonsterShotHitFlags, angle,
            InstanceSessionPoe2.ActionSequence(1), InstanceSkillsPoe2.FirstDetachedClone);
        Assert.Equal([StunPoe2.WithLightStun(plain, 500), InstanceCombatPoe2.LifeUpdate(InstanceSessionPoe2.DefaultPlayerId, 8)], hit);
    }

    [Fact]
    public void A_player_who_walks_off_the_line_is_missed()
    {
        var session = InWorld(220);
        session.Tick(0);

        var sent = new List<byte[]>(session.Handle(Convert.FromHexString("00630000BF4C000000"), 0.1));   // walk north
        for (double t = 0.2; t <= 1.3; t += 0.05) sent.AddRange(session.Tick(t));

        Assert.DoesNotContain(sent, IsPlayerLife);
        Assert.Equal(58, session.PlayerLife);
    }

    [Fact]
    public void In_melee_reach_it_swings_its_melee()
    {
        var session = InWorld(205);

        Assert.Equal(InstanceSkillsPoe2.ActionStarted(Imp, 205, 200, 200, 200, ActorSkillsPoe2.FirstSkillId,
            InstanceSessionPoe2.MonsterActionFlags, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.ActionSequence(1)),
            MonsterAiPoe2Tests.SwingAtPlayer(session.Tick(0)));
    }

    [Fact]
    public void Out_of_range_it_walks_only_into_its_range()
    {
        var session = InWorld(260);                                       // 60 cells

        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(Imp, -180, 0, 260, 200), session.Tick(0).Single());
        Assert.Equal((224, 200), session.MonsterCell(0, 10));             // 0.8 × 30 cells from the player
    }

    [Fact]
    public void With_a_wall_in_the_line_it_does_not_throw_and_a_shot_stops_at_a_wall()
    {
        // A wall at x = 210 from y = 190 to 210: the imp at (220, 200) has no line to the player.
        bool Walkable(int x, int y) => !(x == 210 && y >= 190 && y <= 210);
        var blocked = InWorld(220, walkable: Walkable);

        Assert.DoesNotContain(blocked.Tick(0), m => m.AsSpan().SequenceEqual(Throw(220)));

        // Thrown in the open, then the wall is the line's: the shot that left is stopped by it (no hit).
        bool wallUp = false;
        var session = InWorld(220, walkable: (x, y) => !wallUp || Walkable(x, y));
        Assert.Equal(Throw(220), session.Tick(0).Single());
        wallUp = true;
        var sent = new List<byte[]>();
        for (double t = 0.9; t <= 1.3; t += 0.05) sent.AddRange(session.Tick(t));
        Assert.DoesNotContain(sent, IsPlayerLife);
    }

    [Fact]
    public void The_throw_can_name_the_player_as_its_target()
    {
        var session = InWorld(220);
        InstanceSessionPoe2.RangedTargetsPlayer = true;
        try
        {
            Assert.Equal(InstanceSkillsPoe2.ActionStarted(Imp, 220, 200, 200, 200, ActorSkillsPoe2.FirstSkillId + 1,
                InstanceSessionPoe2.MonsterActionFlags, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.ActionSequence(1)),
                session.Tick(0).Single());
        }
        finally { InstanceSessionPoe2.RangedTargetsPlayer = false; }
    }
}
