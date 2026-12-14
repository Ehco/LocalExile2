using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The quest blockers (<see cref="Poe2QuestBlocking"/>; 2026-12-04): the server objects whose Positioned blocks
/// by quest flags (the Grim Tangle's roots, the memorial gate, the Cemetery arena's exit gate). The client blocks its own
/// walk at them; the server's walk estimate stops there too while the player's flags keep them closed, so the estimate
/// does not run past a way the client cannot take.</summary>
public sealed partial class InstanceSessionPoe2
{
    // The walk estimate's walkability: the given one, and not inside a present quest blocker that blocks the player's
    // flags now (evaluated at each step: a flag set later opens the way at once).
    private Func<int, int, bool>? WithQuestBlockers(Func<int, int, bool>? walkable)
    {
        if (!Poe2QuestBlocking.Enabled || !_objects.Any(o => o.Blocking is not null)) return walkable;
        return (x, y) =>
        {
            foreach (var o in _objects)
                if (o.Blocking is { } keys && Poe2QuestBlocking.Footprint(keys, o.GridX, o.GridY, x, y)
                    && o.Present(_questFlags) && Poe2QuestBlocking.Blocks(keys, _questFlags))
                    return false;
            return walkable is null || walkable(x, y);
        };
    }

    /// <summary>Whether a quest blocker closes the cell for the player now (tests, logs).</summary>
    public bool QuestBlocked(int x, int y)
    {
        lock (_lock)
            return Poe2QuestBlocking.Enabled && _objects.Any(o => o.Blocking is { } keys
                && Poe2QuestBlocking.Footprint(keys, o.GridX, o.GridY, x, y) && o.Present(_questFlags)
                && Poe2QuestBlocking.Blocks(keys, _questFlags));
    }
}
