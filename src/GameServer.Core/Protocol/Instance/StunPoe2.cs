namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// PoE2's light stun, heavy stun and "primed for stun" (PORTING-POE2.md, wave 82), for monsters hit by the player and the
/// player hit by monsters. The numbers come from the game data where it has them:
/// <list type="bullet">
/// <item><c>Metadata/Monsters/Monster.ot</c> Stats: <c>base_heavy_stun_duration_ms = 2000</c>,
/// <c>stun_base_duration_override_ms = 500</c> (a light stun), <c>poise_decay_delay_ms = 8000</c>,
/// <c>poise_decay_%_per_second = 5</c>, and the monsters' own hits <c>physical_hit_damage_stun_multiplier_+%_final_from_ot
/// = 100</c> and <c>melee_hit_damage_stun_multiplier_+%_final_from_ot = 33</c>.</item>
/// <item>poe2db's Stun page: a hit of 100 % of the threshold has a 100 % light stun chance, scaling down linearly, and a
/// chance under 15 % counts as none; the player's physical and melee damage each have 50 % more light stun chance and
/// heavy stun build-up; normal, magic, rare and unique monsters are primed for stun at 40, 50, 60 and 70 % build-up.</item>
/// </list>
/// Ours (no source): the threshold is the target's maximum life for monsters and players alike (the client's
/// poise_threshold is a virtual stat from base_poise_threshold that the server does not compute); the player uses the
/// monsters' durations and decay; a heavy-hitting blow (stun multiplier ≥ <see cref="CrushingStunPercent"/>) on a primed
/// target heavy-stuns it at once (the crushing blow).
/// </summary>
public static class StunPoe2
{
    public const double LightStunSeconds = 0.5, HeavyStunSeconds = 2, DecayDelaySeconds = 8, DecaySharePerSecond = 0.05;

    /// <summary>A light stun chance under this share of 1 is no chance.</summary>
    public const double MinimumLightStunChance = 0.15;

    /// <summary>The player's hits: physical damage and melee hits each build up 50 % more.</summary>
    public const double PlayerPhysicalMore = 1.5, PlayerMeleeMore = 1.5;

    /// <summary>The monsters' hits (Monster.ot): physical 100 % more, melee 33 % more.</summary>
    public const double MonsterPhysicalMore = 2, MonsterMeleeMore = 1.33;

    /// <summary>A hit with at least this stun multiplier (%) on a primed target heavy-stuns it (ours).</summary>
    public const int CrushingStunPercent = 100;

    /// <summary>Animation.datc64 rows (build 26744644) the client plays for S→C 0x1fc: TakeHit (a light stun) and
    /// HeavyStun.</summary>
    public const ushort TakeHitAnimation = 5, HeavyStunAnimation = 231;

    /// <summary>Client stat keys (Stats.datc64 row + 1, build 26744644): is_light_stunned (row 18050), is_heavy_stunned
    /// (18051), poise_threshold (17374, virtual: the stun bar's denominator).</summary>
    public const uint IsLightStunnedKey = 0x4683, IsHeavyStunnedKey = 0x4684, PoiseThresholdKey = 0x43df;

    /// <summary>The share of the threshold at which a monster of this rarity is primed for stun.</summary>
    public static double PrimedShare(MonsterRarity rarity) => rarity switch
    {
        MonsterRarity.Magic => 0.5,
        MonsterRarity.Rare => 0.6,
        MonsterRarity.Unique => 0.7,
        _ => 0.4,
    };

    /// <summary>A hit's stun damage: its damage at the hit's stun multiplier, times the attacker's physical and melee more.</summary>
    public static double StunDamage(int damage, int stunPercent, bool physical, bool melee, bool byPlayer)
    {
        double d = AttacksPoe2.StunBuildup(damage, stunPercent);
        if (physical) d *= byPlayer ? PlayerPhysicalMore : MonsterPhysicalMore;
        if (melee) d *= byPlayer ? PlayerMeleeMore : MonsterMeleeMore;
        return d;
    }

