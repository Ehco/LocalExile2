"""Writes data/poe2/crafting.json: what the PoE2 crafting items need beyond the mods (PORTING-POE2.md, wave 72).

    python scripts/re/poe2/crafting.py

- tiered: TieredCurrency, the Greater / Perfect orbs' minimum modifier level by BaseItemTypes Id
  (Greater Orb of Transmutation 44, Perfect 70; Greater Exalted Orb 35, Perfect 50 ...);
- essences: per Essences row its BaseItemTypes Id, whether it is Perfect, whether its CurrencyItems text "Removes a
  random modifier" (the Perfect and Corrupted essences, the alloys: they work on a rare item) or upgrades a magic item,
  and its EssenceMods: the target ItemClasses Ids (EssenceTargetItemCategories), the guaranteed Mods Id (or the
  OutcomeMods the base picks from, Essence of Enhancement's armour / evasion / energy shield) and the row's text (a
  special effect: "Allocates a random Notable Passive Skill" ...);
- soulCores: per SoulCores row (runes, soul cores, idols ...) its BaseItemTypes Id, SoulCoreTypes Id, required level,
  whether it may go into a unique item / jewellery, and per SoulCoreStats row the category's target ItemClasses Ids (an
  empty list: the category's Id names it, "Martial Weapon", "Armour", "All") with its stats.
"""
import json
import os
import sys

import dat

OUT = os.path.join(dat.REPO, "data", "poe2", "crafting.json")


def main():
    bases = dat.table("BaseItemTypes")
    mods = dat.table("Mods")
    stats = dat.table("Stats")
    classes = dat.table("ItemClasses")
    currency = {r["BaseItemType"]: r for r in dat.table("CurrencyItems")}

    def base(i):
        return bases[i]["Id"] if i is not None else None

    def mod(i):
        return mods[i]["Id"] if i is not None else None

    tiered = {base(r["BaseItemType"]): r["MinimumModLevel"] for r in dat.table("TieredCurrency")}

    essences = dat.table("Essences")
    categories = dat.table("EssenceTargetItemCategories")
    by_essence = {}
    for r in dat.table("EssenceMods"):
        cat = categories[r["TargetItemCategory"]] if r["TargetItemCategory"] is not None else None
        by_essence.setdefault(r["Essence"], []).append({
            "classes": [classes[c]["Id"] for c in cat["ItemClasses"]] if cat else [],
            "mod": mod(r["Mod"]), "outcomes": [mod(m) for m in r["OutcomeMods"]], "text": r["Text"] or ""})
    out_essences = []
    for r in essences:
        text = (currency.get(r["BaseItemType"]) or {}).get("Description") or ""
        out_essences.append({"id": base(r["BaseItemType"]), "perfect": r["Perfect"], "removes": text.startswith("Removes"),
                             "mods": by_essence.get(r["_row"], [])})

    cores = dat.table("SoulCores")
    types = dat.table("SoulCoreTypes")
    stat_categories = dat.table("SoulCoreStatCategories")
    core_stats = {}
    for r in dat.table("SoulCoreStats"):
        cat = stat_categories[r["StatCategory"]] if r["StatCategory"] is not None else None
        core_stats.setdefault(r["SoulCore"], []).append({
            "category": cat["Id"] if cat else "", "classes": [classes[c]["Id"] for c in cat["TargetItemClasses"]] if cat else [],
            "stats": [[stats[s]["Id"], v] for s, v in zip(r["Stats"], r["StatsValues"])]})
    out_cores = [{"id": base(r["BaseItemType"]), "type": types[r["Type"]]["Id"] if r["Type"] is not None else "",
                  "level": r["RequiredLevel"], "unique": r["CanSocketInUniqueItems"], "jewellery": r["CanSocketInJewellery"],
                  "stats": core_stats.get(r["_row"], [])} for r in cores]

    with open(OUT, "w", encoding="utf-8") as f:
        json.dump({"tiered": tiered, "essences": out_essences, "soulCores": out_cores}, f, ensure_ascii=False, separators=(",", ":"))
    print(f"{len(tiered)} tiered, {len(out_essences)} essences, {len(out_cores)} soul cores -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
