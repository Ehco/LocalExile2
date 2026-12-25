using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Cell = (int X, int Y);

namespace GameServer.Gateway.Tests;

public sealed partial class RealWorldPoe2Tests
{
    // Where a live client (Steam build 27491293) stopped the Miller's shield charges on the same Riverbank, in cells. The
    // straight line to the first, second and last player cell is walkable throughout, but too narrow for his body.
    [LocalWorldFact]
    public async Task Miller_charges_stop_where_the_generated_Riverbank_leaves_no_room_for_his_body()
    {
        using var manifest = OpenStage(out var stage);
        var layout = await Levels(stage).Load("G1_1", 1);
        var point = Assert.Single(layout.Points, p => p.Name == "mapboss");
        Assert.Equal((1247, 1204), ((int)point.X, (int)point.Y));
        int size = Poe2Monsters.Load(Path.Combine(stage, Poe2Monsters.DefaultPath))[Act1BossScripts.Miller].ObjectSize;
        Assert.Equal(5, size);
        foreach (var (player, x, y) in new (Cell, double, double)[]
            { ((1240, 1187), 1244.9, 1199.7), ((1231, 1167), 1243.9, 1197.0), ((1243, 1186), 1246.3, 1198.5), ((1238, 1173), 1245.2, 1198.5) })
        {
            var (cell, contact) = BossBodyMovesPoe2.ChargeStop((1247, 1204), player, size,
                (cx, cy) => layout.Cells![cy * layout.Width + cx]);
            output.WriteLine($"player={player} stop={cell} client=({x},{y})");
            Assert.False(contact);
            Assert.InRange(Math.Sqrt(Math.Pow(cell.X + 0.5 - x, 2) + Math.Pow(cell.Y + 0.5 - y, 2)), 0, 1.7);
        }
    }

