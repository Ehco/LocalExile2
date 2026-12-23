using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>What a vendor pays for a gem: its level's and its quality's price (a support its own price) × 0.11, the same in the
/// sell window, on a quick sale and in the Buyback tab.</summary>
public class ShopPoe2TestsGems
{
    static readonly byte[] Accept = Convert.FromHexString("00D70000000001"), SellHeld = Convert.FromHexString("00AE00");
    static byte[] Offer(uint item) => Convert.FromHexString($"00D30000000001{item:X8}0000FFFF3412");
    static byte[] Ctrl(uint item) => Convert.FromHexString($"00AD00{item:X8}00");
    static byte[] PickUp(uint item) => Convert.FromHexString($"002A0000000001{item:X8}000000");

    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 0xaabbccdd, 1, 1, 1, 1, ["Base", "Stack"], MaxStack: 100000);
    static readonly Poe2Items.ItemType Club = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1", 30, "Wooden Club",
        0x33333333, 2, 4, 1, 4, ["Base", "Mods", "Quality"], ClassName: "One Hand Mace", Gold: 400);
    static readonly Poe2Items.ItemType Wisdom = new(Poe2Shops.ScrollOfWisdom, 10, "Scroll of Wisdom", 0x11111111, 1, 1, 1, 2,
        ["Base", "Usable", "Stack"], MaxStack: 40, Gold: 25);
    static Poe2Items.ItemType GemType(string name, uint hash, int? gold = null, bool unsellable = false) =>
        new($"Metadata/Items/Gems/{name}", (int)hash, name, hash, 1, 1, 1, 7, ["Base", "SkillGem", "Quality"], Gold: gold, Unsellable: unsellable);

    // A skill gem on the regular experience table, one on a table of its own, a spirit gem, a support, and one of which the gem
    // table has no row.
    static readonly Poe2Items.ItemType Skill = GemType("Skill", 501), Own = GemType("Own", 502), Spirit = GemType("Spirit", 503),
        Support = GemType("Support", 504), Unknown = GemType("Unknown", 505, gold: 700), Bound = GemType("Bound", 506, unsellable: true);
    static readonly Dictionary<string, Poe2Items.ItemType> Types =
        new[] { Gold, Wisdom, Club, Skill, Own, Spirit, Support, Unknown, Bound }.ToDictionary(t => t.Id);

    static Poe2Gems.Gem Gem(Poe2Items.ItemType type, string kind, int gemType, IReadOnlyList<int>? experience = null) =>
        new(type.Id, type.Row, type.Name, type.Hash, type.Row, type.Row, 1, kind, 1, 0, 0, 0, new Poe2Gems.Effect(type.Row, type.Name, 1, null, null),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, []))], GemType: gemType, Experience: experience);
    static readonly Poe2Gems Table = new([Gem(Skill, Poe2Gems.SkillKind, 0), Gem(Own, Poe2Gems.SkillKind, 0, [0, 10, 20]), Gem(Spirit, Poe2Gems.SpiritKind, 2),
        Gem(Support, Poe2Gems.SupportKind, 1), Gem(Bound, Poe2Gems.SkillKind, 0)], []);

    static SavedItem Saved(string name, int value, int quality) => new(InstanceInventoriesPoe2.InventoryId(0), 0, 0,
        Types.Values.Single(t => t.Name == name).Hash, 1, GemExperience: value, Craft: quality > 0 ? new SavedCraft((byte)quality) : null);

    // In the camp before Una with one item and her buy and sell windows open.
    static InstanceSessionPoe2 Selling(SavedItem item)
    {
        var una = new ServerObjectPoe2("Metadata/NPC/Four_Act1/Una", 210, 200,
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"], SharedStates: [1])
        {
            StateDefaults = [("visible", 1)], Talks = new Dictionary<int, NpcTalk> { [21] = new(21, "BuyItems") },
        };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10, itemTypes: Types,
            serverObjects: [una], quests: Poe2Quests.Empty, area: Poe2Areas.ById("G1_town"), gold: 50_000, items: [item], gemTable: Table) { SaleWithShop = true };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        session.Handle(Convert.FromHexString("01A5002000C2660400FF0800001001000000D2000000C8"), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        session.Handle(Convert.FromHexString("00A10015"), 2);
        Assert.NotEmpty(session.ShopItems);
        return session;
    }

    // GemExperience: a support's level, the experience of any other gem.
    [Theory]
    [InlineData("Skill", 0, 0, 1)]                              // level 1: 11
    [InlineData("Skill", 767, 0, 1)]                            // just short of level 2
    [InlineData("Skill", 768, 0, 17)]                           // level 2: 161
    [InlineData("Skill", 243700, 0, 43)]                        // level 5: 391
    [InlineData("Skill", 243700, 10, 403)]                      // and 3276 for its quality
    [InlineData("Skill", 243700, 20, 1124)]                     // and 9828
    [InlineData("Skill", 2044364605, 0, 1512)]                  // level 20: 13750
    [InlineData("Skill", int.MaxValue, 0, 1512)]
    [InlineData("Own", 20, 0, 26)]                              // level 3 on its own table: 237
    [InlineData("Spirit", 9702, 0, 26)]
    [InlineData("Support", 1, 0, 25)]                           // 228 at any level and quality
    [InlineData("Support", 3, 20, 25)]
    [InlineData("Unknown", 243700, 10, 77)]                     // no gem row: the base's own cost, 700
    [InlineData("Wooden Club", 0, 10, 48)]                      // ordinary equipment: 400 and 10 %
    public void Every_sale_pays_the_same_price_and_the_buyback_asks_it(string name, int value, int quality, int price)
    {
        foreach (string route in new[] { "quick", "held", "window" })
        {
            var session = Selling(Saved(name, value, quality));
            var item = Assert.Single(session.MainInventory);
            Assert.Equal((value, (byte)quality), (item.Item.GemExperience, item.Item.Quality));

            session.Handle(Offer(item.Id), 3);
            Assert.Equal(price, session.SaleGold);              // what the window shows
            if (route == "window") session.Handle(Accept, 4);
            else
            {
                session = Selling(Saved(name, value, quality));
                uint id = Assert.Single(session.MainInventory).Id;
                if (route == "held") session.Handle(PickUp(id), 5);
                session.Handle(route == "held" ? SellHeld : Ctrl(id), 6);
            }
            Assert.Equal((50_000u + (uint)price, 0), (session.Gold, session.MainInventory.Count));
            if (route == "window") continue;                    // what its window sold is not in the Buyback tab
            Assert.Equal(price, Assert.Single(session.Buyback).Gold);

            session.Handle(Ctrl(session.ShopItems.Max()), 7);
            Assert.Equal(50_000u, session.Gold);
            var back = Assert.Single(session.MainInventory).Item;
            Assert.Equal((item.Item.TypeHash, value, (byte)quality), (back.TypeHash, back.GemExperience, back.Quality));
        }
    }

    [Fact]
    public void A_gem_that_cannot_be_sold_is_still_refused()
    {
        var session = Selling(Saved("Bound", 243700, 20));
        uint id = Assert.Single(session.MainInventory).Id;
        Assert.Empty(session.Handle(Offer(id), 3));
        Assert.Empty(session.Handle(Ctrl(id), 4));
        Assert.Equal((50_000u, 0, id), (session.Gold, session.SaleGold, Assert.Single(session.MainInventory).Id));
    }

    [Fact]
    public void A_gem_s_level_is_read_back_from_its_item()
    {
        foreach (var gem in Table.Gems)
            for (int level = 1; level <= (gem.Experience?.Count ?? 20); level++)
                Assert.Equal(level, gem.ItemLevel(gem.ItemExperience(level)));
    }
}
