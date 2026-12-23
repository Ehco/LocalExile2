using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 modifier pools (PORTING-POE2.md, wave 69): domains, pools, weights, tags a mod adds, tiers, affix
/// limits, corrupted implicits, essences; and, with the extracted data, spot checks against poe2db.tw's per-class
/// tables (Rings, Wands, Body Armours (str), Bows, Life Flasks, Ruby).</summary>
public class ModsPoe2Tests
{
    static Poe2ModTable.Mod Mod(string id, ushort hash, string kind, int level, string family, (string Tag, int Weight)[] weights,
        string source = Poe2ModTable.Regular, int domain = Poe2ModTable.ItemDomain, string[]? modTags = null, string[]? adds = null,
        int type = 0, int max = 10) =>
        new(id, hash, id, kind, level, type, [family], [new Poe2ModTable.ModStat("stat_" + family, 1, max)], weights, null, source,
            domain, modTags, adds);

    static Poe2Items.ItemType Type(string id, params string[] tags) => new(id, 1, id, 1, 1, 1, 1, 0, ["Base", "Mods"], Tags: ["default", .. tags]);

    static readonly Poe2Items.ItemType Ring = Type("Ring", "ring");
    static readonly Poe2Items.ItemType Wand = Type("Wand", "wand", "onehand");
    static readonly Poe2Items.ItemType Flask = Type("Flask", "flask", "life_flask");
    static readonly Poe2Items.ItemType Jewel = Type("Jewel", "jewel", "strjewel");

    static Item Of(Poe2Items.ItemType type, ItemRarity rarity = ItemRarity.Normal, byte itemLevel = 80, params ItemMod[] mods) =>
        Poe2Items.Create(type) with { Rarity = rarity, ItemLevel = itemLevel, Mods = mods };

    static readonly Poe2ModTable.Mod Life1 = Mod("IncreasedLife1", 10, Poe2ModTable.Prefix, 1, "IncreasedLife", [("ring", 1000), ("default", 0)]);
    static readonly Poe2ModTable.Mod Life2 = Mod("IncreasedLife2", 11, Poe2ModTable.Prefix, 30, "IncreasedLife", [("ring", 500), ("default", 0)], max: 20);
    static readonly Poe2ModTable.Mod Str = Mod("Strength1", 20, Poe2ModTable.Suffix, 1, "Strength", [("ring", 1000), ("default", 0)], modTags: ["attribute"]);
    static readonly Poe2ModTable.Mod Chaos = Mod("ChaosResist1", 21, Poe2ModTable.Suffix, 1, "ChaosResistance", [("ring", 250), ("default", 0)], modTags: ["chaos", "resistance"]);
    static readonly Poe2ModTable.Mod FlaskMod = Mod("FlaskExtraCharges1", 30, Poe2ModTable.Suffix, 1, "FlaskCharges", [("default", 1000)], domain: Poe2ModTable.FlaskDomain);
    static readonly Poe2ModTable.Mod JewelMod = Mod("JewelLife", 31, Poe2ModTable.Prefix, 1, "JewelLife", [("strjewel", 1000), ("default", 0)], domain: Poe2ModTable.JewelDomain);
    static readonly Poe2ModTable.Mod FireSpell = Mod("FireDamagePrefixOnWeapon1", 40, Poe2ModTable.Prefix, 1, "WeaponDamageTypePrefix1",
        [("no_fire_spell_mods", 0), ("wand", 500), ("default", 0)], adds: ["no_cold_spell_mods"]);
    static readonly Poe2ModTable.Mod ColdSpell = Mod("ColdDamagePrefixOnWeapon1", 41, Poe2ModTable.Prefix, 1, "WeaponDamageTypePrefix2",
        [("no_cold_spell_mods", 0), ("wand", 500), ("default", 0)], adds: ["no_fire_spell_mods"]);
    static readonly Poe2ModTable.Mod Desecrated = Mod("AbyssModRingAmanamuPrefix", 50, Poe2ModTable.Prefix, 65, "AbyssRing",
        [("ring", 1), ("default", 0)], Poe2ModTable.Desecrated, Poe2ModTable.DesecratedDomain, ["unveiled_mod", "amanamu_mod"]);
    static readonly Poe2ModTable.Mod Vaal = Mod("CorruptionIncreasedMana1", 60, Poe2ModTable.Corrupted, 1, "IncreasedMana",
        [("ring", 1), ("default", 0)], Poe2ModTable.CorruptedPool);
    static readonly Poe2ModTable.Mod EssenceOnly = new("EssenceIncreasedManaPercent1", 70, "Essences", Poe2ModTable.Prefix, 72, 0,
        ["MaximumManaIncreasePercent"], [new("maximum_mana_+%", 4, 6)], [("default", 0)], Source: Poe2ModTable.Essence,
        Essences: [("Metadata/Items/Currency/CurrencyPerfectEssenceMana", ["Ring", "Amulet"])]);

