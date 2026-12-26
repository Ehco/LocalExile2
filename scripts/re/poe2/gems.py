"""Writes data/poe2/gems.json: PoE2's skill gems and uncut gems (PORTING-POE2.md, wave 30).

    python scripts/re/poe2/gems.py

"skills": one entry per SkillGems row whose base item is under Metadata/Items/Gems/ or Metadata/Items/Gem/ and has a
granted effect: the base item (id, BaseItemTypes row, name, HASH32), the gem's colour (GemColour: 1 red, 2 green,
3 blue, 4 white), its kind ("skill", "support" or "spirit" from the effect's IsSupport and the GemType), MinLevelReq, the
attribute requirement percents, "requiredLevels" (the character level it needs at each gem level: required_levels()),
the SkillGems and GemEffects rows (what the gem window may send), the GemEffects tags, the granted effect (GrantedEffects row and Id, its ActiveSkills Id
and name, the effect HASH32) and, per gem level, the GrantedEffectsPerLevel row and the GrantedEffectStatSetsPerLevel
rows the Actor's skill record refers to (the effect's StatSet first, then its AdditionalStatSets). Only the first of a
gem's GemEffects is taken (the regular gem; the others are variants). "effect" has
"minion": the effect has a MinionType (the server must know it to write its skill); such a gem's levels also have
"minionLevel", "minionLimit" and "durationMs" (minion()), as have those of an effect whose stat set names a
display_minion_monster_type (Raise Zombie, Raging Spirits). Every skill level may have "spirit" (the Spirit a
persistent skill takes), "baseDamage" (a spell's resolved base damage) and "stats" (K3_STATS: k3_values()).
An attack gem (K2) also has "skillTypes" (ActiveSkillTypes Ids) and "weapons" (the WieldableClasses rows its weapon
requirement takes), and each level's combat values the attack speed multiplier ("speed"), the hits' projectiles, pierce,
chains, stun multiplier and flags (combat()) and, for a crossbow ammo gem, its "shot" (the effect that fires the loaded
bolts). `python scripts/re/poe2/gems.py <file>` writes elsewhere (to compare).
"uncut": the uncut gems (UncutGems tiers and the other Metadata/Items/Gems/*Uncut* bases): id, row, name, HASH32, tier
(the gem level the cut gem gets) and kind.
"starting": each Characters row's StartSkillGem (the gem a new character of that class starts with: Rolling Slam for
the Warrior, Spark for the Sorceress ...): the character Id (the class's object type) and the gem's BaseItemTypes row.

The server grants a socketed gem's skill from this (Poe2Gems); the items themselves need data/poe2/item-types.json to
hold the gems too (item_types.py). Files come from the Steam bundles through steamdump, cached in Tools/re/out/poe2.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(REPO, "data", "poe2", "gems.json")
PREFIXES = ("Metadata/Items/Gems/", "Metadata/Items/Gem/")
GEM_PATHS = tuple(p.casefold() for p in PREFIXES)


def combat(stat_sets, stat_ids, multipliers, set_rows, level_rows, level_stats=None):
    """A gem level's combat values: the main stat set's added attack time (total_attack_time_+_ms) and action distance
    (attack_maximum_action_distance_+), and its hits as [BaseMultiplier (1/10000, more or less damage), area radius
    (game units, 0 without one), projectiles, targets pierced, chains, stun multiplier (%), flags]: the main set's, or
    the additional sets' when the main one deals no damage (Rolling Slam's first and second slam). The last five are
    the attack values (K2, attack skills): base_number_of_projectiles (1 for a projectile set without it),
    projectile_base_number_of_targets_to_pierce (255 with always_pierce), number_of_chains,
    active_skill_hit_damage_stun_multiplier_+%_final, flags 1 projectile (base_is_projectile and not
    projectiles_are_not_fired), 2 area damage (is_area_damage), 4 hidden from the gem's usage stats (a part that needs a
    condition: Boneshatter's shockwave, Lightning Arrow's arcs). A set's level stats (GESSPL AdditionalStats) override
    its constants."""
    level_stats = level_stats or {}

    def constants(s, r=None):
        st = stat_sets[s]
        out = {stat_ids[k]: v for k, v in zip(st["ConstantStats"] or [], st["ConstantStatsValues"] or [])}
        out.update(level_stats.get(r, {}))
        return out

    def implicit(s):
        return {stat_ids[k] for k in stat_sets[s]["ImplicitStats"] or []}

    main = constants(set_rows[0], level_rows[0])
    damaging = [(s, r) for s, r in zip(set_rows, level_rows) if r is not None]
    if "base_deal_no_damage" in implicit(set_rows[0]) and len(damaging) > 1:
        damaging = damaging[1:]
    else:
        damaging = damaging[:1]
    hits = []
    for s, r in damaging:
        c, flags = constants(s, r), implicit(s)
        radius = c.get("active_skill_base_area_of_effect_radius") or c.get("active_skill_base_secondary_area_of_effect_radius") or 0
        projectile = "base_is_projectile" in flags and "projectiles_are_not_fired" not in flags
        hits.append([multipliers.get(r, 0), radius,
                     c.get("base_number_of_projectiles", 1 if projectile else 0),
                     255 if "always_pierce" in flags else c.get("projectile_base_number_of_targets_to_pierce", 0),
                     c.get("number_of_chains", 0), c.get("active_skill_hit_damage_stun_multiplier_+%_final", 0),
                     (1 if projectile else 0) | (2 if "is_area_damage" in flags and c.get("is_area_damage", 1) != -1 else 0)
                     | (4 if "display_statset_hide_usage_stats" in flags else 0)])
    return {"attackMs": main.get("total_attack_time_+_ms", 0), "reach": main.get("attack_maximum_action_distance_+", 0), "hits": hits}


def attack_skill(effect, skill, gepl, skill_types, requirements):
    """An attack's extra values (K2): per level the GEPL AttackSpeedMultiplier ("speed", percent: -40 is an attack speed
    of 60 % of the weapon's); per gem the WieldableClasses rows its ActiveSkillWeaponRequirement takes ("weapons", the
    hand's row must be one: Rolling Slam [5, 10] any mace) and the ActiveSkillTypes ids ("skillTypes": Attack, Melee,
    Slam, Projectile ...), from which the server picks the attack's shape."""
    level = {"speed": gepl["AttackSpeedMultiplier"]} if gepl["AttackSpeedMultiplier"] else {}
    # 1.0.1 has no stat set with total_attack_time_+_ms: the added attack time is a GEPL column the schema does not name
    # yet, its last one (Rolling Slam 1000, Sunder 700, Leap Slam 650, Boneshatter 450).
    if gepl.get("_23"):
        level["attackMs"] = gepl["_23"]
    gem = {}
    if skill is not None:
        gem["skillTypes"] = [skill_types[t] for t in skill["ActiveSkillTypes"] or []]
        if skill["WeaponRequirements"] is not None:
            gem["weapons"] = requirements[skill["WeaponRequirements"]]["WieldableClasses"] or []
    return level, gem


