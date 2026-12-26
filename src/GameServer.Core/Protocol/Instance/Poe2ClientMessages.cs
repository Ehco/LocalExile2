using System.Buffers.Binary;
using System.Text;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The PoE2 client's instance messages (C→S) that the live logs show and that wave 87 decoded (PORTING-POE2.md, wave 87;
/// Agents/docs/poe2-client-messages.md has the whole catalogue): their names, their lengths for
/// <see cref="InstanceSessionPoe2.Split"/>, and how the server treats them. Ids are the code's (PoE2 0.5.5e numbering,
/// <see cref="Poe2WireIds"/>); on build 26744644 those from 0x2f1 up are 3 higher on the wire.
/// <para>Before this wave an id without a length stopped the split, and the rest of the client's read was dropped with
/// it: the tutorial's 0x23d after an 0x351 (live 2026-11-29), the chat channel joins after the 0x2e8 on entering. Each
/// length below is the client writer's (builder and writer addresses on Steam build 26744644, found from the send
/// 0x14212f0f0) and matches the live samples.</para>
/// </summary>
public static class Poe2ClientMessages
{
    /// <summary>What the server does with a message.</summary>
    public enum Handling
    {
        /// <summary>Answered or acted on.</summary>
        Handled,
        /// <summary>Framed and read, kept as session state only (no answer is due).</summary>
        Recorded,
        /// <summary>Framed and dropped on purpose: nothing a single-player server must do.</summary>
        Ignored,
    }

    /// <summary>One catalogued C→S message: its code id, a short name, its layout after the u16 id, and the server's
    /// handling.</summary>
    public sealed record Entry(ushort Id, string Name, string Layout, Handling Handling);

    /// <summary>C→S 0x62 (writer 0x141f48d70, builders 0x14016fa60 / 0x14016fb10, the "user_input_mode" setting): u8 route,
    /// u8 mode, then two u32 BE for mode 2 or one for mode 3 (the writer's switch). Live: modes 0 and 1, 4 bytes.</summary>
    public const ushort InputModeId = 0x62;

    /// <summary>C→S 0xec (builder 0x142102db0 from the stash panel 0x140b31830, writer 0x141f4caf0): the stash tabs'
    /// order. u8 route, u8 stash kind, u8 n, n × (u16 BE tab index, u16 BE position); the builder writes each position
    /// into its own tab record (+0x38, the record's Position) before sending, so no answer is due, and sends only the
    /// records whose position changed, 255 at most in one message (1.0.1: 0x1424eb080 from 0x140c9c7d0). Live after folder
    /// changes: <c>00EC 00 00 04 0000 0001 0001 0002 0002 0003 0003 0004</c>.</summary>
    public const ushort StashTabOrderId = 0xec;

    /// <summary>C→S 0x14c (builder 0x142138850, from the chat setup 0x141016430: "join_global_channel" /
    /// "join_trade_channel"): join a chat channel. u8 route, u16 BE channel (0xffff: any), u8 kind (0 global, 1 trade),
    /// u8, u8. Live on every entry: <c>014C 00 FFFF 00 01 00</c> and <c>014C 00 FFFF 01 01 00</c>.</summary>
    public const ushort JoinChannelId = 0x14c;

    /// <summary>C→S 0x15b (builder 0x140763d30, the shop's EShopPaymentPackagesResource): the shop asks for the point
    /// packages (S→C 0x15c, then C→S 0x145 for their prices, wave 56). Route only.</summary>
    public const ushort PointPackagesId = 0x15b;

    /// <summary>C→S 0x173 (builder 0x14212edb0, "FourLogOut"): Esc → Exit to Character Selection, also the death
    /// screen's exit. PoE1's 0x153: route only, answered by closing the instance connection.</summary>
    public const ushort ExitToCharacterSelectId = 0x173;

    /// <summary>C→S 0x178 (writer 0x141f51680; builders 0x140135e80, 0x1401355a0, the death screen 0x1403b42f0): the
    /// controller's target lock. u8 route, u8 flags (bit 0 none, bits 1–3 the reasons), then u32 BE the locked object id
    /// unless bit 0 is set. Live after a resurrect: <c>0178 00 02 00000000</c>.</summary>
    public const ushort TargetLockId = 0x178;

    /// <summary>C→S 0x1a9 (builder 0x14211f1f3, the 0x1a8 builder's other branch, for skills whose aim is a world cell):
    /// u8 route, i32 BE x, i32 BE y (absolute cells), u32 BE skill id.</summary>
    public const ushort AimAbsoluteId = 0x1a9;
    public const int AimAbsoluteLength = 15;

