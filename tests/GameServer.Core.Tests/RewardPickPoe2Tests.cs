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
}
