using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Gateway.Tests;

// PoE2 wave 86: a generated level's "uniqueXN" room tags reach the area data, and the exits pair its stairs.
public class InAreaStairsPoe2Tests : IDisposable
{
    readonly string _folder = Directory.CreateTempSubdirectory("poe2stairs").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    const string Animate = "Metadata/MiscellaneousObjects/AreaTransition_Animate";

    static Poe2Level Manor(string area, uint seed) =>
        new(area, seed, 4, 4, new byte[16], [
                new(Animate, "g.ao", "r/entry.arm", 0, 0, 0),
                new(Animate, "g.ao", "r/stairs_down_1.arm", 1, 1, 0),
                new(Animate, "g.ao", "r/stairs_up_1.arm", 3, 3, 0)],
            [], new Dictionary<string, Poe2Entrance> { ["r/entry.arm"] = new(1, FromName: true) }, 7, 0, [])
        {
            RoomTags = new Dictionary<string, string> { ["r/stairs_down_1.arm"] = "A1", ["r/stairs_up_1.arm"] = "A1" },
        };

    // Two paired staircases with enough approach room to leave and re-arm each landing.
    // A ground move exercises click-to-move. Only a live client can tell us what clicking the object sends.
    [Theory]
    [InlineData("walk")]
    [InlineData("ground")]
    [InlineData("blocked")]
    [InlineData("chest")]
    [InlineData("object")]
    [InlineData("object-blocked")]
    [InlineData("object-near")]
    [InlineData("object-chest")]
    public void Each_manor_stair_lands_once_and_rearms_after_walking_away(string scenario)
    {
        var manor = Poe2Areas.ById("G1_15")!;
        var tags = new Dictionary<string, string>
        {
            ["a/down.arm"] = "A1", ["a/up.arm"] = "A1", ["b/down.arm"] = "B0", ["b/up.arm"] = "B0",
        };
        var exits = Poe2Areas.Exits(manor, [
            new(Animate, "g.ao", "a/down.arm", 200, 200, 0),
            new(Animate, "g.ao", "b/up.arm", 340, 340, 0),
            new(Animate, "g.ao", "b/down.arm", 260, 260, 0),
            new(Animate, "g.ao", "a/up.arm", 400, 400, 0),
        ], [], new Dictionary<string, int>(), tags);
        var stairs = exits.Where(e => e.InAreaTarget.HasValue).ToArray();
        Assert.Equal(4, stairs.Length);

        foreach (var stair in stairs)
        {
            var start = (X: stair.GridX, Y: stair.GridY);
            var target = stair.InAreaTarget!.Value;
            bool Walkable(int x, int y) => scenario is not ("blocked" or "object-blocked") || (x, y) != target;
            var chest = new Poe2Chests.ChestType("Metadata/Chests/MossyChest11",
                ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction"],
                "Metadata/Chests/MossyChests/MossyChest11.ao", "Chest", 25, Drops: 1);
            // Eight cells is outside a stair's trigger but inside the guard for new area arrivals.
            int approachDistance = scenario == "object-near" ? 8 : 14;
            var session = new InstanceSessionPoe2(new(start.X - approachDistance, start.Y, 100), area: manor, exits: exits,
                walkable: Walkable, chests: [Poe2Chests.Of(chest, start.X + 46, start.Y)])
            {
                WalkArea = new Poe2Pathfinder.Area(512, 512, (x, y) => Walkable(x, y) ? 255 : 0),
            };
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
            double now = 0;
            session.Tick(now);
            if (scenario is "chest" or "object-chest")
            {
                var use = Convert.FromHexString($"01A5002000C2660400FF08{session.ChestId(0):X8}{start.X + 46:X8}{start.Y:X8}");
                var action = Assert.Single(session.Handle(use, now));
                Assert.Equal(InstanceSkillsPoe2.ActionStartedId, System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(action));
                session.Tick(now += 0.055);
                Assert.Empty(session.OpenedChests);
            }

            void Go(int x, int y, bool approach = true)
            {
                if (approach && scenario.StartsWith("object", StringComparison.Ordinal))
                {
                    var index = exits.ToList().FindIndex(e => (e.GridX, e.GridY) == (x, y));
                    Assert.True(index >= 0);
                    // Deliberately stale cursor cell. Resolve the exit from the entity ID.
                    var click = Convert.FromHexString($"01A5002000C2660400FF08{session.ExitId(index):X8}0000000100000001");
                    Assert.NotEmpty(session.Handle(click, now));
                }
                else if (scenario is "ground" or "chest")
                {
                    var here = session.Walk.Cell(now);
                    session.Handle(Convert.FromHexString($"01A500200029090400FF00{x - here.X:X8}{y - here.Y:X8}"), now);
                    session.Handle(Convert.FromHexString("01AD002000290900"), now + 0.001);
                }
                else session.Walk.WalkTo(x, y, now);
                int taken = session.InAreaTaken.Count;
                var sent = new List<byte[]>();
                for (int tick = 0; tick < 125; tick++) sent.AddRange(session.Tick(now += 0.02));
                // A stair taken stops the client's walk on the old floor (0x64) and then sets the cell (0x1dd), once.
                foreach (var (from, to) in session.InAreaTaken.Skip(taken))
                {
                    var teleport = InstanceMovementPoe2.Teleport(InstanceSessionPoe2.DefaultPlayerId, to.X, to.Y);
                    int at = sent.FindIndex(m => m.SequenceEqual(teleport));
                    Assert.True(at > 0);
                    Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(InstanceSessionPoe2.DefaultPlayerId, 0, 0, from.X, from.Y), sent[at - 1]);
                    Assert.Single(sent, m => m.SequenceEqual(teleport));
                }
                Assert.Null(session.LeavingTo);
                Assert.Empty(session.OpenedChests);
            }

            Go(start.X, start.Y);
            var landing = Assert.Single(session.InAreaTaken).To;
            Assert.Equal(landing, session.Walk.Cell(now));
            Assert.True(Walkable(landing.X, landing.Y));
            if (scenario is "blocked" or "object-blocked")
                Assert.Equal(1, Math.Max(Math.Abs(target.X - landing.X), Math.Abs(target.Y - landing.Y)));
            else Assert.Equal(target, landing);

            Go(landing.X - approachDistance, landing.Y, approach: false);
            Assert.Single(session.InAreaTaken);
            Go(target.X, target.Y);
            Assert.Equal(2, session.InAreaTaken.Count);
            Assert.Equal(start, session.InAreaTaken[1].To);
            Assert.Equal(start, session.Walk.Cell(now));
        }
    }

    [Fact]
    public void An_unreachable_partner_never_places_the_player_on_blocked_terrain()
    {
        var manor = Poe2Areas.ById("G1_15")!;
        var exits = Poe2Areas.Exits(manor, [
            new(Animate, "g.ao", "a/down.arm", 200, 200, 0),
            new(Animate, "g.ao", "a/up.arm", 400, 400, 0),
        ], [], new Dictionary<string, int>(), new Dictionary<string, string>
        {
            ["a/down.arm"] = "A1", ["a/up.arm"] = "A1"
        });
        Assert.Equal(2, exits.Count);
        var session = new InstanceSessionPoe2(new(180, 200, 100), area: manor, exits: exits,
            walkable: (x, y) => x < 300);
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        session.Tick(0);
        session.Walk.WalkTo(200, 200, 0);
        for (int tick = 1; tick <= 125; tick++) session.Tick(tick * 0.02);
        Assert.Equal((200, 200), session.Walk.Cell(2.5));
        Assert.Empty(session.InAreaTaken);
        Assert.Null(session.LeavingTo);
    }

    [Fact]
    public async Task A_generated_levels_stairs_lead_within_the_area()
    {
        var levels = new ServerLevelsPoe2(ServerLevelsPoe2.Mode.Fallback, _folder, Manor, _ => { });

        var data = await levels.Load("G1_15", 1);
        var manor = Poe2Areas.ById("G1_15")!;
        var exits = Poe2Areas.Exits(manor, data.Objects!, [], data.Entrances, data.RoomTags);

        Assert.Equal("A1", data.RoomTags["r/stairs_up_1.arm"]);
        Assert.Equal(3, exits.Count);
        Assert.Contains(exits, e => (e.GridX, e.GridY) == (1, 1) && e.InAreaTarget == (3, 3) && e.DestinationHash16 == manor.Hash);
        Assert.Contains(exits, e => (e.GridX, e.GridY) == (3, 3) && e.InAreaTarget == (1, 1));
        Assert.Contains(exits, e => e.InAreaTarget is null && e.DestinationHash16 == Poe2Areas.ById("G1_14")!.Hash);
    }
}
