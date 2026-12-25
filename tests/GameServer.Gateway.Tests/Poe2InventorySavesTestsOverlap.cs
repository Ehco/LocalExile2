extern alias auth;

using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;
using InstanceDirectory = auth::InstanceDirectory;

namespace GameServer.Gateway.Tests;

/// <summary>Two sessions of one account at the same time, on Auth's own ticket directory and a disposable database. Auth
/// gives every login a ticket and keeps the old ones, so an earlier session can still save after a later one loaded the
/// character or the stash it shares.</summary>
public sealed class Poe2InventorySavesTestsOverlap : IDisposable
{
    const uint Tab = 0x800, GuildTab = 0x900;
    static readonly SavedItem Coin = new(1, 0, 0, 123, 4), Gem = new(1, 2, 0, 456, 1);

    readonly string _folder = Path.Combine(Path.GetTempPath(), $"overlap-{Guid.NewGuid():N}");
    readonly SaveDatabase _db;
    readonly AccountService _accounts;
    readonly InstanceDirectory _directory;
    readonly List<TcpClient> _sockets = [];

    public Poe2InventorySavesTestsOverlap()
    {
        _db = new SaveDatabase(Path.Combine(_folder, "saves.db"));
        _accounts = new AccountService(new SqliteAccountStore(_db));
        _directory = new InstanceDirectory(new InstanceRegistry(), _accounts);
        foreach (var (account, characters) in new[] { ("Shared", new[] { "First", "Second" }), ("Other", ["Stranger"]) })
        {
            var id = _accounts.Register(account, "pw1234").Value!.Id;
            foreach (string name in characters) Assert.True(_accounts.CreateCharacter(id, name, CharacterClass.Witch).Ok);
        }
    }