    [LocalWorldFact]
    public async Task Miller_charges_on_the_generated_Riverbank_report_contact_and_landing()
    {
        using var manifest = OpenStage(out var stage);
        var bank = Poe2Areas.ById("G1_1")!;
        var layout = await Levels(stage).Load(bank.Id, 1);
        Assert.Equal("generated", layout.Source);
        var walkable = layout.Walkable!;
        var point = Assert.Single(layout.Points, p => p.Name == "mapboss");
        var intro = Assert.Single(layout.Points, p => p.Name == "default1" && p.Room.EndsWith("/entrance_intro.arm"));
        var paths = new Routes(layout, (intro.X, intro.Y), [], []);
        Cell origin = (point.X, point.Y);
        Assert.True(walkable(origin.X, origin.Y));
        var table = Poe2Bosses.Load(Path.Combine(stage, Poe2Bosses.DefaultPath));
        var miller = Assert.Single(table.InArea(bank.Id));
        Assert.Equal(Act1BossScripts.Miller, miller.Id);
        var varieties = Poe2Monsters.Load(Path.Combine(stage, Poe2Monsters.DefaultPath));
        var stats = Poe2Monsters.LoadLevels(Path.Combine(stage, Poe2Monsters.DefaultLevelsPath));
        var clips = Poe2AnimationClips.Load(Path.Combine(stage, Poe2AnimationClips.DefaultPath));
        var hitTypes = Poe2HitTypes.Load(Path.Combine(stage, Poe2HitTypes.DefaultPath));
        bool previous = MonsterObjectPoe2.AllowNoDataExtras;
        try
        {
            MonsterObjectPoe2.AllowNoDataExtras = true;
            var boss = Assert.Single(Poe2Monsters.InArea([new(miller.Id, null, null, origin.X, origin.Y, point.Angle)],
                varieties, bank.Level, stats, []));
            var skills = Poe2Bosses.SkillsFor(miller, boss.Level, boss.Attack);
            boss = boss with { Object = boss.Object with { Skills = skills } };
            foreach (var (effect, distance, delay) in new[] {
                ("SwollenMillerChargeNear", 18, 800), ("SwollenMillerChargeFar", 40, 800), ("TCSwollenMillerChargeEnraged", 32, 1000) })
            {
                var move = Assert.Single(Act1BossScripts.MillerScript.Phases.SelectMany(p => p.Moves), m => m.Effect == effect);
                var row = Assert.Single(miller.Skills, s => s.Id == effect).Effect;
                foreach (bool blocked in new[] { false, true })
                {
                    // Both player positions must be reachable from the campaign start. The blocked control has
                    // a natural obstacle in the direct path, even though the player can walk around it.
                    var options = (from y in Enumerable.Range(-distance, 2 * distance + 1)
                                   from x in Enumerable.Range(-distance, 2 * distance + 1)
                                   let cell = (X: origin.X + x, Y: origin.Y + y)
                                   where Math.Abs(Math.Sqrt(Distance(origin, cell)) - distance) <= 0.5 && paths.CanReach(cell, 0)
                                   let last = BossBodyMovesPoe2.LastWalkable(origin, cell, walkable)
                                   where blocked ? Distance(last, cell) > 9 : last == cell
                                   orderby Distance(last, cell) descending
                                   select cell).ToList();
                    Assert.NotEmpty(options);
                    Sample(boss, move, row, options[0], blocked, delay);
                }
            }
        }
        finally { MonsterObjectPoe2.AllowNoDataExtras = previous; }

        void Sample(Poe2Monster boss, BossMovePoe2 move, int row, Cell target, bool blocked, int delay)
        {
            var session = new InstanceSessionPoe2(new(target.X, target.Y, 50000), area: bank, monsters: [boss],
                walkable: walkable, random: new Random(2))
            {
                BossTable = table, AnimationClips = clips, HitTypes = hitTypes, RequireMiller = true,
            };
            BossMoveCastPoe2? cast = null;
            // Keep the campaign intro and isolate one move. Observe its cast without moving the boss.
            session.OverrideBoss(miller.Id, Act1BossScripts.MillerScript with
            {
                Phases = [new BossPhasePoe2("charge") { Moves = [move with { Use = (_, action) => { cast = action; return []; } }] }],
            });
            session.Handle(Convert.FromHexString("009A000000000000000000"), -InstanceSessionPoe2.ArrivalSeconds);
            int life = session.PlayerLife;
            int? start = null, contact = null, hitMessage = null;
            Cell? hitCell = null;
            for (int ms = 0; ms <= 4000; ms++)
            {
                double now = ms / 1000.0;
                foreach (var m in session.Tick(now))
                {
                    if (Code(m) == InstanceSkillsPoe2.ActionStartedId)
                    {
                        Assert.Null(start);
                        Assert.Equal(session.MonsterId(0), BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)));
                        Assert.Equal(miller.SkillId(move.Effect!), BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(m.Length - 7)));
                        start = ms;
                    }
                    if (Code(m) == InstanceSkillsPoe2.ActionHitId)
                    {
                        Assert.NotNull(start);
                        Assert.Null(hitMessage);
                        Assert.Equal(session.MonsterId(0), BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)));
                        hitMessage = ms - start;
                    }
                }
                if (session.PlayerLife < life && contact is null)
                {
                    Assert.NotNull(start);
                    contact = ms - start;
                    hitCell = session.MonsterCell(0, now);
                }
                if (ms == start + 1100) break;
            }
            Assert.NotNull(cast);
            Assert.NotNull(start);
            Assert.InRange(start.Value, 0, 2900);
            output.WriteLine($"{move.Effect} row={row} skill={cast.SkillId} blocked={blocked} from={cast.From} target={target} " +
                $"start={start}ms first loss={contact?.ToString() ?? "none"} boss at hit={hitCell} " +
                $"landing={cast.Body?.Landing?.ToString() ?? "none"} " +
                $"at +1100ms={session.MonsterCell(0, (start.Value + 1100) / 1000.0)}");
            Assert.Equal(origin, cast.From);
            Assert.Equal(target, cast.At);
            Assert.Equal(hitMessage, contact);
            if (blocked) Assert.Null(contact);
            else Assert.Equal(delay, contact);
        }
    }
}
