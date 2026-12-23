using System.Buffers.Binary;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Wave 102, Act 1's missing quest pieces: the reward window (S→C 0xa8), SendOpenScreen (S→C 0x98 kinds), the quest
/// objects (obelisks, rune stakes, the Grim Tangle's summon, Leitis, the bench, the quest chests) and the proximity
/// triggers (the memorial gate, the skipped bosses).</summary>
public class Act1QuestObjectsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");
    static byte[] CtrlBuy(uint id) => Convert.FromHexString("00AD00" + id.ToString("X8") + "00");

    const string Ruby = "Metadata/Items/Flasks/FourCharm8", Sapphire = "Metadata/Items/Flasks/FourCharm9",
        Lute = "Metadata/Items/QuestItems/Gallows/Act1/Lute";

    static Poe2Items.ItemType Type(string id, uint hash, string[]? components = null) =>
        new(id, (int)(hash & 0xffff), id[(id.LastIndexOf('/') + 1)..], hash, 1, 1, 1, 1, components ?? ["Base", "Quest"]);

    static readonly Dictionary<string, Poe2Items.ItemType> Types = new()
    {
        [Ruby] = Type(Ruby, 0x4000, ["Base"]),
        [Sapphire] = Type(Sapphire, 0x4001, ["Base"]),
        [Lute] = Type(Lute, 0x3000),
        [Poe2QuestObjects.Runes[0]] = Type(Poe2QuestObjects.Runes[0], 0x5001),
        [Poe2QuestObjects.Runes[1]] = Type(Poe2QuestObjects.Runes[1], 0x5002),
        [Poe2QuestObjects.Runes[2]] = Type(Poe2QuestObjects.Runes[2], 0x5003),
    };

    static readonly string[] Flags =
    [
        "CanopyQuestRewardSeen", "OminousAltarsQuestRewardTaken", "UnaLuteSeenLute", "UnaLuteQuestHaveLute",
        "TreeOfSoulsRunesTakenFromRenly", "TreeOfSoulsMentorReleased", "TreeOfSoulsRuneSpiked", .. Poe2QuestObjects.SpikedFlags,
        .. Poe2QuestObjects.ObeliskFlags, "GraveyardKey1Held", "GraveyardKey2Held", "GraveyardKeysUsed", "BitterGuyGraveyardGateOpened",
        "UnaHoodedOneInjuredGoToGrimTangle", "UnaGrimTangleSummonAllySummoned", "ExecutionerSlain", "ExecutionerFemaleNPCReturnToClearfell",
        Poe2QuestObjects.UnaTreeSummoned, "UnaTreeIntroSeen", "UnaTreeQuestGiveSeen",
    ];

    static readonly Poe2Quests Quests = new(Flags, [new("G1_town", 0x3f70, 1, true)],
        questItems: new Dictionary<string, Poe2Quests.QuestItem> { [Lute] = new("UnaLuteQuestHaveLute", "UnaLuteQuestDeliveredLute") },
        offers: [new("TheOutcast", "OminousAltarsQuestRewardTaken", [(Ruby, 11, 1), (Sapphire, 11, 1)], Row: 5)]);

    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];

    static readonly Poe2ServerObjects.ObjectType FinnType = new("Metadata/NPC/Four_Act1/Finn", NpcComponents,
        Talk: [new(17, "QuestReward", Excludes: ["OminousAltarsQuestRewardTaken"], Start: ["CanopyQuestRewardSeen"], Offer: "TheOutcast")],
        NpcRow: 284);

    static readonly Poe2ServerObjects.ObjectType HoodedType = new("Metadata/NPC/Four_Act1/HoodedMentor", NpcComponents,
        Talk: [new(10, "RespecPassivePoints", Script: "triggerer.SendOpenScreen( CharacterPassiveTreeScreen, 1 );\r\ntriggerer.FinishNPCChat();")],
        NpcRow: 279);

    static System.Text.Json.JsonElement[] State(string name, int value) =>
        [System.Text.Json.JsonSerializer.SerializeToElement(name), System.Text.Json.JsonSerializer.SerializeToElement(value)];

    // quest-objects.json's rows (scripts/re/poe2/quest_objects.py, build 26744644).
    static readonly Poe2ServerObjects.ObjectType ObeliskType = new(Poe2QuestObjects.Obelisk,
        ["Positioned", "BaseEvents", "Animated", "InteractionAction", "StateMachine", "Transitionable", "MinimapIcon", "ControlZone"],
        "Metadata/Terrain/Doodads/Woods/RedVale/ArmorspikeCollapse1.ao",
        [State("quest_drop", 0), State("activate", 0), State("unclickable", 0), State("helper_state", 0)]);

    static Poe2ServerObjects.ObjectType StakeType(int k) => new(Poe2QuestObjects.Stakes[k],
        ["Positioned", "BaseEvents", "Transitionable", "InteractionAction", "Animated", "MinimapIcon", "StateMachine", "Functions"],
        $"Metadata/Terrain/Woods/GrimTangle/areatransitions/Root{k + 1}_rune_glow.ao",
        [State("stabbed", 0), State("ready", 0), State("readyresume", 0)]);

    static readonly Poe2ServerObjects.ObjectType LeitisType = new(Poe2QuestObjects.Leitis,
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "StateMachine", "Functions", "Transitionable"],
        "Metadata/NPC/NezMordanne/OghamFemale.ao",
        [State("headless", 0), State("released", 0), State("helper_state", 0), State("awakened", 0)], NpcRow: 318);

    static readonly Poe2ServerObjects.ObjectType SummonType = new(Poe2QuestObjects.SummonAllyGrimTangle,
        ["Positioned", "InteractionAction", "Animated", "StateMachine", "MinimapIcon", "BaseEvents", "ControlZone"], null,
        [State("activated", 0), State("visible", 1), State("initial_hide", 1)]);

    static readonly Poe2Chests.ChestType LuteboxType = new(Poe2QuestObjects.Lutebox,
        ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction", "MinimapIcon", "StateMachine"],
        "Metadata/Chests/Chests/TutorialChest.ao", "Una's Lute Box", 40, 4, SharedStates: [State("open", 0)]);

    // Ids: the first server object is 0x1001, the chests after them.
    static InstanceSessionPoe2 Session(IEnumerable<string> flags, Poe2ServerObjects.ObjectType[] types, IReadOnlyList<ChestObjectPoe2>? chests = null,
        bool window = false, bool screens = false, IReadOnlyList<Poe2QuestObjects.Trigger>? triggers = null) =>
        new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            levelStarts: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], itemTypes: Types,
            serverObjects: [.. types.Select((t, i) => Poe2ServerObjects.Of(t, 210 + CellOf(types, i), 200))],
            questFlags: flags, quests: Quests, area: Poe2Areas.ById("G1_town"), chests: chests)
        { RewardWindow = window, OpenScreens = screens, QuestTriggers = triggers ?? [] };

    // Each type at its own cell, a summoned ally at its summon point's (Poe2QuestObjects.SummonedAllies).
    static int CellOf(Poe2ServerObjects.ObjectType[] types, int i)
    {
        int point = Array.FindIndex(types, p => Poe2QuestObjects.Summons.GetValueOrDefault(p.Id)?.Npc == types[i].Id);
        return point >= 0 ? point : i;
    }

    static byte[] StatesSent(InstanceSessionPoe2 session, int i) => InstanceProgressionPoe2.ComponentUpdate((uint)(0x1001 + i),
        (byte)session.ServerObjects[i].ComponentIndex("StateMachine"), session.ServerObjects[i].StateMachineData());

    static List<byte[]> Use(InstanceSessionPoe2 session, uint id, double at = 0)
    {
        session.Handle(Click(id), at);
        session.Handle(InstanceCombatPoe2Tests.Release, at);
        return [.. session.Tick(at + 3)];
    }

    [Fact]
    public void Reward_window_message_is_0xa8_with_route_inventory_and_offer_row()
    {
        Assert.Equal(Convert.FromHexString("00A800" + "00000600" + "0005"), InstanceNpcsPoe2.QuestRewardWindow(0x600, 5));
        Assert.Equal(Convert.FromHexString("00A800" + "00000600" + "8005"), InstanceNpcsPoe2.QuestRewardWindow(0x600, 5, flag: true));
    }

    [Fact]
    public void An_offer_of_several_items_opens_the_reward_window_and_the_pick_gives_that_item()
    {
        var session = Session([], [FinnType], window: true);
        session.Handle(AreaGenerated, 0);
        Use(session, 0x1001);
        var opened = session.Handle(Option(17), 4);

        Assert.Contains(InstanceNpcsPoe2.QuestRewardWindow(InstanceNpcsPoe2.RewardInventoryId, 5), opened);
        Assert.Equal(2, session.RewardChoices.Count);
        Assert.DoesNotContain("OminousAltarsQuestRewardTaken", session.QuestFlags);
        Assert.Empty(session.MainInventory);

        uint sapphire = session.RewardChoices.Max();
        var claimed = session.Handle(CtrlBuy(sapphire), 5);

        Assert.Contains("OminousAltarsQuestRewardTaken", session.QuestFlags);
        Assert.Equal(Types[Sapphire].Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Empty(session.RewardChoices);
        Assert.Contains(InstanceNpcsPoe2.Talk(0), claimed);
    }

    [Fact]
    public void Without_the_window_the_first_item_is_given_as_before()
    {
        var session = Session([], [FinnType]);
        session.Handle(AreaGenerated, 0);
        Use(session, 0x1001);
        var sent = session.Handle(Option(17), 4);

        Assert.DoesNotContain(sent, m => m[0] == 0 && m[1] == InstanceNpcsPoe2.QuestRewardWindowId);
        Assert.Equal(Types[Ruby].Hash, Assert.Single(session.MainInventory).Item.TypeHash);
    }

    [Fact]
    public void Screen_table_gives_the_respec_tree_and_the_currency_exchange()
    {
        Assert.Equal(((byte)0x41, 1u), Poe2Screens.Parse("triggerer.SendOpenScreen( CharacterPassiveTreeScreen, 1 );"));
        Assert.Equal(((byte)0x44, 0u), Poe2Screens.Parse("triggerer.SendOpenScreen( CurrencyExchangeWindow ); triggerer.FinishNPCChat();"));
        Assert.Equal((byte)0, Poe2Screens.Kinds["WaypointScreen"]);
        Assert.Equal((byte)1, Poe2Screens.Kinds["StashScreen"]);
        Assert.Equal((byte)2, Poe2Screens.Kinds["GuildStashScreen"]);
        Assert.Null(Poe2Screens.Parse("triggerer.FinishNPCChat();"));
    }

    [Fact]
    public void Respec_option_opens_the_passive_tree_in_refund_mode_only_with_the_switch()
    {
        var on = Session([], [HoodedType], screens: true);
        on.Handle(AreaGenerated, 0);
        Use(on, 0x1001);
        Assert.Contains(InstanceWaypointsPoe2.OpenUi(0x41, 1), on.Handle(Option(10), 4));

        var off = Session([], [HoodedType]);
        off.Handle(AreaGenerated, 0);
        Use(off, 0x1001);
        Assert.DoesNotContain(InstanceWaypointsPoe2.OpenUi(0x41, 1), off.Handle(Option(10), 4));
    }

    [Fact]
    public void Quest_object_types_serialise_with_their_ot_components()
    {
        foreach (var t in new[] { ObeliskType, StakeType(0), LeitisType, SummonType })
            Assert.True(ServerObjectPoe2.CanSerialize(t.Id, t.Components), t.Id);
        Assert.True(ChestObjectPoe2.CanSerialize(LuteboxType.Components));
        Assert.NotEmpty(Poe2ServerObjects.Of(ObeliskType, 1, 1).Blob());
    }

    [Fact]
    public void Clicking_the_obelisks_opens_them_in_turn_and_drops_the_runes()
    {
        var session = Session([], [ObeliskType, ObeliskType]);
        session.Handle(AreaGenerated, 0);
        var first = Use(session, 0x1001);

        Assert.Contains("TreeOfSoulsRedValeObeliskSeen", session.QuestFlags);
        Assert.Equal(2, session.ServerObjects[0].TransitionState);
        Assert.Equal(1, session.ServerObjects[0].State("quest_drop"));
        Assert.Single(session.GroundItems);
        Assert.Contains(InstanceProtocolPoe2.RemoveObject(0x1001), first);

        Use(session, 0x1001, 5);                     // used already: nothing more
        Assert.Single(session.GroundItems);
        Use(session, 0x1002, 10);
        Assert.Contains("TreeOfSoulsRedValeObeliskSeenTwo", session.QuestFlags);
        Assert.Equal(2, session.ServerObjects[1].State("quest_drop"));
        Assert.Equal(2, session.GroundItems.Count);
    }

    [Fact]
    public void Obelisks_already_activated_are_created_open()
    {
        var session = Session(["TreeOfSoulsRedValeObeliskSeen"], [ObeliskType, ObeliskType]);
        Assert.Equal(2, session.ServerObjects[0].TransitionState);
        Assert.Equal(1, session.ServerObjects[1].TransitionState);
    }

    [Fact]
    public void The_three_rune_stakes_release_the_hooded_one()
    {
        var none = Session([], [StakeType(0)]);
        none.Handle(AreaGenerated, 0);
        Use(none, 0x1001);
        Assert.DoesNotContain(Poe2QuestObjects.SpikedFlags[0], none.QuestFlags);

        var session = Session(["TreeOfSoulsRunesTakenFromRenly"], [StakeType(0), StakeType(1), StakeType(2)]);
        Assert.All(session.ServerObjects, o => Assert.Equal(1, o.State("ready")));
        session.Handle(AreaGenerated, 0);
        Use(session, 0x1001);
        Use(session, 0x1002, 5);
        Assert.Contains(Poe2QuestObjects.SpikedFlags[1], session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[0].State("stabbed"));
        Assert.DoesNotContain("TreeOfSoulsMentorReleased", session.QuestFlags);
        Use(session, 0x1003, 10);
        Assert.Contains("TreeOfSoulsMentorReleased", session.QuestFlags);
    }

    [Fact]
    public void The_grim_tangle_summon_point_brings_una()
    {
        var session = Session(["UnaHoodedOneInjuredGoToGrimTangle"], [SummonType, UnaGrimTangleType]);
        Assert.Equal(0, session.ServerObjects[1].State("spawned"));
        var entered = session.Handle(AreaGenerated, 0);
        // Not there before the click (before, she stood at the point from the area's start in spawned 0).
        Assert.DoesNotContain(InstanceProtocolPoe2.CreateObject(0x1002, InstanceEntities.ObjectTypeHash(Poe2QuestObjects.UnaGrimTangle),
            session.ServerObjects[1].Blob()), entered);
        var summoned = Use(session, 0x1001);

        Assert.Contains("UnaGrimTangleSummonAllySummoned", session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[0].State("activated"));
        Assert.Contains(StatesSent(session, 0), summoned);                       // the portal, in place
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(0x1001), summoned);
        Assert.Equal(0, session.ServerObjects[1].State("spawned"));             // portal_exit_01
        Assert.Contains(InstanceProtocolPoe2.CreateObject(0x1002, InstanceEntities.ObjectTypeHash(Poe2QuestObjects.UnaGrimTangle),
            session.ServerObjects[1].Blob()), summoned);
        var shown = session.Tick(3 + Poe2QuestObjects.UnaPortalExitMs / 1000.0).ToList();   // the clip's end
        Assert.Equal(1, session.ServerObjects[1].State("spawned"));
        Assert.Contains(StatesSent(session, 1), shown);
    }

    // Monsters/NPC/UnaGrimTangleSummon.ot's states and her option 0 (NPCTalk "Fey Spirits": the song), whose script
    // sends her StateMachine in place (DirtyStateMachine()).
    static readonly Poe2ServerObjects.ObjectType UnaGrimTangleType = new(Poe2QuestObjects.UnaGrimTangle, NpcComponents, null,
        [State("spawned", 0), State("sing", 0)],
        [[.. State("sing", 1), System.Text.Json.JsonSerializer.SerializeToElement("UnaGrimTangleOpenRoots")]],
        Talk:
        [
            new(0, "Quests", Requires: ["UnaHoodedOneInjuredGoToGrimTangle"], Excludes: ["UnaGrimTangleOpenRoots"],
                Start: ["UnaGrimTangleOpenRoots"], Finish: "UnaGrimTangleOpenRoots",
                Script: "Delay( 2.0, {ForEachOfType( \"Metadata/QuestObjects/Four_Act1/GrimTangleRoots\", (){ DirtyStateMachine(); } );});\r\nDirtyStateMachine();\r\ntriggerer.FinishNPCChat();\r\ntriggerer.Delay( 8.0, {SetQuestFlag(GrimTangleRootsUnblocked);});",
                Voiced: true),
        ],
        NpcRow: 288);

    [Fact]
    public void The_grim_tangle_una_sings_in_place_when_her_option_says_dirty_state_machine()
    {
        var session = Session(["UnaHoodedOneInjuredGoToGrimTangle", "UnaGrimTangleSummonAllySummoned"], [SummonType, UnaGrimTangleType]);
        Assert.Equal(1, session.ServerObjects[1].State("spawned"));             // summoned on an earlier entry
        Assert.Contains("UnaGrimTangleOpenRoots", session.ServerObjects[1].DirtyFlags);
        session.Handle(AreaGenerated, 0);
        Use(session, 0x1002);
        session.Handle(Option(0), 4);
        var sung = session.Handle(Convert.FromHexString("00A400"), 10);          // Continue: FinishNPCChat, the flags
        Assert.Contains("UnaGrimTangleOpenRoots", session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[1].State("sing"));
        Assert.Contains(StatesSent(session, 1), sung);                          // on_state_sing_1: sing_01, the song
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(0x1002), sung);
    }

    [Fact]
    public void Dirty_calls_on_the_npc_itself_send_in_place()
    {
        Assert.True(Poe2QuestTriggers.DirtyScript("DirtyTransition();"));
        Assert.True(Poe2QuestTriggers.DirtyScript("triggerer.FinishNPCChat(); triggerer.SetQuestFlag( X ); DirtyTransition();"));
        Assert.True(Poe2QuestTriggers.DirtyScript("DirtyStateMachine();\r\ntriggerer.FinishNPCChat();"));
        Assert.False(Poe2QuestTriggers.DirtyScript("globals.craftingbench.DirtyTransition(); triggerer.FinishNPCChat();"));
        Assert.False(Poe2QuestTriggers.DirtyScript("Delay( 2.0, {ForEachOfType( \"Metadata/QuestObjects/Four_Act1/GrimTangleRoots\", (){ DirtyStateMachine(); } );});"));
        Assert.False(Poe2QuestTriggers.DirtyScript("triggerer.FinishNPCChat();"));
        Assert.False(Poe2QuestTriggers.DirtyScript(null));
    }

    [Fact]
    public void Use_ring_convulses_una_and_the_hooded_one_in_place()
    {
        static System.Text.Json.JsonElement[] Rule(string state, int value, string flag) =>
            [.. State(state, value), System.Text.Json.JsonSerializer.SerializeToElement(flag)];
        var una = new Poe2ServerObjects.ObjectType("Metadata/NPC/Four_Act1/UnaHoodedOneInjured", NpcComponents, null,
            [State("visible", 0), State("hide", 0), State("convulse", 0)], [Rule("convulse", 1, "UnaRingAnimationPlayed")],
            Talk: [new(2, "Quests", Requires: ["RingOfTheCountUsed"], Excludes: ["UnaRingAnimationPlayed"], Start: ["UnaRingAnimationPlayed"],
                Finish: "UnaRingAnimationPlayed", Script: "DirtyStateMachine();\r\ntriggerer.FinishNPCChat();")], NpcRow: 289);
        var hooded = new Poe2ServerObjects.ObjectType("Metadata/NPC/Four_Act1/HoodedMentorInjured", NpcComponents, null,
            [State("visible", 0), State("hide", 0), State("convulse", 0)], [Rule("convulse", 1, "UnaRingAnimationPlayed")], NpcRow: 281);
        var session = Session(["RingOfTheCountUsed"], [una, hooded]);
        session.Handle(AreaGenerated, 0);
        Use(session, 0x1001);
        var sent = session.Handle(Option(2), 4);
        Assert.Equal((1, 1), (session.ServerObjects[0].State("convulse"), session.ServerObjects[1].State("convulse")));
        Assert.Contains(StatesSent(session, 0), sent);   // on_state_convulse_1: her convulse_01 and his
        Assert.Contains(StatesSent(session, 1), sent);
        Assert.DoesNotContain(sent, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1001)) || m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1002)));
    }

    [Fact]
    public void Leitis_leaves_through_her_portal_in_place()
    {
        var leitis = LeitisType with
        {
            Talk = [new(1, "Quests", Requires: ["ExecutionerFemaleNPCIntroduction"], Start: ["ExecutionerFemaleNPCReturnToClearfell"],
                Finish: "ExecutionerFemaleNPCReturnToClearfell",
                Script: "triggerer.FinishNPCChat(); triggerer.SetQuestFlag( ExecutionerFemaleNPCReturnToClearfell ); DirtyTransition();", Voiced: true)],
        };
        var session = Session(["ExecutionerSlain", "ExecutionerFemaleNPCIntroduction"], [leitis]);
        session.Handle(AreaGenerated, 0);
        Use(session, 0x1001);
        session.Handle(Option(1), 4);
        var left = session.Handle(Convert.FromHexString("00A400"), 10);
        Assert.Equal(2, session.ServerObjects[0].TransitionState);
        // on_transition: portal_enter_02, then hidden (create_transitioned would only hide her).
        Assert.Contains(InstanceProgressionPoe2.ComponentUpdate(0x1001, (byte)session.ServerObjects[0].ComponentIndex("Transitionable"), [2]), left);
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(0x1001), left);
    }

    [Fact]
    public void Una_waits_at_the_grim_tangle_summon_point()
    {
        Poe2Areas.PlacedObject[] objects = [new(Poe2QuestObjects.SummonAllyGrimTangle, null, null, 418, 292, 0.5f)];
        Assert.Equal((Poe2QuestObjects.UnaGrimTangle, 418, 292, 0.5f),
            Poe2QuestObjects.SummonedAllies(objects).Select(o => (o.Type, o.X, o.Y, o.Rotation)).Single());
        // Her serialisation_start_flag keeps her from a character without it.
        var una = Poe2ServerObjects.Of(UnaGrimTangleType with { BaseEvents = new("UnaHoodedOneInjuredGoToGrimTangle") }, 418, 292);
        Assert.True(una.AwaitsSummon);
        Assert.False((una with { AwaitsSummon = false }).Present(new HashSet<string>()));
        Assert.True((una with { AwaitsSummon = false }).Present(new HashSet<string> { "UnaHoodedOneInjuredGoToGrimTangle" }));
    }

    // quest-objects.json's Tree of Souls rows (quest_objects.py, build 26744644): the 1_4 summon point and the Una it
    // summons (NPCs row 286 under its Id, Monsters/NPC/UnaTreeSummon.ot's components, one shared timer), with her
    // NPCTalk rows 151 ("The Hooded One", Gossip) and 152 ("Gather the Runes", Quests, FinishNPCChat).
    static readonly Poe2ServerObjects.ObjectType TreeSummonType = new(Poe2QuestObjects.SummonAllyTree,
        ["Positioned", "InteractionAction", "Animated", "StateMachine", "MinimapIcon", "BaseEvents"], null,
        [State("activated", 0), State("visible", 1)],
        [[.. State("visible", 0), System.Text.Json.JsonSerializer.SerializeToElement("TreeOfSoulsMentorReleased")]]);

    static readonly Poe2ServerObjects.ObjectType UnaTreeType = new(Poe2QuestObjects.UnaTree,
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine", "Pathfinding", "Stats"],
        "Metadata/NPC/Four_Act1/UnaTreeSummon.ao",
        [State("spawned", 0), State("walk", 0), State("visible", 1), State("usethespikes", 0), State("spikesused", 0)],
        Talk:
        [
            new(0, "Gossip", Excludes: ["TreeOfSoulsMentorReleased"], Start: ["UnaTreeIntroSeen"], Finish: "UnaTreeIntroSeen"),
            new(1, "Quests", Excludes: ["TreeOfSoulsRedValeAllRunesPickedUp", "TreeOfSoulsRedValeRunesForged"],
                Start: ["UnaTreeQuestGiveSeen"], Finish: "UnaTreeQuestGiveSeen", Script: "triggerer.FinishNPCChat();"),
        ],
        NpcRow: 286, TalkFrom: Poe2QuestObjects.UnaTree, Ot: "Metadata/Monsters/NPC/UnaTreeSummon", SharedTimers: 1);

    [Fact]
    public void The_tree_of_souls_summon_point_brings_una_with_the_tree_talk()
    {
        var session = Session([], [TreeSummonType, UnaTreeType]);
        var entered = session.Handle(AreaGenerated, 0);
        uint una = 0x1002;
        Assert.DoesNotContain(InstanceProtocolPoe2.CreateObject(una, InstanceEntities.ObjectTypeHash(Poe2QuestObjects.UnaTree),
            session.ServerObjects[1].Blob()), entered);
        Assert.Contains(InstanceProtocolPoe2.CreateObject(0x1001, InstanceEntities.ObjectTypeHash(Poe2QuestObjects.SummonAllyTree),
            session.ServerObjects[0].Blob()), entered);
        Assert.Empty(Use(session, una));         // not there yet: no talk

        var summoned = Use(session, 0x1001, 5);
        Assert.Contains(Poe2QuestObjects.UnaTreeSummoned, session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[0].State("activated"));
        Assert.Contains(StatesSent(session, 0), summoned);                       // on_state_activated_1: the portal
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(0x1001), summoned);
        Assert.Equal(0, session.ServerObjects[1].State("spawned"));             // portal_exit_01
        Assert.Contains(InstanceProtocolPoe2.CreateObject(una, InstanceEntities.ObjectTypeHash(Poe2QuestObjects.UnaTree),
            session.ServerObjects[1].Blob()), summoned);
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(una), summoned);
        var shown = session.Tick(8 + Poe2QuestObjects.UnaPortalExitMs / 1000.0).ToList();
        Assert.Equal(1, session.ServerObjects[1].State("spawned"));
        Assert.Contains(StatesSent(session, 1), shown);

        Assert.Contains(InstanceNpcsPoe2.Talk(una), Use(session, una, 10));
        Assert.Contains(InstanceNpcsPoe2.Talk(una, 0), session.Handle(Option(0), 14));   // "The Hooded One"
        session.Handle(Convert.FromHexString("00A400"), 15);
        Assert.Contains("UnaTreeIntroSeen", session.QuestFlags);
        session.Handle(Option(1), 16);                                                     // "Gather the Runes"
        Assert.Contains("UnaTreeQuestGiveSeen", session.QuestFlags);
    }

    [Fact]
    public void The_tree_una_is_there_on_entry_once_summoned_and_writes_her_shared_timer()
    {
        var session = Session([Poe2QuestObjects.UnaTreeSummoned], [TreeSummonType, UnaTreeType]);
        var una = session.ServerObjects[1];
        Assert.Contains(InstanceProtocolPoe2.CreateObject(0x1002, InstanceEntities.ObjectTypeHash(Poe2QuestObjects.UnaTree), una.Blob()),
            session.Handle(AreaGenerated, 0));
        Assert.Equal(1, una.State("spawned"));
        Assert.Equal(1, session.ServerObjects[0].State("activated"));
        // StateMachine: 5 states, 1 timer, 5 × (compact value, 0x02), then the timer's u32 0 and u8 0; then Pathfinding
        // (none), Stats (7 bytes) and the tasks byte.
        Assert.Equal(Convert.FromHexString("0501" + "0102" + "0002" + "0102" + "0002" + "0002" + "00000000" + "00"),
            una.StateMachineData());
    }

    [Fact]
    public void The_tree_una_stands_at_the_summon_point()
    {
        Poe2Areas.PlacedObject[] objects = [new(Poe2QuestObjects.SummonAllyTree, null, null, 1255, 539, 2.14f)];
        var una = Poe2QuestObjects.SummonedAllies(objects).Single();
        Assert.Equal((Poe2QuestObjects.UnaTree, 1255, 539, 2.14f), (una.Type, una.X, una.Y, una.Rotation));
        Assert.Empty(Poe2QuestObjects.SummonedAllies([]));
    }

    [Fact]
    public void The_tree_una_says_her_lines_and_walks_to_the_kneeling_una_in_place()
    {
        var una = UnaTreeType with
        {
            QuestFlagStates =
            [
                [.. State("visible", 0), System.Text.Json.JsonSerializer.SerializeToElement("TreeOfSoulsReturnToUnaInClearfell")],
                [.. State("spikesused", 1), System.Text.Json.JsonSerializer.SerializeToElement("TreeOfSoulsRuneSpiked")],
                [.. State("walk", 1), System.Text.Json.JsonSerializer.SerializeToElement("TreeOfSoulsMentorReleased")],
            ],
        };
        var session = Session([Poe2QuestObjects.UnaTreeSummoned, "TreeOfSoulsRunesTakenFromRenly"],
            [TreeSummonType, una, StakeType(0), StakeType(1), StakeType(2)]);
        session.Handle(AreaGenerated, 0);
        var first = Use(session, 0x1003);
        // on_state_spikesused_1: "Good. Now the others!" (UnaTreeKeepGoing); created again she would not say it.
        Assert.Equal(1, session.ServerObjects[1].State("spikesused"));
        Assert.Contains(StatesSent(session, 1), first);
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(0x1002), first);
        Use(session, 0x1004, 5);
        var released = Use(session, 0x1005, 10);
        // on_state_walk_1: UnaNewWildMentorReleased and her walk to the kneeling Una.
        Assert.Equal(1, session.ServerObjects[1].State("walk"));
        Assert.Contains(StatesSent(session, 1), released);
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(0x1002), released);
    }

    [Fact]
    public void Leitis_is_released_after_the_executioner_and_leaves_with_her_return_flag()
    {
        var o = Poe2ServerObjects.Of(LeitisType, 0, 0);
        Assert.Equal(0, o.ForFlags(new HashSet<string>()).State("released"));
        Assert.Equal(3, o.ForFlags(new HashSet<string> { "ExecutionerSlain" }).State("released"));
        Assert.Equal(1, o.ForFlags(new HashSet<string> { "ExecutionerSlain" }).TransitionState);
        Assert.Equal(2, o.ForFlags(new HashSet<string> { "ExecutionerFemaleNPCReturnToClearfell" }).TransitionState);
    }

    [Fact]
    public void The_lute_box_gives_the_lute_once_and_is_created_open_afterwards()
    {
        var box = Poe2QuestObjects.ChestOf(LuteboxType, 210, 200, 0, new HashSet<string>(), new Random(1));
        Assert.False(box.Opened);
        Assert.True(Poe2QuestObjects.ChestOf(LuteboxType, 210, 200, 0, new HashSet<string> { "UnaLuteQuestHaveLute" }, new Random(1)).Opened);

        var session = Session([], [], [box]);
        session.Handle(AreaGenerated, 0);
        Use(session, session.ChestId(0));

        Assert.Contains("UnaLuteSeenLute", session.QuestFlags);
        Assert.Equal(Types[Lute].Hash, Assert.Single(session.GroundItems.Values).Item.TypeHash);
    }

    [Fact]
    public void The_lute_box_opens_with_its_animation_and_its_open_state_follows_the_delivered_lute()
    {
        // Lutebox.ot: per_player_quest_flag_state_open_1 = UnaLuteQuestDeliveredLute; on_or_create_state_open_1 jumps to
        // the end of the open clip. The opening is the Chest's 0x1e4 alone: open stays 0, no StateMachine update.
        var box = Poe2QuestObjects.ChestOf(LuteboxType, 210, 200, 0, new HashSet<string>(), new Random(1));
        Assert.Equal([("open", 1, "UnaLuteQuestDeliveredLute")], box.StateRules);   // chests.json without "questFlagStates"
        var sent = InstanceSessionPoe2.ChestOpenedMessages(0x1001, box, box.Open(), 0x1000).ToList();
        Assert.Equal([ChestObjectPoe2.OpenedMessage(0x1001, 0x1000)], sent);
        Assert.Equal(0, box.Open().States.Single().Value);

        // Held, not delivered: opened (bit 0), open 0. Delivered: open 1 (shown open, untargetable).
        var held = Poe2QuestObjects.ChestOf(LuteboxType, 210, 200, 0, new HashSet<string> { "UnaLuteQuestHaveLute" }, new Random(1));
        Assert.Equal((true, 0), (held.Opened, held.States.Single().Value));
        var delivered = Poe2QuestObjects.ChestOf(LuteboxType, 210, 200, 0, new HashSet<string> { "UnaLuteQuestDeliveredLute" }, new Random(1));
        Assert.Equal((true, 1), (delivered.Opened, delivered.States.Single().Value));

        // A chests.json with the rules (chests.py since 2026-12-03) gives the same; the camp chest's checkpoint state still
        // opens with it.
        var written = LuteboxType with { QuestFlagStates = [[.. State("open", 1), System.Text.Json.JsonSerializer.SerializeToElement("UnaLuteQuestDeliveredLute")]] };
        Assert.Equal([("open", 1, "UnaLuteQuestDeliveredLute")], written.Rules);
        var campsite = Poe2Chests.Of(new Poe2Chests.ChestType("Metadata/Terrain/Gallows/Act1/1_2/Objects/CampsiteChest",
            ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction", "StateMachine"],
            SharedStates: [State("open", 0)]), 0, 0);
        Assert.Equal(1, campsite.Open().States.Single().Value);
    }

    [Fact]
    public void Near_the_memorial_gate_with_both_keys_the_keys_are_used()
    {
        Poe2Areas.PlacedObject[] objects = [new(Poe2QuestObjects.GateBlocker, null, null, 205, 205, 0)];
        var triggers = Poe2QuestObjects.GateTriggers(objects).ToList();

        var without = Session(["GraveyardKey1Held"], [], triggers: triggers);
        without.Handle(AreaGenerated, 0);
        without.Tick(1);
        Assert.DoesNotContain("GraveyardKeysUsed", without.QuestFlags);

        var session = Session(["GraveyardKey1Held", "GraveyardKey2Held"], [], triggers: triggers);
        session.Handle(AreaGenerated, 0);
        session.Tick(1);
        Assert.Contains("GraveyardKeysUsed", session.QuestFlags);
        Assert.Contains("BitterGuyGraveyardGateOpened", session.QuestFlags);
    }

    [Fact]
    public void A_skipped_boss_spot_sets_its_seen_and_kill_flags_and_drops_its_item()
    {
        var skip = Poe2QuestObjects.BossSkip(205, 200, ["ExecutionerSlain"], Lute)!;
        Assert.Equal(["ExecutionerSeen", "ExecutionerSlain"], skip.Sets);
        Assert.Null(Poe2QuestObjects.BossSkip(0, 0, [], null));

        var session = Session([], [], triggers: [skip]);
        session.Handle(AreaGenerated, 0);
        session.Tick(1);
        Assert.Contains("ExecutionerSlain", session.QuestFlags);
        Assert.Single(session.GroundItems);
        session.Tick(2);
        Assert.Single(session.GroundItems);
    }

    // ---- The Red Vale artifacts, from the obelisks to the stakes ----------------------------------------------------

    const string Spikes = "Metadata/Items/QuestItems/Gallows/Act1/Spikes";
    const string Forged = "TreeOfSoulsRedValeRunesForged", SpikesHeld = "TreeOfSoulsRunesTakenFromRenly", Released = "TreeOfSoulsMentorReleased";
    static readonly string[] ArtifactHeld = ["TreeOfSoulsRedValeRunesPickedUp1", "TreeOfSoulsRedValeRunesPickedUp2", "TreeOfSoulsRedValeRunesPickedUp3"];

    // Their sizes in item-types.json, and their QuestItems rows: no Script, unlike the items a player uses.
    static readonly Dictionary<string, Poe2Items.ItemType> CarriedTypes = new()
    {
        [Poe2QuestObjects.Runes[0]] = Types[Poe2QuestObjects.Runes[0]] with { Width = 2 },
        [Poe2QuestObjects.Runes[1]] = Types[Poe2QuestObjects.Runes[1]] with { Height = 2 },
        [Poe2QuestObjects.Runes[2]] = Types[Poe2QuestObjects.Runes[2]] with { Width = 2, Height = 2 },
        [Spikes] = Type(Spikes, 0x5004) with { Width = 2, Height = 2 },
    };

    static readonly Poe2Quests CarryQuests = new([.. Flags, .. ArtifactHeld, Forged, "RenlyTreeOfSoulsRunesForgedSeen"], [new("G1_town", 0x3f70, 1, true)],
        questItems: new Dictionary<string, Poe2Quests.QuestItem>
        {
            [Poe2QuestObjects.Runes[0]] = new(ArtifactHeld[0], Forged),
            [Poe2QuestObjects.Runes[1]] = new(ArtifactHeld[1], Forged),
            [Poe2QuestObjects.Runes[2]] = new(ArtifactHeld[2], Forged),
            [Spikes] = new(SpikesHeld, Released),
        },
        offers: [new("TreeOfSouls", null, [(Spikes, 1, 1)], Direct: true)]);

    // Renly's two options of this quest (server-objects.json): the hand-in, then the spikes.
    static readonly Poe2ServerObjects.ObjectType RenlyType = new("Metadata/NPC/Four_Act1/Renly", NpcComponents,
        Talk:
        [
            new(19, "Quests", Requires: ArtifactHeld, Excludes: [Forged], Start: [Forged], Finish: Forged, Voiced: true),
            new(20, "QuestReward", Requires: [Forged], Excludes: [SpikesHeld, Released], Start: ["RenlyTreeOfSoulsRunesForgedSeen"], Offer: "TreeOfSouls"),
        ],
        NpcRow: 273);

    /// <summary>One character. Entering an area makes a new session from nothing but the flags and items the last one
    /// gave to save, written as JSON and read back.</summary>
    sealed class Walker
    {
        string _flags = "[]", _items = "[]";
        double _now;

        public InstanceSessionPoe2 Session { get; private set; } = null!;

        public void Enter(string area, params Poe2ServerObjects.ObjectType[] types)
        {
            Session = new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
                levelStarts: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], itemTypes: CarriedTypes,
                serverObjects: [.. types.Select((t, i) => Poe2ServerObjects.Of(t, 210 + i, 200))],
                questFlags: System.Text.Json.JsonSerializer.Deserialize<string[]>(_flags),
                onQuestFlags: flags => _flags = System.Text.Json.JsonSerializer.Serialize(flags),
                items: System.Text.Json.JsonSerializer.Deserialize<Accounts.SavedItem[]>(_items),
                onItems: items => _items = System.Text.Json.JsonSerializer.Serialize(items),
                quests: CarryQuests, area: Poe2Areas.ById(area));
            Session.Handle(AreaGenerated, _now = 0);
        }

        public void EnterRedVale() => Enter("G1_5", ObeliskType, ObeliskType, ObeliskType);
        public void EnterCamp() => Enter("G1_town", RenlyType);
        public void EnterGrelwood() => Enter("G1_4", StakeType(0), StakeType(1), StakeType(2));

        public List<byte[]> ClickOn(uint id) => Use(Session, id, _now += 10);
        public List<byte[]> ClickObject(int i) => ClickOn((uint)(0x1001 + i));
        public void TakeDrop() => ClickOn(Assert.Single(Session.GroundItems).Key);

        // An option of Renly's, with the Continue after its talk and the Goodbye.
        public List<byte[]> Ask(int option)
        {
            ClickObject(0);
            Assert.Equal(0x1001u, Session.TalkingTo);
            var sent = Session.Handle(Option(option), _now += 4).ToList();
            while (Session.TalkingTo != 0) sent.AddRange(Session.Handle(Convert.FromHexString("00A400"), ++_now));
            return sent;
        }

        // The right-click in the main inventory (C→S 0x70).
        public IReadOnlyList<byte[]> RightClick(uint item) =>
            Session.Handle(Convert.FromHexString($"007000{InstanceInventoriesPoe2.InventoryId(0):X8}{item:X8}"), ++_now);

        public string[] Backpack => [.. Session.MainInventory.Select(e => CarriedTypes.Values.Single(t => t.Hash == e.Item.TypeHash).Id).Order()];
        public int[] Stabbed => [.. Session.ServerObjects.Select(o => o.State("stabbed") ?? -1)];
        public bool Has(string flag) => Session.QuestFlags.Contains(flag);
    }

    static int InventoryChanges(IEnumerable<byte[]> sent) => sent.Count(m => m[0] == 0 && m[1] == 0xde);

    // The item ids the inventory changes (S→C 0xde) take away.
    static uint[] Removed(IEnumerable<byte[]> sent) => [.. sent.Where(m => m[0] == 0 && m[1] == 0xde).SelectMany(m =>
        Enumerable.Range(0, (int)BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(12))).Select(i => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(16 + 4 * i))))];

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(2, 0, 1)]
    [InlineData(1, 2, 0)]
    public void One_character_takes_the_three_artifacts_to_renly_and_the_spikes_to_the_tree(int first, int second, int third)
    {
        var walker = new Walker();
        walker.EnterRedVale();
        for (int i = 0; i < 2; i++)
        {
            walker.ClickObject(i);
            walker.TakeDrop();
            Assert.Equal(Poe2QuestObjects.Runes[..(i + 1)], walker.Backpack);
            Assert.True(walker.Has(ArtifactHeld[i]));
        }

        // Restored after the second artifact: two obelisks stand open and give nothing more.
        walker.EnterRedVale();
        Assert.Equal([2, 2, 1], walker.Session.ServerObjects.Select(o => (int)o.TransitionState!));
        Assert.Equal(Poe2QuestObjects.Runes[..2], walker.Backpack);
        walker.ClickObject(0);
        walker.ClickObject(1);
        Assert.Empty(walker.Session.GroundItems);

        // Renly takes nothing for two artifacts, and has no spikes to give.
        walker.EnterCamp();
        Assert.Equal(0, InventoryChanges([.. walker.Ask(19), .. walker.Ask(20)]));
        Assert.Equal(Poe2QuestObjects.Runes[..2], walker.Backpack);
        Assert.False(walker.Has(Forged) || walker.Has(SpikesHeld));

        walker.EnterRedVale();
        walker.ClickObject(2);
        walker.TakeDrop();
        Assert.Equal(Poe2QuestObjects.Runes, walker.Backpack);

        // Each of the three leaves once; the spikes come once.
        walker.EnterCamp();
        uint[] carried = [.. walker.Session.MainInventory.Select(e => e.Id)];
        Assert.Equal(carried.Order(), Removed(walker.Ask(19)).Order());
        Assert.Empty(walker.Backpack);
        Assert.True(walker.Has(Forged));
        Assert.DoesNotContain(ArtifactHeld, walker.Has);
        Assert.Equal(0, InventoryChanges(walker.Ask(19)));
        Assert.Equal(1, InventoryChanges(walker.Ask(20)));
        Assert.Equal([Spikes], walker.Backpack);
        Assert.Equal(0, InventoryChanges(walker.Ask(20)));
        Assert.Equal([Spikes], walker.Backpack);

        // The same stake twice counts once.
        walker.EnterGrelwood();
        Assert.All(walker.Session.ServerObjects, o => Assert.Equal((1, 0), (o.State("ready"), o.State("stabbed"))));
        int[] stabbed = [0, 0, 0];
        foreach (int stake in new[] { first, first, second })
        {
            walker.ClickObject(stake);
            stabbed[stake] = 1;
            Assert.Equal(stabbed, walker.Stabbed);
        }

        // Restored after the second stake: both stay used, and using them again does not release the Hooded One.
        walker.EnterGrelwood();
        Assert.Equal(stabbed, walker.Stabbed);
        walker.ClickObject(first);
        walker.ClickObject(second);
        Assert.Equal(stabbed, walker.Stabbed);
        Assert.False(walker.Has(Released));
        Assert.Equal([Spikes], walker.Backpack);

        uint spikes = Assert.Single(walker.Session.MainInventory).Id;
        Assert.Equal([spikes], Removed(walker.ClickObject(third)));
        Assert.True(walker.Has(Released));
        Assert.False(walker.Has(SpikesHeld));
        Assert.Empty(walker.Backpack);
        Assert.Equal([1, 1, 1], walker.Stabbed);

        // Nothing of it can be had again.
        walker.EnterGrelwood();
        Assert.Equal([1, 1, 1], walker.Stabbed);
        walker.EnterCamp();
        Assert.Equal(0, InventoryChanges([.. walker.Ask(19), .. walker.Ask(20)]));
        walker.EnterRedVale();
        for (int i = 0; i < 3; i++) walker.ClickObject(i);
        Assert.Empty(walker.Session.GroundItems);
        Assert.Empty(walker.Backpack);
        Assert.True(walker.Has(Released));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Renly_forges_nothing_while_any_artifact_is_missing(int missing)
    {
        var walker = new Walker();
        walker.EnterRedVale();
        for (int i = 0; i < 3; i++)
        {
            walker.ClickObject(i);
            if (i != missing) walker.ClickOn(walker.Session.GroundItems.Single(g => g.Value.Item.TypeHash == CarriedTypes[Poe2QuestObjects.Runes[i]].Hash).Key);
        }
        string[] carried = [.. Poe2QuestObjects.Runes.Where((_, i) => i != missing)];
        Assert.Equal(carried, walker.Backpack);

        walker.EnterCamp();
        Assert.Equal(0, InventoryChanges([.. walker.Ask(19), .. walker.Ask(20)]));
        Assert.Equal(carried, walker.Backpack);
        Assert.False(walker.Has(Forged) || walker.Has(SpikesHeld));
    }

    [Fact]
    public void A_right_click_on_an_artifact_or_the_spikes_does_not_stand_in_for_renly_or_the_stakes()
    {
        var walker = new Walker();
        walker.EnterRedVale();
        walker.ClickObject(0);
        walker.TakeDrop();
        Assert.Empty(walker.RightClick(Assert.Single(walker.Session.MainInventory).Id));
        Assert.Equal([Poe2QuestObjects.Runes[0]], walker.Backpack);
        Assert.True(walker.Has(ArtifactHeld[0]));
        Assert.False(walker.Has(Forged));

        for (int i = 1; i < 3; i++) { walker.ClickObject(i); walker.TakeDrop(); }
        walker.EnterCamp();
        walker.Ask(19);
        walker.Ask(20);
        Assert.Empty(walker.RightClick(Assert.Single(walker.Session.MainInventory).Id));
        Assert.Equal([Spikes], walker.Backpack);
        Assert.True(walker.Has(SpikesHeld));
        Assert.False(walker.Has(Released));
    }
}
