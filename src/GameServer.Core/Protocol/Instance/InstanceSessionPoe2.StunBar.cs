using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The enemy stun bar and its freeze and electrocute build-ups (PORTING-POE2.md, wave 92; the wire is
/// <see cref="HitBuildupPoe2"/>'s). With <see cref="StunBar"/> (env Game_POE2_STUN_BAR=1):
/// <list type="bullet">
/// <item>every hit of the player and its minions on a monster carries its heavy stun, freeze and electrocute build-up in
/// the action hit's (0x1cd) four bytes, as shares of the monster's base poise threshold; the client fills and decays its
/// bars itself;</item>
/// <item>the server keeps the same bars: the threshold is the client's, DefaultMonsterStats PoiseThreshold at the
/// monster's level × MonsterVarieties.PoiseThreshold % (monster-hit-types.json; without it the maximum life, wave 82), and
/// each bar gains the hit's share × its GameConstants DamageScale (heavy stun 0.58, freeze 2.1, electrocute 1.7);</item>
/// <item>cold spell damage builds freeze (× active_skill_hit_damage_freeze_multiplier_+%_final), a full bar freezes for
/// FreezeDuration (4 s); lightning spell damage of a skill that can electrocute (base_lightning_damage_can_electrocute,
/// or active_skill_electrocutes_as_though_dealt_damage_+%_final) builds electrocute; a full bar electrocutes for
/// ElectrocuteDuration (5 s): the monster is held as by a heavy stun, with is_electrocuted 1 (and the ElectrocuteForward
/// animation with Game_POE2_STUN).</item>
/// </list>
/// Off, everything is as in waves 62 and 82 and the four bytes stay 0.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether hits carry their build-up to the client and the bars follow the client's numbers (env
    /// Game_POE2_STUN_BAR=1); the default of each session's <see cref="StunBar"/>.</summary>
    public static bool StunBarDefault { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_STUN_BAR") == "1";

    /// <summary>This session's switch (<see cref="StunBarDefault"/>).</summary>
    public bool StunBar { get; set; } = StunBarDefault;

    /// <summary>The monsters' hit types and thresholds (data/poe2/monster-hit-types.json by default).</summary>
    public Poe2HitTypes HitTypes { get; set; } = Poe2HitTypes.Shared;

    /// <summary>Animation.datc64 row ElectrocuteForward (1.0.0, build 27347227).</summary>
    public static ushort ElectrocuteAnimation => Poe2Build.Is101 ? (ushort)285 : Poe2Build.Is100 ? (ushort)284 : (ushort)262;

    /// <summary>Client stat key is_electrocuted (Stats row 18052 + 1).</summary>
    public static uint IsElectrocutedKey => Poe2Build.Is100 ? Poe2Build.Stat(0x4553u) : 0x4685u;

    /// <summary>One build-up bar (freeze, electrocute) that decays as the client's: from <see
    /// cref="StunPoe2.DecayDelaySeconds"/> after the last hit, <see cref="StunPoe2.DecaySharePerSecond"/> of the threshold a
    /// second.</summary>
    public sealed class Bar
    {
        public double Value, LastHit = double.NegativeInfinity;
        private double _decayedTo = double.NegativeInfinity;

        public void Decay(double threshold, double now)
        {
            double from = LastHit + StunPoe2.DecayDelaySeconds;
            if (Value <= 0 || now <= from) return;
            double since = now - Math.Max(from, _decayedTo);
            if (since > 0) Value = Math.Max(0, Value - threshold * StunPoe2.DecaySharePerSecond * since);
            _decayedTo = now;
        }

        /// <summary>Adds a gain; true (and the bar empty again) when it reaches the threshold.</summary>
        public bool Add(double gain, double threshold, double now)
        {
            Decay(threshold, now);
            LastHit = now;
            Value += gain;
            if (Value < threshold) return false;
            Value = 0;
            return true;
        }
    }

    private readonly Dictionary<int, Bar> _freezeBars = [], _electrocuteBars = [];
    private readonly Dictionary<int, double> _electrocutedUntil = [];
    // The action hit sent for a monster this frame: its build-up bytes are filled in once the damage is known.
    private readonly Dictionary<int, (byte[] Hit, double At)> _trackedHits = [];

    /// <summary>The i-th monster's freeze and electrocute build-up as shares of its threshold (tests).</summary>
    public (double Freeze, double Electrocute) MonsterBars(int i)
    {
        lock (_lock)
            return (_freezeBars.TryGetValue(i, out var f) ? f.Value / MonsterBarThreshold(i) : 0,
                _electrocuteBars.TryGetValue(i, out var e) ? e.Value / MonsterBarThreshold(i) : 0);
    }

    /// <summary>Whether the i-th monster is electrocuted at <paramref name="now"/>.</summary>
    public bool MonsterElectrocuted(int i, double now) { lock (_lock) return _electrocutedUntil.TryGetValue(i, out var u) && now < u; }

    // The base poise threshold the client gives the monster (1423c65e0: DefaultMonsterStats PoiseThreshold at its level,
    // the variety's relative %), or its maximum life without the data.
    private double MonsterBarThreshold(int i)
    {
        var m = _monsters[i];
        int level = HitTypes.PoiseThreshold(m.Level);
        if (level <= 0) return Math.Max(1, (int)m.Object.Life);
        int percent = HitTypes.Of(m.VarietyId)?.PoisePercent ?? 100;
        return Math.Max(1, level * percent / 100.0);
    }

    // Keeps the action hit on the i-th monster so this frame's build-up can be written into it.
    private byte[] TrackHit(byte[] hit, int monster, double now)
    {
        if (StunBar) _trackedHits[monster] = (hit, now);
        return hit;
    }

    // Adds a share to one of the bytes of this frame's action hit on the i-th monster (none sent: nothing).
    private void StampBuildup(int monster, int bar, double share, double now)
    {
        if (!StunBar || !_trackedHits.TryGetValue(monster, out var t) || t.At != now) return;
        HitBuildupPoe2.Add(t.Hit, bar, share);
    }

    // A spell hit's cold and lightning on the i-th monster (with the bar): freeze and electrocute build-up, their bytes,
    // and a full bar's freeze or electrocution.
    private IEnumerable<byte[]> BarColdLightning(int i, int cold, int lightning, double freezeMore, bool canElectrocute,
        double electrocuteMore, uint skillId, double now, SkillModifiers mods)
    {
        if (i >= _monsters.Count || _monsterLife[i] <= 0) yield break;
        double threshold = MonsterBarThreshold(i);
        if (cold > 0 && now >= SpellAilmentOf(i).FrozenUntil)
        {
            double share = cold * Math.Max(0, freezeMore) / threshold;
            StampBuildup(i, HitBuildupPoe2.Freeze, share, now);
            var bar = _freezeBars.TryGetValue(i, out var f) ? f : _freezeBars[i] = new Bar();
            if (bar.Add(share * threshold * Poe2AilmentConstants.FreezeDamageScale, threshold, now))
            {
                SpellFreeze(i, now + Poe2AilmentConstants.FreezeSeconds);
                foreach (var m in ApplyBuff(MonsterId(i), "frozen", Poe2AilmentConstants.FreezeSeconds, now, skillId)) yield return m;
            }
        }
        if (lightning > 0 && canElectrocute && !MonsterElectrocuted(i, now))
        {
            double share = lightning * Math.Max(0, electrocuteMore) / threshold;
            StampBuildup(i, HitBuildupPoe2.Electrocute, share, now);
            var bar = _electrocuteBars.TryGetValue(i, out var e) ? e : _electrocuteBars[i] = new Bar();
            if (bar.Add(share * threshold * Poe2AilmentConstants.ElectrocuteDamageScale, threshold, now))
                foreach (var m in Electrocute(i, now, mods)) yield return m;
        }
    }

    private readonly Dictionary<int, (double Start, int PerSecond)> _jolts = [];

    private double JoltFactor(int i, double now)
    {
        if (!_jolts.TryGetValue(i, out var j) || now >= _electrocutedUntil.GetValueOrDefault(i)) return 1;
        return 1 + Math.Floor(Math.Max(0, now - j.Start)) * j.PerSecond / 100d;
    }

    // Control and animation use the same supported duration. A new window starts with zero Jolts.
    private IEnumerable<byte[]> Electrocute(int i, double now, SkillModifiers mods)
    {
        double duration = Poe2AilmentConstants.ElectrocuteSeconds * mods.AilmentDurationOf(AilmentPoe2.Electrocute);
        if (duration <= 0) yield break;
        double until = now + duration;
        if (mods.JoltsPerSecond > 0 && mods.LightningTakenPerJolt > 0)
            _jolts[i] = (now, mods.JoltsPerSecond * mods.LightningTakenPerJolt);
        else _jolts.Remove(i);
        bool shown = _electrocutedUntil.ContainsKey(i);
        _electrocutedUntil[i] = until;
        if (mods.GroundingRod && mods.SecondaryWeapon is { } weapon
            && _gemTable.Triggers.TryGetValue(("TriggeredLightningBurstPlayer", mods.SecondaryLevel), out var burst))
            _rods[i] = (weapon, burst.Scale);
        else _rods.Remove(i);
        if (mods.Thunder) _thunder.Add(i);
        else _thunder.Remove(i);
        if (i < _monsterStates.Length)
        {
            var s = _monsterStates[i];
            s.Hit = null;
            s.FreeAt = Math.Max(s.FreeAt, until);
            s.NextDecision = Math.Max(s.NextDecision, until);
            if (s.Walk.Stop(now) is { } stop) yield return SendWalk(MonsterId(i), s.Walk, stop, now);
        }
        if (StunMessages)
            yield return StunPoe2.ActorAnimation(MonsterId(i), (float)duration, ElectrocuteAnimation);
        if (!shown) yield return InstanceCombatPoe2.StatsUpdate(MonsterId(i), [(IsElectrocutedKey, 1)]);
    }

    // Electrocutions that ended: is_electrocuted back to 0 (called from StunTick).
    private IEnumerable<byte[]> StunBarTick(double now)
    {
        if (_electrocutedUntil.Count == 0) yield break;
        foreach (var (i, until) in _electrocutedUntil.ToList())
        {
            if (now < until) continue;
            _electrocutedUntil.Remove(i);
            _jolts.Remove(i);
            _thunder.Remove(i);
            _rods.Remove(i);
            if (i < _monsters.Count) yield return InstanceCombatPoe2.StatsUpdate(MonsterId(i), [(IsElectrocutedKey, 0)]);
        }
    }

    // A hit's build-up stats: freeze multiplier, and whether (and how much) its lightning electrocutes.
    private static (double FreezeMore, bool CanElectrocute, double ElectrocuteMore) BarStats(Func<string, int> stat, Func<string, bool> flag)
    {
        int electrocutes = stat("active_skill_electrocutes_as_though_dealt_damage_+%_final");
        bool can = flag("base_lightning_damage_can_electrocute") || electrocutes != 0
            || flag("always_electrocute");
        return (1 + stat("active_skill_hit_damage_freeze_multiplier_+%_final") / 100.0, can, 1 + electrocutes / 100.0);
    }
}
