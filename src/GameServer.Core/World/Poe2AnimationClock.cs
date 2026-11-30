namespace GameServer.Core.World;

/// <summary>
/// The PoE2 client's animation clock, read from PathOfExileSteam.exe (Steam build 26744644; PORTING-POE2.md, "Hit timing
/// from animation data"). Every rule here is the client's own; the data comes from data/poe2/animation-clips.json
/// (scripts/re/poe2/animation_clips.py).
/// </summary>
public static class Poe2AnimationClock
{
    /// <summary>
    /// The ACT pool entry the client plays: the selector 0x141e64460 (with a requested duration) / 0x141e63e00 (without)
    /// seeds the generator with the animation request's +8 (the action's u16 sequence, action+0x122, plus its use counter
    /// action+0x398, 0x141994d71), or the Actor's own counter +0x2b2 when that is 0, then walks the pool in ACT order:
    /// an entry is skipped by its min/max_duration (flags 4 / 8, +0x20 / +0x24: skipped when min &gt; duration or duration
    /// &gt;= max) and min/max_speed (flags 1 / 2, +0x18 / +0x1c: skipped when min &gt; speed or speed &gt;= max, speed =
    /// clip length / duration), a weight of 0 is skipped, and the rest is the reservoir: total += weight, the entry is
    /// taken when Uniform(total) &lt; weight (0x1404eec00; a total that wraps to 0 draws a raw word, 0x1404eeb30).
    /// Returns -1 when no entry passes.
    /// </summary>
    public static int Select(uint seed, IReadOnlyList<(uint Weight, bool Allowed)> entries)
    {
        var random = new Random(seed);
        uint total = 0;
        int selected = -1;
        for (int i = 0; i < entries.Count; i++)
        {
            var (weight, allowed) = entries[i];
            if (!allowed || weight == 0) continue;
            total = unchecked(total + weight);
            uint draw = total == 0 ? random.NextUInt() : random.Uniform(total);
            if (draw < weight) selected = i;
        }
        return selected;
    }

    /// <summary>
    /// The client's animation-choice generator: seeded by 0x1421b71f0 (state [seed, 0x8f7011ee, 0xfc78ff1f, 0x3793fdff],
    /// seven init steps with 0x6c078965, then eight transitions), drawn by 0x1404eeb30 (a raw word) and 0x1404eec00 (a
    /// bounded draw that rejects the top remainder and does not advance for a bound of 1). The same algorithm as PoE1's
    /// 0x141e9fa80 family (src/GameServer.Gateway/AnimationVariantSelector.cs), checked instruction by instruction.
    /// </summary>
    public struct Random
    {
        const uint Mat1 = 0x8f7011ee, Mat2 = 0xfc78ff1f, Tmat = 0x3793fdff;
        uint _s0, _s1, _s2, _s3;

        public Random(uint seed)
        {
            Span<uint> state = [seed, Mat1, Mat2, Tmat];
            for (uint i = 1; i < 8; i++)
                state[(int)(i & 3)] ^= unchecked(i + 0x6c078965 * (state[(int)((i - 1) & 3)] ^ (state[(int)((i - 1) & 3)] >> 30)));
            (_s0, _s1, _s2, _s3) = (state[0], state[1], state[2], state[3]);
            for (int i = 0; i < 8; i++) Next();
        }

        void Next()
        {
            uint x = (_s0 & 0x7fffffff) ^ _s1 ^ _s2;
            uint y = _s3 ^ (_s3 << 1);
            uint z = x ^ (x >> 1) ^ y;
            bool odd = (z & 1) != 0;
            (_s0, _s1, _s2, _s3) = (_s1, _s2 ^ (odd ? Mat1 : 0), y ^ (z << 10) ^ (odd ? Mat2 : 0), z);
        }

        public uint NextUInt()
        {
            Next();
            uint t = unchecked(_s0 + (_s2 >> 8));
            return _s3 ^ t ^ ((t & 1) != 0 ? Tmat : 0);
        }

        public uint Uniform(uint bound)
        {
            if (bound <= 1) return 0;
            uint quotient = uint.MaxValue / bound, remainder = uint.MaxValue % bound;
            while (true)
            {
                uint value = NextUInt();
                if (value / bound < quotient || remainder == bound - 1) return value % bound;
            }
        }
    }

    /// <summary>The Animation.dat rows the Actor clamps to natural speed whatever slow_animations_go_to_idle says: TakeHit
    /// (5) and TakeHitForward..Right (0x92..0x95), 0x141e66400.</summary>
    public static bool AlwaysClamped(int animationRow) => animationRow == 5 || animationRow is >= 0x92 and <= 0x95;

