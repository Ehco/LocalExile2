using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2's hit and defence rules (wave 104): <see cref="Poe2CombatRules"/> and the session behind
/// Game_POE2_COMBAT_RULES.</summary>
public class CombatRulesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));

    [Theory]
    [InlineData(1, 0)]
    [InlineData(15, 0)]
    [InlineData(16, -10)]     // Act 2
    [InlineData(32, -10)]
    [InlineData(33, -20)]     // Act 3
    [InlineData(45, -30)]     // Act 4
    [InlineData(54, -40)]
    [InlineData(60, -50)]
    [InlineData(65, -60)]     // maps
    [InlineData(100, -60)]
    public void The_resistance_penalty_follows_ResistancePenaltyPerAreaLevel(int level, int penalty) =>
        Assert.Equal(penalty, Poe2CombatRules.ResistancePenalty(level));

    [Fact]
    public void Armour_reduces_a_hit_by_armour_over_armour_plus_ten_times_the_damage()
    {
        Assert.Equal(0.5, Poe2CombatRules.ArmourReduction(1000, 100), 6);
        Assert.Equal(1000 / 1500.0, Poe2CombatRules.ArmourReduction(1000, 50), 6);
        Assert.Equal(0.9, Poe2CombatRules.ArmourReduction(1_000_000, 1), 6);           // the player's 90 % cap
        Assert.Equal(0.75, Poe2CombatRules.ArmourReduction(1_000_000, 1, Poe2CombatRules.MonsterMaxPhysicalReduction), 6);
        Assert.Equal(0, Poe2CombatRules.ArmourReduction(0, 100));
    }

    [Fact]
    public void The_hit_chance_is_PoE2s_and_never_under_five_percent()
    {
        Assert.Equal(100, Poe2CombatRules.HitChance(100, 0));
        Assert.Equal(31, Poe2CombatRules.HitChance(100, 1000));                 // 1.25 × 100 / (100 + 300) = 31.25 %
        Assert.Equal(63, Poe2CombatRules.HitChance(1000, 3333));                // 1250 / 1999.9 = 62.5 %
        Assert.Equal(5, Poe2CombatRules.HitChance(1, 1_000_000));
        Assert.Equal(5, Poe2CombatRules.HitChance(0, 0));
    }

    [Fact]
    public void Accuracy_falls_off_from_20_to_90_units()
    {
        Assert.Equal(1000, Poe2CombatRules.AccuracyAtDistance(1000, 10));
        Assert.Equal(1000, Poe2CombatRules.AccuracyAtDistance(1000, 20));
        Assert.Equal(550, Poe2CombatRules.AccuracyAtDistance(1000, 55));        // half way: −45 %
        Assert.Equal(100, Poe2CombatRules.AccuracyAtDistance(1000, 90));
        Assert.Equal(100, Poe2CombatRules.AccuracyAtDistance(1000, 500));
    }

    [Fact]
    public void A_players_accuracy_is_six_a_level_and_eight_a_dexterity()
    {
        Assert.Equal(6 * 10 + 8 * 20, Poe2CombatRules.PlayerAccuracy(10, 20, 0, 0));
        Assert.Equal((6 + 8 * 15 + 50) * 1.5, Poe2CombatRules.PlayerAccuracy(1, 15, 50, 50));
    }

    [Fact]
    public void Resistances_cap_at_their_maximum_and_floor_at_minus_200()
    {
        Assert.Equal(75, Poe2CombatRules.CappedResistance(120));
        Assert.Equal(80, Poe2CombatRules.CappedResistance(120, 80));
        Assert.Equal(90, Poe2CombatRules.CappedResistance(120, 95));            // never above 90
        Assert.Equal(-200, Poe2CombatRules.CappedResistance(-500));
        Assert.Equal(0.25, Poe2CombatRules.ResistFactor(75), 6);
        Assert.Equal(1.6, Poe2CombatRules.ResistFactor(-60), 6);
    }

    [Fact]
    public void Penetration_takes_a_positive_resistance_down_to_zero_only()
    {
        Assert.Equal(30, Poe2CombatRules.Penetrated(50, 20));
        Assert.Equal(0, Poe2CombatRules.Penetrated(30, 40));
        Assert.Equal(-20, Poe2CombatRules.Penetrated(-20, 10));
        Assert.Equal(40, Poe2CombatRules.Penetrated(40, 0));
    }

    [Fact]
    public void Crits_and_block_use_the_data()
    {
        Assert.Equal(5, Poe2CombatRules.CriticalChance(Poe2CombatRules.UnarmedCriticalChance, 0, 0), 6);
        Assert.Equal(10, Poe2CombatRules.CriticalChance(500, 0, 100), 6);
        Assert.Equal(100, Poe2CombatRules.CriticalChance(5000, 0, 1000), 6);
        Assert.Equal(2.0, Poe2CombatRules.CriticalMultiplier(Poe2CombatRules.PlayerCriticalBonus), 6);
        Assert.Equal(1.3, Poe2CombatRules.CriticalMultiplier(Poe2CombatRules.MonsterCriticalBonus), 6);
        Assert.Equal(26, Poe2CombatRules.BlockChance(20, 30, 0));
        Assert.Equal(50, Poe2CombatRules.BlockChance(40, 100, 0));              // the 50 % maximum
        Assert.Equal(55, Poe2CombatRules.BlockChance(40, 100, 5));
        Assert.Equal(0, Poe2CombatRules.BlockChance(0, 100, 0));
    }

    [Fact]
    public void Recovery_constants_come_from_the_character_and_GameConstants()
    {
        Assert.Equal(4, InstanceSessionPoe2.EnergyShieldRechargeDelay);         // BaseShieldRegenCooldownTimeMs (was 2)
        Assert.Equal(0.125, InstanceSessionPoe2.EnergyShieldRechargePerSecond, 6);
        Assert.Equal(0.04, InstanceSessionPoe2.ManaRegenPerSecond, 6);
        Assert.Equal(2, Poe2CombatRules.RechargeDelay(100), 6);                 // 100 % faster start
        Assert.Equal(40000, Poe2CombatRules.LeechDamage(99999));
    }

    [Fact]
    public void Ailment_chances_and_chill_use_the_GameConstants_multipliers()
    {
        Assert.Equal(25, Poe2CombatRules.ShockChance(100, 100), 6);
        Assert.Equal(5, Poe2CombatRules.IgniteChance(25, 100), 6);
        Assert.Equal(100, Poe2CombatRules.IgniteChance(1000, 100), 6);
        Assert.Equal(10, Poe2CombatRules.ChillEffect(10, 100), 6);
        Assert.Equal(50, Poe2CombatRules.ChillEffect(80, 100), 6);
    }

    // The player at (200, 200), a zombie at (205, 200) swinging every 2 s for `damage` with `stats`'s accuracy.
    static InstanceSessionPoe2 Defending(Poe2Monsters.LevelStats stats, int damage = 1, Poe2Areas.Area? area = null)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(damage, damage, 2000, 7, 21391, 26777);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, stats, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: [zombie], random: new Random(1), area: area) { CombatRules = true };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void Off_by_default()
    {
        Assert.False(new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 0, GridY: 0, Life: 10)).CombatRules);
    }

    [Fact]
    public void A_monsters_hits_are_evaded_at_the_hit_chance_by_entropy()
    {
        // Accuracy 1 against the player's base evasion 7: 1.25 / (1 + 2.1) = 40 % of the swings land.
        var session = Defending(new Poe2Monsters.LevelStats(2, 20, 10, 10, Accuracy: 1, Evasion: 0, Armour: 0));
        for (double t = 0; t <= 39.99; t += 0.05) session.Tick(t);
        int landed = 58 - session.PlayerLife;
        Assert.Equal(7, session.PlayerEvasion(0), 6);
        // Twenty swings: the entropy lands 8 of them (±1 for the counter's random start), never more or fewer.
        Assert.InRange(landed, 7, 9);
    }

    [Fact]
    public void Without_evasion_to_beat_every_hit_lands()
    {
        var session = Defending(new Poe2Monsters.LevelStats(2, 20, 10, 10, Accuracy: 1000, Evasion: 0, Armour: 0));
        for (double t = 0; t <= 20.01; t += 0.05) session.Tick(t);
        Assert.Equal(58 - 10, session.PlayerLife);   // ten swings of 1
    }

    [Fact]
    public void The_player_resists_with_the_areas_penalty()
    {
        var act3 = new Poe2Areas.Area("G3_1", 1, 40, []);
        var session = Defending(new Poe2Monsters.LevelStats(40, 20, 10, 10, 0, 0, 0), area: act3);

        Assert.Equal(-20, session.PlayerResistance(Poe2DamageType.Fire, 0));
        Assert.Equal(-20, session.PlayerResistance(Poe2DamageType.Lightning, 0));
        Assert.Equal(0, session.PlayerResistance(Poe2DamageType.Chaos, 0));     // the penalty is elemental only
        Assert.Equal(0, session.PlayerResistance(Poe2DamageType.Physical, 0));
    }

    // Punch (0x102) on object 0x1001 at its cell (InstanceCombatPoe2Tests).
    static readonly byte[] PunchZombie = Convert.FromHexString("01A500000001020400FF08000010010000" + "00D2" + "000000C8");

    static InstanceSessionPoe2 Attacking(Poe2Monsters.LevelStats? stats, bool rules = true)
    {
        var zombie = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(210, 200, 20, MonsterObjectPoe2.BaseComponents), LevelStats: stats);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: [zombie], random: new Random(1)) { CombatRules = rules };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    [Fact]
    public void A_punch_at_a_monster_it_cannot_hit_misses_and_lands_nothing()
    {
        var session = Attacking(new Poe2Monsters.LevelStats(2, 20, 10, 10, 0, Evasion: 1_000_000, Armour: 0));

        session.Handle(PunchZombie, 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        var sent = session.Tick(0.55);

        Assert.True(session.LastAttackMissed);
        Assert.DoesNotContain(sent, m => m[0] == 0x01 && m[1] == 0xcd);        // no action hit
        Assert.Equal(20, session.MonsterLife(0));
    }

    [Fact]
    public void The_players_attack_crit_chance_and_bonus_are_the_weapons_and_the_characters()
    {
        var session = Attacking(null);
        Assert.Equal(5, session.PlayerAttackCriticalChance(0x102, 0), 6);       // unarmed 5 %
        Assert.Equal(100, session.PlayerAttackCriticalBonus(0));
        // Level 1 Warrior: 6 + 8 × its dexterity.
        Assert.Equal(6 + 8 * session.Sheet.Dexterity, session.PlayerAccuracy(0), 6);
    }

    [Fact]
    public void A_monsters_armour_takes_its_share_of_the_punch()
    {
        // Armour 1000 against a punch of 2–8: armour / (armour + 10 × damage) is capped at the monster's 75 %.
        var with = Attacking(new Poe2Monsters.LevelStats(2, 20, 10, 10, 0, 0, Armour: 1000));
        var without = Attacking(new Poe2Monsters.LevelStats(2, 20, 10, 10, 0, 0, 0));
        foreach (var s in new[] { with, without })
        {
            s.Handle(PunchZombie, 0);
            s.Handle(InstanceCombatPoe2Tests.Release, 0);
            s.Tick(0.55);
        }
        int dealtWith = 20 - with.MonsterLife(0), dealtWithout = 20 - without.MonsterLife(0);
        Assert.True(dealtWithout > 0);
        Assert.Equal(Math.Max(1, (int)Math.Round(dealtWithout * 0.25, MidpointRounding.AwayFromZero)), dealtWith);
    }
}
