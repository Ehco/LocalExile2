using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 passive skill tree's nodes (PORTING-POE2.md, wave 28), from data/poe2/passives.json
/// (scripts/re/poe2/passives.py): by PassiveSkillGraphId, the id the client allocates (C→S 0x3c) and the server lists
/// (S→C 0x3a), with the stats each grants. An attribute node ("Attribute", +5 to an attribute of the player's choice)
/// carries no stat of its own: the client sends the chosen generic node (generic_attribute_strength ...) with the
/// allocation, and that node's stat counts instead. With it, what a refund costs in gold at each level
/// (data/poe2/gold-respec-prices.json, GoldRespecPrices.datc64).
/// </summary>
public sealed class Poe2Passives
{
    /// <param name="Choices">The nodes it must be allocated as one of (PassiveSkillVariants of its VariantType), null for
    /// none.</param>
    /// <param name="AttributeChoices">The choices it adds to every attribute node's (Traveller's Wisdom), null for none.</param>
    public sealed record Node(ushort GraphId, string Id, string Name, IReadOnlyList<(string Id, uint Key, int Value)> Stats,
        int Points = 0, bool Attribute = false, bool Keystone = false, bool Notable = false,
        IReadOnlyList<ushort>? Choices = null, IReadOnlyList<ushort>? AttributeChoices = null);

    public const string DefaultPath = "data/poe2/passives.json", DefaultPricesPath = "data/poe2/gold-respec-prices.json";

    readonly IReadOnlyDictionary<ushort, Node> _nodes;
    readonly IReadOnlyList<int> _respecPrices;

    /// <param name="respecPrices">The gold a refund of one node costs, by level from 1.</param>
    public Poe2Passives(IReadOnlyDictionary<ushort, Node> nodes, IReadOnlyList<int>? respecPrices = null) =>
        (_nodes, _respecPrices, HasChoices) = (nodes, respecPrices ?? [], nodes.Values.Any(n => n.Choices is not null));

    public static readonly Poe2Passives Empty = new(new Dictionary<ushort, Node>());

    public int Count => _nodes.Count;

    public Node? Find(ushort graphId) => _nodes.GetValueOrDefault(graphId);

    /// <summary>Whether the nodes' choices are known (a passives.json from before them has none).</summary>
    public bool HasChoices { get; }

    /// <summary>The gold a refund of one node costs at <paramref name="level"/> (clamped to the table); 0 without the
    /// table, so refunds are free.</summary>
    public int RefundCost(int level) => _respecPrices.Count == 0 ? 0 : _respecPrices[Math.Clamp(level, 1, _respecPrices.Count) - 1];

