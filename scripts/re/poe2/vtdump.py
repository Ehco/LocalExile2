"""Finds the vtable holding a slot address and dumps it: the start (the nearest qword at or before the slot that code
references with lea/mov), each slot's index (byte offset) and function, and the functions that reference the start
(constructors/destructors of the class).

    python scripts/re/poe2/vtdump.py <hex slot va or function va> [max slots, default 120]

Given a function VA instead of a slot, every .rdata qword equal to it is used.
"""
import struct
import sys

import pe2
from pe2 import fmt, func_bounds
from rtti_fn import qword_hits, refs

TEXT_LO = pe2.BASE + pe2.SECTIONS['.text'][0]
TEXT_HI = TEXT_LO + pe2.SECTIONS['.text'][1]


def is_code(q):
    return TEXT_LO <= q < TEXT_HI


def dump(slot, nmax):
    start = None
    for k in range(0, 400):
        a = slot - 8 * k
        if not is_code(struct.unpack('<Q', pe2.read(a, 8))[0]):
            break
        if refs(a):
            start = a
            break
    if start is None:
        print(f'  no referenced start found before {slot:x}')
        return
    print(f'== vtable {start:x} (slot {slot:x} is +0x{slot - start:x})')
    for u in refs(start):
        fb = func_bounds(u.address)
        print(f'   ref {fmt(u)}  func={fb[0]:x}' if fb else f'   ref {fmt(u)}')
    for i in range(nmax):
        q = struct.unpack('<Q', pe2.read(start + 8 * i, 8))[0]
        if not is_code(q):
            break
        if i and refs(start + 8 * i):
            print(f'   (next vtable at +0x{8 * i:x})')
            break
        print(f'   +0x{8 * i:03x} {q:x}')


a = int(sys.argv[1], 16)
n = int(sys.argv[2]) if len(sys.argv) > 2 else 120
if is_code(a):
    for s in qword_hits(a):
        dump(s, n)
else:
    dump(a, n)
