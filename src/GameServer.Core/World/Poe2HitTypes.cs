using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The damage types and ailment stats of the monsters' hits, and the monster levels' poise and ailment thresholds
/// (PORTING-POE2.md, wave 92; data/poe2/monster-hit-types.json from scripts/re/poe2/monster_hit_types.py). Without the
/// file every hit is physical and the thresholds fall back to the monster's maximum life (wave 82's rule).
/// </summary>
public sealed class Poe2HitTypes
{
    public const string DefaultPath = "data/poe2/monster-hit-types.json";

    /// <summary>One effect's hit: its share of each damage type (percent, summing to 100) and its ailment stats.</summary>
    public sealed record Hit(string? Effect, IReadOnlyDictionary<Poe2DamageType, int> Types, IReadOnlyDictionary<string, int> Stats)
    {
        public int Stat(string name) => Stats.TryGetValue(name, out int v) ? v : 0;

        public bool Has(string name) => Stats.TryGetValue(name, out int v) && v != 0;

        /// <summary>The damage split by type (rounded; the physical share takes the rest, so the parts sum to the damage).</summary>
        public IReadOnlyList<(Poe2DamageType Type, int Amount)> Split(int damage)
        {
            var parts = new List<(Poe2DamageType, int)>();
            int given = 0;
            foreach (var (type, share) in Types.Where(t => t.Key != Poe2DamageType.Physical && t.Value > 0))
            {
                int amount = (int)Math.Round(damage * share / 100.0, MidpointRounding.AwayFromZero);
                amount = Math.Min(amount, damage - given);
                if (amount <= 0) continue;
                parts.Add((type, amount));
                given += amount;
            }
            if (damage - given > 0) parts.Insert(0, (Poe2DamageType.Physical, damage - given));
            return parts;
        }
    }

    /// <summary>A variety's hits: its melee attack, its ranged skill; its MonsterVarieties.PoiseThreshold (a percentage
    /// of the level's, 100 when not given).</summary>
    public sealed record VarietyHits(Hit? Melee, Hit? Ranged, int PoisePercent = 100);

    /// <summary>A plain physical hit.</summary>
    public static readonly Hit Physical = new(null, new Dictionary<Poe2DamageType, int> { [Poe2DamageType.Physical] = 100 },
        new Dictionary<string, int>());

    public static readonly Poe2HitTypes Empty = new([], new Dictionary<string, VarietyHits>());

    private static Poe2HitTypes? _shared;

    /// <summary>The file at <see cref="DefaultPath"/>, loaded once (empty without it).</summary>
    public static Poe2HitTypes Shared => _shared ??= Load();

    private readonly (int Poise, int Ailment)[] _levels;
    private readonly IReadOnlyDictionary<string, VarietyHits> _varieties;

    public Poe2HitTypes((int Poise, int Ailment)[] levels, IReadOnlyDictionary<string, VarietyHits> varieties)
    {
        _levels = levels;
        _varieties = varieties;
    }

    /// <summary>DefaultMonsterStats PoiseThreshold at the level, or 0 when unknown.</summary>
    public int PoiseThreshold(int level) => level >= 1 && level <= _levels.Length ? _levels[level - 1].Poise : 0;

    /// <summary>DefaultMonsterStats AilmentThreshold at the level, or 0 when unknown.</summary>
    public int AilmentThreshold(int level) => level >= 1 && level <= _levels.Length ? _levels[level - 1].Ailment : 0;

    public VarietyHits? Of(string varietyId) => _varieties.GetValueOrDefault(varietyId);

    /// <summary>The hit of a variety's melee attack or ranged skill; <see cref="Physical"/> when the data has none.</summary>
    public Hit HitOf(string varietyId, bool ranged) =>
        Of(varietyId) is { } v ? (ranged ? v.Ranged ?? v.Melee : v.Melee ?? v.Ranged) ?? Physical : Physical;

    public static Poe2HitTypes Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var levels = new List<(int, int)>();
        if (root.TryGetProperty("levels", out var ls))
            foreach (var l in ls.EnumerateArray())
                levels.Add((Int(l, "poise"), Int(l, "ailment")));
        var varieties = new Dictionary<string, VarietyHits>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("varieties", out var vs))
            foreach (var v in vs.EnumerateObject())
                varieties[v.Name] = new(HitFrom(v.Value, "melee"), HitFrom(v.Value, "ranged"),
                    v.Value.TryGetProperty("poise", out var p) && p.GetInt32() > 0 ? p.GetInt32() : 100);
        return new([.. levels], varieties);
    }

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    private static Hit? HitFrom(JsonElement v, string kind)
    {
        if (!v.TryGetProperty(kind, out var h)) return null;
        var types = new Dictionary<Poe2DamageType, int>();
        if (h.TryGetProperty("types", out var ts))
            foreach (var t in ts.EnumerateObject())
                if (TypeOf(t.Name) is { } type) types[type] = t.Value.GetInt32();
        if (types.Count == 0) types[Poe2DamageType.Physical] = 100;
        var stats = new Dictionary<string, int>();
        if (h.TryGetProperty("stats", out var ss))
            foreach (var s in ss.EnumerateObject())
                if (s.Value.ValueKind == JsonValueKind.Number) stats[s.Name] = s.Value.GetInt32();
        return new(h.TryGetProperty("effect", out var e) ? e.GetString() : null, types, stats);
    }

    public static Poe2DamageType? TypeOf(string name) => name switch
    {
        "physical" => Poe2DamageType.Physical,
        "fire" => Poe2DamageType.Fire,
        "cold" => Poe2DamageType.Cold,
        "lightning" => Poe2DamageType.Lightning,
        "chaos" => Poe2DamageType.Chaos,
        _ => null,
    };
}
