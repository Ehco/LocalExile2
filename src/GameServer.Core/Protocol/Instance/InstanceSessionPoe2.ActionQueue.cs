using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The player's action queue (PORTING-POE2.md, "The action queue"): whether a use (0x1a5) that comes while the player's
/// action plays starts now, cutting that action, or waits for it, and when a waiting use is dropped. In lockstep the client
/// applies none of this to the server's 0x1c8: the 0x1c8 case marks its action with flag 0x8000 (<c>+0x142</c>), and
/// StartAction 0x141e4d4d0 puts it in the queued slot (Actor +0x248) and runs the queue (0x141e4ef20), whose test
/// 0x141e4e340 passes any action with that flag at once (0x141e4e3ed) and whose promotion ends the current action
/// (Actor vtable +0x130 at 0x141e4f461). Live (logs/combat-client-20261201b.log) every one of the 1,466 player 0x1c8 the
/// client read became its current action at once, none queued. So the rule must live on the server: a use the client's
/// own queue would hold is held here, and its 0x1c8 goes out when the client's queue would have started it. Before, the
/// server sent the 0x1c8 at once (the client cut its cast there) but dated the new cast to the old one's end, and
/// dropped the old cast's release: the new cast landed up to its whole time late, and a cast the client had already
/// released (sparks drawn) could be dropped by the next use.
///
/// The rule is the client's own for an action without that flag (0x141e4e340 with the queue's arguments, the action's
/// vtable +0x290 = 0x141986ba0 and +0x2a0 = 0x141986e80), with Q the waiting use and C the action in progress:
/// <list type="bullet">
/// <item>no action in progress: Q starts;</item>
/// <item>within 30 ms of C's start (Actor +0x41c = 0.03 at the promotion 0x141e4f922, counted down per frame): Q waits;</item>
/// <item>a dodge roll or a skill of type CanCancelActions (C's +0x3c0 = 0x141982cc0, when C is neither): Q starts;</item>
/// <item>C's lock_cancelling windows (the clip's LockCancellingEventType events, player-clips.json "lock"): "past the
/// lock" is the clip time from the last window's start (+0x2a0 through +0x2a8 0x141986ef0; a clip without one is always
/// past it); "cancellable" is outside every window (+0x290, the event's end through its vtable +0x48), not before the
/// first window for a skill with cannot_cancel_skill_before_contact_point (Stats 0x22e3), and never for
/// skill_cannot_be_interrupted (+0x260, 0x1ac0) or skill_cannot_be_stunned (+0x270, 0x1ac1);</item>
/// <item>a use without the press flag 0x0400 before the lock: waits (0x141e4eba6); C not cancellable: waits
/// (0x141e4eb1a);</item>
/// <item>C a dodge roll (player_allow_dodge_roll_cancel, Character.ot 1): Q starts unless it is a move or an
/// interaction (0x141e4eb3b-0x141e4eb88);</item>
/// <item>Q a move (action 0x2909) or an interaction (0xc266, a pickup, a talk, a chest): starts (0x141e4e7e4);</item>
/// <item>Q the same skill as C: waits (0x141e4ed3b); C of type Travel: waits (0x141e4ed45);</item>
/// <item>else Q starts before C's lock and waits after it (0x141e4ed77).</item>
/// </list>
/// A waiting use is dropped once it has waited longer than its skill's action_allowed_queue_time_override_ms (Stats
/// 0x448f), 400 ms without one (0x141e4efc5-0x141e4f02a); a move and a channelled skill (type Channel, vtable +0x300
/// 0x141989ae0) wait without limit. A newer use replaces a waiting one (StartAction 0x141e4db61-0x141e4dc00).
/// Not modelled: the walk-up branch for a target farther than 20 cells (0x141e4ebff-0x141e4ed1c), crossbow ammo
/// (0x141e4eacb, 0x141e4ed51), C channelled (its own release path), the Actor timers +0x420 (0.2 s at 0x141e4ee78) and
/// +0x424 (from the Actor's state, 0x142158577; added to the queue time), taken as 0, the component test before the
/// queue time (0x141e4ef7e, taken as passed for the player), and a re-aim of the waiting use (the Player component's
/// +0x110 sets its object, 0x141de1cd0).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether a use during the player's action follows the client's queue rule (env
    /// <c>Game_POE2_ACTION_QUEUE</c>; on unless "0", which brings back the older answer: the 0x1c8 at once, the cast
    /// dated to the end of the one in progress).</summary>
    public static bool QueuePlayerActionsDefault { get; } = Environment.GetEnvironmentVariable("Game_POE2_ACTION_QUEUE") != "0";

    /// <summary>This session's <see cref="QueuePlayerActionsDefault"/> (tests turn it off for one session).</summary>
    public bool QueuePlayerActions { get; set; } = QueuePlayerActionsDefault;

    /// <summary>How long a use may wait when its skill has no action_allowed_queue_time_override_ms: 400 ms (0x190,
    /// 0x141e4eff1).</summary>
    public const double DefaultActionQueueSeconds = 0.4;

    /// <summary>The time after an action starts before the next may (Actor +0x41c = 0x3cf5c28f, 0.03, 0x141e4f922).</summary>
    public const double ActionStartLockout = 0.03;

    /// <summary>The action ids of a move and an interaction (Actor +0x120; the basic actions' skill ids are these with
    /// 0x20000000, Move 0x20002909, interaction 0x2000c266).</summary>
    public const ushort MoveActionId = 0x2909, InteractionActionId = 0xc266;

    // The player's action the client plays now (Actor +0x238), as the server last started it: its skill, when its
    // animation starts and ends, and the time its clip was asked to last (the lock windows are scaled by it).
    private sealed record PlayerAction(uint SkillId, double Start, double End, double Seconds);

    private PlayerAction? _playerAction;

    // The start and time of the action the next player 0x1c8 is for, set where the action is made (a swing that starts
    // after an approach starts at its arrival).
    private (uint SkillId, double Start, double Seconds)? _actionTiming;

    private void NoteActionTiming(uint skillId, double start, double seconds) => _actionTiming = (skillId, start, seconds);

    // A use waiting for the action in progress: the message as it came, when it came, until when it may wait, and
    // whether its button was let go meanwhile.
    private sealed record QueuedUse(byte[] Message, UseSkillPoe2 Use, double At, double Expires, bool Released);

    private QueuedUse? _queuedUse;

    /// <summary>The skill of the use waiting for the player's action to end, null when none (tests).</summary>
    public uint? QueuedSkillId { get { lock (_lock) return _queuedUse?.Use.SkillId; } }

    // A player 0x1c8 went out: that action is the client's current one from now.
    private void NotePlayerAction(uint skillId, double now)
    {
        double end = Math.Max(now, _attackFreeAt);
        var (start, seconds) = _actionTiming is { } t && t.SkillId == skillId ? (t.Start, t.Seconds) : (now, end - now);
        // The roll keeps its own clock (InstanceSessionPoe2.Dodge.cs): its 1 s clip, from its start.
        if (skillId == Poe2StartingSkills.DodgeRollId && _roll is { } roll)
            (start, end, seconds) = (roll.Start, roll.End, DodgeRollSeconds);
        _actionTiming = null;
        _playerAction = new(skillId, start, end, seconds);
    }

    private bool PlayerActionInProgress(double now) => _playerAction is { } a && now < a.End;

    // The client's action ends early (a move cancels it, a stun interrupts it, a new action replaces it).
    private void EndPlayerAction(double now)
    {
        if (_playerAction is { } a) _playerAction = a with { End = Math.Min(a.End, now) };
    }

    // The gate for a use (0x1a5) at `now`: null when it starts now (the action in progress, if any, is cut first), else
    // the answer to it (nothing: it waits, or is dropped).
    private IReadOnlyList<byte[]>? GateUse(ReadOnlySpan<byte> message, UseSkillPoe2 use, double now)
    {
        if (!QueuePlayerActions) return null;
        var replaced = _queuedUse;
        _queuedUse = null;
        if (!PlayerActionInProgress(now))
        {
            // The client has no action (it ended, or a move cancelled it): the new one starts now, not when the server's
            // last cast would have ended.
            _startsNow = use.SkillId != Poe2StartingSkills.DodgeRollId;
            return null;
        }
        var action = _playerAction!;
        if (CanStartAt(use, action, now))
        {
            measure?.Emit("action_gate", now, PlayerId, use.TargetId, new { decision = "cut", current = action.SkillId,
                into = now - action.Start, replaced = replaced?.Use.SkillId }, use.SkillId);
            // The use's own path ends the action in progress (CancelAttack) once it has checked its cost and cooldown: a
            // use refused there sends nothing, and the client's action plays on. The dodge roll's path does its own.
            _startsNow = use.SkillId != Poe2StartingSkills.DodgeRollId;
            return null;
        }
        _queuedUse = new(message.ToArray(), use, now, now + QueueSeconds(use), false);
        measure?.Emit("action_gate", now, PlayerId, use.TargetId, new { decision = "queue", current = action.SkillId,
            into = now - action.Start, ends = action.End - now, expires = _queuedUse.Expires - now, replaced = replaced?.Use.SkillId }, use.SkillId);
        return [];
    }

    // Set while a use the gate let through is answered: its path's CancelAttack ends the action in progress there.
    private bool _startsNow;

    // The client cuts the action in progress for the new one (CancelAttack has dropped its hits and casts not released
    // yet): the new action starts now, not at the end of the one it replaces.
    private void InterruptPlayerAction(double now)
    {
        _attackFreeAt = Math.Min(_attackFreeAt, now);
        _clientActionEnds = Math.Min(_clientActionEnds, now);
        EndPlayerAction(now);
        EndRollForSprint(now);   // a roll cut after its lock window: its movement ends with its action
        if (now < Walk.PausedUntil && !PlayerStunBlocks(now)) Walk.PauseUntil(now);
    }

    // The button of the waiting use let go (0x1ac, or its key's 0x1ad) before it started.
    private void ReleaseQueuedUse(uint? skillId)
    {
        if (_queuedUse is { } q && (skillId is null || skillId == q.Use.SkillId)) _queuedUse = q with { Released = true };
    }

    // The waiting use, once the client's queue would start it: answered as if it came then (its 0x1c8 goes out now);
    // dropped once it has waited too long.
    private IEnumerable<byte[]> QueueTick(double now)
    {
        if (_queuedUse is not { } q) yield break;
        double? ready = ReadyTime(q, now);
        if (ready is not double at)
        {
            if (now > q.Expires) DropQueuedUse(q, now);
            yield break;
        }
        if (at > q.Expires) { DropQueuedUse(q, now); yield break; }
        _queuedUse = null;
        // It starts in the frame that finds it ready, as the client's queue promotes it in its frame (0x141e4ef20 runs
        // per frame): the 0x1c8 goes out now and the client starts it on arrival, so the cast is not dated back.
        double t = now;
        measure?.Emit("action_gate", t, PlayerId, q.Use.TargetId, new { decision = "start", waited = t - q.At }, q.Use.SkillId);
        var answers = HandleLocked(q.Message, t);
        _startsNow = false;
        foreach (var m in answers) yield return m;
        if (q.Released)
        {
            // Let go while it waited: one action, no hold (a channel gets its release).
            if (q.Use.SkillId == ClickMoveSkill) _clickHeld = false;
            if (_held?.SkillId == q.Use.SkillId) _held = null;
            foreach (var m in ReleaseRegistered(t)) yield return m;
        }
    }

    private void DropQueuedUse(QueuedUse q, double now)
    {
        _queuedUse = null;
        measure?.Emit("action_gate", now, PlayerId, q.Use.TargetId, new { decision = "drop", waited = now - q.At }, q.Use.SkillId);
    }

    // The first time in [the use's arrival, now] at which the client's queue would start it, null when none yet. The
    // answer changes only at the action's lockout end, its lock windows' ends and its end.
    private double? ReadyTime(QueuedUse q, double now)
    {
        if (!PlayerActionInProgress(q.At)) return q.At;
        var a = _playerAction!;
        var times = new List<double> { q.At, a.Start + ActionStartLockout, a.End };
        if (ActionLocks(a) is { } locks) times.AddRange(locks.Select(w => a.Start + w.To + 1e-6));
        foreach (double t in times.Where(t => t >= q.At && t <= now).Order())
            if (!PlayerActionInProgress(t) || CanStartAt(q.Use, a, t)) return t;
        return null;
    }

    // The client's queue test (0x141e4e340) for use q against action a at time t (a in progress).
    private bool CanStartAt(UseSkillPoe2 q, PlayerAction a, double t)
    {
        if (t < a.Start + ActionStartLockout) return false;
        bool roll = q.SkillId == Poe2StartingSkills.DodgeRollId, currentRoll = a.SkillId == Poe2StartingSkills.DodgeRollId;
        var current = GemOf(a.SkillId)?.Gem.Effect;
        var queued = GemOf(q.SkillId)?.Gem.Effect;
        // C's +0x3c0 (0x141982cc0): a roll or a CanCancelActions skill cancels C at once, unless C is one itself.
        if ((roll || queued?.Is("CanCancelActions") == true) && !currentRoll && current?.Is("CanCancelActions") != true) return true;
        if (roll && currentRoll) return true;   // the roll's own rule (InstanceSessionPoe2.Dodge.cs)
        if (current?.Is("Channel") == true) return true;   // not modelled: as before
        ushort id = (ushort)q.SkillId;
        bool moveOrInteraction = (q.SkillId & 0xffff0000) == 0x20000000 && id is MoveActionId or InteractionActionId;
        // The same skill again waits on every path below (0x141e4ed3b, or a gate before it), whatever the windows.
        if (q.SkillId == a.SkillId && !moveOrInteraction && !currentRoll) return false;
        if (LockState(a, t) is not var (past, cancellable)) return true;   // not known (a gap, noted): as before, the use starts now
        bool press = (q.Flags & InstanceHeldPoe2.PressFlag) != 0;
        if (!press && !past) return false;
        if (!cancellable) return false;
        if (currentRoll) return !moveOrInteraction;
        if (moveOrInteraction) return true;
        if (q.SkillId == a.SkillId || current?.Is("Travel") == true) return false;
        return !past;
    }

    // Action a at time t: whether it is past its (last) lock_cancelling start (+0x2a0) and whether it may be cancelled
    // (+0x290); null when its windows are not known.
    private (bool Past, bool Cancellable)? LockState(PlayerAction a, double t)
    {
        if (ActionLocks(a) is not { } locks) return null;
        double at = t - a.Start;
        bool past = locks.Length == 0 || at >= locks[^1].From;
        bool inside = locks.Any(w => at >= w.From && at <= w.To);
        var flags = GemOf(a.SkillId)?.Gem.Effect.Sets is [var main, ..] ? main.Flags : [];
        bool beforeContact = locks.Length > 0 && at < locks[0].From && flags.Contains("cannot_cancel_skill_before_contact_point");
        bool locked = flags.Contains("skill_cannot_be_interrupted") || flags.Contains("skill_cannot_be_stunned");
        return (past, !(inside || beforeContact || locked));
    }

    // A direction move against the facing cancels the action in progress only when it may be cancelled (0x141e5e3e6,
    // the action's vtable +0x290); within a lock_cancelling window the action plays on and the walk starts at its end.
    private bool PlayerActionLocked(double now) =>
        QueuePlayerActions && PlayerActionInProgress(now) && LockState(_playerAction!, now) is { Cancellable: false };

    // How long a use may wait: its skill's action_allowed_queue_time_override_ms, else 400 ms; a move and a channelled
    // skill without limit.
    private double QueueSeconds(UseSkillPoe2 use)
    {
        if (use.SkillId == (0x20000000u | MoveActionId)) return double.PositiveInfinity;
        if (use.SkillId == Poe2StartingSkills.DodgeRollId) return DodgeRollQueueSeconds;
        var effect = GemOf(use.SkillId)?.Gem.Effect;
        if (effect?.Is("Channel") == true) return double.PositiveInfinity;
        return effect?.Sets is [var main, ..] && main.Stats.GetValueOrDefault("action_allowed_queue_time_override_ms") is > 0 and var ms
            ? ms / 1000.0 : DefaultActionQueueSeconds;
    }

    // The lock windows of the player's action (seconds after its start), from the clip the client plays for it; null
    // when the data cannot tell (noted once as a gap).
    private (double From, double To)[]? ActionLocks(PlayerAction a)
    {
        if (!Poe2AnimationClips.Enabled) return null;
        string? effectId = a.SkillId == Poe2StartingSkills.DodgeRollId ? DodgeRollEffectId
            : GemOf(a.SkillId)?.Gem.Effect.Id ?? PlayerEffectId(a.SkillId);
        if (effectId is null) return null;
        var (locks, gap) = PlayerClips.LockWindows(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, a.Seconds,
            _strikeChain is { } chain && chain.Skill == a.SkillId && chain.Start == a.Start ? chain.Part : null, scaleSlow: Poe2Build.Is100);
        if (locks is null) Poe2AnimationClips.NoteGap($"player {ClassRow.ObjectType} {effectId} lock windows", gap!);
        return locks;
    }

    /// <summary>The dodge roll's GrantedEffects Id (GrantedEffects row 25).</summary>
    public const string DodgeRollEffectId = "DodgeRollPlayer";
}
