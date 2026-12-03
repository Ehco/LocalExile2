using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 vendors' stock by vendor, the gamble, the refresh at a level up and the disenchant (PORTING-POE2.md,
/// wave 71). Fixed seeds throughout.</summary>
public class VendorsPoe2Tests
{
    static Poe2Items.ItemType Gear(string id, int row, string cls, int drop, int gold, bool weapon = false) =>
        new(id, row, id[(id.LastIndexOf('/') + 1)..], (uint)(0x1000 + row), 1, 1, drop, (ushort)row, ["Base", "Mods"],
            ClassName: cls, Gold: gold, Weapon: weapon ? new(1, 2, 1000, 11, 500) : null, Armour: weapon ? null : new(10, 0, 0));

    static readonly Poe2Items.ItemType Club = Gear("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1", 1, "One Hand Mace", 1, 40, weapon: true);
    static readonly Poe2Items.ItemType Bow = Gear("Metadata/Items/Weapons/TwoHandWeapons/Bows/FourBow1", 2, "Bow", 1, 45, weapon: true);
    static readonly Poe2Items.ItemType Wand = Gear("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 3, "Wand", 1, 10, weapon: true);
    static readonly Poe2Items.ItemType Cuirass = Gear("Metadata/Items/Armours/BodyArmours/FourBodyStr1", 4, "Body Armour", 1, 50);
    static readonly Poe2Items.ItemType Plate = Gear("Metadata/Items/Armours/BodyArmours/FourBodyStr2", 5, "Body Armour", 11, 60);
    static readonly Poe2Items.ItemType Hybrid = Gear("Metadata/Items/Armours/BodyArmours/FourBodyStrDex1", 6, "Body Armour", 4, 55);
    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/FourRing1", 7, "Iron Ring", 0x2007, 1, 1, 1, 7, ["Base", "Mods"], ClassName: "Ring", Gold: 1000);
    // The gamble bases as the data has them: BaseItemTypes InheritsFrom Metadata/Items/Item, whose .it is Base alone (no
    // .it of their own), so Base is their only component.
    static readonly Poe2Items.ItemType BodyGamble = new("Metadata/Items/Armours/BodyArmours/FourBodyStrGamble", 8, "Random Body Armour", 0x2008, 2, 3, 1, 8,
        ["Base"], ClassName: "HiddenItem", Gold: 350, Unsellable: true);
    static readonly Poe2Items.ItemType RingGamble = new("Metadata/Items/Rings/FourRingGamble", 9, "Random Ring", 0x2009, 1, 1, 1, 9,
        ["Base"], ClassName: "HiddenItem", Gold: 1000, Unsellable: true);
    static readonly Poe2Items.ItemType SwordGamble = new("Metadata/Items/Weapons/OneHandWeapons/OneHandSwords/FourOneHandSwordGamble", 10, "Random One Handed Sword",
        0x200a, 1, 3, 1, 10, ["Base"], ClassName: "HiddenItem", Gold: 300, Unsellable: true);
    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 15, "Gold", 0x200f, 1, 1, 1, 15, ["Base", "Stack"], MaxStack: 1000000);
    static readonly Poe2Items.ItemType Wisdom = new(Poe2Shops.ScrollOfWisdom, 11, "Scroll of Wisdom", 0x200b, 1, 1, 1, 11, ["Base", "Usable", "Stack"], MaxStack: 40, Gold: 25);
    static readonly Poe2Items.ItemType Life1 = new("Metadata/Items/Flasks/FourFlaskLife1", 12, "Lesser Life Flask", 0x200c, 1, 2, 1, 12, ["Base", "Mods", "Flask", "Charges"],
        Flask: new(1, 50, 0, 30, 60, 10), Gold: 30);
    static readonly Poe2Items.ItemType Life2 = Life1 with { Id = "Metadata/Items/Flasks/FourFlaskLife2", Row = 13, Hash = 0x200d, DropLevel = 4, Gold = 60 };
    static readonly Poe2Items.ItemType Life3 = Life1 with { Id = "Metadata/Items/Flasks/FourFlaskLife3", Row = 14, Hash = 0x200e, DropLevel = 10, Gold = 90 };

    static readonly Dictionary<string, Poe2Items.ItemType> Types = new[]
        { Club, Bow, Wand, Cuirass, Plate, Hybrid, Ring, BodyGamble, RingGamble, SwordGamble, Wisdom, Life1, Life2, Life3 }.ToDictionary(t => t.Id);

