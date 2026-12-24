using System.Text.Json;
using System.Text.RegularExpressions;
using GameServer.Core.Protocol;
using Xunit;

namespace GameServer.Gateway.Tests;

/// <summary>Checks LE2_STAGE against the selected installation before any private campaign test plays a session. A stage
/// that does not fit fails them all with the reason.</summary>
public sealed class LocalStage
{
    public LocalStage()
    {
        string? stage = Environment.GetEnvironmentVariable("LE2_STAGE");
        if (string.IsNullOrWhiteSpace(stage) || !Poe2Build.Is100) return;   // the tests are skipped
        string bundles = Environment.GetEnvironmentVariable("Game_POE2_BUNDLES")
            ?? @"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\Bundles2";
        Console.WriteLine($"[stage] {Check(Path.GetFullPath(stage), bundles, Poe2Build.Profile)}");
    }

    const string Again = "Generate a new stage from the selected installation.";

    /// <summary>The build Steam lists for the installation holding <paramref name="bundles"/>, or null when Steam's
    /// manifest is not there or describes another folder (a copy kept beside the installation).</summary>
    static string? InstalledBuild(string bundles)
    {
        var game = Directory.GetParent(Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundles)));
        if (game?.Parent?.Parent is not { } library) return null;
        string path = Path.Combine(library.FullName, "appmanifest_2694490.acf");
        if (!File.Exists(path)) return null;
        string text = File.ReadAllText(path);
        var folder = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
        var build = Regex.Match(text, "\"buildid\"\\s+\"([0-9]+)\"");
        return build.Success && (!folder.Success || folder.Groups[1].Value.Equals(game.Name, StringComparison.OrdinalIgnoreCase))
            ? build.Groups[1].Value : null;
    }

    /// <summary>Stops on a stage that is unfinished, partial or from another build than the installation. Returns what
    /// could be compared. <c>install_data.py --verify</c> applies the same rules.</summary>
    public static string Check(string stage, string bundles, string expectedProfile)
    {
        string path = Path.Combine(stage, "manifest.json");
        Assert.True(File.Exists(path), $"No manifest.json in {stage}. It is written last, so the run did not finish. {Again}");
        JsonElement manifest = default;
        try
        {
            using var read = JsonDocument.Parse(File.ReadAllText(path));
            manifest = read.RootElement.Clone();
        }
        catch (JsonException e) { Assert.Fail($"Unreadable manifest.json in {stage}: {e.Message} {Again}"); }
        JsonElement? Field(string name, JsonValueKind kind) =>
            manifest.ValueKind == JsonValueKind.Object && manifest.TryGetProperty(name, out var value) && value.ValueKind == kind ? value : null;
        var steps = Field("steps", JsonValueKind.Array);
        var listed = Field("files", JsonValueKind.Array);
        Assert.True(steps is not null && listed is not null, $"The manifest.json in {stage} lists no steps or files. {Again}");
        string? profile = Field("profile", JsonValueKind.String)?.GetString();
        Assert.True(profile == expectedProfile, $"The stage's profile is {profile ?? "missing"}, expected {expectedProfile}. {Again}");
        Assert.True(Field("partial", JsonValueKind.False) is not null,
            $"The stage is partial ({steps.Value.GetArrayLength()} steps). Run the generator without --through.");
        var files = listed.Value.EnumerateArray().Select(f => f.ToString()).ToList();
        var missing = files.Where(f => !File.Exists(Path.Combine(stage, "data", f))).ToList();
        Assert.True(files.Count > 0 && missing.Count == 0,
            $"The stage misses {missing.Count} of its {files.Count} files: {string.Join(", ", missing.Take(3))}. {Again}");
        string? staged = Field("steamBuild", JsonValueKind.String)?.GetString();
        string? installed = InstalledBuild(bundles);
        if (staged is null || !Regex.IsMatch(staged, "^[0-9]+$"))
            return $"The stage does not name its Steam build. Installed: {installed ?? "unknown"}. Not compared.";
        if (installed is null)
            return $"The stage is from Steam build {staged}. The installation's build is not available. Not compared.";
        Assert.True(staged == installed, $"The stage is from Steam build {staged}, the installation is build {installed}. {Again}");
        return $"The stage and the installation are both Steam build {installed}.";
    }
}

