using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Equipping PoE2 items: moves into and out of the equipment inventories, the model, hands, skills and stats
/// they change, and the saved equipment (PORTING-POE2.md, wave 40; written without a live test).</summary>
public class EquipmentPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Cursor = 13, BodyArmour = 2, Weapon1 = 3, Offhand1 = 4, Helm = 5;

    static readonly Poe2Items.ItemType WoodenClub = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1",
        2040, "Wooden Club", 1886603766, 2, 3, 1, 52869,
        ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 12, Weapon: new(6, 10, 690, 13, 500), StartingClasses: [6], Attack: new(400, 400), Wieldable: 5, ClassName: "One Hand Mace");
    static readonly Poe2Items.ItemType Hammer = WoodenClub with
    {
        Id = "Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace2", Row = 2041, Name = "Smithing Hammer",
        Hash = 316048500, VisualIdentity = 7792, Weapon = new(11, 18, 690, 13, 500), StartingClasses = null,
    };
    static readonly Poe2Items.ItemType Cuirass = new("Metadata/Items/Armours/BodyArmours/FourBodyStr1", 2259, "Rusted Cuirass",
        2537089471, 2, 3, 1, 45422, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Armour", "Sockets"],
        ItemClass: 24, Armour: new(45, 0, 0), ClassName: "Body Armour");
    static readonly Poe2Items.ItemType Circlet = new("Metadata/Items/Armours/Helmets/FourHelmetInt1", 2400, "Twig Circlet",
        0x0a0b0c0d, 2, 2, 1, 1234, ["Base", "Mods", "Armour", "Sockets"], ItemClass: 25, Armour: new(0, 0, 20), ClassName: "Helmet");
    static readonly Poe2Items.ItemType Shield = new("Metadata/Items/Armours/Shields/FourShieldStr1", 2492, "Splintered Tower Shield",
        3183614851, 2, 4, 1, 42481, ["Base", "Mods", "Armour", "Sockets"], ItemClass: 26, Stance: 9, Armour: new(18, 0, 0),
        Wieldable: 12, ClassName: "Shield");
    static readonly Poe2Items.ItemType Bow = new("Metadata/Items/Weapons/TwoHandWeapons/Bows/FourBow1", 2191, "Crude Bow",
        111853806, 2, 4, 1, 46436, ["Base", "Mods", "Weapon", "Sockets"], ItemClass: 13, Stance: 4,
        Weapon: new(6, 9, 833, 120, 500), Wieldable: 6, ClassName: "Bow");
    // An item-types.json from before wave 40 had no class for jewellery and quivers: the folder says what they are.
    static readonly Poe2Items.ItemType Quiver = new("Metadata/Items/Quivers/FourQuiver1", 2700, "Broadhead Quiver", 0x51515151,
        2, 3, 1, 777, ["Base", "Mods", "Sockets"]);
    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/FourRing1", 2583, "Iron Ring", 3693964635, 1, 1, 1, 36880,
        ["Base", "LocalStats", "Mods", "Sockets"]);

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types =
        new[] { WoodenClub, Hammer, Cuirass, Circlet, Shield, Bow, Quiver, Ring }.ToDictionary(t => t.Id);

    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);

    // A warrior as the Gateway builds one: the club's skills, stats and look, and the club as the starting weapon.
    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem>? items = null, List<IReadOnlyList<SavedItem>>? saved = null,
        IEnumerable<int>? skillSlots = null)
    {
        var sheet = Poe2CharacterStats.For(Warrior, 1);
        var player = new PlayerObjectPoe2(200, 200, (uint)sheet.MaximumLife, ClassRow: Warrior.Index,
            Stats: [.. sheet.Stats, .. Poe2StartingSkills.MainHandStats(Warrior, WoodenClub)],
            Skills: Poe2StartingSkills.For(Warrior, WoodenClub), Visible: [Poe2Items.Visible(WoodenClub)]);
        var session = new InstanceSessionPoe2(player, itemTypes: Types, weapon: WoodenClub, items: items,
            onItems: saved is null ? null : saved.Add, skillSlots: skillSlots) { SendEquipmentLook = true };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    /// <summary>With a helmet on, a gem's skill came without its mana cost until the hands changed.</summary>
    [Fact]
    public void A_gems_skill_enters_whole_with_equipment_on()
    {
        var effect = new Poe2Gems.Effect(9, "Slam", 9, "slam", "Slam", Types: ["Attack", "Melee", "Slam"]);
        var gem = new Poe2Gems.Gem("Metadata/Items/Gems/Slam", 9, "Slam", 9, 9, 9, 1, Poe2Gems.SkillKind, 1, 100, 0, 0, effect,
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, 0)], Mana: 7))], SkillTypes: ["Attack", "Melee", "Slam"]);
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(9, 1, 0)];
        IReadOnlyList<(uint, int)>? Stats(params SavedItem[] items)
        {
            var starting = Poe2StartingSkills.For(Warrior, WoodenClub);
            var player = new PlayerObjectPoe2(200, 200, 58, ClassRow: Warrior.Index,
                Skills: [.. starting, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(starting))]);
            var session = new InstanceSessionPoe2(player, itemTypes: Types, weapon: WoodenClub, items: items, gems: gems, gemTable: table);
            return session.PlayerSkills.Single(s => s.Id == InstanceGemsPoe2.FirstGemSkillId).Stats;
        }

        var bare = Stats();
        Assert.Contains(bare!, s => s.Item1 == InstanceGemsPoe2.ManaCostStat);
        Assert.Equal(bare, Stats(Saved(Weapon1, WoodenClub), Saved(Helm, Circlet)));
    }

    static byte[] PickUp(uint inventory, uint item) =>
        Convert.FromHexString("003900" + inventory.ToString("X8") + item.ToString("X8") + "00000000" + "FF" + "00" + "00");

    static byte[] Place(uint inventory, uint x = 0, uint y = 0) =>
        Convert.FromHexString("003800" + inventory.ToString("X8") + x.ToString("X8") + y.ToString("X8") + "00" + "FF" + "00" + "00");

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    [Fact]
    public void Physical_armour_and_reduction_use_the_reference_hit_and_clear_at_zero()
    {
        var stats = new Dictionary<uint, int>();
        InstanceSessionPoe2.ArmourDisplay(stats, 267, 16.32);
        Assert.Equal(267, stats[GameServer.Core.Protocol.Poe2Build.Stat(0x5c12)]);
        Assert.Equal(62, stats[0x2dd]);
        Assert.Equal(62, stats[0x2e1]);
        InstanceSessionPoe2.ArmourDisplay(stats, 0, 16.32);
        Assert.Equal(0, stats[GameServer.Core.Protocol.Poe2Build.Stat(0x5c12)]);
        Assert.Equal(0, stats[0x2dd]);
    }

    [Fact]
    public void Worn_attack_speed_flat_lightning_armour_and_resists_leave_with_the_ring()
    {
        var ring = Ring with { Implicits = [new("Test", 42, [new("attack_minimum_added_lightning_damage", 2, 2),
            new("attack_maximum_added_lightning_damage", 4, 4), new("attack_speed_+%", 50, 50),
            new("base_physical_damage_reduction_rating", 20, 20), new("physical_damage_reduction_rating_+%", 25, 25),
            new("fire_and_chaos_damage_resistance_%", 12, 12)])] };
        var player = new PlayerObjectPoe2(200, 200, 58, ClassRow: Warrior.Index, Skills: Poe2StartingSkills.For(Warrior, WoodenClub));
        var s = new InstanceSessionPoe2(player, itemTypes: new[] { WoodenClub, ring }.ToDictionary(t => t.Id), weapon: WoodenClub,
            items: [Saved(Weapon1, WoodenClub), Saved(7, ring) with { Implicits = [new(42, [2,4,50,20,25,12])] }]) { CombatRules = true };
        s.Handle(AreaGenerated, 0);
        AttackPoe2 Attack() => AttackPoe2.Of(s.PlayerSkills.Single(x => x.Id == Poe2StartingSkills.WeaponAttackId))!;
        Assert.Equal((8,14,460), (Attack().MinimumDamage, Attack().MaximumDamage, Attack().AttackMs));
        Assert.Equal(3, Attack().Split(11).Lightning, 6);
        Assert.Equal(25, s.PlayerArmour(0));
        Assert.Equal(25, s.Sheet.Stats.Single(x => x.Key == Poe2CharacterStats.Armour).Value);
        if (GameServer.Core.Protocol.Poe2Build.Is100)
            Assert.Equal(25, s.Sheet.Stats.Single(x => x.Key == GameServer.Core.Protocol.Poe2Build.Stat(0x5c12)).Value);
        Assert.Equal(12, s.PlayerResistance(Poe2DamageType.Fire, 0));
        Assert.Equal(12, s.PlayerResistance(Poe2DamageType.Chaos, 0));
        Assert.NotEmpty(s.Handle(PickUp(7, s.Worn[Poe2Equipment.Ring1Row].Single().Id), 0));
        Assert.Equal((6,10,690), (Attack().MinimumDamage, Attack().MaximumDamage, Attack().AttackMs));
        Assert.Equal(0, s.PlayerArmour(0));
        Assert.Equal(0, s.PlayerResistance(Poe2DamageType.Fire, 0));
    }

    static SavedItem Saved(uint inventory, Poe2Items.ItemType type, byte x = 0, byte y = 0) => new(inventory, x, y, type.Hash, 1);

    // The Inventories component update (0x2f9 to component 7; its compact length is one byte here).
    static bool IsWorn(byte[] m) => m[0] == 0x02 && m[1] == 0xf9 && m[14] == InstanceEquipmentPoe2.InventoriesComponent;

    static uint IdOf(InstanceSessionPoe2 s, Poe2Items.ItemType type) => s.MainInventory.Single(e => e.Item.TypeHash == type.Hash).Id;

    // The values of a stats update (0x1d3: header 11 bytes, u8, compact count, then compact key and value pairs; all
    // small here).
    static Dictionary<uint, int> StatsOf(byte[] update)
    {
        var stats = new Dictionary<uint, int>();
        int at = 14, count = ReadCompact(update, ref at);
        for (int i = 0; i < count; i++)
        {
            uint key = (uint)ReadCompact(update, ref at);
            stats[key] = ReadSigned(update, ref at);
        }
        return stats;
    }

    static int ReadCompact(byte[] b, ref int at)
    {
        byte first = b[at++];
        if (first < 0x80) return first;
        if (first < 0xc0) return (first & 0x3f) << 8 | b[at++];
        if (first < 0xe0) { int v = (first & 0x1f) << 16 | b[at] << 8 | b[at + 1]; at += 2; return v; }
        throw new NotSupportedException();
    }

    // InstanceProtocol.CompactInt read back: 7 bits, or 0x80 + 14 bits, sign-extended.
    static int ReadSigned(byte[] b, ref int at)
    {
        byte first = b[at++];
        if (first < 0x80) return (first & 0x40) != 0 ? first - 0x80 : first;
        if (first < 0xc0) { int v = (first & 0x3f) << 8 | b[at++]; return (v & 0x2000) != 0 ? v - 0x4000 : v; }
        throw new NotSupportedException();
    }

    [Fact]
    public void Each_kind_of_item_fits_its_own_rows()
    {
        Assert.True(Poe2Equipment.Fits(WoodenClub, Poe2Equipment.Weapon1Row));
        Assert.False(Poe2Equipment.Fits(WoodenClub, Poe2Equipment.Offhand1Row));   // no dual wielding yet
        Assert.True(Poe2Equipment.Fits(Cuirass, Poe2Equipment.BodyArmourRow));
        Assert.False(Poe2Equipment.Fits(Cuirass, Poe2Equipment.HelmRow));
        Assert.True(Poe2Equipment.Fits(Shield, Poe2Equipment.Offhand1Row));
        foreach (string shield in new[] { "TowerShield", "CrestShield", "Targe" })   // 1.0.1's classes
            Assert.True(Poe2Equipment.Fits(Shield with { ClassName = shield }, Poe2Equipment.Offhand1Row));
        Assert.True(Poe2Equipment.Fits(Ring, Poe2Equipment.Ring1Row));
        Assert.True(Poe2Equipment.Fits(Ring, Poe2Equipment.Ring2Row));
        Assert.Equal(Poe2Equipment.Kind.Quiver, Poe2Equipment.KindOf(Quiver));
        Assert.Equal(Poe2Equipment.Kind.None, Poe2Equipment.KindOf(new Poe2Items.ItemType("Metadata/Items/Currency/CurrencyIdentification",
            2, "Scroll of Wisdom", 1, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40)));
        // A two-handed weapon takes both hands, but a bow takes a quiver.
        Assert.False(Poe2Equipment.Together(Bow, Shield));
        Assert.True(Poe2Equipment.Together(Bow, Quiver));
        Assert.False(Poe2Equipment.Together(WoodenClub, Quiver));
        Assert.True(Poe2Equipment.Together(WoodenClub, Shield));
    }

    [Fact]
    public void The_worn_update_is_the_inventories_creation_bytes_with_the_skills_to_check_again()
    {
        var update = InstanceEquipmentPoe2.Worn(0x1000, [Poe2Equipment.Visible(Cuirass, Poe2Equipment.BodyArmourRow), VisibleItem.Empty(8)],
            [0x102, 0x104]);

        // 0x2f9, header, compact length, component 8; two records (visual slot 6: type Body Armour + 1, the look, no
        // stance; slot 8 empty: the type byte alone — padded, the client read the padding as more records, traced live),
        // then two u32 skill ids, little-endian.
        string body = "08" + "02" + "06" + "19" + "6EB1" + "00000000" + "00" + "0000" + "00000000" + "00" + "FF" + "6EB1" + "000000"
            + "08" + "00" + "02" + "02010000" + "04010000";
        Assert.Equal("02F9" + "00001000" + "00000000" + "00" + "0000" + (body.Length / 2).ToString("X2") + body, Convert.ToHexString(update));
    }

    // The character screen showed nothing worn (live 2026-11-29): the preview is the saved equipment's looks.
    [Fact]
    public void The_character_screen_preview_is_the_saved_equipment()
    {
        var types = new Dictionary<uint, Poe2Items.ItemType> { [Cuirass.Hash] = Cuirass };

        var preview = Poe2Equipment.Preview([new SavedItem(BodyArmour, 0, 0, Cuirass.Hash, 1), new SavedItem(Main, 0, 0, Cuirass.Hash, 1)], types);

        Assert.Equal(Poe2Equipment.Visible(Cuirass, Poe2Equipment.BodyArmourRow), Assert.Single(preview));
    }

    [Fact]
    public void A_body_armour_moved_onto_its_slot_is_worn_and_saved()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld([Saved(Main, Cuirass)], saved);
        session.Handle(PickUp(Main, IdOf(session, Cuirass)), 0);

        var reply = session.Handle(Place(BodyArmour, 1, 2), 0).ToList();

        Assert.Null(session.Held);
        var worn = Assert.Single(session.Worn[Poe2Equipment.BodyArmourRow]);
        Assert.Equal((0, 0, Cuirass.Hash), (worn.X, worn.Y, worn.Item.TypeHash));
        // Armour leaves the hands and skills alone (live 2026-11-29: the skill removal stopped the client): the look and
        // the stats only.
        // ... then each pool again (0x1cf life, mana: the maximums take the new stats). The stats go to the base list and
        // the two weapon-set lists (three 0x1d3, the base first).
        Assert.Equal(["00DE", "00DE", "02F9", "01D3", "01D3", "01D3", "01CF", "01CF"], Ids(reply));
        var model = Convert.ToHexString(reply[2]);
        Assert.Contains("06" + "19" + "6EB1", model);   // slot 6, Body Armour + 1, the cuirass's look
        Assert.Equal(45, StatsOf(reply[3])[Poe2CharacterStats.Armour]);
        Assert.Equal(45, session.Sheet.Extra!.Single(s => s.Key == Poe2CharacterStats.Armour).Value);
        Assert.Contains(new SavedItem(BodyArmour, 0, 0, Cuirass.Hash, 1), saved[^1]);
    }

    [Fact]
    public void An_item_is_refused_by_a_slot_it_does_not_belong_in()
    {
        var session = InWorld([Saved(Main, Cuirass), Saved(Main, Shield, 4)]);
        session.Handle(PickUp(Main, IdOf(session, Cuirass)), 0);

        Assert.Empty(session.Handle(Place(Weapon1), 0));
        Assert.Empty(session.Handle(Place(Helm), 0));
        Assert.Equal(Cuirass.Hash, session.Held!.Item.TypeHash);
        Assert.Empty(session.Worn[Poe2Equipment.BodyArmourRow]);
    }

    [Fact]
    public void A_two_handed_weapon_is_refused_while_a_shield_is_held_but_a_bow_takes_a_quiver()
    {
        var session = InWorld([Saved(Offhand1, Shield), Saved(Main, Bow), Saved(Main, Quiver, 4)]);
        session.Handle(PickUp(Main, IdOf(session, Bow)), 0);

        Assert.Empty(session.Handle(Place(Weapon1), 0));

        // With the shield off, the bow goes in the main hand and the quiver joins it (a save with equipment gets no club).
        session.Handle(Place(Main, 8, 0), 0);
        session.Handle(PickUp(Offhand1, session.Worn[Poe2Equipment.Offhand1Row].Single().Id), 0);
        session.Handle(Place(Main, 10, 0), 0);
        session.Handle(PickUp(Main, IdOf(session, Bow)), 0);
        Assert.NotEmpty(session.Handle(Place(Weapon1), 0));
        Assert.Null(session.Held);
        session.Handle(PickUp(Main, IdOf(session, Quiver)), 0);
        Assert.NotEmpty(session.Handle(Place(Offhand1), 0));
        Assert.Equal(Quiver.Hash, session.Worn[Poe2Equipment.Offhand1Row].Single().Item.TypeHash);
    }

    [Fact]
    public void A_new_weapon_swapped_in_gives_its_values_to_the_attacks()
    {
        var session = InWorld([Saved(Main, Hammer)]);
        session.Handle(PickUp(Main, IdOf(session, Hammer)), 0);

        var reply = session.Handle(Place(Weapon1), 0).ToList();

        Assert.Equal(WoodenClub.Hash, session.Held!.Item.TypeHash);   // the club, swapped out onto the cursor
        Assert.Equal(Hammer.Hash, session.Worn[Poe2Equipment.Weapon1Row].Single().Item.TypeHash);
        // The two attacks' records changed: one update adding them again (an added id that exists replaces that skill).
        var skills = Poe2StartingSkills.For(Warrior, Hammer);
        Assert.Contains(reply, m => m.SequenceEqual(InstanceGemsPoe2.ActorSkills(session.PlayerId, [skills[0], skills[2]], [])));
        Assert.Equal(new AttackPoe2(11, 18, 690, 13), AttackPoe2.Of(session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.WeaponAttackId)));
        Assert.Equal(18, StatsOf(reply.Last(m => Convert.ToHexString(m, 0, 2) == "01D3"))[Poe2StartingSkills.MainHandMaximumPhysicalDamage]);
        // The skill bar keeps the changed skills where they were bound (0x66 merge).
        Assert.Contains(reply, m => Convert.ToHexString(m, 0, 2) == "0066");
    }

    [Fact]
    public void Taking_the_weapon_off_leaves_the_bare_hand_and_its_punch()
    {
        var session = InWorld(skillSlots: [0 << 24 | (int)Poe2StartingSkills.WeaponAttackId, 1 << 24 | (int)Poe2StartingSkills.PunchId]);

        var reply = session.Handle(PickUp(Weapon1, session.Worn[Poe2Equipment.Weapon1Row].Single().Id), 0).ToList();

        Assert.Equal(WoodenClub.Hash, session.Held!.Item.TypeHash);
        Assert.Equal(InstanceSkillsPoe2.WeaponRecords(session.PlayerId, InstanceSkillsPoe2.UnarmedType), reply[2]);
        // One update: Punch's new record (it replaces the old) and the club's own attack removed.
        var punch = Poe2StartingSkills.For(Warrior)[0];
        Assert.Contains(reply, m => m.SequenceEqual(InstanceGemsPoe2.ActorSkills(session.PlayerId, [punch], [Poe2StartingSkills.WeaponAttackId])));
        // No empty record for a hand (one hid both hands live): the Inventories update (component 7) lists no record.
        Assert.StartsWith("08" + "00", Convert.ToHexString(reply.Single(IsWorn)).Substring(28));
        var stats = StatsOf(reply.Last(m => Convert.ToHexString(m, 0, 2) == "01D3"));
        Assert.Equal(0, stats[Poe2StartingSkills.MainHandWeaponType]);
        Assert.Equal(Poe2StartingSkills.UnarmedMaximumDamage(Warrior), stats[Poe2StartingSkills.MainHandMaximumPhysicalDamage]);
    }

    [Fact]
    public void Saved_equipment_is_worn_again_and_the_starting_weapon_is_not_given_back()
    {
        var session = InWorld([Saved(BodyArmour, Cuirass), Saved(Weapon1, Hammer), Saved(Helm, Circlet), Saved(Main, WoodenClub)]);

        Assert.Equal(Hammer.Hash, session.Worn[Poe2Equipment.Weapon1Row].Single().Item.TypeHash);
        Assert.Equal(Cuirass.Hash, session.Worn[Poe2Equipment.BodyArmourRow].Single().Item.TypeHash);
        Assert.Single(session.MainInventory);   // the club stays where it was saved, and no other is given
        // The player is made for what is worn: the hammer's attack, the armour and the circlet's energy shield.
        Assert.Equal(new AttackPoe2(11, 18, 690, 13), AttackPoe2.Of(session.PlayerSkills.First(s => s.Id == Poe2StartingSkills.PunchId)));
        Assert.Equal(20, session.PlayerEnergyShield);
        var blob = Convert.ToHexString(session.EnterWorld()[1]);
        Assert.Contains("06" + "19" + "6EB1", blob);   // the cuirass on the model
        Assert.Contains("00" + "0D" + "701E", blob);   // the hammer in the main hand
        Assert.Equal(4, Ids(session.EnterWorld()).Count(id => id == "00DE"));   // three worn, one in the inventory
    }

    [Fact]
    public void A_character_with_nothing_saved_gets_the_starting_weapon_but_not_one_that_took_it_off()
    {
        Assert.Equal(WoodenClub.Hash, InWorld().Worn[Poe2Equipment.Weapon1Row].Single().Item.TypeHash);
        var unequipped = InWorld([Saved(Main, WoodenClub, 3, 1)]);
        Assert.Empty(unequipped.Worn[Poe2Equipment.Weapon1Row]);
        Assert.Single(unequipped.MainInventory);
    }

    [Fact]
    public void An_energy_shield_piece_raises_the_maximum_and_the_pool()
    {
        var session = InWorld([Saved(Main, Circlet)]);
        session.Handle(PickUp(Main, IdOf(session, Circlet)), 0);

        var reply = session.Handle(Place(Helm), 0).ToList();

        Assert.Equal(20, session.Sheet.MaximumEnergyShield);
        Assert.Equal(20, session.PlayerEnergyShield);
        Assert.Equal(20, StatsOf(reply.Single(m => Convert.ToHexString(m, 0, 2) == "01D3" && m[13] == 0))[Poe2CharacterStats.MaximumEnergyShield]);
        Assert.Equal(InstanceCombatPoe2.LifeUpdate(session.PlayerId, 20, InstanceCombatPoe2.EnergyShieldPool), reply[^1]);
    }

    // C→S 0x35, the gamepad's equip (live 2026-12-24 on 1.0.1: wire 0x3a).
    static byte[] QuickEquip(uint inventory, uint item, uint target) =>
        Convert.FromHexString("00350000" + inventory.ToString("X8") + item.ToString("X8") + target.ToString("X8"));

    // The archived 0.5.5 writer includes an additional word. Neither form may move an
    // item on that profile while the meaning of its longer request is unknown.
    static bool QuickEquipSupported(InstanceSessionPoe2 session, byte[] request)
    {
        if (Poe2Build.Is100) return true;
        var before = session.SavedItems;
        Assert.Equal(20, InstanceItemsPoe2.QuickEquipLength);
        Assert.Empty(session.Handle(request, 1));
        Assert.Empty(session.Handle([.. request, 0, 0, 0, 0], 1));
        Assert.Equal(before, session.SavedItems);
        return false;
    }

    [Fact]
    public void A_gamepad_wears_an_item_and_takes_it_off_without_the_cursor()
    {
        var session = InWorld([Saved(Main, Cuirass, 3, 1)]);

        var equip = QuickEquip(Main, IdOf(session, Cuirass), BodyArmour);
        if (!QuickEquipSupported(session, equip)) return;
        var reply = session.Handle(equip, 1);
        Assert.Equal(["00DE", "00DE"], Ids(reply).Take(2));
        Assert.Contains(reply, IsWorn);
        Assert.Empty(session.MainInventory);
        var worn = Assert.Single(session.Worn[Poe2Equipment.BodyArmourRow]);

        session.Handle(QuickEquip(BodyArmour, worn.Id, Main), 2);
        Assert.Empty(session.Worn[Poe2Equipment.BodyArmourRow]);
        Assert.Equal(Cuirass.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Null(session.Held);
    }

    [Fact]
    public void A_gamepad_equip_swaps_with_the_worn_item_or_changes_nothing()
    {
        var session = InWorld([Saved(Main, Hammer, 5, 0), Saved(Main, Circlet, 0, 0)]);
        uint hammer = IdOf(session, Hammer), circlet = IdOf(session, Circlet);

        var equip = QuickEquip(Main, hammer, Weapon1);
        if (!QuickEquipSupported(session, equip)) return;
        session.Handle(equip, 1);
        Assert.Equal(Hammer.Hash, Assert.Single(session.Worn[Poe2Equipment.Weapon1Row]).Item.TypeHash);
        var club = session.MainInventory.Single(e => e.Item.TypeHash == WoodenClub.Hash);
        Assert.Equal((5, 0), (club.X, club.Y));

        // The wrong place, an unknown item and an unknown inventory.
        Assert.Empty(session.Handle(QuickEquip(Main, circlet, BodyArmour), 2));
        Assert.Empty(session.Handle(QuickEquip(Main, 999, Helm), 2));
        Assert.Empty(session.Handle(QuickEquip(Main, circlet, 0x7777), 2));
        Assert.Equal(2, session.MainInventory.Count);
    }

    [Theory]
    [InlineData(Weapon1, Offhand1)]
    [InlineData(15u, 16u)] // the inactive weapon set
    public void Gamepad_swaps_cannot_pair_a_quiver_with_a_mace(uint weapon, uint offhand)
    {
        var writes = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld([Saved(weapon, WoodenClub), Saved(Main, Quiver), Saved(Main, Bow, 2)], writes);
        var before = session.SavedItems;
        Assert.Empty(session.Handle(QuickEquip(Main, IdOf(session, Quiver), offhand), 1));
        Assert.Equal(before, session.SavedItems);
        Assert.Empty(writes);

        var equip = QuickEquip(Main, IdOf(session, Bow), weapon);
        if (!QuickEquipSupported(session, equip)) return;
        Assert.NotEmpty(session.Handle(equip, 2));
        Assert.NotEmpty(session.Handle(QuickEquip(Main, IdOf(session, Quiver), offhand), 3));
        Assert.Equal(2, writes.Count);
        Assert.Empty(session.Handle(QuickEquip(Main, IdOf(session, WoodenClub), weapon), 4));
        Assert.Equal(2, writes.Count);
        Assert.Equal(writes[^1], session.SavedItems);
        Assert.Equal(Bow.Hash, Assert.Single(session.SavedItems, i => i.InventoryId == weapon).TypeHash);
        Assert.Equal(Quiver.Hash, Assert.Single(session.SavedItems, i => i.InventoryId == offhand).TypeHash);
        Assert.Equal(WoodenClub.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
    }

    [Fact]
    public void A_gamepad_equip_is_refused_when_the_worn_item_has_no_room()
    {
        // Rings on every cell but two: one can be worn, but the bow (2 × 4) cannot come back.
        var rings = from y in Enumerable.Range(0, 5) from x in Enumerable.Range(0, 12) where y > 0 || x > 1 select Saved(Main, Ring, (byte)x, (byte)y);
        var session = InWorld([.. rings, Saved(Weapon1, Bow)]);
        int count = session.MainInventory.Count;
        uint ring = session.MainInventory[0].Id;

        var equip = QuickEquip(Main, ring, 7);
        if (!QuickEquipSupported(session, equip)) return;
        Assert.NotEmpty(session.Handle(equip, 1));    // the ring's place is free
        var bow = Assert.Single(session.Worn[Poe2Equipment.Weapon1Row]);
        Assert.Empty(session.Handle(QuickEquip(Weapon1, bow.Id, Main), 2));   // no 2 × 4 cells
        Assert.Equal(bow, Assert.Single(session.Worn[Poe2Equipment.Weapon1Row]));
        Assert.Equal(count - 1, session.MainInventory.Count);
    }
}
