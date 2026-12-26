namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The player's endurance, frenzy and power charges (PORTING-POE2.md, wave 83; <see cref="SkillChargesPoe2"/>). A gain
/// shows the type's charge buff (0x1eb, BuffDefinitions frenzy_charge / power_charge / endurance_charge) with the count
/// in its stacks and the time left; a use of a skill that consumes a type (<see cref="SkillChargesPoe2.ConsumedBy"/>)
/// takes them in K0's engine before the behaviour runs, which reads how many with <see cref="ConsumedCharges"/>; the buff
/// goes (0x1ec) or is shown again with the rest. All end together when the type's timer runs out (the buff's own end).
/// The sources (kills, heavy stuns, skills, supports, passives, charms) are wave 95's (InstanceSessionPoe2.ChargeSources.cs);
/// <see cref="GainCharges"/> is the entry for them (and for tests).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private readonly SkillChargesPoe2 _charges = new();
    private readonly int[] _consumedCharges = new int[3];

    /// <summary>The player's charges of a type at <paramref name="now"/>.</summary>
    public int Charges(ChargeTypePoe2 type, double now) { lock (_lock) return _charges.Count(type, now); }

    /// <summary>Effective charge count for this use, including saved charges and doubled benefits.
    /// The actual balance is always read from Charges.</summary>
    internal int ConsumedCharges(ChargeTypePoe2 type) => _consumedCharges[(int)type];

    /// <summary>Gives the player <paramref name="amount"/> charges of a type (up to the maximum; the timer is refreshed)
    /// and returns the charge buff with the new count. Takes the session's lock.</summary>
    public IReadOnlyList<byte[]> GainCharges(ChargeTypePoe2 type, int amount, double now)
    {
        lock (_lock) return [.. GainChargesNow(type, amount, now)];
    }

    // Wave 95: the maximum, the duration and the gain modifiers come from the player's stats (ChargeSources.cs).
    internal IEnumerable<byte[]> GainChargesNow(ChargeTypePoe2 type, int amount, double now) => GainChargesWithStats(type, amount, now, null);

    // Takes up to `most` charges of a type: the buff goes, or comes back with the rest and its time left.
    internal IEnumerable<byte[]> ConsumeCharges(ChargeTypePoe2 type, int most, double now, out int taken)
    {
        taken = _charges.Consume(type, most, now);
        if (taken == 0) return [];
        int left = _charges.Count(type, now);
        return left > 0
            ? ApplyBuff(PlayerId, SkillChargesPoe2.BuffId(type), _charges.Ends(type) - now, now, stacks: left)
            : RemoveBuff(PlayerId, SkillChargesPoe2.BuffId(type));
    }

    // K0's engine, after the cost and the cooldown: the charges the cast's skill and supports consume.
    private List<byte[]> ConsumeSkillCharges(SkillCastPoe2 cast, double now)
    {
        Array.Clear(_consumedCharges);
        var sent = new List<byte[]>();
        var own = new HashSet<string>(StringComparer.Ordinal);
        foreach (var set in cast.Effect?.Sets ?? []) { own.UnionWith(set.Stats.Keys); own.UnionWith(set.Flags); }
        foreach (var set in cast.Combat?.Sets ?? []) own.UnionWith(set.Stats.Keys);
        // Barrage may lack its per-charge stat on older extracts. Use the same plan so
        // Inhibitor cannot be bypassed by a second debit in the behaviour.
        if (cast.Key == "BarragePlayer") own.Add("empower_barrage_number_of_barrage_repeats_per_frenzy_charge");
        SpendCharges(own, cast.ResolvedSupports, now, sent);
        return sent;
    }

    private void SpendCharges(IEnumerable<string> own, SkillModifiers? m, double now, List<byte[]> sent)
    {
        var stats = m?.Stats;
        int keep = stats?.GetValueOrDefault("charge_skip_consume_chance_%") ?? 0;
        int twice = stats?.GetValueOrDefault("chance_%_to_double_effect_of_removing_charges") ?? 0;
        foreach (var (type, most) in SkillChargesPoe2.ConsumedBy(own, stats?.Keys))
        {
            int count = Math.Min(most, _charges.Count(type, now));
            if (count <= 0) continue;
            int remove = count;
            if (keep > 0)
                for (int n = 0; n < count; n++)
                    if (Roll(keep)) remove--;
            if (remove > 0) sent.AddRange(ConsumeCharges(type, remove, now, out _));
            int effective = _consumedCharges[(int)type] = Roll(twice) ? count * 2 : count;
            if (type == ChargeTypePoe2.Endurance && m?.Rally > 0)
                sent.AddRange(RecoverPlayer(InstanceCombatPoe2.LifePool, _maximumLife * (m.Rally / 100d) * effective));
        }
    }

    // Resolve once at payment. A saved charge still powers the use, and two
    // supports asking for a single frenzy charge share the same debit.
    private double ChargedSupportSpeed(SkillModifiers m, bool channel)
    {
        var benefit = (Power: ConsumedCharges(ChargeTypePoe2.Power), Frenzy: ConsumedCharges(ChargeTypePoe2.Frenzy));
        if (channel) benefit = _channelCharges ??= benefit;
        var (power, frenzy) = benefit;
        m.CriticalChanceMore *= 1 + m.PowerCrit * power / 100d;
        m.ChargedBreak = frenzy * m.FrenzyBreak;
        return 1 + m.FrenzySpeed * frenzy / 100d;
    }

    private double SpendAttackCharges(SkillModifiers m, double now, bool channel)
    {
        if (m.PowerCrit == 0 && m.FrenzySpeed == 0 && m.FrenzyBreak == 0 && m.Rally == 0) return 1;
        if (channel && _channelCharges.HasValue) return ChargedSupportSpeed(m, true);
        Array.Clear(_consumedCharges);
        var sent = new List<byte[]>();
        SpendCharges([], m, now, sent);
        if (sent.Count > 0) Schedule(now, _ => sent);
        return ChargedSupportSpeed(m, channel);
    }
}
