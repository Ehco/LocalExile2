using System.Collections.Concurrent;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// PoE2 chests and breakables (PORTING-POE2.md, wave 68): the level's own (the capture's room lines now, the generator's
// room and tile objects later) and the area's pool scattered by the server, from data/poe2/chests.json
// (scripts/re/poe2/chests.py). Their blob is not seen live yet, so they are sent only with Game_POE2_CHESTS=1.
partial class Program
{
    /// <summary>Game_POE2_CHESTS=1 sends the area's chests; off (the default) none, so an unverified blob cannot stop the
    /// area loading. Game_POE2_CHEST_SCATTER=0 keeps only the level's own chests; Game_POE2_CHEST_NEWID=1 creates an
    /// opened chest under a new entity id; Game_POE2_CHEST_RARITY=1 writes a magic or rare chest's rarity in its
    /// ObjectMagicProperties.</summary>
    static readonly bool Poe2ChestsOn = Environment.GetEnvironmentVariable("Game_POE2_CHESTS") == "1";
    static readonly bool Poe2ChestScatter = Environment.GetEnvironmentVariable("Game_POE2_CHEST_SCATTER") != "0";
    static readonly bool Poe2ChestNewId = Environment.GetEnvironmentVariable("Game_POE2_CHEST_NEWID") == "1";
    static readonly bool Poe2ChestRarity = Environment.GetEnvironmentVariable("Game_POE2_CHEST_RARITY") == "1";

    static readonly Lazy<Poe2Chests.Table> Poe2ChestTable = new(() => Poe2Chests.Load());

    // The opened chests of each area instance (area, instance → their positions in the instance's chest list), kept while
    // the Gateway runs. The list itself is the same for every entry into the instance: it is rolled from the instance.
    static readonly ConcurrentDictionary<string, int[]> Poe2OpenedChests = new();

    static string Poe2ChestKey(ushort area, ulong instance) => $"{area:x4}|{instance}";

    /// <summary>The area instance's chests: none unless Game_POE2_CHESTS=1; the same list for every entry into the
    /// instance (its random is seeded from the area, seed and instance).</summary>
    static IReadOnlyList<ChestObjectPoe2> Poe2AreaChests(string remote, ushort hash, uint seed, ulong instance,
        IReadOnlyList<Poe2Areas.PlacedObject> objects, Func<int, int, bool>? walkable, IReadOnlyList<(int X, int Y)> clear,
        IReadOnlyList<(int X, int Y)> taken, IReadOnlyList<Poe2Chests.Room>? rooms = null)
    {
        if (!Poe2ChestsOn) return [];
        string id = Poe2AreaId(hash);
        var table = Poe2ChestTable.Value;
        if (table.Types.Count == 0)
        {
            Console.WriteLine($"[gateway] {remote} no {Poe2Chests.DefaultPath}: no chests (scripts/re/poe2/chests.py)");
            return [];
        }
        var random = new Random(HashCode.Combine(hash, seed, instance));
        int w = 0, h = 0, cells = 0;
        if (walkable is not null && AreaLayouts.LoadCells(id, seed, out w, out h) is { } grid) cells = grid.Count(c => c >= 1);
        var notes = new List<string>();
        var chests = Poe2Chests.InArea(id, objects, table, walkable, w, h, cells, clear, random, rooms, taken, notes,
            scatter: Poe2ChestScatter && cells > 0);
        if (Poe2ChestRarity) chests = [.. chests.Select(c => c with { SendRarity = true })];
        foreach (var note in notes) Console.WriteLine($"[gateway] {remote} {id}: {note}");
        Console.WriteLine($"[gateway] {remote} {id}: {chests.Count} chests " +
            string.Join(", ", chests.Select(c => $"{c.TypePath.Split('/')[^1]}{(c.Rarity switch { 1 => " (magic)", 2 => " (rare)", _ => "" })} ({c.GridX}, {c.GridY})")));
        return chests;
    }
}
