using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// What PoE2's support gems do and which skills they can support (PORTING-POE2.md, wave 46 follow-up), from
/// data/poe2/supports.json (scripts/re/poe2/supports.py): per support gem its type expressions (GrantedEffects
/// AllowedActiveSkillTypes, AddedActiveSkillTypes, ExcludedActiveSkillTypes as ActiveSkillType Ids, "AND" / "OR" / "NOT"
/// postfix), SkillGems CraftingLevel and, per level, GEPL CostMultiplier and the stats (constant, per level, and the
/// implicit ones as 1); per skill gem its ActiveSkillTypes and MinionActiveSkillTypes. Keyed by the gem's BaseItemTypes
/// row, as gems.json is. <see cref="Protocol.Instance.SupportsPoe2"/> applies them.
/// </summary>
public sealed class Poe2Supports
{
    public sealed record SupportLevel(int Level, int CostMultiplier, IReadOnlyDictionary<string, int> Stats);

    /// <param name="CraftingLevel">SkillGems CraftingLevel: the lowest Uncut Support Gem level that cuts it (Act 1's
    /// Level 1 cuts the 84 of level 1); 0 cannot be cut (lineage and other supports).</param>
    public sealed record Support(int Row, string Name, string Effect, int CraftingLevel, int Tier,
        IReadOnlyList<string> Allowed, IReadOnlyList<string> Added, IReadOnlyList<string> Excluded,
        bool GemsOnly, bool IgnoreMinionTypes, IReadOnlyList<SupportLevel> Levels)
    {
        /// <summary>The level's values: the highest level the table has up to it (the first one below the table).</summary>
        public SupportLevel? At(int level) => Levels.LastOrDefault(l => l.Level <= level) ?? Levels.FirstOrDefault();

        /// <summary>The highest level the table has (supports are level 1 on this build but three).</summary>
        public int MaxLevel => Levels.Count == 0 ? 1 : Levels[^1].Level;
    }

    public sealed record Skill(int Row, string Effect, IReadOnlyList<string> Types, IReadOnlyList<string> MinionTypes, bool CannotBeSupported);

    public const string DefaultPath = "data/poe2/supports.json";

    readonly IReadOnlyDictionary<int, Support> _supports;
    readonly IReadOnlyDictionary<int, Skill> _skills;

    public Poe2Supports(IEnumerable<Support> supports, IEnumerable<Skill> skills)
    {
        _supports = supports.GroupBy(s => s.Row).ToDictionary(g => g.Key, g => g.First());
        _skills = skills.GroupBy(s => s.Row).ToDictionary(g => g.Key, g => g.First());
    }

    public static readonly Poe2Supports Empty = new([], []);

    public int Count => _supports.Count;
    public IEnumerable<Support> Supports => _supports.Values;

    public Support? SupportOf(int row) => _supports.GetValueOrDefault(row);
    public Skill? SkillOf(int row) => _skills.GetValueOrDefault(row);

    /// <summary>The tables of <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2Supports Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var supports = doc.RootElement.GetProperty("supports").EnumerateArray().Select(s => new Support(
            s.GetProperty("row").GetInt32(), Str(s, "name"), Str(s, "effect"), Int(s, "craftingLevel"), Int(s, "tier"),
            Strings(s, "allowed"), Strings(s, "added"), Strings(s, "excluded"), Bool(s, "gemsOnly"), Bool(s, "ignoreMinionTypes"),
            [.. s.GetProperty("levels").EnumerateArray().Select(l => new SupportLevel(l[0].GetInt32(), l[1].GetInt32(),
                l[2].EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32())))])).ToList();
        var skills = doc.RootElement.TryGetProperty("skills", out var list)
            ? list.EnumerateArray().Select(s => new Skill(s.GetProperty("row").GetInt32(), Str(s, "effect"), Strings(s, "types"),
                Strings(s, "minionTypes"), Bool(s, "cannotBeSupported"))).ToList()
            : [];
        return new(supports, skills);
    }

    static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
    static bool Bool(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    static IReadOnlyList<string> Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray().Select(x => x.GetString() ?? "")] : [];
}
