using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 skill engine (K0, skills/K0-engine.md): the registry and its dispatch (cost, cooldown, action time,
/// echo, held repeats, re-aims, releases), the scheduler and the helpers (projectiles, area hits, buffs, damage over
/// time), the support hooks, the buff messages and the gems.json fields the engine reads. Static work, not tried live.</summary>
public class SkillEnginePoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WitchSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
    const uint SparkId = InstanceGemsPoe2.FirstGemSkillId;
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;

    // A Spark-like gem: 700 ms cast, 5 mana, 30 lightning damage, 4 projectiles; and a support gem whose behaviour the
    // tests give.
    static Poe2Gems.Gem Spell(int cooldownMs = 0, int uses = 0) => new("Metadata/Items/Gems/SkillGemSpark", 600, "Spark", 0x11112222, 36, 36, 3,
        Poe2Gems.SkillKind, 1, 0, 0, 100,
        new Poe2Gems.Effect(36, "SparkPlayer", 0x33334444, "spark", "Spark", CastMs: 700, Types: ["Spell", "Projectile", "UsableWhileMoving"],
            Sets: [new Poe2Gems.StatSet("SparkPlayer", ["base_is_projectile"], new Dictionary<string, int> { ["base_skill_effect_duration"] = 2000 })]),
        [new Poe2Gems.Level(1, 100, [200], new Poe2Gems.Combat(0, 0, [new(0, 0)], 5, CooldownMs: cooldownMs, Uses: uses,
            Sets: [new Poe2Gems.LevelSet(0, new Dictionary<string, int> { ["base_number_of_projectiles"] = 4 },
                new Dictionary<string, (int, int)> { ["lightning"] = (30, 30) }, new Dictionary<string, int>())]))]);

    static readonly Poe2Gems.Gem Support = new("Metadata/Items/Gems/SupportGemTest", 4100, "Test Support", 0x51A2B3C4, 1100, 900, 1,
        Poe2Gems.SupportKind, 1, 0, 0, 100, new Poe2Gems.Effect(600, "SupportTestPlayer", 0x51A2B3C5, null, null),
        [new Poe2Gems.Level(1, 19917, [25133], new Poe2Gems.Combat(0, 0, [new(0, 0)], 0, Support: new Poe2Gems.Support()))]);

    // A Witch at (200, 200) with the spell in slot 0 (and the support in its first socket), zombies of 100 life that
    // stand still.
    static InstanceSessionPoe2 InWorld(Poe2Gems.Gem? spell = null, bool supported = false, params (int X, int Y)[] zombies)
    {
        var table = new Poe2Gems([spell ?? Spell(), Support], []);
        int[] gems = supported ? [Poe2Gems.Encode(600, 1, 0), Poe2Gems.EncodeSupport(4100, 1, 0, 0)] : [Poe2Gems.Encode(600, 1, 0)];
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50, Mana: 40, ClassRow: 1,
            Skills: [.. WitchSkills, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(WitchSkills))]);
        var monsters = zombies.Select(z => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(z.X, z.Y, 100, MonsterObjectPoe2.BaseComponents))).ToList();
        var session = new InstanceSessionPoe2(player, monsters: monsters, random: new Random(1), gems: gems, gemTable: table);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] UseAt(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static byte[] UseOn(uint skill, uint target, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF08" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    static byte[] Aim(uint skill, int x, int y) => Convert.FromHexString("01A800" + x.ToString("X8") + y.ToString("X8") + skill.ToString("X8"));

    static readonly byte[] Release = Convert.FromHexString("01AC00");

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    // A bolt: the cast's damage, released two thirds into the cast, straight at the aim.
    static SkillBehaviourPoe2 Bolt(bool held = true) => new((s, cast) =>
    {
        s.LaunchProjectile(new InstanceSessionPoe2.ProjectilePoe2(cast, cast.From, cast.Direction, cast.Start + cast.Seconds * 2 / 3, cast.SpellDamage()));
        return [];
    }) { Held = held };

    [Fact]
    public void A_registered_spell_is_echoed_costs_mana_and_its_projectile_hits_the_first_monster_in_its_way()
    {
        var session = InWorld(null, false, (210, 200), (220, 200));
        session.OverrideSkill("spark", Bolt(held: false));

        var sent = session.Handle(UseAt(SparkId, 30, 0), 0);
        Assert.Equal(["01C8", "01CF"], Ids(sent));                     // the action, then the mana (40 − 5)
        Assert.Equal(35, session.PlayerMana);

        Assert.DoesNotContain("01CD", Ids(session.Tick(0.4)));          // not released yet (0.467 s)
        var landed = session.Tick(0.6);
        Assert.Contains("01CD", Ids(landed));
        Assert.Equal(70, session.MonsterLife(0));                        // 30 lightning
        Assert.Equal(100, session.MonsterLife(1));                       // the bolt stopped at the first
    }

    [Fact]
    public void A_skill_without_a_behaviour_keeps_the_old_path()
    {
        var session = InWorld(null, false, (201, 200));
        // No behaviour for "spark" in the registry (K1 adds it): the gem skill swings as a weapon at the ground.
        if (InstanceSessionPoe2.Skills.Find("spark") is not null) return;
        Assert.Equal(["01C8", "01CF"], Ids(session.Handle(UseAt(SparkId, 1, 0), 0)));
    }

    [Fact]
    public void A_held_skill_repeats_when_its_action_ends_and_stops_on_release()
    {
        var session = InWorld(null, false, (210, 200));
        session.OverrideSkill("spark", Bolt());

        session.Handle(UseAt(SparkId, 10, 0), 0);
        Assert.DoesNotContain("01C8", Ids(session.Tick(0.5)));           // the first cast runs 0.7 s
        Assert.Contains("01C8", Ids(session.Tick(0.71)));                // the next cast, from the hold
        session.Handle(Release, 0.8);
        Assert.DoesNotContain("01C8", Ids(session.Tick(1.5)));
        Assert.Equal(40, session.MonsterLife(0));                        // two bolts of 30
    }

    [Fact]
    public void A_held_target_that_dies_goes_on_at_the_ground_where_it_fell()
    {
        var session = InWorld(null, false, (210, 200));
        session.OverrideSkill("spark", Bolt());
        uint zombie = session.MonsterId(0);

        session.Handle(UseOn(SparkId, zombie, 210, 200), 0);
        for (double t = 0.1; t < 4; t += 0.1) session.Tick(t);
        Assert.Equal(0, session.MonsterLife(0));                         // four bolts
        Assert.Contains("01C8", Ids(session.Tick(4.3)));                 // still casting while held
    }

    [Fact]
    public void A_cooldown_refuses_a_use_until_it_recharges_and_stored_uses_recharge_one_at_a_time()
    {
        var session = InWorld(Spell(cooldownMs: 2000, uses: 2), false);
        session.OverrideSkill("spark", Bolt(held: false));

        Assert.NotEmpty(session.Handle(UseAt(SparkId, 10, 0), 0));
        Assert.NotEmpty(session.Handle(UseAt(SparkId, 10, 0), 0.8));
        Assert.Empty(session.Handle(UseAt(SparkId, 10, 0), 1.6));       // both uses spent
        Assert.Equal(2.0, session.CooldownEnds(SparkId));
        Assert.NotEmpty(session.Handle(UseAt(SparkId, 10, 0), 2.1));     // the first came back at 2 s
        Assert.Empty(session.Handle(UseAt(SparkId, 10, 0), 3.0));       // the second comes back at 4 s
    }

    [Fact]
    public void An_area_hit_lands_on_the_monsters_in_its_radius_at_its_time()
    {
        var session = InWorld(null, false, (212, 200), (214, 200), (230, 200));
        session.OverrideSkill("spark", new SkillBehaviourPoe2((s, cast) =>
        {
            var c = cast.AimCell;
            s.AreaHit(cast, cast.Start + cast.Seconds, (c.X, c.Y), 1, (25, 25));
            return [];
        }));

        session.Handle(UseAt(SparkId, 13, 0), 0);
        session.Tick(0.69);
        Assert.Equal(100, session.MonsterLife(0));
        session.Tick(0.7);
        Assert.Equal((75, 75, 100), (session.MonsterLife(0), session.MonsterLife(1), session.MonsterLife(2)));   // radius 1 + 2 slack
    }

    [Fact]
    public void Chains_jump_to_the_nearest_other_monster()
    {
        var session = InWorld(null, false, (210, 200), (210, 215), (260, 260));
        session.OverrideSkill("spark", new SkillBehaviourPoe2((s, cast) =>
        {
            s.LaunchProjectile(new InstanceSessionPoe2.ProjectilePoe2(cast, cast.From, cast.Direction, cast.Start, (10, 10), Chains: 1, ChainRange: 20));
            return [];
        }) { Held = false });

        session.Handle(UseAt(SparkId, 10, 0), 0);
        session.Tick(0.5);
        Assert.Equal((90, 90, 100), (session.MonsterLife(0), session.MonsterLife(1), session.MonsterLife(2)));
    }

    [Fact]
    public void A_buff_on_a_monster_is_sent_and_ends_on_time()
    {
        var session = InWorld(null, false, (210, 200));
        session.Buffs = new Poe2Buffs([new Poe2Buffs.Buff("chilled", 1, false, 3, 1, true, ["action_speed_+%_final_from_chill"])]);
        uint zombie = session.MonsterId(0);
        session.OverrideSkill("spark", new SkillBehaviourPoe2((s, cast) => s.ApplyBuff(zombie, "chilled", 2, cast.Now, cast.SkillId, values: [-30])) { Held = false });

        var sent = session.Handle(UseAt(SparkId, 10, 0), 0);
        var add = Assert.Single(sent, m => Convert.ToHexString(m, 0, 2) == "01EB");
        Assert.Equal(InstanceBuffsPoe2.AddBuff(zombie, 1, 1, Player, 0, seconds: 2, skillId: GameServer.Core.Protocol.Poe2Build.Is100 ? 0x86000000u : SparkId, values: [-30], extra: 0), add);
        Assert.Equal(["chilled"], session.BuffsOn(zombie));

        Assert.DoesNotContain("01EC", Ids(session.Tick(1.9)));
        Assert.Equal(["01EC"], Ids(session.Tick(2.0)).Where(i => i == "01EC"));
        Assert.Empty(session.BuffsOn(zombie));
    }

    [Fact]
    public void Damage_over_time_ticks_quietly_until_its_end()
    {
        var session = InWorld(null, false, (210, 200));
        session.OverrideSkill("spark", new SkillBehaviourPoe2((s, cast) => { s.DamageOverTime(0, 20, 2, cast.Now); return []; }) { Held = false });

        session.Handle(UseAt(SparkId, 10, 0), 0);
        var first = session.Tick(0.25);
        Assert.Equal(["01CF"], Ids(first));                               // no action hit
        for (double t = 0.5; t <= 2.01; t += 0.25) session.Tick(t);
        Assert.Equal(60, session.MonsterLife(0));                        // 20 a second for 2 s
    }

    [Fact]
    public void A_support_behaviour_changes_the_cast_and_the_hits()
    {
        var session = InWorld(null, true, (210, 200));
        session.OverrideSkill("spark", Bolt(held: false));
        int hits = 0;
        session.OverrideSupport("SupportTestPlayer", new SupportBehaviourPoe2
        {
            Cast = (cast, gem, level) => cast with { DamageMore = 2 },
            Damage = (cast, monster, damage) => damage + 1,
            Hit = (s, cast, monster, damage, now) => { hits++; return []; },
        });

        session.Handle(UseAt(SparkId, 10, 0), 0);
        session.Tick(0.6);
        Assert.Equal(100 - 61, session.MonsterLife(0));                  // 30 × 2 + 1
        Assert.Equal(1, hits);
    }

    [Fact]
    public void A_move_keeps_a_spell_usable_while_moving_and_a_reaim_steers_the_hold()
    {
        var session = InWorld(null, false, (200, 215));
        var aims = new List<(int, int)>();
        session.OverrideSkill("spark", Bolt() with { ReAim = (s, cast) => { aims.Add(cast.Aim); return []; } });

        session.Handle(UseAt(SparkId, 10, 0), 0);
        session.Handle(Aim(SparkId, 0, 15), 0.3);
        Assert.Equal([(0, 15)], aims);
        session.Handle(Convert.FromHexString("006300000000000000000000"), 0.4);   // not a move this test knows: ignored
        session.Tick(0.71);                                              // the next cast goes at the new aim
        session.Tick(1.3);
        Assert.Equal(70, session.MonsterLife(0));
    }

    [Fact]
    public void The_registry_refuses_a_key_twice_and_the_built_one_has_no_duplicates()
    {
        var r = new SkillRegistryPoe2().Add("spark", Bolt());
        Assert.Throws<InvalidOperationException>(() => r.Add("spark", Bolt()));
        Assert.NotNull(InstanceSessionPoe2.Skills);                      // building it threw nothing
    }

    [Fact]
    public void The_add_buff_message_has_the_selected_builds_layout()
    {
        byte[] m = InstanceBuffsPoe2.AddBuff(0x1001, 7, 91, 0x1000, 0, seconds: 4, stacks: 3, skillId: 0x112, values: [25], extra: 0);
        Assert.Equal(0x01EB, BinaryPrimitives.ReadUInt16BigEndian(m));
        // header (11), instance 7, row 91, source 0x1000, skill 0, flags bit1|bit2|bit3
        int extra = Poe2Build.Is100 ? 2 : 0;
        Assert.Equal("0007" + "005B" + "00001000" + "0000" + (Poe2Build.Is100 ? "0000" : "") + "000E", Convert.ToHexString(m, 13, 12 + extra));
        Assert.Equal(BitConverter.SingleToUInt32Bits(4f), BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(25 + extra)));
        Assert.Equal("0003" + "0000" + "00000112" + "00" + "0000" + "00000019" + "00000000", Convert.ToHexString(m, 29 + extra, m.Length - 29 - extra));
        Assert.Equal("01EC" + "00001001" + "00000000" + "00" + "0000" + "0007", Convert.ToHexString(InstanceBuffsPoe2.RemoveBuff(0x1001, 7)));
    }

    [Fact]
    public void Gems_json_engine_fields_load()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gems-engine-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"skills":[{"id":"Metadata/Items/Gems/SkillGemSpark","row":600,"name":"Spark","hash":1,"skillGemsRow":36,"gemEffectsRow":36,
              "colour":3,"kind":"skill","gemType":0,"minLevel":1,"strength":0,"dexterity":0,"intelligence":100,"tags":[],
              "effect":{"row":36,"id":"SparkPlayer","hash":2,"activeSkill":"spark","skillName":"Spark","minion":false,"castMs":700,
                "types":["Spell","Projectile"],"weapon":null,"sets":[{"id":"SparkPlayer","flags":["base_is_projectile"],"stats":{"base_skill_effect_duration":2000}}]},
              "tier":1,
              "levels":[[1,981,[1027],{"attackMs":0,"reach":0,"hits":[[0,0]],"mana":5,"cooldownMs":3000,"uses":2,"spirit":0,
                "sets":[{"set":0,"stats":{"base_number_of_projectiles":4},"damage":{"lightning":[1,10]},"dot":{"fire":60},"multiplier":-2500}]}]]}],
             "uncut":[],"starting":[]}
            """);
        try
        {
            var gem = Poe2Gems.Load(path).FindRow(600)!;
            Assert.Equal((700, true, false), (gem.Effect.CastMs, gem.Effect.Is("Spell"), gem.Effect.Is("Attack")));
            Assert.Equal(2000, gem.Effect.Sets![0].Stats["base_skill_effect_duration"]);
            var c = gem.At(1)!.Combat!;
            Assert.Equal((3000, 2), (c.CooldownMs, c.Uses));
            var set = Assert.Single(c.Sets!);
            Assert.Equal((4, (1, 10), 60, -2500), (set.Stats["base_number_of_projectiles"], set.Damage["lightning"], set.Dot["fire"], set.Multiplier));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_radius_stat_is_in_cells_and_the_supports_area_scales_it()
    {
        var effect = new Poe2Gems.Effect(29, "IceNovaPlayer", 1, "ice_nova", "Ice Nova",
            Sets: [new Poe2Gems.StatSet("IceNovaPlayer", [], new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 32 })]);
        var cast = new SkillCastPoe2(SparkId, "ice_nova", new GrantedSkillPoe2(SparkId, 0, 0), null, 1, effect, null, [], null, 0, null, null,
            (0, 0), (1, 0), 0, 0, 0.7);
        // 0.92 cells a radius unit (InstanceSessionPoe2.AreaCells: 10 units a metre, a cell 250/23 world units).
        Assert.Equal(32 * 0.92, cast.RadiusCells(), 3);
        Assert.Equal(48 * 0.92, (cast with { AreaMore = 1.5 }).RadiusCells(), 3);
    }

    // One convention for every skill radius (skills merge): 10 units a metre, a cell 250/23 world units.
    [Fact]
    public void Area_radius_units_are_0_92_cells()
    {
        Assert.Equal(0.92, InstanceSessionPoe2.CellsPerAreaUnit, 3);
        Assert.Equal(9.2, InstanceSessionPoe2.AreaCells(10), 3);
        Assert.Equal(InstanceSessionPoe2.CellsPerAreaUnit, InstanceSessionPoe2.CellsPerRadiusUnit, 6);   // K1's alias
    }

    // A stat with both a constant and a per-level value adds them (Frost Bomb's radius had 0 at level 1 from the level's
    // value alone).
    [Fact]
    public void A_stat_adds_the_sets_constant_and_the_levels_value()
    {
        var effect = new Poe2Gems.Effect(29, "FrostBombPlayer", 1, "frost_bomb", "Frost Bomb",
            Sets: [new Poe2Gems.StatSet("FrostBombPlayer", [], new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 20 })]);
        var level = new Poe2Gems.Combat(0, 0, [], Sets: [new Poe2Gems.LevelSet(0, new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 0 },
            new Dictionary<string, (int, int)>(), new Dictionary<string, int>())]);
        var cast = new SkillCastPoe2(SparkId, "frost_bomb", new GrantedSkillPoe2(SparkId, 0, 0), null, 1, effect, level, [], null, 0, null, null,
            (0, 0), (1, 0), 0, 0, 0.7);
        Assert.Equal(20, cast.Stat("active_skill_base_area_of_effect_radius"));
        Assert.Equal(7, cast.Stat("missing", fallback: 7));
    }

    [Fact]
    public void Action_seconds_come_from_the_cast_time_or_the_weapon_and_attack_speed()
    {
        var spell = Spell().Effect;
        Assert.Equal(0.7, InstanceSessionPoe2.ActionSeconds(spell, null, new AttackPoe2(1, 2, 606, 8)), 3);
        var attack = new Poe2Gems.Effect(1, "X", 1, "x", "X", Types: ["Attack"]);
        Assert.Equal(1.2, InstanceSessionPoe2.ActionSeconds(attack, new Poe2Gems.Combat(200, 0, [], AttackSpeed: 0), new AttackPoe2(1, 2, 1000, 8)), 3);
        Assert.Equal(0.8, InstanceSessionPoe2.ActionSeconds(attack, new Poe2Gems.Combat(0, 0, [], AttackSpeed: 25), new AttackPoe2(1, 2, 1000, 8)), 3);
    }
}
