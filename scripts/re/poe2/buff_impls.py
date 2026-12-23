"""The client's buff Implementation registry (BuffDefinitions.Implementation -> factory) and what each implementation
reads of the add-buff message's trailing u32 list (S->C 0x1eb, buff +0xa0; build 27491293, PORTING-POE2.md "Contagion
crash" and "Buff list lengths on 1.0").

    python scripts/re/poe2/buff_impls.py [Implementation ...]

0x1420cc920 (the Buffs component's add) hashes the row's Implementation string (FNV-1a over the UTF-16 bytes) and looks
it up in the registry 0x1420b7f20; a hit calls the entry's +0x30 factory with the new buff. Registrations are
`REGISTER(registry, &out, &name)` followed by a store of the (factory, NOP) pair at the entry's +0x30.
For each factory the script follows its direct calls (depth 3) and every vtable it stores, and lists the dwords
read from `[x + 0xa0]` (the buff's copy of the list), so the length the implementation needs is known. Heuristic: a
register that holds `[r + 0xa0]` is taken as the list in that function. It can count another object's field too; a
buff is then withheld that need not be. A read that a check of the list's length (its end is at +0xa8) skips for an
empty list is no need (Chill, Ghostflame).

The two addresses are of one build. After a client update registrations() finds nothing and stops: take the string
"ContagionDebuff" in .rdata, the function that names it with `lea rdx`, and there the last call before the store at
+0x30 (REGISTER) and the second `lea rax` (NOP).
"""
import bisect
import re
import struct
import sys

import numpy as np

from pe2 import (BASE, SECTIONS, _begins, _pd, _text, _tv, _tvs, confirm, disasm, func_bounds, md, read, rip_refs,
                 rip_target)

REGISTER = 0x1420bd900
NOP = 0x140132d40
MIN_REGISTRATIONS = 100   # build 26744644 had 198
TEXT, RDATA = [(BASE + SECTIONS[name][0], BASE + SECTIONS[name][0] + SECTIONS[name][1]) for name in ('.text', '.rdata')]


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


def _code(a):
    return TEXT[0] <= a < TEXT[1]


def _rdata(x):
    """The .rdata address a `lea` takes, or None."""
    t = rip_target(x) if x.mnemonic == 'lea' else None
    return t if t and RDATA[0] <= t < RDATA[1] else None


def registrations():
    """{Implementation name: factory}. Before each registration the function takes the factory's and the name's address
    with `lea rax` and `lea rdx`; one function can register many. A few helpers (one per templated class, e.g.
    0x14189f8c0) take the name in rcx instead: their callers' `lea rcx` names it."""
    out = {}
    for start, end in sorted({func_bounds(site) for site in _calls_to(REGISTER)} - {None}):
        name = factory = None
        for x in disasm(start, end):
            t = rip_target(x) if x.mnemonic == 'lea' else None
            if t and x.op_str.startswith('rax') and _code(t) and t != NOP:
                factory = t
            elif _rdata(x) and x.op_str.startswith('rdx'):
                name = _wstr(t)
            if x.mnemonic != 'call' or x.op_str != hex(REGISTER):
                continue
            if name:
                out[name] = factory
                name = None
                continue
            # A helper taking the name in rcx: each caller's last `lea rcx, [string]` before the call.
            for call in _calls_to(start):
                bounds = func_bounds(call)
                before = [y for y in disasm(*bounds) if call - 0x20 <= y.address < call] if bounds else []
                named = [y for y in before if _rdata(y) and y.op_str.startswith('rcx')]
                if named:
                    out[_wstr(rip_target(named[-1]))] = factory
    if len(out) < MIN_REGISTRATIONS:
        raise SystemExit(f'Only {len(out)} buff implementations found in the client: REGISTER and NOP are for another '
                         'build (see the top of buff_impls.py). Nothing was measured.')
    return out


VERBOSE = False
VTABLE_SLOTS = 80
VOLATILE = {'rax', 'rcx', 'rdx', 'r8', 'r9', 'r10', 'r11'}   # a call may change them
_starts = None


def _vtable_start(a):
    """Whether an instruction takes the .rdata address a (a lea of a vtable). The client is built without RTTI
    locators between vtables, so a vtable ends where the next one some code takes begins."""
    global _starts
    if _starts is None:
        _starts = {}
        for d, _, t in rip_refs(*RDATA):
            _starts.setdefault(t, []).append(d)
    return any(confirm(d, a) for d in _starts.get(a, []))


def _function(fn):
    """(start, end) of the function at fn with the fragments that continue it: the compiler splits a long function into
    several .pdata entries, each but the first marked as chained (UNW_FLAG_CHAININFO) and starting where the last ends."""
    fb = func_bounds(fn)
    if not fb:
        return None
    start, end = fb
    i = bisect.bisect_right(_begins, start - BASE)
    while i < len(_begins) and _begins[i] == end - BASE and read(BASE + int(_pd[i, 2]), 1)[0] >> 3 & 4:
        end = BASE + int(_pd[i, 1])
        i += 1
    return start, end


