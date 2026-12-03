"""Runs the PoE2 client's own path search (Steam build 26744644, 0x141edeb10, PORTING-POE2.md "The client's monster
path search") under unicorn on generated walk grids and prints what it returns, for tests/GameServer.Core.Tests/
Poe2PathfinderTests.cs. Needs unicorn and pefile; the exe is POE2_EXE (default: the Steam install).

    python scripts/re/poe2/pathfind_vectors.py [cases] [seed] [out.json]
    python scripts/re/poe2/pathfind_vectors.py cs        (writes tests/GameServer.Core.Tests/Poe2PathfinderVectors.cs)

A whole run can be checked without the embedded set: POE2_PATH_VECTORS=out.json dotnet test --filter Poe2Pathfinder.

The search runs natively; only the game objects around it are built in memory (the terrain, the mover's entity and
Positioned, the bodies on the tiles) and a few lookups are answered by stubs (component getters: none; the
"Monster" component check: the case's `monster`). The grid generator is Poe2PathfinderTests.Grid's, so a case is its
seed plus the outputs.
"""
import json
import os
import struct
import sys

import pefile
from unicorn import Uc, UC_ARCH_X86, UC_MODE_64, UC_HOOK_CODE, UC_HOOK_MEM_UNMAPPED
from unicorn.x86_const import *

EXE = os.environ.get('POE2_EXE', r'C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\PathOfExileSteam.exe')
BASE = 0x140000000
pe = pefile.PE(EXE, fast_load=True)
mu = Uc(UC_ARCH_X86, UC_MODE_64)
mu.mem_map(BASE, (pe.OPTIONAL_HEADER.SizeOfImage + 0xfff) & ~0xfff)
mu.mem_write(BASE, pe.header)
for s in pe.sections:
    data = s.get_data()
    mu.mem_write(BASE + s.VirtualAddress, data[:max(0, min(len(data), s.Misc_VirtualSize or len(data)))])
IMAGE = bytes(mu.mem_read(BASE + 0x1000, 0x10))  # sanity

STACK, HEAP, STUB, TEB = 0x10000000, 0x20000000, 0x30000000, 0x31000000
mu.mem_map(STACK, 0x400000)
mu.mem_map(HEAP, 0x4000000)
mu.mem_map(STUB, 0x10000)
mu.mem_map(TEB, 0x40000)
mu.mem_write(STUB, b'\xc3' * 0x100)
# TLS: gs:[0x58] -> array; [0] -> block; +0x14 the thread's static-init epoch. A large epoch skips every lazy static
# initialiser (the node pool, the per-tile vectors); they are laid out below by hand.
mu.mem_write(TEB + 0x58, struct.pack('<Q', TEB + 0x100))
mu.mem_write(TEB + 0x100, struct.pack('<Q', TEB + 0x200))
mu.mem_write(TEB + 0x200 + 0x14, struct.pack('<i', 0x7fffffff))
mu.reg_write(UC_X86_REG_GS_BASE, TEB)

POOL = 0x1445f1dc0        # 0x1419d2080: 0x110 x 0x110 nodes of 16 bytes, then the heap vector
HEAPVEC = POOL + 0x121000
TILEVECS = 0x14472e3e0    # 17 x 17 vectors (begin, end, cap) of the bodies per tile around the start
GEN = 0x1445a5110

_bump = [HEAP]


def alloc(n, align=16):
    a = (_bump[0] + align - 1) & ~(align - 1)
    _bump[0] = a + n
    return a


HEAPBUF = alloc(0x12100 * 16 * 4)
TILEBUF = alloc(17 * 17 * 64 * 8)

# Stubs: address -> function(mu) returning rax.
stubs = {}
state = {}


def ret_with(rax):
    rsp = mu.reg_read(UC_X86_REG_RSP)
    ra = struct.unpack('<Q', mu.mem_read(rsp, 8))[0]
    mu.reg_write(UC_X86_REG_RSP, rsp + 8)
    mu.reg_write(UC_X86_REG_RAX, rax)
    mu.reg_write(UC_X86_REG_RIP, ra)


