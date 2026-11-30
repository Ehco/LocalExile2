using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// PoE2's flask and charm rules (PORTING-POE2.md, wave 95): the charges a kill gives, what a use costs and recovers, and
/// what sets a charm off. Pure functions over the item's own (local) stats and the player's stats, both by Stats Id.
/// <list type="bullet">
/// <item>Kills: a monster's Power is 1 for a normal monster, 2 magic, 5 rare and always 20 for a unique (poe2db
/// "Monster Power"; the per-variety base power is not in a table we read, so it is 1). A kill gives every flask
/// <c>monster_base_flask_charges_percent_of_monster_power</c> % of the Power: 50 from Metadata/Monsters/Monster.ot, plus
/// the rarity's innate mod (MonsterMagic6 50, MonsterRare6 150, MonsterUnique6 150, data/poe2/monster-mods.json), so half
/// the Power for a normal monster, the Power for a magic one and twice it for a rare or unique one (poe2db "Flasks"). A
/// charm gets half the Power (poe2db "Charms"). Fractions are kept per flask by the server.</item>
/// <item>A use: the charges spent and held (ComponentCharges with local and global "charges used" / "maximum charges"),
/// the life or mana recovered (the base, plus quality, local and global "amount recovered", the low-life and low-mana
/// prefixes), over the recovery time (local recovery speed and the global recovery rate), the instant share (Simmering
/// to Bubbling, Seething, the uniques' instant recovery), and the life or mana a "costs" prefix takes.</item>
/// <item>Charms: the implicit names the trigger (<see cref="CharmTrigger"/>); its duration is the Flasks RecoveryTime with
/// local and global duration and quality.</item>
/// </list>
/// </summary>
public static class Poe2FlaskRules
{
    /// <summary>Metadata/Monsters/Monster.ot <c>monster_base_flask_charges_percent_of_monster_power = 50</c>.</summary>
    public const int BaseFlaskChargePercentOfPower = 50;

    /// <summary>The flask kinds by Flasks Type (1 life, 2 mana, 3 charm).</summary>
    public enum Kind { Life = 1, Mana = 2, Charm = 3 }

    public static Kind KindOf(Poe2Items.FlaskValues flask) => flask.Type switch
    {
        1 => Kind.Life,
        2 => Kind.Mana,
        _ => Kind.Charm,
    };

    /// <summary>A monster's Power by rarity (poe2db "Monster Power": rarity multipliers normal 1, magic 2, rare 5; a
    /// unique always 20).</summary>
    public static double MonsterPower(MonsterRarity rarity) => rarity switch
    {
        MonsterRarity.Magic => 2,
        MonsterRarity.Rare => 5,
        MonsterRarity.Unique => 20,
        _ => 1,
    };

    /// <summary>The rarity's innate <c>monster_base_flask_charges_percent_of_monster_power</c> (MonsterMagic6 50,
    /// MonsterRare6 150, MonsterUnique6 150), added to <see cref="BaseFlaskChargePercentOfPower"/>.</summary>
    public static int RarityFlaskChargePercent(MonsterRarity rarity) => rarity switch
    {
        MonsterRarity.Magic => 50,
        MonsterRarity.Rare or MonsterRarity.Unique => 150,
        _ => 0,
    };

    /// <summary>The charges a kill gives each flask before modifiers: Power × (50 + the rarity's %) / 100 (0.5, 2, 10,
    /// 40).</summary>
    public static double FlaskChargesOnKill(MonsterRarity rarity) =>
        MonsterPower(rarity) * (BaseFlaskChargePercentOfPower + RarityFlaskChargePercent(rarity)) / 100.0;

    /// <summary>The charges a kill gives each charm before modifiers: half the Power (0.5, 1, 2.5, 10).</summary>
    public static double CharmChargesOnKill(MonsterRarity rarity) => MonsterPower(rarity) / 2;

    static int Get(IReadOnlyDictionary<string, int>? stats, string id) => stats is not null && stats.TryGetValue(id, out int v) ? v : 0;

