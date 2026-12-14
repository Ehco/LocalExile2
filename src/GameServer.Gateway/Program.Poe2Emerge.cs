using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// PoE2 monsters that wait hidden and emerge near the player, and the aggro step of the others' Transitionable
// (PORTING-POE2.md, wave 80; InstanceSessionPoe2.Emerge.cs). Game_POE2_EMERGE=0 leaves them as before.
partial class Program
{
    static readonly Lazy<Poe2MonsterEmerge> Poe2Emerges = new(() => Poe2MonsterEmerge.Load());

    static IReadOnlyList<Poe2Monster> Poe2EmergeMonsters(string remote, string area, IReadOnlyList<Poe2Monster> monsters)
    {
        if (!Poe2MonsterEmerge.Enabled || monsters.Count == 0) return monsters;
        var table = Poe2Emerges.Value;
        if (table.Count == 0)
        {
            Console.WriteLine($"[gateway] {remote} {area}: no {Poe2MonsterEmerge.DefaultPath} (scripts/re/poe2/monster_emerge.py): " +
                              "emerge monsters wait unseen until they attack");
            return monsters;
        }
        var result = table.Apply(monsters);
        int emerge = result.Count(m => m.Emerge is { Emerges: true }), aggro = result.Count(m => m.Emerge is { Via: Poe2MonsterEmerge.ViaAggro });
        if (emerge + aggro > 0)
            Console.WriteLine($"[gateway] {remote} {area}: {emerge} monsters wait to emerge within {Poe2MonsterEmerge.RiseCells} cells " +
                              $"({string.Join(", ", result.Where(m => m.Emerge is { Emerges: true }).GroupBy(m => m.VarietyId.Split('/')[^1]).Select(g => $"{g.Count()} {g.Key}"))}), " +
                              $"{aggro} step their Transitionable on aggro");
        return result;
    }
}
