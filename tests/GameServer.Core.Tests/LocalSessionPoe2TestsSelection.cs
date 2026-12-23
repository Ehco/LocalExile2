using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>Play and the character screen's requests name a character by its index in the list the client was sent. The list
/// may have changed since: the request then enters no character, and the client gets the list as it is now. Through both login
/// codecs' own build (Poe2Build.Login) and Auth's instance directory, with a save database of its own.</summary>
public sealed class LocalSessionPoe2TestsSelection : IDisposable
{
    const uint Record = LoginServerSession.Poe2LoginRecordId;
    static readonly SavedItem AldersItem = new(1, 0, 0, 0x11111111, 3), BirchsItem = new(1, 2, 1, 0x22222222, 7);

    readonly string _folder = Path.Combine(Path.GetTempPath(), $"selection-{Guid.NewGuid():N}");
    readonly SaveDatabase _db;
    readonly AccountService _accounts;
    readonly InstanceDirectory _directory;
    readonly Guid _account;
    readonly List<IDisposable> _sockets = [];

    public LocalSessionPoe2TestsSelection()
    {
        _db = new SaveDatabase(Path.Combine(_folder, "saves.db"));
        _accounts = new AccountService(new SqliteAccountStore(_db));
        _directory = new InstanceDirectory(new InstanceRegistry(), _accounts);
        _account = _accounts.Register("SelectAccount", "pw1234").Value!.Id;
        Create("Alder", CharacterClass.Warrior, AldersItem);
        Create("Birch", CharacterClass.Monk, BirchsItem);
    }

    public void Dispose()
    {
        foreach (var socket in _sockets) socket.Dispose();
        _db.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    void Create(string name, CharacterClass cls, SavedItem item)
    {
        Assert.True(_accounts.CreateCharacter(_account, name, cls).Ok);
        Assert.True(_accounts.SetItems(name, [item]).Ok);
    }

    static byte[] Look(SavedItem item) => CharacterPreviewPoe2.Blob([new VisibleItem(CharacterPreviewPoe2.Weapon1, (ushort)item.TypeHash)]);
    static SavedItem ItemOf(string name) => name == "Alder" ? AldersItem : BirchsItem;

    /// <summary>One login connection at the character screen.</summary>
    sealed class Client
    {
        readonly LoginMessageStream _up = new(LoginDirection.ClientToServer, Poe2Build.Login), _down = new(LoginDirection.ServerToClient, Poe2Build.Login);
        public required LoginServerSession Session;
        public int Assigned;

        public List<ILoginMessage> Send(ILoginMessage request)
        {
            var replies = Session.Handle(Assert.Single(_up.Push(LoginMessage.Encode(request, Poe2Build.Login))));
            var messages = _down.Push([.. replies.SelectMany(m => LoginMessage.Encode(m, Poe2Build.Login))]);
            Assert.Empty(_down.Undecoded);
            Assert.Equal(replies.Count, messages.Count);
            return messages;
        }

        public CharacterListPoe2 List() => Assert.IsType<CharacterListPoe2>(Assert.Single(Send(new U32Message(0x18, Record))));
        public List<ILoginMessage> Play(int index) => Send(new PlayPoe2(0, [new U32Pair((uint)index, Record)]));
        public uint Enter(int index) => Assert.IsType<InstanceInfoPoe2>(Assert.Single(Play(index))).U32_38;

        // No instance and no character for a stale request: the list as it is now, then the reason.
        public void Refused(List<ILoginMessage> replies, params string[] now)
        {
            Assert.Equal(2, replies.Count);
            Assert.Equal(now, Assert.IsType<CharacterListPoe2>(replies[0]).Entries.Select(e => e.Name));
            Assert.Equal(new ResultPoe2(0x0f, LoginServerSession.ResultCharacterDoesNotExist, Record), replies[1]);
        }
    }

    async Task<Client> Login()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var tcp = new TcpClient();
        _sockets.Add(tcp);
        await tcp.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        var peer = await listener.AcceptTcpClientAsync();
        _sockets.Add(peer);
        InstanceDirectory.LoginLink? link = null;
        Client? client = null;
        var session = new LoginServerSession(_accounts)
        {
            Assign = s => { client!.Assigned++; return _directory.AssignStart(s, link!); },
            Poe2Preview = c => [.. (c.Items ?? []).Select(i => new VisibleItem(CharacterPreviewPoe2.Weapon1, (ushort)i.TypeHash))],
        };
        link = new(peer.GetStream(), session.Keyring.Ciphers(1), session, "test", Poe2Build.Login);
        client = new Client { Session = session };
        session.Handle(new AccountLogin(2, "SelectAccount", new byte[32], AccountService.ClientPasswordDigest("pw1234"), new byte[32], false, false, 0x40, 0));
        Assert.Equal(["Alder", "Birch"], client.List().Entries.Select(e => e.Name));
        return client;
    }