    /// <summary>The factor on the charges a flask or charm gains (kills and generation): 1 + (the global and the kind's
    /// "charges gained" increases + the item's local_charges_added_+%) / 100, times the killing skill's supports' "more"
    /// (<paramref name="killingBlow"/>: Rapid Concoction / Bounty's <c>support_*_charges_gained_+%_final_from_killing_blow</c>)
    /// and the Primalist's final charm modifier.</summary>
    public static double ChargeGainFactor(Kind kind, IReadOnlyDictionary<string, int>? local, IReadOnlyDictionary<string, int>? player,
        IReadOnlyDictionary<string, int>? killingBlow = null)
    {
        int increased = Get(local, "local_charges_added_+%") + kind switch
        {
            Kind.Life => Get(player, "flask_charges_gained_+%") + Get(player, "life_flask_charges_gained_+%"),
            Kind.Mana => Get(player, "flask_charges_gained_+%") + Get(player, "mana_flask_charges_gained_+%"),
            _ => Get(player, "charm_charges_gained_+%"),
        };
        double more = kind switch
        {
            Kind.Life => 1 + Get(killingBlow, "support_life_flask_charges_gained_+%_final_from_killing_blow") / 100.0,
            Kind.Mana => 1 + Get(killingBlow, "support_mana_flask_charges_gained_+%_final_from_killing_blow") / 100.0,
            _ => (1 + Get(killingBlow, "support_charm_charges_gained_+%_final_from_killing_blow") / 100.0)
                * (1 + Get(player, "primalist_charm_charges_gained_+%_final") / 100.0),
        };
        return Math.Max(0, 1 + increased / 100.0) * Math.Max(0, more);
    }

    /// <summary>The charges a flask or charm generates per minute: the item's <c>local_flask_gain_X_charges_every_minute</c>
    /// and the player's <c>generate_x_charges_for_{life_flasks,mana_flasks,charms,any_flask}_per_minute</c>.</summary>
    public static int ChargesPerMinute(Kind kind, IReadOnlyDictionary<string, int>? local, IReadOnlyDictionary<string, int>? player) =>
        Get(local, "local_flask_gain_X_charges_every_minute") + kind switch
        {
            Kind.Life => Get(player, "generate_x_charges_for_life_flasks_per_minute") + Get(player, "generate_x_charges_for_any_flask_per_minute"),
            Kind.Mana => Get(player, "generate_x_charges_for_mana_flasks_per_minute") + Get(player, "generate_x_charges_for_any_flask_per_minute"),
            _ => Get(player, "generate_x_charges_for_charms_per_minute"),
        };

    /// <summary>
    /// A use of a flask or charm with its mods and the player's stats.
    /// </summary>
    /// <param name="MaxCharges">The charges it holds: ComponentCharges × (100 + local_max_charges_+%) / 100.</param>
    /// <param name="PerUse">The charges a use takes: ComponentCharges PerCharge × (100 + local_charges_used_+% + the global
    /// and the kind's "charges used") / 100, at least 1.</param>
    /// <param name="Life">The life it recovers in all (0 for a mana flask or a charm).</param>
    /// <param name="Mana">The mana it recovers in all.</param>
    /// <param name="Seconds">The time the recovery takes (the life flask's 3 s, faster with recovery speed and rate).</param>
    /// <param name="Instant">The share recovered at once (0 to 1).</param>
    /// <param name="LifeCost">The life a "costs life" prefix takes on use (Aged … Caustic: 15 % of the mana recovery).</param>
    /// <param name="ManaCost">The mana a "costs mana" prefix takes on use (Impairing … Sapping).</param>
    /// <param name="CharmSeconds">A charm's effect duration (0 for a flask).</param>
    public sealed record Use(int MaxCharges, int PerUse, double Life, double Mana, double Seconds, double Instant, double LifeCost,
        double ManaCost, double CharmSeconds);

