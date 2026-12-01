using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// Wave 102, Act 1's missing quest pieces (Poe2QuestObjects; none seen live, each behind a switch, off by default):
// Game_POE2_QUEST_OBJECTS=1 serves the quest objects (data/poe2/quest-objects.json, scripts/re/poe2/quest_objects.py; the
// quest chests from data/poe2/chests.json) and the memorial gate's trigger; Game_POE2_QUEST_KILLS=1 (without the boss
// framework) lets reaching an Act 1 boss's spot set its kill flags; Game_POE2_OPEN_SCREENS=1 opens an NPC script's
// SendOpenScreen (S→C 0x98). The reward window (S→C 0xa8) is on by default since 2026-12-01 for every offer that is not
// a direct quest item hand-over (the official server opens it for Renly's single gem); Game_POE2_REWARD_WINDOW=0 gives
// the first item at once instead.
partial class Program
{
    static readonly bool Poe2QuestObjectsOn = Poe2QuestObjects.Enabled;
    static readonly bool Poe2QuestKillsOn = Environment.GetEnvironmentVariable("Game_POE2_QUEST_KILLS") == "1";
    static readonly bool Poe2RewardWindowOn = Environment.GetEnvironmentVariable("Game_POE2_REWARD_WINDOW") != "0";
    static readonly bool Poe2OpenScreensOn = Environment.GetEnvironmentVariable("Game_POE2_OPEN_SCREENS") == "1";

    static readonly Lazy<IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType>> Poe2QuestObjectTypes = new(() =>
    {
        var types = Poe2QuestObjects.Load();
        if (Poe2QuestObjectsOn && types.Count == 0)
            Console.WriteLine($"[gateway] no {Poe2QuestObjects.DefaultPath} (scripts/re/poe2/quest_objects.py): no quest objects");
        return types;
    });

    /// <summary>The objects the area's server objects are made from: with the quest objects on, the level's plus the
    /// quest objects its tiles place (Leitis, the rune stakes), Una at the Grim Tangle's and the Tree of Souls' summon
    /// points (the tree's created only once summoned) and Finn at each "Summon Finn" point (created by its click).</summary>
    static IReadOnlyList<Poe2Areas.PlacedObject> Poe2WithQuestObjects(string remote, ushort hash, IReadOnlyList<Poe2Areas.PlacedObject> objects,
        ServerLevelsPoe2.AreaData layout, IReadOnlySet<string> flags)
    {
        if (!Poe2QuestObjectsOn) return objects;
        var added = new List<Poe2Areas.PlacedObject>(layout.QuestTiles);
        if (Poe2QuestObjects.UnaSummon(objects, flags) is { } una) added.Add(una);
        if (Poe2QuestObjects.UnaTreeSummon(objects) is { } unaTree) added.Add(unaTree);
        added.AddRange(Poe2QuestObjects.SummonedAllies(objects));   // Finn at the "Summon Finn" points, created by their click
        if (added.Count > 0)
            Console.WriteLine($"[gateway] {remote} {Poe2AreaId(hash)}: quest objects " + string.Join(", ", added.Select(o => $"{o.Type.Split('/')[^1]} ({o.X}, {o.Y})")));
        return added.Count == 0 ? objects : [.. objects, .. added];
    }

    /// <summary>Game_POE2_TILE_NPCS (on unless "0"): the NPCs the level's tiles place, which no room line and so no
    /// capture holds: the Act 1 story glyphs of the camp (ClearfellPosting1 "Proclamation", Woods/Lumbermill/Encampment_01),
    /// the Grelwood (OldForestGlyph1 "Count's Sentencing", GrimtangleTransitionDown_02) and Root Hollow (GrimTangleGlyph1
    /// "The Way Out", GrimTangle/thickwall/CcSS_glyph_01). Served as the room-placed glyphs are, from server-objects.json
    /// (Agents/docs/poe2-npcs.md).</summary>
    internal static readonly bool Poe2TileNpcsOn = Environment.GetEnvironmentVariable("Game_POE2_TILE_NPCS") != "0";

