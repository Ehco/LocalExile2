"""Writes data/poe2/mystery-boxes.json: the mystery boxes the in-game shop sells and what each can hold (PORTING-POE2.md,
wave 58).

    python scripts/re/poe2/mystery_boxes.py [shop-data.json]

A mystery box is an MtxTypes row (Metadata/Items/MicrotransactionCurrency/MysteryBox..., MtxTypeGameSpecific Category
19): an owned box is an owned record with that row's HASH32, opened in the cosmetics panel (C->S 0x23a). MysteryBoxes.dat
names each box's shop id (BoxId) and its five-box bundle (BundleId) with the MtxTypes row; the shop's catalogue (web
data, cached by the client in %LOCALAPPDATA%/Path of Exile 2/ShopData/<sha256>.json; read only) lists each box's
"contents". No table gives weights: every prize weighs 1. Prizes without an MtxTypeGameSpecific row are left out (the
client's panels cannot draw them, PoE1 Agents/docs/protocol/23 §1), so is a box with no prize left.

Each entry: {"id": box shop id, "bundle": bundle shop id or "", "bundleCount": boxes in the bundle, "row": MtxTypes row,
"hash": HASH32, "name": Name, "prizes": [{"id": shop id, "row": MtxTypes row, "hash": HASH32, "weight": 1}]}. A prize is
found by its shop id in MtxTypes column 18, as data/poe2/mtx.json's rows are (scripts/re/poe2/mtx.py).

Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import glob
import json
import os
import sys

import dat

OUT = os.path.join(dat.REPO, "data", "poe2", "mystery-boxes.json")
SHOP_DATA = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Path of Exile 2", "ShopData")


def catalogue(path=None):
    """{shop id: catalogue item} over the whole catalogue (bundle items included), from the newest cached file."""
    if path is None:
        files = sorted(glob.glob(os.path.join(SHOP_DATA, "*.json")), key=os.path.getmtime)
        if not files:
            raise SystemExit(f"no cached shop data in {SHOP_DATA}: open the in-game shop once")
        path = files[-1]
    items = {}

    def walk(o):
        if isinstance(o, dict):
            if isinstance(o.get("id"), str) and ("cost" in o or "contents" in o or "items" in o):
                prev = items.get(o["id"])
                if prev is None or len(json.dumps(o)) > len(json.dumps(prev)):
                    items[o["id"]] = o
            for v in o.values():
                walk(v)
        elif isinstance(o, list):
            for v in o:
                walk(v)

    walk(json.load(open(path, encoding="utf-8")).get("data", []))
    return items


def main():
    shop = catalogue(sys.argv[1] if len(sys.argv) > 1 else None)
    mtx = dat.table("MtxTypes")
    specific = {r["HASH32"] for r in dat.table("MtxTypeGameSpecific")}
    by_shop_id = {}
    for r in mtx:   # the first row with an MtxTypeGameSpecific row, as mtx.py keeps (the record id is its row + 1)
        if r.get("_18") and r["HASH32"] in specific:
            by_shop_id.setdefault(r["_18"], r)
    rows, seen = [], set()
    for b in dat.table("MysteryBoxes"):
        box_id, row = b.get("BoxId") or "", b.get("MtxTypesKey")
        if not box_id or row is None or box_id in seen or box_id not in shop:
            continue
        m = mtx[row]
        # Tencent's copies share shop ids with the global boxes (MysteryBoxes row 95): only the global row is ours.
        if "Tencent" in m["Id"] or m["HASH32"] not in specific:
            continue
        item = shop[box_id]
        prizes = []
        for c in item.get("contents") or []:
            r = by_shop_id.get(c.get("id"))
            if r and all(p["hash"] != r["HASH32"] for p in prizes):
                prizes.append({"id": c["id"], "row": r["_row"], "hash": r["HASH32"], "weight": 1})
        if not prizes:
            continue
        bundle, count = b.get("BundleId") or "", 5
        if bundle in shop:
            for e in shop[bundle].get("items") or []:
                if (e.get("item") or {}).get("id") == box_id:
                    count = int(e.get("quantity") or 5)
        else:
            bundle = ""
        seen.add(box_id)
        rows.append({"id": box_id, "bundle": bundle, "bundleCount": count, "row": row, "hash": m["HASH32"],
                     "name": m.get("Name") or "", "prizes": prizes})
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write("[\n" + ",\n".join(" " + json.dumps(r, separators=(",", ":"), ensure_ascii=False) for r in rows) + "\n]\n")
    print(f"{len(rows)} mystery boxes ({sum(len(r['prizes']) for r in rows)} prizes) -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
