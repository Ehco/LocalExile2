"""Writes data/poe2/animation-clips.json: the animation clips the client plays for the server's monsters, with what the
server needs to land their hits when the client's animations do (PORTING-POE2.md, "Hit timing from animation data").

    python scripts/re/poe2/animation_clips.py ["<install>/Bundles2"]      (or set POE2_BUNDLES)

Inputs: data/poe2/monster-varieties.json (monster_varieties.py; also -later.json when present), the Steam bundles
through steamdump (cached in Tools/re/out/poe2, as dat.py and monster_varieties.py do).

For every variety:
- its MonsterVarieties AOFiles (the client builds the object with one of them) and ACTFiles;
- slow_animations_go_to_idle: the .ot chain's `Actor { slow_animations_go_to_idle = ... }` (Actor resource +0x102,
  field registration 0x141e4ab50), first value child-first;
- action_attack_or_cast_time_uses_animation_length: the .ot chain's Stats (Monster.ot sets it to 1);
- "stance": MonsterVarieties `Stance`, when set: the ACT stance the client creates the monster in (the Mud Burrow's
  ranged Flesh Larva: "stance2", the only stance its SpellProjectile, static_spell_projectile_01, exists in);
- "acts": the ACT's top-level keys, with the keys of the variety's stance block over them (other stance blocks are
  skipped), as pools of entries {"clip", options...}. The options are the
  ACT modifiers the client's ACT parser 0x142934d90 reads: weight, speed, attack_time, min_speed, max_speed,
  min_duration, max_duration, max_slow_time, variation. A key written as `A then B` keeps its parts in "then"; `@Key` is
  resolved to that key's pool; a parent ACT's keys are inherited.

For every .ao a variety uses ("rigs"): its rig (.amd: the AnimationController metadata of the .ao chain) and, for each clip
an ACT pool names, its length (ms) and:
- "events": every named event in ms, the .amd's (unless an .ao sets exclude_metadata_events) and the .ao chain's
  AnimationController StandardEventType events (child first: a child's clip replaces its parent's);
- "trail": the MeleeTrailEventType [time, end_time] in ms (the visual swing trail);
- "slow": [slow_begin, slow_end] ms when the clip has both (SlowAnimationHandler 0x141b8d600 finds them);
- "patterns": the .ao chain's Melee section damage patterns of the clip (parser 0x141d47f60), as the client stores them:
  shape (Cone, Rectangle, Circle, Hourglass, Crescent), direction (Forward, Left, Right), rotation and angle (radians),
  length, width, x_axis_scale, offset, local_offset (world units), key_frames [[clip fraction, sweep progress], ...],
  increment_damage_stage.

"animations": Animation.dat by Id: [row, the row's second bool] (the Actor's slow clamp skips categories with it set:
0x141e6642f reads the row's +9).

A clip the data cannot resolve is listed in "gaps" with the reason; nothing is guessed.
"""
import json
import os
import re
import struct
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.dirname(HERE))
import dat  # noqa: E402

BUNDLES = sys.argv[1] if len(sys.argv) > 1 else dat.BUNDLES
dat.BUNDLES = BUNDLES
CACHE = dat.CACHE
OUT = os.environ.get("POE2_CLIPS_OUT", os.path.join(REPO, "data", "poe2", "animation-clips.json"))
VARIETY_FILES = [os.path.join(REPO, "data", "poe2", "monster-varieties.json"),
                 os.path.join(REPO, "data", "poe2", "monster-varieties-later.json")]
BUILD = "26744644"


def cached(path):
    return dat.cached(path)


def fetch(paths):
    """steamdump the files not cached yet; a file the bundles lack gets a .missing marker (monster_varieties.py's rule)."""
    todo = [p for p in sorted(set(paths)) if p and not os.path.exists(cached(p)) and not os.path.exists(cached(p) + ".missing")]
    import subprocess
    for i in range(0, len(todo), 300):
        cmd = ["dotnet", "run", "--project", os.path.join(HERE, "steamdump"), "-c", "Release", "--", BUNDLES, CACHE] + todo[i:i + 300]
        out = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace").stdout
        for line in out.splitlines():
            if line.endswith(": not found"):
                open(cached(line[:-len(": not found")]) + ".missing", "w").close()


def read_text(path):
    f = cached(path)
    if not os.path.exists(f):
        return None
    b = open(f, "rb").read()
    if b[:2] in (b"\xff\xfe", b"\xfe\xff"):
        return b.decode("utf-16")
    if len(b) > 3 and b[1] == 0 and b[3] == 0:
        return b.decode("utf-16-le")
    return b.decode("utf-8-sig", "replace")