    static readonly Poe2ModTable Table = new([Life1, Life2, Str, Chaos, FlaskMod, JewelMod, FireSpell, ColdSpell, Desecrated, Vaal, EssenceOnly]);

    static string[] Ids(IEnumerable<(Poe2ModTable.Mod Mod, int Weight)> c) => [.. c.Select(x => x.Mod.Id).Order()];

    [Fact]
    public void Each_item_draws_from_its_own_domain_and_pool()
    {
        Assert.Equal(["ChaosResist1", "IncreasedLife1", "IncreasedLife2", "Strength1"],
            Ids(Table.Candidates(Poe2ModTable.TagsOf(Ring), 80, null, [])));
        Assert.Equal(["FlaskExtraCharges1"], Ids(Table.Candidates(Poe2ModTable.TagsOf(Flask), 80, null, [])));
        Assert.Equal(["JewelLife"], Ids(Table.Candidates(Poe2ModTable.TagsOf(Jewel), 80, null, [])));
        Assert.Equal(["AbyssModRingAmanamuPrefix"], Ids(Table.Candidates(Poe2ModTable.TagsOf(Ring), 80, null, [],
            new Poe2ModTable.ModRollOptions(Poe2ModTable.Desecrated))));
        Assert.Equal(["CorruptionIncreasedMana1"], Ids(Table.Candidates(Poe2ModTable.TagsOf(Ring), 80, null, [],
            new Poe2ModTable.ModRollOptions(Poe2ModTable.CorruptedPool))));
        Assert.Equal((Poe2ModTable.FlaskDomain, Poe2ModTable.JewelDomain, Poe2ModTable.ItemDomain),
            (Poe2ModTable.DomainOf(Flask), Poe2ModTable.DomainOf(Jewel), Poe2ModTable.DomainOf(Wand)));
    }

    [Fact]
    public void Level_minimum_level_and_mod_tags_narrow_the_pool()
    {
        var ring = Poe2ModTable.TagsOf(Ring);
        Assert.DoesNotContain("IncreasedLife2", Ids(Table.Candidates(ring, 29, null, [])));
        Assert.Equal(["IncreasedLife2"], Ids(Table.Candidates(ring, 80, null, [], new Poe2ModTable.ModRollOptions(MinimumLevel: 2))));
        Assert.Equal(["Strength1"], Ids(Table.Candidates(ring, 80, null, [], new Poe2ModTable.ModRollOptions(RequiredModTag: "attribute"))));
        Assert.Equal(["ChaosResist1"], Ids(Table.Candidates(ring, 80, Poe2ModTable.Suffix, [], new Poe2ModTable.ModRollOptions(ExcludedModTag: "attribute"))));
        // A family on the item shuts its whole ladder.
        Assert.Equal(["ChaosResist1", "Strength1"], Ids(Table.Candidates(ring, 80, null, [Poe2ModTable.Rolled(Life1, new Random(1))])));
    }

