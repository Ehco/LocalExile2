using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

// Strongest first. The cap applies per victim, not to the whole area.
internal sealed class ImpaleStacks
{
    private readonly List<double> _stored = [];
    internal int Count => _stored.Count;
    internal void Add(double magnitude, int count)
    {
        if (magnitude <= 0) return;
        for (int n = 0; n < Math.Min(20, count); n++)
        {
            if (_stored.Count == 20)
            {
                if (_stored[19] >= magnitude) break;
                _stored.RemoveAt(19);
            }
            int pos = 0;
            while (pos < _stored.Count && _stored[pos] >= magnitude) pos++;
            _stored.Insert(pos, magnitude);
        }
    }

    internal double Peek(int count)
    {
        double sum = 0;
        for (int n = 0; n < Math.Min(count, Count); n++) sum += _stored[n];
        return sum;
    }

    internal void Remove(int count) => _stored.RemoveRange(0, Math.Min(count, Count));
}

public sealed partial class InstanceSessionPoe2
{
    private readonly Dictionary<int, ImpaleStacks> _impales = [];
    private readonly Dictionary<int, List<double>> _wounds = [];

    // Observe after scaling and before armour. Do not spend anything on a rejected hit.
    private readonly record struct ImpaleHit(double Bonus, int Extract, double Store, int Apply, bool Poisoned);
    private ImpaleHit PlanImpale(int i, SkillModifiers? mods, double physical, double now)
    {
        if (mods is { ImpaleCount: > 0 })
            return physical > 0 ? new(0, 0, physical * .30, mods.ImpaleCount, false) : default;
        if (mods?.NoExtract == true || !_impales.TryGetValue(i, out var stacks)) return default;
        int count = Math.Min(stacks.Count, 1 + (mods?.ExtraExtract ?? 0));
        bool poisoned = _spellDots.Any(d => d.Monster == i && d.Until > now && d.Key.StartsWith(PoisonDotKey, StringComparison.Ordinal));
        return new(stacks.Peek(count), count, 0, 0, poisoned);
    }

    private void CommitImpale(int i, ImpaleHit plan, double now)
    {
        if (plan.Apply > 0 && MonsterAlive(i))
        {
            if (!_impales.TryGetValue(i, out var stacks)) _impales[i] = stacks = new();
            stacks.Add(plan.Store, plan.Apply);
        }
        if (plan.Extract == 0) return;
        if (_impales.TryGetValue(i, out var current))
        {
            current.Remove(plan.Extract);
            if (current.Count == 0) _impales.Remove(i);
        }
        if (!plan.Poisoned) return;
        var at = MonsterCell(i, now);
        Schedule(now, t => WoundBurst(at, plan, t));
    }

    internal int WoundsAt(int i, double now)
    {
        if (!_wounds.TryGetValue(i, out var ends)) return 0;
        ends.RemoveAll(t => t <= now);
        if (ends.Count == 0) _wounds.Remove(i);
        return ends.Count;
    }

    private IEnumerable<byte[]> WoundBurst((int X, int Y) at, ImpaleHit plan, double now)
    {
        foreach (int i in MonstersInRadius(at, AreaCells(15), now))
        {
            if (!MonsterAliveInWorld(i) || BossUntargetable(i, now) || !ShotLineClear(at, MonsterCell(i, now))) continue;
            int hp = _monsterLife[i];
            foreach (var msg in Secondary(i, WholeHit(plan.Bonus * .20), DamageType.Physical, now)) yield return msg;
            if (!MonsterAlive(i) || _monsterLife[i] >= hp) continue;
            WoundsAt(i, now);
            if (!_wounds.TryGetValue(i, out var ends)) _wounds[i] = ends = [];
            for (int n = 0; n < plan.Extract; n++)
            {
                if (ends.Count >= 20) ends.RemoveAt(0);
                ends.Add(now + 8);
            }
            foreach (var msg in ApplyBuff(MonsterId(i), "festering_wounds", 8, now, values: [ends.Count * 2])) yield return msg;
        }
    }

    // Integrate the overlap with the current poison tick. A late extraction cannot
    // retroactively amplify damage earned before the burst.
    private double WoundSeconds(SpellDot dot, double end)
    {
        if (_wounds.Count == 0 || !_wounds.TryGetValue(dot.Monster, out var expires)
            || !dot.Key.StartsWith(PoisonDotKey, StringComparison.Ordinal)) return 0;
        double extra = 0;
        foreach (double until in expires)
            extra += .02 * Math.Max(0, Math.Min(end, until) - Math.Max(dot.Since, until - 8));
        return extra;
    }
}
