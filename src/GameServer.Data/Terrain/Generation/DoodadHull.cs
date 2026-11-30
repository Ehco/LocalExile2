using System.Globalization;

namespace GameServer.Data.Terrain.Generation;

/// <summary>One section of a doodad's collision (the .ao's <c>Hull</c> component, parser <c>0x141e02690</c>, 0x80-byte
/// records): per layer (0 walk, 1 projectiles) its triangles (x, y three times, in cells around the doodad) and circles
/// (x, y, radius). Shapes before any <c>section</c> line go into the first, unnamed section.</summary>
public sealed class HullSection(string name)
{
    public string Name { get; } = name;
    public List<float[]>[] Triangles { get; } = [[], []];
    public List<(float X, float Y, float R)>[] Circles { get; } = [[], []];
}

/// <summary>A doodad's collision: the <c>Hull</c> block of its .ao (or of the .ao it extends): <c>walk_tri</c> /
/// <c>proj_tri</c> = "x1 y1 x2 y2 x3 y3", <c>walk_circle</c> / <c>proj_circle</c> = "x y r", <c>section</c> = "name".
/// The height shapes (<c>height_tri</c>, …) do not touch the walkability grids.</summary>
public sealed class DoodadHull
{
    public List<HullSection> Sections { get; } = [new("")];

    /// <summary>PoE2 <c>disable_rotation = true</c> (hull +0x88): the stamps (<c>0x141d26270</c> triangles,
    /// <c>0x141d264f0</c> circles) take cos 1, sin 0 instead of the doodad's angle; scale and mirror still apply.</summary>
    public bool DisableRotation { get; private set; }

    public bool IsEmpty => Sections.All(s => s.Triangles.All(l => l.Count == 0) && s.Circles.All(l => l.Count == 0));

    /// <summary>The Hull of an .ao, following <c>extends</c> while a file has none; null without one.</summary>
    public static DoodadHull? Load(Func<string, string?> text, string path)
    {
        for (int depth = 0; depth < 16 && path.Length > 0; depth++)
        {
            var source = text(path);
            if (source is null) return null;
            var lines = TerrainText.Lines(source);
            if (Parse(lines) is { } hull) return hull;
            string? parent = lines.Select(l => l.Trim()).Where(l => l.StartsWith("extends ", StringComparison.Ordinal))
                .Select(l => TerrainText.Tokenize(l).Skip(1).FirstOrDefault().Text).FirstOrDefault();
            if (parent is null || parent == "nothing") return null;
            path = parent.EndsWith(".ao", StringComparison.OrdinalIgnoreCase) ? parent : parent + ".ao";
        }
        return null;
    }

    static DoodadHull? Parse(string[] lines)
    {
        int at = Array.FindIndex(lines, l => l.Trim() == "Hull");
        if (at < 0) return null;
        var hull = new DoodadHull();
        int depth = 0;
        for (int i = at + 1; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line == "{") { depth++; continue; }
            if (line == "}") { if (--depth <= 0) break; continue; }
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            string key = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim().Trim('"');
            var section = hull.Sections[^1];
            if (key == "section") { hull.Sections.Add(new HullSection(value)); continue; }
            // PoE2 (Steam build 26744644): "disable_rotation = true" (0x141d7bb00 sets the hull's +0x88) and
            // "material_section = <.mat>" (0x141d7ae80, no collision). Other keys are not shapes either.
            if (key == "disable_rotation") { hull.DisableRotation = value == "true" || value == "1"; continue; }
            if (key is not ("walk_tri" or "proj_tri" or "walk_circle" or "proj_circle")) continue;
            float[] n = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(v => float.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
            switch (key)
            {
                case "walk_tri" when n.Length >= 6: section.Triangles[0].Add(n[..6]); break;
                case "proj_tri" when n.Length >= 6: section.Triangles[1].Add(n[..6]); break;
                case "walk_circle" when n.Length >= 3: section.Circles[0].Add((n[0], n[1], n[2])); break;
                case "proj_circle" when n.Length >= 3: section.Circles[1].Add((n[0], n[1], n[2])); break;
            }
        }
        return hull;
    }
}

