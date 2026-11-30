"""Writes data/poe2/bosses-late.json: the PoE2 bosses from Act 4 on (PORTING-POE2.md, wave 78), from the game data.

    python scripts/re/poe2/bosses_late.py ["C:/.../Path of Exile 2/Bundles2"]

Scope (WorldAreas, Bosses_MonsterVarietiesKeys): Act 4 rows (kind "act4"), Act 6 rows (the three interludes,
"interlude"), the trials Sanctum_1..4 (Trial of the Sekhemas) and G3_10 (Trial of Chaos) ("trial"), and every
IsMapArea row with bosses: the pinnacle and league arenas ("pinnacle", PINNACLE below) and the maps ("map").
Also: B0's act 3 extras (Design, Programming_Lite: "other"), Tavakai's second and third stages, and every
BossHealthBar variety in no area's Bosses column ("standalone": the STANDALONE / CRUEL / league copies; no areas).
Left out: [DNT] varieties (the Dog Trader placeholder of four maps) and the test areas (BossRush_*).

Per boss variety:
- the MonsterVarieties numbers (percent of DefaultMonsterStats at the level: life, damage, experience; attack time
  ms, distances, size, speed, poise, crit), BossHealthBar, the quest flag of the kill, Special_Mods / Endgame_Mods
  with their stats (MonsterUniqueT2Boss: item rarity +1600 %, i_am_boss_of_tier 2; MonsterMapBossT1..3, ...);
- from its .ot (the base type's own file): the StateMachine's shared states (the fight's phases and arena switches)
  and set_monster_delay_item_drops_millis (the drop delay after the death);
- every GrantedEffects entry ("skills"): its ActiveSkills id (the kind of move), Animation key, the clip its .act
  gives that key, the clip's length and its first gameplay event (contact / target / slam ...: the telegraph, ms),
  GrantedEffectsPerLevel's cooldown and stored uses, the stat sets' BaseEffectiveness and
  DamageIncrementalEffectiveness, their float damage stats (spell_minimum/maximum_base_<type>_damage,
  base_<type>_damage_to_deal_per_minute) and the shape stats (radius, duration, action distance, projectiles,
  conversion, more damage), GESSPL's BaseMultiplier (more damage, 1/10000) and the varieties its minion stats name
  through SummonedSpecificMonsters (the adds);
- its lines: NPCTextAudio rows whose NPCs entry is the variety (NPCs.Metadata = the variety Id), grouped by move (the
  Id without its trailing <n> / Random: XeshtBoss_HandSlam, GoblinGiantBossSlam).

The .ais AI files are not in the bundles: when a boss uses which move, its phase thresholds and its add waves are
the server's and not here.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
if len(sys.argv) > 1:
    os.environ["POE2_BUNDLES"] = sys.argv[1]
sys.path.insert(0, HERE)
import dat  # noqa: E402
sys.argv = sys.argv[:1] + ([os.environ["POE2_BUNDLES"]] if "POE2_BUNDLES" in os.environ else [])
import monster_varieties as mvs  # noqa: E402  (fetch, read_text, act_clips, clip_events)

OUT = os.path.join(REPO, "data", "poe2", "bosses-late.json")
PINNACLE = re.compile(r"^(MapUberBoss_|BreachDomain_|ChayulaLeague_TowerBoss|RitualLeagueBoss|ExpeditionSubArea_|"
                      r"ExpeditionLeagueBoss|Abyss_|Delirium_|MapMothersoul_)")
TRIALS = {"Sanctum_1", "Sanctum_2", "Sanctum_3", "Sanctum_4", "G3_10"}
# B0's inventory (bosses/B0-bosses.md) gives B3 these act 3 rows too: the Ritual design area and the Incursion test.
OTHER = {"Design", "Programming_Lite"}
# The varieties a fight hands over to (B0's EXTRA_VARIETIES): Tavakai's second and third stages.
EXTRA_VARIETIES = {"Metadata/Monsters/KaruiChieftain/KaruiCaptainBoss_2": ("G4_11_2", "act4"),
                   "Metadata/Monsters/KaruiChieftain/KaruiCaptainBoss_3": ("G4_11_2", "act4")}
SHAPE = ["active_skill_area_of_effect_radius_+%_final", "base_skill_effect_duration", "spell_maximum_action_distance_+%",
         "attack_maximum_action_distance_+", "number_of_additional_projectiles", "projectile_spread_radius",
         "monster_projectile_variation", "monster_dodge_direction", "monster_dodge_distance",
         "active_skill_damage_+%_final", "active_skill_base_physical_damage_%_to_convert_to_chaos",
         "active_skill_base_physical_damage_%_to_convert_to_fire", "active_skill_base_physical_damage_%_to_convert_to_cold",
         "active_skill_base_physical_damage_%_to_convert_to_lightning", "active_skill_base_area_of_effect_radius",
         "ground_caustic_art_variation"]
TYPES = ["physical", "fire", "cold", "lightning", "chaos"]
GAMEPLAY_EVENTS = ["contact", "slam", "target", "fire", "projectile", "impact", "cast", "explode", "release"]


def kind_of(area):
    if area["Id"] in TRIALS:
        return "trial"
    if area["Id"] in OTHER:
        return "other"
    if PINNACLE.match(area["Id"]):
        return "pinnacle"
    if area["IsMapArea"]:
        return "map"
    if area["Act"] == 4:
        return "act4"
    if area["Act"] == 6:
        return "interlude"
    return None


def clip_timing(variety, key):
    """(clip, length ms, first gameplay event ms) of the clip the .act gives the animation key, or Nones."""
    if not key:
        return None, None, None
    clips = mvs.act_clips(variety, key)
    if not clips:
        return None, None, None
    clip = clips[0]
    for ao in variety["AOFiles"] or []:
        for path in [ao]:
            mvs.fetch([path])
            text = mvs.read_text(path)
            if not text or not (m := mvs.ANIMATIONS.search(text)):
                continue
            try:
                entries = json.loads(m.group(1))
            except ValueError:
                continue
            for c in entries:
                if c.get("name") != clip:
                    continue
                events = c.get("events") or []
                length = max([e.get("end_time", e.get("time", 0)) for e in events] or [0])
                hit = next((e["time"] for name in GAMEPLAY_EVENTS for e in events
                            if e.get("type") == "StandardEventType" and e.get("name") == name and "time" in e), None)
                return clip, round(length * 1000) or None, None if hit is None else round(hit * 1000)
    return clip, None, None


def ot_facts(base):
    """(shared states, drop delay ms) from the base type's own .ot."""
    path = base + ".ot"
    mvs.fetch([path])
    text = mvs.read_text(path) or ""
    states = []
    if (m := re.search(r'define_shared_state\s*=\s*"([^"]*)"', text)):
        states = [s.strip() for s in m.group(1).split(";") if s.strip()]
    delay = re.search(r"set_monster_delay_item_drops_millis\s*=\s*(\d+)", text)
    return states, int(delay.group(1)) if delay else None


