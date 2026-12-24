using System.Collections.Concurrent;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// How a player leaves the towns of Acts 2 and 4, which place no exit of their own, and where a player arrives in an area
/// Act 1's rules do not cover (PORTING-POE2.md, wave 90; all behind Game_POE2_LATER_ACTS=1).
/// <list type="bullet">
/// <item><b>The Act 2 caravan</b> (G2_town, WorldAreas ruleset 72, the client's ClientCaravan / CaravanTravelClientPlugin):
/// the World panel's pin click (0x140bb5730) looks for a CaravanStops row whose map pin (+0x48) is the pin clicked; when
/// the area has the "CaravanTravel" client plugin it calls StopCaravanTown (0x1415ed500), which moves the client's caravan
/// and sends C→S 0x143 {u8 route, u8 CaravanStops row} (writer at 0x1415edea6). Without the plugin, or for a pin that is
/// no stop, the click sends 0x5b with the area's HASH16 as for a waypoint. The town's 26 ExitTransition objects
/// (Metadata/Terrain/Gallows/Act2/2_town/Objects/ExitTransition: AreaTransition_Animate with disable_auto and a
/// Transitionable component that shows them) stand for its 13 connections twice, the k-th in room order the exit to
/// connection k (wave 99, <see cref="CaravanDoors"/>); the server serves one plain exit at the parked stop's, at the
/// council ramp.</item>
/// <item><b>The caravan's side ramp</b> is the way down to the Hooded One's reveal, not a way out
/// (<see cref="SideRampOpen"/>).</item>
/// <item><b>Town travel</b>: from a town, a 0x5b to one of the town's own WorldAreas connections travels there even
/// without that area's waypoint (Act 1's camp to Act 2's Vastiri Outskirts, the Act 4 port's islands, the caravan's
/// stops). An island's own condition (WorldAreas RequiredFlags, MakoruSetSail for most) is not asked for: a character
/// cannot earn it here (Agents/docs/poe2-island-travel.md). The ship and its row boat are not served.</item>
/// </list>
/// </summary>
public static class Poe2Travel
{
    /// <summary>C→S 0x143: the caravan stop picked on the World panel (u8 route, u8 CaravanStops row).</summary>
    public const ushort CaravanStopId = 0x143;
    public const int CaravanStopLength = 4;

    /// <summary>Reads a C→S 0x143: the CaravanStops row, else null.</summary>
    public static int? ReadCaravanStop(ReadOnlySpan<byte> m) =>
        m.Length == CaravanStopLength && m[0] == CaravanStopId >> 8 && m[1] == (CaravanStopId & 0xff) ? m[3] : null;

    /// <summary>One CaravanStops row: the area the caravan stops by (+0), the quest flag of the stop (+0x28, null for
    /// none) and the other areas reached from that stop (+0x68). Wave 103: the flag is the caravan standing there
    /// (InSandstormTown, InQuarry; QuestStates "You have returned to the Sandstorm"), set when it travels there, not a
    /// condition: nothing in the game data sets either flag otherwise, so as a condition the stops were never reached.</summary>
    public sealed record Stop(int Index, string Area, string? QuestFlag = null, IReadOnlyList<string>? Also = null);

    /// <summary>The caravan of a town: its stops in row order.</summary>
    public sealed record Caravan(string Town, IReadOnlyList<Stop> Stops)
    {
        /// <summary>The stop row <paramref name="index"/>, or null.</summary>
        public Stop? At(int index) => index >= 0 && index < Stops.Count ? Stops[index] : null;

        /// <summary>The stop a player coming from <paramref name="area"/> left the caravan at: the stop by that area, or the
        /// one that reaches it.</summary>
        public Stop? Serving(string? area) =>
            area is null ? null : Stops.FirstOrDefault(s => s.Area == area) ?? Stops.FirstOrDefault(s => s.Also?.Contains(area) == true);
    }

    /// <summary>The caravan served (Act 2's), or null without Game_POE2_LATER_ACTS or the game's CaravanStops.</summary>
    public static Caravan? Current { get; set; }