def on_code(uc, addr, size, _):
    f = stubs.get(addr)
    if f is not None:
        ret_with(f(uc))


TERRAIN_GETTER = STUB + 0x10
stubs[TERRAIN_GETTER] = lambda uc: state['terrain']
stubs[0x140153bc0] = lambda uc: 0          # component getter (Stats): none
stubs[0x140154a20] = lambda uc: 0          # component getter: none
stubs[0x142202c80] = lambda uc: 0          # entity +0x28 lookup 0x40f0fc9c: none
stubs[0x1421e74c0] = lambda uc: 0          # type-info lock: nothing to do
stubs[0x1401539f0] = lambda uc: 0          # component getter (ObjectMagicProperties): none, a normal monster
stubs[0x142bccec0] = lambda uc: alloc(max(16, uc.reg_read(UC_X86_REG_RDX)))   # the allocator: a bump heap
stubs[0x142bcce20] = lambda uc: 0          # free: nothing


def find_component(uc):
    # 0x140166100(map, out, key): out = the found entry or the map's end ([map +8], our 0).
    out = uc.reg_read(UC_X86_REG_RDX)
    key = struct.unpack('<Q', uc.mem_read(uc.reg_read(UC_X86_REG_R8), 8))[0]
    name = bytes(uc.mem_read(key, 8)).split(b'\0')[0]
    found = (name == b'Monster' and state['monster'])
    uc.mem_write(out, struct.pack('<Q', 1 if found else 0))
    return out


stubs[0x140166100] = find_component
for a in list(stubs):
    mu.hook_add(UC_HOOK_CODE, on_code, begin=a, end=a)


def on_fallback(uc, addr, size, _):
    state['fallback'] = state.get('fallback', 0) + 1


FALLBACK = 0x141edc7d0    # the older search, for a start in a body or unwalkable, or a monster's unreached goal
mu.hook_add(UC_HOOK_CODE, on_fallback, begin=FALLBACK, end=FALLBACK)


def on_unmapped(uc, access, address, size, value, _):
    print(f'unmapped {access} at {address:x} rip {uc.reg_read(UC_X86_REG_RIP):x}', file=sys.stderr)
    return False


mu.hook_add(UC_HOOK_MEM_UNMAPPED, on_unmapped)
MARK = _bump[0]    # each case allocates from here again


def q(a, v): mu.mem_write(a, struct.pack('<Q', v))
def d(a, v): mu.mem_write(a, struct.pack('<i', v))
def b(a, v): mu.mem_write(a, struct.pack('<B', v & 0xff))


class Lcg:
    """Poe2PathfinderTests.Lcg: x = x * 6364136223846793005 + 1442695040888963407 (mod 2^64), the high 31 bits."""
    def __init__(self, seed): self.x = (seed * 0x9E3779B97F4A7C15 + 1) & 0xffffffffffffffff
    def next(self, n):
        self.x = (self.x * 6364136223846793005 + 1442695040888963407) & 0xffffffffffffffff
        return (self.x >> 33) % n


def grid(seed, tiles):
    """Poe2PathfinderTests.Grid: walk values (0..5, 5 = no limit) on tiles x tiles 23-cell tiles; open ground (5) with
    rectangles of 0 (walls) and of 1..4 (narrow ground)."""
    r = Lcg(seed)
    w = h = tiles * 23
    cells = bytearray([5]) * (w * h)
    for _ in range(r.next(40) + 30):
        x0, y0, rw, rh, v = r.next(w), r.next(h), r.next(14) + 1, r.next(14) + 1, r.next(9)
        v = 0 if v >= 5 else v
        for y in range(y0, min(h, y0 + rh)):
            for x in range(x0, min(w, x0 + rw)):
                cells[y * w + x] = v
    return w, h, cells


