using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Buying a shop bundle on build 26744644 (PORTING-POE2.md, wave 56, "Bundles"; static, not yet seen live): one
/// 0x140 naming the bundle, one 0x141; every cosmetic part owned and saved, the other parts through IPoe2ShopPartGrants.</summary>
public class MtxBundlesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly Poe2Microtransactions.Mtx Helmet = new("TheStonefistHelmet", 7001, 2218630026, "The Stonefist Helmet");
    static readonly Poe2Microtransactions.Mtx Boots = new("TheStonefistBoots", 7002, 3529343488, "The Stonefist Boots");
    static readonly Poe2Microtransactions.Mtx Rain = new("GuildTransmutedPeddlersRain", 7673, 3485038435, "Transmuted Peddler's Rain Hideout Decoration");
    static readonly Poe2Microtransactions Table = new([Helmet, Boots, Rain]);

    static readonly Poe2ShopBundles.Bundle Armour = new("TheStonefistArmourBundle", "The Stonefist Armour Bundle", 200, false,
        [new(Helmet.Id, 1, Helmet.Hash), new(Boots.Id, 1, Boots.Hash)]);
    static readonly Poe2ShopBundles.Bundle Hoarder = new("CurrencyHoardersBundle", "Currency Hoarder's Bundle", 530, false,
        [new("CurrencyTab", 1, 0), new(Helmet.Id, 1, Helmet.Hash)]);
    // A part whose catalogue id is not MtxTypes' id: found by its itemHash.
    static readonly Poe2ShopBundles.Bundle ByHash = new("RainBundle", "Rain Bundle", 80, false, [new("TransmutedPeddlersRain", 1, Rain.Hash)]);
    static readonly Poe2ShopBundles.Bundle GuildBundle = new("GuildStashBundle", "Guild Stash Bundle", 120, true, [new("GuildTheStonefistHelmet", 1, Helmet.Hash)]);
    static readonly Poe2ShopBundles Bundles = new([Armour, Hoarder, ByHash, GuildBundle]);

    static byte[] Purchase(string item, uint price, bool guild = false) =>
        new LoginWriter().U16(InstanceShopPoe2.PurchaseId).U8(0).WStr(item).WStr("").U32(price).U8((byte)(guild ? 1 : 0)).ToArray();

    sealed class Grants(bool yes) : IPoe2ShopPartGrants
    {
        public List<(string Id, int Quantity)> Asked { get; } = [];
        public List<(string Id, int Quantity)> Granted { get; } = [];
        public bool CanGrant(string itemId, int quantity) { Asked.Add((itemId, quantity)); return yes; }
        public void Grant(string itemId, int quantity) => Granted.Add((itemId, quantity));
    }

    sealed record Shop(InstanceSessionPoe2 Session, List<(uint Points, IReadOnlyList<uint> Owned)> Saved, List<string> Log);

    static Shop InWorld(uint points, IEnumerable<uint>? owned = null, Poe2ShopBundles? bundles = null, IPoe2ShopPartGrants? grants = null,
        bool sendLists = false)
    {
        var saved = new List<(uint Points, IReadOnlyList<uint> Owned)>();
        var log = new List<string>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10)
        {
            SendOwnedLists = sendLists, ShopPartGrants = grants, ShopLog = log.Add,
        };
        session.SetUpShop(points, owned, Table, (p, o) => saved.Add((p, o)));
        session.SetUpShopBundles(bundles ?? Bundles);
        session.Handle(AreaGenerated, 0);
        return new(session, saved, log);
    }

    static uint BalanceOf(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceShopPoe2.BalanceId, r.U16());
        Assert.Equal(0, r.U8());
        return r.U32();
    }

    static ushort ResultOf(byte[] m)
    {
        Assert.Equal(5, m.Length);
        var r = new LoginReader(m);
        Assert.Equal(InstanceShopPoe2.PurchaseResultId, r.U16());
        Assert.Equal(0, r.U8());
        return r.U16();
    }

    [Fact]
    public void A_bundle_pays_its_price_once_and_owns_every_part()
    {
        var shop = InWorld(500);

        var answers = shop.Session.Handle(Purchase(Armour.Id, 200), 1);

        // The balance, then one result for the one 0x140 (the cart then moves on), last.
        Assert.Equal(2, answers.Count);
        Assert.Equal(InstanceShopPoe2.Success, ResultOf(answers[^1]));
        Assert.Equal(300u, BalanceOf(answers[0]));
        Assert.Equal(new[] { Helmet.Hash, Boots.Hash }.Order(), shop.Session.OwnedMicrotransactions);
        var (points, owned) = Assert.Single(shop.Saved);
        Assert.Equal(300u, points);
        Assert.Equal(shop.Session.OwnedMicrotransactions, owned);
    }

    [Fact]
    public void With_the_owned_lists_on_a_bundle_sends_them_before_the_balance_and_the_result()
    {
        var shop = InWorld(500, sendLists: true);

        var answers = shop.Session.Handle(Purchase(Armour.Id, 200), 1);

        // The 0x141 handler refreshes the shop page's Equip button from the records: they go first (InstanceShopPoe2.Completed).
        Assert.Equal(4, answers.Count);
        Assert.Equal(InstanceShopPoe2.OwnedId, answers[0][0] << 8 | answers[0][1]);
        Assert.Equal(InstanceShopPoe2.OwnedId, answers[1][0] << 8 | answers[1][1]);
        Assert.Equal(InstanceShopPoe2.BalanceId, answers[2][0] << 8 | answers[2][1]);
        Assert.Equal(InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.Success), answers[3]);
    }

    [Fact]
    public void A_partly_owned_bundle_owns_the_rest_at_the_price_the_client_sent()
    {
        var shop = InWorld(500, owned: [Helmet.Hash]);

        var answers = shop.Session.Handle(Purchase(Armour.Id, 200), 1);

        Assert.Equal(InstanceShopPoe2.Success, ResultOf(answers[^1]));
        Assert.Equal(300u, shop.Session.ShopPoints);
        Assert.Equal(new[] { Helmet.Hash, Boots.Hash }.Order(), shop.Session.OwnedMicrotransactions);
        Assert.Contains(shop.Log, l => l.Contains("1 cosmetics owned (TheStonefistBoots), 1 already owned"));
    }

    [Fact]
    public void A_bundle_whose_parts_are_all_owned_is_refused_as_already_owned()
    {
        var shop = InWorld(500, owned: [Helmet.Hash, Boots.Hash]);

        Assert.Equal(InstanceShopPoe2.AlreadyOwned, ResultOf(Assert.Single(shop.Session.Handle(Purchase(Armour.Id, 200), 1))));
        Assert.Equal(500u, shop.Session.ShopPoints);
        Assert.Empty(shop.Saved);
    }

    [Theory]
    [InlineData(199u, false, InstanceShopPoe2.NotEnoughPoints)]
    [InlineData(500u, true, InstanceShopPoe2.NotEnoughPoints)]
    public void A_bundle_over_the_balance_or_a_guild_bundle_is_refused(uint points, bool guild, ushort code)
    {
        var shop = InWorld(points);

        var item = guild ? GuildBundle : Armour;
        Assert.Equal(code, ResultOf(Assert.Single(shop.Session.Handle(Purchase(item.Id, item.Cost, guild), 1))));
        Assert.Equal(points, shop.Session.ShopPoints);
        Assert.Empty(shop.Session.OwnedMicrotransactions);
        Assert.Empty(shop.Saved);
    }

    [Fact]
    public void A_bundle_with_a_stash_tab_is_refused_whole_until_something_grants_it()
    {
        var shop = InWorld(1000);

        Assert.Equal(InstanceShopPoe2.DoesNotExist, ResultOf(Assert.Single(shop.Session.Handle(Purchase(Hoarder.Id, 530), 1))));

        // Nothing paid, not even the cosmetic part granted; the log names the part.
        Assert.Equal(1000u, shop.Session.ShopPoints);
        Assert.Empty(shop.Session.OwnedMicrotransactions);
        Assert.Empty(shop.Saved);
        Assert.Contains(shop.Log, l => l.Contains("CurrencyTab x1") && l.Contains("IPoe2ShopPartGrants"));
    }

    [Fact]
    public void The_part_grants_are_asked_first_and_granted_after_the_points_are_paid()
    {
        var yes = new Grants(true);
        var shop = InWorld(1000, grants: yes);

        Assert.Equal(InstanceShopPoe2.Success, ResultOf(shop.Session.Handle(Purchase(Hoarder.Id, 530), 1)[^1]));
        Assert.Equal([("CurrencyTab", 1)], yes.Asked);
        Assert.Equal([("CurrencyTab", 1)], yes.Granted);
        Assert.Equal(470u, shop.Session.ShopPoints);
        Assert.Equal([Helmet.Hash], shop.Session.OwnedMicrotransactions);

        // A part granted anew is reason enough to buy even when every cosmetic is owned.
        Assert.Equal(InstanceShopPoe2.Success, ResultOf(shop.Session.Handle(Purchase(Hoarder.Id, 300), 2)[^1]));
        Assert.Equal(170u, shop.Session.ShopPoints);

        var no = new Grants(false);
        var refused = InWorld(1000, grants: no);
        Assert.Equal(InstanceShopPoe2.DoesNotExist, ResultOf(Assert.Single(refused.Session.Handle(Purchase(Hoarder.Id, 530), 1))));
        Assert.Empty(no.Granted);
        Assert.Equal(1000u, refused.Session.ShopPoints);
    }

    [Fact]
    public void A_part_is_found_by_its_hash_when_its_id_is_not_the_mtx_id()
    {
        var shop = InWorld(100);

        Assert.Equal(InstanceShopPoe2.Success, ResultOf(shop.Session.Handle(Purchase(ByHash.Id, 80), 1)[^1]));
        Assert.Equal([Rain.Hash], shop.Session.OwnedMicrotransactions);
    }

    [Fact]
    public void Without_the_bundles_a_bundle_is_refused_and_single_items_are_unchanged()
    {
        var shop = InWorld(500, bundles: Poe2ShopBundles.Empty);

        Assert.Equal(InstanceShopPoe2.DoesNotExist, ResultOf(Assert.Single(shop.Session.Handle(Purchase(Armour.Id, 200), 1))));
        Assert.Equal(InstanceShopPoe2.Success, ResultOf(shop.Session.Handle(Purchase(Helmet.Id, 150), 2)[^1]));
        Assert.Equal(350u, shop.Session.ShopPoints);
    }

    [Fact]
    public void The_bundles_load_from_their_file()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mtx-bundles-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            [
             {"id":"StashTabBundle","name":"Stash Tab Bundle","cost":150,"guild":false,"parts":[{"id":"StashTab","quantity":6,"hash":0}]},
             {"id":"TheStonefistArmourBundle","name":"The Stonefist Armour Bundle","cost":200,"guild":false,"parts":[{"id":"TheStonefistHelmet","quantity":1,"hash":2218630026}]}
            ]
            """);
        try
        {
            var loaded = Poe2ShopBundles.Load(path);
            Assert.Equal(2, loaded.Count);
            var tabs = loaded.Find("StashTabBundle")!;
            Assert.Equal(("Stash Tab Bundle", 150u, false), (tabs.Name, tabs.Cost, tabs.Guild));
            Assert.Equal([new Poe2ShopBundles.Part("StashTab", 6, 0)], tabs.Parts);
            Assert.Equal(Helmet.Hash, loaded.Find("TheStonefistArmourBundle")!.Parts.Single().Hash);
            Assert.Null(loaded.Find("StashTab"));
        }
        finally { File.Delete(path); }
        Assert.Same(Poe2ShopBundles.Empty, Poe2ShopBundles.Load(path));
    }
}
