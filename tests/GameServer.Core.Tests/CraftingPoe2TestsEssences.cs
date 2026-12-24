using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

// The essence rows that are not one ordinary guaranteed modifier: the special effects (refused) and a choice of modifiers.
// All rows here are synthetic; their shapes are those of build 27491293.
public partial class CraftingPoe2Tests
{
    static readonly Poe2Items.ItemType Amulet = new("Metadata/Items/Amulets/FourAmulet1", 2400, "Test Amulet",
        0x66778899, 1, 1, 1, 45600, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality"],
        ClassName: "Amulet", Tags: ["default", "amulet"]);

    static Poe2ModTable.Mod EssenceMod(string id, ushort hash, string kind, string family, string stat, int min, int max) =>
        Mod(id, hash, kind, 72, family, "none", (stat, min, max)) with { SpawnWeights = [("default", 0)], Source = Poe2ModTable.Essence };

    static readonly Poe2ModTable.Mod StrPercent = EssenceMod("TestStrengthPercent", 501, Poe2ModTable.Suffix, "StrengthPercent", "strength_+%", 7, 10);
    static readonly Poe2ModTable.Mod DexPercent = EssenceMod("TestDexterityPercent", 502, Poe2ModTable.Suffix, "DexterityPercent", "dexterity_+%", 7, 10);
    static readonly Poe2ModTable.Mod IntPercent = EssenceMod("TestIntelligencePercent", 503, Poe2ModTable.Suffix, "IntelligencePercent", "intelligence_+%", 7, 10);
    static readonly Poe2ModTable.Mod Notable = EssenceMod("TestGrantedPassive", 504, Poe2ModTable.Prefix, "GrantedPassive", "granted_passive_hash", 0, 0);
    static readonly Poe2ModTable.Mod MarkPrefix = EssenceMod("TestMarkPrefix", 505, Poe2ModTable.Prefix, "Mark", "mark", 1, 1);
    static readonly Poe2ModTable.Mod MarkSuffix = EssenceMod("TestMarkSuffix", 506, Poe2ModTable.Suffix, "Mark", "mark", 1, 1);
    static readonly Poe2ModTable.Mod AmuletMana = Mod("AmuletMana", 507, Poe2ModTable.Prefix, 1, "Mana", "amulet", ("base_maximum_mana", 10, 20));
    static readonly Poe2ModTable.Mod AmuletCast = Mod("AmuletCast", 508, Poe2ModTable.Suffix, 1, "CastSpeed", "amulet", ("base_cast_speed_+%", 9, 12));
    static readonly Poe2ModTable EssenceTable = new([Life, Armour, StrRes, StrPercent, DexPercent, IntPercent, Notable, MarkPrefix, MarkSuffix, AmuletMana, AmuletCast]);

    static readonly Poe2Items.ItemType NotableType = Orb("TestEssenceNotable", 0x70000011), NotableWithModType = Orb("TestEssenceNotableWithMod", 0x70000012),
        MarkType = Orb("TestEssenceMark", 0x70000013), InfiniteType = Orb("TestEssenceInfinite", 0x70000014), DefenceType = Orb("TestEssenceDefence", 0x70000015);

    static readonly Poe2CraftingData EssenceData = new(new Dictionary<string, int>(),
        [
            new(NotableType.Id, false, true, [new(["Body Armour"], null, [], "Allocates a random Notable Passive Skill")]),
            new(NotableWithModType.Id, false, true, [new(["Body Armour"], Notable.Id, [], "Allocates a random Notable Passive Skill")]),
            new(MarkType.Id, false, true, [new(["Body Armour", "Amulet"], null, [MarkPrefix.Id, MarkSuffix.Id], "Mark of the Abyssal Lord")]),
            new(InfiniteType.Id, true, true, [new(["Amulet"], null, [StrPercent.Id, DexPercent.Id, IntPercent.Id], "")]),
            new(DefenceType.Id, false, false, [new(["Body Armour"], null, [AmuletMana.Id, Armour.Id], "")]),
        ], []);

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> EssenceTypes =
        new[] { Cuirass, Amulet, NotableType, NotableWithModType, MarkType, InfiniteType, DefenceType }.ToDictionary(t => t.Id);

