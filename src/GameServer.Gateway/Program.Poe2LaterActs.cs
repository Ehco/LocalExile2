using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;

// The PoE2 campaign past Act 1 (PORTING-POE2.md, wave 90): env Game_POE2_LATER_ACTS=1 serves every Act 2–4 and interlude
// area the level generator makes (wave 88), built from the game's WorldAreas (Poe2Campaign), with the Act 2 caravan's
// travel and the towns' World panel travel (Poe2Travel). Off by default: none of it has been seen live.
partial class Program
{
    internal static readonly bool Poe2LaterActsOn = Environment.GetEnvironmentVariable("Game_POE2_LATER_ACTS") == "1";

    // Reads WorldAreas, CaravanStops and QuestFlags from PoE2's game files (ServerLevelsPoe2's) and serves the areas; a
    // failure (no Bundles2, no Node) leaves Act 1 alone, logged.
    static void StartPoe2LaterActs()
    {
        if (!Poe2LaterActsOn) return;
        try { Console.WriteLine($"[gateway] {UsePoe2LaterActs(ServerLevelsPoe2.ReadGameFile)}"); }
        catch (Exception e) when (e is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException
                                   or System.ComponentModel.Win32Exception)
        {
            Console.WriteLine($"[gateway] Game_POE2_LATER_ACTS: the game's tables could not be read ({e.GetType().Name}: {e.Message.Split('\n')[0]}); Act 1 only");
        }
    }

    /// <summary>Serves the later acts read through <paramref name="read"/> (Poe2Campaign.Load) and turns on their travel;
    /// the line logged.</summary>
    internal static string UsePoe2LaterActs(Func<string, byte[]?> read)
    {
        var (areas, caravan) = Poe2Campaign.Load(read);
        Poe2Areas.ServeLaterActs(areas);
        Poe2Travel.Current = caravan;
        Poe2Travel.Enabled = true;
        var served = Poe2Areas.LaterActs;
        return $"Game_POE2_LATER_ACTS: {served.Count} areas past Act 1 served ({served.Count(a => a.Town)} towns: " +
               $"{string.Join(", ", served.Where(a => a.Town).Select(a => a.Id))}); caravan " +
               (caravan is null ? "none" : $"{caravan.Town} with {caravan.Stops.Count} stops");
    }

    /// <summary>The caravan town's exits (wave 90): Act 1's rules find none there (its ExitTransition objects are not
    /// plain exits), so one exit goes to the area the caravan is parked by: the area the player came from when that is a
    /// stop's, else where the character's caravan was last parked, else the first stop.</summary>
    internal static IReadOnlyList<AreaTransitionObjectPoe2> Poe2CaravanExits(string remote, uint ticket, string character, ushort hash,
        IReadOnlyList<Poe2Areas.PlacedObject> objects, IReadOnlyList<AreaTransitionObjectPoe2> exits)
    {
        if (!Poe2Travel.Enabled || Poe2Travel.Current is not { } caravan || Poe2Areas.ByHash(hash) is not { } town || town.Id != caravan.Town)
            return exits;
        string? cameFrom = Poe2Areas.CameFrom.TryGetValue(ticket, out var came) ? Poe2Areas.ByHash(came.From)?.Id : null;
        var stop = caravan.Serving(cameFrom)
            ?? (Poe2Travel.Parked.TryGetValue(character, out int parked) ? caravan.At(parked) : null)
            ?? caravan.At(0);
        if (stop is null) return exits;
        Poe2Travel.Parked[character] = stop.Index;
        // Coming back from an area of the stop's other areas, the way out leads back there.
        string? by = cameFrom is not null && (stop.Area == cameFrom || stop.Also?.Contains(cameFrom) == true) ? cameFrom : stop.Area;
        if (Poe2Travel.CaravanExit(town, objects, by) is not { } exit)
        {
            Console.WriteLine($"[gateway] {remote} {town.Id}: caravan at stop {stop.Index} ({stop.Area}), but no way out to {by}");
            return exits;
        }
        Console.WriteLine($"[gateway] {remote} {town.Id}: caravan at stop {stop.Index} ({stop.Area}); its way out ({exit.GridX}, {exit.GridY}) → {by}");
        return [.. exits, exit];
    }

