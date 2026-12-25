using System.Buffers.Binary;
using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// The bosses' body moves (BossBodyMovesPoe2; Agents/docs/poe2-act1-bosses.md, "Body moves"): where the client's
/// DashToTarget action ends (0x141b0e240) and when it moves (leave_ground → hit_ground, 0x141b0d9e0), the Teleport
/// action's jump to the 0x1c8's target cell at its first contact (0x141517c10 / 0x141517420), the record stats the
/// client reads them from, and the Act 1 hand-overs that play the old form's transform action with the new form's Emerge.
/// </summary>
public class BossBodyMovesPoe2Tests(Xunit.Abstractions.ITestOutputHelper output)
{
    static double Distance((int X, int Y) a, (int X, int Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    // ---- The client's arithmetic ---------------------------------------------------------------------------------------

    [Fact]
    public void The_Putrid_Wolfs_jump_lands_fifteen_cells_short_but_leaps_at_least_twenty_five()
    {
        // DTTBaronBossCorruptWolfJump: leap_slam_minimum_distance 25, walk_emerge_extra_distance −15.
        Assert.Equal((225, 200), BossBodyMovesPoe2.DashDestination((200, 200), (240, 200), 25, 0, -15));   // 40 − 15
        Assert.Equal((210, 200), BossBodyMovesPoe2.DashDestination((200, 200), (205, 200), 25, 0, -15));   // max(5, 25) − 15
        Assert.Equal((200, 200), BossBodyMovesPoe2.DashDestination((200, 200), (200, 200), 25, 0, -15));   // on its target: nowhere
    }

    [Fact]
    public void Dravens_dash_is_cut_to_its_travel_and_ends_eleven_short()
    {
        // DTTHusbandDash: 46 minimum, 64 maximum, −11.
        Assert.Equal((253, 200), BossBodyMovesPoe2.DashDestination((200, 200), (300, 200), 46, 64, -11));   // min(100, 64) − 11
        Assert.Equal((235, 200), BossBodyMovesPoe2.DashDestination((200, 200), (210, 200), 46, 64, -11));   // max(10, 46) − 11
        // The vector is scaled with the client's half-up rounding (0x14016cc10): 3-4-5 to 53 → (31.8, 42.4).
        Assert.Equal((232, 242), BossBodyMovesPoe2.DashDestination((200, 200), (260, 280), 46, 64, -11));
    }

    [Fact]
    public void A_leap_shorter_than_its_negative_extra_goes_to_the_target_itself()
    {
        // The Crowbell's DTT: no minimum, −7; a player 5 cells away is not passed by the "d > −extra" test (0x141b0e558).
        Assert.Equal((205, 200), BossBodyMovesPoe2.DashDestination((200, 200), (205, 200), 0, 0, -7));
        Assert.Equal((213, 200), BossBodyMovesPoe2.DashDestination((200, 200), (220, 200), 0, 0, -7));
        Assert.Equal((230, 200), BossBodyMovesPoe2.DashDestination((200, 200), (220, 200), 0, 0, 10));     // a positive extra overshoots
    }

    [Fact]
    public void A_leap_stops_at_the_last_cell_the_line_walk_accepts()
    {
        Func<int, int, bool> wall = (x, _) => x < 215;
        Assert.Equal((214, 200), BossBodyMovesPoe2.DashDestination((200, 200), (240, 200), 25, 0, -15, wall));
        Assert.Equal((200, 200), BossBodyMovesPoe2.LastWalkable((200, 200), (210, 200), (_, _) => false));
    }

    [Fact]
    public void The_window_runs_from_leave_ground_to_the_next_hit_ground()
    {
        Assert.Equal((1.066, 1.499), BossBodyMovesPoe2.DashWindow([1.066], [1.499]));
        Assert.Equal((0.7, 1.3), BossBodyMovesPoe2.DashWindow([0.7], [0.2, 1.3]));
        Assert.Null(BossBodyMovesPoe2.DashWindow([0.7], null));
        Assert.Null(BossBodyMovesPoe2.DashWindow(null, [1.3]));
    }

    [Fact]
    public void The_body_move_classes_are_the_ActiveSkills_action_types()
    {
        Assert.Equal(BossBodyMoveKind.DashToTarget, BossBodyMovesPoe2.KindOf("dash_to_target"));
        Assert.Equal(BossBodyMoveKind.DashToTarget, BossBodyMovesPoe2.KindOf("dash_attack_to_target"));
        Assert.Equal(BossBodyMoveKind.Teleport, BossBodyMovesPoe2.KindOf("teleport"));
        Assert.Equal(BossBodyMoveKind.Teleport, BossBodyMovesPoe2.KindOf("teleport_no_los"));
        Assert.Equal(BossBodyMoveKind.None, BossBodyMovesPoe2.KindOf("shield_charge"));   // not decoded
        Assert.Equal(BossBodyMoveKind.None, BossBodyMovesPoe2.KindOf("empty_action_attack"));
    }

    [Fact]
    public void The_records_carry_the_stats_the_dash_reads_and_only_those()
    {
        var stats = new Dictionary<string, int>
        {
            ["walk_emerge_extra_distance"] = -15, ["leap_slam_minimum_distance"] = 25, ["skill_maximum_travel_distance"] = 0,
            ["attack_maximum_action_distance_+"] = 40,
        };
        var skill = new Poe2Bosses.Skill(6672, "DTTBaronBossCorruptWolfJump", "dash_to_target", 1000, [[1, 0, 0]], "DodgeForward", Stats: stats);
        var record = skill.RecordStats();
        (uint walk, uint leap) = Poe2Build.Is101 ? (0x179au, 0x29bau)
            : Poe2Build.Is100 ? (0x1799u, 0x29b9u) : (0x17e5u, 0x2a81u);
        Assert.Equal([(walk, -15), (leap, 25)], record);   // sorted by key; a 0 is not sent
        var melee = new Poe2Bosses.Skill(1, "Melee", "melee", 1000, [[1, 0, 0]], Stats: stats);
        Assert.Empty(melee.RecordStats());
        try
        {
            BossBodyMovesPoe2.Enabled = false;
            Assert.Empty(skill.RecordStats());
        }
        finally { BossBodyMovesPoe2.Enabled = true; }
    }

    // ---- The fights ----------------------------------------------------------------------------------------------------

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level = new(15, 134, 30, 10, 0, 0, 0);
    static readonly string[] States = ["boss_life_bar", "disable_life_bar", "first_aggro", "dead", "bb_visible", "bb_collidable",
        "big_wolf_time", "seen_phase_change", "removed", "transform_dialogue_option", "sitting", "seen_intro"];

    const string Melee = "{\"effect\":1199,\"id\":\"MeleeAtAnimationSpeedBoss\",\"active\":\"melee\",\"castMs\":1000,\"levels\":[[1,500,600]]}";

    static string Boss(string id, int row, string skills) =>
        $"{{\"id\":\"{id}\",\"row\":{row},\"name\":\"B\",\"areas\":[{{\"area\":\"G1_15\",\"level\":15}}],\"killFlag\":null,\"bar\":true,\"skills\":[{skills}]}}";

    static Poe2AnimationClips.Variety Variety(string ao, params (string Key, string Clip)[] keys) =>
        new([ao], false, true, keys.ToDictionary(k => k.Key, k => new Poe2AnimationClips.Key([new Poe2AnimationClips.Entry(k.Clip)])));

    static Poe2Monster Monster(Poe2Bosses table, string id, ushort row, int x, uint life, bool dormant = false)
    {
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: States,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1,
            AttackLevels: [[1, 500, 600]]);
        var attack = Poe2Monsters.AttackOf(v, Level);
        IReadOnlyList<GrantedSkillPoe2> skills = table.Find(id) is { } boss ? Poe2Bosses.SkillsFor(boss, 15, attack) : [Poe2Monsters.Skill(attack!)];
        return new Poe2Monster(id, row, 15, new MonsterObjectPoe2(x, 200, life, v.Components, SharedStates: States, Skills: skills),
            v, Level, attack) { Dormant = dormant };
    }

    static List<(double T, byte[] M)> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.01)
    {
        var sent = new List<(double, byte[])>();
        for (double t = from; t <= to + 1e-9; t += step) foreach (var m in s.Tick(t)) sent.Add((t, m));
        return sent;
    }

