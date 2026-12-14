"""PoE2 monster tracker: records where the client has the server's monsters and compares that with the server's estimate
(PORTING-POE2.md, "Monster positions"). Reads the client's memory from outside the process, as track_player.py
(nothing is injected, hooked or written).

    python scripts/re/poe2/track_monsters.py record <out.jsonl> --gateway-log <gateway log> [--process PathOfExileSteam_le2.exe]
    python scripts/re/poe2/track_monsters.py compare <out.jsonl> <gateway log>

The Gateway must run with Game_POE2_TRACE=1: it then logs "monster-trace <unix ms> spawn <id> <x>,<y> <variety>" for each
monster of an area and "monster-trace <unix ms> move <id> <dx>,<dy> at <x>,<y> pos <x>,<y> to <x>,<y> speed <s> in <secs>"
for each move it sends (a stop is 0,0). `record` takes the spawns of the last area entered from that log (or
--spawn id:x,y), finds each monster's Positioned component in the client by its spawn cell (+0x444/+0x448, behind a
vtable of the client), prints its client walk speed fields (+0x550 base, +0x554 override, +0x558, +0x55c scale; speed
function 0x141dda660) and polls every 10 ms, writing {"id", "cand", "now" (unix ms), "cell"} on every change. Start it
while the monsters still stand on their spawn cells (the game paused with Esc stops the server's monsters too).
`compare` lines each recorded cell up with the server's estimate at that time and prints per monster the distance
(median, 90 %, max), and the client's speed while the server had it walking against the server's.
"""
import argparse
import json
import re
import statistics
import struct
import time

from track_player import (CELL_OFFSET, PIECE, PROCESS_QUERY_INFORMATION, PROCESS_VM_READ, find_process, k32, main_module,
                          private_regions, read)

TRACE = re.compile(r"monster-trace (\d+) (.*)$")
MOVE = re.compile(r"move (\d+) (-?\d+),(-?\d+) at (-?\d+),(-?\d+) pos ([-\d.]+),([-\d.]+) to (-?\d+),(-?\d+) speed ([\d.]+) in ([\d.]+)")
# Wave 85: a walking estimate pushed out of another body (no message sent), and a teleport onto the estimate.
PUSH = re.compile(r"push (\d+) pos ([-\d.]+),([-\d.]+) to (-?\d+),(-?\d+) in ([\d.]+)")
RESYNC = re.compile(r"resync (\d+) at (-?\d+),(-?\d+)")
SPEED_FIELDS = 0x550


def trace_lines(path):
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            m = TRACE.search(line.rstrip())
            if m:
                yield int(m.group(1)), m.group(2)


def last_spawns(path):
    """The spawns of the last area in the log: {object id: (x, y)}."""
    spawns, last = {}, None
    for now, text in trace_lines(path):
        if not text.startswith("spawn "):
            continue
        if last is None or now - last > 2000:
            spawns = {}
        last = now
        _, oid, cell = text.split()[:3]
        spawns[int(oid)] = tuple(int(v) for v in cell.split(","))
    return spawns


def search_all(process, module, cells):
    """One pass over the client's heaps: the addresses of every (x, y) pair of cells behind a client vtable."""
    base, size = module
    patterns = {struct.pack("<ii", *c): c for c in set(cells)}
    found = {c: [] for c in set(cells)}
    for region, length in private_regions(process):
        for off in range(0, length, PIECE):
            data = read(process, region + off, min(PIECE + 7, length - off))
            if not data:
                continue
            for pattern, cell in patterns.items():
                at = data.find(pattern)
                while at >= 0:
                    address = region + off + at
                    obj = address - CELL_OFFSET
                    head = read(process, obj, 8) if obj % 8 == 0 else None
                    if head and len(head) == 8 and base <= struct.unpack("<Q", head)[0] < base + size:
                        found[cell].append(address)
                    at = data.find(pattern, at + 1)
    return found


def record(args):
    spawns = last_spawns(args.gateway_log) if args.gateway_log else {}
    for s in args.spawn or []:
        oid, cell = s.split(":")
        spawns[int(oid)] = tuple(int(v) for v in cell.split(","))
    if not spawns:
        raise SystemExit("no spawns: run the Gateway with Game_POE2_TRACE=1, or give --spawn id:x,y")
    pid = find_process(args.process)
    process = k32.OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, False, pid)
    if not process:
        raise SystemExit("cannot open the client (run at the same privilege level as the client)")
    module, started = main_module(pid), time.time()
    found = search_all(process, module, spawns.values())
    candidates = []                                     # (object id, candidate address)
    for oid, cell in sorted(spawns.items()):
        for address in found[cell]:
            obj = address - CELL_OFFSET
            vtable = struct.unpack("<Q", read(process, obj, 8))[0] - module[0] + 0x140000000
            fields = read(process, obj + SPEED_FIELDS, 16)
            speed = struct.unpack("<4f", fields) if fields and len(fields) == 16 else None
            print(f"monster {oid} at {cell}: candidate {len(candidates)} vtable {vtable:x} speed fields {speed}", flush=True)
            candidates.append((oid, address))
    print(f"ready: {len(candidates)} candidates for {len(spawns)} monsters in {time.time() - started:.1f} s", flush=True)
    if not candidates:
        raise SystemExit("none found: were the monsters still on their spawn cells?")
    last = [None] * len(candidates)
    with open(args.out, "w", encoding="utf-8") as log:
        while True:
            now, alive = int(time.time() * 1000), False
            for k, (oid, address) in enumerate(candidates):
                data = read(process, address, 8)
                if not data or len(data) != 8:
                    continue
                alive = True
                cell = list(struct.unpack("<ii", data))
                if cell != last[k]:
                    last[k] = cell
                    log.write(json.dumps({"id": oid, "cand": k, "now": now, "cell": cell}) + "\n")
                    log.flush()
            if not alive:
                print("the client is gone", flush=True)
                return
            time.sleep(0.01)


