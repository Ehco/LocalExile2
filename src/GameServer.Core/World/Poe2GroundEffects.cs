using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameServer.Core.World;

/// <summary>What standing in a ground effect does besides its damage over time.</summary>
public enum GroundAilment
{
    None,
    /// <summary>Burning ground: the fire damage over time is the ignite (ignited_ground's own buff has no stats).</summary>
    Ignite,
    /// <summary>Chilled ground: chilled while in it (a slow).</summary>
    Chill,
    /// <summary>Shocked ground: shocked while in it (more damage taken).</summary>
    Shock,
    /// <summary>Tar, oil, quicksand, sludge: slower movement.</summary>
    Slow,
    /// <summary>Consecrated ground: life regeneration for the player's side.</summary>
    Consecrate,
}

/// <summary>
/// PoE2's ground effects (PORTING-POE2.md, wave 81): data/poe2/ground-effects.json (scripts/re/poe2/ground_effects.py),
/// GroundEffectTypes (the kinds: IgnitedGround, ChilledGround, CausticCloud ..., with the buff each puts on what stands in
/// it) and GroundEffects (the art: one row per kind, art variation and version, which the client's GroundEffect component
/// reads as a u16, <see cref="Protocol.Instance.GroundEffectObjectPoe2"/>). A skill names its art with a
/// <c>ground_&lt;kind&gt;_art_variation</c> stat (<see cref="ArtStats"/>): CGEMudBurrowerVomit's
/// <c>ground_caustic_art_variation</c> 1000 is GroundEffects row 174, the Devourer's acidic_ground.ao.
/// </summary>
public sealed class Poe2GroundEffects
{
    public const string DefaultPath = "data/poe2/ground-effects.json";

    /// <summary>A GroundEffectTypes row: its Id and the BuffDefinitions rows it puts on what stands in it.</summary>
    public sealed record GroundType(int Row, string Id, int? Buff = null, int? Buff2 = null);

    /// <summary>A GroundEffects row: its GroundEffectTypes row, art variation (column _1), version (column _2: 2 is
    /// PoE2's art), the art's radius in world units (column _4), its .ao files, loop animation and end effect.</summary>
    public sealed record GroundArt(int Row, int Type, int Variation, int Version, double ArtRadius = 0,
        IReadOnlyList<string>? Ao = null, string? Loop = null, string? End = null);

    sealed record File_(List<GroundType>? Types, List<GroundArt>? Effects);

    readonly Dictionary<string, GroundType> _types = new(StringComparer.Ordinal);
    readonly Dictionary<int, GroundType> _typesByRow = [];
    readonly Dictionary<(int Type, int Variation), List<GroundArt>> _art = [];

    public Poe2GroundEffects(IEnumerable<GroundType> types, IEnumerable<GroundArt> effects)
    {
        foreach (var t in types)
        {
            _types.TryAdd(t.Id, t);
            _typesByRow.TryAdd(t.Row, t);
        }
        foreach (var e in effects)
            (_art.TryGetValue((e.Type, e.Variation), out var list) ? list : _art[(e.Type, e.Variation)] = []).Add(e);
    }

    public static readonly Poe2GroundEffects Empty = new([], []);

    public int TypeCount => _types.Count;
    public int ArtCount => _art.Values.Sum(l => l.Count);

    public GroundType? Type(string id) => _types.GetValueOrDefault(id);
    public GroundType? TypeAt(int row) => _typesByRow.GetValueOrDefault(row);

    /// <summary>The art of a kind at an art variation: PoE2's (version 2) row of that variation, else any row of it,
    /// else the kind's variation 0 (version 2 first); null when the kind is not known.</summary>
    public GroundArt? Art(string typeId, int variation = 0)
    {
        if (Type(typeId) is not { } t) return null;
        return Pick(t.Row, variation) ?? (variation != 0 ? Pick(t.Row, 0) : null);
    }

    GroundArt? Pick(int type, int variation) =>
        _art.TryGetValue((type, variation), out var rows) ? rows.FirstOrDefault(r => r.Version == 2) ?? rows[0] : null;

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static Poe2GroundEffects Parse(string json)
    {
        var f = JsonSerializer.Deserialize<File_>(json, JsonOptions);
        return new(f?.Types ?? [], f?.Effects ?? []);
    }

    /// <summary>The table of <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2GroundEffects Load(string path = DefaultPath) => File.Exists(path) ? Parse(File.ReadAllText(path)) : Empty;

    static readonly Lazy<Poe2GroundEffects> Shared = new(() => Load());

    /// <summary>The table at <see cref="DefaultPath"/>, loaded once (relative to the repository root, as the other PoE2
    /// tables are).</summary>
    public static Poe2GroundEffects Default => Shared.Value;

