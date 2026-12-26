using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// The client's projectile count and the monster projectiles' flight (PORTING-POE2.md, "Projectile count and monster
/// projectile flight"). The count vectors come from the client's own code (Steam build 26744644) run under an emulator:
/// scripts/re/poe2/projectile_count_vectors.py (the calculator 0x142338b80, the additional projectiles 0x141b1b230, the
/// volley's count 0x141b1b390, each fed its stats through hooks on the stat lookups).
/// </summary>
public class ProjectileCountPoe2Tests
{
    // "name=value,name=value" (theory data that serializes).
    static Func<string, int> Parse(string stats) =>
        Table([.. stats.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=')).Select(p => (p[0], int.Parse(p[1])))]);

    static Func<string, int> Table(params (string Name, int Value)[] stats)
    {
        var d = stats.ToDictionary(s => s.Name, s => s.Value);
        return n => d.TryGetValue(n, out int v) ? v : 0;
    }

    // ---- the client's numbers (projectile_count_vectors.py) -------------------------------------------------------

    public static TheoryData<string, int> CalculatorVectors => new()
    {
        { "", 0 },
        { "number_of_additional_projectiles=2", 2 },
        { "number_of_additional_projectiles=20,base_number_of_projectiles_in_spiral_nova=5", 24 },
        { "casting_spell=1,spells_number_of_additional_projectiles=3,attacks_number_of_additional_projectiles=7", 3 },
        { "skill_is_attack=1,attacks_number_of_additional_projectiles=7,spells_number_of_additional_projectiles=3,skill_is_melee_skill=1,melee_attacks_number_of_additional_projectiles=2", 9 },
        { "casting_spell=1,skill_is_projectile_skill=1,spell_projectile_skills_fire_X_additional_projectiles_in_a_circle=4,additional_1_projectile=1,number_of_additional_projectiles=1", 6 },
        { "last_movement_skill_index=534,number_of_additional_projectiles_if_last_movement_skill_was_retreating_throw=2,number_of_times_have_been_hit_recently=1,number_of_additional_projectiles_if_you_have_been_hit_recently=1", 3 },
    };

    [Theory]
    [MemberData(nameof(CalculatorVectors))]
    public void Unscaled_additional_projectiles_as_the_clients_calculator(string stats, int expected) =>
        Assert.Equal(expected, Poe2ProjectileCount.UnscaledAdditionalProjectiles(Parse(stats)));

    public static TheoryData<string, int, int> CountVectors => new()
    {
        { "", 1, 0 },
        { "virtual_base_number_of_projectiles=1", 1, 1 },
        { "virtual_base_number_of_projectiles=1,unscaled_number_of_additional_projectiles=20", 1, 21 },
        { "virtual_base_number_of_projectiles=3,unscaled_number_of_additional_projectiles=2,object_innate_minimum_number_of_projectiles_to_fire_is_1=1", 1, 5 },
        { "virtual_base_number_of_projectiles=3,unscaled_number_of_additional_projectiles=2,combined_projectile_count_+permyriad_final=-5000", 1, 2 },
        { "virtual_base_number_of_projectiles=3,unscaled_number_of_additional_projectiles=2,combined_projectile_count_+permyriad_final=3333", 2, 6 },
        { "virtual_base_number_of_projectiles=5,unscaled_number_of_additional_projectiles=4,modifiers_to_projectile_count_do_not_apply=1", 1, 5 },
        { "virtual_base_number_of_projectiles=5,unscaled_number_of_additional_projectiles=4,number_of_projectiles_does_not_get_modified=1", 1, 5 },
        { "virtual_base_number_of_projectiles=5,unscaled_number_of_additional_projectiles=4,virtual_maximum_number_of_projectiles=6", 1, 6 },
        { "virtual_base_number_of_projectiles=0,object_innate_minimum_number_of_projectiles_to_fire_is_1=1,virtual_maximum_number_of_projectiles=3", 2, 1 },
        { "skill_projectiles_are_arrows=1,base_number_of_arrows=1,virtual_base_number_of_projectiles=1,unscaled_number_of_additional_arrows=2,unscaled_number_of_additional_projectiles=9", 0, 4 },
        { "skill_projectiles_are_arrows=1,base_number_of_arrows=1,virtual_base_number_of_projectiles=1,unscaled_number_of_additional_arrows=2,unscaled_number_of_additional_projectiles=9", 1, 10 },
        { "virtual_base_number_of_projectiles=2,unscaled_number_of_additional_projectiles=-5", 2, 0 },
    };

    [Theory]
    [MemberData(nameof(CountVectors))]
    public void The_volleys_count_as_the_clients(string stats, int kind, int expected) =>
        Assert.Equal(expected, Poe2ProjectileCount.Count(Parse(stats), (Poe2ProjectileCount.ActionKind)kind));

    public static TheoryData<string, int, int, bool, int, int> AdditionalVectors => new()
    {
        { "unscaled_number_of_additional_projectiles=2", 2, 3, true, 0, 5 },
        { "unscaled_number_of_additional_projectiles=2,modifiers_to_projectile_count_do_not_apply=1", 2, 3, true, 0, 3 },
        { "unscaled_number_of_additional_projectiles=2,modifiers_to_projectile_count_do_not_apply=1", 2, 3, true, 50, 4 },
        { "unscaled_number_of_additional_projectiles=2", 2, 3, false, 0, 3 },
        { "unscaled_number_of_additional_projectiles=2", 2, 3, false, 25, 3 },
        { "unscaled_number_of_additional_projectiles=1,combined_projectile_count_+permyriad_final=2500", 1, 7, true, 30, 13 },
    };

    [Theory]
    [MemberData(nameof(AdditionalVectors))]
    public void The_additional_projectiles_as_the_clients(string stats, int kind, int baseCount, bool apply, int extraPercent, int expected) =>
        Assert.Equal(expected, Poe2ProjectileCount.Scaled(Parse(stats), (Poe2ProjectileCount.ActionKind)kind, baseCount, apply, extraPercent));

    [Fact]
    public void The_override_wins_and_a_single_mortar_fires_one()
    {
        var stat = Table(("virtual_base_number_of_projectiles", 1), ("unscaled_number_of_additional_projectiles", 4));
        Assert.Equal(5, Poe2ProjectileCount.Volley(stat, Poe2ProjectileCount.ActionKind.Spell));
        Assert.Equal(1, Poe2ProjectileCount.Volley(stat, Poe2ProjectileCount.ActionKind.Spell, mortarSingle: true));
        Assert.Equal(13, Poe2ProjectileCount.Volley(Table(("number_of_projectiles_override", 13)), Poe2ProjectileCount.ActionKind.Spell, mortarSingle: true));
    }

    [Fact]
    public void A_skills_types_become_the_flags_the_calculator_reads()
    {
        var stats = new Dictionary<string, int> { ["spells_number_of_additional_projectiles"] = 2, ["attacks_number_of_additional_projectiles"] = 5 };
        Assert.Equal(2, Poe2ProjectileCount.UnscaledAdditionalProjectiles(Poe2ProjectileCount.Stats(stats, null, ["Spell", "Projectile"])));
        Assert.Equal(5, Poe2ProjectileCount.UnscaledAdditionalProjectiles(Poe2ProjectileCount.Stats(stats, null, ["Attack", "Projectile"])));
        Assert.Equal(Poe2ProjectileCount.ActionKind.Attack, Poe2ProjectileCount.KindOf(["Spell", "Attack"]));   // type 1 first
        Assert.Equal(Poe2ProjectileCount.ActionKind.Other, Poe2ProjectileCount.KindOf(["Projectile"]));
    }

    // ---- the records -------------------------------------------------------------------------------------------

    [Fact]
    public void A_monster_skills_record_carries_its_additional_projectiles()
    {
        // MMSFungusBehemothProjectile: number_of_additional_projectiles 2, base_is_projectile: three shells.
        var stats = new Dictionary<string, int> { ["projectile_spread_radius"] = 15, ["number_of_additional_projectiles"] = 2 };
        var record = Poe2SkillRecordStats.For("monster_mortar", stats, ["is_area_damage", "base_is_projectile"], skillId: 1079,
            types: ["Spell", "Projectile"]);

        Assert.Contains((Poe2SkillStatKeys.ByName["unscaled_number_of_additional_projectiles"], 2), record);
        Assert.Contains((Poe2SkillStatKeys.ByName["virtual_base_number_of_projectiles"], 1), record);
        var view = Poe2ProjectileCount.RecordView(Poe2ProjectileCount.Stats(stats, ["base_is_projectile"], ["Spell"]), innateMinimum: false);
        Assert.Equal(3, Poe2ProjectileCount.Volley(view, Poe2ProjectileCount.ActionKind.Spell));
        // None: nothing added (the record as before).
        Assert.DoesNotContain(Poe2SkillRecordStats.For("monster_mortar", new Dictionary<string, int>(), ["base_is_projectile"]),
            s => s.Key == Poe2SkillStatKeys.ByName["unscaled_number_of_additional_projectiles"]);
    }

    [Fact]
    public void A_players_projectile_gem_record_carries_the_count_its_supports_give()
    {
        var stats = new Dictionary<string, int> { ["base_number_of_projectiles"] = 3, ["fixed_projectile_spread"] = 30 };
        var record = Poe2SkillRecordStats.PlayerProjectileStats(stats, ["base_is_projectile"], ["Spell", "Projectile"], supportAdditional: 2);

        uint K(string n) => Poe2SkillStatKeys.ByName[n];
        Assert.Contains((K("skill_fires_projectiles"), 1), record);
        Assert.Contains((K("virtual_base_number_of_projectiles"), 3), record);
        Assert.Contains((K("unscaled_number_of_additional_projectiles"), 2), record);
        Assert.Contains((K("fixed_projectile_spread"), 30), record);
        if (GameServer.Core.Protocol.Poe2Build.Is100)
            Assert.Contains((GameServer.Core.Protocol.Poe2Build.Stat(0x2ed), 5), record);
        Assert.Empty(Poe2SkillRecordStats.PlayerProjectileStats(stats, [], ["Spell"], 2));     // not a projectile skill
    }

    // ---- the monster volley ------------------------------------------------------------------------------------

    static Poe2MonsterVolley Volley(int additional, bool useTarget, params (string, int)[] more)
    {
        var stats = more.ToDictionary(s => s.Item1, s => s.Item2);
        if (additional != 0) stats["number_of_additional_projectiles"] = additional;
        return Poe2MonsterVolley.Of(stats, ["base_is_projectile"], ["Spell", "Projectile"], 2250, 2, useTarget)!;
    }

    [Fact]
    public void A_volley_fans_its_projectiles_each_its_own_clone_over_the_clients_range()
    {
        var volley = Volley(2, useTarget: false);
        Assert.Equal(3, volley.Count);
        Assert.Equal(150f, volley.RangeCells);
        Assert.Equal(2250 * Poe2Projectiles.CellsPerUnit, volley.CellsPerSecond);

        var flights = volley.Fly((220, 200), (200, 200));

        Assert.Equal([2, 3, 4], flights.Select(f => (int)f.CloneIndex));
        // The spawn 30 units ahead of the cell centre: (220.5 × 250/23 − 30) × 0.092 = 217.7.
        Assert.All(flights, f => Assert.Equal((217, 200), f.Start));
        var middle = flights[1];
        Assert.Equal(200, middle.End.Y);
        Assert.InRange(middle.Start.X - middle.End.X, 149, 150);           // 150 cells along the aim
        Assert.InRange((flights[0].End.Y - 200) + (flights[2].End.Y - 200), -1, 1);   // symmetric but for the floor
        Assert.True(flights[0].End.Y != 200 && flights[2].End.Y != 200);    // fanned either side
        Assert.Equal(middle.Seconds, middle.Times[^1], 9);
        Assert.Equal(middle.Cells.Count, middle.Times.Count);
        Assert.True(middle.Times.Zip(middle.Times.Skip(1)).All(p => p.First < p.Second));
        Assert.Equal(Poe2Projectiles.LineCells(middle.Start, middle.End), middle.Cells);
    }

    [Fact]
    public void With_use_target_location_it_stops_at_its_fan_point()
    {
        var flights = Volley(0, useTarget: true).Fly((220, 200), (200, 200));

        var f = Assert.Single(flights);
        Assert.Equal((200, 200), f.End);     // the target cell's centre, in the fan's one direction
        Assert.Equal(Math.Sqrt(17 * 17) / (2250 * Poe2Projectiles.CellsPerUnit), f.Seconds, 6);
    }

    [Fact]
    public void The_range_rules_of_the_client()
    {
        var spell = Poe2ProjectileCount.ActionKind.Spell;
        float speed = 2250 * Poe2Projectiles.CellsPerUnit;
        Assert.Equal(40f, Poe2MonsterVolley.RangeCellsOf(Table(("projectile_maximum_range_override", 40)), spell, speed));
        Assert.Equal(speed * 500 / 1000f, Poe2MonsterVolley.RangeCellsOf(Table(("projectile_maximum_duration_override_ms", 500)), spell, speed));
        Assert.Equal(150f, Poe2MonsterVolley.RangeCellsOf(Table(("projectile_attack_range_+%", 50)), spell, speed));    // not an attack
        Assert.Equal(225f, Poe2MonsterVolley.RangeCellsOf(Table(("projectile_attack_range_+%", 50)), Poe2ProjectileCount.ActionKind.Attack, speed));
        Assert.Equal(0f, Poe2MonsterVolley.RangeCellsOf(Table(("projectile_attack_range_+%", -150)), Poe2ProjectileCount.ActionKind.Attack, speed));
    }

    [Fact]
    public void Without_use_target_in_the_file_the_earlier_line_is_kept()
    {
        Assert.Null(Poe2MonsterVolley.Of(null, null, null, 2250, 2, useTarget: null));
        Assert.Equal(1, Poe2MonsterVolley.Of(null, null, null, 2250, 2, useTarget: false)!.Count);   // no record stats: one
    }

    // ---- in the session: the damage when the projectile arrives, a dodge misses -----------------------------------

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level1 = new(1, 20, 10, 10, 0, 0, 0);

    // The Vile Imp's sling (RangedMonstersPoe2Tests), its row's UseTargetLocation false as monster_varieties.py writes it.
    static readonly Poe2Monsters.Variety SlingImp = new("Metadata/Monsters/Urchins/SlingUrchin1", 234,
        [.. MonsterObjectPoe2.BaseComponents], Name: "Vile Imp", AttackSpeed: 1320, MinimumAttackDistance: 4,
        MaximumAttackDistance: 6, MovementSpeed: 37, ObjectSize: 2, MaxAgroRange: 105, AttackEffect: 1204,
        AttackLevels: [[1, 21399, 26781, 26782, 26783, 26784, 26785, 26786]],
        Ranged: new(1732, [[1, 22044, 27480]], "Metadata/Projectiles/SlingUrchinProjectile", 2250, 2, ActionDistance: -40, ReleaseMs: 896,
            UseTarget: false));

    static InstanceSessionPoe2 InWorld(int x)
    {
        var imp = new Poe2Monster(SlingImp.Id, SlingImp.Row, 1, new MonsterObjectPoe2(x, 200, 20, MonsterObjectPoe2.BaseComponents), SlingImp,
            Level1, Poe2Monsters.AttackOf(SlingImp, Level1), Poe2Monsters.RangedOf(SlingImp, Level1));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: [imp], random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static bool IsPlayerLife(byte[] m) => m[0] == 0x01 && m[1] == 0xcf;

    [Fact]
    public void The_stone_strikes_when_its_cell_touches_the_player_not_at_its_release()
    {
        var session = InWorld(220);
        session.Tick(0);
        Assert.Empty(session.Tick(0.9));                                  // released at 0.896 s: nothing yet
        var flight = Assert.Single(session.LastMonsterVolley);
        // The cell 5 cells from the player is the first whose touch holds (d² < (4 + 3 − 1)²): 12 cells from the spawn.
        int k = flight.Cells.ToList().FindIndex(c => Poe2Projectiles.Touches(c, 2, (200, 200), Poe2MonsterVolley.PlayerSize));
        Assert.Equal((205, 200), flight.Cells[k]);
        double strike = 0.896 + flight.Times[k];
        Assert.Empty(session.Tick(Math.Floor(strike * 100) / 100 - 0.001));
        Assert.Contains(session.Tick(strike + 0.01), IsPlayerLife);
        Assert.True(session.PlayerLife < 58);
    }

    [Fact]
    public void A_player_who_walks_off_the_line_is_missed()
    {
        var session = InWorld(220);
        session.Tick(0);

        var sent = new List<byte[]>(session.Handle(Convert.FromHexString("00630000BF4C000000"), 0.1));   // walk north
        for (double t = 0.2; t <= 1.3; t += 0.05) sent.AddRange(session.Tick(t));

        Assert.DoesNotContain(sent, IsPlayerLife);
        Assert.Equal(58, session.PlayerLife);
    }

    // A Flesh Larva whose mortar has two additional shells (the Fungus Behemoth's numbers), as monster_skills.py now writes it.
    const string LarvaJson = """
    {"monsters": [
     {"id":"Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeRanged1","name":"Flesh Larva","immobile":true,"tags":["ranged"],"skills":[
      {"effect":5610,"id":"HuhuGrubLarvaeMortar","active":"monster_mortar","castMs":1300,"levels":[[1,25641,30911]],"animation":"SpellProjectile","cooldownMs":2500,"stats":{"number_of_additional_projectiles":2},"flags":["is_area_damage","base_is_projectile"],"types":["Spell","Projectile","Area"],"projectile":{"id":"Metadata/Projectiles/HuhuGrubLarvaeMortar","speed":750,"radius":2,"mortar":1000,"useTarget":true,"single":false},"spell":{"be":2.5,"inc":0.0175,"min":0.8,"max":1.2},"role":"move"}]}
    ]}
    """;

    [Fact]
    public void A_mortar_volley_lands_each_shell_at_its_fan_point_after_its_flight_naming_its_clone()
    {
        const string id = "Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeRanged1";
        var variety = new Poe2Monsters.Variety(id, 260, MonsterObjectPoe2.BaseComponents, AttackSpeed: 1000, MaximumAttackDistance: 4,
            MovementSpeed: 10, MaxAgroRange: 60, AttackEffect: 1195, AttackLevels: [[1, 21391, 26777]]);
        var level = new Poe2Monsters.LevelStats(10, 100, 10, 10, 10, 10, 10);
        var m = new Poe2Monster(id, 260, 10, new MonsterObjectPoe2(225, 200, 100, MonsterObjectPoe2.BaseComponents), variety, level,
            Poe2Monsters.AttackOf(variety, level), null);
        m = m with { Kit = Poe2MonsterSkills.Build(Poe2MonsterSkills.Parse(LarvaJson).Find(id), m) };
        var mortar = Assert.Single(m.Kit!.Moves, x => x.Kind == MonsterMoveKind.Mortar);
        Assert.Equal(3, mortar.Shot!.Volley!.Count);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
            monsters: [m], random: new Random(1)) { MonsterSkillsEnabled = true };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        var sent = new List<(double At, byte[] Message)>();
        for (double t = 0; t <= 4 + 1e-9; t += 0.05) sent.AddRange(session.Tick(t).Select(x => (t, x)));

        var flights = session.LastMonsterVolley;
        Assert.Equal([2, 3, 4], flights.Select(f => (int)f.CloneIndex));
        Assert.Equal((200, 200), flights[1].End);                           // the middle shell at the aimed cell
        Assert.All(flights, f => Assert.True(f.Seconds > 0));
        // Each landing's 0x1cd names its own shell: kind 0x31, the mortar's sequence, the clone 2, 3 or 4 (0x20 then the
        // index after the sequence, byte 18).
        var clones = sent.Where(s => s.Message[0] == 0x01 && s.Message[1] == 0xcd).Select(s => (int)s.Message[18]).Distinct().ToList();
        Assert.Contains(3, clones);
        Assert.True(session.PlayerLife < 5000);
    }
}
