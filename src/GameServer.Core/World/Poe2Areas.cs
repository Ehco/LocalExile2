using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 areas the server knows (PORTING-POE2.md, waves 19–20): Act 1's WorldAreas ids, HASH16s, levels and
/// connections (WorldAreas.datc64 of 0.5.5e: id +0, Connections at +22, i32 AreaLevel at +38, HASH16 at row byte 42),
/// and what each (area, seed) has where: the server objects its rooms place, as scripts/walkmaps/poe2_walkmap.py
/// captured them from the client's level generation (data/walkability/&lt;id&gt;_seed&lt;seed&gt;.objects.json).
/// </summary>
public static class Poe2Areas
{
    /// <param name="Level">The area level: its monsters' level (the client logs "Generating level N area").</param>
    /// <param name="Town">A town's logins start in its middle, not by its first exit.</param>
    /// <param name="Act">WorldAreas +0x10 (the interludes are 6); Act 1's table leaves it 1.</param>
    public sealed record Area(string Id, ushort Hash, byte Level, string[] Connections, bool Town = false, int Act = 1);

    // No campaign character means the legacy direct-to-camp route. A Riverbank visit alone
    // does not finish the introduction, even if the character levelled up before disconnecting.
    public static ushort LoginArea(Accounts.Character? character)
    {
        bool riverbank = character is { AreaId: "G1_1", LastTown: null, Waypoints: null or { Count: 0 } }
            && (character.Level == 1 || character.QuestFlags?.Contains("Visited-G1_1") == true)
            && character.QuestFlags?.Any(f => f is "MillerDefeated" or "MillerRewardTaken"
                || (f.StartsWith("Visited-", StringComparison.Ordinal) && f != "Visited-G1_1")) != true;
        return ById(riverbank ? "G1_1" : "G1_town")!.Hash;
    }

    // On the 1.0 campaign dataset these two seed-1 layouts fail to place overlap tiles.
    // Auth chooses the seed before issuing the ticket, so the client and Gateway agree.
    public static uint CampaignSeed(ushort hash, uint configured) => (hash, configured) switch
    {
        (0xfed3, 1) => 2, // G4_8b
        (0xcdd8, 1) => 3, // G6_6_2
        _ => configured,
    };

    public static readonly Area[] Act1 =
    [
        new("G1_town", 0x3f70, 15, ["G1_1", "G1_2", "G1_2", "G1_2", "G2_1"], Town: true),
        new("G1_1", 0x0f14, 1, ["G1_town"]),
        new("G1_2", 0x9875, 2, ["G1_town", "G1_3", "G1_4"]),
        new("G1_3", 0x9ab2, 3, ["G1_2"]),
        new("G1_4", 0xcf6a, 4, ["G1_2", "G1_5", "G1_6", "ExpeditionSubArea_Kalguur_Act1"]),
        new("G1_5", 0x42ef, 5, ["G1_4"]),
        new("G1_6", 0x21db, 6, ["G1_4", "G1_7"]),
        new("G1_7", 0xe911, 7, ["G1_6", "G1_8", "G1_11", "G1_8", "G1_9", "G1_9"]),
        new("G1_8", 0x918a, 8, ["G1_7", "G1_7"]),
        new("G1_9", 0x2bcc, 8, ["G1_7", "G1_7"]),
        new("G1_10", 0x65b2, 15, ["G1_4"]),
        new("G1_11", 0xa117, 10, ["G1_7", "G1_13_1", "G1_12"]),
        new("G1_12", 0xac89, 11, ["G1_11"]),
        new("G1_13_1", 0xf0ca, 12, ["G1_11", "G1_13_2"]),
        new("G1_13_2", 0x946a, 13, ["G1_13_1", "G1_14"]),
        new("G1_14", 0x6123, 14, ["G1_13_2", "G1_15"]),
        new("G1_15", 0xc351, 15, ["G1_14"]),
    ];

    public static Area? ByHash(ushort hash) => Act1.FirstOrDefault(a => a.Hash == hash) ?? Later.GetValueOrDefault(hash) ?? Endgame.GetValueOrDefault(hash);
    public static Area? ById(string id) => Act1.FirstOrDefault(a => a.Id == id) ?? LaterById.GetValueOrDefault(id) ?? EndgameById.GetValueOrDefault(id);

