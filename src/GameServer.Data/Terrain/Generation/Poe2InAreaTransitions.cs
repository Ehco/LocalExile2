using System.Text.RegularExpressions;

namespace GameServer.Data.Terrain.Generation;

/// <summary>
/// The "uniqueXN" tags of a generated PoE2 level's rooms (PORTING-POE2.md wave 86): a level graph (.dgr / .tgr) node may
/// carry the description "unique" + an optional letter + digits. Rooms that share a letter are the two ends of one
/// in-area way: Ogham Manor (G1_15) tags <c>stairs_down_1.arm</c> and <c>stairs_up_1.arm</c> "uniqueA1",
/// <c>stairs_up_2.arm</c> and <c>stairs_down_2.arm</c> "uniqueB0" (its other unique rooms: "unique1", "unique4" ...).
/// GameServer.Core's Poe2InAreaExits pairs their AreaTransition objects.
/// </summary>
public static class Poe2InAreaTransitions
{
    static readonly Regex UniqueTag = new(@"^unique([A-Za-z]?\d+)$", RegexOptions.CultureInvariant);

    /// <summary>The unique tags of a generation's placed rooms (room path → "A1", "B0", "4" …).</summary>
    public static Dictionary<string, string> RoomTags(GenerationResult result) =>
        RoomTags(result.Records.SelectMany(r => r.Rooms).Select(p => (p.Room.Path, (IReadOnlyList<string>)p.Descriptions)));

    /// <summary><see cref="RoomTags(GenerationResult)"/> over (room path, descriptions) pairs. A room placed with two
    /// different tags is left out.</summary>
    public static Dictionary<string, string> RoomTags(IEnumerable<(string Room, IReadOnlyList<string> Descriptions)> rooms)
    {
        var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (room, descriptions) in rooms)
            foreach (var d in descriptions)
            {
                var m = UniqueTag.Match(d);
                if (!m.Success) continue;
                string tag = m.Groups[1].Value.ToUpperInvariant();
                if (tags.TryGetValue(room, out var known) && known != tag) ambiguous.Add(room);
                else tags[room] = tag;
            }
        foreach (var room in ambiguous) tags.Remove(room);
        return tags;
    }
}
