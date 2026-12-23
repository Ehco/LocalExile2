"""Writes data/poe2/uniques.json: every PoE2 unique item with its base type, its fixed mods (Mods.datc64 rows with their
HASH16 and roll ranges), its name word and its art (PORTING-POE2.md, wave 70).

    python scripts/re/poe2/uniques.py [--offline]
    python scripts/re/poe2/uniques.py --echo-only artifacts/poe2-trial/data/poe2/uniques.json

--echo-only creates a new one-item catalog beside a staged item-types.json. It uses only local game
tables, without downloading pages. The full import uses the same native Reflection grant lookup.

The client's data names the uniques (Words wordlist 6) and their art (UniqueStashLayout -> ItemVisualIdentity) but not
their bases or mods: unique mods are ordinary Mods rows (GenerationType 3, "Unique..." Ids) that no table ties to a
unique. The list and each unique's mods come from poe2db.tw (one page per unique: the popup's lines and, per mod, its
family, domain, generation type and stats with their ranges); each mod is then matched to the Mods row with the same
generation type, domain, family, stats in order and ranges. Pages are cached in Tools/re/out/poe2db (--offline reads the
cache only).

Per unique: name, word (Words HASH32, the item data's name), base (BaseItemTypes Id), visualIdentity (the stash layout's
ItemVisualIdentity HASH16; the base's when the unique has no layout row), gold (UniqueGoldPrices Price for the name word,
0 without a row; POE2_UNIQUES_OUT writes elsewhere), stash (UniqueStashTypes Id), level and the
attribute requirements poe2db shows, section (poe2db's Weapon / Armour / Other / Cultivated), release (the league it came
with), legacy (no UniqueStashLayout row: not in this client's unique collection), mods [{id, hash, text, stats [{id, min,
max}]}] in the tooltip's order (the base's own implicits are left out: the server rolls them from the type), and unmatched
(lines no Mods row matched; the server leaves them off). A "source" added by hand ({"monster": MonsterVarieties Id} or
{"area": WorldAreas Id}: the only place the unique drops) is kept; without one it drops anywhere.
"""
import argparse
import html
import json
import os
import re
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

import dat

OUT = os.environ.get("POE2_UNIQUES_OUT") or os.path.join(dat.REPO, "data", "poe2", "uniques.json")
WEB = os.path.join(dat.REPO, "Tools", "re", "out", "poe2db")
SITE = "https://poe2db.tw"
LIST = "/us/Unique_item"
OFFLINE = False


def page(path):
    """A poe2db page, from the cache or fetched (with a pause between fetches)."""
    os.makedirs(WEB, exist_ok=True)
    f = os.path.join(WEB, re.sub(r"[^A-Za-z0-9_.%-]", "_", path.strip("/")) + ".html")
    if os.path.exists(f):
        return open(f, encoding="utf-8").read()
    if OFFLINE:
        raise SystemExit(f"{path}: not cached (--offline)")
    req = urllib.request.Request(SITE + path, headers={"User-Agent": "Mozilla/5.0 (item data generator)"})
    for attempt in range(3):
        try:
            body = urllib.request.urlopen(req, timeout=60).read().decode("utf-8")
            break
        except Exception as e:  # noqa: BLE001 (network errors of any kind: retry, then stop)
            if attempt == 2:
                raise SystemExit(f"{path}: {e}")
            time.sleep(5)
    open(f, "w", encoding="utf-8").write(body)
    time.sleep(0.4)
    return body


def text(fragment):
    """Visible text of an HTML fragment: tags dropped, entities decoded, the range dash as "-", spaces collapsed."""
    t = re.sub(r"<br\s*/?>", "\n", fragment)
    t = re.sub(r"<[^>]+>", "", t)
    t = html.unescape(t).replace("\u2014", "-").replace("\u2013", "-").replace("\ufffd", "-")
    return "\n".join(re.sub(r"\s+", " ", line).strip() for line in t.split("\n")).strip()


SECTIONS = {"WeaponUnique": "weapon", "ArmourUnique": "armour", "OtherUnique": "other", "CultivatedUniques": "cultivated"}


def kept_sources(path):
    """The hand-entered "source" of each unique in the file about to be rewritten, by name."""
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8") as f:
        return {u["name"]: u["source"] for u in json.load(f) if u.get("source") is not None}