_top = [0]


def terrain(cells, w, h, gather=3, keep=False):
    """The client's terrain for a walk grid of nibble values (one byte a cell, row by row; 5 = no limit): the tiles at
    +0x18/+0x20, the walk layers' nibble grids at +0xd0 + 0x18 * layer, the row stride +0x130, the largest blocking body
    +0x138 (0x141d1ccf0: max(size, secondary, targeting) + 1, at least 3, 0x141d18111), the tiles the bodies may be
    gathered from +0x80 (0x141ee1020 clamps to it: the whole area) and the per-tile body lists at +0x28 (0x38 bytes a
    tile, vector at +0x10). keep: it stays allocated for later searches (else the next terrain reuses its memory)."""
    _bump[0] = max(MARK, _top[0]) if keep else MARK
    tw, th = w // 23, h // 23
    T = alloc(0x400)
    mu.mem_write(T, b'\0' * 0x400)
    q(T + 0x18, tw)
    q(T + 0x20, th)
    stride = (w + 1) // 2
    nib = bytearray(stride * h)
    for y in range(h):
        row = bytes(cells[y * w:(y + 1) * w])
        ev, od = row[0::2], row[1::2] + b'\0'
        nib[y * stride:(y + 1) * stride] = bytes(e | (o << 4) for e, o in zip(ev, od))
    G = alloc(len(nib))
    mu.mem_write(G, bytes(nib))
    for layer in range(5):
        q(T + 0xd0 + 0x18 * layer, G)
        q(T + 0xd0 + 0x18 * layer + 8, G + len(nib))
    d(T + 0x130, stride)
    d(T + 0x138, gather)
    mu.mem_write(T + 0x80, struct.pack('<4i', 0, 0, tw, th))
    TL = alloc(tw * th * 0x38)
    mu.mem_write(TL, b'\0' * (tw * th * 0x38))
    q(T + 0x28, TL)
    tr = {'T': T, 'TL': TL, 'tw': tw, 'th': th, 'end': _bump[0]}
    if keep:
        _top[0] = _bump[0]
    return tr


def run(case):
    w, h, cells = grid(case['seed'], case['tiles'])
    tr = terrain(cells, w, h, case.get('gather', 3))
    return search(tr, case['start'], case['goal'], case['size'], case.get('bodies', []), monster=case.get('monster', True),
                  secondary=case.get('secondary', 0), team=case.get('team', 0), params=case, flag=case.get('flag', False),
                  smooth=case.get('smooth', False))


