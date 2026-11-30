"""Writes data/poe2/mtx.json from PoE2's MtxTypes.datc64 and MtxTypeGameSpecific.datc64 (PORTING-POE2.md, wave 56): the
microtransactions the in-game shop can sell, keyed by the shop's item id; and data/poe2/mtx-bundles.json from the
client's cached shop catalogue (wave 56, bundles): what each bundle contains.

    python scripts/re/poe2/mtx.py [catalogue.json]

The shop's catalogue itself comes from the web (the client's EShopResource, cached under
%LOCALAPPDATA%/Path of Exile 2/ShopData); a purchase (C->S 0x140) names the item by that catalogue's id. MtxTypes column
18 is the same id ("BanditOtterPet"; 837 of the 881 cosmetics of the 2026-11-29 catalogue match it, and every match
has the catalogue's itemHash as its HASH32), so the server finds what a purchase grants from the game data alone.
Only rows with an MtxTypeGameSpecific row are written: the client's cosmetics panels resolve an owned record's hash
there, and a hash that is missing leaves a null its row build faults on (PoE1, Agents/docs/protocol/23).

Each entry: {"id": shop id, "row": MtxTypes row, "hash": HASH32, "name": Name}.

Bundles are only in the catalogue (no game table lists them): an item with an "items" array of {"quantity", "item"} is
a bundle, and its contents are catalogue items themselves (never bundles). The catalogue is the newest file in the
client's ShopData folder, or the path given; without one, mtx-bundles.json is left as it is. Each entry:
{"id": bundle id, "name", "cost": the catalogue's cost, "guild": bool, "parts": [{"id": item id, "quantity": n,
"hash": the catalogue's itemHash, 0 for a part that is not a cosmetic (a stash tab, a character slot, a mystery box)}]}.

Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import glob
import json
import os
import sys

import dat

OUT = os.path.join(dat.REPO, "data", "poe2", "mtx.json")
BUNDLES_OUT = os.path.join(dat.REPO, "data", "poe2", "mtx-bundles.json")
SHOP_DATA = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Path of Exile 2", "ShopData")


def write(path, rows):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        f.write("[\n" + ",\n".join(" " + json.dumps(r, separators=(",", ":"), ensure_ascii=False) for r in rows) + "\n]\n")


def catalogue(path=None):
    """The cached catalogue's items, or None: the given file, else the newest in the client's ShopData."""
    if path is None:
        files = sorted(glob.glob(os.path.join(SHOP_DATA, "*.json")), key=os.path.getmtime)
        if not files:
            return None
        path = files[-1]
    data = json.load(open(path, encoding="utf-8"))
    return data["data"] if isinstance(data, dict) else data


def bundles(items, by_id, by_hash):
    """The bundles of a catalogue, and how many of their parts the shop table resolves (by id, else by itemHash)."""
    rows, cosmetic, other, unknown = [], 0, 0, []
    for it in items:
        if not it.get("items"):
            continue
        parts = []
        for e in it["items"]:
            part = e["item"]
            h = int(part.get("itemHash") or 0)
            parts.append({"id": part["id"], "quantity": int(e.get("quantity") or 1), "hash": h})
            if h == 0:
                other += 1
            elif part["id"] in by_id or h in by_hash:
                cosmetic += 1
            else:
                unknown.append(part["id"])
        rows.append({"id": it["id"], "name": it.get("name") or "", "cost": int(it.get("cost") or 0),
                     "guild": bool(it.get("guild")), "parts": parts})
    return rows, cosmetic, other, unknown


def main():
    specific = {r["HASH32"] for r in dat.table("MtxTypeGameSpecific")}
    rows, seen = [], set()
    for r in dat.table("MtxTypes"):
        shop_id = r.get("_18") or ""
        if not shop_id or r["HASH32"] not in specific or shop_id in seen:
            continue
        seen.add(shop_id)
        rows.append({"id": shop_id, "row": r["_row"], "hash": r["HASH32"], "name": r.get("Name") or ""})
    write(OUT, rows)
    print(f"{len(rows)} microtransactions -> {OUT}", file=sys.stderr)

    items = catalogue(sys.argv[1] if len(sys.argv) > 1 else None)
    if items is None:
        print(f"no shop catalogue in {SHOP_DATA} (open the in-game shop once): {BUNDLES_OUT} not written", file=sys.stderr)
        return
    found, cosmetic, other, unknown = bundles(items, {r["id"] for r in rows}, {r["hash"] for r in rows})
    write(BUNDLES_OUT, found)
    print(f"{len(found)} bundles -> {BUNDLES_OUT} ({cosmetic} cosmetic parts, {other} other parts, "
          f"{len(unknown)} cosmetics not in mtx.json{': ' + ', '.join(sorted(set(unknown))) if unknown else ''})", file=sys.stderr)


if __name__ == "__main__":
    main()
