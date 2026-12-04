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
/// And <c>unscaled_number_of_additional_projectiles</c> when it is not 0 (its calculator 0x142338b80, which 0x141b1b230
/// adds to the base: <see cref="Poe2ProjectileCount"/>), so a skill with <c>number_of_additional_projectiles</c> (98 monster
/// skills, the Fungus Behemoth's three shells, Balbala's six glaives) fires them all.
/// </para>
/// The stat set's stats and the projectile count go only to the skills whose action fires projectiles (the calculator's
/// rule above, or the MonsterMortar classes). The three variation stats go to every skill that has them
/// (<see cref="VariationStats"/>, 2026-12-04): every action class that works from a row of its own table finds that row
/// through <c>skill_behaviour_variation</c> in the action's stats, so without it the client's action has no row: the
/// GeometryAttack / GeometrySpell base constructor <c>0x141998e60</c> (stat 0x1733 at <c>0x141998ee5</c>, the row
/// lookup <c>0x1423e9a10</c>, its art and shape from the row's +0xc8), ExecuteGEAL (constructor <c>0x1419d5190</c>: 0x1733
/// at <c>0x1419d51fe</c> as text, the ExecuteGEAL Id, its row at +0x418; its preload <c>0x1419d5380</c> the same for the
/// row's MiscAnimated: Beira's EGCarrionCroneRevive, Id "1108", plays CarrionCroneReviveWave, magic_wave.ao),
/// MoveDaemon (factory <c>0x141ce8780</c>, row at +0x418), GeometryTrigger and SpawnObject (PORTING-POE2.md wave 76).
/// A triggered part the server starts on the client (S→C 0x1f9) drew nothing without it.
/// <c>Game_POE2_PROJECTILE_SKILL_STATS=0</c> sends none, as before 2026-12-03.
/// </summary>
public static class Poe2SkillRecordStats
{
    /// <summary>Whether projectile skills' records carry their stats (env <c>Game_POE2_PROJECTILE_SKILL_STATS</c>, on unless
    /// "0").</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PROJECTILE_SKILL_STATS") != "0";

