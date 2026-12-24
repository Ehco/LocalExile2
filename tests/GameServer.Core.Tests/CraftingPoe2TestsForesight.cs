using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Hinekora's Lock (ITEM-08): the preview of the next currency on a locked item, leaving it, using it, and what
/// takes the lock away. The bytes are the 1.0 client's, read from its code; no live client was run.</summary>
public class CraftingPoe2TestsForesight
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Main = 1, Weapon1 = 3;
    const uint Seed = 20261224;

    static Poe2Items.ItemType Orb(string id, uint hash) => new(id, 1, id, hash, 1, 1, 1, 2000, ["Base", "Usable", "Stack"], 20);

    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        303032520, 1, 3, 1, 35395, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Quality", "Sockets"],
        ItemClass: 8, Stance: 2, Wieldable: 2, StartingClasses: [1], ClassName: "Wand", Tags: ["default", "wand"]);
    static readonly Poe2Items.ItemType Cuirass = new("Metadata/Items/Armours/BodyArmours/FourBodyStr1", 2259, "Rusted Cuirass",
        2537089471, 2, 3, 1, 45422, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Armour", "Sockets"],
        Armour: new(45, 0, 0), ClassName: "Body Armour", Tags: ["default", "armour", "body_armour"]);
    static readonly Poe2Items.ItemType Jewel = new("Metadata/Items/Jewels/FourJewelStr", 5000, "Ruby", 0x70000020, 1, 1, 1, 300,
        ["Base", "Mods", "Quality"], ClassName: "Jewel", Tags: ["default", "jewel"]);
    static readonly Poe2Items.ItemType Blade = new("PrimordialBlade", 2019, "Primordial Blade", 168880640, 2, 4, 90, 4959,
        ["Base", "LocalStats", "Mods", "Wieldable", "Weapon", "Quality", "Sockets"], ItemClass: 15, Stance: 6, Weapon: new(64, 119, 800, 16, 700),
        Attack: new(280, 240), Wieldable: 8, ClassName: "Two Hand Sword", Tags: ["twohand", "sword"],
        Implicits: [new("SwordImplicitBejewelledDummyStat1", 28411, [new("dummy_display_stat_bejewelled_base", 1, 1)])], RuneSockets: 2);
    static readonly Poe2Items.ItemType Lock = Orb(Poe2Crafting.HinekorasLock, 0x70000001), Exalt = Orb(Poe2Crafting.ExaltedOrb, 0x70000002),
        Chaos = Orb(Poe2Crafting.ChaosOrb, 0x70000003), Scrap = Orb(Poe2Crafting.ArmourersScrap, 0x70000004),
        Chance = Orb(Poe2Crafting.OrbOfChance, 0x70000005), Mirror = Orb(Poe2Crafting.MirrorOfKalandra, 0x70000006),
        Omen = new("Metadata/Items/Omens/" + Poe2Crafting.OmenGreaterExaltation, 1, "Omen", 0x70000007, 1, 1, 1, 2001, ["Base", "Stack", "Usable"], 10);

    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types =
        new[] { Wand, Cuirass, Jewel, Blade, Lock, Exalt, Chaos, Scrap, Chance, Mirror, Omen }.ToDictionary(t => t.Id);

    static Poe2ModTable.Mod Mod(string id, ushort hash, string kind, string tag, string stat) =>
        new(id, hash, id, kind, 1, 0, [id], [new(stat, 1, 1000)], [(tag, 1), ("default", 0)]);

    // Eight mods with wide ranges, so that two results of chance do not come out the same.
    static readonly Poe2ModTable Table = new([
        Mod("P1", 101, Poe2ModTable.Prefix, "body_armour", "base_maximum_life"), Mod("P2", 102, Poe2ModTable.Prefix, "body_armour", "base_maximum_mana"),
        Mod("P3", 103, Poe2ModTable.Prefix, "body_armour", "physical_damage_reduction_rating"), Mod("P4", 104, Poe2ModTable.Prefix, "body_armour", "armour_+%"),
        Mod("S1", 201, Poe2ModTable.Suffix, "body_armour", "additional_strength"), Mod("S2", 202, Poe2ModTable.Suffix, "body_armour", "additional_dexterity"),
        Mod("S3", 203, Poe2ModTable.Suffix, "body_armour", "additional_intelligence"), Mod("S4", 204, Poe2ModTable.Suffix, "body_armour", "base_fire_damage_resistance_%")]);

    static Item Rare => Poe2Items.Create(Cuirass) with
    {
        Rarity = ItemRarity.Rare, ItemLevel = 80, NameWords = [1, 2],
        Mods = [new(ModSection.Explicit, 101, [5]), new(ModSection.Explicit, 201, [6])],
    };

    // A context whose own chance must not be asked: on a locked item the lock settles the result.
    sealed class NoChance : Random
    {
        protected override double Sample() => throw new InvalidOperationException("the server's chance was used");
        public override int Next() => throw new InvalidOperationException("the server's chance was used");
        public override int Next(int max) => throw new InvalidOperationException("the server's chance was used");
        public override int Next(int min, int max) => throw new InvalidOperationException("the server's chance was used");
        public override long NextInt64(long max) => throw new InvalidOperationException("the server's chance was used");
    }

    static Poe2Crafting.Outcome? Use(string currency, Item item, Random? random = null, bool locks = true) =>
        Poe2Crafting.Apply(currency, item, Cuirass, new(Table, random ?? new NoChance()) { Locks = locks, Unique = (_, r) => r.Next(2) == 0 ? null : Rare with { ItemLevel = (byte)r.Next(1, 80) } });

    // ---- The lock and the chance it settles ---------------------------------------------------------------------------

    [Fact]
    public void A_lock_goes_on_the_items_the_client_offers_and_only_with_the_option()
    {
        foreach (var item in new[] { Poe2Items.Create(Cuirass), Rare with { Rarity = ItemRarity.Magic }, Rare, Rare with { Rarity = ItemRarity.Unique }, Rare with { Corrupted = true } })
        {
            var locked = Use(Lock.Id, item, new Random(3))!;
            Assert.Equal(Poe2Crafting.OutcomeKind.Changed, locked.Kind);
            Assert.NotEqual(0u, locked.Item.Foresight);
            Assert.Equal(item.Payload(), (locked.Item with { Foresight = 0 }).Payload());
            Assert.Null(Use(Lock.Id, locked.Item, new Random(3)));                              // "already has Hinekora's Lock applied"
            Assert.Null(Use(Lock.Id, item, new Random(3), locks: false));
        }
        Assert.Null(Use(Lock.Id, Rare with { Identified = false }, new Random(3)));
        Assert.Null(Use(Lock.Id, Rare with { Mirrored = true }, new Random(3)));
        Assert.Null(Use(Lock.Id, Poe2Items.Create(Exalt), new Random(3)));                      // no mods to foresee
    }

    [Theory]
    [InlineData(Poe2Crafting.ExaltedOrb)]
    [InlineData(Poe2Crafting.ChaosOrb)]
    [InlineData(Poe2Crafting.OrbOfAnnulment)]
    [InlineData(Poe2Crafting.DivineOrb)]
    [InlineData(Poe2Crafting.FracturingOrb)]
    [InlineData(Poe2Crafting.OrbOfChance)]
    [InlineData(Poe2Crafting.OrbOfAlchemy)]
    [InlineData(Poe2Currency.OrbOfTransmutation)]
    [InlineData(Poe2Crafting.ArmourersScrap)]
    public void What_a_locked_item_shows_is_what_it_becomes_and_the_lock_is_gone(string currency)
    {
        bool plain = currency is Poe2Crafting.OrbOfAlchemy or Poe2Crafting.OrbOfChance or Poe2Currency.OrbOfTransmutation;
        var item = plain ? Poe2Items.Create(Cuirass) with { ItemLevel = 80 }
            : Rare with { Mods = [.. new ushort[] { 101, 102, 201, 202 }.Select(h => new ItemMod(ModSection.Explicit, h, [5]))] };
        var results = new HashSet<string>();
        for (uint seed = 1; seed <= 40; seed++)
        {
            var locked = item with { Foresight = seed };
            string before = Convert.ToHexString(locked.Payload());
            var shown = Use(currency, locked)!;
            var made = Use(currency, locked)!;
            Assert.Equal((shown.Kind, 0u, 0u), (made.Kind, shown.Item.Foresight, made.Item.Foresight));
            Assert.Equal(shown.Item.Payload(), made.Item.Payload());
            Assert.Equal((before, seed), (Convert.ToHexString(locked.Payload()), locked.Foresight));
            results.Add(shown.Kind + Convert.ToHexString(shown.Item.Payload()));
        }
        if (currency == Poe2Crafting.ArmourersScrap) Assert.Single(results);                    // nothing to foresee in quality
        else Assert.True(results.Count > 1, "every lock gives the same result");
    }

    [Fact]
    public void A_lock_holds_over_a_restart_and_each_currency_has_its_own_result()
    {
        // Written down: a hash or a generator that changes from run to run would show another item after a restart.
        Assert.Equal(147759, Poe2Foresight.RandomOf(Seed, Poe2Crafting.ExaltedOrb).Next(1_000_000));
        Assert.Equal(888317, Poe2Foresight.RandomOf(Seed, Poe2Crafting.ChaosOrb).Next(1_000_000));
        Assert.Equal(864301, Poe2Foresight.RandomOf(Seed + 1, Poe2Crafting.ExaltedOrb).Next(1_000_000));
    }

    // ---- The session ------------------------------------------------------------------------------------------------

    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem> items, List<IReadOnlyList<SavedItem>>? saved = null, bool locks = true,
        Func<Poe2Items.ItemType, Random, Item?>? unique = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
            weapon: Wand, items: items, onItems: saved is null ? null : saved.Add, mods: Table, random: new Random(1))
        { HinekorasLock = locks, UniqueRoller = unique };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static readonly SavedItem Target = new(Main, 2, 0, Cuirass.Hash, 1, ItemLevel: 80, Rarity: 2, Mods: [new(101, [5]), new(201, [6])], Name: [1, 2]);
    static readonly SavedItem Locked = Target with { Craft = new(Foresight: Seed) };

    static SavedItem Stack(Poe2Items.ItemType type, byte x, int count = 5) => new(Main, x, 4, type.Hash, count);

    static uint IdOf(InstanceSessionPoe2 session, Poe2Items.ItemType type) => session.MainInventory.First(e => e.Item.TypeHash == type.Hash).Id;

    static Item ItemOf(InstanceSessionPoe2 session, Poe2Items.ItemType type) => session.MainInventory.Single(e => e.Item.TypeHash == type.Hash).Item;

    static string Four(uint a, uint b, uint c, uint d) => a.ToString("X8") + b.ToString("X8") + c.ToString("X8") + d.ToString("X8");

    static IReadOnlyList<byte[]> Spend(InstanceSessionPoe2 session, Poe2Items.ItemType currency, uint inventory, uint target) =>
        session.Handle(Convert.FromHexString("008F00" + Four(Main, IdOf(session, currency), inventory, target)), 0);

    static IReadOnlyList<byte[]> Preview(InstanceSessionPoe2 session, ushort number, Poe2Items.ItemType currency, uint inventory, uint target) =>
        session.Handle(Convert.FromHexString("02CE00" + number.ToString("X4") + Four(Main, IdOf(session, currency), inventory, target)), 0);

    // The answer as the client reads it (0x1421710e0): its number, its code and the items' bytes.
    static (ushort Number, uint Code, List<byte[]> Items) Answer(IReadOnlyList<byte[]> reply)
    {
        byte[] m = Assert.Single(reply);
        Assert.Equal("02D100", Convert.ToHexString(m, 0, 3));
        var items = new List<byte[]>();
        int at = 17;
        for (ulong n = BinaryPrimitives.ReadUInt64LittleEndian(m.AsSpan(9)); n > 0; n--)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(at));
            items.Add(m[(at + 2)..(at + 2 + length)]);
            at += 2 + length;
        }
        Assert.Equal(m.Length, at);
        return (BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(3)), BinaryPrimitives.ReadUInt32LittleEndian(m.AsSpan(5)), items);
    }

    static void Refused(ushort number, IReadOnlyList<byte[]> reply)
    {
        var (answered, code, items) = Answer(reply);
        Assert.Equal((number, InstanceForesightPoe2.Failed, 0), (answered, code, items.Count));
    }

    static string State(InstanceSessionPoe2 session) => string.Join('|', session.MainInventory.Concat(session.Weapon1).OrderBy(e => e.Id)
        .Select(e => $"{e.Id}@{e.X},{e.Y}:{e.Item.StackSize}:{e.Item.Foresight}:{Convert.ToHexString(e.Item.Payload())}")) + "|" + string.Join(',', session.ActiveOmens);

    [Fact]
    public void A_lock_is_spent_on_the_item_which_keeps_it_over_a_relog()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld([Stack(Lock, 0), Stack(Exalt, 1), Target], saved);
        byte[] plain = ItemOf(session, Cuirass).Payload();
        Assert.Equal(["00DE", "00DE"], Spend(session, Lock, Main, IdOf(session, Cuirass)).Select(m => Convert.ToHexString(m, 0, 2)));

        var locked = ItemOf(session, Cuirass);
        Assert.Equal(4, ItemOf(session, Lock).StackSize);
        // The client learns it from one bit: the top one of the Mods component's flags. Nothing else of the item changes.
        byte[] bytes = locked.Payload();
        int changed = Assert.Single(Enumerable.Range(0, plain.Length), i => plain[i] != bytes[i]);
        Assert.Equal((plain.Length, 0x00, 0x80), (bytes.Length, plain[changed], bytes[changed]));
        Assert.Equal(0x01, (locked with { Foresight = 0, Mirrored = true }).Payload()[changed]);  // the mirrored flag: the lowest

        var shown = Answer(Preview(session, 1, Exalt, Main, IdOf(session, Cuirass)));
        var again = InWorld(saved[^1], locks: false);                                           // what is locked stays locked
        Assert.Equal(locked.Foresight, ItemOf(again, Cuirass).Foresight);
        Assert.Equal(shown.Items, Answer(Preview(again, 1, Exalt, Main, IdOf(again, Cuirass))).Items);
    }

    [Fact]
    public void Without_the_option_no_lock_is_spent()
    {
        var session = InWorld([Stack(Lock, 0), Target], locks: false);
        string before = State(session);
        Assert.Empty(Spend(session, Lock, Main, IdOf(session, Cuirass)));
        Assert.Equal(before, State(session));
    }

    [Fact]
    public void A_preview_changes_nothing_and_using_the_currency_gives_what_it_showed()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = InWorld([Stack(Exalt, 0), Locked], saved);
        uint target = IdOf(session, Cuirass);
        string before = State(session);
        int saves = saved.Count;

        var (number, code, items) = Answer(Preview(session, 0xBEEF, Exalt, Main, target));
        Assert.Equal((0xBEEF, 0u), (number, code));
        byte[] shown = Assert.Single(items);
        Assert.Equal((before, saves), (State(session), saved.Count));

        Assert.NotEmpty(Spend(session, Exalt, Main, target));
        var made = ItemOf(session, Cuirass);
        Assert.Equal(shown, made.Payload());
        Assert.Equal((3, 0u, 4), (made.Mods.Count, made.Foresight, (int)ItemOf(session, Exalt).StackSize));
        Assert.Equal(0u, saved[^1].Single(s => s.TypeHash == Cuirass.Hash).Craft?.Foresight ?? 0);
        Refused(2, Preview(session, 2, Exalt, Main, IdOf(session, Cuirass)));                   // the next one is not foreseen
    }

    [Fact]
    public void A_preview_that_is_left_commits_nothing_and_does_not_move_the_result()
    {
        // Leaving the item sends nothing, so to the server a cancelled preview is one that nothing follows.
        var session = InWorld([Stack(Exalt, 0), Stack(Chaos, 1), Locked]);
        uint target = IdOf(session, Cuirass);
        string before = State(session);
        byte[] exalted = Answer(Preview(session, 1, Exalt, Main, target)).Items.Single();
        byte[] chaos = Answer(Preview(session, 2, Chaos, Main, target)).Items.Single();
        Assert.NotEqual(exalted, chaos);
        for (ushort n = 3; n < 20; n++) Assert.Equal(exalted, Answer(Preview(session, n, Exalt, Main, target)).Items.Single());
        Assert.Equal(before, State(session));

        Spend(session, Chaos, Main, target);
        Assert.Equal(chaos, ItemOf(session, Cuirass).Payload());
    }

    [Fact]
    public void An_active_omen_counts_in_the_preview_and_is_used_up_only_by_the_use()
    {
        var session = InWorld([Stack(Exalt, 0), Stack(Omen, 1, 1), Locked]);
        uint target = IdOf(session, Cuirass);
        byte[] without = Answer(Preview(session, 1, Exalt, Main, target)).Items.Single();
        session.Handle(Convert.FromHexString("007000" + Main.ToString("X8") + IdOf(session, Omen).ToString("X8")), 0);
        string before = State(session);
        byte[] with = Answer(Preview(session, 2, Exalt, Main, target)).Items.Single();
        Assert.NotEqual(without, with);
        Assert.Equal(before, State(session));

        Spend(session, Exalt, Main, target);
        Assert.Equal(with, ItemOf(session, Cuirass).Payload());
        Assert.Equal(4, ItemOf(session, Cuirass).Mods.Count);
        Assert.Empty(session.ActiveOmens);
    }

    [Fact]
    public void Another_change_to_the_item_ends_the_foresight()
    {
        var session = InWorld([Stack(Exalt, 0), Stack(Scrap, 1), Locked]);
        uint target = IdOf(session, Cuirass);
        Assert.Equal(0u, Answer(Preview(session, 1, Exalt, Main, target)).Code);
        Assert.NotEmpty(Spend(session, Scrap, Main, target));
        Assert.Equal((1, 0u), ((int)ItemOf(session, Cuirass).Quality, ItemOf(session, Cuirass).Foresight));

        // The item the preview was for is gone: neither its old id nor the changed item takes the shown result.
        string before = State(session);
        Refused(2, Preview(session, 2, Exalt, Main, target));
        Assert.Empty(Spend(session, Exalt, Main, target));
        Refused(3, Preview(session, 3, Exalt, Main, IdOf(session, Cuirass)));
        Assert.Equal(before, State(session));
    }

    [Fact]
    public void A_jewel_put_in_or_taken_out_ends_the_foresight()
    {
        // The two socket clicks changed places with 1.0 (JewelSocketsPoe2Tests).
        static byte[] Click(bool place, uint id) => Convert.FromHexString(place == Poe2Build.Is100
            ? $"003900{Main:X8}{id:X8}00000001FF0000" : $"003800{Main:X8}{id:X8}0000000100FF0000");
        foreach (bool place in new[] { true, false })
        {
            var session = InWorld([new(Main, 0, 0, Blade.Hash, 1, Craft: new(Sockets: [0, place ? 0 : Jewel.Hash], Foresight: Seed)), .. place ? [Stack(Jewel, 4, 1)] : Array.Empty<SavedItem>()]);
            if (place) session.Handle(Convert.FromHexString($"002A00{Main:X8}{IdOf(session, Jewel):X8}000000"), 0);
            Assert.Equal(Seed, ItemOf(session, Blade).Foresight);
            Assert.NotEmpty(session.Handle(Click(place, IdOf(session, Blade)), 0));
            Assert.Equal((place, 0u), (ItemOf(session, Blade).Sockets[1].Gem is not null, ItemOf(session, Blade).Foresight));
        }
    }

    [Fact]
    public void Moving_a_locked_item_keeps_the_foresight()
    {
        var session = InWorld([Stack(Exalt, 0), Locked]);
        byte[] shown = Answer(Preview(session, 1, Exalt, Main, IdOf(session, Cuirass))).Items.Single();
        session.Handle(Convert.FromHexString("002A00" + Main.ToString("X8") + IdOf(session, Cuirass).ToString("X8") + "000000"), 0);
        Assert.DoesNotContain(session.MainInventory, e => e.Item.TypeHash == Cuirass.Hash);
        session.Handle(Convert.FromHexString("002C00" + Main.ToString("X8") + "0000000800000000" + "000000"), 0);
        Assert.Equal(8, session.MainInventory.Single(e => e.Item.TypeHash == Cuirass.Hash).X);
        Assert.Equal(shown, Answer(Preview(session, 2, Exalt, Main, IdOf(session, Cuirass))).Items.Single());
    }

    [Fact]
    public void A_request_the_server_cannot_answer_is_refused_with_its_own_number()
    {
        var session = InWorld([Stack(Lock, 0), Stack(Exalt, 1), Stack(Chance, 2), Locked, new(Main, 6, 0, Cuirass.Hash, 1, ItemLevel: 80, Rarity: 2, Mods: [new(101, [5])], Name: [1, 2])],
            unique: (_, _) => null);
        uint target = IdOf(session, Cuirass), open = session.MainInventory.Last(e => e.Item.TypeHash == Cuirass.Hash).Id;
        Assert.Equal(0u, session.MainInventory.Single(e => e.Id == open).Item.Foresight);
        string before = State(session);

        Refused(1, Preview(session, 1, Lock, Main, target));                                    // a lock on a locked item
        Refused(2, Preview(session, 2, Exalt, Main, open));                                     // an item that is not locked
        Refused(3, Preview(session, 3, Exalt, Main, 9999));
        Refused(4, Preview(session, 4, Exalt, 77, target));
        Refused(5, Preview(session, 5, Exalt, Main, IdOf(session, Exalt)));                     // on itself
        Refused(6, Preview(session, 6, Chance, Main, target));                                  // not on a rare item
        Refused(7, session.Handle(Convert.FromHexString("02CE000007" + Four(Main, 9999, Main, target)), 0));
        // The two forms whose use the server does not know: with a second item, and by the currency's type.
        Refused(8, session.Handle(Convert.FromHexString("02CF000008" + Four(Main, IdOf(session, Exalt), Main, open) + Main.ToString("X8") + target.ToString("X8")), 0));
        Refused(9, session.Handle(Convert.FromHexString("02D0000009" + Exalt.Hash.ToString("X8") + "0000000100000000" + Main.ToString("X8") + target.ToString("X8") + "00"), 0));
        Assert.Equal(before, State(session));
    }

    [Fact]
    public void An_item_that_would_be_destroyed_is_foreseen_as_nothing()
    {
        var normal = new SavedItem(Main, 2, 0, Cuirass.Hash, 1, ItemLevel: 80, Craft: new(Foresight: Seed));
        var session = InWorld([Stack(Chance, 0), normal], unique: (_, _) => null);
        var (_, code, items) = Answer(Preview(session, 1, Chance, Main, IdOf(session, Cuirass)));
        Assert.Equal((0u, 0), (code, items.Count));
        Assert.Equal(Seed, ItemOf(session, Cuirass).Foresight);
        Spend(session, Chance, Main, IdOf(session, Cuirass));
        Assert.DoesNotContain(session.MainInventory, e => e.Item.TypeHash == Cuirass.Hash);
    }

    [Fact]
    public void A_mirror_shows_the_copy_and_leaves_the_original_its_lock()
    {
        var session = InWorld([Stack(Mirror, 0), Locked]);
        uint target = IdOf(session, Cuirass);
        byte[] shown = Answer(Preview(session, 1, Mirror, Main, target)).Items.Single();
        Assert.Single(session.MainInventory, e => e.Item.TypeHash == Cuirass.Hash);
        Spend(session, Mirror, Main, target);
        Assert.Equal(Seed, session.MainInventory.Single(e => e.Id == target).Item.Foresight);
        var copy = session.MainInventory.Single(e => e.Item.TypeHash == Cuirass.Hash && e.Id != target).Item;
        Assert.Equal((true, 0u), (copy.Mirrored, copy.Foresight));
        Assert.Equal(shown, copy.Payload());
    }

    [Fact]
    public void The_client_streams_every_form_of_the_request_whole()
    {
        byte[] stream = Convert.FromHexString("02CE000001" + Four(1, 2, 3, 4) + "02CF000002" + Four(1, 2, 3, 4) + "0000000500000006"
            + "02D0000003" + Four(1, 2, 3, 4) + "0000000005");
        var parts = InstanceSessionPoe2.Split(stream, out int rest, Poe2WireIds.Identity);
        Assert.Equal((stream.Length, 3), (rest, parts.Count));
        Assert.Equal([(1, true), (2, false), (3, false)], parts.Select(p => InstanceForesightPoe2.Read(p)!).Select(r => ((int)r.Number, r.Use is not null)));
        Assert.Equal(new InstanceItemsPoe2.UseOn(1, 2, 3, 4), InstanceForesightPoe2.Read(parts[0])!.Use);
        Assert.Null(InstanceForesightPoe2.Read(parts[0].AsSpan()[..^1]));
        Assert.Equal((0x2ef, 0x2f0, 0x2f1, 0x2f2), (Poe2WireIds.Client100.ToWire(InstanceForesightPoe2.RequestId), Poe2WireIds.Client100.ToWire(InstanceForesightPoe2.TwoItemRequestId),
            Poe2WireIds.Client100.ToWire(InstanceForesightPoe2.TypeRequestId), Poe2WireIds.Client100.ToWire(InstanceForesightPoe2.ResultId)));
    }
}
