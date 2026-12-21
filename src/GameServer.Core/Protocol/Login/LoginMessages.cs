namespace GameServer.Core.Protocol.Login;

// Login-connection messages after the key exchange. Every message is `u16 id` followed by its fields, with no length
// prefix, so the reader must know each id's layout. Layouts come from the client's serializers (vtable slot 1 writes
// the id and fields, slot 2 reads the fields); see Agents/docs/re/009-login-messages.md for addresses. Field names are ours.
// Where the client's use of a field is unknown, the name says what it is on the wire.

public interface ILoginMessage
{
    ushort MessageId { get; }

    /// <summary>Writes the fields after the id.</summary>
    void WriteFields(LoginWriter w);

    /// <summary>Most messages use the same fields across builds.</summary>
    void WriteFields(LoginWriter w, LoginDialect dialect) => WriteFields(w);
}

public static class LoginMessage
{
    public static byte[] Encode(ILoginMessage m) => Encode(m, LoginDialect.Poe2);

    public static byte[] Encode(ILoginMessage m, LoginDialect dialect)
    {
        var w = new LoginWriter().U16(Poe2Build.LoginToWire(m.MessageId, dialect));
        m.WriteFields(w, dialect);
        return w.ToArray();
    }
}

/// <summary>Messages with no fields: S→C 0x01; C→S 0x01, 0x19, 0x21, 0x23, 0x39.</summary>
public sealed record EmptyMessage(ushort MessageId) : ILoginMessage
{
    public void WriteFields(LoginWriter w) { }
}

/// <summary>One u16 (class 0x1435bf7e8, 0x141f92870/0x141f928d0): S→C 0x0b, 0x17 (disconnect reason), 0x1e, 0x44.</summary>
public sealed record U16Message(ushort MessageId, ushort Value) : ILoginMessage
{
    public void WriteFields(LoginWriter w) => w.U16(Value);
    internal static U16Message Read(ushort id, ref LoginReader r) => new(id, r.U16());
}

/// <summary>One u32 (class 0x14316c420, 0x140912ff0/0x140913050): S→C 0x1f, 0x20. Also C→S 0x18 and 0x46 (sender 0x140d14690).</summary>
public sealed record U32Message(ushort MessageId, uint Value) : ILoginMessage
{
    public void WriteFields(LoginWriter w) => w.U32(Value);
    internal static U32Message Read(ushort id, ref LoginReader r) => new(id, r.U32());
}

/// <summary>One u8: C→S 0x3a (0x140d08c80), 0x42 (0x142140810).</summary>
public sealed record U8Message(ushort MessageId, byte Value) : ILoginMessage
{
    public void WriteFields(LoginWriter w) => w.U8(Value);
    internal static U8Message Read(ushort id, ref LoginReader r) => new(id, r.U8());
}

/// <summary>One wide string (class 0x1435bf650, 0x141f91850/0x141f918b0): S→C 0x24, 0x25, 0x26, 0x28, 0x29; C→S 0x3f, 0x40.</summary>
public sealed record WStringMessage(ushort MessageId, string Text) : ILoginMessage
{
    public void WriteFields(LoginWriter w) => w.WStr(Text);
    internal static WStringMessage Read(ushort id, ref LoginReader r) => new(id, r.WStr());
}

/// <summary>Wide string + u8 (class 0x1435bfcd8, 0x141f950c0/0x141f95140): C→S 0x2a, 0x2b. The byte is the realm byte | 0x40 for 0x2a/0x2b.</summary>
public sealed record WStringU8Message(ushort MessageId, string Text, byte Value) : ILoginMessage
{
    public void WriteFields(LoginWriter w) => w.WStr(Text).U8(Value);
    internal static WStringU8Message Read(ushort id, ref LoginReader r) => new(id, r.WStr(), r.U8());
}

// ---------------------------------------------------------------- server → client

