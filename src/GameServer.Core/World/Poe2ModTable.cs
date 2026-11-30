using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 item modifiers (PORTING-POE2.md, waves 39, 42 and 69), from data/poe2/mods.json (scripts/re/poe2/mods.py):
/// the Mods.datc64 rows an item can get, each with its <see cref="Mod.Source"/> (the regular prefixes and suffixes, the
/// desecrated ones, the Vaal Orb's corrupted implicits, the essences' own rows). An item may get a mod when:
/// <list type="bullet">
/// <item>the mod is of the item's domain (BaseItemTypes.ModDomain: <see cref="ItemDomain"/>, <see cref="FlaskDomain"/>
/// for flasks and charms, <see cref="JewelDomain"/>; <see cref="DomainOf"/>), of the pool asked for, and of the kind;</item>
/// <item>the item level reaches the mod's level;</item>
/// <item>the first of the mod's spawn tags that the item has gives a positive weight (PoE1's rule). The item's tags are its
/// type's (<see cref="Poe2Items.ItemType.Tags"/>) plus the tags its mods add (<see cref="Mod.AddsTags"/>: a wand with a
/// fire spell damage prefix gets no_cold_spell_mods ...);</item>
/// <item>no mod already on it shares a family.</item>
/// </list>
/// Among those, a mod is drawn by its weight. The client's weights are all 0 or 1 on this build; mods.py puts poe2db's
/// in their place (scripts/re/poe2/poe2db-mods.json; a weight poe2db does not know is a guess, <see cref="Mod.Guessed"/>).
/// </summary>
public sealed class Poe2ModTable
{
    public const string DefaultPath = "data/poe2/mods.json";
    public const string Prefix = "prefix", Suffix = "suffix", Corrupted = "corrupted";

    /// <summary>The pools a mod comes from (mods.json "source").</summary>
    public const string Regular = "regular", Desecrated = "desecrated", CorruptedPool = "corrupted",
        CorruptionUpgrade = "corruption_upgrade", Essence = "essence";

    /// <summary>Mods.Domain / BaseItemTypes.ModDomain: equipment, flasks and charms, jewels.</summary>
    public const int ItemDomain = 1, FlaskDomain = 2, JewelDomain = 11, DesecratedDomain = 28;

    /// <summary>A stat a mod sets, rolled between <paramref name="Min"/> and <paramref name="Max"/>.</summary>
    public sealed record ModStat(string Id, int Min, int Max);

    /// <summary>A Mods row: its Id and HASH16 (the item data names the mod by it), affix text, kind (<see cref="Prefix"/>,
    /// <see cref="Suffix"/> or <see cref="Corrupted"/>), the item level it needs, ModType row, ModFamily Ids, stats (as many
    /// as the client counts) and spawn weights by tag. <paramref name="Gold"/> is its GoldModPrices row (Value,
    /// BasePricePercent), what it adds to a vendor's price (<see cref="Poe2Shops.ItemValue"/>). <paramref name="Source"/>
    /// is its pool (<see cref="Regular"/> ...), <paramref name="Domain"/> its Mods.Domain, <paramref name="ModTags"/> its own
    /// tags (Mods.ImplicitTags: "attribute", "life", "attack" ...), <paramref name="AddsTags"/> the tags it gives the item
    /// (Mods.Tags), <paramref name="Essences"/> the essences that grant it (BaseItemTypes Id, the ItemClasses Ids it is for; EssenceMods.datc64) and
    /// <paramref name="Guessed"/> the spawn tags whose weight is a guess. Older files lack the last ones: a regular item
    /// mod.</summary>
    public sealed record Mod(string Id, ushort Hash, string Name, string Kind, int Level, int Type,
        IReadOnlyList<string> Families, IReadOnlyList<ModStat> Stats, IReadOnlyList<(string Tag, int Weight)> SpawnWeights,
        (int Value, int BasePercent)? Gold = null, string Source = Regular, int Domain = ItemDomain,
        IReadOnlyList<string>? ModTags = null, IReadOnlyList<string>? AddsTags = null,
        IReadOnlyList<(string Essence, IReadOnlyList<string> Classes)>? Essences = null, IReadOnlyList<string>? Guessed = null)
    {
        public bool IsAffix => Kind is Prefix or Suffix;
        public bool HasModTag(string tag) => ModTags?.Contains(tag) == true;
    }

