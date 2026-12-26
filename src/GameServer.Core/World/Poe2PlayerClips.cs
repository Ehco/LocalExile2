using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// The player's animation clips (data/poe2/player-clips.json, scripts/re/poe2/player_clips.py) and when the client's
/// animation of a player action reaches its contact (PORTING-POE2.md, "Hit timing from animation data", "The player").
/// A skill the data cannot time is a gap: <see cref="Contact"/> says why, and the session logs it once
/// (<see cref="Poe2AnimationClips.NoteGap"/>) and keeps its earlier rule.
/// </summary>
public sealed class Poe2PlayerClips
{
    public const string DefaultPath = "data/poe2/player-clips.json";

    /// <summary>A pool entry: the clip ("timeline|clip") and its ACT modifiers (the parser 0x142934d90); Hand the hand its
    /// chain part names (<see cref="Poe2AttackTime.HandTag"/>: with_main_hand 1, with_off_hand 2, with_both_hands 3; 0
    /// none or a file written before the tags).</summary>
    public sealed record Entry(string Clip, double? Weight, double? MinDuration, double? MaxDuration, double? MinSpeed,
        double? MaxSpeed, bool Other, int Hand = 0);

    /// <summary>A clip: its length, its contact events and its lock_cancelling windows (ms from its start; null when the
    /// file predates them), and where its first contact is (the event's model-space "position", world units; null when
    /// the event has none or the file predates it).</summary>
    public sealed record Clip(int Length, int[] Contacts, (int From, int To)[]? Locks = null, (float X, float Y, float Z)? ContactAt = null,
        Travel? Travel = null);

    /// <summary>How far a clip carries the player (its rig's root motion, world units, evenly spaced from its start to its
    /// end), and its "_step" and "_moving" variants. Measured live on 1.0.1 (2026-12-24) for Rolling Slam: 33.1 cells
    /// after 1.33 s of 1.83 s and 25.8 after 1.30 s of 1.69 s, against 32.6 and 27.2 for "_step".</summary>
    public sealed record Travel(double[] Still, double[]? Step = null, double[]? Moving = null)
    {
        /// <summary>The distance at a share (0..1) of the clip. Which variant plays is not decoded: here "_moving" while the
        /// player walks, "_step" for an aim out of the weapon's reach.</summary>
        public double At(double share, bool moving, bool step)
        {
            var frames = (moving ? Moving : step ? Step : null) ?? Still;
            double x = Math.Clamp(share, 0, 1) * (frames.Length - 1);
            int i = Math.Min((int)x, frames.Length - 2);
            return frames[i] + (frames[i + 1] - frames[i]) * (x - i);
        }
    }

    readonly Dictionary<string, (int Row, bool Additive)> _animations;
    readonly Dictionary<string, string> _effects, _classes;
    readonly List<(string Id, bool OffHand, int? Alternative)> _stances;
    readonly Dictionary<string, Dictionary<string, Dictionary<string, int>>> _characters;
    readonly List<Entry[][]> _chains;
    readonly Dictionary<string, Clip> _clips;

    Poe2PlayerClips(Dictionary<string, (int, bool)> animations, Dictionary<string, string> effects, Dictionary<string, string> classes,
        List<(string, bool, int?)> stances, Dictionary<string, Dictionary<string, Dictionary<string, int>>> characters,
        List<Entry[][]> chains, Dictionary<string, Clip> clips)
    {
        (_animations, _effects, _classes, _stances, _characters, _chains, _clips) =
            (animations, effects, classes, stances, characters, chains, clips);
    }

    public static readonly Poe2PlayerClips Empty = new([], [], [], [], [], [], []);

    public int ClassCount => _classes.Count;

    static Poe2PlayerClips? _shared;

    /// <summary>The file at <see cref="DefaultPath"/>, loaded once (empty without it); its coverage goes to
    /// <see cref="Poe2AnimationClips.Log"/>.</summary>
    public static Poe2PlayerClips Shared => _shared ??= LoadAndReport();