/// <summary>One placed doodad as the walkability needs it: the .ao, its cell, angle (radians), scale and mirror.</summary>
public readonly record struct PlacedDoodad(string Model, int X, int Y, float Angle, float Scale = 1, bool Mirrored = false);

public sealed partial class Walkability
{
    /// <summary><c>0x141d876e0</c>: a doodad's collision. The walk grid takes its walk shapes, then both grids its
    /// projectile shapes (<c>0x141d91100</c>: each point turned by the angle — x mirrored first when mirrored — and
    /// scaled; triangles rasterised at 1/16 cell, <c>0x141d99da0</c>; circles as the cells within the radius).</summary>
    public void Stamp(DoodadHull hull, PlacedDoodad d)
    {
        if (Poe2Collision)
        {
            StampPoe2(hull, d);
            return;
        }
        foreach (var (grid, shapes) in new[] { (0, 0), (0, 1), (1, 1) })
            foreach (var section in hull.Sections)
            {
                float c = MathF.Cos(d.Angle) * d.Scale, s = MathF.Sin(d.Angle) * d.Scale;
                float xx = d.Mirrored ? -c : c, yx = -s, xy = d.Mirrored ? -s : s, yy = c;
                (float, float) Turn(float x, float y) => (x * xx + y * yx, x * xy + y * yy);
                int swap = d.Mirrored ? 1 : 0;
                foreach (var t in section.Triangles[shapes])
                {
                    var a = Turn(t[0], t[1]);
                    var b = Turn(t[2 + 2 * swap], t[3 + 2 * swap]);
                    var e = Turn(t[4 - 2 * swap], t[5 - 2 * swap]);
                    Triangle(a, b, e, (x, y) => Block(grid, d.X + x, d.Y + y));
                }
                foreach (var (cx, cy, r) in section.Circles[shapes])
                {
                    var (px, py) = Turn(cx, cy);
                    float radius = d.Scale * r;
                    int ox = (int)MathF.Floor(px + 0.5f), oy = (int)MathF.Floor(py + 0.5f);
                    int extent = (int)MathF.Floor(radius + 0.5f), squared = (int)MathF.Floor(radius * radius + 0.5f);
                    for (int dy = -extent; dy <= extent; dy++)
                        for (int dx = -extent; dx <= extent; dx++)
                            if (dx * dx + dy * dy < squared) Block(grid, d.X + ox + dx, d.Y + oy + dy);
                }
            }
    }

    /// <summary><c>0x141d99da0</c>: the cells a triangle covers, in 1/16 cells with a top-left rule (cell (x, y) is the
    /// sample at 16·x, 16·y), the corners put in counter-clockwise order first.</summary>
    static void Triangle((float X, float Y) p1, (float X, float Y) p2, (float X, float Y) p3, Action<int, int> cell)
    {
        static int F(float v) => (int)MathF.Floor(v * 16 + 0.5f);
        int x1 = F(p1.X), y1 = F(p1.Y), x2 = F(p2.X), y2 = F(p2.Y), x3 = F(p3.X), y3 = F(p3.Y);
        if (p2.X * p3.Y + p1.X * p2.Y + p3.X * p1.Y <= p1.X * p3.Y + p2.X * p1.Y + p3.X * p2.Y)
            (x1, y1, x3, y3) = (x3, y3, x1, y1);
        int dx12 = x2 - x1, dx23 = x3 - x2, dx31 = x1 - x3;
        int dy23 = y3 - y2, dy12 = y2 - y1, dy31 = y1 - y3;
        int minX = (Math.Min(Math.Min(x1, x2), x3) + 15) >> 4, maxX = (Math.Max(Math.Max(x1, x2), x3) + 15) >> 4;
        int minY = (Math.Min(Math.Min(y1, y2), y3) + 15) >> 4, maxY = (Math.Max(Math.Max(y1, y2), y3) + 15) >> 4;
        if (maxY == minY || maxX == minX) return;
        int c1 = x3 * dy23 - y3 * dx23, c2 = x2 * dy12 - y2 * dx12, c3 = x1 * dy31 - y1 * dx31;
        if (dy23 < 0 || (dy23 == 0 && dx23 > 0)) c1++;
        if (dy12 < 0 || (dy12 == 0 && dx12 > 0)) c2++;
        if (dy31 < 0 || (dy31 == 0 && dx31 > 0)) c3++;
        c1 += minY * 16 * dx23 - minX * 16 * dy23;
        c2 += minY * 16 * dx12 - minX * 16 * dy12;
        c3 += minY * 16 * dx31 - minX * 16 * dy31;
        for (int y = minY; y <= maxY; y++)
        {
            int e1 = c1, e2 = c2, e3 = c3;
            for (int x = minX; x <= maxX; x++)
            {
                if (e1 >= 0 && e2 >= 0 && e3 >= 0) cell(x, y);
                e1 -= dy23 * 16;
                e2 -= dy12 * 16;
                e3 -= dy31 * 16;
            }
            c1 += dx23 * 16;
            c2 += dx12 * 16;
            c3 += dx31 * 16;
        }
    }

