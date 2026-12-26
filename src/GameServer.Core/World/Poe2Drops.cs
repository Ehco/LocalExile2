using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>Where a drop comes from: a monster's kill, a chest opened, a boss (a unique monster with drop protection).</summary>
public enum Poe2DropSource { Monster, Chest, Boss }

/// <summary>
/// What a drop is rolled for (<see cref="Poe2Drops.Roll"/>).
/// <para><paramref name="AreaLevel"/>: the area's level (the monster's level; in an act area they are the same). The item
/// level is it plus <paramref name="ItemLevelBonus"/>.</para>
/// <para><paramref name="ItemQuantity"/> and <paramref name="ItemRarity"/>: increased item quantity and rarity in percent,
/// everything summed (a magic monster's own +400 % / +25 %, the player's, a chest's). <see cref="Poe2Drops.ForMonster"/>
/// fills them for a kill.</para>
/// <para><paramref name="Rarity"/>: the monster's or chest's rarity; it decides the guarantees (a unique monster, a boss,
/// a rare chest: at least one rare item; a magic chest: at least one magic item) and that a boss drops no normal
/// gear.</para>
/// <para><paramref name="SourceId"/>: the monster's MonsterVarieties Id, and <paramref name="AreaId"/>: the WorldAreas Id
/// of the area it was killed in, for the uniques restricted to one source (<see cref="Poe2UniqueDrop.OnlyFrom"/>; wave 71).</para>
/// </summary>
public sealed record Poe2DropContext(int AreaLevel, MonsterRarity Rarity = MonsterRarity.Normal, int ItemQuantity = 0,
    int ItemRarity = 0, Poe2DropSource Source = Poe2DropSource.Monster, int ItemLevelBonus = 0, string? SourceId = null,
    string? AreaId = null)
{
    /// <summary>The killed monster's effectiveness (percent): more quantity of items, on top of <see cref="ItemQuantity"/>.</summary>
    public int Effectiveness { get; init; }

    /// <summary>The level the dropped items get (1–100).</summary>
    public int ItemLevel => Math.Clamp(AreaLevel + ItemLevelBonus, 1, 100);

    /// <summary>Increased chance (percent) for each item of a kill to be a waystone (<see cref="Poe2Waystones.MapRun.WaystoneChance"/>).</summary>
    public int WaystoneChance { get; init; }
}

/// <summary>The tables a drop is rolled from: the item types (data/poe2/item-types.json), the gems (gems.json; uncut
/// gems), the mods (mods.json; magic and rare gear) and the unique items (<see cref="Poe2UniquePool"/>). A missing table
/// only takes its own drops away.</summary>
public sealed record Poe2DropTables(IReadOnlyDictionary<string, Poe2Items.ItemType> Types, Poe2Gems? Gems = null, Poe2ModTable? Mods = null,
    Poe2UniquePool? Uniques = null);

/// <summary>A unique item that can drop (wave 71): its name, its base (BaseItemTypes Id), its weight among the uniques
/// (1 when no weight is known: neither poe2db nor the wiki publish one), the item level it needs, and the one source it
/// is restricted to (a MonsterVarieties or WorldAreas Id, as <paramref name="OnlyFromKind"/> says; null: the global pool,
/// any monster or chest).</summary>
public sealed record Poe2UniqueDrop(string Name, string BaseId, int Weight = 1, int DropLevel = 1, string? OnlyFrom = null,
    Poe2UniqueSourceKind OnlyFromKind = Poe2UniqueSourceKind.Monster);

/// <summary>What a restricted unique's source is: a monster (MonsterVarieties Id) or an area (WorldAreas Id: any monster
/// killed there).</summary>
public enum Poe2UniqueSourceKind { Monster, Area }

/// <summary>The one source a unique drops from. An empty <paramref name="Id"/> matches none.</summary>
public sealed record Poe2UniqueSource(Poe2UniqueSourceKind Kind, string Id);

/// <summary>The unique items the drops can give and how one is made (its mods are the unique's own, not in the client:
/// the builder belongs to the unique tables). <paramref name="Create"/> gets the entry, the item level and the generator
/// and returns the finished item (rarity Unique), or null when it cannot build it.</summary>
public sealed record Poe2UniquePool(IReadOnlyList<Poe2UniqueDrop> Drops, Func<Poe2UniqueDrop, int, Random, Item?> Create);

