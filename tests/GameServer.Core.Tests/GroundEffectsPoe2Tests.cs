using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Ground effects (PORTING-POE2.md, wave 81): the table, the object's creation blob, the grounds' damage over
/// time, buffs and ailments on the player and the monsters, their end, and the spells' and bosses' grounds.</summary>
public class GroundEffectsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));

    // As ground_effects.py writes them (rows of build 26744644): IgnitedGround, ChilledGround, CausticCloud, ShockedGround
    // and a few of their art rows.
    const string Json = """
        {"types":[
        {"row":0,"id":"IgnitedGround","buff":180,"buff2":null},
        {"row":1,"id":"ChilledGround","buff":182,"buff2":null},
        {"row":2,"id":"CausticCloud","buff":480,"buff2":null},
        {"row":7,"id":"ShockedGround","buff":245,"buff2":null}
        ],
        "effects":[
        {"row":0,"type":0,"variation":0,"version":1,"artRadius":0.0,"ao":["Metadata/Effects/Spells/ground_effects/fire/fire1.ao"],"loop":"loop","end":"fadeout"},
        {"row":1,"type":0,"variation":0,"version":2,"artRadius":175.0,"ao":["Metadata/Effects/Spells/grd_Zones/grd_Burning01.ao"],"loop":"loop","end":"fadeout"},
        {"row":72,"type":1,"variation":0,"version":2,"artRadius":185.0,"ao":["Metadata/Effects/Spells/grd_Zones/grd_Chilled01.ao"],"loop":"loop","end":"fadeout"},
        {"row":155,"type":2,"variation":0,"version":2,"artRadius":225.0,"ao":["Metadata/Effects/Spells/ground_effects_v3/caustic/acidic_ground.ao"],"loop":"loop","end":"fadeout"},
        {"row":174,"type":2,"variation":1000,"version":2,"artRadius":180.0,"ao":["Metadata/Effects/Spells/monsters_effects/Act1_FOUR/MudBurrower/acidic_ground.ao"],"loop":"loop","end":"fadeout"}
        ]}
        """;

    static readonly Poe2GroundEffects Table = Poe2GroundEffects.Parse(Json);

    static readonly Poe2Buffs BuffTable = new([
        new Poe2Buffs.Buff("ignited_ground", 180, false, null, 0, false, []),
        new Poe2Buffs.Buff("chilled_ground", 182, false, null, 0, false, []),
        new Poe2Buffs.Buff("caustic_cloud", 480, false, null, 0, false, ["base_chaos_damage_taken_per_minute", "is_in_caustic_cloud"]),
        new Poe2Buffs.Buff("chilled", 1, false, null, 1, true, ["action_speed_+%_final_from_chill"]),
    ]);

    static bool Is(byte[] m, ushort id) => m[0] == id >> 8 && m[1] == (id & 0xff);
    static bool IsPlayerLife(byte[] m) => m[0] == 0x01 && m[1] == 0xcf && m[2] == 0 && m[3] == 0 && m[4] == 0x10 && m[5] == 0;

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.05)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += step) sent.AddRange(s.Tick(t));
        return sent;
    }

    internal static InstanceSessionPoe2 Player(bool objects = false, params (int X, int Y)[] monsters)
    {
        var list = monsters.Select(m => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(m.X, m.Y, 1000, MonsterObjectPoe2.BaseComponents))).ToList();
        var s = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Skills: WarriorSkills),
            monsters: list, random: new Random(1))
        { GroundEffectTable = Table, Buffs = BuffTable, GroundEffectsEnabled = true, GroundObjects = objects };
        s.Handle(AreaGenerated, 0);
        return s;
    }

    public class Table_
    {
        [Fact]
        public void The_art_is_the_kinds_PoE2_row_of_the_variation_else_its_variation_0()
        {
            Assert.Equal(1, Table.Art("IgnitedGround")!.Row);                    // version 2 before the old art
            Assert.Equal(174, Table.Art("CausticCloud", 1000)!.Row);              // CGEMudBurrowerVomit's acidic ground
            Assert.Equal(155, Table.Art("CausticCloud", 1234)!.Row);              // no such variation: the kind's own
            Assert.Null(Table.Art("Unknown"));
            Assert.Equal(480, Table.Type("CausticCloud")!.Buff);
        }

        [Fact]
        public void A_skills_art_stat_names_the_kind_and_variation()
        {
            Assert.Equal(("CausticCloud", 1000), Poe2GroundEffects.FromStats(new Dictionary<string, int>
                { ["active_skill_base_area_of_effect_radius"] = 15, ["ground_caustic_art_variation"] = 1000 }));
            Assert.Equal(("Vortex", 1010), Poe2GroundEffects.FromStats(new Dictionary<string, int> { ["ground_maelstrom_art_variation"] = 1010 }));
            Assert.Equal(("IgnitedGround", 1017), Poe2GroundEffects.FromStats(new Dictionary<string, int> { ["ground_fire_art_variation"] = 1017 }));
            Assert.Null(Poe2GroundEffects.FromStats(new Dictionary<string, int> { ["base_skill_effect_duration"] = 1000 }));
        }

        [Fact]
        public void A_kinds_damage_types_come_from_its_buffs_stats_and_its_ailment_from_the_kind()
        {
            var (caustic, none) = Poe2GroundEffects.Behaviour("CausticCloud", ["base_chaos_damage_taken_per_minute", "is_in_caustic_cloud"]);
            Assert.Equal([Poe2DamageType.Chaos], caustic);
            Assert.Equal(GroundAilment.None, none);
            Assert.Equal([Poe2DamageType.Fire], Poe2GroundEffects.Behaviour("IgnitedGround", []).Damage);
            Assert.Equal(GroundAilment.Ignite, Poe2GroundEffects.Behaviour("IgnitedGround", []).Ailment);
            Assert.Equal(GroundAilment.Chill, Poe2GroundEffects.Behaviour("ChilledGround", []).Ailment);
            Assert.Empty(Poe2GroundEffects.Behaviour("ChilledGround", []).Damage);
            Assert.Equal([Poe2DamageType.Cold], Poe2GroundEffects.Behaviour("Vortex", null).Damage);   // no buff table
        }

        [Fact]
        public void The_generators_file_loads_when_it_is_there()
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !File.Exists(Path.Combine(root.FullName, "GameServer.slnx"))) root = root.Parent;
            var path = Path.Combine(root?.FullName ?? Directory.GetCurrentDirectory(), "data", "poe2", "ground-effects.json");
            if (!File.Exists(path)) return;   // data/ not generated on this machine
            var t = Poe2GroundEffects.Load(path);
            Assert.Equal("IgnitedGround", t.TypeAt(0)!.Id);
            // The rows move between client builds (174 and 313 on build 26744644, 193 for the cloud on 1.0).
            Assert.True(t.Art("CausticCloud", 1000)!.Row > 0);
            Assert.True(t.Art("Vortex", 1010)!.Row > 0);
        }
    }

    [Fact]
    public void The_objects_blob_is_its_five_components()
    {
        var o = new GroundEffectObjectPoe2(10, 20, 174, 13.8, 10f, "a.ao", Team: 1);
        Assert.Equal(Convert.FromHexString(
            "0200" +                                          // flags (wake zone), no base data
            "0A000000" + "14000000" + "00000000" + "0100" + "000000" +   // Positioned
            "01" + "04000000" + "61002E0061006F00" +          // Animated: the .ao
            "AE00" + "41" + "00002041" + "0E" + "00" + "00000000" +      // GroundEffect: row 174, flags, 10 s, radius 14, animation 0 at 0
            "0000" +                                          // Buffs
            "00"), o.Blob());                                 // tasks
        Assert.Equal(["Positioned", "BaseEvents", "Animated", "GroundEffect", "Buffs"], GroundEffectObjectPoe2.Components);
        Assert.Equal(255, new GroundEffectObjectPoe2(0, 0, 1, 900, 1).RadiusByte);
        Assert.Equal(1, new GroundEffectObjectPoe2(0, 0, 1, 0.2, 1).RadiusByte);
    }

    [Fact]
    public void A_monsters_ground_burns_the_player_in_it_with_its_buff_until_it_ends()
    {
        var s = Player(objects: true);
        var laid = s.LayGround(new GroundSpecPoe2("CausticCloud", 1000, (200, 200), 10, 2, Hostile: true, PerSecond: 8, Key: "test"), 0);

        var create = Assert.Single(laid);
        Assert.True(Is(create, 0x2f7));
        uint id = (uint)(create[2] << 24 | create[3] << 16 | create[4] << 8 | create[5]);
        Assert.Equal(InstanceEntities.ObjectTypeHash(GroundEffectObjectPoe2.TypePath),
            (uint)(create[13] << 24 | create[14] << 16 | create[15] << 8 | create[16]));

        var sent = Run(s, 0.05, 1.0);
        Assert.Contains(sent, m => Is(m, 0x1eb));                              // caustic_cloud on the player
        Assert.Equal(["caustic_cloud"], s.GroundBuffsOnPlayer);
        Assert.InRange(s.PlayerLife, 91, 93);                                  // 8 a second for 1 s
        Assert.Contains(sent, IsPlayerLife);

        sent = Run(s, 1.05, 3.5);
        Assert.Empty(s.GroundEffectsNow);
        Assert.Empty(s.GroundBuffsOnPlayer);
        Assert.Contains(sent, m => Is(m, 0x1ec));                              // the buff off
        Assert.Contains(sent, m => Is(m, 0x2fa) && (uint)(m[2] << 24 | m[3] << 16 | m[4] << 8 | m[5]) == id);
        Assert.InRange(s.PlayerLife, 84, 86);                                  // 8 a second up to its last tick, no more
    }

    [Fact]
    public void A_player_out_of_the_ground_takes_nothing_and_no_object_goes_out_without_the_switch()
    {
        var s = Player();
        Assert.Empty(s.LayGround(new GroundSpecPoe2("CausticCloud", 0, (230, 200), 10, 2, Hostile: true, PerSecond: 50), 0));
        Run(s, 0.05, 2);
        Assert.Equal(100, s.PlayerLife);
        Assert.Empty(s.GroundBuffsOnPlayer);
    }

    [Fact]
    public void Grounds_of_one_kind_do_not_stack_and_a_key_keeps_its_limit()
    {
        var s = Player();
        s.LayGround(new GroundSpecPoe2("CausticCloud", 0, (200, 200), 10, 5, Hostile: true, PerSecond: 8, Key: "a", Limit: 2), 0);
        s.LayGround(new GroundSpecPoe2("CausticCloud", 0, (201, 200), 10, 5, Hostile: true, PerSecond: 8, Key: "a", Limit: 2), 0);
        s.LayGround(new GroundSpecPoe2("CausticCloud", 0, (202, 200), 10, 5, Hostile: true, PerSecond: 8, Key: "a", Limit: 2), 0);
        Assert.Equal(2, s.GroundEffectsNow.Count);
        Assert.Equal([201.0, 202.0], s.GroundEffectsNow.Select(g => g.Centre.X));

        Run(s, 0.05, 1.0);
        Assert.InRange(s.PlayerLife, 91, 93);                                  // 8 a second, not 16
    }

    [Fact]
    public void The_players_ground_burns_chills_and_shocks_the_monsters_in_it_and_not_the_player()
    {
        var s = Player(false, (205, 200), (240, 200));
        s.LayGround(new GroundSpecPoe2("IgnitedGround", 0, (200, 200), 10, 2, Hostile: false, PerSecond: 20), 0);
        s.LayGround(new GroundSpecPoe2("ChilledGround", 0, (200, 200), 10, 2, Hostile: false), 0);
        s.LayGround(new GroundSpecPoe2("ShockedGround", 0, (200, 200), 10, 2, Hostile: false), 0);

        Run(s, 0.05, 1.0);
        Assert.InRange(s.MonsterLife(0), 975, 985);                            // 20 fire a second
        Assert.Equal(InstanceSessionPoe2.GroundChillSlow, s.MonsterChillSlow(0, 1.0), 3);
        Assert.Equal(1 + InstanceSessionPoe2.GroundShockMore, s.MonsterShockFactor(0, 1.0), 3);
        Assert.Equal(1000, s.MonsterLife(1));
        Assert.Equal(0, s.MonsterChillSlow(1, 1.0));
        Assert.Equal(100, s.PlayerLife);

        Run(s, 1.05, 4);
        Assert.Equal(0, s.MonsterChillSlow(0, 4));                             // it ended, the chill lingered a moment
        int burnt = s.MonsterLife(0);
        Run(s, 4.05, 5);
        Assert.Equal(burnt, s.MonsterLife(0));
    }

    [Fact]
    public void Grounds_are_off_with_the_switch()
    {
        var s = Player(objects: true);
        s.GroundEffectsEnabled = false;
        Assert.Empty(s.LayGround(new GroundSpecPoe2("CausticCloud", 0, (200, 200), 10, 2, Hostile: true, PerSecond: 8), 0));
        Assert.Empty(s.GroundEffectsNow);
    }

    public class Spells
    {
        // Ice Nova at level 1: 2-4 cold round the player, radius 32, and its 8 s of chilled ground.
        static readonly Poe2Gems.Gem IceNova = SpellsPoe2Tests.SpellGem("IceNovaPlayer",
            ["Spell", "Damage", "Area", "Cold", "AreaSpell", "Nova", "Duration", "CreatesGroundEffect"], 700,
            [new("IceNovaPlayer", ["is_area_damage"], new() { ["active_skill_base_area_of_effect_radius"] = 32, ["base_skill_effect_duration"] = 8000 },
                new() { ["spell_minimum_base_cold_damage"] = 2, ["spell_maximum_base_cold_damage"] = 4 })]);

        static byte[] CastAt(int dx, int dy) =>
            Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8"));

        [Fact]
        public void Ice_nova_leaves_chilled_ground_round_the_player_that_chills_the_monsters_in_it()
        {
            Assert.True(InstanceSessionPoe2.SpellGroundHooks.ContainsKey("IceNovaPlayer"));
            var s = SpellsPoe2Tests.InWorld(IceNova, 1000, (215, 200), (300, 200));
            s.GroundEffectTable = Table;
            s.GroundEffectsEnabled = true;
            s.GroundObjects = true;

            var sent = s.Handle(CastAt(20, 0), 0).ToList();
            s.Handle(InstanceCombatPoe2Tests.Release, 0);
            for (double t = 0.033; t <= 1.5; t += 0.033) sent.AddRange(s.Tick(t));

            var g = Assert.Single(s.GroundEffectsNow);
            Assert.Equal("ChilledGround", g.Type);
            Assert.False(g.Hostile);
            Assert.Equal((200.0, 200.0), g.Centre);
            Assert.InRange(g.RadiusCells, 29, 32);                              // 32 units, 0.92 cells a unit, the slack
            Assert.InRange(g.Ends, 8.4, 8.6);                                   // released at 2/3 of 700 ms, 8 s
            Assert.Contains(sent, m => Is(m, 0x2f7));
            Assert.Equal(InstanceSessionPoe2.GroundChillSlow, s.MonsterChillSlow(0, 1.5), 3);
            Assert.Equal(0, s.MonsterChillSlow(1, 1.5));
        }
    }

    public class Bosses
    {
        const string Devourer = "Metadata/Monsters/MudBurrower/MudBurrowerHeadBoss";
        static readonly Poe2Monsters.LevelStats Level3 = new(3, 30, 10, 10, 0, 0, 0);

        // The Devourer as bosses.py writes him (three skills): his bite, the goop spray and the vomit ground skill.
        const string BossJson = """
            {"bosses": [
             {"id":"Metadata/Monsters/MudBurrower/MudBurrowerHeadBoss","row":500,"name":"The Devourer","areas":[{"area":"G1_3","level":3}],
              "killFlag":null,"bar":true,"lifeMultiplier":100,"damageMultiplier":100,
              "skills":[
               {"effect":100,"id":"MeleeMudBurrowerBite","active":"melee","castMs":1000,"levels":[[1,500,600]]},
               {"effect":101,"id":"MudBurrowerGoopGT","active":"geometry_spell","castMs":1200,"levels":[[1,510,610]]},
               {"effect":102,"id":"CGEMudBurrowerVomit","active":"monster_cast_ground_effect_location","castMs":1000,"levels":[[1,520,620]],
                "stats":{"active_skill_base_area_of_effect_radius":15,"base_skill_effect_duration":10000,"ground_caustic_art_variation":1000}}
              ]}
            ]}
            """;

        static readonly Poe2Bosses BossTable = Poe2Bosses.Parse(BossJson);

        static readonly Poe2Monsters.Variety DevourerVariety = new(Devourer, 500, [.. MonsterObjectPoe2.BaseComponents],
            Name: "The Devourer", AttackSpeed: 1000, MaximumAttackDistance: 6, MovementSpeed: 0, MaxAgroRange: 60, AttackEffect: 100,
            AttackLevels: [[1, 500, 600]], ContactMs: 600);

        static InstanceSessionPoe2 Fight(BossMovePoe2 move)
        {
            var attack = Poe2Monsters.AttackOf(DevourerVariety, Level3);
            var boss = new Poe2Monster(Devourer, 500, 3, new MonsterObjectPoe2(230, 200, 5000, DevourerVariety.Components,
                Skills: Poe2Bosses.SkillsFor(BossTable.Find(Devourer)!, 3, attack)), DevourerVariety, Level3, attack);
            var s = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
                monsters: [boss], random: new Random(1))
            { BossTable = BossTable, GroundEffectTable = Table, GroundEffectsEnabled = true, GroundObjects = true };
            s.OverrideBoss(Devourer, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [move] }] });
            s.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
            return s;
        }

        [Fact]
        public void A_bosses_ground_skill_lays_its_ground_at_its_aim_at_the_hit_from_its_stats()
        {
            var spec = InstanceSessionPoe2.BossGroundSpec(BossTable.Find(Devourer)!.Skills[2], (10, 20), (8, 12), "k")!;
            Assert.Equal(("CausticCloud", 1000), (spec.Type, spec.Variation));
            Assert.Equal(InstanceSessionPoe2.AreaCells(15), spec.RadiusCells, 3);
            Assert.Equal(10, spec.Seconds);
            Assert.Equal(10 * InstanceSessionPoe2.BossGroundDotOfHit, spec.PerSecond);
            Assert.True(spec.Hostile);
            Assert.Null(InstanceSessionPoe2.BossGroundSpec(BossTable.Find(Devourer)!.Skills[1], (0, 0), (1, 1), "k"));

            var s = Fight(BossMovePoe2.Circle("CGEMudBurrowerVomit", radiusCells: 4, delaySeconds: 0.5, cooldown: 100));
            var sent = Run(s, 0, 0.4);
            Assert.Empty(s.GroundEffectsNow);                                   // not before the hit
            sent.AddRange(Run(s, 0.45, 2));
            var g = Assert.Single(s.GroundEffectsNow);
            Assert.Equal(("CausticCloud", true, (200.0, 200.0)), (g.Type, g.Hostile, g.Centre));
            Assert.Contains(sent, m => Is(m, 0x2f7) && (uint)(m[13] << 24 | m[14] << 16 | m[15] << 8 | m[16]) == InstanceEntities.ObjectTypeHash(GroundEffectObjectPoe2.TypePath));
            Assert.Equal(["ground:CausticCloud"], s.GroundBuffsOnPlayer);       // no buff table: kept on the server only
        }

        [Fact]
        public void A_scripted_move_with_a_ground_companion_leaves_the_bosses_ground_skill()
        {
            Assert.Equal("CGEMudBurrowerVomit", InstanceSessionPoe2.BossGroundCompanions["MudBurrowerGoopGT"]);
            var s = Fight(BossMovePoe2.Cone("MudBurrowerGoopGT", rangeCells: 45, halfAngle: 60, delaySeconds: 0.5, cooldown: 100));
            Run(s, 0, 2);
            var g = Assert.Single(s.GroundEffectsNow);
            Assert.Equal("CausticCloud", g.Type);
            int life = s.PlayerLife;
            Run(s, 2.05, 4);
            Assert.True(s.PlayerLife < life);                                   // its damage over time
        }

        [Fact]
        public void A_move_without_ground_leaves_none()
        {
            var s = Fight(BossMovePoe2.Circle("MeleeMudBurrowerBite", radiusCells: 4, delaySeconds: 0.5, cooldown: 100));
            Run(s, 0, 2);
            Assert.Empty(s.GroundEffectsNow);
        }
    }
}
