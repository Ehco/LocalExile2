using System.Text.Json;

namespace GameServer.Core.World;

/// <summary>
/// PoE2's skill gems and uncut gems (PORTING-POE2.md, wave 30), from data/poe2/gems.json (scripts/re/poe2/gems.py): a
/// gem's base item, colour, kind, level requirement, its granted effect and, per gem level, the GrantedEffectsPerLevel
/// row and the GrantedEffectStatSetsPerLevel rows the Actor's skill record refers to. An uncut gem is cut into a skill
/// gem of its tier's level by the gem window. Each class starts with a gem (Characters StartSkillGem: Rolling Slam for
/// the Warrior, Spark for the Sorceress ...).
/// </summary>
public sealed class Poe2Gems
{
    /// <param name="Minion">The effect has a MinionType: its Actor skill record has a minion list.</param>
    /// <param name="CastMs">GrantedEffects CastTime (a spell's base cast time; 0 for most attacks).</param>
    /// <param name="Types">The ActiveSkill's ActiveSkillTypes ids (Spell, Projectile, Area, Nova, Channel, ...).</param>
    /// <param name="Weapon">The ActiveSkill's WeaponRequirements (ActiveSkillWeaponRequirement row), null for none.</param>
    /// <param name="Sets">The effect's stat sets' constant part (its StatSet first, then its AdditionalStatSets).</param>
    public sealed record Effect(int Row, string Id, uint Hash, string? ActiveSkill, string? SkillName, bool Minion = false,
        int CastMs = 0, IReadOnlyList<string>? Types = null, int? Weapon = null, IReadOnlyList<StatSet>? Sets = null)
    {
        /// <summary>Whether the skill has an ActiveSkillTypes entry (case-sensitive, as the table spells them).</summary>
        public bool Is(string type) => Types?.Contains(type) == true;
    }

    /// <summary>One of an effect's stat sets: GrantedEffectStatSets Id, its implicit stats (flags such as
    /// base_is_projectile, always_pierce, is_area_damage) and its constant stats by Stats Id.</summary>
    public sealed record StatSet(string Id, IReadOnlyList<string> Flags, IReadOnlyDictionary<string, int> Stats);

    /// <summary>A stat set's values at a gem level: <paramref name="Set"/> is its index in <see cref="Effect.Sets"/>;
    /// its level stats (AdditionalStats by Stats Id), its resolved base damage by element ("physical", "fire", "cold",
    /// "lightning", "chaos"; the tooltip's numbers), its damage over time per minute by element and its BaseMultiplier
    /// (1/10000: an attack's share of the weapon hit).</summary>
    public sealed record LevelSet(int Set, IReadOnlyDictionary<string, int> Stats,
        IReadOnlyDictionary<string, (int Min, int Max)> Damage, IReadOnlyDictionary<string, int> Dot, int Multiplier = 0, int SpellCrit = 0);

    /// <summary>One gem level: the GEPL row and the GESSPL rows (the effect's StatSet first, then its AdditionalStatSets),
    /// and its <see cref="Combat"/> values when gems.json has them.</summary>
    public sealed record Level(int GemLevel, uint EffectsPerLevelRow, IReadOnlyList<uint> StatSetRows, Combat? Combat = null);