    /// <summary>
    /// When a clip event plays, in seconds after the clip starts, for a clip of <paramref name="lengthMs"/> requested to
    /// last <paramref name="periodSeconds"/> (the rate before the Actor's action speed, which multiplies progress apart:
    /// <see cref="ActionClock"/>). The Actor's setup 0x141e66040 plays the clip at length / period; below 1 it clamps to
    /// natural speed when <paramref name="clamped"/> (slow_animations_go_to_idle and the Animation row's second bool unset,
    /// or <see cref="AlwaysClamped"/>). The SlowAnimationHandler 0x141b8d9b0 (slow_begin / slow_end found by 0x141b8d600)
    /// with budget B (the ACT attack_time, else the length), span S and E = B·S/L: T &lt;= B plays linearly; otherwise the
    /// span plays over P = min(max_slow_time or 8·E, T − B + E) and the rest at (L − S) / (T − P), 1 when clamped.
    /// Null when the inputs cannot be timed.
    /// </summary>
    public static double? EventSeconds(int lengthMs, int eventMs, double periodSeconds, bool clamped,
        int? slowBeginMs = null, int? slowEndMs = null, double? budgetSeconds = null, double? maxSlowSeconds = null)
    {
        if (lengthMs <= 0 || !double.IsFinite(periodSeconds) || periodSeconds <= 0) return null;
        double length = lengthMs / 1000d, at = Math.Clamp(eventMs, 0, lengthMs) / 1000d;
        bool idle = clamped && periodSeconds > length;
        if (slowBeginMs is not { } b || slowEndMs is not { } e || e <= b || b < 0 || e > lengthMs)
            return idle ? at : at * periodSeconds / length;
        double budget = budgetSeconds is > 0 ? budgetSeconds.Value : length;
        if (periodSeconds <= budget) return at * periodSeconds / length;
        double begin = b / 1000d, span = (e - b) / 1000d, budgeted = budget * span / length;
        double played = Math.Min(maxSlowSeconds is > 0 ? maxSlowSeconds.Value : 8 * budgeted, periodSeconds - budget + budgeted);
        double inside = Math.Clamp(at - begin, 0, span), outside = at - inside;
        return inside * played / span + (idle ? outside : length > span ? outside * (periodSeconds - played) / (length - span) : 0);
    }

    /// <summary>The world units per grid cell the melee code converts with (0.092 = 1 / 10.87 at 0x141a2ede8).</summary>
    public const double CellsPerUnit = 0.092;

    /// <summary>
    /// Why the server cannot time a damage pattern, or null when <see cref="SweepProgress"/> ports it. The swing driver
    /// 0x141a1ade0 dispatches on the pattern's shape (+0): 2 Circle → 0x141a1c290 → PushSwingCircle 0x141a2eaa0, 0 Cone and
    /// 3 Hourglass → 0x141a1b490 → 0x141a1b5d0 (geometry 0x141a19ad0), 1 Rectangle → 0x141a1bbb0, 4 Crescent → 0x141a1c350;
    /// the direction is pattern +0xb0 (1 Left, 2 Right, else Forward).
    /// </summary>
    public static string? Unported(Poe2AnimationClips.Pattern p) => p switch
    {
        { Angle: <= 0, Shape: "Circle" or "Cone" } => $"{p.Shape} with no angle",
        { Shape: "Circle", Direction: "Left" or "Right" } => null,
        { Shape: "Cone", Direction: "Left" or "Right", Width: 0 } => null,
        // 0x141a19ad0: m = min(width·0.092, R·sin(angle/2) − 1), R' = R / (1 − m / (R·sin(angle/2))), the apex moved back by
        // R' − R: it needs the range R.
        { Shape: "Cone", Direction: "Left" or "Right" } =>
            "Cone with a width (its apex moves back by the melee range R, 0x141a19ad0; R is 0x141a18e60, not ported)",
        // Forward: a Cone covers its whole sector from its first call (0x141a1b6db), a Circle grows its ring to R·p
        // (0x141a2f018), a Rectangle its segment to R·p forward (0x141a1bd28): all need the range R (0x141a18e60).
        { Direction: "Forward" } => $"{p.Shape}/Forward (it reaches by the melee range R, 0x141a18e60: not ported)",
        { Shape: "Rectangle" } => $"Rectangle/{p.Direction} (its segment test 0x141a2e480 is not read)",
        _ => $"{p.Shape}/{p.Direction} is not ported",
    };

