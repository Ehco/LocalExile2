using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The microtransactions the in-game shop can sell (PORTING-POE2.md, wave 56), from data/poe2/mtx.json
/// (scripts/re/poe2/mtx.py): MtxTypes rows that have an MtxTypeGameSpecific row, by their shop id (MtxTypes column 18,
/// the id the web catalogue gives the item and a purchase, C→S 0x140, names). An owned one is sent as a record with its
/// HASH32 (S→C 0x227). Bundles and mystery boxes are not MtxTypes rows: the server does not know their contents.
/// </summary>
public sealed class Poe2Microtransactions
{
    public sealed record Mtx(string Id, int Row, uint Hash, string Name);

    public const string DefaultPath = "data/poe2/mtx.json";

    readonly IReadOnlyDictionary<string, Mtx> _byId;
    readonly IReadOnlyDictionary<uint, Mtx> _byHash;

    public Poe2Microtransactions(IEnumerable<Mtx> rows)
    {
        var byId = new Dictionary<string, Mtx>(StringComparer.Ordinal);
        var byHash = new Dictionary<uint, Mtx>();
        foreach (var m in rows)
        {
            byId.TryAdd(m.Id, m);
            byHash.TryAdd(m.Hash, m);
        }
        (_byId, _byHash) = (byId, byHash);
    }

    public static readonly Poe2Microtransactions Empty = new([]);

    public int Count => _byId.Count;

    /// <summary>The microtransaction a shop item id grants, or null. A guild item ("GuildVaalCacheStashSkin") is the same
    /// microtransaction as the personal one without the prefix when MtxTypes has no row of its own for it.</summary>
    public Mtx? Find(string shopId) =>
        _byId.GetValueOrDefault(shopId) ?? (shopId.StartsWith("Guild", StringComparison.Ordinal) ? _byId.GetValueOrDefault(shopId[5..]) : null);

    public Mtx? ByHash(uint hash) => _byHash.GetValueOrDefault(hash);

    /// <summary>The owned record of a microtransaction: id = its MtxTypes row + 1 (the record's own key, unique per
    /// row; PoE1's MtxCatalog does the same), its HASH32, empty name and description (the client names it from its
    /// own tables).</summary>
    public static InstanceMicrotransactions.Record Record(Mtx m) => new(m.Hash, (uint)m.Row + 1);

    /// <summary>The table in <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2Microtransactions Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return new([.. doc.RootElement.EnumerateArray().Select(e => new Mtx(e.GetProperty("id").GetString() ?? "",
            e.GetProperty("row").GetInt32(), e.GetProperty("hash").GetUInt32(),
            e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : ""))]);
    }
}