    /// <summary>C→S 0x1aa (builder 0x14211f1f3 when the cursor is on an object, vtable 0x1434fb8a0, writer 0x141f473a0
    /// "2 1 4 4"): the re-aim of a held action onto an object. u8 route, u32 BE object id, u32 BE skill id. Live
    /// 2026-11-29 while holding Chaos Bolt (skill 0x112) over monsters: <c>01AA 00 0000100C 00000112</c>.</summary>
    public const ushort AimAtObjectId = 0x1aa;
    public const int AimAtObjectLength = 11;

    /// <summary>C→S 0x200 (builder 0x140a6d6f0, "FourSocialFriendAccept"): a friend request's answer. u8 route, wstr
    /// account name, u8, u8.</summary>
    public const ushort FriendAnswerId = 0x200;

    /// <summary>C→S 0x2e8 (builders 0x141016430 / 0x14101c320, the options' "sprint_continues_with_move_input", stored
    /// at local player +0x20a): u8 route, u8 on. Sent on entering and when the option changes. Live:
    /// <c>02E8 00 00</c>.</summary>
    public const ushort SprintWithMoveSettingId = 0x2e8;

    /// <summary>C→S wire 0x31f (code 0x31c; builder 0x14101c320, the option "crossplay_disabled", the value negated):
    /// u8 route, u8 crossplay allowed.</summary>
    public const ushort CrossplaySettingId = 0x31c;

    /// <summary>C→S wire 0x321 (code 0x31e; builder 0x1401102b0 from the client's error reporter 0x14011c650, "[EXCEPTION]"):
    /// u8 route, u16 BE n, n bytes of ASCII text. Live 2026-11-29 right after an S→C 0x1d3: <c>0321 00 0010 "Buffer
    /// Underflow"</c>, the client's read of a server message ran past its end.</summary>
    public const ushort ClientErrorId = 0x31e;

    /// <summary>C→S wire 0x354 (code 0x351; builder 0x140f28e30, CheckPointQuickTravelTutorial's start, sent right after
    /// it subscribes to the instance's checkpoint list event): route only, the request for the area's checkpoint list
    /// (S→C wire 0x355, <see cref="InstanceCheckpointsPoe2.List"/>). Sent on entering while the tutorial is not
    /// complete, and with the tutorial's 0x23d.</summary>
    public const ushort CheckpointListRequestId = InstanceCheckpointsPoe2.ListRequestId;

    /// <summary>C→S wire 0x356 (code 0x353; builder 0x140d05970, a checkpoint node clicked on the area map): u8 route,
    /// u8 the node's number (<see cref="InstanceCheckpointsPoe2.ReadTravel"/>).</summary>
    public const ushort CheckpointTravelId = InstanceCheckpointsPoe2.TravelId;

    /// <summary>C→S 0x2b (vtable 0x1434fb548, writer 0x141f4c130 "2 1"): drop the item on the cursor onto the ground.
    /// Route only (<c>[local player +0x181]</c>). Built by the click-outside-the-panels handler 0x140171a00 (its item
    /// argument null: the cursor inventory, the player's inventory list entry 12, Cursor1) and by the confirmation's
    /// "Drop" callback 0x14019d020 (vtable 0x142f90ed8). The client keeps the item on its cursor until the server's
    /// inventory change takes it off. Live 2026-11-30 18:45: <c>002B00</c> ×9.
    /// <para>The client decides where it may be sent (0x140171a00): never in a town (WorldAreas IsTown, +0x14) or a
    /// hideout (IsHideout, +0x12a) or Site of the Chosen (HASH16 0xb5be), except a GiftBox (ItemClasses row 89) outside
    /// hideouts; there it opens ClientStrings InGameStateCannotDropInTown, "You cannot drop that item here. Destroy it
    /// instead?" (Keep / Destroy; a quest item gets a red "QuestItem" line and no popup), whose Destroy sends the command
    /// <see cref="DestroyCursorItemCommand"/> (0x1401728f0 → 0x14211e270). Outside, an item with socketed gems asks
    /// "Drop item with gem in it?" (InGameStateWarningDropItemWithGems; fossils and incubators likewise) before it is
    /// sent; an item with reclaimable cosmetic effects is refused (InGameStateCannotDropCosmetic).</para></summary>
    public const ushort DropHeldId = 0x2b;

    /// <summary>C→S 0x17 (vtable 0x1434fbf50, writer 0x141f464a0; built by the chat box's command matcher 0x14211cc30 for
    /// a Commands.dat row with SendsGenericCommandPacket, and by 0x14211e270): a generic chat command. u8 route, u8
    /// command (the Commands row + 1), wstr argument (at most 300 characters, 1000 for command 0x36). PoE1's 0x16.</summary>
    public const ushort CommandId = 0x17;

