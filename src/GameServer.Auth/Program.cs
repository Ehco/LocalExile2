using System.Net;
using System.Net.Sockets;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Storage;

// PoE2 Auth uses a local account and shares the save database and instance secret with Gateway.
// The control listener is loopback only. Configure Game_LOGIN_PORT to match the local setup.
if (!GameServer.Core.Protocol.Poe2Build.AcceptsClient(Environment.GetEnvironmentVariable("Game_CLIENT")))
{
    Console.Error.WriteLine("Only PoE2 is supported. Unset Game_CLIENT or use poe2.");
    return 2;
}

const string DefaultKeys = "data/login-keys.json";
string cmd = args.Length > 0 ? args[0] : "serve";
static string? LayoutArg(string[] a)
{
    int i = Array.IndexOf(a, "--layout");
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
}

try
{
switch (cmd)
{
    case "passwd" when args.Length >= 3:
    {
        var service = new AccountService(SqliteAccountStore.Open());
        var r = service.SetPassword(args[1], args[2]);
        Console.WriteLine(r.Ok ? $"[auth] password of {args[1]} changed; restart Auth to use it"
            : $"[auth] {args[1]}: {r.Error}");
        return r.Ok ? 0 : 1;
    }
    case "keygen" when args.Length >= 2:
    {
        string outPath = args.Length > 2 ? args[2] : DefaultKeys;
        if (File.Exists(outPath)) { Console.Error.WriteLine($"[auth] {outPath} exists; delete it to regenerate."); return 1; }
        byte[] bytes = File.ReadAllBytes(args[1]);
        Console.WriteLine($"[auth] {ClientImage.Fingerprint.Of(bytes)}");
        var image = ClientImage.Load(bytes, LayoutArg(args));
        Console.WriteLine($"[auth] {image.Layout.Name}: login key blobs at file offset 0x{image.Offset:x}");
        var keys = LoginServerKeys.Generate(image);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        File.WriteAllText(outPath, keys.ToJson());
        Console.WriteLine($"[auth] wrote {outPath}");
        return 0;
    }
    case "probe" when args.Length >= 2:
    {
        byte[] bytes = File.ReadAllBytes(args[1]);
        Console.WriteLine($"[auth] {ClientImage.Fingerprint.Of(bytes)}");
        var fits = ClientImage.DetectAll(bytes);
        Console.WriteLine(fits.Count > 1
            ? $"[auth] {fits.Count} layouts fit these bytes ({string.Join(", ", fits.Select(l => l.Name))}) — " +
              $"taking the most specific, {fits[0].Name}; pass --layout to override"
            : $"[auth] key layout: {fits[0].Name}");
        var image = ClientImage.Load(bytes, LayoutArg(args));
        var key = image.ReadVerifyKey();
        Console.WriteLine($"[auth] {image.Layout.Name}: SPKI at file offset 0x{image.Offset:x}, " +
            $"DSA p {key.P.GetBitLength()} bits, q {key.Q.GetBitLength()} bits, y {key.Y.GetBitLength()} bits");
        var ssoText = image.Layout.ServerStaticPublicOffset is int sso
            ? (sso < 0 ? $"-0x{(-sso):x}" : $"+0x{sso:x}") : "(not mapped)";
        var csoText = image.Layout.ClientStaticPrivateOffset is int cso
            ? (cso < 0 ? $"-0x{(-cso):x}" : $"+0x{cso:x}") : "(not mapped)";
        Console.WriteLine($"[auth] server static public at SPKI{ssoText} (rel.): " +
            (image.Layout.ServerStaticPublicOffset is int _
                ? (LoginGroups.Static.IsValidElement(image.ReadServerStaticPublic()) ? "valid subgroup element" : "NOT a subgroup element")
                : "not mapped"));
        Console.WriteLine($"[auth] client static private at SPKI{csoText} (rel.): " +
            (image.Layout.ClientStaticPrivateOffset is int _
                ? (image.ReadClientStaticPrivate() > 0 ? "non-zero exponent" : "zeroed")
                : "not mapped"));
        return 0;
    }
    case "patch" when args.Length >= 3:
    {
        if (Path.GetFullPath(args[1]).Equals(Path.GetFullPath(args[2]), StringComparison.OrdinalIgnoreCase))
        { Console.Error.WriteLine("[auth] refusing to overwrite the input; give a different output path."); return 1; }
        var keys = LoginServerKeys.FromJson(File.ReadAllText(args.Length > 3 ? args[3] : DefaultKeys));
        byte[] bytes = File.ReadAllBytes(args[1]);
        Console.WriteLine($"[auth] {ClientImage.Fingerprint.Of(bytes)}");
        var image = ClientImage.Load(bytes, LayoutArg(args));
        Console.WriteLine($"[auth] {image.Layout.Name}: login key blobs at file offset 0x{image.Offset:x}");
        image.Patch(keys);
        image.VerifyPatched(keys);
        File.WriteAllBytes(args[2], image.Bytes);
        Console.WriteLine($"[auth] wrote {args[2]} (verified: {image.Layout.Name} layout re-detected, keys match)");
        return 0;
    }
    case "serve":
        await Serve(LoginServerKeys.FromJson(File.ReadAllText(args.Length > 1 ? args[1] : DefaultKeys)));
        return 0;
    default:
        Console.Error.WriteLine("usage: GameServer.Auth probe <Game.exe> | keygen <Game.exe> [keys.json] | patch <Game.exe> <out.exe> [keys.json] | passwd <account> <password> | serve [keys.json]   (probe/keygen/patch take --layout \"<name>\")");
        return 2;
}
}
catch (FormatException ex)
{
    Console.Error.WriteLine($"[auth] {ex.Message} See Agents/docs/poe2-1.0.md for the supported PoE2 profile.");
    return 1;
}
catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
{
    Console.Error.WriteLine($"[auth] file not found: {ex.Message} (run from the repository root; see Agents/docs/poe2-1.0.md)");
    return 1;
}

