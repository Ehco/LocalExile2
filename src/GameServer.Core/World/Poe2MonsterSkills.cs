using System.Text.Json;
using System.Text.Json.Serialization;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The regular monsters' skill sets and AI hints (PORTING-POE2.md, wave 96): data/poe2/monster-skills.json
/// (scripts/re/poe2/monster_skills.py), one entry per non-boss variety of monster-varieties.json with every GrantedEffects
/// entry (its role: a move the monster starts, a part a move triggers, an on-death effect), its projectile, spell damage
/// and summon, and the .ot's <c>Pathfinding { immobile = true }</c>. <see cref="Build"/> turns an entry into a
/// <see cref="MonsterKit"/>: the Actor's skill records (every skill, ids 0x102 + k, as the bosses') and the moves the
/// session's monster AI picks from (InstanceSessionPoe2.MonsterSkills.cs). Only with <c>Game_POE2_MONSTER_SKILLS=1</c>.
/// </summary>
public sealed class Poe2MonsterSkills
{
    public const string DefaultPath = "data/poe2/monster-skills.json";

    /// <summary>Whether regular monsters get their skill sets (env <c>Game_POE2_MONSTER_SKILLS=1</c>; off by default:
    /// their records and AI stay wave 23 / 45's melee and one projectile).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_SKILLS") == "1";

    /// <summary>A skill's projectile: its Projectiles Id, speed and radius, and for a mortar its MonsterMortar row (the
    /// skill's skill_behaviour_variation, else its SkillID: the Flesh Larva's 1000); <paramref name="UseTarget"/> the
    /// Projectiles row's UseTargetLocation and <paramref name="Single"/> the MonsterMortar row's byte +0x38 (null / false in
    /// a file written before them).</summary>
    public sealed record ShotData(string Id, int Speed, int Radius, int? Mortar = null, bool? UseTarget = null, bool Single = false);

    /// <summary>A spell's damage: the stat set's BaseEffectiveness, DamageIncrementalEffectiveness, and its float damage
    /// factors summed over the types (Poe2BossesLate's monster spell formula).</summary>
    public sealed record SpellData(double Be, double Inc, double Min, double Max);

    public sealed record SummonData(string Variety, int Count);

    public sealed record MobileStateData(string State, int Value);

    /// <summary>
    /// An effect the cast releases at its contact and that lands later (PORTING-POE2.md, "Hit timing from animation
    /// data", released effects): the server places the MiscAnimated <paramref name="Misc"/> (.ao <paramref name="Ao"/>) at
    /// the target, its default clip detonates at <paramref name="ContactMs"/> (its `contact`) and ends at
    /// <paramref name="LengthMs"/>; <paramref name="ArtRadius"/> is MiscAnimated column 4, the radius in world units the
    /// art is drawn for. The Vile Hag's UrchinCollectorDelayedBlast: HagDelayedBlast, contact 1470 of 2670 ms, 300.
    /// </summary>
    public sealed record ReleasedData(string Misc, string Ao, int ContactMs, int LengthMs, int ArtRadius);

