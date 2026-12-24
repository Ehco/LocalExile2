using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A waystone's "Monsters have #% more Effectiveness" from the mod to what a monster of the map takes and gives
/// (Agents/docs/poe2-monster-effectiveness.md), each time beside the same monster in a map without it.</summary>
public class EndgamePoe2TestsEffectiveness
{
    const string More = "map_monster_potency_+%_final_from_map", Increased = "map_monster_potency_+%";

    static readonly IReadOnlyList<GrantedSkillPoe2> Skills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));

    // Made up, in the layout of the waystone mods: the danger, the waystone chance, the effectiveness.
    static readonly Poe2ModTable Mods = new([
        new("MapTestBleeding", 0x7001, "Test", Poe2ModTable.Prefix, 1, 1, ["a"],
            [new("map_monsters_chance_to_inflict_bleeding_%", 10, 15), new("map_map_item_drop_chance_+%_final_from_map", 10, 10), new(More, 13, 13)], [], Domain: 6),
        new("MapTestFire", 0x7002, "Test", Poe2ModTable.Prefix, 1, 2, ["b"],
            [new("map_monsters_%_all_damage_to_gain_as_fire", 5, 9), new("map_map_item_drop_chance_+%_final_from_map", 15, 15), new(More, 16, 16)], [], Domain: 6),
        new("MapTestPacks", 0x7003, "Test", Poe2ModTable.Suffix, 1, 3, ["c"], [new("map_pack_size_+%_final_from_map", 10, 10)], [], Domain: 6),
    ]);

    static readonly ItemMod Bleeding = new(ModSection.Explicit, 0x7001, [12, 10, 13]), Fire = new(ModSection.Explicit, 0x7002, [7, 15, 16]),
        Packs = new(ModSection.Explicit, 0x7003, [10]);

    static Poe2Waystones.MapRun Run(params ItemMod[] mods) => Poe2Waystones.Run(1, Poe2Waystones.StatsOf(mods, Mods));

    static Poe2Waystones.MapRun With(int more) => Poe2Waystones.Run(1, [(More, more)]);

    [Fact]
    public void A_waystones_mods_give_the_runs_effectiveness()
    {
        Assert.Equal(0, Run().MonsterPotency);
        Assert.Equal(0, Run(Packs).MonsterPotency);
        Assert.Equal(13, Run(Bleeding).MonsterPotency);
        Assert.Equal(29, Run(Bleeding, Fire, Packs).MonsterPotency);        // one stat: they add up
        Assert.Equal(25, Run(Bleeding, Fire, Packs).WaystoneChance);
    }

    [Fact]
    public void The_increased_effectiveness_and_the_more_multiply_and_a_conditional_one_is_not_every_monsters()
    {
        Assert.Equal(33, Poe2Waystones.Run(1, [(Increased, 10), (More, 16), (Increased, 5)]).MonsterPotency);     // 115 × 1.16 = 133.4
        Assert.Equal(13, Poe2Waystones.Run(1, [(More, 13), ("map_monster_potency_+%_if_possessed", 50),
            ("map_monster_potency_+%_per_explicit_map_mod_affecting_area", 5), ("map_rare_monster_potency_+%", 8)]).MonsterPotency);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 13, 13)]
    [InlineData(10, 0, 10)]
    [InlineData(10, 13, 24)]                                                // 124.3
    [InlineData(10, 15, 27)]                                                // 126.5
    [InlineData(-10, 5, -6)]                                                // 94.5: away from zero
    [InlineData(20, -100, -100)]
    [InlineData(20, -300, -100)]
    public void Increased_and_more_combine_to_a_whole_percent(int increased, int more, int combined) =>
        Assert.Equal(combined, Poe2MonsterEffectiveness.Combine(increased, more));

    [Theory]
    [InlineData(0, 100)]
    [InlineData(1, 99)]
    [InlineData(13, 88)]                                                    // 88.496
    [InlineData(16, 86)]                                                    // 86.207
    [InlineData(29, 78)]                                                    // 77.519
    [InlineData(100, 50)]                                                   // the keyword's own examples
    [InlineData(200, 33)]
    [InlineData(-100, 200)]
    [InlineData(-200, 300)]
    public void Toughness_divides_the_damage_taken(int toughness, int percent) =>
        Assert.Equal(percent / 100.0, Poe2MonsterEffectiveness.DamageTaken(toughness));

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1980, 0, 1980)]
    [InlineData(0, 13, 7)]                                                  // 106.5
    [InlineData(0, 16, 8)]
    [InlineData(400, 16, 440)]                                              // 500 × 1.08
    [InlineData(0, 200, 100)]
    [InlineData(100, -200, -100)]
    [InlineData(100, -400, -100)]
    public void Half_of_it_is_more_quantity_of_items(int increased, int effectiveness, int quantity) =>
        Assert.Equal(quantity, Poe2MonsterEffectiveness.ItemQuantity(increased, effectiveness));

    // ---- The worked example: one monster outside a map, in a map without the mod and in one with it -----------------------

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // A bolt of exactly `damage`, at (230, 200) after about 0.8 s.
    static Poe2Gems.Gem Bolt(int damage, params string[] flags) => SpellsPoe2Tests.SpellGem("SparkPlayer",
        ["Spell", "Projectile", "ProjectilesFromUser", "Lightning", "Duration"], 700,
        [new("SparkPlayer", ["base_is_projectile", .. flags], new() { ["base_skill_effect_duration"] = 2000 },
            new() { ["spell_minimum_base_lightning_damage"] = damage, ["spell_maximum_base_lightning_damage"] = damage },
            new() { ["base_number_of_projectiles"] = 1 })]);

    static InstanceSessionPoe2 InWorld(Poe2Waystones.MapRun? run, Poe2Gems.Gem? gem = null, MonsterRarity rarity = MonsterRarity.Normal,
        Dictionary<string, int>? support = null, int seed = 1, Dictionary<string, Poe2Items.ItemType>? types = null, List<byte[]>? sent = null)
    {
        gem ??= Bolt(1000);
        List<Poe2Gems.Gem> table = [gem];
        List<int> gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        if (support is not null)
        {
            table.Add(gem with { Row = 901, Hash = 901, Kind = Poe2Gems.SupportKind, GemType = 1,
                SupportData = new(901, "Support", "Support", 1, 1, ["Spell"], [], [], false, false, [new(1, 100, support)]) });
            gems.Add(Poe2Gems.EncodeSupport(901, 1, 0, 0));
        }
        var known = new Poe2Gems(table, []);
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [.. MonsterObjectPoe2.BaseComponents],
            AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, ObjectSize: 3, MaxAgroRange: 40);
        var monster = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(230, 200, 10_000, MonsterObjectPoe2.BaseComponents) { Rarity = rarity },
            variety, new Poe2Monsters.LevelStats(2, 10_000, 10, 1000, 1000, 0, 0), new Poe2Monsters.Attack(10, 10, 2000, 7, 21391, 26777));
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800, Mana: 4800,
            Skills: [.. Skills, .. InstanceGemsPoe2.Skills(known, gems, InstanceGemsPoe2.HandOf(Skills))]);
        var session = new InstanceSessionPoe2(player, monsters: [monster], random: new Random(seed), gems: gems, gemTable: known,
            levelStarts: [0, 1_000_000, 2_000_000], itemTypes: types) { MapRun = run };
        var entered = session.Handle(AreaGenerated, 0);
        sent?.AddRange(entered);
        return session;
    }

    static int Lost(InstanceSessionPoe2 session) => 10_000 - session.MonsterLife(0);

    static InstanceSessionPoe2 Shoot(InstanceSessionPoe2 session, double until = 0.9)
    {
        session.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF000000001E00000000"), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= until; t += 0.033) session.Tick(t);
        return session;
    }

    [Theory]
    [InlineData(MonsterRarity.Normal)]
    [InlineData(MonsterRarity.Magic)]
    [InlineData(MonsterRarity.Rare)]
    [InlineData(MonsterRarity.Unique)]
    public void Every_monster_of_the_map_takes_less_of_a_hit(MonsterRarity rarity)
    {
        Assert.Equal(1000, Lost(Shoot(InWorld(null, rarity: rarity))));
        Assert.Equal(1000, Lost(Shoot(InWorld(Run(Packs), rarity: rarity))));
        Assert.Equal(880, Lost(Shoot(InWorld(Run(Bleeding), rarity: rarity))));
        Assert.Equal(780, Lost(Shoot(InWorld(Run(Bleeding, Fire), rarity: rarity))));
        Assert.Equal(2000, Lost(Shoot(InWorld(With(-100), rarity: rarity))));
    }

    [Fact]
    public void It_takes_less_damage_over_time()
    {
        int Burnt(Poe2Waystones.MapRun? run)
        {
            var session = InWorld(run);
            session.DamageOverTime(0, 400, 1, 0);
            for (double t = 0.25; t <= 1.01; t += 0.25) session.Tick(t);
            return Lost(session);
        }
        Assert.Equal(400, Burnt(null));
        Assert.Equal(400, Burnt(Run(Packs)));
        Assert.Equal(352, Burnt(Run(Bleeding)));
    }

    [Fact]
    public void A_small_hit_still_lands_and_none_is_still_none()
    {
        var session = InWorld(With(900));                                   // a tenth
        session.DamageMonsterQuietly(0, 1, 0).ToList();
        Assert.Equal(1, Lost(session));
        session.DamageMonsterQuietly(0, 0, 0).ToList();
        Assert.Equal(1, Lost(session));
    }

    [Fact]
    public void A_cull_still_takes_all_the_life_that_is_left()
    {
        // 10400 at 88 % leave 848 of 10000, under a tenth.
        Assert.Equal(9152, Lost(Shoot(InWorld(Run(Bleeding), Bolt(10_400)))));
        Assert.Equal(10_000, Lost(Shoot(InWorld(Run(Bleeding), Bolt(10_400, "spells_have_culling_strike")))));
        Assert.Equal(10_000, Lost(Shoot(InWorld(Run(Bleeding), Bolt(10_400), support: new() { ["culling_strike"] = 1 }))));
    }

    [Fact]
    public void Its_kill_gives_half_as_much_more_experience()
    {
        uint Gained(Poe2Waystones.MapRun? run)
        {
            var session = InWorld(run);
            session.DamageMonsterQuietly(0, 1_000_000, 1).ToList();
            Assert.Equal(0, session.MonsterLife(0));
            return session.Experience;
        }
        uint plain = Gained(null);
        Assert.InRange(plain, 100u, 900_000u);
        Assert.Equal(plain, Gained(Run(Packs)));
        Assert.Equal((uint)Math.Round(plain * 1.065), Gained(Run(Bleeding)));
        Assert.Equal((uint)Math.Round(plain * 1.145), Gained(Run(Bleeding, Fire)));
        Assert.Equal(plain * 2, Gained(With(200)));
        Assert.Equal(plain / 2, Gained(With(-200)));                        // none at all: −100 %
    }

    static readonly Dictionary<string, Poe2Items.ItemType> Types = new[]
    {
        new Poe2Items.ItemType("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom", 0x1001, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40),
        new Poe2Items.ItemType(Poe2Items.GoldCoin, 1943, "Gold", 0x1002, 1, 1, 1, 51072, ["Base", "Usable", "Stack"], 10000),
    }.ToDictionary(t => t.Id);

    [Fact]
    public void Its_kill_rolls_items_and_gold_at_the_higher_quantity()
    {
        List<(uint, uint)> Dropped(Poe2DropContext context, int seed) =>
            [.. Poe2Drops.Roll(new Poe2DropTables(Types), context, new Random(seed)).Select(i => (i.TypeHash, (uint)i.StackSize))];
        for (int seed = 0; seed < 200; seed++)
        {
            Assert.Equal(Dropped(new(65, ItemQuantity: 440), seed), Dropped(new(65, ItemQuantity: 400) { Effectiveness = 16 }, seed));
            Assert.Equal(Dropped(new(65, ItemQuantity: 900), seed), Dropped(new(65, ItemQuantity: 400) { Effectiveness = 200 }, seed));
        }
    }

    [Fact]
    public void A_kill_in_the_map_drops_more_and_one_without_the_mod_the_same()
    {
        (int Items, string Drops) Killed(Poe2Waystones.MapRun? run, int seed)
        {
            var session = InWorld(run, rarity: MonsterRarity.Rare, seed: seed, types: Types);
            session.DamageMonsterQuietly(0, 1_000_000, 1).ToList();
            var items = session.GroundItems.OrderBy(g => g.Key).Select(g => (g.Value.Item.TypeHash, (uint)g.Value.Item.StackSize)).ToList();
            return (items.Count, string.Join(' ', items));
        }
        int plain = 0, more = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var campaign = Killed(null, seed);
            Assert.Equal(campaign, Killed(Run(Packs), seed));
            plain += campaign.Items;
            more += Killed(With(200), seed).Items;
        }
        Assert.InRange(more / (double)plain, 1.85, 2.15);                   // 200 % effectiveness, 100 % more
    }

    [Fact]
    public void Its_own_hits_its_life_and_what_the_client_is_sent_stay_as_they_are()
    {
        (List<string> Entered, int Taken, int Life) Fight(Poe2Waystones.MapRun? run)
        {
            var sent = new List<byte[]>();
            var session = InWorld(run, sent: sent);
            session.DamageMonsterQuietly(0, 1, 0).ToList();                 // it turns on the player
            for (double t = 0; t <= 20; t += 0.05) session.Tick(t);
            return ([.. sent.Select(Convert.ToHexString)], 5800 - session.PlayerLife, session.MonsterLife(0));
        }
        var plain = Fight(Run(Packs));
        Assert.True(plain.Taken > 0);
        Assert.Equal(plain.Taken, Fight(With(200)).Taken);
        Assert.Equal(plain.Entered, Fight(With(200)).Entered);
        Assert.Equal(plain.Life, Fight(With(200)).Life);
    }

    [Fact]
    public void The_effectiveness_is_the_maps_and_no_monsters_outside_it()
    {
        Assert.Equal(13, InWorld(Run(Bleeding)).MonsterEffectiveness(0));
        Assert.Equal(0, InWorld(Run(Bleeding)).MonsterEffectiveness(1));
        Assert.Equal(0, InWorld(Run(Bleeding)).MonsterEffectiveness(-1));
        Assert.Equal(0, InWorld(null).MonsterEffectiveness(0));
    }
}
