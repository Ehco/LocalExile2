using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Held skills (wave 84, <see cref="InstanceHeldPoe2"/>): what the client sends while a skill's button is held, and how
/// the hold goes on. In lockstep the client plays an action only from the server's 0x1c8 and does not repeat by itself,
/// so the server starts each next action of the hold when the last one ends (<c>HeldTick</c>), on the hold's target while
/// it lives, else at its latest aim. Here:
/// <list type="bullet">
/// <item>a use the client re-sends while the button stays held (0x1a5 options bit 4: the cursor moved onto a monster or
/// off it, or the target died) changes the hold's target and aim for its next action instead of starting a new one
/// over the action in progress (before, that cut the swing or cast short: its hits were dropped and its cost paid
/// again, and a channel such as Flameblast lost its stages);</item>
/// <item>the re-aims onto an object (0x1aa, 0x1a7) and at an absolute cell (0x1a9, 0x1a6) steer the hold as 0x1a8 does;</item>
/// <item>a held skill's key let go (0x1ad with its id) ends the hold as 0x1ac does;</item>
/// <item>each repeat starts when the last action ended, not at the next frame after it, so a held skill keeps its rate
/// (a frame of 33 ms late on every repeat made a 0.75 s Chaos Bolt about 4 % slower);</item>
/// <item>a heavy stun or a freeze of the player pauses the hold instead of ending it: the client still holds the button
/// (it goes on re-aiming and sends no new press), so the next action starts when the stun ends, at the target a
/// continuation named meanwhile (before, a monster's heavy-stunning hit stopped a held cast for good, live
/// 2026-11-30).</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether a held continuation (0x1a5 options bit 4) only re-aims the hold (env <c>Game_POE2_HELD_QUEUE</c>;
    /// on unless "0", which brings back the old answer: a new action at once over the one in progress).</summary>
    public static bool QueueHeldContinuations { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_HELD_QUEUE") != "0";

    /// <summary>How far back (seconds) a held repeat may be dated to the end of the last action: one frame. A longer gap
    /// (an approach, a refused use) starts the repeat when it is found.</summary>
    public const double HeldCatchUp = FrameMs / 1000.0;

    /// <summary>The skill held now (the next action repeats it), null when none.</summary>
    public uint? HeldSkillId { get { lock (_lock) return _held?.SkillId; } }

    /// <summary>The held skill's target object for its next action, null when it goes at the ground.</summary>
    public uint? HeldTarget { get { lock (_lock) return _held?.Target; } }

    /// <summary>The held skill's aim for its next action, relative to the player.</summary>
    public (int X, int Y)? HeldAim { get { lock (_lock) return _held?.Aim; } }

    // The time a held repeat starts at: the end of the last action when that was within the last frame, so the repeats
    // keep the action's rate rather than the frame's.
    private double HeldStartTime(double now) => now - _attackFreeAt <= HeldCatchUp ? Math.Min(now, _attackFreeAt) : now;

    // The messages of a hold, before the other uses: null when the message is not one of them.
    private IReadOnlyList<byte[]>? HandleHeld(ReadOnlySpan<byte> message, double now)
    {
        if (InstanceSkillsPoe2.ReadUseSkill(message, out _) is { } use) return HeldContinuation(use, now);
        if (InstanceHeldPoe2.ReadAimObject(message) is { } onObject) return ReAimHeldAtObject(onObject.SkillId, onObject.ObjectId, now);
        if (InstanceHeldPoe2.ReadAimAbsolute(message) is { } absolute)
        {
            var from = Walk.Cell(now);
            return ReAimHeld(absolute.SkillId, (absolute.X - from.X, absolute.Y - from.Y), now);
        }
        if (ReadReleaseSkill(message) is uint key && (_held?.SkillId == key || _heldCast?.SkillId == key))
        {
            _held = null;
            return ReleaseRegistered(now);
        }
        return null;
    }

    // A use re-sent while the button is held, of the skill held: the hold's next action goes at what it names (a live
    // monster, or the ground); the action in progress plays on. Null (the use's usual paths) for a press, another
    // skill, or an object that is not a live monster (an item, an NPC, a chest).
    private IReadOnlyList<byte[]>? HeldContinuation(UseSkillPoe2 use, double now)
    {
        if (!QueueHeldContinuations || !InstanceHeldPoe2.IsContinuation(use) || _held is not { } held || held.SkillId != use.SkillId) return null;
        int? monster = use.TargetId is uint t ? MonsterIndex(t) : null;
        if (use.TargetId is not null && monster is null) return null;
        var from = Walk.Cell(now);
        var aim = use.TargetId is null ? (use.X, use.Y) : (use.X - from.X, use.Y - from.Y);
        _held = held with { Target = monster is not null ? use.TargetId : null, Aim = aim };
        if (_heldCast is { } cast && cast.SkillId == use.SkillId)
            _heldCast = cast with { Aim = aim, From = from, Now = now, Target = _held.Target, Monster = monster };
        return [];
    }

    // A re-aim onto an object (0x1aa, 0x1a7): a live monster becomes the hold's target; anything else is a re-aim at its
    // cell when the server knows it, else ignored.
    private IReadOnlyList<byte[]> ReAimHeldAtObject(uint skillId, uint objectId, double now)
    {
        if (MonsterIndex(objectId) is not int monster) return [];
        var from = Walk.Cell(now);
        var cell = MonsterCell(monster, now);
        var aim = (cell.X - from.X, cell.Y - from.Y);
        var retarget = HeldRetarget(skillId, objectId, cell, now);
        if (_held is { } held && held.SkillId == skillId) _held = held with { Target = objectId, Aim = aim };
        if (BehaviourOf(skillId) is { } found)
        {
            if (found.Behaviour.ReAim is { } reAim && _heldCast is { } cast && cast.SkillId == skillId)
            {
                _heldCast = cast with { Aim = aim, From = from, Now = now, Target = objectId, Monster = monster };
                return [.. retarget, .. reAim(this, _heldCast)];
            }
            return retarget;
        }
        return [.. retarget, .. SteerApproach(skillId, aim, now)];
    }

    /// <summary>Whether a re-aim onto another monster during the held skill's action answers with S→C 0x1cb (env
    /// <c>Game_POE2_HELD_RETARGET</c>; off unless "1"). Off by default: the message reaches the same Actor function as the
    /// client's own re-aim outside lockstep, and changes only the action in progress (its target object dropped, its
    /// cell moved). It cannot move the target highlight: the outline is drawn from the client's input target selector
    /// (<c>[[+0x1d0]+0x3f0]+0xa8</c>, SetTarget 0x1401a3510 → its vtable +0x168 0x1401a55f0 → Targetable 0x1417e96e0 /
    /// 0x1417e9b00), which no server message sets. Not seen to fire live (gateway-retarget-session.log has no 0x1aa);
    /// see PORTING-POE2.md, "Held retarget".</summary>
    public static bool RetargetHeldActions { get; } = Environment.GetEnvironmentVariable("Game_POE2_HELD_RETARGET") == "1";

    /// <summary>This session's <see cref="RetargetHeldActions"/> (tests turn it on for one session).</summary>
    public bool RetargetHeld { get; set; } = RetargetHeldActions;

    // The action in progress is of the held skill and was aimed at another object: 0x1cb with the new monster's cell
    // makes it drop the old target object and re-aim there, as the client itself does outside lockstep. The next 0x1c8
    // of the hold names the new monster either way (StartAction 0x141e4d4d0 → SetTargetEntity 0x141988680 on the new
    // action). Nothing for the same monster moving (the client re-sends 0x1aa each cell).
    private IReadOnlyList<byte[]> HeldRetarget(uint skillId, uint objectId, (int X, int Y) cell, double now)
    {
        if (!RetargetHeld || now >= _attackFreeAt) return [];
        uint? before = _held is { } held && held.SkillId == skillId ? held.Target
            : _heldCast is { } cast && cast.SkillId == skillId ? cast.Target : objectId;
        return before == objectId ? [] : [InstanceHeldPoe2.ActionTarget(PlayerId, cell.X, cell.Y)];
    }

    // A re-aim (0x1a8, 0x1a9, 0x1a6) of the skill held: its behaviour's ReAim, else the hold's aim at the ground and the
    // approach of a melee attack steered (a re-aim gets no answer).
    private IReadOnlyList<byte[]> ReAimHeld(uint skillId, (int X, int Y) aim, double now)
    {
        if (ReAimRegistered(skillId, aim, now) is { } reAimed) return reAimed;
        if (_held is { Target: null } held && held.SkillId == skillId) _held = held with { Aim = aim };
        return SteerApproach(skillId, aim, now);
    }

    private IReadOnlyList<byte[]> SteerApproach(uint skillId, (int X, int Y) aim, double now)
    {
        if (_approach is not null && _player.Skills?.FirstOrDefault(s => s.Id == skillId) is { } skill
            && AttackPoe2.Of(skill) is { Projectile: false } attack)
        {
            var at = ApproachCell(now);
            Approach(at, (at.X + aim.X, at.Y + aim.Y), attack, now);
        }
        return [];
    }
}
