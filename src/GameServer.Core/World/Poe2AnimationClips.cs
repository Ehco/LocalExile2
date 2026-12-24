using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameServer.Core.World;

/// <summary>
/// The monsters' animation clips (data/poe2/animation-clips.json, scripts/re/poe2/animation_clips.py) and the swing timing
/// the client plays from them (<see cref="Swing"/>; PORTING-POE2.md, "Hit timing from animation data"). A swing the data
/// cannot time is a gap: <see cref="Swing"/> says why, and <see cref="NoteGap"/> logs it once per variety and key and
/// counts it.
/// </summary>
public sealed class Poe2AnimationClips
{
    public const string DefaultPath = "data/poe2/animation-clips.json";

    /// <summary>Whether hits follow the animation clock (env <c>Game_POE2_ANIMATION_CLOCK=0</c> turns it off: the
    /// averaged contactMs and the half-way contact of before).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_ANIMATION_CLOCK") != "0";

    public sealed record Pattern(string? Shape, string? Direction, double Rotation, double Angle, double Length, double Width,
        double XScale, double[] Offset, double[] LocalOffset, double[][] Keys, bool Stage = false);

    public sealed record Clip(int Length, Dictionary<string, int[]>? Events = null, int[]? Trail = null, int[]? Slow = null,
        Pattern[]? Patterns = null);

    public sealed record Rig(string? Amd, Dictionary<string, Clip> Clips);

    public sealed record Entry(string Clip, double? Weight = null, double? Speed = null,
        [property: JsonPropertyName("attack_time")] double? AttackTime = null,
        [property: JsonPropertyName("min_speed")] double? MinSpeed = null,
        [property: JsonPropertyName("max_speed")] double? MaxSpeed = null,
        [property: JsonPropertyName("min_duration")] double? MinDuration = null,
        [property: JsonPropertyName("max_duration")] double? MaxDuration = null,
        [property: JsonPropertyName("max_slow_time")] double? MaxSlowTime = null,
        double? Variation = null, string[]? Other = null);

    public sealed record Key(Entry[]? Pool = null, Entry[][]? Then = null, string? Ref = null);

    /// <summary>A variety's clips. <paramref name="Stance"/> is its MonsterVarieties Stance (the ACT stance the client
    /// creates it in, e.g. Beira's "stance2", whose only key is her pre-emerge Idle); null: the ACT's top level.</summary>
    public sealed record Variety(string[] Aos, bool? SlowToIdle, bool UsesAnimationLength, Dictionary<string, Key> Acts,
        Dictionary<string, string>? Skills = null, string? Stance = null);

    /// <summary>
    /// Whether an ACT key the variety's ACT lacks is played as its Animation.dat fallback (env
    /// <c>Game_POE2_ANIMATION_FALLBACK=0</c> turns it off: such a key is a gap, as before). The client's ACT lookup
    /// 0x141e63680 binary-searches the actor's stance entries for the asked row and, when the ACT lacks it, reads the
    /// row's +0xa (0x141e63905: the shared schema's "Mainhand_AnimationKey"), turns it into a row index (0x14261af40) and
    /// looks that up instead, recursively; with no fallback nothing plays (PlayAnimation 0x141e66040 leaves at
    /// 0x141e66237). Live (poe2-hit-timing.js on PlayAnimation, logs of 2026-11-30 and 2026-12-01): every MeleeCombo
    /// asked by MeleeUrchin1 and SlingUrchin1 played row 1 Melee, every DeathWhileMoving of the Fungus zombies Death.
    /// </summary>
    public static bool FallbacksEnabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_ANIMATION_FALLBACK") != "0";

