using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// PoE2's buff definitions (K0's skill engine), from data/poe2/buffs.json (scripts/re/poe2/buffs.py): what S→C 0x1eb
/// (<see cref="Protocol.Instance.InstanceBuffsPoe2.AddBuff"/>) needs for a row: how many u32 values it must carry and
/// whether it carries the extra u16, and how much of the trailing list the client's implementation object for the row
/// reads. Without the file every lookup is null and the engine sends no buff message.
/// </summary>
public sealed class Poe2Buffs
{
    /// <param name="Values">How many u32 values 0x1eb carries for this row (its GrantedStats when its +0x7c bool is set).</param>
    /// <param name="Extra">The row's +0xfe bool: 0x1eb carries one more u16.</param>
    /// <param name="Implementation">BuffDefinitions.Implementation: the client object the buff gets (empty: none).</param>
    /// <param name="List">How many u32s 0x1eb's trailing list must have for the row's Implementation (0: it may be empty);
    /// null when nobody measured it (<see cref="Sendable"/> is false): buffs.json predates the field, or the
    /// Implementation is not in scripts/re/poe2/buff-lists.json. From scripts/re/poe2/buff_impls.py: an Implementation
    /// the client registers (0x1420bd900 on build 27491293) whose objects index the list (ContagionDebuff 8,
    /// LunarBlessingBuff 3 ...).</param>
    public sealed record Buff(string Id, int Row, bool Invisible, int? Visual, int Values, bool Extra, IReadOnlyList<string> Stats,
        string Implementation = "", int? List = 0)
    {
        /// <summary>Whether 0x1eb can carry this row with a trailing list of <paramref name="data"/> u32s: the client's
        /// implementation object reads no more than that. A row whose need is unknown is never sent.</summary>
        public bool Sendable(int data = 0) => List is int need && data >= need;
    }

    public const string DefaultPath = "data/poe2/buffs.json";

    readonly Dictionary<string, Buff> _byId;
    readonly Dictionary<int, Buff> _byRow;

    public Poe2Buffs(IEnumerable<Buff> buffs)
    {
        _byId = [];
        _byRow = [];
        foreach (var b in buffs)
        {
            _byId.TryAdd(b.Id, b);
            _byRow.TryAdd(b.Row, b);
        }
    }

    public static readonly Poe2Buffs Empty = new([]);

    public int Count => _byRow.Count;

    public Buff? Find(string id) => _byId.GetValueOrDefault(id);
    public Buff? FindRow(int row) => _byRow.GetValueOrDefault(row);

    /// <summary>How many rows have a client object whose need of the trailing list is not known: they are never sent.</summary>
    public int Unmeasured => _byRow.Values.Count(b => b.List is null);

    /// <summary>The table of <paramref name="path"/>, or <see cref="Empty"/> without the file. A file in which no row needs a
    /// list was made while buff-lists.json was empty, so its zeros say nothing: the rows with an Implementation are
    /// unknown.</summary>
    public static Poe2Buffs Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        List<Buff> rows = [.. doc.RootElement.EnumerateArray().Select(e => new Buff(
            e.GetProperty("id").GetString() ?? "", e.GetProperty("row").GetInt32(),
            e.TryGetProperty("invisible", out var i) && i.ValueKind == JsonValueKind.True,
            e.TryGetProperty("visual", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null,
            e.TryGetProperty("values", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0,
            e.TryGetProperty("extra", out var x) && x.ValueKind == JsonValueKind.True,
            e.TryGetProperty("stats", out var s) && s.ValueKind == JsonValueKind.Array ? [.. s.EnumerateArray().Select(t => t.GetString() ?? "")] : [],
            e.TryGetProperty("implementation", out var impl) && impl.ValueKind == JsonValueKind.String ? impl.GetString() ?? "" : "",
            e.TryGetProperty("list", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetInt32() : null))];
        bool measured = rows.Any(b => b.List > 0);
        return new(measured ? rows : rows.Select(b => b.Implementation.Length > 0 ? b with { List = null } : b));
    }
}
