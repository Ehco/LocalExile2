using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Which bases the general pool has (live 2026-12-25: Dusk Rings and Lament Amulets dropped in the campaign).</summary>
public class DropBasesPoe2Tests
{
    static int _row;

    static Poe2Items.ItemType Base(string path, string cls, int level = 1, params string[] tags) =>
        new("Metadata/Items/" + path, ++_row, path, (uint)(0x5000 + _row), 1, 1, level, 1, ["Base", "Mods"], ClassName: cls, Tags: tags);

    [Theory]
    // Fewer or more prefixes and suffixes: the Fragmented Mirror's, the Genesis Tree's and Delirium's.
    [InlineData("Rings/FourRingLake1", "Ring")]
    [InlineData("Amulets/FourAmuletLake4", "Amulet")]
    [InlineData("Amulets/FourAmuletB1a", "Amulet")]
    [InlineData("Amulets/FourAmuletB1c", "Amulet")]
    [InlineData("Amulets/FourAmuletDelirium1", "Amulet")]
    // The other league and boss bases.
    [InlineData("Amulets/FourAmuletB2", "Amulet")]
    [InlineData("Rings/FourRingB6", "Ring")]
    [InlineData("Belts/FourBeltB1", "Belt")]
    [InlineData("Rings/FourRingBreach", "Ring")]
    [InlineData("Amulets/FourAmuletVampire1", "Amulet")]
    [InlineData("Amulets/FourAmulet11", "Amulet")]
    [InlineData("Weapons/OneHandWeapons/OneHandMaces/FourOneHandMaceVerisium9", "One Hand Mace")]
    // Uniques' own bases and event prizes.
    [InlineData("Belts/FourBeltUnique1", "Belt")]
    [InlineData("Rings/FourRingBase", "Ring")]
    [InlineData("Rings/FourRing13b", "Ring")]
    [InlineData("Armours/Helmets/FourHelmetDemigod", "Helmet")]
    // Removed from the game, or never finished.
    [InlineData("Weapons/TwoHandWeapons/Bows/FourBow6Cruel", "Bow")]
    [InlineData("Weapons/TwoHandWeapons/Talismans/Talisman8Cruel", "Talisman")]
    [InlineData("Weapons/TwoHandWeapons/Crossbows/FourCrossbow3Endgame", "Crossbow")]
    [InlineData("Weapons/OneHandWeapons/Sceptres/FourSceptre3", "Sceptre")]
    // Not released, and what the server cannot equip.
    [InlineData("Weapons/OneHandWeapons/Claws/FourClaw1", "Claw")]
    [InlineData("Weapons/OneHandWeapons/OneHandAxes/FourOneHandAxe1", "One Hand Axe")]
    [InlineData("Weapons/Traps/FourTrap1", "TrapTool")]
    [InlineData("Weapons/OneHandWeapons/OneHandSwords/StormBladeOneHand", "One Hand Sword")]
    public void A_base_of_a_special_source_is_not_in_the_general_pool(string path, string cls)
    {
        var special = Base(path, cls);
        var normal = Base("Rings/FourRing1", "Ring");
        var types = new[] { special, normal }.ToDictionary(t => t.Id);

        Assert.Equal([normal], Poe2Drops.GearBases(types, 100));
        Assert.All(Enumerable.Range(0, 50), seed => Assert.Equal(normal.Hash, Poe2Drops.RollGear(types, 100, 0, new Random(seed))!.TypeHash));
        // A vendor's shelf neither.
        Assert.DoesNotContain(Poe2Shops.RollLines(types, new HashSet<string> { cls, "Ring" }, 10, 100, new Random(1), null), o => o.TypeId == special.Id);
    }

    [Theory]
    [InlineData("Rings/FourRing1", "Ring")]
    [InlineData("Amulets/FourAmulet10", "Amulet")]
    [InlineData("Belts/FourBelt3", "Belt")]
    [InlineData("Weapons/TwoHandWeapons/Bows/FourBow6", "Bow")]
    [InlineData("Weapons/TwoHandWeapons/Bows/FourBow6Endgame", "Bow")]
    // These have no weapon or armour values, or another file name, and never dropped before.
    [InlineData("Weapons/OneHandWeapons/Wands/FourWand4", "Wand")]
    [InlineData("Weapons/OneHandWeapons/Wands/FourWand9b", "Wand")]
    [InlineData("Weapons/TwoHandWeapons/Staves/FourStaff2", "Staff")]
    [InlineData("Weapons/OneHandWeapons/Sceptres/FourSceptre6a", "Sceptre")]
    [InlineData("Quivers/FourQuiver1", "Quiver")]
    [InlineData("Weapons/TwoHandWeapons/Talismans/Talisman1", "Talisman")]
    // 1.0 released them.
    [InlineData("Weapons/OneHandWeapons/OneHandSwords/FourOneHandSword1", "One Hand Sword")]
    [InlineData("Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSword1", "Two Hand Sword")]
    [InlineData("Weapons/OneHandWeapons/Daggers/FourDagger1", "Dagger")]
    public void A_normal_base_drops_from_its_level(string path, string cls)
    {
        var type = Base(path, cls, 16);
        var types = new[] { type }.ToDictionary(t => t.Id);

        Assert.Empty(Poe2Drops.GearBases(types, 15));
        Assert.Equal([type], Poe2Drops.GearBases(types, 16));
    }

