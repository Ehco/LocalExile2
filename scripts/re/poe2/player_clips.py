"""Writes data/poe2/player-clips.json: the animation clips the client plays for the player's skills, with what the server
needs to land the player's hits when the client's animations do (PORTING-POE2.md, "Hit timing from animation data",
"The player").

    python scripts/re/poe2/player_clips.py ["<install>/Bundles2"]      (or set POE2_BUNDLES)

Inputs: the class characters (Characters.datc64 ACTFile), their ACT chain (`parent`), the timelines (.atl) the ACT names
and their rigs (.amd), Animation.datc64, GrantedEffects.datc64 and ItemStances.datc64, through steamdump (cached in
Tools/re/out/poe2, as dat.py does).

The character ACT (Metadata/Characters/Character.act) is a template language. The client reads it with the statement
parser 0x142937c90 (`with_tag` at 0x142938253, `then` at 0x142938650), the value parser 0x142936380 (`timeline` at
0x142936449, `replace` at 0x142937152) and the pool-entry modifier parser 0x142934d90 (`min_duration` at 0x142935486).
This script evaluates it as the files are written:
- `Template::name = value;` defines a template; `Key = Template::name replace A "b" ...;` copies it, replacing the text A
  by b in the clip names and the timeline path; `Key = Key::variant;` copies a variant; `"@Key"` refers to a key of the
  same stance; `"delete"` removes the key; `value; then value;` is a chain (`Melee`: the a / b swings).
- modifiers: `timeline "path"`, `tag Name`, `replace A "b"`, the hand a part is timed by (`with_main_hand`,
  `with_off_hand`, `with_both_hands`: the value parser 0x142936380 calls the part's vt+0x48 0x141d35f50 with 0 / 1 / 2,
  which stores 1 / 2 / 3 in its +0x224, read by the hand choice 0x141a4ef50), and the ones that do not change the timing
  (poses, visual hands, base-layer overrides) are read and dropped.
- `stance Name ["wildcard"] { ... }` nests: a stance starts from its parent's keys and wildcard; `*` in a clip name is
  the stance's wildcard ("wand_unarmed"); the file's own first block is the default stance ("unarmed").
- `with_tag T timeline "p"` / `with_tag T replace A "b"` change the keys tagged T; `with_tag T::variant` makes each
  key K tagged T take K::variant (the Wand stance: Chaosbolt -> Chaosbolt::alternating).

The stance the client looks the key up in is built by 0x141e61800 from the hands' ItemClasses ItemStance rows (main
hand Id + off hand Id; "Unarmed" without a main hand unless the off hand's ItemStances +8 is set; the main hand's
ItemStances +9 row when there is an off hand; "StaffSpiritShield" -> "Staff", "TalismanSceptre" -> "Talisman"); it is
written here as "stances" (ItemStances rows) for the server to build the same name.

A timeline .atl (JSON; GGG's reader 0x141d40e80: `view` at 0x141d40fc8, `of` at 0x141d41044,
`inherit_animation_events` at 0x141d41687) names its rig .amd ("metadata", inherited through "extends"); each
animation is a view `of` a rig clip (length from the .amd), inherits the events of the animations it lists (in order),
and its own events replace an inherited one with the same id field by field, else add to it. The clip's "contact"
events (StandardEventType, the name the action classes look up by hash 0x9b8d, 0x1413dcecb) are what the server needs.

Out:
  "build", "animations": {Animation Id: [row, additive (+0x1a: plays on layer 0xa, 0x141a4853d)]},
  "effects": {GrantedEffects Id: Animation Id} (player effects with an animation),
  "stances": [ItemStances rows: [Id, off-hand flag (+8), alternative row (+9) or null]],
  "classes": {Characters Id: ACT file},
  "characters": {ACT file: {stance: {key: index into "chains"}}},
  "chains": [[[{"clip": "timeline|clip", "min_duration", ..., "hand": 1|2|3 when the part names one}, ...] per chain
  part (`then`)], ...],
  "stanceParents": {ACT file: {stance: parent stance}},
  "clips": {"timeline|clip": {"length": ms, "contact": [ms, ...], "lock": [[from ms, to ms], ...], "contactAt": [x, y, z],
            "travel": {"still": [world units, ...], "step": [...], "moving": [...]}}}
  (lock: the clip's lock_cancelling windows, within which the client does not let another action cancel this one;
  contactAt: the first contact event's model-space "position", where a projectile skill's projectiles start;
  travel: how far the clip and its "_step" and "_moving" variants carry the character by each twentieth of their length,
  for the clips that move it a cell or more),
  "gaps": [...].
Nothing is guessed: what this cannot resolve is listed in "gaps".
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

if len(sys.argv) > 1:
    dat.BUNDLES = sys.argv[1]
import animation_clips as ac  # noqa: E402

ac.BUNDLES = dat.BUNDLES
OUT = os.environ.get("POE2_PLAYER_CLIPS_OUT", os.path.join(REPO, "data", "poe2", "player-clips.json"))
BUILD = "26744644"
GAPS = []

# ---- ACT language -------------------------------------------------------------------------------------------------

TOKEN = re.compile(r'//[^\n]*|/\*.*?\*/|"[^"]*"|::\w+|[A-Za-z_][A-Za-z_0-9]*(?:::\w+)?|-?\d+(?:\.\d+)?|[{};=]', re.S)
# Modifiers with their argument counts (the value parser 0x142936380 reads these after a value); only timeline, tag and
# replace change what is timed.
MODIFIER_ARGS = {"timeline": 1, "tag": 1, "replace": 2, "base_layer_override": 2, "fixed_run_muting": 1,
                 "moving_animation": 1}
# The hand modifiers and the part's +0x224 they set (0x1429364e7, 0x14293652b, 0x14293656e -> 0x141d35f50).
HANDS = {"with_main_hand": 1, "with_off_hand": 2, "with_both_hands": 3}


def tokens(text):
    out = []
    for m in TOKEN.finditer(text):
        t = m.group(0)
        if t.startswith("//") or t.startswith("/*"):
            continue
        if t.startswith("::") and out:
            out[-1] += t   # "ScatteringCalamity ::alternating"
            continue
        out.append(t)
    return out


class Part:
    """One part of a key's chain: an animation string (a pool), its timeline and its tags."""

    def __init__(self, pool, timeline=None, tags=(), ref=None, delete=False, hand=0):
        self.pool, self.timeline, self.tags, self.ref, self.delete, self.hand = pool, timeline, set(tags), ref, delete, hand

    def copy(self):
        return Part(self.pool, self.timeline, self.tags, self.ref, self.delete, self.hand)

    def replace(self, a, b):
        if self.pool is not None:
            self.pool = self.pool.replace(a, b)
        if self.timeline is not None:
            self.timeline = self.timeline.replace(a, b)
        if self.ref is not None:
            self.ref = self.ref.replace(a, b)


