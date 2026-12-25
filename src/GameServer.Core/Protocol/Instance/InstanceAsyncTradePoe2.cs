using System.Buffers.Binary;
using System.Globalization;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The async trade's messages (the Merchant's tabs, PORTING-POE2.md "Wave 109"), read from the PoE2 client on Steam build
/// 26744644. A Merchant's tab item is listed by its note, the price the client's price dialog (PriceItemDialog,
/// 0x140c89bf0) writes: "~b/o", the amount and an ItemNoteCode code (0x14176b9a0 joins the parts with spaces; the codes are
/// Data/Balance/ItemNoteCode.dat, loaded by 0x1408954e0). The note travels in the item's Base component (flag bit 4,
/// <see cref="Item.Note"/>). A sale is told with S→C 0x2e1.
/// </summary>
public static class InstanceAsyncTradePoe2
{
    /// <summary>
    /// C→S 0x1bb (class vtable 0x1434fc608, writer 0x141f51ef0): a price set on an item that stays where it is. u8 route,
    /// u32 BE inventory, u32 BE item id with bit 31 set when a note follows (the writer ORs +0x40 &lt;&lt; 31 into +0x1c), then the
    /// wide string note (0x141d08330, written always: empty without one). Built by the price dialog's callbacks
    /// ShowForExistingItemInStashTabInventory (lambda 0x140ca4e60: the item in a Merchant's tab) and
    /// ShowForItemOnCursorAndPlace (lambda 0x140ca4fb0: the held item, inventory the cursor, then the place message
    /// 0x14211eac0 into the tab); an unlist sends no note.
    /// </summary>
    public const ushort SetPriceId = 0x1bb;

    /// <summary>
    /// C→S 0x1bc (vtable 0x1434fc928, writer 0x141f521e0, built by 0x140c8eb00 from the dialog callback of
    /// ShowForItemInInventoryThenMoveToStash, lambda 0x140ca4df0): a price set on an inventory item that then moves into a
    /// Merchant's tab. u8 route, u8 (the source inventory's +0x144 is 0x61), u32 BE item id, wide string note, u32 BE the
    /// tab's inventory, u8 x, u8 y (the cell the item goes to).
    /// </summary>
    public const ushort PriceAndMoveId = 0x1bc;

    /// <summary>
    /// S→C 0x2e1 (factory case 0x142181721, class 0x38 bytes, vtable 0x143521a28, reader 0x14217c3f0; the stash manager's
    /// dispatcher 0x1420fd9b0 case 0x142101198): sold items. u8 route, compact uint n, n records (0x142187a40), u8 new.
    /// A record (0x20 bytes): u64 read raw (+0, not used by the notification; its meaning is not decoded), u32 BE the price
    /// currency's BaseItemTypes HASH32 (+0x10), u32 BE the amount (+0x14), u8 in this league (+0x18: the
    /// "...InAnotherLeague..." texts when 0), the sold item (u16 BE length + item data, 0x1421fd340).
    /// New = 1: the listeners at stash manager +0x9b0 run (the game UI's 0x140fefeb0: the sound FourCurrencyExchangeCompleteOrder
    /// and, per record, ClientStrings2 AsyncTradeSoldItemNotification "Your {} has sold for {}." through 0x140c86630), and
    /// when the history is loaded (+0x3eb1) the records are appended to it (0x14210b010, listeners +0x930). New = 0: the
    /// records are the whole Sales History (+0x3eb8, 0x142108c80), marked loaded.
    /// </summary>
    public const ushort SoldItemsId = 0x2e1;

    /// <summary>C→S 0x2e0 (1.0 wire 0x301): u8 route only. Seen live once (client 1.0.0c, 2026-12-25), while the Merchant
    /// panel's Earnings tab and then its Sales History were clicked. What makes the client send it is not decoded; it is answered with the history
    /// (<see cref="SoldItemsId"/>, not new), which replaces the client's list with the same one.</summary>
    public const ushort HistoryRequestId = 0x2e0;

