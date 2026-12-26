using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// One use of a skill as the skill engine hands it to a behaviour (K0, <c>skills/K0-engine.md</c>): which skill, its
/// gem's data at the gem's level with its supports applied, where it was aimed and when its action runs.
/// </summary>
/// <param name="SkillId">The Actor skill id the client used (0x1a5).</param>
/// <param name="Key">The registry key it was found under: its ActiveSkills Id (<c>spark</c>), else its GrantedEffects Id.</param>
/// <param name="Gem">The socketed gem behind the skill (null for a weapon's or a class's skill); <paramref name="Level"/>
/// its level.</param>
/// <param name="Effect">The granted effect's data (cast time, ActiveSkillTypes, stat sets), the gem's or null.</param>
/// <param name="Combat">The gem level's values with its supports' cost, more damage and area applied
/// (<see cref="InstanceGemsPoe2.Supported"/>); null without a gem.</param>
/// <param name="Weapon">The main hand's attack values the skill carries (null for a skill without them).</param>
/// <param name="Target">The object the use names (0x1a5 option 0x08), <paramref name="Monster"/> its index when it is a
/// live monster of the area.</param>
/// <param name="From">The player's cell when the use arrives; <paramref name="Aim"/> the aimed cell relative to it.</param>
/// <param name="Start">When the action starts (after the action in progress), <paramref name="Seconds"/> how long it
/// takes (the cast or attack time, <see cref="InstanceSessionPoe2.ActionSeconds"/>).</param>
/// <param name="Repeat">A held use's next action (<see cref="SkillBehaviourPoe2.Held"/>), not a new press.</param>
/// <param name="DamageMore">Supports' damage multiplier beyond <paramref name="Combat"/> (a support behaviour's
/// <see cref="SupportBehaviourPoe2.Cast"/> sets it), <paramref name="AreaMore"/> a radius multiplier and
/// <paramref name="ExtraProjectiles"/> added projectiles.</param>
public sealed record SkillCastPoe2(uint SkillId, string Key, GrantedSkillPoe2 Skill, Poe2Gems.Gem? Gem, int Level,
    Poe2Gems.Effect? Effect, Poe2Gems.Combat? Combat, IReadOnlyList<(Poe2Gems.Gem Gem, int Level)> Supports,
    AttackPoe2? Weapon, ushort Flags, uint? Target, int? Monster, (int X, int Y) From, (int X, int Y) Aim,
    double Now, double Start, double Seconds, bool Repeat = false,
    double DamageMore = 1, double AreaMore = 1, int ExtraProjectiles = 0)
{
    // The generic damage projection is useful to scalar behaviours. Spells have actual rolled
    // damage types, so they apply the captured modifiers to those rolls instead of the projection.
    internal SkillModifiers? ResolvedSupports { get; init; }
    internal double? DamageBeforeProjection { get; init; }

    /// <summary>The aimed cell (absolute).</summary>
    public (int X, int Y) AimCell => (From.X + Aim.X, From.Y + Aim.Y);

    /// <summary>The unit direction of the aim, (0, 1) for an aim at the player's own cell.</summary>
    public (double X, double Y) Direction
    {
        get
        {
            double length = Math.Sqrt((double)Aim.X * Aim.X + (double)Aim.Y * Aim.Y);
            return length == 0 ? (0, 1) : (Aim.X / length, Aim.Y / length);
        }
    }

    /// <summary>Whether the skill has an ActiveSkillTypes entry (Spell, Attack, Projectile, Area, Nova, Channel ...).</summary>
    public bool Is(string type) => Effect?.Is(type) == true;

    /// <summary>The level's values of the i-th stat set (0 the main one), null when the level has none.</summary>
    public Poe2Gems.LevelSet? LevelSet(int set = 0) => Combat?.Sets?.FirstOrDefault(s => s.Set == set);

    /// <summary>A stat of the i-th stat set: the set's constant value plus the level's (a stat can have both: Frost
    /// Bomb's radius is a constant with a per-level addition; the level's value alone gave it 0 at level 1), else
    /// <paramref name="fallback"/> when the set has neither.</summary>
    public int Stat(string name, int set = 0, int fallback = 0)
    {
        int v = 0, c = 0;
        bool hasLevel = LevelSet(set) is { } level && level.Stats.TryGetValue(name, out v);
        bool hasConstant = Effect?.Sets is { } sets && set < sets.Count && sets[set].Stats.TryGetValue(name, out c);
        return hasLevel || hasConstant ? v + c : fallback;
    }

    /// <summary>Whether the i-th stat set has the implicit flag (base_is_projectile, always_pierce, is_area_damage ...).</summary>
    public bool Flag(string name, int set = 0) => Effect?.Sets is { } sets && set < sets.Count && sets[set].Flags.Contains(name);

    /// <summary>The i-th set's resolved base damage summed over its elements, times <see cref="DamageMore"/>; (0, 0)
    /// without any (an attack: see <see cref="AttackDamage"/>).</summary>
    public (int Min, int Max) SpellDamage(int set = 0)
    {
        if (LevelSet(set) is not { Damage.Count: > 0 } s) return (0, 0);
        int min = s.Damage.Values.Sum(d => d.Min), max = s.Damage.Values.Sum(d => d.Max);
        return ((int)Math.Round(min * DamageMore), (int)Math.Round(Math.Max(min, max) * DamageMore));
    }

    /// <summary>The weapon hit scaled by the i-th set's BaseMultiplier (1/10000) and <see cref="DamageMore"/>; with no
    /// level set, by the gem's first hit's multiplier (<see cref="Poe2Gems.Combat.Hits"/>, supports applied).</summary>
    public (int Min, int Max) AttackDamage(int set = 0) =>
        WeaponDamage(LevelSet(set)?.Multiplier ?? (Combat?.Hits is { Count: > 0 } h ? h[Math.Min(set, h.Count - 1)].Multiplier : 0));

    /// <summary>The weapon hit scaled by the i-th of the gem's hits (<see cref="Poe2Gems.Combat.Hits"/>) and
    /// <see cref="DamageMore"/>. The hits are not the stat sets: Sandblast's first set deals no damage.</summary>
    public (int Min, int Max) AttackHit(int hit) =>
        WeaponDamage(Combat?.Hits is { } h && hit < h.Count ? h[hit].Multiplier : 0);

    private (int Min, int Max) WeaponDamage(int multiplier)
    {
        if (Weapon is not { } w) return (0, 0);
        double scale = (10_000 + multiplier) / 10_000.0 * DamageMore;
        return ((int)Math.Round(w.MinimumDamage * scale, MidpointRounding.AwayFromZero),
            (int)Math.Round(Math.Max(w.MinimumDamage, w.MaximumDamage) * scale, MidpointRounding.AwayFromZero));
    }

    /// <summary>The hit's damage range: the spell damage when the set has any, else the attack damage.</summary>
    public (int Min, int Max) HitDamage(int set = 0) => SpellDamage(set) is { Max: > 0 } spell ? spell : AttackDamage(set);

    /// <summary>A radius stat of the i-th set in cells (<see cref="InstanceSessionPoe2.AreaCells"/>), times
    /// <see cref="AreaMore"/> and the supports' area (<see cref="Poe2Gems.Support.AreaIncrease"/> as √(1 + %)).</summary>
    public double RadiusCells(int set = 0, string stat = "active_skill_base_area_of_effect_radius", int fallbackUnits = 0)
    {
        int area = Supports.Select(s => s.Gem.At(s.Level)?.Combat?.Support?.AreaIncrease ?? 0).Sum();
        return InstanceSessionPoe2.AreaCells(Stat(stat, set, fallbackUnits)) * Math.Sqrt(Math.Max(0, 100 + area) / 100.0) * AreaMore;
    }

    /// <summary>base_number_of_projectiles of the i-th set (1 without), plus <see cref="ExtraProjectiles"/>.</summary>
    public int Projectiles(int set = 0) => Math.Max(1, Stat("base_number_of_projectiles", set, 1) + ExtraProjectiles);

    /// <summary>base_skill_effect_duration of the i-th set in seconds, <paramref name="fallback"/> without.</summary>
    public double DurationSeconds(int set = 0, double fallback = 0) =>
        Stat("base_skill_effect_duration", set) is > 0 and var ms ? ms / 1000.0 : fallback;

    /// <summary>The supports' GrantedEffects Ids (what <see cref="SupportBehaviourPoe2"/>s are registered under).</summary>
    public IEnumerable<string> SupportIds => Supports.Select(s => s.Gem.Effect.Id);
}

