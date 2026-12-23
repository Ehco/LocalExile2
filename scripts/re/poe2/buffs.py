"""Writes data/poe2/buffs.json: PoE2's BuffDefinitions rows as the S->C 0x1eb add-buff message needs them (K0's skill
engine; InstanceBuffsPoe2, Poe2Buffs).

    python scripts/re/poe2/buffs.py
    python scripts/re/poe2/buffs.py --lists     # after a client update: measure buff-lists.json again (POE2_EXE)

One entry per row: "id", "row" (what 0x1eb sends), "invisible", "visual" (BuffVisuals row), "values" (how many u32
values 0x1eb must carry: the GrantedStats count when the row's bool at +0x7c, the schema's IsRecovery, is set, else 0),
"extra" (the row's bool at +0xfe: 0x1eb then carries one more u16), "stats" (the row's Stats by Stats Id, what the
buff grants), "implementation" (BuffDefinitions.Implementation) and "list" (how many u32s 0x1eb's trailing list must
have for the client's object of that implementation, from buff-lists.json: 0 when the list may be empty or the client
has no such object, null for an implementation that file does not have: the server then sends no message). The reader 0x141f7a960 (build 26744644) reads exactly these. Files come from the Steam
bundles through steamdump, cached in Tools/re/out/poe2.
"""
import json
import os
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

OUT = os.path.join(REPO, "data", "poe2", "buffs.json")
# Implementation -> how many u32s its object needs, found by buff_impls.py in the client's code (Steam build 27491293):
# kept here so that making buffs.json needs neither the exe nor a disassembler. It has every implementation of that
# build's BuffDefinitions, the ones that need nothing too, so a missing name is one nobody measured. --lists measures
# them again (after a client update).
LISTS = os.path.join(HERE, "buff-lists.json")


def measured(names):
    """buff-lists.json's content for these implementations, from the client's code."""
    import buff_impls
    regs = buff_impls.registrations()
    return {n: buff_impls.needs(n, regs) or 0 for n in sorted(names)}   # None: the client makes no object, nothing reads


def definitions(rows, stat_ids, raw, lists):
    """buffs.json's entries for BuffDefinitions rows, with each implementation's need from lists (None: not in it)."""
    size = rows[0]["_size"] if rows else 0
    out = []
    for r in rows:
        impl = r["Implementation"] or ""
        # The unnamed bool at +0xfe (the third of the four at +0xfc), read straight from the row.
        extra = raw[4 + r["_row"] * size + 0xfe] != 0
        out.append({"id": r["Id"], "row": r["_row"], "invisible": bool(r["Invisible"]), "visual": r["BuffVisual"],
                    "values": len(r["GrantedStats"] or []) if r["IsRecovery"] else 0, "extra": extra,
                    "stats": [stat_ids[k] for k in r["Stats"] or []], "implementation": impl,
                    "list": lists.get(impl) if impl else 0})
    return out


def main():
    rows = dat.table("BuffDefinitions")
    stat_ids = [s["Id"] for s in dat.table("Stats")]
    raw = open(dat.cached("Data/Balance/BuffDefinitions.datc64"), "rb").read()
    if "--lists" in sys.argv:
        lists = measured({r["Implementation"] for r in rows if r["Implementation"]})
        with open(LISTS, "w", encoding="utf-8", newline="\n") as f:
            json.dump(lists, f, indent=1)
            f.write("\n")
    else:
        lists = json.load(open(LISTS, encoding="utf-8"))
    out = definitions(rows, stat_ids, raw, lists)
    unknown = sorted({b["implementation"] for b in out if b["list"] is None})
    if unknown:
        print(f"{len(unknown)} implementations are not in buff-lists.json, their buffs will not be sent: "
              f"{', '.join(unknown[:10])}. Measure with --lists.", file=sys.stderr)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write("[\n" + ",\n".join(" " + json.dumps(b, separators=(",", ":"), ensure_ascii=False) for b in out) + "\n]\n")
    print(f"{len(out)} buffs -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
