namespace GameServer.Core.World;

/// <summary>
/// What a magic or rare monster's mods do beyond their plain stats (PORTING-POE2.md, wave 98), from Steam build
/// 26744644's game data:
/// <list type="bullet">
/// <item><b>Auras</b> (Mods BuffTemplate → BuffTemplates → BuffDefinitions): the rare-only "special aura" prefixes put a
/// buff with the mod's stats on every allied monster within the template's AuraRadius (game units), the bearer too.
/// MonsterPhysicalDamageAura1 → template 75 MonsterAuraDamage1 → row 102 <c>monster_aura_physical_damage</c>,
/// MonsterIncreasedSpeedAura1 → 79 → 104 <c>monster_mod_speed</c>, MonsterEnergyShieldAura1 → 86 → 107
/// <c>monster_aura_energy_shield</c>, MonsterResistanceAura1 → 84 → 106 <c>monster_aura_resists</c>, each radius 50.
/// The templates' <c>_4</c> is [1, 2] for these (allies) and [3] for the ones that hit the player (Temporal 1885
/// <c>archnemesis_time_bubble</c> r 32, Hinder 1407 <c>generic_buff_aura</c> r 36, Prevent Recovery 110
/// <c>monster_aura_executioner</c> r 42, Flask Removal 1881 <c>monster_flask_drain_aura</c> r 36): read as the side the
/// aura affects. Of the enemy auras the server plays Hinder (<see cref="Hinders"/>); the others need player systems it
/// lacks (action speed, recovery cap, flask charge drain) and do not roll.</item>
/// <item><b>Grounds</b> (Mods MonsterMetadata: a daemon the official server spawns): "Heated" / "Frosted" /
/// "Electrocuting" (MonsterBurning/Chilled/ShockedGroundOnDeath1, <c>GroundOnDeath/*DaemonParent</c>) lay a ground where
/// the monster dies; "of Flames" / "of Ice" / "of Electricity" (Monster*GroundTrail1, <c>Archnemesis/*WalkerDaemon</c>)
/// leave one behind it as it walks. The daemons are server-only (no .ot in the client's bundles), so the numbers come
/// from the Domain 3 mods that carry them as stats: MonsterGroundFireOnDeath1 (row 6969)
/// <c>monster_ground_fire_on_death_%_max_damage_to_deal_per_minute</c> 3750, radius 16, 6000 ms;
/// MonsterGroundIceOnDeath1 (7087) radius 16, 6000 ms. Shocked ground on death takes the ice one's (ours); the trails'
/// numbers are ours (no stats anywhere).</item>
/// </list>
/// The client's text for these mods is in <c>data/statdescriptions/monster_stat_descriptions.csd</c>
/// ("Burns Ground on Death", "Chills Ground on Death", ...) and its art in the daemons' client .ot
/// (<c>MonsterModBurningGroundBuildup</c> effect packs), which the server does not send.
/// </summary>
public static class Poe2MonsterModEffects
{
    /// <summary>An aura a monster's mod gives: its BuffDefinitions Id, its radius in game units, whether it affects the
    /// bearer's allies (else its enemies), and the stats the buff grants (the mod's).</summary>
    public sealed record Aura(string Buff, int RadiusUnits, bool Allies);

    /// <summary>A ground a monster's mod leaves: its GroundEffectTypes Id, on death or as a trail, its radius (game
    /// units), duration, and damage a second as a share of the monster's maximum hit per minute in percent (0: none).</summary>
    public sealed record Ground(string Type, bool OnDeath, int RadiusUnits, int Ms, int PercentOfMaxHitPerMinute);

    /// <summary>The allied auras (BuffTemplates rows 75, 79, 86, 84) and the Hinder aura (its row is 385 on build
    /// 27491293: AuraRadius 36, the 3.6 metres of the client's text KeywordPopups MonsterHinderAura1).</summary>
    public static readonly IReadOnlyDictionary<string, Aura> Auras = new Dictionary<string, Aura>(StringComparer.Ordinal)
    {
        ["MonsterPhysicalDamageAura1"] = new("monster_aura_physical_damage", 50, true),
        ["MonsterIncreasedSpeedAura1"] = new("monster_mod_speed", 50, true),
        ["MonsterEnergyShieldAura1"] = new("monster_aura_energy_shield", 50, true),
        ["MonsterResistanceAura1"] = new("monster_aura_resists", 50, true),
        [HinderAuraMod] = new("generic_buff_aura", 36, false),
    };

