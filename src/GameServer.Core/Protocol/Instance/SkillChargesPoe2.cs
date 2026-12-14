namespace GameServer.Core.Protocol.Instance;

/// <summary>PoE2's three charge types (BuffDefinitions <c>endurance_charge</c> row 31, <c>frenzy_charge</c> 30,
/// <c>power_charge</c> 32 on build 26744644, data/poe2/buffs.json).</summary>
public enum ChargeTypePoe2 { Endurance, Frenzy, Power }

/// <summary>
/// The player's endurance, frenzy and power charges (PORTING-POE2.md, wave 83), kept by the server: a count up to the
/// maximum and one timer per type, which a gain refreshes and at whose end all the type's charges go (PoE's rule).
/// Skills consume them on use (<see cref="ConsumedBy"/>). The client shows them as the charge buff with the count in its
/// stacks (InstanceSessionPoe2.Charges.cs). Not thread-safe: the session's lock guards it.
/// </summary>
public sealed class SkillChargesPoe2
{
    /// <summary>The base maximum of each type: Metadata/Characters/Character.ot's <c>max_endurance_charges = 3</c>,
    /// <c>max_frenzy_charges = 3</c>, <c>max_power_charges = 3</c> (build 26744644, wave 95).</summary>
    public const int BaseMaximum = 3;

    /// <summary>The base duration of a charge, in seconds: 15 (the PoE2 wiki's charge pages, 0.2.0 "changed to 15 seconds
    /// from 20"). Character.ot holds no duration and no table read here does; the client does not time charges itself (the
    /// server's buff carries the time).</summary>
    public const double BaseSeconds = 15;

    /// <summary>The added maximum of a type from the player's stats (by Stats Id): <c>max_{type}_charges</c> (the passives'
    /// and items' "+1 to Maximum … Charges", the same stat Character.ot sets) and the combined
    /// <c>maximum_frenzy_power_endurance_charges</c>.</summary>
    public static int AddedMaximumOf(ChargeTypePoe2 type, Func<string, int> stat) =>
        stat($"max_{Word(type)}s") + stat("maximum_frenzy_power_endurance_charges");

    /// <summary>A gained charge's duration in seconds: <see cref="BaseSeconds"/> × (100 + <c>charge_duration_+%</c> + the
    /// type's own increase: <c>endurance_charge_duration_+%</c>, <c>base_frenzy_charge_duration_+%</c>,
    /// <c>power_charge_duration_+%</c>) / 100, at least 0.</summary>
    public static double SecondsOf(ChargeTypePoe2 type, Func<string, int> stat)
    {
        int increased = stat("charge_duration_+%") + type switch
        {
            ChargeTypePoe2.Endurance => stat("endurance_charge_duration_+%"),
            ChargeTypePoe2.Frenzy => stat("base_frenzy_charge_duration_+%"),
            _ => stat("power_charge_duration_+%"),
        };
        return Math.Max(0, BaseSeconds * (100 + increased) / 100.0);
    }

    readonly int[] _count = new int[3];
    readonly double[] _ends = new double[3];
    readonly int[] _addedMaximum = new int[3];

    /// <summary>The BuffDefinitions Id of a type's buff.</summary>
    public static string BuffId(ChargeTypePoe2 type) => type switch
    {
        ChargeTypePoe2.Endurance => "endurance_charge",
        ChargeTypePoe2.Frenzy => "frenzy_charge",
        _ => "power_charge",
    };

    /// <summary>The stat name word of a type (frenzy_charge, power_charge, endurance_charge).</summary>
    public static string Word(ChargeTypePoe2 type) => BuffId(type);

    /// <summary>The most charges of a type (the base and any added: maximum_*_charges modifiers the caller adds).</summary>
    public int Maximum(ChargeTypePoe2 type) => Math.Max(0, BaseMaximum + _addedMaximum[(int)type]);

    /// <summary>Adds (or takes away) to a type's maximum; the count is cut down to it.</summary>
    public void SetAddedMaximum(ChargeTypePoe2 type, int added)
    {
        _addedMaximum[(int)type] = added;
        _count[(int)type] = Math.Min(_count[(int)type], Maximum(type));
    }

    /// <summary>The charges of a type at <paramref name="now"/> (0 once their timer has run out).</summary>
    public int Count(ChargeTypePoe2 type, double now) => now < _ends[(int)type] ? _count[(int)type] : 0;

    /// <summary>When a type's charges end (meaningful while <see cref="Count"/> is above 0).</summary>
    public double Ends(ChargeTypePoe2 type) => _ends[(int)type];

    /// <summary>Gains <paramref name="amount"/> charges (up to the maximum) and refreshes the type's timer to
    /// <paramref name="seconds"/> from now. Returns the new count; at the maximum the timer is still refreshed.</summary>
    public int Gain(ChargeTypePoe2 type, int amount, double now, double seconds = BaseSeconds)
    {
        int i = (int)type, have = Count(type, now);
        if (amount <= 0 || Maximum(type) == 0) return have;
        _count[i] = Math.Min(Maximum(type), have + amount);
        _ends[i] = now + Math.Max(0, seconds);
        return _count[i];
    }

