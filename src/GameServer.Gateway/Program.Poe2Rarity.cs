using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// Magic, rare and unique PoE2 monsters (PORTING-POE2.md, waves 49 and 58): each spread pack is rolled normal, magic or
// rare by the area's WorldAreas rules (Poe2MonsterRarity.AreaRules; the wave 49 percentages where the area has none)
// and its members get their mods; the area's bosses are unique. The capture's other monsters stay normal.
partial class Program
{
    static readonly Lazy<Poe2MonsterRarity.Table> Poe2MonsterMods = new(() => Poe2MonsterRarity.Load());

    /// <param name="rows">Each pack's MonsterPacks row (by pack index), or null: every pack can be magic or rare.</param>
    static IReadOnlyList<Poe2Monster> Poe2RarityMonsters(string remote, string area, IReadOnlyList<Poe2Monster> monsters,
        IReadOnlyDictionary<(int X, int Y), int> packCells, int packs, Random random,
        IReadOnlyList<Poe2MonsterPacks.Pack>? rows = null, Func<Poe2MonsterRarity.AreaRules?, Poe2MonsterRarity.AreaRules?>? adjust = null)
    {
        var table = Poe2MonsterMods.Value;
        if (table.Affixes.Count == 0)
        {
            if (packs > 0)
                Console.WriteLine($"[gateway] {remote} {area}: no {Poe2MonsterRarity.DefaultPath} (scripts/re/poe2/monster_mods.py): every monster normal");
            return monsters;
        }
        // A waystone's magic and rare pack increases (wave 105) change the area's rules.
        var rules = adjust is null ? table.RulesFor(area) : adjust(table.RulesFor(area));
        if (packs == 0 && rules is not { Bosses.Count: > 0 }) return monsters;
        MonsterRarity[] rarities;
        if (rules is null)
            rarities = Poe2MonsterRarity.PackRarities(packs, random);
        else
        {
            // A pack none of whose members found a spot cannot take the area's magic or rare.
            var placed = packCells.Values.ToHashSet();
            var upgrade = Enumerable.Range(0, packs)
                .Select(p => placed.Contains(p) && (rows is null || p >= rows.Count || rows[p].Upgrade)).ToList();
            rarities = Poe2MonsterRarity.PackRarities(upgrade, rules, random);
            Console.WriteLine($"[gateway] {remote} {area}: rarity rules: at least {rules.MagicPacks} magic packs and " +
                              $"{rules.RareMonsters} rares, per pack {rules.MagicChance / 100.0}% magic, {rules.RareChance / 100.0}% rare; " +
                              $"{rarities.Count(r => r == MonsterRarity.Magic)} magic, {rarities.Count(r => r == MonsterRarity.Rare)} rare of {packs} packs");
        }
        var result = Poe2MonsterRarity.Apply(table, monsters,
            m => packCells.TryGetValue((m.Object.GridX, m.Object.GridY), out int p) ? p : null, rarities, random, rules);
        foreach (var m in result.Where(m => m.Rolled is not null))
            Console.WriteLine($"[gateway] {remote} {area}: {m.VarietyId.Split('/')[^1]} ({m.Object.GridX}, {m.Object.GridY}) " +
                              $"{Poe2MonsterRarity.Describe(table, m.Rolled!)} life {m.Object.Life}");
        return result;
    }
}
