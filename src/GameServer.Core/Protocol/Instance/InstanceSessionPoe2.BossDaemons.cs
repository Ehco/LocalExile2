namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A boss's daemons and server-triggered parts (Agents/docs/poe2-act1-bosses.md, Beira): a move_daemon part's monster
/// (MoveDaemon row → MonsterVarieties, <see cref="MoveDaemonData"/>), which the server creates, moves and removes while the
/// client only draws it, and a skill the boss's action releases at its clip's contacts as a triggered action of its own
/// (S→C 0x1f9: Beira's HagBossIceSpear from HagBossIceSpearBarrage). Both behind <c>Game_POE2_BOSS_DAEMONS</c> /
/// <c>Game_POE2_BOSS_TRIGGERED_SHOTS</c> (on).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    // The monsters a boss runs as daemons: no AI of their own, no damage taken (InvisibleFire.ot's Stats:
    // base_cannot_be_damaged, untargetable_by_monster_ai), removed and kept back again when their move ends.
    private readonly HashSet<int> _daemons = [];

    internal bool IsDaemon(int k) => _daemons.Contains(k);

    // Wakes a dormant monster of `variety` at a cell as the i-th boss's daemon: created (0x2f7) without its Emerge, held from
    // deciding while it lives. Null when none is left.
    internal (int K, List<byte[]> Sent)? WakeDaemon(int i, string variety, (int X, int Y) cell, double now)
    {
        var pool = DormantOf(variety);
        if (pool.Count == 0) return null;
        int k = pool[0];
        var sent = WakeDormant(k, cell, now, emerge: false).ToList();
        NoteWoken(i, k);
        _daemons.Add(k);
        var s = _monsterStates[k];
        (s.Aggro, s.NextDecision, s.FreeAt) = (false, double.PositiveInfinity, double.PositiveInfinity);
        return (k, sent);
    }

    // The k-th daemon walks straight to `to` at its variety's speed (the client walks it at its own: MonsterWalk).
    internal IEnumerable<byte[]> WalkDaemon(int k, (int X, int Y) to, double now)
    {
        if (!_daemons.Contains(k) || _dormant[k] || _monsterLife[k] <= 0) yield break;
        var s = _monsterStates[k];
        s.Walk.Speed = Math.Max(1, _monsters[k].Variety?.MovementSpeed ?? 1) * MonsterSpeedScale;
        if (!Pinned(k, now) && s.Walk.Go(to, now, MonsterCorrectionSeconds) is { } order) yield return SendWalk(MonsterId(k), s.Walk, order, now);
    }

    // The k-th daemon's move is over: removed (0x2fa) and kept back dormant for the next use.
    internal IEnumerable<byte[]> ReleaseDaemon(int k, double now)
    {
        if (!_daemons.Remove(k) || _dormant[k]) yield break;
        _dormant[k] = true;
        _monsterLife[k] = 0;
        _usedCorpses.Add(k);
        _addObjects.Remove(k);
        var s = _monsterStates[k];
        (s.Aggro, s.Hit, s.Target, s.SwingTarget, s.Grudge, s.Clock) = (false, null, null, null, null, null);
        (s.NextDecision, s.FreeAt) = (now, now);
        s.Walk.Stop(now);
        foreach (var b in _bosses.Values) b.Woken.Remove(k);
        yield return InstanceProtocolPoe2.RemoveObject(MonsterId(k));
    }

    // The i-th boss starts one of its skills as a triggered action (S→C 0x1f9) with a sequence of its own, at a cell and,
    // when `atPlayer`, at the player as its target object (flag 0x20: the client aims at the player's own position, the
    // handler 0x14215b26c → action +0x150). Returns the message and the sequence (a projectile's hit names that action).
    internal (byte[] Message, ushort Sequence) BossTriggeredAction(int i, string effect, (int X, int Y) at, bool atPlayer)
    {
        ushort sequence = NextActionSequence(MonsterId(i));
        return (InstanceSkillsPoe2.TriggeredAction(MonsterId(i), BossSkillId(i, effect), sequence, at.X, at.Y, TriggeredPartFlags,
            atPlayer ? PlayerId : null), sequence);
    }
}
