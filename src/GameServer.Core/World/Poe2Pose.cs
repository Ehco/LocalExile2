using System.Numerics;

namespace GameServer.Core.World;

/// <summary>How a level line (a room's .arm line, a tile's .tmd record) turns, sizes and mirrors its object beyond the angle
/// about the vertical: what the client gives the objects it places itself (1.0.1: <c>0x14245fe20</c>, after the room's or the
/// tile's code at <c>0x142452e50</c>). <paramref name="Tilt"/> is the line's quaternion without its angle, applied before it.
/// Clearfell's "Notice of Criminality" is a half-size sheet stood up this way: without it a big one lay on the ground (live
/// 2026-12-26).</summary>
public sealed record Poe2Pose(Quaternion Tilt, float Scale, bool Mirror)
{
    /// <summary>The pose of a line of angle <paramref name="angle"/>, or null for an upright one of its own size.</summary>
    public static Poe2Pose? Of(float angle, Quaternion? rotation, float scale, bool mirror)
    {
        var tilt = Quaternion.Identity;
        // The client takes the angle off the line's quaternion only when it leans at all (its x or y).
        if (rotation is { } q && (MathF.Abs(q.X) > Upright || MathF.Abs(q.Y) > Upright))
            tilt = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -angle) * q);
        if (scale <= 0) scale = 1;
        return tilt == Quaternion.Identity && scale == 1 && !mirror ? null : new(tilt, scale, mirror);
    }

    // The files' upright quaternions carry a rounding error in x and y.
    const float Upright = 1e-4f;

    /// <summary>The pose in a room or a tile placed with <paramref name="code"/>: 4..7 mirror x first, which turns the tilt's
    /// y and z over; the quarter turns are the angle's.</summary>
    public static Poe2Pose? Placed(int code, Poe2Pose? pose)
    {
        if (code is < 4 or > 7) return pose;
        var (tilt, scale, mirror) = pose ?? new(Quaternion.Identity, 1, false);
        var placed = new Poe2Pose(new(tilt.X, -tilt.Y, -tilt.Z, tilt.W), scale, !mirror);
        return placed is { Tilt.IsIdentity: true, Scale: 1, Mirror: false } ? null : placed;
    }
}