def extends_of(text):
    names = []
    for m in re.finditer(r'^\s*extends\s+(.+)$', text or "", re.M):
        names += [n for n in re.findall(r'"([^"]+)"', m.group(1)) if n != "nothing"]
    return names


def block(text, name):
    """The body of the first top-level `name { ... }` block, quoted strings kept whole, or None."""
    m = re.search(r'^\s*' + re.escape(name) + r'\s*\{', text or "", re.M)
    if not m:
        return None
    i, depth, quote = m.end(), 1, None
    while i < len(text) and depth:
        c = text[i]
        if quote:
            if c == "\\":
                i += 1
            elif c == quote:
                quote = None
        elif text.startswith("//", i):
            i = text.find("\n", i)
            if i < 0:
                break
        elif c in "'\"":
            quote = c
        elif c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
        i += 1
    return text[m.end():i - 1] if depth == 0 else None


def json_list(body):
    m = re.search(r"\banimations\s*=\s*'(.*?)'", body or "", re.S)
    if not m:
        return []
    try:
        v = json.loads(m.group(1))
        return v if isinstance(v, list) else []
    except ValueError:
        return None


# ---- .ot: slow_animations_go_to_idle and the stats -------------------------------------------------------------------

def ot_chain(path):
    """The .ot files of a type, child first, each extends chain walked depth first (the client loads parents first, so
    the first value found child-first is the one in force)."""
    out, todo, seen = [], [path], set()
    while todo:
        p = todo.pop(0)
        if p in seen:
            continue
        seen.add(p)
        fetch([p + ".ot"])
        t = read_text(p + ".ot")
        if t is None:
            continue
        out.append(t)
        todo = extends_of(t) + todo
    return out


def ot_bool(chain, section, key):
    for t in chain:
        body = block(t, section)
        if body and (m := re.search(r'\b' + re.escape(key) + r'\s*=\s*(\w+)', body)):
            return m.group(1).lower() in ("true", "1")
    return None


def ot_stat(chain, stat):
    for t in chain:
        body = block(t, "Stats")
        if body and (m := re.search(r'^\s*' + re.escape(stat) + r'\s*=\s*(-?\d+)', body, re.M)):
            return int(m.group(1))
    return None


# ---- .act -------------------------------------------------------------------------------------------------------------

TOKENS = re.compile(r'//[^\n]*|/\*.*?\*/|"(?:\\.|[^"\\])*"|[A-Za-z_@][A-Za-z_0-9:@]*|-?\d+(?:\.\d+)?|[^\s]', re.S)
NUMERIC = {"weight", "speed", "attack_time", "min_speed", "max_speed", "min_duration", "max_duration", "max_slow_time",
           "variation"}


def tokens(text):
    return [m.group(0) for m in TOKENS.finditer(text or "") if not m.group(0).startswith(("//", "/*"))]


def pool_of(value):
    """The entries of an ACT animation string: "a:weight=2, b" -> [{"clip": "a", "weight": 2}, {"clip": "b"}]; unknown
    modifiers are kept as text under "other"."""
    entries = []
    for part in value.split(","):
        part = part.strip()
        if not part:
            continue
        name, *mods = [p.strip() for p in part.split(":")]
        e = {"clip": name}
        for mod in mods:
            key, _, v = [x.strip() for x in mod.partition("=")]
            if key in NUMERIC:
                try:
                    e[key] = float(v) if "." in v else int(v)
                except ValueError:
                    e.setdefault("other", []).append(mod)
            else:
                e.setdefault("other", []).append(mod)
        entries.append(e)
    return entries


def act_statement(toks, i, keys):
    """Reads the `Key = value;` statement at toks[i] into keys; returns the index after it."""
    t = toks[i]
    end = i + 2
    while end < len(toks) and toks[end] != ";":
        end += 1
    expr = toks[i + 2:end]
    entry = {}
    parts, cur = [], []
    for x in expr:
        if x == "then":
            parts.append(cur)
            cur = []
        else:
            cur.append(x)
    parts.append(cur)
    pools = []
    for p in parts:
        q = [x for x in p if x.startswith('"')]
        if q:
            v = q[0][1:-1]
            if v.startswith("@"):
                entry["ref"] = v[1:]
                pools.append([])
            elif v == "delete":
                pools.append(None)
            else:
                pools.append(pool_of(v))
        elif p and p[0].startswith("@"):
            entry["ref"] = p[0][1:]
            pools.append([])
    if pools and pools[0] is None:
        keys.pop(t, None)
    elif pools:
        entry["pool"] = pools[0]
        if len(pools) > 1:
            entry["then"] = [p for p in pools[1:] if p]
        keys[t] = entry
    return end + 1