class Estimate:
    """The server's estimate of one monster from its traced moves."""

    def __init__(self):
        self.moves = []                                 # (unix ms, pos x, pos y, to x, to y, seconds, walking)

    def at(self, now):
        best = None
        for m in self.moves:
            if m[0] > now:
                break
            best = m
        if best is None:
            return None, False
        t0, px, py, tx, ty, secs, walking = best
        share = 1 if secs <= 0 else min(1, (now - t0) / 1000 / secs)
        return (px + (tx - px) * share, py + (ty - py) * share), walking and share < 1


def compare(args):
    spawns = last_spawns(args.gateway_log)
    estimates = {oid: Estimate() for oid in spawns}
    speeds = {}
    for now, text in trace_lines(args.gateway_log):
        if (p := PUSH.match(text)) and int(p.group(1)) in estimates:
            px, py, tx, ty, secs = (float(p.group(i)) for i in (2, 3, 4, 5, 6))
            estimates[int(p.group(1))].moves.append((now, px, py, tx, ty, secs, True))
            continue
        if (r := RESYNC.match(text)) and int(r.group(1)) in estimates:
            x, y = float(r.group(2)), float(r.group(3))
            estimates[int(r.group(1))].moves.append((now, x, y, x, y, 0, False))
            continue
        m = MOVE.match(text)
        if not m or int(m.group(1)) not in estimates:
            continue
        oid, dx, dy = int(m.group(1)), int(m.group(2)), int(m.group(3))
        px, py, tx, ty, speed, secs = (float(m.group(i)) for i in (6, 7, 8, 9, 10, 11))
        estimates[oid].moves.append((now, px, py, tx, ty, secs, (dx, dy) != (0, 0)))
        speeds.setdefault(oid, []).append(speed)
    samples = {}
    with open(args.out, encoding="utf-8") as f:
        for line in f:
            s = json.loads(line)
            samples.setdefault((s["id"], s["cand"]), []).append((s["now"], tuple(s["cell"])))
    # The candidate of each monster that moved most is its Positioned component.
    chosen = {}
    for (oid, cand), rows in samples.items():
        if oid not in chosen or len(rows) > len(samples[(oid, chosen[oid])]):
            chosen[oid] = cand
    print("monster  samples  median  p90    max    client cells/s  server cells/s")
    for oid, cand in sorted(chosen.items()):
        rows, errors, client = samples[(oid, cand)], [], []
        for now, cell in rows:
            est, _ = estimates[oid].at(now)
            if est:
                errors.append(((cell[0] - est[0]) ** 2 + (cell[1] - est[1]) ** 2) ** 0.5)
        for (t0, c0), (t1, c1) in zip(rows, rows[5:]):     # speed over 5 changes while the server had it walking
            if t1 > t0 and estimates[oid].at(t0)[1] and estimates[oid].at(t1)[1]:
                client.append(((c1[0] - c0[0]) ** 2 + (c1[1] - c0[1]) ** 2) ** 0.5 / ((t1 - t0) / 1000))
        if not errors:
            continue
        errors.sort()
        print(f"{oid:<8} {len(errors):<8} {statistics.median(errors):<7.1f}{errors[int(len(errors) * 0.9)]:<7.1f}"
              f"{errors[-1]:<7.1f}{statistics.median(client) if client else float('nan'):<16.1f}"
              f"{statistics.median(speeds.get(oid, [0])):.1f}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    sub = ap.add_subparsers(dest="command", required=True)
    r = sub.add_parser("record")
    r.add_argument("out")
    r.add_argument("--gateway-log")
    r.add_argument("--spawn", action="append", help="object id:x,y (repeatable)")
    r.add_argument("--process", default="PathOfExileSteam_le2.exe")
    c = sub.add_parser("compare")
    c.add_argument("out")
    c.add_argument("gateway_log")
    args = ap.parse_args()
    (record if args.command == "record" else compare)(args)


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
