using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private void MakeFrozenVortex(int i, int overkill, double now)
    {
        _usedCorpses.Add(i);
        if (overkill <= 0) return;
        var centre = MonsterCell(i, now);
        Schedule(now, t => AddGround(new("ChilledGround", 0, centre, AreaCells(16), 3, false,
            Dot: [(Poe2DamageType.Cold, .3 * overkill)], Key: "frozen_vortex"), t));
    }

    private IEnumerable<byte[]> SpendPin(int i, Pin pin, SkillModifiers m, double now)
    {
        if (!_gemTable.Triggers.TryGetValue(("TriggeredBoneSpirePlayer", m.SecondaryLevel), out var row)) return [];
        int damage = _random.Next(row.Min, row.Max + 1);
        var centre = MonsterCell(i, now);
        Schedule(now, t => SecondaryArea(centre, 10, damage, DamageType.Physical, t));
        if (pin.Uses > 1)
        {
            _pins[i] = pin with { Uses = pin.Uses - 1 };
            return [];
        }
        _pins.Remove(i);
        return RemoveBuff(MonsterId(i), "pinned");
    }

    private void ConcussiveRunes(int i, SkillModifiers m, double now)
    {
        if (m.SecondaryWeapon is not { } weapon
            || !_gemTable.Triggers.TryGetValue(("ConcussiveRunesPlayer", m.SecondaryLevel), out var row)) return;
        var centre = MonsterCell(i, now);
        int damage = WeaponBurst(weapon, row.Scale);
        Schedule(now, t => SecondaryArea(centre, 20, damage, DamageType.Physical, t, stunScale: 0));
    }

    // Wind Blades store pre-defence physical damage. Refresh the due time
    // without enqueueing a second release for each hit.
    private sealed class WindDebuff
    {
        internal int Count;
        internal double Damage, Due;
        internal required SkillModifiers Source;
    }
    private readonly Dictionary<int, WindDebuff> _wind = [];
    private int _sharpened, _bladeGain;
    private double _bladesUntil;

    private void WindHit(int i, double physical, SkillModifiers m, double now)
    {
        if (physical <= 0 || m.WindStacks <= 0 || !MonsterAlive(i)) return;
        if (!_wind.TryGetValue(i, out var w))
        {
            _wind[i] = w = new() { Source = m };
            Schedule(now + 2, t => ReleaseWind(i, w, t));
        }
        int count = Math.Min(m.WindStacks, 10 - w.Count);
        if (count == 0) return;
        w.Count += count;
        w.Damage += count * .2 * physical;
        w.Due = now + 2;
        w.Source = m;
        if (Roll(m.WindChunkChance)) ScatterChunks(i, m, now);
    }

    private IEnumerable<byte[]> ReleaseWind(int i, WindDebuff w, double now)
    {
        if (_wind.GetValueOrDefault(i) != w || !MonsterAlive(i)) yield break;
        if (w.Due > now)
        {
            Schedule(w.Due, t => ReleaseWind(i, w, t));
            yield break;
        }
        _wind.Remove(i);
        foreach (var msg in Secondary(i, WholeHit(w.Damage), DamageType.Physical, now)) yield return msg;
        if (!MonsterAlive(i))
            foreach (var msg in Dismember(i, w.Source, now)) yield return msg;
    }

    private IEnumerable<byte[]> Dismember(int i, SkillModifiers m, double now)
    {
        // Only explicit slicing blows or the delayed wind hit may destroy a corpse.
        if (!_usedCorpses.Add(i)) yield break;
        if (m.BladeGain > 0 && m.BladeCap > 0 && m.BladeMs > 0)
        {
            _sharpened = Math.Min(m.BladeCap, now < _bladesUntil ? _sharpened + 1 : 1);
            _bladesUntil = now + m.BladeMs / 1000d;
            _bladeGain = _sharpened * m.BladeGain;
            foreach (var msg in ApplyBuff(PlayerId, "sharpened_blades", m.BladeMs / 1000d, now,
                stacks: _sharpened, values: [_bladeGain])) yield return msg;
        }
        if (m.SliceFrenzy > 0)
            foreach (var msg in SkillChargeGain(ChargeTypePoe2.Frenzy, m.SliceFrenzy, now, m.Stats)) yield return msg;
        if (Roll(m.ChunkChance)) ScatterChunks(i, m, now);
    }

    private void ScatterChunks(int i, SkillModifiers m, double now)
    {
        if (m.SecondaryWeapon is not { } weapon
            || !_gemTable.Triggers.TryGetValue(("TriggeredSupportDismemberPlayer", m.SecondaryLevel), out var row)) return;
        int count = 1 + (int)(_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity);
        var centre = MonsterCell(i, now);
        var targets = MonstersInRadius(centre, AreaCells(25), now)
            .Where(k => k != i && MonsterAliveInWorld(k) && ShotLineClear(centre, MonsterCell(k, now)))
            .Take(count).Select(k => MonsterCell(k, now)).ToList();
        for (int k = 0; k < count; k++)
        {
            // Model the landing and detonation, without a bouncing projectile.
            double angle = 2 * Math.PI * k / count;
            var at = k < targets.Count ? targets[k] : (centre.X + (int)Math.Round(AreaCells(15) * Math.Cos(angle)),
                centre.Y + (int)Math.Round(AreaCells(15) * Math.Sin(angle)));
            if (!ShotLineClear(centre, at)) continue;
            int damage = WeaponBurst(weapon, row.Scale);
            Schedule(now + 1.5, t => SecondaryArea(at, 15, damage, DamageType.Physical, t));
        }
    }
}
