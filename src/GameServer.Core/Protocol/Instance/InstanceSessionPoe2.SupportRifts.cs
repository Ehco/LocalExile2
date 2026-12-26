using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private readonly Dictionary<int, (AttackPoe2 Weapon, int Scale)> _rods = [];
    private readonly Dictionary<int, double> _staticSources = [], _riftHinder = [];
    private readonly List<((int X, int Y) Centre, double Until)> _rifts = [];
    private double _rodReady, _staticReady;

    private void StaticShocks(int i, SkillModifiers m, bool attack, double now)
    {
        string id = attack ? "TriggeredStaticShocksAttackPlayer" : "TriggeredStaticShocksPlayer";
        if (now < _staticReady || !MonsterAliveInWorld(i) ||
            !_gemTable.Triggers.TryGetValue((id, m.SecondaryLevel), out var damage)) return;
        foreach (var old in _staticSources.Where(s => s.Value <= now || !MonsterAliveInWorld(s.Key)).ToArray())
            _staticSources.Remove(old.Key);
        if ((_staticSources.Count >= 5 && !_staticSources.ContainsKey(i)) || !Rolled(m.StaticChance / 100d)) return;
        _staticReady = now + .4;
        double until = _staticSources[i] = now + 4;
        for (int n = 1; n <= 6; n++)
            Schedule(now + n * .65, t => Pulse(t));

        IEnumerable<byte[]> Pulse(double t)
        {
            if (_staticSources.GetValueOrDefault(i) != until || !MonsterAliveInWorld(i) || _playerLife <= 0) yield break;
            var at = MonsterCell(i, t);
            foreach (int other in MonstersInRadius(at, AreaCells(30), t)
                .Where(k => ShotLineClear(at, MonsterCell(k, t))).OrderBy(k => Distance(at, MonsterCell(k, t))).Take(6).ToArray())
                foreach (var msg in Secondary(other, Roll((damage.Min, damage.Max)), DamageType.Lightning, t)) yield return msg;
        }
    }

    private void LightningBurst(int i, double now)
    {
        if (now < _rodReady || !_rods.TryGetValue(i, out var rod) || !MonsterElectrocuted(i, now)) return;
        _rodReady = now + .3;
        var at = MonsterCell(i, now);
        Schedule(now, t => SecondaryArea(at, 20, WeaponBurst(rod.Weapon, rod.Scale), DamageType.Lightning, t));
    }

    private void ShockingRift(int i, SkillModifiers m, double now)
    {
        _rifts.RemoveAll(r => r.Until <= now);
        bool attack = m.SkillTypes.Contains("Attack");
        string id = attack ? "TriggeredShockingRiftAttackPlayer" : "TriggeredShockingRiftPlayer";
        if (_rifts.Count >= 3 || m.RiftRadius <= 0 || (attack && m.SecondaryWeapon is null)
            || !_gemTable.Triggers.TryGetValue((id, m.SecondaryLevel), out var row)) return;
        var at = MonsterCell(i, now);
        var nearby = MonstersInRadius(at, AreaCells(m.RiftRadius), now)
            .Where(k => ShotLineClear(at, MonsterCell(k, now))).ToArray();
        bool Shocked(int k) => _spellAilments.TryGetValue(k, out var a) && a.ShockUntil > now;
        if (nearby.Count(k => (Shocked(k) || MonsterElectrocuted(k, now))
            && !_rifts.Any(r => Distance(r.Centre, MonsterCell(k, now)) <= AreaCells(20))) < m.RiftThreshold) return;
        // The description counts either condition, but explicitly consumes only Shock.
        int consumed = 0;
        foreach (int k in nearby.Where(Shocked))
        {
            _spellAilments[k].ShockUntil = now;
            var messages = RemoveBuff(MonsterId(k), "shocked").ToArray();
            Schedule(now, _ => messages);
            consumed++;
        }
        double interval = .85 / (1 + .25 * consumed);
        _rifts.Add((at, now + 5 * interval));
        for (int n = 0; n < 5; n++)
        {
            int index = n;
            Schedule(now + interval * (n + 1), t => Pulse(index, t));
        }

        IEnumerable<byte[]> Pulse(int n, double t)
        {
            if (_playerLife <= 0) yield break;
            foreach (int k in MonstersInRadius(at, AreaCells(n == 4 ? 25 : 20), t).ToArray())
            {
                if (!ShotLineClear(at, MonsterCell(k, t))) continue;
                _riftHinder[k] = t + .9;
                foreach (var msg in PushTarget(k, t, -500, 0, 0, 0, 1, 0, at)) yield return msg;
                int raw = attack ? WeaponBurst(m.SecondaryWeapon!, row.Scale) : Roll((row.Min, row.Max));
                foreach (var msg in Secondary(k, WholeHit(raw * (1 + .2 * n)), DamageType.Lightning, t)) yield return msg;
            }
        }
    }

    private void FlamePillars(int i, SkillModifiers m, double now)
    {
        if (m.PillarsUsed >= m.PillarLimit ||
            _spellDots.FirstOrDefault(d => d.Monster == i && d.Key == "ignite" && d.Until > now) is not { } fire) return;
        int count = Math.Min(m.PillarLimit - m.PillarsUsed, m.PillarCount + (fire.AggravatedFrom <= now ? m.ExtraPillars : 0));
        if (count <= 0) return;
        m.PillarsUsed += count;
        _spellDots.Remove(fire);
        var messages = RemoveBuff(MonsterId(i), "ignited").ToArray();
        Schedule(now, _ => messages);
        var at = MonsterCell(i, now);
        int damage = WholeHit((fire.Until - now) * fire.PerSecond * .25);
        for (int k = 0; k < count; k++)
            Schedule(now + 1.5, t => SecondaryArea(at, 15, damage, DamageType.Fire, t));
    }

    private static int ChainCount(int chains, SkillModifiers? m) =>
        Math.Max(0, (int)(chains * (1 + (m?.ChainMore ?? 0) / 100d)));

    private bool ShockChain(int i, SkillModifiers? m, double now) =>
        m is { Stormchain: true } && _spellAilments.TryGetValue(i, out var a) && a.ShockUntil > now;

    private bool AvoidProjectile(int i, (int X, int Y) from, SkillModifiers? m, double now) =>
        m is { AvoidNearby: > 0 } && Distance(from, MonsterCell(i, now)) <= AreaCells(m.AvoidNearby);
}
