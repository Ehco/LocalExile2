"""Where a PoE2 player action's time goes between the server and the client (Agents/docs/poe2-hit-latency.md).

    python scripts/re/poe2/hit_latency.py --gateway-log logs/gateway.log --client-log logs/combat-client.log
        [--recorder logs/combat-<run>]

--gateway-log: the Gateway's console log with Game_POE2_TRACE=1 ("C→S chunk", "=> 0x1c8 action", "=> 0x1cd hit"; local
HH:MM:SS.fff). --client-log: the --log of scripts/re/frida/poe2-hit-timing.js (net_action / hit_in: when the client
applied our 0x1c8 / 0x1cd, unix ms in "now"). --recorder: a Game_POE2_MEASURE_DIR run folder (its server/*.jsonl).

It prints
  1. the transit of our 0x1c8 / 0x1cd (Gateway write -> client apply), split by whether the message was an answer to a
     client message (sent mid-frame) or sent by the 33 ms beat's tick (sent just before the frame end);
  2. for the answers, the replay with the frame ended at once (Poe2FrameClock.Flush): each answer's own transit less
     its wait for the beat's frame end (the next beat seen in the log), the client's own update wait kept;
  3. with --recorder, how late the server ran its timed work (the recorder's due time t against its host clock): the
     wait for the beat's tick that InstanceSessionPoe2.DueTick removes for the player's work;
  4. with --recorder, per cast at a monster (cast_attempt with a target): whether the server's hits reached that
     monster, others only, or none.
"""
import argparse
import collections
import datetime
import glob
import json
import os
import re
import statistics
import sys

PLAYER = 0x1000
LINE = re.compile(r"^(\d\d:\d\d:\d\d\.\d{3}) \[gateway\] \S+ (.*)$")
OUT = re.compile(r"=> (0x[0-9a-f]+)(?: \S+ 0x([0-9a-f]+))?")
BEAT_MS = 33


def read_client(path):
    out = []
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            try:
                j = json.loads(line)
            except ValueError:
                continue
            p = j.get("payload") if isinstance(j, dict) else None
            if isinstance(p, dict) and "k" in p:
                out.append(p)
    return out


def read_gateway(path, day):
    """[(unix ms, 'in'|'out', id, obj)], each out tagged 'answer' or 'beat'."""
    def ms(hms):
        return datetime.datetime.combine(day, datetime.time.fromisoformat(hms)).timestamp() * 1000
    ev = []
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            m = LINE.match(line.rstrip())
            if not m:
                continue
            t, rest = ms(m.group(1)), m.group(2)
            if rest.startswith("C→S chunk "):
                ev.append({"t": t, "dir": "in", "id": int(rest.split()[2][:4], 16)})
            elif rest.startswith("=> "):
                o = OUT.match(rest)
                ev.append({"t": t, "dir": "out", "id": int(o.group(1), 16), "obj": int(o.group(2), 16) if o.group(2) else None})
    # An answer follows its client chunk in the same millisecond or the next, with nothing but answers in between.
    last_in, prev = None, None
    for e in ev:
        if e["dir"] == "in":
            last_in = e
        else:
            e["src"] = "answer" if last_in is not None and prev is not None and (prev["dir"] == "in" or prev.get("src") == "answer") \
                and e["t"] - last_in["t"] <= 1 else "beat"
        prev = e
    return ev


def stats(v):
    v = sorted(v)
    if not v:
        return "n 0"
    return (f"n {len(v):5}  median {statistics.median(v):6.1f}  mean {statistics.fmean(v):6.1f}  "
            f"p10 {v[len(v) // 10]:6.1f}  p90 {v[len(v) * 9 // 10]:6.1f}  max {v[-1]:6.1f} ms")


def transits(ev, client):
    """Per message: (msg id, attacker/object is player, source, gateway write ms, client apply ms)."""
    reads = {0x1c8: [p for p in client if p["k"] == "net_action"], 0x1cd: [p for p in client if p["k"] == "hit_in"]}
    key = {0x1c8: "msgObj", 0x1cd: "obj"}
    out = []
    for e in ev:
        if e["dir"] != "out" or e["id"] not in reads:
            continue
        cand = [p for p in reads[e["id"]] if p.get(key[e["id"]]) == e["obj"] and e["t"] - 1 <= p["now"] <= e["t"] + 200]
        if cand:
            out.append((e["id"], e["obj"] == PLAYER, e["src"], e["t"], cand[0]["now"]))
    return out