    // The endgame's hub and maps (wave 105, Game_POE2_ENDGAME=1), after Act 1's and the later acts'.
    static Dictionary<ushort, Area> Endgame = [];
    static Dictionary<string, Area> EndgameById = [];

    /// <summary>The endgame areas served (empty unless <see cref="ServeEndgame"/> was called).</summary>
    public static IReadOnlyCollection<Area> EndgameAreas => EndgameById.Values;

    /// <summary>Serves the endgame's hub and maps too (wave 105), after Act 1's and the later acts' tables (which win for
    /// their own ids and hashes). Replaces any earlier set; an empty set serves none.</summary>
    public static void ServeEndgame(IEnumerable<Area> areas)
    {
        var byHash = new Dictionary<ushort, Area>();
        var byId = new Dictionary<string, Area>(StringComparer.Ordinal);
        foreach (var a in areas)
            if (Act1.All(b => b.Id != a.Id && b.Hash != a.Hash) && !byHash.ContainsKey(a.Hash) && !byId.ContainsKey(a.Id))
                (byHash[a.Hash], byId[a.Id]) = (a, a);
        (Endgame, EndgameById) = (byHash, byId);
    }

    // The areas past Act 1 (wave 90, Game_POE2_LATER_ACTS=1): built from the game's WorldAreas by the Gateway
    // (Poe2Campaign.LaterActs) and served beside Act 1's table, which wins for its own ids.
    static Dictionary<ushort, Area> Later = [];
    static Dictionary<string, Area> LaterById = [];

    /// <summary>The areas served past Act 1 (empty unless <see cref="ServeLaterActs"/> was called).</summary>
    public static IReadOnlyCollection<Area> LaterActs => LaterById.Values;

    /// <summary>Serves <paramref name="areas"/> too (wave 90): <see cref="ByHash"/> and <see cref="ById"/> find them after
    /// Act 1's. Replaces any earlier set; an empty set serves Act 1 alone again.</summary>
    public static void ServeLaterActs(IEnumerable<Area> areas)
    {
        var list = areas.Where(a => Act1.All(b => b.Id != a.Id && b.Hash != a.Hash)).ToList();
        // One area per hash and id, the first of each kept (a hash collision would send an exit to the wrong area).
        var byHash = new Dictionary<ushort, Area>();
        var byId = new Dictionary<string, Area>(StringComparer.Ordinal);
        foreach (var a in list)
            if (!byHash.ContainsKey(a.Hash) && !byId.ContainsKey(a.Id)) (byHash[a.Hash], byId[a.Id]) = (a, a);
        (Later, LaterById) = (byHash, byId);
    }

    /// <summary>Where each exit leads. A level's graph (.tgr) labels the node of each exit room "entranceK", the area's
    /// K-th connection (Clearfell's felling_*.tgr: town_N entrance1, mud_entrance entrance2, exit_woods entrance3; the
    /// town's entrance1 by the lumbermill, entrance2–4 by its three gates). The capture names the exit's room (.arm) and
    /// model, not the node, so a fragment of either picks the destination; the first that matches wins. Without a rule,
    /// the server's own generation of the level names each exit room's node (<see cref="Exits"/>' entrances): every
    /// other Act 1 area goes by that. The camp keeps its rules: its one room holds all five entrances.</summary>
    static readonly Dictionary<string, (string Fragment, string Destination)[]> ExitRules = new()
    {
        ["G1_town"] = [("lumbermill_transition", "G1_1"), ("generic_cylinder", "G1_2")],
        ["G1_2"] = [("lumbermill_exterior", "G1_town"), ("mud_entrance", "G1_3"), ("exit_woods", "G1_4")],
        // The Grelwood (capture of 2026-11-29): its exit rooms are named after where they lead; without them the server
        // knew no exit and placed an arriving player off the walkable ground (live 2026-11-29). The boss room's two
        // transitions (bossman_01.arm) are left out.
        ["G1_4"] = [("1_4/Rooms/clearfell", "G1_2"), ("1_4/Rooms/redvale", "G1_5"), ("1_4/Rooms/grimtangle", "G1_6")],
    };

    /// <summary>Where only one of several ways to an area is taken: the cell of the one to keep. The camp has three gates to
    /// Clearfell, but the server draws none, and walking into the north or south one looks like walking through a wall
    /// (live 2026-11-29); the east one (seed 1) is kept. The capture's gate nearest the cell is taken.</summary>
    static readonly Dictionary<(string Area, string Destination), (int X, int Y)> MainExit = new()
    {
        [("G1_town", "G1_2")] = (453, 284),
    };

