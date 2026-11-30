using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 bosses from Act 4 on (PORTING-POE2.md, wave 78): Act 4, the three interludes, the Trial of the Sekhemas and
/// the Trial of Chaos, the map bosses and the pinnacle / league bosses, from data/poe2/bosses-late.json
/// (scripts/re/poe2/bosses_late.py). Socket-free: the numbers and the move list the session's boss framework plays.
/// </summary>
public static class Poe2BossesLate
{
    public const string DefaultPath = "data/poe2/bosses-late.json";

    /// <summary>GameConstants SkillDamageBaseEffectiveness: a monster spell's base at level 1.</summary>
    public const double SkillDamageBaseEffectiveness = 3.885209;

    /// <summary>What the base grows by per level for a stat set with an incremental effectiveness (0.0175 on nearly every
    /// boss skill), and for one without (0). The client's GameConstants row for it reads 0 (the value is stripped); these
    /// are fits to poe2db's resolved numbers: Yama the White L47, the Arbiter of Ash L68 and L74 (within 0.3 %), and the
    /// Arbiter's pulsing-ball explosion at L68 and L74 for the flat one.</summary>
    public const double ScaledPerLevel = 0.3885, FlatPerLevel = 0.2137;

    /// <summary>A damage over time's damage per minute per second of base: poe2db's per-second figures are the per-minute
    /// stat × the base / 3.6 (Yama's Soulrend 124.2 and eye blast 335.6).</summary>
    public const double DotDivisor = 3.6;

    /// <summary>The cast of a move whose clip the files do not give (GrantedEffects CastTime is 1000 for nearly all).</summary>
    public const int DefaultCastMs = 1000;

    /// <summary>The spell action distance before spell_maximum_action_distance_+% (as the monsters' shots, ours).</summary>
    public const int BaseSpellCells = Poe2Monsters.BaseShotCells;

    public sealed record Placement(string Area, string? Name, int Level, string Kind);

    public sealed record BossMod(string Id, Dictionary<string, int> Stats);

    /// <summary>One GrantedEffectStatSets entry of a skill: its effectiveness, its float damage (hit: [min, max] factor
    /// per type; dot: per minute per type), its shape stats, its more damage (GESSPL BaseMultiplier, 1/10000) and the
    /// varieties it summons.</summary>
    public sealed record StatSet(string Id, double BaseEffectiveness, double IncrementalEffectiveness,
        Dictionary<string, double[]>? Hit = null, Dictionary<string, double>? DotPerMinute = null,
        Dictionary<string, int>? Shape = null, int MoreDamagePermyriad = 0, string[]? Summons = null)
    {
        public int ShapeStat(string stat) => Shape is not null && Shape.TryGetValue(stat, out int v) ? v : 0;
    }

    /// <summary>A GrantedEffects entry of the boss: its ActiveSkills id, the clip its animation key plays, the clip's
    /// length and first gameplay event (ms), its cooldown and stored uses.</summary>
    public sealed record Skill(string Effect, int Row, [property: JsonPropertyName("skill")] string? ActiveSkill,
        string? Animation, string? Clip, int? ClipMs, int? HitMs, int CooldownMs, int Uses, StatSet[] Sets);

    public sealed record Line(string Id, string Text);

    public sealed record LineGroup(string Move, Line[] Lines);

    public sealed record Boss(string Id, int Row, string Name, Placement[] Areas, int LifeMultiplier = 100,
        int DamageMultiplier = 100, int ExperienceMultiplier = 100, int AttackMs = 0, int[]? AttackDistance = null,
        int Size = 0, int Speed = 0, int Poise = 0, double Crit = 0, bool BossBar = false, int DamageSpread = 20,
        string[]? Resistances = null, string? QuestFlag = null, BossMod[]? Mods = null, string[]? SharedStates = null,
        int? DropDelayMs = null, Skill[]? Skills = null, LineGroup[]? Lines = null)
    {
        public int MaxAttackCells => AttackDistance is { Length: > 1 } d ? d[1] : 0;
    }

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The bosses by MonsterVarieties Id, or an empty table without the file.</summary>
    public static IReadOnlyDictionary<string, Boss> Load(string path = DefaultPath) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : new Dictionary<string, Boss>();

