using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Tests;

public class DodgeSteeringPoe2Tests
{
    static InstanceSessionPoe2 RollEast(Func<int, int, bool>? walkable = null, bool moving = true,
        IReadOnlyList<ServerObjectPoe2>? objects = null)
    {
        var skills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Skills: skills),
            walkable: walkable, serverObjects: objects);
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        if (moving) session.Handle(Move(180, 0), 0);
        session.Handle(Convert.FromHexString("01A500000001030400FF000000001000000000"), 0);
        session.Handle(Convert.FromHexString("02E60000"), 0.1);   // tap, no sprint
        return session;
    }

    static byte[] Move(int dx, int dy, int x = 0, int y = 0)
    {
        var writer = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        foreach (int value in new[] { dx, dy, x, y }) InstanceProtocol.CompactInt(writer, value);
        return writer.U8(0).ToArray();
    }

    [Theory]
    [InlineData(0, 180)]
    [InlineData(127, 127)]
    public void Direction_bends_only_the_remaining_roll_then_walks_the_full_direction(int dx, int dy)
    {
        var session = RollEast();
        var echo = session.Handle(Move(dx, dy), 0.5);
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(0x1000, dx, dy, 223, 200), echo.Single());
        // 23 cells left, clamped to 30 degrees: about 20 forward and 11.5 sideways.
        var end = session.RollEnd!.Value;
        Assert.Equal(243, end.X);
        Assert.InRange(end.Y, 211, 212);
        session.Tick(1);
        Assert.False(session.Rolling(1));
        Assert.Equal(end, session.Walk.Cell(1));
        Assert.Equal((end.X + (dx == 0 ? 0 : 26), end.Y + (dx == 0 ? 37 : 26)), session.Walk.Cell(2));
    }

    [Fact]
    public void Stop_and_repeated_keys_do_not_refresh_the_roll_or_its_distance()
    {
        var session = RollEast();
        session.Handle(Move(0, -180, 222, 200), 0.5);   // valid client position, one cell behind
        Assert.Equal((222, 200), session.Walk.Cell(0.5));
        var end = session.RollEnd;
        Assert.Equal(242, end!.Value.X);
        Assert.InRange(end.Value.Y, 188, 189);
        session.Handle(Move(0, -180), 0.6);
        session.Handle(Move(-180, 0), 0.7);
        session.Handle(Move(0, 0), 0.8);
        Assert.Equal(end, session.RollEnd);
        session.Tick(1);
        Assert.False(session.Rolling(1));
        Assert.Equal(end, session.Walk.Cell(2));
    }

    [Fact]
    public void Stationary_and_non_keyboard_rolls_keep_their_aim()
    {
        var stationary = RollEast(moving: false);
        stationary.Handle(Move(0, 180), 0.5);
        Assert.Equal((246, 200), stationary.RollEnd);
        var moving = RollEast();
        moving.Handle(Move(75, 163), 0.5);
        Assert.Equal((246, 200), moving.RollEnd);
    }

    [Fact]
    public void Turning_and_client_cell_reports_cannot_cross_a_thin_wall()
    {
        var session = RollEast((_, y) => y != 205);
        session.Handle(Move(0, 180, 223, 206), 0.5);
        Assert.Equal((223, 200), session.Walk.Cell(0.5));
        Assert.Equal(204, session.RollEnd!.Value.Y);
        session.Handle(Move(0, 0), 0.6);
        session.Tick(1);
        Assert.Equal(204, session.Walk.Cell(1).Y);
    }

    [Fact]
    public void The_checkpoint_footprint_stops_a_roll_where_it_stops_a_walk()
    {
        var session = RollEast(objects: [new ServerObjectPoe2(ServerObjectPoe2.CheckpointPath, 220, 200, ["Positioned"])]);
        int last = InstanceSessionPoe2.CheckpointsBlockWalk ? 219 - InstanceSessionPoe2.CheckpointFootprint : 246;
        Assert.Equal((last, 200), session.RollEnd);
    }

    [Fact]
    public void A_diagonal_roll_cannot_squeeze_between_two_blocked_cells()
    {
        var session = RollEast((x, y) => (x, y) is not ((201, 200) or (200, 201)), moving: false);
        session.Tick(1);
        session.Handle(Move(127, 127), 1);
        session.Handle(Convert.FromHexString("01A500000001030400FF000000001000000000"), 1);
        Assert.Equal((200, 200), session.RollEnd);
    }
}