    /// <summary>How far an exit's "entranceK" point can be (<see cref="Exits"/>): 14–32 cells in the camps of Acts 1 and 3.</summary>
    public const int EntrancePointReach = 40;

    static readonly HashSet<string> ExitTypes =
        ["Metadata/MiscellaneousObjects/AreaTransition", "Metadata/MiscellaneousObjects/AreaTransition_Animate"];
    const string ArrivalType = "Metadata/MiscellaneousObjects/AreaTransition_Auto";
    /// <summary>How far an exit's arrival marker (AreaTransition_Auto, in the same room) can be: 14–18 cells in
    /// Clearfell's exit rooms.</summary>
    const int ArrivalMarkerReach = 30;

    /// <summary>A placed object; <paramref name="Height"/> is its room line's fixed height (world z, negative is up), null
    /// for none or unknown (a capture does not record it: <see cref="WithHeights"/>); <paramref name="Placement"/> tells
    /// a boss from the others of its variety in the area (<see cref="Poe2Bosses.Place"/>), null for everything else.</summary>
    public sealed record PlacedObject(string Type, string? Model, string? Room, int X, int Y, float Rotation, float? Height = null,
        string? Placement = null)
    {
        /// <summary>Its line's lean, size and mirroring, or null for none or unknown (as the height).</summary>
        public Poe2Pose? Pose { get; init; }
    }

    /// <summary>The objects with the fixed heights and poses of <paramref name="generated"/> (the level generated at the same
    /// seed): each object takes those of the generated one of its type at its cell. A walk-map capture records neither,
    /// but the room line has one (the Grelwood's Hooded One in the Tree of Souls, 192 units up the trunk).</summary>
    public static IReadOnlyList<PlacedObject> WithHeights(IReadOnlyList<PlacedObject> objects, IReadOnlyList<PlacedObject> generated)
    {
        var lines = new Dictionary<(string, int, int), PlacedObject>();
        foreach (var g in generated)
            if (g.Height is not null || g.Pose is not null) lines.TryAdd((g.Type, g.X, g.Y), g);
        if (lines.Count == 0) return objects;
        return [.. objects.Select(o => lines.TryGetValue((o.Type, o.X, o.Y), out var line)
            ? o with { Height = o.Height ?? line.Height, Pose = o.Pose ?? line.Pose } : o)];
    }

    /// <summary>The objects followed by the level's tile NPCs (the story glyphs a tile's .tmd places,
    /// GameServer.Data AreaObjects.Poe2TileNpcs), leaving out a tile NPC whose type already stands at its cell.</summary>
    public static IReadOnlyList<PlacedObject> WithTileNpcs(IReadOnlyList<PlacedObject> objects, IReadOnlyList<PlacedObject> tileNpcs)
    {
        var all = new List<PlacedObject>(objects);
        foreach (var npc in tileNpcs)
            if (!all.Any(o => o.Type == npc.Type && o.X == npc.X && o.Y == npc.Y)) all.Add(npc);
        return all;
    }

    /// <summary>The captured objects of (area, seed) in <paramref name="folder"/>, or null without a capture.</summary>
    public static IReadOnlyList<PlacedObject>? LoadObjects(string id, uint seed, string folder = "data/walkability")
    {
        string path = Path.Combine(folder, $"{id}_seed{seed}.objects.json");
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<PlacedObject[]>(File.ReadAllText(path), JsonOptions) ?? [];
    }

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Whether an area has hand-written exit rules (<see cref="ExitRules"/>).</summary>
    public static bool HasExitRules(string id) => ExitRules.ContainsKey(id);

    /// <summary>Whether every exit among the objects has a hand-written rule (the room indexes are then not needed).</summary>
    public static bool ExitsRuled(Area area, IReadOnlyList<PlacedObject> objects)
    {
        var rules = ExitRules.GetValueOrDefault(area.Id) ?? [];
        return objects.Where(o => ExitTypes.Contains(o.Type)).All(o => Rule(rules, o) is not null);
    }

    static string? Rule((string Fragment, string Destination)[] rules, PlacedObject o) =>
        rules.FirstOrDefault(r => (o.Room?.Contains(r.Fragment) ?? false) || (o.Model?.Contains(r.Fragment) ?? false)).Destination;

