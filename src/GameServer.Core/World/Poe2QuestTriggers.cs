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
    /// released (TreeOfSoulsMentorReleased: the Rune Spikes used).</item>
    /// <item>HoodedMentorOldForest.ot (the fallen one, on the ground once released): its create_untransitioned is the
    /// only event that hides him (DisableRendering) and nothing created afterwards shows him again
    /// (create_state_released_1 lays him down and hides him only with visible 0), so a visit after the release must
    /// create him transitioned, as his on_transition (SetStateTo(released, 1)) says the release is his transition.
    /// create_transitioned's <c>controller.IfState( questcomplete, … )</c> names an object variable the server sets
    /// (his Preload's HoodedMentorController, a server-spawned object whose own client part sets <c>this.mentor</c>);
    /// unset, the call is GEAL's "Attempted to call a function on an empty value" (interpreter 0x142704ca0, thrown as
    /// GEAL::FuncError, ThrowInfo 0x143a165a8), which the client catches and logs ("Error executing GEAL on {}: {}",
    /// catch funclet 0x142e552d0) and carries on: he still lies there (create_state_released_1's idle_laying_01).</item>
    /// </list></summary>
    public static readonly IReadOnlyDictionary<string, string> TransitionFlags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Metadata/NPC/Four_Act1/Renly"] = "Met-Renly",
        ["Metadata/NPC/Four_Act1/RenlyIntro"] = "Met-Renly",
        ["Metadata/NPC/Four_Act1/Una"] = "UnaLuteQuestDeliveredLute",
        ["Metadata/NPC/Four_Act1/UnaAfterHealHoodedMentor"] = "UnaLuteQuestDeliveredLute",
        ["Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree"] = "TreeOfSoulsMentorReleased",
        ["Metadata/NPC/Four_Act1/HoodedMentorOldForest"] = "TreeOfSoulsMentorReleased",
        // Wave 103 (Act 2/3 types, served only with Game_POE2_LATER_ACTS=1). OswaldZigguratEncampment.ot hides him
        // untransitioned (as Renly) and its "Introduction" option (OswaldG3IntroSeen) runs DirtyTransition(); the
        // caravan's MarakethMatriarchWalk.ot hides her transitioned (she walks to the council) after "Earning Passage
        // Reward" (MatriarchGatesRewardTaken, DirtyTransition()).
        ["Metadata/NPC/Four_Act3/OswaldZigguratEncampment"] = "OswaldG3IntroSeen",
        ["Metadata/NPC/Four_Act2/MarakethMatriarchWalk"] = "MatriarchGatesRewardTaken",
        // Wave 102 (Game_POE2_QUEST_OBJECTS=1): Leitis leaves Ogham Village through a portal (her option 1's DirtyTransition).
        // The camp's bench (Renly's tools drawn on it) is Poe2Benches.WithTransitions' (wave 106, Game_POE2_BENCHES=1).
        [Poe2QuestObjects.Leitis] = "ExecutionerFemaleNPCReturnToClearfell",
        // The Water Goddess' "Ignite the Goddess": create_untransitioned disables its targeting, on_transition enables it.
        [Poe2LaterQuests.GoddessBurn] = Poe2LaterQuests.GoddessPlea,
        // 2026-12-04: the Cemetery arena's exit gate opens (on_transition open, create_transitioned idle_open) with the flag
        // its Positioned unblocks with (unblock_quest_flag_all BitterGuyDestroyed; Poe2QuestBlocking).
        [Poe2QuestBlocking.ArenaExitDoor] = "BitterGuyDestroyed",
    };

    /// <summary>The part a type's Transitionable takes in <see cref="PlayedInPlace"/>.</summary>
    public const string Transition = "Transitionable";

    /// <summary>The types whose quest flag change the client plays from the object's own events when no dialogue
    /// option's script asks for it (<see cref="DirtyScript"/>), and which of their parts (a shared state, or
    /// <see cref="Transition"/>) it plays: an object already on the client gets a change of one of them in place (S→C
    /// 0x2f9 to its StateMachine and Transitionable) rather than being created again, which runs only the create_*
    /// events. Any other change creates the object again (a visible 0 that only a create_state_* event hides; RenlyIntro,
    /// whose on_transition walks a path of <c>next</c> markers the server does not set). From the .ot client scripts of
    /// build 26744644, the Tree of Souls' release (TreeOfSoulsMentorReleased, the third rune stake) and its stakes:
    /// <list type="bullet">
    /// <item>HoodedMentorOldForestInTree.ot: on_transition plays idle_tree_descend_01 and the interlude
    /// <c>A1_OldForest_ReleaseSin</c>, then hides him (create_transitioned only hides him).</item>
    /// <item>HoodedMentorOldForest.ot (the fallen one, NPCs row 301, the same room's line at (69, 52)): hidden and
    /// paused on idle_tree_descend_01 while untransitioned; on_state_released_1 shows him, plays idle_tree_descend_01
    /// and queues idle_laying_01; on_transition sets released 1. His visible 0 (TreeOfSoulsReturnToUnaInClearfell) has
    /// only create_state_released_1's IfState( visible, 0 … DisableRendering ): created again.</item>
    /// <item>Monsters/NPC/UnaTreeSummon.ot (the summoned Una): on_state_spikesused_1 (TreeOfSoulsRuneSpiked) says
    /// UnaTreeKeepGoing ("Good. Now the others!"); on_state_walk_1 (TreeOfSoulsMentorReleased) waits 5 s, says
    /// UnaNewWildMentorReleased and walks her to the kneeling Una (walk 2, kneel_01); created again, create_state_walk_1
    /// only hides her and no create event plays the line.</item>
    /// <item>HoodedMentorInjured.ot (the camp's injured Hooded One): his convulse 1 (UnaRingAnimationPlayed, "Use Ring")
    /// has no event of his own; UnaHoodedOneInjured's on_state_convulse_1 (sent in place by her option's
    /// DirtyStateMachine()) plays his convulse_01 through <c>this.hooded_one = FindClosestObject( …HoodedMentorInjured,
    /// 30 )</c>. Created again at that moment, he would drop it.</item>
    /// </list></summary>
    public static readonly IReadOnlyDictionary<string, string[]> PlayedInPlace = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree"] = [Transition],
        ["Metadata/NPC/Four_Act1/HoodedMentorOldForest"] = ["released", Transition],
        ["Metadata/NPC/Four_Act1/UnaTreeSummon"] = ["spikesused", "walk"],
        ["Metadata/NPC/Four_Act1/HoodedMentorInjured"] = ["convulse"],
        // The arena's exit gate: Lachlann's death (BitterGuyDestroyed) plays its on_transition `open` in the arena.
        [Poe2QuestBlocking.ArenaExitDoor] = [Transition],
        // The Water Goddess: on_transition makes "Ignite the Goddess" targetable, on_state_burned_1 plays her burn_01
        // (create_state_burned_1 only shows her charred).
        [Poe2LaterQuests.GoddessBurn] = [Transition],
        [Poe2LaterQuests.Goddesses[0]] = ["burned"],
        [Poe2LaterQuests.Goddesses[1]] = ["burned"],
        [Poe2LaterQuests.Goddesses[2]] = ["burned"],
    };

    /// <summary>Whether an NPCTalk script sends its NPC's change in place: <c>DirtyStateMachine()</c> or
    /// <c>DirtyTransition()</c> on the NPC itself (no object prefix). The real server's own names for "send this
    /// component again": Una's "The Lost Lute" hand-in (NPCTalk 16, DirtyTransition: on_transition plays her
    /// idle_relaxed_01 with the lute), UnaHoodedOneInjured's "Use Ring" (DirtyStateMachine: on_state_convulse_1, her and
    /// the Hooded One's convulse_01), the Grim Tangle Una's song (DirtyStateMachine: on_state_sing_1, sing_01 and the
    /// interlude), Leitis' return to Clearfell (DirtyTransition: on_transition, portal_enter_02). Created again instead,
    /// each would only run its create_* events (no song, no convulsion, no portal). A call on another object
    /// (<c>globals.craftingbench.DirtyTransition()</c>, <c>ForEachOfType( … DirtyStateMachine(); )</c>) is not the
    /// NPC's.</summary>
    public static bool DirtyScript(string? script) =>
        Regex.IsMatch(Regex.Replace(script ?? "", @"ForEachOfType\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\)", ""),
            @"(?<![\w.])(?:this\.)?Dirty(?:StateMachine|Transition)\(\s*\)");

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

    /// <summary>Whether the script uses the exit to the endgame hub: <c>globals.endgame_transition.TriggerInteraction(
    /// triggerer )</c>, Doryani's "Travel to Utzaal" in the Nexus of Nightmare. The script names no area; besides the way
    /// back, the Nexus connects only to The Ziggurat Refuge.</summary>
    public static bool UsesEndgameTransition(string? script) =>
        Regex.IsMatch(script ?? "", @"\bglobals\.endgame_transition\.TriggerInteraction\(");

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
