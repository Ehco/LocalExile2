"""Runs the client's projectile count code (Steam build 26744644) under unicorn and prints the test vectors of
tests/GameServer.Core.Tests/ProjectileCountPoe2Tests.cs (PORTING-POE2.md, "Projectile count and monster projectile
flight"): the calculator of unscaled_number_of_additional_projectiles (0x142338b80), the additional projectiles
(0x141b1b230) and the volley's count (0x141b1b390), each fed a stat table through hooks on the stat lookups (the action's
stats object 0x141980e30 → its vtable[0]; the calculator's 0x1426c23a0 / 0x1422073c0 / 0x142207440). Needs unicorn and
pefile; the exe is POE2_EXE (default: the Steam install).

    python scripts/re/poe2/projectile_count_vectors.py > vectors.json
"""
import json
import os
import struct

import pefile
from unicorn import Uc, UC_ARCH_X86, UC_MODE_64, UC_HOOK_CODE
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
STACK, HEAP, RET, STUB = 0x10000000, 0x20000000, 0x30000000, 0x31000000
mu.mem_map(STACK, 0x100000)
mu.mem_map(HEAP, 0x100000)
mu.mem_map(RET, 0x1000)
mu.mem_write(RET, b'\xc3')
mu.mem_map(STUB, 0x1000)
mu.mem_write(STUB, b'\xc3' * 0x1000)

# Stat keys (Stats row + 1, build 26744644).
KEYS = {
    'object_innate_minimum_number_of_projectiles_to_fire_is_1': 0x5be8, 'skill_projectiles_are_arrows': 0x5743,
    'base_number_of_arrows': 0x467e, 'virtual_base_number_of_projectiles': 0x4d4e,
    'number_of_projectiles_does_not_get_modified': 0x5e5e, 'virtual_maximum_number_of_projectiles': 0x5111,
    'modifiers_to_projectile_count_do_not_apply': 0x420f, 'unscaled_number_of_additional_arrows': 0x2661,
    'unscaled_number_of_additional_projectiles': 0x265c, 'combined_projectile_count_+permyriad_final': 0x619d,
    'number_of_additional_projectiles': 0xa9, 'base_number_of_projectiles_in_spiral_nova': 0x834, 'skill_is_attack': 0xb22,
    'skill_is_melee_skill': 0x186c, 'attacks_number_of_additional_projectiles': 0x1181,
    'melee_attacks_number_of_additional_projectiles': 0x598c, 'skill_is_totemified': 0x8ec,
    'totem_number_of_additional_projectiles': 0xafe, 'casting_spell': 0x1aa, 'spells_number_of_additional_projectiles': 0x1242,
    'number_of_times_have_been_hit_recently': 0x10be, 'number_of_additional_projectiles_if_you_have_been_hit_recently': 0x1a0a,
    'have_used_movement_skill_recently': 0x167b, 'number_of_additional_projectiles_if_you_have_used_movement_skill_recently': 0x1a0d,
    'skill_used_by_mirage_archer': 0x1aa0, 'mirage_archer_number_of_additional_projectiles': 0x2f00,
    'last_movement_skill_index': 0x32ae, 'number_of_additional_projectiles_if_last_movement_skill_was_retreating_throw': 0x32aa,
    'skill_is_projectile_skill': 0x1757, 'spell_projectile_skills_fire_X_additional_projectiles_in_a_circle': 0x4fac,
    'additional_1_projectile': 0x27f8,
}
table = {}       # key -> value for the current case
kind = [2]       # the action's vtable +0x10

ACTION = HEAP            # the action: vtable pointer, +0x19c byte
VTABLE = HEAP + 0x1000   # the action's vtable (slots → stubs)
STATS = HEAP + 0x2000    # the stats object: vtable pointer → STATS_VT
STATS_VT = HEAP + 0x2100
CTX = HEAP + 0x3000      # the calculator's context: [+0] cache, [+8] flags, [+0xb0] source
CACHE = HEAP + 0x10000   # 0x20000 bytes
FLAGS = HEAP + 0x40000

