using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The number of active minions per skill, which the client counts from the player's minion list
/// (<see cref="InstanceMinionListPoe2"/>); sent to client 1.0.1 only.</summary>
public sealed partial class InstanceSessionPoe2
{
    // The entries the client has.
    private Dictionary<uint, InstanceMinionListPoe2.Change> _listedMinions = [];

    // Once a frame: what changed since the client's list, whatever changed it (a raise, the end of its time, a kill, the
    // limit, a skill switched off). The minions were created in an earlier message, so the client has each object; one whose
    // skill the player no longer has leaves the list. A new area is a new session and a new, empty list.
    private byte[]? MinionListChanges()
    {
        if ((_minions.Count == 0 && _listedMinions.Count == 0) || !Poe2Build.Is101) return null;
        var now = new Dictionary<uint, InstanceMinionListPoe2.Change>();
        foreach (var m in _minions)
            if (InstanceMinionListPoe2.TypeOf(m.Monster.VarietyId) is { } type && PlayerHasSkill(m.SkillId))
                now[m.Id] = new(m.Id, m.SkillId, type);
        var changes = new List<InstanceMinionListPoe2.Change>();
        foreach (var old in _listedMinions.Values)
            if (!now.ContainsKey(old.Id)) changes.Add(old with { Removed = true });
        foreach (var added in now.Values)
            if (!_listedMinions.ContainsKey(added.Id)) changes.Add(added);
        if (changes.Count == 0) return null;
        _listedMinions = now;
        return InstanceMinionListPoe2.Update(PlayerId, changes);
    }

    private bool PlayerHasSkill(uint skillId)
    {
        foreach (var s in _player.Skills ?? [])
            if (s.Id == skillId) return true;
        return false;
    }
}
