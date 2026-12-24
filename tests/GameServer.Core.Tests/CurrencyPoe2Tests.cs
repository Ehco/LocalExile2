using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 currency on items (PORTING-POE2.md, wave 39; written without a live test): the mods on the wire, the
/// 0x8f request, the Orbs of Transmutation and Augmentation, and the crafted item saved.</summary>
public class CurrencyPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Weapon1 = 3;

    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, Stance: 2, Wieldable: 2, StartingClasses: [1], Tags: ["default", "wand", "onehand"]);
    static readonly Poe2Items.ItemType Transmute = new(Poe2Currency.OrbOfTransmutation, 3, "Orb of Transmutation",
        0x11223344, 1, 1, 1, 2084, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Augment = new(Poe2Currency.OrbOfAugmentation, 4, "Orb of Augmentation",
        0x11223355, 1, 1, 1, 2085, ["Base", "Usable", "Stack"], 30);
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
    { [Wand.Id] = Wand, [Transmute.Id] = Transmute, [Augment.Id] = Augment, [Wisdom.Id] = Wisdom };

    static Poe2ModTable.Mod Mod(string id, ushort hash, string kind, int level, string family, (string Tag, int Weight)[] weights,
        params (string Id, int Min, int Max)[] stats) =>
        new(id, hash, id, kind, level, 0, [family], [.. stats.Select(s => new Poe2ModTable.ModStat(s.Id, s.Min, s.Max))], weights);

    // The wand's level 1 mods of Mods.datc64 (hashes from the table), plus ones it must never get.
    static readonly Poe2ModTable.Mod SpellDamage = Mod("SpellDamageOnWeapon1", 45478, Poe2ModTable.Prefix, 1, "SpellDamage",
        [("focus", 1), ("wand", 1), ("default", 0)], ("spell_damage_+%", 25, 34));
    static readonly Poe2ModTable.Mod SpellDamage2 = Mod("SpellDamageOnWeapon2", 45479, Poe2ModTable.Prefix, 1, "SpellDamage",
        [("wand", 1), ("default", 0)], ("spell_damage_+%", 35, 44));
    static readonly Poe2ModTable.Mod CastSpeed = Mod("IncreasedCastSpeed1", 1234, Poe2ModTable.Suffix, 1, "CastSpeed",
        [("wand", 1), ("default", 0)], ("base_cast_speed_+%", 9, 12));
    static readonly Poe2ModTable.Mod Strength = Mod("Strength1", 22100, Poe2ModTable.Suffix, 1, "Strength",
        [("ring", 1), ("default", 0)], ("additional_strength", 5, 8));
    static readonly Poe2ModTable.Mod HighLevel = Mod("SpellDamageOnWeapon5", 999, Poe2ModTable.Prefix, 60, "HighSpell",
        [("wand", 1)], ("spell_damage_+%", 80, 90));
    static readonly Poe2ModTable Table = new([SpellDamage, SpellDamage2, CastSpeed, Strength, HighLevel]);

    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem>? items = null, List<IReadOnlyList<SavedItem>>? saved = null,
        Poe2ModTable? mods = null, int seed = 1)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
            weapon: Wand, items: items, onItems: saved is null ? null : saved.Add, mods: mods ?? Table, random: new Random(seed));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] UseOn(uint inventory, uint item, uint targetInventory, uint target) =>
        Convert.FromHexString("008F00" + inventory.ToString("X8") + item.ToString("X8") + targetInventory.ToString("X8") + target.ToString("X8"));

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    static Item Magic(params ItemMod[] mods) => Poe2Items.Create(Wand) with { Rarity = ItemRarity.Magic, Mods = mods };

    [Fact]
    public void The_live_use_on_item_request_is_read()
    {
        var use = InstanceItemsPoe2.ReadUseOn(Convert.FromHexString("008F00000000010000000300000003" + "00000001"));
        Assert.Equal(new InstanceItemsPoe2.UseOn(1, 3, 3, 1), use);
        Assert.Null(InstanceItemsPoe2.ReadUseOn(Convert.FromHexString("008F000000000100000003000000030000")));
    }

    [Fact]
    public void A_normal_poe2_item_is_written_as_before()
    {
        // u32 hash, u16 flags; Base: u16 visual, u8, u8, u16, u8; Mods: item level, requirement, usable 7, u8 flags, two
        // empty nested lists, magic properties (u16 identified, u8); Quality; Sockets (none).
        Assert.Equal("C8E80F12" + "0000" + "438A00000000" + "00" + "0101070000000800" + "00" + "00" + "00",
            Convert.ToHexString((Poe2Items.Create(Wand) with { RequiredLevel = 1 }).Payload()));
    }

    [Fact]
    public void A_magic_poe2_item_carries_its_explicit_mods_with_the_extra_byte()
    {
        var item = Magic(new ItemMod(ModSection.Explicit, SpellDamage.Hash, [30]), new ItemMod(ModSection.Explicit, CastSpeed.Hash, [-70])) with { RequiredLevel = 1 };

        // flags 0x0029: magic (1), identified (8), the explicit list (bit 5); u8 +0x7a; 2 mods: u16 hash, u8 0, compact values.
        Assert.Equal("C8E80F12" + "0000" + "438A00000000" + "00" + "01010700" + "0000" + "2900" + "00"
            + "02" + "A6B1" + "00" + "1E" + "D204" + "00" + "BFBA" + "00" + "00",
            Convert.ToHexString(item.Payload()));
    }

    [Fact]
    public void An_unidentified_poe2_item_sends_no_explicit_list_and_a_trailing_byte()
    {
        var item = Magic(new ItemMod(ModSection.Explicit, SpellDamage.Hash, [30])) with { Identified = false, RequiredLevel = 1 };
        Assert.EndsWith("0101070000000100" + "00" + "00" + "00" + "00", Convert.ToHexString(item.Payload()));
    }

    [Fact]
    public void Transmutation_gives_a_normal_item_one_mod_its_tags_and_level_allow()
    {
        var seen = new HashSet<string>();
        for (int seed = 0; seed < 200; seed++)
        {
            var item = Poe2Currency.Apply(Poe2Currency.OrbOfTransmutation, Poe2Items.Create(Wand), Wand, Table, new Random(seed))!;
            Assert.Equal(ItemRarity.Magic, item.Rarity);
            var mod = Assert.Single(item.Mods);
            Assert.Equal(ModSection.Explicit, mod.Section);
            var row = Table.ByHash(mod.Hash)!;
            Assert.NotEqual(Strength.Id, row.Id);     // ring only: the wand's "default" weight is 0
            Assert.NotEqual(HighLevel.Id, row.Id);    // item level 1
            Assert.InRange(Assert.Single(mod.Values), row.Stats[0].Min, row.Stats[0].Max);
            seen.Add(row.Id);
        }
        Assert.Equal([CastSpeed.Id, SpellDamage.Id, SpellDamage2.Id], seen.Order());
    }

    [Fact]
    public void Transmutation_refuses_a_magic_item_and_an_item_without_mods()
    {
        Assert.Null(Poe2Currency.Apply(Poe2Currency.OrbOfTransmutation, Magic(new ItemMod(ModSection.Explicit, SpellDamage.Hash, [30])), Wand, Table, new Random(1)));
        Assert.Null(Poe2Currency.Apply(Poe2Currency.OrbOfTransmutation, Poe2Items.Create(Transmute), Transmute, Table, new Random(1)));
        Assert.Null(Poe2Currency.Apply(Poe2Currency.OrbOfTransmutation, Poe2Items.Create(Wand) with { Corrupted = true }, Wand, Table, new Random(1)));
        Assert.Null(Poe2Currency.Apply(Poe2Currency.OrbOfTransmutation, Poe2Items.Create(Wand), Wand, Poe2ModTable.Empty, new Random(1)));
    }

    [Fact]
    public void Augmentation_adds_the_missing_kind_and_respects_the_families()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var prefixed = Magic(new ItemMod(ModSection.Explicit, SpellDamage.Hash, [30]));
            var item = Poe2Currency.Apply(Poe2Currency.OrbOfAugmentation, prefixed, Wand, Table, new Random(seed))!;
            Assert.Equal([SpellDamage.Hash, CastSpeed.Hash], item.Mods.Select(m => m.Hash));   // never SpellDamage2: same family
        }
        var suffixed = Magic(new ItemMod(ModSection.Explicit, CastSpeed.Hash, [10]));
        var both = Poe2Currency.Apply(Poe2Currency.OrbOfAugmentation, suffixed, Wand, Table, new Random(3))!;
        Assert.Equal(Poe2ModTable.Prefix, Table.KindOf(both.Mods[1]));

        Assert.Null(Poe2Currency.Apply(Poe2Currency.OrbOfAugmentation, both, Wand, Table, new Random(1)));               // full
        Assert.Null(Poe2Currency.Apply(Poe2Currency.OrbOfAugmentation, Poe2Items.Create(Wand), Wand, Table, new Random(1))); // normal
    }

    [Fact]
    public void The_level_requirement_follows_the_highest_mod()
    {
        var table = new Poe2ModTable([HighLevel]);
        Assert.Equal(48, Poe2Currency.RequiredLevel(1, table, [new ItemMod(ModSection.Explicit, HighLevel.Hash, [85])]));
        Assert.Equal(1, Poe2Currency.RequiredLevel(1, Table, [new ItemMod(ModSection.Explicit, SpellDamage.Hash, [30])]));
    }

    [Fact]
    public void An_orb_on_the_equipped_wand_makes_it_magic_and_spends_one_orb()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld([new SavedItem(Main, 0, 0, Transmute.Hash, 3)], saved);
        uint orb = session.MainInventory.Single().Id, wand = session.Weapon1.Single().Id;

        var reply = session.Handle(UseOn(Main, orb, Weapon1, wand), 0);

        Assert.Equal(["00DE", "00DE"], Ids(reply));
        var crafted = session.Weapon1.Single();
        Assert.NotEqual(wand, crafted.Id);
        Assert.Equal(ItemRarity.Magic, crafted.Item.Rarity);
        Assert.Single(crafted.Item.Mods);
        Assert.Equal(2, session.MainInventory.Single().Item.StackSize);
        // the inventory change carries the item data: the crafted wand with its one mod
        Assert.Contains(Convert.ToHexString(crafted.Item.Payload()), Convert.ToHexString(reply[0]));
        var weapon = Assert.Single(saved[^1], s => s.InventoryId == Weapon1);
        Assert.Equal((byte)ItemRarity.Magic, weapon.Rarity);
        Assert.Equal(crafted.Item.Mods[0].Hash, Assert.Single(weapon.Mods!).Hash);
    }

    [Fact]
    public void The_last_orb_leaves_the_inventory_and_a_refused_use_spends_nothing()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, Transmute.Hash, 1), new SavedItem(Main, 1, 0, Wisdom.Hash, 1)]);
        uint orb = session.MainInventory[0].Id, scroll = session.MainInventory[1].Id, wand = session.Weapon1.Single().Id;

        Assert.Empty(session.Handle(UseOn(Main, scroll, Weapon1, wand), 0));    // a scroll does nothing to an identified wand
        Assert.Empty(session.Handle(UseOn(Main, orb, Main, orb), 0));           // on itself
        Assert.Empty(session.Handle(UseOn(Main, 99, Weapon1, wand), 0));        // no such orb
        Assert.Equal(2, session.MainInventory.Count);

        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(UseOn(Main, orb, Weapon1, session.Weapon1.Single().Id), 0)));
        Assert.Equal(Wisdom.Hash, session.MainInventory.Single().Item.TypeHash);

        Assert.Empty(session.Handle(UseOn(Main, scroll, Weapon1, session.Weapon1.Single().Id), 0));
    }

    [Fact]
    public void A_crafted_item_comes_back_with_its_mods_and_the_wand_takes_the_starting_ones_place()
    {
        var mods = new List<SavedMod> { new(SpellDamage.Hash, [31]) };
        var session = InWorld([new SavedItem(Weapon1, 0, 0, Wand.Hash, 1, Rarity: 1, RequiredLevel: 1, Mods: mods),
            new SavedItem(Main, 0, 0, Wand.Hash, 1, ItemLevel: 12, Rarity: 1, Mods: [new(CastSpeed.Hash, [11])])]);

        var weapon = session.Weapon1.Single().Item;
        Assert.Equal((ItemRarity.Magic, SpellDamage.Hash, 31), (weapon.Rarity, weapon.Mods.Single().Hash, weapon.Mods.Single().Values.Single()));
        var held = session.MainInventory.Single().Item;
        Assert.Equal((12, CastSpeed.Hash), ((int)held.ItemLevel, held.Mods.Single().Hash));
        // the saved wand in the main hand (the save has equipment: no starting weapon), then the inventory's wand
        Assert.Equal(2, Ids(session.EnterWorld()).Count(id => id == "00DE"));
        Assert.Contains(session.SavedItems, s => s.InventoryId == Weapon1 && s.Mods is [{ Values: [31] }]);
    }

    [Fact]
    public void A_saved_mod_the_table_no_longer_knows_leaves_the_item_normal()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, Wand.Hash, 1, Rarity: 1, Mods: [new(0xbeef, [1])]),
            new SavedItem(Main, 2, 0, Wand.Hash, 1, Rarity: 1, Mods: [new(SpellDamage.Hash, [1, 2])])]);   // wrong value count

        Assert.All(session.MainInventory, e => Assert.Equal((ItemRarity.Normal, 0), (e.Item.Rarity, e.Item.Mods.Count)));
    }

    [Theory]
    [InlineData(ItemRarity.Magic)]
    [InlineData(ItemRarity.Rare)]
    public void An_item_that_lost_its_last_mod_to_an_orb_of_annulment_keeps_its_rarity_when_the_player_returns(ItemRarity rarity)
    {
        var annul = new Poe2Items.ItemType(Poe2Crafting.OrbOfAnnulment, 5, "Orb of Annulment", 0x11223366, 1, 1, 1, 2086, ["Base", "Usable", "Stack"], 20);
        List<uint>? name = rarity == ItemRarity.Rare ? [101, 202] : null;
        InstanceSessionPoe2 World(IEnumerable<SavedItem> items)
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), weapon: Wand, items: items,
                itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Wand.Id] = Wand, [annul.Id] = annul }, mods: Table, random: new Random(1));
            session.Handle(AreaGenerated, 0);
            return session;
        }
        var session = World([new SavedItem(Main, 0, 0, annul.Hash, 1),
            new SavedItem(Weapon1, 0, 0, Wand.Hash, 1, Rarity: (byte)rarity, Mods: [new(SpellDamage.Hash, [31])], Name: name)]);
        Assert.NotEmpty(session.Handle(UseOn(Main, session.MainInventory.Single().Id, Weapon1, session.Weapon1.Single().Id), 0));
        var left = session.Weapon1.Single().Item;
        Assert.Equal((rarity, 0), (left.Rarity, left.Mods.Count));

        var back = World(session.SavedItems).Weapon1.Single().Item;
        Assert.Equal((rarity, 0), (back.Rarity, back.Mods.Count));
        Assert.Equal(name ?? [], back.NameWords);
        Assert.Equal(left.Payload(), back.Payload());
    }

    [Fact]
    public void Plain_items_save_as_before()
    {
        var session = InWorld([new SavedItem(Main, 0, 0, Transmute.Hash, 3)]);
        // the equipment is saved too (wave 40): the starting wand in the main hand, plain as before
        Assert.Equal([new SavedItem(Main, 0, 0, Transmute.Hash, 3), new SavedItem(Weapon1, 0, 0, Wand.Hash, 1)], session.SavedItems);
    }

    [Fact]
    public void Increased_spell_damage_on_the_wand_raises_its_chaos_bolt()
    {
        var wand = Wand with { Grants = new(177, "WeaponGrantedChaosboltPlayer", "Chaos Bolt", 750, [[1, 6193, 7957, 5, 9]]) };
        var types = new Dictionary<string, Poe2Items.ItemType>(Types) { [wand.Id] = wand };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch), wand)), itemTypes: types, weapon: wand,
            items: [new SavedItem(Main, 0, 0, Transmute.Hash, 2)], mods: new Poe2ModTable([SpellDamage]), random: new Random(1));
        session.Handle(AreaGenerated, 0);
        Assert.Equal((5, 9), (session.WeaponSpell!.MinimumDamage, session.WeaponSpell.MaximumDamage));

        session.Handle(UseOn(Main, session.MainInventory.Single().Id, Weapon1, session.Weapon1.Single().Id), 0);

        int increase = session.Weapon1.Single().Item.Mods.Single().Values.Single();
        Assert.Equal((5 * (100 + increase) / 100, 9 * (100 + increase) / 100), (session.WeaponSpell!.MinimumDamage, session.WeaponSpell.MaximumDamage));
        Assert.Equal(new AttackPoe2(5, 9, 750, 60, true), Poe2Currency.WithWeaponMods(new AttackPoe2(5, 9, 750, 60, true), Poe2Items.Create(wand), Table));
    }

    [Fact]
    public void Re_equipping_a_crafted_wand_and_swapping_for_a_plain_one_refreshes_chaos_bolt()
    {
        var wand = Wand with { Grants = new(177, "WeaponGrantedChaosboltPlayer", "Chaos Bolt", 750, [[1, 6193, 7957, 5, 9]]) };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch), wand)),
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [wand.Id] = wand }, weapon: wand, mods: Table,
            items: [new SavedItem(Weapon1, 0, 0, wand.Hash, 1, Rarity: 1, Mods: [new(SpellDamage.Hash, [30])]),
                    new SavedItem(Main, 0, 0, wand.Hash, 1)]);
        session.Handle(AreaGenerated, 0);
        var crafted = session.WeaponSpell!;
        Assert.Equal((6, 11), (crafted.MinimumDamage, crafted.MaximumDamage));
        static byte[] Pick(uint inventory, uint item) => Convert.FromHexString($"003900{inventory:X8}{item:X8}00000000FF0000");
        var equip = Convert.FromHexString($"003800{Weapon1:X8}000000000000000000FF0000");

        session.Handle(Pick(Weapon1, session.Weapon1.Single().Id), 1);
        Assert.Null(session.WeaponSpell);
        session.Handle(equip, 2);
        Assert.Equal(crafted, session.WeaponSpell);
        session.Handle(Pick(Main, session.MainInventory.Single().Id), 3);
        session.Handle(equip, 4);
        Assert.Equal((5, 9), (session.WeaponSpell!.MinimumDamage, session.WeaponSpell.MaximumDamage));
    }

    [Fact]
    public void Crafting_a_worn_helmet_immediately_updates_the_shield_pool()
    {
        var helmet = new Poe2Items.ItemType("Metadata/Items/Armours/Helmets/Test", 2400, "Test Circlet", 1234,
            2, 2, 1, 1, ["Base", "Mods", "Armour"], Armour: new(0, 0, 20), ClassName: "Helmet", Tags: ["helmet"]);
        var shield = Mod("Shield", 123, Poe2ModTable.Prefix, 1, "Shield", [("helmet", 1)], ("local_energy_shield", 10, 10));
        uint slot = InstanceInventoriesPoe2.InventoryId(Poe2Equipment.HelmRow);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58),
            itemTypes: new Dictionary<string, Poe2Items.ItemType>(Types) { [helmet.Id] = helmet }, mods: new Poe2ModTable([shield]),
            items: [new SavedItem(slot, 0, 0, helmet.Hash, 1), new SavedItem(Main, 0, 0, Transmute.Hash, 1)]);
        session.Handle(AreaGenerated, 0);
        Assert.Equal(20, session.PlayerEnergyShield);

        var reply = session.Handle(UseOn(Main, session.MainInventory.Single().Id, slot, session.Worn[Poe2Equipment.HelmRow].Single().Id), 1);
        Assert.Equal(30, session.Sheet.MaximumEnergyShield);
        Assert.Equal(30, session.PlayerEnergyShield);
        Assert.Contains("01D3", Ids(reply));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Crafting_the_active_weapon_updates_the_attack_in_either_set(byte set)
    {
        var club = new Poe2Items.ItemType("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/Test", 2040, "Test Club", 1234,
            2, 3, 1, 1, ["Base", "Mods", "Weapon"], Weapon: new(6, 10, 690, 13, 500), ClassName: "One Hand Mace", Tags: ["mace"]);
        var physical = Mod("Damage", 123, Poe2ModTable.Prefix, 1, "Damage", [("mace", 1)], ("local_physical_damage_+%", 50, 50));
        byte row = Poe2Equipment.MainRow(set);
        uint slot = InstanceInventoriesPoe2.InventoryId(row);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58), weaponSet: set,
            itemTypes: new Dictionary<string, Poe2Items.ItemType>(Types) { [club.Id] = club }, mods: new Poe2ModTable([physical]),
            items: [new SavedItem(slot, 0, 0, club.Hash, 1), new SavedItem(Main, 0, 0, Transmute.Hash, 1)]);
        session.Handle(AreaGenerated, 0);
        AttackPoe2 Attack() => AttackPoe2.Of(session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.PunchId))!;
        Assert.Equal((6, 10), (Attack().MinimumDamage, Attack().MaximumDamage));

        var reply = session.Handle(UseOn(Main, session.MainInventory.Single().Id, slot, session.Worn[row].Single().Id), 1);
        Assert.Equal((9, 15), (Attack().MinimumDamage, Attack().MaximumDamage));
        Assert.Contains("01D3", Ids(reply));
    }

    [Fact]
    public void The_mod_table_is_read_from_its_file()
    {
        string path = Path.Combine(Path.GetTempPath(), $"poe2-mods-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            [
             {"id":"SpellDamageOnWeapon1","hash":45478,"name":"Apprentice's","kind":"prefix","level":1,"type":104,"families":["SpellDamage"],"stats":[["spell_damage_+%",25,34]],"spawnWeights":[["focus",1],["wand",1],["default",0]]}
            ]
            """);
        try
        {
            var table = Poe2ModTable.Load(path);
            var mod = table.ByHash(45478)!;
            Assert.Equal(("SpellDamageOnWeapon1", Poe2ModTable.Prefix, 25, 34), (mod.Id, mod.Kind, mod.Stats[0].Min, mod.Stats[0].Max));
            Assert.Equal(1, Poe2ModTable.Weight(mod, ["default", "wand"]));
            Assert.Equal(0, Poe2ModTable.Weight(mod, ["default", "ring"]));
            Assert.Same(Poe2ModTable.Empty, Poe2ModTable.Load(path + ".missing"));
        }
        finally { File.Delete(path); }
    }

    // C→S 0x90 (live 2026-12-24 on 1.0.1: wire 0x9b): a gamepad names the currency by its type.
    [Fact]
    public void A_gamepad_uses_the_first_orb_of_a_type_on_an_item()
    {
        var session = InWorld([new(Main, 0, 0, Transmute.Hash, 2)]);
        uint wand = session.Weapon1.Single().Id;
        byte[] Use(uint type) => Convert.FromHexString("009000" + type.ToString("X8") + Weapon1.ToString("X8") + wand.ToString("X8") + "000000000100010000");

        Assert.Empty(session.Handle(Use(Augment.Hash), 0));   // none in the inventory
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Use(Transmute.Hash), 0)).Take(2));
        Assert.Equal(ItemRarity.Magic, session.Weapon1.Single().Item.Rarity);
        Assert.Equal(1, session.MainInventory.Single().Item.StackSize);
    }
}