def act_block(toks, i, keys, stance=None, stance_keys=None):
    """Reads the statements of the block whose body starts at toks[i] (after its "{") into keys, up to its "}"; returns
    the index after it. A nested `stance Name ["wildcard"] { ... }` block is read into stance_keys when Name is the
    stance asked for (its keys apply in that stance only, over the ones outside it); any other nested block is skipped."""
    while i < len(toks):
        t = toks[i]
        if t == "}":
            return i + 1
        if t == "{":
            j = i - 1
            if j >= 0 and toks[j].startswith('"'):
                j -= 1
            name = toks[j] if j >= 1 and toks[j - 1] == "stance" else None
            if stance is not None and stance_keys is not None and name == stance:
                i = act_block(toks, i + 1, stance_keys)
                continue
            d = 1
            i += 1
            while i < len(toks) and d:
                d += (toks[i] == "{") - (toks[i] == "}")
                i += 1
            continue
        if re.fullmatch(r"[A-Za-z_][A-Za-z_0-9:]*", t) and i + 1 < len(toks) and toks[i + 1] == "=":
            i = act_statement(toks, i, keys)
            continue
        i += 1
    return i


def act_keys(path, seen=None, stance=None):
    """{key: {"pool": [...], "then": [[...], ...] (optional), "ref": "@Key" (optional)}} of an ACT's top-level
    statements, with its parent ACT's keys under it. With a stance (MonsterVarieties `Stance`, the one the client creates
    the monster in: the Flesh Larva's "stance2"), the keys of that `stance` block replace the top-level ones of the same
    name; other stance blocks are skipped. The ACT grammar (a stance block inherits the keys outside it) is the client's
    parser's (0x142937c90; PORTING-POE2.md "Hit timing from animation data", the player's ACTs)."""
    seen = seen or set()
    if path in seen:
        return {}
    seen.add(path)
    fetch([path])
    text = read_text(path)
    if text is None:
        return {}
    toks = tokens(text)
    keys = {}
    if (m := re.search(r'^\s*parent\s+"([^"]+)"', text, re.M)):
        keys.update(act_keys(m.group(1), seen, stance))
    # The animated_object's body: the first { after animated_object.
    try:
        start = toks.index("{")
    except ValueError:
        return keys
    stance_keys = {}
    act_block(toks, start + 1, keys, stance, stance_keys)
    keys.update(stance_keys)
    # @Key references, resolved against the same ACT (in a stance, against its keys over the others).
    for k, e in list(keys.items()):
        ref, hops = e.get("ref"), 0
        while ref and hops < 8:
            target = keys.get(ref)
            if not target:
                break
            e["pool"] = target.get("pool", [])
            if "then" in target:
                e["then"] = target["then"]
            ref = target.get("ref")
            hops += 1
    return keys


# ---- .ao / .amd ---------------------------------------------------------------------------------------------------------

def ao_chain(ao):
    """The .ao texts of the chain, child first (an .ao names its parents without the extension)."""
    out, todo, seen = [], [ao], set()
    while todo:
        p = todo.pop(0)
        if p in seen:
            continue
        seen.add(p)
        fetch([p])
        t = read_text(p)
        if t is None:
            continue
        out.append((p, t))
        todo = [e if e.endswith(".ao") else e + ".ao" for e in extends_of(t)] + todo
    return out


def amd_of(chain):
    for _, t in chain:
        body = block(t, "AnimationController")
        if body and (m := re.search(r'\bmetadata\s*=\s*"([^"]+)"', body)):
            return m.group(1)
    return None


def amd_clips(amd):
    """{clip: (length ms, [(event, ms), ...])} of a rig .amd (version 5 text: a count line, then per clip "<name>" /
    once|loop|loopnoint / <length ms> / <event count> / per event "<name>" / <ms> / "<x y z>", then two lines)."""
    fetch([amd])
    text = read_text(amd)
    if text is None:
        return None
    lines = [l.strip() for l in text.replace("\r", "").split("\n")]
    out, i = {}, 0
    while i < len(lines):
        m = re.fullmatch(r'"([^"]+)"', lines[i])
        if m and i + 3 < len(lines) and lines[i + 1] in ("once", "loop", "loopnoint") and lines[i + 2].isdigit() \
                and lines[i + 3].isdigit():
            events, j = [], i + 4
            for _ in range(int(lines[i + 3])):
                if j + 2 >= len(lines):
                    break
                if lines[j + 1].lstrip("-").isdigit():
                    events.append((lines[j].strip('"'), int(lines[j + 1])))
                j += 3
            out[m.group(1)] = (int(lines[i + 2]), events)
            i = j
        else:
            i += 1
    if len(lines) < 2 or not lines[1].isdigit() or int(lines[1]) != len(out):
        return None
    return out


