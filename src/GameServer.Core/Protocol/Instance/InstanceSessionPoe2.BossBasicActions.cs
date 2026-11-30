namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The bosses' basic actions on the framework (PORTING-POE2.md, wave 89; <see cref="BossBasicActionsPoe2"/>): the stance
/// change a phase starts with, the stance a reset returns to, and the Emerge of a dormant monster woken by a summon or a
/// hand-over. Each is a 0x1c8 action start naming the basic action's skill id; behind
/// <see cref="BossBasicActionsPoe2.Enabled"/>.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How long a stance change keeps the boss busy when its phase gives no EnterSeconds of its own (ours: the
    /// clips are not timed).</summary>
    public const double BasicActionSeconds = 1.0;

    /// <summary>Whether this session's bosses play their basic actions (default: <see cref="BossBasicActionsPoe2.Enabled"/>,
    /// env Game_POE2_BOSS_BASIC_ACTIONS=1).</summary>
    public bool BossBasicActions { get; init; } = BossBasicActionsPoe2.Enabled;

    /// <summary>The basic action the i-th monster plays now (the session's lock held), and it is busy for
    /// <paramref name="seconds"/>. Nothing when switched off or its variety does not declare it.</summary>
    internal IEnumerable<byte[]> PlayBasicAction(int i, string action, double now, double seconds)
    {
        if (!BossBasicActions ||!BossBasicActionsPoe2.Declares(_monsters[i].VarietyId, action)) yield break;
        if (BossBasicActionsPoe2.Message(MonsterId(i), MonsterCell(i, now), action) is not { } message) yield break;
        if (seconds > 0) BossBusy(i, now + seconds);
        yield return message;
    }

    // On entering a phase (from EnterPhase): its stance change.
    private IEnumerable<byte[]> BossPhaseBasicAction(int i, BossPhasePoe2 phase, int index, double now) =>
        BossBasicActionsPoe2.ForPhase(_monsters[i].VarietyId, phase, index) is { } action
            ? PlayBasicAction(i, action, now, Math.Max(BasicActionSeconds, phase.EnterEffect is null ? phase.EnterSeconds : 0))
            : [];

    // On a reset that left the first phase (from ResetBoss): back to stance 1.
    private IEnumerable<byte[]> BossResetBasicAction(int i, int phaseBefore, double now) =>
        phaseBefore > 0 && BossBasicActionsPoe2.ForReset(_monsters[i].VarietyId) is { } action ? PlayBasicAction(i, action, now, 0) : [];

    // A dormant monster woken (from WakeDormant): its Emerge when its type has one.
    private IEnumerable<byte[]> WakeBasicAction(int k, double now) =>
        BossBasicActionsPoe2.Declares(_monsters[k].VarietyId, "Emerge") ? PlayBasicAction(k, "Emerge", now, BasicActionSeconds) : [];
}
