using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>A set of damage types, for the supports' "more damage of a type" stats.</summary>
[Flags]
public enum DamageTypeSet
{
    None = 0, Physical = 1, Fire = 2, Cold = 4, Lightning = 8, Chaos = 16,
    Elemental = Fire | Cold | Lightning, All = Physical | Elemental | Chaos,
}

/// <summary>What a "more damage" stat is limited to, from its name: a kind of skill (attack, spell, melee, projectile,
/// area) and hits or damage over time. A support's scope applies when the supported skill has all of its kinds.</summary>
[Flags]
public enum HitScopePoe2 { Any = 0, Attack = 1, Spell = 2, Melee = 4, Projectile = 8, Area = 16, Hit = 32, DamageOverTime = 64 }

/// <summary>The flag of a damage type.</summary>
public static class DamageTypeSets
{
    public static DamageTypeSet Flag(DamageType t) => t switch
    {
        DamageType.Physical => DamageTypeSet.Physical, DamageType.Fire => DamageTypeSet.Fire, DamageType.Cold => DamageTypeSet.Cold,
        DamageType.Lightning => DamageTypeSet.Lightning, _ => DamageTypeSet.Chaos,
    };
}

/// <summary>The ailments the supports change (PoE2's: World.Ailment is PoE1's damage over time).</summary>
public enum AilmentPoe2 { Ignite, Shock, Freeze, Chill, Bleed, Poison, Electrocute }

/// <summary>Damage split by type (<see cref="DamageType"/> order).</summary>
public readonly record struct DamagePoe2(double Physical, double Fire, double Cold, double Lightning, double Chaos)
{
    public double Total => Physical + Fire + Cold + Lightning + Chaos;

    public double this[DamageType t] => t switch
    {
        DamageType.Physical => Physical, DamageType.Fire => Fire, DamageType.Cold => Cold, DamageType.Lightning => Lightning, _ => Chaos,
    };

    public static DamagePoe2 Of(DamageType t, double value) => From(type => type == t ? value : 0);

    public static DamagePoe2 From(Func<DamageType, double> value) =>
        new(value(DamageType.Physical), value(DamageType.Fire), value(DamageType.Cold), value(DamageType.Lightning), value(DamageType.Chaos));

    public static readonly DamageType[] Types = [DamageType.Physical, DamageType.Fire, DamageType.Cold, DamageType.Lightning, DamageType.Chaos];
}

/// <summary>A support's "more" or "less" damage: <paramref name="Percent"/> (−35 less) on the damage of <paramref
/// name="Types"/> of skills in <paramref name="Scope"/>; with a <paramref name="Condition"/> only when the hit meets it
/// (<see cref="SupportsPoe2.Conditions"/>, or the stat's own name for the conditions the server does not know).</summary>
public sealed record DamageMore(int Percent, DamageTypeSet Types = DamageTypeSet.All, HitScopePoe2 Scope = HitScopePoe2.Any, string? Condition = null);

/// <summary>
/// The combined effect of the supports socketed in a skill gem (PORTING-POE2.md, wave 46 follow-up), as the server applies it.
/// Built by <see cref="SupportsPoe2.Modifiers"/> from the supports' stats (supports.json) or, without them, from gems.json's
/// <see cref="Poe2Gems.Support"/> values. Increases add up, "more" multiply (PoE's rules); percents are whole numbers.
/// The skills' code reads what it needs: the damage of a hit (<see cref="Apply"/>), the action time, the area, the
/// projectiles, the duration, the cooldown, the ailments, culling, leech, the minions.
/// </summary>
public sealed class SkillModifiers
{
    /// <summary>The supports applied, and the ones refused as incompatible (their rows).</summary>
    public List<int> Applied { get; } = [];
    public List<int> Refused { get; } = [];

    /// <summary>The skill's types (ActiveSkillTypes and the supports' added ones); empty when not known.</summary>
    public HashSet<string> SkillTypes { get; } = [];

    // Cost: the GEPL CostMultipliers (percent) times the supports' cost finals.
    public double CostMultiplier { get; set; } = 1;

    // Damage.
    public List<DamageMore> More { get; } = [];
    public Dictionary<(DamageType From, DamageType To), int> Conversion { get; } = [];
    /// <summary>Gained as extra damage: from a type (null: all the damage) to a type, in percent.</summary>
    public Dictionary<(DamageType? From, DamageType To), int> Gain { get; } = [];
    public DamageTypeSet NoDamage { get; set; }

    // Speed: attack and cast speed increases, skill speed and attack / cast speed "more".
    public double HitStunMore { get; set; } = 1;
    public int IgniteFasterPercent { get; set; }
    public double IgniteSpeed => Math.Max(0.01, 1 + IgniteFasterPercent / 100.0);

