using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The shop's bundles (PORTING-POE2.md, wave 56, "Bundles"), from data/poe2/mtx-bundles.json (scripts/re/poe2/mtx.py,
/// written from the client's cached web catalogue: no game table lists them). A bundle is one catalogue item, bought
/// with one C→S 0x140 naming its own id; its parts are catalogue items: a cosmetic (an MtxTypes row, found in
/// <see cref="Poe2Microtransactions"/> by its id, else by the catalogue's itemHash) or something else (a stash tab, a
/// character slot, a mystery box: itemHash 0), which only an <see cref="IPoe2ShopPartGrants"/> can grant.
/// </summary>
public sealed class Poe2ShopBundles
{
    /// <summary>One part of a bundle: a catalogue item id, how many, and the catalogue's itemHash (0 when it is not a
    /// cosmetic).</summary>
    public sealed record Part(string Id, int Quantity, uint Hash);

    /// <summary>A bundle: its catalogue id, name, cost in points and guild flag, and its parts.</summary>
    public sealed record Bundle(string Id, string Name, uint Cost, bool Guild, IReadOnlyList<Part> Parts);

    public const string DefaultPath = "data/poe2/mtx-bundles.json";

    readonly IReadOnlyDictionary<string, Bundle> _byId;

    public Poe2ShopBundles(IEnumerable<Bundle> bundles)
    {
        var byId = new Dictionary<string, Bundle>(StringComparer.Ordinal);
        foreach (var b in bundles) byId.TryAdd(b.Id, b);
        _byId = byId;
    }

    public static readonly Poe2ShopBundles Empty = new([]);

    public int Count => _byId.Count;

    /// <summary>The bundle with this catalogue id, or null.</summary>
    public Bundle? Find(string shopId) => _byId.GetValueOrDefault(shopId);

    /// <summary>The bundles in <paramref name="path"/>, or <see cref="Empty"/> without the file.</summary>
    public static Poe2ShopBundles Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return new([.. doc.RootElement.EnumerateArray().Select(e => new Bundle(
            e.GetProperty("id").GetString() ?? "",
            e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            e.TryGetProperty("cost", out var c) ? c.GetUInt32() : 0,
            e.TryGetProperty("guild", out var g) && g.GetBoolean(),
            [.. e.GetProperty("parts").EnumerateArray().Select(p => new Part(p.GetProperty("id").GetString() ?? "",
                p.TryGetProperty("quantity", out var q) ? q.GetInt32() : 1,
                p.TryGetProperty("hash", out var h) ? h.GetUInt32() : 0))]))]);
    }
}

/// <summary>
/// Grants the parts of a bundle that are not cosmetics: stash tabs, character slots, mystery boxes, guild features
/// (catalogue ids such as "StashTab", "PremiumQuadTab", "CharacterSlot", "MysteryPackCurseOfTheAllflameBox"). The
/// session asks <see cref="CanGrant"/> for every such part before it takes the points, and refuses the whole bundle
/// when one says no, so a player never pays for a part that does not arrive; then <see cref="Grant"/> for each.
/// Both run inside the session's lock. Not implemented yet: without one every bundle with such a part is refused.
/// </summary>
public interface IPoe2ShopPartGrants
{
    /// <summary>Whether <paramref name="quantity"/> of the catalogue item <paramref name="itemId"/> can be granted now.</summary>
    bool CanGrant(string itemId, int quantity);

    /// <summary>Grants them (called only after <see cref="CanGrant"/> said yes for every part of the bundle).</summary>
    void Grant(string itemId, int quantity);
}
