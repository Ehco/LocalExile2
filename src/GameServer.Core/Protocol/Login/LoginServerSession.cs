using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Protocol.Login;

/// <summary>
/// Server-side state of one official-client login connection after the key exchange: decoded C→S messages in,
/// S→C replies out. No sockets or crypto here (GameServer.Auth does those).
/// </summary>
public sealed class LoginServerSession(AccountService accounts)
{
    /// <summary>0x04 result codes. 0 moves the client to logged-in state 3 (0x14213f190 case 4). Non-zero codes are
    /// BackendErrors rows + 1: the client showed 5 as "The specified account does not exist." (row 4, live 2026-10-16),
    /// so 6 is row 5 InvalidPassword.</summary>
    public const ushort ResultOk = 0, ResultAccountDoesNotExist = 5, ResultInvalidPassword = 6;

    /// <summary>Set after a failed login. The client keeps the connection open and ignores Log In until the server closes
    /// it (live 2026-10-16), so the transport should disconnect once the reply is sent.</summary>
    public bool Failed { get; private set; }

    /// <summary>0x04 Flags0 bits (0x14213f190 case 4).</summary>
    public const byte FlagVerified = 0x20;

    /// <summary>The leagues sent in 0x1b after login: the create screen offers them (with none its Create button stays
    /// disabled).</summary>
    public LeagueCatalog Leagues { get; init; } = LeagueCatalog.Default;

    public Session? Session { get; private set; }
    public Account? Account { get; private set; }

    public IReadOnlyList<ILoginMessage> Handle(ILoginMessage message) => message switch
    {
        AccountLogin m => Login(m),
        DeleteCharacterPoe2 m => Delete(m),
        // "Leagues with progress" (0x140d166a0): the leagues a character could migrate progress from. None here; the
        // client then shows "There are no available leagues to migrate progress from."
        EmptyMessage { MessageId: 0x19 } => Session is null ? [] : [new LeaguesWithProgress(0, [])],
        // PoE2 (LoginDialect.Poe2, PORTING-POE2.md wave 15). The Steam client logs in with its ticket by itself.
        TokenLoginPoe2 => SteamLogin(),
        // The character list request carries the 0x04 record id; 0x15 must echo it or the client drops the list.
        U32Message { MessageId: 0x18 } m => Session is null ? [] : [CharacterListPoe2(_poe2RecordId = m.Value)],
        // Play: a byte and one pair per local player slot; the first pair's A is the character's index in the 0x15 list
        // (0x1420e9ff0), its B the record id.
        PlayPoe2 m => EnterGame(m.Pairs is [var first, ..] ? first.A : 0),
        CharacterDetailRequestPoe2 m => CharacterDetail(m),
        CreateCharacterPoe2 m => CreatePoe2(m),
        RenameCharacterPoe2 m => RenamePoe2(m),
        _ => [],
    };

    /// <summary>The account a PoE2 Steam login opens (Auth: Game_POE2_ACCOUNT); null refuses the login. Every Steam
    /// ticket opens it: the ticket cannot be checked offline, so this suits a server for one player.</summary>
    public string? SteamAccount { get; init; }

    /// <summary>The character the Steam account gets when it has none, so the first login can press Play at once.</summary>
    public string SteamCharacter { get; init; } = "Exile";

    /// <summary>What a PoE2 character's screen shows it wearing (<see cref="CharacterPreviewPoe2"/>); null shows none.</summary>
    public Func<Character, IReadOnlyList<VisibleItem>>? Poe2Preview { get; init; }

    /// <summary>Called with what went wrong that the client cannot be told (GameServer.Auth: logs it).</summary>
    public Action<string>? Notice { get; init; }

    /// <summary>The u32 of the PoE2 0x04 (U32_10). The client keeps a login record under it and echoes it in 0x18; 0 is
    /// the value tested live.</summary>
    public const uint Poe2LoginRecordId = 0;

    // The record id of the last 0x18, which every PoE2 0x15 must carry.
    private uint _poe2RecordId = Poe2LoginRecordId;

    // The characters of the last 0x15 in its order, which the client's indices count in; null before the first one.
    private Guid[]? _listed;

    // The character at an index of the list the client has, as it is now; null if there is none or it is gone. The index
    // does not count in the characters of now: with one of them deleted meanwhile it would name another.
    private Character? Listed(uint index)
    {
        if (Session is null) return null;
        var characters = accounts.Characters(Session.AccountId);
        var ids = _listed ?? [.. characters.Select(c => c.Id)];
        return index < ids.Length ? characters.FirstOrDefault(c => c.Id == ids[index]) : null;
    }

