namespace GameServer.Core.World;

/// <summary>
/// Monster Effectiveness, the "monster potency" of the stats (Agents/docs/poe2-monster-effectiveness.md). By the client's
/// KeywordPopups each 2 % of it are 2 % more Toughness, 1 % more experience and 1 % more items; it is no damage bonus. The
/// client's own stat functions (1.0) give the arithmetic, each result a whole percent rounded half away from zero:
/// <list type="bullet">
/// <item><c>virtual_combined_monster_potency_+%_including_final</c>: (100 + increased) × (100 + more) / 100 − 100;</item>
/// <item><c>virtual_monster_difficulty_tankiness_+%</c> (Toughness): the effectiveness multiplies it, so a monster without
/// Toughness of its own has as much as it has effectiveness;</item>
/// <item><c>damage_taken_+%_final</c>: × 100 / (100 + Toughness), or × (100 − Toughness) / 100 when it is not above 0;</item>
/// <item><c>virtual_monster_dropped_item_quantity_+%</c>: × (200 + effectiveness) / 200, after what is increased.</item>
/// </list>
/// The experience has no such function: its factor is the keyword's, taken to grow evenly as the quantity's does.
/// </summary>
public static class Poe2MonsterEffectiveness
{
    /// <summary>The effectiveness (percent) of what is increased and what is more, each summed.</summary>
    public static int Combine(int increased, int more) => Whole((100f + increased) * MathF.Max(0, (100f + more) / 100f));

    /// <summary>The factor on the damage a monster with this Toughness (percent) takes, a whole percent.</summary>
    public static double DamageTaken(int toughness) =>
        (100 + Whole(100f * (toughness > 0 ? 100f / (100f + toughness) : (100f - toughness) / 100f))) / 100.0;

    /// <summary>The factor on the experience and on the quantity of items of a monster with this effectiveness.</summary>
    public static float Rewards(int effectiveness) => MathF.Max(0, (200f + effectiveness) * 50f / 10000f);

    /// <summary>A monster's item quantity (percent, 0 = as it is) with this effectiveness on what is increased.</summary>
    public static int ItemQuantity(int increased, int effectiveness) =>
        effectiveness == 0 ? increased : Whole((100f + increased) * Rewards(effectiveness));

    // The stat a multiplier (in percent) stands for, in single precision and rounded as the client does.
    static int Whole(float multiplier) => (int)(multiplier - 100f + (multiplier < 100f ? -0.5f : 0.5f));
}
