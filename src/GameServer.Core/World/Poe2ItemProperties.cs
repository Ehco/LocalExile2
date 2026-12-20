using GameServer.Core.Protocol.Instance;
using SocketTypes = System.Collections.Generic.IReadOnlyDictionary<uint, GameServer.Core.World.Poe2Items.ItemType>;

namespace GameServer.Core.World;

/// <summary>
/// What a PoE2 item's base and its own (local) mods and quality make of its properties (PORTING-POE2.md, wave 70): a
/// weapon's damage, attack time and critical chance, an armour's defences, a shield's block, a sceptre's Spirit, a
/// flask's or charm's charges and recovery, the attribute requirements, the rune sockets a base may have. The base values
/// are the client's tables (<see cref="Poe2Items.ItemType"/>: WeaponTypes, ArmourTypes, ShieldTypes, ItemSpirit, Flasks,
/// ComponentCharges, AttributeRequirements); the rules are PoE2's tooltip arithmetic as the game shows it (flat local
/// additions to the base, then the local increases and quality added together), checked against poe2db's
/// base and unique pages, not against the client's code.
/// </summary>
public static class Poe2ItemProperties
{
    /// <summary>The highest quality currency gives an item (an Armourer's Scrap, a Blacksmith's Whetstone, a Glassblower's
    /// Bauble, a Gemcutter's Prism ...): 20 %.</summary>
    public const int MaximumQuality = 20;

    /// <summary>The stat ids of an item's mod, by its section: an implicit is one of the type's Implicit_Mods rows, an
    /// explicit a prefix or suffix of the mod table, either a unique's own mod (<see cref="Poe2Uniques"/>).</summary>
    public delegate IReadOnlyList<string>? ModStats(ItemMod mod);

    /// <summary>The stat ids of <paramref name="mod"/> on an item of <paramref name="type"/>: the type's implicit rows, then
    /// the mod table, then the uniques' mods; null for a mod none of them knows.</summary>
    public static IReadOnlyList<string>? StatsOf(ItemMod mod, Poe2Items.ItemType type, Poe2ModTable? mods, Poe2Uniques? uniques) =>
        (mod.Section == ModSection.Implicit ? type.Implicits?.FirstOrDefault(i => i.Hash == mod.Hash)?.Stats.Select(s => s.Id).ToList() : null)
        ?? mods?.ByHash(mod.Hash)?.Stats.Select(s => s.Id).ToList()
        ?? uniques?.ModByHash(mod.Hash)?.Stats.Select(s => s.Id).ToList();

    /// <summary>The host's mods, then each socket's contribution. A jewel's local stats belong to the jewel itself
    /// (e.g. its passive-tree radius). A rune or soul core takes its effect from the host class.</summary>
    public static IEnumerable<(string Id, int Value)> Stats(Item item, Poe2Items.ItemType type, Poe2ModTable? mods,
        Poe2Uniques? uniques, SocketTypes? socketTypes = null)
    {
        foreach (var mod in item.Mods)
            foreach (var (id, value) in (StatsOf(mod, type, mods, uniques) ?? []).Zip(mod.Values))
                yield return (id, value);
        if (socketTypes is null || item.Sockets.Count == 0) yield break;
        bool bejewelled = Poe2Items.IsBejewelled(type);
        foreach (var socket in item.Sockets)
        {
            if (socket.Gem is not { } nested || !socketTypes.TryGetValue(nested.TypeHash, out var guest)) continue;
            if (bejewelled && Poe2Items.IsJewel(guest))
            {
                foreach (var (id, value) in Stats(nested, guest, mods, uniques))
                    if (!id.StartsWith("local_", StringComparison.Ordinal)) yield return (id, value);
            }
            else if (!bejewelled)
                foreach (var stat in SocketedStats(guest, type)) yield return (stat.Id, stat.Value);
        }
    }