    /// <summary>The area's exits among its objects, each with its destination; one note per exit left out. A
    /// hand-written rule (<see cref="ExitRules"/>) wins; else <paramref name="entrances"/> (room path → K, the level
    /// graph's "entranceK" of the exit's room, from the server's own generation of the level) gives the area's K-th
    /// connection. With <paramref name="roomTags"/> (room path → the graph's "uniqueXN" tag, wave 86), the transitions
    /// of rooms tagged with a letter pair up as in-area ways (<see cref="Poe2InAreaExits"/>), after the other exits.</summary>
    /// <param name="roomDestinations">Room path → the one area its "entranceK" descriptions agree on (wave 88's entrance
    /// sets, Poe2Exits.Destination; wave 90): from Act 2 on an exit room names several entrances. Used after the rules and
    /// the single entrance index.</param>
    /// <param name="entrancePoints">The rooms' "entranceK" named points (room path, K, cell; wave 90): an exit still
    /// without a destination leads to the K of the nearest such point of its room within <see cref="EntrancePointReach"/>
    /// cells. A town room that holds several ways out names one point by each (Clearfell Encampment's town_1.arm:
    /// entrance1 14 cells from the lumbermill exit, entrance2–4 by the three gates, as the hand-written rules have them;
    /// the Act 3 camp's two exits by entrance1 and entrance2).</param>
    public static IReadOnlyList<AreaTransitionObjectPoe2> Exits(Area area, IReadOnlyList<PlacedObject> objects, List<string> notes,
        IReadOnlyDictionary<string, int>? entrances = null, IReadOnlyDictionary<string, string>? roomTags = null,
        IReadOnlyDictionary<string, string>? roomDestinations = null, IReadOnlyList<(string Room, int Index, int X, int Y)>? entrancePoints = null)
    {
        var rules = ExitRules.GetValueOrDefault(area.Id) ?? [];
        var exits = new List<AreaTransitionObjectPoe2>();
        List<Poe2InAreaExits.End> inArea = roomTags is null ? [] : Poe2InAreaExits.Pair(objects, roomTags, notes);
        foreach (var o in objects.Where(o => ExitTypes.Contains(o.Type)))
        {
            if (inArea.Any(e => e.X == o.X && e.Y == o.Y && e.Room == o.Room)) continue;
            string where = $"{o.Model?.Split('/')[^1]} at ({o.X}, {o.Y}) in {o.Room?.Split('/')[^1]}";
            string? destination = Rule(rules, o);
            if (destination is null && o.Room is not null && entrances is not null && entrances.TryGetValue(o.Room, out int k))
            {
                if (k < 1 || k > area.Connections.Length) { notes.Add($"{where}: entrance{k}, but the area has {area.Connections.Length} connections; not created"); continue; }
                destination = area.Connections[k - 1];
            }
            if (destination is null && o.Room is not null && roomDestinations is not null && roomDestinations.TryGetValue(o.Room, out var agreed))
                destination = agreed;
            if (destination is null && o.Room is not null && entrancePoints is not null
                && entrancePoints.Where(p => p.Room == o.Room && Math.Max(Math.Abs(p.X - o.X), Math.Abs(p.Y - o.Y)) <= EntrancePointReach)
                    .OrderBy(p => Math.Max(Math.Abs(p.X - o.X), Math.Abs(p.Y - o.Y))).FirstOrDefault() is { Room: not null } point
                && point.Index >= 1 && point.Index <= area.Connections.Length)
                destination = area.Connections[point.Index - 1];
            if (destination is null) { notes.Add($"{where}: no destination known, not created"); continue; }
            if (ById(destination) is not { } to) { notes.Add($"{where}: {destination} is not served, not created"); continue; }
            // The client reads an exit's index only in some areas (AreaTransitionObjectPoe2.Index): in the town, not in Clearfell.
            exits.Add(new AreaTransitionObjectPoe2(o.X, o.Y, to.Hash, Index: area.Town ? exits.Count : null, Rotation: o.Rotation,
                Model: o.Model) { Height = o.Height, Pose = o.Pose });
        }
        // The client's exit index stays the one it had among all the ways out, the unused ones included.
        foreach (var ((areaId, destination), (x, y)) in MainExit)
        {
            if (areaId != area.Id || ById(destination) is not { } to) continue;
            var ways = exits.Where(e => e.DestinationHash16 == to.Hash).ToList();
            if (ways.Count < 2) continue;
            var kept = ways.MinBy(e => Math.Max(Math.Abs(e.GridX - x), Math.Abs(e.GridY - y)))!;
            foreach (var unused in ways.Where(e => e != kept))
            {
                exits.Remove(unused);
                notes.Add($"exit to {destination} at ({unused.GridX}, {unused.GridY}): not the gate kept, not created");
            }
        }
        exits.AddRange(Poe2InAreaExits.Exits(area, inArea));
        return exits;
    }

