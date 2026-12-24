using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>One rune on the same three hosts, with crafting data that allows it on uniques, data that refuses it, and no
/// crafting data. The item types carry the rune's effects but not whether a unique may take it.</summary>
[Collection(nameof(Poe2Uniques))]
public sealed class JewelSocketsPoe2TestsAugments : IDisposable
{
    const uint Main = 1, Hand = 3, UniqueWord = 4242;
    static readonly Poe2Items.ItemType Sword = new("Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSword1", 2000, "Test Sword",
        1012345, 2, 4, 1, 4959, ["Base", "LocalStats", "Mods", "Wieldable", "Weapon", "Quality", "Sockets"], ItemClass: 15, Stance: 6,
        Weapon: new(64, 119, 800, 16, 700), Attack: new(280, 240), Wieldable: 8, ClassName: "Two Hand Sword", Tags: ["twohand", "sword"], RuneSockets: 2);
    static readonly Poe2Items.ItemType Bejewelled = Sword with { Id = Sword.Id + "Bejewelled", Hash = 1012346,
        Implicits = [new("SwordImplicitBejewelledDummyStat1", 28411, [new("dummy_display_stat_bejewelled_base", 1, 1)])] };
    static readonly Poe2Items.ItemType Rune = new("Metadata/Items/SoulCores/RuneFire", 3000, "Desert Rune", 123456, 1, 1, 1, 101,
        ["Base", "Stack", "SoulCore"], 10, Socketable: new(15, "Rune", true, [new("Martial Weapon", [],
            [new("local_minimum_added_fire_damage", 7), new("local_maximum_added_fire_damage", 11)])]));
    static readonly Dictionary<string, Poe2Items.ItemType> Types = new() { [Sword.Id] = Sword, [Bejewelled.Id] = Bejewelled, [Rune.Id] = Rune };
    static readonly Poe2ModTable Mods = new([new("Life", 101, "Life", Poe2ModTable.Prefix, 1, 1, ["Life"], [new("base_maximum_life", 10, 20)], [("default", 1)])]);
    static readonly Poe2Uniques Uniques = new([new("Test Unique", UniqueWord, Sword.Id, 777, null, 20, null, null, null, false,
        [new("UniqueDamage", 900, [new("local_physical_damage_+%", 10, 100)])])]);

    readonly Poe2Uniques _previous = Poe2Uniques.Current;
    public JewelSocketsPoe2TestsAugments() => Poe2Uniques.Current = Uniques;
    public void Dispose() => Poe2Uniques.Current = _previous;

    public enum Crafting { Allows, Refuses, OtherRunesOnly, Missing }

    static Poe2CraftingData Data(Crafting crafting) => crafting == Crafting.Missing ? Poe2CraftingData.Empty
        : new(new Dictionary<string, int>(), [], [new(crafting == Crafting.OtherRunesOnly ? "Metadata/Items/SoulCores/RuneCold" : Rune.Id, "Rune", 1,
            crafting != Crafting.Refuses, true, [new("Martial Weapon", [], [("local_minimum_added_fire_damage", 7), ("local_maximum_added_fire_damage", 11)])])]);

