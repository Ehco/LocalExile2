using System.Text.RegularExpressions;

namespace GameServer.Data.Terrain.Generation;

/// <summary>The "entranceK" descriptions of a placed room (union over its placements): the connection indexes it serves
/// (1-based WorldAreas +0x16 connections), those marked "disabled" apart (the Act 2 Trading Town's "entrance1disabled":
/// the way back to Act 1's camp).</summary>
public sealed record Poe2EntranceSet(IReadOnlyList<int> Enabled, IReadOnlyList<int> Disabled);

/// <summary>Where each exit of a generated PoE2 level leads, for any act (PORTING-POE2.md wave 88). Act 1 names one
/// connection per exit room (<see cref="Poe2Level.FindEntrances"/>); from Act 2 on, one room often holds several
/// "entranceK" descriptions that name the same area: the Act 2 areas list the caravan town once per way in (G2_2's
/// entrance_01.arm "entrance1 default entrance3", connections [G2_town, G2_3, G2_town]). An exit then goes to the one
/// area its room's enabled descriptions agree on.</summary>
public static class Poe2Exits
{
    static readonly Regex Entrance = new(@"^entrance(\d+)([a-z]*)$", RegexOptions.CultureInvariant);

    /// <summary>The exit object types (an AreaTransition component the player walks into).</summary>
    public static readonly IReadOnlySet<string> ExitTypes = new HashSet<string>
    {
        "Metadata/MiscellaneousObjects/AreaTransition", "Metadata/MiscellaneousObjects/AreaTransition_Animate",
    };

    /// <summary>Each room's entrance set, by room path.</summary>
    public static Dictionary<string, Poe2EntranceSet> Sets(IEnumerable<(string Room, IReadOnlyList<string> Descriptions)> rooms)
    {
        var enabled = new Dictionary<string, SortedSet<int>>(StringComparer.OrdinalIgnoreCase);
        var disabled = new Dictionary<string, SortedSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (room, descriptions) in rooms)
            foreach (var d in descriptions)
            {
                var m = Entrance.Match(d);
                if (!m.Success) continue;
                var into = m.Groups[2].Value.StartsWith("disabled", StringComparison.Ordinal) ? disabled : enabled;
                if (!into.TryGetValue(room, out var set)) into[room] = set = [];
                set.Add(int.Parse(m.Groups[1].Value));
            }
        return enabled.Keys.Union(disabled.Keys, StringComparer.OrdinalIgnoreCase).ToDictionary(r => r,
            r => new Poe2EntranceSet([.. enabled.GetValueOrDefault(r) ?? []], [.. disabled.GetValueOrDefault(r) ?? []]),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Each room's entrance set in a generation result.</summary>
    public static Dictionary<string, Poe2EntranceSet> Sets(GenerationResult result) =>
        Sets(result.Records.SelectMany(r => r.Rooms).Select(p => (p.Room.Path, (IReadOnlyList<string>)p.Descriptions)));

    /// <summary>The one area a room's entrances name: its enabled indexes' connections when they agree, else (none
    /// enabled) its disabled ones' when they agree; null when they disagree or name no connection.</summary>
    public static string? Destination(Poe2EntranceSet set, IReadOnlyList<string> connections)
    {
        foreach (var indexes in new[] { set.Enabled, set.Disabled })
        {
            if (indexes.Count == 0) continue;
            if (indexes.Any(k => k < 1 || k > connections.Count)) return null;
            var areas = indexes.Select(k => connections[k - 1]).Distinct(StringComparer.Ordinal).ToList();
            return areas.Count == 1 ? areas[0] : null;
        }
        return null;
    }

    /// <summary>The area's WorldAreas connections (+0x16, rows of the same table) as ids, in order.</summary>
    public static List<string> Connections(Func<string, byte[]?> read, string areaId)
    {
        var areas = new RawDat(read("Data/Balance/WorldAreas.datc64") ?? read("Data/WorldAreas.datc64")
            ?? throw new FileNotFoundException("Data/Balance/WorldAreas.datc64"));
        int row = areas.Find(r => areas.String(r, 0) == areaId);
        if (row < 0) throw new ArgumentException($"no WorldAreas row {areaId}");
        return [.. areas.RowRefList(row, 0x16).Select(c => areas.String(c, 0))];
    }

    /// <summary>One exit of a level and where it leads (null: not known), with how that was found.</summary>
    public sealed record Exit(Poe2PlacedObject Object, string? Destination, string How);

    /// <summary>Every exit object of <paramref name="level"/> with its destination: its room's single entrance index
    /// (<see cref="Poe2Level.Entrances"/>, Act 1's rule, by name in a .dgr without descriptions), else the area its
    /// room's entrance set agrees on (<see cref="Destination"/>).</summary>
    public static List<Exit> Resolve(Poe2Level level, IReadOnlyList<string> connections)
    {
        var exits = new List<Exit>();
        foreach (var o in level.Objects.Where(o => ExitTypes.Contains(o.Type)))
        {
            if (o.Room is null) { exits.Add(new(o, null, "no room")); continue; }
            if (level.Entrances.TryGetValue(o.Room, out var e))
            {
                bool inRange = e.Index >= 1 && e.Index <= connections.Count;
                exits.Add(new(o, inRange ? connections[e.Index - 1] : null, $"entrance{e.Index}{(e.FromName ? " by name" : "")}"));
                continue;
            }
            if (level.EntranceSets.TryGetValue(o.Room, out var set))
            {
                string? to = Destination(set, connections);
                exits.Add(new(o, to, $"entrances {string.Join(",", set.Enabled)}{(set.Disabled.Count > 0 ? $" (disabled {string.Join(",", set.Disabled)})" : "")}"));
                continue;
            }
            exits.Add(new(o, null, "no entrance description"));
        }
        return exits;
    }
}
