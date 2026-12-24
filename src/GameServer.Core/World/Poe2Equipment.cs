using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 player's equipment inventories and what may go in each (PORTING-POE2.md, wave 40). The rows are
/// Inventories.datc64's on Steam build 26744644 (dat.py): row (InventoryIdKey, visual slot = the u32 at row byte 23):
/// BodyArmour1 1 (1, 6), Weapon1 2 (2, 0), Offhand1 3 (3, 1), Helm1 4 (4, 8), Amulet1 5 (5, 17), Ring1 6 (6, 14),
/// Ring2 7 (6, 15), Gloves1 8 (7, 9), Boots1 9 (8, 10), Belt1 10 (9, 16); weapon set II (wave 48) Weapon2 14 (2, 2),
/// Offhand2 15 (3, 3). The server's inventory id is row + 1. The third set (Weapon3 79, Offhand3 80, given by stat
/// 0x433f) is not used.
/// </summary>
public static class Poe2Equipment
{
    public const byte BodyArmourRow = 1, Weapon1Row = 2, Offhand1Row = 3, HelmRow = 4, AmuletRow = 5, Ring1Row = 6,
        Ring2Row = 7, GlovesRow = 8, BootsRow = 9, BeltRow = 10, Weapon2Row = 14, Offhand2Row = 15;

    /// <summary>The weapon sets the server uses: 0 (I) and 1 (II), as the client numbers them (the Stats component's
    /// +0x168).</summary>
    public const byte WeaponSets = 2;

    /// <summary>The equipment rows, in Inventories order.</summary>
    public static readonly byte[] Rows = [BodyArmourRow, Weapon1Row, Offhand1Row, HelmRow, AmuletRow, Ring1Row, Ring2Row, GlovesRow,
        BootsRow, BeltRow, Weapon2Row, Offhand2Row];

    /// <summary>A weapon set's main hand row (0 = I, 1 = II).</summary>
    public static byte MainRow(byte set) => set == 1 ? Weapon2Row : Weapon1Row;

    /// <summary>A weapon set's off hand row (0 = I, 1 = II).</summary>
    public static byte OffRow(byte set) => set == 1 ? Offhand2Row : Offhand1Row;

    /// <summary>The weapon set a hand row belongs to, or null for any other row.</summary>
    public static byte? SetOf(byte row) => row switch
    {
        Weapon1Row or Offhand1Row => 0,
        Weapon2Row or Offhand2Row => 1,
        _ => null,
    };

