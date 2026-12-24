using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A rare monster's Hinder aura on the player (BOSS-08; Agents/docs/poe2-hinder-aura.md). While a living bearer
/// (<see cref="Poe2MonsterModEffects.Hinders"/>) is within the aura's radius, the player is Hindered: the client is sent
/// the buff <c>hinder</c> (with <see cref="MonsterModVisuals"/>) and the player's movement speed with the slow in it, and
/// the walk estimate goes as much slower. Several bearers hinder no more than one. It is looked at every frame, so it
/// ends when the player leaves the radius, the last bearer in reach dies or the player does.
/// <para>The client's calculation of <c>movement_velocity_+permyriad</c> (build 27491293, 0x14263d700): the slows
/// (0x1427fc470) × the slow potency on the player (0x1427929c0), then × the increases (0x142641cd0), the result a whole
/// percent. It walks at the value the server sends and works out none itself, as for the sprint.</para>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The debuff a Hinder aura puts on the player (BuffDefinitions Id): its two values are
    /// <c>hinder_movement_speed_+%_final</c> and <c>is_hindered</c>.</summary>
    public const string HinderBuff = "hinder";

    /// <summary>What slows the player now: the percent taken off after the slow potency (−30; 0: nothing), and whether its
    /// speed cannot go below its base.</summary>
    private readonly record struct PlayerSlow(int Percent, bool KeepsBase);

    private PlayerSlow _playerSlow;
    private bool _hindered;

    /// <summary>Whether a monster's aura hinders the player now.</summary>
    public bool Hindered { get { lock (_lock) return _hindered; } }

    // Every frame: whether a bearer reaches the player and what its slow comes to with the player's stats now. A change goes
    // to the client (the buff, the speed) and to the walk estimate.
    private IEnumerable<byte[]> HinderTick(double now)
    {
        int bearer = HinderBearer(now);
        var stats = bearer < 0 ? null : CombatStatsLocked(now);
        bool hindered = stats is not null && S(stats, "immune_to_hinder") == 0 && S(stats, "you_cannot_be_hindered") == 0;
        var slow = hindered ? new PlayerSlow(SlowOnPlayer(Poe2MonsterModEffects.HinderMovementPercent, stats!),
            S(stats!, "movement_speed_cannot_be_reduced_below_base") != 0) : default;
        var sent = new List<byte[]>();
        if (hindered != _hindered)
        {
            _hindered = hindered;
            if (MonsterModVisuals)
                sent.AddRange(hindered
                    ? ApplyBuff(PlayerId, HinderBuff, double.PositiveInfinity, now,
                        values: [Poe2MonsterModEffects.HinderMovementPercent, 1], sourceId: MonsterId(bearer))
                    : RemoveBuff(PlayerId, HinderBuff));
        }
        if (slow == _playerSlow) return sent;
        _playerSlow = slow;
        _walkSpeed = WalkSpeedAt(PlayerMovement(OwnMovementPermyriad, sprint: false));
        Walk.SetSpeed(_sprinting ? SprintSpeed() : _walkSpeed, now);
        sent.AddRange(InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, SprintStats(_sprinting)));
        return sent;
    }

    // A living monster whose Hinder aura reaches the player, or −1.
    private int HinderBearer(double now)
    {
        if (_playerLife <= 0) return -1;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsters[i].Rolled is not { } rolled || !MonsterAliveInWorld(i)) continue;
            foreach (var mod in rolled.Affixes)
            {
                if (!Poe2MonsterModEffects.Hinders(mod) || Poe2MonsterModEffects.AuraOf(mod) is not { } aura) continue;
                var (at, player) = (MonsterPosition(i, now), Walk.Cell(now));
                double radius = AreaCells(aura.RadiusUnits), dx = at.X - player.X, dy = at.Y - player.Y;
                if (dx * dx + dy * dy <= radius * radius) return i;
            }
        }
        return -1;
    }

    // What a slow of this percent takes off the player's speed: × (100 + slow_potency_+%) / 100, cut to a whole percent
    // (0x1426411b8). Of the potency's parts (0x1427929c0) the unconditional ones and the sprint's.
    private int SlowOnPlayer(int percent, Dictionary<string, int> stats)
    {
        bool none = S(stats, "slows_have_no_potency_on_you") != 0
            || _sprinting && S(stats, "slows_have_no_potency_on_you_while_sprinting") != 0;
        int potency = none ? -100 : Math.Max(-100, S(stats, "base_slow_potency_+%"));
        return (100 + potency) * percent / 100;
    }

    // The player's final movement_velocity_+permyriad from its own increase, the sprint's and what slows it: the increases'
    // sum × the slow, rounded to a whole percent, the client's floats (0x142641cd0).
    private int PlayerMovement(int ownPermyriad, bool sprint)
    {
        int increased = ownPermyriad + (sprint ? SprintMovementPercent * 100 : 0);
        if (_playerSlow.Percent == 0) return increased;
        float percent = (100 + increased / 100) * ((100 + _playerSlow.Percent) / 100f) - 100;
        int whole = (int)(percent + (percent < 0 ? -0.5f : 0.5f)) * 100;
        return _playerSlow.KeepsBase ? Math.Max(whole, Math.Min(increased, 0)) : whole;
    }

    // The walk speed (cells a second) at a final movement_velocity_+permyriad: the session's own speed is the player's own
    // increase's.
    private double WalkSpeedAt(int permyriad) =>
        permyriad == OwnMovementPermyriad ? _ownWalkSpeed
            : _ownWalkSpeed * (10000 + permyriad) / Math.Max(1000, 10000 + OwnMovementPermyriad);

    // A whole stat list for the player (a level, the tree, the equipment) with the slow in its movement speed: the sheet
    // knows only the player's own.
    private IReadOnlyList<(uint Key, int Value)> WithSlow(IReadOnlyList<(uint Key, int Value)> stats)
    {
        if (_playerSlow.Percent == 0) return stats;
        uint key = Poe2CharacterStats.MovementVelocityPermyriad;
        int own = stats.Where(s => s.Key == key).Select(s => s.Value).FirstOrDefault();
        return [.. stats.Where(s => s.Key != key), (key, PlayerMovement(own, _sprinting))];
    }
}