    static Dictionary<string, int> Sum(Item item, Poe2Items.ItemType type, Poe2ModTable? mods, Poe2Uniques? uniques,
        SocketTypes? socketTypes = null)
    {
        var sums = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, value) in Stats(item, type, mods, uniques, socketTypes)) sums[id] = sums.GetValueOrDefault(id) + value;
        return sums;
    }

    // ---- Weapons ----

    /// <summary>A weapon's final local values: physical damage (the base and the local flat additions, × (100 + local
    /// increased physical damage + quality) / 100), the added elemental and chaos damage, the attack time (the base ÷ (1 +
    /// local increased attack speed)), the critical chance in hundredths of a percent (the base plus
    /// local_critical_strike_chance, which is "+1.00% to Critical Hit Chance" per 100) and the reach.</summary>
    public sealed record WeaponStats(int PhysicalMinimum, int PhysicalMaximum, int FireMinimum, int FireMaximum, int ColdMinimum,
        int ColdMaximum, int LightningMinimum, int LightningMaximum, int ChaosMinimum, int ChaosMaximum, int AttackMs, int Critical,
        int Range, int ReloadMs)
    {
        /// <summary>The sum of every damage type (the tooltip's total, what the server's hits use).</summary>
        public int TotalMinimum => PhysicalMinimum + FireMinimum + ColdMinimum + LightningMinimum + ChaosMinimum;
        public int TotalMaximum => PhysicalMaximum + FireMaximum + ColdMaximum + LightningMaximum + ChaosMaximum;
    }

    /// <summary>The weapon's final local values, or null for an item without WeaponTypes values (a wand, a staff).</summary>
    public static WeaponStats? Weapon(Item item, Poe2Items.ItemType type, Poe2ModTable? mods = null, Poe2Uniques? uniques = null,
        SocketTypes? socketTypes = null)
    {
        if (type.Weapon is not { } w) return null;
        var s = Sum(item, type, mods, uniques, socketTypes);
        int Get(string id) => s.GetValueOrDefault(id);
        int increase = Get("local_physical_damage_+%") + item.Quality;
        // The Primordial Blade's 119 maximum at +150% displays as 298. Round its range before
        // applying jewel gains, keeping ordinary weapons' existing integer arithmetic.
        bool bejewelled = Poe2Items.IsBejewelled(type);
        int Percent(int value, int percent) => bejewelled
            ? (int)Math.Round((double)value * percent / 100, MidpointRounding.AwayFromZero)
            : (int)((long)value * percent / 100);
        int min = Math.Max(0, Percent(w.MinimumDamage + Get("local_minimum_added_physical_damage"), 100 + increase));
        int max = Math.Max(0, Percent(w.MaximumDamage + Get("local_maximum_added_physical_damage"), 100 + increase));
        int fire = 0, cold = 0, lightning = 0, each = 0;
        if (socketTypes is not null && item.Sockets.Count != 0 && bejewelled)
            foreach (var socket in item.Sockets)
            {
                if (socket.Gem is not { } nested || !socketTypes.TryGetValue(nested.TypeHash, out var jewel) || !Poe2Items.IsJewel(jewel)) continue;
                // Diamond carries all three colour tags. Match the base id so it counts only once.
                switch (jewel.Id)
                {
                    case "Metadata/Items/Jewels/JewelStr" or "Metadata/Items/Jewels/JewelRadiusStr":
                        fire += Get("local_physical_damage_%_to_gain_as_fire_per_ruby_jewel"); break;
                    case "Metadata/Items/Jewels/JewelDex" or "Metadata/Items/Jewels/JewelRadiusDex":
                        lightning += Get("local_physical_damage_%_to_gain_as_lightning_per_emerald_jewel"); break;
                    case "Metadata/Items/Jewels/JewelInt" or "Metadata/Items/Jewels/JewelRadiusInt":
                        cold += Get("local_physical_damage_%_to_gain_as_cold_per_sapphire_jewel"); break;
                    case "Metadata/Items/Jewels/JewelDiamond" or "Metadata/Items/Jewels/JewelRadiusDiamond":
                        each += Get("local_physical_damage_%_to_gain_as_each_type_per_diamond_jewel"); break;
                }
            }
        int speed = Get("local_attack_speed_+%");
        int attackMs = Math.Max(1, (int)Math.Round(w.AttackMs * 100.0 / Math.Max(1, 100 + speed)));
        int range = w.Range * (100 + Get("local_+%_weapon_range")) / 100;
        return new(min + Percent(min, each), max + Percent(max, each),
            Get("local_minimum_added_fire_damage") + Percent(min, fire + each), Get("local_maximum_added_fire_damage") + Percent(max, fire + each),
            Get("local_minimum_added_cold_damage") + Percent(min, cold + each), Get("local_maximum_added_cold_damage") + Percent(max, cold + each),
            Get("local_minimum_added_lightning_damage") + Percent(min, lightning + each), Get("local_maximum_added_lightning_damage") + Percent(max, lightning + each),
            Get("local_minimum_added_chaos_damage") + Percent(min, each), Get("local_maximum_added_chaos_damage") + Percent(max, each),
            attackMs, Math.Max(0, w.Critical + Get("local_critical_strike_chance")), range, w.ReloadMs);
    }

    // ---- Armour, shields, Spirit ----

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

    /// <summary>An armour piece's armour, evasion and energy shield: (the base + the flat local mods) × (100 + the local
    /// increases + quality) / 100 each (PoE2's quality on armour: "+20% Quality" raises each defence by 20 %, additive with
    /// the item's own increases). (0, 0, 0) for an item without ArmourTypes values.</summary>
    public static (int Armour, int Evasion, int EnergyShield) Defences(Item item, Poe2Items.ItemType type, Poe2ModTable? mods = null,
        Poe2Uniques? uniques = null, SocketTypes? socketTypes = null)
    {
        if (type.Armour is not { } a) return (0, 0, 0);
        int[] flat = [a.Armour, a.Evasion, a.EnergyShield], increased = [item.Quality, item.Quality, item.Quality];
        foreach (var (id, value) in Stats(item, type, mods, uniques, socketTypes))
        {
            if (LocalFlat.TryGetValue(id, out int f)) flat[f] += value;
            else if (LocalIncreased.TryGetValue(id, out var which)) foreach (int i in which) increased[i] += value;
        }
        int Final(int i) => Math.Max(0, flat[i] * (100 + increased[i]) / 100);
        return (Final(0), Final(1), Final(2));
    }

    /// <summary>A shield's or buckler's chance to block (percent): ShieldTypes Block × (100 + local_block_chance_+%) / 100;
    /// 0 for anything else.</summary>
    public static int Block(Item item, Poe2Items.ItemType type, Poe2ModTable? mods = null, Poe2Uniques? uniques = null,
        SocketTypes? socketTypes = null) =>
        type.Block is int block ? block * (100 + Sum(item, type, mods, uniques, socketTypes).GetValueOrDefault("local_block_chance_+%")) / 100 : 0;

    /// <summary>A sceptre's Spirit: ItemSpirit × (100 + local_spirit_+%) / 100; 0 for anything else. Quality does not raise
    /// it (poe2db's sceptre pages show the same Spirit at 0 and 20 % quality).</summary>
    public static int Spirit(Item item, Poe2Items.ItemType type, Poe2ModTable? mods = null, Poe2Uniques? uniques = null,
        SocketTypes? socketTypes = null) =>
        type.Spirit is int spirit ? spirit * (100 + Sum(item, type, mods, uniques, socketTypes).GetValueOrDefault("local_spirit_+%")) / 100 : 0;

    // ---- Requirements ----

    /// <summary>The attributes the item needs: the base's AttributeRequirements × (100 + local_attribute_requirements_+%)
    /// / 100, plus the flat local_*_requirement_+ mods; none with local_no_attribute_requirements. A unique's own
    /// requirements (<see cref="Poe2Uniques.Unique.Attributes"/>) are the game's for that unique and win when given.</summary>
    public static Poe2Items.AttributeValues Requirements(Item item, Poe2Items.ItemType type, Poe2ModTable? mods = null,
        Poe2Uniques? uniques = null, Poe2Items.AttributeValues? unique = null)
    {
        var s = Sum(item, type, mods, uniques);
        if (s.GetValueOrDefault("local_no_attribute_requirements") != 0) return new(0, 0, 0);
        var b = unique ?? type.Requirements ?? new(0, 0, 0);
        int scale = 100 + s.GetValueOrDefault("local_attribute_requirements_+%");
        int Of(int value, string flat) => Math.Max(0, value * scale / 100 + s.GetValueOrDefault(flat));
        return new(Of(b.Strength, "local_strength_requirement_+"), Of(b.Dexterity, "local_dexterity_requirement_+"),
            Of(b.Intelligence, "local_intelligence_requirement_+"));
    }

    /// <summary>Whether a character with these attributes and level may use the item: each requirement met and the level
    /// requirement (the item's own, else the base's drop level) reached.</summary>
    public static bool MeetsRequirements(Item item, Poe2Items.ItemType type, int level, int strength, int dexterity, int intelligence,
        Poe2ModTable? mods = null, Poe2Uniques? uniques = null)
    {
        var r = Requirements(item, type, mods, uniques);
        return level >= (item.RequiredLevel ?? type.DropLevel) && strength >= r.Strength && dexterity >= r.Dexterity
            && intelligence >= r.Intelligence;
    }

    // ---- Flasks and charms ----

    /// <summary>A flask's or charm's final values: the most charges it holds and a use's cost (ComponentCharges with
    /// local_max_charges_+% and local_charges_used_+%), the life and mana a use recovers (× (100 +
    /// local_flask_amount_to_recover_+% + quality) / 100: PoE2's flask quality raises the amount recovered) over the
    /// recovery time (× 100 / (100 + local_flask_recovery_speed_+%)), and a charm's duration in tenths of a second (×
    /// (100 + local_charm_duration_+% + quality) / 100: a charm's quality raises its duration).</summary>
    public sealed record FlaskStats(int MaxCharges, int PerUse, int Life, int Mana, int RecoveryTenths, int CharmTenths);

    /// <summary>The flask's or charm's final values, or null for an item without Flasks values.</summary>
    public static FlaskStats? Flask(Item item, Poe2Items.ItemType type, Poe2ModTable? mods = null, Poe2Uniques? uniques = null)
    {
        if (type.Flask is not { } f) return null;
        var s = Sum(item, type, mods, uniques);
        int Get(string id) => s.GetValueOrDefault(id);
        bool charm = f.Type == Poe2Items.CharmFlaskType;
        int amount = 100 + Get("local_flask_amount_to_recover_+%") + (charm ? 0 : item.Quality);
        int recovery = f.RecoveryTenths * 100 / Math.Max(1, 100 + Get("local_flask_recovery_speed_+%"));
        int duration = charm ? f.RecoveryTenths * (100 + Get("local_charm_duration_+%") + item.Quality) / 100 : 0;
        return new(f.MaxCharges * (100 + Get("local_max_charges_+%")) / 100, Math.Max(1, f.PerCharge * (100 + Get("local_charges_used_+%")) / 100),
            f.LifePerUse * amount / 100, f.ManaPerUse * amount / 100, recovery, duration);
    }

    // ---- Sockets ----

    /// <summary>
    /// The rune sockets a base may have (what an Artificer's Orb fills up to; a Vaal Orb's corruption may add one more):
    /// the type's <see cref="Poe2Items.ItemType.RuneSockets"/> (the .it chain's socket_info: "1:5:100 2:5:100" on
    /// AbstractBodyArmour, AbstractTwoHandWeapon and AbstractStaff, "1:5:100" on AbstractArmour, AbstractWeapon, AbstractWand
    /// and AbstractSceptre, none reachable on jewellery, belts and quivers). Without it (an older item-types.json) the same
    /// by kind: two on body armour and two-handed weapons, one on any other weapon or armour piece, none elsewhere.
    /// </summary>
    public static int MaxRuneSockets(Poe2Items.ItemType type) => Poe2Items.IsBejewelled(type) ? 0 : type.RuneSockets ?? Poe2Equipment.KindOf(type) switch
    {
        Poe2Equipment.Kind.BodyArmour or Poe2Equipment.Kind.TwoHandWeapon => 2,
        Poe2Equipment.Kind.OneHandWeapon or Poe2Equipment.Kind.Helmet or Poe2Equipment.Kind.Gloves or Poe2Equipment.Kind.Boots
            or Poe2Equipment.Kind.Offhand => 1,
        _ => 0,
    };

    /// <summary>The stats a socketed rune or soul core gives an item of <paramref name="host"/>: its SoulCoreStats entry
    /// for the host's class (an entry naming the class first, then Wand or Staff / Caster Weapon by class, then Martial
    /// Weapon for any other weapon, Armour for any armour piece, All Equipment); empty when none applies.</summary>
    public static IReadOnlyList<Poe2Items.SocketableStat> SocketedStats(Poe2Items.ItemType socketable, Poe2Items.ItemType host)
    {
        if (socketable.Socketable is not { } s || Poe2Items.IsBejewelled(host)) return [];
        var kind = Poe2Equipment.KindOf(host);
        bool weapon = kind is Poe2Equipment.Kind.OneHandWeapon or Poe2Equipment.Kind.TwoHandWeapon;
        bool armour = kind is Poe2Equipment.Kind.BodyArmour or Poe2Equipment.Kind.Helmet or Poe2Equipment.Kind.Gloves
            or Poe2Equipment.Kind.Boots or Poe2Equipment.Kind.Offhand;
        var byClass = s.Effects.FirstOrDefault(e => host.ItemClass is int c && e.ItemClasses.Contains(c));
        // For mixed categories the explicit classes cover the caster side, the martial side is by WeaponTypes.
        var broad = s.Effects.FirstOrDefault(e => (e.Category, weapon, armour) switch
        {
            ("Martial Weapon" or "Martial Or Caster Weapon" or "Martial Weapon Wand or Staff", true, _) => host.Weapon is not null,
            ("Armour", _, true) => true,
            ("All", _, _) => true,
            _ => false,
        });
        return (byClass ?? broad)?.Stats ?? [];
    }
}
