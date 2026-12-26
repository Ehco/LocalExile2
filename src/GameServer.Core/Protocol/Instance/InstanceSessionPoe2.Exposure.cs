using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // A resistance reduction, separate from curses and from hit-only penetration.
    // Retain a weaker effect only if it can outlive a stronger one.
    private readonly record struct Exposure(Poe2DamageType Type, int Points, double Until);
    private readonly Dictionary<int, List<Exposure>> _exposures = [];

    private void Expose(int i, Poe2DamageType type, SkillModifiers? mods, int ms, double now)
    {
        if (ms <= 0 || !MonsterAlive(i) || BossUntargetable(i, now)) return;
        int share = _monsters[i].Object.Rarity switch
        {
            MonsterRarity.Magic => 85, MonsterRarity.Rare => 70, MonsterRarity.Unique => 50, _ => 100
        };
        int points = (int)Math.Round(30.0 * (100 + (mods?.ExposureEffect ?? 0)) * share / 10000, MidpointRounding.AwayFromZero);
        if (points <= 0) return;
        double until = now + ms / 1000.0;
        if (!_exposures.TryGetValue(i, out var list)) _exposures[i] = list = [];
        for (int k = list.Count - 1; k >= 0; --k)
        {
            var prior = list[k];
            if (prior.Until <= now) { list.RemoveAt(k); continue; }
            if (prior.Type != type) continue;
            if (prior.Points >= points && prior.Until >= until) return;
            if (prior.Points <= points && prior.Until <= until) list.RemoveAt(k);
        }
        list.Add(new(type, points, until));
        measure?.Emit("exposure", now, PlayerId, MonsterId(i), new { type = type.ToString(), points, until });
    }

    private int ExposurePoints(int i, Poe2DamageType type, double now)
    {
        int value = 0;
        if (_exposures.TryGetValue(i, out var list))
            foreach (var e in list)
                if (e.Type == type && e.Until > now) value = Math.Max(value, e.Points);
        return value;
    }

    private bool Exposed(int i, Poe2SkillKinds.Element elements, double now)
    {
        if (_exposures.TryGetValue(i, out var list))
            foreach (var e in list)
                if (e.Until > now && ((int)elements & (1 << (int)e.Type)) != 0) return true;
        return false;
    }
}
