"""Writes data/poe2/stash-layouts.json from PoE2's stash tables (PORTING-POE2.md, wave 57): the size of each
stash tab type, which shop item adds which type, the special tabs' slots and what each special tab holds.

    python scripts/re/poe2/stash_layouts.py [output path]

StashType: one row per tab type (the tab record's u8 type); columns 3 and 4 are its inventory's width and height as PoE1's
(Normal and Premium 12 x 12, Quad 24 x 24; the special tabs count slots: Currency 53 x 4).

ShopItemToStashId: the shop's catalogue id of a stash tab item -> its StashType row (PremiumStashTab 1, CurrencyTab 3,
MapTab 5 ...; the guild's tabs too). "StashTab" (the Extra Stash Tab, a normal tab) and "RelicTab" have no row on build
26744644: they are added by name (NormalStash, RelicStash), the only two not derived from the table.

The slotted tabs: one layout table each, one row per slot, the cell the client shows the slot at (its x and y) and the
item it holds (a BaseItemTypes row; none: a slot that takes any item the tab holds). The x is FirstSlotIndex; a table
whose slots fill one row has y 0, the others name the row in a column the shared schema labels otherwise (Abyss `_8`,
Expedition and Fragment `SlotSize`, Breach `_6` with its x in `_5` and its size in `_7` / `_8`). Proof: with these
columns every slot of every table lies inside its StashType's width x height and no two slots overlap (checked below,
the script stops otherwise), while FirstSlotIndex alone repeats in those four tables.

What a special tab holds (StashTabAffinities): an item's affinities are its StashTabAffinityByBaseItemType row and its
item class category's StashtabAffinityByItemClassCategory row; each affinity lists the StashType rows that show it
(`ShowInStashes`: always Normal, Premium, Quad, PC-bang Premium, and its special tab). A slotted tab also holds its
slots' items.

The sub-stashes (PORTING-POE2.md, "Special stash tabs: sub-stashes"): the Map and Unique tabs keep their items in
sub-stashes, each a tab record with a u64 key and an inventory of its own.
- Map tab: WaystoneStashTabSubgroups gives the tiers (Tier, Text, ItemClass; the page constructor 0x140cf9d10 walks its
  32-byte rows and keys each tier panel by the row's Tier); a waystone's tier is its Maps row's Tier (Maps.BaseItemType).
- Unique tab: UniqueStashTypes gives the categories (the key is the row + 1, 0x140cf5510; IsDisabled rows get none) and
  UniqueStashLayout each unique's cell in its category: x `_3`, y `_4`, the size OverrideWidth / OverrideHeight or the
  category's Width / Height, keyed by its Words row's HASH32 (the item's name word) and its ItemVisualIdentity HASH16
  (the art: IsAlternateArt rows share a word). Proof: per category the cells never overlap and lie in StashType's
  146 x 4 (checked below, the script stops otherwise).

Stack limits: CurrencyItems.CurrencyTab_StackSize (> 0) is a base's stack in a slotted tab's slot ("tabStacks"); a base
without one keeps its CurrencyItems.StackSize there (item-types.json maxStack).

{"types": [{"row", "id", "width", "height"}], "shop": [{"id", "type"}],
 "slots": {"<type row>": [{"x", "y", "id", "item": BaseItemTypes Id or null, "width", "height"}]},
 "holds": {"<type row>": [BaseItemTypes Id ...]},
 "tabStacks": {BaseItemTypes Id: CurrencyTab_StackSize},
 "mapTiers": [{"tier", "text", "itemClass": ItemClasses Id}], "waystones": {BaseItemTypes Id: tier},
 "uniqueTypes": [{"row", "id", "name", "width", "height", "disabled"}],
 "uniqueSlots": [{"word", "visual", "type", "x", "y", "width", "height", "alternate"}]}
Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import json
import os
import sys

import dat

OUT = os.path.join(dat.REPO, "data", "poe2", "stash-layouts.json")

# StashType rows (the table's own row order).
NORMAL, RELIC = 0, 24
# The general tabs: every affinity lists them, so they hold anything.
GENERAL = {0, 1, 7, 10}

# Slotted tabs: (StashType Id, layout table, item column, x column, y column or None, width column, height column).
LAYOUTS = [
    ("CurrencyStash", "CurrencyStashTabLayout", "StoredItem", "FirstSlotIndex", None, "Width", "Height"),
    ("EssenceStash", "EssenceStashTabLayout", "StoredItem", "FirstSlotIndex", None, "Width", "Height"),
    ("DeliriumStash", "DeliriumStashTabLayout", "StoredItem", "FirstSlotIndex", None, "Width", "Height"),
    ("RitualStash", "RitualStashTabLayout", "StoredItem", "FirstSlotIndex", None, "Width", "Height"),
    ("SocketableStash", "SocketableStashTabLayout", "StoredItem", "FirstSlotIndex", None, "Width", "Height"),
    ("AbyssStash", "AbyssStashTabLayout", "StoredItem", "FirstSlotIndex", "_8", "Width", "Height"),
    ("ExpeditionStash", "ExpeditionStashTabLayout", "BaseItemType", "FirstSlotIndex", "SlotSize", "Width", "Height"),
    ("FragmentStash", "FragmentStashTabLayout", "BaseItemType", "FirstSlotIndex", "SlotSize", "Width", "Height"),
    ("BreachStash", "BreachStashTabLayout", "BaseItemType", "_5", "_6", "_7", "_8"),
]


def slots_of(table, item_col, x_col, y_col, w_col, h_col, bases, width, height):
    out, taken = [], set()
    for r in dat.table(table):
        item = r.get(item_col)
        s = {"x": r[x_col], "y": r[y_col] if y_col else 0, "id": r["Id"],
             "item": bases[item]["Id"] if item is not None else None, "width": r[w_col], "height": r[h_col]}
        cells = {(s["x"] + i, s["y"] + j) for i in range(s["width"]) for j in range(s["height"])}
        if s["x"] < 0 or s["y"] < 0 or s["x"] + s["width"] > width or s["y"] + s["height"] > height:
            raise SystemExit(f"{table} {r['Id']}: slot at ({s['x']}, {s['y']}) {s['width']} x {s['height']} outside "
                             f"its tab's {width} x {height}")
        if cells & taken:
            raise SystemExit(f"{table} {r['Id']}: slot at ({s['x']}, {s['y']}) overlaps another")
        taken |= cells
        out.append(s)
    out.sort(key=lambda s: (s["y"], s["x"]))
    return out


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else OUT
    stash_types = dat.table("StashType")
    by_name = {r["Id"]: r["_row"] for r in stash_types}
    types = [{"row": r["_row"], "id": r["Id"], "width": r["_3"], "height": r["_4"]} for r in stash_types]
    bases = dat.table("BaseItemTypes")

    shop = [{"id": r["Id2"], "type": r["StashId"]} for r in dat.table("ShopItemToStashId")]
    known = {s["id"] for s in shop}
    for shop_id, type_row in (("StashTab", by_name["NormalStash"]), ("RelicTab", by_name["RelicStash"])):
        if shop_id not in known:
            shop.append({"id": shop_id, "type": type_row})

    slots = {}
    for type_id, table, item_col, x_col, y_col, w_col, h_col in LAYOUTS:
        t = stash_types[by_name[type_id]]
        slots[str(t["_row"])] = slots_of(table, item_col, x_col, y_col, w_col, h_col, bases, t["_3"], t["_4"])

    # What each special tab holds: the affinities' StashType rows, by base and by item class category.
    affinities = {r["StashTabAffinityId"]: set(r["ShowInStashes"]) for r in dat.table("StashTabAffinities")}
    by_category = {}
    for r in dat.table("StashtabAffinityByItemClassCategory"):
        by_category.setdefault(r["ItemClassCategory"], set()).add(r["StashTabAffinityId"])
    by_base = {}
    for r in dat.table("StashTabAffinityByBaseItemType"):
        by_base.setdefault(r["BaseItemType"], set()).update(r["StashTabAffinityId"])
    classes = dat.table("ItemClasses")
    holds = {}
    for b in bases:
        cls = b.get("ItemClass")
        found = set(by_base.get(b["_row"], ()))
        if cls is not None and classes[cls].get("ItemClassCategory") is not None:
            found |= by_category.get(classes[cls]["ItemClassCategory"], set())
        for a in found:
            for t in affinities.get(a, ()):
                if t not in GENERAL:
                    holds.setdefault(str(t), set()).add(b["Id"])
    for t, layout in slots.items():
        holds.setdefault(t, set()).update(s["item"] for s in layout if s["item"])

    # Stack limits in a slotted tab: CurrencyItems.CurrencyTab_StackSize, where the row has one.
    tab_stacks = {bases[r["BaseItemType"]]["Id"]: r["CurrencyTab_StackSize"] for r in dat.table("CurrencyItems")
                  if r["BaseItemType"] is not None and (r["CurrencyTab_StackSize"] or 0) > 0}

    # The Map tab's tiers and each waystone's tier.
    item_classes = dat.table("ItemClasses")
    subgroups = dat.table("WaystoneStashTabSubgroups")
    map_tiers = [{"tier": r["Tier"], "text": r["Text"], "itemClass": item_classes[r["ItemClass"]]["Id"] if r["ItemClass"] is not None else None}
                 for r in subgroups]
    tier_classes = {(r["Tier"], r["ItemClass"]) for r in subgroups}
    waystones = {}
    for r in dat.table("Maps"):
        b = bases[r["BaseItemType"]] if r["BaseItemType"] is not None else None
        if b is not None and (r["Tier"], b.get("ItemClass")) in tier_classes:
            waystones[b["Id"]] = r["Tier"]

    # The Unique tab's categories and each unique's cell in its category.
    unique_types_rows = dat.table("UniqueStashTypes")
    unique_types = [{"row": r["_row"], "id": r["Id"], "name": r["Name"], "width": r["Width"], "height": r["Height"],
                     "disabled": bool(r["IsDisabled"])} for r in unique_types_rows]
    words, visuals = dat.table("Words"), dat.table("ItemVisualIdentity")
    unique_type = stash_types[by_name["UniqueStash"]]
    unique_slots, taken = [], {}
    for r in dat.table("UniqueStashLayout"):
        if r["UniqueStashTypesKey"] is None or r["WordsKey"] is None:
            continue
        cat = unique_types_rows[r["UniqueStashTypesKey"]]
        s = {"word": words[r["WordsKey"]]["HASH32"],
             "visual": visuals[r["ItemVisualIdentityKey"]]["HASH16"] if r["ItemVisualIdentityKey"] is not None else None,
             "type": cat["_row"], "x": r["_3"], "y": r["_4"], "width": r["OverrideWidth"] or cat["Width"],
             "height": r["OverrideHeight"] or cat["Height"], "alternate": bool(r["IsAlternateArt"])}
        cells = {(s["x"] + i, s["y"] + j) for i in range(s["width"]) for j in range(s["height"])}
        if s["x"] < 0 or s["y"] < 0 or s["x"] + s["width"] > unique_type["_3"] or s["y"] + s["height"] > unique_type["_4"]:
            raise SystemExit(f"UniqueStashLayout {r['_row']}: cell ({s['x']}, {s['y']}) {s['width']} x {s['height']} outside "
                             f"the Unique tab's {unique_type['_3']} x {unique_type['_4']}")
        if cells & taken.setdefault(s["type"], set()):
            raise SystemExit(f"UniqueStashLayout {r['_row']}: cell ({s['x']}, {s['y']}) overlaps another of its category")
        taken[s["type"]] |= cells
        unique_slots.append(s)

    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        f.write('{"types": [\n' + ",\n".join(" " + json.dumps(t, separators=(",", ":")) for t in types) + "\n],\n")
        f.write('"shop": [\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":")) for s in shop) + "\n],\n")
        f.write('"slots": {\n' + ",\n".join(
            f' "{t}": [\n' + ",\n".join("  " + json.dumps(s, separators=(",", ":")) for s in layout) + "\n ]"
            for t, layout in slots.items()) + "\n},\n")
        f.write('"holds": {\n' + ",\n".join(f' "{t}": {json.dumps(sorted(ids), separators=(",", ":"))}'
                                            for t, ids in sorted(holds.items(), key=lambda kv: int(kv[0]))) + "\n},\n")
        f.write('"tabStacks": ' + json.dumps(dict(sorted(tab_stacks.items())), separators=(",", ":")) + ",\n")
        f.write('"mapTiers": [\n' + ",\n".join(" " + json.dumps(t, separators=(",", ":")) for t in map_tiers) + "\n],\n")
        f.write('"waystones": ' + json.dumps(dict(sorted(waystones.items())), separators=(",", ":")) + ",\n")
        f.write('"uniqueTypes": [\n' + ",\n".join(" " + json.dumps(t, separators=(",", ":")) for t in unique_types) + "\n],\n")
        f.write('"uniqueSlots": [\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":")) for s in unique_slots) + "\n]}\n")
    print(f"{len(types)} stash types, {len(shop)} shop tabs, slots for {len(slots)} types "
          f"({sum(len(s) for s in slots.values())} in all), holds for {len(holds)} types, {len(tab_stacks)} tab stacks, "
          f"{len(map_tiers)} map tiers ({len(waystones)} waystones), {len(unique_types)} unique categories "
          f"({len(unique_slots)} uniques) -> {out}", file=sys.stderr)


if __name__ == "__main__":
    main()