    /// <summary>Commands.dat row 8, "DestroyCursorItem" (/destroy) + 1: the town popup's Destroy and the typed /destroy.</summary>
    public const byte DestroyCursorItemCommand = 9;

    /// <summary>C→S wire 0x358 (code 0x355, vtable 0x1434fc758, writer slot 1 0x141f56400; builder 0x14212f340): the
    /// client leaves the instance. u8 route, u16 BE n, then n bytes of a client report: u16 6 and the 0x360-byte struct
    /// 0x1411ece60 builds. Live it is always 871 bytes (<c>0358 00 0362 0600 …</c>); framed at 3 bytes before, the report
    /// was logged as "0x0362 not framed, 868 B dropped" on every area change.</summary>
    public const ushort LeavingId = InstanceProtocolPoe2.LeavingId;

    /// <summary>C→S wire 0x362 (code 0x35f, vtable 0x1434fbe30, writer slot 1 0x141f56bd0; builder 0x1406f57b0): the
    /// microtransaction shop's UI event log. The shop's buttons ("Points", "Packs", "PurchasePress", ...) append one
    /// byte each to a buffer; event 0x28 sends it: u8 route, u16 BE n, n event bytes. The builder clears its buffer
    /// after sending and waits for nothing. Live 2026-11-30 after shop purchases: <c>0362 00 0002 1018</c>,
    /// <c>0362 00 0003 101818</c>, <c>0362 00 0001 11</c>.</summary>
    public const ushort ShopEventsId = 0x35f;

    /// <summary>The messages this class frames, named, with the server's handling (the other catalogued ones are in
    /// Agents/docs/poe2-client-messages.md).</summary>
    public static readonly IReadOnlyList<Entry> Framed =
    [
        new(InputModeId, "InputMode", "u8 route, u8 mode, [u32, u32 for mode 2 | u32 for mode 3]", Handling.Ignored),
        new(StashTabOrderId, "StashTabOrder", "u8 route, u8 stash kind, u8 n, n × (u16 tab, u16 position)", Handling.Handled),
        // The tab settings beside name and colour (InstanceStashSettingsPoe2; InstanceSessionPoe2.StashSettings.cs).
        new(InstanceStashSettingsPoe2.PublicId, "StashTabPublic", "u8 route, u8 stash kind, u16 tab, u64 sub-stash, u8 on", Handling.Handled),
        new(InstanceStashSettingsPoe2.DeleteFolderId, "StashFolderDelete", "u8 route, u8 stash kind, u16 folder", Handling.Handled),
        new(InstanceStashSettingsPoe2.NamedFolderId, "StashFolderCreate", "u8 route, u8 stash kind, wstr name, u16 n, n × u16 tab", Handling.Handled),
        new(InstanceStashSettingsPoe2.AffinitiesId, "StashTabAffinities", "u8 route, u8 stash kind, u16 tab, u8 n, n × (u8 affinity, u8 on)", Handling.Handled),
        new(JoinChannelId, "JoinChatChannel", "u8 route, u16 channel, u8 kind, u8, u8", Handling.Ignored),
        new(PointPackagesId, "ShopPointPackages", "u8 route", Handling.Ignored),
        new(TargetLockId, "TargetLock", "u8 route, u8 flags, [u32 object unless flags bit 0]", Handling.Ignored),
        new(AimAbsoluteId, "AimAtCell", "u8 route, i32 x, i32 y, u32 skill", Handling.Handled),
        new(AimAtObjectId, "AimAtObject", "u8 route, u32 object, u32 skill", Handling.Handled),
        new(FriendAnswerId, "FriendRequestAnswer", "u8 route, wstr account, u8, u8", Handling.Ignored),
        new(0x20b, "Shop0x20b", "u8 route, u32", Handling.Ignored),
        new(0x20d, "Shop0x20d", "u8 route, u32", Handling.Ignored),
        new(0x211, "Shop0x211", "u8 route, u32", Handling.Ignored),
        new(SprintWithMoveSettingId, "SprintContinuesWithMoveSetting", "u8 route, u8 on", Handling.Recorded),
        new(CrossplaySettingId, "CrossplaySetting", "u8 route, u8 allowed", Handling.Ignored),
        new(ClientErrorId, "ClientErrorReport", "u8 route, u16 n, n ASCII bytes", Handling.Handled),
        // The HUD's "Create a Portal to Town" (builder 0x1421236f0; InstanceSessionPoe2.TownPortal.cs answers it).
        new(TownPortalPoe2.CreateId, "CreateTownPortal", "u8 route", Handling.Handled),
        new(CheckpointListRequestId, "CheckpointListRequest", "u8 route", Handling.Handled),
        new(CheckpointTravelId, "CheckpointTravel", "u8 route, u8 number", Handling.Handled),
        new(DropHeldId, "DropHeldItem", "u8 route", Handling.Handled),
        new(CommandId, "ChatCommand", "u8 route, u8 command (Commands row + 1), wstr argument", Handling.Handled),
        new(LeavingId, "Leaving", "u8 route, u16 n, n bytes (u16 6, 0x360-byte client report)", Handling.Handled),
        new(ShopEventsId, "ShopEventLog", "u8 route, u16 n, n event bytes", Handling.Ignored),
    ];