static async Task Serve(LoginServerKeys keys)
{
    var accounts = new AccountService(SqliteAccountStore.Open());
    Console.OutputEncoding = System.Text.Encoding.UTF8; // decoded wide strings
    GameServer.Core.Diagnostics.ServerLog.Install("auth");   // after the encoding: it wraps the console writer as it is
    int port = int.TryParse(Environment.GetEnvironmentVariable("Game_LOGIN_PORT"), out var p) ? p : 20493;
    // The local Steam profile is a shared development identity. Never expose it over a network.
    var bind = IPAddress.Parse(Environment.GetEnvironmentVariable("Game_BIND") ?? "127.0.0.1");
    if (!IPAddress.IsLoopback(bind))
    {
        Console.Error.WriteLine("[auth] PoE2 requires a loopback Game_BIND.");
        Environment.Exit(2);
    }
    var listener = new TcpListener(bind, port);
    listener.Start();
    var keyring = InstanceKeyring.LoadOrCreate(Environment.GetEnvironmentVariable("Game_INSTANCE_SECRET") ?? Path.Combine("data", "instance-secret.bin"));
    // Use a stable seed unless a test requests another one.
    uint fixedSeed = uint.TryParse(Environment.GetEnvironmentVariable("Game_SEED"), out var seed) ? seed : 1;
    bool laterActs = Environment.GetEnvironmentVariable("Game_POE2_LATER_ACTS") == "1";
    var registry = new GameServer.Core.World.InstanceRegistry
    {
        SeedFor = hash => laterActs ? GameServer.Core.World.Poe2Areas.CampaignSeed(hash, fixedSeed) : fixedSeed
    };
    var directory = new InstanceDirectory(registry, accounts);
    _ = directory.ServeControlAsync(InstanceControl.Port);
    var poe2 = Poe2Login.FromEnvironment();
    Console.WriteLine($"[auth] PoE2 profile {(Poe2Build.Is100 ? "1.0" : "0.5.5")}");
    // Created now, so a bad Game_POE2_ACCOUNT stops Auth instead of failing every login.
    var steam = accounts.LoginTrusted(poe2.Account);
    if (!steam.Ok)
    {
        Console.Error.WriteLine($"[auth] Game_POE2_ACCOUNT \"{poe2.Account}\" cannot be used: {steam.Error} (3 to 32 letters, digits, _ or -)");
        Environment.Exit(1);
    }
    Console.WriteLine($"[auth] login server on tcp/{port}, PoE2 account {poe2.Account}");
    Console.WriteLine($"[auth] leagues: {string.Join(", ", LeagueCatalog.FromEnvironment().All.Select(l => l.Name))}");
    using var shutdown = new CancellationTokenSource();
    using var localStop = GameServer.Core.Diagnostics.LocalStop.Listen(shutdown);
    while (true)
    {
        TcpClient tcp;
        try { tcp = await listener.AcceptTcpClientAsync(shutdown.Token); }
        catch (OperationCanceledException) { listener.Stop(); break; }
        _ = Task.Run(() => HandleConnection(tcp, keys, accounts, keyring, directory, poe2));
    }
}

