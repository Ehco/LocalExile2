using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The Act 1 quest triggers of wave 97 (the quest audit): the NPC "met" flags, quest items handed over, the NPCTalk
/// script calls the server carries out (EnableWaypoint, AreaTransitionTo, ForceInteractWithNPC) and the bosses' "seen"
/// flags (<see cref="Poe2QuestTriggers"/>).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether an NPCTalk script's AreaTransitionTo sends the player there (the Hooded One's "Travel East" to the
    /// Vastiri Outskirts at the end of Act 1). Off by default (Game_POE2_QUEST_TRAVEL=1): the Act 2 areas are generated
    /// but not tried live; the option still activates the area's waypoint, so the World panel can travel there.</summary>
    public bool QuestTravel { get; set; }

    /// <summary>The area's server objects as last created for the player's flags (their states and Transitionable).</summary>
    public IReadOnlyList<ServerObjectPoe2> ServerObjects { get { lock (_lock) return [.. _objects]; } }

    // When a dialogue ends: the NPC's "met" flag (NPCs QuestFlags: Met-Renly), which gossip options need (Finn's
    // "Met-Renly") and which moves Renly from the camp gate to the forge (Poe2QuestTriggers.TransitionFlags).
    private IEnumerable<byte[]> MetNpc(uint npc)
    {
        if (ServerObjectIndex(npc) is not int i || !_objects[i].IsNpc || _quests.NpcMetFlag(_objects[i].NpcRow) is not { } met) return [];
        return SetQuestFlags([met]);
    }

    // The quest items whose "used" flag was just set leave the main inventory, and their held flags go: a quest item
    // handed to an NPC (Una's lute, the Runed Artifacts to Renly, the Count's ring to Una). Their removals (0xde).
    private List<byte[]> DeliverQuestItems(IReadOnlyList<string> added)
    {
        var sent = new List<byte[]>();
        foreach (string flag in added)
            foreach (string itemId in _quests.QuestItemsUsedBy(flag))
            {
                if (!_itemTypes.TryGetValue(itemId, out var type)) continue;
                foreach (var entry in _mainInventory.Items.Where(e => e.Item.TypeHash == type.Hash).ToList())
                    if (_mainInventory.Remove(entry.Id) is { } removed) sent.Add(removed);
                if (_quests.QuestItemOf(itemId) is { } quest) _questFlags.Remove(quest.Held);
            }
        if (sent.Count > 0) ItemsChanged();
        return sent;
    }

    // An option's script calls, after its flags: EnableWaypoint(area) activates the area's waypoint (0x5a), and
    // AreaTransitionTo(area) sends the player there when QuestTravel is on (0x2f1, arriving by the area's waypoint).
    private IEnumerable<byte[]> RunTalkScript(NpcTalk talk, int npc)
    {
        // The flags of its Delay blocks wait for the session clock; one already waited for keeps its time.
        foreach (var (seconds, flag) in talk.DelayedFlags)
            if (!_questFlags.Contains(flag) && !_delayedFlags.Any(d => d.Flag == flag)) _delayedFlags.Add((observationTime + seconds, flag));
        foreach (var m in SetOwnStates(talk, npc)) yield return m;
        bool changed = false;
        foreach (string area in Poe2QuestTriggers.EnabledWaypoints(talk.Script))
            if (_quests.WaypointBit(area) is not null && _waypoints.Add(area)) changed = true;
        if (changed)
        {
            _onWaypoints?.Invoke([.. _waypoints]);
            yield return WaypointsMessage();
        }
        if (QuestTravel && LeavingTo is null && Poe2QuestTriggers.AreaTransition(talk.Script) is { } to
            && _quests.WaypointBit(to) is int bit && _quests.Waypoints[bit].Hash != _area?.Hash)
        {
            (LeavingTo, LeavingAtWaypoint) = (_quests.Waypoints[bit].Hash, true);
            yield return InstanceProtocolPoe2.ChangeArea(_quests.Waypoints[bit].Hash);
        }
        if (TravelsToHub(talk))
            foreach (var m in ToHub()) yield return m;
        foreach (var m in DeliverBenchTools(talk)) yield return m;   // waves 102, 106: Renly takes the smithing tools back
    }

    // The flags the scripts' Delay blocks have still to set, and when.
    private readonly List<(double At, string Flag)> _delayedFlags = [];

    private IEnumerable<byte[]> DelayedFlagTick(double now)
    {
        var due = _delayedFlags.Where(d => now >= d.At).Select(d => d.Flag).ToList();
        if (due.Count == 0) return [];
        _delayedFlags.RemoveAll(d => due.Contains(d.Flag));
        return SetQuestFlags(due);
    }

    // On entering: a player that left (or was cut off) during a Delay did not get its flags, and an option that closes
    // itself cannot be picked again, so the roots would stay shut for good. They are set now.
    private void SetOverdueFlags(IReadOnlyList<ServerObjectPoe2>? objects)
    {
        var due = (objects ?? []).SelectMany(o => o.Talks.Values).Where(t => t.DelayedFlags.Count > 0 && t.Spent(_questFlags))
            .SelectMany(t => t.DelayedFlags.Select(d => d.Flag)).Where(f => !_questFlags.Contains(f)).ToList();
        if (due.Count == 0) return;
        _questFlags.UnionWith(due);
        _onQuestFlags?.Invoke([.. _questFlags]);
    }

    // SetStateTo( state, value ) on the NPC itself (NpcTalk.OwnStates): the state changes on the server's object and
    // goes to the client in a StateMachine component update (0x2f9, the creation layout with 0x02 per state, as the
    // checkpoints'), whose on_state_<state>_<value> scripts then run on the client: Finn in the Hunting Grounds plays
    // FinnWildLeavingHuntingGrounds and leaves (depart 1). A state the type does not define is ignored.
    private IEnumerable<byte[]> SetOwnStates(NpcTalk talk, int npc)
    {
        if (npc < 0 || npc >= _objects.Length || talk.OwnStates.Count == 0) yield break;
        var before = _objects[npc];
        foreach (var (state, value) in talk.OwnStates) _objects[npc] = _objects[npc].WithState(state, value);
        if (ReferenceEquals(before, _objects[npc]) || _objects[npc].ComponentIndex("StateMachine") is not (>= 0 and var component))
            yield break;
        yield return InstanceProgressionPoe2.ComponentUpdate(ServerObjectId(npc), (byte)component, _objects[npc].StateMachineData());
    }

    // ForceInteractWithNPC(globals.una_injured): once the dialogue has ended, the named NPC's dialogue opens (0xa3), as
    // the client would open it on a click (the injured Hooded One hands over to Una and back while he wakes).
    private IEnumerable<byte[]> ForceInteract(NpcTalk talk)
    {
        if ((Poe2QuestTriggers.ForcedNpc(talk.Script) ?? LaterForcedNpc(talk.Script)) is not { } name) yield break;   // wave 103: Act 3's
        int i = Array.FindIndex(_objects, o => o.IsNpc && o.TypePath.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase));
        if (i < 0) yield break;
        (_talkingTo, _inNpcTalk, _finishFlag, _acceptFlags, _finishAfterTalk) = (ServerObjectId(i), false, null, [], null);
        yield return InstanceNpcsPoe2.Talk(ServerObjectId(i));
    }

    // When a boss's fight starts: the seen flags of its kill flags ("Kill the Devourer" in the tracker).
    private IEnumerable<byte[]> BossSeenFlags(IEnumerable<string> killFlags) =>
        Poe2QuestTriggers.SeenFor(killFlags) is var seen && seen.Any() ? SetQuestFlags(seen) : [];
}
