using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Fact]
    public void The_first_hit_can_blind_but_must_not_consume_its_own_conditional_bonus()
    {
        var s = Strike(0, new() { ["blind_on_hit_vs_enemies_on_full_life"] = 1,
            ["support_test_damage_+%_final_vs_blinded_enemies"] = 30 });
        Assert.Equal(100, Swing(s));
        Assert.Equal(130, Swing(s, 2.1));
        Assert.Equal(100, Swing(s, 5.1));
    }

    [Fact]
    public void Blinding_potency_and_the_cannot_flag_apply_to_innate_blind_chance()
    {
        foreach (bool prevent in new[] { false, true })
        {
            var support = Support(4173, new() { ["blind_effect_+%"] = 40,
                ["support_test_damage_+%_final_vs_blinded_enemies"] = 30, ["cannot_inflict_blind"] = prevent ? 1 : 0 });
            var s = Session(Nova("physical", extra: new() { ["global_chance_to_blind_on_hit_%"] = 100 }),
                [support], monsters: [Target()]);
            Cast(s);
            Assert.Equal(100, 10000 - s.MonsterLife(0));
            Assert.Equal(prevent ? 1.0 : 0.72, s.MonsterSight(0, 1.0), 8);
            Assert.Equal(1, s.MonsterSight(0, 5.0));
            Cast(s, 1.1);
            Assert.Equal(prevent ? 200 : 230, 10000 - s.MonsterLife(0));
            Assert.Empty(s.GemModifiers(Id).Unapplied);
        }
    }

    [Fact]
    public void Frozen_enemy_damage_requires_a_preexisting_freeze_and_stops_after_thaw()
    {
        var sup = Support(4990, new() { ["support_morrigans_refuge_damage_+%_final_vs_frozen_enemies"] = 50 });
        var s = Session(Nova("cold", 500), [sup], monsters: [Target(life: 1000)]);
        s.StunBar = true;
        Cast(s);
        Assert.Equal(500, s.MonsterLife(0));
        Assert.True(s.IsMonsterFrozen(0, 1));
        Cast(s, 1.1);
        Assert.Equal(0, s.MonsterLife(0));
        var slower = Session(Nova("cold", 350), [sup,Support(4251, new() {
            ["support_hypothermia_hit_damage_freeze_multiplier_+%_final"] = 50 })], monsters: [Target(life: 1000)]);
        slower.StunBar = true;
        Cast(slower);
        Assert.True(slower.IsMonsterFrozen(0, 1));
        Cast(slower, 1.1);
        Assert.Equal(125, slower.MonsterLife(0));
        var thawed = Session(Nova("cold", 350), [sup,Support(4251, new() {
            ["support_hypothermia_hit_damage_freeze_multiplier_+%_final"] = 50 })], monsters: [Target(life: 1000)]);
        thawed.StunBar = true;
        Cast(thawed);
        Assert.False(thawed.IsMonsterFrozen(0, 6));
        Cast(thawed, 6.1);
        Assert.Equal(300, thawed.MonsterLife(0));
    }

    [Theory]
    [InlineData("bleeding","base_chance_to_inflict_bleeding_%")]
    [InlineData("poisoned","base_chance_to_poison_on_hit_%")]
    public void Conditions_read_existing_ailments_before_the_next_hit(string status, string chance)
    {
        string key = $"support_test_melee_physical_damage_+%_final_vs_{status}_enemies";
        var s = Strike(0, new() { [chance] = 100, [key] = 30 });
        var plain = Strike(0, new() { [chance] = 100 });
        // The previous profile's poison ends after two seconds. Check a hit within both windows.
        Assert.Equal(Swing(plain, frames: 36), Swing(s, frames: 36));
        Assert.True(Swing(s, 1.21) >= Swing(plain, 1.21) + 30);
        // The same delay must stop giving the bonus after either ailment has expired.
        for (int n = 4; n <= 12; n++) { plain.Tick(n); s.Tick(n); }
        Assert.Equal(0, s.MonsterSpellDot(0));
        // Measure the new hit itself. Fractional remainders in later damage-over-time
        // ticks can legitimately differ because the earlier bleeds had different rates.
        Assert.Equal(100, Swing(plain, 12.1, firstHitOnly: true));
        Assert.Equal(100, Swing(s, 12.1, firstHitOnly: true));
        Assert.Equal(plain.MonsterSpellDot(0), s.MonsterSpellDot(0), 7);
    }

    [Fact]
    public void Damage_vs_ignited_checks_the_burn_on_the_hit_monster()
    {
        var s = Session(Nova(), [Support(4100, new() { ["base_chance_to_ignite_%"] = 100,
            ["support_test_damage_+%_final_vs_ignited_enemies"] = 30 })], monsters: [Target()]);
        Cast(s);
        Assert.Equal(20, s.MonsterSpellDot(0), 6);
        Cast(s, 1.1);
        Assert.Equal(26, s.MonsterSpellDot(0), 6);
    }
}