    /// <summary>Which mods a roll may draw beyond the item's own rules: the pool (<paramref name="Source"/>), a lowest mod
    /// level (<paramref name="MinimumLevel"/>: the Greater and Perfect orbs' "minimum modifier level"), a mod tag the mod
    /// must have or must not have (an omen's "of a type"), any other test (<paramref name="Filter"/>), and the domain when
    /// not the item's (null: <see cref="DomainOf"/>; the desecrated pool always uses <see cref="DesecratedDomain"/>).</summary>
    public sealed record ModRollOptions(string Source = Regular, int MinimumLevel = 0, string? RequiredModTag = null,
        string? ExcludedModTag = null, Func<Mod, bool>? Filter = null, int? Domain = null)
    {
        public static readonly ModRollOptions Default = new();
    }

    /// <summary>A Words.datc64 row a rare item's name is made of (wave 42): its HASH32 (what the item data sends), text,
    /// word list (<see cref="FirstWords"/> or <see cref="SecondWords"/>) and spawn weights by tag.</summary>
    public sealed record Word(uint Hash, string Text, int List, IReadOnlyList<(string Tag, int Weight)> SpawnWeights);

    /// <summary>The Words lists of a rare item's name: "Dire" + " Bind" (PoE1's ItemPrefix / ItemSuffix lists).</summary>
    public const int FirstWords = 1, SecondWords = 2;

    /// <summary>data/poe2/words.json beside the mods (scripts/re/poe2/mods.py).</summary>
    public const string WordsFile = "words.json";

    public static readonly Poe2ModTable Empty = new([]);

    private readonly IReadOnlyList<Mod> _mods;
    private readonly IReadOnlyList<Word> _words;
    private readonly Dictionary<ushort, Mod> _byHash;
    private readonly Dictionary<string, Mod> _byId;

    public Poe2ModTable(IEnumerable<Mod> mods, IEnumerable<Word>? words = null)
    {
        _mods = [.. mods];
        _words = [.. words ?? []];
        _byHash = _mods.GroupBy(m => m.Hash).ToDictionary(g => g.Key, g => g.First());
        _byId = _mods.GroupBy(m => m.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
    }

    public int Count => _mods.Count;
    public IReadOnlyList<Mod> Mods => _mods;
    public IReadOnlyList<Word> Words => _words;

    public Mod? ByHash(ushort hash) => _byHash.GetValueOrDefault(hash);
    public Mod? ById(string id) => _byId.GetValueOrDefault(id);

    /// <summary>The mods by the file, with the rare name words of <see cref="WordsFile"/> beside it; an empty table
    /// without the mods.</summary>
    public static Poe2ModTable Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return new(doc.RootElement.EnumerateArray().Select(ReadMod).ToList(),
            LoadWords(Path.Combine(Path.GetDirectoryName(path) ?? "", WordsFile)));
    }

    static Mod ReadMod(JsonElement m)
    {
        static string[]? Strings(JsonElement m, string name) =>
            m.TryGetProperty(name, out var a) ? [.. a.EnumerateArray().Select(s => s.GetString()!)] : null;
        var weights = m.GetProperty("spawnWeights").EnumerateArray().ToList();
        return new Mod(
            m.GetProperty("id").GetString()!, (ushort)m.GetProperty("hash").GetInt32(), m.GetProperty("name").GetString() ?? "",
            m.GetProperty("kind").GetString()!, m.GetProperty("level").GetInt32(), m.GetProperty("type").GetInt32(),
            Strings(m, "families") ?? [],
            [.. m.GetProperty("stats").EnumerateArray().Select(s => new ModStat(s[0].GetString()!, s[1].GetInt32(), s[2].GetInt32()))],
            [.. weights.Select(w => (w[0].GetString()!, w[1].GetInt32()))],
            m.TryGetProperty("gold", out var g) ? (g[0].GetInt32(), g[1].GetInt32()) : null,
            m.TryGetProperty("source", out var s) ? s.GetString() ?? Regular : Regular,
            m.TryGetProperty("domain", out var d) ? d.GetInt32() : ItemDomain,
            Strings(m, "modTags"), Strings(m, "addsTags"),
            m.TryGetProperty("essences", out var e) ? [.. e.EnumerateArray().Select(x => (x[0].GetString()!, (IReadOnlyList<string>)[.. x[1].EnumerateArray().Select(c => c.GetString()!)]))] : null,
            [.. weights.Where(w => w.GetArrayLength() > 2).Select(w => w[0].GetString()!)]);
    }

    static List<Word> LoadWords(string path)
    {
        if (!File.Exists(path)) return [];
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return [.. doc.RootElement.EnumerateArray().Select(w => new Word(w.GetProperty("hash").GetUInt32(), w.GetProperty("text").GetString() ?? "",
            w.GetProperty("list").GetInt32(), [.. w.GetProperty("spawnWeights").EnumerateArray().Select(s => (s[0].GetString()!, s[1].GetInt32()))]))];
    }

