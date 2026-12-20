namespace GameServer.Core.World;

/// <summary>
/// A path on an area's walk map for the server's monsters (PORTING-POE2.md, "A later client"). The client walks a monster
/// told a direction (S→C 0x64) with its own collision; a server that sent it straight at the player had it stop at walls
/// the server's estimate went through, and the two drifted apart (a Rotting Guard stuck on a wall, 79 cells off, live
/// 2026-11-29). So the server routes round the walls, a little away from them, and sends the direction to the farthest
/// point of the route it can see in a straight line.
/// </summary>
public static class GridPath
{
    const int Straight = 10, Diagonal = 14, NearWall = 8;

    /// <summary>The cell to walk to next on the way from <paramref name="from"/> to within <paramref name="stop"/> cells of
    /// <paramref name="to"/>: the farthest cell of the route, at most <paramref name="lookAhead"/> steps on, in a clear
    /// straight line from <paramref name="from"/>. <paramref name="from"/> itself when it is already there or no route is
    /// found within <paramref name="maxNodes"/> expansions (the route towards the nearest cell reached then). With a
    /// <paramref name="body"/> radius (cells) the line is clear only when the body's two sides pass as well: the client
    /// collides the whole body, so a line that grazes a corner stopped it there.</summary>
    public static (int X, int Y) Next(Func<int, int, bool> walkable, (int X, int Y) from, (int X, int Y) to, double stop,
        int lookAhead = 16, int maxNodes = 12000, double body = 0)
    {
        var route = Route(walkable, from, to, stop, maxNodes);
        if (route.Count < 2) return from;
        var best = route[1];
        for (int k = 2; k < route.Count && k <= lookAhead; k++)
        {
            if (!Clear(walkable, from, route[k]) || body > 0 && !ClearSides(walkable, from, route[k], body)) break;
            best = route[k];
        }
        return best;
    }

    /// <summary>The route (from first) by A* over 8 neighbours: no corner cutting, cells next to a wall cost more. Ends
    /// within <paramref name="stop"/> cells of <paramref name="to"/>, or at the cell nearest to it reached.</summary>
    public static List<(int X, int Y)> Route(Func<int, int, bool> walkable, (int X, int Y) from, (int X, int Y) to, double stop,
        int maxNodes = 12000)
    {
        static long Key((int X, int Y) c) => (long)c.Y << 32 | (uint)c.X;
        int H((int X, int Y) c)
        {
            int dx = Math.Abs(c.X - to.X), dy = Math.Abs(c.Y - to.Y);
            return Straight * Math.Max(dx, dy) + (Diagonal - Straight) * Math.Min(dx, dy);
        }
        bool Done((int X, int Y) c) => Math.Sqrt((double)(c.X - to.X) * (c.X - to.X) + (double)(c.Y - to.Y) * (c.Y - to.Y)) <= stop;
        bool NextToWall(int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (!walkable(x + dx, y + dy)) return true;
            return false;
        }

        var cost = new Dictionary<long, int> { [Key(from)] = 0 };
        var parent = new Dictionary<long, (int X, int Y)>();
        var open = new PriorityQueue<(int X, int Y), int>();
        open.Enqueue(from, H(from));
        var nearest = from;
        int nearestH = H(from), expanded = 0;
        (int X, int Y)? end = null;
        while (open.TryDequeue(out var c, out _) && expanded++ < maxNodes)
        {
            if (Done(c)) { end = c; break; }
            int h = H(c);
            if (h < nearestH) (nearest, nearestH) = (c, h);
            int g = cost[Key(c)];
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = c.X + dx, ny = c.Y + dy;
                    if (!walkable(nx, ny)) continue;
                    if (dx != 0 && dy != 0 && !(walkable(c.X + dx, c.Y) && walkable(c.X, c.Y + dy))) continue;
                    int ng = g + (dx != 0 && dy != 0 ? Diagonal : Straight) + (NextToWall(nx, ny) ? NearWall : 0);
                    long k = Key((nx, ny));
                    if (cost.TryGetValue(k, out int old) && old <= ng) continue;
                    cost[k] = ng;
                    parent[k] = c;
                    open.Enqueue((nx, ny), ng + H((nx, ny)));
                }
        }
        var route = new List<(int X, int Y)>();
        for (var c = end ?? nearest; ; c = parent[Key(c)])
        {
            route.Add(c);
            if (c == from || !parent.ContainsKey(Key(c))) break;
        }
        route.Reverse();
        return route;
    }

    // Every cell on the straight line between two cells is walkable (sampled every half cell).
    internal static bool Clear(Func<int, int, bool> walkable, (int X, int Y) a, (int X, int Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
        int steps = Math.Max(1, (int)Math.Ceiling(length * 2));
        for (int s = 1; s <= steps; s++)
        {
            double t = (double)s / steps;
            if (!walkable((int)Math.Floor(a.X + 0.5 + dx * t), (int)Math.Floor(a.Y + 0.5 + dy * t))) return false;
        }
        return true;
    }

    // The two lines a body of radius r sweeps beside a → b (its start left out: a body may stand by a wall).
    static bool ClearSides(Func<int, int, bool> walkable, (int X, int Y) a, (int X, int Y) b, double r)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0) return true;
        double nx = -dy / length * r, ny = dx / length * r;
        int steps = Math.Max(1, (int)Math.Ceiling(length * 2));
        foreach (int side in (int[])[1, -1])
            for (int s = 1; s <= steps; s++)
            {
                double t = (double)s / steps;
                if (t * length < r) continue;
                if (!walkable((int)Math.Floor(a.X + 0.5 + dx * t + side * nx), (int)Math.Floor(a.Y + 0.5 + dy * t + side * ny)))
                    return false;
            }
        return true;
    }
}
