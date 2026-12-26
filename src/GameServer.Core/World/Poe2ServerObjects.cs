using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 server objects other than exits and monsters (PORTING-POE2.md, wave 27): NPCs, the waypoint, the stash and
/// the like, from data/poe2/server-objects.json (scripts/re/poe2/server_objects.py), and the ones an area's capture
/// places. An NPC's shared states follow the player's quest flags: each type's per_player_quest_flag_state_&lt;state&gt;_&lt;value&gt;
/// rules set the state to the value when the player has the flag, else it keeps its .ot default
/// (<see cref="ServerObjectPoe2.ForFlags"/>). The town places every variant of an NPC (Renly, RenlyIntro,
/// RenlyAfterIronCount, ...); their "visible" states show the one for the player's progress (the client's
/// on_or_create_state_visible_* scripts hide the others).
/// </summary>
public static class Poe2ServerObjects
{
    /// <param name="Components">The type's .ot components in deserialize order.</param>
    /// <param name="SharedStates">Its StateMachine's shared states and .ot defaults, in .ot order.</param>
    /// <param name="QuestFlagStates">[state, value, quest flag] rules, in .ot order.</param>
    /// <param name="Talk">The NPC's dialogue options (the NPCTalk rows of the NPCs row with the type's Id).</param>
    /// <param name="Shop">Past Act 1 (wave 99): the NPC's NPCShops Id (G2_Weapons ...), <paramref name="ShopRow"/> its
    /// NPCShop row; <paramref name="TalkFrom"/> the NPCs Id the options are keyed on: the row's own, or the base NPC's
    /// whose options a variant offers (NPCs column _10); null when it has none.</param>
    /// <param name="Ot">The .ot the type is built from when it is not the Id's own: an NPCs row's Metadata column (the
    /// client's object-type register files the Id on that .ot; the kneeling Una of the Tree of Souls).</param>
    /// <param name="SharedTimers">Its StateMachine's define_shared_timer count (the summoned Una of the Tree of Souls: 1).</param>
    /// <param name="Monster">A monster-shaped NPC's MonsterVarieties row (Lachlann, Delwyn; server_objects.py's
    /// "monster"), null for any other type.</param>
    /// <param name="BaseEvents">The .ot chain's BaseEvents keys (server_objects.py's "baseEvents", written since
    /// 2026-12-01; null in an older file).</param>
    /// <param name="Blocking">Positioned's quest-flag blocking (quest_objects.py's "blocking", since 2026-12-04), or
    /// null for a type that does not block by quest flags.</param>
    /// <param name="ClientMade">BaseEvents <c>no_serialise</c> without <c>server_only</c> (quest_objects.py's "clientMade"):
    /// the client makes the object itself, so it is never sent (<see cref="Poe2QuestBlocking.Held"/>).</param>
    public sealed record ObjectType(string Id, string[] Components, string? Model = null, JsonElement[][]? SharedStates = null,
        JsonElement[][]? QuestFlagStates = null, NpcTalk[]? Talk = null, int? NpcRow = null, string? Shop = null,
        int? ShopRow = null, string? TalkFrom = null, string? Ot = null, int SharedTimers = 0, MonsterVariety? Monster = null,
        BaseEventsKeys? BaseEvents = null, Poe2QuestBlocking.Keys? Blocking = null, bool ClientMade = false)
    {
        public IReadOnlyDictionary<int, NpcTalk> Talks =>
            (Talk ?? []).GroupBy(t => t.Index).ToDictionary(g => g.Key, g => g.First());

        public IReadOnlyList<(string Name, int Default)> States =>
            [.. (SharedStates ?? []).Select(s => (s[0].GetString()!, s[1].GetInt32()))];

        public IReadOnlyList<(string State, int Value, string Flag)> Rules =>
            [.. (QuestFlagStates ?? []).Select(r => (r[0].GetString()!, r[1].GetInt32(), r[2].GetString()!))];
    }

