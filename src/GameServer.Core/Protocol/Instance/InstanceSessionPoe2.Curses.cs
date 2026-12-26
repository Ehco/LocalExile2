using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Curses and marks on the monsters (PORTING-POE2.md, wave 64). A curse lands after its curse_delay_duration_ms (1.5 s)
/// on the monsters within its active_skill_base_area_of_effect_radius of the aimed cell (game units: Enfeeble's 15 at
/// level 1, 1.4 cells, plus <see cref="InstanceSessionPoe2.AreaSlack"/>) whose level is not above
/// skill_curses_cannot_apply_to_targets_above_level, for base_skill_effect_duration; a monster carries one curse (a new
/// one replaces it, PoE2's base curse limit). A mark takes one monster (the one clicked, else the nearest to the aim) and
/// there is one mark of a kind at a time (number_of_marks_allowed_per_type). What the server applies of their stats:
/// base_skill_buff_damage_+%_final_to_apply (Enfeeble −20: the monster's hits), base_skill_debuff_action_speed_+%_final_to_inflict
/// (Temporal Chains −40: its walk and attack times) and the base_skill_buff_*_damage_resistance_%_to_apply (the elemental
/// curses and Despair: the hits of that element on it take that much more, the monsters' own resistances being 0 on
/// the server). Vulnerability's armour (base_skill_buff_total_armour_-_to_grant) and the marks' critical and ailment
/// stats have no server counterpart yet (no armour, crits or ailments): they are shown, nothing more.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private sealed record Debuff(string EffectId, Poe2SkillKinds.Kind Kind, string? Buff, double Until, double DamageMore,
        double ActionSpeedMore, IReadOnlyDictionary<Poe2SkillKinds.Element, int> Resist);

    private sealed record PendingCurse(double At, (int X, int Y) Centre, double Radius, int MaximumLevel, Debuff Debuff);

    private readonly Dictionary<int, List<Debuff>> _debuffs = [];
    private readonly List<PendingCurse> _pendingCurses = [];

    /// <summary>The curses and marks (GrantedEffects Ids) on the i-th monster now.</summary>
    public IReadOnlyList<string> MonsterDebuffs(int i, double now)
    {
        lock (_lock) return _debuffs.TryGetValue(i, out var list) ? [.. list.Where(d => now < d.Until).Select(d => d.EffectId)] : [];
    }

    static readonly (string Stat, Poe2SkillKinds.Element Element)[] ResistStats =
    [
        ("base_skill_buff_fire_damage_resistance_%_to_apply", Poe2SkillKinds.Element.Fire),
        ("base_skill_buff_cold_damage_resistance_%_to_apply", Poe2SkillKinds.Element.Cold),
        ("base_skill_buff_lightning_damage_resistance_%_to_apply", Poe2SkillKinds.Element.Lightning),
        ("base_skill_buff_chaos_damage_resistance_%_to_apply", Poe2SkillKinds.Element.Chaos),
        ("base_skill_buff_all_elements_resistance_%_to_apply", Poe2SkillKinds.Element.Elemental),
    ];

    // The curse or mark a use casts: a pending area curse (after its delay), or a mark on one monster at once.
    private IEnumerable<byte[]> Curse(string effectId, Poe2SkillKinds.Info info, Poe2Gems.Combat c, (int X, int Y) at, uint? target, double now, SkillModifiers? mods)
    {
        var resist = new Dictionary<Poe2SkillKinds.Element, int>();
        foreach (var (stat, element) in ResistStats)
            if (c.Stat(stat) is int v and not 0) resist[element] = resist.GetValueOrDefault(element) + v;
        double seconds = c.Stat("base_skill_effect_duration", 6000) / 1000.0;
        double speedChange = c.Stat("base_skill_debuff_action_speed_+%_final_to_inflict") / 100.0;
        if (speedChange < 0) speedChange *= mods?.SlowMultiplier ?? 1;
        var debuff = new Debuff(effectId, info.Kind, info.Buff, now + seconds,
            1 + c.Stat("base_skill_buff_damage_+%_final_to_apply") / 100.0,
            1 + speedChange, resist);
        if (info.Kind == Poe2SkillKinds.Kind.Curse)
        {
            double delay = c.Stat("curse_delay_duration_ms", 0) / 1000.0;
            double radius = AreaCells(c.Stat("active_skill_base_area_of_effect_radius", 15)) + AreaSlack;
            var pending = new PendingCurse(now + delay, at, radius, c.Stat("skill_curses_cannot_apply_to_targets_above_level", 100), debuff);
            if (delay <= 0) return ApplyCurse(pending, now);
            _pendingCurses.Add(pending with { Debuff = debuff with { Until = debuff.Until + delay } });
            return [];
        }
        // A mark: the clicked monster, else the nearest live one to the aim within CorpsePickCells.
        int marked = target is uint id && MonsterIndex(id) is int clicked ? clicked
            : Enumerable.Range(0, _monsters.Count).Where(i => _monsterLife[i] > 0 && !BossUntargetable(i, now) && Distance(MonsterCell(i, now), at) <= CorpsePickCells)
                .OrderBy(i => Distance(MonsterCell(i, now), at)).DefaultIfEmpty(-1).First();
        if (marked < 0) return [];
        var sent = new List<byte[]>();
        foreach (var (i, list) in _debuffs)
            if (list.RemoveAll(d => d.EffectId == effectId) > 0) sent.AddRange(HideBuff(MonsterId(i), info.Buff, now));
        AddDebuff(marked, debuff);
        sent.AddRange(ShowBuff(MonsterId(marked), info.Buff, seconds, now));
        return sent;
    }

    private void AddDebuff(int i, Debuff debuff)
    {
        if (!_debuffs.TryGetValue(i, out var list)) _debuffs[i] = list = [];
        list.RemoveAll(d => d.EffectId == debuff.EffectId);
        list.Add(debuff);
    }

    // The curse lands: each live monster in the area, not above the level cap, takes it (replacing its curse).
    private IEnumerable<byte[]> ApplyCurse(PendingCurse p, double now)
    {
        var sent = new List<byte[]>();
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0 || _monsters[i].Level > p.MaximumLevel || Distance(MonsterCell(i, now), p.Centre) > p.Radius) continue;
            if (MonsterCurseShare(i) <= 0) continue;     // hexproof (wave 98, InstanceSessionPoe2.MonsterMods.cs)
            if (_debuffs.TryGetValue(i, out var list))
                foreach (var old in list.Where(d => d.Kind == Poe2SkillKinds.Kind.Curse && d.EffectId != p.Debuff.EffectId).ToList())
                {
                    list.Remove(old);
                    sent.AddRange(HideBuff(MonsterId(i), old.Buff, now));
                }
            AddDebuff(i, p.Debuff);
            Provoke(i);
            sent.AddRange(ShowBuff(MonsterId(i), p.Debuff.Buff, p.Debuff.Until - now, now));
        }
        return sent;
    }

    // The curses due, and those run out (their buff taken off the monster).
    private IEnumerable<byte[]> CurseTick(double now)
    {
        for (int k = 0; k < _pendingCurses.Count; k++)
        {
            if (now < _pendingCurses[k].At) continue;
            var p = _pendingCurses[k];
            _pendingCurses.RemoveAt(k--);
            foreach (var m in ApplyCurse(p, now)) yield return m;
        }
        foreach (var (i, list) in _debuffs)
            for (int d = 0; d < list.Count; d++)
            {
                if (now < list[d].Until && _monsterLife[i] > 0) continue;
                var gone = list[d];
                list.RemoveAt(d--);
                if (_monsterLife[i] > 0) foreach (var m in HideBuff(MonsterId(i), gone.Buff, now)) yield return m;
            }
    }

    private IEnumerable<Debuff> DebuffsOn(int i, double now) =>
        _debuffs.TryGetValue(i, out var list) ? list.Where(d => now < d.Until) : [];

    /// <summary>The share of its damage the i-th monster deals now (Enfeeble: 0.8).</summary>
    public double MonsterDamageMore(int i, double now) =>
        DebuffsOn(i, now).Aggregate(1.0, (a, d) => a * Scaled(d.DamageMore, MonsterCurseShare(i))) * AuraDamageMore(i);

    /// <summary>The i-th monster's action speed now (Temporal Chains: 0.6): its walk speed and attack times.</summary>
    public double MonsterActionSpeed(int i, double now) => Math.Max(0.1, DebuffsOn(i, now)
        .Aggregate(1.0, (a, d) => a * Scaled(d.ActionSpeedMore, MonsterCurseShare(i) * MonsterSlowShare(i))) * AuraSpeedMore(i) * ReprieveSpeed(i, now));

    /// <summary>What a hit of these elements on the i-th monster is multiplied by: 1 + the largest resistance its curses
    /// take off one of the hit's elements (Flammability −23 %: a fire hit × 1.23).</summary>
    public double MonsterTakenMore(int i, Poe2SkillKinds.Element elements, double now)
    {
        // Wave 104 (Game_POE2_COMBAT_RULES): the lowering added to each type's resistance, the player's penetration.
        if (CombatRules || Exposed(i, elements, now)) return RulesTakenMore(i, elements, now, byPlayer: _hitBy is null);
        int lowered = 0;
        foreach (var d in DebuffsOn(i, now))
            foreach (var (element, value) in d.Resist)
                if ((element & elements) != 0) lowered = Math.Min(lowered, value);
        // Wave 98: the rarity's lesser curse effect, and the monster's own and its auras' resistances.
        return (1 - lowered * MonsterCurseShare(i) / 100.0) * MonsterResistFactor(i, elements)
            * (elements == Poe2SkillKinds.Element.Lightning ? JoltFactor(i, now) : 1);
    }

    // A monster's attack with its curses' damage applied (Enfeeble), for its hit on the player.
    private Poe2Monsters.Attack Weakened(int i, Poe2Monsters.Attack attack, double now)
    {
        double more = MonsterDamageMore(i, now) * (_intimidate.GetValueOrDefault(i) > now ? .9 : 1);
        if (more == 1) return attack;
        int min = Math.Max(1, (int)Math.Round(attack.MinimumDamage * more, MidpointRounding.AwayFromZero));
        return attack with { MinimumDamage = min, MaximumDamage = Math.Max(min, (int)Math.Round(attack.MaximumDamage * more, MidpointRounding.AwayFromZero)) };
    }
}
