using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class ClickMovePoe2Tests
{
    [Fact]
    public void A_short_leg_and_repeated_aim_do_not_restart_the_same_walk()
    {
        var s = Start();
        Assert.Single(s.Handle(Click(15, 0), 0));
        Assert.Empty(s.Handle(Click(14, 0), .1));
        Assert.Empty(s.Tick(.85));
        Assert.Equal((215, 200), s.Walk.Cell(1.5));
        Assert.Single(s.Tick(1.51));
    }

    [Fact]
    public void Predictive_turns_keep_fractional_progress_and_ignore_a_blocked_anchor()
    {
        var s = Start((x, _) => x != 203);
        var east = Convert.FromHexString("00630080B40080C880C800");
        s.Handle(east, 0);
        s.Handle(east, .03);
        Assert.Equal((201, 200), s.Walk.Cell(.06));
        s.Handle(Convert.FromHexString("00630080B40080CB80C800"), .2);
        Assert.Equal((202, 200), s.Walk.Cell(.4));
    }

    [Fact]
    public void A_shallow_left_turn_does_not_aim_a_whole_cell_into_the_wall()
    {
        // The client floors both components, including tiny negative values.
        var open = Start();
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(open.PlayerId, 0, 180, 200, 200),
            Assert.Single(open.Handle(Click(-1, 60), 0)));
    }

    static InstanceSessionPoe2 Start(Func<int, int, bool>? open = null)
    {
        var s = new InstanceSessionPoe2(new(200, 200, 100), walkSpeed: 10, walkable: open);
        if (open != null) s.WalkArea = new Poe2Pathfinder.Area(460, 460, (x, y) => open(x, y) ? 255 : 0);
        s.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return s;
    }

    static byte[] Click(int x, int y) => Convert.FromHexString($"01A500200029090400FF00{x:X8}{y:X8}");

    [Fact]
    public void Click_walks_to_the_cell_even_after_release_and_stops_once()
    {
        var s = Start();
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(s.PlayerId, 109, 0, 200, 200), Assert.Single(s.Handle(Click(10, 0), 0)));
        s.Handle(Convert.FromHexString("01AD002000290900"), .05);
        Assert.Equal((205, 200), s.Walk.Cell(.5));
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(s.PlayerId, 0, 0, 210, 200), Assert.Single(s.Tick(1.25)));
        Assert.Empty(s.Tick(3));
        Assert.Equal((210, 200), s.Walk.Cell(3));
    }

    [Fact]
    public void A_delayed_direction_report_does_not_rewind_an_active_click()
    {
        var s = Start();
        s.Handle(Click(40, 0), 0);
        var input = Convert.FromHexString("00630080B40080C880C800");
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(s.PlayerId, 180, 0, 210, 200),
            Assert.Single(s.Handle(input, 1)));
        Assert.Equal((220, 200), s.Walk.Cell(2));
    }

    [Fact]
    public void New_click_redirects_and_keyboard_takes_over()
    {
        var s = Start();
        s.Handle(Click(10, 0), 0);
        s.Handle(Click(0, -10), .5);
        Assert.Equal((205, 195), s.Walk.Cell(1));
        s.Handle(Convert.FromHexString("00630080B400000000"), 1);
        Assert.Empty(s.Tick(3));
        Assert.Equal((225, 195), s.Walk.Cell(3));
    }

    [Fact]
    public void Move_is_selectable_on_login_and_survives_rejoin_in_the_left_mouse_slot()
    {
        IReadOnlyList<int>? saved = null;
        var ready = Convert.FromHexString("009A003533F5D53A64F181");
        var s = new InstanceSessionPoe2(new(200, 200, 100), onSkillSlots: slots => saved = slots);
        Assert.Contains(s.Handle(ready, 0), m => m.SequenceEqual(GamepadSkillBarPoe2Tests.UnarmedList([])));
        var bind = s.Handle(Convert.FromHexString("005C000020002909"), .1);
        Assert.Equal(InstanceProtocolPoe2.SkillList([(0x20002909, 1)], merge: true), Assert.Single(bind));
        Assert.NotNull(saved);
        var joined = new InstanceSessionPoe2(new(200, 200, 100), skillSlots: saved);
        Assert.Contains(joined.Handle(ready, 0), m => m.SequenceEqual(GamepadSkillBarPoe2Tests.UnarmedList([], moveBound: true)));
        Assert.Equal(InstanceProtocolPoe2.SkillList([(0x20002909, 0)], merge: true),
            Assert.Single(joined.Handle(Convert.FromHexString("005C000000000000"), 1)));
    }

    [Theory]
    [InlineData("01AD002000290900")]
    [InlineData("01AC00")]
    public void Held_cursor_redirects_until_release(string release)
    {
        var s = Start();
        s.Handle(Click(10, 0), 0);
        s.Handle(Convert.FromHexString("01A900000000CD000000D220002909"), .5);
        s.Handle(Convert.FromHexString(release), .55);
        s.Handle(Convert.FromHexString("01A800000000140000000020002909"), .6);
        s.Tick(2);
        Assert.Equal((205, 210), s.Walk.Cell(2));
    }

    [Fact]
    public void A_long_click_refreshes_the_client_target_before_it_runs_out()
    {
        var s = Start();
        s.Handle(Click(40, 0), 0);
        Assert.Empty(s.Tick(.5));
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(s.PlayerId, 180, 0, 208, 200), Assert.Single(s.Tick(.8)));
        Assert.Empty(s.Tick(.81));
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(s.PlayerId, 0, 0, 240, 200), Assert.Single(s.Tick(4)));
    }

    [Fact]
    public void A_new_wall_stops_the_walk_instead_of_running_in_place()
    {
        bool blocked = false;
        var s = Start((x, _) => !blocked || x < 203);
        s.Handle(Click(40, 0), 0);
        blocked = true;
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(s.PlayerId, 0, 0, 202, 200), Assert.Single(s.Tick(.4)));
        Assert.False(s.Walk.Walking);
        Assert.Empty(s.Tick(.5));
        s.Handle(Click(-5, 0), .6);
        s.Tick(1.2);
        Assert.Equal((197, 200), s.Walk.Cell(1.2));
    }

    [Fact]
    public void Route_goes_around_a_wall()
    {
        var s = Start((x, y) => x != 210 || y > 205);
        s.Handle(Click(20, 0), 0);
        for (int i = 1; i <= 150; i++)
        {
            s.Tick(i / 30.0);
            var cell = s.Walk.Cell(i / 30.0);
            Assert.True(cell.X != 210 || cell.Y > 205);
        }
        Assert.Equal((220, 200), s.Walk.Cell(5));
    }
}
