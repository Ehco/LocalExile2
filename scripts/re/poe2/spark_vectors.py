"""Runs the client's own RNG and geometry functions (Steam build 26744644) under unicorn and prints the test vectors of
tests/GameServer.Core.Tests/SparkPathPoe2Tests.cs (PORTING-POE2.md, "Spark's sparks") and ProjectilesPoe2Tests.cs (the
fan step, the facing and the line stepper: "Projectile flight and collision"). Needs unicorn and pefile; the exe
is POE2_EXE (default: the Steam install).

    python scripts/re/poe2/spark_vectors.py > vectors.json
"""
import json
import os
import struct
import sys

import pefile
from unicorn import Uc, UC_ARCH_X86, UC_MODE_64, UcError
from unicorn.x86_const import *

EXE = os.environ.get('POE2_EXE', r'C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\PathOfExileSteam.exe')
BASE = 0x140000000
pe = pefile.PE(EXE, fast_load=True)
mu = Uc(UC_ARCH_X86, UC_MODE_64)
size = (pe.OPTIONAL_HEADER.SizeOfImage + 0xfff) & ~0xfff
mu.mem_map(BASE, size)
mu.mem_write(BASE, pe.header)
for s in pe.sections:
    data = s.get_data()
    mu.mem_write(BASE + s.VirtualAddress, data[:max(0, min(len(data), s.Misc_VirtualSize or len(data)))])
STACK, HEAP, RET = 0x10000000, 0x20000000, 0x30000000
mu.mem_map(STACK, 0x100000)
mu.mem_map(HEAP, 0x100000)
mu.mem_map(RET, 0x1000)
mu.mem_write(RET, b'\xc3')


def call(fn, rcx=0, rdx=0, r8=0, r9=0, xmm=(), stack_args=()):
    sp = STACK + 0x80000
    sp -= 8 * (len(stack_args) + 8)
    sp &= ~0xf
    for i, a in enumerate(stack_args):
        mu.mem_write(sp + 0x28 + 8 * i, struct.pack('<Q', a))
    mu.mem_write(sp, struct.pack('<Q', RET))
    mu.reg_write(UC_X86_REG_RSP, sp)
    for reg, v in ((UC_X86_REG_RCX, rcx), (UC_X86_REG_RDX, rdx), (UC_X86_REG_R8, r8), (UC_X86_REG_R9, r9)):
        mu.reg_write(reg, v)
    for i, v in enumerate(xmm):
        if v is None: continue
        mu.reg_write(UC_X86_REG_XMM0 + i, struct.unpack('<I', struct.pack('<f', v))[0])
    mu.emu_start(fn, RET, timeout=10_000_000)
    rax = mu.reg_read(UC_X86_REG_RAX)
    x0 = mu.reg_read(UC_X86_REG_XMM0) & 0xffffffff
    return rax, struct.unpack('<f', struct.pack('<I', x0))[0], x0


def f32bits(v): return struct.unpack('<I', struct.pack('<f', v))[0]


out = {}
RNG = HEAP          # {counter, s0..s3}
KEY = HEAP + 0x100
DIST = HEAP + 0x200
ENG = HEAP + 0x300

keys = [[0xffff, 2, 0, 0x1000], [0xffff, 3, 0, 0x1000], [0x8001, 7, 2, 0x1234]]
out['seeds'] = []
for key in keys:
    mu.mem_write(RNG, b'\0' * 0x20)
    mu.mem_write(KEY, struct.pack('<4I', *key))
    call(0x1415deb00, RNG, KEY)
    state = list(struct.unpack('<5I', mu.mem_read(RNG, 20)))
    # raw outputs through 0x1404eeb30 (engine {rng, 32 bits, mask})
    mu.mem_write(ENG, struct.pack('<QII', RNG, 32, 0xffffffff))
    raw = [call(0x1404eeb30, ENG)[0] & 0xffffffff for _ in range(8)]
    out['seeds'].append({'key': key, 'state': state[1:], 'raw': raw})

# Uniform floats from a seeded generator, in the order Spark's start draws them.
def uniform(lo, hi):
    call(0x1404fd600, DIST, xmm=(None, lo, hi))
    _, f, bits = call(0x1404fe230, DIST, RNG)
    return bits

mu.mem_write(RNG, b'\0' * 0x20)
mu.mem_write(KEY, struct.pack('<4I', *keys[0]))
call(0x1415deb00, RNG, KEY)
seq = []
for lo, hi in [(2.0, 2.0), (10.0, 15.0), (0.8, 1.2), (0.0, 6.2831855), (-0.7853982, 0.7853982), (0.0, 1.3), (0.5, 0.9)]:
    seq.append([f32bits(lo), f32bits(hi), uniform(lo, hi)])