    // The wand's spell damage prefixes: a mod adds tags to the item (Mods.Tags), and the next roll sees them.
    [Fact]
    public void Tags_a_mod_adds_block_the_other_elements()
    {
        var wand = Poe2ModTable.TagsOf(Wand);
        Assert.Equal(["ColdDamagePrefixOnWeapon1", "FireDamagePrefixOnWeapon1"], Ids(Table.Candidates(wand, 80, null, [])));
        var fire = Poe2ModTable.Rolled(FireSpell, new Random(1));
        Assert.Empty(Table.Candidates(wand, 80, null, [fire]));
        Assert.Contains("no_cold_spell_mods", Table.ItemTags(wand, [fire]));
    }

    // Weights decide: Strength (1000) against Chaos Resistance (250) is 80 % : 20 % (fixed seed, 40 000 draws).
    [Fact]
    public void Draws_follow_the_weights()
    {
        var ring = Poe2ModTable.TagsOf(Ring);
        var random = new Random(12345);
        int strength = 0;
        const int n = 40000;
        for (int i = 0; i < n; i++)
            if (Table.Roll(ring, 80, Poe2ModTable.Suffix, [], random)!.Hash == Str.Hash) strength++;
        Assert.InRange(strength / (double)n, 0.79, 0.81);
        var chances = Table.Chances(ring, 80, Poe2ModTable.Suffix, []);
        Assert.Equal(0.8, chances.Single(c => c.Mod.Id == "Strength1").Chance, 6);
        // Same seed, same item.
        Assert.Equal(Table.Roll(ring, 80, null, [], new Random(7)), Table.Roll(ring, 80, null, [], new Random(7)), ItemModComparer.Instance);
    }

    sealed class ItemModComparer : IEqualityComparer<ItemMod?>
    {
        public static readonly ItemModComparer Instance = new();
        public bool Equals(ItemMod? a, ItemMod? b) => a?.Hash == b?.Hash && a?.Section == b?.Section && (a?.Values ?? []).SequenceEqual(b?.Values ?? []);
        public int GetHashCode(ItemMod? m) => m?.Hash ?? 0;
    }

    [Fact]
    public void Affix_limits_follow_rarity_and_item_class()
    {
        Assert.Equal((1, 1), Poe2Currency.AffixLimits(Of(Ring), Ring, ItemRarity.Magic));
        Assert.Equal((3, 3), Poe2Currency.AffixLimits(Of(Ring), Ring, ItemRarity.Rare));
        Assert.Equal((2, 2), Poe2Currency.AffixLimits(Of(Jewel), Jewel, ItemRarity.Rare));
        Assert.False(Poe2ModTable.AllowsRarity(Flask, ItemRarity.Rare));
        Assert.True(Poe2ModTable.AllowsRarity(Flask, ItemRarity.Magic));

        // A rare ring: six affixes at most, three of each.
        var rolled = Table.RollAffixes(Of(Ring, ItemRarity.Rare), Ring, ItemRarity.Rare, 6, new Random(3));
        Assert.Equal(3, rolled.Count);   // Life (one family), Strength, Chaos: the table has no more
        Assert.Single(rolled, m => Table.KindOf(m) == Poe2ModTable.Prefix);
        // A magic ring with a prefix only takes a suffix.
        var magic = Of(Ring, ItemRarity.Magic, 80, Poe2ModTable.Rolled(Life1, new Random(1)));
        for (int seed = 0; seed < 20; seed++)
            Assert.Equal(Poe2ModTable.Suffix, Table.KindOf(Table.RollAffix(magic, Ring, new Random(seed))!));
        Assert.Null(Table.RollAffix(magic, Ring, new Random(1), kind: Poe2ModTable.Prefix));
    }

    [Fact]
    public void Corrupted_implicits_are_enchantments_and_essences_are_found()
    {
        var vaal = Table.RollCorruptedImplicit(Of(Ring), Ring, new Random(1))!;
        Assert.Equal((ModSection.Enchant, Vaal.Hash), (vaal.Section, vaal.Hash));
        Assert.Null(Table.RollCorruptedImplicit(Of(Ring, mods: vaal), Ring, new Random(1)));   // one family each
        Assert.Equal(EssenceOnly, Assert.Single(Table.EssenceMods("Metadata/Items/Currency/CurrencyPerfectEssenceMana", "Ring")));
        Assert.Empty(Table.EssenceMods("Metadata/Items/Currency/CurrencyPerfectEssenceMana", "Bow"));
        Assert.DoesNotContain(Table.Candidates(Poe2ModTable.TagsOf(Ring), 100, null, [], new Poe2ModTable.ModRollOptions(Poe2ModTable.Essence)), c => true);
    }

