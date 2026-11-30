namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The tutorials and hints (build 26744644, static: PORTING-POE2.md "Tutorials"). The client runs them itself and, when
/// one is done, sends C→S 0x23d (u8 route, u8 code: Tutorial.datc64 row + 1; e.g. 7 the stash's Ctrl+click when the stash
/// closes, 0x63 sprint). Whether one is done is the row's QuestFlagComplete in the Player's quest flags, which the
/// tutorial checks when it starts (CTRLClick 0x140f2a77d, Sprint 0x140f68aa9): the server sets that flag. Unset, the
/// tutorials started again every time (live 2026-11-29: the stash's Ctrl+click hint stayed, sprint's kept popping up).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    public const ushort TutorialDoneId = 0x23d;

    /// <summary>Tutorial.datc64 row + 1 → its QuestFlagComplete Id (rows without one are left out).</summary>
    public static readonly IReadOnlyDictionary<int, string> TutorialFlags = new Dictionary<int, string>
    {
        [1] = "CompletedSkillGemTutorial",
        [2] = "CompletedLifeFlaskTutorial",
        [3] = "CompletedManaFlaskTutorial",
        [4] = "CompletedSupportGemTutorial",
        [5] = "CompletedPassivePointTutorial",
        [6] = "CompletedSecondPassiveTutorial",
        [7] = "CompletedStashTutorial",
        [8] = "CompletedOverlapMapTutorial",
        [9] = "CompletedAttackInPlaceTutorial",
        [10] = "CompletedWaypointTutorial",
        [11] = "CompletedItemComparisonTutorial",
        [12] = "CompletedIdentificationTutorial",
        [13] = "CompletedGemLevelUpTutorial",
        [14] = "CompletedPortalScrollTutorial",
        [15] = "CompletedReturnToCoastTutorial",
        [16] = "OpenedShopOrCosmeticsTab",
        [17] = "CompletedDelveBindingTutorial",
        [18] = "CompletedAllTutorials",
        [19] = "CompletedWatchstoneTutorial",
        [24] = "ArticleReadHelpPanel",
        [25] = "ArticleReadSkillGemBasics",
        [26] = "ArticleReadSupportGemRequirements",
        [27] = "ArticleReadPassiveTree",
        [28] = "ArticleReadRarities",
        [29] = "ArticleReadStatsAndMods1",
        [30] = "ArticleReadStatsAndMods2",
        [31] = "ArticleReadFlasks",
        [32] = "ArticleReadStash",
        [33] = "ArticleReadNavigation",
        [34] = "ArticleReadStatusAilments",
        [35] = "ArticleReadStrongboxes",
        [36] = "ArticleReadCraftingAndCurrency",
        [37] = "ArticleReadAurasAndHeralds",
        [38] = "ArticleReadJewels",
        [39] = "ArticleReadEssences",
        [40] = "ArticleReadForsakenMasters",
        [41] = "ArticleReadHideouts",
        [42] = "ArticleReadTheLabyrinth",
        [43] = "ArticleReadAscendancies",
        [44] = "ArticleReadDelve",
        [46] = "ArticleReadBestiary",
        [47] = "ArticleReadPantheon",
        [48] = "ArticleReadHarbinger",
        [49] = "ArticleReadAbyss",
        [50] = "ArticleReadVeiledItems",
        [51] = "ArticleReadVendorRecipes",
        [52] = "ArticleReadParentLeaguesAndSSF",
        [53] = "ArticleReadChallengeLeagues",
        [54] = "ArticleReadHelpfulTips",
        [55] = "ArticleReadSocialPanel",
        [56] = "ArticleReadDivinationCards",
        [57] = "ArticleReadMicrotransactions",
        [58] = "ArticleReadMapping",
        [59] = "ArticleReadAtlasObjectives",
        [62] = "ArticleReadPvP",
        [64] = "ArticleReadCurses",
        [65] = "ArticleReadWarcries",
        [66] = "ArticleReadMinions",
        [67] = "ArticleReadGlossary",
        [68] = "ArticleReadCustomerSupport",
        [78] = "TutorialPanelHideArticlePopups",
        [79] = "CompletedFirstWeaponTutorial",
        [80] = "CompletedFirstOffhandTutorial",
        [81] = "CompletedGamepadAimTutorial",
        [82] = "CompletedCheckpointTutorial",
        [83] = "CompletedUncutGemTutorial",
        [84] = "CompletedGamepadBindPortalTutorial",
        [85] = "CompletedHealingWellTutorial",
        [86] = "WaterLevelLoweredSeen",
        [87] = "CompletedDodgeRollTutorial",
        [88] = "CompletedSummonMinionTutorial",
        [89] = "CompletedDirectMinionTutorial",
        [90] = "CompletedFirstSkillGemCraftedTutorial",
        [91] = "CompletedPersistentBuffTutorial",
        [92] = "CompletedBossCheckpointTutorial",
        [93] = "TreasureIslandRevealSeen",
        [94] = "EyeOfHinekoraRevealSeen",
        [95] = "CompletedWyvernUnlockedTutorial",
        [98] = "CompletedFirstRemnantTutorial",
        [99] = "CompletedSprintTutorial",
        [100] = "CompletedCheckPointQuickTravelTutorial",
        [101] = "GrelwoodHighlightSeen",
        [102] = "AncientArsenalHighlightSeen",
        [103] = "CompletedExpeditionDetonatorTutorial",
        [104] = "CompletedFirstTabletTutorial",
        [105] = "MysticRefugeHighlightSeen",
        [106] = "CompletedFirstWaystoneTutorial",
        [107] = "CompletedFirstAtlasPointTutorial",
    };

    // C→S 0x23d: the tutorial's completion flag is set (saved, and sent in the Player's quest flags).
    private IReadOnlyList<byte[]> TutorialDone(byte code) =>
        TutorialFlags.TryGetValue(code, out var flag) ? [.. SetQuestFlags([flag])] : [];
}
