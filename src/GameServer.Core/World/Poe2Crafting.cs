using System.Runtime.CompilerServices;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// Every PoE2 crafting item the server applies to another item (PORTING-POE2.md, wave 72): the orbs and their Greater /
/// Perfect tiers, the quality currencies, Artificer's and Jeweller's Orbs, essences, runes and soul cores into augment
/// sockets, and the omens that bend the next orb. The rules are the CurrencyItems descriptions of build 26744644 (quoted
/// per method), TieredCurrency's minimum modifier levels and the Essences / SoulCores tables
/// (<see cref="Poe2CraftingData"/>); where the data says nothing the choice is marked "ours" or "unconfirmed".
/// <para>Wave 39's Transmutation, Augmentation and Scroll of Wisdom stay in <see cref="Poe2Currency"/>; everything goes
/// through <see cref="Apply"/>. A null outcome means the item refuses the currency: nothing is spent.</para>
/// <para>Seam for wave 69 (I1's roll API): <see cref="RollOne"/> filters <see cref="Poe2ModTable.Candidates"/> itself
/// (minimum level, kind, omen filters); once <c>ModRollOptions</c> is in, it can pass them instead.</para>
/// </summary>
public static class Poe2Crafting
{
    const string C = "Metadata/Items/Currency/";
    public const string RegalOrb = C + "CurrencyUpgradeMagicToRare", ExaltedOrb = C + "CurrencyAddModToRare", ChaosOrb = C + "CurrencyRerollRare",
        OrbOfAlchemy = C + "CurrencyUpgradeToRare", OrbOfAlteration = C + "CurrencyRerollMagic", OrbOfScouring = C + "CurrencyConvertToNormal",
        OrbOfAnnulment = C + "CurrencyRemoveMod", DivineOrb = C + "CurrencyModValues", BlessedOrb = C + "CurrencyRerollImplicit",
        SacredOrb = C + "CurrencyRerollDefences", VaalOrb = C + "CurrencyCorrupt", OrbOfChance = C + "CurrencyUpgradeRandomly",
        FracturingOrb = C + "CurrencyFractureRare", MirrorOfKalandra = C + "CurrencyDuplicate", HinekorasLock = C + "CurrencyHinekorasLock",
        ArtificersOrb = C + "CurrencyAddEquipmentSocket", BlacksmithsWhetstone = C + "CurrencyWeaponQuality", ArmourersScrap = C + "CurrencyArmourQuality",
        ArcanistsEtcher = C + "CurrencyMagicQuality", GlassblowersBauble = C + "CurrencyFlaskQuality", GemcuttersPrism = C + "CurrencyGemQuality",
        LesserJewellersOrb = C + "CurrencyAddSkillGemSocket3", GreaterJewellersOrb = C + "CurrencyAddSkillGemSocket4",
        PerfectJewellersOrb = C + "CurrencyAddSkillGemSocket5";

    /// <summary>Omen rules match the last part of the Id for both Currency/Omen... and Omens/... paths.</summary>
    public const string OmenWhittling = "OmenOnChaosLowestLevelMod", OmenSinistralErasure = "OmenOnChaosPrefix", OmenDextralErasure = "OmenOnChaosSuffix",
        OmenSinistralAlchemy = "OmenOnAlchemyMaximumPrefixes", OmenDextralAlchemy = "OmenOnAlchemyMaximumSuffixes",
        OmenSinistralCoronation = "OmenOnRegalPrefix", OmenDextralCoronation = "OmenOnRegalSuffix", OmenHomogenisingCoronation = "OmenOnRegalAddExistingModType",
        OmenCorruption = "OmenOnVaalRemoveDoNothingOutcome", OmenGreaterExaltation = "OmenOnExaltAddTwoMods",
        OmenSinistralExaltation = "OmenOnExaltAddPrefixes", OmenDextralExaltation = "OmenOnExaltAddSuffixes", OmenHomogenisingExaltation = "OmenOnExaltAddExistingModType",
        OmenGreaterAnnulment = "OmenOnAnnulRemoveTwoMods", OmenSinistralAnnulment = "OmenOnAnnulRemovePrefixes", OmenDextralAnnulment = "OmenOnAnnulRemoveSuffixes",
        OmenBlessed = "OmenOnDivineRerollImplicits", OmenChance = "OmenOnChanceNotDestroy",
        OmenSinistralCrystallisation = "OmenOnPerfectEssencePrefix", OmenDextralCrystallisation = "OmenOnPerfectEssenceSuffix";

    /// <summary>The highest quality (the .it files' Quality max_quality = 20; the 1.0 client: "up to a default maximum of 20%").</summary>
    public const int MaximumQuality = 20;

    /// <summary>A quality currency's quality on a normal, magic and rare / unique item. Unconfirmed: neither the PoE2 data nor
    /// the 1.0 client's tooltip has a number; these are PoE1's 5 / 2 / 1, which poe2db's pages do not contradict.</summary>
    public const int NormalQuality = 5, MagicQuality = 2, RareQuality = 1;

    /// <summary>The colour an augment (rune) socket is sent with. Unconfirmed: the Sockets reader is PoE1's (wave 46);
    /// white is what the gems' support sockets use.</summary>
    public const SocketColour AugmentSocketColour = SocketColour.White;

