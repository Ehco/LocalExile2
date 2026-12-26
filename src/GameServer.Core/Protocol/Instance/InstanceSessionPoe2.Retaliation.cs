using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private int _quillUsed = int.MaxValue;
    private double _quillReady;
    private int _thornsHits = int.MaxValue;

    // Retaliation is a separate hit. It neither borrows attack modifiers nor
    // recursively procs the triggering skill. Only a real retaliation arms Barbs.
    private static readonly (DamageType Type, string Minimum, string Maximum, string Block)[] ThornsTypes =
        [.. new[] { DamageType.Physical, DamageType.Fire, DamageType.Cold, DamageType.Lightning }
            .Select(t => (t, $"thorns_minimum_{t.ToString().ToLowerInvariant()}_damage",
                $"thorns_maximum_{t.ToString().ToLowerInvariant()}_damage", $"deal_no_thorns_{t.ToString().ToLowerInvariant()}_damage"))];

    private IEnumerable<byte[]> Thorns(int i, double now, SkillModifiers? strike = null, bool burst = false)
    {
        if (i < 0 || !MonsterAlive(i) || BossUntargetable(i, now)) yield break;
        if (strike != null && _thornsHits >= Math.Max(strike.Barbs, strike.DoubleBarbs)) yield break;
        var stats = CombatStatsLocked(now);
        if (stats.Count == 0) yield break;
        double factor = 1 + (S(stats, "thorns_damage_+%") + _persistentBonuses.Thorns) / 100d;
        if (factor <= 0) yield break;
        if (strike != null && _thornsHits < strike.DoubleBarbs) factor *= 2;
        bool dealt = false;
        foreach (var (type, min, max, block) in ThornsTypes)
        {
            int low = Math.Max(0, S(stats, min)), high = Math.Max(low, S(stats, max));
            if (high == 0 || S(stats, block) != 0 || !MonsterAlive(i)) continue;
            int before = _monsterLife[i];
            foreach (var msg in Secondary(i, WholeHit(_random.Next(low, high + 1) * factor), type, now)) yield return msg;
            dealt |= before > _monsterLife[i];
        }
        if (dealt && !burst && strike is null) _quillUsed = 0;
        if (dealt && !burst) _thornsHits = strike is null ? 0 : _thornsHits + 1;
    }

    private int _volatility, _volatilePower;
    private double _volatilityDue, _volatileUntil, _nextVolatility;

    private void GainVolatility(int amount, double now)
    {
        if (amount <= 0 || now < _nextVolatility || _playerLife <= 0) return;
        if (_volatility == 0) Schedule(now + 4, ExplodeVolatility);
        _volatility = Math.Min(200, _volatility + amount);
        _nextVolatility = now + .1;
        _volatilityDue = now + 4;
    }

    private IEnumerable<byte[]> ExplodeVolatility(double now)
    {
        if (_volatility == 0 || _playerLife <= 0) return [];
        if (now < _volatilityDue)
        {
            Schedule(_volatilityDue, ExplodeVolatility);
            return [];
        }
        int damage = 100 * _volatility;
        if (CombatRules) damage = WholeHit(damage * (1 - Poe2CombatRules.ArmourReduction(PlayerArmour(now), damage)));
        _volatilePower = _volatility;
        _volatility = 0;
        _volatileUntil = now + 10;
        return GroundDamagePlayer(damage, now);
    }

    private IEnumerable<byte[]> QuillBurst(int i, int hits, double now)
    {
        if (hits <= _quillUsed || now < _quillReady) yield break;
        _quillUsed++;
        _quillReady = now + .15;
        var at = MonsterCell(i, now);
        foreach (int k in MonstersInRadius(at, AreaCells(15), now).ToArray())
            if (ShotLineClear(at, MonsterCell(k, now)))
                foreach (var msg in Thorns(k, now, burst: true)) yield return msg;
    }
}
