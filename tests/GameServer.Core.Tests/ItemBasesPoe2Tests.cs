using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 item bases' properties (weapon damage, defences, block, Spirit, requirements, sockets, flasks and charms,
/// runes), the new item classes' data, and unique items (PORTING-POE2.md, wave 70; written without a live test).</summary>
[Collection(nameof(Poe2Uniques))]   // sets Poe2Uniques.Current, as SubStashesPoe2Tests does
public class ItemBasesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    static Poe2Items.ImplicitMod Implicit(string id, ushort hash, params (string Id, int Min, int Max)[] stats) =>
        new(id, hash, [.. stats.Select(s => new Poe2Items.ModRange(s.Id, s.Min, s.Max))]);

    static readonly Poe2Items.ItemType Club = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1", 2161,
        "Wooden Club", 0x11111111, 2, 3, 1, 100, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 4, ClassName: "One Hand Mace", Weapon: new(10, 20, 1000, 11, 500), Tags: ["default", "mace", "onehand"],
        Requirements: new(20, 0, 0));
    static readonly Poe2Items.ItemType Cuirass = new("Metadata/Items/Armours/BodyArmours/FourBodyStr1", 2259, "Rusted Cuirass",
        0x22222222, 2, 3, 1, 101, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Armour", "Sockets"],
        ItemClass: 24, ClassName: "Body Armour", Armour: new(100, 0, 20), Tags: ["default", "body_armour"]);
    static readonly Poe2Items.ItemType Buckler = new("Metadata/Items/Armours/Shields/FourShieldDex1", 2527, "Leather Buckler",
        0x33333333, 2, 2, 1, 102, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Armour", "Sockets", "Wieldable", "Shield"],
        ItemClass: 94, ClassName: "Buckler", Armour: new(0, 10, 0), Block: 20);
    static readonly Poe2Items.ItemType Sceptre = new("Metadata/Items/Weapons/OneHandWeapons/Sceptres/FourSceptre1", 2217,
        "Rattling Sceptre", 0x44444444, 2, 3, 1, 103, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Spirit", "Wieldable", "Sockets"],
        ItemClass: 32, ClassName: "Sceptre", Stance: 13, Wieldable: 13, Spirit: 100);
    static readonly Poe2Items.ItemType Belt = new("Metadata/Items/Belts/FourBelt1", 2600, "Rawhide Belt", 0x55555555, 2, 1, 1, 104,
        ["Base", "LocalStats", "Mods", "Belt", "Sockets"], ItemClass: 26, ClassName: "Belt",
        Implicits: [Implicit("BeltImplicitFlaskLifeRecovery1", 4000, ("flask_life_to_recover_+%", 20, 30))]);
    static readonly Poe2Items.ItemType Rune = new("Metadata/Items/SoulCores/RuneFireLesser", 634, "Lesser Desert Rune", 0x66666666,
        1, 1, 5, 105, ["Base", "Stack", "SoulCore"], MaxStack: 10, ItemClass: 99, ClassName: "SoulCore",
        Socketable: new(0, "Rune", true, [
            new("Martial Weapon", [], [new("local_minimum_added_fire_damage", 4), new("local_maximum_added_fire_damage", 6)]),
            new("Wand or Staff", [8, 14], [new("non_skill_base_all_damage_%_to_gain_as_fire", 6)]),
            new("Armour", [], [new("base_fire_damage_resistance_%", 10)]),
        ]));
    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, ClassName: "Wand", Stance: 2, Wieldable: 2, StartingClasses: [1], Tags: ["default", "wand", "onehand"]);
    static readonly Poe2Items.ItemType Charm = new("Metadata/Items/Flasks/FourCharm1", 2641, "Thawing Charm", 0x77777777, 1, 1, 12, 106,
        ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], ItemClass: 33, ClassName: "UtilityFlask",
        Flask: new(Poe2Items.CharmFlaskType, 0, 0, 30, 40, 40, [new("utility_charm_freeze_immunity", [])]));
    static readonly Poe2Items.ItemType LifeFlask = new("Metadata/Items/Flasks/FourFlaskLife1", 2623, "Lesser Life Flask", 0x88888888,
        1, 2, 1, 107, ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], Flask: new(1, 50, 0, 30, 60, 10));

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types =
        new[] { Club, Cuirass, Buckler, Sceptre, Belt, Rune, Wand, Charm, LifeFlask }.ToDictionary(t => t.Id);

    static Poe2ModTable.Mod Mod(string id, ushort hash, string kind, params (string Stat, int Min, int Max)[] stats) =>
        new(id, hash, id, kind, 1, 0, [id], [.. stats.Select(s => new Poe2ModTable.ModStat(s.Stat, s.Min, s.Max))], [("default", 1)]);

    static readonly Poe2ModTable Mods = new([
        Mod("LocalPhys", 500, Poe2ModTable.Prefix, ("local_physical_damage_+%", 50, 50)),
        Mod("LocalFlat", 501, Poe2ModTable.Prefix, ("local_minimum_added_physical_damage", 2, 2), ("local_maximum_added_physical_damage", 4, 4)),
        Mod("LocalSpeed", 502, Poe2ModTable.Suffix, ("local_attack_speed_+%", 10, 10)),
        Mod("LocalArmour", 503, Poe2ModTable.Prefix, ("local_physical_damage_reduction_rating_+%", 10, 10)),
        Mod("LocalBlock", 504, Poe2ModTable.Suffix, ("local_block_chance_+%", 50, 50)),
        Mod("LowerReqs", 505, Poe2ModTable.Suffix, ("local_attribute_requirements_+%", -50, -50)),
        Mod("LocalFire", 506, Poe2ModTable.Prefix, ("local_minimum_added_fire_damage", 3, 3), ("local_maximum_added_fire_damage", 7, 7)),
        Mod("LocalCrit", 507, Poe2ModTable.Suffix, ("local_critical_strike_chance", 150, 150)),
    ]);

    static ItemMod Explicit(ushort hash, params int[] values) => new(ModSection.Explicit, hash, values);

    [Fact]
    public void A_weapon_takes_its_local_mods_and_quality()
    {
        var club = Poe2Items.Create(Club) with { Quality = 20, Mods = [Explicit(500, 50), Explicit(501, 2, 4), Explicit(502, 10), Explicit(506, 3, 7), Explicit(507, 150)] };
        var w = Poe2ItemProperties.Weapon(club, Club, Mods)!;
        // (10 + 2) × (100 + 50 + 20) / 100 = 20, (20 + 4) × 1.7 = 40; the attack time 1000 / 1.1.
        Assert.Equal((20, 40), (w.PhysicalMinimum, w.PhysicalMaximum));
        Assert.Equal((3, 7), (w.FireMinimum, w.FireMaximum));
        Assert.Equal((23, 47), (w.TotalMinimum, w.TotalMaximum));
        Assert.Equal(909, w.AttackMs);
        Assert.Equal(650, w.Critical);
        Assert.Null(Poe2ItemProperties.Weapon(Poe2Items.Create(Wand), Wand, Mods));
    }

    [Fact]
    public void Armour_quality_adds_to_the_local_increases()
    {
        var cuirass = Poe2Items.Create(Cuirass) with { Quality = 20, Mods = [Explicit(503, 10)] };
        // Armour 100 × (100 + 10 + 20) / 100; energy shield 20 × 1.2 (quality only).
        Assert.Equal((130, 0, 24), Poe2ItemProperties.Defences(cuirass, Cuirass, Mods));
        Assert.Equal((100, 0, 20), Poe2ItemProperties.Defences(Poe2Items.Create(Cuirass), Cuirass));
    }

    [Fact]
    public void Block_spirit_requirements_and_sockets_follow_the_base()
    {
        Assert.Equal(30, Poe2ItemProperties.Block(Poe2Items.Create(Buckler) with { Mods = [Explicit(504, 50)] }, Buckler, Mods));
        Assert.Equal(0, Poe2ItemProperties.Block(Poe2Items.Create(Club), Club));
        Assert.Equal(100, Poe2ItemProperties.Spirit(Poe2Items.Create(Sceptre) with { Quality = 20 }, Sceptre));
        Assert.Equal(new Poe2Items.AttributeValues(20, 0, 0), Poe2ItemProperties.Requirements(Poe2Items.Create(Club), Club));
        Assert.Equal(new Poe2Items.AttributeValues(10, 0, 0),
            Poe2ItemProperties.Requirements(Poe2Items.Create(Club) with { Mods = [Explicit(505, -50)] }, Club, Mods));
        Assert.False(Poe2ItemProperties.MeetsRequirements(Poe2Items.Create(Club), Club, 1, 15, 10, 10));
        Assert.True(Poe2ItemProperties.MeetsRequirements(Poe2Items.Create(Club), Club, 1, 20, 10, 10));
        Assert.Equal(2, Poe2ItemProperties.MaxRuneSockets(Cuirass));
        Assert.Equal(1, Poe2ItemProperties.MaxRuneSockets(Club));
        Assert.Equal(1, Poe2ItemProperties.MaxRuneSockets(Buckler));
        Assert.Equal(0, Poe2ItemProperties.MaxRuneSockets(Belt));
    }

    [Fact]
    public void A_rune_gives_the_stats_of_the_item_it_is_socketed_in()
    {
        Assert.Equal(["local_minimum_added_fire_damage", "local_maximum_added_fire_damage"], Poe2ItemProperties.SocketedStats(Rune, Club).Select(s => s.Id));
        Assert.Equal(["non_skill_base_all_damage_%_to_gain_as_fire"], Poe2ItemProperties.SocketedStats(Rune, Wand).Select(s => s.Id));
        Assert.Equal(["base_fire_damage_resistance_%"], Poe2ItemProperties.SocketedStats(Rune, Cuirass).Select(s => s.Id));
        Assert.Empty(Poe2ItemProperties.SocketedStats(Rune, Belt));
    }

    [Fact]
    public void Flask_quality_raises_recovery_and_charm_quality_its_duration()
    {
        var flask = Poe2ItemProperties.Flask(Poe2Items.Create(LifeFlask) with { Quality = 20 }, LifeFlask)!;
        Assert.Equal((60, 10, 60, 30), (flask.MaxCharges, flask.PerUse, flask.Life, flask.RecoveryTenths));
        var charm = Poe2ItemProperties.Flask(Poe2Items.Create(Charm) with { Quality = 20 }, Charm)!;
        Assert.Equal((40, 40, 36), (charm.MaxCharges, charm.PerUse, charm.CharmTenths));
    }

    [Fact]
    public void Sceptres_belts_and_runes_can_be_sent()
    {
        // Spirit, Belt and SoulCore read nothing (wave 70): the item data is the base's and the Mods component's alone.
        foreach (var type in new[] { Sceptre, Belt, Rune })
            Assert.True(Item.CanSerialize(type.Components), type.Name);
        var rune = Poe2Items.Create(Rune, 3);
        // HASH32, flags, Base (u16 visual, u8, u8, u16 flags, u8), Stack u16 3.
        Assert.Equal("66666666" + "0000" + "6900" + "00" + "00" + "0000" + "00" + "0300", Convert.ToHexString(rune.Payload()));
        Assert.NotEmpty(Poe2Items.Create(Sceptre).Payload());
        Assert.NotEmpty(Poe2Items.Create(Belt, 1, new Random(1)).Payload());
    }

    [Fact]
    public void Item_types_load_the_new_fields()
    {
        string dir = Path.Combine(Path.GetTempPath(), "poe2-bases-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "item-types.json"), """
                [
                 {"id":"Metadata/Items/Weapons/OneHandWeapons/Sceptres/FourSceptre6a","row":2222,"name":"Shrine Sceptre","hash":720673348,"width":2,"height":3,"dropLevel":26,"visualIdentity":2818,"components":["Base","LocalStats","Mods","AttributeRequirements","Quality","Spirit","Wieldable","Sockets"],"maxStack":1,"itemClass":32,"className":"Sceptre","stance":13,"wieldable":13,"spirit":100,"requirements":{"strength":17,"dexterity":0,"intelligence":38}},
                 {"id":"Metadata/Items/Armours/Shields/FourShieldDex1","row":2527,"name":"Leather Buckler","hash":2311675550,"width":2,"height":2,"dropLevel":1,"visualIdentity":51711,"components":["Base"],"block":20,"armour":{"armour":0,"evasion":10,"energyShield":0}},
                 {"id":"Metadata/Items/SoulCores/RuneFireLesser","row":634,"name":"Lesser Desert Rune","hash":3959873847,"width":1,"height":1,"dropLevel":5,"visualIdentity":55254,"components":["Base","Stack","SoulCore"],"maxStack":10,"socketable":{"level":0,"type":"Rune","jewellery":true,"effects":[{"category":"Armour","itemClasses":[],"stats":[{"id":"base_fire_damage_resistance_%","value":10}]}]}},
                 {"id":"Metadata/Items/Flasks/FourCharm1","row":2641,"name":"Thawing Charm","hash":2506860582,"width":1,"height":1,"dropLevel":12,"visualIdentity":54965,"components":["Base"],"flask":{"type":3,"lifePerUse":0,"manaPerUse":0,"recoveryTenths":30,"buffs":[{"id":"utility_charm_freeze_immunity","values":[]}],"maxCharges":40,"perCharge":40}},
                 {"id":"Metadata/Items/Weapons/TwoHandWeapons/Crossbows/FourCrossbow1","row":2204,"name":"Makeshift Crossbow","hash":1309382473,"width":2,"height":4,"dropLevel":1,"visualIdentity":52598,"components":["Base"],"weapon":{"minimumDamage":7,"maximumDamage":12,"attackMs":625,"range":120,"critical":500,"reloadMs":800}},
                 {"id":"Metadata/Items/Maps/MapKeyTier1","row":801,"name":"Waystone (Tier 1)","hash":252071925,"width":1,"height":1,"dropLevel":58,"visualIdentity":2903,"components":["Base","LocalStats","Mods","Quality","Map"],"waystoneTier":1,"itemClass":35,"className":"Map"}
                ]
                """);
            var types = Poe2Items.Load(Path.Combine(dir, "item-types.json"));
            var sceptre = types["Metadata/Items/Weapons/OneHandWeapons/Sceptres/FourSceptre6a"];
            Assert.Equal((100, new Poe2Items.AttributeValues(17, 0, 38)), (sceptre.Spirit, sceptre.Requirements));
            Assert.Equal(20, types["Metadata/Items/Armours/Shields/FourShieldDex1"].Block);
            Assert.Equal("Rune", types["Metadata/Items/SoulCores/RuneFireLesser"].Socketable!.Type);
            Assert.Equal("utility_charm_freeze_immunity", types["Metadata/Items/Flasks/FourCharm1"].Flask!.Buffs![0].Id);
            Assert.Equal(800, types["Metadata/Items/Weapons/TwoHandWeapons/Crossbows/FourCrossbow1"].Weapon!.ReloadMs);
            Assert.Equal(1, types["Metadata/Items/Maps/MapKeyTier1"].WaystoneTier);
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- Uniques ----

    static readonly Poe2Uniques.Unique WickedQuill = new("The Wicked Quill", 1150629299, Wand.Id, 47799, "Wand", 1, null, "weapon",
        "Dawn of the Hunt", false, [
            new("UniqueSpellDamageOnWeapon6", 15644, [new("spell_damage_+%", 60, 100)]),
            new("UniqueIncreasedMana12", 27265, [new("base_maximum_mana", 60, 100)]),
            new("UniqueSpellWitherOnHitChance1", 25291, [new("spells_have_x%_chance_inflict_withered_on_hit", 25, 25)]),
        ]);
    static readonly Poe2Uniques.Unique OldClub = new("Old Club", 42, Club.Id, null, null, 5, new(30, 0, 0), "weapon", null, true,
        [new("UniqueLocalPhys1", 777, [new("local_physical_damage_+%", 100, 100)]), new("UniqueOwnImplicit", 778, [new("base_maximum_life", 10, 10)], Implicit: true)]);
    static readonly Poe2Uniques Uniques = new([WickedQuill, OldClub]);

    [Fact]
    public void A_unique_is_its_base_with_rarity_three_its_name_word_art_and_mods()
    {
        var item = Uniques.Create("The Wicked Quill", Types, new Random(3), itemLevel: 10)!;
        Assert.Equal(ItemRarity.Unique, item.Rarity);
        Assert.Equal([1150629299u], item.NameWords);
        Assert.Equal(47799, item.VisualIdentity);
        Assert.Equal(Wand.Hash, item.TypeHash);
        Assert.Equal([15644, 27265, 25291], item.Mods.Select(m => (int)m.Hash));
        Assert.All(item.Mods, m => Assert.Equal(ModSection.Explicit, m.Section));
        Assert.InRange(item.Mods[0].Values[0], 60, 100);
        Assert.Equal(25, item.Mods[2].Values[0]);
        Assert.Equal(10, item.ItemLevel);
        Assert.Equal(1, item.RequiredLevel);
        // The magic properties: flags rarity 3 | identified | bit 5 (explicit) | bit 8 (name words), u8, the name, the mods.
        string hex = Convert.ToHexString(item.Payload());
        Assert.Contains("2B01" + "00" + "01" + Convert.ToHexString(BitConverter.GetBytes(1150629299u)), hex);
    }

    [Fact]
    public void A_unique_with_its_own_implicit_replaces_the_bases()
    {
        var item = Uniques.Create(OldClub, Types, new Random(1))!;
        Assert.Equal([(ModSection.Implicit, (ushort)778), (ModSection.Explicit, (ushort)777)], item.Mods.Select(m => (m.Section, m.Hash)));
        Assert.Equal(100, item.Mods[1].Values[0]);
        Assert.Equal(Club.VisualIdentity, item.VisualIdentity);   // no art of its own: the base's
        Assert.Equal(5, item.RequiredLevel);
        // The unique's mods count in the weapon's own values.
        Assert.Equal((20, 40), (Poe2ItemProperties.Weapon(item, Club, null, Uniques)!.PhysicalMinimum, Poe2ItemProperties.Weapon(item, Club, null, Uniques)!.PhysicalMaximum));
    }

    [Fact]
    public void Droppable_uniques_skip_legacy_ones_and_unreached_bases()
    {
        Assert.Equal(["The Wicked Quill"], Uniques.Droppable(1, Types).Select(u => u.Name));
        Assert.Empty(Uniques.Droppable(0, Types));
        Assert.Null(Uniques.Create("Nothing", Types, new Random(1)));
        Assert.Single(Uniques.ForBase(Wand.Id));
    }

    [Fact]
    public void A_unidentified_unique_hides_its_name_and_mods()
    {
        var item = Uniques.Create(WickedQuill, Types, new Random(1), identified: false)!;
        var hex = Convert.ToHexString(item.Payload());
        Assert.DoesNotContain(Convert.ToHexString(BitConverter.GetBytes(1150629299u)), hex);
    }

    [Fact]
    public void A_unique_restores_from_its_name_word_and_keeps_only_its_own_mods()
    {
        var restored = Uniques.Restore(Poe2Items.Create(Wand), 1150629299,
            [Explicit(15644, 80), Explicit(27265, 70), Explicit(9999, 1), Explicit(25291, 25, 3)], identified: true)!;
        Assert.Equal(ItemRarity.Unique, restored.Rarity);
        Assert.Equal([15644, 27265], restored.Mods.Select(m => (int)m.Hash));
        Assert.Equal(47799, restored.VisualIdentity);
        Assert.Null(Uniques.Restore(Poe2Items.Create(Wand), 12345, [], true));
    }

    [Fact]
    public void A_saved_unique_comes_back_unique_in_the_session()
    {
        var before = Poe2Uniques.Current;
        Poe2Uniques.Current = Uniques;
        try
        {
            var saved = new SavedItem(1, 0, 0, Wand.Hash, 1, Rarity: (byte)ItemRarity.Unique, RequiredLevel: 1,
                Mods: [new SavedMod(15644, [90]), new SavedMod(27265, [61])], Name: [1150629299u]);
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
                weapon: Wand, items: [saved], random: new Random(1));
            session.Handle(AreaGenerated, 0);
            var item = session.MainInventory.Single(e => e.Item.TypeHash == Wand.Hash && e.Item.Rarity == ItemRarity.Unique).Item;
            Assert.Equal([1150629299u], item.NameWords);
            Assert.Equal([90, 61], item.Mods.Where(m => m.Section == ModSection.Explicit).Select(m => m.Values[0]));
        }
        finally { Poe2Uniques.Current = before; }
    }

    [Fact]
    public void A_worn_sceptre_gives_its_spirit()
    {
        // Weapon1 is Inventories row 2, inventory id 3.
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
            weapon: Wand, items: [new SavedItem(3, 0, 0, Sceptre.Hash, 1)], random: new Random(1));
        session.Handle(AreaGenerated, 0);
        Assert.Equal(100, session.SpiritMaximum);
    }

    [Fact]
    public void The_uniques_file_loads()
    {
        string dir = Path.Combine(Path.GetTempPath(), "poe2-uniques-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "uniques.json"), """
                [
                 {"name":"The Wicked Quill","word":1150629299,"base":"Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1","baseName":"Withered Wand","visualIdentity":47799,"stash":"Wand","level":1,"attributes":{},"section":"weapon","release":"Dawn of the Hunt","mods":[{"id":"UniqueSpellDamageOnWeapon6","hash":15644,"text":"(60-100)% increased Spell Damage","stats":[{"id":"spell_damage_+%","min":60,"max":100}]}]},
                 {"name":"Old","word":null,"base":"Metadata/Items/Rings/FourRing1","baseName":"Iron Ring","visualIdentity":null,"stash":null,"level":20,"attributes":{"Str":10},"section":"other","release":null,"legacy":true,"mods":[{"id":"X","hash":1,"text":"x","implicit":true,"stats":[{"id":"a","min":1,"max":2}]}],"unmatched":["y"]}
                ]
                """);
            var table = Poe2Uniques.Load(Path.Combine(dir, "uniques.json"));
            Assert.Equal(2, table.Count);
            Assert.Equal(15644, table.ByWord(1150629299)!.Mods[0].Hash);
            var old = table.ByName("old")!;
            Assert.True(old.Legacy && old.Mods[0].Implicit);
            Assert.Equal(new Poe2Items.AttributeValues(10, 0, 0), old.Attributes);
            Assert.Null(old.Word);
            Assert.Same(Poe2Uniques.Empty, Poe2Uniques.Load(Path.Combine(dir, "missing.json")));
        }
        finally { Directory.Delete(dir, true); }
    }
}