    /// <summary>TieredCurrency (build 26744644) for a run without data/poe2/crafting.json.</summary>
    public static readonly IReadOnlyDictionary<string, int> DefaultTiered = new Dictionary<string, int>
    {
        [C + "CurrencyUpgradeToMagic2"] = 44, [C + "CurrencyUpgradeToMagic3"] = 70, [C + "CurrencyAddModToMagic2"] = 44,
        [C + "CurrencyAddModToMagic3"] = 70, [C + "CurrencyUpgradeMagicToRare2"] = 35, [C + "CurrencyUpgradeMagicToRare3"] = 50,
        [C + "CurrencyAddModToRare2"] = 35, [C + "CurrencyAddModToRare3"] = 50, [C + "CurrencyRerollRare2"] = 35, [C + "CurrencyRerollRare3"] = 50,
    };

    public enum OutcomeKind { Changed, Destroyed, Copied }

    /// <summary>What a currency made: the changed item (<see cref="OutcomeKind.Changed"/>), the target destroyed (Orb of
    /// Chance), or a new item beside the unchanged target (<see cref="OutcomeKind.Copied"/>: Mirror of Kalandra), and the
    /// omens it used up.</summary>
    public sealed record Outcome(Item Item, OutcomeKind Kind = OutcomeKind.Changed, IReadOnlyList<string>? OmensUsed = null);

    /// <summary>What a currency use may read: the mod table and generator, the crafting data, the active omens (their
    /// Ids or the Ids' last part), the type of an item by Id (a rune's) and the unique an Orb of Chance makes of a base
    /// (null: none, the item is destroyed). Without <see cref="Unique"/> the Orb of Chance is refused.</summary>
    public sealed record Context(Poe2ModTable Mods, Random Random)
    {
        public Poe2CraftingData Data { get; init; } = Poe2CraftingData.Empty;
        public IReadOnlyCollection<string> Omens { get; init; } = [];
        public Func<string, Poe2Items.ItemType?>? TypeOf { get; init; }
        public Func<Poe2Items.ItemType, Random, Item?>? Unique { get; init; }

        /// <summary>Whether Hinekora's Lock may be used (<see cref="Poe2Foresight"/>); refused without it.</summary>
        public bool Locks { get; init; }

        internal bool Has(string omen) => Omens.Any(o => o == omen || o.EndsWith("/" + omen, StringComparison.Ordinal));
    }

    /// <summary>What <paramref name="currency"/> (a BaseItemTypes Id: an orb, an essence, a rune) makes of the target, or
    /// null when it refuses it. On an item under Hinekora's Lock that is settled already (<see cref="Poe2Foresight"/>), and
    /// what comes out is not locked.</summary>
    public static Outcome? Apply(string currency, Item target, Poe2Items.ItemType type, Context c)
    {
        if (currency == HinekorasLock) return c.Locks ? Changed(Poe2Foresight.Lock(target, c.Random)) : null;
        return target.Foresight == 0 ? Make(currency, target, type, c)
            : Make(currency, target with { Foresight = 0 }, type, c with { Random = Poe2Foresight.RandomOf(target.Foresight, currency) });
    }

    static Outcome? Make(string currency, Item target, Poe2Items.ItemType type, Context c)
    {
        if (target.Mirrored) return null;                            // "Mirrored copies cannot be modified"
        if (c.Data.SoulCoreOf(currency) is { } core) return Changed(Socket(core, currency, target, type, c));
        // The 1.0 dataset can include SoulCoreStats in item-types.json without crafting.json. It lacks
        // CanSocketInUniqueItems, so only the full table above can authorise use on a unique.
        if (c.TypeOf?.Invoke(currency) is { Socketable: { } values } rune)
            return target.Rarity == ItemRarity.Unique || Poe2ItemProperties.SocketedStats(rune, type).Count == 0
                ? null : Changed(FillAugmentSocket(target, type, rune, values.Jewellery));
        if (c.Data.EssenceOf(currency) is { } essence) return Essence(essence, target, type, c);
        int minimum = c.Data.Tiered.Count > 0 ? c.Data.MinimumModLevel(currency) : DefaultTiered.GetValueOrDefault(currency);
        string family = Family(currency);
        switch (currency)
        {
            case BlacksmithsWhetstone: return Changed(Quality(target, target.Components.Contains("Weapon")));
            case ArmourersScrap: return Changed(Quality(target, target.Components.Contains("Armour")));
            case ArcanistsEtcher: return Changed(Quality(target, HasTag(type, "wand", "staff", "sceptre")));
            case GlassblowersBauble: return Changed(Quality(target, target.Components.Contains("Flask")));
            case GemcuttersPrism: return Changed(Quality(target, target.Components.Contains("SkillGem")));
            case ArtificersOrb: return Changed(Artificer(target, type));
            case LesserJewellersOrb: return Changed(Jeweller(target, 3));
            case GreaterJewellersOrb: return Changed(Jeweller(target, 4));
            case PerfectJewellersOrb: return Changed(Jeweller(target, 5));
            case MirrorOfKalandra: return Mirror(target);
        }
        if (!target.Components.Contains("Mods") || target.Corrupted) return null;
        if (currency == VaalOrb) return Vaal(target, type, c);
        if (currency == SacredOrb) return Changed(Sacred(target, c.Random));
        if (currency == Poe2Currency.ScrollOfWisdom || currency == Poe2Currency.OrbOfTransmutation || currency == Poe2Currency.OrbOfAugmentation)
            return Changed(Poe2Currency.Apply(currency, target, type, c.Mods, c.Random));
        if (!target.Identified || c.Mods.Count == 0) return null;
        return family switch
        {
            _ when family == Poe2Currency.OrbOfTransmutation => Changed(Transmute(target, type, c, minimum)),
            _ when family == Poe2Currency.OrbOfAugmentation => Changed(Augment(target, type, c, minimum)),
            RegalOrb => Regal(target, type, c, minimum),
            ExaltedOrb => Exalt(target, type, c, minimum),
            ChaosOrb => Chaos(target, type, c, minimum),
            OrbOfAlchemy => Alchemy(target, type, c),
            OrbOfAlteration => Changed(Alteration(target, type, c)),
            OrbOfScouring => Changed(Scour(target, type, c)),
            OrbOfAnnulment => Annul(target, type, c),
            DivineOrb => Divine(target, type, c),
            BlessedOrb => Changed(Blessed(target, type, c.Random)),
            FracturingOrb => Changed(Fracture(target, c.Random)),
            OrbOfChance => Chance(target, type, c),
            _ => null,
        };
    }

