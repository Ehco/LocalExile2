using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>Mystery boxes on build 26744644 (PORTING-POE2.md, wave 58; static, not yet seen live): a box or its bundle
/// bought from the shop (0x140) adds unopened box records (0x238), saved with the account ("set_mystery_boxes");
/// opening one (0x23a) rolls a prize, owns it and answers with the reveal (0x242), the prize's record (0x238) and the
/// box's removal (0x239).</summary>
public class MysteryBoxesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly Poe2MysteryBoxes.Prize Otter = new("BanditOtterPet", 6215, 1386726148);
    static readonly Poe2MysteryBoxes.Prize Horns = new("BoneHornsHelmetAttachment", 100, 725186138);
    static readonly Poe2MysteryBoxes.Box Allflame = new("MysteryPackCurseOfTheAllflameBox", "MysteryPackCurseOfTheAllflameBoxBundle", 5,
        7912, 459828111, "Curse of the Allflame Mystery Box", [Otter, Horns]);
    static readonly Poe2MysteryBoxes Boxes = new([Allflame]);
    static readonly Poe2Microtransactions Mtx = new([new("BanditOtterPet", 6215, 1386726148, "Bandit Otter Pet"),
        new("BoneHornsHelmetAttachment", 100, 725186138, "Bone Horns Helmet Attachment")]);

    static byte[] Purchase(string item, uint price, bool guild = false) =>
        new LoginWriter().U16(InstanceShopPoe2.PurchaseId).U8(0).WStr(item).WStr("").U32(price).U8((byte)(guild ? 1 : 0)).ToArray();

    static byte[] Open(uint id) => new LoginWriter().U16(InstanceMysteryBoxesPoe2.OpenId).U8(0).U32(id).ToArray();

    sealed class Saves
    {
        public readonly List<(uint Points, IReadOnlyList<uint> Owned)> Shop = [];
        public readonly List<IReadOnlyList<uint>> Boxes = [];
    }

    static InstanceSessionPoe2 InWorld(uint points, Saves? saves = null, IEnumerable<uint>? owned = null, IEnumerable<uint>? unopened = null,
        int seed = 1, bool sendLists = false)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10)
        {
            SendOwnedLists = sendLists, MysteryBoxRandom = new Random(seed),
        };
        session.SetUpShop(points, owned, Mtx, saves is null ? null : (p, o) => saves.Shop.Add((p, o)));
        session.SetUpMysteryBoxes(unopened, Boxes, saves is null ? null : b => saves.Boxes.Add(b));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static ushort ResultOf(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceShopPoe2.PurchaseResultId, r.U16());
        r.U8();
        return r.U16();
    }

    // A 0x238: its two list bytes, the record (hash, id) and the flag; the record is 0x227's.
    static (byte First, byte Second, uint Hash, uint Id, byte Flag) AddedOf(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceMysteryBoxesPoe2.RecordAddedId, r.U16());
        Assert.Equal(0, r.U8());
        byte first = r.U8(), second = r.U8();
        Assert.Equal(0, r.U8());
        uint hash = r.U32(), id = r.U32();
        Assert.Equal(0ul, r.RawU64());
        Assert.Equal("", r.WStr());
        Assert.Equal("", r.WStr());
        Assert.Equal(0, r.U8());
        Assert.Equal(0, r.U8());
        Assert.Equal(0, r.U8());
        byte flag = r.U8();
        Assert.False(r.Short);
        Assert.Equal(m.Length, r.Position);
        return (first, second, hash, id, flag);
    }

    [Fact]
    public void The_messages_have_their_static_layouts()
    {
        Assert.Equal(0x40000001u, InstanceMysteryBoxesPoe2.ReadOpen(Convert.FromHexString("023A0040000001")));
        Assert.Null(InstanceMysteryBoxesPoe2.ReadOpen(Convert.FromHexString("023A00400000")));
        Assert.Null(InstanceMysteryBoxesPoe2.ReadOpen(Convert.FromHexString("023B0040000001")));
        Assert.True(InstanceSessionPoe2.CanFrame(InstanceMysteryBoxesPoe2.OpenId));
        Assert.Equal("0242" + "00" + "52A1B144" + "0000000000000000", Convert.ToHexString(InstanceMysteryBoxesPoe2.Reveal(0x52A1B144)));
        Assert.Equal("0239" + "00" + "0000" + "40000002", Convert.ToHexString(InstanceMysteryBoxesPoe2.RecordRemoved(0x40000002)));
        Assert.Equal("0239" + "00" + "0100" + "00000007",
            Convert.ToHexString(InstanceMysteryBoxesPoe2.RecordRemoved(7, InstanceMicrotransactions.StoreOwned)));
        var added = AddedOf(InstanceMysteryBoxesPoe2.RecordAdded(new(0x1b6845cf, 0x40000000), InstanceMicrotransactions.StoreOwned, flag: true));
        Assert.Equal(((byte)1, (byte)0, 0x1b6845cfu, 0x40000000u, (byte)1), added);
    }

    [Fact]
    public void Split_measures_the_open_request()
    {
        byte[] open = Open(0x40000000), balance = Convert.FromHexString("014400");
        var messages = InstanceSessionPoe2.Split([.. open, .. balance], out int rest, Poe2WireIds.Client055f);
        Assert.Equal([open, balance], messages);
        Assert.Equal(open.Length + balance.Length, rest);
    }

    [Fact]
    public void Buying_a_box_pays_adds_an_unopened_box_record_and_saves()
    {
        var saves = new Saves();
        var session = InWorld(120, saves);

        var answers = session.Handle(Purchase("MysteryPackCurseOfTheAllflameBox", 50), 1);

        Assert.Equal(3, answers.Count);
        Assert.Equal(InstanceShopPoe2.Success, ResultOf(answers[^1]));
        // The box's record, the balance, then the result (the 0x141 handler refreshes the shop page at once).
        Assert.Equal(InstanceShopPoe2.BalanceId, (ushort)(answers[1][0] << 8 | answers[1][1]));
        Assert.Equal(((byte)0, (byte)0, Allflame.Hash, InstanceMysteryBoxesPoe2.FirstBoxRecordId, (byte)0), AddedOf(answers[0]));
        Assert.Equal(70u, session.ShopPoints);
        Assert.Equal([Allflame.Hash], session.UnopenedMysteryBoxes);
        Assert.Empty(session.OwnedMicrotransactions);
        Assert.Equal(70u, Assert.Single(saves.Shop).Points);
        Assert.Equal([Allflame.Hash], Assert.Single(saves.Boxes));
    }

    [Fact]
    public void A_bundle_adds_its_count_of_boxes_each_its_own_record()
    {
        var session = InWorld(300);

        var answers = session.Handle(Purchase("MysteryPackCurseOfTheAllflameBoxBundle", 250), 1);

        Assert.Equal(2 + 5, answers.Count);
        Assert.Equal(Enumerable.Range(0, 5).Select(i => InstanceMysteryBoxesPoe2.FirstBoxRecordId + (uint)i),
            answers.Take(5).Select(a => AddedOf(a).Id));
        Assert.Equal(Enumerable.Repeat(Allflame.Hash, 5), session.UnopenedMysteryBoxes);
        Assert.Equal(50u, session.ShopPoints);
    }

    [Theory]
    [InlineData(40u, false)]
    [InlineData(100u, true)]
    public void A_box_is_refused_without_the_points_or_for_the_guild(uint points, bool guild)
    {
        var saves = new Saves();
        var session = InWorld(points, saves);

        var answers = session.Handle(Purchase("MysteryPackCurseOfTheAllflameBox", 50, guild), 1);

        Assert.Equal(InstanceShopPoe2.NotEnoughPoints, ResultOf(Assert.Single(answers)));
        Assert.Equal(points, session.ShopPoints);
        Assert.Empty(session.UnopenedMysteryBoxes);
        Assert.Empty(saves.Shop);
        Assert.Empty(saves.Boxes);
    }

    [Fact]
    public void Opening_a_box_reveals_and_owns_the_prize_and_removes_the_box()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, unopened: [Allflame.Hash, Allflame.Hash]);
        uint first = InstanceMysteryBoxesPoe2.FirstBoxRecordId;

        var answers = session.Handle(Open(first + 1), 1);

        Assert.Equal(4, answers.Count);
        var r = new LoginReader(answers[0]);
        Assert.Equal(InstanceMysteryBoxesPoe2.RevealId, r.U16());
        r.U8();
        uint prize = r.U32();
        Assert.Contains(prize, new[] { Otter.Hash, Horns.Hash });
        var p = prize == Otter.Hash ? Otter : Horns;
        Assert.Equal(((byte)0, (byte)0, prize, (uint)p.Row + 1, (byte)0), AddedOf(answers[1]));
        Assert.Equal(((byte)1, (byte)0, prize, (uint)p.Row + 1, (byte)0), AddedOf(answers[2]));
        Assert.Equal(InstanceMysteryBoxesPoe2.RecordRemoved(first + 1), answers[3]);
        Assert.Equal([prize], session.OwnedMicrotransactions);
        Assert.Equal([Allflame.Hash], session.UnopenedMysteryBoxes);
        Assert.Equal([prize], Assert.Single(saves.Shop).Owned);
        Assert.Equal([Allflame.Hash], Assert.Single(saves.Boxes));
    }

    [Fact]
    public void An_owned_prize_is_not_rolled_while_another_is_left()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var session = InWorld(0, owned: [Otter.Hash], unopened: [Allflame.Hash], seed: seed);
            var answers = session.Handle(Open(InstanceMysteryBoxesPoe2.FirstBoxRecordId), 1);
            Assert.Equal(InstanceMysteryBoxesPoe2.Reveal(Horns.Hash), answers[0]);
        }
    }

    [Fact]
    public void With_every_prize_owned_the_box_still_opens_and_grants_nothing_new()
    {
        var session = InWorld(0, owned: [Otter.Hash, Horns.Hash], unopened: [Allflame.Hash]);

        var answers = session.Handle(Open(InstanceMysteryBoxesPoe2.FirstBoxRecordId), 1);

        Assert.Equal(2, answers.Count);
        Assert.Equal(InstanceMysteryBoxesPoe2.RevealId, (ushort)(answers[0][0] << 8 | answers[0][1]));
        Assert.Equal(InstanceMysteryBoxesPoe2.RecordRemoved(InstanceMysteryBoxesPoe2.FirstBoxRecordId), answers[1]);
        Assert.Empty(session.UnopenedMysteryBoxes);
    }

    [Fact]
    public void Opening_a_record_that_is_no_unopened_box_does_nothing()
    {
        var saves = new Saves();
        var session = InWorld(0, saves, unopened: [Allflame.Hash]);

        Assert.Empty(session.Handle(Open(6216), 1));
        Assert.Empty(session.Handle(Open(InstanceMysteryBoxesPoe2.FirstBoxRecordId + 7), 2));
        Assert.Equal([Allflame.Hash], session.UnopenedMysteryBoxes);
        Assert.Empty(saves.Boxes);
    }

    [Fact]
    public void Saved_boxes_the_table_does_not_know_are_dropped()
    {
        var session = InWorld(0, unopened: [Allflame.Hash, 12345u]);
        Assert.Equal([Allflame.Hash], session.UnopenedMysteryBoxes);
    }

    [Fact]
    public void The_records_list_carries_the_boxes_and_the_store_list_does_not()
    {
        var session = InWorld(0, owned: [Otter.Hash], unopened: [Allflame.Hash], sendLists: true);

        var answers = session.Handle(Convert.FromHexString("02250003"), 1);

        Assert.Equal(2, answers.Count);
        Assert.Contains(BitConverter.ToString(BitConverter.GetBytes(Allflame.Hash).Reverse().ToArray()).Replace("-", ""),
            Convert.ToHexString(answers[0]));
        Assert.DoesNotContain(BitConverter.ToString(BitConverter.GetBytes(Allflame.Hash).Reverse().ToArray()).Replace("-", ""),
            Convert.ToHexString(answers[1]));
    }

    [Fact]
    public void Without_the_box_table_a_box_is_refused_as_before()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10);
        session.SetUpShop(100, null, Mtx, null);
        session.Handle(AreaGenerated, 0);

        var answers = session.Handle(Purchase("MysteryPackCurseOfTheAllflameBox", 50), 1);

        Assert.Equal(InstanceShopPoe2.DoesNotExist, ResultOf(Assert.Single(answers)));
    }

    [Fact]
    public void The_roll_follows_the_weights()
    {
        var box = Allflame with { Prizes = [Otter with { Weight = 3 }, Horns with { Weight = 1 }] };
        var random = new Random(7);
        int otters = Enumerable.Range(0, 4000).Count(_ => Poe2MysteryBoxes.Roll(box, new HashSet<uint>(), random) == box.Prizes[0]);
        Assert.InRange(otters, 2800, 3200);
        Assert.Equal(box.Prizes[1], Poe2MysteryBoxes.Roll(box with { Prizes = [Otter with { Weight = 0 }, Horns] }, new HashSet<uint>(), random));
    }

    [Fact]
    public void The_table_finds_boxes_and_bundles_and_loads_from_its_file()
    {
        Assert.Equal((Allflame, 1), Boxes.Find("MysteryPackCurseOfTheAllflameBox"));
        Assert.Equal((Allflame, 5), Boxes.Find("MysteryPackCurseOfTheAllflameBoxBundle"));
        Assert.Null(Boxes.Find("BanditOtterPet"));
        Assert.Same(Allflame, Boxes.ByHash(Allflame.Hash));
        string path = Path.Combine(Path.GetTempPath(), $"mbox-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            [{"id":"MysteryPackCurseOfTheAllflameBox","bundle":"MysteryPackCurseOfTheAllflameBoxBundle","bundleCount":5,"row":7912,
              "hash":459828111,"name":"Curse of the Allflame Mystery Box","prizes":[{"id":"BanditOtterPet","row":6215,"hash":1386726148,"weight":1}]},
             {"id":"Empty","bundle":"","bundleCount":0,"row":1,"hash":2,"name":"","prizes":[]}]
            """);
        try
        {
            var loaded = Poe2MysteryBoxes.Load(path);
            Assert.Equal(1, loaded.Count);
            var (box, count) = loaded.Find("MysteryPackCurseOfTheAllflameBoxBundle")!.Value;
            Assert.Equal(5, count);
            Assert.Equal([Otter], box.Prizes);
            Assert.Null(loaded.Find("Empty"));
        }
        finally { File.Delete(path); }
        Assert.Same(Poe2MysteryBoxes.Empty, Poe2MysteryBoxes.Load(path));
    }

    [Fact]
    public async Task Auth_saves_the_boxes_with_the_account_and_resolve_returns_them()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"mbox-auth-{Guid.NewGuid():N}");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var peer = await listener.AcceptTcpClientAsync();
        var db = new SaveDatabase(Path.Combine(folder, "saves.db"));
        try
        {
            var accounts = new AccountService(new SqliteAccountStore(db));
            var account = accounts.Register("BoxAccount", "pw1234").Value!;
            accounts.CreateCharacter(account.Id, "BoxProbe", CharacterClass.Witch);
            var directory = new InstanceDirectory(new InstanceRegistry(), accounts);
            InstanceDirectory.LoginLink? link = null;
            var session = new LoginServerSession(accounts) { Assign = s => directory.AssignStart(s, link!) };
            link = new InstanceDirectory.LoginLink(peer.GetStream(), session.Keyring.Ciphers(1), session, "test", LoginDialect.Poe2V100);
            session.Handle(new AccountLogin(2, account.Name, new byte[32], AccountService.ClientPasswordDigest("pw1234"),
                new byte[32], false, false, 0x40, 0));
            var info = Assert.IsType<InstanceInfoPoe2>(Assert.Single(session.Handle(new PlayPoe2(0, [new(0, 0)]))));

            var set = directory.Handle(new() { Op = "set_mystery_boxes", Ticket = info.U32_38, MysteryBoxes = [Allflame.Hash, Allflame.Hash] });
            // The shop's own save leaves the boxes alone.
            directory.Handle(new() { Op = "set_shop", Ticket = info.U32_38, ShopPoints = 5, Microtransactions = [Otter.Hash] });
            var resolved = directory.Handle(new() { Op = "resolve", Ticket = info.U32_38 });

            Assert.True(set.Ok);
            Assert.Equal([Allflame.Hash, Allflame.Hash], resolved.MysteryBoxes);
            Assert.Equal([Otter.Hash], resolved.Microtransactions);
            Assert.False(accounts.SetMysteryBoxes("Nobody", []).Ok);
        }
        finally
        {
            db.Dispose();
            Directory.Delete(folder, recursive: true);
        }
    }
}