    static Poe2PlayerClips LoadAndReport()
    {
        var clips = Load();
        var (chains, timed) = clips.Coverage();
        Poe2AnimationClips.Log?.Invoke(clips.ClassCount == 0
            ? $"[poe2] player clips: no {DefaultPath} (scripts/re/poe2/player_clips.py): the player's hits keep the earlier timing (a gap)"
            : $"[poe2] player clips: {clips.ClassCount} classes, {chains} key chains, {timed} with every clip's contact known");
        return clips;
    }

    public static Poe2PlayerClips Load(string path = DefaultPath) => File.Exists(path) ? Parse(File.ReadAllText(path)) : Empty;

    public static Poe2PlayerClips Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var animations = new Dictionary<string, (int, bool)>(StringComparer.Ordinal);
        foreach (var a in Children(root, "animations"))
            animations[a.Name] = (a.Value[0].GetInt32(), a.Value[1].GetBoolean());
        var effects = Children(root, "effects").ToDictionary(e => e.Name, e => e.Value.GetString()!, StringComparer.Ordinal);
        var classes = Children(root, "classes").ToDictionary(e => e.Name, e => e.Value.GetString()!, StringComparer.OrdinalIgnoreCase);
        var stances = new List<(string, bool, int?)>();
        if (root.TryGetProperty("stances", out var st))
            foreach (var s in st.EnumerateArray())
                stances.Add((s[0].GetString()!, s[1].GetBoolean(), s[2].ValueKind == JsonValueKind.Number ? s[2].GetInt32() : null));
        var characters = new Dictionary<string, Dictionary<string, Dictionary<string, int>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var act in Children(root, "characters"))
            characters[act.Name] = act.Value.EnumerateObject().ToDictionary(s => s.Name,
                s => s.Value.EnumerateObject().ToDictionary(k => k.Name, k => k.Value.GetInt32(), StringComparer.Ordinal), StringComparer.Ordinal);
        var chains = new List<Entry[][]>();
        if (root.TryGetProperty("chains", out var ch))
            foreach (var chain in ch.EnumerateArray())
                chains.Add([.. chain.EnumerateArray().Select(part => part.EnumerateArray().Select(EntryOf).ToArray())]);
        var clips = new Dictionary<string, Clip>(StringComparer.Ordinal);
        bool hasLocks = HasLocks(root);
        foreach (var c in Children(root, "clips"))
            clips[c.Name] = new(c.Value.GetProperty("length").GetInt32(),
                c.Value.TryGetProperty("contact", out var k) ? [.. k.EnumerateArray().Select(x => x.GetInt32())] : [],
                // A file written before the lock windows has none anywhere: unknown, not "none".
                c.Value.TryGetProperty("lock", out var l) ? [.. l.EnumerateArray().Select(w => (w[0].GetInt32(), w[1].GetInt32()))]
                : hasLocks ? [] : null,
                c.Value.TryGetProperty("contactAt", out var p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 3
                    ? (p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()) : null,
                c.Value.TryGetProperty("travel", out var way) && Frames(way, "still") is { } still
                    ? new(still, Frames(way, "step"), Frames(way, "moving")) : null);
        return new(animations, effects, classes, stances, characters, chains, clips);
    }

    static double[]? Frames(JsonElement travel, string variant) =>
        travel.TryGetProperty(variant, out var f) && f.GetArrayLength() > 1 ? [.. f.EnumerateArray().Select(x => x.GetDouble())] : null;

    // Whether the file was written with the lock windows (player_clips.py since 2026-12-01): any clip has one.
    static bool HasLocks(JsonElement root) =>
        root.TryGetProperty("clips", out var clips) && clips.ValueKind == JsonValueKind.Object
        && clips.EnumerateObject().Any(c => c.Value.ValueKind == JsonValueKind.Object && c.Value.TryGetProperty("lock", out _));

    static IEnumerable<JsonProperty> Children(JsonElement root, string name) =>
        root.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Object ? e.EnumerateObject() : [];

    static Entry EntryOf(JsonElement e)
    {
        double? N(string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
        return new(e.GetProperty("clip").GetString()!, N("weight"), N("min_duration"), N("max_duration"), N("min_speed"), N("max_speed"),
            e.TryGetProperty("other", out _) || N("speed") is not null || N("variation") is not null || N("attack_time") is not null,
            (int)(N("hand") ?? 0));
    }

    /// <summary>Key chains, and those whose every clip has a contact event.</summary>
    public (int Chains, int Timed) Coverage() =>
        (_chains.Count, _chains.Count(c => c.All(part => part.All(e => _clips.GetValueOrDefault(e.Clip)?.Contacts.Length > 0))));

    /// <summary>
    /// The stance the client looks an action's key up in, as 0x141e61800 builds it from the hands' ItemStances rows
    /// (ItemClasses ItemStance): the main hand's Id (its alternative row's, ItemStances +9, when there is an off hand),
    /// else "Unarmed" unless the off hand's row is an off-hand one (+8); then the off hand's Id; "StaffSpiritShield" is
    /// "Staff" and "TalismanSceptre" "Talisman"; the town suffix is not added (no hits there). Null for an unknown row.
    /// </summary>
    public string? Stance(int? mainRow, int? offRow)
    {
        if (mainRow is int m && (m < 0 || m >= _stances.Count) || offRow is int o && (o < 0 || o >= _stances.Count)) return null;
        string name;
        if (mainRow is int main)
        {
            var row = _stances[main];
            name = offRow is not null && row.Alternative is int alt && alt < _stances.Count ? _stances[alt].Id : row.Id;
            if (offRow is int off) name += _stances[off].Id;
        }
        else if (offRow is int off && _stances[off].OffHand) name = _stances[off].Id;
        else name = "Unarmed";
        return name switch { "StaffSpiritShield" => "Staff", "TalismanSceptre" => "Talisman", _ => name };
    }

    /// <summary>The ACT key of a GrantedEffects Id (its Animation row's Id) and whether it plays on the additive layer
    /// (Animation +0x1a: layer 0xa, 0x141a4853d), or null.</summary>
    public (string Key, bool Additive)? KeyOf(string effectId) =>
        _effects.TryGetValue(effectId, out var key) ? (key, _animations.TryGetValue(key, out var a) && a.Additive) : null;

    /// <summary>The player action's timing: the clip played, its length, the contacts (seconds after the action starts)
    /// and the requested duration; and where the first contact is (model space), null when the data has none or the
    /// clips that may play put it in different places.</summary>
    public sealed record ActionTiming(string Clip, int LengthMs, double[] Contacts, double DurationSeconds,
        (float X, float Y, float Z)? ContactAt = null, Travel? Travel = null);

    internal int ChainLength(string classId, string effectId, int? mainStance, int? offStance) =>
        ChainOf(classId, effectId, mainStance, offStance).Chain?.Length ?? 0;

    /// <summary>
    /// When the client's animation of a player action reaches its contacts. <paramref name="classId"/> is the Characters
    /// Id (its ACT file), <paramref name="effectId"/> the skill's GrantedEffects Id, <paramref name="mainStance"/> /
    /// <paramref name="offStance"/> the hands' ItemStances rows, <paramref name="durationSeconds"/> the action's requested
    /// duration (the action's time, 0x141a48000: (base × speed + added) × action speed). The client's generic action
    /// request (0x141a482a0) passes that duration (+0x4c, present +0x50) and the animation's seed (+8: the action's
    /// sequence + use counter); the chooser 0x141e64d40 picks the pool entry with 0x141e64460 (min/max_duration against
    /// the duration, min/max_speed against length / duration) and plays it at rate length / 1000 / duration
    /// (0x141e64eb9). A `then` chain alternates its parts; their order is not decoded, so a chain whose parts time
    /// differently is a gap; so is a pool where more than one entry passes and they differ (the use counter, action
    /// +0x398, is the client's own and not known here).
    /// </summary>
    /// <param name="durationOfHand">For an attack, the duration the client asks for when the played part names a hand
    /// (<see cref="Poe2AttackTime.UsesMainHand"/>: the dual-wield Melee's a / b swings, with_main_hand then with_off_hand),
    /// by the part's tag; null takes <paramref name="durationSeconds"/> for every part.</param>
    /// <param name="chainPart">Zero-based combo part, or null when the part is unknown.</param>
    /// <param name="scaleSlow">Stretch a short clip to match a slower action duration.</param>
    public (ActionTiming? Timing, string? Gap) Contact(string classId, string effectId, int? mainStance, int? offStance,
        double durationSeconds, Func<Poe2AttackTime.HandTag, double>? durationOfHand = null, int? chainPart = null, bool scaleSlow = false)
    {
        var (chain, where, chainGap) = ChainOf(classId, effectId, mainStance, offStance);
        if (chain is null) return (null, chainGap);
        if (!(durationSeconds > 0) || !double.IsFinite(durationSeconds)) return (null, "no action duration");
        if (chainPart is int index && (uint)index < chain.Length) chain = [chain[index]];
        ActionTiming? first = null;
        foreach (var part in chain)
        {
            double d = part is [{ Hand: > 0 and var hand }, ..] && durationOfHand is not null
                ? durationOfHand((Poe2AttackTime.HandTag)hand) : durationSeconds;
            if (!(d > 0) || !double.IsFinite(d)) return (null, "no action duration");
            var (t, gap) = PartTiming(part, d, scaleSlow);
            if (t is null) return (null, $"{where}: {gap}");
            if (first is null) first = t;
            else if (!first.Contacts.SequenceEqual(t.Contacts, Close))
                return (null, $"{where}: its 'then' parts time differently (their order is not known)");
            else first = Agreed(first, t);
        }
        return (first, null);
    }

    static readonly IEqualityComparer<double> Close = EqualityComparer<double>.Create((a, b) => Math.Abs(a - b) < 1e-6, a => 0);

    // The chain the client plays for an effect in the hands' stance, and where (key and stance) for the gaps.
    (Entry[][]? Chain, string? Where, string? Gap) ChainOf(string classId, string effectId, int? mainStance, int? offStance)
    {
        if (!_classes.TryGetValue(classId, out var act) || !_characters.TryGetValue(act, out var stances))
            return (null, null, $"no ACT for class {classId}");
        if (KeyOf(effectId) is not { } k) return (null, null, $"{effectId} has no Animation key");
        if (Stance(mainStance, offStance) is not { } stance) return (null, null, "unknown ItemStances row");
        if (!stances.TryGetValue(stance, out var keys)) return (null, null, $"stance {stance} not in {act}");
        if (!keys.TryGetValue(k.Key, out int chainIndex)) return (null, null, $"{k.Key} not in stance {stance}");
        return (_chains[chainIndex], $"{k.Key} in {stance}", null);
    }

    /// <summary>
    /// The lock_cancelling windows of a player action (seconds after it starts), from the clip the client plays for it,
    /// scaled as the contacts are (<see cref="Contact"/>; a clip need not have a contact: the dodge roll's has none).
    /// Within a window the client does not let another action cancel this one (the action's vtable +0x290, 0x141986ba0);
    /// past the last window's start it is "past the lock" (+0x2a0, 0x141986e80). Null with a gap when the file predates
    /// the windows, or the pool entries or chain parts that may play lock differently.
    /// </summary>
    public ((double From, double To)[]? Locks, string? Gap) LockWindows(string classId, string effectId, int? mainStance,
        int? offStance, double durationSeconds, int? chainPart = null, bool scaleSlow = false)
    {
        var (chain, where, chainGap) = ChainOf(classId, effectId, mainStance, offStance);
        if (chain is null) return (null, chainGap);
        if (!(durationSeconds > 0) || !double.IsFinite(durationSeconds)) return (null, "no action duration");
        if (chainPart is int index && (uint)index < chain.Length) chain = [chain[index]];
        (double From, double To)[]? first = null;
        foreach (var part in chain)
        {
            var (passing, gap) = Passing(part, durationSeconds, scaleSlow);
            if (passing is null) return (null, $"{where}: {gap}");
            foreach (var (_, clip) in passing)
            {
                if (clip.Locks is not { } windows) return (null, $"{where}: no lock windows (player-clips.json written before them)");
                var timed = windows.Select(w => (From: Poe2AnimationClock.EventSeconds(clip.Length, w.From, durationSeconds, clamped: false),
                    To: Poe2AnimationClock.EventSeconds(clip.Length, w.To, durationSeconds, clamped: false))).ToArray();
                if (timed.Any(w => w.From is null || w.To is null)) return (null, $"{where}: a lock window cannot be timed");
                (double, double)[] locks = [.. timed.Select(w => (w.From!.Value, w.To!.Value))];
                if (first is null) first = locks;
                else if (!SameLocks(first, locks))
                    return (null, $"{where}: the clips that may play lock differently (the choice needs the client's use counter)");
            }
        }
        return (first, null);
    }

    static bool SameLocks((double From, double To)[] a, (double From, double To)[] b) =>
        a.Length == b.Length && a.Zip(b).All(p => Math.Abs(p.First.From - p.Second.From) < 1e-6 && Math.Abs(p.First.To - p.Second.To) < 1e-6);

    // The pool entries that pass the duration (0x141e64460), or a gap.
    (List<(Entry Entry, Clip Clip)>?, string?) Passing(Entry[] pool, double duration, bool scaleSlow)
    {
        var passing = new List<(Entry Entry, Clip Clip)>();
        foreach (var e in pool)
        {
            if (!_clips.TryGetValue(e.Clip, out var clip)) return (null, $"clip {e.Clip} unknown");
            double speed = clip.Length / 1000.0 / duration;
            bool ok = !(e.MinDuration is { } a && a > duration) && !(e.MaxDuration is { } b && duration >= b)
                && !(e.MinSpeed is { } c && c > speed) && !(e.MaxSpeed is { } d && speed >= d) && (e.Weight ?? 1) > 0;
            if (ok) passing.Add((e, clip));
        }
        if (passing.Count == 0) return (null, "no pool entry passes the duration");
        if (passing.Any(p => p.Entry.Other)) return (null, $"ACT modifier not modelled on {passing.First(p => p.Entry.Other).Entry.Clip}");
        // Below natural speed the Actor clamps when its resource's slow_animations_go_to_idle (+0x102) is set
        // (0x141e66400); Character.ot names no value, and the field's default (registration 0x141e4ab50) is not read.
        if (!scaleSlow && passing.Any(p => duration > p.Clip.Length / 1000.0))
            return (null, "the clip would play below natural speed (the character's slow_animations_go_to_idle default is not read)");
        return (passing, null);
    }

    (ActionTiming?, string?) PartTiming(Entry[] pool, double duration, bool scaleSlow)
    {
        var (passing, gap) = Passing(pool, duration, scaleSlow);
        if (passing is null) return (null, gap);
        var timings = passing.Select(p => Timing(p.Entry, p.Clip, duration)).ToList();
        if (timings.Any(t => t is null)) return (null, $"{passing[timings.FindIndex(t => t is null)].Entry.Clip} has no contact event");
        if (timings.Skip(1).Any(t => !t!.Contacts.SequenceEqual(timings[0]!.Contacts, Close)))
            return (null, "several pool entries pass and time differently (the choice needs the client's use counter)");
        // Where the contact is must not depend on the choice either (Spark's four clips all put it at (0, -65, 0)).
        return (timings.Skip(1).Aggregate(timings[0]!, (all, t) => Agreed(all, t!)), null);
    }

    // What two clips that may play both say beyond their contacts' times.
    static ActionTiming Agreed(ActionTiming a, ActionTiming b) =>
        a with { ContactAt = a.ContactAt == b.ContactAt ? a.ContactAt : null, Travel = a.Clip == b.Clip ? a.Travel : null };

    static ActionTiming? Timing(Entry e, Clip clip, double duration)
    {
        if (clip.Contacts.Length == 0) return null;
        var contacts = clip.Contacts.Select(c => Poe2AnimationClock.EventSeconds(clip.Length, c, duration, clamped: false)).ToArray();
        if (contacts.Any(c => c is null)) return null;
        return new(e.Clip, clip.Length, [.. contacts.Select(c => c!.Value)], duration, clip.ContactAt, clip.Travel);
    }
}