def parse_value(toks, i, keys, where):
    """A value and its modifiers up to ';' -> (parts, next index)."""
    t = toks[i]
    if t.startswith('"'):
        s = t[1:-1]
        if s == "delete":
            parts = [Part(None, delete=True)]
        elif s.startswith("@"):
            parts = [Part(None, ref=s[1:])]
        else:
            parts = [Part(s)]
    elif t in keys:
        parts = [p.copy() for p in keys[t]]
    else:
        GAPS.append({"where": where, "reason": f"value {t} is not defined before its use"})
        parts = []
    i += 1
    while i < len(toks) and toks[i] != ";":
        m = toks[i]
        if m == "replace":
            a, b = toks[i + 1].strip('"'), toks[i + 2].strip('"')
            for p in parts:
                p.replace(a, b)
            i += 3
        elif m == "timeline":
            for p in parts:
                p.timeline = toks[i + 1].strip('"')
            i += 2
        elif m == "tag":
            for p in parts:
                p.tags.add(toks[i + 1])
            i += 2
        elif m in HANDS:
            for p in parts:
                p.hand = HANDS[m]
            i += 1
        elif m in MODIFIER_ARGS:
            i += 1 + MODIFIER_ARGS[m]
        else:
            i += 1   # start_pose_..., end_pose_..., with_visual_...: no argument, no timing
    return parts, i + 1


