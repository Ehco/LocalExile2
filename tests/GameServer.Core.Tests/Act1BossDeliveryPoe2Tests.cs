using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

// Only these switch writers need exclusive access. Other boss and monster tests
// read the process-wide flags while ticking or constructing their sessions.
[CollectionDefinition(nameof(Act1BossScripts), DisableParallelization = true)]
public sealed class Act1BossSwitchesCollection { }

/// <summary>
/// How the Act 1 bosses' GeometryTrigger skills reach the client (Agents/docs/poe2-act1-bosses.md): the line shape, the
/// random direction, the jitter and the retrying placement of the client's GeometryTrigger action (0x141a0bc61,
/// 0x141a0ac06, 0x141a0b4ba, 0x141a0b042), and per boss what the server does at the trigger points: the Miller's Drowned,
/// the Brambleghast's vine cascade (S→C 0x1f9) and volatile trees (the spawner object, then the tree), the Rust King's
/// ring of soldiers and Candlemass's candle barrage. The rows are bosses.json's (spawned_objects.py, build 26744644).
/// </summary>
[Collection(nameof(Act1BossScripts))]
public class Act1BossDeliveryPoe2Tests
{
    static double Distance((int X, int Y) a, (int X, int Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    static GeometryTriggerData Row(int row, int waves, int durationMs, int shape, int origin, int outer, int inner, int arc, int direction,
        int mode, GeometryTriggerGenerator angle, GeometryTriggerGenerator distance, float exponent = 0, bool addOuter = false,
        int jitter = 0, bool noReach = false, bool retry = false, int effect = 1, string? effectId = "Part") =>
        new(row, effect, effectId, waves, durationMs, shape, origin, outer, inner, arc, direction, 0, mode, angle, distance, exponent, 0,
            addOuter, jitter, false, noReach, retry, [0, 0], 0, false);

    // GTAzmeriCarnivorousPlantVineCascade (530), GTManorGargoyleProjectileBarrage (500), GTSwollenMillerZombieSummon (492),
    // GTCarnivorousPlantBossVolatileTrees (533), RustKingBossSummonSkeletonsGT (357).
    static readonly GeometryTriggerData VineCascade = Row(530, 5, 1500, 3, 3, 106, 6, 0, 6, 2, new(1, false, 1, 0, 0), new(2, false, 1, 0, 0), addOuter: true);
    static readonly GeometryTriggerData CandleBarrage = Row(500, 100, 0, 3, 4, 140, 100, 0, 4, 3, new(1, false, 4, 0, 0), new(1, false, 1, 0, 0),
        exponent: 2, jitter: 15, noReach: true);
    static readonly GeometryTriggerData Drowned = Row(492, 10, 2000, 4, 2, 70, 25, 0, 7, 2, new(2, false, 1, 0, 0), new(1, false, 1, 0, 0), retry: true);
    static readonly GeometryTriggerData VolatileTrees = Row(533, 9, 0, 4, 4, 27, 7, 260, 6, 3, new(1, false, 1, 0, 0), new(2, false, 1, 0, 0),
        noReach: true, retry: true);
    static readonly GeometryTriggerData Soldiers = Row(357, 17, 0, 4, 2, 60, 55, 360, 2, 3, new(2, false, 1, 0, 0), new(3, false, 1, 0, 0), noReach: true);

    [Fact]
    public void The_vine_cascade_is_a_line_ahead_of_the_Brambleghast_a_fifth_of_its_length_a_wave()
    {
        Assert.True(VineCascade.Supported);
        // Origin 3 (his contact locator) stands at his cell; direction 6, his facing (+x).
        var run = new GeometryTriggerRun(VineCascade, caster: (100, 100), target: (130, 100), facing: (1, 0), new Random(2));
        for (int w = 0; w < 5; w++)
        {
            var p = Assert.Single(run.Wave(w));
            Assert.Equal(100 + (int)Math.Floor(w / 5.0 * 106 + 0.5), p.X);   // the wave's share × the length (no ½: +0x87 clear)
            Assert.InRange(p.Y, 97, 103);                                   // (a − ½) × the width 6 across
        }
    }

    [Fact]
    public void The_candle_barrage_is_centred_on_the_player_with_its_jitter()
    {
        Assert.True(CandleBarrage.Supported);
        var run = new GeometryTriggerRun(CandleBarrage, caster: (100, 100), target: (150, 100), facing: (1, 0), new Random(4));
        for (int w = 0; w < 20; w++)
        {
            var points = run.Wave(w);
            Assert.Equal(4, points.Count);                                  // the angle generator's count
            foreach (var p in points)
            {
                Assert.InRange(p.X, 150 - 70 - 4, 150 + 70 + 4);             // (√b − ½) × 140 along, ±√15 of jitter
                Assert.InRange(p.Y, 100 - 50 - 4, 100 + 50 + 4);             // (a − ½) × 100 across
            }
        }
    }

    [Fact]
    public void The_retrying_placement_draws_a_refused_point_again_and_keeps_only_reachable_ones()
    {
        Assert.True(Drowned.Supported);
        // Only 50 cells round the Miller are reachable: the random distance is drawn again (the angle, the wave's share,
        // is not random and stays), so every Drowned lands 25 to 50 cells out.
        var run = new GeometryTriggerRun(Drowned, caster: (100, 100), target: (120, 100), facing: (1, 0), new Random(7));
        int placed = 0;
        for (int w = 0; w < 10; w++)
        {
            foreach (var p in run.Wave(w, q => Distance(q, (100, 100)) <= 50))
            {
                placed++;
                Assert.InRange(Distance(p, (100, 100)), 24, 50);
            }
        }
        Assert.Equal(10, placed);
        // Nothing reachable: no point (the reachability test is kept: +0x92 clear).
        var none = new GeometryTriggerRun(Drowned, (100, 100), (120, 100), (1, 0), new Random(7));
        Assert.Empty(none.Wave(0, _ => false));
        // A row that skips the test takes every point on its last try (VolatileTrees, +0x92 set).
        var forced = new GeometryTriggerRun(VolatileTrees, (100, 100), (120, 100), (1, 0), new Random(7));
        Assert.Single(forced.Wave(0, _ => false));
    }

    [Fact]
    public void The_Rust_Kings_soldiers_stand_evenly_round_him_at_the_arenas_edge()
    {
        Assert.True(Soldiers.Supported);
        var run = new GeometryTriggerRun(Soldiers, caster: (300, 300), target: (320, 300), facing: (1, 0), new Random(1));
        var angles = new List<double>();
        for (int w = 0; w < 17; w++)
        {
            var p = Assert.Single(run.Wave(w));
            Assert.InRange(Distance(p, (300, 300)), 54, 61);                 // 60 down to 55 cells (distance type 3: 1 − t)
            angles.Add(Math.Atan2(p.Y - 300, p.X - 300));
        }
        Assert.Equal(17, angles.Select(a => Math.Round(a, 1)).Distinct().Count());   // a full turn, w / 17 apart
    }

    [Fact]
    public void Rows_with_what_is_not_decoded_stay_unplaced()
    {
        Assert.False((VineCascade with { Origin = 6 }).Supported);       // ahead by row +0x40: not without the row's +0x40
        Assert.True((VineCascade with { Origin = 6, Ahead = 9 }).Supported);
        Assert.False((VineCascade with { StatScaled = true }).Supported); // the Rust King's cascades
        Assert.False((VineCascade with { FollowsSpeed = true }).Supported); // the Putrid Wolf's icicles
        Assert.False((VineCascade with { Mode = 4 }).Supported);
        Assert.False((VineCascade with { Effect = -16843010, EffectId = null }).HasPart);   // Geonor's frost walls
    }

    // ---- The fights ---------------------------------------------------------------------------------------------------

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level = new(5, 40, 10, 10, 0, 0, 0);

    const string Generators = "\"angle\":{\"type\":%AT%,\"mirror\":false,\"count\":%AC%,\"growth\":0.0,\"step\":0},\"distance\":{\"type\":%DT%,\"mirror\":false,\"count\":1,\"growth\":0.0,\"step\":0}";

    static string Trigger(int row, int effect, string effectId, int waves, int durationMs, int shape, int origin, int outer, int inner, int arc,
        int direction, int mode, int angleType, int angleCount, int distanceType, float exponent = 0, bool addOuter = false, int jitter = 0,
        bool noReach = false, bool retry = false) =>
        $"{{\"row\":{row},\"effect\":{effect},\"effectId\":\"{effectId}\",\"waves\":{waves},\"durationMs\":{durationMs},\"shape\":{shape},"
        + $"\"origin\":{origin},\"outer\":{outer},\"inner\":{inner},\"arc\":{arc},\"direction\":{direction},\"turn\":0,\"mode\":{mode},"
        + Generators.Replace("%AT%", $"{angleType}").Replace("%AC%", $"{angleCount}").Replace("%DT%", $"{distanceType}")
        + $",\"exponent\":{exponent.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"delayMs\":0,\"addOuter\":{(addOuter ? "true" : "false")},"
        + $"\"jitter\":{jitter},\"statScaled\":false,\"noReachCheck\":{(noReach ? "true" : "false")},\"retry\":{(retry ? "true" : "false")},"
        + "\"offset\":[0,0],\"randomOffset\":0,\"followsSpeed\":false}";

    static string Boss(string id, int row, string name, string skills) =>
        $"{{\"id\":\"{id}\",\"row\":{row},\"name\":\"{name}\",\"areas\":[{{\"area\":\"G1_1\",\"level\":5}}],\"killFlag\":null,\"bar\":true,\"skills\":[{skills}]}}";

    const string Melee = "{\"effect\":1199,\"id\":\"MeleeAtAnimationSpeedBoss\",\"active\":\"melee\",\"castMs\":1000,\"levels\":[[1,500,600]]}";

    static Poe2AnimationClips Clips(string variety, string ao, string key, string clip, int length, int[] contacts) => new(
        new Dictionary<string, Poe2AnimationClips.Variety>
        {
            [variety] = new([ao], false, true, new Dictionary<string, Poe2AnimationClips.Key> { [key] = new([new Poe2AnimationClips.Entry(clip)]) }),
        },
        new Dictionary<string, Poe2AnimationClips.Rig>
        {
            [ao] = new(null, new() { [clip] = new(length, new() { ["contact"] = contacts }) }),
        },
        []);

    static Poe2Monster Monster(Poe2Bosses table, string id, ushort row, int x, uint life, bool dormant = false)
    {
        string[] states = ["boss_life_bar", "disable_life_bar", "first_aggro", "dead"];
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: states,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1,
            AttackLevels: [[1, 500, 600]]);
        var attack = Poe2Monsters.AttackOf(v, Level);
        IReadOnlyList<GrantedSkillPoe2> skills = table.Find(id) is { } boss ? Poe2Bosses.SkillsFor(boss, 5, attack) : [Poe2Monsters.Skill(attack!)];
        return new Poe2Monster(id, row, 5, new MonsterObjectPoe2(x, 200, life, v.Components, SharedStates: states, Skills: skills),
            v, Level, attack) { Dormant = dormant };
    }

    // A boss at (215, 200), the player at (200, 200), the boss using only `move`, with `adds` dormant monsters.
    static InstanceSessionPoe2 Fight(string json, string boss, BossMovePoe2 move, Poe2AnimationClips clips, string? add = null, int adds = 0,
        Func<int, int, bool>? walkable = null)
    {
        var table = Poe2Bosses.Parse(json);
        var monsters = new List<Poe2Monster> { Monster(table, boss, 1, 215, 100000) };
        for (int n = 0; n < adds; n++) monsters.Add(Monster(table, add!, 2, 215, 50, dormant: true));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: monsters, random: new Random(3), walkable: walkable) { BossTable = table, AnimationClips = clips };
        session.OverrideBoss(boss, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [move with { CooldownSeconds = 1000 }] }] });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static List<(double T, byte[] M)> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.01)
    {
        var sent = new List<(double, byte[])>();
        for (double t = from; t <= to + 1e-9; t += step) foreach (var m in s.Tick(t)) sent.Add((t, m));
        return sent;
    }

    // The monsters 1..n woken between the times: when, and the cell they were woken at (before they walk).
    static Dictionary<int, (double T, (int X, int Y) Cell)> Woken(InstanceSessionPoe2 s, int n, double from, double to, double step = 0.01)
    {
        var woken = new Dictionary<int, (double, (int, int))>();
        for (double t = from; t <= to + 1e-9; t += step)
        {
            s.Tick(t).ToList();
            for (int k = 1; k <= n; k++)
                if (!woken.ContainsKey(k) && !s.IsDormant(k)) woken[k] = (t, s.MonsterCell(k, t));
        }
        return woken;
    }

    // The time of the boss's first action (its move's 0x1c8; the fight starts at the first tick, the move at the next decision).
    static double ActionAt(List<(double T, byte[] M)> sent) => sent.First(x => Is(x.M, 0x1c8)).T;

    static bool Is(byte[] m, ushort id) => BinaryPrimitives.ReadUInt16BigEndian(m) == id;
    // A 0x1f9's skill id (after the 13-byte object header).
    static uint TriggeredSkill(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(13));

    static BossMovePoe2 MoveOf(BossScriptPoe2 script, string effect) => script.Phases.SelectMany(p => p.Moves).First(m => m.Effect == effect);

    [Fact]
    public void The_Miller_raises_ten_Drowned_round_him_over_two_seconds_from_his_roar()
    {
        string json = "{\"bosses\":[" + Boss(Act1BossScripts.Miller, 1, "The Bloated Miller", Melee
            + ",{\"effect\":1848,\"id\":\"SSMMillerZombieHoardSpawn\",\"active\":\"summon_specific_monsters_on_target\",\"castMs\":1000,\"levels\":[[1,0,0]]}"
            + ",{\"effect\":6212,\"id\":\"GTSwollenMillerZombieSummon\",\"active\":\"geometry_trigger\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"SummonMinion\",\"trigger\":"
            + Trigger(492, 1848, "SSMMillerZombieHoardSpawn", 10, 2000, 4, 2, 70, 25, 0, 7, 2, 2, 1, 1, retry: true) + "}") + "]}";
        var clips = Clips(Act1BossScripts.Miller, "Metadata/Monsters/SwollenMiller/SwollenMiller.ao", "SummonMinion", "get_angry_01", 2500, [928]);
        var move = MoveOf(Act1BossScripts.MillerScript, "GTSwollenMillerZombieSummon");
        Assert.Equal(10, Act1BossScripts.MillerScript.Adds.Single().Count);
        var session = Fight(json, Act1BossScripts.Miller, move, clips, Act1BossScripts.MillerDrowned, adds: 12);
        Run(session, 0, 0.9);
        Assert.All(Enumerable.Range(1, 12), k => Assert.True(session.IsDormant(k)));   // none before the contact (928 ms)
        var woken = Woken(session, 12, 0.91, 3.5);
        Assert.Equal(10, woken.Count);                                                  // ten waves of one
        // From the roar's action (0.25 s) the contact at 928 ms, then one every 0.2 s.
        Assert.InRange(woken.Values.Min(w => w.T), 1.17, 1.19);
        Assert.InRange(woken.Values.Max(w => w.T), 2.97, 2.99);
        foreach (var (_, cell) in woken.Values) Assert.InRange(Distance(cell, (215, 200)), 24, 71);
    }

    const string Brambleghast = Act1BossScripts.Brambleghast;

    [Fact]
    public void The_Brambleghasts_vine_cascade_runs_its_part_on_the_client_at_five_points_ahead_of_him()
    {
        string json = "{\"bosses\":[" + Boss(Brambleghast, 1, "The Brambleghast", Melee
            + ",{\"effect\":6242,\"id\":\"GTAzmeriCarnivorousPlantVineCascade\",\"active\":\"geometry_trigger\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"SpellAreaOfEffectFire\",\"cooldownMs\":16500,\"trigger\":"
            + Trigger(530, 3577, "GAAzmeriCarnivorousPlantVineCascade", 5, 1500, 3, 3, 106, 6, 0, 6, 2, 1, 1, 2, addOuter: true) + "}"
            + ",{\"effect\":3577,\"id\":\"GAAzmeriCarnivorousPlantVineCascade\",\"active\":\"geometry_attack\",\"castMs\":1000,\"levels\":[[1,0,0]],\"multiplier\":2500}") + "]}";
        var clips = Clips(Brambleghast, "Metadata/Monsters/CarnivorousPlantEater/CarnivorousPlantEater.ao", "SpellAreaOfEffectFire",
            "root_cascade_01", 4166, [921]);
        var move = MoveOf(Act1BossScripts.BrambleghastScript, "GTAzmeriCarnivorousPlantVineCascade");
        var session = Fight(json, Brambleghast, move, clips);
        var sent = Run(session, 0, 3);
        var parts = sent.Where(x => Is(x.M, InstanceSkillsPoe2.TriggeredActionId)).ToList();
        Assert.Equal(5, parts.Count);                                    // five waves of one vine eruption
        Assert.All(parts, x => Assert.Equal(0x104u, TriggeredSkill(x.M)));   // the GA's Actor skill id (third skill)
        double start = ActionAt(sent);
        Assert.InRange(parts[0].T - start, 0.91, 0.94);                  // the clip's contact, then every 0.3 s
        Assert.InRange(parts[4].T - start, 2.11, 2.14);
        // The first vine erupts at his cell, next to the player: it hits.
        Assert.Contains(sent, x => Is(x.M, InstanceSkillsPoe2.ActionHitId));
    }

    [Fact]
    public void Without_the_switch_the_cascade_sends_no_triggered_action_but_still_hits()
    {
        bool previous = Act1BossScripts.TriggeredPartActions;
        try
        {
            Act1BossScripts.TriggeredPartActions = false;
            string json = "{\"bosses\":[" + Boss(Brambleghast, 1, "The Brambleghast", Melee
                + ",{\"effect\":6242,\"id\":\"GTAzmeriCarnivorousPlantVineCascade\",\"active\":\"geometry_trigger\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"SpellAreaOfEffectFire\",\"trigger\":"
                + Trigger(530, 3577, "GAAzmeriCarnivorousPlantVineCascade", 5, 1500, 3, 3, 106, 6, 0, 6, 2, 1, 1, 2, addOuter: true) + "}"
                + ",{\"effect\":3577,\"id\":\"GAAzmeriCarnivorousPlantVineCascade\",\"active\":\"geometry_attack\",\"castMs\":1000,\"levels\":[[1,0,0]]}") + "]}";
            var clips = Clips(Brambleghast, "Metadata/Monsters/CarnivorousPlantEater/CarnivorousPlantEater.ao", "SpellAreaOfEffectFire",
                "root_cascade_01", 4166, [921]);
            var sent = Run(Fight(json, Brambleghast, MoveOf(Act1BossScripts.BrambleghastScript, "GTAzmeriCarnivorousPlantVineCascade"), clips), 0, 3);
            Assert.DoesNotContain(sent, x => Is(x.M, InstanceSkillsPoe2.TriggeredActionId));
            Assert.Contains(sent, x => Is(x.M, InstanceSkillsPoe2.ActionHitId));
        }
        finally { Act1BossScripts.TriggeredPartActions = previous; }
    }

    const string Spawner = "Metadata/Monsters/CarnivorousPlantEater/OldForest/TreeVolatileSpawner";

    [Fact]
    public void The_Brambleghasts_volatile_trees_grow_from_a_server_spawner_and_stand_up_when_its_clip_ends()
    {
        string json = "{\"bosses\":[" + Boss(Brambleghast, 1, "The Brambleghast", Melee
            + ",{\"effect\":6246,\"id\":\"GTCarnivorousPlantBossVolatileTrees\",\"active\":\"geometry_trigger\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"SpellAreaOfEffectLightning\",\"trigger\":"
            + Trigger(533, 5943, "SOCarnivorousPlantBossVolatileTrees", 9, 0, 4, 4, 27, 7, 260, 6, 3, 1, 1, 2, noReach: true, retry: true) + "}"
            + ",{\"effect\":5943,\"id\":\"SOCarnivorousPlantBossVolatileTrees\",\"active\":\"spawn_object\",\"castMs\":1000,\"levels\":[[1,0,0]],\"spawn\":"
            + "{\"row\":74,\"placement\":4,\"orientation\":7,\"serverSpawns\":true,\"objects\":[{\"id\":\"SOCarnivorousPlantBossVolatileTrees\",\"type\":\"" + Spawner
            + "\",\"components\":[\"Positioned\",\"Animated\",\"Preload\"],\"sharedStates\":[],\"sharedTimers\":0,"
            + "\"model\":\"Metadata/Effects/Spells/monsters_effects/Act1_FOUR/CarnivorousPlantEater/volatile_root.ao\",\"clip\":\"seed_drop_01\",\"clipMs\":4000,\"contactMs\":[]}]}}") + "]}";
        var clips = Clips(Brambleghast, "Metadata/Monsters/CarnivorousPlantEater/CarnivorousPlantEater.ao", "SpellAreaOfEffectLightning",
            "wall_02", 5766, [2700, 2700, 3600, 3600, 4725, 4725]);
        var move = MoveOf(Act1BossScripts.BrambleghastScript, "GTCarnivorousPlantBossVolatileTrees");
        var session = Fight(json, Brambleghast, move, clips, Act1BossScripts.VolatileOrchard, adds: 6);
        var sent = Run(session, 0, 6);
        var spawners = sent.Where(x => Is(x.M, 0x2f7) && BinaryPrimitives.ReadUInt32BigEndian(x.M.AsSpan(13)) == InstanceEntities.ObjectTypeHash(Spawner)).ToList();
        Assert.Equal(6, spawners.Count);                                 // one per contact of wall_02 (mode 3)
        double start = ActionAt(sent);
        Assert.InRange(spawners[0].T - start, 2.69, 2.72);
        Assert.All(Enumerable.Range(1, 6), k => Assert.True(session.IsDormant(k)));   // the trees wait for seed_drop_01 (4 s)
        var trees = Woken(session, 6, 6.01, 10);
        Assert.Equal(6, trees.Count);
        Assert.InRange(trees.Values.Min(w => w.T) - start, 6.69, 6.72);  // the first spawner's clip over
        foreach (var (_, cell) in trees.Values) Assert.InRange(Distance(cell, (200, 200)), 6, 28);   // 7–27 cells from the player
    }

    [Fact]
    public void The_Rust_King_raises_a_soldier_at_each_contact_of_his_summon_on_a_ring_round_him()
    {
        const string king = Act1BossScripts.RustKing;
        string json = "{\"bosses\":[" + Boss(king, 1, "The Rust King", Melee
            + ",{\"effect\":1920,\"id\":\"RustKingBossSummonSkeleton\",\"active\":\"summon_specific_monsters_on_target\",\"castMs\":1000,\"levels\":[[1,0,0]]}"
            + ",{\"effect\":6905,\"id\":\"RustKingBossSummonSkeletonsGT\",\"active\":\"geometry_trigger\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"RainOfArrows\",\"trigger\":"
            + Trigger(357, 1920, "RustKingBossSummonSkeleton", 17, 0, 4, 2, 60, 55, 360, 2, 3, 2, 1, 3, noReach: true) + "}") + "]}";
        int[] contacts = [690, 690, 800, 910, 1020, 1130, 1240, 1360, 1470, 1580, 1690, 1800, 1910, 2030, 2140, 2250, 2360, 2470];
        var clips = Clips(king, "Metadata/Monsters/RustKing/TheRustKing.ao", "RainOfArrows", "sword_summon_01", 3000, contacts);
        var move = MoveOf(Act1BossScripts.RustKingScript, "RustKingBossSummonSkeletonsGT");
        Assert.Equal(17, Act1BossScripts.RustKingScript.Adds.First().Count);
        var session = Fight(json, king, move, clips, Act1BossScripts.RustKingSoldier, adds: 20);
        var woken = Woken(session, 20, 0, 3);
        Assert.Equal(17, woken.Count);                                   // 17 waves on the clip's first 17 contacts
        foreach (var (_, cell) in woken.Values) Assert.InRange(Distance(cell, (215, 200)), 54, 61);
    }

    [Fact]
    public void A_soldier_placed_in_a_wall_stands_on_the_nearest_walkable_cell()
    {
        const string king = Act1BossScripts.RustKing;
        string json = "{\"bosses\":[" + Boss(king, 1, "The Rust King", Melee
            + ",{\"effect\":1920,\"id\":\"RustKingBossSummonSkeleton\",\"active\":\"summon_specific_monsters_on_target\",\"castMs\":1000,\"levels\":[[1,0,0]]}"
            + ",{\"effect\":6905,\"id\":\"RustKingBossSummonSkeletonsGT\",\"active\":\"geometry_trigger\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"RainOfArrows\",\"trigger\":"
            + Trigger(357, 1920, "RustKingBossSummonSkeleton", 17, 0, 4, 2, 60, 55, 360, 2, 3, 2, 1, 3, noReach: true) + "}") + "]}";
        var clips = Clips(king, "Metadata/Monsters/RustKing/TheRustKing.ao", "RainOfArrows", "sword_summon_01", 3000, [690]);
        // Walkable within 58 cells of the king: the ring at 55–60 is partly in the wall.
        var session = Fight(json, king, MoveOf(Act1BossScripts.RustKingScript, "RustKingBossSummonSkeletonsGT"), clips,
            Act1BossScripts.RustKingSoldier, adds: 2, walkable: (x, y) => Distance((x, y), (215, 200)) <= 58);
        Run(session, 0, 1.5);
        int k = Assert.Single(Enumerable.Range(1, 2), j => !session.IsDormant(j));
        Assert.True(Distance(session.MonsterCell(k, 1.5), (215, 200)) <= 58);
    }

    [Fact]
    public void Candlemass_fires_four_candles_at_each_contact_of_his_barrage_and_they_hit_where_they_land()
    {
        const string boss = Act1BossScripts.Candlemass;
        string json = "{\"bosses\":[" + Boss(boss, 1, "Candlemass", Melee
            + ",{\"effect\":2395,\"id\":\"MMSManorGargoyleCandleProjectile\",\"active\":\"monster_mortar\",\"castMs\":1000,\"levels\":[[1,0,0]]}"
            + ",{\"effect\":6106,\"id\":\"GTManorGargoyleProjectileBarrage\",\"active\":\"geometry_trigger\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"SpellAreaOfEffectFire\",\"trigger\":"
            + Trigger(500, 2395, "MMSManorGargoyleCandleProjectile", 100, 0, 3, 4, 140, 100, 0, 4, 3, 1, 4, 1, exponent: 2, jitter: 15, noReach: true) + "}") + "]}";
        int[] contacts = [.. Enumerable.Range(0, 20).Select(n => 2067 + 100 * n)];
        var clips = Clips(boss, "Metadata/Monsters/Gargoyle/GargoyleBoss/ManorGargoyleBoss.ao", "SpellAreaOfEffectFire", "crouch_forward_01", 5066, contacts);
        var move = MoveOf(Act1BossScripts.CandlemassScript, "GTManorGargoyleProjectileBarrage");
        var session = Fight(json, boss, move, clips);
        var sent = Run(session, 0, 9);
        var candles = sent.Where(x => Is(x.M, InstanceSkillsPoe2.TriggeredActionId)).ToList();
        Assert.Equal(80, candles.Count);                                 // 20 contacts × 4
        Assert.All(candles, x => Assert.Equal(0x103u, TriggeredSkill(x.M)));   // MMSManorGargoyleCandleProjectile
        Assert.InRange(candles[0].T - ActionAt(sent), 2.05, 2.08);
    }
}
