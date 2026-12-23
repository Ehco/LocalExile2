using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// PoE2's passive skill tree (PORTING-POE2.md, wave 28): the character's tree (S→C 0x3a, PoE1's 0x33) and the tree
/// screen's requests (C→S 0x3c allocate, 0x3e refund, 0x48 refund all; 0x46 / 0x361 and 0x47 / 0x362 framed, not mapped).
/// </summary>
public static class InstancePassivesPoe2
{
    public const ushort CharacterPassivesId = 0x3a;

    /// <summary>
    /// S→C 0x3a (reader 0x142152800, class size 0xb8; per-player dispatcher case 0x142107efd → the tree's
    /// 0x141ea1920 / 0x141e9b870): u8 route; three u16 BE: the extra skill points (quests; +0xa8 → tree +0x2c8, added
    /// to the level's), a second count (+0xaa → +0x2d8; refund points?), the weapon set points (+0xac → +0x2cc, both
    /// sets); u8 level (+0xaf → +0x2c4: the client's points from the level are (level − 1) × 1); u8 class (+0xae → +0x2b8);
    /// a flag set (u16 BE count of (u8 block, u64) entries, +0x90; sent empty); u8 flags (bit 1: no lists follow); then
    /// u16 BE n × (u16 BE node, u8) (+0x18): the allocated PassiveSkillGraphIds, sorted, the u8 the weapon set of the
    /// node (0: both; the tree's list at +0x1a8, diffed by 0x141e9b870; nodes sent in the +0x30 list stayed
    /// unallocated, live 2026-11-04); u16 BE n × raw u16 (+0x30; empty); u16 BE n × raw u16 (+0x48; empty); u16 BE n ×
    /// raw u32 (+0x60; empty: the tree's +0x208 list, not the choices); u8 n × raw u32 (+0x78): the attribute choices,
    /// node | chosen node &lt;&lt; 16, sorted by node (the dispatcher 0x142108058 passes +0x78 as the applier's sixth
    /// argument, which replaces the tree's choice list at +0x1d8; 0x141e9dca0 drops an attribute node whose choice is
    /// not there, "Removing N invalid/unconnected passive skills"). Live 2026-11-04 with 10, 20, 40 and level 5:
    /// "Skill Points: 14" (4 + 10), "Weapon Set: 40 (40)" for both sets.
    /// </summary>
    /// <param name="classRow">The class byte: the Characters row in bits 0–4 and the ascendancy's ClassNo in bits 5–7
    /// (<see cref="ClassByte"/>; the tree reads it so, 0x141eafea0 / 0x141eb5d30, wave 101).</param>
    /// <param name="ascendancyPoints">+0xaa → tree +0x2d8: the ascendancy points the client counts the ascendancy nodes
    /// against (0x141eac700, wave 101; wave 28 took it for refund points).</param>
    /// <param name="weaponSets">Each weapon set node's set byte (1 or 2; a node not in it: 0, the main tree), the +0x18
    /// list's u8 (wave 101).</param>
    public static byte[] CharacterPassives(byte level, byte classRow, IEnumerable<ushort>? nodes = null,
        IEnumerable<(ushort Node, ushort Choice)>? choices = null, ushort questPoints = 0, ushort weaponSetPoints = 0,
        ushort ascendancyPoints = 0, IReadOnlyDictionary<ushort, byte>? weaponSets = null)
    {
        var sorted = (nodes ?? []).Distinct().Order().ToList();
        var chosen = (choices ?? []).Where(c => c.Choice != 0).OrderBy(c => c.Node).ToList();
        var w = new LoginWriter().U16(CharacterPassivesId).U8(0).U16(questPoints).U16(ascendancyPoints).U16(weaponSetPoints)
            .U8(level).U8(classRow)
            .U16(0)                 // the flag set: no blocks
            .U8(0);                 // flags: the lists follow
        // +0x18: the allocated nodes, (u16 BE node, u8 0), sorted: the tree's own list at +0x1a8 holds the same
        // (u16, u8) entries and 0x141e9b870 diffs the two (the u16 lists at +0x30 and +0x48 are something else).
        w.U16(checked((ushort)sorted.Count));
        foreach (ushort n in sorted) w.U16(n).U8(weaponSets?.GetValueOrDefault(n) ?? 0);
        w.U16(0).U16(0).U16(0);     // +0x30, +0x48, +0x60: none
        // +0x78: the attribute choices (at most 255: the count is a byte).
        w.U8(checked((byte)chosen.Count));
        foreach (var (node, choice) in chosen) w.RawU32((uint)(node | choice << 16));
        return w.ToArray();
    }

