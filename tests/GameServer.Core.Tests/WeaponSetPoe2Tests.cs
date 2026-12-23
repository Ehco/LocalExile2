using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2's second weapon set and the weapon swap: the set II rows, C→S 0xfe, the Stats component's active set
/// (0x1d5), the hand records, skills and stats of the active set, and the saved set (PORTING-POE2.md, wave 48; written
/// without a live test).</summary>
public class WeaponSetPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Weapon1 = 3, Offhand1 = 4, Weapon2 = 15, Offhand2 = 16;

    static readonly Poe2Items.ItemType WoodenClub = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1",
        2040, "Wooden Club", 1886603766, 2, 3, 1, 52869,
        ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 12, Weapon: new(6, 10, 690, 13, 500), StartingClasses: [6], Attack: new(400, 400), Wieldable: 5, ClassName: "One Hand Mace");
    static readonly Poe2Items.ItemType Bow = new("Metadata/Items/Weapons/TwoHandWeapons/Bows/FourBow1", 2191, "Crude Bow",
        111853806, 2, 4, 1, 46436, ["Base", "Mods", "Weapon", "Sockets"], ItemClass: 13, Stance: 4,
        Weapon: new(6, 9, 833, 120, 500), Wieldable: 6, ClassName: "Bow");
    static readonly Poe2Items.ItemType Shield = new("Metadata/Items/Armours/Shields/FourShieldStr1", 2492, "Splintered Tower Shield",
        3183614851, 2, 4, 1, 42481, ["Base", "Mods", "Armour", "Sockets"], ItemClass: 26, Stance: 9, Armour: new(18, 0, 0),
        Wieldable: 12, ClassName: "Shield");

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types =
        new[] { WoodenClub, Bow, Shield }.ToDictionary(t => t.Id);

    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);

    static byte NoWeapon => InstanceSkillsPoe2.NoWeaponType;

    // A warrior as the Gateway builds one, with the club as the starting weapon in set I.
    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem>? items = null, byte weaponSet = 0, List<byte>? swaps = null)
    {
        var sheet = Poe2CharacterStats.For(Warrior, 1);
        var player = new PlayerObjectPoe2(200, 200, (uint)sheet.MaximumLife, ClassRow: Warrior.Index,
            Stats: [.. sheet.Stats, .. Poe2StartingSkills.MainHandStats(Warrior, WoodenClub)],
            Skills: Poe2StartingSkills.For(Warrior, WoodenClub), Visible: [Poe2Items.Visible(WoodenClub)]);
        var session = new InstanceSessionPoe2(player, itemTypes: Types, weapon: WoodenClub, items: items,
            weaponSet: weaponSet, onWeaponSet: swaps is null ? null : swaps.Add) { SendEquipmentLook = true };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] PickUp(uint inventory, uint item) =>
        Convert.FromHexString("003900" + inventory.ToString("X8") + item.ToString("X8") + "00000000" + "FF" + "00" + "00");

    static byte[] Place(uint inventory) =>
        Convert.FromHexString("003800" + inventory.ToString("X8") + "00000000" + "00000000" + "00" + "FF" + "00" + "00");

    static byte[] Swap(byte set) => [0x00, 0xfe, 0x00, set];

    static SavedItem Saved(uint inventory, Poe2Items.ItemType type) => new(inventory, 0, 0, type.Hash, 1);

    static uint IdOf(InstanceSessionPoe2 s, Poe2Items.ItemType type) => s.MainInventory.Single(e => e.Item.TypeHash == type.Hash).Id;

    static byte[] Records(InstanceSessionPoe2 s, (byte, byte) current, (byte, byte) one, (byte, byte) two) =>
        InstanceSkillsPoe2.WeaponRecords(s.PlayerId, current, one, two);

    // The bow's hand type (ItemClasses row 13 + 1) and the club's (12 + 1).
    const byte BowType = 14, ClubType = 13, ShieldType = 27;

    [Fact]
    public void Weapon_set_two_takes_weapons_and_off_hands_like_set_one()
    {
        Assert.True(Poe2Equipment.Fits(WoodenClub, Poe2Equipment.Weapon2Row));
        Assert.True(Poe2Equipment.Fits(Bow, Poe2Equipment.Weapon2Row));
        Assert.True(Poe2Equipment.Fits(Shield, Poe2Equipment.Offhand2Row));
        Assert.False(Poe2Equipment.Fits(Shield, Poe2Equipment.Weapon2Row));
        Assert.False(Poe2Equipment.Fits(WoodenClub, Poe2Equipment.Offhand2Row));
        // Inventories row byte 23: set II is drawn in its own slots.
        Assert.Equal(2, Poe2Equipment.VisualSlot(Poe2Equipment.Weapon2Row));
        Assert.Equal(3, Poe2Equipment.VisualSlot(Poe2Equipment.Offhand2Row));
        Assert.Equal(Poe2Equipment.Weapon2Row, Poe2Equipment.MainRow(1));
        Assert.Equal(Poe2Equipment.Offhand1Row, Poe2Equipment.OffRow(0));
        Assert.Equal((byte)1, Poe2Equipment.SetOf(Poe2Equipment.Offhand2Row));
        Assert.Null(Poe2Equipment.SetOf(Poe2Equipment.HelmRow));
    }

    [Fact]
    public void The_swap_message_and_its_answers_have_the_decoded_layouts()
    {
        Assert.Equal((byte)1, InstanceEquipmentPoe2.ReadSwapWeaponSet(Convert.FromHexString("00FE0001")));
        Assert.Null(InstanceEquipmentPoe2.ReadSwapWeaponSet(Convert.FromHexString("00FE00")));
        Assert.Null(InstanceEquipmentPoe2.ReadSwapWeaponSet(Convert.FromHexString("00FD0001")));
        Assert.Equal(Convert.FromHexString("00FF00"), InstanceEquipmentPoe2.WeaponSetAnswered());
        Assert.Equal(Convert.FromHexString("01D5" + "00000007" + "00000000" + "00" + "0000" + "01"), InstanceEquipmentPoe2.ActiveWeaponSet(7, 1));
        // The client's chunks split at it.
        var split = InstanceSessionPoe2.Split(Convert.FromHexString("00FE0001" + "01AC00"), out int rest);
        Assert.Equal(7, rest);
        Assert.Equal(Convert.FromHexString("00FE0001"), split[0]);
    }

    [Fact]
    public void A_weapon_put_in_set_two_changes_only_its_hand_record_while_set_one_is_active()
    {
        var session = InWorld(items: [Saved(Main, Bow)]);
        session.Handle(PickUp(Main, IdOf(session, Bow)), 0);

        var reply = session.Handle(Place(Weapon2), 0).ToList();

        Assert.Equal(Bow.Hash, session.Worn[Poe2Equipment.Weapon2Row].Single().Item.TypeHash);
        Assert.Contains(reply, m => m.SequenceEqual(Records(session, (ClubType, NoWeapon), (ClubType, NoWeapon), (BowType, NoWeapon))));
        // The hands in use are the club's: no skill is made again, and the main hand's values stay the club's.
        Assert.DoesNotContain(reply, m => m[0] == 0x02 && m[1] == 0xfc);
        Assert.Equal(10, session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.PunchId).Stats!
            .Single(s => s.Key == Poe2StartingSkills.MainHandMaximumPhysicalDamage).Value);
        Assert.Equal(0, session.WeaponSet);
    }

    [Fact]
    public void The_swap_sets_the_active_set_and_takes_its_hands_skills_and_stats()
    {
        var swaps = new List<byte>();
        var session = InWorld(items: [Saved(Weapon1, WoodenClub), Saved(Weapon2, Bow)], swaps: swaps);

        var reply = session.Handle(Swap(1), 0).ToList();

        Assert.Equal(InstanceEquipmentPoe2.ActiveWeaponSet(session.PlayerId, 1), reply[0]);
        Assert.Equal(Records(session, (BowType, NoWeapon), (ClubType, NoWeapon), (BowType, NoWeapon)), reply[1]);
        Assert.Equal(InstanceEquipmentPoe2.WeaponSetAnswered(), reply[^1]);
        Assert.Equal(1, session.WeaponSet);
        Assert.Equal([1], swaps);
        // Default Attack takes the bow's values; the club's own attack stays (greyed by the client's weapon check).
        var attack = session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.PunchId);
        Assert.Equal(9, attack.Stats!.Single(s => s.Key == Poe2StartingSkills.MainHandMaximumPhysicalDamage).Value);
        Assert.Contains(reply, m => m[0] == 0x01 && m[1] == 0xd3);

        // And back: the club's hands and values again.
        var back = session.Handle(Swap(0), 0).ToList();
        Assert.Equal(InstanceEquipmentPoe2.ActiveWeaponSet(session.PlayerId, 0), back[0]);
        Assert.Equal(Records(session, (ClubType, NoWeapon), (ClubType, NoWeapon), (BowType, NoWeapon)), back[1]);
        Assert.Equal(10, session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.PunchId).Stats!
            .Single(s => s.Key == Poe2StartingSkills.MainHandMaximumPhysicalDamage).Value);
        Assert.Equal([1, 0], swaps);
    }

    [Fact]
    public void A_swap_to_the_active_set_or_a_set_out_of_range_only_names_the_active_set()
    {
        var swaps = new List<byte>();
        var session = InWorld(swaps: swaps);

        Assert.Equal([InstanceEquipmentPoe2.ActiveWeaponSet(session.PlayerId, 0), InstanceEquipmentPoe2.WeaponSetAnswered()],
            session.Handle(Swap(0), 0));
        Assert.Equal([InstanceEquipmentPoe2.ActiveWeaponSet(session.PlayerId, 0), InstanceEquipmentPoe2.WeaponSetAnswered()],
            session.Handle(Swap(2), 0));
        Assert.Empty(swaps);
    }

    [Theory]
    [InlineData(new byte[] { 1 }, 1)]
    [InlineData(new byte[] { 1, 0, 1, 1, 2, 255 }, 1)]    // the active set again, then two that do not exist
    [InlineData(new byte[] { 1, 0, 1, 0, 3 }, 0)]
    public void A_rejoin_after_quick_swaps_loads_the_last_set_with_its_equipment(byte[] asked, byte last)
    {
        SavedItem[] worn = [Saved(Weapon1, WoodenClub), Saved(Offhand1, Shield), Saved(Weapon2, Bow)];
        var stored = new List<byte>();
        var session = InWorld(items: worn, swaps: stored);
        foreach (byte set in asked) session.Handle(Swap(set), 0);
        Assert.Equal(last, stored[^1]);
        Assert.All(stored, set => Assert.InRange(set, 0, 1));

        var again = InWorld(items: session.SavedItems, weaponSet: stored[^1]);

        Assert.Equal(last, session.WeaponSet);
        Assert.Equal(last, again.WeaponSet);
        foreach (var s in new[] { session, again })
        {
            Assert.Equal(worn.Select(i => (i.InventoryId, i.TypeHash)).Order(), s.SavedItems.Select(i => (i.InventoryId, i.TypeHash)).Order());
            Assert.Empty(s.MainInventory);
            // The bow's 9 or the club's 10 for the hand in use.
            Assert.Equal(last == 1 ? 9 : 10, s.PlayerSkills.Single(k => k.Id == Poe2StartingSkills.PunchId).Stats!
                .Single(k => k.Key == Poe2StartingSkills.MainHandMaximumPhysicalDamage).Value);
        }
        Assert.Equal(Skills(session), Skills(again));
        // The hands, the look and the stats a swap to the last set sends are the same for both.
        Assert.Equal(SwappedAway(session, last), SwappedAway(again, last));
        var hands = last == 1 ? (BowType, NoWeapon) : (ClubType, ShieldType);
        Assert.Contains(again.EnterWorld(), m => m.SequenceEqual(Records(again, hands, (ClubType, ShieldType), (BowType, NoWeapon))));
    }

    static string[] Skills(InstanceSessionPoe2 s) => [.. s.PlayerSkills.OrderBy(k => k.Id).Select(k =>
        $"{k.Id:x} {k.EffectsPerLevelRow} {string.Join(",", (k.Stats ?? []).OrderBy(v => v.Key).Select(v => $"{v.Key}={v.Value}"))}")];

    // The messages of a swap to the other set and back. Without the skill list (0x66): the first one after a rejoin is
    // whole and the later ones are merges, so it depends on what the client has had. Skills compares what is in it.
    static string[] SwappedAway(InstanceSessionPoe2 s, byte active) =>
        [.. new[] { (byte)(1 - active), active }.SelectMany(set => s.Handle(Swap(set), 1))
            .Where(m => (m[0] << 8 | m[1]) != InstanceProtocolPoe2.SkillListId).Select(Convert.ToHexString)];

    [Fact]
    public void An_empty_set_two_is_the_bare_hand()
    {
        var session = InWorld();

        var reply = session.Handle(Swap(1), 0).ToList();

        Assert.Equal(Records(session, (InstanceSkillsPoe2.UnarmedType, NoWeapon), (ClubType, NoWeapon), (InstanceSkillsPoe2.UnarmedType, NoWeapon)), reply[1]);
        var punch = session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.PunchId);
        Assert.Equal(Poe2StartingSkills.PunchEffectsPerLevelRow, punch.EffectsPerLevelRow);
    }

    [Fact]
    public void Each_set_keeps_its_own_hands_together()
    {
        // A bow in set II leaves no room for a shield in set II, but set I's club still takes one.
        var session = InWorld(items: [Saved(Weapon1, WoodenClub), Saved(Weapon2, Bow), Saved(Main, Shield)]);
        session.Handle(PickUp(Main, IdOf(session, Shield)), 0);

        Assert.Empty(session.Handle(Place(Offhand2), 0));
        Assert.NotEmpty(session.Handle(Place(Offhand1), 0));
        Assert.Equal(Shield.Hash, session.Worn[Poe2Equipment.Offhand1Row].Single().Item.TypeHash);
    }

    [Fact]
    public void Only_the_active_sets_off_hand_counts_for_the_defences()
    {
        var session = InWorld(items: [Saved(Offhand2, Shield)]);
        Assert.Equal(Shield.Hash, session.Worn[Poe2Equipment.Offhand2Row].Single().Item.TypeHash);

        var swap = session.Handle(Swap(1), 0).ToList();

        // The base list and the two weapon-set lists, each with the same stats.
        var stats = swap.Where(m => m[0] == 0x01 && m[1] == 0xd3).ToList();
        Assert.Equal([0, 0x40, 0x41], stats.Select(m => m[13]));
        // armour 18 (key 0xeb, two-byte compact) only once the shield's set is the active one
        Assert.All(stats, m => Assert.Contains(Convert.ToHexString([0x80, (byte)Poe2CharacterStats.Armour, 18]), Convert.ToHexString(m)));
    }

    [Fact]
    public void The_set_two_items_and_the_active_set_are_saved_and_come_back()
    {
        var session = InWorld(items: [Saved(Weapon1, WoodenClub), Saved(Weapon2, Bow), Saved(Offhand2, Shield)], weaponSet: 1);

        Assert.Equal(1, session.WeaponSet);
        Assert.Contains(session.SavedItems, i => i.InventoryId == Weapon2 && i.TypeHash == Bow.Hash);
        // a bow and a shield do not go together: the shield goes back to the inventory
        Assert.Contains(session.SavedItems, i => i.InventoryId == Main && i.TypeHash == Shield.Hash);
        var enter = session.EnterWorld().ToList();
        Assert.Contains(enter, m => m.SequenceEqual(Records(session, (BowType, NoWeapon), (ClubType, NoWeapon), (BowType, NoWeapon))));
        // the main hand's values are the bow's
        Assert.Equal(9, session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.PunchId).Stats!
            .Single(s => s.Key == Poe2StartingSkills.MainHandMaximumPhysicalDamage).Value);
    }

    [Fact]
    public void The_player_blob_carries_the_active_set_after_the_stats()
    {
        var one = new PlayerObjectPoe2(200, 200, 58).Blob();
        var two = new PlayerObjectPoe2(200, 200, 58, WeaponSet: 1).Blob();

        Assert.Equal(one.Length, two.Length);
        var differ = Enumerable.Range(0, one.Length).Where(i => one[i] != two[i]).ToList();
        Assert.Single(differ);
        Assert.Equal(1, two[differ[0]]);
        // Positioned (2 + 17 bytes), then the stats' empty count: the set is the byte after it.
        Assert.Equal(2 + 17 + 1, differ[0]);
    }
}
