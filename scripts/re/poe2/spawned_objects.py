"""The GeometryTrigger and SpawnObject rows of a skill, decoded the way the PoE2 client reads them (Steam build 26744644;
PORTING-POE2.md, wave 76, "How Beira's skills reach the client"). bosses.py writes them into data/poe2/bosses.json as a
skill's "trigger" and "spawn".

    python scripts/re/poe2/spawned_objects.py GTCarrionCroneIceSpikeField SOCarrionCroneIceSpike   (prints them)

A skill finds its row by GrantedEffects SkillID (its skill_behaviour_variation, +0x9b) against the table's first column,
not by row index (GTCarrionCroneIceSpikeField's SkillID 1164 is GeometryTrigger row 508, whose column 0 is 1164).

GeometryTrigger (234-byte rows): the client's action class (registered as "GeometryTrigger" at 0x1413eb9be, creator
0x1413fbfa0, vtable 0x14322e4b8 over the base 0x14341bc88) holds the row at +0x418 and reads it at these byte offsets.
From +0x65 on the shared schema's columns are misaligned (it has an i32 at +0x66; the client reads bytes at +0x65 and
+0x66 and a float at +0x67), so the row is read raw here:
  +0x04 GrantedEffect (the skill each trigger uses), +0x24 waves, +0x28 duration (ms, mode 2), +0x2c shape (1, 2, 4
  polar; 3 a line: 0x141a0bbe0), +0x30 origin (0x141a0a7e0's jump table at 0x141a0aef0: 2 the caster, 4 the action's
  target location, 5 its target object else that location), +0x34 / +0x38 the outer and inner distance (grid cells:
  the origin is a grid position and the offset is added unscaled, 0x14016cc10), +0x3c the arc (degrees, 0: 360,
  0x141a0ae84), +0x44 direction (3 target - origin, 4 target - caster, 7 random, 12 caster - origin), +0x48 its turn
  (degrees), +0x4c / +0x50 the angle's and the distance's generator types (0x141a0cd50: 1 a random walk, 2 the wave's
  share, 3 one minus it, 4 evenly spread), +0x54 / +0x6b their counts per wave, +0xd2 / +0xd6 the counts' growth per
  wave (f32), +0x58 / +0x6f their step per wave (degrees / cells), +0x65 / +0x66 their mirror flags, +0x5c a random
  jitter (cells), +0x60 / +0xa4 scale by an action stat, +0x61 the mode (0x141a0a3e0: 1 every wave at the first contact,
  2 a detached clone spreading the waves over the duration from the first contact, 3 one wave per contact event),
  +0x67 the distance exponent (f32; 0 and 1 linear), +0x83 a delay (ms) before each trigger, +0x87 off adds the outer
  distance, +0x92 skips the client's reachability test (0x141d1d070), +0xda the retrying placement (wolves),
  +0xdb / +0xdf a fixed origin offset turned by the caster's facing, +0xe3 a random origin offset, +0xe8 the duration
  follows the caster's speed, +0x40 the distance (cells) ahead of the caster for origin 6.
  Origin 6 (0x141a0a943): the caster's cell plus floor(facing x +0x40 cells) (0x14016d170 -> 0x141df2f10: the facing
  (cos, -sin) of Positioned +0x44c, x 10.869565 world units per cell, x the distance, x 0.092, each floored), negated
  when the action's stat 0x266d is set (vtable +0x530, 0x14197d470), plus the start position's offset from the caster.
  Shape 3, a line (0x141a0bc61): the arc slot +0x488 is the row's inner (+0x38, the line's width) and the span +0x4a4
  its outer (+0x34, its length) (0x141a0ae3e); a point is origin + the direction scaled to (b' x outer) + the
  perpendicular (-dy, dx) scaled to ((a - 1/2) x inner) (0x14016cc10: v x len / |v|, each floor(x + 1/2)), where b' is
  the distance value b (b^(1/e) for an exponent other than 0 and 1) minus 1/2 when +0x87 is set.
TriggerBeam (125-byte rows; the client's class "TriggerBeam" registered at 0x1413eb50e, creator 0x1413fa8c0, vtable
0x14329b180, the row at +0x418 by skill_behaviour_variation): its contact (vtable +0x7b8, 0x1414ec250) first moves the
action's target location (0x141b58350) when +0x39 is set: a random point between +0x3d and +0x39 cells from the stored
point +0x428 that passes the reachability test 0x141d1d070 (20 tries), then draws a client-local beam (0x141b585c0,
MiscBeams +0x14) from the caster's bones (+0x5c, vtable +0x800 0x1414ec2b0) to the target object (+0x45 set) or the
target location +0x150 (vtable +0x808 0x1414ec5b0). With +0x39 = 0 the beam ends on the action's own target location.
SpawnObject (86-byte rows; the client's class "SpawnObject", creator 0x141cea660, vtable 0x14344e9f0): +0x04 the
MiscObjects rows (one is picked), +0x24 the placement reference (SpawnObject::GetPlacementReference 0x141afad50: 4 the
action's target location +0x150), +0x40 the orientation (0x141afb070: 7 a random turn in [0, 2 pi)), +0x4d who spawns:
the client's vtable +0x800 (0x141afa320) refuses 2 while the client flag 0x1445e25c5 is set (0x14011842d sets it at
start), so the client never spawns a row with 2 and the server creates the object (0x2f7). All 171 rows have 2.
"""
import json
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))   # ot_components.py (scripts/re)
sys.path.insert(0, HERE)
import dat  # noqa: E402