    /// <summary>The use of <paramref name="flask"/> (an item of quality <paramref name="quality"/>) with its local stats and
    /// the player's; <paramref name="lowLife"/> and <paramref name="lowMana"/> are the player's state when it is used.</summary>
    public static Use UseOf(Poe2Items.FlaskValues flask, int quality, IReadOnlyDictionary<string, int>? local,
        IReadOnlyDictionary<string, int>? player, bool lowLife = false, bool lowMana = false)
    {
        var kind = KindOf(flask);
        int max = flask.MaxCharges * (100 + Get(local, "local_max_charges_+%")) / 100;
        int used = Get(local, "local_charges_used_+%") + kind switch
        {
            Kind.Life => Get(player, "flask_charges_used_+%"),
            Kind.Mana => Get(player, "flask_charges_used_+%") + Get(player, "flask_mana_charges_used_+%"),
            _ => Get(player, "charm_charges_used_+%"),
        };
        int perUse = Math.Max(1, flask.PerCharge * (100 + used) / 100);
        if (kind == Kind.Charm)
        {
            int duration = 100 + Get(local, "local_charm_duration_+%") + quality + Get(player, "charm_duration_+%");
            return new(max, perUse, 0, 0, 0, 0, 0, 0, Math.Max(0, flask.RecoveryTenths / 10.0 * duration / 100));
        }
        int common = 100 + quality + Get(local, "local_flask_amount_to_recover_+%") + Get(player, "flask_life_and_mana_to_recover_+%");
        double life = 0, mana = 0;
        if (kind == Kind.Life && Get(player, "base_life_flasks_do_not_recover_life") == 0)
        {
            int more = common + Get(local, "local_flask_life_to_recover_+%") + Get(player, "flask_life_to_recover_+%")
                + (lowLife ? Get(local, "local_flask_amount_to_recover_+%_when_on_low_life") + Get(player, "life_recovery_+%_from_flasks_while_on_low_life") : 0);
            life = flask.LifePerUse * Math.Max(0, more) / 100.0;
        }
        if (kind == Kind.Mana)
        {
            int more = common + Get(local, "local_flask_mana_to_recover_+%") + Get(player, "flask_mana_to_recover_+%")
                + (lowMana ? Get(local, "local_flask_amount_to_recover_+%_when_on_low_mana") : 0);
            mana = flask.ManaPerUse * Math.Max(0, more) / 100.0;
        }
        int rate = 100 + Get(local, "local_flask_recovery_speed_+%")
            + (kind == Kind.Life ? Get(player, "flask_life_recovery_rate_+%") : Get(player, "flask_mana_recovery_rate_+%"));
        double seconds = flask.RecoveryTenths / 10.0 * 100 / Math.Max(1, rate);
        bool full = Get(local, "local_flask_recovers_instantly") != 0
            || (kind == Kind.Life && (Get(player, "life_flask_recovery_is_instant") != 0
                || (lowLife && Get(player, "life_flask_recovery_is_instant_while_on_low_life") != 0)))
            || (kind == Kind.Mana && lowMana && Get(player, "mana_flask_recovery_is_instant_while_on_low_mana") != 0);
        double instant = full ? 1 : Math.Clamp(Get(local, "local_flask_recovery_amount_%_to_recover_instantly") / 100.0, 0, 1);
        double manaCost = life * Get(local, "local_flask_removes_%_of_life_recovery_from_mana_on_use") / 100.0;
        double lifeCost = mana * Get(local, "local_flask_removes_%_of_mana_recovery_from_life_on_use") / 100.0;
        return new(max, perUse, life, mana, seconds, instant, lifeCost, manaCost, 0);
    }

    /// <summary>What sets a charm off (its implicit's <c>local_flask_use_on_…</c> / <c>local_charm_trigger_when_…</c>).</summary>
    public enum CharmTrigger
    {
        None, Frozen, Bleeding, Poisoned, Ignited, Shocked, Stunned, Slowed, Cursed, FireDamage, ColdDamage, LightningDamage,
        ChaosDamage, KilledRareOrUnique,
    }

