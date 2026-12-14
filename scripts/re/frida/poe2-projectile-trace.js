// Steam build 26744644 (PathOfExileSteam_le2.exe): where a monster's projectile (a sling stone, a mortar shell) is made, or
// where the client gives up on it. The client draws every projectile itself from the monster's 0x1c8: Projectile.ot has
// BaseEvents { no_serialise = true }, so no server ever sends one. Read-only: it hooks, reads and logs.
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/projectile-trace.log scripts/re/frida/poe2-projectile-trace.js
// The chain (PORTING-POE2.md, "Monster projectiles and other delivered effects"; each hook guarded on its first bytes):
//   0x141a48fd0  the action's animation-event handler (action, event): the contact event (hash 0x9b8d) calls the action's
//                vtable +0x7b8 (k "event": every contact that reaches a projectile action).
//   0x141b190f0  ProjectileAction OnContact (action, event), the base of +0x7b8 (MonsterMortar: 0x141beb010 stores
//                monster_mortar_number_of_forks, then jumps here). k "on_contact".
//   0x141b1b390  the number of projectiles (action) → eax: 0 here means no projectile (virtual_base_number_of_projectiles
//                is 0 unless skill_fires_projectiles, itself base_is_projectile / arrows / show_number_of_projectiles;
//                the client reads all three from the skill's record only: Poe2SkillRecordStats).
//                k "count".
//   0x141b19bd0  the volley (action, …): number_of_projectiles_override, else vtable +0x918 (MonsterMortar 0x141beae10).
//                k "volley".
//   0x141b29550  one projectile's spawn (action, count, …): its type (action +0x498), a terrain check of the spawn cell
//                (0x141b2963c) that returns early. k "spawn" on entry, "spawn_end" on return.
//   0x141b22030  the action takes its projectile entity (action, entity) (k "entity": a projectile exists).
//   0x141beb230  MonsterMortar's shot at a cell (action, &cell) (k "mortar_at").
// One JSON line per event: k, t (microseconds, QueryPerformanceCounter), now (Date.now(), ms, for the Gateway's log).
// Action: id u16 +0x120, sequence +0x122, flags +0x142, its skill's id (+0xf8 → +0x40), the owner entity's id
// ([[action +0xf0] +8] +0x88).
'use strict';
const m = Process.getModuleByName('PathOfExileSteam_le2.exe');
const B = ptr('0x140000000');
const at = v => m.base.add(ptr(v).sub(B));
const hexAt = (p, n) => Array.from(new Uint8Array(p.readByteArray(n))).map(b => b.toString(16).padStart(2, '0')).join('');
const guard = (va, hex) => {
  const got = hexAt(at(va), hex.length / 2);
  if (got !== hex) throw new Error(`bytes at ${va} are ${got}, not ${hex}: not Steam build 26744644`);
};
guard('0x141a48fd0', '488bc4488958185556574154415541564157488da8d8feff');
guard('0x141b190f0', '488bc4555356574156488d68a14881ecb0000000ff810405');
guard('0x141b1b390', '48895c240848896c24104889742418574883ec300fb6919c');
guard('0x141b19bd0', '488bc4f30f115018555356574154415541564157488da8d8');
guard('0x141b29550', '85d20f842f1a0000488bc4f30f1150188950104889480855');
guard('0x141b22030', '4055535657415441564157488dac2440ffffff4881ecc001');
guard('0x141beb230', '488bc4488958185556574154415541564157488da8c8feff');

const k32 = Process.getModuleByName('kernel32.dll');
const qpc = new NativeFunction(k32.getExportByName('QueryPerformanceCounter'), 'int', ['pointer']);
const qpf = new NativeFunction(k32.getExportByName('QueryPerformanceFrequency'), 'int', ['pointer']);
const cell = Memory.alloc(8);
qpf(cell);
const freq = cell.readU64().toNumber();
const micros = () => { qpc(cell); const c = cell.readU64(); return Math.round(c.toNumber() / freq * 1e6); };
const out = o => { o.t = micros(); o.now = Date.now(); send(o); };
const hex = v => '0x' + (v >>> 0).toString(16);

