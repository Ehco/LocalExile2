using System.Runtime.CompilerServices;

namespace GameServer.Core.World;

/// <summary>
/// The equipment bases of the general drop pool: what any monster, chest, vendor or gamble of the right level may give.
/// BaseItemTypes has no "does not drop" column, so the rule reads what the data does have (the class, the unsellable flag,
/// the tags, and GGG's own names in the Id) and <see cref="NotDropped"/> names the few bases nothing in the data gives away.
/// A base left out here still exists: its unique still drops (<see cref="Poe2Uniques"/>), quests still give it, and an
/// item a character owns is not touched.
/// </summary>
public static class Poe2DropBases
{
    /// <summary>The weapon classes 1.0 has bases for but has not released: UniqueStashTypes has them disabled (Claw, Axe,
    /// Flail, the two-handed axe). It released the swords and the daggers (1.0.0 patch notes). It released the traps too,
    /// but this server has no equipment slot or attack for one (<see cref="Poe2Equipment.KindOf"/>), so they stay out.</summary>
    static readonly HashSet<string> Unreleased = new(StringComparer.Ordinal) { "Claw", "One Hand Axe", "Two Hand Axe", "Flail" };

    /// <summary>Words in a base's file name that say where it comes from instead of the general pool.</summary>
    static readonly string[] SpecialNames =
    [
        "Unique",      // a unique's own base (FourRingUnique...: Scarlet Pendant, Ancient Mail)
        "Demigod",     // the event prizes ("Golden Plate")
        "Cruel",       // the Cruel difficulty's tier: 0.3.0 removed the difficulty; 82 of them are on 1.0's removed base types
        "Verisium",    // made at the Verisium Anvil; the Runeforged Morning Star lacks the "runeforged" tag
        "Lake",        // the Fractured Lake's Fragmented Mirror: ±1/±2 prefixes and suffixes (KeywordPopups "Fragmented Mirror")
        "Delirium",    // the Loathsome Mire's altar: Twisted and Distorted Amulet (fewer affixes, two instilled notables)
        "Breach",      // Breach monsters and the Genesis Tree: Breach Ring
        "Vampire",     // 1.0.1's Bloodbound Rogues: Enriched Crimson and Bloodstone Amulet
    ];

    /// <summary>Bases with an ordinary file name that do not drop, by the last part of the Id. "Not seen in game" and "only
    /// obtainable as" are vaal.tools' item database (1.0.1), and NeverSink's 1.0.3 item filter has none of the former; "removed"
    /// is GGG's 1.0.0 patch notes and item filter information. Acrid Wand is not here: vaal.tools has it as a unique's base,
    /// the filter as an ordinary one.</summary>
    static readonly HashSet<string> NotDropped = new(StringComparer.Ordinal)
    {
        "FourAmulet11",                    // Pearlescent Amulet: reforged from Jade, Lapis and Amber, or a quest's reward
        "FourRing12",                      // Abyssal Signet: only as Grip of Kulemak
        "FourRing13a", "FourRing13b", "FourRing13c",   // Two-Stone Ring: only as Berek's rings
        "FourOneHandMace14",               // Kalguuran Forgehammer: only as Serle's Grit
        "FourTwoHandSword17",              // the second, bejewelled Montante (no gold price)
        "FourCharm13",                     // Cleansing Charm: not seen in game (no gold price)
        "FourCrossbow3Endgame",            // Stout Crossbow: removed
        "FourBodyStrDex4aEndgame", "FourBodyStrDex4bEndgame", "FourBodyStrDex4cEndgame",   // Shrouded Mail: removed
        // Never finished: not seen in game, and most still grant the first base's skill (Chaos Bolt, Firebolt, Skeletal Warriors).
        "FourWand8", "FourWand10", "FourWand11", "FourWand12",        // Offering, Torture, Critical, Primordial
        "FourStaff9", "FourStaff13",                                 // Icicle, Dark
        "FourSceptre3", "FourSceptre5", "FourSceptre7", "FourSceptre9", "FourSceptre11", "FourSceptre13",   // Lupine, Ochre,
                                                                     // Devouring, Devotional, Aromatic, Hallowed
        "FourStaff14",                     // Ravenous Staff: only as a unique
    };

    // The pool of each item table, made once.
    static readonly ConditionalWeakTable<IReadOnlyDictionary<string, Poe2Items.ItemType>, List<Poe2Items.ItemType>> Cache = new();

    /// <summary>Every equipment base of the pool, in BaseItemTypes order.</summary>
    public static IReadOnlyList<Poe2Items.ItemType> All(IReadOnlyDictionary<string, Poe2Items.ItemType> types) =>
        Cache.GetValue(types, t => [.. t.Values.Where(IsEquipment).OrderBy(b => b.Row)]);

    /// <summary>Whether the pool has this piece of equipment: one the server can equip, of PoE2's own bases (the file names
    /// start with "Four", the talismans' with "Talisman"; the rest are PoE1's, dev items and skill-made ones), of a released
    /// class, sellable (not the gamble placeholders or the ascendancy's gloves), not made at the Verisium Anvil and from no
    /// special source (<see cref="IsSpecial"/>).</summary>
    public static bool IsEquipment(Poe2Items.ItemType type) =>
        Poe2Equipment.KindOf(type) != Poe2Equipment.Kind.None
        && (FileName(type).StartsWith("Four", StringComparison.Ordinal) || FileName(type).StartsWith("Talisman", StringComparison.Ordinal))
        && !type.Unsellable && !type.Id.EndsWith("Gamble", StringComparison.Ordinal) && !Poe2Items.IsRuneforged(type)
        && (type.ClassName is null || !Unreleased.Contains(type.ClassName)) && !IsSpecial(type);

    /// <summary>Whether a base (equipment, flask or charm) comes only from a special source, only as a unique, or no longer
    /// at all.</summary>
    public static bool IsSpecial(Poe2Items.ItemType type)
    {
        string name = FileName(type);
        return NotDropped.Contains(name) || SpecialNames.Any(word => name.Contains(word, StringComparison.Ordinal))
            || name.EndsWith("Base", StringComparison.Ordinal)            // "Ring" and "Garment": blank bases of uniques
            || IsGenesisTree(name)
            // Armour of all three attributes: the Genesis Tree's Grasping Mail (for 60 Breach Rings), Atziri's Sacrificial Regalia, the Grand set of uniques.
            || type.Tags?.Contains("str_dex_int_armour") == true;
    }

    // The jewellery birthed at the Genesis Tree has its own series: FourRingB1-6, FourBeltB1-4, FourAmuletB1a-c and B2
    // (Lament -1 prefix, Portent -1 suffix, Absent both). BrequelCraftingItems and the client's "Birthed Items have ...".
    static bool IsGenesisTree(string name) =>
        new[] { "FourRingB", "FourBeltB", "FourAmuletB" }.Any(series =>
            name.Length > series.Length && name.StartsWith(series, StringComparison.Ordinal) && char.IsAsciiDigit(name[series.Length]));

    static string FileName(Poe2Items.ItemType type) => type.Id[(type.Id.LastIndexOf('/') + 1)..];
}
