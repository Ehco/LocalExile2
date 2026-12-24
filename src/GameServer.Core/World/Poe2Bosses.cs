using System.Text.Json;
using System.Text.Json.Serialization;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.World;

/// <summary>
/// The PoE2 bosses (PORTING-POE2.md, wave 75): data/poe2/bosses.json (scripts/re/poe2/bosses.py), one entry per
/// MonsterVarieties row that WorldAreas lists as an area's boss outside the maps, with its skills (GrantedEffects) and
/// the quest flag its death sets. The boss framework (<see cref="BossScriptPoe2"/>) and the Gateway read it.
/// </summary>
public sealed class Poe2Bosses
{
    public const string DefaultPath = "data/poe2/bosses.json";

    /// <summary>Whether the boss framework runs (env <c>Game_POE2_BOSSES=1</c>; off by default: nothing about bosses is
    /// placed or sent, and the generic monster AI runs as before).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_BOSSES") == "1";

    /// <summary>
    /// The playability scale on every boss hit, attacks and spells alike (wave 89): not a rule of the game. Its default is
    /// the regular monsters' <see cref="Poe2Monsters.DamageScalePercent"/> (50 %, env Game_POE2_MONSTER_DAMAGE), which
    /// the bosses used to take implicitly; env <c>Game_POE2_BOSS_DAMAGE_SCALE</c> (a factor, "1" or "1.0" for the game's
    /// numbers 1:1) sets it apart from the monsters. The boss's attack hit (built with the monsters' scale) is rescaled by
    /// <see cref="HitRescale"/>; Act 1's spells (<c>Act1BossScripts.SpellDamage</c>) take it directly; Act 2/3's and the
    /// late bosses' spells are ratios of the attack hit and follow it.
    /// </summary>
    public static double? DamageScaleOverride { get; set; } = ParseScale(Environment.GetEnvironmentVariable("Game_POE2_BOSS_DAMAGE_SCALE"));

    /// <summary>The boss damage scale in effect (see <see cref="DamageScaleOverride"/>).</summary>
    public static double DamageScale => DamageScaleOverride ?? Poe2Monsters.DamageScalePercent / 100.0;

    /// <summary>What a boss's attack hit, built with <see cref="Poe2Monsters.DamageScalePercent"/>, is multiplied by so
    /// that it carries <see cref="DamageScale"/> instead (1 by default).</summary>
    public static double HitRescale => Rescale(DamageScale, Poe2Monsters.DamageScalePercent);

    /// <summary>A hit built at <paramref name="monsterPercent"/> % taken to <paramref name="bossScale"/>.</summary>
    public static double Rescale(double bossScale, int monsterPercent) => monsterPercent > 0 ? bossScale / (monsterPercent / 100.0) : 1;

    /// <summary>A positive factor ("1", "0.5", "1,0"), else null.</summary>
    public static double? ParseScale(string? text) =>
        double.TryParse(text?.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
            out double v) && v > 0 ? v : null;

