using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// What a PoE2 currency orb makes of the item it is used on (PORTING-POE2.md, wave 39). The rules are the orbs'
/// CurrencyItems descriptions:
/// <list type="bullet">
/// <item>Orb of Transmutation (transmute_to_magic): "Upgrades a Normal item to a Magic item with 1 modifier": a prefix or
/// a suffix, by weight among both;</item>
/// <item>Orb of Augmentation (add_mod_to_magic): "Augments a Magic item with a new random modifier"; "Magic items can
/// have up to two random modifiers": one prefix and one suffix.</item>
/// </list>
/// The mods come from <see cref="Poe2ModTable"/> for the item's tags and item level. The level requirement becomes the
/// highest of the base's and 80 % of each mod's level (PoE1's rule; PoE2's own is not checked).
/// </summary>
public static class Poe2Currency
{
    public const string OrbOfTransmutation = "Metadata/Items/Currency/CurrencyUpgradeToMagic";
    public const string OrbOfAugmentation = "Metadata/Items/Currency/CurrencyAddModToMagic";
    public const string ScrollOfWisdom = "Metadata/Items/Currency/CurrencyIdentification";

    /// <summary>A magic item's most prefixes and suffixes.</summary>
    public const int MagicAffixes = 1;

    /// <summary>The changed item, or null when the orb does nothing to it (nothing is then spent): an item without
    /// Mods, a corrupted or mirrored one, the wrong rarity, or no mod that fits.</summary>
    public static Item? Apply(string currency, Item target, Poe2Items.ItemType targetType, Poe2ModTable mods, Random random)
    {
        if (!target.Components.Contains("Mods") || target.Corrupted || target.Mirrored || mods.Count == 0) return null;
        // A Scroll of Wisdom identifies a magic or rare item; the orbs leave an unidentified item alone (as the game's).
        if (currency == ScrollOfWisdom) return Identify(target);
        if (!target.Identified) return null;
        return currency switch
        {
            OrbOfTransmutation => Transmute(target, targetType, mods, random),
            OrbOfAugmentation => Augment(target, targetType, mods, random),
            // The other currencies (wave 72): what changes the item in place; a copy or a destruction needs the session.
            _ => Poe2Crafting.Apply(currency, target, targetType, new(mods, random)) is { Kind: Poe2Crafting.OutcomeKind.Changed } o ? o.Item : null,
        };
    }

    /// <summary>The item identified, or null when there is nothing to identify (identified already, or normal): a Scroll
    /// of Wisdom's effect and an NPC's IdentifyItems().</summary>
    public static Item? Identify(Item target) =>
        target.Identified || target.Rarity == ItemRarity.Normal ? null : target with { Identified = true };

    /// <summary>Normal → magic with one mod (prefix or suffix).</summary>
    public static Item? Transmute(Item target, Poe2Items.ItemType type, Poe2ModTable mods, Random random)
    {
        if (target.Rarity != ItemRarity.Normal) return null;
        var mod = mods.Roll(Tags(type), target.ItemLevel, null, Explicit(target), random);
        return mod is null ? null : WithMods(target, type, mods, ItemRarity.Magic, [.. target.Mods, mod]);
    }

    /// <summary>Magic with an open prefix or suffix → one more mod of an open kind.</summary>
    public static Item? Augment(Item target, Poe2Items.ItemType type, Poe2ModTable mods, Random random)
    {
        if (target.Rarity != ItemRarity.Magic) return null;
        var mod = RollOpen(target, type, mods, random);
        return mod is null ? null : WithMods(target, type, mods, ItemRarity.Magic, [.. target.Mods, mod]);
    }

    /// <summary>A rare item's most prefixes and suffixes (PoE2's, as PoE1's: three of each).</summary>
    public const int RareAffixes = 3;

    /// <summary>The implicit stats that move an item's affix limits (the Penumbra Ring's +2 prefixes, -2 suffixes).</summary>
    public const string PrefixesAllowed = "local_maximum_prefixes_allowed_+", SuffixesAllowed = "local_maximum_suffixes_allowed_+";