def parse_block(toks, i, keys, stances, name, wildcard, parent, where):
    """Statements up to the matching '}' into keys (a dict copied from the parent's)."""
    stances[name] = {"wildcard": wildcard, "parent": parent, "keys": keys}
    while i < len(toks) and toks[i] != "}":
        t = toks[i]
        if t == "stance":
            child, j = toks[i + 1], i + 2
            child_wild = wildcard
            if toks[j].startswith('"'):
                child_wild, j = toks[j][1:-1], j + 1
            assert toks[j] == "{", (where, child, toks[j])
            i = parse_block(toks, j + 1, {k: [p.copy() for p in v] for k, v in keys.items()}, stances, child,
                            child_wild, name, where)
            continue
        if t == "with_tag":
            tag, j = toks[i + 1], i + 2
            variant = None
            if "::" in tag:
                tag, variant = tag.split("::", 1)
            mods = []
            while toks[j] != ";":
                mods.append(toks[j])
                j += 1
            apply_with_tag(keys, tag, variant, mods)
            i = j + 1
            continue
        if t == "timeline_variation":   # microtransaction timelines (skill art variations): not the default
            while toks[i] != ";":
                i += 1
            i += 1
            continue
        if t in ("append_persistent",):
            i += 2
            continue
        if i + 1 < len(toks) and toks[i + 1] == "=":
            parts, i = parse_value(toks, i + 2, keys, where)
            while i < len(toks) and toks[i] == "then":
                more, i = parse_value(toks, i + 1, keys, where)
                parts += more
            if parts and parts[0].delete:
                keys.pop(t, None)
            else:
                keys[t] = parts
            continue
        GAPS.append({"where": where, "reason": f"statement {t} not understood"})
        i += 1
    return i + 1


def apply_with_tag(keys, tag, variant, mods):
    for k in list(keys):
        if "::" in k or not any(tag in p.tags for p in keys[k]):
            continue
        if variant is not None:
            if f"{k}::{variant}" in keys:
                keys[k] = [p.copy() for p in keys[f"{k}::{variant}"]]
            continue
        j = 0
        while j < len(mods):
            if mods[j] == "timeline":
                for p in keys[k]:
                    p.timeline = mods[j + 1].strip('"')
                j += 2
            elif mods[j] == "replace":
                for p in keys[k]:
                    p.replace(mods[j + 1].strip('"'), mods[j + 2].strip('"'))
                j += 3
            elif mods[j] == "tag":
                for p in keys[k]:
                    p.tags.add(mods[j + 1])
                j += 2
            elif mods[j] in MODIFIER_ARGS:
                j += 1 + MODIFIER_ARGS[mods[j]]
            else:
                j += 1


def read_act(path, stances=None, keys=None):
    """The stances of an ACT file, its parent's first (a child ACT's block runs over the parent's default stance)."""
    ac.fetch([path])
    text = ac.read_text(path)
    if text is None:
        GAPS.append({"where": path, "reason": "missing"})
        return stances or {}
    toks = tokens(text)
    stances = stances if stances is not None else {}
    if (m := re.search(r'^\s*parent\s+"([^"]+)"', text, re.M)):
        read_act(m.group(1), stances)
    i = toks.index("{")
    j = i - 1
    wildcard = toks[j][1:-1] if toks[j].startswith('"') and j > 0 and toks[j - 1].startswith('"') else None
    root = stances.get("default")
    if root is None:
        parse_block(toks, i + 1, {}, stances, "default", wildcard or "unarmed", None, path)
    else:
        # A child ACT (IntFour.act): its block's statements apply to every stance (with_tag ClassSpecific replace ...).
        body_end = len(toks) - 1 - toks[::-1].index("}")
        body = toks[i + 1:body_end]
        k = 0
        while k < len(body):
            if body[k] == "with_tag":
                tag, j = body[k + 1], k + 2
                variant = None
                if "::" in tag:
                    tag, variant = tag.split("::", 1)
                mods = []
                while body[j] != ";":
                    mods.append(body[j])
                    j += 1
                for s in stances.values():
                    apply_with_tag(s["keys"], tag, variant, mods)
                k = j + 1
            elif body[k] == "append_persistent":
                k += 2
            else:
                GAPS.append({"where": path, "reason": f"child ACT statement {body[k]} not understood"})
                k += 1
    return stances


