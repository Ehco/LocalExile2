"""How far the server's idea of the player's cell is from the client's, at each player action (PORTING-POE2.md, "The
player's from-cell").

    python scripts/re/poe2/position_drift.py [gateway logs ...] [--since HH:MM] [--list N] [--min CELLS] [--speed]

Reads Gateway logs written with Game_POE2_TRACE=1 (every C->S chunk and S->C line, millisecond times) from a client
with the position patch (scripts/re/poe2/patch_position.py), whose C->S 0x63 carries its own cell. Without logs it
takes every logs/gateway*.log written today; a log identical to one already read is skipped.

- The client: each 0x63 is (slot, dx, dy, x, y, sprint); x, y is the client's cell when it sent it, and (dx, dy) the
  direction it walks from then on (0, 0: it stands).
- The server: each S->C 0x1c8 of the player (`=> 0x1c8 action <player> <hex>`) carries the cell the server starts the
  action at (the from-cell; the client takes it at 0x141e50030, PORTING-POE2.md).
- A teleport of the player (S->C 0x1dd: `=> 0x1dd teleport <object> x,y`; in older logs a bare `=> 0x1dd` right after
  the resurrect C->S 0x6c) puts the client there.
- The client's cell at a 0x1c8 is interpolated between the 0x63 before and the one after ('walking'); after a stop
  (0, 0) it is the stop's cell when the next report is in that cell too ('standing'). A next report elsewhere means the
  client moved without a 0x63 (into an object's or a skill's range, a dodge roll, a push): 'moved alone', where the
  offset is to the nearest point between the two cells, a lower bound, and is kept out of the per-log and 'all' lines.
  A 0x1c8 with no client cell (after the last walking 0x63 of a session, or after a teleport whose cell the log does
  not give and before the next 0x63) is counted as skipped.

The offset is the Chebyshev distance in cells (the largest axis difference); `euclid` is the straight distance.
--speed also prints the client's walking speed between two 0x63 reports with no 0x1c8 between them (cells/s), what
the server's estimate has to match. --model last replaces each from-cell by the client's last reported cell (a 0x63
or a teleport), to compare what a server that sends that would have sent.
"""
import argparse
import datetime
import glob
import hashlib
import math
import os
import re
import statistics
import sys

LINE = re.compile(r'^(\d\d):(\d\d):(\d\d)\.(\d{3}) \[gateway\] (\S+) (.*)$')
MOVE = re.compile(r'C→S chunk 0063([0-9A-Fa-f]+)')
ACTION = re.compile(r'=> 0x1c8 action 0x([0-9a-f]+) ([0-9A-Fa-f]+)')
ECHO = re.compile(r'=> 0x64 move echo [0-9A-Fa-f]+ object 0x([0-9a-f]+)')
TELEPORT = re.compile(r'=> 0x1dd(?: teleport 0x([0-9a-f]+) (-?\d+),(-?\d+))?')
RESURRECT = re.compile(r'C→S chunk 006C')
CHECKPOINT = re.compile(r'checkpoint travel to checkpoint')

# A stop followed by a report in another cell: the client moved without a 0x63 in between (into a skill's or an
# object's range, a dodge roll, a push), so where it was at a cast between them is not known.
MOVED_ALONE = 0
# The classes whose client cell is known; the per-log and 'all' lines count only these.
KNOWN = ('standing', 'walking', 'teleported')


def compact(b, i):
    """A signed compact int (InstanceMovementPoe2.TryReadCompactInt) at b[i]: (value, next index)."""
    b0 = b[i]
    if b0 < 0x80:
        extra, bits = 0, 7
    elif b0 < 0xC0:
        extra, bits = 1, 14
    elif b0 < 0xE0:
        extra, bits = 2, 21
    elif b0 < 0xF0:
        extra, bits = 3, 28
    else:
        extra, bits = 4, 32
    if i + 1 + extra > len(b):
        raise IndexError
    u = 0 if extra == 4 else b0 & (0x7F >> extra)
    for k in range(1, extra + 1):
        u = u << 8 | b[i + k]
    if u >= 1 << (bits - 1):
        u -= 1 << bits
    return u, i + 1 + extra


def read_move(hexbody):
    """A C->S 0x63's body after the id: (dx, dy, x, y, sprint) or None."""
    b = bytes.fromhex(hexbody)
    try:
        i = 1
        dx, i = compact(b, i)
        dy, i = compact(b, i)
        x, i = compact(b, i)
        y, i = compact(b, i)
        return dx, dy, x, y, b[i] if i < len(b) else 0
    except IndexError:
        return None


