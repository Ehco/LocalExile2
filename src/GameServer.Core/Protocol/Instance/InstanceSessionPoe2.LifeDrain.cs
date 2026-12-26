namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The monsters' life bars under damage over time (Contagion, ignite, poison, bleeding, the grounds): the client drains them
/// itself, every frame, at a rate the server gives it.
///
/// The client's Life component (1.0.1: tick 0x1421f6f00, the life pool's frame 0x1421f85a0) takes the object's stat
/// <c>life_lost_per_minute_nonlethal</c> x frame / 60 off the life, whose fraction it keeps apart (pool +0x30, a float), and
/// stops at 1 (0x1421f7c2a): a death stays the server's to tell. It stands still during a pause (InstanceSessionPoe2.Pause.cs).
/// The server's own damage is whole points every <see cref="DotTickSeconds"/> (SpellDotTick). It is not told to the client while
/// the bar there is where the server has it (<see cref="MonsterLifeUpdates"/>): an update meets the client's drain a little early
/// or late, and at many points a second puts the bar back up. What is told: a hit, a death, the drain's end, and a bar that has
/// come apart.
/// Message volume: one 0x1d3 per monster and change of its rate, one 0x1cf at its end.
///
/// The steps that are left are the client's own: its bars draw whole points (life / maximum, 0x1421f9890, with no easing), each 5%
/// of a monster of 20. The official game's bars step so in low-level areas too.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Stats key life_lost_per_minute_nonlethal; 0 (nothing is sent) before 1.0, where it is not known.</summary>
    public static uint LifeLostPerMinuteNonlethal => Poe2Build.Is100 ? Poe2Build.Stat(0x4d7du) : 0;

    // 0x1cf's reason byte: damage over time (a hit is 0).
    private const byte DegenerationReason = 1;

    // The rates the client has, per minute, by monster; none is 0. Null until the first.
    private Dictionary<int, int>? _lifeDrains;
    private double? _lifeDrainAt;       // when LifeDrainTick runs next

    /// <summary>What the i-th monster's life falls by on the client, per minute (tests).</summary>
    public int MonsterLifeDrain(int i) { lock (_lock) return _lifeDrains?.GetValueOrDefault(i) ?? 0; }

    // The rates are looked at at `at`, after what is scheduled for then already: once for all the debuffs that come, go or
    // are renewed (a ground's) at one time.
    private void WakeLifeDrain(double at)
    {
        if (LifeLostPerMinuteNonlethal == 0 || _lifeDrainAt <= at) return;
        _lifeDrainAt = at;
        Schedule(at, LifeDrainTick);
    }

    private IEnumerable<byte[]> LifeDrainTick(double now)
    {
        _lifeDrainAt = null;
        var drains = _lifeDrains ??= [];
        var bars = _lifeShown ??= [];
        double at = Math.Max(observationTime, now);
        var sent = new List<byte[]>();
        foreach (int i in _spellDots.Select(d => d.Monster).Concat(drains.Keys).Distinct().ToList())
        {
            int rate = LifeDrain(i, now), before = drains.GetValueOrDefault(i);
            if (rate == before) continue;
            // The first: the client has the life as it was created or last told.
            if (before == 0 && !bars.ContainsKey(i)) bars[i] = (_monsterLife[i], at);
            double? shown = LifeShown(i, at);
            if (rate == 0) drains.Remove(i); else drains[i] = rate;
            sent.Add(InstanceCombatPoe2.StatsUpdate(MonsterId(i), [(LifeLostPerMinuteNonlethal, rate)]));
            if (!MonsterAlive(i)) { bars.Remove(i); continue; }
            double life = LifeAt(i, at);
            if (shown is not { } bar || LifeApart(bar, life)) sent.Add(LifeTold(i, life, at, DegenerationReason));
            // The end: whatever the client's frames made of it. Less than a point too far down stays, and does not jump up.
            else if (rate == 0) sent.Add(LifeTold(i, Math.Min(bar, life), at, DegenerationReason));
            else bars[i] = (bar, at);
        }
        // One that ends before the next tick of the damage: the bar stops with it, in the frame before.
        double end = _spellDots.Where(d => d.Until < now + DotTickSeconds + DrainFrame && !DrainOver(d, at) && !IsGroundDot(d))
            .Select(d => d.Until).DefaultIfEmpty(double.NaN).Min();
        if (!double.IsNaN(end)) WakeLifeDrain(end - DrainFrame);
        WakeDotDeath(at);
        return sent;
    }

    // The client's bar stands at its last point until it is told of the death, up to a tick of the damage after the life has
    // run out: the death is dealt when it has (live 2026-12-26: "small delay between death and bar reaching 0").
    private double? _dotDeathAt;

    private void WakeDotDeath(double at)
    {
        double next = double.PositiveInfinity;
        foreach (int i in _spellDots.Select(d => d.Monster).Distinct())
        {
            int rate = LifeDrain(i, at);
            if (rate <= 0) continue;
            next = Math.Min(next, at + Math.Max(0, _monsterLife[i] - DotDue(i, at)) * 60 / rate + 0.001);     // the rate is rounded
        }
        // A later one is met by the tick of the damage, which comes back here.
        if (next >= at + DotTickSeconds || _dotDeathAt <= next) return;
        _dotDeathAt = next;
        Schedule(next, DotDeathTick);
    }

    // Kills what the damage over time dealt by now has no life left for; everything else waits for SpellDotTick.
    private IEnumerable<byte[]> DotDeathTick(double now)
    {
        _dotDeathAt = null;
        double at = Math.Max(observationTime, now);
        var sent = new List<byte[]>();
        foreach (int i in _spellDots.Select(d => d.Monster).Distinct().ToList())
        {
            if (!MonsterAlive(i) || DotHeldOff(i, at) || DotDue(i, at) < _monsterLife[i] - 1e-6) continue;
            _dotRests?.Remove(i);
            foreach (var d in _spellDots.Where(d => d.Monster == i)) (d.Due, d.Since) = (0, Math.Max(d.Since, Math.Min(at, d.Until)));
            using var dealt = measure?.Enter(measure.Emit("dot_application", at, null, MonsterId(i), new { amount = _monsterLife[i] }));
            _dotDamage = true;
            try { sent.AddRange(DamageMonster(i, _monsterLife[i], at, mitigated: true)); }
            finally { _dotDamage = false; }
        }
        if (sent.Count > 0) WakeLifeDrain(at);
        WakeDotDeath(at);
        return sent;
    }

    private int LifeDrain(int i, double now)
    {
        if (!MonsterAlive(i) || DotHeldOff(i, now)) return 0;
        double at = Math.Max(observationTime, now);
        double perSecond = _spellDots.Where(d => d.Monster == i && !DrainOver(d, IsGroundDot(d) ? now : at)).Sum(d => DotRate(d, now));
        return (int)Math.Min(1e9, Math.Round(perSecond * DotFactor(i, now) * 60));
    }

    // The server's frame: a rate that ends between two is taken back at the first, with what it had left to do (LifeAt).
    private static double DrainFrame => FrameMs / 1000.0;

    // A ground's is renewed until it is left.
    private static bool IsGroundDot(SpellDot d) => d.Key.StartsWith(GroundDotKey, StringComparison.Ordinal);

    private static bool DrainOver(SpellDot d, double at) => d.Until <= (IsGroundDot(d) ? at : at + DrainFrame + 1e-9);

    // A debuff's damage per second after the monster's defences (as SpellDotTick deals it), and what DamageMonster makes of it.
    private double DotRate(SpellDot d, double now) => d.PerSecond * (d.Mitigated ? 1 : DotTaken(d.Monster, d.Type, now));

    private double DotFactor(int i, double now) => MonsterShockFactor(i, now)
        * (MonsterEffectiveness(i) is int toughness and not 0 ? World.Poe2MonsterEffectiveness.DamageTaken(toughness) : 1);

    // Takes no damage for now: BossAdjustDamage's cases.
    private bool DotHeldOff(int i, double now) => _daemons.Contains(i) || BossUntargetable(i, now)
        || _bosses.TryGetValue(i, out var b) && !b.Dead && b.PendingPhase is int next && next < b.Script.Phases.Count && b.Script.Phases[next].HoldAtThreshold;

    // What the debuffs that ended left below a point, by monster: its next one deals it, so the damage over time adds up to its
    // rate x its duration. Null until the first.
    private Dictionary<int, double>? _dotRests;

    // SpellDotTick's: a debuff's damage due with what an ended one left; a sum of quarter seconds a hair off a whole point is it.
    private double WithDotRest(SpellDot d)
    {
        double due = d.Due + (_dotRests is not null && _dotRests.Remove(d.Monster, out double rest) ? rest : 0), whole = Math.Round(due);
        return Math.Abs(due - whole) < 1e-6 ? whole : due;
    }

    private void KeepDotRest(SpellDot d)
    {
        if (d.Due > 0) (_dotRests ??= [])[d.Monster] = _dotRests.GetValueOrDefault(d.Monster) + d.Due;
    }

    // What the client's bars hold, by monster: the life last told and when; its rate comes off since. Null until the first.
    private Dictionary<int, (double Life, double At)>? _lifeShown;

    private double? LifeShown(int i, double at) => _lifeShown is null || !_lifeShown.TryGetValue(i, out var bar) ? null
        : Math.Max(Math.Min(1, bar.Life), bar.Life - (_lifeDrains?.GetValueOrDefault(i) ?? 0) / 60.0 * Math.Max(0, at - bar.At));

    // The living monster's life with what its damage over time has done but not dealt yet; one that ends within the frame, all of it.
    private double LifeAt(int i, double at)
    {
        int life = _monsterLife[i];
        return DotHeldOff(i, at) ? life : Math.Max(1, life - DotDue(i, at));
    }

    // What the monster's damage over time has done by `at` and not dealt yet, in points of its life.
    private double DotDue(int i, double at)
    {
        double due = _dotRests?.GetValueOrDefault(i) ?? 0, factor = DotFactor(i, at);
        foreach (var d in _spellDots)
            if (d.Monster == i) due += d.Due + DotRate(d, at) * factor * Math.Max(0, (DrainOver(d, at) ? d.Until : Math.Min(at, d.Until)) - d.Since);
        return due;
    }

    // Half a point behind the server's, or a whole one ahead: a bar that goes back up is seen sooner than one a little low.
    private static bool LifeApart(double shown, double life) => shown - life >= 0.5 || life - shown >= 1;

    // The life in the client's whole points, and what is off the last as the negative fraction its own drain keeps (pool +0x30).
    // Never more than a point there: only the drain takes it over into the points the bar draws, and at a rate of 0 none runs.
    private byte[] LifeTold(int i, double life, double at, byte reason)
    {
        (_lifeShown ??= [])[i] = (life, at);
        double whole = Math.Ceiling(life - 1e-6);
        return InstanceCombatPoe2.LifeUpdate(MonsterId(i), (int)whole, InstanceCombatPoe2.LifePool, reason, whole > life ? (float)(life - whole) : 0);
    }

    // DamageMonster's life update; none for the damage over time the client's bar has taken off already.
    private IReadOnlyList<byte[]> MonsterLifeUpdates(int i, double now)
    {
        double at = Math.Max(observationTime, now);
        return _dotDamage && _monsterLife[i] > 0 && LifeLostPerMinuteNonlethal != 0 && LifeShown(i, at) is { } shown && !LifeApart(shown, LifeAt(i, at))
            ? [] : [MonsterLifeUpdate(i, now)];
    }

    private byte[] MonsterLifeUpdate(int i, double now)
    {
        double at = Math.Max(observationTime, now);
        if (_monsterLife[i] > 0)
        {
            if (!_dotDamage && _lifeDrains?.ContainsKey(i) == true) WakeDotDeath(at);     // a hit brings the death nearer
            return LifeTold(i, LifeAt(i, at), at, _dotDamage ? DegenerationReason : (byte)0);
        }
        _lifeShown?.Remove(i);
        return InstanceCombatPoe2.LifeUpdate(MonsterId(i), 0);
    }
}
