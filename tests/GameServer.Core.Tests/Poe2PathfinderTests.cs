using System.Text.Json;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// The PoE2 client's path search (<see cref="Poe2Pathfinder"/>, 0x141edeb10) against the client's own machine code: the
/// vectors in <see cref="Poe2PathfinderVectors"/> are the client's search run under an emulator on generated walk grids
/// (scripts/re/poe2/pathfind_vectors.py, Steam build 26744644), the grid from the case's seed (<see cref="Grid"/>, the
/// script's generator), the start, goal, mover size, the bodies and the terrain's largest body; the client's waypoints,
/// its reached flag and its result. PORTING-POE2.md, "The client's monster path search".
/// </summary>
public class Poe2PathfinderTests
{
    /// <summary>pathfind_vectors.py's Lcg.</summary>
    sealed class Lcg(ulong seed)
    {
        ulong _x = unchecked(seed * 0x9E3779B97F4A7C15UL + 1);
        public int Next(int n)
        {
            _x = unchecked(_x * 6364136223846793005UL + 1442695040888963407UL);
            return (int)((_x >> 33) % (ulong)n);
        }
    }

    /// <summary>pathfind_vectors.py's grid: open ground (5) with rectangles of walls (0) and narrow ground (1–4).</summary>
    internal static byte[] Grid(int seed, int tiles)
    {
        var r = new Lcg((ulong)seed);
        int w = tiles * 23, h = w;
        var cells = new byte[w * h];
        Array.Fill(cells, (byte)5);
        int n = r.Next(40) + 30;
        for (int i = 0; i < n; i++)
        {
            int x0 = r.Next(w), y0 = r.Next(h), rw = r.Next(14) + 1, rh = r.Next(14) + 1, v = r.Next(9);
            if (v >= 5) v = 0;
            for (int y = y0; y < Math.Min(h, y0 + rh); y++)
                for (int x = x0; x < Math.Min(w, x0 + rw); x++)
                    cells[y * w + x] = (byte)v;
        }
        return cells;
    }

    internal sealed record Case(int Seed, int Tiles, int Size, int Gather, int[] Start, int[] Goal, BodyCase[] Bodies, Outcome Out);
    internal sealed record BodyCase(int X, int Y, int Size, int Secondary);
    internal sealed record Outcome(int Ok, int Reached, int[][] Path, int Fallback);

    internal static IReadOnlyList<Case> Cases()
    {
        var json = Environment.GetEnvironmentVariable("POE2_PATH_VECTORS") is { Length: > 0 } file ? File.ReadAllText(file) : Poe2PathfinderVectors.Json;
        return [.. JsonSerializer.Deserialize<Case[]>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Where(c => c.Out is not null)];
    }

    static Poe2Pathfinder.Result Run(Case c)
    {
        int w = c.Tiles * 23;
        var area = Poe2Pathfinder.Area.FromGrid(Grid(c.Seed, c.Tiles), w, w, c.Gather);
        var bodies = c.Bodies.Select(b => new Poe2Pathfinder.Body(b.X, b.Y, Math.Max(b.Size, b.Secondary))).ToList();
        return Poe2Pathfinder.Find(area, (c.Start[0], c.Start[1]), (c.Goal[0], c.Goal[1]), c.Size, c.Size, bodies);
    }

    static string Describe(IEnumerable<(int X, int Y)> path) => string.Join(" ", path.Select(p => $"{p.X},{p.Y}"));

    [Fact]
    public void JumpPointSearchMatchesTheClient() => Compare(c => c.Out.Fallback == 0);

    [Fact]
    public void OlderSearchMatchesTheClient() => Compare(c => c.Out.Fallback != 0);

    static void Compare(Func<Case, bool> which)
    {
        var bad = new List<string>();
        int n = 0;
        foreach (var c in Cases().Where(which))
        {
            n++;
            var got = Run(c);
            var want = c.Out.Path.Select(p => (p[0], p[1])).Reverse().ToList();
            if (got.Fallback != (c.Out.Fallback != 0) || !got.Waypoints.SequenceEqual(want) || got.Reached != (c.Out.Reached != 0) || got.Found != (c.Out.Ok != 0))
                bad.Add($"seed {c.Seed} {c.Start[0]},{c.Start[1]} -> {c.Goal[0]},{c.Goal[1]} size {c.Size}: want {Describe(want)} " +
                        $"reached {c.Out.Reached} ok {c.Out.Ok}, got {Describe(got.Waypoints)} reached {got.Reached} ok {got.Found} fallback {got.Fallback}");
        }
        Assert.True(n > 0);
        Assert.True(bad.Count == 0, $"{bad.Count} of {n}:\n" + string.Join("\n", bad.Take(15)));
    }
}
