"""Checks the component lists of a server-objects file against the types' .ot / .otc files in the Steam bundles (wave 99).

    python -I scripts/re/poe2/object_types_check.py [objects.json] [reference.json] [--json out.json]

Defaults: data/poe2/server-objects-later.json against data/poe2/server-objects.json (Act 1, every blob read exactly live,
wave 27). A wrong component list makes the client misread the 0x2f7 blob and crash, so for every type of the file that the
reference does not have it checks:

- chain: the .ot extends chain resolves to "nothing" with every file in the bundles (an unknown or client-only type, such
  as DogTrader_Entrance or a glyph with only a .otc, crashed the client's type lookup 0x141693840);
- ot: the components written equal a fresh merge of the .ot chain (Positioned first, then the sections parent-first, a
  name keeping its first place; "client" / "server" blocks and GEAL are not components the 0x2f7 reader reaches);
- otc (none in build 26744644: the Steam index lists no .otc path at all): the .otc files of the chain, and whether any of them names a section the .ot merge does not have. The client adds
  .otc sections in its client pass after type+0x80 (ot_components.py step 5), so they are never read; a type whose .otc
  adds a component is still flagged, since that rule was only checked on PoE1 and on Act 1's types;
- role: BaseEvents over the chain is server_only (as NPC.ot, Stash.ot, Waypoint.ot, CheckpointBase.ot, HealingWell.ot:
  every Act 1 type sent live) and neither client_only nor no_serialise (DogTrader_Entrance, which crashed the client, is
  both: the client makes such objects itself); a Transitionable must not be no_serialise (its byte would not be read);
- writer: every component is one ServerObjectPoe2.Blob writes (ControlZone: no data, its readers are `ret 0`; ServerObjectPoe2.cs);
- shape: "live-shape" when a reference type has the identical list; "live-layout" when one has the same data-carrying
  components in the same order (BaseEvents, Pathfinding, Functions, ControlZone and HideoutDoodad write nothing), so
  the blob has a layout the client read live; "new-layout" otherwise.

Prints one line per type and a summary; --json writes {type: {verdict, ...}}.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, os.path.dirname(HERE))
sys.path.insert(0, HERE)
args = [a for a in sys.argv[1:]]
out_json = None
if "--json" in args:
    i = args.index("--json")
    out_json = args[i + 1]
    del args[i:i + 2]
sys.argv = sys.argv[:1] + ([os.environ["POE2_BUNDLES"]] if os.environ.get("POE2_BUNDLES") else [])
import ot_components  # noqa: E402
import monster_varieties  # noqa: E402  (the Steam bundle cache: fetch, cached, load)

# What ServerObjectPoe2.Blob writes (ServerObjectPoe2.Supported plus ControlZone).
WRITTEN = {"Positioned", "BaseEvents", "Animated", "InteractionAction", "NPC", "MinimapIcon", "Stats", "Pathfinding",
           "Transitionable", "StateMachine", "Functions", "HideoutDoodad", "ControlZone"}


def read(path):
    f = monster_varieties.cached(path)
    if not os.path.exists(f):
        return None
    b = open(f, "rb").read()
    return b.decode("utf-16") if b[:2] in (b"\xff\xfe", b"\xfe\xff") else b.decode("utf-8", "replace")


# Components whose 0x2f7 data is empty (ServerObjectPoe2.Blob): where they stand does not move a byte.
NO_DATA = {"BaseEvents", "Pathfinding", "Functions", "ControlZone", "HideoutDoodad"}


def layout(components):
    """The data-carrying components in order: two lists with the same layout give byte-for-byte the same blob shape."""
    return tuple(c for c in components if c not in NO_DATA)


def base_events(text):
    """The top-level BaseEvents section's server_only / client_only / no_serialise keys of one .ot file."""
    toks = ot_components.TOKEN.findall(re.sub(r"//[^\n]*", "", text))
    keys, depth = {}, 0
    for i, t in enumerate(toks):
        if t == "{":
            depth += 1
        elif t == "}":
            depth -= 1
        elif depth == 0 and t == "BaseEvents" and i + 1 < len(toks) and toks[i + 1] == "{":
            j, d = i + 2, 1
            while j < len(toks) and d:
                d += {"{": 1, "}": -1}.get(toks[j], 0)
                j += 1
            ot_components.top_level_keys(toks[i + 2:j - 1], keys, ("server_only", "client_only", "no_serialise"))
    return {k: v.lower() == "true" for k, v in keys.items()}