    /// <summary>The objects plus the level's tile NPCs (<see cref="Poe2TileNpcsOn"/>), each once
    /// (<see cref="Poe2Areas.WithTileNpcs"/>).</summary>
    static IReadOnlyList<Poe2Areas.PlacedObject> Poe2WithTileNpcs(string remote, ushort hash, IReadOnlyList<Poe2Areas.PlacedObject> objects,
        ServerLevelsPoe2.AreaData layout)
    {
        if (!Poe2TileNpcsOn || layout.TileNpcs.Count == 0) return objects;
        var all = Poe2Areas.WithTileNpcs(objects, layout.TileNpcs);
        if (all.Count != objects.Count)
            Console.WriteLine($"[gateway] {remote} {Poe2AreaId(hash)}: tile NPCs " +
                string.Join(", ", all.Skip(objects.Count).Select(o => $"{o.Type.Split('/')[^1]} ({o.X}, {o.Y})")));
        return all;
    }

    /// <summary>The area's quest chests at their rooms' named points (the Lute Box, the Blacksmith's Chest).</summary>
    static IReadOnlyList<ChestObjectPoe2> Poe2QuestChests(string remote, ushort hash, ServerLevelsPoe2.AreaData layout, IReadOnlySet<string> flags)
    {
        if (!Poe2QuestObjectsOn) return [];
        var table = Poe2ChestTable.Value;
        var chests = new List<ChestObjectPoe2>();
        foreach (var p in layout.Points)
            if (Poe2QuestObjects.Chests.ContainsKey(p.Name) && table.Types.TryGetValue(p.Name, out var type) && Poe2Chests.Writable(type))
                chests.Add(Poe2QuestObjects.ChestOf(type, p.X, p.Y, p.Angle, flags, new Random(HashCode.Combine(hash, p.X, p.Y))));
        if (chests.Count > 0)
            Console.WriteLine($"[gateway] {remote} {Poe2AreaId(hash)}: quest chests " +
                string.Join(", ", chests.Select(c => $"{c.TypePath.Split('/')[^1]} ({c.GridX}, {c.GridY}){(c.Opened ? " opened" : "")}")));
        return chests;
    }

    /// <summary>The area's proximity triggers: the memorial gate (quest objects on), and without the boss framework
    /// (Game_POE2_QUEST_KILLS=1) each Act 1 boss's spot with its kill flags and quest item.</summary>
    static IReadOnlyList<Poe2QuestObjects.Trigger> Poe2QuestTriggers(string remote, ushort hash, IReadOnlyList<Poe2Areas.PlacedObject> objects,
        ServerLevelsPoe2.AreaData layout)
    {
        var triggers = new List<Poe2QuestObjects.Trigger>();
        string id = Poe2AreaId(hash);
        if (Poe2QuestObjectsOn) triggers.AddRange(Poe2QuestObjects.GateTriggers(objects));
        if (Poe2QuestKillsOn && !Poe2Bosses.Enabled && id.StartsWith("G1_", StringComparison.Ordinal))
        {
            var spots = new Queue<(int X, int Y)>(layout.Points.Where(p => p.Name == MapBossPoint).Select(p => (p.X, p.Y)));
            foreach (var icon in objects.Where(o => o.Type.EndsWith("BossRoomMinimapIcon", StringComparison.Ordinal))) spots.Enqueue((icon.X, icon.Y));
            foreach (var boss in Poe2BossTable.Value.InArea(id))
            {
                IReadOnlyList<string> kills = [.. new[] { boss.KillFlag }.OfType<string>()
                    .Concat(InstanceSessionPoe2.BossScripts.Find(boss.Id)?.KillFlags ?? []).Distinct()];
                if (kills.Count == 0 || !spots.TryDequeue(out var spot)) continue;
                if (Poe2QuestObjects.BossSkip(spot.X, spot.Y, kills, Poe2Drops.BossQuestItems.GetValueOrDefault(boss.Id)) is { } skip)
                    triggers.Add(skip);
            }
        }
        if (triggers.Count > 0)
            Console.WriteLine($"[gateway] {remote} {id}: quest triggers " + string.Join(", ", triggers.Select(t => $"({t.X}, {t.Y}) {string.Join("+", t.Sets)}")));
        return triggers;
    }
}
