using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{

    [Fact]
    public void Cadence_locks_only_one_slot_and_recovers_after_the_delay()
    {
        var s = Strike(0, new() { ["support_measured_speed_attack_speed_+%_final_per_stack"] = 8,
            ["support_measured_speed_maximum_stacks"] = 2, ["support_measured_speed_disabled_ms"] = 10000 }, second: new());
        Swing(s, 0, 30);
        Swing(s, 1.1, 30);
        Assert.Empty(s.Handle(Use(), 2.3));
        Assert.Equal(100, Swing(s, 2.4, 30, slot: 1));
        Assert.Equal(100, Swing(s, 11.2, 30));
    }

    [Fact]
    public void A_vampiric_boost_is_not_shared_between_consecutive_uses()
    {
        var s = Strike(0, new() { ["support_vampiric_strikes_empower_after_x_ms"] = 6000 });
        Assert.Equal(130, Swing(s, 0));
        Assert.Equal(100, Swing(s, 2.1));
        Assert.Equal(130, Swing(s, 6.2));
    }

    [Fact]
    public void Stationary_hits_never_get_a_free_momentum_bonus()
    {
        var s = Strike(0, new() { ["support_momentum_distance_travelled_to_gain_momentum"] = 20,
            ["support_momnetum_damage_+%_final_with_momentum"] = 40 });
        Assert.Equal(100, Swing(s));
    }

    [Fact]
    public void Unleash_only_penalises_the_repeated_spells_and_charges_once()
    {
        var sup = Support(4262, new() { ["base_skill_is_sealed_skill"] = 1, ["base_maximum_seals_for_skill"] = 2,
            ["skill_rapid_fire_repeats_per_broken_seal"] = 1, ["support_%_of_total_cast_time_as_base_skill_seal_gain_interval"] = 200,
            ["support_spell_rapid_fire_repeat_use_damage_+%_final"] = -50 });
        var s = Session(Nova("physical"), [sup], monsters: [Target()]);
        Cast(s);
        s.Tick(2);
        Assert.Equal(9900, s.MonsterLife(0));
        Cast(s, 5);
        s.Tick(6.5);
        Assert.Equal(9700, s.MonsterLife(0));
    }

    [Fact]
    public void Bursting_plague_needs_an_actual_poison_and_never_fires_twice()
    {
        var s = Strike(0, new() { ["base_chance_to_poison_on_hit_%"] = 100,
            ["support_bursting_plague_store_%_poison_applied_magnitude_towards_burst"] = 100,
            ["support_bursting_plague_max_value_%_of_max_life"] = 20 }, life: 170, neighbours: 1);
        Swing(s, 0, 30);
        Assert.Equal(10000, s.MonsterLife(1));
        Swing(s, 1.1);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.InRange(s.MonsterLife(1), 9966, 9999);
        int hp = s.MonsterLife(1);
        s.Tick(16);
        Assert.Equal(hp, s.MonsterLife(1));
    }

    [Fact]
    public void Brink_banks_stun_without_interrupting_and_the_next_normal_hit_can_spend_it()
    {
        var poise = new StunPoe2.Poise();
        Assert.Equal(StunPoe2.Outcome.None, poise.Hit(130, 100, MonsterRarity.Normal, 0, () => 0, 1, buildOnly: true));
        Assert.Equal(100d, poise.Buildup);
        Assert.False(poise.Stunned(1));
        Assert.Equal(StunPoe2.Outcome.Heavy, poise.Hit(1, 100, MonsterRarity.Normal, 0, () => 1, 1.1));
    }

    [Fact]
    public void A_nova_covers_the_back_and_both_flanks()
    {
        var v = InstanceSessionPoe2.RadialShots((1, 0), 4);
        Assert.Equal(4, v.Count);
        Assert.Equal(-1d, v[2].X, 5);
        Assert.Equal(1d, v[1].Y, 5);
        Assert.Equal(-1d, v[3].Y, 5);
    }

    [Fact]
    public void Impaling_blade_obeys_its_own_timer_and_uses_the_hand()
    {
        var s = Strike(0, new() { ["support_%_chance_to_trigger_forward_sword_on_attack_hit"] = 100 });
        Assert.Equal(210, Swing(s, 0));
        Assert.Equal(100, Swing(s, 2.1));
        Assert.Equal(210, Swing(s, 6.2));
    }

    [Fact]
    public void Gouge_requires_a_bleed_and_waits_before_detonating()
    {
        var s = Strike(0, new() { ["base_chance_to_inflict_bleeding_%"] = 100,
            ["support_%_chance_trigger_flesh_chunks_on_applying_bleed"] = 100 }, neighbours: 1);
        Swing(s, 0, 30);
        Assert.Equal(10000, s.MonsterLife(1));
        s.Tick(3);
        Assert.Equal(9980, s.MonsterLife(1));
        var dry = Strike(0, new() { ["support_%_chance_trigger_flesh_chunks_on_applying_bleed"] = 100 }, neighbours: 1);
        Swing(dry, 0);
        dry.Tick(3);
        Assert.Equal(10000, dry.MonsterLife(1));
    }

    [Fact]
    public void Surge_needs_actual_paid_mana_and_expires()
    {
        var s = Strike(0, new() { ["support_arcane_surge_base_duration_ms"] = 8000,
            ["support_arcane_surge_gain_buff_on_%_of_maximum_mana_use_threshold"] = 40 }, manaCost: 200);
        Swing(s, 0);
        Assert.False(s.Surging(1));
        Swing(s, 2);
        Assert.True(s.Surging(3));
        Assert.False(s.Surging(10.1));
    }

    [Fact]
    public void Measuring_motion_never_advances_the_live_walk_or_counts_teleports()
    {
        var walk = new DirectionWalk(10, 10, 10);
        walk.Turn(1, 0, 0);
        Assert.Equal(5, walk.DistanceAt(.5), 6);
        walk.PauseUntil(1);
        Assert.Equal((10, 10), walk.Cell(.5));
        Assert.Equal(0, walk.DistanceAt(.5));
        walk.Place(110, 10, 1);
        Assert.Equal(0, walk.DistanceAt(1.1));
        var blocked = new DirectionWalk(0, 0, 20, (x, y) => x < 1);
        blocked.Turn(1, 0, 0);
        Assert.InRange(blocked.DistanceAt(1), 0, .5);
    }
}