    /// <summary>Where a player coming from <paramref name="cameFrom"/> appears: the arrival marker by the exit back to it
    /// when it stands on walkable ground, else a walkable cell a few cells from that exit (the town's gates have no
    /// marker; Clearfell's markers sit in the exit tiles' blocked border, 14 cells outside the walkable ground: a player
    /// put there walked through walls on the server while the client held it back, live 2026-11-04); null when no exit
    /// leads back.</summary>
    public static (int X, int Y)? Arrival(ushort cameFrom, IReadOnlyList<AreaTransitionObjectPoe2> exits,
        IReadOnlyList<PlacedObject> objects, Func<int, int, bool>? walkable)
    {
        if (exits.FirstOrDefault(e => e.DestinationHash16 == cameFrom) is not { } back) return null;
        var marker = objects.Where(o => o.Type == ArrivalType && Chebyshev(o.X, o.Y, back) <= ArrivalMarkerReach)
            .MinBy(o => Chebyshev(o.X, o.Y, back));
        return marker is not null && (walkable is null || walkable(marker.X, marker.Y)) ? (marker.X, marker.Y) : Near(back.GridX, back.GridY, walkable);
    }

    static int Chebyshev(int x, int y, AreaTransitionObjectPoe2 exit) => Math.Max(Math.Abs(x - exit.GridX), Math.Abs(y - exit.GridY));

    /// <summary>The first walkable cell on the squares 8 to 20 cells around (x, y), out of the exit's reach
    /// (<see cref="InstanceSessionPoe2.ExitReach"/>); (x + 8, y) without a walk map.</summary>
    static (int X, int Y) Near(int x, int y, Func<int, int, bool>? walkable)
    {
        if (walkable is null) return (x + 8, y);
        for (int r = 8; r <= 20; r++)
            for (int d = -r; d <= r; d++)
                foreach (var (cx, cy) in new[] { (x + d, y - r), (x + d, y + r), (x - r, y + d), (x + r, y + d) })
                    if (walkable(cx, cy)) return (cx, cy);
        return (x, y);
    }

    const string WaypointType = "Metadata/MiscellaneousObjects/Waypoint";

    /// <summary>Where a player travelling by waypoint appears: a walkable cell 8 to 20 cells from the area's waypoint
    /// object (<see cref="Near"/>); null when the capture places none. Any waypoint type counts: the Grelwood's is
    /// Waypoint_LongActivationRadius (live 2026-11-30: matching only Waypoint put the player at the camp's spawn cell).</summary>
    public static (int X, int Y)? WaypointArrival(IReadOnlyList<PlacedObject> objects, Func<int, int, bool>? walkable) =>
        objects.FirstOrDefault(o => o.Type == WaypointType || o.Type.StartsWith(WaypointType + "_", StringComparison.Ordinal)) is { } w
            ? Near(w.X, w.Y, walkable) : null;

    /// <summary>How a transfer's ticket left its area: <paramref name="From"/> (its HASH16) by an exit, or
    /// <paramref name="ByWaypoint"/> from the World panel (wave 27): the new connection arrives by the exit back, or by
    /// the destination's waypoint. Through a town portal (Poe2TownPortals): <paramref name="ByPortal"/>, arriving at
    /// <paramref name="At"/> (the portal's cell, back in its instance) or else by the town's portal back.</summary>
    public sealed record Transfer(ushort From, bool ByWaypoint = false, bool ByPortal = false, (int X, int Y)? At = null);

    /// <summary>The area each transfer's ticket left; the new connection arrives accordingly. In memory: a Gateway
    /// restart drops the client to the login anyway.</summary>
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, Transfer> CameFrom = new();
}
