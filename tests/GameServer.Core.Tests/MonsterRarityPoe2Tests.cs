using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Magic and rare PoE2 monsters: their ObjectMagicProperties bytes, their mods and what the server makes of
/// them (PORTING-POE2.md, wave 49).</summary>
public class MonsterRarityPoe2Tests
{
    const string Zombie = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";

    static readonly string[] Components = [.. MonsterObjectPoe2.BaseComponents, "Transitionable", "StateMachine"];

    static MonsterObjectPoe2 Object(uint life = 30) => new(100, 200, life, Components, SharedStates: ["dead"]);

    // MonsterIncreasedSpeed1 "of Fleeting" (HASH16 55454 = 0xd89e) and MonsterDamageGainedAsFire1 "of the Inferno"
    // (3074 = 0x0c02) are suffixes; the prefix is made up.
    static readonly Poe2MonsterRarity.Mod Fleeting = new("MonsterIncreasedSpeed1", 0xd89e, "of Fleeting", false, 7,
        ["MonsterSpeed"], [("attack_and_cast_speed_+%", 30, 30), ("base_movement_velocity_+%", 30, 30)], [("default", 1)], false);
    static readonly Poe2MonsterRarity.Mod Inferno = new("MonsterDamageGainedAsFire1", 0x0c02, "of the Inferno", false, 1,
        ["MonsterGain"], [("non_skill_base_all_damage_%_to_gain_as_fire", 40, 40)], [("fire_affinity", 1), ("default", 1)], false);
    static readonly Poe2MonsterRarity.Mod Hardy = new("TestPrefix", 0x1234, "Hardy", true, 1,
        ["TestPrefix"], [("maximum_life_+%", 20, 20)], [("default", 1)], false);
    static readonly Poe2MonsterRarity.Mod Aura = new("MonsterResistanceAura1", 0x7642, "TBD", true, 1,
        ["Aura"], [("base_resist_all_elements_%", 35, 35)], [("default", 1)], NeedsMore: true);
    static readonly Poe2MonsterRarity.Mod Ghost = new("MonsterLastGasp1", 0xd32b, "TBD", true, 1,
        ["Ghost"], [("retaliation_godmode_ghost_duration_ms", 10000, 10000)], [("default", 1)], false);
    static readonly Poe2MonsterRarity.Mod NeverZombie = new("NotOnZombies", 0x4321, "Never", true, 1,
        ["Never"], [("damage_+%", 10, 10)], [("zombie", 0), ("default", 1)], false);

    static Poe2MonsterRarity.Table Table() => new(
        new Dictionary<MonsterRarity, IReadOnlyList<(string, int)>>
        {
            [MonsterRarity.Magic] = [("monster_slain_experience_+%", 250), ("monster_life_+%_final_from_rarity", 148),
                ("monster_dropped_item_quantity_+%", 400), ("monster_rarity_damage_+%_final", 0)],
            [MonsterRarity.Rare] = [("monster_slain_experience_+%", 400), ("monster_life_+%_final_from_rarity", 700),
                ("monster_dropped_item_quantity_+%", 1980), ("base_movement_velocity_+%", 10)],
            [MonsterRarity.Unique] = [("monster_slain_experience_+%", 750), ("monster_life_+%_final_from_rarity", 2800),
                ("monster_dropped_item_quantity_+%", 2400), ("monster_rarity_damage_+%_final", -35)],
        },
        [Fleeting, Inferno, Hardy, Aura, Ghost, NeverZombie],
        [new(0x11111111, "Grave", [("zombie", 1000), ("default", 0)])],
        [new(0x22222222, "gnaw", [("undead", 1000), ("default", 0)])],
        new Dictionary<string, IReadOnlyList<string>> { [Zombie] = ["undead", "zombie"] });

    static byte[] MagicProperties(MonsterObjectPoe2 o)
    {
        var w = new BlobWriter();
        o.WriteMagicProperties(w);
        return w.ToArray();
    }

    [Fact]
    public void A_normal_monster_is_identified_so_no_unidentified_line_shows_under_its_life_bar()
    {
        // flags 0x0008: rarity 0, bit 3 identified (0x1403e1960 draws ClientStrings 0x14c "Unidentified" while it is
        // clear); u8 +0x7a; the component's u8 flags.
        var blob = Object().Blob();
        Assert.Equal(new byte[] { 0x08, 0, 0, 0 }, MagicProperties(Object()));
        Assert.Equal("08000000", Convert.ToHexString(blob, 29, 4));
        Assert.Equal(Poe2Build.Is100 ? 205 : 191, blob.Length);
    }