def rig(ao):
    """The clips of an .ao as the client ends up with them: {clip: {"length", "events", "trail", "slow", "patterns"}},
    the rig .amd, and notes."""
    chain = ao_chain(ao)
    amd = amd_of(chain)
    notes = []
    if not amd:
        return None, None, ["no AnimationController metadata in the .ao chain"]
    base = amd_clips(amd)
    if base is None:
        return None, amd, [f"{amd}: unreadable or missing"]
    exclude = any(re.search(r'\bexclude_metadata_events\s*=\s*true\b', block(t, "AnimationController") or "") for _, t in chain)
    controller, melee, views = {}, {}, {}
    for path, t in chain:
        listed = json_list(block(t, "AnimationController"))
        if listed is None:
            notes.append(f"{path}: unreadable AnimationController animations")
            listed = []
        for c in listed:
            if isinstance(c, dict) and c.get("name"):
                controller.setdefault(c["name"], c)
                if isinstance(c.get("view"), dict):
                    views.setdefault(c["name"], c["view"])
        mlist = json_list(block(t, "Melee"))
        for c in mlist or []:
            if isinstance(c, dict) and c.get("name"):
                melee.setdefault(c["name"], c.get("melee_data") or {})
    clips = {}
    for name in set(base) | set(views):
        if name in views:
            v = views[name]
            src = v.get("of")
            if src not in base:
                notes.append(f"view {name} of unknown clip {src}")
                continue
            length = base[src][0]
            begin = int(round(float(v.get("begin", 0)) * 1000))
            end = int(round(float(v["end"]) * 1000)) if "end" in v else length
            clip_len, amd_events = end - begin, [(e, t - begin) for e, t in base[src][1] if begin <= t < end]
        else:
            clip_len, amd_events = base[name]
        events = {} if exclude else {}
        if not exclude:
            for e, t in amd_events:
                events.setdefault(e, []).append(t)
        trail, slow = None, None
        for e in (controller.get(name) or {}).get("events") or []:
            if not isinstance(e, dict) or not isinstance(e.get("time"), (int, float)):
                continue
            ms = int(round(e["time"] * 1000))
            if e.get("type") == "StandardEventType" and e.get("name"):
                events.setdefault(e["name"], []).append(ms)
            elif e.get("type") == "MeleeTrailEventType" and trail is None and isinstance(e.get("end_time"), (int, float)):
                trail = [ms, int(round(e["end_time"] * 1000))]
        for k in events:
            events[k].sort()
        if "slow_begin" in events and "slow_end" in events:
            slow = [events["slow_begin"][0], events["slow_end"][0]]
        patterns = []
        for p in (melee.get(name) or {}).get("damage_patterns") or []:
            keys = [[float(a), float(b)] for a, b in (p.get("key_frames") or []) if isinstance(a, (int, float))]
            patterns.append({
                "shape": p.get("shape"), "direction": p.get("direction", "Forward"),
                "rotation": float(p.get("rotation", 0)), "angle": float(p.get("angle", 0)),
                "length": float(p.get("length", 0)), "width": float(p.get("width", 0)),
                "xScale": float(p.get("x_axis_scale", 1)),
                "offset": [float(x) for x in p.get("offset", [0, 0])],
                "localOffset": [float(x) for x in p.get("local_offset", [0, 0])],
                "keys": keys, **({"stage": True} if p.get("increment_damage_stage") else {})})
        clips[name] = {"length": clip_len, **({"events": events} if events else {}), **({"trail": trail} if trail else {}),
                       **({"slow": slow} if slow else {}), **({"patterns": patterns} if patterns else {})}
    return clips, amd, notes


# ---- main -------------------------------------------------------------------------------------------------------------

def prefetch(roots, children):
    """Fetches a tree of files level by level, one steamdump run per level (a run per file took ~5 s)."""
    level, seen = set(roots), set()
    while level:
        fetch(level)
        seen |= level
        nxt = set()
        for p in level:
            if (t := read_text(p)) is not None:
                nxt |= set(children(p, t))
        level = nxt - seen