def check(rows, reference):
    files = monster_varieties.load([r["id"] for r in rows])
    shapes, layouts = {}, {}
    for r in reference:
        shapes.setdefault(tuple(r["components"]), r["id"])
        layouts.setdefault(layout(r["components"]), r["id"])
    chains = {r["id"]: [p for p, _ in ot_components.chain(r["id"], files)] for r in rows}
    monster_varieties.fetch(sorted({p + ".otc" for ch in chains.values() for p in ch}))
    result = {}
    for r in rows:
        m = ot_components.merge(r["id"], files, {})
        ot = m["components"][:m["read"]]
        otc_sections = []
        for p in chains[r["id"]]:
            text = read(p + ".otc")
            if text is not None:
                parsed = ot_components.parse(text)
                otc_sections += [(p, s) for s in parsed["sections"] + parsed["client"]]
        added = sorted({s for _, s in otc_sections if s not in ot})
        # BaseEvents over the chain, later files overriding: every Act 1 type the server sends is server_only (NPC.ot,
        # Stash.ot, Waypoint.ot, CheckpointBase.ot, HealingWell.ot); DogTrader_Entrance, which crashed the client, is
        # client_only and no_serialise.
        events = {}
        for p in chains[r["id"]]:
            events.update(base_events(read(p + ".ot") or ""))
        problems = []
        if m["missing"]:
            problems.append("chain: no .ot for " + ", ".join(m["missing"]))
        if ot != r["components"]:
            problems.append(f"ot: file {r['components']} != merge {ot}")
        if events.get("client_only") or events.get("no_serialise"):
            problems.append(f"BaseEvents {events}: the client makes it itself")
        elif not events.get("server_only"):
            problems.append(f"BaseEvents {events}: not server_only")
        if "Transitionable" in ot and m["transitionable"]["no_serialise"]:
            problems.append("Transitionable no_serialise: its byte is not read")
        unwritten = [c for c in r["components"] if c not in WRITTEN]
        shape = shapes.get(tuple(r["components"]))
        same_layout = layouts.get(layout(r["components"]))
        verdict = ("bad" if problems else "unwritable" if unwritten
                   else "live-shape" if shape else "live-layout" if same_layout else "new-layout")
        result[r["id"]] = {"verdict": verdict, "components": r["components"], "chain": chains[r["id"]],
                           "otc": [f"{p}.otc:{s}" for p, s in otc_sections], "otcAdds": added,
                           "unwritten": unwritten, "sameAs": shape, "sameLayoutAs": same_layout, "baseEvents": events, "problems": problems}
    return result


def main():
    path = args[0] if args else os.path.join(REPO, "data", "poe2", "server-objects-later.json")
    ref_path = args[1] if len(args) > 1 else os.path.join(REPO, "data", "poe2", "server-objects.json")
    rows = json.load(open(path, encoding="utf-8"))
    reference = json.load(open(ref_path, encoding="utf-8"))
    known = {r["id"] for r in reference}
    new = [r for r in rows if r["id"] not in known]
    result = check(new, reference)
    # The reference's own types through the same checks: their .otc files show whether the "never read" rule held live.
    ref_result = check(reference, reference)
    for t, v in sorted(ref_result.items()):
        if v["problems"]:
            print(f"reference {t} (live): {v['problems']}: the checks are wrong for it")
        if v["otc"]:
            print(f"reference {t}: .otc {v['otc']} (adds {v['otcAdds']}); read exactly live without them")
    counts = {}
    for t, v in sorted(result.items()):
        counts[v["verdict"]] = counts.get(v["verdict"], 0) + 1
        extra = (f" same as {v['sameAs']}" if v["sameAs"] else f" layout of {v['sameLayoutAs']}" if v["sameLayoutAs"] else "") + (f" .otc adds {v['otcAdds']}" if v["otcAdds"] else "") \
            + (f" not written: {v['unwritten']}" if v["unwritten"] else "") + "".join(f" [{p}]" for p in v["problems"])
        print(f"{v['verdict']:11} {t}: {', '.join(v['components'])}{extra}")
    print(f"{len(result)} new types: " + ", ".join(f"{k} {n}" for k, n in sorted(counts.items())))
    if out_json:
        with open(out_json, "w", encoding="utf-8") as f:
            json.dump(result, f, indent=1)


if __name__ == "__main__":
    main()