    [Fact]
    public void A_magic_monster_is_identified_with_its_affix_in_the_explicit_list()
    {
        var o = Object() with { Rarity = MonsterRarity.Magic, Mods = [new(ModSection.Explicit, 0xd89e, [30, 30])] };
        // flags 0x0029: rarity 1, bit 3 identified, bit 5 the explicit list; u8 +0x7a; the list: 1 mod, HASH16, the
        // PoE2 mod's u8, a compact per stat; then the component's own flags byte.
        Assert.Equal(new byte[] { 0x29, 0x00, 0x00, 0x01, 0x9e, 0xd8, 0x00, 0x1e, 0x1e, 0x00 }, MagicProperties(o));
    }

    [Fact]
    public void A_rare_monster_sends_its_name_words_before_its_affixes()
    {
        var o = Object() with
        {
            Rarity = MonsterRarity.Rare, NameWords = [0x11111111, 0x22222222],
            Mods = [new(ModSection.Explicit, 0x1234, [20]), new(ModSection.Explicit, 0x0c02, [40])],
        };
        // flags 0x012a: rarity 2, identified, explicit list, bit 8 the Words keys (u8 n × u32).
        Assert.Equal(new byte[]
        {
            0x2a, 0x01, 0x00,
            0x02, 0x11, 0x11, 0x11, 0x11, 0x22, 0x22, 0x22, 0x22,
            0x02, 0x34, 0x12, 0x00, 0x14, 0x02, 0x0c, 0x00, 0x28,
            0x00,
        }, MagicProperties(o));
    }

    [Fact]
    public void The_magic_properties_sit_between_stats_and_buffs_and_nothing_else_moves()
    {
        var normal = Object().Blob();
        var magic = (Object() with { Rarity = MonsterRarity.Magic, Mods = [new(ModSection.Explicit, 0xd89e, [30, 30])] }).Blob();
        // object flags, base data count, Positioned (17), Stats: maximum_life 30 (count, key, value) + u32, u8, u8.
        int at = 2 + 17 + new BlobWriter().Stats([(Poe2CharacterStats.MaximumLife, 30)]).U32(0).U8(0).U8(0).ToArray().Length;
        Assert.Equal(normal.Length + 6, magic.Length);
        Assert.Equal(normal[..at], magic[..at]);
        Assert.Equal(new byte[] { 0x29, 0x00, 0x00, 0x01, 0x9e, 0xd8, 0x00, 0x1e, 0x1e, 0x00 }, magic[at..(at + 10)]);
        Assert.Equal(normal[(at + 4)..], magic[(at + 10)..]);
    }

    [Fact]
    public void A_magic_monster_rolls_one_or_two_affixes_one_prefix_and_one_suffix_at_most()
    {
        var table = Table();
        for (int seed = 0; seed < 200; seed++)
        {
            var r = Poe2MonsterRarity.Roll(table, Zombie, 10, MonsterRarity.Magic, new Random(seed));
            Assert.InRange(r.Mods.Count, 1, 2);
            Assert.True(r.Mods.Count(m => m.Hash == Hardy.Hash) <= 1);
            Assert.True(r.Mods.Count(m => m.Hash != Hardy.Hash) <= 1);
            Assert.Empty(r.NameWords);
            Assert.All(r.Mods, m => Assert.Equal(ModSection.Explicit, m.Section));
            // The aura, the ghost and the mod a zombie's tag forbids never roll.
            Assert.DoesNotContain(r.Mods, m => m.Hash == Aura.Hash || m.Hash == Ghost.Hash || m.Hash == NeverZombie.Hash);
        }
    }

    [Fact]
    public void A_rare_monster_rolls_two_to_four_affixes_a_family_once_and_gets_a_name()
    {
        var table = Table();
        for (int seed = 0; seed < 100; seed++)
        {
            var r = Poe2MonsterRarity.Roll(table, Zombie, 10, MonsterRarity.Rare, new Random(seed));
            // Three affixes can roll here (Hardy, Fleeting, Inferno), so a rare gets two or three of them.
            Assert.InRange(r.Mods.Count, 2, 3);
            Assert.Equal(r.Mods.Count, r.Mods.Select(m => m.Hash).Distinct().Count());
            Assert.Equal([0x11111111u, 0x22222222u], r.NameWords);
            Assert.Equal("Gravegnaw", r.Name);
            // Prefixes first.
            Assert.True(r.Mods[0].Hash == Hardy.Hash || !r.Mods.Any(m => m.Hash == Hardy.Hash));
        }
    }

