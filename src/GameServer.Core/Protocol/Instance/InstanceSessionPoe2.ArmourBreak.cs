using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private readonly record struct BrokenArmour(double Amount, double Until, bool Cold = false, bool Lightning = false);
    private readonly Dictionary<int, int> _breakVulnerability = [];

    private double BrokenHitFactor(int i, DamageType type, double now)
    {
        bool broken = _brokenArmour.TryGetValue(i, out var b) && b.Until > now;
        return type switch
        {
            DamageType.Physical => 1 + (_breakVulnerability.GetValueOrDefault(i) + (broken ? 25 : 0)) / 100d,
            DamageType.Cold when broken && b.Cold => 1.25,
            DamageType.Lightning when broken && b.Lightning => 1.25,
            _ => 1,
        };
    }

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
    // later hits benefit, never the hit which finished the break or an ailment.
    private IEnumerable<byte[]> BreakMonsterArmour(int i, int dealt, DamagePoe2 damage, BreakSource source,
        SkillModifiers? mods, double now, bool flatOnly = false)
    {
        if (dealt <= 0 || damage.Total <= 0) return [];
        int extra = flatOnly ? 0 : (mods?.ChargedBreak ?? 0) + (IsMonsterFrozen(i, now) ? SpellAilmentOf(i).FreezeBreak : 0);
        if (!flatOnly && mods?.ParryBreak > 0 && Parried(i, now)) extra += mods.ParryBreak;
        if (source == default && extra == 0) return [];
        double weighted = (source.Physical + extra) * damage.Physical + source.Fire * damage.Fire + source.Chaos * damage.Chaos;
        int multiplier = (_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity) switch { MonsterRarity.Normal => 3, MonsterRarity.Magic => 2, _ => 1 };
        double amount = (source.Flat + weighted / damage.Total * dealt / 100) * multiplier;
        return ApplyArmourBreak(i, amount, mods, now);
    }

    // A percentage of the target's armour is independent of the hit amount and rarity.
    private IEnumerable<byte[]> BreakArmourPercent(int i, int percent, SkillModifiers mods, double now) =>
        ApplyArmourBreak(i, (_monsters[i].LevelStats?.Armour ?? 0) * (percent / 100d), mods, now);

    private IEnumerable<byte[]> ApplyArmourBreak(int i, double amount, SkillModifiers? mods, double now)
    {
        amount *= mods?.ArmourBreakMore ?? 1;
        int armour = _monsters[i].LevelStats?.Armour ?? 0;
        if (amount <= 0 || armour <= 0 || !MonsterAlive(i) || mods?.CannotBreakArmour == true || FullyBroken(i, now)
            || (_breakImmune.TryGetValue(i, out double until) && now < until)) return [];
        double left = EffectiveMonsterArmour(i, now);
        bool full = amount + 1e-9 >= left;
        _brokenArmour[i] = full ? new(armour, now + 15, mods?.BreakCold == true || mods?.BreakElements == true, mods?.BreakElements == true) : new(armour - left + amount, 0);
        measure?.Emit("armour_break", now, PlayerId, MonsterId(i), new { amount, before = left, after = Math.Max(0, left - amount), full });
        if (!full) return [];
        if (mods?.BreakVulnerability > 0)
            _breakVulnerability[i] = Math.Min(20, _breakVulnerability.GetValueOrDefault(i) + mods.BreakVulnerability);
        if (mods?.ArmourExplosion == true) ArmourBurst(i, mods, false, now);
        if (mods is { DazeBreak: true, NoDaze: false })
            return [.. Daze(i, now, mods.DazeBreakMs / 1000d, 0), .. OnMonsterArmourBroken(i, now)];
        return OnMonsterArmourBroken(i, now);
    }
}