    /// <summary>The most prefixes and suffixes an item of the rarity may have: <see cref="MagicAffixes"/> or
    /// <see cref="RareAffixes"/> each, moved by its implicits' <see cref="PrefixesAllowed"/> / <see cref="SuffixesAllowed"/>
    /// (never below 0).</summary>
    public static (int Prefixes, int Suffixes) AffixLimits(Item item, Poe2Items.ItemType type, ItemRarity rarity)
    {
        int limit = Poe2ModTable.BaseAffixLimit(type, rarity);
        int prefixes = limit, suffixes = limit;
        foreach (var mod in item.Mods.Where(m => m.Section == ModSection.Implicit))
            if (type.Implicits?.FirstOrDefault(i => i.Hash == mod.Hash) is { } row)
                foreach (var (stat, value) in row.Stats.Zip(mod.Values))
                {
                    if (stat.Id == PrefixesAllowed) prefixes += value;
                    else if (stat.Id == SuffixesAllowed) suffixes += value;
                }
        return (Math.Max(0, prefixes), Math.Max(0, suffixes));
    }

    // One more explicit mod of a kind still open under the item's rarity's limits (either when both are), or null.
    static ItemMod? RollOpen(Item target, Poe2Items.ItemType type, Poe2ModTable mods, Random random)
    {
        var have = Explicit(target).ToList();
        var (maxPrefixes, maxSuffixes) = AffixLimits(target, type, target.Rarity);
        int prefixes = have.Count(m => mods.KindOf(m) == Poe2ModTable.Prefix), suffixes = have.Count(m => mods.KindOf(m) == Poe2ModTable.Suffix);
        string? kind = (prefixes < maxPrefixes, suffixes < maxSuffixes) switch
        {
            (true, true) => null,
            (true, false) => Poe2ModTable.Prefix,
            (false, true) => Poe2ModTable.Suffix,
            _ => "",
        };
        return kind == "" ? null : mods.Roll(Tags(type), target.ItemLevel, kind, have, random);
    }

    /// <summary>The chances (percent, ours: PoE2's drop rarity is server side) that a dropped piece of equipment from a
    /// monster without item rarity is rare or magic; the rest are normal. Item rarity multiplies both
    /// (<see cref="DropRarityChances"/>).</summary>
    public const int RareDropChance = 6, MagicDropChance = 24;

    /// <summary>A rare drop's explicit mod count, Rarity.datc64's Rare MinMods–MaxMods (4–6; the Orb of Alchemy's "4
    /// modifiers" agrees), by weight 7 : 4 : 1 (PoE1's chaos and alchemy odds; PoE2's are not known). A magic drop has
    /// Rarity's Magic 1–2, as likely.</summary>
    public static readonly IReadOnlyList<(int Mods, int Weight)> RareModCounts = [(4, 7), (5, 4), (6, 1)];

    /// <summary>The percent chances (normal, magic, rare) of a gear drop with <paramref name="rarity"/> % increased item
    /// rarity: magic and rare × (1 + rarity / 100) (PoE1's rule, which PoE2 keeps: "+100 % rarity, twice the magic and
    /// rare items"), rare first, normal what is left; below <paramref name="minimum"/> moves up to it, above
    /// <paramref name="maximum"/> down to it.</summary>
    public static (double Normal, double Magic, double Rare) DropRarityChances(int rarity, ItemRarity minimum = ItemRarity.Normal,
        ItemRarity maximum = ItemRarity.Rare)
    {
        double boost = Math.Max(0, 1 + rarity / 100.0);
        double rare = Math.Min(100, RareDropChance * boost), magic = Math.Min(100 - rare, MagicDropChance * boost), normal = 100 - rare - magic;
        if (maximum < ItemRarity.Rare) (magic, rare) = (magic + rare, 0);
        if (maximum < ItemRarity.Magic) (normal, magic) = (normal + magic, 0);
        if (minimum >= ItemRarity.Rare) (rare, magic, normal) = (rare + magic + normal, 0, 0);
        else if (minimum >= ItemRarity.Magic) (magic, normal) = (magic + normal, 0);
        return (normal, magic, rare);
    }

