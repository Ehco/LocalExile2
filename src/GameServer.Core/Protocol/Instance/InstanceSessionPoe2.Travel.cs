using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>Travel out of the later acts' towns (PORTING-POE2.md, wave 90; <see cref="Poe2Travel"/>, only with
/// Game_POE2_LATER_ACTS=1): the caravan's stop picked on the World panel (C→S 0x143) and a World panel pin of one of the
/// town's own connections (C→S 0x5b without that area's waypoint). Either sends the change area (0x2f1) as an exit does:
/// the transfer arrives by the destination's exit back to the town.</summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether the caravan's stops and the towns' connections can be travelled to (Game_POE2_LATER_ACTS=1).</summary>
    public bool LaterActsTravel { get; init; }

    /// <summary>Why the last travel request was refused (for the Gateway's log), or null.</summary>
    public string? TravelRefused { get; private set; }

    /// <summary>The caravan stop the player left by (CaravanStops row), set with the change area; null otherwise.</summary>
    public int? CaravanStopTaken { get; private set; }

    private IReadOnlyList<byte[]>? HandleTravel(ReadOnlySpan<byte> message)
    {
        if (Poe2Travel.ReadCaravanStop(message) is not int stop) return null;
        if (!LaterActsTravel) return [];
        if (LeavingTo is not null) return [];
        var (to, why) = Poe2Travel.CaravanDestination(_area, stop, _questFlags);
        if (to is null)
        {
            TravelRefused = why;
            return [];
        }
        (LeavingTo, LeavingAtWaypoint, CaravanStopTaken, TravelRefused) = (to.Hash, false, stop, null);
        return [.. CaravanStopFlags(stop), InstanceProtocolPoe2.ChangeArea(to.Hash)];   // wave 103: InSandstormTown ...
    }

    // A World panel pin without the destination's waypoint: one of the town's own connections (Poe2Travel.TownConnection).
    private IReadOnlyList<byte[]>? TownTravel(InstanceWaypointsPoe2.Travel travel)
    {
        if (!LaterActsTravel || Poe2Travel.TownConnection(_area, travel.AreaHash16) is not { } to) return null;
        (LeavingTo, LeavingAtWaypoint) = (to.Hash, false);
        return [InstanceProtocolPoe2.ChangeArea(to.Hash)];
    }
}
