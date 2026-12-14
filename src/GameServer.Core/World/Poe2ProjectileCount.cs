namespace GameServer.Core.World;

/// <summary>
/// How many projectiles the PoE2 client's projectile action fires (Steam build 26744644, static; PORTING-POE2.md,
/// "Projectile count and monster projectile flight"). Every number is the client's, in its own order and precision.
/// <para><b>The volley</b> (0x141b19bd0): <c>number_of_projectiles_override</c> (0x16a8) when it is not 0, else the
/// action's vtable +0x918: the base action's 0x141b1b510 is <see cref="Count"/> (spread over the action's repeats when
/// its +0x508 is over 1, which a cast the server starts does not set); MonsterMortar's 0x141beae10 is 1 when its
/// MonsterMortar row's byte +0x38 is set, else the same. A count of 0 fires nothing (0x141b19c93).</para>
/// <para><b>The count</b> (0x141b1b390): b = <c>virtual_base_number_of_projectiles</c> (+ <c>base_number_of_arrows</c>
/// when the action is an attack, vtable +0x10 = 0, and <c>skill_projectiles_are_arrows</c>); m =
/// <c>object_innate_minimum_number_of_projectiles_to_fire_is_1</c> ≠ 0. With
/// <c>number_of_projectiles_does_not_get_modified</c>: max(m, b). Else n = max(0, <see cref="Scaled"/>(b)); with
/// <c>virtual_maximum_number_of_projectiles</c> M ≠ 0, min(M, max(n, m)), else max(m, n).</para>
/// <para><b>The additional projectiles</b> (0x141b1b230, apply = 1, extra % = 0): unless
/// <c>modifiers_to_projectile_count_do_not_apply</c>, trunc(1 × (10000 + <c>combined_projectile_count_+permyriad_final</c>)
/// / 10000 × (b + the action's own extra (vtable +0xad8, 0x141b1b4e0: action fields a cast the server starts leaves 0) +
/// u)), u = <c>unscaled_number_of_additional_arrows</c> for an attack with arrows, else
/// <c>unscaled_number_of_additional_projectiles</c>; in single precision, at least 0.</para>
/// <para><b>unscaled_number_of_additional_projectiles</b> (calculator 0x142338b80, registered at 0x1400ba2b0):
/// <c>number_of_additional_projectiles</c> + (<c>base_number_of_projectiles_in_spiral_nova</c> − 1 when that is not 0) +
/// <c>additional_1_projectile</c> ≠ 0 + the conditional stats (an attack's <c>attacks_</c>, a melee skill's
/// <c>melee_attacks_</c>, a totem's <c>totem_</c>, a spell's <c>spells_number_of_additional_projectiles</c>, a spell
/// projectile skill's <c>spell_projectile_skills_fire_X_additional_projectiles_in_a_circle</c>, hit recently, movement
/// skill recently, the mirage archer's, the last movement skill 0x216's). The skill types come in as their flag stats
/// (ActiveSkillType FlagStat: Attack → <c>skill_is_attack</c>, Spell → <c>casting_spell</c>, Projectile →
/// <c>skill_is_projectile_skill</c>, Melee → <c>skill_is_melee_skill</c>).
/// <b>unscaled_number_of_additional_arrows</b> (0x1423393a0): that + <c>number_of_additional_arrows</c> + the dash and
/// accuracy conditionals.</para>
/// </summary>
public static class Poe2ProjectileCount
{
    /// <summary>The action's kind, its vtable +0x10 (0x141988e30): 0 when the skill has ActiveSkillType 1 (Attack), else 1
    /// with type 2 (Spell), else 2 (0x141e955b0 over the GrantedEffect's types; 0x140a6c500 gives row + 1).</summary>
    public enum ActionKind { Attack = 0, Spell = 1, Other = 2 }

    /// <summary>The kind of a skill from its ActiveSkillTypes ids.</summary>
    public static ActionKind KindOf(IReadOnlyCollection<string>? types) =>
        types is null ? ActionKind.Other : types.Contains("Attack") ? ActionKind.Attack : types.Contains("Spell") ? ActionKind.Spell : ActionKind.Other;

