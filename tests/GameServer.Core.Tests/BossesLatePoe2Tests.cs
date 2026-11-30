using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The bosses from Act 4 on (PORTING-POE2.md, wave 78): their numbers against poe2db's resolved values, their
/// moves, lines and rewards, from the shape of data/poe2/bosses-late.json.</summary>
public class BossesLatePoe2Tests
{
    // DefaultMonsterStats rows (data/poe2/default-monster-stats.json) of the levels used.
    static readonly Poe2Monsters.LevelStats L47 = new(47, 2101, 116.57, 6909, 533, 426, 666);
    static readonly Poe2Monsters.LevelStats L74 = new(74, 14887, 279.68, 0, 0, 0, 0);

    static Poe2BossesLate.StatSet Spell(double baseEff, double inc, string type = "chaos", double dot = 0, int more = 0) =>
        new("S", baseEff, inc, new() { [type] = [0.8, 1.2] }, dot > 0 ? new() { [type] = dot } : null, MoreDamagePermyriad: more);

    [Fact]
    public void Spell_damage_matches_poe2db_for_Yama_at_level_47()
    {
        // GSYamaChaosCloud (4.75), GSYamaDelayedEyeBlast (10, 2.5 per minute), GSYamaTimeFreezeSlam (40).
        var cloud = Poe2BossesLate.SpellDamage(Spell(4.75, 0.0175), 47).Single();
        Assert.Equal(183.6, cloud.Min, 0.006 * 183.6);
        Assert.Equal(275.5, cloud.Max, 0.006 * 275.5);
        var eye = Poe2BossesLate.SpellDamage(Spell(10, 0.0175, dot: 2.5), 47).Single();
        Assert.Equal(386.6, eye.Min, 0.006 * 386.6);
        Assert.Equal(335.6, eye.PerSecond, 0.006 * 335.6);
        Assert.Equal(1546, Poe2BossesLate.SpellDamage(Spell(40, 0.0175), 47).Single().Min, 0.006 * 1546);
    }

    [Theory]
    [InlineData(74, 1.0, 0.0175, 91.54, 137.3)]     // MPSDemonClawBossFireball
    [InlineData(68, 1.0, 0.0175, 76.52, 114.8)]
    [InlineData(74, 4.5, 0.0175, 411.9, 617.9)]     // GSDemonClawBossFireballImpact
    [InlineData(74, 200, 0.0175, 18307, 27461)]     // GSDemonClawBossFlameSeedDonutNuke
    [InlineData(74, 1.0, 0.0, 15.59, 23.38)]        // GSDemonClawBossPulsingBallExplosion (no incremental)
    [InlineData(68, 1.0, 0.0, 14.56, 21.84)]
    public void Spell_damage_matches_poe2db_for_the_Arbiter_of_Ash(int level, double baseEff, double inc, double min, double max)
    {
        var d = Poe2BossesLate.SpellDamage(Spell(baseEff, inc, "fire"), level).Single();
        Assert.Equal("fire", d.Type);
        Assert.Equal(min, d.Min, 0.006 * min);
        Assert.Equal(max, d.Max, 0.006 * max);
    }

    [Fact]
    public void More_damage_scales_a_spell()
    {
        double plain = Poe2BossesLate.SpellDamage(Spell(1, 0.0175), 60).Single().Min;
        Assert.Equal(plain * 2.5, Poe2BossesLate.SpellDamage(Spell(1, 0.0175, more: 15000), 60).Single().Min, 1e-6);
    }

    [Fact]
    public void Life_and_attack_are_poe2db_s_before_the_rarity()
    {
        var yama = Boss();
        Assert.Equal(5526, Poe2BossesLate.BaseLife(yama, L47));
        Assert.Equal((315, 473), Poe2BossesLate.AttackHit(yama, L47));
        var arbiter = yama with { LifeMultiplier = 990, DamageMultiplier = 450 };
        Assert.Equal(147381, Poe2BossesLate.BaseLife(arbiter, L74));
        Assert.Equal((1007, 1510), Poe2BossesLate.AttackHit(arbiter, L74));
    }

