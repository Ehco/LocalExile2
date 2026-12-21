using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol;

/// <summary>
/// PoE2 uses the 1.0 profile by default.
/// Game_POE2_BUILD=0.5.5 explicitly selects the archived protocol for compatibility testing.
/// </summary>
public static class Poe2Build
{
    public static bool AcceptsClient(string? client) =>
        string.IsNullOrWhiteSpace(client) || client.Trim().Equals("poe2", StringComparison.OrdinalIgnoreCase);

    public static readonly bool Is100 = SelectProfile(Environment.GetEnvironmentVariable("Game_POE2_BUILD"));

    internal static bool SelectProfile(string? value) => value?.Trim() switch
    {
        null or "" or "1.0" or "1.0.0" => true,
        "0.5.5" => false,
        _ => throw new ArgumentException("Unknown Game_POE2_BUILD. Use 1.0 or 0.5.5.")
    };

    /// <summary>Selected once per PoE2 connection.</summary>
    public static LoginDialect Login => Is100 ? LoginDialect.Poe2V100 : LoginDialect.Poe2;

    /// <summary>1.0.0 inserted two login ids between 0x05 and 0x0b: every later id is 2 higher (0x13 → 0x15,
    /// 0x14 → 0x16, 0x1b → 0x1d; the client's character list request 0x18 came as 0x1a).</summary>
    private const ushort LoginFrom = 0x06, LoginShift = 2;

    /// <summary>1.0.0's Life component (reader 0x1421e4dd0) has a seventh pool, a short one (14 bytes) at +0x2e0, after
    /// rage; the two long ones after it moved to +0x330 and +0x380. Every object sends it empty.</summary>
    public static int LifeExtra => Is100 ? 14 : 0;

    /// <summary>1.0.0's shift of the plaintext opening (0x0e, 0x0f) and its answer 0x11, seen live: 5.</summary>
    public static ushort Opening(ushort id) => Is100 ? (ushort)(id + 5) : id;

    public static ushort LoginToWire(ushort id, LoginDialect dialect) =>
        dialect == LoginDialect.Poe2V100 && id >= LoginFrom ? checked((ushort)(id + LoginShift)) : id;

    /// <summary>The two inserted ids have no legacy counterpart. Do not treat either as a ticket message.</summary>
    public static ushort? LoginFromWire(ushort wire, LoginDialect dialect)
    {
        if (dialect != LoginDialect.Poe2V100 || wire < LoginFrom) return wire;
        return wire < LoginFrom + LoginShift ? null : (ushort)(wire - LoginShift);
    }
}
