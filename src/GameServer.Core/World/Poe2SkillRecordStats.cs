namespace GameServer.Core.World;

/// <summary>
/// The stats a monster's or boss's projectile skill carries in its Actor skill record (PORTING-POE2.md, "Monster
/// projectiles and other delivered effects", *Why no monster projectile was drawn*). Steam build 26744644, static.
/// <para>
/// The client takes a skill's stats from its record only: the record reader <c>0x1421991a0</c> builds the skill's stats
/// object (vtable <c>0x143595e50</c>, <c>0x1426befd0</c>) from the record's compact list over the owner's stats, and its
/// lookup <c>0x1426bf120</c> is a binary search of that list, then the parent's. An action's stats (<c>0x141980e30</c>)
/// are that object unless the action has its own (<c>+0x1e8</c>, which only the server side fills: <c>0x141982140</c>
/// returns at once when the client flag <c>0x1445e25c5</c> is set). Nothing on the way reads the skill's
/// GrantedEffectStatSets: the client's skill stat builder (<c>0x141e96660</c>) runs for preloading only (the monster
/// variety's resource list <c>0x141d9f780</c> → <c>0x141da0920</c>). So a record without its stats is a skill with none.
/// </para>
/// <para>
/// Every monster projectile goes through ProjectileAction OnContact <c>0x141b190f0</c> → the volley <c>0x141b19bd0</c>,
/// which fires nothing when its count is 0 (<c>0x141b19c93</c>): <c>number_of_projectiles_override</c>, else vtable
/// <c>+0x918</c> → <c>0x141b1b390</c> = max(<c>object_innate_minimum_number_of_projectiles_to_fire_is_1</c> ≠ 0,
/// <c>virtual_base_number_of_projectiles</c> + the additional projectiles (<c>0x141b1b230</c>)). The player fires
/// because Character.ot's Stats have <c>object_innate_minimum_number_of_projectiles_to_fire_is_1 = 1</c>; Monster.ot has
/// no such stat (only RogueExileBase.ot sets it), and our records carried no projectile stat, so every monster volley
/// was empty: Beira's shards, the Flesh Larva's shell, and every other monster projectile, while the hits still landed
/// from the server. The projectile's type comes from the record too: MonsterProjectileSpell's factory reads
/// <c>monster_projectile_variation</c> at <c>0x14144a526</c> (MonsterProjectileWeapon's <c>+0x7b8</c> at
/// <c>0x141bfac42</c>), MonsterMortar its <c>skill_behaviour_variation</c> (<c>0x141beb1b0</c>).
/// </para>
/// <para>
/// What the record carries (what GGG's server sends, as it sends a skill's final stats: PoE1's tooltips show the
/// record's stats too): the stat set's constant stats and its implicit flags (1), the three GrantedEffects columns the
/// skill stat builder turns into stats when they are not 0 (+0x9b → <c>skill_behaviour_variation</c> at
/// <c>0x141e9699f</c>, +0x9f → <c>skill_art_variation</c> at <c>0x141e9696a</c>, +0xa3 → <c>damage_hit_effect_index</c>
/// at <c>0x141e969c3</c>), and the two virtual stats the volley's count needs, as the client's own calculators make
/// them: <c>skill_fires_projectiles</c> (<c>0x14238fd10</c>, registered at <c>0x1400d4fe0</c>:
/// <c>skill_projectiles_are_arrows</c> or <c>base_is_projectile</c> or <c>show_number_of_projectiles</c>) and
/// <c>virtual_base_number_of_projectiles</c> (<c>0x142339540</c>, registered at <c>0x1400ba520</c>: 0 unless the skill
/// fires projectiles; with <c>lightning_strike_base_number_of_projectiles_per_power_charge</c>, max(0, removed power
/// charges × it + <c>base_number_of_projectiles</c>), a monster removing none; else max(1, <c>base_number_of_projectiles</c>)).
/// Not computed: <c>unscaled_number_of_additional_projectiles</c> (the virtual <c>0x141b1b230</c> adds from
/// <c>number_of_additional_projectiles</c>; its calculator is not decoded), so a skill with additional projectiles fires
/// its base count.
/// </para>
/// <para>
/// Only for the skills whose action fires projectiles (the calculator's rule above, or the MonsterMortar classes);
/// <c>Game_POE2_PROJECTILE_SKILL_STATS=0</c> sends none, as before.
/// </para>
/// <para>
/// The geometry kinds (<see cref="GeometryKinds"/>) carry the same (stat set, flags, the three GrantedEffects columns):
/// their action finds its Geometry row by <c>skill_behaviour_variation</c> and reads <c>geometry_attack_arc_angle</c>
/// (0x1419a0090) and its area factor <c>total_skill_area_of_effect_radius_+%_including_final</c> (0x14197cec0) from the
/// record, so a record without them drew every slam, cone and wave with the GeometryAttack row whose Id is 0 (PORTING-POE2.md,
/// "GeometryAttack and GeometrySpell: the record and the shape"). <c>Game_POE2_GEOMETRY_SKILL_STATS=0</c> sends none.
/// </para>
/// </summary>
public static class Poe2SkillRecordStats
{
    /// <summary>Whether projectile skills' records carry their stats (env <c>Game_POE2_PROJECTILE_SKILL_STATS</c>, on unless
    /// "0").</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PROJECTILE_SKILL_STATS") != "0";

