namespace GameServer.Core.World;

/// <summary>Grid cells traversed by the line checks in <see cref="Poe2Pathfinder"/>.</summary>
public static class ClientPathfinder
{
    /// <summary>Enumerates the Bresenham line in travel order, including both endpoints.</summary>
    public static IEnumerable<(int X, int Y)> Line((int X, int Y) a, (int X, int Y) b)
    {
        bool steep = Math.Abs(b.X - a.X) < Math.Abs(b.Y - a.Y);
        int major = steep ? a.Y : a.X, majorEnd = steep ? b.Y : b.X, minor = steep ? a.X : a.Y, minorEnd = steep ? b.X : b.Y;
        int majorLen = Math.Abs(majorEnd - major), minorLen = Math.Abs(minorEnd - minor);
        int majorStep = major < majorEnd ? 1 : -1, minorStep = minor < minorEnd ? 1 : minor == minorEnd ? 0 : -1;
        int err = -(majorLen / 2);
        while (major != majorEnd + majorStep)
        {
            yield return steep ? (minor, major) : (major, minor);
            int e = minorLen + err;
            major += majorStep;
            if (e < 1) err = e;
            else { err = e - majorLen; minor += minorStep; }
        }
    }
}
