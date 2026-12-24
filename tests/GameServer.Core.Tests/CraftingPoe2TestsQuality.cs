using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class CraftingPoe2Tests
{
    static readonly Poe2Items.ItemType Whetstone = Orb("CurrencyWeaponQuality", 0x70000011);
    static readonly Poe2Items.ItemType Etcher = Orb("CurrencyMagicQuality", 0x70000012);

    [Theory]
    [InlineData("wand", false)]
    [InlineData("sceptre", false)]
    [InlineData("staff", false)]
    [InlineData("warstaff", true)]
    [InlineData("sword", true)]
    public void Weapon_quality_updates_one_wire_byte_and_survives_a_reload(string tag, bool martial)
    {
        var weapon = new Poe2Items.ItemType("Metadata/Items/Test/" + tag, 1, tag, 0xb00, 1, 3, 1, 1,
            martial ? ["Base", "Mods", "Wieldable", "Weapon", "Quality", "Sockets"]
                : ["Base", "Mods", "Wieldable", "Quality", "Sockets"], Tags: [tag]);
        var types = new[] { weapon, Whetstone, Etcher }.ToDictionary(t => t.Id);
        var (correct, wrong) = martial ? (Whetstone, Etcher) : (Etcher, Whetstone);
        var writes = new List<IReadOnlyList<SavedItem>>();
        InstanceSessionPoe2 Open(IReadOnlyList<SavedItem> items)
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58),
                itemTypes: types, items: items, onItems: writes.Add);
            session.Handle(AreaGenerated, 0);
            return session;
        }

        var session = Open([new(Main, 0, 0, Whetstone.Hash, 2), new(Main, 1, 0, Etcher.Hash, 2),
            new(Main, 2, 0, weapon.Hash, 1, ItemLevel: 90, Craft: new(Quality: 19))]);
        IReadOnlyList<byte[]> Apply(Poe2Items.ItemType currency) =>
            session.Handle(UseOn(Main, IdOf(session, currency), Main, IdOf(session, weapon)), 1);
        Item Current() => Assert.Single(session.MainInventory, e => e.Item.TypeHash == weapon.Hash).Item;
        var before = Current().Payload();
        Assert.Empty(Apply(wrong));
        Assert.Empty(writes);
        var reply = Apply(correct);
        Assert.Equal(["00DE", "00DE"], Ids(reply));
        var after = Current().Payload();
        Assert.Equal(19, before[^2]);   // Quality precedes the empty socket list.
        before[^2] = 20;
        Assert.Equal(before, after);
        Assert.True(reply[0].AsSpan()[..^1].EndsWith(after));
        var saved = Assert.Single(writes);
        Assert.Equal(2, Assert.Single(saved, s => s.TypeHash == wrong.Hash).Stack);
        Assert.Equal(1, Assert.Single(saved, s => s.TypeHash == correct.Hash).Stack);
        session = Open(saved);
        Assert.Equal(after, Current().Payload());
        Assert.Empty(Apply(correct));
        Assert.Single(writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_listed_item_cannot_supply_or_receive_quality_currency(bool listCurrency)
    {
        const uint trade = 0x804;
        var types = new Dictionary<string, Poe2Items.ItemType>(Types) { [Etcher.Id] = Etcher };
        var weapon = new SavedItem(Main, 2, 0, Wand.Hash, 1, ItemLevel: 30, Craft: new(Quality: 19));
        var currency = new SavedItem(Main, 0, 0, Etcher.Hash, 2);
        var listed = (listCurrency ? currency : weapon) with { InventoryId = trade, Note = "~b/o 3 wisdom" };
        int writes = 0;
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58),
            itemTypes: types, items: [listCurrency ? weapon : currency], stash: [listed],
            onStashMove: (_, _) => writes++, onItems: _ => writes++,
            stashTabs: [new(InstanceStashPoe2.TradeStash, "M")]) { MerchantSales = false };
        session.Handle(AreaGenerated, 0);
        var tab = Assert.Single(session.StashTab(4));
        var pack = Assert.Single(session.MainInventory);
        var use = listCurrency ? UseOn(trade, tab.Id, Main, pack.Id) : UseOn(Main, pack.Id, trade, tab.Id);
        Assert.Empty(session.Handle(use, 1));
        Assert.Equal(0, writes);
        Assert.Equal(tab, Assert.Single(session.StashTab(4)));
        Assert.Equal(pack, Assert.Single(session.MainInventory));
    }
}
