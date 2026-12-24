using GameServer.Core.Protocol.Login;
using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Attacks used at the ground hit the monsters in their area (PORTING-POE2.md, wave 30 follow-up): Rolling
/// Slam's two slams from its gem level's combat values, a basic attack's one hit.</summary>
public class AreaAttackPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    const uint SlamId = InstanceGemsPoe2.FirstGemSkillId;

    // Rolling Slam level 1 as gems.json has it: +1000 ms, +20 action distance, the first slam at 75 % (radius 14), the
    // second at 150 % (radius 18).
    static readonly Poe2Gems.Gem RollingSlam = new("Metadata/Items/Gems/SkillGemRollingSlam", 589, "Rolling Slam", 984173153, 440, 204, 1,
        Poe2Gems.SkillKind, 1, 100, 0, 0, new Poe2Gems.Effect(175, "RollingSlamPlayer", 840600159, "rolling_slam", "Rolling Slam"),
        // Radii of 2 units (1.84 cells, InstanceSessionPoe2.AreaCells) keep the geometry below; the real gem's 14 / 18 are
        // about 13 / 17 cells since the radius units were settled (skills merge).
        [new Poe2Gems.Level(1, 6113, [7797, 7837, 7877], new Poe2Gems.Combat(1000, 20, [new(-2500, 2), new(5000, 2)]))]);
    static readonly Poe2Gems Table = new([RollingSlam], []);

    // The Warrior, unarmed (2–8 damage, 606 ms, reach 8), at (200, 200) with Rolling Slam in slot 0, and zombies of 100
    // life that stand still.
    static InstanceSessionPoe2 InWorld(params (int X, int Y)[] zombies)
    {
        int[] gems = [Poe2Gems.Encode(589, 1, 0)];
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
            Skills: [.. WarriorSkills, .. InstanceGemsPoe2.Skills(Table, gems, InstanceGemsPoe2.HandOf(WarriorSkills))]);
        var monsters = zombies.Select(z => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(z.X, z.Y, 100, MonsterObjectPoe2.BaseComponents))).ToList();
        var session = new InstanceSessionPoe2(player, monsters: monsters, random: new Random(1), gems: gems, gemTable: Table);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // C→S 0x1a5 without a target: route, skill, flags 0x0400, sequence 0xff, options 0, the cell relative to the player.
    static byte[] UseAt(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    [Fact]
    public void Rolling_slam_at_the_ground_slams_twice_and_carries_the_player()
    {
        var session = InWorld((203, 200), (208, 200), (200, 210));

        Assert.Equal(["01C8"], Ids(session.Handle(UseAt(SlamId, 8, 0), 0)));

        // 1606 ms in all: the first slam at a third, around (201, 200) with 3.3 cells; the second at two thirds,
        // around (206, 200) with 3.7 cells.
        Assert.DoesNotContain("01CF", Ids(session.Tick(0.5)));
        Assert.Contains("01CF", Ids(session.Tick(0.6)));
        Assert.InRange(session.MonsterLife(0), 94, 98);                  // 75 %: 2–6
        Assert.Equal((100, 100), (session.MonsterLife(1), session.MonsterLife(2)));
        session.Tick(1.1);
        Assert.InRange(session.MonsterLife(0), 82, 95);                  // and 150 %: 3–12
        Assert.InRange(session.MonsterLife(1), 88, 97);
        Assert.Equal(100, session.MonsterLife(2));
        Assert.Equal((205, 200), session.Walk.Cell(1.1));               // rolled towards the aim
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rolling_slam_stops_before_a_wall_syncs_once_and_allows_the_next_click(bool typed)
    {
        var gem = typed ? RollingSlam with { Effect = RollingSlam.Effect with { Types = ["Attack", "Melee", "Slam"] } } : RollingSlam;
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var player = new PlayerObjectPoe2(200, 200, 58, Mana: 48, ClassRow: 6,
            Skills: [.. WarriorSkills, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(WarriorSkills))]);
        var session = new InstanceSessionPoe2(player, gems: gems, gemTable: table, walkable: (x, _) => x != 203);
        session.Handle(AreaGenerated, 0);
        Assert.Contains("01C8", Ids(session.Handle(UseAt(SlamId, 12, 0), 0)));
        session.Handle(Convert.FromHexString("01AC00"), .05);
        var frames = Enumerable.Range(1, 60).SelectMany(i => session.Tick(i / 30.0)).ToArray();
        Assert.Equal((202, 200), session.Walk.Cell(2));
        var stop = InstanceMovementPoe2.DirectionMoveEcho(session.PlayerId, 0, 0, 202, 200);
        Assert.Single(frames, m => m.SequenceEqual(stop));
        session.Handle(UseAt(InstanceSessionPoe2.ClickMoveSkill, 0, 8), 2);
        session.Tick(3);
        Assert.Equal((202, 208), session.Walk.Cell(3));
        Assert.False(session.Walk.Walking);
    }

    [Fact]
    public void Precise_ticks_apply_the_slam_landing_and_clear_the_recovery_deadline()
    {
        var session = InWorld();
        session.Handle(UseAt(SlamId, 8, 0), 0);
        session.Handle(Convert.FromHexString("01AC00"), .05);
        session.DueTick(1.1);
        Assert.Equal((205, 200), session.Walk.Cell(1.1));
        Assert.True(session.PlayerDueAt(1.1) > 1.1);
        var stop = InstanceMovementPoe2.DirectionMoveEcho(session.PlayerId, 0, 0, 205, 200);
        Assert.Single(session.DueTick(1.7), m => m.SequenceEqual(stop));
        Assert.Null(session.PlayerDueAt(1.7));
        Assert.DoesNotContain(session.Tick(1.8), m => m.SequenceEqual(stop));
    }

    [Fact]
    public void A_direction_stop_during_the_slam_keeps_its_landing()
    {
        var session = InWorld();
        session.Handle(UseAt(SlamId, 8, 0), 0);
        session.Handle(Convert.FromHexString("01AC00"), .05);
        session.Handle(Convert.FromHexString("0063000000000000"), .1);
        session.Tick(1.1);
        Assert.Equal((205, 200), session.Walk.Cell(1.1));
    }

    [Fact]
    public void Clicking_after_landing_replaces_the_pending_slam_stop()
    {
        var session = InWorld();
        session.Handle(UseAt(SlamId, 8, 0), 0);
        session.Handle(Convert.FromHexString("01AC00"), .05);
        session.Tick(1.1);
        session.Handle(UseAt(InstanceSessionPoe2.ClickMoveSkill, 0, 60), 1.2);
        Assert.DoesNotContain(session.Tick(1.7), m => m.SequenceEqual(InstanceMovementPoe2.DirectionMoveEcho(session.PlayerId, 0, 0, 205, 200)));
        session.Tick(8);
        Assert.Equal((205, 260), session.Walk.Cell(8));
    }

    [Fact]
    public void A_basic_attack_at_the_ground_hits_in_front_of_the_player()
    {
        var session = InWorld((201, 200), (205, 200));

        session.Handle(UseAt(Poe2StartingSkills.PunchId, 1, 0), 0);
        session.Tick(0.31);                                              // half of 606 ms

        Assert.InRange(session.MonsterLife(0), 92, 98);
        Assert.Equal(100, session.MonsterLife(1));
        Assert.Equal((200, 200), session.Walk.Cell(0.31));
    }

    [Fact]
    public void The_dodge_roll_and_skills_without_values_hit_nothing()
    {
        var session = InWorld((201, 200));

        // The roll gets its 0x1c8 (InstanceSessionPoe2.Dodge.cs) and hits nothing.
        Assert.Equal(InstanceSkillsPoe2.ActionStartedId, BinaryPrimitives.ReadUInt16BigEndian(
            session.Handle(UseAt(Poe2StartingSkills.DodgeRollId, 1, 0), 0).Single()));
        session.Tick(2);

        Assert.Equal(100, session.MonsterLife(0));
    }

    [Fact]
    public void The_re_aim_of_an_action_is_framed_and_read()
    {
        byte[] aim = Convert.FromHexString("01A8000000001C0000003000000112");

        Assert.Equal((0x112u, 28, 48), InstanceSkillsPoe2.ReadAim(aim));
        Assert.Null(InstanceSkillsPoe2.ReadAim(Convert.FromHexString("01A800")));
        Assert.Equal(2, InstanceSessionPoe2.Split([.. aim, .. Convert.FromHexString("01AC00")], out int rest).Count);
        Assert.Equal(18, rest);
        Assert.Empty(InWorld().Handle(aim, 0));
    }

    [Fact]
    public void The_gem_table_loads_the_combat_values()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gems-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"skills":[
             {"id":"Metadata/Items/Gems/SkillGemRollingSlam","row":589,"name":"Rolling Slam","hash":984173153,"kind":"skill","effect":{"row":175,"id":"RollingSlamPlayer","hash":840600159},"levels":[[1,6113,[7797,7837,7877],{"attackMs":1000,"reach":20,"hits":[[-2500,14],[5000,18]]}],[2,6114,[7798]]]}
            ],"uncut":[]}
            """);
        try
        {
            var levels = Poe2Gems.Load(path).FindRow(589)!.Levels;

            var combat = levels[0].Combat!;
            Assert.Equal((1000, 20), (combat.AddedAttackMs, combat.AddedReach));
            Assert.Equal([new Poe2Gems.Hit(-2500, 14), new Poe2Gems.Hit(5000, 18)], combat.Hits);
            Assert.Null(levels[1].Combat);
        }
        finally { File.Delete(path); }
    }

    // A slam clip that carries the player 500 world units (46 cells) evenly with a step, 250 without, contacts at 727 and
    // 1491 of its 2000 ms, 125 units (11.5 cells) in front.
    static InstanceSessionPoe2 WithClip(params (int X, int Y)[] zombies)
    {
        var gem = RollingSlam with { SkillTypes = ["Attack", "Melee", "Slam"] };
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(589, 1, 0)];
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: warrior.Index,
            Skills: [.. WarriorSkills, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(WarriorSkills))]);
        var monsters = zombies.Select(z => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(z.X, z.Y, 100, MonsterObjectPoe2.BaseComponents))).ToList();
        var session = new InstanceSessionPoe2(player, monsters: monsters, random: new Random(1), gems: gems, gemTable: table)
        {
            PlayerClips = Poe2PlayerClips.Parse("""
                {"animations":{"DoubleSlam":[218,false]},"effects":{"RollingSlamPlayer":"DoubleSlam"},
                 "classes":{"CLASS":"a.act"},"stances":[],"characters":{"a.act":{"Unarmed":{"DoubleSlam":0}}},
                 "chains":[[[{"clip":"t|slam"}]]],
                 "clips":{"t|slam":{"length":2000,"contact":[727,1491],"contactAt":[0,-125,0],
                   "travel":{"still":[0,125,250],"step":[0,250,500]}}}}
                """.Replace("CLASS", warrior.ObjectType)),
        };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    const double SlamSeconds = 1.606;

    [Fact]
    public void A_slam_takes_the_player_as_far_as_its_clip_whatever_the_aims_distance()
    {
        var session = WithClip();
        Assert.Equal(["01C8"], Ids(session.Handle(UseAt(SlamId, 0, 80), 0)));   // a gamepad's aim is far away
        session.Tick(SlamSeconds / 2);
        Assert.Equal((200, 223), session.Walk.Cell(SlamSeconds / 2));
        session.Tick(SlamSeconds + 0.01);
        Assert.Equal((200, 246), session.Walk.Cell(SlamSeconds + 0.01));

        session = WithClip();
        session.Handle(UseAt(SlamId, 0, 5), 0);   // within reach: the clip without the step
        session.Tick(SlamSeconds + 0.01);
        Assert.Equal((200, 223), session.Walk.Cell(SlamSeconds + 0.01));
    }

    [Fact]
    public void A_slam_hits_in_front_of_where_its_clip_has_taken_the_player_and_stops_at_a_monster()
    {
        // The second contact is at 34 cells, its area 11.5 further; the zombie's body holds the player 5 cells before it.
        var session = WithClip((246, 200), (212, 215));
        session.Handle(UseAt(SlamId, 60, 0), 0);
        session.Tick(1.19);
        Assert.Equal(100, session.MonsterLife(0));
        session.Tick(1.2);
        Assert.InRange(session.MonsterLife(0), 80, 97);
        Assert.Equal(100, session.MonsterLife(1));
        session.Tick(SlamSeconds + 0.01);
        Assert.Equal((241, 200), session.Walk.Cell(SlamSeconds + 0.01));
    }

    [Fact]
    public void A_slam_goes_on_from_the_cell_the_client_reports()
    {
        var session = WithClip((240, 203));
        session.Handle(UseAt(SlamId, 60, 0), 0);
        session.Tick(SlamSeconds / 2);   // the estimate is at 223
        var move = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        foreach (int v in new[] { 180, 0, 217, 203 }) InstanceProtocol.CompactInt(move, v);
        session.Handle(move.U8(0).ToArray(), SlamSeconds / 2);
        session.Tick(1.2);
        Assert.InRange(session.MonsterLife(0), 80, 97);   // the contact is around (240, 203) now
        Assert.Equal((228, 203), session.Walk.Cell(1.2));
    }

    [Theory]
    [InlineData(207, 225, 237)] // The corrected path meets the blocker.
    [InlineData(200, 241, 246)] // The corrected path clears it and reaches the far zombie.
    public void A_corrected_slam_rechecks_the_path_and_remaining_contact(int blockerY, int endX, int targetX)
    {
        var session = WithClip((230, blockerY), (targetX, 207));
        session.Handle(UseAt(SlamId, 60, 0), 0);
        session.Tick(SlamSeconds / 2);
        var move = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        foreach (int v in new[] { 180, 0, 223, 207 }) InstanceProtocol.CompactInt(move, v);
        session.Handle(move.U8(0).ToArray(), SlamSeconds / 2);
        session.Tick(SlamSeconds + 0.01);
        Assert.Equal((endX, 207), session.Walk.Cell(SlamSeconds + 0.01));
        Assert.InRange(session.MonsterLife(1), 80, 97);
    }

    // The same with a gamepad button (0 to 23) where a mouse sends 0xff.
    static byte[] PadUseAt(uint skill, int x, int y, byte button = 5) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400" + button.ToString("X2") + "00" + x.ToString("X8") + y.ToString("X8"));

    // The u16 flags of a 0x1c8, after its object header.
    static ushort Flags(byte[] started) => BinaryPrimitives.ReadUInt16BigEndian(started.AsSpan(13));

    [Fact]
    public void A_gamepad_attacks_where_the_player_stands_instead_of_running_to_its_far_aim()
    {
        var session = WithClip();
        Assert.Equal(0x0401, Flags(session.Handle(PadUseAt(SlamId, 0, 80), 0)[0]));
        Assert.Equal(0x0400, Flags(WithClip().Handle(UseAt(SlamId, 0, 80), 0)[0]));

        // A basic attack stays too, and strikes what is within the weapon's reach (8 cells) on the way.
        session = InWorld((206, 200), (212, 200));
        Assert.Equal(0x0401, Flags(session.Handle(PadUseAt(Poe2StartingSkills.PunchId, 60, 0, 1), 0)[0]));
        session.Tick(0.4);
        Assert.Equal((200, 200), session.Walk.Cell(0.4));
        Assert.InRange(session.MonsterLife(0), 92, 98);
        Assert.Equal(100, session.MonsterLife(1));

        session = InWorld();
        session.Handle(UseAt(Poe2StartingSkills.PunchId, 60, 0), 0);   // a mouse: the client walks there first
        session.Tick(0.4);
        Assert.InRange(session.Walk.Cell(0.4).X, 210, 220);
    }
}
