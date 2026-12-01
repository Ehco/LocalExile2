using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// These are controlled inputs. The combatants execute the same Handle/Tick paths as the Gateway.
if (args.Length != 2 || args[0] is not ("baseline" or "held" or "benchmark" or "overlap"))
    throw new ArgumentException("CombatMeasure baseline|held|benchmark NEW_OUTPUT_DIRECTORY");
string mode = args[0], folder = args[1];
if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
    throw new IOException("Use a fresh destination for each run.");
Directory.CreateDirectory(folder);
var types = Poe2Items.Load();
var table = Poe2Gems.Load();
var paths = new[] { Poe2Items.DefaultPath, Poe2Gems.DefaultPath, "data/poe2/supports.json" };
var hashes = paths.ToDictionary(p => p, p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
if (table.FindRow(489)?.Name != "Ice Nova" || table.FindRow(552)?.Name != "Contagion" ||
    table.FindRow(4218)?.Name != "Controlled Destruction" || !types.ContainsKey(Poe2Items.LesserLifeFlask))
    throw new InvalidDataException("Missing or incompatible extracted PoE2 tables.");
const int frames = 561;
var family = new[] { "armour-0", "armour-1000", "recovery", "overlap", "BB", "A", "A-support", "B", "AB", "BA" };
if (mode == "benchmark")
{
    var trials = new List<object>();
    for (int pair = -1; pair < 10; pair++)
    {
        int? checksum = null;
        foreach (var enabled in pair % 2 == 0 ? new[] { false, true } : new[] { true, false })
        {
            var clock = Stopwatch.StartNew();
            int result = Case("AB", enabled);
            clock.Stop();
            if (checksum.HasValue && checksum.Value != result) throw new InvalidDataException("Recording changed the outcome.");
            checksum = result;
            if (pair >= 0) trials.Add(new { pair, enabled, elapsed_ms = clock.Elapsed.TotalMilliseconds, checksum });
        }
    }
    File.WriteAllText(Path.Combine(folder, "benchmark.json"), JsonSerializer.Serialize(new { workload = "AB", frames,
        scope = "construct session, Handle, Tick, drain and close recording; tables preloaded; warmup excluded", trials }));
}
else foreach (var label in mode == "held" ? new[] { "armour-17" } : mode == "overlap" ? new[] { "overlap" } : family) Case(label, true);

int Case(string label, bool enabled)
{
    var isArmour = label.StartsWith("armour-", StringComparison.Ordinal);
    bool recovery = label is "recovery" or "overlap", support = label == "A-support";
    int armour = isArmour ? int.Parse(label[7..]) : 0;
    var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
        [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: label == "overlap" ? 2000 : 20000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
    var attack = new Poe2Monsters.Attack(label == "overlap" ? 24 : 40, label == "overlap" ? 24 : 40, label == "overlap" ? 2000 : 20000, 7, 21391, 26777, ContactMs: 500);
    var stats = new Poe2Monsters.LevelStats(2, 200, 10, 10, Accuracy: 1000, Evasion: 0, Armour: armour);
    Poe2Monster Target(int x, bool attacks) => new(variety.Id, 1736, 2,
        new MonsterObjectPoe2(x, 200, 200, MonsterObjectPoe2.BaseComponents), attacks ? variety : null, stats, attacks ? attack : null);
    var skills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    var gems = new List<int> { Poe2Gems.Encode(489, 1, 0), Poe2Gems.Encode(552, 1, 1) };
    if (support) gems.Add(Poe2Gems.EncodeSupport(4218, 1, 0, 0));
    var player = new PlayerObjectPoe2(200, 200, Life: 58, Mana: 48, EnergyShield: 16,
        Skills: [.. skills, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(skills))]);
    var session = new InstanceSessionPoe2(player, monsters: [Target(205, recovery), Target(209, false)], random: new Random(1),
        gemTable: table, gems: gems, itemTypes: types, startingFlasks: true) { CombatRules = true, CombatRandom = new Random(104) };
    using var trace = enabled ? new CombatMeasurementPoe2(folder, label, "session_fixture", new { target_build = 26744644,
        case_id = label, sources = hashes, damage_seed = 1, defence_seed = 104, frame_step_s = 0.025,
        fixture = "scripts/dev/combat-measure/Program.cs#Case" }, verbose: mode != "benchmark") : null;
    if (trace is not null) session.AttachMeasurement(trace);
    session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
    var usePunch = Convert.FromHexString("01A500000001020400FF0800001001000000D2000000C8");
    void Cast(char letter, double t)
    {
        uint skill = InstanceGemsPoe2.FirstGemSkillId + (letter == 'B' ? 1u : 0u);
        session.Handle(Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF000000000500000000"), t);
        session.Handle(Convert.FromHexString("01AC00"), t);
    }
    for (int frame = 0; frame < frames; frame++)
    {
        double t = frame / 40.0;
        if (frame == 0 && isArmour)
        {
            session.Handle(usePunch, t);
            session.Handle(Convert.FromHexString("01AC00"), t);
        }
        if (frame == (label == "overlap" ? 112 : 40) && recovery) session.Handle(Convert.FromHexString("008C0000000000"), t);
        if (!isArmour && !recovery)
        {
            if (frame == 0) Cast(label[0], t);
            if (frame == 80 && label is "AB" or "BA" or "BB") Cast(label[1], t);
        }
        session.Tick(t);
    }
    return session.MonsterLife(0) + session.MonsterLife(1) + session.PlayerLife + session.PlayerMana + session.PlayerEnergyShield;
}