def read_action(hexbody):
    """A S->C 0x1c8 after the object header: (from x, from y, aim x, aim y, skill) or None."""
    b = bytes.fromhex(hexbody)
    try:
        i = 2 + (4 if b[1] & 0x80 else 0)
        fx, i = compact(b, i)
        fy, i = compact(b, i)
        ax, i = compact(b, i)
        ay, i = compact(b, i)
        return fx, fy, ax, ay, int.from_bytes(b[i:i + 4], 'big')
    except IndexError:
        return None


def parse(path, since=None):
    """Per connection, in order: ('move', t, dx, dy, x, y, sprint), ('action', t, fx, fy, ax, ay, skill) and
    ('teleport', t, x, y), x, y None when the log does not say where."""
    sessions, player, pending_echo, resurrect = {}, {}, {}, {}
    day, last = 0, None
    with open(path, encoding='utf-8', errors='replace') as f:
        for line in f:
            m = LINE.match(line)
            if not m:
                continue
            h, mi, s, ms, conn, rest = m.groups()
            t = int(h) * 3600 + int(mi) * 60 + int(s) + int(ms) / 1000
            if last is not None and t + 3600 < last:
                day += 86400   # past midnight
            last = t
            t += day
            if since is not None and t < since:
                continue
            ev = sessions.setdefault(conn, [])
            mm = MOVE.search(rest)
            if mm:
                mv = read_move(mm.group(1))
                if mv and (mv[2] or mv[3]):   # an unpatched client sends 0, 0
                    ev.append(('move', t) + mv)
                    pending_echo[conn] = True
                continue
            me = ECHO.search(rest)
            if me and pending_echo.pop(conn, False):
                player.setdefault(conn, int(me.group(1), 16))   # the 0x63's echo names the player
                continue
            if RESURRECT.search(rest) or CHECKPOINT.search(rest):
                resurrect[conn] = t
                continue
            mt = TELEPORT.search(rest)
            if mt:
                if mt.group(1) is not None:   # the Gateway names the object and the cell
                    ev.append(('teleport', t, int(mt.group(1), 16), int(mt.group(2)), int(mt.group(3))))
                elif t - resurrect.get(conn, -1e9) < 0.05:   # older logs: a resurrect's or checkpoint's, cell not logged
                    ev.append(('teleport', t, None, None, None))
                continue
            ma = ACTION.search(rest)
            if ma:
                act = read_action(ma.group(2))
                if act:
                    ev.append(('action', t, int(ma.group(1), 16)) + act)
    out = {}
    for conn, ev in sessions.items():
        pid = player.get(conn, 0x1000)
        out[conn] = [e if e[0] == 'move' else (e[0], e[1]) + e[3:] for e in ev
                     if e[0] == 'move' or e[2] is None or e[2] == pid]
    return out


def client_cell(places, t):
    """The client's cell at t from its 0x63 reports and the player's teleports: (x, y, how, last place) or None."""
    before = after = None
    for p in places:
        if p[1] <= t:
            before = p
        else:
            after = p
            break
    if before is None:
        return None
    if before[0] == 'teleport':
        return None if before[2] is None else (before[2], before[3], 'teleported', before)
    _, t0, dx, dy, x0, y0, _ = before
    if dx == 0 and dy == 0:
        # It stood; the next report says whether it stayed (it may have walked by itself meanwhile: into a skill's
        # range, to an NPC, a dodge roll; then where it was at t is not known).
        if after is not None and after[0] == 'move' and max(abs(after[4] - x0), abs(after[5] - y0)) > MOVED_ALONE:
            return x0, y0, 'moved alone', before, (after[4], after[5])
        return x0, y0, 'standing', before
    if after is None or after[0] == 'teleport':
        return None
    t1, x1, y1 = after[1], after[4], after[5]
    k = (t - t0) / (t1 - t0) if t1 > t0 else 1.0
    return x0 + (x1 - x0) * k, y0 + (y1 - y0) * k, 'walking', before


def pct(values, p):
    if not values:
        return float('nan')
    v = sorted(values)
    return v[min(len(v) - 1, int(round(p / 100 * (len(v) - 1))))]


def hms(t):
    t %= 86400
    return f'{int(t // 3600):02d}:{int(t % 3600 // 60):02d}:{t % 60:06.3f}'