    private static readonly Dictionary<ushort, Entry> ById = Framed.ToDictionary(e => e.Id);

    /// <summary>The catalogue entry of an id this class frames, or null.</summary>
    public static Entry? Of(ushort id) => ById.GetValueOrDefault(id);

    /// <summary>Whether this class knows the length of messages with this id.</summary>
    public static bool CanFrame(ushort id) => ById.ContainsKey(id);

    /// <summary>The length of the message at the start of <paramref name="data"/> when it is one of <see cref="Framed"/>;
    /// <see cref="int.MaxValue"/> when its length is not in yet (a count still to come); null for any other id.</summary>
    public static int? Length(ReadOnlySpan<byte> data)
    {
        if (data.Length < 2 || !ById.ContainsKey(BinaryPrimitives.ReadUInt16BigEndian(data))) return null;
        const int More = int.MaxValue;
        return BinaryPrimitives.ReadUInt16BigEndian(data) switch
        {
            InputModeId => data.Length < 4 ? More : data[3] switch { 2 => 12, 3 => 8, _ => 4 },
            StashTabOrderId => data.Length < 5 ? More : 5 + 4 * data[4],
            InstanceStashSettingsPoe2.PublicId => InstanceStashSettingsPoe2.PublicLength,
            InstanceStashSettingsPoe2.DeleteFolderId => InstanceStashSettingsPoe2.DeleteFolderLength,
            InstanceStashSettingsPoe2.NamedFolderId => InstanceStashSettingsPoe2.NamedFolderLength(data),
            InstanceStashSettingsPoe2.AffinitiesId => InstanceStashSettingsPoe2.AffinitiesLength(data),
            JoinChannelId => 8,
            TargetLockId => data.Length < 4 ? More : (data[3] & 1) != 0 ? 4 : 8,
            AimAbsoluteId => AimAbsoluteLength,
            AimAtObjectId => AimAtObjectLength,
            FriendAnswerId => FriendAnswerLength(data),
            0x20b or 0x20d or 0x211 => 7,
            SprintWithMoveSettingId or CrossplaySettingId or CheckpointTravelId => 4,
            ClientErrorId or LeavingId or ShopEventsId => data.Length < 5 ? More : 5 + BinaryPrimitives.ReadUInt16BigEndian(data[3..]),
            CommandId => CommandLength(data),
            _ => 3,   // PointPackagesId, CheckpointListRequestId, DropHeldId, TownPortal: route only
        };
    }

    // The wide string's characters have their own lengths (LoginReader.WStr), so the message is measured by reading it; a
    // string the client would refuse stops the split (null).
    private static int? FriendAnswerLength(ReadOnlySpan<byte> data)
    {
        try
        {
            var r = new LoginReader(data);
            r.U16(); r.U8(); r.WStr(); r.U8(); r.U8();
            return r.Short ? int.MaxValue : r.Position;
        }
        catch (InvalidDataException) { return null; }
    }

