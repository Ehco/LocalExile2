using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Selling to a PoE2 camp vendor (PORTING-POE2.md, wave 44): the sell window (S→C 0xd9 / 0xda), the offer
/// (C→S 0xd3, 0xd4), Accept (0xd7) for gold and Cancel (0xd2).</summary>
public class SalePoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Goodbye = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");
    static byte[] Offer(uint inventory, uint item, byte x = 0xff, byte y = 0xff) =>
        Convert.FromHexString("00D3" + "00" + inventory.ToString("X8") + item.ToString("X8") + "0000" + x.ToString("X2") + y.ToString("X2") + "3412");
    static byte[] Move(uint item, uint inventory) => Convert.FromHexString("00D4" + "00" + item.ToString("X8") + inventory.ToString("X8") + "0000");
    static byte[] Accept(uint revision) => Convert.FromHexString("00D7" + "00" + revision.ToString("X8"));
    static byte[] Answer(byte answer) => Convert.FromHexString("00D2" + "00" + "00000000" + answer.ToString("X2"));
    static readonly byte[] Unaccept = Convert.FromHexString("00D8000000");

    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 0xaabbccdd, 1, 1, 1, 1, ["Base", "Stack"], MaxStack: 10000);
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 10, "Scroll of Wisdom", 0x11111111, 1, 1, 1, 2,
        ["Base", "Usable", "Stack"], MaxStack: 40);
    static readonly Poe2Items.ItemType LifeFlask = new(Poe2Items.LesserLifeFlask, 20, "Lesser Life Flask", 0x22222222, 1, 2, 1, 3,
        ["Base", "Mods", "Flask", "Charges"], Flask: new(1, 50, 0, 30, 60, 10));
    static readonly Dictionary<string, Poe2Items.ItemType> Types = new[] { Gold, Wisdom, LifeFlask }.ToDictionary(t => t.Id);

    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];

    static ServerObjectPoe2 Una() => new("Metadata/NPC/Four_Act1/Una", 210, 200, NpcComponents, SharedStates: [1])
    {
        StateDefaults = [("visible", 1)],
        Talks = new Dictionary<int, NpcTalk> { [21] = new(21, "BuyItems"), [22] = new(22, "SellItems") },
    };

    // In the camp before Una with 85 gold and a Lesser Life Flask, then "Buy or Sell items" (21) or "Disenchant Items" (22).
    static InstanceSessionPoe2 Selling(out IReadOnlyList<byte[]> opened, Action<IReadOnlyList<SavedItem>>? onItems = null,
        Action<uint, uint>? onProgress = null, int option = 21)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10,
            itemTypes: Types, serverObjects: [Una()], quests: Poe2Quests.Empty, area: Poe2Areas.ById("G1_town"), gold: 85,
            items: [new SavedItem(InstanceInventoriesPoe2.InventoryId(0), 0, 0, LifeFlask.Hash, 1)], onItems: onItems, onProgress: onProgress) { SaleWithShop = true };
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        opened = session.Handle(Option(option), 2);
        return session;
    }

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    static uint FlaskId(InstanceSessionPoe2 session) => Assert.Single(session.MainInventory).Id;

    [Fact]
    public void The_trade_messages_have_poe1s_layout_with_the_route_byte()
    {
        string una = Convert.ToHexString(new LoginWriter().WStr("Una").ToArray());

        Assert.Equal("00D9" + "00" + "00000000" + "00000410" + "00000411" + "11" + una + "FFFFFFFF" + "0000",
            Convert.ToHexString(InstanceNpcsPoe2.TradeOpen(0, 0x410, 0x411, 0x11, "Una")));
        Assert.Equal("00DA" + "00" + "00000000" + "01", Convert.ToHexString(InstanceNpcsPoe2.TradeClose(0, accepted: true)));
        Assert.Equal(new InstanceNpcsPoe2.TradeOffer(1, 7, 2, 3), InstanceNpcsPoe2.ReadTradeOffer(Offer(1, 7, 2, 3)));
        Assert.Equal((7u, 0x410u), InstanceNpcsPoe2.ReadTradeMove(Move(7, 0x410)));
        Assert.Equal(5u, InstanceNpcsPoe2.ReadTradeAccept(Accept(5)));
        Assert.Equal((0u, (byte)1), InstanceNpcsPoe2.ReadTradeAnswer(Answer(1)));
        Assert.True(InstanceNpcsPoe2.IsTradeUnaccept(Unaccept));

        var split = InstanceSessionPoe2.Split([.. Offer(1, 7), .. Move(7, 0), .. Accept(1), .. Answer(0), .. Unaccept, .. Goodbye], out int rest);

        Assert.Equal(6, split.Count);
        Assert.Equal(17 + 13 + 7 + 8 + 5 + 3, rest);
    }

    [Fact]
    public void Buy_or_sell_items_opens_the_buy_window_then_the_sale()
    {
        var session = Selling(out var opened);

        Assert.Equal(["00DF", "00DE", "00DF", "00DE", "00AF", "00DF", "00DF", "00D9"], Ids(opened));   // stock, Buyback, window, sale
        Assert.NotEmpty(session.ShopItems);
        Assert.Equal(InstanceNpcsPoe2.TradeOpen(0, InstanceNpcsPoe2.SaleMineId, InstanceNpcsPoe2.SaleTheirsId,
            InstanceNpcsPoe2.TradeActive | InstanceNpcsPoe2.TradeNoMouseOver, "Una"), opened[7]);
    }

    [Fact]
    public void Disenchant_items_opens_the_sale_on_two_empty_offers()
    {
        Selling(out var opened, option: 22);

        Assert.Equal(["00DF", "00DF", "00D9"], Ids(opened));
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(InstanceNpcsPoe2.SaleMineId, InstanceNpcsPoe2.SaleOfferSlot, InstanceNpcsPoe2.ShopManager), opened[0]);
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(InstanceNpcsPoe2.SaleTheirsId, InstanceNpcsPoe2.SaleOfferSlot, InstanceNpcsPoe2.ShopManager), opened[1]);
        Assert.Equal(InstanceNpcsPoe2.TradeOpen(0, InstanceNpcsPoe2.SaleMineId, InstanceNpcsPoe2.SaleTheirsId,
            InstanceNpcsPoe2.TradeActive | InstanceNpcsPoe2.TradeNoMouseOver, "Una"), opened[2]);
    }

    [Fact]
    public void An_offered_item_leaves_the_inventory_and_the_vendor_offers_gold()
    {
        var session = Selling(out _);
        uint flask = FlaskId(session);

        var sent = session.Handle(Offer(1, flask), 3);

        Assert.Equal(["00DE", "00DE", "00DE"], Ids(sent));
        Assert.Empty(session.MainInventory);
        var offered = Assert.Single(session.SaleOffer);
        Assert.Equal((0, 0, LifeFlask.Hash), (offered.X, offered.Y, offered.Item.TypeHash));
        Assert.Equal(Poe2Shops.SellPrice(offered.Item, LifeFlask, Poe2ModTable.Empty), session.SaleGold);
        // The vendor's offer: one gold stack of the price, in manager 1.
        Assert.Equal(InstanceInventoriesPoe2.InventoryChange(InstanceNpcsPoe2.SaleTheirsId, 1, [],
            [new(1, 0, 0, Poe2Items.Create(Gold, session.SaleGold))], InstanceNpcsPoe2.ShopManager), sent[2]);
    }

    [Fact]
    public void Accept_pays_the_gold_and_the_item_is_gone()
    {
        IReadOnlyList<SavedItem>? saved = null;
        uint? savedGold = null;
        var session = Selling(out _, onItems: i => saved = i, onProgress: (_, g) => savedGold = g);
        session.Handle(Offer(1, FlaskId(session)), 3);
        int price = session.SaleGold;

        var sent = session.Handle(Accept(1), 4);

        // The flask goes to the Buyback tab. The buy window stays: a new sale opens on new offers.
        Assert.Equal(["02DB", "00DE", "00DA", "00DF", "00DF", "00D9"], Ids(sent));
        Assert.Equal(InstanceNpcsPoe2.TradeClose(0, accepted: true), sent[2]);
        Assert.Equal(InstanceInventoriesPoe2.AddInventory(InstanceNpcsPoe2.SaleTheirsId + 1, InstanceNpcsPoe2.SaleOfferSlot, InstanceNpcsPoe2.ShopManager), sent[3]);
        Assert.Equal(85u + (uint)price, session.Gold);
        Assert.Equal(session.Gold, savedGold);
        Assert.Empty(session.MainInventory);
        Assert.Empty(session.SaleOffer);
        Assert.DoesNotContain(saved!, s => s.TypeHash == LifeFlask.Hash);
        Assert.NotEqual(0u, session.TalkingTo);
    }

    [Fact]
    public void The_disenchant_refuses_a_normal_item()
    {
        var session = Selling(out _, option: 22);

        Assert.Empty(session.Handle(Offer(1, FlaskId(session)), 3));   // ItemDisenchantValues has no normal row
        Assert.Single(session.MainInventory);
        Assert.True(session.Disenchanting);
    }

    static readonly Poe2Items.ItemType TransmutationShard = new("Metadata/Items/Currency/CurrencyUpgradeToMagicShard", 30, "Transmutation Shard",
        0x33333333, 1, 1, 1, 4, ["Base", "Stack"], MaxStack: 10);

    // Wave 71: a magic item disenchants into a Transmutation Shard (ItemDisenchantValues), given on Accept; the dialogue ends.
    [Fact]
    public void Accept_on_the_disenchant_gives_the_shards_and_ends_the_dialogue()
    {
        var types = new Dictionary<string, Poe2Items.ItemType>(Types) { [TransmutationShard.Id] = TransmutationShard };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10,
            itemTypes: types, serverObjects: [Una()], quests: Poe2Quests.Empty, area: Poe2Areas.ById("G1_town"), gold: 85,
            items: [new SavedItem(InstanceInventoriesPoe2.InventoryId(0), 0, 0, LifeFlask.Hash, 1, Rarity: 1, Mods: [new SavedMod(1, [])])],
            mods: new Poe2ModTable([new Poe2ModTable.Mod("X", 1, "x", "Prefix", 1, 1, ["g"], [], [("default", 1)])]));
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        session.Handle(Option(22), 2);
        uint flask = FlaskId(session);

        var offered = session.Handle(Offer(1, flask), 3);
        Assert.Equal(InstanceInventoriesPoe2.InventoryChange(InstanceNpcsPoe2.SaleTheirsId, 1, [],
            [new(1, 0, 0, Poe2Items.Create(TransmutationShard, 1))], InstanceNpcsPoe2.ShopManager), offered[^1]);
        Assert.Equal(0, session.SaleGold);

        var sent = session.Handle(Accept(1), 4);

        Assert.Equal(["00DE", "00DA", "00A3"], Ids(sent).Take(3));
        Assert.Equal(TransmutationShard.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Equal(85u, session.Gold);
        Assert.Equal(0u, session.TalkingTo);
        Assert.Empty(session.Handle(Accept(1), 5));
    }

    [Fact]
    public void Cancel_puts_the_offered_item_back()
    {
        var session = Selling(out _);
        session.Handle(Offer(1, FlaskId(session)), 3);

        var sent = session.Handle(Answer(0), 4);

        Assert.Contains(InstanceNpcsPoe2.TradeClose(0, accepted: false), sent);
        Assert.Equal(LifeFlask.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Equal(85u, session.Gold);
        Assert.Empty(session.Handle(Accept(1), 5));
        Assert.Empty(session.ShopItems);   // Cancel closes the whole vendor window
    }

    [Fact]
    public void Goodbye_with_the_window_open_puts_the_offered_item_back()
    {
        var session = Selling(out _);
        session.Handle(Offer(1, FlaskId(session)), 3);

        var sent = session.Handle(Goodbye, 4);

        Assert.Contains(InstanceNpcsPoe2.TradeClose(0, accepted: false), sent);
        Assert.Single(session.MainInventory);
    }

    [Fact]
    public void An_offered_item_is_saved_in_the_main_inventory_until_sold()
    {
        IReadOnlyList<SavedItem>? saved = null;
        var session = Selling(out _, onItems: i => saved = i);

        session.Handle(Offer(1, FlaskId(session)), 3);

        var flask = Assert.Single(saved!, s => s.TypeHash == LifeFlask.Hash);
        Assert.Equal(InstanceInventoriesPoe2.InventoryId(0), flask.InventoryId);
    }

    [Fact]
    public void A_click_on_an_offered_item_takes_it_back_and_the_quote_follows()
    {
        var session = Selling(out _);
        session.Handle(Offer(1, FlaskId(session)), 3);
        uint offered = Assert.Single(session.SaleOffer).Id;

        var sent = session.Handle(Move(offered, 0), 4);

        Assert.Equal(["00DE", "00DE", "00DE"], Ids(sent));
        Assert.Empty(session.SaleOffer);
        Assert.Single(session.MainInventory);
        Assert.Equal(0, session.SaleGold);
        // The vendor's gold stack leaves its offer.
        Assert.Equal(InstanceInventoriesPoe2.InventoryChange(InstanceNpcsPoe2.SaleTheirsId, 2, [1], [], InstanceNpcsPoe2.ShopManager), sent[2]);
    }

    [Fact]
    public void Nothing_is_offered_without_the_sell_window()
    {
        var session = Selling(out _);
        session.Handle(Answer(0), 3);

        Assert.Empty(session.Handle(Offer(1, FlaskId(session)), 4));
        Assert.Single(session.MainInventory);
    }

    [Theory]
    [InlineData("Metadata/NPC/Four_Act1/Una", "Una")]
    [InlineData("Metadata/NPC/Four_Act1/UnaHoodedOneInjured", "Una")]
    [InlineData("Metadata/NPC/Four_Act1/Renly", "Renly")]
    public void The_window_names_the_npc_by_its_type(string type, string name) => Assert.Equal(name, InstanceSessionPoe2.NpcName(type));
}
