using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Mystery boxes on build 26744644 (PORTING-POE2.md, wave 58; static, not yet seen live). An unopened box is an owned
/// microtransaction record with the box's MtxTypes HASH32 (one record per box; the cosmetics panel stacks the records of
/// one hash in one tile, the MysteryBoxWindow counts them). Opening sends the record's id (0x23a); the server answers
/// with the prize (0x242, which the window animates), the prize's record (0x238) and the box's removal (0x239). All go
/// to the local player (u8 route 0 after the id).
/// </summary>
public static class InstanceMysteryBoxesPoe2
{
    /// <summary>The record ids the server gives unopened boxes start here, above every MtxTypes row + 1 that the other
    /// owned records use (a record id is the server's own key, unique per record).</summary>
    public const uint FirstBoxRecordId = 0x40000000;

    public static bool IsBoxRecord(uint recordId) => recordId >= FirstBoxRecordId;

    /// <summary>
    /// C→S 0x23a (7 bytes; the generic "u8, u32" class, vtable 0x1430b5960, writer 0x14086ffd0): u8 route, u32 BE the
    /// owned record id of the box to open. Sent by the MysteryBoxWindow's open (0x140da4810: the id of the last record in
    /// its tile's list, the tile's +0x4e0 vector of 0x18-byte record heads) and by the cosmetics panel's tile click
    /// (0x140920a10, the first record's id, for items that open no window; 0x14093dd30 a lambda doing the same).
    /// </summary>
    public const ushort OpenId = 0x23a;
    public const int OpenLength = 7;

    public static uint? ReadOpen(ReadOnlySpan<byte> m) =>
        m.Length == OpenLength && BinaryPrimitives.ReadUInt16BigEndian(m) == OpenId ? BinaryPrimitives.ReadUInt32BigEndian(m[3..]) : null;

    /// <summary>
    /// S→C 0x242 (class vtable 0x143520a60, read 0x1408a5f10; local player dispatcher 0x1420fd9b0 case 0x142101133 → the
    /// player's +0x2bb0 listeners with (u32, u64)): u8 route, u32 BE the prize's MtxTypeGameSpecific HASH32 (= its MtxTypes
    /// HASH32), 8 raw bytes. The MysteryBoxWindow listens there (registered by 0x140da37b0, handler 0x140da4290): it looks
    /// the hash up in MTXTypeGameSpecific.dat (0x1423f5da0; a hash that is not there is ignored), keeps the row (+0x3f8)
    /// and the u64 (+0x438, carried into the prize's tooltip item by 0x140da4b10; 0 adds nothing), builds the prize's
    /// tile and plays the reveal. It does nothing unless the window is showing a box (+0x3c0).
    /// </summary>
    public const ushort RevealId = 0x242;

    public static byte[] Reveal(uint prizeHash, ulong extra = 0) =>
        new LoginWriter().U16(RevealId).U8(0).U32(prizeHash).RawU64(extra).ToArray();

    /// <summary>
    /// S→C 0x238 (class vtable 0x14351d028, read 0x1420fb240, size 0x1c0; dispatcher case 0x14210080c): u8 route, u8 and
    /// u8 naming the list (0,0 the records, local player +0x40e0; 1,0 the store's owned list, +0x40f8; 1,1 the guild's,
    /// +0x4110), one record as in 0x227 (0x141f40c20), u8 flag. Upserts the record by its id (0x142102360, 0x198-byte
    /// records); a new hash fires +0x2e30 with the flag, then +0x2cb0 (the list changed). Unlike 0x227 it does not
    /// touch the owned bitset (+0x4020) whose replacement crashed the client live.
    /// </summary>
    public const ushort RecordAddedId = 0x238;

    public static byte[] RecordAdded(InstanceMicrotransactions.Record r, byte list = InstanceMicrotransactions.Records, bool flag = false)
    {
        var (first, second) = ListBytes(list);
        return new LoginWriter().U16(RecordAddedId).U8(0).U8(first).U8(second)
            .U8(r.Flags8).U32(r.MtxTypeHash).U32(r.Id).RawU64(r.Qword).WStr(r.Name).WStr(r.Description).U8(r.Flags9).U8(0).U8(0)
            .Bool(flag).ToArray();
    }

    /// <summary>
    /// S→C 0x239 (class vtable 0x1434fbb30, read 0x141f4f410; dispatcher case 0x142101041): u8 route, u8 and u8 naming the
    /// list (as 0x238), u32 BE the record id. Removes the record (0x14210ab60) and fires +0x2d30 with (id, first byte).
    /// </summary>
    public const ushort RecordRemovedId = 0x239;

    public static byte[] RecordRemoved(uint id, byte list = InstanceMicrotransactions.Records)
    {
        var (first, second) = ListBytes(list);
        return new LoginWriter().U16(RecordRemovedId).U8(0).U8(first).U8(second).U32(id).ToArray();
    }

    // The two list bytes of 0x238 / 0x239 for a 0x227 list byte: records (0) → 0,0; store owned (1) → 1,0; guild (3) → 1,1.
    static (byte First, byte Second) ListBytes(byte list) => list switch
    {
        InstanceMicrotransactions.Records => (0, 0),
        InstanceMicrotransactions.StoreOwned => (1, 0),
        _ => (1, 1),
    };
}
