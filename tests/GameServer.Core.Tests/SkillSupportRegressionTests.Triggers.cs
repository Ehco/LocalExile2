using GameServer.Core.World;
using System.Text.Json;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    // Only the rows the synthetic level-one encounters use. No external files required.
    private static Dictionary<(string, int), Poe2Gems.TriggerDamage> SyntheticTriggers() => new()
    {
        [("LivingLightningZapAttack", 1)] = new(1000, 0, 0),
        [("LivingLightningZapSpell", 1)] = new(0, 1, 2),
        [("LivingLightningZapAttackTwo", 1)] = new(1000, 0, 0),
        [("LivingLightningZapSpellTwo", 1)] = new(0, 1, 2),
        [("TriggeredArmourExplosionPlayer", 1)] = new(4000, 0, 0),
        [("TriggeredArmourImplosionPlayer", 1)] = new(14000, 0, 0),
        [("TriggeredStaticShocksPlayer", 1)] = new(0, 10, 10),
        [("TriggeredShockingRiftPlayer", 1)] = new(0, 10, 10),
        [("TriggeredDeadlyCurrentPlayer", 1)] = new(0, 1, 11),
        [("TriggeredDeadlyCurrentAttackPlayer", 1)] = new(4000, 0, 0),
        [("TriggeredImpalingBladePlayer", 1)] = new(11000, 0, 0),
        [("TriggeredVolcanicEruptionPlayer", 1)] = new(2000, 0, 0),
        [("TriggeredSupportDismemberPlayer", 1)] = new(5400, 0, 0),
        [("TriggeredBoneSpirePlayer", 1)] = new(0, 14, 14),
        [("ConcussiveRunesPlayer", 1)] = new(13000, 0, 0),
        [("TriggeredSupportGougePlayer", 1)] = new(2000, 0, 0),
        [("TriggeredIntimidateShockwavePlayer", 1)] = new(4000, 0, 0),
    };

    [Fact]
    public void Absent_child_rows_cannot_generate_a_lightning_beam_or_consume_the_hit()
    {
        var s = Strike(0, new()
        {
            ["supported_skill_triggers_living_lightning_on_dealing_lightning_damage"] = 1,
            ["non_skill_base_all_damage_%_to_gain_as_lightning"] = 20,
            ["never_shock"] = 1
        }, neighbours: 2, includeTriggers: false);
        Assert.Equal(120, Swing(s, frames: 75));
        Assert.Equal(0, s.LivingCount);
        Assert.Equal(10000, s.MonsterLife(1));
        Assert.Equal(10000, s.MonsterLife(2));
    }

    [Fact]
    public void Legacy_gems_have_no_child_damage_and_missing_levels_never_interpolate()
    {
        using var legacy = JsonDocument.Parse("{}");
        Assert.Empty(Poe2Gems.ReadTriggers(legacy.RootElement));
        using var current = JsonDocument.Parse("""
            {"triggerDamage":{"Strike":{"2":{"scale":5700}},"Bolt":{"1":{"min":3,"max":8},"2":{"min":9,"max":7}}}}
            """);
        var rows = Poe2Gems.ReadTriggers(current.RootElement);
        Assert.Equal(2, rows.Count);
        Assert.Equal(5700, rows[("Strike", 2)].Scale);
        Assert.Equal(new Poe2Gems.TriggerDamage(0, 3, 8), rows[("Bolt", 1)]);
        Assert.False(rows.ContainsKey(("Strike", 1)));
        Assert.False(rows.ContainsKey(("Bolt", 2)));
        var gems = new Poe2Gems([], []) { Triggers = rows };
        Assert.Same(rows, gems.WithTags(new Dictionary<int, IReadOnlyList<int>>()).Triggers);
    }
}