    /// <summary>A boss skill: its GrantedEffects row and Id, ActiveSkills Id, cast time, animation key, rows by level
    /// ([level, GrantedEffectsPerLevel row, GrantedEffectStatSetsPerLevel row, one GESSPL row per AdditionalStatSets
    /// entry]), the first level's cooldown and BaseMultiplier (1/10000 more damage), the main stat set's constant stats
    /// and implicit flags, whether it has a MinionType, and whether its .ot grants it (<c>Starting</c>: BossBase.ot's
    /// <c>leveled_starting_effects = "CTS1BossFightStart"</c>, after the MonsterVarieties effects). A geometry_trigger
    /// skill carries its GeometryTrigger row (<c>Trigger</c>), a spawn_object skill its SpawnObject row
    /// (<c>Spawn</c>), as the client reads them, a move_daemon skill its MoveDaemon row's monster (<c>Daemon</c>)
    /// (scripts/re/poe2/spawned_objects.py), and a geometry_attack / geometry_spell skill its GeometryAttack row
    /// (<c>Geometry</c>, scripts/re/poe2/geometry_attacks.py). <c>SkillId</c>, <c>ArtVariation</c>
    /// and <c>HitEffect</c> are GrantedEffects +0x9b / +0x9f / +0xa3 (0 in a file written before them), which the
    /// record's stats carry (<see cref="Poe2SkillRecordStats"/>).</summary>
    public sealed record Skill(int Effect, string Id, string Active, int CastMs, int[][] Levels, string? Animation = null,
        int CooldownMs = 0, int Multiplier = 0, IReadOnlyDictionary<string, int>? Stats = null, string[]? Flags = null,
        bool Minion = false, bool Starting = false, GeometryTriggerData? Trigger = null, SpawnObjectData? Spawn = null,
        int SkillId = 0, int ArtVariation = 0, int HitEffect = 0, MoveDaemonData? Daemon = null, GeometryAttackData? Geometry = null)
    {
        /// <summary>The stats only this skill's record carries (<see cref="Poe2SkillRecordStats.For"/>, and a body move's
        /// distances: <see cref="Protocol.Instance.BossBodyMovesPoe2.RecordStats"/>).</summary>
        public IReadOnlyList<(uint Key, int Value)> RecordStats()
        {
            var own = Poe2SkillRecordStats.For(Active, Stats, Flags, SkillId, ArtVariation, HitEffect);
            var body = Protocol.Instance.BossBodyMovesPoe2.RecordStats(Active, Stats);
            return body.Count == 0 ? own : [.. own.Concat(body.Where(b => own.All(o => o.Key != b.Key))).OrderBy(s => s.Key)];
        }

        /// <summary>Its GeometryAttack shape as the server tests it (a geometry_attack / geometry_spell skill of a file
        /// written with "geometry"), else null.</summary>
        public GeometrySkill? GeometryShape => GeometrySkill.Of(Id, Geometry, Stats, Flags);

        /// <summary>A constant stat of the main set, or <paramref name="fallback"/>.</summary>
        public int Stat(string name, int fallback = 0) => Stats is { } s && s.TryGetValue(name, out int v) ? v : fallback;

        /// <summary>Whether the skill is a move a boss starts itself (an attack, a spell, an animation that fires its
        /// triggered parts), not a part triggered by another (geometry_trigger, move_daemon, execute_geal, spawn_object,
        /// the stance changes).</summary>
        public bool IsMove => Active switch
        {
            "melee" or "geometry_attack" or "geometry_spell" or "monster_projectile_spell" or "monster_projectile_weapon"
                or "monster_mortar" or "dash_to_target" or "dash_attack_to_target" or "table_charge" or "shield_charge"
                or "geometry_projectiles_attack" or "geometry_projectiles_spell" or "monster_cast_ground_effect_location"
                or "summon_specific_monsters_on_target" or "summon_specific_monsters_in_front" or "leap_slam"
                or "effect_driven_attack" or "effect_driven_spell" or "geometry_spell_channelled" or "trigger_beam" => true,
            _ => Active.StartsWith("empty_action_", StringComparison.Ordinal),
        };

        /// <summary>The row of the highest level not above <paramref name="level"/> (the first without).</summary>
        public int[]? RowAt(int level) =>
            Levels.Length == 0 ? null : Levels.Where(r => r[0] <= level).DefaultIfEmpty(Levels[0]).MaxBy(r => r[0]);
    }

    /// <summary>Where a boss stands: a WorldAreas Id and its AreaLevel.</summary>
    public sealed record AreaEntry(string Area, int Level);

    /// <summary>A boss: its MonsterVarieties Id, row and Name, its areas, the QuestFlags Id its death sets (MonsterVarieties
    /// Questflag), BossHealthBar, its multipliers (percent) and its skills in GrantedEffects order.</summary>
    public sealed record Boss(string Id, int Row, string Name, IReadOnlyList<AreaEntry> Areas, string? KillFlag, bool Bar,
        int LifeMultiplier, int DamageMultiplier, IReadOnlyList<Skill> Skills)
    {
        /// <summary>The Actor skill id of a skill (GrantedEffects Id), as <see cref="Poe2Bosses.SkillsFor"/> numbers them;
        /// null when the boss has no such skill.</summary>
        public uint? SkillId(string effectId)
        {
            for (int k = 0; k < Skills.Count; k++)
                if (string.Equals(Skills[k].Id, effectId, StringComparison.Ordinal)) return ActorSkillsPoe2.FirstSkillId + (uint)k;
            return null;
        }
    }

    sealed record File_(List<Boss> Bosses);

    readonly Dictionary<string, Boss> _byId;
    readonly Dictionary<string, List<Boss>> _byArea;

    public Poe2Bosses(IEnumerable<Boss> bosses)
    {
        _byId = new(StringComparer.OrdinalIgnoreCase);
        _byArea = new(StringComparer.OrdinalIgnoreCase);
        foreach (var b in bosses)
        {
            _byId[b.Id] = b;
            foreach (var a in b.Areas)
                (_byArea.TryGetValue(a.Area, out var list) ? list : _byArea[a.Area] = []).Add(b);
        }
    }

