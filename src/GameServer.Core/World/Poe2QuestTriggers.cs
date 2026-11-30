using System.Text.RegularExpressions;

namespace GameServer.Core.World;

/// <summary>
/// The Act 1 quest triggers the game data does not spell out as rows the server reads elsewhere (wave 97, the Act 1
/// quest audit): which NPCs are created transitioned for which flag, the "seen" flag a boss sets when its fight starts,
/// and the NPCTalk script calls the server carries out (EnableWaypoint, AreaTransitionTo, ForceInteractWithNPC).
/// </summary>
public static class Poe2QuestTriggers
{
    /// <summary>The NPC types whose Transitionable follows a quest flag: created transitioned (state 2) when the player
    /// has the flag, untransitioned (1) otherwise. From their .ot client scripts (build 26744644):
    /// <list type="bullet">
    /// <item>Renly.ot: create_untransitioned hides him (DisableRendering, HideMinimapIcon ...), create_transitioned shows
    /// him at the forge and hides RenlyIntro. RenlyIntro.ot: create_transitioned sets its "hide" state; its
    /// Positioned unblock_quest_flag and Renly's block_quest_flag are Met-Renly, so meeting him is the switch. Untransitioned
    /// the camp had no blacksmith at the forge for "Talk to the Blacksmith" (live 2026-11-29).</item>
    /// <item>Una.ot and UnaAfterHealHoodedMentor.ot: untransitioned she idles without her lute
    /// (idle_relaxed_nolute_01), transitioned with it; her NPCTalk row 16 (UnaLuteQuestDeliveredLute) runs
    /// DirtyTransition().</item>
    /// <item>HoodedMentorOldForestInTree.ot: the Hooded One in the Tree of Souls; create_transitioned hides him once
    /// released (TreeOfSoulsMentorReleased: the Rune Spikes used). HoodedMentorOldForest (on the ground) is left to
    /// its "released" state rule: its create_transitioned calls a "controller" global the server cannot vouch for.</item>
    /// </list></summary>
    public static readonly IReadOnlyDictionary<string, string> TransitionFlags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Metadata/NPC/Four_Act1/Renly"] = "Met-Renly",
        ["Metadata/NPC/Four_Act1/RenlyIntro"] = "Met-Renly",
        ["Metadata/NPC/Four_Act1/Una"] = "UnaLuteQuestDeliveredLute",
        ["Metadata/NPC/Four_Act1/UnaAfterHealHoodedMentor"] = "UnaLuteQuestDeliveredLute",
        ["Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree"] = "TreeOfSoulsMentorReleased",
        // Wave 102 (Game_POE2_QUEST_OBJECTS=1): Leitis leaves Ogham Village through a portal (her option 1's DirtyTransition),
        // the camp's bench shows Renly's tools (his option 24's globals.craftingbench.DirtyTransition()).
        [Poe2QuestObjects.Leitis] = "ExecutionerFemaleNPCReturnToClearfell",
        [Poe2QuestObjects.CraftingBench] = Poe2QuestObjects.BenchToolsUsed,
    };

    /// <summary>The "seen" flag of an Act 1 boss, by its kill flag: set when the fight starts (QuestStates: "Kill the
    /// Devourer" needs MudBurrowerQuestSeenMudBurrower, "Destroy Praetor Draven" BitterGuyHusbandSeen ...). The real
    /// server sets them from the arenas' triggers, which the server does not have.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> SeenFlags = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["MillerDefeated"] = ["MillerSeen"],
        ["MudBurrowerQuestDefeatedMudBurrower"] = ["MudBurrowerQuestSeenMudBurrower"],
        ["TreeOfSoulsRedValeBossSlain"] = ["TreeOfSoulsRedValeBossActive"],
        ["BitterGuyHusbandDefeated"] = ["BitterGuyHusbandSeen"],
        ["BitterGuyWifeDefeated"] = ["BitterGuyWifeSeen"],
        ["CanopyQuestBossDefeated"] = ["CanopyQuestBossAltarSeen"],
        ["ExecutionerSlain"] = ["ExecutionerSeen"],
        ["IronCountKilled"] = ["IronCountSeen", "IronCountArenaEntered"],
    };

    /// <summary>The seen flags of a boss with these kill flags.</summary>
    public static IEnumerable<string> SeenFor(IEnumerable<string> killFlags) =>
        killFlags.SelectMany(k => SeenFlags.GetValueOrDefault(k) ?? []).Distinct();

    /// <summary>The areas an NPCTalk script's <c>EnableWaypoint(G2_1)</c> calls activate (the Hooded One's end of
    /// Act 1).</summary>
    public static IReadOnlyList<string> EnabledWaypoints(string? script) =>
        [.. Regex.Matches(script ?? "", @"EnableWaypoint\(\s*([\w\-]+)\s*\)").Select(m => m.Groups[1].Value)];

    /// <summary>The area of the script's <c>AreaTransitionTo(G2_1, false, 0.1)</c>, or null.</summary>
    public static string? AreaTransition(string? script) =>
        Regex.Match(script ?? "", @"AreaTransitionTo\(\s*([\w\-]+)") is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The NPC type name the script's <c>ForceInteractWithNPC( globals.una_injured )</c> names (the client's
    /// globals: una_injured → UnaHoodedOneInjured, hooded_one_injured → HoodedMentorInjured), or null.</summary>
    public static string? ForcedNpc(string? script) =>
        Regex.Match(script ?? "", @"ForceInteractWithNPC\(\s*globals\.(\w+)\s*\)") is { Success: true } m
            ? ForcedNpcTypes.GetValueOrDefault(m.Groups[1].Value) : null;

    /// <summary>The client's NPC globals the Act 1 scripts force a dialogue with, by the type name that sets them.</summary>
    public static readonly IReadOnlyDictionary<string, string> ForcedNpcTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["una_injured"] = "UnaHoodedOneInjured",
        ["hooded_one_injured"] = "HoodedMentorInjured",
    };
}
