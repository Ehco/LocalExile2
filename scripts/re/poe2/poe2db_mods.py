"""Writes scripts/re/poe2/poe2db-mods.json: the modifier weights poe2db.tw shows per item class (PORTING-POE2.md, wave 69).

    python scripts/re/poe2/poe2db_mods.py            fetches the pages (cached in Tools/re/out/poe2db) and writes the file
    python scripts/re/poe2/poe2db_mods.py --offline  only the cached pages

The client's Mods.datc64 has every SpawnWeight_Values entry at 0 or 1 on build 26744644: GGG keeps the real weights on
the server. poe2db.tw lists them per item class (https://poe2db.tw/us/<Class>#ModifiersCalc): each page embeds
`new ModsView({...})`, whose sections ("normal" the regular prefixes and suffixes, "corrupted" the Vaal implicits,
"desecrated", "essence", "perfect_essence", "corruption_upgrade", the Genesis tree ones ...) give per mod its Mods Id
(the hover link `Data\\Mods/<Id>`, or `Code` for an essence), level, GenerationType and `DropChance`, the weight.
A weight of 1 there is poe2db's "not known" (its corrupted tables say "Modifier weight information cannot be obtained
from game files").

The output is community data, not game data, so it is committed (the game files are not): mods.py merges it into
data/poe2/mods.json. Each page: {"page", "class" (ItemClasses Id), "domain", "mods": {section: [[Id, level, weight]]}}.
"""
import json
import os
import re
import sys
import time
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
CACHE = os.path.join(REPO, "Tools", "re", "out", "poe2db")
OUT = os.path.join(HERE, "poe2db-mods.json")
BASE = "https://poe2db.tw/us/"

# The item class pages of poe2db's Modifiers page (equipment, jewels, flasks and charms), each with the Tags of the
# class's most common base (item-types.json `tags`, "default" left out): mods.py takes the weight a page shows as the
# weight of the first of the mod's spawn tags these have, which is the one the game uses for such a base.
ARMOUR = {"Body_Armours": "body_armour", "Helmets": "helmet", "Gloves": "gloves", "Boots": "boots"}
PAGES = {
    "Amulets": ["amulet"], "Rings": ["ring"], "Belts": ["belt"],
    **{f"{slot}_{attr}": ["armour", tag, f"{attr}_armour"] for slot, tag in ARMOUR.items()
       for attr in ("str", "dex", "int", "str_dex", "str_int", "dex_int")},
    "Body_Armours_str_dex_int": ["armour", "body_armour", "str_dex_int_armour"],
    "Shields_str": ["armour", "shield", "str_armour", "str_shield"],
    "Shields_str_dex": ["armour", "shield", "str_dex_armour", "str_dex_shield"],
    "Shields_str_int": ["armour", "shield", "str_int_armour", "str_int_shield"],
    "Bucklers": ["armour", "buckler", "shield", "dex_armour", "dex_shield"], "Foci": ["armour", "focus", "int_armour"],
    "Quivers": ["quiver"], "Wands": ["wand", "onehand"], "Sceptres": ["sceptre", "onehand"], "Staves": ["staff", "twohand"],
    "Quarterstaves": ["weapon", "twohand", "warstaff", "two_hand_weapon"],
    "Bows": ["weapon", "twohand", "bow", "ranged", "two_hand_weapon"],
    "Crossbows": ["weapon", "twohand", "crossbow", "ranged", "two_hand_weapon"],
    "Spears": ["weapon", "onehand", "spear", "one_hand_weapon"],
    "One_Hand_Maces": ["weapon", "onehand", "mace", "one_hand_weapon"],
    "Two_Hand_Maces": ["weapon", "twohand", "mace", "two_hand_weapon"],
    "Talismans": ["weapon", "twohand", "talisman", "two_hand_weapon"],
    "Claws": ["weapon", "onehand", "claw", "one_hand_weapon"], "Daggers": ["weapon", "onehand", "dagger", "one_hand_weapon"],
    "Flails": ["weapon", "onehand", "flail", "one_hand_weapon"],
    "One_Hand_Swords": ["weapon", "onehand", "sword", "one_hand_weapon"],
    "Two_Hand_Swords": ["weapon", "twohand", "sword", "two_hand_weapon"],
    "One_Hand_Axes": ["weapon", "onehand", "axe", "one_hand_weapon"],
    "Two_Hand_Axes": ["weapon", "twohand", "axe", "two_hand_weapon"], "Traps": ["trap", "twohand"],
    "Ruby": ["jewel", "strjewel"], "Emerald": ["jewel", "dexjewel"], "Sapphire": ["jewel", "intjewel"],
    "Diamond": ["jewel", "strjewel", "dexjewel", "intjewel"],
    "Time-Lost_Ruby": ["jewel", "str_radius_jewel", "radius_jewel"],
    "Time-Lost_Emerald": ["jewel", "dex_radius_jewel", "radius_jewel"],
    "Time-Lost_Sapphire": ["jewel", "int_radius_jewel", "radius_jewel"],
    "Time-Lost_Diamond": ["jewel", "str_radius_jewel", "dex_radius_jewel", "int_radius_jewel", "radius_jewel"],
    "Life_Flasks": ["flask", "life_flask"], "Mana_Flasks": ["flask", "mana_flask"], "Charms": ["flask", "utility_flask"],
}
SECTIONS = ("normal", "corrupted", "desecrated", "essence", "perfect_essence", "corruption_upgrade",
            "breach_otherworldly", "breach_minion", "breach_caster")


