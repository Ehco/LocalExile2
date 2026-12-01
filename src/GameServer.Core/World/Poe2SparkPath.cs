namespace GameServer.Core.World;

/// <summary>
/// The path of one of Spark's sparks as the client flies it (Steam build 26744644), so the server strikes what the
/// client draws. Spark's action class is ActionTypes 0x7859 (constructor 0x141bdc680, vtable 0x14347c410; live, the
/// current action of every Spark hit had id 0x7859). Every spark is its own detached clone of the cast (0x141b2ba50 /
/// 0x141b2af90: the cast's counter 0x14142b780 gives 2, 3, 4 … in firing order, 0x141987cd0 stores it at +0x124).
/// <para><b>The random source</b> is a <see cref="Poe2TinyMt"/> at the clone's +0x698, seeded in the spark's start
/// (vtable +0x8c8, 0x141bdd570, at 0x141bdd638) from four words the server knows: the action sequence (+0x122, the
/// 0x1c8's u16: 0xffff for the server's actions), the clone index (+0x124), the action's remaining repeats (+0x398:
/// spell_repeat_count for a spell, 0x141a47f50; 0 without a repeat support) and the caster's object id. Nothing else
/// feeds it: no seed in any message, no client clock. So given the spawn cell and the aim the server draws the same
/// path.</para>
/// <para><b>The start</b> (0x141bdd570): the duration (+0x6ac) = Uniform(d − x, d + x) with d = skill_effect_duration /
/// 1000 and x = min(spark_random_duration_%, 100) × d / 100 (a draw even at x = 0); the first leg (0x141bddf50) =
/// Uniform(10, 15) cells, at most spark_pathing_width_bounds when that is over 4, straight at the aim (the aim vector
/// scaled and rounded, 0x14016cb70; (1, 0) when the aim is the spawn cell); the heading (+0x6b0) and base heading
/// (+0x6c8) = atan2 of the aim; the corridor (+0x6dc → +0x6d4) = the spawn ∓ 500 cells along the aim (0x14016cc10);
/// the leg's speed (+0x6b8) = Uniform(0.8, 1.2) × the projectile speed.</para>
/// <para><b>Each next leg</b> (on arrival, vtable +0x840 → 0x141bdccc0 → 0x141bdcd50, always mode 0): a new heading
/// (0x141bdd9f0, below), a length (0x141bddf50 again), the leg (trunc(cos h × len), trunc(sin h × len)); when the
/// leg's end is at least spark_pathing_width_bounds from the corridor's axis (0x1421a6830), it is cut to
/// min(len − overshoot, 1) cells; then Uniform(0.8, 1.2) × speed.</para>
/// <para><b>The heading</b> (0x141bdd9f0, the path stays within the corridor): the turn limits ±90°
/// (spark_projectile_absolute_angle_override_deg when set); when the spark is within 0.5 (+0x6e4) of the corridor's
/// edge, the heading is reset to the base ∓ 50° towards the axis and the turn is limited to that side; the turn is
/// drawn from a split of the ±30° / ±60° bands round the heading weighted by how far the heading is from the limits
/// (port below), without a corridor Uniform(−45°, 45°). spark_chance_to_force_alternate_angle_side_% flips the turn
/// when it would turn the same way as the sum of the earlier turns (+0x6e9, kept for skill_behaviour_variation 5:
/// Spark's GrantedEffects SkillID is 5).</para>
/// <para><b>The end</b> (vtable +0x1c0, 0x141bddff0, every frame): after the duration, or once the spark is more than
/// 150 cells (0x57e4 = 150²) from where it started. The same update clears the spark's own hit list (+0x570) every
/// spark_min_time_between_target_clearing_ms (660; 100 ms for variations 1, 2 and 4), so a spark that goes on after a
/// hit can strike the same monster again.</para>
/// <para>Not derived here: the cell the spark spawns at (the cast's contact position, a bone, Spark has
/// projectile_uses_contact_position), the fan of several sparks (0x141b359d0 / 0x141b15b40: the step between sparks
/// is atan(a × (1 + spread%) / distance) clamped to 120° / (n − 1), with a the caster's Actor component +0x1e8, not
/// read yet), what the movement does at a wall (the client's leg ends where the projectile stops; the arrival
/// callback is the same) and frame timing (a leg ends on the frame that reaches it).</para>
/// </summary>
public static class Poe2SparkPath
{
    /// <summary>One straight leg: from a cell to a cell, leaving at <see cref="Start"/> and arriving at
    /// <see cref="End"/> seconds after the spawn.</summary>
    public readonly record struct Leg((int X, int Y) From, (int X, int Y) To, double Start, double End);

