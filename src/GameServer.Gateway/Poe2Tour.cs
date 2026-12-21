using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>Dev: the PoE2 capture tour (Game_POE2_TOUR=&lt;file&gt;; off by default). PoE1's /tour (CaptureTour) for the
/// PoE2 Gateway, which has no chat: the file lists "&lt;area id&gt; &lt;seed&gt; [HASH16 hex]" lines (# comments; the
/// hash for an area the Gateway does not know). When the character is in the world (its 0x9a) the Gateway sends it to a
/// new instance of the next stop with that seed (0x2f1, then Auth's "transfer" with New and Seed, so 0x1e carries the
/// seed and the client generates the area at it); once scripts/walkmaps/poe2_walkmap.py has written the load's
/// generation trace (&lt;area&gt;_seed&lt;seed&gt;.gen.json) and its files have settled, it goes on. Each stop appends a
/// JSON line to <see cref="RecordsFile"/> (the client's 0x9a tile hash against the trace's). What is left is kept in
/// <see cref="StateFile"/>: a Gateway restart resumes there, and a finished tour stays finished until that file is
/// deleted. A seed the client cannot generate: the client logs "Terrain generation failed" and hangs; with
/// Game_POE2_CLIENT_LOG naming its Client.txt the stop is recorded as failed and the next arrival goes on.</summary>
sealed class Poe2Tour
{
    public sealed record Stop(string Area, ushort Hash, uint Seed);

    readonly object _lock = new();
    readonly Queue<Stop> _left = new();
    readonly Func<string, ushort?> _hashOf;