    /// <summary>A rare item's name for these tags: a word of <see cref="FirstWords"/> and one of <see cref="SecondWords"/>,
    /// each by weight (the first of its spawn tags the item has, as for mods); empty when a list has none.</summary>
    public IReadOnlyList<uint> RareName(IReadOnlyCollection<string> tags, Random random)
    {
        uint? Draw(int list)
        {
            var words = _words.Where(w => w.List == list).Select(w => (w, Weight: WeightOf(w.SpawnWeights, tags))).Where(p => p.Weight > 0).ToList();
            if (words.Count == 0) return null;
            long pick = random.NextInt64(words.Sum(p => (long)p.Weight));
            foreach (var (word, weight) in words)
            {
                if (pick < weight) return word.Hash;
                pick -= weight;
            }
            return words[^1].w.Hash;
        }
        return Draw(FirstWords) is uint first && Draw(SecondWords) is uint second ? [first, second] : [];
    }

    /// <summary>"Dire Bind" from the keys (for logs).</summary>
    public string NameOf(IReadOnlyList<uint> keys) => string.Concat(keys.Select(k => _words.FirstOrDefault(w => w.Hash == k)?.Text ?? $"[{k:x8}]"));

    static int WeightOf(IReadOnlyList<(string Tag, int Weight)> weights, IReadOnlyCollection<string> tags)
    {
        foreach (var (tag, weight) in weights)
            if (tags.Contains(tag)) return weight;
        return 0;
    }

    /// <summary>The mod's weight on an item with these tags: the first of its spawn tags the item has (0 when none).</summary>
    public static int Weight(Mod mod, IReadOnlyCollection<string> tags) => WeightOf(mod.SpawnWeights, tags);

    /// <summary>The mod domain of an item with these tags (BaseItemTypes.ModDomain, which the tags follow): flasks and
    /// charms ("flask") <see cref="FlaskDomain"/>, jewels ("jewel") <see cref="JewelDomain"/>, the rest
    /// <see cref="ItemDomain"/>.</summary>
    public static int DomainOf(IReadOnlyCollection<string> tags) =>
        tags.Contains("flask") ? FlaskDomain : tags.Contains("jewel") ? JewelDomain : ItemDomain;

    /// <summary>The domain of an item type (<see cref="DomainOf(IReadOnlyCollection{string})"/> of its tags).</summary>
    public static int DomainOf(Poe2Items.ItemType type) => DomainOf(TagsOf(type));

    /// <summary>A type's tags ("default" without any).</summary>
    public static IReadOnlyCollection<string> TagsOf(Poe2Items.ItemType type) => type.Tags is { } t ? t.ToHashSet() : ["default"];

    /// <summary>The tags an item with these mods has: its type's and those its mods add (<see cref="Mod.AddsTags"/>).</summary>
    public IReadOnlyCollection<string> ItemTags(IReadOnlyCollection<string> tags, IEnumerable<ItemMod> mods)
    {
        var adds = mods.Select(m => ByHash(m.Hash)?.AddsTags).Where(a => a is { Count: > 0 }).SelectMany(a => a!).ToList();
        if (adds.Count == 0) return tags;
        var all = new HashSet<string>(tags);
        all.UnionWith(adds);
        return all;
    }

    /// <summary>The mods of <paramref name="kind"/> (null: either affix kind) an item of these tags and level may gain
    /// beside <paramref name="existing"/>, with their weights: of the item's domain and the options' pool, level reached
    /// (and at least <see cref="ModRollOptions.MinimumLevel"/>), a positive weight for the item's tags with what its mods
    /// add, no family in common with a mod on it, not already on it, and the options' tag tests.</summary>
    public IEnumerable<(Mod Mod, int Weight)> Candidates(IReadOnlyCollection<string> tags, int itemLevel, string? kind,
        IEnumerable<ItemMod> existing, ModRollOptions? options = null)
    {
        options ??= ModRollOptions.Default;
        var existingList = existing as IReadOnlyList<ItemMod> ?? [.. existing];
        var have = existingList.Select(m => ByHash(m.Hash)).OfType<Mod>().ToList();
        var families = have.SelectMany(m => m.Families).ToHashSet();
        var itemTags = ItemTags(tags, existingList);
        int domain = options.Source == Desecrated ? DesecratedDomain : options.Domain ?? DomainOf(tags);
        bool corrupted = options.Source is CorruptedPool or CorruptionUpgrade;
        foreach (var mod in _mods)
        {
            if (mod.Source != options.Source || mod.Domain != domain) continue;
            if (kind is not null ? mod.Kind != kind : corrupted ? mod.Kind != Corrupted : !mod.IsAffix) continue;
            if (mod.Level > itemLevel || mod.Level < options.MinimumLevel) continue;
            if (have.Any(h => h.Hash == mod.Hash) || mod.Families.Any(families.Contains)) continue;
            if (options.RequiredModTag is { } need && !mod.HasModTag(need)) continue;
            if (options.ExcludedModTag is { } not && mod.HasModTag(not)) continue;
            if (options.Filter is { } filter && !filter(mod)) continue;
            int weight = Weight(mod, itemTags);
            if (weight > 0) yield return (mod, weight);
        }
    }