    /// <summary>A type's BaseEvents <c>serialisation_start_flag</c>, or null: the object is sent only to a character
    /// with that flag (the Grelwood's <c>FarrowTreeOfSoulsSummon</c>: ExpeditionQuestCatacombsUnlocked), as a summoned
    /// ally's <see cref="ServerObjectPoe2.AppearFlag"/>.</summary>
    /// <param name="BossCheckpoint">Its <c>set_boss_checkpoint</c> (<see cref="ServerObjectPoe2.IsBossCheckpoint"/>).</param>
    public sealed record BaseEventsKeys(string? SerialisationStartFlag = null, bool BossCheckpoint = false);

    /// <summary>A monster-shaped NPC's MonsterVarieties row and LifeMultiplier (percent): its type carries the Monster
    /// component, so the client builds it from a <c>"&lt;Id&gt;@&lt;level&gt;"</c> type S→C 0x21 registers
    /// (<see cref="ServerObjectPoe2.CreationPath"/>).</summary>
    public sealed record MonsterVariety(ushort Row, int LifeMultiplier = 100);

    public const string DefaultPath = "data/poe2/server-objects.json";

    /// <summary>The later acts' types (wave 99; `POE2_EXTRA_OBJECTS=… server_objects.py`), read only with
    /// Game_POE2_LATER_ACTS=1.</summary>
    public const string LaterPath = "data/poe2/server-objects-later.json";

    /// <summary>The types by Id, or an empty table without the file.</summary>
    public static IReadOnlyDictionary<string, ObjectType> Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return new Dictionary<string, ObjectType>();
        var rows = JsonSerializer.Deserialize<ObjectType[]>(File.ReadAllText(path), JsonOptions) ?? [];
        return WithBaseTalks(rows).ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The components whose 0x2f7 data is empty (<see cref="ServerObjectPoe2.Blob"/>): where they stand in the
    /// list does not move a byte.</summary>
    static readonly HashSet<string> NoData = ["BaseEvents", "Pathfinding", "Functions", "ControlZone", "HideoutDoodad"];

    /// <summary>A component list's blob layout: its data-carrying components in order. Two lists with the same layout
    /// give blobs of the same shape (scripts/re/poe2/object_types_check.py, wave 99).</summary>
    public static string Layout(IReadOnlyList<string> components) => string.Join(",", components.Where(c => !NoData.Contains(c)));

    /// <summary>
    /// Act 1's types with the later acts' added (wave 99): Act 1 wins for an Id both have. Each later type passed
    /// object_types_check.py (its .ot chain resolves, BaseEvents server_only and not client_only / no_serialise, the
    /// list is the merge's; build 26744644 has no .otc). With <paramref name="liveLayoutsOnly"/> a later type is kept
    /// only when an Act 1 type, whose blobs the client read live, has its <see cref="Layout"/> (55 + 16 of 161; the
    /// rest only reorder or drop live components). A later type with a ControlZone gets it written
    /// (<see cref="ServerObjectPoe2.AllowControlZone"/>: no data, its readers are `ret 0`). One note per type left out.
    /// </summary>
    public static IReadOnlyDictionary<string, ObjectType> WithLater(IReadOnlyDictionary<string, ObjectType> act1,
        IReadOnlyList<ObjectType> later, bool liveLayoutsOnly, List<string> notes)
    {
        var merged = new Dictionary<string, ObjectType>(act1, StringComparer.OrdinalIgnoreCase);
        var live = act1.Values.Select(t => Layout(t.Components)).ToHashSet();
        foreach (var t in WithBaseTalks(later))
        {
            if (merged.ContainsKey(t.Id)) continue;
            if (liveLayoutsOnly && !live.Contains(Layout(t.Components)))
            {
                notes.Add($"{t.Id}: layout {Layout(t.Components)} not seen live (Game_POE2_LATER_OBJECTS=live)");
                continue;
            }
            if (t.Components.Contains("ControlZone")) ServerObjectPoe2.AllowControlZone(t.Id);
            merged[t.Id] = t;
        }
        return merged;
    }

