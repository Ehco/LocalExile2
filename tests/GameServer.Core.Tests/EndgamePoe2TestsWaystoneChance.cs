using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A map's increased waystone chance on its monsters' drops: more waystones, and every other roll as without it.</summary>
public class EndgamePoe2TestsWaystoneChance
{
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom", 0x1001, 1, 1, 1, 2083,
        ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 0x1002, 1, 1, 1, 51072, ["Base", "Usable", "Stack"], 10000);
    static readonly Poe2Items.ItemType Waystone = new("Metadata/Items/Maps/MapKeyTier1", 801, "Waystone", 0x1003, 1, 1, 58, 801, ["Base", "Mods"]);
    static readonly Dictionary<string, Poe2Items.ItemType> Types = new[] { Wisdom, Gold, Waystone }.ToDictionary(t => t.Id);
    static readonly Poe2DropTables Tables = new(Types);

    // The waystones' share of the items here: only they and currency can drop.
    static readonly double Share = Poe2Drops.KindWeights[Poe2Drops.Kind.Waystone]
        / (double)(Poe2Drops.KindWeights[Poe2Drops.Kind.Waystone] + Poe2Drops.KindWeights[Poe2Drops.Kind.Currency]);

    // Ten percent times this quantity: `items` whole items, with no roll for one more.
    static Poe2DropContext Kill(int items, int chance, int level = 65) => new(level, ItemQuantity: items * 1000 - 100) { WaystoneChance = chance };

    static List<(uint Type, uint Stack)> Roll(Poe2DropContext context, Random random) =>
        [.. Poe2Drops.Roll(Tables, context, random).Select(i => (i.TypeHash, (uint)i.StackSize))];

    /// <summary>The first kind every time, and one value for each roll of a chance.</summary>
    sealed class Fixed(double value) : Random
    {
        public override double NextDouble() => value;
        public override int Next(int max) => 0;
        public override int Next(int min, int max) => min;
    }

    static int Waystones(IEnumerable<(uint Type, uint Stack)> drops) => drops.Count(d => d.Type == Waystone.Hash);

    [Fact]
    public void One_roll_decides_at_the_increased_share()
    {
        double threshold = Share * 2;                           // one item, +200 %
        Assert.Equal(0, Waystones(Roll(Kill(1, 0), new Fixed(0))));
        Assert.Equal(1, Waystones(Roll(Kill(1, 200), new Fixed(threshold - 1e-6))));
        Assert.Equal(0, Waystones(Roll(Kill(1, 200), new Fixed(threshold + 1e-6))));
        Assert.Equal(1, Waystones(Roll(Kill(3, 200), new Fixed(threshold * 3 - 1e-6))));
        Assert.Equal(0, Waystones(Roll(Kill(3, 200), new Fixed(threshold * 3 + 1e-6))));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(100)]
    [InlineData(400)]
    public void The_other_drops_stay_and_the_waystones_grow_by_the_increase(int chance)
    {
        int plain = 0, more = 0;
        for (int seed = 0; seed < 4000; seed++)
        {
            var (without, with) = (new Random(seed), new Random(seed));
            var before = Roll(Kill(5, 0), without);
            var after = Roll(Kill(5, chance), with);
            Assert.Equal(before, after.Take(before.Count));
            Assert.All(after.Skip(before.Count), d => Assert.Equal(Waystone.Hash, d.Type));
            // The roll comes after all the others of the kill.
            double expected = 5 * Share * chance / 100, next = without.NextDouble();
            Assert.Equal((int)expected + (next < expected - (int)expected ? 1 : 0), after.Count - before.Count);
            plain += Waystones(before);
            more += Waystones(after);
        }
        Assert.InRange(more / (double)plain, (1 + chance / 100.0) * 0.9, (1 + chance / 100.0) * 1.1);
    }

    [Theory]
    [InlineData(0, 5, 65)]
    [InlineData(-50, 5, 65)]
    [InlineData(400, 5, 57)]                                    // no waystone drops at this level
    [InlineData(400, 0, 65)]                                    // the kill gives no item
    public void Without_an_increase_or_a_waystone_to_give_nothing_is_rolled(int chance, int items, int level)
    {
        for (int seed = 0; seed < 100; seed++)
        {
            var (without, with) = (new Random(seed), new Random(seed));
            Assert.Equal(Roll(Kill(items, 0, level), without), Roll(Kill(items, chance, level), with));
            Assert.Equal(without.Next(), with.Next());
        }
    }

    [Fact]
    public void The_increase_ends_at_a_waystone_for_every_item_and_at_the_most_a_kill_gives()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            int before = Roll(Kill(10, 0), new Random(seed)).Count;
            int huge = Roll(Kill(10, 1_000_000), new Random(seed)).Count;
            Assert.InRange(huge - before, 9, 10);               // 10 × (1 − share) more
            Assert.Equal(huge, Roll(Kill(10, int.MaxValue), new Random(seed)).Count);
            Assert.Equal(Roll(Kill(Poe2Drops.MaxItems, 0), new Random(seed)), Roll(Kill(Poe2Drops.MaxItems, 400), new Random(seed)));
        }
    }

    [Fact]
    public void A_kill_in_the_map_takes_it_once_and_the_same_kill_in_the_campaign_does_not()
    {
        int waystones = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var campaign = Drops(seed, null);
            Assert.Equal(campaign, Drops(seed, Poe2Waystones.Run(1, [])));
            var map = Drops(seed, Poe2Waystones.Run(1, [("map_map_item_drop_chance_+%_final_from_map", 400)]));
            Assert.Equal(campaign, map.Take(campaign.Count));
            Assert.All(map.Skip(campaign.Count), d => Assert.Equal(Waystone.Hash, d.Type));
            waystones += map.Count - campaign.Count;
        }
        // A rare monster's 2.08 items, four more of the share each.
        Assert.InRange(waystones, 300 * 2.08 * Share * 4 * 0.75, 300 * 2.08 * Share * 4 * 1.25);
    }

    static List<(uint Type, uint Stack)> Drops(int seed, Poe2Waystones.MapRun? run)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
            monsters: [new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 65,
                new MonsterObjectPoe2(210, 200, 1, MonsterObjectPoe2.BaseComponents) { Rarity = MonsterRarity.Rare })],
            itemTypes: Types, random: new Random(seed)) { MapRun = run };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        session.DamageMonsterQuietly(0, 1000, 1).ToList();
        Assert.Equal(0, session.MonsterLife(0));
        return [.. session.GroundItems.OrderBy(g => g.Key).Select(g => (g.Value.Item.TypeHash, (uint)g.Value.Item.StackSize))];
    }
}