    /// <summary>
    /// The sweep progress (0..1) at which a Circle or Cone damage pattern swinging Left or Right reaches a target, or null
    /// when its sweep never covers the target's bearing or the pattern is <see cref="Unported"/>. Both measure angles as
    /// π − atan2(dx, dy) (0x142c54b08 is atan2f) of the actor's facing (the swing state's +0x18/+0x1c); the centre angle is
    /// c = rotation (+0xc4) + that facing angle b. Each call sweeps [c − h + 2h·p0, c − h + 2h·p1] Left and
    /// [c + h − 2h·p1, c + h − 2h·p0] Right, h = angle (+0x28) / 2 (0x141a2ed64 / 0x141a2eda2, 0x141a1b7ba / 0x141a1b7fa),
    /// so the target is reached at the progress p where its bearing enters the swept arc. The hit test (0x141a33ca0 for
    /// the plain arc, 0x141a3d470 for the x_axis_scale ellipse) keeps an entity whose integer offset d from the centre has
    /// min(d·n1, d·n2) ≥ 0, n1, n2 the arc's edge normals (max for an arc over π): a bearing test, the radius only gating.
    /// The centre (R(θ) the rotation x' = x cos θ − y sin θ, y' = x sin θ + y cos θ, 0x140225680 sin, 0x140225670 cos):
    /// - Circle (0x141a2eaa0): the actor's cell + trunc(0.092 × (R(c)·offset + R(b)·local_offset) × scale) per axis
    ///   (0x141a2ede0: offset +0xbc rotated by c, local_offset +0xb4 by b, 0.092 at 0x143622a04).
    /// - Cone (0x141a19ad0, width 0): the apex P = the actor's cell + R(c)·(0.092·scale·offset) + R(b)·(0.092·scale·
    ///   local_offset), rounded per axis as floor(x + 0.5) (0x1405258b0) for the test's centre (0x141a1b953).
    /// A mirrored actor (+0x1e4 &amp; 0x10) uses 2π − rotation, negates the offsets' x and swaps the directions; the
    /// server's monsters are not mirrored. The scale is the action's +0x588 (0x141a18e21).
    /// </summary>
    public static double? SweepProgress(Poe2AnimationClips.Pattern p, (double X, double Y) facing, (double X, double Y) target,
        double scale = 1)
    {
        if (Unported(p) is not null) return null;
        if (facing.X == 0 && facing.Y == 0) facing = target;
        double baseAngle = Math.PI - Math.Atan2(facing.X, facing.Y), centre = p.Rotation + baseAngle;
        var (ox, oy) = Rotate(p.Offset[0] * scale, p.Offset[1] * scale, centre);
        var (lx, ly) = Rotate(p.LocalOffset[0] * scale, p.LocalOffset[1] * scale, baseAngle);
        double cx, cy;
        if (p.Shape == "Circle")
            (cx, cy) = (Math.Truncate((ox + lx) * CellsPerUnit), Math.Truncate((oy + ly) * CellsPerUnit));
        else
            (cx, cy) = (Math.Floor((ox + lx) * CellsPerUnit + 0.5), Math.Floor((oy + ly) * CellsPerUnit + 0.5));
        double tx = target.X - cx, ty = target.Y - cy;
        if (tx == 0 && ty == 0) return 0;
        double bearing = Math.PI - Math.Atan2(tx, ty), half = p.Angle / 2;
        double from = p.Direction == "Left" ? Wrap(bearing - (centre - half)) : Wrap(centre + half - bearing);
        double progress = from / p.Angle;
        return progress <= 1 ? progress : null;
    }

    static (double X, double Y) Rotate(double x, double y, double a) =>
        (x * Math.Cos(a) - y * Math.Sin(a), x * Math.Sin(a) + y * Math.Cos(a));

    static double Wrap(double a)
    {
        a %= Math.Tau;
        return a < 0 ? a + Math.Tau : a;
    }

    /// <summary>
    /// The clip fraction at which a pattern's sweep reaches <paramref name="progress"/>: its key_frames
    /// [[clip fraction, progress], ...] (their times reach 1.0 at most over the data: fractions of the clip), taken as
    /// linear between frames. The driver 0x141a1ade0 is handed the progress already interpolated; the interpolating caller
    /// (an interface slot, vtable 0x1431e9648 +8) was not located, so the linear rule is the data's, not the code's.
    /// </summary>
    public static double? FractionAt(IReadOnlyList<double[]> keys, double progress)
    {
        if (keys.Count == 0) return null;
        if (progress <= keys[0][1]) return keys[0][0];
        for (int k = 1; k < keys.Count; k++)
        {
            double t0 = keys[k - 1][0], p0 = keys[k - 1][1], t1 = keys[k][0], p1 = keys[k][1];
            if (progress <= p1)
                return p1 > p0 ? t0 + (progress - p0) / (p1 - p0) * (t1 - t0) : t1;
        }
        return null;
    }
}

/// <summary>
/// Elapsed action time at a piecewise constant rate (the Actor body's +0x1f8 progress factor from
/// virtual_action_speed_+%, PoE1 0x141ea3840; a ported copy of src/GameServer.Gateway's ActionTimeClock). Settle at each
/// rate change; a rate of 0 (a freeze) suspends progress.
/// </summary>
public sealed class ActionClock(double startedAt, double rate)
{
    double _settledAt = startedAt, _elapsed;
    public double Rate { get; private set; } = Math.Max(0, rate);

    public double Elapsed(double now) => _elapsed + Math.Max(0, now - _settledAt) * Rate;

    public void SetRate(double now, double rate)
    {
        rate = Math.Max(0, rate);
        if (rate == Rate) return;
        _elapsed = Elapsed(now);
        _settledAt = Math.Max(_settledAt, now);
        Rate = rate;
    }

    /// <summary>Moves the clock on by a pause: no progress is made during it.</summary>
    public void Shift(double seconds) => _settledAt += seconds;

    /// <summary>When the elapsed time reaches <paramref name="target"/> at the current rate (infinity while stopped).</summary>
    public double Deadline(double target) => target <= _elapsed ? _settledAt
        : Rate > 0 ? _settledAt + (target - _elapsed) / Rate : double.PositiveInfinity;
}
