using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 boss framework (PORTING-POE2.md, wave 75): bosses.json, the boss skill records, the scripts and the
/// session's fight (start, bar, moves, phases, adds, death, reset).</summary>
public class BossesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level2 = new(2, 20, 10, 10, 0, 0, 0);
    const uint BossId = 0x1001;
    const string Beira = "Metadata/Monsters/Hags/UrchinHagBoss";
    const string Wolf = "Metadata/Monsters/Wolves/RottenWolf1_";

    // Beira as bosses.py writes her (three of her 21 skills): her melee, the ice spike field, the wolf summon.
    const string Json = """
        {"bosses": [
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":2}],
          "killFlag":"G1_2UrchinHagBossKilled","bar":true,"lifeMultiplier":98,"damageMultiplier":133,
          "skills":[
           {"effect":100,"id":"MeleeAtAnimationSpeedCarrionCrone","active":"melee","castMs":1000,"levels":[[1,500,600,601]]},
           {"effect":101,"id":"GTCarrionCroneIceSpikeField","active":"geometry_spell","castMs":2000,"levels":[[1,510,610]],
            "cooldownMs":6000,"multiplier":5000,"stats":{"active_skill_base_area_of_effect_radius":30},"animation":"Spell"},
           {"effect":102,"id":"GTCarrionCroneWolfSummon","active":"summon_specific_monsters_on_target","castMs":1500,"levels":[[1,520,620]],"minion":true},
           {"effect":103,"id":"GTCarrionCroneTrigger","active":"geometry_trigger","castMs":0,"levels":[]}
          ]}
        ]}
        """;

    static readonly Poe2Bosses Table = Poe2Bosses.Parse(Json);

    static readonly string[] States = ["boss_life_bar", "hidden", "introsequence", "first_aggro", "dead", "generic1"];

    static readonly Poe2Monsters.Variety BeiraVariety = new(Beira, 237, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"],
        SharedStates: States, Name: "Beira of the Rotten Pack", AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30,
        ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 100, AttackLevels: [[1, 500, 600, 601]], ContactMs: 600);

    static readonly Poe2Monsters.Variety WolfVariety = new(Wolf, 300, [.. MonsterObjectPoe2.BaseComponents], Name: "Rotten Wolf",
        AttackSpeed: 1000, MaximumAttackDistance: 4, MovementSpeed: 40, MaxAgroRange: 60, AttackEffect: 7, AttackLevels: [[1, 700, 800]]);

    static Poe2Monster Monster(Poe2Monsters.Variety v, int x, int y, uint life, bool dormant = false)
    {
        var attack = Poe2Monsters.AttackOf(v, Level2);
        var boss = Table.Find(v.Id);
        IReadOnlyList<GrantedSkillPoe2> skills = boss is not null ? Poe2Bosses.SkillsFor(boss, 2, attack) : [Poe2Monsters.Skill(attack!)];
        return new Poe2Monster(v.Id, v.Row, 2, new MonsterObjectPoe2(x, y, life, v.Components, SharedStates: v.SharedStates, Skills: skills),
            v, Level2, attack) { Dormant = dormant };
    }

    static InstanceSessionPoe2 InWorld(BossScriptPoe2? script, int bossX = 230, int wolves = 0, uint life = 1000)
    {
        var monsters = new List<Poe2Monster> { Monster(BeiraVariety, bossX, 200, life) };
        for (int n = 0; n < wolves; n++) monsters.Add(Monster(WolfVariety, bossX, 200, 50, dormant: true));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
            monsters: monsters, random: new Random(1)) { BossTable = Table };
        if (script is not null) session.OverrideBoss(Beira, script);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static bool IsComponentUpdate(byte[] m) => m[0] == 0x02 && m[1] == 0xf9;
    static bool IsPlayerLife(byte[] m) => m[0] == 0x01 && m[1] == 0xcf && m[2] == 0 && m[3] == 0 && m[4] == 0x10 && m[5] == 0;

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.05)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += step) sent.AddRange(s.Tick(t));
        return sent;
    }

    [Fact]
    public void The_generators_file_loads_with_its_skills_and_areas()
    {
        var b = Table.Find(Beira)!;
        Assert.Equal("Beira of the Rotten Pack", b.Name);
        Assert.Equal("G1_2UrchinHagBossKilled", b.KillFlag);
        Assert.True(b.Bar);
        Assert.Equal([b], Table.InArea("G1_2"));
        Assert.Empty(Table.InArea("G1_4"));
        Assert.Equal(30, b.Skills[1].Stat("active_skill_base_area_of_effect_radius"));
        Assert.Equal(5000, b.Skills[1].Multiplier);
        Assert.True(b.Skills[0].IsMove && b.Skills[1].IsMove && b.Skills[2].IsMove);
        Assert.False(b.Skills[3].IsMove);                                      // a triggered part
        Assert.Equal(ActorSkillsPoe2.FirstSkillId + 1, b.SkillId("GTCarrionCroneIceSpikeField"));
        Assert.Null(b.SkillId("NoSuchSkill"));
        Assert.Same(Poe2Bosses.Empty, Poe2Bosses.Load("no/such/file.json"));
    }

    [Fact]
    public void A_boss_gets_every_skill_with_its_rows_numbered_from_0x102()
    {
        var attack = Poe2Monsters.AttackOf(BeiraVariety, Level2);
        var skills = Poe2Bosses.SkillsFor(Table.Find(Beira)!, 2, attack);

        // The fourth has no level rows: left out, its number kept free.
        Assert.Equal([0x102u, 0x103u, 0x104u], skills.Select(s => s.Id));
        Assert.Equal((500u, 600u), (skills[0].EffectsPerLevelRow, skills[0].StatSetsPerLevelRow));
        Assert.Equal([601u], skills[0].AdditionalStatSetRows!);
        Assert.NotNull(skills[0].Stats);                                       // the melee carries the hit's numbers
        Assert.Null(skills[1].Stats);
        Assert.True(skills[2].Minion);
    }

    [Fact]
    public void A_boss_without_a_script_fights_from_its_data()
    {
        var script = BossScriptPoe2.FromData(Table.Find(Beira)!);
        var moves = script.Phases.Single().Moves;

        Assert.Equal(["MeleeAtAnimationSpeedCarrionCrone", "GTCarrionCroneIceSpikeField"], moves.Select(m => m.Effect));
        Assert.Equal(BossShape.Melee, moves[0].Shape);
        Assert.Equal(3, moves[0].Weight);
        Assert.Equal(BossShape.Circle, moves[1].Shape);
        Assert.Equal(InstanceSessionPoe2.AreaCells(30), moves[1].RadiusCells, 6);
        Assert.Equal(6, moves[1].CooldownSeconds);
    }

    [Fact]
    public void A_variety_registered_twice_throws()
    {
        var registry = new BossRegistryPoe2().Add(Beira, new BossScriptPoe2());
        Assert.Throws<InvalidOperationException>(() => registry.Add([Wolf, Beira], new BossScriptPoe2()));
        Assert.NotNull(registry.Find(Beira));
        Assert.Null(registry.Find("x"));
    }

    [Fact]
    public void The_shared_states_go_in_the_creation_blob_and_in_the_component_update()
    {
        var o = new MonsterObjectPoe2(1, 2, 10, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: ["a", "b"]);
        Assert.Equal([2, 0, 0, 0, 0, 0], o.StateMachineData());               // no values: the old bytes
        var set = o.WithState("b", 1);
        // Only the state the server set is flagged 0x02; "a" keeps the type's default (flag 0).
        Assert.Equal(new BlobWriter().U8(2).U8(0).CompactI(0).U8(0).CompactI(1).U8(2).ToArray(), set.StateMachineData());
        Assert.Equal(1, set.State("b"));
        Assert.Null(set.State("c"));
        Assert.Same(o, o.WithState("c", 1));
        Assert.Equal(12, o.ComponentIndex("StateMachine"));
    }

    [Fact]
    public void Preload_is_written_as_nothing_and_takes_a_component_index_on_1_0()
    {
        bool before = MonsterObjectPoe2.AllowNoDataExtras;
        try
        {
            string[] components = [.. MonsterObjectPoe2.BaseComponents, "StateMachine", "Preload", "ControlZone", "Transitionable"];
            MonsterObjectPoe2.AllowNoDataExtras = false;
            Assert.False(MonsterObjectPoe2.CanSerialize(components));
            MonsterObjectPoe2.AllowNoDataExtras = true;
            Assert.True(MonsterObjectPoe2.CanSerialize(components));
            Assert.False(MonsterObjectPoe2.CanSerialize([.. MonsterObjectPoe2.BaseComponents, "NPC"]));

            var with = new MonsterObjectPoe2(1, 2, 10, components, SharedStates: ["a"]);
            var without = new MonsterObjectPoe2(1, 2, 10, [.. MonsterObjectPoe2.BaseComponents, "StateMachine", "Transitionable"], SharedStates: ["a"]);
            Assert.Equal(without.Blob(), with.Blob());
            int built = GameServer.Core.Protocol.Poe2Build.Is100 ? 1 : 0;     // 0.5.5's client builds no Preload, 1.0's does
            Assert.Equal(13 + built, with.ComponentIndex("ControlZone"));
            Assert.Equal(14 + built, with.ComponentIndex("Transitionable"));
        }
        finally { MonsterObjectPoe2.AllowNoDataExtras = before; }
    }

    [Fact]
    public void SectorEvents_is_written_as_nothing_so_the_Black_Crow_and_the_Crowbell_can_be_created()
    {
        bool before = MonsterObjectPoe2.AllowNoDataExtras;
        try
        {
            // CrowBellBossMap_ and CrowBellBoss_ have this list.
            string[] crow = [.. MonsterObjectPoe2.BaseComponents, "StateMachine", "Preload", "SectorEvents"];
            MonsterObjectPoe2.AllowNoDataExtras = false;
            Assert.False(MonsterObjectPoe2.CanSerialize(crow));
            MonsterObjectPoe2.AllowNoDataExtras = true;
            Assert.True(MonsterObjectPoe2.CanSerialize(crow));

            var with = new MonsterObjectPoe2(1, 2, 10, crow, SharedStates: ["a"]);
            var without = new MonsterObjectPoe2(1, 2, 10, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: ["a"]);
            Assert.Equal(without.Blob(), with.Blob());

            // The client builds it: a component after it (the hyena boss' minion has Preload there) moves up by one.
            var after = with with { Components = [.. MonsterObjectPoe2.BaseComponents, "SectorEvents", "StateMachine"] };
            Assert.Equal(12, after.ComponentIndex("SectorEvents"));
            Assert.Equal(13, after.ComponentIndex("StateMachine"));
        }
        finally { MonsterObjectPoe2.AllowNoDataExtras = before; }
    }

    [Fact]
    public void Out_of_range_the_boss_waits_then_starts_its_fight_with_the_big_life_bar()
    {
        var far = InWorld(new BossScriptPoe2 { Intro = new BossIntroPoe2 { TriggerCells = 20 }, Phases = [new BossPhasePoe2("one")] }, bossX: 230);
        Assert.Empty(Run(far, 0, 2));                                          // 30 cells: not yet
        Assert.False(far.BossFighting(0));

        var session = InWorld(new BossScriptPoe2 { Intro = new BossIntroPoe2 { TriggerCells = 35 }, Phases = [new BossPhasePoe2("one")] }, bossX: 230);
        var sent = Run(session, 0, 2);

        Assert.True(session.BossFighting(0));
        Assert.Equal(1, session.BossStateValue(0, "boss_life_bar"));
        Assert.Equal(1, session.BossStateValue(0, "first_aggro"));
        var bar = sent.First(IsComponentUpdate);
        // 0x2f9 on the boss, the StateMachine's index (12) and its data with boss_life_bar 1 (flags 0x02); the states the
        // server did not set go with flag 0 (the type's .ot default).
        var data = new BlobWriter().U8(6).U8(0).CompactI(1).U8(2);
        for (int k = 1; k < 6; k++) data.CompactI(0).U8(0);
        Assert.Equal(InstanceProgressionPoe2.ComponentUpdate(BossId, 12, data.ToArray()), bar);
    }

    [Fact]
    public void A_move_names_its_skill_and_its_area_hits_after_the_telegraph()
    {
        var spikes = BossMovePoe2.Circle("GTCarrionCroneIceSpikeField", radiusCells: 5, delaySeconds: 1, cooldown: 10, maxCells: 60);
        var session = InWorld(new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [spikes] }] }, bossX: 230);

        var start = Run(session, 0, 0.3);
        var action = InstanceSkillsPoe2.ActionStarted(BossId, 230, 200, 200, 200, 0x103, InstanceSessionPoe2.MonsterActionFlags,
            InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.ActionSequence(1));
        Assert.Contains(start, m => m.SequenceEqual(action));
        Assert.Equal(5000, session.PlayerLife);
        var hit = Run(session, 0.35, 1.3);
        Assert.Contains(hit, IsPlayerLife);
        Assert.True(session.PlayerLife < 5000);
        // 1 + 5000/10000 more than the melee (BaseMultiplier); Poe2Monsters.DamageScalePercent is shared with other tests.
        var melee = Poe2Monsters.AttackOf(BeiraVariety, Level2)!;
        Assert.InRange(5000 - session.PlayerLife, 1, (int)Math.Round(melee.MaximumDamage * 1.5) * 4 + 4);
    }

    [Fact]
    public void A_player_who_leaves_the_area_before_the_hit_is_missed()
    {
        var spikes = BossMovePoe2.Circle("GTCarrionCroneIceSpikeField", radiusCells: 3, delaySeconds: 1, cooldown: 10, maxCells: 60);
        var session = InWorld(new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [spikes] }] }, bossX: 230);
        Run(session, 0, 0.3);
        session.Handle(Convert.FromHexString("00630000BF4C000000"), 0.35);     // walk north, off the circle
        Run(session, 0.4, 1.3);
        Assert.Equal(5000, session.PlayerLife);
    }

    [Fact]
    public void A_hit_cannot_skip_a_phase_and_the_next_phase_sets_its_states_and_takes_no_damage_for_a_while()
    {
        var script = new BossScriptPoe2
        {
            Phases = [new BossPhasePoe2("one"), new BossPhasePoe2("two", 0.5) { States = [("generic1", 1)], UntargetableSeconds = 2 }],
        };
        var session = InWorld(script, bossX: 205, life: 1000);
        Run(session, 0, 0.3);
        // A huge hit: life held at the threshold (500).
        var damage = typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        _ = ((IEnumerable<byte[]>)damage.Invoke(session, [0, 900, 0.4])!).ToList();
        Assert.Equal(500, session.MonsterLife(0));
        Run(session, 0.45, 0.8);
        Assert.Equal(1, session.BossPhase(0));
        Assert.Equal(1, session.BossStateValue(0, "generic1"));
        _ = ((IEnumerable<byte[]>)damage.Invoke(session, [0, 100, 1.0])!).ToList();
        Assert.Equal(500, session.MonsterLife(0));                             // untargetable
        _ = ((IEnumerable<byte[]>)damage.Invoke(session, [0, 100, 3.5])!).ToList();
        Assert.Equal(400, session.MonsterLife(0));
    }

    [Fact]
    public void The_death_sets_the_kill_flag_and_dead()
    {
        string? killed = null;
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
            monsters: [Monster(BeiraVariety, 205, 200, 100)], random: new Random(1)) { BossTable = Table, OnBossKilled = v => killed = v };
        session.OverrideBoss(Beira, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one")], KillFlags = ["ExtraFlag"] });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Run(session, 0, 0.3);
        var damage = typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        _ = ((IEnumerable<byte[]>)damage.Invoke(session, [0, 500, 0.4])!).ToList();

        Assert.Equal(0, session.MonsterLife(0));
        Assert.Contains("G1_2UrchinHagBossKilled", session.QuestFlags);
        Assert.Contains("ExtraFlag", session.QuestFlags);
        Assert.Equal(1, session.BossStateValue(0, "dead"));
        Assert.Equal(Beira, killed);
    }

    [Fact]
    public void Dormant_adds_are_not_created_on_entering_and_a_summon_wakes_them()
    {
        var summon = BossMovePoe2.Summon("GTCarrionCroneWolfSummon", Wolf, count: 2, cooldown: 30);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
            monsters: [Monster(BeiraVariety, 230, 200, 1000), Monster(WolfVariety, 230, 200, 50, dormant: true), Monster(WolfVariety, 230, 200, 50, dormant: true)],
            random: new Random(1)) { BossTable = Table };
        session.OverrideBoss(Beira, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [summon] }] });
        var entered = session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        uint wolf1 = BossId + 1, wolf2 = BossId + 2;
        static bool Creates(byte[] m, uint id) => m[0] == 0x02 && m[1] == 0xf7 && (uint)(m[2] << 24 | m[3] << 16 | m[4] << 8 | m[5]) == id;

        Assert.DoesNotContain(entered, m => Creates(m, wolf1));
        Assert.True(session.IsDormant(1));
        Assert.Equal(0, session.MonsterLife(1));
        var sent = Run(session, 0, 0.3);
        Assert.Contains(sent, m => Creates(m, wolf1));
        Assert.Contains(sent, m => Creates(m, wolf2));
        Assert.False(session.IsDormant(1));
        Assert.Equal(50, session.MonsterLife(1));
    }

    [Fact]
    public void Resurrecting_resets_the_fight()
    {
        var session = InWorld(new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [BossMovePoe2.Melee("MeleeAtAnimationSpeedCarrionCrone")] }] }, bossX: 205);
        Run(session, 0, 0.5);
        Assert.True(session.BossFighting(0));
        // Kill the player outright, then resurrect.
        var kill = typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        kill.SetValue(session, 0);
        session.Handle(Convert.FromHexString("006C0000"), 1);
        Assert.False(session.BossFighting(0));
        Assert.Equal(0, session.BossStateValue(0, "boss_life_bar"));
    }

    [Fact]
    public void Without_the_table_a_boss_variety_fights_generically()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
            monsters: [Monster(BeiraVariety, 205, 200, 100)], random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Assert.False(session.IsBoss(0));
        var swing = MonsterAiPoe2Tests.SwingAtPlayer(session.Tick(0));
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(BossId, 205, 200, 200, 200, ActorSkillsPoe2.FirstSkillId,
            InstanceSessionPoe2.MonsterActionFlags, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.ActionSequence(1)), swing);
    }
}
