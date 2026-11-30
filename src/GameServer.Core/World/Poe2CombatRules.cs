namespace GameServer.Core.World;

/// <summary>
/// PoE2's hit and defence rules (wave 104), from the client's data on Steam build 26744644 and Path of Building PoE2
/// (src/Modules/CalcDefence.lua, CalcOffence.lua, Data.lua) for the formulas the data does not hold:
/// <list type="bullet">
/// <item>Metadata/Characters/Character.ot: energy_shield_recharge_rate_per_minute_% 750, character_inherent_mana_regeneration_rate_per_minute_% 240,
/// base_maximum_all_resistances_% 75, maximum_physical_damage_reduction_% 90, object_inherent_base_maximum_block_%_from_ot 50,
/// base_evasion_rating 7, accuracy_rating_per_level 6, unarmed_base_critical_strike_chance 500, base_critical_hit_damage_bonus 100,
/// accuracy_rating_+%_final_at_max_distance_scaled −90, can_evade_spells 1;</item>
/// <item>Metadata/Monsters/Monster.ot: maximum_physical_damage_reduction_% 75, base_maximum_all_resistances_% 75,
/// base_critical_hit_damage_bonus 30;</item>
/// <item>GameConstants: BaseShieldRegenCooldownTimeMs 4000, DefaultMaxEvadeChancePercent 95, EffectiveMaxDamageForLeech 40000,
/// ShockChanceMultiplier 25, IgniteChanceMultiplier 20, ChillEffectMultiplier 100, ChillMaxEffect 50, the ailments' per-minute
/// percentages and durations (<see cref="Protocol.Instance.Poe2AilmentConstants"/>);</item>
/// <item>ResistancePenaltyPerAreaLevel: the elemental resistance penalty by area level (−10 from 16, … −60 from 65), the same
/// steps as HideoutResistPenalties (Act2 −10, Act3 −20, Act4 −30, Interlude1 −40, Interlude2/3 −50, maps −60);</item>
/// <item>ClientStrings DexterityDescription: "1 Dexterity = +8 Accuracy".</item>
/// </list>
/// PoB2's: armour reduction armour / (armour + 10 × damage); hit chance 1.25 × accuracy / (accuracy + 0.3 × evasion) clamped to
/// 5–100 %; accuracy falls off linearly from 20 to 90 units (−90 % at 90); penetration cannot take a positive resistance
/// below 0; resistances floor at −200; crit chance (base + flat) × (1 + increased) × more, at most 100 %; crit damage
/// 1 + bonus / 100; leech instances recover 2 % of the pool per second (LeechRateBase).
/// </summary>
public static class Poe2CombatRules
{
    public const double ArmourRatio = 10;
    public const int PlayerMaxPhysicalReduction = 90, MonsterMaxPhysicalReduction = 75;
    public const int BaseMaxResistance = 75, ResistanceFloor = -200, AbsoluteMaxResistance = 90;
    public const int BaseMaxBlock = 50, AbsoluteMaxBlock = 90;
    public const int MaxEvadeChance = 95, MinHitChance = 100 - MaxEvadeChance;
    public const int PlayerBaseEvasion = 7, AccuracyPerLevel = 6, AccuracyPerDexterity = 8;
    public const int UnarmedCriticalChance = 500;          // hundredths of a percent: 5 %
    public const int PlayerCriticalBonus = 100, MonsterCriticalBonus = 30;
    public const double EnergyShieldRechargeDelaySeconds = 4;                 // BaseShieldRegenCooldownTimeMs 4000
    public const double EnergyShieldRechargePerSecond = 750 / 60.0 / 100;     // 12.5 % of the maximum a second
    public const double ManaRegenerationPerSecond = 240 / 60.0 / 100;         // 4 % of the maximum a second
    public const double AccuracyFalloffStartUnits = 20, AccuracyFalloffEndUnits = 90, MaxAccuracyRangePenalty = 90;
    public const double LeechRatePerSecond = 0.02;
    public const int EffectiveMaxDamageForLeech = 40000;
    public const double ShockChanceMultiplier = 25, IgniteChanceMultiplier = 20, ChillEffectMultiplier = 100, ChillMaxEffect = 50;

    // ResistancePenaltyPerAreaLevel (AreaLevel, Penalty): the first level of each step.
    static readonly (int Level, int Penalty)[] PenaltySteps = [(65, -60), (60, -50), (54, -40), (45, -30), (33, -20), (16, -10)];

    /// <summary>The elemental resistance penalty in an area of this level (ResistancePenaltyPerAreaLevel).</summary>
    public static int ResistancePenalty(int areaLevel)
    {
        foreach (var (level, penalty) in PenaltySteps) if (areaLevel >= level) return penalty;
        return 0;
    }

    /// <summary>The share (0–1) of a physical hit of <paramref name="damage"/> that armour takes off:
    /// armour / (armour + 10 × damage), at most <paramref name="capPercent"/>.</summary>
    public static double ArmourReduction(double armour, double damage, int capPercent = PlayerMaxPhysicalReduction)
    {
        if (armour <= 0 || damage <= 0) return 0;
        return Math.Min(capPercent / 100.0, armour / (armour + ArmourRatio * damage));
    }

