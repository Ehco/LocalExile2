using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{

    [Fact]
    public void Armour_explosion_only_fires_on_transition_and_can_hit_a_neighbour()
    {
        var s = Strike(0, new() { ["support_armour_explosion"] = 1 }, armour: 9, breakAmount: 3, neighbours: 1);
        Assert.Equal(140, Swing(s));
        Assert.Equal(9960, s.MonsterLife(1));
        Assert.True(s.FullyBroken(0, 2));
        Assert.Equal(125, Swing(s, 2.1));
        Assert.Equal(9960, s.MonsterLife(1));
        Assert.Equal(140, Swing(s, 18));
        Assert.Equal(9920, s.MonsterLife(1));
    }

    [Fact]
    public void No_armour_explosion_for_partial_break_or_a_zero_armour_target()
    {
        foreach (int armour in new[] { 0, 10 })
        {
            var s = Strike(0, new() { ["support_armour_explosion"] = 1 }, armour: armour, breakAmount: 3, neighbours: 1);
            Assert.Equal(100, Swing(s));
            Assert.Equal(10000, s.MonsterLife(1));
        }
    }

    [Fact]
    public void Wildfire_spreads_after_a_delay_from_a_living_source_and_does_not_refresh_itself()
    {
        var s = Strike(100, new() { ["support_ignite_proliferation_radius"] = 15, ["base_chance_to_ignite_%"] = 100 }, neighbours: 1);
        Swing(s, firstHitOnly: true);
        Assert.Equal(10000, s.MonsterLife(1));
        for (int t = 1; t <= 210; t++) s.Tick(1 + t / 30.0);
        Assert.InRange(10000 - s.MonsterLife(1), 1, 100);
        int source = s.MonsterLife(0), other = s.MonsterLife(1);
        s.Tick(15);
        Assert.Equal(other, s.MonsterLife(1));
        Assert.Equal(source, s.MonsterLife(0));
    }

    [Theory]
    [InlineData(0, 140)]
    [InlineData(3, 210)]
    public void Armour_implosion_consumes_an_existing_break_once(int rarity, int extra)
    {
        var s = Strike(0, new(), armour: 9, breakAmount: 10, neighbours: 1, rarity: rarity, second: new()
        {
            ["consume_enemy_fully_broken_armour_to_trigger_armour_implosion"] = 1,
            ["cannot_break_armour"] = 1
        });
        Assert.Equal(100, Swing(s, slot: 1));
        Assert.False(s.FullyBroken(0, 2));
        Assert.Equal(100, Swing(s, 2.1));
        Assert.True(s.FullyBroken(0, 4));
        Assert.Equal(125 + extra, Swing(s, 4.2, slot: 1));
        Assert.Equal(9860, s.MonsterLife(1));
        Assert.False(s.FullyBroken(0, 6.2));
        Assert.Equal(100, Swing(s, 6.3, slot: 1));
        Assert.Equal(9860, s.MonsterLife(1));
    }

    [Theory]
    [InlineData(false, 130, 130)]
    [InlineData(true, 160, 100)]
    public void Impale_extraction_consumes_the_allowed_count_and_an_applying_attack_never_extracts(bool excision, int first, int next)
    {
        var s = Strike(0, new() { ["inflict_impale_X_times_on_hit"] = 1 },
            second: excision ? new() { ["extract_up_to_X_additional_impale_stacks_on_hit"] = 1 } : new());
        Assert.Equal(100, Swing(s));
        Assert.Equal(100, Swing(s, 2.1));
        Assert.Equal(first, Swing(s, 4.2, slot: 1));
        Assert.Equal(next, Swing(s, 6.3, slot: 1));
        Assert.Equal(100, Swing(s, 8.4, slot: 1));
    }

    [Theory]
    [InlineData(0, 160)]
    [InlineData(50, 130)]
    [InlineData(100, 100)]
    public void Impale_adds_only_stored_physical_after_skill_scaling(int fire, int expected)
    {
        var s = Strike(fire, new() { ["inflict_impale_X_times_on_hit"] = 1, ["support_test_damage_+%_final"] = 100 },
            second: new());
        Assert.Equal(200, Swing(s));
        Assert.Equal(expected, Swing(s, 2.1, slot: 1));
    }

    [Fact]
    public void Impales_prioritise_stronger_records_and_stop_at_twenty()
    {
        var stacks = new ImpaleStacks();
        stacks.Add(12, 20);
        stacks.Add(38, 1);
        stacks.Add(1, 3);
        Assert.Equal(20, stacks.Count);
        Assert.Equal(50, stacks.Peek(2));
        stacks.Remove(1);
        Assert.Equal(12, stacks.Peek(1));
        Assert.Equal(19, stacks.Count);
    }

    [Fact]
    public void Poisoned_extraction_bursts_once_and_wounds_expire_individually()
    {
        var s = Strike(0, new() { ["inflict_impale_X_times_on_hit"] = 1, ["base_chance_to_poison_on_hit_%"] = 100 },
            second: new(), neighbours: 1);
        Swing(s, frames: 30);
        Assert.Equal(10000, s.MonsterLife(1));
        Swing(s, 1.1, frames: 30, slot: 1);
        Assert.Equal(9994, s.MonsterLife(1));
        Assert.Equal(1, s.WoundsAt(1, 2.2));
        Assert.Equal(1, s.WoundsAt(0, 2.2));
        Assert.Equal(0, s.WoundsAt(1, 10.5));
    }

    [Theory]
    [InlineData(false, 1, false)]
    [InlineData(true, 1, true)]
    [InlineData(true, 6, false)]
    public void Current_only_visits_other_drenched_targets_while_the_effect_is_active(bool drench, int when, bool extra)
    {
        var trigger = Support(5147, new() { ["base_chance_to_shock_%"] = 100,
            ["support_%_chance_to_trigger_deadly_current_on_shock_or_electrocute"] = 100 });
        var first = Nova("physical", 100, new() { ["skill_base_drench_on_hit_duration_ms"] = drench ? 4000 : 0 });
        var s = TwoSpells(first, Nova("lightning"), trigger, Target(206), Target(212), Target(300));
        Cast(s);
        Assert.Equal(9900, s.MonsterLife(0));
        SecondCast(s, when);
        s.Tick(when + 2);
        Assert.True(s.MonsterShockFactor(0, when + 1) > 1);
        foreach (int i in new[] { 0, 1 })
        {
            int damage = 9800 - s.MonsterLife(i);
            if (extra) Assert.InRange(damage, 1, 14);
            else Assert.Equal(0, damage);
        }
        Assert.Equal(10000, s.MonsterLife(2));
    }

    [Fact]
    public void Drenched_increases_freeze_buildup_only_for_following_hits()
    {
        var first = Nova("physical", 100, new() { ["skill_base_drench_on_hit_duration_ms"] = 4000 });
        var s = TwoSpells(first, Nova("cold", 400), Support(8502, new()), Target(life: 1000));
        Cast(s);
        SecondCast(s, 1);
        Assert.True(s.IsMonsterFrozen(0, 2));
    }

    [Fact]
    public void Death_before_contact_time_prevents_wildfire_spread()
    {
        var s = Strike(100, new() { ["support_ignite_proliferation_radius"] = 15, ["base_chance_to_ignite_%"] = 100 },
            life: 101, neighbours: 1);
        Swing(s);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(10000, s.MonsterLife(1));
    }

    [Fact]
    public void An_impale_is_recorded_before_armour_and_extracted_before_the_next_defence()
    {
        var s = Strike(0, new() { ["inflict_impale_X_times_on_hit"] = 1, ["global_cannot_crit"] = 1 },
            rules: true, armour: 100, second: new() { ["global_cannot_crit"] = 1 });
        Assert.Equal(91, Swing(s));
        Assert.Equal(121, Swing(s, 2.1, slot: 1));
    }

    [Theory]
    [InlineData(true, 1.1, true)]
    [InlineData(true, 5.1, false)]
    [InlineData(false, 1.1, false)]
    public void Bone_shrapnel_trace_requires_a_pinned_kill_and_reports_quarter_life(bool pin, double delay, bool expected)
    {
        const string key = "trigger_bone_shrapnel_explosion_on_killing_pinned_enemy";
        var s = Strike(0, new() { ["support_pin_physical_damage_can_pin"] = pin ? 1 : 0 },
            life: 160, neighbours: 1, second: new() { [key] = 1, ["cannot_pin"] = 1 });
        var dir = Directory.CreateTempSubdirectory("shrapnel-");
        try
        {
            using (var trace = new CombatMeasurementPoe2(dir.FullName, "test", "fixture", new { }))
            {
                s.AttachMeasurement(trace);
                Swing(s, frames: 30);
                Assert.Equal(pin, s.Pinned(0, 1));
                Swing(s, delay, slot: 1);
                Assert.Equal(0, s.MonsterLife(0));
                Assert.Equal(expected ? 9960 : 10000, s.MonsterLife(1));
                Assert.DoesNotContain(key, s.GemModifiers(Id + 1).Unapplied);
            }
            var events = File.ReadLines(Assert.Single(dir.GetFiles()).FullName)
                .Select(line => JsonSerializer.Deserialize<JsonElement>(line))
                .Where(r => r.GetProperty("kind").GetString() == "bone_shrapnel").ToList();
            Assert.Equal(expected ? 1 : 0, events.Count);
            if (expected)
            {
                var data = events[0].GetProperty("data");
                Assert.Equal(160, data.GetProperty("life").GetInt32());
                Assert.Equal(40, data.GetProperty("damage").GetInt32());
                Assert.Equal(1, data.GetProperty("eligible").GetInt32());
            }
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Wet_neighbours_take_only_the_attack_current_and_no_dry_target_is_struck()
    {
        var s = Strike(0, new(), neighbours: 2, ownCooldown: ("skill_base_drench_on_hit_duration_ms", 4000),
            second: new()
            {
                ["base_chance_to_shock_%"] = 100,
                ["non_skill_base_all_damage_%_to_gain_as_lightning"] = 20,
                ["support_%_chance_to_trigger_deadly_current_on_shock_or_electrocute"] = 100
            });
        var hit = Convert.FromHexString("01A500" + Id.ToString("X8") + "0400FF08" + s.MonsterId(1).ToString("X8") + "000000CE000000C8");
        Assert.NotEmpty(s.Handle(hit, 0));
        s.Handle(Release, .01);
        for (int k = 1; k <= 30; k++) s.Tick(k / 30.0);
        Assert.Equal(9900, s.MonsterLife(1));
        Assert.True(s.Drenched(1, 1));
        Swing(s, 1.1, slot: 1);
        Assert.Equal(9880, s.MonsterLife(0));
        Assert.Equal(9860, s.MonsterLife(1));
        Assert.Equal(10000, s.MonsterLife(2));
    }

    [Fact]
    public void Ignites_move_in_half_second_hops_without_spreading_back_or_skipping_a_gap()
    {
        double hit = 0;
        var fresh = Strike(100, new() { ["support_ignite_proliferation_radius"] = 15, ["base_chance_to_ignite_%"] = 100 },
            neighbours: 22);
        var use = Convert.FromHexString("01A500" + Id.ToString("X8") + "0400FF0800001001000000C9000000C8");
        fresh.Handle(use, 0);
        fresh.Handle(Release, .01);
        for (int t = 1; t <= 30 && fresh.MonsterLife(0) == 10000; t++) fresh.Tick(hit = t / 30d);
        Assert.Equal(9900, fresh.MonsterLife(0));
        fresh.Tick(hit + .45);
        Assert.Equal(10000, fresh.MonsterLife(1));
        fresh.Tick(hit + .85);
        Assert.True(fresh.MonsterLife(1) < 10000);
        Assert.Equal(10000, fresh.MonsterLife(22));
        fresh.Tick(hit + 1.35);
        Assert.True(fresh.MonsterLife(22) < 10000);
    }
}
