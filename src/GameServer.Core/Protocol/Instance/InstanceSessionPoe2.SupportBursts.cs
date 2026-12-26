using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{

    private readonly SkillCooldownsPoe2 _burstTimers = new();
    private int _pendingCrystals;
    private void AfterWeaponHit(int i, AttackUse use, double now)
    {
        var m = use.Modifiers;
        var at = MonsterCell(i, now);
        if (m.ImpalingBlade > 0 && _gemTable.Triggers.TryGetValue(("TriggeredImpalingBladePlayer", use.SourceLevel), out var blade)
            && Rolled(m.ImpalingBlade / 100d) && _burstTimers.TrySpend(688, new(5000, 1, 0), now))
        {
            var origin = Walk.Cell(now);
            int amount = WeaponBurst(use.Weapon, blade.Scale);
            Schedule(now, t => BladeInFront(origin, at, amount, t));
        }
        if (m.Eruption > 0 && _gemTable.Triggers.TryGetValue(("TriggeredVolcanicEruptionPlayer", use.SourceLevel), out var eruption)
            && _spellDots.Any(d => d.Monster == i && d.Key == "ignite" && d.Until > now)
            && Rolled(m.Eruption / 100d) && _burstTimers.TrySpend(1341, new(400, 1, 0), now))
        {
            foreach (var (dx, dy) in RadialShots((1, 0), 4))
            {
                int amount = WeaponBurst(use.Weapon, eruption.Scale);
                var point = (at.X + (int)dx, at.Y + (int)dy);
                Schedule(now + .25, t => LavaImpact(point, amount, t));
            }
        }
        if (m.Crystals > 0 && _pendingCrystals < 20 &&
            _spellDots.FirstOrDefault(d => d.Monster == i && d.Key == "bleeding" && d.Until > now) is { } bleed
            && _burstTimers.TrySpend(4760, new(500, 1, 0), now))
        {
            bool aggravated = bleed.AggravatedFrom <= now;
            int count = Math.Min(20 - _pendingCrystals, 4 + (aggravated ? m.ExtraCrystals : 0));
            int damage = WholeHit(.08 * bleed.PerSecond * (bleed.Until - now) * (aggravated ? 2 : 1));
            _spellDots.Remove(bleed);
            _pendingCrystals += count;
            var targets = MonstersInRadius(at, AreaCells(20), now).Select(k => MonsterCell(k, now)).Take(count).ToArray();
            for (int n = 0; n < count; n++)
            {
                var point = n < targets.Length ? targets[n] : at;
                Schedule(now + 1.5, t =>
                {
                    _pendingCrystals--;
                    return SecondaryArea(point, 20, damage, DamageType.Physical, t);
                });
            }
        }
    }

    private IEnumerable<byte[]> BladeInFront((int X, int Y) origin, (int X, int Y) at, int amount, double now)
    {
        foreach (int k in MonstersInRadius(origin, AreaCells(40), now))
        {
            var p = MonsterCell(k, now);
            if ((p.X - origin.X) * (at.X - origin.X) + (p.Y - origin.Y) * (at.Y - origin.Y) < 0 || !ShotLineClear(origin, p)) continue;
            foreach (var msg in Secondary(k, amount, DamageType.Physical, now)) yield return msg;
        }
    }

    private IEnumerable<byte[]> LavaImpact((int X, int Y) point, int amount, double now)
    {
        foreach (int i in MonstersInRadius(point, AreaCells(10), now))
        {
            if (!ShotLineClear(point, MonsterCell(i, now))) continue;
            var split = DamagePoe2.Of(DamageType.Physical, amount * .2) with { Fire = amount * .8 };
            int damage = TypedHitDamage(i, amount, split, now, null, out _);
            if (damage > 0)
                foreach (var msg in DamageMonster(i, damage, now, mitigated: true)) yield return msg;
        }
    }

    private void Gouge(int i, SkillModifiers m, double now)
    {
        if (m.Gouge <= 0 || m.SecondaryWeapon is not { } hand || !_gemTable.Triggers.TryGetValue(("TriggeredSupportGougePlayer", m.SecondaryLevel), out var gouge)
            || !Rolled(m.Gouge / 100d)
            || !_burstTimers.TrySpend(854, new(200, 5, 0), now)) return;
        var at = MonsterCell(i, now);
        int damage = WeaponBurst(hand, gouge.Scale);
        var target = MonstersInRadius(at, AreaCells(25), now).FirstOrDefault(k => k != i, i);
        var point = MonsterCell(target, now);
        Schedule(now + 1.5, t => SecondaryArea(point, 15, damage, DamageType.Physical, t));
    }
}
