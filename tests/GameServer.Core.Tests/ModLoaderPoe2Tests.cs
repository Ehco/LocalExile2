using GameServer.Core.Accounts;
using GameServer.Core.Modding;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The server mods (Modding/ModHost.cs): loading, the hooks a session calls, and a mod that fails.</summary>
public class ModLoaderPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] PunchZombie = Convert.FromHexString("01A500000001020400FF08000010010000" + "00D2" + "000000C8");
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType GoldCoin = new(Poe2Items.GoldCoin, 1943, "Gold", 3718305531, 1, 1, 1, 51072,
        ["Base", "Usable", "Stack"], 10000);

    static byte[][] AllSamples => [.. new[] { "HelloMod", "IdentifiedDrops" }.Select(name => InstanceShopPoe2.ChatLine($"{name} 1.0.0"))];
    static string InstalledMods => Path.Combine(AppContext.BaseDirectory, "mods");

    sealed class TestMod : Mod
    {
        public Action<IModSession>? Enter, Tick;
        public Func<IModSession, string, string, bool>? Command;
        public Action<IModSession, ModKill>? Kill;
        public Action<IModSession, List<Item>>? Drops;
        public override void OnDrops(IModSession s, List<Item> drops) => Drops?.Invoke(s, drops);
        public Action? Unload;
        public override void OnUnload() => Unload?.Invoke();
        public override void OnEnter(IModSession s) => Enter?.Invoke(s);
        public override void OnTick(IModSession s) => Tick?.Invoke(s);
        public override bool OnCommand(IModSession s, string command, string arguments) => Command?.Invoke(s, command, arguments) ?? false;
        public override void OnKill(IModSession s, ModKill kill) => Kill?.Invoke(s, kill);
    }

    static ModHost Host(params TestMod[] mods)
    {
        var host = new ModHost(_ => { });
        for (int i = 0; i < mods.Length; i++) host.Add($"Test{i}", mods[i]);
        return host;
    }

    static InstanceSessionPoe2 Session(ModHost? mods, int seed = 1, Action<uint, uint>? onProgress = null,
        ChestObjectPoe2[]? chests = null)
    {
        var zombie = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(210, 200, 1, MonsterObjectPoe2.BaseComponents));
        return new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Name: "Tester",
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
            monsters: [zombie], chests: chests, random: new Random(seed), gold: 5, onProgress: onProgress, area: Poe2Areas.ById("G1_2"),
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Wisdom.Id] = Wisdom, [GoldCoin.Id] = GoldCoin }) { Mods = mods };
    }

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).ToArray();

    static List<Item> DropsOfTheKill(ModHost? mods, int seed)
    {
        var session = Session(mods, seed);
        session.Handle(AreaGenerated, 0);
        session.Tick(0);
        session.Handle(PunchZombie, 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        Assert.Equal(0, session.MonsterLife(0));
        return [.. session.GroundItems.OrderBy(g => g.Key).Select(g => g.Value.Item)];
    }

    [Fact]
    public void The_sample_mod_loads_from_its_folder_and_answers_its_command()
    {
        var log = new List<string>();
        var session = Session(ModHost.Load(InstalledMods, log.Add));

        Assert.Equal(["HelloMod 1.0.0 loaded", "IdentifiedDrops 1.0.0 loaded"], log);
        session.Handle(AreaGenerated, 0);
        Assert.Contains(session.Tick(0.1), m => m.SequenceEqual(InstanceShopPoe2.ChatLine("Hello Tester! Type /hello.")));
        Assert.Empty(session.Handle(Chat("/Hello"), 0.2));
        Assert.Contains(session.Tick(0.3), m => m.SequenceEqual(InstanceShopPoe2.ChatLine(
            "0 kills since the mod was loaded. You are at (200, 200) in G1_2 with 5 gold.")));
        Assert.Equal(AllSamples, session.Handle(Chat("/mods"), 0.4));
    }

    [Fact]
    public void The_sample_mod_doubles_the_gold_and_nothing_else()
    {
        var mods = ModHost.Load(InstalledMods, _ => { });
        int gold = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var plain = DropsOfTheKill(null, seed);
            var modded = DropsOfTheKill(mods, seed);
            gold += plain.Count(i => i.TypeHash == GoldCoin.Hash);
            Assert.Equal(plain.Select(i => (i.TypeHash, i.TypeHash == GoldCoin.Hash ? i.StackSize * 2 : i.StackSize)),
                modded.Select(i => (i.TypeHash, (int)i.StackSize)));
        }
        Assert.True(gold > 0);
    }

    [Fact]
    public void The_identifying_sample_shows_what_drops_and_leaves_the_rest_alone()
    {
        // Added by another mod in OnKill: every OnKill comes before the first OnDrops.
        static TestMod Adds() => new() { Kill = (s, kill) =>
        {
            var item = s.CreateItem(Wisdom.Id)!;
            kill.Drops.Clear();
            kill.Drops.AddRange([item, .. new[] { ItemRarity.Magic, ItemRarity.Rare, ItemRarity.Unique }.Select(r => item with { Rarity = r, Identified = false })]);
        } };
        var sample = ModHost.Load(InstalledMods, _ => { });
        sample.Add("Adds", Adds());

        Assert.Equal([true, false, false, false], DropsOfTheKill(Host(Adds()), 1).Select(i => i.Identified));
        var shown = DropsOfTheKill(sample, 1);
        Assert.Equal([true, true, true, true], shown.Select(i => i.Identified));
        Assert.Equal([ItemRarity.Normal, ItemRarity.Magic, ItemRarity.Rare, ItemRarity.Unique], shown.Select(i => i.Rarity));
    }

    [Fact]
    public void A_chests_items_go_through_the_mods_too()
    {
        int kills = 0, calls = 0;
        var chest = Poe2Chests.Of(new Poe2Chests.ChestType("Metadata/Chests/MossyChest11",
            ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction"], "m.ao", "Chest", 25, Drops: 10), 205, 200);
        var session = Session(Host(new TestMod
        {
            Kill = (_, _) => kills++,
            Drops = (s, drops) => { calls++; drops.Clear(); drops.Add(s.CreateItem(Wisdom.Id, 7)!); drops.Add(s.CreateItem("Metadata/NoSuchItem")!); },
        }), chests: [chest]);
        session.Handle(AreaGenerated, 0);
        session.Tick(0);

        session.Handle(Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + session.ChestId(0).ToString("X8") + "000000D2" + "000000C8"), 0.1);
        for (int i = 1; i < 20; i++) session.Tick(0.1 + i * 0.1);

        Assert.Equal((0, 1), (kills, calls));
        Assert.Equal(7, Assert.Single(session.GroundItems).Value.Item.StackSize);
    }

    [Fact]
    public void A_folder_that_does_not_load_is_reported_and_the_others_still_load()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(root.CreateSubdirectory("Broken").FullName, "Broken.dll"), "not a DLL");
            root.CreateSubdirectory("Empty");
            // A library without a mod in it.
            string noMod = root.CreateSubdirectory("GameServer.Storage").FullName;
            File.Copy(typeof(GameServer.Storage.SqliteAccountStore).Assembly.Location, Path.Combine(noMod, "GameServer.Storage.dll"));
            // A good mod with its own copy of the server's DLL beside it, as a careless build leaves it: it must get the
            // running one, or its class is no Mod.
            string good = root.CreateSubdirectory("HelloMod").FullName;
            File.Copy(Path.Combine(InstalledMods, "HelloMod", "HelloMod.dll"), Path.Combine(good, "HelloMod.dll"));
            File.Copy(typeof(Mod).Assembly.Location, Path.Combine(good, "GameServer.Core.dll"));
            var host = ModHost.Load(root.FullName, _ => { });

            var lines = host.Describe();
            Assert.Equal(4, lines.Count);
            Assert.StartsWith("Broken (stopped: load: BadImageFormatException", lines[0]);
            Assert.Equal("Empty (stopped: load: FileNotFoundException: no Empty.dll in its folder)", lines[1]);
            Assert.Equal("GameServer.Storage (stopped: load: InvalidOperationException: 0 public Mod classes, expected one)", lines[2]);
            Assert.Equal("HelloMod 1.0.0", lines[3]);
        }
        finally { root.Delete(recursive: true); }   // no DLL is locked
    }

    static readonly byte[] Greeting = InstanceShopPoe2.ChatLine("Hello Tester! Type /hello.");

    static void InstallHello(DirectoryInfo root, int second)
    {
        string dll = Path.Combine(root.CreateSubdirectory("HelloMod").FullName, "HelloMod.dll");
        File.Copy(Path.Combine(InstalledMods, "HelloMod", "HelloMod.dll"), dll, overwrite: true);
        File.SetLastWriteTimeUtc(dll, new DateTime(2026, 1, 1, 0, 0, second, DateTimeKind.Utc));
    }

    [Fact]
    public void A_changed_mod_is_loaded_again_and_enters_the_running_session()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var log = new List<string>();
            using var host = ModHost.Load(root.FullName, log.Add);
            var session = Session(host);
            session.Handle(AreaGenerated, 0);
            Assert.DoesNotContain(session.Tick(0.1), m => m.SequenceEqual(Greeting));

            InstallHello(root, 1);     // installed while the player is in the area
            host.Refresh();
            Assert.Empty(log);         // seen once: perhaps still being copied
            host.Refresh();
            Assert.Equal(["HelloMod 1.0.0 loaded"], log);
            Assert.Single(session.Tick(0.2), m => m.SequenceEqual(Greeting));
            host.Refresh();
            Assert.DoesNotContain(session.Tick(0.3), m => m.SequenceEqual(Greeting));
            Assert.Single(log);        // unchanged

            InstallHello(root, 2);     // the loaded DLL is not locked
            host.Refresh();
            host.Refresh();
            Assert.Equal(["HelloMod 1.0.0 unloaded", "HelloMod 1.0.0 loaded"], log[1..]);
            Assert.Single(session.Tick(0.4), m => m.SequenceEqual(Greeting));

            root.GetDirectories()[0].Delete(recursive: true);
            host.Refresh();
            Assert.Equal("HelloMod 1.0.0 unloaded", log[^1]);
            Assert.Equal(["No mods loaded."], host.Describe());
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void Mods_reload_starts_every_mod_again()
    {
        var session = Session(ModHost.Load(InstalledMods, _ => { }));
        session.Handle(AreaGenerated, 0);
        session.Tick(0.1);

        Assert.Equal(AllSamples, session.Handle(Chat("/mods reload"), 0.2));
        Assert.Single(session.Tick(0.3), m => m.SequenceEqual(Greeting));
    }

    [Fact]
    public void The_watch_takes_up_a_new_mod_by_itself()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var loaded = new ManualResetEventSlim();
            using var host = ModHost.Load(root.FullName, line => { if (line == "HelloMod 1.0.0 loaded") loaded.Set(); });
            host.Watch();
            InstallHello(root, 1);
            Assert.True(loaded.Wait(TimeSpan.FromSeconds(30)));
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void An_unloaded_mod_leaves_the_memory_while_its_session_goes_on()
    {
        static int Loaded() => System.Runtime.Loader.AssemblyLoadContext.All.Count(c => c.Name == "MemoryMod");
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string folder = root.CreateSubdirectory("MemoryMod").FullName;
            // The context has the folder's name, so this test counts only its own; the class inside stays the sample's.
            File.Copy(Path.Combine(InstalledMods, "HelloMod", "HelloMod.dll"), Path.Combine(folder, "MemoryMod.dll"));
            using var host = ModHost.Load(root.FullName, _ => { });
            var session = Session(host);
            session.Handle(AreaGenerated, 0);
            session.Tick(0.1);
            session.Handle(Chat("/hello"), 0.2);
            for (int i = 0; i < 5; i++) { host.Refresh(force: true); session.Tick(1 + i); }

            for (int i = 0; i < 20 && Loaded() > 1; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            Assert.Equal(1, Loaded());
            GC.KeepAlive(session);
        }
        finally { root.Delete(recursive: true); }
    }

    [Fact]
    public void Every_mod_is_told_when_the_server_stops_a_failed_one_too()
    {
        var told = new List<string>();
        var log = new List<string>();
        var host = new ModHost(log.Add);
        host.Add("A", new TestMod { Enter = _ => throw new InvalidOperationException("oops"), Unload = () => told.Add("A") });
        host.Add("B", new TestMod { Unload = () => throw new InvalidOperationException("late") });
        host.Add("C", new TestMod { Unload = () => told.Add("C") });
        var session = Session(host);
        session.Handle(AreaGenerated, 0);
        session.Tick(0.1);

        host.Dispose();

        Assert.Equal(["A", "C"], told);
        Assert.Contains(log, l => l.StartsWith("B failed in OnUnload: System.InvalidOperationException: late"));
    }

    [Fact]
    public void No_mods_folder_is_no_mods()
    {
        var log = new List<string>();
        var host = ModHost.Load(Path.Combine(AppContext.BaseDirectory, "no-such-folder"), log.Add);

        Assert.Empty(log);
        Assert.Equal(["No mods loaded."], host.Describe());
    }

    [Fact]
    public void A_mod_that_throws_stops_and_the_next_one_and_the_kill_go_on()
    {
        int first = 0, second = 0;
        var host = Host(new TestMod { Kill = (_, _) => { first++; throw new InvalidOperationException("oops"); } },
            new TestMod { Kill = (_, _) => second++ });

        var plain = DropsOfTheKill(null, 3);
        Assert.Equal(plain.Select(i => i.TypeHash), DropsOfTheKill(host, 3).Select(i => i.TypeHash));
        DropsOfTheKill(host, 4);

        Assert.Equal((1, 2), (first, second));
        Assert.Equal(["Test0 (stopped: OnKill: InvalidOperationException: oops)", "Test1"], host.Describe());
    }

    [Fact]
    public void Commands_go_to_the_mods_in_order_then_to_the_server()
    {
        var seen = new List<string>();
        bool Take(string who, string command, string arguments) { seen.Add($"{who} {command}|{arguments}"); return command == who; }
        var session = Session(Host(new TestMod { Command = (_, c, a) => Take("one", c, a) }, new TestMod { Command = (_, c, a) => Take("two", c, a) }));
        session.Handle(AreaGenerated, 0);
        session.Tick(0);

        session.Handle(Chat("/one  a B "), 0.1);
        session.Handle(Chat("/TWO"), 0.1);
        session.Handle(Chat("hello"), 0.1);   // no command
        var gold = session.Handle(Chat("/gold 10"), 0.1);

        Assert.Equal(["one one|a B", "one two|", "two two|", "one gold|10", "two gold|10"], seen);
        Assert.Equal(15u, session.Gold);
        Assert.Contains(gold, m => m.SequenceEqual(InstancePassivesPoe2.Gold(15)));
    }

    [Fact]
    public void Enter_comes_once_when_the_client_has_loaded_and_ticks_follow_it()
    {
        var calls = new List<string>();
        var session = Session(Host(new TestMod { Enter = _ => calls.Add("enter"), Tick = _ => calls.Add("tick") }));
        session.WaitForClient = true;

        session.Handle(AreaGenerated, 0);
        session.Tick(1);
        Assert.Empty(calls);
        session.Handle([0x02, 0x21], 2);   // the end of loading
        session.Tick(2.1);
        session.Tick(2.2);

        Assert.Equal(["enter", "tick", "tick"], calls);
    }

    [Fact]
    public void Added_gold_is_shown_and_saved_and_stops_at_the_maximum()
    {
        var saved = new List<uint>();
        var session = Session(Host(new TestMod { Command = (s, _, _) => { s.AddGold(10); s.AddGold(uint.MaxValue); return true; } }),
            onProgress: (_, gold) => saved.Add(gold));
        session.Handle(AreaGenerated, 0);
        session.Tick(0);
        saved.Clear();

        session.Handle(Chat("/rich"), 0.1);
        var sent = session.Tick(0.2);

        Assert.Equal([15u, uint.MaxValue], saved);
        Assert.Contains(sent, m => m.SequenceEqual(InstancePassivesPoe2.Gold(uint.MaxValue)));
    }

    [Fact]
    public void A_mod_can_add_drops_and_an_unknown_type_adds_nothing()
    {
        string? type = null;
        var host = Host(new TestMod { Kill = (s, kill) =>
        {
            kill.Drops.Clear();
            kill.Drops.Add(s.CreateItem(Wisdom.Id, 1000)!);
            kill.Drops.Add(s.CreateItem("Metadata/Items/NoSuchItem")!);
            type = s.TypeOf(kill.Drops[0]);
        } });

        var drop = Assert.Single(DropsOfTheKill(host, 1));
        Assert.Equal((Wisdom.Hash, (ushort)40), (drop.TypeHash, drop.StackSize));
        Assert.Equal(Wisdom.Id, type);
    }
}