    /// <summary>The spark-specific values of the skill (GrantedEffectStatSets / the gem level; 0 when absent).</summary>
    public sealed record Stats(int DurationMs, int PathingWidthBounds, int RandomDurationPercent = 0,
        int AlternateSideChancePercent = 0, int AbsoluteAngleOverrideDegrees = 0, int BehaviourVariation = 5);

    /// <summary>The seed words of one spark (0x141bdd638): the action sequence, the clone index, the repeats left, the
    /// caster's object id.</summary>
    public readonly record struct Seed(ushort Sequence, byte Index, uint Repeats, uint Owner)
    {
        public uint[] Key => [Sequence, Index, Repeats, Owner];
    }

    /// <summary>World units per cell (positions ×0.092 = 23/250 into cells, 0x141b29651).</summary>
    public const double UnitsPerCell = 250.0 / 23;

    /// <summary>How far (cells) a spark may get from where it started (0x141bde13e: squared distance over 0x57e4).</summary>
    public const int MaxDistanceCells = 150;

    /// <summary>Half the length of the corridor's axis (cells, ±500 at 0x141bdd901 / 0x141bdd925).</summary>
    public const float CorridorHalfLength = 500f;

    private const float HalfPi = 1.57079637f;                 // 0x3fc90fdb
    private const float TwoPi = 6.28318548f;                  // 0x40c90fdb
    private const float QuarterPi = 0.785398185f;             // 0x3f490fdb
    private static readonly float Deg = BitConverter.Int32BitsToSingle(0x3c8efa35);       // π/180
    private static readonly float Forty = BitConverter.Int32BitsToSingle(0x3f32b8c2);     // 40° in radians
    private const float EdgeMargin = 0.5f;                     // +0x6e4, set by the constructor

    /// <summary>A spark's flight: its legs in order, its duration (seconds) and the time it ends (the duration, or
    /// when it passes <see cref="MaxDistanceCells"/>).</summary>
    public sealed record Flight(IReadOnlyList<Leg> Legs, float Duration, double End);

    /// <summary>
    /// The legs of one spark from <paramref name="spawn"/> aimed at <paramref name="aim"/> (cells), at
    /// <paramref name="speed"/> world units per second. <paramref name="walkable"/> (optional) ends a leg early at the
    /// first cell the server's terrain says is blocked, the next leg starting there (not derived: see the class).
    /// </summary>
    public static Flight Fly(Seed seed, (int X, int Y) spawn, (int X, int Y) aim, float speed, Stats stats,
        Func<int, int, bool>? walkable = null)
    {
        var rng = new Poe2TinyMt(seed.Key);
        var s = new State(rng, stats);
        // The duration (0x141bdd67c-0x141bdd72f; +0x6ac starts at 0 in a fresh clone).
        float d = (float)stats.DurationMs / 1000f;
        int pct = Math.Min(stats.RandomDurationPercent, 100);
        float x = (float)pct * d / 100f;
        float duration = rng.Uniform(d - x, x + d);

        var pos = spawn;
        float length = s.SegmentLength();
        int dx = aim.X - pos.X, dy = aim.Y - pos.Y;
        if (dx * dx + dy * dy == 0) (dx, dy) = (1, 0);
        var leg = Scale(dx, dy, length / Length(dx, dy));
        var dest = (pos.X + leg.X, pos.Y + leg.Y);
        s.Heading = MathF.Atan2(dy, dx);
        s.Base = s.Heading;
        var a = Scale(dx, dy, NormalizeFactor(dx, dy, CorridorHalfLength));
        var b = Scale(dx, dy, NormalizeFactor(dx, dy, -CorridorHalfLength));
        s.AxisB = (pos.X + a.X, pos.Y + a.Y);
        s.AxisA = (pos.X + b.X, pos.Y + b.Y);
        s.Pathing = stats.PathingWidthBounds != 0;   // +0x6c4 (0x141bde372)
        float legSpeed = rng.Uniform(0.8f, 1.2f) * speed;

        var legs = new List<Leg>();
        double t = 0, end = duration;
        const int MaxLegs = 4096;
        while (t < duration && legs.Count < MaxLegs)
        {
            var to = Walk(pos, dest, walkable);
            double seconds = legSpeed > 0 ? Math.Sqrt(Sq(to.X - pos.X) + Sq(to.Y - pos.Y)) * UnitsPerCell / legSpeed : double.PositiveInfinity;
            var current = new Leg(pos, to, t, t + seconds);
            // The radial limit: the first point of the leg more than 150 cells from the start ends the flight.
            if (Beyond(current, spawn) is double past) { legs.Add(current); end = Math.Min(end, past); break; }
            legs.Add(current);
            t += seconds;
            pos = to;
            if (t >= duration) break;
            // The next leg (0x141bdcd50 with mode 0).
            s.Position = pos;
            float heading = s.ChooseHeading();
            length = s.SegmentLength();
            int lx = (int)(MathF.Cos(heading) * length), ly = (int)(MathF.Sin(heading) * length);
            if (s.Pathing)
            {
                float off = SegmentDistance((pos.X + lx, pos.Y + ly), s.AxisA, s.AxisB);
                float bounds = (float)stats.PathingWidthBounds;
                if (off >= bounds)
                {
                    float over = off - bounds;
                    float rest = length - over;
                    float f = 1f < rest ? 1f : rest;
                    (lx, ly) = Scale(lx, ly, NormalizeFactor(lx, ly, f));
                }
            }
            dest = (pos.X + lx, pos.Y + ly);
            legSpeed = rng.Uniform(0.8f, 1.2f) * speed;
        }
        return new Flight(legs, duration, end);
    }