def minion(values, level, minion_type, minion_levels, stat_ids, stat_set, per_level):
    """A minion skill's values at a gem level (wave 51): the minions' level (MinionGemLevelScaling: Unearth's Bone
    Crawlers are level 2 at gem level 1), how many may be out at once (the MinionType's LimitStat,
    number_of_skeletal_constructs_allowed, given by the level's base_ stat: 8 at gem level 1) and their duration
    (base_skill_effect_duration in ms: 15000)."""
    stats = {**{stat_ids[k]: v for k, v in zip(stat_set["ConstantStats"] or [], stat_set["ConstantStatsValues"] or [])},
             **per_level}
    if level in minion_levels:
        values["minionLevel"] = minion_levels[level]
    limit = minion_type is not None and minion_type["LimitStat"] is not None and stat_ids[minion_type["LimitStat"]]
    if limit and (stats.get("base_" + limit) or stats.get(limit)):
        values["minionLimit"] = stats.get("base_" + limit) or stats[limit]
    elif (allowed := [v for k, v in stats.items() if k.startswith("base_number_of_") and k.endswith("_allowed") and v]):
        # Raise Zombie and Raging Spirits have no MinionType: their limit is the skill's own base_number_of_*_allowed
        # (zombies 10, raging spirits 10).
        values["minionLimit"] = allowed[0]
    if stats.get("base_skill_effect_duration"):
        values["durationMs"] = stats["base_skill_effect_duration"]


