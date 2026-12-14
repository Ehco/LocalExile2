namespace GameServer.Core.World;

/// <summary>
/// A geometry skill's GeometryAttack row (data/poe2/bosses.json and monster-skills.json "geometry", written by
/// scripts/re/poe2/geometry_attacks.py), the fields the client's Geometry action reads (Steam build 26744644, static;
/// PORTING-POE2.md, "GeometryAttack and GeometrySpell: the record and the shape"). The action class (creator
/// <c>0x14147e330</c> for ActionTypes "GeometryAttack" / "GeometrySpell", constructor <c>0x141998e60</c>, vtable
/// <c>0x14336a2f0</c>) looks the row up by its record's <c>skill_behaviour_variation</c> (<c>0x141999054</c>) and keeps it at
/// <c>+0x548</c>. Distances are grid cells.
/// </summary>
/// <param name="Row">The row index.</param>
/// <param name="Shape">+0x28 (the switch of <c>0x14199c890</c>): 1 a circle, 2 a sector, 3 a rectangle, 4 a ring sector,
/// 5 (not built).</param>
/// <param name="Origin">+0x2c, the centre's point (<c>0x14199faf0</c>; <see cref="Poe2GeometryAttack.Point"/>).</param>
/// <param name="From">+0x3d, the direction's first point (<c>0x14199eef0</c>; 13 none).</param>
/// <param name="To">+0x39, its second point (<c>0x14199f490</c>): the direction is To − From.</param>
/// <param name="Ahead">+0x41, the cells ahead of the caster of point 6 (<c>0x14016d170</c>).</param>
/// <param name="Radius">+0x30, the radius or the rectangle's length (0: the distance from the action's start to its
/// target).</param>
/// <param name="Width">+0x34, the rectangle's width (<c>0x1419a0170</c>) or the ring's inner radius (<c>0x1419a0270</c>).</param>
/// <param name="Arc">+0x71, the arc in degrees (plus <c>geometry_attack_arc_angle</c>; 0 a full turn, <c>0x1419a0090</c>).</param>
/// <param name="AreaScales">+0x45: the area factor scales the radius, the width and the inner radius.</param>
/// <param name="LengthScales">+0xa3: the area factor scales the length (<c>0x1419a0410</c>).</param>
/// <param name="SizeScales">+0xec: the actor's scale scales all of them.</param>
/// <param name="Turn">+0xf4, the direction's turn in degrees (<c>0x14199ee03</c>).</param>
/// <param name="Offset">+0xf8 / +0xfc, an offset of the centre turned by the caster's facing (<c>0x14199ecb2</c>).</param>
/// <param name="ExpandMs">+0x24, the expansion's length in ms (with <paramref name="ExpandIsSpeed"/> a speed in cells per
/// second, <c>0x14199a1b0</c>).</param>
/// <param name="StepMs">+0x7a, the expansion's step in ms: 0 collects every target at the contact (<c>0x14199a9d5</c>).</param>
/// <param name="ExpandIsSpeed">+0x111.</param>
/// <param name="FollowsSpeed">+0xf3: the expansion is divided by the action's speed (<c>0x14199a150</c>).</param>
/// <param name="Sweep">+0x9f (<c>0x14199ce85</c>): 1 outwards, 2 inwards, 3 round the arc, 4 round it the other way.</param>
public sealed record GeometryAttackData(int Row, int Shape, int Origin, int From, int To, int Ahead, int Radius, int Width, int Arc,
    bool AreaScales, bool LengthScales, bool SizeScales, int Turn = 0, int[]? Offset = null, int ExpandMs = 0, int StepMs = 0,
    bool ExpandIsSpeed = false, bool FollowsSpeed = false, int Sweep = 1)
{
    /// <summary>Whether the server can place and test it: shapes 1–4, every point the client's switches place without an
    /// assert, the sweeps 1–4 (a rectangle's sweep round its arc is not built: <see cref="Poe2GeometryAttack.Steps"/>
    /// takes it whole at the contact).</summary>
    public bool Supported => Shape is >= 1 and <= 4 && Poe2GeometryAttack.Placeable(Origin) && Origin != 13
        && Poe2GeometryAttack.Placeable(From) && Poe2GeometryAttack.Placeable(To) && Sweep is >= 1 and <= 4;
}

