using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Gateway.Tests;

/// <summary>The Water Goddess' shrine in The Buried Shrines on the local build: every level places "Ignite the Goddess"
/// on her, the default switches serve both, and the Essence of Water can be reached. Named after
/// <see cref="RealWorldPoe2Tests"/> so its filter runs both.</summary>
[Collection("Private campaign")]
public sealed class RealWorldPoe2TestsGoddess(LocalBundles bundles) : IClassFixture<LocalBundles>, IDisposable
{
    // The stage needs the later NPCs and a quest-objects.json with the goddess' object.
    sealed class GoddessStageTheoryAttribute : TheoryAttribute
    {
        public GoddessStageTheoryAttribute()
        {
            string? stage = Environment.GetEnvironmentVariable("LE2_STAGE");
            Skip = string.IsNullOrWhiteSpace(stage) ? "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md."
                : !Poe2Build.Is100 ? "The staged data is for the PoE2 1.0 profile."
                : !File.Exists(Path.Combine(stage, Poe2ServerObjects.LaterPath)) ? "The stage has no server-objects-later.json."
                : Poe2QuestObjects.Load(Path.Combine(stage, Poe2QuestObjects.DefaultPath)).ContainsKey(Poe2LaterQuests.GoddessBurn) ? null
                : "The stage's quest-objects.json is older than the Water Goddess' object (scripts/re/poe2/quest_objects.py).";
        }
    }

    public void Dispose()
    {
        Poe2Areas.ServeLaterActs([]);
        (Poe2Travel.Enabled, Poe2Travel.Current) = (false, null);
    }

    [GoddessStageTheory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(8)]
    public void Her_shrine_gives_the_essence(uint seed)
    {
        string stage = Path.GetFullPath(Environment.GetEnvironmentVariable("LE2_STAGE")!);
        Program.UsePoe2LaterActs(ServerLevelsPoe2.ReadGameFile);
        var area = Poe2Areas.ById("G2_4_3")!;
        var level = bundles.Generate(area.Id, seed);
        var walkable = InstanceSessionPoe2.Walkable(level.Walk, level.Width, level.Height);

        // The types as the Gateway merges them, with the default Game_POE2_LATER_OBJECTS.
        var notes = new List<string>();
        var types = Poe2QuestObjects.Merge(Poe2ServerObjects.WithLater(Poe2ServerObjects.Load(Path.Combine(stage, Poe2ServerObjects.DefaultPath)),
            Poe2ServerObjects.LoadLater(Path.Combine(stage, Poe2ServerObjects.LaterPath)), liveLayoutsOnly: true, notes),
            Poe2QuestObjects.Load(Path.Combine(stage, Poe2QuestObjects.DefaultPath)));
        var layout = ServerLevelsPoe2.From(level);
        var (_, objects) = Program.Poe2Layout("test", area.Hash, seed, layout);
        var placed = Poe2ServerObjects.InArea(Poe2Areas.WithTileNpcs(objects, layout.TileNpcs), types, notes);
        int burn = placed.ToList().FindIndex(o => o.TypePath == Poe2LaterQuests.GoddessBurn);
        int goddess = placed.ToList().FindIndex(o => Poe2LaterQuests.Goddesses.Contains(o.TypePath));
        Assert.True(burn >= 0 && goddess >= 0, string.Join("; ", notes));
        Assert.DoesNotContain(placed, o => o.TypePath.EndsWith("/WaterGoddess_Fire", StringComparison.Ordinal));
        Assert.False(walkable(placed[burn].GridX, placed[burn].GridY));

        // From the shrine's way in, 40 cells before her.
        var items = Poe2Items.Load(Path.Combine(stage, Poe2Items.DefaultPath));
        (int X, int Y) start = (placed[goddess].GridX, placed[goddess].GridY - 40);
        Assert.True(walkable(start.X, start.Y));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: start.X, GridY: start.Y, Life: 5000, ClassRow: 6), walkSpeed: 10,
            walkable: walkable, itemTypes: items, serverObjects: placed, questFlags: ["WaterGoddessIntroSeen"],
            quests: Poe2Quests.Load(Path.Combine(stage, Poe2Quests.DefaultPath)), area: area) { LaterActsTravel = true };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);

        void Use(uint id, double at)
        {
            session.Handle(Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8")
                + placed[burn].GridX.ToString("X8") + placed[burn].GridY.ToString("X8")), at);
            session.Handle(Convert.FromHexString("01AC00"), at);
            session.Tick(at + 4);
            var cell = session.Walk.Cell(at + 4);
            Assert.True(walkable(cell.X, cell.Y), $"the player stands on blocked ground at {cell}");
        }

        Use(session.ServerObjectId(burn), 0);
        Assert.DoesNotContain(Poe2LaterQuests.GoddessBurned, session.QuestFlags);
        Use(session.ServerObjectId(goddess), 5);
        session.Handle(Convert.FromHexString("00A10002"), 10);
        session.Handle(Convert.FromHexString("00A400"), 11);
        Assert.Contains(Poe2LaterQuests.GoddessPlea, session.QuestFlags);
        Use(session.ServerObjectId(burn), 15);
        Assert.Contains(Poe2LaterQuests.GoddessBurned, session.QuestFlags);
        session.Tick(40);
        var (id, ground) = Assert.Single(session.GroundItems);
        Assert.True(walkable(ground.GridX, ground.GridY));
        Use(id, 41);
        Assert.Contains("EssenceOfTheWaterGodHeld", session.QuestFlags);
        Assert.Single(session.MainInventory);
    }
}
