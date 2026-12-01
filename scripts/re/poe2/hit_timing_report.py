"""When each attack's hit really plays in the PoE2 client against when our server's hit (S→C 0x1cd) plays.

    python scripts/re/poe2/hit_timing_report.py <hit-timing.log> [--gateway-log logs/gateway.log] [--csv out.csv]
        [--contact contact,melee_trail] [--dat-cache DIR]

<hit-timing.log> is the --log of scripts/re/frida/poe2-hit-timing.js (HANDOFF-POE2.md, "Hit timing"). Each action the
client starts (StartAction) is paired, by the action's own pointer, with
  - the client's contact: the first animation event fired while that action is current whose name is one of --contact
    (default: contact, then melee_trail, then the other gameplay names in CONTACT_NAMES), on the action's actor;
  - our hit: the first ProcessDamagePackageInternal of that attacker for that action (the hit's own action pointer,
    else the first hit of that attacker before its next action), i.e. when the client plays our 0x1cd.
Both are measured in ms after the action began (StartAction when it became current at once, else the first moment it
is seen current), on the client's one clock (QueryPerformanceCounter). The delta is hit − contact: positive means our
hit plays after the client's own contact frame.

With --gateway-log (the Gateway's console log, Game_POE2_TRACE=1) it also reads "=> 0x1c8 action <obj> <hex>" and
"=> 0x1cd hit <attacker> <hex>" (local HH:MM:SS.fff) and "monster-trace <unix ms> spawn <id> <x>,<y> <variety>" (the
monsters' names), and adds the server's own hit offset (its 0x1cd after its 0x1c8 of that object and skill) and the
transit (the client reading the 0x1c8 − the Gateway writing it, wall clocks of one machine).

It prints one table per direction (monsters hitting the player, the player hitting monsters), one row per (attacker
type, skill, animation), and with --csv writes that summary and <csv stem>-actions.csv with one row per action.
"""
import argparse
import csv
import datetime
import json
import os
import re
import statistics
import sys
from collections import defaultdict

# Gameplay event names, in the order one is taken as the contact when an action fires several (PORTING-POE2.md wave 46
# lists the same names for the bosses' landing). Footsteps, facing, moves and sounds are never a contact.
CONTACT_NAMES = ["contact", "melee_trail", "slam", "target", "fire", "projectile", "proj", "impact", "cast", "explode",
                 "release", "swing", "slash", "stomp", "damage", "hit_ground"]
GATEWAY_LINE = re.compile(r"^(\d\d:\d\d:\d\d\.\d{3}) .*?=> 0x1c8 action 0x([0-9a-f]+) ([0-9A-F]+)\s*$")
GATEWAY_HIT = re.compile(r"^(\d\d:\d\d:\d\d\.\d{3}) .*?=> 0x1cd hit 0x([0-9a-f]+) ([0-9A-F]+)\s*$")
GATEWAY_SPAWN = re.compile(r"monster-trace (\d+) spawn (\d+) (-?\d+),(-?\d+) (\S+)")
WINDOW_US = 5_000_000   # an action's own hit or contact comes within 5 s of its start


# ---------------------------------------------------------------------------------------------------------------- input

def read_client(path):
    """The payloads of the Frida log, in order."""
    records = []
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            try:
                msg = json.loads(line)
            except ValueError:
                continue
            p = msg.get("payload") if isinstance(msg, dict) else None
            if isinstance(p, dict) and "k" in p:
                records.append(p)
    return records


def compact_int(b, i):
    """The client's compact signed int (InstanceProtocol.CompactInt)."""
    v = b[i]
    if v < 0x80:
        return (v - 0x80 if v >= 0x40 else v), i + 1
    if v < 0xc0:
        x = ((v & 0x3f) << 8) | b[i + 1]
        return (x - 0x4000 if x >= 0x2000 else x), i + 2
    x = ((v & 0x1f) << 16) | (b[i + 1] << 8) | b[i + 2]
    return (x - 0x200000 if x >= 0x100000 else x), i + 3