def next_beat(beats, t):
    """The first beat-sent message's time at or after t, within one beat (beats with nothing to send leave no line)."""
    import bisect
    i = bisect.bisect_left(beats, t)
    return beats[i] if i < len(beats) and beats[i] - t <= BEAT_MS + 1 else None


def recorder_rows(folder):
    for path in sorted(glob.glob(os.path.join(folder, "server", "*.jsonl"))):
        with open(path, encoding="utf-8") as f:
            yield path, [json.loads(line) for line in f]


def lateness(rows):
    offs = [r["host_tick"] / 1e7 - r["t"] for r in rows if r["kind"] == "input" and r["t"] is not None]
    if not offs:
        return None
    off = statistics.median(offs)
    late = collections.defaultdict(list)
    for r in rows:
        if r["t"] is not None and r["kind"] != "input":
            late[r["kind"]].append((r["host_tick"] / 1e7 - off - r["t"]) * 1000)
    return late


def target_audit(rows):
    by_action = collections.defaultdict(list)
    for r in rows:
        if r.get("action") is not None:
            by_action[r["action"]].append(r)
    out = collections.Counter()
    for rs in by_action.values():
        cast = next((r for r in rs if r["kind"] == "cast_attempt"), None)
        if cast is None or cast.get("target") is None:
            continue
        if not any(r["kind"] == "release" for r in rs):
            out["cut before its release"] += 1
            continue
        hits = {r["target"] for r in rs if r["kind"] == "hit"}
        out["hit the clicked monster" if cast["target"] in hits else "hit others only" if hits else "hit nothing"] += 1
    return out


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--gateway-log", required=True)
    ap.add_argument("--client-log", required=True)
    ap.add_argument("--recorder")
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(errors="replace")
    a = ap.parse_args(argv)
    client = read_client(a.client_log)
    first = next(p["now"] for p in client if "now" in p)
    ev = read_gateway(a.gateway_log, datetime.date.fromtimestamp(first / 1000))
    tr = transits(ev, client)

    print("1. Gateway write -> client apply (ms)")
    for mid in (0x1c8, 0x1cd):
        for player in (True, False):
            for src in ("answer", "beat"):
                v = [c - g for i, p, s, g, c in tr if i == mid and p == player and s == src]
                if v:
                    print(f"   0x{mid:03x} {'player' if player else 'others':6} {src:6}: {stats(v)}")

    beats = sorted({e["t"] for e in ev if e["dir"] == "out" and e["src"] == "beat"})
    before, after, waits = [], [], []
    for i, p, s, g, c in tr:
        if i != 0x1c8 or not p or s != "answer":
            continue
        nb = next_beat(beats, g)
        if nb is None or c < nb:   # read before the next beat seen: a beat with nothing to send ended its frame
            continue
        before.append(c - g)
        waits.append(nb - g)
        after.append(c - nb)
    print("\n2. The player's 0x1c8 answers, replayed with their frame ended at once")
    print(f"   wait for the beat's frame end: {stats(waits)}")
    print(f"   before (as logged):            {stats(before)}")
    print(f"   after (the client's own wait): {stats(after)}")

    if a.recorder:
        print("\n3. Timed work run after its due time (recorder t against its host clock, ms)")
        for path, rows in recorder_rows(a.recorder):
            late = lateness(rows)
            if not late:
                continue
            print(f"   {os.path.basename(path)[:8]}:")
            for kind in ("release", "spell_impact", "hit", "dot_tick", "monster_action"):
                if late.get(kind):
                    print(f"     {kind:14} {stats(late[kind])}")
        print("\n4. Casts at a monster: where the server's hits went")
        for path, rows in recorder_rows(a.recorder):
            audit = target_audit(rows)
            if audit:
                print(f"   {os.path.basename(path)[:8]}: {dict(audit)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
