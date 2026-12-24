using System.Buffers.Binary;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The town portal's messages and object on Steam build 26744644 (PORTING-POE2.md, "Town portal").
/// <list type="bullet">
/// <item>C→S <see cref="CreateId"/> 0xd0, route only: the HUD's "Create a Portal to Town" (ClientStrings 7348 / 7453).
/// Builder <c>0x1421236f0</c>: it sends nothing while the local player's byte <c>+0x8c08</c> is set or its stat
/// <c>disable_player_portals</c> (key 0x45f0 = Stats row 17903 + 1) is not 0, else 0xd0 with the route byte
/// <c>+0x181</c>, and flushes. Its callers are the input action handler <c>0x14016ff10</c> (action 0x42, jump table
/// <c>0x140170bd0</c> / <c>0x140170c50</c>, case <c>0x140170b84</c>) and the controller's radial menu
/// <c>0x140176950</c>. It carries no item and no position.</item>
/// <item>S→C <see cref="ListId"/> 0xb2, PoE1's 0x8f: the portals and where they lead. Factory class vtable
/// <c>0x143521b48</c>, reader <c>0x142165270</c>, dispatcher <c>0x1421317e0</c> case <c>0x1421337c2</c>, handler
/// <c>0x142141b30</c> (it runs the device's <c>on_map_portal_opened</c> / <c>on_map_portal_closed</c>).</item>
/// <item>The portal object, <c>Metadata/MiscellaneousObjects/MultiplexPortal</c> (<see cref="PortalObjectPoe2"/>).</item>
/// <item>The cast: the player's basic action BasicTownPortal (Character.ot <c>basic_action</c>, ActionTypes row 512,
/// HASH16 38745 → Actor skill <see cref="CastSkillId"/>), its timeline townportal_base.atl "portal_unarmed_01":
/// lock_cancelling 0–2.21 s, the event "contact" at 1.5 s.</item>
/// <item>The C→S 0xd0 builder <c>0x1421236f0</c> checks <c>+0x8c08</c> of its object (the game-state object whose
/// <c>+0x188</c> is the local player and <c>+0x1a8</c> the connection); that byte is written by the S→C 0x96 case of
/// the dispatcher <c>0x1421160a0</c> (<c>0x14211618a</c>) and by <c>0x14173b2a0</c> / <c>0x14173b8f0</c> /
/// <c>0x14173bcb0</c> / <c>0x14173c1c4</c>, and also gates the skill-use builder <c>0x14211ef20</c>
/// (<c>0x14211ef60</c>): an input lock, never set by an action. So the client sends 0xd0 for every press during the
/// cast.</item>
/// </list>
/// </summary>
public static class TownPortalPoe2
{
    /// <summary>C→S 0xd0: create a portal to town (u8 route).</summary>
    public const ushort CreateId = 0xd0;
    public const int CreateLength = 3;

    /// <summary>S→C 0xb2: the portal list.</summary>
    public const ushort ListId = 0xb2;

    /// <summary>The player's BasicTownPortal basic action as an Actor skill id: ActionTypes HASH16 38745 (0x9759) with
    /// bit 29 (<see cref="ActorSkillsPoe2.BasicActionId"/>), 0x20009759. The earlier 0x1759 (PoE1's &amp; 0x3fff) named no
    /// skill of the Actor, and the client dropped the 0x1c8: no cast played (live 2026-11-30).</summary>
    public const uint CastSkillId = ActorSkillsPoe2.BasicActionFlag | 38745;

    /// <summary>When the cast's "contact" event plays (townportal_base.atl), in seconds: the portal opens then.</summary>
    public const double ContactSeconds = 1.5;

    /// <summary>The end of the cast's lock_cancelling window (townportal_base.atl, 0 to 2.2097 s): no other action cuts
    /// the cast before it. The client's 0xd0 builder has no cast check of its own (its <c>+0x8c08</c> is an input lock
    /// set by S→C 0x96, not by the cast), so the server ignores a press until then.</summary>
    public const double CastLockSeconds = 2.2097136974334719;

    /// <summary>The portal's item: a Portal Scroll used from the inventory opens the same portal (one is spent).</summary>
    public const string PortalScrollType = "Metadata/Items/Currency/CurrencyPortal";

    public static bool IsCreate(ReadOnlySpan<byte> m) =>
        m.Length == CreateLength && BinaryPrimitives.ReadUInt16BigEndian(m) == CreateId;

    /// <summary>One entry of <see cref="List"/>: the portal object and the area it leads to (WorldAreas HASH16; 0 closes
    /// it), the owner's name (the label's portal_owner) and the portal effect (a MicrotransactionPortalVariations index,
    /// 0 the default).</summary>
    public readonly record struct Entry(uint ObjectId, ushort Area, string Owner = "", ushort Variation = 0, byte Style = 0);