def _reg64(r):
    """rax for eax / ax / al, r8 for r8d / r8w / r8b."""
    m = re.match(r'r(\d+)[dwb]?$', r)
    if m:
        return f'r{m.group(1)}'
    base = {'al': 'ax', 'bl': 'bx', 'cl': 'cx', 'dl': 'dx', 'sil': 'si', 'dil': 'di', 'bpl': 'bp'}.get(r, r)
    return 'r' + base[-2:] if len(base) >= 2 else r


def _stores(x):
    """Whether the instruction writes to its memory operand."""
    return x.mnemonic.startswith('lock') or (x.op_str.startswith('dword ptr') and x.mnemonic not in ('cmp', 'test'))


class _Length:
    """Which addresses of a function an empty list never reaches: a comparison of the list's begin with its end, or of
    its length with a number, followed by a jump forward that is taken when there is nothing in the list."""

    def __init__(self):
        self.ends, self.sizes, self.empty_jumps, self.until = set(), set(), (), 0

    def step(self, x, text, lists):
        if self.empty_jumps:
            if x.mnemonic in self.empty_jumps and x.op_str.startswith('0x') and int(x.op_str, 16) > x.address:
                self.until = max(self.until, int(x.op_str, 16))
            self.empty_jumps = ()
        m = re.match(r'(\w+) (\w+), (.+)$', text)
        if not m:
            if x.mnemonic == 'call':
                self.ends -= VOLATILE
                self.sizes -= VOLATILE
            return
        op, a, b = m.groups()
        begin_and_end = a in lists and (b in self.ends or re.match(r'qword ptr \[\w+ \+ 0xa8\]$', b)) or a in self.ends and b in lists
        if op == 'cmp' and begin_and_end:
            self.empty_jumps = ('je',)
        elif op == 'test' and a == b and a in self.sizes:
            self.empty_jumps = ('je',)
        elif op == 'cmp' and a in self.sizes and re.match(r'(0x[0-9a-f]+|\d+)$', b):
            self.empty_jumps = ('jb', 'jbe', 'jne') if int(b, 0) else ('je', 'jbe')
        elif op == 'sub' and a in self.ends and b in lists:
            self.ends.discard(a)
            self.sizes.add(a)
        elif op == 'mov' and re.match(r'qword ptr \[(?!rsp)\w+ \+ 0xa8\]$', b):
            self.sizes.discard(a)
            self.ends.add(a)
        elif op not in ('cmp', 'test') and not (op in ('sar', 'and') and a in self.sizes):
            self.ends.discard(_reg64(a))   # written: something else
            self.sizes.discard(_reg64(a))


def list_reads(fn, depth=3, seen=None, path=()):
    seen = seen if seen is not None else set()
    path = path + (fn,)
    if fn in seen or depth < 0:
        return set()
    seen.add(fn)
    fb = _function(fn)
    insns = list(disasm(*fb)) if fb else list(md.disasm(read(fn, 0x300), fn))
    found, lists, length = set(), set(), _Length()
    for x in insns:
        text = f'{x.mnemonic} {x.op_str}'
        length.step(x, text, lists)
        m = re.match(r'mov (\w+), qword ptr \[(\w+) \+ 0xa0\]', text)
        if m and m.group(2) != 'rsp':   # a stack slot is no buff
            lists.add(m.group(1))
            continue
        # Any 32-bit read: a float's `movd` / `movss`, a `cmp` and a sign extension too, but no store or reference count.
        m = re.search(r'dword ptr \[(\w+)(?: \+ (0x[0-9a-f]+|\d+))?\]', text)
        if m and m.group(1) in lists and not _stores(x):
            checked = x.address < length.until
            if not checked:
                found.add(int(m.group(2) or '0', 0))
            if VERBOSE:
                print(f'    {x.address:x}: {text}  (in {fn:x}, via {" > ".join(f"{p:x}" for p in path)})'
                      + (', behind a length check' if checked else ''))
        if re.match(r'(mov|lea|xor|movzx|movsxd) (\w+),', text):
            lists.discard(_reg64(re.match(r'\w+ (\w+),', text).group(1)))   # written: no longer the list
        if x.mnemonic == 'call':
            lists -= VOLATILE
        if x.mnemonic[0] in 'cj' and x.op_str.startswith('0x'):   # a call, or a jump out of the function
            t = int(x.op_str, 16)
            if _code(t) and t != NOP and (x.mnemonic == 'call' or fb and not fb[0] <= t < fb[1]):
                found |= list_reads(t, depth - 1, seen, path)
        t = _rdata(x)
        if t:   # maybe a vtable a constructor stores: follow its slots
            for k in range(VTABLE_SLOTS):
                slot = struct.unpack('<Q', read(t + 8 * k, 8))[0]
                if not _code(slot) or (k and _vtable_start(t + 8 * k)):
                    break   # not code, or the next vtable: this one ends
                if slot != NOP:
                    found |= list_reads(slot, depth - 1, seen, path + (t,))
        if not fb and x.mnemonic in ('ret', 'jmp'):
            break
    return found


def needs(name, regs=None):
    """The u32 count the trailing list must have for this Implementation (0: it may be empty), or None when unregistered."""
    regs = regs if regs is not None else registrations()
    if name not in regs:
        return None
    if regs[name] is None:
        raise SystemExit(f'{name} is registered, but its factory was not found: its need is not known.')
    reads = list_reads(regs[name])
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