/// <summary>The stage check on temporary files. Named after <see cref="RealWorldPoe2Tests"/> so its filter runs both.</summary>
public sealed class RealWorldPoe2TestsStage
{
    const string Whole = """{"profile":"1.0","steamBuild":"200","partial":false,"steps":["passives"],"files":["poe2/a.json"]}""";
    const string Steam = "\"AppState\" { \"installdir\" \"poe2\" \"buildid\" \"200\" \"TargetBuildID\" \"300\" }";

    // A stage and a Steam library made of temporary files. No game data.
    static string Checked(string? manifest, string? steam, string expectedProfile = "1.0")
    {
        var temp = Directory.CreateTempSubdirectory("le2-stage-");
        try
        {
            string stage = Path.Combine(temp.FullName, "stage"), bundles = Path.Combine(temp.FullName, "steamapps/common/poe2/Bundles2");
            Directory.CreateDirectory(Path.Combine(stage, "data/poe2"));
            Directory.CreateDirectory(bundles);
            File.WriteAllText(Path.Combine(stage, "data/poe2/a.json"), "[1]");
            if (manifest is not null) File.WriteAllText(Path.Combine(stage, "manifest.json"), manifest);
            if (steam is not null) File.WriteAllText(Path.Combine(temp.FullName, "steamapps/appmanifest_2694490.acf"), steam);
            return LocalStage.Check(stage, bundles + Path.DirectorySeparatorChar, expectedProfile);
        }
        finally { temp.Delete(recursive: true); }
    }

    [Fact]
    public void Same_build_number_does_not_make_profiles_interchangeable()
    {
        string updated = Whole.Replace("1.0", "1.0.1");
        Assert.Contains("both Steam build 200", Checked(updated, Steam, "1.0.1"));
        Assert.Contains("expected 1.0.1", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Checked(Whole, Steam, "1.0.1")).Message);
        Assert.Contains("profile is 1.0.1", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Checked(updated, Steam)).Message);
    }

    [Fact]
    public void A_whole_stage_of_the_installed_build_is_accepted() =>
        Assert.Contains("both Steam build 200", Checked(Whole, Steam));

    [Theory]
    [InlineData("\"200\"", "\"100\"", "Steam build 100, the installation is build 200")]
    [InlineData("\"1.0\"", "\"0.5.5\"", "profile is 0.5.5")]
    [InlineData("\"profile\":\"1.0\",", "", "profile is missing")]
    [InlineData("false", "true", "partial (1 steps)")]
    [InlineData("\"partial\":false,", "", "partial (1 steps)")]
    [InlineData("a.json\"", "a.json\",\"poe2/gone.json\"", "misses 1 of its 2 files: poe2/gone.json")]
    [InlineData("\"poe2/a.json\"", "", "misses 0 of its 0 files")]
    [InlineData("\"steps\":[\"passives\"],", "", "lists no steps or files")]
    [InlineData(Whole, "[]", "lists no steps or files")]
    [InlineData(Whole, "{", "Unreadable manifest.json")]
    [InlineData(Whole, null, "No manifest.json")]
    public void A_stage_that_does_not_fit_stops_before_the_route(string from, string? to, string message)
    {
        string? manifest = to is null ? null : Whole.Replace(from, to);
        Assert.NotEqual(Whole, manifest);
        Assert.Contains(message, Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => Checked(manifest, Steam)).Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\"installdir\" \"poe2\"")]
    [InlineData("\"installdir\" \"another copy\" \"buildid\" \"100\"")]
    public void An_installation_without_a_known_build_is_reported_and_not_compared(string? steam) =>
        Assert.Contains("installation's build is not available", Checked(Whole, steam));

    [Theory]
    [InlineData("\"unknown\"")]
    [InlineData("null")]
    public void A_stage_without_a_known_build_is_reported_and_not_compared(string build) =>
        Assert.Contains("does not name its Steam build", Checked(Whole.Replace("\"200\"", build), Steam));
}