    private ILoginMessage[] SteamLogin()
    {
        var r = SteamAccount is null ? Result<Session>.Fail(AuthError.NotFound) : accounts.LoginTrusted(SteamAccount);
        if (!r.Ok)
        {
            Failed = true;
            return [new LoginResultPoe2(Poe2LoginRecordId, ResultAccountDoesNotExist, "", new byte[32], 0, 0, [])];
        }
        Session = r.Value;
        Account = accounts.GetAccount(Session!.AccountId);
        if (accounts.EnsureCharacter(Session.AccountId, SteamCharacter, CharacterClass.Witch) is { Ok: false } created)
            Notice?.Invoke($"cannot create {SteamCharacter} for {Account!.Name} ({created.Error}): the character screen stays empty");
        return LoginSuccess(new byte[32]);
    }

    private ILoginMessage[] LoginSuccess(byte[] remembered) =>
        [new LoginResultPoe2(Poe2LoginRecordId, ResultOk, "", remembered, FlagVerified, 0, []),
        new LeagueListPoe2(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            [.. Poe2Leagues.Select(l => LeagueEntryPoe2.From(l.Entry()))], false, false)];

    /// <summary>The leagues the PoE2 create screen offers: the Standard family without Ruthless, which PoE2 does not
    /// have (Standard, Hardcore, SSF Standard, SSF Hardcore).</summary>
    public IReadOnlyList<League> Poe2Leagues => [.. Leagues.All.Where(l =>
        string.Equals(l.Base, LeagueCatalog.Standard, StringComparison.OrdinalIgnoreCase))];

    /// <summary>PoE2's rename at character select (0x3d → 0x3e; wave 59): the character's new name in the account store,
    /// checked as a new character's is. The client renames its own list's entry on 0, then sends Play itself when the
    /// window came from Play; so no list goes with it.</summary>
    private ILoginMessage[] RenamePoe2(RenameCharacterPoe2 m)
    {
        if (Session is null) return [];
        string name = m.NewName.Trim();
        ushort result = name.Length < 3 ? ResultCharacterNameTooShort : name.Length > 23 ? ResultCharacterNameTooLong
            : accounts.RenameCharacter(Session.AccountId, m.OldName, name) switch
            {
                { Ok: true } => ResultOk,
                { Error: AuthError.NotFound } => ResultCharacterDoesNotExist,
                { Error: AuthError.CharacterNameTaken } => ResultCharacterNameTaken,
                _ => ResultCharacterNameInvalid,
            };
        Notice?.Invoke(result == ResultOk ? $"renamed {m.OldName} to {name}" : $"rename of {m.OldName} to {name} refused: result {result}");
        return [new RenameCharacterResultPoe2(result, m.Play, m.RecordId)];
    }

    /// <summary>The PoE2 0x15 for login record <paramref name="recordId"/>. The class byte is the PoE2 Characters.datc64
    /// row (<see cref="Poe2ClassRow"/>); the blob is the selected character's preview, the pairs stay empty.</summary>
    private CharacterListPoe2 CharacterListPoe2(uint recordId)
    {
        var characters = Session is null ? [] : accounts.Characters(Session.AccountId);
        _listed = [.. characters.Select(c => c.Id)];
        byte selected = LastPlayedIndex();
        return new(recordId,
            [.. characters.Select(c => new CharacterEntryPoe2(c.Name, c.League,
                0, 0, (byte)Math.Clamp(c.Level, 0, 255), 0, Poe2ClassRow(c.Class), 0, 0, 0, 0, 0, 0))],
            selected, Poe2CharacterSlots(), 0, 0,
            selected < characters.Count ? Preview(characters[selected]) : [], [], 0, 0);
    }

    /// <summary>The PoE2 0x11 for a character the screen selects: its preview, as 0x15 sends for its B28. The screen
    /// caches the entry and stops asking. Nothing for another record or a missing index, which the client would drop, or a
    /// character deleted since.</summary>
    private ILoginMessage[] CharacterDetail(CharacterDetailRequestPoe2 m)
    {
        if (Session is null || m.RecordId != _poe2RecordId) return [];
        if (Listed(m.Index) is not { } character) return [];
        return [new CharacterDetailPoe2(m.RecordId, m.Index, 0, 0, Preview(character), [], 0, 0)];
    }

