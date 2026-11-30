using System.Buffers.Binary;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// PoE2's flasks (PORTING-POE2.md, wave 32, written without a live test): the life and mana flasks of the flask
/// inventory, used from the flask bar (C→S 0x70), recovering life or mana over a few seconds and spending charges that
/// kills give back.
/// </summary>
public static class InstanceFlasksPoe2
{
    public const ushort UseFlaskId = 0x70;
    public const int UseFlaskLength = 11;

    /// <summary>Inventories row 11 "Flask1" (type 10, 5 × 2), the flask bar.</summary>
    public const byte FlaskRow = 11;

    public static uint FlaskInventoryId => InstanceInventoriesPoe2.InventoryId(FlaskRow);

    /// <summary>Wave 32's charges per kill, our own number. Since wave 95 a kill gives what the monster's Power and rarity
    /// give (<see cref="World.Poe2FlaskRules.FlaskChargesOnKill"/>); kept for older callers.</summary>
    public const int ChargesPerKill = 1;

    /// <summary>C→S 0x70 (11 bytes; built by 0x142110150 from the flask bar 0x14047775d with the bar's inventory id
    /// (+0x6f0) and the flask's item id, vtable 0x1434e5c68's family, writer 0x141f38ae0 "2 1 4 4"): u8 route, u32 BE
    /// inventory id, u32 BE item id. PoE1's 0x70 (6 bytes) named the slot; the builder looks the item up by id.
    /// On build 26744644 it is the inventory panel's right-click on any item (PoE1's 0x58, "use an item that needs no
    /// target"; wave 50): builder 0x14211f5f0(state, inventory id, item id), called from the panel at 0x14047a08d with the
    /// panel's +0x6f0 and the item, sends 0x70 (vtable 0x1434fb8a0, writer 0x141f473a0 "2 1 4 4") unless the inventory's
    /// +0x140 is 10 (the flask bar's InventoryIdKey), where it sends 0x8c with the slot instead.</summary>
    public sealed record UseFlask(uint InventoryId, uint ItemId);

    public static UseFlask? ReadUseFlask(ReadOnlySpan<byte> m) =>
        m.Length == UseFlaskLength && m[0] == 0 && m[1] == UseFlaskId
            ? new(BinaryPrimitives.ReadUInt32BigEndian(m[3..]), BinaryPrimitives.ReadUInt32BigEndian(m[7..])) : null;

    public const ushort UseFlaskSlotId = 0x8c;
    public const int UseFlaskSlotLength = 7;

    /// <summary>C→S 0x8c (7 bytes; live 2026-11-29 on build 26744644, key 1 sent <c>008C 00 00000000</c>, key 2
    /// <c>... 00000001</c>): u8 route, u32 BE the flask bar slot, as PoE1's 0x70 named the slot. Null for any other
    /// message.</summary>
    public static uint? ReadUseFlaskSlot(ReadOnlySpan<byte> m) =>
        m.Length == UseFlaskSlotLength && m[0] == 0 && m[1] == UseFlaskSlotId ? BinaryPrimitives.ReadUInt32BigEndian(m[3..]) : null;
}