def main():
    varieties = []
    for f in VARIETY_FILES:
        if os.path.exists(f):
            varieties += [v["id"] for v in json.load(open(f, encoding="utf-8"))]
    varieties = sorted(set(varieties))
    table = {r["Id"]: r for r in dat.table("MonsterVarieties")}
    rows = [table[v] for v in varieties if v in table]
    prefetch({r["BaseMonsterTypeIndex"] + ".ot" for r in rows}, lambda p, t: [e + ".ot" for e in extends_of(t)])
    prefetch({a for r in rows for a in r["ACTFiles"] or []},
             lambda p, t: re.findall(r'^\s*parent\s+"([^"]+)"', t, re.M))

    def ao_children(p, t):
        out = [e if e.endswith(".ao") else e + ".ao" for e in extends_of(t)]
        body = block(t, "AnimationController")
        if body and (m := re.search(r'\bmetadata\s*=\s*"([^"]+)"', body)):
            out.append(m.group(1))
        return out if p.endswith(".ao") else []
    prefetch({a for r in rows for a in r["AOFiles"] or []}, ao_children)
    types = dat.table("MonsterTypes") if False else None
    animation = dat.table("Animation")
    effects = dat.table("GrantedEffects")
    out = {"build": BUILD, "animations": {r["Id"]: [i, bool(r["_2"])] for i, r in enumerate(animation)},
           "rigs": {}, "varieties": {}, "gaps": []}
    rigs = {}
    for vid in varieties:
        row = table.get(vid)
        if row is None:
            out["gaps"].append({"variety": vid, "reason": "not a MonsterVarieties Id"})
            continue
        base = row["BaseMonsterTypeIndex"]
        chain = ot_chain(base)
        acts = {}
        stance = row.get("Stance") or None
        for act in row["ACTFiles"] or []:
            for k, e in act_keys(act, stance=stance).items():
                acts.setdefault(k, e)
        aos = list(row["AOFiles"] or [])
        wanted = {x["clip"] for e in acts.values() for p in [e.get("pool", [])] + e.get("then", []) for x in p}
        for ao in aos:
            if ao not in rigs:
                clips, amd, notes = rig(ao)
                rigs[ao] = {"amd": amd, "clips": clips or {}, "notes": notes, "wanted": set()}
            rigs[ao]["wanted"] |= wanted
        # The ACT key each GrantedEffects entry of the variety plays (its Animation row's Id): the server's 0x1c8 names the
        # skill, the client plays the key's pool (PORTING-POE2.md wave 45: UrchinSlingProjectile -> Snipe).
        skills = {str(e): animation[effects[e]["Animation"]]["Id"] for e in row["GrantedEffects"] or []
                  if effects[e]["Animation"] is not None}
        out["varieties"][vid] = {
            "aos": aos,
            **({"stance": stance} if stance else {}),
            "skills": skills,
            "slowToIdle": ot_bool(chain, "Actor", "slow_animations_go_to_idle"),
            "usesAnimationLength": ot_stat(chain, "action_attack_or_cast_time_uses_animation_length") == 1,
            "acts": acts,
        }
        print(f"{vid}: {len(acts)} keys, {len(aos)} ao", file=sys.stderr)
    for ao, r in rigs.items():
        keep = {k: v for k, v in r["clips"].items() if k in r["wanted"]}
        missing = sorted(r["wanted"] - set(r["clips"]))
        out["rigs"][ao] = {"amd": r["amd"], "clips": keep, **({"missing": missing} if missing else {}),
                           **({"notes": r["notes"]} if r["notes"] else {})}
    # Coverage of the melee key.
    melee_total = melee_pattern = melee_contact = 0
    for vid, v in out["varieties"].items():
        pool = (v["acts"].get("Melee") or {}).get("pool") or []
        if not pool:
            continue
        melee_total += 1
        ok_p = ok_c = True
        for ao in v["aos"]:
            clips = out["rigs"].get(ao, {}).get("clips", {})
            for e in pool:
                c = clips.get(e["clip"]) or {}
                ok_p &= any(p.get("shape") == "Circle" and p.get("direction") in ("Left", "Right") for p in c.get("patterns", []))
                ok_c &= bool((c.get("events") or {}).get("contact"))
        melee_pattern += ok_p
        melee_contact += ok_c
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(out, f, separators=(",", ":"))
    clips = sum(len(r["clips"]) for r in out["rigs"].values())
    print(f"{len(out['varieties'])} varieties, {len(out['rigs'])} rigs, {clips} clips -> {OUT}", file=sys.stderr)
    print(f"Melee: {melee_total} varieties; every clip a Circle Left/Right sweep: {melee_pattern}; every clip a contact "
          f"event: {melee_contact}", file=sys.stderr)


if __name__ == "__main__":
    main()