    /// <summary>The model's visual slot of an equipment row (Inventories row byte 23; <see cref="Protocol.Login.CharacterPreviewPoe2"/>).
    /// Weapon set II has its own slots (2, 3), not the hands'.</summary>
    public static byte VisualSlot(byte row) => row switch
    {
        BodyArmourRow => 6, Weapon1Row => 0, Offhand1Row => 1, HelmRow => 8, AmuletRow => 17, Ring1Row => 14,
        Ring2Row => 15, GlovesRow => 9, BootsRow => 10, BeltRow => 16, Weapon2Row => 2, Offhand2Row => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(row), $"row {row} is not an equipment row"),
    };

    /// <summary>What an item is to the equipment: where it may go.</summary>
    public enum Kind { None, OneHandWeapon, TwoHandWeapon, Offhand, Quiver, BodyArmour, Helmet, Gloves, Boots, Ring, Amulet, Belt }

    // ItemClasses Ids (item-types.json "className") by kind.
    static readonly Dictionary<string, Kind> ByClass = new(StringComparer.Ordinal)
    {
        ["Claw"] = Kind.OneHandWeapon, ["Dagger"] = Kind.OneHandWeapon, ["Wand"] = Kind.OneHandWeapon,
        ["One Hand Sword"] = Kind.OneHandWeapon, ["One Hand Axe"] = Kind.OneHandWeapon, ["One Hand Mace"] = Kind.OneHandWeapon,
        ["Sceptre"] = Kind.OneHandWeapon, ["Spear"] = Kind.OneHandWeapon, ["Flail"] = Kind.OneHandWeapon,
        ["Bow"] = Kind.TwoHandWeapon, ["Staff"] = Kind.TwoHandWeapon, ["Two Hand Sword"] = Kind.TwoHandWeapon,
        ["Two Hand Axe"] = Kind.TwoHandWeapon, ["Two Hand Mace"] = Kind.TwoHandWeapon, ["Warstaff"] = Kind.TwoHandWeapon,
        ["Crossbow"] = Kind.TwoHandWeapon, ["Talisman"] = Kind.TwoHandWeapon,
        // 1.0.1's ItemClasses have TowerShield, CrestShield and Targe for the shields.
        ["TowerShield"] = Kind.Offhand, ["CrestShield"] = Kind.Offhand, ["Targe"] = Kind.Offhand,
        ["Shield"] = Kind.Offhand, ["Buckler"] = Kind.Offhand, ["Focus"] = Kind.Offhand, ["Quiver"] = Kind.Quiver,
        ["Body Armour"] = Kind.BodyArmour, ["Helmet"] = Kind.Helmet, ["Gloves"] = Kind.Gloves, ["Boots"] = Kind.Boots,
        ["Ring"] = Kind.Ring, ["Amulet"] = Kind.Amulet, ["Belt"] = Kind.Belt,
    };

    // The base's folder, for an item-types.json written before the generator gave every piece of equipment its class.
    static readonly Dictionary<string, string> ByFolder = new(StringComparer.Ordinal)
    {
        ["Claws"] = "Claw", ["Daggers"] = "Dagger", ["Wands"] = "Wand", ["OneHandSwords"] = "One Hand Sword",
        ["OneHandAxes"] = "One Hand Axe", ["OneHandMaces"] = "One Hand Mace", ["Sceptres"] = "Sceptre",
        ["OneHandSpears"] = "Spear", ["Flails"] = "Flail", ["Talisman"] = "Talisman", ["Bows"] = "Bow", ["Crossbows"] = "Crossbow",
        ["Staves"] = "Staff", ["TwoHandSwords"] = "Two Hand Sword", ["TwoHandAxes"] = "Two Hand Axe", ["TwoHandMaces"] = "Two Hand Mace",
        ["BodyArmours"] = "Body Armour", ["Helmets"] = "Helmet", ["Gloves"] = "Gloves", ["Boots"] = "Boots", ["Shields"] = "Shield",
        ["Focii"] = "Focus", ["Rings"] = "Ring", ["Amulets"] = "Amulet", ["Belts"] = "Belt", ["Quivers"] = "Quiver",
    };

    /// <summary>The item's kind: by its ItemClasses Id, else by its base's folder (Metadata/Items/Armours/Helmets/...);
    /// <see cref="Kind.None"/> for anything else (currency, gems, flasks, traps, hidden items).</summary>
    public static Kind KindOf(Poe2Items.ItemType type)
    {
        if (type.ClassName is { } name) return ByClass.GetValueOrDefault(name);
        if (!type.Id.StartsWith("Metadata/Items/", StringComparison.Ordinal)) return Kind.None;
        string[] parts = type.Id.Split('/');
        return parts.Length >= 2 && ByFolder.TryGetValue(parts[^2], out var klass) ? ByClass[klass] : Kind.None;
    }

    /// <summary>Whether the item goes in this equipment row: a weapon in the main hand, a shield, buckler, focus or
    /// quiver in the off hand, each armour piece and each piece of jewellery in its own (a ring in either ring row).
    /// Both weapon sets take the same. Dual wielding (a one-handed weapon in the off hand) is not allowed yet.</summary>
    public static bool Fits(Poe2Items.ItemType type, byte row) => (KindOf(type), row) switch
    {
        (Kind.OneHandWeapon or Kind.TwoHandWeapon, Weapon1Row or Weapon2Row) => true,
        (Kind.Offhand or Kind.Quiver, Offhand1Row or Offhand2Row) => true,
        (Kind.BodyArmour, BodyArmourRow) or (Kind.Helmet, HelmRow) or (Kind.Gloves, GlovesRow) or (Kind.Boots, BootsRow) => true,
        (Kind.Ring, Ring1Row or Ring2Row) or (Kind.Amulet, AmuletRow) or (Kind.Belt, BeltRow) => true,
        _ => false,
    };

    /// <summary>A quiver pairs only with a bow. Other off-hand items require a free hand.
    /// Either slot may be left empty while changing weapons.</summary>
    public static bool Together(Poe2Items.ItemType? main, Poe2Items.ItemType? off) =>
        main is null || off is null || (KindOf(off) == Kind.Quiver
            ? (main.ClassName ?? ClassOfFolder(main)) == "Bow"
            : KindOf(main) != Kind.TwoHandWeapon);

    static string? ClassOfFolder(Poe2Items.ItemType type) =>
        type.Id.Split('/') is { Length: >= 2 } parts ? ByFolder.GetValueOrDefault(parts[^2]) : null;

    /// <summary>The character screen reads each equipped item's base, then its saved unique name word for the
    /// item's own visual identity. Cosmetics are applied afterwards by <see cref="Poe2CosmeticLooks.DressPreview"/>.</summary>
    public static IReadOnlyList<VisibleItem> Preview(IEnumerable<Accounts.SavedItem>? items,
        IReadOnlyDictionary<uint, Poe2Items.ItemType> types, Poe2Uniques? uniques = null)
    {
        var preview = new List<VisibleItem>();
        foreach (var item in items ?? [])
        {
            if (item.InventoryId is 0 or > 256) continue;
            byte row = (byte)(item.InventoryId - 1);
            if (!Rows.Contains(row) || !types.TryGetValue(item.TypeHash, out var type) || !Fits(type, row)) continue;
            var look = Visible(type, row);
            if (item.Rarity == (byte)ItemRarity.Unique && item.Name is [uint word, ..]
                && uniques?.ByWord(word) is { VisualIdentity: ushort art } unique && art != 0
                && string.Equals(unique.Base, type.Id, StringComparison.OrdinalIgnoreCase))
                look = look with { VisualIdentity = art };
            preview.Add(look);
        }
        return preview;
    }

    /// <summary>How the model shows an equipped item: the row's visual slot, the item's look and stance, type =
    /// ItemClasses row + 1. An item without its class gives type 0, an empty record.</summary>
    public static VisibleItem Visible(Poe2Items.ItemType type, byte row) =>
        new(VisualSlot(row), type.VisualIdentity, type.Stance ?? 0xff, (byte)(type.ItemClass is int c ? c + 1 : 0));

    /// <summary>A hand's type for the Actor's weapon records (<see cref="InstanceSkillsPoe2.WeaponRecords"/>): the
    /// item's ItemClasses row + 1, <see cref="InstanceSkillsPoe2.NoWeaponType"/> for an empty hand or an item without
    /// its class.</summary>
    public static byte HandType(Poe2Items.ItemType? type) =>
        type?.ItemClass is int c ? (byte)(c + 1) : InstanceSkillsPoe2.NoWeaponType;

    /// <summary>The armour pieces' base defences summed (ArmourTypes; no mods or quality yet).</summary>
    public static (int Armour, int Evasion, int EnergyShield) Defences(IEnumerable<Poe2Items.ItemType> worn) =>
        worn.Aggregate((0, 0, 0), (sum, t) => t.Armour is { } a
            ? (sum.Item1 + a.Armour, sum.Item2 + a.Evasion, sum.Item3 + a.EnergyShield) : sum);
}
