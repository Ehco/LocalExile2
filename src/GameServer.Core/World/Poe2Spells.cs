namespace GameServer.Core.World;

/// <summary>The damage types of PoE (DamageTypes order): the bit 1 &lt;&lt; type of an action hit's flags.</summary>
public enum Poe2DamageType { Physical = 0, Fire = 1, Cold = 2, Lightning = 3, Chaos = 4 }

/// <summary>How the server plays a spell (PORTING-POE2.md, wave 62). Chosen from the effect (<see
/// cref="Poe2Spells.KindOverrides"/>) or else from its ActiveSkillTypes.</summary>
public enum SpellKind
{
    /// <summary>No server behaviour: buffs, curses, minions, warcries (other agents' work) and spells without damage.</summary>
    None,
    /// <summary>Projectiles fly from the player towards the aim and hit the first monster on their way (or every one,
    /// piercing); an explosion part bursts where they stop (Spark, Firebolt, Fireball, Frostbolt, Freezing Shards).</summary>
    Projectile,
    /// <summary>A hit at the aim, after a delay for some (Lightning Bolt, Bone Blast, Comet, Frost Bomb, Hexblast).</summary>
    Area,
    /// <summary>A hit round the player (Ice Nova, Bone Cage, Enervating Nova).</summary>
    Nova,
    /// <summary>A beam that strikes the monster nearest the aim, then jumps to the nearest others (Arc).</summary>
    Chain,
    /// <summary>A ground effect at the aim that burns the monsters in it for its duration (Flame Wall).</summary>
    Ground,
    /// <summary>A storm at the aim whose bolts strike random monsters in its radius for its duration (Firestorm,
    /// Thunderstorm, Icestorm).</summary>
    Storm,
    /// <summary>An orb at the aim that pulses (Solar Orb) or strikes with chaining bolts (Orb of Storms) for its duration.</summary>
    Orb,
    /// <summary>Held: hits in a cone in front of the player each cast while the button is held (Incinerate, Flameblast).</summary>
    Channel,
    /// <summary>A hit in an area at the aim that leaves a damage over time on each monster hit, passed on when it dies
    /// (Contagion).</summary>
    Contagion,
    /// <summary>A bomb on the monster nearest the aim that explodes round it when its duration ends (Living Bomb).</summary>
    Bomb,
    /// <summary>The player moves to the aim and strikes round the place it arrives at (Lightning Warp).</summary>
    Travel,
}

/// <summary>A hit's damage of one type, in [Minimum, Maximum].</summary>
public sealed record SpellDamage(Poe2DamageType Type, int Minimum, int Maximum);

/// <summary>One part of a spell at a level, its constant and added stats merged: what it hits for, burns for and how
/// far and how long it reaches. Radii are in the stats' units, which the server takes as cells (a radius of 10 is
/// one metre; a cell is 250/23 world units, about a tenth of a metre).</summary>
public sealed record SpellPayload(string Id, IReadOnlySet<string> Flags, IReadOnlyDictionary<string, int> Stats,
    IReadOnlyList<SpellDamage> Hit, IReadOnlyList<(Poe2DamageType Type, double PerSecond)> Dot)
{
    public int Stat(string name, int fallback = 0) => Stats.TryGetValue(name, out int v) ? v : fallback;
    public bool Has(string flag) => Flags.Contains(flag);
    public int SpellCrit { get; init; } // Hundredths of a percent, per level and payload.
    public bool Damaging => Hit.Count > 0 || Dot.Count > 0;
    public int Radius => Stat("active_skill_base_area_of_effect_radius");
    public int SecondaryRadius => Stat("active_skill_base_secondary_area_of_effect_radius");
    public int DurationMs => Stat("base_skill_effect_duration");
    public int Projectiles => Stat("base_number_of_projectiles", 1);
    public int Chains => Stat("number_of_chains");
}

