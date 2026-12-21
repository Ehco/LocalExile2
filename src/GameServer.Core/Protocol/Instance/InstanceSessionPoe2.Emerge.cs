using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Monsters that wait hidden and emerge when the player comes near (PORTING-POE2.md, wave 80; the data:
/// <see cref="Poe2MonsterEmerge"/>). The creation blob already puts them in their waiting state (Transitionable 1, shared
/// states 0), whose client script hides them (the Mud Burrow's larvae on the ceiling, invisible) or freezes them (the
/// ranged larvae in their burrow). Until now the server never started their emerge, so the client showed them only
/// when their first attack replaced the paused clip: they "spawned out of nowhere".
/// <list type="bullet">
/// <item>While a <b>hidden</b> one waits it counts as dead everywhere (no AI, no target, no hit, not a corpse), as a
/// boss's dormant add; a <b>lurking</b> one (visible, frozen) can be hit and rises when hit or aggroed.</item>
/// <item>It rises when the player comes within <see cref="Poe2MonsterEmerge.RiseCells"/>: S→C 0x1c8 starts its emerge
/// basic action in place (the client's <c>on_start_Emerge</c> shows it and plays the .act's Emerge clip), then the
/// component update 0x2f9 steps its Transitionable to 2 (reader 0x142190700 on build 26744644: it walks the state up one
/// at a time and runs each step's on_transition) or sets its waiting state to 1. It is busy for the clip, then fights
/// as any other.</item>
/// <item>"Aggro" varieties (no emerge; the Lumbering Drowned, the Quill Crabs …) get the Transitionable step to 2 when
/// they first aggro: their on_transition plays their aggro sound.</item>
/// </list>
/// A boss rises when its fight starts (<see cref="BossRise"/>). <c>Game_POE2_EMERGE=0</c> turns all of it off (the Gateway leaves the
/// entries out).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private enum EmergePhase : byte { None, Waiting, Risen }

    private EmergePhase[] _emerge = [];
    private bool[] _aggroStepped = [];

    /// <summary>Whether the i-th monster still waits to emerge.</summary>
    public bool IsWaitingToEmerge(int i) { lock (_lock) return i >= 0 && i < _emerge.Length && _emerge[i] == EmergePhase.Waiting; }

    /// <summary>Whether the i-th monster has emerged.</summary>
    public bool HasEmerged(int i) { lock (_lock) return i >= 0 && i < _emerge.Length && _emerge[i] == EmergePhase.Risen; }

    private bool WaitingToEmerge(int i) => i < _emerge.Length && _emerge[i] == EmergePhase.Waiting;

    // On entering the world, after the bosses are known: every emerge monster that is not a boss or a boss's kept-back
    // add waits; a hidden one counts as dead (and as a used corpse) until it rises.
    private void ArriveEmerge()
    {
        _emerge = new EmergePhase[_monsters.Count];
        _aggroStepped = new bool[_monsters.Count];
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsters[i].Emerge is not { Emerges: true } e || _bosses.ContainsKey(i) || _dormant[i] || _monsterLife[i] <= 0) continue;
            _emerge[i] = EmergePhase.Waiting;
            if (e.Hidden) { _monsterLife[i] = 0; _usedCorpses.Add(i); }
        }
    }

    // Each tick, before the monsters decide: the waiting monsters the player has come near (or a lurking one that was hit)
    // rise.
    private IEnumerable<byte[]> EmergeTick((int X, int Y) player, double now)
    {
        for (int i = 0; i < _emerge.Length; i++)
        {
            if (_emerge[i] != EmergePhase.Waiting) continue;
            var e = _monsters[i].Emerge!;
            var s = _monsterStates[i];
            bool near = _playerLife > 0 && Distance(MonsterCell(i, now), player) <= Poe2MonsterEmerge.RiseCells;
            bool provoked = !e.Hidden && s.Aggro;
            // Not before the monsters act (ArrivalSeconds after entering, moved on by pauses: its first decision).
            if (now < s.NextDecision - Stagger(i) || !near && !provoked) continue;
            foreach (var m in Rise(i, e, now)) yield return m;
        }
    }

    // Each tick, after the monsters decide: the aggro varieties that have aggroed step their Transitionable, once.
    private IEnumerable<byte[]> AggroStepTick()
    {
        for (int i = 0; i < _emerge.Length; i++)
        {
            if (_emerge[i] != EmergePhase.None || _aggroStepped[i] || _monsters[i].Emerge is not { Via: Poe2MonsterEmerge.ViaAggro }
                || _monsterLife[i] <= 0 || !_monsterStates[i].Aggro || TransitionUpdate(i) is not { } step) continue;
            _aggroStepped[i] = true;
            yield return step;
        }
    }

    // The rise: the emerge action in place (0x1c8), then the Transitionable at 2 or the waiting state at 1 (0x2f9); the
    // monster is alive and aggroed but busy for its clip.
    private IEnumerable<byte[]> Rise(int i, Poe2MonsterEmerge.Entry e, double now)
    {
        _emerge[i] = EmergePhase.Risen;
        if (e.Hidden)
        {
            _monsterLife[i] = (int)_monsters[i].Object.Life;
            _usedCorpses.Remove(i);
        }
        var s = _monsterStates[i];
        s.Aggro = true;
        s.FreeAt = s.NextDecision = now + e.RiseSeconds;
        foreach (var m in RiseMessages(i, e, now)) yield return m;
    }

    private IEnumerable<byte[]> RiseMessages(int i, Poe2MonsterEmerge.Entry e, double now)
    {
        var at = MonsterCell(i, now);
        yield return InstanceSkillsPoe2.ActionStarted(MonsterId(i), at.X, at.Y, at.X, at.Y, e.ActionId, MonsterActionFlags);
        var update = e.Via == Poe2MonsterEmerge.ViaState ? StateUpdate(i, e.State) : TransitionUpdate(i);
        if (update is not null) yield return update;
    }

    // How long a boss or its add is busy rising: the ACT's clip of the action, else the entry's own estimate.
    private double RiseLength(int i, Poe2MonsterEmerge.Entry e) =>
        e.Action is { } action && AnimationClips.KeyLengthMs(_monsters[i].VarietyId, action) is int ms and > 0 ? ms / 1000.0 : e.RiseSeconds;

    // At the start of a fight: a boss its type creates hidden (the Devourer: create_untransitioned DisableRendering) rises.
    // Its Transitionable stays transitioned over a reset; a waiting state goes back to 0 with the others, so it rises again.
    private IEnumerable<byte[]> BossRise(int i, BossState b, double now)
    {
        if (_monsters[i].Emerge is not { Emerges: true } e) yield break;
        bool byState = e.Via == Poe2MonsterEmerge.ViaState;
        if (byState ? b.Object.State(e.State ?? "") != 0 : b.Risen) yield break;
        b.Risen = true;
        BossBusy(i, now + RiseLength(i, e));
        if (!byState)
        {
            foreach (var m in RiseMessages(i, e, now)) yield return m;
            yield break;
        }
        var at = MonsterCell(i, now);
        yield return InstanceSkillsPoe2.ActionStarted(MonsterId(i), at.X, at.Y, at.X, at.Y, e.ActionId, MonsterActionFlags);
        foreach (var m in SetBossState(i, e.State!, 1)) yield return m;
    }

    // The component update stepping the i-th monster's Transitionable to its transitioned state (2), or null without one.
    private byte[]? TransitionUpdate(int i)
    {
        int index = _monsters[i].Object.ComponentIndex("Transitionable");
        return index < 0 ? null : InstanceProgressionPoe2.ComponentUpdate(MonsterId(i), (byte)index, [RisenTransitionState]);
    }

    // The component update setting the i-th monster's shared state to 1, or null without it.
    private byte[]? StateUpdate(int i, string? state)
    {
        var o = _monsters[i].Object;
        int index = o.ComponentIndex("StateMachine");
        if (state is null || index < 0 || o.State(state) is null) return null;
        return InstanceProgressionPoe2.ComponentUpdate(MonsterId(i), (byte)index, o.WithState(state, 1).StateMachineData());
    }

    /// <summary>The Transitionable state an emerged (or aggroed) monster is stepped to: the transitioned one (the .ot's
    /// default num_states).</summary>
    public const byte RisenTransitionState = 2;
}
