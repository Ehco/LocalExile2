using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The monsters of each live PoE2 area instance across entries (wave 107, Game_POE2_PROGRESSION_RULES=1). PoE keeps an
/// area instance for a while after its last player leaves (<see cref="InstanceRegistry.Lifetime"/>, 6 minutes): going
/// back in finds the monsters killed still dead and the same packs in the same places. Without this the Gateway rolled
/// the area's monsters again on every entry, so a monster killed came back on a re-entry.
/// <list type="bullet">
/// <item>The first entry rolls the instance's monsters (the caller's <c>roll</c>) and keeps the list.</item>
/// <item>Each entry gets the ones not killed yet, with their positions in the kept list.</item>
/// <item>Leaving records which of them died; the instance is forgotten once it has been empty for the lifetime (Auth
/// gives a new instance id by then, so a forgotten one is never asked for again).</item>
/// </list>
/// The survivors come back at full life where they were placed (as the player's death heals them, wave 23). Thread-safe.
/// </summary>
public sealed class Poe2InstanceMonsters(TimeProvider? clock = null, TimeSpan? lifetime = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly TimeSpan _lifetime = lifetime ?? new InstanceRegistry().Lifetime;
    private readonly Dictionary<string, Entry> _instances = new(StringComparer.Ordinal);

    private sealed class Entry(IReadOnlyList<Poe2Monster> all)
    {
        public readonly IReadOnlyList<Poe2Monster> All = all;
        public readonly HashSet<int> Dead = [];
        public int Connections;
        public DateTimeOffset? EmptySince;
    }

    /// <summary>One entry into an instance: its living monsters and, for each, its position in the instance's list.</summary>
    public sealed record Visit(string Key, IReadOnlyList<Poe2Monster> Monsters, IReadOnlyList<int> Index, bool Rolled);

    /// <summary>The instances kept (live or within their lifetime).</summary>
    public int Count { get { lock (_instances) { Prune(); return _instances.Count; } } }

    /// <summary>Enters the instance <paramref name="key"/>: its monsters not killed yet, rolled by <paramref name="roll"/>
    /// on the first entry (or after the instance expired).</summary>
    public Visit Enter(string key, Func<IReadOnlyList<Poe2Monster>> roll)
    {
        lock (_instances)
        {
            Prune();
            bool rolled = false;
            if (!_instances.TryGetValue(key, out var entry))
            {
                _instances[key] = entry = new Entry(roll());
                rolled = true;
            }
            entry.Connections++;
            entry.EmptySince = null;
            var index = Enumerable.Range(0, entry.All.Count).Where(i => !entry.Dead.Contains(i)).ToList();
            return new Visit(key, [.. index.Select(i => entry.All[i])], index, rolled);
        }
    }

    /// <summary>Leaves the instance: the visit's monsters that <paramref name="dead"/> says died (by their position in
    /// the visit's list) stay dead for the next entry.</summary>
    public void Leave(Visit visit, Func<int, bool> dead)
    {
        lock (_instances)
        {
            if (!_instances.TryGetValue(visit.Key, out var entry)) return;
            for (int i = 0; i < visit.Index.Count; i++)
                if (dead(i)) entry.Dead.Add(visit.Index[i]);
            if (--entry.Connections <= 0) (entry.Connections, entry.EmptySince) = (0, _clock.GetUtcNow());
        }
    }

    /// <summary>How many of the instance's monsters were killed (0 for an instance not kept).</summary>
    public int Killed(string key)
    {
        lock (_instances) return _instances.TryGetValue(key, out var entry) ? entry.Dead.Count : 0;
    }

    private void Prune()
    {
        var now = _clock.GetUtcNow();
        foreach (var key in _instances.Where(e => e.Value.EmptySince is { } t && now - t >= _lifetime).Select(e => e.Key).ToList())
            _instances.Remove(key);
    }
}