/// <summary>A geometry skill's row with what its record adds to it: the area factor (<see cref="Poe2GeometryAttack.AreaFactor"/>)
/// and <c>geometry_attack_arc_angle</c> of its stat set.</summary>
public sealed record GeometrySkill(string Effect, GeometryAttackData Data, double AreaFactor, int ArcStat)
{
    /// <summary>The skill's geometry when the server can test it (<see cref="GeometryAttackData.Supported"/>), else null.</summary>
    public static GeometrySkill? Of(string effect, GeometryAttackData? g, IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags) =>
        g is { Supported: true }
            ? new(effect, g, Poe2GeometryAttack.AreaFactor(stats, flags), stats is { } s && s.TryGetValue("geometry_attack_arc_angle", out int arc) ? arc : 0)
            : null;

    /// <summary>A use by a caster at <paramref name="caster"/> aimed at <paramref name="target"/> (facing it), its actor's
    /// scale <paramref name="actorScale"/> (ModelSizeMultiplier / 100).</summary>
    public Poe2GeometryAttack.Cast? Place((int X, int Y) caster, (int X, int Y) target, double actorScale = 1) =>
        Poe2GeometryAttack.Place(Data, caster, target, (target.X - caster.X, target.Y - caster.Y), AreaFactor, actorScale, ArcStat);

    /// <summary>The radius it reaches (cells) for a caster of scale 1: the circle's, sector's or ring's radius, the
    /// rectangle's length; 0 when it follows the distance to the target.</summary>
    public double ReachCells => Data.Radius * (Data.Shape == 3 ? (Data.LengthScales ? AreaFactor : 1) : Data.AreaScales ? AreaFactor : 1);
}

/// <summary>
/// The shape a geometry skill hits in, as the client's Geometry action collects its targets (PORTING-POE2.md,
/// "GeometryAttack and GeometrySpell: the record and the shape"; Steam build 26744644, static). The server's hit test
/// uses it for every monster and boss skill with a <see cref="GeometryAttackData"/> (env <c>Game_POE2_GEOMETRY_HITS=0</c>:
/// the circles, cones and lines as before).
/// <para>
/// At the contact (vtable +0x7b8 <c>0x141999a00</c> → <c>0x14199a580</c> → <c>0x14199a8b0</c>) the action places its
/// centre and direction (<c>0x14199ead0</c>) and collects every object of the shape (<c>0x14199c890</c>) at once (step 0)
/// or, with a step, the band its expansion covers (<c>0x14199c890</c>'s fraction arguments). Each target is taken once
/// (the action's hit list, <c>0x14199aff0</c>). The tests, T the target's Positioned +0x1fa (its targeting size; the
/// player's 3, <see cref="Poe2ClientReach.Player"/>), d the target's cell minus the centre:
/// </para>
/// <list type="bullet">
/// <item>circle: |d|² ≤ (⌊r⌋ + T)² (<c>0x1419aba90</c> → <c>0x1419af640</c>);</item>
/// <item>sector: the circle, and d within ± half the arc of the direction (<c>0x1419a5330</c>'s two edge normals, the
/// smaller of the two dot products ≥ 0, the larger for an arc over π: <c>0x1419ade10</c>; no T);</item>
/// <item>ring sector: max(⌊inner⌋ − T, 0)² ≤ |d|² ≤ (⌊outer⌋ + T)², and the sector (<c>0x1419aeb60</c>);</item>
/// <item>rectangle: from the centre's cell middle (+ ½) along the direction ⌊length⌋ cells (<c>0x1419abdf0</c>, the end
/// rounded per component, <c>0x14016cb70</c>), ⌊width⌋ wide; it hits when it overlaps the square ±T round the target's cell
/// on the world axes and its own (<c>0x1419ab070</c> → <c>0x1419aae30</c>).</item>
/// </list>
/// </summary>
public static class Poe2GeometryAttack
{
    /// <summary>Whether monster and boss geometry skills hit in the client's shape (env <c>Game_POE2_GEOMETRY_HITS</c>, on
    /// unless "0").</summary>
    public static bool HitsEnabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_GEOMETRY_HITS") != "0";

