using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 dodge roll (PORTING-POE2.md, "Dodge roll"): the server's 0x1c8 starts it in lockstep, and the walk
/// estimate follows it.</summary>
public class DodgeRollPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // Live 2026-11-30 (gateway-sprintbug-session.log 17:32:01.885): Space with the cursor 16, 7 cells from the player.
    static readonly byte[] LiveRoll = Convert.FromHexString("01A500000001030400FF000000001000000007");

    // The roll key let go (C→S 0x2e6 0): a tap, no sprint.
    static readonly byte[] RollKeyUp = Convert.FromHexString("02E60000");

    static InstanceSessionPoe2 InWorld(IReadOnlyList<(uint Key, int Value)>? stats = null, Func<int, int, bool>? walkable = null)
    {
        var skills = Poe2StartingSkills.For(Accounts.Poe2Classes.Of(Accounts.CharacterClass.Warrior));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Stats: stats, Skills: skills),
            walkable: walkable);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] Use(uint skill, int x, int y) =>
        new LoginWriter().U16(InstanceSkillsPoe2.UseSkillId).U8(0).U32(skill).U16(0x0400).U8(0xff).U8(0).U32((uint)x).U32((uint)y).ToArray();

    static byte[] Roll(int x, int y) => Use(Poe2StartingSkills.DodgeRollId, x, y);

    // C→S 0x63 in lockstep: a direction, no cell.
    static byte[] Move(int dx, int dy)
    {
        var w = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        InstanceProtocol.CompactInt(w, dx); InstanceProtocol.CompactInt(w, dy);
        InstanceProtocol.CompactInt(w, 0); InstanceProtocol.CompactInt(w, 0);
        return w.U8(0).ToArray();
    }

    [Fact]
    public void The_roll_is_answered_with_its_action_from_the_player_towards_the_aimed_cell()
    {
        var session = InWorld();

        var sent = session.Handle(LiveRoll, 1);

        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, 200, 200, 216, 207, 0x103, 0x0400), sent.Single());
    }

    [Fact]
    public void A_standing_roll_moves_the_player_46_cells_towards_the_aim_over_one_second()
    {
        var session = InWorld();
        session.Handle(LiveRoll, 0);

        // 46 cells along (16, 7): (42.1, 18.4).
        Assert.Equal((242, 218), session.RollEnd);
        session.Tick(0.5);
        Assert.Equal((221, 209), session.Walk.Cell(0.5));
        Assert.True(session.Rolling(0.5));
        session.Tick(1.0);
        Assert.Equal((242, 218), session.Walk.Cell(1.0));
        Assert.False(session.Rolling(1.0));
        Assert.Equal((242, 218), session.Walk.Cell(3.0));   // standing after it
    }

    [Fact]
    public void A_roll_while_walking_goes_the_walk_s_way_and_the_walk_goes_on_after_it()
    {
        var session = InWorld();
        session.Handle(Move(180, 0), 0);                     // east

        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, 200, 200, 216, 207, 0x103, 0x0400), session.Handle(LiveRoll, 0).Single());
        session.Handle(RollKeyUp, 0.15);                     // a tap: no sprint
        Assert.Equal((246, 200), session.RollEnd);           // east, not towards the cursor
        session.Tick(0.5);
        Assert.Equal((223, 200), session.Walk.Cell(0.5));
        session.Tick(1.0);
        Assert.Equal((246 + (int)(0.5 + 37), 200), session.Walk.Cell(2.0));
        Assert.False(session.Sprinting);
    }

    [Fact]
    public void A_direction_move_during_the_roll_does_not_cut_it_and_is_walked_after_it()
    {
        var session = InWorld();
        session.Handle(LiveRoll, 0);
        session.Handle(RollKeyUp, 0.15);                     // a tap: no sprint

        // Against the roll: the client keeps the roll (0x141e5e388); the echo carries the roll's cell.
        var echo = session.Handle(Move(-180, 0), 0.3);

        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(0x1000, -180, 0, 213, 205, false), echo.Single());
        session.Tick(1.0);
        Assert.Equal((242, 218), session.Walk.Cell(1.0));
        Assert.Equal((242 - 37, 218), session.Walk.Cell(2.0));
    }

    [Fact]
    public void Movement_speed_lengthens_the_roll_by_its_square_root()
    {
        // +10 %: (int)(46 × √1.1) = 48 cells (0x141ab6890).
        var session = InWorld(stats: [(Poe2CharacterStats.MovementVelocityPermyriad, 1000)]);

        session.Handle(Roll(1, 0), 0);

        Assert.Equal((248, 200), session.RollEnd);
    }

    [Fact]
    public void A_wall_stops_the_roll_at_the_last_walkable_cell()
    {
        var session = InWorld(walkable: (x, _) => x <= 220);

        session.Handle(Roll(1, 0), 0);
        session.Tick(1.0);

        Assert.Equal((220, 200), session.Walk.Cell(1.0));
    }

    [Fact]
    public void A_roll_goes_round_a_wall_by_the_client_s_own_path()
    {
        // A wall ahead with a gap to one side: the client's path search goes through the gap.
        static bool Open(int x, int y) => x is > 0 and < 460 && y is > 0 and < 460 && (x != 220 || y >= 206);
        var session = InWorld(walkable: Open);
        session.WalkArea = new GameServer.Core.World.Poe2Pathfinder.Area(460, 460, (x, y) => Open(x, y) ? 255 : 0);

        session.Handle(Roll(1, 0), 0);

        var end = session.RollEnd!.Value;
        Assert.True(end.X > 235, $"{end}");
        for (double t = 0.05; t < 1; t += 0.05)
        {
            session.Tick(t);
            var at = session.Walk.Cell(t);
            Assert.InRange(Math.Abs(at.X - 200), 0, 46 * t + 1);
        }
        session.Tick(1.0);
        Assert.Equal(end, session.Walk.Cell(1.0));
    }

    [Fact]
    public void Rolls_against_a_wall_never_leave_the_open_ground()
    {
        static bool Open(int x, int y) => x is > 0 and < 460 && y is > 0 and < 460 && x + y < 415;
        var session = InWorld(walkable: Open);
        session.WalkArea = new GameServer.Core.World.Poe2Pathfinder.Area(460, 460, (x, y) => Open(x, y) ? 255 : 0);
        for (int n = 0; n < 6; n++)
        {
            session.Handle(Roll(1, n % 2), n * 0.95);
            for (double t = 0.05; t < 0.95; t += 0.05) { session.Tick(n * 0.95 + t); Assert.True(Open(session.Walk.Cell(n * 0.95 + t).X, session.Walk.Cell(n * 0.95 + t).Y)); }
        }
    }

    [Fact]
    public void A_roll_pressed_during_a_roll_plays_only_in_its_last_100_ms_and_from_the_player_s_cell()
    {
        var session = InWorld();
        session.Handle(Roll(1, 0), 0);

        // The client would drop it after 100 ms in the queued slot (action_allowed_queue_time_override_ms = 100).
        Assert.Empty(session.Handle(Roll(1, 0), 0.5));
        // The client cuts the first roll at the 0x1c8 and puts the player on its from-cell.
        session.Tick(0.95);
        Assert.Equal((244, 200), session.Walk.Cell(0.95));
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, 244, 200, 245, 200, 0x103, 0x0400), session.Handle(Roll(1, 0), 0.95).Single());
        session.Tick(1.45);
        Assert.Equal((267, 200), session.Walk.Cell(1.45));
        session.Tick(1.95);
        Assert.Equal((290, 200), session.Walk.Cell(1.95));
    }

    [Fact]
    public void Re_aims_while_the_key_is_held_change_nothing()
    {
        var session = InWorld();
        session.Handle(LiveRoll, 0);

        // Live: 01A8 00 00000011 00000008 00000103 (the action's vtable +0x128 is a no-op for the roll).
        Assert.Empty(session.Handle(Convert.FromHexString("01A800000000110000000800000103"), 0.07));
        Assert.Equal((242, 218), session.RollEnd);
    }

    [Fact]
    public void The_next_action_after_the_roll_starts_where_the_roll_ended()
    {
        var session = InWorld();
        session.Handle(Roll(1, 0), 0);
        session.Tick(1.0);

        var punch = session.Handle(Use(Poe2StartingSkills.PunchId, 1, 0), 1.0);

        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, 246, 200, 247, 200, Poe2StartingSkills.PunchId, 0x0400), punch.Single());
    }
}
