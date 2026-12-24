using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A monster's timed curse on the player (<see cref="MonsterCurse"/>; a kit's move, <c>Game_POE2_MONSTER_SKILLS=1</c>). As
/// the player's own curses do (InstanceSessionPoe2.Curses.cs), it lands its delay after the cast's contact on whoever is
/// then within its radius of the cell the cast was aimed at, the player's when the cast began: one who has walked out is
/// missed. A monster killed, stunned or frozen before the contact casts nothing; after it the curse lands whatever
/// becomes of its caster (ours). The buff on the player (0x1eb with the resistance as its value) is the curse's
/// record: a repeat replaces it, so its time starts again and nothing adds up, and its end, a resurrection or another area
/// (a new session) gives the resistances back. The lowered resistance counts where the server uses the player's
/// resistances: every typed hit and damage over time with <see cref="CombatRules"/> (before the cap, as a curse does), and
/// without them the typed hits of <see cref="PlayerAilments"/>. The player's own curse modifiers are not read.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    // The curse last laid on the player; it holds while its buff does.
    private MonsterCurse? _playerCurse;

    /// <summary>The monster curse on the player at <paramref name="now"/>, or null.</summary>
    public MonsterCurse? PlayerCurse(double now) { lock (_lock) return PlayerCurseLocked(now); }

    private MonsterCurse? PlayerCurseLocked(double now) => _playerCurse is { } c && HasBuff(PlayerId, c.Buff, now) ? c : null;

    // What a monster's curse adds to the player's resistance to a type (percent, negative).
    private int CurseResistance(Poe2DamageType type, double now) =>
        type is Poe2DamageType.Fire or Poe2DamageType.Cold or Poe2DamageType.Lightning ? PlayerCurseLocked(now)?.ElementalResistance ?? 0 : 0;

    // The i-th monster casts a curse at a cell, its cast reaching its contact at `contact`.
    private void KitCurse(int i, MonsterCurse curse, (int X, int Y) centre, double contact)
    {
        var s = _monsterStates[i];
        s.Curse = curse;
        ScheduleAction(contact, t =>
        {
            bool cast = s.Curse is not null && MonsterAlive(i);
            s.Curse = null;
            if (cast) Schedule(t + curse.DelaySeconds, land => CursePlayer(i, curse, centre, land));
        });
    }

    private IEnumerable<byte[]> CursePlayer(int i, MonsterCurse curse, (int X, int Y) centre, double now)
    {
        if (_playerLife <= 0 || Distance(Walk.Cell(now), centre) > curse.RadiusCells + AreaSlack) return [];
        _playerCurse = curse;
        return ApplyBuff(PlayerId, curse.Buff, curse.Seconds, now, values: [curse.ElementalResistance], sourceId: MonsterId(i));
    }

    // A resurrection: the curse is gone (its row is not CancelOnDeath, so the client is told).
    private IEnumerable<byte[]> LiftPlayerCurse()
    {
        if (_playerCurse is not { } curse) return [];
        _playerCurse = null;
        return RemoveBuff(PlayerId, curse.Buff);
    }
}
