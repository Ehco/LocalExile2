"""Writes data/poe2/stash-layouts.json from PoE2's StashType.datc64 and CurrencyStashTabLayout.datc64 (PORTING-POE2.md,
wave 57): the size of each stash tab type and the Currency tab's slots, for the tabs the shop sells.

    python scripts/re/poe2/stash_layouts.py [output path]

StashType: one row per tab type (the tab record's u8 type); columns 3 and 4 are its inventory's width and height as PoE1's
(Normal and Premium 12 x 12, Quad 24 x 24; the special tabs count slots: Currency 53 x 4).
CurrencyStashTabLayout: one row per slot of the Currency tab; the client shows slot n as cell (n, 0) of the tab's
inventory, as PoE1's (Agents/docs/protocol/18-stash.md section 7). A slot with a StoredItem (a BaseItemTypes row) takes
that item only; the Generic rows (no StoredItem) take any item the tab holds; CraftingSlot is the big cell.

{"types": [{"row", "id", "width", "height"}], "currency": [{"slot", "id", "item": BaseItemTypes Id or null, "width",
"height"}]}. Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import json
import os
import sys

import dat

OUT = os.path.join(dat.REPO, "data", "poe2", "stash-layouts.json")


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else OUT
    types = [{"row": r["_row"], "id": r["Id"], "width": r["_3"], "height": r["_4"]} for r in dat.table("StashType")]
    bases = dat.table("BaseItemTypes")
    currency = []
    for r in dat.table("CurrencyStashTabLayout"):
        stored = r.get("StoredItem")
        currency.append({"slot": r["FirstSlotIndex"], "id": r["Id"],
                         "item": bases[stored]["Id"] if stored is not None else None,
                         "width": r["Width"], "height": r["Height"]})
    currency.sort(key=lambda s: s["slot"])
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        f.write('{"types": [\n' + ",\n".join(" " + json.dumps(t, separators=(",", ":")) for t in types) + "\n],\n")
        f.write('"currency": [\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":")) for s in currency) + "\n]}\n")
    print(f"{len(types)} stash types, {len(currency)} currency slots -> {out}", file=sys.stderr)


if __name__ == "__main__":
    main()