/// <summary>A spell as the server plays it at one gem level: its kind, cast time, cooldown and parts.</summary>
public sealed record SpellDef(string EffectId, SpellKind Kind, IReadOnlySet<string> Types, int CastMs, int CooldownMs, int Uses,
    IReadOnlyList<SpellPayload> Parts)
{
    /// <summary>The part that deals the spell's main hit: the first with damage that is not an explosion, an infused
    /// variant or a secondary part, else the first with damage.</summary>
    public SpellPayload? Main => Parts.FirstOrDefault(p => p.Hit.Count > 0 && !Poe2Spells.IsSidePart(p.Id))
        ?? Parts.FirstOrDefault(p => p.Damaging && !Poe2Spells.IsInfused(p.Id));

    /// <summary>The first part (the effect's StatSet): its constant stats hold the spell's radii and durations even when
    /// it deals no damage itself.</summary>
    public SpellPayload First => Parts[0];

    /// <summary>The explosion part (Firebolt, Fireball, Frostbolt), or null.</summary>
    public SpellPayload? Explosion => Parts.FirstOrDefault(p => p.Id.Contains("Explosion", StringComparison.Ordinal) && !Poe2Spells.IsInfused(p.Id));

    /// <summary>The secondary projectiles (Fireball's twelve from the explosion), or null.</summary>
    public SpellPayload? Secondary => Parts.FirstOrDefault(p => p.Id.Contains("SecondaryProjectile", StringComparison.Ordinal));

    /// <summary>A part with a damage over time (Essence Drain's, Flame Wall's burn), or null.</summary>
    public SpellPayload? DotPart => Parts.FirstOrDefault(p => p.Dot.Count > 0 && !Poe2Spells.IsInfused(p.Id));

    /// <summary>The cast time: base_spell_cast_time_ms of the main set when set, else CastTime, plus total_cast_time_+_ms.</summary>
    public int CastTimeMs => Math.Max(1, (First.Stat("base_spell_cast_time_ms") is int over and > 0 ? over : CastMs) + First.Stat("total_cast_time_+_ms"));
}

/// <summary>
/// PoE2's player spells as the server plays them (PORTING-POE2.md, wave 62), from the "spell" values of gems.json
/// (scripts/re/poe2/gems.py). <see cref="Resolve"/> gives a gem level's <see cref="SpellDef"/>; the session's spell engine
/// (InstanceSessionPoe2.Spells.cs) casts it.
/// </summary>
public static class Poe2Spells
{
    /// <summary>Spells whose ActiveSkillTypes alone do not say how they play.</summary>
    public static readonly IReadOnlyDictionary<string, SpellKind> KindOverrides = new Dictionary<string, SpellKind>
    {
        ["ArcPlayer"] = SpellKind.Chain,
        ["OrbOfStormsPlayer"] = SpellKind.Orb,
        ["SolarOrbPlayer"] = SpellKind.Orb,
        ["IncineratePlayer"] = SpellKind.Channel,
        ["FlameblastPlayer"] = SpellKind.Channel,
        ["ContagionPlayer"] = SpellKind.Contagion,
        ["LivingBombPlayer"] = SpellKind.Bomb,
        ["FlameWallPlayer"] = SpellKind.Ground,
        ["FirestormPlayer"] = SpellKind.Storm,
        ["IcestormPlayer"] = SpellKind.Storm,
        ["ThunderstormPlayer"] = SpellKind.Storm,
        ["FrostBombPlayer"] = SpellKind.Area,
        ["LightningWarpPlayer"] = SpellKind.Travel,
        ["BonestormPlayer"] = SpellKind.Projectile,
        ["BallLightningPlayer"] = SpellKind.Projectile,
        ["ExsanguinatePlayer"] = SpellKind.Chain,
        ["BoneCagePlayer"] = SpellKind.Nova,
        ["VolcanoPlayer"] = SpellKind.Area,
    };

    /// <summary>The projectile speeds (Projectiles ProjectileSpeed, world units per second) of the spells whose
    /// projectile is known by name; <see cref="DefaultProjectileSpeed"/> for the others.</summary>
    public static readonly IReadOnlyDictionary<string, int> ProjectileSpeeds = new Dictionary<string, int>
    {
        ["SparkPlayer"] = 1000,                // Metadata/Projectiles/Spark
        ["FireballPlayer"] = 1040,             // Metadata/Projectiles/Fireball
        ["FrostboltPlayer"] = 300,             // Metadata/Projectiles/FrostBolt
        ["BallLightningPlayer"] = 400,         // Metadata/Projectiles/BallLightningPlayer
        ["BonestormPlayer"] = 2700,            // Metadata/Projectiles/BoneSpikePlayer
        ["FireboltPlayer"] = 1040,             // as Fireball's (Firebolt's projectile is not found by name)
        ["FrostDartsPlayer"] = 2000,           // Metadata/Projectiles/FrostDarts
        // Attack gems whose projectile row carries the effect's name (InstanceSessionPoe2.Attacks.cs).
        ["LightningArrowPlayer"] = 5400,       // Metadata/Projectiles/LightningArrow
        ["PoisonBurstArrowPlayer"] = 3260,     // Metadata/Projectiles/PoisonBurstArrow
        ["LightningSpearPlayer"] = 2500,       // Metadata/Projectiles/LightningSpear
        ["ExplosiveGrenadePlayer"] = 800,      // Metadata/Projectiles/ExplosiveGrenade
        ["FlashGrenadePlayer"] = 800,          // Metadata/Projectiles/FlashGrenade
    };