    public void Dispose()
    {
        foreach (var socket in _sockets) socket.Dispose();
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>A character entered through its own login connection, as the Gateway has it: what Auth gave it to load, its
    /// save queue and the reason the queue stopped.</summary>
    sealed class Client(ControlResponse loaded, Func<ControlRequest, Task<ControlResponse>> send)
    {
        public ControlResponse Loaded => loaded;
        public List<string> Errors { get; } = [];
        /// <summary>Set: the next request waits for it on its way to Auth.</summary>
        public TaskCompletionSource? Hold;
        public Poe2InventorySaves Saves => field ??= new(loaded.Ticket, Poe2InventorySaves.InSession(loaded.Session, async (request, _) =>
        {
            if (Interlocked.Exchange(ref Hold, null) is { } hold) await hold.Task;
            return await send(request);
        }), Errors.Add);
    }

    // Through the control protocol's JSON, as between the two servers.
    internal ControlResponse Ask(ControlRequest request) => Copy(_directory.Handle(Copy(request)));
    static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, InstanceControl.Json), InstanceControl.Json)!;

    internal async Task<uint> Login(string account, uint character)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new TcpClient();
        _sockets.Add(client);
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        var peer = await listener.AcceptTcpClientAsync();
        _sockets.Add(peer);
        InstanceDirectory.LoginLink? link = null;
        var session = new LoginServerSession(_accounts) { Assign = s => _directory.AssignStart(s, link!) };
        link = new InstanceDirectory.LoginLink(peer.GetStream(), session.Keyring.Ciphers(1), session, "test", LoginDialect.Poe2V100);
        session.Handle(new AccountLogin(2, account, new byte[32], AccountService.ClientPasswordDigest("pw1234"),
            new byte[32], false, false, 0x40, 0));
        return Assert.IsType<InstanceInfoPoe2>(Assert.Single(session.Handle(new PlayPoe2(0, [new(character, 0)])))).U32_38;
    }

    Client Load(uint ticket)
    {
        var loaded = Ask(new() { Op = "resolve", Ticket = ticket });
        Assert.True(loaded.Ok, loaded.Error);
        return new(loaded with { Ticket = ticket }, request => Task.FromResult(Ask(request)));
    }

    async Task<Client> Enter(string account, uint character, string name)
    {
        var client = Load(await Login(account, character));
        Assert.Equal(name, client.Loaded.Character);
        return client;
    }

    void Stored(string character, SavedItem[] items, SavedItem[] stash, SavedItem[] guild)
    {
        var c = _accounts.FindCharacter(character)!;
        var account = _accounts.GetAccount(c.AccountId)!;
        Assert.Equal(items, c.Items ?? []);
        Assert.Equal(stash, account.Poe2Stash ?? []);
        Assert.Equal(guild, account.Poe2GuildStash ?? []);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_delayed_stash_save_of_the_character_left_does_not_undo_the_next_ones_transfer(bool guild)
    {
        SavedItem In(SavedItem item) => item with { InventoryId = guild ? GuildTab : Tab };
        Task<bool> Move(Client client, SavedItem[] items, SavedItem[] shared)
        {
            if (guild) client.Saves.Save(items, guild: shared); else client.Saves.Save(items, shared);
            return client.Saves.Drain();
        }
        var first = await Enter("Shared", 0, "First");
        Assert.True(await Move(first, [Gem], [In(Coin)]));

        // First deposits its gem, but Second is in the game before the save reaches Auth.
        var hold = first.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = Move(first, [], [In(Coin), In(Gem)]);
        var second = await Enter("Shared", 1, "Second");
        Assert.Equal([In(Coin)], (guild ? second.Loaded.GuildStash : second.Loaded.Stash)!);
        Assert.True(await Move(second, [Coin], []));
        hold.SetResult();

        Assert.False(await late);
        Assert.Contains("newer session", Assert.Single(first.Errors));
        Stored("Second", [Coin], [], []);   // the coin once, with Second
        Stored("First", [Gem], [], []);     // the gem once, still with First
        Assert.Empty(second.Errors);
    }

    // Set by one character; there for the account's other one, after a restart (the file opened again) too, not for
    // another account.
    [Fact]
    public async Task Stash_settings_are_the_accounts_and_outlast_a_restart()
    {
        SavedStashTabSettings[] settings = [new(0, 5), new(4, 0, 1u << 3 | 1u << 21, true)];
        var first = await Enter("Shared", 0, "First");
        Assert.Empty(first.Loaded.StashSettings!);
        Program.SavePoe2StashSettings("test", first.Saves, settings);
        Program.SavePoe2StashFolders("test", first.Saves, [new("F", [0], 0xff102030, 4)]);
        first.Saves.Save([Gem], [Coin with { InventoryId = Tab }]);
        Assert.True(await first.Saves.Drain());

        void Kept(ControlResponse loaded)
        {
            Assert.Equal(settings, loaded.StashSettings!);
            var folder = Assert.Single(loaded.StashFolders!);
            Assert.Equal(("F", 0xff102030, 4), (folder.Name, folder.Colour, folder.Position));
            Assert.Equal([Coin with { InventoryId = Tab }], loaded.Stash!);
        }
        Kept((await Enter("Shared", 1, "Second")).Loaded);
        Assert.Empty((await Enter("Other", 0, "Stranger")).Loaded.StashSettings!);
        using var reopened = new SaveDatabase(Path.Combine(_folder, "saves.db"));
        Assert.Equal(settings, new SqliteAccountStore(reopened).FindAccount("Shared")!.Poe2StashSettings);
    }

    [Fact]
    public void A_superseded_visit_cannot_append_a_late_receipt_twice()
    {
        var ledger = new Poe2MerchantLedger();
        var reply = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var record = ledger.OpenVisit([], [Gem], () => reply.Task);
        var sale = new InstanceAsyncTradePoe2.Sale(100, Coin.TypeHash, 4, new(Gem.TypeHash, ["Base"], 1));
        record([sale], [Coin], []);
        Assert.Empty(ledger.Sales);
        ledger.OpenVisit([Coin], [], () => Task.FromResult(true));
        Assert.Equal(sale, Assert.Single(ledger.Sales));
        reply.SetResult(true);
        record([sale], [Coin], []);
        Assert.Equal(sale, Assert.Single(ledger.Sales));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_slow_area_open_cannot_displace_a_newer_merchant_visit(bool saleAlreadyQueued, bool disconnecting)
    {
        Assert.True(_accounts.SetItems("First", [], [Gem]).Ok);
        var slow = await Enter("Shared", 0, "First");
        var current = await Enter("Shared", 0, "First");
        Assert.True(slow.Loaded.Session > 0 && slow.Loaded.Session < current.Loaded.Session);
        var ledger = new Poe2MerchantLedger();
        using var closed = new CancellationTokenSource();
        Poe2MerchantLedger.RecordBatch Open(Client c, CancellationToken token = default) =>
            ledger.OpenVisit(c.Loaded.Items, c.Loaded.Stash, c.Saves.Drain, c.Loaded.Session, token);
        var record = Open(current, closed.Token);
        var hold = current.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var sale = new InstanceAsyncTradePoe2.Sale(100, Coin.TypeHash, 4, new(Gem.TypeHash, ["Base"], 1));
        void Sell()
        {
            current.Saves.Save([Coin], []);
            record([sale], [Coin], []);
        }
        if (saleAlreadyQueued) Sell();
        if (disconnecting) closed.Cancel();
        var stale = Open(slow);  // older layout finishes loading after the newer one
        slow.Saves.Save([Coin], []);
        stale([sale with { When = 200 }], [Coin], []);
        Assert.False(await slow.Saves.Drain());
        if (!saleAlreadyQueued) Sell();
        Assert.Empty(ledger.Sales);
        hold.SetResult();
        Assert.True(await current.Saves.Drain());
        Assert.Equal(sale, Assert.Single(ledger.Sales));
        Open(await Enter("Shared", 0, "First"));
        Assert.Equal(sale, Assert.Single(ledger.Sales));
        Stored("First", [Coin], [], []);
    }

    [Fact]
    public void After_disconnect_a_restarted_auth_can_begin_again_at_generation_one()
    {
        var ledger = new Poe2MerchantLedger();
        using var closed = new CancellationTokenSource();
        ledger.OpenVisit([], [Gem], () => Task.FromResult(true), 23, closed.Token);
        closed.Cancel();
        var record = ledger.OpenVisit([], [Gem], () => Task.FromResult(true), 1);
        var sale = new InstanceAsyncTradePoe2.Sale(100, Coin.TypeHash, 4, new(Gem.TypeHash, ["Base"], 1));
        record([sale], [Coin], []);
        Assert.Equal(sale, Assert.Single(ledger.Sales));
    }

    [Fact]
    public void Matching_currency_alone_does_not_confirm_an_unpaid_listing()
    {
        var ledger = new Poe2MerchantLedger();
        var listing = Gem with { InventoryId = 0x804, Note = "~b/o 4 wisdom" };
        var record = ledger.OpenVisit([], [listing], () => Task.FromResult(false));
        record([new(100, Coin.TypeHash, 4, new(Gem.TypeHash, ["Base"], 1))], [Coin], []);
        ledger.OpenVisit([Coin], [listing], () => Task.FromResult(true));
        Assert.Empty(ledger.Sales);
    }

    [Theory]
    [InlineData("saved")]
    [InlineData("rejected")]
    [InlineData("lost before commit")]
    [InlineData("lost reply")]
    public async Task The_merchant_panel_shows_only_the_sale_that_paid_the_backpack(string outcome)
    {
        var wisdom = new Poe2Items.ItemType("Metadata/Items/Currency/CurrencyIdentification", 1, "Scroll", 123,
            1, 1, 1, 1, ["Base", "Stack"], MaxStack: 40);
        var types = new Dictionary<string, Poe2Items.ItemType> { [wisdom.Id] = wisdom };
        var listing = new SavedItem(0x804, 0, 0, wisdom.Hash, 1, Note: "~b/o 3 wisdom");
        Assert.True(_accounts.SetStashTabs("First", [new(InstanceStashPoe2.TradeStash, "Shop")], null).Ok);
        Assert.True(_accounts.SetItems("First", [Coin], [listing]).Ok);
        var stocks = new Poe2VendorStockStore();

        InstanceSessionPoe2 Visit(Client c, ulong time)
        {
            var r = c.Loaded;
            var stock = stocks.Of(r.CharacterId, r.Character!);
            var visit = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58),
                itemTypes: types, items: r.Items, stash: r.Stash, stashTabs: r.StashTabs,
                onStashMove: (items, stash) => c.Saves.Save(items, stash))
            {
                MerchantClock = () => time, VendorStocks = stock,
                RecordMerchantSales = stock.MerchantLedger.OpenVisit(r.Items, r.Stash, c.Saves.Drain, r.Session),
            };
            visit.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            return visit;
        }

        var entered = await Enter("Shared", 0, "First");
        var first = new Client(entered.Loaded, request =>
        {
            if (outcome == "lost before commit") throw new IOException("offline");
            var response = Ask(request);
            if (outcome == "lost reply") throw new IOException("lost reply");
            return Task.FromResult(response);
        });
        var old = Visit(first, 100);
        var hold = first.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        old.Tick(0);
        Assert.False(first.Saves.Drain().IsCompleted);
        Assert.Empty(old.MerchantLedger.Sales);
        if (outcome == "rejected") await Enter("Shared", 1, "Second"); // invalidates the old account stash
        hold.SetResult();
        Assert.Equal(outcome == "saved", await first.Saves.Drain());

        bool paid = outcome is "saved" or "lost reply";
        var payment = Coin with { Stack = 7 };
        Stored("First", [paid ? payment : Coin], paid ? [] : [listing], []);
        var next = await Enter("Shared", 0, "First");
        var current = Visit(next, 200);
        Assert.Equal(paid ? 1 : 0, current.MerchantLedger.Sales.Count);
        current.Tick(0);
        Assert.True(await next.Saves.Drain());
        Stored("First", [payment], [], []);
        var again = Visit(await Enter("Shared", 0, "First"), 300);
        again.Tick(0);
        var sale = Assert.Single(again.MerchantLedger.Sales);
        Assert.Equal((paid ? 100ul : 200ul, wisdom.Hash, 3u), (sale.When, sale.CurrencyHash, sale.Amount));
        Assert.Equal(listing.Note, sale.Item.Note);
        var command = new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr("/merchant").U8(0).ToArray();
        Assert.Equal([InstanceAsyncTradePoe2.SoldItems([sale], false), InstanceWaypointsPoe2.OpenUi(0x49)],
            again.Handle(command, 1));
        Assert.Equal(7, Assert.Single(again.SavedItems).Stack);
        Assert.Empty(again.SavedStash);
    }

    [Fact]
    public async Task Only_the_session_that_last_loaded_the_character_can_commit_a_waystone()
    {
        var earlier = await Enter("Shared", 0, "First");
        var stone = new SavedItem(1, 1, 0, 789, 1);
        earlier.Saves.Save([Coin, stone]);
        Assert.True(await earlier.Saves.Drain());
        var current = await Enter("Shared", 0, "First");

        Assert.False(earlier.Saves.CommitWaystone([Coin]));
        Assert.Contains("newer session", Assert.Single(earlier.Errors));
        Stored("First", [Coin, stone], [], []);
        Assert.True(current.Saves.CommitWaystone([Coin]));
        Stored("First", [Coin], [], []);
    }

    [Fact]
    public async Task A_character_entered_again_is_not_overwritten_by_its_earlier_session()
    {
        var before = await Enter("Shared", 0, "First");
        before.Saves.Save([Coin]);
        Assert.True(await before.Saves.Drain());

        var again = await Enter("Shared", 0, "First");
        again.Saves.Save([], [Coin with { InventoryId = Tab }]);
        Assert.True(await again.Saves.Drain());
        before.Saves.Save([Coin]);   // inventory only: with the stash's coin there would be two

        Assert.False(await before.Saves.Drain());
        Stored("First", [], [Coin with { InventoryId = Tab }], []);
    }

    // A connection can open with a ticket that was already used: Auth keeps tickets, so the ticket does not tell them apart.
    [Fact]
    public async Task Two_connections_on_one_ticket_are_two_sessions()
    {
        uint ticket = await Login("Shared", 0);
        var before = Load(ticket);
        var again = Load(ticket);
        again.Saves.Save([Gem], [Coin]);
        Assert.True(await again.Saves.Drain());
        before.Saves.Save([], []);

        Assert.False(await before.Saves.Drain());
        Stored("First", [Gem], [Coin], []);
    }

    [Fact]
    public async Task Both_characters_keep_their_own_inventory_and_the_stash_follows_the_last_one_to_load_it()
    {
        var first = await Enter("Shared", 0, "First");
        var second = await Enter("Shared", 1, "Second");
        first.Saves.Save([Gem]);
        second.Saves.Save([], [Coin]);
        Assert.True(await first.Saves.Drain());
        Assert.True(await second.Saves.Drain());

        first = await Enter("Shared", 0, "First");   // its next area
        Assert.Equal([Coin], first.Loaded.Stash!);
        first.Saves.Save([Gem, Coin], []);
        Assert.True(await first.Saves.Drain());
        second.Saves.Save([Coin], []);

        Assert.False(await second.Saves.Drain());
        Stored("First", [Gem, Coin], [], []);
        Stored("Second", [], [], []);
    }

    // Runs the check with Auth's directory on the localhost control channel the Gateway calls.
    async Task WithControl(Func<Task> check)
    {
        const string PortVariable = "Game_AUTH_CONTROL_PORT";
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        string? before = Environment.GetEnvironmentVariable(PortVariable);
        Environment.SetEnvironmentVariable(PortVariable, $"{port}");
        try
        {
            _ = _directory.ServeControlAsync(port);
            await check();
        }
        finally { Environment.SetEnvironmentVariable(PortVariable, before); }
    }

    // A property of the ticket as the Gateway's own ResolvePoe2Ticket has it.
    static async Task<T> Resolved<T>(uint ticket, string property)
    {
        var resolve = typeof(Poe2InventorySaves).Assembly.GetType("Program")!
            .GetMethod("ResolvePoe2Ticket", BindingFlags.NonPublic | BindingFlags.Static)!;
        var resolving = (Task)resolve.Invoke(null, ["test", ticket])!;
        await resolving;
        object loaded = resolving.GetType().GetProperty("Result")!.GetValue(resolving)!;
        return (T)loaded.GetType().GetProperty(property)!.GetValue(loaded)!;
    }

    // Over the localhost control channel: without the number every save of an entered character would be refused.
    [Fact]
    public async Task The_gateway_takes_the_sessions_number_from_the_ticket_it_resolves()
    {
        uint ticket = await Login("Shared", 0);
        await WithControl(async () =>
        {
            ulong session = await Resolved<ulong>(ticket, "Session");
            var errors = new List<string>();
            var saves = new Poe2InventorySaves(ticket,
                Poe2InventorySaves.InSession(session, (request, token) => InstanceControl.CallAsync(request, ct: token)), errors.Add);
            saves.Save([Gem], [Coin]);

            Assert.True(await saves.Drain(), string.Join(", ", errors));
            Assert.NotEqual(0ul, session);
            Stored("First", [Gem], [Coin], []);
        });
    }

    // The stocks the Gateway keeps while it runs are the character's own, not the next one's with its name.
    [Fact]
    public async Task The_gateway_gives_a_new_character_with_a_deleted_ones_name_its_own_vendor_stock()
    {
        await WithControl(async () =>
        {
            async Task<Poe2VendorStocks> Enter(string account) => await Resolved<Poe2VendorStocks>(await Login(account, 0), "VendorStocks");
            var old = await Enter("Other");
            Assert.Same(old, await Enter("Other"));
            Assert.NotSame(old, await Enter("Shared"));

            var gone = _accounts.FindCharacter("Stranger")!;
            Assert.True(_accounts.DeleteCharacter(gone.AccountId, gone.Id).Ok);
            Assert.True(_accounts.CreateCharacter(gone.AccountId, "Stranger", CharacterClass.Witch).Ok);

            var fresh = await Enter("Other");
            Assert.NotSame(old, fresh);
            Assert.Same(fresh, await Enter("Other"));
        });
    }

    [Fact]
    public async Task Another_accounts_session_neither_stops_a_save_nor_shares_its_stashes()
    {
        var first = await Enter("Shared", 0, "First");
        var stranger = await Enter("Other", 0, "Stranger");
        first.Saves.Save([], [Coin], [Gem]);
        stranger.Saves.Save([Gem], [Gem], [Coin]);

        Assert.True(await first.Saves.Drain());
        Assert.True(await stranger.Saves.Drain());
        Stored("First", [], [Coin], [Gem]);
        Stored("Stranger", [Gem], [Gem], [Coin]);
    }
}
