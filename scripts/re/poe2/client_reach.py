"""The PoE2 client's walk-in range test (Poe2ClientReach.cs; PORTING-POE2.md, "The client's walk-in range test") against
the server's old melee reach (MaximumAttackDistance + 2 cells, centre to centre), offline.

    python scripts/re/poe2/client_reach.py [--varieties data/poe2/monster-varieties.json] [--log <gateway trace log>]

1. Per variety: the old reach and the client's (max(MaxAtk, size + 3) - 1 + 3, or the bodies' touch 3 + 1 + size, against
   the player), and the client's lower bound (min - 1 - 3) when it has one.
2. With --log (Game_POE2_TRACE=1): every monster swing the server sent (S->C 0x1c8 from a spawned monster that names a
   target object), judged by the client's test from the swing's own cells (the 0x1c8 carries the monster's cell and the
   target's): how many the client starts at once if its view were the server's, how many it would walk in first, and how
   many are too close.
"""
import argparse
import json
import math
import re
from collections import Counter

PLAYER = (0, 4, 3)   # Character.ot Positioned: object_size, secondary_object_size, object_targeting_size
MAX_PARAMETER = 0x400


def body_monster(size):
    return (size, 0, size)


def size_of(b):
    return max(b[0], b[1])


def melee_max(max_atk, bonus, attacker, target):
    r = max_atk + bonus
    if size_of(target) > target[2]:
        r = max(r, size_of(attacker) + size_of(target) - target[2] + 2)
    return r


def in_range(d2, min_d, max_d, attacker, target):
    min1 = min(max(min_d, 1) - 1, MAX_PARAMETER)
    max1 = min(max(max_d, 1) - 1, MAX_PARAMETER)
    t, a = target[2], size_of(attacker)
    if min1 and d2 < (min1 - t) ** 2:
        return 'too_close'
    if d2 <= (t + 1 + a) ** 2:
        return 'in'
    if d2 > (max1 + t) ** 2:
        return 'out'
    return 'in'   # the line of sight is not replayed


def reach(max_d, attacker, target):
    return max(min(max(max_d, 1) - 1, MAX_PARAMETER) + target[2], target[2] + 1 + size_of(attacker))


def compact(h, i):
    b = int(h[i:i + 2], 16)
    if b < 0x80:
        v, n = b & 0x7f, 1
        if v >= 0x40: v -= 0x80
        return v, i + 2
    for prefix, mask, n in ((0xe0, 0x0f, 4), (0xc0, 0x1f, 3), (0x80, 0x3f, 2)):
        if b & (0xf0 if n == 4 else 0xe0 if n == 3 else 0xc0) == prefix:
            v = b & mask
            for k in range(1, n):
                v = v << 8 | int(h[i + 2 * k:i + 2 * k + 2], 16)
            bits = 8 * n - (4 if n == 4 else 3 if n == 3 else 2)
            if v >= 1 << (bits - 1): v -= 1 << bits
            return v, i + 2 * n
    v = int(h[i + 2:i + 10], 16)
    return (v - (1 << 32) if v >= 1 << 31 else v), i + 10


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--varieties', default='data/poe2/monster-varieties.json')
    ap.add_argument('--log')
    a = ap.parse_args()
    vs = {v['id']: v for v in json.load(open(a.varieties, encoding='utf-8'))}

    changed = []
    for v in vs.values():
        me = body_monster(v.get('objectSize', 0))
        mx = melee_max(v.get('maximumAttackDistance', 0), 0, me, PLAYER)
        old, new = v.get('maximumAttackDistance', 0) + 2, reach(mx, me, PLAYER)
        lo = max(v.get('minimumAttackDistance', 0), 1) - 1
        if old != new: changed.append((v['id'].split('/')[-1], v.get('objectSize'), v.get('maximumAttackDistance'), old, new))
    print(f'varieties: {len(vs)}; client reach differs from MaxAtk + 2 for {len(changed)}')
    for c in changed[:20]: print('  ', c)
    lows = Counter(abs(max(v.get('minimumAttackDistance', 0), 1) - 1 - PLAYER[2]) if max(v.get('minimumAttackDistance', 0), 1) > 1 else 0
                   for v in vs.values())
    print('lower bound (cells, against the player):', dict(sorted(lows.items())))

    if not a.log:
        return
    spawn = re.compile(r'monster-trace \d+ spawn (\d+) (-?\d+),(-?\d+) (\S+)')
    action = re.compile(r'=> 0x1c8 action 0x([0-9a-fA-F]+) ([0-9A-F]+)')
    kinds, types, verdicts = {}, Counter(), Counter()
    by_variety = Counter()
    for line in open(a.log, encoding='utf-8', errors='replace'):
        if m := spawn.search(line):
            kinds[int(m.group(1))] = m.group(4)
            continue
        m = action.search(line)
        if not m: continue
        obj, h = int(m.group(1), 16), m.group(2)
        if obj not in kinds: continue
        flags = int(h[0:4], 16)
        i = 4
        if not flags & 0x80: continue
        i += 8
        x, i = compact(h, i); y, i = compact(h, i); tx, i = compact(h, i); ty, i = compact(h, i)
        v = vs.get(kinds[obj])
        if v is None: continue
        me = body_monster(v.get('objectSize', 0))
        d2 = (tx - x) ** 2 + (ty - y) ** 2
        mx = melee_max(v.get('maximumAttackDistance', 0), 0, me, PLAYER)
        verdict = in_range(d2, v.get('minimumAttackDistance', 0), mx, me, PLAYER)
        old = math.sqrt(d2) <= v.get('maximumAttackDistance', 0) + 2
        verdicts[(verdict, 'old in' if old else 'old out')] += 1
        if verdict != 'in': by_variety[(kinds[obj].split('/')[-1], verdict)] += 1
    print('monster swings in the log, by the client test from the 0x1c8 cells (old: MaxAtk + 2 centre to centre):')
    for k, n in sorted(verdicts.items()): print(f'  {k[0]:9} {k[1]:8} {n}')
    for k, n in by_variety.most_common(12): print('  ', k, n)


if __name__ == '__main__':
    main()