    [Fact]
    public void An_affix_above_the_monsters_level_does_not_roll()
    {
        var r = Poe2MonsterRarity.Roll(Table(), Zombie, 2, MonsterRarity.Rare, new Random(1), count: 4);
        Assert.DoesNotContain(r.Mods, m => m.Hash == Fleeting.Hash);    // level 7
    }

    [Fact]
    public void A_magic_monster_has_more_life_faster_attacks_and_walk_more_damage_and_experience()
    {
        var variety = new Poe2Monsters.Variety(Zombie, 1, Components, MovementSpeed: 20, ExperienceMultiplier: 100);
        var attack = new Poe2Monsters.Attack(10, 20, 2000, 7, 1, 2, ContactMs: 600);
        var skills = new List<GrantedSkillPoe2> { new(ActorSkillsPoe2.FirstSkillId, 1, 2, Stats: Poe2StartingSkills.WeaponStats(10, 20, 2000, 7)) };
        var m = new Poe2Monster(Zombie, 1, 10, Object(100) with { Skills = skills }, variety, null, attack);
        var table = Table();
        var rolled = Poe2MonsterRarity.Create(table, MonsterRarity.Magic,
            [new(ModSection.Explicit, 0xd89e, [30, 30]), new(ModSection.Explicit, 0x0c02, [40])], []);
        var magic = Poe2MonsterRarity.With(m, rolled);

        Assert.Equal(248u, magic.Object.Life);                           // × (1 + 148 %)
        Assert.Equal(new Poe2Monsters.Attack(14, 28, 1538, 7, 1, 2, ContactMs: 462), magic.Attack);   // + 40 % as fire, 30 % faster
        Assert.Equal(26, magic.Variety!.MovementSpeed);                  // + 30 %
        Assert.Equal(350, magic.Variety.ExperienceMultiplier);           // + 250 %
        Assert.Equal([(Poe2CharacterStats.MovementVelocityPermyriad, 3000)], magic.Object.ExtraStats);
        Assert.Equal(Poe2StartingSkills.WeaponStats(14, 28, 1538, 7), magic.Object.Skills![0].Stats);
        Assert.Equal(MonsterRarity.Magic, magic.Object.Rarity);
        Assert.Same(rolled, magic.Rolled);
        Assert.Equal(400, Poe2Drops.ForMonster(10, MonsterRarity.Magic, rolled).ItemQuantity);   // the rarity's own +400 %
    }

    [Fact]
    public void A_rare_monster_has_eight_times_the_life_and_its_item_quantity()
    {
        var m = new Poe2Monster(Zombie, 1, 10, Object(100), new Poe2Monsters.Variety(Zombie, 1, Components, MovementSpeed: 20));
        var rolled = Poe2MonsterRarity.Create(Table(), MonsterRarity.Rare, [new(ModSection.Explicit, 0x1234, [20])], [1, 2]);
        var rare = Poe2MonsterRarity.With(m, rolled);
        Assert.Equal(960u, rare.Object.Life);                            // × 8 × 1.2
        Assert.Equal(22, rare.Variety!.MovementSpeed);                   // the rarity's own + 10 %
        Assert.Equal(1980, Poe2Drops.ForMonster(10, MonsterRarity.Rare, rolled).ItemQuantity);   // the rarity's own +1980 %
        Assert.Equal(0, Poe2Drops.ForMonster(10, MonsterRarity.Normal).ItemQuantity);
    }

    [Fact]
    public void A_rare_pack_has_one_rare_and_the_captures_monsters_stay_normal()
    {
        var variety = new Poe2Monsters.Variety(Zombie, 1, Components);
        var monsters = Enumerable.Range(0, 4).Select(i => new Poe2Monster(Zombie, 1, 10, Object() with { GridX = i }, variety)).ToList();
        int? Pack(Poe2Monster m) => m.Object.GridX switch { 0 => null, 1 or 2 => 0, _ => 1 };
        for (int seed = 0; seed < 20; seed++)
        {
            var result = Poe2MonsterRarity.Apply(Table(), monsters, Pack, [MonsterRarity.Rare, MonsterRarity.Magic], new Random(seed));
            Assert.Equal(MonsterRarity.Normal, result[0].Object.Rarity);
            Assert.Null(result[0].Rolled);
            // One of the rare pack's two members is rare (either), the other stays as it was.
            Assert.Single(result.Take(3), m => m.Object.Rarity == MonsterRarity.Rare);
            Assert.Contains(result.Skip(1).Take(2), m => ReferenceEquals(m, monsters[1]) || ReferenceEquals(m, monsters[2]));
            Assert.Equal(MonsterRarity.Magic, result[3].Object.Rarity);
        }
    }