    ControlResponse Load(uint ticket) => _directory.Handle(new() { Op = "resolve", Ticket = ticket });

    // The character's own equipment on the screen and its own items in the world; what it saves there is its own at the next join.
    void Joins(Client client, int index, string name)
    {
        var detail = Assert.IsType<CharacterDetailPoe2>(Assert.Single(client.Send(new CharacterDetailRequestPoe2(Record, (byte)index))));
        Assert.Equal(Look(ItemOf(name)), detail.Data);
        uint ticket = client.Enter(index);
        Assert.Equal((name, _accounts.FindCharacter(name)!.Id), (client.Session.CharacterName, client.Session.CharacterId));
        var loaded = Load(ticket);
        Assert.True(loaded.Ok, loaded.Error);
        Assert.Equal((name, client.Session.CharacterId), (loaded.Character, loaded.CharacterId));
        Assert.Equal([ItemOf(name)], loaded.Items!);

        var moved = ItemOf(name) with { X = 5 };
        Assert.True(_directory.Handle(new() { Op = "set_items", Ticket = ticket, Session = loaded.Session, Items = [moved] }).Ok);
        var again = client;
        int at = again.List().Entries.ToList().FindIndex(e => e.Name == name);
        Assert.Equal([moved], Load(again.Enter(at)).Items!);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task A_character_deleted_on_another_connection_is_not_replaced_by_its_neighbour(int deleted)
    {
        string[] names = ["Alder", "Birch"];
        string gone = names[deleted], left = names[1 - deleted];
        var (stale, other) = (await Login(), await Login());
        other.Send(new DeleteCharacterPoe2(gone, 0, Record));

        Assert.Empty(stale.Send(new CharacterDetailRequestPoe2(Record, (byte)deleted)));
        for (int replay = 0; replay < 2; replay++)
        {
            // The first refusal brings the new list; the last index is then past its end.
            int index = replay == 0 ? deleted : 1;
            stale.Refused(stale.Play(index), left);
            Assert.Equal((0, null, null), (stale.Assigned, stale.Session.CharacterName, stale.Session.CharacterId));
        }
        Joins(stale, 0, left);
    }

    [Fact]
    public async Task The_other_character_keeps_its_place_in_the_list_the_client_has()
    {
        var (stale, other) = (await Login(), await Login());
        other.Send(new DeleteCharacterPoe2("Alder", 0, Record));

        Joins(stale, 1, "Birch");
    }

    [Theory]
    [InlineData("Alder")]
    [InlineData("Birch")]
    public async Task A_selection_made_before_a_deletion_on_the_same_connection_is_refused(string gone)
    {
        string left = gone == "Alder" ? "Birch" : "Alder";
        var client = await Login();
        uint before = client.Enter(1);
        Assert.True(Load(before).Ok);
        Assert.Equal([left], Assert.IsType<CharacterListPoe2>(client.Send(new DeleteCharacterPoe2(gone, 0, Record))[0]).Entries.Select(e => e.Name));

        client.Refused(client.Play(1), left);
        Assert.Equal(1, client.Assigned);
        Assert.Equal(left == "Birch", Load(before).Ok);         // the ticket of the deleted character loads nobody
        Joins(client, 0, left);
    }

    [Fact]
    public async Task With_every_character_deleted_the_client_gets_the_empty_list()
    {
        var (stale, other) = (await Login(), await Login());
        foreach (string name in new[] { "Alder", "Birch" }) other.Send(new DeleteCharacterPoe2(name, 0, Record));

        stale.Refused(stale.Play(0));
        Assert.Equal(0, stale.Assigned);
        Create("Birch", CharacterClass.Monk, BirchsItem);
        stale.List();
        Joins(stale, 0, "Birch");
    }

    [Fact]
    public async Task A_new_character_of_the_same_name_is_not_the_one_selected()
    {
        var stale = await Login();
        var other = await Login();
        uint ticket = other.Enter(0);
        other.Send(new DeleteCharacterPoe2("Alder", 0, Record));
        Create("Alder", CharacterClass.Witch, AldersItem);

        stale.Refused(stale.Play(0), "Birch", "Alder");
        Assert.Equal(0, stale.Assigned);
        Assert.False(Load(ticket).Ok);
        Joins(stale, 1, "Alder");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public async Task A_selection_outside_the_list_enters_nobody(int index)
    {
        var client = await Login();
        client.Refused(client.Play(index), "Alder", "Birch");
        Assert.Equal((0, null), (client.Assigned, client.Session.CharacterName));
        Joins(client, 1, "Birch");
    }
}