    /// <summary>S→C 0x1e: the area the client generates, in the scene the character's flags call for
    /// (<see cref="Poe2Travel.EntryScene"/>: the caravan with its side ramp lowered).</summary>
    internal static AreaInstancePoe2 Poe2AreaInstance(ushort hash, uint seed, ulong instance, IEnumerable<string> flags,
        IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types) =>
        new(InstanceId: (uint)instance, AreaHash: hash, Seed: seed, Level: 0,
            MiniQuestState: Poe2Travel.EntryScene(Poe2Areas.ByHash(hash), types, flags.ToHashSet(StringComparer.Ordinal)));

    /// <summary>The quest blockers of an area past Act 1 that the client makes itself (the caravan's side ramp): held by the
    /// session, never sent (<see cref="Poe2QuestBlocking.Held"/>). None without Game_POE2_LATER_ACTS=1 or with
    /// Game_POE2_QUEST_BLOCKERS=0.</summary>
    internal static IReadOnlyList<Poe2QuestBlocking.Held> Poe2HeldBlockers(string remote, ushort hash,
        IReadOnlyList<Poe2Areas.PlacedObject> objects, IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types)
    {
        if (!Poe2Travel.Enabled || !Poe2QuestBlocking.Enabled || Poe2Areas.ByHash(hash) is not { } area || Poe2Areas.Act1.Contains(area)) return [];
        var held = Poe2QuestBlocking.HeldIn(objects, types);
        if (held.Count > 0)
            Console.WriteLine($"[gateway] {remote} {area.Id}: the client's own quest blockers " +
                string.Join(", ", held.Select(b => $"{b.Type.Split('/')[^1]} ({b.GridX}, {b.GridY})")));
        else if (area.Id == Poe2Travel.Current?.Town)
            Console.WriteLine($"[gateway] {remote} {area.Id}: no caravan blockers in {Poe2QuestObjects.DefaultPath}: the side ramp is not held closed " +
                              "(scripts/re/poe2/quest_objects.py)");
        return held;
    }

    // Wave 99: the later acts' NPCs, vendors and other server objects (data/poe2/server-objects-later.json), their
    // varieties and packs (monster-varieties-later.json, monster-packs-later.json), only with Game_POE2_LATER_ACTS=1; the
    // Act 1 files stay as they are and win for what both list. Game_POE2_LATER_OBJECTS: "live" (the default until the
    // new layouts are seen live) keeps only the later types whose blob layout an Act 1 type has (read live), "all" every
    // one, "0" none of them.
    internal static IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> Poe2LaterObjectTypes(
        IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> act1, string path = Poe2ServerObjects.LaterPath, bool? on = null, string? mode = null)
    {
        mode ??= Environment.GetEnvironmentVariable("Game_POE2_LATER_OBJECTS") ?? "live";
        if (!(on ?? Poe2LaterActsOn) || mode == "0") return act1;
        var later = Poe2ServerObjects.LoadLater(path);
        if (later.Count == 0)
        {
            Console.WriteLine($"[gateway] Game_POE2_LATER_ACTS: no {path}: the later towns have no NPCs (scripts/re/poe2/server_objects.py with POE2_EXTRA_OBJECTS)");
            return act1;
        }
        var notes = new List<string>();
        var merged = Poe2ServerObjects.WithLater(act1, later, mode == "live", notes);
        foreach (var note in notes) Console.WriteLine($"[gateway] later objects: {note}");
        Poe2Shops.NpcShops = Poe2Shops.ShopsOf(merged.Values.Where(t => !act1.ContainsKey(t.Id)));
        Console.WriteLine($"[gateway] Game_POE2_LATER_ACTS: {merged.Count - act1.Count} object types past Act 1 ({path}, " +
                          $"Game_POE2_LATER_OBJECTS={mode}); {Poe2Shops.NpcShops.Count} vendors with their own shops");
        return merged;
    }

