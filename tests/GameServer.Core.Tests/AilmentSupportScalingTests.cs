using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class AilmentSupportScalingTests
{
    [Theory]
    [InlineData(20)]
    [InlineData(25)]
    [InlineData(30)]
    public void Faster_ignite_changes_rate_not_total_before_tick_rounding(int percent)
    {
        var m = new SkillModifiers();
        SupportsPoe2.ApplyStat(m, "faster_burn_%", percent);
        Assert.Equal(1 + percent / 100d, m.AilmentEffectOf(AilmentPoe2.Ignite), 8);
        Assert.Equal(1, m.AilmentEffectOf(AilmentPoe2.Ignite) * m.AilmentDurationOf(AilmentPoe2.Ignite), 8);
        Assert.Equal(1, m.AilmentDurationOf(AilmentPoe2.Poison));
        Assert.Empty(m.Unapplied);
    }

    [Fact]
    public void Swift_affliction_scales_damaging_ailments_only()
    {
        var m = new SkillModifiers();
        SupportsPoe2.ApplyStat(m, "support_swift_affliction_damaging_ailment_effect_+%_final", 30);
        SupportsPoe2.ApplyStat(m, "support_swift_affliction_skill_effect_and_damaging_ailment_duration_+%_final", -20);
        foreach (var a in new[] { AilmentPoe2.Poison, AilmentPoe2.Bleed, AilmentPoe2.Ignite })
        {
            Assert.Equal(1.3, m.AilmentEffectOf(a), 8);
            Assert.Equal(0.8, m.AilmentDurationOf(a), 8);
        }
        Assert.Equal(1, m.AilmentEffectOf(AilmentPoe2.Chill));
        Assert.Equal(1, m.AilmentDurationOf(AilmentPoe2.Shock));
        Assert.Empty(m.Unapplied);
    }

    [Fact]
    public void Stun_buildup_stat_is_handled_and_unrelated_keys_stay_unhandled()
    {
        var m = new SkillModifiers();
        SupportsPoe2.ApplyStat(m, "support_overpower_hit_damage_stun_multiplier_+%_final", 50);
        Assert.Empty(m.Unapplied);
        Assert.Equal(1.5, m.HitStunMore, 8);
        SupportsPoe2.ApplyStat(m, "unmapped_control", 50);
        Assert.Contains("unmapped_control", m.Unapplied);
    }
}
