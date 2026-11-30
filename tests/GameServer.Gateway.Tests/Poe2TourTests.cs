using System.Text.Json;

namespace GameServer.Gateway.Tests;

// The PoE2 capture tour (Game_POE2_TOUR): its list, the saved state across a restart, the wait for the recorder's trace,
// the per-stop record and a seed the client cannot generate.
public class Poe2TourTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), $"poe2tour{Guid.NewGuid():N}");

    public Poe2TourTests()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllLines(List, ["# a list", "G1_2 11", "G1_3 22 # Mud Burrow", "Elsewhere 33 a1b2", "Unknown 44", "G1_4 0"]);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    string List => Path.Combine(_folder, "tour.txt");
    string Log => Path.Combine(_folder, "Client.txt");

    static ushort? HashOf(string id) => id switch { "G1_2" => 0x9875, "G1_3" => 0x9ab2, _ => null };

    Poe2Tour Tour(string? clientLog = null) => new(List, HashOf, Path.Combine(_folder, "left.txt"), _folder,
        Path.Combine(_folder, "stops.jsonl"), clientLog) { Timeout = TimeSpan.FromSeconds(3), Settle = TimeSpan.FromMilliseconds(100) };

    [Fact]
    public void The_list_takes_known_areas_and_given_hashes()
    {
        var (stops, unknown) = Poe2Tour.Read(File.ReadLines(List), HashOf);

        Assert.Equal([new("G1_2", 0x9875, 11), new("G1_3", 0x9ab2, 22), new Poe2Tour.Stop("Elsewhere", 0xa1b2, 33)], stops);
        Assert.Equal(["Unknown", "G1_4 0"], unknown);
    }

    [Fact]
    public void A_stop_under_way_is_tried_again_after_a_restart()
    {
        var tour = Tour();
        Assert.StartsWith("PoE2 tour of 3 (area, seed) pairs", tour.Load());
        Assert.True(tour.Waiting);
        Assert.Equal(new("G1_2", 0x9875, 11), tour.Next());
        Assert.True(tour.IsCurrent(0x9875, 11));
        Assert.False(tour.IsCurrent(0x9875, 12));

        var again = Tour();
        Assert.Equal($"PoE2 tour resumed from {again.StateFile}: 0 captured, 0 missed, 3 left", again.Load());
        Assert.Equal(new("G1_2", 0x9875, 11), again.Next());
    }

    [Fact]
    public async Task A_stop_ends_once_its_trace_is_written_and_its_files_settle()
    {
        var tour = Tour();
        tour.Load();
        var stop = tour.Next()!;
        tour.MarkArrived();
        var waiting = tour.WaitForCapture(stop);
        await Task.Delay(300);
        File.WriteAllText(Path.Combine(_folder, "G1_2_seed11.gen.json"),
            JsonSerializer.Serialize(new { tileHash = 892597717u, finalSeed = 11u, draws = new[] { new object[] { "n", "0x1", 2, 1 } }, tiles = Array.Empty<int>() }));

        Assert.True(await waiting);
        Assert.True(tour.Waiting);
        tour.Record(stop, "captured", (892597717u, 5u));

        var record = JsonDocument.Parse(File.ReadAllLines(tour.RecordsFile).Single()).RootElement;
        Assert.Equal("captured", record.GetProperty("outcome").GetString());
        Assert.True(record.GetProperty("tileHashMatches").GetBoolean());
        Assert.Equal(1, record.GetProperty("draws").GetInt32());
        Assert.Equal("1 of 3 captured, 0 missed, 2 left", tour.Summary());
        // A restart goes on at the next stop.
        var resumed = Tour();
        resumed.Load();
        Assert.Equal(new("G1_3", 0x9ab2, 22), resumed.Next());
    }

    [Fact]
    public async Task A_trace_older_than_the_stop_does_not_count()
    {
        File.WriteAllText(Path.Combine(_folder, "G1_2_seed11.gen.json"), "{}");
        File.SetLastWriteTimeUtc(Path.Combine(_folder, "G1_2_seed11.gen.json"), DateTime.UtcNow.AddMinutes(-5));
        var tour = Tour();
        tour.Load();
        var stop = tour.Next()!;

        Assert.False(await tour.WaitForCapture(stop));
        Assert.Equal("0 of 3 captured, 1 missed, 2 left", tour.Summary());
    }

    [Fact]
    public void A_seed_the_client_cannot_generate_ends_the_stop_as_failed()
    {
        var tour = Tour(Log);
        tour.Load();
        var stop = tour.Next()!;
        Assert.Null(tour.Failed(stop));

        File.WriteAllLines(Log, ["[DEBUG Client 1] Generating level 2 area \"G1_2\" with seed 11",
            "[CRIT Client 1] Terrain generation failed: : Could not tilise edge X"]);

        Assert.Equal("Terrain generation failed: : Could not tilise edge X", tour.Failed(stop));
        Assert.True(tour.Waiting);
        Assert.Contains("\"outcome\":\"client failed\"", File.ReadAllText(tour.RecordsFile));
        Assert.Equal(new("G1_3", 0x9ab2, 22), tour.Next());
    }

    [Fact]
    public void A_finished_tour_stays_finished_until_its_state_is_deleted()
    {
        var tour = Tour();
        tour.Load();
        while (tour.Next() is not null) { }

        Assert.StartsWith("PoE2 tour already finished", Tour().Load());
        File.Delete(tour.StateFile);
        Assert.StartsWith("PoE2 tour of 3", Tour().Load());
    }
}