def compact_uint(b, i):
    """The client's compact unsigned int (0x1408746f0; InstanceSkillsPoe2.CompactUInt)."""
    v = b[i]
    if v < 0x80:
        return v, i + 1
    if v < 0xc0:
        return ((v & 0x3f) << 8) | b[i + 1], i + 2
    if v < 0xe0:
        return ((v & 0x1f) << 16) | (b[i + 1] << 8) | b[i + 2], i + 3
    if v < 0xf0:
        return ((v & 0x0f) << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3], i + 4
    return int.from_bytes(b[i + 1:i + 5], "big"), i + 5


def parse_action_body(hexbody):
    """0x1c8 after the object header: u16 flags (0x80: u32 target), 4 compact ints, u32 skill, u16 sequence, u8."""
    b = bytes.fromhex(hexbody)
    flags = int.from_bytes(b[0:2], "big")
    i = 2
    target = None
    if flags & 0x80:
        target = int.from_bytes(b[i:i + 4], "big")
        i += 4
    for _ in range(4):
        _, i = compact_int(b, i)
    skill = int.from_bytes(b[i:i + 4], "big")
    seq = int.from_bytes(b[i + 4:i + 6], "big")
    return {"flags": flags, "target": target, "skill": skill, "seq": seq}


def parse_hit_body(hexbody):
    """0x1cd after the object header: u16 flags, u8 kind (0x10: u16 sequence, 0x20: u8 detach index, 0x40: u8,
    0x80: u32, 0x02: u8 miss follow, reader 0x1419a3de0), compact target, ..."""
    b = bytes.fromhex(hexbody)
    flags = int.from_bytes(b[0:2], "big")
    kind = b[2]
    i = 3
    seq = None
    detached = None
    if kind & 0x10:
        seq = int.from_bytes(b[i:i + 2], "big")
        i += 2
    if kind & 0x20:
        detached = b[i]
        i += 1
    if kind & 0x40:
        i += 1
    if kind & 0x80:
        i += 4
    if kind & 0x02:
        i += 1
    target, i = compact_uint(b, i)
    return {"flags": flags, "kind": kind, "seq": seq, "detached": detached, "target": target}


def read_gateway(path, day):
    """(actions, hits, spawn names) of the Gateway log; times in unix ms on the given local date."""
    def ms(hms):
        return datetime.datetime.combine(day, datetime.time.fromisoformat(hms)).timestamp() * 1000
    actions, hits, names = [], [], {}
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            line = line.rstrip()
            if (m := GATEWAY_LINE.match(line)):
                try:
                    body = parse_action_body(m.group(3))
                except (IndexError, ValueError):
                    continue
                actions.append(dict(body, now=ms(m.group(1)), obj=int(m.group(2), 16)))
            elif (m := GATEWAY_HIT.match(line)):
                try:
                    body = parse_hit_body(m.group(3))
                except (IndexError, ValueError):
                    continue
                hits.append(dict(body, now=ms(m.group(1)), obj=int(m.group(2), 16)))
            elif (m := GATEWAY_SPAWN.search(line)):
                names[int(m.group(2))] = m.group(5)
    return actions, hits, names


def animation_names(dat_cache):
    """Animation.datc64 row → Id, from dat.py's cache (None when it is not there: no download is started)."""
    here = os.path.dirname(os.path.abspath(__file__))
    sys.path.insert(0, here)
    try:
        import dat
    except ImportError:
        return {}
    if dat_cache:
        dat.CACHE = dat_cache
        repo = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(dat_cache.rstrip("\\/")))))
        schema = os.path.join(repo, "data", "schema", "schema.min.json")
        if not os.path.exists(dat.SCHEMA) and os.path.exists(schema):
            dat.SCHEMA = schema
    if not os.path.exists(dat.cached("Data/Balance/Animation.datc64")):
        return {}
    try:
        return {i: r["Id"] for i, r in enumerate(dat.table("Animation"))}
    except SystemExit:
        return {}