    /// <summary>
    /// Whether a key with a `then` chain is timed only when all its parts time it alike (env
    /// <c>Game_POE2_ACT_THEN_PARTS=0</c>: by its first part, which is how the statement form was timed before the
    /// generator read it). An ACT writes the chain inline (`Melee = "a" then "b";`) or as statements (`Melee =
    /// "attack_02"; then "attack_01";`: the statement parser 0x142937c90 reads `then` at 0x14293864f, calls the key
    /// builder's vtable +0x20 and parses the next part with 0x1429376c0); 91 moves of the Act 1-3 packs' monsters play
    /// one whose parts time differently (monster_hit_timing_audit.py). Which part a swing plays was not found
    /// (the ACT entry's +0x21c redirect in the lookup 0x141e63680 is the moving-animation row, taken while the actor
    /// moves during its action, 0x14197b890 → 0x141e50a00, not a `then` part), so a chain whose parts differ is a gap.
    /// </summary>
    public static bool ThenPartsMustAgree { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_ACT_THEN_PARTS") != "0";

    /// <summary>Whether the clips file has the variety.</summary>
    public bool HasVariety(string varietyId) => _varieties.ContainsKey(varietyId);

    /// <summary>The ACT key the client plays when an action asks a variety for <paramref name="key"/>: the key itself when
    /// the variety's ACT has it, else its Animation.dat fallback chain's first key the ACT has (MeleeCombo → Melee,
    /// OffFrenzy → Frenzy, SpellAreaOfEffectFire → SpellProjectileFire → SpellProjectile → SpellAreaOfEffect); null when
    /// none is there (the client plays nothing) or the variety is unknown.</summary>
    public string? PlayedKey(string varietyId, string key) =>
        _varieties.TryGetValue(varietyId, out var v) ? PlayedKey(v, key) : null;

    string? PlayedKey(Variety v, string key)
    {
        string? k = key;
        for (int hop = 0; hop < 32 && k is not null; hop++)
        {
            if (v.Acts.ContainsKey(k)) return k;
            if (!FallbacksEnabled) return null;
            k = _fallbacks.GetValueOrDefault(k);
        }
        return null;
    }

    /// <summary>The ACT key a variety's GrantedEffects row plays (its Animation row's Id), or null (no row, or a row
    /// without an Animation: InstanceSessionPoe2.DefaultMeleeKey covers the plain melee).</summary>
    public string? KeyOf(string varietyId, int effect) =>
        _varieties.TryGetValue(varietyId, out var v) && v.Skills?.GetValueOrDefault(effect.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } k ? k : null;

    sealed record FileData(string? Build, Dictionary<string, JsonElement>? Animations, Dictionary<string, Rig>? Rigs,
        Dictionary<string, Variety>? Varieties, Dictionary<string, string>? Fallbacks);

    readonly Dictionary<string, Variety> _varieties;
    readonly Dictionary<string, Rig> _rigs;
    readonly Dictionary<string, (int Row, bool Second)> _animations;
    readonly Dictionary<string, string> _fallbacks;

    /// <param name="fallbacks">Animation.dat Id → its fallback's Id (animation-clips.json "fallbacks"; an older file has
    /// none, and every key the ACT lacks is then a gap).</param>
    public Poe2AnimationClips(Dictionary<string, Variety> varieties, Dictionary<string, Rig> rigs,
        Dictionary<string, (int Row, bool Second)> animations, Dictionary<string, string>? fallbacks = null)
    {
        _varieties = new(varieties, StringComparer.OrdinalIgnoreCase);
        _rigs = new(rigs, StringComparer.OrdinalIgnoreCase);
        _animations = new(animations, StringComparer.Ordinal);
        _fallbacks = new(fallbacks ?? [], StringComparer.Ordinal);
    }

    public static readonly Poe2AnimationClips Empty = new([], [], []);

    // Identifies the animation data only. A standalone export can predate the installed client.
    public string? SourceBuild { get; private init; }

    public int VarietyCount => _varieties.Count;

    /// <summary>How many Animation.dat fallbacks the file carries (0 for a file written before they were).</summary>
    public int FallbackCount => _fallbacks.Count;

    static Poe2AnimationClips? _shared;

    /// <summary>The file at <see cref="DefaultPath"/>, loaded once (empty without it).</summary>
    public static Poe2AnimationClips Shared => _shared ??= Load();

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static Poe2AnimationClips Load(string path = DefaultPath) => File.Exists(path) ? Parse(File.ReadAllText(path)) : Empty;

    public static Poe2AnimationClips Parse(string json)
    {
        var f = JsonSerializer.Deserialize<FileData>(json, JsonOptions);
        var animations = new Dictionary<string, (int, bool)>();
        foreach (var (id, v) in f?.Animations ?? [])
            if (v.ValueKind == JsonValueKind.Array && v.GetArrayLength() == 2)
                animations[id] = (v[0].GetInt32(), v[1].GetBoolean());
        return new(f?.Varieties ?? [], f?.Rigs ?? [], animations, f?.Fallbacks) { SourceBuild = f?.Build };
    }

    public Variety? VarietyOf(string id) => _varieties.GetValueOrDefault(id);

    public Clip? ClipOf(string ao, string clip) => _rigs.TryGetValue(ao, out var r) ? r.Clips.GetValueOrDefault(clip) : null;

    /// <summary>The length (ms) of the clip a variety plays for an ACT key (its pool's entries must agree on every
    /// AOFile), or null when the data does not say (a stance change's emerge: Draven's ChangeToStance1 = emerge_01).</summary>
    public int? KeyLengthMs(string varietyId, string key)
    {
        if (!_varieties.TryGetValue(varietyId, out var v) || !v.Acts.TryGetValue(PlayedKey(v, key) ?? key, out var k)
            || k.Pool is not { Length: > 0 } pool) return null;
        int? length = null;
        foreach (var ao in v.Aos)
            foreach (var e in pool)
            {
                if (ClipOf(ao, e.Clip) is not { } c) return null;
                if (length is int l && l != c.Length) return null;
                length = c.Length;
            }
        return length;
    }

    /// <summary>The times (ms) of a named event (StandardEventType: Beira's raise_freeze_01 has <c>stop_beams</c> 2424 and
    /// <c>revive_wave</c> 3634) in the clip a variety plays for an ACT key, when every pool entry on every AOFile gives the
    /// same ones; null otherwise or without the event.</summary>
    public int[]? KeyEventMs(string varietyId, string key, string eventName)
    {
        if (!_varieties.TryGetValue(varietyId, out var v) || !v.Acts.TryGetValue(PlayedKey(v, key) ?? key, out var k)
            || k.Pool is not { Length: > 0 } pool) return null;
        int[]? times = null;
        foreach (var ao in v.Aos)
            foreach (var e in pool)
            {
                if (ClipOf(ao, e.Clip)?.Events?.GetValueOrDefault(eventName) is not { Length: > 0 } t) return null;
                if (times is not null && !times.SequenceEqual(t)) return null;
                times = t;
            }
        return times;
    }

    /// <summary>The length (ms) of a named clip of a variety (one its ACT names outside the creation stance's keys:
    /// a stance block's ChangeToStance clip), when every AOFile has it with the same length; else null.</summary>
    public int? ClipLengthMs(string varietyId, string clip)
    {
        if (!_varieties.TryGetValue(varietyId, out var v) || v.Aos.Length == 0) return null;
        int? length = null;
        foreach (var ao in v.Aos)
        {
            if (ClipOf(ao, clip) is not { } c || length is int l && l != c.Length) return null;
            length = c.Length;
        }
        return length;
    }

    /// <summary>A swing as the client plays it: the clip, its length, when its hit lands and how long it lasts (seconds
    /// after the action starts, before the action-speed factor, which <see cref="ActionClock"/> applies), and the event
    /// that gave the hit ("sweep" for a damage pattern, else the event's name).</summary>
    public sealed record SwingTiming(string Ao, string Clip, int LengthMs, double ContactSeconds, double DurationSeconds, string Source)
    {
        /// <summary>Every "contact" event of the clip in order (seconds, as <see cref="ContactSeconds"/>): a clip that
        /// releases several times (Beira's ice_spear_combo_01: five spears at 502, 950, 1400, 1704, 2171 ms) has one per
        /// release; a sweep-timed swing has its contact only.</summary>
        public IReadOnlyList<double> ContactsSeconds { get; init; } = [ContactSeconds];
    }

    /// <summary>
    /// The timing of a monster's action <paramref name="key"/> (an ACT key: Melee, Snipe, a skill's Animation), or the
    /// gap that stops it. <paramref name="sequence"/> is the action sequence its 0x1c8 carries (the selector's seed).
    /// <paramref name="model"/> the .ao the monster object names (Animated), when the server set one; without it every
    /// AOFile of the variety must agree. <paramref name="facing"/> and <paramref name="target"/> (cells, from the
    /// monster) place a damage pattern's sweep. <paramref name="attackSeconds"/> is the requested duration for a variety
    /// that does not time its actions by the clip (action_attack_or_cast_time_uses_animation_length unset).
    /// </summary>
    public (SwingTiming? Timing, string? Gap) Swing(string varietyId, string key, ushort sequence, string? model,
        (double X, double Y) facing, (double X, double Y) target, double attackSeconds, bool melee,
        Poe2AnimationClock.Reach? reach = null) =>
        Swing(varietyId, key, sequence, null, model, facing, target, attackSeconds, melee, reach);

    // The same with the pool entry chosen by the caller (entry), instead of by the selector (the coverage report).
    (SwingTiming? Timing, string? Gap) Swing(string varietyId, string key, ushort sequence, int? entry, string? model,
        (double X, double Y) facing, (double X, double Y) target, double attackSeconds, bool melee,
        Poe2AnimationClock.Reach? reach = null)
    {
        if (!_varieties.TryGetValue(varietyId, out var v)) return (null, "no clips for the variety");
        string asked = key;
        key = PlayedKey(v, key) ?? key;
        if (!v.Acts.TryGetValue(key, out var k) || k.Pool is not { Length: > 0 } pool)
            return (null, !FallbacksEnabled || !_fallbacks.ContainsKey(asked)
                ? $"no ACT key {asked}" : $"no ACT key {asked} nor its Animation.dat fallbacks (the client plays nothing)");
        // A `then` chain's parts (`Melee = "attack_02"; then "attack_01";`) are played in an order the client's code was
        // not followed for: the swing is timed only when every part times it alike (ThenPartsMustAgree).
        Entry[][] parts = ThenPartsMustAgree ? [pool, .. k.Then ?? []] : [pool];
        if (parts.SelectMany(p => p).FirstOrDefault(e => e.Other is { Length: > 0 } || e.Speed is not null || e.Variation is not null) is { } odd)
            return (null, $"{key}: ACT modifier not modelled on {odd.Clip}");
        var aos = model is not null && v.Aos.Contains(model, StringComparer.OrdinalIgnoreCase) ? [model] : v.Aos;
        if (aos.Length == 0) return (null, "no AOFiles");
        SwingTiming? first = null;
        foreach (var part in parts)
            foreach (var ao in aos)
            {
                var (t, gap) = SwingOn(v, ao, key, part, sequence, part == pool ? entry : null, facing, target, attackSeconds, melee,
                    reach ?? Poe2AnimationClock.Reach.Default);
                if (t is null) return (null, gap);
                if (first is null) first = t;
                else if (Math.Abs(first.ContactSeconds - t.ContactSeconds) > 1e-6 || Math.Abs(first.DurationSeconds - t.DurationSeconds) > 1e-6)
                    return (null, part == pool
                        ? $"{key}: its AOFiles time it differently and the object names none"
                        : $"{key} is a 'then' chain whose parts time it differently (their order of play is not known)");
            }
        return (first, null);
    }

    // The pool entry the client plays: the requested duration is the clip's own length when the actor times its actions
    // by the animation (Monster.ot's action_attack_or_cast_time_uses_animation_length), else the attack time; the entries
    // whose duration and speed limits pass are drawn with the action's sequence. -1 when none passes.
    static int PickEntry(Variety v, Entry[] pool, Clip?[] clips, ushort sequence, double attackSeconds)
    {
        var allowed = new (uint, bool)[pool.Length];
        for (int n = 0; n < pool.Length; n++)
        {
            var e = pool[n];
            double length = clips[n]!.Length / 1000.0, duration = v.UsesAnimationLength ? length : attackSeconds;
            double speed = duration > 0 ? length / duration : 1;
            bool ok = !(e.MinDuration is { } a && a > duration) && !(e.MaxDuration is { } b && duration >= b)
                && !(e.MinSpeed is { } c && c > speed) && !(e.MaxSpeed is { } d && speed >= d);
            allowed[n] = ((uint)Math.Max(0, Math.Round(e.Weight ?? 1)), ok);
        }
        return Poe2AnimationClock.Select(sequence, allowed);
    }

    /// <summary>
    /// How long the action that plays ACT key <paramref name="key"/> lasts on the client (seconds at action speed 1),
    /// whether or not its clip can time a hit: the picked clip's length when the variety times its actions by the
    /// animation, else <paramref name="attackSeconds"/>. Null when the variety, the key or a clip is unknown, or when the
    /// AOFiles disagree and <paramref name="model"/> names none.
    /// </summary>
    public double? ActionSeconds(string varietyId, string key, ushort sequence, string? model, double attackSeconds)
    {
        if (!_varieties.TryGetValue(varietyId, out var v) || !v.Acts.TryGetValue(PlayedKey(v, key) ?? key, out var k)
            || k.Pool is not { Length: > 0 } pool) return null;
        var aos = model is not null && v.Aos.Contains(model, StringComparer.OrdinalIgnoreCase) ? [model] : v.Aos;
        double? seconds = null;
        // A `then` chain's parts must agree (their order of play is not known), as in Swing.
        foreach (var part in ThenPartsMustAgree ? (Entry[][])[pool, .. k.Then ?? []] : [pool])
            foreach (var ao in aos)
            {
                var clips = part.Select(e => ClipOf(ao, e.Clip)).ToArray();
                if (clips.Any(c => c is null)) return null;
                int pick = PickEntry(v, part, clips, sequence, attackSeconds);
                if (pick < 0) return null;
                double s = v.UsesAnimationLength ? clips[pick]!.Length / 1000.0 : attackSeconds;
                if (seconds is double first && Math.Abs(first - s) > 1e-6) return null;
                seconds = s;
            }
        return seconds;
    }

    (SwingTiming?, string?) SwingOn(Variety v, string ao, string key, Entry[] pool, ushort sequence, int? entryIndex, (double X, double Y) facing,
        (double X, double Y) target, double attackSeconds, bool melee, Poe2AnimationClock.Reach reach)
    {
        var clips = pool.Select(e => ClipOf(ao, e.Clip)).ToArray();
        if (clips.Any(c => c is null)) return (null, $"{key}: clip missing in {ao}");
        int pick = entryIndex ?? PickEntry(v, pool, clips, sequence, attackSeconds);
        if (pick < 0) return (null, $"{key}: no pool entry passes");
        var entry = pool[pick];
        var clip = clips[pick]!;
        double period = v.UsesAnimationLength ? clip.Length / 1000.0 : attackSeconds;
        int? contactMs = null;
        int[] allContacts = [];
        string source;
        // The clip's "contact" event first: the strike frame the animator set, which the client fires as the swing's
        // gameplay event (live 2026-11-30, scripts/re/frida/poe2-hit-timing.js: UrchinHag1's attack_01 contact at 697 ms,
        // fired 697-698 ms into the action). Without one, a melee clip's sweep reaching the target. The offsets scale by
        // the action's +0x588 (0x141a18e21: the Melee component data's own scale when its .ot sets one, else the actor's
        // scale), taken as the actor's.
        if (clip.Events?.GetValueOrDefault("contact") is { Length: > 0 } contacts)
        {
            contactMs = contacts[0];
            allContacts = contacts;
            source = "contact";
        }
        else if (melee && clip.Patterns is { Length: > 0 } patterns)
        {
            // The first hit is the earliest of the clip's patterns, so every pattern must be timed: one the server cannot
            // time could hit first.
            if (patterns.Select(Poe2AnimationClock.Unported).FirstOrDefault(r => r is not null) is { } unported)
                return (null, $"{key}: {entry.Clip}'s damage pattern {unported}");
            double? best = null;
            foreach (var p in patterns)
                if (Poe2AnimationClock.SweepProgress(p, facing, target, reach.ActorScale, reach) is { } progress
                    && Poe2AnimationClock.FractionAt(p.Keys, progress) is { } fraction)
                    best = Math.Min(best ?? double.MaxValue, fraction);
            if (best is null) return (null, $"{key}: {entry.Clip}'s sweep does not cover the target's bearing");
            contactMs = (int)Math.Round(best.Value * clip.Length);
            source = "sweep";
        }
        else return (null, $"{key}: {entry.Clip} has no contact event{(melee ? " and no damage pattern" : "")}");
        bool clamped = _animations.TryGetValue(key, out var row)
            ? v.SlowToIdle == true && !row.Second || Poe2AnimationClock.AlwaysClamped(row.Row)
            : v.SlowToIdle == true;
        int? slowBegin = clip.Slow is { Length: 2 } s ? s[0] : null, slowEnd = clip.Slow is { Length: 2 } s2 ? s2[1] : null;
        if (Poe2AnimationClock.EventSeconds(clip.Length, contactMs.Value, period, clamped, slowBegin, slowEnd, entry.AttackTime,
                entry.MaxSlowTime) is not { } contact)
            return (null, $"{key}: {entry.Clip} cannot be timed");
        double busy = clamped && period < clip.Length / 1000.0 ? clip.Length / 1000.0 : period;
        var each = new List<double> { contact };
        foreach (int ms in allContacts.Skip(1))
            if (Poe2AnimationClock.EventSeconds(clip.Length, ms, period, clamped, slowBegin, slowEnd, entry.AttackTime, entry.MaxSlowTime) is { } t)
                each.Add(t);
        return (new SwingTiming(ao, entry.Clip, clip.Length, contact, Math.Max(busy, period), source) { ContactsSeconds = each }, null);
    }

    /// <summary>
    /// The startup report: for every variety with a Melee key, whether every entry of its pool (the monsters' actions
    /// carry their own sequences, so any entry can play) is timed, a target <paramref name="targetCells"/> straight
    /// ahead: by a sweep (any entry timed by its damage pattern), by contact events only, or a gap (the first entry's
    /// reason), and the gaps counted by reason (the reason's text after the clip name).
    /// </summary>
    public (int Varieties, int Sweep, int Contact, Dictionary<string, int> Gaps) MeleeCoverage(double targetCells = 6)
    {
        int n = 0, sweep = 0, contact = 0;
        var gaps = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, v) in _varieties)
        {
            if (!v.Acts.TryGetValue("Melee", out var k)) continue;
            n++;
            string? gap = null;
            bool swept = false;
            for (int e = 0; e < Math.Max(1, k.Pool?.Length ?? 0) && gap is null; e++)
            {
                var (t, g) = Swing(id, "Melee", 0xffff, e, null, (0, targetCells), (0, targetCells), 1, melee: true);
                gap = g;
                swept |= t?.Source == "sweep";
            }
            if (gap is null)
            {
                if (swept) sweep++;
                else contact++;
                continue;
            }
            string reason = gap.Contains(": ") ? gap[(gap.IndexOf(": ", StringComparison.Ordinal) + 2)..] : gap;
            reason = System.Text.RegularExpressions.Regex.Replace(reason, @"^\S+('s)? ", "");
            gaps[reason] = gaps.GetValueOrDefault(reason) + 1;
        }
        return (n, sweep, contact, gaps);
    }

    // ---- Gaps ---------------------------------------------------------------------------------------------------------

    static readonly ConcurrentDictionary<string, string> Gaps = new(StringComparer.Ordinal);

    /// <summary>Where gap lines go (the Gateway's console; null: nowhere).</summary>
    public static Action<string>? Log { get; set; }

    /// <summary>Records a gap once per <paramref name="what"/> (variety and key); the first time it is logged.</summary>
    public static void NoteGap(string what, string reason)
    {
        if (Gaps.TryAdd(what, reason)) Log?.Invoke($"[poe2] animation clock gap: {what}: {reason}");
    }

    /// <summary>The gaps met so far, by variety and key.</summary>
    public static IReadOnlyDictionary<string, string> GapsSeen => Gaps;
}
