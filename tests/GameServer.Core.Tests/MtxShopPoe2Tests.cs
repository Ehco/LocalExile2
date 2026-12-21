using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>The in-game microtransaction shop on build 26744644 (PORTING-POE2.md, wave 56; static, not yet seen live):
/// the balance (0x144 → 0x14a), the owned lists (0x225 → 0x227 / 0x228), a purchase (0x140 → 0x141), the /points chat
/// command (0x16 → 0x18), and the points and owned microtransactions saved with the account ("set_shop").</summary>
public class MtxShopPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly Poe2Microtransactions.Mtx Otter = new("BanditOtterPet", 6215, 1386726148, "Bandit Otter Pet");
    static readonly Poe2Microtransactions.Mtx Horns = new("BoneHornsHelmetAttachment", 100, 725186138, "Bone Horns Helmet Attachment");
    static readonly Poe2Microtransactions Table = new([Otter, Horns]);

    static byte[] Purchase(string item, uint price, bool guild = false, string extra = "") =>
        new LoginWriter().U16(InstanceShopPoe2.PurchaseId).U8(0).WStr(item).WStr(extra).U32(price).U8((byte)(guild ? 1 : 0)).ToArray();

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();

    static InstanceSessionPoe2 InWorld(uint points, IEnumerable<uint>? owned = null, List<(uint Points, IReadOnlyList<uint> Owned)>? saved = null,
        Poe2Microtransactions? table = null, bool sendLists = true)
    {
        // The owned lists are off in the game (they crashed the client live, SendOwnedLists); these tests check them on.
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10) { SendOwnedLists = sendLists };
        session.SetUpShop(points, owned, table ?? Table, saved is null ? null : (p, o) => saved.Add((p, o)));
        session.Handle(AreaGenerated, 0);
        return session;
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

    // The records of a 0x227 (hash, id) and its list byte.
    static (List<(uint Hash, uint Id)> Records, byte List) OwnedOf(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceShopPoe2.OwnedId, r.U16());
        Assert.Equal(0, r.U8());
        uint n = r.U32();
        var records = new List<(uint, uint)>();
        for (int i = 0; i < n; i++)
        {
            Assert.Equal(0, r.U8());
            uint hash = r.U32(), id = r.U32();
            r.RawU64(); r.WStr(); r.WStr();
            Assert.Equal(0, r.U8());
            Assert.Equal(0, r.U8());   // no list
            Assert.Equal(0, r.U8());   // no variant
            records.Add((hash, id));
        }
        byte list = r.U8();
        Assert.False(r.Short);
        Assert.Equal(m.Length, r.Position);
        return (records, list);
    }

    [Fact]
    public void The_balance_is_four_u32_after_the_route_the_points_first()
    {
        byte[] m = InstanceShopPoe2.Balance(0x01020304, 7);
        Assert.Equal(InstanceShopPoe2.BalanceLength, m.Length);
        Assert.Equal("014A" + "00" + "01020304" + "00000000" + "00000007" + "00000000", Convert.ToHexString(m));
    }

    [Fact]
    public void The_balance_request_is_the_route_alone_and_is_answered_with_the_balance()
    {
        Assert.True(InstanceShopPoe2.IsBalanceRequest(Convert.FromHexString("014400")));
        Assert.False(InstanceShopPoe2.IsBalanceRequest(Convert.FromHexString("01440000")));
        Assert.True(InstanceSessionPoe2.CanFrame(InstanceShopPoe2.BalanceRequestId));

        var session = InWorld(1234);
        var first = session.Handle(Convert.FromHexString("014400"), 1);

        // The first time, a chat line says how to add points; then the balance alone.
        Assert.Equal(2, first.Count);
        Assert.Equal(1234u, BalanceOf(first[0]));
        Assert.Equal(InstanceShopPoe2.ChatLineId, first[1][0] << 8 | first[1][1]);
        Assert.Equal(1234u, BalanceOf(Assert.Single(session.Handle(Convert.FromHexString("014400"), 2))));
    }

    [Fact]
    public void A_purchase_is_two_wide_strings_a_price_and_the_guild_flag()
    {
        byte[] m = Purchase("BanditOtterPet", 50);
        Assert.Equal(m.Length, InstanceShopPoe2.PurchaseLength(m));
        Assert.Null(InstanceShopPoe2.PurchaseLength(m.AsSpan(0, m.Length - 1)));
        Assert.Equal(new InstanceShopPoe2.Purchase("BanditOtterPet", "", 50, false), InstanceShopPoe2.ReadPurchase(m));
        Assert.Equal(new InstanceShopPoe2.Purchase("GuildX", "gift", 70, true), InstanceShopPoe2.ReadPurchase(Purchase("GuildX", 70, true, "gift")));
        Assert.True(InstanceSessionPoe2.CanFrame(InstanceShopPoe2.PurchaseId));
    }

    [Fact]
    public void Split_measures_a_purchase_and_a_chat_line_and_goes_on_past_them()
    {
        byte[] purchase = Purchase("BanditOtterPet", 50), chat = Chat("/points 1000"), balance = Convert.FromHexString("014400");
        var messages = InstanceSessionPoe2.Split([.. purchase, .. chat, .. balance], out int rest, Poe2WireIds.Client055f);

        Assert.Equal([purchase, chat, balance], messages);
        Assert.Equal(purchase.Length + chat.Length + balance.Length, rest);
        // The chat line seen live: "/" alone, 7 bytes.
        Assert.Equal(7, InstanceShopPoe2.ChatLength(Convert.FromHexString("00160000012F00")));
        Assert.Equal("/", InstanceShopPoe2.ReadChat(Convert.FromHexString("00160000012F00")));
        // Linked items: u8 count, a u32 each.
        Assert.Equal(15, InstanceShopPoe2.ChatLength(Convert.FromHexString("00160000012F02" + "00000001" + "00000002")));
        Assert.Null(InstanceShopPoe2.ChatLength(Convert.FromHexString("00160000012F02" + "00000001")));
    }

    [Fact]
    public void The_purchase_result_is_a_u16_after_the_route()
    {
        Assert.Equal("0141" + "00" + "0101", Convert.ToHexString(InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.NotEnoughPoints)));
        Assert.Equal("0141" + "00" + "0000", Convert.ToHexString(InstanceShopPoe2.PurchaseResult(InstanceShopPoe2.Success)));
    }

    [Fact]
    public void A_purchase_pays_the_price_owns_the_item_saves_and_sends_the_balance_and_lists()
    {
        var saved = new List<(uint Points, IReadOnlyList<uint> Owned)>();
        var session = InWorld(120, saved: saved);

        var answers = session.Handle(Purchase("BanditOtterPet", 50), 1);

        // The owned lists, the balance, then the result: the 0x141 handler refreshes the shop page at once, and its
        // Equip button is enabled only for a hash already in the records (0x1407d0500 → 0x1407d0ac0).
        Assert.Equal(4, answers.Count);
        Assert.Equal(InstanceShopPoe2.Success, ResultOf(answers[^1]));
        Assert.Equal(70u, BalanceOf(answers[2]));
        foreach (var (answer, list) in new[] { (answers[0], InstanceMicrotransactions.Records), (answers[1], InstanceMicrotransactions.StoreOwned) })
        {
            var owned = OwnedOf(answer);
            Assert.Equal([(Otter.Hash, (uint)Otter.Row + 1)], owned.Records);
            Assert.Equal(list, owned.List);
        }
        Assert.Equal(70u, session.ShopPoints);
        Assert.Equal([Otter.Hash], session.OwnedMicrotransactions);
        var (points, savedOwned) = Assert.Single(saved);
        Assert.Equal(70u, points);
        Assert.Equal([Otter.Hash], savedOwned);
    }

    [Theory]
    [InlineData("BanditOtterPet", 50u, false, 40u, InstanceShopPoe2.NotEnoughPoints)]
    [InlineData("MysteryPackCurseOfTheAllflameBox", 50u, false, 100u, InstanceShopPoe2.DoesNotExist)]
    [InlineData("BanditOtterPet", 50u, true, 100u, InstanceShopPoe2.NotEnoughPoints)]
    public void A_purchase_the_server_cannot_make_is_refused_and_changes_nothing(string item, uint price, bool guild, uint points, ushort code)
    {
        var saved = new List<(uint Points, IReadOnlyList<uint> Owned)>();
        var session = InWorld(points, saved: saved);

        var answers = session.Handle(Purchase(item, price, guild), 1);

        Assert.Equal(code, ResultOf(Assert.Single(answers)));
        Assert.Equal(points, session.ShopPoints);
        Assert.Empty(session.OwnedMicrotransactions);
        Assert.Empty(saved);
    }

    [Fact]
    public void An_owned_item_is_not_sold_again()
    {
        var session = InWorld(100, owned: [Otter.Hash]);

        Assert.Equal(InstanceShopPoe2.AlreadyOwned, ResultOf(Assert.Single(session.Handle(Purchase("BanditOtterPet", 50), 1))));
        Assert.Equal(100u, session.ShopPoints);
    }

    [Fact]
    public void Without_the_table_every_purchase_is_refused()
    {
        var session = InWorld(100, table: Poe2Microtransactions.Empty);

        Assert.Equal(InstanceShopPoe2.DoesNotExist, ResultOf(Assert.Single(session.Handle(Purchase("BanditOtterPet", 50), 1))));
    }

    [Fact]
    public void The_lists_request_is_answered_list_by_list()
    {
        Assert.Equal(InstanceMicrotransactions.Lists.Records | InstanceMicrotransactions.Lists.StoreOwned | InstanceMicrotransactions.Lists.Hideouts,
            InstanceShopPoe2.ReadListsRequest(Convert.FromHexString("02250007")));
        Assert.Null(InstanceShopPoe2.ReadListsRequest(Convert.FromHexString("022500")));
        Assert.True(InstanceSessionPoe2.CanFrame(InstanceShopPoe2.ListsRequestId));
        var session = InWorld(0, owned: [Otter.Hash, Horns.Hash]);

        var answers = session.Handle(Convert.FromHexString("0225001F"), 1);

        Assert.Equal(6, answers.Count);
        // Records ordered by their MtxTypes row: the record id is the row + 1.
        Assert.Equal([(Horns.Hash, 101u), (Otter.Hash, 6216u)], OwnedOf(answers[0]).Records);
        Assert.Equal(InstanceMicrotransactions.Records, OwnedOf(answers[0]).List);
        Assert.Equal(InstanceMicrotransactions.StoreOwned, OwnedOf(answers[1]).List);
        // The hideout unlock mask before any hideout list: the client's hideout test reads it unchecked.
        Assert.Equal(InstanceShopPoe2.HideoutUnlocks(), answers[2]);
        Assert.Equal("0228" + "00" + "00" + "00", Convert.ToHexString(answers[3]));
        Assert.Empty(OwnedOf(answers[4]).Records);
        Assert.Equal(InstanceMicrotransactions.StoreSecond, OwnedOf(answers[4]).List);
        Assert.Equal("0228" + "00" + "01" + "00", Convert.ToHexString(answers[5]));
    }

    // Live 2026-11-29 the shop's 0x225 7 was answered 0x227, 0x227, 0x228 and the client crashed in its hideout test
    // (0x1408d65e0), which reads the unlock bitset only 0x229 sizes: the mask now comes before the 0x228.
    [Fact]
    public void The_shops_lists_send_the_hideout_mask_before_the_hideout_list()
    {
        var answers = InWorld(0).Handle(Convert.FromHexString("02250007"), 1);

        Assert.Equal([InstanceShopPoe2.OwnedId, InstanceShopPoe2.OwnedId, InstanceShopPoe2.HideoutUnlocksId, InstanceShopPoe2.HideoutsId],
            answers.Select(a => (ushort)(a[0] << 8 | a[1])));
        // Only the records and the store's list: no mask.
        Assert.All(InWorld(0).Handle(Convert.FromHexString("02250003"), 1), a => Assert.Equal(InstanceShopPoe2.OwnedId, a[0] << 8 | a[1]));
    }

    [Fact]
    public void The_hideout_mask_is_the_route_and_sixteen_bytes_the_lowest_bit_first()
    {
        Assert.Equal("0229" + "00" + new string('0', 32), Convert.ToHexString(InstanceShopPoe2.HideoutUnlocks()));
        Assert.Equal(InstanceShopPoe2.HideoutUnlocksLength, InstanceShopPoe2.HideoutUnlocks().Length);
        // Rows 0, 9 and 84 (the last Hideouts row of this build).
        Assert.Equal("0229" + "00" + "0102" + new string('0', 16) + "10" + new string('0', 10),
            Convert.ToHexString(InstanceShopPoe2.HideoutUnlocks([0, 9, 84])));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstanceShopPoe2.HideoutUnlocks([128]));
    }

    [Fact]
    public void An_owned_hash_the_table_does_not_know_is_not_listed()
    {
        var session = InWorld(0, owned: [Otter.Hash, 0xdeadbeef]);

        Assert.Equal([(Otter.Hash, 6216u)], OwnedOf(Assert.Single(session.Handle(Convert.FromHexString("02250001"), 1))).Records);
    }

    // A 0x226 as the client's reader 0x142171f50 takes it: route, records, worn entries, the skill slots and the list
    // after them (both empty here), the flags.
    static (List<(uint Hash, uint Id)> Records, List<InstanceShopPoe2.WornCosmetic> Worn, byte Flags) WornOf(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceShopPoe2.WornId, r.U16());
        Assert.Equal(0, r.U8());
        int n = r.U8();
        var records = new List<(uint, uint)>();
        for (int i = 0; i < n; i++)
        {
            r.U8();
            uint hash = r.U32(), id = r.U32();
            r.RawU64(); r.WStr(); r.WStr(); r.U8();
            Assert.Equal(0, r.U8());
            Assert.Equal(0, r.U8());
            records.Add((hash, id));
        }
        int w = r.U8();
        var worn = new List<InstanceShopPoe2.WornCosmetic>();
        for (int i = 0; i < w; i++)
        {
            byte slot = r.U8();
            uint id = r.U32(), hash = r.U32();
            Assert.Equal(0ul, r.RawU64());
            worn.Add(new(slot, id, hash, r.U8()));
        }
        Assert.Equal(0, r.U8());   // skill slots
        Assert.Equal(0, r.U8());   // the list at +0x60
        byte flags = r.U8();
        Assert.False(r.Short);
        Assert.Equal(m.Length, r.Position);
        return (records, worn, flags);
    }

    static byte[] Pick(byte slot, uint record, byte option = 0) =>
        new LoginWriter().U16(InstanceShopPoe2.PickCosmeticId).U8(0).U8(slot).U32(record).U8(option).ToArray();

    [Fact]
    public void The_worn_table_is_records_then_slot_entries_then_two_empty_lists_and_the_flags()
    {
        byte[] m = InstanceShopPoe2.Worn([Poe2Microtransactions.Record(Otter)], [new(18, 6216, Otter.Hash, 2)]);
        Assert.Equal("0226" + "00" + "01" + "00" + "52A7C304" + "00001848" + "0000000000000000" + "0000" + "0000" + "00" + "00" + "00"
            + "01" + "12" + "00001848" + "52A7C304" + "0000000000000000" + "02" + "00" + "00" + "01", Convert.ToHexString(m));
        Assert.Equal("0226" + "00" + "00" + "00" + "00" + "00" + "01", Convert.ToHexString(InstanceShopPoe2.Worn([], [])));
    }

    [Fact]
    public void Equipping_an_owned_pet_wears_it_saves_it_and_answers_the_worn_table()
    {
        Assert.Equal(((byte)18, 6216u, (byte)0), InstanceShopPoe2.ReadPickCosmetic(Pick(18, 6216)));
        Assert.True(InstanceSessionPoe2.CanFrame(InstanceShopPoe2.PickCosmeticId));
        var session = InWorld(0, owned: [Otter.Hash, Horns.Hash]);
        var saved = new List<IReadOnlyList<SavedCosmeticPoe2>>();
        session.SetUpCosmetics(null, saved.Add);

        var worn = WornOf(Assert.Single(session.Handle(Pick(18, 6216), 1)));

        Assert.Equal([(Otter.Hash, 6216u)], worn.Records);
        Assert.Equal([new InstanceShopPoe2.WornCosmetic(18, 6216, Otter.Hash)], worn.Worn);
        Assert.Equal(InstanceShopPoe2.WornDefaultFlags, worn.Flags);
        Assert.Equal([new SavedCosmeticPoe2(18, Otter.Hash)], Assert.Single(saved));
        Assert.Equal([new SavedCosmeticPoe2(18, Otter.Hash)], session.WornCosmetics);

        // A second slot, then the pet's slot emptied (record 0): every answer carries all the worn slots.
        Assert.Equal([18, 20], WornOf(Assert.Single(session.Handle(Pick(20, 101, 1), 2))).Worn.Select(w => (int)w.Slot));
        var after = WornOf(Assert.Single(session.Handle(Pick(18, 0), 3)));
        Assert.Equal([new InstanceShopPoe2.WornCosmetic(20, 101, Horns.Hash, 1)], after.Worn);
        Assert.Equal([new SavedCosmeticPoe2(20, Horns.Hash, 1)], saved[^1]);
        Assert.Equal(3, saved.Count);
    }

    [Theory]
    [InlineData(18, 101u + 1)]   // no row behind the record
    [InlineData(18, 6217u + 1)]  // a microtransaction not owned
    [InlineData(0, 6216u)]       // no slot 0
    [InlineData(61, 6216u)]      // past the client's table
    public void A_pick_that_cannot_be_worn_changes_nothing_and_answers_the_table_as_it_was(byte slot, uint record)
    {
        var session = InWorld(0, owned: [Otter.Hash]);
        var saved = new List<IReadOnlyList<SavedCosmeticPoe2>>();
        session.SetUpCosmetics([new(19, Otter.Hash)], saved.Add);

        var worn = WornOf(Assert.Single(session.Handle(Pick(slot, record), 1)));

        Assert.Equal([new InstanceShopPoe2.WornCosmetic(19, 6216, Otter.Hash)], worn.Worn);
        Assert.Empty(saved);
    }

    [Fact]
    public void Entering_an_area_sends_the_worn_table_only_when_something_owned_is_worn()
    {
        static IReadOnlyList<byte[]> Enter(IEnumerable<uint> owned, IEnumerable<SavedCosmeticPoe2> worn, bool lists = true)
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10) { SendOwnedLists = lists };
            session.SetUpShop(0, owned, Table, null);
            session.SetUpCosmetics(worn, null);
            return session.Handle(AreaGenerated, 0);
        }
        static bool HasWorn(IReadOnlyList<byte[]> m) => m.Any(a => a.Length > 2 && (a[0] << 8 | a[1]) == InstanceShopPoe2.WornId);

        var entered = Enter([Otter.Hash], [new(18, Otter.Hash)]);
        Assert.Equal([new InstanceShopPoe2.WornCosmetic(18, 6216, Otter.Hash)],
            WornOf(entered.Single(a => (a[0] << 8 | a[1]) == InstanceShopPoe2.WornId)).Worn);
        Assert.False(HasWorn(Enter([Otter.Hash], [])));
        Assert.False(HasWorn(Enter([], [new(18, Otter.Hash)])));   // saved but no longer owned
        Assert.False(HasWorn(Enter([Otter.Hash], [new(18, Otter.Hash)], lists: false)));
    }

    [Theory]
    [InlineData("/points 1000", InstanceShopPoe2.PointsAction.Add, 1000u)]
    [InlineData("/points +1,000", InstanceShopPoe2.PointsAction.Add, 1000u)]
    [InlineData("  /POINTS   2_500  ", InstanceShopPoe2.PointsAction.Add, 2500u)]
    [InlineData("/points set 7", InstanceShopPoe2.PointsAction.Set, 7u)]
    [InlineData("/points set 0", InstanceShopPoe2.PointsAction.Set, 0u)]
    [InlineData("/points", InstanceShopPoe2.PointsAction.Show, 0u)]
    [InlineData("/points 4294967295", InstanceShopPoe2.PointsAction.Add, uint.MaxValue)]
    [InlineData("/points 4294967296", InstanceShopPoe2.PointsAction.Add, uint.MaxValue)]
    [InlineData("/points 99999999999999999999999999", InstanceShopPoe2.PointsAction.Add, uint.MaxValue)]
    public void The_points_command_reads_the_amount_and_clamps_it_to_a_u32(string text, InstanceShopPoe2.PointsAction action, uint amount)
    {
        Assert.Equal((action, amount, (string?)null), InstanceShopPoe2.ParsePointsCommand(text));
    }

    [Theory]
    [InlineData("/points -5")]
    [InlineData("/points lots")]
    [InlineData("/points set")]
    [InlineData("/points 1.5")]
    public void A_malformed_amount_is_an_error(string text)
    {
        Assert.NotNull(InstanceShopPoe2.ParsePointsCommand(text)?.Error);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("/pointsx 5")]
    [InlineData("#/points 5")]
    public void Other_lines_are_not_the_points_command(string text)
    {
        Assert.Null(InstanceShopPoe2.ParsePointsCommand(text));
    }

    [Fact]
    public void Adding_stops_at_the_most_the_balance_holds()
    {
        Assert.Equal(uint.MaxValue, InstanceShopPoe2.Apply(InstanceShopPoe2.PointsAction.Add, uint.MaxValue - 5, 10));
        Assert.Equal(15u, InstanceShopPoe2.Apply(InstanceShopPoe2.PointsAction.Add, 5, 10));
        Assert.Equal(3u, InstanceShopPoe2.Apply(InstanceShopPoe2.PointsAction.Set, 5, 3));
        Assert.Equal(5u, InstanceShopPoe2.Apply(InstanceShopPoe2.PointsAction.Show, 5, 3));
    }

    [Fact]
    public void The_points_command_adds_saves_and_answers_with_a_chat_line_and_the_balance()
    {
        var saved = new List<(uint Points, IReadOnlyList<uint> Owned)>();
        var session = InWorld(10, saved: saved);

        var answers = session.Handle(Chat("/points 4294967290"), 1);

        Assert.Equal(2, answers.Count);
        Assert.Equal(InstanceShopPoe2.ChatLineId, answers[0][0] << 8 | answers[0][1]);
        Assert.Equal(uint.MaxValue, BalanceOf(answers[1]));
        Assert.Equal(uint.MaxValue, saved.Single().Points);
        Assert.Empty(saved.Single().Owned);
        // Showing the balance saves nothing.
        Assert.Equal(2, session.Handle(Chat("/points"), 2).Count);
        Assert.Single(saved);
    }

    [Fact]
    public void The_chat_line_is_the_route_then_PoE1s_line_with_an_empty_sender()
    {
        var r = new LoginReader(InstanceShopPoe2.ChatLine("Points: 5."));
        Assert.Equal(InstanceShopPoe2.ChatLineId, r.U16());
        Assert.Equal(0, r.U8());
        Assert.Equal("", r.WStr());
        Assert.Equal("Points: 5.", r.WStr());
        Assert.Equal("", r.WStr());
        Assert.Equal(0, r.U16());
        r.U8(); r.U8(); r.RawU64(); r.U8();
        Assert.Equal(0, r.U8());
        Assert.False(r.Short);
    }

    [Fact]
    public void A_malformed_points_command_only_answers_and_plain_chat_gets_nothing()
    {
        var saved = new List<(uint Points, IReadOnlyList<uint> Owned)>();
        var session = InWorld(10, saved: saved);

        Assert.Single(session.Handle(Chat("/points lots"), 1));
        Assert.Empty(session.Handle(Chat("hello"), 1));
        Assert.Equal(10u, session.ShopPoints);
        Assert.Empty(saved);
    }

    [Fact]
    public void The_table_finds_a_guild_item_by_its_personal_id_and_loads_from_its_file()
    {
        Assert.Equal(Otter, Table.Find("GuildBanditOtterPet"));
        Assert.Null(Table.Find("Nothing"));
        Assert.Equal(Otter, Table.ByHash(Otter.Hash));
        string path = Path.Combine(Path.GetTempPath(), $"mtx-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """[{"id":"BanditOtterPet","row":6215,"hash":1386726148,"name":"Bandit Otter Pet"}]""");
        try
        {
            var loaded = Poe2Microtransactions.Load(path);
            Assert.Equal(1, loaded.Count);
            Assert.Equal(Otter, loaded.Find("BanditOtterPet"));
        }
        finally { File.Delete(path); }
        Assert.Same(Poe2Microtransactions.Empty, Poe2Microtransactions.Load(path));
    }

    [Fact]
    public async Task Auth_saves_the_shop_with_the_account_and_resolve_returns_it()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"mtx-auth-{Guid.NewGuid():N}");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var peer = await listener.AcceptTcpClientAsync();
        var db = new SaveDatabase(Path.Combine(folder, "saves.db"));
        try
        {
            var accounts = new AccountService(new SqliteAccountStore(db));
            var account = accounts.Register("ShopAccount", "pw1234").Value!;
            accounts.CreateCharacter(account.Id, "ShopProbe", CharacterClass.Witch);
            accounts.CreateCharacter(account.Id, "ShopAlt", CharacterClass.Witch);
            var directory = new InstanceDirectory(new InstanceRegistry(), accounts);
            InstanceDirectory.LoginLink? link = null;
            var session = new LoginServerSession(accounts) { Assign = s => directory.AssignStart(s, link!) };
            link = new InstanceDirectory.LoginLink(peer.GetStream(), session.Keyring.Ciphers(1), session, "test", LoginDialect.Poe2V100);
            session.Handle(new AccountLogin(2, account.Name, new byte[32], AccountService.ClientPasswordDigest("pw1234"),
                new byte[32], false, false, 0x40, 0));
            var info = Assert.IsType<InstanceInfoPoe2>(Assert.Single(session.Handle(new PlayPoe2(0, [new(0, 0)]))));

            var set = directory.Handle(new() { Op = "set_shop", Ticket = info.U32_38, ShopPoints = 750, Microtransactions = [Otter.Hash, Horns.Hash, Otter.Hash] });
            var resolved = directory.Handle(new() { Op = "resolve", Ticket = info.U32_38 });

            Assert.True(set.Ok);
            Assert.Equal(750u, resolved.ShopPoints);
            Assert.Equal([Horns.Hash, Otter.Hash], resolved.Microtransactions);
            // The account's, not the character's: the other character sees them.
            Assert.Equal(750u, accounts.GetAccount(account.Id)!.Poe2ShopPoints);
            Assert.True(accounts.SetShop("ShopAlt", 5, []).Ok);
            Assert.Equal(5u, accounts.GetAccount(account.Id)!.Poe2ShopPoints);
            Assert.False(accounts.SetShop("Nobody", 5, []).Ok);

            // The worn cosmetics are the character's: one per slot, the last given wins.
            var wore = directory.Handle(new() { Op = "set_cosmetics", Ticket = info.U32_38,
                Cosmetics = [new(20, Horns.Hash), new(18, Otter.Hash, 1), new(20, Otter.Hash)] });
            Assert.True(wore.Ok);
            Assert.Equal([new SavedCosmeticPoe2(18, Otter.Hash, 1), new SavedCosmeticPoe2(20, Otter.Hash)],
                directory.Handle(new() { Op = "resolve", Ticket = info.U32_38 }).Cosmetics);
            Assert.Null(accounts.FindCharacter("ShopAlt")?.Poe2Cosmetics);
        }
        finally
        {
            db.Dispose();
            Directory.Delete(folder, recursive: true);
        }
    }

    // On by default since the crash's cause (the missing 0x229) is known; switched off, the lists request gets no answer,
    // a purchase sends only its result and the balance, and a pick is not answered.
    [Fact]
    public void The_owned_lists_are_sent_by_default_and_can_be_switched_off()
    {
        Assert.True(new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10).SendOwnedLists);
        var session = InWorld(100, owned: [Otter.Hash], sendLists: false);

        Assert.Empty(session.Handle(Convert.FromHexString("02250007"), 1));
        Assert.Equal(2, session.Handle(Purchase("BoneHornsHelmetAttachment", 10), 2).Count);
        Assert.Empty(session.Handle(Pick(18, 6216), 3));
    }
}