    internal static IReadOnlyDictionary<string, Poe2Monsters.Variety> Poe2LaterVarieties(IReadOnlyDictionary<string, Poe2Monsters.Variety> act1)
    {
        if (!Poe2LaterActsOn) return act1;
        var later = Poe2Monsters.Load(Poe2Monsters.LaterPath);
        Console.WriteLine($"[gateway] Game_POE2_LATER_ACTS: {later.Count(v => !act1.ContainsKey(v.Key))} varieties past Act 1 from {Poe2Monsters.LaterPath}");
        return Poe2Monsters.WithLater(act1, later);
    }

    internal static IReadOnlyDictionary<string, IReadOnlyList<Poe2MonsterPacks.Pack>> Poe2LaterPacks(IReadOnlyDictionary<string, IReadOnlyList<Poe2MonsterPacks.Pack>> act1)
    {
        if (!Poe2LaterActsOn) return act1;
        var later = Poe2MonsterPacks.Load(Poe2MonsterPacks.LaterPath);
        Console.WriteLine($"[gateway] Game_POE2_LATER_ACTS: packs for {later.Count(a => !act1.ContainsKey(a.Key))} areas past Act 1 from {Poe2MonsterPacks.LaterPath}");
        return Poe2MonsterPacks.WithLater(act1, later);
    }

    // The generated level's "entranceK" points for Poe2Areas.Exits (wave 90), past Act 1 only: Act 1 keeps its rules.
    internal static IReadOnlyList<(string Room, int Index, int X, int Y)>? Poe2LaterEntrancePoints(Poe2Areas.Area area, ServerLevelsPoe2.AreaData layout) =>
        Poe2Travel.Enabled && !Poe2Areas.Act1.Contains(area) ? Poe2Campaign.EntrancePoints(layout.Points) : null;

    // Where a player arrives when Act 1's rules find no place in an area past Act 1 (Poe2Travel.FallbackArrival); null
    // otherwise (the camp's middle then, as before).
    static (int X, int Y)? Poe2LaterArrival(string remote, ushort hash, IReadOnlyList<AreaTransitionObjectPoe2> exits,
        IReadOnlyList<Poe2Areas.PlacedObject> objects, Func<int, int, bool>? walkable)
    {
        if (!Poe2Travel.Enabled || Poe2Areas.ByHash(hash) is not { } area || Poe2Areas.Act1.Contains(area)) return null;
        if (Poe2Travel.FallbackArrival(objects, exits, walkable) is not { } at) return null;
        Console.WriteLine($"[gateway] {remote} arrives at ({at.X}, {at.Y}) in {area.Id} (no exit back: its arrival marker, waypoint or first exit)");
        return at;
    }

    /// <summary>Where a player in an area past Act 1 that the server could not generate (no walk map, no objects, no way
    /// out: 14 of the 88 served areas in wave 88's census, G2_7, G2_8, G2_10_1, G2_12, G3_12, G4_3_2, G4_7, P2_3, P3_1–P3_6) is sent at once: the first of its connections that is a town,
    /// else its act's town, else Act 1's camp; null for any other area.</summary>
    internal static ushort? Poe2LaterRescue(string remote, ushort hash, ServerLevelsPoe2.AreaData layout)
    {
        if (!Poe2Travel.Enabled || layout.Source != "none" || Poe2Areas.ByHash(hash) is not { } area || Poe2Areas.Act1.Contains(area)) return null;
        var town = area.Connections.Select(Poe2Areas.ById).FirstOrDefault(a => a is { Town: true } && a.Hash != hash)
            ?? Poe2Areas.LaterActs.FirstOrDefault(a => a.Town && a.Act == area.Act && a.Hash != hash)
            ?? Poe2Areas.ById("G1_town");
        if (town is null) return null;
        Console.WriteLine($"[gateway] {remote} {area.Id} was not generated (see the poe2 levels line): sending the player to {town.Id}");
        return town.Hash;
    }
}