def page(name, offline):
    os.makedirs(CACHE, exist_ok=True)
    path = os.path.join(CACHE, name + ".html")
    if not os.path.exists(path):
        if offline:
            return None
        req = urllib.request.Request(BASE + name, headers={"User-Agent": "Mozilla/5.0 (LocalExile mods)"})
        with urllib.request.urlopen(req, timeout=60) as r:
            open(path, "wb").write(r.read())
        time.sleep(1)
    return open(path, encoding="utf-8").read()


def view(html):
    i = html.index("new ModsView(") + len("new ModsView(")
    return json.JSONDecoder().raw_decode(html[i:])[0]


def mod_id(entry):
    if entry.get("Code"):
        return entry["Code"]
    m = re.search(r"Mods%2F([^&\"]+)", entry.get("hover") or "")
    return urllib.request.unquote(m.group(1)) if m else None


def main():
    offline = "--offline" in sys.argv
    out = []
    for name in PAGES:
        html = page(name, offline)
        if html is None or "new ModsView(" not in html:
            print(f"{name}: no page", file=sys.stderr)
            continue
        v = view(html)
        mods = {}
        for s in SECTIONS:
            rows = []
            for e in v.get(s) or []:
                i = mod_id(e)
                if not i:
                    continue
                row = [i, int(e.get("Level") or 0), int(e.get("DropChance") or 0)]
                # An essence's row names the essence (its BaseItemTypes Id in the hover link) that grants the mod.
                essence = re.search(r"BaseItemTypes%2F([^\"&]+)", e.get("Name") or "") if s.endswith("essence") else None
                if essence:
                    row.append(urllib.request.unquote(essence.group(1)))
                rows.append(row)
            if rows:
                mods[s] = rows
        out.append({"page": name, "class": v["opt"].get("ItemClassesCode"), "tags": PAGES[name],
                    "domain": v["opt"].get("ModDomainsID"), "mods": mods})
        print(f"{name}: " + ", ".join(f"{k} {len(r)}" for k, r in mods.items()), file=sys.stderr)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("[\n" + ",\n".join(json.dumps(p, separators=(",", ":"), ensure_ascii=False) for p in out) + "\n]\n")
    print(f"{len(out)} pages -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
