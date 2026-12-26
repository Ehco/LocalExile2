using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // The pinning skill owns the debuff. Other hits benefit without borrowing its sockets.
    private sealed record Pin(double Until, int Break, int Taken, int Critical, int Uses);
    private readonly Dictionary<int, Bar> _pinBars = [];
    private readonly Dictionary<int, Pin> _pins = [];
    private readonly Dictionary<int, (double Until, int Stacks)> _weakness = [];

    private Pin? ActivePin(int i, double now) => _pins.TryGetValue(i, out var pin) && pin.Until > now ? pin : null;
    internal bool Pinned(int i, double now) => ActivePin(i, now) is not null;
    private double PinDamageTaken(int i, double now) => 1 + (ActivePin(i, now)?.Taken ?? 0) / 100.0;
    internal int CriticalWeakness(int i, double now) =>
        _weakness.TryGetValue(i, out var state) && state.Until > now ? state.Stacks : 0;

    private IEnumerable<byte[]> HitDebuffs(int i, int before, DamagePoe2 hit, SkillModifiers? mods, uint skill, double now, bool crit, bool heavyBefore)
    {
        if (_monsterLife[i] >= before || !MonsterAlive(i) || BossUntargetable(i, now)) yield break;
        var pin = ActivePin(i, now);
        if (pin is { Break: > 0 })
            foreach (var msg in BreakMonsterArmour(i, before - _monsterLife[i], hit, new(pin.Break, 0, 0, 0), mods, now, flatOnly: true))
                yield return msg;
        if (mods is null) yield break;
        foreach (var m in ControlOnHit(i, before, hit, mods, skill, now, crit)) yield return m;
        if (mods.ConsumesFreeze && IsMonsterFrozen(i, now))
            foreach (var msg in ConsumeFreeze(i, mods.ChillOnConsume, skill, now)) yield return msg;
        if ((mods.ForgeNormal > 0 || mods.ImpactRadius > 0) && MonsterHeavyStunned(i, now))
        {
            if (mods.ForgeNormal > 0) Forge(i, mods, now, heavyBefore);
            if (mods.ImpactRadius > 0 && !heavyBefore)
            {
                var centre = MonsterCell(i, now);
                foreach (int other in MonstersInRadius(centre, AreaCells(mods.ImpactRadius), now))
                {
                    if (other == i || !ShotLineClear(centre, MonsterCell(other, now))) continue;
                    int impact = TypedHitDamage(other, WholeHit(hit.Total), hit, now, null, out _);
                    if (impact > 0)
                        foreach (var msg in DamageMonster(other, impact, now, mitigated: true, stunScale: 0)) yield return msg;
                }
            }
        }
        if (pin is not null && mods.BoneSpire)
            foreach (var msg in SpendPin(i, pin, mods, now)) yield return msg;
        if (mods.Pummel && !heavyBefore && MonsterHeavyStunned(i, now)) ConcussiveRunes(i, mods, now);
        if (mods.Devastate && !heavyBefore && MonsterHeavyStunned(i, now))
            foreach (var msg in BreakArmourPercent(i, 100, mods, now)) yield return msg;
        if (mods.ConsumeMaim > 0 && Maimed(i, now))
        {
            SpellAilmentOf(i).MaimUntil = now;
            foreach (var msg in RemoveBuff(MonsterId(i), "maim")) yield return msg;
            foreach (var msg in BreakArmourPercent(i, mods.ConsumeMaim, mods, now)) yield return msg;
        }
        if (!mods.CannotMaim && mods.MaimChance > 0 && Rolled(mods.MaimChance / 100.0))
        {
            SpellAilmentOf(i).MaimUntil = now + 4;
            foreach (var msg in ApplyBuff(MonsterId(i), "maim", 4, now, skill, values: [-30, -15])) yield return msg;
        }
        if (!heavyBefore && (mods.Fury > 0 || mods.StunningMagic > 0) && MonsterHeavyStunned(i, now))
        {
            foreach (var msg in GrantInfusion("fury", mods.Fury, mods.FuryMs, now)) yield return msg;
            foreach (var msg in GrantInfusion("stunning_magic_buff", mods.StunningMagic, mods.StunningMagicMs, now)) yield return msg;
        }
        if (mods.WeaknessOnFull > 0 && before >= _monsters[i].Object.Life)
        {
            int stacks = Math.Min(10, CriticalWeakness(i, now) + mods.WeaknessOnFull);
            _weakness[i] = (now + 8, stacks);
            foreach (var msg in ApplyBuff(MonsterId(i), "critical_weakness", 8, now, skill, values: [stacks * 100])) yield return msg;
        }
        if (crit && mods.RefreshIgniteOnCritical > 0
            && _spellDots.FirstOrDefault(d => d.Monster == i && d.Key == "ignite" && d.Until > now) is { } fire
            && Rolled(mods.RefreshIgniteOnCritical / 100.0))
        {
            fire.Until = now + fire.Seconds;
            foreach (var msg in ApplyBuff(MonsterId(i), "ignited", fire.Seconds, now, skill)) yield return msg;
        }
        if (mods.AggravateHeavy && PoiseOf(i).HeavyStunned(now)) Aggravate(i, now);
        if (pin is not null || !mods.PhysicalPins || mods.CannotPin || hit.Physical <= 0) yield break;
        double amount = hit.Physical * mods.PinBuildup;
        double threshold = MonsterBarThreshold(i);
        if (amount <= 0 || mods.PinDuration <= 0) yield break;
        StampBuildup(i, HitBuildupPoe2.Pin, amount / threshold, now);
        var bar = _pinBars.TryGetValue(i, out var found) ? found : _pinBars[i] = new Bar();
        if (!bar.Add(amount * Poe2AilmentConstants.PinDamageScale, threshold, now)) yield break;
        double duration = Poe2AilmentConstants.PinSeconds * mods.PinDuration;
        _pins[i] = new(now + duration, mods.PinBreak, mods.PinPhysicalTaken, mods.PinCritical,
            (_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity) switch { MonsterRarity.Unique => 3, MonsterRarity.Rare => 2, _ => 1 });
        if (mods.PinAggravate > 0 && Rolled(mods.PinAggravate / 100.0)) Aggravate(i, now);

        // Pinned prevents movement, not attacks for the whole duration. Interrupt just once.
        var poise = PoiseOf(i);
        bool interrupt = !poise.HeavyStunned(now) && !_bosses.ContainsKey(i) && _monsters[i].Object.Rarity != MonsterRarity.Unique;
        if (interrupt)
        {
            poise.Heavy = false;
            poise.StunnedUntil = Math.Max(poise.StunnedUntil, now + StunPoe2.LightStunSeconds);
        }
        if (i < _monsterStates.Length)
        {
            var state = _monsterStates[i];
            if (interrupt)
            {
                (state.Hit, state.Curse) = (null, null);
                state.FreeAt = Math.Max(state.FreeAt, poise.StunnedUntil);
                state.NextDecision = Math.Max(state.NextDecision, state.FreeAt);
            }
            if (state.Walk.Stop(now) is { } stop) yield return SendWalk(MonsterId(i), state.Walk, stop, now);
        }
        foreach (var msg in ApplyBuff(MonsterId(i), "pinned", duration, now, skill)) yield return msg;
    }

    private void Aggravate(int i, double now)
    {
        foreach (var d in _spellDots)
            if (d.Monster == i && d.Key == "bleeding" && d.Until > now)
                d.AggravatedFrom = Math.Min(d.AggravatedFrom, now);
    }
}