    /// <summary>One mod picked by weight among the <see cref="Candidates"/>, its values rolled; null when none fits.</summary>
    public ItemMod? Roll(IReadOnlyCollection<string> tags, int itemLevel, string? kind, IEnumerable<ItemMod> existing, Random random,
        ModRollOptions? options = null) =>
        Pick(Candidates(tags, itemLevel, kind, existing, options).ToList(), random) is { } mod ? Rolled(mod, random) : null;

    /// <summary>One of the candidates by weight (null for none).</summary>
    public static Mod? Pick(IReadOnlyList<(Mod Mod, int Weight)> candidates, Random random)
    {
        long total = candidates.Sum(c => (long)c.Weight);
        if (total <= 0) return null;
        long pick = random.NextInt64(total);
        foreach (var (mod, weight) in candidates)
        {
            if (pick < weight) return mod;
            pick -= weight;
        }
        return candidates[^1].Mod;
    }

    /// <summary>The chance of each candidate (weight / total), for checks and tools.</summary>
    public IReadOnlyList<(Mod Mod, double Chance)> Chances(IReadOnlyCollection<string> tags, int itemLevel, string? kind,
        IEnumerable<ItemMod> existing, ModRollOptions? options = null)
    {
        var candidates = Candidates(tags, itemLevel, kind, existing, options).ToList();
        double total = candidates.Sum(c => (double)c.Weight);
        return [.. candidates.Select(c => (c.Mod, c.Weight / total))];
    }

    /// <summary>A mod of the row with each stat rolled in its range: explicit for an affix, an enchantment for a corrupted
    /// implicit (the Vaal Orb's; poe2db calls them corrupted enchantments, the magic properties' bit 6 list; not checked
    /// live).</summary>
    public static ItemMod Rolled(Mod mod, Random random) =>
        new(mod.Kind == Corrupted ? ModSection.Enchant : ModSection.Explicit, mod.Hash, [.. mod.Stats.Select(s => random.Next(s.Min, s.Max + 1))]);

    /// <summary>Whether a mod read back from a save can be sent: the table knows its hash and it carries one value per
    /// stat (the client counts them from its own row and stops on a mismatch).</summary>
    public bool Fits(ItemMod mod) => ByHash(mod.Hash) is { } row && row.Stats.Count == mod.Values.Count;

    /// <summary>The kind (<see cref="Prefix"/> / <see cref="Suffix"/> / <see cref="Corrupted"/>) of a mod on an item, or
    /// null for an unknown one.</summary>
    public string? KindOf(ItemMod mod) => ByHash(mod.Hash)?.Kind;

    // ---- affix limits and whole-item rolls (wave 69) ----

    /// <summary>A rarity's prefixes (and as many suffixes) before implicits move them: magic 1, rare 3 (Rarity.datc64's
    /// magic 1–2 and rare 4–6 mods), a rare jewel 2 (jewels have at most four mods); flasks and charms are never rare, so
    /// the magic limit holds for them. Any other rarity is given the magic limit (as before wave 69).</summary>
    public static int BaseAffixLimit(Poe2Items.ItemType type, ItemRarity rarity) => rarity switch
    {
        ItemRarity.Rare => DomainOf(type) switch
        {
            JewelDomain => 2,
            FlaskDomain => Poe2Currency.MagicAffixes,
            _ => Poe2Currency.RareAffixes,
        },
        _ => Poe2Currency.MagicAffixes,
    };

    /// <summary>Whether an item of the type can be of the rarity: flasks and charms are normal or magic only.</summary>
    public static bool AllowsRarity(Poe2Items.ItemType type, ItemRarity rarity) =>
        rarity != ItemRarity.Rare || DomainOf(type) != FlaskDomain;

