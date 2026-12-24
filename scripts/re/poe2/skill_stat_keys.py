"""Writes the selected build's Poe2SkillStatKeys table: the client stat key (Stats.datc64 row + 1) of every stat a
monster or boss skill's stat set names (the "stats" and "flags" of data/poe2/monster-skills.json and bosses.json), plus
the stats the server computes for a skill record itself (Poe2SkillRecordStats).

    python scripts/re/poe2/skill_stat_keys.py --build 0.5.5
    python scripts/re/poe2/skill_stat_keys.py --build 1.0 --data-dir <stage>/data/poe2

Use the matching POE2_CACHE and POE2_BUNDLES for the build. Both monster-skills.json and bosses.json must exist.

A skill record's stats are the skill's whole stat list on the client: the record reader 0x1421991a0 builds the skill's
stats object (vtable 0x143595e50) from the record's compact list over its owner's stats, and its lookup 0x1426bf120 is a
binary search of that list, then the parent's; nothing reads GrantedEffectStatSets on the way (PORTING-POE2.md, "Monster
projectiles and other delivered effects", *Why no monster projectile was drawn*). So the server names each stat by its
client key, which is the Stats row + 1 (the key the client's lookups pass, e.g. 0x329 monster_projectile_variation, row
808, in MonsterProjectileSpell's factory 0x14144a526).
"""
import argparse
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

WORLD = os.path.join(REPO, "src", "GameServer.Core", "World")
# The stats the server writes into a record itself (Poe2SkillRecordStats): the three the client's skill stat builder takes
# from GrantedEffects (0x141e96660: skill_art_variation +0x9f, skill_behaviour_variation +0x9b, damage_hit_effect_index
# +0xa3), and the virtual stats the client's projectile action reads, whose calculators are decoded
# (skill_fires_projectiles 0x14238fd10, virtual_base_number_of_projectiles 0x142339540), with their inputs.
EXTRA = ["skill_art_variation", "skill_behaviour_variation", "damage_hit_effect_index", "skill_fires_projectiles",
         "virtual_base_number_of_projectiles", "base_is_projectile", "show_number_of_projectiles",
         "base_number_of_projectiles", "lightning_strike_base_number_of_projectiles_per_power_charge",
         # The projectile count (Poe2ProjectileCount): the volley's count 0x141b1b390 / 0x141b1b230 and the calculators
         # of unscaled_number_of_additional_projectiles (0x142338b80) and _arrows (0x1423393a0), with their inputs.
         "unscaled_number_of_additional_projectiles", "unscaled_number_of_additional_arrows",
         "number_of_additional_projectiles", "spells_number_of_additional_projectiles",
         "attacks_number_of_additional_projectiles", "melee_attacks_number_of_additional_projectiles",
         "totem_number_of_additional_projectiles", "base_number_of_projectiles_in_spiral_nova", "additional_1_projectile",
         "spell_projectile_skills_fire_X_additional_projectiles_in_a_circle", "number_of_additional_arrows",
         "base_number_of_arrows", "skill_projectiles_are_arrows",
         "object_innate_minimum_number_of_projectiles_to_fire_is_1", "number_of_projectiles_does_not_get_modified",
         "modifiers_to_projectile_count_do_not_apply", "virtual_maximum_number_of_projectiles",
         "combined_projectile_count_+permyriad_final", "number_of_projectiles_override",
         "casting_spell", "skill_is_attack", "skill_is_projectile_skill", "skill_is_melee_skill",
         # The release and the fan (Poe2Projectiles.Fire / Fan) and the range (0x141b1ba30).
         "total_projectile_spread_angle_override", "multiple_projectiles_projectile_spread_+%", "fixed_projectile_spread",
         "projectile_remove_default_spread", "minimum_per_projectile_spread_angle_degrees", "reverse_projectile_spread",
         "projectile_uses_contact_position", "projectile_uses_contact_direction",
         "maintain_projectile_direction_when_using_contact_position", "projectiles_not_offset",
         "projectile_firing_forward_distance_override", "minimum_projectile_target_distance_+",
         "projectile_maximum_range_override", "projectile_maximum_duration_override_ms", "projectile_attack_range_+%",
         # The Geometry action's area factor (0x14197cec0 reads total_skill_area_of_effect_radius_+%_including_final,
         # calculator 0x1422e7c70 over total_skill_area_of_effect_+%_including_final 0x1422e7b50) with their inputs,
         # and its arc stat (0x1419a0090).
         "total_skill_area_of_effect_radius_+%_including_final", "total_skill_area_of_effect_+%_including_final",
         "skill_area_of_effect_+%_final", "base_skill_area_of_effect_+%", "active_skill_area_of_effect_radius_+%_final",
         "blight_tower_skill_area_of_effect_radius_+%_final", "geometry_attack_arc_angle"]