    // "...Rare2" / "...Rare3": the Greater / Perfect orb of the family (not the Jeweller's Orbs, matched before).
    static string Family(string id) => id.Length > 0 && id[^1] is '2' or '3' ? id[..^1] : id;

    static Outcome? Changed(Item? item, params string[] omens) => item is null ? null : new(item, OutcomeKind.Changed, omens.Length > 0 ? omens : null);

    // ---- Orbs that add mods -------------------------------------------------------------------------------------------

    /// <summary>Orb of Transmutation, Greater (min. mod level 44) and Perfect (70): "Upgrades a Normal item to a Magic item
    /// with 1 modifier".</summary>
    public static Item? Transmute(Item item, Poe2Items.ItemType type, Context c, int minimum)
    {
        if (item.Rarity != ItemRarity.Normal) return null;
        return RollOpen(item, type, c, ItemRarity.Magic, [], minimum) is { } mod ? Finish(item, type, c, ItemRarity.Magic, [mod]) : null;
    }

    /// <summary>Orb of Augmentation (+ Greater 44 / Perfect 70): "Augments a Magic item with a new random modifier".</summary>
    public static Item? Augment(Item item, Poe2Items.ItemType type, Context c, int minimum)
    {
        if (item.Rarity != ItemRarity.Magic) return null;
        var have = Explicits(item);
        return RollOpen(item, type, c, ItemRarity.Magic, have, minimum) is { } mod ? Finish(item, type, c, ItemRarity.Magic, [.. have, mod]) : null;
    }

    /// <summary>Regal Orb (+ Greater 35 / Perfect 50): "Upgrades a Magic item to a Rare item, adding 1 modifier"; the magic
    /// mods stay and the item gets a rare name. Omens of Sinistral / Dextral Coronation: only a prefix / suffix; Omen of
    /// Homogenising Coronation: a mod of the same type as one on the item.</summary>
    public static Outcome? Regal(Item item, Poe2Items.ItemType type, Context c, int minimum)
    {
        if (item.Rarity != ItemRarity.Magic) return null;
        var (only, omens) = OnlyKind(c, OmenSinistralCoronation, OmenDextralCoronation);
        var have = Explicits(item);
        var filter = Homogenising(c, OmenHomogenisingCoronation, have, omens);
        if (RollOpen(item, type, c, ItemRarity.Rare, have, minimum, only, filter) is not { } mod) return null;
        return Changed(Finish(item, type, c, ItemRarity.Rare, [.. have, mod], newName: true), [.. omens]);
    }

    /// <summary>Exalted Orb (+ Greater 35 / Perfect 50): "Augments a Rare item with a new random modifier". Omen of Greater
    /// Exaltation: two mods; Sinistral / Dextral: only prefixes / suffixes; Homogenising: of a type already on it.</summary>
    public static Outcome? Exalt(Item item, Poe2Items.ItemType type, Context c, int minimum)
    {
        if (item.Rarity != ItemRarity.Rare) return null;
        var (only, omens) = OnlyKind(c, OmenSinistralExaltation, OmenDextralExaltation);
        var have = Explicits(item);
        var filter = Homogenising(c, OmenHomogenisingExaltation, have, omens);
        if (RollOpen(item, type, c, ItemRarity.Rare, have, minimum, only, filter) is not { } first) return null;
        have.Add(first);
        if (c.Has(OmenGreaterExaltation))
        {
            omens.Add(OmenGreaterExaltation);
            if (RollOpen(item, type, c, ItemRarity.Rare, have, minimum, only, filter) is { } second) have.Add(second);
        }
        return Changed(Finish(item, type, c, ItemRarity.Rare, have), [.. omens]);
    }

