namespace GameServer.Core.World;

/// <summary>
/// The Act 2 and Act 3 quest triggers the server carries out (wave 103, the Act 2/3 quest audit; the Act 1 ones are
/// <see cref="Poe2QuestTriggers"/>). Every one is used only with Game_POE2_LATER_ACTS=1 (the session's LaterActsTravel),
/// and is keyed by Act 2/3 monsters, NPCs, flags or areas, which only the later acts serve. Sources (build 26744644):
/// QuestStates (FlagsPresent / FlagsMissing per tracker step), NPCTalk, QuestItems, QuestRewardOffers, CaravanStops,
/// WorldAreas and the NPCs' .ot scripts; poe2db's quest page for the rewards.
/// </summary>
public static class Poe2LaterQuests
{
    /// <summary>The quest flags an Act 2/3 boss sets: <c>Seen</c> when its fight starts, <c>Kill</c> when it dies.</summary>
    public sealed record BossFlags(string[] Seen, string[] Kill);

    // A boss's variety and its campaign copy (the registry adds both; BossesAct2And3).
    static IEnumerable<(string, BossFlags)> Both(string variety, string? campaign, string[] seen, string[] kill)
    {
        var flags = new BossFlags(seen, kill);
        yield return (variety, flags);
        if (campaign is not null) yield return (campaign, flags);
    }

    const string M = "Metadata/Monsters/";

    /// <summary>
    /// The quest flags of the Act 2/3 quest bosses, by MonsterVarieties Id. The varieties' own Questflag
    /// (G2_1RathbreakerBossKilled ...) is a first-kill flag no QuestStates row reads; the tracker reads these (QuestStates:
    /// Earning Passage's "Defeat Rathbreaker" needs RathbreakerSeen, "Speak to Zarka" RathbreakerDefeated ...). The real
    /// server sets them from arena triggers the server does not have, so they follow the fight's start and the death, as
    /// Act 1's do (wave 97). Inferences, marked: Tor Gul's fight also sets PerennialKingFleeSeen (Jamanra flees from the
    /// Spires as Tor Gul rises: "Defeat Jamanra atop Deshar" comes before "Defeat Tor Gul" and nothing else sets it), and
    /// Jamanra's death at the Halani Gates sets DesertSandstormSeen (he escapes into the sandstorm; no NPCTalk, area or
    /// item sets it, and Zarka's "Dispelling the Sandstorm" and Asala's "The Horn of the Vastiri" need it, so without it
    /// the act stops there).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, BossFlags> Bosses = new[]
    {
        // Act 2.
        Both(M + "HyenaMonster/RathbreakerBoss", M + "HyenaMonster/RathbreakerBossCampaignSTANDALONE", ["RathbreakerSeen"], ["RathbreakerDefeated"]),
        Both(M + "PerennialKingHumanBoss", M + "PerennialKingHumanBossCampaignSTANDALONE",
            ["OpenTheDesertGatesSeenBoss"], ["OpenTheDesertGatesKilledBoss", "DesertSandstormSeen"]),
        Both(M + "Act2/ForsakenSon", M + "Act2/ForsakenSonCampaignSTANDALONE", ["ForsakenSonSeen"], ["ForsakenSonKilled"]),
        Both(M + "MastodonBoss/MastodonBoss", M + "MastodonBoss/MastodonBossCampaignSTANDALONE", ["MastodonTusksBossSeen"], ["MastodonTusksBossKilled"]),
        Both(M + "BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBoss",
            M + "BoneCultists/BoneCultist_Necromancer/BoneCultist_NecromancerBossCampaignSTANDALONE", ["MastodonTusksBossSeen"], ["BonePitsNecromancerBossKilled"]),
        Both(M + "TitanBoss/TitanBoss", M + "TitanBoss/TitanBossCampaignSTANDALONE_", ["FlameRubyBossSeen"], ["TitanQuestBossKilled"]),
        Both(M + "GiantSnakeSkeletonBoss/GiantSkeletonSnakeBoss_", M + "GiantSnakeSkeletonBoss/GiantSkeletonSnakeBossCampaignSTANDALONE",
            ["PerennialKingFleeSeen", "GiantSkeletonSnakeBossSeen"], ["GiantSkeletonSnakeBossDefeated"]),
        Both(M + "RudjaDreadEngineer/RudjaDreadEngineer", M + "RudjaDreadEngineer/RudjaDreadEngineerCampaignSTANDALONE", ["RudjaFoundrySeen"], ["RudjaFoundryDefeated"]),
        Both(M + "PerennialKingStage2/PerennialKing", null, ["PerennialKingFinalSeen"], ["A2PerennialKingSlain", "PerennialKingFinalDefeated"]),
        // Act 3.
        Both(M + "ChimeraWetlandsBoss/ChimeraWetlandsBoss", M + "ChimeraWetlandsBoss/ChimeraWetlandsBossCampaignSTANDALONE",
            ["ChimeralWetlandBossSeen"], ["ChimeralWetlandsBossDefeated"]),
        Both(M + "VaalBossStatue/VaalStatueBoss", M + "VaalBossStatue/VaalStatueBossCampaignSTANDALONE", ["MachinariumBossSeen"], ["MachinariumBossDefeated"]),
        Both(M + "IgnagdukBogWitch/IgnagdukBogWitch", M + "IgnagdukBogWitch/IgnagdukBogWitchCampaignSTANDALONE", ["BogWitchSeen"], ["BogWitchKilled"]),
        Both(M + "VaalForgeMaster/VaalForgemaster", null, ["TreasureVaultBossSeen"], ["TreasureVaultBossDefeated", "TreasureVaultBossDefeatedJustNow"]),
        Both(M + "QueenOfFilth/QueenofFilfthBoss_", M + "QueenOfFilth/QueenofFilfthBossCampaignSTANDALONE", ["QueenOfFilthSeen"], ["QueenOfFilthDefeated"]),
        Both(M + "VaalSunWorshipper/VaalSunWorshipperBoss", M + "VaalSunWorshipper/VaalSunWorshipperBossCampaignSTANDALONE", ["SunWorshipperBossSeen"], ["G3_12KilledBoss"]),
        Both(M + "VaalMonsters/ViperNapuatzi/ViperNapuatzi", null, ["ViperNapuatziSeen"], ["ViperNapuatziKilled"]),
        // Doryani hands over to his mech at half life (BossesAct2And3: NextVariety); the mech's death is "Doryani defeated".
        Both(M + "Doryani/DoryaniInThePast/DoryaniPast", null, ["DoryaniSeen"], []),
        Both(M + "DoryaniMechSuit/DoryaniMech", null, ["DoryaniSeen"], ["DoryaniDefeated"]),
    }.SelectMany(x => x).ToDictionary(x => x.Item1, x => x.Item2, StringComparer.OrdinalIgnoreCase);

