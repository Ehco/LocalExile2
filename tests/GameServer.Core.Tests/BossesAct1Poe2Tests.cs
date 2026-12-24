using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The Act 1 boss scripts (PORTING-POE2.md, wave 76): every boss registered, its moves among its own variety's
/// GrantedEffects (build 26744644), its phases in order, its quest flags, and the fights run on the framework (Beira's
/// phase 2, Count Geonor's transformation into the Putrid Wolf).</summary>
public class BossesAct1Poe2Tests
{
    // MonsterVarieties.GrantedEffects of each scripted variety, as GrantedEffects Ids (dat.py, build 26744644).
    static readonly Dictionary<string, string[]> Effects = new()
    {
        ["Metadata/Monsters/SwollenMiller/SwollenMillerBoss"] = ["SwollenMillerEmptyActionEngage", "SwollenMillerChargeNear", "SwollenMillerMeleeTrampleCombo", "SwollenMillerMeleeCombo2", "SwollenMillerMeleeSlap", "SwollenMillerMeleeBackhand", "SwollenMillerSlam", "SwollenMillerSlamTriggerGA", "SwollenMillerComboTriggerGA", "SwollenMillerChargeMediumNear", "SwollenMillerChargeFar", "SwollenMillerChargeFootstep", "SwollenMillerChargeTrample", "SwollenMillerChargeEnd", "SwollenMillerBodySlamTriggerGA", "SSMMillerZombieHoardSpawn", "GTSwollenMillerZombieSummon", "TCSwollenMillerCharge", "TCSwollenMillerChargeEnraged"],
        ["Metadata/Monsters/Hags/UrchinHagBoss"] = ["HagBossDetonateDead", "HagBossIceSpear", "HagBossIceShard", "HagBossIceSpearBarrage", "HagBossSummonWolves", "GAHagBossIcicleCleave", "MeleeAtAnimationSpeedUnique", "HagExpandingConeTest", "GSCarrionCroneIceNova", "SOCarrionCroneIceSpike", "GTCarrionCroneIceSpikeField", "GSCarrionCroneSpikeExplode", "SSMCarrionCroneRaiseWolves", "EGCarrionCroneRevive", "GTCarrionCroneWolfSummon", "EGCarrionCroneCorpseDetonate", "MDCarrionCroneWave", "GTCarrionCroneFrostWaves", "GSCarrionCroneWaveDamageShape", "GTCarrionCroneIceSpikeFieldEnemyTargeted", "EGCarrionCroneMinionKill"],
        ["Metadata/Monsters/MudBurrower/MudBurrowerHeadBoss"] = ["MeleeMudBurrowerLeftCleave", "MeleeMudBurrowerRightCleave", "MeleeMudBurrowerBite", "MPAMudBurrowerBloodProj", "MudBurrowerBurrowSpam", "MudBurrowerEpicBurrowNoRetarget", "MudBurrowerGoopGT", "MPAMudBurrowerSprayProj", "GAMudBurrowerBloodProj", "MudBurrowerEpicBurrowTriggerGA", "MudBurrowerMaggotSummon", "MudBurrowerGoopTriggerEG", "MudBurrowerGoopTriggerKnockbackGA", "MPAMudBurrowerGoopSmallBall", "GAMudBurrowerGoopSmallImpact", "MPAMudBurrowerGoopBigBall", "MudBurrowerGoopExplode", "GAMudBurrowerSpraySmallImpact", "GAMudBurrowerDivePush", "GAMudBurrowerHeadSlam", "CGEMudBurrowerVomit", "MPAMudBurrowerVomitProj"],
        ["Metadata/Monsters/MudBurrower/MudBurrowerTailBoss_"] = ["MudBurrowerTailSlamGA", "MudBurrowerTailSweepGA", "MudBurrowerTailSlamFarGA", "MudBurrowerTailSlamAcidGA", "MudBurrowerTailSweepAcidGA", "MudBurrowerTailSlamAcidFarGA", "MudBurrowerTailEmergeSlamTriggerGA", "MudBurrowerTailEmergeSlamTriggerAcidGA", "SSMMudBurrowerGrubs"],
        ["Metadata/Monsters/CarnivorousPlantEater/OldForest/CarnivorousPlantEaterOldForest_"] = ["MeleeAtAnimationSpeedBoss", "GTAzmeriCarnivorousPlantVineCascade", "CarnivorousPlantOrbProjectile", "EASAzmeriCarnivorousPlantScreechVines", "EASCarnivorousPlantBossHammerSlam", "GTCarnivorousPlantBossVolatileTrees", "GAAzmeriCarnivorousPlantVineCascade", "SOCarnivorousPlantBossVolatileTrees", "EASOldForestPlantVolatiles"],
        ["Metadata/Monsters/RustKing/TheRustKingBoss"] = ["RustKingMeleeClawSwipe", "RustKingMeleeWeaponSlash", "RustKingMeleeCombo", "RustKingMeleeComboTriggerGA", "RustKingClawCascadeGA", "RustKingClawCascadeEDS", "RustKingBossSummonSkeleton", "RustKingBossSummonSkeletonsGT", "RustKingHurricaneProjectile", "RustKingHurricaneEAS", "RustKingHurricaneTriggerGS", "RustKingSwordRainEAA", "RustKingSwordRainTriggerGS", "RustKingClawCascadeGTMedium", "RustKingClawCascadeGTFar", "RustKingComboGTNear", "RustKingComboGTMedium", "RustKingComboGTFar", "RustKingClawCascadeEDSMedium", "RustKingClawCascadeEDSFar", "RustKingComboEDSNear", "RustKingComboEDSMedium", "RustKingComboEDSFar", "RustKingComboEDSExtended", "RustKingClawCascadeEAA", "RustKingComboGTExtended", "TBRustKingBeam", "GSRustKingLightningNova"],
        ["Metadata/Monsters/BeehiveBehemoth/FungusBehemoth"] = ["MeleeAtAnimationSpeedUnique", "MMSFungusBehemothProjectile", "EASFungusBehemothBarrage", "EASFungusBehemothBackup", "GPSFungusBehemothTreeTrunk", "FungusBehemothWarpEnemiesToSwamp", "EASFungusBehemothTeleport", "SSMFungusBehemothVine", "SOFungusBehemothSpawnPod", "GSFungusBehemothPodExplosion", "GSFungusBehemothRockSmash", "CGEFungusBehemothCentralGoop"],
        ["Metadata/Monsters/BitterGuy/BitterGuyBoss"] = ["BitterGuyMelee", "BitterGuySlam", "BitterGuySweepMelee", "BitterGuySwipe", "BitterGuySlamBack", "BitterGuyEmptyActionChildSummon", "BitterGuySummonWife", "BitterGuySummonSwarm", "BitterGuyChildFirestormLeft", "BitterGuyChildFirestormRight", "BitterGuyStomp", "CGEBitterGuyColdGroundDegen", "GSBitterGuyStormUp", "GSBitterGuyStormDown", "BitterGuyBrutusSlam", "BitterGuySlamIntro"],
        ["Metadata/Monsters/HusbandMonster/HusbandMonster"] = ["MeleeAtAnimationSpeedBoss", "MPSHusbandMonsterCleaveBalls", "HusbandMonsterBlazingLance", "EASHusbandMonsterConsumeSpirit", "EASHusbandMonsterSpiritExpire", "HusbandMonsterCleave", "HusbandMonsterComboAttack", "HusbandMonsterCleaveEmpowered", "GSHusbandPurge", "EASHusbandCallSpirits", "DTTHusbandDash", "GAHusbandCleaveDash", "GAHusbandDashTrigger"],
        ["Metadata/Monsters/WifeMonster/WifeMonster"] = ["MeleeAtAnimationSpeedUnique", "GSWifeMonsterDelayedBlast", "GSWifeMonsterDelayedBlastLarge", "MMSWifeMonsterSpiritMortar", "WifeMonsterComboAttack", "GTWifeMonsterUnstableProj", "EASWifeMonsterBodySwap", "EASWifeMonsterDelayedBlast", "GSHusbandPurge", "CGEWifeGhostflameBurning", "EASWifeUnstableProjectiles", "EASWifeMonsterBoneWallStorm", "GSWifeMonsterBoneCone", "SSMWifeMonsterBoneWall", "GTWifeMonsterBoneWall", "GTWifeMonsterBoneWallStorm", "GSWifeMonsterBoneStorm", "EASWifeSummon90", "GSWifeBossSlow"],
        ["Metadata/Monsters/CrowBell/CrowBellBoss_"] = ["CrowbellMeleeSwipe", "CrowbellMeleeSlash", "CrowbellMeleeCombo", "CrowbellDoubleSlamEAA", "CrowbellDoubleSlamTriggerGA1", "CrowbellDoubleSlamTriggerGA2", "CrowbellLeapSlam", "CrowbellLeapSlamTriggerGA", "CrowbellBellSlamEAA", "CrowbellBellSlamTriggerGA1", "CrowbellBellSlamTriggerGA2", "CrowbellBellCharge", "CrowbellBellChargeTriggerGA", "CrowbellGrabBellEAS", "CrowbellSmashGateEAS", "CrowbellMeleeBellSwipe", "CrowbellMeleeBellCombo", "CrowbellSmashDoor", "CrowbellSlamWave", "CrowbellSlamWaveEAA", "CrowbellDoubleSlamEAAEnraged", "CrowbellMeleeSwipeEnraged", "CrowbellMeleeSlashEnraged", "CrowbellMeleeComboEnraged", "CrowbellLeapSlamEnraged", "CrowbellDoubleSlamTriggerGA1Enraged", "CrowbellDoubleSlamTriggerGA2Enraged", "CrowbellBellWhirlEAA", "SwollenMillerChargeTrample", "CrowbellUltimateGA", "TCCrowbell", "GACrowbellLeapSlamImpact", "GACrowbellLeapSlamImpactEnraged", "DTTCrowbellLeapSlam", "DTTCrowbellLeapSlamEnraged"],
        ["Metadata/Monsters/VoodooKing/VoodooKingBoss2"] = ["MeleeAtAnimationSpeedUnique", "MPSVoodooKing2SpellProjectile", "GTVoodooKingVineCascade", "GAVoodooKingVineSlam", "EASVoodooKingSummonEffigy", "EASVoodooKingHexNoMovementAllowed", "EASVoodooKingHexNoStandingAllowed", "VoodooKingTeleport", "VoodooKingTeleportFlee", "VoodooKingDashForward", "VoodooKingDashBackward", "VoodooKingDashLeft", "VoodooKingDashRight", "GSVoodooKingRitual", "EASVoodooKingMazePhase", "GAVoodooKingVineCascadeSmall", "GAVoodooKingVineCascadeBig", "VoodooKingPunishment", "EASVoodooKingBecomeATree", "EASVoodooKingReturnFromEdge", "CGEVoodooKing2CorrptedBloodDegen"],
        ["Metadata/Monsters/VoodooKing/VoodooKingBoss3"] = ["MeleeAtAnimationSpeedUnique", "MPSVoodooKing3SpellProjectile", "GAVoodooKingVineSlam", "EASVoodooKingHexNoMovementAllowed", "EASVoodooKingHexNoStandingAllowed", "GPSVoodooKingBugBomb", "VoodooKingPunishment", "EASVoodooKingSummonDeathAuraEffigy", "GSVoodooKingBugBombImpact", "VoodooKingBugRend", "VoodooKingBugRendSingle", "GTVoodooKingSwarmPulse", "SOVoodooKingExplodingPod", "GSVoodooKingSporeExplode", "GTVoodooKingSpores", "CGEVoodooKing2CorrptedBloodDegen", "EASVoodooKingSummonEffigy"],
        ["Metadata/Monsters/GuillotineExecutioner/GuillotineExecutioner"] = ["MAASExecutionerBoss", "MAASExecutionerBossShortRange", "MAASExecutionerBossTriggerSlam", "GAExecutionerMegaSlam", "GAExecutionerSlam", "GAExecutionerGuillitineDrop", "EASExecutionerChangeTo2h", "EAAExecutionerSummonTaunt", "GAExecutionerReverseSlam", "GAExecutioner2H", "EASExecutionerGuillotineDrop", "ExecutionerChannelledSlam", "EASExectionerReturnTo1h", "GAExecutionerSlamAxeImpact", "GAExecutionerSlamAxeMelee", "EAAExecutionerLeapSlam", "ExecutionerGATriggered1", "ExecutionerGATriggered2", "ExecutionerGATriggered3"],
        ["Metadata/Monsters/Gargoyle/GargoyleBoss/ManorGargoyleBoss"] = ["MMSManorGargoyleCandleProjectile", "GTManorGargoyleTriggeredCandleProjectile1", "GAManorGargoyleLeapImpact", "GAManorGargoyleLeapImpactCascade", "DTTManorGargoyleLeapSlam", "GSManorGargoyleFlameBreath", "EASManorGargoyleFlameBreath", "GTManorGargoyleProjectileBarrage", "GTManorGargoyleTriggeredCandleProjectile2", "GTManorGargoyleTriggeredCandleProjectile3", "GTManorGargoyleTriggeredCandleProjectile4", "GTManorGargoyleTriggeredCandleProjectile5", "GSManorGargoyleFlameBreathSelfCircle", "GAManorGargoyleLacerate", "MAASManorGargoyleSweep", "MeleeAtAnimationSpeedFire", "MAASManorGargoyleCleave"],
        ["Metadata/Monsters/Baron/BaronBossHumanForm"] = ["MeleeAtAnimationSpeedBoss", "TCBaronBossHumanImpale", "GABaronHumanEpicThrust", "EAABaronHumanLacerateSlam", "EASBaronBossHumanShapeshiftToWolf", "EASBaronBossHumanShapeshiftFromWolf", "EASBaronBossHumanTransformToCorruptWolf", "MPABaronHumanEpicThrustProj", "GABaronHumanLacerateSlamLeft", "GABaronHumanLacerateSlamRight", "GABaronHumanLacerateSlamSlam", "GTBaronHumanFrostWallL", "GTBaronHumanFrostWallR", "GSBaronBossHumanSwordExplosion", "GSBaronBossHumanSwordExplosionDebuff", "GABaronBossHumanSwordDangerRectangle", "MASBaronBossFrontalChargeCleave", "MASBaronBossBackwardsChargeCleave", "GABaronBossHumanImpalingSword", "CGEBaronBossHumanExpandingSwordZone", "BaronBossShapeShiftToWolf", "BaronBossShapeShiftFromWolf", "EASBaronWolfLeapMid", "EASBaronWolfLeapLong", "EASBaronWolfLeapLong2", "EAABaronWolfBloodBallDash", "EAABaronWolfBloodTeleSlam", "EASBaronWolfWerewolfSummon", "DTTBaronWolfBloodPortalIn", "DTTBaronWolfBloodPortalOut", "GABaronWolfBloodTeleSlam", "GABaronWolfDashDangerRectangle", "MDBaronWolfBloodBurst", "GABaronWolfBloodBurst", "EDABaronWolfBloodBurst"],
        ["Metadata/Monsters/Baron/BaronBossCorruptedWolfForm"] = ["MAASBaronBossSword", "MAASBaronBossMouth", "MAASBaronBossHand", "MAASBaronBoss180Slash", "DTTBaronBossCorruptWolfJump", "GSBaronBossColdBreathChannel", "GTBaronBossIcicles", "EASBaronBossHowlFogFade", "EASBaronCorruptWolfMoonbeams", "EASBaronCorruptWolfMoonbeamsRed", "EAABaronCorruptWolfBloodTeleSlam", "EASBaronBossHowlJumpIn", "TCBaronBossHowlChargeOut", "GABaronBossFogDash", "SOBaronBossIcicles", "GABaronBossIciclesStab", "GSBaronBossIciclesActivate", "GABaronBossCorruptWolfJumpSlash", "GSBaronBossColdBreath", "GSBaronBossColdBreathGround", "GABaronCorruptWolfBloodTeleSlam", "GTBaronCorruptWolfMoonbeams", "GSBaronCorruptWolfMoonbeam", "GTBaronCorruptWolfMoonbeamsRed", "GSBaronCorruptWolfMoonbeamRed", "MPSBaronBossCorruptWolfIceBreath"],
    };

