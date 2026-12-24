using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Gateway.Tests;

public sealed partial class RealWorldPoe2Tests
{
    [LocalWorldFact]
    public async Task Manor_stair_interactions_share_the_walk_trigger_on_seed_one()
    {
        using var manifest = OpenStage(out var stage);
        var manor = Poe2Areas.ById("G1_15")!;
        var layout = await Levels(stage).Load(manor.Id, 1);
        var (exits, _) = Program.Poe2Layout("local-test", manor.Hash, 1, layout);
        var stairs = exits.Select((exit, index) => (exit, index))
            .Where(p => p.exit.InAreaTarget.HasValue && p.exit.Lift is null).ToList();
        Assert.NotEmpty(stairs);
        foreach (var (stair, index) in stairs)
        {
            var target = stair.InAreaTarget!.Value;
            var start = (X: stair.GridX, Y: stair.GridY);
            var direction = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }
                .First(d => Enumerable.Range(1, 14).All(k =>
                    layout.Walkable!(start.X + d.Item1 * k, start.Y + d.Item2 * k)));
            foreach (bool click in new[] { false, true })
            {
                var session = new InstanceSessionPoe2(new(start.X + 14 * direction.Item1, start.Y + 14 * direction.Item2, 100),
                    area: manor, exits: exits, walkable: layout.Walkable)
                {
                    WalkArea = Poe2Pathfinder.Area.FromGrid(layout.Cells!, layout.Width, layout.Height)
                };
                session.Handle(Convert.FromHexString("009A000000000000000000"), -InstanceSessionPoe2.ArrivalSeconds);
                session.Tick(0);
                if (click)
                    session.Handle(Convert.FromHexString($"01A5002000C2660400FF08{session.ExitId(index):X8}{start.X:X8}{start.Y:X8}"), 0);
                else session.Walk.WalkTo(start.X, start.Y, 0);
                for (int tick = 1; tick <= 125; tick++) session.Tick(tick * 0.02);
                Assert.Equal(target, Assert.Single(session.InAreaTaken).To);
                Assert.Equal(target, session.Walk.Cell(2.5));
                Assert.True(layout.Walkable!(target.X, target.Y));
                Assert.Null(session.LeavingTo);
            }
        }
        output.WriteLine($"Manor seed 1: {stairs.Count} directed stairs reached once each by walking and object interaction.");
    }
}
