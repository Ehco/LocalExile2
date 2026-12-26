using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private readonly Dictionary<int, double> _dazed = [], _parried = [];
    private double _selfDazeUntil;
    private bool Dazed(int i, double now) => _dazed.GetValueOrDefault(i) > now;
    private bool Parried(int i, double now) => _parried.GetValueOrDefault(i) > now;

    private IEnumerable<byte[]> Daze(int i, double now, double seconds, uint skill)
    {
        if (seconds <= 0 || !MonsterAlive(i)) return [];
        _dazed[i] = Math.Max(_dazed.GetValueOrDefault(i), now + seconds);
        return ApplyBuff(MonsterId(i), "dazed", _dazed[i] - now, now, skill, values: [-3333]);
    }

    // A parry requires an actual incoming melee hit in the guard window.
    // Merely equipping a parry skill or striking with a spender grants nothing.
    private bool Guarding(double now, out uint skill)
    {
        skill = _playerAction?.SkillId ?? 0;
        return _playerAction is { } a && now >= a.Start && now < Math.Min(a.End, a.Start + .3)
            && GemOf(skill) is { } gem && gem.Gem.Effect.Sets is [var first, ..]
            && first.Flags.Contains("base_skill_applies_parry") && !GemModifiers(skill).NoParry;
    }

    private IEnumerable<byte[]> ParryHit(int i, uint skill, double now)
    {
        _parried[i] = now + 2;
        return ApplyBuff(MonsterId(i), "parried", 2, now, skill, values: [50, 0]);
    }

    private IEnumerable<byte[]> ControlOnHit(int i, int before, DamagePoe2 hit, SkillModifiers mods, uint skill,
        double now, bool crit)
    {
        if (mods.SpendDaze && Dazed(i, now))
        {
            _dazed.Remove(i);
            foreach (var m in RemoveBuff(MonsterId(i), "dazed")) yield return m;
        }
        if (!mods.NoDaze && ((mods.DazeFull && before >= _monsters[i].Object.Life)
            || (mods.DazeSpellCrit && crit && hit.Physical > 0 && mods.SkillTypes.Contains("Spell"))))
            foreach (var m in Daze(i, now, 8, skill)) yield return m;
        if (mods.FreezeBlood > 0 && IsMonsterFrozen(i, now))
        {
            int cap = (int)_monsters[i].Object.Life / 2;
            int amount = (before - _monsterLife[i]) * mods.FreezeBlood / 100;
            if (amount > 0 && _blood.GetValueOrDefault(i) < cap)
            {
                _blood[i] = Math.Min(cap, _blood.GetValueOrDefault(i) + amount);
                foreach (var m in ConsumeFreeze(i, false, skill, now)) yield return m;
            }
        }
    }

    // An existing parry benefits the consuming hit, including its armour break.
    private IEnumerable<byte[]> SpendParry(int i, SkillModifiers m, double now)
    {
        // The caller snapshots the debuff before the hit, including a killing blow.
        _parried.Remove(i);
        return [.. RemoveBuff(MonsterId(i), "parried"),
            .. SkillChargeGain(ChargeTypePoe2.Frenzy, m.SpendParry, now, m.Stats)];
    }

    private readonly Dictionary<int, int> _blood = [], _incisions = [];
    private readonly Queue<(double Until, int Count)> _spentIncisions = [];

    private void SpendBlood(int i, int amount)
    {
        int remaining = _blood[i] - amount;
        if (remaining <= 0) _blood.Remove(i);
        else _blood[i] = remaining;
    }

    private IEnumerable<byte[]> AddIncision(int i, int count, double now)
    {
        int stacks = _incisions[i] = Math.Min(10, _incisions.GetValueOrDefault(i) + count);
        return ApplyBuff(MonsterId(i), "incision_debuff", double.PositiveInfinity, now, stacks: stacks, values: [stacks * 10]);
    }

    private double SpendIncisions(int i, SkillModifiers m, double now, List<byte[]> sent)
    {
        while (_spentIncisions.TryPeek(out var first) && first.Until <= now) _spentIncisions.Dequeue();
        if (_incisions.Remove(i, out int count))
        {
            _spentIncisions.Enqueue((now + 4, count));
            sent.AddRange(RemoveBuff(MonsterId(i), "incision_debuff"));
        }
        return m.IncisionBonus > 0 ? 1 + Math.Min(30, _spentIncisions.Sum(x => x.Count) * m.IncisionBonus) / 100d : 1;
    }

    private double BleedHaste(int i, double now, bool moving)
    {
        if (!_bleedHaste.TryGetValue(i, out var haste)) return 1;
        if (haste.Until > now) return 1 + (moving ? haste.Move : haste.Attack) / 100d;
        _bleedHaste.Remove(i);
        return 1;
    }
    private readonly Dictionary<int, (double Until, int Move, int Attack)> _bleedHaste = [];
}
