"""The client's action registry: every ActionTypes name the client registers (0x14198dcd0, build 26744644) with the
factory that builds its action and the resource-list function next to it.

    python scripts/re/poe2/action_registry.py [name ...]      (POE2_EXE: the unpatched client)

The registration sites are `lea rax, <factory>; mov [rbp-0x10], rax; ... lea rcx, <name>; call 0x14198dcd0`
(PORTING-POE2.md, "Released effects": DelayedBlast at 0x1413e9bfe). Prints name, call site, factory, other lea'd code.
"""
import sys

import numpy as np

import pe2
from pe2 import BASE, SECTIONS, md

REGISTRY = 0x14198dcd0

v, vs, r, rs = SECTIONS['.text']
text = np.frombuffer(pe2.data, dtype=np.uint8, count=rs, offset=r)
calls = np.nonzero(text[:-5] == 0xE8)[0]
rel = (text[calls + 1].astype(np.int64) | (text[calls + 2].astype(np.int64) << 8) | (text[calls + 3].astype(np.int64) << 16)
       | (text[calls + 4].astype(np.int64) << 24))
rel = np.where(rel >= 1 << 31, rel - (1 << 32), rel)
site_va = BASE + v + calls
hits = site_va[(site_va + 5 + rel) == REGISTRY]


def cstr(addr):
    try:
        b = pe2.read(addr, 96)
    except ValueError:
        return None
    s = b.split(b'\0')[0]
    return s.decode('ascii') if s and all(32 <= c < 127 for c in s) else None


want = set(sys.argv[1:])
for site in hits.tolist():
    insns = list(md.disasm(pe2.read(site - 0x48, 0x48 + 5), site - 0x48))
    name, code = None, []
    for i in insns:
        if i.mnemonic == 'lea' and '[rip' in i.op_str:
            tgt = i.address + i.size + int(i.op_str.split('rip + ')[1].rstrip(']'), 16) if 'rip + ' in i.op_str \
                else i.address + i.size - int(i.op_str.split('rip - ')[1].rstrip(']'), 16)
            if i.op_str.startswith('rcx'):
                name = cstr(tgt)
            elif i.op_str.startswith('rax'):
                code.append(tgt)
    # The factory and resource list stored for this call (the last two lea rax before it).
    if name and (not want or name in want):
        print(f'{name:32s} site {site:x}  code ' + ' '.join(f'{c:x}' for c in code[-2:]))
