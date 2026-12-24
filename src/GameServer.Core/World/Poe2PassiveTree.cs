using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 passive tree's shape and the client's point rules (PORTING-POE2.md, wave 101), from
/// data/poe2/passive-tree.json (scripts/re/poe2/passive_tree.py): the class starts, each node's neighbours, the
/// PassiveSkills flags the client counts, the Ascendancy rows and the quest flags that grant ascendancy points.
/// <list type="bullet">
/// <item>Passive points (0x141eaf940): (level − 1) + the quest points (0x3a +0xa8) + the allocated nodes'
/// SkillPointsGranted, against (0x141eafb80) the allocated nodes − the weapon set nodes + the larger weapon set's count −
/// the ascendancy nodes − the multiple choice options outside an ascendancy. A weapon set node costs a passive point,
/// but the two sets share them: four nodes on set I and two on set II cost four.</item>
/// <item>Weapon set points (0x141eaf9d0): the quest weapon set points (0x3a +0xac) + the nodes' WeaponPointsGranted,
/// against the larger set's count.</item>
/// <item>Ascendancy points (0x141eac700, +0x2d8 = 0x3a +0xaa): against the ascendancy nodes − the free ones − the
/// multiple choice options among them.</item>
/// <item>Connections (0x141ebb3a0, one byte per node, a bit per weapon set): a main node must reach the class start
/// through main nodes, a weapon set node through main nodes and nodes of its set, an ascendancy node the character's
/// ascendancy start (a root when it is the character's, 0x141eafea0) through nodes of that ascendancy.</item>
/// </list>
/// </summary>
public sealed class Poe2PassiveTree
{
    public sealed record Node(ushort GraphId, IReadOnlyList<ushort> Adjacent, int? Ascendancy = null, bool AscendancyStart = false,
        int WeaponPoints = 0, int Points = 0, bool Free = false, bool Option = false, bool MultipleChoice = false);

    /// <param name="ClassNo">The class byte's bits 5–7 (0x141eafea0: Characters row = bits 0–4, ClassNo = bits 5–7).</param>
    public sealed record Ascendancy(int Row, string Id, string Name, int? Character, int ClassNo, bool Disabled = false, int? Base = null);

    /// <summary>The allocation counts the client compares with its pools.</summary>
    public readonly record struct Spent(int Passive, int WeaponSet, int Ascendancy, int GrantedPassive, int GrantedWeaponSet);

    public const string DefaultPath = "data/poe2/passive-tree.json";

    readonly IReadOnlyDictionary<ushort, Node> _nodes;
    readonly IReadOnlyDictionary<ushort, IReadOnlyList<int>> _roots;
    readonly IReadOnlyList<Ascendancy> _ascendancies;
    readonly IReadOnlyDictionary<string, int> _pointFlags;

    public Poe2PassiveTree(IReadOnlyDictionary<ushort, Node> nodes, IReadOnlyDictionary<ushort, IReadOnlyList<int>> roots,
        IReadOnlyList<Ascendancy>? ascendancies = null, IReadOnlyDictionary<string, int>? ascendancyPointFlags = null) =>
        (_nodes, _roots, _ascendancies, _pointFlags) = (nodes, roots, ascendancies ?? [], ascendancyPointFlags ?? new Dictionary<string, int>());

    public static readonly Poe2PassiveTree Empty = new(new Dictionary<ushort, Node>(), new Dictionary<ushort, IReadOnlyList<int>>());

    public int Count => _nodes.Count;

    public IReadOnlyList<Ascendancy> Ascendancies => _ascendancies;

    public Node? Find(ushort graphId) => _nodes.GetValueOrDefault(graphId);

    /// <summary>The class start nodes of a Characters row.</summary>
    public IEnumerable<ushort> ClassRoots(int characterRow) => _roots.Where(r => r.Value.Contains(characterRow)).Select(r => r.Key);

    /// <summary>The character's ascendancy: the row of its class with that ClassNo, null for 0 or none.</summary>
    public Ascendancy? AscendancyOf(int characterRow, int classNo) =>
        classNo == 0 ? null : _ascendancies.FirstOrDefault(a => a.Character == characterRow && a.ClassNo == classNo);