GT_PATH = "Data/Balance/GeometryTrigger.datc64"
GT_SIZE = 234

_gt_rows = None


def _raw_rows(path, size):
    dat.fetch([path])
    b = open(dat.cached(path), "rb").read()
    n = struct.unpack_from("<I", b, 0)[0]
    return [b[4 + r * size: 4 + (r + 1) * size] for r in range(n)]


def geometry_trigger(skill_id):
    """The GeometryTrigger row whose first column is skill_id, decoded (module docstring), or None."""
    global _gt_rows
    if _gt_rows is None:
        _gt_rows = {struct.unpack_from("<i", x, 0)[0]: (r, x) for r, x in enumerate(_raw_rows(GT_PATH, GT_SIZE))}
    if skill_id not in _gt_rows:
        return None
    row, x = _gt_rows[skill_id]
    i = lambda k: struct.unpack_from("<i", x, k)[0]
    f = lambda k: round(struct.unpack_from("<f", x, k)[0], 6)
    effects = dat.table("GrantedEffects")
    sub = i(0x04)
    return {
        "row": row, "effect": sub, "effectId": effects[sub]["Id"] if 0 <= sub < len(effects) else None,
        "waves": i(0x24), "durationMs": i(0x28), "shape": i(0x2c), "origin": i(0x30), "outer": i(0x34),
        "inner": i(0x38), "arc": i(0x3c), "direction": i(0x44), "turn": i(0x48), "mode": i(0x61),
        "angle": {"type": i(0x4c), "mirror": bool(x[0x65]), "count": i(0x54), "growth": f(0xd2), "step": i(0x58)},
        "distance": {"type": i(0x50), "mirror": bool(x[0x66]), "count": i(0x6b), "growth": f(0xd6), "step": i(0x6f)},
        "exponent": f(0x67), "delayMs": i(0x83), "addOuter": not x[0x87], "jitter": i(0x5c),
        "statScaled": bool(x[0x60]) or bool(x[0xa4]), "noReachCheck": bool(x[0x92]), "retry": bool(x[0xda]),
        "offset": [i(0xdb), i(0xdf)], "randomOffset": i(0xe3), "followsSpeed": bool(x[0xe8]), "ahead": i(0x40),
    }


TB_PATH = "Data/Balance/TriggerBeam.datc64"
TB_SIZE = 125


def trigger_beam(skill_id):
    """The TriggerBeam row whose first column is skill_id (the schema's 125-byte rows fit), decoded as the client's
    TriggerBeam action reads it (module docstring), or None."""
    rows = {struct.unpack_from("<i", x, 0)[0]: (r, x) for r, x in enumerate(_raw_rows(TB_PATH, TB_SIZE))}
    if skill_id not in rows:
        return None
    row, x = rows[skill_id]
    i = lambda k: struct.unpack_from("<i", x, k)[0]
    return {"row": row, "relocateMax": i(0x39), "relocateMin": i(0x3d), "targetsObject": bool(x[0x45])}


