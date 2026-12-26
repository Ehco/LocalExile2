using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>What the support gems do on the server (PORTING-POE2.md, wave 46 follow-up; static, not tried live): the type
/// expressions that decide which skill a support can support, the supports' stats as <see cref="SkillModifiers"/>, the
/// supported skill record's stats (the client's tooltip), the socket refusing an incompatible support, the support's
/// level from its item, the uncut support gem's level, culling and leech on the hit. The values are supports.json's
/// (scripts/re/poe2/supports.py) on build 26744644.</summary>
public class SupportsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    const uint SlamId = InstanceGemsPoe2.FirstGemSkillId, MainInventory = 1, SkillSlots = 63;

    static Poe2Supports.Support Support(int row, string name, int cost, string[] allowed, string[] excluded, Dictionary<string, int> stats,
        string[]? added = null, int crafting = 1) =>
        new(row, name, name.Replace(" ", "") + "Player", crafting, 1, allowed, added ?? [], excluded, false, false, [new(1, cost, stats)]);

    static readonly Poe2Supports Data = new(
    [
        Support(4022, "Brutality I", 120, ["Damage", "Attack", "DamageOverTime", "CrossbowAmmoSkill"], [],
            new() { ["support_brutality_physical_damage_+%_final"] = 25, ["deal_no_elemental_damage"] = 1, ["base_deal_no_chaos_damage"] = 1 }),
        Support(4127, "Rapid Attacks I", 100, ["Attack", "CrossbowAmmoSkill"], ["Herald", "NoAttackOrCastTime"], new() { ["attack_speed_+%"] = 15 }),
        Support(4076, "Multishot I", 100, ["Projectile", "ProjectileNumber"], ["ProjectilesNumberModifiersNotApplied"],
            new() { ["number_of_additional_projectiles"] = 2, ["support_multiple_damage_+%_final"] = -35, ["terrain_arrow_attachment_chance_reduction_+%"] = 200,
                ["support_scattershot_skill_speed_+%_final"] = -20 }),
        Support(4036, "Fire Attunement", 100, ["Attack", "CrossbowAmmoSkill", "Damage"], [],
            new() { ["non_skill_base_all_damage_%_to_gain_as_fire"] = 25, ["support_cold_and_lightning_damage_+%_final"] = -50 }),
        Support(4218, "Controlled Destruction", 100, ["Damage", "Spell", "AND"], [],
            new() { ["support_controlled_destruction_spell_damage_+%_final"] = 25, ["global_cannot_crit"] = 1 }),
        Support(4208, "Rapid Casting I", 100, ["Spell"], ["Instant", "FixedCastTime", "NoAttackOrCastTime"], new() { ["base_cast_speed_+%"] = 15 }),
        Support(4174, "Unleash", 150, ["Unleashable", "Spell", "AND"],
            ["UsedByProxy", "Triggered", "Persistent", "Instant", "Channel", "Cooldown", "ComboStacking", "HasSeals", "SupportedByUnleash", "NOT", "AND"],
            new() { ["support_spell_rapid_fire_repeat_use_damage_+%_final"] = -50 }, ["HasSeals", "SupportedByUnleash"]),
        Support(3997, "Execute I", 110, ["Damage", "Attack", "CrossbowAmmoSkill"], [],
            new() { ["support_executioner_damage_vs_enemies_on_low_life_+%_final"] = 40 }),
        Support(4155, "Culling Strike I", 100, ["Attack", "CrossbowAmmoSkill"], [], new() { ["support_culling_strike_vs_rare_or_unique_enemy"] = 1 }, crafting: 2),
        Support(4019, "Life Leech I", 100, ["Attack", "CrossbowAmmoSkill"], [], new() { ["base_life_leech_from_physical_attack_damage_permyriad"] = 1200 }, crafting: 2),
        Support(4196, "Mana Leech", 100, ["Attack", "CrossbowAmmoSkill"], [], new() { ["base_mana_leech_from_physical_attack_damage_permyriad"] = 800 }, crafting: 2),
        Support(4073, "Pierce I", 100, ["Projectile"], ["ProjectileNoCollision"],
            new() { ["base_chance_to_pierce_%"] = 100, ["support_pierce_projectile_damage_+%_final_if_pierced_enemy"] = -20 }),
        Support(4104, "Chain I", 100, ["Chains", "Projectile"], ["CannotChain", "ProjectileNoCollision"],
            new() { ["number_of_chains"] = 1, ["support_chain_hit_damage_+%_final"] = -30 }),
        Support(4169, "Magnified Area I", 130, ["Area", "MinionsCanExplode"], [], new() { ["base_skill_area_of_effect_+%"] = 35, ["support_increased_area_damage_+%_final"] = 0 }),
        Support(3974, "Ignite I", 120, ["Damage", "Attack", "CrossbowAmmoSkill"], [], new() { ["support_ignition_chance_to_ignite_+%_final"] = 100 }),
        Support(4037, "Efficiency I", 100, [], ["Persistent"], new() { ["support_inspiration_cost_+%_final"] = -30 }),
    ],
    [
        new(589, "RollingSlamPlayer", ["Attack", "Melee", "Slam", "Area", "Totemable"], [], false),
        new(498, "SparkPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Damage", "Duration", "Trappable", "Totemable", "Mineable",
            "Multicastable", "Triggerable", "Lightning", "Unleashable", "Invokable", "UsableWhileMoving"], [], false),
    ]);

    // Rolling Slam (gems.json level 1: 14 mana, slams at 75 % and 150 %, radii 14 and 18) and Spark (row 498).
    static readonly Poe2Gems.Gem RollingSlam = new("Metadata/Items/Gems/SkillGemRollingSlam", 589, "Rolling Slam", 984173153, 204, 204, 1,
        Poe2Gems.SkillKind, 1, 100, 0, 0, new Poe2Gems.Effect(175, "RollingSlamPlayer", 840600159, "rolling_slam", "Rolling Slam"),
        [new Poe2Gems.Level(1, 6113, [7797, 7837, 7877], new Poe2Gems.Combat(1000, 20, [new(-2500, 14), new(5000, 18)], 14))]);
    static readonly Poe2Gems.Gem Spark = new("Metadata/Items/Gems/SkillGemSpark", 498, "Spark", 2416772920, 35, 36, 3,
        Poe2Gems.SkillKind, 1, 0, 0, 100, new Poe2Gems.Effect(200, "SparkPlayer", 1, "spark", "Spark"),
        [new Poe2Gems.Level(1, 7000, [9000], new Poe2Gems.Combat(0, 0, [new(0, 0)], 6))]);
    static readonly Poe2Gems.Uncut UncutSupport = new("Metadata/Items/Gems/SupportGemUncut1", 4922, "Uncut Support Gem (Level 1)", 1820712777, 1, Poe2Gems.SupportKind);

    static Poe2Gems.Gem GemOf(Poe2Supports.Support s) => new("Metadata/Items/Gems/SupportGem" + s.Row, s.Row, s.Name, (uint)(0x50000000 + s.Row),
        s.Row - 3900, s.Row - 3800, 1, Poe2Gems.SupportKind, 1, 100, 0, 0, new Poe2Gems.Effect(s.Row - 3500, s.Effect, (uint)s.Row, null, null),
        [new Poe2Gems.Level(1, (uint)(19000 + s.Row), [(uint)(25000 + s.Row)], new Poe2Gems.Combat(0, 0, [new(0, 0)]))], GemType: 1);

    static readonly Poe2Gems Table = Poe2Gems.WithSupports(new([RollingSlam, Spark, .. Data.Supports.Select(GemOf)], [UncutSupport]), Data);

    static Poe2Gems.Gem G(int row) => Table.FindRow(row)!;
    static SkillModifiers Mods(int skill, params int[] supports) => SupportsPoe2.Modifiers(G(skill), [.. supports.Select(r => (G(r), 1))]);

    [Fact]
    public void Coverage_counts_each_pair_once_and_only_lists_unmapped_stats_on_accepted_pairs()
    {
        var attack = Support(4800, "Attack", 100, ["Attack"], [], new() { ["unknown_z"] = 1, ["unknown_a"] = 2 });
        var both = Support(4801, "Both", 100, [], [], new() { ["unknown_a"] = 1 });
        var neither = Support(4802, "Neither", 100, ["Bow"], [], new() { ["refused_only"] = 1 });
        var report = SupportCoveragePoe2.Inventory([G(498), GemOf(neither) with { SupportData = neither },
            GemOf(both) with { SupportData = both }, G(589), G(4127), GemOf(attack) with { SupportData = attack }]);

        Assert.Equal(2, report.Skills);
        Assert.Equal(8, report.Pairs);
        Assert.Equal(4, report.Accepted);
        Assert.Equal(4, report.Refused);
        Assert.Equal(3, report.PairsWithUnmappedStats);
        Assert.Equal(2, report.DistinctUnmappedStats);
        Assert.Equal([4127, 4800, 4801, 4802], report.Supports.Select(s => s.Row));
        Assert.Empty(report.Supports[0].UnmappedStats);
        Assert.Equal(["unknown_a", "unknown_z"], report.Supports[1].UnmappedStats);
        Assert.Equal(2, report.Supports[2].PairsWithUnmappedStats);
        Assert.Empty(report.Supports[3].UnmappedStats);
    }

    [Fact]
    public void Coverage_reports_the_effective_support_level_and_skips_incomplete_extracts()
    {
        var data = Support(4800, "Two levels", 100, [], [], new() { ["attack_speed_+%"] = 15 });
        data = data with { Levels = [.. data.Levels, new(3, 100, new Dictionary<string, int> { ["unknown"] = 1 })] };
        var gem = GemOf(data) with { SupportData = data };
        var lower = SupportCoveragePoe2.Inventory([G(589), gem], 2);
        Assert.Equal(1, Assert.Single(lower.Supports).Level);
        Assert.Equal(0, lower.PairsWithUnmappedStats);

        var report = SupportCoveragePoe2.Inventory([Spark, G(589), gem, G(4127) with { SupportData = null },
            G(4022) with { SupportData = G(4022).SupportData! with { Levels = [] } }], 20);
        Assert.Equal(1, report.SkippedSkills);
        Assert.Equal([4022, 4127], report.SkippedSupports);
        Assert.Equal(1, report.Pairs);
        Assert.Equal(3, Assert.Single(report.Supports).Level);
        Assert.Equal(1, report.PairsWithUnmappedStats);
    }

    [Fact]
    public void The_type_expressions_decide_what_a_support_supports()
    {
        // Brutality (Damage, Attack, DamageOverTime or crossbow ammo: any of them) takes Rolling Slam (an attack); Controlled
        // Destruction (Damage AND Spell) and Rapid Casting (Spell) do not, they take Spark.
        Assert.Equal([4022], Mods(589, 4022, 4218, 4208).Applied);
        Assert.Equal([4218, 4208], Mods(589, 4022, 4218, 4208).Refused);
        Assert.Equal([4022, 4218, 4208], Mods(498, 4022, 4218, 4208).Applied);   // Spark is a Damage skill too
        // Unleash: Unleashable AND Spell; excluded "HasSeals AND NOT SupportedByUnleash", which its own added types defeat.
        Assert.Equal([4174], Mods(498, 4174).Applied);
        // Efficiency's empty allowed list takes anything not Persistent; Multishot needs a projectile.
        Assert.Equal([4037], Mods(589, 4037, 4076).Applied);
        Assert.True(SupportsPoe2.Matches(["Attack", "Spell", "OR", "Melee", "AND"], new HashSet<string> { "Spell", "Melee" }));
        Assert.False(SupportsPoe2.Matches(["Attack", "NOT"], new HashSet<string> { "Attack" }));
        Assert.True(SupportsPoe2.Matches(["Attack"], new HashSet<string>(), new HashSet<string> { "Attack" }));   // a minion's types
    }

    [Fact]
    public void The_stats_become_modifiers()
    {
        var multishot = Mods(498, 4076, 4104, 4073, 4208);
        Assert.Equal(2, multishot.AdditionalProjectiles);
        Assert.Equal(1, multishot.Chains);
        Assert.Equal(100, multishot.PierceChance);
        // Spark is lightning: Multishot's 35 % less and Chain's 30 % less with hits; Pierce's less only after a pierce.
        Assert.Equal(0.65 * 0.7, multishot.DamageMultiplier(DamageType.Lightning), 6);
        Assert.Equal(0.65 * 0.7 * 0.8, multishot.DamageMultiplier(DamageType.Lightning, conditions: new HashSet<string> { SupportsPoe2.Conditions.PiercedEnemy }), 6);
        // 15 % increased cast speed, 20 % less skill speed: 1 / (1.15 × 0.8).
        Assert.Equal(1 / (1.15 * 0.8), multishot.ActionTimeMultiplier(attack: false), 6);
        Assert.Contains("terrain_arrow_attachment_chance_reduction_+%", multishot.Unapplied);

        var slam = Mods(589, 4127, 4169, 4037);
        Assert.Equal(1 / 1.15, slam.ActionTimeMultiplier(attack: true), 6);
        Assert.Equal(Math.Sqrt(1.35), slam.RadiusMultiplier, 6);
        Assert.Equal(1.3 * 0.7, slam.CostMultiplier, 6);                        // Magnified Area's 130 %, Efficiency's 30 % less
        Assert.Equal(13, slam.Cost(14));                                        // 12.74

        var ignite = Mods(589, 3974);
        Assert.Equal(2, ignite.AilmentChanceMore[AilmentPoe2.Ignite]);
        Assert.Equal(20, ignite.AilmentChanceOf(AilmentPoe2.Ignite, 10));
        Assert.True(Mods(498, 4218).CannotCrit);
    }

    [Fact]
    public void Damage_is_gained_removed_and_multiplied_by_type()
    {
        // Fire Attunement: 25 % of the damage gained as fire, 50 % less cold and lightning.
        var fire = Mods(589, 4036).Apply(DamagePoe2.Of(DamageType.Physical, 100));
        Assert.Equal(new DamagePoe2(100, 25, 0, 0, 0), fire);
        Assert.Equal(0.5, Mods(589, 4036).DamageMultiplier(DamageType.Cold) - 0.25, 6);   // 50 % less of 1, + 25 % of it as fire
        // Brutality on top: 25 % more physical, no elemental damage — the gained fire is gone.
        Assert.Equal(new DamagePoe2(125, 0, 0, 0, 0), Mods(589, 4036, 4022).Apply(DamagePoe2.Of(DamageType.Physical, 100)));
        // Execute: 40 % more only against a target on low life.
        var execute = Mods(589, 3997);
        Assert.Equal(1, execute.DamageMultiplier(DamageType.Physical));
        Assert.Equal(1.4, execute.DamageMultiplier(DamageType.Physical, conditions: new HashSet<string> { SupportsPoe2.Conditions.TargetLowLife }), 6);
    }

    [Fact]
    public void The_record_carries_the_supported_damage_and_speed_for_the_tooltip()
    {
        // The unarmed Warrior: 2–8 physical, 606 ms (1.65 attacks a second).
        var hand = InstanceGemsPoe2.HandOf(WarriorSkills);
        var skill = InstanceGemsPoe2.Skill(G(589), 1, 0, hand, [(G(4022), 1), (G(4127), 1), (G(4218), 1)])!;
        var stats = skill.Stats!.ToDictionary(s => s.Key, s => s.Value);

        Assert.Equal([19000u + 4022, 19000u + 4127], skill.Supports!.Select(s => s.EffectsPerLevelRow));   // not Controlled Destruction
        Assert.Equal((3, 10), (stats[Poe2StartingSkills.MainHandMinimumTotalDamage], stats[Poe2StartingSkills.MainHandMaximumTotalDamage]));
        Assert.Equal((3, 10), (stats[Poe2StartingSkills.MainHandMinimumPhysicalDamage], stats[Poe2StartingSkills.MainHandMaximumPhysicalDamage]));
        Assert.Equal(190, stats[Poe2StartingSkills.HundredTimesAttacksPerSecond]);                 // 165 × 1.15 = 189.75
        Assert.Equal(650 * 190 / 100, stats[Poe2StartingSkills.HundredTimesDamagePerSecond]);
        Assert.Equal(606, stats[Poe2StartingSkills.MainHandBaseWeaponAttackDurationMs]);
        Assert.Equal(17, stats[InstanceGemsPoe2.ManaCostStat]);                                     // 14 × 1.2
        Assert.Equal(1 / 1.15, InstanceGemsPoe2.SupportedCombat(RollingSlam, 1, [(G(4127), 1)])!.ActionTimeMultiplier, 6);

        // Fire Attunement: the gained fire gets its own stats, the totals are the sum.
        var attuned = InstanceGemsPoe2.Skill(RollingSlam, 1, 0, hand, [(G(4036), 1)])!.Stats!.ToDictionary(s => s.Key, s => s.Value);
        Assert.Equal((1, 2), (attuned[InstanceGemsPoe2.DamageKeys[DamageType.Fire].Min], attuned[InstanceGemsPoe2.DamageKeys[DamageType.Fire].Max]));
        Assert.Equal((3, 10), (attuned[Poe2StartingSkills.MainHandMinimumTotalDamage], attuned[Poe2StartingSkills.MainHandMaximumTotalDamage]));

        // No supports: the hand's stats as they were.
        Assert.Equal(hand.Stats!, InstanceGemsPoe2.Skill(RollingSlam, 1, 0, hand)!.Stats!.Take(hand.Stats!.Count));
    }

    [Fact]
    public void A_spell_of_the_skill_engine_takes_its_supports_damage_and_cast_speed()
    {
        // A Spark-like gem of K0's engine (700 ms, 30 lightning; types from gems.json's effect, no supports.json entry)
        // with Controlled Destruction (25 % more spell damage) and Rapid Casting I (15 % cast speed).
        var spell = new Poe2Gems.Gem("Metadata/Items/Gems/SkillGemSpark", 600, "Spark", 0x11112222, 36, 36, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
            new Poe2Gems.Effect(36, "SparkPlayer", 0x33334444, "spark", "Spark", CastMs: 700, Types: ["Spell", "Projectile", "Damage", "Lightning"]),
            [new Poe2Gems.Level(1, 100, [200], new Poe2Gems.Combat(0, 0, [new(0, 0)], 5,
                Sets: [new Poe2Gems.LevelSet(0, new Dictionary<string, int>(), new Dictionary<string, (int, int)> { ["lightning"] = (30, 30) }, new Dictionary<string, int>())]))]);
        var table = Poe2Gems.WithSupports(new([spell, .. Data.Supports.Select(GemOf)], []), Data);
        int[] gems = [Poe2Gems.Encode(600, 1, 0), Poe2Gems.EncodeSupport(4218, 1, 0, 0), Poe2Gems.EncodeSupport(4208, 1, 0, 1)];
        var witch = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50, Mana: 40, ClassRow: 1,
            Skills: [.. witch, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(witch))]);
        var session = new InstanceSessionPoe2(player, monsters: [Zombie(210, 200)], random: new Random(1), gems: gems, gemTable: table);
        session.Handle(AreaGenerated, 0);
        SkillCastPoe2? seen = null;
        session.OverrideSkill("spark", new SkillBehaviourPoe2((s, cast) =>
        {
            seen = cast;
            return s.HitMonster(cast, 0, cast.SpellDamage().Max, cast.Now).ToList();
        }) { Held = false });

        session.Handle(UseAt(SlamId, 10, 0), 0);

        Assert.Equal(0.7 / 1.15, seen!.Seconds, 6);
        Assert.Equal(1.25, seen.DamageMore, 6);
        Assert.Equal(100 - 38, session.MonsterLife(0));                // 30 × 1.25 = 37.5
    }

    [Fact]
    public void Culling_strike_needs_a_rare_or_unique_monster()
    {
        var cull = Mods(589, 4155);
        Assert.True(cull.Culls(2, 0.09));
        Assert.False(cull.Culls(2, 0.11));
        Assert.True(cull.Culls(3, 0.05));
        Assert.False(cull.Culls(0, 0.01));
        Assert.False(Mods(589, 4022).Culls(3, 0.01));
    }

    static InstanceSessionPoe2 InWorld(IEnumerable<int> gems, IEnumerable<SavedItem>? items = null, params Poe2Monster[] monsters)
    {
        var types = Table.Gems.ToDictionary(g => g.Id, g => new Poe2Items.ItemType(g.Id, g.Row, g.Name, g.Hash, 1, 1, 1, 9450,
            g.Kind == Poe2Gems.SupportKind ? ["Base", "SkillGem", "Quality"] : ["Base", "SkillGem", "Quality", "Sockets"]));
        types[UncutSupport.Id] = new(UncutSupport.Id, UncutSupport.Row, UncutSupport.Name, UncutSupport.Hash, 1, 1, 1, 16301, ["Base", "Usable", "Stack"], 10);
        var list = gems.ToList();
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
            Skills: [.. WarriorSkills, .. InstanceGemsPoe2.Skills(Table, list, InstanceGemsPoe2.HandOf(WarriorSkills))]);
        var session = new InstanceSessionPoe2(player, itemTypes: types, gems: list, gemTable: Table, monsters: [.. monsters], random: new Random(1),
            items: items);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static Poe2Monster Zombie(int x, int y, int life = 100) =>
        new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2, new MonsterObjectPoe2(x, y, (uint)life, MonsterObjectPoe2.BaseComponents));

    static byte[] UseAt(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static byte[] Hold(InstanceSessionPoe2 s, uint hash) =>
        Convert.FromHexString("002A00" + MainInventory.ToString("X8") + s.MainInventory.Single(e => e.Item.TypeHash == hash).Id.ToString("X8") + "000000");

    static byte[] Put(uint item, uint socket) =>
        Convert.FromHexString(GameServer.Core.Protocol.Poe2Build.Is100 ? "003900" + SkillSlots.ToString("X8") + item.ToString("X8") + socket.ToString("X8") + "FF0000" : "003800" + SkillSlots.ToString("X8") + item.ToString("X8") + socket.ToString("X8") + "00FF0000");

    [Fact]
    public void The_socket_refuses_a_support_the_skill_cannot_take()
    {
        var session = InWorld([Poe2Gems.Encode(589, 1, 0)], items: [new SavedItem(MainInventory, 0, 0, G(4218).Hash, 1), new SavedItem(MainInventory, 1, 0, G(4022).Hash, 1)]);
        uint gem = session.SkillSlots.Single().Id;

        session.Handle(Hold(session, G(4218).Hash), 0);
        Assert.Empty(session.Handle(Put(gem, 0), 0));                       // Controlled Destruction on Rolling Slam
        Assert.Equal(G(4218).Hash, session.Held!.Item.TypeHash);
        Assert.Equal([Poe2Gems.Encode(589, 1, 0)], session.Gems);
    }

    [Fact]
    public void A_support_takes_its_level_from_its_item()
    {
        var three = Table.FindRow(4022)! with
        {
            SupportData = Data.SupportOf(4022)! with { Levels = [new(1, 120, new Dictionary<string, int>()), new(2, 120, new Dictionary<string, int>()), new(3, 120, new Dictionary<string, int>())] },
        };
        Assert.Equal(1, three.SupportLevel(0));
        Assert.Equal(2, three.SupportLevel(2));
        Assert.Equal(3, three.SupportLevel(9));
        Assert.Equal(1, G(4022).SupportLevel(5));                          // a support of one level
        Assert.Equal(1, G(4022).ItemExperience(1));
    }

    [Fact]
    public void An_uncut_support_gem_cuts_the_supports_of_its_level_only()
    {
        byte[] Cut(InstanceSessionPoe2 s, int row) => Convert.FromHexString("005F00" + ((uint)row).ToString("X8") + MainInventory.ToString("X8")
            + s.MainInventory.Single(e => e.Item.TypeHash == UncutSupport.Hash).Id.ToString("X8"));
        var session = InWorld([Poe2Gems.Encode(589, 1, 0)], items: [new SavedItem(MainInventory, 0, 0, UncutSupport.Hash, 2)]);

        Assert.Empty(session.Handle(Cut(session, 4155), 0));               // Culling Strike I: level 2
        Assert.NotEmpty(session.Handle(Cut(session, 4022), 0));            // Brutality I: level 1
        Assert.Contains(session.MainInventory, e => e.Item.TypeHash == G(4022).Hash);
    }

    [Fact]
    public void Life_leech_and_culling_land_with_the_slam()
    {
        // Mana Leech on Rolling Slam: 8 % of the physical damage dealt back as mana, at once (the server's leech), the
        // fractions kept. Against the same slams without it (the same rolls), after the slams' 14 mana each.
        int ManaAfter(IEnumerable<int> gems, out int dealt)
        {
            var s = InWorld(gems, monsters: [Zombie(203, 200, 1000)]);
            // Let go after each use: a held gem attack repeats and each repeat costs its mana (K2), so a held button would
            // slam as often as the mana allows, more with the leech.
            for (int k = 0; k < 3; k++)
            {
                s.Handle(UseAt(SlamId, 8, 0), 2 * k);
                s.Tick(2 * k + 0.9);
                s.Handle(InstanceCombatPoe2Tests.Release, 2 * k + 0.9);   // both slams of the use land, no repeat
                s.Tick(2 * k + 1.9);
            }
            dealt = 1000 - s.MonsterLife(0);
            return s.PlayerMana;
        }
        int plain = ManaAfter([Poe2Gems.Encode(589, 1, 0)], out int dealtPlain);
        int leeched = ManaAfter([Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4196, 1, 0, 0)], out int dealt);
        Assert.Equal(dealtPlain, dealt);
        Assert.InRange(dealt, 20, 60);
        Assert.Equal((int)Math.Floor(dealt * 0.08 + 1e-9), leeched - plain);

        // Culling Strike I does nothing on a normal monster.
        var normal = InWorld([Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4155, 1, 0, 0)], monsters: [Zombie(203, 200, 12)]);
        normal.Handle(UseAt(SlamId, 8, 0), 0);
        normal.Tick(0.6);
        Assert.True(normal.MonsterLife(0) > 0);

        // ... and kills a rare one at 10 % of its life: its life never rests at 1–10, the hit that would leave it there
        // kills it; without the support (the same rolls) it does.
        bool RestsLow(IEnumerable<int> gems)
        {
            var rare = Zombie(203, 200, 100) with { Rolled = new Poe2MonsterRarity.Rolled(MonsterRarity.Rare, [], [], new Dictionary<string, int>()) };
            var s = InWorld(gems, monsters: [rare]);
            bool low = false;
            for (double t = 0; t < 600 && s.MonsterLife(0) > 0; t += 5)   // time for the mana to come back
            {
                s.Handle(UseAt(SlamId, (int)(t / 5) % 2 == 0 ? 8 : -8, 0), t);   // back and forth: the roll carries the player
                s.Tick(t + 0.6);
                low |= s.MonsterLife(0) is > 0 and <= 10;
                s.Tick(t + 1.9);
                low |= s.MonsterLife(0) is > 0 and <= 10;
            }
            Assert.Equal(0, s.MonsterLife(0));
            return low;
        }
        Assert.False(RestsLow([Poe2Gems.Encode(589, 1, 0), Poe2Gems.EncodeSupport(4155, 1, 0, 0)]));
        Assert.True(RestsLow([Poe2Gems.Encode(589, 1, 0)]));
    }
}