    /// <summary>Takes up to <paramref name="most"/> charges of a type (int.MaxValue: all). Returns how many were taken;
    /// the rest keep their timer.</summary>
    public int Consume(ChargeTypePoe2 type, int most, double now)
    {
        int i = (int)type, have = Count(type, now), taken = Math.Clamp(most, 0, have);
        _count[i] = have - taken;
        if (_count[i] == 0) _ends[i] = 0;
        return taken;
    }

    /// <summary>All charges lost (death, leaving the area).</summary>
    public void Clear()
    {
        Array.Clear(_count);
        Array.Clear(_ends);
    }

    /// <summary>A pause: the timers do not run during it.</summary>
    public void Shift(double seconds)
    {
        for (int i = 0; i < 3; i++) if (_count[i] > 0) _ends[i] += seconds;
    }

    /// <summary>
    /// The charges a skill consumes on use, from its stat names (the skill's own and its supports'), our reading of
    /// PoE2's wording since the data has no "consumes" column: a stat that names consuming a type
    /// (<c>skill_consume_frenzy_charge_to_…</c>, <c>support_consume_power_charge_to_…</c>) takes one, unless it counts
    /// them (<c>…_per_frenzy_charge_consumed</c>, <c>consume_endurance_charges_on_use_…</c>), which takes all; an active
    /// skill's own stat that scales with a type (<c>lightning_strike_damage_+%_final_per_power_charge</c>,
    /// <c>flicker_strike_additional_flickers_from_power_charges</c>, <c>…_projectile_count_multiplier_per_frenzy_charge</c>)
    /// takes all of it too. Nothing when a stat says the skill cannot consume charges. Generators
    /// (<c>chance_to_gain_…</c>, <c>…_cannot_generate_…</c>), the maximum, the durations and the periodic consumers
    /// (<c>consume_frenzy_power_and_endurance_charge_every_x_ms</c>) are not consumption on use.
    /// </summary>
    /// <param name="skillStats">The active skill's own stat names (scaling stats count only here).</param>
    /// <param name="supportStats">Its supports' stat names.</param>
    /// <returns>Each type consumed, with the most taken (int.MaxValue: all).</returns>
    public static IReadOnlyDictionary<ChargeTypePoe2, int> ConsumedBy(IEnumerable<string> skillStats, IEnumerable<string>? supportStats = null)
    {
        var result = new Dictionary<ChargeTypePoe2, int>();
        var own = skillStats.ToList();
        var all = own.Concat(supportStats ?? []).ToList();
        if (all.Any(s => s.Contains("cannot_consume") && s.Contains("charge"))) return result;
        void Take(ChargeTypePoe2 t, int n) => result[t] = Math.Max(result.GetValueOrDefault(t), n);
        foreach (var raw in all)
        {
            string name = raw.ToLowerInvariant();
            // A drain over time while channelling or a buff (…_per_X_ms, …_every_x_ms) is not a use's consumption.
            if (!name.Contains("consum") || name.Contains("every_x_ms") || name.Contains("per_x_ms") || name.Contains("cannot_")) continue;
            foreach (var t in Enum.GetValues<ChargeTypePoe2>())
            {
                string w = Word(t);
                int at = name.IndexOf(w, StringComparison.Ordinal), gain = name.IndexOf("gain", StringComparison.Ordinal);
                // Disengage's consume_parry_debuff_on_hit_to_gain_X_frenzy_charges consumes a debuff to gain charges.
                if (at < 0 || (gain >= 0 && gain < at)) continue;
                bool counts = name.Contains("_per_" + w) || name.Contains(w + "s_consumed") || name.Contains(w + "_consumed")
                    || name.Contains(w + "s_on_use") || name.Contains("per_additional");
                Take(t, counts ? int.MaxValue : 1);
            }
        }
        foreach (var name in own)
        {
            if (name.Contains("consum") || NotConsumption(name)) continue;
            foreach (var t in Enum.GetValues<ChargeTypePoe2>())
            {
                string w = Word(t);
                if (name.Contains("_per_" + w) || name.Contains("_per_removable_" + w) || name.Contains("from_" + w + "s")
                    || name.Contains("if_no_" + w + "s"))
                    Take(t, int.MaxValue);
            }
        }
        return result;
    }

    // An active skill's stats about gaining, keeping or the maximum of charges, a buff's periodic drain, or a mastery's
    // bonus while you have them: not a use's consumption.
    static bool NotConsumption(string name) =>
        name.Contains("gain") || name.Contains("generate") || name.StartsWith("maximum") || name.Contains("_maximum_")
        || name.Contains("duration_per") || name.Contains("charge_duration") || name.Contains("every_x_ms")
        || name.StartsWith("charge_mastery") || name.Contains("cannot_") || name.Contains("_with_");
}