    /// <summary>The ActiveSkills kinds of the client's MonsterMortar class (ActionTypes "MonsterMortar", id 0x8af4).</summary>
    public static readonly IReadOnlySet<string> MortarKinds = new HashSet<string>(StringComparer.Ordinal) { "monster_mortar", "monster_mortar_attack" };

    /// <summary><c>skill_fires_projectiles</c> as the client's calculator <c>0x14238fd10</c> makes it from the stat set
    /// (<c>skill_projectiles_are_arrows</c> is virtual, never in a stat set).</summary>
    public static bool FiresProjectiles(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags) =>
        Has(stats, flags, "base_is_projectile") || Has(stats, flags, "show_number_of_projectiles");

    /// <summary><c>virtual_base_number_of_projectiles</c> as the client's calculator <c>0x142339540</c> makes it.</summary>
    public static int VirtualBaseNumberOfProjectiles(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags)
    {
        if (!FiresProjectiles(stats, flags)) return 0;
        int b = Value(stats, flags, "base_number_of_projectiles");
        // effective_removed_power_charges_count × the per-charge count + the base; a monster's skill removes none.
        return Value(stats, flags, "lightning_strike_base_number_of_projectiles_per_power_charge") != 0 ? Math.Max(0, b) : Math.Max(1, b);
    }

    /// <summary>Whether geometry skills' records carry their stats (env <c>Game_POE2_GEOMETRY_SKILL_STATS</c>, on unless
    /// "0"; PORTING-POE2.md, "GeometryAttack and GeometrySpell: the record and the shape").</summary>
    public static bool GeometryEnabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_GEOMETRY_SKILL_STATS") != "0";

