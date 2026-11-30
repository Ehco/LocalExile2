using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>Turning a tile graph by its subgraph's orientation (PoE2 <c>0x1420019d0</c> → <c>0x141f01a50</c> /
/// <c>0x141d21b10</c>, Agents/docs/re/011-level-generation.md §3d). The expected positions are the PoE2 client's: the
/// Grelwood (G1_4) seed 1 trace, <c>oldforest_S_N.tgr</c> at orientation 1, graph snapshot "relax".</summary>
public class TileGraphTurnTests
{
    // Two of oldforest_S_N.tgr's nodes and its edge between them (version 25), plus a free node with a locked
    // orientation, an x lock only and an offset rectangle.
    const string Graph = """
        version 25
        Size: 72 60
        MasterFile: "master.tsi"
        Nodes: 3
        Edges: 1
        ""
        ""
        ""
        1346 1300 1 0 "redvale" FR180 0 100 0 0 0 0 0 0 0 0 1 1
        265 81 1 0 "clearfell" R180 0 100 0 0 0 0 0 0 0 0 1 1
        500 400 0 "free" R90 0 100 0 0 0 1 -10 -20 30 40 1 0
        0 1 2 863 1200 725 1139 100 1 0 "asym.et" 0 0
        """;

    static EdgeType Type(string path, string? g1, string? g2) =>
        new(path, "T", g1, g2, 0, 1, false, false, [null, null], [false, false], 0, 0);

    static readonly Dictionary<string, EdgeType> Types = new()
    {
        ["asym.et"] = Type("asym.et", "a.gt", "b.gt"),
        ["sym.et"] = Type("sym.et", "a.gt", "a.gt"),
    };

    static TileGraph Parse(string text = Graph) => TileGraph.Parse(text);

    [Fact]
    public void QuarterTurnMovesNodesAndPointsLikeTheClient()
    {
        var g = Parse();
        // The client's cell height of the unturned graph is the turned x range: (x, y) → (H·23 − 1 − y, x).
        g.Turn(1, t => Types[t]);
        Assert.Equal((60, 72), (g.Width, g.Height));
        Assert.Equal((60 * 23 - 1 - 1300, 1346), (g.Nodes[0].X, g.Nodes[0].Y));
        Assert.Equal((60 * 23 - 1 - 81, 265), (g.Nodes[1].X, g.Nodes[1].Y));
        Assert.Equal([(60 * 23 - 1 - 1200, 863), (60 * 23 - 1 - 1139, 725)], g.Edges[0].Points);
        Assert.Equal(1, g.GraphOrientation);
    }

    [Fact]
    public void Grelwood_redvale_and_clearfell_land_where_the_client_put_them()
    {
        // G1_4 seed 1, 72 × 72: redvale (1346, 1415) → (240, 1346), clearfell (265, 81) → (1574, 265).
        var g = Parse(Graph.Replace("Size: 72 60", "Size: 72 72").Replace("1346 1300", "1346 1415"));
        g.Turn(1, t => Types[t]);
        Assert.Equal((240, 1346), (g.Nodes[0].X, g.Nodes[0].Y));
        Assert.Equal((1574, 265), (g.Nodes[1].X, g.Nodes[1].Y));
    }

    [Fact]
    public void NodeOrientationsComposeUnlessLocked()
    {
        var g = Parse();
        g.Turn(1, t => Types[t]);
        Assert.Equal(7, g.Nodes[0].Orientation);                            // FR180 then R90 (0x141d0e080 row 6)
        Assert.Equal(3, g.Nodes[1].Orientation);                            // R180 then R90 = R270
        Assert.Equal(1, g.Nodes[2].Orientation);                            // locked: stays R90
    }

    [Fact]
    public void OddTurnSwapsLocksAndTurnsTheOffsetRectangle()
    {
        var n = Parse().Nodes[2];
        var g = Parse();
        g.Turn(1, t => Types[t]);
        var m = g.Nodes[2];
        Assert.Equal((false, true), (m.LockX, m.LockY));
        // Corners (−10, −20) and (30, 40) as vectors (x, y) → (−y, x), then put back in order.
        Assert.Equal((-40, -10, 20, 30), (m.OffsetX1, m.OffsetY1, m.OffsetX2, m.OffsetY2));
        Assert.Equal((true, false), (n.LockX, n.LockY));
    }

    [Fact]
    public void MirrorFlipsTheChiralityOfDirectedEdgesOnly()
    {
        var g = Parse();
        g.Turn(4, t => Types[t]);
        Assert.Equal(0, g.Edges[0].Chirality);                              // asymmetric: 1 → 0
        Assert.Equal((72, 60), (g.Width, g.Height));
        Assert.Equal((72 * 23 - 1 - 1346, 1300), (g.Nodes[0].X, g.Nodes[0].Y));
        var s = Parse(Graph.Replace("asym.et", "sym.et"));
        s.Turn(4, t => Types[t]);
        Assert.Equal(1, s.Edges[0].Chirality);
    }

    [Fact]
    public void OrientationZeroAndAnyChangeNothing()
    {
        foreach (int code in new[] { 0, 8 })
        {
            var g = Parse();
            g.Turn(code, t => Types[t]);
            Assert.Equal((1346, 1300), (g.Nodes[0].X, g.Nodes[0].Y));
            Assert.Equal((72, 60, 0), (g.Width, g.Height, g.GraphOrientation));
        }
    }

    [Theory]
    [InlineData(0, new[] { 0, 1, 2, 3 })]
    [InlineData(1, new[] { 1, 2, 3, 0 })]
    [InlineData(3, new[] { 3, 0, 1, 2 })]
    [InlineData(4, new[] { 0, 3, 2, 1 })]
    [InlineData(7, new[] { 3, 2, 1, 0 })]
    [InlineData(8, new[] { 0, 1, 2, 3 })]
    public void SidesTurnWithTheOrientation(int code, int[] expected) =>
        Assert.Equal(expected, Enumerable.Range(0, 4).Select(s => Orientation.TurnSide(s, code)).ToArray());
}
