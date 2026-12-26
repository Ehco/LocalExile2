using GameServer.Core.World;
using System.Text.RegularExpressions;

namespace GameServer.Data.Terrain.Generation;

/// <summary>A server object of a generated PoE2 level, as scripts/walkmaps/poe2-walkmap.js captures it
/// (data/walkability/&lt;area&gt;_seed&lt;seed&gt;.objects.json): its object type (without a monster line's level suffix), model
/// (.ao), the .arm room whose line placed it (null for a tile object), grid cell and angle (radians). <paramref name="Height"/>
/// is the room line's fixed height (world z, negative is up; <see cref="RoomDoodad.FixedHeight"/>), null for none; a
/// capture does not record it.</summary>
public sealed record Poe2PlacedObject(string Type, string? Model, string? Room, int X, int Y, float Rotation, float? Height = null)
{
    /// <summary>The object's lean, size and mirroring, or null for none (or unknown: a capture records none).</summary>
    public Poe2Pose? Pose { get; init; }

    /// <summary>A tile's NPC with its record's height: the camp's "Proclamation" is pinned 151.7 units up a post, and lay at
    /// its foot without it (live 2026-12-25). A record at 0 names no height of its own and stands on the terrain.</summary>
    public static Poe2PlacedObject OfTileNpc(PlacedTileObject o) =>
        new(o.Type, o.Model, null, o.X, o.Y, o.Rotation, MathF.Abs(o.Z) < 1 ? null : o.Z) { Pose = o.Pose };
}

/// <summary>The server objects of a generated PoE2 level (Agents/docs/re/011-level-generation.md §7, PoE2): every typed
/// line of the placed rooms, in the order the doodad stage visits them (record by record, room by room, line by line:
/// the capture's order, which the checkpoints' and the town exits' indexes follow), then the tile objects
/// <see cref="AreaObjects.Transitions"/> places. Client-only types (<see cref="NotServer"/>) and the league objects the
/// client drops (<see cref="LeagueCategory"/>) are left out.</summary>
public static class Poe2Objects
{
    /// <summary>The client-only types poe2-walkmap.js leaves out of a capture (its NOT_SERVER).</summary>
    public static readonly Regex NotServer =
        new(@"/Doodad[A-Za-z]*$|NonDefaultFlows|AudioTools|/Sector$|/RuleSet$|AreaTransitionBlockage$|AreaTransitionDoodad$");

    /// <summary>The league of an object type: the <c>league_category</c> of its .ot's BaseEvents, or of a type it
    /// extends; null for none (or no .ot). The client creates no object of a type with one in the Standard league:
    /// every such room line of the three Act 1 captures is missing from them (Clearfell's 7
    /// <c>Abyss/AbyssLeagueDoodadNoBlocking</c>, "Abyss"; the camp's <c>FarrowTown_Sitting</c> and
    /// <c>CraftingBenchExpedition</c>, "Expedition2"), and no captured type has one (the Grelwood's
    /// <c>FarrowTreeOfSoulsSummon</c>, an Expedition object without the key, is captured). Which leagues would be on in
    /// another league is not mapped.</summary>
    public static string? LeagueCategory(Func<string, string?> text, string type)
    {
        for (int depth = 0; depth < 8 && type is { Length: > 0 } && type != "nothing"; depth++)
        {
            if (text(Bare(type) + ".ot") is not { } ot) return null;
            string? parent = null;
            foreach (var raw in TerrainText.Lines(ot))
            {
                string line = raw.Trim();
                // The client part of an .ot comes after a bare "client" line: only the server part counts.
                if (line == "client") break;
                if (line.StartsWith("extends", StringComparison.Ordinal) && Quoted(line) is { } p) parent = p;
                else if (line.StartsWith("league_category", StringComparison.Ordinal) && Quoted(line) is { Length: > 0 } league) return league;
            }
            if (parent is null) return null;
            type = parent;
        }
        return null;
    }

    static string? Quoted(string line) =>
        line.IndexOf('"') is var a and >= 0 && line.LastIndexOf('"') is var b && b > a ? line[(a + 1)..b] : null;

    /// <summary>Whether a type is one the server creates: not client-only, and no league object (<see cref="LeagueCategory"/>).</summary>
    public static bool IsServerType(string type, Func<string, string?> text) => !NotServer.IsMatch(type) && LeagueCategory(text, type) is null;

    /// <summary>A monster line's type without its level suffix ("CourtGuardZombieUnarmed@0").</summary>
    public static string Bare(string type) => type.IndexOf('@') is var at and >= 0 ? type[..at] : type;