    /// <summary>The Hinder aura's Mods Id. Its template's buff <c>generic_buff_aura</c> is shared with other auras (their
    /// arguments differ), so the mod is known by its Id (Agents/docs/poe2-hinder-aura.md).</summary>
    public const string HinderAuraMod = "MonsterHinderAura1";

    /// <summary>What Hinder does to movement speed (<c>hinder_movement_speed_+%_final</c>, percent): the template's
    /// arguments are [6, −30], GenericBuffAuras row 6 <c>hindered</c> and its value, the 30 % of the client's text
    /// KeywordPopups Hinder.</summary>
    public const int HinderMovementPercent = -30;

    /// <summary>Whether a mod is the aura that hinders the player.</summary>
    public static bool Hinders(Poe2MonsterRarity.Mod mod) => mod.Id == HinderAuraMod;

    /// <summary>The grounds (on death from rows 6969 / 7087; the trails ours).</summary>
    public static readonly IReadOnlyDictionary<string, Ground> Grounds = new Dictionary<string, Ground>(StringComparer.Ordinal)
    {
        ["MonsterBurningGroundOnDeath1"] = new("IgnitedGround", true, 16, 6000, 3750),
        ["MonsterChilledGroundOnDeath1"] = new("ChilledGround", true, 16, 6000, 0),
        ["MonsterShockedGroundOnDeath1"] = new("ShockedGround", true, 16, 6000, 0),
        ["MonsterBurningGroundTrail1"] = new("IgnitedGround", false, TrailRadiusUnits, TrailMs, 1000),
        ["MonsterChilledGroundTrail1"] = new("ChilledGround", false, TrailRadiusUnits, TrailMs, 0),
        ["MonsterShockedGroundTrail1"] = new("ShockedGround", false, TrailRadiusUnits, TrailMs, 0),
    };

    /// <summary>A trail's patch: radius (game units) and duration (ours).</summary>
    public const int TrailRadiusUnits = 8, TrailMs = 4000;

    /// <summary>A trail lays a patch at most this often, and only when the monster has moved this many cells since its
    /// last one (ours).</summary>
    public const double TrailSeconds = 0.5, TrailStepCells = 4;

    /// <summary>How many patches of one monster's trail lie at once (the oldest goes; ours).</summary>
    public const int TrailLimit = 8;

    /// <summary>A mod's aura: the data file's (monster_mods.py <c>aura</c>) when it has one, else the table above.</summary>
    public static Aura? AuraOf(Poe2MonsterRarity.Mod mod) =>
        mod.AuraBuff is { } buff ? new Aura(buff, mod.AuraRadius, mod.AuraAllies) : Auras.GetValueOrDefault(mod.Id);

    /// <summary>Whether a mod that needs more than its stats (a buff, a daemon, no stats) has a server counterpart here and
    /// may roll with <c>Game_POE2_MONSTER_MODS=1</c>: an allied aura, the Hinder aura or a ground.</summary>
    public static bool Supported(Poe2MonsterRarity.Mod mod) => Grounds.ContainsKey(mod.Id) || Hinders(mod) || AuraOf(mod) is { Allies: true };

    // ---- Stats -----------------------------------------------------------------------------------------------------

    /// <summary>A monster's resistance to a damage type from its mods (percent): the type's
    /// <c>base_*_damage_resistance_%</c>, plus <c>base_resist_all_elements_%</c> for fire, cold and lightning; capped at
    /// 75 + the type's <c>base_maximum_*_damage_resistance_%</c> (PoE's monster cap). Physical: 0.</summary>
    public static int Resistance(Func<string, int> stat, Poe2DamageType type) => Resistance(stat, type, 0);