    /// <summary>The light stun chance (0–1) of a hit of <paramref name="stunDamage"/> against <paramref name="threshold"/>.</summary>
    public static double LightStunChance(double stunDamage, double threshold)
    {
        if (threshold <= 0 || stunDamage <= 0) return 0;
        double chance = stunDamage / threshold;
        return chance < MinimumLightStunChance ? 0 : Math.Min(1, chance);
    }

    public const ushort ActorAnimationId = 0x1fc;

    /// <summary>
    /// S→C 0x1fc (world group, vtable 0x1434fe658, reader 0x141f796c0; the Actor handler 0x142159130 case 0x1fc): PoE1's
    /// actor animation 0x1d1 (the TakeHit recovery seen live on PoE1) with a u16 row and no bool. Object header, u32 BE
    /// float bits (the duration in seconds, +0x20), u16 BE Animation row (+0x24). The handler calls the Actor's vtable
    /// +0x100 (0x141e601a0) with (duration, row, 0): it drops the queued actions, cancels the current one and plays the
    /// row's animation for the duration, blocking action starts until then.
    /// </summary>
    public static byte[] ActorAnimation(uint objectId, float seconds, ushort animation) =>
        new Login.LoginWriter().U16(ActorAnimationId).U32(objectId).U32(0).U8(0).U16(0)
            .U32(BitConverter.SingleToUInt32Bits(seconds)).U16(animation).ToArray();

    public enum Outcome { None, Light, Heavy }

    /// <summary>One target's heavy stun build-up (its poise) and stun.</summary>
    public sealed class Poise
    {
        public double Buildup, LastHit = double.NegativeInfinity, StunnedUntil = double.NegativeInfinity;
        public bool Heavy;

        /// <summary>The build-up decays <see cref="DecaySharePerSecond"/> of the threshold per second, from
        /// <see cref="DecayDelaySeconds"/> after the last hit (as the client's poise decay, Actor +0x4d8).</summary>
        public void Decay(double threshold, double now)
        {
            double from = Math.Max(LastHit + DecayDelaySeconds, StunnedUntil);
            if (Buildup <= 0 || now <= from) return;
            double since = now - Math.Max(from, _decayedTo);
            if (since > 0) Buildup = Math.Max(0, Buildup - threshold * DecaySharePerSecond * since);
            _decayedTo = now;
        }

        private double _decayedTo = double.NegativeInfinity;

        public bool Stunned(double now) => now < StunnedUntil;

        public bool HeavyStunned(double now) => Heavy && now < StunnedUntil;

        public bool Primed(double threshold, MonsterRarity rarity) => threshold > 0 && Buildup >= threshold * PrimedShare(rarity);

        /// <summary>A hit: its stun damage builds up (none while heavy-stunned); a full build-up, or a crushing blow on a
        /// primed target, heavy-stuns and starts it again; else the light stun chance (rolled with <paramref name="roll"/>,
        /// called only for a chance strictly between 0 and 1) interrupts. A stun never shortens one in progress.</summary>
        public Outcome Hit(double stunDamage, double threshold, MonsterRarity rarity, int stunPercent, Func<double> roll, double now,
            bool canLightStun = true, double buildupScale = 1)
        {
            if (threshold <= 0 || stunDamage <= 0) return Outcome.None;
            Decay(threshold, now);
            LastHit = now;
            if (HeavyStunned(now)) return Outcome.None;
            bool primed = Primed(threshold, rarity);
            // The heavy stun bar gains the stun damage × buildupScale (wave 92: GameConstants HeavyStunDamageScale with
            // the client's bar); the light stun chance takes the stun damage itself.
            Buildup += stunDamage * buildupScale;
            if (Buildup >= threshold || primed && stunPercent >= CrushingStunPercent)
            {
                Buildup = 0;
                (StunnedUntil, Heavy) = (Math.Max(StunnedUntil, now + HeavyStunSeconds), true);
                return Outcome.Heavy;
            }
            double chance = canLightStun ? LightStunChance(stunDamage, threshold) : 0;
            if (chance <= 0 || chance < 1 && roll() >= chance) return Outcome.None;
            if (now + LightStunSeconds <= StunnedUntil) return Outcome.None;
            (StunnedUntil, Heavy) = (now + LightStunSeconds, false);
            return Outcome.Light;
        }
    }
}