    static Poe2BossesLate.Skill Skill(string effect, string active, string? animation = "Melee", int? clip = 1866,
        int? hit = 900, int cooldown = 0, params Poe2BossesLate.StatSet[] sets) =>
        new(effect, 1, active, animation, "attack_01", clip, hit, cooldown, cooldown > 0 ? 1 : 0,
            sets.Length > 0 ? sets : [new Poe2BossesLate.StatSet(effect, 1, 0)]);

    static Poe2BossesLate.Boss Boss() => new("Metadata/Monsters/YamaBoss/YamaBoss", 1488, "Yama The White",
        [new("G4_4_2", "Halls of the Dead", 47, "act4")], LifeMultiplier: 263, DamageMultiplier: 338, AttackMs: 1500,
        AttackDistance: [5, 16], DamageSpread: 20, QuestFlag: "G4_4_2YamaKilled", DropDelayMs: 6399,
        Mods: [new("MonsterUniqueT2Boss", new() { ["monster_dropped_item_rarity_+%"] = 1600, ["i_am_boss_of_tier"] = 2 })],
        Skills:
        [
            Skill("MeleeAtAnimationSpeedChaos", "melee"),
            Skill("GSYamaChaosCloud", "geometry_spell", "SpellAreaOfEffectChaos", 2400, 1200, 20000,
                new Poe2BossesLate.StatSet("GSYamaChaosCloud", 4.75, 0.0175, new() { ["chaos"] = [0.8, 1.2] },
                    Shape: new() { ["spell_maximum_action_distance_+%"] = -55, ["active_skill_area_of_effect_radius_+%_final"] = -10 })),
            Skill("YamaSoulrend", "monster_soulrend", "SpellProjectileChaos", null, null, 12500),
            Skill("DTTYamaJumpBackwards", "dash_to_target", "DodgeBack", cooldown: 15000),
            Skill("GAYamaProjectileImpactGround", "geometry_attack", null, null, null),
            Skill("GSYamaBloodSummon", "summon_specific_monsters_on_target", "Summon", cooldown: 30000,
                sets: new Poe2BossesLate.StatSet("x", 1, 0, Summons: ["Metadata/Monsters/Clone"])),
        ],
        Lines:
        [
            new("YamaBoss_SoulRend", [new("YamaBoss_SoulRend_1", "...")]),
            new("YamaBoss_StaffSwipe", [new("YamaBoss_StaffSwipe_1", "...")]),
            new("YamaBoss_CombatEmerge", [new("YamaBoss_CombatEmerge_1", "Who disturbs...")]),
            new("YamaBoss_CombatDefeat", [new("YamaBoss_CombatDefeat_1", "...")]),
            new("YamaBoss_HeavyStun", [new("YamaBoss_HeavyStun_1", "...")]),
        ]);

    [Fact]
    public void Moves_take_their_kind_timing_range_and_adds_from_the_data()
    {
        var moves = Poe2BossesLate.Moves(Boss()).ToDictionary(m => m.Effect);
        var melee = moves["MeleeAtAnimationSpeedChaos"];
        Assert.Equal(Poe2BossesLate.MoveKind.Melee, melee.Kind);
        Assert.Equal((900, 1866, 16), (melee.TelegraphMs, melee.ActionMs, melee.MaxCells));
        var cloud = moves["GSYamaChaosCloud"];
        Assert.Equal(Poe2BossesLate.MoveKind.AreaSpell, cloud.Kind);
        Assert.True(cloud.IsSpell);
        Assert.Equal((1200, 2400, 20000), (cloud.TelegraphMs, cloud.ActionMs, cloud.CooldownMs));
        Assert.Equal(22, cloud.MaxCells);                        // 50 × (1 − 55 %) = 22.5, to even
        Assert.Equal(9, cloud.RadiusCells, 1e-9);                 // 10 × (1 − 10 %)
        var soulrend = moves["YamaSoulrend"];
        Assert.Equal(Poe2BossesLate.MoveKind.Projectile, soulrend.Kind);
        Assert.Equal((500, 1000), (soulrend.TelegraphMs, soulrend.ActionMs));   // no clip: half the default cast
        Assert.Equal(Poe2BossesLate.MoveKind.Dodge, moves["DTTYamaJumpBackwards"].Kind);
        Assert.False(moves["GAYamaProjectileImpactGround"].Selectable);
        Assert.Equal(Poe2BossesLate.MoveKind.Summon, moves["GSYamaBloodSummon"].Kind);
        Assert.Equal(["Metadata/Monsters/Clone"], moves["GSYamaBloodSummon"].Summons);
    }

