using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    sealed class ProbabilityRoll(double roll) : Random(1)
    {
        public override double NextDouble() => roll;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_second_fire_hit_benefits_from_the_first_but_expired_stacks_do_not_count(bool rules)
    {
        // Two hits of 5% of the threshold give 1% + 1% in 1.0.1. The roll is always 1.5%.
        var s = Session(Nova(), [], monsters: [Target(life: 2000)], dice: new ProbabilityRoll(.015));
        s.CombatRules = rules;
        Cast(s);
        Assert.Equal(!rules && !Poe2Build.Is101, s.MonsterSpellDot(0) > 0);
        Cast(s, 1.1);
        Assert.Equal(Poe2Build.Is101 || !rules, s.MonsterSpellDot(0) > 0);
        for (int n = 2; n <= 10; n++) s.Tick(n);
        Cast(s, 10.5);
        Assert.Equal(!rules && !Poe2Build.Is101, s.MonsterSpellDot(0) > 0);
    }

    [Fact]
    public void Ignite_support_changes_the_new_contribution_without_multiplying_previous_contributions()
    {
        // 1.5 + 1.5 remains below 3.1%. On the third application it is 4.5%.
        var support = Support(4059, new() { ["support_ignition_chance_to_ignite_+%_final"] = 50 });
        var s = Session(Nova(), [support], monsters: [Target(life: 2000)], dice: new ProbabilityRoll(.031));
        s.CombatRules = true;
        Cast(s);
        Cast(s, 1.1);
        Assert.Equal(0, s.MonsterSpellDot(0));
        Cast(s, 2.2);
        Assert.Equal(Poe2Build.Is101 ? 20 : 0, s.MonsterSpellDot(0), 6);
    }

    [Fact]
    public void Expiry_removes_only_the_oldest_flammability_contribution()
    {
        var s = Session(Nova(), [], monsters: [Target(life: 2000)], dice: new ProbabilityRoll(.025));
        s.CombatRules = true;
        Cast(s);
        Cast(s, 3.0);
        Cast(s, 8.4);
        Assert.Equal(0, s.MonsterSpellDot(0));
        Cast(s, 9.5);
        Assert.Equal(Poe2Build.Is101 ? 20 : 0, s.MonsterSpellDot(0), 6);
    }

    [Fact]
    public void Flammability_does_not_leak_between_enemies_or_amplify_the_burn_rate()
    {
        var s = Session(Nova(), [], monsters: [Target(202, 2000),Target(211, 4000)], dice: new ProbabilityRoll(.015));
        s.CombatRules = true;
        Cast(s);
        Cast(s, 1.1);
        Assert.Equal(Poe2Build.Is101 ? 20 : 0, s.MonsterSpellDot(0), 6);
        Assert.Equal(0, s.MonsterSpellDot(1));
    }
}