static async Task HandleConnection(TcpClient tcp, LoginServerKeys keys, AccountService accounts, InstanceKeyring keyring,
    InstanceDirectory directory, Poe2Login poe2)
{
    string peer = tcp.Client.RemoteEndPoint?.ToString() ?? "?";
    Console.WriteLine($"[auth] {peer} connected");
    try
    {
        using (tcp)
        {
            var stream = tcp.GetStream();
            byte[] buf = new byte[64 * 1024];
            int have = 0;
            KeyExchange? hello;
            int used;
            while (!KeyExchange.TryDecode(buf.AsSpan(0, have), out hello, out used))
            {
                int n = await stream.ReadAsync(buf.AsMemory(have));
                if (n == 0) { Console.WriteLine($"[auth] {peer} closed before key exchange"); return; }
                have += n;
            }
            Console.WriteLine($"[auth] {peer} 0x0002 client key {hello!.Key.Length} bytes, sig {hello.Signature.Length} bytes");

            var (reply, ciphers) = new ServerHandshake(keys).Respond(hello);
            await stream.WriteAsync(reply);
            Console.WriteLine($"[auth] {peer} key exchange answered; traffic is now Salsa20");

            // Anything the client sent after its 0x0002 is already ciphertext.
            var dialect = Poe2Build.Login;
            var incoming = new LoginMessageStream(LoginDirection.ClientToServer, dialect);
            InstanceDirectory.LoginLink? link = null;
            var session = new LoginServerSession(accounts)
            {
                InstancePort = ushort.TryParse(Environment.GetEnvironmentVariable("Game_GATEWAY_PORT"), out var port)
                    && port != 0 ? port : (ushort)6112,
                Keyring = keyring, Leagues = LeagueCatalog.FromEnvironment(), CharacterDeleted = SetSaveAside,
                Assign = s => directory.AssignStart(s, link!),
                SteamAccount = poe2.Account, SteamCharacter = poe2.Character,
                Notice = text => Console.WriteLine($"[auth] {peer} {text}"),
                // Auth runs separately from Gateway, so the character screen also needs its own unique art lookup.
                // Wave 94: dressed in the worn cosmetics with Game_POE2_MTX_DRAW=1 (data/poe2/mtx-looks.json).
                Poe2Preview = c => GameServer.Core.World.Poe2CosmeticLooks.DressPreview(
                    GameServer.Core.World.Poe2Equipment.Preview(c.Items, Poe2ItemTypeCache.ByHash.Value,
                        Poe2ItemTypeCache.Uniques.Value), c.Poe2Cosmetics),
            };
            link = new InstanceDirectory.LoginLink(stream, ciphers, session, peer, dialect);
            byte[] rest = buf[used..have];
            try
            {
                // A PoE2 client's first message carries its Steam ticket: no raw dumps of it if it cannot be decoded.
                bool HideRaw() => session.Session is null;
                if (rest.Length > 0) await Reply(link, Receive(peer, ciphers, incoming, rest, HideRaw()));
                while (!session.Failed)
                {
                    int n = await stream.ReadAsync(buf);
                    if (n == 0) break;
                    await Reply(link, Receive(peer, ciphers, incoming, buf[..n], HideRaw()));
                }
            }
            finally { directory.Forget(link); }
            if (session.Failed) Console.WriteLine($"[auth] {peer} login failed; closing so the client can retry");
            if (incoming.Undecoded.Count > 0 && !incoming.Desynced)
                Console.WriteLine($"[auth] {peer} closed with {incoming.Undecoded.Count} bytes of an incomplete message");
        }
    }
    catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException or System.Security.Cryptography.CryptographicException)
    {
        Console.WriteLine($"[auth] {peer} error: {GameServer.Core.Diagnostics.ServerLog.Describe(ex)}");
    }
    Console.WriteLine($"[auth] {peer} disconnected");
}