def main():
    wa = dat.table("WorldAreas"); mv = dat.table("MonsterVarieties"); ge = dat.table("GrantedEffects")
    gepl = dat.table("GrantedEffectsPerLevel"); gess = dat.table("GrantedEffectStatSets")
    gesspl = dat.table("GrantedEffectStatSetsPerLevel"); acts = dat.table("ActiveSkills"); stats = dat.table("Stats")
    mods = dat.table("Mods"); anim = dat.table("Animation"); qf = dat.table("QuestFlags"); nta = dat.table("NPCTextAudio")
    npcs = dat.table("NPCs"); ssm = dat.table("SummonedSpecificMonsters"); mtypes = dat.table("MonsterTypes")
    resist = dat.table("MonsterResistances")
    # SummonedSpecificMonsters Id -> the summoned variety (the skills' minion stats hold the Id).
    summoned = {r["Id"]: mv[r["MonsterVarietiesKey"]]["Id"] for r in ssm if r["MonsterVarietiesKey"] is not None}
    sid =lambda i: stats[i]["Id"] if i is not None else None
    per_level = {}
    for r in gepl:
        per_level.setdefault(r["GrantedEffect"], []).append(r)
    set_levels = {}
    for r in gesspl:
        set_levels.setdefault(r["StatSet"], []).append(r)

    lines_of = {}
    for r in nta:
        for n in r["NPCs"] or []:
            if n is not None and npcs[n]["Metadata"]:
                lines_of.setdefault(npcs[n]["Metadata"], []).append(r)

    def mod(i):
        m = mods[i]
        return {"id": m["Id"], "stats": {sid(m[f"Stat{k}"]): m[f"Stat{k}Value"][0] for k in range(1, 9)
                                         if m[f"Stat{k}"] is not None}}

    def skill(i, variety):
        g = ge[i]
        a = acts[g["ActiveSkill"]]["Id"] if g["ActiveSkill"] is not None else None
        key = anim[g["Animation"]]["Id"] if g["Animation"] is not None else None
        levels = sorted(per_level.get(i, []), key=lambda r: r["Level"])
        first = levels[0] if levels else None
        clip, length, hit = clip_timing(variety, key)
        out = {"effect": g["Id"], "row": i, "skill": a, "animation": key, "clip": clip, "clipMs": length, "hitMs": hit,
               "cooldownMs": first["Cooldown"] if first else 0, "uses": first["StoredUses"] if first else 0,
               "sets": []}
        for s in [g["StatSet"]] + (g["AdditionalStatSets"] or []):
            if s is None:
                continue
            st = gess[s]
            const = dict(zip(map(sid, st["ConstantStats"] or []), st["ConstantStatsValues"] or []))
            rows = sorted(set_levels.get(s, []), key=lambda r: r["GemLevel"])
            floats = dict(zip(map(sid, rows[0]["FloatStats"] or []), rows[0]["FloatStatsValues"] or [])) if rows else {}
            added = dict(zip(map(sid, rows[0]["AdditionalStats"] or []), rows[0]["AdditionalStatsValues"] or [])) if rows else {}
            entry = {"id": st["Id"], "baseEffectiveness": round(st["BaseEffectiveness"], 4),
                     "incrementalEffectiveness": round(st["DamageIncrementalEffectiveness"], 5)}
            # A stat set may give only one end (the other then equals it).
            hitd = {}
            for t in TYPES:
                lo, hi = floats.get(f"spell_minimum_base_{t}_damage"), floats.get(f"spell_maximum_base_{t}_damage")
                if lo is not None or hi is not None:
                    hitd[t] = [round(lo if lo is not None else hi, 4), round(hi if hi is not None else lo, 4)]
            dot = {t: round(floats[f"base_{t}_damage_to_deal_per_minute"], 4) for t in TYPES
                   if f"base_{t}_damage_to_deal_per_minute" in floats}
            shape = {k: v for k, v in {**const, **added}.items() if k in SHAPE}
            if rows and rows[0]["BaseMultiplier"]:
                entry["moreDamagePermyriad"] = rows[0]["BaseMultiplier"]
            summons = sorted({summoned[v] for k, v in {**const, **added}.items()
                              if ("minion" in (k or "") or "summon" in (k or "")) and v in summoned})
            if summons: entry["summons"] = summons
            if hitd: entry["hit"] = hitd
            if dot: entry["dotPerMinute"] = dot
            if shape: entry["shape"] = shape
            out["sets"].append(entry)
        return out

    # Placements: (variety row, area or None, kind) for every boss of the scope.
    area_by_id = {a["Id"]: a for a in wa}
    placements = []
    for area in wa:
        kind = kind_of(area)
        if kind is None or area["Id"].startswith("BossRush_"):
            continue
        placements += [(b, area, kind) for b in area["Bosses_MonsterVarietiesKeys"] or [] if b is not None]
    row_of = {v["Id"]: v["_row"] for v in mv}
    for vid, (area_id, kind) in EXTRA_VARIETIES.items():
        if vid in row_of and area_id in area_by_id:
            placements.append((row_of[vid], area_by_id[area_id], kind))
    placed = {b for b, _, _ in placements} | {b for a in wa for b in a["Bosses_MonsterVarietiesKeys"] or [] if b is not None}
    placements += [(v["_row"], None, "standalone") for v in mv if v["BossHealthBar"] and v["_row"] not in placed]
    placements = [(b, a, k) for b, a, k in placements if not (mv[b]["Name"] or "").startswith("[DNT")]

    # One steamdump run for every file the bosses need (a run per file takes seconds).
    paths = set()
    for b in {b for b, _, _ in placements}:
        v = mv[b]
        paths.update(v["ACTFiles"] or []); paths.update(v["AOFiles"] or [])
        paths.add((v["BaseMonsterTypeIndex"] or v["Id"]) + ".ot")
    paths = sorted(p for p in paths if p)
    for i in range(0, len(paths), 200):
        mvs.fetch(paths[i:i + 200])

    bosses = {}
    for b, area, kind in placements:
        v = mv[b]
        where = [{"area": area["Id"], "name": area["Name"], "level": area["AreaLevel"], "kind": kind}] if area else []
        if v["Id"] in bosses:
            bosses[v["Id"]]["areas"] += where
            continue
        states, delay = ot_facts(v["BaseMonsterTypeIndex"] or v["Id"])
        lines = {}
        for r in lines_of.get(v["Id"], []):
            move = re.sub(r"_?(\d+|Random)$", "", r["Id"]) or r["Id"]
            lines.setdefault(move, []).append({"id": r["Id"], "text": r["Text"]})
        bosses[v["Id"]] = {
            "id": v["Id"], "row": b, "name": v["Name"], "areas": where,
            "lifeMultiplier": v["LifeMultiplier"], "damageMultiplier": v["DamageMultiplier"],
            "experienceMultiplier": v["ExperienceMultiplier"], "attackMs": v["AttackSpeed"],
            "attackDistance": [v["MinimumAttackDistance"], v["MaximumAttackDistance"]], "size": v["ObjectSize"],
            "speed": v["MovementSpeed"], "poise": v["PoiseThreshold"], "crit": round(v["AttackCrit"], 4),
            "bossBar": v["BossHealthBar"],
            "damageSpread": mtypes[v["MonsterType"]]["DamageSpread"] if v["MonsterType"] is not None else 20,
            "resistances": [resist[r]["Id"] for r in (mtypes[v["MonsterType"]]["MonsterResistances"] or [])
                            if r is not None] if v["MonsterType"] is not None else [],
            "questFlag": qf[v["Questflag"]]["Id"] if v["Questflag"] is not None else None,
            "mods": [mod(m) for m in (v["Special_Mods"] or []) + (v["Endgame_Mods"] or []) if m is not None],
            "sharedStates": states, "dropDelayMs": delay,
            "skills": [skill(g, v) for g in v["GrantedEffects"] or [] if g is not None],
            "lines": [{"move": k, "lines": vs} for k, vs in lines.items()]}
    out = sorted(bosses.values(), key=lambda x: (min([a["level"] for a in x["areas"]] or [999]), x["id"]))
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        json.dump(out, f, ensure_ascii=False, indent=1)
    kinds = {}
    for x in out:
        for k in [a["kind"] for a in x["areas"]] or ["standalone"]:
            kinds[k] = kinds.get(k, 0) + 1
    print(f"{len(out)} bosses, {sum(len(x['skills']) for x in out)} skills, "
          f"{sum(len(l['lines']) for x in out for l in x['lines'])} lines, placements {kinds} -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
