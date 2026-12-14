using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Replays inventory saves and the vendor's grid and quick-sale paths without client data.</summary>
public class ItemSafetyPoe2Tests
{
    const uint Main = 1, Tab = 0x800;
    static readonly Poe2Items.ItemType Scroll = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 0xaabbccdd, 1, 1, 1, 1,
        ["Base", "Stack"], MaxStack: 10000);
    static readonly Poe2Items.ItemType Flask = new(Poe2Items.LesserLifeFlask, 20, "Lesser Life Flask", 0x22222222, 1, 2, 1, 3,
        ["Base", "Quality", "Mods", "Flask", "Charges"], Flask: new(1, 50, 0, 30, 60, 10));
    static readonly Poe2Items.ItemType Bound = new("Test/Bound", 25, "Bound Item", 0x33333333, 1, 1, 1, 4, ["Base"], Unsellable: true);

    static byte[] Pick(uint inventory, uint id) => Convert.FromHexString($"002A00{inventory:X8}{id:X8}000000");
    static byte[] Place(uint inventory) => Convert.FromHexString($"002C00{inventory:X8}0000000000000000000000");

    static InstanceSessionPoe2 Enter(IEnumerable<SavedItem>? items = null, IEnumerable<SavedItem>? stash = null,
        Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>>? onMove = null,
        Action<IReadOnlyList<SavedItem>>? onItems = null, ServerObjectPoe2? npc = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30),
            walkSpeed: 10, itemTypes: new[] { Scroll, Gold, Flask, Bound }.ToDictionary(t => t.Id),
            items: items, stash: stash, onStashMove: onMove, onItems: onItems, serverObjects: npc is null ? [] : [npc],
            quests: Poe2Quests.Empty, area: Poe2Areas.ById("G1_town"), gold: 85);
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }

    [Fact]
    public void An_equipped_flask_keeps_its_quality_when_refilled_on_entry()
    {
        var saved = new SavedItem(InstanceFlasksPoe2.FlaskInventoryId, 0, 0, Flask.Hash, 1, Craft: new SavedCraft(Quality: 10));
        var session = Enter(items: [saved]);
        var flask = Assert.Single(session.Flasks).Item;
        Assert.Equal(60, flask.Charges);
        Assert.Equal(saved, Assert.Single(session.SavedItems));
    }

    [Fact]
    public void An_oversized_currency_stack_survives_a_missing_layout_and_reloads_at_its_tab_limit()
    {
        var layouts = new Poe2StashLayouts([new(3, "CurrencyStash", 53, 4)], [],
            new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.Slot>> { [3] = [new(14, Scroll.Id, Scroll.Id, 1, 1)] },
            tabStacks: new Dictionary<string, int> { [Scroll.Id] = 5000 });
        var saved = new SavedItem(Tab + 4, 14, 0, Scroll.Hash, 120);
        InstanceSessionPoe2 Restore(IReadOnlyList<SavedItem> stash, Poe2StashLayouts? layout) =>
            new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30),
                itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Scroll.Id] = Scroll },
                stashTabs: [new(3, "Currency")], stashLayouts: layout, stash: stash);

        var missing = Restore([saved], null);
        Assert.Empty(missing.StashTab(4));
        Assert.Equal(saved, Assert.Single(missing.SavedStash));
        var again = Restore(missing.SavedStash, layouts);
        Assert.Equal(120, (int)Assert.Single(again.StashTab(4)).Item.StackSize);
        Assert.Equal(saved, Assert.Single(again.SavedStash));
    }

    [Fact]
    public void A_stash_withdrawal_keeps_unknown_entries_off_the_grid_and_in_the_save()
    {
        var unknown = new SavedItem(Tab, 2, 1, 0xdead, 7, Rarity: 2, Mods: [new SavedMod(1, [15])]);
        IReadOnlyList<SavedItem>? written = null;
        var session = Enter(stash: [new(Tab, 0, 0, Scroll.Hash, 1), unknown], onMove: (_, s) => written = s);
        var scroll = Assert.Single(session.StashTab(0));
        session.Handle(Pick(Tab, scroll.Id), 0);
        Assert.Empty(session.StashTab(0));
        Assert.Equal(unknown, Assert.Single(written!));
    }

    [Fact]
    public void An_overflow_stack_returns_when_a_stash_cell_becomes_free()
    {
        var full = Enumerable.Range(0, 4 * 144).Select(i =>
            new SavedItem(Tab + (uint)(i / 144), (byte)(i % 12), (byte)(i / 12 % 12), Scroll.Hash, 40));
        var extra = new SavedItem(Tab, 0, 0, Scroll.Hash, 7);
        IReadOnlyList<SavedItem>? written = null;
        var session = Enter(stash: full.Append(extra), onMove: (_, s) => written = s);
        session.Handle(Pick(Tab, session.StashTab(0)[0].Id), 0);
        Assert.Contains(extra, written!);
        var again = Enter(stash: written);
        Assert.Contains(again.StashTab(0), e => e.Item.StackSize == 7);
        Assert.Equal(4 * 144, again.SavedStash.Count);
    }

    [Fact]
    public void A_stash_pickup_survives_reconnect_with_a_full_bag_and_can_be_put_back()
    {
        var full = Enumerable.Range(0, 60).Select(i => new SavedItem(Main, (byte)(i % 12), (byte)(i / 12), Scroll.Hash, 40));
        var stack = new SavedItem(Tab, 0, 0, Scroll.Hash, 4);
        var moves = new List<(IReadOnlyList<SavedItem> Items, IReadOnlyList<SavedItem> Stash)>();
        var first = Enter(items: full, stash: [stack], onMove: (i, s) => moves.Add((i, s)));
        first.Handle(Pick(Tab, Assert.Single(first.StashTab(0)).Id), 0);
        var saved = Assert.Single(moves);
        Assert.Empty(saved.Stash);
        var again = Enter(saved.Items, saved.Stash, (i, s) => moves.Add((i, s)));
        Assert.Equal(2404, again.SavedItems.Sum(s => s.Stack));
        Assert.Equal(4, (int)again.Held!.Item.StackSize);
        again.Handle(Place(Tab), 1);
        Assert.Null(again.Held);
        Assert.Equal(stack, Assert.Single(moves[^1].Stash));
        Assert.Equal(2400, moves[^1].Items.Sum(s => s.Stack));
    }

    [Fact]
    public void A_character_save_preserves_unknown_and_unplaced_items_after_a_move()
    {
        var full = Enumerable.Range(0, 60).Select(i => new SavedItem(Main, (byte)(i % 12), (byte)(i / 12), Scroll.Hash, 40));
        var extra = new SavedItem(Main, 0, 0, Scroll.Hash, 7);
        var unknown = new SavedItem(Main, 1, 0, 0xdead, 1);
        IReadOnlyList<SavedItem>? written = null;
        var session = Enter(items: full.Append(extra).Append(unknown), onItems: i => written = i);
        session.Handle(Pick(Main, session.MainInventory[0].Id), 0);
        Assert.Contains(unknown, written!);
        Assert.Contains(extra, written!);
    }

    static InstanceSessionPoe2 AtUna(Poe2Items.ItemType type, int option)
    {
        var una = new ServerObjectPoe2("Metadata/NPC/Four_Act1/Una", 210, 200,
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"],
            SharedStates: [1])
        {
            StateDefaults = [("visible", 1)],
            Talks = new Dictionary<int, NpcTalk> { [21] = new(21, "BuyItems"), [22] = new(22, "SellItems") },
        };
        var session = Enter(items: [new(Main, 0, 0, type.Hash, 1)], npc: una);
        session.Handle(Convert.FromHexString("01A5002000C2660400FF0800001001000000D2000000C8"), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        session.Handle(Convert.FromHexString($"00A100{option:X2}"), 2);
        return session;
    }

    [Fact]
    public void A_normal_flask_dragged_to_disenchant_is_still_held_after_accept()
    {
        var session = AtUna(Flask, 22);
        Assert.True(session.Disenchanting);
        session.Handle(Pick(Main, Assert.Single(session.MainInventory).Id), 3);
        session.Handle(Place(InstanceNpcsPoe2.SaleMineId), 4);
        session.Handle(Convert.FromHexString("00D70000000001"), 5);
        Assert.Equal(Flask.Hash, Assert.Single(session.SavedItems).TypeHash);
        Assert.Equal(Flask.Hash, session.Held!.Item.TypeHash);
        Assert.Empty(session.SaleOffer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Zero_value_items_cannot_be_sold_even_by_quick_sale(bool held)
    {
        var session = AtUna(Bound, 21);
        Assert.NotEmpty(session.ShopItems);
        var id = Assert.Single(session.MainInventory).Id;
        if (held) session.Handle(Pick(Main, id), 3);
        session.Handle(Convert.FromHexString(held ? "00AE00" : $"00AD00{id:X8}00"), 4);
        Assert.Equal(Bound.Hash, Assert.Single(session.SavedItems).TypeHash);
        Assert.Empty(session.Buyback);
        Assert.Equal(85u, session.Gold);
    }
}
