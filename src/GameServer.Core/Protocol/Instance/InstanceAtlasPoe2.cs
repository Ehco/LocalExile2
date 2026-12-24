using System.Buffers.Binary;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The Atlas panel's message to the character's connection (PORTING-POE2.md, "The Atlas panel's Locations";
/// static on 1.0, not seen live).</summary>
public static class InstanceAtlasPoe2
{
    /// <summary>The client's name for an Atlas node: a cell of its own layout. It is neither a <see cref="World.Poe2Atlas"/>
    /// node id nor one of its cells, which are the server's.</summary>
    public readonly record struct Location(int X, int Y);

    /// <summary>C→S 0xf8 (wire 0x106 on 1.0; class vtable 0x143a868b8, writer 0x14215edc0): u8 route, i32 BE x, i32 BE y.
    /// The Traverse button of a node's popup sends it (0x140dc9dc0); for an area with a waypoint, such as the hub, the
    /// button sends <see cref="InstanceWaypointsPoe2.TravelId"/> instead.</summary>
    public const ushort TraverseId = 0xf8;
    public const int TraverseLength = 11;

    /// <summary>The node the player asked to travel to, or null for any other message.</summary>
    public static Location? ReadTraverse(ReadOnlySpan<byte> m) =>
        m.Length == TraverseLength && BinaryPrimitives.ReadUInt16BigEndian(m) == TraverseId
            ? new(BinaryPrimitives.ReadInt32BigEndian(m[3..]), BinaryPrimitives.ReadInt32BigEndian(m[7..])) : null;
}