    /// <summary>A gem level's combat values (gems.py): the main stat set's total_attack_time_+_ms and
    /// attack_maximum_action_distance_+ (game units), and the hits in the order they land (Rolling Slam: the first slam,
    /// then the second). A minion skill's level also has its minions' level (MinionGemLevelScaling), how many may be out
    /// (its MinionType's LimitStat) and their duration (base_skill_effect_duration, ms); 0 when gems.json has none.
    /// <paramref name="ActionTimeMultiplier"/>: the supports' factor of the action time (Rapid Attacks I: 1 / 1.15), set
    /// by <c>InstanceGemsPoe2.Supported</c>.</summary>
    /// <remarks>K0's skill engine values: GEPL Cooldown (ms), StoredUses, Reservation (spirit), AttackSpeedMultiplier (%)
    /// and the level's stat sets (<see cref="LevelSet"/>, in the order of the record's rows).</remarks>
    public sealed record Combat(int AddedAttackMs, int AddedReach, IReadOnlyList<Hit> Hits, int Mana = 0,
        int MinionLevel = 0, int MinionLimit = 0, int DurationMs = 0, Support? Support = null,
        int CooldownMs = 0, int Uses = 0, int Spirit = 0, int AttackSpeed = 0, IReadOnlyList<LevelSet>? Sets = null,
        Shot? Shot = null, double ActionTimeMultiplier = 1)
    {
        /// <summary>GrantedEffectsPerLevel Reservation (<see cref="Spirit"/>): the Spirit a persistent skill takes while
        /// active (Skeletal Warrior 60 per minion past the free ones, Herald of Ash 30); 0 for a skill that reserves none.</summary>
        public int Reservation => Spirit;

        /// <summary>The mana a minute of the skill costs (gems.py "manaPerMinute", CostTypes ManaPerMinute: 34 skills, mostly
        /// channels), beside <see cref="Mana"/> a use; 0 without, and with a gems.json older than the value. Only Cyclone's is
        /// charged.</summary>
        public int ManaPerMinute { get; init; }

        /// <summary>Secondary effect used by a placed totem, distinct from a crossbow clip.</summary>
        public Shot? Totem { get; init; }

        /// <summary>A spell's (or a warcry's secondary) base damage at this level, the two BaseResolvedValues of its
        /// minimum / maximum base damage stats (gems.py "baseDamage": Detonate Dead 19–28 at level 1); 0 without.</summary>
        public int BaseMinimum { get; init; }
        public int BaseMaximum { get; init; }

        /// <summary>The main stat set's stats the server reads for minions, curses, offerings, persistent buffs and
        /// warcries (gems.py K3_STATS: constants and the level's own); empty without them.</summary>
        public IReadOnlyDictionary<string, int> Stats { get; init; } = new Dictionary<string, int>();

        /// <summary>A stat of <see cref="Stats"/>, or <paramref name="fallback"/>.</summary>
        public int Stat(string id, int fallback = 0) => Stats.TryGetValue(id, out int v) ? v : fallback;
    }

    /// <summary>A crossbow ammo gem's shot at a gem level (gems.py "shot"): the effect that fires the loaded bolts, its
    /// GEPL and GESSPL rows, its combat values, the bolts a load gives and the load's time (ms). AttackSpeed (K0's
    /// "attackSpeed", K2's "speed": the same GrantedEffectsPerLevel AttackSpeedMultiplier, in percent: −40 attacks at 60 %
    /// of the weapon's speed, Boneshatter).</summary>
    public sealed record Shot(int EffectRow, string Id, uint EffectsPerLevelRow, IReadOnlyList<uint> StatSetRows,
        Combat Combat, int Bolts, int LoadMs);

    /// <summary>What a support gem's level does to the skill it supports, as the server applies it (gems.py
    /// <c>support</c>): GrantedEffectsPerLevel CostMultiplier in percent (Magnified Area 130), the combined "more damage"
    /// percent of its unconditional support_*damage_+%_final stats (Brutality 25, Multishot −35), its
    /// base_skill_area_of_effect_+% (Magnified Area 35) and its support_*cost_+%_final (Efficiency −30).</summary>
    public sealed record Support(int CostMultiplier = 100, int MoreDamage = 0, int AreaIncrease = 0, int CostFinal = 0);

    /// <summary>One hit: GESSPL BaseMultiplier in 1/10000 (−2500: 75 % of the damage, 5000: 150 %) and the area's radius
    /// in game units (0 without one). An attack's hit (K2, gems.py) also has its projectiles, the targets each pierces
    /// (<see cref="PierceAll"/> with always_pierce), chains, the stun multiplier (percent, more or less stun buildup) and
    /// <see cref="HitFlags"/>.</summary>
    public sealed record Hit(int Multiplier, int Radius, int Projectiles = 0, int Pierce = 0, int Chains = 0, int Stun = 0,
        HitFlags Flags = HitFlags.None);

