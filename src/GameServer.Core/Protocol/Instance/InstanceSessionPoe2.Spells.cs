using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The player's spells (K1, PORTING-POE2.md wave 62), on K0's skill engine: every spell below is registered by its
/// GrantedEffects Id (which a socketed gem and a weapon's own skill both answer to) and played from its gem level's
/// values (<see cref="Poe2Spells.Resolve(Poe2Gems.Effect, Poe2Gems.Combat?)"/>). The engine pays the mana, checks the
/// cooldown, echoes 0x1c8 and repeats a held use; the spell is released at <see cref="SpellRelease"/> of its cast time
/// (Chaos Bolt's contact, wave 26) and then, by its <see cref="SpellKind"/>: projectiles fly and strike or pierce
/// along their line (walls stop them) and explosions burst where they stop; areas, novas and chains hit at once or
/// after their delay; ground effects, storms and orbs hit for their duration; damage over time ticks (one of a kind per
/// monster, the stronger kept); held channels repeat. A hit is 0x1cd with the damage types in its flags
/// (<see cref="SpellHitFlags"/>) then 0x1cf, through the engine's <c>HitMonster</c> (supports' hooks, the death).
/// Elemental ailments are in InstanceSessionPoe2.SpellAilments.cs. The client draws the spells itself from the 0x1c8.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The spells K1 plays (<see cref="Poe2SpellKeys.All"/>).</summary>
    public static IReadOnlyList<string> SpellKeys => Poe2SpellKeys.All;

    static partial void RegisterSpellSkills(SkillRegistryPoe2 registry)
    {
        foreach (string key in SpellKeys)
            registry.Add(key, Poe2SpellKeys.Channels.Contains(key)
                ? new SkillBehaviourPoe2((s, cast) => s.SpellUse(cast)) { Echo = false, WhileMoving = true, Release = (s, cast) => s.SpellChannelEnd(cast) }
                : new SkillBehaviourPoe2((s, cast) => s.SpellUse(cast)));
    }

    /// <summary>Cells per radius unit of the skill stats: a radius of 10 is one metre, and a cell is 250/23 world units
    /// (a world unit is about a centimetre: the player walks 36 cells, about 3.9 m, a second; Clearfell is 1656 cells,
    /// about 180 m, across). Every skill radius uses it now (<see cref="AreaCells"/>).</summary>
    public const double CellsPerRadiusUnit = CellsPerAreaUnit;   // the shared convention (SkillEngine.cs AreaCells)

    /// <summary>Cells added to a spell's radius for the error of the walk and monster estimates (ours).</summary>
    public const double SpellSlack = 1.5;

    /// <summary>The share of the cast at which a spell is released (Chaos Bolt's contact, wave 26).</summary>
    public const double SpellRelease = SpellReleasePoint;

    /// <summary>Total spread (degrees) of several projectiles of one cast when <see cref="ProjectileGeometry"/> is off
    /// (ours; with it on, the client's fan, <see cref="Poe2Projectiles.Fan"/>); Spark's sparks get
    /// <see cref="SparkSpreadDegrees"/>.</summary>
    public const double SpellSpreadDegrees = 30, SparkSpreadDegrees = 70;

    /// <summary>How far (cells) a chain jumps without the skill's own arc_chain_distance (ours).</summary>
    public const double DefaultChainCells = 30;

    // ---- the spell of a use ----

    // The spells by (GrantedEffects Id, GEPL row).
    private readonly Dictionary<(string Effect, uint Row), SpellDef?> _spellDefs = [];

    // A cast as the spells keep it: the engine's cast, the spell, its damage and radius factors (the supports' more
    // damage and area: the engine applies them to the attack hits only).
    private sealed record SpellCast(SkillCastPoe2 Cast, SpellDef Def, double More, double Area)
    {
        public uint SkillId => Cast.SkillId;
        public int? Target => Cast.Monster;
        public (int X, int Y) Aim => Cast.Aim;
    }

    // The spell of a cast: the gem's effect and level, or for a weapon's own skill the gem table's entry of that effect
    // at the GEPL row the weapon grants.
    private SpellDef? SpellDefOf(SkillCastPoe2 cast)
    {
        var effect = cast.Effect;
        var combat = cast.Combat;
        if (effect is null)
        {
            if (_gemTable.Gems.FirstOrDefault(g => g.Effect.Id == cast.Key) is not { } gem) return null;
            effect = gem.Effect;
            combat = (gem.Levels.FirstOrDefault(l => l.EffectsPerLevelRow == cast.Skill.EffectsPerLevelRow) ?? gem.Levels.FirstOrDefault())?.Combat;
        }
        var key = (effect.Id, cast.Skill.EffectsPerLevelRow);
        if (!_spellDefs.TryGetValue(key, out var def)) _spellDefs[key] = def = Poe2Spells.Resolve(effect, combat);
        return def is { Kind: not SpellKind.None } && def.Main is not null ? def : null;
    }

    /// <summary>The spell a skill id would play (tests, logs): what its next use resolves to, or null.</summary>
    public SpellDef? SpellOf(uint skillId)
    {
        lock (_lock)
        {
            if (_player.Skills?.FirstOrDefault(s => s.Id == skillId) is not { } skill || BehaviourOf(skillId) is not { } found) return null;
            return SpellDefOf(CastOf(skill, found.Key, 0, null, (1, 0), 0, false, found.Behaviour));
        }
    }

    private static (double More, double Area) SpellSupports(SkillCastPoe2 cast)
    {
        double more = cast.DamageMore; int area = 0;
        foreach (var s in InstanceGemsPoe2.SupportValues(cast.Supports))
        {
            more *= (100 + s.MoreDamage) / 100.0;
            area += s.AreaIncrease;
        }
        return (more, cast.AreaMore * Math.Sqrt(Math.Max(0, 100 + area) / 100.0));
    }

    // ---- the use ----

    // The engine has accepted a use (mana, cooldown, the action's time): the release is queued (cancellable: a new use
    // before it drops the cast, as the client does; a walk does not). A channel's first use sends the action itself and
    // its repeats none; Flameblast builds a stage per repeat and bursts on release.
    private IEnumerable<byte[]> SpellUse(SkillCastPoe2 cast)
    {
        if (SpellDefOf(cast) is not { } def) return [];
        var (more, area) = SpellSupports(cast);
        // A projectile aimed at the player's own cell goes where the client's action start sends it (StartAim).
        if (def.Kind == SpellKind.Projectile && StartAim(cast, def.First.Has("projectiles_rain")) is { } moved)
            cast = cast with { Aim = (moved.X - cast.From.X, moved.Y - cast.From.Y) };
        var c = new SpellCast(cast, def, more, area);
        if (cast.Monster is null && SpellPickAtStart(c) is int picked)
            c = c with { Cast = cast with { Monster = picked } };
        var sent = new List<byte[]>();
        // With every cast: the client's player object is a new one in each area. It is read at the client's contact event, near the release.
        if (def.Kind == SpellKind.Contagion && Poe2Build.Is101) sent.AddRange(InstanceContagionPoe2.NoClientPick(PlayerId));
        if (IsChannel(def))
        {
            if (!cast.Repeat || _spellChannel?.SkillId != cast.SkillId)
            {
                (_spellChannel, _spellChannelStages) = (c, 0);
                var at = cast.AimCell;
                sent.Add(InstanceSkillsPoe2.ActionStarted(PlayerId, cast.From.X, cast.From.Y, at.X, at.Y, cast.SkillId,
                    cast.Monster is not null ? cast.Flags : GroundFlags(cast.Flags),
                    cast.Monster is not null ? cast.Target : null));
            }
            if (def.First.Stat("flameblast_maximum_stages") is int stages and > 0)
            {
                if (cast.Repeat) _spellChannelStages = Math.Min(stages, _spellChannelStages + 1);
                return sent;
            }
        }
        Schedule(cast.Start + PlayerContact(cast.Effect?.Id ?? def.EffectId, cast.SkillId, cast.Seconds, SpellRelease), t => SpellReleaseAt(c, t), cancellable: true);
        return sent;
    }

    // The held channel and Flameblast's stages built so far.
    private SpellCast? _spellChannel;

    // A spell held down: the listed ones, and any channelled gem the general rule plays (SkillDispatchPoe2.GeneralOf).
    private static bool IsChannel(SpellDef def) =>
        Poe2SpellKeys.Channels.Contains(def.EffectId) || def.Kind == SpellKind.Channel && !Poe2SpellKeys.All.Contains(def.EffectId);

    private int _spellChannelStages;

    // The button let go: the channel ends; Flameblast releases its energy round the player (radius 20 + 6 a stage units,
    // +75 % damage a stage: charged_blast_spell_damage_+%_final_per_stack).
    private IEnumerable<byte[]> SpellChannelEnd(SkillCastPoe2 cast)
    {
        var channel = _spellChannel;
        int stages = _spellChannelStages;
        (_spellChannel, _spellChannelStages) = (null, 0);
        if (channel is not null) StartCooldown(channel.Cast);   // a channel's cooldown starts when it ends (UseRegistered)
        if (channel is null || channel.Def.First.Stat("flameblast_maximum_stages") <= 0) return [];
        double radius = (20 + stages * channel.Def.First.Stat("vaal_flameblast_radius_+_per_stage", 6)) * CellsPerRadiusUnit * channel.Area + SpellSlack;
        double more = channel.More * (1 + stages * channel.Def.First.Stat("charged_blast_spell_damage_+%_final_per_stack") / 100.0);
        return SpellHitArea(channel with { More = more }, channel.Def.Main!, Walk.Cell(cast.Now), radius, cast.Now);
    }

    // ---- what a spell does when it leaves ----

    private IEnumerable<byte[]> SpellReleaseAt(SpellCast c, double now)
    {
        var from = Walk.Cell(now);
        // Where the client's action aims when the spell leaves: its target object's position now, else its own cell
        // (ReleaseAim). The cast's aim was taken at the use, a cast time earlier.
        var aimed = ReleaseAim(c.Cast, from, now);
        using var release = measure?.Enter(measure.Emit("release", now, PlayerId, c.Cast.Target,
            new { family = c.Def.Kind.ToString(), c.Cast.Key, aim_at_use = c.Cast.AimCell, aim = (from.X + aimed.X, from.Y + aimed.Y) }, c.SkillId));
        c = c with { Cast = c.Cast with { From = from, Aim = aimed } };
        var def = c.Def;
        var main = def.Main!;
        double radius = SpellRadius(main.Radius > 0 ? main.Radius : def.First.Radius, c);
        var at = SpellClamp(from, c.Aim, Poe2Spells.DefaultRange);
        SpellLeavesGround(c, from, at, now);   // wave 81: the ground it leaves (InstanceSessionPoe2.GroundEffects.cs)
        switch (def.Kind)
        {
            case SpellKind.Projectile:
                SpellLaunch(c, main, (from.X, from.Y), c.Aim, SpellProjectileCount(c, main), now);
                return [];
            case SpellKind.Area or SpellKind.Storm when main.Hit.Count == 0 && main.Dot.Count > 0:
                // Only a damage over time (Profane Ritual, Tornado): a burning circle at the aim for its duration.
                SpellAddGround(new((at.X, at.Y), (at.X, at.Y), radius, [.. main.Dot.Select(d => (d.Type, d.PerSecond * c.More))],
                    now + Math.Max(1000, main.DurationMs > 0 ? main.DurationMs : def.First.DurationMs) / 1000.0, $"ground:{c.SkillId}"), 1, now);
                return [];
            case SpellKind.Area:
            {
                int delayMs = def.First.Stat("base_skill_detonation_time") + def.First.Stat("comet_fall_time_ms");
                if (delayMs <= 0) return SpellHitArea(c, main, at, radius, now);
                Schedule(now + delayMs / 1000.0, t => SpellHitArea(c, main, at, radius, t));
                return [];
            }
            case SpellKind.Nova:
                return SpellHitArea(c, main, from, radius, now);
            case SpellKind.Chain:
                return SpellChain(c, main, from, SpellPick(c, now), Math.Max(0, main.Chains), now);
            case SpellKind.Ground:
                return SpellWall(c, from, now);
            case SpellKind.Storm:
                SpellStorm(c, at, now);
                return [];
            case SpellKind.Orb:
                SpellOrb(c, at, now);
                return [];
            case SpellKind.Channel:
                // A cast of a channel let go before its release does nothing.
                return _spellChannel?.SkillId == c.SkillId ? SpellCone(c, main, from, now) : [];
            case SpellKind.Contagion:
                return SpellContagion(c, main, at, radius, now);
            case SpellKind.Bomb:
                return SpellPlantBomb(c, now);
            case SpellKind.Travel:
                return SpellWarp(c, main, at, radius, now);
            default:
                return [];
        }
    }

    /// <summary>
    /// The aim of a cast's release, relative to <paramref name="from"/> (the player's cell then): the target monster's
    /// cell at <paramref name="now"/> when the use named one (where it fell, once dead), else the cell the use aimed at.
    /// The client's action reads its target the same way whenever it aims: its target object's position when it has
    /// one, else its own cell (action <c>+0x148</c> entity → its Positioned <c>+0x444</c>, else <c>+0x150</c>: the
    /// target getter 0x141971330, and the turn-to-target 0x14197d4a0 that 30-odd action classes call, which reads the
    /// entity's world position × 0.092, 23/250, into cells). The <c>+0x150</c> cell is the 0x1c8's (0x141988600 from the
    /// 0x1c8 case 0x14215969b). A monster that died stays where it fell, so the aim stays there. So a spell cast at a
    /// walking monster leaves towards where the monster is when it leaves, not where it was when the cast began (before,
    /// Spark's sparks went at the old cell, a release time, about 0.36 s, behind a walking monster).
    /// </summary>
    private (int X, int Y) ReleaseAim(SkillCastPoe2 cast, (int X, int Y) from, double now)
    {
        var cell = cast.Monster is int m && m >= 0 && m < _monsters.Count ? MonsterCell(m, now) : cast.AimCell;
        return (cell.X - from.X, cell.Y - from.Y);
    }

    /// <summary>
    /// The enemy a spell for one enemy takes when the client names none (a use at the ground): the live one nearest the
    /// aimed cell (the cursor) within the spell's own reach of it, for a chain (Arc) else the one nearest the player; null
    /// for none, and for a spell that goes at a place (an area, a projectile, a storm). A boss away for an intermission is
    /// no target. Asked when the cast starts, and the cast then follows that enemy as one the client named. Asked at the
    /// release only, up to half a second later, a pack running at the player had moved on by up to 15 cells: the enemy
    /// aimed at was past the cursor and one from further back was there (Contagion, live 2026-12-25). <see cref="SpellPick"/>
    /// asks again at the release when there was none at the start or that one is dead.
    /// </summary>
    private int? SpellPickAtStart(SpellCast c)
    {
        var kind = c.Def.Kind;
        if (kind is not (SpellKind.Contagion or SpellKind.Bomb or SpellKind.Travel or SpellKind.Chain)) return null;
        double now = c.Cast.Now;
        var away = Enumerable.Range(0, _monsters.Count).Where(i => BossUntargetable(i, now)).ToHashSet();
        double reach = kind switch
        {
            SpellKind.Bomb => BombPickCells,
            SpellKind.Travel => WarpPickCells,
            SpellKind.Chain => Poe2Spells.DefaultRange / 2.0,
            _ => SpellRadius(c.Def.Main!.Radius > 0 ? c.Def.Main.Radius : c.Def.First.Radius, c),
        };
        return SpellNearest(SpellClamp(c.Cast.From, c.Aim, Poe2Spells.DefaultRange), reach, away, now)
            ?? (kind == SpellKind.Chain ? SpellNearest(c.Cast.From, Poe2Spells.DefaultRange, away, now) : null);
    }

    // The enemy of a cast at its release: the one it has, else a new pick from where the player and the aim are now.
    private int? SpellPick(SpellCast c, double now) =>
        c.Target is int t && MonsterAlive(t) ? t : SpellPickAtStart(c with { Cast = c.Cast with { Now = now } });

    // How far from the aimed cell a Living Bomb and a Lightning Warp look for their enemy (cells, ours).
    private const double BombPickCells = 10, WarpPickCells = 15;

    private static double SpellRadius(int units, SpellCast c) => units * CellsPerRadiusUnit * c.Area + SpellSlack;

    private static (int X, int Y) SpellClamp((int X, int Y) from, (int X, int Y) aim, double range)
    {
        double length = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y);
        if (length <= range) return (from.X + aim.X, from.Y + aim.Y);
        return ((int)Math.Round(from.X + aim.X * range / length), (int)Math.Round(from.Y + aim.Y * range / length));
    }

    // ---- projectiles ----

    /// <summary>
    /// How many projectiles a player's spell fires: the client's volley count (<see cref="Poe2ProjectileCount.Volley"/>,
    /// 0x141b19bd0 → 0x141b1b390) over the record's stats, which the gem's record carries since the client reads them
    /// there only (<see cref="Poe2SkillRecordStats.PlayerProjectileStats"/>): the main stat set's base count and the
    /// supports' <c>number_of_additional_projectiles</c>, with Character.ot's innate minimum of one. With
    /// <see cref="Poe2SkillRecordStats.AdditionalCount"/> off, the earlier base + supports.
    /// </summary>
    private static int SpellProjectileCount(SpellCast c, SpellPayload main)
    {
        var first = c.Def.First;
        bool fires = Poe2SkillRecordStats.FiresProjectiles(first.Stats, first.Flags);
        // Off, or a part the record's rule does not count (no projectile flag in either set): base + supports as before.
        if (!Poe2SkillRecordStats.AdditionalCount || !fires && !Poe2SkillRecordStats.FiresProjectiles(main.Stats, main.Flags))
            return main.Projectiles + c.Cast.ExtraProjectiles;
        var stats = fires ? first.Stats : main.Stats;
        var flags = fires ? first.Flags : main.Flags;
        var extra = c.Cast.ExtraProjectiles != 0 ? new Dictionary<string, int> { ["number_of_additional_projectiles"] = c.Cast.ExtraProjectiles } : null;
        var view = Poe2ProjectileCount.RecordView(Poe2ProjectileCount.Stats(stats, flags, c.Def.Types, extra), innateMinimum: true);
        return Math.Max(1, Poe2ProjectileCount.Volley(view, Poe2ProjectileCount.KindOf(c.Def.Types)));
    }

    /// <summary>A spell's projectile speed in cells per second (<see cref="Poe2Spells.ProjectileSpeeds"/>).</summary>
    public static double SpellProjectileSpeed(SpellDef def) =>
        Poe2Spells.ProjectileSpeeds.GetValueOrDefault(def.EffectId, Poe2Spells.DefaultProjectileSpeed) / UnitsPerCell;

    // How far a spell's projectiles fly (cells): projectile_maximum_range_override, else its duration at its speed (Spark,
    // Frostbolt; at most 150), else the default range.
    private static double SpellProjectileRange(SpellDef def, SpellPayload part, double speed)
    {
        int over = def.First.Stat("projectile_maximum_range_override");
        if (over > 0) return over * CellsPerRadiusUnit;
        int ms = part.DurationMs > 0 ? part.DurationMs : def.First.DurationMs;
        return ms > 0 ? Math.Min(150, speed * ms / 1000.0) : Poe2Spells.DefaultRange;
    }

    // n projectiles from `origin` towards `aim` (relative). With ProjectileGeometry, from where the client starts them
    // (the contact, Poe2Projectiles.Fire) in its fan (Poe2Projectiles.Fan), each stepping cell by cell and touching a
    // monster by the client's rule; else as before: the first along the aim, the others alternately either side of it
    // over the spread. All round for a nova of projectiles.
    private void SpellLaunch(SpellCast c, SpellPayload part, (double X, double Y) origin, (int X, int Y) aim, int n, double now)
    {
        double length = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y);
        double angle = length == 0 ? Math.PI / 2 : Math.Atan2(aim.Y, aim.X);
        bool round = part.Has("projectiles_nova");
        double spread = (c.Def.EffectId == "SparkPlayer" ? SparkSpreadDegrees : SpellSpreadDegrees) * Math.PI / 180;
        double speed = SpellProjectileSpeed(c.Def), range = SpellProjectileRange(c.Def, part, speed);
        n = Math.Max(1, n);
        bool spark = SparkPaths && !round && c.Def.First.Stat("spark_pathing_width_bounds") > 0;
        var own = ((int)Math.Round(origin.X), (int)Math.Round(origin.Y));
        if (ProjectileGeometry && !round && ProjectileRelease(c, part, own, (own.Item1 + aim.X, own.Item2 + aim.Y), now) is { } release)
        {
            var points = Poe2Projectiles.Fan(release, n, FanStatsOf(c.Def, part));
            LastRelease = (release, points);
            if (spark)
            {
                SparkLaunch(c, part, release.SpawnCell, [.. points.Select(Poe2Projectiles.CellOf)], now);
                return;
            }
            foreach (var point in points) SpellFlyCells(c, part, release.Spawn, point, speed, range, now);
            return;
        }
        LastRelease = null;
        if (spark)
        {
            SparkLaunch(c, part, own, SparkFanAims(own, angle, spread, n), now);
            return;
        }
        for (int k = 0; k < n; k++)
        {
            double step = n == 1 ? 0 : spread / (n - 1), side = k == 0 ? 0 : (k % 2 == 1 ? 1 : -1) * ((k + 1) / 2) * step;
            double a = round ? angle + Math.Tau * k / n : angle + side;
            SpellFly(c, part, origin, (Math.Cos(a), Math.Sin(a)), speed, range, now);
        }
    }

    // One projectile's flight, decided now from the monsters' estimated positions along the way: it strikes the first
    // live monster within ProjectileWidth (each once: a piercing one goes on), a wall stops it, and an explosion part
    // bursts where it stops. Ball Lightning does not strike: it discharges at the nearest monster in its radius every
    // ball_lightning_base_hit_frequency_ms.
    private void SpellFly(SpellCast c, SpellPayload part, (double X, double Y) origin, (double X, double Y) dir, double speed, double range, double now)
    {
        bool pierce = part.Has("always_pierce") || c.Def.First.Has("always_pierce");
        int pulseMs = c.Def.First.Stat("ball_lightning_base_hit_frequency_ms");
        if (pulseMs > 0)
        {
            double radius = SpellRadius(c.Def.First.Radius, c);
            for (double t = pulseMs / 1000.0; t * speed <= range; t += pulseMs / 1000.0)
            {
                double along = t * speed;
                (double X, double Y) p = (origin.X + dir.X * along, origin.Y + dir.Y * along);
                Schedule(now + t, at => SpellNearest(((int)Math.Round(p.X), (int)Math.Round(p.Y)), radius, [], at) is int m
                    ? SpellHit(c, part, m, p, at, projectile: true) : []);
            }
            return;
        }
        var struck = new HashSet<int>();
        double end = range;
        for (double along = 0; along <= range; along += FlightStep)
        {
            double t = now + along / speed, bx = origin.X + dir.X * along, by = origin.Y + dir.Y * along;
            if (_walkable is { } walkable && along > 2 && !walkable((int)Math.Floor(bx), (int)Math.Floor(by))) { end = along; break; }
            int? hit = null;
            for (int i = 0; i < _monsters.Count && hit is null; i++)
            {
                if (!MonsterAlive(i) || struck.Contains(i)) continue;
                var m = MonsterPosition(i, t);
                if ((m.X - bx) * (m.X - bx) + (m.Y - by) * (m.Y - by) <= ProjectileWidth * ProjectileWidth) hit = i;
            }
            if (hit is not int monster) continue;
            struck.Add(monster);
            Provoke(monster);
            Schedule(t, at => SpellHit(c, part, monster, origin, at, projectile: true));
            if (!pierce) { end = along; break; }
        }
        // Fireball's ring of secondary projectiles needs a Fire Infusion (not modelled), so it is not launched.
        if (c.Def.Explosion is not { } explosion) return;
        (double X, double Y) stop = (origin.X + dir.X * end, origin.Y + dir.Y * end);
        var damage = explosion.Hit.Count > 0 ? explosion : part;
        double blast = SpellRadius(explosion.Radius, c);
        Schedule(now + end / speed, at => SpellHitArea(c, damage, ((int)Math.Round(stop.X), (int)Math.Round(stop.Y)), blast, at, projectile: true));
    }

    // ---- the client's projectile geometry (Poe2Projectiles) ----

    /// <summary>Whether the player's spell projectiles start, fan, step and touch as the client's do
    /// (<see cref="Poe2Projectiles"/>: the contact spawn, the fan 0x141b359d0, the cell stepper and the collision test
    /// 0x141e00b30); on by default, Game_POE2_PROJECTILE_GEOMETRY=0 keeps the earlier straight lines from the player's
    /// cell with a 4-cell width.</summary>
    public bool ProjectileGeometry { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PROJECTILE_GEOMETRY") != "0";

    /// <summary>The last cast's release and fan points (tests, logs); null when the geometry was not used.</summary>
    internal (Poe2Projectiles.Release Release, Poe2Projectiles.Point[] Points)? LastRelease { get; private set; }

    /// <summary>Whether a projectile aimed at the player's own cell is played as the client plays it: the action's start
    /// moves its target cell by the cast's seeded draw and turns the player to it (<see cref="StartAim"/>), and the release
    /// does the same when the player stands on the target cell then (<see cref="Poe2Projectiles.Fire"/>). On by default;
    /// Game_POE2_OWN_CELL_AIM=0 keeps the earlier rule (a fixed direction, the old fan).</summary>
    public bool OwnCellAim { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_OWN_CELL_AIM") != "0";

    /// <summary>
    /// The target cell a projectile action of the player's moves to when it starts aimed at the player's own cell, or
    /// null when it does not move. The projectile action's start (0x141b17400, which every projectile action class calls
    /// first) compares the action's target cell (+0x150) with the caster's (+0x444, or +0x158 with +0x142 bit 13); when
    /// they are the same and the skill is not projectiles_rain (vtable +0x810, 0x141b16960: stat 0x2668), it draws the
    /// same seeded angle as the release's (<see cref="Poe2Projectiles.OwnCellAim"/>, here x − trunc(sin θ × −60), y +
    /// trunc(cos θ × 60), 0x141b17548-0x141b17593) and stores the cell (0x141988600). The start then turns the player to
    /// that cell (0x141a4a500 → 0x14197d540 with +0x150, 0x141a4a7f2), so the cast leaves that way: a Spark cast at the
    /// player's own feet flies about 60 cells off in the direction the seed picks, always the same one for one player.
    /// </summary>
    private (int X, int Y)? StartAim(SkillCastPoe2 cast, bool rain) =>
        OwnCellAim && ProjectileGeometry && !rain && cast.Monster is null && cast.AimCell == cast.From
            ? Poe2Projectiles.OwnCellAim(cast.From, ReleaseSeed) : null;

    // The release of a projectile spell cast from `own` at `aim` (cells): the caster turned to the aim at the start
    // (0x141de9a10), the contact of the clip the client plays is turned with it, and Poe2Projectiles.Fire places the spawn
    // and the target. When the player stands on the aimed cell at the release, the facing is the start's (from the use's
    // cell to its aim) and Fire moves the aim by the cast's seed (OwnCellAim off: null, the earlier rule). The spawn is
    // walked out from the player's cell (walls stop it) and, for a skill that checks for targets between, pulled back onto
    // the nearest live monster in the corridor to the hand (Poe2Projectiles.Between). Null (the earlier rule) for
    // use_scaled_contact_offset (Glacial Lance's), not ported.
    private Poe2Projectiles.Release? ProjectileRelease(SpellCast c, SpellPayload part, (int X, int Y) own, (int X, int Y) aim, double now)
    {
        float facing = Poe2Projectiles.Facing(own, aim) ?? Poe2Projectiles.Facing(c.Cast.From, c.Cast.AimCell) ?? 0f;
        var first = c.Def.First;
        bool F(string flag) => part.Has(flag) || first.Has(flag);
        if (F("use_scaled_contact_offset")) return null;
        var row = Poe2Spells.ProjectileRows.GetValueOrDefault(c.Def.EffectId);
        var stats = ReleaseStatsOf(F, first.Stat("projectile_firing_forward_distance_override"),
            first.Stat("minimum_projectile_target_distance_+"), row?.CandidateRadius, c.Def.EffectId);
        string effect = c.Cast.Effect?.Id ?? c.Def.EffectId;
        var contact = PlayerContactAt(effect, c.Cast.Seconds);
        if (contact is null && (stats.ContactPosition || stats.ContactDirection))
            Poe2AnimationClips.NoteGap($"player {ClassRow.ObjectType} {effect} contact position",
                "player-clips.json has no contactAt for the clip (regenerate it with scripts/re/poe2/player_clips.py): the projectiles start 30 units ahead of the player's cell");
        return Poe2Projectiles.Fire(own, aim, contact, facing, stats, OwnCellAim ? ReleaseSeed : null, _walkable,
            stats.CheckTargetsBetween ? ProjectileCandidates(now) : null);
    }

    /// <summary>The seed of a release of the player's (<see cref="Poe2Projectiles.FireSeed"/>): the server's 0x1c8
    /// sequence, the cast itself (clone index 0, no hits yet, no repeats: spell_repeat_count is not in our records) and the
    /// player's object id.</summary>
    private Poe2Projectiles.FireSeed ReleaseSeed => new(InstanceSkillsPoe2.ServerActionSequence, 0, 0, 0, PlayerId);

    // The release flags of a skill (its stat sets' flags through `has`): the corridor check needs the Projectiles row's
    // CollisionCandidateRadius, which only the rows known by name give; without one it is skipped and the gap logged.
    private static Poe2Projectiles.ReleaseStats ReleaseStatsOf(Func<string, bool> has, int forwardOverride, int minimumBonus,
        int? candidateRadius, string effectId)
    {
        bool between = has("check_for_targets_between_initiator_and_projectile_source");
        if (between && candidateRadius is null)
        {
            Poe2AnimationClips.NoteGap($"projectile row of {effectId}",
                "its Projectiles row is not known (Poe2Spells.ProjectileRows): no CollisionCandidateRadius, so a monster between the player and the hand is not checked");
            between = false;
        }
        return new(has("projectile_uses_contact_position"), has("projectile_uses_contact_direction"),
            has("maintain_projectile_direction_when_using_contact_position"), has("projectiles_not_offset"),
            forwardOverride, minimumBonus, between, candidateRadius ?? 0, has("projectile_cannot_fire_backwards"));
    }

    // The live monsters a release's corridor may find: their cells at `now` and their targeting size (MonsterVarieties
    // ObjectSize, Poe2ClientReach.Body.Monster).
    private List<Poe2Projectiles.Candidate> ProjectileCandidates(double now)
    {
        var list = new List<Poe2Projectiles.Candidate>();
        for (int i = 0; i < _monsters.Count; i++)
            if (MonsterAlive(i))
                list.Add(new(i, MonsterCell(i, now), Poe2ClientReach.Body.Monster(_monsters[i].Variety?.ObjectSize ?? 0).TargetingSize));
        return list;
    }

    // The fan's values of a spell: its stats and its Projectiles row's UseTargetLocation.
    private static Poe2Projectiles.FanStats FanStatsOf(SpellDef def, SpellPayload part)
    {
        var first = def.First;
        int S(string stat) => part.Stats.ContainsKey(stat) ? part.Stat(stat) : first.Stat(stat);
        return new(S("total_projectile_spread_angle_override"), S("multiple_projectiles_projectile_spread_+%"),
            S("fixed_projectile_spread"), part.Has("projectile_remove_default_spread") || first.Has("projectile_remove_default_spread"),
            S("minimum_per_projectile_spread_angle_degrees"),
            Poe2Spells.ProjectileRows.TryGetValue(def.EffectId, out var row) && row.UseTargetLocation,
            part.Has("reverse_projectile_spread") || first.Has("reverse_projectile_spread"));
    }

    // The collision radius of a spell's projectile: its Projectiles row's CollisionRadius when the row is known.
    private static int ProjectileCollisionRadius(SpellDef def) =>
        Poe2Spells.ProjectileRows.TryGetValue(def.EffectId, out var row) ? row.CollisionRadius : Poe2Spells.BaseProjectileCollisionRadius;

    /// <summary>Whether a projectile of collision radius <paramref name="collisionRadius"/> entering
    /// <paramref name="cell"/> at <paramref name="t"/> touches the i-th monster (its cell then and its MonsterVarieties
    /// ObjectSize, <see cref="Poe2Projectiles.Touches"/>).</summary>
    private bool ProjectileTouches(int i, (int X, int Y) cell, int collisionRadius, double t) =>
        Poe2Projectiles.Touches(cell, collisionRadius, MonsterCell(i, t), Poe2ClientReach.Body.Monster(_monsters[i].Variety?.ObjectSize ?? 0).Size);

    // One projectile from `spawn` towards `point` (world units) for `range` cells: it steps into each cell of its line
    // (Poe2Projectiles.LineCells), the k-th at k / steps of its flight; a cell the walk map blocks stops it before it
    // enters (the move's terrain test comes first, 0x141dea88c); else the first live monster it touches there is struck
    // (each once: a piercing one goes on). An explosion part bursts where it stops; Ball Lightning pulses as before.
    private void SpellFlyCells(SpellCast c, SpellPayload part, Poe2Projectiles.Point spawn, Poe2Projectiles.Point point,
        double speed, double range, double now)
    {
        var start = Poe2Projectiles.CellOf(spawn);
        var u = (point - spawn).Unit();
        if (c.Def.First.Stat("ball_lightning_base_hit_frequency_ms") > 0)
        {
            SpellFly(c, part, (start.X, start.Y), (u.X, u.Y), speed, range, now);
            return;
        }
        var dest = Poe2Projectiles.CellOf(spawn + u.Scale((float)(range * UnitsPerCell)));
        var cells = Poe2Projectiles.LineCells(start, dest);
        double total = speed > 0 ? Math.Sqrt(Math.Pow(dest.X - start.X, 2) + Math.Pow(dest.Y - start.Y, 2)) / speed : 0;
        double per = cells.Count > 0 ? total / cells.Count : 0;
        bool pierce = part.Has("always_pierce") || c.Def.First.Has("always_pierce");
        int radius = ProjectileCollisionRadius(c.Def);
        var struck = new HashSet<int>();
        var stop = start;
        double end = 0;
        for (int k = 0; k < cells.Count; k++)
        {
            var cell = cells[k];
            double t = now + (k + 1) * per;
            if (_walkable is { } walkable && !walkable(cell.X, cell.Y)) { end = k * per; break; }
            int? hit = null;
            for (int i = 0; i < _monsters.Count && hit is null; i++)
                if (MonsterAlive(i) && !struck.Contains(i) && ProjectileTouches(i, cell, radius, t)) hit = i;
            if (hit is int monster)
            {
                struck.Add(monster);
                Provoke(monster);
                (double X, double Y) from = (spawn.X * Poe2Projectiles.CellsPerUnit, spawn.Y * Poe2Projectiles.CellsPerUnit);
                Schedule(t, at => SpellHit(c, part, monster, from, at, projectile: true));
                // The touch is tested before the move into the cell: a projectile that stops stays where it was.
                if (!pierce) { end = (k + 1) * per; break; }
            }
            (stop, end) = (cell, (k + 1) * per);
        }
        if (c.Def.Explosion is not { } explosion) return;
        var damage = explosion.Hit.Count > 0 ? explosion : part;
        double blast = SpellRadius(explosion.Radius, c);
        var at = stop;
        Schedule(now + end, x => SpellHitArea(c, damage, at, blast, x, projectile: true));
    }

    // ---- Spark: the client's own wandering paths ----

    /// <summary>Whether Spark's sparks fly the client's paths (<see cref="Poe2SparkPath"/>: same seed, same legs, same
    /// end) instead of a straight line; on by default, Game_POE2_SPARK_PATHS=0 flies them straight as before.</summary>
    public bool SparkPaths { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_SPARK_PATHS") != "0";

    /// <summary>How far along each spark's fan direction the aim point lies (cells): 150 world units (the default fan
    /// 0x141b359d0, 0x141b35ae0, when the action's +0xa88 and reverse_projectile_spread are both off). Only its
    /// direction reaches the spark (0x141bdd8b6), rounded to whole cells as the client's is.</summary>
    public const double SparkAimCells = 150 / UnitsPerCell;

    /// <summary>The sparks the last cast flew (tests, logs): their seeds and flights.</summary>
    internal IReadOnlyList<(Poe2SparkPath.Seed Seed, Poe2SparkPath.Flight Flight)> LastSparks { get; private set; } = [];

    // The earlier fan of sparks (ProjectileGeometry off, or a release not ported): SparkSpreadDegrees round the aim, each
    // aimed SparkAimCells out.
    private static (int X, int Y)[] SparkFanAims((int X, int Y) from, double angle, double spread, int n) =>
        [.. Enumerable.Range(0, n).Select(k =>
        {
            double a = angle + (n == 1 ? 0 : (k - (n - 1) / 2.0) * spread / (n - 1));
            return (from.X + (int)Math.Round(Math.Cos(a) * SparkAimCells), from.Y + (int)Math.Round(Math.Sin(a) * SparkAimCells));
        })];

    // The sparks of a cast, in the client's firing order (0x141b35bd0: left to right over the fan, the clone indices 2, 3,
    // … from the cast's counter, 0x141b2bbbc). Each flies its own path from the spawn cell towards its aim cell
    // (Poe2SparkPath.Fly): with ProjectileGeometry, the client's contact spawn and fan points (Poe2Projectiles).
    private void SparkLaunch(SpellCast c, SpellPayload part, (int X, int Y) from, (int X, int Y)[] aims, double now)
    {
        int n = aims.Length;
        var first = c.Def.First;
        var stats = new Poe2SparkPath.Stats(
            DurationMs: part.DurationMs > 0 ? part.DurationMs : first.DurationMs,
            PathingWidthBounds: first.Stat("spark_pathing_width_bounds"),
            RandomDurationPercent: first.Stat("spark_random_duration_%"),
            AlternateSideChancePercent: first.Stat("spark_chance_to_force_alternate_angle_side_%"),
            AbsoluteAngleOverrideDegrees: first.Stat("spark_projectile_absolute_angle_override_deg"));
        double clearMs = first.Stat("spark_min_time_between_target_clearing_ms");
        float speed = (float)(SpellProjectileSpeed(c.Def) * UnitsPerCell);
        bool pierce = part.Has("always_pierce") || first.Has("always_pierce");
        var flown = new List<(Poe2SparkPath.Seed, Poe2SparkPath.Flight)>();
        for (int k = 0; k < n; k++)
        {
            var seed = new Poe2SparkPath.Seed(InstanceSkillsPoe2.ServerActionSequence, (byte)(2 + k), 0, PlayerId);
            var flight = Poe2SparkPath.Fly(seed, from, aims[k], speed, stats, _walkable);
            flown.Add((seed, flight));
            SparkFly(c, part, flight, clearMs > 0 ? clearMs / 1000 : double.PositiveInfinity, pierce, now);
        }
        LastSparks = flown;
    }

    // One spark along its legs: it strikes the first live monster it touches (with ProjectileGeometry, stepping each leg's
    // cells and the client's touch test, SparkFlyCells; else within ProjectileWidth of where it is); a piercing one goes
    // on; its own hit list forgets the monsters it struck every spark_min_time_between_target_clearing_ms since its spawn
    // (0x141bddff0: +0x6bc), so a spark that goes on can strike a monster again in a later window. An explosion part
    // bursts where it stops.
    private void SparkFly(SpellCast c, SpellPayload part, Poe2SparkPath.Flight flight, double clearSeconds, bool pierce, double now)
    {
        if (ProjectileGeometry)
        {
            SparkFlyCells(c, part, flight, clearSeconds, pierce, now);
            return;
        }
        double cellsPerSecond = SpellProjectileSpeed(c.Def);
        double step = cellsPerSecond > 0 ? FlightStep / cellsPerSecond : 0.01;
        var struck = new Dictionary<int, long>();   // monster → the hit-list window it was struck in
        double end = flight.End;
        for (double t = 0; t <= end; t += step)
        {
            long window = double.IsInfinity(clearSeconds) ? 0 : (long)(t / clearSeconds);
            var (bx, by) = Poe2SparkPath.At(flight, t);
            double at = now + t;
            int? hit = null;
            for (int i = 0; i < _monsters.Count && hit is null; i++)
            {
                if (!MonsterAlive(i) || (struck.TryGetValue(i, out long w) && w == window)) continue;
                var m = MonsterPosition(i, at);
                if ((m.X - bx) * (m.X - bx) + (m.Y - by) * (m.Y - by) <= ProjectileWidth * ProjectileWidth) hit = i;
            }
            if (hit is not int monster) continue;
            struck[monster] = window;
            Provoke(monster);
            var point = (bx, by);
            Schedule(at, x => SpellHit(c, part, monster, point, x, projectile: true));
            if (!pierce) { end = t; break; }
        }
        if (c.Def.Explosion is not { } explosion) return;
        var stop = Poe2SparkPath.At(flight, end);
        var damage = explosion.Hit.Count > 0 ? explosion : part;
        double blast = SpellRadius(explosion.Radius, c);
        Schedule(now + end, x => SpellHitArea(c, damage, ((int)Math.Round(stop.X), (int)Math.Round(stop.Y)), blast, x, projectile: true));
    }

    // A spark's legs stepped as the client's move does (Poe2Projectiles.LineCells, the k-th cell of a leg at k / steps of
    // it), each cell tested against the monsters there then with the spark's collision radius (Spark's Projectiles row:
    // 1) before it is entered.
    private void SparkFlyCells(SpellCast c, SpellPayload part, Poe2SparkPath.Flight flight, double clearSeconds, bool pierce, double now)
    {
        int radius = ProjectileCollisionRadius(c.Def);
        var struck = new Dictionary<int, long>();   // monster → the hit-list window it was struck in
        double end = flight.End;
        var stop = flight.Legs.Count > 0 ? flight.Legs[0].From : default;
        bool stopped = false;
        foreach (var leg in flight.Legs)
        {
            var cells = Poe2Projectiles.LineCells(leg.From, leg.To);
            double per = cells.Count > 0 ? (leg.End - leg.Start) / cells.Count : 0;
            for (int k = 0; k < cells.Count; k++)
            {
                double t = leg.Start + (k + 1) * per;
                if (t > flight.End) { stopped = true; break; }
                var cell = cells[k];
                long window = double.IsInfinity(clearSeconds) ? 0 : (long)(t / clearSeconds);
                double at = now + t;
                int? hit = null;
                for (int i = 0; i < _monsters.Count && hit is null; i++)
                {
                    if (!MonsterAlive(i) || (struck.TryGetValue(i, out long w) && w == window)) continue;
                    if (ProjectileTouches(i, cell, radius, at)) hit = i;
                }
                if (hit is int monster)
                {
                    struck[monster] = window;
                    Provoke(monster);
                    (double X, double Y) point = (stop.X, stop.Y);
                    Schedule(at, x => SpellHit(c, part, monster, point, x, projectile: true));
                    if (!pierce) { end = t; stopped = true; break; }
                }
                stop = cell;
            }
            if (stopped) break;
        }
        if (c.Def.Explosion is not { } explosion) return;
        var damage = explosion.Hit.Count > 0 ? explosion : part;
        double blast = SpellRadius(explosion.Radius, c);
        var where = stop;
        Schedule(now + end, x => SpellHitArea(c, damage, where, blast, x, projectile: true));
    }

    // ---- areas, chains, cones ----

    // Every live monster within `radius` cells of `centre` takes the part's hit (a projectile's explosion: bound to the
    // projectile's action, as its strike).
    private IEnumerable<byte[]> SpellHitArea(SpellCast c, SpellPayload part, (int X, int Y) centre, double radius, double now,
        bool projectile = false)
    {
        var sent = new List<byte[]>();
        for (int i = 0; i < _monsters.Count; i++)
            if (MonsterAlive(i) && Distance(MonsterCell(i, now), centre) <= radius) sent.AddRange(SpellHit(c, part, i, (centre.X, centre.Y), now, projectile));
        return sent;
    }

    // Arc: the monster aimed at or picked (SpellPick), then `chains` jumps, each to the nearest monster not struck yet
    // within the chain distance of the last.
    private IEnumerable<byte[]> SpellChain(SpellCast c, SpellPayload part, (int X, int Y) from, int? first, int chains, double now)
    {
        if (first is not int current) return [];
        var sent = new List<byte[]>();
        var struck = new HashSet<int> { current };
        double reach = c.Def.First.Stat("arc_chain_distance") is int d and > 0 ? d * CellsPerRadiusUnit : DefaultChainCells;
        (double X, double Y) origin = (from.X, from.Y);
        for (int k = 0; ; k++)
        {
            sent.AddRange(SpellHit(c, part, current, origin, now));
            if (k >= chains) break;
            var at = MonsterCell(current, now);
            if (SpellNearest(at, reach, struck, now) is not int next) break;
            origin = (at.X, at.Y);
            struck.Add(current = next);
        }
        return sent;
    }

    private int? SpellNearest((int X, int Y) at, double within, HashSet<int> except, double now)
    {
        int? best = null; double bestD = double.MaxValue;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (!MonsterAlive(i) || except.Contains(i)) continue;
            double d = Distance(MonsterCell(i, now), at);
            if (d <= within && d < bestD) (best, bestD) = (i, d);
        }
        return best;
    }

    // Incinerate: the monsters in a cone in front of the player (incinerate_cone_angle each side of the aim, the radius
    // long) take the hit and burn (the part's damage over time) while they stay in it.
    private IEnumerable<byte[]> SpellCone(SpellCast c, SpellPayload part, (int X, int Y) from, double now)
    {
        double radius = SpellRadius(part.Radius > 0 ? part.Radius : 30, c);
        double half = Math.Max(15, c.Def.First.Stat("incinerate_cone_angle") is > 0 and var cone ? cone
            : c.Def.First.Stat("active_skill_cone_angle") is > 0 and var whole ? whole / 2.0 : 30);
        var aim = _spellChannel?.Cast.SkillId == c.SkillId && _heldCast is { } held ? held.Aim : c.Aim;
        var sent = new List<byte[]>();
        foreach (int i in MonstersInCone((from.X, from.Y), (aim.X, aim.Y), radius, half, now))
        {
            sent.AddRange(SpellHit(c, part, i, (from.X, from.Y), now));
            foreach (var (type, perSecond) in part.Dot) sent.AddRange(SpellAddDot(i, $"{c.SkillId}:{type}", type, SpellDotRate(c, part, type, perSecond), now + 1, now));
        }
        return sent;
    }

    // ---- ground effects, storms, orbs ----

    // A ground effect: a segment (a wall across the aim, Flame Wall) or a circle, burning the monsters in it.
    private sealed record SpellGround((double X, double Y) A, (double X, double Y) B, double Radius,
        IReadOnlyList<(Poe2DamageType Type, double PerSecond)> Dot, double Until, string Key);

    private readonly List<SpellGround> _spellGrounds = [];

    /// <summary>Spell ground effects burning now (tests).</summary>
    public int SpellGroundEffects { get { lock (_lock) return _spellGrounds.Count; } }

    // Flame Wall: a wall of wall_maximum_length across the aim, the aim (at least console_cast_on_self_custom_range) away;
    // its hit on the monsters in it, then its burn for its duration.
    private IEnumerable<byte[]> SpellWall(SpellCast c, (int X, int Y) from, double now)
    {
        var def = c.Def;
        var main = def.Main!;
        double length = Math.Sqrt((double)c.Aim.X * c.Aim.X + (double)c.Aim.Y * c.Aim.Y);
        (double X, double Y) dir = length == 0 ? (1, 0) : (c.Aim.X / length, c.Aim.Y / length);
        double distance = Math.Clamp(length, def.First.Stat("console_cast_on_self_custom_range", 15) * CellsPerRadiusUnit, Poe2Spells.DefaultRange);
        (double X, double Y) centre = (from.X + dir.X * distance, from.Y + dir.Y * distance);
        double half = main.Stat("wall_maximum_length", 50) * CellsPerRadiusUnit * c.Area / 2;
        (double X, double Y) a = (centre.X - dir.Y * half, centre.Y + dir.X * half), b = (centre.X + dir.Y * half, centre.Y - dir.X * half);
        double width = 2 + SpellSlack;
        var sent = new List<byte[]>();
        if (main.Hit.Count > 0)
            foreach (int i in MonstersOnSegment(a, b, width, now)) sent.AddRange(SpellHit(c, main, i, centre, now));
        var dot = (def.DotPart ?? main).Dot.Select(d => (d.Type, d.PerSecond * c.More)).ToList();
        int ms = main.DurationMs > 0 ? main.DurationMs : def.First.DurationMs;
        if (dot.Count > 0 && ms > 0)
            SpellAddGround(new(a, b, width, dot, now + ms / 1000.0, $"ground:{c.SkillId}"), def.First.Stat("number_of_allowed_firewalls", 3), now);
        return sent;
    }

    // A new ground effect; the oldest of the same skill goes past the skill's limit.
    private void SpellAddGround(SpellGround g, int limit, double now)
    {
        var same = _spellGrounds.Where(x => x.Key == g.Key).ToList();
        while (same.Count >= Math.Max(1, limit)) { _spellGrounds.Remove(same[0]); same.RemoveAt(0); }
        _spellGrounds.Add(g);
        SpellWakeTick(now);
    }

    private static double SpellSegmentDistance((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
        double t = l2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2, 0, 1);
        double x = a.X + dx * t - p.X, y = a.Y + dy * t - p.Y;
        return Math.Sqrt(x * x + y * y);
    }

    // A storm at `centre` for its duration: a bolt every interval at a random monster in the storm (else at random in
    // it), hitting round where it falls (after firestorm_fall_time_ms). The storm is the larger radius, a bolt the
    // smaller.
    private void SpellStorm(SpellCast c, (int X, int Y) centre, double now)
    {
        var p = c.Def.First;
        int r1 = p.Radius, r2 = p.SecondaryRadius;
        double storm = SpellRadius(Math.Max(r1, r2), c), bolt = SpellRadius(r2 > 0 && r1 > 0 ? Math.Min(r1, r2) : 8, c);
        int interval = p.Stat("lightning_storm_hit_frequency_ms") is int f and > 0 ? f
            : p.Stat("fire_storm_fireball_delay_ms") is int g and > 0 ? g : p.Stat("rain_hit_delay_ms", 250);
        int fall = p.Stat("firestorm_fall_time_ms");
        double until = now + Math.Max(1000, p.DurationMs) / 1000.0;
        var main = c.Def.Main!;
        for (double t = now + interval / 1000.0; t <= until; t += interval / 1000.0)
            Schedule(t + fall / 1000.0, at =>
            {
                var inside = Enumerable.Range(0, _monsters.Count).Where(i => MonsterAlive(i) && Distance(MonsterCell(i, at), centre) <= storm).ToList();
                (int X, int Y) spot = inside.Count > 0 ? MonsterCell(inside[_random.Next(inside.Count)], at)
                    : (centre.X + _random.Next(-(int)storm, (int)storm + 1) / 2, centre.Y + _random.Next(-(int)storm, (int)storm + 1) / 2);
                return SpellHitArea(c, main, spot, bolt, at);
            });
    }

    // An orb at `centre` for its duration: Orb of Storms strikes the nearest monster in its radius with a chaining bolt
    // every orb_of_storms_base_bolt_frequency_ms (at most orb_of_storms_maximum_number_of_hits); Solar Orb pulses round
    // itself every solar_orb_base_pulse_frequency_ms.
    private void SpellOrb(SpellCast c, (int X, int Y) centre, double now)
    {
        var p = c.Def.First;
        var main = c.Def.Main!;
        int interval = p.Stat("orb_of_storms_base_bolt_frequency_ms") is int a and > 0 ? a : p.Stat("solar_orb_base_pulse_frequency_ms", 1000);
        int hits = p.Stat("orb_of_storms_maximum_number_of_hits", int.MaxValue);
        double until = now + Math.Max(1000, p.DurationMs) / 1000.0, radius = SpellRadius(p.Radius, c);
        int k = 0;
        for (double t = now + Math.Min(interval, 1000) / 1000.0; t <= until && k < hits; t += interval / 1000.0, k++)
            Schedule(t, at => main.Chains > 0
                ? SpellNearest(centre, radius, [], at) is int first ? SpellChain(c, main, centre, first, main.Chains, at) : []
                : SpellHitArea(c, main, centre, radius, at));
    }

    // ---- damage over time debuffs: Contagion, Essence Drain, ignite, the ground ----

    private sealed class SpellDot
    {
        public required int Monster;
        public required string Key;
        public Poe2DamageType Type;
        public double PerSecond, Until, Due;
        public double Since;        // its damage is dealt up to here
        public double Seconds;      // its full duration: what a Contagion's spread starts it again with
        public bool Mitigated;      // the monster's defences are in PerSecond already (AttackAilments)
        public CombatMeasurementPoe2.Link? Trace;
        public SpellCast? Spreads;  // Contagion's cast
        public int Spread;          // how often this Contagion has spread already
    }

    private readonly List<SpellDot> _spellDots = [];

    /// <summary>The spells' damage over time on the i-th monster now, per second (tests).</summary>
    public double MonsterSpellDot(int i) { lock (_lock) return _spellDots.Where(d => d.Monster == i).Sum(d => d.PerSecond); }

    // A damage over time on a monster: one of a key at a time (PoE: the same skill's debuff does not stack), the stronger
    // kept, the duration refreshed; its buff when it has one (contagion), with the buff's implementation data.
    private IEnumerable<byte[]> SpellAddDot(int monster, string key, Poe2DamageType type, double perSecond, double until, double now,
        string? buff = null, SpellCast? spreads = null, IReadOnlyList<uint>? data = null, int spread = 0,
        double? since = null)
    {
        var dot = _spellDots.FirstOrDefault(d => d.Monster == monster && d.Key == key);
        var previous = dot?.Trace;
        double oldRate = dot?.PerSecond ?? 0;
        if (dot is null) _spellDots.Add(dot = new SpellDot { Monster = monster, Key = key, Type = type, Since = since ?? now });
        if (perSecond > dot.PerSecond) dot.Mitigated = _dotsMitigated;
        dot.PerSecond = Math.Max(dot.PerSecond, perSecond);
        dot.Until = Math.Max(dot.Until, until);
        dot.Seconds = Math.Max(dot.Seconds, until - now);
        dot.Spreads ??= spreads;
        dot.Spread = Math.Max(dot.Spread, spread);
        var application = measure?.Emit("dot_apply", now, null, MonsterId(monster), new { key, candidate_rate = perSecond, prior_rate = oldRate,
            rate = dot.PerSecond, until = dot.Until, previous = previous?.Id, mode = previous is null ? "new" : "refresh" });
        if (previous is null || perSecond > oldRate) dot.Trace = application;
        SpellWakeTick(now);
        WakeLifeDrain(now);
        return buff is null ? [] : ApplyBuff(MonsterId(monster), buff, dot.Until - now, now, spreads?.SkillId ?? 0, data: data);
    }

    // The keys of the damage over time of ground effects and of poisons (InstanceSessionPoe2.AttackEffects.cs).
    private const string GroundDotKey = "ground:", PoisonDotKey = "poison:";

    // A spell's damage over time per second with the supports' and the player's modifiers. Spell damage counts only for a
    // part with spell_damage_modifiers_apply_to_skill_dot (Contagion, Essence Drain's debuff), as the gems' text says.
    private double SpellDotRate(SpellCast c, SpellPayload part, Poe2DamageType type, double perSecond) => perSecond * c.More
        * (c.Cast.Gem is not null && part.Has("spell_damage_modifiers_apply_to_skill_dot") ? GearSpellMore : 1)
        * Math.Max(0, 100 + DotIncrease(type, part.Has("spell_damage_modifiers_apply_to_skill_dot"))) / 100.0;

    // The skill's duration with its supports'.
    private static double SpellSeconds(SpellCast c, int ms) => ms / 1000.0 * ModifiersOf(c.Cast).DurationMultiplier;

    // Contagion's description: "Afflict a single enemy ... If the enemy dies while affected by Contagion, it spreads itself,
    // Curses, and other Chaos damage over time Debuffs on the target to nearby enemies." The monster clicked or
    // picked at the use (SpellPickAtStart); once that one is dead, or with none then, the nearest to the aim within the skill's
    // radius (and contagion_number_of_additional_targets more).
    private IEnumerable<byte[]> SpellContagion(SpellCast c, SpellPayload part, (int X, int Y) centre, double radius, double now)
    {
        var sent = new List<byte[]>();
        var near = Enumerable.Range(0, _monsters.Count)
            .Where(i => MonsterAlive(i) && !BossUntargetable(i, now) && (i == c.Target || Distance(MonsterCell(i, now), centre) <= radius))
            .OrderBy(i => i == c.Target ? -1 : Distance(MonsterCell(i, now), centre))
            .Take(1 + Math.Max(0, c.Def.First.Stat("contagion_number_of_additional_targets"))).ToList();
        foreach (int i in near)
        {
            Provoke(i);
            if (part.Hit.Count > 0) sent.AddRange(SpellHit(c, part, i, (centre.X, centre.Y), now));
            if (!MonsterAlive(i)) continue;
            sent.AddRange(SpellInfect(c, i, now));
            if (Poe2Build.Is101) sent.Add(InstanceContagionPoe2.Apply(MonsterId(i)));
        }
        return sent;
    }

    /// <summary>What a Contagion that has spread <paramref name="times"/> times multiplies its damage by: "Debuff deals
    /// 100% more Damage for each time it has spread, up to 300%" (contagion_spread_magnitude_+%_final and
    /// contagion_maximum_spread_magnitude_+%_final).</summary>
    public static double ContagionSpreadMore(SpellPayload part, int times)
    {
        int each = part.Stat("contagion_spread_magnitude_+%_final"), most = part.Stat("contagion_maximum_spread_magnitude_+%_final");
        int more = each * Math.Max(0, times);
        return 1 + (most > 0 ? Math.Min(most, more) : more) / 100.0;
    }

    // Contagion on a monster, spread `times` times so far.
    private IEnumerable<byte[]> SpellInfect(SpellCast c, int i, double now, int times = 0)
    {
        var part = c.Def.Main!;
        double end = now + SpellSeconds(c, part.DurationMs > 0 ? part.DurationMs : c.Def.First.DurationMs);
        var sent = new List<byte[]>();
        var data = ContagionDebuffVisual ? ContagionDebuffData(c) : null;
        foreach (var (type, perSecond) in part.Dot)
            sent.AddRange(SpellAddDot(i, $"{c.SkillId}:{type}", type, SpellDotRate(c, part, type, perSecond) * ContagionSpreadMore(c.Def.First, times),
                end, now, "contagion", c, data, times));
        return sent;
    }

    /// <summary>Sends the contagion debuff (BuffDefinitions 499, Implementation ContagionDebuff) to the client with its
    /// implementation data (<see cref="ContagionDebuffData"/>). Off (the default) the debuff is the server's only and the
    /// client shows none (Game_POE2_CONTAGION_DEBUFF=1; PORTING-POE2.md "Contagion crash", to check live).</summary>
    public bool ContagionDebuffVisual { get; set; }

    /// <summary>MiscAnimated ContagionSpread (row 716, contagion_sml.ao): its HASH32 on build 26744644, the key the
    /// ContagionDebuff object looks its death effect up by (0x1418af930 → 0x1423f5da0).</summary>
    public const uint ContagionSpreadHash = 4263802907;

    /// <summary>
    /// The 8 u32s ContagionDebuff's object reads from 0x1eb's trailing list (buff +0xa0; scripts/re/poe2/buff_impls.py):
    /// [0] the distance (grid cells round the dead monster) of the client's own spread query (0x142019890 →
    /// 0x14201a770): the skill's area radius; [2] kept at +0x1c (no reader found): 0; [4] kept at +0x18: when not 0 the
    /// object also listens to the Actor (+0x648) and 0x1420197d0 fires it under that value: 0, so only the death fires
    /// it (the Life listener 0x142019780); [5] the MiscAnimated HASH32 spawned on the corpse (0x141f20470):
    /// ContagionSpread; [7] a MiscEffectPacks row, read only when [5] is InvisibleMiscAnimated: 0. [1], [3] and [6]
    /// are not read.
    /// </summary>
    internal static uint[] ContagionDebuffData(int radiusUnits, double area)
    {
        uint radius = (uint)Math.Max(0, Math.Round(radiusUnits * area));
        return Poe2Build.Is101 ? [radius, 0, 0, 0, 0, InvisibleMiscAnimatedHash, 0, ContagionDeathPack]
            : [radius, 0, 0, 0, 0, ContagionSpreadHash, 0, 0];
    }

    /// <summary>1.0.1's own art for the death: MiscAnimated's ContagionSpread is PoE1's purple circle on the ground, PoE2's is the
    /// effect pack ContagionDeath (MiscEffectPacks row 800: contagionAfflictedDeath.epk, the wisps and the rot left on the
    /// corpse), which the debuff plays on the dead monster when [5] is InvisibleMiscAnimated (0x141b37420).</summary>
    public const uint InvisibleMiscAnimatedHash = 1961802202, ContagionDeathPack = 800;

    private static uint[] ContagionDebuffData(SpellCast c) => ContagionDebuffData(c.Def.First.Radius, c.Area);

    // The bombs (Living Bomb) and the periodic work: damage over time and ground effects every DotTickSeconds, while any
    // is there (a scheduled entry of the engine; no tick of its own).
    private bool _spellTicking;

    private void SpellWakeTick(double now)
    {
        if (_spellTicking) return;
        _spellTicking = true;
        Schedule(now + DotTickSeconds, SpellDotTick);
    }

    private IEnumerable<byte[]> SpellDotTick(double now)
    {
        using var globalTick = measure?.Enter(null);
        var sent = new List<byte[]>();
        double dt = DotTickSeconds;
        foreach (var g in _spellGrounds.ToList())
        {
            if (now >= g.Until) { _spellGrounds.Remove(g); continue; }
            for (int i = 0; i < _monsters.Count; i++)
                if (MonsterAlive(i) && SpellSegmentDistance(MonsterPosition(i, now), g.A, g.B) <= g.Radius)
                    foreach (var (type, perSecond) in g.Dot) sent.AddRange(SpellAddDot(i, $"{g.Key}:{type}", type, perSecond, now + dt, now, since: now - dt));     // it stood in it since the last tick
        }
        var accrued = new Dictionary<int, double>();
        var contributors = measure is null ? null : new Dictionary<int, List<long>>();
        foreach (var d in _spellDots.ToList())
        {
            if (!MonsterAlive(d.Monster))
            {
                ContagionDeath(d.Monster, now);     // a death DamageMonster did not see
                using var ended = measure?.Enter(measure.Emit("dot_end", now, null, MonsterId(d.Monster), new { d.Key, reason = "death" }, parent: d.Trace));
                _spellDots.Remove(d);
                continue;
            }
            // The monster's resistance to the type, on the exact amount: whole points lose it at a few damage a second.
            d.Due += d.PerSecond * Math.Max(0, Math.Min(now, d.Until) - d.Since) * (d.Mitigated ? 1 : DotTaken(d.Monster, d.Type, now)) * DotFactor(d.Monster, now);
            d.Since = now;
            d.Due = WithDotRest(d);
            if (d.Due >= 1)
            {
                accrued[d.Monster] = accrued.GetValueOrDefault(d.Monster) + Math.Floor(d.Due);
                var component = measure?.Emit("dot_tick", now, null, MonsterId(d.Monster), new { key = d.Key, rate = d.PerSecond,
                    whole = (int)Math.Floor(d.Due), fraction = d.Due - Math.Floor(d.Due) }, parent: d.Trace);
                if (component is not null && contributors is not null)
                {
                    if (!contributors.TryGetValue(d.Monster, out var ids)) contributors[d.Monster] = ids = [];
                    ids.Add(component.Id);
                }
                d.Due -= Math.Floor(d.Due);
            }
            if (now >= d.Until)
            {
                measure?.Emit("dot_end", now, null, MonsterId(d.Monster), new { d.Key, reason = "expired", remainder = d.Due }, parent: d.Trace);
                KeepDotRest(d);
                _spellDots.Remove(d);
            }
        }
        foreach (var (i, damage) in accrued)
        {
            if (!MonsterAlive(i)) continue;
            using var combined = measure?.Enter(measure.Emit("dot_application", now, null, MonsterId(i),
                new { contributors = contributors?.GetValueOrDefault(i)?.ToArray(), amount = (int)damage }));
            _dotDamage = true;
            try { sent.AddRange(DamageMonster(i, (int)damage, now, mitigated: true)); }     // a death spreads a Contagion (OnMonsterKilled)
            finally { _dotDamage = false; }
        }
        sent.AddRange(SpellBombTick(now));
        _spellTicking = false;
        WakeLifeDrain(now);
        if (_spellDots.Count > 0 || _spellGrounds.Count > 0 || _spellBombs.Count > 0) SpellWakeTick(now);
        return sent;
    }

    // DamageMonster is dealing damage over time: no hit, so no stun and no warcry's empowerment.
    private bool _dotDamage;

    // The share of a damage over time of a type the i-th monster takes: its resistance and curses, without the player's
    // penetration (hits only).
    private double DotTaken(int i, Poe2DamageType type, double now) => CombatRules ? RulesTaken(i, type, now, byPlayer: false)
        : MonsterTakenMore(i, (Poe2SkillKinds.Element)(1 << (int)type), now);

    // The corpses of monsters that died of or with Contagion: a minion raised from one applies it with its hits.
    private readonly Dictionary<int, SpellCast> _contagionCorpses = [];

    // A monster died. With Contagion on it, the Contagion (once more spread), the other chaos damage over time debuffs and
    // the curses go to every monster within the radius, each poison to skill_spreads_each_poison_X_times... of them. The
    // damage over time starts its full duration again: the gem's text before 1.0 said it and "all other Chaos damage over time
    // debuffs spread to nearby enemies and refresh their durations", today's text says neither (PoE1's are "not reset"; not
    // checked on a live 1.0.1). Curses keep the time they had left: no rule found.
    private void ContagionDeath(int dead, double now)
    {
        if (_spellDots.FirstOrDefault(d => d.Monster == dead && d.Spreads is not null && d.Until > now)?.Spreads is not { } c) return;
        var dots = _spellDots.Where(d => d.Monster == dead && d.Type == Poe2DamageType.Chaos && d.Until > now
            && !d.Key.StartsWith(GroundDotKey, StringComparison.Ordinal)).ToList();
        var curses = DebuffsOn(dead, now).Where(d => d.Kind == Poe2SkillKinds.Kind.Curse).ToList();
        foreach (var d in _spellDots.Where(d => d.Monster == dead).ToList())
        {
            measure?.Emit("dot_end", now, null, MonsterId(dead), new { d.Key, reason = "death_spread" }, parent: d.Trace);
            _spellDots.Remove(d);
        }
        _contagionCorpses[dead] = c;
        var at = MonsterCell(dead, now);
        Schedule(now, t => ContagionSpread(c, dead, at, dots, curses, t));
    }

    private IEnumerable<byte[]> ContagionSpread(SpellCast c, int dead, (int X, int Y) at, List<SpellDot> dots, List<Debuff> curses, double now)
    {
        double radius = SpellRadius(c.Def.First.Radius, c);
        var near = Enumerable.Range(0, _monsters.Count).Where(i => i != dead && MonsterAlive(i) && !BossUntargetable(i, now))
            .Select(i => (I: i, D: Distance(MonsterCell(i, now), at))).Where(x => x.D <= radius).OrderBy(x => x.D).Select(x => x.I).ToList();
        int poisons = Math.Max(1, c.Def.First.Stat("skill_spreads_each_poison_X_times_across_available_targets_when_spreading_poisons"));
        var sent = new List<byte[]>();
        for (int n = 0; n < near.Count; n++)
        {
            int i = near[n];
            foreach (var d in dots)
            {
                if (d.Spreads is { } own) sent.AddRange(SpellInfect(own, i, now, d.Spread + 1));
                else if (!d.Key.StartsWith(PoisonDotKey, StringComparison.Ordinal)) sent.AddRange(SpreadDot(d, i, null, now));
                else if (n < poisons) sent.AddRange(SpreadDot(d, i, "poison", now));
            }
            foreach (var curse in curses) sent.AddRange(LandCurse(i, curse, now));
            if (!Poe2Build.Is101) continue;       // the wisps' messages are known for 1.0.1 only
            sent.Add(InstanceContagionPoe2.Source(MonsterId(i), MonsterId(dead)));      // first: the particles read it as they start
            sent.Add(InstanceContagionPoe2.Play(MonsterId(i)));
        }
        return sent;
    }

    private IEnumerable<byte[]> SpreadDot(SpellDot d, int i, string? buff, double now)
    {
        bool outer = _dotsMitigated;
        _dotsMitigated = d.Mitigated;
        try { return SpellAddDot(i, d.Key, d.Type, d.PerSecond, now + d.Seconds, now, buff); }
        finally { _dotsMitigated = outer; }
    }

    // ---- Living Bomb, Lightning Warp ----

    private sealed record SpellBomb(int Monster, SpellCast Cast, double Until, CombatMeasurementPoe2.Link? Trace);

    private readonly List<SpellBomb> _spellBombs = [];

    // The bomb goes into the monster aimed at or picked (SpellPick); as many at a time as
    // living_bomb_base_number_of_bombs_allowed (the oldest goes).
    private IEnumerable<byte[]> SpellPlantBomb(SpellCast c, double now)
    {
        int? monster = SpellPick(c, now);
        if (monster is not int m) return [];
        int limit = Math.Max(1, c.Def.First.Stat("living_bomb_base_number_of_bombs_allowed", 1));
        while (_spellBombs.Count(b => b.Cast.SkillId == c.SkillId) >= limit) _spellBombs.Remove(_spellBombs.First(b => b.Cast.SkillId == c.SkillId));
        Provoke(m);
        _spellBombs.Add(new(m, c, now + Math.Max(1000, c.Def.First.DurationMs) / 1000.0,
            measure?.Emit("plant_bomb", now, PlayerId, MonsterId(m), new { limit }, c.SkillId)));
        SpellWakeTick(now);
        return [];
    }

    // A bomb explodes round its monster when its duration ends or the monster dies (PoE2's damage threshold, 200 % of the
    // ailment threshold, is not modelled: a kill is the usual way).
    private IEnumerable<byte[]> SpellBombTick(double now)
    {
        var sent = new List<byte[]>();
        foreach (var b in _spellBombs.ToList())
        {
            if (now < b.Until && MonsterAlive(b.Monster)) continue;
            _spellBombs.Remove(b);
            using var trigger = measure?.Enter(measure.Emit("trigger", now, PlayerId, MonsterId(b.Monster),
                new { reason = now >= b.Until ? "timer_due" : "target_dead" }, b.Cast.SkillId, parent: b.Trace));
            sent.AddRange(SpellHitArea(b.Cast, b.Cast.Def.Main!, MonsterCell(b.Monster, now), SpellRadius(b.Cast.Def.First.Radius, b.Cast), now));
        }
        return sent;
    }

    // Lightning Warp: an explosion round the monster aimed at or picked (SpellPick), else at the aim. PoE2 teleports the
    // player into a target under the cull threshold; the server does not move the player (the client's own move is not known).
    private IEnumerable<byte[]> SpellWarp(SpellCast c, SpellPayload part, (int X, int Y) at, double radius, double now)
    {
        int? monster = SpellPick(c, now);
        return SpellHitArea(c, part, monster is int m ? MonsterCell(m, now) : at, radius, now);
    }

    // ---- the hit ----

    /// <summary>The action hit flags of a spell hit: damage dealt (0x4000), a spell (0x0080) and bit 1 &lt;&lt; type per
    /// damage type (physical 0x01, fire 0x02, cold 0x04, lightning 0x08, chaos 0x10: Chaos Bolt's 0x4090 of wave 26 and
    /// the melee hits' physical bit 0x01 fit it; not seen live for the others).</summary>
    public static ushort SpellHitFlags(IEnumerable<Poe2DamageType> types) =>
        (ushort)(0x4080 | types.Aggregate(0, (f, t) => f | 1 << (int)t));

    // One spell hit on the i-th monster: each element rolled and scaled, the engine's hit (0x1cd with the elements'
    // flags, 0x1cf, the death), the cull, the ailments, and the spell's damage over time on it (Essence Drain). A
    // projectile's hit names the cast's detached clone, the action that owns the client's projectile
    // (InstanceSkillsPoe2.ProjectileHit).
    private IEnumerable<byte[]> SpellHit(SpellCast c, SpellPayload part, int i, (double X, double Y) from, double now,
        bool projectile = false)
    {
        if (!MonsterAlive(i) || part.Hit.Count == 0) return [];
        using var impact = measure?.Enter(measure.Emit("spell_impact", now, PlayerId, MonsterId(i), new { more = c.More }, c.SkillId));
        var rolled = part.Hit.Select(h =>
        {
            int raw = Roll((h.Minimum, h.Maximum));
            int amount = (int)Math.Round(raw * c.More, MidpointRounding.AwayFromZero);
            measure?.Emit("damage_roll", now, PlayerId, MonsterId(i), new { type = h.Type.ToString(), h.Minimum, h.Maximum, raw, amount, more = c.More }, c.SkillId);
            return (h.Type, Amount: amount);
        }).ToList();
        var sent = new List<byte[]>(HitMonster(c.Cast, i, Math.Max(1, rolled.Sum(r => r.Amount)), now,
            flags: SpellHitFlags(part.Hit.Select(h => h.Type).Distinct()), projectile: projectile));
        if (MonsterAlive(i) && (part.Has("kill_enemy_on_hit_if_under_10%_life") || part.Has("spells_have_culling_strike")
            || c.Def.First.Has("kill_enemy_on_hit_if_under_10%_life") || c.Def.First.Has("spells_have_culling_strike"))
            && _monsterLife[i] * 10 <= SpellMaximumLife(i))
            sent.AddRange(DamageMonster(i, _monsterLife[i], now, kill: true));
        if (MonsterAlive(i)) sent.AddRange(SpellApplyAilments(c, part, i, rolled, now));
        if (part == c.Def.Main && c.Def.Kind == SpellKind.Projectile && c.Def.DotPart is { } dotPart && dotPart != part && MonsterAlive(i))
            foreach (var (type, perSecond) in dotPart.Dot)
                sent.AddRange(SpellAddDot(i, $"{c.SkillId}:{type}", type, SpellDotRate(c, dotPart, type, perSecond),
                    now + SpellSeconds(c, Math.Max(1000, dotPart.DurationMs)), now));
        return sent;
    }

    private int SpellMaximumLife(int i) => Math.Max(1, (int)_monsters[i].Object.Life);
}

/// <summary>The keys of K1's spells in the skill registry (their own type: a static field of the session would not be set
/// yet when the registry is built in the session's type initializer).</summary>
public static class Poe2SpellKeys
{
    /// <summary>The spells K1 plays, by GrantedEffects Id: the skill gems' and the weapons' own (staves, wands; Chaos
    /// Bolt stays on its live-tested path of wave 26).</summary>
    public static readonly IReadOnlyList<string> All =
    [
        // Skill gems (tier 1 to 13).
        "SparkPlayer", "IceNovaPlayer", "FrostBombPlayer", "FlameWallPlayer", "ContagionPlayer", "VolcanoPlayer", "EntanglePlayer",
        "BoneCagePlayer", "EssenceDrainPlayer", "FireballPlayer", "FrostDartsPlayer", "LivingBombPlayer", "OrbOfStormsPlayer",
        "ArcPlayer", "BonestormPlayer", "EmberFusilladePlayer", "FrostboltPlayer", "SnapPlayer", "ThunderstormPlayer",
        "DetonateDeadPlayer", "ProfaneRitualPlayer", "FrostWallPlayer", "IncineratePlayer", "LightningWarpPlayer",
        "ThrashingVinesPlayer", "BallLightningPlayer", "CometPlayer", "FirestormPlayer", "HexblastPlayer", "TornadoPlayer",
        "EyeOfWinterPlayer", "FlameblastPlayer", "LightningConduitPlayer",
        // The weapons' own spells (ItemInherentSkills) and the other player spells of gems.json.
        "FireboltPlayer", "FreezingShardsPlayer", "LightningBoltPlayer", "SolarOrbPlayer", "ReapPlayer", "SoulrendPlayer",
        "EnervatingNovaPlayer", "BoneBlastPlayer", "PowerSiphonPlayer", "VolatileDeadPlayer", "CorpseCloudPlayer",
        "ExsanguinatePlayer", "CoilingBoltsPlayer", "IcestormPlayer", "FrostflameNovaPlayer", "MomentOfVulnerabilityPlayer",
        "GrimPillarsPlayer", "BitterDeadPlayer", "DetonateLivingPlayer", "VileDisruptionPlayer", "HisWinnowingFlamePlayer",
        "HisFoulEmergencePlayer", "ScatteringCalamityPlayer",
    ];

    /// <summary>The channelled spells: one action for the whole hold (the engine's echo off, the first use sends it).</summary>
    public static readonly IReadOnlySet<string> Channels = new HashSet<string> { "IncineratePlayer", "FlameblastPlayer" };
}