def analyse(path, since=None, model=None):
    """(rows, skipped, speeds) of one log."""
    rows, speeds, skipped = [], [], 0
    for conn, ev in parse(path, since).items():
        places = [e for e in ev if e[0] in ('move', 'teleport')]
        moves = [e for e in ev if e[0] == 'move']
        actions = [e for e in ev if e[0] == 'action']
        for a in actions:
            c = client_cell(places, a[1])
            if c is None:
                skipped += 1
                continue
            cx, cy, how, last = c[:4]
            lx, ly = (last[2], last[3]) if last[0] == 'teleport' else (last[4], last[5])
            fx, fy = (lx, ly) if model == 'last' else (a[2], a[3])
            if how == 'moved alone':
                # Somewhere between its stop cell and its next report: the nearest point of that line, so the offset is
                # the least the client can have been off (a lower bound).
                sx, sy = c[4][0] - cx, c[4][1] - cy
                k = max(0.0, min(1.0, ((fx - cx) * sx + (fy - cy) * sy) / (sx * sx + sy * sy)))
                cx, cy = cx + sx * k, cy + sy * k
            ox, oy = fx - cx, fy - cy
            rows.append({'file': os.path.basename(path), 'conn': conn, 't': a[1], 'from': (fx, fy), 'client': (cx, cy),
                         'how': how, 'off': max(abs(ox), abs(oy)), 'euclid': math.hypot(ox, oy),
                         'since': a[1] - last[1], 'last': (lx, ly), 'skill': a[6]})
        for m0, m1 in zip(moves, moves[1:]):
            dt = m1[1] - m0[1]
            if (m0[2] or m0[3]) and dt >= 0.3 and not any(m0[1] < a[1] < m1[1] for a in actions):
                speeds.append(math.hypot(m1[4] - m0[4], m1[5] - m0[5]) / dt)
    return rows, skipped, speeds


def summary(label, rows):
    off = [r['off'] for r in rows]
    if not off:
        return f'{label:<36} no player 0x1c8 with a client cell'
    big = lambda n: sum(o >= n for o in off)
    return (f'{label:<36} {len(off):4d} casts  median {statistics.median(off):5.1f}  p90 {pct(off, 90):5.1f}  '
            f'max {max(off):5.1f}  >=2: {big(2):3d}  >=5: {big(5):3d}  >=10: {big(10):3d}  >=46: {big(46):2d}')


def today_logs(root):
    today = datetime.date.today()
    return sorted(p for p in glob.glob(os.path.join(root, 'gateway*.log'))
                  if datetime.date.fromtimestamp(os.path.getmtime(p)) == today)


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument('logs', nargs='*')
    ap.add_argument('--since', help='HH:MM: ignore lines before it')
    ap.add_argument('--list', type=int, default=0, help='list the N largest offsets')
    ap.add_argument('--min', type=float, default=0, help='list only offsets of at least this many cells')
    ap.add_argument('--speed', action='store_true', help="also print the client's walking speed between 0x63 reports")
    ap.add_argument('--model', choices=['last'], help="replace the from-cells: 'last' = the client's last reported cell")
    ap.add_argument('--dir', default='logs', help="where today's logs are when none is given (default: logs)")
    args = ap.parse_args()
    logs = args.logs or today_logs(args.dir)
    since = None
    if args.since:
        h, m = args.since.split(':')
        since = int(h) * 3600 + int(m) * 60

    every, all_speeds, seen, skipped = [], [], set(), 0
    for path in logs:
        with open(path, 'rb') as f:
            key = hashlib.sha256(f.read()).digest()
        if key in seen:
            print(f'{os.path.basename(path):<36} (the same as a log above)')
            continue
        seen.add(key)
        rows, n, speeds = analyse(path, since, args.model)
        every += rows
        all_speeds += speeds
        skipped += n
        print(summary(os.path.basename(path), [r for r in rows if r['how'] in KNOWN]))
    print(summary('all', [r for r in every if r['how'] in KNOWN]))
    for how in KNOWN:
        if any(r['how'] == how for r in every):
            print(summary(f'  client {how}', [r for r in every if r['how'] == how]))
    alone = [r for r in every if r['how'] == 'moved alone']
    if alone:
        print(summary('  moved alone (lower bound)', alone))
    if skipped:
        print(f'  {skipped} casts skipped (no client cell: after a teleport or the last walking 0x63)')
    if args.speed and all_speeds:
        print(f'client walk between 0x63 reports: {len(all_speeds)} spans, median {statistics.median(all_speeds):.1f} '
              f'cells/s, p10 {pct(all_speeds, 10):.1f}, p90 {pct(all_speeds, 90):.1f}')
    if args.list:
        print()
        listed = sorted((r for r in every if r['off'] >= args.min), key=lambda r: -r['off'])[:args.list]
        for r in sorted(listed, key=lambda r: (r['file'], r['t'])):
            print(f"{r['file']:<34} {hms(r['t'])} from {r['from'][0]},{r['from'][1]}  client "
                  f"{r['client'][0]:.1f},{r['client'][1]:.1f} ({r['how']}; last report {r['last'][0]},{r['last'][1]} "
                  f"{r['since']:.2f} s before)  off {r['off']:.1f}  skill 0x{r['skill']:x}")


if __name__ == '__main__':
    sys.exit(main())
