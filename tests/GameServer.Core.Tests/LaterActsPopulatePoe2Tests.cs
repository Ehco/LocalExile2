using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Placed = GameServer.Core.World.Poe2Areas.PlacedObject;

namespace GameServer.Core.Tests;

/// <summary>PoE2 wave 99: the later acts' server objects, vendors and monster data merged behind Act 1's, and the
/// caravan's 26 ExitTransition objects by connection. Shares <see cref="LaterActsPoe2Tests"/>' collection: the served
/// areas, the caravan and the vendors' shops are global.</summary>
[Collection(nameof(LaterActsPoe2Tests))]
public class LaterActsPopulatePoe2Tests : IDisposable
{
    static readonly string[] Destinations = ["G2_1", "G2_2", "G2_4_1", "G2_5_1", "G2_6", "G2_8", "G2_10_1", "G2_11", "G2_12", "G2_13", "G2_3a", "G3_1", "ExpeditionSubArea_Kalguur_Act2"];
    static readonly Poe2Areas.Area G2Town = new("G2_town", 0x6a61, 32, [.. Destinations, .. Destinations], Town: true, Act: 2);
    static readonly Poe2Areas.Area G2_2 = new("G2_2", 0x9539, 19, ["G2_town", "G2_3", "G2_town"], Act: 2);

    public LaterActsPopulatePoe2Tests() => Poe2Areas.ServeLaterActs([G2Town, G2_2]);

    public void Dispose()
    {
        Poe2Areas.ServeLaterActs([]);
        Poe2Shops.NpcShops = new Dictionary<string, (Poe2Shops.Vendor, ushort)>(StringComparer.OrdinalIgnoreCase);
    }

    const string Exit = Poe2Travel.CaravanExitType;

    // town_Worship.arm's objects as the generator places them (lg.ps1 poe2 objects G2_town with LEVELGEN_OBJECTS_OF):
    // 7 exits at the council ramp, the two ramps, 5 more at the council ramp, 13 at the side ramp, 1 at the council ramp.
    static List<Placed> Worship()
    {
        Placed Door(int x, int y) => new(Exit, "generic_cylinder_red_1.ao", "town_Worship.arm", x, y, 0);
        var objects = new List<Placed>();
        for (int i = 0; i < 7; i++) objects.Add(Door(563, 297));
        objects.Add(new(Poe2Travel.CouncilRampType, "CaravanRampLong.ao", "town_Worship.arm", 563, 305, 0));
        objects.Add(new(Poe2Travel.SideRampType, "CaravanRampShort.ao", "town_Worship.arm", 386, 348, 0));
        for (int i = 0; i < 5; i++) objects.Add(Door(563, 297));
        objects.Add(Door(386, 344));
        for (int i = 0; i < 12; i++) objects.Add(Door(386, 349));
        objects.Add(Door(563, 297));
        return objects;
    }

    [Fact]
    public void The_caravans_exit_objects_go_to_the_towns_connections_in_room_order_one_per_destination_and_ramp()
    {
        var doors = Poe2Travel.CaravanDoors(G2Town, Worship());

        Assert.Equal(26, doors.Count);
        Assert.Equal([.. Enumerable.Range(0, 12), 25], doors.Where(d => !d.Side).Select(d => d.Index));
        Assert.Equal(Enumerable.Range(12, 13), doors.Where(d => d.Side).Select(d => d.Index));
        // Each ramp reaches every one of the 13 destinations exactly once.
        Assert.Equal(Destinations.Order(), doors.Where(d => !d.Side).Select(d => d.Destination).Order());
        Assert.Equal(Destinations.Order(), doors.Where(d => d.Side).Select(d => d.Destination).Order());
        Assert.Empty(Poe2Travel.CaravanDoors(G2Town, []));
    }

    [Fact]
    public void The_caravans_way_out_is_the_parked_stops_door_at_the_council_ramp()
    {
        var council = Poe2Travel.CaravanExit(G2Town, Worship(), "G2_2")!;
        Assert.Equal((563, 297, G2_2.Hash, 1), (council.GridX, council.GridY, council.DestinationHash16, council.Index));
    }

    [Fact]
    public void The_side_ramp_is_open_from_the_kings_death_until_act_three_while_the_caravan_stops_nowhere()
    {
        // CaravanBlocker, CaravanBlocker2 and CaravanUnblocker.ot (build 27491293).
        Poe2QuestBlocking.Held[] blockers = [.. new Poe2QuestBlocking.Keys[]
        {
            new(10, Block: "CaravanStopping"), new(10, Unblock: "A2PerennialKingSlain"), new(10, BlockAll: "Visited-G3_1"),
        }.Select(k => new Poe2QuestBlocking.Held("", 386, 351, k))];
        for (int i = 0; i < 8; i++)
        {
            string[] flags = [.. new[] { "A2PerennialKingSlain", "CaravanStopping", "Visited-G3_1" }.Where((_, bit) => (i >> bit & 1) != 0)];
            Assert.Equal(i == 1, Poe2Travel.SideRampOpen(blockers, flags.ToHashSet()));
        }
        Assert.False(Poe2Travel.SideRampOpen([], new HashSet<string> { "A2PerennialKingSlain" }));
    }

    [Fact]
    public void The_town_scene_is_wire_0x146_on_1_0() =>
        Assert.Equal("0146000000000000" + "0D", Convert.ToHexString(Poe2WireIds.Client100.ToWire(InstanceProtocolPoe2.TownScene(Poe2Travel.RevealScene))));

    static NpcTalk Buy => new(7, "BuyItems");