    internal static int Resistance(Func<string, int> stat, Poe2DamageType type, int exposure)
    {
        string? name = TypeName(type);
        if (name is null) return 0;
        int res = stat($"base_{name}_damage_resistance_%");
        if (type is Poe2DamageType.Fire or Poe2DamageType.Cold or Poe2DamageType.Lightning) res += stat("base_resist_all_elements_%");
        return Math.Min(res - exposure, MaximumResistance + stat($"base_maximum_{name}_damage_resistance_%"));
    }

    /// <summary>The monsters' resistance cap before mods (PoE's 75 %).</summary>
    public const int MaximumResistance = 75;

    static string? TypeName(Poe2DamageType type) => type switch
    {
        Poe2DamageType.Fire => "fire",
        Poe2DamageType.Cold => "cold",
        Poe2DamageType.Lightning => "lightning",
        Poe2DamageType.Chaos => "chaos",
        _ => null,
    };

    /// <summary>The damage types of a hit's elements (none: physical).</summary>
    public static IEnumerable<Poe2DamageType> Types(Poe2SkillKinds.Element elements)
    {
        bool any = false;
        foreach (var (e, t) in new[]
        {
            (Poe2SkillKinds.Element.Physical, Poe2DamageType.Physical), (Poe2SkillKinds.Element.Fire, Poe2DamageType.Fire),
            (Poe2SkillKinds.Element.Cold, Poe2DamageType.Cold), (Poe2SkillKinds.Element.Lightning, Poe2DamageType.Lightning),
            (Poe2SkillKinds.Element.Chaos, Poe2DamageType.Chaos),
        })
            if ((elements & e) != 0) { any = true; yield return t; }
        if (!any) yield return Poe2DamageType.Physical;
    }

    /// <summary>What a hit of these elements is multiplied by for the monster's resistances: the mean over the hit's
    /// damage types of 1 − resistance / 100 (the server's hit is one number, not split by type; ours). 1 when it resists
    /// nothing.</summary>
    public static double TakenFactor(Func<string, int> stat, Poe2SkillKinds.Element elements) =>
        Types(elements).Average(t => 1 - Resistance(stat, t) / 100.0);

    /// <summary>The share of a slow (chill, Temporal Chains) that lands on the monster: (1 +
    /// <c>slow_potency_+%_final_from_rarity</c>) × (1 + <c>monster_slow_potency_+%_final</c>): a rare 0.7, "of Freedom"
    /// 0.5.</summary>
    public static double SlowPotency(Func<string, int> stat) =>
        Math.Max(0, (1 + stat("slow_potency_+%_final_from_rarity") / 100.0) * (1 + stat("monster_slow_potency_+%_final") / 100.0));

    /// <summary>The share of a curse's effect that lands: 0 when hexproof, else 1 + <c>curse_effect_on_self_+%_final_from_rarity</c>
    /// (magic 0.85, rare 0.7, unique 0.5).</summary>
    public static double CurseEffect(Func<string, int> stat) =>
        stat("hexproof") != 0 ? 0 : Math.Max(0, 1 + stat("curse_effect_on_self_+%_final_from_rarity") / 100.0);

    /// <summary>The stun threshold's factor: (1 + <c>stun_threshold_+%</c>) × (1 + <c>poise_threshold_+%_final_from_rarity</c>)
    /// ("of Stone Skin" 3.5; a magic monster 1.26, a rare 2.25, a unique 6).</summary>
    public static double StunThresholdFactor(Func<string, int> stat) =>
        Math.Max(0.1, (1 + stat("stun_threshold_+%") / 100.0) * (1 + stat("poise_threshold_+%_final_from_rarity") / 100.0));

    /// <summary>An aura's more damage on a monster whose own increased damage is <paramref name="increased"/> (damage_+% +
    /// physical_damage_+%, already in its attack): (1 + (increased + aura) / 100) / (1 + increased / 100).</summary>
    public static double IncreasedMore(int increased, int aura) =>
        aura == 0 ? 1 : (1 + (increased + aura) / 100.0) / Math.Max(0.01, 1 + increased / 100.0);
}