    /// <summary>Where the spark is <paramref name="time"/> seconds after its spawn (on its legs; the last point once
    /// past them).</summary>
    public static (double X, double Y) At(Flight flight, double time)
    {
        var legs = flight.Legs;
        if (legs.Count == 0) return (0, 0);
        foreach (var leg in legs)
        {
            if (time > leg.End) continue;
            double span = leg.End - leg.Start, u = span > 0 ? Math.Clamp((time - leg.Start) / span, 0, 1) : 1;
            return (leg.From.X + (leg.To.X - leg.From.X) * u, leg.From.Y + (leg.To.Y - leg.From.Y) * u);
        }
        return (legs[^1].To.X, legs[^1].To.Y);
    }

    /// <summary>Where along the leg (seconds) the spark first gets more than <see cref="MaxDistanceCells"/> from
    /// <paramref name="start"/>, or null.</summary>
    private static double? Beyond(Leg leg, (int X, int Y) start)
    {
        double ax = leg.From.X - start.X, ay = leg.From.Y - start.Y, vx = leg.To.X - leg.From.X, vy = leg.To.Y - leg.From.Y;
        double r2 = (double)MaxDistanceCells * MaxDistanceCells;
        if (ax * ax + ay * ay > r2) return leg.Start;
        double qa = vx * vx + vy * vy;
        if (qa == 0) return null;
        double qb = 2 * (ax * vx + ay * vy), qc = ax * ax + ay * ay - r2;
        double disc = qb * qb - 4 * qa * qc;
        if (disc < 0) return null;
        double u = (-qb + Math.Sqrt(disc)) / (2 * qa);
        if (u < 0 || u > 1) return null;
        return leg.Start + u * (leg.End - leg.Start);
    }

    // A leg cut at the first blocked cell (half-cell steps), when the server knows the terrain.
    private static (int X, int Y) Walk((int X, int Y) from, (int X, int Y) to, Func<int, int, bool>? walkable)
    {
        if (walkable is null) return to;
        double vx = to.X - from.X, vy = to.Y - from.Y, len = Math.Sqrt(vx * vx + vy * vy);
        var last = from;
        for (double along = 0.5; along < len + 0.25; along += 0.5)
        {
            double u = Math.Min(1, along / len);
            int cx = (int)Math.Round(from.X + vx * u), cy = (int)Math.Round(from.Y + vy * u);
            if (!walkable(cx, cy)) return last;
            last = (cx, cy);
        }
        return to;
    }

    private static double Sq(double v) => v * v;

    /// <summary>The length of an integer vector (0x14016cb50): sqrt of the 32-bit sum of squares.</summary>
    public static float Length(int x, int y) => MathF.Sqrt((float)unchecked((uint)(x * x + y * y)));

    private static float NormalizeFactor(int x, int y, float length)
    {
        float l = Length(x, y);
        return l > 0f ? length / l : 0f;
    }

    /// <summary>An integer vector times a factor, each part floor(v × f + 0.5) (0x14016cb70 / 0x14016cc10).</summary>
    public static (int X, int Y) Scale(int x, int y, float f)
    {
        float sx = (float)x * f + 0.5f, sy = (float)y * f + 0.5f;
        return ((int)MathF.Floor(sx), (int)MathF.Floor(sy));
    }

    /// <summary>
    /// The distance (cells) from <paramref name="p"/> to the segment <paramref name="a"/>–<paramref name="b"/> as the
    /// client works it out (0x1421a6830: an exact squared distance num / den, the caller's sqrt(num / den)).
    /// </summary>
    public static float SegmentDistance((int X, int Y) p, (int X, int Y) a, (int X, int Y) b)
    {
        long num, den = 1;
        if (a.X == b.X)
        {
            var lo = a.Y <= b.Y ? a : b;
            var hi = a.Y <= b.Y ? b : a;
            if (p.Y < lo.Y) num = Sq2(p.X - lo.X, p.Y - lo.Y);
            else if (p.Y < hi.Y) num = (long)(p.X - lo.X) * (p.X - lo.X);
            else num = Sq2(p.X - hi.X, p.Y - hi.Y);
        }
        else
        {
            long bx = b.X - a.X, by = b.Y - a.Y, px = p.X - a.X, py = p.Y - a.Y;
            long len2 = bx * bx + by * by;
            long dot = px * bx + py * by;
            if (len2 < 0) dot = -dot;
            if (dot <= 0) num = Sq2(p.X - a.X, p.Y - a.Y);
            else if (dot >= Math.Abs(len2)) num = Sq2(p.X - b.X, p.Y - b.Y);
            else
            {
                long cross = by * px - bx * py;
                num = cross * cross;
                den = len2;
            }
        }
        float q = (float)num / (float)den;
        return MathF.Sqrt(q);
    }