# A support's "more damage" stats the server applies to every hit of the skill it supports: support_..._damage_+%_final
# stats without a condition in their name (Martial Tempo's melee physical 35, Brutality's 25, Multishot's less).
CONDITIONAL = ("while", "per_", "from", "_vs_", "minion", "enraged", "over_time", "stun", "lingering", "repeat", "low_life",
               "randomise", "poise", "combo", "command", "fortress", "detonation", "ignite", "forked_projectile")


COST_KEYS = {"Mana": "mana", "ManaPerMinute": "manaPerMinute"}


def costs(cost_types, wanted, amounts):
    """A level's mana costs: "mana" for each use, "manaPerMinute" for a channel's time (Cyclone 438 at level 1, 7.3 a
    second). <cost_types>: the CostTypes Ids by row. The other resources are not exported."""
    return {COST_KEYS[cost_types[t]]: amount for t, amount in zip(wanted or [], amounts or [])
            if t is not None and cost_types[t] in COST_KEYS}


def support(stat_sets, stat_ids, stat_set, gepl):
    """A support gem level's values the server applies (InstanceGemsPoe2.Supported): GrantedEffectsPerLevel
    CostMultiplier (percent; Magnified Area 130), the combined "more damage" percent of its unconditional
    support_*damage_+%_final stats, its base_skill_area_of_effect_+% and its *cost_+%_final (Efficiency -30)."""
    st = stat_sets[stat_set]
    more, area, cost = 1.0, 0, 0
    for k, v in zip(st["ConstantStats"] or [], st["ConstantStatsValues"] or []):
        name = stat_ids[k]
        if name.startswith("support_") and name.endswith("damage_+%_final") and not any(c in name for c in CONDITIONAL):
            more *= 1 + v / 100
        elif name == "base_skill_area_of_effect_+%":
            area += v
        elif name.startswith("support_") and name.endswith("cost_+%_final"):
            cost += v
    return {"costMultiplier": gepl["CostMultiplier"] or 100, "more": round((more - 1) * 100), "area": area, "cost": cost}



# The stats of a skill's main stat set the server reads for minions, curses, marks, offerings, persistent buffs and
# warcries (InstanceSessionPoe2.Curses.cs / .Buffs.cs / .MinionSkills.cs): written per level as "stats" (constants and
# the level's own, ints only).
K3_STATS = re.compile(
    r"^(base_skill_effect_duration|base_secondary_skill_effect_duration|active_skill_base_area_of_effect_radius"
    r"|curse_delay_duration_ms|minion_base_resummon_time_ms|skill_desired_initial_amount|skill_desired_amount_override"
    r"|first_X_minions_have_0_base_spirit_reservation|explosion_delay_ms|corpse_explosion_monster_life_permillage_[\w+%\-]+"
    r"|number_of_marks_allowed_per_type|skill_raging_spirits_max_per_action|herald_of_ash_[\w+%\-]+"
    r"|base_skill_debuff_[\w+%\-]+|base_skill_buff_[\w+%\-]+|enemy_additional_critical_strike_multiplier_against_self"
    r"|bone_offering_[\w+%\-]+|pain_offering_[\w+%\-]+|power_offering_[\w+%\-]+|infernal_cry_[\w+%\-]+|seismic_cry_[\w+%\-]+|warcry_[\w+%\-]+"
    r"|archmage_[\w+%\-]+|base_number_of_[\w+%\-]+_allowed|display_minion_monster_type|skill_curses_cannot_apply_to_targets_above_level"
    r"|zombie_[\w+%\-]+|infernal_familiar_[\w+%\-]+)$")

def k3_values(values, e, stat_sets, stat_ids, level_row_stats, gepl, level_row):
    """A spell's "baseDamage" and the K3_STATS of the main stat set at this level (the Spirit a persistent skill takes is
    K0's "spirit")."""
    # A spell's base damage at this level: the two BaseResolvedValues of its spell_minimum / maximum_base_* (or a warcry's
    # secondary_*) float stats (Detonate Dead 19-28 fire at level 1, Seismic Cry 7-10 physical).
    floats = [stat_ids[k] for k in level_row.get("FloatStats") or []]
    resolved = level_row.get("BaseResolvedValues") or []
    if len(resolved) >= 2 and len(floats) >= 2 and "minimum_base" in floats[0] and "maximum_base" in floats[1]:
        values["baseDamage"] = [resolved[0], resolved[1]]
    stats = {}
    # The additional stat sets' constants first (Herald of Ash's burning: its on-kill set), the main set's over them.
    for s in [*(e["AdditionalStatSets"] or []), e["StatSet"]]:
        st = stat_sets[s]
        stats.update({stat_ids[k]: v for k, v in zip(st["ConstantStats"] or [], st["ConstantStatsValues"] or [])})
    stats.update(level_row_stats)
    kept = {k: v for k, v in stats.items() if isinstance(v, int) and K3_STATS.match(k)}
    if kept:
        values["stats"] = kept
    return stats