    public static readonly Poe2Bosses Empty = new([]);

    public int Count => _byId.Count;
    public IEnumerable<Boss> All => _byId.Values;

    public Boss? Find(string? varietyId) => varietyId is not null && _byId.TryGetValue(varietyId, out var b) ? b : null;

    /// <summary>The bosses WorldAreas names for an area (its Id), in the file's order; one it names several times (the Red
    /// Vale's three Rust Kings) as often.</summary>
    public IReadOnlyList<Boss> InArea(string area) => _byArea.TryGetValue(area, out var list) ? list : [];

    const string RoomIcon = "/BossRoomMinimapIcon", RoomIconFolder = "/Objects";

    /// <summary>
    /// The spot each of an area's bosses takes, in their order: the first free one that is not another's room, null when
    /// none is left. A spot is a boss's room when the room's minimap icon stands there, which lies in the folder of the
    /// room's monster (Metadata/Monsters/Baron/Objects/BossRoomMinimapIcon: Count Geonor's). Ogham Manor's icons come
    /// Candlemass's first, its bosses Count Geonor first: each gets its own room, and the Putrid Wolf, which only comes
    /// from Geonor, none. A room of none of the bosses is anyone's (Doryani's names another Doryani).
    /// </summary>
    public static IReadOnlyList<(Boss Boss, (int X, int Y, float Angle)? Spot)> Assign(IReadOnlyList<Boss> bosses,
        IEnumerable<(int X, int Y, float Angle)> spots, IReadOnlyList<Poe2Areas.PlacedObject> objects)
    {
        var free = spots.ToList();
        var assigned = new List<(Boss, (int X, int Y, float Angle)?)>(bosses.Count);
        foreach (var boss in bosses)
        {
            int at = free.FindIndex(s => MayStand(boss, s, bosses, objects));
            assigned.Add((boss, at < 0 ? null : free[at]));
            if (at >= 0) free.RemoveAt(at);
        }
        return assigned;
    }

