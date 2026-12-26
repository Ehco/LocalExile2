using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The quest reward window for every offer that is not a direct quest item hand-over (2026-12-01): live, the
/// official client showed it for Renly's TheMiller (one Uncut Skill Gem), where the server gave the gem at once.
/// QuestRewardOffers column _6 ("direct") is set exactly on the offers of quest items alone.</summary>
public class QuestRewardWindowPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Goodbye = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");
    static byte[] Buy(uint item, uint inventory, byte x, byte y) =>
        Convert.FromHexString("00A9" + "00" + item.ToString("X8") + inventory.ToString("X8") + x.ToString("X2") + y.ToString("X2") + "00" + "00" + "00");

    const string SkillGem = "Metadata/Items/Gems/SkillGemUncutQuest1", Book = "Metadata/Items/QuestItems/Gallows/Act1/UnaSkillBook",
        Venom1 = "Metadata/Items/QuestItems/Gallows/Act3/SnakeLadyPotionConsumable",
        Venom2 = "Metadata/Items/QuestItems/Gallows/Act3/SnakeLadyPotionConsumable2";

    static Poe2Items.ItemType Type(string id, uint hash, string[] components) =>
        new(id, (int)(hash & 0xffff), id[(id.LastIndexOf('/') + 1)..], hash, 1, 1, 1, 1, components);

    static readonly Dictionary<string, Poe2Items.ItemType> Types = new()
    {
        [SkillGem] = Type(SkillGem, 0x2100, ["Base"]),
        [Book] = Type(Book, 0x3100, ["Base", "Quest"]),
        [Venom1] = Type(Venom1, 0x3201, ["Base", "Quest"]),
        [Venom2] = Type(Venom2, 0x3202, ["Base", "Quest"]),
    };

    static readonly string[] Flags = ["MillerDefeated", "MillerRewardSeen", "MillerRewardTaken", "UnaLuteQuestDeliveredLute",
        "UnaLuteQuestRewardTaken", "UnaSkillBookHeld", "UnaSkillBookUsed", "VenomReady", "VenomRewardTaken", "SnakeLadyPotionHeld1",
        "SnakeLadyPotionHeld2"];

    // quests.json's first and fourth offers (QuestRewardOffers rows 0 and 3).
    static readonly Poe2Quests Quests = new(Flags, [new("G1_town", 0x3f70, 1, true)],
        questItems: new Dictionary<string, Poe2Quests.QuestItem>
        {
            [Book] = new("UnaSkillBookHeld", "UnaSkillBookUsed"),
            [Venom1] = new("SnakeLadyPotionHeld1", "SnakeLadyPotionUsed1"),
            [Venom2] = new("SnakeLadyPotionHeld2", "SnakeLadyPotionUsed2"),
        },
        offers:
        [
            new("TheMiller", "MillerRewardTaken", [(SkillGem, 1, 1)], Row: 0),
            new("UnaLute", null, [(Book, 1, 1)], Row: 3, Direct: true),
            new("CleanseTheSnakePit", null, [(Venom1, 1, 1), (Venom2, 1, 1)], Row: 26, Direct: true),
        ]);

    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];

    // server-objects.json's Renly option 1 ("Bloated Miller Reward") and Una's option 17 (her lute reward).
    static readonly Poe2ServerObjects.ObjectType RenlyType = new("Metadata/NPC/Four_Act1/Renly", NpcComponents,
        Talk: [new(1, "QuestReward", Requires: ["MillerDefeated"], Excludes: ["MillerRewardTaken"], Start: ["MillerRewardSeen"], Offer: "TheMiller")],
        NpcRow: 275);

    static readonly Poe2ServerObjects.ObjectType UnaType = new("Metadata/NPC/Four_Act1/Una", NpcComponents,
        Talk: [new(17, "QuestReward", Requires: ["UnaLuteQuestDeliveredLute"], Excludes: ["UnaLuteQuestRewardTaken"], Offer: "UnaLute")],
        NpcRow: 283);

    // A test NPC offering CleanseTheSnakePit (QuestRewardOffers row 26: direct, several quest items).
    static readonly Poe2ServerObjects.ObjectType ServiType = new("Metadata/NPC/Four_Act3/ServiZigguratEncampment", NpcComponents,
        Talk: [new(13, "QuestReward", Requires: ["VenomReady"], Excludes: ["VenomRewardTaken"], Offer: "CleanseTheSnakePit")],
        NpcRow: 400);

    static InstanceSessionPoe2 Session(IEnumerable<string> flags, Poe2ServerObjects.ObjectType type, bool window = true)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            levelStarts: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], itemTypes: Types,
            serverObjects: [Poe2ServerObjects.Of(type, 210, 200)], questFlags: flags, quests: Quests, area: Poe2Areas.ById("G1_town"))
        { RewardWindow = window };
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(3).ToList();
        return session;
    }

    static uint MainInventoryId => InstanceInventoriesPoe2.InventoryId(InstanceSessionPoe2.MainInventoryRow);

    [Fact]
    public void A_single_item_offer_opens_the_window_on_its_offer_row()
    {
        var session = Session(["MillerDefeated"], RenlyType);
        var sent = session.Handle(Option(1), 4).ToList();

        // The choices' inventory first (manager 1), then 0xa8 with QuestRewardOffers row 0.
        int window = sent.FindIndex(m => m.SequenceEqual(InstanceNpcsPoe2.QuestRewardWindow(InstanceNpcsPoe2.RewardInventoryId, 0)));
        Assert.True(window > 0);
        Assert.Single(session.RewardChoices);
        Assert.Empty(session.MainInventory);
        Assert.Contains("MillerRewardSeen", session.QuestFlags);
        Assert.DoesNotContain("MillerRewardTaken", session.QuestFlags);
    }

    [Fact]
    public void The_pick_puts_the_choice_at_the_chosen_cell_and_closes_the_offer()
    {
        var session = Session(["MillerDefeated"], RenlyType);
        session.Handle(Option(1), 4);
        uint gem = Assert.Single(session.RewardChoices);

        var claimed = session.Handle(Buy(gem, MainInventoryId, 3, 2), 5);

        var entry = Assert.Single(session.MainInventory);
        Assert.Equal(Types[SkillGem].Hash, entry.Item.TypeHash);
        Assert.Equal((3, 2), ((int)entry.X, (int)entry.Y));
        Assert.Contains("MillerRewardTaken", session.QuestFlags);
        Assert.Empty(session.RewardChoices);
        // The window's grid emptied (manager 1), then the dialogue ends.
        Assert.Contains(InstanceInventoriesPoe2.InventoryChange(InstanceNpcsPoe2.RewardInventoryId, 2, [gem], [], InstanceNpcsPoe2.ShopManager), claimed);
        Assert.Contains(InstanceNpcsPoe2.Talk(0), claimed);
        // Picked once: the same id again buys nothing.
        session.Handle(Buy(gem, MainInventoryId, 5, 2), 6);
        Assert.Single(session.MainInventory);
    }

    [Fact]
    public void A_pick_into_another_inventory_gives_nothing()
    {
        var session = Session(["MillerDefeated"], RenlyType);
        session.Handle(Option(1), 4);
        uint gem = Assert.Single(session.RewardChoices);

        session.Handle(Buy(gem, MainInventoryId + 1, 0, 0), 5);

        Assert.Empty(session.MainInventory);
        Assert.DoesNotContain("MillerRewardTaken", session.QuestFlags);
        Assert.Single(session.RewardChoices);
    }

    [Fact]
    public void Closing_the_window_leaves_the_reward_to_take_later()
    {
        var session = Session(["MillerDefeated"], RenlyType);
        session.Handle(Option(1), 4);
        uint gem = Assert.Single(session.RewardChoices);

        session.Handle(Goodbye, 5);
        Assert.Empty(session.RewardChoices);
        session.Handle(Buy(gem, MainInventoryId, 0, 0), 6);
        Assert.Empty(session.MainInventory);
        Assert.DoesNotContain("MillerRewardTaken", session.QuestFlags);

        // Renly again: the option is still there and opens the window again.
        session.Handle(Click(0x1001), 7);
        session.Handle(InstanceCombatPoe2Tests.Release, 7);
        session.Tick(10).ToList();
        Assert.Contains(session.Handle(Option(1), 11), m => m[0] == 0 && m[1] == InstanceNpcsPoe2.QuestRewardWindowId);
    }

    [Fact]
    public void A_direct_offer_hands_its_quest_item_over_without_the_window()
    {
        var session = Session(["UnaLuteQuestDeliveredLute"], UnaType);
        var sent = session.Handle(Option(17), 4);

        Assert.DoesNotContain(sent, m => m[0] == 0 && m[1] == InstanceNpcsPoe2.QuestRewardWindowId);
        Assert.Empty(session.RewardChoices);
        Assert.Equal(Types[Book].Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Contains("UnaLuteQuestRewardTaken", session.QuestFlags);
        Assert.Contains("UnaSkillBookHeld", session.QuestFlags);
    }

    [Fact]
    public void A_direct_offer_of_several_quest_items_is_a_choice_in_the_window()
    {
        var session = Session(["VenomReady"], ServiType);
        var sent = session.Handle(Option(13), 4).ToList();

        Assert.Contains(InstanceNpcsPoe2.QuestRewardWindow(InstanceNpcsPoe2.RewardInventoryId, 26), sent);
        Assert.Equal(2, session.RewardChoices.Count);

        session.Handle(Buy(session.RewardChoices.Max(), MainInventoryId, 0, 0), 5);

        Assert.Equal(Types[Venom2].Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        // No QuestFlag on the offer: the option's excluded "...RewardTaken" flag closes it, and the item's held flag is set.
        Assert.Contains("VenomRewardTaken", session.QuestFlags);
        Assert.Contains("SnakeLadyPotionHeld2", session.QuestFlags);
        Assert.DoesNotContain("SnakeLadyPotionHeld1", session.QuestFlags);
    }

    [Fact]
    public void With_the_window_off_the_single_item_is_given_at_once()
    {
        var session = Session(["MillerDefeated"], RenlyType, window: false);
        var sent = session.Handle(Option(1), 4).ToList();

        Assert.DoesNotContain(sent, m => m[0] == 0 && m[1] == InstanceNpcsPoe2.QuestRewardWindowId);
        Assert.Equal(Types[SkillGem].Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Contains("MillerRewardTaken", session.QuestFlags);
    }

    static readonly byte[] Release = InstanceCombatPoe2Tests.Release;
    static bool OpensWindow(IEnumerable<byte[]> sent) => sent.Any(m => m[0] == 0 && m[1] == InstanceNpcsPoe2.QuestRewardWindowId);

    // Renly's NPCTalk rows 16-18 of build 1.0.1 (Treacherous Ground) and his shop.
    static readonly Poe2ServerObjects.ObjectType RenlyOfTheDevourer = new("Metadata/NPC/Four_Act1/Renly", NpcComponents,
        Talk:
        [
            new(16, "Quests", Excludes: ["BurrowerCompleted"], Start: ["BurrowerReceived"], Finish: "BurrowerReceived", Voiced: true),
            new(17, "Quests", Requires: ["BurrowerDefeated"], Excludes: ["MillerRewardTaken"], Start: ["BurrowerCompleted"], Finish: NpcTalk.NeverSet, Voiced: true),
            new(18, "QuestReward", Requires: ["BurrowerCompleted"], Excludes: ["MillerRewardTaken"], Start: ["MillerRewardSeen"], Finish: NpcTalk.NeverSet, Offer: "TheMiller"),
            new(25, "BuyItems"),
        ], NpcRow: 275);

    [Fact]
    public void The_reward_is_offered_at_the_end_of_the_finishing_speech()
    {
        // Live 2026-12-26: after "Devourer Slain" Renly listed his options, and the reward had to be picked there.
        var session = Session(["BurrowerReceived", "BurrowerDefeated"], RenlyOfTheDevourer);
        Assert.True(session.TalkingTo != 0);
        Assert.Empty(session.RewardChoices);                                      // the speech first
        Assert.DoesNotContain("BurrowerCompleted", session.QuestFlags);

        var sent = session.Handle(Goodbye, 4);                                    // Continue

        Assert.Contains(InstanceNpcsPoe2.QuestRewardWindow(InstanceNpcsPoe2.RewardInventoryId, 0), sent);
        Assert.DoesNotContain(InstanceNpcsPoe2.Talk(0x1001), sent);               // not the list
        Assert.Superset(new HashSet<string> { "BurrowerCompleted", "MillerRewardSeen" }, session.QuestFlags.ToHashSet());
        session.Handle(Buy(Assert.Single(session.RewardChoices), MainInventoryId, 0, 0), 5);
        Assert.Single(session.MainInventory);
        Assert.Contains("MillerRewardTaken", session.QuestFlags);
        Assert.Equal(0u, session.TalkingTo);
    }

    [Fact]
    public void A_waiting_reward_without_a_speech_is_offered_at_the_click_once()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            levelStarts: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], itemTypes: Types, serverObjects: [Poe2ServerObjects.Of(RenlyType, 210, 200)],
            questFlags: ["MillerDefeated"], quests: Quests, area: Poe2Areas.ById("G1_town"))
        { RewardWindow = true };
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(0x1001), 0);
        session.Handle(Release, 0);
        var opened = session.Tick(3).ToList();

        // The dialogue names the NPC to the client before the window opens over it.
        int talk = opened.FindIndex(m => m.SequenceEqual(InstanceNpcsPoe2.Talk(0x1001)));
        int window = opened.FindIndex(m => m.SequenceEqual(InstanceNpcsPoe2.QuestRewardWindow(InstanceNpcsPoe2.RewardInventoryId, 0)));
        Assert.True(talk >= 0 && window > talk);

        // "Choose Later": the next click lists the options (MillerRewardSeen), the reward among them.
        session.Handle(Goodbye, 4);
        session.Handle(Click(0x1001), 5);
        session.Handle(Release, 5);
        var again = session.Tick(8).ToList();
        Assert.Contains(InstanceNpcsPoe2.Talk(0x1001), again);
        Assert.False(OpensWindow(again));
        Assert.True(OpensWindow(session.Handle(Option(1), 9)));
    }

    [Fact]
    public void A_quest_item_is_handed_over_at_the_end_of_the_speech_and_the_options_follow()
    {
        // Una's rows 16 and 17: she takes the lute, then gives the Book of Specialisation (direct: no window).
        Poe2ServerObjects.ObjectType una = new("Metadata/NPC/Four_Act1/Una", NpcComponents,
            Talk:
            [
                new(16, "Quests", Requires: ["LuteHeld"], Excludes: ["UnaLuteQuestDeliveredLute"], Start: ["UnaLuteQuestDeliveredLute"], Voiced: true),
                new(17, "QuestReward", Requires: ["UnaLuteQuestDeliveredLute"], Excludes: ["UnaLuteQuestRewardTaken"], Start: ["UnasLuteRewardSeen"], Offer: "UnaLute"),
            ], NpcRow: 283);
        var session = Session(["LuteHeld"], una);
        Assert.Empty(session.MainInventory);

        var sent = session.Handle(Goodbye, 4);

        Assert.Equal(Types[Book].Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.False(OpensWindow(sent));
        Assert.Equal(InstanceNpcsPoe2.Talk(0x1001), sent[^1]);
        Assert.DoesNotContain(InstanceNpcsPoe2.Talk(0x1001, 17), sent);           // no text to play
    }

    [Fact]
    public void A_reward_taken_already_or_without_an_offer_is_not_offered()
    {
        Poe2ServerObjects.ObjectType npc = new("Metadata/NPC/Four_Act1/Renly", NpcComponents,
            Talk:
            [
                new(1, "QuestReward", Start: ["MillerRewardSeen"], Offer: "TheMiller"),
                new(2, "QuestReward", Start: ["SomethingSeen"], Offer: "NoSuchOffer"),
                new(3, "QuestReward", Start: [NpcTalk.NeverSet], Offer: "CleanseTheSnakePit"),
            ], NpcRow: 275);
        var session = Session(["MillerRewardTaken"], npc);

        Assert.Empty(session.RewardChoices);
        Assert.DoesNotContain("MillerRewardSeen", session.QuestFlags);
        // Picked all the same (an old option list), it answers with the options: the client waits for an answer.
        Assert.Contains(InstanceNpcsPoe2.Talk(0x1001), session.Handle(Option(1), 4));
    }

    [Fact]
    public void Quest_table_reads_the_offers_direct_column()
    {
        string path = Path.Combine(Path.GetTempPath(), $"quests-direct-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"flags": ["MillerRewardTaken"], "waypoints": [],
             "rewardOffers": {
               "TheMiller": {"taken": "MillerRewardTaken", "direct": false, "gold": 0, "rewards": [{"item": "Metadata/Items/Gems/SkillGemUncutQuest1", "level": 1, "stack": 1}]},
               "MudBurrower": {"taken": null, "direct": false, "gold": 100, "rewards": []},
               "TreeOfSouls": {"taken": null, "direct": true, "gold": 0, "rewards": [{"item": "Metadata/Items/QuestItems/Gallows/Act1/Spikes", "level": 1, "stack": 1}]}
             }}
            """);
        try
        {
            var quests = Poe2Quests.Load(path);
            Assert.False(quests.Offer("TheMiller")!.Direct);
            Assert.Equal(0, quests.Offer("TheMiller")!.Row);
            Assert.True(quests.Offer("TreeOfSouls")!.Direct);
            Assert.Equal(2, quests.Offer("TreeOfSouls")!.Row);
        }
        finally { File.Delete(path); }
    }
}
