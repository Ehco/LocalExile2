using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The item level through an Orb of Chance (ITEM-03): the unique has the base's, whatever level the unique items'
/// code made it with, in the message, in the save and after a reload; the level requirement stays the unique's own. The
/// orb's refusals and the destroyed item are as before.</summary>
[Collection(nameof(Poe2Uniques))]   // a saved unique comes back through Poe2Uniques.Current
public sealed class CraftingPoe2TestsChance : IDisposable
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Weapon1 = 3, RobeWord = 0x11223344;
    const int RobeLevel = 22;

    static readonly Poe2Items.ItemType Robe = new("Metadata/Items/Armours/BodyArmours/TestRobe", 2200, "Test Robe",
        0x51000001, 2, 3, 15, 45422, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Armour", "Sockets"],
        Armour: new(45, 0, 0), ClassName: "Body Armour", Tags: ["default", "armour", "body_armour"]);
    static readonly Poe2Items.ItemType Plain = Robe with { Id = Robe.Id + "2", Row = 2201, Name = "Plain Robe", Hash = 0x51000002 };
    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, ClassName: "Wand", Stance: 2, Wieldable: 2, StartingClasses: [1], Tags: ["default", "wand", "onehand"]);
    static readonly Poe2Items.ItemType Chance = new(Poe2Crafting.OrbOfChance, 1, "Orb of Chance", 0x70000002, 1, 1, 1, 2000,
        ["Base", "Usable", "Stack"], 20);
    static readonly Poe2Items.ItemType Omen = new("Metadata/Items/Omens/" + Poe2Crafting.OmenChance, 1, "Omen of Chance", 0x70000006,
        1, 1, 1, 2001, ["Base", "Stack", "Usable"], 10);

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types =
        new[] { Robe, Plain, Wand, Chance, Omen }.ToDictionary(t => t.Id);

    static readonly Poe2Uniques.UniqueMod Life = new("UniqueLife", 9001, [new("base_maximum_life", 40, 40)]);
    static readonly Poe2Uniques Uniques = new([
        new("Test Robe of Levels", RobeWord, Robe.Id, 777, "Body Armour", RobeLevel, null, "armour", null, false, [Life]),
        new("Test Wand of Levels", RobeWord + 1, Wand.Id, 778, "Wand", 1, null, "weapon", null, false, [Life])]);

    // Any mod: the crafting code refuses every orb of this group without a mod table.
    static readonly Poe2ModTable Table = new([new("Life1", 301, "Life1", Poe2ModTable.Prefix, 1, 1, ["Life"],
        [new("base_maximum_life", 10, 19)], [("body_armour", 1)])]);

    readonly Poe2Uniques _before = Poe2Uniques.Current;

    public CraftingPoe2TestsChance() => Poe2Uniques.Current = Uniques;

    public void Dispose() => Poe2Uniques.Current = _before;

    // As the Gateway wires it: the unique items' code knows the base, not the item on the grid.
    static Item? Roll(Poe2Items.ItemType type, Random random) => Uniques.ChanceUnique(type, Types, random);

    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem> items, bool uniques = true)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
            weapon: Wand, items: items, mods: Table, random: new Random(1)) { UniqueRoller = uniques ? Roll : null };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static SavedItem Orbs(int count = 2) => new(Main, 0, 0, Chance.Hash, count);

    static SavedItem Base(Poe2Items.ItemType type, byte level) => new(Main, 2, 0, type.Hash, 1, ItemLevel: level, RequiredLevel: type.DropLevel);

    static IReadOnlyList<byte[]> UseOrb(InstanceSessionPoe2 session, uint inventory, uint target) =>
        session.Handle(Convert.FromHexString("008F00" + Main.ToString("X8") + Id(session, Chance).ToString("X8") + inventory.ToString("X8")
            + target.ToString("X8")), 0);

    static uint Id(InstanceSessionPoe2 session, Poe2Items.ItemType type) => session.MainInventory.First(e => e.Item.TypeHash == type.Hash).Id;

    static Item ItemOf(InstanceSessionPoe2 session, Poe2Items.ItemType type) => session.MainInventory.Single(e => e.Item.TypeHash == type.Hash).Item;

    static int OrbsLeft(InstanceSessionPoe2 session) => session.MainInventory.Where(e => e.Item.TypeHash == Chance.Hash).Sum(e => e.Item.StackSize);

    // What the save file holds and gives back.
    static List<SavedItem> Reloaded(InstanceSessionPoe2 session) =>
        JsonSerializer.Deserialize<List<SavedItem>>(JsonSerializer.Serialize(session.SavedItems))!;

    [Theory]
    [InlineData(1)]     // saved without a level
    [InlineData(15)]    // below the unique's own requirement
    [InlineData(82)]
    [InlineData(100)]
    public void The_unique_has_the_bases_item_level_and_its_own_requirement_also_after_a_reload(byte level)
    {
        var session = InWorld([Orbs(), Base(Robe, level)]);
        Assert.Equal((level, Robe.DropLevel), (ItemOf(session, Robe).ItemLevel, ItemOf(session, Robe).RequiredLevel));

        var reply = UseOrb(session, Main, Id(session, Robe));

        var made = ItemOf(session, Robe);
        Assert.Equal((ItemRarity.Unique, level, RobeLevel), (made.Rarity, made.ItemLevel, made.RequiredLevel));
        Assert.Equal([RobeWord], made.NameWords);
        Assert.Equal(1, OrbsLeft(session));
        // The item in the message starts its Mods component with the item level and the level requirement.
        Assert.Contains(reply, m => Convert.ToHexString(m).Contains(Convert.ToHexString(made.Payload()), StringComparison.Ordinal));
        Assert.Contains($"{level:X2}{RobeLevel:X2}{Item.Poe2Usable:X2}", Convert.ToHexString(made.Payload()), StringComparison.Ordinal);

        var again = ItemOf(InWorld(Reloaded(session)), Robe);
        Assert.Equal((ItemRarity.Unique, level, RobeLevel), (again.Rarity, again.ItemLevel, again.RequiredLevel));
        Assert.Equal(Convert.ToHexString(made.Payload()), Convert.ToHexString(again.Payload()));
    }

    [Fact]
    public void Two_levels_of_one_base_differ_in_nothing_but_the_item_level()
    {
        var low = InWorld([Orbs(), Base(Robe, 15)]);
        var high = InWorld([Orbs(), Base(Robe, 82)]);
        UseOrb(low, Main, Id(low, Robe));
        UseOrb(high, Main, Id(high, Robe));
        Assert.NotEqual(Convert.ToHexString(ItemOf(low, Robe).Payload()), Convert.ToHexString(ItemOf(high, Robe).Payload()));
        Assert.Equal(Convert.ToHexString((ItemOf(low, Robe) with { ItemLevel = 82 }).Payload()), Convert.ToHexString(ItemOf(high, Robe).Payload()));
    }

    [Fact]
    public void A_worn_base_keeps_its_item_level_too()
    {
        var session = InWorld([Orbs(), new SavedItem(Weapon1, 0, 0, Wand.Hash, 1, ItemLevel: 47)]);
        Assert.NotEmpty(UseOrb(session, Weapon1, session.Weapon1.Single().Id));
        var made = session.Weapon1.Single().Item;
        Assert.Equal((ItemRarity.Unique, (byte)47), (made.Rarity, made.ItemLevel));
        var again = InWorld(Reloaded(session)).Weapon1.Single().Item;
        Assert.Equal((ItemRarity.Unique, (byte)47), (again.Rarity, again.ItemLevel));
    }

    [Fact]
    public void The_orb_decides_the_item_level_not_the_unique_items_code()
    {
        var item = Poe2Items.Create(Robe) with { ItemLevel = 33 };
        var context = new Poe2Crafting.Context(Table, new Random(1)) { Unique = (type, random) => Uniques.ChanceUnique(type, Types, random, 90) };
        Assert.Equal(33, Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, item, Robe, context)!.Item.ItemLevel);
    }

    [Fact]
    public void A_base_without_a_unique_is_still_destroyed_and_the_omen_keeps_it_as_it_was()
    {
        var destroyed = InWorld([Orbs(), Base(Plain, 82)]);
        Assert.Equal(2, UseOrb(destroyed, Main, Id(destroyed, Plain)).Count);
        Assert.DoesNotContain(destroyed.MainInventory, e => e.Item.TypeHash == Plain.Hash);
        Assert.Equal(1, OrbsLeft(destroyed));

        var kept = InWorld([Orbs(), Base(Plain, 82), new SavedItem(Main, 6, 0, Omen.Hash, 1)]);
        kept.Handle(Convert.FromHexString("007000" + Main.ToString("X8") + Id(kept, Omen).ToString("X8")), 0);
        string before = Convert.ToHexString(ItemOf(kept, Plain).Payload());
        Assert.Equal(3, UseOrb(kept, Main, Id(kept, Plain)).Count);
        Assert.Equal((ItemRarity.Normal, (byte)82, before),
            (ItemOf(kept, Plain).Rarity, ItemOf(kept, Plain).ItemLevel, Convert.ToHexString(ItemOf(kept, Plain).Payload())));
        Assert.DoesNotContain(kept.MainInventory, e => e.Item.TypeHash == Omen.Hash);
    }

    [Fact]
    public void What_the_orb_refused_it_still_refuses()
    {
        var normal = Poe2Items.Create(Robe) with { ItemLevel = 82 };
        var context = new Poe2Crafting.Context(Table, new Random(1)) { Unique = Roll };
        Assert.NotNull(Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, normal, Robe, context));
        Assert.Null(Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, normal with { Rarity = ItemRarity.Magic }, Robe, context));
        Assert.Null(Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, normal with { Corrupted = true }, Robe, context));
        var unique = Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, normal, Robe, context)!.Item;
        Assert.Null(Poe2Crafting.Apply(Poe2Crafting.OrbOfChance, unique, Robe, context));

        var without = InWorld([Orbs(), Base(Robe, 82)], uniques: false);
        Assert.Empty(UseOrb(without, Main, Id(without, Robe)));
        Assert.Equal((ItemRarity.Normal, (byte)82, 2), (ItemOf(without, Robe).Rarity, ItemOf(without, Robe).ItemLevel, OrbsLeft(without)));

        // A worn item the orb would destroy.
        var worn = InWorld([Orbs(), new SavedItem(Weapon1, 0, 0, Wand.Hash, 1, ItemLevel: 82)]);
        worn.UniqueRoller = (_, _) => null;
        Assert.Empty(UseOrb(worn, Weapon1, worn.Weapon1.Single().Id));
        Assert.Equal((ItemRarity.Normal, (byte)82, 2), (worn.Weapon1.Single().Item.Rarity, worn.Weapon1.Single().Item.ItemLevel, OrbsLeft(worn)));
    }
}