    static readonly Poe2ModTable Mods = new([
        new Poe2ModTable.Mod("Prefix1", 1, "p", Poe2ModTable.Prefix, 1, 1, ["p"], [], [("default", 1)], Gold: (10, 0)),
        new Poe2ModTable.Mod("Suffix1", 2, "s", Poe2ModTable.Suffix, 1, 2, ["s"], [], [("default", 1)], Gold: (10, 0)),
    ]);

    [Fact]
    public void Each_camp_vendor_sells_its_own_classes()
    {
        var renly = Poe2Shops.Stock("Metadata/NPC/Four_Act1/RenlyAfterIronCount", Types, 12, new Random(3), Mods);
        var una = Poe2Shops.Stock("Metadata/NPC/Four_Act1/Una", Types, 12, new Random(3), Mods);

        Assert.Equal(["Weapons", "Armour"], renly.Select(t => t.Name));
        Assert.Equal([Club.Id, Bow.Id], renly[0].Offers.Select(o => o.TypeId));          // no wand: Una's
        Assert.Equal([Cuirass.Id, Plate.Id, Hybrid.Id], renly[1].Offers.Select(o => o.TypeId));
        Assert.Equal(["Supplies", "Equipment"], una.Select(t => t.Name));
        // The two highest life flask tiers the level reaches, then the Scroll of Wisdom at its 25 gold.
        Assert.Equal([Life2.Id, Life3.Id, Wisdom.Id], una[0].Offers.Select(o => o.TypeId));
        Assert.Equal(25, una[0].Offers[^1].Gold);
        Assert.Equal([Wand.Id, Ring.Id], una[1].Offers.Select(o => o.TypeId));
        // A rolled line carries its item at the character's level, identified, normal or magic and never rare.
        Assert.All(renly.SelectMany(t => t.Offers).Concat(una[1].Offers), o =>
        {
            Assert.Equal((byte)12, o.Item!.ItemLevel);
            Assert.True(o.Item.Identified);
            Assert.InRange(o.Item.Rarity, ItemRarity.Normal, ItemRarity.Magic);
            Assert.Equal(Math.Max(1, Poe2Shops.ItemValue(o.Item, Types[o.TypeId], Mods)), o.Gold);
        });
    }

    [Fact]
    public void A_vendor_rolls_magic_lines_and_prices_them_above_the_normal()
    {
        var lines = Enumerable.Range(0, 200).SelectMany(seed => Poe2Shops.RollLines(Types, Poe2Shops.RenlyArmour, 3, 12, new Random(seed), Mods)).ToList();
        double magic = lines.Count(o => o.Item!.Rarity == ItemRarity.Magic) / (double)lines.Count;

        Assert.InRange(magic, 0.3, 0.5);   // MagicLinePercent 40
        Assert.All(lines.Where(o => o.Item!.Rarity == ItemRarity.Magic), o => Assert.True(o.Gold >= Types[o.TypeId].Gold));
    }

    [Fact]
    public void The_stock_is_the_same_for_the_same_seed()
    {
        static string Key(IReadOnlyList<Poe2Shops.Tab> tabs) =>
            string.Join("|", tabs.SelectMany(t => t.Offers).Select(o => $"{o.TypeId}:{o.Gold}:{o.Item?.Rarity}:{o.Item?.Mods.Count}"));

        Assert.Equal(Key(Poe2Shops.Stock("Metadata/NPC/Four_Act1/Renly", Types, 12, new Random(7), Mods)),
            Key(Poe2Shops.Stock("Metadata/NPC/Four_Act1/Renly", Types, 12, new Random(7), Mods)));
    }

    [Fact]
    public void Finn_sells_the_gamble_bases_with_something_to_become()
    {
        var finn = Poe2Shops.Stock("Metadata/NPC/Four_Act1/FinnHoodedMentorInjured", Types, 5, new Random(1), Mods);

        // The gamble tabs are the client's GambleTabName strings (ClientStrings rows 8995 Armour, 8997 Jewellery), in
        // their rows' order; a tab with nothing in it is left out (the sword gamble has no released base to become).
        Assert.Equal([("Armour", (uint?)Poe2Shops.GambleTabArmour), ("Jewellery", Poe2Shops.GambleTabJewellery)],
            finn.Select(t => (t.Name, t.ClientString)));
        // Prices are GoldBaseTypePrices'.
        Assert.Equal([(BodyGamble.Id, 350)], finn[0].Offers.Select(o => (o.TypeId, o.Gold)));
        Assert.Equal([(RingGamble.Id, 1000)], finn[1].Offers.Select(o => (o.TypeId, o.Gold)));
        Assert.All(finn.SelectMany(t => t.Offers), o => Assert.False(o.Restock));
        // FourBodyStrGamble becomes FourBodyStr1/2, never the Str/Dex hybrid; Plate (11) needs the level.
        Assert.Equal([Cuirass.Id], Poe2Shops.GambleBases(Types, BodyGamble, 5).Select(t => t.Id));
        Assert.Equal([Cuirass.Id, Plate.Id], Poe2Shops.GambleBases(Types, BodyGamble, 11).Select(t => t.Id));
    }

