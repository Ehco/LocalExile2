using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Theory]
    [InlineData(0, 0, 70)]
    [InlineData(1, 0, 80)]
    [InlineData(2, 0, 90)]
    [InlineData(3, 0, 90)]
    [InlineData(0, 50, 55)]
    [InlineData(0, 70, 49)]
    public void Armour_break_combines_rarity_with_demolisher_and_only_changes_later_hits(int rarity, int more, int left)
    {
        var s = Strike(0, new() { ["support_increased_armour_break_armour_break_amount_+%_final"] = more,
            ["global_cannot_crit"] = 1 }, rules: true, rarity: rarity, armour: 100, breakAmount: 10);
        Assert.Equal(91, Swing(s));
        Assert.Equal(left, s.EffectiveMonsterArmour(0, 2), 6);
        int second = Swing(s, 2.1);
        Assert.Equal((int)Math.Round(100 * (1 - Poe2CombatRules.ArmourReduction(left, 100, Poe2CombatRules.MonsterMaxPhysicalReduction)),
            MidpointRounding.AwayFromZero), second);
    }

    [Theory]
    [InlineData(0, 125)]
    [InlineData(40, 115)]
    [InlineData(100, 100)]
    public void Full_armour_break_amplifies_only_the_physical_portion_and_ends_after_fifteen_seconds(int fire, int second)
    {
        var s = Strike(fire, new(), armour: 9, breakAmount: 3);
        Assert.Equal(100, Swing(s));
        Assert.True(s.FullyBroken(0, 2));
        Assert.Equal(0, s.EffectiveMonsterArmour(0, 2));
        Assert.Equal(second, Swing(s, 2.1));
        Assert.True(s.FullyBroken(0, 15));
        Assert.False(s.FullyBroken(0, 16));
        Assert.Equal(9, s.EffectiveMonsterArmour(0, 16));
        Assert.Equal(100, Swing(s, 16.1));
    }

    [Fact]
    public void A_full_break_consumes_no_more_armour_and_pays_endurance_only_once()
    {
        var s = Strike(0, new() { ["surpassing_chance_%_to_gain_endurance_charge_per_monster_power_on_full_armour_break"] = 10 },
            armour: 6, breakAmount: 6, rarity: 2);
        s.ChargeRandom = new FixedRoll(49);
        Swing(s);
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Endurance, 2));
        Swing(s, 2.1);
        Assert.Equal(1, s.Charges(ChargeTypePoe2.Endurance, 4.1));
    }

    [Fact]
    public void Zero_armour_and_cannot_break_do_not_create_an_automatic_vulnerability()
    {
        var empty = Strike(0, new(), armour: 0, breakAmount: 100);
        var blocked = Strike(0, new() { ["cannot_break_armour"] = 1 }, armour: 9, breakAmount: 100);
        foreach (var s in new[] { empty, blocked })
        {
            Assert.Equal(100, Swing(s));
            Assert.False(s.FullyBroken(0, 2));
            Assert.Equal(100, Swing(s, 2.1));
        }
    }

    [Fact]
    public void An_attack_can_break_a_fraction_of_the_chaos_damage_dealt_but_not_on_a_miss()
    {
        var s = Strike(0, new() { ["chaos_damage_%_dealt_as_armour_break"] = 5 }, chaos: 80, armour: 100);
        Swing(s);
        Assert.Equal(88, s.EffectiveMonsterArmour(0, 2), 6);
        var missed = Strike(0, new(), rules: true, evasion: 10000000, armour: 100, breakAmount: 50);
        Assert.Equal(0, Swing(missed));
        Assert.False(missed.FullyBroken(0, 2));
    }

    [Fact]
    public void A_typed_spell_breaks_armour_on_only_the_monster_it_hits()
    {
        var armoured = Target() with { LevelStats = new(2, 20, 10, 10, 0, Evasion: 0, Armour: 100) };
        var far = Target(260) with { LevelStats = armoured.LevelStats };
        var s = Session(Nova("physical", extra: new() { ["armour_break_physical_damage_%_dealt_as_armour_break"] = 20 }),
            [Support(4128, new() { ["support_increased_armour_break_armour_break_amount_+%_final"] = 50 })],
            monsters: [armoured, far]);
        Cast(s);
        Assert.Equal(10, s.EffectiveMonsterArmour(0, 1), 6);
        Assert.Equal(100, s.EffectiveMonsterArmour(1, 1));
    }
}