    /// <summary>The prefixes and suffixes an item still has room for under <paramref name="rarity"/>'s limits
    /// (<see cref="Poe2Currency.AffixLimits"/>, which the implicits move).</summary>
    public (int Prefixes, int Suffixes) OpenAffixes(Item item, Poe2Items.ItemType type, ItemRarity rarity)
    {
        var (maxPrefixes, maxSuffixes) = Poe2Currency.AffixLimits(item, type, rarity);
        var explicits = item.Mods.Where(m => m.Section == ModSection.Explicit).ToList();
        return (maxPrefixes - explicits.Count(m => KindOf(m) == Prefix), maxSuffixes - explicits.Count(m => KindOf(m) == Suffix));
    }

    /// <summary>One more explicit mod for the item, of a kind it still has room for under <paramref name="rarity"/>
    /// (default: its own; either kind by weight when both are open), from the options' pool; null when none fits. What
    /// Augmentation, Regal and Exalted Orbs, essences and desecration need.</summary>
    public ItemMod? RollAffix(Item item, Poe2Items.ItemType type, Random random, ModRollOptions? options = null, ItemRarity? rarity = null,
        string? kind = null)
    {
        var (prefixes, suffixes) = OpenAffixes(item, type, rarity ?? item.Rarity);
        string? open = (prefixes > 0, suffixes > 0) switch
        {
            (true, true) => null,
            (true, false) => Prefix,
            (false, true) => Suffix,
            _ => "",
        };
        if (open == "" || kind is not null && open is not null && open != kind) return null;
        return Roll(TagsOf(type), Math.Max(1, (int)item.ItemLevel), kind ?? open, item.Mods, random, options);
    }

    /// <summary>Up to <paramref name="count"/> new explicit mods, one after another as <see cref="RollAffix"/> rolls them
    /// (each seeing the ones before); fewer when the item runs out of room or candidates.</summary>
    public IReadOnlyList<ItemMod> RollAffixes(Item item, Poe2Items.ItemType type, ItemRarity rarity, int count, Random random,
        ModRollOptions? options = null)
    {
        var added = new List<ItemMod>();
        var current = item;
        for (int i = 0; i < count && RollAffix(current, type, random, options, rarity) is { } mod; i++)
        {
            added.Add(mod);
            current = current with { Mods = [.. current.Mods, mod] };
        }
        return added;
    }

    /// <summary>A corrupted implicit for the item (the Vaal Orb's outcome that adds one): from <see cref="CorruptedPool"/>
    /// by the item's tags, as an enchantment; null when none fits.</summary>
    public ItemMod? RollCorruptedImplicit(Item item, Poe2Items.ItemType type, Random random) =>
        Roll(TagsOf(type), Math.Max(1, (int)item.ItemLevel), Corrupted, item.Mods.Where(m => m.Section == ModSection.Enchant), random,
            new ModRollOptions(CorruptedPool, Domain: DomainOf(type)));

    /// <summary>The tiers of the mod's ladder an item of these tags can roll: the mods of its pool, kind, ModType and
    /// families that have a weight for the tags, highest level first (poe2db's tier 1 is the best).</summary>
    public IReadOnlyList<Mod> Ladder(Mod mod, IReadOnlyCollection<string> tags) =>
        [.. _mods.Where(m => m.Source == mod.Source && m.Kind == mod.Kind && m.Type == mod.Type && m.Domain == mod.Domain
                && m.Families.SequenceEqual(mod.Families) && (Weight(m, tags) > 0 || m.Hash == mod.Hash))
            .OrderByDescending(m => m.Level).ThenByDescending(m => m.Stats.Sum(s => s.Max))];

    /// <summary>The mod's tier for these tags (1 = the highest level), 0 when it is not on the ladder.</summary>
    public int TierOf(Mod mod, IReadOnlyCollection<string> tags)
    {
        var ladder = Ladder(mod, tags);
        for (int i = 0; i < ladder.Count; i++)
            if (ladder[i].Hash == mod.Hash) return i + 1;
        return 0;
    }

    /// <summary>The rows an essence (its BaseItemTypes Id) grants on an item of the class (ItemClasses Id, as
    /// <see cref="Poe2Items.ItemType.ClassName"/>): EssenceMods.datc64 through mods.json "essences".</summary>
    public IEnumerable<Mod> EssenceMods(string essence, string itemClass) =>
        _mods.Where(m => m.Essences?.Any(e => e.Essence == essence && e.Classes.Contains(itemClass)) == true);
}
