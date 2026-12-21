using System.Buffers.Binary;
using System.Text;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

public static class InstanceEntities
{
    /// <summary>
    /// The u32 an object type is known by: MurmurHash2 (seed 0) over the metadata path with each UTF-16 unit narrowed to
    /// a byte (0x1424748a0 → 0x140df8570). The client's Game::GameObjectTypeRegister is built from its own dat tables
    /// (0x141ec18c0; Characters.dat rows among them), so nothing has to be registered over the network.
    /// </summary>
    public static uint ObjectTypeHash(string path)
    {
        Span<byte> b = path.Length <= 256 ? stackalloc byte[path.Length] : new byte[path.Length];
        for (int i = 0; i < path.Length; i++) b[i] = (byte)path[i];
        const uint m = 0x5bd1e995;
        uint h = (uint)b.Length;
        int p = 0;
        for (; b.Length - p >= 4; p += 4)
        {
            uint k = BinaryPrimitives.ReadUInt32LittleEndian(b[p..]) * m;
            k ^= k >> 24;
            h = h * m ^ k * m;
        }
        switch (b.Length - p)
        {
            case 3: h ^= (uint)b[p + 2] << 16; goto case 2;
            case 2: h ^= (uint)b[p + 1] << 8; goto case 1;
            case 1: h = (h ^ b[p]) * m; break;
        }
        h = (h ^ h >> 13) * m;
        return h ^ h >> 15;
    }
}

/// <summary>ObjectMagicProperties rarity (flags bits 0-2 → +0x7c).</summary>
public enum MonsterRarity : byte { Normal = 0, Magic = 1, Rare = 2, Unique = 3 }

/// <summary>Little-endian writer for 0x2b9 component blobs.</summary>
public sealed class BlobWriter
{
    private readonly List<byte> _b = [];
    public byte[] ToArray() => [.. _b];
    public BlobWriter U8(byte v) { _b.Add(v); return this; }
    public BlobWriter U16(ushort v) { _b.Add((byte)v); _b.Add((byte)(v >> 8)); return this; }
    public BlobWriter U32(uint v) { U16((ushort)v); return U16((ushort)(v >> 16)); }
    public BlobWriter I32(int v) => U32((uint)v);
    public BlobWriter F32(float v) => U32(BitConverter.SingleToUInt32Bits(v));
    public BlobWriter Zeros(int n) { for (int i = 0; i < n; i++) _b.Add(0); return this; }
    public BlobWriter Bytes(ReadOnlySpan<byte> v) { foreach (byte x in v) _b.Add(x); return this; }
    /// <summary>u32 UTF-16 unit count, then the units (0x140e28d60).</summary>
    public BlobWriter WStr32(string s) { U32((uint)s.Length); foreach (byte x in Encoding.Unicode.GetBytes(s)) _b.Add(x); return this; }
    /// <summary>Unsigned compact int (stat keys and counts, 0x141e61010), InstanceProtocol.CompactUInt.</summary>
    public BlobWriter CompactU(uint v) { var lw = new LoginWriter(); InstanceProtocol.CompactUInt(lw, v); _b.AddRange(lw.ToArray()); return this; }
    /// <summary>Signed compact int (stat values, 0x141e490e0), InstanceProtocol.CompactInt.</summary>
    public BlobWriter CompactI(int v) { var lw = new LoginWriter(); InstanceProtocol.CompactInt(lw, v); _b.AddRange(lw.ToArray()); return this; }
    /// <summary>Compact count, then (compact key, compact value) pairs: a stats list (0x1424cfaf0 per pair).</summary>
    public BlobWriter Stats(IReadOnlyList<(uint Key, int Value)>? stats)
    {
        CompactU((uint)(stats?.Count ?? 0));
        foreach (var (k, v) in stats ?? []) CompactU(k).CompactI(v);
        return this;
    }
}