    /// <summary>A GrantedEffects entry of the variety (as bosses.json's skills) with its role ("move", "part", "death"),
    /// the parts a move triggers, and its projectile, spell damage and summon; SkillId / ArtVariation / HitEffect as
    /// <see cref="Poe2Bosses.Skill"/>'s; and the rows of the objects the server creates for it (a geometry_trigger's
    /// GeometryTrigger, a spawn_object's SpawnObject, a trigger_beam's TriggerBeam: scripts/re/poe2/spawned_objects.py).</summary>
    public sealed record Skill(int Effect, string Id, string Active, int CastMs, int[][] Levels, string? Animation = null,
        int CooldownMs = 0, int Multiplier = 0, IReadOnlyDictionary<string, int>? Stats = null, string[]? Flags = null,
        bool Minion = false, string Role = "move", string[]? Parts = null, ShotData? Projectile = null, SpellData? Spell = null,
        SummonData? Summon = null, ReleasedData? Released = null, int SkillId = 0, int ArtVariation = 0, int HitEffect = 0,
        GeometryTriggerData? Trigger = null, SpawnObjectData? Spawn = null, TriggerBeamData? Beam = null, string[]? Types = null,
        GeometryAttackData? Geometry = null)
    {
        /// <summary>Its GeometryAttack shape as the server tests it (scripts/re/poe2/geometry_attacks.py), else null.</summary>
        public GeometrySkill? GeometryShape => GeometrySkill.Of(Id, Geometry, Stats, Flags);

        /// <summary>The stats only this skill's record carries (<see cref="Poe2SkillRecordStats.For"/>; a mortar's shell
        /// row from <see cref="ShotData.Mortar"/> in a file written before SkillId).</summary>
        public IReadOnlyList<(uint Key, int Value)> RecordStats() =>
            Poe2SkillRecordStats.For(Active, Stats, Flags, SkillId, ArtVariation, HitEffect, Projectile?.Mortar, Types);

        /// <summary>How the client fires this skill's projectile (<see cref="Poe2MonsterVolley"/>), or null without one.</summary>
        public Poe2MonsterVolley? Volley() => Projectile is { } p
            ? Poe2MonsterVolley.Of(Stats, Flags, Types, p.Speed, p.Radius, p.UseTarget, p.Mortar is not null && p.Single)
            : null;

        public int Stat(string name, int fallback = 0) => Stats is { } s && s.TryGetValue(name, out int v) ? v : fallback;

        public int[]? RowAt(int level) =>
            Levels.Length == 0 ? null : Levels.Where(r => r[0] <= level).DefaultIfEmpty(Levels[0]).MaxBy(r => r[0]);

        /// <summary>The same as a boss skill (the ground helpers take one).</summary>
        public Poe2Bosses.Skill AsBossSkill() => new(Effect, Id, Active, CastMs, Levels, Animation, CooldownMs, Multiplier, Stats, Flags, Minion,
            SkillId: SkillId, ArtVariation: ArtVariation, HitEffect: HitEffect, Geometry: Geometry);
    }

    public sealed record Entry(string Id, string? Name, IReadOnlyList<Skill> Skills, bool Immobile = false,
        MobileStateData? MobileState = null, string[]? Tags = null)
    {
        public bool Has(string tag) => Tags is { } t && t.Contains(tag, StringComparer.Ordinal);
    }

    sealed record File_(List<Entry> Monsters);

    readonly Dictionary<string, Entry> _byId;