# ------------------------------------------------------------------------------------------------------------- pairing

def ptr(a):
    return a.get("ptr") if isinstance(a, dict) else None


def contact_of(events, wanted):
    """The contact among an action's events: the first, in time, of the most wanted name present."""
    for name in wanted:
        hit = [e for e in events if e.get("name") == name]
        if hit:
            return hit[0]
    return None


def pair(records, wanted):
    """One dict per accepted action start, with its client contact and our hit (client clock, µs)."""
    by_obj = defaultdict(list)
    for r in records:
        if r.get("obj") is not None:
            by_obj[r["obj"]].append(r)
    actions = []
    for obj, rs in by_obj.items():
        rs.sort(key=lambda r: r["t"])
        starts = [r for r in rs if r["k"] == "start" and r.get("accepted") and ptr(r.get("action"))]
        for n, s in enumerate(starts):
            p = ptr(s["action"])
            end = starts[n + 1]["t"] if n + 1 < len(starts) else s["t"] + WINDOW_US
            end = min(end, s["t"] + WINDOW_US)
            # The action begins at StartAction when it became current there, else when it is first seen current.
            if s.get("current"):
                begin, how = s["t"], "start"
            else:
                seen = [r for r in rs if r["t"] >= s["t"] and ptr(r.get("current")) == p]
                if not seen:
                    continue    # queued and dropped before it ran
                begin, how = seen[0]["t"], "queued"
            mine = [r for r in rs if begin <= r["t"] < end + WINDOW_US and ptr(r.get("current")) == p]
            events = [r for r in mine if r["k"] == "event"]
            anims = [r for r in mine if r["k"] == "anim"]
            # Our hit: the hit for this very action, else the attacker's first hit with no action before its next one.
            hits = [r for r in rs if r["k"] == "hit" and r["t"] >= s["t"] and ptr(r.get("action")) == p]
            if not hits:
                hits = [r for r in rs if r["k"] == "hit" and s["t"] <= r["t"] < end and not ptr(r.get("action"))]
            arrive = [r for r in rs if r["k"] == "hit_in" and s["t"] <= r["t"] < end]
            c = contact_of(events, wanted)
            anim = anims[0] if anims else None
            a = s["action"]
            actions.append({
                "obj": obj, "type": s.get("type"), "source": s.get("source"), "action_id": a.get("id"),
                "skill": a.get("skill"), "seq": a.get("seq"), "begin": begin, "begin_how": how,
                "queued_ms": (begin - s["t"]) / 1000, "start_now": s.get("now"),
                "anim_row": anim["row"] if anim else (events[0]["anim"] if events else s.get("anim")),
                "anim_ms": (anim["t"] - begin) / 1000 if anim else None,
                "contact": c["name"] if c else None, "contact_ms": (c["t"] - begin) / 1000 if c else None,
                "contact_clip_s": c.get("clipTime") if c else None,
                "contact_anim": c.get("anim") if c else None,
                "hit_ms": (hits[0]["t"] - begin) / 1000 if hits else None,
                "hit_target": hits[0].get("target") if hits else None,
                "hit_in_ms": (arrive[0]["t"] - begin) / 1000 if arrive else None,
                "events": [(e.get("name"), round((e["t"] - begin) / 1000, 1)) for e in events],
            })
    actions.sort(key=lambda a: a["begin"])
    return actions


