using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>What the PoE2 player wears, again after an equipment change (PORTING-POE2.md, wave 40; decoded statically
/// on Steam build 26744644, not seen live).</summary>
public static class InstanceEquipmentPoe2
{
    /// <summary>The Inventories component's index in the player's component order (Positioned 0, Stats 1, Pathfinding 2,
    /// Buffs 3, Life 4, Animated 5, Player 6, Inventories 7, Actor 8; <see cref="InstanceGemsPoe2.ActorComponent"/>).</summary>
    // The player's components in order, from the creation trace (PlayerObjectPoe2): Positioned 0, Stats 1, Pathfinding 2,
    // Buffs 3, Life 4, Animated 5, Player 6, PlayerClass 7 (no data), Inventories 8, Actor 9. Taken as 7 (PlayerClass
    // left out), the look went to PlayerClass and the Actor's skill changes to Inventories: traced live 2026-11-29, a
    // weapon change's skill update read as look records ("slots" 18, 13, 180), both hands cleared, Buffer Underflows.
    public const byte InventoriesComponent = 8;

    /// <summary>
    /// S→C 0x2f9 to the Inventories component. On this build the component's vtable is 0x1434def40 (made by
    /// 0x141d8ffb0; name "Inventories" from slot +0x70, 0x141d8fd70), and its +0xb0 slot, the update the world handler
    /// calls for 0x2f9 (0x1421458a4), is 0x141d90280; the create slot +0x98 jumps to it, so an update is the creation
    /// blob's bytes (<see cref="PlayerObjectPoe2"/>): u8 n × (u8 visual slot, the character screen's record
    /// 0x1426d6940 = <see cref="CharacterPreviewPoe2.Record"/>), then u8 m × u32 skill id (raw, little-endian). Each
    /// record replaces that visual slot only (0x141d92070, then the model's vtable +0xe8), so an empty record (type 0)
    /// takes an item off; slots left out keep what they showed. Each listed skill found in the Actor's list has its
    /// weapon check run again with the Actor's current hand records (+0x2c8 + 0x28 × the skill's +0xdc record, or the
    /// defaults +0x924 / +0x928 for set 0) through 0x141e93f80, which sets the skill's +0x18c / +0x191 / +0x192: what
    /// greys a skill the new hands cannot use, or lights one they can.
    /// </summary>
    public static byte[] Worn(uint playerId, IReadOnlyList<VisibleItem> worn, IReadOnlyList<uint> recheckSkills)
    {
        var w = new BlobWriter().U8(checked((byte)worn.Count));
        foreach (var item in worn)
        {
            w.U8(item.Slot);
            // The update's reader (0x141d90280) reads every record at its full fixed size (type u8, skin u16 u32 u8,
            // effect u16 u32 u8, stance u8, visual u16, u8 u8 u8), and an empty one is the type byte alone, as in the
            // preview (traced live 2026-11-29: padded to 21 bytes, the client read the padding as empty main-hand records,
            // so taking the shield off hid the wand).
            if (item is not { VisualIdentity: not 0, Type: not 0 }) w.U8(0);
            else CharacterPreviewPoe2.Record(w, item);
        }
        w.U8(checked((byte)recheckSkills.Count));
        foreach (uint id in recheckSkills) w.U32(InstanceGemsPoe2.ClientSkillId(id));
        return InstanceProgressionPoe2.ComponentUpdate(playerId, InventoriesComponent, w.ToArray());
    }

    public const ushort SwapWeaponSetId = 0xfe, WeaponSetAnsweredId = 0xff, ActiveWeaponSetId = 0x1d5;
    public const int SwapWeaponSetLength = 4;

    /// <summary>
    /// C→S 0xfe (4 bytes; built by 0x142124600, class vtable 0x14339fd58, writer 0x1415ecae0 "u8 route, u8"): the weapon
    /// swap, PoE1's 0xdd with the route byte. u8 route, u8 the set wanted, numbered from 0 (the Stats component's +0x168).
    /// The swap key (X) calls 0x142124490, which takes the next set after the active one (2 sets, 3 with stat 0x433f) that
    /// has an inventory registered (Inventories rows 2/3, 14/15, 79/80); the inventory panel's set tabs call 0x142124600
    /// with the set they show (0x14044ad61, 0x140a8018d). A set already active is not sent. Outside lockstep (network mode
    /// +0x669 not 2) the client first refuses while [+0x198] +0x424 (a cooldown) is above 0 and switches its own Stats
    /// component at once (0x141e54520 → Stats vtable +0xf0); in lockstep it waits instead (session +0x7b10 = 1: no other
    /// swap until S→C <see cref="WeaponSetAnsweredId"/>). Null for any other message.
    /// </summary>
    public static byte? ReadSwapWeaponSet(ReadOnlySpan<byte> m) =>
        m.Length == SwapWeaponSetLength && BinaryPrimitives.ReadUInt16BigEndian(m) == SwapWeaponSetId ? m[3] : null;

    /// <summary>S→C 0xff (instance group, the generic "u8" class 0x1434fb548, made by 0x14216a700): ends the client's wait
    /// for a swap (the instance handler's case at 0x142117846 clears session +0x7b10). The u8 (+0x10) is not read by it.</summary>
    public static byte[] WeaponSetAnswered() => new LoginWriter().U16(WeaponSetAnsweredId).U8(0).ToArray();

    /// <summary>
    /// S→C 0x1d5 (world group, class vtable 0x1434fe6b8, reader 0x141f78700: object header, u8 at +0x20): the active weapon
    /// set of the object's Stats component. The Stats handler 0x1421924f0 (reached through 0x140153bc0, the Stats
    /// lookup, from the world handler at 0x1421454ff) passes the u8 to the Stats vtable (0x143522278) +0xf0, 0x141e09f80:
    /// below the set count it stores it at +0x168, recomputes the stats (+0x118) and tells the listeners; else it logs.
    /// PoE1's 0xde carried the set in the instance group; PoE2 puts it on the Stats component, as the creation blob does
    /// (<see cref="PlayerObjectPoe2.WeaponSet"/>).
    /// </summary>
    public static byte[] ActiveWeaponSet(uint objectId, byte set) =>
        new LoginWriter().U16(ActiveWeaponSetId).U32(objectId).U32(0).U8(0).U16(0).U8(set).ToArray();
}
