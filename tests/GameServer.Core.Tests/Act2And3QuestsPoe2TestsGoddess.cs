using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The City of Seven Waters: the Water Goddess' plea, "Ignite the Goddess", the Essence of Water and Zarka
/// (Poe2LaterQuests.GoddessBurn). Only with the later acts. Named after <see cref="Act2And3QuestsPoe2Tests"/> so its
/// filter runs both.</summary>
public class Act2And3QuestsPoe2TestsGoddess
{
    const string Held = "EssenceOfTheWaterGodHeld", Used = "EssenceOfTheWaterGodUsed", Received = "ZarkaA2EssenceReceived";
    const string Plea = Poe2LaterQuests.GoddessPlea, Burned = Poe2LaterQuests.GoddessBurned, Dropped = Poe2LaterQuests.EssenceDropped;
    const uint Goddess = 0x1001, Burn = 0x1002, Zarka = 0x1003;
    const double BurnSeconds = Poe2LaterQuests.GoddessBurnMs / 1000.0;

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Continue = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static readonly Poe2Items.ItemType Essence =
        new(Poe2LaterQuests.Essence, 0x5003, "Essence", 0x5003, 1, 1, 1, 1, ["Base", "Quest"]);

    static readonly Poe2Quests Quests = new([Plea, Burned, Dropped, Held, Used, Received, "WaterGoddessIntroSeen"], [],
        questItems: new Dictionary<string, Poe2Quests.QuestItem> { [Poe2LaterQuests.Essence] = new(Held, Used) });

