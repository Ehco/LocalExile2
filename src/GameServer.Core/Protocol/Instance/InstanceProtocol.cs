using System.Buffers.Binary;
using System.Security.Cryptography;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

public static class InstanceProtocol
{
    public const ushort TicketId = 0x0f, HelloId = 0x0e, StartEncryptionId = 0x11;

    /// <summary>Length of the client's plaintext opening: 0x0F (2 + 4) followed by 0x0E (2 + 12 + 4 + 4 + 1 + 1).</summary>
    public const int OpeningLength = 30;

    /// <summary>The network's signed compact int (writer 0x141fa3c50, reader 0x141fa3d60): 1 byte for -0x40..0x3f, then
    /// 2/3/4 bytes with prefixes 0x80/0xc0/0xe0 (6/5/4 value bits in the first byte), else 0xf0 + 4 bytes, big-endian.</summary>
    public static void CompactInt(LoginWriter w, int v)
    {
        uint u = (uint)v;
        if (v >= -0x40 && v < 0x40) { w.U8((byte)(u & 0x7f)); return; }
        if (v >= -0x2000 && v < 0x2000) { w.U8((byte)(((u >> 8) & 0x3f) | 0x80)).U8((byte)u); return; }
        if (v >= -0x100000 && v < 0x100000) { w.U8((byte)(((u >> 16) & 0x1f) | 0xc0)).U8((byte)(u >> 8)).U8((byte)u); return; }
        if (v >= -0x4000000 && v < 0x4000000) { w.U8((byte)(((u >> 24) & 0x0f) | 0xe0)).U8((byte)(u >> 16)).U8((byte)(u >> 8)).U8((byte)u); return; }
        w.U8(0xf0).U32(u);
    }

    /// <summary>Unsigned compact int (client reader 0x14089cad0, in-memory 0x141e61010): &lt; 0x80 one byte; 0x80 + 14 bits;
    /// 0xc0 + 21 bits; 0xe0 + 28 bits; else 0xf0 + u32 big-endian.</summary>
    public static void CompactUInt(LoginWriter w, uint v)
    {
        if (v < 0x80) { w.U8((byte)v); return; }
        if (v < 0x4000) { w.U8((byte)(0x80 | v >> 8)).U8((byte)v); return; }
        if (v < 0x200000) { w.U8((byte)(0xc0 | v >> 16)).U8((byte)(v >> 8)).U8((byte)v); return; }
        if (v < 0x10000000) { w.U8((byte)(0xe0 | v >> 24)).U8((byte)(v >> 16)).U8((byte)(v >> 8)).U8((byte)v); return; }
        w.U8(0xf0).U32(v);
    }

    /// <summary>Parses the client's plaintext opening, or null if fewer than <see cref="OpeningLength"/> bytes arrived.</summary>
    public static InstanceOpening? TryReadOpening(ReadOnlySpan<byte> buf)
    {
        if (buf.Length < OpeningLength) return null;
        var r = new LoginReader(buf);
        if (r.U16() != TicketId) throw new InvalidDataException("instance connection must start with 0x000F");
        uint ticket = r.U32();
        if (r.U16() != HelloId) throw new InvalidDataException("expected 0x000E after 0x000F");
        return new InstanceOpening(ticket, r.Fixed(12), r.U32(), r.U32(), r.U8(), r.U8());
    }
}

/// <summary>
/// C→S 0x0F + 0x0E. Ticket is login 0x14's u32 at +0x38. Digest: 12 bytes the client computes over a constant 8 bytes,
/// 0x14's Data8 and the u32 _time64 (0x141fe1570 family, algorithm not identified yet). Address is 0x14's u32 at +0x34.
/// U32_128 is always 0, Realm is 0x40 (international) and Flag is global 0x14458e79f.
/// </summary>
public sealed record InstanceOpening(uint Ticket, byte[] Digest, uint Address, uint U32_128, byte Realm, byte Flag);

/// <summary>
/// The 64-byte instance key from a ticket. Login and instance servers run as separate processes, so instead of passing
/// keys between them both derive key = HMAC-SHA512(secret, ticket BE) from a shared secret.
/// </summary>
public sealed class InstanceKeyring(byte[] secret)
{
    public static InstanceKeyring Random() => new(RandomNumberGenerator.GetBytes(64));

    /// <summary>Loads the secret from <paramref name="path"/>, creating it on first use.</summary>
    public static InstanceKeyring LoadOrCreate(string path)
    {
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            try
            {
                using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                f.Write(RandomNumberGenerator.GetBytes(64));
            }
            catch (IOException) when (File.Exists(path)) { } // the other server created it first
        }
        return new(File.ReadAllBytes(path));
    }

    public uint NewTicket() => (uint)RandomNumberGenerator.GetInt32(1, int.MaxValue);

    public byte[] Key(uint ticket)
    {
        Span<byte> t = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(t, ticket);
        return HMACSHA512.HashData(secret, t);
    }

    /// <summary>The server's Salsa20 pair for a ticket (mirror of the client's isClient=1 setup).</summary>
    public ConnectionCiphers Ciphers(uint ticket) => new(Key(ticket), isClient: false);
}