def add_gateway(actions, records, gw_actions, gw_hits):
    """The server's own hit offset and the transit of its 0x1c8, for the actions that came from the server."""
    nets = [r for r in records if r["k"] == "net_action"]
    for a in actions:
        if a["source"] != "net" or a["skill"] is None:
            continue
        skill = int(a["skill"], 16)
        # The client's read of the 0x1c8 that started it (same object, skill; the last one at or before the start).
        cands = [r for r in nets if r.get("obj") == a["obj"] and int(r["skill"], 16) == skill
                 and r["t"] <= a["begin"] and a["begin"] - r["t"] < WINDOW_US]
        if not cands:
            continue
        net = cands[-1]
        sent = [g for g in gw_actions if g["obj"] == a["obj"] and g["skill"] == skill and g["now"] <= net["now"] + 1]
        if not sent:
            continue
        g = sent[-1]
        a["transit_ms"] = net["now"] - g["now"]
        later = [g2 for g2 in gw_actions if g2["obj"] == a["obj"] and g2["now"] > g["now"]]
        until = later[0]["now"] if later else g["now"] + WINDOW_US / 1000
        h = [x for x in gw_hits if x["obj"] == a["obj"] and g["now"] <= x["now"] < until]
        if h:
            a["gw_hit_ms"] = h[0]["now"] - g["now"]


def requested_durations(actions, clips):
    """The duration the client asked for each player action with a `contact` (player-clips.json as `clips`): the clip
    is the one of the event's Animation key whose contact is at the event's clip time, played at rate length /
    duration (0x141e64eb9), so duration = contact s × length / clip time. One row per skill: the durations, mean
    [min..max], and the clip lengths matched. An action whose clip time matches clips of several lengths is left out."""
    keys = {}
    for key, (row, _) in clips.get("animations", {}).items():
        keys.setdefault(row, []).append(key)
    lengths = defaultdict(set)      # (key, contact ms) -> clip lengths
    for stances in clips.get("characters", {}).values():
        for table in stances.values():
            for key, chain in table.items():
                for part in clips["chains"][chain]:
                    for entry in part:
                        clip = clips["clips"].get(entry["clip"])
                        for c in (clip or {}).get("contact", []):
                            lengths[(key, c)].add(clip["length"])
    out = defaultdict(lambda: {"durations": [], "lengths": set()})
    mine = players(actions)
    for a in actions:
        if a["obj"] not in mine or a["contact"] != "contact" or not a["contact_clip_s"] or a["contact_ms"] is None:
            continue
        found = set().union(*(lengths.get((k, round(a["contact_clip_s"] * 1000)), set())
                              for k in keys.get(a["contact_anim"], [])))
        if len(found) != 1:
            continue
        length = found.pop()
        row = out[a["skill"]]
        row["durations"].append(a["contact_ms"] / 1000 * length / 1000 / a["contact_clip_s"])
        row["lengths"].add(length)
    return {skill: {"duration_s": stats(r["durations"]), "median_s": statistics.median(r["durations"]),
                    "clip_lengths_ms": sorted(r["lengths"])} for skill, r in out.items()}


# ------------------------------------------------------------------------------------------------------------- report

def stats(values):
    v = [x for x in values if x is not None]
    if not v:
        return None
    return {"n": len(v), "mean": statistics.fmean(v), "min": min(v), "max": max(v)}


def fmt(s):
    return "-" if s is None else f"{s['mean']:7.1f} [{s['min']:.0f}..{s['max']:.0f}]"


def type_name(a, names):
    if a["type"]:
        return a["type"].rsplit("/", 1)[-1] if a["type"].startswith("Metadata/Characters/") else a["type"][len("Metadata/"):]
    if a["obj"] in names:
        return names[a["obj"]]
    return f"obj 0x{a['obj']:x}"


def players(actions):
    """The local player's objects: a character's type path, or an object that started an action of its own (only the
    local player's client starts actions without the server's 0x1c8)."""
    return {a["obj"] for a in actions
            if (a["type"] or "").startswith("Metadata/Characters/") or a["source"] == "local"}