    /// <summary>
    /// S→C 0xb2. Reader <c>0x142165270</c>: u8 (+0x10, the route), u8 flags (bit 0 → +0x3a, bit 1 → +0x3b), u8 +0x36,
    /// u8 +0x39, u32 BE the map device object (+0x30; 0: none, the handler then skips the device's events), u16 BE +0x34,
    /// u8 +0x37, u8 +0x38, u8 n, then n × (u32 BE portal object, u16 BE area HASH16; when the area is not 0: u16 BE
    /// variation +0x48, u8 +0x4a, u8 +0x4c, u8 +0x4d, wstr owner <c>0x141d08540</c>, u16 BE length + bytes
    /// <c>0x14087fb30</c> +0x28). The handler <c>0x142141b30</c> finds each listed object (<c>0x141e80670</c>), its Portal
    /// component (<c>0x140e6e900</c>, by the name "Portal") and gives it the area through the component's vtable +0xc8; an
    /// entry listed before whose area is now 0 closes its portal (+0xd0). Its "opened" argument is set when the entry is
    /// new or changed, so the first list plays the opening (as PoE1's 0x8f, 21-hideouts.md §5). The flags stay 0 (bit 0
    /// is PoE1's "just opened" render path, bit 1 the label's completed suffix).
    /// </summary>
    public static byte[] List(IReadOnlyList<Entry> portals, uint deviceId = 0)
    {
        var w = new LoginWriter().U16(ListId).U8(0).U8(0).U8(0).U8(0).U32(deviceId).U16(0).U8(0).U8(0).U8((byte)portals.Count);
        foreach (var p in portals)
        {
            w.U32(p.ObjectId).U16(p.Area);
            if (p.Area != 0) w.U16(p.Variation).U8(0).U8(0).U8(p.Style).WStr(p.Owner).U16(0);
        }
        return w.ToArray();
    }
}

/// <summary>
/// The portal object, <c>Metadata/MiscellaneousObjects/MultiplexPortal</c> (extends PortalBase.ot): Positioned,
/// BaseEvents (server only, no data), StateMachine (standard_portal 1, portal, map_device_index -1, map_device_large 0),
/// Animated (portal2.ao), Portal, Transitionable, MinimapIcon (icon 4), InteractionAction. The Portal component's
/// creation reader <c>0x141de33e0</c> reads one u8, the portal type, and stores it in the "portal" state
/// (<c>0x141de3440</c>, "Tried to set multiplex portal type twice"). MultiplexPortal.ot's types: 1 Player, 2 Town,
/// 3 Map Device, 4 Map Return, 5 Camp Teleport (label "Portal to {area} - {owner}" with portal_owner), 6 Return To Parent
/// Area, 7 Return To Child Area. The Transitionable reader <c>0x1421908e0</c>: u8, low 7 bits the state (1 created
/// untransitioned, as PoE1's portal: <see cref="TownPortalPoe2.List"/> gives it its area and draws it).
/// <para>1.0's PortalBase.ot has another order (Positioned, BaseEvents, Animated, StateMachine, Functions, Portal,
/// Transitionable, MinimapIcon, InteractionAction) and its states: portal, map_device_index -1, map_device_large,
/// is_interactable (1 renders it and makes it clickable), portal_state (<see cref="Look"/>), and a sixth one. The client
/// splits define_shared_state at each ';' without dropping the '//' comments inside the string, so the comment after
/// "portal_state = 0;" is a state of its own: five failed with "Number of shared states is different on client and
/// server! Delta: 255" (the StateMachine reader <c>0x142108b10</c> takes one value per shared state, then wants the
/// count sent used up; Delta is the count sent less the client's). PortalBase is the only type with a comment after its
/// last state. The 0.5.5 blob made the 1.0 client fail with "Buffer Underflow" (live 2026-12-20). Portal's reader there
/// is <c>0x1420ecc60</c>.</para>
/// </summary>
public sealed record PortalObjectPoe2(int GridX, int GridY, byte PortalType = PortalObjectPoe2.PlayerPortal, float Rotation = 0,
    byte Transition = 1, byte Look = PortalObjectPoe2.Standing)
{
    public const string MetadataPath = "Metadata/MiscellaneousObjects/MultiplexPortal";
    /// <summary>1.0's portal_state: 1 plays the opening (its end moves it to 2), 2 stands open.</summary>
    public const byte Opening = 1, Standing = 2;
    public const byte PlayerPortal = 1, TownPortal = 2, CampTeleport = 5;

    public byte[] Blob()
    {
        var w = new BlobWriter();
        w.U8(0x02);         // object flags: in the wake zone
        w.U8(0);            // base data entry count
        w.I32(GridX).I32(GridY).F32(Rotation).U16(0).U8(0).U8(0).U8(0);       // Positioned (the PoE2 17 bytes)
        // BaseEvents and Functions: no data. StateMachine: the shared states, no timers, each a compact value and u8 0x02
        // (kept).
        int[] states = Poe2Build.Is100 ? [PortalType, -1, 0, 1, Look, 0] : [1, PortalType, -1, 0];
        if (Poe2Build.Is100) w.U8(0);    // Animated: the type's portal2.ao
        w.U8((byte)states.Length).U8(0);
        foreach (int v in states) w.CompactI(v).U8(0x02);
        if (!Poe2Build.Is100) w.U8(0);   // Animated
        w.U8(PortalType);   // Portal
        w.U8((byte)(Transition & 0x7f));   // Transitionable
        w.U8(0x02);         // MinimapIcon: shown
        w.U8(Poe2Build.CanInteract);    // InteractionAction
        w.U8(0);            // tasks
        return w.ToArray();
    }
}