    static Dictionary<string, BossScriptPoe2> Scripts() =>
        Act1BossScripts.All.SelectMany(s => s.Keys.Select(k => (k, s.Script))).ToDictionary(x => x.k, x => x.Script);

    [Fact]
    public void Every_Act_1_boss_of_WorldAreas_and_its_phase_forms_are_scripted()
    {
        // WorldAreas G1_* Bosses_MonsterVarietiesKeys, the King in the Mists (Freythorn) and the phase forms.
        string[] bosses =
        [
            Act1BossScripts.Miller, Act1BossScripts.Beira, Act1BossScripts.Devourer, Act1BossScripts.Brambleghast,
            Act1BossScripts.RustKing, Act1BossScripts.RottenDruid, Act1BossScripts.Lachlann, Act1BossScripts.Draven,
            Act1BossScripts.Asinia, Act1BossScripts.Crowbell, Act1BossScripts.Executioner, Act1BossScripts.Candlemass,
            Act1BossScripts.Geonor, Act1BossScripts.KingInTheMists, Act1BossScripts.KingInTheMistsTreant,
            Act1BossScripts.PutridWolf, Act1BossScripts.DevourerTail,
        ];
        var scripts = Scripts();
        foreach (string id in bosses) Assert.True(scripts.ContainsKey(id), id);
    }

