using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Raise Shield (PORTING-POE2.md, "Raise Shield"): the skill a shield grants. The tower and crest shields (and one targe)
/// carry the display implicit ShieldImplicitDisplayRaiseShield1, which has no stat and no ItemInherentSkills row; the
/// skill is the gem Metadata/Items/Gem/SkillGemShieldBlock (GrantedEffects ShieldBlockPlayer). A buckler's Parry
/// (BucklerImplicitDisplayParry1) and a spear's Spear Throw are named the same way and are not granted yet.
/// <para>It is a channel with one animation, as Cyclone: one 0x1c8 when the shield goes up, nothing while the button is
/// held, S→C 0x1cc when it is let go (base_minimum_channel_time_ms, 250, at the least). While it is up, the hits of
/// monsters in front are blocked. Ours: "in front" is the half plane of the aim (ActiveSkills says "from the front"). Not
/// done: the bash on release (raise_shield_base_retaliation_duration_ms) and the stun a blocked hit builds up.</para>
/// <para>The player walks with it at half speed, facing the cursor. The client walks during the action only when the skill's
/// record has can_perform_skill_while_moving (ShieldBlock's vtable +0x50) and takes the penalty from the record too. In
/// lockstep it does not turn by itself: it sends the held skill's re-aims and waits. S→C 0x1cb is refused for an action
/// performed while walking (0x14223b860), so each re-aim is answered with the player's orientation, locked, or the walk
/// would turn him where he goes (<see cref="ShieldUpkeep(List{byte[]}, double)"/>).</para>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    internal const string RaiseShieldImplicit = "ShieldImplicitDisplayRaiseShield1", RaiseShieldEffect = "ShieldBlockPlayer";
    internal const uint RaiseShieldGemHash = 3564806899;

    // The level it is granted at: no table names one, and its levels move the bash's damage only.
    private const int RaiseShieldLevel = 1;
    private const byte RaiseShieldSlot = 0xfe;   // a slot of no gem: no supports (0xff is the main hand's granted skill)
    private const double RaiseShieldMinimumSeconds = 0.25;

    private static SkillBehaviourPoe2 RaiseShield { get; } = new((s, cast) => s.HoldShield(cast))
    {
        Echo = false, WhileMoving = true, Seconds = _ => RaiseShieldMinimumSeconds, Release = (s, cast) => s.LowerShield(cast),
    };

    // The Raise Shield gem when the off hand in use grants it, or null.
    private Poe2Gems.Gem? OffHandGem =>
        OffHand?.Implicits?.Any(i => i.Id == RaiseShieldImplicit) == true
        && _gemTable.FindHash(RaiseShieldGemHash) is { Effect.Id: RaiseShieldEffect } gem ? gem : null;

    // Its record. The source byte always names the hands in use: beside a wand or a bare hand the main hand's records carry
    // 0, with which the client checks the shield requirement (ActiveSkills WeaponRequirements 31) against empty hands.
    private GrantedSkillPoe2? OffHandGrant(InstanceGemsPoe2.Hand hand) =>
        OffHandGem is { } gem && InstanceGemsPoe2.Skill(gem, RaiseShieldLevel, 0, hand) is { } skill
            ? skill with
            {
                Id = Poe2StartingSkills.OffHandGrantedSkillId, Source = Poe2StartingSkills.WeaponSetOneSource, SkillStats = ShieldRecordStats(gem),
            } : null;

    // What the client's action reads from the record alone: that it walks during it, the walk's penalty (movement_speed_+%_final,
    // 0x141c31670) and how fast that goes afterwards, and how long a turn takes. Read on the 1.0.1 exe only. Left out:
    // movement_speed_while_performing_action_locked_duration_% (50). With it the client gives the speed back once half of the
    // animation has played (0x142222aff), on a held shield after about 2 s; whether retail's record carries it is not known.
    private static List<(uint Key, int Value)>? ShieldRecordStats(Poe2Gems.Gem gem)
    {
        if (!Poe2Build.Is101) return null;
        var own = SkillCooldownPoe2.SkillStats(gem, RaiseShieldLevel);
        var list = new List<(uint Key, int Value)> { (CanPerformSkillWhileMovingKey, 1) };
        foreach (string name in new[] { ShieldWalkPenaltyStat, ShieldWalkRecoveryStat, "active_skill_override_turn_duration_ms" })
            if (own.GetValueOrDefault(name) is not 0 and var value && Poe2SkillStatKeys.ByName.TryGetValue(name, out uint key)) list.Add((key, value));
        return list;
    }

    private const string ShieldWalkPenaltyStat = "movement_speed_+%_final_while_performing_action",
        ShieldWalkRecoveryStat = "movement_speed_acceleration_+%_per_second_while_performing_action";


    // The shield held up: the use that raised it, null when it is down.
    private SkillCastPoe2? _shieldUp;

    // Where the client was last told to face with the shield up; null when its orientation is not locked.
    private (int X, int Y)? _shieldFacing;

    // The walk's penalty: how much slower while the shield is up (0 when it is down and the speed is back), how much of it
    // goes per second afterwards, and since when (null while the shield is up).
    private double _shieldSlow, _shieldRecovery;
    private double? _shieldDownAt;

    /// <summary>The smallest turn (radians) told to the client while a monster aimed at walks by; the cursor's own steps
    /// are larger.</summary>
    private const double ShieldTurnStep = 0.01;

    /// <summary>What the raised shield needs after each message and frame: the client told to face the aim, the walk
    /// estimate at the client's slower pace, and both undone however the shield went down (let go, a stun, a roll, another
    /// skill, the shield taken off, death). An area change makes a new session and a new client object.</summary>
    private void ShieldUpkeep(List<byte[]> sent, double now)
    {
        if (_shieldUp is null && _shieldFacing is null && _shieldSlow == 0) return;
        // The end goes before the frame's other messages: a locked player ignores the facing of his next action.
        sent.InsertRange(0, ShieldEnded(now));
        sent.AddRange(ShieldTurned(now));
        ShieldWalk(now);
    }

    private IReadOnlyList<byte[]> ShieldUpkeep(IReadOnlyList<byte[]> answers, double now)
    {
        if (_shieldUp is null && _shieldFacing is null && _shieldSlow == 0) return answers;
        var sent = new List<byte[]>(answers);
        ShieldUpkeep(sent, now);
        return sent;
    }

    private List<byte[]> ShieldEnded(double now)
    {
        var sent = new List<byte[]>();
        if (_shieldUp is { } up && OffHandGem is null)   // taken off while up: the button still held starts nothing more
        {
            if (_held?.SkillId == up.SkillId) _held = null;
            sent.AddRange(EndShield(up));
        }
        if (_shieldFacing is not { } facing || ShieldRaisedLocked(now)) return sent;
        _shieldFacing = null;
        sent.Insert(0, InstanceMovementPoe2.Orientation(PlayerId, facing.X, facing.Y, locked: false));
        return sent;
    }

    private List<byte[]> ShieldTurned(double now)
    {
        var sent = new List<byte[]>();
        if (!Poe2Build.Is101 || _shieldUp is not { } up || !ShieldRaisedLocked(now)) return sent;
        var aim = ShieldAim(up, now);
        if (aim == (0, 0)) return sent;
        if (_shieldFacing is { } facing)
        {
            double turn = Math.Atan2((double)facing.X * aim.Y - (double)facing.Y * aim.X, (double)facing.X * aim.X + (double)facing.Y * aim.Y);
            if (Math.Abs(turn) < ShieldTurnStep) return sent;
            sent.Add(InstanceMovementPoe2.Orientation(PlayerId, aim.X, aim.Y, locked: false));
        }
        _shieldFacing = aim;
        sent.Add(InstanceMovementPoe2.Orientation(PlayerId, aim.X, aim.Y, locked: true));
        return sent;
    }

    // The client's speed factor falls at once and comes back at the record's rate after the action (1.6 a second: 0.31 s).
    private void ShieldWalk(double now)
    {
        if (!Poe2Build.Is101) return;
        if (ShieldRaisedLocked(now) && OffHandGem is { } gem)
        {
            var own = SkillCooldownPoe2.SkillStats(gem, RaiseShieldLevel);
            _shieldSlow = Math.Clamp(-own.GetValueOrDefault(ShieldWalkPenaltyStat) / 100.0, 0, 0.99);
            _shieldRecovery = own.GetValueOrDefault(ShieldWalkRecoveryStat) / 100.0;
            _shieldDownAt = null;
            Walk.SetSlowdown(_shieldSlow, now);
            return;
        }
        if (_shieldSlow == 0) return;
        double down = _shieldDownAt ??= now;
        double left = _shieldRecovery > 0 ? Math.Max(0, _shieldSlow - _shieldRecovery * (now - down)) : 0;
        if (left == 0) _shieldSlow = 0;
        Walk.SetSlowdown(left, now);
    }

    // Where the shield points, from the player's cell: at the monster the cursor is on, else where the button's last aim
    // was. After the button is let go the shield stays as it was.
    private (int X, int Y) ShieldAim(SkillCastPoe2 up, double now)
    {
        if (_held is not { } held || held.SkillId != up.SkillId) return _shieldFacing ?? up.Aim;
        if (held.Target is not uint target || MonsterIndex(target) is not int monster) return held.Aim;
        var from = Walk.Cell(now);
        var at = MonsterCell(monster, now);
        return at == from ? _shieldFacing ?? held.Aim : (at.X - from.X, at.Y - from.Y);
    }

    private IEnumerable<byte[]> HoldShield(SkillCastPoe2 cast)
    {
        // Held on: the client's animation goes on by itself. After a stun took it down the hold raises it again.
        if (cast.Repeat && _shieldUp is not null && _clientActionSkill == cast.SkillId) return [];
        _shieldUp = cast;
        var aim = cast.AimCell;
        return [InstanceSkillsPoe2.ActionStarted(PlayerId, cast.From.X, cast.From.Y, aim.X, aim.Y, cast.SkillId,
            cast.Monster is null ? GroundFlags(cast.Flags) : cast.Flags, cast.Monster is null ? null : cast.Target)];
    }

    // A tap plays the minimum channel time. Another action that has replaced it needs no end.
    private IEnumerable<byte[]> LowerShield(SkillCastPoe2 cast)
    {
        if (_shieldUp is not { } up || up.SkillId != cast.SkillId) return [];
        double end = up.Start + RaiseShieldMinimumSeconds;
        if (cast.Now < end)
        {
            Schedule(end, _ => ReferenceEquals(_shieldUp, up) ? EndShield(up) : [], cancellable: true);
            return [];
        }
        return EndShield(up);
    }

    private IReadOnlyList<byte[]> EndShield(SkillCastPoe2 up)
    {
        _shieldUp = null;
        return _clientActionSkill == up.SkillId ? [InstanceSkillsPoe2.FinishChannel(PlayerId)] : [];
    }

    /// <summary>Whether the player holds the shield up at <paramref name="now"/>.</summary>
    public bool ShieldRaised(double now) { lock (_lock) return ShieldRaisedLocked(now); }

    private bool ShieldRaisedLocked(double now) =>
        _playerLife > 0 && _shieldUp is { } up && _clientActionSkill == up.SkillId && OffHandGem is not null
        && (_held?.SkillId == up.SkillId || now < up.Start + RaiseShieldMinimumSeconds);

    // Whether a monster's hit meets the raised shield: the monster stands on the side the player faces.
    private bool ShieldStops(int monster, double now)
    {
        if (!ShieldRaisedLocked(now) || _shieldUp is not { } up) return false;
        var aim = ShieldAim(up, now);
        var from = Walk.Cell(now);
        var at = MonsterCell(monster, now);
        return (long)aim.X * (at.X - from.X) + (long)aim.Y * (at.Y - from.Y) >= 0;
    }
}
