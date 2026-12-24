using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using GameServer.Data.Terrain.Generation;
using Xunit;
using Xunit.Abstractions;

namespace GameServer.Gateway.Tests;

/// <summary>From a late boss's record to its script and its place, on the local build: Act 4, an interlude, a trial and a
/// pinnacle arena (Agents/docs/poe2-late-bosses.md). Named after <see cref="RealWorldPoe2Tests"/> so its filter runs both.</summary>
[Collection("Private campaign")]
public sealed class RealWorldPoe2TestsLateBosses(ITestOutputHelper output, LocalBundles bundles) : IClassFixture<LocalBundles>
{
    static string? Stage => Environment.GetEnvironmentVariable("LE2_STAGE") is { } s && !string.IsNullOrWhiteSpace(s) ? Path.GetFullPath(s) : null;

    static string? NoStage => Stage is null ? "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md."
        : Poe2Build.Is100 ? null : "The staged data is for the PoE2 1.0 profile.";

    sealed class LocalWorldTheoryAttribute : TheoryAttribute { public LocalWorldTheoryAttribute() => Skip = NoStage; }

    // install_data.py --late-bosses adds bosses-late.json to the private stage.
    sealed class LateRecordsTheoryAttribute : TheoryAttribute
    {
        public LateRecordsTheoryAttribute() => Skip = NoStage
            ?? (File.Exists(Path.Combine(Stage!, Poe2BossesLate.DefaultPath)) ? null : "The stage has no bosses-late.json. See Agents/docs/poe2-late-bosses.md.");
    }

    public enum Made { Yes, UnwrittenComponent, NoVariety }

    const string M = "Metadata/Monsters/";

    /// <summary>Seed 1. <paramref name="points"/> are the room points named after a map boss; only "mapboss" is a place for
    /// one, with the boss room's minimap icon.</summary>
    [LocalWorldTheory]
    [InlineData("G4_7", M + "Bird2/MutantBird2NOUltimatum", "mapboss", true, Made.Yes)]
    [InlineData("G4_4_2", M + "YamaBoss/YamaBoss", "mapboss", true, Made.UnwrittenComponent)]
    [InlineData("G6_2", M + "Asala/AsalaDreamBoss", "mapboss", true, Made.Yes)]
    [InlineData("G3_10", M + "Ultimatum/ChimeraUltimatumBoss__", "mapboss4", false, Made.Yes)]
    [InlineData("MapUberBoss_Monolith", M + "AtlasBosses/DemonClawBoss/DemonClawBoss", "mapboss", true, Made.NoVariety)]
    public void A_late_boss_needs_a_known_point_and_a_variety_the_server_can_write(string area, string boss, string points, bool placed, Made made)
    {
        var level = bundles.Generate(area, 1);
        Assert.Equal([points], level.Points.Select(p => p.Name).Where(n => n.StartsWith("mapboss", StringComparison.Ordinal)).Distinct());
        // The places the Gateway's Poe2BossObjects offers.
        IReadOnlyList<Poe2Areas.PlacedObject> objects = [.. level.Objects.Select(ServerLevelsPoe2.ToArea)];
        var spots = level.Points.Where(p => p.Name == "mapboss").Select(p => (p.X, p.Y, p.Angle))
            .Concat(objects.Where(o => o.Type.EndsWith("BossRoomMinimapIcon", StringComparison.Ordinal)).Select(o => (o.X, o.Y, o.Rotation)));
        var log = new List<string>();
        var bosses = Poe2Bosses.Load(Path.Combine(Stage!, Poe2Bosses.DefaultPath));
        Assert.Contains(bosses.InArea(area), b => b.Id == boss);
        var all = bosses.Place(area, objects, spots, new HashSet<string>(), log.Add);
        Assert.Equal(placed ? 1 : 0, all.Count(o => o.Type == boss));
        Assert.Contains(log, l => placed ? l.StartsWith("boss ", StringComparison.Ordinal) : l.StartsWith("no spot for ", StringComparison.Ordinal) && l.Contains(boss, StringComparison.Ordinal));

        var varieties = Poe2Monsters.Load(Path.Combine(Stage!, Poe2Monsters.DefaultPath));
        Assert.Equal(made != Made.NoVariety, varieties.ContainsKey(boss));
        var notes = new List<string>();
        bool before = MonsterObjectPoe2.AllowNoDataExtras;
        try
        {
            MonsterObjectPoe2.AllowNoDataExtras = true;   // as with Game_POE2_BOSSES=1
            var monsters = Poe2Monsters.InArea([new(boss, null, null, 10, 10, 0)], varieties, 50,
                Poe2Monsters.LoadLevels(Path.Combine(Stage!, Poe2Monsters.DefaultLevelsPath)), notes);
            Assert.Equal(made == Made.Yes ? 1 : 0, monsters.Count);
        }
        finally { MonsterObjectPoe2.AllowNoDataExtras = before; }
        if (made == Made.UnwrittenComponent) Assert.Contains("not written", Assert.Single(notes), StringComparison.Ordinal);
        output.WriteLine($"{area} {level.Width}x{level.Height}: {string.Join("; ", log)}; {made} {string.Join("; ", notes)}");
    }

    /// <summary>With the late records each of the samples gets a late script; without them the moves of bosses.json.</summary>
    [LateRecordsTheory]
    [InlineData(M + "Bird2/MutantBird2NOUltimatum", 3, "EAAMutantBirdVomitPeck")]
    [InlineData(M + "YamaBoss/YamaBoss", 4, "MeleeAtAnimationSpeedChaos")]
    [InlineData(M + "Asala/AsalaDreamBoss", 1, "MAASAsalaSwordCombo")]
    [InlineData(M + "Ultimatum/ChimeraUltimatumBoss__", 1, "GAChimeraBossGroundslam")]
    [InlineData(M + "AtlasBosses/DemonClawBoss/DemonClawBoss", 2, "MPSDemonClawBossFireball")]
    public void A_late_boss_gets_the_script_of_its_record(string boss, int phases, string move)
    {
        var registry = new BossRegistryPoe2();
        InstanceSessionPoe2.RegisterLate(registry, Poe2BossesLate.Load(Path.Combine(Stage!, Poe2BossesLate.DefaultPath)));
        var script = registry.Find(boss)!;
        Assert.Equal(phases, script.Phases.Count);
        Assert.All(script.Phases, p => Assert.NotEmpty(p.Moves));
        Assert.Contains(script.Phases[0].Moves, m => m.Effect == move);
        var fallback = BossScriptPoe2.FromData(Poe2Bosses.Load(Path.Combine(Stage!, Poe2Bosses.DefaultPath)).Find(boss)!);
        Assert.NotEmpty(Assert.Single(fallback.Phases).Moves);
        output.WriteLine($"{boss.Split('/')[^1]}: moves per phase {string.Join(", ", script.Phases.Select(p => p.Moves.Count))}; bosses.json alone {fallback.Phases[0].Moves.Count}, first {fallback.Phases[0].Moves[0].Effect}");
    }
}
