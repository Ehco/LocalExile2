"""Where the client shows a monster against where the server has it, from a Gateway trace log (Game_POE2_TRACE=1).

    python scripts/re/poe2/monster_sync.py <gateway log> [--detail] [--speed <factor>] [--model server|client|path]
        [--anchor] [--bodies] [--packs <cells>] [--no-push]

Ground truth: a skill use on an object (C->S 0x1a5 with a target, builder 0x14211ef20 called from 0x14211ee50) carries
that object's grid position as the client shows it ([entity +0x98] +0x444), so each targeted press is one sample of the
client's view of a monster (PORTING-POE2.md, "The press on a monster"). The server's view at the same moment is replayed
from the monster-trace lines (spawn / move / push) and the 0x1dd teleports, as MonsterWalk computes it.

--model client replays instead what the client does with the same S->C messages (InstanceMovementPoe2 / MonsterWalk
docs): a 0x64 with a direction walks the object along it at the client's speed until the next 0x64; a stop stands it; a
0x64 whose cell is 46 cells or more from the client's object puts it there first (0x1421593c8); closer, the direction is
bent towards the sent cell + the sent vector (0x142159271). It prints the same error table, so the two can be compared:
the closer model is the one the client runs.

--model path --bodies makes the other monsters bodies to each search and cuts each walk at a step into one (the client
code's rule, Poe2Bodies; PORTING-POE2.md "Monster bodies on the client"); --packs <cells> also summarises the presses on
a monster with another monster's logged position that close. A removed object (0x2fa) is no longer a body.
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


REMOVE = re.compile(r"=> 0x2fa remove object 0x([0-9a-fA-F]+)")
ECHO = re.compile(r"=> 0x64 move echo ([0-9A-F]+) object 0x([0-9a-fA-F]+)")
AREA = re.compile(r"=> 0x1e area 0x([0-9a-f]+) seed (\d+)")
UNITS_TO_CELLS = 0.092     # 0x1421a36c0 (0x143622a04): a direction in world units to cells, floored
REPATH_SECONDS = 0.25      # Actor +0x3dc for an object without a Player component (0x141e50b10)


def compact_ints(b):
    """Signed compact ints (InstanceProtocol.CompactInt)."""
    out, i = [], 0
    while i < len(b):
        c = b[i]
        if c < 0x80:
            v, n = c & 0x7f, 1
            v = v - 0x80 if v >= 0x40 else v
        elif c < 0xc0:
            v, n = ((c & 0x3f) << 8) | b[i + 1], 2
            v = v - 0x4000 if v >= 0x2000 else v
        elif c < 0xe0:
            v, n = ((c & 0x1f) << 16) | (b[i + 1] << 8) | b[i + 2], 3
            v = v - 0x200000 if v >= 0x100000 else v
        elif c < 0xf0:
            v, n = ((c & 0x0f) << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3], 4
            v = v - 0x8000000 if v >= 0x4000000 else v
        else:
            v, n = int.from_bytes(b[i + 1:i + 5], "big", signed=True), 5
        out.append(v)
        i += n
    return out


class PathObject:
    """--model path: what the client does with a 0x64 for a monster, its Move walked along its own path (PORTING-POE2.md,
    "The client's monster path search"; MonsterWalk.ClientPath): a direction move snaps the object from 46 cells, bends
    the direction towards the sent cell + the sent vector when the object is on another cell (0x142159271), and re-paths
    at once from the object's cell to the cell + floor(direction x 0.092) (0x141e5e000 -> 0x141e50b10); the 0.25 s timer
    re-paths again from where it got to (0x141e5e7e0). Between, it walks the waypoints at its speed and stands at the
    path's end. The paths are the client's own search run under the emulator (pathfind_vectors.py)."""

    def __init__(self, x, y, size, finder):
        self.x, self.y, self.size, self.finder = float(x), float(y), size, finder
        self.dir, self.plans = (0, 0), []

    def _plan(self, t, x, y, speed):
        cell = (round(x), round(y))
        aim = (cell[0] + math.floor(self.dir[0] * UNITS_TO_CELLS), cell[1] + math.floor(self.dir[1] * UNITS_TO_CELLS))
        self.plans.append((t, x, y, self.finder(t, cell, aim, self.size), speed))

    @staticmethod
    def _along(plan, dt):
        t0, x, y, wps, speed = plan
        left = max(0.0, dt) * speed
        for wx, wy in wps[1:]:
            seg = math.hypot(wx - x, wy - y)
            if left <= seg:
                return (x + (wx - x) * left / seg, y + (wy - y) * left / seg) if seg > 0 else (x, y)
            left -= seg
            x, y = wx, wy
        return (x, y)

    def at(self, t):
        if not self.plans:
            return (self.x, self.y)
        while t >= self.plans[-1][0] + REPATH_SECONDS:
            last = self.plans[-1]
            x, y = self._along(last, REPATH_SECONDS)
            self._plan(last[0] + REPATH_SECONDS, x, y, last[4])
        for p in reversed(self.plans):
            if p[0] <= t:
                return self._along(p, t - p[0])
        return (self.plans[0][1], self.plans[0][2])

    def peek(self, t):
        """Where the object is at t on the paths already made (no new re-path: another object's search asks this)."""
        for p in reversed(self.plans):
            if p[0] <= t:
                return self._along(p, t - p[0])
        return (self.plans[0][1], self.plans[0][2]) if self.plans else (self.x, self.y)

    def move(self, t, dx, dy, x, y, speed):
        cx, cy = self.at(t)
        self.plans = []
        self.x, self.y = cx, cy
        if dx == 0 and dy == 0:
            self.dir = (0, 0)
            return
        if math.hypot(x - cx, y - cy) >= SNAP_CELLS:
            self.x, self.y = float(x), float(y)
        elif (round(cx), round(cy)) != (x, y):
            dx = int((x + 0.5) * UNITS_PER_CELL + dx - (cx + 0.5) * UNITS_PER_CELL)
            dy = int((y + 0.5) * UNITS_PER_CELL + dy - (cy + 0.5) * UNITS_PER_CELL)
        self.dir = (dx, dy)
        self._plan(t, self.x, self.y, speed)

    def put(self, t, x, y):
        """The object is known to be on (x, y) at t (a press on it): it walks on from there."""
        self.at(t)
        speed = self.plans[-1][4] if self.plans else 0
        self.plans, self.x, self.y = [], float(x), float(y)
        if self.dir != (0, 0) and speed:
            self._plan(t, self.x, self.y, speed)


def path_model(path):
    """The walk grids, sizes and player positions --model path needs, per connection: the capture (data/walkability)
    on whose walkable cells most of its spawns stand, the MonsterVarieties ObjectSize of each spawn, and the player's
    cells from its echoed 0x64 (the object that moves and is no spawn)."""
    import json
    import os
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import pathfind_vectors as pv
    repo = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
    data = os.environ.get("LOCALEXILE_DATA", os.path.join(repo, "data"))
    sizes = {}
    for f in ("monster-varieties.json", "monster-varieties-later.json"):
        p = os.path.join(data, "poe2", f)
        if os.path.exists(p):
            for v in json.load(open(p, encoding="utf-8")):
                sizes[v["id"]] = v.get("objectSize", 0)
    grids = {}
    folder = os.path.join(data, "walkability")
    for f in os.listdir(folder):
        if f.endswith("_seed1.bin"):
            meta = json.load(open(os.path.join(folder, f[:-4] + ".json")))
            grids[f[:-10]] = (open(os.path.join(folder, f), "rb").read(), meta["w"], meta["h"])
    spawns, echoes = defaultdict(list), defaultdict(lambda: defaultdict(int))
    for raw in open(path, encoding="utf-8", errors="replace"):
        m = LINE.match(raw.rstrip("\n"))
        if not m:
            continue
        peer, rest = m.group(5), m.group(6)
        if (s := TRACE_SPAWN.search(rest)):
            spawns[peer].append((int(s.group(1)), int(s.group(2)), int(s.group(3)), s.group(4)))
        elif (s := ECHO.search(rest)):
            echoes[peer][int(s.group(2), 16)] += 1
    per_peer = {}
    for peer, ss in spawns.items():
        def score(g):
            cells, w, h = grids[g]
            return sum(1 for _, x, y, _ in ss if 0 <= x < w and 0 <= y < h and cells[y * w + x] >= 1)
        name = max(grids, key=score)
        cells, w, h = grids[name]
        largest = max([3, 5] + [sizes.get(t, 0) + 1 for _, _, _, t in ss])
        tr = pv.terrain(cells, w, h, largest, keep=True)
        ids = {oid for oid, _, _, _ in ss}
        player = max((o for o in echoes[peer] if o not in ids), key=lambda o: echoes[peer][o], default=None)
        per_peer[peer] = dict(grid=name, tr=tr, player=player, sizes={oid: sizes.get(t, 0) for oid, _, _, t in ss}, cells=[])
        print(f"{peer}: {name}, {len(ss)} spawns ({score(name)} on walkable cells), player 0x{player or 0:x}, largest body {largest}")
    return pv, per_peer


def line_cells(a, b):
    """The cells the Positioned stepper (0x141ed72b0, Poe2Projectiles.LineCells) enters from cell a to cell b."""
    import numpy as np
    dx, dy = b[0] - a[0], b[1] - a[1]
    swap = abs(dy) > abs(dx)
    major0, major1 = (a[1], b[1]) if swap else (a[0], b[0])
    minor0 = a[0] if swap else a[1]
    steps = abs(major1 - major0)
    if steps == 0:
        return []
    f = np.float32
    slope = f(1) / f(abs(major1 - major0)) * f((b[0] if swap else b[1]) - minor0)
    acc = f(minor0) + (f(0.49) if slope > 0 else f(0.5))
    sign = 1 if major0 < major1 else -1
    out, major = [], major0
    for _ in range(steps):
        major += sign
        acc = f(acc + slope)
        minor = int(math.floor(acc))
        out.append((minor, major) if swap else (major, minor))
    return out


def walk_until_blocked(path, size, bodies):
    """The client's walk of a path cell by cell (0x141dea180 -> 0x141dea740): a step into a cell within the mover's and a
    body's sizes of that body (d^2 < (s + b)^2, whole cells; 0x141dfdb80 -> 0x141e00b30 -> 0x141deb190; a body of
    pushiness 0, every monster, is never pushed aside) is refused and the object stands where it is."""
    if len(path) < 2:
        return path
    out, cur = [path[0]], path[0]
    for wp in path[1:]:
        for c in line_cells(cur, wp):
            for o in bodies:
                r = size + max(o["size"], o.get("secondary", 0))
                if (c[0] - o["x"]) ** 2 + (c[1] - o["y"]) ** 2 < r * r:
                    if cur != out[-1]:
                        out.append(cur)
                    return out
            cur = c
        out.append(wp)
    return out


monster_bodies = False
ignore_pushes = False


def replay(path, model, speed_factor, anchor=False):
    """anchor: what the server does since it takes each targeted press's cell as the monster's position
    (InstanceSessionPoe2.AnchorOnUse): each sample is measured first, then the estimate is moved onto the client's cell,
    and the later replayed estimate keeps that offset (the server then walks it from there at the same speed) until a
    spawn, teleport or resync. A log written with the anchor on carries "anchor" trace lines instead."""
    objects, types, samples = {}, {}, []
    pv = peers = None
    if model == "path":
        pv, peers = path_model(path)

    def make(peer, oid, x, y):
        if model == "server":
            return Estimate(x, y)
        if model == "client":
            return ClientObject(x, y)
        info = peers.get(peer)
        if info is None:   # a connection without spawns (the town's pet): the straight walk
            return ClientObject(x, y)

        def finder(t, cell, aim, size):
            bodies = []
            cells = info["cells"]
            k = len(cells) - 1
            while k >= 0 and cells[k][0] > t:
                k -= 1
            if k >= 0:   # the player's body (Character.ot: object_size 0, secondary 4), an enemy
                bodies.append({"x": cells[k][1], "y": cells[k][2], "size": 0, "secondary": 4, "team": 1})
            if monster_bodies:
                # The other monsters: the filters 0x141ee0180 / 0x141deb190 compare the Positioned team words' bit 15
                # first and, equal (every monster, minion and the player: 0), count the body without asking the team
                # table, so a monster is a body to every other monster (team 1, as the server sends them).
                for other_id, other in objects.items():
                    if other_id == oid or not isinstance(other, PathObject):
                        continue
                    ox, oy = other.peek(t)
                    bodies.append({"x": round(ox), "y": round(oy), "size": other.size, "secondary": 0, "team": 1})
            out = pv.search(info["tr"], cell, aim, size, bodies)
            path = [tuple(p) for p in reversed(out["path"])]
            return walk_until_blocked(path, size, bodies) if monster_bodies else path
        return PathObject(x, y, info["sizes"].get(oid, 0), finder)
    last_move = {}
    offset = {}
    logged = {}   # each object's last position in the log (spawn, or the server's estimate at its last move)
    conn = None
    for raw in open(path, encoding="utf-8", errors="replace"):
        m = LINE.match(raw.rstrip("\n"))
        if not m:
            continue
        t, peer, rest = seconds(m), m.group(5), m.group(6)
        if peer != conn and "CONNECT" not in rest:
            if conn is not None and peer != conn:
                objects.clear()
                logged.clear()
            conn = peer
        if (s := TRACE_SPAWN.search(rest)):
            oid, x, y = int(s.group(1)), int(s.group(2)), int(s.group(3))
            objects[oid] = make(peer, oid, x, y)
            types[oid] = s.group(4)
            logged[oid] = (x, y)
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
                c = objects.get(oid) or objects.setdefault(oid, make(peer, oid, ax, ay))
                c.move(t, dx, dy, ax, ay, speed * speed_factor)
            last_move[oid] = (t, dx, dy, speed)
            logged[oid] = (px, py)
            continue
        if model == "path" and (s := ECHO.search(rest)) and int(s.group(2), 16) == peers.get(peer, {}).get("player"):
            v = compact_ints(bytes.fromhex(s.group(1)))
            if len(v) >= 4:
                peers[peer]["cells"].append((t, v[2], v[3]))
            continue
        if (s := TRACE_PUSH.search(rest)) and model == "server" and not ignore_pushes:
            oid = int(s.group(1))
            e = objects.get(oid)
            if e:
                e.fx, e.fy, e.to, e.start, e.arrive = float(s.group(2)), float(s.group(3)), (int(s.group(4)), int(s.group(5))), t, t + float(s.group(6))
            continue
        if (s := REMOVE.search(rest)):
            objects.pop(int(s.group(1), 16), None)   # a killed monster's object leaves: no longer a body
            logged.pop(int(s.group(1), 16), None)
            continue
        if (s := TELEPORT.search(rest)) or (s := TRACE_RESYNC.search(rest)):
            oid = int(s.group(1), 16) if s.re is TELEPORT else int(s.group(1))
            x, y = int(s.group(2)), int(s.group(3))
            if oid in objects:
                objects[oid] = make(peer, oid, x, y)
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
            if anchor and model == "path":
                objects[oid].put(t, x, y)
            elif anchor:
                offset[oid] = (x - px, y - py)
            px, py = px + ox, py + oy
            lm = last_move.get(oid)
            samples.append(dict(t=t, oid=oid, type=types.get(oid, "?"), client=(x, y), server=(px, py),
                                err=math.hypot(px - x, py - y), since=t - lm[0] if lm else None,
                                walking=bool(lm and (lm[1] or lm[2])), speed=lm[3] if lm else None,
                                near=min((math.hypot(p[0] - x, p[1] - y) for o, p in logged.items() if o != oid), default=math.inf)))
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
    ap.add_argument("--model", choices=["server", "client", "path"], default="server")
    ap.add_argument("--speed", type=float, default=1.0, help="client model: factor on the traced speed")
    ap.add_argument("--detail", action="store_true")
    ap.add_argument("--bodies", action="store_true", help="path model: the other monsters are bodies to the search and "
                    "the walk stops at a step into one (the client's rule; without it only the player is)")
    ap.add_argument("--no-push", action="store_true", help="server model: leave out the crowd's push lines (the estimates "
                    "as they were without wave 85's separation)")
    ap.add_argument("--packs", type=float, default=0, help="also summarise the presses on a monster with another "
                    "monster's estimate within this many cells (packs)")
    ap.add_argument("--anchor", action="store_true", help="server model: also replay with each press anchoring the estimate")
    a = ap.parse_args()
    global monster_bodies, ignore_pushes
    monster_bodies, ignore_pushes = a.bodies, a.no_push
    samples = replay(a.log, a.model, a.speed)
    summary(samples, a.model)
    if a.packs > 0:
        summary([s for s in samples if s["near"] <= a.packs], f"  in packs (another monster within {a.packs:g} cells)")
    if a.anchor and a.model in ("server", "path"):
        before = samples
        samples = replay(a.log, a.model, a.speed, anchor=True)
        summary(samples, f"{a.model}, anchored on each press")
        repeat = [k for k, s in enumerate(samples) if any(p["oid"] == s["oid"] and p["t"] < s["t"] and s["t"] - p["t"] < 60 for p in samples[:k])]
        summary([before[k] for k in repeat], "  repeat presses (same monster within 60 s), before")
        summary([samples[k] for k in repeat], "  repeat presses, anchored")
        if a.packs > 0:
            summary([s for s in samples if s["near"] <= a.packs], "  in packs, anchored")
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