const action = p => {
  if (p.isNull()) return null;
  try {
    let skill = null, owner = null;
    try { const s = p.add(0xf8).readPointer(); if (!s.isNull()) skill = hex(s.add(0x40).readU32()); } catch (e) { skill = null; }
    try { owner = p.add(0xf0).readPointer().add(8).readPointer().add(0x88).readU32(); } catch (e) { owner = null; }
    return { ptr: p.toString(), owner, id: hex(p.add(0x120).readU16()), seq: p.add(0x122).readU16(),
             index: p.add(0x124).readU8(), flags: hex(p.add(0x142).readU16()), detached: hex(p.add(0x144).readU8()), skill };
  } catch (e) { return { ptr: p.toString(), err: String(e) }; }
};

// The contact events that reach an action (the projectile classes take them in +0x7b8).
Interceptor.attach(at('0x141a48fd0'), { onEnter(args) {
  try {
    const hash = args[1].add(0x38).readU16();
    if (hash !== 0x9b8d) return;
    out({ k: 'event', action: action(args[0]), clipTime: args[1].add(0xc).readFloat(),
          repeat: args[0].add(0x360).readFloat() });
  } catch (e) { send({ k: 'error', where: 'event', error: String(e) }); }
} });

Interceptor.attach(at('0x141b190f0'), { onEnter(args) {
  try {
    out({ k: 'on_contact', action: action(args[0]), pending: args[0].add(0x4b8).readPointer().toString(),
          target: [args[0].add(0x150).readS32(), args[0].add(0x154).readS32()] });
  } catch (e) { send({ k: 'error', where: 'on_contact', error: String(e) }); }
} });

Interceptor.attach(at('0x141b1b390'), {
  onEnter(args) { this.a = args[0]; },
  onLeave(ret) { try { out({ k: 'count', action: action(this.a), count: ret.toInt32() }); } catch (e) { send({ k: 'error', where: 'count', error: String(e) }); } }
});

Interceptor.attach(at('0x141b19bd0'), { onEnter(args) {
  try { out({ k: 'volley', action: action(args[0]) }); } catch (e) { send({ k: 'error', where: 'volley', error: String(e) }); }
} });

Interceptor.attach(at('0x141b29550'), {
  onEnter(args) {
    this.a = args[0];
    try {
      let type = null;
      try { const s = args[0].add(0x498).readPointer(); if (!s.isNull()) type = s.readPointer().readUtf16String(); } catch (e) { type = null; }
      out({ k: 'spawn', action: action(args[0]), count: args[1].toInt32(), type });
    } catch (e) { send({ k: 'error', where: 'spawn', error: String(e) }); }
  },
  onLeave() {
    try { out({ k: 'spawn_end', action: action(this.a), entity: this.a.add(0x430).readPointer().toString() }); }
    catch (e) { send({ k: 'error', where: 'spawn_end', error: String(e) }); }
  }
});

Interceptor.attach(at('0x141b22030'), { onEnter(args) {
  try {
    let id = null;
    try { id = args[1].isNull() ? null : args[1].add(0x88).readU32(); } catch (e) { id = null; }
    out({ k: 'entity', action: action(args[0]), entity: args[1].toString(), id });
  } catch (e) { send({ k: 'error', where: 'entity', error: String(e) }); }
} });

Interceptor.attach(at('0x141beb230'), { onEnter(args) {
  try {
    out({ k: 'mortar_at', action: action(args[0]), cell: [args[1].readS32(), args[1].add(4).readS32()] });
  } catch (e) { send({ k: 'error', where: 'mortar_at', error: String(e) }); }
} });

out({ k: 'ready', script: 'poe2-projectile-trace', base: m.base.toString(), qpf: freq });
