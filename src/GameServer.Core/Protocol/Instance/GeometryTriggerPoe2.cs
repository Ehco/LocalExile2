namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// One of a GeometryTrigger row's two value generators (the angle's: row +0x4c type, +0x65 mirror, +0x54 count, +0xd2
/// growth, +0x58 step; the distance's: +0x50, +0x66, +0x6b, +0xd6, +0x6f), as the client's action copies them at its
/// start (0x141a0a6e0, into the action's +0x48c and +0x4a8) and runs them per wave (0x141a0cd50).
/// </summary>
public sealed record GeometryTriggerGenerator(int Type, bool Mirror, int Count, float Growth, int Step);

/// <summary>
/// A GeometryTrigger row (data/poe2/bosses.json "trigger", scripts/re/poe2/spawned_objects.py), read at the byte offsets
/// the client's GeometryTrigger action reads (Steam build 26744644; PORTING-POE2.md wave 76, "How Beira's skills reach
/// the client"): the part it triggers (<see cref="Effect"/>), its waves, the shape the trigger points are placed on and
/// when the waves fire. Distances are grid cells: the origin is a grid position (an entity's +0x444, the action's target
/// +0x150) and the offset is added unscaled (0x14016cc10).
/// </summary>
public sealed record GeometryTriggerData(int Row, int Effect, string? EffectId, int Waves, int DurationMs, int Shape, int Origin,
    int Outer, int Inner, int Arc, int Direction, int Turn, int Mode, GeometryTriggerGenerator Angle,
    GeometryTriggerGenerator Distance, float Exponent, int DelayMs, bool AddOuter, int Jitter, bool StatScaled,
    bool NoReachCheck, bool Retry, int[]? Offset, int RandomOffset, bool FollowsSpeed, int Ahead = 0)
{
    /// <summary>Whether <see cref="GeometryTriggerRun"/> places this row as the client does: the polar shapes (1, 2, 4:
    /// 0x141a0bbe0 sends them to the same branch) and the line (3, 0x141a0bc61), the origins 2 / 4 / 5 / 6 (6: <see
    /// cref="Ahead"/> cells in front of the caster, 0x141a0a943), the directions 3 / 4 / 12 and the caster's facing, the
    /// modes 1 to 3, and none of the features not decoded here (a random jitter +0x5c, a stat scaling +0x60 / +0xa4, the
    /// fixed or random origin offset +0xdb / +0xe3, the retrying placement +0xda, a duration that follows the caster's
    /// speed +0xe8).</summary>
    public bool Supported =>
        Shape is 1 or 2 or 3 or 4 && Origin is 2 or 4 or 5 or 6 && Mode is 1 or 2 or 3 && Waves > 0 && Jitter == 0 && !StatScaled
        && !Retry && RandomOffset == 0 && Offset is null or [0, 0] && !FollowsSpeed && Angle.Type is >= 1 and <= 4
        && Distance.Type is >= 1 and <= 4;

    /// <summary>
    /// When wave <paramref name="wave"/> fires, in seconds after the action's first contact event (the action's vtable
    /// +0x7b8, 0x141a0a3e0, by the row's mode +0x61). Mode 1 fires every wave at that contact; mode 2 detaches a clone of
    /// the action whose tick (0x141a0a570) fires the waves while ceil(elapsed / duration × waves) (0x14019fc50) is above
    /// the waves fired, so wave k fires at k × duration / waves (the first at once); mode 3 fires one wave per contact
    /// event (<see cref="WaveContact"/>).
    /// </summary>
    public double WaveSeconds(int wave) => Mode == 2 ? wave * DurationMs / 1000.0 / Waves : 0;

    /// <summary>The contact event (index) a wave fires at: the first for modes 1 and 2, the wave's own for mode 3.</summary>
    public int WaveContact(int wave) => Mode == 3 ? wave : 0;
}

/// <summary>
/// A TriggerBeam row (data/poe2/monster-skills.json "beam", scripts/re/poe2/spawned_objects.py): the client's class
/// "TriggerBeam" (creator 0x1413fa8c0, vtable 0x14329b180) moves the action's target location at its contact
/// (0x141b58350) to a random reachable point <paramref name="RelocateMin"/>…<paramref name="RelocateMax"/> cells from it
/// only when +0x39 is set, and draws its beam to the target object when +0x45 is set (<paramref name="TargetsObject"/>),
/// else to the target location (0x1414ec5b0).
/// </summary>
public sealed record TriggerBeamData(int Row, int RelocateMax, int RelocateMin, bool TargetsObject);

