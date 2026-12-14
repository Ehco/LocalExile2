namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A ground effect object as the server creates it with S→C 0x2f7 (PORTING-POE2.md, wave 81; decoded statically on Steam
/// build 26744644, not yet seen live). The type is <c>Metadata/Effects/Spells/ground_effects/VisibleServerGroundEffect</c>
/// (its .ot: BaseEvents, Positioned (object_size 0, not blocking), Animated, GroundEffect (object_type "Server"), Buffs,
/// and a client Render hiding buff visuals); ServerOnlyGroundEffect is <c>server_only</c> and ClientOnlyGroundEffect
/// <c>client_only</c>, neither sent. Its components in deserialize order are Positioned, BaseEvents, Animated,
/// GroundEffect, Buffs:
/// <list type="bullet">
/// <item>Positioned: the monsters' 17 bytes (i32 x, i32 y, f32 rotation, u16 team, three u8);</item>
/// <item>Animated: u8 0, or u8 1 and the `WStr32` .ao (the GroundEffects row's first AOFile; whether the client also
/// sets it from the row is not traced, so it is sent);</item>
/// <item>GroundEffect, the creation reader <c>0x141d8ae80</c> (component vtable <c>0x1434df038</c> slot 19; name getter
/// <c>0x141d889b0</c> → "GroundEffect"; its writer <c>0x141d8a9f0</c> mirrors it): u16 GroundEffects row (checked
/// against the table's row count, stride 0xeb, stored at +0x38), then <c>0x141d8ab30</c>: u8 flags, u32 the f32 time
/// left in seconds (+0x58; the constructor's default is +infinity, the tick 0x141d891e0 counts it down and at 0 ends the
/// effect with its EndEffect "fadeout"), then per flag: bit 0 u8 radius (+0x48, in grid cells: the tick compares it
/// with the distance between grid positions), bit 1 u16 (+0x54), bit 2 u8 (+0x50), bit 3 u8 (+0x4c), bit 4 three u32
/// (+0x28, +0x2c, +0x34: a radius growth over time, read by 0x141d89980); bit 5 → +0x5d (fading), bit 6 → +0x5e (the
/// constructor sets it to 1, so the server's writer sends it). Then, when the type has Animated (its index at the
/// definition's +0x14 is not -1), u8 (+0x66) and u32 f32 (+0x68), passed to the Animated object's play call
/// (0x141d51080) as the animation and its start time;</item>
/// <item>Buffs: u16 0 (no buffs), as the monsters'.</item>
/// </list>
/// Then the tasks byte. The flags byte 0x02 puts the object in the wake zone.
/// </summary>
/// <param name="EffectRow">The GroundEffects row (its kind and art).</param>
/// <param name="RadiusCells">The radius in grid cells (1 to 255).</param>
/// <param name="Seconds">The time left (seconds; infinity: until removed).</param>
/// <param name="Model">The .ao Animated loads, or null.</param>
public sealed record GroundEffectObjectPoe2(int GridX, int GridY, ushort EffectRow, double RadiusCells, float Seconds,
    string? Model = null, ushort Team = 0)
{
    public const string TypePath = "Metadata/Effects/Spells/ground_effects/VisibleServerGroundEffect";

    public static readonly string[] Components = ["Positioned", "BaseEvents", "Animated", "GroundEffect", "Buffs"];

    /// <summary>GroundEffect's flags: bit 0 the radius byte follows; bit 6 the constructor's +0x5e (1).</summary>
    public const byte RadiusFlag = 0x01, DefaultFlag = 0x40;

    public byte RadiusByte => (byte)Math.Clamp((int)Math.Round(RadiusCells), 1, 255);

    /// <summary>The GroundEffect component's creation data. (Slot 22, <c>0x141d8ae40</c>, reads the same data without the
    /// row and ends the effect when the time left is 0: likely the component update; not used.)</summary>
    public byte[] GroundEffectData()
    {
        var w = new BlobWriter();
        WriteGroundEffect(w);
        return w.ToArray();
    }

    void WriteGroundEffect(BlobWriter w)
    {
        w.U16(EffectRow).U8(RadiusFlag | DefaultFlag).F32(Seconds).U8(RadiusByte);
        w.U8(0).F32(0);     // Animated is there: the animation and its start time
    }

    public byte[] Blob()
    {
        var w = new BlobWriter();
        w.U8(0x02);         // object flags: in the wake zone
        w.U8(0);            // base data entry count
        foreach (string c in Components)
        {
            switch (c)
            {
                case "Positioned": w.I32(GridX).I32(GridY).F32(0).U16(Team).U8(0).U8(0).U8(0); break;
                case "Animated": if (Model is null) w.U8(0); else w.U8(1).WStr32(Model); break;
                case "GroundEffect": WriteGroundEffect(w); break;
                case "Buffs": w.U16(0); break;
                // BaseEvents: no data.
            }
        }
        w.U8(0);            // tasks
        return w.ToArray();
    }
}