    [Fact]
    public void The_session_registry_holds_every_Act_1_script()
    {
        foreach (var (keys, script) in Act1BossScripts.All)
            foreach (string key in keys) Assert.NotNull(InstanceSessionPoe2.BossScripts.Find(key));
    }

    [Fact]
    public void Every_move_is_one_of_the_varietys_own_effects()
    {
        foreach (var (keys, script) in Act1BossScripts.All)
        {
            var own = Effects[keys[0]];
            foreach (var phase in script.Phases)
                foreach (var move in phase.Moves)
                    Assert.True(own.Contains(move.Effect), $"{keys[0]} phase {phase.Name}: {move.Effect}");
        }
    }

    [Fact]
    public void Phases_start_at_full_life_and_go_down()
    {
        foreach (var (keys, script) in Act1BossScripts.All)
        {
            Assert.NotEmpty(script.Phases);
            Assert.Equal(1.0, script.Phases[0].EnterBelow);
            for (int i = 1; i < script.Phases.Count; i++)
                Assert.True(script.Phases[i].EnterBelow < script.Phases[i - 1].EnterBelow, keys[0]);
            Assert.NotEmpty(script.Phases[0].Moves);
        }
    }

    [Theory]
    [InlineData(Act1BossScripts.Beira, 0.8)]           // maxroll: phase 2 at about 80 %
    [InlineData(Act1BossScripts.Devourer, 0.75)]       // the tail joins at about 75 %
    [InlineData(Act1BossScripts.Draven, 0.75)]         // spirits at about 75 %
    [InlineData(Act1BossScripts.Asinia, 0.75)]
    [InlineData(Act1BossScripts.KingInTheMists, 0.25)] // the treant at 25 %
    [InlineData(Act1BossScripts.Geonor, 0.33)]         // poe2wiki: the Putrid Wolf at 33 %
    public void Phase_thresholds_follow_the_guides(string boss, double threshold) =>
        Assert.Equal(threshold, Scripts()[boss].Phases[1].EnterBelow);

    [Fact]
    public void Summons_name_adds_the_Gateway_places_and_multi_form_fights_their_next_form()
    {
        foreach (var (keys, script) in Act1BossScripts.All)
            foreach (var move in script.Phases.SelectMany(p => p.Moves).Where(m => m.Variety is not null))
                Assert.True(script.Adds.Any(a => a.Variety == move.Variety), $"{keys[0]}: {move.Variety}");
        var scripts = Scripts();
        Assert.Equal(Act1BossScripts.PutridWolf, scripts[Act1BossScripts.Geonor].NextVariety);
        Assert.Equal(Act1BossScripts.KingInTheMistsTreant, scripts[Act1BossScripts.KingInTheMists].NextVariety);
    }

