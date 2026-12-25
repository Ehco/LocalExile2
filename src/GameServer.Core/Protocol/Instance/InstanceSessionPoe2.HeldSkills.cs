using System.Buffers.Binary;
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
        if (ReadReleaseSkill(message) is uint letGo) ReleaseQueuedUse(letGo);
        if (ReadReleaseSkill(message) is uint key && (_held?.SkillId == key || _heldCast?.SkillId == key))
        {
            _held = null;
            return ReleaseRegistered(now);
        }
        return null;
    }

    // Whether the last press was a click on an object. Only the next press ends it: a button let go is re-sent no more, and
    // the client's own "let go" cannot be trusted here, it comes with the finger still down once the object is gone (live
    // 2026-12-25 16:20:44.713 and 16:20:49.254: an orb taken, Contagion cast 33 and 59 ms later without a press). With it,
    // the skill another key held at that press.
    private bool _objectClickHeld;
    private uint? _heldAtClick;

    // Whether a use is only the client's re-send of a held button that must start nothing. The client re-sends when what
    // is under the cursor changes, and an object near the player is used within a frame of the press, long before a finger
    // is off the button. The re-send then names the next object, the same one again, or the button's skill at the ground.
    // Answered as a new use, one click took two items or took one and cast (live 2026-12-25 14:35:35.111, 15:17:06.052),
    // and opened the stash twice (14:30:10.470, 24 ms after the click). So a re-send never uses an object, and after a
    // click on one the button starts no skill until it is pressed again. Another key's hold goes on; so does a held Move,
    // once the player has reached the object.
    private bool HeldClickRepeats(ReadOnlySpan<byte> message, double now)
    {
        if (InstanceSkillsPoe2.ReadUseSkill(message, out _) is not { } use) return false;
        bool onObject = ClicksObject(use);
        if (InstanceHeldPoe2.IsContinuation(use) || _objectClickHeld && (use.Flags & InstanceHeldPoe2.PressFlag) == 0)
            return onObject || _objectClickHeld && use.SkillId != _heldAtClick && (use.SkillId != ClickMoveSkill || WalksToObject);
        _objectClickHeld = onObject;
        _heldAtClick = _held?.SkillId;
        AdvancePickup(now);
        return false;
    }

    // Whether a use is a click on an object: an interaction, or any skill on what the server then uses instead of casting
    // (a ground item, an NPC or other usable object, a chest, a lift, a town portal). An attack on a breakable is an attack.
    private bool ClicksObject(UseSkillPoe2 use)
    {
        if (use.TargetId is not uint target) return false;
        if (use.SkillId == InstanceNpcsPoe2.InteractSkillId || _groundItems.ContainsKey(target) || IsUsable(target) || target == _portal?.Id) return true;
        if (ChestIndex(target) is int chest) return !_chests[chest].Breakable || use.SkillId == ClickMoveSkill;
        long exit = (long)target - ExitId(0);
        return exit >= 0 && exit < _exits.Count && _exits[(int)exit].Lift is not null;
    }

    // Whether the player is on the way to the object clicked (stairs are walked to as a Move without its button).
    private bool WalksToObject => _pickup is not null || _talk is not null || _chestAction is not null || _portalWalk is not null
        || _clickPath is not null && !_clickHeld;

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
    /// <c>Game_POE2_HELD_RETARGET</c>; off unless "1"). Off, and it should stay off: the message reaches the same Actor
    /// function as the client's own re-aim outside lockstep (0x141e69710), which drops the action's target object
    /// (SetTargetEntity 0x141988680 with null) and hands the new cell to the action's vtable +0x128. For an ordinary
    /// attack or spell that slot is the no-op 0x14010c9b0 (1,173 of the 1,213 action vtables, those with 0x14197b260 at
    /// +0x50), and the target-dropped hook +0x580 is the no-op too (1,204 of 1,213; 0x141970f00, which keeps the old
    /// target's position, is in 2). So the cast in progress stops following its monster and aims at its 0x1c8 cell (the
    /// monster's cell when the cast began), and never at the new monster: worse on screen, while the server's own
    /// release still goes at the first monster. The retarget that is real client behaviour is the next action's: the
    /// next 0x1c8 names the new monster (SetTargetEntity from the 0x1c8 case, 0x14215970c), which the hold already
    /// sends (live 2026-12-01: 54 of 54 repeats after a 0x1aa or a 0x1B continuation named the monster the client
    /// named). It cannot move the target highlight either: the outline is drawn from the client's input target selector
    /// (<c>[[+0x1d0]+0x3f0]+0xa8</c>, SetTarget 0x1401a3510 → its vtable +0x168 0x1401a55f0 → Targetable 0x1417e96e0 /
    /// 0x1417e9b00), which no server message sets. No log has ever carried a 0x1cb (the 2026-11-30 "worse" session had
    /// no 0x1aa at all: its stopped hold was the heavy stun, fixed since); see PORTING-POE2.md, "Held retarget".</summary>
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

    // ---- The player's own action and the walk (held skill + WASD, live 2026-11-30) ----

    /// <summary>Stats keys (Stats.datc64 row + 1) the client's "may this action go on while walking" test reads
    /// (action vtable +0x50 = 0x14197b260): can_perform_skill_while_moving and not cannot_perform_skills_while_moving.</summary>
    public static uint CanPerformSkillWhileMovingKey => Poe2Build.Is100 ? Poe2Build.Stat(0x4615u) : 0x473fu;
    public static uint CannotPerformSkillsWhileMovingKey => Poe2Build.Is100 ? Poe2Build.Stat(0x4a1eu) : 0x4b3du;

    // The direction the player's action in progress faces (its 0x1c8 aim minus its from-cell), while it plays.
    private (int X, int Y) _actionFacing;

    // 1.0 can also signal walking through the effect type, even when the granted record has no
    // positive movement stat. A skill or player restriction takes priority over either permission.
    private bool ClientWalksDuring(uint skillId)
    {
        var skill = _player.Skills?.FirstOrDefault(s => s.Id == skillId);
        if (skill is null) return false;
        var stats = skill.RecordStats;
        static bool Banned((uint Key, int Value) stat) => stat.Key == CannotPerformSkillsWhileMovingKey && stat.Value != 0;
        if (stats?.Any(Banned) == true || _player.Stats?.Any(Banned) == true) return false;
        if (stats?.Any(st => st.Key == CanPerformSkillWhileMovingKey && st.Value != 0) == true) return true;
        if (!Poe2Build.Is100) return false;
        if (GemOf(skillId) is { } gem) return gem.Gem.Effect.Is("UsableWhileMoving");
        return skillId == Poe2StartingSkills.WeaponAttackId && MainHand?.Attack is { Projectile: true };
    }

    // Each 0x1c8 the server starts for the player: in lockstep the client plays it from its from-cell (StartAction
    // 0x141e4d4d0 stores the cell at Actor +0x3bc; when the action is promoted, 0x141e50030 puts the player there whenever
    // it differs, 0x141e5008e-0x141e50144, mode 2) and, for an action it cannot perform while moving, holds the direction
    // walk until the action ends (0x141e5e000). The walk estimate does the same, so the next action's from-cell is where
    // the player stands instead of where a free walk would have taken it (before: a forward jump at each held repeat,
    // then a jump back when the next 0x63 reported the real cell, gateway-stun-session.log 17:09:03.075 / 03.295 and
    // 17:14:45.851 / 45.892).
    private void NotePlayerActions(IReadOnlyList<byte[]> sent, double now)
    {
        Span<int> v = stackalloc int[4];
        foreach (var m in sent)
        {
            if (m.Length < 17 || BinaryPrimitives.ReadUInt16BigEndian(m) != InstanceSkillsPoe2.ActionStartedId
                || BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) != PlayerId) continue;
            int at = 13;
            ushort flags = BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(at));
            at += 2 + ((flags & 0x80) != 0 ? 4 : 0);
            bool ok = true;
            for (int i = 0; i < 4 && ok; i++) ok = InstanceMovementPoe2.TryReadCompactInt(m, ref at, out v[i]);
            if (!ok || at + 4 > m.Length) continue;
            uint skillId = BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(at));
            NoteHeavyStunWindow(skillId, now);   // the action's heavy stun window (InstanceSessionPoe2.Stun.cs)
            // The client's current action now (PlayerProjectileHit; the engine's echoes note it as they go out).
            NoteClientAction(skillId, Math.Max(now, _attackFreeAt));
            NotePlayerAction(skillId, now);   // the action queue's current action (InstanceSessionPoe2.ActionQueue.cs)
            if (_player.Skills?.Any(s => s.Id == skillId) != true) continue;
            // The client stands where the action starts; other per-frame work may have walked the estimate past the
            // last action's end before the next one was dated back to it (HeldStartTime).
            Walk.SetCell(v[0], v[1], now);
            if (ClientWalksDuring(skillId) || _attackFreeAt <= now) continue;
            _actionFacing = (v[2] - v[0], v[3] - v[1]);
            Walk.PauseUntil(_attackFreeAt);
        }
    }

    // A direction move while the player's action plays: whether the client keeps the action (0x141e5e000 on the 0x64
    // echo). An action it cannot perform while moving (action vtable +0x50 false) stays unless the skill has
    // active_skill_enable_movement_cancelling (0x4e2e, never in our records) or the move points away from the facing
    // (dot product below 0, 0x141e5e33c-0x141e5e356); then it is cancelled when its own gates allow (0x141e5e379-
    // 0x141e5e40d) and the player walks. A stop (0, 0) cancels nothing. A melee attack still walking into reach is left
    // to the older rule (the move ends it where the approach had got).
    // Within the action's lock_cancelling window even a move against the facing keeps it (0x141e5e3e6, its vtable
    // +0x290; InstanceSessionPoe2.ActionQueue.cs).
    private bool MoveKeepsAction(int dx, int dy, double now) =>
        // A mobile attack has no walk pause. A turn or stop must still preserve its pending hit and repeat clock.
        (_playerAction is { } active && active.Start <= now && now < active.End && ClientWalksDuring(active.SkillId))
        || now < Walk.PausedUntil && _approach is null && !(_attack is { } a && a.Stop != a.From && now < a.Arrive)
        && ((long)dx * _actionFacing.X + (long)dy * _actionFacing.Y >= 0 || PlayerActionLocked(now));

    // A use while a heavy stun or a freeze holds the player. The client still sends its input (live 2026-11-30
    // gateway.log 18:32:16.453: a fresh press of Chaos Bolt on 0x1086 during the stun of 15.252-17.264, held until the
    // release at 18.464) and in lockstep waits for the server's 0x1c8. A continuation names the hold's next target; a
    // press of a skill the hold can repeat becomes the hold, so its first action starts when the stun ends (HeldTick)
    // and the next ones while the button stays held. Sent at once, the 0x1c8 would wait in the Actor's queued slot
    // (+0x248, StartAction 0x141e4db61-0x141e4dc00) behind the stun, where a queued action older than
    // action_allowed_queue_time_override_ms (0x448f, 400 ms when 0, 0x141e4efc5-0x141e4f02a) is dropped.
    // A crossbow skill used before its load is done waits in the same way (LoadingAmmo).
    private IReadOnlyList<byte[]> UseDuringStun(UseSkillPoe2 use, double now)
    {
        if (HeldContinuation(use, now) is { } continued) return continued;
        if ((use.Flags & InstanceHeldPoe2.PressFlag) == 0 || InstanceHeldPoe2.IsContinuation(use)) return [];
        if (_player.Skills?.FirstOrDefault(s => s.Id == use.SkillId) is not { } skill) return [];
        if (AttackPoe2.Of(skill) is null && BehaviourOf(use.SkillId) is null) return [];
        int? monster = use.TargetId is uint t ? MonsterIndex(t) : null;
        if (use.TargetId is not null && monster is null) return [];
        var from = Walk.Cell(now);
        var aim = use.TargetId is null ? (use.X, use.Y) : (use.X - from.X, use.Y - from.Y);
        _held = new(use.SkillId, use.Flags, monster is not null ? use.TargetId : null, aim);
        return [];
    }
}
