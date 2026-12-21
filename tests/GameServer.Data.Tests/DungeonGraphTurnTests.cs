using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>PoE2 dungeon graphs (.dgr) turned by their record's orientation (<c>0x141fff370</c> → the dungeon graph's
/// vtable slot 0, <c>0x141d220b0</c>) and turned subgraph records on a shared map (<c>0x14200f1d0</c> →
/// <c>0x142007090</c>); Agents/docs/re/011-level-generation.md §3c2 / §3c3. The Mud Burrow (G1_3) seed 1 trace,
/// <c>mudburrows_SW.dgr</c> at orientation 2, matches draw for draw with the turn.</summary>
public class DungeonGraphTurnTests
{
    // Two of mudburrows_SW.dgr's nodes (version 25, 5 × 6 units of 23 cells) and the edge between them: the untagged
    // "(best)" node at (58, 81) and the boss at (81, 104), R180.
    const string Dungeon = """
        version 25
        Size: 5 6
        MasterFile: "master.tsi"
        Nodes: 2
        Edges: 1
        ""
        ""
        ""
        Default%: 0 0 0 0
        58 81 1 0 "" (best) 0 100 0 0 0 0 0 0 0 0 N 0
        81 104 1 0 "boss" R180 0 100 0 0 0 0 0 0 0 0 N 0
        0 1 0 100 0 0 "rooms.et" 0 0 0 "" 0 "" 0 0 P N 0
        """;

    const string Tile = """
        version 25
        Size: 72 60
        MasterFile: "master.tsi"
        Nodes: 1
        Edges: 0
        ""
        ""
        ""
        500 400 0 "free" R90 0 100 0 0 0 0 0 0 0 0 1 0
        """;

    static EdgeType Type(string path) => new(path, "T", "a.gt", "a.gt", 0, 1, false, false, [null, null], [false, false], 0, 0);

    [Fact]
    public void MudBurrowNodesTurnToTheCellsTheClientFilled()
    {
        var g = TileGraph.Parse(Dungeon);
        Assert.True(g.IsDungeon);
        g.Turn(2, Type, tileGraph: false);
        // Unturned, the blank's cell (2, 3) lies inside the boss room's 2 × 2 at (2, 3): preparing before turning threw "Non-feature
        // node overlapping another node". Turned, the blank is at cell (2, 2) and the boss at (1, 1), as the trace's
        // draws (n(2964) for the blank, then its node door type) show.
        Assert.Equal((56, 56), (g.Nodes[0].X, g.Nodes[0].Y));
        Assert.Equal((33, 33), (g.Nodes[1].X, g.Nodes[1].Y));
        Assert.Equal((2, 2), (g.Nodes[0].X / 23, g.Nodes[0].Y / 23));
        Assert.Equal((1, 1), (g.Nodes[1].X / 23, g.Nodes[1].Y / 23));
        Assert.Equal(9, g.Nodes[0].Orientation);                           // "(best)" is not an orientation: kept
        Assert.Equal(0, g.Nodes[1].Orientation);                           // R180 then R180
        Assert.Equal((5, 6, 2), (g.Width, g.Height, g.GraphOrientation));
    }

    [Fact]
    public void DungeonTurnLeavesTheLocks()
    {
        // 0x141d220b0 has no counterpart of the tile graph's 0x141f01a50 lock swap.
        var g = TileGraph.Parse(Tile);
        g.Turn(1, Type, tileGraph: false);
        Assert.Equal((true, false), (g.Nodes[0].LockX, g.Nodes[0].LockY));
        Assert.Equal((60, 72), (g.Width, g.Height));
        var t = TileGraph.Parse(Tile);
        t.Turn(1, Type);
        Assert.Equal((false, true), (t.Nodes[0].LockX, t.Nodes[0].LockY));
    }

    [Theory]
    // Orientation 0: the record starts at the node rectangle's corner.
    [InlineData(0, 100, 50, 100, 50)]
    // R180: the node rectangle's far corner (100 + 20, 50 + 30) is the record's far corner (+ 26, + 36).
    [InlineData(2, 100, 50, 100 + 20 - 26, 50 + 30 - 36)]
    // R90 moves x by the (turned) widths, R270 y by the (turned) heights: the sizes are turned back before the table.
    [InlineData(1, 100, 50, 100 + 20 - 26, 50)]
    [InlineData(3, 100, 50, 100, 50 + 30 - 36)]
    public void TurnedSubgraphRecordsShareTheNodesFarCorner(int code, int x, int y, int rx, int ry)
    {
        // A graph node of 21 × 31 tiles (turned) and a record of 27 × 37 (turned, margins included).
        Assert.Equal((rx, ry), Orientation.SubgraphCorner(code, x, y, 21, 31, 27, 37));
    }
}
