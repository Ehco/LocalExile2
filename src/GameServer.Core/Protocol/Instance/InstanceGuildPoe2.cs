using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Guilds on build 26744644 (PORTING-POE2.md, wave 60; create, rename, status, rejoin and the stash seen live on 1.0,
/// build 27491293: "CLIENT-05" there). The guild goes over the instance connection, to the local player (u8 route 0 after the id). The local player dispatcher's pre-filter 0x1420fd9b0
/// handles S→C 0x166–0x16c (it logs "Guild invite added", "Joined guild named …", "Left guild", "Guild member added /
/// updated / removed", "Guild details changed") and keeps the guild state at local player +0x40a0 (0x88 bytes, members
/// at +0x70, 0x30 each). The C→S builders were found as in wave 47 (stores of the id and the class vtable before the send
/// 0x14212f0f0); the factory (0x142180510) gives the S→C classes.
/// <para>A guild's <b>details</b> (writer 0x141f44ab0, reader 0x141f44b60; state +0x00): wstr name (+0x00, "Joined guild
/// named" prints it), wstr tag (+0x20), wstr status message (+0x40: C→S 0x16d compares the status box with it), raw u64
/// (+0x60), u16 BE (+0x68). A <b>member</b> (writer 0x141f44bf0, 0x30 bytes): wstr account name (+0x00; the client finds
/// its own entry by the name 0x1420fce30 gives, the account of its character), raw u64 (+0x20), u8 type (+0x28), u8
/// (+0x29).</para>
/// </summary>
public static class InstanceGuildPoe2
{
    // ---- S→C ----

    /// <summary>S→C 0x166 (class 0x143520a80, write 0x14216d060): an invite. u8 route, u16 BE index, a guild's details,
    /// wstr (the inviter). Not sent: nobody invites on a single-player server.</summary>
    public const ushort InviteAddedId = 0x166;

    /// <summary>S→C 0x167 (the "u8, u16" class 0x1434fb5e8): an invite gone, u8 route, u16 BE index. Not sent.</summary>
    public const ushort InviteRemovedId = 0x167;

    /// <summary>
    /// S→C 0x168 (class 0x143520860 size 0xa0, write 0x14216d320, read 0x14216d4c0; case 0x1420ff169): the player is in a
    /// guild. u8 route, the details, u16 BE member count, the members. The case allocates the 0x88-byte state
    /// (0x1420fac50), stores it at local player +0x40a0 and tells the listeners at +0x1830 (the guild panel,
    /// UserInterface_Gamepad::GuildJoinedHandler). Sent on entering an area while the player has a guild, and after a
    /// create.
    /// </summary>
    public const ushort JoinedId = 0x168;

    /// <summary>S→C 0x169 (the route-only class 0x1434fb548; case 0x1420ff431): left the guild. The state at +0x40a0 is
    /// freed (0x142108a70 with null) and the listeners at +0x18b0 told.</summary>
    public const ushort LeftId = 0x169;

    /// <summary>S→C 0x16a (class 0x143521788, write 0x14216d6a0; case 0x1420ff4f5): one member added, or updated when
    /// the state has a member of that name (the update handler gets the old type). u8 route, a member.</summary>
    public const ushort MemberId = 0x16a;

    /// <summary>S→C 0x16b (the "u8, wstr" class 0x1434fb5a8; case 0x1420ff6f6): a member removed by account name.</summary>
    public const ushort MemberRemovedId = 0x16b;

    /// <summary>S→C 0x16c (class 0x1435214a8, write 0x14216d950; case 0x1420ff2e7): the details changed (0x142102a10
    /// copies them into the state, listeners at +0x1ab0). u8 route, the details.</summary>
    public const ushort DetailsId = 0x16c;

    /// <summary>
    /// S→C 0xc6 (0xd3 on 1.0; class vtable 0x143ac6268 in build 27491293, read 0x14253fc50, dispatcher case 0x14250b6e6):
    /// a player of the area, for the client's list at instance session +0x2998. The client finds its own account name by
    /// its character's name there (0x1424d05f0); without this message the name is empty, it finds itself in no guild and
    /// the Guild panel lists nobody and offers no leader's controls. Seen live.
    /// </summary>
    public const ushort PlayerInfoId = 0xc6;

    /// <summary>The flag of <see cref="PlayerInfo"/> for a player who is online: the character's fields follow.</summary>
    public const byte PlayerOnline = 4;

    /// <summary>
    /// S→C 0xc6 for an online player (record reader 0x14215c0f0): u8, wstr account, wstr, raw u64, u8 flags, wstr
    /// character, u8 level, u8 class, u16 BE area, u16 BE, wstr league, wstr, u8, then a u8 that is 0 without the last
    /// optional block. The strings and numbers this server has no meaning for are empty or 0.
    /// </summary>
    public static byte[] PlayerInfo(string account, string character, byte level, byte characterClass, ushort area = 0, string league = "") =>
        new LoginWriter().U16(PlayerInfoId).U8(0).WStr(account).WStr("").RawU64(0).U8(PlayerOnline)
            .WStr(character).U8(level).U8(characterClass).U16(area).U16(0).WStr(league).WStr("").U8(0).U8(0).ToArray();

    /// <summary>
    /// GuildMemberType as the client reads it (0x1424d8b60 in build 27491293, which returns 5 for an account that is not
    /// in the state's list): 3 is the leader. Every leader's control (the name and status boxes, 0x140c37ac0; the guild
    /// shop and stash rights) asks for 3. <c>Game_POE2_GUILD_LEADER_TYPE</c> overrides it.
    /// </summary>
    public const byte MemberPlain = 0, LeaderType = 3, NotAMember = 5;

    public sealed record Details(string Name, string Tag, string Status, ulong Id = 0, ushort Value = 0);

    public sealed record Member(string Account, byte Type, ulong Value = 0, byte Flag = 1);

    private static LoginWriter WriteDetails(LoginWriter w, Details d) =>
        w.WStr(d.Name).WStr(d.Tag).WStr(d.Status).RawU64(d.Id).U16(d.Value);

    private static LoginWriter WriteMember(LoginWriter w, Member m) => w.WStr(m.Account).RawU64(m.Value).U8(m.Type).U8(m.Flag);

    public static byte[] Joined(Details details, IReadOnlyList<Member> members)
    {
        var w = WriteDetails(new LoginWriter().U16(JoinedId).U8(0), details).U16(checked((ushort)members.Count));
        foreach (var m in members) WriteMember(w, m);
        return w.ToArray();
    }

    public static byte[] Left() => new LoginWriter().U16(LeftId).U8(0).ToArray();

    public static byte[] MemberChanged(Member member) => WriteMember(new LoginWriter().U16(MemberId).U8(0), member).ToArray();

    public static byte[] MemberRemoved(string account) => new LoginWriter().U16(MemberRemovedId).U8(0).WStr(account).ToArray();

    public static byte[] DetailsChanged(Details details) => WriteDetails(new LoginWriter().U16(DetailsId).U8(0), details).ToArray();

    // ---- C→S ----

    /// <summary>
    /// The guild's C→S messages. All but 0x162 / 0x163 are the "u8 route, wstr" class (vtable 0x1434fb5a8, writer
    /// 0x141f467f0):
    /// <list type="bullet">
    /// <item>0x160 <see cref="CreateId"/>: create a guild with that name (0x140aca810, the create entry's text box at
    /// +0x420; 0x140ab64b0 sends it when its +0x310 flag is clear, else 0x16e);</item>
    /// <item>0x16e <see cref="RenameId"/>: the guild bar's name box (0x140acb470), sent only when the trimmed text differs
    /// from the state's name (+0x00);</item>
    /// <item>0x16d <see cref="SetStatusId"/>: the status message box (0x140acb670), sent when it differs from +0x40;</item>
    /// <item>0x165 <see cref="RemoveMemberId"/>: remove an account (0x142104720): 0x140a6d560 sends it with the player's
    /// own account (0x1420fce30) when the state is set, which is <b>leaving</b>; the member list's and the gamepad
    /// panel's kick (0x140ad83a0, 0x140c488a0) send another member's;</item>
    /// <item>0x161 <see cref="InviteId"/>: a name, from the player menus (0x140adafd0, 0x140ae0040, 0x140c43890), next to
    /// the party's 0x100 / 0x200 builders: taken to be the guild invite;</item>
    /// <item>0x16f: an empty string (0x140d8b210); meaning not known, logged.</item>
    /// </list>
    /// 0x162 / 0x163 are "u8 route, u16 BE" (vtable 0x1434fb5e8, writer 0x141f47e60), from the create window
    /// (0x140ac7370 / 0x140ac73e0) and the gamepad panel: taken to be accept / decline of an invite by index.
    /// </summary>
    public const ushort CreateId = 0x160, InviteId = 0x161, AcceptInviteId = 0x162, DeclineInviteId = 0x163,
        RemoveMemberId = 0x165, SetStatusId = 0x16d, RenameId = 0x16e, UnknownStringId = 0x16f;

    public const int InviteAnswerLength = 5;

    private static readonly HashSet<ushort> StringMessages = [CreateId, InviteId, RemoveMemberId, SetStatusId, RenameId, UnknownStringId];

    /// <summary>Whether <see cref="Length"/> measures messages with this id.</summary>
    public static bool IsFramed(ushort id) => StringMessages.Contains(id) || id == AcceptInviteId || id == DeclineInviteId;

    /// <summary>Bytes of the guild message at the start of <paramref name="m"/>; null when it is cut off or not one.</summary>
    public static int? Length(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2) return null;
        ushort id = BinaryPrimitives.ReadUInt16BigEndian(m);
        if (id is AcceptInviteId or DeclineInviteId) return m.Length >= InviteAnswerLength ? InviteAnswerLength : null;
        if (!StringMessages.Contains(id)) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8(); r.WStr();
        return r.Short ? null : r.Position;
    }

    /// <summary>A "u8 route, wstr" guild message: its id and text, or null for any other message.</summary>
    public static (ushort Id, string Text)? ReadString(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2 || !StringMessages.Contains(BinaryPrimitives.ReadUInt16BigEndian(m))) return null;
        var r = new LoginReader(m);
        ushort id = r.U16(); r.U8();
        string text = r.WStr();
        return r.Short ? null : (id, text);
    }

    /// <summary>C→S 0x162 / 0x163: (accept, invite index), or null.</summary>
    public static (bool Accept, ushort Index)? ReadInviteAnswer(ReadOnlySpan<byte> m) =>
        m.Length == InviteAnswerLength && BinaryPrimitives.ReadUInt16BigEndian(m) is AcceptInviteId or DeclineInviteId
            ? (BinaryPrimitives.ReadUInt16BigEndian(m) == AcceptInviteId, BinaryPrimitives.ReadUInt16BigEndian(m[3..])) : null;

    // ---- names ----

    /// <summary>The longest name, tag and status message the server keeps (the client's limits are only known by their
    /// errors, GuildNameTooLong / GuildTagTooLong / GuildTagTooShort / GuildStatusMessageTooLong).</summary>
    public const int MaxName = 30, MinTag = 2, MaxTag = 6, MaxStatus = 255;

    /// <summary>A name the server accepts: trimmed, 1 to <see cref="MaxName"/> characters, letters, digits and single
    /// spaces; null otherwise.</summary>
    public static string? CleanName(string? text)
    {
        string t = string.Join(' ', (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return t.Length is > 0 and <= MaxName && t.All(c => char.IsLetterOrDigit(c) || c == ' ') ? t : null;
    }

    /// <summary>A tag the server accepts: <see cref="MinTag"/> to <see cref="MaxTag"/> letters or digits; null otherwise.</summary>
    public static string? CleanTag(string? text)
    {
        string t = (text ?? "").Trim();
        return t.Length is >= MinTag and <= MaxTag && t.All(char.IsLetterOrDigit) ? t : null;
    }

    /// <summary>The tag a new guild gets: the name's letters and digits, up to <see cref="MaxTag"/>, upper case ("GLD"
    /// for a name with fewer than <see cref="MinTag"/>).</summary>
    public static string DefaultTag(string name)
    {
        string t = new([.. name.Where(char.IsLetterOrDigit).Take(MaxTag)]);
        return t.Length >= MinTag ? t.ToUpperInvariant() : "GLD";
    }

    // ---- the guild stash ----

    /// <summary>
    /// The guild stash's tab inventories: <b>inventory manager 2</b>. 0xdf / 0xde's manager byte goes through
    /// 0x142124d40 (0 → local player +0x1b8, 1 → +0x358, 2 → the stash manager +0x1b0's +0x3c18), and the stash page of a
    /// kind-1 tab looks its inventory up there (0x140c9ee40: page kind +0x431 1 → +0x1b0 → +0x3c18; 0 and 2 → +0x1b8); the
    /// item grids treat a row-26 inventory of that manager as the guild's (0x140447100). Ids 0x900 + tab, apart from the
    /// personal tabs' 0x800 + tab, because the grid's moves (0x2a / 0x99 / 0x2c) name only the inventory id.
    /// </summary>
    public const byte GuildManager = InstanceStash.GuildManager;

    /// <summary>The most guild stash tabs the server keeps (each purchase of a Premium Guild Stash Tab adds one).</summary>
    public const int MaxTabs = 32;

    public static uint TabInventoryId(int index) => 0x900u + (uint)index;

    public static int? TabIndex(uint inventoryId) =>
        inventoryId >= TabInventoryId(0) && inventoryId < TabInventoryId(MaxTabs) ? (int)(inventoryId - TabInventoryId(0)) : null;

    /// <summary>The guild tabs' records, sent with S→C 0x14e kind 1 (<see cref="InstanceStashPoe2.TabList"/>): normal tabs
    /// "Guild 1" …, loaded (the page is built on the inventory the server created), each its own inventory id.</summary>
    public static IReadOnlyList<InstanceStash.Tab> Tabs(int count) =>
        [.. Enumerable.Range(0, Math.Clamp(count, 0, MaxTabs)).Select(i => new InstanceStash.Tab((ushort)i, $"Guild {i + 1}",
            TabInventoryId(i), InstanceStashPoe2.NormalStash, 0x3c, 0x6e, 0x3c, Position: (ushort)i, Loaded: true))];

    /// <summary>S→C 0x98 kind 2: the guild stash panel (0x142120852, listeners at local player +0xb48; PoE1's 0x7b kind 2),
    /// with the GuildStash object and no tab selected.</summary>
    public const byte OpenGuildStashUi = InstanceStash.OpenGuildStashUi;

    /// <summary>The stash kind the guild's stash messages carry (0x14e, 0xe7, 0x101 …).</summary>
    public const byte StashKind = InstanceStash.Guild;

    // ---- the shop ----

    /// <summary>The catalogue id of the Premium Guild Stash Tab (cached shop data, "guild": true, 50 points): a purchase
    /// with the guild flag adds one normal guild tab.</summary>
    public const string GuildStashTabItem = "GuildStashTab";

    // ---- chat ----

    public enum CommandKind { Help, Show, Create, Tag, Status, Rename, Leave, Points }

    /// <summary><c>/myguild</c> (<c>/guild</c> is the client's own WarpToGuildHideout command): <c>/myguild</c> shows the
    /// guild, <c>/myguild create &lt;name&gt; [tag]</c>, <c>/myguild tag &lt;tag&gt;</c>, <c>/myguild motd &lt;text&gt;</c>,
    /// <c>/myguild rename &lt;name&gt;</c>, <c>/myguild leave</c>, <c>/myguild points [set] &lt;amount&gt;</c> (the shop's
    /// /points syntax). Null for any other line.</summary>
    public static (CommandKind Kind, string Argument)? ParseCommand(string text)
    {
        string t = text.Trim();
        const string word = "/myguild";
        if (!t.StartsWith(word, StringComparison.OrdinalIgnoreCase)) return null;
        string rest = t[word.Length..];
        if (rest.Length > 0 && !char.IsWhiteSpace(rest[0])) return null;
        rest = rest.Trim();
        if (rest.Length == 0) return (CommandKind.Show, "");
        int space = rest.IndexOf(' ');
        string verb = (space < 0 ? rest : rest[..space]).ToLowerInvariant(), arg = space < 0 ? "" : rest[(space + 1)..].Trim();
        return verb switch
        {
            "create" => (CommandKind.Create, arg),
            "tag" => (CommandKind.Tag, arg),
            "motd" or "status" => (CommandKind.Status, arg),
            "rename" => (CommandKind.Rename, arg),
            "leave" or "disband" => (CommandKind.Leave, arg),
            "points" => (CommandKind.Points, arg),
            _ => (CommandKind.Help, rest),
        };
    }
}

/// <summary>
/// The guild's points, for the shop (wave 60): what the shop code needs to show the guild's balance (S→C 0x14a's third
/// u32, local player +0x42f4) and to pay a purchase whose 0x140 has the guild flag. Implemented by the session
/// (<see cref="InstanceSessionPoe2"/>); every member is called under the session's lock.
/// </summary>
public interface IGuildPoints
{
    /// <summary>Whether the player is in a guild (guilds switched on and one created).</summary>
    bool HasGuild { get; }

    /// <summary>The guild's points (0 without a guild): the value for 0x14a's guild field.</summary>
    uint GuildPoints { get; }

    /// <summary>Pays <paramref name="price"/> from the guild's points for the catalogue item <paramref name="itemId"/> and
    /// grants it to the guild: a guild stash tab, or a guild cosmetic (<paramref name="mtxHash"/>, its MtxTypes HASH32,
    /// kept in the guild's owned list). Returns the 0x141 code (<see cref="InstanceShopPoe2.Success"/> or a refusal);
    /// nothing changes on a refusal. Saves the guild.</summary>
    ushort SpendGuildPoints(string itemId, uint price, uint? mtxHash);

    /// <summary>The guild's owned microtransactions (MtxTypes HASH32s), for the shop's guild list (0x227 list 3).</summary>
    IReadOnlyList<uint> GuildMicrotransactions { get; }
}
