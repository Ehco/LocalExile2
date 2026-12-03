namespace GameServer.Core.World;

/// <summary>
/// Where the PoE2 client (Steam build 26744644) starts a player's projectiles, how it fans several of them, which cells
/// a projectile steps through and when it touches a monster, so the server strikes what the client draws
/// (PORTING-POE2.md, "Projectile flight and collision"). Everything is single precision, as the client computes it.
/// <para><b>The release</b> (the projectile contact event 0x141b193e3 → 0x141b19860 → 0x141b19bd0): the origin O is the
/// caster's cell centre ((cell + 0.5) × 250/23, 0x14362334c); the contact event's model-space position (the clip's
/// StandardEventType "contact" "position", player-clips.json "contactAt") is turned by the caster's facing φ (Positioned
/// +0x44c) into c = (x cos φ − y sin φ, x sin φ + y cos φ). The aim A is the action's target cell centre; when
/// |A − O| is under 60 + minimum_projectile_target_distance_+ × 250/23 it is pushed out to that (0x141b1a1b3). The spawn
/// S = O + c with projectile_uses_contact_position, else O + unit(A − O) × (projectile_firing_forward_distance_override
/// or 30) unless the skill is projectiles_not_offset (or a trap or mine). The target T = S + unit(c) × |A − O| with
/// projectile_uses_contact_direction, else A; maintain_projectile_direction_when_using_contact_position adds c to T.</para>
/// <para><b>The fan</b> (0x141b359d0, the step 0x141b15b40): n projectiles at angles (k − (n − 1)/2) × step round
/// T − S, step = clamp(atan(a × m / D), min(minimum_per_projectile_spread_angle_degrees, cap), cap) with
/// cap = min(2π, m × 120°) / (n − 1), m = (100 + multiple_projectiles_projectile_spread_+%) / 100, D = |T − S| and a =
/// total_projectile_spread_angle_override or 60 (the action's vtable +0xa30, 0x141b2d1b0); fixed_projectile_spread
/// (+0xa38, 0x141b2d220) replaces the step by its degrees / (n − 1), projectile_remove_default_spread by 0. Each one
/// aims at S + dir × D when the Projectiles row's UseTargetLocation is set (vtable +0xa88, 0x141b22010), else × 150.</para>
/// <para><b>The steps</b> (the Positioned move 0x141dea180 walks the line stepper 0x141ed6ca0 / 0x141ed72b0): along the
/// longer axis one cell a step, the other axis floor(start + k × slope + 0.49 or 0.5), the accumulator summed in single
/// precision; the k-th cell is entered k / |steps| of the way through the leg's time.</para>
/// <para><b>The touch</b> (0x141dea740 → the grid query 0x141dfdb80 → 0x141e00b30): before the projectile enters a cell
/// c, every object e in reach with s = max(object_size, secondary_object_size) collides when |e − c|² &lt;
/// (max(s + r, 1) − 1)², r = the projectile's CollisionRadius (Projectiles +0x3d, written to its Positioned +0x1f8 by
/// 0x141b2bcf2) + 1; the projectile's collision callback (Positioned +0x1d8) then decides the hit.</para>
/// </summary>
public static class Poe2Projectiles
{
    /// <summary>Cells per world unit (0x143622a04, 0.092 = 23/250).</summary>
    public static readonly float CellsPerUnit = BitConverter.Int32BitsToSingle(0x3dbc6a7f);

    /// <summary>World units per cell (0x14362334c, 250/23).</summary>
    public static readonly float UnitsPerCell = BitConverter.Int32BitsToSingle(0x412de9bd);

    /// <summary>The least distance from the origin to the aim (world units, 0x143623600 at 0x141b1a198).</summary>
    public const float MinimumTargetDistance = 60f;

    /// <summary>The forward offset of a projectile without a contact position (world units, 0x14362348c).</summary>
    public const float ForwardDistance = 30f;

    /// <summary>How far out a fanned projectile aims without UseTargetLocation (world units, 0x143623888).</summary>
    public const float FanAimDistance = 150f;

    /// <summary>The default spread width a (0x143623600 in 0x141b2d1b0).</summary>
    public const float DefaultSpread = 60f;

    private const float TwoPi = 6.28318548f;        // 0x40c90fdb
    private const float HalfPi = 1.57079637f;       // 0x3fc90fdb (0x143622fc4)
    private static readonly float MaxFan = BitConverter.Int32BitsToSingle(0x40060a92);     // 0x1436230d0, 120°
    private static readonly float Degree = BitConverter.Int32BitsToSingle(0x3c8efa35);     // 0x143622920, π/180

    /// <summary>A world position (single precision, as Positioned +0x490).</summary>
    public readonly record struct Point(float X, float Y)
    {
        public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);
        public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
        public Point Scale(float f) => new(X * f, Y * f);     // 0x14010da20
        public float Length => MathF.Sqrt(X * X + Y * Y);     // 0x14010daa0
        public bool IsZero => X == 0f && Y == 0f;