ENTRY_MODS = {"weight", "speed", "attack_time", "min_speed", "max_speed", "min_duration", "max_duration",
              "max_slow_time", "variation"}


def pool_entries(pool, wildcard):
    """An animation string's entries, `*` replaced by the stance wildcard (ac.pool_of, plus visual_variants dropped:
    they are the moving clips' looks, timed by the main entry; item_animation_* dropped: the weapon's own animation played
    beside the character's). A modifier may end in a // comment."""
    out = []
    pool = re.sub(r"//[^\r\n]*", "", pool)
    for e in ac.pool_of(pool.replace("*", wildcard)):
        other = [o for o in e.pop("other", []) if not o.startswith(("visual_variants", "item_animation_"))]
        if other:
            e["other"] = other
        out.append(e)
    return out


# ---- .atl / .amd ----------------------------------------------------------------------------------------------------

_atl = {}


def atl(path):
    """{animation name: {"of", "begin", "end", "inherit", "events"}} and the rig .amd of a timeline and its extends chain."""
    if path in _atl:
        return _atl[path]
    ac.fetch([path])
    text = ac.read_text(path)
    if text is None:
        _atl[path] = None
        return None
    try:
        d = json.loads(re.sub(r',(\s*[}\]])', r'\1', text))   # the files allow a trailing comma
    except ValueError:
        _atl[path] = None
        GAPS.append({"where": path, "reason": "unreadable timeline"})
        return None
    anims, amd = {}, d.get("metadata")
    if d.get("extends"):
        parent = atl(d["extends"])
        if parent:
            anims.update(parent[0])
            amd = amd or parent[1]
    for a in d.get("animations", []):
        v = a.get("view") or {}
        anims[a["name"]] = {"of": v.get("of"), "begin": v.get("begin"), "end": v.get("end"),
                            "exclude": v.get("exclude") or [],
                            "inherit": v.get("inherit_animation_events") or [], "events": a.get("events") or []}
    _atl[path] = (anims, amd)
    return _atl[path]


_amd = {}


def amd_clips(amd):
    if amd not in _amd:
        _amd[amd] = ac.amd_clips(amd)
    return _amd[amd]


_travel = {}


def amd_travel(amd):
    """{clip: [world units, ...]} of a rig .amd: the root motion line after a clip's events ("<count> <distance> ...", the
    distance covered by each of the evenly spaced frames)."""
    if amd not in _travel:
        lines = [l.strip() for l in (ac.read_text(amd) or "").replace("\r", "").split("\n")]
        out = _travel[amd] = {}
        for i, l in enumerate(lines):
            m = re.fullmatch(r'"([^"]+)"', l)
            if not m or i + 3 >= len(lines) or lines[i + 1] not in ("once", "loop", "loopnoint") or not lines[i + 3].isdigit():
                continue
            at = i + 4 + 3 * int(lines[i + 3])
            frames = lines[at].split() if at < len(lines) else []
            if len(frames) > 2 and frames[0].isdigit() and int(frames[0]) == len(frames) - 1:
                out[m.group(1)] = [float(x) for x in frames[1:]]
    return _travel[amd]


CELL = 250 / 23   # world units


def travel_of(anims, amd, clip):
    """The "travel" of a clip that plays its rig clip whole (None when it carries the character less than a cell)."""
    def curve(name):
        a = anims.get(name)
        if a is None or a["begin"] is not None or a["end"] is not None:
            return None
        frames = amd_travel(amd).get(a["of"] or name)
        if not frames or abs(frames[-1]) < CELL:
            return None
        def at(share):
            x = share * (len(frames) - 1)
            i = min(int(x), len(frames) - 2)
            return round(frames[i] + (frames[i + 1] - frames[i]) * (x - i), 1)
        return [at(k / 20) for k in range(21)]
    found = {key: c for key, name in (("still", clip), ("step", clip + "_step"), ("moving", clip + "_moving")) if (c := curve(name))}
    return found if "still" in found else None