    /// <summary>The tables of <paramref name="path"/> and <paramref name="pricesPath"/>; a missing file leaves its
    /// table empty (<see cref="Empty"/> without both).</summary>
    public static Poe2Passives Load(string path = DefaultPath, string pricesPath = DefaultPricesPath)
    {
        var prices = LoadPrices(pricesPath);
        if (!File.Exists(path)) return prices.Count == 0 ? Empty : new(new Dictionary<ushort, Node>(), prices);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var nodes = new Dictionary<ushort, Node>();
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            ushort id = (ushort)e.GetProperty("graphId").GetUInt32();
            var stats = e.TryGetProperty("stats", out var list)
                ? list.EnumerateArray().Select(s => (s[0].GetString() ?? "", s[1].GetUInt32(), s[2].GetInt32())).ToList() : [];
            nodes.TryAdd(id, new Node(id, e.GetProperty("id").GetString() ?? "", e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                stats, e.TryGetProperty("points", out var p) ? p.GetInt32() : 0, Flag(e, "attribute"), Flag(e, "keystone"), Flag(e, "notable"),
                GraphIds(e, "choices"), GraphIds(e, "attributeChoices")));
        }
        return new(nodes, prices);
    }

    static IReadOnlyList<int> LoadPrices(string path)
    {
        if (!File.Exists(path)) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return [.. doc.RootElement.EnumerateArray().OrderBy(e => e[0].GetInt32()).Select(e => e[1].GetInt32())];
    }

    static IReadOnlyList<ushort>? GraphIds(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? [.. v.EnumerateArray().Select(g => (ushort)g.GetUInt32())] : null;

    static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>An allocation as the character record and the wire keep it: the node in the low 16 bits, the chosen
    /// attribute node (0 for none) in the high 16.</summary>
    public static int Encode(ushort node, ushort choice) => node | choice << 16;

    public static (ushort Node, ushort Choice) Decode(int allocation) => ((ushort)allocation, (ushort)(allocation >> 16));

    /// <summary>The lowest PassiveSkillGraphId (4): a saved entry whose low 16 bits are below it is not a node but a
    /// record of the wave 101 rules (<see cref="EncodeWeaponSet"/>, <see cref="EncodeAscendancy"/>), so the save keeps
    /// them without a new field (Auth sorts and dedupes the list).</summary>
    public const ushort FirstGraphId = 4;

    /// <summary>Whether a saved entry is a rules record rather than a node.</summary>
    public static bool IsRecord(int saved) => (ushort)saved < FirstGraphId;

    /// <summary>The record "node is on weapon set <paramref name="set"/>" (1 to 3; the low 16 bits the set, the high the
    /// node).</summary>
    public static int EncodeWeaponSet(ushort node, byte set) => Math.Clamp(set, (byte)1, (byte)3) | node << 16;

    /// <summary>The record of the character's ascendancy: the low 16 bits 0, the high its ClassNo (1 to 7).</summary>
    public static int EncodeAscendancy(byte classNo) => classNo << 16;

    /// <summary>A save split into its nodes (node → choice), their weapon sets (node → 1..3) and the ascendancy's ClassNo.</summary>
    public static (SortedDictionary<ushort, ushort> Nodes, Dictionary<ushort, byte> Sets, byte Ascendancy) Split(IEnumerable<int>? saved)
    {
        var nodes = new SortedDictionary<ushort, ushort>();
        var sets = new Dictionary<ushort, byte>();
        byte ascendancy = 0;
        foreach (int s in saved ?? [])
        {
            var (low, high) = Decode(s);
            if (low >= FirstGraphId) nodes[low] = high;
            else if (low == 0) ascendancy = (byte)Math.Min(high, (ushort)7);
            else sets[high] = (byte)low;
        }
        foreach (ushort orphan in sets.Keys.Where(n => !nodes.ContainsKey(n)).ToList()) sets.Remove(orphan);
        return (nodes, sets, ascendancy);
    }

    /// <summary>The stats of a save (<see cref="Split"/>) with weapon set <paramref name="activeSet"/> (0 or 1, the
    /// player's) in use: the main tree's nodes and the active set's (set byte <paramref name="activeSet"/> + 1).</summary>
    public IEnumerable<(string Id, uint Key, int Value)> ModifiersOf(IEnumerable<int>? saved, int activeSet = 0)
    {
        var (nodes, sets, _) = Split(saved);
        return Modifiers(nodes.Where(n => !sets.TryGetValue(n.Key, out byte s) || s == activeSet + 1).Select(n => (n.Key, n.Value)));
    }

    /// <summary>The stats these allocations grant: each node's, or for a node allocated with a choice the chosen
    /// node's. Unknown nodes and rules records (<see cref="IsRecord"/>) grant nothing.</summary>
    public IEnumerable<(string Id, uint Key, int Value)> Modifiers(IEnumerable<(ushort Node, ushort Choice)> allocations)
    {
        foreach (var (node, choice) in allocations)
        {
            if (node < FirstGraphId) continue;
            var n = choice != 0 && Find(choice) is { } chosen ? chosen : Find(node);
            if (n is null) continue;
            foreach (var s in n.Stats) yield return s;
        }
    }
}