def unique_list():
    """[(name, page path, base name, section)] in the list page's order, each name once."""
    body = page(LIST)
    marks = sorted((m.start(), SECTIONS[m.group(1)]) for m in re.finditer(r'id="(' + "|".join(SECTIONS) + r')"', body))
    out, seen = [], set()
    for m in re.finditer(r'href="(/us/[^"]+)"><span class="uniqueName">([^<]*)</span>\s*<span class="uniqueTypeLine">([^<]*)', body):
        name = html.unescape(m.group(2)).strip()
        section = next((s for at, s in reversed(marks) if at < m.start()), "other")
        if name in seen:
            continue
        seen.add(name)
        out.append((name, m.group(1), html.unescape(m.group(3)).strip(), section))
    return out


def parse(body):
    """The unique page's popup (requirements, implicit and explicit lines, flavour), name-value cards and mod cards."""
    pop = body[body.find("UniquePopup"):]
    pop = pop[:pop.find('class="itemboximage"')]
    req = re.search(r'class="requirements">(.*?)</div>', pop, re.S)
    req = text(req.group(1)) if req else ""
    level = re.search(r"Level (\d+)", req)
    attrs = {k: int(v) for v, k in re.findall(r"(\d+) (Str|Dex|Int)", req)}
    implicit = [text(x) for x in re.findall(r'<div class="implicitMod">(.*?)</div>', pop, re.S)]
    explicit = [text(x) for x in re.findall(r'<div class="explicitMod">(.*?)</div>', pop, re.S)]
    flavour = re.search(r'<div class="FlavourText">(.*?)</div>', pop, re.S)
    cards = {text(k): text(v) for k, v in re.findall(r'<div class="name">(.*?)</div>\s*<div class="value">(.*?)</div>', body, re.S)}
    mods = []
    for head, table in re.findall(r'<h5 class="card-header">((?:(?!</h5>).)*)</h5>\s*<table[^>]*>(.*?)</table>', body, re.S):
        rows = dict((text(k), v) for k, v in re.findall(r"<tr><th>(.*?)<td>(.*?)(?=<tr>|$)", table, re.S))
        if "GenerationType" not in rows or "Stats" not in rows:
            continue
        stats = []
        for li in re.findall(r"<li>(.*?)</li>", rows["Stats"], re.S):
            # "spell damage +% <badge>60 <ndash>-</ndash> 100</badge> <badge>Global</badge>": the badge holds the range
            # (one number for a fixed value), the dash in a span of its own.
            m = re.match(r"\s*(.*?)\s*<span class=\"badge bg-primary\">", li, re.S)
            if not m:
                continue
            r = re.match(r"\s*(-?\d+)(?:\s*-\s*(-?\d+))?", text(li[m.end():]))
            if not r:
                continue
            lo = int(r.group(1))
            stats.append((text(m.group(1)), lo, int(r.group(2)) if r.group(2) else lo))
        gen = re.search(r"\((\d+)\)", text(rows["GenerationType"]))
        dom = re.search(r"\((\d+)\)", text(rows.get("Domains", "")))
        mods.append({"text": text(head), "family": text(rows.get("Family", "")), "generation": int(gen.group(1)) if gen else None,
                     "domain": int(dom.group(1)) if dom else None, "stats": stats})
    return {"level": int(level.group(1)) if level else 1, "attributes": attrs, "implicit": implicit, "explicit": explicit,
            "flavour": text(flavour.group(1)) if flavour else None, "release": cards.get("Release Version"),
            "baseType": cards.get("BaseType"), "mods": mods}


def echo_page(output, mods, families, stats_of):
    """The 1.0 sword's own IterExsilium rows supply the ranges without a web page."""
    with output.with_name("item-types.json").open(encoding="utf-8") as source:
        blade = next((b for b in json.load(source) if b["id"].endswith("/FourTwoHandSwordUnique3")), None)
    if not blade:
        raise ValueError("Echo needs the 1.0 Primordial Blade in the staged item-types.json")
    req = blade["requirements"]
    cards = []
    # Feed the usual matcher in tooltip order. Some older unique rows share these rolls.
    # Keeping the same tie-breaking as the full import also preserves existing saves.
    for m in reversed(mods):
        if m["Id"].startswith("IterExsilium"):
            cards.append({"text": "", "generation": m["GenerationType"], "domain": m["Domain"],
                          "family": families[m["Families"][0]] if m["Families"] else "",
                          "stats": [(s.replace("_", " "), lo, hi) for s, lo, hi in stats_of(m)]})
    if len(cards) != 11:
        raise ValueError(f"Expected 11 Echo modifiers, found {len(cards)}. Check the client build.")
    return {"baseType": blade["name"], "level": blade["dropLevel"], "release": None,
            "attributes": {"Str": req["strength"], "Dex": req["dexterity"]}, "implicit": [], "mods": cards}