    static InstanceSessionPoe2 Load(IEnumerable<SavedItem> items, Crafting crafting, List<IReadOnlyList<SavedItem>>? saves = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48), itemTypes: Types, mods: Mods,
            items: JsonSerializer.Deserialize<SavedItem[]>(JsonSerializer.Serialize(items)), onItems: saves is null ? null : saves.Add)
            { CraftingData = Data(crafting) };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }

    static readonly SavedItem Unique = new(Hand, 0, 0, Sword.Hash, 1, ItemLevel: 40, Rarity: 3, RequiredLevel: 20, Mods: [new(900, [50])],
        Name: [UniqueWord], Craft: new(Sockets: [0, 0]));
    static readonly SavedItem Rare = Unique with { Rarity = 2, Mods = [new(101, [16])], Name = [9, 12] };
    static readonly SavedItem Jewelled = new(Hand, 0, 0, Bejewelled.Hash, 1, ItemLevel: 40, Craft: new(Sockets: [0, 0]));

    static IReadOnlyList<byte[]> UseRune(InstanceSessionPoe2 session) => session.Handle(Convert.FromHexString(
        $"008F00{Main:X8}{session.MainInventory.Single().Id:X8}{Hand:X8}{session.Weapon1.Single().Id:X8}"), 0);

    static Poe2ItemProperties.WeaponStats Weapon(InstanceSessionPoe2 session) => Poe2ItemProperties.Weapon(session.Weapon1.Single().Item, Sword,
        Mods, Uniques, Types.Values.ToDictionary(t => t.Hash))!;

    [Theory]
    [InlineData("unique", Crafting.Allows, true)]
    [InlineData("unique", Crafting.Refuses, false)]
    [InlineData("unique", Crafting.OtherRunesOnly, false)]
    [InlineData("unique", Crafting.Missing, false)]
    [InlineData("rare", Crafting.Allows, true)]
    [InlineData("rare", Crafting.Refuses, true)]
    [InlineData("rare", Crafting.OtherRunesOnly, true)]
    [InlineData("rare", Crafting.Missing, true)]
    [InlineData("bejewelled", Crafting.Allows, false)]
    [InlineData("bejewelled", Crafting.Missing, false)]
    public void A_rune_needs_the_crafting_datas_permission_only_on_a_unique(string host, Crafting crafting, bool taken)
    {
        var saved = host switch { "unique" => Unique, "rare" => Rare, _ => Jewelled };
        var saves = new List<IReadOnlyList<SavedItem>>();
        var session = Load([saved, new(Main, 0, 0, Rune.Hash, 2)], crafting, saves);
        var before = session.Weapon1.Single();
        saves.Clear();

        var reply = UseRune(session);

        Assert.Equal(taken, reply.Count > 0);
        Assert.Equal(taken ? 1 : 0, saves.Count);
        Assert.Equal(taken ? 1 : 2, session.MainInventory.Single().Item.StackSize);
        if (!taken) Assert.Same(before, session.Weapon1.Single());

        // What the next entry has, with whichever data it loads.
        foreach (var next in Enum.GetValues<Crafting>())
        {
            var again = Load(session.SavedItems, next);
            var item = again.Weapon1.Single().Item;
            Assert.Equal(taken ? [Rune.Hash, 0u] : [0u, 0u], item.Sockets.Select(s => s.Gem?.TypeHash ?? 0));
            Assert.Equal(before.Item.Mods.Select(m => (m.Hash, m.Values[0])), item.Mods.Select(m => (m.Hash, m.Values[0])));
            Assert.Equal((before.Item.Rarity, before.Item.VisualIdentity, before.Item.ItemLevel, before.Item.RequiredLevel),
                (item.Rarity, item.VisualIdentity, item.ItemLevel, item.RequiredLevel));
            Assert.Equal(before.Item.NameWords, item.NameWords);
            Assert.Equal(taken ? 1 : 2, again.MainInventory.Single().Item.StackSize);
            if (host != "bejewelled") Assert.Equal(taken ? (7, 11) : (0, 0), (Weapon(again).FireMinimum, Weapon(again).FireMaximum));
        }
    }

    [Fact]
    public void A_unique_takes_one_rune_per_use_until_its_sockets_are_full()
    {
        var session = Load([Unique, new(Main, 0, 0, Rune.Hash, 3)], Crafting.Allows);
        int physical = Weapon(session).PhysicalMaximum;
        Assert.NotEmpty(UseRune(session));
        Assert.NotEmpty(UseRune(session));
        Assert.Empty(UseRune(session));
        Assert.Equal(1, session.MainInventory.Single().Item.StackSize);
        Assert.Equal((14, 22, physical), (Weapon(session).FireMinimum, Weapon(session).FireMaximum, Weapon(session).PhysicalMaximum));
    }
}
