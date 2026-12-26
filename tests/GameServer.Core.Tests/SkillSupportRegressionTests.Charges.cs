using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    sealed class FixedRoll(int value) : Random
    {
        public override int Next(int maxValue) => Math.Clamp(value, 0, maxValue - 1);
    }

    sealed class LuckyRoll : Random
    {
        public int Rolls { get; private set; }
        public override int Next(int minValue, int maxValue) =>
            (minValue, maxValue) == (100, 201) ? (++Rolls == 1 ? 105 : 190) : minValue;
    }

    [Theory]
    [InlineData(3, 105, 1, 900)]
    [InlineData(4, 190, 2, 1000)]
    public void Defy_checks_nearby_living_enemies_for_mana_and_the_second_roll(int extra, int damage, int rolls, int mana)
    {
        var dice = new LuckyRoll();
        var s = Strike(0, new() { ["attack_damage_is_lucky_if_surrounded"] = 1,
            ["skills_are_usable_without_mana_cost_while_surrounded"] = 1 }, neighbours: extra, manaCost: 100, maxPhys: 200, dice: dice);
        Assert.NotEmpty(s.Handle(Convert.FromHexString("01A500" + Id.ToString("X8") + "0400FF0800001001000000C9000000C8"), 0));
        Assert.Equal(mana, s.PlayerMana);
        s.Handle(Release, 0.01);
        for (int t = 1; t <= 60; t++) s.Tick(t / 30.0);
        Assert.Equal(rolls, dice.Rolls);
        Assert.Equal(damage, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Defy_waives_only_mana_when_life_is_also_a_cost()
    {
        var s = Strike(0, new() { ["base_skill_cost_life_instead_of_mana_%"] = 50,
            ["skills_are_usable_without_mana_cost_while_surrounded"] = 1 }, neighbours: 4, manaCost: 100);
        Assert.NotEmpty(s.Handle(Use(), 0));
        Assert.Equal(1000, s.PlayerMana);
        Assert.Equal(950, s.PlayerLife);
    }

    [Theory]
    [InlineData(0, 10, 10, 0)]
    [InlineData(1, 10, 10, 1)]
    [InlineData(2, 15, 74, 1)]
    [InlineData(2, 15, 75, 0)]
    [InlineData(3, 15, 49, 2)]
    [InlineData(3, 15, 50, 1)]
    public void Enduring_impact_uses_monster_power_with_overflow_once_per_heavy_stun(int rarity, int perPower, int roll, int count)
    {
        var s = Strike(0, new()
        {
            ["surpassing_chance_x%_to_gain_endurance_charge_per_monster_power_on_heavy_stun"] = perPower,
        }, life: 300, rarity: rarity, resistance: new() { ["stun_threshold_+%"] = -90 });
        if (rarity == 3 && GameServer.Core.Protocol.Poe2Build.Is101) count = 3;
        s.ChargeRandom = new FixedRoll(roll);
        s.StunBar = false;
        Assert.Equal(100, Swing(s));
        Assert.True(s.MonsterHeavyStunned(0, 1));
        Assert.Equal(count, s.Charges(ChargeTypePoe2.Endurance, 2));
        s.Tick(2.1);
        Assert.Equal(count, s.Charges(ChargeTypePoe2.Endurance, 2.1));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 10)]
    [InlineData(2, 0)]
    [InlineData(3, 10)]
    public void Culling_strike_uses_object_rarity_when_no_rolled_mods_exist(int rarity, int left)
    {
        var s = Strike(0, new() { ["culling_strike_vs_rare_or_unique_enemy"] = 1 }, life: 110, rarity: rarity);
        Swing(s);
        Assert.Equal(left, s.MonsterLife(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Life_leech_III_continues_at_full_life_but_expires_normally(bool keep)
    {
        var stats = new Dictionary<string, int> { ["base_life_leech_from_physical_attack_damage_permyriad"] = 1600 };
        if (keep) stats["life_leech_from_source_not_removed_at_full_life"] = 1;
        var s = Strike(0, stats, rules: true, phys: 500);
        Assert.Equal(500, Swing(s));
        Assert.Equal(1000, s.PlayerLife);
        if (keep) Assert.InRange(s.LeechLeft.Life, 10, 79);
        else Assert.Equal(0, s.LeechLeft.Life);
        s.Tick(10);
        Assert.Equal(0, s.LeechLeft.Life);
        Assert.Equal(1000, s.PlayerLife);
    }

    [Theory]
    [InlineData(ChargeTypePoe2.Power)]
    [InlineData(ChargeTypePoe2.Frenzy)]
    [InlineData(ChargeTypePoe2.Endurance)]
    public void Charge_inhibitor_checks_unexpired_charges_without_spending_them(ChargeTypePoe2 type)
    {
        var support = Support(4839, new() { ["cannot_consume_power_frenzy_endurance_charges"] = 1,
            ["support_charge_inhibitor_damage_+%_final_if_you_have_charge"] = 15 });
        var s = Session(Nova(extra: new() { ["skill_consume_frenzy_charge_to_gain_damage"] = 1 }), [support], monsters: [Target()]);
        Cast(s);
        Assert.Equal(9900, s.MonsterLife(0));
        s.GainCharges(type, 1, 1);
        Cast(s, 1.2);
        Assert.Equal(1, s.Charges(type, 2.1));
        Assert.Equal(9785, s.MonsterLife(0));
        Cast(s, 17);
        Assert.Equal(9685, s.MonsterLife(0));
    }

    [Fact]
    public void Charge_inhibitor_does_not_stack_for_multiple_charge_types()
    {
        var s = Strike(0, new() { ["cannot_consume_power_frenzy_endurance_charges"] = 1,
            ["support_charge_inhibitor_damage_+%_final_if_you_have_charge"] = 15 });
        s.GainCharges(ChargeTypePoe2.Frenzy, 2, 0);
        s.GainCharges(ChargeTypePoe2.Power, 3, 0);
        Assert.Equal(115, Swing(s));
    }

    [Fact]
    public void A_cannot_crit_support_blocks_the_weapon_critical_roll() =>
        Assert.Equal(0, Strike(0, new() { ["global_cannot_crit"] = 1 }).PlayerAttackCriticalChance(Id, 0));
}