    public int AttackSpeedIncrease { get; set; }
    public int CastSpeedIncrease { get; set; }
    public double AttackSpeedMore { get; set; } = 1;
    public double CastSpeedMore { get; set; } = 1;

    // Projectiles.
    public int AdditionalProjectiles { get; set; }
    public int PierceChance { get; set; }
    public int Chains { get; set; }
    public bool Fork { get; set; }
    public int ProjectileSpeedIncrease { get; set; }
    public double ProjectileSpeedMore { get; set; } = 1;

    // Area.
    public int AreaIncrease { get; set; }
    public double AreaMore { get; set; } = 1;

    // Duration and cooldown.
    public int DurationIncrease { get; set; }
    public double DurationMore { get; set; } = 1;
    public int CooldownRecoveryIncrease { get; set; }
    public double CooldownRecoveryMore { get; set; } = 1;
    public int LimitAdded { get; set; }
    /// <summary>A cooldown the supports give the skill, in ms (Hourglass 10 s, Expanse 8 s); 0 none. Not enforced by the
    /// server yet: the skill's code checks it.</summary>
    public int AddedCooldownMs { get; set; }

    // Ailments: base chance added (percent), chance more, effect and duration increase / more, never.
    public Dictionary<AilmentPoe2, int> AilmentChance { get; } = [];
    public Dictionary<AilmentPoe2, double> AilmentChanceMore { get; } = [];
    public Dictionary<AilmentPoe2, int> AilmentEffectIncrease { get; } = [];
    public Dictionary<AilmentPoe2, double> AilmentEffectMore { get; } = [];
    public Dictionary<AilmentPoe2, int> AilmentDurationIncrease { get; } = [];
    public Dictionary<AilmentPoe2, double> AilmentDurationMore { get; } = [];
    public HashSet<AilmentPoe2> NeverInflicts { get; } = [];
    public int AdditionalPoisonStacks { get; set; }

    // Critical hits and accuracy.
    public double CriticalChanceMore { get; set; } = 1;
    public int CriticalChanceIncrease { get; set; }
    public bool CannotCrit { get; set; }
    public double AccuracyMore { get; set; } = 1;
    /// <summary>The accuracy multiplier against monsters within two metres of the player (Overreach: 80 % less).</summary>
    public double CloseAccuracyMore { get; set; } = 1;

    // Culling, recovery and leech.
    /// <summary>Culling Strike: against rare and unique enemies only (Culling Strike I), or all (Murderous Intent's empowered).</summary>
    public bool CullsRareOrUnique { get; set; }
    public bool CullsAll { get; set; }
    public int LifeOnCullPercent { get; set; }
    public int ManaOnCullPercent { get; set; }
    /// <summary>Leech of the physical attack damage, in 1/10000 (Life Leech I: 1200, 12 %).</summary>
    public int LifeLeechPermyriad { get; set; }
    public int ManaLeechPermyriad { get; set; }

    // Minions.
    public double MinionDamageMore { get; set; } = 1;
    public double MinionDamageTakenMore { get; set; } = 1;
    public double MinionLifeMore { get; set; } = 1;
    public int MinionLevelAdded { get; set; }

    /// <summary>The supports' stats the server does not apply (yet), by name, for the notes and the logs.</summary>
    public HashSet<string> Unapplied { get; } = [];

    /// <summary>Every stat of the applied supports, summed by name (supports.json), for the skills' own code to read a
    /// stat this class does not model (curse_effect_+%, the buffs a support grants ...).</summary>
    public Dictionary<string, int> Stats { get; } = [];

    /// <summary>A stat of the applied supports, summed (0 without it).</summary>
    public int Stat(string name) => Stats.GetValueOrDefault(name);

    /// <summary>Whether no support changed anything.</summary>
    public bool IsEmpty => Applied.Count == 0;

    /// <summary>A mana (or other) cost with the supports: base × the cost multipliers, rounded half away from zero.</summary>
    public int Cost(int baseCost) => (int)Math.Round(baseCost * CostMultiplier, MidpointRounding.AwayFromZero);

    /// <summary>The factor of the skill's action time (attack or cast): 1 / ((1 + increases) × more).</summary>
    public double ActionTimeMultiplier(bool attack) => attack
        ? 1 / (Math.Max(0.01, 1 + AttackSpeedIncrease / 100.0) * AttackSpeedMore)
        : 1 / (Math.Max(0.01, 1 + CastSpeedIncrease / 100.0) * CastSpeedMore);

    /// <summary>The factor of an area's radius: the area is a surface, so √((1 + increases) × more).</summary>
    public double RadiusMultiplier => Math.Sqrt(Math.Max(0, 1 + AreaIncrease / 100.0) * AreaMore);

    public double DurationMultiplier => Math.Max(0, 1 + DurationIncrease / 100.0) * DurationMore;

