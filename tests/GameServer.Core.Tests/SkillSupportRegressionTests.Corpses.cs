using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    static Dictionary<string, int> Profanity(bool many) => new()
    {
        ["skill_consume_corpse_within_X_units_on_use"] = 50,
        ["skill_consume_up_to_X_corpses_on_use"] = many ? 10 : 1,
        [many ? "support_chaos_damage_+%_final_per_corpse_consumed_on_use"
            : "support_chaos_damage_+%_final_if_corpse_consumed_on_use"] = many ? 5 : 30,
    };

    [Theory]
    [InlineData(false, 0, 100, 100)]
    [InlineData(false, 1, 130, 100)]
    [InlineData(false, 2, 130, 130)]
    [InlineData(true, 1, 105, 100)]
    [InlineData(true, 5, 125, 100)]
    [InlineData(true, 12, 150, 110)]
    public void Profanity_consumes_nearby_corpses_once_per_cast_and_never_per_target(bool many, int count, int first, int second)
    {
        var mod = Support(many ? 4701 : 4700, Profanity(many));
        var s = Session(Nova("chaos"), [mod], monsters:
            [Target(), Target(205), Target(265, 0), .. Enumerable.Range(0, count).Select(k => Target(202 + k, 0))]);
        Cast(s);
        Assert.Equal(first, 10000 - s.MonsterLife(0));
        Assert.Equal(first, 10000 - s.MonsterLife(1));
        Cast(s, 1.1);
        Assert.Equal(first + second, 10000 - s.MonsterLife(0));
        Assert.Equal(first + second, 10000 - s.MonsterLife(1));
        Cast(s, 2.2);
        Assert.Equal(first + second + 100, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Profanity_only_changes_chaos_in_a_mixed_hit()
    {
        var gem = SpellsPoe2Tests.SpellGem("IceNovaPlayer", ["Spell", "Area", "Hit", "Damage", "Nova", "Fire", "Chaos"],
            1000, [new("IceNovaPlayer", ["is_area_damage"], new() { ["active_skill_base_area_of_effect_radius"] = 28 },
            new() { ["spell_minimum_base_fire_damage"] = 100, ["spell_maximum_base_fire_damage"] = 100,
                ["spell_minimum_base_chaos_damage"] = 100, ["spell_maximum_base_chaos_damage"] = 100 })]);
        var s = Session(gem, [Support(4700, Profanity(false))], monsters: [Target(), Target(201, 0)]);
        Cast(s);
        Assert.Equal(230, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void An_unaffordable_cast_does_not_consume_a_corpse_for_a_later_cast()
    {
        var nova = Nova("chaos");
        var expensive = nova with { Levels = [nova.Levels[0] with { Combat = nova.Levels[0].Combat! with { Mana = 100 } }] };
        var s = Session(expensive, [Support(4700, Profanity(false))], mana: 100, monsters: [Target(), Target(205, 1)]);
        Cast(s);
        Assert.Equal(0, s.MonsterLife(1));
        Assert.Empty(s.Handle(Use(), 1.1));
        s.Tick(40);
        Cast(s, 41);
        Assert.Equal(230, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Existing_charge_recovery_path_handles_bounty_only_for_the_correct_flask()
    {
        var m = SupportsPoe2.Modifiers(Spell(), [(Support(4210,
            new() { ["support_life_flask_charges_gained_+%_final_from_killing_blow"] = 100 }), 1)]);
        Assert.Equal(2, Poe2FlaskRules.ChargeGainFactor(Poe2FlaskRules.Kind.Life, null, null, m.Stats));
        Assert.Equal(1, Poe2FlaskRules.ChargeGainFactor(Poe2FlaskRules.Kind.Mana, null, null, m.Stats));
        Assert.Equal(1, Poe2FlaskRules.ChargeGainFactor(Poe2FlaskRules.Kind.Charm, null, null, m.Stats));
        Assert.Empty(m.Unapplied);
    }

    [Fact]
    public void A_mixed_spell_applies_a_conditional_multiplier_to_only_its_named_element()
    {
        var gem = SpellsPoe2Tests.SpellGem("IceNovaPlayer", ["Spell", "Area", "Hit", "Damage", "Nova", "Fire", "Chaos"],
            1000, [new("IceNovaPlayer", ["is_area_damage"], new() { ["active_skill_base_area_of_effect_radius"] = 28 },
            new() { ["spell_minimum_base_fire_damage"] = 150, ["spell_maximum_base_fire_damage"] = 150,
                ["spell_minimum_base_chaos_damage"] = 100, ["spell_maximum_base_chaos_damage"] = 100 })]);
        var s = Session(gem, [Support(6001, new() { ["support_test_chaos_damage_+%_final_vs_enemies_on_full_life"] = 20 })],
            monsters: [Target()]);
        Cast(s);
        Assert.Equal(270, 10000 - s.MonsterLife(0));
        Cast(s, 1.1);
        Assert.Equal(520, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void A_melee_attack_uses_its_own_converted_chaos_and_takes_a_corpse_only_once()
    {
        var s = Strike(0, Profanity(false), chaos: 80, corpses: 1);
        Assert.Equal(124, Swing(s));
        Assert.Equal(100, Swing(s, 2.1));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1, 130)]
    public void Profanity_applies_to_the_dot_at_cast_time(int corpses, int rate)
    {
        var gem = SpellsPoe2Tests.SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000,
            [new("ContagionPlayer", [], new() { ["base_skill_effect_duration"] = 5000, ["active_skill_base_area_of_effect_radius"] = 17 },
                new() { ["base_chaos_damage_to_deal_per_minute"] = 6000 })]);
        var s = Session(gem, [Support(4700, Profanity(false))], monsters:
            [Target(), .. Enumerable.Range(0, corpses).Select(n => Target(210 + n, 0))]);
        Cast(s);
        s.Tick(1.1);
        Assert.Equal(rate, s.MonsterSpellDot(0), 6);
    }
}