    public const ushort GoldId = 0x2db;

    /// <summary>
    /// S→C 0x2db (reader 0x14086d300, class 0x20; dispatcher 0x1420ee490, case 0x1420f14b6): u8 route, u32 BE the
    /// character's gold, kept at +0x39d0 of the player's state (what the script's GetCurrentGoldAmount, 0x14190a830,
    /// returns). The tree screen compares it with the refund cost (0x1409ad790 → 0x1409e3500, GoldRespecPrices by
    /// level) and ignores the click on an allocated node when the gold is short: live 2026-11-04, no refund at 0 gold.
    /// </summary>
    /// <summary>The class byte of 0x3a: Characters row | ascendancy ClassNo &lt;&lt; 5. The tree's readers take the row from
    /// the low five bits (capped at 11) and the ClassNo from the top three (capped at 6), then look the Ascendancy row up
    /// by both (0x142611000; wave 101).</summary>
    public static byte ClassByte(byte characterRow, byte ascendancyClassNo) =>
        (byte)(Math.Min(characterRow, (byte)0x1f) | Math.Min(ascendancyClassNo, (byte)7) << 5);

    public static byte[] Gold(uint amount) => new LoginWriter().U16(GoldId).U8(0).U32(amount).ToArray();

    public const ushort AllocateId = 0x3c, RefundId = 0x3e, RefundAllId = 0x48;
    /// <summary>The other tree screens' choose and confirm (read and logged, <see cref="ReadChoose"/>). The apply loop 0x1409a5390 sends them in
    /// one of three modes: 0x3c / 0x3e, 0x46 / 0x47 (to another connection, route byte +0x3a54), or, to the instance
    /// with the route +0x181, wire 0x364 (class 0x1434fc540, as 0x46: u8 route, u16, u16; 7 bytes) and wire 0x365
    /// (class 0x1434fb5e8, as 0x47: u8 route, u16; 5 bytes). Those are code 0x361 / 0x362 (<see cref="Poe2WireIds"/>,
    /// +3 from 0x2f1 up); wave 87's 0x360 / 0x361 framed wire 0x364 as 5 bytes and left 0x365 unframed (wave 93).</summary>
    public const ushort ChooseId = 0x46, ChooseAltId = 0x361, ConfirmId = 0x47, ConfirmAltId = 0x362;
    public const int AllocateLength = 9, RefundLength = 6, RefundAllLength = 3, ChooseLength = 7, ConfirmLength = 5;

    /// <summary>C→S 0x3c: the tree screen asks for a node; for an attribute node (or a multiple choice node),
    /// <paramref name="Choice"/> is the option picked (generic_attribute_strength ...), else 0. <paramref name="Flag"/> is
    /// the weapon set the node goes on (the apply loop 0x1409a5390 writes the pending entry's +0x18 there: 0 the main
    /// tree, 1 / 2 weapon set I / II; wave 101). <paramref name="Flag2"/> is 1 when the node handle is an override (its
    /// +0x1c not −1: the id then comes from 0x1426af7c0, a table of 0x51-byte rows), else 0; 0x3e carries the same.</summary>
    public sealed record Allocate(ushort Node, byte Flag, ushort Choice, byte Flag2)
    {
        /// <summary>The weapon set byte (<see cref="Flag"/>).</summary>
        public byte WeaponSet => Flag;
    }

    /// <summary>
    /// C→S 0x3c (9 bytes; sender 0x1409ac830 at 0x1409acb14, class vtable 0x1434e5458): u8 route, u16 BE node
    /// (PassiveSkillGraphId, the node record's +0x30), u8, u16 BE the chosen attribute node or 0, u8. PoE1's 0x34. Live
    /// 2026-11-04: <c>003C 00 0F60 00 0000 00</c> (Melee Damage 3936), one message per node of a path, and
    /// <c>003C 00 3455 00 66B9 00</c> (Attribute 13397 as Strength 26297). Null for any other message.
    /// </summary>
    public static Allocate? ReadAllocate(ReadOnlySpan<byte> m) =>
        m.Length == AllocateLength && m[0] == 0 && m[1] == AllocateId
            ? new(BinaryPrimitives.ReadUInt16BigEndian(m[3..]), m[5], BinaryPrimitives.ReadUInt16BigEndian(m[6..]), m[8]) : null;

