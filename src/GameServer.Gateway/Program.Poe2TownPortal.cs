using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// The PoE2 town portal (PORTING-POE2.md, "Town portal"; InstanceSessionPoe2.TownPortal.cs, Poe2TownPortals).
partial class Program
{
    /// <summary>Game_POE2_TOWN_PORTAL=0 turns the town portal off (C→S 0xd0 then framed and ignored); on by default.</summary>
    static readonly bool Poe2TownPortalOn = Environment.GetEnvironmentVariable("Game_POE2_TOWN_PORTAL") != "0";

    /// <summary>Game_POE2_PORTAL_CAST=0 opens the portal at once, without the BasicTownPortal cast (0x1c8).</summary>
    static readonly bool Poe2TownPortalCast = Environment.GetEnvironmentVariable("Game_POE2_PORTAL_CAST") != "0";

    /// <summary>Game_POE2_PORTAL_TYPE: the MultiplexPortal type (1 Player, the default; 5 Camp Teleport ...).</summary>
    static readonly byte Poe2TownPortalType =
        byte.TryParse(Environment.GetEnvironmentVariable("Game_POE2_PORTAL_TYPE"), out byte type) && type is >= 1 and <= 7
            ? type : PortalObjectPoe2.PlayerPortal;

    /// <summary>Game_POE2_PORTAL_SCROLL_COST=1: the HUD button needs and spends a Portal Scroll (off by default).</summary>
    static readonly bool Poe2TownPortalCost = Environment.GetEnvironmentVariable("Game_POE2_PORTAL_SCROLL_COST") == "1";

    // An arrival through a town portal: at the portal's cell back in its instance, or in the town beside its portal back
    // (the first TownPortal marker). Null without either (the usual arrival then).
    static (int X, int Y)? Poe2PortalArrival(string remote, Poe2Areas.Transfer came, IReadOnlyList<Poe2Areas.PlacedObject> objects,
        Func<int, int, bool>? walkable)
    {
        (int X, int Y)? at = came.At ?? (Poe2TownPortals.Spot(objects) is { } spot ? (spot.X, spot.Y + 3) : null);
        if (at is not { } cell) return null;
        var arrival = Poe2TownPortals.Beside(cell, walkable);
        Console.WriteLine($"[gateway] {remote} arrives at ({arrival.X}, {arrival.Y}), by the town portal");
        return arrival;
    }
}