    /// <summary>
    /// S→C 0x2e2, not sent by the server (1.0 wire 0x303; build 27491293: reader 0x14216c480, stash manager case 0x1424d4bcc): the Earnings
    /// balances. u8 route, compact uint n, n × (u32 BE currency HASH32, u32 BE amount). It replaces the whole list
    /// (stash manager +0x4118), from which the client lays out the Earnings tab's items and pages by itself: the tab
    /// is no server inventory.
    /// </summary>
    public const ushort EarningsId = 0x2e2;

    /// <summary>
    /// C→S 0x2e4 (1.0 wire 0x305; build 27491293: writer 0x142164c90, built by 0x140e506f0): a currency taken out of the
    /// Earnings tab. u8 route, u32 BE currency HASH32, u32 BE amount, u8, u8 (a u16's low and high byte, probably the
    /// target cell). Read from the writer only, not captured live. The server keeps no balance there and moves nothing.
    /// </summary>
    public const ushort WithdrawEarningsId = 0x2e4;

    /// <summary>0x2e4's length.</summary>
    public const int WithdrawEarningsLength = 13;

    /// <summary>The note's prefixes the client writes and reads (strings 0x1430ab270 "~b/o", 0x1430ab260 "~price").</summary>
    public const string BuyoutPrefix = "~b/o", PricePrefix = "~price";

    /// <summary>The Sales History keeps the last 100 sales (ClientStrings2 AsyncTradeStashPanelHelpPopup: "You can view the
    /// last 100 sales").</summary>
    public const int HistoryLength = 100;

    /// <summary>
    /// Data/Balance/ItemNoteCode.dat (build 26744644, 24 rows): each note code and the currency it names (CurrencyItem →
    /// CurrencyItems → BaseItemType), in row order, which is the order the price dialog lists them.
    /// </summary>
    public static readonly IReadOnlyList<(string Code, string TypeId)> NoteCodes =
    [
        ("exalted", "Metadata/Items/Currency/CurrencyAddModToRare"),
        ("greater-exalted-orb", "Metadata/Items/Currency/CurrencyAddModToRare2"),
        ("perfect-exalted-orb", "Metadata/Items/Currency/CurrencyAddModToRare3"),
        ("divine", "Metadata/Items/Currency/CurrencyModValues"),
        ("chaos", "Metadata/Items/Currency/CurrencyRerollRare"),
        ("greater-chaos-orb", "Metadata/Items/Currency/CurrencyRerollRare2"),
        ("perfect-chaos-orb", "Metadata/Items/Currency/CurrencyRerollRare3"),
        ("alch", "Metadata/Items/Currency/CurrencyUpgradeToRare"),
        ("annul", "Metadata/Items/Currency/CurrencyRemoveMod"),
        ("regal", "Metadata/Items/Currency/CurrencyUpgradeMagicToRare"),
        ("greater-regal-orb", "Metadata/Items/Currency/CurrencyUpgradeMagicToRare2"),
        ("perfect-regal-orb", "Metadata/Items/Currency/CurrencyUpgradeMagicToRare3"),
        ("transmute", "Metadata/Items/Currency/CurrencyUpgradeToMagic"),
        ("greater-orb-of-transmutation", "Metadata/Items/Currency/CurrencyUpgradeToMagic2"),
        ("perfect-orb-of-transmutation", "Metadata/Items/Currency/CurrencyUpgradeToMagic3"),
        ("aug", "Metadata/Items/Currency/CurrencyAddModToMagic"),
        ("greater-orb-of-augmentation", "Metadata/Items/Currency/CurrencyAddModToMagic2"),
        ("perfect-orb-of-augmentation", "Metadata/Items/Currency/CurrencyAddModToMagic3"),
        ("chance", "Metadata/Items/Currency/CurrencyUpgradeRandomly"),
        ("vaal", "Metadata/Items/Currency/CurrencyCorrupt"),
        ("artificers", "Metadata/Items/Currency/CurrencyAddEquipmentSocket"),
        ("fracturing-orb", "Metadata/Items/Currency/CurrencyFractureRare"),
        ("mirror", "Metadata/Items/Currency/CurrencyDuplicate"),
        ("wisdom", "Metadata/Items/Currency/CurrencyIdentification"),
    ];

