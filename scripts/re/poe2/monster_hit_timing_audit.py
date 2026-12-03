"""When each Act 1 regular monster's hit lands against the client's own visual moment (PORTING-POE2.md, "Monster hits
on the client's contact frame", the skill coverage).

    python scripts/re/poe2/monster_hit_timing_audit.py [--clips data/poe2/animation-clips.json]
        [--skills data/poe2/monster-skills.json] [--varieties data/poe2/monster-varieties.json]
        [--packs data/poe2/monster-packs.json] [--markdown]

For every variety of the Act 1 packs (monster-packs.json: entries, additional, leaders) and each of its skills that
the server uses as a move (the plain melee, monster-skills.json role "move", mirrored by monster_skill_delivery.py's
server_kind), it lists the ACT key the client plays, every pool entry's clip and what times its gameplay moment:
- contact N: the clip's "contact" event at N ms (the client fires it, and a queued hit waits for it: 0x141a487a0 ->
  0x14197d780);
- sweep Shape/Direction (ported or the reason it is not): a melee clip without a contact event swings its damage
  patterns, and the client plays a queued hit for the target its own sweep reaches (0x141a166c0 -> vtable +0x838
  0x141a16550 -> +0x840 0x141a162a0 -> 0x141a4d810 -> 0x14197d6b0);
- none: no event the client fires and no pattern.
The verdict per skill says how the server times its hit and whether the client's moment is the one it waits for.
"""
import argparse
import json
import os
import sys
from collections import Counter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from monster_skill_delivery import server_kind  # noqa: E402

# Poe2AnimationClock.Unported: the patterns the server can time.
def unported(p):
    shape, direction = p.get("shape"), p.get("direction")
    if shape in ("Circle", "Cone") and (p.get("angle") or 0) <= 0:
        return f"{shape} with no angle"
    if shape in ("Circle", "Cone") and direction in ("Left", "Right"):
        return None
    if shape == "Rectangle" and direction == "Forward":
        return None
    return f"{shape}/{direction}"


def act1_varieties(packs):
    out = set()
    for groups in packs.values():
        for p in groups:
            out.update(e[0] for e in p.get("entries", []))
            out.update(e[0] for e in p.get("additional", []))
            out.update((p.get("leader") or {}).get("varieties", []))
    return out


def clip_timing(rig, clip_name, melee):
    c = rig.get(clip_name)
    if c is None:
        return "missing"
    contact = (c.get("events") or {}).get("contact")
    if contact:
        return "contact " + ",".join(str(x) for x in contact)
    pats = c.get("patterns") or []
    if melee and pats:
        reasons = [unported(p) for p in pats]
        shapes = "+".join(f"{p['shape']}/{p['direction']}" for p in pats)
        bad = [r for r in reasons if r]
        return f"sweep {shapes}" + (f" (not timed: {bad[0]})" if bad else "")
    if pats:
        return "pattern only (not a melee action: no sweep)"
    return "none"


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--clips", default="data/poe2/animation-clips.json")
    ap.add_argument("--skills", default="data/poe2/monster-skills.json")
    ap.add_argument("--varieties", default="data/poe2/monster-varieties.json")
    ap.add_argument("--packs", default="data/poe2/monster-packs.json")
    ap.add_argument("--markdown", action="store_true")
    a = ap.parse_args(argv)
    clips = json.load(open(a.clips, encoding="utf-8"))
    skills = {m["id"]: m for m in json.load(open(a.skills, encoding="utf-8"))["monsters"]}
    varieties = {v["id"]: v for v in json.load(open(a.varieties, encoding="utf-8"))}
    act1 = sorted(act1_varieties(json.load(open(a.packs, encoding="utf-8"))))
    verdicts = Counter()
    rows = []
    for vid in act1:
        cv = clips["varieties"].get(vid)
        v = varieties.get(vid, {})
        if cv is None:
            rows.append((vid, "-", "-", "-", "no clips for the variety", "gap"))
            continue
        rig = clips["rigs"].get(cv["aos"][0], {}).get("clips", {}) if cv.get("aos") else {}
        moves = []
        if v.get("attackEffect") is not None:
            key = cv.get("skills", {}).get(str(v["attackEffect"])) or "Melee"
            moves.append(("plain melee", key, "melee"))
        m = skills.get(vid)
        if m:
            by_id = {s["id"]: s for s in m["skills"]}
            for s in m["skills"]:
                if s.get("role", "move") != "move":
                    continue
                parts = [by_id[p] for p in s.get("parts") or [] if p in by_id]
                kind = server_kind(s, parts, m)
                if kind.startswith("not used") or kind == "melee" and s["effect"] == v.get("attackEffect"):
                    continue
                moves.append((s["id"], s.get("animation") or cv.get("skills", {}).get(str(s["effect"])), kind))
        for name, key, kind in moves:
            pool = ((cv.get("acts") or {}).get(key) or {}).get("pool") if key else None
            melee = kind == "melee"
            if not pool:
                rows.append((vid, name, kind, key or "-", "no ACT entry", "gap (fallback time)"))
                verdicts["gap"] += 1
                continue
            timings = [f"{e['clip']}: {clip_timing(rig, e['clip'], melee)}" for e in pool]
            if any("missing" in t for t in timings):
                verdict = "gap: clip missing in the rig"
            elif melee and all(": contact" in t for t in timings):
                verdict = "queued at the contact event"
            elif melee and all(": contact" in t or (": sweep" in t and "not timed" not in t) for t in timings):
                verdict = "queued at the client's sweep"
            elif melee:
                verdict = "gap: a sweep the server cannot time (apply-now at the fallback)"
            elif all(": contact" in t for t in timings):
                verdict = f"{kind}: at the contact event"
            else:
                verdict = f"{kind}: no contact event (fallback time)"
            verdicts[verdict.split(" (")[0].split(":")[0] if not verdict.startswith(kind) else verdict] += 1
            rows.append((vid, name, kind, key, "; ".join(timings), verdict))
    if a.markdown:
        print("| Variety | Skill | Server | ACT key | Clips | Hit |")
        print("|---|---|---|---|---|---|")
        for r in rows:
            print("| " + " | ".join([f"`{r[0].split('/')[-1]}`", f"`{r[1]}`", *r[2:]]) + " |")
    else:
        for r in rows:
            print(f"{r[0].split('/')[-1]:40s} {r[1]:40s} {r[2]:22s} {r[3]:18s} {r[5]}\n      {r[4]}")
    print()
    for k, n in verdicts.most_common():
        print(f"{n:4d}  {k}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
