using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// GeometryTrigger moves whose part is a SpawnObject skill (PORTING-POE2.md wave 76, "How Beira's skills reach the
/// client"): the rows as spawned_objects.py decodes them (GeometryTrigger 508 and 519, SpawnObject 66, build 26744644),
/// the trigger points the client's generators give, the waves' times, the objects the server creates and their hits,
/// and the triggered-action message 0x1f9.
/// </summary>
[Collection(nameof(Act1BossScripts))]
public class GeometryTriggerPoe2Tests
{
    // GTCarrionCroneIceSpikeField (row 508) and …EnemyTargeted (row 519), as spawned_objects.py prints them.
    static GeometryTriggerData Field => new(508, 5936, "SOCarrionCroneIceSpike", Waves: 10, DurationMs: 1000, Shape: 4, Origin: 2,
        Outer: 125, Inner: 20, Arc: 0, Direction: 4, Turn: 0, Mode: 2, Angle: new(1, false, 3, 0.5f, 0), Distance: new(2, false, 1, 0, 0),
        Exponent: 1, DelayMs: 0, AddOuter: false, Jitter: 0, StatScaled: false, NoReachCheck: false, Retry: false, Offset: [0, 0],
        RandomOffset: 0, FollowsSpeed: false);

    static GeometryTriggerData Targeted => new(519, 5936, "SOCarrionCroneIceSpike", Waves: 6, DurationMs: 1000, Shape: 1, Origin: 4,
        Outer: 45, Inner: 0, Arc: 0, Direction: 4, Turn: 0, Mode: 2, Angle: new(1, false, 1, 0, 0), Distance: new(2, false, 1, 0, 0),
        Exponent: 0, DelayMs: 0, AddOuter: false, Jitter: 0, StatScaled: false, NoReachCheck: false, Retry: false, Offset: [0, 0],
        RandomOffset: 0, FollowsSpeed: false);

