namespace GameServer.Core.World;

/// <summary>
/// The living bodies round a PoE2 monster as the server's estimates have them (PORTING-POE2.md, "Monster positions",
/// wave 85). The client never walks a monster into another body: a direction move (S→C 0x64) becomes the Actor's Move
/// action (skill 0x20002909) to a point 180 units (16.6 cells) ahead (0x141e5e000 → 0x141e97870, target +0x150), which
/// its pathfinder routes round the objects that block, and the Actor's tick starts the next one from where the object
/// got to (0x141e516f8). A server that walked every estimate straight through the others had a pack stacked in one cell
/// (live logs: a stop under 2 cells from another monster's in 15 % of neighbouring stops) while the client spread them,
/// and the estimates drifted from the client by the detours. So the server routes a monster round the bodies near it
/// (<see cref="Walkable"/>) and pushes a walking estimate that still ended inside another body out to its edge
/// (<see cref="Separate"/>).
/// <para>The body is a circle of radius (ObjectSize + 1) / 2 cells (at most <see cref="MaxRadius"/>): two monsters of
/// sizes a and b keep (a + b) / 2 + 1 apart, the spacing the server's chase goals already used. The client's own test
/// (PoE1's 0x141e61540: Chebyshev distance less the size) is not mapped on PoE2 yet.</para>
/// </summary>
public sealed class MonsterCrowd
{
    /// <summary>A body: who it is (a monster's index, or a negative key for the player and minions), where its centre is
    /// (cells), its radius (cells), and whether its estimate may be pushed (a walking monster's).</summary>
    public readonly record struct Body(int Key, double X, double Y, double Radius, bool Movable = false);

    /// <summary>The largest body radius (cells); a boss's ObjectSize of 12 or 20 is a model, not a wall.</summary>
    public const double MaxRadius = 3;

    /// <summary>The player's body radius (cells): object_size 1 (it walks on walk values ≥ 1, wave 14).</summary>
    public const double PlayerRadius = 1;

    /// <summary>Only bodies this near a mover change its route: the client's Move target is 16.6 cells ahead and its
    /// pathfinder only sees what lies on the way there.</summary>
    public const double LocalCells = 17;

    /// <summary>Bodies this much inside each other's radii still count as touching (the estimates' rounding).</summary>
    public const double Tolerance = 0.5;

    /// <summary>The share of the walked distance by which the client's walk may differ from the estimate's (its speed
    /// roll, PoE1's ±5 %; the PoE2 speed source is not mapped): what <see cref="MonsterWalk.Drift"/> grows by.</summary>
    public const double SpeedTolerance = 0.05;

    private readonly Body[] _bodies;

    public MonsterCrowd(IEnumerable<Body> bodies) => _bodies = [.. bodies];

    public IReadOnlyList<Body> Bodies => _bodies;

    /// <summary>A monster's body radius (cells) from its MonsterVarieties ObjectSize.</summary>
    public static double RadiusOf(int objectSize) => Math.Clamp((objectSize + 1) / 2.0, 0.5, MaxRadius);

    /// <summary>Whether two bodies overlap (beyond <see cref="Tolerance"/>).</summary>
    public static bool Overlap(double ax, double ay, double ar, double bx, double by, double br)
    {
        double apart = ar + br - Tolerance, dx = ax - bx, dy = ay - by;
        return apart > 0 && dx * dx + dy * dy < apart * apart;
    }

    /// <summary>
    /// The cells a mover (key <paramref name="self"/>, radius <paramref name="radius"/>, at <paramref name="x"/>,
    /// <paramref name="y"/>) may route through: walkable on <paramref name="terrain"/> (all when null) and not inside a
    /// body within <see cref="LocalCells"/>. The body it goes for (<paramref name="ignore"/>; its route stops short of it
    /// anyway) and the bodies it already overlaps (it may walk out of them, as the client lets a walker start inside a
    /// footprint) do not block.
    /// </summary>
    public Func<int, int, bool> Walkable(Func<int, int, bool>? terrain, int self, double x, double y, double radius, int? ignore = null)
    {
        var local = new List<(double X, double Y, double Apart2)>();
        foreach (var b in _bodies)
        {
            if (b.Key == self || b.Key == ignore) continue;
            double dx = b.X - x, dy = b.Y - y, reach = LocalCells + b.Radius;
            if (dx * dx + dy * dy > reach * reach || Overlap(x, y, radius, b.X, b.Y, b.Radius)) continue;
            double apart = radius + b.Radius - Tolerance;
            if (apart > 0) local.Add((b.X, b.Y, apart * apart));
        }
        if (local.Count == 0) return terrain ?? ((_, _) => true);
        return (cx, cy) =>
        {
            if (terrain is not null && !terrain(cx, cy)) return false;
            foreach (var (bx, by, apart2) in local)
                if ((cx - bx) * (cx - bx) + (cy - by) * (cy - by) < apart2) return false;
            return true;
        };
    }

    /// <summary>
    /// Where a mover whose estimate overlaps other bodies is pushed to: out along the line from each body's centre to its
    /// own until they touch, by half the overlap when the other is movable too (each of the two takes half), by all of it
    /// otherwise. Coincident centres part along x, the lower key to the left. The push is shortened, and in the end left
    /// out, while it would end on an unwalkable cell. Null when nothing overlaps or no push is possible.
    /// </summary>
    public (double X, double Y)? Separate(int self, double x, double y, double radius, Func<int, int, bool>? terrain = null)
    {
        double px = 0, py = 0;
        bool any = false;
        foreach (var b in _bodies)
        {
            if (b.Key == self || !Overlap(x, y, radius, b.X, b.Y, b.Radius)) continue;
            double dx = x - b.X, dy = y - b.Y, d = Math.Sqrt(dx * dx + dy * dy);
            double overlap = radius + b.Radius - Tolerance - d, share = b.Movable ? 0.5 : 1;
            if (d < 1e-6) (dx, dy, d) = (self < b.Key ? -1 : 1, 0, 1);
            px += dx / d * overlap * share;
            py += dy / d * overlap * share;
            any = true;
        }
        if (!any) return null;
        for (int k = 0; k < 3; k++, px /= 2, py /= 2)
        {
            double nx = x + px, ny = y + py;
            if (terrain is null || terrain((int)Math.Round(nx), (int)Math.Round(ny))) return (nx, ny);
        }
        return null;
    }

    /// <summary>
    /// A melee swing's reach, centre to centre (cells): the two radii, the attack distance in world units
    /// (MonsterVarieties MaximumAttackDistance, the same stat the player's weapon range is, wave 26: Punch 8 units), and
    /// <paramref name="slack"/> for the estimates' error.
    /// </summary>
    public static double MeleeReach(double attackerRadius, double targetRadius, int attackDistance, double slack, double unitsPerCell) =>
        attackerRadius + targetRadius + Math.Max(0, attackDistance) / unitsPerCell + slack;
}