    static Item RareCuirass() => Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Rare, Mods = [Ex(Armour), Ex(StrRes)] };
    static Item RareAmulet() => Poe2Items.Create(Amulet) with { Rarity = ItemRarity.Rare, Mods = [Ex(AmuletMana), Ex(AmuletCast)] };

    static Poe2Crafting.Outcome? UseEssence(Poe2Items.ItemType essence, Item item, Poe2Items.ItemType type, int seed = 1, params string[] omens) =>
        Poe2Crafting.Apply(essence.Id, item, type, new(EssenceTable, new Random(seed)) { Data = EssenceData, Omens = omens, TypeOf = id => EssenceTypes.GetValueOrDefault(id) });

    public static TheoryData<string> SpecialEssences => [NotableType.Id, NotableWithModType.Id, MarkType.Id];

    [Theory]
    [MemberData(nameof(SpecialEssences))]
    public void A_special_essence_is_refused_whether_or_not_its_row_names_a_mod(string id)
    {
        for (int seed = 0; seed < 10; seed++)
        {
            Assert.Null(UseEssence(EssenceTypes[id], RareCuirass(), Cuirass, seed));
            Assert.Null(UseEssence(EssenceTypes[id], RareCuirass() with { Rarity = ItemRarity.Magic }, Cuirass, seed));
        }
    }

    [Theory]
    [MemberData(nameof(SpecialEssences))]
    public void A_refused_special_essence_keeps_the_currency_and_the_item(string id)
    {
        var (session, saved) = EssenceWorld(EssenceTypes[id], RareCuirass());
        uint target = IdOf(session, Cuirass);
        Assert.Empty(session.Handle(UseOn(Main, IdOf(session, EssenceTypes[id]), Main, target), 0));
        Assert.Equal(2, session.MainInventory.Single(e => e.Item.TypeHash == EssenceTypes[id].Hash).Item.StackSize);
        var item = session.MainInventory.Single(e => e.Id == target).Item;
        Assert.Equal((ItemRarity.Rare, Armour.Hash, StrRes.Hash), (item.Rarity, Explicits(item)[0].Hash, Explicits(item)[1].Hash));
        Assert.Empty(saved);
    }

    [Fact]
    public void An_essence_with_a_choice_of_mods_gives_an_amulet_any_one_of_them()
    {
        var given = new HashSet<uint>();
        for (int seed = 0; seed < 60; seed++)
        {
            var mods = Explicits(UseEssence(InfiniteType, RareAmulet(), Amulet, seed)!.Item);
            Assert.Equal(2, mods.Count);                                                   // one went, one came
            var added = Assert.Single(mods, m => m.Hash is 501 or 502 or 503);
            Assert.InRange(added.Values[0], 7, 10);
            given.Add(added.Hash);
        }
        Assert.Equal([501u, 502u, 503u], given.Order());
        Assert.Null(UseEssence(InfiniteType, RareCuirass(), Cuirass));                         // only amulets
        Assert.Null(UseEssence(InfiniteType, RareAmulet() with { Rarity = ItemRarity.Magic }, Amulet));
    }

    [Fact]
    public void A_choice_leaves_out_the_mods_that_cannot_join_the_item()
    {
        // Only the prefix may go, so the strength suffix stays and a second one of its family cannot join.
        var item = RareAmulet() with { Mods = [Ex(AmuletMana), Ex(StrPercent)] };
        for (int seed = 0; seed < 40; seed++)
        {
            var mods = Explicits(UseEssence(InfiniteType, item, Amulet, seed, Poe2Crafting.OmenSinistralCrystallisation)!.Item);
            Assert.Equal(StrPercent.Hash, mods[0].Hash);
            Assert.Contains((uint)mods[1].Hash, new uint[] { 502, 503 });
        }
    }

    [Fact]
    public void A_choice_with_one_mod_the_base_spawns_gives_that_one()
    {
        var magic = Poe2Items.Create(Cuirass) with { Rarity = ItemRarity.Magic, Mods = [Ex(StrRes)] };
        for (int seed = 0; seed < 20; seed++)
            Assert.Equal([StrRes.Hash, Armour.Hash], Explicits(UseEssence(DefenceType, magic, Cuirass, seed)!.Item).Select(m => m.Hash));
    }

    [Fact]
    public void A_used_essence_takes_one_from_the_stack_and_changes_the_amulet()
    {
        var (session, saved) = EssenceWorld(InfiniteType, RareAmulet());
        uint target = IdOf(session, Amulet);
        Assert.NotEmpty(session.Handle(UseOn(Main, IdOf(session, InfiniteType), Main, target), 0));
        Assert.Equal(1, session.MainInventory.Single(e => e.Item.TypeHash == InfiniteType.Hash).Item.StackSize);
        Assert.Single(Explicits(session.MainInventory.Single(e => e.Item.TypeHash == Amulet.Hash).Item), m => m.Hash is 501 or 502 or 503);
        Assert.NotEmpty(saved);
    }

    // Two of an essence and an item to use it on.
    static (InstanceSessionPoe2 Session, List<IReadOnlyList<SavedItem>> Saved) EssenceWorld(Poe2Items.ItemType essence, Item item)
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: EssenceTypes,
            items: [new SavedItem(Main, 0, 0, essence.Hash, 2), new SavedItem(Main, 2, 0, item.TypeHash, 1, Rarity: (byte)item.Rarity,
                Mods: [.. Explicits(item).Select(m => new SavedMod(m.Hash, m.Values))])], onItems: saved.Add, mods: EssenceTable, random: new Random(1))
        { CraftingData = EssenceData };
        session.Handle(AreaGenerated, 0);
        saved.Clear();
        return (session, saved);
    }
}