    /// <summary>The factor of a cooldown: 1 / ((1 + recovery increases) × more).</summary>
    public double CooldownMultiplier => 1 / (Math.Max(0.01, 1 + CooldownRecoveryIncrease / 100.0) * CooldownRecoveryMore);

    public double ProjectileSpeedMultiplier => Math.Max(0, 1 + ProjectileSpeedIncrease / 100.0) * ProjectileSpeedMore;

    /// <summary>An ailment's chance on a hit with the supports: (base + the added chance) × the chance more, in percent.</summary>
    public double AilmentChanceOf(AilmentPoe2 a, double basePercent = 0) =>
        NeverInflicts.Contains(a) ? 0 : (basePercent + AilmentChance.GetValueOrDefault(a)) * AilmentChanceMore.GetValueOrDefault(a, 1);

    public double AilmentEffectOf(AilmentPoe2 a) =>
        Math.Max(0, 1 + AilmentEffectIncrease.GetValueOrDefault(a) / 100.0) * AilmentEffectMore.GetValueOrDefault(a, 1)
            * (a == AilmentPoe2.Ignite ? IgniteSpeed : 1);

    public double AilmentDurationOf(AilmentPoe2 a) =>
        Math.Max(0, 1 + AilmentDurationIncrease.GetValueOrDefault(a) / 100.0) * AilmentDurationMore.GetValueOrDefault(a, 1)
            / (a == AilmentPoe2.Ignite ? IgniteSpeed : 1);

    /// <summary>Whether Culling Strike kills a monster of a rarity (0 normal, 1 magic, 2 rare, 3 unique) at this share of
    /// its life: PoE2's thresholds are 30 % normal, 20 % magic, 10 % rare, 5 % unique.</summary>
    public bool Culls(int rarity, double lifeFraction)
    {
        if (!CullsAll && !(CullsRareOrUnique && rarity >= 2)) return false;
        double threshold = rarity switch { 0 => 0.30, 1 => 0.20, 2 => 0.10, _ => 0.05 };
        return lifeFraction > 0 && lifeFraction <= threshold;
    }

    /// <summary>The scope of the supported skill, from its types (unknown: <see cref="HitScopePoe2.Any"/>, so only the
    /// supports' unscoped "more" apply).</summary>
    public HitScopePoe2 SkillScope =>
        (SkillTypes.Contains("Attack") ? HitScopePoe2.Attack : 0) | (SkillTypes.Contains("Spell") ? HitScopePoe2.Spell : 0)
        | (SkillTypes.Contains("Melee") ? HitScopePoe2.Melee : 0) | (SkillTypes.Contains("Projectile") ? HitScopePoe2.Projectile : 0)
        | (SkillTypes.Contains("Area") ? HitScopePoe2.Area : 0);

    /// <summary>The "more" factor for damage of a type, for a hit (or damage over time), with the conditions the hit
    /// meets (<see cref="SupportsPoe2.Conditions"/>).</summary>
    public double MoreFor(DamageType type, bool overTime = false, IReadOnlySet<string>? conditions = null)
    {
        var scope = SkillScope | (overTime ? HitScopePoe2.DamageOverTime : HitScopePoe2.Hit);
        double m = 1;
        foreach (var more in More)
        {
            if ((more.Types & DamageTypeSets.Flag(type)) == 0) continue;
            if ((more.Scope & scope) != more.Scope) continue;
            if (more.Condition is { } c && conditions?.Contains(c) != true) continue;
            m *= Math.Max(0, 1 + more.Percent / 100.0);
        }
        return m;
    }

    /// <summary>A hit's damage with the supports: conversion, then the gained damage (of the converted values), the
    /// types the supports remove, then each type's "more". <paramref name="conditions"/>: what the hit meets.</summary>
    public DamagePoe2 Apply(DamagePoe2 damage, bool overTime = false, IReadOnlySet<string>? conditions = null) =>
        ApplyObserved(damage, overTime, conditions, null);

    internal DamagePoe2 ApplyObserved(DamagePoe2 damage, bool overTime, IReadOnlySet<string>? conditions, Action<string, DamagePoe2>? observe)
    {
        var d = DamagePoe2.Types.ToDictionary(t => t, t => damage[t]);
        // Conversion: each source type's share, at most all of it.
        var converted = DamagePoe2.Types.ToDictionary(t => t, _ => 0.0);
        foreach (var from in DamagePoe2.Types)
        {
            var parts = Conversion.Where(c => c.Key.From == from).ToList();
            double total = parts.Sum(p => p.Value);
            if (total <= 0) continue;
            double scale = total > 100 ? 100 / total : 1;
            foreach (var p in parts) converted[p.Key.To] += d[from] * p.Value * scale / 100;
            d[from] *= 1 - Math.Min(100, total) / 100;
        }
        foreach (var t in DamagePoe2.Types) d[t] += converted[t];
        observe?.Invoke("converted", DamagePoe2.From(t => d[t]));
        // Gained as extra: of the damage after conversion.
        double all = d.Values.Sum();
        var gained = DamagePoe2.Types.ToDictionary(t => t, _ => 0.0);
        foreach (var ((from, to), percent) in Gain) gained[to] += (from is { } f ? d[f] : all) * percent / 100;
        foreach (var t in DamagePoe2.Types) d[t] += gained[t];
        observe?.Invoke("gained", DamagePoe2.From(t => d[t]));
        var result = DamagePoe2.From(t => (NoDamage & DamageTypeSets.Flag(t)) != 0 ? 0 : d[t] * MoreFor(t, overTime, conditions));
        observe?.Invoke("final", result);
        return result;
    }

