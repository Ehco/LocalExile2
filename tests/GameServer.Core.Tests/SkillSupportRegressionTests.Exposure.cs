using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    const string FireExposure = "inflict_exposure_for_x_ms_on_ignite";
    const string ColdExposure = "support_apply_exposure_for_X_ms_on_freeze";
    const string ShockExposure = "inflict_exposure_for_x_ms_on_shock";

    [Theory]
    [InlineData("fire", FireExposure, Poe2SkillKinds.Element.Fire, false)]
    [InlineData("cold", ColdExposure, Poe2SkillKinds.Element.Cold, false)]
    [InlineData("lightning", ShockExposure, Poe2SkillKinds.Element.Lightning, false)]
    [InlineData("fire", FireExposure, Poe2SkillKinds.Element.Fire, true)]
    [InlineData("cold", ColdExposure, Poe2SkillKinds.Element.Cold, true)]
    [InlineData("lightning", ShockExposure, Poe2SkillKinds.Element.Lightning, true)]
    public void Exposure_requires_its_own_ailment_and_expires_independently(string element, string stat, Poe2SkillKinds.Element kind, bool rules)
    {
        var exposing = Support(4095, new() { [stat] = 8000, ["base_chance_to_ignite_%"] = 100, ["base_chance_to_shock_%"] = 100 });
        var strong = Support(4644, new() { ["exposure_effect_+%"] = 30 });
        var s = Session(Nova(element, element == "cold" ? 600 : 100), [exposing, strong],
            monsters: [Target(207, 1000), Target(260)]);
        s.CombatRules = rules;
        s.StunBar = true;
        Cast(s);
        Assert.Equal(1.39, s.MonsterTakenMore(0, kind, 1), 7);
        Assert.Equal(1, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Chaos, 1));
        Assert.Equal(1, s.MonsterTakenMore(0, kind == Poe2SkillKinds.Element.Fire ? Poe2SkillKinds.Element.Cold : Poe2SkillKinds.Element.Fire, 1));
        Assert.Equal(1, s.MonsterTakenMore(1, kind, 1));
        Assert.Equal(1.39, s.MonsterTakenMore(0, kind, 7.9), 7);
        Assert.Equal(1, s.MonsterTakenMore(0, kind, 9));
        Assert.Empty(s.GemModifiers(Id).Unapplied);
        var wrong = Session(Nova("physical"), [exposing, strong], monsters: [Target()]);
        Cast(wrong);
        Assert.Equal(1, wrong.MonsterTakenMore(0, kind, 1));
    }

    [Theory]
    [InlineData(0, 0.8)]
    [InlineData(1, 0.76)]
    [InlineData(2, 0.71)]
    [InlineData(3, 0.65)]
    public void Repeated_exposure_refreshes_without_stacking_or_being_a_curse(int rarity, double expected)
    {
        var s = Strike(100, new() { [FireExposure] = 8000, ["base_chance_to_ignite_%"] = 100 },
            rarity: rarity, resistance: new() { ["base_fire_damage_resistance_%"] = 50, ["hexproof"] = 1 });
        Swing(s);
        Swing(s, 2.1);
        Assert.Equal(expected, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 4.1), 7);
        Assert.Equal(expected, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 9.1), 7);
        Assert.Equal(0.5, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 12), 7);
    }

    [Fact]
    public void Exposure_lowers_uncapped_resistance_before_penetration()
    {
        var s = Strike(100, new() { [FireExposure] = 8000, ["base_chance_to_ignite_%"] = 100 },
            resistance: new() { ["base_fire_damage_resistance_%"] = 90 });
        Swing(s);
        Assert.Equal(0.4, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 2), 7);
    }

    [Fact]
    public void Neither_an_ordinary_chill_nor_a_prevented_ignite_grants_exposure()
    {
        var cold = Session(Nova("cold"), [Support(4273, new() { [ColdExposure] = 8000 })], monsters: [Target()]);
        Cast(cold);
        Assert.True(cold.MonsterChillSlow(0, 1) > 0);
        Assert.Equal(1, cold.MonsterTakenMore(0, Poe2SkillKinds.Element.Cold, 1));
        var fire = Strike(100, new() { [FireExposure] = 8000, ["base_chance_to_ignite_%"] = 100, ["never_ignite"] = 1 });
        Assert.Equal(100, Swing(fire));
        Assert.Equal(1, fire.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 1));
    }

    static Poe2Gems.Gem SpecialGem(string id, string[] types, Poe2Gems.Combat combat)
    {
        var gem = Spell(types: types);
        return gem with { Effect = gem.Effect with { Id = id }, Levels = [gem.Levels[0] with { Combat = combat }] };
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(10, 1.3)]
    public void Exposing_cry_requires_a_hit_and_does_not_lower_chaos(int damage, double expected)
    {
        var cry = SpecialGem("SeismicCryPlayer", ["Warcry"], new(0, 0, []) { BaseMinimum = damage, BaseMaximum = damage });
        var s = Session(cry, [Support(5141, new() { ["all_exposure_on_hit_for_duration_ms"] = 5000 }, ["Warcry"])],
            monsters: [Target(), Target(300)]);
        Cast(s);
        Assert.Equal(10000 - damage, s.MonsterLife(0));
        foreach (var t in new[] { Poe2SkillKinds.Element.Fire, Poe2SkillKinds.Element.Cold, Poe2SkillKinds.Element.Lightning })
        {
            Assert.Equal(expected, s.MonsterTakenMore(0, t, 1), 6);
            Assert.Equal(1, s.MonsterTakenMore(1, t, 1));
            Assert.Equal(1, s.MonsterTakenMore(0, t, 5.1));
        }
        Assert.Equal(1, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Chaos, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Slow_potency_amplifies_chill_without_speeding_up_damage(bool rules)
    {
        var slow = Support(4240, new() { ["base_debuff_slow_magnitude_+%"] = 15 });
        var s = Session(Nova("cold", 100), [slow], monsters: [Target(life: 1000)]);
        s.CombatRules = rules;
        Cast(s);
        Assert.Equal(900, s.MonsterLife(0));
        Assert.Equal(rules ? 0.115 : 0.23, s.MonsterChillSlow(0, 1), 7);
        Assert.Empty(s.GemModifiers(Id).Unapplied);
    }

    [Fact]
    public void Slow_potency_modifies_the_action_penalty_of_temporal_chains()
    {
        var curse = SpecialGem("TemporalChainsPlayer", ["Spell", "Curse"], new(0, 0, [])
            { Stats = new Dictionary<string, int> { ["base_skill_debuff_action_speed_+%_final_to_inflict"] = -40 } });
        var s = Session(curse, [Support(4240, new() { ["base_debuff_slow_magnitude_+%"] = 15 })], monsters: [Target()]);
        Cast(s);
        Assert.Equal(0.54, s.MonsterActionSpeed(0, 1), 7);
        Assert.Equal(1, s.MonsterActionSpeed(0, 7));
    }
}