    private byte[] Preview(Character c) => Poe2Preview is null ? [] : CharacterPreviewPoe2.Blob(Poe2Preview(c));

    /// <summary>The PoE2 Characters.datc64 row of a class (<see cref="Poe2Classes"/>). Row 3 showed "Duelist" live
    /// (2026-11-03). PoE2 has no Scion: it gets the Witch.</summary>
    public static byte Poe2ClassRow(CharacterClass cls) => Poe2Classes.Of(cls).Index;

    /// <summary>Where 0x14 sends the client: the instance (game) server, GameServer.Gateway.</summary>
    public string InstanceHost { get; init; } = "127.0.0.1";
    public ushort InstancePort { get; init; } = 6112;

    /// <summary>Derives the 0x14 instance key from the ticket; GameServer.Gateway must use the same secret.</summary>
    public InstanceKeyring Keyring { get; init; } = InstanceKeyring.Random();

    /// <summary>Choose a character from the PoE2 list and send its instance assignment. An index that names none, or one
    /// deleted since the list was sent, enters nobody: the client gets the list as it is now and the refusal.</summary>
    private ILoginMessage[] EnterGame(uint index)
    {
        if (Session is null) return [];
        if (Listed(index) is not { } chosen)
            return [CharacterListPoe2(_poe2RecordId), new ResultPoe2(0x0f, ResultCharacterDoesNotExist, _poe2RecordId)];
        if (!HardcoreDeathRules.CanEnter(chosen))
            return [CharacterListPoe2(_poe2RecordId), new ResultPoe2(0x0f, ResultLeagueDoesNotExist, _poe2RecordId)];
        // Last played now: the character screen selects it next time (CharacterList's B28).
        accounts.Touch(Session.AccountId, chosen.Id, chosen.AreaId);
        CharacterName = chosen.Name;
        CharacterId = chosen.Id;
        CharacterLeague = Leagues.ResolveSavedLeague(chosen.League);
        CharacterClass = chosen.Class;
        CharacterLevel = chosen.Level;
        CharacterLastTown = chosen.LastTown;
        var (area, ticket) = Assign is not null ? Assign(this) : ((ushort)0x3f70, Keyring.NewTicket());
        return [InstanceAssignment(area, ticket)];
    }

    /// <summary>The character chosen with Play (0x0e), once in game.</summary>
    public string? CharacterName { get; private set; }
    public Guid? CharacterId { get; private set; }

    /// <summary>The chosen character's offered or historical league (null if neither catalog knows it).</summary>
    public League? CharacterLeague { get; private set; }

    /// <summary>The chosen character's class.</summary>
    public CharacterClass CharacterClass { get; private set; } = CharacterClass.Witch;

    /// <summary>The chosen character's level (the Auth server changes it for /set_level, so later tickets carry it).</summary>
    public int CharacterLevel { get; set; } = 1;

    /// <summary>The chosen character's last town (WorldAreas Id, null = none yet): where Play puts it.</summary>
    public string? CharacterLastTown { get; private set; }

    /// <summary>Picks the area and ticket for Play (GameServer.Auth: the instance registry). Without a callback, use G1_town.</summary>
    public Func<LoginServerSession, (ushort Area, uint Ticket)>? Assign { get; init; }

    /// <summary>0x14 sending the client to <paramref name="areaHash16"/> on the instance server with
    /// <paramref name="ticket"/>. Only at character select: in game the client ignores login 0x14 and area changes use
    /// instance 0x27 (Agents/docs/protocol/09-area-change.md).</summary>
    public InstanceInfoPoe2 InstanceAssignment(ushort areaHash16, uint ticket)
    {
        uint ip = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(System.Net.IPAddress.Parse(InstanceHost).GetAddressBytes());
        return new InstanceInfoPoe2(InstanceHost, InstancePort, ip, areaHash16, [], ticket, Keyring.Key(ticket), new byte[8], 0);
    }

    private ILoginMessage[] Login(AccountLogin m)
    {
        var r = m.Flag95
            ? accounts.LoginWithSavedClientCredential(m.Account, m.PasswordDigest, m.MachineIdA, m.MachineIdB)
            : accounts.LoginWithClientDigest(m.Account, m.PasswordDigest);
        if (!r.Ok)
        {
            Failed = true;
            ushort code = r.Error == AuthError.NotFound ? ResultAccountDoesNotExist : ResultInvalidPassword;
            return [new LoginResultPoe2(Poe2LoginRecordId, code, "", new byte[32], 0, 0, [])];
        }
        Session = r.Value;
        Account = accounts.GetAccount(Session!.AccountId);
        // Preserve the existing saved-credential flow for account logins.
        byte[] remembered = m.Flag94 ? accounts.SavedClientCredential(Session.AccountId, m.MachineIdA, m.MachineIdB) : new byte[32];
        return LoginSuccess(remembered);
    }