    public string ListFile { get; }
    public string StateFile { get; }
    /// <summary>Where poe2_walkmap.py writes (data/walkability).</summary>
    public string Folder { get; }
    public string RecordsFile { get; }
    public static string? ClientFailure(string area, uint seed, string clientLog)
    {
        if (!File.Exists(clientLog)) return null;
        string[] lines;
        try
        {
            // The running client keeps its log open for writing.
            using var log = new StreamReader(new FileStream(clientLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            lines = log.ReadToEnd().Split('\n');
        }
        catch (IOException) { return null; }
        int at = Array.FindLastIndex(lines, l => l.Contains($"area \"{area}\" with seed {seed}"));
        if (at < 0) return null;
        for (int i = at + 1; i < lines.Length && !lines[i].Contains("Generating level "); i++)
            if (lines[i].Contains("generation failed", StringComparison.OrdinalIgnoreCase)
                || lines[i].Contains("Generation Failure", StringComparison.OrdinalIgnoreCase))
                return System.Text.RegularExpressions.Regex.Replace(lines[i].Trim(), @"^.*?\] ", "");
        return null;
    }

    public string? ClientLog { get; }
    /// <summary>How long a stop waits for its trace, and how long the stop's files must stay unchanged after it.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(120);
    public TimeSpan Settle { get; init; } = TimeSpan.FromSeconds(4);

    public Stop? Current { get; private set; }
    public int Total { get; private set; }
    public int Captured { get; private set; }
    public int Missed { get; private set; }
    DateTime _stepStarted;
    bool _arrived;

    public Poe2Tour(string listFile, Func<string, ushort?> hashOf, string stateFile = "data/poe2-tour-left.txt",
        string folder = "data/walkability", string recordsFile = "data/walkability/poe2-tour.jsonl", string? clientLog = null)
    {
        (ListFile, _hashOf, StateFile, Folder, RecordsFile, ClientLog) = (listFile, hashOf, stateFile, folder, recordsFile, clientLog);
    }

    /// <summary>The stops of a list's lines, and the lines it cannot use (no seed, or an area without a hash).</summary>
    public static (List<Stop> Stops, List<string> Unknown) Read(IEnumerable<string> lines, Func<string, ushort?> hashOf)
    {
        var stops = new List<Stop>();
        var unknown = new List<string>();
        foreach (var raw in lines)
        {
            var line = Regex.Replace(raw, @"(^|\s)#.*$", "").Trim();
            if (line.Length == 0) continue;
            var f = line.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 2 || !uint.TryParse(f[1], out uint seed) || seed == 0) { unknown.Add(line); continue; }
            ushort? hash = f.Length > 2 && ushort.TryParse(f[2].StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? f[2][2..] : f[2],
                System.Globalization.NumberStyles.HexNumber, null, out ushort given) ? given : hashOf(f[0]);
            if (hash is not { } h) { unknown.Add(f[0]); continue; }
            stops.Add(new(f[0], h, seed));
        }
        return (stops, unknown);
    }

    /// <summary>Reads the saved tour (<see cref="StateFile"/>) when there is one, else the list; what to log.</summary>
    public string Load()
    {
        lock (_lock)
        {
            _left.Clear();
            if (File.Exists(StateFile))
            {
                var lines = File.ReadAllLines(StateFile);
                int Count(string key) => lines.Select(l => Regex.Match(l, $@"^# {key}: (\d+)$")).Where(m => m.Success)
                    .Select(m => int.Parse(m.Groups[1].Value)).FirstOrDefault();
                (Total, Captured, Missed) = (Count("total"), Count("captured"), Count("missed"));
                foreach (var s in Read(lines, _hashOf).Stops) _left.Enqueue(s);
                // A stop under way when the Gateway stopped is tried again (it is still the first line).
                return _left.Count == 0 ? $"PoE2 tour already finished ({Captured} captured, {Missed} missed; delete {StateFile} to run {ListFile} again)"
                    : $"PoE2 tour resumed from {StateFile}: {Captured} captured, {Missed} missed, {_left.Count} left";
            }
            var (stops, unknown) = Read(File.ReadLines(ListFile), _hashOf);
            foreach (var s in stops) _left.Enqueue(s);
            (Total, Captured, Missed) = (stops.Count, 0, 0);
            Save();
            return $"PoE2 tour of {stops.Count} (area, seed) pairs from {ListFile}" +
                (unknown.Count > 0 ? $"; skipped {unknown.Count} unknown: {string.Join(", ", unknown.Take(5))}" : "");
        }
    }

    public int Left { get { lock (_lock) return _left.Count; } }

    /// <summary>No stop under way (just started, or the last one ended): the next arrival anywhere goes on.</summary>
    public bool Waiting { get { lock (_lock) return Current is null; } }

    /// <summary>Whether this load (the area's HASH16 and seed) is the stop under way.</summary>
    public bool IsCurrent(ushort hash, uint seed) { lock (_lock) return Current is { } c && c.Hash == hash && c.Seed == seed; }

    /// <summary>The client is in the stop's area (its 0x9a).</summary>
    public void MarkArrived() { lock (_lock) _arrived = true; }

    /// <summary>The next stop, now under way, or null when the tour is over.</summary>
    public Stop? Next(DateTime? now = null)
    {
        lock (_lock)
        {
            if (!_left.TryPeek(out var next)) { Current = null; Save(); return null; }
            Current = next;
            // Saved with the stop still listed: a restart before it resolves tries it again.
            Save();
            _left.Dequeue();
            _stepStarted = now ?? DateTime.UtcNow;
            _arrived = false;
            return next;
        }
    }

    string Stem(string area, uint seed) => Path.Combine(Folder, $"{area}_seed{seed}");

    /// <summary>Waits until the stop's generation trace was written after the stop started and the stop's files have not
    /// changed for <see cref="Settle"/> (the walk map and objects come a few seconds after the trace). False after
    /// <see cref="Timeout"/>; the stop is over either way.</summary>
    public async Task<bool> WaitForCapture(Stop stop, CancellationToken cancel = default)
    {
        string stem = Stem(stop.Area, stop.Seed);
        DateTime started;
        lock (_lock) started = _stepStarted;
        DateTime Latest() => new[] { ".gen.json", ".doodads.json", ".bin", ".objects.json" }.Select(s => stem + s)
            .Where(File.Exists).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
        bool ok = false;
        DateTime last = DateTime.MinValue, lastChange = DateTime.UtcNow;
        for (var until = DateTime.UtcNow + Timeout; DateTime.UtcNow < until && !ok; await Task.Delay(250, cancel))
        {
            var latest = Latest();
            if (latest != last) { last = latest; lastChange = DateTime.UtcNow; }
            ok = File.Exists(stem + ".gen.json") && File.GetLastWriteTimeUtc(stem + ".gen.json") >= started.AddSeconds(-1)
                && DateTime.UtcNow - lastChange >= Settle;
        }
        lock (_lock)
        {
            if (ok) Captured++;
            else Missed++;
            if (Current == stop) Current = null;
            Save();
        }
        return ok;
    }

    /// <summary>While the client has not arrived: its log's failure for the stop under way (Game_POE2_CLIENT_LOG), which
    /// ends the stop as failed; null otherwise.</summary>
    public string? Failed(Stop stop)
    {
        if (ClientLog is null) return null;
        lock (_lock)
        {
            if (_arrived || Current != stop) return null;
        }
        if (ClientFailure(stop.Area, stop.Seed, ClientLog) is not { } failure) return null;
        lock (_lock)
        {
            if (_arrived || Current != stop) return null;
            Missed++;
            Current = null;
            Save();
        }
        Record(stop, "client failed", null, failure);
        return failure;
    }

    /// <summary>One JSON line per stop: the outcome, the client's tile and doodad hashes (0x9a), and what the trace says
    /// (its tile hash, the seed the client used, its draw and tile counts).</summary>
    public void Record(Stop stop, string outcome, (uint Tile, uint Doodad)? client, string? failure = null)
    {
        string stem = Stem(stop.Area, stop.Seed);
        uint? traceHash = null, usedSeed = null;
        int? draws = null, tiles = null;
        try
        {
            if (File.Exists(stem + ".gen.json"))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(stem + ".gen.json"));
                var root = doc.RootElement;
                if (root.TryGetProperty("tileHash", out var t) && t.TryGetUInt32(out uint th)) traceHash = th;
                if (root.TryGetProperty("finalSeed", out var s) && s.TryGetUInt32(out uint fs)) usedSeed = fs;
                if (root.TryGetProperty("draws", out var d) && d.ValueKind == JsonValueKind.Array) draws = d.GetArrayLength();
                if (root.TryGetProperty("tiles", out var g) && g.ValueKind == JsonValueKind.Array) tiles = g.GetArrayLength();
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        var line = JsonSerializer.Serialize(new
        {
            time = DateTimeOffset.UtcNow.ToString("o"), area = stop.Area, hash = stop.Hash, seed = stop.Seed, outcome, failure,
            clientTileHash = client?.Tile, clientDoodadHash = client?.Doodad, traceTileHash = traceHash,
            tileHashMatches = client is { } c && traceHash is { } h ? c.Tile == h : (bool?)null, traceSeedUsed = usedSeed,
            draws, tiles,
            files = new[] { ".gen.json", ".doodads.json", ".bin", ".objects.json", ".failtrace.json" }.Where(x => File.Exists(stem + x)).ToArray(),
        });
        try
        {
            if (Path.GetDirectoryName(RecordsFile) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
            File.AppendAllText(RecordsFile, line + "\n");
        }
        catch (IOException) { }
    }

    public string Summary() { lock (_lock) return $"{Captured} of {Total} captured, {Missed} missed, {_left.Count} left"; }

    void Save()
    {
        var lines = new List<string> { "# poe2 tour", $"# list: {ListFile}", $"# total: {Total}", $"# captured: {Captured}", $"# missed: {Missed}" };
        if (Current is { } c && !_left.Contains(c)) lines.Add($"# current: {c.Area} {c.Seed}");
        lines.AddRange(_left.Select(s => $"{s.Area} {s.Seed} {s.Hash:x4}"));
        try
        {
            if (Path.GetDirectoryName(StateFile) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
            File.WriteAllLines(StateFile, lines);
        }
        catch (IOException) { }
    }
}