ints = [call(0x1404ff0d0, 0, RNG, 0, 99)[0] & 0xffffffff for _ in range(5)]
out['uniform'] = {'key': keys[0], 'draws': seq, 'range0_99': ints}

# Segment distance 0x1421a6830(out, &p, &a, &b, &closest)
PT = HEAP + 0x400
cases = [((5, 7), (-100, 3), (100, -4)), ((0, 0), (3, -50), (3, 50)), ((12, 30), (-40, -40), (60, 60)), ((200, 1), (-100, 0), (100, 0)), ((-7, 19), (-500, 2), (500, -1))]
out['segdist'] = []
for p, a, b in cases:
    mu.mem_write(PT, struct.pack('<6i', *p, *a, *b))
    call(0x1421a6830, PT + 0x40, PT, PT + 8, PT + 16, stack_args=[PT + 0x60])
    num, den = struct.unpack('<qq', mu.mem_read(PT + 0x40, 16))
    out['segdist'].append({'p': p, 'a': a, 'b': b, 'num': num, 'den': den})

# Vector scale 0x14016cb70(&v, &out, xmm2=f) and normalize 0x14016cc10
out['scale'] = []
for v, f in [((7, -3), 1.7), ((-13, 5), 0.5), ((3, 4), 2.6), ((-1, -1), 0.5)]:
    mu.mem_write(PT, struct.pack('<2i', *v))
    call(0x14016cb70, PT, PT + 8, xmm=(None, None, f))
    out['scale'].append({'v': v, 'f': f32bits(f), 'out': list(struct.unpack('<2i', mu.mem_read(PT + 8, 8)))})
out['normalize'] = []
for v, f in [((7, -3), 500.0), ((-13, 5), -500.0), ((3, 4), 0.7), ((0, 0), 5.0)]:
    mu.mem_write(PT, struct.pack('<2i', *v))
    call(0x14016cc10, PT, PT + 8, xmm=(None, None, f))
    out['normalize'].append({'v': v, 'f': f32bits(f), 'out': list(struct.unpack('<2i', mu.mem_read(PT + 8, 8)))})

# CRT trig (cos 0x142c54f00, sin 0x142c55400, atan2 0x142c54b08) against the values Spark feeds them.
out['trig'] = []
for v in [0.3, 1.2345, 2.9, 4.4, 5.9, -0.6, 6.2]:
    try:
        c = call(0x142c54f00, xmm=(v,))[2]
        s = call(0x142c55400, xmm=(v,))[2]
        out['trig'].append({'x': f32bits(v), 'cos': c, 'sin': s})
    except UcError as e:
        out['trig'].append({'x': f32bits(v), 'error': str(e)})
out['atan2'] = []
for y, x in [(3.0, 4.0), (-5.0, 2.0), (0.0, -1.0), (-7.0, -9.0), (0.4, 0.9)]:
    try:
        out['atan2'].append({'y': f32bits(y), 'x': f32bits(x), 'r': call(0x142c54b08, xmm=(y, x))[2]})
    except UcError as e:
        out['atan2'].append({'y': f32bits(y), 'x': f32bits(x), 'error': str(e)})

# The fan's step 0x141b15b40(xmm0 a, xmm1 m, xmm3 distance, n, fixed degrees, minimum radians) (Poe2Projectiles.FanStep).
out['fanstep'] = []
for a, m, d, n, fixed, minimum in [(60.0, 1.0, 150.0, 4, 0, 0.0), (60.0, 1.0, 652.0, 5, 0, 0.0), (60.0, 1.5, 40.0, 3, 0, 0.0),
                                   (60.0, 1.0, 1000.0, 2, 0, 0.5235988), (80.0, 1.0, 150.0, 7, 0, 0.0), (60.0, 1.0, 150.0, 5, 30, 0.0),
                                   (60.0, 1.0, 150.0, 5, -1, 0.0), (60.0, 3.0, 10.0, 12, 0, 0.0)]:
    try:
        bits = call(0x141b15b40, xmm=(a, m, None, d), stack_args=[n, fixed & 0xffffffff, f32bits(minimum)])[2]
        out['fanstep'].append({'a': f32bits(a), 'm': f32bits(m), 'd': f32bits(d), 'n': n, 'fixed': fixed, 'min': f32bits(minimum), 'step': bits})
    except UcError as e:
        out['fanstep'].append({'a': f32bits(a), 'n': n, 'error': str(e)})

