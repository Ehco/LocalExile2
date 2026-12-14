using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Protocol.Instance;

/// <summary>PoE2 checkpoint messages (PORTING-POE2.md wave 86, Steam build 26744644).</summary>
public static class InstanceCheckpointsPoe2
{
    public const ushort CurrentCheckpointId = 0x6b;

    /// <summary>The length of an S→C <see cref="CurrentCheckpointId"/>: id, route, u32.</summary>
    public const int CurrentCheckpointLength = 7;

    /// <summary>
    /// S→C 0x6b: the player's current checkpoint, the one Resurrect at Checkpoint revives at. The message factory
    /// (<c>0x142180510</c>, id − 0xd → dword table <c>0x14218320c</c>) builds 0x6b as a 0x20-byte class with vtable
    /// <c>0x1430b5960</c> (the shared "u8 route, u32" layout, writer <c>0x14086ffd0</c>: u16 id, u8 +0x10, u32 BE +0x18).
    /// The instance dispatcher <c>0x1421317e0</c> (case 0x6b at <c>0x1421336dc</c>) takes the u32 as an object id: if it
    /// differs from the one kept at instance +0x2274, it sets the old object's StateMachine <c>checkpoint_state</c> to 1
    /// and the new one's to 2 (<c>0x141e094f0</c>), stores the new id, and fires the instance's checkpoint-changed event
    /// (+0x1d70, new and old ids). CheckpointBase.ot's <c>create_state_checkpoint_state_2</c> shows it lit; an object
    /// created later with that id is set to 2 on creation (<c>0x142137280</c>). Route byte 0, as in the other messages.
    /// </summary>
    public static byte[] CurrentCheckpoint(uint objectId) =>
        new LoginWriter().U16(CurrentCheckpointId).U8(0).U32(objectId).ToArray();

    /// <summary>S→C wire 0x355, code 0x352 (<see cref="Poe2WireIds.Client055f"/>): the area's travel destinations.</summary>
    public const ushort ListId = 0x352;

    /// <summary>C→S wire 0x354, code 0x351: the client asks for <see cref="ListId"/> (route only).</summary>
    public const ushort ListRequestId = 0x351;

    /// <summary>C→S wire 0x356, code 0x353: a destination picked on the area map.</summary>
    public const ushort TravelId = 0x353;

    /// <summary>The length of a C→S <see cref="TravelId"/>: id, route, u8 number.</summary>
    public const int TravelLength = 4;

    /// <summary>The S→C 0x98 (<see cref="InstanceWaypointsPoe2.OpenUi"/>) kind that opens the area map for checkpoint
    /// travel.</summary>
    public const byte OpenMapUi = 0x2a;

    /// <summary>The <see cref="Destination.Number"/> the client shows as the area's waypoint ("Travel to Waypoint");
    /// checkpoints are 1 and up.</summary>
    public const byte WaypointNumber = 0;

    /// <summary>One entry of <see cref="List"/>: the number the client sends back in <see cref="TravelId"/> (7 bits),
    /// whether it is a boss checkpoint, and its cell.</summary>
    public readonly record struct Destination(byte Number, bool Boss, int X, int Y);

    /// <summary>
    /// S→C wire 0x355 (factory 0x142180510 → class size 0x30, vtable <c>0x143521078</c>, reader <c>0x14217b230</c>, writer
    /// <c>0x14217b130</c>): u8 route, u8 n, n × (u8 = boss flag in bit 7 | number in bits 0–6, u16 BE x, u16 BE y). The
    /// reader keeps each as <c>tuple&lt;u8 number, bool boss, Location&gt;</c> (16 bytes: x +0, y +4, boss +8, number +0xc).
    /// The instance dispatcher's case (<c>0x142134ba6</c>) sorts and dedups them (<c>0x14213ac30</c>), stores them at
    /// instance +0x2330 and fires the event at +0x1cf0 with the span. Its listeners: the area map screen
    /// (<c>0x140d048c0</c> subscribes, <c>0x140d054e0</c> makes one node per entry, <c>0x140d03560</c>: icon
    /// AreaNodeWaypoint… without the flag, AreaNodeBossCheckpoint… with it; hover text ClientStrings
    /// WarpBossCheckpointButtonHover "Travel to Boss Checkpoint" with the flag, else WarpCheckpointButtonHover "Travel to
    /// Checkpoint" for a number above 0, else WarpWaypointButtonHover; the node at the screen's current number
    /// CurrentCheckpointButtonHover "You are here"); and CheckPointQuickTravelTutorial's CheckpointsArrived
    /// (<c>0x140f29bc0</c>, from 3 entries on). A cell is the map's (<c>0x14179e190</c>: (cell + 0.5) × 250/23).
    /// </summary>
    public static byte[] List(IReadOnlyCollection<Destination> destinations)
    {
        var w = new LoginWriter().U16(ListId).U8(0).U8((byte)destinations.Count);
        foreach (var d in destinations)
            w.U8((byte)((d.Boss ? 0x80 : 0) | (d.Number & 0x7f))).U16((ushort)d.X).U16((ushort)d.Y);
        return w.ToArray();
    }

    /// <summary>
    /// S→C 0x98 kind <see cref="OpenMapUi"/>: the local player's dispatcher (<c>0x1421160a0</c> → <c>0x142120660</c>, case
    /// <c>0x142121621</c>) fires the player's event at +0x36d0 with the first and second u32; the in-game UI's listener
    /// (<c>0x140ffe4d0</c>, registered by <c>0x140fe08e0</c>) opens the area map screen (UI +0x970) and makes the second
    /// u32 its current number (<c>0x140d046d0</c>: screen +0x320, the node "You are here"). The first u32 is not read by
    /// that listener; the server sends the checkpoint's object, as it does the waypoint's for the World panel.
    /// </summary>
    public static byte[] OpenMap(uint checkpointObject, byte number) =>
        InstanceWaypointsPoe2.OpenUi(OpenMapUi, checkpointObject, number);

    /// <summary>
    /// Reads a C→S wire 0x356 (builder <c>0x140d05970</c>, the area map node's click; class vtable <c>0x14339fd58</c>,
    /// writer "u16 id, u8 route, u8"): the node's number (node +0x588, from <see cref="List"/>), else null. The client
    /// checks nothing before it sends (only that the screen has an instance), then flushes.
    /// </summary>
    public static byte? ReadTravel(ReadOnlySpan<byte> m) =>
        m.Length == TravelLength && m[0] == TravelId >> 8 && m[1] == (TravelId & 0xff) ? m[3] : null;

    /// <summary>Whether this is a C→S wire 0x354 (code 0x351; builder <c>0x140f28e30</c>, CheckPointQuickTravelTutorial's
    /// start, sent right after it subscribes to the instance's +0x1cf0 event): the request for <see cref="List"/>.</summary>
    public static bool IsListRequest(ReadOnlySpan<byte> m) =>
        m.Length == 3 && m[0] == ListRequestId >> 8 && m[1] == (ListRequestId & 0xff);
}