    [Theory]
    [InlineData(Act1BossScripts.Miller, "MillerDefeated")]
    [InlineData(Act1BossScripts.Devourer, "MudBurrowerQuestDefeatedMudBurrower")]
    [InlineData(Act1BossScripts.RustKing, "TreeOfSoulsRedValeBossSlain")]
    [InlineData(Act1BossScripts.Lachlann, "BitterGuyDestroyed")]
    [InlineData(Act1BossScripts.Draven, "BitterGuyHusbandDefeated")]
    [InlineData(Act1BossScripts.Asinia, "BitterGuyWifeDefeated")]
    [InlineData(Act1BossScripts.Crowbell, "EinharCrowbellSlain")]
    [InlineData(Act1BossScripts.KingInTheMistsTreant, "CanopyQuestBossDefeated")]
    [InlineData(Act1BossScripts.Executioner, "ExecutionerSlain")]
    [InlineData(Act1BossScripts.PutridWolf, "IronCountKilled")]
    public void The_quest_flags_the_NPCs_read_are_set_on_death(string boss, string flag) =>
        Assert.Contains(flag, Scripts()[boss].KillFlags);

    // ---- The fights on the framework ----------------------------------------------------------------------------------

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level15 = new(15, 134, 30, 10, 0, 0, 0);

    // Count Geonor and the Putrid Wolf as bosses.py writes them (their melee only), with their kill flags.
    const string Json = """
        {"bosses": [
         {"id":"Metadata/Monsters/Baron/BaronBossHumanForm","row":1542,"name":"Count Geonor","areas":[{"area":"G1_15","level":15}],
          "killFlag":null,"bar":true,"skills":[{"effect":1199,"id":"MeleeAtAnimationSpeedBoss","active":"melee","castMs":1000,"levels":[[1,500,600]]}]},
         {"id":"Metadata/Monsters/Baron/BaronBossCorruptedWolfForm","row":1546,"name":"Geonor, the Putrid Wolf","areas":[],
          "killFlag":"G1_15BaronBossKilled","bar":true,"skills":[{"effect":1301,"id":"MAASBaronBossSword","active":"melee","castMs":1000,"levels":[[1,510,610]]}]},
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":2}],
          "killFlag":"G1_2UrchinHagBossKilled","bar":true,"skills":[{"effect":1198,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,520,620]]}]}
        ]}
        """;

    static readonly Poe2Bosses Table = Poe2Bosses.Parse(Json);

