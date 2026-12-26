using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Theory]
    [InlineData(3, 10, 2, 106)]
    [InlineData(4, 2, 3, 108)]
    public void Culmination_counts_other_strikes_up_to_cap_and_spends_once(int more, int cap, int hits, int expected)
    {
        var s = Strike(0, new()
        {
            ["skill_maximum_number_of_combo_stacks"] = cap,
            ["support_culmination_damage_+%_final_per_combo_stack"] = more,
        }, second: []);
        Assert.Equal(100, Swing(s, 0));
        for (int i = 1; i <= hits; i++) Assert.Equal(100, Swing(s, 2 * i, slot: 1));
        Assert.Equal(expected, Swing(s, 2 * hits + 2));
        Assert.Equal(100, Swing(s, 2 * hits + 4));
        Swing(s, 2 * hits + 6, slot: 1);
        Assert.Equal(100, Swing(s, 2 * hits + 14));
    }

    [Fact]
    public void Blazing_critical_buffs_later_attacks_including_another_slot_then_expires()
    {
        var s = Strike(0, new()
        {
            ["critical_strike_chance_+%"] = 5000,
            ["support_blazing_crits_base_duration_ms"] = 5000,
            ["support_blazing_crits_gain_%_fire_damage_with_attacks_on_critical_hit"] = 15,
            ["never_ignite"] = 1
        }, rules: true, second: new() { ["never_ignite"] = 1, ["global_cannot_crit"] = 1 });
        Assert.Equal(200, Swing(s, 0, firstHitOnly: true));
        Assert.True(s.LastAttackCritical);
        Assert.Equal(115, Swing(s, 2, firstHitOnly: true, slot: 1));
        Assert.Equal(100, Swing(s, 8, firstHitOnly: true, slot: 1));
    }

    [Fact]
    public void Shifting_casting_counts_distinct_previous_spells_and_refreshes_the_window()
    {
        List<double> times = [];
        var s = Session(Spell(), [Support(4301, new()
        {
            ["support_cast_speed_+%_per_num_unique_spells_cast_in_last_8_seconds"] = 10,
            ["base_cast_speed_+%"] = 15
        })], observed: c => times.Add(c.Seconds));
        foreach (double now in new double[] { 0, 2, 9, 17 })
        {
            Assert.NotEmpty(s.Handle(Use(), now));
            s.Handle(Release, now + .01);
        }
        Assert.Equal(4, times.Count);
        Assert.Equal(.5 / 1.15, times[0], 6);
        Assert.Equal(.5 / 1.25, times[1], 6);
        Assert.Equal(times[1], times[2], 6);
        Assert.Equal(times[0], times[3], 6);
    }

    [Fact]
    public void Hit_and_run_blocks_reuse_without_spending_mana_until_real_movement()
    {
        var s = Strike(0, new() { ["skill_unusable_until_moved_X_distance"] = 10 }, manaCost: 10);
        Assert.Equal(100, Swing(s));
        int before = s.PlayerMana; // Recovery can run during the first swing.
        Assert.Empty(s.Handle(Use(), 2.1));
        Assert.Equal(before, s.PlayerMana);
        s.Walk.Place(205, 200, 2.2);
        Assert.Empty(s.Handle(Use(), 2.3));
        s.Walk.Turn(1, 0, 2.4);
        Assert.NotEmpty(s.Handle(Use(), 3.5));
        Assert.Equal(before - 10, s.PlayerMana);
    }

    [Theory]
    [InlineData(0, 0, 0, 3)]
    [InlineData(100, 0, 3, 3)]
    [InlineData(0, 100, 0, 6)]
    [InlineData(100, 100, 3, 6)]
    public void Charge_savings_and_effect_are_independent(int keep, int twice, int left, int effective)
    {
        var support = Support(4188, new()
        {
            ["charge_skip_consume_chance_%"] = keep,
            ["chance_%_to_double_effect_of_removing_charges"] = twice
        });
        var s = Session(Nova(extra: new() { ["consume_frenzy_charges_on_use"] = 1 }), [support]);
        s.GainCharges(ChargeTypePoe2.Frenzy, 3, 0);
        Cast(s, 1);
        Assert.Equal(left, s.Charges(ChargeTypePoe2.Frenzy, 2));
        Assert.Equal(effective, s.ConsumedCharges(ChargeTypePoe2.Frenzy));
        Cast(s, 20);
        Assert.Equal(0, s.ConsumedCharges(ChargeTypePoe2.Frenzy));
    }

    [Theory]
    [InlineData(29, 2)]
    [InlineData(30, 1)]
    public void Profusion_only_rolls_on_an_earned_charge(int roll, int count)
    {
        var s = Strike(0, new()
        {
            ["surpassing_chance_x%_to_gain_endurance_charge_per_monster_power_on_heavy_stun"] = 100,
            ["chance_to_gain_1_more_charge_%"] = 30,
        }, life: 300, resistance: new() { ["stun_threshold_+%"] = -90 });
        s.ChargeRandom = new FixedRoll(roll);
        s.StunBar = false;
        Swing(s);
        Assert.Equal(count, s.Charges(ChargeTypePoe2.Endurance, 2));
        s.GainCharges(ChargeTypePoe2.Power, 1, 2);
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Power, 2));
    }

    [Fact]
    public void Profusion_random_charge_is_an_independent_single_bonus()
    {
        var s = Strike(0, new()
        {
            ["surpassing_chance_x%_to_gain_endurance_charge_per_monster_power_on_heavy_stun"] = 100,
            ["chance_to_gain_1_more_random_charge_%"] = 100
        }, life: 300, resistance: new() { ["stun_threshold_+%"] = -90 });
        s.ChargeRandom = new FixedRoll((int)ChargeTypePoe2.Power);
        s.StunBar = false;
        Swing(s);
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Endurance, 2));
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Power, 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Prolonged_electrocution_extends_control_and_jolts_once_per_full_second(bool rules)
    {
        var support = Support(5795, new()
        {
            ["base_lightning_damage_can_electrocute"] = 1, ["never_shock"] = 1,
            ["targets_electrocuted_by_you_gain_1_jolt_per_second"] = 1,
            ["active_skill_electrocute_duration_+%_final"] = 25,
            ["jolt_lightning_damage_taken_+%_per_stack"] = 5
        });
        var s = Session(Nova("lightning", 600), [support], monsters: [Target(life: 1000)]);
        s.CombatRules = rules;
        Cast(s);
        Assert.True(s.MonsterElectrocuted(0, 1));
        Assert.Equal(1, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Lightning, 1), 6);
        Assert.Equal(1.1, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Lightning, 3), 6);
        Assert.Equal(1, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 3), 6);
        Assert.True(s.MonsterElectrocuted(0, 6));
        Assert.False(s.MonsterElectrocuted(0, 7.2));
        Assert.Equal(1, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Lightning, 7.2), 6);
    }

    [Fact]
    public void Stormfire_adds_lightning_to_burning_only_while_shocked()
    {
        int Burn(int extra, bool shock)
        {
            var stats = new Dictionary<string, int>
            {
                ["non_skill_base_all_damage_%_to_gain_as_lightning"] = 100,
                ["base_chance_to_ignite_%"] = 100,
                ["base_chance_to_shock_%"] = 100,
                ["support_stormfire_targets_shocked_by_this_take_%_of_damage_from_ignite_as_lightning_damage"] = extra,
            };
            if (!shock) stats["never_shock"] = 1;
            var s = Session(Nova("fire", 500), [Support(4279, stats)], monsters: [Target(life: 10000)]);
            Cast(s);
            Assert.Equal(shock, s.MonsterShockFactor(0, 1) > 1);
            Assert.True(s.MonsterSpellDot(0) > 0);
            int life = s.MonsterLife(0);
            for (int n = 26; n <= 55; n++) s.Tick(n / 30d);
            return life - s.MonsterLife(0);
        }
        Assert.Equal(Burn(0, false), Burn(25, false));
        int before = Burn(0, true);
        Assert.True(before > 0);
        Assert.InRange(Burn(25, true), before * 1.25 - 2, before * 1.25 + 2);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(-30, 70)]
    public void Short_fuse_penalty_is_not_a_condition_on_the_target(int percent, int expected)
    {
        var gem = SpellsPoe2Tests.SpellGem("FrostBombPlayer", ["Spell", "Area", "Cold", "Orb", "Cooldown"], 800,
            [new("FrostBombPlayer", ["is_area_damage"], new()
            {
                ["active_skill_base_area_of_effect_radius"] = 24, ["base_skill_detonation_time"] = 4000
            }, new() { ["spell_minimum_base_cold_damage"] = 100, ["spell_maximum_base_cold_damage"] = 100 })]);
        var s = Session(gem, [Support(4827, new()
        {
            ["support_fast_forward_detonation_time_+%_final"] = -80,
            ["support_short_fuse_damage_+%_final"] = percent,
        })], monsters: [Target()]);
        Cast(s);
        Assert.Equal(10000, s.MonsterLife(0));
        s.Tick(2);
        Assert.Equal(expected, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Ground_supports_extend_a_surface_and_expand_its_contact_without_enlarging_the_hit()
    {
        var gem = Nova("cold", extra: new() { ["base_skill_effect_duration"] = 8000 });
        var s = Session(gem, [Support(4726, new() { ["ground_effect_duration_+%"] = 50 }),
            Support(4851, new() { ["support_ground_effect_radius_+%_final_per_second"] = 10,
                ["support_ground_effect_radius_+%_final_per_second_max"] = 50 })], monsters: [Target(235), Target(248)]);
        s.GroundEffectsEnabled = true;
        Cast(s);
        var start = Assert.Single(s.GroundEffectsNow);
        Assert.InRange(start.Ends, 12, 13);
        Assert.Equal(0, s.MonsterChillSlow(0, 1));
        for (int n = 26; n <= 300; n++) s.Tick(n / 30d);
        var grown = Assert.Single(s.GroundEffectsNow);
        Assert.Equal(1.5 * (InstanceSessionPoe2.AreaCells(28) + InstanceSessionPoe2.SpellSlack), grown.RadiusCells, 5);
        Assert.True(s.MonsterChillSlow(0, 10) > 0);
        Assert.Equal(0, s.MonsterChillSlow(1, 10));
        Assert.Equal(10000, s.MonsterLife(0));
        s.Tick(14);
        Assert.Empty(s.GroundEffectsNow);
    }

    private sealed class ChargeSequence(params int[] rolls) : Random
    {
        private int _next;
        public override int Next(int maxValue) => rolls[_next++];
    }

    [Fact]
    public void Perpetual_charge_rolls_for_each_available_charge_without_refreshing_it()
    {
        var s = Session(Nova(extra: new() { ["consume_frenzy_charges_on_use"] = 1 }),
            [Support(4188, new() { ["charge_skip_consume_chance_%"] = 25 })]);
        s.GainCharges(ChargeTypePoe2.Frenzy, 3, 0);
        s.ChargeRandom = new ChargeSequence(24, 25, 0);
        Cast(s, 3);
        Assert.Equal(2, s.Charges(ChargeTypePoe2.Frenzy, 4));
        Assert.Equal(3, s.ConsumedCharges(ChargeTypePoe2.Frenzy));
        Assert.Equal(0, s.Charges(ChargeTypePoe2.Frenzy, SkillChargesPoe2.BaseSeconds + .1));
    }

    [Fact]
    public void A_noncritical_strike_cannot_grant_blazing_fire()
    {
        var s = Strike(0, new()
        {
            ["global_cannot_crit"] = 1,
            ["support_blazing_crits_base_duration_ms"] = 5000,
            ["support_blazing_crits_gain_%_fire_damage_with_attacks_on_critical_hit"] = 15
        }, rules: true);
        Assert.Equal(100, Swing(s, 0));
        Assert.False(s.LastAttackCritical);
        Assert.Equal(100, Swing(s, 2));
    }
}