    public const int PierceAll = 255;

    /// <summary>A hit's stat set flags (gems.py): it fires projectiles, deals area damage, is hidden from the gem's usage
    /// stats (a part that needs a condition, as Boneshatter's shockwave).</summary>
    [Flags]
    public enum HitFlags { None = 0, Projectile = 1, Area = 2, Hidden = 4 }

    /// <param name="GemType">SkillGems GemType (0 skill, 1 support, 2 spirit); -1 unknown, then <paramref name="Kind"/> decides.</param>
    /// <param name="Experience">ItemExperiencePerLevel Experience for levels 1, 2, … of the gem's ItemExperienceType
    /// (gems.json "experience"); null: <see cref="RegularExperience"/>.</param>
    public sealed record Gem(string Id, int Row, string Name, uint Hash, int SkillGemsRow, int GemEffectsRow, byte Colour,
        string Kind, int MinLevel, int Strength, int Dexterity, int Intelligence, Effect Effect, IReadOnlyList<Level> Levels,
        int GemType = -1, IReadOnlyList<int>? Experience = null, IReadOnlyList<string>? SkillTypes = null,
        IReadOnlyList<int>? Weapons = null)
    {
        /// <summary>Whether the gem's skill has the ActiveSkillTypes Id (gems.json "skillTypes"; false without them).</summary>
        public bool Is(string skillType) => SkillTypes?.Contains(skillType) == true;
        internal IReadOnlyDictionary<string, int>? RecordKeys { get; init; }

        /// <summary>A support gem's supports.json entry (its type expressions and level stats, wave 46 follow-up); null without it.</summary>
        public Poe2Supports.Support? SupportData { get; init; }

        /// <summary>A skill gem's supports.json entry (its ActiveSkillTypes); null without it.</summary>
        public Poe2Supports.Skill? SkillData { get; init; }

        /// <summary>The character level the gem needs by its item's level (gems.json "requiredLevels"); empty without it.</summary>
        public IReadOnlyList<(int GemLevel, int Character)> RequiredLevels { get; init; } = [];

        /// <summary>The character level the gem needs at a level, within the levels the item may have as the client looks
        /// it up (0x14290a450); null when gems.json does not say.</summary>
        public int? RequiredLevel(int gemLevel) => RequiredLevels.Count == 0 ? null
            : RequiredLevels[Math.Max(0, RequiredLevels.Count(r => r.GemLevel <= gemLevel) - 1)].Character;

        /// <summary>The level a socketed support of this gem has from its item's SkillGem i32 (<see cref="ItemExperience"/>:
        /// a support's i32 is its level): at least 1, at most the highest level its tables have.</summary>
        public int SupportLevel(int itemValue) =>
            Math.Clamp(itemValue, 1, Math.Max(1, SupportData?.MaxLevel ?? (Levels.Count > 0 ? Levels[^1].GemLevel : 1)));

        /// <summary>The gem's rows at a level: the highest level the table has up to it (the first one below the table).</summary>
        public Level? At(int level) => Levels.LastOrDefault(l => l.GemLevel <= level) ?? Levels.FirstOrDefault();

        /// <summary>The SkillGem item component's first i32 for this gem at a level (build 26744644, reader 0x1421f7690):
        /// a GemType 1 (support) gem takes it as its level; any other gem as experience, from which the client derives
        /// the level (0x1421f8730: the highest level whose threshold it reaches). Level 2 is 768, not 0 (level 1).</summary>
        public int ItemExperience(int level)
        {
            if (GemType == 1 || (GemType < 0 && Kind == SupportKind)) return Math.Max(1, level);
            var thresholds = Experience is { Count: > 0 } own ? own : RegularExperience;
            return thresholds[Math.Clamp(level, 1, thresholds.Count) - 1];
        }

        /// <summary>The level of this gem's item from its SkillGem i32, the inverse of <see cref="ItemExperience"/>: a
        /// support's own value, else the highest level whose threshold it reaches; at least 1.</summary>
        public int ItemLevel(int itemValue)
        {
            if (GemType == 1 || (GemType < 0 && Kind == SupportKind)) return Math.Max(1, itemValue);
            var thresholds = Experience is { Count: > 0 } own ? own : RegularExperience;
            return Math.Max(1, thresholds.Count(t => t <= itemValue));
        }
    }

