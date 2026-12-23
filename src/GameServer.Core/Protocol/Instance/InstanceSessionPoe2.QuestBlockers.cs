using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The quest blockers (<see cref="Poe2QuestBlocking"/>; 2026-12-04): the server objects whose Positioned blocks
/// by quest flags (the Grim Tangle's roots, the memorial gate, the Cemetery arena's exit gate). The client blocks its own
/// walk at them; the server's walk estimate stops there too while the player's flags keep them closed, so the estimate
/// does not run past a way the client cannot take. The blockers the client makes itself (the Act 2 caravan's side ramp)
/// count the same without an object (<see cref="Poe2QuestBlocking.Held"/>).</summary>
public sealed partial class InstanceSessionPoe2
{
    // The walk estimate's walkability: the given one, and not inside a present quest blocker that blocks the player's
    // flags now (evaluated at each step: a flag set later opens the way at once).
    private Func<int, int, bool>? WithQuestBlockers(Func<int, int, bool>? walkable)
    {
        if (!Poe2QuestBlocking.Enabled || _heldBlockers.Count == 0 && !_objects.Any(o => o.Blocking is not null)) return walkable;
        return (x, y) =>
        {
            foreach (var o in _objects)
                if (o.Blocking is { } keys && Poe2QuestBlocking.Footprint(keys, o.GridX, o.GridY, x, y)
                    && o.Present(_questFlags) && Poe2QuestBlocking.Blocks(keys, _questFlags))
                    return false;
            return !HeldClosed(x, y) && (walkable is null || walkable(x, y));
        };
    }

    // The area's client-made blockers.
    private readonly IReadOnlyList<Poe2QuestBlocking.Held> _heldBlockers;

    private bool HeldClosed(int x, int y)
    {
        foreach (var b in _heldBlockers)
            if (Poe2QuestBlocking.Footprint(b.Keys, b.GridX, b.GridY, x, y) && Poe2QuestBlocking.Blocks(b.Keys, _questFlags)) return true;
        return false;
    }

    // The caravan's scene for the client's next look at it, when a quest flag changes in the town (live, build 27491293:
    // this message alone leaves the ramp up on entering). The scene it enters in is 0x1e's, Poe2Travel.EntryScene, by the
    // same rule: only the Hooded One's reveal, for which it lowers the side ramp, and only while the ramp's blockers leave
    // the way open. Any other scene keeps that ramp up, as no scene at all does. 1.0's message; 0.5.5's was not read.
    private IEnumerable<byte[]> TownSceneMessages()
    {
        if (Poe2Build.Is100 && LaterActsTravel && _area is { } here && here.Id == Poe2Travel.Current?.Town
            && Poe2Travel.SideRampOpen(_heldBlockers, _questFlags))
            yield return InstanceProtocolPoe2.TownScene(Poe2Travel.RevealScene);
    }

    /// <summary>Whether a quest blocker closes the cell for the player now (tests, logs).</summary>
    public bool QuestBlocked(int x, int y)
    {
        lock (_lock)
            return Poe2QuestBlocking.Enabled && (HeldClosed(x, y) || _objects.Any(o => o.Blocking is { } keys
                && Poe2QuestBlocking.Footprint(keys, o.GridX, o.GridY, x, y) && o.Present(_questFlags)
                && Poe2QuestBlocking.Blocks(keys, _questFlags)));
    }
}