    /// <summary>The PoE2 client's doodad collision (Steam build 26744644; Agents/docs/re/011-level-generation.md §6c).</summary>
    public bool Poe2Collision { get; set; }

    /// <summary>The PoE2 stamp <c>0x141d1d650</c>: each grid takes both layers' shapes (walk and projectile, grid 1 the
    /// walk shapes too), turned and scaled as in PoE1 (<c>0x141d26270</c> triangles, <c>0x141d264f0</c> circles). The
    /// falloff is no longer the blocked cells' Chebyshev ring but the shape's own distance, every write taking the lower
    /// value (5 counts as above all):
    /// <list type="bullet">
    /// <item>A triangle (<c>0x141d1dd60</c>; skipped when two corners are equal): its cells (<c>0x141d2a3d0</c>, the
    /// rasteriser of <see cref="Triangle"/>) become 0. Each corner's cell (the corner truncated) becomes 0, the cells
    /// around it within 4 take round(distance) (the table at <c>0x1434d4d50</c>). Each side is pushed out by 4 cells,
    /// away from the third corner, and the two triangles of that band (<c>0x141d25ee0</c>) take round(distance from the
    /// side's line) (<c>0x141d1e1f0</c>; 0 blocks).</item>
    /// <item>A circle: around its rounded centre, the cells with dx² + dy² &lt; round((r + 4)²) take
    /// ceil(distance from the true centre − r) (<c>0x141d1e400</c>; ≤ 0 blocks).</item>
    /// </list></summary>
    void StampPoe2(DoodadHull hull, PlacedDoodad d)
    {
        float angle = hull.DisableRotation ? 0 : d.Angle;
        float c = MathF.Cos(angle) * d.Scale, s = MathF.Sin(angle) * d.Scale;
        float xx = d.Mirrored ? -c : c, yx = -s, xy = d.Mirrored ? -s : s, yy = c;
        (float X, float Y) Turn(float x, float y) => (x * xx + y * yx, x * xy + y * yy);
        int swap = d.Mirrored ? 1 : 0;
        for (int grid = 0; grid < 2; grid++)
            for (int shapes = 0; shapes < 2; shapes++)
                foreach (var section in hull.Sections)
                {
                    foreach (var t in section.Triangles[shapes])
                        TrianglePoe2(grid, d.X, d.Y, Turn(t[0], t[1]), Turn(t[2 + 2 * swap], t[3 + 2 * swap]), Turn(t[4 - 2 * swap], t[5 - 2 * swap]));
                    foreach (var (cx, cy, r) in section.Circles[shapes])
                    {
                        var (px, py) = Turn(cx, cy);
                        float radius = d.Scale * r, outer = radius + 5 - 1;
                        int ox = (int)MathF.Floor(px + 0.5f), oy = (int)MathF.Floor(py + 0.5f);
                        int extent = (int)MathF.Floor(outer + 0.5f), squared = (int)MathF.Floor(outer * outer + 0.5f);
                        for (int dy = -extent; dy <= extent; dy++)
                            for (int dx = -extent; dx <= extent; dx++)
                            {
                                if (dx * dx + dy * dy >= squared) continue;
                                int x = ox + dx, y = oy + dy;
                                float ex = x - px, ey = y - py;
                                Lower(grid, d.X + x, d.Y + y, (int)MathF.Ceiling(MathF.Sqrt(ex * ex + ey * ey) - radius));
                            }
                    }
                }
    }