    static double Distance((int X, int Y) a, (int X, int Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    [Fact]
    public void The_field_round_Beira_widens_from_20_to_125_cells_with_three_to_seven_spikes_a_wave()
    {
        Assert.True(Field.Supported);
        var run = new GeometryTriggerRun(Field, caster: (500, 500), target: (520, 500), facing: (1, 0), new Random(3));
        for (int w = 0; w < 10; w++)
        {
            var points = run.Wave(w);
            // max(1, trunc(w × 0.5) + 3) angles × one distance (the wave's share, w / 10).
            Assert.Equal(3 + w / 2, points.Count);
            foreach (var p in points) Assert.InRange(Distance(p, (500, 500)), 20 + 10.5 * w - 1, 20 + 10.5 * w + 1);
        }
    }

    [Fact]
    public void The_targeted_spikes_start_on_the_players_cell_and_step_out_by_seven_and_a_half_cells()
    {
        Assert.True(Targeted.Supported);
        var run = new GeometryTriggerRun(Targeted, caster: (500, 500), target: (530, 510), facing: (1, 0), new Random(5));
        Assert.Equal([(530, 510)], run.Wave(0));
        for (int w = 1; w < 6; w++)
        {
            var points = run.Wave(w);
            Assert.Single(points);
            Assert.InRange(Distance(points[0], (530, 510)), 7.5 * w - 1, 7.5 * w + 1);
        }
    }

    [Fact]
    public void Mode_two_spreads_the_waves_over_the_duration_and_mode_three_takes_one_per_contact()
    {
        Assert.Equal([0, 0.1, 0.2, 0.9], new[] { 0, 1, 2, 9 }.Select(w => Math.Round(Field.WaveSeconds(w), 9)));
        Assert.Equal(0, Field.WaveContact(7));
        var wolves = Field with { Mode = 3, DurationMs = 0 };
        Assert.Equal(0, wolves.WaveSeconds(3));
        Assert.Equal(3, wolves.WaveContact(3));
    }

    [Fact]
    public void The_evenly_spread_and_mirrored_generators_follow_the_clients()
    {
        // Type 4, three values, no mirror: (i + ½) / 3 of a 90° arc round the direction, 10 cells out.
        var even = Targeted with { Origin = 2, Arc = 90, Outer = 10, Angle = new(4, false, 3, 0, 0), Exponent = 0 };
        var run = new GeometryTriggerRun(even, caster: (0, 0), target: (10, 0), facing: (1, 0), new Random(1));
        var points = run.Wave(5);           // the distance's share 5 / 6: 8.33 cells
        Assert.Equal(3, points.Count);
        Assert.Contains((8, 0), points);    // the middle value is ½: along the direction
        Assert.All(points, p => Assert.InRange(Distance(p, (0, 0)), 7.5, 9));
        // A mirrored distance (type 2) gives the pair ½ ± t / 2.
        var mirrored = even with { Angle = new(4, false, 1, 0, 0), Distance = new(2, true, 1, 0, 0) };
        var pair = new GeometryTriggerRun(mirrored, (0, 0), (10, 0), (1, 0), new Random(1)).Wave(3);
        Assert.Equal(2, pair.Count);
        Assert.Contains((8, 0), pair);      // 0.5 + 0.25 of 10 cells (7.5, rounded half up)
        Assert.Contains((3, 0), pair);      // 0.5 − 0.25 (2.5)
    }

    [Fact]
    public void Rows_with_what_is_not_decoded_are_not_placed()
    {
        Assert.False((Field with { Origin = 6 }).Supported);         // ahead by row +0x40: a row read before it was written
        Assert.True((Field with { Origin = 6, Ahead = 9 }).Supported);   // (0x141a0a943; FungalCascade)
        Assert.False((Field with { Shape = 5 }).Supported);
        Assert.False((Field with { Origin = 8 }).Supported);
        Assert.False((Field with { StatScaled = true }).Supported);
        Assert.False((Field with { FollowsSpeed = true }).Supported);
        // Decoded since (Act1BossDeliveryPoe2Tests): the line, the jitter, the retrying placement.
        Assert.True((Field with { Shape = 3 }).Supported);
        Assert.True((Field with { Jitter = 2 }).Supported);
        Assert.True((Field with { Retry = true }).Supported);
    }

    [Fact]
    public void The_triggered_action_is_header_skill_sequence_flags_then_the_location()
    {
        var m = InstanceSkillsPoe2.TriggeredAction(0x1075, 0x10b, 0x8004, 150, -3, flags: 0x0408);
        Assert.Equal(
            "01F9" + "00001075" + "00000000" + "00" + "0000" + "0000010B" + "8004" + "0408" + (Poe2Build.Is100 ? "00000000" : "") + "8096" + "7D",
            Convert.ToHexString(m));
        // A target object sets flag 0x20 and puts its id before the location.
        var aimed = InstanceSkillsPoe2.TriggeredAction(0x1075, 0x10b, 1, 0, 0, targetObjectId: 0x1000);
        Assert.Equal("0020", Convert.ToHexString(aimed, 19, 2));
        Assert.Equal("00001000", Convert.ToHexString(aimed, Poe2Build.Is100 ? 25 : 21, 4));
    }

    // ---- Beira's targeted spikes on the boss framework ----------------------------------------------------------------

    const string IceSpike = "Metadata/Effects/Spells/monsters_effects/Act1_FOUR/CarrionCrone/IceSpike";

    // Beira with her melee, the spike part (SpawnObject 66, MiscObjects 428) and the targeted field (row 519), as
    // bosses.py writes them with spawned_objects.py.
    const string Json = """
        {"bosses": [
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":2}],
          "killFlag":"G1_2UrchinHagBossKilled","bar":true,"skills":[
           {"effect":1198,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,520,620]]},
           {"effect":5936,"id":"SOCarrionCroneIceSpike","active":"spawn_object","castMs":1000,"levels":[[1,26040,31286]],
            "spawn":{"row":66,"placement":4,"orientation":7,"serverSpawns":true,"objects":[{"id":"CarrionCroneIceSpike",
             "type":"Metadata/Effects/Spells/monsters_effects/Act1_FOUR/CarrionCrone/IceSpike","components":["Positioned","Animated","StateMachine"],
             "sharedStates":[],"sharedTimers":0,"model":"Metadata/Effects/Spells/monsters_effects/Act1_FOUR/CarrionCrone/IceSpike.ao",
             "clip":"offering_start_01","clipMs":2000,"contactMs":[200]}]}},
           {"effect":6223,"id":"GTCarrionCroneIceSpikeFieldEnemyTargeted","active":"geometry_trigger","castMs":1000,"levels":[[1,26337,31748]],
            "animation":"Revive","trigger":{"row":519,"effect":5936,"effectId":"SOCarrionCroneIceSpike","waves":6,"durationMs":1000,
             "shape":1,"origin":4,"outer":45,"inner":0,"arc":0,"direction":4,"turn":0,"mode":2,
             "angle":{"type":1,"mirror":false,"count":1,"growth":0.0,"step":0},"distance":{"type":2,"mirror":false,"count":1,"growth":0.0,"step":0},
             "exponent":0.0,"delayMs":0,"addOuter":false,"jitter":0,"statScaled":false,"noReachCheck":false,"retry":false,
             "offset":[0,0],"randomOffset":0,"followsSpeed":false}}]}
        ]}
        """;

    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level2 = new(2, 20, 5, 10, 0, 0, 0);

    static InstanceSessionPoe2 Beira(Poe2Bosses table, bool spawned = true)
    {
        string[] states = ["boss_life_bar", "first_aggro", "dead", "bb_visible", "bb_collidable", "generic1", "intro", "raising_wolves"];
        var v = new Poe2Monsters.Variety(Act1BossScripts.Beira, 237, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: states,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 4, MaxAgroRange: 60, AttackEffect: 1,
            AttackLevels: [[1, 520, 620]]);
        var attack = Poe2Monsters.AttackOf(v, Level2);
        var beira = new Poe2Monster(Act1BossScripts.Beira, 237, 2, new MonsterObjectPoe2(210, 200, 1000, v.Components, SharedStates: states,
            Skills: Poe2Bosses.SkillsFor(table.Find(Act1BossScripts.Beira)!, 2, attack)), v, Level2, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [beira], random: new Random(1)) { BossTable = table };
        var move = Act1BossScripts.BeiraScript.Phases[0].Moves.Single(m => m.Effect == "GTCarrionCroneIceSpikeFieldEnemyTargeted");
        session.OverrideBoss(Act1BossScripts.Beira, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [move] }] });
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        Act1BossScripts.SpawnedObjects = spawned;
        return session;
    }

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.05)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += step) sent.AddRange(s.Tick(t));
        return sent;
    }

    static bool CreatesSpike(byte[] m) => m.Length > 17 && m[0] == 0x02 && m[1] == 0xf7
        && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(13)) == InstanceEntities.ObjectTypeHash(IceSpike);

    [Fact]
    public void Beiras_targeted_field_creates_the_spikes_on_the_server_and_the_first_one_on_the_player_hits()
    {
        bool previous = Act1BossScripts.SpawnedObjects;
        try
        {
            var session = Beira(Poe2Bosses.Parse(Json));
            var sent = Run(session, 0, 4);
            var spikes = sent.Where(CreatesSpike).ToList();
            Assert.Equal(6, spikes.Count);                           // six waves of one spike (no walk map: every cell)
            // The first spike stands on the player's cell: Positioned's x, y follow the type and the blob's length.
            var first = spikes[0];
            int blob = 17 + 1;                                       // after the type: the compact blob length
            Assert.Equal(200, BinaryPrimitives.ReadInt32LittleEndian(first.AsSpan(blob + 2)));   // the blob is little-endian
            Assert.Equal(200, BinaryPrimitives.ReadInt32LittleEndian(first.AsSpan(blob + 6)));
            Assert.Contains(sent, m => m[0] == 0x01 && m[1] == 0xcd);  // its hit at the clip's contact
            Assert.Contains(sent, m => m[0] == 0x02 && m[1] == 0xfa);  // removed when offering_start_01 (2 s) ends
        }
        finally { Act1BossScripts.SpawnedObjects = previous; }
    }

    [Fact]
    public void Without_the_rows_or_with_the_switch_off_the_field_keeps_the_scripts_circles()
    {
        bool previous = Act1BossScripts.SpawnedObjects;
        try
        {
            var withoutRows = Beira(Poe2Bosses.Parse(Json.Replace("\"trigger\"", "\"unused\"")));
            Assert.DoesNotContain(Run(withoutRows, 0, 4), CreatesSpike);
            var off = Beira(Poe2Bosses.Parse(Json), spawned: false);
            Assert.DoesNotContain(Run(off, 0, 4), CreatesSpike);
        }
        finally { Act1BossScripts.SpawnedObjects = previous; }
    }
}