    /// <summary>
    /// The skill stats that name a ground's art (the stat's value is the GroundEffects art variation), and the
    /// GroundEffectTypes Id each stands for. Every one has rows of its kind at the variations the bosses' skills use
    /// (ground_fire 1002 IgnitedGround row 34, ground_maelstrom 1010 Vortex row 313, ground_oil 2000 Oil row 325 ...).
    /// </summary>
    public static readonly IReadOnlyList<(string Stat, string Type)> ArtStats =
    [
        ("ground_fire_art_variation", "IgnitedGround"),
        ("ground_ice_art_variation", "ChilledGround"),
        ("ground_lightning_art_variation", "ShockedGround"),
        ("ground_caustic_art_variation", "CausticCloud"),
        ("ground_blood_art_variation", "Blood"),
        ("ground_maelstrom_art_variation", "Vortex"),
        ("ground_quicksand_art_variation", "Quicksand"),
        ("ground_oil_art_variation", "Oil"),
        ("ground_tar_art_variation", "Tar"),
        ("ground_sulphite_art_variation", "Sulphite"),
        ("ground_spores_art_variation", "Spores"),
        ("ground_vortex_lightning_art_variation", "LightningVortex"),
        ("ground_temporal_anomaly_art_variation", "TemporalAnomaly"),
        ("ground_desecration_art_variation", "Desecration"),
        ("ground_smoke_art_variation", "Smoke"),
        ("generic_ground_art_variation", "GenericGroundEffect"),
    ];

    /// <summary>The kind and art variation a skill's stats name, or null.</summary>
    public static (string Type, int Variation)? FromStats(IReadOnlyDictionary<string, int>? stats)
    {
        if (stats is null) return null;
        foreach (var (stat, type) in ArtStats)
            if (stats.TryGetValue(stat, out int v)) return (type, v);
        return null;
    }

    /// <summary>
    /// What a kind does to what stands in it: the damage types of its damage over time and its ailment. The damage types
    /// are the <c>base_&lt;type&gt;_damage_taken_per_minute</c> stats of its buff (BuffDefinitions via GroundEffectTypes
    /// BuffDefinition1: caustic_cloud chaos, vortex cold, ground_sulphite lightning and physical ...); the kinds whose buff
    /// carries no damage stat are set here: burning ground ignites (fire), chilled and shocked ground chill and shock,
    /// tar and oil slow. A kind with neither does nothing on the server (its buff still shows).
    /// </summary>
    public static (IReadOnlyList<Poe2DamageType> Damage, GroundAilment Ailment) Behaviour(string typeId, IReadOnlyList<string>? buffStats)
    {
        var damage = new List<Poe2DamageType>();
        foreach (string s in buffStats ?? [])
            foreach (var (name, type) in DamageStats)
                if (s == name && !damage.Contains(type)) damage.Add(type);
        var ailment = typeId switch
        {
            "IgnitedGround" or "SanctumFire" or "ScorchedGround" => GroundAilment.Ignite,
            "ChilledGround" or "Blizzard" => GroundAilment.Chill,
            "ShockedGround" => GroundAilment.Shock,
            "Tar" or "Oil" or "Quicksand" or "Sludge" or "BestiarySpiderWeb" or "SpiderWeb" => GroundAilment.Slow,
            "Consecration" => GroundAilment.Consecrate,
            _ => GroundAilment.None,
        };
        if (ailment == GroundAilment.Ignite && !damage.Contains(Poe2DamageType.Fire)) damage.Insert(0, Poe2DamageType.Fire);
        // Without the buff table: the kinds whose damage the buffs name (caustic_cloud, ground_desecration, vortex ...).
        if (buffStats is null && damage.Count == 0 && FallbackDamage.TryGetValue(typeId, out var known)) damage.AddRange(known);
        return (damage, ailment);
    }

    static readonly (string Stat, Poe2DamageType Type)[] DamageStats =
    [
        ("base_physical_damage_taken_per_minute", Poe2DamageType.Physical),
        ("base_fire_damage_taken_per_minute", Poe2DamageType.Fire),
        ("base_cold_damage_taken_per_minute", Poe2DamageType.Cold),
        ("base_lightning_damage_taken_per_minute", Poe2DamageType.Lightning),
        ("base_chaos_damage_taken_per_minute", Poe2DamageType.Chaos),
    ];

    /// <summary>The damage types of the buffs of data/poe2/buffs.json (build 26744644) for the common kinds, used when
    /// the session has no buff table (tests).</summary>
    static readonly Dictionary<string, Poe2DamageType[]> FallbackDamage = new(StringComparer.Ordinal)
    {
        ["CausticCloud"] = [Poe2DamageType.Chaos],          // caustic_cloud 480
        ["Desecration"] = [Poe2DamageType.Chaos],           // ground_desecration 220
        ["Vortex"] = [Poe2DamageType.Cold],                 // vortex 637
        ["LightningVortex"] = [Poe2DamageType.Lightning],   // lightning_vortex 1690
        ["Spores"] = [Poe2DamageType.Physical],             // ground_spores 465
        ["Blood"] = [Poe2DamageType.Physical],              // architect_ground_blood 1048
        ["Sulphite"] = [Poe2DamageType.Lightning, Poe2DamageType.Physical],   // ground_sulphite 2150
        ["Quicksand"] = [Poe2DamageType.Physical, Poe2DamageType.Cold],       // quicksand_aura 861
        ["Sludge"] = [Poe2DamageType.Physical, Poe2DamageType.Chaos],         // ground_sludge 1937
    };
}
