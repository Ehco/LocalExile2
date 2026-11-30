using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The mystery boxes the in-game shop sells (PORTING-POE2.md, wave 58), from data/poe2/mystery-boxes.json
/// (scripts/re/poe2/mystery_boxes.py). A box is an MtxTypes row of its own (Metadata/Items/MicrotransactionCurrency/
/// MysteryBox..., MtxTypeGameSpecific Category 19): an unopened box is an owned record with that row's HASH32, opened from
/// the cosmetics panel. MysteryBoxes.dat ties the box's shop id and its bundle's to the row; the prizes come from the
/// shop's web catalogue (each box's "contents"), which gives no weights: every prize weighs 1 unless the file says
/// otherwise.
/// </summary>
public sealed class Poe2MysteryBoxes
{
    /// <summary>A prize: its shop id, MtxTypes row and HASH32, and its weight in the roll.</summary>
    public sealed record Prize(string Id, int Row, uint Hash, int Weight = 1);

    /// <summary>A box: its shop id, its bundle's shop id ("" for none) and how many boxes the bundle holds, its MtxTypes
    /// row and HASH32, and its prizes.</summary>
    public sealed record Box(string Id, string Bundle, int BundleCount, int Row, uint Hash, string Name, IReadOnlyList<Prize> Prizes);

    public const string DefaultPath = "data/poe2/mystery-boxes.json";

    readonly Dictionary<string, (Box Box, int Count)> _byShopId = new(StringComparer.Ordinal);
    readonly Dictionary<uint, Box> _byHash = [];

    public Poe2MysteryBoxes(IEnumerable<Box> boxes)
    {
        foreach (var b in boxes)
        {
            if (b.Prizes.Count == 0 || b.Prizes.All(p => p.Weight <= 0)) continue;
            _byShopId.TryAdd(b.Id, (b, 1));
            if (b.Bundle.Length > 0 && b.BundleCount > 0) _byShopId.TryAdd(b.Bundle, (b, b.BundleCount));
            _byHash.TryAdd(b.Hash, b);
        }
    }

    public static readonly Poe2MysteryBoxes Empty = new([]);

    public int Count => _byHash.Count;

    /// <summary>The box a shop item id buys and how many (1 for the box, its bundle's count for the bundle), or null.</summary>
    public (Box Box, int Count)? Find(string shopId) => _byShopId.TryGetValue(shopId, out var found) ? found : null;

    /// <summary>The box whose MtxTypes HASH32 is <paramref name="hash"/>, or null.</summary>
    public Box? ByHash(uint hash) => _byHash.GetValueOrDefault(hash);

    /// <summary>One prize of <paramref name="box"/> by weight, among those whose hash is not in <paramref name="owned"/>
    /// when there are any (no duplicate while an unowned prize is left), else among all of them.</summary>
    public static Prize Roll(Box box, IReadOnlySet<uint> owned, Random random)
    {
        var pool = box.Prizes.Where(p => p.Weight > 0 && !owned.Contains(p.Hash)).ToList();
        if (pool.Count == 0) pool = [.. box.Prizes.Where(p => p.Weight > 0)];
        long total = pool.Sum(p => (long)p.Weight);
        long pick = random.NextInt64(total);
        foreach (var p in pool)
        {
            if (pick < p.Weight) return p;
            pick -= p.Weight;
        }
        return pool[^1];
    }

    /// <summary>The table in <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2MysteryBoxes Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return new([.. doc.RootElement.EnumerateArray().Select(e => new Box(
            e.GetProperty("id").GetString() ?? "",
            e.TryGetProperty("bundle", out var bundle) ? bundle.GetString() ?? "" : "",
            e.TryGetProperty("bundleCount", out var count) ? count.GetInt32() : 0,
            e.GetProperty("row").GetInt32(), e.GetProperty("hash").GetUInt32(),
            e.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
            [.. e.GetProperty("prizes").EnumerateArray().Select(p => new Prize(p.GetProperty("id").GetString() ?? "",
                p.GetProperty("row").GetInt32(), p.GetProperty("hash").GetUInt32(),
                p.TryGetProperty("weight", out var w) ? w.GetInt32() : 1))]))]);
    }
}