    /// <summary>The damage factor of a skill whose damage is all of one type (a weapon's physical attack, a lightning
    /// spell): <see cref="Apply"/> of 1.</summary>
    public double DamageMultiplier(DamageType type, bool overTime = false, IReadOnlySet<string>? conditions = null) =>
        Apply(DamagePoe2.Of(type, 1), overTime, conditions).Total;
}

/// <summary>
/// PoE2's support gems on the server (PORTING-POE2.md, wave 46 follow-up): which skill a support can support (GrantedEffects
/// AllowedActiveSkillTypes / ExcludedActiveSkillTypes over the skill's ActiveSkillTypes and the other supports'
/// AddedActiveSkillTypes, as Path of Building evaluates them: postfix, a type pushes whether the skill has it, AND / OR /
/// NOT combine, any true left on the stack passes; the minion types count too unless IgnoreMinionTypes), and the
/// combined <see cref="SkillModifiers"/> of a gem's supports from their stats.
/// </summary>
public static class SupportsPoe2
{
    /// <summary>The hit conditions the server knows, as the conditional "more" stats name them.</summary>
    public static class Conditions
    {
        public const string TargetLowLife = "target_low_life", TargetFullLife = "target_full_life", UserLowLife = "user_low_life";
        public const string TargetFrozen = "target_frozen", TargetBleeding = "target_bleeding", TargetPoisoned = "target_poisoned";
        public const string TargetBlinded = "target_blinded", TargetIgnited = "target_ignited", PiercedEnemy = "pierced_enemy";
        public const string ForkedProjectile = "forked_projectile", ChainedHit = "chained_hit";
    }

    /// <summary>A postfix type expression over the skill's types (and its minions' types when given).</summary>
    public static bool Matches(IReadOnlyList<string> expression, IReadOnlySet<string> types, IReadOnlySet<string>? minionTypes = null)
    {
        var stack = new List<bool>();
        foreach (string t in expression)
        {
            switch (t)
            {
                case "OR" when stack.Count >= 2: { bool b = stack[^1]; stack.RemoveAt(stack.Count - 1); stack[^1] = stack[^1] || b; break; }
                case "AND" when stack.Count >= 2: { bool b = stack[^1]; stack.RemoveAt(stack.Count - 1); stack[^1] = stack[^1] && b; break; }
                case "NOT" when stack.Count >= 1: stack[^1] = !stack[^1]; break;
                case "OR" or "AND" or "NOT": break;
                default: stack.Add(types.Contains(t) || minionTypes?.Contains(t) == true); break;
            }
        }
        return stack.Any(b => b);
    }

    /// <summary>Whether a support can support a skill of these types: the allowed expression passes (an empty one always
    /// does) and the excluded one does not (an empty one never excludes).</summary>
    public static bool CanSupport(Poe2Supports.Support support, IReadOnlySet<string> types, IReadOnlySet<string>? minionTypes)
    {
        var all = support.Added.Count == 0 ? types : new HashSet<string>([.. types, .. support.Added]);
        if (support.Excluded.Count > 0 && Matches(support.Excluded, all)) return false;
        return support.Allowed.Count == 0 || Matches(support.Allowed, all, support.IgnoreMinionTypes ? null : minionTypes);
    }

    /// <summary>The supports of a skill gem that apply to it, in socket order: each one the skill (with the added types of
    /// the supports applied so far, repeated until no more join) can take, checked again against the final types. With
    /// no data for the skill or a support (an older supports.json, tests), that support is taken.</summary>
    public static IReadOnlyList<(Poe2Gems.Gem Gem, int Level)> Compatible(Poe2Gems.Gem skill, IEnumerable<(Poe2Gems.Gem Gem, int Level)> supports)
        => Resolve(skill, supports).Accepted;

