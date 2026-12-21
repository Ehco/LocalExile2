using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 implicit mods on item bases, magic and rare drops, and the worn mods in the character sheet
/// (PORTING-POE2.md, wave 42; written without a live test).</summary>
public class ImplicitsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Ring1 = 7;

    [Fact]
    public void Hidden_mods_never_write_a_list_or_set_bit_eleven()
    {
        var implicitMod = new ItemMod(ModSection.Implicit, 0x1234, [5]);
        var hidden = new ItemMod(ModSection.Hidden, 0xabcd, [12]);
        var item = new Item(1, ["Mods"], 0) { RequiredLevel = 1, Mods = [implicitMod] };
        Assert.Equal(item.Payload(), (item with { Mods = [implicitMod, hidden] }).Payload());
        var monster = new BlobWriter();
        MagicProperties.WriteObjectPoe2(monster, mods: [implicitMod, hidden]);
        Assert.Equal("1800" + "00" + "01" + "3412" + "00" + "05" + "00", Convert.ToHexString(monster.ToArray()));
    }

    static Poe2Items.ImplicitMod Implicit(string id, ushort hash, params (string Id, int Min, int Max)[] stats) =>
        new(id, hash, [.. stats.Select(s => new Poe2Items.ModRange(s.Id, s.Min, s.Max))]);

    // Iron Ring (BaseItemTypes row 2583) with its Implicit_Mods row 1586, as item_types.py writes it.
    static readonly Poe2Items.ItemType IronRing = new("Metadata/Items/Rings/FourRing1", 2583, "Iron Ring", 3693964635, 1, 1, 1, 36880,
        ["Base", "LocalStats", "Mods", "Sockets"], ItemClass: 5, ClassName: "Ring", Tags: ["default", "ring"],
        Implicits: [Implicit("RingImplicitPhysicalDamage1", 6949, ("attack_minimum_added_physical_damage", 1, 1), ("attack_maximum_added_physical_damage", 4, 4))]);
    static readonly Poe2Items.ItemType LazuliRing = IronRing with
    {
        Id = "Metadata/Items/Rings/FourRing2", Row = 2584, Name = "Lazuli Ring", Hash = 0x22334455,
        Implicits = [Implicit("RingImplicitIncreasedMana1", 10576, ("base_maximum_mana", 20, 30))],
    };
    static readonly Poe2Items.ItemType PenumbraRing = IronRing with
    {
        Id = "Metadata/Items/Rings/FourRingLake3", Row = 2657, Name = "Penumbra Ring", Hash = 1758796442,
        Implicits = [Implicit("RingImplicitPrefixSuffixAllowed3", 64546, ("local_maximum_prefixes_allowed_+", 2, 2), ("local_maximum_suffixes_allowed_+", -2, -2))],
    };
    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, Stance: 2, Wieldable: 2, StartingClasses: [1], Tags: ["default", "wand", "onehand"]);

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types =
        new[] { IronRing, LazuliRing, PenumbraRing, Wand }.ToDictionary(t => t.Id);

    static Poe2ModTable.Mod Mod(string id, ushort hash, string kind, string family, string stat, int min, int max, int level = 1) =>
        new(id, hash, id, kind, level, 0, [family], [new Poe2ModTable.ModStat(stat, min, max)], [("ring", 1), ("default", 0)]);

    // Ring prefixes and suffixes, enough for a full rare (three of each), one of a shared family.
    static readonly Poe2ModTable.Mod Life = Mod("IncreasedLife1", 100, Poe2ModTable.Prefix, "IncreasedLife", "base_maximum_life", 10, 19);
    static readonly Poe2ModTable.Mod Life2 = Mod("IncreasedLife2", 101, Poe2ModTable.Prefix, "IncreasedLife", "base_maximum_life", 20, 29);
    static readonly Poe2ModTable.Mod Mana = Mod("IncreasedMana1", 102, Poe2ModTable.Prefix, "IncreasedMana", "base_maximum_mana", 10, 19);
    static readonly Poe2ModTable.Mod Accuracy = Mod("IncreasedAccuracy1", 103, Poe2ModTable.Prefix, "IncreasedAccuracy", "accuracy_rating", 10, 20);
    static readonly Poe2ModTable.Mod Flat = Mod("AddedPhysical1", 104, Poe2ModTable.Prefix, "PhysicalDamage", "attack_minimum_added_physical_damage", 1, 2);
    static readonly Poe2ModTable.Mod Strength = Mod("Strength1", 200, Poe2ModTable.Suffix, "Strength", "additional_strength", 5, 8);
    static readonly Poe2ModTable.Mod Dexterity = Mod("Dexterity1", 201, Poe2ModTable.Suffix, "Dexterity", "additional_dexterity", 5, 8);
    static readonly Poe2ModTable.Mod Intelligence = Mod("Intelligence1", 202, Poe2ModTable.Suffix, "Intelligence", "additional_intelligence", 5, 8);
    static readonly Poe2ModTable.Mod FireResistance = Mod("FireResist1", 203, Poe2ModTable.Suffix, "FireResistance", "base_fire_damage_resistance_%", 6, 10);
    static readonly Poe2ModTable.Word Dire = new(4053401100, "Dire", Poe2ModTable.FirstWords, [("ring", 1000), ("default", 0)]);
    static readonly Poe2ModTable.Word Bind = new(2375626969, " Bind", Poe2ModTable.SecondWords, [("ring", 1000), ("default", 0)]);
    static readonly Poe2ModTable.Word MapOnly = new(1222507149, " Abyss", Poe2ModTable.SecondWords, [("map", 1000), ("default", 0)]);
    static readonly Poe2ModTable Table = new([Life, Life2, Mana, Accuracy, Flat, Strength, Dexterity, Intelligence, FireResistance],
        [Dire, Bind, MapOnly]);

    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem>? items = null, List<IReadOnlyList<SavedItem>>? saved = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
            weapon: Wand, items: items, onItems: saved is null ? null : saved.Add, mods: Table, random: new Random(1));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    [Fact]
    public void An_iron_ring_carries_its_implicit_in_the_mods_component()
    {
        var ring = Poe2Items.Create(IronRing) with { RequiredLevel = 1 };

        var mod = Assert.Single(ring.Mods);
        Assert.Equal((ModSection.Implicit, (ushort)6949), (mod.Section, mod.Hash));
        Assert.Equal([1, 4], mod.Values);
        // Base; Mods: item level, requirement, usable 7, u8 flags, two empty nested lists; magic properties: flags 0x0018
        // (normal, identified, the implicit list: bit 4), u8 +0x7a, 1 mod: u16 HASH16 0x1b25, u8 0, compact 1 and 4;
        // Sockets (none).
        Assert.Equal("5B6D2DDC" + "0000" + "109000000000" + "00" + "010107000000" + "1800" + "00" + "01" + "251B" + "00" + "01" + "04" + "00",
            Convert.ToHexString(ring.Payload()));
    }

    [Fact]
    public void Implicits_are_rolled_in_their_range_and_fixed_without_a_generator()
    {
        var values = Enumerable.Range(0, 100).Select(seed => Poe2Items.Create(LazuliRing, 1, new Random(seed)).Mods.Single().Values.Single()).ToList();
        Assert.All(values, v => Assert.InRange(v, 20, 30));
        Assert.True(values.Distinct().Count() > 3);
        // A vendor's line and the starting weapon: the type's own roll, the same each time.
        Assert.Equal(Poe2Items.Create(LazuliRing).Mods.Single().Values, Poe2Items.Create(LazuliRing).Mods.Single().Values);
        // A base without implicits draws nothing and carries no mods.
        Assert.Empty(Poe2Items.Create(Wand).Mods);
    }

    [Fact]
    public void Transmutation_keeps_the_implicit_and_adds_an_explicit()
    {
        var ring = Poe2Items.Create(IronRing);
        var magic = Poe2Currency.Apply(Poe2Currency.OrbOfTransmutation, ring, IronRing, Table, new Random(2))!;
        Assert.Equal([ModSection.Implicit, ModSection.Explicit], magic.Mods.Select(m => m.Section));
        Assert.Equal(ring.Mods[0], magic.Mods[0]);
        // the explicit list comes after the implicit one (flags 0x0039: magic, identified, bits 4 and 5)
        Assert.Contains("3900" + "00" + "01" + "251B" + "00" + "01" + "04", Convert.ToHexString(magic.Payload()));
    }

    [Fact]
    public void Drops_are_normal_magic_or_rare_with_the_affix_counts_of_each()
    {
        var counts = new Dictionary<ItemRarity, int>();
        for (int seed = 0; seed < 2000; seed++)
        {
            var item = Poe2Currency.RollDropRarity(Poe2Items.Create(IronRing, 1, new Random(seed)), IronRing, Table, new Random(seed));
            counts[item.Rarity] = counts.GetValueOrDefault(item.Rarity) + 1;
            var explicits = item.Mods.Where(m => m.Section == ModSection.Explicit).ToList();
            Assert.Equal(ModSection.Implicit, item.Mods[0].Section);
            int prefixes = explicits.Count(m => Table.KindOf(m) == Poe2ModTable.Prefix), suffixes = explicits.Count(m => Table.KindOf(m) == Poe2ModTable.Suffix);
            Assert.False(explicits.Any(m => m.Hash == Life.Hash) && explicits.Any(m => m.Hash == Life2.Hash));   // one family
            switch (item.Rarity)
            {
                case ItemRarity.Normal: Assert.Empty(explicits); Assert.Empty(item.NameWords); break;
                case ItemRarity.Magic:
                    Assert.InRange(explicits.Count, 1, 2);
                    Assert.True(prefixes <= 1 && suffixes <= 1);
                    Assert.Empty(item.NameWords);
                    break;
                case ItemRarity.Rare:
                    Assert.InRange(explicits.Count, 3, 6);
                    Assert.True(prefixes <= 3 && suffixes <= 3);
                    Assert.Equal([Dire.Hash, Bind.Hash], item.NameWords);   // never the map's word
                    break;
            }
            // Magic and rare drops come unidentified (a Scroll of Wisdom shows them); a normal item is identified.
            Assert.Equal(item.Rarity == ItemRarity.Normal, item.Identified);
        }
        // 6 % rare, 24 % magic (ours)
        Assert.InRange(counts[ItemRarity.Rare], 70, 170);
        Assert.InRange(counts[ItemRarity.Magic], 400, 570);
    }

    [Fact]
    public void A_rare_is_sent_with_its_name_words()
    {
        var rare = Poe2Items.Create(IronRing) with
        {
            Rarity = ItemRarity.Rare, RequiredLevel = 1, NameWords = [Dire.Hash, Bind.Hash],
            Mods = [.. Poe2Items.Create(IronRing).Mods, new ItemMod(ModSection.Explicit, Strength.Hash, [6])],
        };
        // flags 0x013a: rare (2), identified (8), bits 4, 5 and 8 (the Words name); implicit list, name (u8 2, u32 HASH32
        // × 2), explicit list.
        Assert.Contains("3A01" + "00" + "01251B000104" + "02" + "0CFE99F1" + "D930998D" + "01" + "C800" + "00" + "06",
            Convert.ToHexString(rare.Payload()));
    }

    [Fact]
    public void A_drop_without_a_mod_that_fits_stays_normal()
    {
        var item = Poe2Items.Create(Wand) with { ItemLevel = 1 };
        for (int seed = 0; seed < 100; seed++)
            Assert.Equal(ItemRarity.Normal, Poe2Currency.RollDropRarity(item, Wand, Table, new Random(seed)).Rarity);   // ring mods only
    }

    [Fact]
    public void Implicits_move_the_affix_limits()
    {
        var penumbra = Poe2Items.Create(PenumbraRing);
        Assert.Equal((5, 1), Poe2Currency.AffixLimits(penumbra, PenumbraRing, ItemRarity.Rare));
        Assert.Equal((3, 0), Poe2Currency.AffixLimits(penumbra, PenumbraRing, ItemRarity.Magic));
        Assert.Equal((3, 3), Poe2Currency.AffixLimits(Poe2Items.Create(IronRing), IronRing, ItemRarity.Rare));
        for (int seed = 0; seed < 300; seed++)
        {
            var item = Poe2Currency.RollDropRarity(penumbra, PenumbraRing, Table, new Random(seed));
            Assert.True(item.Mods.Count(m => m.Section == ModSection.Explicit && Table.KindOf(m) == Poe2ModTable.Suffix) <= (item.Rarity == ItemRarity.Rare ? 1 : 0));
        }
    }

    [Fact]
    public void Gear_drops_roll_their_implicits_and_rarity_with_the_mod_table()
    {
        var types = new Dictionary<string, Poe2Items.ItemType> { [IronRing.Id] = IronRing };
        var drops = Enumerable.Range(0, 3000).Select(seed => Poe2Drops.RollGear(types, 5, 0, new Random(seed), Table)).OfType<Item>().ToList();
        Assert.NotEmpty(drops);
        Assert.All(drops, d => Assert.Equal(6949, d.Mods[0].Hash));
        Assert.Contains(drops, d => d.Rarity == ItemRarity.Magic);
        Assert.Contains(drops, d => d.Rarity == ItemRarity.Rare);
        // without a table every drop is normal, as before
        Assert.All(Enumerable.Range(0, 300).Select(seed => Poe2Drops.RollGear(types, 5, 0, new Random(seed))).OfType<Item>(),
            d => Assert.Equal(ItemRarity.Normal, d.Rarity));
    }

    [Fact]
    public void Implicits_and_a_rare_name_survive_a_relog()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld([new SavedItem(Main, 0, 0, LazuliRing.Hash, 1, Implicits: [new(10576, [27])]),
            new SavedItem(Main, 1, 0, IronRing.Hash, 1, Rarity: 2, Mods: [new(Strength.Hash, [6]), new(Mana.Hash, [12])],
                Implicits: [new(6949, [1, 4])], Name: [Dire.Hash, Bind.Hash])], saved);

        var lazuli = session.MainInventory.Single(e => e.Item.TypeHash == LazuliRing.Hash).Item;
        Assert.Equal(27, lazuli.Mods.Single().Values.Single());
        var rare = session.MainInventory.Single(e => e.Item.TypeHash == IronRing.Hash).Item;
        Assert.Equal((ItemRarity.Rare, 3), (rare.Rarity, rare.Mods.Count));
        Assert.Equal([ModSection.Implicit, ModSection.Explicit, ModSection.Explicit], rare.Mods.Select(m => m.Section));
        Assert.Equal([Dire.Hash, Bind.Hash], rare.NameWords);

        var again = session.SavedItems.Single(s => s.TypeHash == IronRing.Hash);
        Assert.Equal(2, again.Rarity);
        Assert.Equal([1, 4], again.Implicits!.Single().Values);
        Assert.Equal([Dire.Hash, Bind.Hash], again.Name);
        Assert.Null(session.SavedItems.Single(s => s.TypeHash == Wand.Hash).Implicits);   // a base without implicits
    }

    [Fact]
    public void A_save_from_before_gets_the_bases_implicit_and_a_foreign_one_is_dropped()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, IronRing.Hash, 1),
            new SavedItem(Main, 1, 0, LazuliRing.Hash, 1, Implicits: [new(6949, [1, 4]), new(10576, [1, 2])])]);

        Assert.Equal([1, 4], session.MainInventory.Single(e => e.Item.TypeHash == IronRing.Hash).Item.Mods.Single().Values);
        Assert.Empty(session.MainInventory.Single(e => e.Item.TypeHash == LazuliRing.Hash).Item.Mods);   // not its row; wrong count
    }

    [Fact]
    public void A_worn_rings_mana_and_strength_count_in_the_sheet()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, LazuliRing.Hash, 1, Rarity: 1, Mods: [new(Strength.Hash, [7])],
            Implicits: [new(10576, [25])])]);
        var before = session.Sheet;
        session.Handle(Convert.FromHexString("003900" + Main.ToString("X8") + session.MainInventory.Single().Id.ToString("X8") + "00000000" + "FF" + "00" + "00"), 0);

        var reply = session.Handle(Convert.FromHexString("003800" + Ring1.ToString("X8") + "00000000" + "00000000" + "00" + "FF" + "00" + "00"), 0);

        Assert.Contains("01D3", Ids(reply));
        var after = session.Sheet;
        Assert.Equal(before.Strength + 7, after.Strength);
        // the implicit's 25 mana; strength gives 2 life a point
        Assert.Equal(before.MaximumMana + 25, after.MaximumMana);
        Assert.Equal(before.MaximumLife + 7 * Poe2CharacterStats.LifePerStrength, after.MaximumLife);
    }

    [Fact]
    public void Implicits_and_words_are_read_from_their_files()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"poe2-implicits-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "item-types.json"), """
                [
                 {"id":"Metadata/Items/Rings/FourRing1","row":2583,"name":"Iron Ring","hash":3693964635,"width":1,"height":1,"dropLevel":1,"visualIdentity":36880,"components":["Base","LocalStats","Mods","Sockets"],"maxStack":1,"tags":["default","ring"],"itemClass":5,"className":"Ring","stance":null,"wieldable":null,"implicits":[{"id":"RingImplicitPhysicalDamage1","hash":6949,"stats":[{"id":"attack_minimum_added_physical_damage","min":1,"max":1},{"id":"attack_maximum_added_physical_damage","min":4,"max":4}]}]}
                ]
                """);
            File.WriteAllText(Path.Combine(dir, "mods.json"), """
                [
                 {"id":"Strength1","hash":200,"name":"of the Brute","kind":"suffix","level":1,"type":1,"families":["Strength"],"stats":[["additional_strength",5,8]],"spawnWeights":[["ring",1],["default",0]]}
                ]
                """);
            File.WriteAllText(Path.Combine(dir, Poe2ModTable.WordsFile), """
                [
                 {"hash":4053401100,"text":"Dire","list":1,"spawnWeights":[["ring",1000],["default",0]]},
                 {"hash":2375626969,"text":" Bind","list":2,"spawnWeights":[["belt",1000],["ring",1000],["default",0]]}
                ]
                """);
            var ring = Poe2Items.Load(Path.Combine(dir, "item-types.json"))[IronRing.Id];
            var implicitMod = Assert.Single(ring.Implicits!);
            Assert.Equal(((ushort)6949, 2, 4), (implicitMod.Hash, implicitMod.Stats.Length, implicitMod.Stats[1].Max));
            var table = Poe2ModTable.Load(Path.Combine(dir, "mods.json"));
            Assert.Equal(2, table.Words.Count);
            var name = table.RareName(["default", "ring"], new Random(1));
            Assert.Equal("Dire Bind", table.NameOf(name));
            Assert.Empty(table.RareName(["default", "map"], new Random(1)));
        }
        finally { Directory.Delete(dir, true); }
    }

    // A Scroll of Wisdom identifies a magic or rare item; an orb leaves an unidentified one alone, and the save keeps it.
    [Fact]
    public void A_scroll_of_wisdom_identifies_and_orbs_wait_for_it()
    {
        var item = new Item(1, ["Base", "Mods"], 0) { Rarity = ItemRarity.Magic, Identified = false };
        var type = new Poe2Items.ItemType("Metadata/Items/Rings/Ring1", 1, "Iron Ring", 1, 1, 1, 1, 0, ["Base", "Mods"]);
        var table = new Poe2ModTable([new Poe2ModTable.Mod("X", 1, "x", "Prefix", 1, 1, ["g"], [], [("default", 1)])]);

        Assert.True(Poe2Currency.Apply(Poe2Currency.ScrollOfWisdom, item, type, table, new Random(1))!.Identified);
        Assert.Null(Poe2Currency.Apply(Poe2Currency.OrbOfAugmentation, item, type, table, new Random(1)));
        Assert.Null(Poe2Currency.Apply(Poe2Currency.ScrollOfWisdom, item with { Identified = true }, type, table, new Random(1)));
    }
}

