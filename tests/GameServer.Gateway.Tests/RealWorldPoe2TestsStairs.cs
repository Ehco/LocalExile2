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
        (int X, int Y) Away((int X, int Y) cell)
        {
            var direction = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }
                .First(d => Enumerable.Range(1, 14).All(k =>
                    layout.Walkable!(cell.X + d.Item1 * k, cell.Y + d.Item2 * k)));
            return (cell.X + 14 * direction.Item1, cell.Y + 14 * direction.Item2);
        }
        foreach (var (stair, index) in stairs)
        {
            var target = stair.InAreaTarget!.Value;
            var start = (X: stair.GridX, Y: stair.GridY);
            var partner = Assert.Single(stairs, s => (s.exit.GridX, s.exit.GridY) == target);
            Assert.Equal(start, partner.exit.InAreaTarget);
            var approach = Away(start);
            foreach (bool click in new[] { false, true })
            {
                var session = new InstanceSessionPoe2(new(approach.X, approach.Y, 100),
                    area: manor, exits: exits, walkable: layout.Walkable)
                {
                    WalkArea = Poe2Pathfinder.Area.FromGrid(layout.Cells!, layout.Width, layout.Height)
                };
                session.Handle(Convert.FromHexString("009A000000000000000000"), -InstanceSessionPoe2.ArrivalSeconds);
                double now = 0;
                session.Tick(now);
                void Move((int X, int Y) cell, int? stairIndex = null)
                {
                    if (click && stairIndex is int id)
                        session.Handle(Convert.FromHexString($"01A5002000C2660400FF08{session.ExitId(id):X8}{cell.X:X8}{cell.Y:X8}"), now);
                    else session.Walk.WalkTo(cell.X, cell.Y, now);
                    for (int tick = 0; tick < 125; tick++) session.Tick(now += 0.02);
                    Assert.Null(session.LeavingTo);
                }

                Move(start, index);
                Assert.Equal(target, Assert.Single(session.InAreaTaken).To);
                Assert.Equal(target, session.Walk.Cell(now));
                Assert.True(layout.Walkable!(target.X, target.Y));

                // Rearm the actual partner without recreating the session or placing the player again.
                var away = Away(target);
                Move(away);
                Assert.Equal(away, session.Walk.Cell(now));
                Assert.Single(session.InAreaTaken);
                Move(target, partner.index);
                Assert.Equal(2, session.InAreaTaken.Count);
                Assert.Equal(start, session.InAreaTaken[1].To);
                Assert.Equal(start, session.Walk.Cell(now));
                Assert.True(layout.Walkable!(start.X, start.Y));
            }
        }
        output.WriteLine($"Manor seed 1: {stairs.Count} directed stairs, one round trip each by walking and object interaction.");
    }
}