/// <summary>
/// What a skill does (K0's registry, <c>skills/K0-engine.md</c>): <see cref="Use"/> runs once the engine has accepted a
/// use (cost paid, cooldown free, the action's time set) and returns what to send at once; later effects go through the
/// session's scheduler (<c>Schedule</c>) and its helpers. Register one with
/// <see cref="SkillRegistryPoe2.Add"/> in your category's partial method.
/// </summary>
public sealed record SkillBehaviourPoe2(Func<InstanceSessionPoe2, SkillCastPoe2, IEnumerable<byte[]>> Use)
{
    /// <summary>A held button repeats the skill each time its action ends (the client sends one 0x1a5 and waits for the
    /// server in lockstep): spells and attacks that are spammed (Spark, Lightning Arrow ...).</summary>
    public bool Held { get; init; } = true;

    /// <summary>Walking keeps the hold (ActiveSkillTypes UsableWhileMoving; Chaos Bolt, Spark ...): a direction move does
    /// not end it. Null: from the skill's types.</summary>
    public bool? WhileMoving { get; init; }

    /// <summary>The engine echoes the use with 0x1c8 (the client plays the action from it). False for a behaviour that
    /// sends its own or none (an instant skill).</summary>
    public bool Echo { get; init; } = true;

    /// <summary>The action's time in seconds instead of <see cref="InstanceSessionPoe2.ActionSeconds"/>.</summary>
    public Func<SkillCastPoe2, double>? Seconds { get; init; }