    /// <summary>
    /// The ActiveSkills kinds whose client action finds its row by the record's <c>skill_behaviour_variation</c> (stat
    /// 0x1733) in a Geometry table: ActionTypes 241 "GeometryAttack" / 242 "GeometrySpell" (the Geometry class, creator
    /// 0x14147e330, the row lookup at 0x141999054, GeometryAttack), 297 "GeometryTrigger" (creator 0x1413fbfa0, its lookup
    /// at 0x1413fc0ef), 292 / 293 "GeometryProjectiles(Attack)" and 366 / 367 "GeometryMortars(Attack)". Without the stat
    /// every one of them reads the row whose Id is 0, whatever the skill.
    /// </summary>
    public static readonly IReadOnlySet<string> GeometryKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        "geometry_attack", "geometry_spell", "geometry_spell_channelled", "geometry_attack_channelled", "geometry_trigger",
        "geometry_trigger_attack", "geometry_projectiles_attack", "geometry_projectiles_spell",
        "geometry_projectiles_attack_channelled", "geometry_mortars_spell", "geometry_mortars_attack",
    };

    /// <summary>
    /// <c>total_skill_area_of_effect_+%_including_final</c> as the client's calculator <c>0x1422e7b50</c> (registered at
    /// <c>0x1400a5100</c>) makes it: round((100 + skill_area_of_effect_+%) × max(0, (100 + skill_area_of_effect_+%_final) /
    /// 100) − 100), in single precision, rounded half away from zero. skill_area_of_effect_+% is the virtual sum of
    /// <c>0x1422e5410</c>, which adds <c>base_skill_area_of_effect_+%</c> as it is (<c>0x1422e690a</c>); its other terms are
    /// stats no monster skill's set has.
    /// </summary>
    public static int TotalAreaPercent(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags)
    {
        float more = MathF.Max(0, (Value(stats, flags, "skill_area_of_effect_+%_final") + 100) / 100f);
        return RoundAway((Value(stats, flags, "base_skill_area_of_effect_+%") + 100) * more - 100);
    }

    /// <summary>
    /// <c>total_skill_area_of_effect_radius_+%_including_final</c>, the Geometry action's area factor (<c>0x14197cec0</c>:
    /// (100 + it) / 100), as the client's calculator <c>0x1422e7c70</c> (registered at <c>0x1400a5160</c>) makes it:
    /// round(isqrt(100 × max(0, 100 + <see cref="TotalAreaPercent"/>)) (<c>0x141979980</c>) × max(0, (100 +
    /// active_skill_area_of_effect_radius_+%_final) / 100) × max(0, (100 + blight_tower_skill_area_of_effect_radius_+%_final)
    /// / 100) − 100).
    /// </summary>
    public static int TotalAreaRadiusPercent(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags)
    {
        int area = Math.Max(0, TotalAreaPercent(stats, flags) + 100);
        float blight = MathF.Max(0, (Value(stats, flags, "blight_tower_skill_area_of_effect_radius_+%_final") + 100) / 100f);
        float radius = MathF.Max(0, (Value(stats, flags, "active_skill_area_of_effect_radius_+%_final") + 100) / 100f);
        return RoundAway(ISqrt((uint)area * 100) * radius * blight - 100);
    }

    // 0x141979980: the integer square root (floor).
    static uint ISqrt(uint n)
    {
        uint r = (uint)Math.Sqrt(n);
        while (r * r > n) r--;
        while ((r + 1) * (r + 1) <= n) r++;
        return r;
    }

    // The calculators' rounding: x − ½ below 0, else x + ½, truncated (cvttss2si).
    static int RoundAway(float x) => (int)(x < 0 ? x - 0.5f : x + 0.5f);

    /// <summary>The record stats of a skill (empty unless it fires projectiles, is a mortar or a geometry kind, or when
    /// off). <paramref name="skillId"/>, <paramref name="artVariation"/> and <paramref name="hitEffect"/> are GrantedEffects
    /// +0x9b / +0x9f / +0xa3; <paramref name="mortarVariation"/> is monster-skills.json's mortar row (the skill's
    /// skill_behaviour_variation, else its SkillID), for a file written before "skillId". A geometry skill also carries
    /// <see cref="TotalAreaPercent"/> and <see cref="TotalAreaRadiusPercent"/> when not 0 (its area factor).</summary>
    public static IReadOnlyList<(uint Key, int Value)> For(string active, IReadOnlyDictionary<string, int>? stats,
        IReadOnlyCollection<string>? flags, int skillId = 0, int artVariation = 0, int hitEffect = 0, int? mortarVariation = null)
    {
        bool fires = FiresProjectiles(stats, flags);
        bool geometry = GeometryEnabled && GeometryKinds.Contains(active);
        if (!(Enabled && (fires || MortarKinds.Contains(active)) || geometry)) return [];
        var keys = Poe2SkillStatKeys.ByName;
        var list = new List<(uint Key, int Value)>();
        var seen = new HashSet<uint>();
        void Add(string name, int value)
        {
            if (keys.TryGetValue(name, out uint key) && seen.Add(key)) list.Add((key, value));
        }
        foreach (var (name, value) in stats ?? new Dictionary<string, int>()) Add(name, value);
        foreach (string flag in flags ?? []) Add(flag, 1);
        int behaviour = skillId != 0 ? skillId : mortarVariation ?? 0;
        if (behaviour != 0) Add("skill_behaviour_variation", behaviour);
        if (artVariation != 0) Add("skill_art_variation", artVariation);
        if (hitEffect != 0) Add("damage_hit_effect_index", hitEffect);
        if (fires && Enabled)
        {
            Add("skill_fires_projectiles", 1);
            Add("virtual_base_number_of_projectiles", VirtualBaseNumberOfProjectiles(stats, flags));
        }
        if (geometry)
        {
            if (TotalAreaPercent(stats, flags) is int area and not 0) Add("total_skill_area_of_effect_+%_including_final", area);
            if (TotalAreaRadiusPercent(stats, flags) is int radius and not 0) Add("total_skill_area_of_effect_radius_+%_including_final", radius);
        }
        return list;
    }

    static bool Has(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags, string name) =>
        Value(stats, flags, name) != 0;

    static int Value(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags, string name) =>
        stats is not null && stats.TryGetValue(name, out int v) ? v : flags is not null && flags.Contains(name) ? 1 : 0;
}
