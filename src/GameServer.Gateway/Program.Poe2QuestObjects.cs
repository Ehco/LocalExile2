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

    // The intro room supplies two spawn markers but no static NPC. Use the spare marker
    // and its orientation until the server-side cinematic placement is known.
    internal static Poe2Areas.PlacedObject? RiverbankGuide(ServerLevelsPoe2.AreaData layout,
        IReadOnlyList<Poe2Areas.PlacedObject> objects, IReadOnlySet<string> flags)
    {
        if (flags.Overlaps(["SamuelZombieAttackSeen", "MillerSeen", "MillerDefeated", "MillerRewardSeen", "MillerRewardTaken", "Visited-G1_town"]) ||
            objects.Concat(layout.QuestTiles).Concat(layout.TileNpcs).Any(o => o.Type.Equals(Poe2QuestObjects.WoundedMan, StringComparison.OrdinalIgnoreCase)))
            return null;
        foreach (var p in layout.Points)
            if (p.Name == "default2" && p.Room.EndsWith("/entrance_intro.arm", StringComparison.OrdinalIgnoreCase) &&
                layout.Walkable?.Invoke(p.X, p.Y) == true)
                return new(Poe2QuestObjects.WoundedMan, "Metadata/NPC/Four_Act1/intro_zombie_interact/introsettlerpeasant01bloody.ao",
                    p.Room, p.X, p.Y, p.Angle);
        return null;
    }

    /// <summary>The objects the area's server objects are made from: with the quest objects on, the level's plus the
    /// quest objects its tiles place (Leitis, the rune stakes) and the ally of each summon point (Una at the Grim Tangle's
    /// and the Tree of Souls' "Summon Una", Finn at each "Summon Finn"), created by the point's click, or on entry once
    /// summoned.</summary>
    static IReadOnlyList<Poe2Areas.PlacedObject> Poe2WithQuestObjects(string remote, ushort hash, IReadOnlyList<Poe2Areas.PlacedObject> objects,
        ServerLevelsPoe2.AreaData layout, IReadOnlySet<string> flags)
    {
        if (!Poe2QuestObjectsOn) return objects;
        var added = new List<Poe2Areas.PlacedObject>(layout.QuestTiles);
        if (Poe2AreaId(hash) == "G1_1" && RiverbankGuide(layout, objects, flags) is { } guide) added.Add(guide);
        added.AddRange(Poe2QuestObjects.SummonedAllies(objects));
        if (added.Count > 0)
            Console.WriteLine($"[gateway] {remote} {Poe2AreaId(hash)}: quest objects " + string.Join(", ", added.Select(o => $"{o.Type.Split('/')[^1]} ({o.X}, {o.Y})")));
        return added.Count == 0 ? objects : [.. objects, .. added];
    }

    /// <summary>The server object types with the fallen Hooded One's controller (quest-objects.json's
    /// HoodedMentorController) when Game_POE2_MENTOR_CONTROLLER is on (the default) and the quest objects are not merged
    /// already: the controller only links him (Poe2MentorController), so it does not wait for Game_POE2_QUEST_OBJECTS.</summary>
    static IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> Poe2WithControllerType(IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types)
    {
        if (!Poe2MentorController.Enabled || types.ContainsKey(Poe2MentorController.Controller)
            || !Poe2QuestObjectTypes.Value.TryGetValue(Poe2MentorController.Controller, out var controller)) return types;
        return new Dictionary<string, Poe2ServerObjects.ObjectType>(types, StringComparer.OrdinalIgnoreCase) { [controller.Id] = controller };
    }

    /// <summary>The objects without the quest blockers this server must not send (Poe2QuestBlocking): all of them with
    /// Game_POE2_QUEST_BLOCKERS=0, and any whose unblock flag nothing here sets (the Grim Tangle's roots and the memorial
    /// gate need the quest objects, the arena's exit gate the boss framework or Game_POE2_QUEST_KILLS=1).</summary>
    static IReadOnlyList<Poe2Areas.PlacedObject> Poe2ServedBlockers(string remote, string area, IReadOnlyList<Poe2Areas.PlacedObject> objects)
    {
        bool on = Poe2QuestBlocking.Enabled;
        var kept = objects.Where(o => !Poe2QuestBlocking.IsBlocker(o.Type)
            || on && Poe2QuestBlocking.Openable(o.Type, Poe2QuestObjectsOn, Poe2Bosses.Enabled, Poe2QuestKillsOn)).ToList();
        if (kept.Count != objects.Count)
            Console.WriteLine($"[gateway] {remote} {area}: {objects.Count - kept.Count} quest blocker(s) not sent " +
                              (on ? "(their unblock flag needs Game_POE2_QUEST_OBJECTS=1 / Game_POE2_BOSSES=1)" : "(Game_POE2_QUEST_BLOCKERS=0)"));
        return kept.Count == objects.Count ? objects : kept;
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
            // Only the bosses with kill flags: Count Geonor has none, his room's trigger is the Putrid Wolf's.
            var bosses = Poe2BossTable.Value.InArea(id).Select(b => (Boss: b, Kills: (IReadOnlyList<string>)[.. new[] { b.KillFlag }.OfType<string>()
                .Concat(InstanceSessionPoe2.BossScripts.Find(b.Id)?.KillFlags ?? []).Distinct()])).Where(b => b.Kills.Count > 0).ToList();
            var spots = Poe2Bosses.Assign([.. bosses.Select(b => b.Boss)], layout.Points.Where(p => p.Name == MapBossPoint).Select(p => (p.X, p.Y, p.Angle))
                .Concat(objects.Where(o => o.Type.EndsWith("BossRoomMinimapIcon", StringComparison.Ordinal)).Select(o => (o.X, o.Y, o.Rotation))), objects);
            for (int i = 0; i < bosses.Count; i++)
                if (spots[i].Spot is { } spot && Poe2QuestObjects.BossSkip(spot.X, spot.Y, bosses[i].Kills,
                        Poe2Drops.BossQuestItems.GetValueOrDefault(bosses[i].Boss.Id)) is { } skip)
                    triggers.Add(skip);
        }
        if (triggers.Count > 0)
            Console.WriteLine($"[gateway] {remote} {id}: quest triggers " + string.Join(", ", triggers.Select(t => $"({t.X}, {t.Y}) {string.Join("+", t.Sets)}")));
        return triggers;
    }
}
