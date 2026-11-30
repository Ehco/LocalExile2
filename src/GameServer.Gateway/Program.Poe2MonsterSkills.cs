using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// The regular monsters' skill sets (PORTING-POE2.md, wave 96; InstanceSessionPoe2.MonsterSkills.cs), only with
// Game_POE2_MONSTER_SKILLS=1: each monster data/poe2/monster-skills.json knows gets every skill of its variety in its Actor
// list (ids 0x102 + k, its melee's and projectile's ids moved with them) and its kit; a summoner's children are placed
// dormant at its cell, SummonCastsKept casts' worth, for its summon to wake.
partial class Program
{
    static readonly Lazy<Poe2MonsterSkills> Poe2MonsterSkillTable = new(() => Poe2MonsterSkills.Load());

    /// <summary>The most summoned children kept back in one area.</summary>
    const int Poe2SummonsPerArea = 60;

    static IReadOnlyList<Poe2Monster> Poe2SkilledMonsters(string remote, string area, IReadOnlyList<Poe2Monster> monsters)
    {
        if (!Poe2MonsterSkills.Enabled || monsters.Count == 0) return monsters;
        var table = Poe2MonsterSkillTable.Value;
        if (table.Count == 0)
        {
            Console.WriteLine($"[gateway] {remote} {area}: no {Poe2MonsterSkills.DefaultPath} (scripts/re/poe2/monster_skills.py): " +
                              "monsters keep their melee and one projectile");
            return monsters;
        }
        var result = new List<Poe2Monster>(monsters.Count);
        var children = new List<Poe2Monster>();
        int kits = 0, immobile = 0;
        foreach (var m in monsters)
        {
            bool boss = Poe2Bosses.Enabled && Poe2BossTable.Value.Find(m.VarietyId) is not null;
            if (boss || WithKit(m, table) is not { } made) { result.Add(m); continue; }
            result.Add(made);
            kits++;
            if (made.Kit!.Immobile) immobile++;
            foreach (var summon in made.Kit.Moves.Where(x => x.Kind == MonsterMoveKind.Summon && x.SummonVariety is not null))
                for (int n = 0; n < summon.SummonCount * Poe2MonsterSkills.SummonCastsKept && children.Count < Poe2SummonsPerArea; n++)
                {
                    var notes = new List<string>();
                    var child = Poe2Monsters.InArea([new(summon.SummonVariety!, null, null, m.Object.GridX, m.Object.GridY, 0)],
                        Poe2Varieties.Value, m.Level, Poe2MonsterLevels.Value, notes).FirstOrDefault();
                    if (child is null) { Console.WriteLine($"[gateway] {remote} {area}: {summon.SummonVariety} cannot be summoned ({string.Join("; ", notes)})"); break; }
                    children.Add((WithKit(child, table) ?? child) with { Dormant = true });
                }
        }
        Console.WriteLine($"[gateway] {remote} {area}: {kits} monsters fight with their skill sets ({immobile} immobile), " +
                          $"{children.Count} summoned children kept back");
        return [.. result, .. children];
    }

    // The monster with its kit's records and skill ids, or null when the table has no entry for it.
    static Poe2Monster? WithKit(Poe2Monster m, Poe2MonsterSkills table)
    {
        if (Poe2MonsterSkills.Build(table.Find(m.VarietyId), m) is not { Records.Count: > 0 } kit) return null;
        return m with
        {
            Object = m.Object with { Skills = kit.Records },
            Attack = m.Attack is { } a && kit.MeleeSkillId is uint melee ? a with { SkillId = melee } : m.Attack,
            Ranged = m.Ranged is { } r && kit.RangedSkillId is uint ranged ? r with { SkillId = ranged } : m.Ranged,
            Kit = kit,
        };
    }
}
