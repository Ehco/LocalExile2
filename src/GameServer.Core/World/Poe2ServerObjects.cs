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
    public sealed record ObjectType(string Id, string[] Components, string? Model = null, JsonElement[][]? SharedStates = null,
        JsonElement[][]? QuestFlagStates = null, NpcTalk[]? Talk = null, int? NpcRow = null)
    {
        public IReadOnlyDictionary<int, NpcTalk> Talks =>
            (Talk ?? []).GroupBy(t => t.Index).ToDictionary(g => g.Key, g => g.First());

        public IReadOnlyList<(string Name, int Default)> States =>
            [.. (SharedStates ?? []).Select(s => (s[0].GetString()!, s[1].GetInt32()))];

        public IReadOnlyList<(string State, int Value, string Flag)> Rules =>
            [.. (QuestFlagStates ?? []).Select(r => (r[0].GetString()!, r[1].GetInt32(), r[2].GetString()!))];
    }

    public const string DefaultPath = "data/poe2/server-objects.json";

    /// <summary>The types by Id, or an empty table without the file.</summary>
    public static IReadOnlyDictionary<string, ObjectType> Load(string path = DefaultPath)
    {
        if (!File.Exists(path)) return new Dictionary<string, ObjectType>();
        var rows = JsonSerializer.Deserialize<ObjectType[]>(File.ReadAllText(path), JsonOptions) ?? [];
        return WithBaseTalks(rows).ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
    }

    // An NPC's variants (RenlyIntro, RenlyAfterIronCount, UnaAfterIronCount, ...) have NPCs rows of their own with no
    // NPCTalk rows: the client offers the base NPC's options (the longest type id that prefixes the variant's, with
    // options) and sends their indices (live 2026-11-29: RenlyIntro's "Devourer" quest was option 16, Renly's
    // MudBurrower; with no options the server set no flags and the Miller's reward did nothing).
    public static IEnumerable<ObjectType> WithBaseTalks(IReadOnlyList<ObjectType> rows)
    {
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

    /// <summary>A type's object at a cell, its states at their .ot defaults.</summary>
    public static ServerObjectPoe2 Of(ObjectType type, int x, int y, float rotation = 0, string? model = null) =>
        new(type.Id, x, y, type.Components, rotation, model ?? type.Model, [.. type.States.Select(s => s.Default)])
            {
                StateDefaults = type.States, StateRules = [.. type.Rules, .. Poe2QuestObjects.ServerRulesFor(type.Id)], Talks = type.Talks, NpcRow = type.NpcRow,
                // Only a type with a Transitionable (wave 97: Renly, RenlyIntro, Una ...).
                TransitionFlag = type.Components.Contains("Transitionable") ? Poe2QuestTriggers.TransitionFlags.GetValueOrDefault(type.Id) : null,
            };

    /// <summary>The captured objects of the types the server can write, their states at the .ot defaults (the session
    /// sets them for the player's flags); one note per type left out.</summary>
    public static IReadOnlyList<ServerObjectPoe2> InArea(IReadOnlyList<Poe2Areas.PlacedObject> objects,
        IReadOnlyDictionary<string, ObjectType> types, List<string> notes)
    {
        var placed = new List<ServerObjectPoe2>();
        var skipped = new HashSet<string>();
        foreach (var o in objects)
        {
            if (!types.TryGetValue(o.Type, out var t)) continue;
            if (!ServerObjectPoe2.CanSerialize(t.Id, t.Components))
            {
                if (skipped.Add(t.Id)) notes.Add($"{t.Id}: components {string.Join(", ", t.Components)} not written");
                continue;
            }
            placed.Add(Of(t, o.X, o.Y, o.Rotation, o.Model));
        }
        return placed;
    }
}
