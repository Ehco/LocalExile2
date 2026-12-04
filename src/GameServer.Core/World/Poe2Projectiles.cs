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

    /// <summary>The skill's flags and stats the release reads. <paramref name="CheckTargetsBetween"/> is
    /// check_for_targets_between_initiator_and_projectile_source (stat 0x26de), <paramref name="CandidateRadius"/> the
    /// Projectiles row's CollisionCandidateRadius (+0x5b) that sizes its corridor, <paramref name="CannotFireBackwards"/>
    /// projectile_cannot_fire_backwards (0x48ab).</summary>
    public sealed record ReleaseStats(bool ContactPosition, bool ContactDirection, bool MaintainDirection,
        bool NotOffset = false, int ForwardDistanceOverride = 0, int MinimumTargetDistanceBonus = 0,
        bool CheckTargetsBetween = false, int CandidateRadius = 0, bool CannotFireBackwards = false);

    /// <summary>The release: the caster's cell centre, the spawn and the target (world units).</summary>
    public readonly record struct Release(Point Origin, Point Spawn, Point Target)
    {
        /// <summary>The cell the projectile starts in.</summary>
        public (int X, int Y) SpawnCell => CellOf(Spawn);

        /// <summary>The action's target cell the release used (+0x150): the aim, or where an aim at the caster's own cell
        /// was moved to (<see cref="OwnCellAim"/>).</summary>
        public (int X, int Y) AimCell { get; init; }

        /// <summary>The candidate whose projection the spawn was moved back to (<see cref="Between"/>), or null.</summary>
        public int? Between { get; init; }
    }

    /// <summary>The words that seed a release's random draws: the action's sequence (+0x122: 0xffff for the server's
    /// 0x1c8), its clone index (+0x124: 0 for the action the 0x1c8 starts; the base action constructor 0x14197a3b0 zeroes
    /// it and only the clone 0x141987cd0 sets it), its hit count (+0x5a0: 0 from the projectile action's constructor
    /// 0x141b15c20 until 0x141b27600 counts a hit), the repeats left (+0x398, spell_repeat_count, 0x141a45658) and the
    /// caster's object id (entity +0x88).</summary>
    public readonly record struct FireSeed(ushort Sequence, byte CloneIndex, uint HitCount, uint Repeats, uint CasterId);

    /// <summary>The upper end of the own-cell angle (0x1436232a8, 6.28318, a little under 2π).</summary>
    public static readonly float OwnCellTurn = BitConverter.Int32BitsToSingle(0x40c90fd0);

    /// <summary>How far an aim at the caster's own cell is moved (cells, 0x143624a08: −60).</summary>
    public const float OwnCellDistance = -60f;

    /// <summary>
    /// Where the client moves an aim at the caster's own cell, at the projectile action's start (0x141b17400, the target
    /// cell against the caster's +0x444) and again at the fire (0x141b1a03a-0x141b1a0f4 in 0x141b19bd0, when
    /// floor(origin × 0.092) is the action's +0x150): a TinyMT32 seeded with the five words of <paramref name="seed"/>
    /// (the inlined init_by_array 0x140bf0170), one float θ in [0, 6.28318] (0x1404fd600 / 0x1404fe230), then the cell
    /// x − trunc(sin θ × −60), y − trunc(cos θ × −60) (sinf 0x140225680, cosf 0x140225670), stored back as the action's
    /// target cell (0x141988600). The seed has no clock in it, so every cast at the own cell of one caster goes the same way.
    /// </summary>
    public static (int X, int Y) OwnCellAim((int X, int Y) cell, FireSeed seed)
    {
        var mt = new Poe2TinyMt(seed.Sequence, seed.CloneIndex, seed.HitCount, seed.Repeats, seed.CasterId);
        float angle = mt.Uniform(0f, OwnCellTurn);
        float sx = MathF.Sin(angle) * OwnCellDistance, cy = MathF.Cos(angle) * OwnCellDistance;
        return (cell.X - (int)sx, cell.Y - (int)cy);
    }

    /// <summary>A hostile object the release's corridor may find (<see cref="Between"/>): its index (the caller's), its
    /// cell (Positioned +0x444) and its targeting size (+0x1fa; a monster's ObjectSize, <see cref="Poe2ClientReach.Body"/>).</summary>
    public readonly record struct Candidate(int Index, (int X, int Y) Cell, int TargetingSize);

    /// <summary>
    /// Where the client starts a projectile cast from <paramref name="own"/> at <paramref name="aim"/> (cells) with the
    /// contact event at <paramref name="contact"/> (model space, null without one) and the caster facing
    /// <paramref name="facing"/> (0x141b19860 → 0x141b19bd0; the class remarks). An aim at the caster's own cell is moved
    /// by <see cref="OwnCellAim"/> with <paramref name="seed"/> (null: no release, the caller's older rule). With
    /// <paramref name="passable"/> the spawn is walked out from the caster's cell (<see cref="SpawnWalk"/>); with
    /// <see cref="ReleaseStats.CheckTargetsBetween"/> and <paramref name="candidates"/> the nearest one in the corridor
    /// from the caster to the spawn pulls the spawn back onto it (<see cref="Between"/>).
    /// </summary>
    public static Release? Fire((int X, int Y) own, (int X, int Y) aim, (float X, float Y)? contact, float facing, ReleaseStats s,
        FireSeed? seed = null, Func<int, int, bool>? passable = null, IReadOnlyList<Candidate>? candidates = null)
    {
        var origin = CentreOf(own);
        if (CellOf(origin) == aim)
        {
            if (seed is not { } sd) return null;
            aim = OwnCellAim(aim, sd);
        }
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

        var aimCentre = CentreOf(aim);                                      // [rsp+0x68], 0x141b19f72
        var target = aimCentre;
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
        // The spawn walked out from the caster's cell (0x141b332e0, 0x141b1a3c2).
        if (passable is not null) spawn = SpawnWalk(CellOf(origin), CellOf(spawn), target, spawn, passable);
        // A target between the caster and the spawn (0x141b1a3c7-0x141b1a5d8).
        int? between = null;
        if (s.CheckTargetsBetween && candidates is { Count: > 0 } && spawn != origin
            && Between(origin, spawn, (float)s.CandidateRadius * UnitsPerCell, candidates) is { } found)
        {
            between = found.Index;
            var p = CentreOf(found.Cell);
            Point moved;
            if (spawn == origin) moved = origin;                             // 0x14015ed50(S, O), 0x141b1a525
            else
            {
                var so = spawn - origin;
                var po = p - origin;
                float t = (po.Y * so.Y + po.X * so.X) / (so.X * so.X + so.Y * so.Y);   // 0x14010da00 / 0x14010dac0
                moved = 0f >= t ? origin : t >= 1f ? spawn : origin + so.Scale(t);
            }
            if (moved != target) spawn = moved;                              // 0x140155ab0(moved, A'), 0x141b1a5bd
        }
        // The target (0x141b1a5de-0x141b1a781): along the contact's direction as far as the aim was; else, for a skill
        // that cannot fire backwards whose spawn is farther from the caster than the aim, from the spawn along caster →
        // aim; else the aim. The caster's own cell centre stands for its position (+0x444; +0x158 only with +0x142 bit 13).
        if (!direction.IsZero) target = spawn + direction.Scale(d.Length / direction.Length);
        else if (s.CannotFireBackwards)
        {
            var toAim = aimCentre - origin;
            var toSpawn = spawn - origin;
            if (toSpawn.X * toSpawn.X + toSpawn.Y * toSpawn.Y > toAim.X * toAim.X + toAim.Y * toAim.Y)
                target = spawn + toAim.Scale(d.Length / toAim.Length);
        }
        target += maintain;
        return new(origin, spawn, target) { AimCell = aim, Between = between };
    }

    /// <summary>
    /// The spawn after the client walks the line from the caster's cell to the spawn's cell (0x141b332e0, a Bresenham
    /// walk: the longer axis one cell a step, an error term starting at −steps / 2): each cell the projectile layer lets
    /// through (0x141d1af50 with layer 1, a value ≥ 1; the server's walk map stands in) moves the spawn to that cell's
    /// centre, unless the centre is the aim <paramref name="aim"/> itself; the first refused cell, or the aim's, ends the
    /// walk. So a projectile starts in its own cell's centre, or before the first wall between the caster and its hand.
    /// </summary>
    public static Point SpawnWalk((int X, int Y) from, (int X, int Y) to, Point aim, Point spawn, Func<int, int, bool> passable)
    {
        int adx = Math.Abs(to.X - from.X), ady = Math.Abs(to.Y - from.Y);
        bool yMajor = ady > adx;
        int major = yMajor ? from.Y : from.X, majorEnd = yMajor ? to.Y : to.X;
        int minor = yMajor ? from.X : from.Y, minorEnd = yMajor ? to.X : to.Y;
        int span = Math.Abs(majorEnd - major), minorSpan = Math.Abs(minorEnd - minor);
        int minorStep = minor < minorEnd ? 1 : minor > minorEnd ? -1 : 0;
        int majorStep = major < majorEnd ? 1 : -1;
        int stop = majorEnd + majorStep;
        int error = -(span / 2);
        while (major != stop)
        {
            var cell = yMajor ? (minor, major) : (major, minor);
            if (!passable(cell.Item1, cell.Item2)) break;
            var centre = CentreOf(cell);
            if (centre == aim) break;
            spawn = centre;
            major += majorStep;
            int e = minorSpan + error;
            if (e > 0) { error = e - span; minor += minorStep; }
            else error = e;
        }
        return spawn;
    }

    // A convex quadrilateral's extent on the x and y axes and on two others (0x141535550: 0x1401528a0 min, 0x1401528b0
    // max, 0x14010da00 the projections).
    private readonly record struct Extent(float MinX, float MinY, float MaxX, float MaxY, float MinU, float MinP, float MaxU, float MaxP)
    {
        public static Extent Of(ReadOnlySpan<Point> corners, Point u, Point p)
        {
            float minX = float.MaxValue, minY = float.MaxValue, maxX = -float.MaxValue, maxY = -float.MaxValue;
            float minU = float.MaxValue, minP = float.MaxValue, maxU = -float.MaxValue, maxP = -float.MaxValue;
            foreach (var c in corners)
            {
                minX = MathF.Min(minX, c.X); minY = MathF.Min(minY, c.Y);
                maxX = MathF.Max(maxX, c.X); maxY = MathF.Max(maxY, c.Y);
                float du = u.Y * c.Y + u.X * c.X, dp = p.Y * c.Y + p.X * c.X;
                minU = MathF.Min(minU, du); minP = MathF.Min(minP, dp);
                maxU = MathF.Max(maxU, du); maxP = MathF.Max(maxP, dp);
            }
            return new(minX, minY, maxX, maxY, minU, minP, maxU, maxP);
        }

        // 0x141b33ac6-0x141b33b39: overlapping on all four axes (each comparison inclusive).
        public bool Overlaps(Extent o) =>
            MaxX >= o.MinX && MaxY >= o.MinY && o.MaxX >= MinX && o.MaxY >= MinY
            && MaxU >= o.MinU && MaxP >= o.MinP && o.MaxU >= MinU && o.MaxP >= MinP;
    }

    /// <summary>
    /// The target between the caster and a projectile's spawn (check_for_targets_between_initiator_and_projectile_source;
    /// 0x141b33520 with the filter 0x1419a6ac0 → 0x1419a72c0): in cells (world × 0.092), a corridor from
    /// <paramref name="origin"/> to <paramref name="spawn"/> as wide as <paramref name="width"/> (world units: the
    /// Projectiles row's CollisionCandidateRadius × 250/23), and each candidate an axis-aligned square of half side its
    /// targeting size round its cell (0x141b33940: not the cell's centre); the two overlap on the x, y, along and across
    /// axes. Of those that do, the one whose cell is nearest the caster's (squared, from trunc(origin × 0.092)) wins; a tie
    /// keeps the first in the client's grid order (23-cell tiles by rows, here by index within a tile, which the server
    /// cannot know). Null when nothing is found or the spawn is at the caster.
    /// </summary>
    public static Candidate? Between(Point origin, Point spawn, float width, IReadOnlyList<Candidate> candidates)
    {
        if (origin == spawn) return null;                                    // 0x14015ed50
        float k = CellsPerUnit;
        var o = new Point(origin.X * k, origin.Y * k);
        var sp = new Point(spawn.X * k, spawn.Y * k);
        float w = width * k;
        var v = sp - o;
        if (MinimumCorridor >= v.Length) return null;                        // 0x143622824
        var u = v.Unit();
        var p = new Point(-u.Y, u.X);
        var half = p.Scale(0.5f).Scale(w);
        Span<Point> corridor = [o + half, o - half, sp - half, sp + half];
        var lane = Extent.Of(corridor, u, p);
        var oc = ((int)o.X, (int)o.Y);                                       // cvttss2si, 0x141b33810
        Candidate? best = null;
        uint bestD = uint.MaxValue;
        foreach (var c in candidates.OrderBy(c => c.Cell.Y / 23).ThenBy(c => c.Cell.X / 23).ThenBy(c => c.Index))
        {
            float s = (float)(sbyte)c.TargetingSize;
            var e = new Point(c.Cell.X, c.Cell.Y);
            Span<Point> square = [e + new Point(s, s), e + new Point(-s, s), e + new Point(-s, -s), e + new Point(s, -s)];
            if (!lane.Overlaps(Extent.Of(square, u, p))) continue;
            int dx = c.Cell.X - oc.Item1, dy = c.Cell.Y - oc.Item2;
            uint d2 = unchecked((uint)(dx * dx + dy * dy));
            if (d2 < bestD) (best, bestD) = (c, d2);
        }
        return best;
    }

    /// <summary>The least corridor length (cells, 0x143622824: 0.0001).</summary>
    public static readonly float MinimumCorridor = BitConverter.Int32BitsToSingle(0x38d1b717);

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