def search(tr, start, goal, size, bodies, monster=True, secondary=0, team=0, params=None, flag=False, smooth=False):
    """The client's 0x141edeb10 for a mover of `size` at `start` with a Move to `goal`; bodies: dicts x, y, size,
    secondary, team (1: the mover's enemies). Returns ok, reached, the waypoints (end first, as the client keeps them)
    and how often the older search 0x141edc7d0 ran."""
    _bump[0] = max(tr['end'], _top[0])
    T, TL, tw = tr['T'], tr['TL'], tr['tw']
    state['terrain'] = T
    state['monster'] = monster
    case = dict(params or {}, start=start, goal=goal, size=size, secondary=secondary, team=team, bodies=bodies)

    def positioned(cell, size, secondary, team, entity):
        P = alloc(0x600)
        mu.mem_write(P, b'\0' * 0x600)
        D = alloc(0x40)
        mu.mem_write(D, b'\0' * 0x40)
        q(P + 8, entity)
        q(P + 0x158, D)
        mu.mem_write(P + 0x1e0, struct.pack('<H', team))
        b(P + 0x1f8, size)
        b(P + 0x1f9, secondary)
        d(P + 0x444, cell[0])
        d(P + 0x448, cell[1])
        b(P + 0x269, 1)   # 0x141b95df0: not between cells
        return P

    E = alloc(0x200)
    mu.mem_write(E, b'\0' * 0x200)
    VT = alloc(0x200)
    q(VT + 0x1a8, TERRAIN_GETTER)
    OBJ = alloc(0x100)
    mu.mem_write(OBJ, b'\0' * 0x100)
    q(OBJ, VT)
    WORLD = alloc(0x200)
    mu.mem_write(WORLD, b'\0' * 0x200)
    q(OBJ + 0xa0, WORLD)   # 0x142482d70(+0xed): unset, 5
    q(E + 0x78, OBJ)
    INFO = alloc(0x40)
    mu.mem_write(INFO, b'\0' * 0x40)
    q(E + 8, INFO)
    q(INFO + 0x28, INFO + 0x30)   # component map (answered by the stub)
    P = positioned(case['start'], case['size'], case.get('secondary', 0), case.get('team', 0), E)
    q(E + 0x98, P)

    # Bodies on their tiles.
    per_tile = {}
    for o in case.get('bodies', []):
        OE = alloc(0x200)
        mu.mem_write(OE, b'\0' * 0x200)
        OP = positioned((o['x'], o['y']), o['size'], o.get('secondary', 0), o.get('team', 1), OE)
        q(OE + 0x98, OP)
        per_tile.setdefault((o['x'] // 23, o['y'] // 23), []).append(OP)
    for (tx, ty), ps in per_tile.items():
        entries = alloc(16 * len(ps))
        for i, p in enumerate(ps):
            q(entries + 16 * i, p)
            q(entries + 16 * i + 8, 0)
        t = TL + (ty * tw + tx) * 0x38
        q(t + 0x10, entries)
        q(t + 0x18, entries + 16 * len(ps))

    # Statics: the heap vector and the 17 x 17 per-tile vectors (begin = end, room for 64 bodies each); the node pool
    # starts empty (the client's keeps the nodes of earlier searches; the port treats them as never reached).
    q(HEAPVEC, HEAPBUF)
    q(HEAPVEC + 8, HEAPBUF)
    q(HEAPVEC + 0x10, HEAPBUF + 0x12100 * 16 * 4)
    for i in range(17 * 17):
        buf = TILEBUF + i * 64 * 8
        q(TILEVECS + i * 0x18, buf)
        q(TILEVECS + i * 0x18 + 8, buf)
        q(TILEVECS + i * 0x18 + 0x10, buf + 64 * 8)
    if case.get('fresh', True):
        mu.mem_write(POOL, b'\0' * 0x121000)

    GOAL = alloc(16)
    d(GOAL, case['goal'][0])
    d(GOAL + 4, case['goal'][1])
    # Params (0x141986570): min - 1, max - 1, target size byte, +0xc, LOS byte +0x10, +0x14, +0x18.
    PR = alloc(0x20)
    mu.mem_write(PR, struct.pack('<iiBxxxiBxxxii', case.get('min', 0), case.get('max', 0), case.get('tol', -1) & 0xff,
                                 1, case.get('los', 1), 0x7fffffff, 0x7fffffff))
    WP = alloc(0x88 * 8)
    CNT = alloc(8)
    REACHED = alloc(8)
    OUT8 = alloc(8)
    mu.mem_write(CNT, b'\0' * 8)
    mu.mem_write(REACHED, b'\0' * 8)
    mu.mem_write(OUT8, b'\0' * 8)

    sp = (STACK + 0x3f0000) & ~0xf
    args = [WP, CNT, REACHED, OUT8, 0, 0, 1 if case.get('smooth') else 0]
    sp -= 8 * (len(args) + 5)
    sp &= ~0xf
    sp -= 8
    q(sp, STUB)
    for i, a in enumerate(args):
        q(sp + 0x28 + 8 * i, a)
    mu.reg_write(UC_X86_REG_RSP, sp)
    mu.reg_write(UC_X86_REG_RCX, GOAL)
    mu.reg_write(UC_X86_REG_RDX, E)
    mu.reg_write(UC_X86_REG_R8, PR)
    mu.reg_write(UC_X86_REG_R9, 1 if case.get('flag') else 0)
    state['fallback'] = 0
    try:
        mu.emu_start(0x141edeb10, STUB, timeout=600_000_000)
    finally:
        for (tx, ty) in per_tile:   # the bodies are this search's
            mu.mem_write(TL + (ty * tw + tx) * 0x38 + 0x10, b'\0' * 16)
    rax =mu.reg_read(UC_X86_REG_RAX) & 0xff
    n = struct.unpack('<Q', mu.mem_read(CNT, 8))[0]
    pts = [struct.unpack('<ii', mu.mem_read(WP + 8 * i, 8)) for i in range(n)]
    return {'ok': rax, 'reached': mu.mem_read(REACHED, 1)[0], 'path': [list(p) for p in pts],
            'fallback': state['fallback']}


def cases(count, seed):
    r = Lcg(seed)
    out = []
    for i in range(count):
        tiles = 6
        w = tiles * 23
        c = {'seed': seed * 1000 + i, 'tiles': tiles, 'size': r.next(4), 'monster': True, 'gather': 3 + r.next(5),
             'start': [r.next(w - 40) + 20, r.next(w - 40) + 20]}
        ang = r.next(360)
        import math
        dist = r.next(45) + 1
        c['goal'] = [c['start'][0] + int(round(math.cos(ang) * dist)), c['start'][1] + int(round(math.sin(ang) * dist))]
        nb = r.next(6)
        c['bodies'] = [{'x': c['start'][0] + r.next(50) - 25, 'y': c['start'][1] + r.next(50) - 25, 'size': r.next(5),
                        'secondary': r.next(5), 'team': 1} for _ in range(nb)]
        out.append(c)
    return out


NL = chr(10)


def embed():
    """A few cases of every outcome (reached or not, corners or straight, which search) from 3000 of seed 2."""
    picked, seen = [], {}
    for c in cases(3000, 2):
        c['out'] = run(c)
        o = c['out']
        key = (o['ok'], o['reached'], len(o['path']) > 2, o['fallback'])
        if seen.get(key, 0) < 25:
            seen[key] = seen.get(key, 0) + 1
            picked.append({k: c[k] for k in ('seed', 'tiles', 'size', 'gather', 'start', 'goal', 'bodies', 'out')})
    body = json.dumps(picked, separators=(',', ':'))
    out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'tests', 'GameServer.Core.Tests',
                       'Poe2PathfinderVectors.cs')
    head = ('namespace GameServer.Core.Tests;' + NL + NL +
            '/// <summary>Generated by scripts/re/poe2/pathfind_vectors.py cs (see <see cref="Poe2PathfinderTests"/>): ' +
            f'{len(picked)} cases, the client search run under an emulator.</summary>' + NL +
            'static class Poe2PathfinderVectors' + NL + '{' + NL + '    public const string Json = """' + NL)
    rows, i = [], 0
    while i < len(body):   # break after a comma, never inside a number
        j = body.find(',', i + 150)
        j = len(body) if j < 0 else j + 1
        rows.append(body[i:j])
        i = j
    with open(out, 'w', newline=NL) as f:
        f.write(head + NL.join(rows) + NL + '""";' + NL + '}' + NL)


if __name__ == '__main__' and len(sys.argv) > 1 and sys.argv[1] == 'cs':
    embed()
elif __name__ == '__main__':
    count = int(sys.argv[1]) if len(sys.argv) > 1 else 50
    seed = int(sys.argv[2]) if len(sys.argv) > 2 else 1
    res = []
    for c in cases(count, seed):
        try:
            c['out'] = run(c)
        except Exception as e:
            c['error'] = str(e)
        res.append(c)
    if len(sys.argv) > 3:
        with open(sys.argv[3], 'w') as f:
            json.dump(res, f)
    else:
        json.dump(res, sys.stdout)
