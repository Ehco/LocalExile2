namespace GameServer.Core.World;

/// <summary>
/// The PoE2 client's path search (Steam build 26744644, <c>0x141edeb10</c>, called by the Pathfinding component's path
/// <c>0x141dd9d60</c> from MoveTo <c>0x141dd95f0</c>), ported 1:1 so the server walks a monster's estimate along the
/// path the client walks it (PORTING-POE2.md, "The client's monster path search"). Checked against the client's own
/// machine code run under an emulator (<c>scripts/re/poe2/pathfind_vectors.py</c>, <c>Poe2PathfinderTests</c>).
/// <para>
/// A jump-point search over the walk grid in a 272 × 272 window round the start: 8 directions (cost 1 / 1.4142, float32),
/// the client's binary heap on f, no expansion limit; a cell is open when its walk value is above the mover's
/// object_size, inside the map and inside the search ellipse (the circle of radius 0.433 × e round the midpoint, or
/// the ellipse |n − start| + |n − goal| &lt; e, e = clamp(2 |goal − start|, 20, 136)). A jump runs at most
/// <c>clamp(h0 × 0.33, 5, 22)</c> cells (a diagonal 0.7071 of the straight length), shorter the less it heads for the
/// goal; it stops at a forced neighbour (a wall beside it ending), at the goal, at a cell already reached as cheaply,
/// or at a wall. The bodies (<see cref="Body"/>, gathered lazily by 23-cell tile as the search
/// spreads) are stamped into the grid as rings of radius mover size + body size. The path is the cells walked back
/// from the end, keeping a corner where the line to the last kept one is blocked (walls and stamped rings).
/// </para>
/// <para>
/// When the start stands in a body or on ground too narrow for the mover, or a monster's goal 10 cells or more away is
/// not reached, the client runs its older search instead (<c>0x141edc7d0</c>, <see cref="Older"/>).
/// </para>
/// </summary>
public static class Poe2Pathfinder
{
    /// <summary>A body that blocks the mover: its cell and its size (Positioned max(object_size,
    /// secondary_object_size); the player's is 4, Character.ot). The client's filter (<c>0x141ee0180</c>) takes the tile
    /// entries of category 0 (a `blocking` object, <c>0x141d11e40</c>), compares bit 15 of the two Positioned team words
    /// and counts the body when it is the same, asking the team table <c>0x142f1cc20</c> only when it differs. By that
    /// code a monster would be a body to every other; the client draws them overlapping, so the session passes only the
    /// player and the minions (PORTING-POE2.md, "Monster bodies on the client").</summary>
    public readonly record struct Body(int X, int Y, int Size);

    /// <summary>The area as the search sees it: the walk values (0–4, or 255 for no limit; the client's nibble 5),
    /// the size in cells (whole 23-cell tiles) and the largest blocking body's size + 1, at least 3 (terrain
    /// <c>+0x138</c>: 0x141d18111 sets 3, 0x141d1ccf0 raises it for every blocking object the client registers).</summary>
    public sealed class Area(int width, int height, Func<int, int, int> walk, int largestBody = 3)
    {
        public int Width { get; } = width;
        public int Height { get; } = height;
        public int TilesWide => Width / Tile;
        public int TilesHigh => Height / Tile;
        public int LargestBody { get; set; } = largestBody;

        /// <summary>The walk value of a cell inside the map (0x141d1af50).</summary>
        public int Walk(int x, int y) => walk(x, y);

        // Arrival markers and portal coordinates can be outside the floor. A lone nonzero
        // cell has no legal first step. Search only on exceptional landings, within this grid.
        public (int X, int Y)? Landing((int X, int Y) target, Func<int, int, bool>? allowed = null)
        {
            if (Width <= 0 || Height <= 0) return null;
            bool Open(int x, int y) => (uint)x < Width && (uint)y < Height && Walk(x, y) > 0
                && (allowed is null || allowed(x, y));
            bool Usable(int x, int y) => Open(x, y) && (Open(x - 1, y) || Open(x + 1, y)
                || Open(x, y - 1) || Open(x, y + 1));
            int cx = Math.Clamp(target.X, 0, Width - 1), cy = Math.Clamp(target.Y, 0, Height - 1);
            if (Usable(cx, cy)) return (cx, cy);
            (int X, int Y)? best = null;
            long distance = long.MaxValue;
            void Consider(int x, int y)
            {
                long dx = x - cx, dy = y - cy, squared = dx * dx + dy * dy;
                if (squared < distance && Usable(x, y)) (best, distance) = ((x, y), squared);
            }
            for (int r = 1; r < Math.Max(Width, Height) && (long)r * r < distance; r++)
            {
                for (int x = Math.Max(0, cx - r); x <= Math.Min(Width - 1, cx + r); x++)
                {
                    if (cy >= r) Consider(x, cy - r);
                    if (cy + r < Height) Consider(x, cy + r);
                }
                for (int y = Math.Max(0, cy - r + 1); y <= Math.Min(Height - 1, cy + r - 1); y++)
                {
                    if (cx >= r) Consider(cx - r, y);
                    if (cx + r < Width) Consider(cx + r, y);
                }
            }
            return best;
        }

        /// <summary>An area from a walk grid of the client's nibble values, one byte a cell, row by row (5: no limit).</summary>
        public static Area FromGrid(byte[] cells, int width, int height, int largestBody = 3) =>
            new(width, height, (x, y) => x >= 0 && y >= 0 && x < width && y < height
                ? cells[y * width + x] is var v && v >= 5 ? 255 : v : 0, largestBody);
    }

    /// <summary>What the search returns: the waypoints in walking order (start first, the end last; empty when the
    /// mover stays), whether the goal was reached, the search's own result (false also for a path that stops short with
    /// the straight line blocked by walls) and whether the older search (<see cref="Older"/>) made it.</summary>
    public readonly record struct Result(IReadOnlyList<(int X, int Y)> Waypoints, bool Reached, bool Found, bool Fallback)
    {
        /// <summary>Where the mover ends up: the path's last waypoint, or the start when there is none.</summary>
        public (int X, int Y) End((int X, int Y) start) => Waypoints.Count > 0 ? Waypoints[^1] : start;
    }

