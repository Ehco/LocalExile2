using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// In-area transitions of a PoE2 level (PORTING-POE2.md wave 86): AreaTransition objects whose room the level graph tags
/// "uniqueXN" lead to the transition of the other room tagged with the same letter, within the area. Ogham Manor (G1_15)
/// seed 1 has two pairs: <c>stairs_down_1.arm</c> / <c>stairs_up_1.arm</c> (both "uniqueA1") and
/// <c>stairs_up_2.arm</c> / <c>stairs_down_2.arm</c> (both "uniqueB0"); its other rooms carry "unique1", "unique4" ...
/// (no letter) and hold no transition. The room tags come from the server's generation of the level
/// (GameServer.Data's Poe2InAreaTransitions.RoomTags).
/// </summary>
public static class Poe2InAreaExits
{
    static readonly HashSet<string> TransitionTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Metadata/MiscellaneousObjects/AreaTransition", "Metadata/MiscellaneousObjects/AreaTransition_Animate",
    };

    /// <summary>One end of an in-area way: the transition at (<see cref="X"/>, <see cref="Y"/>) in <see cref="Room"/>
    /// takes the player to the transition at (<see cref="ToX"/>, <see cref="ToY"/>).</summary>
    public sealed record End(string Tag, int X, int Y, int ToX, int ToY, string Room, string ToRoom, float Rotation, string? Model)
    {
        /// <summary>The transition's height, lean, size and mirroring.</summary>
        public float? Height { get; init; }
        /// <inheritdoc cref="Height"/>
        public Poe2Pose? Pose { get; init; }

        public override string ToString() =>
            $"{Tag}: ({X}, {Y}) {Path.GetFileName(Room)} → ({ToX}, {ToY}) {Path.GetFileName(ToRoom)}";
    }

    /// <summary>Whether a room tag names an in-area way (a letter, then digits: "A1", "B0").</summary>
    public static bool IsWayTag(string tag) => tag.Length >= 2 && char.IsLetter(tag[0]) && tag.Skip(1).All(char.IsDigit);

    /// <summary>The in-area ends among the objects: each AreaTransition in a room with a way tag, paired with the one other
    /// transition whose room has the same letter. A letter with other than two transitions is left out, with a note.</summary>
    public static List<End> Pair(IReadOnlyList<Poe2Areas.PlacedObject> objects, IReadOnlyDictionary<string, string> roomTags,
        List<string>? notes = null)
    {
        var tagged = objects
            .Where(o => TransitionTypes.Contains(o.Type) && o.Room is not null && roomTags.TryGetValue(o.Room, out var t) && IsWayTag(t))
            .Select(o => (Object: o, Tag: roomTags[o.Room!])).ToList();
        var ends = new List<End>();
        foreach (var letter in tagged.GroupBy(t => char.ToUpperInvariant(t.Tag[0])))
        {
            var two = letter.ToList();
            if (two.Count != 2)
            {
                notes?.Add($"in-area way {letter.Key}: {two.Count} transitions, not paired");
                continue;
            }
            var (a, b) = (two[0], two[1]);
            ends.Add(new(a.Tag, a.Object.X, a.Object.Y, b.Object.X, b.Object.Y, a.Object.Room!, b.Object.Room!, a.Object.Rotation, a.Object.Model) { Height = a.Object.Height, Pose = a.Object.Pose });
            ends.Add(new(b.Tag, b.Object.X, b.Object.Y, a.Object.X, a.Object.Y, b.Object.Room!, a.Object.Room!, b.Object.Rotation, b.Object.Model) { Height = b.Object.Height, Pose = b.Object.Pose });
        }
        return ends;
    }

    /// <summary>The ends as exits of the area itself (its own HASH16 as the destination, the partner's cell as the
    /// in-area target).</summary>
    public static IEnumerable<AreaTransitionObjectPoe2> Exits(Poe2Areas.Area area, IEnumerable<End> ends) =>
        ends.Select(e => new AreaTransitionObjectPoe2(e.X, e.Y, area.Hash, Index: null, Rotation: e.Rotation, Model: e.Model,
            InAreaTarget: (e.ToX, e.ToY)) { Height = e.Height, Pose = e.Pose });
}