    /// <summary>Chaos Orb (+ Greater 35 / Perfect 50; PoE2's): "Removes a random modifier and augments a Rare item with a
    /// new random modifier". A fractured mod is never removed. Omen of Whittling: the lowest level mod goes; Sinistral /
    /// Dextral Erasure: only a prefix / suffix goes. The new mod may be of either open kind (the removed one's included).</summary>
    public static Outcome? Chaos(Item item, Poe2Items.ItemType type, Context c, int minimum)
    {
        if (item.Rarity != ItemRarity.Rare) return null;
        var (onlyRemove, omens) = OnlyKind(c, OmenSinistralErasure, OmenDextralErasure);
        var have = Explicits(item);
        var removable = Removable(item, have, c, onlyRemove);
        if (c.Has(OmenWhittling) && removable.Count > 0)
        {
            omens.Add(OmenWhittling);
            int lowest = removable.Min(i => c.Mods.ByHash(have[i].Hash)?.Level ?? 0);
            removable = [.. removable.Where(i => (c.Mods.ByHash(have[i].Hash)?.Level ?? 0) == lowest)];
        }
        if (removable.Count == 0) return null;
        have.RemoveAt(removable[c.Random.Next(removable.Count)]);
        if (RollOpen(item, type, c, ItemRarity.Rare, have, minimum) is not { } mod) return null;
        return Changed(Finish(item, type, c, ItemRarity.Rare, [.. have, mod]), [.. omens]);
    }

    /// <summary>Orb of Alchemy: "Upgrades a Normal or Magic item to a Rare item with 4 random modifiers" ("Current
    /// modifiers are not retained"). Omens of Sinistral / Dextral Alchemy: the most prefixes / suffixes the item may have.</summary>
    public static Outcome? Alchemy(Item item, Poe2Items.ItemType type, Context c)
    {
        if (item.Rarity is not (ItemRarity.Normal or ItemRarity.Magic)) return null;
        var (most, omens) = OnlyKind(c, OmenSinistralAlchemy, OmenDextralAlchemy);
        var have = new List<ItemMod>();
        var bare = item with { Mods = [.. item.Mods.Where(m => m.Section != ModSection.Explicit)] };
        for (int n = 0; n < 4; n++)
        {
            // The favoured kind first, up to its limit; then whatever is open.
            var mod = (most is not null ? RollOpen(bare, type, c, ItemRarity.Rare, have, 0, most) : null) ?? RollOpen(bare, type, c, ItemRarity.Rare, have, 0);
            if (mod is null) break;
            have.Add(mod);
        }
        return have.Count == 0 ? null : Changed(Finish(bare, type, c, ItemRarity.Rare, have, newName: true), [.. omens]);
    }

    /// <summary>Orb of Alteration: "Reforges a magic item with new random modifiers": one or two (as likely; ours).</summary>
    public static Item? Alteration(Item item, Poe2Items.ItemType type, Context c)
    {
        if (item.Rarity != ItemRarity.Magic) return null;
        var bare = item with { Mods = [.. item.Mods.Where(m => m.Section != ModSection.Explicit)], FracturedCount = 0 };
        var have = new List<ItemMod>();
        for (int n = c.Random.Next(1, 3); n > 0 && RollOpen(bare, type, c, ItemRarity.Magic, have, 0) is { } mod; n--) have.Add(mod);
        return have.Count == 0 ? null : Finish(bare, type, c, ItemRarity.Magic, have);
    }

    // ---- Orbs that remove or change mods ------------------------------------------------------------------------------

    /// <summary>Orb of Scouring: "Removes all modifiers from an item" (a magic or rare one). Fractured mods stay, and so
    /// does the rarity then; otherwise the item is normal again.</summary>
    public static Item? Scour(Item item, Poe2Items.ItemType type, Context c)
    {
        if (item.Rarity is not (ItemRarity.Magic or ItemRarity.Rare)) return null;
        var kept = Explicits(item).Take(item.FracturedCount).ToList();
        if (kept.Count == 0)
            return item with { Rarity = ItemRarity.Normal, NameWords = [], Mods = [.. item.Mods.Where(m => m.Section != ModSection.Explicit)],
                RequiredLevel = Poe2Currency.RequiredLevel(type.DropLevel, c.Mods, []) };
        return Finish(item, type, c, item.Rarity, kept);
    }

    /// <summary>Orb of Annulment: "Removes a random modifier from an item" (magic or rare; never a fractured mod). Omen of
    /// Greater Annulment: two; Sinistral / Dextral Annulment: only prefixes / suffixes.</summary>
    public static Outcome? Annul(Item item, Poe2Items.ItemType type, Context c)
    {
        if (item.Rarity is not (ItemRarity.Magic or ItemRarity.Rare)) return null;
        var (only, omens) = OnlyKind(c, OmenSinistralAnnulment, OmenDextralAnnulment);
        var have = Explicits(item);
        int count = 1;
        if (c.Has(OmenGreaterAnnulment)) { count = 2; omens.Add(OmenGreaterAnnulment); }
        int removed = 0;
        for (; removed < count; removed++)
        {
            var removable = Removable(item, have, c, only);
            if (removable.Count == 0) break;
            have.RemoveAt(removable[c.Random.Next(removable.Count)]);
        }
        return removed == 0 ? null : Changed(Finish(item, type, c, item.Rarity, have), [.. omens]);
    }

