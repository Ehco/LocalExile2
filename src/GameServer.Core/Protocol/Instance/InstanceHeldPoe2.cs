using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// What the PoE2 client sends while the button of a skill is held, and when it is let go (wave 84; Steam build 26744644).
/// The builders sit together at 0x14211ef20–0x14211f487:
/// <list type="bullet">
/// <item>0x1a5 use (0x14211ef20, <see cref="InstanceSkillsPoe2.ReadUseSkill"/>). A press carries flags 0x0400
/// (<see cref="PressFlag"/>); while the button stays held the client sends the use again, with flags 0 and options bit 4
/// (<see cref="ContinuationOption"/>), whenever what is under the cursor changes: a monster hovered (options 0x1B, with
/// its id), the cursor off it or its target dead (0x13 or 0x10, at the ground). Live logs 2026-11-29: ~415 uses without
/// 0x0400, all with bit 4; none with 0x0400 has it. In lockstep it then waits for the server's 0x1c8 as for a press.</item>
/// <item>Re-aims of the action in progress (0x14211f1b0, every ~70 ms while the cursor moves, also after the button is let
/// go while the action still plays): 0x1aa onto an object (u8 route, u32 object id, u32 skill id; vtable 0x1434fb8a0)
/// when the cursor is on one, else 0x1a8 (u8 route, i32 x, i32 y relative to the player, u32 skill id; vtable
/// 0x1434fb880), or 0x1a9 with the absolute cell (same layout) outside lockstep for a skill the Actor allows it
/// (0x141e69620 and the action's vtable +0x140).</item>
/// <item>The input action (0x1401863a0) sends 0x1a7 (u8 route, u32 object id, u32 skill id; vtable 0x1434fb8a0) or 0x1a6
/// (u8 route, i32 x, i32 y absolute, u32 skill id; vtable 0x1434fb6c8) instead of 0x1a5 when its byte +0x211 has bit 0:
/// not seen live; taken here as a re-aim of the held skill.</item>
/// <item>0x1ac (u8 route; 0x14211f360): the mouse button let go (also right after a plain click). 0x1ad (u8 route, u32
/// skill id, u8; 0x14211f3e0): a skill's key let go (live: Move 0x20002909 only).</item>
/// </list>
/// </summary>
public static class InstanceHeldPoe2
{
    /// <summary>The 0x1a5 flags bit of a press (absent on a held continuation).</summary>
    public const ushort PressFlag = 0x0400;

    /// <summary>The 0x1a5 options bit of a use re-sent while the button stays held.</summary>
    public const byte ContinuationOption = 0x10;

    public const ushort AimAbsoluteId = 0x1a9, AimObjectId = 0x1aa, HeldAimId = 0x1a6, HeldTargetId = 0x1a7;
    public const int AimAbsoluteLength = 15, AimObjectLength = 11, HeldAimLength = 15, HeldTargetLength = 11;

    /// <summary>Whether a use is the client's own re-send of a held skill (options bit 4), not a new press.</summary>
    public static bool IsContinuation(UseSkillPoe2 use) => (use.Options & ContinuationOption) != 0;

    /// <summary>A re-aim onto an object (0x1aa, or 0x1a7): the object id and the skill id; null for any other message.</summary>
    public static (uint SkillId, uint ObjectId)? ReadAimObject(ReadOnlySpan<byte> m) =>
        m.Length == AimObjectLength && BinaryPrimitives.ReadUInt16BigEndian(m) is AimObjectId or HeldTargetId
            ? (InstanceGemsPoe2.ServerSkillId(BinaryPrimitives.ReadUInt32BigEndian(m[7..])), BinaryPrimitives.ReadUInt32BigEndian(m[3..]))
            : null;

    public const ushort ActionTargetId = 0x1cb;

    /// <summary>The action sequence of every 0x1c8 the server starts for the player (<see cref="InstanceSkillsPoe2.ActionStarted"/>'s
    /// default), which 0x1cb must name.</summary>
    public const ushort ServerSequence = 0xffff;

    /// <summary>
    /// S→C 0x1cb (world group; class vtable 0x1434fe530, reader 0x141f789d0): a new aim for the action in progress, without
    /// starting it again. The object header (u32 object id, u32, u8, u16), u16 action sequence (+0x20), i32 x, i32 y
    /// (+0x24, an absolute cell), big-endian. The Actor handler (0x142159130, case 0x142159d80) takes it when the sequence
    /// is negative (or the actor is not a predicted one), the current action may be re-aimed (0x141e69620) and its +0x122
    /// (the 0x1c8 sequence) is the same; it then calls the Actor's vtable +0x128 (0x141e69710), the function the client's
    /// own re-aim reaches outside lockstep (Player vtable +0x110, 0x141de1cd0): the action drops its target object
    /// (0x141988680 with null, unless its +0x240) and gets the cell (its vtable +0x128). PoE1's 0x1ad. It carries no
    /// object: only a new 0x1c8 names one. Neither touches the target highlight, which follows the client's input target
    /// selector (PORTING-POE2.md, "Held retarget").
    /// </summary>
    public static byte[] ActionTarget(uint objectId, int x, int y, ushort sequence = ServerSequence) =>
        new LoginWriter().U16(ActionTargetId).U32(objectId).U32(0).U8(0).U16(0).U16(sequence).U32((uint)x).U32((uint)y).ToArray();

    /// <summary>A re-aim at an absolute cell (0x1a9, or 0x1a6): the skill id and the cell; null for any other message.</summary>
    public static (uint SkillId, int X, int Y)? ReadAimAbsolute(ReadOnlySpan<byte> m) =>
        m.Length == AimAbsoluteLength && BinaryPrimitives.ReadUInt16BigEndian(m) is AimAbsoluteId or HeldAimId
            ? (InstanceGemsPoe2.ServerSkillId(BinaryPrimitives.ReadUInt32BigEndian(m[11..])), BinaryPrimitives.ReadInt32BigEndian(m[3..]), BinaryPrimitives.ReadInt32BigEndian(m[7..]))
            : null;
}