    [Fact]
    public void An_area_with_four_packs_has_a_rare()
    {
        int magic = Poe2MonsterRarity.MagicPackChance, rare = Poe2MonsterRarity.RarePackChance;
        try
        {
            (Poe2MonsterRarity.MagicPackChance, Poe2MonsterRarity.RarePackChance) = (0, 0);
            Assert.Single(Poe2MonsterRarity.PackRarities(4, new Random(1)), r => r == MonsterRarity.Rare);
            Assert.All(Poe2MonsterRarity.PackRarities(3, new Random(1)), r => Assert.Equal(MonsterRarity.Normal, r));
        }
        finally { (Poe2MonsterRarity.MagicPackChance, Poe2MonsterRarity.RarePackChance) = (magic, rare); }
    }

    // The rules of four areas as data/poe2/monster-mods.json has them (scripts/re/poe2/monster_mods.py, WorldAreas).
    static Poe2MonsterRarity.AreaRules Rules(double magic, double rare, int magicChance, int rareChance, int[] magicMods,
        int[] rareMods, params string[] bosses) => new(magic, rare, magicChance, rareChance, magicMods, rareMods, bosses.ToHashSet());

    static readonly Poe2MonsterRarity.AreaRules Riverbank = Rules(0, 0, 0, 0, [], [], "Metadata/Monsters/SwollenMiller/SwollenMillerBoss");
    static readonly Poe2MonsterRarity.AreaRules Clearfell = Rules(2, 1, 0, 0, [], [0, 70, 30], "Metadata/Monsters/Hags/UrchinHagBoss");
    static readonly Poe2MonsterRarity.AreaRules Grelwood = Rules(1, 2, 400, 0, [], [0, 20, 80]);
    static readonly Poe2MonsterRarity.AreaRules VastiriOutskirts = Rules(3.5, 0, 600, 400, [94, 6], [0, 0, 66, 34]);
    static readonly Poe2MonsterRarity.AreaRules Bluff = Rules(5, 5, 600, 400, [100, 25, 8, 2], [0, 50, 25, 15, 5, 4, 1]);

    static (double Magic, double Rare, int MinMagic, int MinRare) Spread(Poe2MonsterRarity.AreaRules rules, int packs, int runs = 400)
    {
        int magic = 0, rare = 0, minMagic = int.MaxValue, minRare = int.MaxValue;
        var upgrade = Enumerable.Repeat(true, packs).ToList();
        for (int seed = 0; seed < runs; seed++)
        {
            var r = Poe2MonsterRarity.PackRarities(upgrade, rules, new Random(seed));
            int m = r.Count(x => x == MonsterRarity.Magic), k = r.Count(x => x == MonsterRarity.Rare);
            (magic, rare, minMagic, minRare) = (magic + m, rare + k, Math.Min(minMagic, m), Math.Min(minRare, k));
        }
        return ((double)magic / runs, (double)rare / runs, minMagic, minRare);
    }

    [Fact]
    public void Each_area_gets_its_own_magic_packs_and_rares()
    {
        // The Riverbank: none. Clearfell: exactly two magic packs and one rare, every time (no per-pack chance).
        Assert.Equal((0.0, 0.0, 0, 0), Spread(Riverbank, 20));
        Assert.Equal((2.0, 1.0, 2, 1), Spread(Clearfell, 20));
        // The Grelwood: two rares; 4 % of 40 packs magic, at least one: E[max(1, B(40, 4 %))] = 1.80.
        var grelwood = Spread(Grelwood, 40);
        Assert.Equal(2.0, grelwood.Rare);
        Assert.Equal(1, grelwood.MinMagic);
        Assert.InRange(grelwood.Magic, 1.65, 1.95);
        // The Vastiri Outskirts: 3 or 4 magic packs (3.5) at least, 6 % magic and 4 % rare of 40 packs.
        var vastiri = Spread(VastiriOutskirts, 40);
        Assert.Equal(3, vastiri.MinMagic);
        Assert.InRange(vastiri.Magic, 3.55, 3.95);       // E[max(3 or 4, B(40, 6 %))] = 3.72
        Assert.InRange(vastiri.Rare, 1.3, 1.9);          // 40 × 4 %
        // A map: five rares and five magic packs at least; with 40 packs the 4 % and 6 % rarely give more.
        var bluff = Spread(Bluff, 40);
        Assert.Equal((5, 5), (bluff.MinMagic, bluff.MinRare));
        Assert.InRange(bluff.Rare, 5.0, 5.1);            // E[max(5, B(40, 4 %))] = 5.01
        Assert.InRange(bluff.Magic, 5.0, 5.15);          // 5.04
    }

