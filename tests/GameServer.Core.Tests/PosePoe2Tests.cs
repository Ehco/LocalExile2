using System.Numerics;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Objects lean, are sized and mirrored as their level line says (live 2026-12-26: the "Notice of Criminality").</summary>
public class PosePoe2Tests
{
    // 1_2/Rooms/Unique/campsite_01.arm: 55 92 0 -2.21976 0.507858 0.53393 0.497902 0.457266 0 0 1 -41.71 0.5 "…/notice01.ao"
    const float Angle = -2.21976f;
    static readonly Quaternion Line = new(0.507858f, 0.53393f, 0.497902f, 0.457266f);

    static Vector3 Turn(Vector3 v, float angle, Quaternion tilt) =>
        Vector3.Transform(Vector3.Transform(v, tilt), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle));

    [Fact]
    public void The_angle_after_the_tilt_gives_the_lines_rotation()
    {
        var pose = Poe2Pose.Of(Angle, Line, 0.5f, false)!;
        Assert.Equal((0.5f, false), (pose.Scale, pose.Mirror));
        foreach (var v in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            Assert.Equal(0, (Turn(v, Angle, pose.Tilt) - Vector3.Transform(v, Line)).Length(), 1e-4);
        // The sheet, flat in its model, stands: its normal is level.
        Assert.InRange(Turn(Vector3.UnitZ, Angle, pose.Tilt).Z, -0.2, 0.2);
    }

    [Fact]
    public void An_upright_line_has_no_pose()
    {
        // The camp's "Proclamation": its quaternion is its angle.
        Assert.Null(Poe2Pose.Of(-1.30899f, new(0, 0, -0.608758f, 0.793356f), 1, false));
        Assert.Null(Poe2Pose.Of(1, null, 1, false));
    }

    [Fact]
    public void A_mirrored_room_turns_the_tilt_over()
    {
        var pose = Poe2Pose.Of(Angle, Line, 1, false)!;
        Assert.Same(pose, Poe2Pose.Placed(3, pose));
        var mirrored = Poe2Pose.Placed(4, pose)!;
        Assert.True(mirrored.Mirror);
        Assert.Null(Poe2Pose.Placed(4, Poe2Pose.Of(1, null, 1, mirror: true)));
        // The mirrored model at the mirrored angle is the mirror image of the line's.
        foreach (var v in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
        {
            var image = Vector3.Transform(v, Line) * new Vector3(-1, 1, 1);
            Assert.Equal(0, (Turn(v * new Vector3(-1, 1, 1), -Angle, mirrored.Tilt) - image).Length(), 1e-4);
        }
    }

    static byte[] Positioned(float? height, Poe2Pose? pose)
    {
        var w = new BlobWriter();
        PositionedPoe2.Write(w, 1, 2, 0, height, pose);
        return w.ToArray();
    }

    [Fact]
    public void The_creation_data_has_the_fields_the_flags_name_in_the_clients_order()
    {
        Assert.Equal(17, Positioned(null, null).Length);
        var all = Positioned(-41.71f, new(new(0.1f, 0.2f, 0.3f, 0.9f), 0.5f, true));
        Assert.Equal(17 + 12 + 16 + 8, all.Length);
        Assert.Equal([0x25, 0x04, 0], all[14..17]);
        var w = new BlobWriter();
        w.F32(0.5f).F32(1).F32(1).F32(0.1f).F32(0.2f).F32(0.3f).F32(0.9f).I32(5).F32(-41.71f);
        Assert.Equal(w.ToArray(), all[17..]);
        Assert.Equal([0x01, 0, 0], Positioned(null, new(Quaternion.Identity, 1, true))[14..17]);
    }
}
