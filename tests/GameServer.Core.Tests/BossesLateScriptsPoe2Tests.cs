using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The late bosses' scripts on wave 75's framework (PORTING-POE2.md, wave 78): what <c>RegisterLateBosses</c>
/// makes of data/poe2/bosses-late.json.</summary>
public class BossesLateScriptsPoe2Tests
{
    static readonly Poe2Monsters.LevelStats[] Levels =
        [.. Enumerable.Range(1, 100).Select(l => new Poe2Monsters.LevelStats(l, 100 + l * 10, l == 47 ? 116.57 : 10 + l * 2.5, 0, 0, 0, 0))];

    static Poe2BossesLate.Skill Skill(string effect, string active, string? animation = "Melee", int? clip = 2000, int? hit = 900,
        int cooldown = 0, params Poe2BossesLate.StatSet[] sets) =>
        new(effect, 1, active, animation, "clip", clip, hit, cooldown, cooldown > 0 ? 1 : 0,
            sets.Length > 0 ? sets : [new Poe2BossesLate.StatSet(effect, 1, 0)]);

    static Poe2BossesLate.Boss Yama() => new("Metadata/Monsters/YamaBoss/YamaBoss", 1488, "Yama The White",
        [new("G4_4_2", "Halls of the Dead", 47, "act4")], LifeMultiplier: 263, DamageMultiplier: 338, AttackDistance: [5, 16],
        Skills:
        [
            Skill("MeleeAtAnimationSpeedChaos", "melee", clip: null, hit: null),
            Skill("GSYamaChaosCloud", "geometry_spell", "SpellAreaOfEffectChaos", 3800, 1400, 20000,
                new Poe2BossesLate.StatSet("GSYamaChaosCloud", 4.75, 0.0175, new() { ["chaos"] = [0.8, 1.2] })),
            Skill("DTTYamaJumpBackwards", "monster_dodge_target", "DodgeBack", 4100, 940, 15000),
            Skill("EAAYamaTotemRelocate", "empty_action_attack", "SpellProjectileLightning", 1700, null, 10000),
            Skill("GAYamaTotemRelocate", "geometry_attack", null, null, null, 0,
                new Poe2BossesLate.StatSet("GAYamaTotemRelocate", 1, 0, MoreDamagePermyriad: 5000)),
            Skill("YamaTimestopFutureKill", "empty_action_spell", "GroundSlam", 7821, 1531, 40000),
            Skill("GSYamaSummon", "summon_specific_monsters_on_target", "Summon", 2000, 800, 30000,
                new Poe2BossesLate.StatSet("x", 1, 0, Summons: ["Metadata/Monsters/Clone"])),
        ]);

    [Fact]
    public void A_late_boss_gets_its_phases_moves_and_adds()
    {
        var script = InstanceSessionPoe2.LateScript(Yama(), Levels);
        Assert.Equal(["one", "retreating bolts", "clones", "premonition"], script.Phases.Select(p => p.Name));
        Assert.Equal([1.0, 0.85, 0.75, 0.65], script.Phases.Select(p => p.EnterBelow));
        Assert.Equal([("Metadata/Monsters/Clone", 1)], script.Adds);
        var first = script.Phases[0].Moves.ToDictionary(m => m.Effect!);
        Assert.Equal(BossShape.Melee, first["MeleeAtAnimationSpeedChaos"].Shape);
        Assert.Equal(4, first["MeleeAtAnimationSpeedChaos"].Weight);
        Assert.Null(first["MeleeAtAnimationSpeedChaos"].DelaySeconds);      // no clip event: the framework's contact
        var cloud = first["GSYamaChaosCloud"];
        Assert.Equal(BossShape.Custom, cloud.Shape);
        Assert.Equal((20.0, 1.4, 3.8), (cloud.CooldownSeconds, cloud.DelaySeconds!.Value, cloud.ActionSeconds!.Value));
        Assert.DoesNotContain("DTTYamaJumpBackwards", first.Keys);              // the 85 % phase's
        Assert.Contains("DTTYamaJumpBackwards", script.Phases[1].Moves.Select(m => m.Effect));
        Assert.DoesNotContain("YamaTimestopFutureKill", script.Phases[2].Moves.Select(m => m.Effect));
        Assert.Contains("YamaTimestopFutureKill", script.Phases[3].Moves.Select(m => m.Effect));
        var summon = first["GSYamaSummon"];
        Assert.Equal((BossShape.Summon, "Metadata/Monsters/Clone", 30.0), (summon.Shape, summon.Variety, summon.CooldownSeconds));
    }

    [Fact]
    public void An_action_deals_the_hit_it_triggers()
    {
        var script = InstanceSessionPoe2.LateScript(Yama(), Levels);
        var relocate = script.Phases[2].Moves.Single(m => m.Effect == "EAAYamaTotemRelocate");
        Assert.Equal(BossShape.Circle, relocate.Shape);
        Assert.Equal(1.5, relocate.DamageMore);
        var dodge = script.Phases[1].Moves.Single(m => m.Effect == "DTTYamaJumpBackwards");
        Assert.Equal(BossShape.Custom, dodge.Shape);                       // the action alone
    }