    /// <summary>The flag stats of the ActiveSkillTypes the calculators read (ActiveSkillType FlagStat).</summary>
    public static readonly IReadOnlyDictionary<string, string> TypeFlagStats = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Attack"] = "skill_is_attack", ["Spell"] = "casting_spell", ["Projectile"] = "skill_is_projectile_skill",
        ["Melee"] = "skill_is_melee_skill",
    };

    /// <summary>A skill's stats as the client's lookups see them: the stat set's constant stats, its implicit flags (1),
    /// its types' flag stats (1), and <paramref name="extra"/> (a level's or the supports' additions, summed).</summary>
    public static Func<string, int> Stats(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags,
        IReadOnlyCollection<string>? types, IReadOnlyDictionary<string, int>? extra = null)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (k, v) in stats ?? new Dictionary<string, int>()) d[k] = v;
        foreach (string f in flags ?? []) d[f] = d.GetValueOrDefault(f) == 0 ? 1 : d[f];
        foreach (string t in types ?? []) if (TypeFlagStats.TryGetValue(t, out string? s)) d[s] = 1;
        foreach (var (k, v) in extra ?? new Dictionary<string, int>()) d[k] = d.GetValueOrDefault(k) + v;
        return name => d.TryGetValue(name, out int v) ? v : 0;
    }

    /// <summary><c>unscaled_number_of_additional_projectiles</c> as its calculator 0x142338b80 makes it.</summary>
    public static int UnscaledAdditionalProjectiles(Func<string, int> stat)
    {
        int spiral = stat("base_number_of_projectiles_in_spiral_nova");
        int attacks = stat("skill_is_attack") != 0 ? stat("attacks_number_of_additional_projectiles") : 0;
        int melee = stat("skill_is_melee_skill") != 0 ? stat("melee_attacks_number_of_additional_projectiles") : 0;
        int totem = stat("skill_is_totemified") != 0 ? stat("totem_number_of_additional_projectiles") : 0;
        int spells = stat("casting_spell") != 0 ? stat("spells_number_of_additional_projectiles") : 0;
        int hit = stat("number_of_times_have_been_hit_recently") != 0 ? stat("number_of_additional_projectiles_if_you_have_been_hit_recently") : 0;
        int moved = stat("have_used_movement_skill_recently") != 0 ? stat("number_of_additional_projectiles_if_you_have_used_movement_skill_recently") : 0;
        int mirage = stat("skill_used_by_mirage_archer") != 0 ? stat("mirage_archer_number_of_additional_projectiles") : 0;
        int retreat = stat("last_movement_skill_index") == 0x216 ? stat("number_of_additional_projectiles_if_last_movement_skill_was_retreating_throw") : 0;
        int circle = stat("casting_spell") != 0 && stat("skill_is_projectile_skill") != 0
            ? stat("spell_projectile_skills_fire_X_additional_projectiles_in_a_circle") : 0;
        int one = stat("additional_1_projectile") != 0 ? 1 : 0;
        int sum = unchecked(one + circle + retreat + mirage + moved + hit + spells + totem + melee + attacks);
        return unchecked((spiral != 0 ? spiral - 1 + sum : sum) + stat("number_of_additional_projectiles"));
    }

    /// <summary><c>unscaled_number_of_additional_arrows</c> as its calculator 0x1423393a0 makes it.</summary>
    public static int UnscaledAdditionalArrows(Func<string, int> stat)
    {
        int dash = stat("have_cast_dash_recently") != 0 ? 0 : stat("number_of_additional_arrows_if_havent_cast_dash_recently");
        int accuracy = stat("main_hand_accuracy_rating") >= 3000 ? stat("number_of_additional_arrows_while_main_hand_accuracy_is_3000_or_more") : 0;
        return unchecked(accuracy + dash + UnscaledAdditionalProjectiles(stat) + stat("number_of_additional_arrows"));
    }

    /// <summary>0x141b1b230: the count <paramref name="baseCount"/> with the additional projectiles and the final
    /// permyriad (<paramref name="applyModifiers"/> = the third argument, <paramref name="extraPercent"/> the fifth).
    /// <paramref name="stat"/> must answer the unscaled stats (as the record does: <see cref="RecordView"/>).</summary>
    public static int Scaled(Func<string, int> stat, ActionKind kind, int baseCount, bool applyModifiers = true, int extraPercent = 0)
    {
        bool apply = applyModifiers && stat("modifiers_to_projectile_count_do_not_apply") == 0;
        if (!apply && extraPercent == 0) return baseCount;
        int total = baseCount;
        float factor = 1f;
        if (apply)
        {
            bool arrows = kind == ActionKind.Attack && stat("skill_projectiles_are_arrows") != 0;
            int unscaled = stat(arrows ? "unscaled_number_of_additional_arrows" : "unscaled_number_of_additional_projectiles");
            total = unchecked(baseCount + 0 + unscaled);                   // + vtable +0xad8 (0 for a server cast)
            factor = (float)unchecked(stat("combined_projectile_count_+permyriad_final") + 10000) / 10000f;
        }
        float x = (float)(extraPercent + 100) / 100f;
        x *= factor;
        x *= (float)total;
        int n = float.IsNaN(x) || x >= 2147483648f || x < -2147483648f ? int.MinValue : (int)x;   // cvttss2si
        return n > 0 ? n : 0;
    }

    /// <summary>0x141b1b390: the projectiles one volley of the action fires (before the override and a split over
    /// repeats).</summary>
    public static int Count(Func<string, int> stat, ActionKind kind)
    {
        int minimum = stat("object_innate_minimum_number_of_projectiles_to_fire_is_1") != 0 ? 1 : 0;
        int b = kind == ActionKind.Attack && stat("skill_projectiles_are_arrows") != 0 ? stat("base_number_of_arrows") : 0;
        b = unchecked(b + stat("virtual_base_number_of_projectiles"));
        if (stat("number_of_projectiles_does_not_get_modified") != 0) return Math.Max(minimum, b);
        int n = Math.Max(0, Scaled(stat, kind, b));
        int most = stat("virtual_maximum_number_of_projectiles");
        if (most != 0) return Math.Min(most, Math.Max(n, minimum));
        return Math.Max(minimum, n);
    }

    /// <summary>The volley's count (0x141b19bd0): <c>number_of_projectiles_override</c>, else the action's vtable +0x918
    /// (<see cref="Count"/>; 1 for a MonsterMortar whose row's byte +0x38 is set, <paramref name="mortarSingle"/>).</summary>
    public static int Volley(Func<string, int> stat, ActionKind kind, bool mortarSingle = false)
    {
        int over = stat("number_of_projectiles_override");
        if (over != 0) return over;
        return mortarSingle ? 1 : Count(stat, kind);
    }

    /// <summary>
    /// A skill's stats with the virtual stats a record carries filled in (the record's lookup 0x1426bf120 runs no
    /// calculator, so the server sends what the client's calculators would give: <c>skill_fires_projectiles</c>,
    /// <c>virtual_base_number_of_projectiles</c>, the two unscaled counts), and <paramref name="innateMinimum"/> for the
    /// owner's <c>object_innate_minimum_number_of_projectiles_to_fire_is_1</c> (Character.ot 1, Monster.ot none).
    /// </summary>
    public static Func<string, int> RecordView(Func<string, int> stat, bool innateMinimum)
    {
        bool fires = stat("skill_projectiles_are_arrows") != 0 || stat("base_is_projectile") != 0 || stat("show_number_of_projectiles") != 0;
        int b = stat("base_number_of_projectiles");
        int virtualBase = !fires ? 0
            : stat("lightning_strike_base_number_of_projectiles_per_power_charge") != 0 ? Math.Max(0, b) : Math.Max(1, b);
        int projectiles = UnscaledAdditionalProjectiles(stat), arrows = UnscaledAdditionalArrows(stat);
        return name => name switch
        {
            "skill_fires_projectiles" => fires ? 1 : 0,
            "virtual_base_number_of_projectiles" => virtualBase,
            "unscaled_number_of_additional_projectiles" => projectiles,
            "unscaled_number_of_additional_arrows" => arrows,
            "object_innate_minimum_number_of_projectiles_to_fire_is_1" => innateMinimum ? 1 : stat(name),
            _ => stat(name),
        };
    }
}
