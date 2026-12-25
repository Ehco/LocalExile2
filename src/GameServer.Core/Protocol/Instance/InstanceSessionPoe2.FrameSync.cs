namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The player's own timed work at its time, not at the next 33 ms tick (Agents/docs/poe2-hit-latency.md).
///
/// The session's timed work (a cast's release, a projectile's hits, a melee hit, a held skill's next action, a use that
/// waited for the action in progress) ran in <see cref="Tick"/>, which the Gateway called on a 33 ms beat: live
/// 2026-12-01 (logs/combat-20261201-141935, the recorder's due time against its host clock) releases, spell impacts and
/// hits ran a median 16–17 ms after their time (up to 33 ms, 61 ms with a late beat), while the client played the cast's
/// contact on its own clock. <see cref="PlayerDueAt"/> tells the Gateway when the player's next piece of work is due and
/// <see cref="DueTick"/> runs only that work then (with <see cref="Poe2FrameClock.Flush"/> its messages are read at once).
/// The monsters' work stays on the beat: their hits are timed against the frames the beat makes (the queued hit's two
/// frames, the deferred damage's one, InstanceSessionPoe2.AnimationClock.cs and .Monsters.cs).
///
/// What counts as the player's: what the use's handling and the player's ticks schedule (<see cref="_playerWork"/>), and
/// the scheduled entries those run schedule in turn; the pending melee and bolt hits, ground bolts, skill hits, area hits
/// and attack projectiles not released yet; the held skill's next action at the end of the last one; the waiting use at
/// the moments the client's queue rule can change its answer (.ActionQueue.cs). An attack projectile in flight is still
/// stepped on the beat (its touch time is not worked out ahead).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether the Gateway ends frames as long as the time they cover, and ends one at once around the answers
    /// to the client's messages and around the player's due work (<see cref="Poe2FrameClock"/>; env
    /// <c>Game_POE2_PRECISE_FRAMES</c>, on unless "0", which brings back the fixed 33 ms beat).</summary>
    public static bool PreciseFramesDefault { get; } = Environment.GetEnvironmentVariable("Game_POE2_PRECISE_FRAMES") != "0";

    /// <summary>Whether the Gateway wakes for the player's due work (<see cref="PlayerDueAt"/>, <see cref="DueTick"/>;
    /// env <c>Game_POE2_PLAYER_DUE</c>, on unless "0": the work then waits for the beat's tick, as before). Needs
    /// <see cref="PreciseFramesDefault"/>.</summary>
    public static bool PlayerDueDefault { get; } = Environment.GetEnvironmentVariable("Game_POE2_PLAYER_DUE") != "0";

    // Set while the player's own work runs: what it schedules is the player's (Scheduled.Player).
    private bool _playerWork;

    // The work run as the player's, its messages taken at once (the flag must not outlive the call).
    private List<byte[]> AsPlayer(Func<IEnumerable<byte[]>> work)
    {
        bool outer = _playerWork;
        _playerWork = true;
        try { return [.. work()]; }
        finally { _playerWork = outer; }
    }

    /// <summary>The earliest time, on the caller's clock, at which the player's own timed work is due (it may be at or before
    /// <paramref name="now"/>: due already), null when none is pending, the player is not in the world or the game is paused.</summary>
    public double? PlayerDueAt(double now)
    {
        lock (_lock)
        {
            if (!InWorld || LeavingTo is not null || _pausedAt is not null) return null;
            now = GameTime(now);
            double due = double.PositiveInfinity;
            void Take(double t) { if (t < due) due = t; }
            foreach (var s in _scheduled) if (s.Player) Take(s.At);
            if (_attack is { } a) Take(a.Hit);
            foreach (var f in _flying) Take(f.Hit);
            foreach (var b in _groundBolts) Take(b.Release);
            foreach (var h in _skillHits) Take(h.At);
            foreach (var h in _areaHits) Take(h.At);
            if (_slamTravel is { } slam) Take(slam.Landed ? slam.End : slam.Contact);
            foreach (var p in _skillProjectiles) if (p.Release > now) Take(p.Release);
            // The held skill's next action at the end of the last (HeldTick); a stun or a roll holding it ends on the beat.
            if (_held is not null && _attackFreeAt > now) Take(_attackFreeAt);
            if (QueueDueAt(now) is double queued) Take(queued);
            return double.IsFinite(due) ? due + _pausedSeconds : null;
        }
    }

    // The next moment after now at which the waiting use's answer can change (ReadyTime's candidates) or it expires.
    private double? QueueDueAt(double now)
    {
        if (_queuedUse is not { } q) return null;
        var times = new List<double> { q.Expires };
        if (_playerAction is { } a)
        {
            times.Add(a.Start + ActionStartLockout);
            times.Add(a.End);
            if (ActionLocks(a) is { } locks) times.AddRange(locks.Select(w => a.Start + w.To + 1e-6));
        }
        double next = times.Where(t => t > now).DefaultIfEmpty(double.PositiveInfinity).Min();
        return double.IsFinite(next) ? next : null;
    }

    // The queued action must see the same landing cell on precise and regular ticks.
    private List<byte[]> LandAndRunQueue(double now)
    {
        var landing = SlamTravelTick(now);
        var sent = AsPlayer(() => QueueTick(now));
        if (landing is not null) sent.Insert(0, landing);
        return sent;
    }

    /// <summary>The player's own timed work due by <paramref name="now"/> (<see cref="PlayerDueAt"/>): the waiting use,
    /// the held skill's next action, the melee and bolt hits, the player's scheduled entries (a release, a projectile's
    /// hits), the area and skill hits. Its messages are what <see cref="Tick"/> would have sent for that work. Empty
    /// otherwise and after the player has left.</summary>
    public IReadOnlyList<byte[]> DueTick(double now)
    {
        lock (_lock)
        {
            now = GameTime(now);
            observationTime = now;
            if (!InWorld || LeavingTo is not null) return [];
            RollTick(now);
            ApproachTick(now);
            var sent = LandAndRunQueue(now);
            sent.AddRange(AsPlayer(() => HeldTick(now)));
            sent.AddRange(AsPlayer(() => AttackTick(now)));
            sent.AddRange(ScheduledTick(now, playerOnly: true));
            sent.AddRange(AsPlayer(() => AreaHitTick(now)));
            sent.AddRange(AsPlayer(() => SkillAttackTick(now)));
            NotePlayerActions(sent, now);
            ShieldUpkeep(sent, now);
            if (measure is not null) MeasurePackets(sent, now);
            return sent;
        }
    }
}