    /// <summary>Divine Orb: "Randomises the numeric values of modifiers on an item": each explicit mod's values anew in its
    /// row's ranges (fractured mods keep theirs). Omen of the Blessed: the implicit mods instead.</summary>
    public static Outcome? Divine(Item item, Poe2Items.ItemType type, Context c)
    {
        if (c.Has(OmenBlessed)) return Changed(Blessed(item, type, c.Random), OmenBlessed);
        var fractured = item.FracturedIndexes();
        bool any = false;
        var mods = item.Mods.Select((m, i) =>
        {
            if (m.Section != ModSection.Explicit || fractured.Contains(i) || c.Mods.ByHash(m.Hash) is not { } row) return m;
            any = true;
            return m with { Values = [.. row.Stats.Select(s => c.Random.Next(s.Min, s.Max + 1))] };
        }).ToList();
        return any ? Changed(item with { Mods = mods }) : null;
    }

    /// <summary>Blessed Orb: "Randomises the numeric values of the implicit modifiers of an item" (the type's rows).</summary>
    public static Item? Blessed(Item item, Poe2Items.ItemType type, Random random)
    {
        bool any = false;
        var mods = item.Mods.Select(m =>
        {
            if (m.Section != ModSection.Implicit || type.Implicits?.FirstOrDefault(i => i.Hash == m.Hash) is not { } row) return m;
            any = true;
            return m with { Values = [.. row.Stats.Select(s => random.Next(s.Min, s.Max + 1))] };
        }).ToList();
        return any && !item.Corrupted ? item with { Mods = mods } : null;
    }

    /// <summary>Sacred Orb: "Randomises the numeric values of base defences on an armour": the Armour component's base roll
    /// (0–31, wave 33's byte).</summary>
    public static Item? Sacred(Item item, Random random) =>
        item.Components.Contains("Armour") ? item with { DefenceBaseRoll = (byte)random.Next(Item.MaximumDefenceBaseRoll + 1) } : null;

    /// <summary>Fracturing Orb: "Fracture a random modifier on a rare item with at least 4 modifiers, locking it in place";
    /// "Cannot be used on Fractured items". The fractured mod moves to the front of the explicits
    /// (<see cref="Item.FracturedCount"/> 1, sent as the magic properties' +0x7a).</summary>
    public static Item? Fracture(Item item, Random random)
    {
        var have = Explicits(item);
        if (item.Rarity != ItemRarity.Rare || have.Count < 4 || item.FracturedCount > 0) return null;
        int pick = random.Next(have.Count);
        var order = have.Skip(pick).Take(1).Concat(have.Where((_, i) => i != pick)).ToList();
        return item with { Mods = [.. item.Mods.Where(m => m.Section != ModSection.Explicit), .. order], FracturedCount = 1 };
    }

    /// <summary>Vaal Orb: "Modifies an item unpredictably and Corrupts it". Equipment only here. The outcomes (unconfirmed
    /// odds, ours: as likely among those the item allows): nothing but the corruption; a corruption implicit (Mods
    /// GenerationType 5, sent in the enchant list); one more augment socket, past the base's limit; the explicit mods'
    /// values rerolled (as a Divine Orb). Omen of Corruption takes the "nothing" outcome away.</summary>
    public static Outcome? Vaal(Item item, Poe2Items.ItemType type, Context c)
    {
        if (!IsEquipment(type) || item.Corrupted) return null;
        var outcomes = new List<int>();
        var omens = new List<string>();
        if (c.Has(OmenCorruption)) omens.Add(OmenCorruption); else outcomes.Add(0);
        var enchant = item.Mods.Any(m => m.Section == ModSection.Enchant) ? null : RollCorruption(item, type, c);
        if (enchant is not null) outcomes.Add(1);
        if (!Poe2Items.IsBejewelled(type) && item.Components.Contains("Sockets")
            && (item.Components.Contains("Weapon") || item.Components.Contains("Armour") || HasTag(type, "wand", "staff", "sceptre")))
            outcomes.Add(2);
        if (Explicits(item).Count > item.FracturedCount) outcomes.Add(3);
        if (outcomes.Count == 0) outcomes.Add(0);
        var corrupted = item with { Corrupted = true };
        var result = outcomes[c.Random.Next(outcomes.Count)] switch
        {
            1 => corrupted with { Mods = [.. item.Mods, enchant! with { Section = ModSection.Enchant }] },
            2 => corrupted with { Sockets = [.. item.Sockets, new ItemSocket(AugmentSocketColour)] },
            3 => Divine(item, type, c with { Omens = [] })!.Item with { Corrupted = true },
            _ => corrupted,
        };
        return Changed(result, [.. omens]);
    }

    // A corruption implicit: a Mods row of kind "corrupted" (I1's table, GenerationType 5) the item can have.
    static ItemMod? RollCorruption(Item item, Poe2Items.ItemType type, Context c) => RollOne(item, type, c, "corrupted", Explicits(item), 0, affixOnly: false);

    /// <summary>Orb of Chance: "Unpredictably either upgrades a Normal item to Unique rarity or destroys it". The unique (and
    /// whether there is one) is the unique items' code's (<see cref="Context.Unique"/>); without it the orb is refused.
    /// The orb upgrades the item, as Transmutation and Alchemy do, so the unique has the base's item level (inferred from
    /// that text, not seen live); its level requirement is the unique's own.
    /// Omen of Chance: "will not destroy the Item" (it stays as it was, the orb is spent).</summary>
    public static Outcome? Chance(Item item, Poe2Items.ItemType type, Context c)
    {
        if (item.Rarity != ItemRarity.Normal || !IsEquipment(type) || c.Unique is null) return null;
        if (c.Unique(type, c.Random) is { } unique) return new(unique with { ItemLevel = item.ItemLevel });
        return c.Has(OmenChance) ? new(item, OutcomeKind.Changed, [OmenChance]) : new(item, OutcomeKind.Destroyed);
    }