    [Fact]
    public void Registration_leaves_other_agents_bosses_alone()
    {
        var r = new BossRegistryPoe2();
        var mine = new BossScriptPoe2();
        r.Add("Metadata/Monsters/YamaBoss/YamaBoss", mine);
        var bosses = new Dictionary<string, Poe2BossesLate.Boss>
        {
            [Yama().Id] = Yama(),
            ["Metadata/Monsters/YamaBoss/YamaBossMAP_"] = Yama() with { Id = "Metadata/Monsters/YamaBoss/YamaBossMAP_" },
        };
        Assert.Equal(1, InstanceSessionPoe2.RegisterLate(r, bosses));
        Assert.Same(mine, r.Find("Metadata/Monsters/YamaBoss/YamaBoss"));
        Assert.Equal(4, r.Find("Metadata/Monsters/YamaBoss/YamaBossMAP_")!.Phases.Count);
    }

    // A session as wave 75's tests set one up: a boss (Beira's variety, level 2) 30 cells from the player.
    const string Beira = "Metadata/Monsters/Hags/UrchinHagBoss";
    static readonly Poe2Monsters.LevelStats Level2 = new(2, 20, 10, 10, 0, 0, 0);
    static readonly Poe2Bosses Table = Poe2Bosses.Parse("""
        {"bosses": [{"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira","areas":[{"area":"G1_2","level":2}],
          "bar":true,"lifeMultiplier":98,"damageMultiplier":133,
          "skills":[{"effect":100,"id":"MeleeAtAnimationSpeedCarrionCrone","active":"melee","castMs":1000,"levels":[[1,500,600]]},
                    {"effect":101,"id":"GSHagFrostCloud","active":"geometry_spell","castMs":1000,"levels":[[1,510,610]],"cooldownMs":20000,"animation":"Spell"}]}]}
        """);
    static readonly Poe2Monsters.Variety BeiraVariety = new(Beira, 237, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"],
        SharedStates: ["boss_life_bar", "first_aggro", "dead"], Name: "Beira", AttackSpeed: 1500, MaximumAttackDistance: 6,
        MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, DamageMultiplier: 133, AttackEffect: 100, AttackLevels: [[1, 500, 600]]);

    [Fact]
    public void A_spell_move_hits_at_its_landing_with_its_level_s_damage()
    {
        var boss = new Poe2BossesLate.Boss(Beira, 237, "Beira", [new("G1_2", "Clearfell", 2, "act4")], DamageMultiplier: 133,
            AttackDistance: [0, 6],
            Skills: [Skill("GSHagFrostCloud", "geometry_spell", "Spell", 3000, 1400, 20000,
                new Poe2BossesLate.StatSet("GSHagFrostCloud", 40, 0.0175, new() { ["cold"] = [0.8, 1.2] }))]);
        var move = Poe2BossesLate.Moves(boss)[0];
        var cloud = InstanceSessionPoe2.LateMove(boss, move, [move], [Level2, Level2 with { Level = 2 }]);
        Assert.NotNull(cloud);

        var attack = Poe2Monsters.AttackOf(BeiraVariety, Level2)!;
        var monster = new Poe2Monster(Beira, 237, 2, new MonsterObjectPoe2(230, 200, 1000, BeiraVariety.Components,
            SharedStates: BeiraVariety.SharedStates, Skills: Poe2Bosses.SkillsFor(Table.Find(Beira)!, 2, attack)), BeiraVariety, Level2, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
            monsters: [monster], random: new Random(1)) { BossTable = Table };
        session.OverrideBoss(Beira, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [cloud!] }] });
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);

        for (double t = 0; t <= 1.3; t += 0.05) session.Tick(t);
        Assert.Equal(5000, session.PlayerLife);                              // the telegraph: nothing yet
        for (double t = 1.35; t <= 2.0; t += 0.05) session.Tick(t);
        var expected = Poe2BossesLate.SpellHit(move, boss, Level2, (attack.MinimumDamage, attack.MaximumDamage))!.Value;
        Assert.InRange(5000 - session.PlayerLife, expected.Min, expected.Max);
    }

    [Fact]
    public void Every_boss_of_the_data_file_gets_a_script_with_moves()
    {
        string root = AppContext.BaseDirectory;
        for (var d = new DirectoryInfo(root); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "GameServer.slnx"))) { root = d.FullName; break; }
        var bosses = Poe2BossesLate.Load(Path.Combine(root, "data", "poe2", "bosses-late.json"));
        if (bosses.Count == 0) return;   // data/ not generated on this machine
        var r = new BossRegistryPoe2();
        int added = InstanceSessionPoe2.RegisterLate(r, bosses);
        Assert.True(added >= bosses.Count * 95 / 100, $"{added} of {bosses.Count}");
        Assert.All(r.Keys, id => Assert.Contains(r.Find(id)!.Phases, p => p.Moves.Count > 0));
        Assert.NotNull(r.Find("Metadata/Monsters/AtlasBosses/DemonClawBoss/DemonClawBoss"));
    }
}
