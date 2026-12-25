using System.Runtime.CompilerServices;
using System.Text.Json;
using GameServer.Core.Protocol;

namespace GameServer.Core.World;

/// <summary>
/// The "+N to Level of all … Skills" stats as the client counts them for a gem (1.0.1, 0x142922820). The gem's tooltip and
/// the skill panel add them up from the player's own Stats component, by the gem's GemTags: each tag has a stat of its own
/// (chaos_skill_gem_level_+) and some a second one for spells (chaos_spell_skill_gem_level_+). The client's keys come from
/// the same table (a Stats row + 1). The stats of corrupted gems are not here: the server does not count them.
/// </summary>
public sealed class Poe2GemLevelStats
{
    private const string Suffix = "_skill_gem_level_+", SpellTag = "spell";
    private const string All = "all" + Suffix, Elemental = "elemental" + Suffix;

    private static readonly ConditionalWeakTable<Poe2ClientTables, Poe2GemLevelStats> Loaded = [];

    // Stats Id → client key, and → the tag it counts for with whether only for spells.
    private readonly Dictionary<string, uint> _keys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Tag, bool Spell)> _tagOf = new(StringComparer.Ordinal);
    private readonly HashSet<uint> _clientKeys = [];
    private readonly List<string> _tags = [];

    /// <summary>The stats of a stage's client tables, read once; none without the GemTags table.</summary>
    public static Poe2GemLevelStats Of(Poe2ClientTables tables) => Loaded.GetValue(tables, static t => new Poe2GemLevelStats(t));

    private Poe2GemLevelStats(Poe2ClientTables tables)
    {
        if (!tables.Counts.ContainsKey("GemTags")) return;
        using var doc = tables.Read("GemTags");
        foreach (var row in doc.RootElement.EnumerateArray())
        {
            string tag = row.GetProperty("Id").GetString()!;
            _tags.Add(tag);
            // The schema's names for the two columns do not say what they hold: +0x20 the tag's stat, +0x10 its spells'.
            Add(tag + Suffix, row.GetProperty("LocalQualityStat"), tag, spell: false);
            Add(tag + "_" + SpellTag + Suffix, row.GetProperty("LocalLevelStat"), tag, spell: true);
        }
        if (Poe2Build.Is100)
        {
            _keys[All] = Poe2Build.Stat(0x376f);
            _keys[Elemental] = Poe2Build.Stat(0x4f55);
        }
        _clientKeys.UnionWith(_keys.Values);

        void Add(string stat, JsonElement statRow, string tag, bool spell)
        {
            if (statRow.ValueKind != JsonValueKind.Number) return;
            _keys[stat] = statRow.GetUInt32() + 1;
            _tagOf[stat] = (tag, spell);
        }
    }

    /// <summary>The client's key of a gem level stat; 0 for any other stat.</summary>
    public uint Key(string stat) => _keys.GetValueOrDefault(stat);

    /// <summary>Whether a client key is a gem level stat's.</summary>
    public bool IsKey(uint key) => _clientKeys.Contains(key);

    /// <summary>Whether a stat raises a skill gem with these GemTags rows; null when the tags or the table are not known.</summary>
    public bool? Raises(string stat, IReadOnlyList<int> tags)
    {
        if (_tags.Count == 0 || tags.Count == 0) return null;
        if (stat == All) return true;
        if (stat == Elemental) return Has(tags, "fire") || Has(tags, "cold") || Has(tags, "lightning");
        return _tagOf.TryGetValue(stat, out var of) && Has(tags, of.Tag) && (!of.Spell || Has(tags, SpellTag));
    }

    private bool Has(IReadOnlyList<int> tags, string tag)
    {
        foreach (int row in tags)
            if (row >= 0 && row < _tags.Count && _tags[row] == tag) return true;
        return false;
    }
}
