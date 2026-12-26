using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>Positioned's creation data for an object a level line places (client 1.0.1: reader <c>0x1420fec70</c>): x, y, the
/// angle, u16 team, three flag bytes; then, by the first two bytes' bits,
/// <list type="bullet">
/// <item>first 0x20: three f32, the scale (+0x47c, the one a line sets) and two factors of x and y (+0x474, +0x478; 1);</item>
/// <item>second 0x04: four f32, the quaternion applied before the angle (+0x4d4; the model's matrix is built so at
/// <c>0x141bb7040</c>);</item>
/// <item>first 0x04: the fixed height, i32 -z / 7.8125 and f32 z.</item>
/// </list>
/// First 0x01 mirrors the model's x. The same fields, in the same order, on build 26744644 (<c>0x141de6120</c>).</summary>
public static class PositionedPoe2
{
    public static void Write(BlobWriter w, int x, int y, float angle, float? height, Poe2Pose? pose)
    {
        bool sized = pose is { Scale: not 1 }, leans = pose is { Tilt.IsIdentity: false };
        w.I32(x).I32(y).F32(angle).U16(0)
            .U8((byte)((pose is { Mirror: true } ? 0x01 : 0) | (height is null ? 0 : 0x04) | (sized ? 0x20 : 0)))
            .U8((byte)(leans ? 0x04 : 0)).U8(0);
        if (sized) w.F32(pose!.Scale).F32(1).F32(1);
        if (leans) w.F32(pose!.Tilt.X).F32(pose.Tilt.Y).F32(pose.Tilt.Z).F32(pose.Tilt.W);
        if (height is float z) w.I32((int)MathF.Round(-z / 7.8125f)).F32(z);
    }
}
