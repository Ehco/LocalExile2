using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Freeze_multiplier_changes_buildup_but_not_damage(bool bar)
    {
        var sup = Support(4251, new() { ["support_hypothermia_hit_damage_freeze_multiplier_+%_final"] = 50 });
        var s = Session(Nova("cold", bar ? 350 : 700), [sup], monsters: [Target(life: 1000)]);
        s.StunBar = bar;
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, 1));
        Assert.Equal(bar ? 650 : 300, s.MonsterLife(0));
        Assert.Empty(s.GemModifiers(Id).Unapplied);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Electrocute_uses_lightning_only_and_does_not_require_the_optional_bar_visual(bool bar)
    {
        var sup = Support(4180, new() { ["base_lightning_damage_can_electrocute"] = 1 });
        var lightning = Session(Nova("lightning", 600), [sup], monsters: [Target(life: 1000)]);
        lightning.StunBar = bar;
        Cast(lightning);
        Assert.True(lightning.MonsterElectrocuted(0, 1));
        Assert.False(lightning.MonsterElectrocuted(0, 7));
        var cold = Session(Nova("cold", 600), [sup], monsters: [Target(life: 1000)]);
        cold.StunBar = bar;
        Cast(cold);
        Assert.False(cold.MonsterElectrocuted(0, 1));
    }

    [Theory]
    [InlineData("base_chaos_damage_can_ignite")]
    [InlineData("chaos_damage_can_freeze")]
    [InlineData("chaos_damage_can_shock")]
    public void Chaos_can_contribute_only_to_the_enabled_ailment(string stat)
    {
        var sup = Support(4938, new() { [stat] = 1, ["base_chance_to_ignite_%"] = 100, ["base_chance_to_shock_%"] = 100 });
        var s = Session(Nova("chaos", 550), [sup], monsters: [Target(life: 1000)]);
        s.StunBar = true;
        Cast(s);
        Assert.Equal(stat.EndsWith("freeze"), s.IsMonsterFrozen(0, 1));
        Assert.Equal(stat.EndsWith("shock"), s.MonsterShockFactor(0, 1) > 1);
        Assert.Equal(stat.EndsWith("ignite"), s.MonsterSpellDot(0) > 0);
        Assert.Equal(0, s.MonsterChillSlow(0, 1));
        Assert.False(s.MonsterElectrocuted(0, 1));
    }

    [Fact]
    public void A_never_flag_still_beats_chaos_permission_and_chance()
    {
        var sup = Support(4938, new() { ["base_chaos_damage_can_ignite"] = 1, ["never_ignite"] = 1,
            ["base_chance_to_ignite_%"] = 100, ["chaos_damage_can_freeze"] = 1, ["never_freeze"] = 1 });
        var s = Session(Nova("chaos", 600), [sup], monsters: [Target(life: 1000)]);
        s.StunBar = true;
        Cast(s);
        Assert.False(s.IsMonsterFrozen(0, 1));
        Assert.Equal(0, s.MonsterSpellDot(0));
        Assert.Empty(s.GemModifiers(Id).Unapplied);
    }

    [Fact]
    public void Malady_swaps_base_chances_without_leaving_the_original_ailment()
    {
        var swap = Support(4735, new() { ["base_bleed_chance_is_poison_chance_instead"] = 1,
            ["base_poison_chance_is_bleed_chance_instead"] = 1 });
        foreach (bool bleed in new[] { true, false })
        {
            var chance = Support(4750, new() { [bleed ? "base_chance_to_inflict_bleeding_%" : "base_chance_to_poison_on_hit_%"] = 100 });
            var s = Session(Nova("physical"), [chance, swap], monsters: [Target()]);
            Cast(s);
            Assert.Equal(bleed ? 20.0 : Poe2Build.Is101 ? 30.0 : 15.0, s.MonsterSpellDot(0), 6);
        }
    }

    [Fact]
    public void Admixture_looks_at_the_previous_hit_not_the_other_ailment_applied_in_the_same_hit()
    {
        var both = Support(4170, new() { ["base_chance_to_inflict_bleeding_%"] = 100, ["base_chance_to_poison_on_hit_%"] = 100 });
        var cross = Support(4834, new() { ["mixed_maladies_poison_effect_+%_final_vs_bleeding"] = 20,
            ["mixed_maladies_bleed_effect_+%_final_vs_poisoned"] = 20 });
        var s = Session(Nova("physical"), [both, cross], monsters: [Target()]);
        Cast(s);
        Assert.Equal(Poe2Build.Is101 ? 50.0 : 35.0, s.MonsterSpellDot(0), 6);
        Cast(s, 1.1);
        Assert.Equal(Poe2Build.Is101 ? 60.0 : 42.0, s.MonsterSpellDot(0), 6);
    }

    [Fact]
    public void Bleed_duration_alias_extends_the_bleed_without_touching_its_rate()
    {
        var sup = Support(5705, new() { ["base_bleed_duration_+%"] = 50, ["base_chance_to_inflict_bleeding_%"] = 100 });
        var s = Session(Nova("physical"), [sup], monsters: [Target()]);
        Cast(s);
        s.Tick(Poe2Build.Is101 ? 11.3 : 6.3);
        Assert.Equal(Poe2Build.Is101 ? 30.0 : 15.0, s.MonsterSpellDot(0), 6);
        s.Tick(Poe2Build.Is101 ? 13 : 9);
        Assert.Equal(0, s.MonsterSpellDot(0));
    }

    [Fact]
    public void Shock_conduction_selects_one_nearby_enemy_without_a_second_hit_or_chain()
    {
        var sup = Support(4255, new() { ["support_%_chance_to_shock_nearby_enemy_on_shock"] = 100,
            ["shock_nearby_enemy_base_area_of_effect_radius"] = 25, ["base_chance_to_shock_%"] = 100 });
        var s = Session(Nova("lightning"), [sup], monsters: [Target(224), Target(236), Target(240), Target(260)]);
        Cast(s);
        Assert.True(s.MonsterShockFactor(0, 1) > 1);
        Assert.Equal(s.MonsterShockFactor(0, 1), s.MonsterShockFactor(1, 1));
        Assert.Equal(10000, s.MonsterLife(1));
        Assert.Equal(1, s.MonsterShockFactor(2, 1));
        Assert.Equal(1, s.MonsterShockFactor(3, 1));
        Assert.Equal(Poe2Build.Is101, s.MonsterShockFactor(1, 6) > 1);
        Assert.Equal(1, s.MonsterShockFactor(1, 9));
    }

    [Fact]
    public void Spreading_frost_chills_but_does_not_freeze_nearby_enemies()
    {
        var sup = Support(4027, new() { ["base_freezing_enemy_chills_enemies_in_radius"] = 20 });
        var s = Session(Nova("cold", 600), [sup], monsters: [Target(224, 1000), Target(236), Target(260)]);
        s.StunBar = true;
        Cast(s);
        Assert.True(s.IsMonsterFrozen(0, 1));
        Assert.True(s.MonsterChillSlow(1, 1) > 0);
        Assert.False(s.IsMonsterFrozen(1, 1));
        Assert.Equal(0, s.MonsterChillSlow(2, 1));
    }
}