    /// <summary>ItemExperiencePerLevel Experience for levels 1–20 of ItemExperienceTypes row 0 "PoE2GemProgressionRegular"
    /// (440 skill and 36 spirit gems: Unearth, Rolling Slam ...); used when gems.json has no "experience".</summary>
    public static readonly IReadOnlyList<int> RegularExperience = [0, 768, 9702, 67178, 243700, 824190, 2104945, 5520325,
        14891562, 36390616, 72329816, 140079525, 265807499, 488536627, 774300949, 1028313681, 1282326412, 1536339143,
        1790351874, 2044364605];

    public sealed record Uncut(string Id, int Row, string Name, uint Hash, int Tier, string Kind);

    public const string DefaultPath = "data/poe2/gems.json";
    public const string SkillKind = "skill", SupportKind = "support", SpiritKind = "spirit";

    readonly IReadOnlyDictionary<int, Gem> _byRow;
    readonly IReadOnlyDictionary<uint, Gem> _byHash;
    readonly IReadOnlyList<Uncut> _uncut;
    readonly IReadOnlyDictionary<string, int> _starting;

    /// <param name="starting">The classes' starting gems: the class's object type (Characters Id) → the gem's row.</param>
    public Poe2Gems(IReadOnlyList<Gem> gems, IReadOnlyList<Uncut> uncut, IReadOnlyDictionary<string, int>? starting = null)
    {
        _byRow = gems.GroupBy(g => g.Row).ToDictionary(g => g.Key, g => g.First());
        _byHash = gems.GroupBy(g => g.Hash).ToDictionary(g => g.Key, g => g.First());
        _uncut = uncut;
        _starting = starting ?? new Dictionary<string, int>();
    }

    public static readonly Poe2Gems Empty = new([], []);

    IReadOnlyDictionary<int, IReadOnlyList<int>> _tags = new Dictionary<int, IReadOnlyList<int>>();

    /// <summary>A gem's GemEffects GemTags rows (gems.json "tags": 0 fire, 1 cold, 2 lightning, 3 chaos, 4 spell, 30 physical,
    /// and <see cref="Poe2SkillKinds.AttackTag"/>), empty when the table has none.</summary>
    public IReadOnlyList<int> Tags(Gem gem) => _tags.GetValueOrDefault(gem.Row) ?? [];

    /// <summary>The same table with these tags (tests).</summary>
    public Poe2Gems WithTags(IReadOnlyDictionary<int, IReadOnlyList<int>> tags) => new(_byRow.Values.ToList(), _uncut, _starting) { _tags = tags, Triggers = Triggers };

    /// <summary>The gem a new character of a class (its object type, Characters Id) starts with, or null.</summary>
    public Gem? StartingGem(string characterId) => _starting.TryGetValue(characterId, out int row) ? FindRow(row) : null;

    public int Count => _byRow.Count;
    public IEnumerable<Gem> Gems => _byRow.Values;
    public IReadOnlyList<Uncut> UncutGems => _uncut;

    public Gem? FindRow(int row) => _byRow.GetValueOrDefault(row);
    public Gem? FindHash(uint hash) => _byHash.GetValueOrDefault(hash);
    public Uncut? UncutByHash(uint hash) => _uncut.FirstOrDefault(u => u.Hash == hash);

    /// <summary>The uncut gem of a kind and tier (the tiered "Uncut Skill Gem (Level n)" items), or null.</summary>
    public Uncut? UncutFor(string kind, int tier) => _uncut.FirstOrDefault(u => u.Kind == kind && u.Tier == tier);

    /// <summary>
    /// The gem the gem window's cut request names. Which key the client sends is not verified live (the builder
    /// 0x140a4ca20 sends the selected entry's +0x8c): the BaseItemTypes row is tried first, then the item HASH32, the
    /// SkillGems row and the GemEffects row. Null when none names a gem.
    /// </summary>
    public Gem? Resolve(uint key) =>
        FindRow((int)key) ?? FindHash(key)
        ?? _byRow.Values.FirstOrDefault(g => g.SkillGemsRow == key) ?? _byRow.Values.FirstOrDefault(g => g.GemEffectsRow == key);

