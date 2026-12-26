using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>What a ground effect is, for tests and logs: its kind, centre, radius (cells), whose side made it, its object
/// id when one was sent, and when it ends.</summary>
public sealed record GroundEffectInfoPoe2(string Type, (double X, double Y) Centre, double RadiusCells, bool Hostile, uint? ObjectId, double Ends);

/// <summary>A ground effect to make: its kind (GroundEffectTypes Id) and art variation, where, how big (cells), how long,
/// whose side (<paramref name="Hostile"/>: a monster's, which hurts the player; else the player's, which hurts the
/// monsters), its damage over time per second (spread over the kind's damage types when <paramref name="Dot"/> is null),
/// and how many of one <paramref name="Key"/> may lie at once (the oldest goes).</summary>
public sealed record GroundSpecPoe2(string Type, int Variation, (double X, double Y) Centre, double RadiusCells, double Seconds,
    bool Hostile, double PerSecond = 0, IReadOnlyList<(Poe2DamageType Type, double PerSecond)>? Dot = null, string Key = "", int Limit = 8);

/// <summary>
/// Ground effects (PORTING-POE2.md, wave 81): burning, chilled, shocked, caustic and the other grounds that skills and
/// bosses leave. Each is a circle the server keeps with its kind, side, damage over time and end; every
/// <see cref="GroundTickSeconds"/> while any lies, what stands in it takes its damage over time (the strongest of a kind,
/// as PoE's grounds of one kind do not stack) and its ailment: a monster's ground hurts the player (energy shield, then
/// life, the death screen) and shows the kind's buff on it (GroundEffectTypes BuffDefinition1: ignited_ground,
/// chilled_ground, caustic_cloud ...) while it stands in it; the player's ground burns, chills and shocks the monsters
/// through the spells' damage over time and ailments. With <see cref="GroundObjects"/> the ground is also created on the
/// client (<see cref="GroundEffectObjectPoe2"/>, its GroundEffects art) and removed (0x2fa) after its end and the art's
/// fade. Hooked to the spells that leave ground (<see cref="SpellGroundHooks"/>) and to the bosses' ground skills
/// (<c>monster_cast_ground_effect_location</c>, and <see cref="BossGroundCompanions"/>).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether grounds are made at all: off by default until the client object is seen live (a ground the
    /// client cannot draw would hurt from nothing); env <c>Game_POE2_GROUND_EFFECTS=1</c> turns them on.</summary>
    public static bool GroundEffectsOn { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_GROUND_EFFECTS") == "1";

    /// <summary>Whether the ground effect objects are sent to the client (env <c>Game_POE2_GROUND_OBJECTS=1</c>; off by
    /// default: the object's blob is decoded statically and not yet seen live).</summary>
    public static bool GroundObjectsOn { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_GROUND_OBJECTS") == "1";

    /// <summary>This session's switches (the statics' values unless a test sets them).</summary>
    public bool GroundEffectsEnabled { get; set; } = GroundEffectsOn;
    public bool GroundObjects { get; set; } = GroundObjectsOn;

    /// <summary>The ground effect table (data/poe2/ground-effects.json): the art rows the objects name.</summary>
    public Poe2GroundEffects GroundEffectTable { get; set; } = Poe2GroundEffects.Default;

    /// <summary>How often the grounds act (seconds; ours, as the damage over time's tick).</summary>
    public const double GroundTickSeconds = DotTickSeconds;

    /// <summary>How long after its end a ground's object is removed: the art's "fadeout" end effect plays meanwhile (ours).</summary>
    public const double GroundFadeSeconds = 1;

    /// <summary>Chilled ground's slow and shocked ground's more damage taken (PoE2's base chill and shock; ours for the
    /// grounds, which the tables give no magnitude for), kept while in it and <see cref="GroundLingerSeconds"/> after.</summary>
    public const double GroundChillSlow = 0.3, GroundShockMore = 0.2, GroundLingerSeconds = 0.5;

    /// <summary>A boss ground's damage a second, as a share of the move's average hit (ours: the skills' per-level damage
    /// stats are not in bosses.json).</summary>
    public const double BossGroundDotOfHit = 0.25;

    /// <summary>A boss ground skill's radius and duration without its stats (ours).</summary>
    public const int BossGroundRadiusUnits = 20, BossGroundMs = 6000;

    private sealed class Ground
    {
        public required int Serial;
        public required GroundSpecPoe2 Spec;
        public required IReadOnlyList<(Poe2DamageType Type, double PerSecond)> Dot;
        public required GroundAilment Ailment;
        public required double Ends;
        public double Started, Radius;
        public SkillModifiers? Growth;
        public uint? ObjectId;
    }

    private readonly List<Ground> _grounds = [];
    private int _groundSerial;
    private bool _groundTicking;
    private double _groundLastTick, _groundPlayerDue;
    // The buffs the grounds show on the player now (BuffDefinitions Id).
    private readonly HashSet<string> _groundPlayerBuffs = [];

    /// <summary>The grounds lying now.</summary>
    public IReadOnlyList<GroundEffectInfoPoe2> GroundEffectsNow
    {
        get
        {
            lock (_lock)
                return [.. _grounds.Select(g => new GroundEffectInfoPoe2(g.Spec.Type, g.Spec.Centre, g.Radius, g.Spec.Hostile, g.ObjectId, g.Ends))];
        }
    }

    /// <summary>The buffs the grounds show on the player now.</summary>
    public IReadOnlyCollection<string> GroundBuffsOnPlayer { get { lock (_lock) return [.. _groundPlayerBuffs]; } }

    /// <summary>Lays a ground (tests, live experiments): its messages (the object, when sent).</summary>
    public IReadOnlyList<byte[]> LayGround(GroundSpecPoe2 spec, double now) { lock (_lock) return [.. AddGround(spec, now)]; }

    // The buff a kind shows on what stands in it, and that buff's stats (BuffDefinitions via GroundEffectTypes).
    private Poe2Buffs.Buff? GroundBuff(string type) =>
        GroundEffectTable.Type(type)?.Buff is int row ? Buffs.FindRow(row) : null;

    /// <summary>Lays a ground now: the oldest of its key goes past its limit; the object goes out when
    /// <see cref="GroundObjects"/> is on and the table has the art.</summary>
    internal IEnumerable<byte[]> AddGround(GroundSpecPoe2 spec, double now, SkillModifiers? support = null)
    {
        if (support is { GroundDuration: not 0 }) spec = spec with { Seconds = support.GroundSeconds(spec.Seconds) };
        if (!GroundEffectsEnabled || spec.RadiusCells <= 0 || spec.Seconds <= 0) return [];
        var sent = new List<byte[]>();
        var same = _grounds.Where(g => g.Spec.Key == spec.Key).ToList();
        while (same.Count >= Math.Max(1, spec.Limit))
        {
            sent.AddRange(EndGround(same[0], now, fade: false));
            same.RemoveAt(0);
        }
        var buff = GroundBuff(spec.Type);
        var (types, ailment) = Poe2GroundEffects.Behaviour(spec.Type, buff?.Stats);
        IReadOnlyList<(Poe2DamageType Type, double PerSecond)> dot = spec.Dot
            ?? [.. types.Where(_ => spec.PerSecond > 0).Select(t => (t, spec.PerSecond / types.Count))];
        var g = new Ground { Serial = ++_groundSerial, Spec = spec, Dot = dot, Ailment = ailment,
            Started = now, Radius = spec.RadiusCells, Ends = now + spec.Seconds,
            Growth = support is { GroundGrowth: > 0, GroundGrowthLimit: > 0 } ? support : null };
        _grounds.Add(g);
        measure?.Emit("ground_apply", now, spec.Hostile ? null : PlayerId, null, new { g.Serial, spec.Type, spec.Key, spec.Hostile,
            spec.RadiusCells, spec.Seconds, spec.Limit, dot = dot.Select(d => new { type = d.Type.ToString(), d.PerSecond }).ToArray() });
        if (GroundObjects && GroundEffectTable.Art(spec.Type, spec.Variation) is { } art)
        {
            var obj = new GroundEffectObjectPoe2((int)Math.Round(spec.Centre.X), (int)Math.Round(spec.Centre.Y), (ushort)art.Row,
                spec.RadiusCells, (float)spec.Seconds, art.Ao is [var ao, ..] ? ao : null, Team: (ushort)(spec.Hostile ? 1 : 0));
            g.ObjectId = NewObjectId();
            sent.Add(InstanceProtocolPoe2.CreateObject(g.ObjectId.Value, InstanceEntities.ObjectTypeHash(GroundEffectObjectPoe2.TypePath), obj.Blob()));
        }
        // Its end, at its own time (the scheduler's: a pause moves it on).
        Schedule(g.Ends, t => _grounds.Contains(g) ? EndGround(g, t, fade: true) : []);
        GroundWakeTick(now);
        return sent;
    }

    // A ground ends: gone from the server at once, its object removed after the fade (at once when replaced).
    private IEnumerable<byte[]> EndGround(Ground g, double now, bool fade)
    {
        _grounds.Remove(g);
        measure?.Emit("ground_end", now, null, null, new { g.Serial, reason = fade ? "expired" : "replaced" });
        if (g.ObjectId is not uint id) return [];
        if (!fade) return [InstanceProtocolPoe2.RemoveObject(id)];
        Schedule(now + GroundFadeSeconds, _ => [InstanceProtocolPoe2.RemoveObject(id)]);
        return [];
    }

    private void GroundWakeTick(double now)
    {
        if (_groundTicking) return;
        _groundTicking = true;
        _groundLastTick = now;
        Schedule(now + GroundTickSeconds, GroundTick);
    }

    private static bool Covers(Ground g, (double X, double Y) p)
    {
        var (x, y) = g.Spec.Centre;
        return (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) <= g.Radius * g.Radius;
    }

    private IEnumerable<byte[]> GroundTick(double now)
    {
        var sent = new List<byte[]>();
        using var globalTick = measure?.Enter(null);
        double dt = Math.Clamp(now - _groundLastTick, 0, 1);
        _groundLastTick = now;
        foreach (var g in _grounds)
            if (g.Growth is { } mods) g.Radius = g.Spec.RadiusCells * mods.GroundRadius(now - g.Started);
        sent.AddRange(GroundOnPlayer(dt, now));
        sent.AddRange(GroundOnMonsters(now));
        _groundTicking = false;
        if (_grounds.Count > 0 || _groundPlayerBuffs.Count > 0) GroundWakeTick(now);
        return sent;
    }

    // The monsters' grounds on the player: the buffs of the kinds it stands in (added on entering, removed on leaving),
    // and their damage over time, the strongest of each kind and damage type.
    private IEnumerable<byte[]> GroundOnPlayer(double dt, double now)
    {
        var sent = new List<byte[]>();
        var cell = Walk.Cell(now);
        (double X, double Y) p = (cell.X, cell.Y);
        var inside = _playerLife > 0 ? _grounds.Where(g => g.Spec.Hostile && Covers(g, p)).ToList() : [];
        var buffs = inside.Select(g => GroundBuff(g.Spec.Type)?.Id ?? $"ground:{g.Spec.Type}").ToHashSet();
        foreach (var gone in _groundPlayerBuffs.Where(b => !buffs.Contains(b)).ToList())
        {
            _groundPlayerBuffs.Remove(gone);
            sent.AddRange(RemoveBuff(PlayerId, gone));
        }
        foreach (var added in buffs.Where(b => !_groundPlayerBuffs.Contains(b)).ToList())
        {
            _groundPlayerBuffs.Add(added);
            sent.AddRange(ApplyBuff(PlayerId, added, double.PositiveInfinity, now));
        }
        double perSecond = inside.SelectMany(g => g.Dot.Select(d => (Key: (g.Spec.Type, d.Type), d.PerSecond)))
            .GroupBy(x => x.Key).Sum(k => k.Max(x => x.PerSecond));
        if (perSecond <= 0) { _groundPlayerDue = 0; return sent; }
        _groundPlayerDue += perSecond * dt;
        int whole = (int)_groundPlayerDue;
        _groundPlayerDue -= whole;
        if (whole > 0)
        {
            using var shared = measure?.Enter(measure.Emit("ground_tick", now, null, PlayerId, new { candidates = inside.Select(g => g.Serial).ToArray(),
                perSecond, whole, dt, remainder = _groundPlayerDue }));
            sent.AddRange(GroundDamagePlayer(whole, now));
        }
        return sent;
    }

    // Damage over time on the player: the energy shield first, then life (0x1cf), the death screen at 0; no hit.
    private IEnumerable<byte[]> GroundDamagePlayer(int damage, double now, [System.Runtime.CompilerServices.CallerMemberName] string cause = "")
    {
        if (_playerLife <= 0 || damage <= 0) yield break;
        using var dot = measure?.Enter(measure.Emit("player_dot", now, null, PlayerId, new { cause, damage }));
        if (damage > 0) _rage.Damaged(now);
        int shield = Math.Min(damage, _playerEnergyShield);
        _lastHitAt = now;
        interruption = measure?.Emit("recharge_reset", now, null, PlayerId, new { shield_before = _playerEnergyShield });
        if (shield > 0)
        {
            _playerEnergyShield -= shield;
            measure?.Emit("pool", now, null, PlayerId, new { pool = "es", cause = "damage", before = _playerEnergyShield + shield, after = _playerEnergyShield, maximum = _maximumEnergyShield });
            yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerEnergyShield, InstanceCombatPoe2.EnergyShieldPool);
        }
        if (damage == shield) yield break;
        int before = _playerLife;
        _playerLife = Math.Max(0, _playerLife - (damage - shield));
        if (_playerLife == 0) { _rage.Clear(); _spentRage = _volatility = _volatilePower = 0; }
        measure?.Emit("pool", now, null, PlayerId, new { pool = "life", cause = "damage", before, after = _playerLife, maximum = _maximumLife });
        yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife);
        if (_playerLife > 0) yield break;
        _attack = null;
        yield return InstanceCombatPoe2.DeathScreen();
    }

    // The player's grounds on the monsters: their damage over time through the spells' (one per kind and damage type,
    // the strongest kept), chill and shock through the spells' ailments (the buff sent when it starts).
    private IEnumerable<byte[]> GroundOnMonsters(double now)
    {
        var sent = new List<byte[]>();
        foreach (var g in _grounds.Where(g => !g.Spec.Hostile).ToList())
            for (int i = 0; i < _monsters.Count; i++)
            {
                if (!MonsterAlive(i) || !Covers(g, MonsterPosition(i, now))) continue;
                foreach (var (type, perSecond) in g.Dot)
                    sent.AddRange(SpellAddDot(i, $"ground:{g.Spec.Type}:{type}", type, perSecond, now + GroundTickSeconds, now));
                var a = SpellAilmentOf(i);
                uint id = MonsterId(i);
                switch (g.Ailment)
                {
                    case GroundAilment.Chill:
                        bool chilled = now < a.ChillUntil;
                        if (!chilled || GroundChillSlow > a.Slow) a.Slow = Math.Max(chilled ? a.Slow : 0, GroundChillSlow);
                        a.ChillUntil = Math.Max(a.ChillUntil, now + GroundTickSeconds + GroundLingerSeconds);
                        if (!chilled) sent.AddRange(ApplyBuff(id, "chilled", a.ChillUntil - now, now, values: [-(int)Math.Round(a.Slow * 100)]));
                        break;
                    case GroundAilment.Shock:
                        bool shocked = now < a.ShockUntil;
                        a.Shock = Math.Max(shocked ? a.Shock : 0, GroundShockMore);
                        a.ShockUntil = Math.Max(a.ShockUntil, now + GroundTickSeconds + GroundLingerSeconds);
                        if (!shocked) sent.AddRange(ApplyBuff(id, "shocked", a.ShockUntil - now, now, values: [(int)Math.Round(a.Shock * 100)]));
                        break;
                }
            }
        return sent;
    }

    // ---- The player's spells that leave ground ------------------------------------------------------------------------

    /// <summary>Where a spell's ground lies: round the player, at the aimed cell, or at the aim within the spell's reach.</summary>
    public enum SpellGroundAt { Player, Aim, ConeEnd }

    /// <summary>A spell that leaves ground: the kind, where, the part whose stats give its radius and duration (else the
    /// spell's first), the stats, whether it deals the spell's damage over time (false: the spell engine already burns
    /// with it, or it only chills or shocks), how many may lie at once.</summary>
    public sealed record SpellGroundHook(string Type, SpellGroundAt At, string? Part = null,
        string RadiusStat = "active_skill_base_area_of_effect_radius", string DurationStat = "base_skill_effect_duration",
        bool Damages = true, int Limit = 3);

    /// <summary>
    /// The player's spells the server plays that leave ground (gems.json ActiveSkillTypes <c>CreatesGroundEffect</c>):
    /// Incinerate's IncinerateGroundPlayer part (8 s, its secondary radius 14) burns where the flames reach with the
    /// spell's fire damage over time; Ice Nova leaves chilled ground round the player for its 8 s; Lightning Warp
    /// shocked ground where it lands for its base_secondary_skill_effect_duration (8 s); Corpse Cloud's caustic cloud
    /// (its burn is the spell engine's damage-only area) is drawn. Which kind each leaves is ours, from the skills'
    /// descriptions; no art variation stat names it (variation 0).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, SpellGroundHook> SpellGroundHooks = new Dictionary<string, SpellGroundHook>(StringComparer.Ordinal)
    {
        ["IncineratePlayer"] = new("IgnitedGround", SpellGroundAt.ConeEnd, Part: "IncinerateGroundPlayer",
            RadiusStat: "active_skill_base_secondary_area_of_effect_radius", Limit: 4),
        ["IceNovaPlayer"] = new("ChilledGround", SpellGroundAt.Player, Damages: false, Limit: 1),
        ["LightningWarpPlayer"] = new("ShockedGround", SpellGroundAt.Aim, DurationStat: "base_secondary_skill_effect_duration", Damages: false, Limit: 1),
        ["CorpseCloudPlayer"] = new("CausticCloud", SpellGroundAt.Aim, Damages: false, Limit: 3),
    };

    // A spell's release: the ground it leaves, laid now (its messages go out with this tick).
    private void SpellLeavesGround(SpellCast c, (int X, int Y) from, (int X, int Y) at, double now)
    {
        if (!GroundEffectsEnabled || !SpellGroundHooks.TryGetValue(c.Def.EffectId, out var hook)) return;
        // A channel let go before its release does nothing (SpellReleaseAt).
        if (IsChannel(c.Def) && _spellChannel?.SkillId != c.SkillId) return;
        var part = hook.Part is { } id ? c.Def.Parts.FirstOrDefault(p => p.Id == id) ?? c.Def.First : c.Def.First;
        int units = part.Stat(hook.RadiusStat) is int r and > 0 ? r : c.Def.First.Stat(hook.RadiusStat, c.Def.First.Radius);
        int ms = part.Stat(hook.DurationStat) is int d and > 0 ? d : c.Def.First.Stat(hook.DurationStat);
        if (units <= 0 || ms <= 0) return;
        double radius = SpellRadius(units, c);
        (double X, double Y) centre = hook.At switch
        {
            SpellGroundAt.Player => (from.X, from.Y),
            SpellGroundAt.ConeEnd => SpellClamp(from, c.Aim, SpellRadius(c.Def.Main?.Radius is int m and > 0 ? m : c.Def.First.Radius, c)),
            _ => (at.X, at.Y),
        };
        if (hook.At == SpellGroundAt.ConeEnd && centre == (from.X, from.Y)) return;
        var dot = hook.Damages ? (c.Def.DotPart ?? c.Def.Main)?.Dot.Select(x => (x.Type, x.PerSecond * c.More)).ToList() : [];
        // A held channel (Incinerate) releases every cast: a new ground only where none of its own lies yet.
        string key = $"spell:{c.SkillId}";
        if (_grounds.Any(g => g.Spec.Key == key && Dist(g.Spec.Centre, centre) < g.Radius / 2)) return;
        var spec = new GroundSpecPoe2(hook.Type, 0, centre, radius, ms / 1000.0, Hostile: false, Dot: dot ?? [], Key: key, Limit: hook.Limit);
        Schedule(now, t => AddGround(spec, t, c.Cast.ResolvedSupports));
    }

    // ---- The bosses' ground skills ------------------------------------------------------------------------------------

    /// <summary>
    /// Boss moves whose ground part the scripts leave out: the move named first is followed, at its hit, by the boss's
    /// ground skill named second (its stats give the kind, art, radius and duration) at the move's aim. Ours: the
    /// pairings follow the skills' names and the guides (the Devourer's goop spray leaves its acidic vomit, Asinia's
    /// delayed ghostflame blasts leave burning ground); the server .ais that trigger them are not in the bundles.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> BossGroundCompanions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["MudBurrowerGoopGT"] = "CGEMudBurrowerVomit",
        ["EASWifeMonsterDelayedBlast"] = "CGEWifeGhostflameBurning",
    };

    /// <summary>The ActiveSkills kind of a boss skill that leaves ground at a location.</summary>
    public const string GroundEffectSkillKind = "monster_cast_ground_effect_location";

    // A boss move's start: a ground skill (or a move with a ground companion) lays its ground at its aim at the hit.
    private void BossMoveLeavesGround(int i, BossState b, BossMoveCastPoe2 cast)
    {
        if (!GroundEffectsEnabled || b.Data is not { } data || cast.Move.Effect is not { } effect) return;
        var skill = data.Skills.FirstOrDefault(s => s.Id == effect);
        if (skill?.Active != GroundEffectSkillKind)
            skill = BossGroundCompanions.TryGetValue(effect, out var companion) ? data.Skills.FirstOrDefault(s => s.Id == companion) : null;
        if (skill is null || BossGroundSpec(skill, cast.At, cast.Damage, $"boss:{i}:{skill.Id}") is not { } spec) return;
        Schedule(cast.HitAt, t => MonsterAlive(i) ? AddGround(spec, t) : []);
    }

    /// <summary>The ground a boss ground skill lays at <paramref name="at"/>: its kind and art from its
    /// <c>ground_*_art_variation</c> stat, its radius active_skill_base_area_of_effect_radius (else
    /// <see cref="BossGroundRadiusUnits"/>) Ã— (1 + active_skill_area_of_effect_radius_+%_final), its duration
    /// base_skill_effect_duration (else <see cref="BossGroundMs"/>), its damage a second <see cref="BossGroundDotOfHit"/>
    /// of the hit's average. Null without an art stat.</summary>
    public static GroundSpecPoe2? BossGroundSpec(Poe2Bosses.Skill skill, (int X, int Y) at, (int Min, int Max) hit, string key)
    {
        if (Poe2GroundEffects.FromStats(skill.Stats) is not { } art) return null;
        int units = skill.Stat("active_skill_base_area_of_effect_radius", BossGroundRadiusUnits);
        double radius = AreaCells(units) * Math.Max(0.1, 1 + skill.Stat("active_skill_area_of_effect_radius_+%_final") / 100.0);
        int ms = skill.Stat("base_skill_effect_duration") is int d and > 0 ? d : BossGroundMs;
        return new GroundSpecPoe2(art.Type, art.Variation, (at.X, at.Y), radius, ms / 1000.0, Hostile: true,
            PerSecond: (hit.Min + hit.Max) / 2.0 * BossGroundDotOfHit, Key: key, Limit: 6);
    }

}