    /// <summary>Whether the Gateway serves the later acts (Game_POE2_LATER_ACTS=1); the sessions' travel goes by their own
    /// <see cref="Protocol.Instance.InstanceSessionPoe2.LaterActsTravel"/>.</summary>
    public static bool Enabled { get; set; }

    /// <summary>Where each character's caravan is parked (CaravanStops row), by character name; in memory.</summary>
    public static readonly ConcurrentDictionary<string, int> Parked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The area a 0x143 in <paramref name="here"/> travels to: the stop's area, when <paramref name="here"/> is the
    /// caravan's town, the row exists and its area is served; else null with the reason. The stop's quest flag is set by
    /// the travel (wave 103), not required.</summary>
    public static (Poe2Areas.Area? To, string Why) CaravanDestination(Poe2Areas.Area? here, int stop, IReadOnlySet<string> flags)
    {
        if (Current is not { } caravan) return (null, "no caravan (Game_POE2_LATER_ACTS)");
        if (here is null || here.Id != caravan.Town) return (null, $"not in {caravan.Town}");
        if (caravan.At(stop) is not { } s) return (null, $"no caravan stop {stop}");
        if (Poe2Areas.ById(s.Area) is not { } to) return (null, $"stop {stop}: {s.Area} is not served");
        return (to, $"caravan stop {stop}");
    }

    /// <summary>The area a 0x5b from the town <paramref name="here"/> travels to without a waypoint: one of the town's
    /// own connections that is served (not the town itself); else null.</summary>
    public static Poe2Areas.Area? TownConnection(Poe2Areas.Area? here, ushort destination)
    {
        if (here is not { Town: true } || destination == here.Hash) return null;
        return Poe2Areas.ByHash(destination) is { } to && here.Connections.Contains(to.Id) ? to : null;
    }

    const string ArrivalType = "Metadata/MiscellaneousObjects/AreaTransition_Auto";

    /// <summary>Where the row boat from the ship lands on an Act 4 island, in the room of its way in. The crew who offer
    /// "Return to Ship" stand by it.</summary>
    public const string LandingType = "Metadata/MiscellaneousObjects/RowBoatEnd";

    /// <summary>The caravan town's exit objects (one per connection and side).</summary>
    public const string CaravanExitType = "Metadata/Terrain/Gallows/Act2/2_town/Objects/ExitTransition";

    /// <summary>The caravan's two ramps (client-only doodads, `globals.ramp1` / `globals.ramp2` in their .ot): the side
    /// ramp at (386, 348) and the council ramp at (563, 305) of town_Worship.arm.</summary>
    public const string SideRampType = "Metadata/Terrain/Gallows/Act2/2_town/Objects/CartRampSide",
        CouncilRampType = "Metadata/Terrain/Gallows/Act2/2_town/Objects/CartRampCouncil";

    /// <summary>MiniQuestStates row 13, "Sin Reveal" (Act 2, 2_town/master_Worship.tsi): the caravan's scene from
    /// A2PerennialKingSlain until Visited-G3_1. The client lowers the side ramp for a scene whose .tsi names "worship"
    /// and raises it for any other (1.0: 0x141817160, state "ramp" of globals.ramp1).</summary>
    public const byte RevealScene = 13;

    /// <summary>
    /// Whether the way down the caravan's side ramp is open: none of the three blockers on it closes it. All three stand at
    /// (386, 351) of town_Worship.arm, object_size 10, across the whole ramp: CaravanBlocker while CaravanStopping is set,
    /// CaravanBlocker2 until A2PerennialKingSlain, CaravanUnblocker from Visited-G3_1 on. So the ramp is open for
    /// <see cref="RevealScene"/> alone, and leads to the Hooded One (HoodedMentorReveal, (378, 800)). The walk, the scene
    /// and so the ramp the client shows all go by this. False without the blockers (an older quest-objects.json).
    /// </summary>
    public static bool SideRampOpen(IReadOnlyList<Poe2QuestBlocking.Held> blockers, IReadOnlySet<string> flags) =>
        blockers.Count > 0 && !blockers.Any(b => Poe2QuestBlocking.Blocks(b.Keys, flags));

