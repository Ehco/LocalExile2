using GameServer.Data.Terrain.Generation;
using LevelGenTool;

namespace GameServer.Data.Tests;

/// <summary>`lg.ps1 poe2 diff`'s pieces (scripts/re/levelgen/Poe2Trace.cs) on made-up PoE2 traces: the record layouts of
/// poe2-gentrace.js, the draw comparison and its alignment, and the PoE2 kinds the port's RNG records
/// (<see cref="LevelRandom.Poe2Log"/>). No game files.</summary>
public class Poe2TraceDiffTests
{
    const string Trace = """
        {"type": "generation", "area": "X_town", "level": 15, "seed": 7, "finalSeed": 7, "tileHash": 4000000000, "w": 2, "h": 1,
         "tiles": [[0, 0, "Metadata/a.tdt", -1, 3, 0, 0], [1, 0, "Metadata/a.tdt", -1, 3, 1, 0]],
         "draws": [["L", "0x141fb47f7", 3702296299, 12345], ["l", "0x141fb47f7", 6, 2], ["n", "0x142008418", 4294967295, 1791095845],
                   ["g", "0x1420aaaaa", 11, 4, -5], ["i", "0x1420bbbbb", 3, 2, 0], ["u", "0x1420ccccc", 9, 8], ["r", "0x1420ddddd", 0, 77]],
         "graphs": [["relax", 3, [[12, 12, "town", 0, [null, 0, null, null], 1]], [[0, 0, "Metadata/e.et", [[1, 2], [3, 4]], [0, 1], [], [], [2, 5]]]]],
         "dropped": 0, "client": "poe2"}
        """;

    [Fact]
    public void RecordsKeepTheirLayouts()
    {
        var t = Poe2Trace.Parse(Trace);
        Assert.Equal(("X_town", 7u, 15, 4000000000u, 2, 1), (t.Area, t.Seed, t.Level, t.TileHash!.Value, t.W, t.H));
        Assert.Equal(7, t.Records.Count);
        // 'L' is [L, caller, LCG before, LCG after]; 'l' LcgBelow [l, caller, n, result].
        Assert.Equal(new TraceDraw(0, 'L', "0x141fb47f7", 3702296299, 12345), t.Records[0]);
        Assert.Equal(new TraceDraw(1, 'l', "0x141fb47f7", 6, 2), t.Records[1]);
        // 'g' / 'i' are [kind, caller, n, result − lo, lo]; a negative lo is kept as its 32 bits.
        Assert.Equal(new TraceDraw(3, 'g', "0x1420aaaaa", 11, 4, unchecked((uint)-5)), t.Records[3]);
        Assert.Equal("g(n=11, lo=-5) = -1 from 0x1420aaaaa", t.Records[3].ToString());
        Assert.Equal(new TraceDraw(4, 'i', "0x1420bbbbb", 3, 2, 0), t.Records[4]);
        Assert.Equal(new TraceTile(1, 0, "Metadata/a.tdt", -1, 3, 1, 0), t.Tiles[1]);
    }

    [Fact]
    public void DrawsLeaveOutLcgStatesAndRawUnlessAsked()
    {
        var t = Poe2Trace.Parse(Trace);
        Assert.Equal("lngiu", string.Concat(t.Draws().Select(d => d.Kind)));
        Assert.Equal("lngiur", string.Concat(t.Draws(raw: true).Select(d => d.Kind)));
        // A graph snapshot counts every record before it ('L' included): 3 records are 2 draws.
        Assert.Equal(2, DrawDiff.DrawsBefore(t.Records, t.Graphs[0].Records));
    }

    [Fact]
    public void GraphSnapshotsReadAsText()
    {
        var g = Poe2Trace.Parse(Trace).Graphs.Single();
        Assert.Equal(("relax", 3), (g.Stage, g.Records));
        Assert.Equal("(12, 12) 'town' h0 slots [-,0,-,-] placed 1", g.Nodes.Single());
        Assert.Equal("0->0 e pts [(1, 2) (3, 4)] flags [0,1] v [] off [] w [2,5]", g.Edges.Single());
    }

    [Fact]
    public void UniformFamilyMatchesAcrossKindsButLoMustAgree()
    {
        var g = new TraceDraw(0, 'g', "c", 11, 4, 5);
        Assert.True(DrawDiff.Same(g, new Poe2Draw('g', 11, 4, 5)));
        Assert.False(DrawDiff.Same(g, new Poe2Draw('g', 11, 4, 6)));
        // A port 'u' knows no lo; 'i' and 'g' are the same family as 'u'.
        Assert.True(DrawDiff.Same(g, new Poe2Draw('u', 11, 4)));
        Assert.True(DrawDiff.Same(new TraceDraw(0, 'i', "c", 3, 2, 0), new Poe2Draw('i', 3, 2)));
        Assert.False(DrawDiff.Same(new TraceDraw(0, 'n', "c", 3, 2), new Poe2Draw('i', 3, 2)));
        Assert.False(DrawDiff.Same(new TraceDraw(0, 'l', "c", 3, 2), new Poe2Draw('l', 3, 1)));
    }