// Decrypts a chunk and logs each complete message. After an unknown id the stream can't be resynchronized (no length
// prefix), so the rest is hex-dumped as it arrives, or only counted with hideRaw.
static List<ILoginMessage> Receive(string peer, ConnectionCiphers ciphers, LoginMessageStream incoming, byte[] data, bool hideRaw = false)
{
    ciphers.Receive.Process(data);
    bool wasDesynced = incoming.Desynced;
    var messages = incoming.Push(data);
    foreach (var m in messages)
        Console.WriteLine($"[auth] {peer} <= {LoginMessageFormat.Describe(Redact(m))}");
    if (!incoming.Desynced) return messages;
    if (!wasDesynced) Console.WriteLine($"[auth] {peer} cannot decode further: {incoming.Error}");
    if (hideRaw) Console.WriteLine($"[auth] {peer} {(wasDesynced ? data.Length : incoming.Undecoded.Count)} undecoded bytes not shown (before login)");
    else if (!wasDesynced) Dump([.. incoming.Undecoded]);
    else Dump(data);
    return messages;
}

// Password digests, saved-login tokens/tickets and machine ids stay out of logs: a client with saved login details
// sends a token for the real account it remembers.
static ILoginMessage Redact(ILoginMessage m) => m switch
{
    AccountLogin l => l with { PasswordDigest = [], MachineIdA = [], MachineIdB = [] },
    TokenLoginPoe2 t => t with { Token = [], MachineIdA = [], MachineIdB = [] },
    TicketLogin t => t with { Ticket = "<redacted>", MachineIdA = [], MachineIdB = [] },
    EpicLogin e => e with { Token = [] },
    TwoDigests d => d with { DigestA = [], DigestB = [] },
    CreateCharacterPoe2 r => r with { PasswordDigest = [] },
    _ => m,
};

// A deleted character's save in the database went to deleted_characters with the deletion itself (SqliteAccountStore). A
// save from before the database (data/saves/<name>.json, the Gateway hasn't imported it yet) moves to data/saves/deleted/,
// so a new character with that name starts with its class's kit and the old one can still be recovered by hand.
static void SetSaveAside(string character)
{
    Console.WriteLine($"[auth] {character} deleted; its save, if it had one, is in deleted_characters ({SaveDatabase.DefaultPath})");
    string folder = Path.Combine("data", "saves");
    string safe = string.Concat(character.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_'));
    string path = Path.Combine(folder, safe + ".json");
    if (!File.Exists(path)) return;
    string deleted = Path.Combine(folder, "deleted");
    Directory.CreateDirectory(deleted);
    string to = Path.Combine(deleted, $"{safe}-{DateTime.UtcNow:yyyyMMddHHmmss}.json");
    File.Move(path, to);
    Console.WriteLine($"[auth] {character} deleted; save moved to {to}");
}

static async Task Reply(InstanceDirectory.LoginLink link, List<ILoginMessage> received)
{
    foreach (var m in received)
        foreach (var reply in link.Session.Handle(m))
            await link.SendAsync(reply);
}

static void Dump(byte[] data)
{
    for (int i = 0; i < data.Length; i += 16)
    {
        var row = data.AsSpan(i, Math.Min(16, data.Length - i));
        string ascii = new(row.ToArray().Select(b => b is >= 0x20 and < 0x7f ? (char)b : '.').ToArray());
        Console.WriteLine($"        {i:x4}  {Convert.ToHexString(row).ToLowerInvariant(),-32}  {ascii}");
    }
}

// Local PoE2 account settings.
sealed record Poe2Login(string Account, string Character)
{
    public static readonly bool CampaignStart = Environment.GetEnvironmentVariable("Game_POE2_CAMPAIGN_START") == "1";
    // Game_POE2_START_AREA (a HASH16 in hex, e.g. 9875 for Clearfell) starts in another area, for tests.
    public static readonly ushort? StartArea =
        ushort.TryParse(Environment.GetEnvironmentVariable("Game_POE2_START_AREA"),
            System.Globalization.NumberStyles.HexNumber, null, out ushort area) ? area : null;

    public static Poe2Login FromEnvironment() =>
        new(Environment.GetEnvironmentVariable("Game_POE2_ACCOUNT") ?? "steam",
            Environment.GetEnvironmentVariable("Game_POE2_CHARACTER") ?? "Exile");
}

// The PoE2 item types by hash, for the character screen's preview (data/poe2/item-types.json).
static class Poe2ItemTypeCache
{
    public static readonly Lazy<GameServer.Core.World.Poe2Uniques> Uniques = new(() => GameServer.Core.World.Poe2Uniques.Load());
    public static readonly Lazy<IReadOnlyDictionary<uint, GameServer.Core.World.Poe2Items.ItemType>> ByHash = new(() =>
        GameServer.Core.World.Poe2Items.Load().Values.GroupBy(t => t.Hash).ToDictionary(g => g.Key, g => g.First()));
}