    /// <summary>C→S 0x3e (6 bytes; sender at 0x1409acd51, vtable 0x1434e64e8): u8 route, u16 BE node, u8. PoE1's 0x36.
    /// Sent on Apply for each node marked for refund (a click on an allocated node, once the gold covers it).</summary>
    public static (ushort Node, byte Flag)? ReadRefund(ReadOnlySpan<byte> m) =>
        m.Length == RefundLength && m[0] == 0 && m[1] == RefundId ? (BinaryPrimitives.ReadUInt16BigEndian(m[3..]), m[5]) : null;

    /// <summary>C→S 0x48 (3 bytes; sender 0x1409a0510, vtable 0x1434e5158): u8 route. PoE1's 0x37, refund all.</summary>
    public static bool IsRefundAll(ReadOnlySpan<byte> m) => m.Length == RefundAllLength && m[0] == 0 && m[1] == RefundAllId;

    /// <summary>
    /// The other trees' choose (wave 101, from the apply loop 0x1409a5390, which switches on the screen's mode [+0x2f0]:
    /// 0 sends 0x3c / 0x3e, 1 sends 0x46 / 0x47 to the [+0x1b0] connection, 2 sends wire 0x364 / 0x365 to the instance):
    /// u8 route, u16 BE node, u16 BE the chosen option's node or 0 (0x3c's fields without the weapon set and override
    /// bytes). Code 0x46 or 0x361 (wire 0x364); <c>Alternative</c> for the latter. The character tree is mode 0, so these
    /// come from another tree screen; the server reads and logs them. Null for any other message.
    /// </summary>
    public static (ushort Node, ushort Choice, bool Alternative)? ReadChoose(ReadOnlySpan<byte> m) =>
        m.Length == ChooseLength && BinaryPrimitives.ReadUInt16BigEndian(m) is ChooseId or ChooseAltId
            ? (BinaryPrimitives.ReadUInt16BigEndian(m[3..]), BinaryPrimitives.ReadUInt16BigEndian(m[5..]), m[0] != 0 || m[1] != ChooseId) : null;

    /// <summary>The other trees' confirm (see <see cref="ReadChoose"/>): u8 route, u16 BE node (0x3e without its override
    /// byte). Code 0x47 or 0x362 (wire 0x365). Null for any other message.</summary>
    public static (ushort Node, bool Alternative)? ReadConfirm(ReadOnlySpan<byte> m) =>
        m.Length == ConfirmLength && BinaryPrimitives.ReadUInt16BigEndian(m) is ConfirmId or ConfirmAltId
            ? (BinaryPrimitives.ReadUInt16BigEndian(m[3..]), m[0] != 0 || m[1] != ConfirmId) : null;

    public const ushort AscendancyChoiceId = 0x41;
    public const int AscendancyChoiceLength = 4;

    /// <summary>C→S 0x41 (4 bytes; sender 0x140d0bfd0, next to the "AscendancyChoiceResponse" string; class 0x14339fd58,
    /// as 0x356): u8 route, u8 the Ascendancy row picked in the AscendancySelectorWindow (0x140d068b0; the row index from
    /// the row pointer, 165-byte rows). On 1.0 (wire 0x46) the window sends it only to change an ascendancy the character
    /// has (0x140ea8200, the mode byte +0x781); see <see cref="ReadFirstAscendancyChoice"/>. Null for any other
    /// message.</summary>
    public static byte? ReadAscendancyChoice(ReadOnlySpan<byte> m) =>
        m.Length == AscendancyChoiceLength && m[0] == 0 && m[1] == AscendancyChoiceId ? m[3] : null;

    public const ushort FirstAscendancyChoiceId = 0x40;

    /// <summary>C→S 0x40 (wire 0x45 on 1.0, sender 0x1424f7f80; the class and the fields of 0x41): the row picked by a
    /// character without an ascendancy, and any row with a BaseAscendancy (the Abyssal Lich). Null for any other
    /// message.</summary>
    public static byte? ReadFirstAscendancyChoice(ReadOnlySpan<byte> m) =>
        m.Length == AscendancyChoiceLength && m[0] == 0 && m[1] == FirstAscendancyChoiceId ? m[3] : null;
}