    /// <summary>The trigger a charm's stats name (its implicit), or <see cref="CharmTrigger.None"/>.</summary>
    public static CharmTrigger TriggerOf(IReadOnlyDictionary<string, int>? local)
    {
        if (local is null) return CharmTrigger.None;
        foreach (var (id, value) in local)
        {
            if (value == 0) continue;
            var t = id switch
            {
                "local_flask_use_on_affected_by_freeze" => CharmTrigger.Frozen,
                "local_flask_use_on_affected_by_bleed" => CharmTrigger.Bleeding,
                "local_flask_use_on_affected_by_poison" => CharmTrigger.Poisoned,
                "local_flask_use_on_affected_by_ignite" => CharmTrigger.Ignited,
                "local_flask_use_on_affected_by_shock" => CharmTrigger.Shocked,
                "local_flask_use_on_stunned" => CharmTrigger.Stunned,
                "local_flask_use_on_affected_by_slow" => CharmTrigger.Slowed,
                "local_charm_trigger_when_cursed" => CharmTrigger.Cursed,
                "local_flask_use_on_fire_damage_taken" => CharmTrigger.FireDamage,
                "local_flask_use_on_cold_damage_taken" => CharmTrigger.ColdDamage,
                "local_flask_use_on_lightning_damage_taken" => CharmTrigger.LightningDamage,
                "local_flask_use_on_chaos_damage_taken" => CharmTrigger.ChaosDamage,
                "local_flask_use_on_killing_rare_or_unique_enemy" => CharmTrigger.KilledRareOrUnique,
                _ => CharmTrigger.None,
            };
            if (t != CharmTrigger.None) return t;
        }
        return CharmTrigger.None;
    }

    /// <summary>The trigger an ailment on the player is for a charm.</summary>
    public static CharmTrigger TriggerOf(PlayerAilmentPoe2 ailment) => ailment switch
    {
        PlayerAilmentPoe2.Freeze => CharmTrigger.Frozen,
        PlayerAilmentPoe2.Bleed => CharmTrigger.Bleeding,
        PlayerAilmentPoe2.Poison => CharmTrigger.Poisoned,
        PlayerAilmentPoe2.Ignite => CharmTrigger.Ignited,
        PlayerAilmentPoe2.Shock => CharmTrigger.Shocked,
        PlayerAilmentPoe2.Stun or PlayerAilmentPoe2.HeavyStun => CharmTrigger.Stunned,
        PlayerAilmentPoe2.Slow or PlayerAilmentPoe2.Chill => CharmTrigger.Slowed,
        PlayerAilmentPoe2.Curse => CharmTrigger.Cursed,
        _ => CharmTrigger.None,
    };

    /// <summary>The ailments a charm's buff (BuffDefinitions <c>utility_charm_*_immunity</c>) keeps off the player while it
    /// lasts.</summary>
    public static IReadOnlyList<PlayerAilmentPoe2> ImmunitiesOf(string buffId) => buffId switch
    {
        "utility_charm_freeze_immunity" => [PlayerAilmentPoe2.Freeze],
        "utility_charm_chill_immunity" => [PlayerAilmentPoe2.Chill],
        "utility_charm_bleeding_immunity" => [PlayerAilmentPoe2.Bleed],
        "utility_charm_poison_immunity" => [PlayerAilmentPoe2.Poison],
        "utility_charm_ignite_immunity" or "utility_charm_burning_immunity" => [PlayerAilmentPoe2.Ignite],
        "utility_charm_shock_immunity" => [PlayerAilmentPoe2.Shock],
        "utility_charm_stun_immunity" => [PlayerAilmentPoe2.Stun, PlayerAilmentPoe2.HeavyStun],
        "utility_charm_slow_immunity" => [PlayerAilmentPoe2.Slow],
        "utility_charm_curse_immunity" => [PlayerAilmentPoe2.Curse],
        _ => [],
    };
}

/// <summary>What can befall the player that a charm answers (wave 95's hook for the player's ailments,
/// <see cref="InstanceSessionPoe2.OnPlayerAilment"/>).</summary>
public enum PlayerAilmentPoe2 { Freeze, Chill, Ignite, Shock, Bleed, Poison, Stun, HeavyStun, Slow, Curse, Electrocute }