    static Poe2Monster Monster(string id, ushort row, string[] states, int x, uint life, bool dormant = false)
    {
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: states,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 4, MaxAgroRange: 60, AttackEffect: 1,
            AttackLevels: [[1, 500, 600]]);
        var attack = Poe2Monsters.AttackOf(v, Level15);
        var skills = Poe2Bosses.SkillsFor(Table.Find(id)!, 15, attack);
        return new Poe2Monster(id, row, 15, new MonsterObjectPoe2(x, 200, life, v.Components, SharedStates: states, Skills: skills),
            v, Level15, attack) { Dormant = dormant };
    }

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.05)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += step) sent.AddRange(s.Tick(t));
        return sent;
    }

    static IEnumerable<byte[]> Damage(InstanceSessionPoe2 s, int monster, int amount, double now) =>
        ((IEnumerable<byte[]>)typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s, [monster, amount, now])!).ToList();

    static readonly string[] BossBase = ["boss_life_bar", "disable_life_bar", "first_aggro", "dead", "bb_visible", "bb_collidable"];

    // ---- Kills remembered in an area instance --------------------------------------------------------------------------

    // The Red Vale names the Rust King three times, Freythorn both forms of the King in the Mists, "two" two bosses.
    static readonly Poe2Bosses Placed = Poe2Bosses.Parse("""
        {"bosses": [
         {"id":"Metadata/Monsters/RustKing/TheRustKingBoss","row":1,"name":"The Rust King",
          "areas":[{"area":"G1_5","level":5},{"area":"G1_5","level":5},{"area":"G1_5","level":5}],"bar":true,"skills":[]},
         {"id":"Metadata/Monsters/VoodooKing/VoodooKingBoss2","row":2,"name":"The King in the Mists","areas":[{"area":"G1_12","level":12}],"bar":true,"skills":[]},
         {"id":"Metadata/Monsters/VoodooKing/VoodooKingBoss3","row":3,"name":"The King in the Mists","areas":[{"area":"G1_12","level":12},{"area":"two","level":1}],"bar":true,"skills":[]},
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":4,"name":"Beira of the Rotten Pack","areas":[{"area":"two","level":1}],"bar":true,"skills":[]}
        ]}
        """);

    static readonly (int X, int Y, float Angle)[] Rooms = [(300, 200, 0f), (600, 250, 1f), (900, 300, 2f)];

    [Fact]
    public void The_Red_Vale_remembers_each_of_its_three_Rust_Kings_by_itself()
    {
        var kills = new Poe2BossKills();

        var (session, kings) = Enter("a");
        Assert.Equal(Rooms, kings);
        Kill(session, 1);

        // Back twice: the other two, each in its own room, and none in the middle one.
        for (int visit = 0; visit < 2; visit++)
        {
            (session, kings) = Enter("a");
            Assert.Equal([Rooms[0], Rooms[2]], kings);
        }
        Kill(session, 1);
        Assert.Equal([Rooms[0]], Enter("a").Kings);
        Kill(session, 0);
        Assert.Empty(Enter("a").Kings);
        // Another instance has its own three.
        Assert.Equal(Rooms, Enter("b").Kings);

        // An entry as the Gateway makes it: the bosses placed, the monsters made of them and a session that reports kills.
        (InstanceSessionPoe2 Session, IEnumerable<(int, int, float)> Kings) Enter(string instance)
        {
            var variety = new Poe2Monsters.Variety(Act1BossScripts.RustKing, 1, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"],
                SharedStates: [.. BossBase, "pre_emerge_hidden"], AttackSpeed: 1500, MaximumAttackDistance: 6, MaxAgroRange: 60);
            var monsters = Poe2Monsters.InArea(Placed.Place("G1_5", [], Rooms, kills.In(instance)),
                new Dictionary<string, Poe2Monsters.Variety> { [variety.Id] = variety }, 15, [], []);
            var entered = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
                monsters: monsters, random: new Random(1)) { BossTable = Placed, OnBossKilled = boss => kills.Add(instance, boss) };
            entered.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
            return (entered, monsters.Select(m => (m.Object.GridX, m.Object.GridY, m.Object.Rotation)));
        }

        void Kill(InstanceSessionPoe2 at, int king)
        {
            Damage(at, king, 1_000_000, 0.1);
            Assert.Equal(0, at.MonsterLife(king));
            Assert.Contains("TreeOfSoulsRedValeBossSlain", at.QuestFlags);
        }
    }

    [Fact]
    public void A_boss_without_a_spot_takes_a_killed_ones_and_the_others_keep_theirs()
    {
        const string First = Act1BossScripts.KingInTheMists, Second = Act1BossScripts.KingInTheMistsTreant;

        // One spot: the second form stands there once the first is dead (left before it fell), until it is killed too. It
        // dies as the monster the first one hands over to, which has no placement: its variety is remembered.
        Assert.Equal([(First, 300)], In("G1_12", 1));
        Assert.Equal([(Second, 300)], In("G1_12", 1, First + "#1"));
        Assert.Empty(In("G1_12", 1, First + "#1", Second));
        // A spot for each: the second one stays at its own.
        Assert.Equal([(Second, 300), (Act1BossScripts.Beira, 600)], In("two", 3));
        Assert.Equal([(Act1BossScripts.Beira, 600)], In("two", 3, Second + "#1"));
        // No Rust King moves into a dead one's room.
        Assert.Equal([(Act1BossScripts.RustKing, 600)], In("G1_5", 2, Act1BossScripts.RustKing + "#1"));
        // A kill named by the variety leaves out every one.
        Assert.Empty(In("G1_5", 3, Act1BossScripts.RustKing));

        static IEnumerable<(string, int)> In(string area, int spots, params string[] killed) =>
            Placed.Place(area, [], Rooms.Take(spots), killed.ToHashSet()).Select(o => (o.Type, o.X));
    }

    [Fact]
    public void A_boss_the_level_places_is_not_added_and_uses_no_spot()
    {
        Poe2Areas.PlacedObject[] level = [new(Act1BossScripts.KingInTheMistsTreant, null, null, 50, 60, 0)];
        Assert.Equal([(50, null), (300, Act1BossScripts.Beira + "#1")], Placed.Place("two", level, Rooms, new HashSet<string>()).Select(o => (o.X, o.Placement)));
        Assert.Same(level, Placed.Place("elsewhere", level, Rooms, new HashSet<string>()));
    }

    // Ogham Manor as bosses.py writes it (by variety row: both forms of Geonor before Candlemass) and as the level places
    // its two boss rooms' minimap icons: Candlemass's first.
    static readonly Poe2Bosses Manor = Poe2Bosses.Parse("""
        {"bosses": [
         {"id":"Metadata/Monsters/Baron/BaronBossHumanForm","row":1,"name":"Count Geonor","areas":[{"area":"G1_15","level":15}],"bar":true,"skills":[]},
         {"id":"Metadata/Monsters/Baron/BaronBossCorruptedWolfForm","row":2,"name":"Geonor, the Putrid Wolf","areas":[{"area":"G1_15","level":15}],
          "killFlag":"G1_15BaronBossKilled","bar":true,"skills":[]},
         {"id":"Metadata/Monsters/Gargoyle/GargoyleBoss/ManorGargoyleBoss","row":3,"name":"Candlemass, the Living Rite","areas":[{"area":"G1_15","level":15}],
          "killFlag":"G1_15ManorGargoyleBossKilled","bar":true,"skills":[]}
        ]}
        """);

    static readonly Poe2Areas.PlacedObject[] ManorIcons =
    [
        new("Metadata/Monsters/Gargoyle/GargoyleBoss/Objects/BossRoomMinimapIcon", null, null, 800, 2000, 0),
        new("Metadata/Chests/Chest1", null, null, 10, 10, 0),
        new("Metadata/Monsters/Baron/Objects/BossRoomMinimapIcon", null, null, 2500, 300, 0),
    ];

    static readonly (int X, int Y, float Angle)[] ManorRooms = [(800, 2000, 0), (2500, 300, 0)];

    [Fact]
    public void Each_Ogham_Manor_boss_stands_in_its_own_room_and_the_wolf_only_comes_from_Geonor()
    {
        const string Geonor = Act1BossScripts.Geonor, Wolf = Act1BossScripts.PutridWolf, Candlemass = Act1BossScripts.Candlemass;
        (string, int)[] both = [(Geonor, 2500), (Candlemass, 800)];

        Assert.Equal(both, In());
        // Candlemass dead: the wolf does not move into its room.
        Assert.Equal([(Geonor, 2500)], In(Candlemass + "#1"));
        // Geonor and the wolf dead: Candlemass stays where it was.
        Assert.Equal([(Candlemass, 800)], In(Geonor + "#1", Wolf));
        Assert.Empty(In(Geonor + "#1", Wolf, Candlemass + "#1"));

        static IEnumerable<(string, int)> In(params string[] killed) =>
            Manor.Place("G1_15", ManorIcons, ManorRooms, killed.ToHashSet()).Skip(ManorIcons.Length).Select(o => (o.Type, o.X));
    }

    [Fact]
    public void A_room_no_boss_of_the_area_belongs_to_is_anyones()
    {
        // Doryani's room names another Doryani, the Karui captains' an area folder, and a folder is not the start of
        // another's name: the first boss listed takes it, as it does a room's own point, which has no icon.
        foreach (string icon in new[] { "Doryani/TrueDoryani/objects", "Gargoyle/Gargoyle/Objects" })
        {
            Poe2Areas.PlacedObject[] level = [new($"Metadata/Monsters/{icon}/BossRoomMinimapIcon", null, null, 70, 80, 0)];
            Assert.Equal([(Act1BossScripts.Geonor, 70)], In(level, (70, 80, 0)));
        }
        Assert.Equal([(Act1BossScripts.Geonor, 5)], In([], (5, 6, 0)));

        static IEnumerable<(string, int)> In(Poe2Areas.PlacedObject[] level, params (int X, int Y, float Angle)[] spots) =>
            Manor.Place("G1_15", level, spots, new HashSet<string>()).Skip(level.Length).Select(o => (o.Type, o.X));
    }

    [Fact]
    public void Without_the_fights_each_Ogham_Manor_rooms_shortcut_gives_its_own_bosss_flags()
    {
        // Game_POE2_QUEST_KILLS: Geonor's own form sets no flag, so his room gives the wolf's, never Candlemass's.
        var flagged = Manor.InArea("G1_15").Where(b => b.KillFlag is not null).ToList();
        Assert.Equal([(Act1BossScripts.PutridWolf, 2500), (Act1BossScripts.Candlemass, 800)],
            Poe2Bosses.Assign(flagged, ManorRooms, ManorIcons).Select(a => (a.Boss.Id, a.Spot!.Value.X)));
    }

    [Fact]
    public void The_wolfs_death_finishes_Geonor_too_and_he_is_not_there_again()
    {
        var kills = new Poe2BossKills();
        var session = GeonorAndWolf(boss => kills.Add("a", boss));
        Run(session, 0, 0.3);
        Damage(session, 0, 8000, 0.4);
        Run(session, 0.45, 4);
        Assert.False(session.IsDormant(1));
        // The transformation is no kill: leaving now, the fight starts again with him.
        Assert.Empty(kills.In("a"));
        Assert.DoesNotContain(session.QuestFlags, f => f.Contains("Killed"));

        Damage(session, 1, 9000, 4.2);
        Run(session, 4.25, 9);
        Damage(session, 1, 20000, 9.1);
        Assert.Equal(0, session.MonsterLife(1));

        Assert.True(kills.In("a").SetEquals([Act1BossScripts.Geonor + "#1", Act1BossScripts.PutridWolf]));
        Assert.Equal([Act1BossScripts.Candlemass],
            Manor.Place("G1_15", ManorIcons, ManorRooms, kills.In("a")).Skip(ManorIcons.Length).Select(o => o.Type));

    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_the_wolfs_death_nothing_brings_Geonor_back(bool dies)
    {
        var reported = new List<string>();
        var session = GeonorAndWolf(reported.Add);
        Run(session, 0, 0.3);
        Damage(session, 0, 8000, 0.4);
        Run(session, 0.45, 4);
        Damage(session, 1, 9000, 4.2);
        Run(session, 4.25, 9);
        Damage(session, 1, 20000, 9.1);

        // A later death in the instance (to Candlemass), or the way out of his arena for longer than its reset takes.
        if (dies) DieAndResurrect(session, 20);
        else
        {
            session.Walk.Place(400, 200, 20);
            Run(session, 20, 20 + Act1BossScripts.GeonorScript.Arena!.ResetAfterSeconds + 1);
        }
        session.Walk.Place(200, 200, 30);
        Run(session, 30, 35);

        Assert.Equal((0, 0), (session.MonsterLife(0), session.MonsterLife(1)));
        Assert.Equal(1, session.BossStateValue(0, "removed"));
        Assert.Equal(0, session.BossStateValue(0, "boss_life_bar"));
        Damage(session, 0, 1_000_000, 35.1);
        Assert.Equal(2, reported.Count);
    }

    [Fact]
    public void Dying_to_the_wolf_starts_the_fight_again_with_Geonor_and_the_second_win_counts_once()
    {
        var reported = new List<string>();
        var session = GeonorAndWolf(reported.Add);
        Run(session, 0, 0.3);
        Damage(session, 0, 8000, 0.4);
        Run(session, 0.45, 8);
        Damage(session, 1, 1000, 8.1);
        Assert.Equal(11000, session.MonsterLife(1));

        var back = DieAndResurrect(session, 9);
        Assert.Single(back, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1002)));
        Assert.Single(back, m => Creates(m, 0x1001));                      // his object again, where he started
        Assert.Equal((205, 200), session.MonsterCell(0, 9.01));
        Assert.False(session.IsDormant(0));
        Assert.False(session.BossFighting(0));
        Assert.True(session.IsDormant(1));
        Assert.Equal(9000, session.MonsterLife(0));
        Assert.Equal(0, session.BossStateValue(0, "removed"));
        Assert.Empty(reported);

        // The second attempt: Geonor alone, then the wolf at full life.
        Run(session, 9.05, 12);
        Assert.True(session.BossFighting(0));
        Assert.True(session.IsDormant(1));
        Damage(session, 0, 8000, 12.1);
        Assert.Equal(2970, session.MonsterLife(0));
        Run(session, 12.15, 16);
        Assert.Equal(1, session.BossStateValue(0, "removed"));
        Assert.False(session.IsDormant(1));
        Assert.Equal(12000, session.MonsterLife(1));
        Assert.DoesNotContain("IronCountKilled", session.QuestFlags);
        Damage(session, 1, 9000, 16.1);
        Run(session, 16.15, 21);
        Damage(session, 1, 20000, 21.1);

        Assert.Equal(0, session.MonsterLife(1));
        Assert.Contains("G1_15BaronBossKilled", session.QuestFlags);
        Assert.Contains("IronCountKilled", session.QuestFlags);
        Assert.Equal(2, reported.Distinct().Count());
        Assert.Equal(2, reported.Count);
    }

    // The player killed outright, then Resurrect at Checkpoint.
    static bool Creates(byte[] m, uint id) => m.Length > 6 && m[..6].SequenceEqual(InstanceProtocolPoe2.CreateObject(id, 0, [])[..6]);

    static List<byte[]> DieAndResurrect(InstanceSessionPoe2 session, double now)
    {
        typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(session, 0);
        var sent = session.Handle(Convert.FromHexString("006C0000"), now).ToList();
        Assert.True(session.PlayerLife > 0);
        return sent;
    }

    [Fact]
    public void The_King_in_the_Mists_is_finished_with_his_treant_and_not_there_again()
    {
        const string King = Act1BossScripts.KingInTheMists, Treant = Act1BossScripts.KingInTheMistsTreant;
        var kills = new Poe2BossKills();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Form(King, false) with { Placement = King + "#1" }, Form(Treant, true)], random: new Random(1))
            { BossTable = Placed, OnBossKilled = boss => kills.Add("a", boss) };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        for (double t = 0; t < 60 && session.IsDormant(1); t += 2)
        {
            Run(session, t, t + 1.9);
            Damage(session, 0, 9000, t + 1.95);
        }
        Assert.False(session.IsDormant(1));
        Assert.True(session.MonsterLife(0) > 0);
        Assert.Empty(kills.In("a"));

        for (double t = 60; t < 120 && session.MonsterLife(1) > 0; t += 2)
        {
            Run(session, t, t + 1.9);
            Damage(session, 1, 50000, t + 1.95);
        }

        Assert.Equal((0, 0), (session.MonsterLife(0), session.MonsterLife(1)));
        Assert.True(kills.In("a").SetEquals([King + "#1", Treant]));
        Assert.Empty(Placed.Place("G1_12", [], Rooms.Take(1), kills.In("a")));

        static Poe2Monster Form(string id, bool dormant)
        {
            var v = new Poe2Monsters.Variety(id, 1, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: BossBase,
                AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 4, MaxAgroRange: 60, AttackEffect: 1, AttackLevels: [[1, 500, 600]]);
            return new Poe2Monster(id, 1, 12, new MonsterObjectPoe2(205, 200, 9000, v.Components, SharedStates: BossBase), v, Level15,
                Poe2Monsters.AttackOf(v, Level15)) { Dormant = dormant };
        }
    }

    [Fact]
    public void Leaving_the_arena_for_long_while_the_wolf_lives_puts_Geonor_back()
    {
        var reported = new List<string>();
        var session = GeonorAndWolf(reported.Add);
        Run(session, 0, 0.3);
        Damage(session, 0, 8000, 0.4);
        Run(session, 0.45, 8);
        Assert.Equal((true, false), (session.IsDormant(0), session.IsDormant(1)));

        session.Walk.Place(400, 200, 8);
        var back = Run(session, 8.05, 8 + Act1BossScripts.PutridWolfScript.Arena!.ResetAfterSeconds + 2);

        Assert.Single(back, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1002)));
        Assert.Single(back, m => Creates(m, 0x1001));
        Assert.Equal((false, true), (session.IsDormant(0), session.IsDormant(1)));
        Assert.Equal(9000, session.MonsterLife(0));
        Assert.False(session.BossFighting(0));
        Assert.Equal((0, 0), (session.BossStateValue(0, "removed"), session.BossStateValue(0, "boss_life_bar")));
        Assert.Empty(reported);
    }

    // Count Geonor as Place names him, with his wolf kept back.
    static InstanceSessionPoe2 GeonorAndWolf(Action<string>? killed = null)
    {
        string[] human = [.. BossBase, "sitting", "big_wolf_time", "seen_intro", "seen_phase_change", "removed"];
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Monster(Act1BossScripts.Geonor, 1542, human, 205, 9000) with { Placement = Act1BossScripts.Geonor + "#1" },
                Monster(Act1BossScripts.PutridWolf, 1546, [.. BossBase], 205, 12000, dormant: true)],
            random: new Random(1)) { BossTable = Table, OnBossKilled = killed };
        session.OverrideBoss(Act1BossScripts.Geonor, Act1BossScripts.GeonorScript);
        session.OverrideBoss(Act1BossScripts.PutridWolf, Act1BossScripts.PutridWolfScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void Count_Geonor_turns_into_the_Putrid_Wolf_at_a_third_of_his_life_and_its_death_ends_the_fight()
    {
        var session = GeonorAndWolf();
        Assert.Equal(1, session.BossStateValue(0, "sitting"));

        Run(session, 0, 0.3);
        Assert.True(session.BossFighting(0));
        Assert.Equal(0, session.BossStateValue(0, "sitting"));
        Assert.Equal(1, session.BossStateValue(0, "boss_life_bar"));

        // A huge hit stops at 33 % (2970); at his next decision he transforms.
        Damage(session, 0, 8000, 0.4);
        Assert.Equal(2970, session.MonsterLife(0));
        var turned = Run(session, 0.45, 4);
        // His object goes (0x2fa, once), so the client has only the wolf to aim at.
        Assert.Single(turned, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1001)));
        Assert.True(session.IsDormant(0));
        Assert.Equal(1, session.BossPhase(0));
        Assert.Equal(1, session.BossStateValue(0, "removed"));
        Assert.Equal(0, session.BossStateValue(0, "boss_life_bar"));
        Assert.Equal(1, session.BossStateValue(0, "disable_life_bar"));    // what hides it; only the wolf's bar is left
        Assert.False(session.IsDormant(1));
        Assert.Equal((1, 0), (session.BossStateValue(1, "boss_life_bar"), session.BossStateValue(1, "disable_life_bar")));
        Assert.Equal(12000, session.MonsterLife(1));
        Assert.Empty(Damage(session, 0, 1000, 4.1));                       // the Count is gone: nothing to hit
        Assert.False(session.BossStateValue(0, "dead") == 1);              // and he did not die

        // The wolf's death: its MonsterVarieties kill flag and the quest's.
        // The wolf's Blood Moon at half life (entered once its move in progress is over), then the kill.
        Damage(session, 1, 9000, 4.2);
        Assert.Equal(6000, session.MonsterLife(1));
        Run(session, 4.25, 9);
        Assert.Equal(1, session.BossPhase(1));
        Damage(session, 1, 20000, 9.1);
        Assert.Equal(0, session.MonsterLife(1));
        Assert.Contains("G1_15BaronBossKilled", session.QuestFlags);
        Assert.Contains("IronCountKilled", session.QuestFlags);
    }

    [Fact]
    public void Count_Geonor_starts_his_fight_with_BossBases_starting_effect_which_plays_his_intro_line()
    {
        // bosses.py's Count Geonor: his melee, then BossBase.ot's starting effect (his .ot's on_effect_start_CTS1BossFightStart
        // queues Count_NoNooseThisTime). He is created standing (MonsterVarieties Stance ""), so only his script sends it.
        var table = Poe2Bosses.Parse("""
            {"bosses": [
             {"id":"Metadata/Monsters/Baron/BaronBossHumanForm","row":1542,"name":"Count Geonor","areas":[{"area":"G1_15","level":15}],
              "killFlag":null,"bar":true,"skills":[{"effect":1199,"id":"MeleeAtAnimationSpeedBoss","active":"melee","castMs":1000,"levels":[[1,500,600]]},
               {"effect":2735,"id":"CTS1BossFightStart","active":"change_to_stance1","castMs":1000,"levels":[[1,22701,28137]],"starting":true}]}
            ]}
            """);
        string[] human = [.. BossBase, "sitting", "big_wolf_time", "seen_intro", "seen_phase_change", "removed"];
        var v = new Poe2Monsters.Variety(Act1BossScripts.Geonor, 1542, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: human,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 4, MaxAgroRange: 60, AttackEffect: 1, AttackLevels: [[1, 500, 600]]);
        var attack = Poe2Monsters.AttackOf(v, Level15);
        var geonor = new Poe2Monster(Act1BossScripts.Geonor, 1542, 15, new MonsterObjectPoe2(205, 200, 9000, v.Components, SharedStates: human,
            Skills: Poe2Bosses.SkillsFor(table.Find(Act1BossScripts.Geonor)!, 15, attack)), v, Level15, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [geonor], random: new Random(1)) { BossTable = table };
        session.OverrideBoss(Act1BossScripts.Geonor, Act1BossScripts.GeonorScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        var start = Run(session, 0, 0.1);

        Assert.True(session.BossFighting(0));
        uint skill = table.Find(Act1BossScripts.Geonor)!.SkillId(InstanceSessionPoe2.IntroStanceEffect)!.Value;
        Assert.Equal(0x103u, skill);   // after his own skill (0x102)
        Assert.Contains(start, m => m.SequenceEqual(InstanceSkillsPoe2.ActionStarted(0x1001, 205, 200, 205, 200, skill,
            InstanceSessionPoe2.MonsterActionFlags)));
        Assert.Equal(0, session.BossStateValue(0, "sitting"));
    }

    [Fact]
    public void An_intro_effect_the_boss_does_not_have_is_not_sent_as_its_first_skill()
    {
        // The test table's Count Geonor has his melee only: no action may name 0x102 (the melee) as the intro.
        string[] human = [.. BossBase, "sitting", "big_wolf_time", "seen_intro", "seen_phase_change", "removed"];
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Monster(Act1BossScripts.Geonor, 1542, human, 230, 9000)], random: new Random(1)) { BossTable = Table };
        session.OverrideBoss(Act1BossScripts.Geonor, Act1BossScripts.GeonorScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        var start = Run(session, 0, 0.1);

        Assert.True(session.BossFighting(0));
        Assert.DoesNotContain(start, m => m.SequenceEqual(InstanceSkillsPoe2.ActionStarted(0x1001, 230, 200, 230, 200, 0x102,
            InstanceSessionPoe2.MonsterActionFlags)));
    }

    static InstanceSessionPoe2 BeiraWith(BossMovePoe2 move, int bossX)
    {
        string[] states = [.. BossBase, "generic1", "intro", "raising_wolves"];
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Monster(Act1BossScripts.Beira, 237, states, bossX, 1000)], random: new Random(1)) { BossTable = Table };
        session.OverrideBoss(Act1BossScripts.Beira, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [move] }] });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static int PlayerHits(List<byte[]> sent) => sent.Count(m => m[0] == 0x01 && m[1] == 0xcd);

    [Theory]
    [InlineData(10, 2)]   // the front passes the player: hit while within its band, several instances
    [InlineData(29, 1)]   // at the edge of its reach: only its last instance
    [InlineData(40, 0)]   // beyond it
    public void Beiras_Swell_is_a_ring_crawling_outward_with_several_hits(int distance, int hits)
    {
        var nova = BossMovePoe2.Custom("GTCarrionCroneFrostWaves", (b, cast) => Act1BossScripts.CreepingNova(b, cast, chargeSeconds: 1.0,
            fromCells: 3, toCells: 30, cellsPerSecond: 9, bandCells: 3, everySeconds: 0.35), cooldown: 60, maxCells: 40);
        var session = BeiraWith(nova, 200 + distance);
        var sent = Run(session, 0, 1.05);
        Assert.Equal(0, PlayerHits(sent));                                   // the charge: nothing yet
        sent.AddRange(Run(session, 1.1, 6));
        Assert.Equal(hits, PlayerHits(sent));
    }

    [Fact]
    public void Beiras_Rotten_runes_are_many_small_circles_and_a_player_in_a_gap_is_spared()
    {
        // Two runes only, far from the player (spread 0 round a cell 20 cells away): no hit; one on the player: a hit.
        var away = BossMovePoe2.Custom("GTCarrionCroneIceSpikeField", (b, cast) => Act1BossScripts.ScatterCircles(b, cast, (180, 200),
            count: 2, spreadCells: 0, radiusCells: 4, delaySeconds: 2.7, onTarget: false), cooldown: 60, maxCells: 40);
        var spared = BeiraWith(away, 210);
        Assert.Equal(0, PlayerHits(Run(spared, 0, 4)));

        var on = BossMovePoe2.Custom("GTCarrionCroneIceSpikeFieldEnemyTargeted", (b, cast) => Act1BossScripts.ScatterCircles(b, cast,
            b.PlayerCell(cast.Start), count: 9, spreadCells: 16, radiusCells: 4, delaySeconds: 2.7, onTarget: true), cooldown: 60, maxCells: 40);
        var hit = BeiraWith(on, 210);
        var early = Run(hit, 0, 2.5);
        Assert.Equal(0, PlayerHits(early));                                  // the runes before they impale
        Assert.InRange(PlayerHits(Run(hit, 2.55, 4)), 1, 9);
    }

    [Fact]
    public void Boss_spells_take_the_monster_spell_formula_not_the_attack()
    {
        Assert.Equal(3.885209, Act1BossScripts.SpellBase(1), 6);
        Assert.Equal((3.885209 + 0.3885 * 46) * Math.Pow(1.0175, 46), Act1BossScripts.SpellBase(47), 9);
        // Beira's Ice Spear at level 2: 4.25 × 4.2737 × 1.0175 × 0.65 × the playability scale, 0.8–1.2 of it.
        double hit = 4.25 * (3.885209 + 0.3885) * 1.0175 * 0.65 * Poe2Monsters.DamageScalePercent / 100.0;
        Assert.Equal(((int)Math.Round(hit * 0.8), (int)Math.Round(hit * 1.2)), Act1BossScripts.SpellDamage(2, 4.25));
        // The spears are the barrage's (HagBossIceSpearBarrage has the Animation; HagBossIceSpear is its part): one per
        // contact of its clip, at her own projectile's speed.
        var spear = Act1BossScripts.BeiraScript.Phases[0].Moves.Single(m => m.Effect == "HagBossIceSpearBarrage");
        Assert.Equal(BossShape.Nothing, spear.Shape);                        // resolved by its own Use, with the spell's damage
        Assert.NotNull(spear.Use);
        Assert.True(spear.HitPerContact);
        Assert.Equal(0, spear.SpeedCells);
        Assert.DoesNotContain(Act1BossScripts.BeiraScript.Phases.SelectMany(p => p.Moves), m => m.Effect == "HagBossIceSpear");
    }

    [Fact]
    public void Beiras_Feed_raises_wolves_without_damage()
    {
        // Its summon is its own (the GeometryTrigger row's points, else one wolf per contact) and it hits nothing: no
        // shape the framework resolves, the wolves as its variety (the pick waits for one kept back).
        var feed = Act1BossScripts.BeiraScript.Phases[1].Moves.Single(m => m.Effect == "GTCarrionCroneWolfSummon");
        Assert.Equal(BossShape.Nothing, feed.Shape);
        Assert.Equal(Act1BossScripts.BeiraWolf, feed.Variety);
        Assert.NotNull(feed.Use);
        Assert.NotNull(feed.OnSummoned);
    }

    [Fact]
    public void Beira_raises_her_wolves_from_80_percent()
    {
        string[] states = [.. BossBase, "generic1", "intro", "raising_wolves"];
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Monster(Act1BossScripts.Beira, 237, states, 205, 1000)], random: new Random(1)) { BossTable = Table };
        session.OverrideBoss(Act1BossScripts.Beira, Act1BossScripts.BeiraScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Run(session, 0, 0.3);
        Damage(session, 0, 500, 0.4);
        Assert.Equal(800, session.MonsterLife(0));
        Run(session, 0.45, 4);
        Assert.Equal(1, session.BossPhase(0));
        Assert.Equal(1, session.BossStateValue(0, "raising_wolves"));
    }
}