    // The gamble bases of build 26744644 by their folders, into the five GambleTabName tabs in their rows' order.
    [Fact]
    public void The_gamble_tabs_follow_the_bases_folders()
    {
        static Poe2Shops.Offer Line(string id) => new(id, 1, 100, Restock: false);
        string[] ids =
        [
            "Metadata/Items/Rings/FourRingGamble", "Metadata/Items/Runes/FourRuneGamble", "Metadata/Items/Armours/Shields/FourShieldDexGamble",
            "Metadata/Items/Weapons/TwoHandWeapons/Bows/FourBowGamble", "Metadata/Items/Armours/Boots/FourBootsStrGamble",
            "Metadata/Items/Quivers/FourQuiverGamble", "Metadata/Items/Armours/Focii/FourFocusGamble", "Metadata/Items/Belts/FourBeltGamble",
            "Metadata/Items/Armours/BodyArmours/FourBodyIntGamble", "Metadata/Items/Weapons/OneHandWeapons/Talisman/FourTalismanGamble",
            "Metadata/Items/Amulets/FourAmuletGamble", "Metadata/Items/Armours/Helmets/FourHelmetDexGamble", "Metadata/Items/Armours/Gloves/FourGlovesIntGamble",
        ];

        var tabs = Poe2Shops.GambleTabs([.. ids.Select(Line)]);

        Assert.Equal([(uint?)8994, 8995, 8996, 8997, 8998], tabs.Select(t => t.ClientString));
        Assert.Equal(["Weapons", "Armour", "Off-Hands", "Jewellery", "Augments"], tabs.Select(t => t.Name));
        string Short(Poe2Shops.Offer o) => o.TypeId[(o.TypeId.LastIndexOf('/') + 5)..^"Gamble".Length];
        Assert.Equal(["Bow", "Talisman"], tabs[0].Offers.Select(Short));
        Assert.Equal(["BootsStr", "BodyInt", "HelmetDex", "GlovesInt"], tabs[1].Offers.Select(Short));
        Assert.Equal(["ShieldDex", "Quiver", "Focus"], tabs[2].Offers.Select(Short));
        Assert.Equal(["Ring", "Belt", "Amulet"], tabs[3].Offers.Select(Short));
        Assert.Equal(["Rune"], tabs[4].Offers.Select(Short));
    }

    // Finn's window shows each gamble base as the data defines it (live 2026-12-01: "no stats, no requirements"): a
    // HiddenItem with Base alone carries no Mods (item level, requirement, rarity, mods) and no Armour / Weapon values,
    // so the client's tooltip has its name, art and price and nothing else. The blob is the type, the flags and the
    // Base component with its price (Item.Payload), byte for byte.
    [Fact]
    public void A_gamble_line_is_its_base_alone_with_the_price()
    {
        var offer = Poe2Shops.Stock("Metadata/NPC/Four_Act1/Finn", Types, 5, new Random(1), Mods).SelectMany(t => t.Offers)
            .Single(o => o.TypeId == RingGamble.Id);
        var priced = Poe2Shops.Priced(RingGamble, offer, Gold);

        var amount = new GameServer.Core.Protocol.Login.LoginWriter();
        InstanceProtocol.CompactUInt(amount, 1000);
        var expected = new BlobWriter().U32(RingGamble.Hash).U16(0)
            .U16(RingGamble.VisualIdentity).U8(0).U8(0).U16(0x80).U8(0)   // Base: art, flags (bit 7: a price)
            .U8(0).U32(0).U8(1).U32(Gold.Hash)                             // PoE2's price record, one price: gold
            .ToArray().Concat(amount.ToArray()).ToArray();
        Assert.Equal(expected, priced.Payload());
        Assert.Equal(["Base"], priced.Components);
    }

