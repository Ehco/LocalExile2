using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// PoE2 buffs and debuffs on an object (the skill engine, K0; decoded statically on Steam build 26744644, 2026-11-29, not
/// yet seen live). PoE1's 0x1c1 / 0x1c2 (Agents/docs/protocol/11-skills.md §12) are <see cref="AddBuffId"/> /
/// <see cref="RemoveBuffId"/> here: the world factory 0x142197070 makes 0x1eb with the reader 0x141f7a960, whose reads
/// are PoE1's add-buff reader's with the flags widened to a u16 and the skill association's skill id widened to a u32
/// (PoE2's skill ids are u32). The buff shows on the object (its BuffVisuals, and on the player its icon with the time
/// left) and ends with <see cref="RemoveBuff"/>; the client does not end a timed buff by itself in PoE1, so the server
/// sends the removal when it runs out.
/// </summary>
public static class InstanceBuffsPoe2
{
    public const ushort AddBuffId = 0x1eb, RemoveBuffId = 0x1ec;

    /// <summary>Flags of <see cref="AddBuff"/> (u16 BE).</summary>
    [Flags]
    public enum BuffFlags : ushort
    {
        None = 0,
        /// <summary>bit 0: compact uint (+0x7c), u32 (+0x84), u8 (+0x80), u16 (+0x82): PoE1's aura-source block.</summary>
        AuraSource = 0x01,
        /// <summary>bit 1: u32, the f32 duration in seconds (+0x68); without it +infinity.</summary>
        Duration = 0x02,
        /// <summary>bit 2: u16 stacks (+0x70), default 1.</summary>
        Stacks = 0x04,
        /// <summary>bit 3: u16 (+0x78, PoE1's ActionTypes HASH16), u32 skill id (+0x74), u8 (+0x7a): the skill whose icon
        /// the buff belongs to.</summary>
        Skill = 0x08,
        /// <summary>bit 4: u16 BuffVisuals row in place of the definition's.</summary>
        Visual = 0x10,
        /// <summary>bit 5: u8 (+0x88), default 2 (PoE1: a display state).</summary>
        Display = 0x20,
        /// <summary>bit 6: +0x89 = 1, no field.</summary>
        Bit6 = 0x40,
        /// <summary>bit 7: u32, the f32 countdown rate (+0x6c), default 1.0; read right after bit 1's field.</summary>
        Rate = 0x80,
        /// <summary>bit 8: +0x8c = 1, no field.</summary>
        Bit8 = 0x100,
    }

    /// <summary>
    /// S→C 0x1eb: object header (u32 id, u32, u8, u16), u16 buff instance (+0x20: what <see cref="RemoveBuff"/> names),
    /// u16 BuffDefinitions row (looked up at once: +0x28), u32 source object (+0x64), u16 source skill (+0x60), u16 flags
    /// (<see cref="BuffFlags"/>), the flagged fields in the order bit 0, bit 1, bit 7, bit 2, bit 3, bit 4, bit 5; then a
    /// u16 when the definition's bool at +0xfe is set (<paramref name="extra"/>), one u32 per GrantedStats entry when the
    /// definition's bool at +0x7c (the schema's IsRecovery) is set (<paramref name="values"/>: the caller must give
    /// exactly that many: chilled's and shocked's magnitudes, a curse's effect), then a u32 count and that many u32s
    /// (sent empty). All big-endian. Durations are seconds as raw IEEE-754 bits.
    /// </summary>
    public static byte[] AddBuff(uint objectId, ushort instance, ushort row, uint sourceId = 0, ushort sourceSkill = 0,
        float? seconds = null, ushort? stacks = null, uint? skillId = null, ushort? visual = null, float? rate = null,
        IReadOnlyList<int>? values = null, ushort? extra = null)
    {
        var flags = BuffFlags.None;
        if (seconds is not null) flags |= BuffFlags.Duration;
        if (rate is not null) flags |= BuffFlags.Rate;
        if (stacks is not null) flags |= BuffFlags.Stacks;
        if (skillId is not null) flags |= BuffFlags.Skill;
        if (visual is not null) flags |= BuffFlags.Visual;
        var w = new LoginWriter().U16(AddBuffId).U32(objectId).U32(0).U8(0).U16(0)
            .U16(instance).U16(row).U32(sourceId).U16(sourceSkill).U16((ushort)flags);
        if (seconds is { } s) w.U32(BitConverter.SingleToUInt32Bits(s));
        if (rate is { } r) w.U32(BitConverter.SingleToUInt32Bits(r));
        if (stacks is { } n) w.U16(n);
        if (skillId is { } id) w.U16(0).U32(id).U8(0);
        if (visual is { } v) w.U16(v);
        if (extra is { } e) w.U16(e);
        foreach (int value in values ?? []) w.U32((uint)value);
        return w.U32(0).ToArray();
    }

    /// <summary>S→C 0x1ec (reader 0x141f7af10): object header, u16 buff instance: the buff ends. Its reader is shared
    /// with 0x1e5 (same shape); 0x1ec is taken for the removal by its place after the add, as PoE1's 0x1c2 after 0x1c1
    /// (medium confidence: the handler's case is not traced).</summary>
    public static byte[] RemoveBuff(uint objectId, ushort instance) =>
        new LoginWriter().U16(RemoveBuffId).U32(objectId).U32(0).U8(0).U16(0).U16(instance).ToArray();
}