    /// <summary>Whether the server places a point kind (the enum of <c>0x14199faf0</c> / <c>0x14199eef0</c> /
    /// <c>0x14199f490</c>): 1, 7, 8, 9 assert on the client (<c>0x14219ef40</c>), 13 is no point.</summary>
    public static bool Placeable(int kind) => kind is 2 or 3 or 4 or 5 or 6 or 10 or 11 or 12 or 13;

    /// <summary>
    /// A point of the placement: 2 the caster's cell (+0x444; for a direction's first point the action's start position,
    /// +0x158, else the caster's cell, which the server's 0x1c8 does not carry apart), 4 the action's target location
    /// (+0x474), 5 the target object's cell (the server's targets name the player at the target location), 6 the caster's
    /// cell plus its facing × <see cref="GeometryAttackData.Ahead"/> cells (<c>0x14016d170</c>), 11 the parent action's
    /// target (the same target location), 12 the start position (the caster's cell). 3 and 10 are a locator of the caster's
    /// rig at the contact event (<c>0x141df3bb0</c>: the event's offset +0x48 turned by the caster, <c>0x141df3860</c>;
    /// <c>0x141d49530</c>), which the server does not have: the caster's cell, as GeometryTriggerRun's origin 3.
    /// 13: none.
    /// </summary>
    public static (int X, int Y)? Point(int kind, GeometryAttackData g, (int X, int Y) caster, (int X, int Y) target,
        (double X, double Y) facing) => kind switch
    {
        2 or 3 or 10 or 12 => caster,
        4 or 5 or 11 => target,
        6 => Ahead(caster, facing, g.Ahead),
        _ => null,
    };

    /// <summary>One use of a geometry skill, placed at its contact: the centre (a cell), the direction, and the sizes as
    /// the client's getters make them (floats; the tests truncate them).</summary>
    /// <param name="Radius"><c>0x1419a0320</c>: the circle's, sector's and ring's outer radius.</param>
    /// <param name="Length"><c>0x1419a0410</c>: the rectangle's length (and an expansion's speed base).</param>
    /// <param name="Width"><c>0x1419a0170</c>: the rectangle's width.</param>
    /// <param name="Inner"><c>0x1419a0270</c>: the ring's inner radius.</param>
    /// <param name="Arc">The arc in radians (<c>0x1419a0090</c>).</param>
    public sealed record Cast(GeometryAttackData Data, (int X, int Y) Centre, (double X, double Y) Direction, float Radius, float Length,
        float Width, float Inner, double Arc);

