using System.Buffers.Binary;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// PoE2's inventory moves (PORTING-POE2.md, wave 31, written without a live test): a click on an item picks it up to
/// the cursor (C→S 0x39), a click with an item held places it (C→S 0x38), PoE1's 0x28 / 0x2a with the route byte. The
/// server answers with inventory changes (0xde) to the inventory and to the cursor inventory.
/// </summary>
public static class InstanceItemsPoe2
{
    public const ushort PickUpId = 0x39, PlaceId = 0x38;
    public const int PickUpLength = 18, PlaceLength = 19;

    /// <summary>The cursor inventory (Inventories row 12 "Cursor1"), where the held item is.</summary>
    public static uint CursorInventoryId => InstanceInventoriesPoe2.InventoryId(InstanceInventoriesPoe2.CursorRow);

    /// <summary>C→S 0x39 (18 bytes; built by 0x142113b90 from the panel's click record, vtable 0x1434e5c68's
    /// neighbour, writer 0x141f36d30 "2 1 4 4 4 1 1 1"): u8 route, u32 BE inventory id (the panel's +0x6f0), u32 BE
    /// item id, u32 BE (the record's third word), u8 0xff, u8, u8. PoE1's 0x28 (inventory, item, three bytes).</summary>
    public sealed record PickUp(uint InventoryId, uint ItemId, uint Extra, byte A, byte B)
    {
        /// <summary>How many of the stack to take (C→S 0x99's count), or null for the whole item.</summary>
        public uint? Count { get; init; }
    }

    public static PickUp? ReadPickUp(ReadOnlySpan<byte> m) =>
        m.Length == PickUpLength && m[0] == 0 && m[1] == PickUpId
            ? new(U32(m[3..]), U32(m[7..]), U32(m[11..]), m[16], m[17]) : null;

    /// <summary>C→S 0x38 (19 bytes; built by 0x142113c90, writer 0x141f36fc0 "2 1 4 4 4 1 1 1 1"): u8 route, u32 BE
    /// inventory id, u32 BE x, u32 BE y, u8 (PoE1's +0x1d: 1 with Shift, one of the held stack), u8 0xff, u8, u8.
    /// PoE1's 0x2a. The client sends it for any click while it holds an item, an occupied cell included (a swap).</summary>
    public sealed record Place(uint InventoryId, uint X, uint Y, bool One);

    public static Place? ReadPlace(ReadOnlySpan<byte> m) =>
        m.Length == PlaceLength && m[0] == 0 && m[1] == PlaceId
            ? new(U32(m[3..]), U32(m[7..]), U32(m[11..]), m[15] != 0) : null;

    /// <summary>The grid's own moves on build 26744644 (static, 2026-11-29; 0x39 / 0x38 above are the socket panel's:
    /// 0x14047e8c0 plays Socket/Remove_Item.ogg). A left click on an item sends 0x2a (0x140476080 → 0x14211e9d0), on a
    /// stackable item 0x99 (0x142122030, with the count), and a click with an item held 0x2c (0x14211eac0): PoE1's 0x28 /
    /// 0x2a with the route byte, as 0x39 / 0x38 were taken to be.</summary>
    public const ushort GridPickUpId = 0x2a, GridStackPickUpId = 0x99, GridPlaceId = 0x2c;
    public const int GridPickUpLength = 14, GridStackPickUpLength = 18, GridPlaceLength = 18;

    /// <summary>C→S 0x2a: u8 route, u32 BE inventory id, u32 BE item id, u8, u16. The writer 0x141f57ee0 packs other bits
    /// into the inventory's bits 21–29 (live: 0x27800001 for the main inventory), hence the mask.</summary>
    public static PickUp? ReadGridPickUp(ReadOnlySpan<byte> m)
    {
        if (m.Length == GridPickUpLength && m[0] == 0 && m[1] == GridPickUpId)
            return new(U32(m[3..]) & 0x1FFFFF, U32(m[7..]), 0, 0xff, 0);
        // C→S 0x99 (builder 0x142122030: edx inventory, r8d item, r9d count): u8 route, u32 BE inventory id, u32 BE item id,
        // u32 BE count, u8, u16. The grid's left click (0x140456dd0) sends it for an item with a Stack component, the count
        // min(its stack +0x18, its type's Stack maximum +0x10 → +0x28): a plain click on a stack bigger than one inventory
        // stack (a currency tab's slot) takes one stack and leaves the rest. The split window sends the count chosen.
        if (m.Length == GridStackPickUpLength && m[0] == 0 && m[1] == GridStackPickUpId)
            return new(U32(m[3..]) & 0x1FFFFF, U32(m[7..]), 0, 0xff, 0) { Count = U32(m[11..]) };
        return null;
    }

