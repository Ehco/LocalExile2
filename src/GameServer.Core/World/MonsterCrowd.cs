namespace GameServer.Core.World;

/// <summary>
/// What is left of wave 85's server-side bodies (PORTING-POE2.md, "Monster positions"): the circle radii behind the
/// body-edge melee reach (<c>Game_POE2_MONSTER_BODY_REACH</c>, off) and the drift share. The circles, the routing round
/// them and the pushes out of them were not the client's and are gone: the client keeps its monsters apart with its own
/// whole-cell bodies, which the server now walks with (<see cref="Poe2Bodies"/>, PORTING-POE2.md "Monster bodies on the
/// client").
/// </summary>
public static class MonsterCrowd
{
    /// <summary>The largest body radius (cells) of the body-edge reach.</summary>
    public const double MaxRadius = 3;

    /// <summary>The player's body radius (cells) of the body-edge reach.</summary>
    public const double PlayerRadius = 1;

    /// <summary>The share of the walked distance by which the client's walk may differ from the estimate's (its speed
    /// roll, PoE1's ±5 %; the PoE2 speed source is not mapped): what <see cref="MonsterWalk.Drift"/> grows by.</summary>
    public const double SpeedTolerance = 0.05;

    /// <summary>A monster's radius (cells) for the body-edge reach, from its MonsterVarieties ObjectSize.</summary>
    public static double RadiusOf(int objectSize) => Math.Clamp((objectSize + 1) / 2.0, 0.5, MaxRadius);

    /// <summary>
    /// A melee swing's reach, centre to centre (cells): the two radii, the attack distance in world units
    /// (MonsterVarieties MaximumAttackDistance, the same stat the player's weapon range is, wave 26: Punch 8 units), and
    /// <paramref name="slack"/> for the estimates' error.
    /// </summary>
    public static double MeleeReach(double attackerRadius, double targetRadius, int attackDistance, double slack, double unitsPerCell) =>
        attackerRadius + targetRadius + Math.Max(0, attackDistance) / unitsPerCell + slack;
}