    /// <summary><c>0x1434d4d50</c>: the cells within 4 of a triangle corner and their rounded distance.</summary>
    static readonly (int Dx, int Dy, int Value)[] CornerRing = BuildCornerRing();

    static (int, int, int)[] BuildCornerRing()
    {
        var ring = new List<(int, int, int)>();
        for (int dx = -4; dx <= 4; dx++)
            for (int dy = -4; dy <= 4; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist <= 4) ring.Add((dx, dy, (int)MathF.Floor(dist + 0.5f)));
            }
        return [.. ring];
    }

    void TrianglePoe2(int grid, int px, int py, (float X, float Y) a, (float X, float Y) b, (float X, float Y) e)
    {
        if (a == b || a == e || b == e) return;
        Triangle(a, b, e, (x, y) => Lower(grid, px + x, py + y, 0));
        (float X, float Y)[] v = [a, b, e];
        for (int i = 0; i < 3; i++)
        {
            var p = v[i];
            int vx = px + (int)p.X, vy = py + (int)p.Y;
            Lower(grid, vx, vy, 0);
            foreach (var (dx, dy, value) in CornerRing) Lower(grid, vx + dx, vy + dy, value);
            var q = v[(i + 1) % 3];
            var o = v[(i + 2) % 3];
            float ex = q.X - p.X, ey = q.Y - p.Y, len = MathF.Sqrt(ex * ex + ey * ey);
            float dirX = len > 0 ? ex * (1 / len) : 0, dirY = len > 0 ? ey * (1 / len) : 0;
            float nx = -dirY * 4, ny = dirX * 4;
            if (nx * (o.X - p.X) + ny * (o.Y - p.Y) >= 0) (nx, ny) = (-nx, -ny);
            (float, float) p2 = (p.X + nx, p.Y + ny), q2 = (q.X + nx, q.Y + ny);
            void Band(int x, int y)
            {
                float wx = x - p.X, wy = y - p.Y;
                float t = dirX * wx + dirY * wy;
                float rx = wx - dirX * t, ry = wy - dirY * t;
                Lower(grid, px + x, py + y, (int)MathF.Floor(MathF.Sqrt(rx * rx + ry * ry) + 0.5f));
            }
            Triangle(p, p2, q, Band);
            Triangle(p2, q2, q, Band);
        }
    }

    /// <summary>The PoE2 write (<c>0x141d1e1f0</c> / <c>0x141d1e400</c>): value ≤ 0 blocks the cell, else the cell keeps
    /// the lower of its value (5 above all) and this one.</summary>
    void Lower(int grid, int x, int y, int value)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return;
        var layer = grid == 0 ? Walk : Projectile;
        int i = y * Width + x;
        if (value <= 0) { layer[i] = 0; return; }
        int current = layer[i] == 5 ? 0xff : layer[i];
        if (value < current) layer[i] = (byte)Math.Min(value, 15);
    }

    /// <summary><c>0x141d87da0</c>: a cell of grid 0 (walk) or 1 (projectiles) that is not blocked yet becomes 0, and
    /// the cells within 4 of it (Chebyshev) take their distance when lower.</summary>
    void Block(int grid, int x, int y)
    {
        var layer = grid == 0 ? Walk : Projectile;
        if (x < 0 || y < 0 || x >= Width || y >= Height || layer[y * Width + x] == 0) return;
        for (int ny = Math.Max(0, y - 4); ny < Math.Min(Height, y + 5); ny++)
            for (int nx = Math.Max(0, x - 4); nx < Math.Min(Width, x + 5); nx++)
            {
                int i = ny * Width + nx;
                layer[i] = Math.Min(layer[i], (byte)Math.Max(Math.Abs(nx - x), Math.Abs(ny - y)));
            }
    }
}
