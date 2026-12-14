using System.Buffers.Binary;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The camp's crafting stations on build 26744644 (PORTING-POE2.md, wave 106; static, not seen live).
/// <para><b>Salvage Bench.</b> S→C <c>0x98</c> kind <see cref="SalvageBenchUi"/> (the dispatcher 0x142120660, case
/// 0x142121b61) tells the listeners at local player +0x3b50 {first u32, first u32 ≠ 0}. The Salvage Bench window (game
/// UI +0x960, built by 0x141006540 → 0x140ddfdf0, local player hooked by 0x140de0da0) listens there (0x140de1240: shown),
/// plays "FourSalvageBench" and puts the cursor in mode 0xd (0x140de12a0 → 0x1417685b0). A click on an item in an item
/// grid in that mode (0x14043cc80, at 0x14043f747) runs the client's check 0x141f36ca0 (main inventory or the expanded
/// one; an ItemClasses row that can be salvaged; quality or a socket) and sends C→S <see cref="SalvageId"/>, plays
/// "FourSalvage" and waits (grid +0x348 = 4). Closing the window sends C→S <see cref="CloseUiId"/> (wire 0x371) with the kind 0x47
/// (0x140de114b).</para>
/// <para><b>Reforging Bench</b> (ThreeToOne, game UI +0x7a0, built by 0x1410029f0 → 0x140510600). S→C <c>0x98</c> kind
/// <see cref="ReforgingBenchUi"/> (case 0x1421217c3, listeners at +0x4fd0; the game UI's 0x140ffde10 → 0x140ffde60
/// shows the panel and hands {first u32, second u32 ≠ 0} to its grid 0x140510050). Its inventories are Inventories rows
/// 91 ThreeToOneInput and 89 ThreeToOneOutput. Ctrl + click (0x140476f80, game UI slot +0x7a0 "open") sends C→S
/// <see cref="ThreeToOneMoveId"/>: u8 route, u8 from-output, u8 from-main, u32 BE item (class 0x1434fbb30). The confirm
/// button's message is not found, so the server does not reforge.</para>
/// </summary>
public static class InstanceBenchesPoe2
{
    /// <summary>The <see cref="InstanceWaypointsPoe2.OpenUi"/> kind of the Salvage Bench window (the bench's object first).</summary>
    public const byte SalvageBenchUi = 0x47;

    /// <summary>The <see cref="InstanceWaypointsPoe2.OpenUi"/> kind of the Reforging Bench (ThreeToOne) panel.</summary>
    public const byte ReforgingBenchUi = 0x3e;

    /// <summary>C→S 0x7a (11 bytes, class 0x1434fb8a0, writer 0x141f473a0): u8 route, u32 BE inventory (the grid's
    /// +0x6f0), u32 BE item. Salvage that item. Framed by <see cref="InstanceSessionPoe2.Split"/>.</summary>
    public const ushort SalvageId = 0x7a;
    public const int SalvageLength = 11;

    /// <summary>C→S code 0x36e, wire 0x371 on build 26744644 (4 bytes, class 0x14339fd58): u8 route, u8 the
    /// <see cref="InstanceWaypointsPoe2.OpenUi"/> kind of the window closed. The client sends 0x371; the ids from 0x2f1 up
    /// are 3 higher on the wire (<see cref="Poe2WireIds.Client055f"/>) and the split hands the session the code id, as for
    /// the passive tree's wire 0x364 / 0x365 (code 0x361 / 0x362, wave 93). Framed by <see cref="InstanceSessionPoe2.Split"/>.</summary>
    public const ushort CloseUiId = 0x36e;
    public const int CloseUiLength = 4;

    /// <summary>C→S 0x10a (8 bytes): a Ctrl + click with the Reforging Bench open.</summary>
    public const ushort ThreeToOneMoveId = 0x10a;

    /// <summary>The Inventories rows of the Reforging Bench.</summary>
    public const int ThreeToOneInputRow = 91, ThreeToOneOutputRow = 89;

    public readonly record struct Salvage(uint InventoryId, uint ItemId);

    /// <summary>Reads C→S <see cref="SalvageId"/>, or null.</summary>
    public static Salvage? ReadSalvage(ReadOnlySpan<byte> m) =>
        m.Length >= SalvageLength && BinaryPrimitives.ReadUInt16BigEndian(m) == SalvageId
            ? new Salvage(BinaryPrimitives.ReadUInt32BigEndian(m[3..]), BinaryPrimitives.ReadUInt32BigEndian(m[7..]))
            : null;

    /// <summary>Reads C→S <see cref="CloseUiId"/>: the kind closed, or null.</summary>
    public static byte? ReadCloseUi(ReadOnlySpan<byte> m) =>
        m.Length >= CloseUiLength && BinaryPrimitives.ReadUInt16BigEndian(m) == CloseUiId ? m[3] : null;

    /// <summary>S→C 0x98: opens the Salvage Bench window for the bench object.</summary>
    public static byte[] OpenSalvageBench(uint benchObject) => InstanceWaypointsPoe2.OpenUi(SalvageBenchUi, benchObject);
}