def summarise(actions, anim_names, names):
    groups = defaultdict(list)
    mine = players(actions)
    for a in actions:
        anim = anim_names.get(a["anim_row"], str(a["anim_row"])) if a["anim_row"] is not None else "?"
        key = ("player hits monsters" if a["obj"] in mine else "monsters hit the player",
               type_name(a, names), a["skill"] or a["action_id"], a["action_id"], anim, a["source"])
        groups[key].append(a)
    rows = []
    for key, acts in sorted(groups.items(), key=lambda kv: tuple(str(x) for x in kv[0])):
        # source: "net" started by our 0x1c8 (for the player: the Gateway's echo), "local" by the client itself.
        direction, typ, skill, action_id, anim, source = key
        both = [a["hit_ms"] - a["contact_ms"] for a in acts if a["hit_ms"] is not None and a["contact_ms"] is not None]
        rate = [a["contact_clip_s"] * 1000 / (a["contact_ms"] - a["anim_ms"]) for a in acts
                if a["contact_ms"] is not None and a["anim_ms"] is not None and a["contact_clip_s"]
                and a["contact_ms"] - a["anim_ms"] > 0]
        rows.append({
            "direction": direction, "attacker": typ, "skill": skill, "action": action_id, "animation": anim,
            "source": source, "count": len(acts),
            "contact": stats([a["contact_ms"] for a in acts]),
            "hit": stats([a["hit_ms"] for a in acts]),
            "delta": stats(both),
            "server_hit": stats([a.get("gw_hit_ms") for a in acts]),
            "transit": stats([a.get("transit_ms") for a in acts]),
            "rate": stats(rate),
            "contact_names": sorted({a["contact"] for a in acts if a["contact"]}),
            "event_names": sorted({n for a in acts for n, _ in a["events"] if n}),
        })
    return rows


def short(text, width=32):
    """The end of a long name (a type path's last part tells the monsters apart)."""
    return text if len(text) <= width else "..." + text[-(width - 3):]


def print_tables(rows, out=None):
    out = out or sys.stdout
    for direction in ("monsters hit the player", "player hits monsters"):
        mine = [r for r in rows if r["direction"] == direction]
        print(f"\n== {direction}: ms after the action began, mean [min..max]", file=out)
        if not mine:
            print("   (none)", file=out)
            continue
        print(f"{'attacker':32} {'skill':>11} {'anim':14} {'from':5} {'n':>3}  {'client contact':>20}  "
              f"{'our hit (client)':>20}  {'delta hit-contact':>20}  {'server 0x1cd':>20}  contact events", file=out)
        for r in mine:
            print(f"{short(r['attacker']):32} {str(r['skill']):>11} {r['animation'][:14]:14} {str(r['source']):5} {r['count']:>3}  "
                  f"{fmt(r['contact']):>20}  {fmt(r['hit']):>20}  {fmt(r['delta']):>20}  {fmt(r['server_hit']):>20}  "
                  f"{','.join(r['contact_names']) or '-'}", file=out)
        for r in mine:
            extra = []
            if r["rate"]:
                extra.append(f"playback rate at the contact {r['rate']['mean']:.3f} [{r['rate']['min']:.3f}..{r['rate']['max']:.3f}]")
            if r["transit"]:
                extra.append(f"0x1c8 transit {fmt(r['transit']).strip()} ms")
            extra.append(f"events: {', '.join(r['event_names']) or '-'}")
            print(f"   {short(r['attacker'])} {r['skill']}: " + "; ".join(extra), file=out)