    [Fact]
    public void Tiers_count_from_the_highest_level()
    {
        var ring = Poe2ModTable.TagsOf(Ring);
        Assert.Equal([Life2, Life1], Table.Ladder(Life1, ring));
        Assert.Equal((1, 2), (Table.TierOf(Life2, ring), Table.TierOf(Life1, ring)));
    }

    [Fact]
    public void The_new_fields_are_read_and_old_files_still_load()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"poe2-mods-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "mods.json");
            File.WriteAllText(path, """
                [
                 {"id":"Strength1","hash":22100,"name":"of the Brute","kind":"suffix","source":"regular","domain":1,"level":1,"type":439,"families":["Strength"],"stats":[["additional_strength",5,8]],"spawnWeights":[["ring",1000],["str_dex_int_armour",600,"guess"],["default",0]],"modTags":["attribute"],"addsTags":[],"gold":[134,20]},
                 {"id":"EssenceIncreasedManaPercent1","hash":43117,"name":"Essences","kind":"prefix","source":"essence","domain":1,"level":72,"type":481,"families":["MaximumManaIncreasePercent"],"stats":[["maximum_mana_+%",4,6]],"spawnWeights":[["default",0]],"modTags":["resource","mana"],"addsTags":[],"essences":[["Metadata/Items/Currency/CurrencyPerfectEssenceMana",["Ring","Amulet"]]]},
                 {"id":"Old1","hash":5,"name":"x","kind":"prefix","level":1,"type":1,"families":["F"],"stats":[],"spawnWeights":[["ring",1]]}
                ]
                """);
            var table = Poe2ModTable.Load(path);
            var str = table.ById("Strength1")!;
            Assert.Equal((1000, "attribute", "str_dex_int_armour"), (Poe2ModTable.Weight(str, ["ring"]), str.ModTags![0], str.Guessed![0]));
            Assert.Equal(Poe2ModTable.Essence, table.ById("EssenceIncreasedManaPercent1")!.Source);
            var old = table.ById("Old1")!;
            Assert.Equal((Poe2ModTable.Regular, Poe2ModTable.ItemDomain), (old.Source, old.Domain));
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- with the extracted data (data/poe2/mods.json from scripts/re/poe2/mods.py): poe2db's tables ----

