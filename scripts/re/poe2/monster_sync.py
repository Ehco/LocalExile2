"""Where the client shows a monster against where the server has it, from a Gateway trace log (Game_POE2_TRACE=1).

    python scripts/re/poe2/monster_sync.py <gateway log> [--detail] [--speed <factor>] [--model server|client]

Ground truth: a skill use on an object (C->S 0x1a5 with a target, builder 0x14211ef20 called from 0x14211ee50) carries
that object's grid position as the client shows it ([entity +0x98] +0x444), so each targeted press is one sample of the
client's view of a monster (PORTING-POE2.md, "The press on a monster"). The server's view at the same moment is replayed
from the monster-trace lines (spawn / move / push) and the 0x1dd teleports, as MonsterWalk computes it.

--model client replays instead what the client does with the same S->C messages (InstanceMovementPoe2 / MonsterWalk
docs): a 0x64 with a direction walks the object along it at the client's speed until the next 0x64; a stop stands it; a
0x64 whose cell is 46 cells or more from the client's object puts it there first (0x1421593c8); closer, the direction is
bent towards the sent cell + the sent vector (0x142159271). It prints the same error table, so the two can be compared:
the closer model is the one the client runs.
"""
import argparse
import math
import re
import statistics
import sys
from collections import defaultdict

LINE = re.compile(r"^(\d\d):(\d\d):(\d\d)\.(\d{3}) \[gateway\] (\S+) (.*)$")
TRACE_MOVE = re.compile(r"monster-trace \d+ move (\d+) (-?\d+),(-?\d+) at (-?\d+),(-?\d+) pos ([-\d.]+),([-\d.]+) to (-?\d+),(-?\d+) speed ([\d.]+) in ([\d.]+)")
TRACE_PUSH = re.compile(r"monster-trace \d+ push (\d+) pos ([-\d.]+),([-\d.]+) to (-?\d+),(-?\d+) in ([\d.]+)")
TRACE_SPAWN = re.compile(r"monster-trace \d+ spawn (\d+) (-?\d+),(-?\d+) (\S+)")
TRACE_RESYNC = re.compile(r"monster-trace \d+ resync (\d+) at (-?\d+),(-?\d+)")
TRACE_ANCHOR = re.compile(r"monster-trace \d+ anchor (\d+) pos ([-\d.]+),([-\d.]+) at (-?\d+),(-?\d+)")
TELEPORT = re.compile(r"=> 0x1dd teleport 0x([0-9a-fA-F]+) (-?\d+),(-?\d+)")
ACTION = re.compile(r"=> 0x1c8 action 0x([0-9a-fA-F]+) ([0-9A-F]+)")
USE = re.compile(r"C→S chunk 01A5([0-9A-F]+)")

SNAP_CELLS = 46            # 0x1421593c8: dist^2 >= 0x844
DIRECTION_LENGTH = 180     # world units of a sent direction (MonsterWalk.DirectionLength)
UNITS_PER_CELL = 250 / 23  # 0x1421a3680


def seconds(m):
    h, mi, s, ms = (int(m.group(i)) for i in range(1, 5))
    return h * 3600 + mi * 60 + s + ms / 1000


class Estimate:
    """MonsterWalk: from (fx, fy) at start to `to` at arrive."""

    def __init__(self, x, y):
        self.fx, self.fy, self.to, self.start, self.arrive = x, y, (x, y), 0.0, 0.0

    def at(self, t):
        if t >= self.arrive or self.arrive <= self.start:
            return self.to
        f = max(0.0, (t - self.start) / (self.arrive - self.start))
        return (self.fx + (self.to[0] - self.fx) * f, self.fy + (self.to[1] - self.fy) * f)