    /// <summary>A projectile speed for the spells not in <see cref="ProjectileSpeeds"/> (world units per second; ours).</summary>
    public const int DefaultProjectileSpeed = 1500;

    /// <summary>A Projectiles.datc64 row's collision values: CollisionRadius (+0x3d, the projectile's Positioned
    /// object_size, written by the clone 0x141b2bcf2), UseTargetLocation (+0x3c, the action's vtable +0xa88,
    /// 0x141b22010: a fan aims at the target's distance instead of 150 units) and CollisionCandidateRadius (+0x5b: the
    /// width of the release's corridor for a skill that checks for targets between the caster and the spawn,
    /// 0x141b1a4b5).</summary>
    public sealed record ProjectileRow(string Id, int CollisionRadius, bool UseTargetLocation, int CandidateRadius);

    /// <summary>The Projectiles rows of the spells whose projectile is known by name (as <see cref="ProjectileSpeeds"/>).</summary>
    public static readonly IReadOnlyDictionary<string, ProjectileRow> ProjectileRows = new Dictionary<string, ProjectileRow>
    {
        ["SparkPlayer"] = new("Metadata/Projectiles/Spark", 1, true, 2),                    // row 17
        ["FireballPlayer"] = new("Metadata/Projectiles/Fireball", 2, false, 2),             // row 0
        ["FrostboltPlayer"] = new("Metadata/Projectiles/FrostBolt", 2, false, 4),           // row 207
        ["BallLightningPlayer"] = new("Metadata/Projectiles/BallLightningPlayer", 2, false, 2), // row 111
        ["BonestormPlayer"] = new("Metadata/Projectiles/BoneSpikePlayer", 2, false, 2),     // row 1667
        ["FrostDartsPlayer"] = new("Metadata/Projectiles/FrostDarts", 2, false, 2),         // row 1961
        // Attack gems whose projectile row carries the effect's name (the attacks' release, InstanceSessionPoe2.Attacks.cs).
        ["LightningArrowPlayer"] = new("Metadata/Projectiles/LightningArrow", 1, false, 1),       // row 73
        ["PoisonBurstArrowPlayer"] = new("Metadata/Projectiles/PoisonBurstArrow", 1, false, 1),   // row 1676
        ["LightningSpearPlayer"] = new("Metadata/Projectiles/LightningSpear", 2, true, 3),        // row 1110
        ["ExplosiveGrenadePlayer"] = new("Metadata/Projectiles/ExplosiveGrenade", 2, false, 2),   // row 1608
        ["FlashGrenadePlayer"] = new("Metadata/Projectiles/FlashGrenade", 2, false, 2),           // row 1613
    };

    /// <summary>The collision radius of a projectile whose Projectiles row is not known: the object_size of
    /// Metadata/Projectiles/Projectile.ot (Positioned, 1), which every player projectile row inherits; the row's own
    /// CollisionRadius replaces it on the client, so for these spells it is not derived.</summary>
    public const int BaseProjectileCollisionRadius = 1;

    /// <summary>The cast range of a spell aimed at the ground and of a projectile without projectile_maximum_range_override
    /// (cells; ours).</summary>
    public const int DefaultRange = 70;

    public static bool IsInfused(string partId) => partId.Contains("Infus", StringComparison.Ordinal);

    /// <summary>Explosions, secondary projectiles, ground effects and infused variants: parts that follow the main hit.</summary>
    public static bool IsSidePart(string partId) => IsInfused(partId) || partId.Contains("Explosion", StringComparison.Ordinal)
        || partId.Contains("Explode", StringComparison.Ordinal) || partId.Contains("Secondary", StringComparison.Ordinal)
        || partId.Contains("Ground", StringComparison.Ordinal) || partId.Contains("Dot", StringComparison.Ordinal)
        || partId.Contains("Mortar", StringComparison.Ordinal) || partId.Contains("Aura", StringComparison.Ordinal)
        || partId.Contains("Buff", StringComparison.Ordinal) || partId.Contains("Lingering", StringComparison.Ordinal);

