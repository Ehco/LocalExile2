using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Sockets whose saved item the loaded data does not know: the record stays in its socket through moves and saves,
/// and comes back once the data is complete again. Each case saves and loads through JSON, as Auth does.</summary>
[Collection(nameof(Poe2Uniques))]
public sealed class JewelSocketsPoe2TestsUnresolved : IDisposable
{
    const uint Main = 1, Hand = 3, MerchantTab = 0x804, EchoWord = 2584912558, JewelWord = 77;
    static readonly Poe2Items.ItemType Blade = new("Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSwordUnique3",
        2019, "Primordial Blade", 168880640, 2, 4, 90, 4959, ["Base", "LocalStats", "Mods", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 15, Stance: 6, Weapon: new(64, 119, 800, 16, 700), Attack: new(280, 240), Wieldable: 8, ClassName: "Two Hand Sword",
        Implicits: [new("SwordImplicitBejewelledDummyStat1", 28411, [new("dummy_display_stat_bejewelled_base", 1, 1)])], RuneSockets: 2);
    static readonly Poe2Items.ItemType Sword = Blade with { Id = "Sword", Hash = 1012345, Implicits = null, Gold = 100, Tags = ["twohand", "sword"] };
    static readonly Poe2Items.ItemType Ruby = new("Metadata/Items/Jewels/JewelStr", 624, "Ruby", 1074674360, 1, 1, 20, 51176,
        ["Base", "LocalStats", "Mods"], ItemClass: 42, ClassName: "Jewel");
    static readonly Poe2Items.ItemType Emerald = Ruby with { Id = "Metadata/Items/Jewels/JewelDex", Name = "Emerald", Hash = 1074674361 };
    static readonly Poe2Items.ItemType Rune = new("Rune", 3000, "Desert Rune", 123456, 1, 1, 1, 101, ["Base", "Stack", "SoulCore"], 10,
        Socketable: new(15, "Rune", true, [new("Martial Weapon", [], [new("local_minimum_added_fire_damage", 7), new("local_maximum_added_fire_damage", 11)])]));
    static Poe2Items.ItemType Stack(string id, uint hash) => new(id, (int)(hash & 0xffff), id, hash, 1, 1, 1, 1, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Vaal = Stack(Poe2Crafting.VaalOrb, 0x7001), Mirror = Stack(Poe2Crafting.MirrorOfKalandra, 0x7002),
        Chance = Stack(Poe2Crafting.OrbOfChance, 0x7003), Artificer = Stack(Poe2Crafting.ArtificersOrb, 0x7004),
        Whetstone = Stack(Poe2Crafting.BlacksmithsWhetstone, 0x7005), Shard = Stack(Poe2Benches.ArtificersShard, 0x7006),
        Wisdom = Stack("Metadata/Items/Currency/CurrencyIdentification", 0x7007), Gold = Stack(Poe2Items.GoldCoin, 0x7008) with { MaxStack = 10000 };
    static readonly Poe2Gems.Gem Reflection = new("Metadata/Items/Gems/SkillGemReflection", 5916, "Reflection", 1251456464, 1488, 1490, 4,
        Poe2Gems.SkillKind, 1, 0, 0, 0, new(9957, "ReflectionPlayer", 318648693, "reflection", "Reflection", Minion: true, CastMs: 1000,
            Types: ["Spell", "AttackInPlace"]), [new(20, 29661, [60203], new(0, 0, [new(0, 0)], MinionLevel: 40))], Weapons: [3, 8]);
    static readonly Poe2Gems.Gem Support = new("Support", 4100, "Support", 7654321, 3200, 3000, 1, Poe2Gems.SupportKind, 1, 0, 0, 0,
        new(1000, "Support", 42, null, null), [new(1, 500, [501]), new(2, 502, [503])]);
    static readonly Poe2Items.ItemType SupportItem = new(Support.Id, Support.Row, Support.Name, Support.Hash, 1, 1, 1, 9450, ["Base", "SkillGem", "Quality"]);
    static readonly Poe2Items.ItemType[] All = [Blade, Sword, Ruby, Emerald, Rune, Vaal, Mirror, Chance, Artificer, Whetstone, Shard, Wisdom, Gold, SupportItem];
    static readonly Poe2ModTable Mods = new([new("Life", 101, "Life", Poe2ModTable.Prefix, 1, 1, ["Life"],
        [new("base_maximum_life", 10, 20)], [("jewel", 1)], Domain: Poe2ModTable.JewelDomain)]);
    static readonly Poe2Uniques.Unique Echo = new("Echo of Kalandra", EchoWord, Blade.Id, 54589, "Sword", 90, null, "weapon", null, false,
        [new("UniqueGrantsReflection1", 61743, [new("dummy_stat_display_nothing", 1, 1)], Implicit: true)]);
    static readonly Poe2Uniques.Unique UniqueRuby = new("Test Ruby", JewelWord, Ruby.Id, null, null, 20, null, null, null, false,
        [new("TestLife", 900, [new("base_maximum_life", 5, 50)])]);

    // Rolls, a name, quality and corruption: all of it has to come back.
    static readonly SavedItem RolledRuby = new(0, 0, 0, Ruby.Hash, 1, ItemLevel: 75, Rarity: 2, RequiredLevel: 44, Mods: [new(101, [16])],
        Name: [9, 12], Craft: new(Quality: 7, Corrupted: true));
    static readonly SavedItem LeveledSupport = new(0, 0, 0, Support.Hash, 1, GemExperience: 2, Craft: new(Quality: 11, Corrupted: true));

    readonly Poe2Uniques _previous = Poe2Uniques.Current;
    public JewelSocketsPoe2TestsUnresolved() => Poe2Uniques.Current = new([Echo, UniqueRuby]);
    public void Dispose() => Poe2Uniques.Current = _previous;

    static InstanceSessionPoe2 Load(IEnumerable<SavedItem> items, params Poe2Items.ItemType[] missing) => Load(items, [], null, missing);

    static InstanceSessionPoe2 Load(IEnumerable<SavedItem> items, SavedItem[] stash, Poe2Gems? gems, params Poe2Items.ItemType[] missing)
    {
        var renly = new ServerObjectPoe2("Metadata/NPC/Four_Act1/Renly", 210, 200,
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"], SharedStates: [1])
            { StateDefaults = [("visible", 1)], Talks = new Dictionary<int, NpcTalk> { [21] = new(21, "BuyItems") } };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58, Mana: 48, ClassRow: 1), walkSpeed: 10,
            itemTypes: All.Except(missing).ToDictionary(t => t.Id), mods: Mods, gemTable: gems ?? new([Reflection, Support], []),
            items: JsonSerializer.Deserialize<SavedItem[]>(JsonSerializer.Serialize(items)), stash: stash,
            stashTabs: stash.Length > 0 ? [new(InstanceStashPoe2.TradeStash, "M")] : null, random: new Random(1), quests: Poe2Quests.Empty,
            area: Poe2Areas.ById("G1_town"), questFlags: [Poe2Benches.ToolsUsed],
            serverObjects: [renly, .. Poe2Benches.WithTransitions([Poe2ServerObjects.Of(Poe2Benches.Types[0], 211, 200)])])
            { Benches = true, SaleWithShop = true, MerchantSales = false, CraftingData = Poe2CraftingData.Empty,
              UniqueRoller = (type, _) => Poe2Items.Create(type) with { Rarity = ItemRarity.Unique } };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }

    static byte[] Pick(uint inventory, uint id) => Convert.FromHexString($"002A00{inventory:X8}{id:X8}000000");
    static byte[] Place(uint inventory, uint x, uint y) => Convert.FromHexString($"002C00{inventory:X8}{x:X8}{y:X8}000000");
    static byte[] Put(uint inventory, uint id, uint socket, string skill = "FF0000") => Click(true, inventory, id, socket, skill);
    static byte[] Take(uint inventory, uint id, uint socket, string skill = "FF0000") => Click(false, inventory, id, socket, skill);
    static byte[] Click(bool place, uint inventory, uint id, uint socket, string skill) => Convert.FromHexString(
        place == Poe2Build.Is100 ? $"003900{inventory:X8}{id:X8}{socket:X8}{skill}" : $"003800{inventory:X8}{id:X8}{socket:X8}00{skill}");
    static byte[] UseOn(uint item, uint inventory, uint target) => Convert.FromHexString($"008F00{Main:X8}{item:X8}{inventory:X8}{target:X8}");
    static uint IdOf(InstanceSessionPoe2 session, Poe2Items.ItemType type) => session.MainInventory.Single(e => e.Item.TypeHash == type.Hash).Id;
    static string Json(object? value) => JsonSerializer.Serialize(value);

    // The two jewel sockets of an equipped blade, saved: empty, and the jewel.
    static SavedItem BladeWith(SavedItem jewel) => new(Hand, 0, 0, Blade.Hash, 1, ItemLevel: 90,
        Craft: new(Sockets: [0, jewel.TypeHash], Jewels: new Dictionary<int, SavedItem> { [1] = jewel }));

    [Fact]
    public void A_jewel_of_a_missing_type_comes_back_at_its_index_after_an_unrelated_save()
    {
        SavedItem[] save = [BladeWith(RolledRuby), new(Main, 0, 0, Emerald.Hash, 1, ItemLevel: 30)];
        var original = Load(save).Weapon1.Single().Item;
        Assert.Equal((7, true, 16), (original.Sockets[1].Gem!.Quality, original.Sockets[1].Gem!.Corrupted, original.Sockets[1].Gem!.Mods.Single().Values[0]));

        var missing = Load(save, Ruby);
        var blade = missing.Weapon1.Single().Item;
        Assert.All(blade.Sockets, s => Assert.Null(s.Gem));
        var empty = Load([save[0] with { Craft = new(Sockets: [0, 0]) }], Ruby).Weapon1.Single().Item;
        Assert.Equal(empty.Wire(), blade.Wire());                                 // the client sees two empty sockets
        missing.Handle(Pick(Main, IdOf(missing, Emerald)), 0);
        missing.Handle(Place(Main, 5, 3), 0);
        Assert.Equal((5, 3), (missing.MainInventory.Single().X, missing.MainInventory.Single().Y));

        var restored = Load(missing.SavedItems);
        Assert.Equal(original.Wire(), restored.Weapon1.Single().Item.Wire());
        Assert.True(restored.Weapon1.Single().Item.Sockets[0].IsEmpty);
        Assert.Equal(Emerald.Hash, Assert.Single(restored.MainInventory).Item.TypeHash);
        Assert.Equal(Json(save[0].Craft), Json(missing.SavedItems.Single(i => i.InventoryId == Hand).Craft));
    }

    [Fact]
    public void A_missing_jewel_gives_nothing_and_moves_with_its_host()
    {
        var missing = Load([BladeWith(RolledRuby)], Ruby);
        var empty = Load([BladeWith(RolledRuby) with { Craft = new(Sockets: [0, 0]) }], Ruby);
        Assert.Equal(empty.Sheet.Stats, missing.Sheet.Stats);
        Assert.NotEqual(empty.Sheet.Stats, Load([BladeWith(RolledRuby)]).Sheet.Stats);

        missing.Handle(Pick(Hand, missing.Weapon1.Single().Id), 0);
        Assert.Empty(missing.Weapon1);
        var held = Load(missing.SavedItems, Ruby);                                // a save with the host on the cursor
        Assert.Contains(held.SavedItems, i => i.Craft?.Jewels?[1].TypeHash == Ruby.Hash);
        missing.Handle(Place(Main, 4, 0), 0);
        Assert.Equal(4, Assert.Single(missing.MainInventory).X);

        var restored = Load(missing.SavedItems);
        Assert.Empty(restored.Weapon1);
        var gem = Assert.Single(restored.MainInventory).Item.Sockets[1].Gem!;
        Assert.Equal(Load([BladeWith(RolledRuby)]).Weapon1.Single().Item.Sockets[1].Gem!.Wire(), gem.Wire());
    }

    [Fact]
    public void The_socket_of_a_missing_jewel_is_taken_and_the_other_one_works()
    {
        var session = Load([BladeWith(RolledRuby), new(Main, 0, 0, Emerald.Hash, 1, ItemLevel: 30)], Ruby);
        uint blade = session.Weapon1.Single().Id;
        Assert.Empty(session.Handle(Take(Hand, blade, 1), 0));
        session.Handle(Pick(Main, IdOf(session, Emerald)), 0);
        Assert.Empty(session.Handle(Put(Hand, blade, 1), 0));
        Assert.Equal(Emerald.Hash, session.Held!.Item.TypeHash);
        Assert.NotEmpty(session.Handle(Put(Hand, blade, 0), 0));
        Assert.Null(session.Held);

        var restored = Load(session.SavedItems);
        Assert.Equal([Emerald.Hash, Ruby.Hash], restored.Weapon1.Single().Item.Sockets.Select(s => s.Gem!.TypeHash));
        Assert.Empty(restored.MainInventory);
    }

    [Fact]
    public void A_unique_jewel_the_catalogue_does_not_know_stays_as_saved()
    {
        var unique = new SavedItem(0, 0, 0, Ruby.Hash, 1, ItemLevel: 60, Rarity: 3, RequiredLevel: 20, Mods: [new(900, [33])], Name: [JewelWord]);
        var original = Load([BladeWith(unique)]).Weapon1.Single().Item;
        Assert.Equal((ItemRarity.Unique, 33), (original.Sockets[1].Gem!.Rarity, original.Sockets[1].Gem!.Mods.Single().Values[0]));

        Poe2Uniques.Current = new([Echo]);
        var missing = Load([BladeWith(unique)]);
        Assert.Null(missing.Weapon1.Single().Item.Sockets[1].Gem);
        var saved = missing.SavedItems;
        Poe2Uniques.Current = new([Echo, UniqueRuby]);

        Assert.Equal(original.Wire(), Load(saved).Weapon1.Single().Item.Wire());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_inherent_support_comes_back_at_its_index_on_its_own(bool gemTable)
    {
        // The support is missing from the item types, or known there but not as a support gem.
        var noSupport = gemTable ? new Poe2Gems([Reflection], []) : null;
        Poe2Items.ItemType[] types = gemTable ? [] : [SupportItem];
        SavedItem echo = new(Hand, 0, 0, Blade.Hash, 1, ItemLevel: 90, Rarity: 3, Name: [EchoWord], Implicits: [new(61743, [1])], Craft: new(
            Sockets: [Ruby.Hash, 0], Jewels: new Dictionary<int, SavedItem> { [0] = RolledRuby },
            InherentSupports: new Dictionary<int, SavedItem> { [2] = LeveledSupport }));
        var original = Load([echo]).Weapon1.Single().Item;
        Assert.Equal((2, 11, true), (original.InherentSkill!.Sockets[2].Gem!.GemExperience, original.InherentSkill.Sockets[2].Gem!.Quality,
            original.InherentSkill.Sockets[2].Gem!.Corrupted));

        var missing = Load([echo, new(Main, 0, 0, SupportItem.Hash, 1)], [], noSupport, types);
        var blade = missing.Weapon1.Single();
        Assert.All(blade.Item.InherentSkill!.Sockets, s => Assert.Null(s.Gem));
        Assert.Equal(Ruby.Hash, blade.Item.Sockets[0].Gem!.TypeHash);              // the jewel is not affected
        Assert.All(missing.PlayerSkills, s => Assert.Null(s.Supports));
        Assert.Empty(missing.Handle(Take(Hand, blade.Id, 2, "007F7F"), 0));
        missing.Handle(Take(Hand, blade.Id, 0), 0);                                // edits the host beside the support
        missing.Handle(Place(Main, 6, 0), 0);
        Assert.Contains(missing.MainInventory, e => e.Item.TypeHash == Ruby.Hash);

        var restored = Load(missing.SavedItems.Where(i => i.TypeHash != SupportItem.Hash));
        Assert.Equal(original.InherentSkill!.Wire(), restored.Weapon1.Single().Item.InherentSkill!.Wire());
        Assert.All(restored.Weapon1.Single().Item.Sockets, s => Assert.True(s.IsEmpty));
    }

    [Fact]
    public void A_support_cannot_replace_a_missing_one()
    {
        // The socketed support is unknown, the held one is another gem.
        var other = Support with { Id = "Other", Row = 4101, Hash = 7654322 };
        var otherItem = SupportItem with { Id = other.Id, Row = other.Row, Hash = other.Hash };
        var skill = Poe2Items.Create(SupportItem);
        var echo = new SavedItem(Hand, 0, 0, Blade.Hash, 1, Rarity: 3, Name: [EchoWord], Craft: new(Sockets: [0, 0],
            InherentSupports: new Dictionary<int, SavedItem> { [2] = LeveledSupport with { TypeHash = other.Hash } }));
        var session = Load([echo, new(Main, 0, 0, SupportItem.Hash, 1, GemExperience: 1)]);
        uint blade = session.Weapon1.Single().Id;
        session.Handle(Pick(Main, IdOf(session, SupportItem)), 0);
        Assert.Empty(session.Handle(Put(Hand, blade, 2, "007F7F"), 0));
        Assert.Equal(skill.TypeHash, session.Held!.Item.TypeHash);
        Assert.NotEmpty(session.Handle(Put(Hand, blade, 0, "007F7F"), 0));
        Assert.Equal([Support.Hash, other.Hash],
            session.SavedItems.Single(i => i.InventoryId == Hand).Craft!.InherentSupports!.OrderBy(s => s.Key).Select(s => s.Value.TypeHash));
        Assert.Equal(otherItem.Hash, session.Weapon1.Single().Item.InherentSkill!.Sockets[2].Unresolved!.TypeHash);
    }

    static readonly SavedItem Socketed = new(Main, 0, 0, Sword.Hash, 1, ItemLevel: 10, Craft: new(Sockets: [Rune.Hash, 0]));

    public static TheoryData<string> Currencies() => new(new[] { Vaal, Mirror, Chance, Artificer, Whetstone, Rune }.Select(t => t.Id));

    [Theory]
    [MemberData(nameof(Currencies))]
    public void No_currency_changes_a_host_with_a_missing_rune(string id)
    {
        var currency = All.Single(t => t.Id == id);
        // The missing rune is another one, so that a rune can also be tried on the free socket.
        const uint gone = 999_999;
        SavedItem orb = new(Main, 8, 0, currency.Hash, 3);
        var host = Socketed with { Craft = new(Sockets: id == Artificer.Id ? [gone] : [gone, 0]) };
        var session = Load([host, orb]);
        Assert.Empty(session.Handle(UseOn(IdOf(session, currency), Main, IdOf(session, Sword)), 0));
        Assert.Equal(3, session.MainInventory.Single(e => e.Item.TypeHash == currency.Hash).Item.StackSize);
        Assert.Equal(Json(host.Craft!.Sockets), Json(session.SavedItems.Single(i => i.TypeHash == Sword.Hash).Craft!.Sockets));

        // The same use on the same host without the missing rune is accepted.
        var known = Load([host with { Craft = new(Sockets: id == Artificer.Id ? [0] : [0, 0]) }, orb]);
        Assert.NotEmpty(known.Handle(UseOn(IdOf(known, currency), Main, IdOf(known, Sword)), 0));
    }

    [Fact]
    public void No_currency_changes_a_host_with_a_missing_inherent_support()
    {
        SavedItem echo = new(Hand, 0, 0, Blade.Hash, 1, Rarity: 3, Name: [EchoWord], Craft: new(Sockets: [0, 0],
            InherentSupports: new Dictionary<int, SavedItem> { [2] = LeveledSupport }));
        SavedItem orb = new(Main, 8, 0, Whetstone.Hash, 3);
        var known = Load([echo, orb]);
        Assert.NotEmpty(known.Handle(UseOn(IdOf(known, Whetstone), Hand, known.Weapon1.Single().Id), 0));
        var missing = Load([echo, orb], SupportItem);
        Assert.Empty(missing.Handle(UseOn(IdOf(missing, Whetstone), Hand, missing.Weapon1.Single().Id), 0));
        Assert.Equal(3, Assert.Single(missing.MainInventory).Item.StackSize);
    }

    [Fact]
    public void A_rune_skips_the_socket_of_a_missing_one()
    {
        var item = Poe2Items.Create(Sword) with { Sockets = [new(SocketColour.White) { Unresolved = new(5, null) }, new(SocketColour.White)] };
        var context = new Poe2Crafting.Context(Mods, new Random(1)) { TypeOf = id => All.FirstOrDefault(t => t.Id == id) };
        var filled = Poe2Crafting.Apply(Rune.Id, item, Sword, context)!.Item;
        Assert.Equal((5u, Rune.Hash), (filled.Sockets[0].Unresolved!.TypeHash, filled.Sockets[1].Gem!.TypeHash));
        Assert.Null(Poe2Crafting.Apply(Rune.Id, filled, Sword, context));
    }

    [Theory]
    [InlineData("sell")]
    [InlineData("offer")]
    [InlineData("drag")]
    [InlineData("salvage")]
    [InlineData("merchant")]
    public void A_host_with_a_missing_rune_cannot_be_given_away(string how)
    {
        bool Gone(params Poe2Items.ItemType[] missing)
        {
            var listed = Socketed with { InventoryId = MerchantTab, Note = "~b/o 2 wisdom" };
            var session = how == "merchant" ? Load([], [listed], null, missing) : Load([Socketed], missing);
            uint npc = 0x1001, bench = 0x1002;
            byte[] Use(uint id) => Convert.FromHexString($"01A5002000C2660400FF08{id:X8}000000D2000000C8");
            session.Handle(Use(how == "salvage" ? bench : npc), 0);
            session.Handle(InstanceCombatPoe2Tests.Release, 0);
            session.Tick(1);
            if (how == "salvage") Assert.True(session.SalvageBenchOpen);
            else session.Handle(Convert.FromHexString("00A10015"), 2);
            uint sword = how == "merchant" ? 0 : IdOf(session, Sword);
            if (how == "drag")
            {
                session.Handle(Pick(Main, sword), 3);
                session.Handle(Place(InstanceNpcsPoe2.SaleMineId, 0, 0), 4);
                if (session.SaleOffer.Count > 0) return true;
                session.Handle(Place(Main, 0, 0), 5);
                Assert.Equal(Json(Socketed.Craft!.Sockets), Json(Assert.Single(session.SavedItems).Craft!.Sockets));
                return false;
            }
            session.Handle(how switch
            {
                "sell" => Convert.FromHexString($"00AD00{sword:X8}00"),
                "offer" => Convert.FromHexString($"00D300{Main:X8}{sword:X8}0000FFFF3412"),
                "salvage" => Convert.FromHexString($"007A00{Main:X8}{sword:X8}"),
                _ => new GameServer.Core.Protocol.Login.LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr("/merchant sell").U8(0).ToArray(),
            }, 3);
            return how == "merchant" ? session.StashTab(4).Count == 0 : session.MainInventory.All(e => e.Item.TypeHash != Sword.Hash);
        }
        Assert.True(Gone());        // with the rune's type the sword goes
        Assert.False(Gone(Rune));
    }
}