    static (List<(Poe2Gems.Gem Gem, int Level)> Accepted, List<(Poe2Gems.Gem Gem, int Level)> Refused, HashSet<string> Types)
        Resolve(Poe2Gems.Gem skill, IEnumerable<(Poe2Gems.Gem Gem, int Level)> supports)
    {
        var list = supports.ToList();
        // The skill's types: supports.json's, else gems.json's effect types (K0's gems.py; no minion types there).
        var types = new HashSet<string>(skill.SkillData?.Types ?? skill.Effect.Types ?? []);
        var minions = new HashSet<string>(skill.SkillData?.MinionTypes ?? []);
        if (skill.SkillData is { CannotBeSupported: true }) return ([], list, types);
        if (skill.SkillData is null && skill.Effect.Types is not { Count: > 0 }) return (list, [], types);
        var accepted = new HashSet<int>();
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (accepted.Contains(i)) continue;
                if (list[i].Gem.SupportData is { } data && !CanSupport(data, types, minions)) continue;
                accepted.Add(i);
                types.UnionWith(list[i].Gem.SupportData?.Added ?? []);
                changed = true;
            }
        }
        var final = accepted.Where(i => list[i].Gem.SupportData is not { } d || CanSupport(d, types, minions)).ToHashSet();
        return ([.. list.Where((_, i) => final.Contains(i))], [.. list.Where((_, i) => !final.Contains(i))], types);
    }

    /// <summary>The combined modifiers of the supports socketed in a skill gem: the incompatible ones refused (<see
    /// cref="Compatible"/>), each other one's level stats (supports.json) or, without them, its gems.json values.</summary>
    public static SkillModifiers Modifiers(Poe2Gems.Gem skill, IEnumerable<(Poe2Gems.Gem Gem, int Level)>? supports)
    {
        var (accepted, refused, types) = Resolve(skill, supports ?? []);
        var m = new SkillModifiers();
        m.SkillTypes.UnionWith(types);
        m.Refused.AddRange(refused.Select(r => r.Gem.Row));
        foreach (var (gem, level) in accepted)
        {
            if (gem.SupportData?.At(level) is { } data)
            {
                m.CostMultiplier *= data.CostMultiplier / 100.0;
                foreach (var (stat, value) in data.Stats)
                {
                    m.Stats[stat] = m.Stats.GetValueOrDefault(stat) + value;
                    ApplyStat(m, stat, value);
                }
            }
            else if (gem.At(level)?.Combat?.Support is { } legacy) ApplyLegacy(m, legacy);
            else continue;
            m.Applied.Add(gem.Row);
        }
        return m;
    }

    /// <summary>The modifiers of gems.json's support values alone (no supports.json, no compatibility).</summary>
    public static SkillModifiers Modifiers(IEnumerable<Poe2Gems.Support> supports)
    {
        var m = new SkillModifiers();
        foreach (var s in supports) { ApplyLegacy(m, s); m.Applied.Add(0); }
        return m;
    }

    static void ApplyLegacy(SkillModifiers m, Poe2Gems.Support s)
    {
        m.CostMultiplier *= s.CostMultiplier / 100.0 * (100 + s.CostFinal) / 100.0;
        if (s.MoreDamage != 0) m.More.Add(new(s.MoreDamage));
        m.AreaIncrease += s.AreaIncrease;
    }

    static readonly (string Token, DamageTypeSet Types)[] TypeTokens =
    [
        ("non_chaos", DamageTypeSet.Physical | DamageTypeSet.Elemental),
        ("cold_and_lightning", DamageTypeSet.Cold | DamageTypeSet.Lightning), ("fire_and_lightning", DamageTypeSet.Fire | DamageTypeSet.Lightning),
        ("cold_and_fire", DamageTypeSet.Cold | DamageTypeSet.Fire), ("elemental", DamageTypeSet.Elemental),
        ("physical", DamageTypeSet.Physical), ("fire", DamageTypeSet.Fire), ("cold", DamageTypeSet.Cold),
        ("lightning", DamageTypeSet.Lightning), ("chaos", DamageTypeSet.Chaos),
    ];

    static readonly (string Token, string Condition)[] ConditionTokens =
    [
        ("vs_enemies_on_low_life", Conditions.TargetLowLife), ("while_on_low_life", Conditions.UserLowLife),
        ("against_full_life", Conditions.TargetFullLife), ("vs_enemies_on_full_life", Conditions.TargetFullLife),
        ("vs_frozen", Conditions.TargetFrozen), ("vs_bleeding", Conditions.TargetBleeding), ("vs_poisoned", Conditions.TargetPoisoned),
        ("vs_blinded", Conditions.TargetBlinded), ("vs_ignited", Conditions.TargetIgnited), ("if_pierced_enemy", Conditions.PiercedEnemy),
        ("forked_projectile", Conditions.ForkedProjectile), ("after_chaining", Conditions.ChainedHit),
    ];

    // Words that make a "damage_+%_final" stat conditional (the server applies it only when the hit says so).
    static readonly string[] ConditionalWords =
    [
        "_vs_", "_while_", "_if_", "_per_", "_from_", "_when_", "_with_", "_against_", "consume", "randomise", "repeat_use",
        "_each_", "recently", "detonation", "fuse", "perfect_timing", "combo", "enraged", "channelling", "offering",
        "command", "aftershock", "fissure", "hazard", "totem", "grenade", "shotgun", "spectral", "heralds", "echoing_cry",
        "momnetum", "momentum", "no_fear", "deliberation", "mobility", "minion_pact",
    ];

    static readonly Dictionary<string, AilmentPoe2> AilmentWords = new()
    {
        ["ignite"] = AilmentPoe2.Ignite, ["ignition"] = AilmentPoe2.Ignite, ["shock"] = AilmentPoe2.Shock, ["conduction"] = AilmentPoe2.Shock,
        ["freeze"] = AilmentPoe2.Freeze, ["chill"] = AilmentPoe2.Chill, ["bleed"] = AilmentPoe2.Bleed, ["poison"] = AilmentPoe2.Poison,
        ["electrocute"] = AilmentPoe2.Electrocute,
    };

    static AilmentPoe2? AilmentIn(string name)
    {
        foreach (var (word, a) in AilmentWords) if (name.Contains(word)) return a;
        return null;
    }

    static DamageType? TypeNamed(string s) => s switch
    {
        "physical" => DamageType.Physical, "fire" => DamageType.Fire, "cold" => DamageType.Cold,
        "lightning" => DamageType.Lightning, "chaos" => DamageType.Chaos, _ => null,
    };

    /// <summary>One support stat into the modifiers; the ones not known go to <see cref="SkillModifiers.Unapplied"/>.</summary>
    public static void ApplyStat(SkillModifiers m, string stat, int value)
    {
        double more = 1 + value / 100.0;
        switch (stat)
        {
            // Cost.
            case var s when s.StartsWith("support_") && s.EndsWith("cost_+%_final") && !s.Contains("spirit") && !s.Contains("life_cost"):
                m.CostMultiplier *= more; return;
            // Speed.
            case "attack_speed_+%": m.AttackSpeedIncrease += value; return;
            case "base_cast_speed_+%": m.CastSpeedIncrease += value; return;
            case var s when s.StartsWith("support_") && s.EndsWith("_skill_speed_+%_final") && !Conditional(s):
                m.AttackSpeedMore *= more; m.CastSpeedMore *= more; return;
            case var s when s.StartsWith("support_") && s.EndsWith("attack_speed_+%_final") && !Conditional(s) && !s.Contains("non_final"):
                m.AttackSpeedMore *= more; return;
            case var s when s.StartsWith("support_") && s.EndsWith("cast_speed_+%_final") && !Conditional(s):
                m.CastSpeedMore *= more; return;
            // Projectiles.
            case "number_of_additional_projectiles": m.AdditionalProjectiles += value; return;
            case "base_chance_to_pierce_%": m.PierceChance += value; return;
            case "always_pierce": m.PierceChance = Math.Max(m.PierceChance, 100); return;
            case "number_of_chains": m.Chains += value; return;
            case "projectiles_fork": m.Fork = value != 0; return;
            case var s when s.EndsWith("projectile_speed_+%_final"): m.ProjectileSpeedMore *= more; return;
            case "base_projectile_speed_+%" or "projectile_speed_+%": m.ProjectileSpeedIncrease += value; return;
            // Area.
            case "base_skill_area_of_effect_+%": m.AreaIncrease += value; return;
            case var s when s.StartsWith("support_") && s.EndsWith("area_of_effect_+%_final") && !Conditional(s) && !s.Contains("minion"):
                m.AreaMore *= more; return;
            // Duration, cooldown, limit.
            case "skill_effect_duration_+%" or "base_skill_effect_duration_+%": m.DurationIncrease += value; return;
            case var s when s.StartsWith("support_") && s.EndsWith("skill_effect_duration_+%_final") && !Conditional(s):
                m.DurationMore *= more; return;
            case var s when s.StartsWith("support_") && s.EndsWith("skill_effect_and_damaging_ailment_duration_+%_final"):
                m.DurationMore *= more;
                foreach (var a in new[] { AilmentPoe2.Ignite, AilmentPoe2.Bleed, AilmentPoe2.Poison }) MulAilment(m.AilmentDurationMore, a, more);
                return;
            case "base_cooldown_speed_+%" or "support_cooldown_reduction_cooldown_recovery_+%": m.CooldownRecoveryIncrease += value; return;
            case "base_cooldown_speed_+%_final": m.CooldownRecoveryMore *= more; return;
            case "base_limit_+": m.LimitAdded += value; return;
            case "support_hourglass_display_cooldown_time_ms": m.AddedCooldownMs = Math.Max(m.AddedCooldownMs, value); return;
            // Ailments.
            case "support_overpower_hit_damage_stun_multiplier_+%_final":
                m.HitStunMore *= Math.Max(0, more); return;
            // Faster burning compresses the same total damage into a shorter duration.
            case "faster_burn_%": m.IgniteFasterPercent += value; return;
            case "support_swift_affliction_damaging_ailment_effect_+%_final":
                foreach (var a in new[] { AilmentPoe2.Ignite, AilmentPoe2.Bleed, AilmentPoe2.Poison })
                    MulAilment(m.AilmentEffectMore, a, more);
                return;
            case "base_chance_to_inflict_bleeding_%": Add(m.AilmentChance, AilmentPoe2.Bleed, value); return;
            case "base_chance_to_poison_on_hit_%": Add(m.AilmentChance, AilmentPoe2.Poison, value); return;
            case "base_chance_to_ignite_%" or "base_chance_to_freeze_%" or "base_chance_to_shock_%":
                Add(m.AilmentChance, AilmentIn(stat)!.Value, value); return;
            case "number_of_additional_poison_stacks": m.AdditionalPoisonStacks += value; return;
            case "never_ignite": m.NeverInflicts.Add(AilmentPoe2.Ignite); return;
            case "never_shock": m.NeverInflicts.Add(AilmentPoe2.Shock); return;
            case "never_freeze": m.NeverInflicts.Add(AilmentPoe2.Freeze); return;
            case "cannot_cause_bleeding": m.NeverInflicts.Add(AilmentPoe2.Bleed); return;
            case "cannot_inflict_elemental_ailments" or "active_skill_never_freeze_shock_ignite":
                m.NeverInflicts.UnionWith([AilmentPoe2.Ignite, AilmentPoe2.Shock, AilmentPoe2.Freeze, AilmentPoe2.Chill, AilmentPoe2.Electrocute]); return;
            case var s when s.StartsWith("support_") && s.Contains("chance_to_") && s.EndsWith("_+%_final") && !Conditional(s) && AilmentIn(s) is { } a:
                MulAilment(m.AilmentChanceMore, a, more); return;
            case var s when s.StartsWith("support_ailment_cooldown_ailment_chance_+%_final"):
                foreach (var a in Enum.GetValues<AilmentPoe2>()) MulAilment(m.AilmentChanceMore, a, more);
                return;
            case "ignite_duration_+%" or "shock_duration_+%" or "freeze_duration_+%" or "chill_duration_+%" or "bleeding_duration_+%" or "poison_duration_+%":
                Add(m.AilmentDurationIncrease, AilmentIn(stat)!.Value, value); return;
            case var s when s.StartsWith("support_") && s.EndsWith("duration_+%_final") && !Conditional(s) && !s.Contains("on_self") && AilmentIn(s) is { } a:
                MulAilment(m.AilmentDurationMore, a, more); return;
            case "shock_effect_+%" or "chill_effect_+%" or "ignite_effect_+%":
                Add(m.AilmentEffectIncrease, AilmentIn(stat)!.Value, value); return;
            case var s when s.StartsWith("support_") && s.EndsWith("_effect_+%_final") && !Conditional(s) && AilmentIn(s) is { } a:
                MulAilment(m.AilmentEffectMore, a, more); return;
            // Critical hits, accuracy.
            case "global_cannot_crit": m.CannotCrit = true; return;
            case var s when s.StartsWith("support_") && s.EndsWith("critical_strike_chance_+%_final") && !Conditional(s):
                m.CriticalChanceMore *= more; return;
            case "critical_strike_chance_+%" or "base_critical_strike_chance_+%": m.CriticalChanceIncrease += value; return;
            case "support_reach_accuracy_within_2m_+%_final": m.CloseAccuracyMore *= more; return;
            case var s when s.StartsWith("support_") && s.Contains("accura") && s.EndsWith("_+%_final") && !Conditional(s):
                m.AccuracyMore *= more; return;
            // Culling, recovery, leech.
            case "support_culling_strike_vs_rare_or_unique_enemy": m.CullsRareOrUnique = true; return;
            case "support_empowered_culling_strike" or "culling_strike": m.CullsAll = true; return;
            case "recover_%_maximum_life_on_cull": m.LifeOnCullPercent += value; return;
            case "recover_%_maximum_mana_on_cull": m.ManaOnCullPercent += value; return;
            case "base_life_leech_from_physical_attack_damage_permyriad": m.LifeLeechPermyriad += value; return;
            case "base_mana_leech_from_physical_attack_damage_permyriad": m.ManaLeechPermyriad += value; return;
            // Minions.
            case var s when s.Contains("minion") && s.EndsWith("minion_damage_taken_+%_final"): m.MinionDamageTakenMore *= more; return;
            case var s when s.Contains("minion") && s.EndsWith("minion_damage_+%_final") && !Conditional(s): m.MinionDamageMore *= more; return;
            case var s when s.EndsWith("minion_life_+%_final") && !Conditional(s): m.MinionLifeMore *= more; return;
            case "supported_minion_skill_gem_level_+": m.MinionLevelAdded += value; return;
            // No damage of a type.
            case "deal_no_elemental_damage": m.NoDamage |= DamageTypeSet.Elemental; return;
            case "base_deal_no_chaos_damage": m.NoDamage |= DamageTypeSet.Chaos; return;
            case "deal_no_physical_damage" or "base_deal_no_physical_damage": m.NoDamage |= DamageTypeSet.Physical; return;
        }
        // Damage gained as extra: non_skill_base_all_damage_%_to_gain_as_fire, ..._physical_damage_%_to_gain_as_x.
        if (GainOrConvert(stat, "_to_gain_as_") is (var from, var to))
        {
            var key = (from, to);
            m.Gain[key] = m.Gain.GetValueOrDefault(key) + value;
            return;
        }
        if (GainOrConvert(stat, "_to_convert_to_") is ({ } source, var target))
        {
            var key = (source, target);
            m.Conversion[key] = m.Conversion.GetValueOrDefault(key) + value;
            return;
        }
        // More / less damage: "<head>damage[_<mid>]_+%_final[_<tail>]".
        if (MoreDamage.Match(stat) is { Success: true } match && !NotDamageMore.Any(stat.Contains))
        {
            string head = match.Groups["head"].Value, mid = match.Groups["mid"].Value;
            var scope = ScopeOf(head) | (mid.StartsWith("_over_time") ? HitScopePoe2.DamageOverTime : 0);
            m.More.Add(new(value, TypesOf(head), scope, ConditionOf(stat)));
            return;
        }
        m.Unapplied.Add(stat);
    }

    static readonly System.Text.RegularExpressions.Regex MoreDamage =
        new(@"^(?<head>.*?)damage(?<mid>_.*?)?_\+%_final(?<tail>.*)$", System.Text.RegularExpressions.RegexOptions.Compiled);

    // "damage_+%_final" stats that are not a more / less of the skill's damage (stun and freeze build-up, critical
    // damage, the minions' damage and damage taken, armour break).
    static readonly string[] NotDamageMore = ["multiplier", "critical", "minion", "taken", "armour_break"];

    static void Add(Dictionary<AilmentPoe2, int> d, AilmentPoe2 a, int v) => d[a] = d.GetValueOrDefault(a) + v;
    static void MulAilment(Dictionary<AilmentPoe2, double> d, AilmentPoe2 a, double f) => d[a] = d.GetValueOrDefault(a, 1) * f;

    static bool Conditional(string stat) => ConditionalWords.Any(stat.Contains) || !stat.EndsWith("_final");

    // "<..>_<from>_damage_%_to_gain_as_<to>" or "<..>_all_damage_..." (from null): the damage types, or null. A
    // conditional gain (..._to_gain_as_fire_with_attacks_vs_burning_enemies) names no type at its end: null.
    static (DamageType? From, DamageType To)? GainOrConvert(string stat, string marker)
    {
        int at = stat.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0 || TypeNamed(stat[(at + marker.Length)..]) is not { } to) return null;
        string head = stat[..at];
        if (!head.EndsWith("_damage_%")) return null;
        string before = head[..^"_damage_%".Length];
        string last = before[(before.LastIndexOf('_') + 1)..];
        if (last == "all") return (null, to);
        return TypeNamed(last) is { } from ? (from, to) : null;
    }

    static DamageTypeSet TypesOf(string head)
    {
        foreach (var (token, types) in TypeTokens)
            if (head.Contains(token + "_")) return types;
        return DamageTypeSet.All;
    }

    static HitScopePoe2 ScopeOf(string head)
    {
        var scope = HitScopePoe2.Any;
        if (head.EndsWith("attack_") || head.Contains("_attack_skills_")) scope |= HitScopePoe2.Attack;
        if (head.EndsWith("spell_")) scope |= HitScopePoe2.Spell;
        if (head.Contains("melee_")) scope |= HitScopePoe2.Melee;
        if (head.EndsWith("projectile_")) scope |= HitScopePoe2.Projectile;
        if (head.EndsWith("area_")) scope |= HitScopePoe2.Area;
        if (head.EndsWith("hit_")) scope |= HitScopePoe2.Hit;
        if (head.EndsWith("over_time_") || head.Contains("_over_time_")) scope |= HitScopePoe2.DamageOverTime;
        return scope;
    }

    static string? ConditionOf(string stat)
    {
        foreach (var (token, condition) in ConditionTokens) if (stat.Contains(token)) return condition;
        return Conditional(stat) ? stat : null;
    }
}