class ClientObject:
    """What the client does with 0x64 (see the module doc): walks along a direction at `speed` cells/s."""

    def __init__(self, x, y):
        self.x, self.y, self.t, self.dx, self.dy, self.speed = float(x), float(y), 0.0, 0.0, 0.0, 0.0

    def advance(self, t, walkable=None):
        if t > self.t and (self.dx or self.dy):
            n = math.hypot(self.dx, self.dy)
            step = (t - self.t) * self.speed
            self.x += self.dx / n * step
            self.y += self.dy / n * step
        self.t = max(self.t, t)

    def at(self, t):
        self.advance(t)
        return (self.x, self.y)

    def move(self, t, dx, dy, x, y, speed):
        self.advance(t)
        if dx == 0 and dy == 0:
            self.dx = self.dy = 0.0
            return
        d = math.hypot(x - self.x, y - self.y)
        if d >= SNAP_CELLS:
            self.x, self.y = float(x), float(y)
        elif (round(self.x), round(self.y)) != (x, y):
            # bend: aim from the object at the sent cell's world point plus the sent vector
            tx = (x + 0.5) * UNITS_PER_CELL + dx - (self.x + 0.5) * UNITS_PER_CELL
            ty = (y + 0.5) * UNITS_PER_CELL + dy - (self.y + 0.5) * UNITS_PER_CELL
            dx, dy = tx, ty
        self.dx, self.dy, self.speed = float(dx), float(dy), speed


def replay(path, model, speed_factor, anchor=False):
    """anchor: what the server does since it takes each targeted press's cell as the monster's position
    (InstanceSessionPoe2.AnchorOnUse): each sample is measured first, then the estimate is moved onto the client's cell,
    and the later replayed estimate keeps that offset (the server then walks it from there at the same speed) until a
    spawn, teleport or resync. A log written with the anchor on carries "anchor" trace lines instead."""
    objects, types, samples = {}, {}, []
    last_move = {}
    offset = {}
    conn = None
    for raw in open(path, encoding="utf-8", errors="replace"):
        m = LINE.match(raw.rstrip("\n"))
        if not m:
            continue
        t, peer, rest = seconds(m), m.group(5), m.group(6)
        if peer != conn and "CONNECT" not in rest:
            if conn is not None and peer != conn:
                objects.clear()
            conn = peer
        if (s := TRACE_SPAWN.search(rest)):
            oid, x, y = int(s.group(1)), int(s.group(2)), int(s.group(3))
            objects[oid] = Estimate(x, y) if model == "server" else ClientObject(x, y)
            types[oid] = s.group(4)
            offset.pop(oid, None)
            continue
        if (s := TRACE_ANCHOR.search(rest)) and model == "server":
            oid = int(s.group(1))
            e = objects.get(oid)
            if e:
                x, y = int(s.group(4)), int(s.group(5))
                remaining = math.hypot(e.to[0] - x, e.to[1] - y)
                was = math.hypot(e.to[0] - e.fx, e.to[1] - e.fy)
                speed = was / (e.arrive - e.start) if e.arrive > e.start and t < e.arrive else 0
                e.fx, e.fy, e.start = float(x), float(y), t
                if speed > 0:
                    e.arrive = t + remaining / speed
                else:
                    e.to, e.arrive = (x, y), t
            continue
        if (s := TRACE_MOVE.search(rest)):
            oid = int(s.group(1))
            dx, dy, ax, ay = (int(s.group(i)) for i in range(2, 6))
            px, py = float(s.group(6)), float(s.group(7))
            to = (int(s.group(8)), int(s.group(9)))
            speed, inn = float(s.group(10)), float(s.group(11))
            if model == "server":
                e = objects.setdefault(oid, Estimate(ax, ay))
                e.fx, e.fy, e.to, e.start, e.arrive = px, py, to, t, t + inn
            else:
                c = objects.setdefault(oid, ClientObject(ax, ay))
                c.move(t, dx, dy, ax, ay, speed * speed_factor)
            last_move[oid] = (t, dx, dy, speed)
            continue
        if (s := TRACE_PUSH.search(rest)) and model == "server":
            oid = int(s.group(1))
            e = objects.get(oid)
            if e:
                e.fx, e.fy, e.to, e.start, e.arrive = float(s.group(2)), float(s.group(3)), (int(s.group(4)), int(s.group(5))), t, t + float(s.group(6))
            continue
        if (s := TELEPORT.search(rest)) or (s := TRACE_RESYNC.search(rest)):
            oid = int(s.group(1), 16) if s.re is TELEPORT else int(s.group(1))
            x, y = int(s.group(2)), int(s.group(3))
            if oid in objects:
                objects[oid] = Estimate(x, y) if model == "server" else ClientObject(x, y)
                offset.pop(oid, None)
            continue
        if (s := USE.search(rest)):
            b = bytes.fromhex(s.group(1))
            # u8 route, u32 skill, u16 flags, u8 sequence, u8 options, [u32 object], i32 x, i32 y
            if len(b) < 21:
                continue
            skill = int.from_bytes(b[1:5], "big")
            oid = int.from_bytes(b[9:13], "big")
            x, y = int.from_bytes(b[13:17], "big", signed=True), int.from_bytes(b[17:21], "big", signed=True)
            if oid not in objects or skill == 0x2000C266:
                continue
            px, py = objects[oid].at(t)
            ox, oy = offset.get(oid, (0.0, 0.0))
            if anchor:
                offset[oid] = (x - px, y - py)
            px, py = px + ox, py + oy
            lm = last_move.get(oid)
            samples.append(dict(t=t, oid=oid, type=types.get(oid, "?"), client=(x, y), server=(px, py),
                                err=math.hypot(px - x, py - y), since=t - lm[0] if lm else None,
                                walking=bool(lm and (lm[1] or lm[2])), speed=lm[3] if lm else None))
    return samples


