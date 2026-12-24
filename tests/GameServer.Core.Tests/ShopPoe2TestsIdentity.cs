using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>Whose vendor stock a character sees when several share a vendor or, in turn, a name: characters in a disposable
/// database, entered through Auth's own login and ticket directory.</summary>
public sealed class ShopPoe2TestsIdentity : IDisposable
{
    const string Renly = "Metadata/NPC/Four_Act1/Renly";
    static readonly ushort Row = Poe2Shops.ShopRow(Renly);
    static readonly string[] Full = ["Weapons", "Armour"], Depleted = ["Armour"];

    readonly string _folder = Path.Combine(Path.GetTempPath(), $"stock-{Guid.NewGuid():N}");
    readonly SaveDatabase _db;
    readonly AccountService _accounts;
    readonly InstanceDirectory _directory;
    readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    readonly TcpClient _socket = new();
    readonly Poe2VendorStockStore _kept = new();

    public ShopPoe2TestsIdentity()
    {
        _db = new SaveDatabase(Path.Combine(_folder, "saves.db"));
        _accounts = new AccountService(new SqliteAccountStore(_db));
        _directory = new InstanceDirectory(new InstanceRegistry(), _accounts);
        _listener.Start();
        _socket.Connect((IPEndPoint)_listener.LocalEndpoint);
        foreach (var (account, characters) in new[] { ("Shared", new[] { "First", "Second" }), ("Other", ["Stranger"]) })
        {
            _accounts.Register(account, "pw1234");
            foreach (string name in characters) Create(account, name);
        }
    }

    public void Dispose()
    {
        _socket.Dispose();
        _listener.Dispose();
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    Guid Create(string account, string name)
    {
        var made = _accounts.CreateCharacter(_accounts.Login(account, "pw1234").Value!.AccountId, name, CharacterClass.Witch);
        Assert.True(made.Ok);
        return made.Value!.Id;
    }

    void Delete(string name)
    {
        var c = _accounts.FindCharacter(name)!;
        Assert.True(_accounts.DeleteCharacter(c.AccountId, c.Id).Ok);
    }

    // The character logs in and enters: the stocks the Gateway gives its session.
    Poe2VendorStocks Enter(string name)
    {
        var character = _accounts.FindCharacter(name)!;
        string account = _accounts.GetAccount(character.AccountId)!.Name;
        InstanceDirectory.LoginLink? link = null;
        var login = new LoginServerSession(_accounts) { Assign = s => _directory.AssignStart(s, link!) };
        link = new(_socket.GetStream(), login.Keyring.Ciphers(1), login, "test", LoginDialect.Poe2V100);
        login.Handle(new AccountLogin(2, account, new byte[32], AccountService.ClientPasswordDigest("pw1234"), new byte[32], false, false, 0x40, 0));
        uint index = (uint)_accounts.Characters(character.AccountId).ToList().FindIndex(c => c.Id == character.Id);
        var info = Assert.IsType<InstanceInfoPoe2>(Assert.Single(login.Handle(new PlayPoe2(0, [new(index, 0)]))));
        var resolved = _directory.Handle(new() { Op = "resolve", Ticket = info.U32_38 });
        Assert.Equal((true, name, character.Id), (resolved.Ok, resolved.Character, resolved.CharacterId));
        return _kept.Of(resolved.CharacterId, resolved.Character!, resolved.Account, resolved.AccountCharacters);
    }

    // Opens the vendor's window at this level, buying the only weapon or nothing; the tabs left.
    string[] Visit(string name, bool buy = false, int level = 1)
    {
        var stocks = Enter(name);
        var session = ShopPoe2Tests.AtVendor(Renly, out _, stocks: stocks, experience: (uint)(level - 1) * 100);
        Assert.Equal(level, session.Level);
        if (buy) session.Handle(ShopPoe2Tests.Buy(0x10000, 0, 0), 2);
        Assert.Equal(level, stocks.Get(Row)!.Level);
        return [.. stocks.Get(Row)!.Tabs.Select(t => t.Name)];
    }

    [Fact]
    public void A_purchase_shows_on_the_characters_next_visit_and_to_nobody_else()
    {
        Assert.Equal(Depleted, Visit("First", buy: true));

        Assert.Equal(Full, Visit("Second"));
        Assert.Equal(Full, Visit("Stranger"));
        Assert.Equal(Depleted, Visit("First"));
    }

    [Fact]
    public void A_returning_character_gets_one_refresh_per_level_gained()
    {
        Visit("First");
        Visit("First", level: 3);
        var stock = Enter("First").Get(Row);

        Visit("First", level: 3);
        Assert.Same(stock, Enter("First").Get(Row));
        Visit("First", level: 4);
        Assert.NotSame(stock, Enter("First").Get(Row));
    }

    [Fact]
    public void A_new_character_with_a_deleted_ones_name_starts_with_a_full_stock_of_its_level()
    {
        Visit("First", buy: true);
        Visit("First", level: 50);
        Delete("First");
        Create("Shared", "First");

        Assert.Equal(Full, Visit("First"));
    }

    [Fact]
    public void A_renamed_character_keeps_its_stock_and_does_not_leave_it_to_its_old_name()
    {
        Visit("First", buy: true);
        var first = _accounts.FindCharacter("First")!;
        Assert.True(_accounts.RenameCharacter(first.AccountId, "First", "Renamed").Ok);
        Create("Other", "First");

        Assert.Equal(Full, Visit("First"));
        Assert.Equal(Depleted, Visit("Renamed"));
    }

    [Fact]
    public void A_deleted_characters_stock_goes_when_its_account_enters_again()
    {
        Visit("First", buy: true);
        Visit("Second", buy: true);
        Visit("Stranger", buy: true);
        var (second, stranger) = (_accounts.FindCharacter("Second")!.Id, _accounts.FindCharacter("Stranger")!.Id);
        Delete("First");

        Assert.Equal(Depleted, Visit("Stranger"));   // another account says nothing about this one's
        Assert.Equal(3, _kept.Characters.Count);
        Assert.Equal(Depleted, Visit("Second"));
        Assert.Equal(new[] { second, stranger }.Order(), _kept.Characters.Order());
        Assert.Equal(Depleted, Visit("Stranger"));
    }

    [Fact]
    public void A_character_without_an_id_is_kept_by_name_apart_from_one_that_has_it()
    {
        var unknown = _kept.Of(null, "First");

        Assert.Same(unknown, _kept.Of(null, "First"));
        Assert.NotSame(unknown, _kept.Of(null, "Second"));
        Assert.NotSame(unknown, Enter("First"));
    }
}
