using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The in-game microtransaction shop on build 26744644 (PORTING-POE2.md, wave 56; static, not yet seen live). The
/// catalogue (categories, items, prices, images) is not ours: the client fetches it from the web (EShopResource) and keeps
/// it under %LOCALAPPDATA%/Path of Exile 2/ShopData. What goes over the instance connection is the points balance, the
/// purchases, the owned lists and the worn cosmetics, all with a u8 route 0 after the id.
/// </summary>
public static class InstanceShopPoe2
{
    /// <summary>The balance is a u32 in the client (local player +0x42f0, read by the shop's label through
    /// 0x140282040, which formats it unsigned): the most points the server can give.</summary>
    public const uint MaxPoints = uint.MaxValue;

    /// <summary>C→S 0x144 (3 bytes: u8 route; class vtable 0x1434fb548, the route-only class): the shop asks for the
    /// balance. Sent when the shop opens (0x140716e20, with 0x225) and by the item details pages (0x140d9ca10,
    /// 0x140da3110), which then show local player +0x42f0.</summary>
    public const ushort BalanceRequestId = 0x144;
    public const int BalanceRequestLength = 3;

    public static bool IsBalanceRequest(ReadOnlySpan<byte> m) =>
        m.Length == BalanceRequestLength && BinaryPrimitives.ReadUInt16BigEndian(m) == BalanceRequestId;

    /// <summary>S→C 0x14a (class vtable 0x1434fc068, read 0x141f552a0; local player dispatcher 0x1420fd9b0 case
    /// 0x14210044a): u8 route, then four u32 BE into local player +0x42f0 (the points), +0x42fc (added to the points by
    /// the console details panel 0x140d90db0), +0x42f4 (the guild's points) and +0x42f8, then the listeners at +0x2530
    /// (the shop's main page registers there: 0x140714f80 through its owner's +0xdc8).</summary>
    public const ushort BalanceId = 0x14a;
    public const int BalanceLength = 19;

    public static byte[] Balance(uint points, uint guildPoints = 0) =>
        new LoginWriter().U16(BalanceId).U8(0).U32(points).U32(0).U32(guildPoints).U32(0).ToArray();

    /// <summary>
    /// C→S 0x140 (class vtable 0x1434fbb80, writer 0x141f50410, built by 0x1406bd290): one item of a purchase. u8 route,
    /// wstr the shop item's id (its catalogue "id", e.g. "BanditOtterPet"), wstr (empty from the cart), u32 BE its price
    /// (the catalogue's "cost"), u8 1 for a guild item (paid with the guild's points). The cart's buy
    /// (EShopCart::DoBuyAction 0x1407bbe50 → 0x1407186c0) queues the cart's items in the purchase manager
    /// (singleton 0x140718570, queue +0x88, 0x50 bytes each); its tick (0x1407145f0) sends the next one 0.2 s after the
    /// last was answered (<see cref="PurchaseResult"/>), so every 0x140 needs its 0x141.
    /// </summary>
    public const ushort PurchaseId = 0x140;

    public sealed record Purchase(string ItemId, string Extra, uint Price, bool Guild);

    /// <summary>Bytes of the 0x140 at the start of <paramref name="m"/>, or null if it is cut off.</summary>
    public static int? PurchaseLength(ReadOnlySpan<byte> m)
    {
        var r = new LoginReader(m);
        r.U16(); r.U8(); r.WStr(); r.WStr(); r.U32(); r.U8();
        return r.Short ? null : r.Position;
    }

