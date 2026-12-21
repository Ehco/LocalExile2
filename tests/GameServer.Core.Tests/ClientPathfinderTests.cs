using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class ClientPathfinderTests
{
    [Fact]
    public void Line_is_the_clients_bresenham()
    {
        Assert.Equal([(0, 0), (1, 0), (2, 1), (3, 1), (4, 2)], ClientPathfinder.Line((0, 0), (4, 2)));
        Assert.Equal([(0, 0), (0, 1), (1, 2), (1, 3)], ClientPathfinder.Line((0, 0), (1, 3)));
        Assert.Equal([(3, 3)], ClientPathfinder.Line((3, 3), (3, 3)));
    }
}