    /// <summary>How a spell plays: <see cref="KindOverrides"/>, else from its types (Channel, a projectile, Chains,
    /// Nova, Orb, Storm, Wall, Area); <see cref="SpellKind.None"/> for buffs, curses, minions and spells without damage.</summary>
    public static SpellKind KindOf(string effectId, IReadOnlySet<string> types, IReadOnlyList<SpellPayload> parts)
    {
        if (KindOverrides.TryGetValue(effectId, out var kind)) return kind;
        if (!parts.Any(p => p.Damaging && !IsInfused(p.Id))) return SpellKind.None;
        if (types.Contains("Minion") || types.Contains("AppliesCurse") || types.Contains("Buff") || types.Contains("Triggered")) return SpellKind.None;
        if (types.Contains("Channel")) return SpellKind.Channel;
        if (types.Contains("Projectile") && parts[0].Has("base_is_projectile")) return SpellKind.Projectile;
        if (types.Contains("Chains")) return SpellKind.Chain;
        if (types.Contains("Nova")) return SpellKind.Nova;
        if (types.Contains("Orb")) return SpellKind.Orb;
        if (types.Contains("Storm")) return SpellKind.Storm;
        if (types.Contains("Wall")) return SpellKind.Ground;
        if (types.Contains("Area")) return SpellKind.Area;
        // A damaging spell of no shape strikes the monster aimed at (Power Siphon): a chain without jumps.
        return types.Contains("Damage") ? SpellKind.Chain : SpellKind.None;
    }

    /// <summary>The spell of a granted effect at a gem level's values (gems.json, K0's <see cref="Poe2Gems.Effect.Sets"/>
    /// and <see cref="Poe2Gems.Combat.Sets"/>), or null when the effect is no spell or has no stat sets.</summary>
    public static SpellDef? Resolve(Poe2Gems.Effect effect, Poe2Gems.Combat? combat)
    {
        if (!effect.Is("Spell") || effect.Sets is not { Count: > 0 } sets) return null;
        var parts = new List<SpellPayload>();
        for (int i = 0; i < sets.Count; i++)
        {
            var level = combat?.Sets?.FirstOrDefault(s => s.Set == i);
            var stats = new Dictionary<string, int>(sets[i].Stats);
            // A stat in both adds up: Frost Bomb's radius is 24 + 0 at level 1 and 24 + 7 at level 20.
            foreach (var (k, v) in level?.Stats ?? new Dictionary<string, int>()) stats[k] = stats.GetValueOrDefault(k) + v;
            parts.Add(Payload(sets[i].Id, sets[i].Flags.ToHashSet(), stats,
                level?.Damage ?? new Dictionary<string, (int Min, int Max)>(), level?.Dot ?? new Dictionary<string, int>())
                with { SpellCrit = level?.SpellCrit ?? 0 });
        }
        var types = (effect.Types ?? []).ToHashSet();
        return new SpellDef(effect.Id, KindOf(effect.Id, types, parts), types, effect.CastMs, combat?.CooldownMs ?? 0, combat?.Uses ?? 0, parts);
    }

    /// <summary>The spell of a gem at a level (<see cref="Resolve(Poe2Gems.Effect, Poe2Gems.Combat?)"/>).</summary>
    public static SpellDef? Resolve(Poe2Gems.Gem gem, int level) => Resolve(gem.Effect, gem.At(level)?.Combat);

    static readonly (string Name, Poe2DamageType Type)[] TypeNames =
        [("physical", Poe2DamageType.Physical), ("fire", Poe2DamageType.Fire), ("cold", Poe2DamageType.Cold), ("lightning", Poe2DamageType.Lightning), ("chaos", Poe2DamageType.Chaos)];

    /// <summary>A part's values: its hit from the level's resolved damage by element (physical, fire, cold, lightning,
    /// chaos: [min, max]) and its damage over time by element (per minute; per second here).</summary>
    public static SpellPayload Payload(string id, IReadOnlySet<string> flags, IReadOnlyDictionary<string, int> stats,
        IReadOnlyDictionary<string, (int Min, int Max)> damage, IReadOnlyDictionary<string, int> dot)
    {
        var hit = new List<SpellDamage>();
        var dots = new List<(Poe2DamageType, double)>();
        foreach (var (name, type) in TypeNames)
        {
            if (damage.TryGetValue(name, out var d) && d.Max > 0) hit.Add(new(type, d.Min, Math.Max(d.Min, d.Max)));
            if (dot.TryGetValue(name, out int perMinute) && perMinute > 0) dots.Add((type, perMinute / 60.0));
        }
        if (flags.Contains("base_deal_no_damage")) hit.Clear();
        return new SpellPayload(id, flags, stats, hit, dots);
    }
}