    // The rows of build 27491293: WaterGoddessUnnamed (her option 2), the object on her, and Zarka's option 6.
    static readonly Poe2ServerObjects.ObjectType[] Types =
    [
        new("Metadata/NPC/Four_Act2/WaterGoddessUnnamed",
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "StateMachine", "Functions"],
            SharedStates: [.. new[] { "relaxed", "burned", "late", "drop_item" }.Select(s => new[] { JsonSerializer.SerializeToElement(s), JsonSerializer.SerializeToElement(0) })],
            Talk: [new(2, "Quests", Requires: ["WaterGoddessIntroSeen"], Start: [Plea], Finish: Plea, Voiced: true,
                Script: "ForEachInRangeOfType( 80, \"Metadata/QuestObjects/Four_Act2/WaterGoddess_Fire\", (){ SetStateTo( questable, 1 ); } ); triggerer.FinishNPCChat();")],
            NpcRow: 357),
        new(Poe2LaterQuests.GoddessBurn, ["Positioned", "BaseEvents", "Transitionable", "Animated", "InteractionAction"]),
        new("Metadata/NPC/Four_Act2/MarakethMystic", ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon"],
            Talk: [new(6, "Quests", Requires: [Held], Excludes: [Received], Start: [Received], Finish: Received)], NpcRow: 330),
    ];

    // She and the object on her are at (200, 200), the player 40 cells off by default.
    static InstanceSessionPoe2 Session(IEnumerable<string> flags, bool later = true, IEnumerable<SavedItem>? items = null, int playerY = 160,
        Func<int, int, bool>? walkable = null, bool essence = true)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: playerY, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            walkable: walkable, levelStarts: [0, 1, 2], itemTypes: essence ? new Dictionary<string, Poe2Items.ItemType> { [Essence.Id] = Essence } : [], items: items,
            serverObjects: [.. Types.Select(t => Poe2ServerObjects.Of(t, 200, 200))], questFlags: flags, quests: Quests) { LaterActsTravel = later };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static List<byte[]> Use(InstanceSessionPoe2 session, uint id, double at)
    {
        session.Handle(Click(id), at);
        session.Handle(InstanceCombatPoe2Tests.Release, at);
        return [.. session.Tick(at + 4)];
    }

    static byte[] Removed(uint id) => InstanceProtocolPoe2.RemoveObject(id);

    [Fact]
    public void Before_her_plea_nothing_burns_and_nothing_drops()
    {
        var session = Session(["WaterGoddessIntroSeen"]);
        Assert.Equal(1, session.ServerObjects[1].TransitionState);   // create_untransitioned: not targetable
        Assert.DoesNotContain(Removed(Burn), Use(session, Burn, 0));
        session.Tick(30);
        Assert.Equal(["WaterGoddessIntroSeen"], session.QuestFlags);
        Assert.Empty(session.GroundItems);
        Assert.Equal(0, session.ServerObjects[0].State("burned"));
    }

    [Fact]
    public void Her_plea_and_the_fire_give_one_essence_that_Zarka_takes()
    {
        var session = Session(["WaterGoddessIntroSeen"]);
        Use(session, Goddess, 0);
        session.Handle(Option(2), 5);
        var plea = session.Handle(Continue, 6);   // the end of her talk
        Assert.Contains(Plea, session.QuestFlags);
        Assert.Equal(2, session.ServerObjects[1].TransitionState);
        // In place, so that on_transition enables its targeting.
        Assert.Contains(InstanceProgressionPoe2.ComponentUpdate(Burn, 2, [2]), plea);
        Assert.DoesNotContain(Removed(Burn), plea);

        var lit = Use(session, Burn, 10);   // used at 14
        Assert.Contains(Removed(Burn), lit);
        Assert.Contains(Burned, session.QuestFlags);
        Assert.DoesNotContain(Dropped, session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[0].State("burned"));
        Assert.Contains(InstanceProgressionPoe2.ComponentUpdate(Goddess, 6, session.ServerObjects[0].StateMachineData()), lit);
        Assert.DoesNotContain(Removed(Goddess), lit);

        // Clicks while she burns do nothing more, and the Essence waits for burn_01's end.
        Assert.DoesNotContain(Removed(Burn), Use(session, Burn, 15));
        session.Tick(14 + BurnSeconds - 0.1);
        Assert.Empty(session.GroundItems);
        session.Tick(14 + BurnSeconds);
        var (id, ground) = Assert.Single(session.GroundItems);
        Assert.Equal(Essence.Hash, ground.Item.TypeHash);
        Assert.Contains(Dropped, session.QuestFlags);
        Use(session, Burn, 30);
        session.Tick(60);
        Assert.Single(session.GroundItems);

        Use(session, id, 60);
        Assert.Empty(session.GroundItems);
        Assert.Single(session.MainInventory);
        Assert.Contains(Held, session.QuestFlags);
        Use(session, Burn, 70);
        session.Tick(100);
        Assert.Empty(session.GroundItems);

        Use(session, Zarka, 100);
        session.Handle(Option(6), 105);
        session.Handle(Continue, 106);
        Assert.Empty(session.MainInventory);
        Assert.Contains(Received, session.QuestFlags);
        Assert.Contains(Used, session.QuestFlags);
        session.Tick(130);
        Assert.Empty(session.GroundItems);

        // And in a later visit, from the saved flags.
        var again = Session(session.QuestFlags);
        again.Tick(30);
        Assert.Empty(again.GroundItems);
    }

    // Left while she burned, or with the Essence on the ground: it falls again, once, when the player is by her.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_later_visit_drops_an_essence_that_was_never_picked_up(bool dropped)
    {
        string[] flags = dropped ? [Plea, Burned, Dropped] : [Plea, Burned];
        var far = Session(flags, playerY: 200 - Poe2LaterQuests.EssenceRadius - 1);
        far.Tick(30);
        Assert.Empty(far.GroundItems);

        var session = Session(flags, playerY: 200 - Poe2LaterQuests.EssenceRadius);
        Assert.Equal(1, session.ServerObjects[0].State("burned"));
        Assert.False(session.ServerObjects[1].Present(session.QuestFlags.ToHashSet()));   // "Ignite the Goddess" does not come back
        session.Tick(0.1);
        var (id, _) = Assert.Single(session.GroundItems);
        Assert.Contains(Dropped, session.QuestFlags);
        Use(session, id, 1);
        Assert.Single(session.MainInventory);
        session.Tick(30);
        Assert.Empty(session.GroundItems);
    }

    [Fact]
    public void A_later_visit_with_the_essence_drops_no_second_one()
    {
        var item = new SavedItem(InstanceInventoriesPoe2.InventoryId(0), 0, 0, Essence.Hash, 1);
        var session = Session([Plea, Burned, Dropped, Held], items: [item]);
        session.Tick(30);
        Assert.Empty(session.GroundItems);
        Assert.Single(session.MainInventory);
        Assert.Contains(Held, session.QuestFlags);
    }

    [Fact]
    public void Without_the_later_acts_nothing_happens()
    {
        var session = Session([Plea], later: false);
        Assert.DoesNotContain(Removed(Burn), Use(session, Burn, 0));
        Assert.Equal([Plea], session.QuestFlags);
        var burned = Session([Plea, Burned], later: false);
        burned.Tick(30);
        Assert.Empty(burned.GroundItems);
        Assert.DoesNotContain(Dropped, burned.QuestFlags);
    }

    [Fact]
    public void Without_the_items_type_the_step_does_not_advance()
    {
        var session = Session([Plea, Burned], essence: false);
        session.Tick(30);
        Assert.DoesNotContain(Dropped, session.QuestFlags);
    }

    // Her altar: nothing within 24 cells of her is walkable. The click stops in front of it and the Essence falls there.
    [Fact]
    public void On_her_altar_the_player_and_the_essence_stay_on_walkable_ground()
    {
        static bool Open(int x, int y) => Math.Max(Math.Abs(x - 200), Math.Abs(y - 200)) > 24;
        var session = Session([Plea], walkable: Open);
        Use(session, Burn, 0);
        var stood = session.Walk.Cell(4);
        Assert.Equal((200, 200 - Poe2LaterQuests.GoddessReach), stood);
        session.Tick(20);
        var (id, ground) = Assert.Single(session.GroundItems);
        Assert.Equal((200, 175), (ground.GridX, ground.GridY));
        Use(session, id, 21);
        Assert.Single(session.MainInventory);
    }
}
