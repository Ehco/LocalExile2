namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A monster's basic actions (PORTING-POE2.md, wave 89): the actions its type declares in its .ot
/// (<c>Actor { basic_action = "ChangeToStance2" }</c>) rather than as GrantedEffects. The client's Actor gives each one a
/// skill when it is created, id = ActionTypes HASH16 with bit 29 set (<see cref="ActorSkillsPoe2.BasicActionId"/>,
/// <c>0x142198dc0</c>; PoE1's was HASH16 &amp; 0x3fff), so the server plays one with the same action start as a skill,
/// S→C 0x1c8, naming that id in place of a skill id. The bosses' stance changes (Beira, the Miller, the Executioner,
/// the Crowbell ... ChangeToStance1–5) and emerges (Emerge, Emerge2, Emerge3) are such actions; the tables come from the
/// .ot files (<see cref="ByVariety"/>, scripts/re/poe2/boss_basic_actions.py) and ActionTypes (<see cref="Hash16"/>).
/// The ids do not collide with the boss skills (0x102 + k).
/// On by default (<c>Game_POE2_BOSS_BASIC_ACTIONS=0</c> turns it off): a boss created in a stance of its own (Beira's
/// pre-emerge stance2) needs its ChangeToStance1 to start its fight, and the client drops an action id its Actor lacks
/// without harm.
/// </summary>
public static partial class BossBasicActionsPoe2
{
    /// <summary>Whether the bosses play their basic actions (env <c>Game_POE2_BOSS_BASIC_ACTIONS=0</c>: not).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_BOSS_BASIC_ACTIONS") != "0";

    /// <summary>The Actor skill id of a basic action (ActionTypes HASH16 with bit 29, <see cref="ActorSkillsPoe2.BasicActionId"/>),
    /// or null for a name not in <see cref="Hash16"/>.</summary>
    public static uint? SkillId(string action) => Hash16.TryGetValue(action, out ushort h) ? ActorSkillsPoe2.BasicActionId(h) : null;

    /// <summary>The stance and emerge basic actions a variety declares (its .ot; the Act 1 scripts' own list for the
    /// phase forms bosses.json lacks), empty for none.</summary>
    public static IReadOnlyList<string> For(string? variety) =>
        variety is null ? [] : ByVariety.TryGetValue(variety, out var a) ? a
        : Act1BossScripts.BasicActions.TryGetValue(variety, out var b) ? b : [];

    public static bool Declares(string? variety, string action) => For(variety).Contains(action, StringComparer.Ordinal);

    /// <summary>The basic action a fight's n-th phase (0-based) starts with: the phase's own, else ChangeToStance(n + 1)
    /// when the variety declares it (the first phase none); null when the variety lacks it.</summary>
    public static string? ForPhase(string? variety, BossPhasePoe2 phase, int index, string? creationStance = null)
    {
        string? action = phase.EnterBasicAction ?? (index > 0 ? $"ChangeToStance{index + 1}" : null);
        if (action is not null && StanceNumber(creationStance) is int n and > 1
            && (action == $"ChangeToStance{n}" || action == $"ChangeToStance{n}Immediate")) return null;
        return action is not null && Declares(variety, action) && SkillId(action) is not null ? action : null;
    }

    /// <summary>The n of an ACT stance name "stance&lt;n&gt;" (MonsterVarieties Stance), else null.</summary>
    public static int? StanceNumber(string? stance) =>
        stance is not null && stance.StartsWith("stance", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(stance.AsSpan(6), out int n) ? n : null;

    /// <summary>The intro's stance change of a variety created in stance n &gt; 1 (BossBase.ot introsequence): its
    /// ChangeToStance1 when declared, else null.</summary>
    public static string? ForIntro(string? variety, string? creationStance) =>
        StanceNumber(creationStance) is > 1 && Declares(variety, "ChangeToStance1") && SkillId("ChangeToStance1") is not null
            ? "ChangeToStance1" : null;

    /// <summary>The basic action back to a stance (a reset to the creation stance): ChangeToStance&lt;n&gt;Immediate, else
    /// ChangeToStance&lt;n&gt;, when declared.</summary>
    public static string? ToStance(string? variety, string? stance) =>
        StanceNumber(stance) is not int n ? null
        : Declares(variety, $"ChangeToStance{n}Immediate") ? $"ChangeToStance{n}Immediate"
        : Declares(variety, $"ChangeToStance{n}") ? $"ChangeToStance{n}" : null;

    /// <summary>The stance a reset returns to: ChangeToStance1Immediate, else ChangeToStance1, when declared.</summary>
    public static string? ForReset(string? variety) =>
        Declares(variety, "ChangeToStance1Immediate") ? "ChangeToStance1Immediate"
        : Declares(variety, "ChangeToStance1") ? "ChangeToStance1" : null;

    /// <summary>The action start (S→C 0x1c8) of a basic action in place, not predicted; null for an unknown name.</summary>
    public static byte[]? Message(uint objectId, (int X, int Y) at, string action) =>
        SkillId(action) is uint id
            ? InstanceSkillsPoe2.ActionStarted(objectId, at.X, at.Y, at.X, at.Y, id, InstanceSessionPoe2.MonsterActionFlags)
            : null;
}