    /// <summary>A socketed gem as the character record keeps it: the BaseItemTypes row in the low 16 bits, the gem
    /// level in the next 8, the skill slot in the top 7.</summary>
    public static int Encode(int row, int level, int slot) => (row & 0xffff) | (level & 0xff) << 16 | (slot & 0x7f) << 24;

    public static (int Row, int Level, int Slot) Decode(int value) => (value & 0xffff, (value >> 16) & 0xff, (value >> 24) & 0x7f);

    /// <summary>A support gem socketed in the skill gem of a slot, as the same list keeps it (wave 46): the top bit set,
    /// the BaseItemTypes row in the low 16 bits, the socket in bits 16–19, the gem level in bits 20–23, the skill slot in
    /// bits 24–30. Skill gem entries never have the top bit (<see cref="Encode"/>).</summary>
    public static int EncodeSupport(int row, int level, int slot, int socket) =>
        (row & 0xffff) | (socket & 0xf) << 16 | (level & 0xf) << 20 | (slot & 0x7f) << 24 | int.MinValue;

    public static bool IsSupport(int value) => value < 0;

    public static (int Row, int Level, int Slot, int Socket) DecodeSupport(int value) =>
        (value & 0xffff, (value >> 20) & 0xf, (value >> 24) & 0x7f, (value >> 16) & 0xf);