    /// <summary>An Ascendancy row by its index (C→S 0x40 and 0x41 send it).</summary>
    public Ascendancy? AscendancyAt(int row) => _ascendancies.FirstOrDefault(a => a.Row == row);

    /// <summary>The ascendancy points the quest flags grant (QuestStaticRewards _5: AscendancyPoints1..4, 2 each).</summary>
    public int AscendancyPoints(IEnumerable<string> flags) => flags.Distinct().Sum(f => _pointFlags.GetValueOrDefault(f));

    /// <summary>Set with the first ascendancy: the trials' altars then offer points instead (AscendancyDevice.ot), and
    /// Ascent to Power's quest log says so (QuestStates 214 and 215).</summary>
    public const string HaveAscendancyFlag = "HaveAscendancy";

    /// <summary>What Balbala's and the Trialmaster's "Change Ascendancy" needs beside <see cref="HaveAscendancyFlag"/>
    /// (NPCTalk 491 and 27).</summary>
    public const string CanRespecFlag = "CanRespecAscendancy";

    /// <summary>Rattlecage killed, the end of the first Trial of the Sekhemas: from here until
    /// <see cref="HaveAscendancyFlag"/> the quest log says to choose an ascendancy at the altar (QuestStates 215).</summary>
    public const string FirstTrialFlag = "G2_2SaltGolemBossKilled";

    /// <summary>Whether a character with these quest flags has earned its first ascendancy: the first trial done, or the
    /// points of any trial.</summary>
    public bool EarnedAscendancy(IReadOnlyCollection<string> flags) => flags.Contains(FirstTrialFlag) || AscendancyPoints(flags) > 0;

    /// <summary>AscendancyRespecCost (GameConstants): the refund of an ascendancy node costs this many times another's.</summary>
    public const int AscendancyRefundFactor = 5;

    /// <summary>How many times the level's price a node's refund costs, as the client counts it (1.0, 0x1422cb420): nothing
    /// for a free node or one that only offers options, <see cref="AscendancyRefundFactor"/> for an ascendancy's.</summary>
    public int RefundFactor(ushort graphId) => Find(graphId) switch
    {
        { Free: true } or { MultipleChoice: true } => 0,
        { Ascendancy: not null } => AscendancyRefundFactor,
        _ => 1,
    };

    /// <summary>The client's counts for these allocations (node → weapon set byte, 0 for the main tree).</summary>
    public Spent Spend(IReadOnlyDictionary<ushort, byte> allocations)
    {
        // 0x141eaf090 counts, per allocated node: +0x2dc an ascendancy node, +0x2e8 one that is also IsFree, +0x2e4 one
        // that is also a multiple choice option, +0x2e0 an option outside an ascendancy.
        int total = allocations.Count, onSets = 0, ascendancy = 0, ascendancyFree = 0, ascendancyOptions = 0, options = 0;
        int granted = 0, grantedWeapon = 0;
        var perSet = new int[4];
        foreach (var (graphId, set) in allocations)
        {
            if (set != 0) { onSets++; perSet[Math.Min(set, (byte)3)]++; }
            if (Find(graphId) is not { } n) continue;
            granted += n.Points;
            grantedWeapon += n.WeaponPoints;
            if (n.Ascendancy is not null)
            {
                ascendancy++;
                if (n.Free) ascendancyFree++;
                if (n.Option) ascendancyOptions++;
            }
            else if (n.Option) options++;
        }
        int largestSet = perSet.Max();
        int passive = total - onSets + largestSet - ascendancy - options;
        return new(passive, largestSet, ascendancy - ascendancyFree - ascendancyOptions, granted, grantedWeapon);
    }

