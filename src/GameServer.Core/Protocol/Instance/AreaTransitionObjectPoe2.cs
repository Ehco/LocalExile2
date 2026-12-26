namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A PoE2 area exit, `Metadata/MiscellaneousObjects/AreaTransition` (PORTING-POE2.md, wave 19). Its .ot has PoE1's
/// components: Positioned, BaseEvents (server only), Animated, AreaTransition, Stats, ObjectMagicProperties,
/// MinimapIcon, InteractionAction (+ client Render, Targetable); the layout is PoE1's <see cref="AreaTransitionObject"/>
/// with the PoE2 player's Positioned (17 bytes), as the client's readers consumed it live (2026-11-04).
/// </summary>
/// <param name="Index">The exit's compact index after its destination. The AreaTransition reader (0x1416e2dc0) reads it
/// only when a flag of the area is set ([[object +8] +0x78] +0x98, byte +0x14) and the state is 0: live, it read one
/// in Clearfell Encampment and none in Clearfell, where a sent one shifts every later component (Buffer Underflow).
/// Null writes none.</param>
/// <param name="InAreaTarget">For an in-area transition (Ogham Manor's stairs, wave 86): the cell of its partner
/// transition in the same area, where taking it puts the player (S→C 0x1dd) instead of changing area. Its
/// <paramref name="DestinationHash16"/> is then the area's own. Null for an exit to another area.</param>
public sealed record AreaTransitionObjectPoe2(int GridX, int GridY, ushort DestinationHash16, int? Index = null, float Rotation = 0,
    string? Model = null, (int X, int Y)? InAreaTarget = null)
{
    public const string MetadataPath = "Metadata/MiscellaneousObjects/AreaTransition";

    /// <summary>The ride of an in-area transition with an object type of its own (Ogham Manor's lift), or null.</summary>
    public InAreaLiftPoe2? Lift { get; init; }

    /// <summary>Its level line's height, lean, size and mirroring (<see cref="PositionedPoe2"/>), or null for none.</summary>
    public float? Height { get; init; }
    /// <inheritdoc cref="Height"/>
    public World.Poe2Pose? Pose { get; init; }

    /// <summary>The path whose hash the 0x2f7 names.</summary>
    public string TypePath => Lift?.TypePath ?? MetadataPath;

    public byte[] Blob()
    {
        var w = new BlobWriter();
        // object flags: bit1 sets +0x8d bit2, and create object (0x1421343c0) then puts the object in the wake zone
        // (0x141e73d70, PoE1's separate 0x1a9); without it the exit is neither drawn, targetable nor on the map.
        w.U8(0x02);
        w.U8(0);            // base data entry count
        PositionedPoe2.Write(w, GridX, GridY, Rotation, Height, Pose);
        if (Model is null) w.U8(0); else w.U8(1).WStr32(Model);          // Animated: bit0 + .ao path
        if (Lift is { } lift) lift.WriteTransition(w, DestinationHash16);
        else w.U8(0).U8(2).U16(DestinationHash16);                       // AreaTransition: state, HASH16 variant
        if (Index is { } index) w.CompactI(index);
        w.Stats(null).U32(0).U8(0).U8(0);                                 // Stats (no player part)
        MagicProperties.WriteObjectPoe2(w);                               // ObjectMagicProperties: normal, identified
        // MinimapIcon (0x141d91260): bit1 → shown (+0x39, object +0x8d |= 8), bit2 → +0x38, bit0 → u16 icon, bit3 → variant.
        w.U8(0x02);
        w.U8(Lift is null ? (byte)0 : InAreaLiftPoe2.Interactable);       // InteractionAction
        if (Lift is not null) w.U8(0).U8(0);   // StateMachine (AreaTransition_Animate.ot): no shared states, no timers
        w.U8(0);            // tasks
        return w.ToArray();
    }
}