/// <summary>
/// A league: element of S→C 0x1a / 0x1b (0xe8-byte struct, read by 0x1424ed2c0, constructed by 0x1408befd0). Static
/// analysis 2026-10-18 (Agents/docs/protocol/01-login.md §7):
/// <list type="bullet">
/// <item>Name (+0x10, view at +0x00): what C→S 0x12 sends back and what 0x15's league text is compared with.</item>
/// <item>SsfParent (+0x60), HardcoreParent (+0x80), RuthlessParent (+0xa0): a variant names the league it is the SSF /
/// Hardcore / Ruthless form of. The create screen (0x140ccc4a0) shows one card per main league and its Hardcore, Solo
/// Self-Found and Ruthless check boxes switch to the variants found through these links (combinations chain: SSF
/// Hardcore links SsfParent to the Hardcore league).</item>
/// <item>Flags0 (+0xe0): bit 0 private (password box), bit 1 hardcore (confirmation, hardcore banner), bit 4 shown only
/// while +0xc8 is in the future, bit 7 main league (gets a card). Flags1 (+0xe1): bit 1 variant (no card of its own),
/// bit 5 hidden on some platforms, bit 6 ruthless (confirmation). Flags2 (+0xe2): bit 0 counted into login+0xe58.</item>
/// <item>StartStateSet (+0xc0): CharacterStartStateSet row for new characters. C1 (+0xc1): 1 scrolls to the league's card.</item>
/// </list>
/// Description (+0x40, view +0x30): the card text, a ClientStrings-style key when it starts with '#'; empty crashes the
/// client ("invalid string position", 0x140cc8820). The times (+0xd0, +0xd8, +0xc8, little-endian) are unconfirmed;
/// RawC4 defaults to 0xd1.
/// </summary>
public sealed record LeagueEntry(string Name, string Description, string SsfParent, string HardcoreParent, string RuthlessParent,
    ulong RawD0, ulong RawD8, ulong RawC8, byte Flags0, byte Flags1, byte Flags2, byte StartStateSet, byte C1, uint RawC4)
{
    public const byte Private = 0x01, Hardcore = 0x02, Timed = 0x10, Main = 0x80;
    public const byte Variant = 0x02, PlatformHidden = 0x20, Ruthless = 0x40;

    internal void Write(LoginWriter w) =>
        w.WStr(Name).WStr(Description).WStr(SsfParent).WStr(HardcoreParent).WStr(RuthlessParent).RawU64(RawD0).RawU64(RawD8).RawU64(RawC8)
         .U8(Flags0).U8(Flags1).U8(Flags2).U8(StartStateSet).U8(C1).RawU32(RawC4);
    internal static LeagueEntry Read(ref LoginReader r) =>
        new(r.WStr(), r.WStr(), r.WStr(), r.WStr(), r.WStr(), r.RawU64(), r.RawU64(), r.RawU64(),
            r.U8(), r.U8(), r.U8(), r.U8(), r.U8(), r.RawU32());

    internal static void WriteList(LoginWriter w, IReadOnlyList<LeagueEntry> list)
    {
        w.U32((uint)list.Count);
        foreach (var e in list) e.Write(w);
    }

    internal static List<LeagueEntry> ReadList(ref LoginReader r)
    {
        uint n = r.U32();
        var list = new List<LeagueEntry>();
        for (uint i = 0; i < n && !r.Short; i++) list.Add(Read(ref r));
        return list;
    }
}

/// <summary>S→C 0x1a (vtable 0x1435db9e8, 0x14219b6d0/0x14219b740): result + the leagues with progress to migrate from,
/// the answer to C→S 0x19 (listener 0x140d17170 at +0x810; a non-zero result shows a "League Migrations" error, an
/// empty list "There are no available leagues to migrate progress from.").</summary>
public sealed record LeaguesWithProgress(ushort Result, IReadOnlyList<LeagueEntry> Leagues) : ILoginMessage
{
    public const ushort Id = 0x1a;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) { w.U16(Result); LeagueEntry.WriteList(w, Leagues); }
    internal static LeaguesWithProgress Read(ushort id, ref LoginReader r) => new(r.U16(), LeagueEntry.ReadList(ref r));
}

