using System.Text.RegularExpressions;
using GameServer.Core.World;

namespace GameServer.Data.Terrain.Generation;

/// <summary>
/// The PoE2 campaign past Act 1 as the Gateway serves it (PORTING-POE2.md, wave 90, Game_POE2_LATER_ACTS=1), read from
/// the game's own tables instead of a hand table like Act 1's <see cref="Poe2Areas.Act1"/>:
/// <list type="bullet">
/// <item>WorldAreas.datc64 (Data/Balance; 0.5.5e's schema, as quests.py reads it): Id +0, Name +8, Act +0x10 (i32),
/// IsTown +0x14, HasWaypoint +0x15, Connections +0x16 (rows of the same table), AreaLevel +0x26 (i32), HASH16 +0x2a,
/// Topologies +0x60, IsMapArea +0xdc, IsHideout +0x12a;</item>
/// <item>CaravanStops.datc64 (Act 2's caravan, 0xa8-byte rows): Area +0 (WorldAreas), the stop's town terrain +0x10,
/// QuestFlag +0x28 (QuestFlags), map pin +0x48 (MapPins, the one the World panel's click matches, 0x140bb5840), the
/// other areas of the stop +0x68 (WorldAreas list).</item>
/// </list>
/// </summary>
public static class Poe2Campaign
{
    /// <summary>One WorldAreas row.</summary>
    public sealed record AreaRow(int Row, string Id, string Name, int Act, bool IsTown, bool HasWaypoint, IReadOnlyList<string> Connections,
        int Level, ushort Hash, int Topologies, bool IsMapArea, bool IsHideout);

    /// <summary>Every WorldAreas row.</summary>
    public static List<AreaRow> WorldAreas(byte[] worldAreas)
    {
        var t = new RawDat(worldAreas);
        var ids = Enumerable.Range(0, t.Count).Select(r => t.String(r, 0)).ToArray();
        return [.. Enumerable.Range(0, t.Count).Select(r => new AreaRow(r, ids[r], t.String(r, 8), t.I32(r, 0x10), t.Bool(r, 0x14), t.Bool(r, 0x15),
            [.. t.RowRefList(r, 0x16).Where(c => c >= 0 && c < ids.Length).Select(c => ids[c])], t.I32(r, 0x26), t.U16(r, 0x2a),
            t.RefList(r, 0x60).Length, t.RowSize > 0xdc && t.Bool(r, 0xdc), t.RowSize > 0x12a && t.Bool(r, 0x12a)))];
    }

    static readonly Regex CampaignId = new(@"^(G[2-9]|P\d+)_", RegexOptions.CultureInvariant);

    /// <summary>Whether a row is a campaign area past Act 1 the server can serve: an act 2+ or interlude id (G2_…, P1_…),
    /// with topologies (the level generator has something to generate), not an act's world map, a map or a hideout.</summary>
    public static bool IsLaterCampaign(AreaRow a) =>
        CampaignId.IsMatch(a.Id) && !a.Id.Contains("WorldMap", StringComparison.Ordinal) && a.Topologies > 0 && !a.IsMapArea && !a.IsHideout;

    /// <summary>The later campaign areas as <see cref="Poe2Areas.Area"/>s: id, HASH16, level (clamped to 1–255), connections,
    /// town flag and act.</summary>
    public static List<Poe2Areas.Area> LaterActs(IEnumerable<AreaRow> rows) =>
        [.. rows.Where(IsLaterCampaign).Select(a => new Poe2Areas.Area(a.Id, a.Hash, (byte)Math.Clamp(a.Level, 1, 255), [.. a.Connections], a.IsTown, a.Act))];

    /// <summary>The caravan's stops (CaravanStops rows in order) of the town their areas connect to (G2_town), with
    /// QuestFlags Ids from <paramref name="questFlags"/> (row order); null when the table is empty.</summary>
    public static Poe2Travel.Caravan? Caravan(byte[] caravanStops, IReadOnlyList<AreaRow> areas, IReadOnlyList<string> questFlags)
    {
        var t = new RawDat(caravanStops);
        if (t.Count == 0 || t.RowSize < 0x78) return null;
        string? Area(int row) => row >= 0 && row < areas.Count ? areas[row].Id : null;
        var stops = new List<Poe2Travel.Stop>();
        for (int r = 0; r < t.Count; r++)
        {
            if (Area(t.Ref(r, 0)) is not { } area) continue;
            int flag = t.Ref(r, 0x28);
            stops.Add(new Poe2Travel.Stop(r, area, flag >= 0 && flag < questFlags.Count ? questFlags[flag] : null,
                [.. t.RefList(r, 0x68).Select(Area).OfType<string>()]));
        }
        // The town: the one whose connections name the most stops' areas (G2_town; Act 1's camp connects to G2_1 alone).
        var town = areas.Where(a => a.IsTown).Select(a => (Area: a, Stops: stops.Count(s => a.Connections.Contains(s.Area))))
            .Where(t => t.Stops > 0).OrderByDescending(t => t.Stops).ThenBy(t => t.Area.Row).FirstOrDefault().Area;
        return town is null ? null : new Poe2Travel.Caravan(town.Id, stops);
    }

    static readonly Regex EntrancePoint = new(@"^entrance(\d+)([a-z]*)$", RegexOptions.CultureInvariant);

    /// <summary>The rooms' "entranceK" named points (Poe2Areas.Exits' <c>entrancePoints</c>): room path, K and cell; a
    /// "…disabled" one is left out.</summary>
    public static List<(string Room, int Index, int X, int Y)> EntrancePoints(IEnumerable<Poe2RoomPoint> points) =>
        [.. points.Select(p => (p, m: EntrancePoint.Match(p.Name)))
            .Where(t => t.m.Success && !t.m.Groups[2].Value.StartsWith("disabled", StringComparison.Ordinal))
            .Select(t => (t.p.Room, int.Parse(t.m.Groups[1].Value), t.p.X, t.p.Y))];

    /// <summary>The QuestFlags Ids in row order (QuestFlags.datc64, Id +0).</summary>
    public static List<string> QuestFlags(byte[] questFlags)
    {
        var t = new RawDat(questFlags);
        return [.. Enumerable.Range(0, t.Count).Select(r => t.String(r, 0))];
    }

    /// <summary>Reads the tables through <paramref name="read"/> (a game file reader): the later campaign areas and the
    /// caravan, or (empty, null) when WorldAreas is missing.</summary>
    public static (List<Poe2Areas.Area> Areas, Poe2Travel.Caravan? Caravan) Load(Func<string, byte[]?> read)
    {
        byte[]? Table(string name) => read($"Data/Balance/{name}.datc64") ?? read($"Data/{name}.datc64");
        if (Table("WorldAreas") is not { } worldAreas) return ([], null);
        var rows = WorldAreas(worldAreas);
        Poe2Travel.Caravan? caravan = null;
        if (Table("CaravanStops") is { } stops)
            caravan = Caravan(stops, rows, Table("QuestFlags") is { } flags ? QuestFlags(flags) : []);
        return (LaterActs(rows), caravan);
    }
}
