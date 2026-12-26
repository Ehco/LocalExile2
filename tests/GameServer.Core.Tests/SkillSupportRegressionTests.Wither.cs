using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    static Poe2Gems.Gem Wither(int duration = 2000) =>
        Utility(561, "WitherPlayer", "wither_channel", ["Spell", "Area", "Duration", "Channel", "Chaos", "AreaSpell"],
            250, 0, 0, new() { ["active_skill_base_area_of_effect_radius"] = 25,
                ["chaos_damage_taken_+%"] = 6 }, new() { ["active_skill_withered_base_duration_ms"] = duration });

    static Poe2Gems.Gem Contagion() =>
        SpellsPoe2Tests.SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000,
            [new("ContagionPlayer", [], new() { ["base_skill_effect_duration"] = 5000, ["active_skill_base_area_of_effect_radius"] = 17 },
                new() { ["base_chaos_damage_to_deal_per_minute"] = 6000 })]);

    static void Steps(InstanceSessionPoe2 s, double from, double to)
    {
        int n = (int)Math.Ceiling((to - from) * 60);
        for (int t = 1; t <= n; t++) s.Tick(from + t * (to - from) / n);
    }

    [Fact]
    public void Wither_is_a_channel_with_per_stack_expiration_and_no_weapon_hit()
    {
        var s = Multi([Wither()], monsters: [Target(), Target(255)]);
        Assert.NotEmpty(s.Handle(Use(), 0));
        Steps(s, 0, 1.1);
        s.Handle(Release, 1.1);
        Assert.Equal(10000, s.MonsterLife(0));
        Assert.Equal(10000, s.MonsterLife(1));
        Assert.Equal(4, s.WitheredStacks(0, 1.1));
        Assert.Equal(0, s.WitheredStacks(1, 1.1));
        Steps(s, 1.1, 2.4);
        Assert.Equal(3, s.WitheredStacks(0, 2.4));
        Steps(s, 2.4, 3.2);
        Assert.Equal(0, s.WitheredStacks(0, 3.2));
    }

    [Fact]
    public void Wither_caps_at_ten_then_replaces_only_the_shortest_stack()
    {
        var s = Multi([Wither(4000)], monsters: [Target()]);
        s.Handle(Use(), 0);
        Steps(s, 0, 3.1);
        s.Handle(Release, 3.1);
        Assert.Equal(10, s.WitheredStacks(0, 3.1));
        Assert.Equal(10, s.WitheredStacks(0, 4.6));
        Assert.Equal(9, s.WitheredStacks(0, 4.9));
        Assert.Equal(0, s.WitheredStacks(0, 7.2));
    }

    [Fact]
    public void Wither_does_not_scale_direct_chaos_hits()
    {
        var s = Multi([Nova("chaos"), Wither()], monsters: [Target()]);
        s.Handle(Use(Id + 1), 0);
        Steps(s, 0, 0.55);
        s.Handle(Release, 0.55);
        Assert.Equal(2, s.WitheredStacks(0, 0.55));
        Cast(s, 0.8);
        Assert.Equal(100, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Wither_increases_real_dot_ticks_then_returns_to_base_rate()
    {
        var s = Multi([Contagion(), Wither(3000)], monsters: [Target()]);
        s.Handle(Use(Id + 1), 0);
        Steps(s, 0, 1.04);
        s.Handle(Release, 1.04);
        Assert.Equal(4, s.WitheredStacks(0, 1.04));
        s.Handle(Use(), 1.3);
        s.Handle(Release, 1.31);
        Steps(s, 1.31, 2.1);
        int first = s.MonsterLife(0);
        Steps(s, 2.1, 3.1);
        Assert.InRange(first - s.MonsterLife(0), 118, 122);
        Steps(s, 3.1, 4.4);
        int later = s.MonsterLife(0);
        Steps(s, 4.4, 5.4);
        Assert.InRange(later - s.MonsterLife(0), 98, 102);
    }

    [Fact]
    public void Withering_touch_applies_only_for_chaos_hits_and_uses_its_own_duration()
    {
        var support = Support(4267, new()
        {
            ["wither_on_hit_chance_rollovercapped"] = 1, ["support_withered_base_duration_ms"] = 4000,
            ["withered_on_hit_chance_%_for_every_100%_target_ailment_threshold_dealt_as_chaos_damage"] = 175,
        });
        var s = Session(Nova("chaos", 400), [support], monsters: [Target(life: 700)]);
        Cast(s);
        Assert.Equal(1, s.WitheredStacks(0, 1));
        Assert.Equal(1, s.WitheredStacks(0, 4));
        Assert.Equal(0, s.WitheredStacks(0, 5));
        var fire = Session(Nova("fire", 400), [support], monsters: [Target(life: 700)]);
        Cast(fire);
        Assert.Equal(0, fire.WitheredStacks(0, 1));
    }
}