DAMAGE = ("physical", "fire", "cold", "lightning", "chaos")


def level_sets(stat_sets, stat_ids, gesspl, set_ids, set_rows):
    """The skills' per-level stat sets (K0, the skill engine): for each stat set the level has (the effect's StatSet,
    then its AdditionalStatSets, as the record's rows), its level stats (AdditionalStats), its resolved base damage
    {element: [min, max]} (BaseResolvedValues for the FloatStats spell_/attack_/secondary_ minimum/maximum_base_*_damage;
    the client's tooltip numbers), its damage over time per minute {element: value} and its BaseMultiplier; "set" is
    the set's index in the effect's "sets" (a level can lack one)."""
    out = []
    for i, (s, r) in enumerate(zip(set_ids, set_rows)):
        if r is None:
            continue
        row = gesspl[r]
        entry = {"set": i, "stats": {stat_ids[k]: v for k, v in zip(row["AdditionalStats"] or [], row["AdditionalStatsValues"] or [])}}
        damage, dot = {}, {}
        for k, v in zip(row["FloatStats"] or [], row["BaseResolvedValues"] or []):
            name = stat_ids[k]
            for element in DAMAGE:
                if name.endswith(f"minimum_base_{element}_damage") or name.endswith(f"minimum_added_{element}_damage"):
                    damage.setdefault(element, [0, 0])[0] = v
                elif name.endswith(f"maximum_base_{element}_damage") or name.endswith(f"maximum_added_{element}_damage"):
                    damage.setdefault(element, [0, 0])[1] = v
                elif name == f"base_{element}_damage_to_deal_per_minute":
                    dot[element] = v
        if damage:
            entry["damage"] = damage
        if dot:
            entry["dot"] = dot
        if row["BaseMultiplier"]:
            entry["multiplier"] = row["BaseMultiplier"]
        if row.get("SpellCritChance", 0) > 0:
            entry["spellCrit"] = row["SpellCritChance"]
        out.append(entry)
    return out


def gem_sets(stat_sets, stat_ids, set_ids):
    """The effect's stat sets' constant part (K0): Id, implicit stat flags and constant stats, in record order."""
    out = []
    for s in set_ids:
        st = stat_sets[s]
        out.append({"id": st["Id"], "flags": [stat_ids[k] for k in st["ImplicitStats"] or []],
                    "stats": {stat_ids[k]: v for k, v in zip(st["ConstantStats"] or [], st["ConstantStatsValues"] or [])}})
    return out


# These effects fire from a parent skill, so they have no socketable gem of their own.
# Resolve by effect name each time the existing private gems.json is built.
TOTEM_SKILLS = {
    "ShockwaveTotemPlayer": "ShockwaveTotemQuakePlayer",
    "SiegeBallistaPlayer": "SiegeBallistaProjectilePlayer",
    "ArtilleryBallistaPlayer": "ArtilleryBallistaProjectilePlayer",
    "DarkEffigyPlayer": "DarkEffigyProjectilePlayer",
}
TRIGGER_ATTACKS = {
    "TriggeredSupportDismemberPlayer", "ConcussiveRunesPlayer",
    "TriggeredDeadlyCurrentAttackPlayer", "TriggeredArmourExplosionPlayer", "TriggeredArmourImplosionPlayer",
    "TriggeredIntimidateShockwavePlayer", "TriggeredImpalingBladePlayer", "TriggeredSupportGougePlayer",
    "TriggeredShockingRiftAttackPlayer", "TriggeredLightningBurstPlayer",
    "TriggeredVolcanicEruptionPlayer", "LivingLightningZapAttack", "LivingLightningZapAttackTwo",
}
TRIGGER_SPELLS = {
    "TriggeredStaticShocksPlayer", "TriggeredStaticShocksAttackPlayer", "TriggeredShockingRiftPlayer",
    "TriggeredBoneSpirePlayer", "TriggeredDeadlyCurrentPlayer", "LivingLightningZapSpell", "LivingLightningZapSpellTwo"}