def events_of(anims, name, depth=0, deletes=True):
    """The events of a timeline animation, at times relative to its own start. First those of the animation it is a view
    of (lightning_arrow_bow_01 of attack_bow_01_additive, whose contact is the arrow's release): without the event types
    the view excludes, moved back by the view's `begin` (milliseconds) and cut to the view. Then the inherited animations'
    in order and its own, which are relative to the view already, replacing by id; an own {"id", "delete": true} removes
    the event."""
    a = anims.get(name)
    if a is None or depth > 16:
        return None
    merged, order = {}, []

    def add(e):
        key = e.get("id", id(e))
        if key not in merged:
            order.append(key)
        merged[key] = {**merged.get(key, {}), **e}

    def number(v):
        return isinstance(v, (int, float)) and not isinstance(v, bool)

    if a["of"] and a["of"] != name:
        begin = float(a["begin"] or 0) / 1000
        length = float(a["end"]) / 1000 - begin if a["end"] is not None else None
        for e in events_of(anims, a["of"], depth + 1, deletes) or []:
            if e.get("type") in a["exclude"]:
                continue
            e = dict(e)
            if number(e.get("time")):
                last = e["end_time"] if number(e.get("end_time")) else e["time"]
                if last < begin or length is not None and e["time"] - begin >= length:
                    continue
                e["time"] = max(0.0, e["time"] - begin)
                if number(e.get("end_time")):
                    e["end_time"] -= begin
            add(e)
    for parent in a["inherit"]:
        for e in events_of(anims, parent, depth + 1, deletes) or []:
            add(e)
    for e in a["events"]:
        if deletes or not e.get("delete"):
            add(e)
    return [merged[k] for k in order if not merged[k].get("delete")]


def clip_timing(timeline, clip):
    """{"length", "contact"} of a clip in a timeline, or a gap reason."""
    t = atl(timeline)
    if t is None:
        return None, f"timeline {timeline} missing"
    anims, amd = t
    a = anims.get(clip)
    if a is None:
        return None, f"clip {clip} not in {timeline}"
    if not amd:
        return None, f"{timeline} names no rig"
    rig = amd_clips(amd)
    if rig is None:
        return None, f"rig {amd} unreadable"
    source = a["of"] or clip
    if source not in rig:
        return None, f"view {clip} of {source}, not in {amd}"
    length = rig[source][0]
    begin = int(round(float(a["begin"]))) if a["begin"] is not None else 0
    end = int(round(float(a["end"]))) if a["end"] is not None else length
    events = events_of(anims, clip) or []
    if not any(e.get("name") == "contact" for e in events):
        # A few views delete the contact they inherit and name no other: its time is still the best known for the hit.
        kept = events_of(anims, clip, deletes=False) or []
        events += [e for e in kept if e.get("name") == "contact"]
    contact = sorted({int(round(float(e["time"]) * 1000)) for e in events
                     if e.get("name") == "contact" and isinstance(e.get("time"), (int, float))})
    # The lock_cancelling windows (LockCancellingEventType, name hash 0xb566): the action's "may it be cancelled now"
    # (vtable +0x290, base 0x141986ba0) is false from an event's time to its end_time (the event's vtable +0x48), and
    # "past the lock" (+0x2a0, 0x141986e80 with +0x2a8 0x141986ef0) is the clip time from the last one's start.
    lock = sorted([int(round(float(e["time"]) * 1000)), int(round(float(e["end_time"]) * 1000))]
                  for e in events if e.get("name") == "lock_cancelling"
                  and isinstance(e.get("time"), (int, float)) and isinstance(e.get("end_time"), (int, float)))
    for e in events:
        if e.get("name") == "lock_cancelling" and not isinstance(e.get("end_time"), (int, float)):
            GAPS.append({"where": f"{timeline}|{clip}", "reason": "a lock_cancelling event without an end_time"})
    # Where the contact is (model space, world units): the StandardEventType's "position", which the client's projectile
    # contact (0x141b193e3) reads as the event's +0x48 vector, turns by the caster's facing and adds to its cell centre
    # when the skill has projectile_uses_contact_position (0x141b19860 → 0x141b19bd0). The first timed contact's.
    first = min((e for e in events if e.get("name") == "contact" and isinstance(e.get("time"), (int, float))),
                key=lambda e: float(e["time"]), default=None)
    at = first.get("position") if first is not None else None
    contact_at = [float(v) for v in at] if isinstance(at, list) and len(at) == 3 else None
    travel = travel_of(anims, amd, clip)
    return {"length": end - begin, **({"contact": contact} if contact else {}), **({"lock": lock} if lock else {}),
            **({"contactAt": contact_at} if contact_at is not None else {}), **({"travel": travel} if travel else {})}, None


