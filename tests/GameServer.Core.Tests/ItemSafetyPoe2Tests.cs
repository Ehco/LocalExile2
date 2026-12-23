using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Replays inventory saves and the vendor's grid and quick-sale paths without client data.</summary>
[Collection(nameof(Poe2Uniques))]   // the unique tests set Poe2Uniques.Current
public class ItemSafetyPoe2Tests : IDisposable
{
    readonly Poe2Uniques _previous = Poe2Uniques.Current;
    public void Dispose() => Poe2Uniques.Current = _previous;

    const uint Main = 1, MainHand = 3, Tab = 0x800, GuildTab = 0x900;
    static readonly Poe2Items.ItemType Scroll = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Gold = new(Poe2Items.GoldCoin, 1943, "Gold", 0xaabbccdd, 1, 1, 1, 1,
        ["Base", "Stack"], MaxStack: 10000);
    static readonly Poe2Items.ItemType Flask = new(Poe2Items.LesserLifeFlask, 20, "Lesser Life Flask", 0x22222222, 1, 2, 1, 3,
        ["Base", "Quality", "Mods", "Flask", "Charges"], Flask: new(1, 50, 0, 30, 60, 10));
    static readonly Poe2Items.ItemType Bound = new("Test/Bound", 25, "Bound Item", 0x33333333, 1, 1, 1, 4, ["Base"], Unsellable: true);
    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, ClassName: "Wand", Stance: 2, Wieldable: 2, StartingClasses: [1], Tags: ["default", "wand", "onehand"]);
    const uint QuillWord = 1150629299;
    static readonly Poe2Uniques Catalogue = new([new("The Wicked Quill", QuillWord, Wand.Id, 47799, "Wand", 1, null, "weapon", null, false,
        [new("UniqueSpellDamageOnWeapon6", 15644, [new("spell_damage_+%", 60, 100)])])]);

    static byte[] Pick(uint inventory, uint id) => Convert.FromHexString($"002A00{inventory:X8}{id:X8}000000");
    static byte[] Place(uint inventory) => Convert.FromHexString($"002C00{inventory:X8}0000000000000000000000");

    static InstanceSessionPoe2 Enter(IEnumerable<SavedItem>? items = null, IEnumerable<SavedItem>? stash = null,
        Action<IReadOnlyList<SavedItem>, IReadOnlyList<SavedItem>>? onMove = null,
        Action<IReadOnlyList<SavedItem>>? onItems = null, ServerObjectPoe2? npc = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30),
            walkSpeed: 10, itemTypes: new[] { Scroll, Gold, Flask, Bound, Wand }.ToDictionary(t => t.Id),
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

    // The saved Wicked Quill: a base the server always knows, and a name only the unique catalogue does.
    static SavedItem Quill(uint inventory, byte x = 0, byte y = 0) => new(inventory, x, y, Wand.Hash, 1, ItemLevel: 30,
        Rarity: (byte)ItemRarity.Unique, RequiredLevel: 1, Mods: [new SavedMod(15644, [83])], Name: [QuillWord],
        Craft: new SavedCraft(Quality: 12, Corrupted: true, Sockets: [0]));

    static string Json(SavedItem item) => JsonSerializer.Serialize(item);

    static List<Poe2Inventory.Entry> Shown(InstanceSessionPoe2 session, uint inventory) =>
        [.. inventory switch { MainHand => session.Worn.Values.SelectMany(w => w), Tab => session.StashTab(0), GuildTab => session.GuildStashTab(0), _ => session.MainInventory }];

    static List<SavedItem> AllSaved(InstanceSessionPoe2 session) => [.. session.SavedItems, .. session.SavedStash, .. session.SavedGuildStash];

    static InstanceSessionPoe2 EnterWith(IEnumerable<SavedItem> saved)
    {
        var all = saved.ToList();
        var session = Enter(items: all.Where(i => i.InventoryId < Tab), stash: all.Where(i => i.InventoryId is >= Tab and < GuildTab));
        session.SetUpGuild(true, "Probe", new SavedGuild("Probe", "P"), all.Where(i => i.InventoryId >= GuildTab), null, null);
        return session;
    }

    [Theory]
    [InlineData(Main)]
    [InlineData(MainHand)]
    [InlineData(Tab)]
    [InlineData(GuildTab)]
    public void A_unique_missing_from_the_catalogue_stays_in_the_save_and_comes_back_once(uint inventory)
    {
        // In the bag, away from the first free cell, which the held scroll takes on the next entry.
        var quill = Quill(inventory, x: inventory == Main ? (byte)9 : (byte)0);
        var plain = new SavedItem(Main, 6, 0, Wand.Hash, 1, RequiredLevel: 1);
        Poe2Uniques.Current = Poe2Uniques.Empty;
        var without = EnterWith([quill, plain, new(Main, 3, 0, Scroll.Hash, 4)]);

        // The ordinary wand is there. The unique is not shown as one.
        var wand = Assert.Single(without.MainInventory, e => e.Item.TypeHash == Wand.Hash);
        Assert.Equal((6, ItemRarity.Normal), (wand.X, wand.Item.Rarity));
        if (inventory != Main) Assert.Empty(Shown(without, inventory));

        without.Handle(Pick(Main, without.MainInventory.Single(e => e.Item.TypeHash == Scroll.Hash).Id), 1);
        Assert.NotNull(without.Held);
        var saved = AllSaved(without);
        Assert.Equal(3, saved.Count);
        Assert.Equal(Json(quill), Json(Assert.Single(saved, i => i.Rarity == (byte)ItemRarity.Unique)));

        Poe2Uniques.Current = Catalogue;
        var again = EnterWith(saved);
        var item = Assert.Single(Shown(again, inventory), e => e.Item.Rarity == ItemRarity.Unique).Item;
        Assert.Equal([QuillWord], item.NameWords);
        Assert.Equal([83], Assert.Single(item.Mods).Values);
        Assert.Equal((12, true, 30), (item.Quality, item.Corrupted, item.ItemLevel));
        Assert.Equal(3, AllSaved(again).Count);
        Assert.Equal(Json(quill), Json(Assert.Single(AllSaved(again), i => i.Rarity == (byte)ItemRarity.Unique)));
        Assert.Equal(ItemRarity.Normal, Assert.Single(again.MainInventory, e => e.X == 6).Item.Rarity);
    }

    [Fact]
    public void A_unique_whose_cell_was_used_meanwhile_comes_back_in_a_free_one()
    {
        Poe2Uniques.Current = Poe2Uniques.Empty;
        var without = EnterWith([Quill(Main), new(Main, 3, 0, Scroll.Hash, 4)]);
        without.Handle(Pick(Main, Assert.Single(without.MainInventory).Id), 1);
        without.Handle(Place(Main), 2);
        Assert.Equal((0, 0), (Assert.Single(without.MainInventory).X, without.MainInventory[0].Y));

        Poe2Uniques.Current = Catalogue;
        var again = EnterWith(AllSaved(without));
        Assert.Equal(2, again.MainInventory.Count);
        var back = Assert.Single(again.MainInventory, e => e.Item.Rarity == ItemRarity.Unique);
        Assert.Equal(Json(Quill(Main, back.X, back.Y)), Json(Assert.Single(again.SavedItems, i => i.Rarity == (byte)ItemRarity.Unique)));
        Assert.Contains(again.MainInventory, e => (e.X, e.Y, e.Item.StackSize) == (0, 0, 4));
    }
}
