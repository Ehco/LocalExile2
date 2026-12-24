using System.Buffers.Binary;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The preview of Hinekora's Lock on the wire (PORTING-POE2.md, "Hinekora's Lock"; from the client's code, Steam
/// build 27491293, not seen live). With a currency on the cursor, the client asks half a second after the cursor comes to
/// a locked item, once each time. Leaving the item sends nothing. An answer counts only for the last request's number.</summary>
public static class InstanceForesightPoe2
{
    /// <summary>C→S (sent by 0x1404c57b0), 1.0 wire 0x2ef: u8 route, u16 BE number, then
    /// <see cref="InstanceItemsPoe2.UseOn"/>'s four u32 BE.</summary>
    public const ushort RequestId = 0x2ce;
    public const int RequestLength = 21;

    /// <summary>1.0 wire 0x2f0: a currency that takes a second item first. The number, then six u32 BE: the currency, the
    /// second item and the target, an inventory and an item id each. The use itself is not handled here.</summary>
    public const ushort TwoItemRequestId = 0x2cf;
    public const int TwoItemRequestLength = 29;

    /// <summary>1.0 wire 0x2f1: a currency without an item id. The number, u32 BE its type's HASH32, u32 BE inventory, u16
    /// BE, u16 BE, u32 BE the target's inventory, u32 BE its item id, u8. The use itself is not handled here.</summary>
    public const ushort TypeRequestId = 0x2d0;
    public const int TypeRequestLength = 26;

    /// <summary>S→C, 1.0 wire 0x2f2.</summary>
    public const ushort ResultId = 0x2d1;

    /// <summary>The code the client gives itself when it cannot ask: ItemErrorGenericFailure (a ClientStrings row and one).
    /// Any code but 0 shows the failed picture; the client does not show the code's text.</summary>
    public const uint Failed = 0x579;

    /// <summary>One request: its number, and the use it asks about (null for the two forms not handled).</summary>
    public sealed record Request(ushort Number, InstanceItemsPoe2.UseOn? Use);

    public static Request? Read(ReadOnlySpan<byte> m)
    {
        if (m.Length < 5 || m[0] != RequestId >> 8) return null;
        ushort number = BinaryPrimitives.ReadUInt16BigEndian(m[3..]);
        return (m[1], m.Length) switch
        {
            (RequestId & 0xff, RequestLength) => new(number, new(U32(m[5..]), U32(m[9..]), U32(m[13..]), U32(m[17..]))),
            (TwoItemRequestId & 0xff, TwoItemRequestLength) or (TypeRequestId & 0xff, TypeRequestLength) => new(number, null),
            _ => null,
        };
    }

    /// <summary>S→C 0x2d1 (read 0x1421710e0): u8 route, u16 BE the request's number, u32 LE code (0: foreseen), u64 LE how
    /// many items, and the items (the client shows the first). No item stands for one that is destroyed.</summary>
    public static byte[] Result(ushort number, Item? item)
    {
        var w = Head(number, 0, item is null ? 0u : 1u);
        if (item is not null) w.Bytes(item.Wire());
        return w.ToArray();
    }

    public static byte[] Failure(ushort number) => Head(number, Failed, 0).ToArray();

    static BlobWriter Head(ushort number, uint code, uint items) =>
        new BlobWriter().U8(ResultId >> 8).U8(ResultId & 0xff).U8(0).U8((byte)(number >> 8)).U8((byte)number).U32(code).U32(items).U32(0);

    static uint U32(ReadOnlySpan<byte> m) => BinaryPrimitives.ReadUInt32BigEndian(m);
}
