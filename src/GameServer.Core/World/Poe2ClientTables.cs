using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>Read-only row indices from the optional client-tables stage. Additional tables
/// stay on disk until requested. Foreign keys use the original row order.</summary>
public sealed class Poe2ClientTables
{
    private readonly string _folder;
    public IReadOnlyDictionary<string, int> Counts { get; }
    private readonly Lazy<Dictionary<string, string>> _activeByEffect;

    private Poe2ClientTables(string folder, Dictionary<string, int> counts)
    {
        _folder = folder;
        Counts = counts;
        _activeByEffect = new(BuildSkillIndex);
    }

    public static readonly Poe2ClientTables Empty = new("", []);
    public static Poe2ClientTables Load(string folder)
    {
        string manifest = Path.Combine(folder, "client-tables.json");
        if (!File.Exists(manifest)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest));
        return new(Path.Combine(folder, "client-tables"), doc.RootElement.GetProperty("rows")
            .EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32(), StringComparer.Ordinal));
    }

    public JsonDocument Read(string table)
    {
        if (!Counts.TryGetValue(table, out int count) || !table.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("Unknown client table", nameof(table));
        var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(_folder, table + ".json")));
        if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() == count) return doc;
        doc.Dispose();
        throw new InvalidDataException($"Invalid {table} row count");
    }

    public string? ActiveSkillFor(string effect) => _activeByEffect.Value.GetValueOrDefault(effect);

    private Dictionary<string, string> BuildSkillIndex()
    {
        if (Counts.Count == 0) return [];
        using var skills = Read("ActiveSkills");
        using var effects = Read("GrantedEffects");
        var names = skills.RootElement.EnumerateArray().Select(r => r.GetProperty("Id").GetString()!).ToArray();
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in effects.RootElement.EnumerateArray())
        {
            var active = row.GetProperty("ActiveSkill");
            if (active.ValueKind == JsonValueKind.Null) continue;
            index.Add(row.GetProperty("Id").GetString()!, names[active.GetInt32()]);
        }
        return index;
    }
}