    public static Purchase? ReadPurchase(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(m) != PurchaseId) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8();
        string item = r.WStr(), extra = r.WStr();
        uint price = r.U32();
        bool guild = r.U8() != 0;
        return r.Short ? null : new Purchase(item, extra, price, guild);
    }

    /// <summary>S→C 0x141 (the "u8, u16" class 0x1434fb5e8, read 0x141f47ee0; dispatcher case 0x1421005ad → local player
    /// +0x24b0, which the purchase manager listens on, 0x140718d50): u8 route, u16 BE result. 0 is success: the next
    /// queued item goes out, and after the last the client plays PurchaseComplete. Anything else is shown through the
    /// language's BackendErrors table (0x1425dcef0) and ends the purchase (0x140719190).</summary>
    public const ushort PurchaseResultId = 0x141;

    public static byte[] PurchaseResult(ushort code) => new LoginWriter().U16(PurchaseResultId).U8(0).U16(code).ToArray();

    /// <summary>
    /// The answer to a granted purchase: what it changed (<paramref name="grants"/>: the owned lists, a box's record, a
    /// tab's inventory and list), then the balance, then <see cref="PurchaseResult"/> 0, last. The order is the client's:
    /// the 0x141 handler (purchase manager 0x140718d50), after the cart's last item, plays PurchaseComplete and at once
    /// refreshes the shop's open page (shop panel 0x1407704f0, page list +0x4c8 at +0x388, vtable +0x410). For the item
    /// page (vtable 0x143087078) that refresh is 0x1407d0500, which shows its Equip button (+0x438) enabled only when
    /// 0x1407d0ac0 finds the item's hash (catalogue item +0xa8 → MTXTypeGameSpecific row +0x10, 0x140eb25e0) in the
    /// owned records (local player +0x40e0, the 0x227 list 0). Nothing refreshes the page again when a later 0x227
    /// arrives, so records sent after the 0x141 left a bought item's Equip greyed until the page was opened again
    /// (live 2026-12-01).
    /// </summary>
    public static IReadOnlyList<byte[]> Completed(IEnumerable<byte[]> grants, uint points, uint guildPoints = 0) =>
        [.. grants, Balance(points, guildPoints), PurchaseResult(Success)];

    /// <summary>The 0x141 results the server uses: 0 and BackendErrors rows (build 26744644) + 1, as PoE1's 0x12d codes
    /// are (Agents/docs/protocol/10-chat-and-commands.md §2; the + 1 is not verified on PoE2).</summary>
    public const ushort Success = 0;
    /// <summary>BackendErrors row 101, MicrotransactionDoesNotExist: "Microtransaction does not exist."</summary>
    public const ushort DoesNotExist = 102;
    /// <summary>Row 92, MultiplePurchasesNotAllowed: "You may only purchase this microtransaction once."</summary>
    public const ushort AlreadyOwned = 93;
    /// <summary>Row 256, NotEnoughPointsForTransaction: "You don't have enough points to complete this transaction."</summary>
    public const ushort NotEnoughPoints = 257;

    /// <summary>C→S 0x225 (4 bytes; class vtable 0x1434fbfb0, writer 0x141f52450): PoE1's 0x1f2 with the route byte, u8
    /// route, u8 lists (the bits of <see cref="InstanceMicrotransactions.Lists"/>). The shop sends 7 when it opens (owned
    /// records, the store's owned list, hideouts), the cosmetics panel 1. A list is asked once per session: the client
    /// sets its requested flag (local player +0x3f53 records, +0x3f57 store owned, +0x3f55 guild) and waits on its loaded
    /// flag.</summary>
    public const ushort ListsRequestId = 0x225;
    public const int ListsRequestLength = 4;

    public static InstanceMicrotransactions.Lists? ReadListsRequest(ReadOnlySpan<byte> m) =>
        m.Length == ListsRequestLength && BinaryPrimitives.ReadUInt16BigEndian(m) == ListsRequestId
            ? (InstanceMicrotransactions.Lists)(m[3] & 0x1f) : null;

    /// <summary>
    /// S→C 0x227 (class vtable 0x1435215e8, read 0x142172360; dispatcher case 0x1420ff850): PoE1's 0x1f4 with the route
    /// byte. u8 route, u32 BE count, the records (0x141f40c20, 0x198 bytes each, PoE1's record: u8 flags, u32 BE MtxTypes
    /// HASH32, u32 BE id, raw u64, wstr name, wstr description, u8, then two optionals, u8 0 each (0x141f5add0: a 6-way
    /// variant, 0x141f5af80: a 2-way one); flags bit 1 would add a u32), u8 list, read as bits: bit 0 clear →
    /// <see cref="InstanceMicrotransactions.Records"/> → local player +0x40e0, loaded +0x3f52;
    /// <see cref="InstanceMicrotransactions.StoreOwned"/> → +0x40f8, loaded +0x3f56; 3 → the guild's, +0x4110). Each
    /// message replaces its list.
    /// </summary>
    public const ushort OwnedId = 0x227;

    public static byte[] Owned(IReadOnlyList<InstanceMicrotransactions.Record> records, byte list)
    {
        // An unopened mystery box is not "already owned" in the store: more can be bought (wave 58).
        if (list == InstanceMicrotransactions.StoreOwned) records = [.. records.Where(r => !InstanceMysteryBoxesPoe2.IsBoxRecord(r.Id))];
        var w = new LoginWriter().U16(OwnedId).U8(0).U32((uint)records.Count);
        foreach (var r in records)
            w.U8(r.Flags8).U32(r.MtxTypeHash).U32(r.Id).RawU64(r.Qword).WStr(r.Name).WStr(r.Description).U8(r.Flags9).U8(0).U8(0);
        return w.U8(list).ToArray();
    }

    /// <summary>S→C 0x228 (class vtable 0x1435218e8, read 0x1421725f0; dispatcher case 0x1420ff9de): PoE1's 0x1f5 with
    /// the route byte. u8 route, u8 flags (bit 0: the guild's list), compact count, a Hideouts row byte each; sets the
    /// hideout list's loaded flag (+0x3f58, the guild's +0x3f5a). Sent empty.</summary>
    public const ushort HideoutsId = 0x228;

    public static byte[] Hideouts(bool guild) => new LoginWriter().U16(HideoutsId).U8(0).U8((byte)(guild ? 1 : 0)).U8(0).ToArray();

    /// <summary>
    /// S→C 0x229 (class vtable 0x143520c58, read 0x142170b80; local player dispatcher case 0x1420ffae1): PoE1's 0x1f6
    /// with the route byte. u8 route, then 16 raw bytes: one bit per Hideouts row (85 on this build; row r is byte r / 8,
    /// bit r % 8, the lowest first), the hideouts unlocked without a microtransaction. The first one sizes the bitset at
    /// local player +0x4020 to the Hideouts row count (0x1401f4d50) and sets its ready flag +0x3f4d; later ones report each
    /// newly set bit (0x140318530).
    /// <para>The client's "hideout owned?" test (0x1408d65e0, from the hideout tiles 0x1409232f0 and 0x140d52a60) looks a
    /// Hideouts row with IsEnabled (+0x32) and an MtxType (+0x45) up in the 0x228 lists (+0x4128, the guild's +0x4140),
    /// and any other row in that bitset, without checking that it was sized. So an 0x228 (which sets the hideout list's
    /// loaded flag, and makes the shop draw its hideout tiles) without an 0x229 first reads through a null bitset: the
    /// crash of 2026-11-29 at 0x1408d66a5 (<c>test dword ptr [r8], eax</c>) after the shop's 0x225.</para>
    /// </summary>
    public const ushort HideoutUnlocksId = 0x229;
    public const int HideoutUnlocksLength = 19;
    /// <summary>The mask's bits: the client reads 16 bytes whatever the Hideouts row count.</summary>
    public const int HideoutUnlockBits = 128;

    public static byte[] HideoutUnlocks(IEnumerable<int>? rows = null)
    {
        var bits = new byte[HideoutUnlockBits / 8];
        foreach (int row in rows ?? [])
        {
            if (row is < 0 or >= HideoutUnlockBits) throw new ArgumentOutOfRangeException(nameof(rows), row, "the 0x229 mask has 128 bits");
            bits[row / 8] |= (byte)(1 << (row % 8));
        }
        return new LoginWriter().U16(HideoutUnlocksId).U8(0).Bytes(bits).ToArray();
    }

    /// <summary>The answers to a 0x225: one 0x227 or 0x228 per list asked, the guild's empty (no guild). A hideout list
    /// goes after an 0x229 (no hideout unlocked), which the client's hideout test needs (<see cref="HideoutUnlocks"/>).</summary>
    public static IEnumerable<byte[]> AnswerLists(InstanceMicrotransactions.Lists lists, IReadOnlyList<InstanceMicrotransactions.Record> owned)
    {
        if (lists.HasFlag(InstanceMicrotransactions.Lists.Records)) yield return Owned(owned, InstanceMicrotransactions.Records);
        if (lists.HasFlag(InstanceMicrotransactions.Lists.StoreOwned)) yield return Owned(owned, InstanceMicrotransactions.StoreOwned);
        if ((lists & (InstanceMicrotransactions.Lists.Hideouts | InstanceMicrotransactions.Lists.GuildHideouts)) != 0) yield return HideoutUnlocks();
        if (lists.HasFlag(InstanceMicrotransactions.Lists.Hideouts)) yield return Hideouts(guild: false);
        if (lists.HasFlag(InstanceMicrotransactions.Lists.GuildStore)) yield return Owned([], InstanceMicrotransactions.StoreSecond);
        if (lists.HasFlag(InstanceMicrotransactions.Lists.GuildHideouts)) yield return Hideouts(guild: true);
    }

    /// <summary>
    /// C→S 0x22c (9 bytes; class vtable 0x1434fc718, writer 0x141f52580): PoE1's 0x1f9 with the route byte, the Equip
    /// (and Unequip) of a cosmetic: u8 route (the local player's +0x181), u8 MicrotransactionSlot Id, u32 BE the owned
    /// record's id (0 empties the slot), u8 option. Sent by the cosmetics class (vtable 0x14316a4d8): its equip method
    /// 0x140ea4bd0 (record id, slot, option) looks the id up in the records list (local player +0x40e0, the 0x227 list 0)
    /// and sends at once, or after a confirmation for an effect that resets data; 0x140ea7420 sends record 0 (the slot
    /// emptied). The client changes nothing itself: the slot is worn once a <see cref="Worn"/> says so.
    /// </summary>
    public const ushort PickCosmeticId = 0x22c;
    public const int PickCosmeticLength = 9;

    public static (byte Slot, uint RecordId, byte Option)? ReadPickCosmetic(ReadOnlySpan<byte> m) =>
        m.Length == PickCosmeticLength && BinaryPrimitives.ReadUInt16BigEndian(m) == PickCosmeticId
            ? (m[3], BinaryPrimitives.ReadUInt32BigEndian(m[4..]), m[8]) : null;

    /// <summary>One worn cosmetic: its MicrotransactionSlot Id (1–60; the pets are 18 and 19), the owned record's id, its
    /// MtxTypes HASH32 (the MTXTypeGameSpecific row's, the same value) and the 0x22c's option byte.</summary>
    public sealed record WornCosmetic(byte Slot, uint RecordId, uint Hash, byte Option = 0);

    /// <summary>Slots the client's worn table holds (0x3d entries of 24 bytes at +0x7b38 of the object dispatcher
    /// 0x1421160a0 runs on; an entry from slot 0x3d up is skipped). MicrotransactionSlot has 60 rows, Ids 1 to 60.</summary>
    public const int WornSlotCount = 0x3d;

    /// <summary>The flags byte's default: the client's own (0x142114fb2 sets +0x8120 to 1, +0x8121 and +0x8122 to 0).</summary>
    public const byte WornDefaultFlags = 1;

    /// <summary>
    /// S→C 0x226 (class vtable 0x1435211b8, 0x80 bytes, read 0x142171f50; dispatcher 0x1421160a0, which also takes
    /// 0x232/0x233/0x235, case 0x14211806c): PoE1's 0x1f3 with the route byte. u8 route; u8 n + n owned records (the
    /// 0x227 record, 0x141f40c20), which the handler upserts by id into the local player's records list (+0x40e0,
    /// 0x142107210: an id already there is updated, a new one appended, the list's add events fired); u8 n + n worn
    /// entries (u8 slot, then 0x1426a11f0: u32 BE record id, u32 BE hash, raw u64, u8 option); u8 n skill slots (u32
    /// raw key + a target, 0x1426a2030; sent 0); u8 n of a 32-byte list (+0x60, sent 0); u8 flags (bits 0–2 →
    /// +0x8120..+0x8122). The handler empties the whole worn table first and then fills a slot per entry, so every
    /// 0x226 carries all of them; each slot that changed fires its listeners (0x142128af0).
    /// </summary>
    public const ushort WornId = 0x226;

    public static byte[] Worn(IReadOnlyList<InstanceMicrotransactions.Record> records, IReadOnlyList<WornCosmetic> worn, byte flags = WornDefaultFlags)
    {
        if (records.Count > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(records), records.Count, "0x226 counts records in one byte");
        if (worn.Count > byte.MaxValue) throw new ArgumentOutOfRangeException(nameof(worn), worn.Count, "0x226 counts worn slots in one byte");
        var w = new LoginWriter().U16(WornId).U8(0).U8((byte)records.Count);
        foreach (var r in records)
            w.U8(r.Flags8).U32(r.MtxTypeHash).U32(r.Id).RawU64(r.Qword).WStr(r.Name).WStr(r.Description).U8(r.Flags9).U8(0).U8(0);
        w.U8((byte)worn.Count);
        foreach (var c in worn.OrderBy(c => c.Slot)) w.U8(c.Slot).U32(c.RecordId).U32(c.Hash).RawU64(0).U8(c.Option);
        return w.U8(0).U8(0).U8(flags).ToArray();
    }

    /// <summary>
    /// C→S 0x16 (class vtable 0x1434fc698, writer 0x141f46140; sender 0x14211e460, which runs the client's own Commands.dat
    /// words first): what the player typed in the chat box. u8 route, compact wide string (at most 0x200 characters),
    /// u8 n + n × u32 BE linked items. Seen live 2026-11-29: "/" was <c>0016 00 0001 2F 00</c>. PoE1's 0x15 with the
    /// route byte and the items' count.
    /// </summary>
    public const ushort ChatId = 0x16;

    public static int? ChatLength(ReadOnlySpan<byte> m)
    {
        var r = new LoginReader(m);
        r.U16(); r.U8(); r.WStr();
        int n = r.U8();
        for (int i = 0; i < n; i++) r.U32();
        return r.Short ? null : r.Position;
    }

    public static string? ReadChat(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(m) != ChatId) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8();
        string text = r.WStr();
        return r.Short ? null : text;
    }

    /// <summary>S→C 0x18 (read 0x142160660 → 0x1421b7970; instance dispatcher case 0x142132e78): a chat line, PoE1's
    /// 0x17 with the route byte: wstr sender, wstr text, wstr guild tag, u16 flags, u8, u8, (flags bit 3: a string),
    /// 8 bytes, u8, u8 n linked items. An empty sender prints the text alone (PoE1, live).</summary>
    public const ushort ChatLineId = 0x18;

    public static byte[] ChatLine(string text) =>
        new LoginWriter().U16(ChatLineId).U8(0).WStr("").WStr(text).WStr("").U16(0).U8(0).U8(0).RawU64(0).U8(0).U8(0).ToArray();

    /// <summary>What <c>/points</c> asks for: <see cref="Add"/> (<c>/points 1000</c>), <see cref="Set"/>
    /// (<c>/points set 1000</c>) or the balance (<c>/points</c>).</summary>
    public enum PointsAction { Show, Add, Set }

    /// <summary>The <c>/points</c> chat command, or null for any other line. The amount is decimal, digits only (spaces,
    /// commas and underscores between them are allowed: "1,000"); one too big for the balance is clamped to
    /// <see cref="MaxPoints"/>. <paramref name="error"/> says what is wrong with a malformed amount.</summary>
    public static (PointsAction Action, uint Amount, string? Error)? ParsePointsCommand(string text) =>
        ParseAmountCommand(text, "/points", "points");

    /// <summary>The <c>/gold</c> chat command (the character's gold, as <c>/points</c> parses it), or null for any other
    /// line.</summary>
    public static (PointsAction Action, uint Amount, string? Error)? ParseGoldCommand(string text) =>
        ParseAmountCommand(text, "/gold", "gold");

    private static (PointsAction Action, uint Amount, string? Error)? ParseAmountCommand(string text, string word, string unit)
    {
        string t = text.Trim();
        if (!t.StartsWith(word, StringComparison.OrdinalIgnoreCase)) return null;
        string rest = t[word.Length..];
        if (rest.Length > 0 && !char.IsWhiteSpace(rest[0])) return null;
        rest = rest.Trim();
        if (rest.Length == 0) return (PointsAction.Show, 0, null);
        var action = PointsAction.Add;
        if (rest.StartsWith("set", StringComparison.OrdinalIgnoreCase) && (rest.Length == 3 || char.IsWhiteSpace(rest[3])))
        {
            action = PointsAction.Set;
            rest = rest[3..].Trim();
        }
        else if (rest.StartsWith('+')) rest = rest[1..].Trim();
        string digits = new([.. rest.Where(c => c is not (',' or '_' or ' '))]);
        if (digits.Length == 0 || !digits.All(char.IsAsciiDigit))
            return (action, 0, $"'{rest}' is not a number of {unit} (0 to {MaxPoints})");
        // Clamp rather than refuse: a typed amount above the client's u32 is the maximum.
        ulong amount = 0;
        foreach (char c in digits)
        {
            amount = amount * 10 + (ulong)(c - '0');
            if (amount > MaxPoints) { amount = MaxPoints; break; }
        }
        return (action, (uint)amount, null);
    }

    /// <summary>The balance after a <c>/points</c> command: an add stops at <see cref="MaxPoints"/>.</summary>
    public static uint Apply(PointsAction action, uint balance, uint amount) => action switch
    {
        PointsAction.Add => (uint)Math.Min((ulong)balance + amount, MaxPoints),
        PointsAction.Set => amount,
        _ => balance,
    };
}
