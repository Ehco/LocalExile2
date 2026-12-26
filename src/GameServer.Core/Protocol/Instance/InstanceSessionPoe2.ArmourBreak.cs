using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private readonly record struct BrokenArmour(double Amount, double Until);
    private readonly Dictionary<int, BrokenArmour> _brokenArmour = [];
    private readonly Dictionary<int, double> _breakImmune = [];

    internal bool FullyBroken(int i, double now) =>
        _brokenArmour.TryGetValue(i, out var state) && state.Until > now;

    internal double EffectiveMonsterArmour(int i, double now)
    {
        int armour = _monsters[i].LevelStats?.Armour ?? 0;
        if (!_brokenArmour.TryGetValue(i, out var state)) return armour;
        if (state.Until > now) return 0;
        return state.Until > 0 ? armour : Math.Max(0, armour - state.Amount);
    }

    // Flat break plus the eligible share of damage actually dealt. Store the source with the
    // skill use. A later equipment or target change must not change a projectile in flight.
    private readonly record struct BreakSource(int Flat, int Physical, int Fire, int Chaos)
    {
        public static BreakSource For(SkillCastPoe2 c) => new(c.Stat("apply_X_armour_break_on_hit"),
            c.Stat("armour_break_physical_damage_%_dealt_as_armour_break"),
            c.Stat("armour_break_fire_damage_%_dealt_as_armour_break"), c.ResolvedSupports?.ChaosBreak ?? 0);
        public static BreakSource For(AttackUse a, int set) => new(a.Value(set, "apply_X_armour_break_on_hit"),
            a.Value(set, "armour_break_physical_damage_%_dealt_as_armour_break"),
            a.Value(set, "armour_break_fire_damage_%_dealt_as_armour_break"), a.Modifiers.ChaosBreak);
    }

    // KeywordPopups ArmourBreak. A completed break lasts 15 s without retriggering. Only
    // later physical hits benefit, never the hit which finished the break or an ailment.
    private IEnumerable<byte[]> BreakMonsterArmour(int i, int dealt, DamagePoe2 damage, BreakSource source,
        SkillModifiers? mods, double now)
    {
        if (source == default || dealt <= 0 || !MonsterAlive(i) || damage.Total <= 0
            || mods?.CannotBreakArmour == true || FullyBroken(i, now)
            || (_breakImmune.TryGetValue(i, out double until) && now < until)) return [];
        int armour = _monsters[i].LevelStats?.Armour ?? 0;
        if (armour <= 0) return [];
        double weighted = source.Physical * damage.Physical + source.Fire * damage.Fire + source.Chaos * damage.Chaos;
        int multiplier = (_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity) switch { MonsterRarity.Normal => 3, MonsterRarity.Magic => 2, _ => 1 };
        double amount = (source.Flat + weighted / damage.Total * dealt / 100) * multiplier * (mods?.ArmourBreakMore ?? 1);
        if (amount <= 0) return [];
        double left = EffectiveMonsterArmour(i, now);
        bool full = amount + 1e-9 >= left;
        _brokenArmour[i] = full ? new(armour, now + 15) : new(armour - left + amount, 0);
        measure?.Emit("armour_break", now, PlayerId, MonsterId(i), new { amount, before = left, after = Math.Max(0, left - amount), full });
        if (!full) return [];
        if (mods?.ArmourExplosion == true) ArmourBurst(i, mods, false, now);
        return OnMonsterArmourBroken(i, now);
    }
}
