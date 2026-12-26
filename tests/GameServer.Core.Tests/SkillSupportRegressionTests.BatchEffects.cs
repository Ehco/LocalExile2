using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Fact]
    public void Demolisher_only_stacks_on_a_new_full_break_and_stops_at_twenty()
    {
        var s = Strike(0, new() { ["support_demolisher_physical_damage_taken_+%_on_fully_armour_breaking_up_to_20%"] = 5 },
            armour: 9, breakAmount: 3);
        for (int n = 0; n <= 5; n++)
        {
            Assert.Equal(100 + Math.Min(20, n * 5), Swing(s, 18 * n));
            Assert.Equal(125 + Math.Min(20, (n + 1) * 5), Swing(s, 18 * n + 2.1));
        }
    }

    [Fact]
    public void Undermine_spends_an_existing_maim_once_and_cannot_supply_its_own()
    {
        var s = Strike(0, new() { ["maim_on_hit_%"] = 100 }, armour: 100,
            second: new() { ["consume_maim_on_hit_to_break_%_armour"] = 35, ["cannot_inflict_maim"] = 1, ["maim_on_hit_%"] = 100 });
        Swing(s);
        Swing(s, 2.1, slot: 1);
        Assert.Equal(65, s.EffectiveMonsterArmour(0, 4.1));
        Swing(s, 4.2, slot: 1);
        Assert.Equal(65, s.EffectiveMonsterArmour(0, 6.2));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(40, 140)]
    [InlineData(-30, 70)]
    public void Inversion_applies_to_elemental_hits_only(int resistance, int damage)
    {
        var s = Strike(100, new() { ["empowered_skills_treat_enemy_resistances_as_negated_on_elemental_damage_hit_%_chance"] = 100 },
            resistance: new() { ["base_fire_damage_resistance_%"] = resistance });
        Assert.Equal(damage, Swing(s, firstHitOnly: true));
    }

    [Fact]
    public void Tumult_spends_one_charge_for_one_attack()
    {
        var s = Strike(0, new() { ["skill_consume_frenzy_charge_to_armour_break_for_%_of_physical_damage"] = 50 },
            armour: 500, rarity: 2);
        s.GainCharges(ChargeTypePoe2.Frenzy, 1, 0);
        Swing(s);
        Assert.Equal(0, s.Charges(ChargeTypePoe2.Frenzy, 2));
        Assert.Equal(450, s.EffectiveMonsterArmour(0, 2));
        Swing(s, 2.1);
        Assert.Equal(450, s.EffectiveMonsterArmour(0, 4.1));
    }

    [Fact]
    public void Stoicism_caps_and_rigwald_only_uses_the_active_weapon_set()
    {
        var s = Strike(0, new() { ["skill_using_no_fear"] = 1, ["support_no_fear_damage_+%_final_per_second_up_to_30%"] = 5 },
            second: new() { ["support_rigwald_damage_+%_final_in_weapon_set_one"] = -15, ["support_rigwald_damage_+%_final_in_weapon_set_two"] = 30 });
        Assert.Equal(100, Swing(s));
        Assert.Equal(115, Swing(s, 3));
        Assert.Equal(130, Swing(s, 10));
        Assert.Equal(85, Swing(s, 13, slot: 1));
    }

    [Fact]
    public void Pinpoint_reduces_the_bonus_and_leaves_the_base_hit_intact()
    {
        var s = Strike(0, new() { ["critical_strike_chance_+%"] = 5000, ["support_pinpoint_critical_strike_multiplier_+%_final"] = -30 }, rules: true);
        Assert.Equal(170, Swing(s));
    }

    private sealed class Fraction(double value) : Random
    {
        public override double NextDouble() => value;
    }

    [Theory]
    [InlineData(0, false, 100)]
    [InlineData(500, false, 100)]
    [InlineData(500, true, 170)]
    public void Spell_critical_uses_the_payload_and_a_paid_power_charge(int basis, bool charged, int damage)
    {
        var gem = Nova("physical");
        var level = gem.Levels[0];
        var combat = level.Combat!;
        var part = combat.Sets![0] with { SpellCrit = basis };
        gem = gem with { Levels = [level with { Combat = combat with { Sets = [part] } }] };
        var s = Session(gem, [Support(4661, new() { ["skill_consume_power_charge_to_gain_critical_strike_chance_+%_final"] = 40,
            ["support_pinpoint_critical_strike_multiplier_+%_final"] = -30 })], monsters: [Target(life: 2000)]);
        s.CombatRules = true;
        s.CombatRandom = new Fraction(.06);
        if (charged) s.GainCharges(ChargeTypePoe2.Power, 1, 0);
        Cast(s);
        Assert.Equal(0, s.Charges(ChargeTypePoe2.Power, .9));
        Assert.Equal(damage, 2000 - s.MonsterLife(0));
    }

    [Theory]
    [InlineData(0, 0, 0.5)]
    [InlineData(1, 0, 0.357142857)]
    [InlineData(1, 1, 0.5)]
    public void Ferocity_changes_cast_time_only_with_an_eligible_charge(int charges, int blocked, double seconds)
    {
        double observed = 0;
        var stats = new Dictionary<string, int> { ["skill_consume_frenzy_charge_to_gain_skill_speed_+%_final"] = 40 };
        if (blocked != 0) stats["cannot_consume_power_frenzy_endurance_charges"] = 1;
        var s = Session(Spell(), [Support(4666, stats)], observed: c => observed = c.Seconds);
        if (charges > 0) s.GainCharges(ChargeTypePoe2.Frenzy, charges, 0);
        Cast(s);
        Assert.Equal(seconds, observed, 6);
        Assert.Equal(blocked, s.Charges(ChargeTypePoe2.Frenzy, 1));
    }

    [Fact]
    public void A_new_heavy_stun_can_fully_break_armour()
    {
        var s = Strike(0, new() { ["fully_break_enemies_armour_on_heavy_stun"] = 1 },
            life: 300, armour: 900, resistance: new() { ["stun_threshold_+%"] = -90 });
        s.StunBar = false;
        Swing(s);
        Assert.True(s.MonsterHeavyStunned(0, 1));
        Assert.True(s.FullyBroken(0, 2));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1, 115)]
    public void Blindside_checks_the_victim_and_does_not_blind_by_itself(int blind, int bonus)
    {
        var s = Strike(0, new() { ["blind_on_hit_vs_enemies_on_full_life"] = blind },
            rules: true, second: new() { ["cannot_inflict_blind"] = 1,
                ["support_unseen_critical_strike_chance_+%_final_vs_blinded_enemies"] = 15,
                ["support_unseen_critical_damage_multiplier_+%_final_vs_blinded_enemies"] = 15 });
        s.CombatRandom = new Fraction(.055);
        Swing(s, firstHitOnly: true);
        Assert.Equal(blind == 1 ? 100 + bonus : 100, Swing(s, 1, slot: 1));
    }

    [Fact]
    public void Leverage_works_during_the_disable_and_stops_when_it_ends()
    {
        var s = Strike(0, new(), rules: true, life: 800, resistance: new() { ["stun_threshold_+%"] = -95 },
            second: new() { ["critical_strike_chance_+%_vs_immobilised_enemies"] = 50 });
        s.CombatRandom = new Fraction(.06);
        s.StunBar = false;
        Assert.Equal(100, Swing(s, firstHitOnly: true));
        Assert.True(s.MonsterHeavyStunned(0, 1));
        Assert.Equal(200, Swing(s, 1, slot: 1));
        Assert.Equal(100, Swing(s, 10, slot: 1));
    }

    [Fact]
    public void Avowed_critical_caps_both_bonuses_and_resets_after_a_critical()
    {
        var s = Strike(0, new() { ["supported_by_inevitable_criticals"] = 1,
            ["support_inevitable_criticals_critical_strike_chance_+%_per_second"] = 40,
            ["support_inevitable_criticals_critical_strike_chance_+%_cap"] = 200,
            ["support_inevitable_criticals_critical_strike_multiplier_+%_final_per_second"] = -10,
            ["support_inevitable_criticals_critical_strike_multiplier_+%_final_cap"] = -50 }, rules: true);
        s.CombatRandom = new Fraction(.16);
        Assert.Equal(100, Swing(s, 10));
        s.CombatRandom = new Fraction(.12);
        Assert.Equal(150, Swing(s, 13));
        Assert.Equal(100, Swing(s, 16));
    }

    [Fact]
    public void Rage_critical_spends_rage_only_on_a_landed_critical()
    {
        var s = Strike(0, new() { ["gain_x_rage_on_melee_hit"] = 30 }, rules: true,
            second: new() { ["critical_strike_chance_+%_per_5_rage"] = 20, ["lose_%_of_maximum_rage_on_dealing_critical_strike"] = 100 });
        s.CombatRandom = new Fraction(.10);
        Swing(s);
        Assert.Equal(30, s.RageAt(2));
        Assert.Equal(260, Swing(s, 2.1, slot: 1));
        Assert.Equal(0, s.RageAt(4.1));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(100, 30)]
    public void Only_real_spending_arms_the_next_rage_refund(int skip, int expected)
    {
        var s = Strike(0, new() { ["gain_x_rage_on_melee_hit"] = 30 }, second: new()
        {
            ["support_rageforged_consumes_X_rage_to_enrage_skill_use"] = 30,
            ["support_rageforged_enraged_damage_+%_final"] = 20, ["rage_skip_consume_chance_%"] = skip,
            ["support_relentless_rage_spending_X_rage_grants_rage_on_next_skill_use"] = 30,
            ["support_relentless_rage_gain_X_rage_on_skill_use_if_enough_was_spent"] = 10
        });
        Swing(s, firstHitOnly: true);
        Swing(s, 1, firstHitOnly: true, slot: 1);
        Assert.Equal(skip == 0 ? 0 : 30, s.RageAt(2));
        Swing(s, 2, firstHitOnly: true, slot: 1);
        Assert.Equal(expected, s.RageAt(3));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(50, 50)]
    public void Elemental_mana_leech_replaces_only_the_physical_mana_basis(int fire, int recovered)
    {
        int Remaining(bool leech)
        {
            var s = Strike(fire, new() { ["mana_leech_from_elemental_instead"] = 1,
                ["base_mana_leech_from_physical_attack_damage_permyriad"] = leech ? 10000 : 0 }, manaCost: 200);
            Swing(s, firstHitOnly: true);
            return s.PlayerMana;
        }
        Assert.Equal(recovered, Remaining(true) - Remaining(false));
    }

    [Fact]
    public void Ruthless_stun_counts_paid_uses_and_restarts_the_cycle()
    {
        var s = Strike(0, new() { ["support_ruthless_big_hit_max_count"] = 5, ["support_ruthless_big_hit_stun_damage_+%_final"] = 500 },
            life: 1000);
        s.StunBar = false;
        for (int n = 0; n < 6; n++)
        {
            Swing(s, n * 5, firstHitOnly: true);
            Assert.Equal(n == 4, s.MonsterHeavyStunned(0, n * 5 + 1));
        }
    }

    [Fact]
    public void First_blood_increases_an_existing_chance_only_at_full_life()
    {
        int Loss(int chance, bool wounded)
        {
            var s = Strike(0, new() { ["base_chance_to_inflict_bleeding_%"] = chance, ["bleed_chance_+%_vs_full_life_enemy"] = 100 }, second: []);
            s.AilmentRandom = new Fraction(.75);
            if (wounded) Swing(s, slot: 1);
            return Swing(s, 2.1);
        }
        Assert.Equal(100, Loss(0, false));
        Assert.Equal(100, Loss(50, true));
        Assert.True(Loss(50, false) > 100);
    }

    [Theory]
    [InlineData(24, 0, 200)]
    [InlineData(25, 0, 100)]
    [InlineData(40, 15, 200)]
    public void Slam_rolls_one_delayed_aftershock_with_attack_time_scaling(int roll, int perQuarter, int expected)
    {
        var s = Strike(0, new() { ["slam_aftershock_chance_%"] = 25,
            ["chance_to_aftershock_+%_per_250_ms_attack_time"] = perQuarter }, slam: true);
        s.ChargeRandom = new FixedRoll(roll);
        Assert.Equal(100, Swing(s, firstHitOnly: true));
        for (int n = 30; n <= 90; n++) s.Tick(n / 30d);
        Assert.Equal(expected, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Freeze_breaks_a_fraction_once_then_boosts_cold_only_while_broken()
    {
        var target = Target(life: 5000) with { LevelStats = new(2, 20, 10, 10, 0, Evasion: 0, Armour: 100) };
        var s = Session(Nova("cold", 100, new() { ["active_skill_hit_damage_freeze_multiplier_+%_final"] = 10000 }),
            [Support(4978, new() { ["support_break_%_armour_on_freeze_or_electrocute"] = 50,
                ["fully_broken_armour_and_sundered_armour_you_inflict_also_applies_to_cold_and_lightning_damage"] = 1 })],
            monsters: [target]);
        s.StunBar = false;
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, .9));
        Assert.Equal(50, s.EffectiveMonsterArmour(0, .9));
        Cast(s, 1.1);
        Assert.Equal(50, s.EffectiveMonsterArmour(0, 2));
        Cast(s, 10);
        Assert.True(s.FullyBroken(0, 11));
        int before = s.MonsterLife(0);
        Cast(s, 12);
        Assert.Equal(125, before - s.MonsterLife(0));
    }

    [Fact]
    public void Reflected_shock_and_shock_siphon_require_their_own_events()
    {
        InstanceSessionPoe2 Setup(int percent) => Session(Nova("lightning", 100, new() { ["active_skill_shock_chance_+%_final"] = 10000 }),
            [Support(4186, new() { ["shocks_reflected_to_self"] = 1, ["shock_effect_+%"] = 50,
                ["base_skill_gain_es_cost_%_of_mana_cost"] = 4000, ["support_recover_%_maximum_energy_shield_killing_shocked_enemies"] = percent })],
            monsters: [Target(life: 200)], shield: 500);
        var s = Setup(4);
        var control = Setup(0);
        Cast(s);
        Cast(control);
        Assert.Equal(.3, s.PlayerShock(.9), 6);
        Assert.Equal(control.PlayerEnergyShield, s.PlayerEnergyShield);
        Cast(s, 1.1);
        Cast(control, 1.1);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(20, s.PlayerEnergyShield - control.PlayerEnergyShield);
        Assert.Equal(0, s.PlayerShock(12));
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    public void Unbreakable_and_energy_barrier_apply_during_the_action(bool stable, bool barrier, bool stunned)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var enemy = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 200, MonsterObjectPoe2.BaseComponents),
            variety, null, new Poe2Monsters.Attack(40, 40, 2000, 7, 21391, 26777));
        var s = Session(Spell(), [Support(4061, new() {
            ["support_unbreakable_light_stun_threshold_+%_final_while_performing_action"] = stable ? 200 : 0,
            ["support_no_energy_shield_recharge_delay_for_duration_ms_on_stunned"] = barrier ? 2000 : 0 })],
            life: 100, shield: 30, monsters: [enemy]);
        s.StunMessages = true;
        s.StunRandom = new Fraction(.6);
        double start = InstanceSessionPoe2.ArrivalSeconds;
        s.Tick(start);
        Assert.NotEmpty(s.Handle(Use(), start + .8));
        s.Tick(start + 1);
        Assert.Equal(0, s.PlayerEnergyShield);
        Assert.Equal(stunned, s.PlayerStunned(start + 1.1));
        s.Tick(start + 1.4);
        Assert.Equal(barrier, s.PlayerEnergyShield > 0);
    }

    private static Poe2Gems.Gem FreezingNova() =>
        Nova("cold", 100, new() { ["active_skill_hit_damage_freeze_multiplier_+%_final"] = 10000 });

    [Fact]
    public void Frostfire_consumes_a_preexisting_freeze_and_increases_ignite_damage()
    {
        int Loss(int percent)
        {
            var second = Nova("fire", 200, new() { ["active_skill_ignite_chance_+%_final"] = 100000 });
            var s = TwoSpells(FreezingNova(), second, Support(4278, new() { ["consume_all_freeze_on_ignite"] = percent > 0 ? 1 : 0,
                ["ignite_effect_+%_final_against_frozen_enemies"] = percent,
                ["support_frostfire_ignite_effect_+%_final_per_freeze_consumption"] = percent }), Target(life: 5000));
            s.StunBar = false;
            Cast(s);
            Assert.True(s.IsMonsterFrozen(0, 1));
            SecondCast(s, 1.1);
            Assert.Equal(percent == 0, s.IsMonsterFrozen(0, 1.95));
            for (int n = 60; n <= 210; n++) s.Tick(n / 30d);
            return 5000 - s.MonsterLife(0) - 300;
        }
        int control = Loss(0);
        Assert.True(control > 0);
        Assert.InRange(Math.Abs(Loss(25) - control * 1.25), 0, 2);
    }

    [Fact]
    public void Brittle_armour_allows_a_later_physical_hit_to_break_armour_during_freeze()
    {
        var target = Target(life: 5000) with { LevelStats = new(2, 20, 10, 10, 0, Evasion: 0, Armour: 600) };
        var s = TwoSpells(FreezingNova(), Nova("physical"), Support(5160,
            new() { ["freeze_applies_%_physical_damage_taken_as_armour_break"] = 100 }), [target], supportFirst: true);
        s.StunBar = false;
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, 1));
        SecondCast(s, 1.1);
        Assert.Equal(300, s.EffectiveMonsterArmour(0, 2));
        SecondCast(s, 9);
        Assert.Equal(300, s.EffectiveMonsterArmour(0, 10));
    }

    [Fact]
    public void Rage_poison_deals_damage_sooner_without_increasing_the_total()
    {
        (int Early, int Total) Run(int speed)
        {
            var s = Strike(0, new() { ["gain_x_rage_on_melee_hit"] = 30 }, phys: 500,
                second: new() { ["base_chance_to_poison_on_hit_%"] = 100, ["faster_poison_%_per_current_rage"] = speed });
            Swing(s, firstHitOnly: true);
            Swing(s, 1, firstHitOnly: true, slot: 1);
            int before = s.MonsterLife(0);
            for (int n = 60; n < 120; n++) s.Tick(n / 60d);
            int early = before - s.MonsterLife(0);
            for (int n = 120; n <= 480; n++) s.Tick(n / 60d);
            return (early, before - s.MonsterLife(0));
        }
        var normal = Run(0);
        var fast = Run(2);
        Assert.True(fast.Early > normal.Early);
        Assert.InRange(Math.Abs(fast.Total - normal.Total), 0, 2);
    }

    [Fact]
    public void Burgeon_caps_while_held_and_restarts_on_a_new_press()
    {
        var s = Strike(0, new() { ["support_chanelling_damage_+%_final_per_second_channelling"] = 20,
            ["support_channelling_damage_cap"] = 40 }, channel: true);
        var use = Convert.FromHexString("01A500" + Id.ToString("X8") + "0400FF0800001001000000C9000000C8");
        Assert.NotEmpty(s.Handle(use, 0));
        var losses = new List<int>();
        for (int i = 1; i <= 300; i++)
        {
            int before = s.MonsterLife(0);
            s.Tick(i / 60d);
            if (s.MonsterLife(0) < before) losses.Add(before - s.MonsterLife(0));
        }
        Assert.Equal(100, losses.First());
        Assert.Equal(140, losses.Last());
        Assert.Equal(140, losses.Max());
        s.Handle(Release, 5.01);
        s.Tick(6);
        Assert.Equal(100, Swing(s, 7, firstHitOnly: true));
    }

    [Fact]
    public void Holding_a_native_channel_spends_one_charge_and_a_new_press_spends_another()
    {
        var s = Strike(0, new() { ["skill_consume_frenzy_charge_to_gain_skill_speed_+%_final"] = 40 }, channel: true);
        s.GainCharges(ChargeTypePoe2.Frenzy, 3, 0);
        var use = Convert.FromHexString("01A500" + Id.ToString("X8") + "0400FF0800001001000000C9000000C8");
        Assert.NotEmpty(s.Handle(use, 0));
        for (int i = 1; i <= 180; i++) s.Tick(i / 60d);
        Assert.True(10000 - s.MonsterLife(0) >= 300);
        Assert.Equal(2, s.Charges(ChargeTypePoe2.Frenzy, 3));
        s.Handle(Release, 3.01);
        s.Tick(4);
        Swing(s, 4.1, firstHitOnly: true);
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Frenzy, 5));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incinerate_keeps_its_first_charge_benefit_and_channel_threshold_until_release(bool steady)
    {
        var gem = SpellsPoe2Tests.SpellGem("IncineratePlayer", ["Spell", "Fire", "Channel", "Area", "DamageOverTime"], 250,
            [new("IncineratePlayer", ["is_area_damage"], new() { ["incinerate_cone_angle"] = 20, ["active_skill_base_area_of_effect_radius"] = 58 },
                new() { ["spell_minimum_base_fire_damage"] = 2, ["spell_maximum_base_fire_damage"] = 2 })], mana: 0);
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var enemy = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 10000, MonsterObjectPoe2.BaseComponents),
            variety, null, new Poe2Monsters.Attack(40, 40, 2000, 7, 21391, 26777));
        var s = Session(gem, [Support(4666, new() { ["skill_consume_frenzy_charge_to_gain_skill_speed_+%_final"] = 40,
            ["support_steadfast_stun_threshold_+%_final_while_channelling"] = steady ? 50 : 0 })],
            life: 100, monsters: [enemy]);
        s.StunMessages = true;
        s.StunRandom = new Fraction(.8);
        double start = InstanceSessionPoe2.ArrivalSeconds;
        s.Tick(start);
        s.GainCharges(ChargeTypePoe2.Frenzy, 3, start);
        Assert.NotEmpty(s.Handle(Use(), start + .01));
        for (int tick = 1; tick <= 60; tick++) s.Tick(start + tick / 60d);
        Assert.Equal(2, s.Charges(ChargeTypePoe2.Frenzy, start + 1));
        Assert.True(10000 - s.MonsterLife(0) >= 10);
        Assert.Equal(!steady, s.PlayerStunned(start + 1.1));
    }

    [Fact]
    public void Reverberate_requires_an_existing_aftershock_chance()
    {
        var s = Strike(0, new() { ["chance_to_aftershock_+%_per_250_ms_attack_time"] = 15 }, slam: true);
        s.ChargeRandom = new FixedRoll(0);
        Assert.Equal(100, Swing(s));
    }
}
