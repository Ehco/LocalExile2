using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The answers to the client's latency ticks, for one connection: without them the F1 network graph climbs forever.
///
/// PoE1's 0x1b / 0x1c, unchanged but for the ids (Steam 1.0.1; no test of the network mode anywhere on the path):
/// <list type="bullet">
/// <item>the network update 0x14251c750 sends C→S <see cref="TickId"/> (wire 0x21, vtable 0x143aa1b28: u8, u32) every
/// 100–500 ms and puts its time on a queue (instance +0x23b0). Each update takes now − the oldest entry as the sample
/// (+0x23d0) and raises the shown latency (+0x23e0) to it when it is more than two frame lengths above;</item>
/// <item>S→C <see cref="PongId"/> (wire 0x22, vtable 0x143ae1808, reader 0x14217bfc0, case 0x14251dc94): u16 server delay
/// (ms, taken off both bounds), u16 index, u32 carrier. The entries up to the index are dropped (0x142521b60); an index
/// past the end clears the queue and counts from the latest tick. The shown latency is then kept between the sample and
/// the round trip. The graph reads +0x23e0 (0x141911cec, 0x1411e030a).</item>
/// </list>
/// It is an instance message, not a world one: it needs no server frame and must not end one.
///
/// The carrier is "HNC", a side channel with a Salsa20 pair of its own, keyed with the connection's key XOR a 64-byte table
/// of the client and six byte swaps (0x1426093b0). The reader feeds the u32's bits 9–31, then 0–8, into it, lowest first;
/// a byte that does not decrypt to 0 (idle) or a packet type makes the client throw (0x142609660). So every answer
/// carries the next four encrypted zeros, and without the table no answer can be sent. The other three messages with a
/// carrier go from the client to the server, the tick among them (bits 14–31, then 0–13): the first one shows whether the
/// client keys the channel the same way, before anything is sent.
/// </summary>
public sealed class Poe2LatencyAnswers
{
    /// <summary>Code ids (<see cref="Poe2WireIds"/>): 5 higher on the wire since 1.0.</summary>
    public const ushort TickId = 0x1c, PongId = 0x1d;

    /// <summary>The index that clears the client's queue: ticks nobody answered (sent while it left an area, or lost in a
    /// read that could not be framed) would otherwise stay the oldest for good.</summary>
    public const ushort ClearQueue = 0xffff;

    public const string DefaultPath = "data/poe2/client-constants.json";

    private const string MaskSha256 = "0e88f29acc9cab88ee400ca78bbfeeeaebc333afb11f1ea9be3fd37aeb7cbc31";

    private readonly Salsa20 _carrier, _clientCarrier;
    private bool _clear = true;
    private bool? _trusted;

    /// <param name="instanceKey">The connection's 64 key bytes (<see cref="InstanceKeyring.Key"/>).</param>
    /// <param name="mask">The client's 64-byte table (<see cref="LoadMask"/>).</param>
    public Poe2LatencyAnswers(ReadOnlySpan<byte> instanceKey, ReadOnlySpan<byte> mask)
    {
        var pair = new ConnectionCiphers(CarrierKey(instanceKey, mask), isClient: false);
        (_carrier, _clientCarrier) = (pair.Send, pair.Receive);
    }

    /// <summary>The side channel's key material (0x1426093b0).</summary>
    public static byte[] CarrierKey(ReadOnlySpan<byte> instanceKey, ReadOnlySpan<byte> mask)
    {
        if (instanceKey.Length != 64) throw new ArgumentException("the instance key is 64 bytes", nameof(instanceKey));
        if (mask.Length != 64) throw new ArgumentException("the mask is 64 bytes", nameof(mask));
        byte[] key = instanceKey.ToArray();
        for (int i = 0; i < 64; i++) key[i] ^= mask[i];
        foreach (var (a, b) in new[] { (0, 0x15), (4, 2), (0xd, 0x2a), (0x30, 1), (0x1d, 0x1e), (0x32, 0x13) })
            (key[a], key[b]) = (key[b], key[a]);
        return key;
    }

    /// <summary>The first tick did not decrypt: this connection gets no answers.</summary>
    public bool Refused => _trusted == false;

    /// <summary>The answer to one tick (0x1c, u8, u32), null when <see cref="Refused"/>. Answers must go out in the order
    /// they are made.</summary>
    public byte[]? Answer(ReadOnlySpan<byte> tick)
    {
        _trusted ??= tick.Length >= 7 && Readable(BinaryPrimitives.ReadUInt32BigEndian(tick[3..]));
        if (Refused) return null;
        ushort index = _clear ? ClearQueue : (ushort)0;
        _clear = false;
        Span<byte> idle = stackalloc byte[4];
        idle.Clear();
        _carrier.Process(idle);
        return new LoginWriter().U16(PongId).U16(0).U16(index)
            .U32(BitOperations.RotateLeft(BinaryPrimitives.ReadUInt32LittleEndian(idle), 9)).ToArray();
    }

    // The connection's first carrier: idle zeros, or zeros and then the start of a packet (its type and its length).
    private bool Readable(uint carrier)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, BitOperations.RotateRight(carrier, 14));
        _clientCarrier.Process(b);
        int start = b.IndexOfAnyExcept((byte)0);
        return start < 0 || (start > 0 && b[start] is >= 0xda and <= 0xdd && (start == 3 || b[start + 1] != 0));
    }

    /// <summary>Client bytes were dropped, a tick perhaps among them: the next answer clears the client's queue.</summary>
    public void TicksLost() => _clear = true;

    public static bool IsTick(ReadOnlySpan<byte> message) =>
        message.Length >= 2 && BinaryPrimitives.ReadUInt16BigEndian(message) == TickId;

    /// <summary>The client's table from the generated file (scripts/re/poe2/client_constants.py), checked against its known
    /// hash; null without the file or with other bytes in it, as wrong ones would stop the client.</summary>
    public static byte[]? LoadMask(string path = DefaultPath)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            byte[] mask = Convert.FromHexString(json.RootElement.GetProperty("HncMask").GetString() ?? "");
            return Convert.ToHexString(SHA256.HashData(mask)).Equals(MaskSha256, StringComparison.OrdinalIgnoreCase) ? mask : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException
            or KeyNotFoundException or InvalidOperationException) { return null; }
    }
}