/// <summary>One type a SpawnObject row can create (a MiscObjects row): its .ot type path, the components the client
/// deserializes, its shared states and timers, its Animated .ao and that .ao's default clip with its length and contact
/// times (ms).</summary>
public sealed record SpawnedObjectType(string Id, string Type, string[]? Components = null, int[]? SharedStates = null,
    int SharedTimers = 0, string? Model = null, string? Clip = null, int? ClipMs = null, int[]? ContactMs = null);

/// <summary>
/// A SpawnObject row (data/poe2/bosses.json "spawn"): the placement reference (+0x24; SpawnObject::GetPlacementReference
/// 0x141afad50: 4 is the action's target location +0x150), the orientation (+0x40; 0x141afb070: 7 a random turn in
/// [0, 2π), the range 0x1404fd600 builds at 0x141afa78a), whether the server spawns (+0x4d = 2: the client's "may spawn"
/// slot 0x141afa320 refuses it while its client flag 0x1445e25c5 is set; every row of build 26744644 has 2) and the
/// MiscObjects types (one is picked: 0x141afa410 weighs them by the row's +0x14 list, empty here, so evenly).
/// </summary>
public sealed record SpawnObjectData(int Row, int Placement, int Orientation, bool ServerSpawns, SpawnedObjectType[] Objects);

/// <summary>
/// The trigger points of one use of a GeometryTrigger skill, placed as the client's action places them (0x141a0af20 per
/// wave, 0x141a0cd50 per generator, 0x141a0bbe0 per point). The server's random stands in for the client's seeded one
/// (0x1419a7c20 from the action's sequence, its owner's id and the wave): for the rows built here the client draws
/// nothing at the points (their GroundMarker list +0x73 is empty, so the marker slot 0x1414721d0 returns at once), so
/// only the server's points matter, and they follow the same distributions.
/// </summary>
public sealed class GeometryTriggerRun
{
    readonly GeometryTriggerData _d;
    readonly Random _random;
    readonly (int X, int Y) _origin;
    readonly (double X, double Y) _unit;
    // The direction as the client keeps it (+0x464, an integer vector): the line shape scales it (0x14016cc10).
    readonly (int X, int Y) _direction;
    double _anglePrevious, _distancePrevious;

    /// <param name="caster">The caster's cell.</param>
    /// <param name="target">The action's target location (+0x150).</param>
    /// <param name="facing">The caster's facing (the direction's default, +0x464 before the row's direction mode).</param>
    public GeometryTriggerRun(GeometryTriggerData data, (int X, int Y) caster, (int X, int Y) target, (double X, double Y) facing,
        Random random)
    {
        _d = data;
        _random = random;
        // The origin (+0x45c, 0x141a0a7e0's table at 0x141a0aef0 on row +0x30 − 2): 2 the caster's cell (0x141a0a9ad),
        // 4 the target location (0x141a0a933), 5 the target object's cell, else that location (0x141a0a8fa: the server's
        // boss actions name no target object), 6 a point Ahead cells along the caster's facing (0x141a0a943).
        _origin = data.Origin switch
        {
            2 => caster,
            6 => Ahead(caster, facing, data.Ahead),
            _ => target,
        };
        // The direction (+0x464, row +0x44): 3 target − origin, 4 target − caster (kept when they are equal), 12 caster −
        // origin; otherwise the caster's facing, which 0x141a0ab1a stored first.
        (double X, double Y) v = data.Direction switch
        {
            3 => (target.X - _origin.X, target.Y - _origin.Y),
            4 => (target.X - caster.X, target.Y - caster.Y),
            12 => (caster.X - _origin.X, caster.Y - _origin.Y),
            _ => (0, 0),
        };
        // The facing's default (0x141a0ab1a): the facing × 10.869565 × 100 × 0.092, each floored: a 100-cell vector.
        _direction = v.X == 0 && v.Y == 0 ? Scaled(facing, 100) : ((int)v.X, (int)v.Y);
        if (v.X == 0 && v.Y == 0) v = facing;
        double length = Math.Sqrt(v.X * v.X + v.Y * v.Y);
        _unit = length > 0 ? (v.X / length, v.Y / length) : (0, 0);
        // Row +0x48 turns it (degrees, 0x141a0ad96; the integer vector each component rounded, 0x1405258b0).
        if (data.Turn != 0)
        {
            double r = data.Turn * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
            _unit = (_unit.X * c - _unit.Y * s, _unit.Y * c + _unit.X * s);
            _direction = ((int)Math.Floor(_direction.X * c - _direction.Y * s + 0.5), (int)Math.Floor(_direction.Y * c + _direction.X * s + 0.5));
        }
    }

