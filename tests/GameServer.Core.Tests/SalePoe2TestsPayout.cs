using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Currency paid into a full backpack: what the stacks there still take needs no cell. The disenchant's shards and
/// the local buyer's price are paid whole or not at all.</summary>
public class SalePoe2TestsPayout
{
    const uint Main = 1, Tab = 0x804;
    const int Cells = 12 * 5;
    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/Ring1", 1586, "Iron Ring", 0x5555, 1, 1, 1, 6000, ["Base", "Mods"]);
    static readonly Poe2Items.ItemType Filler = new("Metadata/Items/Test/Filler", 1, "Filler", 0x6666, 1, 1, 1, 1, ["Base"]);
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom", 0x1111,
        1, 1, 1, 2, ["Base", "Usable", "Stack"], MaxStack: 40);
    static readonly Poe2Items.ItemType Transmute = new("Metadata/Items/Currency/CurrencyUpgradeToMagic", 13, "Orb of Transmutation", 0x2222,
        1, 1, 1, 3, ["Base", "Usable", "Stack"], MaxStack: 40);
    static readonly Poe2Items.ItemType MagicShard = new("Metadata/Items/Currency/CurrencyUpgradeToMagicShard", 30, "Transmutation Shard", 0x3333,
        1, 1, 1, 4, ["Base", "Stack"], MaxStack: 10);
    static readonly Poe2Items.ItemType RareShard = new("Metadata/Items/Currency/CurrencyUpgradeMagicToRareShard", 31, "Regal Shard", 0x4444,
        1, 1, 1, 5, ["Base", "Stack"], MaxStack: 10);
    static readonly Dictionary<string, Poe2Items.ItemType> Types =
        new[] { Ring, Filler, Wisdom, Transmute, MagicShard, RareShard }.ToDictionary(t => t.Id);
    static readonly Poe2ModTable Mods = new([.. Enumerable.Range(1, 6).Select(k =>
        new Poe2ModTable.Mod($"X{k}", (ushort)k, "x", k % 2 == 0 ? "Suffix" : "Prefix", 1, 1, [$"g{k}"], [], [("default", 1)]))]);

    // These items row by row from the first cell, the rest of the backpack filled up.
    static List<SavedItem> FullBackpack(params SavedItem[] items) =>
        [.. Enumerable.Range(0, Cells).Select(k => (k < items.Length ? items[k] : new(Main, 0, 0, Filler.Hash, 1))
            with { X = (byte)(k % 12), Y = (byte)(k / 12) })];

    static SavedItem Stack(Poe2Items.ItemType type, int count) => new(Main, 0, 0, type.Hash, (ushort)count);

    static int Count(InstanceSessionPoe2 session, Poe2Items.ItemType type) =>
        session.MainInventory.Where(e => e.Item.TypeHash == type.Hash).Sum(e => e.Item.StackSize);

    static byte[] Hex(string hex) => Convert.FromHexString(hex);

    // ---- The disenchant --------------------------------------------------------------------------------------------

    sealed class Disenchant
    {
        public readonly InstanceSessionPoe2 Session;
        public int Saves;
        uint _shown;
        double _now = 2;

        // A magic and a rare ring offered; two scrolls split off a stack took the cells they left.
        public Disenchant(int magicShards, int rareShards, int rareMods)
        {
            var una = new ServerObjectPoe2("Metadata/NPC/Four_Act1/Una", 210, 200,
                ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"], SharedStates: [1])
            {
                StateDefaults = [("visible", 1)], Talks = new Dictionary<int, NpcTalk> { [22] = new(22, "SellItems") },
            };
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10, itemTypes: Types,
                serverObjects: [una], quests: Poe2Quests.Empty, area: Poe2Areas.ById("G1_town"), mods: Mods, onItems: _ => Saves++,
                items: FullBackpack(
                    new(Main, 0, 0, Ring.Hash, 1, Rarity: 1, Mods: [new(1, [])]),
                    new(Main, 0, 0, Ring.Hash, 1, Rarity: 2, Mods: [.. Enumerable.Range(1, rareMods).Select(k => new SavedMod((ushort)k, []))]),
                    Stack(MagicShard, magicShards), Stack(RareShard, rareShards), Stack(Wisdom, 5)));
            Session.Handle(Hex("009A003533F5D53A64F181"), 0);
            Session.Handle(Hex("01A5002000C2660400FF0800001001000000D2000000C8"), 0);
            Session.Handle(InstanceCombatPoe2Tests.Release, 0);
            Session.Tick(1);
            Session.Handle(Hex("00A10016"), _now);
            Assert.True(Session.Disenchanting);
            for (int k = 0; k < 2; k++)
            {
                uint ring = Session.MainInventory.First(e => e.Item.TypeHash == Ring.Hash).Id;
                var quote = Send($"00D300{Main:X8}{ring:X8}0000FFFF3412").Last(m => m[0] == 0 && m[1] == 0xde && m[3] == InstanceNpcsPoe2.ShopManager);
                _shown = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(quote.AsSpan(8));
            }
            for (int x = 0; x < 2; x++)
            {
                HoldScroll();
                Send($"002C00{Main:X8}{x:X8}00000000000000");
            }
            Assert.Null(Session.Held);
            Assert.Equal((2, Cells), (Session.SaleOffer.Count, Session.MainInventory.Count));
        }

        public IReadOnlyList<byte[]> Send(string hex) => Session.Handle(Hex(hex), ++_now);

        // One scroll of the largest stack onto the cursor.
        void HoldScroll() => Hold(Session.MainInventory.Where(e => e.Item.TypeHash == Wisdom.Hash).MaxBy(e => e.Item.StackSize)!.Id);
        public void Hold(uint item) => Send($"009900{Main:X8}{item:X8}00000001000000");

        public IReadOnlyList<byte[]> Accept() => Send($"00D700{_shown:X8}");
        public (int Magic, int Rare) Shards => (Count(Session, MagicShard), Count(Session, RareShard));
    }

    [Theory]
    [InlineData(9, 9, 1, 1)]
    [InlineData(1, 8, 6, 2)]    // six modifiers: two shards
    public void Shards_that_the_stacks_take_are_paid_into_a_full_backpack(int magic, int rare, int rareMods, int given)
    {
        var sale = new Disenchant(magic, rare, rareMods);
        int saves = sale.Saves;

        sale.Accept();

        Assert.Equal((magic + 1, rare + given), sale.Shards);
        Assert.Empty(sale.Session.SaleOffer);
        Assert.Equal(Cells, sale.Session.MainInventory.Count);
        Assert.DoesNotContain(sale.Session.SavedItems, s => s.TypeHash == Ring.Hash);
        Assert.Equal(saves + 1, sale.Saves);
    }

    [Theory]
    [InlineData(10, 9, 1, 1)]
    [InlineData(9, 10, 1, 1)]
    [InlineData(9, 9, 6, 2)]    // one of the two shards has room
    public void One_shard_without_room_leaves_the_offer_and_every_stack_as_they_were(int magic, int rare, int rareMods, int given)
    {
        var sale = new Disenchant(magic, rare, rareMods);
        var (saves, offer, main) = (sale.Saves, sale.Session.SaleOffer.ToList(), sale.Session.MainInventory.ToList());

        Assert.Empty(sale.Accept());

        Assert.Equal(offer, sale.Session.SaleOffer);
        Assert.Equal(main, sale.Session.MainInventory);
        Assert.Equal((saves, (magic, rare)), (sale.Saves, sale.Shards));

        // One free cell is enough for what the stacks do not take.
        sale.Hold(sale.Session.MainInventory.First(e => e.Item.TypeHash == Wisdom.Hash && e.Item.StackSize == 1).Id);
        sale.Accept();
        Assert.Equal((magic + 1, rare + given), sale.Shards);
        Assert.Empty(sale.Session.SaleOffer);
    }

    // ---- The local buyer ----------------------------------------------------------------------------------------------

    static InstanceSessionPoe2 Listing(List<SavedItem> backpack, params string[] prices)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: Types,
            items: backpack, stash: [.. prices.Select((p, k) => new SavedItem(Tab, (byte)k, 0, Ring.Hash, 1, Note: p))],
            stashTabs: [new(InstanceStashPoe2.TradeStash, "M")]) { MerchantSales = false };
        session.Handle(Hex("009A003533F5D53A64F181"), 0);
        Assert.Equal((Cells, prices.Length), (session.MainInventory.Count, session.StashTab(4).Count));
        return session;
    }

    static void SellNow(InstanceSessionPoe2 session) =>
        session.Handle(new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr("/merchant sell").U8(0).ToArray(), 1);

    [Theory]
    [InlineData("~b/o 5 wisdom", true)]
    [InlineData("~b/o 7 wisdom", true)]                 // 5 on one stack, 2 on the other
    [InlineData("~b/o 8 wisdom", false)]
    [InlineData("~b/o 1 transmute", false)]             // no stack of it
    [InlineData("~b/o 2147483647 wisdom", false)]
    public void A_listed_item_sells_into_a_full_backpack_when_the_stacks_take_its_price(string price, bool sold)
    {
        var session = Listing(FullBackpack(Stack(Wisdom, 35), Stack(Wisdom, 38)), price);
        var (listed, main) = (session.StashTab(4).ToList(), session.MainInventory.ToList());

        SellNow(session);

        if (sold)
        {
            Assert.Empty(session.StashTab(4));
            Assert.Equal(73 + int.Parse(price.Split(' ')[1]), Count(session, Wisdom));
            Assert.Equal(Cells, session.MainInventory.Count);
            Assert.Single(session.MerchantLedger.Sales);
            return;
        }
        Assert.Equal(listed, session.StashTab(4));
        Assert.Equal(main, session.MainInventory);
        Assert.Empty(session.MerchantLedger.Sales);
    }

    [Fact]
    public void Each_sale_leaves_the_next_only_the_room_that_is_left()
    {
        var session = Listing(FullBackpack(Stack(Wisdom, 35), Stack(Transmute, 39)),
            "~b/o 3 wisdom", "~b/o 3 wisdom", "~b/o 1 transmute", "~b/o 2 wisdom", "~b/o 1 transmute");

        SellNow(session);

        Assert.Equal((40, 40), (Count(session, Wisdom), Count(session, Transmute)));
        Assert.Equal(["~b/o 3 wisdom", "~b/o 1 transmute"], session.StashTab(4).Select(e => e.Item.Note));
        Assert.Equal(3, session.MerchantLedger.Sales.Count);
    }

    // ---- The plan -----------------------------------------------------------------------------------------------------

    [Fact]
    public void The_room_check_agrees_with_adding_the_payout_and_changes_nothing()
    {
        var random = new Random(4);
        // Type hash, size, stack size: two currencies, one that does not stack and one of 2 x 2 cells.
        (uint Hash, byte W, byte H, int Max)[] types = [(1, 1, 1, 10), (2, 1, 1, 3), (3, 1, 1, 1), (4, 2, 2, 5)];
        int fits = 0, onStacksOnly = 0;
        const int rounds = 4000;
        for (int round = 0; round < rounds; round++)
        {
            var inventory = new Poe2Inventory(1, 5, 4);
            for (int k = random.Next(30); k > 0; k--)
            {
                var (hash, w, h, max) = types[random.Next(types.Length)];
                inventory.Restore(Of(hash, random.Next(1, max + 1)), w, h, (byte)random.Next(5), (byte)random.Next(4));
            }
            var payout = types.Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next())
                .Select(t => (t.Hash, t.W, t.H, t.Max, Count: random.Next(1, 2 * t.Max + 2))).ToList();
            var (items, revision) = (inventory.Items.ToList(), inventory.Revision);

            bool planned = inventory.CanAdd(payout);

            Assert.Equal(items, inventory.Items);
            Assert.Equal(revision, inventory.Revision);
            bool added = true;
            foreach (var (hash, w, h, max, count) in payout)
                for (int left = count; left > 0; left -= max)
                    added &= inventory.Add(Of(hash, Math.Min(left, max)), w, h, max) is not null;
            Assert.Equal(added, planned);
            if (!planned || payout.Count == 0) continue;
            fits++;
            if (inventory.Items.Count == items.Count) onStacksOnly++;
        }
        Assert.InRange(fits, rounds / 10, rounds * 9 / 10);   // both answers are common
        Assert.True(onStacksOnly > 50);

        static Item Of(uint hash, int count) => Poe2Items.Create(Wisdom with { Hash = hash }, count);
    }

    [Fact]
    public void A_stack_over_its_types_size_takes_nothing_and_costs_nothing()
    {
        var inventory = new Poe2Inventory(1, 2, 1);
        inventory.Restore(Poe2Items.Create(Wisdom) with { StackSize = 45 }, 1, 1, 0, 0);
        Assert.True(inventory.CanAdd([(Wisdom.Hash, 1, 1, 40, 40)]));
        Assert.False(inventory.CanAdd([(Wisdom.Hash, 1, 1, 40, 41)]));
    }

    [Fact]
    public void Two_amounts_of_one_currency_share_the_same_room()
    {
        var inventory = new Poe2Inventory(1, 1, 1);
        inventory.Add(Poe2Items.Create(Wisdom, 35), 1, 1, 40);
        Assert.True(inventory.CanAdd([Amount(3), Amount(2)]));
        Assert.False(inventory.CanAdd([Amount(3), Amount(4)]));

        static (uint, byte, byte, int, int) Amount(int count) => (Wisdom.Hash, Wisdom.Width, Wisdom.Height, Wisdom.MaxStack, count);
    }
}
