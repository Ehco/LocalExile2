using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Fact]
    public void Rally_consumes_all_endurance_charges_even_when_life_is_full()
    {
        var s = Strike(0, new() { ["consume_endurance_charges_on_use_to_recover_%_maximum_life_per_charge"] = 10,
            ["skill_cannot_generate_endurance_charges"] = 1 });
        s.GainCharges(ChargeTypePoe2.Endurance, 3, 0);
        Swing(s);
        Assert.Equal(0, s.Charges(ChargeTypePoe2.Endurance, 2));
        Assert.Equal(1000, s.PlayerLife);
    }

    [Fact]
    public void Dauntless_requires_stationary_time_before_payment_and_caps_its_bonus()
    {
        var s = Strike(0, new() { ["skill_cannot_be_used_unless_stationary_for_X_ms"] = 1500,
            ["support_unmoving_damage_+%_final_per_250_ms_stationary"] = 3,
            ["support_unmoving_damage_multiplier_cap"] = 45 }, manaCost: 100);
        Assert.Empty(s.Handle(Use(), 1.49));
        Assert.Equal(1000, s.PlayerMana);
        Assert.Equal(118, Swing(s, 1.5));
        Assert.Equal(145, Swing(s, 6));
    }

    [Fact]
    public void Wind_blades_delay_is_refreshed_and_two_hits_release_only_once()
    {
        var s = Strike(0, new() { ["apply_x_wind_blade_stacks_on_hit"] = 1 }, wieldable: 3);
        Assert.Equal(100, Swing(s, firstHitOnly: true));
        Assert.Equal(100, Swing(s, 1, firstHitOnly: true));
        s.Tick(2.95);
        Assert.Equal(9800, s.MonsterLife(0));
        s.Tick(4);
        Assert.Equal(9760, s.MonsterLife(0));
        s.Tick(7);
        Assert.Equal(9760, s.MonsterLife(0));
    }

    [Fact]
    public void Daze_on_break_only_amplifies_later_stun_buildup()
    {
        var s = Strike(0, new() { ["support_apply_daze_on_armour_break"] = 1, ["support_daze_break_duration_ms"] = 8000 },
            armour: 30, breakAmount: 10, second: []);
        s.StunBar = false;
        Swing(s, firstHitOnly: true);
        double prior = s.MonsterStunShare(0);
        Swing(s, 1, firstHitOnly: true, slot: 1);
        Assert.Equal(prior * 1.25 * 1.5, s.MonsterStunShare(0) - prior, 6);
    }

    [Fact]
    public void Incision_builds_on_hits_without_bleeding_then_all_stacks_are_spent()
    {
        var s = Strike(0, new() { ["apply_X_incision_on_hit"] = 1, ["cannot_cause_bleeding"] = 1 }, second: []);
        s.AilmentRandom = new Fraction(.15);
        Swing(s, firstHitOnly: true);
        Swing(s, 1, firstHitOnly: true);
        Assert.True(Swing(s, 2, slot: 1) > 100);
        for (int n = 121; n < 360; n++) s.Tick(n / 30d); // let the first bleed finish
        Assert.Equal(100, Swing(s, 12, slot: 1));
    }

    [Fact]
    public void Overextend_increases_the_critical_bonus_not_base_damage()
    {
        var s = Strike(0, new() { ["critical_strike_chance_+%"] = 5000, ["daze_self_on_critical_hit_for_X_ms"] = 5000,
            ["support_overextend_critical_strike_multiplier_+%_final"] = 30 }, rules: true);
        Assert.Equal(230, Swing(s));
    }

    [Theory]
    [InlineData(1, 120)]
    [InlineData(3, 120)]
    [InlineData(4, 120)]
    [InlineData(5, 100)]
    [InlineData(8, 120)]
    [InlineData(9, 120)]
    public void Wind_requires_a_bladed_weapon_even_if_the_socket_is_compatible(int weapon, int expected)
    {
        var s = Strike(0, new() { ["apply_x_wind_blade_stacks_on_hit"] = 1 }, wieldable: weapon);
        Assert.Equal(expected, Swing(s, frames: 100));
    }

    [Theory]
    [InlineData(true, 54, 1)]
    [InlineData(false, 0, 0)]
    public void Slicing_kills_create_delayed_chunks_and_grant_one_frenzy_charge(bool slice, int splash, int frenzy)
    {
        var s = Strike(0, new() { ["support_%_chance_trigger_flesh_chunks_on_slice"] = 100,
            ["support_gain_X_frenzy_charges_on_dismembering_killing_blow"] = 1 }, wieldable: 3, life: 80,
            neighbours: 1, nativeFlags: slice ? ["killing_blows_will_slice_enemies"] : []);
        Assert.Equal(80, Swing(s, firstHitOnly: true));
        Assert.Equal(10000, s.MonsterLife(1));
        s.Tick(3);
        Assert.Equal(splash, 10000 - s.MonsterLife(1));
        Assert.Equal(frenzy, s.Charges(ChargeTypePoe2.Frenzy, 3));
        s.Tick(4);
        Assert.Equal(splash, 10000 - s.MonsterLife(1));
    }

    [Fact]
    public void Wind_dismemberment_owns_the_delayed_kill_and_its_rewards()
    {
        var s = Strike(0, new() { ["apply_x_wind_blade_stacks_on_hit"] = 1,
            ["support_gain_X_frenzy_charges_on_dismembering_killing_blow"] = 1,
            ["support_%_chance_trigger_flesh_chunks_on_slice"] = 100 }, life: 110, neighbours: 1, wieldable: 3);
        Assert.Equal(100, Swing(s));
        Assert.Equal(0, s.Charges(ChargeTypePoe2.Frenzy, 2));
        s.Tick(3);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Frenzy, 3));
        s.Tick(5);
        Assert.Equal(9946, s.MonsterLife(1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Spire_requires_an_exact_child_level_before_consuming_pin(bool loaded)
    {
        var s = Strike(0, PinStats(), life: 410, includeTriggers: loaded,
            second: new() { ["support_bone_spire_trigger_on_hit"] = 1, ["cannot_pin"] = 1 });
        Swing(s, firstHitOnly: true);
        Assert.True(s.Pinned(0, 1));
        int loss = Swing(s, 1, slot: 1);
        Assert.Equal(loaded ? 134 : 120, loss);
        Assert.Equal(!loaded, s.Pinned(0, 3));
    }

    [Fact]
    public void Concussive_runes_fire_once_on_entering_heavy_stun()
    {
        var s = Strike(0, new() { ["support_trigger_pummel_on_heavy_stun"] = 1 },
            life: 900, resistance: new() { ["stun_threshold_+%"] = -90 }, neighbours: 1);
        s.StunBar = false;
        Assert.Equal(230, Swing(s));
        Assert.Equal(9870, s.MonsterLife(1));
    }

    [Fact]
    public void Frozen_vortex_uses_overkill_and_expires_without_another_hit()
    {
        var s = TwoSpells(FreezingNova(), Nova("physical", 200), Support(4276,
            new() { ["trigger_frozen_vortex_on_shattering_enemy"] = 1 }), Target(life: 200), Target(209));
        s.StunBar = false;
        s.GroundEffectsEnabled = true;
        Cast(s);
        SecondCast(s, 1.1);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Contains(s.GroundEffectsNow, g => g.Type == "ChilledGround");
        int before = s.MonsterLife(1);
        for (int n = 60; n <= 180; n++) s.Tick(n / 30d);
        Assert.True(s.MonsterLife(1) < before);
        Assert.Empty(s.GroundEffectsNow);
    }

    [Fact]
    public void Freeze_blood_is_stored_for_a_different_skill_and_consumed_only_once()
    {
        var s = TwoSpells(FreezingNova(), Nova("physical"), Support(5892, new() { ["never_freeze"] = 1,
            ["hits_cannot_consume_corrupted_blood"] = 1, ["consume_freeze_on_hit_to_inflict_corrupted_blood_%_damage_dealt"] = 60 }),
            Target(life: 5000));
        s.StunBar = false;
        Cast(s);
        SecondCast(s, 1.1);
        Assert.False(s.IsMonsterFrozen(0, 2));
        SecondCast(s, 2.2);
        Assert.Equal(4700, s.MonsterLife(0));
        Cast(s, 3.3);
        Assert.Equal(4540, s.MonsterLife(0));
        Cast(s, 4.4);
        Assert.Equal(4440, s.MonsterLife(0));
    }

    [Fact]
    public void Knockback_moves_the_victim_without_pushing_a_pinned_target()
    {
        var extra = new Dictionary<string, int> { ["global_knockback"] = 1,
            ["generic_knockback_distance_limit"] = 30, ["support_arms_length_knockback_distance_+%_final"] = 40 };
        var free = Strike(0, extra);
        Swing(free, firstHitOnly: true);
        Assert.True(free.MonsterCell(0, 1).X > 201);
        var pinned = Strike(0, PinStats(), life: 410, second: extra);
        Swing(pinned, firstHitOnly: true);
        Swing(pinned, 1, slot: 1);
        Assert.Equal(201, pinned.MonsterCell(0, 3).X);
    }

    [Fact]
    public void Volatility_refreshes_its_fuse_and_grants_chaos_after_self_damage()
    {
        var s = Strike(0, new() { ["critical_strike_chance_+%"] = 5000, ["instability_on_critical_%_chance"] = 100 },
            rules: true, second: new() { ["global_cannot_crit"] = 1 });
        Swing(s, firstHitOnly: true);
        Swing(s, 1, firstHitOnly: true);
        s.Tick(4.99);
        Assert.Equal(1000, s.PlayerLife);
        s.Tick(6);
        Assert.Equal(800, s.PlayerLife);
        Assert.Equal(102, Swing(s, 7, slot: 1));
        Assert.Equal(100, Swing(s, 17, slot: 1));
    }

    [Fact]
    public void Knockback_stops_before_a_blocked_cell()
    {
        var s = Strike(0, new() { ["global_knockback"] = 1 }, terrain: (x, _) => x < 204);
        Swing(s, firstHitOnly: true);
        Assert.Equal(203, s.MonsterCell(0, 1).X);
    }

    [Fact]
    public void Stillness_is_lost_on_walking_then_rebuilt_from_the_stop()
    {
        var s = Strike(0, new() { ["skill_cannot_be_used_unless_stationary_for_X_ms"] = 1500 });
        s.Walk.Turn(-1, 0, 2);
        Assert.Empty(s.Handle(Use(), 2.1));
        s.Walk.Turn(0, 0, 2.2);
        Assert.Empty(s.Handle(Use(), 3.69));
        Assert.NotEmpty(s.Handle(Use(), 3.71));
    }

    [Theory]
    [InlineData(1, 120, 100)]
    [InlineData(2, 140, 100)]
    public void Barbs_arms_only_after_a_real_melee_retaliation(int multiplier, int first, int second)
    {
        var key = multiplier == 1 ? "deal_thorns_damage_on_hit_for_X_hits_after_thorns_trigger"
            : "deal_thorns_damage_twice_on_hit_for_X_hits_after_thorns_trigger";
        var s = Strike(0, new() { [key] = 1 }, incoming: 10, thorns: 20);
        double start = InstanceSessionPoe2.ArrivalSeconds;
        s.Tick(start);
        s.Tick(start + 1);
        Assert.Equal(9980, s.MonsterLife(0));
        Assert.Equal(first, Swing(s, start + 1.1, firstHitOnly: true));
        Assert.Equal(second, Swing(s, start + 2.1, firstHitOnly: true));
    }

    [Fact]
    public void A_successful_parry_prevents_damage_and_one_riposte_consumes_it()
    {
        var s = Strike(0, new() { ["consume_parry_debuff_on_hit_to_gain_X_frenzy_charges"] = 1,
            ["base_cannot_apply_parried"] = 1 }, incoming: 40, second: [], parry: true);
        double start = InstanceSessionPoe2.ArrivalSeconds;
        s.Tick(start);
        Assert.NotEmpty(s.Handle(Use(Id + 1), start + .85));
        s.Handle(Release, start + .86);
        s.Tick(start + 1);
        Assert.Equal(1000, s.PlayerLife);
        s.Tick(start + 1.7);
        Assert.Equal(150, Swing(s, start + 1.9, firstHitOnly: true));
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Frenzy, start + 2.5));
        Assert.Equal(100, Swing(s, start + 3.1, firstHitOnly: true));
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Frenzy, start + 4));
    }

    [Fact]
    public void Rally_heals_from_retained_charges_but_inhibitor_blocks_the_payment()
    {
        int Life(bool inhibit)
        {
            var stats = new Dictionary<string, int> { ["charge_skip_consume_chance_%"] = 100,
                ["consume_endurance_charges_on_use_to_recover_%_maximum_life_per_charge"] = 10 };
            if (inhibit) stats["cannot_consume_power_frenzy_endurance_charges"] = 1;
            var s = Strike(0, stats, incoming: 250);
            double start = InstanceSessionPoe2.ArrivalSeconds;
            s.Tick(start);
            s.Tick(start + 1);
            s.GainCharges(ChargeTypePoe2.Endurance, 2, start + 1);
            Swing(s, start + 1.1, firstHitOnly: true);
            Assert.Equal(2, s.Charges(ChargeTypePoe2.Endurance, start + 2));
            return s.PlayerLife;
        }
        Assert.Equal(200, Life(false) - Life(true));
    }

    [Fact]
    public void Evasion_increases_for_the_active_attack_then_returns_to_normal()
    {
        var s = Strike(0, new() { ["evasion_+%_while_performing_action_per_250_ms_attack_time"] = 25 });
        double before = s.PlayerEvasion(0);
        Assert.NotEmpty(s.Handle(Use(), 1));
        Assert.Equal(before * 1.75, s.PlayerEvasion(1.2), 6);
        Assert.Equal(before, s.PlayerEvasion(2));
    }

    [Fact]
    public void Recoup_over_eight_seconds_uses_the_hit_during_the_action_only()
    {
        var s = Strike(0, new() { ["damage_taken_%_recouped_as_life_while_performing_attack_per_250_ms_attack_time"] = 8 },
            incoming: 100, phys: 500, life: 400);
        double start = InstanceSessionPoe2.ArrivalSeconds;
        s.Tick(start);
        Assert.NotEmpty(s.Handle(Use(), start + .85));
        s.Handle(Release, start + .86);
        s.Tick(start + 1);
        Assert.Equal(900, s.PlayerLife);
        s.Tick(start + 2);
        Assert.Equal(0, s.MonsterLife(0));
        s.Tick(start + 5);
        Assert.Equal(912, s.PlayerLife);
        s.Tick(start + 10);
        Assert.Equal(924, s.PlayerLife);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void Dismemberment_respects_generation_limits_and_profusion(bool blocked, int expected)
    {
        var s = Strike(0, new() { ["support_gain_X_frenzy_charges_on_dismembering_killing_blow"] = 1,
            ["skill_cannot_generate_frenzy_charges"] = blocked ? 1 : 0,
            ["chance_to_gain_1_more_charge_%"] = 100 }, wieldable: 3, life: 80,
            nativeFlags: ["killing_blows_will_slice_enemies"]);
        Assert.Equal(80, Swing(s));
        Assert.Equal(expected, s.Charges(ChargeTypePoe2.Frenzy, 2));
    }

    [Theory]
    [InlineData(Poe2DamageType.Cold, 4786, "freeze", 2)]
    [InlineData(Poe2DamageType.Fire, 4787, "ignite", 4)]
    [InlineData(Poe2DamageType.Lightning, 4788, "shock", 4)]
    public void Protection_reduces_only_the_funded_ailment_duration(Poe2DamageType type, int row, string key, int seconds)
    {
        var zombie = AttackingZombie(550, 1000);
        var hit = new Poe2HitTypes.Hit("test", new Dictionary<Poe2DamageType, int> { [type] = 100 },
            new Dictionary<string, int> { ["ignite_chance_+%"] = 1000, ["shock_chance_+%"] = 1000 });
        var support = AuraSupport(row, $"support_{key}_protection_spirit_cost_{key}_duration_on_self_+%_final", -50, 20);
        foreach (int spirit in new[] { 49, 50 })
        {
            var s = Aura([support], spirit, attacker: zombie);
            s.HitTypes = new Poe2HitTypes([.. Enumerable.Range(1, 100).Select(_ => (40, 20))],
                new Dictionary<string, Poe2HitTypes.VarietyHits> { [zombie.VarietyId] = new(hit, null) });
            s.PlayerAilments = true;
            double start = InstanceSessionPoe2.ArrivalSeconds;
            s.Tick(start);
            s.Tick(start + 1);
            bool Active(double elapsed) => type switch
            {
                Poe2DamageType.Cold => s.PlayerFrozen(start + 1 + elapsed),
                Poe2DamageType.Fire => s.PlayerDots(start + 1 + elapsed).ContainsKey("ignite"),
                _ => s.PlayerShock(start + 1 + elapsed) > 0,
            };
            Assert.True(Active(.1));
            Assert.Equal(spirit < 50, Active(seconds * .75));
            Assert.False(Active(seconds + .1));
        }
    }

    [Theory]
    [InlineData(49, 20)]
    [InlineData(50, 28)]
    public void Thornskin_only_scales_an_equipped_retaliation_while_funded(int spirit, int damage)
    {
        var support = AuraSupport(4778, "support_thorns_spirit_cost_thorns_damage_+%", 40, 20);
        var s = Aura([support], spirit, attacker: AttackingZombie(10, 1000), thorns: 20);
        s.Tick(InstanceSessionPoe2.ArrivalSeconds);
        s.Tick(InstanceSessionPoe2.ArrivalSeconds + 1);
        Assert.Equal(damage, 1000 - s.MonsterLife(0));
    }

    [Theory]
    [InlineData(3, 2, 110)]
    [InlineData(3, 10, 100)]
    [InlineData(5, 2, 100)]
    public void Sharpened_blades_requires_a_slicing_weapon_and_expires(int weapon, int at, int expected)
    {
        var s = Strike(0, new() { ["sharpened_blades_gain_%_of_damage_as_physical_on_slicing"] = 10,
            ["sharpened_blades_duration_ms"] = 8000, ["sharpened_blades_max_stacks"] = 3 },
            wieldable: weapon, life: 80, neighbours: 1, nativeFlags: ["killing_blows_will_slice_enemies"]);
        Assert.Equal(80, Swing(s, firstHitOnly: true));
        s.Tick(at);
        var use = Convert.FromHexString("01A500" + Id.ToString("X8") + "0400FF08" + s.MonsterId(1).ToString("X8") + "000000CE000000C8");
        Assert.NotEmpty(s.Handle(use, at));
        s.Handle(Release, at + .01);
        for (int n = 1; n <= 60; n++) s.Tick(at + n / 30d);
        Assert.Equal(expected, 10000 - s.MonsterLife(1));
    }

    [Theory]
    [InlineData(false, 1.5)]
    [InlineData(true, 1)]
    public void Opening_move_requires_full_life_on_the_initial_hit(bool wounded, double more)
    {
        var s = Strike(0, new() { ["daze_on_hit_vs_enemies_at_full_life"] = 1 }, second: []);
        s.StunBar = false;
        if (wounded) Swing(s, firstHitOnly: true, slot: 1);
        double before = s.MonsterStunShare(0);
        Swing(s, 1, firstHitOnly: true);
        double prior = s.MonsterStunShare(0);
        Swing(s, 2, firstHitOnly: true, slot: 1);
        Assert.Equal((prior - before) * more, s.MonsterStunShare(0) - prior, 6);
    }
}
