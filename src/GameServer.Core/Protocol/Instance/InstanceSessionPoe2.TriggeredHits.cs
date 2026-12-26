using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // A secondary hit owns its damage and cannot re-enter the originating support hooks.
    private IEnumerable<byte[]> Secondary(int i, int amount, DamageType type, double now, double stunScale = 1)
    {
        if (amount <= 0 || !MonsterAliveInWorld(i) || BossUntargetable(i, now)) return [];
        if (type == DamageType.Physical && CombatRules)
            amount = WholeHit(amount * (1 - Poe2CombatRules.ArmourReduction(EffectiveMonsterArmour(i, now),
                amount, Poe2CombatRules.MonsterMaxPhysicalReduction)));
        int dealt = TypedHitDamage(i, amount, DamagePoe2.Of(type, amount), now, null, out _);
        var element = (Poe2SkillKinds.Element)(1 << (int)SpellType(type));
        return dealt > 0 ? HitWith(element, null, () => DamageMonster(i, dealt, now, mitigated: true, stunScale: stunScale)) : [];
    }

    private IEnumerable<byte[]> SecondaryArea((int X, int Y) at, int radius, int damage, DamageType type, double now, double stunScale = 1)
    {
        foreach (int i in MonstersInRadius(at, AreaCells(radius), now))
            if (ShotLineClear(at, MonsterCell(i, now)))
                foreach (var msg in Secondary(i, damage, type, now, stunScale)) yield return msg;
    }

    // The ignite carries its original support even if another skill lands the killing blow.
    // Schedule after the death, before the next active tick. Avoid recursion on adjacent deaths.
    private void FieryDeath(int i, double now)
    {
        var ignite = _spellDots.FirstOrDefault(d => d.Monster == i && d.Key == "ignite" && d.Until >= now);
        int chance = ignite?.FieryDeathChance ?? (_finishingIgnite.Victim == i ? _finishingIgnite.Chance : 0);
        if (chance <= 0 || !Rolled(chance / 100.0)) return;
        var at = MonsterCell(i, now);
        int damage = WholeHit(SpellMaximumLife(i) * 0.10);
        Schedule(now, t => SecondaryArea(at, 20, damage, DamageType.Fire, t));
    }

    // 1361 has three ground impacts. Approximate the ballistic auto-aim with distinct
    // nearby targets, falling back to three radial positions where no enemy was found.
    private void FrozenFragments(int i, double now)
    {
        var from = MonsterCell(i, now);
        int damage = WholeHit(SpellMaximumLife(i) * 0.10);
        var targets = MonstersInRadius(from, AreaCells(35), now)
            .Where(k => MonsterAliveInWorld(k) && !BossUntargetable(k, now))
            .Select(k => MonsterCell(k, now)).Where(p => ShotLineClear(from, p)).Take(3).ToList();
        for (int n = 0; n < 3; n++)
        {
            double angle = n * 2 * Math.PI / 3;
            var at = n < targets.Count ? targets[n] :
                (from.X + (int)Math.Round(AreaCells(35) * Math.Cos(angle)), from.Y + (int)Math.Round(AreaCells(35) * Math.Sin(angle)));
            if (ShotLineClear(from, at)) Schedule(now + 1.5, t => SecondaryArea(at, 15, damage, DamageType.Cold, t));
        }
    }

    private sealed class LivingBolt((int X, int Y) start, int min, int max, double now)
    {
        public (int X, int Y) Cell = start;
        public readonly int Min = min, Max = max;
        public readonly double Until = now + 30;
        public int Remaining = 3;
    }

    private readonly List<LivingBolt> _living = [];
    private readonly SkillCooldownsPoe2 _livingUses = new();
    internal int LivingCount => _living.Count;

    private void TriggerLivingBolt(int i, int capacity, int level, AttackPoe2? attack, double now)
    {
        string effect = attack is null ? "LivingLightningZapSpell" : "LivingLightningZapAttack";
        if (capacity == 8) effect += "Two";
        if (_playerLife <= 0 || !_gemTable.Triggers.TryGetValue((effect, level), out var row)) return;
        if (!_livingUses.TrySpend(1, new(200, capacity, 0), now)) return;
        var (scale, min, max) = row;
        if (attack is not null)
        {
            min = Math.Max(1, WholeHit(attack.MinimumDamage * (scale / 10000.0)));
            max = Math.Max(min, WholeHit(attack.MaximumDamage * (scale / 10000.0)));
        }
        while (_living.Count >= capacity) _living.RemoveAt(0);
        var bolt = new LivingBolt(MonsterCell(i, now), min, max, now);
        _living.Add(bolt);
        Schedule(now + .14, t => LivingBeam(bolt, t));
    }

    // Non-targetable logical summon. Each cast starts a new chain at its last location.
    private IEnumerable<byte[]> LivingBeam(LivingBolt bolt, double now)
    {
        if (!_living.Contains(bolt)) yield break;
        if (now >= bolt.Until || _playerLife <= 0) { _living.Remove(bolt); yield break; }
        var used = new HashSet<int>();
        for (int n = 0; n <= 3; n++)
        {
            if (SpellNearest(bolt.Cell, AreaCells(40), used, now, visibleOnly: true) is not int target) break;
            used.Add(target);
            bolt.Cell = MonsterCell(target, now);
            int damage = _random.Next(bolt.Min, bolt.Max + 1);
            foreach (var msg in Secondary(target, damage, DamageType.Lightning, now)) yield return msg;
        }
        if (used.Count > 0) bolt.Remaining--;
        if (bolt.Remaining == 0) _living.Remove(bolt);
        else Schedule(Math.Min(bolt.Until, now + .25), t => LivingBeam(bolt, t));
    }
}