    [Fact]
    public void Lines_follow_their_move_and_the_fight_s_events()
    {
        var yama = Boss();
        var moves = Poe2BossesLate.Moves(yama).ToDictionary(m => m.Effect);
        Assert.Equal("YamaBoss_SoulRend", moves["YamaSoulrend"].Lines?.Move);
        Assert.Null(moves["MeleeAtAnimationSpeedChaos"].Lines);
        Assert.Equal("YamaBoss_CombatEmerge", Poe2BossesLate.LinesFor(yama, Poe2BossesLate.LineEvent.Engage)?.Move);
        Assert.Equal("YamaBoss_CombatDefeat", Poe2BossesLate.LinesFor(yama, Poe2BossesLate.LineEvent.Death)?.Move);
        Assert.Equal("YamaBoss_HeavyStun", Poe2BossesLate.LinesFor(yama, Poe2BossesLate.LineEvent.HeavyStun)?.Move);
        Assert.Equal(["xesht", "boss", "hand", "slam"], Poe2BossesLate.Words("XeshtBoss_HandSlam"));
    }

    static Poe2BossesLate.Move MoveOf(string effect) =>
        new(Skill(effect, "geometry_attack"), Poe2BossesLate.MoveKind.AreaAttack, true, 0, 500, 1000, 10, 10, 1, false, [], null);

    [Fact]
    public void Phases_hold_moves_back_until_their_threshold()
    {
        var phases = Poe2BossesLate.PhasesOf(Boss());
        Assert.Equal([0.85, 0.75, 0.65], phases.Select(p => p.EnterBelow));
        var timestop = MoveOf("YamaTimestopFutureKill");
        Assert.False(Poe2BossesLate.Usable(timestop, phases, 1.0));
        Assert.False(Poe2BossesLate.Usable(timestop, phases, 0.70));
        Assert.True(Poe2BossesLate.Usable(timestop, phases, 0.65));
        Assert.True(Poe2BossesLate.Usable(MoveOf("GSYamaChaosCloud"), phases, 1.0));
    }

    [Fact]
    public void A_phase_can_lock_the_moves_of_the_one_before()
    {
        var prisoner = Boss() with { Id = "Metadata/Monsters/PrisonerBoss/PrisonerBoss" };
        var phases = Poe2BossesLate.PhasesOf(prisoner);
        var punch = MoveOf("GAPrisonerBossIcePunch");
        var spear = MoveOf("GAPrisonerBossSpearGroundslam");
        var tendrils = MoveOf("EASPrisonerBossBloodTendrils");
        Assert.True(Poe2BossesLate.Usable(punch, phases, 0.9));
        Assert.False(Poe2BossesLate.Usable(spear, phases, 0.9));
        Assert.False(Poe2BossesLate.Usable(punch, phases, 0.4));
        Assert.True(Poe2BossesLate.Usable(spear, phases, 0.4));
        Assert.False(Poe2BossesLate.Usable(tendrils, phases, 0.4));
        Assert.True(Poe2BossesLate.Usable(tendrils, phases, 0.2));
        var arbiter = Poe2BossesLate.PhasesOf(Boss() with { Id = "Metadata/Monsters/AtlasBosses/DemonClawBoss/DemonClawBoss" });
        Assert.True(Poe2BossesLate.Usable(MoveOf("GSDemonClawBossBulletHell"), arbiter, 0.8));
        Assert.False(Poe2BossesLate.Usable(MoveOf("GSDemonClawBossBulletHell"), arbiter, 0.5));
        Assert.True(Poe2BossesLate.Usable(MoveOf("MASDemonClawBossDoubleSlash"), arbiter, 0.5));
        Assert.Empty(Poe2BossesLate.PhasesOf(Boss() with { Id = "Metadata/Monsters/Unknown/NoGuide" }));
        Assert.Equal(3, Poe2BossesLate.PhasesOf(Boss() with { Id = "Metadata/Monsters/YamaBoss/YamaBossMAP_" }).Count);
        Assert.Single(Poe2BossesLate.PhasesOf(Boss() with { Id = "Metadata/Monsters/ChaosGodOwlBoss/IcyOwlBossMap" }));
    }

