using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The cast time a player skill's record carries for the client to time its animation (PORTING-POE2.md, "Hit
/// timing from animation data", "The player", *The requested duration*): the client's action asks the animation for
/// virtual_base_spell_cast_time_ms over the cast speed (0x141a48000, 0x141a4e260, 0x141a4e8e0), and for 1.0 s when the
/// stat is 0 (live 2026-12-01: Spark, Unearth and Contagion all at ~0.93 s with the one-frame lead).</summary>
public class PlayerCastTimePoe2Tests
{
    // Spark (gems.json): CastTime 700, a Spell; GEPL / GESSPL rows of level 1.
    static readonly Poe2Gems.Gem Spark = new("Metadata/Items/Gems/SkillGemSpark", 600, "Spark", 1, 300, 100, 3,
        Poe2Gems.SkillKind, 1, 0, 0, 100,
        new Poe2Gems.Effect(25, "SparkPlayer", 2, "spark", "Spark", CastMs: 700, Types: ["Spell", "Projectile"]),
        [new Poe2Gems.Level(1, 1301, [1467, 1507])]);

    static int? Stat(GrantedSkillPoe2 skill, uint key) => skill.Stats?.Where(s => s.Key == key).Select(s => (int?)s.Value).FirstOrDefault();

    [Fact]
    public void A_spell_record_carries_its_cast_time()
    {
        var skill = InstanceGemsPoe2.Skill(Spark, 1, 3)!;

        Assert.Equal(700, Stat(skill, InstanceGemsPoe2.VirtualBaseSpellCastTimeMsStat));
        Assert.Null(Stat(skill, InstanceGemsPoe2.CombinedCastSpeedStat));
        Assert.Null(Stat(skill, InstanceGemsPoe2.CombinedCastSpeedFinalStat));
    }

    [Fact]
    public void The_main_set_override_is_the_base_the_server_times_too()
    {
        var sets = new[] { new Poe2Gems.StatSet("SparkPlayer", [], new Dictionary<string, int> { ["base_spell_cast_time_ms"] = 500 }) };
        var effect = Spark.Effect with { Sets = sets };

        Assert.Equal(500, InstanceSessionPoe2.BaseCastMs(effect, null));
        Assert.Equal([(InstanceGemsPoe2.VirtualBaseSpellCastTimeMsStat, 500)], InstanceGemsPoe2.CastTimeStats(effect, null, new SkillModifiers()));
        Assert.Equal(0.5, InstanceSessionPoe2.ActionSeconds(effect, null, null), 6);
    }

    [Fact]
    public void The_supports_cast_speed_goes_as_the_combined_stats_the_client_reads()
    {
        var m = new SkillModifiers { CastSpeedIncrease = 20, CastSpeedMore = 1.1 * 1.2 };

        Assert.Equal(
            [(InstanceGemsPoe2.VirtualBaseSpellCastTimeMsStat, 700), (InstanceGemsPoe2.CombinedCastSpeedStat, 20),
             (InstanceGemsPoe2.CombinedCastSpeedFinalStat, 32)],
            InstanceGemsPoe2.CastTimeStats(Spark.Effect, null, m));
        // The client's duration: 0.7 / ((1 + 0.20) × (1 + 0.32)) = the server's 0.7 × ActionTimeMultiplier.
        Assert.Equal(0.7 / (1.2 * 1.32), 0.7 * m.ActionTimeMultiplier(attack: false), 6);
    }

    [Fact]
    public void An_attack_carries_no_spell_cast_time()
    {
        var attack = Spark.Effect with { Types = ["Attack", "Projectile"] };
        Assert.Empty(InstanceGemsPoe2.CastTimeStats(attack, null, new SkillModifiers()));
        Assert.Empty(InstanceGemsPoe2.CastTimeStats(Spark.Effect with { Types = ["Spell", "Attack"] }, null, new SkillModifiers()));
    }

    [Fact]
    public void The_main_hand_carries_its_total_base_attack_duration()
    {
        var stats = Poe2StartingSkills.MainHandStats(Poe2Classes.Of(CharacterClass.Witch), null);
        Assert.Contains((Poe2StartingSkills.MainHandTotalBaseAttackDurationMs, Poe2StartingSkills.UnarmedAttackMs), stats);
    }

    [Fact]
    public void Spark_at_its_cast_time_plays_the_750_ms_clip()
    {
        // The Witch's Wand clips: at 0.7 s the 750 ms _02 (contact 386 ms) at rate 750 / 700: 360.27 ms; at the old 1.0 s
        // fallback the 1000 ms _01 (contact 425 ms) at rate 1.
        var clips = Poe2PlayerClips.Parse("""
            {"animations": {"SparkAdditive": [299, true]}, "effects": {"SparkPlayer": "SparkAdditive"},
             "stances": [["Wand", false, null]], "classes": {"Metadata/Characters/Int/IntFour": "IntFour.act"},
             "characters": {"IntFour.act": {"Wand": {"SparkAdditive": 0}}},
             "chains": [[[{"clip": "s|01", "min_duration": 0.8}, {"clip": "s|02", "min_duration": 0.65, "max_duration": 0.8}]]],
             "clips": {"s|01": {"length": 1000, "contact": [425]}, "s|02": {"length": 750, "contact": [386]}}}
            """);
        var (at700, _) = clips.Contact("Metadata/Characters/Int/IntFour", "SparkPlayer", 0, null, 0.7);
        var (at1000, _) = clips.Contact("Metadata/Characters/Int/IntFour", "SparkPlayer", 0, null, 1.0);

        Assert.Equal("s|02", at700!.Clip);
        Assert.Equal(0.36027, at700.Contacts[0], 4);
        Assert.Equal("s|01", at1000!.Clip);
        Assert.Equal(0.425, at1000.Contacts[0], 4);
    }
}
