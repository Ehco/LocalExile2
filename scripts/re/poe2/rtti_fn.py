"""Names client functions from the lambdas they wrap in std::function (the exe keeps the lambdas' type_info for
std::function's target_type, not the classes' RTTI).

    python scripts/re/poe2/rtti_fn.py <substring>...

For each `.?AV<lambda_N>@...` type name holding a substring: its TypeDescriptor, the leaf `lea rax, [TD]; ret` that
returns it (the _Func_impl's target_type slot), the _Func_impl vtable holding that leaf, the vtable's first slots
(the call operator is among them), and every function that references the vtable: the function named in the lambda's
name (e.g. `Stop@Positioned@Components@Game` builds `<lambda_1>@?1??Stop@...`).
"""
import re
import struct
import sys

import numpy as np

import pe2
from pe2 import BASE, _text, _tv, _tvs, confirm, fmt, func_bounds

_rd = pe2.SECTIONS['.rdata']
_q = np.frombuffer(pe2.data, dtype='<u8', count=_rd[3] // 8, offset=_rd[2])
_LO = BASE + _rd[0]
_HI = BASE + pe2.SECTIONS['.data'][0] + pe2.SECTIONS['.data'][1]


def _index():
    """(target, disp-field VA) of every rip-relative disp32 that ends an instruction (lea/mov: no trailing
    immediate) and points into .rdata/.data, sorted by target."""
    tg, ps = [], []
    step = 1 << 22
    for s in range(0, _tvs - 4, step):
        e = min(s + step, _tvs - 4)
        b = _text[s:e + 4].astype(np.int64)
        n = e - s
        d = b[0:n] | (b[1:n + 1] << 8) | (b[2:n + 2] << 16) | (b[3:n + 3] << 24)
        d = np.where(d >= 1 << 31, d - (1 << 32), d)
        pos = BASE + _tv + s + np.arange(n, dtype=np.int64)
        t = pos + 4 + d
        k = (t >= _LO) & (t < _HI)
        tg.append(t[k]); ps.append(pos[k])
    tg = np.concatenate(tg); ps = np.concatenate(ps)
    o = np.argsort(tg, kind='stable')
    return tg[o], ps[o]


_TG, _PS = _index()


def qword_hits(value):
    return [BASE + _rd[0] + int(i) * 8 for i in np.nonzero(_q == value)[0]]


def refs(target):
    lo, hi = np.searchsorted(_TG, target), np.searchsorted(_TG, target, 'right')
    out = []
    for dva in _PS[lo:hi].tolist():
        insn = confirm(dva, target)
        if insn and insn.address not in [i.address for i in out]:
            out.append(insn)
    return out


def locate(sub):
    for m in re.finditer(rb'\.\?AV<lambda_[ -~]*?' + re.escape(sub.encode()) + rb'[ -~]*', pe2.data):
        name = m.group().decode('latin1')
        td = pe2.va(m.start()) - 0x10
        print(f'== {name[:170]}\n   TypeDescriptor {td:x}')
        for insn in refs(td):
            leaf = insn.address
            if pe2.read(leaf - 1, 1) == b'\x48':  # confirm() can land on the lea after its REX.W prefix
                leaf -= 1
            for slot in qword_hits(leaf):
                # The vtable start is the nearest referenced qword at or before the slot.
                for k in range(0, 12):
                    vt = slot - 8 * k
                    users = refs(vt)
                    if users:
                        slots = struct.unpack('<8Q', pe2.read(vt, 64))
                        print(f'   target_type {leaf:x} at slot {k}; vtable {vt:x}:', ' '.join(f'{s:x}' for s in slots))
                        for u in users:
                            fb = func_bounds(u.address)
                            print(f'     {fmt(u)}  func={fb[0]:x}' if fb else '     ' + fmt(u))
                        break


if __name__ == '__main__':
    for s in sys.argv[1:]:
        locate(s)
