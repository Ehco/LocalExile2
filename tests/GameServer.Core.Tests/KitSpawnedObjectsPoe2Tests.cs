using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// The regular monsters' server-spawned objects (PORTING-POE2.md, "Spawned objects of the regular monsters"): the Fungal
/// Proliferator's FungalCascade (GeometryTrigger row 351: a line, origin 6) and the Skeleton Spriggan's vine pod
/// (TriggerBeam row 54 → SpawnObject row 10), as monster_skills.py writes them with spawned_objects.py (build 26744644).
/// </summary>
public class KitSpawnedObjectsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    const uint First = 0x1001;
    const string FungalmancerId = "Metadata/Monsters/FungusZombie/FungusZombieFungalmancer",
        TwigId = "Metadata/Monsters/TwigMonsters/canopy/TwigMonster",
        Mushroom1 = "Metadata/Monsters/FungusZombie/FungalBurstMushrooms/FungalBurstCascade1",
        Pod = "Metadata/Monsters/SaplingMonster/Objects/seed_Thorn";

    // FungalCascade's row as spawned_objects.py prints it.
    static GeometryTriggerData Cascade => new(351, 6962, "FungalCascadeSpawn", Waves: 6, DurationMs: 500, Shape: 3, Origin: 6,
        Outer: 30, Inner: 5, Arc: 0, Direction: 3, Turn: 0, Mode: 2, Angle: new(4, false, 1, 0, 0), Distance: new(4, false, 1, 0, 8),
        Exponent: 0, DelayMs: 0, AddOuter: false, Jitter: 0, StatScaled: false, NoReachCheck: true, Retry: false, Offset: [0, 0],
        RandomOffset: 0, FollowsSpeed: false, Ahead: 9);

    const string Json = """
    {"monsters": [
     {"id":"Metadata/Monsters/FungusZombie/FungusZombieFungalmancer","name":"Fungal Proliferator","tags":["caster","melee","raises_dead"],"skills":[
      {"effect":1195,"id":"MeleeAtAnimationSpeed","active":"melee","castMs":1000,"levels":[[1,21391,26777]],"role":"move"},
      {"effect":6961,"id":"FungalCascade","active":"geometry_trigger","castMs":3000,"levels":[[1,27089,32242]],"animation":"SpellAreaOfEffect","cooldownMs":6000,"stats":{"spell_maximum_action_distance_+%":-50},"role":"move","parts":["FungalCascadeSpawn"],
       "trigger":{"row":351,"effect":6962,"effectId":"FungalCascadeSpawn","waves":6,"durationMs":500,"shape":3,"origin":6,"outer":30,"inner":5,"arc":0,"direction":3,"turn":0,"mode":2,"angle":{"type":4,"mirror":false,"count":1,"growth":0.0,"step":0},"distance":{"type":4,"mirror":false,"count":1,"growth":0.0,"step":8},"exponent":0.0,"delayMs":0,"addOuter":false,"jitter":0,"statScaled":false,"noReachCheck":true,"retry":false,"offset":[0,0],"randomOffset":0,"followsSpeed":false,"ahead":9}},
      {"effect":6962,"id":"FungalCascadeSpawn","active":"spawn_object","castMs":1000,"levels":[[1,27090,32243]],"role":"part",
       "spawn":{"row":24,"placement":4,"orientation":7,"serverSpawns":true,"objects":[
        {"id":"FungalMine1","type":"Metadata/Monsters/FungusZombie/FungalBurstMushrooms/FungalBurstCascade1","components":["Positioned","StateMachine","BaseEvents","Animated","Transitionable"],"sharedStates":[0],"sharedTimers":0,"model":"Metadata/Effects/Spells/monsters_effects/Act1_FOUR/Fungal_Cave/spore_bombs/Fungi_Bomb02.ao","clip":"animate","clipMs":1000,"contactMs":[]}]}}]},
     {"id":"Metadata/Monsters/TwigMonsters/canopy/TwigMonster","name":"Skeleton Spriggan","tags":["caster","melee"],"skills":[
      {"effect":1195,"id":"MeleeAtAnimationSpeed","active":"melee","castMs":1000,"levels":[[1,21391,26777]],"role":"move"},
      {"effect":7448,"id":"SOTwigMonsterVinePod","active":"spawn_object","castMs":1000,"levels":[[1,27561,32716]],"stats":{"generic_skill_trigger_id":1},"role":"part",
       "spawn":{"row":10,"placement":4,"orientation":7,"serverSpawns":true,"objects":[{"id":"TwigMonsterPod","type":"Metadata/Monsters/SaplingMonster/Objects/seed_Thorn","components":["Positioned","BaseEvents","Animated"],"sharedStates":[],"sharedTimers":0,"model":"Metadata/Effects/Spells/monsters_effects/Act1_FOUR/TwigMonster/seed_Thorn.ao","clip":"emerge_01","clipMs":416,"contactMs":[]}]}},
      {"effect":7449,"id":"GSTwigMonsterVinePod","active":"geometry_spell","castMs":1000,"levels":[[1,27562,32717]],"flags":["global_poison_on_hit"],"spell":{"be":2.5,"inc":0.0175,"min":0.8,"max":1.2},"role":"part"},
      {"effect":5689,"id":"TBTwigMonsterPodBeam","active":"trigger_beam","castMs":1000,"levels":[[1,25771,31043]],"animation":"SpellAreaOfEffect","stats":{"generic_skill_trigger_skills_with_id":1,"spell_maximum_action_distance_+%":0},"role":"move","parts":["SOTwigMonsterVinePod","GSTwigMonsterVinePod"],
       "beam":{"row":54,"relocateMax":0,"relocateMin":0,"targetsObject":false}}]}
    ]}
    """;

    static readonly Poe2MonsterSkills Table = Poe2MonsterSkills.Parse(Json);
    static readonly Poe2Monsters.LevelStats Level10 = new(10, 100, 10, 10, 10, 10, 10);

    static Poe2Monster Monster(string id, int x, int y = 200)
    {
        var variety = new Poe2Monsters.Variety(id, 260, MonsterObjectPoe2.BaseComponents, AttackSpeed: 1000, MaximumAttackDistance: 4,
            MovementSpeed: 10, MaxAgroRange: 60, AttackEffect: 1195, AttackLevels: [[1, 21391, 26777]]);
        var attack = Poe2Monsters.AttackOf(variety, Level10);
        var m = new Poe2Monster(id, 260, 10, new MonsterObjectPoe2(x, y, 100, MonsterObjectPoe2.BaseComponents), variety, Level10, attack);
        return m with { Kit = Poe2MonsterSkills.Build(Table.Find(id), m) };
    }

    static InstanceSessionPoe2 InWorld(bool spawned, Poe2Monster monster)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [monster], random: new Random(1)) { MonsterSkillsEnabled = true, KitSpawnedObjects = spawned };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static List<(double At, byte[] Message)> Run(InstanceSessionPoe2 session, double until)
    {
        var sent = new List<(double, byte[])>();
        for (double t = 0; t <= until + 1e-9; t += 0.05) sent.AddRange(session.Tick(t).Select(m => (t, m)));
        return sent;
    }

    static bool Creates(byte[] m, string type) => m.Length > 17 && m[0] == 0x02 && m[1] == 0xf7
        && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(13)) == InstanceEntities.ObjectTypeHash(type);

    // Positioned's grid x, y in a server object's create (after the type and the compact blob length).
    static (int X, int Y) CellOf(byte[] create) =>
        (BinaryPrimitives.ReadInt32LittleEndian(create.AsSpan(18 + 2)), BinaryPrimitives.ReadInt32LittleEndian(create.AsSpan(18 + 6)));

    [Fact]
    public void The_cascade_is_a_line_of_six_8_cells_apart_from_9_cells_in_front_of_the_caster()
    {
        Assert.True(Cascade.Supported);
        var run = new GeometryTriggerRun(Cascade, caster: (500, 500), target: (530, 500), facing: (30, 0), new Random(1));
        Assert.Equal((509, 500), run.Origin);                              // origin 6: 9 cells along the facing
        for (int w = 0; w < 6; w++) Assert.Equal([(509 + 8 * w, 500)], run.Wave(w));
        Assert.Equal([0, 0.083333333, 0.416666667], new[] { 0, 1, 5 }.Select(w => Math.Round(Cascade.WaveSeconds(w), 9)));
    }

    [Fact]
    public void The_lines_width_moves_the_points_across_the_direction()
    {
        // Two angle values (¼, ¾) of a 5-cell width: ±1.25 cells across, rounded half up (0x14016cc10).
        var wide = Cascade with { Angle = new(4, false, 2, 0, 0) };
        var points = new GeometryTriggerRun(wide, (0, 0), (0, 30), (0, 30), new Random(1)).Wave(1);
        Assert.Equal(2, points.Count);
        Assert.Contains((1, 17), points);                                  // perpendicular (−dy, dx) = (−21, 0) scaled −1.25
        Assert.Contains((-1, 17), points);
    }

    [Fact]
    public void The_kits_carry_their_spawned_objects()
    {
        var cascade = Assert.Single(Monster(FungalmancerId, 215).Kit!.Moves, m => m.Effect == "FungalCascade");
        Assert.Equal(351, cascade.Spawns!.Trigger!.Row);
        Assert.Equal(24, cascade.Spawns.Spawn.Row);
        var beam = Assert.Single(Monster(TwigId, 215).Kit!.Moves, m => m.Effect == "TBTwigMonsterPodBeam");
        Assert.Equal((54, 10), (beam.Spawns!.Beam!.Row, beam.Spawns.Spawn.Row));
        Assert.True(beam.Damage.Max > 0);                                  // GSTwigMonsterVinePod's spell
    }

    [Fact]
    public void The_proliferator_raises_six_mushrooms_towards_the_player_and_they_go_when_their_clip_ends()
    {
        var session = InWorld(true, Monster(FungalmancerId, 215));
        var sent = Run(session, 6);

        var mushrooms = sent.Where(s => Creates(s.Message, Mushroom1)).ToList();
        Assert.True(mushrooms.Count >= 6);
        // The first cast: 9 cells from the caster towards the player (origin 6), then 8 cells a wave along target − origin
        // (direction 3: back past the origin when the player stands within those 9 cells, as the client places it).
        var cast = sent.Last(s => s.At <= mushrooms[0].At && s.Message[0] == 0x01 && s.Message[1] == 0xc8);   // its 0x1c8
        var caster = session.MonsterCell(0, cast.At);
        var cells = mushrooms.Take(6).Select(s => CellOf(s.Message)).ToList();
        Assert.All(cells, c => Assert.Equal(200, c.Y));
        Assert.InRange(Math.Abs(cells[0].X - caster.X), 9 - 3, 9 + 3);    // origin 6 (the caster walks between ticks)
        Assert.True(Math.Sign(200 - caster.X) == Math.Sign(cells[0].X - caster.X));
        int step = 8 * Math.Sign(200 - cells[0].X);
        Assert.Equal(Enumerable.Range(0, 6).Select(w => (cells[0].X + step * w, 200)), cells);
        Assert.InRange(mushrooms[5].At - mushrooms[0].At, 5 * 0.5 / 6 - 0.05, 5 * 0.5 / 6 + 0.05);
        Assert.Contains(sent, s => s.At >= mushrooms[0].At + 1 - 0.06 && s.Message[0] == 0x02 && s.Message[1] == 0xfa);
    }

    [Fact]
    public void The_spriggans_beam_places_a_pod_on_its_target_and_the_pod_spell_hits()
    {
        var session = InWorld(true, Monster(TwigId, 215));
        var sent = Run(session, 6);

        var pod = sent.First(s => Creates(s.Message, Pod));
        Assert.Equal((200, 200), CellOf(pod.Message));                     // the beam's end: the action's target location
        Assert.True(session.PlayerLife < 50000);
        Assert.Contains(sent, s => s.At >= pod.At + 0.416 - 0.06 && s.Message[0] == 0x02 && s.Message[1] == 0xfa);
    }

    [Fact]
    public void With_the_switch_off_no_object_is_created()
    {
        Assert.DoesNotContain(Run(InWorld(false, Monster(FungalmancerId, 215)), 6), s => Creates(s.Message, Mushroom1));
        Assert.DoesNotContain(Run(InWorld(false, Monster(TwigId, 215)), 6), s => Creates(s.Message, Pod));
    }
}