    // A facing (the server's: towards the target) as the client's unit vector times `cells`, each component floored as
    // 0x141df2f10 does it in single precision: × 10.869565 (world units per cell), × cells, × 0.092.
    static (int X, int Y) Scaled((double X, double Y) facing, int cells)
    {
        double length = Math.Sqrt(facing.X * facing.X + facing.Y * facing.Y);
        if (length == 0) return (0, 0);
        float ux = (float)(facing.X / length), uy = (float)(facing.Y / length);
        static int Component(float u, int cells) => (int)MathF.Floor(u * 10.869565f * cells * 0.092f);
        return (Component(ux, cells), Component(uy, cells));
    }

    // Origin 6 (0x141a0a943 → 0x14016d170): the caster's cell plus its facing scaled to `cells` (the row's +0x40; the
    // action's stat 0x266d, vtable +0x530, would negate it: no monster skill here sets it).
    static (int X, int Y) Ahead((int X, int Y) caster, (double X, double Y) facing, int cells)
    {
        var d = Scaled(facing, cells);
        return (caster.X + d.X, caster.Y + d.Y);
    }

    public (int X, int Y) Origin => _origin;

    /// <summary>The arc the angle values span (+0x488, degrees): row +0x3c, 360 when it is 0 (0x141a0ae84); for the line
    /// (shape 3) its width in cells, the row's inner (+0x38, 0x141a0ae3e).</summary>
    public double ArcDegrees => _d.Shape == 3 ? _d.Inner : _d.Arc != 0 ? _d.Arc : 360;

    /// <summary>The distance values' span (+0x4a4): outer − inner for the polar shapes (0x141a0aeb9), the outer (+0x34,
    /// the line's length) for the line (0x141a0ae6f).</summary>
    public double SpanCells => _d.Shape == 3 ? _d.Outer : _d.Outer - _d.Inner;

    /// <summary>The trigger points of wave <paramref name="wave"/>: every pair of an angle value and a distance value
    /// (0x141a0af20 runs the two generators, then 0x141a0bbe0 on each pair).</summary>
    public IReadOnlyList<(int X, int Y)> Wave(int wave)
    {
        var angles = Values(_d.Angle, wave, ArcDegrees, ref _anglePrevious);
        var distances = Values(_d.Distance, wave, SpanCells, ref _distancePrevious);
        var points = new List<(int X, int Y)>(angles.Count * distances.Count);
        foreach (double a in angles)
            foreach (double b in distances)
                points.Add(Point(a, b));
        return points;
    }