    /// <summary>
    /// Places a use of <paramref name="g"/> (<c>0x14199ead0</c>): the centre is the origin point plus the row's offset
    /// turned by the caster's facing; the direction is point(To) − point(From), turned by the row's turn; no direction
    /// (13, or both points the same) is the caster's facing (<c>0x14199ed4b</c>). The sizes: the row's radius (else the
    /// distance from the caster to the target, <c>0x1419a0410</c>), width and inner radius, × the area factor
    /// (<paramref name="areaFactor"/>, (100 + total_skill_area_of_effect_radius_+%_including_final) / 100,
    /// <c>0x14197cec0</c>) where the row says, × the actor's scale (<paramref name="actorScale"/>, MonsterVarieties
    /// ModelSizeMultiplier / 100) with +0xec. Null when the row is not <see cref="GeometryAttackData.Supported"/>.
    /// </summary>
    /// <param name="facing">The caster's facing (the server turns it to its target as it casts).</param>
    /// <param name="arcStat">The skill's <c>geometry_attack_arc_angle</c> (degrees).</param>
    public static Cast? Place(GeometryAttackData g, (int X, int Y) caster, (int X, int Y) target, (double X, double Y) facing,
        double areaFactor = 1, double actorScale = 1, int arcStat = 0)
    {
        if (!g.Supported || Point(g.Origin, g, caster, target, facing) is not { } origin) return null;
        // The facing as the client's unit vector (cos, −sin of Positioned +0x44c); the offset turned by it (rounded half up).
        var f = Unit(facing);
        if (g.Offset is [int forward, int side, ..] && (forward != 0 || side != 0))
        {
            // 0x14199ecb2: angle a with (cos a, sin a) = (fx, −fy); dx = cos·f8 − sin·fc, dy = cos·fc + sin·f8.
            double cos = f.X, sin = -f.Y;
            origin = (origin.X + RoundHalfUp(cos * forward - sin * side), origin.Y + RoundHalfUp(cos * side + sin * forward));
        }
        // 0x14199eef0 writes point(From) into the zeroed direction (+0x3d 13 leaves it), 0x14199f490 replaces it with
        // point(To) − it (+0x39 13 leaves it): a lone point is taken as a vector, as the client does.
        (double X, double Y) direction = (0, 0);
        if (Point(g.From, g, caster, target, facing) is { } a) direction = (a.X, a.Y);
        if (Point(g.To, g, caster, target, facing) is { } b) direction = (b.X - direction.X, b.Y - direction.Y);
        if (direction == (0, 0)) direction = f;
        direction = Unit(direction);
        if (g.Turn != 0)
        {
            double r = g.Turn * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
            direction = (direction.X * c - direction.Y * s, direction.Y * c + direction.X * s);
        }
        // 0x1419a0410 / 0x1419a0320 / 0x1419a0170 / 0x1419a0270 in single precision.
        float distance = MathF.Sqrt((float)((long)(target.X - caster.X) * (target.X - caster.X) + (long)(target.Y - caster.Y) * (target.Y - caster.Y)));
        float area = (float)areaFactor, size = g.SizeScales ? (float)actorScale : 1f;
        float baseRadius = g.Radius != 0 ? g.Radius : distance;
        float radius = baseRadius * (g.AreaScales ? area : 1f) * size;
        float length = baseRadius * (g.LengthScales ? area : 1f) * size;
        float width = (g.Width != 0 ? g.Width : baseRadius) * (g.AreaScales ? area : 1f) * size;
        float inner = g.Width * (g.AreaScales ? area : 1f) * size;
        // 0x1419a0090: (row +0x71 + geometry_attack_arc_angle) × π/180, a full turn when not above 0.
        double arc = (g.Arc + arcStat) * (double)0.0174532924f;
        if (arc <= 0) arc = 2 * Math.PI;
        return new Cast(g, origin, direction, radius, length, width, inner, arc);
    }

    /// <summary>
    /// The times (seconds after the contact) at which the client collects, and the band of the expansion each collects
    /// (null: the whole shape). Step 0, or no expansion: the whole shape at the contact (<c>0x14199a9d5</c>). Otherwise
    /// the expansion lasts <see cref="GeometryAttackData.ExpandMs"/> (with +0x111 the length / that speed; divided by
    /// <paramref name="actionSpeed"/> with +0xf3, <c>0x14199a150</c>) and the shape grows in steps of
    /// <see cref="GeometryAttackData.StepMs"/>: step k covers the fractions [(k − 1)·step / E, min(1, k·step / E)] and is
    /// collected when the expansion reaches its end. (The band arguments are <c>0x14199c890</c>'s; the timer that advances
    /// them, through the functor <c>0x143403d48</c>, was not traced, so a band's time is its end.) A rectangle swept round
    /// its arc (sweep 3 / 4, six rows) is collected whole at the contact.
    /// </summary>
    public static IReadOnlyList<(double Seconds, (double From, double To)? Band)> Steps(Cast c, double actionSpeed = 1)
    {
        var g = c.Data;
        double expand = g.ExpandIsSpeed ? (g.ExpandMs > 0 ? c.Length / g.ExpandMs : 0) : g.ExpandMs / 1000.0;
        if (g.FollowsSpeed && actionSpeed > 0) expand /= actionSpeed;
        if (g.StepMs <= 0 || expand <= 0 || g.Shape == 3 && g.Sweep is 3 or 4) return [(0, null)];
        double step = g.StepMs / 1000.0;
        var steps = new List<(double, (double, double)?)>();
        for (int k = 1; (k - 1) * step < expand - 1e-9; k++)
        {
            double from = (k - 1) * step / expand, to = Math.Min(1, k * step / expand);
            steps.Add((to * expand, (from, to)));
        }
        return steps;
    }

