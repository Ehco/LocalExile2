namespace GameServer.Core.World;

/// <summary>Damage types used by PoE2 skills, equipment and player effects.</summary>
public enum DamageType { Physical, Lightning, Cold, Fire, Chaos }

public static class DamageModel
{
    /// <summary>Resolves a hit against a roll from 0 to 99 with the five percent minimum chance.</summary>
    public static bool Hits(int chance, int roll) => roll < Math.Clamp(chance, 5, 100);
}