def ot_components(type_path):
    """The components the client deserializes for a type, its shared states and timers and its Animated .ao
    (ot_components.py's merge: Positioned first, then the .ot chain's sections; client blocks are not read)."""
    import monster_varieties
    import ot_components as otc
    monster_varieties.BUNDLES = dat.BUNDLES   # its own default reads argv[1], which a caller's arguments are not
    files = monster_varieties.load([type_path])
    m = otc.merge(type_path, files, {})
    if m["missing"]:
        return None
    return {"components": m["components"][:m["read"]], "sharedStates": [v for _, v in m["shared_states"]],
            "sharedTimers": len(m["shared_timers"]), "model": m["animated_object"]}


def default_clip(ao):
    """The .ao chain's default_animation with its length and contact events (ms), from its rig (animation_clips.rig)."""
    import animation_clips
    name = None
    for _, text in animation_clips.ao_chain(ao):
        m = re.search(r'default_animation\s*=\s*"([^"]+)"', text or "")
        if m:
            name = m.group(1)
            break
    if not name:
        return None
    clips, _, _ = animation_clips.rig(ao)
    clip = (clips or {}).get(name)
    if not clip:
        return {"clip": name}
    return {"clip": name, "clipMs": clip.get("length"), "contactMs": (clip.get("events") or {}).get("contact", [])}


def spawn_object(skill_id):
    """The SpawnObject row whose Id is skill_id: placement, orientation, who spawns, and each MiscObjects row's type
    with its components and default clip; or None."""
    rows = [r for r in dat.table("SpawnObject") if r["Id"] == skill_id]
    if not rows:
        return None
    r = rows[0]
    misc = dat.table("MiscObjects")
    objects = []
    for k in r["MiscObjects"] or []:
        path = misc[k]["EffectVirtualPath"]
        entry = {"id": misc[k]["Id"], "type": path}
        ot = ot_components(path)
        if ot:
            entry.update(ot)
            if ot["model"]:
                clip = default_clip(ot["model"])
                if clip:
                    entry.update(clip)
        objects.append(entry)
    return {"row": r["_row"], "placement": r["_3"], "orientation": r["_10"], "serverSpawns": r["_13"] == 2,
            "objects": objects}


def move_daemon(skill_id):
    """The MoveDaemon row whose first column is skill_id (SkillID, as GeometryTrigger's), or None: the monster it
    moves ("variety", the MonsterVarieties Id of the row's MonsterVarietiesKeys) and the row's other integer columns as
    they are ("columns": _1 .. _5, the server's daemon logic reads them; the client does not, so they stay undecoded).
    The client's MoveDaemon action (registered as "MoveDaemon" at 0x141ce37b8, factory 0x141ce8780, vtable
    0x1434b73a0, its row at +0x418 from skill_behaviour_variation 0x1733) only preloads that variety (0x141cd1b00) and,
    at its contact (+0x7b8 0x141cd1c20), aims at its target when row +0x4c is set: the daemon itself is a monster the
    server creates and moves (Beira's GTCarrionCroneFrostWaves -> MDCarrionCroneWave -> MonsterVarieties
    Metadata/Monsters/InvisibleFire/MDCarrionCroneWave, its .ot attaching frostWave.ao and looping it in its shared
    state move_daemon 1)."""
    rows = [r for r in dat.table("MoveDaemon") if r["_0"] == skill_id]
    if not rows:
        return None
    r = rows[0]
    if r["MonsterVarietiesKeys"] is None:
        return None
    variety = dat.table("MonsterVarieties")[r["MonsterVarietiesKeys"]]["Id"]
    return {"row": r["_row"], "variety": variety, "columns": [r[f"_{k}"] for k in range(1, 6)]}


def main():
    effects = {e["Id"]: e for e in dat.table("GrantedEffects")}
    active = dat.table("ActiveSkills")
    for name in sys.argv[1:]:
        e = effects[name]
        kind = active[e["ActiveSkill"]]["Id"] if e["ActiveSkill"] is not None else ""
        out = (geometry_trigger(e["SkillID"]) if kind == "geometry_trigger" else spawn_object(e["SkillID"]) if kind == "spawn_object"
               else move_daemon(e["SkillID"]) if kind == "move_daemon" else None)
        print(name, kind, json.dumps(out))


if __name__ == "__main__":
    main()