    /// <summary>Mirror of Kalandra: "Creates a Mirrored copy of an item" ("an equipable non-unique item"; "Mirrored copies
    /// cannot be modified"). The target stays; the copy is mirrored.</summary>
    public static Outcome? Mirror(Item item) =>
        !item.Components.Contains("Mods") || item.Rarity == ItemRarity.Unique || item.Mirrored ? null : new(item with { Mirrored = true }, OutcomeKind.Copied);

    // ---- Quality and sockets ------------------------------------------------------------------------------------------

    /// <summary>Whetstone (martial weapon: the Weapon component), Armourer's Scrap (Armour), Arcanist's Etcher (wand, staff,
    /// sceptre), Glassblower's Bauble (Flask), Gemcutter's Prism (SkillGem): +<see cref="NormalQuality"/> /
    /// <see cref="MagicQuality"/> / <see cref="RareQuality"/> by rarity up to <see cref="MaximumQuality"/>; refused at the
    /// maximum and on corrupted items.</summary>
    public static Item? Quality(Item item, bool fits)
    {
        if (!fits || !item.Components.Contains("Quality") || item.Corrupted || item.Quality >= MaximumQuality) return null;
        int add = item.Rarity switch { ItemRarity.Normal => NormalQuality, ItemRarity.Magic => MagicQuality, _ => RareQuality };
        return item with { Quality = (byte)Math.Min(MaximumQuality, item.Quality + add) };
    }

    /// <summary>The augment sockets a base may get from Artificer's Orbs: its .it Sockets socket_info entries, 2 for body
    /// armours and two-handed weapons ("1:5:100 2:5:100"), 1 for the rest.</summary>
    public static int MaximumSockets(Poe2Items.ItemType type) =>
        Poe2Items.IsBejewelled(type) ? 0 : HasTag(type, "body_armour", "twohand") ? 2 : 1;

    /// <summary>Artificer's Orb: "Adds an Augment Socket to a Martial Weapon, wand, staff or Armour" (empty), up to
    /// <see cref="MaximumSockets"/>; not on corrupted items.</summary>
    public static Item? Artificer(Item item, Poe2Items.ItemType type)
    {
        bool fits = item.Components.Contains("Weapon") || item.Components.Contains("Armour") || HasTag(type, "wand", "staff");
        if (!fits || !item.Components.Contains("Sockets") || item.Corrupted || item.Sockets.Count >= MaximumSockets(type)) return null;
        return item with { Sockets = [.. item.Sockets, new ItemSocket(AugmentSocketColour)] };
    }

    /// <summary>Lesser / Greater / Perfect Jeweller's Orb: "Sets a Skill Gem to have 3 / 4 / 5 Support Gem Sockets"; "Can
    /// only apply to Skill Gems with fewer than" that many.</summary>
    public static Item? Jeweller(Item item, int sockets)
    {
        if (!item.Components.Contains("SkillGem") || !item.Components.Contains("Sockets") || item.Corrupted || item.Sockets.Count >= sockets) return null;
        return item with { Sockets = [.. item.Sockets, .. Enumerable.Repeat(new ItemSocket(Poe2Items.SupportSocketColour), sockets - item.Sockets.Count)] };
    }

    /// <summary>A rune, soul core or idol into the item's first empty augment socket (SoulCores' description: "Place into
    /// an empty Augment Socket in ..."): the core must have a SoulCoreStats row for the item's class (its category's
    /// classes, or "Martial Weapon" / "Armour" / "All" by the item's components), and a unique item or jewellery only
    /// takes the cores that allow it. The socket holds the core as a nested item; the client reads its stats from its own
    /// SoulCoreStats.</summary>
    public static Item? Socket(Poe2CraftingData.SoulCore core, string coreId, Item item, Poe2Items.ItemType type, Context c)
    {
        if (item.Rarity == ItemRarity.Unique && !core.Unique) return null;
        if (!core.Stats.Any(s => Fits(s, item, type))) return null;
        if (c.TypeOf?.Invoke(coreId) is not { } coreType) return null;
        return FillAugmentSocket(item, type, coreType, core.Jewellery);
    }

    static Item? FillAugmentSocket(Item item, Poe2Items.ItemType type, Poe2Items.ItemType coreType, bool jewellery)
    {
        if (!item.Components.Contains("Mods") || !item.Components.Contains("Sockets") || Poe2Items.IsBejewelled(type)) return null;
        if (!jewellery && (HasTag(type, "ring", "amulet", "belt")
            || Poe2Equipment.KindOf(type) is Poe2Equipment.Kind.Ring or Poe2Equipment.Kind.Amulet or Poe2Equipment.Kind.Belt)) return null;
        var sockets = item.Sockets.ToList();
        int free = sockets.FindIndex(s => s.IsEmpty);
        if (free < 0) return null;
        sockets[free] = sockets[free] with { Gem = Poe2Items.Create(coreType) };
        return item with { Sockets = sockets };
    }