    /// <summary>
    /// The allocated nodes that reach no root as the client's check would have it (<see cref="Poe2PassiveTree"/>): main
    /// nodes through main nodes from the class start, weapon set nodes through main nodes and their set's, ascendancy nodes
    /// through their ascendancy's nodes from its start, when that ascendancy is the character's (any other is unconnected).
    /// Nodes the tree does not know are left out (never reported).
    /// </summary>
    public IReadOnlySet<ushort> Unconnected(IReadOnlyDictionary<ushort, byte> allocations, int characterRow, int classNo)
    {
        var known = allocations.Where(a => _nodes.ContainsKey(a.Key)).ToDictionary(a => a.Key, a => a.Value);
        var reached = new HashSet<ushort>();
        var roots = ClassRoots(characterRow).ToList();
        // The main tree, then each weapon set over it.
        reached.UnionWith(Reach(roots, g => known.TryGetValue(g, out byte s) && s == 0 && Find(g)!.Ascendancy is null));
        foreach (byte set in known.Values.Where(s => s != 0).Distinct())
            reached.UnionWith(Reach(roots, g => known.TryGetValue(g, out byte s) && (s == 0 || s == set) && Find(g)!.Ascendancy is null)
                .Where(g => known[g] == set));   // a main node behind a weapon set node stays cut off
        if (AscendancyOf(characterRow, classNo) is { } own)
        {
            var starts = _nodes.Values.Where(n => n.AscendancyStart && n.Ascendancy == own.Row).Select(n => n.GraphId).ToList();
            reached.UnionWith(starts.Where(known.ContainsKey));
            reached.UnionWith(Reach(starts, g => known.ContainsKey(g) && Find(g)!.Ascendancy == own.Row));
        }
        return known.Keys.Where(g => !reached.Contains(g)).ToHashSet();
    }

    // The allocated nodes (those passing allowed) reachable from the roots, the roots themselves not included.
    HashSet<ushort> Reach(IEnumerable<ushort> roots, Func<ushort, bool> allowed)
    {
        var seen = new HashSet<ushort>();
        var queue = new Queue<ushort>(roots);
        var visited = new HashSet<ushort>(roots);
        while (queue.Count > 0)
        {
            ushort at = queue.Dequeue();
            if (Find(at) is not { } n) continue;
            foreach (ushort next in n.Adjacent)
            {
                if (!allowed(next) || !visited.Add(next)) continue;
                seen.Add(next);
                queue.Enqueue(next);
            }
        }
        return seen;
    }

    /// <summary>The tree of <paramref name="path"/>; <see cref="Empty"/> without the file.</summary>
    public static Poe2PassiveTree Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var nodes = new Dictionary<ushort, Node>();
        foreach (var p in root.GetProperty("nodes").EnumerateObject())
        {
            ushort id = ushort.Parse(p.Name);
            var e = p.Value;
            nodes[id] = new Node(id, [.. e.GetProperty("adj").EnumerateArray().Select(a => (ushort)a.GetUInt32())],
                e.TryGetProperty("asc", out var asc) ? asc.GetInt32() : null, Flag(e, "ascStart"),
                e.TryGetProperty("weaponPoints", out var w) ? w.GetInt32() : 0, e.TryGetProperty("points", out var pts) ? pts.GetInt32() : 0,
                Flag(e, "free"), Flag(e, "option"), Flag(e, "multipleChoice"));
        }
        var roots = root.GetProperty("roots").EnumerateObject()
            .ToDictionary(p => ushort.Parse(p.Name), p => (IReadOnlyList<int>)[.. p.Value.EnumerateArray().Select(r => r.GetInt32())]);
        var ascendancies = root.TryGetProperty("ascendancies", out var list)
            ? list.EnumerateArray().Select(a => new Ascendancy(a.GetProperty("row").GetInt32(), a.GetProperty("id").GetString() ?? "",
                a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                a.TryGetProperty("character", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : null,
                a.GetProperty("classNo").GetInt32(), Flag(a, "disabled"),
                a.TryGetProperty("base", out var b) && b.ValueKind == JsonValueKind.Number ? b.GetInt32() : null)).ToList()
            : [];
        var flags = root.TryGetProperty("ascendancyPointFlags", out var f)
            ? f.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32()) : [];
        return new(nodes, roots, ascendancies, flags);
    }

    static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
