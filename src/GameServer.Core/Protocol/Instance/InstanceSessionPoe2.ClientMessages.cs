namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The client messages wave 87 decoded from the live logs (PORTING-POE2.md, wave 87; <see cref="Poe2ClientMessages"/>):
/// the re-aim of a held action onto an object (0x1aa) or a world cell (0x1a9), the client's error reports (0x31e), Exit
/// to Character Selection (0x173), the "sprint continues with move input" option (0x2e8), the stash tabs' order (0xec);
/// the rest of them are framed and dropped on purpose.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether Exit to Character Selection closes the connection (C→S 0x173, as PoE1's 0x153 is answered);
    /// <c>Game_POE2_EXIT_TO_SELECT=0</c> leaves the client waiting as before.</summary>
    public static bool ExitToSelectOn { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_EXIT_TO_SELECT") != "0";

    /// <summary>Set when the client asked to go back to the character selection (C→S 0x173): the Gateway closes the
    /// instance connection, and the client, still logged in, asks Auth for its character list again.</summary>
    public bool ExitRequested { get; private set; }

    /// <summary>Called with each error the client reports (C→S 0x31e, "Buffer Underflow" when a server message ran short).
    /// The Gateway logs them; a report says some S→C message the client just read does not match its reader.</summary>
    public Action<string>? ClientErrorLog { get; set; }

    private readonly List<string> _clientErrors = [];

    /// <summary>The errors the client reported in this session, oldest first.</summary>
    public IReadOnlyList<string> ClientErrors { get { lock (_lock) return [.. _clientErrors]; } }

    private bool _sprintContinuesWithMove;

    /// <summary>The client's "sprint continues with move input" option (C→S 0x2e8): on, letting the dodge roll's key
    /// go does not end a sprint while the player keeps walking.</summary>
    public bool SprintContinuesWithMove { get { lock (_lock) return _sprintContinuesWithMove; } }

    private readonly Dictionary<ushort, ushort> _stashTabPositions = [];

    /// <summary>The personal stash tabs' positions the client set (C→S 0xec: tab index → position), in this session.
    /// The client applies them to its own records before sending, so nothing is answered.</summary>
    public IReadOnlyDictionary<ushort, ushort> StashTabPositions { get { lock (_lock) return new Dictionary<ushort, ushort>(_stashTabPositions); } }

    // A 0x1a9 (a held action re-aimed at a world cell) becomes the 0x1a8 it stands for: the same cell relative to the
    // player, which the re-aim code takes. Null for any other message.
    private byte[]? AbsoluteAimAsRelative(ReadOnlySpan<byte> message, double now) =>
        InWorld && Poe2ClientMessages.ReadAimAbsolute(message) is { } aim ? Poe2ClientMessages.RelativeAim(aim, Walk.Cell(now)) : null;

    // The wave 87 messages: the answer (often none), or null for a message that is not one of them.
    private IReadOnlyList<byte[]>? HandleClientMessage(ReadOnlySpan<byte> message, double now)
    {
        if (message.Length < 2) return null;
        if (Poe2ClientMessages.ReadAimAtObject(message) is { } atObject) return AimAtObject(atObject.ObjectId, atObject.SkillId);
        if (Poe2ClientMessages.ReadClientError(message) is { } error)
        {
            _clientErrors.Add(error);
            ClientErrorLog?.Invoke(error);
            return [];
        }
        if (Poe2ClientMessages.IsExitToCharacterSelect(message))
        {
            if (ExitToSelectOn) ExitRequested = true;
            return [];
        }
        if (Poe2ClientMessages.ReadSprintWithMoveSetting(message) is bool sprintWithMove)
        {
            _sprintContinuesWithMove = sprintWithMove;
            return [];
        }
        if (Poe2ClientMessages.ReadStashTabOrder(message) is { Kind: InstanceStash.Personal } order)
        {
            foreach (var (tab, position) in order.Order) _stashTabPositions[tab] = position;
            return [];
        }
        // The others this wave frames (chat channel joins, the input mode, target lock, the tutorial panel, settings, the
        // shop's packages, friend answers) need nothing from a single-player server.
        return Poe2ClientMessages.CanFrame((ushort)(message[0] << 8 | message[1])) ? [] : null;
    }

    // C→S 0x1aa: the cursor of a held action went onto an object. Onto a live monster the hold goes on at it (the next
    // swing or cast starts on it); onto anything else it changes nothing.
    private IReadOnlyList<byte[]> AimAtObject(uint objectId, uint skillId)
    {
        if (_held is { } held && held.SkillId == skillId && MonsterIndex(objectId) is not null)
            _held = held with { Target = objectId };
        return [];
    }

    // The dodge roll's key let go while sprinting: with the option on and the player walking, the sprint goes on.
    private bool SprintKeepsOnRelease => _sprintContinuesWithMove && _sprinting && Walk.Walking;
}