    /// <summary>A re-aim (C→S 0x1a8) of the held skill: a channelled skill steers here. Its messages go out at once.</summary>
    public Func<InstanceSessionPoe2, SkillCastPoe2, IEnumerable<byte[]>>? ReAim { get; init; }

    /// <summary>The button let go (C→S 0x1ac, also after a plain click): a channelled skill's release.</summary>
    public Func<InstanceSessionPoe2, SkillCastPoe2, IEnumerable<byte[]>>? Release { get; init; }
}

/// <summary>What a support gem does to the skills it supports, beyond <see cref="Poe2Gems.Support"/>'s cost, damage
/// and area (K4): registered under the support's GrantedEffects Id with <see cref="SkillRegistryPoe2.AddSupport"/>.</summary>
public sealed record SupportBehaviourPoe2
{
    /// <summary>Changes a use before it runs (more projectiles, a multiplier, a changed aim). Gets the support gem and
    /// its level.</summary>
    public Func<SkillCastPoe2, Poe2Gems.Gem, int, SkillCastPoe2>? Cast { get; init; }

    /// <summary>Changes a hit's damage roll on a monster before it lands: (cast, monster index, damage) → damage.</summary>
    public Func<SkillCastPoe2, int, int, int>? Damage { get; init; }

    /// <summary>After a hit of the supported skill landed on a monster (index, damage dealt): more messages (an
    /// ailment's buff, a secondary hit through the session's helpers).</summary>
    public Func<InstanceSessionPoe2, SkillCastPoe2, int, int, double, IEnumerable<byte[]>>? Hit { get; init; }
}

/// <summary>The skill behaviours by key (ActiveSkills Id, or GrantedEffects Id for a skill without one) and the support
/// behaviours by GrantedEffects Id. Each category fills it in its own partial method (InstanceSessionPoe2.SkillEngine.cs).</summary>
public sealed class SkillRegistryPoe2
{
    readonly Dictionary<string, SkillBehaviourPoe2> _skills = new(StringComparer.Ordinal);
    readonly Dictionary<string, SupportBehaviourPoe2> _supports = new(StringComparer.Ordinal);

    /// <summary>Adds a skill's behaviour; a key added twice throws (two categories claiming one skill).</summary>
    public SkillRegistryPoe2 Add(string key, SkillBehaviourPoe2 behaviour)
    {
        if (!_skills.TryAdd(key, behaviour)) throw new InvalidOperationException($"skill behaviour '{key}' registered twice");
        return this;
    }

    /// <summary>The same behaviour under several keys.</summary>
    public SkillRegistryPoe2 Add(IEnumerable<string> keys, SkillBehaviourPoe2 behaviour)
    {
        foreach (var key in keys) Add(key, behaviour);
        return this;
    }

    public SkillRegistryPoe2 AddSupport(string effectId, SupportBehaviourPoe2 behaviour)
    {
        if (!_supports.TryAdd(effectId, behaviour)) throw new InvalidOperationException($"support behaviour '{effectId}' registered twice");
        return this;
    }

    public SkillBehaviourPoe2? Find(string? key) => key is not null && _skills.TryGetValue(key, out var b) ? b : null;
    public SupportBehaviourPoe2? FindSupport(string? effectId) => effectId is not null && _supports.TryGetValue(effectId, out var b) ? b : null;
    public IEnumerable<string> SkillKeys => _skills.Keys;
    public IEnumerable<string> SupportKeys => _supports.Keys;
}