    /// <summary>0x15's B29: the account's character slots, the ones bought in the PoE2 shop included (wave 59).</summary>
    private byte Poe2CharacterSlots() => (byte)Math.Clamp(Session is null ? accounts.MaxCharacters : accounts.MaxCharactersOf(Session.AccountId), 0, 255);

    /// <summary>The list index of the account's most recently played character (Play updates LastPlayedUtc), 0 for none.</summary>
    private byte LastPlayedIndex()
    {
        if (Session is null) return 0;
        var characters = accounts.Characters(Session.AccountId);
        int best = 0;
        for (int i = 1; i < characters.Count; i++)
            if (characters[i].LastPlayedUtc > characters[best].LastPlayedUtc) best = i;
        return (byte)Math.Min(best, 255);
    }

    /// <summary>C→S 0x0c: delete a character; answered with S→C 0x0d (u16 result).</summary>
    public const ushort DeleteCharacterId = 0x0c, DeleteCharacterResultId = 0x0d;

    /// <summary>BackendErrors row 15 + 1 ("CharacterDoesNotExist"); the delete screen shows any non-zero code's text.</summary>
    public const ushort ResultCharacterDoesNotExist = 16;

    /// <summary>Called with the deleted character's name (GameServer.Auth: sets its save aside).</summary>
    public Action<string>? CharacterDeleted { get; init; }

    /// <summary>
    /// Delete character (0x0c) → the new character list (0x15), then 0x0d result 0, on which the delete screen
    /// (0x140cfb5f0, listener at +0xa90) closes back to the list; non-zero shows the BackendErrors text.
    /// </summary>
    private ILoginMessage[] Delete(DeleteCharacterPoe2 request)
    {
        if (Session is null) return [];
        var c = accounts.Characters(Session.AccountId).FirstOrDefault(c => string.Equals(c.Name, request.Name, StringComparison.OrdinalIgnoreCase));
        if (c is null || !accounts.DeleteCharacter(Session.AccountId, c.Id).Ok)
            return [new ResultPoe2(DeleteCharacterResultId, ResultCharacterDoesNotExist, request.RecordId)];
        CharacterDeleted?.Invoke(c.Name);
        return [CharacterListPoe2(_poe2RecordId), new ResultPoe2(DeleteCharacterResultId, ResultOk, request.RecordId)];
    }

    /// <summary>0x13 result codes: BackendErrors rows + 1, as for 0x04.</summary>
    public const ushort ResultCharacterNameTaken = 21, ResultCharacterNameInvalid = 22, ResultCharacterNameTooShort = 23,
        ResultCharacterNameTooLong = 24, ResultInvalidClass = 25, ResultLeagueDoesNotExist = 26, ResultTooManyCharacters = 49;

    /// <summary>Resolve the PoE2 start state and send the updated character list before the creation result.</summary>
    private ILoginMessage[] CreatePoe2(CreateCharacterPoe2 request)
    {
        if (Session is null) return [];
        CreateCharacterResultPoe2 Result(ushort code) => new(code, false, request.RecordId);
        var league = Poe2Leagues.FirstOrDefault(l => string.Equals(l.Name, request.League, StringComparison.OrdinalIgnoreCase));
        var cls = Poe2Classes.ClassOfStartState(request.StartState);
        if (league is null) return [Result(ResultLeagueDoesNotExist)];
        if (cls is null) return [Result(ResultInvalidClass)];
        string name = request.Name.Trim();
        if (name.Length < 3) return [Result(ResultCharacterNameTooShort)];
        if (name.Length > 23) return [Result(ResultCharacterNameTooLong)];
        var r = accounts.CreateCharacter(Session.AccountId, name, cls.Value, league.Name);
        if (!r.Ok)
            return [Result(r.Error switch
            {
                AuthError.CharacterNameTaken => ResultCharacterNameTaken,
                AuthError.LimitReached => ResultTooManyCharacters,
                AuthError.InvalidClass => ResultInvalidClass,
                _ => ResultCharacterNameInvalid,
            })];
        return [CharacterListPoe2(_poe2RecordId), Result(ResultOk)];
    }
}
