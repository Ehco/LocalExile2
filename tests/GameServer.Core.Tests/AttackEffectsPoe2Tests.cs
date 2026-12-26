using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit.Abstractions;

namespace GameServer.Core.Tests;

/// <summary>What an attack gem's hit does beyond its damage (InstanceSessionPoe2.AttackEffects.cs): ailments of its damage
/// types, poison and bleeding, the stat sets that follow it, and every player skill gem used once.</summary>
public class AttackEffectsPoe2Tests(ITestOutputHelper output)
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    const uint GemId = InstanceGemsPoe2.FirstGemSkillId;
    const string ToCold = "active_skill_base_physical_damage_%_to_convert_to_cold";

    static Poe2Items.ItemType Weapon(int wieldable, int range) =>
        new($"Metadata/Items/Weapons/Test{wieldable}", 1, "Test", 1, 2, 3, 1, 1, [], Weapon: new(100, 100, 800, range, 500), Wieldable: wieldable);

    static readonly Poe2Items.ItemType Bow = Weapon(Poe2Items.BowWieldable, 120), Club = Weapon(5, 13);

    static Poe2Gems.StatSet Set(string id, string[] flags, params (string Stat, int Value)[] stats) =>
        new(id, flags, stats.ToDictionary(s => s.Stat, s => s.Value));

    static Poe2Gems.Gem Gem(string id, string[] types, Poe2Gems.Hit hit, params Poe2Gems.StatSet[] sets)
    {
        var levels = sets.Select((_, k) => new Poe2Gems.LevelSet(k, new Dictionary<string, int>(), new Dictionary<string, (int, int)>(),
            new Dictionary<string, int>(), k == 0 ? hit.Multiplier : 0)).ToList();
        return new($"Metadata/Items/Gems/{id}", 700, id, 700, 700, 700, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
            new Poe2Gems.Effect(700, id, 700, id, id, Types: types, Sets: sets),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [hit], Sets: levels))], SkillTypes: types);
    }

    static InstanceSessionPoe2 InWorld(Poe2Items.ItemType? weapon, Poe2Gems.Gem gem, int life, params (int X, int Y)[] monsters) =>
        InWorld(weapon, gem, null, life, monsters);

    static InstanceSessionPoe2 InWorld(Poe2Items.ItemType? weapon, Poe2Gems.Gem gem, Dictionary<string, int>? supportStats,
        int life, params (int X, int Y)[] monsters) =>
        InWorld(weapon, gem, supportStats, [.. monsters.Select(z => Zombie(life, z.X, z.Y))]);

    static Poe2Monster Zombie(int life, int x, int y) => new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
        new MonsterObjectPoe2(x, y, (uint)life, MonsterObjectPoe2.BaseComponents));

    static InstanceSessionPoe2 InWorld(Poe2Items.ItemType? weapon, Poe2Gems.Gem gem, Dictionary<string, int>? supportStats,
        IReadOnlyList<Poe2Monster> monsters, params (string Id, uint Key, int Value)[] passive)
    {
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        // GemTags row 1 (cold) on a gem that converts to cold, as the released ones have.
        var tags = new Dictionary<int, IReadOnlyList<int>> { [gem.Row] = gem.Effect.Sets?[0].Stats.GetValueOrDefault(ToCold) > 0 ? [1] : [] };
        var table = new Poe2Gems([gem], []).WithTags(tags);
        if (supportStats is not null)
        {
            var support = Gem("Support", [], new(0, 0), Set("Support", [])) with
            {
                Row = 701, Hash = 701, Kind = Poe2Gems.SupportKind, GemType = 1,
                SupportData = new(701, "Support", "Support", 1, 1, ["Attack"], [], [], false, false, [new(1, 100, supportStats)])
            };
            gems = [.. gems, Poe2Gems.EncodeSupport(support.Row, 1, 0, 0)];
            table = new Poe2Gems([gem, support], []).WithTags(tags);
        }
        var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, weapon), weapon is null ? (byte)0 : Poe2StartingSkills.WeaponSetOneSource);
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800, Mana: 4800, ClassRow: 6,
            Skills: [.. Poe2StartingSkills.For(Warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]);
        var session = new InstanceSessionPoe2(player, monsters: monsters, random: new Random(1), gems: gems, gemTable: table,
            passives: passive.Length > 0 ? [1000] : null, passiveNodes: new(new Dictionary<ushort, Poe2Passives.Node> { [1000] = new(1000, "test", "Test", passive) }))
        { AilmentRandom = new Random(1) };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] UseAt(int x, int y) =>
        Convert.FromHexString("01A500" + GemId.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    // C→S 0x1ac: the held button let go.
    static readonly byte[] Release = Convert.FromHexString("01AC00");

    static void Run(InstanceSessionPoe2 session, double from, double to)
    {
        for (double t = from; t <= to; t += 0.033) session.Tick(t);
    }

    static int Lost(InstanceSessionPoe2 session, int i, int life) => life - session.MonsterLife(i);

    [Fact]
    public void A_strike_chain_uses_each_parts_contact_and_finisher_damage_then_starts_over()
    {
        var gem = Gem("Combo", ["Attack", "Melee", "Strike", "PerformsFinalStrike"], new(-4000, 0),
            Set("Combo", [], ("statset_index_for_final_animation_combo_index", 1)), Set("Last", []));
        var level = gem.Levels[0];
        var combat = level.Combat!;
        gem = gem with { Levels = [level with { Combat = combat with
            { Sets = [combat.Sets![0], combat.Sets[1] with { Multiplier = 3000 }] } }] };
        var s = InWorld(Club, gem, 5000, (201, 200));
        s.PlayerClips = Poe2PlayerClips.Parse("""
            {"animations":{"Combo":[1,false]},"effects":{"Combo":"Combo"},"classes":{"CLASS":"a.act"},
             "stances":[],"characters":{"a.act":{"Unarmed":{"Combo":0}}},
             "chains":[[[{"clip":"a"}],[{"clip":"b"}],[{"clip":"c"}]]],
             "clips":{"a":{"length":1000,"contact":[200]},"b":{"length":600,"contact":[150]},"c":{"length":1000,"contact":[750]}}}
            """.Replace("CLASS", Warrior.ObjectType));
        int[] damage = [60,60,130,60];
        double[] contact = [0.16,0.20,0.60,0.16];
        for (int n = 0; n < 4; n++)
        {
            int before = s.MonsterLife(0);
            Assert.NotEmpty(s.Handle(UseAt(1,0), n));
            s.Handle(Release, n);
            s.Tick(n + contact[n] - 0.01);
            Assert.Equal(before, s.MonsterLife(0));
            s.Tick(n + contact[n] + 0.01);
            Assert.Equal(damage[n], before - s.MonsterLife(0));
            s.Tick(n + 0.95);
        }
    }

    [Fact]
    public void Gas_cloud_visual_starts_at_impact_and_expires_without_a_second_damage_source()
    {
        var gem = Gem("Gas", [.. BowTypes, "GroundTargetedProjectile"], Arrow, Set("Gas", ["base_is_projectile", "projectiles_fire_at_ground"]),
            Set("GasArrowGasDegenPlayer", [AttackFollowUpsPoe2.PoisonsWithoutHit], ("base_skill_effect_duration", 4000), ("active_skill_base_area_of_effect_radius", 18)));
        var s = InWorld(Bow, gem, 5000, (235, 206));
        s.GroundEffectsEnabled = s.GroundObjects = true;
        s.GroundEffectTable = new([new(43, "PoisonCloud", null, null)], [new(10, 43, 0, 2)]);
        s.Handle(UseAt(35, 0), 0);
        s.Handle(Release, 0);
        Assert.Empty(s.GroundEffectsNow);
        Run(s, 0, 2);
        var ground = Assert.Single(s.GroundEffectsNow);
        Assert.Equal("PoisonCloud", ground.Type);
        Assert.NotNull(ground.ObjectId);
        Assert.InRange(ground.Ends, 4.01, 6);
        Run(s, 2, 7);
        Assert.Empty(s.GroundEffectsNow);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Combo_finisher_needs_six_other_strikes_and_spends_them_for_one_boosted_use(bool targeted)
    {
        if (!GameServer.Core.Protocol.Poe2Build.Is100) return;
        var gem = Gem("Strike", ["Attack", "Melee", "MeleeSingleTarget"], new(0, 0), Set("Strike", []));
        var session = InWorld(Club, gem, new Dictionary<string, int>
        {
            ["support_combo_finisher_required_number_of_combo_stacks"] = 6,
            ["support_combo_finisher_damage_+%_final"] = 40,
            ["non_skill_base_all_damage_%_to_gain_as_lightning"] = 25,
        }, 5000, (201, 200));
        var basic = session.PlayerSkills.First(s => s.Id != GemId && AttackPoe2.Of(s) is { Projectile: false });
        var attack = Convert.FromHexString(targeted
            ? $"01A500{basic.Id:X8}0400FF08{session.MonsterId(0):X8}000000C9000000C8"
            : $"01A500{basic.Id:X8}0400FF000000000100000000");
        int Count() => session.PlayerSkills.Single(s => s.Id == GemId).SkillStats!
            .Single(s => s.Key == InstanceGemsPoe2.ComboCurrentStat).Value;
        for (int n = 0; n < 6; n++)
        {
            Assert.Equal(n, Count());
            Assert.Empty(session.Handle(UseAt(1, 0), n));
            Assert.NotEmpty(session.Handle(attack, n));
            session.Handle(Release, n);
            Run(session, n, n + 0.99);
        }
        Assert.Equal(6, Count());
        int before = session.MonsterLife(0);
        Assert.NotEmpty(session.Handle(UseAt(1, 0), 6));
        session.Handle(Release, 6);
        Run(session, 6, 7);
        Assert.Equal(175, before - session.MonsterLife(0));
        Assert.Equal(0, Count());
        Assert.Empty(session.Handle(UseAt(1, 0), 7));
    }

    /// <summary>The client swings by the record, which has the supports' attack speed: the server's hit has to come with it.</summary>
    [Fact]
    public void A_supports_attack_speed_brings_the_hit_sooner()
    {
        var gem = Gem("Strike", ["Attack", "Melee", "MeleeSingleTarget"], new(0, 0), Set("Strike", []));
        double Contact(Dictionary<string, int>? support)
        {
            var session = InWorld(Club, gem, support, 5000, (201, 200));
            session.Handle(UseAt(1, 0), 0);
            for (double t = 0; t < 2; t += 0.01)
            {
                session.Tick(t);
                if (session.MonsterLife(0) < 5000) return t;
            }
            return double.NaN;
        }

        double usual = Contact(null), faster = Contact(new() { ["support_test_attack_speed_+%_final"] = 100 });

        Assert.InRange(faster / usual, 0.45, 0.55);
    }

    static readonly string[] BowTypes = ["Attack", "Projectile", "RangedAttack"];
    static readonly Poe2Gems.Hit Arrow = new(0, 0, Projectiles: 1, Flags: Poe2Gems.HitFlags.Projectile);

    [Fact]
    public void A_poison_burst_poisons_the_monsters_round_the_one_struck()
    {
        var gem = Gem("Burst", BowTypes, Arrow, Set("Burst", ["base_is_projectile"]),
            Set("BurstCloud", [AttackFollowUpsPoe2.PoisonsWithoutHit, "poison_duration_is_skill_duration"],
                ("base_skill_effect_duration", 4000), ("active_skill_base_area_of_effect_radius", 15)));
        var session = InWorld(Bow, gem, 5000, (215, 200), (220, 206), (260, 260));
        session.Handle(UseAt(15, 0), 0);
        session.Handle(Release, 0.1);
        Run(session, 0, 1.5);

        Assert.InRange(session.MonsterSpellDot(0), 15, 25);   // 20 % of about 100 a second
        Assert.InRange(session.MonsterSpellDot(1), 15, 25);
        Assert.Equal(0, session.MonsterSpellDot(2));
        Assert.True(Lost(session, 0, 5000) > 90);             // the arrow's own hit, on the one struck only
        Assert.InRange(Lost(session, 1, 5000), 1, 60);
        Run(session, 1.5, 6);
        Assert.Equal(0, session.MonsterSpellDot(1));
        Assert.InRange(Lost(session, 1, 5000), 60, 90);       // four seconds of it
    }

    [Fact]
    public void A_gas_cloud_poisons_what_walks_about_in_it_where_the_arrow_lands()
    {
        var gem = Gem("Gas", [.. BowTypes, "GroundTargetedProjectile"], Arrow, Set("Gas", ["base_is_projectile", "projectiles_fire_at_ground"]),
            Set("GasCloud", [AttackFollowUpsPoe2.PoisonsWithoutHit], ("base_skill_effect_duration", 4000), ("active_skill_base_area_of_effect_radius", 18)));
        var session = InWorld(Bow, gem, 5000, (235, 206), (300, 200));
        session.Handle(UseAt(35, 0), 0);
        Run(session, 0, 2);
        Assert.True(session.MonsterSpellDot(0) > 0);
        Assert.Equal(0, session.MonsterSpellDot(1));          // the arrow came down before it
        Assert.Equal(5000, session.MonsterLife(1));
    }

    [Fact]
    public void Extra_targets_are_the_nearest_up_to_the_skill_s_maximum()
    {
        var gem = Gem("Extra", BowTypes, Arrow with { Radius = 32 }, Set("Extra", ["base_is_projectile"], ("lightning_arrow_maximum_number_of_extra_targets", 2)));
        var session = InWorld(Bow, gem, 5000, (215, 200), (218, 206), (218, 194), (222, 212), (222, 188));
        session.Handle(UseAt(15, 0), 0);
        Run(session, 0, 1.5);
        Assert.Equal([true, true, true, false, false], Enumerable.Range(0, 5).Select(i => Lost(session, i, 5000) > 0));
    }

    [Fact]
    public void Shards_and_a_delayed_bolt_follow_the_impact()
    {
        var shot = Gem("Ice", BowTypes, Arrow, Set("Ice", ["base_is_projectile"]),
            Set("IceShotShardPlayer", [], ("base_number_of_projectiles", 7), ("projectile_spread_radius", 45)));
        var session = InWorld(Bow, shot, 5000, (215, 200), (230, 200));
        session.Handle(UseAt(15, 0), 0);
        Run(session, 0, 1.5);
        Assert.True(Lost(session, 1, 5000) > 0);

        var bolt = Gem("Storm", BowTypes, Arrow, Set("Storm", ["base_is_projectile"], ("base_skill_effect_duration", 1500)),
            Set("StormcallerArrowBoltPlayer", ["is_area_damage"], ("active_skill_base_area_of_effect_radius", 15)));
        session = InWorld(Bow, bolt, 5000, (215, 200), (219, 203));
        session.Handle(UseAt(15, 0), 0);
        Run(session, 0, 1.2);
        Assert.Equal(5000, session.MonsterLife(1));
        Run(session, 1.2, 3);
        Assert.True(Lost(session, 1, 5000) > 0);
        Assert.True(Lost(session, 0, 5000) > 180);
    }

    [Fact]
    public void A_strike_that_always_bleeds_or_poisons_does_and_a_plain_one_does_not()
    {
        string[] types = ["Attack", "Melee", "MeleeSingleTarget"];
        foreach (var (flag, dot) in new[] { ("global_poison_on_hit", 20.0), ("global_bleed_on_hit", 15.0), ("is_area_damage", 0.0) })
        {
            var session = InWorld(Club, Gem("Strike", types, new(0, 0), Set("Strike", [flag])), 5000, (204, 200));
            session.Handle(UseAt(4, 0), 0);
            for (double t = 0; t < 2 && session.MonsterLife(0) == 5000; t += 0.033) session.Tick(t);
            Assert.True(session.MonsterLife(0) < 5000);
            Assert.InRange(session.MonsterSpellDot(0), dot * 0.8, dot * 1.2);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(80)]
    [InlineData(100)]
    public void Mana_leech_counts_only_the_physical_share_after_conversion(int converted)
    {
        var gem = Gem("Strike", ["Attack", "Melee", "MeleeSingleTarget"], new(0, 0),
            Set("Strike", [], ("active_skill_base_physical_damage_%_to_convert_to_cold", converted)));
        // Leave room for recovery even with the test player's high mana regeneration.
        var level = gem.Levels[0];
        gem = gem with { Levels = [level with { Combat = level.Combat! with { Mana = 500 } }] };
        int ManaAfter(Dictionary<string, int>? support, out int dealt)
        {
            var session = InWorld(Club, gem, support, 5000, (204, 200));
            session.Handle(UseAt(4, 0), 0);
            for (double t = 0; t < 2 && session.MonsterLife(0) == 5000; t += 0.033) session.Tick(t);
            dealt = Lost(session, 0, 5000);
            return session.PlayerMana;
        }
        int plain = ManaAfter(null, out int damage);
        int leeched = ManaAfter(new() { ["base_mana_leech_from_physical_attack_damage_permyriad"] = 800 }, out int supported);
        Assert.True(damage > 0);
        Assert.Equal(damage, supported);
        double physical = Math.Round(damage * (100 - converted) / 100.0);
        Assert.Equal((int)Math.Floor(physical * 0.08), leeched - plain);
    }

    [Theory]
    [InlineData("global_bleed_on_hit", "cannot_cause_bleeding", 0)]
    [InlineData("always_ignite", "cannot_inflict_elemental_ailments", 100)]
    public void A_support_can_prevent_a_guaranteed_ailment(string flag, string prevention, int fire)
    {
        var gem = Gem("Strike", ["Attack", "Melee", "MeleeSingleTarget"], new(0, 0),
            Set("Strike", [flag], ("active_skill_base_physical_damage_%_to_convert_to_fire", fire)));
        foreach (bool blocked in new[] { false, true })
        {
            var session = InWorld(Club, gem, blocked ? new() { [prevention] = 1 } : null, 5000, (204, 200));
            session.Handle(UseAt(4, 0), 0);
            for (double t = 0; t < 2 && session.MonsterLife(0) == 5000; t += 0.033) session.Tick(t);
            Assert.True(session.MonsterLife(0) < 5000);
            Assert.Equal(!blocked, session.MonsterSpellDot(0) > 0);
        }
    }

    [Fact]
    public void Converted_cold_damage_chills_and_physical_damage_does_not()
    {
        string[] types = ["Attack", "Melee", "MeleeSingleTarget"];
        foreach (int percent in new[] { 0, 80 })
        {
            var session = InWorld(Club, Gem("Cold", types, new(0, 0),
                Set("Cold", [], ("active_skill_base_physical_damage_%_to_convert_to_cold", percent))), 5000, (204, 200));
            session.Handle(UseAt(4, 0), 0);
            Run(session, 0, 1);
            Assert.Equal(percent > 0, session.MonsterChillSlow(0, 1) > 0);
        }
    }

    // COMBAT-01: one strike for exactly 100 (200 with `critical`) under the combat rules, `cold` percent of it converted, on a
    // zombie of 500 life with these defences. Stops on the frame it lands or, on a miss, after two seconds.
    static InstanceSessionPoe2 RulesStrike(int cold, int armour = 0, int resistance = 0, int penetration = 0, bool critical = false,
        int evasion = 0, Dictionary<string, int>? support = null, string[]? flags = null, List<byte[]>? sent = null, bool rules = true)
    {
        var gem = Gem("Strike", ["Attack", "Melee", "MeleeSingleTarget"], new(0, 0),
            Set("Strike", flags ?? [], (ToCold, cold)));
        var zombie = Zombie(500, 204, 200) with
        {
            LevelStats = new(2, 500, 10, 10, Accuracy: 0, Evasion: evasion, Armour: armour),
            Rolled = new(MonsterRarity.Normal, [], [], new Dictionary<string, int> { ["base_cold_damage_resistance_%"] = resistance }),
        };
        var session = InWorld(Club, gem, support, [zombie], ("base_reduce_enemy_cold_resistance_%", 0, penetration),
            ("critical_strike_chance_+%", 0, critical ? 1900 : -100));                      // of the 5 % unarmed base
        session.CombatRules = rules;
        session.Handle(UseAt(4, 0), 0);
        session.Handle(Release, 0.01);
        for (double t = 0.02; t < 2 && session.MonsterLife(0) == 500; t += 0.02)
        {
            var frame = session.Tick(t);
            sent?.AddRange(frame);
        }
        return session;
    }

    // Armour 1000 takes 1000 / (1000 + 10 x the physical part) off that part, at most 75 %: 50 of 100 and 15 of 20. The cold
    // part has its own resistance, less the penetration.
    [Theory]
    [InlineData(0, 0, 0, 0, 100)]
    [InlineData(0, 1000, 0, 0, 50)]
    [InlineData(0, 0, 50, 0, 100)]
    [InlineData(100, 1000, 0, 0, 100)]
    [InlineData(100, 0, 50, 0, 50)]
    [InlineData(100, 1000, 50, 0, 50)]
    [InlineData(100, 0, 50, 20, 70)]
    [InlineData(80, 1000, 0, 0, 85)]
    [InlineData(80, 0, 50, 0, 60)]
    [InlineData(80, 1000, 50, 0, 45)]
    [InlineData(80, 1000, 50, 20, 61)]
    public void Each_part_of_an_attack_meets_its_own_defence_once(int cold, int armour, int resistance, int penetration, int dealt)
    {
        Assert.Equal(dealt, Lost(RulesStrike(cold, armour, resistance, penetration), 0, 500));
        if (resistance == 0) Assert.Equal(100, Lost(RulesStrike(cold, armour, rules: false), 0, 500));   // without the rules as before
    }

    [Fact]
    public void An_unconverted_attack_loses_what_the_armour_took_before()
    {
        for (int more = -60; more <= 100; more++)
        {
            Dictionary<string, int> support = new() { ["support_test_attack_damage_+%_final"] = more };
            int damage = Lost(RulesStrike(0, support: support), 0, 500);
            Assert.Equal(damage, Lost(RulesStrike(0, rules: false, support: support), 0, 500));
            double left = 1 - Poe2CombatRules.ArmourReduction(5000, damage, Poe2CombatRules.MonsterMaxPhysicalReduction);
            Assert.Equal((int)Math.Round(damage * left, MidpointRounding.AwayFromZero), Lost(RulesStrike(0, armour: 5000, support: support), 0, 500));
        }
    }

    [Theory]
    [InlineData(0, 133)]                                                                    // 200 less 1000 / (1000 + 2000)
    [InlineData(80, 171)]                                                                   // 40 less 1000 / (1000 + 400), and 160
    [InlineData(100, 200)]
    public void A_critical_hit_is_rolled_before_the_armour_takes_its_share(int cold, int dealt)
    {
        var session = RulesStrike(cold, armour: 1000, critical: true);
        Assert.True(session.LastAttackCritical);
        Assert.Equal(dealt, Lost(session, 0, 500));
        // A support's conditional "more" is part of the hit too, as its unconditional one in the weapon's damage is.
        session = RulesStrike(cold, armour: 1000, support: new() { ["support_test_damage_vs_enemies_on_full_life_+%_final"] = 100 });
        Assert.False(session.LastAttackCritical);
        Assert.Equal(dealt, Lost(session, 0, 500));
    }

    [Theory]
    [InlineData(0, 50, 0)]
    [InlineData(80, 5, 40)]
    [InlineData(100, 0, 50)]
    public void Leech_and_ailments_take_the_parts_the_monster_took(int converted, int physical, int cold)
    {
        var session = RulesStrike(converted, armour: 1000, resistance: 50, flags: ["global_bleed_on_hit"],
            support: new() { ["base_mana_leech_from_physical_attack_damage_permyriad"] = 1000 });
        Assert.Equal(physical + cold, Lost(session, 0, 500));
        Assert.Equal(physical * 0.1, session.LeechLeft.Mana, 9);
        Assert.Equal(physical * Poe2AilmentConstants.BleedingPercentPerMinute / 100.0 / 60, session.MonsterSpellDot(0), 9);
        Assert.Equal(cold / 500.0, session.MonsterChillSlow(0, 1), 9);
    }

    [Fact]
    public void An_attacks_damage_over_time_does_not_meet_the_defences_again()
    {
        // 80 physical of 100 and 20 cold: the bleeding, 12 a second, is physical and the zombie's cold resistance is not its.
        int Bled(int resistance)
        {
            var session = RulesStrike(20, resistance: resistance, flags: ["global_bleed_on_hit"]);
            int after = session.MonsterLife(0);
            Assert.Equal(12, session.MonsterSpellDot(0), 9);
            for (double t = 2; t < 5; t += 0.05) session.Tick(t);
            return after - session.MonsterLife(0);
        }
        int bled = Bled(0);
        Assert.InRange(bled, 30, 60);
        Assert.Equal(bled, Bled(50));
    }

    [Fact]
    public void A_cull_takes_the_whole_rest_of_a_resistant_monsters_life()
    {
        // 900 cold against 50 % leaves 50 of 500, the last tenth.
        var support = new Dictionary<string, int> { ["support_test_damage_vs_enemies_on_full_life_+%_final"] = 800 };
        Assert.Equal(450, Lost(RulesStrike(100, resistance: 50, support: support), 0, 500));
        support["culling_strike"] = 1;
        Assert.Equal(500, Lost(RulesStrike(100, resistance: 50, support: support), 0, 500));
    }

    [Fact]
    public void A_missed_attack_has_no_hit_effects()
    {
        var sent = new List<byte[]>();
        var session = RulesStrike(80, evasion: 1_000_000, flags: ["global_bleed_on_hit"], sent: sent,
            support: new() { ["base_mana_leech_from_physical_attack_damage_permyriad"] = 1000 });
        Assert.True(session.LastAttackMissed);
        Assert.Equal(500, session.MonsterLife(0));
        Assert.DoesNotContain(sent, m => m[0] == 0x01 && m[1] == 0xcd);                     // no action hit
        Assert.Equal((0, 0), session.LeechLeft);
        Assert.Equal(0, session.MonsterSpellDot(0));
        Assert.Equal(0, session.MonsterChillSlow(0, 1));
        Assert.Equal(0, session.MonsterStunShare(0));
    }

    /// <summary>Every attack and damaging spell gem of gems.json, used once on a pack with a weapon it takes: none throws,
    /// and the ones that do not damage it are listed. Nothing to check without the data.</summary>
    [Fact]
    public void Every_skill_gem_can_be_used()
    {
        string path = Path.Combine(Root(), "data", "poe2", "gems.json");
        if (!File.Exists(path)) return;
        var all = Poe2Gems.Load(path).Gems.Where(g => g.Kind == Poe2Gems.SkillKind && !g.Name.Contains("DNT")).ToList();
        var idle = new List<string>();
        int used = 0;
        foreach (var gem in all)
        {
            bool attack = AttacksPoe2.ShapeOf(gem, gem.At(1)?.Combat) is not null;
            if (!attack && Poe2Spells.Resolve(gem, 1) is not { Kind: not SpellKind.None }) continue;
            int wieldable = gem.Weapons is { Count: > 0 } w ? w[0] : 5;
            var weapon = Weapon(wieldable, wieldable is Poe2Items.BowWieldable or Poe2Items.CrossbowWieldable ? 120 : 13);
            var session = InWorld(weapon, gem, 1_000_000, (attack ? 203 : 207, 200), (206, 203), (208, 198));
            try
            {
                session.Handle(UseAt(attack ? 3 : 7, 0), 0);
                Run(session, 0, 1.5);
                session.Handle(UseAt(attack ? 3 : 7, 0), 1.5);   // a crossbow loads on its first use
                Run(session, 1.5, 9);
            }
            catch (Exception e) { Assert.Fail($"{gem.Effect.Id}: {e}"); }
            used++;
            if (Enumerable.Range(0, 3).All(i => session.MonsterLife(i) == 1_000_000)) idle.Add(gem.Effect.Id + (attack ? " (attack)" : ""));
        }
        output.WriteLine($"{used} of {all.Count} gems used, {idle.Count} without damage: {string.Join(", ", idle.Order())}");
        Assert.InRange(idle.Count, 0, used / 20);   // corpse, trigger, wall and stage skills have nothing to hit here
    }

    static string Root()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at is not null && !File.Exists(Path.Combine(at.FullName, "AGENTS.md"))) at = at.Parent;
        return at?.FullName ?? AppContext.BaseDirectory;
    }
}