/// <summary>S→C 0x3c (vtable 0x1435bf8a8, 0x141f926a0/0x141f92720): two u32; the second is stored at +0xe60.</summary>
public sealed record TwoU32(uint A, uint B) : ILoginMessage
{
    public const ushort Id = 0x3c;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.U32(A).U32(B);
    internal static TwoU32 Read(ushort id, ref LoginReader r) => new(r.U32(), r.U32());
}

/// <summary>S→C 0x41 (vtable 0x1435c01b8, 0x141f9f890/0x141f9f920): one narrow string.</summary>
public sealed record StringMessage(string Text) : ILoginMessage
{
    public const ushort Id = 0x41;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.Str(Text);
    internal static StringMessage Read(ushort id, ref LoginReader r) => new(r.Str());
}

/// <summary>S→C 0x43 (vtable 0x1435bf630, 0x141f9f430/0x141f9f4b0): u8 + wide string.</summary>
public sealed record U8WString(byte Value, string Text) : ILoginMessage
{
    public const ushort Id = 0x43;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.U8(Value).WStr(Text);
    internal static U8WString Read(ushort id, ref LoginReader r) => new(r.U8(), r.WStr());
}

/// <summary>S→C 0x47 (vtable 0x1435dbaa8, 0x14219bfe0/0x14219c1c0): u32, u16, then a u8 count of narrow strings.</summary>
public sealed record StringList47(uint A, ushort B, IReadOnlyList<string> Items) : ILoginMessage
{
    public const ushort Id = 0x47;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w)
    {
        w.U32(A).U16(B).U8(checked((byte)Items.Count));
        foreach (var s in Items) w.Str(s);
    }
    internal static StringList47 Read(ushort id, ref LoginReader r)
    {
        uint a = r.U32(); ushort b = r.U16(); int n = r.U8();
        var list = new List<string>(n);
        for (int i = 0; i < n && !r.Short; i++) list.Add(r.Str());
        return new(a, b, list);
    }
}

// ---------------------------------------------------------------- client → server

/// <summary>
/// C→S 0x03 (vtable 0x1435d8b88, write 0x14213c660, senders 0x14213ea10 and 0x140d05f70): account login.
/// Version is 2. MachineIdA comes from 0x14213e970 and MachineIdB from 0x14299b130 (32-byte client identifiers),
/// PasswordDigest is 32 bytes (the client hashes passwords with SHA-256 over UTF-16LE, 0x140e23290). Realm is the
/// realm byte (0x143a6002c) | 0x40. Flag94 requests Remember Password; Flag95 means PasswordDigest
/// carries the previously returned LoginResultPoe2.Digest saved credential.
/// </summary>
public sealed record AccountLogin(uint Version, string Account, byte[] MachineIdA, byte[] PasswordDigest, byte[] MachineIdB,
    bool Flag94, bool Flag95, byte Realm, byte B97) : ILoginMessage
{
    public const ushort Id = 0x03;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) =>
        w.U32(Version).Str(Account).Fixed(MachineIdA, 32).Fixed(PasswordDigest, 32).Fixed(MachineIdB, 32)
         .Bool(Flag94).Bool(Flag95).U8(Realm).U8(B97);
    internal static AccountLogin Read(ushort id, ref LoginReader r) =>
        new(r.U32(), r.Str(), r.Fixed(32), r.Fixed(32), r.Fixed(32), r.Bool(), r.Bool(), r.U8(), r.U8());
}

/// <summary>C→S 0x06 / 0x07 (vtable 0x1435d8ae8, 0x14213bf60/0x14213c050, senders 0x14213eba0 / 0x14213ef90): login with a string ticket.</summary>
public sealed record TicketLogin(ushort MessageId, string Ticket, byte Realm, byte[] MachineIdB, byte[] MachineIdA, byte B71) : ILoginMessage
{
    public void WriteFields(LoginWriter w) => w.Str(Ticket).U8(Realm).Fixed(MachineIdB, 32).Fixed(MachineIdA, 32).U8(B71);
    internal static TicketLogin Read(ushort id, ref LoginReader r) => new(id, r.Str(), r.U8(), r.Fixed(32), r.Fixed(32), r.U8());
}

