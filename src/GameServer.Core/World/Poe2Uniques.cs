using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// PoE2's unique items (PORTING-POE2.md, wave 70), from data/poe2/uniques.json (scripts/re/poe2/uniques.py): each one's
/// base, fixed mods (Mods rows, GenerationType 3, matched by stats and ranges to poe2db's lines), name word and art.
/// The client knows a unique only by what the item data says: rarity 3 (<see cref="ItemRarity.Unique"/>), the name as
/// one Words HASH32 (the magic properties' bit 8, as PoE1's uniques and the rares' two words), the art as the Base
/// component's ItemVisualIdentity (the UniqueStashLayout row's, not the base's), and the mods by HASH16.
/// This class makes such items; which unique drops where and how often is the drop code's (<see cref="Droppable"/>).
/// </summary>
public sealed class Poe2Uniques
{
    public const string DefaultPath = "data/poe2/uniques.json";

    /// <summary>A unique mod: its Mods Id and HASH16, the stats in the row's order with their ranges, and whether the
    /// tooltip shows it among the implicits (a unique's own implicit replaces the base's).</summary>
    public sealed record UniqueMod(string Id, ushort Hash, Poe2Items.ModRange[] Stats, bool Implicit = false, string? Text = null);

    /// <summary>A unique: name, Words HASH32 (null: the client's words have no such name), base BaseItemTypes Id, art
    /// (null: the base's), UniqueStashTypes Id, the level and attributes the game requires, poe2db's section and release,
    /// <paramref name="Legacy"/> when this client's UniqueStashLayout has no row for it (not in the unique collection: an
    /// older or removed unique), its mods, and <paramref name="Gold"/>: UniqueGoldPrices' Price for its name word, the gold
    /// the client adds to the base's value (0x1426fb140; 0 without a row; uniques.py writes it). <paramref name="Source"/>:
    /// the only monster or area it drops from, confirmed and entered by hand; null: the global pool.</summary>
    public sealed record Unique(string Name, uint? Word, string Base, ushort? VisualIdentity, string? Stash, int Level,
        Poe2Items.AttributeValues? Attributes, string? Section, string? Release, bool Legacy, UniqueMod[] Mods, int Gold = 0,
        Poe2UniqueSource? Source = null);

    public static readonly Poe2Uniques Empty = new([]);

    static Poe2Uniques _current = Empty;

    /// <summary>The table the sessions use (a save's uniques, a worn unique's stats); the Gateway loads it at start
    /// (<see cref="Load"/>), as it sets <see cref="Poe2Items.DropChance"/>. Empty until then.</summary>
    public static Poe2Uniques Current
    {
        get => Volatile.Read(ref _current);
        set => Volatile.Write(ref _current, value ?? Empty);
    }

    private readonly IReadOnlyList<Unique> _all;
    private readonly Dictionary<string, Unique> _byName;
    private readonly Dictionary<uint, Unique> _byWord;
    private readonly Dictionary<ushort, UniqueMod> _mods;

    public Poe2Uniques(IEnumerable<Unique> uniques)
    {
        _all = [.. uniques];
        _byName = _all.GroupBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        _byWord = _all.Where(u => u.Word is not null).GroupBy(u => u.Word!.Value).ToDictionary(g => g.Key, g => g.First());
        _mods = _all.SelectMany(u => u.Mods).GroupBy(m => m.Hash).ToDictionary(g => g.Key, g => g.First());
    }

    public IReadOnlyList<Unique> All => _all;
    public int Count => _all.Count;