# ---- main ---------------------------------------------------------------------------------------------------------

def main():
    animation = dat.table("Animation")
    effects = dat.table("GrantedEffects")
    stance_rows = dat.table("ItemStances")
    characters = dat.table("Characters")
    out = {"build": BUILD,
           "animations": {r["Id"]: [i, bool(r["_5"])] for i, r in enumerate(animation)},
           "effects": {}, "stances": [[r["Id"], bool(r["_1"]), r["_2"]] for r in stance_rows],
           "classes": {c["Id"]: c["ACTFile"] for c in characters if c["ACTFile"]},
           "characters": {}, "stanceParents": {}, "chains": [], "clips": {}, "gaps": GAPS}
    chain_index = {}
    wanted = {"Melee"}
    for e in effects:
        if e["Animation"] is not None and ("Player" in e["Id"] or e["Id"] in ("MeleeUnarmedPlayer",)):
            out["effects"][e["Id"]] = animation[e["Animation"]]["Id"]
            wanted.add(animation[e["Animation"]]["Id"])
    acts = sorted({c["ACTFile"] for c in characters if c["ACTFile"]})
    parsed = {act: read_act(act) for act in acts}
    # Fetch every timeline the wanted keys name, their extends chains and rigs, one steamdump run per level.
    timelines = {p.timeline for st in parsed.values() for s in st.values() for k in wanted
                 for p in s["keys"].get(k) or [] if p.timeline}

    def children(path, text):
        if not path.endswith(".atl"):
            return []
        try:
            d = json.loads(re.sub(r',(\s*[}\]])', r'\1', text))
        except ValueError:
            return []
        return [x for x in (d.get("extends"), d.get("metadata")) if x]
    ac.prefetch(timelines, children)
    for act in acts:
        stances = parsed[act]
        table, parents = {}, {}
        for name, s in stances.items():
            if name.endswith("Town"):
                continue
            parents[name] = s["parent"]
            keys = {}
            for k in wanted:
                parts = s["keys"].get(k)
                hops = 0
                while parts and len(parts) == 1 and parts[0].ref and hops < 8:   # "@Key": the same stance's key
                    parts = s["keys"].get(parts[0].ref)
                    hops += 1
                if not parts:
                    continue
                chain = []
                for p in parts:
                    if p.pool is None:
                        GAPS.append({"where": f"{act} {name} {k}", "reason": "a chain part refers to another key"})
                        chain = None
                        break
                    entries = pool_entries(p.pool, s["wildcard"])
                    for e in entries:
                        if p.hand:
                            e["hand"] = p.hand
                        if p.timeline:
                            clip = e["clip"]
                            ckey = e["clip"] = f"{p.timeline}|{clip}"
                            if ckey not in out["clips"]:
                                timing, gap = clip_timing(p.timeline, clip)
                                if timing:
                                    out["clips"][ckey] = timing
                                else:
                                    out["clips"][ckey] = None
                                    GAPS.append({"where": f"{act} {name} {k}", "reason": gap})
                    chain.append(entries)
                if chain:   # chains are shared: most stances and the class ACTs repeat them
                    text = json.dumps(chain, sort_keys=True)
                    if text not in chain_index:
                        chain_index[text] = len(out["chains"])
                        out["chains"].append(chain)
                    keys[k] = chain_index[text]
            table[name] = keys
        out["characters"][act] = table
        out["stanceParents"][act] = parents
        print(f"{act}: {len(table)} stances", file=sys.stderr)
    out["clips"] = {k: v for k, v in out["clips"].items() if v}
    unique = {json.dumps(g, sort_keys=True) for g in GAPS}
    out["gaps"] = [json.loads(g) for g in sorted(unique)]
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(out, f, separators=(",", ":"))
    timed = sum(1 for v in out["clips"].values() if v.get("contact"))
    print(f"{len(out['clips'])} clips ({timed} with a contact), {len(GAPS)} gaps -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