def trigger_damage(effects, rows, stat_ids):
    """Exact child levels only. An attack uses basis points, a spell uses its resolved damage range."""
    wanted = {e["StatSet"]: e["Id"] for e in effects if e["Id"] in TRIGGER_ATTACKS | TRIGGER_SPELLS}
    result = {}
    for row in rows:
        effect = wanted.get(row["StatSet"])
        if not effect or row["GemLevel"] < 1:
            continue
        if effect in TRIGGER_ATTACKS:
            entry = {"scale": 10000 + row["BaseMultiplier"]}
            if entry["scale"] <= 0:
                continue
        else:
            stats = {stat_ids[i]: v for i, v in zip(row["FloatStats"] or [], row["BaseResolvedValues"] or [])}
            element = "physical" if effect == "TriggeredBoneSpirePlayer" else "lightning"
            lo = stats.get(f"spell_minimum_base_{element}_damage")
            hi = stats.get(f"spell_maximum_base_{element}_damage")
            if effect == "TriggeredStaticShocksAttackPlayer":
                lo = stats.get("main_hand_weapon_minimum_lightning_damage")
                hi = stats.get("main_hand_weapon_maximum_lightning_damage")
            if lo is None or hi is None or not 0 <= lo <= hi:
                continue
            entry = {"min": lo, "max": hi}
        result.setdefault(effect, {})[row["GemLevel"]] = entry
    return result


def required_levels(progression, actor_levels):
    """The character level a gem needs at each level its item may have, [[gem level, character level], ...]: the
    ItemExperiencePerLevel Level of its ItemExperienceType, or where that is 0 the granted effect's ActorLevel at that
    level, cut to a whole number (the client's 0x14290a450 on build 27491293)."""
    return [[level, wanted if wanted > 0 else int(actor_levels.get(level, 0))] for level, wanted in sorted(progression.items())]


def support_record_keys(stat_ids):
    """One-based keys from this exact client table. No cross-build constants."""
    names = {"virtual_pinned_art_variation", "terrain_arrow_attachment_chance_reduction_+%",
             "active_skill_show_overload_range", "virtual_movement_speed_penalty_+%_final_while_performing_action"}
    return {name: i + 1 for i, name in enumerate(stat_ids) if name in names}