    [Fact]
    public void CompareFindsTheFirstDivergenceAndKindOnlyDifferences()
    {
        var client = new List<TraceDraw> { new(0, 'n', "a", 8, 3), new(1, 'g', "b", 4, 1, 0), new(2, 'n', "c", 2, 1) };
        var port = new List<Poe2Draw> { new('n', 8, 3), new('i', 4, 1), new('n', 2, 0) };
        var r = DrawDiff.Compare(client, port);
        Assert.Equal(2, r.Same);
        Assert.Equal(1, r.FirstKindOnly);
        Assert.Equal(client[2], r.Client);
        Assert.Equal(port[2], r.Port);
        var end = DrawDiff.Compare(client.Take(2).ToList(), port);
        Assert.Null(end.Client);
        Assert.Equal(port[2], end.Port);
    }

    [Fact]
    public void AlignSkipsTheClientsDrawsBeforeThePortsFirst()
    {
        // The client's pre-pass draws (n(100) …) come first; the port starts at the pick. The longest run wins over an
        // earlier lone match.
        var client = new List<TraceDraw>
        {
            new(0, 'n', "p", 100, 44), new(1, 'n', "q", 8, 3), new(2, 'n', "p", 100, 39),
            new(3, 'n', "q", 8, 3), new(4, 'n', "r", 2, 1), new(5, 'n', "r", 2, 0),
        };
        var port = new List<Poe2Draw> { new('n', 8, 3), new('n', 2, 1), new('n', 2, 0) };
        Assert.Equal(3, DrawDiff.Align(client, port));
        Assert.Null(DrawDiff.Align(client, [new Poe2Draw('n', 5, 5)]));
        Assert.Equal("p nx2, q nx2, r nx2", DrawDiff.Callers(client, 0, 6));
    }

    [Fact]
    public void BlocksResyncAfterADrawOnlyOneSideMakes()
    {
        var client = new List<TraceDraw> { new(0, 'n', "a", 9, 1), new(1, 'n', "a", 2, 0), new(2, 'n', "a", 2, 1), new(3, 'n', "a", 2, 1), new(4, 'n', "a", 2, 0), new(5, 'n', "z", 7, 7) };
        // The port draws an extra l(840) after the first draw, and the client one more draw at the end.
        var port = new List<Poe2Draw> { new('n', 9, 1), new('l', 840, 662), new('n', 2, 0), new('n', 2, 1), new('n', 2, 1), new('n', 2, 0) };
        var blocks = DrawDiff.Blocks(client, port);
        Assert.Equal([new DrawDiff.Block(1, 0, 1, 1), new DrawDiff.Block(5, 1, 6, 0)], blocks);
    }

    [Fact]
    public void ThePortsRandomRecordsThePoe2Kinds()
    {
        var r = new LevelRandom(1) { Poe2Log = [], Log = [], Where = () => "here" };
        r.Next(8u);
        r.Range(-3, 3);
        r.Shuffle(new List<int> { 1, 2, 3 }, 1);
        r.PickIndex(6);
        r.NextRaw();
        Assert.Equal("nginlr", string.Concat(r.Poe2Log!.Select(d => d.Kind)));
        Assert.All(r.Poe2Log!, d => Assert.Equal("here", d.Where));
        // Range: argument n = hi − lo + 1, result − lo, and lo; the value is lo + result.
        var g = r.Poe2Log![1];
        Assert.Equal(('g', 7u, unchecked((uint)-3)), (g.Kind, g.Arg, g.Lo));
        // PickIndex: Next(0xffffffff), then one LcgBelow(6) record with the index (not PoE1's LcgBits steps).
        Assert.Equal(('l', 6u), (r.Poe2Log![4].Kind, r.Poe2Log![4].Arg));
        // PoE1's log is unchanged: n, u (Range's Uniform), u (the shuffle), n, then LcgBits' 'l' tries.
        Assert.StartsWith("nuunl", string.Concat(r.Log!.Select(d => d.Kind)));
        Assert.All(r.Log!.Skip(4), d => Assert.Equal(('l', 3u), (d.Kind, d.Arg)));
    }

    [Fact]
    public void Poe2LogDoesNotChangeTheDraws()
    {
        var a = new LevelRandom(5);
        var b = new LevelRandom(5) { Poe2Log = [] };
        var xs = new[] { a.Next(100u), (uint)a.Range(2, 9), a.Uniform(7), (uint)a.PickIndex(5), a.NextRaw() };
        var ys = new[] { b.Next(100u), (uint)b.Range(2, 9), b.Uniform(7), (uint)b.PickIndex(5), b.NextRaw() };
        Assert.Equal(xs, ys);
        Assert.Equal(a.Draws, b.Draws);
    }
}