    static bool Is(byte[] m, ushort id) => BinaryPrimitives.ReadUInt16BigEndian(m) == id;

    // A 0x1c8's flags (bit 0x80: it names a target object), after the object id, 0 u32, 0 u8 and 0 u16.
    static ushort ActionFlags(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(2 + 4 + 4 + 1 + 2));

    // Follow one charge from its action start. The line fallback has a hit time but no landing event.
    // A wall before the player or an interrupted wind-up cancels damage. A wall behind the player does not.
    [Theory]
    [InlineData("SwollenMillerChargeNear", 8209, "shield_charge", 18, 800)]
    [InlineData("SwollenMillerChargeFar", 8211, "shield_charge", 40, 800)]
    [InlineData("TCSwollenMillerChargeEnraged", 3280, "table_charge", 32, 1000)]
    public void Sample_Miller_charge_windup_and_contact(string effect, int row, string active, int distance, int delayMs)
    {
        const string id = Act1BossScripts.Miller;
        var move = Act1BossScripts.MillerScript.Phases.SelectMany(p => p.Moves).First(m => m.Effect == effect);
        var skill = $$$"""
            {"effect":{{{row}}},"id":"{{{effect}}}","active":"{{{active}}}","castMs":1000,"levels":[[1,500,600]]}
            """;
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(id, 1, skill) + "]}");
        foreach (string scenario in new[] { "clear", "wall", "last-cell", "behind", "stun", "death" })
        {
            int wall = scenario switch { "wall" => 209, "last-cell" => 199 + distance, "behind" => 201 + distance, _ => -1 };
            var session = ChargeSession(table, move, distance, wall);
            session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
            int life = session.PlayerLife;
            int start = -1;
            int? contact = null;
            (int X, int Y)? hitCell = null;
            for (int ms = 0; ms <= 2000; ms++)
            {
                double now = ms / 1000.0;
                if (start >= 0 && ms == start + 200 && scenario is "stun" or "death")
                {
                    _ = session.DamageMonsterQuietly(0, scenario == "stun" ? 2000 : 20000, now).ToArray();
                    Assert.Equal(scenario == "stun", session.MonsterAlive(0));
                    if (scenario == "stun") Assert.True(session.MonsterHeavyStunned(0, now));
                }
                var messages = session.Tick(now);
                if (start < 0 && messages.Any(m => Is(m, InstanceSkillsPoe2.ActionStartedId)))
                {
                    start = ms;
                    Assert.Equal((200, 200), session.MonsterCell(0, now));
                }
                if (session.PlayerLife < life && contact is null)
                {
                    Assert.True(start >= 0);
                    contact = ms - start;
                    hitCell = session.MonsterCell(0, now);
                }
                if (scenario == "stun" && start >= 0 && ms == start + delayMs)
                    Assert.True(session.MonsterHeavyStunned(0, now));
                if (start >= 0 && ms == start + 1100) break;
            }
            Assert.InRange(start, 0, 900);
            if (scenario is "clear" or "behind")
            {
                Assert.Equal(delayMs, contact);
                Assert.Equal((200, 200), hitCell);
            }
            else Assert.Null(contact);
            var result = contact is int hit ? $"first life loss at +{hit} ms, boss at {hitCell}" : "no life loss";
            output.WriteLine($"{effect} {scenario}: start {start} ms (200,200), target ({200 + distance},200), " +
                $"{result}, loss {life - session.PlayerLife}, boss at +1100 ms {session.MonsterCell(0, (start + 1100) / 1000.0)}");
        }
    }

    // Live client, Steam build 27491293, the Miller charging west from (1247,1204) over open ground: the player's cell and
    // the last position of his body, in cells (Agents/docs/poe2-act1-bosses.md, "Live client").
    [Theory]
    [InlineData("Near", 1229, 1239.5)]
    [InlineData("Near", 1237, 1246.4)]   // begun within reach: he moved 1.1 cells
    [InlineData("Far", 1222, 1233.0)]
    [InlineData("Far", 1207, 1218.6)]
    [InlineData("Enraged", 1215, 1226.3)]
    [InlineData("Enraged", 1197, 1207.9)]
    public void A_charge_stops_on_contact_where_the_client_stops_it(string charge, int playerX, double measuredX)
    {
        var (cell, contact) = BossBodyMovesPoe2.ChargeStop((1247, 1204), (playerX, 1204), 5, (_, _) => 5);
        Assert.True(contact, charge);
        Assert.Equal(1204, cell.Y);
        Assert.InRange(cell.X + 0.5 - measuredX, -1.5, 1.5);
    }

    // The walk map's value falls by one a cell towards a wall, and the body stops where it falls below its size, although
    // the cells beyond are walkable. A smaller body goes on, and a wall behind the player changes nothing.
    [Theory]
    [InlineData(5, 209, 204, false)]
    [InlineData(3, 209, 206, false)]
    [InlineData(1, 209, 208, false)]
    [InlineData(5, 245, 229, true)]
    public void A_charge_stops_at_the_last_cell_with_room_for_the_body(int size, int wall, int stop, bool contact)
    {
        int Clearance(int x, int y) => Math.Min(5, Math.Abs(wall - x));
        Assert.Equal(((stop, 200), contact), BossBodyMovesPoe2.ChargeStop((200, 200), (240, 200), size, Clearance));
    }

    [Fact]
    public void A_charge_with_no_room_for_its_first_step_stays() =>
        Assert.Equal(((200, 200), false), BossBodyMovesPoe2.ChargeStop((200, 200), (240, 200), 5, (_, _) => 4));

    static InstanceSessionPoe2 ChargeSession(Poe2Bosses table, BossMovePoe2 move, int distance, int wall)
    {
        const string id = Act1BossScripts.Miller;
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200 + distance, 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Monster(table, id, 1, 200, 10000)], random: new Random(2),
            walkable: (x, _) => x != wall)
        {
            BossTable = table, StunBar = true,
            HitTypes = new Poe2HitTypes([.. Enumerable.Repeat((100, 50), 20)],
                new Dictionary<string, Poe2HitTypes.VarietyHits>()),
        };
        session.OverrideBoss(id, new BossScriptPoe2
        {
            Intro = new BossIntroPoe2 { TriggerCells = 50, Seconds = 0.1 },
            Phases = [new BossPhasePoe2("charge") { Moves = [move with { CooldownSeconds = 8 }] }],
        });
        return session;
    }

    [Theory]
    [InlineData(-1, false, null)]
    [InlineData(209, false, "blocked")]
    [InlineData(-1, true, "interrupted")]
    public void Charge_trace_distinguishes_a_contact_check_from_a_landing(int wall, bool stun, string? refusal)
    {
        const string effect = "SwollenMillerChargeNear";
        const string skill = """{"effect":8209,"id":"SwollenMillerChargeNear","active":"shield_charge","castMs":1000,"levels":[[1,500,600]]}""";
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(Act1BossScripts.Miller, 1, skill) + "]}");
        var move = Act1BossScripts.MillerScript.Phases.SelectMany(p => p.Moves).First(m => m.Effect == effect);
        var session = ChargeSession(table, move, 18, wall);
        var dir = Directory.CreateTempSubdirectory("charge-");
        try
        {
            using (var trace = new CombatMeasurementPoe2(dir.FullName, "test", "fixture", new { }))
            {
                session.AttachMeasurement(trace);
                session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
                Assert.Contains(Run(session, 0, 0.5), row => Is(row.M, InstanceSkillsPoe2.ActionStartedId));
                if (stun) _ = session.DamageMonsterQuietly(0, 2000, 0.5).ToArray();
                Run(session, 0.51, 1.4);
            }
            var events = File.ReadLines(Assert.Single(dir.GetFiles()).FullName)
                .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            JsonElement Event(string name) => Assert.Single(events, e => e.GetProperty("kind").GetString() == name);
            var start = Event("boss_charge_start");
            var check = Event("boss_charge_check");
            var data = check.GetProperty("data");
            Assert.Equal(0.8, check.GetProperty("t").GetDouble() - start.GetProperty("t").GetDouble(), 5);
            Assert.Equal(start.GetProperty("skill").GetUInt32(), check.GetProperty("skill").GetUInt32());
            Assert.Equal(start.GetProperty("data").GetProperty("sequence").GetUInt16(), data.GetProperty("sequence").GetUInt16());
            Assert.Equal(effect, data.GetProperty("effect").GetString());
            Assert.Equal(refusal, data.GetProperty("refusal").GetString());
            Assert.Equal(refusal is null, data.GetProperty("life_lost").GetInt32() > 0);
            Assert.Equal(200, data.GetProperty("boss").GetProperty("X").GetInt32());
            Assert.Equal(JsonValueKind.Null, data.GetProperty("landing").ValueKind);
            Assert.Equal(0, Event("end").GetProperty("data").GetProperty("dropped").GetInt32());
        }
        finally { dir.Delete(recursive: true); }
    }

    const string Wolf = Act1BossScripts.PutridWolf;
    const string WolfAo = "Metadata/Monsters/Baron/Phase3/BaronPhase3.ao";

    static InstanceSessionPoe2 WolfJump(int wolfX, Func<int, int, bool>? walkable = null)
    {
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(Wolf, 1546, Melee
            + ",{\"effect\":6672,\"id\":\"DTTBaronBossCorruptWolfJump\",\"active\":\"dash_to_target\",\"castMs\":1000,\"levels\":[[1,0,0]],"
            + "\"animation\":\"DodgeForward\",\"cooldownMs\":9000,\"stats\":{\"walk_emerge_extra_distance\":-15,\"leap_slam_minimum_distance\":25}}") + "]}");
        var clips = new Poe2AnimationClips(
            new() { [Wolf] = Variety(WolfAo, ("DodgeForward", "attack_jump_01")) },
            new() { [WolfAo] = new(null, new() { ["attack_jump_01"] = new(2233, new() { ["leave_ground"] = [1066], ["hit_ground"] = [1499], ["dash_slash"] = [1540] }) }) },
            []);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: [Monster(table, Wolf, 1, wolfX, 100000)], random: new Random(3), walkable: walkable) { BossTable = table, AnimationClips = clips };
        var jump = Act1BossScripts.PutridWolfScript.Phases[0].Moves.First(m => m.Effect == "DTTBaronBossCorruptWolfJump");
        session.OverrideBoss(Wolf, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [jump with { CooldownSeconds = 1000 }] }] });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void The_Putrid_Wolf_leaps_between_leave_ground_and_hit_ground_and_its_hit_lands_where_it_lands()
    {
        // 38 cells away: within the move's 25–40.
        var session = WolfJump(238);
        var sent = Run(session, 0, 0.5);
        var action = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId));
        double start = action.T;
        Assert.NotEqual(0, ActionFlags(action.M) & 0x80);                // the player as its target object
        sent.Clear();
        sent.AddRange(Run(session, 0.51, start + 1.0));
        Assert.Equal((238, 200), session.MonsterCell(0, start + 1.0));    // still before leave_ground (1066 ms)
        sent.AddRange(Run(session, start + 1.01, start + 1.3));
        double mid = session.MonsterCell(0, start + 1.3).X;
        Assert.InRange(mid, 224, 237);                                    // on its way (a straight line, no walk message)
        sent.AddRange(Run(session, start + 1.31, start + 2.2));
        // It leaps 38 − 15 = 23 cells (walk_emerge_extra_distance shortens the leap): it lands 15 short of the player.
        Assert.Equal((215, 200), session.MonsterCell(0, start + 2.2));
        Assert.DoesNotContain(sent, x => Is(x.M, 0x64));                  // the client moves it itself
        // Its slash reaches the 15 cells it stops short: the hit at hit_ground (1499 ms), not the script's 1.0 s.
        var hit = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionHitId));
        Assert.InRange(hit.T - start, 1.49, 1.52);
    }

    [Fact]
    public void A_wolf_at_its_minimum_leaps_the_minimum_less_the_extra()
    {
        // 25 cells: max(25, 25) − 15 = 10.
        var session = WolfJump(225);
        var sent = Run(session, 0, 2.5);
        double start = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId)).T;
        Assert.Equal((215, 200), session.MonsterCell(0, start + 2.0));
    }

    [Fact]
    public void A_leap_into_a_wall_stops_at_the_last_walkable_cell()
    {
        var session = WolfJump(238, walkable: (x, _) => x >= 230);
        var sent = Run(session, 0, 2.5);
        double start = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId)).T;
        Assert.Equal((230, 200), session.MonsterCell(0, start + 2.0));
    }

    [Fact]
    public void Without_the_switch_the_wolf_stays_where_the_server_has_it()
    {
        try
        {
            BossBodyMovesPoe2.Enabled = false;
            var session = WolfJump(238);
            var sent = Run(session, 0, 2.5);
            double start = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId)).T;
            Assert.Equal((238, 200), session.MonsterCell(0, start + 2.0));
        }
        finally { BossBodyMovesPoe2.Enabled = true; }
    }

    [Fact]
    public void The_Devourer_teleports_under_the_player_at_its_first_contact_naming_no_target_object()
    {
        const string devourer = Act1BossScripts.Devourer;
        const string ao = "Metadata/Monsters/MudBurrower/MudBurrowerHead.ao";
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(devourer, 169, Melee
            + ",{\"effect\":6904,\"id\":\"MudBurrowerEpicBurrowNoRetarget\",\"active\":\"teleport\",\"castMs\":4500,\"levels\":[[1,0,0]],\"animation\":\"Teleport\",\"cooldownMs\":14000}") + "]}");
        var clips = new Poe2AnimationClips(
            new() { [devourer] = Variety(ao, ("Teleport", "submerge_emerge_01")) },
            new() { [ao] = new(null, new() { ["submerge_emerge_01"] = new(4500, new() { ["contact"] = [1200], ["geotrigger"] = [3000] }) }) },
            []);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: [Monster(table, devourer, 1, 225, 100000)], random: new Random(3)) { BossTable = table, AnimationClips = clips };
        var burrow = Act1BossScripts.DevourerScript.Phases[0].Moves.First(m => m.Effect == "MudBurrowerEpicBurrowNoRetarget");
        session.OverrideBoss(devourer, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [burrow with { CooldownSeconds = 1000 }] }] });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        var sent = Run(session, 0, 0.5);
        var action = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId));
        Assert.Equal(0, ActionFlags(action.M) & 0x80);                    // the cell is the teleport's end (0x141517c10)
        double start = action.T;
        Run(session, 0.51, start + 1.15);
        Assert.Equal((225, 200), session.MonsterCell(0, start + 1.15));
        sent.AddRange(Run(session, start + 1.16, start + 3));
        Assert.Equal((200, 200), session.MonsterCell(0, start + 3));      // on the player's cell from the contact (1200 ms)
        Assert.Contains(sent, x => Is(x.M, InstanceSkillsPoe2.ActionHitId));   // the eruption round him
        Assert.DoesNotContain(sent, x => Is(x.M, 0x1dd));                 // no server teleport: the client's action moves it
    }

    [Fact]
    public void The_Devourer_starts_his_fight_for_a_player_in_the_middle_of_his_arena_and_burrows_to_them()
    {
        // boss.arm: he waits 76 cells from the arena's middle, and he cannot walk.
        const string devourer = Act1BossScripts.Devourer;
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(devourer, 169, Melee
            + ",{\"effect\":6904,\"id\":\"MudBurrowerEpicBurrowNoRetarget\",\"active\":\"teleport\",\"castMs\":4500,\"levels\":[[1,0,0]],\"animation\":\"Teleport\",\"cooldownMs\":14000}") + "]}");
        const string ao = "Metadata/Monsters/MudBurrower/MudBurrowerHead.ao";
        var clips = new Poe2AnimationClips(
            new() { [devourer] = Variety(ao, ("Teleport", "submerge_emerge_01")) },
            new() { [ao] = new(null, new() { ["submerge_emerge_01"] = new(4500, new() { ["contact"] = [1200], ["geotrigger"] = [3000] }) }) },
            []);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: [Monster(table, devourer, 1, 276, 100000)], random: new Random(3)) { BossTable = table, AnimationClips = clips };
        session.OverrideBoss(devourer, Act1BossScripts.DevourerScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        Run(session, 0, 0.5);
        Assert.True(session.BossFighting(0));
        Run(session, 0.51, 10);
        Assert.Equal((200, 200), session.MonsterCell(0, 10));
    }

    [Fact]
    public void The_King_in_the_Mists_teleports_away_by_the_skills_additional_distance()
    {
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(Act1BossScripts.KingInTheMists, 1754,
            "{\"effect\":7699,\"id\":\"VoodooKingTeleport\",\"active\":\"teleport_no_los\",\"castMs\":1000,\"levels\":[[1,0,0]],\"stats\":{\"teleport_additional_distance_between_self_and_target\":15}}") + "]}");
        var monster = Monster(table, Act1BossScripts.KingInTheMists, 1754, 210, 1000);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: [monster], random: new Random(3)) { BossTable = table };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        var ctx = (BossContextPoe2)typeof(BossContextPoe2).GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)[0]
            .Invoke([session, 0]);
        // 10 cells away + 15: 25 cells from the player, on the far side.
        Assert.Equal((225, 200), Act1BossScripts.KingTeleportCell(ctx, (210, 200), (200, 200)));
    }

    // ---- The hand-overs -----------------------------------------------------------------------------------------------

    static IEnumerable<byte[]> Damage(InstanceSessionPoe2 s, int monster, int amount, double now) =>
        ((IEnumerable<byte[]>)typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s, [monster, amount, now])!).ToList();

    [Fact]
    public void Geonor_plays_his_transform_while_the_wolf_emerges_and_goes_at_remove_me()
    {
        const string geonor = Act1BossScripts.Geonor, humanAo = "Metadata/Monsters/Baron/Phase2/BaronPhase2.ao";
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(geonor, 1542, Melee
            + ",{\"effect\":4949,\"id\":\"EASBaronBossHumanTransformToCorruptWolf\",\"active\":\"empty_action_spell\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"SpellAreaOfEffectChaos\"}")
            + "," + Boss(Wolf, 1546, Melee) + "]}");
        var clips = new Poe2AnimationClips(
            new()
            {
                [geonor] = Variety(humanAo, ("SpellAreaOfEffectChaos", "transform_to_corrupted_wolf_01")),
                [Wolf] = Variety(WolfAo, ("Emerge", "transform_to_corrupted_wolf_01")),
            },
            new()
            {
                [humanAo] = new(null, new() { ["transform_to_corrupted_wolf_01"] = new(4000, new() { ["transform"] = [1834], ["remove_me"] = [3434] }) }),
                [WolfAo] = new(null, new() { ["transform_to_corrupted_wolf_01"] = new(6800, new() { ["move_192u"] = [3433] }) }),
            },
            []);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: [Monster(table, geonor, 1542, 205, 9000), Monster(table, Wolf, 1546, 205, 12000, dormant: true)],
            random: new Random(1)) { BossTable = table, AnimationClips = clips };
        session.OverrideBoss(geonor, Act1BossScripts.GeonorScript);
        session.OverrideBoss(Wolf, Act1BossScripts.PutridWolfScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Run(session, 0, 0.3);
        Assert.InRange(session.BossStateValue(0, "transform_dialogue_option") ?? 0, 1, 2);

        Damage(session, 0, 8000, 0.4);
        var sent = new List<(double T, byte[] M)>();
        double woke = double.NaN;
        for (double t = 0.45; t <= 8; t += 0.01)
        {
            sent.AddRange(session.Tick(t).Select(m => (t, m)));
            if (double.IsNaN(woke) && !session.IsDormant(1)) woke = t;
        }
        uint transform = table.Find(geonor)!.SkillId("EASBaronBossHumanTransformToCorruptWolf")!.Value;
        var action = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId)
            && BinaryPrimitives.ReadUInt32BigEndian(x.M.AsSpan(2)) == 0x1001
            && BinaryPrimitives.ReadUInt32BigEndian(x.M.AsSpan(x.M.Length - 7)) == transform);
        Assert.Equal(action.T, woke);                                    // the wolf wakes with his transform
        Assert.Equal(1, session.BossStateValue(0, "seen_phase_change"));
        Assert.Equal(3, session.BossStateValue(0, "big_wolf_time"));
        Assert.Equal(1, session.BossStateValue(0, "removed"));
        // `removed` waited for remove_me (3434 ms): find the state update's time through the Count's StateMachine updates.
        var wolfActions = sent.Where(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId) && BinaryPrimitives.ReadUInt32BigEndian(x.M.AsSpan(2)) == 0x1002).ToList();
        Assert.Equal(action.T, wolfActions[0].T);                         // its Emerge at once
        Assert.All(wolfActions.Skip(1), x => Assert.True(x.T >= action.T + 6.8 - 0.02));   // nothing before its 6.8 s Emerge ends
    }

    [Fact]
    public void Geonors_removed_waits_for_remove_me()
    {
        const string geonor = Act1BossScripts.Geonor, humanAo = "Metadata/Monsters/Baron/Phase2/BaronPhase2.ao";
        var table = Poe2Bosses.Parse("{\"bosses\":[" + Boss(geonor, 1542, Melee
            + ",{\"effect\":4949,\"id\":\"EASBaronBossHumanTransformToCorruptWolf\",\"active\":\"empty_action_spell\",\"castMs\":1000,\"levels\":[[1,0,0]],\"animation\":\"SpellAreaOfEffectChaos\"}")
            + "," + Boss(Wolf, 1546, Melee) + "]}");
        var clips = new Poe2AnimationClips(
            new() { [geonor] = Variety(humanAo, ("SpellAreaOfEffectChaos", "transform_to_corrupted_wolf_01")) },
            new() { [humanAo] = new(null, new() { ["transform_to_corrupted_wolf_01"] = new(4000, new() { ["remove_me"] = [3434] }) }) },
            []);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500000, Skills: WarriorSkills),
            monsters: [Monster(table, geonor, 1542, 205, 9000), Monster(table, Wolf, 1546, 205, 12000, dormant: true)],
            random: new Random(1)) { BossTable = table, AnimationClips = clips };
        session.OverrideBoss(geonor, Act1BossScripts.GeonorScript);
        session.OverrideBoss(Wolf, Act1BossScripts.PutridWolfScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Run(session, 0, 0.3);
        Damage(session, 0, 8000, 0.4);
        double woke = double.NaN, removed = double.NaN, gone = double.NaN;
        for (double t = 0.45; t <= 6; t += 0.01)
        {
            if (session.Tick(t).ToList().Any(m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1001)))) gone = t;
            if (double.IsNaN(woke) && !session.IsDormant(1)) woke = t;
            if (double.IsNaN(removed) && session.BossStateValue(0, "removed") == 1) removed = t;
        }
        Assert.InRange(removed - woke, 3.43, 3.46);
        Assert.Equal(removed, gone);    // his object goes at the same moment, not before his clip has played
    }
}
