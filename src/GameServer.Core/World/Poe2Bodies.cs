namespace GameServer.Core.World;

/// <summary>
/// How the PoE2 client's code keeps a mover off the bodies it counts (Steam build 26744644; PORTING-POE2.md, "Monster
/// bodies on the client"). There is no separation steering and no push between monsters: a body is a whole-cell disc, and
/// <list type="bullet">
/// <item>the path search stamps every other body as a ring of walls (<see cref="Poe2Pathfinder"/>; the filter
/// <c>0x141ee0180</c>);</item>
/// <item>the Positioned walk refuses a step into a cell inside another body (<see cref="Blocks"/>): the walk loop
/// <c>0x141dea180</c> checks each cell the stepper (<c>0x141ed72b0</c>) enters with <c>0x141dea740</c>, which looks for
/// bodies round it (<c>0x141dfdb80</c> → per 23-cell tile <c>0x141e00b30</c> → <c>0x141deb190</c>) and stops the object
/// with reason 3 when one is found that it may not push aside.</item>
/// </list>
/// Who counts, by the code: a tile entry of category 0 (a `blocking` object, Monster.ot and Character.ot; the insert
/// <c>0x141d11e40</c>) whose Positioned team word (<c>+0x1e0</c>) has the mover's bit 15 (the team table
/// <c>0x142f1cc20</c> is asked only when the bit differs), which would make every monster a body to every other. The
/// client nevertheless draws monsters overlapping, so the session applies this to the other monsters only with
/// <c>Game_POE2_MONSTER_BODIES=1</c>. Pushing
/// (<c>0x141df03c0</c>) needs a non-zero pushiness on the body pushed (type data <c>+0x14</c>, base_pushiness: Monster.ot
/// sets none), so no one pushes a monster aside. The NoCollisionCallback (<c>0x141dd9945</c>) that lets a walk pass
/// through bodies is only for an object whose Player component has <c>+0x3e4</c> set or whose Pathfinding has
/// <c>+0x53d</c> set, which the Actor copies from the stat virtual_phase_through_objects (client key 0x10a2, Stats row
/// 4257; <c>0x141e68bb0</c>, <c>0x141e691cf</c>): a phasing monster would pass through every body.
/// </summary>
public static class Poe2Bodies
{
    /// <summary>
    /// Whether a mover of <paramref name="moverSize"/> (Positioned max(object_size, secondary_object_size)) may not step
    /// into <paramref name="cell"/> because of <paramref name="body"/>: d² &lt; (mover size + body size)², whole cells
    /// (<c>0x141e00b30</c>: max(body max size + mover size + 1, 1) − 1, squared; the cell is the one stepped into, the
    /// body's own <c>+0x444</c>).
    /// </summary>
    public static bool Blocks((int X, int Y) cell, int moverSize, Poe2Pathfinder.Body body)
    {
        int reach = Math.Max(body.Size + moverSize + 1, 1) - 1;
        long dx = cell.X - body.X, dy = cell.Y - body.Y;
        return dx * dx + dy * dy < (long)reach * reach;
    }

    /// <summary>
    /// The part of <paramref name="path"/> (waypoints, start first) the client walks before a step is refused: each
    /// segment is stepped cell by cell as the Positioned stepper does (<see cref="Poe2Projectiles.LineCells"/>), and the
    /// first cell that a body <see cref="Blocks"/> ends the walk on the cell before it (reason 3, <c>0x141deadc1</c>; the
    /// object stands until its Actor re-paths). A start already inside a body can still only step into cells outside
    /// every body. Returns <paramref name="path"/> itself when nothing blocks.
    /// </summary>
    public static IReadOnlyList<(int X, int Y)> WalkUntilBlocked(IReadOnlyList<(int X, int Y)> path, int moverSize,
        IReadOnlyList<Poe2Pathfinder.Body> bodies)
    {
        if (path.Count < 2 || bodies.Count == 0) return path;
        var cur = path[0];
        for (int k = 1; k < path.Count; k++)
        {
            foreach (var cell in Poe2Projectiles.LineCells(cur, path[k]))
            {
                foreach (var body in bodies)
                {
                    if (!Blocks(cell, moverSize, body)) continue;
                    var walked = new List<(int X, int Y)>(k + 1);
                    for (int j = 0; j < k; j++) walked.Add(path[j]);
                    if (cur != walked[^1]) walked.Add(cur);
                    return walked;
                }
                cur = cell;
            }
        }
        return path;
    }
}