    public static IReadOnlyDictionary<string, Boss> Parse(string json) =>
        (JsonSerializer.Deserialize<Boss[]>(json, JsonOptions) ?? []).ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);

    // ---- Numbers -------------------------------------------------------------------------------------------------

    /// <summary>The boss's life at a level before its rarity: DefaultMonsterStats life × LifeMultiplier (poe2db's
    /// figure: Yama L47 5526, the Arbiter L74 147,381). The session's unique rarity (MonsterUnique2, × 29) comes on top.</summary>
    public static long BaseLife(Boss b, Poe2Monsters.LevelStats level) => (long)Math.Round(level.Life * b.LifeMultiplier / 100.0);

    /// <summary>The boss's attack hit before its rarity (poe2db's "Damage": DefaultMonsterStats damage ×
    /// DamageMultiplier), spread ± DamageSpread.</summary>
    public static (int Min, int Max) AttackHit(Boss b, Poe2Monsters.LevelStats level, double more = 1)
    {
        double hit = level.Damage * b.DamageMultiplier / 100.0 * more, spread = b.DamageSpread / 100.0;
        int min = Math.Max(1, (int)Math.Round(hit * (1 - spread)));
        return (min, Math.Max(min, (int)Math.Round(hit * (1 + spread))));
    }

    /// <summary>A monster spell's base per point of float stat at a level: BaseEffectiveness × (3.885209 + c × (L − 1))
    /// × (1 + incremental)^(L − 1) (see <see cref="ScaledPerLevel"/>). No DamageMultiplier.</summary>
    public static double SpellBase(StatSet s, int level)
    {
        int l = Math.Max(1, level) - 1;
        double perLevel = s.IncrementalEffectiveness > 0 ? ScaledPerLevel : FlatPerLevel;
        return s.BaseEffectiveness * (SkillDamageBaseEffectiveness + perLevel * l) * Math.Pow(1 + s.IncrementalEffectiveness, l);
    }

    /// <summary>One damage type of a move at a level (before rarity and the server's damage scale).</summary>
    public sealed record Damage(string Type, double Min, double Max, double PerSecond);

    /// <summary>A stat set's spell hits and damage over time at a level.</summary>
    public static IReadOnlyList<Damage> SpellDamage(StatSet s, int level)
    {
        double basis = SpellBase(s, level), more = 1 + s.MoreDamagePermyriad / 10000.0;
        var types = (s.Hit?.Keys ?? Enumerable.Empty<string>()).Union(s.DotPerMinute?.Keys ?? Enumerable.Empty<string>());
        return [.. types.Select(t =>
        {
            double[]? hit = s.Hit is not null && s.Hit.TryGetValue(t, out var h) ? h : null;
            double dot = s.DotPerMinute is not null && s.DotPerMinute.TryGetValue(t, out var d) ? d : 0;
            return new Damage(t, hit is null ? 0 : hit[0] * basis * more, hit is null ? 0 : hit[^1] * basis * more,
                dot * basis / DotDivisor);
        })];
    }

    // ---- Moves ---------------------------------------------------------------------------------------------------

    public enum MoveKind { Melee, AreaAttack, AreaSpell, Projectile, Dodge, Summon, Stance, Action, Other }

    /// <summary>The kind of move a skill is, from its ActiveSkills id (and the summons its stat sets name).</summary>
    public static MoveKind KindOf(Skill s)
    {
        if (s.Sets.Any(x => x.Summons is { Length: > 0 })) return MoveKind.Summon;
        string a = s.ActiveSkill ?? "";
        bool Has(string part) => a.Contains(part, StringComparison.Ordinal);
        if (a is "melee" or "blade_flurry") return MoveKind.Melee;
        if (Has("dodge") || Has("dash") || Has("charge") || Has("teleport") || Has("warp") || a is "leap_slam"
            or "move_daemon" or "minotaur_burrow" or "walk_emerge" || s.Effect.StartsWith("DTT", StringComparison.Ordinal))
            return MoveKind.Dodge;
        if (Has("projectile") || Has("mortar") || Has("spark") || Has("ball_lightning") || Has("comet") || Has("glaive")
            || a is "monster_soulrend" or "fire_wake_spear" or "viper_napuatzi_lightning_spear") return MoveKind.Projectile;
        if (Has("summon")) return MoveKind.Summon;
        if (Has("stance") || a is "transform") return MoveKind.Stance;
        if (a.StartsWith("geometry_attack", StringComparison.Ordinal) || Has("slam") || a is "effect_driven_attack"
            or "execute_geal") return MoveKind.AreaAttack;
        if (a.StartsWith("geometry_", StringComparison.Ordinal) || Has("beam") || Has("laser") || Has("ground_effect")
            || Has("cone_waves") || Has("firestorm") || Has("detonate") || a is "effect_driven_spell" or "trigger_beam")
            return MoveKind.AreaSpell;
        if (a.StartsWith("empty_action", StringComparison.Ordinal) || a is "spawn_object" or "instant_spell") return MoveKind.Action;
        return MoveKind.Other;
    }

    /// <summary>A boss move at a level: when it lands (the telegraph: the clip's first gameplay event), how long the boss
    /// is busy (the clip), its range (cells), its area (cells; 0 = the default), its damage and adds.</summary>
    /// <param name="Selectable">The skill plays its own action (it has an animation key): the AI picks it. The others
    /// are hits the selectable moves trigger (no cooldown, no clip).</param>
    /// <param name="AttackMore">For an attack: × the boss's attack hit (BaseMultiplier and active_skill_damage_+%_final).</param>
    public sealed record Move(Skill Skill, MoveKind Kind, bool Selectable, int CooldownMs, int TelegraphMs, int ActionMs,
        int MaxCells, double RadiusCells, double AttackMore, bool IsSpell, IReadOnlyList<string> Summons,
        LineGroup? Lines)
    {
        public string Effect => Skill.Effect;
    }

    /// <summary>The radius of an area skill before its +% (cells), when the stat set does not give one: ours.</summary>
    public const double DefaultRadiusCells = 10;

    /// <summary>World units per cell of active_skill_base_area_of_effect_radius (PoE's 10 units per radius point,
    /// 23 / 10.87 per cell as the rest of the server).</summary>
    public const double RadiusUnitsPerCell = 10.87;

    public static IReadOnlyList<Move> Moves(Boss b)
    {
        var moves = new List<Move>();
        foreach (var s in b.Skills ?? [])
        {
            var kind = KindOf(s);
            var main = s.Sets.FirstOrDefault();
            int telegraph = s.HitMs is int h && h > 0 ? h : s.ClipMs is int c && c > 0 ? c / 2 : DefaultCastMs / 2;
            int action = Math.Max(telegraph, s.ClipMs is int c2 && c2 > 0 ? c2 : DefaultCastMs);
            int range = RangeCells(b, s, kind);
            double radius = main is null ? 0 : RadiusOf(main);
            double more = main is null ? 1 : (1 + main.MoreDamagePermyriad / 10000.0) *
                (1 + main.ShapeStat("active_skill_damage_+%_final") / 100.0);
            bool spell = s.Sets.Any(x => x.Hit is not null || x.DotPerMinute is not null);
            moves.Add(new Move(s, kind, s.Animation is not null, s.CooldownMs, telegraph, action, range, radius, more,
                spell, [.. s.Sets.SelectMany(x => x.Summons ?? []).Distinct()], LinesFor(b, s)));
        }
        return moves;
    }

    /// <summary>A move's spell damage at a level (its first stat set with float damage).</summary>
    public static IReadOnlyList<Damage> SpellAt(Move m, int level) =>
        m.Skill.Sets.FirstOrDefault(x => x.Hit is not null || x.DotPerMinute is not null) is { } s ? SpellDamage(s, level) : [];

    static double RadiusOf(StatSet s)
    {
        int units = s.ShapeStat("active_skill_base_area_of_effect_radius");
        double r = units > 0 ? units / RadiusUnitsPerCell : DefaultRadiusCells;
        return Math.Max(1, r * (1 + s.ShapeStat("active_skill_area_of_effect_radius_+%_final") / 100.0));
    }

    static int RangeCells(Boss b, Skill s, MoveKind kind)
    {
        var set = s.Sets.FirstOrDefault();
        int plus = set?.ShapeStat("attack_maximum_action_distance_+") ?? 0;
        int spellPercent = set?.ShapeStat("spell_maximum_action_distance_+%") ?? 0;
        return kind switch
        {
            MoveKind.Melee or MoveKind.AreaAttack or MoveKind.Dodge => Math.Max(1, b.MaxAttackCells + plus),
            MoveKind.AreaSpell or MoveKind.Projectile or MoveKind.Summon or MoveKind.Action or MoveKind.Stance =>
                Math.Max(1, (int)Math.Round(BaseSpellCells * (100 + spellPercent) / 100.0)),
            _ => Math.Max(1, b.MaxAttackCells),
        };
    }

    // ---- Lines ---------------------------------------------------------------------------------------------------

    public enum LineEvent { Engage, Death, HeavyStun, PlayerKilled }

    static readonly string[] Ignored = ["boss", "skill", "standalone", "random", "the", "map"];

    /// <summary>The words of an id: its camel-case and underscore parts, lower case ("XeshtBoss_HandSlam" → xesht, boss,
    /// hand, slam).</summary>
    public static IReadOnlyList<string> Words(string id) =>
        [.. System.Text.RegularExpressions.Regex.Matches(id, "[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+")
            .Select(m => m.Value.ToLowerInvariant())];

    /// <summary>The line group of a skill: the group whose move words (less the boss prefix shared by all its groups)
    /// appear most in the effect id, at least one; null when none does.</summary>
    public static LineGroup? LinesFor(Boss b, Skill s)
    {
        if (b.Lines is not { Length: > 0 } groups) return null;
        var prefix = CommonPrefix(groups);
        string effect = s.Effect.ToLowerInvariant();
        LineGroup? best = null; int bestScore = 0;
        foreach (var g in groups)
        {
            if (EventOf(g) is not null) continue;
            int score = Words(g.Move).Skip(prefix).Where(w => w.Length > 2 && !Ignored.Contains(w)).Count(effect.Contains);
            if (score > bestScore) (best, bestScore) = (g, score);
        }
        return best;
    }

    /// <summary>The line group of a fight event (death, engage, heavy stun, the player's death), or null.</summary>
    public static LineGroup? LinesFor(Boss b, LineEvent e) => b.Lines?.FirstOrDefault(g => EventOf(g) == e);

    static int CommonPrefix(LineGroup[] groups)
    {
        var words = groups.Select(g => Words(g.Move)).ToList();
        int n = 0;
        while (words.All(w => w.Count > n + 1) && words.All(w => w[n] == words[0][n])) n++;
        return n;
    }

    public static LineEvent? EventOf(LineGroup g)
    {
        string m = g.Move.ToLowerInvariant();
        if (m.Contains("playerdeath") || m.Contains("killsplayer") || m.Contains("playerkill")) return LineEvent.PlayerKilled;
        if (m.Contains("death") || m.Contains("defeat") || m.EndsWith("dies")) return LineEvent.Death;
        if (m.Contains("knockdown") || m.Contains("heavystun")) return LineEvent.HeavyStun;
        if (m.Contains("emerge") || m.Contains("approach") || m.Contains("intro")) return LineEvent.Engage;
        return null;
    }

    // ---- Phases --------------------------------------------------------------------------------------------------

    /// <summary>A phase of a fight: entered when life ≤ <paramref name="EnterBelow"/> × max; the moves whose effect id
    /// contains one of <paramref name="Unlocks"/> are held back until it, those matching <paramref name="Locks"/> stop in
    /// it. The thresholds and what changes are the guides' (poe-vault's Act 4, interlude, Zarokh, Trialmaster, Xesht and
    /// Arbiter guides): the .ais that holds them is not in the bundles. Each name was matched to the boss's
    /// GrantedEffects by its id.</summary>
    public sealed record PhaseRule(string Name, double EnterBelow, string[] Unlocks, string[]? Locks = null,
        string? Note = null);

    static PhaseRule P(string name, double below, string[] unlocks, string[]? locks = null, string? note = null) =>
        new(name, below, unlocks, locks, note);

    /// <summary>The guides' phases by the variety's last path part (the campaign variety; map copies keep theirs).</summary>
    public static readonly IReadOnlyDictionary<string, PhaseRule[]> Phases = new Dictionary<string, PhaseRule[]>(StringComparer.OrdinalIgnoreCase)
    {
        // Act 4
        ["ArenaBeastBoss"] = [P("raging combo", 0.75, ["FissureSlams", "Enrage"])],
        ["GoblinGiantBoss"] = [P("sulphite", 0.80, ["EatSulphite", "SulphiteVomit", "SulphiteBurp"])],
        ["CaptainRothBoss"] = [P("spirit barrage", 0.80, ["SoulMortar"])],
        ["MutantBird2NOUltimatum"] = [P("blood spit", 0.80, ["MutantBirdSpit"]),
            P("plagueling", 0.75, ["SummonDog", "BirdStorm"], note: "the Plagueling returns to the boss at 50 %")],
        ["GreatWhiteOne"] = [P("tornado dive", 0.85, ["Sandnado"])],
        ["SirenBoss"] = [P("scream", 0.85, ["Screech", "WaterJet"]), P("water bubble", 0.70, ["GeyserChase"]),
            P("intermission 1", 0.65, [], note: "dives to the centre, petrifying gaze, minions"),
            P("intermission 2", 0.35, [], note: "as 65 %, plus clockwise drowning bubbles")],
        ["PrisonerBoss"] = [P("frost slam", 0.85, ["TripleIceSlam"]),
            P("spear", 0.50, ["Spear", "ChillDonut", "GigaCleave"], ["Unarmed", "IcePunch", "DoubleFistSlam", "IceGroundPound", "TripleIceSlam"],
                "regenerates from 50 % until a ballista hits him"),
            P("blood tendrils", 0.20, ["BloodTendrils"], note: "a second ballista")],
        ["YamaBoss"] = [P("retreating bolts", 0.85, ["JumpBackwards", "JumpForwards"]),
            P("clones", 0.75, ["TotemPhase", "TotemRelocate"], note: "vanishes; chaos clones on the pillars"),
            P("premonition", 0.65, ["Timestop", "TimeFreeze"], note: "time stops, four player clones, one explodes")],
        ["TwilightOrderOverlord"] = [P("earth eruption", 0.75, ["CircleMaze"]),
            P("boulders", 0.65, ["BoulderSummon", "LightningBarrage"]),
            P("shrunken arena", 0.60, ["LineMaze", "PillarLift"]),
            P("lightning beam", 0.40, ["SnakeTeleport", "LightningDonut"])],
        ["TwilightOrderGuardBoss"] = [P("holy beam", 0.25, ["Skybeam", "TwinAxe"], note: "or when the three mages' buffs are up")],
        ["KaruiCaptainBoss"] = [P("hulking slam", 0.95, ["SpiritChieftainSlam"]),
            P("sunder", 0.80, ["JadeSunder", "UnhingedCombo"]),
            P("the fallen", 0.50, ["Phase1ToPhase2"], note: "second arena, the totem gods"),
            P("the consumed", 0.15, [], note: "a god's power with each dodge attack")],
        // Interludes
        ["EzomyteReaperBoss"] = [P("hide in the storm", 0.90, ["Teleport"]), P("chaos cyclone", 0.75, ["Cyclone"])],
        ["FrozenOneBoss"] = [P("bell smash", 0.90, ["BrittleBell"]), P("ice crash", 0.75, ["IcicleCrash"])],
        ["FaridunOlroth_"] = [P("Zarokh's gift", 0.75, ["Empower", "CloneSplit", "RepeatThrow"]),
            P("omnislash", 0.60, ["ManySidedStrike"])],
        ["ViperNapuatziAzmeri"] = [P("wisps", 0.50, ["CommandSoliders"])],
        ["IcyOwlBoss"] = [P("ice armour", 0.70, ["Blizzard"])],
        ["BlackJawLightning"] = [P("slam combo", 0.65, ["TripleSlam", "Leap", "SlamFire"]),
            P("lightning frenzy", 0.50, ["FireBreathSpin", "FireBreathLacerate"])],
        ["VaalBloodPriestessBoss_"] = [P("blood circle", 0.50, ["Enraged", "CloneStrike"])],
        ["DevourerBossDuoHead"] = [P("eruption", 0.75, ["EpicBurrow", "Goop"]), P("poison barrage", 0.30, ["SprayProj"])],
        // Trials
        ["SilentSpiresApparition"] = [P("temporal traps", 0.50, ["BeamPhaseStart"]),
            P("time trial 1", 0.60, ["TimeTrialStart"], note: "collect the hourglasses before the clock turns"),
            P("time trial 2", 0.30, [], note: "as 60 %")],
        // Pinnacles
        ["DemonClawBoss"] = [P("sword", 0.55, ["Slash", "JumpSlam", "Chasm", "MeleeSlamSeeds", "PulsingBall", "SeedInfusion", "OffscreenSlam"],
            ["BulletHell", "FlameSeedMultiSpawn"], "picks up his sword from the middle of the arena")],
        ["ItThatReturned"] = [P("arms", 0.60, ["SummonEshTul", "OpenPortals"], note: "arm slams and Tul and Esh together")],
    };

    /// <summary>The guides' phases of a boss, in order of threshold (empty when no guide gives any).</summary>
    public static IReadOnlyList<PhaseRule> PhasesOf(Boss b)
    {
        string tail = b.Id[(b.Id.LastIndexOf('/') + 1)..];
        // A map copy (YamaBossMAP_, IcyOwlBossMap) plays its campaign variety's fight.
        string campaign = System.Text.RegularExpressions.Regex.Replace(tail, "(MAP|Map)[0-9]*_*$", "");
        return Phases.TryGetValue(tail, out var p) || Phases.TryGetValue(campaign, out p) || Phases.TryGetValue(campaign + "_", out p)
            ? [.. p.OrderByDescending(x => x.EnterBelow)] : [];
    }

    static bool Matches(string effect, string[]? parts) =>
        parts is not null && parts.Any(p => effect.Contains(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a move is usable at a life fraction under these phases: not held back for a phase not reached yet,
    /// not locked by the deepest phase reached.</summary>
    public static bool Usable(Move m, IReadOnlyList<PhaseRule> phases, double lifeFraction)
    {
        var reached = phases.Where(p => lifeFraction <= p.EnterBelow).ToList();
        if (phases.Any(p => lifeFraction > p.EnterBelow && Matches(m.Effect, p.Unlocks))
            && !reached.Any(p => Matches(m.Effect, p.Unlocks))) return false;
        var current = reached.MinBy(p => p.EnterBelow);
        return current is null || !Matches(m.Effect, current.Locks);
    }

    // ---- The fight plan the session plays ------------------------------------------------------------------------

    /// <summary>A phase of the plan: its threshold and the moves the AI may pick in it.</summary>
    public sealed record PhasePlan(string Name, double EnterBelow, IReadOnlyList<Move> Moves, string? Note = null);

    /// <summary>A boss's fight: its phases (the guides' thresholds; one phase without a guide), the adds its skills
    /// summon (one each per summon move: the counts are the .ais's), its rewards and its engage / death lines.</summary>
    public sealed record FightPlan(Boss Boss, IReadOnlyList<PhasePlan> Phases, IReadOnlyList<(string Variety, int Count)> Adds,
        Rewards Rewards, LineGroup? EngageLines, LineGroup? DeathLines);

    /// <summary>The moves the AI picks: those with their own action and a damage, a summon or a body move (dodges,
    /// stances and plain actions with a cooldown); the basic attack always. The triggered hits ride on them.</summary>
    public static bool Picked(Move m) => m.Selectable && m.Kind switch
    {
        MoveKind.Melee or MoveKind.AreaAttack or MoveKind.AreaSpell or MoveKind.Projectile or MoveKind.Summon => true,
        MoveKind.Dodge or MoveKind.Stance or MoveKind.Action => m.CooldownMs > 0,
        _ => false,
    };

    public static FightPlan Plan(Boss b)
    {
        var moves = Moves(b).Where(Picked).ToList();
        var rules = PhasesOf(b);
        var phases = new List<PhasePlan> { new("one", 1.0, [.. moves.Where(m => Usable(m, rules, 1.0))]) };
        foreach (var p in rules)
            phases.Add(new(p.Name, p.EnterBelow, [.. moves.Where(m => Usable(m, rules, p.EnterBelow))], p.Note));
        var adds = moves.SelectMany(m => m.Summons).GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.Count())).ToList();
        return new(b, phases, adds, RewardsOf(b), LinesFor(b, LineEvent.Engage), LinesFor(b, LineEvent.Death));
    }

    /// <summary>A move's damage as a multiple of the boss's attack hit at a level (the framework scales the boss's hit):
    /// a spell's average over the attack's average (spells do not use DamageMultiplier), an attack's more; 0 for a move
    /// with no damage.</summary>
    public static double DamageMore(Move m, Boss b, Poe2Monsters.LevelStats level)
    {
        double attack = level.Damage * b.DamageMultiplier / 100.0;
        if (m.IsSpell)
        {
            var hits = SpellAt(m, level.Level);
            double spell = hits.Sum(h => (h.Min + h.Max) / 2);
            return attack > 0 ? spell / attack : 0;
        }
        return m.Kind is MoveKind.Melee or MoveKind.AreaAttack or MoveKind.Projectile ? m.AttackMore : 0;
    }

    /// <summary>A spell move's hit as the session deals it: its damage at the level (summed over types), scaled like the
    /// boss's attack was (<paramref name="hit"/> is the boss's attack after its rarity and the server's damage scale,
    /// against DefaultMonsterStats damage × DamageMultiplier). Null for a move without spell damage or level stats.</summary>
    public static (int Min, int Max)? SpellHit(Move m, Boss b, Poe2Monsters.LevelStats? level, (int Min, int Max) hit)
    {
        if (!m.IsSpell || level is null) return null;
        var hits = SpellAt(m, level.Level);
        double min = hits.Sum(h => h.Min), max = hits.Sum(h => h.Max);
        if (max <= 0) return null;   // a damage over time only: the ground's ticks are not modelled
        double attack = level.Damage * b.DamageMultiplier / 100.0, scale = attack > 0 ? (hit.Min + hit.Max) / 2.0 / attack : 1;
        int lo = Math.Max(1, (int)Math.Round(min * scale));
        return (lo, Math.Max(lo, (int)Math.Round(max * scale)));
    }

    /// <summary>The triggered hit a selectable move without damage of its own fires: the boss's non-selectable move with
    /// damage whose id shares the most words with it (two at least, the boss prefix aside), or null.
    /// EASYamaTotemRelocate → GAYamaTotemRelocate.</summary>
    public static Move? TriggeredBy(Move m, IReadOnlyList<Move> all)
    {
        var words = Words(m.Effect).Where(w => w.Length > 2 && !Ignored.Contains(w)).ToHashSet();
        Move? best = null; int bestScore = 1;
        foreach (var t in all)
        {
            if (t.Selectable || ReferenceEquals(t, m)) continue;
            if (!t.IsSpell && t.Kind is not (MoveKind.Melee or MoveKind.AreaAttack or MoveKind.Projectile)) continue;
            int score = Words(t.Effect).Count(words.Contains);
            if (score > bestScore) (best, bestScore) = (t, score);
        }
        return best;
    }

    /// <summary>How often the AI picks a move among the ready ones: the basic attack 4, the rest 2 (ours, as B2's).</summary>
    public static int Weight(Move m) => m.Kind == MoveKind.Melee && m.CooldownMs == 0 ? 4 : 2;

    // ---- Rewards and tiers ---------------------------------------------------------------------------------------

    /// <summary>The sum of a stat over the boss's own mods (Special_Mods, Endgame_Mods).</summary>
    public static int ModStat(Boss b, string stat) => b.Mods?.Sum(m => m.Stats.TryGetValue(stat, out int v) ? v : 0) ?? 0;

    /// <summary>The boss tier its mods give (MonsterUniqueT2Boss / T3Boss: i_am_boss_of_tier), 0 without one.</summary>
    public static int Tier(Boss b) => b.Mods?.Select(m => m.Stats.TryGetValue("i_am_boss_of_tier", out int v) ? v : 0)
        .DefaultIfEmpty(0).Max() ?? 0;

    /// <summary>What the boss's own mods add to its drop and experience, beyond the unique rarity's (MonsterUnique3/4:
    /// +2400 % quantity, +1500 % rarity, applied by the session's rarity): item rarity and quantity %, experience %, the
    /// map key chance, a guaranteed rare, and the .ot's drop delay.</summary>
    public sealed record Rewards(int ItemRarityPercent, int ItemQuantityPercent, int ExperiencePercent, int MapKeyChance,
        bool GuaranteedRare, int DropDelayMs);

    public static Rewards RewardsOf(Boss b) => new(ModStat(b, "monster_dropped_item_rarity_+%"),
        ModStat(b, "monster_dropped_item_quantity_+%"), ModStat(b, "monster_slain_experience_+%"),
        ModStat(b, "monster_map_key_of_at_least_same_tier_as_current_map_drop_chance_%"),
        ModStat(b, "unique_monster_guarantee_one_rare") > 0, b.DropDelayMs ?? 0);

    /// <summary>Map boss scaling over its level (MonsterMapBossDifficulty BossLifePercentIncrease /
    /// BossDamagePercentIncrease): the client's rows are all 0 (stripped, like every *LifeScalingPerLevel table), so 0 here
    /// unless Game_POE2_MAP_BOSS_LIFE / Game_POE2_MAP_BOSS_DAMAGE (percent) set one.</summary>
    public static int MapBossLifePercent { get; set; } = EnvInt("Game_POE2_MAP_BOSS_LIFE");
    public static int MapBossDamagePercent { get; set; } = EnvInt("Game_POE2_MAP_BOSS_DAMAGE");

    static int EnvInt(string name) => int.TryParse(Environment.GetEnvironmentVariable(name), out int v) ? v : 0;

    /// <summary>The kind of the placement in an area ("act4", "interlude", "trial", "map", "pinnacle"), null elsewhere.</summary>
    public static string? KindIn(Boss b, string area) =>
        b.Areas.FirstOrDefault(a => string.Equals(a.Area, area, StringComparison.OrdinalIgnoreCase))?.Kind;

    /// <summary>Life and damage more for a placement: the map boss scaling in maps, none elsewhere.</summary>
    public static (double Life, double Damage) PlacementMore(Boss b, string area) =>
        KindIn(b, area) == "map" ? (1 + MapBossLifePercent / 100.0, 1 + MapBossDamagePercent / 100.0) : (1, 1);
}