    /// <summary>Every typed room line (server types or not) placed as <see cref="AreaObjects.RoomWaypoints"/> places a
    /// waypoint line: the cell turned by the room's code, the angle mirrored for codes 4–7 plus (code &amp; 3)·π/2.</summary>
    public static List<(PlacedTileObject Object, string Room)> RoomLines(GenerationResult result)
    {
        var placed = new List<(PlacedTileObject, string)>();
        foreach (var record in result.Records)
            foreach (var room in record.Rooms)
            {
                int code = room.Orientation;
                if (code is < 0 or > 7) continue;
                foreach (var d in room.Room.Doodads)
                {
                    if (string.IsNullOrEmpty(d.Type)) continue;
                    var (cx, cy) = Orientation.Map(code, (int)d.X, (int)d.Y, room.Room.Width * 23, room.Room.Height * 23);
                    float angle = code >= 4 ? MathF.PI * 2 - d.Angle : d.Angle;
                    angle = (angle + (code & 3) * (MathF.PI / 2)) % (MathF.PI * 2);
                    placed.Add((new PlacedTileObject(d.Type, d.Model, room.X * 23 + cx, room.Y * 23 + cy, angle, d.FixedHeight ?? float.NaN, code,
                        d.Transition) { Pose = Poe2Pose.Placed(code, d.Pose) }, room.Room.Path));
                }
            }
        return placed;
    }

    /// <summary>The level's server objects (see the class summary).</summary>
    public static List<Poe2PlacedObject> Of(TerrainCache files, GenerationResult result)
    {
        var objects = new List<Poe2PlacedObject>();
        foreach (var (o, room) in RoomLines(result))
            if (IsServerType(o.Type, files.Text))
                objects.Add(new(Bare(o.Type), o.Model, room, o.X, o.Y, o.Rotation, float.IsNaN(o.Z) ? null : o.Z) { Pose = o.Pose });
        foreach (var o in AreaObjects.Transitions(files, result))
            if (IsServerType(o.Type, files.Text) && !objects.Any(p => p.Type == o.Type && p.X == o.X && p.Y == o.Y))
                objects.Add(new(o.Type, o.Model, null, o.X, o.Y, o.Rotation) { Pose = o.Pose });
        return objects;
    }

    /// <summary>How a generated object list compares with a capture's: <paramref name="Placed"/> captured objects have a
    /// generated one of the same type at the same cell, <paramref name="Same"/> of them also its model, room (file name)
    /// and angle (±0.01 rad, mod 2π); <paramref name="InOrder"/> says whether the matched ones come in the capture's
    /// order. <paramref name="Missing"/> and <paramref name="Extra"/> describe the first few of each side left over.</summary>
    public sealed record Comparison(int Captured, int Generated, int Placed, int Same, bool InOrder,
        IReadOnlyList<string> Missing, IReadOnlyList<string> Extra)
    {
        public bool Exact => Placed == Captured && Same == Captured && Generated == Captured && InOrder;

        public override string ToString() =>
            Exact ? $"all {Captured} objects match (type, cell, model, room, angle, order)"
                : $"{Placed} of {Captured} captured objects placed at their cell ({Same} identical), {Generated - Placed} generated only" +
                  (InOrder ? "" : ", order differs") +
                  (Missing.Count == 0 ? "" : "; missing " + string.Join(", ", Missing)) +
                  (Extra.Count == 0 ? "" : "; extra " + string.Join(", ", Extra));
    }

    /// <summary>Compares <paramref name="generated"/> with <paramref name="captured"/> (see <see cref="Comparison"/>).</summary>
    public static Comparison Compare(IReadOnlyList<Poe2PlacedObject> generated, IReadOnlyList<Poe2PlacedObject> captured, int listed = 6)
    {
        var left = Enumerable.Range(0, generated.Count).ToList();
        var missing = new List<string>();
        var matchedAt = new List<int>();
        int placed = 0, same = 0;
        foreach (var t in captured)
        {
            int k = left.FindIndex(i => generated[i].Type == t.Type && generated[i].X == t.X && generated[i].Y == t.Y);
            if (k < 0)
            {
                if (missing.Count < listed) missing.Add($"{Short(t.Type)} ({t.X}, {t.Y}) {Short(t.Room)}");
                continue;
            }
            int index = left[k];
            left.RemoveAt(k);
            matchedAt.Add(index);
            placed++;
            var g = generated[index];
            if (SameFile(g.Model, t.Model) && SameFile(g.Room, t.Room) && SameAngle(g.Rotation, t.Rotation)) same++;
        }
        bool inOrder = matchedAt.Zip(matchedAt.Skip(1)).All(p => p.First < p.Second);
        var extra = left.Take(listed).Select(i => $"{Short(generated[i].Type)} ({generated[i].X}, {generated[i].Y}) {Short(generated[i].Room)}").ToList();
        return new Comparison(captured.Count, generated.Count, placed, same, inOrder, missing, extra);
    }

    static string Short(string? path) => path?.Split('/')[^1] ?? "-";

    static bool SameFile(string? a, string? b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

    static bool SameAngle(float a, float b)
    {
        double d = Math.Abs(a - b) % (Math.PI * 2);
        return Math.Min(d, Math.PI * 2 - d) <= 0.01;
    }
}