    static bool Fits(Poe2CraftingData.SoulCoreStat stat, Item item, Poe2Items.ItemType type) => stat.Classes.Count > 0
        ? type.ClassName is { } name && stat.Classes.Contains(name)
        : stat.Category switch
        {
            "All" => true,
            "Martial Weapon" => item.Components.Contains("Weapon"),
            "Armour" => item.Components.Contains("Armour"),
            _ => false,
        };

    // ---- Essences -----------------------------------------------------------------------------------------------------

    /// <summary>An essence. Lesser, normal and Greater ones: "Upgrades a Magic item to a Rare item, adding a guaranteed
    /// modifier" (the magic mods stay). Perfect and Corrupted ones (and the alloys): "Removes a random modifier and
    /// augments a Rare item with a new guaranteed modifier"; Omens of Sinistral / Dextral Crystallisation: only a prefix /
    /// suffix is removed. The mod is EssenceMods' for the item's class, or one of its OutcomeMods rows: those the base can
    /// have (Essence of Enhancement: its armour, evasion or energy shield), or all of them when none spawns (Perfect Essence
    /// of the Infinite: strength, dexterity or intelligence on an amulet). Among several that fit each is as likely (ours:
    /// the data does not say). Refused when the class has none, the mod is not in the mod table (an essence-only mod needs
    /// I1's table), it cannot fit (its kind full, a family on the item), or the row is a special effect (<see
    /// cref="Poe2CraftingData.EssenceMod.Special"/>).</summary>
    public static Outcome? Essence(Poe2CraftingData.Essence essence, Item item, Poe2Items.ItemType type, Context c)
    {
        if (!item.Components.Contains("Mods") || item.Corrupted || !item.Identified || type.ClassName is not { } klass) return null;
        if (essence.Mods.FirstOrDefault(m => m.Classes.Contains(klass)) is not { } row) return null;
        // A special effect may name a mod too (the notable's holds a passive nobody picked): it is no guaranteed modifier.
        if (row.Special || item.Rarity != (essence.Removes ? ItemRarity.Rare : ItemRarity.Magic)) return null;
        var have = Explicits(item);
        var (only, omens) = essence.Removes ? OnlyKind(c, OmenSinistralCrystallisation, OmenDextralCrystallisation) : (null, []);
        // The mods that can make room for this one.
        List<int> RemovableFor(Poe2ModTable.Mod m) =>
            [.. Removable(item, have, c, only).Where(i => FitsBeside(item, type, c, [.. have.Where((_, k) => k != i)], m))];
        var fitting = EssenceChoices(row, type, c)
            .Where(m => essence.Removes ? RemovableFor(m).Count > 0 : FitsBeside(item, type, c, have, m)).ToList();
        if (fitting.Count == 0) return null;
        var mod = fitting.Count == 1 ? fitting[0] : fitting[c.Random.Next(fitting.Count)];
        if (!essence.Removes)
            return Changed(Finish(item, type, c, ItemRarity.Rare, [.. have, Poe2ModTable.Rolled(mod, c.Random)], newName: true));
        var removable = RemovableFor(mod);
        have.RemoveAt(removable[c.Random.Next(removable.Count)]);
        return Changed(Finish(item, type, c, ItemRarity.Rare, [.. have, Poe2ModTable.Rolled(mod, c.Random)]), [.. omens]);
    }

    // The prefixes and suffixes an ordinary essence row can give the base.
    static List<Poe2ModTable.Mod> EssenceChoices(Poe2CraftingData.EssenceMod row, Poe2Items.ItemType type, Context c)
    {
        IReadOnlyList<string> ids = row.Mod is { } id ? [id] : row.Outcomes;
        var mods = ids.Select(i => ById(c.Mods, i)).OfType<Poe2ModTable.Mod>().Where(m => m.IsAffix).ToList();
        if (mods.Count < 2) return mods;
        var tags = Tags(type);
        var spawning = mods.Where(m => Poe2ModTable.Weight(m, tags) > 0).ToList();
        return spawning.Count > 0 ? spawning : mods;
    }

    // Whether a mod can join these explicits on a rare item: its kind open, no family or the same row on it.
    static bool FitsBeside(Item item, Poe2Items.ItemType type, Context c, IReadOnlyList<ItemMod> have, Poe2ModTable.Mod mod)
    {
        var (maxPrefixes, maxSuffixes) = Poe2Currency.AffixLimits(item, type, ItemRarity.Rare);
        int kinds = have.Count(m => c.Mods.KindOf(m) == mod.Kind);
        if (kinds >= (mod.Kind == Poe2ModTable.Prefix ? maxPrefixes : maxSuffixes)) return false;
        var rows = have.Select(m => c.Mods.ByHash(m.Hash)).OfType<Poe2ModTable.Mod>().ToList();
        return !rows.Any(r => r.Hash == mod.Hash || r.Families.Any(mod.Families.Contains));
    }

    static readonly ConditionalWeakTable<Poe2ModTable, Dictionary<string, Poe2ModTable.Mod>> _byId = new();