/// <summary>Boss scripts' access to the grounds (<see cref="InstanceSessionPoe2.AddGround"/>).</summary>
public static class BossGroundPoe2
{
    /// <summary>At <paramref name="at"/> (seconds), the boss's ground skill <paramref name="effect"/> (one of its
    /// GrantedEffects with a <c>ground_*_art_variation</c> stat) lays its ground at <paramref name="centre"/>, its damage
    /// a share of <paramref name="hit"/> (the boss's plain hit without).</summary>
    public static void LeaveGround(this BossContextPoe2 b, string effect, (int X, int Y) centre, double at, (int Min, int Max)? hit = null)
    {
        var session = b.Session;
        if (session.BossTable.Find(b.Monster.VarietyId)?.Skills.FirstOrDefault(s => s.Id == effect) is not { } skill
            || InstanceSessionPoe2.BossGroundSpec(skill, centre, hit ?? b.Hit, $"boss:{b.Index}:{effect}") is not { } spec) return;
        b.Schedule(at, t => b.Life > 0 ? session.AddGround(spec, t) : []);
    }

    /// <summary>A ground of a kind the script gives (when the boss's data has no such skill): <paramref name="type"/> a
    /// GroundEffectTypes Id, radius in cells, its damage a second.</summary>
    public static void LeaveGround(this BossContextPoe2 b, string type, int variation, (int X, int Y) centre, double radiusCells,
        double seconds, double perSecond, double at)
    {
        var session = b.Session;
        var spec = new GroundSpecPoe2(type, variation, (centre.X, centre.Y), radiusCells, seconds, Hostile: true, PerSecond: perSecond,
            Key: $"boss:{b.Index}:{type}", Limit: 6);
        b.Schedule(at, t => b.Life > 0 ? session.AddGround(spec, t) : []);
    }
}
