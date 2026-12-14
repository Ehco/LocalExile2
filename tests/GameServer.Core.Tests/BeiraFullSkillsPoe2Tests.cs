using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Beira of the Rotten Pack's skills on the client (2026-12-04, Agents/docs/poe2-act1-bosses.md): her ice
/// spears as triggered actions of her own (Sâ†’C 0x1f9) at each contact of the barrage's clip, her revive wave, her wolves
/// at their GeometryTrigger row's points, her frost waves' daemons, and the variation stats every skill record carries.</summary>
public class BeiraFullSkillsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level2 = new(2, 20, 10, 10, 0, 0, 0);
    const string Beira = Act1BossScripts.Beira;
    const string Wolf = Act1BossScripts.BeiraWolf;
    const string Daemon = Act1BossScripts.BeiraFrostWave;
    const uint BossId = 0x1001;

    // Her skills as bosses.py writes them (build 26744644): the spear and its barrage, the wolf summon (GeometryTrigger 510)
    // and its part, the revive wave's GEAL, the frost waves (GeometryTrigger 518) and their move_daemon part.
    const string Json = """
        {"bosses": [
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":2}],
          "killFlag":"G1_2UrchinHagBossKilled","bar":true,
          "skills":[
           {"effect":1198,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,500,600]]},
           {"effect":6967,"id":"HagBossIceSpear","active":"monster_projectile_spell","castMs":3500,"levels":[[1,501,601]],
            "stats":{"monster_projectile_variation":1112},"flags":["base_is_projectile","projectile_uses_contact_position","projectile_uses_contact_direction"]},
           {"effect":6969,"id":"HagBossIceSpearBarrage","active":"empty_action_spell","castMs":3500,"levels":[[1,502,602]],"animation":"SpellProjectileCold"},
           {"effect":6225,"id":"GTCarrionCroneWolfSummon","active":"geometry_trigger","castMs":1000,"levels":[[1,503,603]],"animation":"RaiseSpectre",
            "cooldownMs":25000,"skillId":1166,
            "trigger":{"row":510,"effect":1852,"effectId":"SSMCarrionCroneRaiseWolves","waves":5,"durationMs":0,"shape":4,"origin":2,"outer":80,
             "inner":30,"arc":0,"direction":4,"turn":0,"mode":3,"angle":{"type":1,"mirror":false,"count":1,"growth":0.0,"step":0},
             "distance":{"type":2,"mirror":false,"count":1,"growth":0.0,"step":0},"exponent":0.0,"delayMs":0,"addOuter":false,"jitter":0,
             "statScaled":false,"noReachCheck":false,"retry":true,"offset":[0,0],"randomOffset":0,"followsSpeed":false,"ahead":0}},
           {"effect":1852,"id":"SSMCarrionCroneRaiseWolves","active":"summon_specific_monsters_on_target","castMs":1000,"levels":[[1,504,604]],
            "animation":"RaiseSpectre","stats":{"alternate_minion":1051,"number_of_monsters_to_summon":1}},
           {"effect":5839,"id":"EGCarrionCroneRevive","active":"execute_geal","castMs":1000,"levels":[[1,505,605]],"skillId":1108},
           {"effect":6230,"id":"GTCarrionCroneFrostWaves","active":"geometry_trigger","castMs":1000,"levels":[[1,506,606]],
            "animation":"SpellAreaOfEffectChaos","cooldownMs":11000,"skillId":1174,
            "trigger":{"row":518,"effect":5496,"effectId":"MDCarrionCroneWave","waves":8,"durationMs":0,"shape":4,"origin":2,"outer":11,
             "inner":10,"arc":360,"direction":9,"turn":0,"mode":3,"angle":{"type":1,"mirror":false,"count":1,"growth":0.0,"step":0},
             "distance":{"type":1,"mirror":false,"count":1,"growth":0.0,"step":0},"exponent":0.0,"delayMs":0,"addOuter":false,"jitter":0,
             "statScaled":false,"noReachCheck":false,"retry":false,"offset":[0,0],"randomOffset":0,"followsSpeed":false,"ahead":0}},
           {"effect":5496,"id":"MDCarrionCroneWave","active":"move_daemon","castMs":1000,"levels":[[1,507,607]],"animation":"SpellBuffLightning",
            "skillId":1038,"daemon":{"row":38,"variety":"Metadata/Monsters/InvisibleFire/MDCarrionCroneWave","columns":[1,43,100,0,0]}}
          ]}
        ]}
        """;

    static readonly Poe2Bosses Table = Poe2Bosses.Parse(Json);
    static readonly string[] BossStates = ["boss_life_bar", "disable_life_bar", "first_aggro", "dead", "intro", "raising_wolves"];

    // Carrion_Crone.ao's clips (animation-clips.json): ice_spear_combo_01, raise_freeze_01, ice_nova_01.
    static readonly Poe2AnimationClips Clips = new(
        new Dictionary<string, Poe2AnimationClips.Variety>
        {
            [Beira] = new(["Metadata/Monsters/Hags/Carrion_Crone.ao"], false, true,
                new Dictionary<string, Poe2AnimationClips.Key>
                {
                    ["SpellProjectileCold"] = new([new Poe2AnimationClips.Entry("ice_spear_combo_01")]),
                    ["RaiseSpectre"] = new([new Poe2AnimationClips.Entry("raise_freeze_01")]),
                    ["SpellAreaOfEffectChaos"] = new([new Poe2AnimationClips.Entry("ice_nova_01")]),
                }, Stance: "stance2"),
            [Wolf] = new(["Metadata/Monsters/Wolves/WolfZombie.ao"], false, true,
                new Dictionary<string, Poe2AnimationClips.Key>
                {
                    ["ChangeToStance4"] = new([new Poe2AnimationClips.Entry("raise_01")]),
                }, Stance: "stance5"),
        },
        new Dictionary<string, Poe2AnimationClips.Rig>
        {
            ["Metadata/Monsters/Hags/Carrion_Crone.ao"] = new("Art/Models/MONSTERS/Hags/rig.amd", new()
            {
                ["ice_spear_combo_01"] = new(3333, new() { ["contact"] = [502, 950, 1400, 1704, 2171], ["face"] = [722, 1100, 1467, 1808] }),
                ["raise_freeze_01"] = new(4200, new()
                {
                    ["contact"] = [400, 500, 600, 700, 800], ["stop_tracking"] = [828], ["stop_beams"] = [2424], ["revive_wave"] = [3634],
                }),
                ["ice_nova_01"] = new(3733, new()
                {
                    ["contact"] = [641, 697, 750, 814, 885, 938, 982, 1051], ["move_daemons"] = [2417], ["speed_up"] = [2484], ["speed_down"] = [3092],
                }),
            }),
            ["Metadata/Monsters/Wolves/WolfZombie.ao"] = new(null, new()
            {
                ["raise_01"] = new(2500),
                ["revive_01"] = new(3000),
            }),
        },
        []);

    static Poe2Monster Monster(string id, ushort row, string[] states, int x, uint life, bool dormant = false, int speed = 30)
    {
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: states,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: speed, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1,
            AttackLevels: [[1, 500, 600]],
            // Her own projectile (HagBossIceSpear's monster_projectile_variation: CarrionCroneIceSpear, 2100 units/s).
            Ranged: id == Beira ? new(6967, [[1, 501, 601]], "Metadata/Projectiles/CarrionCroneIceSpear", 2100, 2) : null);
        var attack = Poe2Monsters.AttackOf(v, Level2);
        IReadOnlyList<GrantedSkillPoe2> skills = Table.Find(id) is { } boss ? Poe2Bosses.SkillsFor(boss, 2, attack) : [Poe2Monsters.Skill(attack!)];
        return new Poe2Monster(id, row, 2, new MonsterObjectPoe2(x, 200, life, v.Components, SharedStates: states, Skills: skills),
            v, Level2, attack, Poe2Monsters.RangedOf(v, Level2)) { Dormant = dormant };
    }

    static InstanceSessionPoe2 InWorld(BossMovePoe2 move, int wolves = 0, int daemons = 0)
    {
        var monsters = new List<Poe2Monster> { Monster(Beira, 237, BossStates, 215, 1000) };
        for (int n = 0; n < wolves; n++) monsters.Add(Monster(Wolf, 386, ["raising"], 215, 50, dormant: true));
        // MDCarrionCroneWave: MonsterVarieties 94, MovementSpeed 12; InvisibleFireMoveDaemonCarrionCroneWave.ot's shared state.
        for (int n = 0; n < daemons; n++) monsters.Add(Monster(Daemon, 94, ["move_daemon"], 215, 10, dormant: true, speed: 12));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: monsters, random: new Random(1)) { BossTable = Table, AnimationClips = Clips };
        session.OverrideBoss(Beira, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [move] }] });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static List<(double T, byte[] M)> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.01)
    {
        var sent = new List<(double, byte[])>();
        for (double t = from; t <= to + 1e-9; t += step) foreach (var m in s.Tick(t)) sent.Add((t, m));
        return sent;
    }

    static BossMovePoe2 MoveOf(int phase, string effect) =>
        Act1BossScripts.BeiraScript.Phases[phase].Moves.First(m => m.Effect == effect);

    static bool Is(byte[] m, ushort id) => BinaryPrimitives.ReadUInt16BigEndian(m) == id;
    static uint ObjectOf(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2));
    static uint SkillOf(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(m.Length - 7));
    static ushort SequenceOf(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(m.Length - 3));
    // A 0x1f9's fields: u32 skill (+13), u16 sequence (+17), u16 flags (+19), then the target object when flag 0x20.
    static uint TriggeredSkill(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(13));
    static ushort TriggeredSequence(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(17));
    static ushort TriggeredFlags(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(19));
    static uint SkillId(string effect) => Table.Find(Beira)!.SkillId(effect)!.Value;
    static double Start(List<(double T, byte[] M)> sent, string effect) =>
        sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId) && ObjectOf(x.M) == BossId && SkillOf(x.M) == SkillId(effect)).T;

    [Fact]
    public void Her_ice_spears_start_on_the_client_at_each_contact_of_the_barrage()
    {
        var session = InWorld(MoveOf(0, "HagBossIceSpearBarrage"));
        var sent = Run(session, 0, 5);
        double start = Start(sent, "HagBossIceSpearBarrage");
        var barrage = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId) && ObjectOf(x.M) == BossId && x.T == start).M;
        // The first use (its clip, 3333 ms; the move has no cooldown here).
        var spears = sent.Where(x => Is(x.M, InstanceSkillsPoe2.TriggeredActionId) && ObjectOf(x.M) == BossId && x.T < start + 3.333).ToList();

        // One HagBossIceSpear per contact of ice_spear_combo_01 (502, 950, 1400, 1704, 2171 ms).
        Assert.Equal(5, spears.Count);
        double[] contacts = [0.502, 0.950, 1.400, 1.704, 2.171];
        for (int k = 0; k < 5; k++) Assert.InRange(spears[k].T - start, contacts[k] - 1e-6, contacts[k] + 0.011);
        foreach (var (_, m) in spears)
        {
            Assert.Equal(SkillId("HagBossIceSpear"), TriggeredSkill(m));
            // Run inside her current action (0x10: no "can start" check), at the player as its target object (0x20).
            Assert.Equal(0x10, TriggeredFlags(m) & 0x10);
            Assert.Equal(0x20, TriggeredFlags(m) & 0x20);
            Assert.Equal(session.PlayerId, BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(Poe2Build.Is100 ? 25 : 21)));
            Assert.NotEqual(SequenceOf(barrage), TriggeredSequence(m));
        }
        Assert.Equal(5, spears.Select(x => TriggeredSequence(x.M)).Distinct().Count());

        // Each spear's hit names its own action's first detached clone (kind 0x31, its sequence, index 2).
        var hits = sent.Where(x => Is(x.M, InstanceSkillsPoe2.ActionHitId) && ObjectOf(x.M) == BossId && x.T < start + 3.333).ToList();
        Assert.Equal(5, hits.Count);
        foreach (var (t, m) in hits)
        {
            Assert.Equal(0x31, m[15]);
            Assert.Contains(spears, s => TriggeredSequence(s.M) == BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(16)) && s.T <= t);
            Assert.Equal(InstanceSkillsPoe2.FirstDetachedClone, m[18]);
        }
    }

    [Fact]
    public void Her_wolves_rise_at_the_trigger_rows_points_and_her_revive_wave_plays()
    {
        var session = InWorld(MoveOf(1, "GTCarrionCroneWolfSummon"), wolves: 6);
        var sent = Run(session, 0, 6);
        double start = Start(sent, "GTCarrionCroneWolfSummon");

        // One wolf per contact (mode 3), 30 to 80 cells from her (GeometryTrigger 510: inner 30, outer 80, the wave's share).
        var created = sent.Where(x => Is(x.M, InstanceProtocolPoe2.CreateObjectId) && ObjectOf(x.M) > BossId).ToList();
        Assert.Equal(5, created.Count);
        Assert.Equal([0.4, 0.5, 0.6, 0.7, 0.8], created.Select(x => Math.Round(x.T - start, 2)));
        for (int k = 1; k <= 5; k++)
        {
            var at = session.MonsterCell(k, start + 1);
            double d = Math.Sqrt((at.X - 215.0) * (at.X - 215.0) + (at.Y - 200.0) * (at.Y - 200.0));
            Assert.InRange(d, 29, 81);
        }
        Assert.True(session.IsDormant(6));

        // The revive wave: EGCarrionCroneRevive as her triggered action at raise_freeze_01's revive_wave (3634 ms), at her cell.
        var wave = Assert.Single(sent, x => Is(x.M, InstanceSkillsPoe2.TriggeredActionId) && ObjectOf(x.M) == BossId);
        Assert.Equal(SkillId(Act1BossScripts.BeiraReviveEffect), TriggeredSkill(wave.M));
        Assert.InRange(wave.T - start, 3.634, 3.645);
        Assert.Equal(0, TriggeredFlags(wave.M) & 0x20);
    }

    [Fact]
    public void Her_frost_waves_are_daemons_that_move_out_at_her_clips_event_and_go_at_its_end()
    {
        var session = InWorld(MoveOf(1, "GTCarrionCroneFrostWaves"), daemons: 8);
        var sent = Run(session, 0, 5);
        double start = Start(sent, "GTCarrionCroneFrostWaves");
        var daemons = Enumerable.Range(1, 8).Select(k => BossId + (uint)k).ToHashSet();

        // Eight daemons, one per contact of ice_nova_01 (GeometryTrigger 518, mode 3), 10 to 11 cells round her.
        var created = sent.Where(x => Is(x.M, InstanceProtocolPoe2.CreateObjectId) && daemons.Contains(ObjectOf(x.M))).ToList();
        Assert.Equal(8, created.Count);
        double[] contacts = [0.641, 0.697, 0.750, 0.814, 0.885, 0.938, 0.982, 1.051];
        for (int k = 0; k < 8; k++) Assert.InRange(created[k].T - start, contacts[k] - 1e-6, contacts[k] + 0.011);
        // None of them acts on its own before it moves.
        Assert.DoesNotContain(sent, x => Is(x.M, InstanceSkillsPoe2.ActionStartedId) && daemons.Contains(ObjectOf(x.M)));

        // At move_daemons (2417 ms): move_daemon 1 (its .ot loops frostWave.ao) and each walks away from her.
        var states = sent.Where(x => Is(x.M, 0x2f9) && daemons.Contains(ObjectOf(x.M)) && x.M[^2] == 1).ToList();
        Assert.Equal(8, states.Count);
        Assert.All(states, x => Assert.InRange(x.T - start, 2.417, 2.43));
        var walks = sent.Where(x => Is(x.M, InstanceMovementPoe2.DirectionMoveEchoId) && daemons.Contains(ObjectOf(x.M))).ToList();
        Assert.Equal(8, walks.Select(x => ObjectOf(x.M)).Distinct().Count());
        Assert.All(walks, x => Assert.True(x.T - start >= 2.417 - 1e-6));

        // When the clip ends (3733 ms) they are removed and kept back for the next use.
        var removed = sent.Where(x => Is(x.M, InstanceProtocolPoe2.RemoveObjectId) && daemons.Contains(ObjectOf(x.M))).ToList();
        Assert.Equal(8, removed.Count);
        Assert.All(removed, x => Assert.InRange(x.T - start, 3.733, 3.745));
        Assert.All(Enumerable.Range(1, 8), k => Assert.True(session.IsDormant(k)));
    }

    [Fact]
    public void Without_a_daemon_kept_back_her_frost_waves_are_the_crawling_ring()
    {
        var session = InWorld(MoveOf(1, "GTCarrionCroneFrostWaves"), daemons: 0);
        var sent = Run(session, 0, 6);
        Start(sent, "GTCarrionCroneFrostWaves");
        Assert.DoesNotContain(sent, x => Is(x.M, InstanceProtocolPoe2.CreateObjectId) && ObjectOf(x.M) > BossId);
        // The ring reaches the player 15 cells out (from 3 cells at 9 cells/s after 1 s of charge): a hit.
        Assert.Contains(sent, x => Is(x.M, InstanceSkillsPoe2.ActionHitId) && ObjectOf(x.M) == BossId);
    }

    [Fact]
    public void Every_skill_record_carries_its_variations_and_only_shots_their_stat_set()
    {
        uint behaviour = Poe2SkillStatKeys.ByName["skill_behaviour_variation"];
        var boss = Table.Find(Beira)!;
        // The revive wave's ExecuteGEAL Id (1108), the frost waves' GeometryTrigger (1174), the daemon's MoveDaemon (1038).
        Assert.Equal([(behaviour, 1108)], boss.Skills.Single(s => s.Id == "EGCarrionCroneRevive").RecordStats());
        Assert.Equal([(behaviour, 1174)], boss.Skills.Single(s => s.Id == "GTCarrionCroneFrostWaves").RecordStats());
        Assert.Equal([(behaviour, 1038)], boss.Skills.Single(s => s.Id == "MDCarrionCroneWave").RecordStats());
        // A geometry_attack's stat set stays off its record; its GeometryAttack row's key goes on.
        var cleave = Poe2SkillRecordStats.For("geometry_attack", new Dictionary<string, int> { ["active_skill_base_physical_damage_%_to_convert_to_cold"] = 50 },
            ["is_area_damage"], skillId: 10557);
        Assert.Equal([(behaviour, 10557)], cleave);
        // The spear keeps its projectile stats (its variation and count).
        var spear = boss.Skills.Single(s => s.Id == "HagBossIceSpear").RecordStats();
        Assert.Contains((Poe2SkillStatKeys.ByName["monster_projectile_variation"], 1112), spear);
        Assert.Contains((Poe2SkillStatKeys.ByName["virtual_base_number_of_projectiles"], 1), spear);
        // A skill with neither carries nothing.
        Assert.Empty(boss.Skills.Single(s => s.Id == "HagBossIceSpearBarrage").RecordStats());
    }

    [Fact]
    public void A_move_daemon_skill_reads_its_daemon_from_the_data()
    {
        var daemon = Table.Find(Beira)!.Skills.Single(s => s.Id == "MDCarrionCroneWave").Daemon;
        Assert.NotNull(daemon);
        Assert.Equal(38, daemon.Row);
        Assert.Equal(Daemon, daemon.Variety);
        Assert.Contains(Act1BossScripts.BeiraScript.Adds, a => a.Variety == Daemon && a.Count == 8);
    }
}
