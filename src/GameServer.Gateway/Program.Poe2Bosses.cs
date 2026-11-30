using System.Collections.Concurrent;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// The PoE2 boss framework's placement (PORTING-POE2.md, wave 75), only with Game_POE2_BOSSES=1: each boss WorldAreas names
// for the area (data/poe2/bosses.json) stands at its boss room's "mapboss" point (the generated level's room points; a
// capture takes them from its generation at the same seed), else at the boss room's minimap icon; it gets every skill of
// its data in its Actor list, and its script's adds and second stage are placed dormant. A boss killed in an instance is
// not placed again in it while the Gateway runs.
partial class Program
{
    static readonly Lazy<Poe2Bosses> Poe2BossTable = new(() =>
    {
        var table = Poe2Bosses.Load();
        if (Poe2Bosses.Enabled && table.Count == 0)
            Console.WriteLine($"[gateway] no {Poe2Bosses.DefaultPath} (scripts/re/poe2/bosses.py): no bosses");
        return table;
    });

    // The bosses killed per area instance (Poe2ChestKey's key) while the Gateway runs.
    static readonly ConcurrentDictionary<string, HashSet<string>> Poe2KilledBosses = new();

    /// <summary>The room point an area's boss stands at (PoE1's Gateway uses the same, Agents/docs/protocol/12-quests.md §6).</summary>
    const string MapBossPoint = "mapboss";

    static bool Poe2BossKilled(string key, string variety) =>
        Poe2KilledBosses.TryGetValue(key, out var set) && set.Contains(variety);

    static void Poe2BossDied(string remote, string key, string variety)
    {
        lock (Poe2KilledBosses) Poe2KilledBosses.GetOrAdd(key, _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(variety);
        Console.WriteLine($"[gateway] {remote} boss {variety.Split('/')[^1]} killed ({key})");
    }

    /// <summary>The area's objects with its bosses added where none of them is placed yet (at the "mapboss" points in
    /// order, else at a BossRoomMinimapIcon object), skipping the ones killed in this instance.</summary>
    static IReadOnlyList<Poe2Areas.PlacedObject> Poe2BossObjects(string remote, string area, string key,
        IReadOnlyList<Poe2Areas.PlacedObject> objects, IReadOnlyList<GameServer.Data.Terrain.Generation.Poe2RoomPoint> points)
    {
        if (!Poe2Bosses.Enabled) return objects;
        var bosses = Poe2BossTable.Value.InArea(area);
        if (bosses.Count == 0) return objects;
        var spots = new Queue<(int X, int Y, float Angle)>(points.Where(p => p.Name == MapBossPoint).Select(p => (p.X, p.Y, p.Angle)));
        foreach (var icon in objects.Where(o => o.Type.EndsWith("BossRoomMinimapIcon", StringComparison.Ordinal)))
            spots.Enqueue((icon.X, icon.Y, icon.Rotation));
        var added = new List<Poe2Areas.PlacedObject>();
        // A boss WorldAreas lists twice (the Red Vale's three Rust Kings) stands at as many points.
        foreach (var boss in bosses)
        {
            if (Poe2BossKilled(key, boss.Id)) { Console.WriteLine($"[gateway] {remote} {area}: {boss.Name} already killed in this instance"); continue; }
            // Placed by the level already (a room line naming the variety).
            if (objects.Any(o => string.Equals(o.Type, boss.Id, StringComparison.OrdinalIgnoreCase))) continue;
            if (!spots.TryDequeue(out var spot))
            {
                Console.WriteLine($"[gateway] {remote} {area}: no \"{MapBossPoint}\" point for {boss.Name} ({boss.Id}): not placed");
                continue;
            }
            added.Add(new Poe2Areas.PlacedObject(boss.Id, null, null, spot.X, spot.Y, spot.Angle));
            Console.WriteLine($"[gateway] {remote} {area}: boss {boss.Name} at ({spot.X}, {spot.Y})");
        }
        return added.Count == 0 ? objects : [.. objects, .. added];
    }

    /// <summary>The monsters with the bosses' skill records (every skill of bosses.json, ids 0x102 on) and, at the end,
    /// their scripts' adds and second stages, dormant, at the boss's cell.</summary>
    static IReadOnlyList<Poe2Monster> Poe2BossMonsters(string remote, string area, IReadOnlyList<Poe2Monster> monsters, byte level, Random random)
    {
        if (!Poe2Bosses.Enabled || Poe2BossTable.Value.Count == 0) return monsters;
        var result = new List<Poe2Monster>(monsters.Count);
        var dormant = new List<Poe2Monster>();
        foreach (var m in monsters)
        {
            if (Poe2BossTable.Value.Find(m.VarietyId) is not { } boss) { result.Add(m); continue; }
            var skills = Poe2Bosses.SkillsFor(boss, m.Level, m.Attack);
            result.Add(skills.Count == 0 ? m : m with { Object = m.Object with { Skills = skills } });
            var script = InstanceSessionPoe2.BossScripts.Find(boss.Id) ?? BossScriptPoe2.FromData(boss);
            var extra = script.Adds.Select(a => (a.Variety, a.Count, Unique: false)).ToList();
            if (script.NextVariety is { } next) extra.Add((next, 1, true));
            foreach (var (variety, count, unique) in extra)
                for (int n = 0; n < count; n++)
                {
                    var notes = new List<string>();
                    var made = Poe2Monsters.InArea([new(variety, null, null, m.Object.GridX, m.Object.GridY, 0)], Poe2Varieties.Value,
                        m.Level, Poe2MonsterLevels.Value, notes).FirstOrDefault();
                    foreach (var note in notes) Console.WriteLine($"[gateway] {remote} {area}: boss add {note}");
                    if (made is null) { Console.WriteLine($"[gateway] {remote} {area}: {variety} not in {Poe2Monsters.DefaultPath}: {boss.Name} cannot summon it"); break; }
                    if (unique && Poe2MonsterMods.Value.Affixes.Count > 0)
                        made = Poe2MonsterRarity.With(made, Poe2MonsterRarity.Roll(Poe2MonsterMods.Value, made.VarietyId, made.Level, MonsterRarity.Unique, random));
                    if (Poe2BossTable.Value.Find(variety) is { } nextBoss && Poe2Bosses.SkillsFor(nextBoss, made.Level, made.Attack) is { Count: > 0 } own)
                        made = made with { Object = made.Object with { Skills = own } };
                    dormant.Add(made with { Dormant = true });
                }
        }
        if (dormant.Count > 0) Console.WriteLine($"[gateway] {remote} {area}: {dormant.Count} boss adds kept back");
        return [.. result, .. dormant];
    }
}