    private static long Sq2(long x, long y) => x * x + y * y;

    // The clone's state the heading and leg code read and write.
    private sealed class State(Poe2TinyMt rng, Stats stats)
    {
        public float Heading;                 // +0x6b0
        public float Base;                    // +0x6c8
        public (int X, int Y) AxisA, AxisB;   // +0x6dc, +0x6d4
        public (int X, int Y) Position;       // the projectile's cell (Positioned +0x444)
        public bool Pathing;                  // +0x6c4
        public sbyte SideSum;                 // +0x6e9

        // 0x141bddf50: Uniform(10, 15), at most the pathing bounds when they are over 4.
        public float SegmentLength()
        {
            float sample = rng.Uniform(10f, 15f);
            float bounds = (float)stats.PathingWidthBounds;
            return bounds > 4f && bounds < sample ? bounds : sample;
        }

        // 0x141bdd9f0 with dl = 1 (not a wall: the only caller, 0x141bdcd50, always passes mode 0).
        public float ChooseHeading()
        {
            float hi = HalfPi, lo = -HalfPi;
            if (stats.AbsoluteAngleOverrideDegrees != 0)
            {
                float o = (float)stats.AbsoluteAngleOverrideDegrees;
                hi = o * Deg;
                lo = o * -Deg;
            }
            bool restricted = false;
            if (Pathing)
            {
                int ax = Position.X - AxisA.X, ay = Position.Y - AxisA.Y, bx = AxisB.X - AxisA.X, by = AxisB.Y - AxisA.Y;
                float off = SegmentDistance(Position, AxisA, AxisB);
                if (off >= (float)stats.PathingWidthBounds - EdgeMargin)
                {
                    if (unchecked(bx * ay - by * ax) < 0) { Heading = Base + hi - Forty; lo = 0f; }
                    else { Heading = Base + lo + Forty; hi = 0f; }
                    restricted = true;
                }
            }
            float rel = Heading - Base;
            float relN = MathF.Atan2(MathF.Sin(rel), MathF.Cos(rel));
            float turn;
            if (Pathing)
            {
                float hi2 = hi + TwoPi;
                int near = restricted ? 0 : 30, far = restricted ? 30 : 60;
                float a3 = (float)near * Deg;
                float x1 = relN - a3;
                float x3 = a3 + relN;
                float x2 = TwoPi - x1;
                float x0 = TwoPi - lo;
                x3 += TwoPi;
                x2 /= x0;
                x3 /= hi2;
                float x4 = 1f - x2;
                float w = (1f - x3) + x4;
                float u = rng.Uniform(0f, w);
                int sign = x4 > u ? -1 : 1;
                int r10 = sign * far, r9 = sign * 30;
                int e1 = (r10 < r9 ? far : 30) * sign;
                float from = Clamp((float)e1 * Deg + relN, lo, hi) - relN;
                int e2 = (r9 < r10 ? far : 30) * sign;
                float to = Clamp((float)e2 * Deg + relN, lo, hi) - relN;
                turn = rng.Uniform(from, to);
            }
            else turn = rng.Uniform(-QuarterPi, QuarterPi);

            if ((0f > turn && SideSum < 0) || (turn > 0f && SideSum > 0))
            {
                int chance = stats.AlternateSideChancePercent;
                if (chance != 0)
                {
                    int odds = Math.Abs((int)SideSum) * chance;
                    bool flip = odds > 100 || odds > rng.Range(0, 99);
                    if (flip) turn = -turn;
                }
            }
            sbyte side = turn < 0f ? (sbyte)-1 : turn > 0f ? (sbyte)1 : (sbyte)0;
            if (stats.BehaviourVariation == 4) SideSum = side;
            else if (stats.BehaviourVariation == 5) SideSum = unchecked((sbyte)(SideSum + side));
            float h = turn + Heading;
            while (0f > h) h += TwoPi;
            while (h > TwoPi) h -= TwoPi;
            Heading = h;
            return h;
        }

        // 0x1401533d0: the value, raised to lo when below it, lowered to hi when above it (both against the value).
        private static float Clamp(float v, float lo, float hi) => v > hi ? hi : v < lo ? lo : v;
    }
}