    // Whether a boss may stand at a spot: in its own room, or in one that is none of the others' either. The room of the
    // form a boss turns into is its own too.
    static bool MayStand(Boss boss, (int X, int Y, float Angle) spot, IReadOnlyList<Boss> bosses, IReadOnlyList<Poe2Areas.PlacedObject> objects)
    {
        if (objects.FirstOrDefault(o => (o.X, o.Y) == (spot.X, spot.Y) && o.Type.EndsWith(RoomIcon, StringComparison.Ordinal)) is not { } icon) return true;
        string folder = icon.Type[..^RoomIcon.Length];
        if (folder.EndsWith(RoomIconFolder, StringComparison.OrdinalIgnoreCase)) folder = folder[..^RoomIconFolder.Length];
        folder += "/";
        return Owns(boss) || !bosses.Any(Owns);
        bool Owns(Boss b) => b.Id.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            || InstanceSessionPoe2.BossScripts.Find(b.Id)?.NextVariety?.StartsWith(folder, StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>
    /// An area's objects with its bosses (<see cref="InArea"/>) added at <paramref name="spots"/> (<see cref="Assign"/>),
    /// except those the level places itself. Each gets an id of its own (<see cref="Poe2Areas.PlacedObject.Placement"/>:
    /// its variety and which of its listings it is). A boss in <paramref name="killed"/> is left out but keeps its spot,
    /// so the others stand where they stood before. A boss there was no spot for takes that of another killed one, unless
    /// it is another's room: the King in the Mists' second form in the arena's one spot.
    /// </summary>
    /// <param name="killed">The bosses killed in this instance as <see cref="InstanceSessionPoe2.OnBossKilled"/> named
    /// them: by placement, or by variety, which leaves out every one of it.</param>
    public IReadOnlyList<Poe2Areas.PlacedObject> Place(string area, IReadOnlyList<Poe2Areas.PlacedObject> objects,
        IEnumerable<(int X, int Y, float Angle)> spots, IReadOnlySet<string> killed, Action<string>? log = null)
    {
        Boss[] bosses = [.. InArea(area).Where(b => !objects.Any(o => string.Equals(o.Type, b.Id, StringComparison.OrdinalIgnoreCase)))];
        var left = new List<(string Variety, (int X, int Y, float Angle) Spot)>();
        var waiting = new List<(Boss Boss, string Placement)>();
        var listed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var added = new List<Poe2Areas.PlacedObject>();
        void Add(Boss boss, string placement, (int X, int Y, float Angle) spot)
        {
            added.Add(new(boss.Id, null, null, spot.X, spot.Y, spot.Angle, Placement: placement));
            log?.Invoke($"boss {boss.Name} at ({spot.X}, {spot.Y})");
        }
        foreach (var (boss, own) in Assign(bosses, spots, objects))
        {
            int n = listed[boss.Id] = listed.GetValueOrDefault(boss.Id) + 1;
            string placement = $"{boss.Id}#{n}";
            if (killed.Contains(placement) || killed.Contains(boss.Id))
            {
                log?.Invoke($"{boss.Name} already killed in this instance");
                if (own is { } spot) left.Add((boss.Id, spot));
            }
            else if (own is { } spot) Add(boss, placement, spot);
            else waiting.Add((boss, placement));
        }
        foreach (var (boss, placement) in waiting)
        {
            int at = left.FindIndex(l => l.Variety != boss.Id && MayStand(boss, l.Spot, bosses, objects));
            if (at < 0) { log?.Invoke($"no spot for {boss.Name} ({boss.Id}): not placed"); continue; }
            Add(boss, placement, left[at].Spot);
            left.RemoveAt(at);
        }
        return added.Count == 0 ? objects : [.. objects, .. added];
    }

    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, NumberHandling = JsonNumberHandling.AllowReadingFromString };

    /// <summary>The table from data/poe2/bosses.json, or <see cref="Empty"/> without the file.</summary>
    public static Poe2Bosses Load(string path = DefaultPath) =>
        File.Exists(path) ? Parse(File.ReadAllText(path)) : Empty;

    public static Poe2Bosses Parse(string json) =>
        new(JsonSerializer.Deserialize<File_>(json, JsonOptions)?.Bosses ?? []);

    /// <summary>
    /// The boss's Actor skill records at a level: every skill of <see cref="Boss.Skills"/>, in order, from
    /// <see cref="ActorSkillsPoe2.FirstSkillId"/> (0x102) on, each with its rows (the GESSPL row per AdditionalStatSets
    /// entry, the minion list for a MinionType: a record missing either stopped the client, wave 23), the first carrying
    /// <paramref name="attack"/>'s numbers as a monster's melee does, and a projectile skill its stat set (<see
    /// cref="Poe2SkillRecordStats"/>: without it the client fires no projectile). A skill without level rows is skipped
    /// but keeps its number (its id is never used for an action).
    /// </summary>
    public static IReadOnlyList<GrantedSkillPoe2> SkillsFor(Boss boss, int level, Poe2Monsters.Attack? attack)
    {
        var skills = new List<GrantedSkillPoe2>();
        for (int k = 0; k < boss.Skills.Count; k++)
        {
            if (boss.Skills[k].RowAt(level) is not { } row) continue;
            var stats = attack is { } a ? Poe2StartingSkills.WeaponStats(a.MinimumDamage, a.MaximumDamage, a.AttackMs, a.Reach) : null;
            skills.Add(new GrantedSkillPoe2(ActorSkillsPoe2.FirstSkillId + (uint)k, (uint)row[1], (uint)Math.Max(0, row[2]),
                AdditionalStatSetRows: row.Length > 3 ? [.. row.Skip(3).Select(r => (uint)Math.Max(0, r))] : null,
                Minion: boss.Skills[k].Minion, Stats: skills.Count == 0 ? stats : null,
                SkillStats: boss.Skills[k].RecordStats() is { Count: > 0 } own ? own : null));
        }
        return skills;
    }
}

/// <summary>The bosses killed in each area instance, as <see cref="InstanceSessionPoe2.OnBossKilled"/> names them, for
/// <see cref="Poe2Bosses.Place"/> on the next entry. Thread-safe.</summary>
public sealed class Poe2BossKills
{
    private readonly Dictionary<string, HashSet<string>> _killed = new(StringComparer.Ordinal);

    public void Add(string instance, string boss)
    {
        lock (_killed)
            (_killed.TryGetValue(instance, out var set) ? set : _killed[instance] = new(StringComparer.OrdinalIgnoreCase)).Add(boss);
    }

    /// <summary>The bosses killed in the instance so far (a copy).</summary>
    public IReadOnlySet<string> In(string instance)
    {
        lock (_killed) return new HashSet<string>(_killed.GetValueOrDefault(instance) ?? [], StringComparer.OrdinalIgnoreCase);
    }
}
