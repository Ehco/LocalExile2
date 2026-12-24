using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Accept (C→S 0xd7) names the revision of the vendor's offer the player saw. A sale only goes through at the one
/// shown last; a late one gets the offer again. In the sell window for gold and in the Disenchant for shards.</summary>
public class SalePoe2TestsRevision
{
    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 0xaabbccdd, 1, 1, 1, 1, ["Base", "Stack"], MaxStack: 10000);
    static readonly Poe2Items.ItemType Flask = new(Poe2Items.LesserLifeFlask, 20, "Lesser Life Flask", 0x22222222, 1, 2, 1, 3,
        ["Base", "Mods", "Flask", "Charges", "Quality"], Flask: new(1, 50, 0, 30, 60, 10));
    static readonly Poe2Items.ItemType Shard = new("Metadata/Items/Currency/CurrencyUpgradeToMagicShard", 30, "Transmutation Shard",
        0x33333333, 1, 1, 1, 4, ["Base", "Stack"], MaxStack: 10);
    static readonly Poe2Items.ItemType Bauble = new(Poe2Crafting.GlassblowersBauble, 40, "Glassblower's Bauble", 0x44444444, 1, 1, 1, 5,
        ["Base", "Usable", "Stack"], MaxStack: 20);
    const uint StartGold = 85;

    sealed class Sale
    {
        public readonly InstanceSessionPoe2 Session;
        public int Saves;
        readonly bool _disenchant;
        readonly uint _mine;   // the id of "Your Offer"
        double _now = 2;

        // Before Una with three magic flasks and a Glassblower's Bauble, in "Buy or Sell items" or "Disenchant Items".
        public Sale(bool disenchant)
        {
            _disenchant = disenchant;
            var una = new ServerObjectPoe2("Metadata/NPC/Four_Act1/Una", 210, 200,
                ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"], SharedStates: [1])
            {
                StateDefaults = [("visible", 1)],
                Talks = new Dictionary<int, NpcTalk> { [21] = new(21, "BuyItems"), [22] = new(22, "SellItems") },
            };
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10,
                itemTypes: new[] { Gold, Flask, Shard, Bauble }.ToDictionary(t => t.Id), serverObjects: [una], quests: Poe2Quests.Empty,
                area: Poe2Areas.ById("G1_town"), gold: StartGold, onItems: _ => Saves++,
                items: [.. Enumerable.Range(0, 3).Select(x => new SavedItem(InstanceInventoriesPoe2.InventoryId(0), (byte)x, 0, Flask.Hash, 1,
                    Rarity: 1, Mods: [new SavedMod(1, [])])), new(InstanceInventoriesPoe2.InventoryId(0), 5, 0, Bauble.Hash, 1)],
                mods: new Poe2ModTable([new Poe2ModTable.Mod("X", 1, "x", "Prefix", 1, 1, ["g"], [], [("default", 1)])])) { SaleWithShop = true };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            Session.Handle(Convert.FromHexString("01A5002000C2660400FF0800001001000000D2000000C8"), 0);
            Session.Handle(InstanceCombatPoe2Tests.Release, 0);
            Session.Tick(1);
            var open = Session.Handle([0, 0xa1, 0, (byte)(disenchant ? 22 : 21)], _now).Single(m => m[0] == 0 && m[1] == 0xd9);
            _mine = U32(open, 7);
            Assert.Equal(disenchant, Session.Disenchanting);
        }

        IReadOnlyList<byte[]> Send(string hex) => Session.Handle(Convert.FromHexString(hex), ++_now);

        // Each returns the revision of the vendor's offer the client has after it: that of the last 0xde for that inventory.
        public uint Offer() => Shown(Send($"00D30000000001{Session.MainInventory[0].Id:X8}0000FFFF3412"));
        public uint TakeBack() => Shown(Send($"00D400{Session.SaleOffer[0].Id:X8}000000000000"));

        public IReadOnlyList<byte[]> Accept(uint revision) => Send($"00D700{revision:X8}");
        public IReadOnlyList<byte[]> Answer(byte answer) => Send($"00D20000000000{answer:X2}");

        // The bauble on the first offered flask: the item changes, the vendor's offer is not sent again.
        public void ImproveOffered()
        {
            uint bauble = Session.MainInventory.Single(e => e.Item.TypeHash == Bauble.Hash).Id;
            var sent = Send($"008F0000000001{bauble:X8}{_mine:X8}{Session.SaleOffer[0].Id:X8}");
            Assert.Equal(2, sent.Count);
            Assert.Contains(Session.SaleOffer, e => e.Item.Quality > 0);
        }

        public uint Shown(IEnumerable<byte[]> sent)
        {
            var last = sent.Last(m => m[0] == 0 && m[1] == 0xde && m[3] == InstanceNpcsPoe2.ShopManager);
            Assert.Equal(1u, U32(last, 4) % 2);   // the vendor's offer has the odd id
            return U32(last, 8);
        }

        static uint U32(byte[] m, int at) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(at));

        // What the player has of what the vendor pays: gold, or shards.
        public int Paid => _disenchant ? Session.MainInventory.Where(e => e.Item.TypeHash == Shard.Hash).Sum(e => e.Item.StackSize)
            : (int)(Session.Gold - StartGold);

        public int Flasks => Session.MainInventory.Count(e => e.Item.TypeHash == Flask.Hash);

        // An Accept that sells nothing: the same items are offered, and the vendor's offer comes again with a new revision.
        public uint RefusedAccept(uint revision)
        {
            var (offer, main, saves, paid) = (Session.SaleOffer.ToList(), Session.MainInventory.ToList(), Saves, Paid);
            var sent = Accept(revision);
            Assert.Equal(offer, Session.SaleOffer);
            Assert.Equal(main, Session.MainInventory);
            Assert.Equal((saves, paid), (Saves, Paid));
            Assert.All(sent, m => Assert.Equal((0, 0xde, InstanceNpcsPoe2.ShopManager), (m[0], m[1], m[3])));
            uint shown = Shown(sent);
            Assert.NotEqual(revision, shown);
            return shown;
        }

        public void PaysOnce(uint revision, int each, int count)
        {
            Accept(revision);
            Assert.Equal(each * count, Paid);
            Assert.Empty(Session.SaleOffer);
            Assert.Empty(Accept(revision));
            Assert.Equal(each * count, Paid);
        }
    }

    // What one flask brings: its gold, or a shard.
    static int Each(Sale sale, bool disenchant) => disenchant ? 1 : sale.Session.SaleGold;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_confirmation_of_the_offer_shown_pays_once(bool disenchant)
    {
        var sale = new Sale(disenchant);
        sale.Offer();
        int each = Each(sale, disenchant);
        Assert.True(each > 0);
        uint shown = sale.Offer();

        sale.PaysOnce(shown, each, 2);
        Assert.Equal(1, sale.Flasks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_confirmation_from_before_an_item_was_added_sells_nothing(bool disenchant)
    {
        var sale = new Sale(disenchant);
        uint first = sale.Offer();
        int each = Each(sale, disenchant);
        sale.Offer();

        uint again = sale.RefusedAccept(first);
        Assert.Equal(2, sale.Session.SaleOffer.Count);

        sale.PaysOnce(again, each, 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_confirmation_from_before_an_item_was_taken_back_sells_nothing(bool disenchant)
    {
        var sale = new Sale(disenchant);
        sale.Offer();
        int each = Each(sale, disenchant);
        uint both = sale.Offer();
        sale.TakeBack();

        uint again = sale.RefusedAccept(both);
        Assert.Equal((1, 2), (sale.Session.SaleOffer.Count, sale.Flasks));

        sale.PaysOnce(again, each, 1);
        Assert.Equal(2, sale.Flasks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_same_items_offered_again_need_a_new_confirmation(bool disenchant)
    {
        var sale = new Sale(disenchant);
        uint first = sale.Offer();
        int each = Each(sale, disenchant);
        sale.TakeBack();
        Assert.Empty(sale.Accept(first));   // nothing is offered
        uint second = sale.Offer();
        Assert.NotEqual(first, second);

        sale.RefusedAccept(first);
        sale.RefusedAccept(second + 100);   // never shown
        sale.PaysOnce(sale.RefusedAccept(second), each, 1);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void An_offered_item_changed_since_the_offer_was_shown_is_offered_again_first(bool disenchant, bool answer)
    {
        var sale = new Sale(disenchant);
        uint shown = sale.Offer();
        sale.ImproveOffered();

        uint again;
        if (answer)
        {
            again = sale.Shown(sale.Answer(1));
            Assert.Equal((1, 0), (sale.Session.SaleOffer.Count, sale.Paid));
        }
        else again = sale.RefusedAccept(shown);

        sale.PaysOnce(again, Each(sale, disenchant), 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_trade_answer_has_no_revision_and_sells_the_current_offer(bool disenchant)
    {
        var sale = new Sale(disenchant);
        sale.Offer();
        int each = Each(sale, disenchant);
        sale.Offer();

        sale.Answer(1);

        Assert.Equal(each * 2, sale.Paid);
        Assert.Empty(sale.Session.SaleOffer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_after_a_late_confirmation_gives_every_item_back(bool disenchant)
    {
        var sale = new Sale(disenchant);
        uint first = sale.Offer();
        sale.Offer();
        sale.RefusedAccept(first);

        sale.Answer(0);

        Assert.Equal((3, 0), (sale.Flasks, sale.Paid));
    }
}
