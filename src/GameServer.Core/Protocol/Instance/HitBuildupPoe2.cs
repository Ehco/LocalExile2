namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The heavy stun, freeze, electrocute and pin build-up a hit carries to the client (PORTING-POE2.md, wave 92; Steam build
/// 26744644, decoded statically).
/// <list type="bullet">
/// <item>The four bytes at the end of S→C 0x1cd (the action hit, <see cref="InstanceSkillsPoe2.ActionHit"/>; reader
/// 0x1419a3de0 puts them at the hit's +0x89..+0x8c, read whenever the hit is not a miss) are these four build-ups, in
/// this order. The Actor's ProcessDamagePackageInternal (vtable +0x318 = 0x141e58fa0) calls 0x141e575c0, which decodes
/// each byte with 0x141e47240 and runs one lambda per bar: 0x141e58090 heavy stun (Actor +0x4e8), 0x141e58480 freeze
/// (+0x504, freeze_buildup_inverted), 0x141e587d0 electrocute (+0x520), 0x141e58c30 pin (+0x53c).</item>
/// <item>Each lambda scales the value with 0x141e57f50: gain = value × the bar's DamageScale (GameConstants) ×
/// intermediary_poise_threshold / max(0.01, (1 + flat threshold / poise_threshold) × (1 + recent heavy stuns %) × (1 +
/// threshold +%) × (1 + threshold +% final)), rounded, added to the bar and clamped to [0, the bar's threshold]. A full
/// bar triggers on the client (a heavy stun sets the hit's duration from base_heavy_stun_duration_ms).</item>
/// <item>So the build-up is the hit's damage for that bar as a share of the target's base poise threshold; the client
/// applies the scale and the target's modifiers, and decays the bars itself (Actor update 0x141e50ec0). No other message
/// writes Actor +0x4e8: the Actor component's update (0x2f9 → vtable +0xb0 = 0x142158e80) has no poise part, its creation
/// (+0x98 = 0x142156c70) sends the bars once.</item>
/// </list>
/// The byte is a small float: 3 bits of exponent e and 5 of mantissa m; e ≥ 1 is (1 + m / 32) × 2^(e − 7), e = 0 is
/// m × 2^−11, 0 is nothing and 0xff "full" (a guaranteed trigger). The largest finite value, 0xfe, is 1.9375.
/// </summary>
public static class HitBuildupPoe2
{
    public const int HeavyStun = 0, Freeze = 1, Electrocute = 2, Pin = 3;

    /// <summary>The byte meaning "fills the bar" (0x141e47240 returns its special value; the lambdas treat it apart).</summary>
    public const byte Full = 0xff;

    /// <summary>The largest share a byte holds below <see cref="Full"/>.</summary>
    public const double MaxShare = 1.9375;

    /// <summary>The byte's value (0x141e47240); <see cref="Full"/> reads as +∞.</summary>
    public static double Decode(byte b)
    {
        if (b == 0) return 0;
        if (b == Full) return double.PositiveInfinity;
        int e = b >> 5, m = b & 0x1f;
        return e == 0 ? m / 2048.0 : (1 + m / 32.0) * Math.Pow(2, e - 7);
    }

    /// <summary>The nearest byte to a share (0 for nothing; at most 0xfe: a share past <see cref="MaxShare"/> is cut,
    /// +∞ is <see cref="Full"/>).</summary>
    public static byte Encode(double share)
    {
        if (double.IsNaN(share) || share <= 0) return 0;
        if (double.IsPositiveInfinity(share)) return Full;
        if (share >= MaxShare) return 0xfe;
        byte best = 0;
        double bestError = share;
        for (int b = 1; b < 0xff; b++)
        {
            double error = Math.Abs(Decode((byte)b) - share);
            if (error < bestError) (best, bestError) = ((byte)b, error);
        }
        return best;
    }

    /// <summary>Adds a share to one of an action hit's (<see cref="InstanceSkillsPoe2.ActionHit"/>) four build-up bytes, in
    /// place (the bytes are its last four).</summary>
    public static void Add(byte[] actionHit, int bar, double share)
    {
        if (share <= 0 || bar is < 0 or > 3 || actionHit.Length < 4) return;
        int at = actionHit.Length - 4 + bar;
        if (actionHit[at] == Full) return;
        actionHit[at] = Encode(Decode(actionHit[at]) + share);
    }

    /// <summary>The four build-up bytes of an action hit.</summary>
    public static byte[] Of(byte[] actionHit) => actionHit.Length < 4 ? [0, 0, 0, 0] : actionHit[^4..];
}

/// <summary>
/// GameConstants.datc64 (build 26744644) for stun, freeze, electrocute, pin and the ailments; the client's constants
/// struct (0x142662170, filled by 0x14265e150 by name) holds them, e.g. heavy stun's scale at +0x70 (+0x7c for a player).
/// Values are Value / Divisor.
/// </summary>
public static class Poe2AilmentConstants
{
    public const double HeavyStunDamageScale = 0.58, HeavyStunDamageScalePlayer = 0.65;
    public const double FreezeDamageScale = 2.10, FreezeDamageScalePlayer = 2.00;
    public const double FreezeSeconds = 4, FreezeSecondsPlayer = 2;
    public const double ElectrocuteDamageScale = 1.70;
    public const double ElectrocuteSeconds = 5, ElectrocuteSecondsPlayer = 2;   // ElectrocuteDuration 5000 / Divisor 1: milliseconds
    public const double PinDamageScale = 4.20, PinSeconds = 3, PinSecondsPlayer = 2;

    /// <summary>Chance multipliers: a hit's chance (percent) is its damage's share of the ailment threshold × these.</summary>
    public const double ShockChanceMultiplier = 25, IgniteChanceMultiplier = 20, MiscAilmentChanceMultiplier = 25;

    public const double BaseShockMagnitude = 20, ChillEffectMultiplier = 100, ChillMaxEffect = 50;

    /// <summary>Damage over time per minute as a percentage of the hit's damage of its types.</summary>
    public const double BleedingPercentPerMinute = 900, IgnitePercentPerMinute = 1200, PoisonPercentPerMinute = 1200;

    /// <summary>Base durations in seconds (BaseChillDurationPlayer, BaseShockDurationPlayer: the player's).</summary>
    public const double BleedingSeconds = 5, ChillSeconds = 8, ChillSecondsPlayer = 2, ShockSeconds = 8, ShockSecondsPlayer = 4,
        PoisonSeconds = 2, IgniteSeconds = 4;

    // GameConstants in 1.0.1 distinguishes debuffs on a monster from those on the player.
    // Keep the previous profile's outgoing values and incoming combat policy independent.
    internal static double MonsterBleedPerMinute => Poe2Build.Is101 ? 1800 : BleedingPercentPerMinute;
    internal static double MonsterBleedSeconds => Poe2Build.Is101 ? 8 : BleedingSeconds;
    internal static double MonsterPoisonSeconds => Poe2Build.Is101 ? 4 : PoisonSeconds;
    internal static double MonsterIgniteSeconds => Poe2Build.Is101 ? 5 : IgniteSeconds;

    /// <summary>PlayerAilmentThresholdLifeFactor: the player's ailment threshold is this share of its maximum life.</summary>
    public const double PlayerAilmentThresholdLifeFactor = 0.5;
}
