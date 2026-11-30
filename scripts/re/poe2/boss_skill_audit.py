"""Checks the boss scripts' moves against the game data (PORTING-POE2.md, wave 89).

    python scripts/re/poe2/boss_skill_audit.py [--json out.json] [--fix]

For every move the Act 1 and Act 2/3 boss scripts name (src/GameServer.Core/Protocol/Instance/Bosses/BossesAct1.cs,
BossesAct2And3.cs) it reads the effect's game data at the boss's area level and prints a markdown table of what
disagrees:

- cooldown: GrantedEffectsPerLevel's Cooldown at the level against the script's (a script cooldown on an effect whose
  data has none is the server's pacing of the AI and is listed as "pacing", not as an error);
- damage: where a move's hit comes from (its "source"), and what it should be:
  * the effect's own stat set has spell_minimum/maximum_base_*_damage floats: a spell, float × BaseEffectiveness ×
    (3.885209 + 0.3885 (L − 1)) × (1 + DamageIncrementalEffectiveness)^(L − 1) × (1 + BaseMultiplier / 10000)
    (B3's fit, Poe2BossesLate.SpellBase; 0.2137 per level for a stat set without incremental effectiveness);
  * the effect is an attack (melee, geometry_attack, any *attack* ActiveSkills, a leap or charge): 1 + its
    BaseMultiplier / 10000 over the boss's hit;
  * else (an empty action, a trigger, a daemon) the triggered effect of the same boss that shares the most words with
    it, the words every third effect of the boss has (its name: "GiantSnakeBoss") left out, by the same two rules; a
    source with only a damage over time (ground) deals no hit;
  Act 2/3 write a spell as DamageMore over the boss's attack (DefaultMonsterStats Damage × DamageMultiplier at the
  level); Act 1 as .Spell(BaseEffectiveness) or SpellDamage(b, BaseEffectiveness);
- ailments: the stats of the source's sets that inflict or convert (freeze, chill, ignite, poison, bleed, ...).

--fix rewrites the Act 2/3 DamageMore values in place (the line's "DamageMore = x /* ... */"), only where the
difference is over 1 %.

The data comes from dat.py (POE2_BUNDLES, cached in Tools/re/out/poe2) and data/poe2/default-monster-stats.json.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

BOSSES = os.path.join(REPO, "src", "GameServer.Core", "Protocol", "Instance", "Bosses")
SOURCES = [os.path.join(BOSSES, n) for n in ("BossesAct1.cs", "BossesAct2And3.cs")]
LEVELS = os.path.join(REPO, "data", "poe2", "default-monster-stats.json")
AILMENT = re.compile(r"(freeze|chill|ignite|shock|poison|bleed|maim|blind|electrocute|stun|hinder|_to_convert_to_|"
                     r"always_|_to_gain_as_)", re.I)
MOVE = re.compile(r'(BossMovePoe2\.(Melee|Circle|Cone|Line|Projectile|Summon|Custom)|BeiraRunes)\("([A-Za-z0-9_]+)"')
ATTACK_SKILLS = {"melee", "geometry_attack", "leap_slam", "dash_attack_to_target", "table_charge", "shield_charge",
                 "monster_projectile_weapon", "geometry_projectiles_attack", "effect_driven_attack"}
SCALED, FLAT, BASE = 0.3885, 0.2137, 3.885209
# Word matches that pick the wrong triggered hit (checked by hand against the boss's effects, wave 89).
UNSURE = {"GSSerpentCasterBossSnakeSwarm", "MDPerennialKingObsidianBall", "EASForsakenSonDoubleLacerate",
          "TeleportMastodonNecromancerBoss", "SOStationaryLaserTarget", "EASPerennialKingLightningSpray", "EAARathbreakerLacerateSlam"}
# The Act 1 scripts' variety constants -> MonsterVarieties Id, to find a move's boss in BossesAct1.cs.


def call_end(text, start):
    """The end of the call starting at text[start] ('BossMovePoe2.X(' ...): its parentheses, then any chained
    .Tune(...) / .Spell(...) and a 'with { ... }'."""
    i = text.index("(", start)
    depth = 0
    while True:
        c = text[i]
        if c == "(":
            depth += 1
        elif c == ")":
            depth -= 1
            if depth == 0:
                break
        i += 1
    i += 1
    while True:
        m = re.match(r"\s*\.(Tune|Spell)\(", text[i:])
        if m:
            j = i + m.end() - 1
            depth = 0
            while True:
                if text[j] == "(":
                    depth += 1
                elif text[j] == ")":
                    depth -= 1
                    if depth == 0:
                        break
                j += 1
            i = j + 1
            continue
        m = re.match(r"\s*with\s*\{", text[i:])
        if m:
            i = text.index("}", i) + 1
            continue
        return i


def parse_moves(path):
    """[(file, line, kind, effect, fields, span)] for every move call."""
    text = open(path, encoding="utf-8").read()
    out = []
    for m in MOVE.finditer(text):
        end = call_end(text, m.start())
        body = text[m.end():end]
        # A nested move (a helper's argument) belongs to its own entry.
        if (n := MOVE.search(body)):
            body = body[:n.start()]
        f = {}
        for key in ("cooldown", "damageMore", "delaySeconds", "radiusCells", "weight"):
            if (v := re.search(rf"\b{key}:\s*([0-9.]+)", body)):
                f[key] = float(v.group(1))
        for key in ("DamageMore", "ActionSeconds", "DelaySeconds"):
            if (v := re.search(rf"\b{key}\s*=\s*([0-9.]+)", body)):
                f[key] = float(v.group(1))
        if (v := re.search(r"\.Spell\(([0-9.]+)(?:,\s*more:\s*([0-9.]+))?\)", body)):
            f["spell"] = float(v.group(1))
            if v.group(2):
                f["spellMore"] = float(v.group(2))
        if (v := re.search(r"SpellDamage\(b,\s*([0-9.]+)", body)):
            f["spell"] = float(v.group(1))
        # The script's level: its summary's "(G2_1, level 16)" (Act 2/3) above the move.
        if (lv := list(re.finditer(r"/// <summary>[^\n]*level (\d+)", text[:m.start()]))):
            f["level"] = int(lv[-1].group(1))
        out.append((os.path.basename(path), text.count("\n", 0, m.start()) + 1, m.group(2) or m.group(1), m.group(3), f))
    return out


def words(effect):
    return set(w.lower() for w in re.findall(r"[A-Z][a-z]+|[0-9]+|[A-Z]+(?![a-z])", effect))


def main():
    ge = dat.table("GrantedEffects"); gepl = dat.table("GrantedEffectsPerLevel")
    gess = dat.table("GrantedEffectStatSets"); gesspl = dat.table("GrantedEffectStatSetsPerLevel")
    stats = dat.table("Stats"); mv = dat.table("MonsterVarieties"); wa = dat.table("WorldAreas")
    acts = dat.table("ActiveSkills")
    damage_at = {r["level"]: r["damage"] for r in json.load(open(LEVELS))}
    sid = lambda i: stats[i]["Id"] if i is not None else None
    ge_by_id = {r["Id"]: r["_row"] for r in ge}
    per_level, set_levels = {}, {}
    for r in gepl:
        per_level.setdefault(r["GrantedEffect"], []).append(r)
    for r in gesspl:
        set_levels.setdefault(r["StatSet"], []).append(r)
    level_of = {}
    for a in wa:
        if a["IsMapArea"]:
            continue
        for b in a["Bosses_MonsterVarietiesKeys"] or []:
            if b is not None:
                level_of.setdefault(b, a["AreaLevel"])
    owners = {}
    for v in mv:
        for g in v["GrantedEffects"] or []:
            if g is not None:
                owners.setdefault(g, []).append(v["_row"])

    def at(rows, key, level):
        best = None
        for r in sorted(rows, key=lambda r: r[key]):
            if best is None or r[key] <= level:
                best = r
        return best

    def facts(effect, level):
        g = ge[effect]
        lvl = at(per_level.get(effect, []), "Level", level)
        sets = []
        for s in [g["StatSet"]] + (g["AdditionalStatSets"] or []):
            if s is None:
                continue
            st = gess[s]
            row = at(set_levels.get(s, []), "GemLevel", level)
            const = dict(zip(map(sid, st["ConstantStats"] or []), st["ConstantStatsValues"] or []))
            added = dict(zip(map(sid, row["AdditionalStats"] or []), row["AdditionalStatsValues"] or [])) if row else {}
            floats = dict(zip(map(sid, row["FloatStats"] or []), row["FloatStatsValues"] or [])) if row else {}
            implicit = [sid(i) for i in st["ImplicitStats"] or []]
            hit = {k: v for k, v in floats.items() if k and k.startswith("spell_") and "_base_" in k}
            dot = {k: v for k, v in floats.items() if k and "per_minute" in k}
            sets.append({"id": st["Id"], "baseEffectiveness": round(st["BaseEffectiveness"], 4),
                         "incremental": round(st["DamageIncrementalEffectiveness"], 5),
                         "baseMultiplier": row["BaseMultiplier"] if row else 0, "hit": hit, "dot": dot,
                         "ailments": {k: v for k, v in {**const, **added}.items() if k and AILMENT.search(k)}
                         | {k: 1 for k in implicit if k and AILMENT.search(k)}})
        active = acts[g["ActiveSkill"]]["Id"] if g["ActiveSkill"] is not None else ""
        return {"effect": g["Id"], "row": effect, "active": active, "castMs": g["CastTime"],
                "cooldownMs": lvl["Cooldown"] if lvl else 0, "sets": sets}

    def spell_avg(s, level):
        l = max(1, level) - 1
        base = s["baseEffectiveness"] * (BASE + (SCALED if s["incremental"] > 0 else FLAT) * l) * (1 + s["incremental"]) ** l
        lo = sum(v for k, v in s["hit"].items() if "_minimum_" in k)
        hi = sum(v for k, v in s["hit"].items() if "_maximum_" in k)
        return (lo + hi) / 2 * base * (1 + s["baseMultiplier"] / 10000)

    def is_attack(d):
        return d["active"] in ATTACK_SKILLS or ("attack" in d["active"] and not d["active"].startswith("empty_action"))

    def has_hit(d):
        # A BaseMultiplier of its own marks a hit too (a teleport strike, a ground slam of its own ActiveSkills kind).
        return any(s["hit"] for s in d["sets"]) or is_attack(d) or any(s["baseMultiplier"] for s in d["sets"])

    def source_of(d, boss, level):
        """The effect whose hit the move deals: itself, else the best-matching triggered effect of the boss."""
        if has_hit(d) or boss is None:
            return d, 99
        effects = [g for g in mv[boss]["GrantedEffects"] or [] if g is not None]
        common = {}
        for g in effects:
            for w in words(ge[g]["Id"]):
                common[w] = common.get(w, 0) + 1
        noise = {w for w, c in common.items() if c * 3 >= len(effects)}
        mine = words(d["effect"]) - noise - {"eas", "eaa", "gt", "md", "eg", "ed", "eds", "ea", "start", "end"}
        best, score = None, 0
        for g in effects:
            if g == d["row"]:
                continue
            cand = facts(g, level)
            if not has_hit(cand) and not any(s["dot"] for s in cand["sets"]):
                continue
            sc = len(words(cand["effect"]) & mine)
            if sc > score:
                best, score = cand, sc
        return (best, score) if best else (d, 0)

    report, rows = [], []
    fixes = {}
    for path in SOURCES:
        for file, line, kind, effect, f in parse_moves(path):
            if kind == "Summon":
                continue
            if effect not in ge_by_id:
                rows.append((file, line, effect, "effect", "-", "no GrantedEffects row"))
                continue
            e = ge_by_id[effect]
            bosses = [b for b in owners.get(e, []) if b in level_of] or owners.get(e, [])
            boss = bosses[0] if bosses else None
            level = f.get("level") or min((level_of.get(b, 1) for b in bosses), default=1)
            d = facts(e, level)
            src, score = source_of(d, boss, level)
            # A fix needs the source to be the effect itself or to share a word with it beyond the boss's name; the
            # matches checked by hand and found wrong are left as the script has them.
            sure = score >= 1 and effect not in UNSURE
            spell = next((s for s in src["sets"] if s["hit"]), None)
            ailments = {k: v for s in src["sets"] for k, v in s["ailments"].items()}
            expect = None
            if spell is not None:
                attack = damage_at.get(level, 0) * (mv[boss]["DamageMultiplier"] if boss is not None else 100) / 100
                expect = ("spell", spell_avg(spell, level) / attack if attack else 0, spell["baseEffectiveness"])
            elif is_attack(src) or any(s["baseMultiplier"] for s in src["sets"]):
                bm = src["sets"][0]["baseMultiplier"] if src["sets"] else 0
                expect = ("attack", 1 + bm / 10000, None)
            elif any(s["dot"] for s in src["sets"]):
                expect = ("dot", None, None)
            entry = {"file": file, "line": line, "kind": kind, "effect": effect, "level": level, "script": f,
                     "castMs": d["castMs"], "cooldownMs": d["cooldownMs"], "source": src["effect"],
                     "expect": expect, "ailments": ailments, "match": score}
            report.append(entry)
            cd = f.get("cooldown")
            if cd is not None and abs(cd * 1000 - d["cooldownMs"]) > 1:
                what = "pacing (data: none)" if d["cooldownMs"] == 0 else f"{d['cooldownMs'] / 1000:g} s (GEPL L{level})"
                rows.append((file, line, effect, "cooldown", f"{cd:g} s", what))
            if expect is None:
                continue
            more = f.get("DamageMore", f.get("damageMore"))
            if expect[0] == "spell":
                if "spell" in f:
                    if abs(f["spell"] - expect[2]) > 0.011:
                        rows.append((file, line, effect, "spell BaseEffectiveness", f"{f['spell']:g}",
                                     f"{expect[2]:g} ({src['effect']})"))
                elif file.endswith("Act2And3.cs") and (more is None or abs(more - expect[1]) > max(0.01 * expect[1], 0.0015)):
                    rows.append((file, line, effect, "DamageMore", "none" if more is None else f"{more:g}",
                                 f"{expect[1]:.3f} spell ({src['effect']}, L{level})"))
                    if sure:
                        fixes[(file, line)] = (effect, round(expect[1], 3), f"spell {src['effect']}, L{level}")
                elif file.endswith("Act1.cs") and kind not in ("Summon",) and more is None:
                    rows.append((file, line, effect, "damage", "attack hit", f"spell BaseEffectiveness {expect[2]:g} ({src['effect']})"))
            elif expect[0] == "attack":
                want = expect[1]
                have = more if more is not None else 1 + (d["sets"][0]["baseMultiplier"] if d["sets"] else 0) / 10000
                if "spell" in f:
                    rows.append((file, line, effect, "damage", f"spell {f['spell']:g}", f"attack × {want:g} ({src['effect']})"))
                elif abs(have - want) > 0.011:
                    rows.append((file, line, effect, "DamageMore", f"{have:g}", f"{want:g} attack ({src['effect']})"))
                    if file.endswith("Act2And3.cs") and sure:
                        fixes[(file, line)] = (effect, round(want, 3), f"attack {src['effect']}")
            elif expect[0] == "dot" and more is not None and abs(more - 1) > 0.011:
                rows.append((file, line, effect, "damage", f"{more:g}", f"damage over time only ({src['effect']}): no hit"))
    out = sys.argv[sys.argv.index("--json") + 1] if "--json" in sys.argv else None
    if out:
        with open(out, "w", encoding="utf-8") as fh:
            json.dump(report, fh, indent=1)
    print("| file:line | effect | field | script | game data |")
    print("|---|---|---|---|---|")
    for r in rows:
        print("| {}:{} | `{}` | {} | {} | {} |".format(*r))
    print(f"{len(report)} moves checked, {len(rows)} differences, {len(fixes)} DamageMore fixes", file=sys.stderr)
    if "--fix" in sys.argv:
        apply_fixes(fixes)


def apply_fixes(fixes):
    """Rewrites the Act 2/3 moves' DamageMore on their lines (adds one to a move that has none)."""
    path = os.path.join(BOSSES, "BossesAct2And3.cs")
    lines = open(path, encoding="utf-8", newline="").read().split("\n")   # keeps each line's \r
    for (file, line), (effect, value, note) in fixes.items():
        if not file.endswith("Act2And3.cs"):
            continue
        text = lines[line - 1]
        new = f"DamageMore = {value:g} /* {note} */"
        if re.search(r"DamageMore = [0-9.]+(\s*/\*[^*]*\*/)?", text):
            text = re.sub(r"DamageMore = [0-9.]+(\s*/\*[^*]*\*/)?", new, text, count=1)
        elif " with { " in text:
            text = text.replace(" with { ", " with { " + new + ", ", 1)
        else:
            text = re.sub(r"\)(,\s*)$", ") with { " + new + " }" + r"\1", text, count=1)
        lines[line - 1] = text
    with open(path, "w", encoding="utf-8", newline="") as fh:
        fh.write("\n".join(lines))


if __name__ == "__main__":
    main()
