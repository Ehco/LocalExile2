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
}
