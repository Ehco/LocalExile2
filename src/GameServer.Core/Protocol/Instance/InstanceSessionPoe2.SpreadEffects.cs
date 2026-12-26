using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // A shared visited set follows each original ignite through all branches. Contact
    // time belongs to one pair of victims and resets on leaving that source's radius.
    private sealed class FireFront(int radius, HashSet<int> visited, double duration)
    {
        public readonly int Radius = radius;
        public readonly HashSet<int> Visited = visited;
        public readonly double Duration = duration;
        public readonly Dictionary<int, double> Entered = [];
    }

    private IEnumerable<byte[]> SpreadIgnite(SpellDot source, FireFront front, double now)
    {
        if (source.Wildfire != front || source.Until <= now || !MonsterAliveInWorld(source.Monster)
            || !_spellDots.Contains(source)) yield break;
        var close = NearbyAilmentTargets(source.Monster, front.Radius, now).ToHashSet();
        foreach (int i in front.Entered.Keys.ToArray())
            if (!close.Contains(i)) front.Entered.Remove(i);
        foreach (int i in close)
        {
            if (front.Visited.Contains(i) || front.Entered.TryAdd(i, now) || now - front.Entered[i] < .5 - 1e-8) continue;
            front.Visited.Add(i);
            bool outer = _dotsMitigated;
            _dotsMitigated = source.Mitigated;
            try
            {
                foreach (var msg in SpellAddDot(i, "ignite", Poe2DamageType.Fire, source.PerSecond, now + front.Duration,
                    now, "ignited", fieryDeathChance: source.FieryDeathChance, spreadRadius: front.Radius, visited: front.Visited))
                    yield return msg;
            }
            finally { _dotsMitigated = outer; }
        }
        if (now + DotTickSeconds < source.Until) Schedule(now + DotTickSeconds, t => SpreadIgnite(source, front, t));
    }

    private int WeaponBurst(AttackPoe2 hand, int scale)
    {
        int lo = Math.Max(0, hand.MinimumDamage), hi = Math.Max(lo, hand.MaximumDamage);
        return WholeHit((lo == hi ? lo : _random.Next(lo, hi + 1)) * (scale / 10000d));
    }

    private void ArmourBurst(int i, SkillModifiers m, bool consume, double now)
    {
        string id = consume ? "TriggeredArmourImplosionPlayer" : "TriggeredArmourExplosionPlayer";
        if (m.SecondaryWeapon is not { } hand || !_gemTable.Triggers.TryGetValue((id, m.SecondaryLevel), out var row)) return;
        int amount = WeaponBurst(hand, row.Scale);
        if (amount <= 0) return;
        if (consume)
        {
            _brokenArmour.Remove(i);
            _breakImmune[i] = now + 1;
        }
        var centre = MonsterCell(i, now);
        Schedule(now, t => ArmourWave(centre, amount, consume, t));
    }

    private IEnumerable<byte[]> ArmourWave((int X, int Y) at, int amount, bool physical, double now)
    {
        foreach (int i in MonstersInRadius(at, AreaCells(physical ? 12 : 16), now))
        {
            if (!ShotLineClear(at, MonsterCell(i, now))) continue;
            bool extra = physical && (_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity) == MonsterRarity.Unique;
            foreach (var msg in Secondary(i, extra ? WholeHit(amount * 1.5) : amount,
                physical ? DamageType.Physical : DamageType.Fire, now)) yield return msg;
        }
    }

    internal bool Drenched(int i, double now) =>
        _spellAilments.TryGetValue(i, out var state) && state.WetUntil > now;

    private IEnumerable<byte[]> Drench(int i, double seconds, uint skill, double now)
    {
        if (seconds <= 0 || !MonsterAlive(i)) return [];
        var a = SpellAilmentOf(i);
        if (a.WetUntil >= now + seconds) return [];
        bool refresh = a.WetUntil > now;
        a.WetUntil = now + seconds;
        // Thunderstorm refreshes this state every pulse, even on targets outside the bolt.
        // Avoid allocating another visual when the previous one is still running.
        if (refresh && a.WetVisualUntil > now + .5) return [];
        a.WetVisualUntil = a.WetUntil;
        return ApplyBuff(MonsterId(i), "wet", seconds, now, skill, values: [50, 25]);
    }

    private readonly SkillCooldownsPoe2 _currentUses = new();

    // 557 and 558 share six charges. The origin cannot be struck by the child
    // projectile. First collision plus six chains, with no dry targets or backtracking.
    private void TriggerCurrent(int source, SkillModifiers m, bool attack, double now)
    {
        string id = attack ? "TriggeredDeadlyCurrentAttackPlayer" : "TriggeredDeadlyCurrentPlayer";
        if ((attack && m.SecondaryWeapon is null) || !_gemTable.Triggers.TryGetValue((id, m.SecondaryLevel), out var range)) return;
        var from = MonsterCell(source, now);
        var visited = new HashSet<int> { source };
        if (SpellNearest(from, AreaCells(60), visited, now, visibleOnly: true, wetOnly: true) is not int first
            || !_currentUses.TrySpend(1, new(200, 6, 0), now)) return;
        Schedule(now, t => CurrentChain(first, visited, m, attack, range, t));
    }

    private IEnumerable<byte[]> CurrentChain(int next, HashSet<int> visited, SkillModifiers m, bool attack,
        Poe2Gems.TriggerDamage range, double now)
    {
        for (int n = 0; n <= 6; n++)
        {
            if (!MonsterAliveInWorld(next) || !Drenched(next, now) || !visited.Add(next)) yield break;
            var from = MonsterCell(next, now);
            int damage = attack ? WeaponBurst(m.SecondaryWeapon!, range.Scale) : _random.Next(range.Min, range.Max + 1);
            foreach (var msg in Secondary(next, damage, DamageType.Lightning, now)) yield return msg;
            if (n == 6 || SpellNearest(from, AreaCells(60), visited, now, visibleOnly: true, wetOnly: true) is not int other) break;
            next = other;
        }
    }
}
