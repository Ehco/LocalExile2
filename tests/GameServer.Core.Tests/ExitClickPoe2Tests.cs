using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>An exit is entered by clicking it (live 2026-12-26: clicking one did nothing, only walking into it worked).</summary>
public class ExitClickPoe2Tests
{
    static readonly ushort Clearfell = Poe2Areas.ById("G1_2")!.Hash;

    static InstanceSessionPoe2 At(int x, int y)
    {
        var s = new InstanceSessionPoe2(new(x, y, 100), area: Poe2Areas.ById("G1_town")!, exits: [new(300, 300, Clearfell)],
            walkable: (_, _) => true) { WalkArea = new Poe2Pathfinder.Area(512, 512, (_, _) => 255) };
        s.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        s.Tick(0);
        return s;
    }

    static byte[] Click(InstanceSessionPoe2 s) => Convert.FromHexString($"01A5002000C2660400FF08{s.ExitId(0):X8}0000012C0000012C");

    static bool Leaves(InstanceSessionPoe2 s, double from, double seconds)
    {
        for (double t = from; t < from + seconds && s.LeavingTo is null; t += 0.033) s.Tick(t);
        return s.LeavingTo == Clearfell;
    }

    [Theory]
    [InlineData(250, 300)]      // from afar: it walks there
    [InlineData(297, 300)]      // just come out of it, inside its reach
    [InlineData(292, 300)]
    public void A_click_on_an_exit_walks_to_it_and_takes_it(int x, int y)
    {
        var s = At(x, y);
        s.Handle(Click(s), 0.05);
        Assert.True(Leaves(s, 0.066, 6));
    }

    [Fact]
    public void Another_order_ends_the_way_to_the_exit()
    {
        var s = At(280, 300);
        s.Handle(Click(s), 0.05);
        s.Tick(0.066);
        s.Handle(Convert.FromHexString("01A5002000290904" + "00FF00" + (-20).ToString("X8") + 0.ToString("X8")), 0.08);
        Assert.False(Leaves(s, 0.099, 4));
    }

    [Fact]
    public void The_client_is_told_that_an_exit_can_be_used()
    {
        // InteractionAction's byte, the last but one of the object's: 0 made the client refuse the click.
        Assert.Equal(Poe2Build.CanInteract, new AreaTransitionObjectPoe2(300, 300, Clearfell).Blob()[^2]);
    }
}