    /// <summary>The later file's types (empty without it).</summary>
    public static IReadOnlyList<ObjectType> LoadLater(string path = LaterPath) =>
        File.Exists(path) ? JsonSerializer.Deserialize<ObjectType[]>(File.ReadAllText(path), JsonOptions) ?? [] : [];

    /// <summary>Whether a file names where its NPCs' options come from (<see cref="ObjectType.TalkFrom"/>, written by
    /// server_objects.py since 2026-12-01): then each row's Talk is the client's own choice and is taken as it is.</summary>
    public static bool HasTalkSources(IReadOnlyList<ObjectType> rows) => rows.Any(t => t.TalkFrom is not null);

    /// <summary>
    /// An NPC's options as the client picks them. An NPC's variants (RenlyIntro, RenlyAfterIronCount, UnaAfterIronCount,
    /// ...) have NPCs rows of their own with no NPCTalk rows: the client offers the base row's options (NPCs column _10)
    /// and sends their indices (live 2026-11-29: RenlyIntro's "Devourer" quest was option 16, Renly's MudBurrower).
    /// server_objects.py writes that base's rows into the variant ("talkFrom"); a row without either has none (the
    /// Grelwood's Hooded One in the tree, NPCs row 300: the client offered nothing live on 2026-12-01).
    /// <para>A file older than "talkFrom" keeps the earlier rule until it is regenerated: the longest type id that
    /// prefixes the variant's, with options. It agrees with _10 for every camp variant but gives the Grelwood's Hooded
    /// Ones the camp Hooded One's options, which the client does not offer.</para>
    /// </summary>
    public static IEnumerable<ObjectType> WithBaseTalks(IReadOnlyList<ObjectType> rows)
    {
        if (HasTalkSources(rows))
        {
            foreach (var t in rows) yield return t;
            yield break;
        }
        foreach (var t in rows)
        {
            if (t.Talk is { Length: > 0 } || !t.Components.Contains("NPC")) { yield return t; continue; }
            var baseType = rows.Where(b => b.Talk is { Length: > 0 } && b.Id.Length < t.Id.Length
                    && t.Id.StartsWith(b.Id, StringComparison.OrdinalIgnoreCase))
                .MaxBy(b => b.Id.Length);
            yield return baseType is null ? t : t with { Talk = baseType.Talk };
        }
    }

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>A type's shared state values for a player with these quest flags (<see cref="ServerObjectPoe2.ForFlags"/>).</summary>
    public static IReadOnlyList<int> States(ObjectType type, IReadOnlySet<string> questFlags) =>
        Of(type, 0, 0).ForFlags(questFlags).SharedStates!;

    /// <summary>A type's object at a cell, its states at their .ot defaults (a summon point the server shows starts from
    /// the server's value, <see cref="Poe2QuestObjects.ServerDefaults"/>).</summary>
    public static ServerObjectPoe2 Of(ObjectType type, int x, int y, float rotation = 0, string? model = null)
    {
        var defaults = Poe2LoreObjects.Open(type, Poe2QuestObjects.StatesWithServerDefaults(type.Id, type.States));
        var readFlag = Poe2LoreObjects.ReadFlag(type);
        return new(type.Id, x, y, type.Components, rotation, model ?? type.Model, [.. defaults.Select(s => s.Default)],
            TransitionState: (byte)(Poe2LoreObjects.StartsTransitioned(type) ? 2 : 1))
            {
                StateDefaults = defaults, StateRules = [.. type.Rules, .. Poe2QuestObjects.ServerRulesFor(type.Id)], Talks = type.Talks, NpcRow = type.NpcRow,
                SharedTimers = type.SharedTimers,
                AppearFlag = Poe2QuestObjects.AppearFlags.GetValueOrDefault(type.Id) ?? type.BaseEvents?.SerialisationStartFlag,
                InPlaceParts = Poe2QuestTriggers.PlayedInPlace.GetValueOrDefault(type.Id) ?? (readFlag is null ? [] : [Poe2QuestTriggers.Transition]),
                DirtyFlags = DirtyFlagsOf(type.Talk),
                GoneFlags = Poe2QuestObjects.GoneFlags.GetValueOrDefault(type.Id) ?? [],
                AwaitsSummon = Poe2QuestObjects.IsSummoned(type.Id),
                // Only a type with a Transitionable (wave 97: Renly, RenlyIntro, Una ...).
                TransitionFlag = type.Components.Contains("Transitionable") ? Poe2QuestTriggers.TransitionFlags.GetValueOrDefault(type.Id) ?? readFlag : null,
                Blocking = type.Blocking,
                IsBossCheckpoint = type.BaseEvents?.BossCheckpoint ?? false,
            };
    }