    /// <summary>The older search the client falls back on (<c>0x141edc7d0</c>): given the area, start, goal, mover
    /// sizes, the bodies and whether the jump-point search missed a monster's goal (then the client guides it with the
    /// coarse pass). Null: <see cref="OlderSearch"/>, a normal monster's.</summary>
    public delegate Result FallbackSearch(Area area, (int X, int Y) start, (int X, int Y) goal, int size, int bodySize,
        IReadOnlyList<Body> bodies, bool afterMiss);

    const int Window = 0x110, Half = 0x88, Tile = 23, MaxWaypoints = 0x88, TileSpan = 17;
    // 0x142f1f5d0: the 8 directions (dx, dy); a node keeps the one pointing back to its parent.
    static readonly (int X, int Y)[] Dirs = [(0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, -1), (-1, 1)];
    // 0x142f1f610: the opposite direction.
    static readonly int[] Rev = [2, 3, 0, 1, 6, 7, 4, 5];
    // 0x142f1f550: per back-pointer, the two sides and the two forward diagonals a jump checks (a diagonal's: its two
    // straight parts, then their forward diagonals).
    static readonly int[][] Sides = [[1, 3, 5, 6], [0, 2, 7, 6], [1, 3, 4, 7], [0, 2, 4, 5], [0, 1, 5, 7], [2, 1, 6, 4], [2, 3, 5, 7], [0, 3, 6, 4]];
    // 0x142f1f510: the back-pointer as a unit vector (diagonals 0.7071).
    static readonly (float X, float Y)[] Unit = [(0, 1), (1, 0), (0, -1), (-1, 0), (0.7071f, 0.7071f), (0.7071f, -0.7071f), (-0.7071f, -0.7071f), (-0.7071f, 0.7071f)];
    const byte Closed = 0x10, Blocked = 0x20, Passed = 0x80, StartDir = 8;

    // A node of the pool (16 bytes on the client): its search, the coarse waypoint it heads for (+2, the older search),
    // the flags (+3: the parent direction, Closed, Blocked / in a body, Passed) and g, h, f.
    struct Node { public int Gen; public byte Prog, Flags; public float G, H, F; }

    [ThreadStatic] static Node[]? t_nodes;
    [ThreadStatic] static int t_gen;
    [ThreadStatic] static List<(int Index, float F)>? t_heap;

    /// <summary>
    /// The path the client computes for a mover of <paramref name="size"/> (Positioned object_size; a monster's is its
    /// MonsterVarieties ObjectSize) and <paramref name="bodySize"/> (max(object_size, secondary_object_size)) from
    /// <paramref name="start"/> to <paramref name="goal"/>, for a ground Move (the Move action's range 0 and no line of
    /// sight test, 0x141986570 with the Move class 0x143401840).
    /// </summary>
    /// <param name="monster">The mover has a Monster component: a goal 10 cells or more away that is not reached is
    /// searched again with the older search.</param>
    /// <param name="minEllipse">The ellipse's least size: 20, or 50 for an object that follows a Player (0x141edc720).</param>
    public static Result Find(Area area, (int X, int Y) start, (int X, int Y) goal, int size, int bodySize,
        IReadOnlyList<Body>? bodies = null, bool monster = true, int minEllipse = 20, FallbackSearch? fallback = null)
    {
        if (goal.X < 0 || goal.X >= area.TilesWide * Tile || goal.Y < 0 || goal.Y >= area.TilesHigh * Tile)
            return new([], false, false, false);
        var search = new Search(area, start, goal, size, bodySize, bodies ?? [], minEllipse);
        if (search.StartBlocked())
            return (fallback ?? OlderSearch)(area, start, goal, size, bodySize, bodies ?? [], false) with { Fallback = true };
        var result = search.Run(out bool reached, out bool tryOlder);
        if (!reached && tryOlder && monster)
            return (fallback ?? OlderSearch)(area, start, goal, size, bodySize, bodies ?? [], true) with { Fallback = true };
        return result;
    }

    /// <summary>The older search (<c>0x141edc7d0</c>) for a normal monster: at most 100 expansions (a unique monster's
    /// or a pet's 1000: pass <see cref="Older"/> itself for those).</summary>
    public static Result OlderSearch(Area area, (int X, int Y) start, (int X, int Y) goal, int size, int bodySize,
        IReadOnlyList<Body> bodies, bool afterMiss) => Older(area, start, goal, size, bodySize, bodies, afterMiss, 100);

    /// <summary>
    /// The client's older search (<c>0x141edc7d0</c>), PoE1's engine with PoE2's pruned neighbours: an A* over the walk
    /// grid in the same window, expanding from each node only the 3 cells ahead of a straight step or the 5 of a
    /// diagonal one (all 8 from the start; tables <c>0x142f1f6b8</c> / <c>0x142f1f670</c>), at most
    /// <paramref name="limit"/> expansions (−1: none, with the ellipse instead, a Player's). A cell is open when its walk
    /// value is above the mover's size and no enemy body overlaps it (d² &lt; (mover + body size)², <c>0x141ede680</c>);
    /// a walker already inside a body may cross others at 21 a cell. A miss with the straight line blocked is searched
    /// again (<paramref name="coarse"/>) guided by a coarse path over 11.5-cell steps (at most 300 expansions). An
    /// unreached goal ends at the explored cell nearest it; the corners are kept where the line back to the last one
    /// crosses narrow ground or a body.
    /// </summary>
    /// <param name="coarse">The client's last argument: the search is guided by a coarse pass first. The jump-point
    /// search's miss of a monster's goal calls it so.</param>
    /// <param name="limit">The expansion limit: 100 for a normal monster, 1000 for a unique one (rarity 3) or a pet
    /// (PetAi), 10 when the Pathfinding's +0xd0 byte is set, −1 for a Player.</param>
    public static Result Older(Area area, (int X, int Y) start, (int X, int Y) goal, int size, int bodySize,
        IReadOnlyList<Body> bodies, bool coarse, int limit)
    {
        if (goal.X < 0 || goal.Y < 0 || goal.X >= area.TilesWide * Tile || goal.Y >= area.TilesHigh * Tile) return new([], false, false, true);
        return new OlderEngine(area, start, goal, size, bodySize, bodies, limit).Run(coarse);
    }