# The facing 0x141de9a10's arithmetic: atan2f (0x142c54b08) + π/2, fmodf 0x1409d3650 by 2π (Poe2Projectiles.Facing).
out['facing'] = []
for dy, dx in [(0, 30), (5, -7), (-12, -3), (40, 1), (-1, 25), (0, -9)]:
    try:
        r = call(0x142c54b08, xmm=(float(dy), float(dx)))[1]
        r = struct.unpack('<f', struct.pack('<f', r + struct.unpack('<f', struct.pack('<I', 0x3fc90fdb))[0]))[0]
        f = call(0x1409d3650, xmm=(r, struct.unpack('<f', struct.pack('<I', 0x40c90fdb))[0]))[2]
        out['facing'].append({'dx': dx, 'dy': dy, 'fmod': f})
    except UcError as e:
        out['facing'].append({'dx': dx, 'dy': dy, 'error': str(e)})

# The line stepper: 0x141ed6ca0(state, start cell, no z, end cell, no z, speed) then 0x141ed72b0 once per cell, the
# state's time forced to one step (+0x88 = +0x84) (Poe2Projectiles.LineCells).
STEP = HEAP + 0x800
out['line'] = []
for (sx, sy), (ex, ey) in [((100, 100), (114, 103)), ((100, 100), (97, 112)), ((50, 60), (40, 55)), ((7, 7), (7, 20)),
                           ((200, 200), (189, 211)), ((30, 30), (45, 38)), ((300, 120), (286, 106))]:
    mu.mem_write(STEP, b'\0' * 0x100)
    call(0x141ed6ca0, STEP, (sx & 0xffffffff) | (sy & 0xffffffff) << 32, 0x7fffffff, (ex & 0xffffffff) | (ey & 0xffffffff) << 32,
         stack_args=[0x7fffffff, f32bits(92.0), 0])
    cells = []
    for _ in range(max(abs(ex - sx), abs(ey - sy))):
        mu.mem_write(STEP + 0x88, bytes(mu.mem_read(STEP + 0x84, 4)))
        call(0x141ed72b0, STEP, PT, PT + 8)
        cells.append(list(struct.unpack('<2i', mu.mem_read(PT, 8))))
    out['line'].append({'from': [sx, sy], 'to': [ex, ey], 'cells': cells})

# A projectile aimed at the caster's own cell (0x141b1a03a in the fire 0x141b19bd0): a TinyMT32 seeded by the inlined
# 5-word init_by_array 0x140bf0170 from {sequence +0x122, clone index +0x124, hit count +0x5a0, repeats +0x398, the
# caster's id}, one float in [0, 6.28318] (0x1436232a8) through 0x1404fd600 / 0x1404fe230, then the target cell moves by
# -trunc(sin * -60), -trunc(cos * -60) (0x140225680 = sinf 0x142c55400, 0x140225670 = cosf 0x142c54f00, 0x143624a08 = -60)
# (Poe2Projectiles.OwnCellAim).
TWO_PI_ISH = struct.unpack('<f', mu.mem_read(0x1436232a8, 4))[0]
MINUS_60 = struct.unpack('<f', mu.mem_read(0x143624a08, 4))[0]
out['owncell'] = []
for key in [[0xffff, 0, 0, 0, 0x1000], [0xffff, 0, 0, 0, 0x2a], [0xffff, 0, 0, 0, 0x12345], [0x8001, 0, 0, 2, 0x77], [0xffff, 3, 1, 0, 0x1000]]:
    mu.mem_write(RNG, b'\0' * 0x20)
    mu.mem_write(KEY, struct.pack('<5I', *key))
    call(0x140bf0170, RNG, KEY)
    state = list(struct.unpack('<4I', mu.mem_read(RNG + 4, 16)))
    call(0x1404fd600, DIST, xmm=(None, 0.0, TWO_PI_ISH))
    _, angle, angle_bits = call(0x1404fe230, DIST, RNG)
    s = call(0x142c55400, xmm=(angle,))[1]
    c = call(0x142c54f00, xmm=(angle,))[1]
    sx = struct.unpack('<f', struct.pack('<f', s * MINUS_60))[0]
    cy = struct.unpack('<f', struct.pack('<f', c * MINUS_60))[0]
    out['owncell'].append({'key': key, 'state': state, 'angle': angle_bits, 'dx': -int(sx), 'dy': -int(cy)})

json.dump(out, sys.stdout, indent=1)
