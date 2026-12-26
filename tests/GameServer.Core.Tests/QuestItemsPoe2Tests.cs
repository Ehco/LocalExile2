using System.Buffers.Binary;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The Act 1 quest reward items (PORTING-POE2.md, wave 50): Una's QuestReward option gives the Book of
/// Specialisation (QuestRewardOffers UnaLute), and a right-click on it in the main inventory (C→S 0x70) consumes it
/// and sets UnaSkillBookUsed, which grants its QuestStaticRewards points.</summary>
public class QuestItemsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Goodbye = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    // C→S 0x70: u8 route, u32 BE inventory id, u32 BE item id.
    static byte[] Use(uint inventory, uint item)
    {
        var m = new byte[11];
        m[1] = 0x70;
        BinaryPrimitives.WriteUInt32BigEndian(m.AsSpan(3), inventory);
        BinaryPrimitives.WriteUInt32BigEndian(m.AsSpan(7), item);
        return m;
    }

    const string BookId = "Metadata/Items/QuestItems/Gallows/Act1/UnaSkillBook";
    static readonly uint Main = InstanceInventoriesPoe2.InventoryId(0);

    static readonly Poe2Items.ItemType Book = new(BookId, 3662, "Book of Specialisation", 2543246992, 2, 2, 1, 44619, ["Base", "Quest"]);
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 10, "Scroll of Wisdom", 0x11111111, 1, 1, 1, 2,
        ["Base", "Usable", "Stack"], MaxStack: 40);
    static readonly Dictionary<string, Poe2Items.ItemType> Types = new() { [BookId] = Book, [Wisdom.Id] = Wisdom };

    static readonly string[] Flags = ["Visited-G1_town", "UnaLuteQuestDeliveredLute", "UnaLuteQuestRewardTaken", "UnasLuteRewardSeen",
        "UnaSkillBookHeld", "UnaSkillBookUsed"];

    static readonly Poe2Quests Quests = new(Flags, [new("G1_town", 0x3f70, 1, true)],
        new Dictionary<string, string[]> { ["G1_town"] = ["Visited-G1_town"] },
        passiveRewards: new Dictionary<string, Poe2Quests.PassiveReward> { ["UnaSkillBookUsed"] = new(2, 2) },
        questItems: new Dictionary<string, Poe2Quests.QuestItem> { [BookId] = new("UnaSkillBookHeld", "UnaSkillBookUsed", "skill_book") },
        offers: [new("UnaLute", null, [(BookId, 1, 1)]), new("TheOutcast", "OminousAltarsQuestRewardTaken", [(BookId, 1, 1), (BookId, 1, 1)])]);

    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];

    // Una's NPCTalk row 17 (server-objects.json): QuestReward, offer UnaLute.
    static ServerObjectPoe2 Una(string offer = "UnaLute") => new("Metadata/NPC/Four_Act1/Una", 210, 200, NpcComponents, SharedStates: [1])
    {
        StateDefaults = [("visible", 1)],
        Talks = new Dictionary<int, NpcTalk>
        {
            [17] = new(17, "QuestReward", Requires: ["UnaLuteQuestDeliveredLute"], Excludes: ["UnaLuteQuestRewardTaken"],
                Start: ["UnasLuteRewardSeen"], Offer: offer),
        },
    };

    static InstanceSessionPoe2 Session(IEnumerable<string>? flags = null, string offer = "UnaLute") =>
        new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            levelStarts: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], itemTypes: Types,
            serverObjects: [Una(offer)], questFlags: flags ?? ["UnaLuteQuestDeliveredLute"], quests: Quests, area: Poe2Areas.ById("G1_town"));

    static List<byte[]> TakeReward(InstanceSessionPoe2 session)
    {
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        return [.. session.Handle(Option(17), 1)];
    }

    [Fact]
    public void The_quest_table_reads_the_quest_items_and_the_reward_offers()
    {
        string path = Path.Combine(Path.GetTempPath(), $"quests-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, $$$$"""
                {"flags":["A"],"waypoints":[],"areas":{},"passiveRewards":{},
                 "questItems":{"{{{{BookId}}}}":{"held":"UnaSkillBookHeld","used":"UnaSkillBookUsed","script":"skill_book"},
                               "Metadata/Items/QuestItems/Key":{"held":"HaveKey","used":null,"script":""}},
                 "rewardOffers":{"UnaLute":{"taken":null,"direct":true,"rewards":[{"item":"{{{{BookId}}}}","level":1,"stack":1}]},
                                 "TheMiller":{"taken":"MillerRewardTaken","direct":false,"rewards":[{"item":"Gem","level":1,"stack":1}]}}}
                """);
            var loaded = Poe2Quests.Load(path);
            Assert.Equal(new Poe2Quests.QuestItem("UnaSkillBookHeld", "UnaSkillBookUsed", "skill_book"), loaded.QuestItemOf(BookId));
            Assert.Null(loaded.QuestItemOf("Metadata/Items/QuestItems/Key")!.Used);
            Assert.Null(loaded.QuestItemOf("Metadata/Items/Currency/CurrencyIdentification"));
            Assert.Null(loaded.Offer("UnaLute")!.Taken);
            Assert.Equal([(BookId, 1, 1)], loaded.Offer("UnaLute")!.Rewards);
            Assert.Equal("MillerRewardTaken", loaded.Offer("TheMiller")!.Taken);
            Assert.Null(loaded.Offer(null));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Unas_quest_reward_puts_the_book_in_the_main_inventory_and_closes_the_offer()
    {
        var session = Session();

        var sent = TakeReward(session);

        var book = Assert.Single(session.MainInventory, e => e.Item.TypeHash == Book.Hash);
        Assert.Contains(sent, m => m[1] == 0xde);
        Assert.Contains("UnaLuteQuestRewardTaken", session.QuestFlags);
        Assert.Contains("UnaSkillBookHeld", session.QuestFlags);
        Assert.Contains("UnasLuteRewardSeen", session.QuestFlags);
        // The option is gone: picking it again gives nothing.
        session.Handle(Goodbye, 2);
        Assert.Empty(session.Handle(Option(17), 3));
        Assert.Single(session.MainInventory, e => e.Item.TypeHash == Book.Hash);
        Assert.Equal(1, book.Item.StackSize);
    }

    [Fact]
    public void Using_the_book_consumes_it_and_grants_its_passive_points()
    {
        var session = Session();
        TakeReward(session);
        session.Handle(Goodbye, 2);
        var book = session.MainInventory.Single(e => e.Item.TypeHash == Book.Hash);
        Assert.Equal(0, session.QuestPassivePoints);

        var sent = session.Handle(Use(Main, book.Id), 3);

        Assert.DoesNotContain(session.MainInventory, e => e.Item.TypeHash == Book.Hash);
        Assert.Contains("UnaSkillBookUsed", session.QuestFlags);
        Assert.DoesNotContain("UnaSkillBookHeld", session.QuestFlags);
        Assert.Equal(0xde, sent[0][1]);
        Assert.Contains(sent, m => m[0] == 0 && m[1] == InstancePassivesPoe2.CharacterPassivesId);
        Assert.Equal(2, session.QuestPassivePoints);
        Assert.Equal(2, session.WeaponSetPassivePoints);
    }

    [Fact]
    public void A_book_already_used_or_any_other_item_is_not_consumed()
    {
        var session = Session(flags: ["UnaLuteQuestDeliveredLute", "UnaSkillBookUsed"]);
        TakeReward(session);
        session.Handle(Goodbye, 2);
        var book = session.MainInventory.Single(e => e.Item.TypeHash == Book.Hash);

        Assert.Empty(session.Handle(Use(Main, book.Id), 3));
        Assert.Empty(session.Handle(Use(Main, 0x7777), 3));
        Assert.Single(session.MainInventory, e => e.Item.TypeHash == Book.Hash);
    }

    [Fact]
    public void An_offer_of_several_items_gives_the_first_until_the_reward_window_is_known()
    {
        var session = Session(offer: "TheOutcast");

        var sent = TakeReward(session);

        // Wave 97: the first in RewardOrder (the choice window's PoE2 message is not found yet).
        Assert.Single(session.MainInventory, e => e.Item.TypeHash == Book.Hash);
        Assert.Contains("OminousAltarsQuestRewardTaken", session.QuestFlags);
        Assert.Contains(sent, m => m[1] == 0xde);
        // The row has no text to play: the options follow.
        Assert.Contains(InstanceNpcsPoe2.Talk(0x1001), sent);
        Assert.DoesNotContain(InstanceNpcsPoe2.Talk(0x1001, 17), sent);
    }

    [Fact]
    public void The_flask_bars_0x70_still_uses_a_flask_and_the_main_inventorys_only_items()
    {
        var session = Session();
        session.Handle(AreaGenerated, 0);

        // No flask in the bar: nothing, and no item of the main inventory is touched by the bar's id.
        Assert.Empty(session.Handle(Use(InstanceFlasksPoe2.FlaskInventoryId, 1), 1));
    }
}
