using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void Armour_is_a_hit_defence_not_a_second_bleed_or_poison_penalty_in_101(int armour)
    {
        var s = Strike(0, new() { ["base_chance_to_inflict_bleeding_%"] = 100, ["base_chance_to_poison_on_hit_%"] = 100,
            ["global_cannot_crit"] = 1 }, rules: true, armour: armour);
        Swing(s);
        double baseDamage = Poe2Build.Is101 || armour == 0 ? 100 : 50;
        Assert.Equal(baseDamage * (Poe2Build.Is101 ? 0.50 : 0.35), s.MonsterSpellDot(0), 6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_full_armour_break_never_boosts_the_next_bleed(bool rules)
    {
        var s = Strike(0, new() { ["global_cannot_crit"] = 1, ["base_chance_to_inflict_bleeding_%"] = 100 },
            rules: rules, armour: 6, breakAmount: 2);
        Swing(s);
        Assert.True(s.FullyBroken(0, 2));
        Swing(s, 2.1);
        Assert.Equal(Poe2Build.Is101 ? 30 : 15, s.MonsterSpellDot(0), 6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Attack_penetration_changes_fire_hit_but_not_ignite_ticks(bool rules)
    {
        (int lost, double rate) Burn(int pen)
        {
            var s = Strike(100, new() { ["global_cannot_crit"] = 1, ["base_chance_to_ignite_%"] = 100,
                ["base_penetrate_elemental_resistances_%"] = pen }, rules: rules,
                resistance: new() { ["base_fire_damage_resistance_%"] = 50 });
            return (Swing(s), s.MonsterSpellDot(0));
        }
        var plain = Burn(0);
        var penetrated = Burn(30);
        Assert.Equal(30, penetrated.lost - plain.lost);
        Assert.Equal(plain.rate, penetrated.rate, 6);
        Assert.Equal(rules && !Poe2Build.Is101 ? 10 : 20, plain.rate, 6);
        Assert.InRange(plain.lost - 50, 11, 20);
    }

    [Theory]
    [InlineData("physical", "base_chance_to_inflict_bleeding_%", 8, 5)]
    [InlineData("physical", "base_chance_to_poison_on_hit_%", 4, 2)]
    [InlineData("fire", "base_chance_to_ignite_%", 5, 4)]
    public void Offensive_ailment_duration_matches_game_constants(string type, string key, int current, int legacy)
    {
        var s = Session(Nova(type), [Support(4095, new() { [key] = 100 })], monsters: [Target()]);
        Cast(s);
        int duration = Poe2Build.Is101 ? current : legacy;
        s.Tick(duration - 0.1);
        Assert.True(s.MonsterSpellDot(0) > 0);
        s.Tick(duration + 1);
        Assert.Equal(0, s.MonsterSpellDot(0));
    }

    [Fact]
    public void Monster_and_player_chill_and_shock_clocks_are_distinct_in_101()
    {
        var lightning = Session(Nova("lightning"), [Support(4196, new() { ["base_chance_to_shock_%"] = 100 })], monsters: [Target()]);
        var cold = Session(Nova("cold"), [], monsters: [Target()]);
        Cast(lightning);
        Cast(cold);
        Assert.Equal(Poe2Build.Is101, lightning.MonsterShockFactor(0, 7) > 1);
        Assert.Equal(Poe2Build.Is101, cold.MonsterChillSlow(0, 7) > 0);
        Assert.Equal(1, lightning.MonsterShockFactor(0, 9));
        Assert.Equal(0, cold.MonsterChillSlow(0, 9));
    }
}
