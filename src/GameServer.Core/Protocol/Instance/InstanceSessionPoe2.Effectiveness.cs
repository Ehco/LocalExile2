using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The effectiveness of a map's monsters (Agents/docs/poe2-monster-effectiveness.md): the waystone's "Monsters have #% more
/// Effectiveness" holds for every monster of the map, whatever its rarity. They take less damage, a hit's and damage over
/// time alike, and give more experience and more items; their own damage stays. Their life stays too, so nothing here is sent
/// to the client.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The i-th monster's effectiveness (percent): its map's, 0 outside a map run.</summary>
    public int MonsterEffectiveness(int i) => i >= 0 && i < _monsters.Count ? MapRun?.MonsterPotency ?? 0 : 0;

    // DamageMonster's: what is left of a hit after the monster's Toughness, as much as its effectiveness.
    private int MeetToughness(int i, int damage)
    {
        int toughness = MonsterEffectiveness(i);
        return toughness == 0 || damage <= 0 ? damage
            : Math.Max(1, (int)Math.Min(int.MaxValue, Math.Round(damage * Poe2MonsterEffectiveness.DamageTaken(toughness), MidpointRounding.AwayFromZero)));
    }

    // GainExperience's: a kill's experience with the monster's effectiveness.
    private uint WithEffectiveness(uint experience, int monster)
    {
        int effectiveness = MonsterEffectiveness(monster);
        return effectiveness == 0 ? experience
            : (uint)Math.Min(uint.MaxValue, Math.Round(experience * Poe2MonsterEffectiveness.Rewards(effectiveness), MidpointRounding.AwayFromZero));
    }
}
