"""When each Act 1-3 regular monster's hit lands against the client's own visual moment (PORTING-POE2.md, "Monster hits
on the client's contact frame", the skill coverage, and "Animation keys the ACT lacks").

    python scripts/re/poe2/monster_hit_timing_audit.py [--clips data/poe2/animation-clips.json]
        [--skills data/poe2/monster-skills.json] [--varieties data/poe2/monster-varieties.json]
        [--packs data/poe2/monster-packs.json] [--acts G1,G2,G3] [--markdown] [--gaps-only] [--speeds]

The varieties: every one the packs of the acts' areas name (entries, additional, leaders), from monster-packs.json and
monster-packs-later.json (the Act 2 and 3 areas are in the later file). For each variety and each of its skills that
the server uses as a move (the plain melee; monster-skills.json role "move", mirrored by monster_skill_delivery.py's
server_kind; for a variety monster-skills.json does not know, the plain melee and the variety's ranged skill, which is
all the server gives it), it lists the ACT key the skill asks for, the key the client plays for it (the ACT lookup's
Animation.dat fallback chain, 0x141e63680; animation-clips.json "fallbacks"), every pool entry's clip (and a `then`
chain's parts) and what times its gameplay moment:
- contact N: the clip's "contact" event at N ms (the client fires it, and a queued hit waits for it: 0x141a487a0 ->
  0x14197d780);
- sweep Shape/Direction (ported or the reason it is not): a melee clip without a contact event swings its damage
  patterns, and the client plays a queued hit for the target its own sweep reaches (0x141a166c0 -> vtable +0x838
  0x141a16550 -> +0x840 0x141a162a0 -> 0x141a4d810 -> 0x14197d6b0);
- none: no event the client fires and no pattern.
The verdict per skill says how the server times its hit and whether the client's moment is the one it waits for.

--speeds: the walk-speed check: each variety's MonsterVarieties MovementSpeed (cells/s, what the server walks it at)
against its ACT's `movement_speed` in its stance (world units/s; a cell is 250/23 units, 0x1421a3680) and its Run
pool's clips.
"""
import argparse
import json
import os
import sys
from collections import Counter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from monster_skill_delivery import server_kind  # noqa: E402

UNITS_PER_CELL = 250 / 23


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


def act_varieties(packs, acts):
    out = set()
    for area, groups in packs.items():
        if not any(area.startswith(a + "_") for a in acts):
            continue
        for p in groups:
            out.update(e[0] for e in p.get("entries", []))
            out.update(e[0] for e in p.get("additional", []))
            out.update((p.get("leader") or {}).get("varieties", []))
    return out


def played_key(acts, fallbacks, key):
    """Poe2AnimationClips.PlayedKey: the key itself when the ACT has it, else the first of its Animation.dat fallbacks
    the ACT has; None when none is there (the client plays nothing)."""
    k, hops = key, 0
    while k is not None and hops < 32:
        if k in acts:
            return k
        k, hops = fallbacks.get(k), hops + 1
    return None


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