    /// <summary>
    /// One generator's values for a wave (0x141a0cd50): t = wave / waves, an offset of wave × step / extent (the step in
    /// degrees for the angle, cells for the distance), and max(1, trunc(wave × growth) + max(1, count)) values. Type 4
    /// spreads them evenly ((i + ½) / n), type 2 gives t, type 3 1 − t, each mirrored into a pair round ½ when the flag is
    /// set; type 1 is a random walk on [0, 1): the first value of the first wave uniform, then each the previous one
    /// moved by ±½ × u^0.4 (u uniform, the sign a coin: 0x1404ff0d0) and wrapped (fmod 1).
    /// </summary>
    List<double> Values(GeometryTriggerGenerator g, int wave, double extent, ref double previous)
    {
        double t = (double)wave / _d.Waves, offset = extent != 0 ? wave * g.Step / extent : 0;
        int n = Math.Max(1, (int)(wave * g.Growth) + Math.Max(1, g.Count));
        var values = new List<double>();
        switch (g.Type)
        {
            case 4:
                for (int i = 0; i < n; i++)
                {
                    double v = (i + 0.5) / n;
                    if (g.Mirror) { values.Add(v * 0.5 + offset); values.Add(1 - v * 0.5 - offset); }
                    else values.Add(v + offset);
                }
                break;
            case 3:
                if (g.Mirror) { values.Add(t * 0.5 + offset); values.Add(1 - t * 0.5 - offset); }
                else values.Add(1 - t - offset);
                break;
            case 2:
                if (g.Mirror) { values.Add(0.5 + t * 0.5 + offset); values.Add(0.5 - t * 0.5 - offset); }
                else values.Add(t + offset);
                break;
            case 1:
                for (int i = 0; i < n; i++)
                {
                    if (wave == 0 && i == 0) previous = _random.NextDouble();
                    else
                    {
                        double sign = _random.Next(2) != 0 ? 0.5 : -0.5;
                        double step = Math.Pow(_random.NextDouble(), 0.4) * sign;
                        previous = (previous + 1 + step) % 1.0;
                    }
                    values.Add(previous);
                }
                break;
        }
        return values;
    }

    /// <summary>
    /// The point of an angle value <paramref name="a"/> and a distance value <paramref name="b"/> on a polar shape
    /// (0x141a0bbe0 → 0x141a0bde4): the distance inner + b × span (exponent 0 or 1), else b^(1/e) × outer (inner 0) or
    /// (inner^e + b (outer^e − inner^e))^(1/e), plus outer when row +0x87 is clear; along the direction, turned by
    /// (a − ½) × the arc, from the origin, rounded half up (0x1405258b0).
    /// </summary>
    (int X, int Y) Point(double a, double b) => _d.Shape == 3 ? LinePoint(a, b) : PolarPoint(a, b);

    /// <summary>
    /// The point of an angle value <paramref name="a"/> and a distance value <paramref name="b"/> on the line (shape 3,
    /// 0x141a0bc61): b' = b^(1/e) for an exponent other than 0 and 1, minus ½ when row +0x87 is set; the direction scaled
    /// to b' × the length (+0x4a4) and its perpendicular (−dy, dx) scaled to (a − ½) × the width (+0x488), each rounded
    /// half up (0x14016cc10), added to the origin.
    /// </summary>
    (int X, int Y) LinePoint(double a, double b)
    {
        float e = _d.Exponent, d = (float)b;
        if (e != 0 && e != 1) d = MathF.Pow(d, 1 / e);
        if (!_d.AddOuter) d += -0.5f;
        (int X, int Y) along = (0, 0), across = (0, 0);
        if (_direction is not (0, 0))
        {
            along = ScaleTo(_direction, d * (float)SpanCells);
            across = ScaleTo((-_direction.Y, _direction.X), ((float)a - 0.5f) * (float)ArcDegrees);
        }
        return (_origin.X + along.X + across.X, _origin.Y + along.Y + across.Y);
    }

    // 0x14016cc10: the integer vector scaled to `length` (single precision), each component floor(x + ½).
    static (int X, int Y) ScaleTo((int X, int Y) v, float length)
    {
        float norm = MathF.Sqrt(v.X * v.X + v.Y * v.Y), k = norm > 0 ? length / norm : 0;
        return ((int)MathF.Floor(v.X * k + 0.5f), (int)MathF.Floor(v.Y * k + 0.5f));
    }

    (int X, int Y) PolarPoint(double a, double b)
    {
        double e = _d.Exponent, outer = _d.Outer, inner = _d.Inner, d;
        if (e == 0 || e == 1) d = b * SpanCells + inner;
        else if (inner == 0) d = Math.Pow(b, 1 / e) * outer;
        else d = Math.Pow(Math.Pow(inner, e) + b * (Math.Pow(outer, e) - Math.Pow(inner, e)), 1 / e);
        if (_d.AddOuter) d += outer;
        double vx = _unit.X * d, vy = _unit.Y * d;
        double r = (a - 0.5) * ArcDegrees * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
        double x = vx * c - vy * s, y = vy * c + vx * s;
        return (_origin.X + (int)Math.Floor(x + 0.5), _origin.Y + (int)Math.Floor(y + 0.5));
    }
}
