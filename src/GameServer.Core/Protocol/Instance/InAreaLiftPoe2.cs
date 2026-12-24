namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// What an in-area transition adds when it is an object of its own that the player rides: Ogham Manor's lift
/// (<c>1_15/Objects/BossElevatorTransitionDown</c> and <c>…Up</c>). It is clicked, not walked into, and the client plays
/// it as an interaction whose scripts move the lift (BossElevatorTransitionDown.ot's <c>on_interaction_started</c>).
/// </summary>
/// <param name="TypePath">The object type the client creates (its .ot extends AreaTransition_Animate).</param>
/// <param name="LabelRow">The ClientStrings row of the name it shows ("Arena"), or null for the name of the area whose
/// hash the transition carries.</param>
/// <param name="Reach">How near (cells) the player walks: InteractionAction's <c>interaction_distance_override</c>.</param>
/// <param name="InteractionSeconds">InteractionAction's <c>interaction_duration</c>. The client's interaction
/// (ActionInteraction, update 0x141c278c0 in build 27491293) fires when it has run out, and on an in-area transition
/// then holds the player for <paramref name="TeleportDelay"/> more.</param>
/// <param name="TeleportDelay">AreaTransition's <c>teleport_delay</c> (seconds).</param>
/// <param name="Exit">The object at the other end that plays the walk out of the lift (<c>…DownEnd</c>), or null.</param>
public sealed record InAreaLiftPoe2(string TypePath, int? LabelRow, int Reach, double InteractionSeconds, double TeleportDelay,
    InAreaLiftExitPoe2? Exit = null)
{
    /// <summary>InteractionAction's data with the client's interaction allowed. The reader (0x1421e18e0 in build 27491293)
    /// puts bit 0 at the component's +0x50, and the check before an interaction starts (0x1421e1be0) refuses it when that
    /// is 0: the action ends at once and none of the object's scripts run. The other objects are sent 0: the server
    /// answers their clicks itself.</summary>
    internal const byte Interactable = 1;

    /// <summary>From the start of the interaction to the teleport.</summary>
    public double RideSeconds => InteractionSeconds + TeleportDelay;

    // The AreaTransition component's data (reader 0x1421d5f90): u8 kind, 1 for a teleport within the area (0 leads to
    // another area, 4 to a town; the top bit disables it), then the name shown as a u8 variant and its value: 0 a u32
    // ClientStrings row + 1, 2 a WorldAreas HASH16.
    internal void WriteTransition(BlobWriter w, ushort area)
    {
        w.U8(1);
        if (LabelRow is int row) w.U8(0).U32((uint)row + 1);
        else w.U8(2).U16(area);
    }
}

/// <summary>The object that plays the walk out of a lift (BossElevatorTransitionDownEnd.ot: Positioned, BaseEvents and
/// InteractionAction, nothing drawn).</summary>
public sealed record InAreaLiftExitPoe2(string TypePath, int GridX, int GridY, float Rotation = 0)
{
    public byte[] Blob()
    {
        var w = new BlobWriter();
        w.U8(0x02).U8(0);                                                 // in the wake zone; no base data
        w.I32(GridX).I32(GridY).F32(Rotation).U16(0).U8(0).U8(0).U8(0);   // Positioned
        w.U8(InAreaLiftPoe2.Interactable);                                // InteractionAction
        w.U8(0);                                                          // tasks
        return w.ToArray();
    }
}
