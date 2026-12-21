using GameServer.Core.Protocol;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Gateway.Tests;

public class Poe2ServerDefaultsTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("PoE2", true)]
    [InlineData("poe1", false)]
    [InlineData("other", false)]
    public void Only_the_local_Poe2_profile_is_accepted(string? client, bool accepted) =>
        Assert.Equal(accepted, Poe2Build.AcceptsClient(client));

    [Fact]
    public void Camp_is_shared_by_league_while_Clearfell_is_private_by_default()
    {
        var registry = new InstanceRegistry { SeedFor = _ => 27 };
        ushort camp = Poe2Areas.ById("G1_town")!.Hash, field = Poe2Areas.ById("G1_2")!.Hash;
        var first = registry.Enter(camp, "One", "Standard");
        Assert.Same(first, registry.Enter(camp, "Two", "Standard"));
        Assert.NotSame(first, registry.Enter(camp, "Three", "Hardcore"));
        var solo = registry.Enter(field, "One", "Standard");
        Assert.NotSame(solo, registry.Enter(field, "Two", "Standard"));
        Assert.Equal(27u, solo.Seed);
        Assert.Same(solo, registry.Enter(field, "One", "Standard"));
    }

    [Fact]
    public void Level_starts_come_from_the_staged_Poe2_table_in_level_order()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Assert.Equal(0u, Poe2Experience.ExperienceFor(2, root.FullName));
            string folder = root.CreateSubdirectory("tables").FullName;
            File.WriteAllText(Path.Combine(folder, "ExperienceLevels.json"),
                """[{"Level":2,"Experience":525},{"Level":1,"Experience":0},{"Level":3,"Experience":3200000000}]""");
            Assert.Equal(0u, Poe2Experience.ExperienceFor(0, root.FullName));
            Assert.Equal(525u, Poe2Experience.ExperienceFor(2, root.FullName));
            Assert.Equal(3200000000u, Poe2Experience.ExperienceFor(3, root.FullName));
            Assert.Equal(0u, Poe2Experience.ExperienceFor(4, root.FullName));
        }
        finally { root.Delete(recursive: true); }
    }
}
