using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class RewardPickPoe2Tests
{
    // The two 1.0 wire messages have the same body, including the target cell (3, 2).
    static byte[] Place(byte wireId, uint itemId)
    {
        uint inventory = InstanceInventoriesPoe2.InventoryId(InstanceSessionPoe2.MainInventoryRow);
        var wire = Convert.FromHexString($"00{wireId:X2}00{itemId:X8}{inventory:X8}0302000000");
        var messages = InstanceSessionPoe2.Split(wire, out int consumed, Poe2WireIds.Client100);
        Assert.Equal(wire.Length, consumed);
        return Assert.Single(messages);
    }

    static void TalkToRenly(InstanceSessionPoe2 session, double at)
    {
        session.Handle(Convert.FromHexString("01A5002000C2660400FF0800001001000000D2000000C8"), at);
        session.Handle(InstanceCombatPoe2Tests.Release, at);
        session.Tick(at + 3).ToList();
        Assert.Equal(0x1001u, session.TalkingTo);
    }

    [Fact]
    public void One_point_zero_pick_buys_a_shop_line_only_with_its_current_id()
    {
        const string renly = "Metadata/NPC/Four_Act1/Renly", gem = "Metadata/Items/Gems/SkillGemUncutQuest1",
            scroll = "Metadata/Items/Currency/CurrencyIdentification";
        var types = new Dictionary<string, Poe2Items.ItemType>
        {
            [gem] = new(gem, 1, "Uncut Skill Gem", 0x2100, 1, 1, 1, 1, ["Base"]),
            [scroll] = new(scroll, 2, "Scroll of Wisdom", 0x2200, 1, 1, 1, 2, ["Base", "Stack"], MaxStack: 40),
            [Poe2Items.GoldCoin] = new(Poe2Items.GoldCoin, 3, "Gold", 0x2300, 1, 1, 1, 3, ["Base", "Stack"], MaxStack: 100000),
        };
        var npc = new Poe2ServerObjects.ObjectType(renly,
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"],
            Talk: [new(1, "QuestReward", Requires: ["MillerDefeated"], Excludes: ["MillerRewardTaken"], Offer: "TheMiller"),
                new(21, "BuyItems")], NpcRow: 275);
        var quests = new Poe2Quests(["MillerDefeated", "MillerRewardTaken"], [new("G1_town", 0x3f70, 1, true)],
            offers: [new("TheMiller", "MillerRewardTaken", [(gem, 1, 1)], Row: 0)]);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6),
            walkSpeed: 10, levelStarts: [0, 100], itemTypes: types, gold: 100, serverObjects: [Poe2ServerObjects.Of(npc, 210, 200)],
            questFlags: ["MillerDefeated"], quests: quests, area: Poe2Areas.ById("G1_town")) { RewardWindow = true };
        session.VendorStocks.Set(Poe2Shops.ShopRow(renly), new(renly, 1, [new("Supplies", [new(scroll, 1, 25)])]));
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        TalkToRenly(session, 0);
        session.Handle(Convert.FromHexString("00A10001"), 4);
        uint id = Assert.Single(session.RewardChoices);
        Assert.DoesNotContain("MillerRewardTaken", session.QuestFlags);

        var pick = Place(0xb6, id);
        var claimed = session.Handle(pick, 5);

        var entry = Assert.Single(session.MainInventory);
        Assert.Equal(types[gem].Hash, entry.Item.TypeHash);
        Assert.Equal((3, 2), ((int)entry.X, (int)entry.Y));
        Assert.Equal(100u, session.Gold);
        Assert.Contains("MillerRewardTaken", session.QuestFlags);
        Assert.Empty(session.RewardChoices);
        Assert.Contains(InstanceNpcsPoe2.Talk(0), claimed);

        // Replaying the reward pick must be harmless both before and after the vendor window opens.
        Assert.Empty(session.Handle(pick, 6));
        TalkToRenly(session, 6);
        session.Handle(Convert.FromHexString("00A10015"), 10);
        uint shopId = Assert.Single(session.ShopItems);
        Assert.NotEqual(id, shopId);
        Assert.Empty(session.Handle(pick, 11));
        Assert.Single(session.MainInventory);
        Assert.Equal(100u, session.Gold);

        Assert.NotEmpty(session.Handle(Place(0xb6, shopId), 12));
        Assert.Equal(75u, session.Gold);
        Assert.Contains(session.MainInventory, item => item.Item.TypeHash == types[scroll].Hash);
    }

    // ---- A full backpack ----------------------------------------------------------------------------------------------

    const string Renly = "Metadata/NPC/Four_Act1/Renly", Gem = "Metadata/Items/Gems/SkillGemUncutQuest1", Stone = "Metadata/Items/Test/Stone",
        Slab = "Metadata/Items/Test/Slab";
    static readonly uint Main = InstanceInventoriesPoe2.InventoryId(InstanceSessionPoe2.MainInventoryRow);
    static readonly byte[] Reward = Convert.FromHexString("00A10001"), Goodbye = Convert.FromHexString("00A400");

    static readonly Dictionary<string, Poe2Items.ItemType> RewardTypes = new()
    {
        [Gem] = new(Gem, 1, "Uncut Skill Gem", 0x2100, 1, 1, 1, 1, ["Base"]),
        [Stone] = new(Stone, 2, "Stone", 0x2400, 1, 1, 1, 2, ["Base"]),
        [Slab] = new(Slab, 3, "Slab", 0x2500, 1, 2, 1, 3, ["Base"]),
    };

    // 12 x 5 cells without a gap: two slabs of two cells and a stone in every other one. A slab taken away leaves room for
    // the gem and one more, so nothing after the payment is refused for want of room.
    static readonly (int X, int Y)[] Slabs = [(3, 2), (7, 3)];
    static IReadOnlyList<SavedItem> FullBackpack() =>
    [
        .. Slabs.Select(at => new SavedItem(Main, (byte)at.X, (byte)at.Y, RewardTypes[Slab].Hash, 1)),
        .. from y in Enumerable.Range(0, 5) from x in Enumerable.Range(0, 12)
           where !Slabs.Contains((x, y)) && !Slabs.Contains((x, y - 1))
           select new SavedItem(Main, (byte)x, (byte)y, RewardTypes[Stone].Hash, 1),
    ];
    const int Things = 58;

    // The character's record: what the session last asked to save, and how often it asked.
    sealed class Saved
    {
        public IReadOnlyList<SavedItem> Items = FullBackpack();
        public IReadOnlyCollection<string> Flags = ["MillerDefeated"];
        public uint Gold = 100;
        public int Writes;
        public int Gems => Items.Count(i => i.TypeHash == RewardTypes[Gem].Hash);
        public (int Items, int Gems, uint Gold, bool Taken) State => (Items.Count, Gems, Gold, Flags.Contains("MillerRewardTaken"));
    }

    // The record's character enters the camp. The offer pays 50 gold with its one gem.
    static InstanceSessionPoe2 EnterCamp(Saved saved)
    {
        var npc = new Poe2ServerObjects.ObjectType(Renly,
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"],
            Talk: [new(1, "QuestReward", Requires: ["MillerDefeated"], Excludes: ["MillerRewardTaken"], Offer: "TheMiller")], NpcRow: 275);
        var quests = new Poe2Quests(["MillerDefeated", "MillerRewardTaken"], [new("G1_town", 0x3f70, 1, true)],
            offers: [new("TheMiller", "MillerRewardTaken", [(Gem, 1, 1)], Gold: 50, Row: 0)]);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6),
            walkSpeed: 10, levelStarts: [0, 100], itemTypes: RewardTypes, gold: saved.Gold, serverObjects: [Poe2ServerObjects.Of(npc, 210, 200)],
            questFlags: saved.Flags, quests: quests, area: Poe2Areas.ById("G1_town"), items: saved.Items,
            onItems: items => { saved.Items = items; saved.Writes++; }, onProgress: (_, gold) => { saved.Gold = gold; saved.Writes++; },
            onQuestFlags: flags => { saved.Flags = flags; saved.Writes++; }) { RewardWindow = true };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        saved.Writes = 0;
        return session;
    }

    // Asks Renly for the reward and returns the id of the one gem in the window.
    static uint AskForReward(InstanceSessionPoe2 session, double at)
    {
        TalkToRenly(session, at);
        session.Handle(Reward, at + 4);
        return Assert.Single(session.RewardChoices);
    }

    // The pick is refused: no answer, no save, and the choice stays open.
    static void AssertRefused(InstanceSessionPoe2 session, Saved saved, byte[] pick, double at)
    {
        var (before, open, writes) = (saved.State, session.RewardChoices, saved.Writes);
        Assert.Empty(session.Handle(pick, at));
        Assert.Equal((before, writes), (saved.State, saved.Writes));
        Assert.Equal(open, session.RewardChoices);
        Assert.Equal(before.Gold, session.Gold);
        Assert.Equal(before.Taken, session.QuestFlags.Contains("MillerRewardTaken"));
        Assert.Equal(before.Gems, session.MainInventory.Count(e => e.Item.TypeHash == RewardTypes[Gem].Hash));
    }

    // Takes the slab at a cell onto the cursor.
    static void LiftSlab(InstanceSessionPoe2 session, int x, int y, double at)
    {
        uint slab = session.MainInventory.Single(e => (e.X, e.Y) == (x, y) && e.Item.TypeHash == RewardTypes[Slab].Hash).Id;
        Assert.NotEmpty(session.Handle(Convert.FromHexString($"003900{Main:X8}{slab:X8}00000000FF0000"), at));
        Assert.Equal(Things - 1, session.MainInventory.Count);
    }

    // The gem is in the backpack at the cell, with its gold, once and saved.
    static void AssertPaid(InstanceSessionPoe2 session, Saved saved, int x, int y)
    {
        var gem = Assert.Single(session.MainInventory, e => e.Item.TypeHash == RewardTypes[Gem].Hash);
        Assert.Equal((x, y), ((int)gem.X, (int)gem.Y));
        Assert.Equal(150u, session.Gold);
        Assert.Equal((Things + 1, 1, 150u, true), saved.State);   // the slab on the cursor is saved too
        Assert.Empty(session.RewardChoices);
    }

    [Theory]
    [InlineData(3, 2)]   // the chosen cell comes free
    [InlineData(7, 3)]   // another cell does
    public void A_full_backpack_refuses_the_reward_until_a_cell_is_free(int x, int y)
    {
        var saved = new Saved();
        var session = EnterCamp(saved);
        byte[] pick = Place(0xb6, AskForReward(session, 0));

        AssertRefused(session, saved, pick, 5);
        AssertRefused(session, saved, pick, 6);
        LiftSlab(session, x, y, 7);
        Assert.NotEmpty(session.Handle(pick, 8));
        AssertPaid(session, saved, x, y);

        AssertRefused(session, saved, pick, 9);   // the same pick again, with room for it
    }

    [Fact]
    public void A_reopened_dialogue_offers_the_refused_reward_again_and_drops_the_old_choice()
    {
        var saved = new Saved();
        var session = EnterCamp(saved);
        uint old = AskForReward(session, 0);
        AssertRefused(session, saved, Place(0xb6, old), 5);
        session.Handle(Goodbye, 6);
        Assert.Empty(session.RewardChoices);
        LiftSlab(session, 3, 2, 7);
        AssertRefused(session, saved, Place(0xb6, old), 8);        // with no window open

        uint current = AskForReward(session, 9);
        Assert.NotEqual(old, current);
        AssertRefused(session, saved, Place(0xb6, old), 14);       // with the new window open
        Assert.NotEmpty(session.Handle(Place(0xb6, current), 15));
        AssertPaid(session, saved, 3, 2);
    }

    [Fact]
    public void A_refused_reward_survives_a_new_login_and_a_paid_one_does_not_come_back()
    {
        var saved = new Saved();
        var first = EnterCamp(saved);
        AssertRefused(first, saved, Place(0xb6, AskForReward(first, 0)), 5);

        var second = EnterCamp(saved);
        byte[] pick = Place(0xb6, AskForReward(second, 0));
        AssertRefused(second, saved, pick, 5);
        LiftSlab(second, 3, 2, 6);
        Assert.NotEmpty(second.Handle(pick, 7));
        AssertPaid(second, saved, 3, 2);

        var third = EnterCamp(saved);
        TalkToRenly(third, 0);
        Assert.Empty(third.Handle(Reward, 4));
        Assert.Empty(third.RewardChoices);
        AssertRefused(third, saved, pick, 5);
        Assert.Equal((Things + 1, 1, 150u, true), saved.State);
    }
}