STUB_LOOKUP, STUB_KIND, STUB_EXTRA = STUB, STUB + 0x10, STUB + 0x20
mu.mem_write(ACTION, struct.pack('<Q', VTABLE))
for slot in range(0, 0xc00, 8):
    mu.mem_write(VTABLE + slot, struct.pack('<Q', STUB + 0x100))
mu.mem_write(VTABLE + 0x10, struct.pack('<Q', STUB_KIND))
mu.mem_write(VTABLE + 0xad8, struct.pack('<Q', STUB_EXTRA))
mu.mem_write(STATS, struct.pack('<Q', STATS_VT))
mu.mem_write(STATS_VT, struct.pack('<Q', STUB_LOOKUP))

STAT_FN = 0x141980e30                         # the action's stats object
CALC_GET, CALC_FLAG, CALC_BOOL = 0x1426c23a0, 0x1422073c0, 0x142207440


def ret(value):
    mu.reg_write(UC_X86_REG_RAX, value & 0xffffffffffffffff)
    sp = mu.reg_read(UC_X86_REG_RSP)
    mu.reg_write(UC_X86_REG_RIP, struct.unpack('<Q', mu.mem_read(sp, 8))[0])
    mu.reg_write(UC_X86_REG_RSP, sp + 8)


def hook(uc, address, size, _):
    if address == STAT_FN:
        ret(STATS)
    elif address in (STUB_LOOKUP, CALC_GET, CALC_FLAG):
        ret(table.get(uc.reg_read(UC_X86_REG_EDX), 0) & 0xffffffff)
    elif address == CALC_BOOL:
        ret(1 if table.get(uc.reg_read(UC_X86_REG_EDX), 0) else 0)
    elif address == STUB_KIND:
        ret(kind[0])
    elif address == STUB_EXTRA:
        ret(0)


mu.hook_add(UC_HOOK_CODE, hook)


def call(fn, rcx=0, rdx=0, r8=0, r9=0, stack_args=()):
    sp = STACK + 0x80000
    sp -= 8 * (len(stack_args) + 8)
    sp &= ~0xf
    for i, a in enumerate(stack_args):
        mu.mem_write(sp + 0x28 + 8 * i, struct.pack('<Q', a))
    mu.mem_write(sp, struct.pack('<Q', RET))
    mu.reg_write(UC_X86_REG_RSP, sp)
    for reg, v in ((UC_X86_REG_RCX, rcx), (UC_X86_REG_RDX, rdx), (UC_X86_REG_R8, r8), (UC_X86_REG_R9, r9)):
        mu.reg_write(reg, v)
    mu.emu_start(fn, RET, timeout=10_000_000)
    return struct.unpack('<i', struct.pack('<I', mu.reg_read(UC_X86_REG_RAX) & 0xffffffff))[0]


def stats(case):
    return {KEYS[k]: v for k, v in case.items()}


def calculator(case):
    table.clear()
    table.update(stats(case))
    mu.mem_write(CACHE, b'\0' * 0x20000)
    mu.mem_write(FLAGS, b'\0' * 0x1000)
    mu.mem_write(CTX, struct.pack('<QQ', CACHE, FLAGS))
    mu.mem_write(CTX + 0xb0, struct.pack('<Q', HEAP + 0x5000))
    return call(0x142338b80, CTX)


def count(case, k):
    table.clear()
    table.update(stats(case))
    kind[0] = k
    return call(0x141b1b390, ACTION)


def additional(case, k, base, apply, extra_percent):
    table.clear()
    table.update(stats(case))
    kind[0] = k
    return call(0x141b1b230, ACTION, base, 1 if apply else 0, 0, stack_args=(extra_percent,))