    /// <summary>A listing's price: the amount of the currency (BaseItemTypes Id).</summary>
    public sealed record Price(int Amount, string TypeId);

    /// <summary>The note the price dialog writes for a price: "~b/o {amount} {code}".</summary>
    public static string Note(int amount, string code) => $"{BuyoutPrefix} {amount} {code}";

    /// <summary>
    /// The price a note names: "~b/o" or "~price", a whole positive amount and a known ItemNoteCode code, separated by
    /// spaces. Null for anything else (no note, another note, a fraction: the server does not sell those).
    /// </summary>
    public static Price? ParseNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        var parts = note.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || parts[0] is not (BuyoutPrefix or PricePrefix)) return null;
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int amount) || amount <= 0) return null;
        foreach (var (code, typeId) in NoteCodes)
            if (code == parts[2]) return new(amount, typeId);
        return null;
    }

    /// <summary>A read 0x1bb: the inventory, the item, and the note (null: none, an unlist).</summary>
    public sealed record SetPrice(uint InventoryId, uint ItemId, string? Note);

    /// <summary>A read 0x1bc: the item, the note, the Merchant's tab and the cell, and the client's source flag.</summary>
    public sealed record PriceAndMove(byte SourceFlag, uint ItemId, string Note, uint TabInventoryId, byte X, byte Y);

    /// <summary>0x1bb's length (it ends with a wide string, measured by reading it), or null when cut off or invalid.</summary>
    public static int? SetPriceLength(ReadOnlySpan<byte> m)
    {
        try
        {
            var r = new LoginReader(m);
            r.U16(); r.U8(); r.U32(); r.U32(); r.WStr();
            return r.Short ? null : r.Position;
        }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>0x1bc's length, or null when cut off or invalid.</summary>
    public static int? PriceAndMoveLength(ReadOnlySpan<byte> m)
    {
        try
        {
            var r = new LoginReader(m);
            r.U16(); r.U8(); r.U8(); r.U32(); r.WStr(); r.U32(); r.U8(); r.U8();
            return r.Short ? null : r.Position;
        }
        catch (InvalidDataException) { return null; }
    }

    public static SetPrice? ReadSetPrice(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(m) != SetPriceId || SetPriceLength(m) != m.Length) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8();
        uint inventory = r.U32(), item = r.U32();
        string note = r.WStr();
        return new(inventory, item & 0x7fffffff, (item & 0x80000000) != 0 && note.Length > 0 ? note : null);
    }

    public static PriceAndMove? ReadPriceAndMove(ReadOnlySpan<byte> m)
    {
        if (m.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(m) != PriceAndMoveId || PriceAndMoveLength(m) != m.Length) return null;
        var r = new LoginReader(m);
        r.U16(); r.U8();
        byte flag = r.U8();
        uint item = r.U32();
        string note = r.WStr();
        uint tab = r.U32();
        byte x = r.U8(), y = r.U8();
        return new(flag, item, note, tab, x, y);
    }

    /// <summary>Whether <paramref name="m"/> is a C→S 0x2e0.</summary>
    public static bool IsHistoryRequest(ReadOnlySpan<byte> m) =>
        m.Length == 3 && BinaryPrimitives.ReadUInt16BigEndian(m) == HistoryRequestId;

    /// <summary>One sold item as 0x2e1 tells it: when (sent as the record's raw u64), the price's currency HASH32 and amount,
    /// and the item as it was listed.</summary>
    public sealed record Sale(ulong When, uint CurrencyHash, uint Amount, Item Item);

    /// <summary>S→C 0x2e1: <paramref name="sales"/> (in this league), as new sales (<paramref name="isNew"/>) or the whole
    /// Sales History.</summary>
    public static byte[] SoldItems(IReadOnlyList<Sale> sales, bool isNew)
    {
        var w = new LoginWriter().U16(SoldItemsId).U8(0);
        InstanceProtocol.CompactUInt(w, (uint)sales.Count);
        foreach (var s in sales)
            w.RawU64(s.When).U32(s.CurrencyHash).U32(s.Amount).U8(1).Bytes(s.Item.Wire());
        return w.U8((byte)(isNew ? 1 : 0)).ToArray();
    }
}