    /// <summary>The scene the client enters an area in (S→C 0x1e's <see cref="Protocol.Instance.AreaInstancePoe2.MiniQuestState"/>):
    /// <see cref="RevealScene"/> in the caravan town while its side ramp is open, else 0. 0x1e goes out before the level is
    /// generated, so this takes the ramp's blockers from their types (<paramref name="types"/>, quest-objects.json) instead
    /// of the placed objects; the town has one of each. 1.0 only: 0.5.5's field was not read.</summary>
    public static byte EntryScene(Poe2Areas.Area? area, IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types,
        IReadOnlySet<string> flags)
    {
        if (!Protocol.Poe2Build.Is100 || !Enabled || !Poe2QuestBlocking.Enabled || area is null || area.Id != Current?.Town) return 0;
        var ramp = types.Values.Where(t => t is { ClientMade: true, Blocking: not null } && t.Id.StartsWith(TownObjects, StringComparison.OrdinalIgnoreCase))
            .Select(t => new Poe2QuestBlocking.Held(t.Id, 0, 0, t.Blocking!)).ToList();
        return SideRampOpen(ramp, flags) ? RevealScene : (byte)0;
    }

    // The caravan town's own objects.
    const string TownObjects = "Metadata/Terrain/Gallows/Act2/2_town/Objects/";

    /// <summary>One of the caravan's ExitTransition objects: its connection index, the object, and whether it stands at
    /// the side ramp (else the council ramp).</summary>
    public sealed record CaravanDoor(int Index, string Destination, Poe2Areas.PlacedObject Door, bool Side);

    /// <summary>
    /// The caravan town's 26 ExitTransition objects, decoded (wave 99): the k-th of them in the room's order
    /// (town_Worship.arm; the generator keeps it) is the exit to the town's k-th WorldAreas connection. G2_town lists its
    /// 13 destinations twice (G2_1, G2_2, G2_4_1, G2_5_1, G2_6, G2_8, G2_10_1, G2_11, G2_12, G2_13, G2_3a, G3_1, the Act 2
    /// Expedition area, then again); in room order the objects stand 7 + 5 at the council ramp (563, 297), 12 + 1 at the
    /// side ramp (386, 349), then 1 at the council ramp, so the council ramp gets connections 0–11 and 25 and the side
    /// ramp 12–24: each ramp has exactly one exit to each of the 13 destinations. The room's 26 "entranceK" points agree: entrance1 (236, 237) where a player walks in from G2_1,
    /// entrance2–26 at (386, 328) by the side ramp. A ramp is told by the nearer ramp doodad, else by the first object's
    /// spot (the council ramp's). Empty outside the caravan town.
    /// </summary>
    public static IReadOnlyList<CaravanDoor> CaravanDoors(Poe2Areas.Area town, IReadOnlyList<Poe2Areas.PlacedObject> objects)
    {
        var doors = objects.Where(o => o.Type == CaravanExitType).ToList();
        if (doors.Count == 0) return [];
        var side = objects.FirstOrDefault(o => o.Type == SideRampType);
        var council = objects.FirstOrDefault(o => o.Type == CouncilRampType);
        bool IsSide(Poe2Areas.PlacedObject d) => side is not null && council is not null
            ? Distance(d, side) < Distance(d, council)
            : Distance(d, doors[0]) > 40;
        var connections = town.Connections.ToList();
        return [.. doors.Take(connections.Count).Select((d, k) => new CaravanDoor(k, connections[k], d, IsSide(d)))];
    }

    static long Distance(Poe2Areas.PlacedObject a, Poe2Areas.PlacedObject b) =>
        (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y);