CALC_CASES = [
    {},
    {'number_of_additional_projectiles': 2},
    {'number_of_additional_projectiles': 20, 'base_number_of_projectiles_in_spiral_nova': 5},
    {'casting_spell': 1, 'spells_number_of_additional_projectiles': 3, 'attacks_number_of_additional_projectiles': 7},
    {'skill_is_attack': 1, 'attacks_number_of_additional_projectiles': 7, 'spells_number_of_additional_projectiles': 3,
     'skill_is_melee_skill': 1, 'melee_attacks_number_of_additional_projectiles': 2},
    {'casting_spell': 1, 'skill_is_projectile_skill': 1, 'spell_projectile_skills_fire_X_additional_projectiles_in_a_circle': 4,
     'additional_1_projectile': 1, 'number_of_additional_projectiles': 1},
    {'last_movement_skill_index': 0x216, 'number_of_additional_projectiles_if_last_movement_skill_was_retreating_throw': 2,
     'number_of_times_have_been_hit_recently': 1, 'number_of_additional_projectiles_if_you_have_been_hit_recently': 1},
]
COUNT_CASES = [
    ({}, 1), ({'virtual_base_number_of_projectiles': 1}, 1),
    ({'virtual_base_number_of_projectiles': 1, 'unscaled_number_of_additional_projectiles': 20}, 1),
    ({'virtual_base_number_of_projectiles': 3, 'unscaled_number_of_additional_projectiles': 2,
      'object_innate_minimum_number_of_projectiles_to_fire_is_1': 1}, 1),
    ({'virtual_base_number_of_projectiles': 3, 'unscaled_number_of_additional_projectiles': 2,
      'combined_projectile_count_+permyriad_final': -5000}, 1),
    ({'virtual_base_number_of_projectiles': 3, 'unscaled_number_of_additional_projectiles': 2,
      'combined_projectile_count_+permyriad_final': 3333}, 2),
    ({'virtual_base_number_of_projectiles': 5, 'unscaled_number_of_additional_projectiles': 4,
      'modifiers_to_projectile_count_do_not_apply': 1}, 1),
    ({'virtual_base_number_of_projectiles': 5, 'unscaled_number_of_additional_projectiles': 4,
      'number_of_projectiles_does_not_get_modified': 1}, 1),
    ({'virtual_base_number_of_projectiles': 5, 'unscaled_number_of_additional_projectiles': 4,
      'virtual_maximum_number_of_projectiles': 6}, 1),
    ({'virtual_base_number_of_projectiles': 0, 'object_innate_minimum_number_of_projectiles_to_fire_is_1': 1,
      'virtual_maximum_number_of_projectiles': 3}, 2),
    ({'skill_projectiles_are_arrows': 1, 'base_number_of_arrows': 1, 'virtual_base_number_of_projectiles': 1,
      'unscaled_number_of_additional_arrows': 2, 'unscaled_number_of_additional_projectiles': 9}, 0),
    ({'skill_projectiles_are_arrows': 1, 'base_number_of_arrows': 1, 'virtual_base_number_of_projectiles': 1,
      'unscaled_number_of_additional_arrows': 2, 'unscaled_number_of_additional_projectiles': 9}, 1),
    ({'virtual_base_number_of_projectiles': 2, 'unscaled_number_of_additional_projectiles': -5}, 2),
]
ADDITIONAL_CASES = [
    ({'unscaled_number_of_additional_projectiles': 2}, 2, 3, True, 0),
    ({'unscaled_number_of_additional_projectiles': 2, 'modifiers_to_projectile_count_do_not_apply': 1}, 2, 3, True, 0),
    ({'unscaled_number_of_additional_projectiles': 2, 'modifiers_to_projectile_count_do_not_apply': 1}, 2, 3, True, 50),
    ({'unscaled_number_of_additional_projectiles': 2}, 2, 3, False, 0),
    ({'unscaled_number_of_additional_projectiles': 2}, 2, 3, False, 25),
    ({'unscaled_number_of_additional_projectiles': 1, 'combined_projectile_count_+permyriad_final': 2500}, 1, 7, True, 30),
]

out = {
    'calculator': [{'stats': c, 'value': calculator(c)} for c in CALC_CASES],
    'count': [{'stats': c, 'kind': k, 'value': count(c, k)} for c, k in COUNT_CASES],
    'additional': [{'stats': c, 'kind': k, 'base': b, 'apply': a, 'extraPercent': e, 'value': additional(c, k, b, a, e)}
                   for c, k, b, a, e in ADDITIONAL_CASES],
}
print(json.dumps(out, indent=1))
