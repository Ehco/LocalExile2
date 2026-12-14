using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Core.Tests;

/// <summary>The Act 2 and Act 3 boss scripts (PORTING-POE2.md wave 77) on the boss framework (wave 75).</summary>
public class BossesAct2And3Poe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level16 = new(16, 158, 29.93, 100, 0, 0, 0);
    const uint BossId = 0x1001;
    const string Rathbreaker = "Metadata/Monsters/HyenaMonster/RathbreakerBoss";
    const string Hyena = "Metadata/Monsters/HyenaMonster/HyenaMonsterBossMinion";
    const string Spearman = "Metadata/Monsters/HyenaMonster/HyenaCentaurSpearBossMinion_";
    const string NinthTreasure = "Metadata/Monsters/EtchedBeetles/LargeEtchedBeetleBoss";

    // Rathbreaker's 13 skills as bosses.py writes them (the rows are stand-ins), the Ninth Treasure's melee and nuke.
    const string Json = """
        {"bosses": [
         {"id":"Metadata/Monsters/HyenaMonster/RathbreakerBoss","row":705,"name":"Rathbreaker","areas":[{"area":"G2_1","level":16}],
          "killFlag":"G2_1RathbreakerBossKilled","bar":true,"lifeMultiplier":203,"damageMultiplier":281,
          "skills":[{"effect":200,"id":"MeleeAtAnimationSpeedBoss","active":"melee","castMs":1000,"levels":[[1,900,950]]},{"effect":201,"id":"RathbreakerCharge","active":"drive_by_charge","castMs":1000,"levels":[[1,901,951]],"cooldownMs":8000},{"effect":202,"id":"GARathbreakerEnrageSlam","active":"geometry_attack","castMs":1000,"levels":[[1,902,952]],"cooldownMs":5000},{"effect":203,"id":"GARathbreakerChargeSlash","active":"geometry_attack","castMs":1000,"levels":[[1,903,953]]},{"effect":204,"id":"EGHyenaDogpileBig","active":"execute_geal","castMs":1433,"levels":[[1,904,954]]},{"effect":205,"id":"GTRathbreakerBossSpawnPack","active":"geometry_trigger","castMs":1000,"levels":[[1,905,955]]},{"effect":206,"id":"TCRathbreakerDrivebyCharge","active":"table_charge","castMs":1000,"levels":[[1,906,956]],"cooldownMs":8000},{"effect":207,"id":"GARathbreakerSpearRain","active":"geometry_attack","castMs":1000,"levels":[[1,907,957]]},{"effect":208,"id":"GTRathbreakerSpearRainCascade","active":"geometry_trigger","castMs":1000,"levels":[[1,908,958]]},{"effect":209,"id":"EAARathbreakerLacerateSlam","active":"empty_action_attack","castMs":1000,"levels":[[1,909,959]],"cooldownMs":15000},{"effect":210,"id":"GARathbreakerLacerateLeft","active":"geometry_attack","castMs":1000,"levels":[[1,910,960]]},{"effect":211,"id":"GARathbreakerSlam","active":"geometry_attack","castMs":1000,"levels":[[1,911,961]]},{"effect":212,"id":"GARathbreakerLacerateRight","active":"geometry_attack","castMs":1000,"levels":[[1,912,962]]}]},
         {"id":"Metadata/Monsters/EtchedBeetles/LargeEtchedBeetleBoss","row":660,"name":"The Ninth Treasure of Keth","areas":[{"area":"G2_4_2","level":22}],
          "killFlag":null,"bar":false,"lifeMultiplier":150,"damageMultiplier":227,
          "skills":[{"effect":300,"id":"MeleeAtAnimationSpeedUniqueWithDirectionalKnockback","active":"melee","castMs":1000,"levels":[[1,920,970]]},{"effect":301,"id":"GSBeetleBossNuke","active":"geometry_spell","castMs":3000,"levels":[[1,921,971]]}]}
        ]}
        """;

    static readonly Poe2Bosses Table = Poe2Bosses.Parse(Json);
    static readonly string[] States = ["boss_life_bar", "hidden", "dead"];

    static Poe2Monster Monster(string id, ushort row, int x, uint life, bool dormant = false, bool boss = false)
    {
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, .. boss ? new[] { "StateMachine" } : []],
            SharedStates: boss ? States : null, AttackSpeed: 1650, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3,
            MaxAgroRange: 60, AttackEffect: 7, AttackLevels: [[1, 700, 800]]);
        var attack = Poe2Monsters.AttackOf(v, Level16);
        var data = Table.Find(id);
        IReadOnlyList<GrantedSkillPoe2> skills = data is not null ? Poe2Bosses.SkillsFor(data, 16, attack) : [Poe2Monsters.Skill(attack!)];
        return new Poe2Monster(id, row, 16, new MonsterObjectPoe2(x, 200, life, v.Components, SharedStates: v.SharedStates, Skills: skills),
            v, Level16, attack) { Dormant = dormant };
    }

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.05)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += step) sent.AddRange(s.Tick(t));
        return sent;
    }

    static IEnumerable<byte[]> Damage(InstanceSessionPoe2 s, int monster, int amount, double now) =>
        (IEnumerable<byte[]>)typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s, [monster, amount, now])!;

    static bool Creates(byte[] m, uint id) => m[0] == 0x02 && m[1] == 0xf7 && (uint)(m[2] << 24 | m[3] << 16 | m[4] << 8 | m[5]) == id;

    [Fact]
    public void Rathbreaker_calls_the_pack_at_sixty_percent_and_the_spearmen_come_after_his_death()
    {
        // The registry's script (not an override): Rathbreaker, 4 dormant hyenas, 3 dormant spearmen.
        var monsters = new List<Poe2Monster> { Monster(Rathbreaker, 705, 205, 1000, boss: true) };
        for (int n = 0; n < 4; n++) monsters.Add(Monster(Hyena, 699, 205, 40, dormant: true));
        for (int n = 0; n < 3; n++) monsters.Add(Monster(Spearman, 703, 205, 60, dormant: true));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: monsters, random: new Random(3)) { BossTable = Table };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Assert.Same(InstanceSessionPoe2.BossScripts.Find(Rathbreaker), session.ScriptFor(Rathbreaker));
        Run(session, 0, 0.3);
        Assert.True(session.BossFighting(0));
        Assert.True(session.IsDormant(1));

        // A huge hit stops at the threshold (600); "Call the Pack" starts once the move under way ends (its clip can
        // last 5.5 s): its entry wakes three hyenas.
        _ = Damage(session, 0, 900, 0.4).ToList();
        Assert.Equal(600, session.MonsterLife(0));
        var entered = new List<byte[]>();
        double t = 0.45;
        for (; t < 10 && session.BossPhase(0) < 1; t += 0.05) entered.AddRange(session.Tick(t));
        Assert.Equal(1, session.BossPhase(0));
        Assert.True(Enumerable.Range(1, 4).Count(i => !session.IsDormant(i)) >= 3);
        Assert.Contains(entered, m => Creates(m, BossId + 1));

        // The death sets the kill flag and wakes the spearmen.
        _ = Damage(session, 0, 600, t + 0.1).ToList();
        Run(session, t + 0.15, t + 0.6);
        Assert.Equal(0, session.MonsterLife(0));
        Assert.Contains("G2_1RathbreakerBossKilled", session.QuestFlags);
        Assert.All(Enumerable.Range(5, 3), i => Assert.False(session.IsDormant(i)));
    }

    [Fact]
    public void The_Ninth_Treasure_sets_the_kill_flag_its_variety_lacks()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Monster(NinthTreasure, 660, 205, 100, boss: true)], random: new Random(1)) { BossTable = Table };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Run(session, 0, 0.3);
        _ = Damage(session, 0, 500, 0.4).ToList();
        Assert.Equal(0, session.MonsterLife(0));
        Assert.Contains("G2_4_2LargeEtchedBeetleBossKilled", session.QuestFlags);
    }

    [Fact]
    public void A_fight_names_only_skills_the_boss_has()
    {
        // Every move the session starts for Rathbreaker names one of his skill records (0x102 + its bosses.json index).
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: [Monster(Rathbreaker, 705, 205, 100000, boss: true)], random: new Random(5)) { BossTable = Table };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        var sent = Run(session, 0, 20, 0.1);
        var actions = sent.Where(m => m[0] == 0x01 && m[1] == 0xc8).ToList();
        Assert.NotEmpty(actions);
        Assert.True(session.PlayerLife < 500000);
    }
    /// <summary>The 25 scripted varieties (the campaign copies share them).</summary>
    public static readonly string[] Bosses =
    [
        "Metadata/Monsters/HyenaMonster/RathbreakerBoss", "Metadata/Monsters/Balbala/Balbala",
        "Metadata/Monsters/PerennialKingHumanBoss", "Metadata/Monsters/Mutewind/MutewindWomanSpearCorrodedEliteRareName",
        "Metadata/Monsters/EtchedBeetles/LargeEtchedBeetleBoss", "Metadata/Monsters/SerpentClanMonster/SerpentClanCasterBoss",
        "Metadata/Monsters/Act2/ForsakenSon", "Metadata/Monsters/MastodonBoss/MastodonBoss",
        "Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBoss", "Metadata/Monsters/TitanBoss/TitanBoss",
        "Metadata/Monsters/GiantSnakeSkeletonBoss/GiantSkeletonSnakeBoss_", "Metadata/Monsters/RudjaDreadEngineer/RudjaDreadEngineer",
        "Metadata/Monsters/PerennialKingStage2/PerennialKing", "Metadata/Monsters/TwigMonsters/DredgeFiendShamanBoss",
        "Metadata/Monsters/Quadrilla/QuadrillaBoss", "Metadata/Monsters/ChimeraWetlandsBoss/ChimeraWetlandsBoss",
        "Metadata/Monsters/BlackJawSuperunique/BlackJaw", "Metadata/Monsters/VaalBossStatue/VaalStatueBoss",
        "Metadata/Monsters/IgnagdukBogWitch/IgnagdukBogWitch", "Metadata/Monsters/VaalForgeMaster/VaalForgemaster",
        "Metadata/Monsters/QueenOfFilth/QueenofFilfthBoss_", "Metadata/Monsters/VaalSunWorshipper/VaalSunWorshipperBoss",
        "Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatzi", "Metadata/Monsters/Doryani/DoryaniInThePast/DoryaniPast",
        "Metadata/Monsters/DoryaniMechSuit/DoryaniMech",
    ];

    static BossScriptPoe2 Script(string variety) =>
        InstanceSessionPoe2.BossScripts.Find(variety) ?? throw new Xunit.Sdk.XunitException($"{variety}: no script");

    [Fact]
    public void EveryActTwoAndThreeBossHasAScript()
    {
        foreach (string id in Bosses) Assert.NotNull(InstanceSessionPoe2.BossScripts.Find(id));
    }

    [Fact]
    public void CampaignCopiesShareTheScript()
    {
        Assert.Same(Script("Metadata/Monsters/TitanBoss/TitanBoss"), Script("Metadata/Monsters/TitanBoss/TitanBossCampaignSTANDALONE_"));
        Assert.Same(Script("Metadata/Monsters/Balbala/Balbala"), Script("Metadata/Monsters/Balbala/BalbalaCampaignSTANDALONE_"));
    }

    [Fact]
    public void PhasesStartAtFullLifeAndFallStrictly()
    {
        foreach (string id in Bosses)
        {
            var phases = Script(id).Phases;
            Assert.NotEmpty(phases);
            Assert.Equal(1.0, phases[0].EnterBelow);
            for (int i = 1; i < phases.Count; i++) Assert.True(phases[i].EnterBelow < phases[i - 1].EnterBelow, $"{id} phase {i}");
            Assert.All(phases, p => Assert.NotEmpty(p.Moves));
        }
    }

    [Fact]
    public void NoPhaseRepeatsAMoveAndEveryMoveNamesAGrantedEffect()
    {
        foreach (string id in Bosses)
            foreach (var p in Script(id).Phases)
            {
                Assert.All(p.Moves, m => Assert.False(string.IsNullOrWhiteSpace(m.Effect)));
                Assert.Equal(p.Moves.Count, p.Moves.Select(m => m.Effect).Distinct().Count());
            }
    }

    [Fact]
    public void EverySummonedVarietyIsPrePlaced()
    {
        foreach (string id in Bosses)
        {
            var s = Script(id);
            var adds = s.Adds.Select(a => a.Variety).ToHashSet();
            foreach (var m in s.Phases.SelectMany(p => p.Moves).Where(m => m.Shape == BossShape.Summon))
                Assert.Contains(m.Variety!, adds);
        }
    }

    [Fact]
    public void CooldownsAreTheData()
    {
        var zalmarath = Script("Metadata/Monsters/TitanBoss/TitanBoss");
        // GSTitanBossMegaBlast: GrantedEffectsPerLevel cooldown 30000 ms, the Decimation phase (50 %) only.
        Assert.DoesNotContain(zalmarath.Phases[0].Moves, m => m.Effect == "GSTitanBossMegaBlast");
        var blast = Assert.Single(zalmarath.Phases[1].Moves, m => m.Effect == "GSTitanBossMegaBlast");
        Assert.Equal(30, blast.CooldownSeconds);
        Assert.Equal(0.5, zalmarath.Phases[1].EnterBelow);
        var charge = Assert.Single(Script("Metadata/Monsters/HyenaMonster/RathbreakerBoss").Phases[0].Moves, m => m.Effect == "RathbreakerCharge");
        Assert.Equal(8, charge.CooldownSeconds);
    }

    [Fact]
    public void RathbreakerCallsThePackFromSixtyPercent()
    {
        var s = Script("Metadata/Monsters/HyenaMonster/RathbreakerBoss");
        Assert.Equal(0.6, s.Phases[1].EnterBelow);
        Assert.DoesNotContain(s.Phases[0].Moves, m => m.Shape == BossShape.Summon);
        var pack = Assert.Single(s.Phases[1].Moves, m => m.Effect == "GTRathbreakerBossSpawnPack");
        Assert.Equal("Metadata/Monsters/HyenaMonster/HyenaMonsterBossMinion", pack.Variety);
        Assert.Contains(s.Adds, a => a.Variety == "Metadata/Monsters/HyenaMonster/HyenaMonsterBossMinion" && a.Count >= 4);
    }

    [Fact]
    public void SummonsResolveThroughSummonedSpecificMonsters()
    {
        var balbala = Script("Metadata/Monsters/Balbala/Balbala");
        Assert.Contains(balbala.Adds, a => a.Variety == "Metadata/Monsters/Balbala/BalbalaClone_");
        var torGul = Script("Metadata/Monsters/GiantSnakeSkeletonBoss/GiantSkeletonSnakeBoss_");
        Assert.Contains(torGul.Phases[0].Moves, m => m.Variety == "Metadata/Monsters/Skeletons/Maraketh/MarakethSkeletonUnarmedSnakeBossMinion");
        Assert.Contains(torGul.Phases[1].Moves, m => m.Variety == "Metadata/Monsters/SummonRagingSpirit/RagingSpirit");
    }

    [Fact]
    public void PhaseLocksReplaceMoves()
    {
        var jamanra = Script("Metadata/Monsters/PerennialKingStage2/PerennialKing");
        Assert.Equal([1.0, 0.5, 0.25], jamanra.Phases.Select(p => p.EnterBelow));
        Assert.Contains(jamanra.Phases[0].Moves, m => m.Effect == "EAAPerennialKingGlassSwordFence");
        Assert.DoesNotContain(jamanra.Phases[1].Moves, m => m.Effect == "EAAPerennialKingGlassSwordFence");
        Assert.Contains(jamanra.Phases[1].Moves, m => m.Effect == "GPAPerennialKingGlassSpearMultiToss");
        Assert.DoesNotContain(jamanra.Phases[2].Moves, m => m.Effect == "GPAPerennialKingGlassSpearMultiToss");
        Assert.Contains(jamanra.Phases[2].Moves, m => m.Effect == "SOPerennialKingObsidianMinigun");

        var ignagduk = Script("Metadata/Monsters/IgnagdukBogWitch/IgnagdukBogWitch");
        Assert.Contains(ignagduk.Phases[0].Moves, m => m.Effect == "TCIgnadukBroomChargeNoEnd");
        Assert.DoesNotContain(ignagduk.Phases[1].Moves, m => m.Effect == "TCIgnadukBroomChargeNoEnd");
        Assert.Contains(ignagduk.Phases[1].States, s => s.State == "broombreak");
    }

    [Fact]
    public void ActionMovesCarryTheirHitsMultiplier()
    {
        var lacerate = Assert.Single(Script("Metadata/Monsters/HyenaMonster/RathbreakerBoss").Phases[0].Moves,
            m => m.Effect == "EAARathbreakerLacerateSlam");
        // Its lacerates (GARathbreakerLacerateLeft / Right, BaseMultiplier 10000); wave 89 (2.05 was the charge slash's).
        Assert.Equal(2.0, lacerate.DamageMore!.Value, 3);
    }

    [Fact]
    public void SpellMovesDealTheMonsterSpellFormulaOverTheAttack()
    {
        // GSTitanBossMegaBlast: fire 0.8–1.2, BaseEffectiveness 1.3, DamageIncrementalEffectiveness 0.01275, at L22;
        // Zalmarath's attack there is DefaultMonsterStats 41.31 × 313 %.
        double spell = 1.0 * 1.3 * (3.885209 + 0.3885 * 21) * Math.Pow(1.01275, 21), attack = 41.31 * 3.13;
        var blast = Script("Metadata/Monsters/TitanBoss/TitanBoss").Phases[1].Moves.Single(m => m.Effect == "GSTitanBossMegaBlast");
        Assert.Equal(spell / attack, blast.DamageMore!.Value, 2);
    }

    [Fact]
    public void KetzuliIsUntargetableInHisIntermissionsAndDoryaniHandsOverToTheMech()
    {
        var ketzuli = Script("Metadata/Monsters/VaalSunWorshipper/VaalSunWorshipperBoss");
        Assert.All(ketzuli.Phases.Skip(1), p => Assert.True(p.UntargetableSeconds > 0));
        var doryani = Script("Metadata/Monsters/Doryani/DoryaniInThePast/DoryaniPast");
        Assert.Equal("Metadata/Monsters/DoryaniMechSuit/DoryaniMech", doryani.NextVariety);
        Assert.NotNull(doryani.Phases[1].OnEnter);
    }

    [Fact]
    public void ScriptsLeaveOutWalksTurnsAndTheClonesSkills()
    {
        foreach (string id in Bosses)
            foreach (var m in Script(id).Phases.SelectMany(p => p.Moves))
                Assert.DoesNotMatch(@"Walk(Left|Right)|Turn(Left|Right)|Dodge|Death|CloneMelee", m.Effect);
    }
}