def write_csv(path, rows, actions, anim_names, names):
    cols = ["direction", "attacker", "skill", "action", "animation", "source", "count"]
    measures = ["contact", "hit", "delta", "server_hit", "transit", "rate"]
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(cols + [f"{m}_{s}" for m in measures for s in ("n", "mean", "min", "max")]
                   + ["contact_names", "event_names"])
        for r in rows:
            w.writerow([r[c] for c in cols]
                       + [("" if r[m] is None else round(r[m][s], 3)) for m in measures for s in ("n", "mean", "min", "max")]
                       + [" ".join(r["contact_names"]), " ".join(r["event_names"])])
    stem, ext = os.path.splitext(path)
    detail = f"{stem}-actions{ext or '.csv'}"
    with open(detail, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        keys = ["obj", "attacker", "source", "skill", "action_id", "seq", "animation", "begin_how", "queued_ms", "anim_ms",
                "contact", "contact_ms", "contact_clip_s", "hit_in_ms", "hit_ms", "delta_ms", "gw_hit_ms", "transit_ms",
                "hit_target", "events"]
        w.writerow(keys)
        for a in actions:
            row = dict(a, attacker=type_name(a, names),
                       animation=anim_names.get(a["anim_row"], a["anim_row"]),
                       delta_ms=(a["hit_ms"] - a["contact_ms"]) if a["hit_ms"] is not None and a["contact_ms"] is not None else None,
                       obj=f"0x{a['obj']:x}", events=" ".join(f"{n}@{t}" for n, t in a["events"]))
            w.writerow(["" if row.get(k) is None else row.get(k) for k in keys])
    return detail


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("client_log", help="the --log of scripts/re/frida/poe2-hit-timing.js")
    ap.add_argument("--gateway-log", help="the Gateway's console log (Game_POE2_TRACE=1)")
    ap.add_argument("--csv", help="write the summary here and the actions to <stem>-actions.csv")
    ap.add_argument("--contact", help="event names taken as the contact, most wanted first (default: "
                                      + ",".join(CONTACT_NAMES) + ")")
    ap.add_argument("--player-clips", help="data/poe2/player-clips.json: also print the duration the client asked for "
                                           "each player skill (the record's cast time: virtual_base_spell_cast_time_ms)")
    ap.add_argument("--dat-cache", help="dat.py's cache folder, for the Animation.datc64 names (default: dat.py's own)")
    # A Windows console's code page has no arrows or ellipses: replace what it cannot show instead of failing.
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(errors="replace")
    args = ap.parse_args(argv)

    records = read_client(args.client_log)
    if not any(r["k"] == "start" for r in records):
        print(f"{args.client_log}: no action starts (attach before entering the area; see HANDOFF-POE2.md)", file=sys.stderr)
        return 1
    errors = [r for r in records if r["k"] == "error"]
    if errors:
        print(f"warning: {len(errors)} hook errors in the log, the first: {errors[0]}", file=sys.stderr)
    wanted = args.contact.split(",") if args.contact else CONTACT_NAMES
    actions = pair(records, wanted)
    names = {}
    if args.gateway_log:
        first = next(r["now"] for r in records if "now" in r)
        gw_actions, gw_hits, names = read_gateway(args.gateway_log, datetime.date.fromtimestamp(first / 1000))
        if not gw_hits:
            print(f"warning: no '=> 0x1cd hit' lines in {args.gateway_log} (a Gateway older than this tool logs a bare 0x1cd)",
                  file=sys.stderr)
        add_gateway(actions, records, gw_actions, gw_hits)
    anim_names = animation_names(args.dat_cache)
    rows = summarise(actions, anim_names, names)
    print(f"{len(actions)} actions; {sum(a['contact_ms'] is not None for a in actions)} with a client contact, "
          f"{sum(a['hit_ms'] is not None for a in actions)} with our hit")
    print_tables(rows)
    if args.player_clips:
        with open(args.player_clips, encoding="utf-8") as f:
            durations = requested_durations(actions, json.load(f))
        print("\n== the duration the client asked for the player's skills (s)")
        for skill, d in sorted(durations.items(), key=lambda kv: str(kv[0])):
            s = d["duration_s"]
            print(f"   {skill}: median {d['median_s']:.3f}, mean {s['mean']:.3f} [{s['min']:.3f}..{s['max']:.3f}] n {s['n']}"
                  f"  (clips {d['clip_lengths_ms']} ms)")
    if args.csv:
        detail = write_csv(args.csv, rows, actions, anim_names, names)
        print(f"\nwrote {args.csv} and {detail}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