    [Fact]
    public void Later_vendors_name_their_own_npc_shop_rows_and_act_one_keeps_wave_71s()
    {
        Assert.Equal(Poe2Shops.Vendor.Weapons, Poe2Shops.VendorOfShop("G2_Weapons"));
        Assert.Equal(Poe2Shops.Vendor.Magic, Poe2Shops.VendorOfShop("G4_Magic"));
        Assert.Equal(Poe2Shops.Vendor.Gamble, Poe2Shops.VendorOfShop("G6_Gamble"));
        Assert.Equal(Poe2Shops.Vendor.Weapons, Poe2Shops.VendorOfShop("A4KaruiWeaponVendor"));
        Assert.Equal(Poe2Shops.Vendor.Magic, Poe2Shops.VendorOfShop("InterludeCasterVendor"));
        Assert.Equal(Poe2Shops.Vendor.Supplies, Poe2Shops.VendorOfShop("FarrowRuneGamble"));

        Poe2Serverish(out var trader, out var risu, out var glyph);
        Poe2Shops.NpcShops = Poe2Shops.ShopsOf([trader, risu, glyph]);

        Assert.Equal(2, Poe2Shops.NpcShops.Count);   // the glyph offers no BuyItems
        Assert.Equal((Poe2Shops.Vendor.Weapons, (ushort)15), (Poe2Shops.VendorOf(trader.Id), Poe2Shops.ShopRow(trader.Id)));
        Assert.Equal((Poe2Shops.Vendor.Gamble, (ushort)17), (Poe2Shops.VendorOf(risu.Id), Poe2Shops.ShopRow(risu.Id)));
        Assert.Equal((Poe2Shops.Vendor.Supplies, (ushort)0), (Poe2Shops.VendorOf(glyph.Id), Poe2Shops.ShopRow(glyph.Id)));
        // Act 1's vendors are not in the table: their rows stay 12 / 13 / 14.
        Assert.Equal((ushort)12, Poe2Shops.ShopRow("Metadata/NPC/Four_Act1/RenlyAfterIronCount"));
        Assert.Equal((ushort)14, Poe2Shops.ShopRow("Metadata/NPC/Four_Act1/Finn"));
    }

    static void Poe2Serverish(out Poe2ServerObjects.ObjectType trader, out Poe2ServerObjects.ObjectType risu, out Poe2ServerObjects.ObjectType glyph)
    {
        string[] npc = ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon"];
        trader = new("Metadata/NPC/Four_Act2/MarakethTrader", [.. npc, "ControlZone", "Functions"], Talk: [Buy], Shop: "G2_Weapons", ShopRow: 15);
        risu = new("Metadata/NPC/Four_Act2/RisuCaravan", npc, Talk: [Buy], Shop: "G2_Gamble", ShopRow: 17, TalkFrom: "Metadata/NPC/Four_Act2/RisuCouncil");
        glyph = new("Metadata/NPC/Four_Act2/CrimsonShoresGlyph", [.. npc, "Transitionable"], Talk: [new(0, "Gossip")], Shop: "Kirac", ShopRow: 3);
    }

    [Fact]
    public void Later_object_types_join_act_ones_which_win_and_live_only_keeps_layouts_read_live()
    {
        string[] renly = ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];
        var act1 = new Dictionary<string, Poe2ServerObjects.ObjectType>(StringComparer.OrdinalIgnoreCase)
        {
            ["Metadata/NPC/Four_Act1/Renly"] = new("Metadata/NPC/Four_Act1/Renly", renly),
        };
        Poe2Serverish(out var trader, out _, out _);
        Poe2ServerObjects.ObjectType alva = new("Metadata/NPC/Four_Act3/AlvaZigguratEncampment", renly);
        // Same data-carrying components as Renly, with a Pathfinding and a Functions between them: Renly's layout.
        Poe2ServerObjects.ObjectType kanu = new("Metadata/NPC/Four_Act4/G4_8b/KanuX",
            ["Positioned", "Animated", "BaseEvents", "Pathfinding", "InteractionAction", "NPC", "MinimapIcon", "Functions", "Transitionable", "StateMachine"]);
        Poe2ServerObjects.ObjectType renlyAgain = new("Metadata/NPC/Four_Act1/Renly", ["Positioned"]);
        var notes = new List<string>();

        var all = Poe2ServerObjects.WithLater(act1, [trader, alva, kanu, renlyAgain], liveLayoutsOnly: false, notes);
        Assert.Equal(4, all.Count);
        Assert.Equal(renly, all["Metadata/NPC/Four_Act1/Renly"].Components);
        // The trader's ControlZone (no data) is written now.
        Assert.True(ServerObjectPoe2.CanSerialize(trader.Id, trader.Components));

        var live = Poe2ServerObjects.WithLater(act1, [trader, alva, kanu], liveLayoutsOnly: true, notes);
        Assert.Equal(["Metadata/NPC/Four_Act1/Renly", alva.Id, kanu.Id], live.Keys.Order(StringComparer.Ordinal));
        Assert.Contains(notes, n => n.Contains("MarakethTrader"));
        Assert.Equal(Poe2ServerObjects.Layout(renly), Poe2ServerObjects.Layout(kanu.Components));
    }

    [Fact]
    public void Later_varieties_and_packs_join_act_ones_which_win()
    {
        Poe2MonsterPacks.Pack Pack(string id) => new(id, 1, 2, [("v", 1)]);
        var packs = Poe2MonsterPacks.WithLater(
            new Dictionary<string, IReadOnlyList<Poe2MonsterPacks.Pack>> { ["G1_2"] = [Pack("act1")] },
            new Dictionary<string, IReadOnlyList<Poe2MonsterPacks.Pack>> { ["G1_2"] = [Pack("later")], ["G2_2"] = [Pack("g22")] });
        Assert.Equal(("act1", "g22"), (packs["G1_2"][0].Id, packs["G2_2"][0].Id));
    }
}