/// <summary>
/// PoE2 drops (PORTING-POE2.md, wave 67). The drop tables themselves are the official server's and not in the client; what
/// the client ships is used as it is (the bases' DropLevel, the uncut gems' tiers, the rarities' own item quantity, rarity
/// and item level mods, Rarity.datc64's mod counts), the rest is ours, from public knowledge, with its source in the
/// comments and in loot_notes / the wave:
/// <list type="number">
/// <item>how many items: <see cref="Poe2Items.DropChance"/> % × (1 + quantity / 100), the whole part always, the rest as a
/// chance (PoE1's rule: quantity is "more items");</item>
/// <item>each item's kind by <see cref="KindWeights"/> among the kinds that have something at the item level;</item>
/// <item>currency by <see cref="Currency"/> (the rarer orbs' weights × (1 + rarity / 100): PoE2's rarity makes currency
/// "rarer", 0.2.0g);</item>
/// <item>gear: a PoE2 base of a released class the item level reaches (<see cref="Poe2Items.IsGearBase"/>), each as likely,
/// magic / rare by <see cref="Poe2Currency.RollDropRarity"/> with the rarity;</item>
/// <item>gold piles apart (<see cref="RollGold"/>);</item>
/// <item>wave 71: a gear drop is a unique at <see cref="UniqueChance"/> when <see cref="Poe2DropTables.Uniques"/> has one
/// (<see cref="RollUnique"/>); runes, soul cores, jewels and waystones by their DropLevel from whatever the item types
/// hold (<see cref="Socketables"/>); an Act 1 boss also drops its quest item (<see cref="BossQuestItems"/>).</item>
/// </list>
/// </summary>
public static class Poe2Drops
{
    /// <summary>A kind of drop.</summary>
    public enum Kind { Gear, Currency, Flask, Charm, UncutSkill, UncutSupport, UncutSpirit, Rune, SoulCore, Jewel, Waystone }

    /// <summary>The share of each kind among a kill's items (ours; weights, in tenths of a percent). PoE2's share is
    /// server-side: these follow Act 1 play (mostly gear, a quarter currency, a few flasks, charms and uncut gems). A kind
    /// with nothing at the item level drops out of the pick, so runes (DropLevel 5+), jewels (20), soul cores (35) and
    /// waystones (58) only take their share where they exist (wave 71; their weights are ours, low confidence: runes a
    /// little rarer than charms, jewels and soul cores rarer still, waystones about one item in eighty in maps).</summary>
    public static readonly IReadOnlyDictionary<Kind, int> KindWeights = new Dictionary<Kind, int>
    {
        [Kind.Gear] = 630, [Kind.Currency] = 250, [Kind.Flask] = 50, [Kind.Charm] = 25,
        [Kind.UncutSkill] = 25, [Kind.UncutSupport] = 15, [Kind.UncutSpirit] = 5,
        [Kind.Rune] = 15, [Kind.SoulCore] = 4, [Kind.Jewel] = 6, [Kind.Waystone] = 12,
    };

    /// <summary>The chance (in hundredths of a percent, × (1 + rarity / 100)) that a gear drop is a unique when the unique
    /// pool has one (ours, low confidence: PoE2's is server-side; this gives about one unique in 400 gear items without
    /// rarity, and one in 25 from a unique boss's +1500 %).</summary>
    public const int UniqueChance = 25;

    /// <summary>The generic socketables and jewels a monster drops, by BaseItemTypes Id prefix under Metadata/Items/
    /// (wave 71, from BaseItemTypes: their DropLevel gates them). Left out as special sources, not the generic pool:
    /// the RuneSpecial / OlrothsLegacy / Warping / Convert runes, Ancient Runes, "Rune of X" and Warding Runes (league and
    /// boss content: their names and DropLevel 12–65 outside the tier ladder), the Masterwork Rune, the named "X's Soul Core
    /// of Y" (65), the idols, gazes, theses and the Diamond / Time-Lost / Timeless jewels.</summary>
    public static readonly IReadOnlyDictionary<Kind, Func<string, bool>> Socketables = new Dictionary<Kind, Func<string, bool>>
    {
        [Kind.Rune] = id => id.StartsWith("Metadata/Items/SoulCores/Rune", StringComparison.Ordinal) && GenericRune(id["Metadata/Items/SoulCores/Rune".Length..]),
        [Kind.SoulCore] = id => id.StartsWith("Metadata/Items/SoulCores/SoulCore", StringComparison.Ordinal)
            && !id.StartsWith("Metadata/Items/SoulCores/SoulCoreSpecial", StringComparison.Ordinal),
        [Kind.Jewel] = id => id is "Metadata/Items/Jewels/JewelStr" or "Metadata/Items/Jewels/JewelDex" or "Metadata/Items/Jewels/JewelInt",
        [Kind.Waystone] = id => id.StartsWith("Metadata/Items/Maps/MapKeyTier", StringComparison.Ordinal),
    };

    // The rune ladder: element / attribute / defence lines in Lesser, normal, Greater and Perfect (RuneFireLesser,
    // RuneFire, RuneFireGreater, RuneWard1Normal ...).
    static readonly string[] RuneLines = ["Fire", "Cold", "Lightning", "Enhance", "Life", "Mana", "LifeRecovery", "ManaRecovery",
        "Stun", "Accuracy", "Strength", "Dexterity", "Intelligence", "Physical", "Ward1", "Ward2"];

    static bool GenericRune(string rest)
    {
        foreach (var tier in new[] { "Lesser", "Greater", "Perfect", "Normal", "" })
            if (rest.EndsWith(tier, StringComparison.Ordinal) && RuneLines.Contains(rest[..^tier.Length])) return true;
        return false;
    }