/// <summary>C→S 0x08 (sender 0x140d60410): u32 + 8 raw bytes. Sent through the object at global+0x350, not the login object (+0x358).</summary>
public sealed record U32Raw64(uint A, ulong RawB) : ILoginMessage
{
    public const ushort Id = 0x08;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.U32(A).RawU64(RawB);
    internal static U32Raw64 Read(ushort id, ref LoginReader r) => new(r.U32(), r.RawU64());
}

/// <summary>C→S 0x0a (vtable 0x1435d8aa0, 0x14213c9f0/0x14213ca50, sender 0x140cf3150): two SHA-256 digests of UTF-16LE strings.</summary>
public sealed record TwoDigests(byte[] DigestA, byte[] DigestB) : ILoginMessage
{
    public const ushort Id = 0x0a;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.Fixed(DigestA, 32).Fixed(DigestB, 32);
    internal static TwoDigests Read(ushort id, ref LoginReader r) => new(r.Fixed(32), r.Fixed(32));
}

/// <summary>C→S 0x1c (sender 0x142140a80): two u16; the second defaults to the client's count at +0xe58.</summary>
public sealed record TwoU16(ushort A, ushort B) : ILoginMessage
{
    public const ushort Id = 0x1c;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.U16(A).U16(B);
    internal static TwoU16 Read(ushort id, ref LoginReader r) => new(r.U16(), r.U16());
}

/// <summary>C→S 0x22 (vtable 0x1435d8ac8, 0x14213ce00, sender 0x142140b40): 5 raw bytes decoded from a 10-hex-digit string.</summary>
public sealed record HexCode(byte[] Code) : ILoginMessage
{
    public const ushort Id = 0x22;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.Fixed(Code, 5);
    internal static HexCode Read(ushort id, ref LoginReader r) => new(r.Fixed(5));
}

/// <summary>C→S 0x2c (vtable 0x1435d8a80, 0x14213c4e0/0x14213c5a0, sender 0x140d01a60): Epic (EOS) login: wide string, realm, token blob.</summary>
public sealed record EpicLogin(string Name, byte Realm, byte[] Token) : ILoginMessage
{
    public const ushort Id = 0x2c;
    public ushort MessageId => Id;
    public void WriteFields(LoginWriter w) => w.WStr(Name).U8(Realm).Blob(Token);
    internal static EpicLogin Read(ushort id, ref LoginReader r) => new(r.WStr(), r.U8(), r.Blob());
}

public enum LoginDirection { ServerToClient, ClientToServer }

/// <summary>PoE2 0.5.5 and 1.0. Each connection uses a single dialect in both directions.</summary>
public enum LoginDialect { Poe2, Poe2V100 }

/// <summary>Id → layout tables for both directions and a framing-free stream decoder.</summary>
public static class LoginCodec
{
    private delegate ILoginMessage Reader(ushort id, ref LoginReader r);

    private static ILoginMessage ReadKeyExchange(ushort id, ref LoginReader r) => new KeyExchange(r.Blob(), r.Blob());
    private static ILoginMessage ReadEmpty(ushort id, ref LoginReader r) => new EmptyMessage(id);

    // Logical ids for PoE2 0.5.5f. The 1.0 tables below override only the layouts that changed.
    private static readonly Dictionary<ushort, Reader> Poe2ServerToClient = new()
    {
        [0x01] = ReadEmpty, [0x02] = ReadKeyExchange, [0x04] = LoginResultPoe2.Read,
        [0x0b] = U16Message.Read, [0x0d] = ResultPoe2.Read, [0x0f] = ResultPoe2.Read,
        [0x11] = CharacterDetailPoe2.Read, [0x13] = CreateCharacterResultPoe2.Read,
        [0x14] = InstanceInfoPoe2.Read, [0x15] = CharacterListPoe2.Read, [0x16] = U32U16U16.Read,
        [0x17] = U16Message.Read, [0x1a] = LeaguesWithProgress.Read, [0x1b] = LeagueListPoe2.Read, [0x1e] = U16Message.Read,
        [0x1f] = U32Message.Read, [0x20] = U32Message.Read,
        [0x24] = WStringMessage.Read, [0x25] = WStringMessage.Read, [0x26] = WStringMessage.Read,
        [0x28] = WStringMessage.Read, [0x29] = WStringMessage.Read,
        [0x3c] = TwoU32.Read, [0x3e] = RenameCharacterResultPoe2.Read, [0x41] = StringMessage.Read, [0x43] = U8WString.Read,
        [0x44] = U16Message.Read, [0x47] = StringList47.Read,
    };