    /// <summary>Whether the client's collection of <paramref name="c"/> takes a target at <paramref name="cell"/> of
    /// targeting size <paramref name="size"/>: the whole shape, or the band [From, To] of its expansion
    /// (<c>0x14199c890</c>: sweep 2 and 4 mirror the fractions; 3 and 4 turn a sub-sector of the arc round it, the circle's
    /// round a full turn; 1 and 2 grow the radius, the rectangle's length, the ring from its inner radius).</summary>
    public static bool Contains(Cast c, (int X, int Y) cell, int size, (double From, double To)? band = null)
    {
        var g = c.Data;
        long dx = cell.X - c.Centre.X, dy = cell.Y - c.Centre.Y, d2 = dx * dx + dy * dy;
        if (band is not { } b)
            return g.Shape switch
            {
                1 => d2 <= Sq((int)c.Radius + size),
                2 => d2 <= Sq((int)c.Radius + size) && InSector(dx, dy, c.Direction, c.Arc),
                3 => InRectangle(c, cell, size, 0, (int)c.Length, (int)c.Width, whole: true),
                4 => d2 <= Sq((int)c.Radius + size) && d2 >= Sq(Math.Max((int)c.Inner - size, 0)) && InSector(dx, dy, c.Direction, c.Arc),
                _ => false,
            };
        double from = (float)b.From, to = (float)b.To;
        if (g.Sweep is 2 or 4) (from, to) = (1 - to, 1 - from);
        bool sweep = g.Sweep is 3 or 4;
        switch (g.Shape)
        {
            case 1:
                if (sweep)   // 0x14199d625: a sub-sector of a full turn, turned by (from + to − 1)·π
                    return d2 <= Sq((int)c.Radius + size)
                        && InSector(dx, dy, Turned(c.Direction, (from + to - 1) * Math.PI), (to - from) * 2 * Math.PI);
                // 0x14199d6ae → 0x1419a5710: the ring [r·from, r·to]
                return d2 <= Sq((int)(c.Radius * to) + size) && d2 >= Sq(Math.Max((int)(c.Radius * from) - size, 0));
            case 2:
                if (sweep)   // 0x14199d516: a sub-sector (to − from)·arc wide, turned by (from + to − 1)·arc / 2
                    return d2 <= Sq((int)c.Radius + size)
                        && InSector(dx, dy, Turned(c.Direction, (from + to - 1) * c.Arc * 0.5), (to - from) * c.Arc);
                // 0x14199d5cf → 0x1419a55d0: the ring sector [r·from, r·to]
                return d2 <= Sq((int)(c.Radius * to) + size) && d2 >= Sq(Math.Max((int)(c.Radius * from) - size, 0))
                    && InSector(dx, dy, c.Direction, c.Arc);
            case 3:   // 0x14199d39e: the rectangle between length·from and length·to, its whole width (not truncated)
                return InRectangle(c, cell, size, c.Length * from, c.Length * to, c.Width, whole: false);
            case 4:
            {
                double inner = c.Inner, outer = c.Radius;
                if (sweep)   // 0x14199d02d: a sub-sector of the arc (a full turn when 0), the whole ring
                {
                    bool full = c.Data.Arc <= 0;
                    double turn = full ? (from + to - 1) * Math.PI : (from + to - 1) * c.Arc * 0.5;
                    double width = (to - from) * (full ? 2 * Math.PI : c.Arc);
                    return d2 <= Sq((int)outer + size) && d2 >= Sq(Math.Max((int)inner - size, 0))
                        && InSector(dx, dy, Turned(c.Direction, turn), width);
                }
                // 0x14199d154: the ring [inner + (outer − inner)·from, inner + (outer − inner)·to]
                double a = inner + (outer - inner) * from, z = inner + (outer - inner) * to;
                return d2 <= Sq((int)z + size) && d2 >= Sq(Math.Max((int)a - size, 0)) && InSector(dx, dy, c.Direction, c.Arc);
            }
        }
        return false;
    }

    /// <summary>The area factor of a skill's stat set: (100 + total_skill_area_of_effect_radius_+%_including_final) / 100
    /// (<see cref="Poe2SkillRecordStats.TotalAreaRadiusPercent"/>).</summary>
    public static double AreaFactor(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags) =>
        (100 + Poe2SkillRecordStats.TotalAreaRadiusPercent(stats, flags)) / 100.0;