def load(path, default=None):
    return json.load(open(path, encoding="utf-8")) if os.path.exists(path) else default


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--clips", default="data/poe2/animation-clips.json")
    ap.add_argument("--skills", default="data/poe2/monster-skills.json")
    ap.add_argument("--varieties", default="data/poe2/monster-varieties.json")
    ap.add_argument("--later-varieties", default="data/poe2/monster-varieties-later.json")
    ap.add_argument("--packs", default="data/poe2/monster-packs.json")
    ap.add_argument("--later-packs", default="data/poe2/monster-packs-later.json")
    ap.add_argument("--acts", default="G1,G2,G3")
    ap.add_argument("--markdown", action="store_true")
    ap.add_argument("--gaps-only", action="store_true")
    ap.add_argument("--speeds", action="store_true")
    a = ap.parse_args(argv)
    clips = load(a.clips)
    fallbacks = clips.get("fallbacks") or {}
    skills = {m["id"]: m for m in load(a.skills, {"monsters": []})["monsters"]}
    varieties = {v["id"]: v for v in load(a.later_varieties, [])}
    varieties.update({v["id"]: v for v in load(a.varieties, [])})   # the Act 1 file wins, as the Gateway's WithLater
    acts = a.acts.split(",")
    wanted = act_varieties(load(a.packs, {}), acts) | act_varieties(load(a.later_packs, {}), acts)
    wanted = sorted(wanted)
    if a.speeds:
        return speeds(wanted, varieties, clips)
    verdicts = Counter()
    rows = []
    for vid in wanted:
        cv = clips["varieties"].get(vid)
        v = varieties.get(vid, {})
        if cv is None:
            rows.append((vid, "-", "-", "-", "-", "no clips for the variety", "gap"))
            verdicts["gap"] += 1
            continue
        rig = clips["rigs"].get(cv["aos"][0], {}).get("clips", {}) if cv.get("aos") else {}
        moves = []
        if v.get("attackEffect") is not None:
            # The Melee class's default row (vtable +0x720 = 1, Melee) for an effect without an Animation.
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
        elif (v.get("ranged") or {}).get("effect") is not None:
            e = v["ranged"]["effect"]
            moves.append((f"ranged {e}", cv.get("skills", {}).get(str(e)), "projectile"))
        for name, key, kind in moves:
            played = played_key(cv.get("acts") or {}, fallbacks, key) if key else None
            entry = (cv.get("acts") or {}).get(played) if played else None
            pool = (entry or {}).get("pool")
            melee = kind == "melee"
            shown = key or "-"
            if played and played != key:
                shown = f"{key} -> {played}"
            if not key:
                rows.append((vid, name, kind, "-", "-", "the skill names no Animation key", "gap (fallback time)"))
                verdicts["gap"] += 1
                continue
            if not pool:
                rows.append((vid, name, kind, shown, "-", "no ACT entry, nor one for its fallbacks (the client plays nothing)",
                             "gap (fallback time)"))
                verdicts["gap"] += 1
                continue
            parts = [pool] + (entry.get("then") or [])
            timings = [f"{e['clip']}: {clip_timing(rig, e['clip'], melee)}" for p in parts for e in p]
            if any(": missing" in t for t in timings):
                verdict = "gap: clip missing in the rig"
            elif len(parts) > 1 and len({tuple(clip_timing(rig, e['clip'], melee) for e in p) for p in parts}) > 1:
                verdict = "gap: a 'then' chain whose parts time differently"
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
            rows.append((vid, name, kind, shown, "then" if len(parts) > 1 else "", "; ".join(timings), verdict))
    if a.gaps_only:
        rows = [r for r in rows if "gap" in r[6] or "fallback" in r[6]]
    if a.markdown:
        print("| Variety | Skill | Server | ACT key (asked -> played) | Clips | Hit |")
        print("|---|---|---|---|---|---|")
        for r in rows:
            print("| " + " | ".join([f"`{r[0].split('/')[-1]}`", f"`{r[1]}`", r[2], r[3], r[5], r[6]]) + " |")
    else:
        for r in rows:
            print(f"{r[0].split('/')[-1]:40s} {r[1]:40s} {r[2]:22s} {r[3]:28s} {r[6]}\n      {r[5]}")
    print()
    print(f"{len(wanted)} varieties in the {a.acts} packs")
    for k, n in verdicts.most_common():
        print(f"{n:4d}  {k}")
    return 0


def speeds(wanted, varieties, clips):
    """The walk-speed check (--speeds)."""
    agree = differ = unknown = 0
    print(f"{'variety':44s} {'MovementSpeed':>13s} {'ACT movement_speed':>18s} {'= cells/s':>9s}  Run pool")
    for vid in wanted:
        v = varieties.get(vid, {})
        cv = clips["varieties"].get(vid) or {}
        ms = v.get("movementSpeed")
        act = cv.get("actMovementSpeed")
        run = ((cv.get("acts") or {}).get("Run") or {}).get("pool") or []
        cells = act / UNITS_PER_CELL if act is not None else None
        if ms is None or cells is None:
            unknown += 1
            mark = "?"
        elif abs(ms - cells) < 1:
            agree += 1
            mark = ""
        else:
            differ += 1
            mark = "  <-- differs"
        runs = ", ".join(e["clip"] + (f" speed {e['speed']}" if "speed" in e else "") for e in run) or "-"
        print(f"{vid.split('/')[-1]:44s} {str(ms):>13s} {str(act):>18s} {('%.1f' % cells) if cells is not None else '-':>9s}  {runs}{mark}")
    print(f"\n{agree} agree within a cell/s, {differ} differ, {unknown} without one of the values")
    return 0


if __name__ == "__main__":
    sys.exit(main())