    [Fact]
    public void A_gamble_gives_a_magic_or_rare_item_of_its_class_at_the_level()
    {
        var items = Enumerable.Range(0, 400).Select(seed => Poe2Shops.Gamble(Types, BodyGamble, 20, new Random(seed), Mods)!).ToList();

        Assert.All(items, i => Assert.Contains(i.TypeHash, new[] { Cuirass.Hash, Plate.Hash }));
        Assert.All(items, i => Assert.Equal((byte)20, i.ItemLevel));
        Assert.DoesNotContain(items, i => i.Rarity == ItemRarity.Normal);
        double rare = items.Count(i => i.Rarity == ItemRarity.Rare) / (double)items.Count;
        Assert.InRange(rare, 0.18, 0.45);   // GambleRare 27 + the unique share, which falls back to rare without a pool
        Assert.Null(Poe2Shops.Gamble(Types, SwordGamble, 20, new Random(1), Mods));
    }

    [Fact]
    public void A_gamble_can_give_a_unique_of_the_base_from_the_pool()
    {
        var pool = new Poe2UniquePool([new Poe2UniqueDrop("Test Unique", Cuirass.Id)],
            (u, level, r) => Poe2Items.Create(Types[u.BaseId]) with { Rarity = ItemRarity.Unique, ItemLevel = (byte)level });
        var items = Enumerable.Range(0, 400).Select(seed => Poe2Shops.Gamble(Types, BodyGamble, 20, new Random(seed), Mods, pool)!).ToList();

        Assert.Contains(items, i => i.Rarity == ItemRarity.Unique);
        Assert.All(items.Where(i => i.Rarity == ItemRarity.Unique), i => Assert.Equal(Cuirass.Hash, i.TypeHash));
    }

    [Fact]
    public void A_level_up_rerolls_a_part_of_the_stock()
    {
        var many = Enumerable.Range(0, 30).Select(i => Gear($"Metadata/Items/Armours/Helmets/FourHelmetStr{i + 1}", 100 + i, "Helmet", 1, 50 + i)).ToList();
        var types = many.ToDictionary(t => t.Id);
        var old = Poe2Shops.Stock("Metadata/NPC/Four_Act1/Renly", types, 5, new Random(1), Mods);
        var oldLines = old.Single().Offers;

        var fresh = Poe2Shops.Refresh(old, "Metadata/NPC/Four_Act1/Renly", types, 6, new Random(2), Mods).Single().Offers;

        int kept = fresh.Count(o => oldLines.Any(l => ReferenceEquals(l, o)));
        Assert.Equal(Poe2Shops.ArmourLines, fresh.Count);
        Assert.InRange(kept, 6, 15);                          // about two thirds stay (RefreshPercent 34)
        Assert.Equal(fresh.Count, fresh.Select(o => o.TypeId).Distinct().Count());   // no base twice
    }

    [Fact]
    public void Disenchanting_gives_the_rarity_s_shard()
    {
        var item = Poe2Items.Create(Club);
        ItemMod Mod(ushort hash) => new(ModSection.Explicit, hash, []);

        Assert.Equal((null, 0), Poe2Shops.Disenchant(item));
        Assert.Equal(("Metadata/Items/Currency/CurrencyUpgradeToMagicShard", 1), Poe2Shops.Disenchant(item with { Rarity = ItemRarity.Magic }));
        Assert.Equal(("Metadata/Items/Currency/CurrencyUpgradeMagicToRareShard", 1),
            Poe2Shops.Disenchant(item with { Rarity = ItemRarity.Rare, Mods = [Mod(1), Mod(2), Mod(3), Mod(4)] }));
        Assert.Equal(("Metadata/Items/Currency/CurrencyUpgradeMagicToRareShard", 2),
            Poe2Shops.Disenchant(item with { Rarity = ItemRarity.Rare, Mods = [Mod(1), Mod(2), Mod(3), Mod(4), Mod(5), Mod(6)] }));
        Assert.Equal(("Metadata/Items/Currency/CurrencyUpgradeRandomlyShard", 1), Poe2Shops.Disenchant(item with { Rarity = ItemRarity.Unique }));
        Assert.Equal((null, 0), Poe2Shops.Disenchant(Poe2Items.Create(Wisdom)));
    }