    sealed class Search
    {
        readonly Area _area;
        readonly (int X, int Y) _start, _goal;
        readonly int _size, _bodySize, _radius, _minEllipse;
        readonly Dictionary<(int X, int Y), List<Body>> _byTile = [];
        readonly List<Body>?[] _gathered = new List<Body>?[TileSpan * TileSpan];
        readonly (int X, int Y) _tileOrigin, _origin;
        readonly Node[] _nodes;
        readonly List<(int Index, float F)> _heap;
        readonly int _gen;
        bool _stamp;
        // The tiles gathered so far and the cells whose bodies are all gathered (0x141ee1020's two rectangles).
        (int X0, int Y0, int X1, int Y1) _tiles, _cells;
        float _h0, _ellipse;
        int _circle, _reach2, _reach, _cap;
        (int X, int Y) _mid;

        public Search(Area area, (int X, int Y) start, (int X, int Y) goal, int size, int bodySize, IReadOnlyList<Body> bodies, int minEllipse)
        {
            (_area, _start, _goal, _size, _bodySize, _minEllipse) = (area, start, goal, size, bodySize, minEllipse);
            _radius = unchecked(bodySize - 1 + area.LargestBody);
            foreach (var b in bodies)
            {
                var key = (b.X / Tile, b.Y / Tile);
                if (!_byTile.TryGetValue(key, out var list)) _byTile[key] = list = [];
                list.Add(b);
            }
            _tileOrigin = (start.X / Tile - 8, start.Y / Tile - 8);
            _origin = (start.X - Half, start.Y - Half);
            _nodes = t_nodes ??= new Node[Window * Window];
            _heap = t_heap ??= [];
            _heap.Clear();
            _gen = ++t_gen;
            // The first gather: the tiles within the bodies' reach of the start (0x141edefd7).
            int r = unchecked((int)((ulong)(long)_radius / Tile) + 1);
            int tx = start.X / Tile, ty = start.Y / Tile;
            Gather(unchecked((tx - r, ty - r, tx + r + 1, ty + r + 1)));
        }

        int Index(int x, int y) => (x - _origin.X) * Window + (y - _origin.Y);
        bool InWindow(int x, int y) => (uint)(x - _origin.X) <= 0x10f && (uint)(y - _origin.Y) <= 0x10f;

        int WalkAt(int x, int y) => _area.Walk(x, y);

        void Touch(ref Node n)
        {
            if (n.Gen != _gen) { n.Gen = _gen; n.Flags = 0; }
        }

        void Fresh(ref Node n)
        {
            if (n.Gen != _gen) n = new Node { Gen = _gen };
        }

        bool Open(ref Node n) => n.Gen == _gen && (n.Flags & Closed) == 0;

        /// <summary>0x141ee03a0 for the start: a gathered body near it overlaps the mover (d² &lt; (mover + body size)²),
        /// or the start's walk value is too low for the mover. Either sends the client to its older search.</summary>
        public bool StartBlocked()
        {
            if (_size + 1 != 0 && (uint)(_size + 1) > (uint)WalkAt(_start.X, _start.Y)) return true;
            int x0 = Math.Max(0, (_start.X - _radius) / Tile) - _tileOrigin.X, y0 = Math.Max(0, (_start.Y - _radius) / Tile) - _tileOrigin.Y;
            int x1 = Math.Min((_start.X + _radius) / Tile + 1, _area.TilesWide) - _tileOrigin.X;
            int y1 = Math.Min((_start.Y + _radius) / Tile + 1, _area.TilesHigh) - _tileOrigin.Y;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    if ((uint)x > 16 || (uint)y > 16 || _gathered[x * TileSpan + y] is not { } list) continue;
                    foreach (var b in list)
                    {
                        int dx = b.X - _start.X, dy = b.Y - _start.Y, reach = Math.Max(_bodySize + 1 + b.Size, 1) - 1;
                        if ((uint)(dx * dx + dy * dy) < (uint)(reach * reach)) return true;
                    }
                }
            return false;
        }

