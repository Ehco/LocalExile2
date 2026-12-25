using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 crafting (PORTING-POE2.md, wave 72; written without a live test): every currency of
/// <see cref="Poe2Crafting"/>, the omens, essences and runes, and the session's use of them.</summary>
[Collection(nameof(Poe2Uniques))]
public partial class CraftingPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Weapon1 = 3;
    const string Cur = "Metadata/Items/Currency/";

    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, Stance: 2, Wieldable: 2, StartingClasses: [1], ClassName: "Wand", Tags: ["default", "wand", "onehand"],
        Implicits: [new("WandImplicit", 777, [new("spell_damage_+%", 5, 10)])]);
    static readonly Poe2Items.ItemType Cuirass = new("Metadata/Items/Armours/BodyArmours/FourBodyStr1", 2259, "Rusted Cuirass",
        2537089471, 2, 3, 1, 45422, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Armour", "Sockets"],
        Armour: new(45, 0, 0), ClassName: "Body Armour", Tags: ["default", "armour", "body_armour", "str_armour"]);
    static readonly Poe2Items.ItemType Helmet = new("Metadata/Items/Armours/Helmets/FourHelmetStr1", 2300, "Iron Cap",
        0x55667788, 2, 2, 1, 45500, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Armour", "Sockets"],
        Armour: new(20, 0, 0), ClassName: "Helmet", Tags: ["default", "armour", "helmet"]);
    static readonly Poe2Items.ItemType Gem = new("Metadata/Items/Gems/SkillGemFireball", 900, "Fireball",
        0x01020304, 1, 1, 1, 100, ["Base", "Quality", "Sockets", "SkillGem"], Tags: ["default", "gem"]);
    static readonly Poe2Items.ItemType Rune = new("Metadata/Items/SoulCores/RuneFire", 3000, "Desert Rune",
        0x0a0b0c0d, 1, 1, 31, 200, ["Base", "Stack"], 10);

    static Poe2Items.ItemType Orb(string id, uint hash) => new(Cur + id, 1, id, hash, 1, 1, 1, 2000, ["Base", "Usable", "Stack"], 20);
    static Poe2Items.ItemType OmenType(string id, uint hash) => new(Cur + id, 1, id, hash, 1, 1, 1, 2001, ["Base", "Stack", "Toggleable", "Usable"], 10);

    static readonly Poe2Items.ItemType MirrorType = Orb("CurrencyDuplicate", 0x70000001), ChanceType = Orb("CurrencyUpgradeRandomly", 0x70000002),
        ExaltType = Orb("CurrencyAddModToRare", 0x70000003), ScrapType = Orb("CurrencyArmourQuality", 0x70000004),
        GreaterExaltationOmen = OmenType(Poe2Crafting.OmenGreaterExaltation, 0x70000005);

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
    {
        [Wand.Id] = Wand, [Cuirass.Id] = Cuirass, [Helmet.Id] = Helmet, [Rune.Id] = Rune, [MirrorType.Id] = MirrorType,
        [ChanceType.Id] = ChanceType, [ExaltType.Id] = ExaltType, [ScrapType.Id] = ScrapType, [GreaterExaltationOmen.Id] = GreaterExaltationOmen,
    };

    static Poe2ModTable.Mod Mod(string id, ushort hash, string kind, int level, string family, string tag, params (string Id, int Min, int Max)[] stats) =>
        new(id, hash, id, kind, level, hash % 3, [family], [.. stats.Select(s => new Poe2ModTable.ModStat(s.Id, s.Min, s.Max))], [(tag, 1), ("default", 0)]);

    // Wand mods: four prefixes, four suffixes, two of them high level; armour mods for the essences.
    static readonly Poe2ModTable.Mod Spell = Mod("SpellDamage1", 101, Poe2ModTable.Prefix, 1, "SpellDamage", "wand", ("spell_damage_+%", 25, 34));
    static readonly Poe2ModTable.Mod Mana = Mod("Mana1", 102, Poe2ModTable.Prefix, 1, "Mana", "wand", ("base_maximum_mana", 10, 20));
    static readonly Poe2ModTable.Mod Fire = Mod("FireSpell1", 103, Poe2ModTable.Prefix, 5, "FireSpell", "wand", ("fire_damage_+%", 10, 20));
    static readonly Poe2ModTable.Mod BigSpell = Mod("SpellDamage8", 104, Poe2ModTable.Prefix, 60, "SpellDamageHigh", "wand", ("spell_damage_+%", 90, 99));
    static readonly Poe2ModTable.Mod Cast = Mod("CastSpeed1", 201, Poe2ModTable.Suffix, 1, "CastSpeed", "wand", ("base_cast_speed_+%", 9, 12));
    static readonly Poe2ModTable.Mod Int = Mod("Intelligence1", 202, Poe2ModTable.Suffix, 1, "Intelligence", "wand", ("additional_intelligence", 5, 8));
    static readonly Poe2ModTable.Mod Regen = Mod("ManaRegen1", 203, Poe2ModTable.Suffix, 2, "ManaRegen", "wand", ("mana_regeneration_rate_+%", 10, 20));
    static readonly Poe2ModTable.Mod BigCast = Mod("CastSpeed6", 204, Poe2ModTable.Suffix, 55, "CastSpeedHigh", "wand", ("base_cast_speed_+%", 30, 32));
    static readonly Poe2ModTable.Mod Life = Mod("IncreasedLife3", 301, Poe2ModTable.Prefix, 11, "IncreasedLife", "body_armour", ("base_maximum_life", 30, 39));
    static readonly Poe2ModTable.Mod Armour = Mod("LocalArmour1", 302, Poe2ModTable.Prefix, 1, "LocalArmour", "body_armour", ("local_base_physical_damage_reduction_rating", 10, 20));
    static readonly Poe2ModTable.Mod StrRes = Mod("FireRes1", 303, Poe2ModTable.Suffix, 1, "FireResistance", "body_armour", ("base_fire_damage_resistance_%", 6, 10));
    static readonly Poe2ModTable.Mod Corruption = new("CorruptionIncreasedLife1", 401, "", "corrupted", 1, 9, ["CorruptionLife"],
        [new("maximum_life_+%", 4, 6)], [("default", 1)]);
    static readonly Poe2ModTable Table = new([Spell, Mana, Fire, BigSpell, Cast, Int, Regen, BigCast, Life, Armour, StrRes]);
    static readonly Poe2ModTable WithCorruption = new([Spell, Mana, Fire, BigSpell, Cast, Int, Regen, BigCast, Life, Armour, StrRes, Corruption]);

    static readonly Poe2CraftingData Data = new(new Dictionary<string, int> { [Cur + "CurrencyUpgradeToMagic2"] = 44, [Cur + "CurrencyAddModToRare3"] = 50 },
        [
            new(Cur + "CurrencyLesserEssenceLife", false, false, [new(["Body Armour", "Belt"], "IncreasedLife3", [], "")]),
            new(Cur + "CurrencyPerfectEssenceLife", true, true, [new(["Body Armour"], "IncreasedLife3", [], "")]),
            new(Cur + "CurrencyCorruptedEssenceDelirium", false, true, [new(["Body Armour"], null, [], "Allocates a random Notable Passive Skill")]),
        ],
        [new(Rune.Id, "Rune", 31, true, true, [new("Armour", [], [("base_fire_damage_resistance_%", 14)]), new("Martial Weapon", [], [])])]);

    static Poe2Crafting.Context Ctx(int seed, params string[] omens) =>
        new(Table, new Random(seed)) { Data = Data, Omens = omens, TypeOf = id => Types.GetValueOrDefault(id) };

    static ItemMod Ex(Poe2ModTable.Mod mod, params int[] values) => new(ModSection.Explicit, mod.Hash, values.Length > 0 ? values : [mod.Stats[0].Min]);

    static Item WandItem(ItemRarity rarity, int level = 1, params ItemMod[] mods) =>
        Poe2Items.Create(Wand) with { Rarity = rarity, ItemLevel = (byte)level, Mods = [.. Poe2Items.Create(Wand).Mods, .. mods] };

    static List<ItemMod> Explicits(Item item) => [.. item.Mods.Where(m => m.Section == ModSection.Explicit)];

    static Item Rare4() => WandItem(ItemRarity.Rare, 10, Ex(Spell), Ex(Mana), Ex(Cast), Ex(Int));

    static Poe2Crafting.Outcome? Use(string currency, Item item, Poe2Items.ItemType type, int seed = 1, params string[] omens) =>
        Poe2Crafting.Apply(currency, item, type, Ctx(seed, omens));

    [Fact]
    public void Greater_orbs_only_roll_mods_of_their_minimum_level()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var item = Use(Cur + "CurrencyUpgradeToMagic2", WandItem(ItemRarity.Normal, 70), Wand, seed)!.Item;
            Assert.True(Table.ByHash(Explicits(item).Single().Hash)!.Level >= 44);
        }
        Assert.Null(Use(Cur + "CurrencyUpgradeToMagic2", WandItem(ItemRarity.Normal, 40), Wand));   // no mod of level 44 fits
        Assert.Equal(44, Poe2Crafting.DefaultTiered[Cur + "CurrencyUpgradeToMagic2"]);
        Assert.Equal(50, Poe2Crafting.DefaultTiered[Cur + "CurrencyRerollRare3"]);
    }

    [Fact]
    public void Regal_makes_a_magic_item_rare_keeping_its_mod_and_coronation_omens_pick_the_kind()
    {
        var magic = WandItem(ItemRarity.Magic, 10, Ex(Spell));
        var regal = Use(Poe2Crafting.RegalOrb, magic, Wand)!;
        Assert.Equal(ItemRarity.Rare, regal.Item.Rarity);
        Assert.Equal(Spell.Hash, Explicits(regal.Item)[0].Hash);
        Assert.Equal(2, Explicits(regal.Item).Count);
        for (int seed = 0; seed < 20; seed++)
        {
            var o = Use(Poe2Crafting.RegalOrb, magic, Wand, seed, Poe2Crafting.OmenSinistralCoronation)!;
            Assert.Equal(Poe2ModTable.Prefix, Table.KindOf(Explicits(o.Item)[1]));
            Assert.Equal([Poe2Crafting.OmenSinistralCoronation], o.OmensUsed);
        }
        Assert.Null(Use(Poe2Crafting.RegalOrb, WandItem(ItemRarity.Normal), Wand));
    }

    [Fact]
    public void Exalted_adds_one_mod_to_a_rare_and_greater_exaltation_two()
    {
        var item = Use(Poe2Crafting.ExaltedOrb, Rare4(), Wand)!.Item;
        Assert.Equal(5, Explicits(item).Count);
        var two = Use(Poe2Crafting.ExaltedOrb, Rare4(), Wand, 2, Poe2Crafting.OmenGreaterExaltation)!;
        Assert.Equal(6, Explicits(two.Item).Count);
        Assert.Contains(Poe2Crafting.OmenGreaterExaltation, two.OmensUsed!);
        Assert.Null(Use(Poe2Crafting.ExaltedOrb, two.Item, Wand));                         // 3 prefixes, 3 suffixes
        Assert.Null(Use(Poe2Crafting.ExaltedOrb, WandItem(ItemRarity.Magic, 1, Ex(Spell)), Wand));
        Assert.Null(Use(Cur + "CurrencyAddModToRare3", Rare4(), Wand));                        // perfect: level 50, item level 10
    }

    [Fact]
    public void Chaos_removes_one_mod_and_adds_one_never_touching_a_fractured_mod()
    {
        var fractured = Rare4() with { FracturedCount = 1 };
        for (int seed = 0; seed < 40; seed++)
        {
            var item = Use(Poe2Crafting.ChaosOrb, fractured, Wand, seed)!.Item;
            Assert.Equal(4, Explicits(item).Count);
            Assert.Equal(Spell.Hash, Explicits(item)[0].Hash);
        }
        // Dextral Erasure: only a suffix goes; Whittling: the lowest level one (Cast or Int at 1, never Regen at 2)
        var withFire = WandItem(ItemRarity.Rare, 10, Ex(Fire), Ex(Cast), Ex(Int), Ex(Regen));
        for (int seed = 0; seed < 20; seed++)
        {
            var o = Use(Poe2Crafting.ChaosOrb, withFire, Wand, seed, Poe2Crafting.OmenWhittling, Poe2Crafting.OmenDextralErasure)!;
            var kept = Explicits(o.Item).Take(3).Select(m => m.Hash).ToList();
            Assert.Contains(Fire.Hash, kept);
            Assert.Contains(Regen.Hash, kept);
            Assert.Equal(2, o.OmensUsed!.Count);
        }
        Assert.Null(Use(Poe2Crafting.ChaosOrb, WandItem(ItemRarity.Magic, 1, Ex(Spell)), Wand));
    }

    [Fact]
    public void Alchemy_makes_a_normal_or_magic_item_rare_with_four_mods()
    {
        foreach (var start in new[] { WandItem(ItemRarity.Normal, 10), WandItem(ItemRarity.Magic, 10, Ex(Spell)) })
        {
            var item = Use(Poe2Crafting.OrbOfAlchemy, start, Wand)!.Item;
            Assert.Equal((ItemRarity.Rare, 4), (item.Rarity, Explicits(item).Count));
            Assert.Single(item.Mods, m => m.Section == ModSection.Implicit);
        }
        var sinistral = Use(Poe2Crafting.OrbOfAlchemy, WandItem(ItemRarity.Normal, 10), Wand, 3, Poe2Crafting.OmenSinistralAlchemy)!.Item;
        Assert.Equal(3, Explicits(sinistral).Count(m => Table.KindOf(m) == Poe2ModTable.Prefix));
        Assert.Null(Use(Poe2Crafting.OrbOfAlchemy, Rare4(), Wand));
    }

    [Fact]
    public void Alteration_rerolls_a_magic_item_with_one_or_two_mods()
    {
        var counts = new HashSet<int>();
        for (int seed = 0; seed < 30; seed++)
        {
            var item = Use(Poe2Crafting.OrbOfAlteration, WandItem(ItemRarity.Magic, 10, Ex(Spell)), Wand, seed)!.Item;
            Assert.Equal(ItemRarity.Magic, item.Rarity);
            counts.Add(Explicits(item).Count);
        }
        Assert.Equal([1, 2], counts.Order());
    }

    [Fact]
    public void Scouring_makes_the_item_normal_unless_a_fractured_mod_stays()
    {
        var item = Use(Poe2Crafting.OrbOfScouring, Rare4(), Wand)!.Item;
        Assert.Equal((ItemRarity.Normal, 0), (item.Rarity, Explicits(item).Count));
        Assert.Single(item.Mods);                                                              // the implicit
        var kept = Use(Poe2Crafting.OrbOfScouring, Rare4() with { FracturedCount = 1 }, Wand)!.Item;
        Assert.Equal((ItemRarity.Rare, Spell.Hash), (kept.Rarity, Explicits(kept).Single().Hash));
    }

    [Fact]
    public void Annulment_removes_one_mod_or_two_with_its_omen_and_spares_fractured_mods()
    {
        Assert.Equal(3, Explicits(Use(Poe2Crafting.OrbOfAnnulment, Rare4(), Wand)!.Item).Count);
        Assert.Equal(2, Explicits(Use(Poe2Crafting.OrbOfAnnulment, Rare4(), Wand, 1, Poe2Crafting.OmenGreaterAnnulment)!.Item).Count);
        var onlyPrefix = Use(Poe2Crafting.OrbOfAnnulment, Rare4() with { FracturedCount = 1 }, Wand, 1, Poe2Crafting.OmenSinistralAnnulment)!.Item;
        Assert.Equal([Spell.Hash, Cast.Hash, Int.Hash], Explicits(onlyPrefix).Select(m => m.Hash));   // Mana, the only free prefix
        Assert.Null(Use(Poe2Crafting.OrbOfAnnulment, WandItem(ItemRarity.Magic, 1, Ex(Spell)) with { FracturedCount = 1 }, Wand));
        Assert.Null(Use(Poe2Crafting.OrbOfAnnulment, WandItem(ItemRarity.Normal), Wand));
    }

    [Fact]
    public void Divine_rerolls_the_explicit_values_and_blessed_the_implicits()
    {
        var start = WandItem(ItemRarity.Rare, 10, Ex(Spell, 25), Ex(Mana, 10), Ex(Cast, 9), Ex(Int, 5)) with { FracturedCount = 1 };
        var changed = false;
        for (int seed = 0; seed < 20; seed++)
        {
            var item = Use(Poe2Crafting.DivineOrb, start, Wand, seed)!.Item;
            Assert.Equal(25, Explicits(item)[0].Values[0]);                                   // fractured
            foreach (var m in Explicits(item)) Assert.InRange(m.Values[0], Table.ByHash(m.Hash)!.Stats[0].Min, Table.ByHash(m.Hash)!.Stats[0].Max);
            changed |= Explicits(item)[1].Values[0] != 10;
            Assert.Equal(start.Mods[0], item.Mods[0]);                                        // the implicit stays
        }
        Assert.True(changed);
        var blessed = Use(Poe2Crafting.DivineOrb, start, Wand, 4, Poe2Crafting.OmenBlessed)!;
        Assert.Equal(Explicits(start), Explicits(blessed.Item));
        Assert.InRange(Use(Poe2Crafting.BlessedOrb, start, Wand, 5)!.Item.Mods[0].Values[0], 5, 10);
        Assert.Null(Use(Poe2Crafting.DivineOrb, WandItem(ItemRarity.Normal), Wand));
    }

    [Fact]
    public void Sacred_rerolls_an_armours_defence_roll()
    {
        var rolls = Enumerable.Range(0, 30).Select(s => Use(Poe2Crafting.SacredOrb, Poe2Items.Create(Cuirass), Cuirass, s)!.Item.DefenceBaseRoll).ToHashSet();
        Assert.True(rolls.Count > 5 && rolls.All(r => r <= Item.MaximumDefenceBaseRoll));
        Assert.Null(Use(Poe2Crafting.SacredOrb, WandItem(ItemRarity.Normal), Wand));
    }

    [Fact]
    public void Vaal_always_corrupts_and_picks_among_its_outcomes()
    {
        var seen = new HashSet<string>();
        var start = Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Magic, Mods = [Ex(Life, 30)] };
        for (int seed = 0; seed < 80; seed++)
        {
            var item = Poe2Crafting.Apply(Poe2Crafting.VaalOrb, start, Cuirass, Ctx(seed) with { Mods = WithCorruption })!.Item;
            Assert.True(item.Corrupted);
            seen.Add(item.Sockets.Count == 1 ? "socket" : item.Mods.Any(m => m.Section == ModSection.Enchant) ? "enchant"
                : item.Mods.Single().Values[0] != 30 ? "reroll" : "none");
        }
        Assert.Equal(["enchant", "none", "reroll", "socket"], seen.Order());
        for (int seed = 0; seed < 30; seed++)
        {
            var o = Use(Poe2Crafting.VaalOrb, Poe2Items.Create(Cuirass), Cuirass, seed, Poe2Crafting.OmenCorruption)!;
            Assert.Single(o.Item.Sockets);                     // the only outcome left for a normal cuirass without enchants in the table
            Assert.Equal([Poe2Crafting.OmenCorruption], o.OmensUsed);
        }
        var corrupted = Poe2Items.Create(Cuirass) with { Corrupted = true };
        Assert.Null(Use(Poe2Crafting.VaalOrb, corrupted, Cuirass));
        Assert.Null(Use(Poe2Crafting.OrbOfAlchemy, corrupted, Cuirass));
        Assert.Null(Use(Poe2Crafting.ArmourersScrap, corrupted, Cuirass));
    }

    [Fact]
    public void The_corruption_implicit_goes_in_the_enchant_list_on_the_wire()
    {
        var item = Poe2Items.Create(Cuirass) with { Corrupted = true, Mods = [new(ModSection.Enchant, 401, [5])] };
        string hex = Convert.ToHexString(item.Payload());
        Assert.Contains("4800" + "00" + "01" + "9101" + "00" + "05", hex);     // flags 0x48: identified, bit 6; one mod
    }

    [Fact]
    public void Chance_needs_the_unique_items_and_may_destroy_unless_its_omen_is_active()
    {
        var normal = Poe2Items.Create(Cuirass);
        Assert.Null(Use(Poe2Crafting.OrbOfChance, normal, Cuirass));
        var unique = normal with { Rarity = ItemRarity.Unique };
        Assert.Equal(unique, Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, normal, Cuirass, Ctx(1) with { Unique = (_, _) => unique })!.Item);
        Assert.Equal(Poe2Crafting.OutcomeKind.Destroyed, Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, normal, Cuirass, Ctx(1) with { Unique = (_, _) => null })!.Kind);
        var kept = Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, normal, Cuirass, Ctx(1, Poe2Crafting.OmenChance) with { Unique = (_, _) => null })!;
        Assert.Equal((Poe2Crafting.OutcomeKind.Changed, normal), (kept.Kind, kept.Item));
    }

    [Fact]
    public void Fracturing_locks_one_mod_of_a_rare_with_four()
    {
        var item = Use(Poe2Crafting.FracturingOrb, Rare4(), Wand, 2)!.Item;
        Assert.Equal(1, item.FracturedCount);
        Assert.Equal(Explicits(Rare4()).Select(m => m.Hash).Order(), Explicits(item).Select(m => m.Hash).Order());
        Assert.Null(Use(Poe2Crafting.FracturingOrb, item, Wand));
        Assert.Null(Use(Poe2Crafting.FracturingOrb, WandItem(ItemRarity.Rare, 10, Ex(Spell), Ex(Cast), Ex(Int)), Wand));
    }

    [Fact]
    public void A_mirror_copy_is_mirrored_and_nothing_changes_it()
    {
        var o = Use(Poe2Crafting.MirrorOfKalandra, Rare4(), Wand)!;
        Assert.Equal((Poe2Crafting.OutcomeKind.Copied, true), (o.Kind, o.Item.Mirrored));
        Assert.Null(Use(Poe2Crafting.MirrorOfKalandra, o.Item, Wand));
        Assert.Null(Use(Poe2Crafting.ExaltedOrb, o.Item, Wand));
        Assert.Null(Use(Poe2Crafting.MirrorOfKalandra, Rare4() with { Rarity = ItemRarity.Unique }, Wand));
    }

    [Fact]
    public void Quality_currencies_add_by_rarity_up_to_twenty_on_their_own_items()
    {
        Assert.Equal(5, Use(Poe2Crafting.ArmourersScrap, Poe2Items.Create(Cuirass), Cuirass)!.Item.Quality);
        Assert.Equal(2, Use(Poe2Crafting.ArmourersScrap, Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Magic }, Cuirass)!.Item.Quality);
        Assert.Equal(1, Use(Poe2Crafting.ArmourersScrap, Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Rare }, Cuirass)!.Item.Quality);
        Assert.Equal(20, Use(Poe2Crafting.ArmourersScrap, Poe2Items.Create(Cuirass) with { Quality = 18 }, Cuirass)!.Item.Quality);
        Assert.Null(Use(Poe2Crafting.ArmourersScrap, Poe2Items.Create(Cuirass) with { Quality = 20 }, Cuirass));
        Assert.Null(Use(Poe2Crafting.ArmourersScrap, WandItem(ItemRarity.Normal), Wand));
        Assert.Null(Use(Poe2Crafting.BlacksmithsWhetstone, WandItem(ItemRarity.Normal), Wand));      // a wand is no martial weapon
        Assert.Equal(5, Use(Poe2Crafting.ArcanistsEtcher, WandItem(ItemRarity.Normal), Wand)!.Item.Quality);
        Assert.Equal(5, Use(Poe2Crafting.GemcuttersPrism, Poe2Items.Create(Gem), Gem)!.Item.Quality);
        Assert.Null(Use(Poe2Crafting.GlassblowersBauble, Poe2Items.Create(Gem), Gem));
    }

    [Fact]
    public void Artificers_orb_adds_augment_sockets_up_to_the_bases_limit()
    {
        var one = Use(Poe2Crafting.ArtificersOrb, Poe2Items.Create(Cuirass), Cuirass)!.Item;
        var two = Use(Poe2Crafting.ArtificersOrb, one, Cuirass)!.Item;
        Assert.Equal(2, two.Sockets.Count);
        Assert.Null(Use(Poe2Crafting.ArtificersOrb, two, Cuirass));
        var helmet = Use(Poe2Crafting.ArtificersOrb, Poe2Items.Create(Helmet), Helmet)!.Item;
        Assert.Null(Use(Poe2Crafting.ArtificersOrb, helmet, Helmet));
        Assert.NotNull(Use(Poe2Crafting.ArtificersOrb, WandItem(ItemRarity.Normal), Wand));
        Assert.Equal((2, 1), (Poe2Crafting.MaximumSockets(Cuirass), Poe2Crafting.MaximumSockets(Helmet)));
    }

    [Fact]
    public void Jewellers_orbs_set_a_skill_gems_support_sockets()
    {
        var gem = Poe2Items.Create(Gem) with { Sockets = [new(Poe2Items.SupportSocketColour), new(Poe2Items.SupportSocketColour)] };
        Assert.Equal(3, Use(Poe2Crafting.LesserJewellersOrb, gem, Gem)!.Item.Sockets.Count);
        var perfect = Use(Poe2Crafting.PerfectJewellersOrb, gem, Gem)!.Item;
        Assert.Equal(5, perfect.Sockets.Count);
        Assert.All(perfect.Sockets, socket => Assert.Equal(new ItemSocket(Poe2Items.SupportSocketColour), socket));   // the added ones too
        Assert.Null(Use(Poe2Crafting.LesserJewellersOrb, gem with { Sockets = [.. gem.Sockets, new(Poe2Items.SupportSocketColour)] }, Gem));
        Assert.Null(Use(Poe2Crafting.LesserJewellersOrb, WandItem(ItemRarity.Normal), Wand));
    }

    [Fact]
    public void An_essence_upgrades_a_magic_item_with_its_guaranteed_mod()
    {
        var magic = Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Magic, ItemLevel = 1, Mods = [Ex(StrRes)] };
        var item = Use(Cur + "CurrencyLesserEssenceLife", magic, Cuirass)!.Item;
        Assert.Equal(ItemRarity.Rare, item.Rarity);
        Assert.Equal([StrRes.Hash, Life.Hash], Explicits(item).Select(m => m.Hash));        // item level 1: essences ignore it
        Assert.Null(Use(Cur + "CurrencyLesserEssenceLife", Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Magic, Mods = [Ex(Life)] }, Cuirass));
        Assert.Null(Use(Cur + "CurrencyLesserEssenceLife", Poe2Items.Create(Helmet) with { Rarity = ItemRarity.Magic }, Helmet));   // no row
        Assert.Null(Use(Cur + "CurrencyLesserEssenceLife", magic with { Rarity = ItemRarity.Rare }, Cuirass));
        Assert.Null(Use(Cur + "CurrencyCorruptedEssenceDelirium", magic with { Rarity = ItemRarity.Rare }, Cuirass));    // special effect
    }

    [Fact]
    public void A_perfect_essence_swaps_a_mod_of_a_rare_for_its_own()
    {
        var rare = Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Rare, Mods = [Ex(Armour), Ex(StrRes)] };
        var item = Use(Cur + "CurrencyPerfectEssenceLife", rare, Cuirass)!.Item;
        Assert.Equal(2, Explicits(item).Count);
        Assert.Contains(Life.Hash, Explicits(item).Select(m => m.Hash));
        var keepPrefix = Use(Cur + "CurrencyPerfectEssenceLife", rare, Cuirass, 1, Poe2Crafting.OmenDextralCrystallisation)!.Item;
        Assert.Equal([Armour.Hash, Life.Hash], Explicits(keepPrefix).Select(m => m.Hash));
    }

    [Fact]
    public void A_rune_goes_into_an_empty_augment_socket_of_an_item_it_fits()
    {
        var socketed = Poe2Items.Create(Cuirass) with { Sockets = [new(Poe2Crafting.AugmentSocketColour)] };
        var item = Use(Rune.Id, socketed, Cuirass)!.Item;
        Assert.Equal(Rune.Hash, item.Sockets.Single().Gem!.TypeHash);
        Assert.Null(Use(Rune.Id, item, Cuirass));                                              // no empty socket left
        Assert.Null(Use(Rune.Id, Poe2Items.Create(Cuirass), Cuirass));                         // no socket
        Assert.Null(Use(Rune.Id, WandItem(ItemRarity.Normal) with { Sockets = [new(SocketColour.White)] }, Wand));   // no row for a wand
    }

    // ---- The session ------------------------------------------------------------------------------------------------

    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem> items, List<IReadOnlyList<SavedItem>>? saved = null,
        Func<Poe2Items.ItemType, Random, Item?>? unique = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
            weapon: Wand, items: items, onItems: saved is null ? null : saved.Add, mods: Table, random: new Random(1))
        { CraftingData = Data, UniqueRoller = unique };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] UseOn(uint inventory, uint item, uint targetInventory, uint target) =>
        Convert.FromHexString("008F00" + inventory.ToString("X8") + item.ToString("X8") + targetInventory.ToString("X8") + target.ToString("X8"));

    static byte[] RightClick(uint item) => Convert.FromHexString("007000" + Main.ToString("X8") + item.ToString("X8"));

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    static uint IdOf(InstanceSessionPoe2 session, Poe2Items.ItemType type) => session.MainInventory.First(e => e.Item.TypeHash == type.Hash).Id;

    [Fact]
    public void A_mirror_puts_a_mirrored_copy_in_the_main_inventory()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, MirrorType.Hash, 1), new SavedItem(Main, 2, 0, Cuirass.Hash, 1)]);
        uint cuirass = IdOf(session, Cuirass);
        var reply = session.Handle(UseOn(Main, IdOf(session, MirrorType), Main, cuirass), 0);
        Assert.Equal(["00DE", "00DE"], Ids(reply));
        var cuirasses = session.MainInventory.Where(e => e.Item.TypeHash == Cuirass.Hash).ToList();
        Assert.Equal(2, cuirasses.Count);
        Assert.Equal([false, true], cuirasses.Select(e => e.Item.Mirrored).Order());
        Assert.DoesNotContain(session.MainInventory, e => e.Item.TypeHash == MirrorType.Hash);
        Assert.Contains(session.SavedItems, s => s.Craft is { Mirrored: true });
    }

    [Fact]
    public void An_orb_of_chance_may_destroy_the_item()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, ChanceType.Hash, 2), new SavedItem(Main, 2, 0, Cuirass.Hash, 1)], unique: (_, _) => null);
        var reply = session.Handle(UseOn(Main, IdOf(session, ChanceType), Main, IdOf(session, Cuirass)), 0);
        Assert.Equal(["00DE", "00DE"], Ids(reply));
        Assert.DoesNotContain(session.MainInventory, e => e.Item.TypeHash == Cuirass.Hash);
        // a worn item is not destroyed: the use is refused
        Assert.Empty(session.Handle(UseOn(Main, IdOf(session, ChanceType), Weapon1, session.Weapon1.Single().Id), 0));
    }

    [Fact]
    public void An_active_omen_bends_the_next_orb_and_is_used_up()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, ExaltType.Hash, 2), new SavedItem(Main, 1, 0, GreaterExaltationOmen.Hash, 1),
            new SavedItem(Main, 2, 0, Wand.Hash, 1, ItemLevel: 10, Rarity: 2, Mods: [new(Spell.Hash, [30]), new(Cast.Hash, [10])])]);
        Assert.Equal(["00DE"], Ids(session.Handle(RightClick(IdOf(session, GreaterExaltationOmen)), 0)));
        Assert.Equal([GreaterExaltationOmen.Id], session.ActiveOmens);

        var reply = session.Handle(UseOn(Main, IdOf(session, ExaltType), Main, IdOf(session, Wand)), 0);

        Assert.Equal(["00DE", "00DE", "00DE"], Ids(reply));
        Assert.Equal(4, Explicits(session.MainInventory.First(e => e.Item.TypeHash == Wand.Hash).Item).Count);
        Assert.Empty(session.ActiveOmens);
        Assert.DoesNotContain(session.MainInventory, e => e.Item.TypeHash == GreaterExaltationOmen.Hash);
    }

    [Fact]
    public void Unsupported_omen_components_survive_entry_stash_and_recovery_without_an_active_effect()
    {
        var type = GreaterExaltationOmen with
        {
            Components = ["Base", "Stack", "Toggleable", "Usable", "NoWriterYet"]
        };
        var bag = new SavedItem(Main, 1, 0, type.Hash, 3);
        var stash = new SavedItem(InstanceStashPoe2.TabInventoryId(0), 2, 1, type.Hash, 5);
        var guild = new SavedItem(InstanceGuildPoe2.TabInventoryId(0), 3, 2, type.Hash, 7);

        InstanceSessionPoe2 Join(Poe2Items.ItemType known, SavedItem a, SavedItem b, SavedItem c)
        {
            var session = new InstanceSessionPoe2(new(200, 200, 58),
                itemTypes: new Dictionary<string, Poe2Items.ItemType> { [known.Id] = known },
                items: [a], stash: [b]);
            session.SetUpGuild(true, "test", null, [c], null, null);
            session.Handle(AreaGenerated, 0);
            Assert.True(session.InWorld);
            return session;
        }

        var first = Join(type, bag, stash, guild);
        Assert.Empty(first.MainInventory);
        Assert.Empty(first.StashTab(0));
        Assert.Empty(first.ActiveOmens);
        Assert.Equal(bag, Assert.Single(first.SavedItems));
        Assert.Equal(stash, Assert.Single(first.SavedStash));
        Assert.Equal(guild, Assert.Single(first.SavedGuildStash));

        // A later session with a supported test catalogue can restore each original record once.
        var next = Join(GreaterExaltationOmen, first.SavedItems.Single(),
            first.SavedStash.Single(), first.SavedGuildStash.Single());
        Assert.Equal(3, Assert.Single(next.MainInventory).Item.StackSize);
        Assert.Equal(5, Assert.Single(next.StashTab(0)).Item.StackSize);
        Assert.Equal(7, Assert.Single(next.SavedGuildStash).Stack);
        Assert.Empty(next.ActiveOmens);
    }

    [Fact]
    public void Currency_omens_use_the_1_0_path_and_toggle_component()
    {
        var current = GreaterExaltationOmen;
        Assert.True(InstanceSessionPoe2.IsOmen(current));
        Assert.False(InstanceSessionPoe2.IsOmen(current with { Components = ExaltType.Components }));
        Assert.False(InstanceSessionPoe2.IsOmen(ExaltType with { Components = current.Components }));
        Assert.True(InstanceSessionPoe2.IsOmen(current with
        {
            Id = "Metadata/Items/Omens/" + Poe2Crafting.OmenGreaterExaltation, Components = ExaltType.Components
        }));

        var result = Use(Poe2Crafting.ExaltedOrb, Rare4(), Wand, 2, current.Id)!;
        Assert.Equal(6, Explicits(result.Item).Count);
        Assert.Equal([Poe2Crafting.OmenGreaterExaltation], result.OmensUsed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Refused_and_unrelated_crafts_preserve_an_omen_until_use_or_cancellation(bool cancel)
    {
        var session = InWorld([new(Main, 0, 0, ExaltType.Hash, 2), new(Main, 1, 0, GreaterExaltationOmen.Hash, 1),
            new(Main, 2, 0, Wand.Hash, 1, ItemLevel: 10, Rarity: 2, Mods: [new(Spell.Hash, [30]), new(Cast.Hash, [10])]),
            new(Main, 3, 0, ScrapType.Hash, 2), new(Main, 4, 0, Cuirass.Hash, 1)]);
        int Count(Poe2Items.ItemType type) => session.SavedItems.Where(i => i.TypeHash == type.Hash).Sum(i => i.Stack);
        IReadOnlyList<byte[]> Apply(Poe2Items.ItemType currency, Poe2Items.ItemType target) =>
            session.Handle(UseOn(Main, IdOf(session, currency), Main, IdOf(session, target)), 0);

        Assert.Equal(["00DE"], Ids(session.Handle(RightClick(IdOf(session, GreaterExaltationOmen)), 0)));
        Assert.Equal([GreaterExaltationOmen.Id], session.ActiveOmens);
        Assert.Empty(Apply(ExaltType, Cuirass));
        Assert.Equal(2, Count(ExaltType));
        Assert.Equal(1, Count(GreaterExaltationOmen));
        Assert.Equal([GreaterExaltationOmen.Id], session.ActiveOmens);

        Assert.Equal(["00DE", "00DE"], Ids(Apply(ScrapType, Cuirass)));
        Assert.Equal(1, Count(ScrapType));
        Assert.Equal(1, Count(GreaterExaltationOmen));
        Assert.Equal([GreaterExaltationOmen.Id], session.ActiveOmens);
        if (cancel)
        {
            Assert.Equal(["00DE"], Ids(session.Handle(RightClick(IdOf(session, GreaterExaltationOmen)), 0)));
            Assert.Empty(session.ActiveOmens);
        }

        var reply = Apply(ExaltType, Wand);
        Assert.Equal(cancel ? 2 : 3, reply.Count);
        Assert.Equal(cancel ? 3 : 4, Explicits(session.MainInventory.Single(e => e.Item.TypeHash == Wand.Hash).Item).Count);
        Assert.Equal(1, Count(ExaltType));
        Assert.Equal(cancel ? 1 : 0, Count(GreaterExaltationOmen));
        Assert.Empty(session.ActiveOmens);
    }

    [Fact]
    public void A_right_click_on_an_active_omen_turns_it_off()
    {
        var session = InWorld([new SavedItem(Main, 1, 0, GreaterExaltationOmen.Hash, 1)]);
        uint first = IdOf(session, GreaterExaltationOmen);
        session.Handle(RightClick(first), 0);
        Assert.Equal([GreaterExaltationOmen.Id], session.ActiveOmens);
        session.Handle(RightClick(IdOf(session, GreaterExaltationOmen)), 0);
        Assert.Empty(session.ActiveOmens);
        Assert.Empty(session.Handle(RightClick(first), 0));   // the id of before the first click is gone
        Assert.Empty(session.ActiveOmens);
    }

    [Fact]
    public void The_client_is_sent_the_omen_again_with_its_active_byte()
    {
        var session = InWorld([new SavedItem(Main, 1, 0, GreaterExaltationOmen.Hash, 3)]);
        foreach (bool active in new[] { true, false })
        {
            uint old = IdOf(session, GreaterExaltationOmen);
            var reply = Assert.Single(session.Handle(RightClick(old), 0));
            var omen = Assert.Single(session.MainInventory);
            Assert.NotEqual(old, omen.Id);
            Assert.Equal((1, 0, 3, active), (omen.X, omen.Y, omen.Item.StackSize, omen.Item.Active));
            Assert.Contains(Convert.ToHexString(omen.Item.Payload()), Convert.ToHexString(reply));
            // Base, then Stack (u16 LE), then Toggleable (u8), which is last: Usable has no data.
            Assert.Equal(active ? "030001" : "030000", Convert.ToHexString(omen.Item.Payload()[^3..]));
        }
    }

    [Fact]
    public void One_activation_of_a_stack_is_good_for_one_use()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, ExaltType.Hash, 2), new SavedItem(Main, 1, 0, GreaterExaltationOmen.Hash, 3),
            new SavedItem(Main, 2, 0, Wand.Hash, 1, ItemLevel: 10, Rarity: 2, Mods: [new(Spell.Hash, [30]), new(Cast.Hash, [10])])]);
        session.Handle(RightClick(IdOf(session, GreaterExaltationOmen)), 0);
        Assert.Equal(["00DE", "00DE", "00DE"], Ids(session.Handle(UseOn(Main, IdOf(session, ExaltType), Main, IdOf(session, Wand)), 0)));
        var left = session.MainInventory.Single(e => e.Item.TypeHash == GreaterExaltationOmen.Hash);
        Assert.Equal((1, 0, 2, false), (left.X, left.Y, left.Item.StackSize, left.Item.Active));
        Assert.Empty(session.ActiveOmens);
    }

    [Fact]
    public void An_omen_put_anywhere_is_inactive()
    {
        var omen = Poe2Items.Create(GreaterExaltationOmen, 3) with { Active = true };
        var grid = new Poe2Inventory(Main, 12, 5);
        grid.Add(omen, 1, 1, 10);
        grid.Restore(omen, 1, 1, 5, 0);
        grid.Place(omen, 1, 1, 6, 0, 10);
        Assert.Equal(3, grid.Items.Count);
        Assert.All(grid.Items, e => Assert.False(e.Item.Active));
        // A stack that grows or shrinks where it lies keeps its state.
        grid.Replace(grid.Items[1].Id, grid.Items[1].Item with { Active = true });
        uint active = grid.Items[1].Id;
        grid.Take(active);
        Assert.True(grid.Items.Single(e => e.X == 5).Item.Active);
    }

    // The numbers are the server's provisional values. Check what the session actually sends and persists.
    [Theory]
    [InlineData(ItemRarity.Normal, 5, 0)]
    [InlineData(ItemRarity.Magic, 2, 0)]
    [InlineData(ItemRarity.Normal, 5, 19)]
    [InlineData(ItemRarity.Magic, 2, 19)]
    [InlineData(ItemRarity.Rare, 1, 1)]
    [InlineData(ItemRarity.Unique, 1, 1)]
    public void Armour_quality_spends_one_scrap_per_change_and_survives_a_reload(ItemRarity rarity, int gain, byte initial)
    {
        const uint word = 4567;
        var previous = Poe2Uniques.Current;
        try
        {
            Poe2Uniques.Current = new([new Poe2Uniques.Unique("Test Cuirass", word, Cuirass.Id, null, null, 1,
                null, "armour", null, false, [])]);
            var saved = new List<IReadOnlyList<SavedItem>>();
            // Leave a scrap for the refused use at the cap, even with one-point increments.
            var armour = new SavedItem(Main, 2, 0, Cuirass.Hash, 1, ItemLevel: 30, Rarity: (byte)rarity,
                Mods: rarity is ItemRarity.Magic or ItemRarity.Rare ? [new(Life.Hash, [30])] : null,
                Name: rarity == ItemRarity.Unique ? [word] : null, Craft: new(Quality: initial));
            var session = InWorld([new(Main, 0, 0, ScrapType.Hash, 20), armour, new(Main, 5, 0, Wand.Hash, 1)], saved);
            void Check(int quality, int remaining)
            {
                var item = Assert.Single(session.MainInventory, e => e.Item.TypeHash == Cuirass.Hash).Item;
                Assert.Equal(rarity, item.Rarity);
                Assert.Equal(30, item.ItemLevel);
                Assert.Equal(quality, item.Quality);
                Assert.Equal(remaining, Assert.Single(session.SavedItems, s => s.TypeHash == ScrapType.Hash).Stack);
            }
            IReadOnlyList<byte[]> ApplyTo(Poe2Items.ItemType target) =>
                session.Handle(UseOn(Main, IdOf(session, ScrapType), Main, IdOf(session, target)), 0);

            Check(initial, 20);
            Assert.Empty(ApplyTo(Wand));
            Check(initial, 20);
            int left = 20;
            for (int quality = initial; quality < 20;)
            {
                Assert.Equal(["00DE", "00DE"], Ids(ApplyTo(Cuirass)));
                quality = Math.Min(20, quality + gain);
                Check(quality, --left);
                var snapshot = Assert.Single(saved);
                Assert.Equal(quality, Assert.Single(snapshot, s => s.TypeHash == Cuirass.Hash).Craft!.Quality);
                session = InWorld(snapshot, saved);
                saved.Clear();
                Check(quality, left);
            }
            Assert.Empty(ApplyTo(Cuirass));
            Assert.Empty(saved);
            Check(20, left);
        }
        finally { Poe2Uniques.Current = previous; }
    }

    [Fact]
    public void Quality_corruption_fractures_and_sockets_come_back_after_a_relog()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld([new SavedItem(Main, 0, 0, ScrapType.Hash, 3), new SavedItem(Main, 2, 0, Cuirass.Hash, 1)], saved);
        session.Handle(UseOn(Main, IdOf(session, ScrapType), Main, IdOf(session, Cuirass)), 0);
        var craft = Assert.Single(saved[^1], s => s.TypeHash == Cuirass.Hash).Craft!;
        Assert.Equal(5, craft.Quality);

        var full = new SavedItem(Main, 2, 0, Cuirass.Hash, 1, Rarity: 2, Mods: [new(Life.Hash, [30]), new(Armour.Hash, [12]), new(StrRes.Hash, [7]), new(Life.Hash, [31])],
            Craft: new(Quality: 12, Corrupted: true, Fractured: 1, Enchants: [new(0xdead, [1])], Sockets: [Rune.Hash, 0], DefenceRoll: 9));
        var again = InWorld([full]).MainInventory.Single().Item;
        Assert.Equal((12, true, 1, 9), ((int)again.Quality, again.Corrupted, (int)again.FracturedCount, (int)again.DefenceBaseRoll));
        Assert.DoesNotContain(again.Mods, m => m.Section == ModSection.Enchant);       // a mod the table does not know is dropped
        Assert.Equal([Rune.Hash, 0u], again.Sockets.Select(s => s.Gem?.TypeHash ?? 0u));
    }

    [Fact]
    public void The_crafting_data_is_read_from_its_file()
    {
        string path = Path.Combine(Path.GetTempPath(), $"poe2-crafting-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"tiered":{"Metadata/Items/Currency/CurrencyRerollRare2":35},
             "essences":[{"id":"Metadata/Items/Currency/CurrencyEssenceLife","perfect":false,"removes":false,
               "mods":[{"classes":["Body Armour"],"mod":"IncreasedLife7","outcomes":[],"text":""},{"classes":["Ring"],"mod":null,"outcomes":["A","B"],"text":"x"}]}],
             "soulCores":[{"id":"Metadata/Items/SoulCores/RuneFire","type":"Rune","level":15,"unique":true,"jewellery":true,
               "stats":[{"category":"Armour","classes":[],"stats":[["base_fire_damage_resistance_%",14]]}]}]}
            """);
        try
        {
            var data = Poe2CraftingData.Load(path);
            Assert.Equal(35, data.MinimumModLevel(Cur + "CurrencyRerollRare2"));
            var essence = data.EssenceOf(Cur + "CurrencyEssenceLife")!;
            Assert.Equal(("IncreasedLife7", (string?)null, 2), (essence.Mods[0].Mod, essence.Mods[1].Mod, essence.Mods[1].Outcomes.Count));
            Assert.Equal(("Rune", 14), (data.SoulCoreOf(Rune.Id)!.Type, data.SoulCoreOf(Rune.Id)!.Stats[0].Stats[0].Value));
            Assert.Same(Poe2CraftingData.Empty, Poe2CraftingData.Load(path + ".missing"));
        }
        finally { File.Delete(path); }
    }
}