    /// <summary>The tables of <paramref name="path"/>, or <see cref="Empty"/> without the file. The support data of
    /// supports.json beside it (<see cref="Poe2Supports"/>, wave 46 follow-up) joins each gem when that file is there.</summary>
    public static Poe2Gems Load(string path = DefaultPath)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        var gems = WithSupports(LoadGems(path), Poe2Supports.Load(Path.Combine(folder, "supports.json")));
        if (!ReferenceEquals(gems, Empty)) gems.ClientTables = Poe2ClientTables.Load(folder);
        return gems;
    }

    public Poe2ClientTables ClientTables { get; private set; } = Poe2ClientTables.Empty;

    /// <summary>The gems with their supports.json entries (<see cref="Gem.SupportData"/>, <see cref="Gem.SkillData"/>).</summary>
    public static Poe2Gems WithSupports(Poe2Gems gems, Poe2Supports supports)
    {
        if (ReferenceEquals(supports, Poe2Supports.Empty)) return gems;
        return new([.. gems.Gems.Select(g => g with { SupportData = supports.SupportOf(g.Row), SkillData = supports.SkillOf(g.Row) })],
            gems._uncut, gems._starting) { _tags = gems._tags, Triggers = gems.Triggers };
    }

    internal readonly record struct TriggerDamage(int Scale, int Min, int Max);
    internal IReadOnlyDictionary<(string Id, int Level), TriggerDamage> Triggers { get; init; }
        = new Dictionary<(string, int), TriggerDamage>();

    internal static Dictionary<(string, int), TriggerDamage> ReadTriggers(JsonElement root)
    {
        var table = new Dictionary<(string, int), TriggerDamage>();
        if (!root.TryGetProperty("triggerDamage", out var triggers)) return table;
        foreach (var effect in triggers.EnumerateObject())
            foreach (var row in effect.Value.EnumerateObject())
            {
                if (!int.TryParse(row.Name, out int level) || level <= 0) continue;
                var values = row.Value;
                if (values.TryGetProperty("scale", out var scale) && scale.GetInt32() > 0)
                    table[(effect.Name, level)] = new(scale.GetInt32(), 0, 0);
                else if (values.TryGetProperty("min", out var min) && values.TryGetProperty("max", out var max)
                    && min.GetInt32() >= 0 && max.GetInt32() >= min.GetInt32() && max.GetInt32() < int.MaxValue)
                    table[(effect.Name, level)] = new(0, min.GetInt32(), max.GetInt32());
            }
        return table;
    }

    static Poe2Gems LoadGems(string path)
    {
        if (!File.Exists(path)) return Empty;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var gems = new List<Gem>();
        var tagsOf = new Dictionary<int, IReadOnlyList<int>>();
        var recordKeys = IntMap(doc.RootElement, "supportRecordKeys");
        foreach (var e in doc.RootElement.GetProperty("skills").EnumerateArray())
        {
            var fx = e.GetProperty("effect");
            var levels = e.GetProperty("levels").EnumerateArray()
                .Select(l => new Level(l[0].GetInt32(), l[1].GetUInt32(), [.. l[2].EnumerateArray().Select(r => r.GetUInt32())],
                    l.GetArrayLength() > 3 ? ReadCombat(l[3]) : null)).ToList();
            gems.Add(new Gem(Str(e, "id"), e.GetProperty("row").GetInt32(), Str(e, "name"), e.GetProperty("hash").GetUInt32(),
                Int(e, "skillGemsRow"), Int(e, "gemEffectsRow"), (byte)Int(e, "colour"), Str(e, "kind"), Int(e, "minLevel"),
                Int(e, "strength"), Int(e, "dexterity"), Int(e, "intelligence"),
                new Effect(Int(fx, "row"), Str(fx, "id"), fx.GetProperty("hash").GetUInt32(), NullableStr(fx, "activeSkill"), NullableStr(fx, "skillName"),
                    fx.TryGetProperty("minion", out var minion) && minion.ValueKind == JsonValueKind.True,
                    Int(fx, "castMs"),
                    fx.TryGetProperty("types", out var types) && types.ValueKind == JsonValueKind.Array
                        ? [.. types.EnumerateArray().Select(t => t.GetString() ?? "")] : null,
                    fx.TryGetProperty("weapon", out var weapon) && weapon.ValueKind == JsonValueKind.Number ? weapon.GetInt32() : null,
                    fx.TryGetProperty("sets", out var sets) && sets.ValueKind == JsonValueKind.Array
                        ? [.. sets.EnumerateArray().Select(s => new StatSet(Str(s, "id"),
                            s.TryGetProperty("flags", out var f) ? [.. f.EnumerateArray().Select(x => x.GetString() ?? "")] : [],
                            IntMap(s, "stats")))] : null),
                levels,
                e.TryGetProperty("gemType", out var gemType) && gemType.ValueKind == JsonValueKind.Number ? gemType.GetInt32() : -1,
                e.TryGetProperty("experience", out var xp) && xp.ValueKind == JsonValueKind.Array
                    ? xp.EnumerateArray().Select(x => x.GetInt32()).ToList() : null,
                // The skill types as gems.py writes them, or as the effect's "types" (K0's map writes them there).
                (e.TryGetProperty("skillTypes", out var gemTypes) || fx.TryGetProperty("types", out gemTypes)) && gemTypes.ValueKind == JsonValueKind.Array
                    ? gemTypes.EnumerateArray().Select(t => t.GetString() ?? "").ToList() : null,
                e.TryGetProperty("weapons", out var weapons) && weapons.ValueKind == JsonValueKind.Array
                    ? weapons.EnumerateArray().Select(w => w.GetInt32()).ToList() : null)
            {
                RecordKeys = recordKeys.Count > 0 ? recordKeys : null,
                RequiredLevels = e.TryGetProperty("requiredLevels", out var required) && required.ValueKind == JsonValueKind.Array
                    ? [.. required.EnumerateArray().Select(r => (r[0].GetInt32(), r[1].GetInt32())).OrderBy(r => r.Item1)] : [],
            });
            if (e.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
                tagsOf.TryAdd(gems[^1].Row, [.. tags.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetInt32())]);
        }
        var uncut = doc.RootElement.GetProperty("uncut").EnumerateArray()
            .Select(u => new Uncut(Str(u, "id"), Int(u, "row"), Str(u, "name"), u.GetProperty("hash").GetUInt32(), Int(u, "tier"), Str(u, "kind"))).ToList();
        var starting = new Dictionary<string, int>();
        if (doc.RootElement.TryGetProperty("starting", out var list))
            foreach (var s in list.EnumerateArray()) starting.TryAdd(Str(s, "character"), Int(s, "gem"));
        return new(gems, uncut, starting) { _tags = tagsOf, Triggers = ReadTriggers(doc.RootElement) };
    }

    static Shot? ReadChild(JsonElement c, string key) =>
        c.TryGetProperty(key, out var shot) && shot.ValueKind == JsonValueKind.Object
            ? new Shot(Int(shot, "effect"), Str(shot, "id"), shot.GetProperty("gepl").GetUInt32(),
                [.. shot.GetProperty("rows").EnumerateArray().Select(r => r.GetUInt32())], ReadCombat(shot), Int(shot, "bolts"),
                Int(shot, "loadMs"))
            : null;

    static Combat ReadCombat(JsonElement c) => new(Int(c, "attackMs"), Int(c, "reach"),
        c.TryGetProperty("hits", out var hits)
            ? [.. hits.EnumerateArray().Select(ReadHit)]
            : [], Int(c, "mana"), Int(c, "minionLevel"), Int(c, "minionLimit"), Int(c, "durationMs"),
        c.TryGetProperty("support", out var s) && s.ValueKind == JsonValueKind.Object
            ? new Support(s.TryGetProperty("costMultiplier", out _) ? Int(s, "costMultiplier") : 100, Int(s, "more"), Int(s, "area"), Int(s, "cost"))
            : null,
        Int(c, "cooldownMs"), Int(c, "uses"), c.TryGetProperty("spirit", out _) ? Int(c, "spirit") : Int(c, "reservation"),
        c.TryGetProperty("attackSpeed", out _) ? Int(c, "attackSpeed") : Int(c, "speed"),
        c.TryGetProperty("sets", out var sets) && sets.ValueKind == JsonValueKind.Array
            ? [.. sets.EnumerateArray().Select((l, i) => new LevelSet(l.TryGetProperty("set", out var at) ? at.GetInt32() : i, IntMap(l, "stats"),
                l.TryGetProperty("damage", out var d) && d.ValueKind == JsonValueKind.Object
                    ? d.EnumerateObject().ToDictionary(p => p.Name, p => (p.Value[0].GetInt32(), p.Value[1].GetInt32()))
                    : new Dictionary<string, (int, int)>(),
                IntMap(l, "dot"), Int(l, "multiplier"), Int(l, "spellCrit")))]
            : null,
        ReadChild(c, "shot"))
    {
        // K3: a spell's base damage and the stats the minion, curse and persistent skills read.
        BaseMinimum = c.TryGetProperty("baseDamage", out var bd) && bd.ValueKind == JsonValueKind.Array && bd.GetArrayLength() >= 2 ? bd[0].GetInt32() : 0,
        BaseMaximum = c.TryGetProperty("baseDamage", out var bx) && bx.ValueKind == JsonValueKind.Array && bx.GetArrayLength() >= 2 ? bx[1].GetInt32() : 0,
        Stats = IntMap(c, "stats"),
        ManaPerMinute = Int(c, "manaPerMinute"),
        Totem = ReadChild(c, "totem"),
    };

    // [multiplier, radius] (wave 30), then (K2) projectiles, pierce, chains, stun, flags when gems.json has them.
    static Hit ReadHit(JsonElement h)
    {
        int At(int i) => h.GetArrayLength() > i ? h[i].GetInt32() : 0;
        return new(At(0), At(1), At(2), At(3), At(4), At(5), (HitFlags)At(6));
    }

    static IReadOnlyDictionary<string, int> IntMap(JsonElement e, string name) =>
        e.TryGetProperty(name, out var m) && m.ValueKind == JsonValueKind.Object
            ? m.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number)
                .ToDictionary(p => p.Name, p => p.Value.TryGetInt32(out int v) ? v : (int)Math.Clamp(p.Value.GetDouble(), int.MinValue, int.MaxValue))
            : new Dictionary<string, int>();

    static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static string? NullableStr(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
}