    // The repository's data/poe2 (the generated tables), found above the test's build output; null without it.
    internal static string? RealData()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "data", "poe2", "item-types.json"))) return Path.Combine(dir.FullName, "data", "poe2");
        return null;
    }

    // With the real tables (data/poe2, when present): every line of every Act 1 vendor can be written to the client.
    [Fact]
    public void Every_line_of_the_real_vendors_serializes()
    {
        if (RealData() is not { } dir) return;
        var types = Poe2Items.Load(Path.Combine(dir, "item-types.json"));
        var mods = Poe2ModTable.Load(Path.Combine(dir, "mods.json"));
        Assert.Equal(["Weapons", "Armour"], Poe2Shops.Stock("Metadata/NPC/Four_Act1/Renly", types, 8, new Random(1), mods).Select(t => t.Name));
        Assert.Contains(Poe2Shops.ScrollOfWisdom, Poe2Shops.Stock("Metadata/NPC/Four_Act1/Una", types, 1, new Random(1), mods)[0].Offers.Select(o => o.TypeId));
        var finnTabs = Poe2Shops.Stock("Metadata/NPC/Four_Act1/Finn", types, 1, new Random(1), mods);
        Assert.All(finnTabs, t => Assert.InRange(t.ClientString ?? 0, Poe2Shops.GambleTabWeapons, Poe2Shops.GambleTabAugments));
        Assert.Equal(finnTabs.Select(t => t.ClientString).Order(), finnTabs.Select(t => t.ClientString));
        var gamble = finnTabs.SelectMany(t => t.Offers).Select(o => o.TypeId).ToList();
        Assert.Contains("Metadata/Items/Rings/FourRingGamble", gamble);
        Assert.DoesNotContain("Metadata/Items/Weapons/OneHandWeapons/Claws/FourClawGamble", gamble);   // unreleased class
        foreach (var npc in new[] { "Metadata/NPC/Four_Act1/Renly", "Metadata/NPC/Four_Act1/Una", "Metadata/NPC/Four_Act1/Finn" })
            foreach (int level in new[] { 1, 8, 16 })
            {
                var tabs = Poe2Shops.Stock(npc, types, level, new Random(level), mods);
                Assert.NotEmpty(tabs);
                foreach (var o in tabs.SelectMany(t => t.Offers))
                {
                    var type = types[o.TypeId];
                    Assert.NotEmpty(Poe2Shops.Create(type, o).Payload());
                    if (type.Id.EndsWith("Gamble", StringComparison.Ordinal))
                        Assert.NotEmpty(Poe2Shops.Gamble(types, type, level, new Random(1), mods)!.Payload());
                }
            }
    }

    // With the real tables: Finn's lines are the HiddenItem gamble bases, Base alone (so their tooltips have no stats,
    // as the data has it), while Renly's and Una's rolled lines are whole items like a drop: Mods (item level and
    // requirement) and their base values (Armour or Weapon), the same items ground loot is made of.
    [Fact]
    public void Real_gamble_lines_are_base_only_and_the_other_vendors_lines_are_whole_items()
    {
        if (RealData() is not { } dir) return;
        var types = Poe2Items.Load(Path.Combine(dir, "item-types.json"));
        var mods = Poe2ModTable.Load(Path.Combine(dir, "mods.json"));

        var gamble = Poe2Shops.Stock("Metadata/NPC/Four_Act1/Finn", types, 10, new Random(1), mods).SelectMany(t => t.Offers).ToList();
        Assert.NotEmpty(gamble);
        Assert.All(gamble, o =>
        {
            Assert.Equal("HiddenItem", types[o.TypeId].ClassName);
            Assert.Equal(["Base"], types[o.TypeId].Components);
        });

        var rolled = new[] { "Metadata/NPC/Four_Act1/Renly", "Metadata/NPC/Four_Act1/Una" }
            .SelectMany(npc => Poe2Shops.Stock(npc, types, 10, new Random(1), mods)).SelectMany(t => t.Offers).Where(o => !o.Restock).ToList();
        Assert.NotEmpty(rolled);
        Assert.All(rolled, o =>
        {
            var type = types[o.TypeId];
            Assert.Contains("Mods", type.Components);
            Assert.Equal((byte)10, o.Item!.ItemLevel);
            Assert.True(o.Item.RequiredLevel >= type.DropLevel);   // a magic line's mods can raise it
        });
        Assert.Contains(rolled, o => types[o.TypeId].Armour is not null);
        Assert.Contains(rolled, o => types[o.TypeId].Weapon is not null);
    }
}