        // 0x141ee1020: gathers the bodies of the tiles in `rect` not gathered yet (into the 17 × 17 tiles round the
        // start) and, once the search has begun, stamps them; then the gathered rectangle is `rect`.
        void Gather((int X0, int Y0, int X1, int Y1) rect)
        {
            int tw = _area.TilesWide, th = _area.TilesHigh;
            int x0 = Math.Min(Math.Max(rect.X0, 0), tw), y0 = Math.Min(Math.Max(rect.Y0, 0), th);
            int x1 = Math.Max(x0, Math.Min(Math.Max(rect.X1, 0), tw)), y1 = Math.Max(y0, Math.Min(Math.Max(rect.Y1, 0), th));
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    if (x >= _tiles.X0 && x < _tiles.X1 && y >= _tiles.Y0 && y < _tiles.Y1) continue;
                    int rx = x - _tileOrigin.X, ry = y - _tileOrigin.Y;
                    if ((uint)rx <= 16 && (uint)ry <= 16)
                        _gathered[rx * TileSpan + ry] = _byTile.TryGetValue((x, y), out var list) ? list : null;
                    if (_stamp) StampTile(x, y);
                }
            _tiles = (x0, y0, x1, y1);
            int cx0 = x0 * Tile + _radius + 1, cy0 = y0 * Tile + _radius + 1;
            _cells = (cx0, cy0, Math.Max(cx0, x1 * Tile - _radius - 1), Math.Max(cy0, y1 * Tile - _radius - 1));
        }

        // 0x141ee1350: a jump towards `target` first gathers one more tile row or column on each side it leaves the
        // cells whose bodies are all gathered.
        void EnsureGathered(int x, int y)
        {
            if ((uint)(x - _cells.X0) < (uint)(_cells.X1 - _cells.X0) && (uint)(y - _cells.Y0) < (uint)(_cells.Y1 - _cells.Y0)) return;
            var r = _tiles;
            if (x >= _cells.X1) r.X1++;
            else if (x < _cells.X0) r.X0--;
            if (y >= _cells.Y1) r.Y1++;
            else if (y < _cells.Y0) r.Y0--;
            Gather(r);
        }

        // 0x141ee0930: every gathered body of a tile is stamped as a ring of radius mover + body size (its inside cannot
        // be reached from outside), the centre too for a radius up to 2.
        void StampTile(int tx, int ty)
        {
            if ((uint)ty >= (uint)_area.TilesHigh || (uint)tx >= (uint)_area.TilesWide) return;
            int rx = tx - _tileOrigin.X, ry = ty - _tileOrigin.Y;
            if ((uint)rx > 16 || (uint)ry > 16 || _gathered[rx * TileSpan + ry] is not { } list) return;
            foreach (var b in list)
            {
                int r = _bodySize + Math.Max(b.Size, 0), inner = r >= 3 ? r - 2 : 1;
                int outer2 = r * r, inner2 = inner * inner;
                int x = b.X, y = b.Y;
                if ((uint)r <= 2) Mark(x, y);
                for (int k = inner; k <= r; k++)
                {
                    if (!InWindowX(x)) break;
                    Mark(x, y - k);
                    Mark(x, y + k);
                }
                if (InWindowY(y))
                    for (int k = inner; k <= r; k++)
                    {
                        Mark(x - k, y);
                        Mark(x + k, y);
                    }
                for (int a = 1; a <= r; a++)
                    for (int c = 1; c <= r; c++)
                    {
                        int s = c * c + a * a;
                        if (s < inner2 || s > outer2) continue;
                        Mark(x - c, y - a);
                        Mark(x + c, y - a);
                        Mark(x - c, y + a);
                        Mark(x + c, y + a);
                    }
            }
        }

        bool InWindowX(int x) => (uint)(x - _origin.X) <= 0x10f;
        bool InWindowY(int y) => (uint)(y - _origin.Y) <= 0x10f;

        void Mark(int x, int y)
        {
            if (!InWindow(x, y)) return;
            ref var n = ref _nodes[Index(x, y)];
            Touch(ref n);
            n.Flags |= Closed | Blocked;
        }

        // 0x141ee13f0: 0 open, 1 a wall (too narrow, or a stamped body), 2 closed or outside the map or the ellipse.
        int CellTest(ref Node n, int x, int y)
        {
            if (n.Gen == _gen && (n.Flags & Closed) != 0) return (n.Flags & Blocked) != 0 ? 1 : 2;
            if ((uint)x >= (uint)(_area.TilesWide * Tile) || (uint)y >= (uint)(_area.TilesHigh * Tile))
            {
                Touch(ref n);
                n.Flags |= Closed;
                return 2;
            }
            if (_size != -1 && _size >= WalkAt(x, y))
            {
                Touch(ref n);
                n.Flags |= Closed | Blocked;
                return 1;
            }
            int mx = x - _mid.X, my = y - _mid.Y;
            if ((uint)(mx * mx + my * my) < (uint)_circle) return 0;
            int sx = x - _start.X, sy = y - _start.Y, gx = x - _goal.X, gy = y - _goal.Y;
            float sum = MathF.Sqrt(sx * sx + sy * sy) + MathF.Sqrt(gx * gx + gy * gy);
            if (_ellipse > sum) return 0;
            Touch(ref n);
            n.Flags |= Closed;
            return 2;
        }

        // 0x141edc670: the distance to the goal outside the range [0, 0], plus 0.001 × |cross| with the start's line.
        float Heuristic(int x, int y)
        {
            int wx = x - _goal.X, wy = y - _goal.Y, vx = _goal.X - _start.X, vy = _goal.Y - _start.Y;
            float d = MathF.Sqrt((uint)(wx * wx + wy * wy));
            int c = vy * wx - wy * vx;
            float cross = Math.Abs(c) * 0.001f;
            if (d > 0f) return d - 0f + cross;
            return 0f;
        }

        // 0x141ee15b0: whether the neighbour of (x, y) in `dir` is a wall; an open one not reached yet gets (x, y) as a
        // provisional parent at an infinite cost.
        bool SideWall(int x, int y, int dir)
        {
            int nx = x + Dirs[dir].X, ny = y + Dirs[dir].Y;
            if (!InWindow(nx, ny)) return false;
            ref var n = ref _nodes[Index(nx, ny)];
            if (Open(ref n)) return false;
            int t = CellTest(ref n, nx, ny);
            if (t != 0) return t == 1;
            Fresh(ref n);
            n.Flags = (byte)((n.Flags & 0xf0) | Rev[dir] | Passed);
            n.G = float.PositiveInfinity;
            return false;
        }

        void Push(int index, ref Node n, float g, float h, int dir)
        {
            Touch(ref n);
            n.G = g;
            n.H = h;
            n.F = h + g;
            n.Flags = (byte)((n.Flags & 0x70) | dir);
            HeapPush(_heap, index, n.F);
        }

        int JumpLength(int x, int y, int dir, float g, float h, float scale)
        {
            float vx = x - _goal.X, vy = y - _goal.Y;
            float dot = vy * Unit[dir].Y + vx * Unit[dir].X;
            float q = dot / ((float)(uint)_reach + h);
            float m = 0f < q ? q : 0f;
            float len = m * 5f + 3f + (g + h - _h0) * 0.2f;
            if (scale != 1f) len *= scale;
            uint l = unchecked((uint)(long)len);
            return (int)((uint)_cap < l ? (uint)_cap : l);
        }

        // 0x141ee16a0: a straight jump from (x, y) along -Dirs[dir].
        void Straight(int x, int y, int dir, float g, float h)
        {
            int sx = -Dirs[dir].X, sy = -Dirs[dir].Y;
            int len = JumpLength(x, y, dir, g, h, 1f);
            EnsureGathered(x + sx * len, y + sy * len);
            var side = Sides[dir];
            bool wallA = false, wallB = false;
            int cx = x + sx, cy = y + sy;
            for (int i = 1; ; i++, cx += sx, cy += sy)
            {
                if (!InWindow(cx, cy)) return;
                int ni = Index(cx, cy);
                ref var n = ref _nodes[ni];
                bool open = Open(ref n);
                if (!open && CellTest(ref n, cx, cy) != 0) return;
                float ng = (float)(uint)i + g;
                if (open && ng >= n.G) return;
                if (i == len)
                {
                    Push(ni, ref n, ng, Heuristic(cx, cy), dir);
                    return;
                }
                bool jump = false;
                if (wallA || SideWall(cx, cy, side[0]))
                {
                    if (!SideWall(cx, cy, side[2])) jump = true;
                    else wallA = true;
                }
                if (!jump && (wallB || SideWall(cx, cy, side[1])))
                {
                    if (!SideWall(cx, cy, side[3])) jump = true;
                    else wallB = true;
                }
                if (jump)
                {
                    Push(ni, ref n, ng, Heuristic(cx, cy), dir);
                    return;
                }
                int gx = cx - _goal.X, gy = cy - _goal.Y, d2 = gx * gx + gy * gy;
                if ((uint)d2 <= (uint)_reach2 && Heuristic(cx, cy) == 0f)
                {
                    Push(ni, ref n, ng, 0f, dir);
                    return;
                }
                Fresh(ref n);
                n.Flags = (byte)((n.Flags & 0xf0) | dir | Passed);
                n.G = ng;
            }
        }

        // 0x141ee1b10: a diagonal jump from (x, y) along -Dirs[dir], with a straight jump along each of its parts from
        // every cell it passes.
        void Diagonal(int x, int y, int dir, float g, float h)
        {
            int sx = -Dirs[dir].X, sy = -Dirs[dir].Y;
            int len = JumpLength(x, y, dir, g, h, 0.7071f);
            EnsureGathered(x + sx * len, y + sy * len);
            var side = Sides[dir];
            int cx = x + sx, cy = y + sy;
            for (int i = 1; ; i++, cx += sx, cy += sy)
            {
                if (!InWindow(cx, cy)) return;
                int ni = Index(cx, cy);
                ref var n = ref _nodes[ni];
                bool open = Open(ref n);
                if (!open && CellTest(ref n, cx, cy) != 0) return;
                float ng = (float)(uint)i * 1.4142f + g;
                if (open && ng >= n.G) return;
                float hh = Heuristic(cx, cy);
                bool stop = i == len || hh == 0f;
                if (!stop && SideWall(cx, cy, side[0]) && !SideWall(cx, cy, side[2])) stop = true;
                if (!stop && SideWall(cx, cy, side[1]) && !SideWall(cx, cy, side[3])) stop = true;
                if (stop)
                {
                    ref var p = ref _nodes[ni];
                    Push(ni, ref p, ng, hh, dir);
                    return;
                }
                Straight(cx, cy, side[0], ng, hh);
                Straight(cx, cy, side[1], ng, hh);
                ref var m = ref _nodes[ni];
                Fresh(ref m);
                m.Flags = (byte)((m.Flags & 0xf0) | dir | Passed);
                m.G = ng;
            }
        }

        // The main loop's check of a jump point's side (0x141edf968): an open side gets a provisional parent, a wall
        // starts a diagonal jump past it.
        void Forced(int x, int y, int d1, int d2, int nodeIndex)
        {
            int nx = x + Dirs[d1].X, ny = y + Dirs[d1].Y;
            if (!InWindow(nx, ny)) return;
            ref var n = ref _nodes[Index(nx, ny)];
            if (Open(ref n)) return;
            int t = CellTest(ref n, nx, ny);
            if (t == 0)
            {
                Fresh(ref n);
                n.G = float.PositiveInfinity;
                n.Flags = (byte)((n.Flags & 0xf0) | Rev[d1] | Passed);
            }
            else if (t == 1)
            {
                ref var c = ref _nodes[nodeIndex];
                Diagonal(x, y, Rev[d2], c.G, c.H);
            }
        }

        public Result Run(out bool reached, out bool tryOlder)
        {
            reached = false;
            tryOlder = false;
            _stamp = true;
            for (int y = _tiles.Y0; y < _tiles.Y1; y++)
                for (int x = _tiles.X0; x < _tiles.X1; x++)
                    StampTile(x, y);

            int vx = _goal.X - _start.X, vy = _goal.Y - _start.Y;
            _h0 = Heuristic(_start.X, _start.Y);
            int si = Index(_start.X, _start.Y);
            ref var s = ref _nodes[si];
            Touch(ref s);
            s.G = 0f;
            s.H = _h0;
            s.F = _h0 + 0f;
            s.Flags = (byte)((s.Flags & 0x70) | StartDir);
            HeapPush(_heap, si, s.F);
            var best = _start;
            float bestH = _h0;

            float span = MathF.Sqrt(vx * vx + vy * vy) * 2f;
            float clamped = 136f < span ? 136f : span;
            _ellipse = clamped < _minEllipse ? _minEllipse : clamped;
            _mid = ((_goal.X + _start.X) / 2, (_goal.Y + _start.Y) / 2);
            float c = _ellipse * 0.433f;
            _circle = unchecked((int)(long)(c * c));
            _reach = 0;
            _reach2 = 0;
            uint cap = unchecked((uint)(long)(_h0 * 0.33f));
            _cap = (int)(cap < 5 ? 5 : cap > 22 ? 22 : cap);

            (int X, int Y) end = default;
            while (_heap.Count > 0)
            {
                var (ci, cf) = HeapPop(_heap);
                ref var node = ref _nodes[ci];
                if (cf != node.F) continue;
                int cx = _origin.X + ci / Window, cy = _origin.Y + ci % Window;
                if (bestH > node.H) { best = (cx, cy); bestH = node.H; }
                if (node.H == 0f) { end = (cx, cy); reached = true; break; }
                Touch(ref node);
                node.Flags |= Closed;
                int state = node.Flags & 0xf;
                if (state == StartDir)
                {
                    for (int d = 0; d < 8; d++)
                    {
                        int nx = cx + Dirs[d].X, ny = cy + Dirs[d].Y;
                        if (!InWindow(nx, ny)) continue;
                        int ni = Index(nx, ny);
                        ref var n = ref _nodes[ni];
                        if (CellTest(ref n, nx, ny) != 0) continue;
                        Push(ni, ref n, d < 4 ? 1f : 1.4142f, Heuristic(nx, ny), Rev[d]);
                    }
                    continue;
                }
                var side = Sides[state];
                int straight = state;
                if (state >= 4)
                {
                    Diagonal(cx, cy, state, _nodes[ci].G, _nodes[ci].H);
                    Straight(cx, cy, side[0], _nodes[ci].G, _nodes[ci].H);
                    straight = side[1];
                }
                Straight(cx, cy, straight, _nodes[ci].G, _nodes[ci].H);
                Forced(cx, cy, side[0], side[2], ci);
                Forced(cx, cy, side[1], side[3], ci);
            }
            if (!reached)
            {
                // A monster's missed goal 10 cells or more away goes to the older search (0x141edfc31).
                if ((uint)(vx * vx + vy * vy) >= 100) tryOlder = true;
                end = best;
            }
            if (end == _start) return new([], reached, false, false);

            var corners = new List<(int X, int Y)> { end };
            var anchor = end;
            var p = Step(end);
            while (p != _start)
            {
                var q = Step(p);
                if (!LineClear(q, anchor))
                {
                    if (corners.Count == MaxWaypoints) return new([], reached, false, false);
                    anchor = p;
                    corners.Add(p);
                }
                p = q;
            }
            if (corners.Count == MaxWaypoints) return new([], reached, false, false);
            corners.Add(_start);
            corners.Reverse();
            bool found = reached || !TerrainLineBlocked(_start, _goal);
            return new(corners, reached, found, false);
        }

        (int X, int Y) Step((int X, int Y) c)
        {
            int dir = _nodes[Index(c.X, c.Y)].Flags & 0xf;
            return (c.X + Dirs[dir].X, c.Y + Dirs[dir].Y);
        }

        // 0x141eeb010: the line between two cells is clear of narrow ground and of stamped bodies and walls.
        bool LineClear((int X, int Y) a, (int X, int Y) b)
        {
            foreach (var (x, y) in ClientPathfinder.Line(a, b))
            {
                if (_size != -1 && _size >= WalkAt(x, y)) return false;
                if (!InWindow(x, y)) return false;
                ref var n = ref _nodes[Index(x, y)];
                if (n.Gen == _gen && (n.Flags & Closed) != 0 && (n.Flags & Blocked) != 0) return false;
            }
            return true;
        }

        // 0x141d1d070: the straight line from start to goal crosses ground too narrow for the mover.
        bool TerrainLineBlocked((int X, int Y) a, (int X, int Y) b)
        {
            if (_size + 1 == 0) return false;
            foreach (var (x, y) in ClientPathfinder.Line(a, b))
                if ((uint)(_size + 1) > (uint)WalkAt(x, y)) return true;
            return false;
        }
    }

    // 0x142f1f6b8 / 0x142f1f670: the older search's neighbours per parent direction (8: the start, all of them).
    static readonly int[][] Ahead = [[6, 2, 5], [6, 3, 7], [7, 0, 4], [5, 1, 4], [6, 2, 5, 3, 7], [6, 3, 7, 0, 4], [5, 1, 7, 0, 4], [6, 2, 5, 1, 4], [6, 2, 5, 3, 1, 7, 0, 4]];

    sealed class OlderEngine((int X, int Y) start, (int X, int Y) goal, Area area, int size, int bodySize, IReadOnlyList<Body> bodies, int limit)
    {
        public OlderEngine(Area area, (int X, int Y) start, (int X, int Y) goal, int size, int bodySize, IReadOnlyList<Body> bodies, int limit)
            : this(start, goal, area, size, bodySize, bodies, limit) { }

        readonly Node[] _nodes = t_nodes ??= new Node[Window * Window];
        readonly List<(int Index, float F)> _heap = t_heap ??= [];
        // The coarse waypoints, the found coarse cell first, and the path length from each to the goal (0x1445deea0 /
        // 0x1445deeb8).
        readonly List<(int X, int Y)> _coarse = [];
        readonly List<float> _coarseLength = [];
        int _gen;

        int WalkAt(int x, int y) => (uint)x < (uint)area.Width && (uint)y < (uint)area.Height ? area.Walk(x, y) : 0;
        bool TooNarrow(int x, int y) => size + 1 != 0 && (uint)(size + 1) > (uint)WalkAt(x, y);

        void Touch(ref Node n)
        {
            if (n.Gen != _gen) { n.Gen = _gen; n.Flags = 0; }
        }

        // 0x141d1d070: the line between two cells crosses ground too narrow for the mover.
        bool LineBlocked((int X, int Y) a, (int X, int Y) b)
        {
            if (size + 1 == 0) return false;
            foreach (var (x, y) in ClientPathfinder.Line(a, b))
                if (TooNarrow(x, y)) return true;
            return false;
        }

        // 0x141ede210 / 0x141ede680: an enemy body on the tiles within the largest body's reach overlaps the cell (whole
        // cells, d² < (mover + body size)²).
        bool InBody(int x, int y)
        {
            int r = bodySize - 1 + area.LargestBody;
            int tx0 = Math.Min(Math.Max((x - r) / Tile, 0), area.TilesWide), ty0 = Math.Min(Math.Max((y - r) / Tile, 0), area.TilesHigh);
            int tx1 = Math.Min(Math.Max((x + r) / Tile + 1, 0), area.TilesWide), ty1 = Math.Min(Math.Max((y + r) / Tile + 1, 0), area.TilesHigh);
            foreach (var b in bodies)
            {
                int bx = b.X / Tile, by = b.Y / Tile;
                if (bx < tx0 || bx >= tx1 || by < ty0 || by >= ty1) continue;
                int dx = b.X - x, dy = b.Y - y, reach = Math.Max(bodySize + 1 + b.Size, 1) - 1;
                if ((uint)(dx * dx + dy * dy) < (uint)(reach * reach)) return true;
            }
            return false;
        }

        bool LineInBody((int X, int Y) a, (int X, int Y) b)
        {
            foreach (var (x, y) in ClientPathfinder.Line(a, b))
                if (InBody(x, y)) return true;
            return false;
        }

        // 0x141edc670 for the range [0, 0].
        float Heuristic(int x, int y)
        {
            int wx = x - goal.X, wy = y - goal.Y, vx = goal.X - start.X, vy = goal.Y - start.Y;
            float d = MathF.Sqrt((uint)(wx * wx + wy * wy));
            float cross = Math.Abs(vy * wx - wy * vx) * 0.001f;
            return d > 0f ? d - 0f + cross : 0f;
        }

        static float Distance((int X, int Y) a, (int X, int Y) b) =>
            MathF.Sqrt((uint)((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)));

        // 0x141edea10: the coarse waypoint a cell heads for (an index into _coarse + 1; 0 = the goal itself).
        byte Progress(byte index, (int X, int Y) cell)
        {
            static uint D2((int X, int Y) a, (int X, int Y) b) => (uint)((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            if (index >= 1 && D2(_coarse[index - 1], cell) < 0x90 && !LineBlocked(_coarse[index - 1], cell)) return (byte)(index - 1);
            if (index >= 2 && D2(_coarse[index - 2], cell) < 0x90)
                return LineBlocked(_coarse[index - 2], cell) ? index : (byte)(index - 2);
            return index;
        }

        float Guided(int x, int y, byte progress)
        {
            float h = Heuristic(x, y);
            if (h > 0f && progress != 0) h = Distance((x, y), _coarse[progress - 1]) + _coarseLength[progress - 1];
            return h;
        }

        public Result Run(bool coarse)
        {
            bool lineBlocked = LineBlocked(start, goal);
            // [rsp+0x75]: the result stands even unreached; [rsp+0x74]: a miss is searched again with the coarse pass.
            bool lineClear = !coarse && !lineBlocked;
            bool retry = !coarse && lineBlocked && limit != -1;
            _coarse.Clear();
            _coarseLength.Clear();
            if (coarse) CoarsePass();

            _gen = ++t_gen;
            _heap.Clear();
            int vx = goal.X - start.X, vy = goal.Y - start.Y;
            float span = MathF.Sqrt(vx * vx + vy * vy) * 2f, clamped = 136f < span ? 136f : span;
            float ellipse = clamped < 20f ? 20f : clamped;
            bool startBlocked = TooNarrow(start.X, start.Y) || InBody(start.X, start.Y);
            int Index(int x, int y) => (x - start.X + Half) * Window + (y - start.Y + Half);

            int si = Index(start.X, start.Y);
            ref var s = ref _nodes[si];
            byte p0 = Progress(_coarse.Count == 0 ? (byte)0 : (byte)(_coarse.Count - 1), start);
            s.Prog = p0;
            float h0 = Heuristic(start.X, start.Y);
            if (h0 > 0f && p0 != 0) h0 = Distance(start, _coarse[p0 - 1]) + _coarseLength[p0 - 1];
            Touch(ref s);
            s.G = 0f;
            s.H = h0;
            s.F = h0 + 0f;
            s.Flags = (byte)((s.Flags & 0x70) | StartDir | (startBlocked ? Blocked : 0));
            HeapPush(_heap, si, s.F);

            var best = start;
            float bestH = h0;
            bool reached = false;
            (int X, int Y) end = default;
            uint expansions = 0;
            while (_heap.Count > 0)
            {
                var (ci, cf) = HeapPop(_heap);
                ref var c = ref _nodes[ci];
                if (cf != c.F) continue;
                int cx = start.X - Half + ci / Window, cy = start.Y - Half + ci % Window;
                if (bestH > c.H) { best = (cx, cy); bestH = c.H; }
                if (c.H == 0f) { end = (cx, cy); reached = true; break; }
                if (++expansions > (uint)limit) break;
                Touch(ref c);
                c.Flags |= Closed;
                foreach (int d in Ahead[c.Flags & 0xf])
                {
                    int nx = cx + Dirs[d].X, ny = cy + Dirs[d].Y;
                    if ((uint)(nx - start.X + Half) > 0x10f || (uint)(ny - start.Y + Half) > 0x10f) continue;
                    int ni = Index(nx, ny);
                    ref var n = ref _nodes[ni];
                    if (n.Gen == _gen && (n.Flags & Closed) != 0) continue;
                    float step = d >= 4 ? 1.4142f : 1f;
                    if (n.Gen == _gen)
                    {
                        float g = ((n.Flags & Blocked) != 0 ? 21f : step) + c.G;
                        if (!(n.G > g)) continue;
                        byte p = Progress(c.Prog, (nx, ny));
                        n.Prog = p;
                        float h = Guided(nx, ny, p);
                        n.G = g;
                        n.H = h;
                        n.F = h + g;
                        n.Flags = (byte)((n.Flags & 0x70) | Rev[d]);
                        HeapPush(_heap, ni, n.F);
                        continue;
                    }
                    if (limit == -1)
                    {
                        int sx = nx - start.X, sy = ny - start.Y, gx = nx - goal.X, gy = ny - goal.Y;
                        if (!(ellipse > MathF.Sqrt(sx * sx + sy * sy) + MathF.Sqrt(gx * gx + gy * gy))) continue;
                    }
                    if (TooNarrow(nx, ny))
                    {
                        Touch(ref n);
                        n.Flags |= Closed;
                        continue;
                    }
                    bool inBody = InBody(nx, ny);
                    if (inBody && (c.Flags & Blocked) == 0)
                    {
                        Touch(ref n);
                        n.Flags |= Closed;
                        continue;
                    }
                    bool penalty = inBody && (c.Flags & Blocked) != 0;
                    float ng = (penalty ? 21f : step) + c.G;
                    byte np = Progress(c.Prog, (nx, ny));
                    n.Prog = np;
                    float nh = Guided(nx, ny, np);
                    Touch(ref n);
                    n.G = ng;
                    n.H = nh;
                    n.F = ng + nh;
                    n.Flags = (byte)((n.Flags & 0x70) | Rev[d] | (penalty ? Blocked : 0));
                    HeapPush(_heap, ni, n.F);
                }
            }
            if (!reached && retry) return Run(coarse: true);
            if (!reached) end = best;
            if (end == start) return new([], reached, false, true);

            (int X, int Y) Step((int X, int Y) p) => (p.X + Dirs[_nodes[Index(p.X, p.Y)].Flags & 0xf].X, p.Y + Dirs[_nodes[Index(p.X, p.Y)].Flags & 0xf].Y);
            var corners = new List<(int X, int Y)> { end };
            var anchor = end;
            var at = Step(end);
            while (at != start)
            {
                var q = Step(at);
                bool terrain = LineBlocked(q, anchor), body = LineInBody(q, anchor);
                if (terrain || body)
                {
                    if (corners.Count == MaxWaypoints) return new([], reached, false, true);
                    anchor = at;
                    corners.Add(at);
                }
                at = q;
            }
            if (corners.Count == MaxWaypoints) return new([], reached, false, true);
            corners.Add(start);
            corners.Reverse();
            return new(corners, reached, reached || lineClear || _coarse.Count > 0, true);
        }

        // The coarse pass: an A* over cells of 11.5 grid units ((c × 23) / 2) from the start's coarse cell and three of its
        // neighbours that a straight line from the start reaches, through cells within 136 of the goal, at most 300
        // expansions; a coarse cell with h < 23 that sees the goal ends it, and its chain back to a seed becomes the
        // guiding waypoints.
        void CoarsePass()
        {
            _gen = ++t_gen;
            _heap.Clear();
            (int X, int Y) c0 = (start.X * 2 / Tile, start.Y * 2 / Tile);
            static (int X, int Y) Pos((int X, int Y) c) => (c.X * Tile / 2, c.Y * Tile / 2);
            int Index((int X, int Y) c) => (c.X - c0.X + Half) * Window + (c.Y - c0.Y + Half);
            foreach (int d in new[] { -1, 0, 1, 4 })
            {
                var c = d < 0 ? c0 : (c0.X + Dirs[d].X, c0.Y + Dirs[d].Y);
                var p = Pos(c);
                if (LineBlocked(start, p)) continue;
                int i = Index(c);
                ref var n = ref _nodes[i];
                float h = Heuristic(p.X, p.Y), g = Distance(start, p);
                Touch(ref n);
                n.G = g;
                n.H = h;
                n.F = g + h;
                n.Flags = (byte)((n.Flags & 0x70) | StartDir);
                HeapPush(_heap, i, n.F);
            }
            int expansions = 0;
            while (_heap.Count > 0)
            {
                var (ci, cf) = HeapPop(_heap);
                ref var node = ref _nodes[ci];
                if (cf != node.F) continue;
                (int X, int Y) c = (c0.X - Half + ci / Window, c0.Y - Half + ci % Window);
                var p = Pos(c);
                if (23f > node.H && !LineBlocked(p, goal))
                {
                    float length = 0f;
                    var prev = goal;
                    int i = ci;
                    while (true)
                    {
                        (int X, int Y) cc = (c0.X - Half + i / Window, c0.Y - Half + i % Window);
                        var pos = Pos(cc);
                        length += Distance(pos, prev);
                        prev = pos;
                        _coarse.Add(pos);
                        _coarseLength.Add(length);
                        int dir = _nodes[i].Flags & 0xf;
                        if (dir == StartDir) break;
                        int ix = i / Window + Dirs[dir].X, iy = i % Window + Dirs[dir].Y;
                        if ((uint)ix > 0x10f || (uint)iy > 0x10f) break;
                        i = ix * Window + iy;
                    }
                    return;
                }
                if (++expansions > 300) return;
                Touch(ref node);
                node.Flags |= Closed;
                foreach (int d in Ahead[node.Flags & 0xf])
                {
                    (int X, int Y) nc = (c.X + Dirs[d].X, c.Y + Dirs[d].Y);
                    if ((uint)(nc.X - c0.X + Half) > 0x10f || (uint)(nc.Y - c0.Y + Half) > 0x10f) continue;
                    int ni = Index(nc);
                    ref var n = ref _nodes[ni];
                    if (n.Gen == _gen && (n.Flags & Closed) != 0) continue;
                    var np = Pos(nc);
                    if (Math.Abs(np.X - goal.X) >= Half || Math.Abs(np.Y - goal.Y) >= Half) continue;
                    if (LineBlocked(p, np)) continue;
                    float g = (d >= 4 ? 16.2634f : 11.5f) + node.G;
                    if (n.Gen == _gen && !(n.G > g)) continue;
                    float h = Heuristic(np.X, np.Y);
                    Touch(ref n);
                    n.G = g;
                    n.H = h;
                    n.F = h + g;
                    n.Flags = (byte)((n.Flags & 0x70) | Rev[d]);
                    HeapPush(_heap, ni, n.F);
                }
            }
        }
    }

    // MSVC std::push_heap / std::pop_heap with the comparator a.F > b.F (0x1419d1f90 / 0x1419d1e20 / 0x1419d1e10).
    static bool Less((int, float F) a, (int, float F) b) => a.F > b.F;

    static void HeapPush(List<(int Index, float F)> heap, int index, float f)
    {
        heap.Add((index, f));
        SiftUp(heap, heap.Count - 1, (index, f));
    }

    static void SiftUp(List<(int Index, float F)> heap, int hole, (int Index, float F) val)
    {
        while (0 < hole)
        {
            int idx = (hole - 1) >> 1;
            if (!Less(heap[idx], val)) break;
            heap[hole] = heap[idx];
            hole = idx;
        }
        heap[hole] = val;
    }

    static (int Index, float F) HeapPop(List<(int Index, float F)> heap)
    {
        int last = heap.Count - 1;
        var first = heap[0];
        if (last >= 1)
        {
            var val = heap[last];
            heap[last] = first;
            int bottom = last, hole = 0, maxNonLeaf = (bottom - 1) >> 1;
            while (hole < maxNonLeaf)
            {
                int idx = 2 * hole + 2;
                if (Less(heap[idx], heap[idx - 1])) idx--;
                heap[hole] = heap[idx];
                hole = idx;
            }
            if (hole == maxNonLeaf && bottom % 2 == 0)
            {
                heap[hole] = heap[bottom - 1];
                hole = bottom - 1;
            }
            SiftUp(heap, hole, val);
        }
        heap.RemoveAt(last);
        return first;
    }
}
