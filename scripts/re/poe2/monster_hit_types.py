"""The damage types and ailment stats of each monster variety's hits, and the levels' poise and ailment thresholds
(PORTING-POE2.md, wave 92). Writes data/poe2/monster-hit-types.json:

    {"levels": [{"level": 1, "poise": 40, "ailment": 20}, ...],          DefaultMonsterStats PoiseThreshold / AilmentThreshold
     "varieties": {"<MonsterVarieties Id>": {"poise": 0,                   MonsterVarieties.PoiseThreshold (0: none)
         "melee": {"effect": "MeleeAtAnimationSpeedFire", "types": {"physical": 60, "fire": 40}, "stats": {...}},
         "ranged": {...}}}}

A hit's types: the effect's main stat set's constant stats "*physical_damage_%_to_convert_to_<type>" (the rest stays
physical), or, for an effect with spell / attack base damage float stats on its first level row, the shares of those.
"stats": the ailment stats of the effect's main stat set (constant and implicit) and of the variety's mods (Mods, Mods2,
Special_Mods): bleed and poison on hit, freeze / chill / shock / ignite chances and multipliers. Only the varieties in
data/poe2/monster-varieties.json are written (their "attackEffect" and "ranged.effect" rows).

    python scripts/re/poe2/monster_hit_types.py
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

VARIETIES = os.path.join(REPO, "data", "poe2", "monster-varieties.json")
OUT = os.path.join(REPO, "data", "poe2", "monster-hit-types.json")
TYPES = ("physical", "fire", "cold", "lightning", "chaos")
CONVERT = re.compile(r"physical_damage_%_to_convert_to_(fire|cold|lightning|chaos)$")
BASE = re.compile(r"^(?:spell|attack|secondary)_(minimum|maximum)_(?:base|added)_(physical|fire|cold|lightning|chaos)_damage")
AILMENT = re.compile(r"bleed|poison|freeze|chill|shock|ignite|electrocut|maim")


def main():
    varieties = json.load(open(VARIETIES, encoding="utf-8"))
    mv, mods, stats = dat.table("MonsterVarieties"), dat.table("Mods"), dat.table("Stats")
    ge, ss, sspl = dat.table("GrantedEffects"), dat.table("GrantedEffectStatSets"), dat.table("GrantedEffectStatSetsPerLevel")
    name = lambda s: stats[s]["Id"]

    def effect_entry(effect, levels):
        g = ge[effect]
        found, convert = {}, {t: 0 for t in TYPES[1:]}
        if g.get("StatSet") is not None:
            row = ss[g["StatSet"]]
            for s, v in zip(row.get("ConstantStats") or [], row.get("ConstantStatsValues") or []):
                n = name(s)
                if (m := CONVERT.search(n)):
                    convert[m.group(1)] += v
                elif AILMENT.search(n):
                    found[n] = found.get(n, 0) + v
            for s in row.get("ImplicitStats") or []:
                if AILMENT.search(name(s)):
                    found[name(s)] = found.get(name(s), 1)
        base = {t: 0.0 for t in TYPES}
        for lv in levels or []:
            if len(lv) < 3 or lv[2] is None or lv[2] < 0 or lv[2] >= len(sspl):
                continue
            r = sspl[lv[2]]
            for s, v in zip(r.get("FloatStats") or [], r.get("FloatStatsValues") or []):
                if (m := BASE.match(name(s))):
                    base[m.group(2)] += v
            for s, v in zip(r.get("AdditionalStats") or [], r.get("AdditionalStatsValues") or []):
                if AILMENT.search(name(s)) and name(s) not in found:
                    found[name(s)] = v
            break
        if sum(base.values()) > 0:
            total = sum(base.values())
            types = {t: round(100 * v / total) for t, v in base.items() if v > 0}
        else:
            moved = min(100, sum(convert.values()))
            types = {t: v for t, v in convert.items() if v > 0}
            if moved < 100:
                types = {"physical": 100 - moved, **types}
        return {"effect": g["Id"], "types": types, **({"stats": found} if found else {})}

    out = {}
    for v in varieties:
        r = mv[v["row"]]
        mod_stats = {}
        for col in ("Mods", "Mods2", "Special_Mods"):
            for m in r.get(col) or []:
                mm = mods[m]
                for i in range(1, 9):
                    s = mm.get(f"Stat{i}")
                    if s is None or not AILMENT.search(name(s)):
                        continue
                    val = mm.get(f"Stat{i}Value")
                    mod_stats[name(s)] = val[0] if isinstance(val, list) else val
        entry = {}
        if r.get("PoiseThreshold"):
            entry["poise"] = r["PoiseThreshold"]
        if v.get("attackEffect") is not None:
            entry["melee"] = effect_entry(v["attackEffect"], v.get("attackLevels"))
        if v.get("ranged"):
            entry["ranged"] = effect_entry(v["ranged"]["effect"], v["ranged"].get("levels"))
        for kind in ("melee", "ranged"):
            if kind in entry and mod_stats:
                entry[kind]["stats"] = {**mod_stats, **entry[kind].get("stats", {})}
        if entry:
            out[v["id"]] = entry
    levels = [{"level": i + 1, "poise": row["PoiseThreshold"], "ailment": row["AilmentThreshold"]}
              for i, row in enumerate(dat.table("DefaultMonsterStats"))]
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump({"levels": levels, "varieties": out}, f, separators=(",", ":"))
    typed = sum(1 for e in out.values() for k in ("melee", "ranged") if k in e and e[k]["types"] != {"physical": 100})
    print(f"{len(out)} varieties ({typed} typed hits), {len(levels)} levels -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
