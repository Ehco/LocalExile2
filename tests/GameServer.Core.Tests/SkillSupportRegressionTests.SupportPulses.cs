using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{

    [Theory]
    [InlineData(true, 250)]
    [InlineData(false, 0)]
    public void Mana_flare_uses_the_mana_at_critical_contact_and_hits_nearby_enemies(bool critical, int fire)
    {
        var s = Strike(0, new() { ["support_trigger_mana_flare_on_crit"] = 1 }, rules: true, neighbours: 1);
        s.CombatRandom = new Fraction(critical ? 0 : .95);
        Swing(s, firstHitOnly: true);
        s.Tick(1);
        Assert.Equal(fire, 10000 - s.MonsterLife(1));
        Assert.InRange(s.PlayerMana, 1000 - fire, 1000 - fire + 50);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 225)]
    public void Mana_burst_checks_full_mana_before_payment_then_uses_the_remaining_pool(int cost, int fire)
    {
        var s = Strike(0, new() { ["support_trigger_mana_flare_on_cast_if_on_full_mana_and_mana_cost"] = 1 },
            manaCost: cost, neighbours: 1);
        Swing(s, firstHitOnly: true);
        Assert.Equal(fire, 10000 - s.MonsterLife(1));
        Swing(s, 1.5, firstHitOnly: true);
        Assert.Equal(fire, 10000 - s.MonsterLife(1));
    }

    [Theory]
    [InlineData(true, 50)]
    [InlineData(false, 0)]
    public void Bone_shrapnel_reads_maximum_life_only_on_a_pinned_killing_hit(bool pin, int splash)
    {
        var s = Strike(0, pin ? PinStats() : [], life: 200, neighbours: 1, second: new()
            { ["trigger_bone_shrapnel_explosion_on_killing_pinned_enemy"] = 1, ["cannot_pin"] = 1 });
        Swing(s, firstHitOnly: true);
        Assert.Equal(pin, s.Pinned(0, 1));
        Assert.Equal(10000, s.MonsterLife(1));
        Swing(s, 1, slot: 1);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(splash, 10000 - s.MonsterLife(1));
    }

    [Fact]
    public void Blood_nova_pays_once_then_waits_four_seconds()
    {
        var s = Strike(0, new() { ["support_trigger_blood_nova_on_attack_hit"] = 1 }, neighbours: 1);
        Swing(s, firstHitOnly: true);
        s.Tick(.9);
        Assert.Equal(750, s.PlayerLife);
        Assert.Equal(9750, s.MonsterLife(1));
        Swing(s, 1, firstHitOnly: true);
        Assert.Equal(750, s.PlayerLife);
        Swing(s, 5, firstHitOnly: true);
        s.Tick(6);
        Assert.Equal(563, s.PlayerLife);
        Assert.Equal(9563, s.MonsterLife(1));
    }

    [Theory]
    [InlineData(1, 130)]
    [InlineData(2, 160)]
    public void Fist_of_war_is_a_single_boost_on_the_paid_slam(int scale, int boosted)
    {
        var s = Strike(0, new() { ["support_ancestral_slam_big_hit_max_count"] = 1, ["ancestral_slam_interval_duration"] = 4000,
            ["double_ancestral_boost_effect"] = scale - 1 }, slam: true);
        Assert.Equal(boosted, Swing(s, firstHitOnly: true));
        Assert.Equal(100, Swing(s, 2, firstHitOnly: true));
        Assert.Equal(boosted, Swing(s, 4, firstHitOnly: true));
    }

    [Fact]
    public void Zenith_applies_mana_efficiency_before_spending()
    {
        var s = Strike(0, new() { ["base_mana_cost_efficiency_+%"] = 25 }, manaCost: 100);
        s.Handle(Use(), 0);
        Assert.Equal(920, s.PlayerMana);
    }

    [Fact]
    public void Client_fields_require_the_build_key_and_reach_the_granted_skill()
    {
        const string stat = "terrain_arrow_attachment_chance_reduction_+%";
        var gem = Nova();
        var support = Support(4163, new() { [stat] = 75 });
        Assert.Contains(stat, SupportsPoe2.Modifiers(gem, [(support, 1)]).Unapplied);
        gem = gem with { RecordKeys = new Dictionary<string, int> { [stat] = 9839 } };
        var table = new Poe2Gems([gem, support], []);
        int[] saved = [Poe2Gems.Encode(gem.Row, 1, 0), Poe2Gems.EncodeSupport(support.Row, 1, 0, 0)];
        var skills = InstanceGemsPoe2.Skills(table, saved, InstanceGemsPoe2.HandOf(Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch))));
        Assert.Contains((9839u, 75), Assert.Single(skills).SkillStats!);
    }

    [Theory]
    [InlineData(true, 300)]
    [InlineData(false, 100)]
    public void Ancestral_call_echoes_twice_for_one_payment_and_obeys_its_interval(bool active, int first)
    {
        var s = Strike(0, new() { ["ancestral_call_spirit_strike_interval_ms"] = 3000,
            ["support_ancestral_call_strike_is_ancestral_boosted"] = active ? 1 : 0 }, manaCost: 100);
        Assert.Equal(first, Swing(s));
        Assert.Equal(980, s.PlayerMana); // One 100-mana payment followed by one second of regeneration.
        Assert.Equal(100, Swing(s, 1.1));
        Assert.Equal(first, Swing(s, 3.1));
    }

    [Fact]
    public void Ancestral_aid_does_not_pay_or_attack_without_blocks()
    {
        var s = Strike(0, new() { ["ancestral_aid_required_count_of_recent_blocks"] = 3,
            ["strikes_are_ancestrally_boosted"] = 1 }, manaCost: 100);
        s.Handle(Use(), 0);
        s.Tick(1);
        Assert.Equal(1000, s.PlayerMana);
        Assert.Equal(10000, s.MonsterLife(0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 60)]
    public void Static_shocks_delays_six_pulses_and_does_not_retrigger(int chance, int total)
    {
        var s = Session(Nova("lightning"), [Support(4844, new() { ["base_chance_to_shock_%"] = 100,
            ["grounding_shocks_chance_%_to_create_orb_on_shocking_enemy"] = chance })], monsters: [Target(224), Target(236)]);
        Cast(s);
        Assert.True(s.MonsterShockFactor(0, 1) > 1);
        Assert.Equal(10000, s.MonsterLife(1));
        for (int tick = 26; tick <= 240; tick++) s.Tick(tick / 30d);
        Assert.Equal(10000 - total, s.MonsterLife(1));
    }

    private sealed class InitialShocks(int count) : Random(1)
    {
        private int _left = count;
        public override double NextDouble() => _left-- > 0 ? 0 : .999;
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void Rift_consumes_existing_shock_only_at_threshold_and_hits_five_times(int count, bool created)
    {
        var s = Session(Nova("lightning"), [Support(4922, new() { ["base_chance_to_shock_%"] = 40,
            ["try_consuming_shock_or_electrocute_to_trigger_shocking_rift_in_radius_on_hit"] = 40,
            ["consume_shock_or_electrocute_of_X_enemies_to_trigger_shocking_rift"] = 3 })],
            monsters: [.. Enumerable.Range(0, count).Select(n => Target(204 + n))], dice: new InitialShocks(count));
        Cast(s);
        Assert.True(s.MonsterShockFactor(0, 1) > 1);
        Cast(s, 1.2);
        Assert.Equal(!created, s.MonsterShockFactor(0, 2.05) > 1);
        int before = s.MonsterLife(0);
        for (int tick = 62; tick <= 180; tick++) s.Tick(tick / 30d);
        Assert.Equal(created ? 70 : 0, before - s.MonsterLife(0));
        Assert.Equal(1, s.WalkSlowFactor(0, 6));
    }

    [Fact]
    public void Medved_gains_maximum_rage_share_on_hit_then_loses_life_for_existing_rage_on_use()
    {
        var s = Strike(0, new() { ["support_medveds_felling_gain_x%_of_maximum_rage_on_melee_hit"] = 20,
            ["support_medveds_felling_lose_x%_of_life_per_5_rage_on_skill_use"] = 1 });
        Swing(s);
        Assert.Equal(6, s.RageAt(1));
        Assert.Equal(1000, s.PlayerLife);
        Swing(s, 1.1);
        Assert.Equal(990, s.PlayerLife);
    }

    [Theory]
    [InlineData(.01, 300)]
    [InlineData(.80, 100)]
    public void Bifurcate_caps_crit_before_the_two_rolls_and_applies_the_bonus_twice(double roll, int damage)
    {
        var s = Strike(0, new() { ["attacks_roll_crits_twice"] = 1,
            ["maximum_critical_strike_chance_is_%_from_support_garukhans_resolve"] = 50,
            ["critical_strike_chance_+%"] = 3000 }, rules: true);
        s.CombatRandom = new Fraction(roll);
        Assert.Equal(50, s.PlayerAttackCriticalChance(Id, 0));
        Assert.Equal(damage, Swing(s));
    }

    [Fact]
    public void Atziri_uses_current_pools_once_after_payment()
    {
        var s = Session(Nova(), [Support(4951, new() { ["lose_%_of_life_es_and_mana_when_skill_is_used"] = 25 })],
            shield: 80, monsters: [Target(), Target(208)]);
        s.Handle(Use(), 0);
        Assert.Equal(150, s.PlayerLife);
        Assert.Equal(60, s.PlayerEnergyShield);
        Assert.InRange(s.PlayerMana, 290, 300);
    }

    [Fact]
    public void Extraction_sacrifices_life_once_for_a_whole_nova()
    {
        var s = Session(Nova(), [Support(4655, new() { ["sacrifice_%_life_on_skill_use"] = 10,
            ["non_skill_base_all_damage_%_to_gain_as_chaos"] = 35 })], monsters: [Target(), Target(208)]);
        Cast(s);
        Assert.Equal(180, s.PlayerLife);
        Assert.Equal(9865, s.MonsterLife(0));
        Assert.Equal(9865, s.MonsterLife(1));
    }

    [Theory]
    [InlineData(49, 100)]
    [InlineData(50, 110)]
    public void Declaration_only_intimidates_on_funded_entry_and_expires_while_still_inside(int spirit, int first)
    {
        var support = AuraSupport(4967, "support_mothers_declaration_intimidate_enemies_when_they_enter_your_presence_base_duration_ms", 4000, 20);
        var s = Aura([support], spirit, kill: true, attacker: Target());
        Cast(s);
        Assert.Equal(first, 10000 - s.MonsterLife(0));
        s.Tick(4.1);
        Cast(s, 4.2);
        Assert.Equal(first + 100, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Quill_burst_needs_a_retaliation_and_its_splash_does_not_rearm_it()
    {
        var key = "trigger_spiked_gauntlets_for_X_hits_after_thorns_trigger";
        var inert = Strike(0, new() { [key] = 1 }, neighbours: 1, thorns: 20);
        Assert.Equal(100, Swing(inert));
        var s = Strike(0, new() { [key] = 1 }, neighbours: 1, incoming: 10, thorns: 20);
        double at = InstanceSessionPoe2.ArrivalSeconds;
        s.Tick(at);
        s.Tick(at + 1);
        Assert.Equal(120, Swing(s, at + 1.1, firstHitOnly: true));
        Assert.Equal(9980, s.MonsterLife(1));
        Assert.Equal(100, Swing(s, at + 2.1, firstHitOnly: true));
        Assert.Equal(9980, s.MonsterLife(1));
    }

    [Theory]
    [InlineData(true, 100, 2)]
    [InlineData(false, 100, 1)]
    [InlineData(true, 0, 1)]
    public void Tear_repeats_a_killing_skills_charge_only_against_bleeding_enemies(bool bleed, int chance, int charges)
    {
        var s = Strike(0, bleed ? new() { ["base_chance_to_inflict_bleeding_%"] = 100 } : [],
            life: 180, second: new() { ["on_kill_effect_occur_twice_chance_%_vs_bleeding_enemies"] = chance,
                ["skill_grant_X_power_charges_against_normal_and_magic_monsters"] = 1 });
        Swing(s, firstHitOnly: true);
        Assert.Equal(0, s.Charges(ChargeTypePoe2.Power, .9));
        Swing(s, 1, slot: 1);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(charges, s.Charges(ChargeTypePoe2.Power, 2));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(100, 1)]
    public void Bifurcate_checks_combo_before_payment_and_spends_it_once(int additional, int strikes)
    {
        var s = Strike(0, new() { ["attacks_roll_crits_twice"] = 1,
            ["support_combo_finisher_required_number_of_combo_stacks"] = 2 },
            manaCost: 100, second: new() { ["additional_combo_gain_chance_%"] = additional });
        Assert.Empty(s.Handle(Use(), 0));
        Assert.Equal(1000, s.PlayerMana);
        for (int k = 1; k <= strikes; k++)
            Assert.Equal(100, Swing(s, 2 * k, slot: 1));
        Assert.Equal(100, Swing(s, 6));
        Assert.Empty(s.Handle(Use(), 8));
        Assert.Equal(100, Swing(s, 10, slot: 1));
        Assert.Empty(s.Handle(Use(), 17));
    }

    [Fact]
    public void Pin_overload_and_movement_have_distinct_build_keys_and_a_single_combined_penalty()
    {
        const string mark = "active_skill_show_overload_range";
        var gem = Nova("physical") with { RecordKeys = new Dictionary<string, int>
        {
            ["virtual_pinned_art_variation"] = 18381, [mark] = 18096,
            ["virtual_movement_speed_penalty_+%_final_while_performing_action"] = 18278,
        }};
        var one = Support(4189, new() { ["support_pin_physical_damage_can_pin"] = 1,
            ["support_pin_spell_pinned_art_variation"] = 1, ["active_skill_can_overload"] = 1, [mark] = 1,
            ["support_mobility_movement_speed_penalty_+%_final_while_performing_action"] = -25 });
        var two = Support(4824, new() { ["support_deliberation_movement_speed_penalty_+%_final_while_performing_action"] = 30 });
        var m = SupportsPoe2.Modifiers(gem, [(one, 1), (two, 1)]);
        Assert.Empty(m.Unapplied);
        Assert.Equal([(18381u, 1), (18096u, 1), (18278u, -3)], m.SupportRecord!);
        var invalid = gem with { RecordKeys = new Dictionary<string, int> { [mark] = 65536 } };
        var missing = SupportsPoe2.Modifiers(invalid, [(one, 1), (two, 1)]);
        Assert.Null(missing.SupportRecord);
        Assert.Equal(4, missing.Unapplied.Count);
    }

    [Fact]
    public void Flame_pillar_consumes_a_real_ignite_and_explodes_only_after_the_delay()
    {
        var s = Strike(100, new() { ["base_chance_to_ignite_%"] = 100 }, neighbours: 1, second: new()
        {
            ["never_ignite"] = 1, ["flame_pillar_support_maximum_pillars_per_skill_use"] = 10,
            ["pillar_of_flame_consume_ignite_to_create_X_pillars"] = 1,
        });
        Swing(s);
        Assert.True(s.MonsterSpellDot(0) > 0);
        int afterFirst = s.MonsterLife(1);
        Swing(s, 1, slot: 1, frames: 20);
        int afterSecond = s.MonsterLife(1);
        Assert.Equal(0, s.MonsterSpellDot(0));
        s.Tick(2.4);
        int early = s.MonsterLife(1);
        s.Tick(3.5);
        Assert.True(afterFirst == 10000 && afterSecond == afterFirst && early == afterFirst && s.MonsterLife(1) < early,
            $"First {afterFirst}, second {afterSecond}, before delay {early}, late {s.MonsterLife(1)}");
        Assert.Equal(0, s.MonsterSpellDot(1));
    }

    [Theory]
    [InlineData(true, 150)]
    [InlineData(false, 0)]
    public void Thunder_is_bound_to_the_electrocution_and_uses_the_victims_max_life(bool enabled, int damage)
    {
        var support = Support(4181, new()
        {
            ["base_lightning_damage_can_electrocute"] = 1, ["never_shock"] = 1,
            ["support_electrocute_lineage_triggers_explosion"] = enabled ? 1 : 0,
        });
        var s = Session(Nova("lightning", 600), [support], monsters: [Target(224, life: 1000), Target(236)]);
        Cast(s);
        Assert.True(s.MonsterElectrocuted(0, 1));
        Cast(s, 1.2);
        Assert.Equal(0, s.MonsterLife(0));
        s.Tick(3.0);
        Assert.Equal(10000 - damage, s.MonsterLife(1));
    }
}