    /// <summary>The quest item an Act 1 boss drops (wave 71), by MonsterVarieties Id: the QuestItems base each boss's kill
    /// gives (names and public knowledge; I3-drops.md has the confidence of each). It drops once: not while the character
    /// carries it (its held flag) or has used it.</summary>
    public static readonly IReadOnlyDictionary<string, string> BossQuestItems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Metadata/Monsters/Hags/UrchinHagBoss"] = "Metadata/Items/QuestItems/Gallows/Act1/CroneDrop",                       // Beira: Head of the Winter Wolf
        ["Metadata/Monsters/Gargoyle/GargoyleBoss/ManorGargoyleBoss"] = "Metadata/Items/QuestItems/Gallows/Act1/ManorGargoyleDrop", // Candlemass' Essence
        ["Metadata/Monsters/CrowBell/CrowBellBoss_"] = "Metadata/Items/QuestItems/Gallows/Act1/CrowbellSkillBook",          // Book of Specialisation
        ["Metadata/Monsters/VoodooKing/VoodooKingBoss2"] = "Metadata/Items/QuestItems/Gallows/Act1/SpiritDraught1",          // The King in the Mists: Gembloom Skull
        ["Metadata/Monsters/VoodooKing/VoodooKingBoss3"] = "Metadata/Items/QuestItems/Gallows/Act1/SpiritDraught1",
        ["Metadata/Monsters/WifeMonster/WifeMonster"] = "Metadata/Items/QuestItems/Gallows/Act1/GraveyardKey1",              // Asinia's Memorial Key Piece
        ["Metadata/Monsters/HusbandMonster/HusbandMonster"] = "Metadata/Items/QuestItems/Gallows/Act1/GraveyardKey2",        // Draven's Memorial Key Piece
        ["Metadata/Monsters/BitterGuy/BitterGuyBoss"] = "Metadata/Items/QuestItems/Gallows/Act1/RingOfTheCount",             // Count Lachlann's Ring
    };

    /// <summary>The boss quest item a kill of <paramref name="varietyId"/> drops, or null: none for the monster, the item
    /// type unknown, or <paramref name="alreadyHad"/> says the character has had it (carries it or used it).</summary>
    public static Item? BossQuestItem(IReadOnlyDictionary<string, Poe2Items.ItemType> types, string varietyId, Func<string, bool> alreadyHad) =>
        BossQuestItems.TryGetValue(varietyId, out var id) && types.TryGetValue(id, out var type) && !alreadyHad(id) ? Poe2Items.Create(type) : null;

    /// <summary>A currency drop: its BaseItemTypes Id, its weight, whether item rarity raises it (the "rare currency" of
    /// 0.2.0g), and the area level it needs beyond its own DropLevel (0: the DropLevel only).</summary>
    public sealed record CurrencyDrop(string Id, double Weight, bool Rare = false, int MinLevel = 0);

    const string C = "Metadata/Items/Currency/";

    /// <summary>
    /// The currency a monster drops and how often (ours: weights out of ~100 000 at an endgame level). The list is PoE2's
    /// generic currency (every one has a PoE2 drop level in BaseItemTypes; the PoE1 leftovers in the same folder, Orb of
    /// Alteration, Portal Scroll, Orb of Scouring, Chromatic Orb ..., are not dropped by PoE2). The order of the weights
    /// follows the public picture (the wiki's currency pages, trade prices): wisdom, shards, transmutation and
    /// augmentation common; regal and exalted about alike; chaos rarer; divine and annulment rare; mirror almost never.
    /// The gate is each orb's own DropLevel (Chaos Orb 12, Divine Orb 35, Greater orbs 46 / 72 ...).
    /// </summary>
    public static readonly IReadOnlyList<CurrencyDrop> Currency =
    [
        new(C + "CurrencyIdentification", 25000),                   // Scroll of Wisdom
        new(C + "CurrencyUpgradeToMagicShard", 20000),              // Transmutation Shard
        new(C + "CurrencyUpgradeToMagic", 12000),                   // Orb of Transmutation
        new(C + "CurrencyAddModToMagic", 10000),                    // Orb of Augmentation
        new(C + "CurrencyUpgradeMagicToRareShard", 5000),           // Regal Shard
        new(C + "CurrencyAddEquipmentSocketShard", 3000),           // Artificer's Shard
        new(C + "CurrencyUpgradeRandomlyShard", 2500),              // Chance Shard
        new(C + "CurrencyWeaponQuality", 4000),                     // Blacksmith's Whetstone
        new(C + "CurrencyArmourQuality", 4000),                     // Armourer's Scrap
        new(C + "CurrencyMagicQuality", 2000),                      // Arcanist's Etcher
        new(C + "CurrencyFlaskQuality", 1500),                      // Glassblower's Bauble
        new(C + "CurrencyUpgradeToMagic2", 3000),                   // Greater Orb of Transmutation (46)
        new(C + "CurrencyAddModToMagic2", 2500),                    // Greater Orb of Augmentation (46)
        new(C + "CurrencyUpgradeToMagic3", 1000),                   // Perfect Orb of Transmutation (72)
        new(C + "CurrencyAddModToMagic3", 800),                     // Perfect Orb of Augmentation (72)
        new(C + "CurrencyGemQuality", 600, true),                   // Gemcutter's Prism (12)
        new(C + "CurrencyUpgradeMagicToRare", 1500, true),          // Regal Orb (5)
        new(C + "CurrencyAddModToRare", 1500, true),                // Exalted Orb (5)
        new(C + "CurrencyUpgradeToRare", 800, true),                // Orb of Alchemy (5)
        new(C + "CurrencyAddEquipmentSocket", 800, true),           // Artificer's Orb (5)
        new(C + "CurrencyAddSkillGemSocket3", 600, true),           // Lesser Jeweller's Orb (25)
        new(C + "CurrencyAddSkillGemSocket4", 150, true),           // Greater Jeweller's Orb (45)
        new(C + "CurrencyAddSkillGemSocket5", 30, true),            // Perfect Jeweller's Orb (65)
        new(C + "CurrencyRerollRare", 400, true),                   // Chaos Orb (12)
        new(C + "CurrencyUpgradeRandomly", 250, true),              // Orb of Chance (12)
        new(C + "CurrencyCorrupt", 300, true),                      // Vaal Orb (35)
        new(C + "CurrencyRemoveMod", 40, true),                     // Orb of Annulment (35)
        new(C + "CurrencyModValues", 20, true),                     // Divine Orb (35)
        new(C + "CurrencyUpgradeMagicToRare2", 150, true),          // Greater Regal Orb (72)
        new(C + "CurrencyAddModToRare2", 150, true),                // Greater Exalted Orb (72)
        new(C + "CurrencyRerollRare2", 40, true),                   // Greater Chaos Orb (72)
        new(C + "CurrencyUpgradeMagicToRare3", 30, true),           // Perfect Regal Orb (79)
        new(C + "CurrencyAddModToRare3", 30, true),                 // Perfect Exalted Orb (79)
        new(C + "CurrencyRerollRare3", 8, true),                    // Perfect Chaos Orb (79)
        new(C + "CurrencyFractureRare", 5, true, MinLevel: 65),     // Fracturing Orb: DropLevel 1, an endgame drop
        new(C + "CurrencyHinekorasLock", 0.1, true),                // Hinekora's Lock (46)
        new(C + "CurrencyDuplicate", 0.02, true),                   // Mirror of Kalandra (35)
    ];

    /// <summary>A normal monster's chance (percent) to drop a gold pile (ours). The Gateway sets it from
    /// Game_POE2_GOLD_CHANCE.</summary>
    public static int GoldChance
    {
        get => Volatile.Read(ref _goldChance);
        set => Volatile.Write(ref _goldChance, Math.Clamp(value, 0, 100));
    }

    public const int DefaultGoldChance = 25;
    static int _goldChance = DefaultGoldChance;

    /// <summary>The chance (percent, × (1 + rarity / 100)) that a gold pile is "rare gold" and its size
    /// (<see cref="RareGoldMultiplier"/> ×): ours, after 0.2.0g's "rare gold" piles.</summary>
    public const int RareGoldChance = 4, RareGoldMultiplier = 5;

    /// <summary>The most items one roll gives (ours: a guard for Game_POE2_DROP_CHANCE=100 on a unique monster).</summary>
    public const int MaxItems = 40;

    /// <summary>The rarity's own mods (Mods MonsterMagic3–4 / MonsterRare3–4 / MonsterUnique3–4 and the
    /// monster_drop_higher_level_gear of MonsterRare10 / MonsterUnique8; data/poe2/monster-mods.json "innate"): item
    /// quantity, item rarity, item levels added. A rolled monster's own stats take their place
    /// (<see cref="ForMonster"/>).</summary>
    public static (int Quantity, int Rarity, int ItemLevels) RarityBonus(MonsterRarity rarity) => rarity switch
    {
        MonsterRarity.Magic => (400, 25, 0),
        MonsterRarity.Rare => (1980, 167, 1),
        MonsterRarity.Unique => (2400, 1500, 2),
        _ => (0, 0, 0),
    };

    /// <summary>A kill's context: the monster's level, its rarity and its rolled mods' item quantity, rarity and
    /// higher-level gear (or <see cref="RarityBonus"/> for its rarity when it has none), plus the player's own.</summary>
    public static Poe2DropContext ForMonster(int level, MonsterRarity rarity, Poe2MonsterRarity.Rolled? rolled = null,
        int playerQuantity = 0, int playerRarity = 0, string? varietyId = null)
    {
        var (quantity, itemRarity, levels) = rolled is { } r
            ? (r["monster_dropped_item_quantity_+%"], r["monster_dropped_item_rarity_+%"], r["monster_drop_higher_level_gear"])
            : RarityBonus(rarity);
        return new(level, rarity, quantity + playerQuantity, itemRarity + playerRarity,
            rarity == MonsterRarity.Unique ? Poe2DropSource.Boss : Poe2DropSource.Monster, levels, varietyId);
    }

    /// <summary>Every item the kill or chest drops, gold piles included, rolled on <paramref name="random"/>.</summary>
    public static IReadOnlyList<Item> Roll(Poe2DropTables tables, Poe2DropContext context, Random random)
    {
        var drops = new List<Item>();
        if (tables.Types.Count == 0) return drops;
        int level = context.ItemLevel;
        var minimum = MinimumGearRarity(context);
        int quantity = Poe2MonsterEffectiveness.ItemQuantity(context.ItemQuantity, context.Effectiveness);
        int count = Count(Poe2Items.DropChance, quantity, random);
        var kinds = KindWeights.Where(k => Available(tables, k.Key, level)).ToList();
        for (int i = 0; i < count && kinds.Count > 0; i++)
            if (RollKind(tables, Pick(kinds, random), context, minimum, random) is { } item) drops.Add(item);
        if (Guarantee(context) is { } guaranteed && !drops.Any(d => d.Rarity >= guaranteed)
            && RollGear(tables.Types, level, context.ItemRarity, random, tables.Mods, guaranteed) is { } extra && extra.Rarity >= guaranteed)
            drops.Add(extra);
        int piles = Count(GoldChance, quantity, random);
        for (int i = 0; i < piles; i++)
            if (RollGold(tables.Types, context.AreaLevel, context.ItemRarity, random) is { } gold) drops.Add(gold);
        // Last, so that every other roll of the kill stays as it is without them.
        int waystones = ExtraWaystones(kinds, count, context.WaystoneChance, random);
        for (int i = 0; i < waystones; i++)
            if (RollKind(tables, Kind.Waystone, context, minimum, random) is { } waystone) drops.Add(waystone);
        return drops;
    }

    /// <summary>A fixed number of items (a chest's own count, not a monster's quantity roll), the context's guaranteed
    /// rarity as <see cref="Roll"/> gives it, and gold piles each at <paramref name="goldPercent"/> % (at most
    /// <paramref name="goldPiles"/>).</summary>
    public static IReadOnlyList<Item> RollItems(Poe2DropTables tables, Poe2DropContext context, int count, double goldPercent,
        Random random, int goldPiles = 1)
    {
        var drops = new List<Item>();
        if (tables.Types.Count == 0) return drops;
        int level = context.ItemLevel;
        var minimum = MinimumGearRarity(context);
        var kinds = KindWeights.Where(k => Available(tables, k.Key, level)).ToList();
        for (int i = 0; i < count && kinds.Count > 0; i++)
            if (RollKind(tables, Pick(kinds, random), context, minimum, random) is { } item) drops.Add(item);
        if (Guarantee(context) is { } guaranteed && !drops.Any(d => d.Rarity >= guaranteed))
        {
            // The guarantee takes the place of a drop (the count is the chest's), not one more.
            int at = drops.FindIndex(d => d.Rarity < guaranteed);
            if (RollGear(tables.Types, level, context.ItemRarity, random, tables.Mods, guaranteed) is { } extra && extra.Rarity >= guaranteed)
            {
                if (at >= 0 && drops.Count >= count) drops[at] = extra; else drops.Add(extra);
            }
        }
        for (int i = 0; i < goldPiles; i++)
            if (random.NextDouble() * 100 < goldPercent && RollGold(tables.Types, context.AreaLevel, context.ItemRarity, random) is { } gold)
                drops.Add(gold);
        return drops;
    }

    /// <summary>How many: <paramref name="chance"/> % × (1 + quantity / 100), the whole part always, the fraction as a
    /// chance; at most <see cref="MaxItems"/>.</summary>
    public static int Count(int chance, int quantity, Random random)
    {
        double expected = chance / 100.0 * Math.Max(0, 1 + quantity / 100.0);
        int whole = (int)Math.Floor(expected);
        return Math.Min(MaxItems, whole + (random.NextDouble() < expected - whole ? 1 : 0));
    }

    // The waystones a kill of `count` items gives on top for an increased waystone chance: that much more of their share
    // of the items (never more than every item), the whole part always, the fraction as a chance. Nothing is drawn without
    // the increase, without items or where no waystone drops.
    static int ExtraWaystones(List<KeyValuePair<Kind, int>> kinds, int count, int chance, Random random)
    {
        int weight = kinds.Where(k => k.Key == Kind.Waystone).Sum(k => k.Value);
        if (chance <= 0 || count <= 0 || weight == 0) return 0;
        double share = weight / (double)kinds.Sum(k => k.Value);
        double expected = count * Math.Min(1 - share, share * chance / 100.0);
        int whole = (int)Math.Floor(expected);
        return Math.Min(MaxItems - count, whole + (random.NextDouble() < expected - whole ? 1 : 0));
    }

    // A boss drops no normal gear (0.2.0g: "Bosses no longer drop normal items").
    static ItemRarity MinimumGearRarity(Poe2DropContext c) =>
        c.Source == Poe2DropSource.Boss || (c.Source == Poe2DropSource.Monster && c.Rarity == MonsterRarity.Unique) ? ItemRarity.Magic : ItemRarity.Normal;

    // 0.2.0g: a unique boss and a rare chest or strongbox guarantee a rare item, a magic chest a magic one.
    static ItemRarity? Guarantee(Poe2DropContext c) => (c.Source, c.Rarity) switch
    {
        (_, MonsterRarity.Unique) or (Poe2DropSource.Boss, _) => ItemRarity.Rare,
        (Poe2DropSource.Chest, MonsterRarity.Rare) => ItemRarity.Rare,
        (Poe2DropSource.Chest, MonsterRarity.Magic) => ItemRarity.Magic,
        _ => null,
    };

    static Kind Pick(List<KeyValuePair<Kind, int>> kinds, Random random)
    {
        int pick = random.Next(kinds.Sum(k => k.Value));
        foreach (var (kind, weight) in kinds)
        {
            if (pick < weight) return kind;
            pick -= weight;
        }
        return kinds[^1].Key;
    }

    static bool Available(Poe2DropTables t, Kind kind, int level) => kind switch
    {
        Kind.Gear => GearBases(t.Types, level).Count > 0,
        Kind.Currency => CurrencyAt(t.Types, level).Count > 0,
        Kind.Flask => Flasks(t.Types, level, charm: false).Count > 0,
        Kind.Charm => Flasks(t.Types, level, charm: true).Count > 0,
        Kind.UncutSkill => UncutFor(t, Poe2Gems.SkillKind, level) is not null,
        Kind.UncutSupport => UncutFor(t, Poe2Gems.SupportKind, level) is not null,
        Kind.UncutSpirit => UncutFor(t, Poe2Gems.SpiritKind, level) is not null,
        Kind.Rune or Kind.SoulCore or Kind.Jewel or Kind.Waystone => SocketablesAt(t.Types, kind, level).Count > 0,
        _ => false,
    };

    static Item? RollKind(Poe2DropTables t, Kind kind, Poe2DropContext c, ItemRarity minimum, Random random) => kind switch
    {
        // No unique pool: nothing is drawn for it, so the rolls stay as before wave 71.
        Kind.Gear => (t.Uniques is { Drops.Count: > 0 } && random.NextDouble() * 10000 < UniqueChance * Math.Max(0, 1 + c.ItemRarity / 100.0)
                ? RollUnique(t, c.ItemLevel, random, c.SourceId, c.AreaId) : null)
            ?? RollGear(t.Types, c.ItemLevel, c.ItemRarity, random, t.Mods, minimum),
        Kind.Rune or Kind.SoulCore or Kind.Waystone => RollSocketable(t.Types, kind, c.ItemLevel, random),
        Kind.Jewel => RollJewel(t, c.ItemLevel, c.ItemRarity, random),
        Kind.Currency => RollCurrency(t.Types, c.ItemLevel, c.ItemRarity, random),
        Kind.Flask => RollFlask(t.Types, c.ItemLevel, c.ItemRarity, random, t.Mods, charm: false),
        Kind.Charm => RollFlask(t.Types, c.ItemLevel, c.ItemRarity, random, t.Mods, charm: true),
        Kind.UncutSkill => RollUncutGem(t, Poe2Gems.SkillKind, c.ItemLevel),
        Kind.UncutSupport => RollUncutGem(t, Poe2Gems.SupportKind, c.ItemLevel),
        Kind.UncutSpirit => RollUncutGem(t, Poe2Gems.SpiritKind, c.ItemLevel),
        _ => null,
    };

    // Loaded item tables are immutable. A new table gets its own pools and does not keep the old one alive.
    private sealed class GearPools(IReadOnlyDictionary<string, Poe2Items.ItemType> types)
    {
        private readonly Poe2Items.ItemType[] _all = [.. types.Values.Where(Poe2Items.IsGearBase).OrderBy(b => b.Row)];
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, IReadOnlyList<Poe2Items.ItemType>> _levels = new();

        private IReadOnlyList<Poe2Items.ItemType> Pool(int level) =>
            Array.AsReadOnly(_all.Where(b => b.DropLevel <= level).ToArray());

        public IReadOnlyList<Poe2Items.ItemType> At(int level) =>
            level > 100 ? Pool(level) : _levels.GetOrAdd(level, static (key, pools) => pools.Pool(key), this);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyDictionary<string, Poe2Items.ItemType>, GearPools> GearCache = new();

    /// <summary>The gear bases an item level reaches (DropLevel), in BaseItemTypes order.</summary>
    public static IReadOnlyList<Poe2Items.ItemType> GearBases(IReadOnlyDictionary<string, Poe2Items.ItemType> types, int itemLevel) =>
        GearCache.GetValue(types, static t => new GearPools(t)).At(Math.Max(1, itemLevel));

    /// <summary>A piece of gear: a base among <see cref="GearBases"/>, each as likely (ours: PoE2's base weights are
    /// server-side; PoE1's servers weigh bases alike), item level <paramref name="itemLevel"/>, its implicits rolled and,
    /// with a mod table, its rarity (<see cref="Poe2Currency.RollDropRarity"/>, at least <paramref name="minimum"/>).</summary>
    public static Item? RollGear(IReadOnlyDictionary<string, Poe2Items.ItemType> types, int itemLevel, int rarity, Random random,
        Poe2ModTable? mods = null, ItemRarity minimum = ItemRarity.Normal)
    {
        var bases = GearBases(types, itemLevel);
        if (bases.Count == 0) return null;
        var type = bases[random.Next(bases.Count)];
        var item = Poe2Items.Create(type, 1, random) with { ItemLevel = (byte)Math.Clamp(itemLevel, 1, 100), RequiredLevel = type.DropLevel };
        return mods is { Count: > 0 } ? Poe2Currency.RollDropRarity(item, type, mods, random, rarity, minimum) : item;
    }

    /// <summary>The currency an item level reaches: <see cref="Currency"/> rows the item types hold whose DropLevel (and
    /// MinLevel) it reaches.</summary>
    public static IReadOnlyList<(Poe2Items.ItemType Type, CurrencyDrop Drop)> CurrencyAt(IReadOnlyDictionary<string, Poe2Items.ItemType> types, int itemLevel) =>
        [.. Currency.Where(d => types.TryGetValue(d.Id, out var t) && t.DropLevel <= itemLevel && d.MinLevel <= itemLevel)
            .Select(d => (types[d.Id], d))];

    /// <summary>One currency item by <see cref="Currency"/>'s weights, the rare ones × (1 + rarity / 100).</summary>
    public static Item? RollCurrency(IReadOnlyDictionary<string, Poe2Items.ItemType> types, int itemLevel, int rarity, Random random)
    {
        var table = CurrencyAt(types, itemLevel);
        if (table.Count == 0) return null;
        double boost = Math.Max(0, 1 + rarity / 100.0);
        double Weight(CurrencyDrop d) => d.Weight * (d.Rare ? boost : 1);
        double pick = random.NextDouble() * table.Sum(e => Weight(e.Drop));
        foreach (var (type, drop) in table)
        {
            if (pick < Weight(drop)) return Poe2Items.Create(type);
            pick -= Weight(drop);
        }
        return Poe2Items.Create(table[^1].Type);
    }

    /// <summary>The life and mana flasks (FourFlaskLife / FourFlaskMana) or the charms (FourCharm) an item level reaches.</summary>
    public static IReadOnlyList<Poe2Items.ItemType> Flasks(IReadOnlyDictionary<string, Poe2Items.ItemType> types, int itemLevel, bool charm) =>
        [.. types.Values.Where(t => t.Id.StartsWith("Metadata/Items/Flasks/Four", StringComparison.Ordinal)
                && t.Id.Contains("Charm", StringComparison.Ordinal) == charm && t.DropLevel <= itemLevel)
            .OrderBy(t => t.Row)];

    /// <summary>A flask or charm, each base as likely, magic at times as gear is (never rare: PoE2 flasks and charms are
    /// normal or magic).</summary>
    public static Item? RollFlask(IReadOnlyDictionary<string, Poe2Items.ItemType> types, int itemLevel, int rarity, Random random,
        Poe2ModTable? mods, bool charm)
    {
        var bases = Flasks(types, itemLevel, charm);
        if (bases.Count == 0) return null;
        var type = bases[random.Next(bases.Count)];
        var item = (type.Flask is not null ? Poe2Items.CreateFlask(type) : Poe2Items.Create(type, 1, random))
            with { ItemLevel = (byte)Math.Clamp(itemLevel, 1, 100), RequiredLevel = type.DropLevel };
        return mods is { Count: > 0 } ? Poe2Currency.RollDropRarity(item, type, mods, random, rarity, ItemRarity.Normal, ItemRarity.Magic) : item;
    }

    /// <summary>The levels a tier past the end of the DropLevel curve needs more than the tier below (ours): the Skill
    /// and Spirit Gems of Level 15–20 all have DropLevel 62, so 16 needs 66, 17 70 ... 20 82, the curve's own step.</summary>
    public const int UncutTierStep = 4;

    /// <summary>The uncut gem of a kind for an item level: the highest tier it reaches, or null. A tier's level is its
    /// BaseItemTypes DropLevel (Uncut Skill Gem (Level 2) from 4, (Level 3) from 7 ... (Level 15) from 62; Support
    /// (Level 2) from 16; Spirit (Level 4) from 11); tiers sharing the last DropLevel follow <see cref="UncutTierStep"/>.</summary>
    public static Poe2Gems.Uncut? UncutFor(Poe2DropTables t, string kind, int itemLevel)
    {
        if (t.Gems is not { UncutGems.Count: > 0 } gems) return null;
        Poe2Gems.Uncut? best = null;
        int previous = int.MinValue, previousDrop = int.MinValue;
        foreach (var u in gems.UncutGems.Where(u => u.Kind == kind && u.Tier >= 1 && t.Types.ContainsKey(u.Id)).OrderBy(u => u.Tier))
        {
            int drop = t.Types[u.Id].DropLevel;
            int level = drop <= previousDrop ? previous + UncutTierStep : drop;
            (previous, previousDrop) = (level, drop);
            if (level <= itemLevel) best = u;
        }
        return best;
    }

    static Item? RollUncutGem(Poe2DropTables t, string kind, int itemLevel) =>
        UncutFor(t, kind, itemLevel) is { } uncut ? Poe2Items.Create(t.Types[uncut.Id]) : null;

    /// <summary>The runes, soul cores, jewels or waystones (<see cref="Socketables"/>) the item types hold whose DropLevel
    /// the item level reaches and whose components the server can write (the SoulCore component's data is not known yet,
    /// so runes and soul cores wait for it), in BaseItemTypes order.</summary>
    public static IReadOnlyList<Poe2Items.ItemType> SocketablesAt(IReadOnlyDictionary<string, Poe2Items.ItemType> types, Kind kind, int itemLevel) =>
        Socketables.TryGetValue(kind, out var match)
            ? [.. types.Values.Where(t => match(t.Id) && t.DropLevel <= Math.Max(1, itemLevel) && Item.CanSerialize(t.Components)).OrderBy(t => t.Row)]
            : [];

    /// <summary>One rune, soul core or waystone: each reachable base as likely (ours: the weights are server-side). A rune
    /// line's tiers share its odds, so a Lesser rune keeps dropping after the normal one is reachable, as in play.</summary>
    public static Item? RollSocketable(IReadOnlyDictionary<string, Poe2Items.ItemType> types, Kind kind, int itemLevel, Random random)
    {
        var bases = SocketablesAt(types, kind, itemLevel);
        if (bases.Count == 0) return null;
        var type = bases[random.Next(bases.Count)];
        var item = Poe2Items.Create(type, 1, random);
        return Poe2Items.IsGearBase(type) || type.Components.Contains("Mods") ? item with { ItemLevel = (byte)Math.Clamp(itemLevel, 1, 100) } : item;
    }

    /// <summary>A jewel (Ruby, Emerald, Sapphire): magic or rare, never normal (PoE2's jewels drop with mods, ours as in
    /// PoE1), its mods from the jewel domain of the mod table when the table has it.</summary>
    static Item? RollJewel(Poe2DropTables t, int itemLevel, int rarity, Random random)
    {
        var bases = SocketablesAt(t.Types, Kind.Jewel, itemLevel);
        if (bases.Count == 0) return null;
        var type = bases[random.Next(bases.Count)];
        var item = Poe2Items.Create(type, 1, random) with { ItemLevel = (byte)Math.Clamp(itemLevel, 1, 100) };
        return t.Mods is { Count: > 0 } mods ? Poe2Currency.RollDropRarity(item, type, mods, random, rarity, ItemRarity.Magic) : item;
    }

    /// <summary>The uniques a drop can be at an item level (wave 71): the pool's global entries whose base the item types
    /// hold and whose DropLevel the item level reaches, plus those restricted to the monster
    /// <paramref name="sourceId"/> or the area <paramref name="areaId"/>.</summary>
    public static IReadOnlyList<Poe2UniqueDrop> UniquesAt(Poe2DropTables t, int itemLevel, string? sourceId = null, string? areaId = null) =>
        t.Uniques is not { } pool ? []
            : [.. pool.Drops.Where(u => u.Weight > 0 && u.DropLevel <= itemLevel && t.Types.ContainsKey(u.BaseId)
                && (u.OnlyFrom is null || u.OnlyFrom.Length > 0 && string.Equals(u.OnlyFrom,
                    u.OnlyFromKind == Poe2UniqueSourceKind.Area ? areaId : sourceId, StringComparison.OrdinalIgnoreCase)))];

    /// <summary>A unique item by the entries' weights (<see cref="UniquesAt"/>), built by the pool; null with none.</summary>
    public static Item? RollUnique(Poe2DropTables t, int itemLevel, Random random, string? sourceId = null, string? areaId = null)
    {
        var drops = UniquesAt(t, itemLevel, sourceId, areaId);
        if (drops.Count == 0) return null;
        int pick = random.Next(drops.Sum(u => u.Weight));
        foreach (var u in drops)
        {
            if (pick < u.Weight) return t.Uniques!.Create(u, itemLevel, random);
            pick -= u.Weight;
        }
        return null;
    }

    /// <summary>The base size of a gold pile at an area level (ours): 2 + 0.6 × level + 0.012 × level² coins, about 3 at
    /// level 1, 14 at 15, 45 at 40 and 127 at 80.</summary>
    public static double GoldBase(int areaLevel)
    {
        int l = Math.Clamp(areaLevel, 1, 100);
        return 2 + 0.6 * l + 0.012 * l * l;
    }

    /// <summary>A gold pile, or null without the gold item type: <see cref="GoldBase"/> × 0.75–1.25 × (1 + rarity / 100),
    /// × <see cref="RareGoldMultiplier"/> as "rare gold".</summary>
    public static Item? RollGold(IReadOnlyDictionary<string, Poe2Items.ItemType> types, int areaLevel, int rarity, Random random)
    {
        if (!types.TryGetValue(Poe2Items.GoldCoin, out var gold)) return null;
        double boost = Math.Max(0, 1 + rarity / 100.0);
        double amount = GoldBase(areaLevel) * (0.75 + 0.5 * random.NextDouble()) * boost;
        if (random.NextDouble() * 100 < RareGoldChance * boost) amount *= RareGoldMultiplier;
        return Poe2Items.Create(gold, Math.Max(1, (int)Math.Round(amount)));
    }
}