def names(data_dir):
    out = set(EXTRA)
    for path, key in (("monster-skills.json", "monsters"), ("bosses.json", "bosses")):
        p = os.path.join(data_dir, path)
        if not os.path.isfile(p):
            raise SystemExit(f"required skill data missing: {p}")
        with open(p, encoding="utf-8") as f:
            entries = json.load(f)[key]
        if not entries:
            raise SystemExit(f"empty skill data: {p}")
        for m in entries:
            for s in m["skills"]:
                out |= set((s.get("stats") or {}).keys())
                out |= set(s.get("flags") or [])
    return out


def main():
    parser = argparse.ArgumentParser(description="Regenerate one build's skill stat keys")
    parser.add_argument("--build", choices=("0.5.5", "1.0"), required=True)
    parser.add_argument("--data-dir", default=os.path.join(REPO, "data", "poe2"),
                        help="Directory containing monster-skills.json and bosses.json for that build")
    args = parser.parse_args()
    is100 = args.build == "1.0"
    class_name = "Poe2SkillStatKeys100" if is100 else "Poe2SkillStatKeys"
    output = os.path.join(WORLD, class_name + ".cs")
    steam = "27347227, 1.0.0" if is100 else "26744644"
    wanted = sorted(names(args.data_dir))
    rows = {r["Id"]: i for i, r in enumerate(dat.table("Stats"))}
    # A stale extraction cache can otherwise silently replace the other client's stat keys.
    keys = tuple(rows.get(name, -1) + 1 for name in ("monster_projectile_variation", "geometry_attack_arc_angle"))
    if keys != ((0x328, 0x1914) if is100 else (0x329, 0x1962)):
        raise SystemExit(f"Stats.datc64 does not match build {args.build}. Check POE2_CACHE and POE2_BUNDLES.")
    missing = [n for n in wanted if n not in rows]
    if missing:
        raise SystemExit(f"not in Stats.datc64: {missing}")
    lines = [
        f"// Generated by scripts/re/poe2/skill_stat_keys.py from Stats.datc64 (Steam build {steam}); do not edit.",
        "namespace GameServer.Core.World;",
        "",
        "/// <summary>The client stat key (Stats.datc64 row + 1) of each stat a monster or boss skill's stat set names, and of",
        "/// the stats <see cref=\"Poe2SkillRecordStats\"/> computes (scripts/re/poe2/skill_stat_keys.py).</summary>",
        f"{'internal' if is100 else 'public'} static class {class_name}",
        "{",
        "    public static readonly IReadOnlyDictionary<string, uint> ByName = "
        + ("" if is100 else "Protocol.Poe2Build.Is100\n        ? Poe2SkillStatKeys100.ByName.ToDictionary(e => e.Key, e => Protocol.Poe2Build.Stat(e.Value), StringComparer.Ordinal)\n        : ")
        + "new Dictionary<string, uint>(StringComparer.Ordinal)",
        "    {",
    ]
    for n in wanted:
        lines.append(f"        [\"{n}\"] = 0x{rows[n] + 1:x},")
    lines += ["    };", "}", ""]
    with open(output, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))
    print(f"{output}: {len(wanted)} stats")


if __name__ == "__main__":
    main()