    /// <summary>Whether every skill's record carries its GrantedEffects variations (skill_behaviour_variation,
    /// skill_art_variation, damage_hit_effect_index), not only a projectile or mortar skill's (env
    /// <c>Game_POE2_SKILL_VARIATION_STATS</c>, on unless "0").</summary>
    public static bool VariationStats { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_SKILL_VARIATION_STATS") != "0";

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

    /// <summary>The record stats of a skill (empty unless it fires projectiles or is a mortar, or when off).
    /// <paramref name="skillId"/>, <paramref name="artVariation"/> and <paramref name="hitEffect"/> are GrantedEffects
    /// +0x9b / +0x9f / +0xa3; <paramref name="mortarVariation"/> is monster-skills.json's mortar row (the skill's
    /// skill_behaviour_variation, else its SkillID), for a file written before "skillId".</summary>
    public static IReadOnlyList<(uint Key, int Value)> For(string active, IReadOnlyDictionary<string, int>? stats,
        IReadOnlyCollection<string>? flags, int skillId = 0, int artVariation = 0, int hitEffect = 0, int? mortarVariation = null,
        IReadOnlyCollection<string>? types = null)
    {
        bool fires = FiresProjectiles(stats, flags), shells = fires || MortarKinds.Contains(active);
        bool variations = VariationStats && (skillId != 0 || artVariation != 0 || hitEffect != 0);
        if (!Enabled || !(shells || variations)) return [];
        var keys = Poe2SkillStatKeys.ByName;
        var list = new List<(uint Key, int Value)>();
        var seen = new HashSet<uint>();
        void Add(string name, int value)
        {
            if (keys.TryGetValue(name, out uint key) && seen.Add(key)) list.Add((key, value));
        }
        if (shells)
        {
            foreach (var (name, value) in stats ?? new Dictionary<string, int>()) Add(name, value);
            foreach (string flag in flags ?? []) Add(flag, 1);
        }
        int behaviour = skillId != 0 ? skillId : mortarVariation ?? 0;
        if (behaviour != 0) Add("skill_behaviour_variation", behaviour);
        if (artVariation != 0) Add("skill_art_variation", artVariation);
        if (hitEffect != 0) Add("damage_hit_effect_index", hitEffect);
        if (fires)
        {
            Add("skill_fires_projectiles", 1);
            Add("virtual_base_number_of_projectiles", VirtualBaseNumberOfProjectiles(stats, flags));
            if (AdditionalCount && Poe2ProjectileCount.UnscaledAdditionalProjectiles(Poe2ProjectileCount.Stats(stats, flags, types)) is not 0 and var more)
                Add("unscaled_number_of_additional_projectiles", more);
        }
        return list;
    }

    /// <summary>Whether a record also carries <c>unscaled_number_of_additional_projectiles</c> (and the player's
    /// projectile gems their count, <see cref="PlayerProjectileStats"/>): env <c>Game_POE2_PROJECTILE_COUNT</c>, on unless
    /// "0".</summary>
    public static bool AdditionalCount { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PROJECTILE_COUNT") != "0";

    /// <summary>The stats of a player's gem projectile skill whose fan and count the client reads from the record (the
    /// release, the fan, the count's virtuals): the gem's own values of <see cref="PlayerRecordStatNames"/> and the
    /// virtuals made from them with the supports' additional projectiles (<paramref name="supportAdditional"/>), so the
    /// client's volley fires what the server flies. Empty unless the stat set fires projectiles, or when off.</summary>
    public static IReadOnlyList<(uint Key, int Value)> PlayerProjectileStats(IReadOnlyDictionary<string, int>? stats,
        IReadOnlyCollection<string>? flags, IReadOnlyCollection<string>? types, int supportAdditional)
    {
        if (!Enabled || !AdditionalCount || !FiresProjectiles(stats, flags)) return [];
        var extra = supportAdditional != 0 ? new Dictionary<string, int> { ["number_of_additional_projectiles"] = supportAdditional } : null;
        var view = Poe2ProjectileCount.RecordView(Poe2ProjectileCount.Stats(stats, flags, types, extra), innateMinimum: false);
        var keys = Poe2SkillStatKeys.ByName;
        var list = new List<(uint Key, int Value)>();
        foreach (string name in PlayerRecordStatNames)
            if (view(name) is not 0 and var v && keys.TryGetValue(name, out uint key)) list.Add((key, v));
        return list;
    }

    /// <summary>What a player's projectile record carries (each when not 0): the count's virtuals and inputs
    /// (0x141b1b390), the release's flags and offsets (0x141b19860 / 0x141b19bd0) and the fan's (0x141b29270 → 0x141b359d0).</summary>
    public static readonly IReadOnlyList<string> PlayerRecordStatNames =
    [
        "skill_fires_projectiles", "virtual_base_number_of_projectiles", "unscaled_number_of_additional_projectiles",
        "number_of_projectiles_override", "number_of_projectiles_does_not_get_modified", "modifiers_to_projectile_count_do_not_apply",
        "projectile_uses_contact_position", "projectile_uses_contact_direction", "maintain_projectile_direction_when_using_contact_position",
        "projectiles_not_offset", "projectile_firing_forward_distance_override", "minimum_projectile_target_distance_+",
        "total_projectile_spread_angle_override", "multiple_projectiles_projectile_spread_+%", "fixed_projectile_spread",
        "projectile_remove_default_spread", "minimum_per_projectile_spread_angle_degrees", "reverse_projectile_spread",
    ];

    static bool Has(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags, string name) =>
        Value(stats, flags, name) != 0;

    static int Value(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags, string name) =>
        stats is not null && stats.TryGetValue(name, out int v) ? v : flags is not null && flags.Contains(name) ? 1 : 0;
}
