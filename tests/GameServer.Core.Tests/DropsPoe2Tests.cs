using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 drops (PORTING-POE2.md, wave 67): the count, the kinds, the currency, gear rarity, uncut gem tiers, gold,
/// the rarities' guarantees. Distribution tests run on fixed seeds.</summary>
public class DropsPoe2Tests
{
    static Poe2Items.ItemType Currency(string file, int row, string name, int dropLevel, int stack = 20) =>
        new("Metadata/Items/Currency/" + file, row, name, (uint)(0x10000000 + row), 1, 1, dropLevel, (ushort)row, ["Base", "Usable", "Stack"], stack);

    static readonly Poe2Items.ItemType Wisdom = Currency("CurrencyIdentification", 2, "Scroll of Wisdom", 1, 40);
    static readonly Poe2Items.ItemType TransmuteShard = Currency("CurrencyUpgradeToMagicShard", 41, "Transmutation Shard", 1);
    static readonly Poe2Items.ItemType Transmute = Currency("CurrencyUpgradeToMagic", 13, "Orb of Transmutation", 1, 40);
    static readonly Poe2Items.ItemType Augment = Currency("CurrencyAddModToMagic", 24, "Orb of Augmentation", 1, 30);
    static readonly Poe2Items.ItemType Regal = Currency("CurrencyUpgradeMagicToRare", 21, "Regal Orb", 5);
    static readonly Poe2Items.ItemType Exalted = Currency("CurrencyAddModToRare", 18, "Exalted Orb", 5);
    static readonly Poe2Items.ItemType Chaos = Currency("CurrencyRerollRare", 3, "Chaos Orb", 12);
    static readonly Poe2Items.ItemType Divine = Currency("CurrencyModValues", 36, "Divine Orb", 35, 10);
    static readonly Poe2Items.ItemType Alteration = Currency("CurrencyRerollMagic", 16, "Orb of Alteration", 2);   // PoE1's
    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 3718305531, 1, 1, 1, 51072, ["Base", "Usable", "Stack"], 10000);

    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/FourRing1", 2583, "Iron Ring", 3693964635, 1, 1, 1, 36880,
        ["Base", "LocalStats", "Mods", "Sockets"], ItemClass: 5, ClassName: "Ring", Tags: ["default", "ring"]);
    static readonly Poe2Items.ItemType Club = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1", 2040, "Wooden Club",
        0x2a2a2a2a, 1, 3, 1, 4001, ["Base", "Mods", "Weapon", "Sockets"], Weapon: new(6, 10, 1450, 11, 500), ClassName: "One Hand Mace", Tags: ["default", "ring"]);
    static readonly Poe2Items.ItemType Axe = new("Metadata/Items/Weapons/OneHandWeapons/OneHandAxes/FourOneHandAxe1", 2100, "Dull Hatchet",
        0x2e2e2e2e, 1, 3, 1, 4005, ["Base", "Mods", "Weapon", "Sockets"], Weapon: new(6, 10, 1450, 11, 500), ClassName: "One Hand Axe");
    static readonly Poe2Items.ItemType LifeFlask = new("Metadata/Items/Flasks/FourFlaskLife1", 2623, "Lesser Life Flask", 0x31313131, 1, 2, 1, 5001,
        ["Base", "Mods", "Charges", "Flask"], Tags: ["default", "ring"], Flask: new(1, 50, 0, 30, 60, 10));
    static readonly Poe2Items.ItemType Charm = new("Metadata/Items/Flasks/FourCharm8", 2648, "Ruby Charm", 0x32323232, 1, 1, 5, 5002,
        ["Base", "Mods", "Charges"], Tags: ["default", "ring"]);

    static readonly Poe2Gems.Uncut Skill1 = new("Metadata/Items/Gems/SkillGemUncut1", 4902, "Uncut Skill Gem (Level 1)", 0x40000001, 1, Poe2Gems.SkillKind);
    static readonly Poe2Gems.Uncut Skill2 = new("Metadata/Items/Gems/SkillGemUncut2", 4903, "Uncut Skill Gem (Level 2)", 0x40000002, 2, Poe2Gems.SkillKind);
    static readonly Poe2Gems.Uncut Skill5 = new("Metadata/Items/Gems/SkillGemUncut5", 4906, "Uncut Skill Gem (Level 5)", 0x40000005, 5, Poe2Gems.SkillKind);
    static readonly Poe2Gems.Uncut Skill15 = new("Metadata/Items/Gems/SkillGemUncut15", 4916, "Uncut Skill Gem (Level 15)", 0x4000000f, 15, Poe2Gems.SkillKind);
    static readonly Poe2Gems.Uncut Skill16 = new("Metadata/Items/Gems/SkillGemUncut16", 4917, "Uncut Skill Gem (Level 16)", 0x40000010, 16, Poe2Gems.SkillKind);
    static readonly Poe2Gems.Uncut Support1 = new("Metadata/Items/Gems/SupportGemUncut1", 4922, "Uncut Support Gem (Level 1)", 0x40000101, 1, Poe2Gems.SupportKind);
    static readonly Poe2Gems.Uncut Spirit4 = new("Metadata/Items/Gems/ReservationGemUncut4", 4927, "Uncut Spirit Gem (Level 4)", 0x40000204, 4, Poe2Gems.SpiritKind);
    static readonly Poe2Gems Gems = new([], [Skill1, Skill2, Skill5, Skill15, Skill16, Support1, Spirit4]);

    // The uncut gems' types with their BaseItemTypes DropLevel (Level 2 from 4, Level 5 from 15, Spirit Level 4 from 11).
    static Poe2Items.ItemType UncutType(Poe2Gems.Uncut u, int dropLevel) =>
        new(u.Id, u.Row, u.Name, u.Hash, 1, 1, dropLevel, 16301, ["Base", "Usable", "Stack"], 1);

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new[]
    {
        Wisdom, TransmuteShard, Transmute, Augment, Regal, Exalted, Chaos, Divine, Alteration, Gold, Ring, Club, Axe, LifeFlask, Charm,
        UncutType(Skill1, 1), UncutType(Skill2, 4), UncutType(Skill5, 15), UncutType(Skill15, 62), UncutType(Skill16, 62), UncutType(Support1, 1), UncutType(Spirit4, 11),
    }.ToDictionary(t => t.Id);

    static Poe2ModTable.Mod Mod(string id, ushort hash, string kind, string family, string stat) =>
        new(id, hash, id, kind, 1, 0, [family], [new Poe2ModTable.ModStat(stat, 1, 10)], [("ring", 1), ("default", 0)]);

    static readonly Poe2ModTable Mods = new([
        Mod("Life1", 100, Poe2ModTable.Prefix, "Life", "base_maximum_life"), Mod("Mana1", 101, Poe2ModTable.Prefix, "Mana", "base_maximum_mana"),
        Mod("Accuracy1", 102, Poe2ModTable.Prefix, "Accuracy", "accuracy_rating"), Mod("Str1", 200, Poe2ModTable.Suffix, "Str", "additional_strength"),
        Mod("Dex1", 201, Poe2ModTable.Suffix, "Dex", "additional_dexterity"), Mod("Int1", 202, Poe2ModTable.Suffix, "Int", "additional_intelligence"),
    ], []);

    static readonly Poe2DropTables Tables = new(Types, Gems, Mods);

    static List<Item> Many(Poe2DropContext context, int kills, int seed0 = 0) =>
        [.. Enumerable.Range(seed0, kills).SelectMany(seed => Poe2Drops.Roll(Tables, context, new Random(seed)))];

    static bool IsGold(Item i) => i.TypeHash == Gold.Hash;

    [Fact]
    public void A_normal_monster_drops_an_item_a_tenth_of_the_time_and_quantity_multiplies_it()
    {
        double Items(MonsterRarity rarity) => Many(Poe2Drops.ForMonster(10, rarity), 4000).Count(i => !IsGold(i)) / 4000.0;
        double Piles(MonsterRarity rarity) => Many(Poe2Drops.ForMonster(10, rarity), 4000).Count(IsGold) / 4000.0;

        Assert.InRange(Items(MonsterRarity.Normal), 0.085, 0.115);          // 10 %
        Assert.InRange(Items(MonsterRarity.Magic), 0.46, 0.54);             // × (1 + 400 %)
        Assert.InRange(Items(MonsterRarity.Rare), 2.0, 2.2);                // × (1 + 1980 %), plus nothing guaranteed
        Assert.InRange(Items(MonsterRarity.Unique), 2.45, 3.1);             // × (1 + 2400 %), and a rare when none came
        Assert.InRange(Piles(MonsterRarity.Normal), 0.23, 0.27);            // 25 %
        Assert.InRange(Piles(MonsterRarity.Rare), 5.1, 5.3);
    }

    [Fact]
    public void The_count_keeps_its_whole_part_and_rolls_the_rest()
    {
        Assert.All(Enumerable.Range(0, 200), seed => Assert.InRange(Poe2Drops.Count(10, 1980, new Random(seed)), 2, 3));
        Assert.All(Enumerable.Range(0, 200), seed => Assert.Equal(0, Poe2Drops.Count(0, 1980, new Random(seed))));
        Assert.Equal(Poe2Drops.MaxItems, Poe2Drops.Count(100, 100000, new Random(1)));
    }

    [Fact]
    public void The_same_seed_drops_the_same_items()
    {
        var context = Poe2Drops.ForMonster(12, MonsterRarity.Rare);
        for (int seed = 0; seed < 50; seed++)
            Assert.Equal(Poe2Drops.Roll(Tables, context, new Random(seed)).Select(i => (i.TypeHash, i.StackSize, i.Rarity, i.Mods.Count)),
                Poe2Drops.Roll(Tables, context, new Random(seed)).Select(i => (i.TypeHash, i.StackSize, i.Rarity, i.Mods.Count)));
    }

    [Fact]
    public void Gear_is_most_of_the_items_currency_a_quarter()
    {
        var items = Many(new Poe2DropContext(20, ItemQuantity: 900), 3000).Where(i => !IsGold(i)).ToList();
        double Share(Func<Item, bool> p) => items.Count(p) / (double)items.Count;
        var gear = new[] { Ring.Hash, Club.Hash };
        var currency = Types.Values.Where(t => t.Id.Contains("/Currency/")).Select(t => t.Hash).ToHashSet();

        Assert.InRange(Share(i => gear.Contains(i.TypeHash)), 0.60, 0.66);  // 630 ‰
        Assert.InRange(Share(i => currency.Contains(i.TypeHash)), 0.23, 0.27);
        Assert.InRange(Share(i => i.TypeHash == LifeFlask.Hash), 0.04, 0.06);
        Assert.InRange(Share(i => i.TypeHash == Charm.Hash), 0.015, 0.035);
        Assert.DoesNotContain(items, i => i.TypeHash == Axe.Hash);           // an unreleased class
        Assert.DoesNotContain(items, i => i.TypeHash == Alteration.Hash);    // PoE1's currency
    }

    [Fact]
    public void Currency_follows_its_weights_and_drop_levels()
    {
        List<Item> At(int level, int rarity = 0) =>
            [.. Enumerable.Range(0, 20000).Select(seed => Poe2Drops.RollCurrency(Types, level, rarity, new Random(seed))!)];

        var one = At(1);
        Assert.All(one, i => Assert.Contains(i.TypeHash, new[] { Wisdom.Hash, TransmuteShard.Hash, Transmute.Hash, Augment.Hash }));
        // 25 000 : 20 000 : 12 000 : 10 000
        Assert.InRange(one.Count(i => i.TypeHash == Wisdom.Hash) / 20000.0, 0.35, 0.39);
        Assert.InRange(one.Count(i => i.TypeHash == Augment.Hash) / 20000.0, 0.13, 0.17);

        var ten = At(10);
        Assert.DoesNotContain(ten, i => i.TypeHash == Chaos.Hash);           // Chaos Orb's DropLevel is 12
        Assert.InRange(ten.Count(i => i.TypeHash == Regal.Hash) / 20000.0, 0.017, 0.026);    // 1 500 of 70 000
        Assert.Contains(At(12), i => i.TypeHash == Chaos.Hash);
        Assert.DoesNotContain(At(34), i => i.TypeHash == Divine.Hash);
        Assert.Contains(At(35), i => i.TypeHash == Divine.Hash);

        // Item rarity raises the rare orbs, not the common ones: +167 % (a rare monster's) more than doubles the regals.
        double regal = ten.Count(i => i.TypeHash == Regal.Hash), boosted = At(10, 167).Count(i => i.TypeHash == Regal.Hash);
        Assert.InRange(boosted / regal, 2.2, 2.9);
    }

    [Fact]
    public void Gear_rarity_grows_with_item_rarity()
    {
        Assert.Equal((70.0, 24.0, 6.0), Poe2Currency.DropRarityChances(0));
        var rare = Poe2Currency.DropRarityChances(167);
        Assert.Equal(16.02, rare.Rare, 2);
        Assert.Equal(64.08, rare.Magic, 2);
        Assert.Equal((0.0, 4.0, 96.0), Poe2Currency.DropRarityChances(1500));
        Assert.Equal((0.0, 94.0, 6.0), Poe2Currency.DropRarityChances(0, ItemRarity.Magic));
        Assert.Equal((70.0, 30.0, 0.0), Poe2Currency.DropRarityChances(0, maximum: ItemRarity.Magic));

        var drops = Enumerable.Range(0, 4000).Select(seed => Poe2Drops.RollGear(Types, 10, 0, new Random(seed), Mods)!).ToList();
        Assert.InRange(drops.Count(d => d.Rarity == ItemRarity.Rare) / 4000.0, 0.045, 0.075);
        Assert.InRange(drops.Count(d => d.Rarity == ItemRarity.Magic) / 4000.0, 0.21, 0.27);
        // A rare has Rarity.datc64's 4–6 mods, 4 the most often; a magic one 1–2.
        var counts = drops.Where(d => d.Rarity == ItemRarity.Rare).Select(d => d.Mods.Count(m => m.Section == ModSection.Explicit)).ToList();
        Assert.All(counts, c => Assert.InRange(c, 4, 6));
        Assert.True(counts.Count(c => c == 4) > counts.Count / 2);
        Assert.All(drops.Where(d => d.Rarity == ItemRarity.Magic), d => Assert.InRange(d.Mods.Count, 1, 2));
    }

    [Fact]
    public void Flasks_and_charms_are_never_rare()
    {
        var flasks = Enumerable.Range(0, 1000).Select(seed => Poe2Drops.RollFlask(Types, 10, 1500, new Random(seed), Mods, charm: false)!).ToList();
        Assert.All(flasks, f => Assert.NotEqual(ItemRarity.Rare, f.Rarity));
        Assert.Contains(flasks, f => f.Rarity == ItemRarity.Magic);
        Assert.All(flasks, f => Assert.Equal(LifeFlask.Flask!.MaxCharges, f.Charges));
        Assert.Null(Poe2Drops.RollFlask(Types, 4, 0, new Random(1), Mods, charm: true));   // the Ruby Charm drops from 5
        Assert.Equal(Charm.Hash, Poe2Drops.RollFlask(Types, 5, 0, new Random(1), Mods, charm: true)!.TypeHash);
    }

    // The Miller's reward is a quest item of tier 1, listed before the plain gem of the same tier: it never drops.
    [Fact]
    public void The_quest_uncut_gem_never_drops()
    {
        var quest = new Poe2Gems.Uncut("Metadata/Items/Gems/SkillGemUncutQuest1", 3889, "Uncut Skill Gem (Level 1)", 4119552310, 1, Poe2Gems.SkillKind);
        var plain = UncutType(quest, 1);
        var types = new Dictionary<string, Poe2Items.ItemType>(Types) { [quest.Id] = plain with { Components = [.. plain.Components, "Quest"] } };
        var tables = new Poe2DropTables(types, new Poe2Gems([], [quest, .. Gems.UncutGems]), Mods);

        for (int level = 1; level <= 3; level++) Assert.Equal(Skill1, Poe2Drops.UncutFor(tables, Poe2Gems.SkillKind, level));
        Assert.Equal(Skill2, Poe2Drops.UncutFor(tables, Poe2Gems.SkillKind, 4));
    }

    [Fact]
    public void Uncut_gems_are_the_highest_tier_the_level_reaches()
    {
        Assert.Equal(Skill1, Poe2Drops.UncutFor(Tables, Poe2Gems.SkillKind, 3));
        Assert.Equal(Skill2, Poe2Drops.UncutFor(Tables, Poe2Gems.SkillKind, 4));
        Assert.Equal(Skill2, Poe2Drops.UncutFor(Tables, Poe2Gems.SkillKind, 14));
        Assert.Equal(Skill5, Poe2Drops.UncutFor(Tables, Poe2Gems.SkillKind, 15));
        // Level 15 and 16 share DropLevel 62: 16 needs 4 more.
        Assert.Equal(Skill15, Poe2Drops.UncutFor(Tables, Poe2Gems.SkillKind, 65));
        Assert.Equal(Skill16, Poe2Drops.UncutFor(Tables, Poe2Gems.SkillKind, 66));
        Assert.Null(Poe2Drops.UncutFor(Tables, Poe2Gems.SpiritKind, 10));
        Assert.Equal(Spirit4, Poe2Drops.UncutFor(Tables, Poe2Gems.SpiritKind, 11));
        Assert.Equal(Support1, Poe2Drops.UncutFor(Tables, Poe2Gems.SupportKind, 50));
        var items = Many(new Poe2DropContext(4, ItemQuantity: 900), 2000);
        Assert.DoesNotContain(items, i => i.TypeHash == Skill1.Hash);
        Assert.Contains(items, i => i.TypeHash == Skill2.Hash);
        Assert.Contains(items, i => i.TypeHash == Support1.Hash);
        Assert.DoesNotContain(items, i => i.TypeHash == Spirit4.Hash);
    }

    [Fact]
    public void Rare_and_unique_monsters_drop_higher_level_gear()
    {
        Assert.Equal(13, Poe2Drops.ForMonster(12, MonsterRarity.Rare).ItemLevel);
        Assert.Equal(14, Poe2Drops.ForMonster(12, MonsterRarity.Unique).ItemLevel);
        Assert.Equal(12, Poe2Drops.ForMonster(12, MonsterRarity.Magic).ItemLevel);
        Assert.All(Many(Poe2Drops.ForMonster(12, MonsterRarity.Rare), 200).Where(i => i.TypeHash == Ring.Hash), i => Assert.Equal(13, i.ItemLevel));
        var context = Poe2Drops.ForMonster(12, MonsterRarity.Unique);
        Assert.Equal((2400, 1500, Poe2DropSource.Boss), (context.ItemQuantity, context.ItemRarity, context.Source));
    }

    [Fact]
    public void A_unique_monster_always_drops_a_rare_and_no_normal_gear()
    {
        var gear = new[] { Ring.Hash, Club.Hash };
        for (int seed = 0; seed < 300; seed++)
        {
            var drops = Poe2Drops.Roll(Tables, Poe2Drops.ForMonster(5, MonsterRarity.Unique) with { ItemQuantity = 0 }, new Random(seed));
            Assert.Contains(drops, d => d.Rarity == ItemRarity.Rare);
            Assert.DoesNotContain(drops, d => gear.Contains(d.TypeHash) && d.Rarity == ItemRarity.Normal);
        }
    }

    [Fact]
    public void Chests_guarantee_their_rarity()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var magic = Poe2Drops.Roll(Tables, new Poe2DropContext(5, MonsterRarity.Magic, Source: Poe2DropSource.Chest), new Random(seed));
            Assert.Contains(magic, d => d.Rarity >= ItemRarity.Magic);
            var rare = Poe2Drops.Roll(Tables, new Poe2DropContext(5, MonsterRarity.Rare, Source: Poe2DropSource.Chest), new Random(seed));
            Assert.Contains(rare, d => d.Rarity == ItemRarity.Rare);
        }
        // A normal chest guarantees nothing: some open empty.
        Assert.Contains(Enumerable.Range(0, 200), seed => Poe2Drops.Roll(Tables, new Poe2DropContext(5, Source: Poe2DropSource.Chest), new Random(seed)).Count == 0);
    }

    [Fact]
    public void Nothing_drops_without_item_types_and_each_missing_table_takes_only_its_own()
    {
        Assert.Empty(Poe2Drops.Roll(new Poe2DropTables(new Dictionary<string, Poe2Items.ItemType>()), new Poe2DropContext(10, ItemQuantity: 9900), new Random(1)));
        var noMods = Enumerable.Range(0, 300).SelectMany(seed => Poe2Drops.Roll(Tables with { Mods = null, Gems = null },
            new Poe2DropContext(10, ItemQuantity: 900), new Random(seed))).ToList();
        Assert.All(noMods, i => Assert.Equal(ItemRarity.Normal, i.Rarity));
        Assert.DoesNotContain(noMods, i => i.TypeHash == Skill2.Hash);
        Assert.Contains(noMods, i => i.TypeHash == Ring.Hash);
    }
    // Wave 71: runes, soul cores, jewels and waystones by their DropLevel from whatever the item types hold.
    static Poe2Items.ItemType Socketable(string id, int row, int drop, params string[] components) =>
        new("Metadata/Items/" + id, row, id, (uint)(0x50000000 + row), 1, 1, drop, (ushort)row, components.Length > 0 ? components : ["Base", "Stack"], 10);

    static readonly Poe2Items.ItemType LesserRune = Socketable("SoulCores/RuneFireLesser", 634, 5);
    static readonly Poe2Items.ItemType BodyRune = Socketable("SoulCores/RuneLifeLesser", 638, 11);
    static readonly Poe2Items.ItemType WardRune = Socketable("SoulCores/RuneWard1Normal", 5093, 31);
    static readonly Poe2Items.ItemType SpecialRune = Socketable("SoulCores/RuneSpecial1", 679, 1);
    static readonly Poe2Items.ItemType AncientRune = Socketable("SoulCores/RuneOfTheAncients1", 5121, 1);
    static readonly Poe2Items.ItemType SoulCore = Socketable("SoulCores/SoulCoreChaos", 758, 35);
    static readonly Poe2Items.ItemType NamedCore = Socketable("SoulCores/SoulCoreSpecial1", 725, 1);
    static readonly Poe2Items.ItemType WireUnknown = Socketable("SoulCores/RuneColdLesser", 635, 5, "Base", "Stack", "SoulCore");
    static readonly Poe2Items.ItemType Ruby = Socketable("Jewels/JewelStr", 614, 20, "Base", "Mods") with { Tags = ["default", "ring"] };   // the test mods spawn on "ring"
    static readonly Poe2Items.ItemType Diamond = Socketable("Jewels/JewelDiamond", 617, 20, "Base", "Mods");
    static readonly Poe2Items.ItemType Waystone = Socketable("Maps/MapKeyTier1", 801, 58, "Base", "Mods");

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> WithSocketables = Types.Values
        .Concat([LesserRune, BodyRune, WardRune, SpecialRune, AncientRune, SoulCore, NamedCore, WireUnknown, Ruby, Diamond, Waystone]).ToDictionary(t => t.Id);

    [Fact]
    public void Runes_soul_cores_jewels_and_waystones_drop_from_their_drop_level()
    {
        string[] Ids(Poe2Drops.Kind kind, int level) => [.. Poe2Drops.SocketablesAt(WithSocketables, kind, level).Select(t => t.Id)];

        Assert.Empty(Ids(Poe2Drops.Kind.Rune, 4));
        // A rune with the SoulCore component drops too since wave 70 made that component data-less (sendable).
        Assert.Equal([LesserRune.Id, WireUnknown.Id], Ids(Poe2Drops.Kind.Rune, 5));
        Assert.Equal([LesserRune.Id, WireUnknown.Id, BodyRune.Id, WardRune.Id], Ids(Poe2Drops.Kind.Rune, 40));   // no special or ancient rune
        Assert.Empty(Ids(Poe2Drops.Kind.SoulCore, 34));
        Assert.Equal([SoulCore.Id], Ids(Poe2Drops.Kind.SoulCore, 80));
        Assert.Equal([Ruby.Id], Ids(Poe2Drops.Kind.Jewel, 20));
        Assert.Equal([Waystone.Id], Ids(Poe2Drops.Kind.Waystone, 58));

        var tables = new Poe2DropTables(WithSocketables, Gems, Mods);
        var low = Enumerable.Range(0, 2000).SelectMany(seed => Poe2Drops.Roll(tables, new Poe2DropContext(4, ItemQuantity: 900), new Random(seed))).ToList();
        Assert.DoesNotContain(low, i => i.TypeHash == LesserRune.Hash);
        var at25 = Enumerable.Range(0, 3000).SelectMany(seed => Poe2Drops.Roll(tables, new Poe2DropContext(25, ItemQuantity: 900), new Random(seed))).ToList();
        Assert.Contains(at25, i => i.TypeHash == LesserRune.Hash);
        Assert.Contains(at25, i => i.TypeHash == BodyRune.Hash);
        Assert.DoesNotContain(at25, i => i.TypeHash == SoulCore.Hash || i.TypeHash == Waystone.Hash || i.TypeHash == SpecialRune.Hash);
        // A jewel drops magic or rare, at the item level.
        var jewels = at25.Where(i => i.TypeHash == Ruby.Hash).ToList();
        Assert.NotEmpty(jewels);
        Assert.All(jewels, j => Assert.True(j.Rarity is ItemRarity.Magic or ItemRarity.Rare));
        Assert.All(jewels, j => Assert.Equal((byte)25, j.ItemLevel));
    }

    [Fact]
    public void Without_socketables_in_the_item_types_the_rolls_are_unchanged()
    {
        // The kinds with nothing at the level take no share and draw nothing: wave 67's rolls stand.
        var tables = new Poe2DropTables(Types, Gems, Mods, new Poe2UniquePool([], (_, _, _) => null));
        Assert.All(Enumerable.Range(0, 100), seed => Assert.Equal(
            Poe2Drops.Roll(Tables, Poe2Drops.ForMonster(12, MonsterRarity.Rare), new Random(seed)).Select(i => (i.TypeHash, i.StackSize, i.Rarity)),
            Poe2Drops.Roll(tables, Poe2Drops.ForMonster(12, MonsterRarity.Rare), new Random(seed)).Select(i => (i.TypeHash, i.StackSize, i.Rarity))));
    }

    static readonly Poe2UniquePool Uniques = new(
        [new Poe2UniqueDrop("Global Ring", Ring.Id), new Poe2UniqueDrop("Late Club", Club.Id, DropLevel: 30),
         new Poe2UniqueDrop("Boss Ring", Ring.Id, Weight: 5, OnlyFrom: "Metadata/Monsters/Hags/UrchinHagBoss"),
         new Poe2UniqueDrop("Unknown Base", "Metadata/Items/Rings/FourRing99")],
        (u, level, _) => Poe2Items.Create(Ring) with { Rarity = ItemRarity.Unique, ItemLevel = (byte)level, NameWords = [(uint)u.Name.Length] });

    [Fact]
    public void A_gear_drop_is_now_and_then_a_unique_from_the_pool()
    {
        var tables = Tables with { Uniques = Uniques };

        Assert.Equal(["Global Ring"], Poe2Drops.UniquesAt(tables, 10).Select(u => u.Name));
        Assert.Equal(["Global Ring", "Late Club"], Poe2Drops.UniquesAt(tables, 30).Select(u => u.Name));
        Assert.Equal(["Global Ring", "Boss Ring"], Poe2Drops.UniquesAt(tables, 10, "Metadata/Monsters/Hags/UrchinHagBoss").Select(u => u.Name));

        // Rare monsters (+167 % rarity): about one gear drop in 150 is a unique (UniqueChance 0.25 % × 2.67).
        var drops = Enumerable.Range(0, 3000).SelectMany(seed => Poe2Drops.Roll(tables, Poe2Drops.ForMonster(10, MonsterRarity.Rare), new Random(seed))).ToList();
        int uniques = drops.Count(i => i.Rarity == ItemRarity.Unique), gear = drops.Count(i => i.Components.Contains("Mods"));
        Assert.InRange(uniques / (double)gear, 0.002, 0.015);
        Assert.All(drops.Where(i => i.Rarity == ItemRarity.Unique), i => Assert.Equal((uint)"Global Ring".Length, Assert.Single(i.NameWords)));
        // A boss's own unique only from that boss.
        var beira = Enumerable.Range(0, 400).SelectMany(seed => Poe2Drops.Roll(tables,
            Poe2Drops.ForMonster(10, MonsterRarity.Unique, varietyId: "Metadata/Monsters/Hags/UrchinHagBoss"), new Random(seed))).ToList();
        Assert.Contains(beira, i => i.Rarity == ItemRarity.Unique && i.NameWords.SequenceEqual([(uint)"Boss Ring".Length]));
    }

    const string Hag = "Metadata/Monsters/Hags/UrchinHagBoss", Grelwood = "G1_4";

    static Poe2Uniques SourceCatalogue()
    {
        // The Hag's id under "area" and the area's under "monster": the kind counts, not only the id. The last three are
        // restricted to something that cannot be read.
        string path = Path.Combine(Path.GetTempPath(), $"poe2-uniques-{Guid.NewGuid():N}.json");
        string Entry(string name, int word, string source = "", string? on = null) =>
            $$"""{"name":"{{name}}","word":{{word}},"base":"{{on ?? Ring.Id}}","mods":[]{{source}}}""";
        File.WriteAllText(path, $"[{string.Join(",", Entry("Old", 1), Entry("Null", 2, ",\"source\":null"),
            Entry("Hag's", 3, $",\"source\":{{\"monster\":\"{Hag}\"}}"), Entry("Grelwood's", 4, $",\"source\":{{\"area\":\"{Grelwood}\"}}"),
            Entry("Hag's late", 5, $",\"source\":{{\"monster\":\"{Hag}\"}}", Late.Id),
            Entry("Mixed 1", 6, $",\"source\":{{\"area\":\"{Hag}\"}}"), Entry("Mixed 2", 7, $",\"source\":{{\"monster\":\"{Grelwood}\"}}"),
            Entry("Text", 8, ",\"source\":\"Hag\""), Entry("Unknown", 9, ",\"source\":{\"chest\":\"X\"}"),
            Entry("Both", 10, $",\"source\":{{\"monster\":\"{Hag}\",\"area\":\"{Grelwood}\"}}"))}]");
        try { return Poe2Uniques.Load(path); }
        finally { File.Delete(path); }
    }

    static readonly Poe2Items.ItemType Late = Ring with { Id = "Metadata/Items/Rings/FourRing2", Row = 2584, Hash = 3693964636, DropLevel = 30 };
    static readonly Dictionary<string, Poe2Items.ItemType> RingTypes = new() { [Ring.Id] = Ring, [Late.Id] = Late };

    [Fact]
    public void A_catalogue_source_limits_a_unique_to_that_monster_or_area_and_leaves_the_others_global()
    {
        var catalogue = SourceCatalogue();
        var tables = new Poe2DropTables(RingTypes, Uniques: catalogue.DropPool(RingTypes));
        IEnumerable<string> At(int level, string? monster, string? area) => Poe2Drops.UniquesAt(tables, level, monster, area).Select(u => u.Name);

        Assert.Equal(10, catalogue.Count);
        Assert.Null(catalogue.ByName("Old")!.Source);
        Assert.Equal(new Poe2UniqueSource(Poe2UniqueSourceKind.Monster, Hag), catalogue.ByName("Hag's")!.Source);
        Assert.Equal(new Poe2UniqueSource(Poe2UniqueSourceKind.Area, Grelwood), catalogue.ByName("Grelwood's")!.Source);
        Assert.Equal(["Old", "Null"], At(100, null, null));
        Assert.Equal(["Old", "Null"], At(100, "Metadata/Monsters/Hags/UrchinHag1", "G1_2"));
        Assert.Equal(["Old", "Null"], At(100, "", ""));                         // a monster without a variety
        Assert.Equal(["Old", "Null", "Hag's"], At(29, Hag, "G1_2"));             // the level still counts
        Assert.Equal(["Old", "Null", "Hag's", "Hag's late"], At(30, Hag, "G1_2"));
        Assert.Equal(["Old", "Null", "Grelwood's"], At(100, "Metadata/Monsters/Hags/UrchinHag1", Grelwood));
        Assert.Equal(["Old", "Null", "Hag's", "Grelwood's"], At(29, Hag, Grelwood));
        Assert.Equal(["Old", "Null", "Mixed 1"], At(29, null, Hag));             // an id counts only as its own kind
        Assert.Equal(["Old", "Null", "Mixed 2"], At(29, Grelwood, null));
    }

    [Theory]
    [InlineData("Metadata/Monsters/Hags/UrchinHag1", "G1_2", new uint[] { 1, 2 })]
    [InlineData(Hag, "G1_2", new uint[] { 1, 2, 3 })]
    [InlineData("Metadata/Monsters/Hags/UrchinHag1", Grelwood, new uint[] { 1, 2, 4 })]
    public void A_kill_drops_the_uniques_of_its_monster_and_of_the_area_it_happened_in(string monster, string area, uint[] words)
    {
        // So much rarity that every gear drop is a unique, and only rings to drop.
        var rolled = new Poe2MonsterRarity.Rolled(MonsterRarity.Normal, [], [], new Dictionary<string, int>
            { ["monster_dropped_item_quantity_+%"] = 90000, ["monster_dropped_item_rarity_+%"] = 100_000_000 });
        var variety = new Poe2Monsters.Variety(monster, 1736, [.. MonsterObjectPoe2.BaseComponents]);
        var target = new Poe2Monster(monster, 1736, 5, new MonsterObjectPoe2(210, 200, 1, MonsterObjectPoe2.BaseComponents), variety,
            new Poe2Monsters.LevelStats(5, 1, 0, 18, 0, 0, 0)) { Rolled = rolled };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 46, ClassRow: 6,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), monsters: [target], random: new Random(1),
            itemTypes: RingTypes, area: Poe2Areas.Act1.Single(a => a.Id == area)) { Uniques = SourceCatalogue().DropPool(RingTypes) };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);

        session.Handle(Convert.FromHexString($"01A500{Poe2StartingSkills.PunchId:X8}0400FF08{session.MonsterId(0):X8}000000D2000000C8"), 0);
        session.Handle(Convert.FromHexString("01AC00"), 0);
        session.Tick(1);

        Assert.Equal(0, session.MonsterLife(0));
        Assert.Equal(words, session.GroundItems.Values.Select(g => Assert.Single(g.Item.NameWords)).Distinct().Order());
    }

    [Fact]
    public void A_gamble_never_gives_a_unique_with_a_source()
    {
        var gamble = Ring with { Id = "Metadata/Items/Rings/FourRingGamble" };
        var pool = SourceCatalogue().DropPool(RingTypes);
        var words = Enumerable.Range(0, 3000).Select(seed => Poe2Shops.Gamble(RingTypes, gamble, 100, new Random(seed), uniques: pool)!)
            .Where(i => i.Rarity == ItemRarity.Unique).Select(i => i.NameWords[0]).Distinct().Order();
        Assert.Equal([1u, 2u], words);
    }

    [Fact]
    public void An_act_one_boss_drops_its_quest_item_once()
    {
        var head = new Poe2Items.ItemType("Metadata/Items/QuestItems/Gallows/Act1/CroneDrop", 7000, "Head of the Winter Wolf", 0x70000000, 1, 1, 1, 1, ["Base", "Quest"]);
        var types = new Dictionary<string, Poe2Items.ItemType>(Types) { [head.Id] = head };

        Assert.Equal(head.Hash, Poe2Drops.BossQuestItem(types, "Metadata/Monsters/Hags/UrchinHagBoss", _ => false)!.TypeHash);
        Assert.Null(Poe2Drops.BossQuestItem(types, "Metadata/Monsters/Hags/UrchinHagBoss", id => id == head.Id));   // had it
        Assert.Null(Poe2Drops.BossQuestItem(types, "Metadata/Monsters/Hags/UrchinHag1", _ => false));               // not a boss
        Assert.Null(Poe2Drops.BossQuestItem(Types, "Metadata/Monsters/CrowBell/CrowBellBoss_", _ => false));        // type unknown
        Assert.All(Poe2Drops.BossQuestItems.Values, id => Assert.StartsWith("Metadata/Items/QuestItems/Gallows/Act1/", id));
    }
}