    private static readonly Dictionary<ushort, Reader> Poe2ClientToServer = new()
    {
        [0x01] = ReadEmpty, [0x02] = ReadKeyExchange, [0x03] = AccountLogin.Read, [0x05] = TokenLoginPoe2.Read,
        [0x06] = TicketLogin.Read, [0x07] = TicketLogin.Read, [0x08] = U32Raw64.Read, [0x0a] = TwoDigests.Read,
        [0x0c] = DeleteCharacterPoe2.Read, [0x0e] = PlayPoe2.Read, [0x10] = CharacterDetailRequestPoe2.Read,
        [0x12] = CreateCharacterPoe2.Read, [0x18] = U32Message.Read, [0x19] = ReadEmpty,
        [0x1c] = TwoU16.Read, [0x21] = ReadEmpty, [0x22] = HexCode.Read, [0x23] = ReadEmpty,
        [0x2a] = WStringU8Message.Read, [0x2b] = WStringU8Message.Read, [0x2c] = EpicLogin.Read,
        [0x39] = ReadEmpty, [0x3a] = U8Message.Read, [0x3d] = RenameCharacterPoe2.Read,
        [0x3f] = WStringMessage.Read, [0x40] = WStringMessage.Read, [0x42] = U8Message.Read, [0x46] = U32Message.Read,
    };

    // The tables use logical ids. Only the codec translates between logical ids and wire ids.
    private static readonly Dictionary<ushort, Reader> Poe2V100ServerToClient = new(Poe2ServerToClient)
    {
        [0x04] = LoginResultPoe2.Read100, [0x15] = CharacterListPoe2.Read100,
    };
    private static readonly Dictionary<ushort, Reader> Poe2V100ClientToServer = new(Poe2ClientToServer)
    {
        [0x10] = CharacterDetailRequestPoe2.Read100,
    };

    public static bool IsKnown(LoginDirection dir, ushort id, LoginDialect dialect) =>
        Poe2Build.LoginFromWire(id, dialect) is ushort logical && Table(dir, dialect).ContainsKey(logical);

    /// <summary>
    /// Decodes one message from the start of <paramref name="buf"/>. Returns false if more bytes are needed. An unknown
    /// id throws: without a length prefix the rest of the stream cannot be resynchronized.
    /// </summary>
    public static bool TryDecode(LoginDirection dir, ReadOnlySpan<byte> buf, out ILoginMessage? message, out int consumed,
        LoginDialect dialect)
    {
        message = null; consumed = 0;
        var r = new LoginReader(buf);
        ushort wire = r.U16();
        if (r.Short) return false;
        if (Poe2Build.LoginFromWire(wire, dialect) is not ushort id || !Table(dir, dialect).TryGetValue(id, out var read))
            throw new InvalidDataException($"unknown {dir} login message 0x{wire:x4}");
        var m = read(id, ref r);
        if (r.Short) return false;
        message = m; consumed = r.Position;
        return true;
    }

    private static Dictionary<ushort, Reader> Table(LoginDirection dir, LoginDialect dialect) => (dir, dialect) switch
    {
        (LoginDirection.ServerToClient, LoginDialect.Poe2V100) => Poe2V100ServerToClient,
        (LoginDirection.ClientToServer, LoginDialect.Poe2V100) => Poe2V100ClientToServer,
        (LoginDirection.ServerToClient, LoginDialect.Poe2) => Poe2ServerToClient,
        (LoginDirection.ClientToServer, LoginDialect.Poe2) => Poe2ClientToServer,
        _ => throw new ArgumentOutOfRangeException(nameof(dialect)),
    };
}