    /// <summary>A dropped piece of equipment's rarity and mods (waves 42, 67): by <see cref="DropRarityChances"/> rare with
    /// <see cref="RareModCounts"/> mods and a name (<see cref="Poe2ModTable.RareName"/>), magic with 1–2, each mod rolled
    /// as the orbs roll them (<see cref="Poe2ModTable.Roll"/>, an open kind within <see cref="AffixLimits"/>). An item no
    /// mod fits stays normal; one that gets fewer mods than drawn keeps the ones it got.</summary>
    public static Item RollDropRarity(Item item, Poe2Items.ItemType type, Poe2ModTable mods, Random random, int itemRarity = 0,
        ItemRarity minimum = ItemRarity.Normal, ItemRarity maximum = ItemRarity.Rare)
    {
        if (!item.Components.Contains("Mods") || item.Rarity != ItemRarity.Normal || mods.Count == 0) return item;
        var (_, magicChance, rareChance) = DropRarityChances(itemRarity, minimum, maximum);
        double roll = random.NextDouble() * 100;
        var (rarity, count) = roll < rareChance ? (ItemRarity.Rare, RareMods(random))
            : roll < rareChance + magicChance ? (ItemRarity.Magic, random.Next(1, 3)) : (ItemRarity.Normal, 0);
        if (count == 0) return item;
        var rolled = item with { Rarity = rarity };
        int added = 0;
        for (; added < count && RollOpen(rolled, type, mods, random) is { } mod; added++)
            rolled = rolled with { Mods = [.. rolled.Mods, mod] };
        if (added == 0) return item;
        // Magic and rare drops come unidentified, as the game's: a Scroll of Wisdom shows their mods (live 2026-11-29).
        rolled = WithMods(rolled, type, mods, rarity, rolled.Mods) with { Identified = false };
        return rarity == ItemRarity.Rare ? rolled with { NameWords = mods.RareName(Tags(type), random) } : rolled;
    }

    static int RareMods(Random random)
    {
        int pick = random.Next(RareModCounts.Sum(c => c.Weight));
        foreach (var (count, weight) in RareModCounts)
        {
            if (pick < weight) return count;
            pick -= weight;
        }
        return RareModCounts[^1].Mods;
    }

    static IReadOnlyCollection<string> Tags(Poe2Items.ItemType type) => type.Tags is { } t ? t.ToHashSet() : ["default"];

    static IEnumerable<ItemMod> Explicit(Item item) => item.Mods.Where(m => m.Section == ModSection.Explicit);

    static Item WithMods(Item target, Poe2Items.ItemType type, Poe2ModTable mods, ItemRarity rarity, IReadOnlyList<ItemMod> all) =>
        target with
        {
            Rarity = rarity, Identified = true, Mods = all,
            RequiredLevel = RequiredLevel(target.RequiredLevel ?? type.DropLevel, mods, all),
        };

    /// <summary>The stat a weapon's mods raise its own spell's damage by (Apprentice's, "spell_damage_+%").</summary>
    public const string SpellDamageIncrease = "spell_damage_+%";

    /// <summary>A weapon's granted spell (the wand's Chaos Bolt) with the weapon's increased spell damage: its explicit
    /// mods' <see cref="SpellDamageIncrease"/> summed, each damage scaled by 100 + that, in percent. Only this stat is
    /// counted (ours: the rest of PoE2's damage calculation is not modelled).</summary>
    public static AttackPoe2 WithWeaponMods(AttackPoe2 spell, Item weapon, Poe2ModTable mods)
    {
        int increase = 0;
        foreach (var mod in weapon.Mods.Where(m => m.Section == ModSection.Explicit))
            if (mods.ByHash(mod.Hash) is { } row)
                increase += row.Stats.Zip(mod.Values).Where(s => s.First.Id == SpellDamageIncrease).Sum(s => s.Second);
        if (increase == 0) return spell;
        int scale(int damage) => Math.Max(0, damage * (100 + increase) / 100);
        return spell with { MinimumDamage = scale(spell.MinimumDamage), MaximumDamage = scale(spell.MaximumDamage) };
    }

    /// <summary>The item stats the character sheet folds into its numbers (<see cref="Poe2CharacterStats.For"/>), by the
    /// Stats Id the sheet takes: an item's "additional_strength" is the sheet's flat strength, as a passive's
    /// "base_strength". The rest of a mod's stats are not counted yet (damage, accuracy ...).</summary>
    public static readonly IReadOnlyDictionary<string, string> SheetStats = new Dictionary<string, string>
    {
        ["additional_strength"] = "base_strength", ["additional_dexterity"] = "base_dexterity",
        ["additional_intelligence"] = "base_intelligence", ["additional_all_attributes"] = "additional_all_attributes",
        ["base_maximum_life"] = "base_maximum_life", ["maximum_life_+%"] = "maximum_life_+%",
        ["base_maximum_mana"] = "base_maximum_mana", ["maximum_mana_+%"] = "maximum_mana_+%",
        ["base_maximum_energy_shield"] = "base_maximum_energy_shield", ["maximum_energy_shield_+%"] = "maximum_energy_shield_+%",
        ["base_movement_velocity_+%"] = "base_movement_velocity_+%",
        ["base_fire_damage_resistance_%"] = "base_fire_damage_resistance_%",
        ["base_cold_damage_resistance_%"] = "base_cold_damage_resistance_%",
        ["base_lightning_damage_resistance_%"] = "base_lightning_damage_resistance_%",
        ["base_chaos_damage_resistance_%"] = "base_chaos_damage_resistance_%",
        ["base_resist_all_elements_%"] = "base_resist_all_elements_%",
        ["base_maximum_fire_damage_resistance_%"] = "base_maximum_fire_damage_resistance_%",
        ["base_maximum_cold_damage_resistance_%"] = "base_maximum_cold_damage_resistance_%",
        ["base_maximum_lightning_damage_resistance_%"] = "base_maximum_lightning_damage_resistance_%",
        ["base_maximum_chaos_damage_resistance_%"] = "base_maximum_chaos_damage_resistance_%",
        ["additional_maximum_all_resistances_%"] = "additional_maximum_all_resistances_%",
        ["additional_maximum_all_elemental_resistances_%"] = "additional_maximum_all_elemental_resistances_%",
    };

