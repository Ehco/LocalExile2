"""Writes data/poe2/supports.json: what PoE2's support gems do and which skills they can support (PORTING-POE2.md,
wave 46 follow-up).

    python scripts/re/poe2/supports.py

"supports": one entry per SkillGems row of GemType 1 whose first GemEffects has a granted effect: the base item's
BaseItemTypes row (the key of data/poe2/gems.json), its name, the GrantedEffects Id, SkillGems CraftingLevel (the
Uncut Support Gem level that can cut it; 0: cannot be cut, a lineage or quest support) and Tier, the type expressions
AllowedActiveSkillTypes, AddedActiveSkillTypes and ExcludedActiveSkillTypes (ActiveSkillType Ids; "AND", "OR" and "NOT"
are postfix operators), SupportsGemsOnly, IgnoreMinionTypes and, per gem level, [level, GEPL CostMultiplier, {stat Id:
value}]: the StatSet's constant stats, the level's additional stats, and each implicit stat as 1.
"skills": one entry per non-support gem: its BaseItemTypes row, the ActiveSkills ActiveSkillTypes and
MinionActiveSkillTypes (Ids), and GrantedEffects CannotBeSupported.

The server (Poe2Supports, SupportsPoe2) applies the stats it knows and refuses a support the expressions reject.
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

OUT = os.path.join(REPO, "data", "poe2", "supports.json")
PREFIXES = ("Metadata/Items/Gems/", "Metadata/Items/Gem/")
GEM_PATHS = tuple(p.casefold() for p in PREFIXES)


def main():
    bases, gems, effects = dat.table("BaseItemTypes"), dat.table("SkillGems"), dat.table("GrantedEffects")
    gem_effects, active = dat.table("GemEffects"), dat.table("ActiveSkills")
    types = [t["Id"] for t in dat.table("ActiveSkillType")]
    stat_ids = [s["Id"] for s in dat.table("Stats")]
    stat_sets = dat.table("GrantedEffectStatSets")
    per_set = {}
    for r in dat.table("GrantedEffectStatSetsPerLevel"):
        per_set[(r["StatSet"], r["GemLevel"])] = r
    gepl = {}
    for r in dat.table("GrantedEffectsPerLevel"):
        gepl.setdefault(r["GrantedEffect"], {})[r["Level"]] = r

    def names(rows):
        return [types[t] for t in rows or []]

    supports, skills = [], []
    for g in gems:
        base = bases[g["BaseItemType"]]
        if not base["Id"].casefold().startswith(GEM_PATHS) or not g["GemEffects"]:
            continue
        fx = gem_effects[g["GemEffects"][0]]
        if fx["GrantedEffect"] is None:
            continue
        e = effects[fx["GrantedEffect"]]
        if not e["IsSupport"]:
            skill = active[e["ActiveSkill"]] if e["ActiveSkill"] is not None else None
            skills.append({"row": base["_row"], "effect": e["Id"],
                           "types": names(skill and skill["ActiveSkillTypes"]) + names(e["AddedActiveSkillTypes"]),
                           "minionTypes": names(skill and skill["MinionActiveSkillTypes"]) + names(e["AddedMinionActiveSkillTypes"]),
                           "cannotBeSupported": bool(e["CannotBeSupported"])})
            continue
        st = stat_sets[e["StatSet"]]
        constant = {stat_ids[k]: v for k, v in zip(st["ConstantStats"] or [], st["ConstantStatsValues"] or [])}
        implicit = {stat_ids[k]: 1 for k in st["ImplicitStats"] or []}
        levels = []
        for level, row in sorted(gepl.get(e["_row"], {}).items()):
            r = per_set.get((e["StatSet"], level))
            added = {stat_ids[k]: v for k, v in zip(r["AdditionalStats"] or [], r["AdditionalStatsValues"] or [])} if r else {}
            levels.append([level, row["CostMultiplier"] or 100, {**implicit, **constant, **added}])
        if not levels:
            continue
        supports.append({"row": base["_row"], "name": base["Name"], "effect": e["Id"],
                         "craftingLevel": g["CraftingLevel"], "tier": g["Tier"],
                         "allowed": names(e["AllowedActiveSkillTypes"]), "added": names(e["AddedActiveSkillTypes"]),
                         "excluded": names(e["ExcludedActiveSkillTypes"]),
                         "gemsOnly": bool(e["SupportsGemsOnly"]), "ignoreMinionTypes": bool(e["IgnoreMinionTypes"]),
                         "levels": levels})
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write('{"supports":[\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":"), ensure_ascii=False) for s in supports)
                + '\n],"skills":[\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":")) for s in skills) + "\n]}\n")
    print(f"{len(supports)} supports, {len(skills)} skills -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
