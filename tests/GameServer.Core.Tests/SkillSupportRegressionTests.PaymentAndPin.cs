using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Theory]
    [InlineData(9, 20, false)]
    [InlineData(10, 20, true)]
    [InlineData(30, 9, false)]
    public void Derange_checks_every_pool_before_spending_or_starting_cooldown(int shield, int mana, bool success)
    {
        var derange = Support(4697, new() { ["base_skill_gain_es_cost_%_of_mana_cost"] = 100 });
        int casts = 0;
        var s = Session(Spell(ms: 4000), [derange], mana: mana, shield: (uint)shield, observed: _ => casts++);
        s.Handle(Use(), 1);
        Assert.Equal(success ? 1 : 0, casts);
        Assert.Equal(mana - (success ? 10 : 0), s.PlayerMana);
        Assert.Equal(shield - (success ? 10 : 0), s.PlayerEnergyShield);
        Assert.Equal(success, s.CooldownEnds(Id).HasValue);
        Assert.Equal(200, s.PlayerLife);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Embitter_changes_only_extra_damage_after_conversion_independent_of_order(bool first)
    {
        var m = new SkillModifiers();
        const string key = "all_damage_gained_as_cold_instead";
        if (first) SupportsPoe2.ApplyStat(m, key, 1);
        m.Gain[(null, DamageType.Lightning)] = 20;
        m.Gain[(DamageType.Fire, DamageType.Chaos)] = 50;
        m.Conversion[(DamageType.Physical, DamageType.Fire)] = 40;
        if (!first) SupportsPoe2.ApplyStat(m, key, 1);
        Assert.Equal(new DamagePoe2(60, 40, 40, 0, 0), m.Apply(new(100, 0, 0, 0, 0)));
        Assert.Empty(m.Unapplied);
    }

    static readonly Poe2Items.ItemType LifeFlask = new(Poe2Items.LesserLifeFlask, 2623, "Lesser Life Flask", 2593649162, 1, 2, 1, 36521,
        ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], Flask: new(1, 50, 0, 30, 60, 10));
    static readonly Poe2Items.ItemType ManaFlask = new(Poe2Items.LesserManaFlask, 2632, "Lesser Mana Flask", 2132925928, 1, 2, 1, 36530,
        ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], Flask: new(2, 0, 50, 20, 60, 10));
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> TestFlasks = new Dictionary<string, Poe2Items.ItemType> { [LifeFlask.Id] = LifeFlask, [ManaFlask.Id] = ManaFlask };
    [Theory]
    [InlineData(14, 2, 8, 116)]
    [InlineData(35, 1, 21, 121)]
    [InlineData(100, 1, 60, 160)]
    public void Mana_flask_bonus_uses_the_actual_debit_once_for_all_targets(int percent, int perCharge, int cost, int hit)
    {
        var sup = Support(4724, new()
        {
            ["consume_%_of_maximum_mana_flask_charges_on_skill_use"] = percent,
            ["gain_%_damage_as_lighting_per_mana_flask_charge_consumed"] = perCharge,
        });
        var s = Session(Nova("physical"), [sup], monsters: [Target(), Target(207)], flasks: true);
        int Charges(uint hash) => s.Flasks.Single(e => e.Item.TypeHash == hash).Item.Charges;
        Assert.Equal(60, Charges(ManaFlask.Hash));
        _ = s.SkillUsesLeft(Id, 0);
        Cast(s);
        Assert.Equal(60 - cost, Charges(ManaFlask.Hash));
        Assert.Equal(60, Charges(LifeFlask.Hash));
        Assert.Equal(hit, 10000 - s.MonsterLife(0));
        Assert.Equal(hit, 10000 - s.MonsterLife(1));
        if (cost == 60)
        {
            Cast(s, 2);
            Assert.Equal(0, Charges(ManaFlask.Hash));
            Assert.Equal(hit + 100, 10000 - s.MonsterLife(0));
        }
    }

    [Theory]
    [InlineData(20, 12)]
    [InlineData(30, 18)]
    public void Concoct_is_not_a_flask_use_and_rejected_casts_cannot_spend_charges(int percent, int cost)
    {
        var sup = Support(4722, new()
        {
            ["consume_%_of_maximum_life_flask_charges_on_skill_use"] = percent,
            ["support_concoct_bleed_effect_+%_final_per_life_flask_charge_consumed"] = 3,
        });
        SkillCastPoe2? cast = null;
        var s = Session(Spell(ms: 6000), [sup], observed: c => cast = c, flasks: true);
        Cast(s);
        Assert.NotNull(cast);
        Assert.Equal(1 + cost * .03, InstanceSessionPoe2.ModifiersOf(cast).AilmentEffectOf(AilmentPoe2.Bleed), 8);
        s.Handle(Use(), 1);
        Assert.Equal(60 - cost, s.Flasks.Single(e => e.Item.TypeHash == LifeFlask.Hash).Item.Charges);
        Assert.Equal(60, s.Flasks.Single(e => e.Item.TypeHash == ManaFlask.Hash).Item.Charges);
    }

    [Fact]
    public void Bounty_recharges_after_the_kill_and_again_four_seconds_later_only_once()
    {
        var sup = Support(4207, new()
        {
            ["gain_X_flask_and_charm_charges_on_kill"] = 5,
            ["gain_X_flask_and_charm_charges_after_4_seconds_after_on_kill"] = 10,
            ["consume_%_of_maximum_mana_flask_charges_on_skill_use"] = 100,
            ["gain_%_damage_as_lighting_per_mana_flask_charge_consumed"] = 1,
        });
        var s = Session(Nova("physical"), [sup], monsters: [Target(life: 1)], flasks: true);
        int Charges() => s.Flasks.Single(e => e.Item.TypeHash == ManaFlask.Hash).Item.Charges;
        Cast(s);
        Assert.Equal(0, s.MonsterLife(0));
        int immediate = Charges();
        Assert.InRange(immediate, 5, 7);
        s.Tick(3.99);
        Assert.Equal(immediate, Charges());
        s.Tick(5);
        Assert.Equal(immediate + 10, Charges());
        s.Tick(11);
        Assert.Equal(immediate + 10, Charges());
    }

    static Dictionary<string, int> PinStats() => new()
    {
        ["support_pin_physical_damage_can_pin"] = 1, ["support_pin_buildup_pin_instead_of_stun"] = 1,
        ["pinned_enemies_have_physical_damage_taken_+%"] = 20, ["support_pinned_pin_duration_+%_final"] = 50,
        ["pinned_enemies_take_X_armour_break_when_hit"] = 1,
    };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pin_holds_movement_beyond_light_stun_and_only_later_hits_get_its_bonus(bool spell)
    {
        var s = spell ? Session(Nova("physical"), [Support(4189, PinStats())], monsters: [Target(life: 410)])
            : Strike(0, PinStats(), life: 410, armour: 100);
        if (spell) Cast(s); else Swing(s, firstHitOnly: true);
        Assert.Equal(310, s.MonsterLife(0));
        Assert.True(s.Pinned(0, 1));
        Assert.False(s.MonsterStunned(0, 1.9));
        Assert.True(s.Pinned(0, 4.4));
        Assert.False(s.Pinned(0, 5.6));
        if (!spell) Assert.Equal(100, s.EffectiveMonsterArmour(0, 1));
        if (spell) Cast(s, 2); else Swing(s, 2, firstHitOnly: true);
        Assert.Equal(190, s.MonsterLife(0));
        if (!spell) Assert.Equal(97, s.EffectiveMonsterArmour(0, 3));
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(0, true)]
    public void Pin_excludes_nonphysical_and_cannot_pin(int convert, bool disallow)
    {
        var stats = PinStats();
        if (disallow) stats["cannot_pin"] = 1;
        var s = Strike(convert, stats, life: 350);
        Swing(s, firstHitOnly: true);
        Assert.False(s.Pinned(0, 1));
    }

    [Fact]
    public void Pin_buildup_accumulates_and_has_a_separate_duration()
    {
        var stats = PinStats();
        stats["support_pin_pin_buildup_+%_final"] = -60;
        stats["support_pin_pin_duration_+%_final"] = 30;
        var s = Strike(0, stats, life: 330);
        Swing(s, firstHitOnly: true);
        Assert.False(s.Pinned(0, 1));
        Swing(s, 1, firstHitOnly: true);
        Assert.True(s.Pinned(0, 6.7));
        Assert.False(s.Pinned(0, 8));
    }

    [Fact]
    public void Find_weakness_does_not_refresh_on_damaged_targets()
    {
        var s = Strike(0, new() { ["apply_X_stacks_of_critical_weakness_on_hit_vs_enemies_on_full_life"] = 5 });
        Swing(s, firstHitOnly: true);
        Assert.Equal(5, s.CriticalWeakness(0, 1));
        Swing(s, 2, firstHitOnly: true);
        Assert.Equal(5, s.CriticalWeakness(0, 8));
        Assert.Equal(0, s.CriticalWeakness(0, 9));
    }

    [Theory]
    [InlineData(0, 200)]
    [InlineData(75, 275)]
    public void Supercritical_bonus_is_applied_only_to_a_critical_hit(int extra, int expected)
    {
        var s = Strike(0, new() { ["base_critical_strike_multiplier_+"] = extra,
            ["critical_strike_chance_+%"] = 5000 }, rules: true);
        int hit = Swing(s, firstHitOnly: true);
        Assert.True(s.LastAttackCritical);
        Assert.Equal(expected, hit);
    }

    [Fact]
    public void Totem_varieties_are_not_minion_counter_rows()
    {
        foreach (string id in new[] { "ShockwaveTotemPlayer", "SiegeBallistaPlayer", "ArtilleryBallistaPlayer", "DarkEffigyPlayer" })
        {
            var info = Poe2SkillKinds.Of(id);
            Assert.NotNull(info);
            Assert.Equal(Poe2SkillKinds.Kind.Totem, info.Kind);
            Assert.StartsWith("Metadata/Monsters/Totems/", info.TotemTemplate);
            Assert.Null(info.Variety);
            Assert.DoesNotContain(info.TotemTemplate, Poe2SkillKinds.Varieties);
        }
    }

    [Fact]
    public void Pact_without_a_sufficient_donor_cannot_grant_damage()
    {
        var stats = new Dictionary<string,int> { ["support_minion_pact_user_life_%_removed_from_nearby_minion"] = 100,
            ["support_minion_pact_damage_+%_final"] = 30 };
        var s = Session(Nova("physical"), [Support(4306, stats)], monsters: [Target()]);
        Cast(s);
        Assert.Equal(100, 10000 - s.MonsterLife(0));
        Assert.Equal(100, Swing(Strike(0, stats), firstHitOnly: true));
    }

    [Fact]
    public void Pin_visual_variant_is_still_unverified()
    {
        var stats = PinStats();
        stats["support_pin_spell_pinned_art_variation"] = 1;
        var m = SupportsPoe2.Modifiers(Nova("physical"), [(Support(4189, stats), 1)]);
        Assert.Equal(["support_pin_spell_pinned_art_variation"], m.Unapplied);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(50, 5)]
    [InlineData(-50, 2)]
    public void Clip_size_and_projectiles_per_shot_are_independent(int percent, int expected)
    {
        var m = new SkillModifiers();
        SupportsPoe2.ApplyStat(m, "support_auto_shotgun_projectile_count_+%_final", percent);
        SupportsPoe2.ApplyStat(m, "support_double_barrel_number_of_crossbow_bolts_+", 5);
        Assert.Equal(5, m.ExtraBolts);
        Assert.Equal(expected, m.AmmoCount(3));
    }
}