    /// <summary>A worn item's <see cref="SheetStats"/> (wave 42): its implicits' (the type's rows) and explicits' (the
    /// mod table's), as (sheet Stats Id, value).</summary>
    public static IEnumerable<(string Id, int Value)> SheetModifiers(Item item, Poe2Items.ItemType type, Poe2ModTable mods)
    {
        foreach (var mod in item.Mods)
        {
            IEnumerable<string>? ids = mod.Section switch
            {
                ModSection.Implicit => type.Implicits?.FirstOrDefault(i => i.Hash == mod.Hash)?.Stats.Select(s => s.Id),
                ModSection.Explicit => mods.ByHash(mod.Hash)?.Stats.Select(s => s.Id),
                _ => null,
            };
            foreach (var (id, value) in (ids ?? []).Zip(mod.Values))
                if (SheetStats.TryGetValue(id, out var sheetId)) yield return (sheetId, value);
        }
    }

    // An armour piece's own defences from its local mods: the flat ones add to the base, then the increased ones (each
    // naming the defences it raises) multiply it, as the tooltip shows. Live 2026-11-29 an orb's +25 armour and 15 %
    // energy shield showed on the item but not in the character sheet.
    static readonly Dictionary<string, int> LocalFlat = new(StringComparer.Ordinal)
    {
        ["local_base_physical_damage_reduction_rating"] = 0, ["local_base_evasion_rating"] = 1, ["local_energy_shield"] = 2,
    };

    static readonly Dictionary<string, int[]> LocalIncreased = new(StringComparer.Ordinal)
    {
        ["local_physical_damage_reduction_rating_+%"] = [0], ["local_evasion_rating_+%"] = [1], ["local_energy_shield_+%"] = [2],
        ["local_armour_and_evasion_+%"] = [0, 1], ["local_armour_and_energy_shield_+%"] = [0, 2],
        ["local_evasion_and_energy_shield_+%"] = [1, 2], ["local_armour_and_evasion_and_energy_shield_+%"] = [0, 1, 2],
    };

    /// <summary>A worn item's armour, evasion and energy shield: its base (ArmourTypes) with its local mods applied.</summary>
    public static (int Armour, int Evasion, int EnergyShield) LocalDefences(Item item, Poe2Items.ItemType type, Poe2ModTable? mods)
    {
        if (type.Armour is not { } a) return (0, 0, 0);
        int[] flat = [a.Armour, a.Evasion, a.EnergyShield], increased = [0, 0, 0];
        foreach (var mod in item.Mods)
        {
            IEnumerable<string>? ids = mod.Section switch
            {
                ModSection.Implicit => type.Implicits?.FirstOrDefault(i => i.Hash == mod.Hash)?.Stats.Select(s => s.Id),
                ModSection.Explicit => mods?.ByHash(mod.Hash)?.Stats.Select(s => s.Id),
                _ => null,
            };
            foreach (var (id, value) in (ids ?? []).Zip(mod.Values))
            {
                if (LocalFlat.TryGetValue(id, out int f)) flat[f] += value;
                else if (LocalIncreased.TryGetValue(id, out var which)) foreach (int w in which) increased[w] += value;
            }
        }
        int Final(int i) => flat[i] * (100 + increased[i]) / 100;
        return (Final(0), Final(1), Final(2));
    }

    /// <summary>The highest of the base's requirement and 80 % (rounded down) of each explicit mod's level.</summary>
    public static int RequiredLevel(int baseLevel, Poe2ModTable mods, IEnumerable<ItemMod> all) =>
        all.Where(m => m.Section == ModSection.Explicit).Select(m => mods.ByHash(m.Hash)?.Level ?? 0)
            .Select(level => level * 4 / 5).Append(baseLevel).Max();
}