    /// <summary>The chance (percent) of a hit with <paramref name="accuracy"/> against <paramref name="evasion"/>:
    /// 1.25 × accuracy / (accuracy + 0.3 × evasion), between <see cref="MinHitChance"/> and 100.</summary>
    public static int HitChance(double accuracy, double evasion)
    {
        if (accuracy <= 0) return MinHitChance;
        double raw = accuracy * 1.25 / (accuracy + Math.Max(0, evasion) * 0.3) * 100;
        return (int)Math.Clamp(Math.Round(raw, MidpointRounding.AwayFromZero), MinHitChance, 100);
    }

    /// <summary>Accuracy at a distance (world units): full up to 20, then down linearly to −90 % at 90 and beyond.</summary>
    public static double AccuracyAtDistance(double accuracy, double distanceUnits)
    {
        double d = Math.Clamp(distanceUnits, AccuracyFalloffStartUnits, AccuracyFalloffEndUnits);
        double penalty = (d - AccuracyFalloffStartUnits) / (AccuracyFalloffEndUnits - AccuracyFalloffStartUnits) * MaxAccuracyRangePenalty / 100;
        return Math.Floor(accuracy * (1 - penalty) + 1e-9);   // 1 − 0.9 is 0.0999…: no point lost to the float
    }

    /// <summary>A player's accuracy rating: 6 a level and 8 a point of dexterity plus the flat stats, times the increase.</summary>
    public static double PlayerAccuracy(int level, int dexterity, int flat, int increasedPercent) =>
        Math.Max(0, (AccuracyPerLevel * Math.Max(1, level) + AccuracyPerDexterity * dexterity + flat) * (1 + increasedPercent / 100.0));

    /// <summary>A resistance as it applies: at most the maximum (itself at most 90), at least −200.</summary>
    public static int CappedResistance(int value, int maximum = BaseMaxResistance) =>
        Math.Clamp(value, ResistanceFloor, Math.Min(AbsoluteMaxResistance, maximum));

    /// <summary>A target's resistance after the hit's penetration: a positive resistance goes down to 0 at most; a
    /// negative one is left as it is (PoB2's calcPenResist with no minimum).</summary>
    public static int Penetrated(int resistance, int penetration) =>
        resistance > 0 && penetration > 0 ? Math.Max(0, resistance - penetration) : resistance;

    /// <summary>The factor a resistance leaves of the damage.</summary>
    public static double ResistFactor(int resistance) => 1 - resistance / 100.0;

    /// <summary>The block chance (percent): the shield's chance raised by the increase, at most the maximum (50 plus
    /// additional_maximum_block_%, never above 90).</summary>
    public static int BlockChance(int shieldBlock, int increasedPercent, int additionalMaximum)
    {
        if (shieldBlock <= 0) return 0;
        int maximum = Math.Min(AbsoluteMaxBlock, BaseMaxBlock + additionalMaximum);
        return Math.Clamp((int)Math.Floor(shieldBlock * (1 + increasedPercent / 100.0)), 0, maximum);
    }

    /// <summary>The critical hit chance (percent): (base + flat) × (1 + increased) × more, 0–100. The base is in
    /// hundredths of a percent (a weapon's or 500 unarmed).</summary>
    public static double CriticalChance(int baseHundredths, double flatPercent, int increasedPercent, double more = 1) =>
        Math.Clamp((baseHundredths / 100.0 + flatPercent) * (1 + increasedPercent / 100.0) * more, 0, 100);

    /// <summary>A critical hit's damage factor: 1 + bonus / 100 (the player's base bonus is 100, a monster's 30).</summary>
    public static double CriticalMultiplier(int bonusPercent) => 1 + Math.Max(0, bonusPercent) / 100.0;

    /// <summary>The energy shield's recharge delay (seconds) with energy_shield_delay_-% (faster start).</summary>
    public static double RechargeDelay(int fasterPercent) =>
        EnergyShieldRechargeDelaySeconds / Math.Max(0.01, 1 + fasterPercent / 100.0);

    /// <summary>Chance (percent, at most 100) that a hit shocks: its lightning damage's share of the ailment threshold × 25.</summary>
    public static double ShockChance(double damage, double threshold) =>
        threshold <= 0 ? 0 : Math.Min(100, damage / threshold * ShockChanceMultiplier);

    /// <summary>Chance (percent, at most 100) that a hit ignites: its fire damage's share of the threshold × 20.</summary>
    public static double IgniteChance(double damage, double threshold) =>
        threshold <= 0 ? 0 : Math.Min(100, damage / threshold * IgniteChanceMultiplier);

    /// <summary>A chill's magnitude (percent slow): 100 × the cold damage's share of the threshold × the effect, at most
    /// 50. PoB2 chills only above 1 % (cold over threshold / 100).</summary>
    public static double ChillEffect(double damage, double threshold, double effect = 1) =>
        threshold <= 0 ? 0 : Math.Min(ChillMaxEffect, ChillEffectMultiplier * damage / threshold * effect);

    /// <summary>The damage a leech counts: at most EffectiveMaxDamageForLeech.</summary>
    public static int LeechDamage(int damage) => Math.Min(damage, EffectiveMaxDamageForLeech);
}