def echo_implicits(base, mods, bases):
    # The level-20 grant is a popup line without a mod card. Its dummy stat alone also
    # matches unrelated grants. Verify the relationship through ModGrantedSkills instead.
    gems = dat.table("SkillGems")
    grant = next((mods[g["Mod"]] for g in dat.table("ModGrantedSkills")
                  if g["Mod"] is not None and mods[g["Mod"]]["Id"] == "UniqueGrantsReflection1"
                  and g["Skill"] is not None and bases[gems[g["Skill"]]["BaseItemType"]]["Id"]
                  == "Metadata/Items/Gems/SkillGemReflection"), None)
    if not grant:
        raise ValueError("Missing UniqueGrantsReflection1 -> SkillGemReflection in the local tables")
    # Unique implicits replace all the base implicits in Poe2Uniques.Create and Restore.
    jewel = next((mods[i] for i in base["Implicit_Mods"] or [] if mods[i]["Id"] == "SwordImplicitBejewelledDummyStat1"), None)
    if not jewel:
        raise ValueError("Missing Bejewelled implicit on the Primordial Blade")
    return [(jewel, "Bejewelled"), (grant, "Grants Skill: Level 20 Reflection")]


def main(echo_only=None):
    if echo_only and echo_only.exists():
        raise SystemExit(f"Refusing to replace {echo_only} with a one-item catalog")
    bases = dat.table("BaseItemTypes")
    mods, stat_ids = dat.table("Mods"), [r["Id"] for r in dat.table("Stats")]
    families = [r["Id"] for r in dat.table("ModFamily")]
    words = dat.table("Words")
    layout = dat.table("UniqueStashLayout")
    stash_types = dat.table("UniqueStashTypes")
    visuals = dat.table("ItemVisualIdentity")
    # The gold a unique adds to its base's value (client 0x1426fb140: UniqueGoldPrices looked up by the item's name word,
    # its Price + the base's GoldBaseTypePrices cost; no row: the base alone). Its Name column is the Words row.
    unique_gold = {r["Name"]: r["Price"] for r in dat.table("UniqueGoldPrices")}

    # Bases by name: PoE2's own ("/Four" files) before PoE1's leftovers of the same name.
    by_name = {}
    for r in sorted(bases, key=lambda r: "/Four" not in r["Id"]):
        if r["Name"]:
            by_name.setdefault(r["Name"], r)
    word_by_text = {}
    for w in words:
        if w["Wordlist"] == 6:
            word_by_text.setdefault(w["Text"], w)
    layout_by_word = {}
    for r in layout:
        if not r["IsAlternateArt"] and r["RenamedVersion"] is None:
            layout_by_word.setdefault(r["WordsKey"], r)

    def stats_of(m):
        out = []
        for i in range(1, 9):
            k = m[f"Stat{i}"]
            if k is None:
                break
            lo, hi = m[f"Stat{i}Value"]
            out.append((stat_ids[k], min(lo, hi), max(lo, hi)))
        return out

    # Mods rows by (generation type, domain, stat ids with spaces, sorted): the poe2db card names stats so, in its own
    # order (Adds 10-14 to 16-20: maximum before minimum); the item data keeps the row's order (stats_of).
    def spaced(stat):
        return stat.replace("_", " ")

    index = {}
    for m in mods:
        st = stats_of(m)
        if st:
            index.setdefault((m["GenerationType"], m["Domain"], tuple(sorted(spaced(s[0]) for s in st))), []).append((m, st))

    def match(card):
        key = (card["generation"], card["domain"], tuple(sorted(s[0] for s in card["stats"])))
        want = {name: (min(lo, hi), max(lo, hi)) for name, lo, hi in card["stats"]}
        found = []
        for m, st in index.get(key, []):
            ranges = {spaced(s): (lo, hi) for s, lo, hi in st}
            fams = {families[f] for f in m["Families"] or []}
            score = (ranges == want) * 4 + (card["family"] in fams) * 2 + m["Id"].startswith("Unique")
            found.append((score, m, st))
        if not found:
            return None
        found.sort(key=lambda x: -x[0])
        best = found[0]
        return best if best[0] >= 4 else None  # the ranges must agree

    out, misses = [], 0
    entries = [("Echo of Kalandra", None, "Primordial Blade", "weapon")] if echo_only else unique_list()
    for name, path, base_name, section in entries:
        p = echo_page(echo_only, mods, families, stats_of) if echo_only else parse(page(path))
        base = by_name.get(p["baseType"] or base_name) or by_name.get(base_name)
        word = word_by_text.get(name)
        row = layout_by_word.get(word["_row"]) if word else None
        echo = name == "Echo of Kalandra" and base and base["Id"].endswith("/FourTwoHandSwordUnique3")
        if echo_only and not (echo and row):
            raise ValueError("Missing Echo of Kalandra base, name or unique stash layout in this client")
        own = {mods[k]["HASH16"] for k in (base["Implicit_Mods"] if base else []) or []}
        entry_mods, unmatched = [], []
        for card in p["mods"]:
            hit = match(card)
            if hit is None:
                unmatched.append(card["text"])
                continue
            _, m, st = hit
            if m["HASH16"] in own or (echo and any(s[0] == "dummy_stat_display_nothing" for s in st)):
                continue
            # A line the popup shows among the implicits (above the separator) is one of the unique's own implicits.
            first = card["text"].split("\n")[0]
            implicit = any(first == line.split("\n")[0] for line in p["implicit"])
            entry_mods.append({"id": m["Id"], "hash": m["HASH16"], "text": card["text"], **({"implicit": True} if implicit else {}),
                               "stats": [{"id": s, "min": lo, "max": hi} for s, lo, hi in st]})
        if echo_only and (unmatched or len(entry_mods) != 11):
            raise ValueError("Could not match all eleven Echo modifiers")
        if echo:
            for m, label in echo_implicits(base, mods, bases):
                entry_mods.append({"id": m["Id"], "hash": m["HASH16"], "text": label, "implicit": True,
                                   "stats": [{"id": s, "min": lo, "max": hi} for s, lo, hi in stats_of(m)]})
        misses += len(unmatched)
        visual = visuals[row["ItemVisualIdentityKey"]]["HASH16"] if row and row["ItemVisualIdentityKey"] is not None else None
        out.append({"name": name, "word": word["HASH32"] if word else None, "base": base["Id"] if base else None,
                    "baseName": p["baseType"] or base_name, "visualIdentity": visual,
                    "stash": stash_types[row["UniqueStashTypesKey"]]["Id"] if row and row["UniqueStashTypesKey"] is not None else None,
                    "level": p["level"], "gold": unique_gold.get(word["_row"], 0) if word else 0, "attributes": p["attributes"], "section": section, "release": p["release"],
                    **({"legacy": True} if row is None else {}), "mods": entry_mods,
                    **({"unmatched": unmatched} if unmatched else {})})
    output = echo_only or OUT
    sources = {} if echo_only else kept_sources(OUT)
    for u in out:
        if u["name"] in sources:
            u["source"] = sources.pop(u["name"])
    if sources:
        print(f"sources of uniques no longer listed, dropped: {', '.join(sorted(sources))}", file=sys.stderr)
    with open(output, "x" if echo_only else "w", encoding="utf-8") as f:
        f.write("[\n" + ",\n".join(" " + json.dumps(r, ensure_ascii=False, separators=(",", ":")) for r in out) + "\n]\n")
    print(f"{len(out)} uniques ({sum(1 for u in out if u['base'] is None)} without a base, "
          f"{sum(1 for u in out if u['word'] is None)} without a name word, {misses} mod lines unmatched) -> {output}", file=sys.stderr)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--offline", action="store_true", help="Use only cached poe2db pages")
    parser.add_argument("--echo-only", type=Path, metavar="NEW_FILE", help="Generate only Echo from local tables")
    args = parser.parse_args()
    OFFLINE = args.offline
    main(args.echo_only)
