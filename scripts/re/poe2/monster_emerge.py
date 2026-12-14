"""Writes data/poe2/monster-emerge.json: the PoE2 monster varieties that wait hidden (burrowed, on the ceiling, in the
water, as a corpse) until the server starts their emerge action (PORTING-POE2.md, wave 80).

    python scripts/re/poe2/monster_emerge.py ["<Path of Exile 2>/Bundles2"]

For every variety of data/poe2/monster-varieties.json with a Transitionable, the base type's .ot chain (child last) is
read for:
- the client's Transitionable `create_untransitioned` script (later files override earlier ones). A variety is an
  emerge monster when that script hides it or freezes it: DisableRendering, DisableTargetable, PauseAnimation, or
  SetStateTo/ModifyState on a hiding state. HuhuGrubLarvaeEmerge (the Mud Burrow's larvae):
  `PlayAnimation( mobile_emerge_01_roof ); PauseAnimation(); DisableRendering();`;
- the basic action that ends the wait: the Actor's `on_start_<action>` whose script undoes the hiding
  (EnableRendering, EnableTargetable, PlayAnimation, ...), the closest file first; else `Emerge` when it is one of the
  type's basic actions; else the last `Emerge*` basic action. Its ActionTypes HASH16 (u16 at the row's +8, read by
  the .ot's basic_action parser 0x141e49e50 on build 26744644 into the type's +0x120 list) is `hash16`; the Actor's
  skill id that S->C 0x1c8 names is hash16 | 0x20000000 (0x142198dc0; the server derives it, Poe2MonsterEmerge
  Entry.ActionId). `skillId` (hash16 & 0x3fff, PoE1's rule) is kept as written for the data manifest;
- `hidden`: the wait is invisible or untargetable (DisableRendering / DisableTargetable / `targetable = false`): the
  server keeps it out of reach until it rises; otherwise it is "lurking" (frozen but visible, hittable);
- `onTransition`: the type has an `on_transition` script (the server then also steps the Transitionable to 2);
- `emergeMs`: the length of the action's clip, estimated from the .act's clip for the action (top level) as the last
  event time in the .ao chain (ms), or null when the files say nothing.

Varieties that do not wait hidden but whose Transitionable `on_transition` plays their aggro sound (`Roll( 1, 2, {
PlayEffect( '.../LumberingZombieAggroAudio.ao' ); } )`: 60+ PoE2 types, the Lumbering Drowned and Quill Crabs of
Clearfell among them) get `{"via": "aggro"}`: the server steps their Transitionable from 1 to 2 when they aggro.
Varieties without either are left out.

Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2, like
monster_varieties.py.
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.dirname(HERE))
_argv, sys.argv = sys.argv, sys.argv[:1]
import monster_varieties as mv  # noqa: E402
import dat  # noqa: E402
sys.argv = _argv
if len(sys.argv) > 1:
    mv.BUNDLES = sys.argv[1]
elif os.environ.get("POE2_BUNDLES"):
    mv.BUNDLES = os.environ["POE2_BUNDLES"]

REPO = mv.REPO
VARIETIES_JSON = os.path.join(REPO, "data", "poe2", "monster-varieties.json")
OUT = os.environ.get("POE2_EMERGE_OUT") or os.path.join(REPO, "data", "poe2", "monster-emerge.json")

HIDING = re.compile(r"\b(DisableRendering|DisableTargetable|PauseAnimation|Hide)\s*\(")
SHOWING = re.compile(r"\b(EnableRendering|EnableTargetable|PlayAnimation|ResumeAnimation|Show)\s*\(")


def block(text, start):
    """The text inside the braces that open at or after `start` (balanced), and the index after the closing brace."""
    i = text.index("{", start)
    depth, j = 1, i + 1
    while j < len(text) and depth:
        depth += {"{": 1, "}": -1}.get(text[j], 0)
        j += 1
    return text[i + 1:j - 1], j


def strip_comments(text):
    return re.sub(r"//[^\n]*", "", re.sub(r"/\*.*?\*/", "", text, flags=re.S))


def client_block(text):
    m = re.search(r"^\s*client\s*\{", text, re.M)
    return block(text, m.start())[0] if m else ""


def section(text, name):
    """The body of a top-level `name { ... }` section of a block, or ''."""
    m = re.search(r"(?m)^\s*" + re.escape(name) + r"\s*\{", text)
    return block(text, m.start())[0] if m else ""


def events(text):
    """{event name: script} of a section body."""
    out, k = {}, 0
    for m in re.finditer(r"\b(\w+)\s*=\s*\{", text):
        if m.start() < k:
            continue
        body, k = block(text, m.start())
        out[m.group(1)] = " ".join(body.split())
    return out


def analyse(chain_texts, basic_actions, shared_states=()):
    """The emerge entry of a type from its .ot texts (parents first), or None.

    Two forms wait hidden:
    - Transitionable: `create_untransitioned` hides or freezes the monster (state 1); it rises with the action and the
      Transitionable stepped to 2 (`via` "transitionable");
    - StateMachine: a shared state's `create_state_<s>_0` freezes it (HuhuGrubLarvaeRanged: `PlayAnimation(
      mobile_burrow_01_emerge ); PauseAnimation();`); it rises with the action and the state set to 1 (`via` "state",
      `state` s)."""
    untransitioned, on_transition, starts, targetable, created = None, None, {}, None, {}
    for text in chain_texts:
        text = strip_comments(text)
        client = client_block(text)
        trans = events(section(client, "Transitionable"))
        if "create_untransitioned" in trans:
            untransitioned = trans["create_untransitioned"]
        if "on_transition" in trans:
            on_transition = trans["on_transition"]
        for name, script in events(section(client, "Actor")).items():
            if name.startswith("on_start_"):
                starts[name[len("on_start_"):]] = script
        for name, script in events(section(client, "StateMachine")).items():
            m = re.fullmatch(r"create_state_(\w+)_0", name)
            if m:
                created[m.group(1)] = script
        t = re.search(r"\btargetable\s*=\s*(\w+)", section(client, "Targetable"))
        if t:
            targetable = t.group(1).lower() != "false"
    via, state, script = None, None, None
    if on_transition and "Aggro" in on_transition and not (untransitioned and HIDING.search(untransitioned)) and not any(
            HIDING.search(t) for s, t in created.items() if s in shared_states):
        # Not hidden, but its Transitionable has an on_transition script (the Lumbering Drowned's and the Quill
        # Crabs' aggro sound: `Roll( 1, 2, { PlayEffect( ...AggroAudio.ao ); } )`): stepped to 2 when it aggroes.
        return {"action": None, "hidden": False, "via": "aggro", "state": None, "onTransition": True,
                "untransitioned": untransitioned or ""}
    if untransitioned and HIDING.search(untransitioned):
        via, script = "transitionable", untransitioned
    else:
        for s, text in created.items():
            if s in shared_states and HIDING.search(text):
                via, state, script = "state", s, text
                break
    if via is None:
        return None
    hidden = bool(re.search(r"\b(DisableRendering|DisableTargetable)\s*\(", script)) or targetable is False
    candidates = [a for a in basic_actions if a in starts and SHOWING.search(starts[a])]
    emerges = [a for a in basic_actions if a.startswith("Emerge")]
    action = candidates[-1] if candidates else ("Emerge" if "Emerge" in basic_actions else (emerges[-1] if emerges else None))
    if action is None:
        return None
    return {"action": action, "hidden": hidden, "via": via, "state": state, "onTransition": on_transition is not None,
            "untransitioned": script}


def clip_end_ms(aos, clip):
    """The last event time (ms) of a clip in the .ao chains, or None."""
    best = None
    for ao in aos:
        todo, seen = [ao], set()
        while todo:
            path = todo.pop(0)
            if not path or path in seen:
                continue
            seen.add(path)
            mv.fetch([path])
            text = mv.read_text(path)
            if text is None:
                continue
            for m in mv.ANIMATIONS.finditer(text):    # an .ao may hold several animations lists
                try:
                    for c in json.loads(m.group(1)):
                        if c.get("name") != clip:
                            continue
                        for e in c.get("events") or []:
                            t = max(e.get("time", 0), e.get("end_time", 0))
                            best = max(best or 0, t * 1000)
                except (ValueError, TypeError, AttributeError):
                    pass
            todo += [p if p.endswith(".ao") else p + ".ao" for p in mv.ot_components.extends_of(text)]
    return round(best) if best is not None else None


def main():
    rows = json.load(open(VARIETIES_JSON, encoding="utf-8"))
    table = mv.varieties()
    columns = dat.table("MonsterVarieties")
    hashes = {r["Id"]: r["_1"] for r in dat.table("ActionTypes")}
    wanted = [r for r in rows if ("Transitionable" in r["components"] or r.get("sharedStates")) and r["id"] in table]
    files = mv.load([table[r["id"]][1] for r in wanted])
    out = {}
    for r in wanted:
        row, base = table[r["id"]]
        merged = mv.ot_components.merge(base, files, {})
        texts = [mv.read_text(p + ".ot") or "" for p in merged["chain"]]
        entry = analyse(texts, merged["basic_actions"], r.get("sharedStates") or [])
        if entry and entry["via"] != "state" and "Transitionable" not in r["components"]:
            entry = None
        if entry is None:
            continue
        if entry["via"] == "aggro":
            out[r["id"]] = {"via": "aggro", "onTransition": True}
            print(f"{r['id']}: Transitionable steps on aggro", file=sys.stderr)
            continue
        h = hashes.get(entry["action"])
        if h is None:
            print(f"{r['id']}: action {entry['action']} not in ActionTypes", file=sys.stderr)
            continue
        clips = mv.act_clips(columns[row], entry["action"])
        ms = None
        for clip in clips[:1]:
            ms = clip_end_ms(columns[row]["AOFiles"] or [], clip)
        out[r["id"]] = {"action": entry["action"], "hash16": h, "skillId": h & 0x3FFF, "hidden": entry["hidden"],
                        "via": entry["via"], **({"state": entry["state"]} if entry["state"] else {}),
                        "onTransition": entry["onTransition"], "clip": clips[0] if clips else None, "emergeMs": ms}
        print(f"{r['id']}: {entry['action']} 0x{h & 0x3fff:x} {'hidden' if entry['hidden'] else 'lurking'}"
              f" clip {clips[:1]} {ms} ms | {entry['untransitioned']}", file=sys.stderr)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(out, f, indent=1)
    print(f"{len(out)} emerge varieties of {len(wanted)} with a Transitionable -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
