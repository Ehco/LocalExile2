using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    static Dictionary<string, int> Forged(int gain, int skip = 0) => new()
    {
        ["gain_x_rage_on_melee_hit"] = gain,
        ["support_rageforged_consumes_X_rage_to_enrage_skill_use"] = 10,
        ["support_rageforged_enraged_damage_+%_final"] = 35,
        ["rage_skip_consume_chance_%"] = skip,
    };

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Forged_has_no_free_bonus_and_checks_balance_before_a_skip_roll(int skip)
    {
        var s = Strike(0, Forged(5, skip));
        Assert.Equal(100, Swing(s, 0, firstHitOnly: true));
        Assert.Equal(105, Swing(s, 1, firstHitOnly: true));
        Assert.Equal(skip == 100 ? 149 : 135, Swing(s, 2, firstHitOnly: true));
        Assert.Equal(skip == 100 ? 155 : 105, Swing(s, 3, firstHitOnly: true));
    }

    [Fact]
    public void A_paid_spell_needs_the_resource_before_receiving_its_enraged_multiplier()
    {
        var s = Session(Nova("physical"), [Support(4131, Forged(0))], monsters: [Target()]);
        Cast(s);
        Assert.Equal(100, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Rage_has_a_shared_half_second_gate_a_ceiling_and_a_pause_after_taking_damage()
    {
        var pool = new RagePool();
        pool.Hit(5, 0);
        pool.Hit(5, 0);
        pool.Hit(5, 0.499);
        Assert.Equal(5, pool.At(0.49));
        pool.Hit(5, 0.5);
        Assert.Equal(10, pool.At(0.5));
        pool.Hit(25, 1);
        Assert.Equal(30, pool.At(5));
        Assert.Equal(29, pool.At(5.2));
        pool.Damaged(6);
        Assert.Equal(25, pool.At(10));
        Assert.Equal(24, pool.At(10.2));
        Assert.Equal(0, pool.At(20));
    }

    [Fact]
    public void Rage_spend_does_not_reset_decay_or_roll_when_below_cost()
    {
        var pool = new RagePool();
        pool.Hit(12, 0);
        Assert.True(pool.Spend(10, 30, 4, chance => false));
        Assert.Equal(1, pool.At(4.2));
        Assert.False(pool.Spend(10, 100, 4.2, _ => throw new Exception()));
        Assert.Equal(0, pool.At(4.4));
    }

    [Fact]
    public void Reprieve_slows_nearby_enemies_for_one_second_only_once_per_ten_seconds()
    {
        var support = Support(5739, new() { ["skill_triggers_reprieve_on_skill_use"] = 1 });
        var s = Session(Spell(), [support], monsters: [Target(), Target(290)]);
        _ = s.SkillUsesLeft(Id, 0);
        Assert.Equal(1, s.MonsterActionSpeed(0, 0));
        Cast(s);
        Assert.Equal(.6, s.MonsterActionSpeed(0, .9), 7);
        Assert.Equal(1, s.MonsterActionSpeed(1, .9));
        Assert.Equal(1, s.MonsterActionSpeed(0, 1));
        Cast(s, 3);
        Assert.Equal(1, s.MonsterActionSpeed(0, 3.1));
        Cast(s, 10);
        Assert.Equal(.6, s.MonsterActionSpeed(0, 10.1), 7);
        var refused = Session(Spell(), [support], mana: 1, monsters: [Target()]);
        refused.Handle(Use(), 0);
        Assert.Equal(1, refused.MonsterActionSpeed(0, .1));
    }

    [Theory]
    [InlineData(25)]
    [InlineData(30)]
    public void Ice_bite_boosts_only_later_uses_and_never_stacks_per_victim(int percent)
    {
        var support = Support(4313, new()
        {
            ["support_ice_bite_buff_grant_%_added_cold_attack_damage"] = percent,
            ["support_ice_bite_base_buff_duration"] = 6000,
        });
        var s = Session(Nova("cold", 600), [support], monsters: [Target(204, 900), Target(205, 900), Target()]);
        s.StunBar = true;
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, 1));
        Assert.Equal(9400, s.MonsterLife(2));
        Cast(s, 2);
        Assert.Equal(8800 - 6 * percent, s.MonsterLife(2));
        int hp = s.MonsterLife(2);
        Cast(s, 8);
        Assert.Equal(600, hp - s.MonsterLife(2));
    }

    [Fact]
    public void Corrosion_breaks_armour_for_the_poison_it_actually_applies()
    {
        var s = Strike(0, new() { ["base_chance_to_poison_on_hit_%"] = 100,
            ["armour_break_for_%_of_poison_damage_over_poison_duration"] = 30 }, armour: 100);
        Swing(s, firstHitOnly: true);
        Assert.Equal(20, s.MonsterSpellDot(0), 6);
        Assert.Equal(Poe2Build.Is101 ? 28 : 64, s.EffectiveMonsterArmour(0, 1), 6);
        var denied = Strike(0, new() { ["armour_break_for_%_of_poison_damage_over_poison_duration"] = 30 }, armour: 100);
        Swing(denied, firstHitOnly: true);
        Assert.Equal(100, denied.EffectiveMonsterArmour(0, 1));
    }

    [Fact]
    public void Living_lightning_uses_actual_lightning_and_ends_after_three_beams()
    {
        var stats = new Dictionary<string,int> { ["supported_skill_triggers_living_lightning_on_dealing_lightning_damage"] = 1 };
        var s = Strike(0, stats, nativeFire: 20);
        Swing(s, frames: 70);
        Assert.Equal(9880, s.MonsterLife(0));
        stats["non_skill_base_all_damage_%_to_gain_as_lightning"] = 20;
        stats["never_shock"] = 1;
        var with = Strike(0, stats, neighbours: 4);
        Swing(with, frames: 75);
        // Three beams of up to four distinct targets. The next beam starts at the end
        // of the previous chain, so the original victim is not hit by every beam.
        Assert.Equal(9870, with.MonsterLife(0));
        int total = Enumerable.Range(0, 5).Sum(i => 10000 - with.MonsterLife(i));
        Assert.Equal(120 + 3 * 4 * 10, total);
        Assert.All(Enumerable.Range(1, 4), i => Assert.InRange(10000 - with.MonsterLife(i), 10, 30));
        with.Tick(12);
        Assert.Equal(0, with.LivingCount);
        Assert.Equal(total, Enumerable.Range(0, 5).Sum(i => 10000 - with.MonsterLife(i)));
    }

    [Fact]
    public void Living_lightning_spell_cannot_trigger_itself_or_jump_across_the_map()
    {
        var trigger = Support(4916, new() { ["supported_skill_triggers_living_lightning_on_dealing_lightning_damage"] = 1,
            ["never_shock"] = 1 });
        var s = Session(Nova("lightning"), [trigger], monsters: [Target(), Target(420)]);
        Cast(s);
        s.Tick(2);
        Assert.InRange(10000 - s.MonsterLife(0), 103, 106);
        int life = s.MonsterLife(0);
        s.Tick(30);
        Assert.Equal(life, s.MonsterLife(0));
        Assert.Equal(10000, s.MonsterLife(1));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 115)]
    public void Fiery_death_requires_an_ignite_and_deals_a_single_nearby_hit(int chance, int damage)
    {
        var trigger = Support(4274, new() { ["chance_to_trigger_fiery_death_on_ignited_enemy_death_%"] = chance,
            ["base_chance_to_ignite_%"] = 100 });
        var s = Session(Nova("fire"), [trigger], monsters: [Target(life: 150), Target(207), Target(300)]);
        Cast(s);
        int hp = s.MonsterLife(1);
        Cast(s, 1);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(10000, s.MonsterLife(2));
        // One hit of 100 plus the common intervening burn and any explosion.
        Assert.InRange(hp - s.MonsterLife(1), damage + 18, damage + 22);
    }

    static InstanceSessionPoe2 TwoSpells(Poe2Gems.Gem first, Poe2Gems.Gem second, Poe2Gems.Gem boost, params Poe2Monster[] targets)
        => TwoSpells(first, second, boost, targets, false);

    static InstanceSessionPoe2 TwoSpells(Poe2Gems.Gem first, Poe2Gems.Gem second, Poe2Gems.Gem boost, Poe2Monster[] targets, bool supportFirst)
    {
        second = second with
        {
            Row = first.Row + 1, Id = second.Id + "B", Hash = second.Hash + 1,
            Effect = second.Effect with { Row = 101, Id = "TestSecondNova", Hash = second.Effect.Hash + 1 },
            Levels = [second.Levels[0] with { EffectsPerLevelRow = 7001, StatSetRows = [8001] }]
        };
        var table = new Poe2Gems([first, second, boost], []) { Triggers = SyntheticTriggers() };
        int[] saved = [Poe2Gems.Encode(first.Row, 1, 0), Poe2Gems.Encode(second.Row, 1, 1),
            Poe2Gems.EncodeSupport(boost.Row, 1, supportFirst ? (byte)0 : (byte)1, 0)];
        var witch = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(200, 200, Life: 500, Mana: 1000, ClassRow: 1,
            Skills: [.. witch, .. InstanceGemsPoe2.Skills(table, saved, InstanceGemsPoe2.HandOf(witch))]);
        var s = new InstanceSessionPoe2(player, random: new Random(1), gems: saved, gemTable: table, monsters: targets);
        s.Handle(Ready, 0);
        s.StunBar = true;
        return s;
    }

    static void SecondCast(InstanceSessionPoe2 s, double now)
    {
        Assert.NotEmpty(s.Handle(Use(Id + 1), now));
        s.Handle(Release, now + .01);
        for (int i = 1; i <= 25; i++) s.Tick(now + i / 30.0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Biting_frost_requires_a_freeze_and_spends_it_once(bool leaveChill)
    {
        var sup = Support(4266, new() { ["support_active_skill_consume_enemy_freeze_to_gain_damage_+%_final"] = 40,
            ["support_active_skill_consume_enemy_freeze_to_apply_chill"] = leaveChill ? 1 : 0, ["never_freeze"] = 1 });
        var s = TwoSpells(Nova("cold", 400), Nova("physical"), sup, Target(life: 810), Target(208));
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, .9));
        SecondCast(s, 1);
        Assert.Equal(270, s.MonsterLife(0));
        Assert.Equal(9500, s.MonsterLife(1));
        Assert.False(s.IsMonsterFrozen(0, 1.9));
        SecondCast(s, 2);
        Assert.Equal(170, s.MonsterLife(0));
    }

    [Fact]
    public void Frost_nexus_only_creates_friendly_ground_after_a_freeze()
    {
        var sup = Support(4254, new() { ["chilling_ice_freezing_area_base_radius"] = 30,
            ["chilling_ice_create_chilled_ground_on_freeze_base_duration_ms"] = 8000 });
        var s = Session(Nova("cold", 600), [sup], monsters: [Target(life: 1100), Target(208)]);
        s.StunBar = true;
        s.GroundEffectsEnabled = true;
        Cast(s);
        var ground = Assert.Single(s.GroundEffectsNow, g => g.Centre.X == 206);
        Assert.Equal("ChilledGround", ground.Type);
        Assert.False(ground.Hostile);
        Assert.InRange(ground.Ends, 8, 9);
        s.Tick(10);
        Assert.Empty(s.GroundEffectsNow);
    }

    [Fact]
    public void Maim_is_movement_only_and_expires()
    {
        var s = Strike(0, new() { ["maim_on_hit_%"] = 100 });
        Swing(s, firstHitOnly: true);
        Assert.Equal(.7, s.WalkSlowFactor(0, 1), 6);
        Assert.Equal(1, s.MonsterActionSpeed(0, 1));
        Assert.Equal(1, s.WalkSlowFactor(0, 5));
    }

    [Theory]
    [InlineData(4916, 5)]
    [InlineData(4917, 8)]
    public void Living_bolts_respect_the_tier_limit_and_do_not_retrigger(int row, int expected)
    {
        var support = Support(row, new() { ["supported_skill_triggers_living_lightning_on_dealing_lightning_damage"] = 1 });
        var s = Session(Nova("lightning"), [support], monsters: [.. Enumerable.Range(0, 10).Select(i => Target(201 + i))]);
        s.Handle(Use(), 0);
        s.Handle(Release, .01);
        int peak = 0;
        for (int n = 1; n <= 120; n++)
        {
            s.Tick(n / 60d);
            peak = Math.Max(peak, s.LivingCount);
        }
        Assert.Equal(expected, peak);
        Assert.Equal(0, s.LivingCount);
    }

    [Fact]
    public void Innervate_affects_the_next_unlinked_spell_then_expires()
    {
        var support = Support(4220, new() { ["base_chance_to_shock_%"] = 100,
            ["support_innervate_buff_grant_%_added_lightning_attack_damage"] = 25,
            ["support_innervate_buff_base_duration_ms"] = 5000 });
        var s = TwoSpells(Nova("physical"), Nova("lightning"), support, Target());
        SecondCast(s, 0);
        Assert.Equal(9900, s.MonsterLife(0));
        var factor = s.MonsterShockFactor(0, 1.5);
        Assert.True(factor > 1);
        Cast(s, 1);
        int hp = s.MonsterLife(0);
        Assert.Equal((int)Math.Round(125 * factor), 9900 - hp);
        Cast(s, 8);
        Assert.Equal(100, hp - s.MonsterLife(0));
    }

    [Fact]
    public void A_rare_monster_allows_two_uses_of_freeze()
    {
        var support = Support(4265, new() { ["support_active_skill_consume_enemy_freeze_to_gain_damage_+%_final"] = 40, ["never_freeze"] = 1 });
        var rare = Target(life: 1600) with { Rolled = new(MonsterRarity.Rare, [], [], new Dictionary<string, int>()) };
        var s = TwoSpells(Nova("cold", 900), Nova("physical"), support, rare);
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, .9));
        SecondCast(s, 1);
        Assert.Equal(560, s.MonsterLife(0));
        Assert.True(s.IsMonsterFrozen(0, 1.9));
        SecondCast(s, 2);
        Assert.Equal(420, s.MonsterLife(0));
        Assert.False(s.IsMonsterFrozen(0, 2.9));
    }

    [Fact]
    public void Last_ignite_tick_still_counts_for_fiery_death()
    {
        int Remaining(int chance)
        {
            var trigger = Support(4274, new() { ["chance_to_trigger_fiery_death_on_ignited_enemy_death_%"] = chance,
                ["base_chance_to_ignite_%"] = 100 });
            var s = Session(Nova("fire", 1000, new() { ["active_skill_ignite_duration_+%_final"] = -99 }),
                [trigger], monsters: [Target(life: 1001), Target(207)]);
            Cast(s);
            s.Tick(2);
            Assert.Equal(0, s.MonsterLife(0));
            return s.MonsterLife(1);
        }
        Assert.Equal(100, Remaining(0) - Remaining(100));
    }

    [Fact]
    public void Frozen_fragments_are_delayed_and_do_not_hit_a_distant_enemy()
    {
        var boost = Support(9904, new() { ["trigger_ballistic_ice_chunks_on_killing_frozen_enemy"] = 1 });
        var s = TwoSpells(Nova("cold", 400), Nova("physical", 500), boost, Target(life: 810), Target(208), Target(300));
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, .9));
        SecondCast(s, 1);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(9100, s.MonsterLife(1));
        s.Tick(4);
        Assert.Equal(9019, s.MonsterLife(1));
        Assert.Equal(10000, s.MonsterLife(2));
    }

    [Theory]
    [InlineData(true, 125)]
    [InlineData(false, 100)]
    public void Thrill_requires_a_successful_charged_cull(bool shock, int nextDamage)
    {
        var boost = Support(5139, new() { ["culling_strike"] = 1,
            ["support_thrill_of_the_kill_buff_grant_%_added_lightning_damage"] = 25,
            ["support_thrill_of_the_kill_buff_base_duration_ms"] = 8000 });
        var s = TwoSpells(Nova("physical"), Nova("physical"), boost, Target(life: 135), Target(212));
        if (shock)
        {
            s.GroundEffectsEnabled = true;
            s.LayGround(new("ShockedGround", 0, (206, 200), 2, 2, false), 0);
            for (int n = 1; n <= 15; n++) s.Tick(n / 30.0);
            Assert.True(s.MonsterShockFactor(0, .5) > 1);
        }
        SecondCast(s, .6);
        Assert.Equal(0, s.MonsterLife(0));
        int hp = s.MonsterLife(1);
        Cast(s, 2);
        Assert.Equal(nextDamage, hp - s.MonsterLife(1));
    }
}