    public Poe2MonsterSkills(IEnumerable<Entry> entries) =>
        _byId = entries.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);

    public static readonly Poe2MonsterSkills Empty = new([]);

    public int Count => _byId.Count;

    public IEnumerable<Entry> All => _byId.Values;

    public Entry? Find(string? varietyId) => varietyId is not null && _byId.TryGetValue(varietyId, out var e) ? e : null;

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, NumberHandling = JsonNumberHandling.AllowReadingFromString };

    public static Poe2MonsterSkills Load(string path = DefaultPath) => File.Exists(path) ? Parse(File.ReadAllText(path)) : Empty;

    public static Poe2MonsterSkills Parse(string json) => new(JsonSerializer.Deserialize<File_>(json, JsonOptions)?.Monsters ?? []);

    // ---- The rules that are ours (the monsters' AI files, .ais, are not in the client's bundles) ---------------------------

    /// <summary>An area spell's or a curse's reach (cells) before spell_maximum_action_distance_+% (the bosses' 30).</summary>
    public const double AreaSpellCells = 30;

    /// <summary>A mortar's reach (cells).</summary>
    public const double MortarCells = 40;

    /// <summary>A mortar shell's flight speed (cells per second) when its projectile is not known.</summary>
    public const double MortarCellsPerSecond = 40;

    /// <summary>The distances a dash or leap is used at (cells).</summary>
    public const double DashMinCells = 10, DashMaxCells = 40;

    /// <summary>A teleporter (the Cultist Witch) blinks away when the player comes this near (cells), and lands this far
    /// from the player plus its teleport_additional_distance_between_self_and_target (in cells).</summary>
    public const double TeleportWhenCells = 15, TeleportToCells = 20;

    /// <summary>A summoner casts within this distance of its target (cells).</summary>
    public const double SummonCells = 40;

    /// <summary>The radius of an area without active_skill_base_area_of_effect_radius (area units: 11 cells by
    /// <see cref="InstanceSessionPoe2.AreaCells"/>, about two melee reaches).</summary>
    public const int DefaultAreaUnits = 12;

    /// <summary>A curse or a howl without a cooldown of its own is used at most this often (seconds).</summary>
    public const double ActionCooldownSeconds = 8;

    /// <summary>How long after a monster's death its on-death skill goes off (seconds: the death clip's start).</summary>
    public const double DeathDelaySeconds = 0.4;

    /// <summary>A ranged monster that is not barely moving steps back when the player is nearer than this share of its
    /// range (but at least its melee reach + 4 cells), at most every <see cref="KiteEverySeconds"/>, by
    /// <see cref="KiteCells"/>.</summary>
    public const double KiteShare = 0.35, KiteEverySeconds = 3, KiteCells = 10;

    /// <summary>A summoner's children kept back per cast: at most this many casts' worth are placed dormant.</summary>
    public const int SummonCastsKept = 2;

    // ---- The kit -------------------------------------------------------------------------------------------------

    /// <summary>
    /// A variety's kit at a monster's level: its Actor skill records (every GrantedEffects entry with level rows, id
    /// 0x102 + its place, the melee's and the projectile's carrying their numbers as before), the ids its basic melee
    /// and basic projectile now have, its moves and on-death effects, and its AI hints. Null without an entry.
    /// </summary>
    public static MonsterKit? Build(Entry? e, Poe2Monster m)
    {
        if (e is null || m.Variety is not { } v) return null;
        int level = m.Level;
        var records = new List<GrantedSkillPoe2>();
        uint? meleeId = null, rangedId = null;
        for (int k = 0; k < e.Skills.Count; k++)
        {
            var s = e.Skills[k];
            if (s.RowAt(level) is not { } row) continue;
            uint id = ActorSkillsPoe2.FirstSkillId + (uint)k;
            Poe2Monsters.Attack? numbers = null;
            if (s.Effect == v.AttackEffect && meleeId is null) { meleeId = id; numbers = m.Attack; }
            else if (v.Ranged is { } r && s.Effect == r.Effect && rangedId is null) { rangedId = id; numbers = m.Ranged; }
            records.Add(new GrantedSkillPoe2(id, (uint)row[1], (uint)Math.Max(0, row[2]),
                AdditionalStatSetRows: row.Length > 3 ? [.. row.Skip(3).Select(x => (uint)Math.Max(0, x))] : null,
                Minion: s.Minion,
                Stats: numbers is { } a ? Poe2StartingSkills.WeaponStats(a.MinimumDamage, a.MaximumDamage, a.AttackMs, a.Reach) : null,
                SkillStats: s.RecordStats() is { Count: > 0 } own ? own : null));
        }
        var hit = m.Attack ?? m.Ranged;
        // The rarity's (and the playability scale's) share of the attack, which the spells take too.
        double rarity = 1;
        if (hit is not null && Poe2Monsters.AttackOf(v, m.LevelStats) is { MaximumDamage: > 0 } plain)
            rarity = (double)hit.MaximumDamage / plain.MaximumDamage;
        int attackMs = hit?.AttackMs ?? (v.AttackSpeed > 0 ? v.AttackSpeed : Poe2Monsters.DefaultAttackMs);
        var byId = e.Skills.ToDictionary(s => s.Id, StringComparer.Ordinal);
        bool ranged = e.Has("ranged") || e.Has("caster");
        double shotRange = 0;
        var moves = new List<MonsterMove>();
        for (int k = 0; k < e.Skills.Count; k++)
        {
            var s = e.Skills[k];
            if (s.Role != "move" || s.RowAt(level) is null) continue;
            var parts = (s.Parts ?? []).Select(p => byId.GetValueOrDefault(p)).OfType<Skill>().ToList();
            if (MoveOf(s, parts, ActorSkillsPoe2.FirstSkillId + (uint)k, v, m, hit, rarity, attackMs) is not { } move) continue;
            if (s.Effect == v.AttackEffect && move.Kind == MonsterMoveKind.Melee) move = move with { Basic = true, Generic = true };
            moves.Add(move);
            if (move.Kind is MonsterMoveKind.Projectile or MonsterMoveKind.Mortar) shotRange = Math.Max(shotRange, move.MaxCells);
        }
        var deaths = new List<MonsterDeathEffect>();
        foreach (var s in e.Skills.Where(s => s.Role == "death"))
        {
            var damage = s.Spell is { } sp ? SpellHit(sp, s.Multiplier, level, rarity) : (0, 0);
            var shape = Poe2GeometryAttack.HitsEnabled ? s.GeometryShape : null;
            double scale = v.ModelSizeMultiplier > 0 ? v.ModelSizeMultiplier / 100.0 : 1;
            double radius = shape is { ReachCells: > 0 } g ? g.ReachCells * (g.Data.SizeScales ? scale : 1) : RadiusOf(s, null);
            deaths.Add(new MonsterDeathEffect(s.Id, ActorSkillsPoe2.FirstSkillId + (uint)IndexOf(e, s), radius, damage,
                s.Active == InstanceSessionPoe2.GroundEffectSkillKind || s.Active == "monster_cast_ground_effect" ? s : null)
            {
                Geometry = shape, ActorScale = scale,
            });
        }
        return new MonsterKit(e.Id, e.Immobile, e.MobileState, ranged && shotRange > 0, e.Has("monster_barely_moves"),
            shotRange, moves, deaths, records, meleeId, rangedId);
    }

    static int IndexOf(Entry e, Skill s)
    {
        for (int k = 0; k < e.Skills.Count; k++) if (ReferenceEquals(e.Skills[k], s)) return k;
        return 0;
    }

    static readonly HashSet<string> Skipped = new(StringComparer.Ordinal)
    {
        // Their effect is not modelled: raising corpses as monsters, spawned objects, stance changes, emerging walks.
        "necromancer_revive_skeleton", "execute_corpse_geal", "spawn_object", "walk_emerge", "do_nothing", "face_last_target",
        "revive_minion", "transform",
    };

    static readonly HashSet<string> Curses = new(StringComparer.Ordinal) { "despair", "temporal_chains", "enfeeble", "vulnerability", "elemental_weakness" };

    /// <summary>
    /// The timed curse a monster's skill lays on the player, or null for one that is only played. Elemental Weakness alone
    /// (the Gemling Mage's VoidMageElementalWeakness, build 27491293), whose stat set names every number once: its delay,
    /// radius, duration and what it takes off the elemental resistances. The others' data leaves one of them open:
    /// Ribrattle's three are auras without an end or a radius (infinite_skill_effect_duration, curse_apply_as_aura), the
    /// Serpent Shaman's Vulnerability has no radius and two durations.
    /// </summary>
    public static MonsterCurse? CurseOf(Skill s) =>
        s.Active == "elemental_weakness" && s.Stat("base_skill_buff_all_elements_resistance_%_to_apply") is var resistance and not 0
        && s.Stat("base_skill_effect_duration") is var ms and > 0 && s.Stat("active_skill_base_area_of_effect_radius") > 0
            ? new("curse_elemental_weakness", s.Stat("curse_delay_duration_ms") / 1000.0, RadiusOf(s, null), ms / 1000.0, resistance)
            : null;

    // The kinds that hit at the target cell from range (an arrow rain, an incendiary bolt, a delayed blast).
    static readonly HashSet<string> RangedAreas = new(StringComparer.Ordinal)
    {
        "rain_of_arrows", "rain_of_spores", "incendiary_shot", "fragmentation_rounds", "rapid_shot", "delayed_blast",
        "utula_remote_slam", "firestorm_monster",
    };

    /// <summary>The move a skill makes, or null for one the AI does not use (a stance change, a raise, an action with
    /// nothing to it and no cooldown).</summary>
    public static MonsterMove? MoveOf(Skill s, IReadOnlyList<Skill> parts, uint skillId, Poe2Monsters.Variety v, Poe2Monster m,
        Poe2Monsters.Attack? hit, double rarity, int attackMs)
    {
        string a = s.Active;
        if (Skipped.Contains(a) || a.StartsWith("change_to_stance", StringComparison.Ordinal)
            || s.Id.Contains("StanceChange", StringComparison.Ordinal)) return null;
        int level = m.Level;
        // The skill that deals the damage: the move's own, else its first part with a multiplier or spell damage.
        var source = s.Spell is not null || s.Multiplier != 0 || parts.Count == 0 ? s
            : parts.FirstOrDefault(p => p.Spell is not null || p.Multiplier != 0) ?? parts[0];
        // The skill that fires the projectile (the move's own, else its first part with one): its stats give the volley.
        var shooter = s.Projectile is not null ? s : parts.FirstOrDefault(p => p.Projectile is not null);
        var shot = shooter?.Projectile;
        bool spell = source.Spell is not null;
        bool attackKind = !spell && (a == "melee" || a.Contains("attack", StringComparison.Ordinal) || a == "monster_projectile_weapon"
            || a == "leap_slam" || a.Contains("charge", StringComparison.Ordinal) || RangedAreas.Contains(a) || source.Active.Contains("attack", StringComparison.Ordinal)
            || source.Active == "monster_projectile_weapon");
        (int Min, int Max) damage = spell ? SpellHit(source.Spell!, source.Multiplier, level, rarity)
            : attackKind && hit is not null ? Scaled(hit, 1 + source.Multiplier / 10_000.0) : (0, 0);
        var curse = CurseOf(s);
        double seconds = (s.CastMs != 1000 || spell || curse is not null ? s.CastMs : attackMs) / 1000.0;
        double cooldown = s.CooldownMs / 1000.0;
        double spellRange = Poe2Monsters.BaseShotCells * (100 + s.Stat("spell_maximum_action_distance_+%")) / 100.0;
        double reachExtra = s.Stat("attack_maximum_action_distance_+");
        double radius = RadiusOf(source, s);
        // The GeometryAttack shape the client collects the hit in (the damage's skill, else the move's or a part's), and
        // its radius (cells, the actor's scale) for the AI. Only a part the monster's own action fires is placed from the
        // monster: a GeometryTrigger's parts go off at its points and a TriggerBeam's from what it spawns (their own
        // casters), so those moves keep the circle at the target.
        bool ownParts = s.Trigger is null && s.Beam is null && a is not ("geometry_trigger" or "trigger_beam" or "spawn_object");
        var geometry = Poe2GeometryAttack.HitsEnabled
            ? (ownParts ? new[] { source, s }.Concat(parts) : [s]).Select(x => x.GeometryShape).FirstOrDefault(x => x is not null) : null;
        if (geometry is { ReachCells: > 0 } reachOf)
            radius = reachOf.ReachCells * (v.ModelSizeMultiplier > 0 && reachOf.Data.SizeScales ? v.ModelSizeMultiplier / 100.0 : 1);
        // A released effect without a radius stat of its own: the radius its art is drawn for (MiscAnimated column 4, world
        // units; the Hag's 300, 27.6 cells), not DefaultAreaUnits. The real server's radius is not in the data.
        var released = s.Released ?? parts.Select(p => p.Released).FirstOrDefault(r => r is not null);
        if (released is { ArtRadius: > 0 } art && source.Stat("active_skill_base_area_of_effect_radius", s.Stat("active_skill_base_area_of_effect_radius")) == 0)
            radius = art.ArtRadius / InstanceSessionPoe2.UnitsPerCell;
        MonsterMoveKind kind;
        double min = 0, max;
        bool fromReach = false;
        if (Curses.Contains(a))
        {
            (kind, max) = (MonsterMoveKind.Curse, AreaSpellCells * (100 + s.Stat("spell_maximum_action_distance_+%")) / 100.0);
            cooldown = Math.Max(cooldown, ActionCooldownSeconds);
        }
        else if (a.StartsWith("summon_specific_monsters", StringComparison.Ordinal))
        {
            if (s.Summon is null) return null;
            (kind, max) = (MonsterMoveKind.Summon, SummonCells);
        }
        else if (a == "monster_detonate_dead_area")
            (kind, max) = (MonsterMoveKind.DetonateDead, AreaSpellCells * (100 + s.Stat("spell_maximum_action_distance_+%")) / 100.0);
        else if (a.StartsWith("teleport", StringComparison.Ordinal))
            (kind, max) = (MonsterMoveKind.Teleport, TeleportWhenCells);
        else if (a is "dash_to_target" or "dash_attack_to_target" or "leap_slam" or "shield_charge" or "table_charge")
            (kind, min, max) = (MonsterMoveKind.Dash, DashMinCells, DashMaxCells);
        else if (a == "melee" || a == "blade_flurry")
            (kind, max, fromReach) = (MonsterMoveKind.Melee, reachExtra, true);
        else if (a == "monster_mortar")
            (kind, max) = (MonsterMoveKind.Mortar, MortarCells);
        else if (shot is not null && (a.StartsWith("monster_projectile", StringComparison.Ordinal) || a.StartsWith("empty_action", StringComparison.Ordinal)
            || a is "monster_spark" or "monster_soulrend" or "decelerating_projectile"))
            (kind, max) = (MonsterMoveKind.Projectile,
                !spell && v.MaximumAttackDistance >= 15 ? v.MaximumAttackDistance : spellRange);
        else if (RangedAreas.Contains(a))
            (kind, max) = (MonsterMoveKind.Area, v.MaximumAttackDistance >= 15 ? v.MaximumAttackDistance : spellRange);
        else if (damage.Max > 0 && spell)
            (kind, max) = (MonsterMoveKind.Area, AreaSpellCells * (100 + s.Stat("spell_maximum_action_distance_+%")) / 100.0);
        else if (damage.Max > 0)
            (kind, max, fromReach) = (MonsterMoveKind.Area, reachExtra, true);    // a slam: from its melee reach
        else if (cooldown > 0)
            (kind, max) = (MonsterMoveKind.Action, AreaSpellCells);
        else return null;
        double delay = kind switch
        {
            MonsterMoveKind.Melee => hit is { ContactMs: > 0 } c ? c.ContactMs / 1000.0 : seconds * InstanceSessionPoe2.ContactPoint,
            MonsterMoveKind.Projectile when v.Ranged is { ReleaseMs: > 0 } r && r.Effect == s.Effect => r.ReleaseMs / 1000.0,
            _ => seconds * 0.6,
        };
        var projectile = shot is { } p
            ? new Poe2Monsters.ShotProjectile(p.Id, p.Speed / InstanceSessionPoe2.UnitsPerCell, Math.Max(0, p.Radius) + Poe2Monsters.ShotSlack,
                shooter!.Volley())
            : null;
        return new MonsterMove(s.Id, skillId, kind, cooldown, seconds, Math.Min(delay, seconds), min, fromReach ? Math.Max(0, max) : Math.Max(1, max),
            radius, damage, spell, projectile)
        {
            Basic = cooldown == 0,
            Animation = s.Animation,
            MeleeAction = a == "melee",
            FromReach = fromReach,
            SummonVariety = s.Summon?.Variety,
            SummonCount = s.Summon?.Count ?? 0,
            TeleportExtraCells = s.Stat("teleport_additional_distance_between_self_and_target"),
            Released = released,
            Curse = curse,
            Geometry = geometry,
            ActorScale = v.ModelSizeMultiplier > 0 ? v.ModelSizeMultiplier / 100.0 : 1,
            Spawns = SpawnsOf(s, parts),
            Ground = new[] { s }.Concat(parts).FirstOrDefault(x => x.Active == InstanceSessionPoe2.GroundEffectSkillKind
                && x.Stats?.Keys.Any(k => k.StartsWith("ground_", StringComparison.Ordinal) && k.EndsWith("_art_variation", StringComparison.Ordinal)) == true),
        };
    }

    /// <summary>
    /// The objects a move has the server create (PORTING-POE2.md, "Spawned objects of the regular monsters"): a
    /// GeometryTrigger move (<see cref="GeometryTriggerData.Supported"/>) whose triggered part is a server-spawned
    /// SpawnObject skill (FungalCascade), or a TriggerBeam whose beam keeps the action's target location (row +0x39 = 0)
    /// and triggers a SpawnObject part (the part's generic_skill_trigger_id = the beam's
    /// generic_skill_trigger_skills_with_id: the Skeleton Spriggan's vine pod). Null otherwise.
    /// </summary>
    public static MonsterSpawns? SpawnsOf(Skill s, IReadOnlyList<Skill> parts)
    {
        static bool ServerSpawned(Skill p) => p.Spawn is { ServerSpawns: true, Objects.Length: > 0 };
        if (s.Trigger is { Supported: true } t && parts.FirstOrDefault(p => p.Effect == t.Effect && ServerSpawned(p)) is { Spawn: { } byTrigger })
            return new MonsterSpawns(byTrigger, t, null);
        if (s.Beam is { RelocateMax: 0 } b && s.Stat("generic_skill_trigger_skills_with_id") is int id and > 0
            && parts.FirstOrDefault(p => ServerSpawned(p) && p.Stat("generic_skill_trigger_id") == id) is { Spawn: { } byBeam })
            return new MonsterSpawns(byBeam, null, b);
        return null;
    }

    /// <summary>An area's radius in cells: active_skill_base_area_of_effect_radius (of the source, else the move), else
    /// <see cref="DefaultAreaUnits"/>, × (1 + active_skill_area_of_effect_radius_+%_final).</summary>
    public static double RadiusOf(Skill source, Skill? move)
    {
        int units = source.Stat("active_skill_base_area_of_effect_radius", move?.Stat("active_skill_base_area_of_effect_radius", DefaultAreaUnits) ?? DefaultAreaUnits);
        int more = source.Stat("active_skill_area_of_effect_radius_+%_final", move?.Stat("active_skill_area_of_effect_radius_+%_final") ?? 0);
        return InstanceSessionPoe2.AreaCells(units) * Math.Max(0.1, 1 + more / 100.0);
    }

    /// <summary>A monster spell's hit at a level: Poe2BossesLate's formula (BaseEffectiveness × (3.885209 + c (L − 1)) ×
    /// (1 + incremental)^(L − 1) × the float factors; poe2db's Flesh Larva mortar at level 55 is 126.9–190.4) × (1 +
    /// BaseMultiplier) × the monsters' playability scale (<see cref="Poe2Monsters.DamageScalePercent"/>) × the rarity's
    /// share <paramref name="rarity"/>.</summary>
    public static (int Min, int Max) SpellHit(SpellData s, int multiplier, int level, double rarity = 1, double? scale = null)
    {
        double basis = Poe2BossesLate.SpellBase(new Poe2BossesLate.StatSet("", s.Be, s.Inc), level)
            * Math.Max(0, 1 + multiplier / 10_000.0) * (scale ?? Poe2Monsters.DamageScalePercent / 100.0) * rarity;
        int min = Math.Max(1, (int)Math.Round(basis * s.Min));
        return (min, Math.Max(min, (int)Math.Round(basis * s.Max)));
    }

    static (int Min, int Max) Scaled(Poe2Monsters.Attack a, double more)
    {
        more = Math.Max(0.05, more);
        int min = Math.Max(1, (int)Math.Round(a.MinimumDamage * more));
        return (min, Math.Max(min, (int)Math.Round(a.MaximumDamage * more)));
    }
}

