using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The Buyback tab after a sale through the sell window (several items, Accept), against the quick sale's.</summary>
public class ShopPoe2TestsBuyback
{
    const uint Main = 1;
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Buy(uint item, byte x, byte y) =>
        Convert.FromHexString("00A9" + "00" + item.ToString("X8") + Main.ToString("X8") + x.ToString("X2") + y.ToString("X2") + "00" + "00" + "00");
    static byte[] QuickSell(uint item) => Convert.FromHexString("00AD" + "00" + item.ToString("X8") + "00");
    static byte[] Offer(uint item) => Convert.FromHexString("00D3" + "00" + Main.ToString("X8") + item.ToString("X8") + "0000" + "FFFF" + "3412");
    static byte[] TakeBack(uint item) => Convert.FromHexString("00D4" + "00" + item.ToString("X8") + "00000000" + "0000");
    static byte[] Accept(uint quote) => Convert.FromHexString("00D7" + "00" + quote.ToString("X8"));
    static byte[] Cancel => Convert.FromHexString("00D2" + "00" + "00000000" + "00");

    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 0xaabbccdd, 1, 1, 1, 1, ["Base", "Stack"], MaxStack: 100000);
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 10, "Scroll of Wisdom", 0x11111111, 1, 1, 1, 2,
        ["Base", "Usable", "Stack"], MaxStack: 40, Gold: 25);
    static readonly Poe2Items.ItemType Mace = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1", 30, "Wooden Club",
        0x33333333, 1, 3, 1, 4, ["Base", "Mods"], Weapon: new(6, 10, 1450, 11, 500), ClassName: "One Hand Mace", Gold: 400);
    static readonly Poe2Items.ItemType Shard = new("Metadata/Items/Currency/CurrencyUpgradeToMagicShard", 31, "Transmutation Shard",
        0x44444444, 1, 1, 1, 5, ["Base", "Stack"], MaxStack: 10);
    static readonly Dictionary<string, Poe2Items.ItemType> Types = new[] { Gold, Wisdom, Mace, Shard }.ToDictionary(t => t.Id);

    static readonly Poe2ModTable Mods = new([new Poe2ModTable.Mod("Str", 7, "Heavy", "Prefix", 1, 1, ["g"], [], [("default", 1)], Gold: (1000, 0))]);

    static SavedItem Club(byte x) => new(Main, x, 0, Mace.Hash, 1, ItemLevel: 9, Rarity: 1, Mods: [new SavedMod(7, [])]);
    static SavedItem Scrolls(byte x, int stack) => new(Main, x, 4, Wisdom.Hash, stack);

    // In the camp before Una, with the buy window and its sale (21) or the Disenchant (22) open.
    static InstanceSessionPoe2 AtVendor(IReadOnlyList<SavedItem> items, int option = 21, Action<IReadOnlyList<SavedItem>, SavedProgress>? onTrade = null)
    {
        var una = new ServerObjectPoe2("Metadata/NPC/Four_Act1/Una", 210, 200,
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"], SharedStates: [1])
        {
            StateDefaults = [("visible", 1)],
            Talks = new Dictionary<int, NpcTalk> { [21] = new(21, "BuyItems"), [22] = new(22, "SellItems") },
        };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10,
            itemTypes: Types, serverObjects: [una], quests: Poe2Quests.Empty, area: Poe2Areas.ById("G1_town"), gold: 100, items: items, mods: Mods)
        { SaleWithShop = true, OnTrade = onTrade };
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        session.Handle(Option(option), 2);
        return session;
    }

    static uint IdOf(InstanceSessionPoe2 session, Poe2Items.ItemType type) => session.MainInventory.First(e => e.Item.TypeHash == type.Hash).Id;

    // Offers the items and accepts the quote shown last (its revision: one change per message to the vendor's offer).
    static IReadOnlyList<byte[]> SellAll(InstanceSessionPoe2 session)
    {
        uint quote = 0;
        foreach (uint id in session.MainInventory.Select(e => e.Id).ToList()) quote = Revision(session.Handle(Offer(id), 3)[^1]);
        return session.Handle(Accept(quote), 4);
    }

    // S→C 0xde: u16 id, u8 route, u8 manager, u32 inventory, u32 revision.
    static uint Revision(byte[] change) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(change.AsSpan(8));

    [Fact]
    public void One_item_of_a_two_item_sale_is_bought_back_as_it_was_at_its_own_price()
    {
        var session = AtVendor([Club(0), Scrolls(3, 12)]);
        var club = session.MainInventory.First(e => e.Item.TypeHash == Mace.Hash).Item;
        int clubPrice = Poe2Shops.SellPrice(club, Mace, Mods), scrollPrice = Poe2Shops.SellPrice(Poe2Items.Create(Wisdom, 12), Wisdom, Mods);
        Assert.True(clubPrice != scrollPrice);

        var sent = SellAll(session);

        Assert.Equal(100u + (uint)(clubPrice + scrollPrice), session.Gold);
        Assert.Equal([(Mace.Hash, clubPrice), (Wisdom.Hash, scrollPrice)], session.Buyback.Select(s => (s.Item.TypeHash, s.Gold)));
        Assert.Contains(sent, m => m[1] == InstanceInventoriesPoe2.InventoryChangeId
            && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(4)) == InstanceNpcsPoe2.BuybackTabId);
        uint line = session.ShopItems.Max();   // newest first: the scrolls, then the club

        Assert.NotEmpty(session.Handle(Buy(line, 5, 1), 5));

        var back = Assert.Single(session.MainInventory);
        Assert.Equal(club.Payload(), back.Item.Payload());
        Assert.Equal(7, Assert.Single(back.Item.Mods).Hash);
        Assert.Equal(100u + (uint)scrollPrice, session.Gold);
        Assert.Equal(Wisdom.Hash, Assert.Single(session.Buyback).Item.TypeHash);
    }

    [Fact]
    public void A_stack_sold_in_the_window_comes_back_whole()
    {
        var session = AtVendor([Scrolls(0, 12)]);
        SellAll(session);

        session.Handle(Buy(session.ShopItems.Max(), 0, 0), 5);

        Assert.Equal(12, (int)Assert.Single(session.MainInventory).Item.StackSize);
        Assert.Equal(100u, session.Gold);
        Assert.Empty(session.Buyback);
    }

    [Fact]
    public void Both_sale_routes_leave_the_same_buyback_list()
    {
        var window = AtVendor([Club(0), Scrolls(3, 12)]);
        SellAll(window);
        var quick = AtVendor([Club(0), Scrolls(3, 12)]);
        foreach (uint id in quick.MainInventory.Select(e => e.Id).ToList()) quick.Handle(QuickSell(id), 3);

        Assert.Equal(quick.Gold, window.Gold);
        Assert.Equal(quick.Buyback.Select(s => (s.Type, s.Gold, Convert.ToHexString(s.Item.Payload()))),
            window.Buyback.Select(s => (s.Type, s.Gold, Convert.ToHexString(s.Item.Payload()))));
    }

    [Fact]
    public void A_sale_past_the_limit_keeps_its_latest_items()
    {
        int count = InstanceSessionPoe2.BuybackLimit + 3;
        var session = AtVendor([.. Enumerable.Range(0, count).Select(i => new SavedItem(Main, (byte)(i % 12), (byte)(i / 12), Wisdom.Hash, i + 1))]);

        SellAll(session);

        Assert.Equal(Enumerable.Range(4, InstanceSessionPoe2.BuybackLimit), session.Buyback.Select(s => (int)s.Item.StackSize));
    }

    [Fact]
    public void An_item_taken_out_of_the_offer_or_a_cancelled_sale_leaves_nothing_to_buy_back()
    {
        var session = AtVendor([Club(0), Scrolls(3, 12)]);
        session.Handle(Offer(IdOf(session, Mace)), 3);
        session.Handle(TakeBack(session.SaleOffer.Single().Id), 3);
        SellAllOf(session, Wisdom);
        Assert.Equal(Wisdom.Hash, Assert.Single(session.Buyback).Item.TypeHash);

        session.Handle(Offer(IdOf(session, Mace)), 5);
        session.Handle(Cancel, 6);

        Assert.Equal(Wisdom.Hash, Assert.Single(session.Buyback).Item.TypeHash);
        Assert.Equal(Mace.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
    }

    static void SellAllOf(InstanceSessionPoe2 session, Poe2Items.ItemType type)
    {
        uint quote = Revision(session.Handle(Offer(IdOf(session, type)), 3)[^1]);
        session.Handle(Accept(quote), 4);
    }

    [Fact]
    public void A_disenchant_leaves_nothing_to_buy_back()
    {
        var session = AtVendor([Club(0)], option: 22);

        SellAll(session);

        Assert.Equal(Shard.Hash, Assert.Single(session.MainInventory).Item.TypeHash);
        Assert.Equal(100u, session.Gold);
        Assert.Empty(session.Buyback);
    }

    [Fact]
    public void The_sale_is_saved_once_without_the_sold_items()
    {
        var saves = new List<(IReadOnlyList<SavedItem> Items, SavedProgress Progress)>();
        var session = AtVendor([Club(0), Scrolls(3, 12)], onTrade: (i, p) => saves.Add((i, p)));

        SellAll(session);

        var (items, progress) = Assert.Single(saves);
        Assert.DoesNotContain(items, i => i.InventoryId == Main);
        Assert.Equal(session.Gold, progress.Gold);
    }
}