    [Fact]
    public void An_area_with_too_few_packs_gives_them_all_and_never_more()
    {
        var r = Poe2MonsterRarity.PackRarities([true, true], Bluff, new Random(1));
        Assert.All(r, x => Assert.Equal(MonsterRarity.Rare, x));
        Assert.Empty(Poe2MonsterRarity.PackRarities([], Bluff, new Random(1)));
    }

    [Fact]
    public void A_pack_that_cannot_be_upgraded_stays_normal()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var r = Poe2MonsterRarity.PackRarities([false, true, false, true, true, true], Rules(5, 5, 10000, 10000, [], []), new Random(seed));
            Assert.Equal(MonsterRarity.Normal, r[0]);
            Assert.Equal(MonsterRarity.Normal, r[2]);
            Assert.All(new[] { r[1], r[3], r[4], r[5] }, x => Assert.Equal(MonsterRarity.Rare, x));
        }
    }

    [Fact]
    public void A_fraction_is_the_chance_of_one_more()
    {
        int more = Enumerable.Range(0, 1000).Count(seed => Poe2MonsterRarity.Least(3.5, new Random(seed)) == 4);
        Assert.InRange(more, 450, 550);
        Assert.All(Enumerable.Range(0, 100), seed => Assert.InRange(Poe2MonsterRarity.Least(3.5, new Random(seed)), 3, 4));
        Assert.Equal(0, Poe2MonsterRarity.Least(0, new Random(1)));
        Assert.Equal(2, Poe2MonsterRarity.Least(2, new Random(1)));
    }

    [Fact]
    public void The_environment_percentages_replace_the_areas_chances()
    {
        var (magic, rare, magicSet, rareSet) = (Poe2MonsterRarity.MagicPackChance, Poe2MonsterRarity.RarePackChance,
            Poe2MonsterRarity.MagicChanceSet, Poe2MonsterRarity.RareChanceSet);
        try
        {
            (Poe2MonsterRarity.MagicPackChance, Poe2MonsterRarity.MagicChanceSet) = (100, true);
            (Poe2MonsterRarity.RarePackChance, Poe2MonsterRarity.RareChanceSet) = (0, true);
            var r = Poe2MonsterRarity.PackRarities(Enumerable.Repeat(true, 10).ToList(), Clearfell, new Random(2));
            // Every pack is magic by the 100 %; the area's least one rare is made of a normal pack, and none is left.
            Assert.All(r, x => Assert.Equal(MonsterRarity.Magic, x));
        }
        finally
        {
            (Poe2MonsterRarity.MagicPackChance, Poe2MonsterRarity.RarePackChance) = (magic, rare);
            (Poe2MonsterRarity.MagicChanceSet, Poe2MonsterRarity.RareChanceSet) = (magicSet, rareSet);
        }
    }

    [Fact]
    public void The_areas_weights_set_how_many_affixes()
    {
        // Clearfell's rares: two 70 %, three 30 %; the Vastiri Outskirts' magic: one 94 %, two 6 %.
        var rare = Enumerable.Range(0, 2000).Select(seed => Poe2MonsterRarity.AffixCount(MonsterRarity.Rare, new Random(seed), Clearfell)).ToList();
        Assert.All(rare, n => Assert.InRange(n, 2, 3));
        Assert.InRange(rare.Count(n => n == 2), 1300, 1500);
        var magic = Enumerable.Range(0, 2000).Select(seed => Poe2MonsterRarity.AffixCount(MonsterRarity.Magic, new Random(seed), VastiriOutskirts)).ToList();
        Assert.All(magic, n => Assert.InRange(n, 1, 2));
        Assert.InRange(magic.Count(n => n == 2), 80, 170);
        // A map's rares: two to seven.
        Assert.All(Enumerable.Range(0, 500), seed => Assert.InRange(Poe2MonsterRarity.AffixCount(MonsterRarity.Rare, new Random(seed), Bluff), 2, 7));
        // No weights (Clearfell's magic): 1-2 as before.
        Assert.All(Enumerable.Range(0, 200), seed => Assert.InRange(Poe2MonsterRarity.AffixCount(MonsterRarity.Magic, new Random(seed), Clearfell), 1, 2));
    }

    [Fact]
    public void With_the_areas_count_a_magic_monster_takes_two_suffixes()
    {
        // The test table's only prefix is Hardy; two suffixes (Fleeting, Inferno) can roll on a zombie at level 10.
        var twoMagic = Rules(0, 0, 0, 0, [0, 100], []);
        for (int seed = 0; seed < 50; seed++)
            Assert.Equal(2, Poe2MonsterRarity.Roll(Table(), Zombie, 10, MonsterRarity.Magic, new Random(seed), rules: twoMagic).Mods.Count);
    }

    [Fact]
    public void The_areas_boss_is_unique_and_a_magic_packs_members_share_their_roll()
    {
        const string boss = "Metadata/Monsters/Hags/UrchinHagBoss";
        var variety = new Poe2Monsters.Variety(Zombie, 1, Components);
        var monsters = new List<Poe2Monster>
        {
            new(boss, 1, 2, Object(20), new Poe2Monsters.Variety(boss, 1, Components, ExperienceMultiplier: 200)),
            new(Zombie, 1, 10, Object() with { GridX = 1 }, variety),
            new(Zombie, 1, 10, Object() with { GridX = 2 }, variety),
        };
        var result = Poe2MonsterRarity.Apply(Table(), monsters, m => m.Object.GridX == 0 ? null : 0, [MonsterRarity.Magic],
            new Random(4), Clearfell);
        Assert.Equal(MonsterRarity.Unique, result[0].Object.Rarity);
        Assert.Equal(580u, result[0].Object.Life);                       // × (1 + 2800 %)
        Assert.Equal(1700, result[0].Variety!.ExperienceMultiplier);     // + 750 %
        Assert.Empty(result[0].Object.Mods);
        Assert.Equal(MonsterRarity.Magic, result[1].Object.Rarity);
        Assert.Same(result[1].Rolled, result[2].Rolled);
        // Without the switch the boss stays normal.
        Poe2MonsterRarity.UniqueBosses = false;
        try { Assert.Same(monsters[0], Poe2MonsterRarity.Apply(Table(), monsters, _ => null, [], new Random(4), Clearfell)[0]); }
        finally { Poe2MonsterRarity.UniqueBosses = true; }
    }

    [Fact]
    public void The_table_reads_the_areas_rules()
    {
        string path = Path.Combine(Path.GetTempPath(), $"monster-mods-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"innate":{},"affixes":[],"words":{"prefix":[],"suffix":[]},"tags":{},
             "areas":{"G1_2":{"magicPacks":2.0,"rareMonsters":1.0,"magicChance":0,"rareChance":0,"magicMods":[],
               "rareMods":[0,70,30],"bosses":["Metadata/Monsters/Hags/UrchinHagBoss"]}}}
            """);
        try
        {
            var table = Poe2MonsterRarity.Load(path);
            var rules = table.RulesFor("G1_2")!;
            Assert.Equal((2.0, 1.0, 0, 0), (rules.MagicPacks, rules.RareMonsters, rules.MagicChance, rules.RareChance));
            Assert.Equal([0, 70, 30], rules.RareMods);
            Assert.Contains("Metadata/Monsters/Hags/UrchinHagBoss", rules.Bosses);
            Assert.Null(table.RulesFor("G1_4"));
            Poe2MonsterRarity.UseAreaRules = false;
            try { Assert.Null(table.RulesFor("G1_2")); }
            finally { Poe2MonsterRarity.UseAreaRules = true; }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Place_tells_each_members_pack()
    {
        var packs = new List<Poe2MonsterPacks.Pack> { new("p", 2, 3, [(Zombie, 1)]) };
        var packOf = new List<int>();
        var placed = Poe2MonsterPacks.Place(packs, (_, _) => true, 400, 400, 60000, [], new Random(5), packOf);
        Assert.Equal(placed.Count, packOf.Count);
        Assert.Equal(0, packOf[0]);
        Assert.True(packOf.Zip(packOf.Skip(1)).All(p => p.Second == p.First || p.Second == p.First + 1));
        Assert.True(packOf[^1] >= 3);
    }
}