    /// <summary>The flags a boss of this variety sets when its fight starts (none for any other monster).</summary>
    public static IReadOnlyList<string> SeenFlags(string? variety) => variety is not null && Bosses.TryGetValue(variety, out var b) ? b.Seen : [];

    /// <summary>The flags a boss of this variety sets when it dies (none for any other monster).</summary>
    public static IReadOnlyList<string> KillFlags(string? variety) => variety is not null && Bosses.TryGetValue(variety, out var b) ? b.Kill : [];

    const string Q2 = "Metadata/Items/QuestItems/Gallows/Act2/", Q3 = "Metadata/Items/QuestItems/Gallows/Act3/";

    /// <summary>
    /// The quest item an Act 2/3 boss drops, by MonsterVarieties Id (as Act 1's <see cref="Poe2Drops.BossQuestItems"/>):
    /// the tracker step after each kill names it ("Pick up the Flame Ruby", "Pick up the Large Soul Core", "Pick up the
    /// Temple Door Idol", "Pick up Ignagduk's Ghastly Spear", "Pick up The Hammer of Kamasa", Ekbab: "Retrieve the
    /// Mastodon Tusks"); Balbala's Barya is Balbala's (AscentToPower2 gives a replacement); the Books of Specialisation
    /// by their QuestItems names (SerpentClanCasterBossDrop: Kabala, Constrictor Queen; QuadrillaSkillBook: Mighty
    /// Silverfist). The Essence of Water drops from the Water Goddess' burning, not a boss (<see cref="GoddessBurn"/>),
    /// and the two Clan Relics' sources are not known: not here.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> BossQuestItems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [M + "TitanBoss/TitanBoss"] = Q2 + "EyeOfTheTitan",
        [M + "TitanBoss/TitanBossCampaignSTANDALONE_"] = Q2 + "EyeOfTheTitan",
        [M + "MastodonBoss/MastodonBoss"] = Q2 + "MastodonTusks",
        [M + "MastodonBoss/MastodonBossCampaignSTANDALONE"] = Q2 + "MastodonTusks",
        [M + "Balbala/Balbala"] = "Metadata/Items/QuestItems/Sanctum/SanctumKeyQuest",
        [M + "Balbala/BalbalaCampaignSTANDALONE_"] = "Metadata/Items/QuestItems/Sanctum/SanctumKeyQuest",
        [M + "SerpentClanMonster/SerpentClanCasterBoss"] = Q2 + "SerpentClanCasterBossDrop",
        [M + "VaalBossStatue/VaalStatueBoss"] = Q3 + "VaalSoulGem",
        [M + "VaalBossStatue/VaalStatueBossCampaignSTANDALONE"] = Q3 + "VaalSoulGem",
        [M + "IgnagdukBogWitch/IgnagdukBogWitch"] = Q3 + "BogWitchBroom",
        [M + "IgnagdukBogWitch/IgnagdukBogWitchCampaignSTANDALONE"] = Q3 + "BogWitchBroom",
        [M + "VaalForgeMaster/VaalForgemaster"] = Q3 + "VaalForgermasterHammer",
        [M + "QueenOfFilth/QueenofFilfthBoss_"] = Q3 + "ZigguratDoorKey",
        [M + "QueenOfFilth/QueenofFilfthBossCampaignSTANDALONE"] = Q3 + "ZigguratDoorKey",
        [M + "Quadrilla/QuadrillaBoss"] = Q3 + "QuadrillaSkillBook",
        [M + "Quadrilla/QuadrillaBossCampaignSTANDALONE"] = Q3 + "QuadrillaSkillBook",
    };

    /// <summary>
    /// "Ignite the Goddess" (ClientStrings G2WaterGoddessBurn): the object the shrine's room places on the Water Goddess
    /// (2_4_2/Rooms/Unique/boss_01.arm, build 27491293; every generated Buried Shrines level has one). Its .ot is not
    /// targetable until it transitions, which her plea does here. The Everburning Cinders (WaterGoddess_Fire), which her
    /// plea's script still names, are placed by none of those levels.
    /// <para>From the files: the goddess' <c>burned</c> state plays her burn_01 and leaves her charred and not targetable
    /// (a later entry creates her so), and the tracker goes from <see cref="GoddessBurned"/> ("Witness the Water Goddess
    /// being put to rest") to <see cref="EssenceDropped"/> ("Pick up the Essence of Water"). Ours, as no file says it:
    /// that the click sets the first flag, that the Essence falls when burn_01 ends, and where it falls.</para>
    /// </summary>
    public const string GoddessBurn = "Metadata/QuestObjects/Four_Act2/WaterGoddess_BurnInteract";

    public const string GoddessPlea = "WaterGoddessPleaMade", GoddessBurned = "WaterGoddessBurned", EssenceDropped = "WaterGoddessEssenceDropped";

    /// <summary>The Essence of Water, which Zarka's option 6 takes.</summary>
    public const string Essence = Q2 + "EssenceOfTheWaterGod";

    /// <summary>The goddess' NPC types: the level's tiles place the last two, on the same cell.</summary>
    public static readonly IReadOnlyList<string> Goddesses =
        ["Metadata/NPC/Four_Act2/WaterGoddess", "Metadata/NPC/Four_Act2/WaterGoddessUnnamed", "Metadata/NPC/Four_Act2/WaterGoddessNamed"];

    /// <summary>burn_01 of Art/Models/NPC/WaterGoddess/rig.amd ("once", 10000 ms).</summary>
    public const int GoddessBurnMs = 10000;

    /// <summary>How near (cells) the player must be for the Essence to fall. Ours: it then falls where they can walk.</summary>
    public const int EssenceRadius = 50;

    /// <summary>interaction_distance_override of <see cref="GoddessBurn"/> and of the two placed goddesses: they stand on
    /// an altar whose nearest walkable cell in front is 25 cells away.</summary>
    public const int GoddessReach = 32;

    /// <summary>How near a click brings the player to an object of this type, or null for the usual reach.</summary>
    public static int? Reach(string type) =>
        string.Equals(type, GoddessBurn, StringComparison.OrdinalIgnoreCase)
        || Goddesses.Skip(1).Contains(type, StringComparer.OrdinalIgnoreCase) ? GoddessReach : null;

    /// <summary>
    /// Flags another flag brings with it. A quest item handed to an NPC whose dialogue flag is not the item's QuestItems
    /// "used" flag: Zarka's "The Flame Ruby" sets ZarkaA2RubyReceived, but "Take the Horn of the Vastiri" (QuestStates)
    /// needs EyeOfTheTitanUsed, EssenceOfTheWaterGodUsed and MastodonTusksUnavailable, which nothing else sets; with the
    /// used flag the item leaves the inventory (wave 97's delivery). Shambrin's SuicideNoteDelivered likewise uses the
    /// Final Letter (SuicideNoteUnavailable). And the "held before" flags, which Zarka's "The Trial of the Sekhemas"
    /// (SanctumKeyHeldBefore) and the Trials of Chaos tracker (UltimatumKeyHeldBefore) need: set with the key's held flag.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Implied = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["ZarkaA2RubyReceived"] = ["EyeOfTheTitanUsed"],
        ["ZarkaA2TusksReceived"] = ["MastodonTusksUnavailable"],
        ["ZarkaA2EssenceReceived"] = ["EssenceOfTheWaterGodUsed"],
        ["SuicideNoteDelivered"] = ["SuicideNoteUnavailable"],
        ["SanctumIntroNewHaveQuestTexts"] = ["SanctumKeyHeldBefore"],
        ["UltimatumQuestKeyHeld"] = ["UltimatumKeyHeldBefore"],
    };

    /// <summary>The flags with the ones they imply (<see cref="Implied"/>), in order, without repeats.</summary>
    public static IReadOnlyList<string> WithImplied(IEnumerable<string> flags) =>
        [.. flags.SelectMany(f => Implied.TryGetValue(f, out var more) ? [f, .. more] : new[] { f }).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Quest items handed over by a dialogue flag although they have no "used" flag (QuestItems: the Hammer of Kamasa) or
    /// a later one (the Corpse-snake Venom: its used flag is Servi's reward option's): Oswald's "The Hammer"
    /// (TreasureVaultHamerDelivered) and Servi's "Poison Alchemy" (CrazySnakeLadyPotionDelivered) take them.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> HandedOver = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TreasureVaultHamerDelivered"] = Q3 + "VaalForgermasterHammer",
        ["CrazySnakeLadyPotionDelivered"] = Q3 + "SnakeLadyPotion",
    };

    /// <summary>The client's NPC globals the Act 3 scripts force a dialogue with (AlvaSanctum.ot and DoryaniPast.ot set
    /// them in on_construction_complete).</summary>
    public static readonly IReadOnlyDictionary<string, string> ForcedNpcTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["alva_chamber"] = "AlvaSanctum",
        ["doryani_chamber"] = "DoryaniPast",
    };

    /// <summary>
    /// The flags entering an area grants (<see cref="Poe2Quests.GrantedFlags"/>) as the later acts need them. NEVER_SET
    /// is never granted: G2_11 and G3_15 (RequiredFlags NEVER_SET) granted it, and with it options meant never to show
    /// ("Asala" gossip, the endgame rewards' NEVER_SET rows) would. An Act 2, 3 or 4 town does not grant the visit flag of
    /// a connection that needs flags of its own: quests.py's "first area" rule (Act 1's camp grants Visited-G1_1) made the
    /// caravan grant Visited-G2_13, which put Ascent to Power's "Find a Relic Altar" in the tracker on boarding, and
    /// Visited-G2_11 (a NEVER_SET area). It made Kingsmarch grant the visits of six islands, Plunder's Point included.
    /// </summary>
    public static IReadOnlyList<string> Granted(Poe2Quests quests, Poe2Areas.Area area)
    {
        var granted = quests.GrantedFlags(area.Id).Where(f => f != NeverSet);
        if (area.Town && area.Act is >= 2 and <= 4)
        {
            var needy = area.Connections.Where(c => c != area.Id && quests.GrantedFlags(c).Count > 0)
                .SelectMany(quests.EnteredFlags).ToHashSet(StringComparer.Ordinal);
            granted = granted.Where(f => !needy.Contains(f));
        }
        return [.. granted];
    }

    public const string NeverSet = "NEVER_SET";
}
