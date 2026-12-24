using System.Globalization;
using System.Text.RegularExpressions;

namespace GameServer.Data.Terrain.Generation;

/// <summary>An in-area teleport of a generated PoE2 level (<see cref="Poe2Teleports"/>): the object at
/// (<paramref name="X"/>, <paramref name="Y"/>) takes the player to the point (<paramref name="ToX"/>,
/// <paramref name="ToY"/>) of <paramref name="ToRoom"/>.</summary>
/// <param name="Number">The N of "teleportN" and of its "telepadN".</param>
/// <param name="Disabled">The room starts it disabled ("teleportNdisabled").</param>
/// <param name="Label">The name it shows: a ClientStrings Id ("Arena"), <see cref="Poe2Teleports.AreaName"/> for the
/// area's own name, or null for the object type's.</param>
/// <param name="LabelRow">The label's ClientStrings row, or null when it is none.</param>
/// <param name="Exit">The object that plays the arrival (the type's name + "End", in the destination's room), or null.</param>
public sealed record Poe2Teleport(string Type, string? Model, string Room, int X, int Y, float Rotation, int Number, bool Disabled,
    string? Label, int? LabelRow, int ToX, int ToY, string ToRoom, Poe2PlacedObject? Exit)
{
    /// <summary>InteractionAction's <c>interaction_distance_override</c>: how near (cells) the player walks.</summary>
    public int Reach { get; init; }

    /// <summary>InteractionAction's <c>interaction_duration</c> (seconds), then AreaTransition's <c>teleport_delay</c>.</summary>
    public float InteractionSeconds { get; init; }
    public float TeleportDelay { get; init; }
}

/// <summary>
/// The in-area teleports PoE2's rooms write out. An area transition's room line ends with <c>transition="…"</c>:
/// "entrance1" for a way out of the area, <c>teleportN[disabled][-label]</c> for one within it, which leads to the room
/// point named <c>telepadN</c>, in whichever placed room has it. Ogham Manor's lift (G1_15) is such a pair:
/// <c>boss_entry.arm</c> places BossElevatorTransitionDown with "teleport5-Arena" and has the point "telepad6",
/// <c>boss.arm</c> places BossElevatorTransitionUp with "teleport6-%areaname%" and has "telepad5".
/// </summary>
public static class Poe2Teleports
{
    /// <summary>The label that stands for the area's own name.</summary>
    public const string AreaName = "%areaname%";

    static readonly Regex Teleport = new(@"^teleport(\d+)(disabled)?(?:-(.+))?$", RegexOptions.CultureInvariant);
    static readonly Regex Telepad = new(@"^telepad(\d+)$", RegexOptions.CultureInvariant);

    /// <summary>A room line's <c>transition</c> value as an in-area teleport, or null for any other.</summary>
    public static (int Number, bool Disabled, string? Label)? Parse(string? transition) =>
        transition is not null && Teleport.Match(transition) is { Success: true } m
            ? (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Success, m.Groups[3].Success ? m.Groups[3].Value : null)
            : null;

    /// <summary>The level's in-area teleports whose telepad is placed too, in room line order. One whose telepad is
    /// missing, or placed more than once, is left out with a note.</summary>
    /// <param name="text">Reads a text file of the game (an object type's .ot).</param>
    /// <param name="clientString">A ClientStrings Id's row, or null.</param>
    public static List<Poe2Teleport> Of(GenerationResult result, Func<string, string?> text, Func<string, int?> clientString, List<string>? notes = null) =>
        Pair(Poe2Objects.RoomLines(result), AreaObjects.RoomPoints(result), text, clientString, notes);

    /// <summary><see cref="Of"/> over the placed room lines and points.</summary>
    public static List<Poe2Teleport> Pair(IReadOnlyList<(PlacedTileObject Object, string Room)> lines, IReadOnlyList<Poe2RoomPoint> points,
        Func<string, string?> text, Func<string, int?> clientString, List<string>? notes = null)
    {
        var pads = points.Select(p => (Point: p, Match: Telepad.Match(p.Name))).Where(p => p.Match.Success)
            .ToLookup(p => int.Parse(p.Match.Groups[1].Value, CultureInfo.InvariantCulture), p => p.Point);
        var teleports = new List<Poe2Teleport>();
        foreach (var (o, room) in lines)
        {
            if (Parse(o.Transition) is not { } t) continue;
            var to = pads[t.Number].ToList();
            if (to.Count != 1)
            {
                notes?.Add($"in-area teleport{t.Number} at ({o.X}, {o.Y}) in {room}: {to.Count} telepads, left out");
                continue;
            }
            var pad = to[0];
            var exit = lines.Where(l => l.Room == pad.Room && l.Object.Type == o.Type + "End")
                .Select(l => new Poe2PlacedObject(l.Object.Type, null, l.Room, l.Object.X, l.Object.Y, l.Object.Rotation)).FirstOrDefault();
            teleports.Add(new(o.Type, o.Model, room, o.X, o.Y, o.Rotation, t.Number, t.Disabled, t.Label,
                t.Label is null or AreaName ? null : clientString(t.Label), pad.X, pad.Y, pad.Room, exit)
            {
                Reach = (int)Value("InteractionAction", "interaction_distance_override"),
                InteractionSeconds = Value("InteractionAction", "interaction_duration"),
                TeleportDelay = Value("AreaTransition", "teleport_delay"),
            });

            float Value(string component, string key) =>
                float.TryParse(ObjectTypeValue(text, o.Type, component, key), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;
        }
        return teleports;
    }

    /// <summary>A component key's value in an object type's .ot: the type's own, else the first of the types it extends
    /// that has it. Null for none. Only the server part of the file is read (before its "client" line).</summary>
    public static string? ObjectTypeValue(Func<string, string?> text, string type, string component, string key, int depth = 0)
    {
        if (depth > 8 || type is "" or "nothing" || text(type + ".ot") is not { } ot) return null;
        var parents = new List<string>();
        string block = "";
        int braces = 0;
        foreach (var raw in TerrainText.Lines(ot))
        {
            string line = raw.Trim();
            if (line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (braces == 0)
            {
                if (line == "client") break;
                if (line.StartsWith("extends ", StringComparison.Ordinal)) parents.AddRange(TerrainText.Tokenize(line).Skip(1).Take(1).Select(t => t.Text));
                else if (line.Length > 0 && line != "{") block = line;
            }
            else if (braces == 1 && block == component && line.IndexOf('=') is var at and > 0 && line[..at].Trim() == key)
                return line[(at + 1)..].Trim().Trim('"');
            braces += line.Count(c => c == '{') - line.Count(c => c == '}');
        }
        return parents.Select(p => ObjectTypeValue(text, p, component, key, depth + 1)).FirstOrDefault(v => v is not null);
    }
}
