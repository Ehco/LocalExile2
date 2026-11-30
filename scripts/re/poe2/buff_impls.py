"""The client's buff Implementation registry (BuffDefinitions.Implementation -> factory) and what each implementation
reads of the add-buff message's trailing u32 list (S->C 0x1eb, buff +0xa0; build 26744644, PORTING-POE2.md "Contagion
crash").

    python scripts/re/poe2/buff_impls.py [Implementation ...]

0x141dc3180 (the Buffs component's add) hashes the row's Implementation string (FNV-1a over the UTF-16 bytes) and looks
it up in the registry 0x141d7f070; a hit calls the entry's +0x30 factory with the new buff. Registrations are
`0x141d84680(registry, &out, name)` followed by a store of the (factory, 0x14010c9b0) pair at the entry's +0x30.
For each factory the script follows its direct calls (depth 3) and every vtable it stores, and lists the dword
offsets read from `[x + 0xa0]` (the buff's copy of the list, moved there by 0x141d7f180), so the length the
implementation needs is known. Heuristic: a register that holds `[r + 0xa0]` is taken as the list in that function.
"""
import re
import struct
import sys

import numpy as np

from pe2 import BASE, _text, _tv, _tvs, disasm, func_bounds, md, read, confirm, rip_refs, rip_target

REGISTER = 0x141d84680
NOP = 0x14010c9b0


def _calls_to(target):
    n = _tvs - 5
    e8 = np.nonzero(_text[:n] == 0xE8)[0]
    rel = (_text[e8 + 1].astype(np.int64) | _text[e8 + 2].astype(np.int64) << 8 | _text[e8 + 3].astype(np.int64) << 16
           | _text[e8 + 4].astype(np.int64) << 24)
    rel = np.where(rel >= 1 << 31, rel - (1 << 32), rel)
    dst = BASE + _tv + e8 + 5 + rel
    return [BASE + _tv + int(e8[i]) for i in np.nonzero(dst == target)[0]]


def _wstr(t):
    return read(t, 200).decode('utf-16le', 'replace').split('\x00')[0]


def registrations():
    """{Implementation name: factory}. A registration names its string with `lea rdx` just before the call; a few
    helpers (one per templated class, e.g. 0x141661570) take the name in rcx instead: their callers' `lea rcx` names it."""
    out = {}
    for site in _calls_to(REGISTER):
        fb = func_bounds(site)
        if not fb:
            continue
        ins = list(disasm(fb[0], site + 5))
        name = factory = None
        for x in reversed(ins[-10:]):
            t = rip_target(x)
            if x.mnemonic == 'lea' and t and x.op_str.startswith('rdx') and t > 0x143000000:
                name = _wstr(t)
                break
        for x in reversed(ins):
            t = rip_target(x)
            if x.mnemonic == 'lea' and t and x.op_str.startswith('rax') and 0x140000000 < t < 0x143000000 and t != NOP:
                factory = t
                break
        if name:
            out[name] = factory
            continue
        # A helper taking the name in rcx: each caller's last `lea rcx, [string]` before the call.
        for call in _calls_to(fb[0]):
            cfb = func_bounds(call)
            if not cfb:
                continue
            for x in reversed(list(disasm(max(cfb[0], call - 0x20), call + 5))):
                t = rip_target(x)
                if x.mnemonic == 'lea' and t and x.op_str.startswith('rcx') and t > 0x143000000:
                    out[_wstr(t)] = factory
                    break
    return out


VERBOSE = False
_starts = None


def _vtable_start(a):
    """Whether an instruction takes the .rdata address a (a lea of a vtable). The client is built without RTTI
    locators between vtables, so a vtable ends where the next one some code takes begins."""
    global _starts
    if _starts is None:
        _starts = {}
        for d, _, t in rip_refs(0x143300000, 0x143700000):
            _starts.setdefault(t, []).append(d)
    return any(confirm(d, a) for d in _starts.get(a, []))


def _reg64(r):
    """rax for eax / ax / al, r8 for r8d / r8w / r8b."""
    m = re.match(r'r(\d+)[dwb]?$', r)
    if m:
        return f'r{m.group(1)}'
    base = {'al': 'ax', 'bl': 'bx', 'cl': 'cx', 'dl': 'dx', 'sil': 'si', 'dil': 'di', 'bpl': 'bp'}.get(r, r)
    return 'r' + base[-2:] if len(base) >= 2 else r


def list_reads(fn, depth=3, seen=None, path=()):
    seen = seen if seen is not None else set()
    path = path + (fn,)
    if fn in seen or depth < 0:
        return set()
    seen.add(fn)
    fb = func_bounds(fn)
    insns = list(disasm(*fb)) if fb else list(md.disasm(read(fn, 0x300), fn))
    found, lists = set(), set()
    for x in insns:
        text = f'{x.mnemonic} {x.op_str}'
        m = re.match(r'mov (\w+), qword ptr \[(\w+) \+ 0xa0\]', text)
        if m:
            lists.add(m.group(1))
            continue
        m = re.match(r'mov \w+, dword ptr \[(\w+)(?: \+ (0x[0-9a-f]+|\d+))?\]', text)
        if m and m.group(1) in lists:
            found.add(int(m.group(2) or '0', 0))
            if VERBOSE:
                print(f'    {x.address:x}: {text}  (in {fn:x}, via {" > ".join(f"{p:x}" for p in path)})')
        if re.match(r'(mov|lea|xor|movzx|movsxd) (\w+),', text):
            lists.discard(_reg64(re.match(r'\w+ (\w+),', text).group(1)))   # written: no longer the list
        if x.mnemonic == 'call' and x.op_str.startswith('0x'):
            t = int(x.op_str, 16)
            if 0x140000000 < t < 0x143000000:
                found |= list_reads(t, depth - 1, seen, path)
        if x.mnemonic == 'lea':
            t = rip_target(x)
            if t and 0x143300000 < t < 0x143700000:   # a vtable a constructor stores: follow its slots
                for k in range(40):
                    slot = struct.unpack('<Q', read(t + 8 * k, 8))[0]
                    if not 0x140000000 < slot < 0x143000000 or (k and _vtable_start(t + 8 * k)):
                        break   # not code, or the next vtable: this one ends
                    if slot != NOP:
                        found |= list_reads(slot, depth - 1, seen, path + (t,))
        if not fb and x.mnemonic in ('ret', 'jmp'):
            break
    return found


def needs(name, regs=None):
    """The u32 count the trailing list must have for this Implementation (0: not read), or None when unregistered."""
    regs = regs if regs is not None else registrations()
    f = regs.get(name)
    if f is None:
        return None
    reads = list_reads(f)
    return max(reads) // 4 + 1 if reads else 0


if __name__ == '__main__':
    args = sys.argv[1:]
    if args and args[0] == '-v':
        VERBOSE, args = True, args[1:]
    regs = registrations()
    for n in args or sorted(regs):
        f = regs.get(n)
        if f is None:
            print(f'{n}: not registered')
            continue
        reads = sorted(list_reads(f))
        print(f'{n}: factory {f:x}, list reads {[hex(r) for r in reads]} -> {max(reads) // 4 + 1 if reads else 0} u32')
