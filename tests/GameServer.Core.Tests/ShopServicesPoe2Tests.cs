using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>The shop's account services on build 26744644 (PORTING-POE2.md, wave 59; static, not yet seen live): Extra
/// Character Slots bought in game (0x140 → 0x141, saved by "set_character_slots") and counted by the login's 0x15, and
/// the character screen's rename (login 0x3d → 0x3e).</summary>
public class ShopServicesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly TokenLoginPoe2 SteamLogin = new(0, new byte[32], new byte[32], 0, new byte[159]);

    static byte[] Purchase(string item, uint price, bool guild = false) =>
        new LoginWriter().U16(InstanceShopPoe2.PurchaseId).U8(0).WStr(item).WStr("").U32(price).U8((byte)(guild ? 1 : 0)).ToArray();

    static InstanceSessionPoe2 InWorld(uint points, int baseSlots, int bought, List<(int Slots, uint Points)>? saved,
        List<(uint Points, IReadOnlyList<uint> Owned)>? shopSaved = null, bool setUp = true)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), walkSpeed: 10);
        session.SetUpShop(points, null, Poe2Microtransactions.Empty, shopSaved is null ? null : (p, o) => shopSaved.Add((p, o)));
        if (setUp) session.SetUpAccountServices(baseSlots, bought, saved is null ? null : (s, p) => saved.Add((s, p)));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static ushort ResultOf(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceShopPoe2.PurchaseResultId, r.U16());
        Assert.Equal(0, r.U8());
        return r.U16();
    }

    static uint BalanceOf(byte[] m)
    {
        var r = new LoginReader(m);
        Assert.Equal(InstanceShopPoe2.BalanceId, r.U16());
        Assert.Equal(0, r.U8());
        return r.U32();
    }

    // Through the PoE2 codec both ways, as GameServer.Auth does it (minus encryption).
    static List<ILoginMessage> RoundTrip(LoginServerSession session, ILoginMessage request)
    {
        var up = new LoginMessageStream(LoginDirection.ClientToServer, LoginDialect.Poe2).Push(LoginMessage.Encode(request));
        var replies = session.Handle(Assert.Single(up));
        var down = new LoginMessageStream(LoginDirection.ServerToClient, LoginDialect.Poe2).Push([.. replies.SelectMany(LoginMessage.Encode)]);
        Assert.Equal(replies.Count, down.Count);
        return down;
    }

    [Theory]
    [InlineData("CharacterSlot", 30u, 1)]
    [InlineData("CharacterSlotBundle", 180u, 10)]
    public void A_character_slot_pays_the_price_adds_the_slots_and_saves_both_in_one_call(string item, uint price, int slots)
    {
        var saved = new List<(int Slots, uint Points)>();
        var shopSaved = new List<(uint Points, IReadOnlyList<uint> Owned)>();
        var session = InWorld(200, 24, 2, saved, shopSaved);

        var answers = session.Handle(Purchase(item, price), 1);

        Assert.Equal(2, answers.Count);
        Assert.Equal(InstanceShopPoe2.Success, ResultOf(answers[^1]));
        Assert.Equal(200 - price, BalanceOf(answers[0]));
        Assert.Equal(200 - price, session.ShopPoints);
        Assert.Equal(2 + slots, session.BoughtCharacterSlots);
        Assert.Equal([(2 + slots, 200 - price)], saved);
        // Not a cosmetic: nothing owned, no "set_shop".
        Assert.Empty(session.OwnedMicrotransactions);
        Assert.Empty(shopSaved);
    }

    [Theory]
    [InlineData(20u, 24, 0, "CharacterSlot", 30u, InstanceShopPoe2.NotEnoughPoints)]
    [InlineData(500u, 24, 231, "CharacterSlot", 30u, InstanceShopServicesPoe2.TooManyCharacterSlots)]
    [InlineData(500u, 24, 222, "CharacterSlotBundle", 180u, InstanceShopServicesPoe2.TooManyCharacterSlots)]
    public void A_character_slot_the_account_cannot_have_is_refused_and_changes_nothing(uint points, int baseSlots, int bought,
        string item, uint price, ushort code)
    {
        var saved = new List<(int Slots, uint Points)>();
        var session = InWorld(points, baseSlots, bought, saved);

        Assert.Equal(code, ResultOf(Assert.Single(session.Handle(Purchase(item, price), 1))));
        Assert.Equal(points, session.ShopPoints);
        Assert.Equal(bought, session.BoughtCharacterSlots);
        Assert.Empty(saved);
    }

    [Fact]
    public void The_last_slot_up_to_255_is_sold()
    {
        var saved = new List<(int Slots, uint Points)>();
        var session = InWorld(30, 24, 230, saved);

        Assert.Equal(InstanceShopPoe2.Success, ResultOf(session.Handle(Purchase("CharacterSlot", 30), 1)[^1]));
        Assert.Equal([(231, 0u)], saved);
    }

    [Fact]
    public void Without_the_accounts_slots_a_character_slot_is_refused()
    {
        var session = InWorld(100, 0, 0, null, setUp: false);

        Assert.Equal(InstanceShopPoe2.DoesNotExist, ResultOf(Assert.Single(session.Handle(Purchase("CharacterSlot", 30), 1))));
        Assert.Equal(100u, session.ShopPoints);
    }

    [Fact]
    public void Guild_member_slots_are_refused_as_every_guild_item_is()
    {
        var saved = new List<(int Slots, uint Points)>();
        var session = InWorld(500, 24, 0, saved);

        Assert.Equal(InstanceShopPoe2.NotEnoughPoints, ResultOf(Assert.Single(session.Handle(Purchase("GuildMemberSlotBundle", 100, guild: true), 1))));
        Assert.Equal(500u, session.ShopPoints);
        Assert.Empty(saved);
    }

    [Fact]
    public void A_poe2_slot_does_not_raise_the_poe1_list_or_creation_limit()
    {
        var accounts = new AccountService(new JsonAccountStore(), maxCharacters: 1);
        var account = accounts.Register("shared", "pw1234").Value!;
        Assert.True(accounts.CreateCharacter(account.Id, "Wanderer", CharacterClass.Witch).Ok);
        Assert.True(accounts.SetCharacterSlots("Wanderer", 1, 70).Ok);

        var poe1 = new LoginServerSession(accounts);
        poe1.Handle(new AccountLogin(2, "shared", new byte[32], AccountService.ClientPasswordDigest("pw1234"),
            new byte[32], false, false, 0x40, 0));
        var list = Assert.IsType<List15>(Assert.Single(poe1.Handle(new EmptyMessage(0x18))));
        Assert.Single(list.Entries);
        Assert.Equal(1, list.B29);
        var result = Assert.Single(poe1.Handle(new CreateCharacter("Second", "Standard", 0, 0, "DexDefault", new byte[32])));
        Assert.Equal(LoginServerSession.ResultTooManyCharacters, Assert.IsType<CreateCharacterResult>(result).Result);
        Assert.Single(accounts.Characters(account.Id));
    }

    [Fact]
    public void Bought_slots_raise_the_accounts_limit_and_the_character_lists_slot_count()
    {
        var accounts = new AccountService(new JsonAccountStore(), maxCharacters: 2);
        var session = new LoginServerSession(accounts) { SteamAccount = "steam", SteamCharacter = "Wanderer" };
        RoundTrip(session, SteamLogin);
        var id = session.Account!.Id;
        Assert.True(accounts.CreateCharacter(id, "Second", CharacterClass.Ranger).Ok);
        var create = new CreateCharacterPoe2("Third", "Standard", 0, 0, 0, "DexIntFourBDefault", new byte[32]);
        Assert.Equal(LoginServerSession.ResultTooManyCharacters, Assert.IsType<CreateCharacterResultPoe2>(Assert.Single(RoundTrip(session, create))).Result);
        Assert.Equal(2, Assert.IsType<CharacterListPoe2>(Assert.Single(RoundTrip(session, new U32Message(0x18, 0)))).B29);

        Assert.True(accounts.SetCharacterSlots("Wanderer", 1, 70).Ok);

        Assert.Equal(3, accounts.MaxCharactersOf(id));
        Assert.Equal(70u, accounts.GetAccount(id)!.Poe2ShopPoints);
        Assert.Equal(3, Assert.IsType<CharacterListPoe2>(Assert.Single(RoundTrip(session, new U32Message(0x18, 0)))).B29);
        Assert.Equal(LoginServerSession.ResultOk, Assert.IsType<CreateCharacterResultPoe2>(RoundTrip(session, create)[1]).Result);
        // At most 255 slots in all, the most 0x15's byte and the client's TooManyCharacterSlots allow.
        Assert.True(accounts.SetCharacterSlots("Wanderer", 1000, 0).Ok);
        Assert.Equal(253, accounts.GetAccount(id)!.Poe2CharacterSlots);
        Assert.Equal(AccountService.CharacterSlotLimit, accounts.MaxCharactersOf(id));
        Assert.False(accounts.SetCharacterSlots("Nobody", 1, 0).Ok);
    }

    [Fact]
    public async Task Auth_saves_the_slots_and_points_together_and_resolve_returns_them()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"svc-auth-{Guid.NewGuid():N}");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var peer = await listener.AcceptTcpClientAsync();
        var db = new SaveDatabase(Path.Combine(folder, "saves.db"));
        try
        {
            var accounts = new AccountService(new SqliteAccountStore(db));
            var account = accounts.Register("SlotAccount", "pw1234").Value!;
            accounts.CreateCharacter(account.Id, "SlotProbe", CharacterClass.Witch);
            var directory = new InstanceDirectory(new InstanceRegistry(), accounts);
            InstanceDirectory.LoginLink? link = null;
            var session = new LoginServerSession(accounts) { Assign = s => directory.AssignStart(s, link!) };
            link = new InstanceDirectory.LoginLink(peer.GetStream(), session.Keyring.Ciphers(1), session, "test");
            session.Handle(new AccountLogin(2, account.Name, new byte[32], AccountService.ClientPasswordDigest("pw1234"),
                new byte[32], false, false, 0x40, 0));
            var info = Assert.IsType<InstanceInfo>(Assert.Single(session.Handle(new U8U32(0, 0))));

            var before = directory.Handle(new() { Op = "resolve", Ticket = info.U32_38 });
            var set = directory.Handle(new() { Op = "set_character_slots", Ticket = info.U32_38, CharacterSlots = 10, ShopPoints = 20 });
            var resolved = directory.Handle(new() { Op = "resolve", Ticket = info.U32_38 });

            Assert.Equal((0, 24), (before.CharacterSlots, before.CharacterSlotBase));
            Assert.True(set.Ok);
            Assert.Equal((10, 20u), (set.CharacterSlots, set.ShopPoints));
            Assert.Equal((10, 24, 20u), (resolved.CharacterSlots, resolved.CharacterSlotBase, resolved.ShopPoints));
            Assert.Equal(34, accounts.MaxCharactersOf(account.Id));
        }
        finally
        {
            db.Dispose();
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_rename_is_two_utf8_strings_the_play_flag_and_the_record_and_its_result_a_u16_a_flag_and_the_record()
    {
        // Writer 0x1420f4a30: id, u16 length + UTF-8 old name, the same for the new name, u8 +0x50, u32 +0x54.
        byte[] wire = LoginMessage.Encode(new RenameCharacterPoe2("Old", "Néw", true, 7));
        Assert.Equal("003D" + "0003" + "4F6C64" + "0004" + "4EC3A977" + "01" + "00000007", Convert.ToHexString(wire));
        Assert.True(LoginCodec.TryDecode(LoginDirection.ClientToServer, wire, out var m, out int n, LoginDialect.Poe2));
        Assert.Equal(wire.Length, n);
        Assert.Equal(new RenameCharacterPoe2("Old", "Néw", true, 7), m);

        // Reader 0x14215efc0: u16 → +0x14 (result), u8 → +0x16 (play), u32 → +0x10 (record).
        byte[] result = LoginMessage.Encode(new RenameCharacterResultPoe2(21, true, 7));
        Assert.Equal("003E" + "0015" + "01" + "00000007", Convert.ToHexString(result));
        Assert.True(LoginCodec.TryDecode(LoginDirection.ServerToClient, result, out var back, out _, LoginDialect.Poe2));
        Assert.Equal(new RenameCharacterResultPoe2(21, true, 7), back);
    }

    [Theory]
    [InlineData("Wanderer", "Renamed", LoginServerSession.ResultOk)]
    [InlineData("wanderer", "WANDERER", LoginServerSession.ResultOk)]
    [InlineData("Wanderer", "Other", LoginServerSession.ResultCharacterNameTaken)]
    [InlineData("Wanderer", "Ab", LoginServerSession.ResultCharacterNameTooShort)]
    [InlineData("Wanderer", "ThisNameIsFarTooLongToUse", LoginServerSession.ResultCharacterNameTooLong)]
    [InlineData("Wanderer", "Bad Name", LoginServerSession.ResultCharacterNameInvalid)]
    [InlineData("Nobody", "Renamed", LoginServerSession.ResultCharacterDoesNotExist)]
    [InlineData("Alien", "Renamed", LoginServerSession.ResultCharacterDoesNotExist)]
    public void The_rename_renames_the_accounts_character_or_answers_why_not(string oldName, string newName, ushort code)
    {
        var accounts = new AccountService(new JsonAccountStore());
        var alice = accounts.Register("alice", "pw1234").Value!;
        accounts.CreateCharacter(alice.Id, "Alien", CharacterClass.Ranger);
        var session = new LoginServerSession(accounts) { SteamAccount = "steam", SteamCharacter = "Wanderer" };
        RoundTrip(session, SteamLogin);
        accounts.CreateCharacter(session.Account!.Id, "Other", CharacterClass.Ranger);
        var before = accounts.Characters(session.Account.Id).Select(c => c.Id).ToList();

        var reply = Assert.IsType<RenameCharacterResultPoe2>(Assert.Single(RoundTrip(session, new RenameCharacterPoe2(oldName, newName, true, 0))));

        Assert.Equal(new RenameCharacterResultPoe2(code, true, 0), reply);
        var names = accounts.Characters(session.Account.Id).Select(c => c.Name).ToList();
        Assert.Equal(code == LoginServerSession.ResultOk ? [newName, "Other"] : ["Wanderer", "Other"], names);
        Assert.Equal(before, accounts.Characters(session.Account.Id).Select(c => c.Id));
        Assert.NotNull(accounts.FindCharacter("Alien"));
    }

    [Fact]
    public void The_sqlite_store_moves_the_gateways_save_with_the_name()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"svc-rename-{Guid.NewGuid():N}");
        var db = new SaveDatabase(Path.Combine(folder, "saves.db"));
        try
        {
            var accounts = new AccountService(new SqliteAccountStore(db));
            var account = accounts.Register("RenameAccount", "pw1234").Value!;
            var c = accounts.CreateCharacter(account.Id, "Before", CharacterClass.Witch).Value!;
            db.Put(SaveDatabase.Table.Characters, "Before", "{\"save\":1}");
            db.Put(SaveDatabase.Table.Characters, "After", "{\"stale\":1}");

            Assert.True(accounts.RenameCharacter(account.Id, "Before", "After").Ok);

            Assert.Equal(c.Id, accounts.FindCharacter("After")!.Id);
            Assert.Null(accounts.FindCharacter("Before"));
            Assert.Equal("{\"save\":1}", db.Get(SaveDatabase.Table.Characters, "After"));
            Assert.Null(db.Get(SaveDatabase.Table.Characters, "Before"));
        }
        finally
        {
            db.Dispose();
            Directory.Delete(folder, recursive: true);
        }
    }
}