        /// <summary>The unit vector (0x14010dae0: 1 / length, then each part times it; zero stays zero).</summary>
        public Point Unit()
        {
            float l = MathF.Sqrt(X * X + Y * Y);
            if (!(l > 0f)) return this;
            float inv = 1f / l;
            return new(inv * X, inv * Y);
        }
    }

    /// <summary>The cell a world position is in (floor(x × 0.092), 0x140168860, as 0x141b29651 / 0x141b2baaf).</summary>
    public static (int X, int Y) CellOf(Point p) => ((int)MathF.Floor(p.X * CellsPerUnit), (int)MathF.Floor(p.Y * CellsPerUnit));

    /// <summary>A cell's centre in world units ((cell + 0.5) × 250/23, 0x141b19726 / 0x141b19f88).</summary>
    public static Point CentreOf((int X, int Y) cell) => new(((float)cell.X + 0.5f) * UnitsPerCell, ((float)cell.Y + 0.5f) * UnitsPerCell);

    /// <summary>
    /// The facing an object turns to when it faces <paramref name="target"/> from <paramref name="own"/> (0x141de9a10, the
    /// action's turn-to-target 0x14197d4a0): fmod(atan2(dy, dx) + π/2, 2π), plus 2π when negative. Null when the cells
    /// are the same (the facing is left as it was).
    /// </summary>
    public static float? Facing((int X, int Y) own, (int X, int Y) target)
    {
        if (own == target) return null;
        float a = MathF.Atan2((float)(target.Y - own.Y), (float)(target.X - own.X)) + HalfPi;
        float r = a % TwoPi;
        if (0f > r) r += TwoPi;
        return r;
    }

    /// <summary>The skill's flags and stats the release reads.</summary>
    public sealed record ReleaseStats(bool ContactPosition, bool ContactDirection, bool MaintainDirection,
        bool NotOffset = false, int ForwardDistanceOverride = 0, int MinimumTargetDistanceBonus = 0);

    /// <summary>The release: the caster's cell centre, the spawn and the target (world units).</summary>
    public readonly record struct Release(Point Origin, Point Spawn, Point Target)
    {
        /// <summary>The cell the projectile starts in.</summary>
        public (int X, int Y) SpawnCell => CellOf(Spawn);
    }

    /// <summary>
    /// Where the client starts a projectile cast from <paramref name="own"/> at <paramref name="aim"/> (cells) with the
    /// contact event at <paramref name="contact"/> (model space, null without one) and the caster facing
    /// <paramref name="facing"/> (0x141b19860 → 0x141b19bd0; the class remarks). Null when the aim is the caster's own cell
    /// (the client then draws a random direction from the cast's seed, 0x141b1a03a, not ported).
    /// </summary>
    public static Release? Fire((int X, int Y) own, (int X, int Y) aim, (float X, float Y)? contact, float facing, ReleaseStats s)
    {
        var origin = CentreOf(own);
        if (CellOf(origin) == aim) return null;
        // The contact turned by the facing (0x141b199d2-0x141b19a31: sin 0x142c55400, cos 0x142c54f00).
        Point turned = default;
        if (contact is { } c)
        {
            float sin = MathF.Sin(facing), cos = MathF.Cos(facing);
            turned = new(c.X * cos - c.Y * sin, c.X * sin + c.Y * cos);
        }
        var offset = s.ContactPosition ? turned : default;                  // r9 (0x141b19ae8)
        var direction = s.ContactDirection ? turned : default;              // the 2nd stack argument
        var maintain = s.MaintainDirection ? offset : default;              // the 1st stack argument

        var target = CentreOf(aim);
        var d = target - origin;
        float least = (float)s.MinimumTargetDistanceBonus * UnitsPerCell + MinimumTargetDistance;
        float length = d.Length;
        if (least > length)
        {
            d = d.Scale(least / length);
            target = origin + d;
        }
        var unit = d.Unit();
        var forward = s.NotOffset ? default : unit.Scale(s.ForwardDistanceOverride != 0 ? s.ForwardDistanceOverride : ForwardDistance);
        var spawn = origin + (offset.IsZero ? forward : offset);
        if (!direction.IsZero) target = spawn + direction.Scale(d.Length / direction.Length);
        target += maintain;
        return new(origin, spawn, target);
    }

    /// <summary>
    /// The angle between neighbouring projectiles of a fan (0x141b15b40): <paramref name="a"/> the spread width,
    /// <paramref name="m"/> (100 + spread %) / 100, <paramref name="distance"/> |T − S|, <paramref name="n"/> projectiles,
    /// <paramref name="fixedDegrees"/> the override (0: none; negative: no spread), <paramref name="minimum"/> the least
    /// step (radians).
    /// </summary>
    public static float FanStep(float a, float m, float distance, int n, int fixedDegrees, float minimum)
    {
        if (n == 1) return 0f;
        float cap = MathF.Min(TwoPi, m * MaxFan);
        float steps = (float)(n - 1);
        float capStep = cap / steps;
        if (fixedDegrees != 0) return (float)Math.Max(fixedDegrees, 0) * Degree / steps;
        float step = MathF.Atan(a * m / distance);
        float hi = step < capStep ? step : capStep;                          // 0x1401528a0 (min)
        float lo = minimum < capStep ? minimum : capStep;
        return hi < lo ? lo : hi;                                            // 0x1401528b0 (max)
    }

    /// <summary>The fan's values of a skill (stats; 0 when absent) and its Projectiles row's UseTargetLocation.</summary>
    public sealed record FanStats(int SpreadOverride = 0, int SpreadPercent = 0, int FixedSpreadDegrees = 0,
        bool RemoveDefaultSpread = false, int MinimumSpreadDegrees = 0, bool UseTargetLocation = false, bool ReverseSpread = false);

    /// <summary>
    /// Where each of <paramref name="n"/> projectiles of a release aims, in the client's firing order (0x141b359d0 →
    /// 0x141b2ba50, the k-th clone gets the k-th point; world units).
    /// </summary>
    public static Point[] Fan(Release r, int n, FanStats s)
    {
        n = Math.Max(1, n);
        var v = r.Target - r.Spawn;
        float distance = v.Length;                                           // xmm10 (0x14010daa0)
        var u = v.Unit();                                                    // 0x14010dae0
        float a = s.SpreadOverride != 0 ? (float)s.SpreadOverride : DefaultSpread;
        float m = (float)(s.SpreadPercent + 100) / 100f;
        int fixedDegrees = s.RemoveDefaultSpread ? -1 : s.FixedSpreadDegrees;
        float step = FanStep(a, m, distance, n, fixedDegrees, (float)s.MinimumSpreadDegrees * Degree);
        float first = (float)(n - 1) * 0.5f * -step;
        float reach = s.UseTargetLocation || s.ReverseSpread ? distance : FanAimDistance;
        var points = new Point[n];
        for (int k = 0; k < n; k++)
        {
            float angle = (float)k * step + first;
            float sin = MathF.Sin(angle), cos = MathF.Cos(angle);
            var dir = new Point(cos * u.X - sin * u.Y, sin * u.X + cos * u.Y);
            points[k] = r.Spawn + dir.Scale(reach);
        }
        return points;
    }

    /// <summary>
    /// The cells a projectile steps into going from <paramref name="from"/> to <paramref name="to"/> (the line stepper
    /// 0x141ed6ca0 / 0x141ed72b0 from a whole cell): one cell a step along the longer axis (x on a tie), the other axis
    /// floor of its single-precision accumulator, started at its cell + 0.49 when the slope is positive, else + 0.5, and
    /// summed a slope a step.
    /// </summary>
    public static List<(int X, int Y)> LineCells((int X, int Y) from, (int X, int Y) to)
    {
        var cells = new List<(int X, int Y)>();
        int dx = to.X - from.X, dy = to.Y - from.Y;
        bool swap = Math.Abs(dy) > Math.Abs(dx);
        int major0 = swap ? from.Y : from.X, major1 = swap ? to.Y : to.X;
        int minor0 = swap ? from.X : from.Y;
        float dMajor = (float)(major1 - major0), dMinor = (float)((swap ? to.X : to.Y) - minor0);
        int steps = Math.Abs(major1 - major0);
        if (steps == 0) return cells;
        float slope = 1f / MathF.Abs(dMajor) * dMinor;                         // +0x2c
        int sign = major0 < major1 ? 1 : -1;                                 // +0x28
        float acc = (float)minor0 + (slope > 0f ? 0.49f : 0.5f);              // +0x4c (the start's own fraction is 0)
        int major = major0;
        for (int k = 0; k < steps; k++)
        {
            major += sign;
            acc += slope;
            int minor = (int)MathF.Floor(acc);
            cells.Add(swap ? (minor, major) : (major, minor));
        }
        return cells;
    }

    /// <summary>
    /// Whether a projectile entering <paramref name="cell"/> touches an object at <paramref name="other"/> of size
    /// <paramref name="otherSize"/> (max of its object_size and secondary_object_size), the projectile's Projectiles
    /// CollisionRadius being <paramref name="collisionRadius"/> (0x141e00b30: d² &lt; (max(s + r, 1) − 1)², r =
    /// CollisionRadius + 1, 0x141dead89).
    /// </summary>
    public static bool Touches((int X, int Y) cell, int collisionRadius, (int X, int Y) other, int otherSize)
    {
        int r = collisionRadius + 1;
        int reach = Math.Max(otherSize + r, 1) - 1;
        long dx = other.X - cell.X, dy = other.Y - cell.Y;
        return dx * dx + dy * dy < (long)reach * reach;
    }
}