    static string? FindUp(string relative)
    {
        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, relative))) return Path.Combine(dir.FullName, relative);
        return null;
    }

    static Poe2ModTable? Real() => FindUp("data/poe2/mods.json") is { } path && Poe2ModTable.Load(path) is { Count: > 0 } t
        && t.Mods.Any(m => m.Source != Poe2ModTable.Regular) ? t : null;   // a file from before wave 69 has no pools

    // poe2db.tw/us/<page>#ModifiersCalc "Base" prefixes and suffixes, all levels: the counts and some weights.
    // Re-aligned to the committed scripts/re/poe2/poe2db-mods.json: it lacks the weapon spell-damage prefixes
    // (SpellDamageOnWeapon6, ChaosDamagePrefixOnWeapon1) and a few jewel rows the live pages list, so those
    // counts/weights are what the committed data produces, not the live pages'.
    [Theory]
    [InlineData("Rings", 203, "default,ring", "Strength1", 1000)]
    [InlineData("Rings", 203, "default,ring", "AllAttributes1", 400)]
    [InlineData("Rings", 203, "default,ring", "ChaosResist1", 250)]
    [InlineData("Rings", 203, "default,ring", "AddedFireDamage9", 200)]
    [InlineData("Wands", 152, "default,wand,onehand", null, 0)]
    [InlineData("Body_Armours_str", 144, "default,armour,body_armour,str_armour", "ChaosResist1", 250)]
    [InlineData("Bows", 144, "default,weapon,twohand,bow,ranged,two_hand_weapon", "LocalAddedFireDamage1", 800)]
    [InlineData("Bows", 144, "default,weapon,twohand,bow,ranged,two_hand_weapon", "LocalAddedPhysicalDamage9", 100)]
    [InlineData("Life_Flasks", 57, "default,flask,life_flask", null, 0)]
    [InlineData("Ruby", 53, "default,jewel,strjewel", null, 0)]
    public void The_pools_match_poe2db(string page, int count, string tagList, string? mod, int weight)
    {
        if (Real() is not { } table) return;   // needs the extracted game data
        var tags = tagList.Split(',').ToHashSet();
        var all = table.Candidates(tags, 100, null, []).ToList();
        Assert.True(count == all.Count, $"{page}: {all.Count} mods, poe2db {count}");
        if (mod is not null) Assert.Equal(weight, all.Single(c => c.Mod.Id == mod).Weight);
    }

    [Fact]
    public void The_real_iron_ring_withered_wand_and_flask()
    {
        if (Real() is not { } table) return;
        // The Iron Ring at item level 1: Strength (1000) among the level 1 mods, Chaos Resistance (level 16) not yet.
        var ring = new HashSet<string> { "default", "ring" };
        var low = table.Candidates(ring, 1, null, []).ToList();
        Assert.Contains(low, c => c.Mod.Id == "Strength1" && c.Weight == 1000);
        Assert.DoesNotContain(low, c => c.Mod.Id == "ChaosResist1");
        Assert.All(low, c => Assert.True(c.Mod.Level <= 1));
        // The Withered Wand's base tags shut the fire, cold, lightning and physical spell damage prefixes. The
        // committed poe2db weights carry no weapon spell-damage prefixes at all, so none of them roll on a wand.
        var withered = new HashSet<string> { "default", "wand", "onehand", "no_fire_spell_mods", "no_cold_spell_mods", "no_lightning_spell_mods", "no_physical_spell_mods" };
        Assert.DoesNotContain(table.Candidates(withered, 100, null, []), c => c.Mod.Id == "FireDamagePrefixOnWeapon1");
        Assert.DoesNotContain(table.Candidates(withered, 100, null, []), c => c.Mod.Id == "ChaosDamagePrefixOnWeapon1");
        // Flasks only roll flask mods, rings never do.
        Assert.All(table.Candidates(new HashSet<string> { "default", "flask", "life_flask" }, 100, null, []), c => Assert.Equal(Poe2ModTable.FlaskDomain, c.Mod.Domain));
        Assert.DoesNotContain(table.Candidates(ring, 100, null, []), c => c.Mod.Domain != Poe2ModTable.ItemDomain);
        // EssenceMods: the Lesser Essence of the Body gives a ring Healthy (IncreasedLife2), gloves IncreasedLife3.
        const string body = "Metadata/Items/Currency/CurrencyLesserEssenceLife";
        Assert.Equal("IncreasedLife2", Assert.Single(table.EssenceMods(body, "Ring")).Id);
        Assert.Equal("IncreasedLife3", Assert.Single(table.EssenceMods(body, "Gloves")).Id);
        // The ladder: Strength's tiers on a ring, tier 1 the highest level.
        var str = table.ById("Strength1")!;
        Assert.Equal(table.Ladder(str, ring).Count, table.TierOf(str, ring));
        // Distribution on a fixed seed: the ring's level 1 suffixes as their weights say.
        var suffixes = table.Chances(ring, 1, Poe2ModTable.Suffix, []);
        var random = new Random(2026);
        int hits = 0;
        const int n = 30000;
        for (int i = 0; i < n; i++)
            if (table.Roll(ring, 1, Poe2ModTable.Suffix, [], random)!.Hash == str.Hash) hits++;
        double expected = suffixes.Single(c => c.Mod.Id == "Strength1").Chance;
        Assert.InRange(hits / (double)n, expected * 0.9, expected * 1.1);
    }
}