/// <summary>What a monster move does (wave 96).</summary>
public enum MonsterMoveKind { Melee, Projectile, Area, Mortar, Dash, Teleport, Summon, DetonateDead, Curse, Action }

/// <summary>One move of a regular monster: the skill its action (0x1c8) names, what it does, its cooldown (GEPL), how
/// long it keeps the monster busy and when it hits, the distances it is used at (cells; a melee's <see cref="MaxCells"/>
/// is added to the monster's reach), its area radius and its damage (an attack's from the monster's hit × (1 +
/// BaseMultiplier), a spell's from the monster spell formula).</summary>
public sealed record MonsterMove(string Effect, uint SkillId, MonsterMoveKind Kind, double CooldownSeconds, double ActionSeconds,
    double DelaySeconds, double MinCells, double MaxCells, double RadiusCells, (int Min, int Max) Damage, bool Spell,
    Poe2Monsters.ShotProjectile? Shot = null)
{
    /// <summary>No cooldown: the monster's everyday attack (its sling, its basic bolt).</summary>
    public bool Basic { get; init; }
    /// <summary>The ACT key the client plays for it (GrantedEffects Animation), for the animation clock.</summary>
    public string? Animation { get; init; }
    /// <summary>The variety's own melee (MonsterVarieties' attack effect): the generic swing plays it.</summary>
    public bool Generic { get; init; }
    /// <summary>The client plays it with the Melee action class (ActiveSkills "melee", ActionTypes 28, vtable 0x14321e7c0),
    /// whose swing plays a queued hit for each target its own sweep reaches (0x141a16550 → 0x141a162a0 → 0x14197d6b0).</summary>
    public bool MeleeAction { get; init; }
    /// <summary>Used from the monster's melee reach: <see cref="MaxCells"/> is added to it (a melee, a slam).</summary>
    public bool FromReach { get; init; }
    public string? SummonVariety { get; init; }
    public int SummonCount { get; init; }
    public int TeleportExtraCells { get; init; }
    /// <summary>The ground it leaves at its target (its own or a part's monster_cast_ground_effect_location with a
    /// ground_*_art_variation stat: the Cultist Witch's tar, the crab matriarch's caustic ground).</summary>
    public Poe2MonsterSkills.Skill? Ground { get; init; }
    /// <summary>The effect the move releases at its contact and that detonates later (a delayed blast), or null: its hit
    /// lands at the contact + <see cref="Poe2MonsterSkills.ReleasedData.ContactMs"/>, not at the cast's contact.</summary>
    public Poe2MonsterSkills.ReleasedData? Released { get; init; }
    /// <summary>The timed curse it lays on the player (<see cref="Poe2MonsterSkills.CurseOf"/>), or null (a curse that is
    /// only played, or no curse).</summary>
    public MonsterCurse? Curse { get; init; }
    /// <summary>The objects the server creates for it (<see cref="Poe2MonsterSkills.SpawnsOf"/>), or null.</summary>
    public MonsterSpawns? Spawns { get; init; }
    /// <summary>The GeometryAttack shape its hit is collected in (the client's, <see cref="Poe2GeometryAttack"/>), or null
    /// (a circle of <see cref="MonsterMove.RadiusCells"/>; also with <c>Game_POE2_GEOMETRY_HITS=0</c>).</summary>
    public GeometrySkill? Geometry { get; init; }
    /// <summary>The caster's scale (MonsterVarieties ModelSizeMultiplier / 100), which a row with +0xec scales by.</summary>
    public double ActorScale { get; init; } = 1;

    /// <summary>Seconds from the cast's contact (the release) to the hit: the released effect's detonation, else 0.</summary>
    public double LandsAfterSeconds => Released is { } r ? r.ContactMs / 1000.0 : 0;
}

