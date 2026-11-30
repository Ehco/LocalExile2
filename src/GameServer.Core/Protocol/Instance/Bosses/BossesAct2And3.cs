namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The Act 2 and Act 3 bosses (PORTING-POE2.md, wave 77) on B0's boss framework (wave 75): one script per boss,
/// registered under the variety and its campaign copy. Behind <c>Game_POE2_BOSSES=1</c> like the framework; the
/// server serves no Act 2 or Act 3 area yet, so these wait for their areas and are checked by unit tests only.
/// <list type="bullet">
/// <item>The moves are the variety's GrantedEffects the AI chooses (those with a GrantedEffectsPerLevel cooldown, the
/// basic attack, the charges, teleports and projectiles), in the variety's order; their cooldowns are the data's.
/// Walks, turns, dodges, death and intro actions and the clone's own skills are left out.</item>
/// <item>Telegraphs: <c>DelaySeconds</c> is the first gameplay event (contact, else the melee trail's start) of the
/// clips the variety's .act gives the effect's Animation key, <c>ActionSeconds</c> the clips' last event; 0.8 s (ours)
/// where the clips say nothing.</item>
/// <item>Not in the bundles (the .ais is server-side): the move order and weights (basic attack 4, others 2: ours), the
/// area shapes (GeometryAttack's columns are not decoded: 12 cells for an area
/// attack, 10 for a spell: ours), the summon counts (from the guides) and the phase thresholds (from the guides,
/// maxroll's act 2 / act 3 boss guides). A phase's moves are the previous phase's plus the GrantedEffects the guides
/// tie to it (each exists on the variety; BossesAct2And3Poe2Tests checks the names).</item>
/// <item>A spell move (one whose stat set, or its triggered hit's, has spell_minimum/maximum_base_*_damage float stats)
/// deals B3's monster spell damage (PORTING-POE2.md wave 78: float × BaseEffectiveness × (3.885209 + c (L − 1)) ×
/// (1 + DamageIncrementalEffectiveness)^(L − 1) × (1 + BaseMultiplier / 10000), no DamageMultiplier), written as
/// <c>DamageMore</c> over the boss's attack (DefaultMonsterStats Damage × DamageMultiplier) at the boss's area level: the
/// campaign places it only there. An attack action move (empty_action_*) carries the BaseMultiplier of the triggered
/// hit it fires (its own is 0).</item>
/// <item>Wave 89 checked every DamageMore against the data (scripts/re/poe2/boss_skill_audit.py) and rewrote those that
/// were wrong, each with its source in a comment: attacks (melee, geometry_attack, an effect with a BaseMultiplier of its
/// own) had been given one spell's ratio shared by the whole boss (Tor Gul's sweeps × 0.161 for × 2.0, Jamanra's slams,
/// Napuatzi's strikes, Doryani's ...), now 1 + BaseMultiplier / 10000; spell moves now use their own (or their triggered
/// hit's) float stats. The few left as they were are listed in the wave's table (a word match the audit cannot trust, or a
/// damage over time only).</item>
/// <item>Shared states set on a phase are the variety's .ot StateMachine names (Rudja's <c>enraged</c>, Ignagduk's
/// <c>broombreak</c>).</item>
/// </list>
/// The per-boss research (stats per level, every move with its data, lines, drops) is in PORTING-POE2.md wave 77.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    static partial void RegisterAct2And3Bosses(BossRegistryPoe2 registry)
    {
        var r = registry;
        r.Add(["Metadata/Monsters/HyenaMonster/RathbreakerBoss", "Metadata/Monsters/HyenaMonster/RathbreakerBossCampaignSTANDALONE"], Rathbreaker());
        r.Add(["Metadata/Monsters/Balbala/Balbala", "Metadata/Monsters/Balbala/BalbalaCampaignSTANDALONE_"], Balbala());
        r.Add(["Metadata/Monsters/PerennialKingHumanBoss", "Metadata/Monsters/PerennialKingHumanBossCampaignSTANDALONE"], JamanraRisenKing());
        r.Add("Metadata/Monsters/Mutewind/MutewindWomanSpearCorrodedEliteRareName", LimTheImpaler());
        r.Add("Metadata/Monsters/EtchedBeetles/LargeEtchedBeetleBoss", NinthTreasure());
        r.Add("Metadata/Monsters/SerpentClanMonster/SerpentClanCasterBoss", Kabala());
        r.Add(["Metadata/Monsters/Act2/ForsakenSon", "Metadata/Monsters/Act2/ForsakenSonCampaignSTANDALONE"], Azarian());
        r.Add(["Metadata/Monsters/MastodonBoss/MastodonBoss", "Metadata/Monsters/MastodonBoss/MastodonBossCampaignSTANDALONE"], Ekbab());
        r.Add(["Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBoss", "Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossCampaignSTANDALONE"], Iktab());
        r.Add(["Metadata/Monsters/TitanBoss/TitanBoss", "Metadata/Monsters/TitanBoss/TitanBossCampaignSTANDALONE_"], Zalmarath());
        r.Add(["Metadata/Monsters/GiantSnakeSkeletonBoss/GiantSkeletonSnakeBoss_", "Metadata/Monsters/GiantSnakeSkeletonBoss/GiantSkeletonSnakeBossCampaignSTANDALONE"], TorGul());
        r.Add(["Metadata/Monsters/RudjaDreadEngineer/RudjaDreadEngineer", "Metadata/Monsters/RudjaDreadEngineer/RudjaDreadEngineerCampaignSTANDALONE"], Rudja());
        r.Add("Metadata/Monsters/PerennialKingStage2/PerennialKing", JamanraAbomination());
        r.Add(["Metadata/Monsters/TwigMonsters/DredgeFiendShamanBoss", "Metadata/Monsters/TwigMonsters/DredgeFiendShamanBossCampaignSTANDALONE"], Rootdredge());
        r.Add(["Metadata/Monsters/Quadrilla/QuadrillaBoss", "Metadata/Monsters/Quadrilla/QuadrillaBossCampaignSTANDALONE"], MightySilverfist());
        r.Add(["Metadata/Monsters/ChimeraWetlandsBoss/ChimeraWetlandsBoss", "Metadata/Monsters/ChimeraWetlandsBoss/ChimeraWetlandsBossCampaignSTANDALONE"], Xyclucian());
        r.Add(["Metadata/Monsters/BlackJawSuperunique/BlackJaw", "Metadata/Monsters/BlackJawSuperunique/BlackJawCampaignSTANDALONE"], Blackjaw());
        r.Add(["Metadata/Monsters/VaalBossStatue/VaalStatueBoss", "Metadata/Monsters/VaalBossStatue/VaalStatueBossCampaignSTANDALONE"], Zicoatl());
        r.Add(["Metadata/Monsters/IgnagdukBogWitch/IgnagdukBogWitch", "Metadata/Monsters/IgnagdukBogWitch/IgnagdukBogWitchCampaignSTANDALONE"], Ignagduk());
        r.Add("Metadata/Monsters/VaalForgeMaster/VaalForgemaster", Mektul());
        r.Add(["Metadata/Monsters/QueenOfFilth/QueenofFilfthBoss_", "Metadata/Monsters/QueenOfFilth/QueenofFilfthBossCampaignSTANDALONE"], QueenOfFilth());
        r.Add(["Metadata/Monsters/VaalSunWorshipper/VaalSunWorshipperBoss", "Metadata/Monsters/VaalSunWorshipper/VaalSunWorshipperBossCampaignSTANDALONE"], Ketzuli());
        r.Add("Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatzi", ViperNapuatzi());
        r.Add("Metadata/Monsters/Doryani/DoryaniInThePast/DoryaniPast", DoryaniPast());
        r.Add("Metadata/Monsters/DoryaniMechSuit/DoryaniMech", DoryaniTriumph());
    }

    /// <summary>Rathbreaker (G2_1, level 16): life 203 %, damage 281 %, attack 1650 ms; 7 moves, 6 triggered hits in the data.
    /// Arena: open; after the kill spearmen (Sun Clan Scavengers) jump down from the cliffs</summary>
    static BossScriptPoe2 Rathbreaker() => new()
    {
        Adds = [("Metadata/Monsters/HyenaMonster/HyenaMonsterBossMinion", 4), ("Metadata/Monsters/HyenaMonster/HyenaCentaurSpearBossMinion_", 3)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Melee("RathbreakerCharge", weight: 2, cooldown: 8) with { DamageMore = 2.05 /* attack GARathbreakerChargeSlash */ },
                    BossMovePoe2.Circle("GARathbreakerEnrageSlam", radiusCells: 12, delaySeconds: 1.234, weight: 2, cooldown: 5, at: BossAim.Target) with { ActionSeconds = 1.234 },
                    BossMovePoe2.Melee("TCRathbreakerDrivebyCharge", weight: 2, cooldown: 8) with { DelaySeconds = 0.476, ActionSeconds = 1.3 },
                    BossMovePoe2.Circle("EAARathbreakerLacerateSlam", radiusCells: 10, delaySeconds: 2.496, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 2.0 /* attack GARathbreakerLacerateLeft / Right (the closing GARathbreakerSlam is 3.35) */, ActionSeconds = 5.5 },
                ],
            },
            new BossPhasePoe2("Call the Pack", EnterBelow: 0.6)
            {
                OnEnter = (b, now) => b.Summon("Metadata/Monsters/HyenaMonster/HyenaMonsterBossMinion", 3, b.Cell(now), 8, now),
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Melee("RathbreakerCharge", weight: 2, cooldown: 8) with { DamageMore = 2.05 /* attack GARathbreakerChargeSlash */ },
                    BossMovePoe2.Circle("GARathbreakerEnrageSlam", radiusCells: 12, delaySeconds: 1.234, weight: 2, cooldown: 5, at: BossAim.Target) with { ActionSeconds = 1.234 },
                    BossMovePoe2.Melee("TCRathbreakerDrivebyCharge", weight: 2, cooldown: 8) with { DelaySeconds = 0.476, ActionSeconds = 1.3 },
                    BossMovePoe2.Circle("EAARathbreakerLacerateSlam", radiusCells: 10, delaySeconds: 2.496, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 2.0 /* attack GARathbreakerLacerateLeft / Right (the closing GARathbreakerSlam is 3.35) */, ActionSeconds = 5.5 },
                    BossMovePoe2.Summon("EGHyenaDogpileBig", "Metadata/Monsters/HyenaMonster/HyenaMonsterBossMinion", count: 4, cooldown: 20),
                    BossMovePoe2.Summon("GTRathbreakerBossSpawnPack", "Metadata/Monsters/HyenaMonster/HyenaMonsterBossMinion", count: 4, cooldown: 20),
                ],
            },
        ],
        OnDeath = (b, now) => b.Summon("Metadata/Monsters/HyenaMonster/HyenaCentaurSpearBossMinion_", 3, b.Cell(now), 12, now),
    };

    /// <summary>Balbala, the Traitor (G2_2, level 19): life 188 %, damage 250 %, attack 1500 ms; 18 moves, 21 triggered hits in the data.
    /// Arena: Golden Barya rune: an untouched rune spawns a Shadow of Balbala (BalbalaClone); stepping on it dispels it and she slams it (burning ground). Hide and Seek: she vanishes (state hiding) while poison gas spreads from the centre until found.</summary>
    static BossScriptPoe2 Balbala() => new()
    {
        Adds = [("Metadata/Monsters/Balbala/BalbalaClone_", 1)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("BalbalaTeleportStrike1", weight: 2, cooldown: 10) with { DelaySeconds = 0.226, ActionSeconds = 0.859 },
                    BossMovePoe2.Melee("BalbalaTeleportStrike2", weight: 2, cooldown: 10) with { DelaySeconds = 0.226, ActionSeconds = 0.859 },
                    BossMovePoe2.Circle("BalbalaFlickerCloneStrike", radiusCells: 10, delaySeconds: 0.116, weight: 2, cooldown: 26, at: BossAim.Target) with { ActionSeconds = 0.35 },
                    BossMovePoe2.Summon("BalbalaSpawnClone", "Metadata/Monsters/Balbala/BalbalaClone_", count: 1, cooldown: 20),
                    BossMovePoe2.Circle("BalbalaWhirl", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 13.5, at: BossAim.Target),
                    BossMovePoe2.Circle("BalbalaHideAndSeekDisappear", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 3.5 },
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Projectile("MPSBalbalaCoin", weight: 2, cooldown: 16) with { DelaySeconds = 0.607, ActionSeconds = 0.607 },
                    BossMovePoe2.Projectile("BalbalaGlaiveProjectileLeft", weight: 2, cooldown: 6) with { DelaySeconds = 0.465, ActionSeconds = 0.465 },
                    BossMovePoe2.Projectile("BalbalaGlaiveProjectileRight", weight: 2, cooldown: 6) with { DelaySeconds = 0.466, ActionSeconds = 0.466 },
                    BossMovePoe2.Circle("EAABalbalaDaggerSummonMultiThrow", radiusCells: 10, delaySeconds: 1.235, weight: 2, cooldown: 26, at: BossAim.Target) with { ActionSeconds = 3.208 },
                    BossMovePoe2.Circle("BalbalaReverseKnifeFirestorm", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 0.841 /* spell, L19 */ },
                    BossMovePoe2.Circle("EAABalbalaCombo", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 26, at: BossAim.Target) with { ActionSeconds = 0.533 },
                ],
            },
        ],
    };

    /// <summary>Jamanra, the Risen King (G2_3, level 20): life 333 %, damage 375 %, attack 1650 ms; 12 moves, 7 triggered hits in the data.
    /// Arena: Flameblast: the sword thrown into the ground, safe in the small circle around it</summary>
    static BossScriptPoe2 JamanraRisenKing() => new()
    {
        Adds = [("Metadata/Monsters/PerennialKingTotem/PerennialKingCorruptionTotem", 1), ("Metadata/Monsters/EtchedBeetles/MediumEtchedBeetleSummon", 6)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Melee("DTTPerennialKingDash", weight: 2, cooldown: 8) with { DamageMore = 1 /* attack GAPerennialKingDashSlash */, DelaySeconds = 0.499, ActionSeconds = 2.333 },
                    BossMovePoe2.Circle("GSPerennialKingBigBeam", radiusCells: 10, delaySeconds: 1.367, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 1.4 /* spell, L20 */, ActionSeconds = 1.455 },
                    BossMovePoe2.Circle("GAPerennialKingSwordSlam", radiusCells: 12, delaySeconds: 2.13, weight: 2, cooldown: 32, at: BossAim.Target) with { DamageMore = 2.5 /* attack GAPerennialKingSwordSlam */, ActionSeconds = 5.333 },
                    BossMovePoe2.Projectile("DPPerennialKingCorruptionBall", weight: 2, cooldown: 10) with { DamageMore = 0.896 /* spell, L20 */, ActionSeconds = 3.005 },
                    BossMovePoe2.Summon("SSMPerennialKingCorruptionTotem", "Metadata/Monsters/PerennialKingTotem/PerennialKingCorruptionTotem", count: 1, cooldown: 20),
                    BossMovePoe2.Circle("TBPerennialKingBall", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.057 /* spell, L20 */, ActionSeconds = 3.005 },
                    BossMovePoe2.Melee("MAASPerennialKingTripleSlash", weight: 2, cooldown: 15) with { DamageMore = 1 /* attack MAASPerennialKingTripleSlash */, ActionSeconds = 5.629 },
                    BossMovePoe2.Circle("MDPerennialKingObsidianBall", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 1.792 /* spell, L20 */, ActionSeconds = 3.005 },
                ],
            },
            new BossPhasePoe2("Sandstorm", EnterBelow: 0.25)
            {
                OnEnter = (b, now) => b.Summon("Metadata/Monsters/EtchedBeetles/MediumEtchedBeetleSummon", 6, b.Cell(now), 10, now),
                EnterEffect = "CTSPerennialKingStance3",
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Melee("DTTPerennialKingDash", weight: 2, cooldown: 8) with { DamageMore = 1 /* attack GAPerennialKingDashSlash */, DelaySeconds = 0.499, ActionSeconds = 2.333 },
                    BossMovePoe2.Circle("GSPerennialKingBigBeam", radiusCells: 10, delaySeconds: 1.367, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 1.4 /* spell, L20 */, ActionSeconds = 1.455 },
                    BossMovePoe2.Circle("GAPerennialKingSwordSlam", radiusCells: 12, delaySeconds: 2.13, weight: 2, cooldown: 32, at: BossAim.Target) with { DamageMore = 2.5 /* attack GAPerennialKingSwordSlam */, ActionSeconds = 5.333 },
                    BossMovePoe2.Projectile("DPPerennialKingCorruptionBall", weight: 2, cooldown: 10) with { DamageMore = 0.896 /* spell, L20 */, ActionSeconds = 3.005 },
                    BossMovePoe2.Summon("SSMPerennialKingCorruptionTotem", "Metadata/Monsters/PerennialKingTotem/PerennialKingCorruptionTotem", count: 1, cooldown: 20),
                    BossMovePoe2.Circle("TBPerennialKingBall", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.057 /* spell, L20 */, ActionSeconds = 3.005 },
                    BossMovePoe2.Melee("MAASPerennialKingTripleSlash", weight: 2, cooldown: 15) with { DamageMore = 1 /* attack MAASPerennialKingTripleSlash */, ActionSeconds = 5.629 },
                    BossMovePoe2.Circle("MDPerennialKingObsidianBall", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 1.792 /* spell, L20 */, ActionSeconds = 3.005 },
                    BossMovePoe2.Summon("SSMPerennialKingVolatileBeetle", "Metadata/Monsters/EtchedBeetles/MediumEtchedBeetleSummon", count: 6, cooldown: 20),
                    BossMovePoe2.Summon("GTPerennialKingVolatileBeetles", "Metadata/Monsters/EtchedBeetles/MediumEtchedBeetleSummon", count: 6, cooldown: 20),
                ],
            },
        ],
    };

    /// <summary>L'im the Impaler (G2_3, level 20): life 230 %, damage 173 %, attack 1500 ms; 5 moves, 6 triggered hits in the data.
    /// Arena: optional named Faridun Impaler in the Halani Gates; spear arena from both sides (GTFarudinSpearArena*)</summary>
    static BossScriptPoe2 LimTheImpaler() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedComboTEMP", weight: 4),
                    BossMovePoe2.Circle("EAAFarudinSpearThrow", radiusCells: 10, delaySeconds: 2.158, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.5, ActionSeconds = 2.158 },
                    BossMovePoe2.Circle("GTFarudinSpearArenaLeftElite", radiusCells: 10, delaySeconds: 0.907, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.5, ActionSeconds = 0.907 },
                    BossMovePoe2.Circle("GTFarudinSpearCascadeElite", radiusCells: 10, delaySeconds: 1.09, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5, ActionSeconds = 1.09 },
                    BossMovePoe2.Circle("GTFarudinSpearCascadeSlow", radiusCells: 10, delaySeconds: 1.09, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5, ActionSeconds = 1.09 },
                ],
            },
        ],
        KillFlags = ["G2_3MutewindWomanSpearCorrodedBossKilled"],
    };

    /// <summary>The Ninth Treasure of Keth (G2_4_2, level 22): life 150 %, damage 227 %, attack 1500 ms; 6 moves, 4 triggered hits in the data.
    /// Arena: The Lost City sub-boss (not in the Bosses column; QuestFlags names its kill); Adorned Beetles with it</summary>
    static BossScriptPoe2 NinthTreasure() => new()
    {
        Adds = [("Metadata/Monsters/EtchedBeetles/LargeEtchedBeetleBossMinion", 1)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUniqueWithDirectionalKnockback", weight: 4),
                    BossMovePoe2.Circle("GSBeetleBossNuke", radiusCells: 10, delaySeconds: 2.163, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 1.849 /* spell, L22 */, ActionSeconds = 2.163 },
                    BossMovePoe2.Circle("TBBeetleBossLaserFront", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 0.924 /* spell, L22 */ },
                    BossMovePoe2.Circle("TBBeetleBossLaserBack", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 0.462 /* spell, L22 */ },
                    BossMovePoe2.Circle("TBBeetleBossLaserLeft", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 0.462 /* spell, L22 */ },
                    BossMovePoe2.Circle("TBBeetleBossLaserRight", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 0.462 /* spell, L22 */ },
                ],
            },
        ],
        KillFlags = ["G2_4_2LargeEtchedBeetleBossKilled"],
    };

    /// <summary>Kabala, Constrictor Queen (G2_4_1, level 21): life 266 %, damage 240 %, attack 1005 ms; 8 moves, 6 triggered hits in the data.
    /// Arena: Bone Cage (EASSerpentBossCurseWallNuke): she submerges, Bone Walls close all but one entrance, then an arena-wide physical detonation applying Vulnerability (20 s); tail whip grows as life falls</summary>
    static BossScriptPoe2 Kabala() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("SerpentClanCurseBoss", radiusCells: 10, delaySeconds: 0.721, weight: 2, cooldown: 6, at: BossAim.Target) with { DamageMore = 1.575 /* spell, L21 */, ActionSeconds = 0.74 },
                    BossMovePoe2.Projectile("DeceleratingProjectileSerpentClanBoss", weight: 2, cooldown: 4) with { DamageMore = 1.575 /* spell, L21 */, DelaySeconds = 0.747, ActionSeconds = 0.747 },
                    BossMovePoe2.Circle("GSSerpentCasterBossSnakeSwarm", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 25, at: BossAim.Target) with { DamageMore = 3.149 /* spell, L21 */ },
                    BossMovePoe2.Circle("GTSerpentClanBossDeceleratingProjectiles", radiusCells: 10, delaySeconds: 0.7, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 1.575 /* spell, L21 */, ActionSeconds = 4.066 },
                    BossMovePoe2.Projectile("DeceleratingProjectileSerpentClanBossIdleForImpact", weight: 2, cooldown: 4) with { DamageMore = 1.575 /* spell, L21 */, DelaySeconds = 0.747, ActionSeconds = 0.747 },
                    BossMovePoe2.Melee("SerpentClanTailWhip", weight: 2, cooldown: 8) with { DamageMore = 1.7 /* attack SerpentClanTailWhip */ },
                    BossMovePoe2.Circle("EASSerpentBossCurseWallNuke", radiusCells: 10, delaySeconds: 0.721, weight: 2, cooldown: 25, at: BossAim.Target) with { ActionSeconds = 0.74 },
                ],
            },
        ],
    };

    /// <summary>Azarian, the Forsaken Son (G2_4_3, level 23): life 250 %, damage 300 %, attack 2175 ms; 6 moves, 9 triggered hits in the data.
    /// Arena: the arena shrinks quickly; burning pitch in the corners</summary>
    static BossScriptPoe2 Azarian() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedFire", weight: 4),
                    BossMovePoe2.Melee("ForsakenCyclone", weight: 2, cooldown: 8) with { DelaySeconds = 2.411, ActionSeconds = 3.018 },
                    BossMovePoe2.Circle("EASForsakenSonDoubleSlam", radiusCells: 10, delaySeconds: 1.61, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 2.25 /* attack GAForsakenSonDoubleSlam */, ActionSeconds = 1.89 },
                    BossMovePoe2.Circle("EASForsakenSonDoubleLacerate", radiusCells: 10, delaySeconds: 1.502, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.084 /* spell, L23 */, ActionSeconds = 1.633 },
                    BossMovePoe2.Projectile("MPWForsakenSonRubbleToss", weight: 2, cooldown: 6) with { DamageMore = 1 /* attack MPWForsakenSonRubbleToss */, DelaySeconds = 2.042, ActionSeconds = 3.6 },
                    BossMovePoe2.Projectile("MPWForsakenSonRubbleTossBreakThings", weight: 2, cooldown: 20) with { DamageMore = 1 /* attack MPWForsakenSonRubbleTossBreakThings */, DelaySeconds = 2.042, ActionSeconds = 3.6 },
                ],
            },
        ],
    };

    /// <summary>Ekbab, Ancient Steed (G2_5_2, level 22): life 200 %, damage 270 %, attack 2145 ms; 13 moves, 7 triggered hits in the data.
    /// Arena: duo with Iktab; killing one empowers the other (shared states mastodondeath / necromancerdeath)</summary>
    static BossScriptPoe2 Ekbab() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeed", weight: 4),
                    BossMovePoe2.Melee("MastodonCharge", weight: 2, cooldown: 10),
                    BossMovePoe2.Circle("MastodonSlam", radiusCells: 10, delaySeconds: 0.896, weight: 2, cooldown: 3, at: BossAim.Target) with { ActionSeconds = 1.682 },
                    BossMovePoe2.Circle("MastodonSlamBackTurn", radiusCells: 10, delaySeconds: 1.161, weight: 2, cooldown: 4.25, at: BossAim.Target) with { DamageMore = 1.7, ActionSeconds = 2 },
                    BossMovePoe2.Circle("MastodonDualSwipe", radiusCells: 10, delaySeconds: 1.14, weight: 2, cooldown: 3.25, at: BossAim.Target) with { ActionSeconds = 3.2 },
                    BossMovePoe2.Circle("MastodonAttackRightTurnHalf", radiusCells: 10, delaySeconds: 0.748, weight: 2, cooldown: 3.25, at: BossAim.Target) with { DamageMore = 1.4 /* attack GAMastodonRightShape */, ActionSeconds = 1.6 },
                    BossMovePoe2.Circle("MastodonAttackLeftTurnHalf", radiusCells: 10, delaySeconds: 0.67, weight: 2, cooldown: 3.25, at: BossAim.Target) with { DamageMore = 1.4 /* attack GAMastodonLeftShape */, ActionSeconds = 1.6 },
                ],
            },
            new BossPhasePoe2("Iktab slain", EnterBelow: 0.35)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeed", weight: 4),
                    BossMovePoe2.Melee("MastodonCharge", weight: 2, cooldown: 10),
                    BossMovePoe2.Circle("MastodonSlam", radiusCells: 10, delaySeconds: 0.896, weight: 2, cooldown: 3, at: BossAim.Target) with { ActionSeconds = 1.682 },
                    BossMovePoe2.Circle("MastodonSlamBackTurn", radiusCells: 10, delaySeconds: 1.161, weight: 2, cooldown: 4.25, at: BossAim.Target) with { DamageMore = 1.7, ActionSeconds = 2 },
                    BossMovePoe2.Circle("MastodonDualSwipe", radiusCells: 10, delaySeconds: 1.14, weight: 2, cooldown: 3.25, at: BossAim.Target) with { ActionSeconds = 3.2 },
                    BossMovePoe2.Circle("MastodonAttackRightTurnHalf", radiusCells: 10, delaySeconds: 0.748, weight: 2, cooldown: 3.25, at: BossAim.Target) with { DamageMore = 1.4 /* attack GAMastodonRightShape */, ActionSeconds = 1.6 },
                    BossMovePoe2.Circle("MastodonAttackLeftTurnHalf", radiusCells: 10, delaySeconds: 0.67, weight: 2, cooldown: 3.25, at: BossAim.Target) with { DamageMore = 1.4 /* attack GAMastodonLeftShape */, ActionSeconds = 1.6 },
                ],
            },
        ],
    };

    /// <summary>Iktab, the Deathlord (G2_5_2, level 22): life 200 %, damage 208 %, attack 1785 ms; 13 moves, 11 triggered hits in the data.
    /// Arena: after Iktab dies two spheres: a tracking sphere that explodes on contact and a roaming one firing projectiles</summary>
    static BossScriptPoe2 Iktab() => new()
    {
        Adds = [("Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossSoulOrb", 1), ("Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossSoulOrbVolatile_", 1), ("Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossSoulOrbLarge", 1)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Projectile("BoneCultistClusterBurst", weight: 4) with { DamageMore = 0.525 /* spell, L22 */, DelaySeconds = 0.827, ActionSeconds = 0.827 },
                    BossMovePoe2.Circle("GTBoneStorm", radiusCells: 10, delaySeconds: 2, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 2.119 /* spell, L22 */, ActionSeconds = 9.962 },
                    BossMovePoe2.Circle("GTBoneStormSingle", radiusCells: 10, delaySeconds: 2.327, weight: 2, cooldown: 14, at: BossAim.Target) with { DamageMore = 2.119 /* spell, L22 */, ActionSeconds = 4.689 },
                    BossMovePoe2.Circle("GTNecroMeteor", radiusCells: 10, delaySeconds: 0.57, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 3.43 /* spell MastodonNecroMeteor, L22 */, ActionSeconds = 3.315 },
                    BossMovePoe2.Circle("MastodonNecroMeteor", radiusCells: 10, delaySeconds: 0.57, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 3.43 /* spell, L22 */, ActionSeconds = 3.315 },
                    BossMovePoe2.Melee("TeleportMastodonNecromancerBoss", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.5, ActionSeconds = 0.535 },
                    BossMovePoe2.Circle("GTNecroLightningMarker", radiusCells: 10, delaySeconds: 0.717, weight: 2, cooldown: 12, at: BossAim.Target) with { ActionSeconds = 3.571 },
                    BossMovePoe2.Circle("EDSNecroExplodingBall", radiusCells: 10, delaySeconds: 2, weight: 2, cooldown: 22.5, at: BossAim.Target) with { DamageMore = 3.127 /* spell, L22 */, ActionSeconds = 9.962 },
                    BossMovePoe2.Summon("SSMNecroBulletHellOrb", "Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossSoulOrbLarge", count: 1, cooldown: 22.5),
                ],
            },
            new BossPhasePoe2("Ekbab slain", EnterBelow: 0.35)
            {
                Moves =
                [
                    BossMovePoe2.Projectile("BoneCultistClusterBurst", weight: 4) with { DamageMore = 0.525 /* spell, L22 */, DelaySeconds = 0.827, ActionSeconds = 0.827 },
                    BossMovePoe2.Circle("GTBoneStorm", radiusCells: 10, delaySeconds: 2, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 2.119 /* spell, L22 */, ActionSeconds = 9.962 },
                    BossMovePoe2.Circle("GTBoneStormSingle", radiusCells: 10, delaySeconds: 2.327, weight: 2, cooldown: 14, at: BossAim.Target) with { DamageMore = 2.119 /* spell, L22 */, ActionSeconds = 4.689 },
                    BossMovePoe2.Circle("MastodonNecroMeteor", radiusCells: 10, delaySeconds: 0.57, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 3.43 /* spell, L22 */, ActionSeconds = 3.315 },
                    BossMovePoe2.Melee("TeleportMastodonNecromancerBoss", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.5, ActionSeconds = 0.535 },
                    BossMovePoe2.Circle("EDSNecroExplodingBall", radiusCells: 10, delaySeconds: 2, weight: 2, cooldown: 22.5, at: BossAim.Target) with { DamageMore = 3.127 /* spell, L22 */, ActionSeconds = 9.962 },
                    BossMovePoe2.Summon("SSMNecroBulletHellOrb", "Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossSoulOrbLarge", count: 1, cooldown: 22.5),
                    BossMovePoe2.Circle("GTNecroMateorEnraged", radiusCells: 10, delaySeconds: 0.57, weight: 2, cooldown: 14, at: BossAim.Target) with { ActionSeconds = 3.315 },
                    BossMovePoe2.Circle("GTNecroLightningEnraged", radiusCells: 10, delaySeconds: 0.717, weight: 2, cooldown: 14, at: BossAim.Target) with { ActionSeconds = 3.571 },
                ],
            },
        ],
        OnDeath = (b, now) => b.Summon("Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossSoulOrb", 1, b.Cell(now), 6, now).Concat(b.Summon("Metadata/Monsters/BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossSoulOrbVolatile_", 1, b.Cell(now), 6, now)),
    };

    /// <summary>Zalmarath, the Colossus (G2_7, level 22): life 300 %, damage 313 %, attack 6000 ms; 24 moves, 30 triggered hits in the data.
    /// Arena: the body is immobile (Pathfinding immobile false but movement 0); target the hand; roof falls and fissures</summary>
    static BossScriptPoe2 Zalmarath() => new()
    {
        Adds = [("Metadata/Monsters/Wisp/TitanBossWisp", 4)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MAASTitanBossSwordOuter", weight: 4) with { DelaySeconds = 1.257, ActionSeconds = 1.257 },
                    BossMovePoe2.Melee("MAASTitanBossSwordMid", weight: 2, cooldown: 4) with { DelaySeconds = 1.254, ActionSeconds = 1.254 },
                    BossMovePoe2.Melee("MAASTitanBossSwordInner", weight: 2, cooldown: 4) with { DelaySeconds = 1.254, ActionSeconds = 1.254 },
                    BossMovePoe2.Melee("MAASTitanBossArmSweepSlam", weight: 2, cooldown: 15) with { DelaySeconds = 2.5, ActionSeconds = 2.5 },
                    BossMovePoe2.Melee("MAASTitanBossArmSweepSlamLeft", weight: 2, cooldown: 15) with { DelaySeconds = 3.26, ActionSeconds = 3.26 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustLeft", weight: 2, cooldown: 4) with { DelaySeconds = 1.069, ActionSeconds = 1.714 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustMid", weight: 2, cooldown: 4) with { DelaySeconds = 1.094, ActionSeconds = 1.678 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustRight", weight: 2, cooldown: 4) with { DelaySeconds = 1.016, ActionSeconds = 1.637 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustMidRight", weight: 2, cooldown: 4) with { DelaySeconds = 1.068, ActionSeconds = 1.674 },
                    BossMovePoe2.Circle("EASTitanBossMultiStabLeft", radiusCells: 10, delaySeconds: 1.186, weight: 2, cooldown: 3, at: BossAim.Target) with { DamageMore = 2.25, ActionSeconds = 4.408 },
                    BossMovePoe2.Circle("EASTitanBossMultiStabRight", radiusCells: 10, delaySeconds: 1.324, weight: 2, cooldown: 3, at: BossAim.Target) with { DamageMore = 2.25, ActionSeconds = 4.477 },
                    BossMovePoe2.Circle("EASTitanBossLaserBeam", radiusCells: 10, delaySeconds: 1.314, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.073 /* spell, L22 */, ActionSeconds = 4.672 },
                    BossMovePoe2.Circle("EASTitanFissueSlam", radiusCells: 10, delaySeconds: 1.804, weight: 2, cooldown: 12.5, at: BossAim.Target) with { ActionSeconds = 1.804 },
                    BossMovePoe2.Circle("GATitanArmSlam", radiusCells: 12, delaySeconds: 1.16, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.16 },
                    BossMovePoe2.Circle("GATitanArmSlam2", radiusCells: 12, delaySeconds: 1.638, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.641 },
                    BossMovePoe2.Circle("GATitanArmSlam3", radiusCells: 12, delaySeconds: 1.643, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.643 },
                    BossMovePoe2.Circle("GATitanBossChiselSlam", radiusCells: 12, delaySeconds: 1.267, weight: 2, cooldown: 9, at: BossAim.Target) with { ActionSeconds = 1.284 },
                    BossMovePoe2.Projectile("MPWTitanBossRockThrow", weight: 2, cooldown: 10) with { DelaySeconds = 2.941, ActionSeconds = 3.262 },
                    BossMovePoe2.Circle("SOStationaryLaserTarget", radiusCells: 10, delaySeconds: 1.583, weight: 2, cooldown: 10, at: BossAim.Target) with { ActionSeconds = 5.675 },
                ],
            },
            new BossPhasePoe2("Decimation", EnterBelow: 0.5)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MAASTitanBossSwordOuter", weight: 4) with { DelaySeconds = 1.257, ActionSeconds = 1.257 },
                    BossMovePoe2.Melee("MAASTitanBossSwordMid", weight: 2, cooldown: 4) with { DelaySeconds = 1.254, ActionSeconds = 1.254 },
                    BossMovePoe2.Melee("MAASTitanBossSwordInner", weight: 2, cooldown: 4) with { DelaySeconds = 1.254, ActionSeconds = 1.254 },
                    BossMovePoe2.Melee("MAASTitanBossArmSweepSlam", weight: 2, cooldown: 15) with { DelaySeconds = 2.5, ActionSeconds = 2.5 },
                    BossMovePoe2.Melee("MAASTitanBossArmSweepSlamLeft", weight: 2, cooldown: 15) with { DelaySeconds = 3.26, ActionSeconds = 3.26 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustLeft", weight: 2, cooldown: 4) with { DelaySeconds = 1.069, ActionSeconds = 1.714 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustMid", weight: 2, cooldown: 4) with { DelaySeconds = 1.094, ActionSeconds = 1.678 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustRight", weight: 2, cooldown: 4) with { DelaySeconds = 1.016, ActionSeconds = 1.637 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustMidRight", weight: 2, cooldown: 4) with { DelaySeconds = 1.068, ActionSeconds = 1.674 },
                    BossMovePoe2.Circle("EASTitanBossMultiStabLeft", radiusCells: 10, delaySeconds: 1.186, weight: 2, cooldown: 3, at: BossAim.Target) with { DamageMore = 2.25, ActionSeconds = 4.408 },
                    BossMovePoe2.Circle("EASTitanBossMultiStabRight", radiusCells: 10, delaySeconds: 1.324, weight: 2, cooldown: 3, at: BossAim.Target) with { DamageMore = 2.25, ActionSeconds = 4.477 },
                    BossMovePoe2.Circle("EASTitanBossLaserBeam", radiusCells: 10, delaySeconds: 1.314, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.073 /* spell, L22 */, ActionSeconds = 4.672 },
                    BossMovePoe2.Circle("EASTitanFissueSlam", radiusCells: 10, delaySeconds: 1.804, weight: 2, cooldown: 12.5, at: BossAim.Target) with { ActionSeconds = 1.804 },
                    BossMovePoe2.Circle("GATitanArmSlam", radiusCells: 12, delaySeconds: 1.16, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.16 },
                    BossMovePoe2.Circle("GATitanArmSlam2", radiusCells: 12, delaySeconds: 1.638, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.641 },
                    BossMovePoe2.Circle("GATitanArmSlam3", radiusCells: 12, delaySeconds: 1.643, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.643 },
                    BossMovePoe2.Circle("GATitanBossChiselSlam", radiusCells: 12, delaySeconds: 1.267, weight: 2, cooldown: 9, at: BossAim.Target) with { ActionSeconds = 1.284 },
                    BossMovePoe2.Projectile("MPWTitanBossRockThrow", weight: 2, cooldown: 10) with { DelaySeconds = 2.941, ActionSeconds = 3.262 },
                    BossMovePoe2.Circle("SOStationaryLaserTarget", radiusCells: 10, delaySeconds: 1.583, weight: 2, cooldown: 10, at: BossAim.Target) with { ActionSeconds = 5.675 },
                    BossMovePoe2.Circle("EASTitanBossLaserBeamRoof", radiusCells: 10, delaySeconds: 2.604, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.073 /* spell, L22 */, ActionSeconds = 4.815 },
                    BossMovePoe2.Circle("GSTitanBossMegaBlast", radiusCells: 10, delaySeconds: 5.8, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.158 /* spell, L22 */, ActionSeconds = 8.642 },
                ],
            },
            new BossPhasePoe2("Constructs", EnterBelow: 0.35)
            {
                OnEnter = (b, now) => b.Summon("Metadata/Monsters/Wisp/TitanBossWisp", 3, b.Cell(now), 8, now),
                Moves =
                [
                    BossMovePoe2.Melee("MAASTitanBossSwordOuter", weight: 4) with { DelaySeconds = 1.257, ActionSeconds = 1.257 },
                    BossMovePoe2.Melee("MAASTitanBossSwordMid", weight: 2, cooldown: 4) with { DelaySeconds = 1.254, ActionSeconds = 1.254 },
                    BossMovePoe2.Melee("MAASTitanBossSwordInner", weight: 2, cooldown: 4) with { DelaySeconds = 1.254, ActionSeconds = 1.254 },
                    BossMovePoe2.Melee("MAASTitanBossArmSweepSlam", weight: 2, cooldown: 15) with { DelaySeconds = 2.5, ActionSeconds = 2.5 },
                    BossMovePoe2.Melee("MAASTitanBossArmSweepSlamLeft", weight: 2, cooldown: 15) with { DelaySeconds = 3.26, ActionSeconds = 3.26 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustLeft", weight: 2, cooldown: 4) with { DelaySeconds = 1.069, ActionSeconds = 1.714 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustMid", weight: 2, cooldown: 4) with { DelaySeconds = 1.094, ActionSeconds = 1.678 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustRight", weight: 2, cooldown: 4) with { DelaySeconds = 1.016, ActionSeconds = 1.637 },
                    BossMovePoe2.Melee("MAASTitanBossSwordThrustMidRight", weight: 2, cooldown: 4) with { DelaySeconds = 1.068, ActionSeconds = 1.674 },
                    BossMovePoe2.Circle("EASTitanBossMultiStabLeft", radiusCells: 10, delaySeconds: 1.186, weight: 2, cooldown: 3, at: BossAim.Target) with { DamageMore = 2.25, ActionSeconds = 4.408 },
                    BossMovePoe2.Circle("EASTitanBossMultiStabRight", radiusCells: 10, delaySeconds: 1.324, weight: 2, cooldown: 3, at: BossAim.Target) with { DamageMore = 2.25, ActionSeconds = 4.477 },
                    BossMovePoe2.Circle("EASTitanBossLaserBeam", radiusCells: 10, delaySeconds: 1.314, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.073 /* spell, L22 */, ActionSeconds = 4.672 },
                    BossMovePoe2.Circle("EASTitanFissueSlam", radiusCells: 10, delaySeconds: 1.804, weight: 2, cooldown: 12.5, at: BossAim.Target) with { ActionSeconds = 1.804 },
                    BossMovePoe2.Circle("GATitanArmSlam", radiusCells: 12, delaySeconds: 1.16, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.16 },
                    BossMovePoe2.Circle("GATitanArmSlam2", radiusCells: 12, delaySeconds: 1.638, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.641 },
                    BossMovePoe2.Circle("GATitanArmSlam3", radiusCells: 12, delaySeconds: 1.643, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.643 },
                    BossMovePoe2.Circle("GATitanBossChiselSlam", radiusCells: 12, delaySeconds: 1.267, weight: 2, cooldown: 9, at: BossAim.Target) with { ActionSeconds = 1.284 },
                    BossMovePoe2.Projectile("MPWTitanBossRockThrow", weight: 2, cooldown: 10) with { DelaySeconds = 2.941, ActionSeconds = 3.262 },
                    BossMovePoe2.Circle("SOStationaryLaserTarget", radiusCells: 10, delaySeconds: 1.583, weight: 2, cooldown: 10, at: BossAim.Target) with { ActionSeconds = 5.675 },
                    BossMovePoe2.Circle("EASTitanBossLaserBeamRoof", radiusCells: 10, delaySeconds: 2.604, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.073 /* spell, L22 */, ActionSeconds = 4.815 },
                    BossMovePoe2.Circle("GSTitanBossMegaBlast", radiusCells: 10, delaySeconds: 5.8, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.158 /* spell, L22 */, ActionSeconds = 8.642 },
                    BossMovePoe2.Summon("EGTitanBossSpawnWisps", "Metadata/Monsters/Wisp/TitanBossWisp", count: 4, cooldown: 20),
                ],
            },
        ],
    };

    /// <summary>Tor Gul, the Defiler (G2_9_2, level 30): life 300 %, damage 350 %, attack 2250 ms; 15 moves, 28 triggered hits in the data.
    /// Arena: poison spew raises skeletons (SSMGiantSnakeBossVomit); flame breath over a third of the arena</summary>
    static BossScriptPoe2 TorGul() => new()
    {
        Adds = [("Metadata/Monsters/Skeletons/Maraketh/MarakethSkeletonUnarmedSnakeBossMinion", 3), ("Metadata/Monsters/SummonRagingSpirit/RagingSpirit", 3)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepLeft", weight: 4, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepLeft */ },
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepRight", weight: 2, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepRight */ },
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepLeft90", weight: 2, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepLeft90 */, DelaySeconds = 3.188, ActionSeconds = 3.188 },
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepRight90", weight: 2, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepRight90 */, DelaySeconds = 3.219, ActionSeconds = 3.219 },
                    BossMovePoe2.Circle("EASGiantSnakeBossVomit", radiusCells: 10, delaySeconds: 3.061, weight: 2, cooldown: 22, at: BossAim.Target) with { DamageMore = 0.161 /* spell, L30 */, ActionSeconds = 5.133 },
                    BossMovePoe2.Circle("EASGiantSnakeBossFlameBreathStart", radiusCells: 10, delaySeconds: 2.9, weight: 2, cooldown: 21, at: BossAim.Target) with { DamageMore = 0.161 /* spell, L30 */, ActionSeconds = 3 },
                    BossMovePoe2.Circle("GASkeletonSnakeBossHeadSlam", radiusCells: 12, delaySeconds: 1.797, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 2.5 /* attack GASkeletonSnakeBossHeadSlam */, ActionSeconds = 3.406 },
                    BossMovePoe2.Circle("GTSkeletonSnakeBossSoulerCoasterBarrage", radiusCells: 10, delaySeconds: 2.3, weight: 2, cooldown: 16, at: BossAim.Target) with { DamageMore = 0.478 /* spell GSSkeletonSnakeBossRibCageBarrageImpact, L30 */, ActionSeconds = 4 },
                    BossMovePoe2.Summon("SSMGiantSnakeBossVomit", "Metadata/Monsters/Skeletons/Maraketh/MarakethSkeletonUnarmedSnakeBossMinion", count: 3, cooldown: 20),
                    BossMovePoe2.Circle("EASGiantSnakeBossFlameBlastTrap", radiusCells: 10, delaySeconds: 0.579, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 1.851 /* spell GSSkeletonSnakeBossFlameBlast, L30 */, ActionSeconds = 4.963 },
                    BossMovePoe2.Circle("EAAGiantSnakeBossMultiSlam", radiusCells: 10, delaySeconds: 1.37, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 1 /* attack GASkeletonSnakeBossHeadSlamBodyDamage */, ActionSeconds = 5.766 },
                    BossMovePoe2.Circle("EASGiantSnakeBossBasicSlamLeft90Near", radiusCells: 10, delaySeconds: 1.744, weight: 2, cooldown: 6, at: BossAim.Target) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepLeft90 */, ActionSeconds = 1.744 },
                    BossMovePoe2.Circle("EASGiantSnakeBossBasicSlamRight90Near", radiusCells: 10, delaySeconds: 1.74, weight: 2, cooldown: 6, at: BossAim.Target) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepRight90 */, ActionSeconds = 1.74 },
                ],
            },
            new BossPhasePoe2("Raging spirits", EnterBelow: 0.5)
            {
                OnEnter = (b, now) => b.Summon("Metadata/Monsters/SummonRagingSpirit/RagingSpirit", 3, b.Cell(now), 8, now),
                Moves =
                [
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepLeft", weight: 4, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepLeft */ },
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepRight", weight: 2, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepRight */ },
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepLeft90", weight: 2, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepLeft90 */, DelaySeconds = 3.188, ActionSeconds = 3.188 },
                    BossMovePoe2.Melee("MAASGiantSnakeBossSweepRight90", weight: 2, cooldown: 12) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepRight90 */, DelaySeconds = 3.219, ActionSeconds = 3.219 },
                    BossMovePoe2.Circle("EASGiantSnakeBossVomit", radiusCells: 10, delaySeconds: 3.061, weight: 2, cooldown: 22, at: BossAim.Target) with { DamageMore = 0.161 /* spell, L30 */, ActionSeconds = 5.133 },
                    BossMovePoe2.Circle("EASGiantSnakeBossFlameBreathStart", radiusCells: 10, delaySeconds: 2.9, weight: 2, cooldown: 21, at: BossAim.Target) with { DamageMore = 0.161 /* spell, L30 */, ActionSeconds = 3 },
                    BossMovePoe2.Circle("GASkeletonSnakeBossHeadSlam", radiusCells: 12, delaySeconds: 1.797, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 2.5 /* attack GASkeletonSnakeBossHeadSlam */, ActionSeconds = 3.406 },
                    BossMovePoe2.Circle("GTSkeletonSnakeBossSoulerCoasterBarrage", radiusCells: 10, delaySeconds: 2.3, weight: 2, cooldown: 16, at: BossAim.Target) with { DamageMore = 0.478 /* spell GSSkeletonSnakeBossRibCageBarrageImpact, L30 */, ActionSeconds = 4 },
                    BossMovePoe2.Summon("SSMGiantSnakeBossVomit", "Metadata/Monsters/Skeletons/Maraketh/MarakethSkeletonUnarmedSnakeBossMinion", count: 3, cooldown: 20),
                    BossMovePoe2.Circle("EASGiantSnakeBossFlameBlastTrap", radiusCells: 10, delaySeconds: 0.579, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 1.851 /* spell GSSkeletonSnakeBossFlameBlast, L30 */, ActionSeconds = 4.963 },
                    BossMovePoe2.Circle("EAAGiantSnakeBossMultiSlam", radiusCells: 10, delaySeconds: 1.37, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 1 /* attack GASkeletonSnakeBossHeadSlamBodyDamage */, ActionSeconds = 5.766 },
                    BossMovePoe2.Circle("EASGiantSnakeBossBasicSlamLeft90Near", radiusCells: 10, delaySeconds: 1.744, weight: 2, cooldown: 6, at: BossAim.Target) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepLeft90 */, ActionSeconds = 1.744 },
                    BossMovePoe2.Circle("EASGiantSnakeBossBasicSlamRight90Near", radiusCells: 10, delaySeconds: 1.74, weight: 2, cooldown: 6, at: BossAim.Target) with { DamageMore = 2 /* attack MAASGiantSnakeBossSweepRight90 */, ActionSeconds = 1.74 },
                    BossMovePoe2.Summon("SSMGiantSnakeBossRagingSpirits", "Metadata/Monsters/SummonRagingSpirit/RagingSpirit", count: 3, cooldown: 20),
                    BossMovePoe2.Circle("GTGiantSnakeBossFlameBlastArena", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 1.851 /* spell GSSkeletonSnakeBossFlameBlast, L30 */ },
                ],
            },
        ],
    };

    /// <summary>Rudja, the Dread Engineer (G2_10_2, level 18): life 225 %, damage 275 %, attack 1500 ms; 17 moves, 13 triggered hits in the data.
    /// Arena: oil ground ignites from the flamethrower; dragging her through an undetonated grenade staggers her</summary>
    static BossScriptPoe2 Rudja() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Projectile("MPWRudjaGasGrenade", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.945, ActionSeconds = 0.945 },
                    BossMovePoe2.Projectile("MPWRudjaTarGrenade", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.945, ActionSeconds = 0.945 },
                    BossMovePoe2.Projectile("MPWRudjaFlashbang", weight: 2, cooldown: 3) with { DamageMore = 1 /* attack MPWRudjaFlashbang */, DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenade", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Circle("EASRudjaFlamethrowerLeft", radiusCells: 10, delaySeconds: 1.265, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.127 /* spell, L18 */, ActionSeconds = 5.033 },
                    BossMovePoe2.Circle("EASRudjaFlamethrowerRight", radiusCells: 10, delaySeconds: 1.265, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.127 /* spell, L18 */, ActionSeconds = 5.033 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenadeUnderhand", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.945, ActionSeconds = 0.945 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenadeTargetLocationLow", weight: 2, cooldown: 8) with { DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenadeTargetLocationHigh", weight: 2, cooldown: 8) with { DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Melee("MAASRudjaEnragedAttacks", weight: 2, cooldown: 4) with { ActionSeconds = 2.266 },
                ],
            },
            new BossPhasePoe2("Enraged", EnterBelow: 0.5)
            {
                States = [("enraged", 1)],
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Projectile("MPWRudjaGasGrenade", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.945, ActionSeconds = 0.945 },
                    BossMovePoe2.Projectile("MPWRudjaTarGrenade", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.945, ActionSeconds = 0.945 },
                    BossMovePoe2.Projectile("MPWRudjaFlashbang", weight: 2, cooldown: 3) with { DamageMore = 1 /* attack MPWRudjaFlashbang */, DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenade", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Circle("EASRudjaFlamethrowerLeft", radiusCells: 10, delaySeconds: 1.265, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.127 /* spell, L18 */, ActionSeconds = 5.033 },
                    BossMovePoe2.Circle("EASRudjaFlamethrowerRight", radiusCells: 10, delaySeconds: 1.265, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.127 /* spell, L18 */, ActionSeconds = 5.033 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenadeUnderhand", weight: 2, cooldown: 6.5) with { DelaySeconds = 0.945, ActionSeconds = 0.945 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenadeTargetLocationLow", weight: 2, cooldown: 8) with { DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Projectile("MPWRudjaExplosiveGrenadeTargetLocationHigh", weight: 2, cooldown: 8) with { DelaySeconds = 0.878, ActionSeconds = 0.878 },
                    BossMovePoe2.Melee("MAASRudjaEnragedAttacks", weight: 2, cooldown: 4) with { ActionSeconds = 2.266 },
                    BossMovePoe2.Circle("EASRudjaFlameSpin", radiusCells: 10, delaySeconds: 2.3, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.388 /* spell, L18 */, ActionSeconds = 8.06 },
                    BossMovePoe2.Circle("EAARudjaEnragedAttacks", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 4, at: BossAim.Target) with { ActionSeconds = 2.266 },
                ],
            },
        ],
    };

    /// <summary>Jamanra, the Abomination (G2_12, level 31): life 600 %, damage 200 %, attack 1500 ms; 14 moves, 22 triggered hits in the data.
    /// Arena: Sandstorm (CTS5PerennialKingSandstorm): hide behind Sekhema Asala's shield; King's Attendants rush the player meanwhile; tornadoes roam (MDPerennialKingTornado)</summary>
    static BossScriptPoe2 JamanraAbomination() => new()
    {
        Adds = [("Metadata/Monsters/PerennialKingStage2/PerennialKingCorpseFriend1", 1)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Circle("GSPerennialKingBasicLightningZap", radiusCells: 10, delaySeconds: 0.8, weight: 4, at: BossAim.Target) with { DamageMore = 0.658 /* spell, L31 */ },
                    BossMovePoe2.Melee("MASPerennialKingSandWhip", weight: 2, cooldown: 6) with { DamageMore = 0.75 /* attack MASPerennialKingSandWhip */ },
                    BossMovePoe2.Circle("EASPerennialKingBeaconBolts", radiusCells: 10, delaySeconds: 0.482, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 3.173 },
                    BossMovePoe2.Circle("EASPerennialKingLightningSpray", radiusCells: 10, delaySeconds: 0.457, weight: 2, cooldown: 22.5, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 4.824 },
                    BossMovePoe2.Circle("EASPerennialKingBeaconOrbitStart", radiusCells: 10, delaySeconds: 0.48, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.669 /* spell GSPerennialKingBeaconOrbitLightningBeam, L31 */, ActionSeconds = 0.48 },
                    BossMovePoe2.Projectile("MPWPerennialKingGlassSpearToss", weight: 2, cooldown: 18) with { DamageMore = 1 /* attack MPWPerennialKingGlassSpearToss */, DelaySeconds = 1.769, ActionSeconds = 1.769 },
                    BossMovePoe2.Circle("GAPerennialKingGlassSwordSlam", radiusCells: 12, delaySeconds: 2.482, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 4.5 /* attack GAPerennialKingGlassSwordSlam */, ActionSeconds = 2.482 },
                    BossMovePoe2.Circle("EAAPerennialKingGlassSwordFence", radiusCells: 10, delaySeconds: 2.421, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.185 /* spell GSPerennialKingGlassSwordFenceZap, L31 */, ActionSeconds = 2.68 },
                    BossMovePoe2.Circle("GAPerennialKingAxeCleave", radiusCells: 12, delaySeconds: 1.85, weight: 2, cooldown: 26, at: BossAim.Target) with { DamageMore = 4 /* attack GAPerennialKingAxeCleave */, ActionSeconds = 1.85 },
                    BossMovePoe2.Circle("MDPerennialKingObsidianStorm", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 32, at: BossAim.Target) with { DamageMore = 1 /* attack GAPerennialKingObsidianStormImpact */, ActionSeconds = 3.472 },
                    BossMovePoe2.Circle("MDPerennialKingTornado", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 2.863 },
                ],
            },
            new BossPhasePoe2("Obsidian Shards", EnterBelow: 0.5)
            {
                Moves =
                [
                    BossMovePoe2.Circle("GSPerennialKingBasicLightningZap", radiusCells: 10, delaySeconds: 0.8, weight: 4, at: BossAim.Target) with { DamageMore = 0.658 /* spell, L31 */ },
                    BossMovePoe2.Melee("MASPerennialKingSandWhip", weight: 2, cooldown: 6) with { DamageMore = 0.75 /* attack MASPerennialKingSandWhip */ },
                    BossMovePoe2.Circle("EASPerennialKingBeaconBolts", radiusCells: 10, delaySeconds: 0.482, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 3.173 },
                    BossMovePoe2.Circle("EASPerennialKingLightningSpray", radiusCells: 10, delaySeconds: 0.457, weight: 2, cooldown: 22.5, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 4.824 },
                    BossMovePoe2.Circle("EASPerennialKingBeaconOrbitStart", radiusCells: 10, delaySeconds: 0.48, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.669 /* spell GSPerennialKingBeaconOrbitLightningBeam, L31 */, ActionSeconds = 0.48 },
                    BossMovePoe2.Projectile("MPWPerennialKingGlassSpearToss", weight: 2, cooldown: 18) with { DamageMore = 1 /* attack MPWPerennialKingGlassSpearToss */, DelaySeconds = 1.769, ActionSeconds = 1.769 },
                    BossMovePoe2.Circle("GAPerennialKingGlassSwordSlam", radiusCells: 12, delaySeconds: 2.482, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 4.5 /* attack GAPerennialKingGlassSwordSlam */, ActionSeconds = 2.482 },
                    BossMovePoe2.Circle("GAPerennialKingAxeCleave", radiusCells: 12, delaySeconds: 1.85, weight: 2, cooldown: 26, at: BossAim.Target) with { DamageMore = 4 /* attack GAPerennialKingAxeCleave */, ActionSeconds = 1.85 },
                    BossMovePoe2.Circle("MDPerennialKingObsidianStorm", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 32, at: BossAim.Target) with { DamageMore = 1 /* attack GAPerennialKingObsidianStormImpact */, ActionSeconds = 3.472 },
                    BossMovePoe2.Circle("MDPerennialKingTornado", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 2.863 },
                    BossMovePoe2.Projectile("GPAPerennialKingGlassSpearMultiToss", weight: 2, cooldown: 13) with { DamageMore = 1 /* attack GPAPerennialKingGlassSpearMultiToss */, DelaySeconds = 0.5, ActionSeconds = 3.64 },
                ],
            },
            new BossPhasePoe2("Obsidian Turbine", EnterBelow: 0.25)
            {
                Moves =
                [
                    BossMovePoe2.Circle("GSPerennialKingBasicLightningZap", radiusCells: 10, delaySeconds: 0.8, weight: 4, at: BossAim.Target) with { DamageMore = 0.658 /* spell, L31 */ },
                    BossMovePoe2.Melee("MASPerennialKingSandWhip", weight: 2, cooldown: 6) with { DamageMore = 0.75 /* attack MASPerennialKingSandWhip */ },
                    BossMovePoe2.Circle("EASPerennialKingBeaconBolts", radiusCells: 10, delaySeconds: 0.482, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 3.173 },
                    BossMovePoe2.Circle("EASPerennialKingLightningSpray", radiusCells: 10, delaySeconds: 0.457, weight: 2, cooldown: 22.5, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 4.824 },
                    BossMovePoe2.Circle("EASPerennialKingBeaconOrbitStart", radiusCells: 10, delaySeconds: 0.48, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.669 /* spell GSPerennialKingBeaconOrbitLightningBeam, L31 */, ActionSeconds = 0.48 },
                    BossMovePoe2.Projectile("MPWPerennialKingGlassSpearToss", weight: 2, cooldown: 18) with { DamageMore = 1 /* attack MPWPerennialKingGlassSpearToss */, DelaySeconds = 1.769, ActionSeconds = 1.769 },
                    BossMovePoe2.Circle("GAPerennialKingGlassSwordSlam", radiusCells: 12, delaySeconds: 2.482, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 4.5 /* attack GAPerennialKingGlassSwordSlam */, ActionSeconds = 2.482 },
                    BossMovePoe2.Circle("GAPerennialKingAxeCleave", radiusCells: 12, delaySeconds: 1.85, weight: 2, cooldown: 26, at: BossAim.Target) with { DamageMore = 4 /* attack GAPerennialKingAxeCleave */, ActionSeconds = 1.85 },
                    BossMovePoe2.Circle("MDPerennialKingObsidianStorm", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 32, at: BossAim.Target) with { DamageMore = 1 /* attack GAPerennialKingObsidianStormImpact */, ActionSeconds = 3.472 },
                    BossMovePoe2.Circle("MDPerennialKingTornado", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.313 /* spell, L31 */, ActionSeconds = 2.863 },
                    BossMovePoe2.Circle("SOPerennialKingObsidianMinigun", radiusCells: 10, delaySeconds: 0.256, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.5 /* attack MPWPerennialKingObsidianMinigun */, ActionSeconds = 0.256 },
                ],
            },
        ],
    };

    /// <summary>Rootdredge (G3_1, level 33): life 240 %, damage 200 %, attack 1500 ms; 14 moves, 5 triggered hits in the data.
    /// Arena: corpses detonate (Detonate Dead); Volatile Curse marks the zombies</summary>
    static BossScriptPoe2 Rootdredge() => new()
    {
        Adds = [("Metadata/Monsters/BogBodies/BogCorpseOffensiveSummon", 3), ("Metadata/Monsters/BogBodies/BogCorpseDefensiveSummon", 2)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Summon("EGDredgeFiendBossZombieCall", "Metadata/Monsters/BogBodies/BogCorpseOffensiveSummon", count: 3, cooldown: 22.5),
                    BossMovePoe2.Circle("EGDredgeShamanBossDetonateDead", radiusCells: 10, delaySeconds: 2.03, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 1.67 /* spell, L33 */, ActionSeconds = 2.03 },
                    BossMovePoe2.Circle("GSDredgeShamanBossVolatileDeadSingle", radiusCells: 10, delaySeconds: 0.493, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 1.67 /* spell, L33 */, ActionSeconds = 0.493 },
                    BossMovePoe2.Circle("GSDredgeShamanBossVolatileDead", radiusCells: 10, delaySeconds: 0.493, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 1.67 /* spell, L33 */, ActionSeconds = 0.493 },
                    BossMovePoe2.Circle("GTDredgeFiendShamanBossZombieLeft", radiusCells: 10, delaySeconds: 0.803, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.079 /* spell, L33 */, ActionSeconds = 0.803 },
                    BossMovePoe2.Circle("GTDredgeFiendShamanBossZombieRight", radiusCells: 10, delaySeconds: 0.791, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.079 /* spell, L33 */, ActionSeconds = 0.791 },
                    BossMovePoe2.Circle("DredgeFiendShamanBossQuicksand", radiusCells: 10, delaySeconds: 1.115, weight: 2, cooldown: 6.5, at: BossAim.Target) with { DamageMore = 0.079 /* spell, L33 */, ActionSeconds = 1.115 },
                    BossMovePoe2.Circle("GTDredgeFiendShamanBossZombieBullrush", radiusCells: 10, delaySeconds: 0.804, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.079 /* spell, L33 */, ActionSeconds = 0.804 },
                    BossMovePoe2.Circle("GTDredgeFiendShamanBossZombieWall", radiusCells: 10, delaySeconds: 0.804, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.079 /* spell, L33 */, ActionSeconds = 0.804 },
                    BossMovePoe2.Circle("GTDredgeFiendShamanBossZombieCircleOffensive", radiusCells: 10, delaySeconds: 0.804, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.079 /* spell, L33 */, ActionSeconds = 0.804 },
                    BossMovePoe2.Circle("GTDredgeFiendShamanBossZombieCircleDefensive", radiusCells: 10, delaySeconds: 0.804, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.079 /* spell, L33 */, ActionSeconds = 0.804 },
                    BossMovePoe2.Summon("SSMDredgeFiendShamanBossZombieOffense", "Metadata/Monsters/BogBodies/BogCorpseOffensiveSummon", count: 2, cooldown: 20),
                    BossMovePoe2.Summon("SSMDredgeFiendShamanBossZombieDefense", "Metadata/Monsters/BogBodies/BogCorpseDefensiveSummon", count: 2, cooldown: 20),
                ],
            },
        ],
    };

    /// <summary>Mighty Silverfist (G3_3, level 34): life 250 %, damage 463 %, attack 1995 ms; 6 moves, 3 triggered hits in the data.
    /// Arena: open jungle arena</summary>
    static BossScriptPoe2 MightySilverfist() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Melee("EAAQuadrillaBossCleaveLeft", weight: 2, cooldown: 6.5) with { DelaySeconds = 2.166, ActionSeconds = 2.213 },
                    BossMovePoe2.Melee("EAAQuadrillaBossCleaveRight", weight: 2, cooldown: 6.5) with { DelaySeconds = 1.941, ActionSeconds = 2 },
                    BossMovePoe2.Melee("EAAQuadrillaBossSpin", weight: 2, cooldown: 16) with { DelaySeconds = 3.621, ActionSeconds = 3.671 },
                    BossMovePoe2.Circle("EAAQuadrillaBossSlam", radiusCells: 10, delaySeconds: 1.162, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 3, ActionSeconds = 2.4 },
                    BossMovePoe2.Melee("DTTQuadrillaCommandoRoll", weight: 2, cooldown: 8) with { ActionSeconds = 1.3 },
                ],
            },
        ],
    };

    /// <summary>Xyclucian, the Chimera (G3_5, level 36): life 288 %, damage 250 %, attack 1500 ms; 17 moves, 17 triggered hits in the data.
    /// Arena: stone pillars block most ranged attacks</summary>
    static BossScriptPoe2 Xyclucian() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("GAChimeraBossGroundslam", radiusCells: 12, delaySeconds: 2.161, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 2.5 /* attack GAChimeraBossGroundslam */, ActionSeconds = 2.161 },
                    BossMovePoe2.Melee("DTTChimeraBossLeap", weight: 2, cooldown: 9) with { DamageMore = 1.65 /* attack GAChimeraBossLeapImpact */, DelaySeconds = 0.3, ActionSeconds = 0.973 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossLightningBreath", weight: 2, cooldown: 20) with { DamageMore = 0.375 /* spell, L36 */, DelaySeconds = 1.552, ActionSeconds = 2.34 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossChaosSpray", weight: 2, cooldown: 20) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 0.916, ActionSeconds = 3.858 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFrostBreath", radiusCells: 10, delaySeconds: 1.603, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.082 /* spell GSChimeraWetlandsBossFrostBreathImpact, L36 */, ActionSeconds = 4.244 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFireSpray", radiusCells: 10, delaySeconds: 1.249, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.167 /* spell, L36 */, ActionSeconds = 2.754 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossFireball", weight: 2, cooldown: 15) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 1.041, ActionSeconds = 1.041 },
                    BossMovePoe2.Circle("EASChimeraWetlandsBossDragonBreath", radiusCells: 10, delaySeconds: 0.528, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.667 /* spell, L36 */, ActionSeconds = 5.924 },
                    BossMovePoe2.Circle("EAAChimeraBossForwardDash180", radiusCells: 10, delaySeconds: 0.463, weight: 2, cooldown: 7, at: BossAim.Target) with { DamageMore = 0.417 /* spell, L36 */, ActionSeconds = 0.9 },
                    BossMovePoe2.Circle("EAAChimeraBossWindBlast180", radiusCells: 10, delaySeconds: 0.836, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5 /* attack GAChimeraBossWindBlast */, ActionSeconds = 0.836 },
                ],
            },
            new BossPhasePoe2("High Ground", EnterBelow: 0.75)
            {
                EnterEffect = "CTS3ChimeraBossOffScreenToPillar",
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("GAChimeraBossGroundslam", radiusCells: 12, delaySeconds: 2.161, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 2.5 /* attack GAChimeraBossGroundslam */, ActionSeconds = 2.161 },
                    BossMovePoe2.Melee("DTTChimeraBossLeap", weight: 2, cooldown: 9) with { DamageMore = 1.65 /* attack GAChimeraBossLeapImpact */, DelaySeconds = 0.3, ActionSeconds = 0.973 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossLightningBreath", weight: 2, cooldown: 20) with { DamageMore = 0.375 /* spell, L36 */, DelaySeconds = 1.552, ActionSeconds = 2.34 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossChaosSpray", weight: 2, cooldown: 20) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 0.916, ActionSeconds = 3.858 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFrostBreath", radiusCells: 10, delaySeconds: 1.603, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.082 /* spell GSChimeraWetlandsBossFrostBreathImpact, L36 */, ActionSeconds = 4.244 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFireSpray", radiusCells: 10, delaySeconds: 1.249, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.167 /* spell, L36 */, ActionSeconds = 2.754 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossFireball", weight: 2, cooldown: 15) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 1.041, ActionSeconds = 1.041 },
                    BossMovePoe2.Circle("EASChimeraWetlandsBossDragonBreath", radiusCells: 10, delaySeconds: 0.528, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.667 /* spell, L36 */, ActionSeconds = 5.924 },
                    BossMovePoe2.Circle("EAAChimeraBossForwardDash180", radiusCells: 10, delaySeconds: 0.463, weight: 2, cooldown: 7, at: BossAim.Target) with { DamageMore = 0.417 /* spell, L36 */, ActionSeconds = 0.9 },
                    BossMovePoe2.Circle("EAAChimeraBossWindBlast180", radiusCells: 10, delaySeconds: 0.836, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5 /* attack GAChimeraBossWindBlast */, ActionSeconds = 0.836 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossChaosSprayPillar", weight: 2, cooldown: 20) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 0.916, ActionSeconds = 3.858 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossFireballPillar", weight: 2, cooldown: 4) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 1.041, ActionSeconds = 1.041 },
                ],
            },
            new BossPhasePoe2("High Ground", EnterBelow: 0.5)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("GAChimeraBossGroundslam", radiusCells: 12, delaySeconds: 2.161, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 2.5 /* attack GAChimeraBossGroundslam */, ActionSeconds = 2.161 },
                    BossMovePoe2.Melee("DTTChimeraBossLeap", weight: 2, cooldown: 9) with { DamageMore = 1.65 /* attack GAChimeraBossLeapImpact */, DelaySeconds = 0.3, ActionSeconds = 0.973 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossLightningBreath", weight: 2, cooldown: 20) with { DamageMore = 0.375 /* spell, L36 */, DelaySeconds = 1.552, ActionSeconds = 2.34 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossChaosSpray", weight: 2, cooldown: 20) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 0.916, ActionSeconds = 3.858 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFrostBreath", radiusCells: 10, delaySeconds: 1.603, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.082 /* spell GSChimeraWetlandsBossFrostBreathImpact, L36 */, ActionSeconds = 4.244 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFireSpray", radiusCells: 10, delaySeconds: 1.249, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.167 /* spell, L36 */, ActionSeconds = 2.754 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossFireball", weight: 2, cooldown: 15) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 1.041, ActionSeconds = 1.041 },
                    BossMovePoe2.Circle("EASChimeraWetlandsBossDragonBreath", radiusCells: 10, delaySeconds: 0.528, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.667 /* spell, L36 */, ActionSeconds = 5.924 },
                    BossMovePoe2.Circle("EAAChimeraBossForwardDash180", radiusCells: 10, delaySeconds: 0.463, weight: 2, cooldown: 7, at: BossAim.Target) with { DamageMore = 0.417 /* spell, L36 */, ActionSeconds = 0.9 },
                    BossMovePoe2.Circle("EAAChimeraBossWindBlast180", radiusCells: 10, delaySeconds: 0.836, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5 /* attack GAChimeraBossWindBlast */, ActionSeconds = 0.836 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossChaosSprayPillar", weight: 2, cooldown: 20) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 0.916, ActionSeconds = 3.858 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossFireballPillar", weight: 2, cooldown: 4) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 1.041, ActionSeconds = 1.041 },
                ],
            },
            new BossPhasePoe2("High Ground", EnterBelow: 0.25)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("GAChimeraBossGroundslam", radiusCells: 12, delaySeconds: 2.161, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 2.5 /* attack GAChimeraBossGroundslam */, ActionSeconds = 2.161 },
                    BossMovePoe2.Melee("DTTChimeraBossLeap", weight: 2, cooldown: 9) with { DamageMore = 1.65 /* attack GAChimeraBossLeapImpact */, DelaySeconds = 0.3, ActionSeconds = 0.973 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossLightningBreath", weight: 2, cooldown: 20) with { DamageMore = 0.375 /* spell, L36 */, DelaySeconds = 1.552, ActionSeconds = 2.34 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossChaosSpray", weight: 2, cooldown: 20) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 0.916, ActionSeconds = 3.858 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFrostBreath", radiusCells: 10, delaySeconds: 1.603, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.082 /* spell GSChimeraWetlandsBossFrostBreathImpact, L36 */, ActionSeconds = 4.244 },
                    BossMovePoe2.Circle("GSChimeraWetlandsBossFireSpray", radiusCells: 10, delaySeconds: 1.249, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.167 /* spell, L36 */, ActionSeconds = 2.754 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossFireball", weight: 2, cooldown: 15) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 1.041, ActionSeconds = 1.041 },
                    BossMovePoe2.Circle("EASChimeraWetlandsBossDragonBreath", radiusCells: 10, delaySeconds: 0.528, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.667 /* spell, L36 */, ActionSeconds = 5.924 },
                    BossMovePoe2.Circle("EAAChimeraBossForwardDash180", radiusCells: 10, delaySeconds: 0.463, weight: 2, cooldown: 7, at: BossAim.Target) with { DamageMore = 0.417 /* spell, L36 */, ActionSeconds = 0.9 },
                    BossMovePoe2.Circle("EAAChimeraBossWindBlast180", radiusCells: 10, delaySeconds: 0.836, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5 /* attack GAChimeraBossWindBlast */, ActionSeconds = 0.836 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossChaosSprayPillar", weight: 2, cooldown: 20) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 0.916, ActionSeconds = 3.858 },
                    BossMovePoe2.Projectile("MPSChimeraWetlandsBossFireballPillar", weight: 2, cooldown: 4) with { DamageMore = 0.059 /* spell, L36 */, DelaySeconds = 1.041, ActionSeconds = 1.041 },
                ],
            },
        ],
    };

    /// <summary>Blackjaw, the Remnant (G3_6_1, level 37): life 263 %, damage 281 %, attack 1500 ms; 10 moves, 20 triggered hits in the data.
    /// Arena: braziers blaze (EGBlackJawBrasierBlaze)</summary>
    static BossScriptPoe2 Blackjaw() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedFire", weight: 4),
                    BossMovePoe2.Circle("GABlackJawSlam", radiusCells: 12, delaySeconds: 1.032, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 1.75 /* attack GABlackJawSlam */, ActionSeconds = 1.032 },
                    BossMovePoe2.Melee("DTTBlackJawLeap", weight: 2, cooldown: 10) with { DamageMore = 1 /* attack DTTBlackJawLeap */, DelaySeconds = 1.67, ActionSeconds = 1.67 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathLacerate", radiusCells: 10, delaySeconds: 2.332, weight: 2, cooldown: 16, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 5.733 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathSpin", radiusCells: 10, delaySeconds: 3.042, weight: 2, cooldown: 14, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 3.042 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathR", radiusCells: 10, delaySeconds: 0.82, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 1.84 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathL", radiusCells: 10, delaySeconds: 0.715, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 1.675 },
                    BossMovePoe2.Circle("GABlackJawSlamFire", radiusCells: 12, delaySeconds: 1.032, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.032 },
                ],
            },
            new BossPhasePoe2("Enraged slams", EnterBelow: 0.5)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedFire", weight: 4),
                    BossMovePoe2.Circle("GABlackJawSlam", radiusCells: 12, delaySeconds: 1.032, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 1.75 /* attack GABlackJawSlam */, ActionSeconds = 1.032 },
                    BossMovePoe2.Melee("DTTBlackJawLeap", weight: 2, cooldown: 10) with { DamageMore = 1 /* attack DTTBlackJawLeap */, DelaySeconds = 1.67, ActionSeconds = 1.67 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathLacerate", radiusCells: 10, delaySeconds: 2.332, weight: 2, cooldown: 16, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 5.733 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathSpin", radiusCells: 10, delaySeconds: 3.042, weight: 2, cooldown: 14, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 3.042 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathR", radiusCells: 10, delaySeconds: 0.82, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 1.84 },
                    BossMovePoe2.Circle("EASBlackJawFireBreathL", radiusCells: 10, delaySeconds: 0.715, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.741 /* spell, L37 */, ActionSeconds = 1.675 },
                    BossMovePoe2.Circle("GABlackJawSlamFire", radiusCells: 12, delaySeconds: 1.032, weight: 2, cooldown: 8, at: BossAim.Target) with { ActionSeconds = 1.032 },
                    BossMovePoe2.Circle("EAABlackJawTripleSlam", radiusCells: 10, delaySeconds: 0.966, weight: 2, cooldown: 16, at: BossAim.Target) with { DamageMore = 1.75, ActionSeconds = 2.937 },
                ],
            },
        ],
    };

    /// <summary>Zicoatl, Warden of the Core (G3_6_2, level 38): life 288 %, damage 208 %, attack 1500 ms; 10 moves, 16 triggered hits in the data.
    /// Arena: lightning fonts around the room arc to each other and fire lasers at the boss (Lightning Conduit, Arcing Surge)</summary>
    static BossScriptPoe2 Zicoatl() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUniqueDoNotFaceTarget", weight: 4),
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUniqueDoNotFaceTargetOffhand", weight: 2, cooldown: 4) with { DelaySeconds = 0.782, ActionSeconds = 0.782 },
                    BossMovePoe2.Circle("EASVaalStatueBossSnakeBarrage", radiusCells: 10, delaySeconds: 0.534, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 1.75 /* attack GAVaalStatueBossSnakeBarrage */, ActionSeconds = 1.375 },
                    BossMovePoe2.Circle("EASVaalBossStatueLaserCrisCross", radiusCells: 10, delaySeconds: 0.672, weight: 2, cooldown: 11, at: BossAim.Target) with { DamageMore = 1.301 /* spell GSVaalStatueBossComboLaser, L38 */, ActionSeconds = 0.672 },
                    BossMovePoe2.Circle("EGVaalStatueBossWallToBallLasers", radiusCells: 10, delaySeconds: 0.73, weight: 2, cooldown: 16, at: BossAim.Target) with { DamageMore = 2.002 /* spell, L38 */, ActionSeconds = 1.688 },
                    BossMovePoe2.Circle("MDVaalBossStatueFrontToBack", radiusCells: 10, delaySeconds: 0.53, weight: 2, cooldown: 11, at: BossAim.Target) with { DamageMore = 2.002 /* spell GSVaalStatueBossWallToBallLasers, L38 */, ActionSeconds = 0.53 },
                    BossMovePoe2.Circle("MDVaalBossStatueFocusExplosion", radiusCells: 10, delaySeconds: 1.171, weight: 2, cooldown: 11, at: BossAim.Target) with { ActionSeconds = 1.171 },
                    BossMovePoe2.Circle("MDVaalBossStatueLeftRightCombo", radiusCells: 10, delaySeconds: 0.73, weight: 2, cooldown: 11, at: BossAim.Target) with { DamageMore = 1.301 /* spell GSVaalStatueBossComboLaser, L38 */, ActionSeconds = 1.688 },
                    BossMovePoe2.Circle("MDVaalBossStatueBallLightning", radiusCells: 10, delaySeconds: 1.6, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 2.002 /* spell GSVaalStatueBossWallToBallLasers, L38 */, ActionSeconds = 2.673 },
                    BossMovePoe2.Circle("GSVaalStatueBossTriangleSlam", radiusCells: 10, delaySeconds: 4.87, weight: 2, cooldown: 16, at: BossAim.Target) with { DamageMore = 3.203 /* spell, L38 */, ActionSeconds = 5.871 },
                ],
            },
        ],
    };

    /// <summary>Ignagduk, the Bog Witch (G3_7, level 40): life 288 %, damage 250 %, attack 1500 ms; 23 moves, 37 triggered hits in the data.
    /// Arena: bone clusters; two effigies send flame walls across the arena</summary>
    static BossScriptPoe2 Ignagduk() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Circle("GSIgnagdukBoneBlast", radiusCells: 10, delaySeconds: 0.052, weight: 4, at: BossAim.Target) with { DamageMore = 1.082 /* spell, L40 */, ActionSeconds = 0.052 },
                    BossMovePoe2.Circle("GTIgnagdukSpikeCascadeLeft", radiusCells: 10, delaySeconds: 1.607, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 1.607 },
                    BossMovePoe2.Circle("GTIgnagdukSpikeCascadeRight", radiusCells: 10, delaySeconds: 1.795, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 1.795 },
                    BossMovePoe2.Circle("GTIgnagdukBoneWall1", radiusCells: 10, delaySeconds: 0.923, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 0.923 },
                    BossMovePoe2.Circle("GTIgnagdukBoneWall2", radiusCells: 10, delaySeconds: 1.007, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.998 /* spell MPSIgnagdukBigFireProj2, L40 */, ActionSeconds = 1.361 },
                    BossMovePoe2.Circle("GTIgnagdukBoneWall3", radiusCells: 10, delaySeconds: 0.923, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 0.923 },
                    BossMovePoe2.Melee("DTTIgnagdukBogWitchDashBone", weight: 2, cooldown: 6) with { DamageMore = 1 /* attack GAIgnagdukDashImpactBone */, DelaySeconds = 0.485, ActionSeconds = 1.603 },
                    BossMovePoe2.Circle("GTIgnagdukBoneBlast", radiusCells: 10, delaySeconds: 0.662, weight: 2, cooldown: 17.5, at: BossAim.Target) with { DamageMore = 1.082 /* spell GSIgnagdukBoneBlast, L40 */, ActionSeconds = 0.662 },
                    BossMovePoe2.Melee("TCIgnadukBroomChargeNoEnd", weight: 2, cooldown: 20),
                    BossMovePoe2.Melee("TCIgnadukBroomChargeNoStartNoEnd", weight: 2, cooldown: 4),
                    BossMovePoe2.Melee("TCIgnadukBroomChargeNoStart", weight: 2, cooldown: 4),
                    BossMovePoe2.Melee("TCIgnadukBroomChargeCrash", weight: 2, cooldown: 4),
                    BossMovePoe2.Projectile("MPSIgnagdukBigFireProj2", weight: 2, cooldown: 5) with { DamageMore = 0.998 /* spell, L40 */, DelaySeconds = 0.923, ActionSeconds = 0.923 },
                    BossMovePoe2.Circle("GTIgnagdukFireSuck", radiusCells: 10, delaySeconds: 1.611, weight: 2, cooldown: 17.5, at: BossAim.Target) with { DamageMore = 0.333 /* spell GSIgnadukFireSuck, L40 */, ActionSeconds = 1.614 },
                    BossMovePoe2.Melee("DTTIgnagdukBogWitchDashFlame", weight: 2, cooldown: 3) with { DamageMore = 1 /* attack GAIgnagdukDashImpactBone */, DelaySeconds = 0.485, ActionSeconds = 1.603 },
                    BossMovePoe2.Circle("GTIgnagdukBoneSpearArc", radiusCells: 10, delaySeconds: 0.467, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.333 /* spell GPSIgnagdukBoneSpear, L40 */, ActionSeconds = 2.286 },
                    BossMovePoe2.Circle("EASIgnagdukArenaBoneSpearSummon", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.333 /* spell GPSIgnagdukBoneSpear, L40 */, ActionSeconds = 2.199 },
                ],
            },
            new BossPhasePoe2("Effigies", EnterBelow: 0.75)
            {
                States = [("broombreak", 1)],
                Moves =
                [
                    BossMovePoe2.Circle("GSIgnagdukBoneBlast", radiusCells: 10, delaySeconds: 0.052, weight: 4, at: BossAim.Target) with { DamageMore = 1.082 /* spell, L40 */, ActionSeconds = 0.052 },
                    BossMovePoe2.Circle("GTIgnagdukSpikeCascadeLeft", radiusCells: 10, delaySeconds: 1.607, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 1.607 },
                    BossMovePoe2.Circle("GTIgnagdukSpikeCascadeRight", radiusCells: 10, delaySeconds: 1.795, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 1.795 },
                    BossMovePoe2.Circle("GTIgnagdukBoneWall1", radiusCells: 10, delaySeconds: 0.923, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 0.923 },
                    BossMovePoe2.Circle("GTIgnagdukBoneWall2", radiusCells: 10, delaySeconds: 1.007, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.998 /* spell MPSIgnagdukBigFireProj2, L40 */, ActionSeconds = 1.361 },
                    BossMovePoe2.Circle("GTIgnagdukBoneWall3", radiusCells: 10, delaySeconds: 0.923, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 0.699 /* spell, L40 */, ActionSeconds = 0.923 },
                    BossMovePoe2.Melee("DTTIgnagdukBogWitchDashBone", weight: 2, cooldown: 6) with { DamageMore = 1 /* attack GAIgnagdukDashImpactBone */, DelaySeconds = 0.485, ActionSeconds = 1.603 },
                    BossMovePoe2.Circle("GTIgnagdukBoneBlast", radiusCells: 10, delaySeconds: 0.662, weight: 2, cooldown: 17.5, at: BossAim.Target) with { DamageMore = 1.082 /* spell GSIgnagdukBoneBlast, L40 */, ActionSeconds = 0.662 },
                    BossMovePoe2.Melee("TCIgnadukBroomChargeNoStartNoEnd", weight: 2, cooldown: 4),
                    BossMovePoe2.Melee("TCIgnadukBroomChargeNoStart", weight: 2, cooldown: 4),
                    BossMovePoe2.Melee("TCIgnadukBroomChargeCrash", weight: 2, cooldown: 4),
                    BossMovePoe2.Projectile("MPSIgnagdukBigFireProj2", weight: 2, cooldown: 5) with { DamageMore = 0.998 /* spell, L40 */, DelaySeconds = 0.923, ActionSeconds = 0.923 },
                    BossMovePoe2.Circle("GTIgnagdukFireSuck", radiusCells: 10, delaySeconds: 1.611, weight: 2, cooldown: 17.5, at: BossAim.Target) with { DamageMore = 0.333 /* spell GSIgnadukFireSuck, L40 */, ActionSeconds = 1.614 },
                    BossMovePoe2.Melee("DTTIgnagdukBogWitchDashFlame", weight: 2, cooldown: 3) with { DamageMore = 1 /* attack GAIgnagdukDashImpactBone */, DelaySeconds = 0.485, ActionSeconds = 1.603 },
                    BossMovePoe2.Circle("GTIgnagdukBoneSpearArc", radiusCells: 10, delaySeconds: 0.467, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.333 /* spell GPSIgnagdukBoneSpear, L40 */, ActionSeconds = 2.286 },
                    BossMovePoe2.Circle("EASIgnagdukArenaBoneSpearSummon", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.333 /* spell GPSIgnagdukBoneSpear, L40 */, ActionSeconds = 2.199 },
                    BossMovePoe2.Projectile("MPSIgnagdukBigFireProj", weight: 2, cooldown: 5) with { DamageMore = 0.998 /* spell, L40 */, DelaySeconds = 0.915, ActionSeconds = 0.915 },
                    BossMovePoe2.Circle("EASIgnagdukFirewall", radiusCells: 10, delaySeconds: 1.795, weight: 2, cooldown: 15, at: BossAim.Target) with { ActionSeconds = 1.795 },
                    BossMovePoe2.Projectile("GPSIgnagdukFireSpray", weight: 2, cooldown: 20) with { DamageMore = 0.666 /* spell, L40 */, DelaySeconds = 1.607, ActionSeconds = 1.607 },
                    BossMovePoe2.Circle("EASIgnagdukBossFireWave", radiusCells: 10, delaySeconds: 1.611, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 1.29 /* spell GSIngagdukFireWaveFull, L40 */, ActionSeconds = 1.614 },
                    BossMovePoe2.Circle("GSIgnagdukFlamethrower", radiusCells: 10, delaySeconds: 1.607, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.333 /* spell, L40 */, ActionSeconds = 1.607 },
                ],
            },
        ],
    };

    /// <summary>Mektul, the Forgemaster (G3_9, level 41): life 300 %, damage 250 %, attack 1995 ms; 12 moves, 14 triggered hits in the data.
    /// Arena: timer: molten gold covers the aqueduct in under 4 minutes; stalagmites explode as the gold nears or on his warcry</summary>
    static BossScriptPoe2 Mektul() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Melee("DTTForgeBossLeap", weight: 2, cooldown: 8) with { DelaySeconds = 0.9, ActionSeconds = 0.9 },
                    BossMovePoe2.Circle("EASForgeBossBrandExplosion", radiusCells: 10, delaySeconds: 0.389, weight: 2, cooldown: 22.5, at: BossAim.Target) with { DamageMore = 1.996 /* spell, L41 */, ActionSeconds = 0.389 },
                    BossMovePoe2.Circle("EAAVolcanicFissure", radiusCells: 10, delaySeconds: 2.284, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 0.5 /* attack GAFissureSlamSpikeDamage */, ActionSeconds = 2.743 },
                    BossMovePoe2.Circle("GTVaalForgeBossSunder1", radiusCells: 10, delaySeconds: 2.585, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 1.35, ActionSeconds = 2.585 },
                    BossMovePoe2.Melee("DTTForgeBossLeapLava", weight: 2, cooldown: 4),
                    BossMovePoe2.Circle("SOFissureSlamSpike", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5 },
                    BossMovePoe2.Circle("EGDetonateWarcry", radiusCells: 10, delaySeconds: 1.066, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 3 /* attack GAFissureWarcrySpikeDamage */, ActionSeconds = 1.066 },
                ],
            },
            new BossPhasePoe2("Reheat", EnterBelow: 0.5)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Melee("DTTForgeBossLeap", weight: 2, cooldown: 8) with { DelaySeconds = 0.9, ActionSeconds = 0.9 },
                    BossMovePoe2.Circle("EASForgeBossBrandExplosion", radiusCells: 10, delaySeconds: 0.389, weight: 2, cooldown: 22.5, at: BossAim.Target) with { DamageMore = 1.996 /* spell, L41 */, ActionSeconds = 0.389 },
                    BossMovePoe2.Circle("EAAVolcanicFissure", radiusCells: 10, delaySeconds: 2.284, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 0.5 /* attack GAFissureSlamSpikeDamage */, ActionSeconds = 2.743 },
                    BossMovePoe2.Circle("GTVaalForgeBossSunder1", radiusCells: 10, delaySeconds: 2.585, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 1.35, ActionSeconds = 2.585 },
                    BossMovePoe2.Melee("DTTForgeBossLeapLava", weight: 2, cooldown: 4),
                    BossMovePoe2.Circle("SOFissureSlamSpike", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 0.5 },
                    BossMovePoe2.Circle("EGDetonateWarcry", radiusCells: 10, delaySeconds: 1.066, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 3 /* attack GAFissureWarcrySpikeDamage */, ActionSeconds = 1.066 },
                    BossMovePoe2.Circle("MDForgeBossWaves1", radiusCells: 10, delaySeconds: 0.992, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 1.35 /* attack GAVaalForgeBossSunder1 */, ActionSeconds = 2.2 },
                    BossMovePoe2.Circle("MDForgeBossWaves2", radiusCells: 10, delaySeconds: 0.992, weight: 2, cooldown: 4, at: BossAim.Target) with { ActionSeconds = 2.2 },
                    BossMovePoe2.Circle("MDForgeBossWaves3", radiusCells: 10, delaySeconds: 0.992, weight: 2, cooldown: 4, at: BossAim.Target) with { ActionSeconds = 2.2 },
                    BossMovePoe2.Circle("MDForgeBossWaves4", radiusCells: 10, delaySeconds: 0.992, weight: 2, cooldown: 4, at: BossAim.Target) with { ActionSeconds = 2.2 },
                ],
            },
        ],
    };

    /// <summary>The Queen of Filth (G3_11, level 41): life 288 %, damage 300 %, attack 1500 ms; 13 moves, 9 triggered hits in the data.
    /// Arena: mushroom patches creep and chain-explode; Family Meeting summons flatheads</summary>
    static BossScriptPoe2 QueenOfFilth() => new()
    {
        Adds = [("Metadata/Monsters/Anchorite/AnchoriteFlathead", 5), ("Metadata/Monsters/QueenOfFilth/QueenOfFilthAuraVulnerability", 1), ("Metadata/Monsters/QueenOfFilth/QueenOfFilthAuraEnfeeble", 1), ("Metadata/Monsters/QueenOfFilth/QueenOfFilthAuraTempChains", 1)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("GSAntiAttackDebuff", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.416 /* spell, L41 */ },
                    BossMovePoe2.Circle("GSAntiCasterDebuff", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.416 /* spell, L41 */, ActionSeconds = 1.243 },
                    BossMovePoe2.Circle("GSAntiMinionDebuff", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 0.416 /* spell, L41 */ },
                    BossMovePoe2.Summon("EASSummonSpecificInbreds", "Metadata/Monsters/Anchorite/AnchoriteFlathead", count: 5, cooldown: 25),
                    BossMovePoe2.Projectile("GPSQueenOfFilthCorpseBall", weight: 2, cooldown: 30) with { DelaySeconds = 1.002, ActionSeconds = 3.482 },
                    BossMovePoe2.Circle("EASQueenOfFilthDoubleSlam", radiusCells: 10, delaySeconds: 0.868, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 1.8, ActionSeconds = 2.5 },
                    BossMovePoe2.Circle("EASQueenOfFilthRollSlam", radiusCells: 10, delaySeconds: 0.282, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 2 /* attack GAQueenOfFilthRollSlam1 */, ActionSeconds = 2.166 },
                    BossMovePoe2.Circle("GAQueenOfFilthOverheadSlam", radiusCells: 12, delaySeconds: 1.238, weight: 2, cooldown: 1, at: BossAim.Target) with { ActionSeconds = 1.238 },
                    BossMovePoe2.Summon("SSMQueenOfFilthVulnerability", "Metadata/Monsters/QueenOfFilth/QueenOfFilthAuraVulnerability", count: 1, cooldown: 12),
                    BossMovePoe2.Summon("SSMQueenOfFilthEnfeeble", "Metadata/Monsters/QueenOfFilth/QueenOfFilthAuraEnfeeble", count: 1, cooldown: 12),
                    BossMovePoe2.Melee("MAASQueenOfFilthCombo", weight: 2, cooldown: 8) with { DelaySeconds = 2.334, ActionSeconds = 2.334 },
                    BossMovePoe2.Summon("SSMQueenOfFilthTempChains", "Metadata/Monsters/QueenOfFilth/QueenOfFilthAuraTempChains", count: 1, cooldown: 12),
                ],
            },
        ],
    };

    /// <summary>Ketzuli, High Priest of the Sun (G3_12, level 42): life 288 %, damage 250 %, attack 1500 ms; 15 moves, 6 triggered hits in the data.
    /// Arena: black hole suns slow the player the closer they are</summary>
    static BossScriptPoe2 Ketzuli() => new()
    {
        Adds = [("Metadata/Monsters/VaalSunWorshipper/SunWorshipperBossBlackhole", 1), ("Metadata/Monsters/VaalSunWorshipper/SunWorshipperBossSunWall", 1)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Projectile("MPSSunWorshipperBasicProj", weight: 4) with { DamageMore = 1.081 /* spell, L42 */, DelaySeconds = 0.501, ActionSeconds = 0.501 },
                    BossMovePoe2.Circle("SunWorshipperFireLaser", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.499 /* spell SGLSunWorshipperEyeLaser, L42 */ },
                    BossMovePoe2.Circle("EASSunWorshipperSummonSuns", radiusCells: 10, delaySeconds: 0.265, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 7.316 },
                    BossMovePoe2.Melee("DTTSunWorshipperEnrageDash", weight: 2, cooldown: 4) with { DamageMore = 1 /* attack DTTSunWorshipperEnrageDash */ },
                    BossMovePoe2.Circle("SGLSunWorshipperEyeLaser", radiusCells: 10, delaySeconds: 1.113, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 0.499 /* spell, L42 */, ActionSeconds = 2.394 },
                    BossMovePoe2.Projectile("GPSSunWorshipperStarSwarm", weight: 2, cooldown: 20) with { DamageMore = 0.233 /* spell, L42 */, DelaySeconds = 0.612, ActionSeconds = 7 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonNeutronStar", radiusCells: 10, delaySeconds: 1.535, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.233 /* spell GPSSunWorshipperStarSwarm, L42 */, ActionSeconds = 1.535 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonOrbitSun", radiusCells: 10, delaySeconds: 0.557, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 0.611 },
                ],
            },
            new BossPhasePoe2("Intermission", EnterBelow: 0.66)
            {
                UntargetableSeconds = 8,
                Moves =
                [
                    BossMovePoe2.Projectile("MPSSunWorshipperBasicProj", weight: 4) with { DamageMore = 1.081 /* spell, L42 */, DelaySeconds = 0.501, ActionSeconds = 0.501 },
                    BossMovePoe2.Circle("SunWorshipperFireLaser", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.499 /* spell SGLSunWorshipperEyeLaser, L42 */ },
                    BossMovePoe2.Circle("EASSunWorshipperSummonSuns", radiusCells: 10, delaySeconds: 0.265, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 7.316 },
                    BossMovePoe2.Melee("DTTSunWorshipperEnrageDash", weight: 2, cooldown: 4) with { DamageMore = 1 /* attack DTTSunWorshipperEnrageDash */ },
                    BossMovePoe2.Circle("SGLSunWorshipperEyeLaser", radiusCells: 10, delaySeconds: 1.113, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 0.499 /* spell, L42 */, ActionSeconds = 2.394 },
                    BossMovePoe2.Projectile("GPSSunWorshipperStarSwarm", weight: 2, cooldown: 20) with { DamageMore = 0.233 /* spell, L42 */, DelaySeconds = 0.612, ActionSeconds = 7 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonNeutronStar", radiusCells: 10, delaySeconds: 1.535, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.233 /* spell GPSSunWorshipperStarSwarm, L42 */, ActionSeconds = 1.535 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonOrbitSun", radiusCells: 10, delaySeconds: 0.557, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 0.611 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonSunWall", radiusCells: 10, delaySeconds: 1.002, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 1.002 },
                ],
            },
            new BossPhasePoe2("Intermission", EnterBelow: 0.33)
            {
                UntargetableSeconds = 8,
                Moves =
                [
                    BossMovePoe2.Projectile("MPSSunWorshipperBasicProj", weight: 4) with { DamageMore = 1.081 /* spell, L42 */, DelaySeconds = 0.501, ActionSeconds = 0.501 },
                    BossMovePoe2.Circle("SunWorshipperFireLaser", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 0.499 /* spell SGLSunWorshipperEyeLaser, L42 */ },
                    BossMovePoe2.Circle("EASSunWorshipperSummonSuns", radiusCells: 10, delaySeconds: 0.265, weight: 2, cooldown: 30, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 7.316 },
                    BossMovePoe2.Melee("DTTSunWorshipperEnrageDash", weight: 2, cooldown: 4) with { DamageMore = 1 /* attack DTTSunWorshipperEnrageDash */ },
                    BossMovePoe2.Circle("SGLSunWorshipperEyeLaser", radiusCells: 10, delaySeconds: 1.113, weight: 2, cooldown: 18, at: BossAim.Target) with { DamageMore = 0.499 /* spell, L42 */, ActionSeconds = 2.394 },
                    BossMovePoe2.Projectile("GPSSunWorshipperStarSwarm", weight: 2, cooldown: 20) with { DamageMore = 0.233 /* spell, L42 */, DelaySeconds = 0.612, ActionSeconds = 7 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonNeutronStar", radiusCells: 10, delaySeconds: 1.535, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.233 /* spell GPSSunWorshipperStarSwarm, L42 */, ActionSeconds = 1.535 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonOrbitSun", radiusCells: 10, delaySeconds: 0.557, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 0.611 },
                    BossMovePoe2.Circle("EASSunWorshipperSummonSunWall", radiusCells: 10, delaySeconds: 1.002, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 2.078 /* spell, L42 */, ActionSeconds = 1.002 },
                ],
            },
        ],
    };

    /// <summary>Viper Napuatzi (G3_14, level 43): life 288 %, damage 250 %, attack 1380 ms; 22 moves, 17 triggered hits in the data.
    /// Arena: shield guard wall around the arena; Arakaali's Sting poisons the guards, a side-to-side wave shrinks the arena; stragglers remain after her death</summary>
    static BossScriptPoe2 ViperNapuatzi() => new()
    {
        Adds = [("Metadata/Monsters/VaalMonsters/ViperLegionnaire/ViperLegionnaireShieldNapuatzi", 1), ("Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatziSnakeMinion", 6)],
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Circle("GSViperNapuatziSpinSlam", radiusCells: 10, delaySeconds: 1.842, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 2.492 /* spell, L43 */, ActionSeconds = 1.884 },
                    BossMovePoe2.Summon("EGViperNapuatziSnakeSacrifice", "Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatziSnakeMinion", count: 3, cooldown: 30),
                    BossMovePoe2.Circle("ViperNapuatziSnakeSpark", radiusCells: 10, delaySeconds: 3, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 1.08 /* spell, L43 */, ActionSeconds = 3.6 },
                    BossMovePoe2.Melee("MAASViperNapuatziCombo", weight: 2, cooldown: 7) with { DamageMore = 1 /* attack MAASViperNapuatziCombo */, DelaySeconds = 2.003, ActionSeconds = 3.066 },
                    BossMovePoe2.Melee("MAASViperNapuatziSerpentStrike", weight: 2, cooldown: 40) with { DamageMore = 0.8 /* attack MAASViperNapuatziSerpentStrike */, DelaySeconds = 2.221, ActionSeconds = 3.8 },
                    BossMovePoe2.Circle("ViperNapuatziLightningSpear", radiusCells: 10, delaySeconds: 1.305, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 1.5 /* attack ViperNapuatziLightningSpear */, ActionSeconds = 2.466 },
                    BossMovePoe2.Melee("MAASViperNapuatziCombo2", weight: 2, cooldown: 7) with { DamageMore = 0.8 /* attack MAASViperNapuatziCombo2 */, DelaySeconds = 2.481, ActionSeconds = 2.8 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepThrust", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepThrust */, ActionSeconds = 1.7 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepSwipes", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepSwipes */, ActionSeconds = 1.4 },
                    BossMovePoe2.Melee("MAASViperNapuatziDashThrust", weight: 2, cooldown: 5) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */ },
                    BossMovePoe2.Circle("EASViperNapuatziDashForward", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.505 },
                    BossMovePoe2.Circle("EASViperNapuatziDashBackward", radiusCells: 10, delaySeconds: 0.462, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.513 },
                    BossMovePoe2.Circle("EASViperNapuatziDashLeft", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.374 },
                    BossMovePoe2.Circle("EASViperNapuatziDashRight", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.374 },
                    BossMovePoe2.Melee("MAASViperNapuatziJumpStab", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziJumpStab */, ActionSeconds = 0.8 },
                    BossMovePoe2.Melee("MAASViperNapuatziJumpStabMoving", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziJumpStabMoving */, ActionSeconds = 0.551 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepSweep", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepSweep */, ActionSeconds = 1.266 },
                ],
            },
            new BossPhasePoe2("Arakaali", EnterBelow: 0.75)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Circle("GSViperNapuatziSpinSlam", radiusCells: 10, delaySeconds: 1.842, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 2.492 /* spell, L43 */, ActionSeconds = 1.884 },
                    BossMovePoe2.Summon("EGViperNapuatziSnakeSacrifice", "Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatziSnakeMinion", count: 3, cooldown: 30),
                    BossMovePoe2.Circle("ViperNapuatziSnakeSpark", radiusCells: 10, delaySeconds: 3, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 1.08 /* spell, L43 */, ActionSeconds = 3.6 },
                    BossMovePoe2.Melee("MAASViperNapuatziCombo", weight: 2, cooldown: 7) with { DamageMore = 1 /* attack MAASViperNapuatziCombo */, DelaySeconds = 2.003, ActionSeconds = 3.066 },
                    BossMovePoe2.Melee("MAASViperNapuatziSerpentStrike", weight: 2, cooldown: 40) with { DamageMore = 0.8 /* attack MAASViperNapuatziSerpentStrike */, DelaySeconds = 2.221, ActionSeconds = 3.8 },
                    BossMovePoe2.Circle("ViperNapuatziLightningSpear", radiusCells: 10, delaySeconds: 1.305, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 1.5 /* attack ViperNapuatziLightningSpear */, ActionSeconds = 2.466 },
                    BossMovePoe2.Melee("MAASViperNapuatziCombo2", weight: 2, cooldown: 7) with { DamageMore = 0.8 /* attack MAASViperNapuatziCombo2 */, DelaySeconds = 2.481, ActionSeconds = 2.8 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepThrust", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepThrust */, ActionSeconds = 1.7 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepSwipes", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepSwipes */, ActionSeconds = 1.4 },
                    BossMovePoe2.Melee("MAASViperNapuatziDashThrust", weight: 2, cooldown: 5) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */ },
                    BossMovePoe2.Circle("EASViperNapuatziDashForward", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.505 },
                    BossMovePoe2.Circle("EASViperNapuatziDashBackward", radiusCells: 10, delaySeconds: 0.462, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.513 },
                    BossMovePoe2.Circle("EASViperNapuatziDashLeft", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.374 },
                    BossMovePoe2.Circle("EASViperNapuatziDashRight", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.374 },
                    BossMovePoe2.Melee("MAASViperNapuatziJumpStab", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziJumpStab */, ActionSeconds = 0.8 },
                    BossMovePoe2.Melee("MAASViperNapuatziJumpStabMoving", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziJumpStabMoving */, ActionSeconds = 0.551 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepSweep", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepSweep */, ActionSeconds = 1.266 },
                    BossMovePoe2.Circle("EASViperNapuatziProjectileBarrage", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 17.5, at: BossAim.Target) with { DamageMore = 0.498 /* spell MPSViperNapuatziProjectileBarrage, L43 */, ActionSeconds = 0.551 },
                    BossMovePoe2.Summon("EASViperNapuatziSnakeRelease", "Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatziSnakeMinion", count: 6, cooldown: 15),
                    BossMovePoe2.Projectile("MPSViperNapuatziPoisonSpray", weight: 2, cooldown: 4) with { DamageMore = 0.498 /* spell, L43 */ },
                ],
            },
            new BossPhasePoe2("Shield wall shrinks", EnterBelow: 0.5)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedBoss", weight: 4),
                    BossMovePoe2.Circle("GSViperNapuatziSpinSlam", radiusCells: 10, delaySeconds: 1.842, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 2.492 /* spell, L43 */, ActionSeconds = 1.884 },
                    BossMovePoe2.Summon("EGViperNapuatziSnakeSacrifice", "Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatziSnakeMinion", count: 3, cooldown: 30),
                    BossMovePoe2.Circle("ViperNapuatziSnakeSpark", radiusCells: 10, delaySeconds: 3, weight: 2, cooldown: 4, at: BossAim.Target) with { DamageMore = 1.08 /* spell, L43 */, ActionSeconds = 3.6 },
                    BossMovePoe2.Melee("MAASViperNapuatziCombo", weight: 2, cooldown: 7) with { DamageMore = 1 /* attack MAASViperNapuatziCombo */, DelaySeconds = 2.003, ActionSeconds = 3.066 },
                    BossMovePoe2.Melee("MAASViperNapuatziSerpentStrike", weight: 2, cooldown: 40) with { DamageMore = 0.8 /* attack MAASViperNapuatziSerpentStrike */, DelaySeconds = 2.221, ActionSeconds = 3.8 },
                    BossMovePoe2.Circle("ViperNapuatziLightningSpear", radiusCells: 10, delaySeconds: 1.305, weight: 2, cooldown: 10, at: BossAim.Target) with { DamageMore = 1.5 /* attack ViperNapuatziLightningSpear */, ActionSeconds = 2.466 },
                    BossMovePoe2.Melee("MAASViperNapuatziCombo2", weight: 2, cooldown: 7) with { DamageMore = 0.8 /* attack MAASViperNapuatziCombo2 */, DelaySeconds = 2.481, ActionSeconds = 2.8 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepThrust", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepThrust */, ActionSeconds = 1.7 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepSwipes", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepSwipes */, ActionSeconds = 1.4 },
                    BossMovePoe2.Melee("MAASViperNapuatziDashThrust", weight: 2, cooldown: 5) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */ },
                    BossMovePoe2.Circle("EASViperNapuatziDashForward", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.505 },
                    BossMovePoe2.Circle("EASViperNapuatziDashBackward", radiusCells: 10, delaySeconds: 0.462, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.513 },
                    BossMovePoe2.Circle("EASViperNapuatziDashLeft", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.374 },
                    BossMovePoe2.Circle("EASViperNapuatziDashRight", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 5, at: BossAim.Target) with { DamageMore = 0.7 /* attack MAASViperNapuatziDashThrust */, ActionSeconds = 0.374 },
                    BossMovePoe2.Melee("MAASViperNapuatziJumpStab", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziJumpStab */, ActionSeconds = 0.8 },
                    BossMovePoe2.Melee("MAASViperNapuatziJumpStabMoving", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziJumpStabMoving */, ActionSeconds = 0.551 },
                    BossMovePoe2.Melee("MAASViperNapuatziStepSweep", weight: 2, cooldown: 5) with { DamageMore = 1 /* attack MAASViperNapuatziStepSweep */, ActionSeconds = 1.266 },
                    BossMovePoe2.Circle("EASViperNapuatziProjectileBarrage", radiusCells: 10, delaySeconds: 0.8, weight: 2, cooldown: 17.5, at: BossAim.Target) with { DamageMore = 0.498 /* spell MPSViperNapuatziProjectileBarrage, L43 */, ActionSeconds = 0.551 },
                    BossMovePoe2.Summon("EASViperNapuatziSnakeRelease", "Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatziSnakeMinion", count: 6, cooldown: 15),
                    BossMovePoe2.Projectile("MPSViperNapuatziPoisonSpray", weight: 2, cooldown: 4) with { DamageMore = 0.498 /* spell, L43 */ },
                    BossMovePoe2.Circle("EASViperNapuatziCrissCrossCascade", radiusCells: 10, delaySeconds: 2.122, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.665 /* spell, L43 */, ActionSeconds = 16.6 },
                ],
            },
        ],
    };

    /// <summary>Doryani, Royal Thaumaturge (G3_17, level 45): life 330 %, damage 300 %, attack 1500 ms; 19 moves, 22 triggered hits in the data.
    /// Arena: crystal traps (Soul Trap), Price of Progress altar beams</summary>
    static BossScriptPoe2 DoryaniPast() => new()
    {
        Adds = [("Metadata/Monsters/DoryaniMechSuit/DoryaniMech", 3)],
        NextVariety = "Metadata/Monsters/DoryaniMechSuit/DoryaniMech",
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Circle("GSDoryaniHumanBossBasicLightningZap", radiusCells: 10, delaySeconds: 0.657, weight: 4, at: BossAim.Target) with { DamageMore = 0.553 /* spell, L45 */, ActionSeconds = 1.833 },
                    BossMovePoe2.Projectile("MPSDoryaniHumanBossCrystalTossLeft", weight: 2, cooldown: 12) with { DamageMore = 1.314 /* spell GSDoryaniHumanBossDecelCrystalExplode, L45 */, DelaySeconds = 0.712, ActionSeconds = 1.5 },
                    BossMovePoe2.Projectile("MPSDoryaniHumanBossCrystalTossRight", weight: 2, cooldown: 12) with { DamageMore = 1.314 /* spell GSDoryaniHumanBossDecelCrystalExplode, L45 */, DelaySeconds = 0.712, ActionSeconds = 1.5 },
                    BossMovePoe2.Circle("EASDoryaniHumanBossMultiLightningZap", radiusCells: 10, delaySeconds: 2.067, weight: 2, cooldown: 50, at: BossAim.Target) with { DamageMore = 0.138 /* spell GSDoryaniHumanBossMultiLightningZap, L45 */, ActionSeconds = 9.015 },
                    BossMovePoe2.Circle("GSDoryaniHumanBossLightningClap", radiusCells: 10, delaySeconds: 3.457, weight: 2, cooldown: 25, at: BossAim.Target) with { DamageMore = 1.522 /* spell, L45 */, ActionSeconds = 4.866 },
                    BossMovePoe2.Circle("SODoryaniHumanBossSolarOrb", radiusCells: 10, delaySeconds: 0.606, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 1.798 /* spell GSDoryaniHumanBossSolarOrbPulse, L45 */, ActionSeconds = 2.003 },
                    BossMovePoe2.Projectile("MPSDoryaniHumanBossFireballPrimary", weight: 2, cooldown: 4.5) with { DamageMore = 0.968 /* spell MPSDoryaniHumanBossFireballSecondary, L45 */, DelaySeconds = 1.682, ActionSeconds = 2.5 },
                    BossMovePoe2.Circle("EDSDoryaniHumanBossFlameblast", radiusCells: 10, delaySeconds: 0.941, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 2.421 /* spell, L45 */, ActionSeconds = 0.941 },
                    BossMovePoe2.Circle("EDSDoryaniHumanBossFlameblastSelf", radiusCells: 10, delaySeconds: 0.768, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 2.421 /* spell, L45 */, ActionSeconds = 0.768 },
                    BossMovePoe2.Circle("GSDoryaniHumanBossBeamBlast", radiusCells: 10, delaySeconds: 2.823, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 1.176 /* spell, L45 */, ActionSeconds = 3.835 },
                    BossMovePoe2.Circle("EASDoryaniHumanBossCrystalTraps", radiusCells: 10, delaySeconds: 0.492, weight: 2, cooldown: 28, at: BossAim.Target) with { DamageMore = 1.314 /* spell GSDoryaniHumanBossDecelCrystalExplode, L45 */, ActionSeconds = 0.492 },
                    BossMovePoe2.Circle("EASDoryaniHumanBossActivateMechanism", radiusCells: 10, delaySeconds: 1.299, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 2.213 /* spell GSDoryaniHumanBossMechanismBeam, L45 */, ActionSeconds = 1.299 },
                    BossMovePoe2.Melee("DTTDoryaniHumanBossJumpAround", weight: 2, cooldown: 15) with { DamageMore = 0.207 /* spell, L45 */, DelaySeconds = 0.499, ActionSeconds = 1.334 },
                    BossMovePoe2.Circle("CGEDoryaniIonCannon", radiusCells: 10, delaySeconds: 1.55, weight: 2, cooldown: 20, at: BossAim.Target) with { ActionSeconds = 1.55 },
                    BossMovePoe2.Circle("GTDoryaniLightningStorm", radiusCells: 10, delaySeconds: 3.457, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.622 /* spell, L45 */, ActionSeconds = 4.866 },
                ],
            },
            new BossPhasePoe2("Mounts the mech", EnterBelow: 0.5)
            {
                UntargetableSeconds = 3,
                OnEnter = (b, now) => b.HandOver(now),
                Moves =
                [
                    BossMovePoe2.Circle("GSDoryaniHumanBossBasicLightningZap", radiusCells: 10, delaySeconds: 0.657, weight: 4, at: BossAim.Target) with { DamageMore = 0.553 /* spell, L45 */, ActionSeconds = 1.833 },
                    BossMovePoe2.Projectile("MPSDoryaniHumanBossCrystalTossLeft", weight: 2, cooldown: 12) with { DamageMore = 1.314 /* spell GSDoryaniHumanBossDecelCrystalExplode, L45 */, DelaySeconds = 0.712, ActionSeconds = 1.5 },
                    BossMovePoe2.Projectile("MPSDoryaniHumanBossCrystalTossRight", weight: 2, cooldown: 12) with { DamageMore = 1.314 /* spell GSDoryaniHumanBossDecelCrystalExplode, L45 */, DelaySeconds = 0.712, ActionSeconds = 1.5 },
                    BossMovePoe2.Circle("EASDoryaniHumanBossMultiLightningZap", radiusCells: 10, delaySeconds: 2.067, weight: 2, cooldown: 50, at: BossAim.Target) with { DamageMore = 0.138 /* spell GSDoryaniHumanBossMultiLightningZap, L45 */, ActionSeconds = 9.015 },
                    BossMovePoe2.Circle("GSDoryaniHumanBossLightningClap", radiusCells: 10, delaySeconds: 3.457, weight: 2, cooldown: 25, at: BossAim.Target) with { DamageMore = 1.522 /* spell, L45 */, ActionSeconds = 4.866 },
                    BossMovePoe2.Circle("SODoryaniHumanBossSolarOrb", radiusCells: 10, delaySeconds: 0.606, weight: 2, cooldown: 8, at: BossAim.Target) with { DamageMore = 1.798 /* spell GSDoryaniHumanBossSolarOrbPulse, L45 */, ActionSeconds = 2.003 },
                    BossMovePoe2.Projectile("MPSDoryaniHumanBossFireballPrimary", weight: 2, cooldown: 4.5) with { DamageMore = 0.968 /* spell MPSDoryaniHumanBossFireballSecondary, L45 */, DelaySeconds = 1.682, ActionSeconds = 2.5 },
                    BossMovePoe2.Circle("EDSDoryaniHumanBossFlameblast", radiusCells: 10, delaySeconds: 0.941, weight: 2, cooldown: 12, at: BossAim.Target) with { DamageMore = 2.421 /* spell, L45 */, ActionSeconds = 0.941 },
                    BossMovePoe2.Circle("EDSDoryaniHumanBossFlameblastSelf", radiusCells: 10, delaySeconds: 0.768, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 2.421 /* spell, L45 */, ActionSeconds = 0.768 },
                    BossMovePoe2.Circle("GSDoryaniHumanBossBeamBlast", radiusCells: 10, delaySeconds: 2.823, weight: 2, cooldown: 12.5, at: BossAim.Target) with { DamageMore = 1.176 /* spell, L45 */, ActionSeconds = 3.835 },
                    BossMovePoe2.Circle("EASDoryaniHumanBossCrystalTraps", radiusCells: 10, delaySeconds: 0.492, weight: 2, cooldown: 28, at: BossAim.Target) with { DamageMore = 1.314 /* spell GSDoryaniHumanBossDecelCrystalExplode, L45 */, ActionSeconds = 0.492 },
                    BossMovePoe2.Circle("EASDoryaniHumanBossActivateMechanism", radiusCells: 10, delaySeconds: 1.299, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 2.213 /* spell GSDoryaniHumanBossMechanismBeam, L45 */, ActionSeconds = 1.299 },
                    BossMovePoe2.Melee("DTTDoryaniHumanBossJumpAround", weight: 2, cooldown: 15) with { DamageMore = 0.207 /* spell, L45 */, DelaySeconds = 0.499, ActionSeconds = 1.334 },
                    BossMovePoe2.Circle("CGEDoryaniIonCannon", radiusCells: 10, delaySeconds: 1.55, weight: 2, cooldown: 20, at: BossAim.Target) with { ActionSeconds = 1.55 },
                    BossMovePoe2.Circle("GTDoryaniLightningStorm", radiusCells: 10, delaySeconds: 3.457, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 0.622 /* spell, L45 */, ActionSeconds = 4.866 },
                ],
            },
        ],
    };

    /// <summary>Doryani's Triumph (G3_17, level 45): life 420 %, damage 450 %, attack 1005 ms; 17 moves, 11 triggered hits in the data.
    /// Arena: pylons (state pylons_active); orbital strike lasers from the detached legs</summary>
    static BossScriptPoe2 DoryaniTriumph() => new()
    {
        Phases =
        [
            new BossPhasePoe2("one", EnterBelow: 1)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("GADoryaniCrabBodySlam", radiusCells: 12, delaySeconds: 2.997, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 2 /* attack GADoryaniCrabBodySlam */, ActionSeconds = 2.997 },
                    BossMovePoe2.Circle("EDADoryaniCrabClawSlam", radiusCells: 10, delaySeconds: 2.33, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 1 /* attack EDADoryaniCrabClawSlam */, ActionSeconds = 2.33 },
                    BossMovePoe2.Circle("GSDoryaniCrabBrazierSlam", radiusCells: 10, delaySeconds: 2.953, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.922 /* spell, L45 */, ActionSeconds = 2.953 },
                    BossMovePoe2.Circle("GSDoryaniCrabDiscoLazer", radiusCells: 10, delaySeconds: 2.02, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 6.225 },
                    BossMovePoe2.Circle("GSDoryaniCrabFlamethrower", radiusCells: 10, delaySeconds: 1.05, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.166 /* spell, L45 */, ActionSeconds = 2.65 },
                    BossMovePoe2.Circle("GSDoryaniCrabFlamethrower90Right", radiusCells: 10, delaySeconds: 1.224, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.166 /* spell, L45 */, ActionSeconds = 2.674 },
                    BossMovePoe2.Circle("GSDoryaniCrabFlamethrowerCorrupt", radiusCells: 10, delaySeconds: 1.015, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.184 /* spell GSDoryaniCrabFlamethrowerCorrupt, L45 */, ActionSeconds = 4.265 },
                    BossMovePoe2.Circle("GSDoryaniCrabFrostLaser", radiusCells: 10, delaySeconds: 0.6, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 2.188 },
                    BossMovePoe2.Circle("GSDoryaniCrabFrostLaser90Left", radiusCells: 10, delaySeconds: 1, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 2.375 },
                    BossMovePoe2.Circle("GSDoryaniCrabFrostLaserCorrupt", radiusCells: 10, delaySeconds: 0.554, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 4.037 },
                    BossMovePoe2.Melee("MASDoryaniCrabSweep180", weight: 2, cooldown: 15) with { DamageMore = 1.3 /* attack MASDoryaniCrabSweep180 */ },
                    BossMovePoe2.Circle("EAADoryaniCrabComboSlam", radiusCells: 10, delaySeconds: 1.063, weight: 2, cooldown: 32.5, at: BossAim.Target) with { DamageMore = 0.8 /* attack GADoryaniCrabComboSlamBasic */, ActionSeconds = 4.501 },
                    BossMovePoe2.Circle("EASDoryaniCrabExplode", radiusCells: 10, delaySeconds: 2.43, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.461 /* spell GADoryaniCrabExplode, L45 */, ActionSeconds = 11.685 },
                ],
            },
            new BossPhasePoe2("Flight", EnterBelow: 0.5)
            {
                Moves =
                [
                    BossMovePoe2.Melee("MeleeAtAnimationSpeedUnique", weight: 4),
                    BossMovePoe2.Circle("GADoryaniCrabBodySlam", radiusCells: 12, delaySeconds: 2.997, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 2 /* attack GADoryaniCrabBodySlam */, ActionSeconds = 2.997 },
                    BossMovePoe2.Circle("EDADoryaniCrabClawSlam", radiusCells: 10, delaySeconds: 2.33, weight: 2, cooldown: 20, at: BossAim.Target) with { DamageMore = 1 /* attack EDADoryaniCrabClawSlam */, ActionSeconds = 2.33 },
                    BossMovePoe2.Circle("GSDoryaniCrabBrazierSlam", radiusCells: 10, delaySeconds: 2.953, weight: 2, cooldown: 15, at: BossAim.Target) with { DamageMore = 0.922 /* spell, L45 */, ActionSeconds = 2.953 },
                    BossMovePoe2.Circle("GSDoryaniCrabDiscoLazer", radiusCells: 10, delaySeconds: 2.02, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 6.225 },
                    BossMovePoe2.Circle("GSDoryaniCrabFlamethrower", radiusCells: 10, delaySeconds: 1.05, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.166 /* spell, L45 */, ActionSeconds = 2.65 },
                    BossMovePoe2.Circle("GSDoryaniCrabFlamethrower90Right", radiusCells: 10, delaySeconds: 1.224, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.166 /* spell, L45 */, ActionSeconds = 2.674 },
                    BossMovePoe2.Circle("GSDoryaniCrabFlamethrowerCorrupt", radiusCells: 10, delaySeconds: 1.015, weight: 2, cooldown: 35, at: BossAim.Target) with { DamageMore = 0.184 /* spell GSDoryaniCrabFlamethrowerCorrupt, L45 */, ActionSeconds = 4.265 },
                    BossMovePoe2.Circle("GSDoryaniCrabFrostLaser", radiusCells: 10, delaySeconds: 0.6, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 2.188 },
                    BossMovePoe2.Circle("GSDoryaniCrabFrostLaser90Left", radiusCells: 10, delaySeconds: 1, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 2.375 },
                    BossMovePoe2.Circle("GSDoryaniCrabFrostLaserCorrupt", radiusCells: 10, delaySeconds: 0.554, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.092 /* spell, L45 */, ActionSeconds = 4.037 },
                    BossMovePoe2.Melee("MASDoryaniCrabSweep180", weight: 2, cooldown: 15) with { DamageMore = 1.3 /* attack MASDoryaniCrabSweep180 */ },
                    BossMovePoe2.Circle("EAADoryaniCrabComboSlam", radiusCells: 10, delaySeconds: 1.063, weight: 2, cooldown: 32.5, at: BossAim.Target) with { DamageMore = 0.8 /* attack GADoryaniCrabComboSlamBasic */, ActionSeconds = 4.501 },
                    BossMovePoe2.Circle("EASDoryaniCrabExplode", radiusCells: 10, delaySeconds: 2.43, weight: 2, cooldown: 40, at: BossAim.Target) with { DamageMore = 0.461 /* spell GADoryaniCrabExplode, L45 */, ActionSeconds = 11.685 },
                    BossMovePoe2.Circle("EAADoryaniCrabLegToss", radiusCells: 10, delaySeconds: 3.439, weight: 2, cooldown: 27.5, at: BossAim.Target) with { DamageMore = 1 /* attack MPADoryaniCrabLegToss */, ActionSeconds = 3.799 },
                    BossMovePoe2.Circle("EASDoryaniCrabLightningCage", radiusCells: 10, delaySeconds: 0.603, weight: 2, cooldown: 45, at: BossAim.Target) with { DamageMore = 0.553 /* spell MPSDoryaniCrabLightningCage, L45 */, ActionSeconds = 0.603 },
                    BossMovePoe2.Circle("EASDoryaniCrabPlatformDetach", radiusCells: 10, delaySeconds: 1.5, weight: 2, cooldown: 50, at: BossAim.Target) with { DamageMore = 1.199 /* spell, L45 */, ActionSeconds = 1.5 },
                ],
            },
        ],
    };
}