    [Fact]
    public void The_plan_has_the_guide_s_phases_the_picked_moves_and_the_adds()
    {
        var plan = Poe2BossesLate.Plan(Boss());
        Assert.Equal(["one", "retreating bolts", "clones", "premonition"], plan.Phases.Select(p => p.Name));
        var first = plan.Phases[0].Moves.Select(m => m.Effect).ToList();
        Assert.Contains("MeleeAtAnimationSpeedChaos", first);
        Assert.Contains("GSYamaChaosCloud", first);
        Assert.DoesNotContain("GAYamaProjectileImpactGround", first);   // triggered, not picked
        Assert.DoesNotContain("DTTYamaJumpBackwards", first);           // the 85 % phase's
        Assert.Contains("DTTYamaJumpBackwards", plan.Phases[1].Moves.Select(m => m.Effect));
        Assert.Equal([("Metadata/Monsters/Clone", 1)], plan.Adds);
        Assert.Equal("YamaBoss_CombatEmerge", plan.EngageLines?.Move);
        Assert.Equal(1600, plan.Rewards.ItemRarityPercent);
    }

    [Fact]
    public void A_spell_s_damage_is_a_multiple_of_the_attack_hit()
    {
        var yama = Boss();
        var moves = Poe2BossesLate.Moves(yama).ToDictionary(m => m.Effect);
        // Chaos cloud at L47: 229.5 average over the attack's 394.
        Assert.Equal(229.5 / 394.0, Poe2BossesLate.DamageMore(moves["GSYamaChaosCloud"], yama, L47), 0.005);
        Assert.Equal(1.0, Poe2BossesLate.DamageMore(moves["MeleeAtAnimationSpeedChaos"], yama, L47));
        Assert.Equal(0, Poe2BossesLate.DamageMore(moves["DTTYamaJumpBackwards"], yama, L47));
        Assert.Equal(4, Poe2BossesLate.Weight(moves["MeleeAtAnimationSpeedChaos"]));
        Assert.Equal(2, Poe2BossesLate.Weight(moves["GSYamaChaosCloud"]));
    }

    [Fact]
    public void A_spell_hit_is_scaled_like_the_boss_s_attack()
    {
        var yama = Boss();
        var cloud = Poe2BossesLate.Moves(yama).Single(m => m.Effect == "GSYamaChaosCloud");
        // The session's attack after the unique's −35 % and a 50 % damage scale: 394 × 0.325 ≈ 128 average.
        var hit = Poe2BossesLate.SpellHit(cloud, yama, L47, (102, 154));
        Assert.Equal((60, 89), hit);              // 183.6–275.5 × 128 / 394
        Assert.Null(Poe2BossesLate.SpellHit(Poe2BossesLate.Moves(yama)[0], yama, L47, (102, 154)));
    }

    [Fact]
    public void An_action_takes_the_damage_of_the_hit_it_triggers()
    {
        var relocate = MoveOf("EAAYamaTotemRelocate");
        var hit = new Poe2BossesLate.Move(Skill("GAYamaTotemRelocate", "geometry_attack", null), Poe2BossesLate.MoveKind.AreaAttack,
            false, 0, 500, 1000, 10, 10, 1, false, [], null);
        var other = new Poe2BossesLate.Move(Skill("GAYamaProjectileImpactGround", "geometry_attack", null),
            Poe2BossesLate.MoveKind.AreaAttack, false, 0, 500, 1000, 10, 10, 1, false, [], null);
        Assert.Same(hit, Poe2BossesLate.TriggeredBy(relocate, [relocate, other, hit]));
        Assert.Null(Poe2BossesLate.TriggeredBy(MoveOf("EASSomethingElse"), [other, hit]));
    }

