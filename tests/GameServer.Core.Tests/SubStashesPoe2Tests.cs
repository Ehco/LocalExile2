using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The special stash tabs (PORTING-POE2.md, "Special stash tabs: sub-stashes and stack limits"; static, not
/// seen live): the Map and Unique tabs' sub-stashes (tab records with flag 0x20 and a u64 key, inventories whose 0xdf
/// carries the key, S→C 0xe8 for a request), what each takes and where, Ctrl + click into and out of them; the slotted
/// tabs' CurrencyTab_StackSize stacks and the split of a big stack on its way out (C→S 0x99's count, Ctrl + click).</summary>
[Collection(nameof(Poe2Uniques))]   // the unique test sets Poe2Uniques.Current, as ItemBasesPoe2Tests does
public partial class SubStashesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Tab4 = 0x804;
    const ushort FirstBought = 4;   // the first bought tab's list index (after the four free tabs)

    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Tier1 = new("Metadata/Items/Maps/MapKeyTier1", 801, "Waystone (Tier 1)", 0x1001, 1, 1, 58, 500, ["Base"]);
    static readonly Poe2Items.ItemType Tier2 = new("Metadata/Items/Maps/MapKeyTier2", 802, "Waystone (Tier 2)", 0x1002, 1, 1, 66, 501, ["Base"]);
    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, ClassName: "Wand", Stance: 2, Wieldable: 2, StartingClasses: [1], Tags: ["default", "wand", "onehand"]);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
        { [Wisdom.Id] = Wisdom, [Tier1.Id] = Tier1, [Tier2.Id] = Tier2, [Wand.Id] = Wand };

    // The Wicked Quill (data/poe2/uniques.json): its Words HASH32 and art; a Wand (UniqueStashTypes row 5).
    const uint QuillWord = 1150629299;
    const ushort QuillArt = 47799;
    static readonly Poe2Uniques Quill = new([new("The Wicked Quill", QuillWord, Wand.Id, QuillArt, "Wand", 1, null, "weapon", null, false,
        [new("UniqueSpellDamageOnWeapon6", 15644, [new("spell_damage_+%", 60, 100)])])]);

    // The data's shape (scripts/re/poe2/stash_layouts.py): two Map tab tiers, three unique categories (Claw disabled), the
    // Quill's cell at x 4 of the Wand category, Wisdom's slot of a Currency tab and its CurrencyTab_StackSize.
    static Poe2StashLayouts Layouts() => new(
        [new(0, "NormalStash", 12, 12), new(3, "CurrencyStash", 53, 4), new(4, "UniqueStash", 146, 4), new(5, "MapStash", 12, 8)],
        [("MapTab", 5), ("UniqueTab", 4), ("CurrencyTab", 3), ("MerchantTab", InstanceStashPoe2.TradeStash)],
        new Dictionary<byte, IReadOnlyList<Poe2StashLayouts.Slot>> { [3] = [new(14, Wisdom.Id, Wisdom.Id, 1, 1)] },
        new Dictionary<byte, IReadOnlySet<string>> { [3] = new HashSet<string> { Wisdom.Id }, [5] = new HashSet<string> { Tier1.Id, Tier2.Id } },
        tabStacks: new Dictionary<string, int> { [Wisdom.Id] = 5000 },
        mapTiers: [new(1, "I", "Map"), new(2, "II", "Map")],
        waystones: new Dictionary<string, int> { [Tier1.Id] = 1, [Tier2.Id] = 2 },
        uniqueTypes: [new(0, "Flask", "Flask", 1, 2, false), new(3, "Claw", "Claw", 2, 2, true), new(5, "Wand", "Wand", 1, 3, false)],
        uniqueSlots: [new(QuillWord, QuillArt, 5, 4, 0, 1, 3, false)]);

    sealed class Saves
    {
        public readonly List<IReadOnlyList<SavedItem>> Stash = [];
        public readonly List<IReadOnlyList<SavedStashTab>> Tabs = [];
    }

    static InstanceSessionPoe2 InWorld(Poe2StashLayouts layouts, uint points = 0, Saves? saves = null, IEnumerable<SavedStashTab>? bought = null,
        IEnumerable<SavedItem>? stash = null, IEnumerable<SavedItem>? items = null, IEnumerable<SavedStashFolder>? folders = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10, itemTypes: Types,
            items: items, stash: stash, onStashMove: saves is null ? null : (_, s) => saves.Stash.Add(s), stashFolders: folders,
            stashTabs: bought, onStashTabs: saves is null ? null : (t, _) => saves.Tabs.Add(t), stashLayouts: layouts);
        session.SetUpShop(points, null, new Poe2Microtransactions([]), null);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] Purchase(string item, uint price) =>
        new LoginWriter().U16(InstanceShopPoe2.PurchaseId).U8(0).WStr(item).WStr("").U32(price).U8(0).ToArray();

    static byte[] GridPickUp(uint inventory, uint item) => Convert.FromHexString("002A00" + inventory.ToString("X8") + item.ToString("X8") + "000000");

    static byte[] StackPickUp(uint inventory, uint item, uint count) =>
        Convert.FromHexString("009900" + inventory.ToString("X8") + item.ToString("X8") + count.ToString("X8") + "000000");

    static byte[] GridPlace(uint inventory, uint x, uint y) =>
        Convert.FromHexString("002C00" + inventory.ToString("X8") + x.ToString("X8") + y.ToString("X8") + "000000");

    static byte[] Deposit(ushort tab, uint item, ulong shown = 0) =>
        new LoginWriter().U16(InstanceStashPoe2.QuickDepositId).U8(0).U16(tab).U32(item).U8(0).U16(0).RawU64(shown).ToArray();

    static byte[] Withdraw(ushort tab, uint item, bool bulk = false) =>
        new LoginWriter().U16(InstanceStashPoe2.QuickWithdrawId).U8(0).U16(tab).U32(item).U8((byte)(bulk ? 0x80 : 0)).U16(0).ToArray();

    static byte[] Request(ushort tab) => new LoginWriter().U16(InstanceStashPoe2.RequestTabId).U8(0).U8(0).U16(tab).ToArray();

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    sealed record Record(uint Inventory, uint Colour, string Name, ushort Position, byte Flags, ushort Parent, byte Type, ulong? Key);

    // A tab list (0x14e) with the sub-stash records' u64 (flag 0x20), and the 0x10 / 0x40 extras the server never sends.
    static List<Record> ReadList(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceStashPoe2.TabListId, r.U16());
        r.U8(); r.U8();
        var list = new List<Record>();
        for (int i = 0, n = r.U16(); i < n; i++)
        {
            uint inventory = r.U32(), colour = r.U32();
            string name = r.WStr();
            r.Blob();
            ushort position = r.U16();
            byte flags = r.U8();
            r.U8();
            ushort parent = r.U16();
            r.U8(); r.U8(); r.U8();
            byte type = r.U8();
            ulong? key = (flags & 0x20) != 0 ? r.RawU64() : null;
            list.Add(new(inventory, colour, name, position, flags, parent, type, key));
        }
        Assert.False(r.Short);
        Assert.Equal(m.Length, r.Position);
        return list;
    }

    static readonly ulong[] MapKeys = [.. new[] { 1, 2 }.SelectMany(t => Enumerable.Range(0, 6).Select(p => Poe2StashLayouts.MapKey(t, p)))];

    [Fact]
    public void A_sub_stash_record_carries_its_key_after_the_type()
    {
        var plain = new InstanceStash.Tab(9, "3", 0x10403, 5, 1, 2, 3, Position: 9, Parent: 4, Loaded: true, U2c: 0xff638000);
        byte[] without = InstanceStash.WriteTab(new LoginWriter(), plain).ToArray();
        byte[] with = InstanceStash.WriteTab(new LoginWriter(), plain with { SubStash = 0x0201 }).ToArray();

        Assert.Equal(without.Length + 8, with.Length);
        int flags = without.Length - 8;   // the flags, then the loaded byte, u16 parent, R, G, B, type
        Assert.Equal(0x20, with[flags] & 0x20);
        Assert.Equal(0, without[flags] & 0x20);
        Assert.Equal(Convert.FromHexString("0102000000000000"), with[^8..]);   // raw, little-endian (0x141cf0030)
    }

    [Fact]
    public void A_sub_stash_inventory_carries_its_key_and_tab_loaded_is_0xe8()
    {
        var slot = new InstanceInventoriesPoe2.Slot(InstanceStashPoe2.TabRow, InstanceStashPoe2.TabKind, 12, 8, false, false);
        byte[] m = InstanceInventoriesPoe2.AddInventory(0x10403, slot, subStash: Poe2StashLayouts.MapKey(3, 2));

        Assert.Equal(InstanceInventoriesPoe2.AddSubStashInventoryLength, m.Length);
        Assert.Equal("00DF0000" + "00010403" + "111A0C08" + "08" + "0302000000000000" + "00", Convert.ToHexString(m));
        Assert.Equal("00E8000000110001040" + "3", Convert.ToHexString(InstanceStashPoe2.TabLoaded(0, 0x11, 0x10403)));
        Assert.Equal(0x10000u + 4 * 0x100 + 5, InstanceStashPoe2.SubStashInventoryId(4, 5));
    }

    [Fact]
    public void The_layouts_file_loads_the_tiers_uniques_and_tab_stacks()
    {
        string path = Path.Combine(Path.GetTempPath(), $"layouts-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"types": [{"row":4,"id":"UniqueStash","width":146,"height":4},{"row":5,"id":"MapStash","width":12,"height":8}],
             "shop": [{"id":"MapTab","type":5}], "slots": {}, "holds": {},
             "tabStacks": {"Metadata/Items/Currency/CurrencyIdentification": 5000, "Metadata/Items/Currency/HarvestSeedRed": 50000},
             "mapTiers": [{"tier":1,"text":"I","itemClass":"Map"},{"tier":2,"text":"II","itemClass":"Map"}],
             "waystones": {"Metadata/Items/Maps/MapKeyTier1": 1},
             "uniqueTypes": [{"row":0,"id":"Flask","name":"Flask","width":1,"height":2,"disabled":false},
                             {"row":3,"id":"Claw","name":"Claw","width":2,"height":2,"disabled":true}],
             "uniqueSlots": [{"word":1150629299,"visual":47799,"type":0,"x":4,"y":0,"width":1,"height":2,"alternate":false},
                             {"word":1150629299,"visual":12,"type":0,"x":5,"y":0,"width":1,"height":2,"alternate":true}]}
            """);
        try
        {
            var l = Poe2StashLayouts.Load(path);
            Assert.Equal(5000, l.TabStack(Wisdom.Id, 40));
            Assert.Equal(50000, l.TabStack("Metadata/Items/Currency/HarvestSeedRed", 1));
            Assert.Equal(20, l.TabStack("Metadata/Items/Currency/CurrencyWeaponQuality", 20));   // no CurrencyTab_StackSize
            Assert.Equal(1, l.WaystoneTier(Tier1.Id));
            Assert.Null(l.WaystoneTier(Wisdom.Id));
            Assert.Equal(12, l.SubStashKeys(5).Count);
            Assert.Equal([Poe2StashLayouts.UniqueKey(0)], l.SubStashKeys(4).Select(k => k.Key));   // Claw is disabled
            Assert.Equal((byte)4, l.UniqueSlotOf(QuillWord, QuillArt)!.X);
            Assert.Equal((byte)5, l.UniqueSlotOf(QuillWord, 12)!.X);          // the alternate art's own cell
            Assert.Equal((byte)4, l.UniqueSlotOf(QuillWord, 999)!.X);         // any other art: the word's first row
            l.SubStashesOn = false;
            l.TabStacksOn = false;
            Assert.Empty(l.SubStashKeys(5));
            Assert.Equal(40, l.TabStack(Wisdom.Id, 40));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Map_keys_hold_the_tier_in_the_low_byte_and_the_page_above_it()
    {
        // 0x140cfaf70 splits a record's u64: movzx edx, al (the tier); shr r8, 8 (the page).
        Assert.Equal(0x0310UL, Poe2StashLayouts.MapKey(16, 3));
        Assert.Equal(6UL, Poe2StashLayouts.UniqueKey(5));   // 0x140cf5510: the key − 1 is the UniqueStashTypes row
        Assert.Equal(6, Poe2StashLayouts.MapPages);
    }

    [Fact]
    public void A_bought_map_tab_sends_its_pages_and_lists_them_after_the_folders()
    {
        var saves = new Saves();
        var session = InWorld(Layouts(), 100, saves, folders: [new("F", [1])]);

        var sent = session.Handle(Purchase("MapTab", 50), 1);

        Assert.Equal([.. Enumerable.Repeat("00DF", 13), "014E", "014E", "014A", "0141"], Ids(sent));
        // The tab's own inventory, then a page per tier and page, each with its key (flag bit 3).
        for (int i = 0; i < 12; i++)
        {
            var page = sent[1 + i];
            Assert.Equal(InstanceInventoriesPoe2.AddSubStashInventoryLength, page.Length);
            Assert.Equal(InstanceStashPoe2.SubStashInventoryId(4, i), System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(page.AsSpan(4)));
            Assert.Equal(InstanceInventoriesPoe2.SubStashFlag, page[12]);
            Assert.Equal(MapKeys[i], System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(page.AsSpan(13)));
            Assert.Equal((12, 8), (page[10], page[11]));
        }
        // First the list without the folders and without the new tab (the folder rebuild, wave 57): no page record yet.
        Assert.DoesNotContain(ReadList(sent[13]), r => r.Key is not null);
        var list = ReadList(sent[14]);
        Assert.Equal(5 + 1 + 12, list.Count);                                  // four free tabs, the Map tab, the folder, the pages
        Assert.Equal(InstanceStashPoe2.Folder, list[5].Type);
        var pages = list.Skip(6).ToList();
        Assert.All(pages, p => Assert.Equal((FirstBought, (byte)5, (byte)0x20), (p.Parent, p.Type, (byte)(p.Flags & 0x20))));
        Assert.Equal(MapKeys, pages.Select(p => p.Key!.Value));
        Assert.Equal(["1", "2", "3", "4", "5", "6", "1", "2", "3", "4", "5", "6"], pages.Select(p => p.Name));
        Assert.All(pages, p => Assert.Equal(InstanceSessionPoe2.MapPageColour, p.Colour));
        Assert.Equal(Enumerable.Range(6, 12).Select(i => (ushort)i), pages.Select(p => p.Position));
        Assert.Equal((ushort)5, list[1].Parent);                                // the folder still at 5
        Assert.Equal(MapKeys, session.SubStashKeys(4));
    }

    [Fact]
    public void A_waystone_goes_on_a_page_of_its_tier_only_and_is_back_after_a_relog()
    {
        var saves = new Saves();
        var bought = new[] { new SavedStashTab(5, "Map") };
        var session = InWorld(Layouts(), saves: saves, bought: bought,
            items: [new(Main, 0, 0, Tier1.Hash, 1), new(Main, 1, 0, Tier2.Hash, 1), new(Main, 2, 0, Wisdom.Hash, 5)]);
        uint Id(Poe2Items.ItemType t) => session.MainInventory.Single(e => e.Item.TypeHash == t.Hash).Id;
        uint tier1Page2 = InstanceStashPoe2.SubStashInventoryId(4, 2), tier2Page0 = InstanceStashPoe2.SubStashInventoryId(4, 6);

        session.Handle(GridPickUp(Main, Id(Tier2)), 1);
        Assert.Empty(session.Handle(GridPlace(tier1Page2, 3, 4), 1));          // a tier 2 waystone on a tier 1 page
        Assert.Empty(session.Handle(GridPlace(Tab4, 3, 4), 1));                // the tab's own inventory takes nothing
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(tier2Page0, 3, 4), 1)));
        Assert.Contains(new SavedItem(tier2Page0, 3, 4, Tier2.Hash, 1), saves.Stash.Last());
        session.Handle(GridPickUp(Main, Id(Wisdom)), 1);
        Assert.Empty(session.Handle(GridPlace(tier1Page2, 0, 0), 1));          // currency is not a waystone

        var again = InWorld(Layouts(), bought: bought, stash: saves.Stash.Last());
        Assert.Equal(Tier2.Hash, Assert.Single(again.SubStashItems(4, Poe2StashLayouts.MapKey(2, 0))).Item.TypeHash);
        var enter = again.EnterWorld();
        var inventories = enter.Single(m => m.Length > 2 && m[1] == InstanceInventoriesPoe2.AddInventoryId);
        string hex = Convert.ToHexString(inventories);
        Assert.Contains(Convert.ToHexString(InstanceInventoriesPoe2.AddInventory(tier2Page0,
            InstanceStashTabsPoe2.Slot(Layouts(), 5), subStash: Poe2StashLayouts.MapKey(2, 0))), hex);
    }

    [Fact]
    public void Ctrl_click_puts_a_waystone_on_its_tier_and_takes_it_back()
    {
        var saves = new Saves();
        var session = InWorld(Layouts(), saves: saves, bought: [new(5, "Map")],
            items: [new(Main, 0, 0, Tier1.Hash, 1), new(Main, 1, 0, Tier2.Hash, 1), new(Main, 2, 0, Wisdom.Hash, 5)]);
        uint Id(Poe2Items.ItemType t) => session.MainInventory.Single(e => e.Item.TypeHash == t.Hash).Id;

        // The page shown (0x101's u64) when it is the waystone's tier, else the tier's first page with room.
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Deposit(FirstBought, Id(Tier2), Poe2StashLayouts.MapKey(2, 3)), 1)));
        Assert.Single(session.SubStashItems(4, Poe2StashLayouts.MapKey(2, 3)));
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Deposit(FirstBought, Id(Tier1), Poe2StashLayouts.MapKey(2, 3)), 1)));
        Assert.Single(session.SubStashItems(4, Poe2StashLayouts.MapKey(1, 0)));
        Assert.Empty(session.Handle(Deposit(FirstBought, Id(Wisdom)), 1));      // not a waystone
        Assert.Contains(new SavedItem(InstanceStashPoe2.SubStashInventoryId(4, 0), 0, 0, Tier1.Hash, 1), saves.Stash.Last());

        // Out by the tab's index: the item id names the page (each page counts its ids in its own range).
        uint t1 = session.SubStashItems(4, Poe2StashLayouts.MapKey(1, 0)).Single().Id;
        uint t2 = session.SubStashItems(4, Poe2StashLayouts.MapKey(2, 3)).Single().Id;
        Assert.NotEqual(t1, t2);
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Withdraw(FirstBought, t2), 1)));
        Assert.Empty(session.SubStashItems(4, Poe2StashLayouts.MapKey(2, 3)));
        // Out by the page's own record index: after the five tabs, the page records in order (tier 1 page 0 is the first).
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Withdraw(5, t1), 1)));
        Assert.Equal(3, session.MainInventory.Count);
    }

    [Fact]
    public void A_request_for_a_page_record_is_answered_with_0xe8()
    {
        var session = InWorld(Layouts(), bought: [new(5, "Map")]);

        var sent = session.Handle(Request(5 + 7), 1);                           // tier 2, page 1

        Assert.Equal(InstanceStashPoe2.TabLoaded(0, 12, InstanceStashPoe2.SubStashInventoryId(4, 7)), Assert.Single(sent));
        Assert.Empty(session.Handle(Request(2), 1));                            // a tab: loaded on entering, no answer
    }

    [Fact]
    public void A_unique_goes_to_its_own_cell_in_its_category()
    {
        var before = Poe2Uniques.Current;
        Poe2Uniques.Current = Quill;
        try
        {
            var saves = new Saves();
            var quill = new SavedItem(Main, 0, 0, Wand.Hash, 1, Rarity: (byte)ItemRarity.Unique, Name: [QuillWord],
                Mods: [new SavedMod(15644, [80])]);
            var session = InWorld(Layouts(), saves: saves, bought: [new(4, "Unique")], items: [quill]);
            Assert.Equal([Poe2StashLayouts.UniqueKey(0), Poe2StashLayouts.UniqueKey(5)], session.SubStashKeys(4));   // Claw is disabled
            uint flasks = InstanceStashPoe2.SubStashInventoryId(4, 0), wands = InstanceStashPoe2.SubStashInventoryId(4, 5);
            uint Quill() => session.MainInventory.Single().Id;

            session.Handle(GridPickUp(Main, Quill()), 1);
            Assert.Empty(session.Handle(GridPlace(flasks, 0, 0), 1));            // not a flask
            Assert.Equal(["00DE", "00DE"], Ids(session.Handle(GridPlace(wands, 40, 1), 1)));   // dropped anywhere: (4, 0)
            var there = Assert.Single(session.SubStashItems(4, Poe2StashLayouts.UniqueKey(5)));
            Assert.Equal((4, 0), (there.X, there.Y));
            Assert.Contains(saves.Stash.Last(), s => s.InventoryId == wands && s.X == 4 && s.Name is [QuillWord]);

            // Out with Ctrl + click (the category's record: the tab, the Flask page, then the Wand page), in again.
            Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Withdraw(5 + 1, there.Id), 1)));
            Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Deposit(FirstBought, Quill()), 1)));
            var back = session.SubStashItems(4, Poe2StashLayouts.UniqueKey(5)).Single();
            Assert.Equal((4, 0), (back.X, back.Y));
        }
        finally { Poe2Uniques.Current = before; }
    }

    [Fact]
    public void A_currency_slot_stacks_to_its_tab_size_and_a_big_stack_leaves_one_inventory_stack_at_a_time()
    {
        var saves = new Saves();
        var session = InWorld(Layouts(), saves: saves, bought: [new(3, "Currency")],
            items: [new(Main, 0, 0, Wisdom.Hash, 40), new(Main, 1, 0, Wisdom.Hash, 40), new(Main, 2, 0, Wisdom.Hash, 40)]);
        uint[] ids = [.. session.MainInventory.Select(e => e.Id)];

        // Ctrl + click: all three into Wisdom's slot (14, 0), past the item's own 40 (CurrencyTab_StackSize 5000).
        foreach (uint id in ids) Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Deposit(FirstBought, id), 1)));
        var slot = Assert.Single(session.StashTab(4));
        Assert.Equal((14, 0, 120), (slot.X, slot.Y, (int)slot.Item.StackSize));
        Assert.Empty(session.MainInventory);

        // A plain click on the slot sends 0x99 with one stack (0x140456dd0): 40 on the cursor, 80 stay.
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(StackPickUp(Tab4, slot.Id, 40), 1)));
        Assert.Equal(40, session.Held!.Item.StackSize);
        Assert.Equal(80, session.StashTab(4).Single().Item.StackSize);
        session.Handle(GridPlace(Tab4, 30, 2), 1);                              // back onto its slot, anywhere on the tab
        Assert.Equal(120, session.StashTab(4).Single().Item.StackSize);
        Assert.Null(session.Held);

        // Ctrl + left click: one stack of 40; Ctrl + right click: the rest, in stacks of 40.
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Withdraw(FirstBought, session.StashTab(4).Single().Id), 1)));
        Assert.Equal(80, session.StashTab(4).Single().Item.StackSize);
        Assert.Equal([40], session.MainInventory.Select(e => (int)e.Item.StackSize));
        Assert.Equal(3, session.Handle(Withdraw(FirstBought, session.StashTab(4).Single().Id, bulk: true), 1).Count);
        Assert.Empty(session.StashTab(4));
        Assert.Equal([40, 40, 40], session.MainInventory.Select(e => (int)e.Item.StackSize));
        Assert.DoesNotContain(saves.Stash.Last(), s => s.TypeHash == Wisdom.Hash);
    }

    [Fact]
    public void A_split_takes_the_count_chosen()
    {
        var session = InWorld(Layouts(), items: [new(Main, 0, 0, Wisdom.Hash, 30)]);

        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(StackPickUp(Main, session.MainInventory.Single().Id, 12), 1)));

        Assert.Equal(12, session.Held!.Item.StackSize);
        Assert.Equal(18, session.MainInventory.Single().Item.StackSize);
    }

    [Fact]
    public void With_the_switches_off_the_tabs_behave_as_before()
    {
        var layouts = Layouts();
        layouts.SubStashesOn = false;
        layouts.TabStacksOn = false;
        var session = InWorld(layouts, 100, bought: [new(3, "Currency")],
            items: [new(Main, 0, 0, Wisdom.Hash, 40), new(Main, 1, 0, Wisdom.Hash, 40), new(Main, 2, 0, Tier1.Hash, 1)]);
        uint[] ids = [.. session.MainInventory.Select(e => e.Id)];

        Assert.Equal(["00DF", "014E", "014A", "0141"], Ids(session.Handle(Purchase("MapTab", 50), 1)));   // no pages
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(Deposit(FirstBought, ids[0]), 1)));
        Assert.Empty(session.Handle(Deposit(FirstBought, ids[1]), 1));           // the slot holds the item's own 40
        Assert.Empty(session.Handle(Deposit(5, ids[2]), 1));                     // the Map tab takes nothing
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(StackPickUp(Main, ids[1], 12), 1)));
        Assert.Equal(40, session.Held!.Item.StackSize);                          // 0x99 takes the whole stack, as before
    }
}