    /// <summary>C→S 0x2c: u8 route, u32 BE inventory id, u32 BE x, u32 BE y, u8 flags (which bit is Shift is not known
    /// yet: one of the stack is not offered), u16.</summary>
    public static Place? ReadGridPlace(ReadOnlySpan<byte> m) =>
        m.Length == GridPlaceLength && m[0] == 0 && m[1] == GridPlaceId
            ? new(U32(m[3..]) & 0x1FFFFF, U32(m[7..]), U32(m[11..]), false) : null;

    public const ushort SubStashPlaceId = 0x2d;
    public const int SubStashPlaceLength = 22;

    /// <summary>
    /// C→S 0x2d: the held item put on a special stash tab's sub-stash, named by its key. The writer's field sizes are
    /// `2 1 1 2 8 4 4` (docs/poe2-client-messages.md): u8 route, u8 stash kind, u16 BE tab, u64 raw key, u32 BE x and u32
    /// BE y. Order, sizes and byte order read in 1.0.1 (wire 0x32, builder 0x142508a70, writer 0x142169000); that the last
    /// two are the cell is taken from PoE1's 0x2b. Not seen live.
    /// </summary>
    public static (byte Kind, ushort Tab, ulong Key, uint X, uint Y)? ReadSubStashPlace(ReadOnlySpan<byte> m) =>
        m.Length == SubStashPlaceLength && m[0] == 0 && m[1] == SubStashPlaceId
            ? (m[3], System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(m[4..]),
                System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(m[6..]), U32(m[14..]), U32(m[18..])) : null;

    public const ushort UseOnId = 0x8f;
    public const int UseOnLength = 19;

    /// <summary>C→S 0x8f (19 bytes; live 2026-11-29 on build 26744644): an item used on another one, PoE1's 0x71 with the
    /// route byte. Right-click an Orb of Transmutation in the main inventory, then left-click the equipped wand, sent
    /// <c>008F 00 00000001 00000003 00000003 00000001</c>: u8 route, u32 BE the used item's inventory id (1 the main
    /// inventory) and item id (3), u32 BE the target's inventory id (3 Weapon1) and item id (1). The client keeps the orb
    /// until the server's inventory changes say otherwise.</summary>
    public sealed record UseOn(uint InventoryId, uint ItemId, uint TargetInventoryId, uint TargetId);

    public static UseOn? ReadUseOn(ReadOnlySpan<byte> m) =>
        m.Length == UseOnLength && m[0] == 0 && m[1] == UseOnId
            ? new(U32(m[3..]), U32(m[7..]), U32(m[11..]), U32(m[15..])) : null;

    /// <summary>C→S 0x35 (wire 0x3a; live 2026-12-24 on 1.0.1): the gamepad's inventory equips the item under its cursor,
    /// <c>003A 00 00 00000001 00000003 00000009</c>: u8 route, u8 (0), u32 BE inventory id (1 the main inventory), u32 BE
    /// item id, u32 BE the inventory it goes to (9 the gloves). The 0.5.5 writer has one more u32 (catalogued only).</summary>
    public const ushort QuickEquipId = 0x35;
    public static int QuickEquipLength => Poe2Build.Is100 ? 16 : 20;

    public sealed record QuickEquip(uint InventoryId, uint ItemId, uint TargetInventoryId);

    public static QuickEquip? ReadQuickEquip(ReadOnlySpan<byte> m) =>
        Poe2Build.Is100 && m.Length == QuickEquipLength && m[0] == 0 && m[1] == QuickEquipId
            ? new(U32(m[4..]), U32(m[8..]), U32(m[12..])) : null;

    /// <summary>C→S 0x90 (wire 0x9b; live 2026-12-24 on 1.0.1): a currency chosen by its type is used on an item with a
    /// gamepad, <c>009B 00 4E6C4D33 00000001 00000003 00 00000001 0001 0000</c>: u8 route, u32 BE the currency's type
    /// (BaseItemTypes HASH32, here the Orb of Transmutation), u32 BE the target's inventory id and item id, then u8, u32,
    /// u16, u16, whose meaning is not known.</summary>
    public const ushort UseTypeOnId = 0x90;
    public const int UseTypeOnLength = 24;

    public sealed record UseTypeOn(uint TypeHash, uint TargetInventoryId, uint TargetId);

    public static UseTypeOn? ReadUseTypeOn(ReadOnlySpan<byte> m) =>
        m.Length == UseTypeOnLength && m[0] == 0 && m[1] == UseTypeOnId ? new(U32(m[3..]), U32(m[7..]), U32(m[11..])) : null;

    static uint U32(ReadOnlySpan<byte> m) => BinaryPrimitives.ReadUInt32BigEndian(m);
}
