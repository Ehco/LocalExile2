namespace GameServer.Core.World;

/// <summary>
/// What a waystone does to the map it opens (PORTING-POE2.md wave 105). Its tier (BaseItemTypes "MapKeyTierN", Maps.Tier,
/// <see cref="Poe2Items.ItemType.WaystoneTier"/>) sets the area level: MapTiers.datc64 gives tier 1 → level 65 up to tier
/// 16 → level 80 (Tier +0, Level +4). Its mods (Mods domain 6, "Map…" rows; spawn tags map_key_low / medium / high /
/// highest) carry, beside their own effect, the map's rewards as stats; the ones the server applies:
/// <list type="bullet">
/// <item>map_item_drop_quantity_+% (any suffix): increased item quantity of the map's drops;</item>
/// <item>map_item_drop_rarity_+% (also …_final_from_map): increased item rarity;</item>
/// <item>map_pack_size_+% (also …_final_from_map): more monsters (the server spreads that many more pack monsters);</item>
/// <item>map_number_of_magic_packs_+%, map_number_of_rare_packs_+% and map_number_of_magic_and_rare_packs_+%…: each
/// pack's chance to be magic or rare;</item>
/// <item>map_map_item_drop_chance_+% (…_final_from_map): that many more waystones among a kill's items (<see cref="Poe2Drops.Roll"/>);</item>
/// <item>map_monster_potency_+% is kept and shown, not applied.</item>
/// </list>
/// The monsters' effectiveness (map_monster_potency_+%) is the session's to apply, to every monster of the map: what it does
/// is in <see cref="Poe2MonsterEffectiveness"/>.
/// </summary>
public static class Poe2Waystones
{
    /// <summary>The area level of each tier (MapTiers); without the table, 64 + tier.</summary>
    public sealed record Tiers(IReadOnlyDictionary<int, int> Levels)
    {
        public static readonly Tiers Default = new(Enumerable.Range(1, 16).ToDictionary(t => t, t => 64 + t));

        public int LevelOf(int tier) => Levels.TryGetValue(tier, out int level) ? level : 64 + Math.Clamp(tier, 1, 16);
    }

    /// <summary>A map opened with a waystone: the tier, the area level and the rewards its mods add (percent).</summary>
    public sealed record MapRun(int Tier, int AreaLevel, int ItemQuantity = 0, int ItemRarity = 0, int PackSize = 0,
        int MagicPacks = 0, int RarePacks = 0, int WaystoneChance = 0, int MonsterPotency = 0)
    {
        /// <summary>The map's monsters' rarity rules with this run's magic and rare pack increases.</summary>
        public Poe2MonsterRarity.AreaRules? Adjust(Poe2MonsterRarity.AreaRules? rules) => rules is null || (MagicPacks == 0 && RarePacks == 0)
            ? rules
            : rules with
            {
                MagicChance = Scale(rules.MagicChance, MagicPacks), RareChance = Scale(rules.RareChance, RarePacks),
                MagicPacks = rules.MagicPacks * Math.Max(0, 100 + MagicPacks) / 100.0,
            };

        /// <summary>How many walkable cells the pack spread counts, so that it places <see cref="PackSize"/> percent more.</summary>
        public int PackCells(int walkableCells) => (int)Math.Min(int.MaxValue, (long)walkableCells * Math.Max(0, 100 + PackSize) / 100);

        static int Scale(int chance, int percent) => (int)Math.Clamp((long)chance * Math.Max(0, 100 + percent) / 100, 0, 10000);

        public string Describe() =>
            $"tier {Tier} (area level {AreaLevel}), item quantity +{ItemQuantity}%, item rarity +{ItemRarity}%, pack size +{PackSize}%, " +
            $"magic packs +{MagicPacks}%, rare packs +{RarePacks}%, waystone chance +{WaystoneChance}%, monster potency +{MonsterPotency}%";
    }

    /// <summary>The run a waystone of <paramref name="tier"/> with these stats (Stats Ids and rolled values, from its mods)
    /// opens.</summary>
    public static MapRun Run(int tier, IEnumerable<(string Stat, int Value)> stats, Tiers? tiers = null)
    {
        int quantity = 0, rarity = 0, pack = 0, magic = 0, rare = 0, chance = 0, potency = 0, morePotency = 0;
        foreach (var (stat, value) in stats)
        {
            if (stat.StartsWith("map_item_drop_quantity_+%", StringComparison.Ordinal)) quantity += value;
            else if (stat.StartsWith("map_item_drop_rarity_+%", StringComparison.Ordinal)) rarity += value;
            else if (stat.StartsWith("map_pack_size_+%", StringComparison.Ordinal)) pack += value;
            else if (stat.StartsWith("map_number_of_magic_and_rare_packs_+%", StringComparison.Ordinal)) { magic += value; rare += value; }
            else if (stat.StartsWith("map_number_of_magic_packs_+%", StringComparison.Ordinal)) magic += value;
            else if (stat.StartsWith("map_number_of_rare_packs_+%", StringComparison.Ordinal)) rare += value;
            else if (stat.StartsWith("map_map_item_drop_chance_+%", StringComparison.Ordinal)) chance += value;
            // The other map_monster_potency_+%… stats hold for some monsters or count something: none is on a waystone.
            else if (stat == "map_monster_potency_+%") potency += value;
            else if (stat == "map_monster_potency_+%_final_from_map") morePotency += value;
        }
        tier = Math.Clamp(tier, 1, 16);
        return new MapRun(tier, (tiers ?? Tiers.Default).LevelOf(tier), quantity, rarity, pack, magic, rare, chance,
            Poe2MonsterEffectiveness.Combine(potency, morePotency));
    }

    /// <summary>The stats of an item's mods as the mod table names them (each mod's stats in order, with its values).</summary>
    public static IEnumerable<(string Stat, int Value)> StatsOf(IEnumerable<GameServer.Core.Protocol.Instance.ItemMod> mods, Poe2ModTable? table)
    {
        if (table is null) yield break;
        foreach (var mod in mods)
        {
            if (table.ByHash(mod.Hash) is not { } row) continue;
            for (int i = 0; i < row.Stats.Count && i < mod.Values.Count; i++) yield return (row.Stats[i].Id, mod.Values[i]);
        }
    }
}
