namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The bosses' basic actions on the framework (PORTING-POE2.md, wave 89; <see cref="BossBasicActionsPoe2"/>): the stance
/// change a phase starts with, the stance a reset returns to, and the Emerge of a dormant monster woken by a summon or a
/// hand-over. Each is a 0x1c8 action start naming the basic action's skill id; behind
/// <see cref="BossBasicActionsPoe2.Enabled"/>.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How long a stance change keeps the boss busy when its phase gives no EnterSeconds of its own (ours: the
    /// clips are not timed).</summary>
    public const double BasicActionSeconds = 1.0;

    /// <summary>Whether this session's bosses play their basic actions (default: <see cref="BossBasicActionsPoe2.Enabled"/>,
    /// env Game_POE2_BOSS_BASIC_ACTIONS=1).</summary>
    public bool BossBasicActions { get; init; } = BossBasicActionsPoe2.Enabled;

    /// <summary>The basic action the i-th monster plays now (the session's lock held), and it is busy for
    /// <paramref name="seconds"/>. Nothing when switched off or its variety does not declare it.</summary>
    internal IEnumerable<byte[]> PlayBasicAction(int i, string action, double now, double seconds)
    {
        if (!BossBasicActions ||!BossBasicActionsPoe2.Declares(_monsters[i].VarietyId, action)) yield break;
        if (BossBasicActionsPoe2.Message(MonsterId(i), MonsterCell(i, now), action) is not { } message) yield break;
        if (seconds > 0) BossBusy(i, now + seconds);
        yield return message;
    }

    // The ACT stance the i-th monster is created in (MonsterVarieties Stance, animation-clips.json "stance"), or null.
    private string? CreationStance(int i) => AnimationClips.VarietyOf(_monsters[i].VarietyId)?.Stance;

    // On entering a phase (from EnterPhase): its stance change (never into the stance the boss is created in: Beira's
    // stance2 is her pre-emerge idle, not a phase form).
    private IEnumerable<byte[]> BossPhaseBasicAction(int i, BossPhasePoe2 phase, int index, double now) =>
        BossBasicActionsPoe2.ForPhase(_monsters[i].VarietyId, phase, index, CreationStance(i)) is { } action
            ? PlayBasicAction(i, action, now, Math.Max(BasicActionSeconds, phase.EnterEffect is null ? phase.EnterSeconds : 0))
            : [];

    // At the start of the fight (from StartFight): a boss created in a stance of its own changes to stance 1 (BossBase.ot,
    // introsequence: "boss starts off in stance2, then does change to stance1 when a proximity trigger is triggered").
    // The boss's own skill for it is BossBase.ot's starting effect CTS1BossFightStart (GrantedEffects 2735, ActiveSkills
    // change_to_stance1, ActionTypes ChangeToStance1; bosses.json's "starting" skill), which the ACT's creation stance
    // block plays as its ChangeToStance1 key (Draven's emerge_01, the Executioner's emerge_01 ...); without it, the
    // ChangeToStance1 basic action its .ot declares (Beira, the Executioner, the Crowbell). It keeps the boss busy for
    // that clip (else BasicActionSeconds).
    private IEnumerable<byte[]> BossIntroStanceChange(int i, BossState b, double now)
    {
        if (BossBasicActionsPoe2.StanceNumber(CreationStance(i)) is not > 1) yield break;
        double seconds = AnimationClips.KeyLengthMs(_monsters[i].VarietyId, "ChangeToStance1") is int ms ? ms / 1000.0 : BasicActionSeconds;
        if (b.Data?.SkillId(IntroStanceEffect) is uint skill)
        {
            b.LeftCreationStance = true;
            var at = MonsterCell(i, now);
            BossBusy(i, now + seconds);
            yield return InstanceSkillsPoe2.ActionStarted(MonsterId(i), at.X, at.Y, at.X, at.Y, skill, MonsterActionFlags);
            yield break;
        }
        if (BossBasicActionsPoe2.ForIntro(_monsters[i].VarietyId, CreationStance(i)) is not { } action) yield break;
        foreach (var m in PlayBasicAction(i, action, now, seconds))
        {
            b.LeftCreationStance = true;
            yield return m;
        }
    }

    /// <summary>BossBase.ot's starting effect for its introsequence (ChangeToStance1BossFightStart).</summary>
    public const string IntroStanceEffect = "CTS1BossFightStart";

    // On a reset (from ResetBoss): back to the stance the boss is created in when the fight left it (Beira: stance2), else
    // to stance 1 after a phase's stance change.
    private IEnumerable<byte[]> BossResetBasicAction(int i, int phaseBefore, bool leftCreationStance, double now) =>
        (leftCreationStance ? BossBasicActionsPoe2.ToStance(_monsters[i].VarietyId, CreationStance(i))
            : phaseBefore > 0 ? BossBasicActionsPoe2.ForReset(_monsters[i].VarietyId) : null) is { } action
            ? PlayBasicAction(i, action, now, 0) : [];

    // A dormant monster woken (from WakeDormant): its Emerge when its type has one, busy for the Emerge clip its ACT names
    // when the data times it (the Putrid Wolf's transform_to_corrupted_wolf_01, 6.8 s; the treant's morph_01, 10.5 s), else
    // BasicActionSeconds.
    private IEnumerable<byte[]> WakeBasicAction(int k, double now) =>
        BossBasicActionsPoe2.Declares(_monsters[k].VarietyId, "Emerge")
            ? PlayBasicAction(k, "Emerge", now, EmergeSeconds(k))
            : [];

    /// <summary>How long the k-th monster's Emerge keeps it busy: its ACT's Emerge clip (animation-clips.json), else
    /// <see cref="BasicActionSeconds"/>.</summary>
    internal double EmergeSeconds(int k) =>
        AnimationClips.KeyLengthMs(_monsters[k].VarietyId, "Emerge") is int ms and > 0 ? ms / 1000.0 : BasicActionSeconds;
}