    /// <summary>The flags of the options whose script sends their NPC's change in place
    /// (<see cref="Poe2QuestTriggers.DirtyScript"/>): each such option's start, script and finish flags.</summary>
    public static IReadOnlySet<string> DirtyFlagsOf(IEnumerable<NpcTalk>? talk) =>
        (talk ?? []).Where(t => Poe2QuestTriggers.DirtyScript(t.Script))
            .SelectMany(t => t.StartFlags.Concat(t.DelayedFlags.Select(d => d.Flag)).Concat(t.FinishFlags)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The captured objects of the types the server can write, their states at the .ot defaults (the session
    /// sets them for the player's flags); one note per type left out. A monster-shaped NPC (<see cref="ObjectType.Monster"/>)
    /// is at the area's monster <paramref name="level"/>, its life from <paramref name="levels"/> as a monster's
    /// (<see cref="Poe2Monsters.Life"/>).</summary>
    public static IReadOnlyList<ServerObjectPoe2> InArea(IReadOnlyList<Poe2Areas.PlacedObject> objects,
        IReadOnlyDictionary<string, ObjectType> types, List<string> notes, byte level = 1,
        IReadOnlyList<Poe2Monsters.LevelStats>? levels = null)
    {
        var placed = new List<ServerObjectPoe2>();
        var skipped = new HashSet<string>();
        foreach (var o in objects)
        {
            if (!types.TryGetValue(o.Type, out var t)) continue;
            if (t.Monster is null ? !ServerObjectPoe2.CanSerialize(t.Id, t.Components) : !ServerObjectPoe2.CanSerializeMonster(t.Components))
            {
                if (skipped.Add(t.Id)) notes.Add($"{t.Id}: components {string.Join(", ", t.Components)} not written");
                continue;
            }
            // A Preload carries nothing, but a file older than "baseEvents" does not say whether the type waits for a
            // serialisation_start_flag (FarrowTreeOfSoulsSummon does): such a type is left out until it is regenerated.
            if (t.Monster is null && t.Components.Contains("Preload") && t.BaseEvents is null)
            {
                if (skipped.Add(t.Id)) notes.Add($"{t.Id}: a Preload and no \"baseEvents\" in the file: not written " +
                                                 "(rerun python scripts/re/poe2/server_objects.py)");
                continue;
            }
            var obj = Of(t, o.X, o.Y, o.Rotation, o.Model) with { Height = o.Height, Pose = o.Pose };
            placed.Add(t.Monster is { } m ? obj with { Monster = MonsterPart(m, level, levels) } : obj);
        }
        return placed;
    }

    /// <summary>A monster-shaped NPC's monster part at a level (1..100).</summary>
    public static NpcMonsterPoe2 MonsterPart(MonsterVariety variety, byte level, IReadOnlyList<Poe2Monsters.LevelStats>? levels)
    {
        level = Math.Clamp(level, (byte)1, (byte)100);
        var stats = levels is not null && level <= levels.Count ? levels[level - 1] : null;
        var life = Poe2Monsters.Life(new Poe2Monsters.Variety("", variety.Row, [], LifeMultiplier: variety.LifeMultiplier), stats);
        return new(variety.Row, level, life);
    }
}