    public Unique? ByName(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The unique an item's name word names (what a save keeps), or null.</summary>
    public Unique? ByWord(uint word) => _byWord.GetValueOrDefault(word);

    /// <summary>A unique mod by HASH16 (for the stats of a worn unique), or null.</summary>
    public UniqueMod? ModByHash(ushort hash) => _mods.GetValueOrDefault(hash);

    /// <summary>The uniques of a base (BaseItemTypes Id).</summary>
    public IReadOnlyList<Unique> ForBase(string baseId) => [.. _all.Where(u => string.Equals(u.Base, baseId, StringComparison.OrdinalIgnoreCase))];

    /// <summary>The uniques that may drop at an item level: in this client's unique collection (not legacy), with a name
    /// word, a base the server knows and can send, and the base's drop level reached. No weights: those are the drop
    /// code's.</summary>
    public IEnumerable<Unique> Droppable(int itemLevel, IReadOnlyDictionary<string, Poe2Items.ItemType> types) =>
        _all.Where(u => !u.Legacy && u.Word is not null && types.TryGetValue(u.Base, out var t) && t.DropLevel <= itemLevel
            && Item.CanSerialize(t.Components));

    /// <summary>
    /// The unique as an item: its base with rarity <see cref="ItemRarity.Unique"/>, the name word, the unique's art, the
    /// base's implicits rolled (or the unique's own implicits instead when it has any), each fixed mod rolled in its range
    /// on <paramref name="random"/>, the unique's level requirement, <paramref name="itemLevel"/>. Unidentified when
    /// <paramref name="identified"/> is false (a drop: the client then shows the base's name until a Scroll of Wisdom).
    /// Null when the base is not in <paramref name="types"/> or its components cannot be sent.
    /// </summary>
    public Item? Create(Unique unique, IReadOnlyDictionary<string, Poe2Items.ItemType> types, Random random, int itemLevel = 1,
        bool identified = true)
    {
        if (!types.TryGetValue(unique.Base, out var type) || !Item.CanSerialize(type.Components)) return null;
        var item = Poe2Items.Create(type, 1, random);
        if (!item.Components.Contains("Mods")) return null;
        static ItemMod Roll(UniqueMod m, ModSection section, Random random) =>
            new(section, m.Hash, [.. m.Stats.Select(s => random.Next(Math.Min(s.Min, s.Max), Math.Max(s.Min, s.Max) + 1))]);
        var own = unique.Mods.Where(m => m.Implicit).Select(m => Roll(m, ModSection.Implicit, random)).ToList();
        var explicits = unique.Mods.Where(m => !m.Implicit).Select(m => Roll(m, ModSection.Explicit, random)).ToList();
        item = item with
        {
            Rarity = ItemRarity.Unique, Identified = identified, ItemLevel = (byte)Math.Clamp(itemLevel, 1, 100),
            VisualIdentity = unique.VisualIdentity is ushort art && art != 0 ? art : item.VisualIdentity,
            NameWords = unique.Word is uint word ? [word] : [],
            Mods = [.. own.Count > 0 ? own : item.Mods.Where(m => m.Section == ModSection.Implicit), .. explicits],
            RequiredLevel = Math.Max(unique.Level, 1),
        };
        return WithReflection(item, types);
    }

    // UniqueGrantsReflection1 maps to SkillGems 1488. Earlier saves may have only the name word.
    internal const uint ReflectionGemHash = 1251456464;
    internal const int ReflectionLevel = 20;
    internal static bool IsReflectionWeapon(Item item) =>
        item is { TypeHash: 168880640, Rarity: ItemRarity.Unique } &&
        (item.Mods.Any(m => m.Hash == 61743) || item.NameWords is [2584912558u, ..]);

    // Drops and Orb of Chance share Create. Prepare the nested item even for an unidentified drop:
    // Item.Poe2Mods hides it until identification, which changes only the Identified flag.
    internal static Item WithReflection(Item item, IReadOnlyDictionary<string, Poe2Items.ItemType> types, Poe2Gems? gems = null)
    {
        if (!IsReflectionWeapon(item)) return item;
        var gem = gems?.FindHash(ReflectionGemHash);
        if (gem is not null && gem.Effect.Id != "ReflectionPlayer") return item;
        var type = types.GetValueOrDefault(gem?.Id ?? "Metadata/Items/Gems/SkillGemReflection");
        if (type is not null && type.Hash != ReflectionGemHash) return item;
        var nested = new Item(ReflectionGemHash, type?.Components ?? ["Base", "SkillGem", "Quality", "Sockets"],
            type?.VisualIdentity ?? 0)
        {
            GemExperience = gem?.ItemExperience(ReflectionLevel) ?? Poe2Gems.RegularExperience[ReflectionLevel - 1],
            Sockets = [.. Enumerable.Repeat(new ItemSocket(Poe2Items.SupportSocketColour), 5)],
        };
        return item with { InherentSkill = nested };
    }

    /// <summary>The unique named <paramref name="name"/> as an item (<see cref="Create(Unique, IReadOnlyDictionary{string, Poe2Items.ItemType}, Random, int, bool)"/>),
    /// or null for an unknown name.</summary>
    public Item? Create(string name, IReadOnlyDictionary<string, Poe2Items.ItemType> types, Random random, int itemLevel = 1,
        bool identified = true) => ByName(name) is { } u ? Create(u, types, random, itemLevel, identified) : null;

    /// <summary>The drops' unique pool (wave 71's <see cref="Poe2UniquePool"/>): every unique <see cref="Droppable"/> at
    /// any level, each as likely (no public weights), gated by its base's DropLevel and its source; dropped unidentified.</summary>
    public Poe2UniquePool DropPool(IReadOnlyDictionary<string, Poe2Items.ItemType> types) => new(
        [.. Droppable(100, types).Select(u => new Poe2UniqueDrop(u.Name, u.Base, Weight: 1, DropLevel: types[u.Base].DropLevel,
            OnlyFrom: u.Source?.Id, OnlyFromKind: u.Source?.Kind ?? Poe2UniqueSourceKind.Monster))],
        (drop, itemLevel, random) => Create(drop.Name, types, random, itemLevel, identified: false));

    /// <summary>The Orb of Chance's unique for a base (wave 72's <c>UniqueRoller</c>): one of the base's uniques that the
    /// client can name (not legacy, a name word), as likely as each other, identified; null when the base has none. The orb
    /// itself puts the base's item level on it (<see cref="Poe2Crafting.Chance"/>).</summary>
    public Item? ChanceUnique(Poe2Items.ItemType type, IReadOnlyDictionary<string, Poe2Items.ItemType> types, Random random, int itemLevel = 1)
    {
        var candidates = ForBase(type.Id).Where(u => !u.Legacy && u.Word is not null).ToList();
        return candidates.Count == 0 ? null : Create(candidates[random.Next(candidates.Count)], types, random, itemLevel);
    }

    /// <summary>A saved unique back (rarity 3 and its name word): the unique the word names, its art, and each saved mod
    /// that is still one of the unique's own with a value per stat (the client stops on an unknown mod or a wrong count);
    /// null when the word names no unique (the session keeps such a record out of its grids and in the save).</summary>
    public Item? Restore(Item baseItem, uint word, IEnumerable<ItemMod> saved, bool identified)
    {
        if (ByWord(word) is not { } unique) return null;
        var mine = unique.Mods.ToDictionary(m => m.Hash);
        var mods = saved.Where(m => mine.TryGetValue(m.Hash, out var u) && u.Stats.Length == m.Values.Count).ToList();
        return baseItem with
        {
            Rarity = ItemRarity.Unique, Identified = identified, NameWords = [word],
            VisualIdentity = unique.VisualIdentity is ushort art && art != 0 ? art : baseItem.VisualIdentity,
            Mods = [.. mods.Any(m => mine[m.Hash].Implicit) ? [] : baseItem.Mods.Where(m => m.Section == ModSection.Implicit),
                .. mods.Select(m => m with { Section = mine[m.Hash].Implicit ? ModSection.Implicit : ModSection.Explicit })],
        };
    }

    /// <summary>The uniques by the file; an empty table without it.</summary>
    public static Poe2Uniques Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var list = new List<Unique>();
        foreach (var u in doc.RootElement.EnumerateArray())
        {
            if (u.GetProperty("base").ValueKind != JsonValueKind.String) continue;
            Poe2Items.AttributeValues? attributes = null;
            if (u.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Object && a.EnumerateObject().Any())
                attributes = new(Int(a, "Str"), Int(a, "Dex"), Int(a, "Int"));
            list.Add(new(u.GetProperty("name").GetString()!, u.TryGetProperty("word", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetUInt32() : null,
                u.GetProperty("base").GetString()!,
                u.TryGetProperty("visualIdentity", out var v) && v.ValueKind == JsonValueKind.Number ? (ushort)v.GetInt32() : null,
                Str(u, "stash"), u.TryGetProperty("level", out var l) ? l.GetInt32() : 1, attributes, Str(u, "section"), Str(u, "release"),
                u.TryGetProperty("legacy", out var leg) && leg.GetBoolean(),
                [.. u.GetProperty("mods").EnumerateArray().Select(m => new UniqueMod(m.GetProperty("id").GetString()!, (ushort)m.GetProperty("hash").GetInt32(),
                    [.. m.GetProperty("stats").EnumerateArray().Select(s => new Poe2Items.ModRange(s.GetProperty("id").GetString()!,
                        s.GetProperty("min").GetInt32(), s.GetProperty("max").GetInt32()))],
                    m.TryGetProperty("implicit", out var i) && i.GetBoolean(), Str(m, "text")))],
                Int(u, "gold"), Source(u)));
        }
        return new(list);
    }

    // "source": {"monster": MonsterVarieties Id} or {"area": WorldAreas Id}. One that cannot be read drops nowhere: a
    // restricted unique must not become a global drop.
    static Poe2UniqueSource? Source(JsonElement unique)
    {
        if (!unique.TryGetProperty("source", out var s) || s.ValueKind == JsonValueKind.Null) return null;
        var (monster, area) = s.ValueKind == JsonValueKind.Object ? (Str(s, "monster"), Str(s, "area")) : (null, null);
        return (monster, area) switch
        {
            (string id, null) => new(Poe2UniqueSourceKind.Monster, id),
            (null, string id) => new(Poe2UniqueSourceKind.Area, id),
            _ => new(Poe2UniqueSourceKind.Monster, ""),
        };
    }

    static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;

    static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