    static Poe2ModTable.Mod? ById(Poe2ModTable mods, string id) =>
        _byId.GetValue(mods, t => t.Mods.GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First())).GetValueOrDefault(id);

    // ---- Shared helpers -----------------------------------------------------------------------------------------------

    static bool IsEquipment(Poe2Items.ItemType type) =>
        type.Components.Contains("Mods") && !type.Components.Contains("SkillGem") && !type.Components.Contains("Flask");

    static bool HasTag(Poe2Items.ItemType type, params string[] tags) => type.Tags is { } t && tags.Any(t.Contains);

    static IReadOnlyCollection<string> Tags(Poe2Items.ItemType type) => type.Tags is { } t ? t.ToHashSet() : ["default"];

    static List<ItemMod> Explicits(Item item) => [.. item.Mods.Where(m => m.Section == ModSection.Explicit)];

    // The indexes in `have` of the mods a currency may remove: not fractured (the first FracturedCount), of the kind.
    static List<int> Removable(Item item, IReadOnlyList<ItemMod> have, Context c, string? onlyKind) =>
        [.. Enumerable.Range(0, have.Count).Where(i => i >= item.FracturedCount && (onlyKind is null || c.Mods.KindOf(have[i]) == onlyKind))];

    // The Sinistral (prefix) / Dextral (suffix) omen pair: the kind and the omen used.
    static (string? Kind, List<string> Omens) OnlyKind(Context c, string sinistral, string dextral) =>
        c.Has(sinistral) ? (Poe2ModTable.Prefix, [sinistral]) : c.Has(dextral) ? (Poe2ModTable.Suffix, [dextral]) : (null, []);

    // Homogenising omens: "a Modifier of the same type as an existing Modifier on the Item". Ours: the same ModType row
    // (I1's ModTags can replace it).
    static Func<Poe2ModTable.Mod, bool>? Homogenising(Context c, string omen, IReadOnlyList<ItemMod> have, List<string> omens)
    {
        if (!c.Has(omen)) return null;
        omens.Add(omen);
        var types = have.Select(m => c.Mods.ByHash(m.Hash)?.Type).OfType<int>().ToHashSet();
        return m => types.Contains(m.Type);
    }

    /// <summary>One more explicit of a kind open under the rarity's limits (<paramref name="onlyKind"/> forces one), at
    /// least <paramref name="minimum"/> mod level, or null.</summary>
    static ItemMod? RollOpen(Item item, Poe2Items.ItemType type, Context c, ItemRarity rarity, IReadOnlyList<ItemMod> have, int minimum,
        string? onlyKind = null, Func<Poe2ModTable.Mod, bool>? filter = null)
    {
        var (maxPrefixes, maxSuffixes) = Poe2Currency.AffixLimits(item, type, rarity);
        int prefixes = have.Count(m => c.Mods.KindOf(m) == Poe2ModTable.Prefix), suffixes = have.Count(m => c.Mods.KindOf(m) == Poe2ModTable.Suffix);
        bool prefix = prefixes < maxPrefixes && onlyKind != Poe2ModTable.Suffix, suffix = suffixes < maxSuffixes && onlyKind != Poe2ModTable.Prefix;
        string? kind = (prefix, suffix) switch { (true, true) => null, (true, false) => Poe2ModTable.Prefix, (false, true) => Poe2ModTable.Suffix, _ => "" };
        return kind == "" ? null : RollOne(item, type, c, kind, have, minimum, filter);
    }

    /// <summary>One mod by weight among the table's candidates (<see cref="Poe2ModTable.Candidates"/>: tags, item level,
    /// families) of the kind, at least <paramref name="minimum"/> level and passing <paramref name="filter"/>; null when
    /// none.</summary>
    static ItemMod? RollOne(Item item, Poe2Items.ItemType type, Context c, string? kind, IReadOnlyList<ItemMod> have, int minimum,
        Func<Poe2ModTable.Mod, bool>? filter = null, bool affixOnly = true)
    {
        var pool = c.Mods.Candidates(Tags(type), item.ItemLevel, kind, have)
            .Where(p => (!affixOnly || p.Mod.Kind is Poe2ModTable.Prefix or Poe2ModTable.Suffix) && p.Mod.Level >= minimum && (filter?.Invoke(p.Mod) ?? true)).ToList();
        long total = pool.Sum(p => (long)p.Weight);
        if (total <= 0) return null;
        long pick = c.Random.NextInt64(total);
        foreach (var (mod, weight) in pool)
        {
            if (pick < weight) return Poe2ModTable.Rolled(mod, c.Random);
            pick -= weight;
        }
        return null;
    }

    // The item with these explicits (after its other mods), the rarity, identified, the level requirement from the base
    // and the mods (wave 39's rule), and a rare's name: kept, or new when asked or missing.
    static Item Finish(Item item, Poe2Items.ItemType type, Context c, ItemRarity rarity, IReadOnlyList<ItemMod> explicits, bool newName = false)
    {
        IReadOnlyList<ItemMod> mods = [.. item.Mods.Where(m => m.Section != ModSection.Explicit), .. explicits];
        var name = rarity != ItemRarity.Rare ? [] : newName || item.NameWords.Count == 0 ? c.Mods.RareName(Tags(type), c.Random) : item.NameWords;
        return item with
        {
            Rarity = rarity, Identified = true, Mods = mods, NameWords = name,
            RequiredLevel = Poe2Currency.RequiredLevel(type.DropLevel, c.Mods, mods),
        };
    }
}
