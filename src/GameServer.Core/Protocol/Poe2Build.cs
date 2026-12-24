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

    /// <summary>Canonical name for the selected server profile, stage manifest and diagnostic output.</summary>
    public static readonly string Profile = SelectProfile(Environment.GetEnvironmentVariable("Game_POE2_BUILD"));

    internal static string SelectProfile(string? value) => value?.Trim() switch
    {
        null or "" or "1.0" or "1.0.0" => "1.0",
        "1.0.1" => "1.0.1",
        "0.5.5" => "0.5.5",
        _ => throw new ArgumentException("Unknown Game_POE2_BUILD. Use 1.0, 1.0.1 or 0.5.5.")
    };

    /// <summary>Shared 1.0-family layouts, including 1.0.1.</summary>
    public static readonly bool Is100 = Profile is "1.0" or "1.0.1";
    public static readonly bool Is101 = Profile == "1.0.1";

    // Where 1.0.1's Stats rows move, from 1.0.0's keys. Each start is the first known stat with that shift (the 373 of
    // Poe2SkillStatKeys100 against the 1.0.1 table), but 0x56ff, dodge_roll_travel_distance, which that table does not
    // hold. All 60 stats named in this code were compared by name with the 1.0.1 table.
    private static readonly (uint From, uint Shift)[] Stats101 =
        [(0x444, 1), (0x4bf6, 2), (0x529a, 3), (0x56ff, 1), (0x60cc, 3), (0x657d, 4), (0x7155, 5), (0x749d, 9)];

    /// <summary>The client's key of a stat given by its 1.0.0 key. Only for the stats named in this code: the others
    /// between two starts are not checked.</summary>
    public static uint Stat(uint key100) => Is101 ? key100 + Stats101.LastOrDefault(s => s.From <= key100).Shift : key100;

    /// <summary>Selected once per PoE2 connection.</summary>
    public static LoginDialect Login => Is100 ? LoginDialect.Poe2V100 : LoginDialect.Poe2;

    /// <summary>1.0.0 inserted two login ids between 0x05 and 0x0b: every later id is 2 higher (0x13 → 0x15,
    /// 0x14 → 0x16, 0x1b → 0x1d; the client's character list request 0x18 came as 0x1a).</summary>
    private const ushort LoginFrom = 0x06, LoginShift = 2;

    /// <summary>1.0.0's Life component (reader 0x1421e4dd0) has a seventh pool, a short one (14 bytes) at +0x2e0, after
    /// rage; the two long ones after it moved to +0x330 and +0x380. Every object sends it empty.</summary>
    public static int LifeExtra => Is100 ? 14 : 0;

    /// <summary>InteractionAction's creation byte of an object the player can use. On 1.0.1 (reader 0x1421ee190) bit 0 is the
    /// component's +0x50, without which its check (0x1421ee490) refuses the player, bit 1 +0x51 and bit 2 +0x52 (not
    /// targetable). With a gamepad the client forgot its target on the next frame (0x1401b42e0): no NPC, stash or item
    /// could be used. A type with no_dynamic_serialisation (the checkpoints) reads no byte and starts usable. Earlier
    /// builds were sent 0 and are kept so.</summary>
    public static byte CanInteract => Is101 ? (byte)1 : (byte)0;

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