    /// <summary>The caravan's way out on foot to the area it is parked by (<paramref name="parkedBy"/>): the ExitTransition
    /// object of that connection (<see cref="CaravanDoors"/>) at the council ramp, which nothing ever closes; its index is
    /// the connection's. Never the side ramp's: while that ramp is closed the player cannot come within
    /// <see cref="InstanceSessionPoe2.ExitReach"/> of its doors, and while it is open an exit there would take everyone on
    /// the way to the Hooded One (<see cref="SideRampOpen"/>). Without decoded doors (no connection to the area), the first
    /// ExitTransition object with index 0 (wave 90). Null without such an object or a served destination. The real client
    /// shows a stop's doors at both ramps once CaravanStopping is set (1.0: 0x141815a90), which this server never sets; the
    /// index the client expects needs the live check.</summary>
    public static AreaTransitionObjectPoe2? CaravanExit(Poe2Areas.Area town, IReadOnlyList<Poe2Areas.PlacedObject> objects, string? parkedBy)
    {
        if (parkedBy is null || Poe2Areas.ById(parkedBy) is not { } to) return null;
        var doors = CaravanDoors(town, objects).Where(d => d.Destination == parkedBy).ToList();
        if ((doors.FirstOrDefault(d => !d.Side) ?? doors.FirstOrDefault()) is { } door)
            return new AreaTransitionObjectPoe2(door.Door.X, door.Door.Y, to.Hash, Index: town.Town ? door.Index : null,
                Rotation: door.Door.Rotation, Model: door.Door.Model);
        if (objects.FirstOrDefault(o => o.Type == CaravanExitType) is not { } first) return null;
        return new AreaTransitionObjectPoe2(first.X, first.Y, to.Hash, Index: town.Town ? 0 : null, Rotation: first.Rotation, Model: first.Model);
    }

    /// <summary>Where a player appears when Act 1's rules find no place (no exit back, wave 90): an arrival marker on
    /// walkable ground, else by the area's waypoint, else where the row boat lands (<see cref="LandingType"/>), else by its
    /// first exit, else by its first NPC or object, else null.</summary>
    public static (int X, int Y)? FallbackArrival(IReadOnlyList<Poe2Areas.PlacedObject> objects, IReadOnlyList<AreaTransitionObjectPoe2> exits,
        Func<int, int, bool>? walkable)
    {
        if (objects.FirstOrDefault(o => o.Type == ArrivalType && (walkable is null || walkable(o.X, o.Y))) is { } marker) return (marker.X, marker.Y);
        if (Poe2Areas.WaypointArrival(objects, walkable) is { } byWaypoint) return byWaypoint;
        // Act 3's town has its own waypoint types (WaypointTimePresent).
        if (objects.FirstOrDefault(o => o.Type.Contains("/Waypoint", StringComparison.Ordinal)) is { } other) return Near(other.X, other.Y, walkable);
        // An island's exits lead on (the Isle of Kin's to the Volcanic Warrens, at its far end): not where a ship arrives.
        if (objects.FirstOrDefault(o => o.Type == LandingType) is { } landing) return Near(landing.X, landing.Y, walkable);
        if (exits.FirstOrDefault() is { } exit) return Near(exit.GridX, exit.GridY, walkable);
        // No exit at all (an island reached by boat, G4_6, G4_11_1a, G4_14): by its first NPC, else its first object.
        if ((objects.FirstOrDefault(o => o.Type.StartsWith("Metadata/NPC/", StringComparison.Ordinal)) ?? objects.FirstOrDefault()) is { } any)
            return Near(any.X, any.Y, walkable);
        return null;
    }

    static (int X, int Y) Near(int x, int y, Func<int, int, bool>? walkable)
    {
        if (walkable is null) return (x + 8, y);
        for (int r = 8; r <= 30; r++)
            for (int d = -r; d <= r; d++)
                foreach (var (cx, cy) in new[] { (x + d, y - r), (x + d, y + r), (x - r, y + d), (x + r, y + d) })
                    if (walkable(cx, cy)) return (cx, cy);
        return (x, y);
    }
}