    private static int? CommandLength(ReadOnlySpan<byte> data)
    {
        try
        {
            var r = new LoginReader(data);
            r.U16(); r.U8(); r.U8(); r.WStr();
            return r.Short ? int.MaxValue : r.Position;
        }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>Reads a C→S 0x17: the command (Commands row + 1) and its argument, else null.</summary>
    public static (byte Command, string Argument)? ReadCommand(ReadOnlySpan<byte> m)
    {
        if (m.Length < 4 || BinaryPrimitives.ReadUInt16BigEndian(m) != CommandId) return null;
        try
        {
            var r = new LoginReader(m);
            r.U16(); r.U8();
            byte command = r.U8();
            string argument = r.WStr();
            return r.Short || r.Position != m.Length ? null : (command, argument);
        }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>Whether <paramref name="m"/> is a C→S 0x2b (drop the held item).</summary>
    public static bool IsDropHeld(ReadOnlySpan<byte> m) =>
        m.Length == 3 && BinaryPrimitives.ReadUInt16BigEndian(m) == DropHeldId;

    /// <summary>Reads a C→S 0x1aa: the object and the skill, else null.</summary>
    public static (uint ObjectId, uint SkillId)? ReadAimAtObject(ReadOnlySpan<byte> m) =>
        m.Length == AimAtObjectLength && BinaryPrimitives.ReadUInt16BigEndian(m) == AimAtObjectId
            ? (BinaryPrimitives.ReadUInt32BigEndian(m[3..]), BinaryPrimitives.ReadUInt32BigEndian(m[7..])) : null;

    /// <summary>Reads a C→S 0x1a9: the absolute cell and the skill, else null.</summary>
    public static (int X, int Y, uint SkillId)? ReadAimAbsolute(ReadOnlySpan<byte> m) =>
        m.Length == AimAbsoluteLength && BinaryPrimitives.ReadUInt16BigEndian(m) == AimAbsoluteId
            ? (BinaryPrimitives.ReadInt32BigEndian(m[3..]), BinaryPrimitives.ReadInt32BigEndian(m[7..]), BinaryPrimitives.ReadUInt32BigEndian(m[11..]))
            : null;

    /// <summary>The C→S 0x1a8 a 0x1a9 stands for: the same aim made relative to <paramref name="from"/>, the player's
    /// cell (the builder's 0x1a8 branch subtracts the player's position itself).</summary>
    public static byte[] RelativeAim((int X, int Y, uint SkillId) aim, (int X, int Y) from)
    {
        var m = new byte[InstanceSkillsPoe2.AimLength];
        BinaryPrimitives.WriteUInt16BigEndian(m, InstanceSkillsPoe2.AimId);
        BinaryPrimitives.WriteInt32BigEndian(m.AsSpan(3), aim.X - from.X);
        BinaryPrimitives.WriteInt32BigEndian(m.AsSpan(7), aim.Y - from.Y);
        BinaryPrimitives.WriteUInt32BigEndian(m.AsSpan(11), aim.SkillId);
        return m;
    }

    /// <summary>Reads a C→S 0x31e: the client's error text, else null.</summary>
    public static string? ReadClientError(ReadOnlySpan<byte> m)
    {
        if (m.Length < 5 || BinaryPrimitives.ReadUInt16BigEndian(m) != ClientErrorId) return null;
        int n = BinaryPrimitives.ReadUInt16BigEndian(m[3..]);
        return m.Length == 5 + n ? Encoding.ASCII.GetString(m.Slice(5, n)) : null;
    }

    /// <summary>Reads a C→S 0xec: the stash kind and each (tab, position), else null.</summary>
    public static (byte Kind, IReadOnlyList<(ushort Tab, ushort Position)> Order)? ReadStashTabOrder(ReadOnlySpan<byte> m)
    {
        if (m.Length < 5 || BinaryPrimitives.ReadUInt16BigEndian(m) != StashTabOrderId || m.Length != 5 + 4 * m[4]) return null;
        var order = new List<(ushort, ushort)>();
        for (int i = 0; i < m[4]; i++)
            order.Add((BinaryPrimitives.ReadUInt16BigEndian(m[(5 + 4 * i)..]), BinaryPrimitives.ReadUInt16BigEndian(m[(7 + 4 * i)..])));
        return (m[3], order);
    }

    /// <summary>Reads a C→S 0x2e8: the "sprint continues with move input" option, else null.</summary>
    public static bool? ReadSprintWithMoveSetting(ReadOnlySpan<byte> m) =>
        m.Length == 4 && BinaryPrimitives.ReadUInt16BigEndian(m) == SprintWithMoveSettingId ? m[3] != 0 : null;

    /// <summary>Whether <paramref name="m"/> is a C→S 0x173 (Exit to Character Selection).</summary>
    public static bool IsExitToCharacterSelect(ReadOnlySpan<byte> m) =>
        m.Length >= 2 && BinaryPrimitives.ReadUInt16BigEndian(m) == ExitToCharacterSelectId;

    /// <summary>A friend answer's account name (for the log), else null.</summary>
    public static string? ReadFriendAnswer(ReadOnlySpan<byte> m)
    {
        if (m.Length < 5 || BinaryPrimitives.ReadUInt16BigEndian(m) != FriendAnswerId) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8();
        string name = r.WStr();
        return r.Short ? null : name;
    }
}