/// <summary>A monster's timed curse on the player: its BuffDefinitions Id, how long after the cast's contact it lands, on
/// whom (the radius in cells round the cast's target), for how long, and what it adds to the fire, cold and lightning
/// resistances (percent, negative).</summary>
public sealed record MonsterCurse(string Buff, double DelaySeconds, double RadiusCells, double Seconds, int ElementalResistance);

/// <summary>A move's server-spawned objects: the SpawnObject row of its part, placed at a GeometryTrigger's points
/// (<paramref name="Trigger"/>) or at the end of a TriggerBeam (<paramref name="Beam"/>: the action's target location,
/// one per contact event).</summary>
public sealed record MonsterSpawns(SpawnObjectData Spawn, GeometryTriggerData? Trigger, TriggerBeamData? Beam);

/// <summary>An on-death skill: its hit round the corpse (the explosion) and the ground it leaves (when its stats name an
/// art).</summary>
public sealed record MonsterDeathEffect(string Effect, uint SkillId, double RadiusCells, (int Min, int Max) Damage,
    Poe2MonsterSkills.Skill? Ground)
{
    /// <summary>The GeometryAttack shape of its hit (<see cref="MonsterMove.Geometry"/>), or null.</summary>
    public GeometrySkill? Geometry { get; init; }
    /// <summary>The caster's scale (<see cref="MonsterMove.ActorScale"/>).</summary>
    public double ActorScale { get; init; } = 1;
}

/// <summary>A regular monster's kit (wave 96; see <see cref="Poe2MonsterSkills.Build"/>).</summary>
/// <param name="Immobile">Its .ot's Pathfinding immobile: it never walks (the Mud Burrow's ranged larvae).</param>
/// <param name="MobileState">The shared state value that frees it (multistage 2), not set by the server.</param>
/// <param name="KeepsDistance">A ranged or caster monster with a projectile or mortar: it stays at range and steps back.</param>
/// <param name="BarelyMoves">monster_barely_moves: it does not step back.</param>
/// <param name="RangeCells">Its longest projectile or mortar reach.</param>
public sealed record MonsterKit(string VarietyId, bool Immobile, Poe2MonsterSkills.MobileStateData? MobileState, bool KeepsDistance,
    bool BarelyMoves, double RangeCells, IReadOnlyList<MonsterMove> Moves, IReadOnlyList<MonsterDeathEffect> OnDeath,
    IReadOnlyList<GrantedSkillPoe2> Records, uint? MeleeSkillId, uint? RangedSkillId);
