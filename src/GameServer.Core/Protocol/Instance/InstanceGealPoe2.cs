using System.Buffers.Binary;
using System.Text;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The server's GEAL on the client's objects (Steam build 26744644; Agents/docs/poe2-npcs.md, "The server's call of a
/// client Function"): running a Function of an object's client <c>Functions</c> section (what a server script's
/// <c>CallOnClient</c> does) and setting an object's GEAL variables (<c>this.x</c> in a client script).
/// <para>The client never runs <c>CallOnClient</c>, <c>CallOnClientForPlayer</c> or <c>CallOnBoth</c> itself: its
/// builtin table <c>0x1400e7470</c> names them (UTF-16 at <c>0x143599aa8</c>, <c>0x143599ac8</c>, <c>0x1435999c0</c>)
/// and the second table <c>0x1426dfbf0</c> marks them kind 2 with <c>SendGlobalConversation</c>, the server-side
/// builtins. A server call reaches the client as <see cref="CallFunction"/>.</para>
/// </summary>
public static class InstanceGealPoe2
{
    /// <summary>
    /// The hash a GEAL name (a Function, a variable, <c>arg1</c>) is known by: <c>0x14010bf70</c>(chars, length, seed
    /// 0), MurmurHash2 over the name's UTF-16LE form (each char widened to 16 bits, two per 32-bit block, h = 2·length).
    /// Checked against the client's own table of the argument names (<c>0x142f20658</c>, <c>0x142f1cb78</c>):
    /// <c>arg1</c> 0xb22c108d, <c>arg2</c> 0xc3b3360a, <c>arg3</c> 0x7d88c44f.
    /// </summary>
    public static uint NameHash(string name)
    {
        byte[] b = Encoding.Unicode.GetBytes(name);
        const uint m = 0x5bd1e995;
        uint h = (uint)b.Length;
        int p = 0;
        for (; b.Length - p >= 4; p += 4)
        {
            uint k = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p)) * m;
            k ^= k >> 24;
            h = h * m ^ k * m;
        }
        if (b.Length - p == 2) h = (h ^ (uint)b[p + 1] << 8 ^ b[p]) * m;
        h = (h ^ h >> 13) * m;
        return h ^ h >> 15;
    }

    /// <summary>A GEAL value the server sends: an object list (type 1, the entity ids) or an integer (type 0xb, the
    /// type the client gives stat values, <c>0x1418363f6</c>). Types 0xa (two i32), 0xc (4 bytes), 0xd (1 byte) and
    /// 0xe (a string) have readers too (tables <c>0x1434fc7a0</c>, <c>0x1434f2a70</c>) and are not written here.</summary>
    public readonly record struct Value(byte Type, IReadOnlyList<uint>? Objects, int Integer)
    {
        public const byte ObjectType = 1, IntegerType = 0xb;
        public static Value Object(params uint[] ids) => new(ObjectType, ids, 0);
        public static Value Int(int v) => new(IntegerType, null, v);
    }

    /// <summary>World-group id of <see cref="CallFunction"/> (below 0x2f1: the wire id is the code's).</summary>
    public const ushort CallFunctionId = 0x2ba;

    /// <summary>
    /// S→C <b>0x2ba</b>: run a Function of an object's client <c>Functions</c> section, with arguments. World group
    /// (factory <c>0x142197070</c> case <c>0x1421984c3</c>, class 0x68, vtable <c>0x143522a78</c>, reader
    /// <c>0x141f5a780</c>):
    /// <list type="bullet">
    /// <item>the object header (<c>0x141f5a300</c>: u32 BE → +0x10, u32, u8, u16), which this message's case does not
    /// read (the target follows);</item>
    /// <item>the target (+0x20): u8 kind 1 and a compact unsigned entity id (<c>0x1408746f0</c>). The reader also takes
    /// kind 3 (compact, u32 BE, u16 BE), 4 (compact, u16 BE, u8) and 8/9 (compact signed); the handler's resolver
    /// <c>0x142141810</c> turns kind 1 into the entity (<c>0x141e80670</c>) and its GEAL context (+0x28);</item>
    /// <item>u32 BE the Function's <see cref="NameHash"/> (+0x30);</item>
    /// <item>u8 argument mask: the arguments are arg1 … arg(n), n the mask's highest bit + 1 (at most 8); for each set
    /// bit, u8 count and u8 type: count 0 is no value; type 1 is <i>count</i> × u32 BE entity ids (+0x50, resolved by
    /// the handler); types below 0x11 go to the reader table <c>0x1434fc7a0</c> (0xb: count × i32 BE).</item>
    /// </list>
    /// The world handler <c>0x142143b00</c> takes code 0x2ba first (<c>0x142143b74</c> → <c>0x1421444fb</c>): it resolves
    /// the target, fills the arguments, and calls <c>0x141d885f0</c>(context, hash, args), which binds the values to
    /// <c>arg1</c>… (hash table <c>0x142f1cb78</c>, <c>0x1422012e0</c>), finds the object's Functions component, looks
    /// the hash up in its type's sorted 0x20-byte entries and runs the entry's script (<c>0x141d88880</c> →
    /// <c>0x1426bd950</c>). An object the client does not have, or a name its Functions lack, does nothing.
    /// <para>This is the message the earlier search missed: it looked for callers of <c>0x141d88560</c>, and
    /// <c>0x141d885f0</c> does its own lookup.</para>
    /// </summary>
    public static byte[] CallFunction(uint objectId, string function, params Value?[] args)
    {
        if (args.Length > 8) throw new ArgumentException("at most 8 arguments", nameof(args));
        var w = new LoginWriter().U16(CallFunctionId).U32(objectId).U32(0).U8(0).U16(0).U8(1);
        InstanceProtocol.CompactUInt(w, objectId);
        w.U32(NameHash(function));
        int mask = 0;
        for (int i = 0; i < args.Length; i++) if (args[i] is not null) mask |= 1 << i;
        w.U8((byte)mask);
        foreach (var a in args)
        {
            if (a is not { } v) continue;
            if (v.Type == Value.ObjectType)
            {
                var ids = v.Objects ?? [];
                w.U8(checked((byte)ids.Count)).U8(Value.ObjectType);
                foreach (uint id in ids) w.U32(id);
            }
            else if (v.Type == Value.IntegerType) w.U8(1).U8(Value.IntegerType).U32((uint)v.Integer);
            else throw new ArgumentException($"GEAL value type {v.Type} is not written", nameof(args));
        }
        return w.ToArray();
    }

    /// <summary>Wire id of <see cref="SetVariables"/> (code 0x301; wire ids are the code's plus 3 from 0x2f1 up).</summary>
    public const ushort SetVariablesId = 0x304;

    /// <summary>
    /// S→C <b>0x304</b> (code 0x301): set an object's GEAL variables. World group (factory case <c>0x142198815</c>, class
    /// 0x38, vtable <c>0x1435227f8</c>, reader <c>0x141f7b4c0</c>): the object header (u32 BE object → +0x10, u32, u8,
    /// u16), a compact unsigned length and that many bytes. The handler (<c>0x142143b00</c>, after finding the object by
    /// the header, case <c>0x142145937</c>) reads them with <c>0x141e7fa60</c>: u8 n, then n × (u32 <b>little-endian</b>
    /// name hash, u8 passed to the setter (0 here, as the client's own calls pass), the value by <c>0x141e8d110</c>:
    /// u8 count, u8 type; 0xb is count × i32 little-endian). A value of count 0 removes the variable
    /// (<c>0x142201940</c>), else <c>0x1422012e0</c> sets it on the object's context (+0x28).
    /// </summary>
    public static byte[] SetVariables(uint objectId, params (string Name, int Value)[] variables) =>
        SetValues(objectId, [.. variables.Select(v => (v.Name, Value.Int(v.Value)))]);

    /// <summary>
    /// S→C <b>0x304</b> with any <see cref="Value"/>: an integer (type 0xb, count × i32 little-endian) or an object list
    /// (type 1). The value reader <c>0x141e8d110</c> takes type 1 itself: u8 count, u8 1, then count × u32
    /// <b>little-endian</b> entity ids (read raw, <c>0x141e8d1bb</c>); each id is looked up (<c>0x141e80670</c>) and an
    /// object the client has goes into the value's list (0x28-byte entries), one it does not have yet is left to
    /// <c>0x141e81850</c>, which resolves it when the object arrives (callback vtable <c>0x1434f2798</c>). Other types
    /// below 0x11 go to the reader table <c>0x1434f2a70</c>. An unprefixed name in a client script (the fallen Hooded
    /// One's <c>controller.IfState( … )</c>, opcode 0x1b of the compiler <c>0x14273b230</c>) is looked up by
    /// <c>0x142202c80</c>: the event's locals, the object's own variables (<c>0x142200bf0</c> on the context, then its
    /// parents <c>+0x28</c>), then the globals: a variable this message sets on the object is found.
    /// </summary>
    public static byte[] SetValues(uint objectId, params (string Name, Value Value)[] variables)
    {
        if (variables.Length > 255) throw new ArgumentException("at most 255 variables", nameof(variables));
        var blob = new List<byte> { (byte)variables.Length };
        Span<byte> four = stackalloc byte[4];
        foreach (var (name, value) in variables)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(four, NameHash(name));
            blob.AddRange(four.ToArray());
            blob.Add(0);
            if (value.Type == Value.ObjectType)
            {
                var ids = value.Objects ?? [];
                blob.Add(checked((byte)ids.Count));
                blob.Add(Value.ObjectType);
                foreach (uint id in ids)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(four, id);
                    blob.AddRange(four.ToArray());
                }
            }
            else if (value.Type == Value.IntegerType)
            {
                blob.Add(1);
                blob.Add(Value.IntegerType);
                BinaryPrimitives.WriteInt32LittleEndian(four, value.Integer);
                blob.AddRange(four.ToArray());
            }
            else throw new ArgumentException($"GEAL value type {value.Type} is not written", nameof(variables));
        }
        var w = new LoginWriter().U16(SetVariablesId).U32(objectId).U32(0).U8(0).U16(0);
        InstanceProtocol.CompactUInt(w, (uint)blob.Count);
        return w.Bytes(blob.ToArray()).ToArray();
    }
}
