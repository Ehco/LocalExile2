"""The stats a range of client code reads: every `mov edx, <imm>` whose immediate is a Stats id (row + 1, as
`dodge_roll_travel_distance` 0x57fa) followed within a few instructions by a call, with the stat's name.

    python scripts/re/poe2/stat_reads.py <hex start> <hex end> [...]     (POE2_EXE, POE2_BUNDLES)

Used to read which stats an action class (ShieldCharge, TableCharge, DashToTarget, LeapSlam, Teleport ...) consults.
"""
import sys

import dat
import pe2
from pe2 import fmt, md

names = [r['Id'] for r in dat.table('Stats')]
args = [int(a, 16) for a in sys.argv[1:]]
for start, end in zip(args[::2], args[1::2]):
    insns = list(md.disasm(pe2.read(start, end - start), start))
    for k, i in enumerate(insns):
        if i.mnemonic == 'mov' and i.op_str.startswith(('edx, 0x', 'r8d, 0x', 'edx, ', 'r8d, ')):
            try:
                v = int(i.op_str.split(', ')[1], 0)
            except ValueError:
                continue
            if not 0x40 < v <= len(names):
                continue
            if any(j.mnemonic == 'call' for j in insns[k + 1:k + 5]):
                print(f'{fmt(i):60s} {names[v - 1]}')