def main():
    bases, gems, effects = dat.table("BaseItemTypes"), dat.table("SkillGems"), dat.table("GrantedEffects")
    skill_types = [t["Id"] for t in dat.table("ActiveSkillType")]
    gesspl = dat.table("GrantedEffectStatSetsPerLevel")
    gem_effects, active = dat.table("GemEffects"), dat.table("ActiveSkills")
    per_level, gepl_rows = {}, dat.table("GrantedEffectsPerLevel")
    for r in gepl_rows:
        per_level.setdefault(r["GrantedEffect"], {})[r["Level"]] = r["_row"]
    cost_types = [c["Id"] for c in dat.table("CostTypes")]
    stat_rows, multipliers, level_stats = {}, {}, {}
    stat_ids = [s["Id"] for s in dat.table("Stats")]
    gessp_rows = dat.table("GrantedEffectStatSetsPerLevel")
    for r in gessp_rows:
        stat_rows[(r["StatSet"], r["GemLevel"])] = r["_row"]
        multipliers[r["_row"]] = r["BaseMultiplier"]
        level_stats[r["_row"]] = {stat_ids[k]: v for k, v in zip(r["AdditionalStats"] or [], r["AdditionalStatsValues"] or [])}
    stat_sets = dat.table("GrantedEffectStatSets")
    minion_types = dat.table("MinionType")
    minion_levels = {r["GemLevel"]: r["MinionLevel"] for r in dat.table("MinionGemLevelScaling")}
    requirements = dat.table("ActiveSkillWeaponRequirement")

    totem_rows = {e["Id"]: e["_row"] for e in effects if e["Id"] in TOTEM_SKILLS.values()}

    def shot(row, level, *, totem=False):
        """A crossbow ammo gem's shot (GemEffects AdditionalGrantedEffects: Load Fragmentation Rounds loads, the
        FragmentationRoundsPlayer effect fires) at a level: its GrantedEffects row and Id, GEPL row, GESSPL rows and
        combat values, with the shot's "speed"; and the bolts a load gives (the load's base_number_of_crossbow_bolts) and
        the load's time ("loadMs", the load effect's CastTime)."""
        e2 = effects[row]
        gepl2 = per_level.get(row, {}).get(level)
        sets2 = [stat_rows.get((s, level)) for s in [e2["StatSet"], *(e2["AdditionalStatSets"] or [])]]
        if gepl2 is None or sets2[0] is None:
            return None
        v = combat(stat_sets, stat_ids, multipliers, [e2["StatSet"], *(e2["AdditionalStatSets"] or [])], sets2, level_stats)
        v.update(attack_skill(e2, None, gepl_rows[gepl2], skill_types, requirements)[0])
        if totem:
            v["loadMs"] = e2["CastTime"] or 0
            v["sets"] = level_sets(stat_sets, stat_ids, gesspl,
                                   [e2["StatSet"], *(e2["AdditionalStatSets"] or [])], sets2)
        return {"effect": row, "id": e2["Id"], "gepl": gepl2, "rows": [s for s in sets2 if s is not None], **v}

    # A fixed-level effect can have one stat row keyed at a different level (Hydra).
    # Keep the client's effect level and the actual referenced stat row, never interpolate.
    by_set = {}
    for (stat_set, level), index in stat_rows.items():
        by_set.setdefault(stat_set, []).append(index)
    progressions = {}
    for r in dat.table("ItemExperiencePerLevel"):
        progressions.setdefault(r["ItemExperienceType"], {})[r["ItemCurrentLevel"]] = r["Level"]
    skills = []
    for g in gems:
        base = bases[g["BaseItemType"]]
        if not base["Id"].casefold().startswith(GEM_PATHS) or not g["GemEffects"]:
            continue
        fx = gem_effects[g["GemEffects"][0]]
        if fx["GrantedEffect"] is None:
            continue
        e = effects[fx["GrantedEffect"]]
        kind = "support" if e["IsSupport"] else ("spirit" if g["GemType"] == 2 else "skill")
        skill = active[e["ActiveSkill"]] if e["ActiveSkill"] is not None else None
        levels = []
        for level, gepl in sorted(per_level.get(e["_row"], {}).items()):
            sets = [stat_rows.get((s, level)) for s in [e["StatSet"], *(e["AdditionalStatSets"] or [])]]
            if sets[0] is None and len(per_level[e["_row"]]) == 1 and len(by_set.get(e["StatSet"], [])) == 1:
                sets[0] = by_set[e["StatSet"]][0]
            if sets[0] is None:
                continue
            rows = [s for s in sets if s is not None]
            values = combat(stat_sets, stat_ids, multipliers, [e["StatSet"], *(e["AdditionalStatSets"] or [])], sets, level_stats)
            values.update(attack_skill(e, skill, gepl_rows[gepl], skill_types, requirements)[0])
            bolts = level_stats.get(sets[0], {}).get("base_number_of_crossbow_bolts") or next(
                (v for k, v in zip(stat_sets[e["StatSet"]]["ConstantStats"] or [], stat_sets[e["StatSet"]]["ConstantStatsValues"] or [])
                 if stat_ids[k] == "base_number_of_crossbow_bolts"), 0)
            device = totem_rows.get(TOTEM_SKILLS.get(e["Id"]))
            if device is not None and (child := shot(device, level, totem=True)) is not None:
                values["totem"] = child
            for extra in fx["AdditionalGrantedEffects"] or []:
                if bolts and (s := shot(extra, level)) is not None:
                    values["shot"] = {**s, "bolts": bolts, "loadMs": e["CastTime"]}
                    break
            # The mana a use costs: GrantedEffectsPerLevel CostAmounts for the effect's CostTypes "Mana" (Unearth 7 at
            # level 1); the server spends it on each use.
            # (Its own name: this loop once reused `kind` and wrote a cost type's index as the gem's kind.)
            values.update(costs(cost_types, e["CostTypes"], gepl_rows[gepl]["CostAmounts"]))
            if e["IsSupport"]:
                values["support"] = support(stat_sets, stat_ids, e["StatSet"], gepl_rows[gepl])
            # The skill engine's values (K0): cooldown, stored uses, spirit, attack speed and each stat set's level part.
            p = gepl_rows[gepl]
            for key, column in (("cooldownMs", "Cooldown"), ("uses", "StoredUses"), ("spirit", "Reservation"),
                                ("attackSpeed", "AttackSpeedMultiplier")):
                if p[column]:
                    values[key] = p[column]
            values["sets"] = level_sets(stat_sets, stat_ids, gesspl, [e["StatSet"], *(e["AdditionalStatSets"] or [])], sets)
            if not e["IsSupport"]:
                all_stats = k3_values(values, e, stat_sets, stat_ids, level_stats.get(sets[0], {}), gepl_rows[gepl],
                                      gessp_rows[sets[0]])
            else:
                all_stats = {}
            if e["MinionType"] is not None or "display_minion_monster_type" in all_stats:
                minion(values, level, minion_types[e["MinionType"]] if e["MinionType"] is not None else None,
                       minion_levels, stat_ids, stat_sets[e["StatSet"]], level_stats.get(sets[0], {}))
            levels.append([level, gepl, rows, values])
        if not levels:
            continue
        skills.append({"id": base["Id"], "row": base["_row"], "name": base["Name"], "hash": base["HASH32"],
                       "skillGemsRow": g["_row"], "gemEffectsRow": g["GemEffects"][0],
                       "colour": g["GemColour"], "kind": kind, "gemType": g["GemType"], "minLevel": g["MinLevelReq"],
                       "strength": g["StrengthRequirementPercent"], "dexterity": g["DexterityRequirementPercent"],
                       "intelligence": g["IntelligenceRequirementPercent"], "tags": fx["GemTags"] or [],
                       "requiredLevels": required_levels(
                           progressions.get(g["ItemExperienceType"], {}),
                           {level: gepl_rows[row]["ActorLevel"] for level, row in per_level.get(e["_row"], {}).items()}),
                       "effect": {"row": e["_row"], "id": e["Id"], "hash": e["HASH32"],
                                  "activeSkill": skill and skill["Id"], "skillName": skill and skill["DisplayedName"],
                                  # The Actor's skill record of such an effect has a minion list.
                                  "minion": e["MinionType"] is not None,
                                  # The skill engine's (K0): cast time, ActiveSkillTypes, the weapon requirement row
                                  # (ActiveSkillWeaponRequirement) and the stat sets' constant part.
                                  "castMs": e["CastTime"] or 0,
                                  "types": [skill_types[t] for t in (skill and skill["ActiveSkillTypes"]) or []],
                                  "weapon": skill and skill["WeaponRequirements"],
                                  "sets": gem_sets(stat_sets, stat_ids, [e["StatSet"], *(e["AdditionalStatSets"] or [])])},
                       **attack_skill(e, skill, gepl_rows[levels[0][1]], skill_types, requirements)[1],
                       "tier": g["CraftingLevel"],
                       "levels": levels})
    tiers = {r["BaseItemType"]: r["Tier"] for r in dat.table("UncutGems")}
    uncut = []
    for b in bases:
        if not b["Id"].startswith(PREFIXES) or "Uncut" not in b["Id"]:
            continue
        kind = "support" if "Support" in b["Id"] else ("spirit" if "Reservation" in b["Id"] else "skill")
        uncut.append({"id": b["Id"], "row": b["_row"], "name": b["Name"], "hash": b["HASH32"], "tier": tiers.get(b["_row"], 0), "kind": kind})
    starting = [{"character": c["Id"], "gem": c["StartSkillGem"], "gemId": bases[c["StartSkillGem"]]["Id"]}
                for c in dat.table("Characters") if c["StartSkillGem"] is not None]
    triggers = trigger_damage(effects, gesspl, stat_ids)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write('{"skills":[\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":"), ensure_ascii=False) for s in skills)
                + '\n],"uncut":[\n' + ",\n".join(" " + json.dumps(u, separators=(",", ":"), ensure_ascii=False) for u in uncut)
                + '\n],"starting":[\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":")) for s in starting)
                + '\n],"triggerDamage":' + json.dumps(triggers, separators=(",", ":"))
                + ',"supportRecordKeys":' + json.dumps(support_record_keys(stat_ids), separators=(",", ":")) + "}\n")
    print(f"{len(skills)} gems, {len(uncut)} uncut, {len(starting)} starting -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
