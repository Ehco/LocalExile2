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
        // Wave 103 (Act 2/3 types, served only with Game_POE2_LATER_ACTS=1). OswaldZigguratEncampment.ot hides him
        // untransitioned (as Renly) and its "Introduction" option (OswaldG3IntroSeen) runs DirtyTransition(); the
        // caravan's MarakethMatriarchWalk.ot hides her transitioned (she walks to the council) after "Earning Passage
        // Reward" (MatriarchGatesRewardTaken, DirtyTransition()).
        ["Metadata/NPC/Four_Act3/OswaldZigguratEncampment"] = "OswaldG3IntroSeen",
        ["Metadata/NPC/Four_Act2/MarakethMatriarchWalk"] = "MatriarchGatesRewardTaken",
        // Wave 102 (Game_POE2_QUEST_OBJECTS=1): Leitis leaves Ogham Village through a portal (her option 1's DirtyTransition).
        // The camp's bench (Renly's tools drawn on it) is Poe2Benches.WithTransitions' (wave 106, Game_POE2_BENCHES=1).
        [Poe2QuestObjects.Leitis] = "ExecutionerFemaleNPCReturnToClearfell",
    };

    /// <summary>The types whose quest flag change the client plays from the object's own events, so an object already
    /// on the client gets the change in place (S→C 0x2f9 to its Transitionable and StateMachine) rather than being
    /// created again, which runs only the create_* events. Elsewhere the re-creation stays (RenlyIntro's on_transition
    /// walks him along his path to the forge). The Tree of Souls' release, TreeOfSoulsMentorReleased (the third rune
    /// stake), from the .ot client scripts of build 26744644:
    /// <list type="bullet">
    /// <item>HoodedMentorOldForestInTree.ot: on_transition plays idle_tree_descend_01 and the interlude
    /// <c>A1_OldForest_ReleaseSin</c>, then hides him (create_transitioned only hides him).</item>
    /// <item>HoodedMentorOldForest.ot (the fallen one, NPCs row 301, the same room's line at (69, 52)): hidden and
    /// paused on idle_tree_descend_01 while untransitioned; on_state_released_1 shows him, plays idle_tree_descend_01
    /// and queues idle_laying_01 (create_state_released_1 only lays him down, still hidden by create_untransitioned).
    /// Its per_player_quest_flag_state_released_1 is the flag.</item>
    /// </list></summary>
    public static readonly IReadOnlySet<string> PlayedInPlace = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree",
        "Metadata/NPC/Four_Act1/HoodedMentorOldForest",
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
        ForcedGlobal(script) is { } global ? ForcedNpcTypes.GetValueOrDefault(global) : null;

    /// <summary>The client global the script's <c>ForceInteractWithNPC( globals.una_injured )</c> names, or null.</summary>
    public static string? ForcedGlobal(string? script) =>
        Regex.Match(script ?? "", @"ForceInteractWithNPC\(\s*globals\.(\w+)\s*\)") is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The client's NPC globals the Act 1 scripts force a dialogue with, by the type name that sets them.</summary>
    public static readonly IReadOnlyDictionary<string, string> ForcedNpcTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["una_injured"] = "UnaHoodedOneInjured",
        ["hooded_one_injured"] = "HoodedMentorInjured",
    };
}