    // 0x1419a5330 / 0x1419ade10: the edge normals of a sector `arc` wide centred on `direction`; a point is inside when the
    // smaller of its dot products with them is not negative (the larger for an arc over π). The centre itself is inside.
    static bool InSector(long dx, long dy, (double X, double Y) direction, double arc)
    {
        if (arc >= 2 * Math.PI - 1e-6) return true;
        double half = arc / 2;
        var n1 = Turned(direction, Math.PI / 2 - half);
        var n2 = Turned(direction, half - Math.PI / 2);
        double a = dx * n1.X + dy * n1.Y, b = dx * n2.X + dy * n2.Y;
        return (arc > Math.PI ? Math.Max(a, b) : Math.Min(a, b)) >= 0;
    }

    // 0x1419ab070 → 0x1419aae30: the rectangle from the centre's cell middle along the direction between `start` and `end`
    // cells, `width` wide, against the square ±size round the target's cell, on the world axes and the rectangle's. A
    // whole-length rectangle ends at the cell 0x14016cb70 rounds to (0x1419abdf0).
    static bool InRectangle(Cast c, (int X, int Y) cell, int size, double start, double end, double width, bool whole)
    {
        var u = c.Direction;
        double ax = c.Centre.X + 0.5, ay = c.Centre.Y + 0.5;
        (double X, double Y) a = (ax + u.X * start, ay + u.Y * start), b;
        if (whole)
        {
            // The whole rectangle: the end cell is the centre plus the direction scaled to the length, each component
            // rounded half up (the client's integer direction is long; its rounding is the end's).
            var e = (X: c.Centre.X + RoundHalfUp(u.X * end), Y: c.Centre.Y + RoundHalfUp(u.Y * end));
            b = (e.X + 0.5, e.Y + 0.5);
        }
        else b = (ax + u.X * end, ay + u.Y * end);
        double lx = b.X - a.X, ly = b.Y - a.Y, len = Math.Sqrt(lx * lx + ly * ly);
        if (len <= 1e-4) return false;   // 0x1419ab153: a rectangle shorter than 1e-4 takes nothing
        (double X, double Y) ux = (lx / len, ly / len), v = (-ux.Y, ux.X);
        double h = width / 2;
        (double X, double Y)[] corners = [(a.X + v.X * h, a.Y + v.Y * h), (a.X - v.X * h, a.Y - v.Y * h), (b.X - v.X * h, b.Y - v.Y * h), (b.X + v.X * h, b.Y + v.Y * h)];
        double px = cell.X, py = cell.Y;
        // World axes.
        if (corners.Max(p => p.X) < px - size || corners.Min(p => p.X) > px + size) return false;
        if (corners.Max(p => p.Y) < py - size || corners.Min(p => p.Y) > py + size) return false;
        // The rectangle's axes.
        double au = a.X * ux.X + a.Y * ux.Y, bu = b.X * ux.X + b.Y * ux.Y, av = a.X * v.X + a.Y * v.Y;
        double pu = px * ux.X + py * ux.Y, pv = px * v.X + py * v.Y, e1 = size * (Math.Abs(ux.X) + Math.Abs(ux.Y)), e2 = size * (Math.Abs(v.X) + Math.Abs(v.Y));
        if (pu + e1 < Math.Min(au, bu) || pu - e1 > Math.Max(au, bu)) return false;
        return pv + e2 >= av - h && pv - e2 <= av + h;
    }

    static (double X, double Y) Turned((double X, double Y) v, double r)
    {
        double c = Math.Cos(r), s = Math.Sin(r);
        return (v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    static (double X, double Y) Unit((double X, double Y) v)
    {
        double l = Math.Sqrt(v.X * v.X + v.Y * v.Y);
        return l > 0 ? (v.X / l, v.Y / l) : (0, 1);
    }

    // Point 6 (0x14016d170 → 0x141df2f10): the facing's unit vector × 10.869565 × cells × 0.092, each component floored.
    static (int X, int Y) Ahead((int X, int Y) caster, (double X, double Y) facing, int cells)
    {
        var u = Unit(facing);
        static int Component(float u, int cells) => (int)MathF.Floor(u * 10.869565f * cells * 0.092f);
        return (caster.X + Component((float)u.X, cells), caster.Y + Component((float)u.Y, cells));
    }

    static long Sq(long x) => x * x;

    // 0x1405258b0: floor(x + ½) in single precision.
    static int RoundHalfUp(double x) => (int)MathF.Floor((float)x + 0.5f);
}