    [Fact]
    public void An_armour_of_all_three_attributes_is_special()
    {
        Assert.False(Poe2Items.IsGearBase(Base("Armours/BodyArmours/FourBodyStrDexInt2", "Body Armour", 65, "str_dex_int_armour")));
        Assert.True(Poe2Items.IsGearBase(Base("Armours/BodyArmours/FourBodyStrDex2", "Body Armour", 65, "str_dex_armour")));
    }

    [Fact]
    public void A_uniques_flask_and_the_cleansing_charm_do_not_drop()
    {
        var types = new[]
        {
            Base("Flasks/FourFlaskMana1", "ManaFlask"), Base("Flasks/FourFlaskManaUnique1", "ManaFlask"),
            Base("Flasks/FourCharm8", "UtilityFlask"), Base("Flasks/FourCharm13", "UtilityFlask"),
        }.ToDictionary(t => t.Id);

        Assert.Equal(["Metadata/Items/Flasks/FourFlaskMana1"], Poe2Drops.Flasks(types, 100, charm: false).Select(t => t.Id));
        Assert.Equal(["Metadata/Items/Flasks/FourCharm8"], Poe2Drops.Flasks(types, 100, charm: true).Select(t => t.Id));
    }

    [Fact]
    public void A_unique_still_drops_on_a_base_the_pool_leaves_out()
    {
        var pendant = Base("Amulets/FourAmuletUnique1", "Amulet");
        var ring = Base("Rings/FourRing1", "Ring");
        var types = new[] { pendant, ring }.ToDictionary(t => t.Id);
        var pool = new Poe2UniquePool([new Poe2UniqueDrop("Test Unique", pendant.Id)],
            (u, level, r) => Poe2Items.Create(types[u.BaseId]) with { Rarity = ItemRarity.Unique, ItemLevel = (byte)level });

        Assert.Equal(pendant.Hash, Poe2Drops.RollUnique(new Poe2DropTables(types, Uniques: pool), 20, new Random(1))!.TypeHash);
    }

    // With the real tables (data/poe2, when present): no class runs dry between its first base and level 100, and every
    // base of the pool rolls as a rare item the client can read.
    [Fact]
    public void Every_real_class_has_bases_at_every_level_and_they_roll()
    {
        if (VendorsPoe2Tests.RealData() is not { } dir) return;
        var types = Poe2Items.Load(Path.Combine(dir, "item-types.json"));
        var mods = Poe2ModTable.Load(Path.Combine(dir, "mods.json"));
        string[] classes = ["One Hand Mace", "Two Hand Mace", "Warstaff", "Spear", "Bow", "Crossbow", "Wand", "Staff", "Sceptre", "Quiver",
            "Talisman", "Dagger", "One Hand Sword", "Two Hand Sword", "Body Armour", "Helmet", "Gloves", "Boots", "TowerShield", "CrestShield",
            "Targe", "Buckler", "Focus", "Ring", "Amulet", "Belt"];

        Assert.Equal(classes.Order(), Poe2Drops.GearBases(types, 100).Select(t => t.ClassName!).Distinct().Order());
        foreach (string cls in classes)
        {
            var levels = Poe2Drops.GearBases(types, 100).Where(t => t.ClassName == cls).Select(t => t.DropLevel).Order().ToList();
            Assert.InRange(levels[0], 1, 10);
            // A next base within 18 levels: only the wands, staves and sceptres have gaps that wide.
            Assert.All(levels.Zip(levels.Skip(1)), p => Assert.InRange(p.Second - p.First, 0, 18));
        }
        foreach (var type in Poe2Drops.GearBases(types, 100))
        {
            var rare = Poe2Currency.RollDropRarity(Poe2Items.Create(type, 1, new Random(1)) with { ItemLevel = 82, RequiredLevel = type.DropLevel },
                type, mods, new Random(1), 0, ItemRarity.Rare);
            Assert.True(rare.Mods.Count(m => m.Section == ModSection.Explicit) >= 4, type.Id);
            Assert.NotEmpty(rare.Payload());
        }
    }
}
