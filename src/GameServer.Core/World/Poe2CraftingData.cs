using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// What PoE2's crafting items need beyond the mod table (PORTING-POE2.md, wave 72), from data/poe2/crafting.json
/// (scripts/re/poe2/crafting.py): the Greater / Perfect orbs' minimum modifier level (TieredCurrency), the essences'
/// guaranteed mods per item class (Essences, EssenceMods, EssenceTargetItemCategories) and the runes' and soul cores'
/// target classes and stats (SoulCores, SoulCoreStats).
/// </summary>
public sealed class Poe2CraftingData
{
    public const string DefaultPath = "data/poe2/crafting.json";

    /// <summary>An EssenceMods row: the ItemClasses Ids it applies to, the guaranteed Mods Id (null: one of
    /// <paramref name="Outcomes"/>, one the base can have) and its text (only a special effect has one).</summary>
    public sealed record EssenceMod(IReadOnlyList<string> Classes, string? Mod, IReadOnlyList<string> Outcomes, string Text)
    {
        /// <summary>A row with a text of its own does something its mod alone does not: on build 27491293 two of the 180
        /// rows, "Allocates a random Notable Passive Skill" (body armours; its mod's value is the passive, 0 in the data) and
        /// "Mark of the Abyssal Lord" (all equipment; a mark that desecrating turns into a desecrated modifier). Neither is
        /// done, so the essence is refused.</summary>
        public bool Special => Text.Length > 0;
    }

    /// <summary>An essence: its BaseItemTypes Id, Perfect, whether it removes a mod first (a rare item: the Perfect and
    /// Corrupted essences, the alloys) or upgrades a magic item to rare, and its mods by class.</summary>
    public sealed record Essence(string Id, bool Perfect, bool Removes, IReadOnlyList<EssenceMod> Mods);

    /// <summary>A SoulCoreStats row: its category's Id and target ItemClasses Ids, and the stats it grants.</summary>
    public sealed record SoulCoreStat(string Category, IReadOnlyList<string> Classes, IReadOnlyList<(string Id, int Value)> Stats);

    /// <summary>A SoulCores row (rune, soul core, idol ...): its BaseItemTypes Id, SoulCoreTypes Id, required level and
    /// whether a unique item / jewellery may hold it.</summary>
    public sealed record SoulCore(string Id, string Type, int Level, bool Unique, bool Jewellery, IReadOnlyList<SoulCoreStat> Stats);

    public static readonly Poe2CraftingData Empty = new(new Dictionary<string, int>(), [], []);

    readonly Dictionary<string, Essence> _essences;
    readonly Dictionary<string, SoulCore> _cores;

    public Poe2CraftingData(IReadOnlyDictionary<string, int> tiered, IEnumerable<Essence> essences, IEnumerable<SoulCore> cores)
    {
        Tiered = tiered;
        _essences = essences.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        _cores = cores.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A Greater / Perfect orb's minimum modifier level, by its BaseItemTypes Id.</summary>
    public IReadOnlyDictionary<string, int> Tiered { get; }

    public int MinimumModLevel(string currency) => Tiered.GetValueOrDefault(currency);

    public Essence? EssenceOf(string id) => _essences.GetValueOrDefault(id);

    public SoulCore? SoulCoreOf(string id) => _cores.GetValueOrDefault(id);

    public int EssenceCount => _essences.Count;

    static readonly Lazy<Poe2CraftingData> _shared = new(() => Load());

    /// <summary>The data from <see cref="DefaultPath"/>, read once (empty without the file).</summary>
    public static Poe2CraftingData Shared => _shared.Value;

    public static Poe2CraftingData Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var tiered = root.GetProperty("tiered").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32(), StringComparer.OrdinalIgnoreCase);
        static List<string> Strings(JsonElement e) => [.. e.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()!)];
        var essences = root.GetProperty("essences").EnumerateArray().Where(e => e.GetProperty("id").ValueKind == JsonValueKind.String)
            .Select(e => new Essence(e.GetProperty("id").GetString()!, e.GetProperty("perfect").GetBoolean(), e.GetProperty("removes").GetBoolean(),
                [.. e.GetProperty("mods").EnumerateArray().Select(m => new EssenceMod(Strings(m.GetProperty("classes")),
                    m.GetProperty("mod").ValueKind == JsonValueKind.String ? m.GetProperty("mod").GetString() : null,
                    Strings(m.GetProperty("outcomes")), m.GetProperty("text").GetString() ?? ""))])).ToList();
        var cores = root.GetProperty("soulCores").EnumerateArray().Where(c => c.GetProperty("id").ValueKind == JsonValueKind.String)
            .Select(c => new SoulCore(c.GetProperty("id").GetString()!, c.GetProperty("type").GetString() ?? "", c.GetProperty("level").GetInt32(),
                c.GetProperty("unique").GetBoolean(), c.GetProperty("jewellery").GetBoolean(),
                [.. c.GetProperty("stats").EnumerateArray().Select(s => new SoulCoreStat(s.GetProperty("category").GetString() ?? "",
                    Strings(s.GetProperty("classes")), [.. s.GetProperty("stats").EnumerateArray().Select(v => (v[0].GetString()!, v[1].GetInt32()))]))])).ToList();
        return new(tiered, essences, cores);
    }
}