def summary(samples, label):
    errs = [s["err"] for s in samples]
    if not errs:
        print(f"{label}: no samples")
        return
    within = lambda c: sum(e <= c for e in errs)
    q = statistics.quantiles(errs, n=10) if len(errs) > 1 else [errs[0]] * 9
    print(f"{label}: {len(errs)} targeted presses; within 1 cell {within(1)}, within 4 {within(4)}, 10+ {sum(e >= 10 for e in errs)}; "
          f"median {statistics.median(errs):.1f}, p90 {q[8]:.1f}, max {max(errs):.1f}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("log")
    ap.add_argument("--model", choices=["server", "client"], default="server")
    ap.add_argument("--speed", type=float, default=1.0, help="client model: factor on the traced speed")
    ap.add_argument("--detail", action="store_true")
    ap.add_argument("--anchor", action="store_true", help="server model: also replay with each press anchoring the estimate")
    a = ap.parse_args()
    samples = replay(a.log, a.model, a.speed)
    summary(samples, a.model)
    if a.anchor and a.model == "server":
        before = samples
        samples = replay(a.log, a.model, a.speed, anchor=True)
        summary(samples, "server, anchored on each press")
        repeat = [k for k, s in enumerate(samples) if any(p["oid"] == s["oid"] and p["t"] < s["t"] and s["t"] - p["t"] < 60 for p in samples[:k])]
        summary([before[k] for k in repeat], "  repeat presses (same monster within 60 s), before")
        summary([samples[k] for k in repeat], "  repeat presses, anchored")
    by_type = defaultdict(list)
    for s in samples:
        by_type[s["type"].rsplit("/", 1)[-1]].append(s)
    for k, v in sorted(by_type.items(), key=lambda kv: -len(kv[1])):
        summary(v, "  " + k)
    if a.detail:
        for s in samples:
            print(f"{s['t']:.3f} {s['oid']:#x} {s['type'].rsplit('/', 1)[-1]:<32} client {s['client']} server ({s['server'][0]:.1f},{s['server'][1]:.1f}) "
                  f"err {s['err']:.1f} since-move {s['since'] if s['since'] is None else round(s['since'], 3)} walking {s['walking']} speed {s['speed']}")


if __name__ == "__main__":
    main()