    [Fact]
    public void Rewards_and_tier_come_from_the_boss_s_own_mods()
    {
        var yama = Boss();
        Assert.Equal(2, Poe2BossesLate.Tier(yama));
        var r = Poe2BossesLate.RewardsOf(yama);
        Assert.Equal((1600, 0, 6399, false), (r.ItemRarityPercent, r.ItemQuantityPercent, r.DropDelayMs, r.GuaranteedRare));
        var arbiter = yama with
        {
            Mods =
            [
                new("MonsterUniqueT3Boss", new() { ["monster_dropped_item_rarity_+%"] = 4800, ["i_am_boss_of_tier"] = 3 }),
                new("MonsterMapBossT3", new() { ["monster_dropped_item_rarity_+%"] = 3200, ["monster_dropped_item_quantity_+%"] = 800,
                    ["monster_slain_experience_+%"] = 9000, ["unique_monster_guarantee_one_rare"] = 1 }),
            ],
        };
        var a = Poe2BossesLate.RewardsOf(arbiter);
        Assert.Equal((8000, 800, 9000, true), (a.ItemRarityPercent, a.ItemQuantityPercent, a.ExperiencePercent, a.GuaranteedRare));
        Assert.Equal(3, Poe2BossesLate.Tier(arbiter));
    }

    [Fact]
    public void Map_boss_scaling_is_zero_unless_set()
    {
        var yama = Boss() with { Areas = [new("MapSinkhole", "Sinkhole", 65, "map"), new("G4_4_2", "Halls", 47, "act4")] };
        int life = Poe2BossesLate.MapBossLifePercent;
        try
        {
            Poe2BossesLate.MapBossLifePercent = 0;
            Assert.Equal((1.0, 1.0), Poe2BossesLate.PlacementMore(yama, "MapSinkhole"));
            Poe2BossesLate.MapBossLifePercent = 50;
            Assert.Equal(1.5, Poe2BossesLate.PlacementMore(yama, "MapSinkhole").Life);
            Assert.Equal(1.0, Poe2BossesLate.PlacementMore(yama, "G4_4_2").Life);
        }
        finally { Poe2BossesLate.MapBossLifePercent = life; }
    }

    [Fact]
    public void The_generator_s_json_parses()
    {
        const string json = """
            [{"id": "Metadata/Monsters/Breach/BreachOverseerBoss/ItThatReturned", "row": 1, "name": "Xesht, We That Are One",
              "areas": [{"area": "BreachDomain_01", "name": "Twisted Domain", "level": 79, "kind": "pinnacle"}],
              "lifeMultiplier": 1500, "damageMultiplier": 300, "attackDistance": [0, 20], "bossBar": true,
              "mods": [{"id": "MonsterUniqueT3Boss", "stats": {"i_am_boss_of_tier": 3}}], "sharedStates": ["dead"],
              "skills": [{"effect": "GAXeshtHandSlam", "row": 9, "skill": "geometry_attack", "animation": "Slam",
                          "clip": "slam_01", "clipMs": 3000, "hitMs": 1500, "cooldownMs": 8000, "uses": 1,
                          "sets": [{"id": "GAXeshtHandSlam", "baseEffectiveness": 1, "incrementalEffectiveness": 0,
                                    "moreDamagePermyriad": 5000}]}],
              "lines": [{"move": "XeshtBoss_HandSlam", "lines": [{"id": "XeshtBoss_HandSlam_1", "text": "We watch..."}]}]}]
            """;
        var b = Poe2BossesLate.Parse(json)["metadata/monsters/breach/breachoverseerboss/itthatreturned"];
        Assert.Equal("pinnacle", Poe2BossesLate.KindIn(b, "BreachDomain_01"));
        var slam = Poe2BossesLate.Moves(b).Single();
        Assert.Equal("geometry_attack", slam.Skill.ActiveSkill);
        Assert.Equal(1.5, slam.AttackMore, 1e-9);
        Assert.Equal("XeshtBoss_HandSlam", slam.Lines?.Move);
    }

    [Fact]
    public void Every_boss_of_the_data_file_has_moves_when_the_file_is_there()
    {
        var bosses = Poe2BossesLate.Load(Path.Combine(RepoRoot(), "data", "poe2", "bosses-late.json"));
        if (bosses.Count == 0) return;   // data/ not generated on this machine
        Assert.All(bosses.Values.Where(b => b.Skills is { Length: > 0 }), b => Assert.NotEmpty(Poe2BossesLate.Moves(b)));
        Assert.Contains(bosses.Values, b => b.Name == "The Arbiter of Ash");
        Assert.Contains(bosses.Values, b => b.Areas.Any(a => a.Kind == "trial"));
    }

    static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "GameServer.slnx"))) return d.FullName;
        return Directory.GetCurrentDirectory();
    }
}
