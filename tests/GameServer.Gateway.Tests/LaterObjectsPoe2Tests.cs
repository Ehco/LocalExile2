using GameServer.Core.World;

namespace GameServer.Gateway.Tests;

/// <summary>PoE2 wave 99: the later acts' server objects file (data/poe2/server-objects-later.json, here a made-up one)
/// joins Act 1's only with Game_POE2_LATER_ACTS on, and its vendors get their own shops. The vendors' shops are global:
/// this class shares the later-acts collection and clears them after.</summary>
[Collection(nameof(LaterActsPoe2Tests))]
public class LaterObjectsPoe2Tests : IDisposable
{
    readonly string _path = Path.Combine(Path.GetTempPath(), $"server-objects-later-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        File.Delete(_path);
        Poe2Shops.NpcShops = new Dictionary<string, (Poe2Shops.Vendor, ushort)>(StringComparer.OrdinalIgnoreCase);
    }

    const string Later = """
        [
         {"id":"Metadata/NPC/Four_Act1/Renly","components":["Positioned"],"talk":[]},
         {"id":"Metadata/NPC/Four_Act2/MarakethMystic","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon"],
          "sharedStates":[],"questFlagStates":[],"talk":[{"index":2,"category":"BuyItems"},{"index":3,"category":"SellItems"}],"npcRow":331,
          "shop":"G2_Magic","shopRow":16},
         {"id":"Metadata/NPC/Four_Act3/AlvaZigguratEncampmentNearTimePortal","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon"],
          "talk":[{"index":1,"category":"BuyItems"}],"shop":"G3_Gamble","shopRow":20,"talkFrom":"Metadata/NPC/Four_Act3/AlvaZigguratEncampment"}
        ]
        """;

    static readonly Dictionary<string, Poe2ServerObjects.ObjectType> Act1 = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Metadata/NPC/Four_Act1/Renly"] = new("Metadata/NPC/Four_Act1/Renly",
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"]),
    };

    [Fact]
    public void The_later_file_joins_act_ones_types_only_with_the_switch_and_names_the_vendors_shops()
    {
        File.WriteAllText(_path, Later);

        Assert.Same(Act1, Program.Poe2LaterObjectTypes(Act1, _path, on: false));
        Assert.Empty(Poe2Shops.NpcShops);

        var types = Program.Poe2LaterObjectTypes(Act1, _path, on: true, mode: "all");
        Assert.Equal(3, types.Count);
        Assert.Equal(8, types["Metadata/NPC/Four_Act1/Renly"].Components.Length);   // Act 1's row wins
        Assert.Equal("Metadata/NPC/Four_Act3/AlvaZigguratEncampment", types["Metadata/NPC/Four_Act3/AlvaZigguratEncampmentNearTimePortal"].TalkFrom);
        Assert.Equal((ushort)16, Poe2Shops.ShopRow("Metadata/NPC/Four_Act2/MarakethMystic"));
        Assert.Equal(Poe2Shops.Vendor.Gamble, Poe2Shops.VendorOf("Metadata/NPC/Four_Act3/AlvaZigguratEncampmentNearTimePortal"));
        Assert.Equal((ushort)12, Poe2Shops.ShopRow("Metadata/NPC/Four_Act1/Renly"));

        // Without the file nothing changes.
        File.Delete(_path);
        Assert.Same(Act1, Program.Poe2LaterObjectTypes(Act1, _path, on: true));
    }
}
