// Steam build 26744644 (PathOfExileSteam_le2.exe): every spark of Spark as the client flies it, to check the server's
// port (src/GameServer.Core/World/Poe2SparkPath.cs) against the real paths and to read the fan's one missing value.
// Read-only: it hooks, reads and logs.
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/spark-trace.log scripts/re/frida/poe2-spark-trace.js
// Spark's action class is ActionTypes 0x7859 (vtable 0x14347c410); each spark is a detached clone (+0x124 = 2, 3, …).
//   0x141bdd570  the spark's start (vtable +0x8c8): k "start" on entry (the aim cell, the 6th argument), "started" on
//                return: the seed words (+0x122 sequence, +0x124 index, +0x398 repeats, the owner's id), the generator's
//                state after the start's draws (+0x698: counter, 4 words), the duration +0x6ac, the heading +0x6b0, the
//                speed +0x6b4, the first leg's speed +0x6b8, pathing +0x6c4, the base heading +0x6c8, the start +0x6cc, the
//                corridor +0x6d4 / +0x6dc, and the projectile's cell (entity +0x430 → +0x98 → +0x444).
//   0x141b23500  a leg's move (this, &cell, …): k "leg", the cell it goes to, for Spark's clones only.
//   0x141bdcd50  a leg's arrival (the next leg is chosen here): k "arrive", the projectile's cell then and the heading.
//   0x141b2992d  the spawn reads the caster's Actor +0x1e8..+0x1f4 (r15): k "actor_spread". Despite the name this is the
//                Actor's attached-object contact handle (0x141b1f480), not the fan's width: the fan's width is the
//                action's (0x141b29270 → vtable +0xa30, 60 or total_projectile_spread_angle_override; Poe2Projectiles).
//   0x141b35abb  the fan has stored its step (radians at [rsp+0x150]) and the count (ebx): k "fan".
// Floats are given as numbers and as their bits (…Bits) so the server's single-precision port can be compared exactly.
// One JSON line per event: k, t (microseconds, QueryPerformanceCounter), now (Date.now(), ms, for the Gateway's log).
'use strict';
const m = Process.getModuleByName('PathOfExileSteam_le2.exe');
const B = ptr('0x140000000');
const at = v => m.base.add(ptr(v).sub(B));
const hexAt = (p, n) => Array.from(new Uint8Array(p.readByteArray(n))).map(b => b.toString(16).padStart(2, '0')).join('');
const guard = (va, hex) => {
  const got = hexAt(at(va), hex.length / 2);
  if (got !== hex) throw new Error(`bytes at ${va} are ${got}, not ${hex}: not Steam build 26744644`);
};
guard('0x141bdd570', '488bc4488950105553565741544156488d68b14881ec8800');
guard('0x141b23500', '488bc4488958205556574154415541564157488da838feff');
guard('0x141bdcd50', '488bc456574881ec880000004883b93004000000488bf248');
guard('0x141b2992d', '41');   // movups xmm0, xmmword ptr [r15 + 0x1e8]
guard('0x141b35abb', '0f');   // xorps xmm1, … (after the step's store at 0x141b35ab2)

const k32 = Process.getModuleByName('kernel32.dll');
const qpc = new NativeFunction(k32.getExportByName('QueryPerformanceCounter'), 'int', ['pointer']);
const qpf = new NativeFunction(k32.getExportByName('QueryPerformanceFrequency'), 'int', ['pointer']);
const cell = Memory.alloc(8);
qpf(cell);
const freq = cell.readU64().toNumber();
const micros = () => { qpc(cell); const c = cell.readU64(); return Math.round(c.toNumber() / freq * 1e6); };
const out = o => { o.t = micros(); o.now = Date.now(); send(o); };
const SPARK = 0x7859;

const isSpark = a => { try { return !a.isNull() && a.add(0x120).readU16() === SPARK; } catch (e) { return false; } };
const f32 = p => p.readFloat();
const bits = p => p.readU32();
const cellAt = p => [p.readS32(), p.add(4).readS32()];
const entityCell = a => {
  try { const e = a.add(0x430).readPointer(); if (e.isNull()) return null; return cellAt(e.add(0x98).readPointer().add(0x444)); }
  catch (e) { return null; }
};
const seed = a => {
  let owner = null;
  try { owner = a.add(0xf0).readPointer().add(8).readPointer().add(0x88).readU32(); } catch (e) { owner = null; }
  return { seq: a.add(0x122).readU16(), index: a.add(0x124).readU8(), repeats: a.add(0x398).readU32(), owner };
};

Interceptor.attach(at('0x141bdd570'), {
  onEnter(args) {
    this.a = args[0];
    if (!isSpark(this.a)) { this.a = null; return; }
    try {
      out({ k: 'start', action: this.a.toString(), seed: seed(this.a), aim: cellAt(args[1]), range: args[2].toInt32(),
            flag6: this.context.rsp.add(0x30).readU8(), cell: entityCell(this.a) });
    } catch (e) { send({ k: 'error', where: 'start', error: String(e) }); }
  },
  onLeave() {
    const a = this.a;
    if (a === null) return;
    try {
      const r = a.add(0x698);
      out({ k: 'started', action: a.toString(), seed: seed(a),
            rng: [r.readU32(), r.add(4).readU32(), r.add(8).readU32(), r.add(12).readU32(), r.add(16).readU32()],
            duration: f32(a.add(0x6ac)), durationBits: bits(a.add(0x6ac)), heading: f32(a.add(0x6b0)), headingBits: bits(a.add(0x6b0)),
            speed: f32(a.add(0x6b4)), speedBits: bits(a.add(0x6b4)), legSpeed: f32(a.add(0x6b8)), legSpeedBits: bits(a.add(0x6b8)),
            pathing: a.add(0x6c4).readU8(), base: f32(a.add(0x6c8)), start: cellAt(a.add(0x6cc)),
            axisB: cellAt(a.add(0x6d4)), axisA: cellAt(a.add(0x6dc)), cell: entityCell(a) });
    } catch (e) { send({ k: 'error', where: 'started', error: String(e) }); }
  }
});

Interceptor.attach(at('0x141b23500'), { onEnter(args) {
  if (!isSpark(args[0])) return;
  try { out({ k: 'leg', action: args[0].toString(), index: args[0].add(0x124).readU8(), to: cellAt(args[1]), cell: entityCell(args[0]) }); }
  catch (e) { send({ k: 'error', where: 'leg', error: String(e) }); }
} });

Interceptor.attach(at('0x141bdcd50'), { onEnter(args) {
  if (!isSpark(args[0])) return;
  try {
    out({ k: 'arrive', action: args[0].toString(), index: args[0].add(0x124).readU8(), mode: args[1].readU32(), cell: entityCell(args[0]),
          heading: f32(args[0].add(0x6b0)), headingBits: bits(args[0].add(0x6b0)), sideSum: args[0].add(0x6e9).readS8(),
          rng: [0, 4, 8, 12, 16].map(o => args[0].add(0x698 + o).readU32()) });
  } catch (e) { send({ k: 'error', where: 'arrive', error: String(e) }); }
} });

Interceptor.attach(at('0x141b2992d'), { onEnter() {
  try {
    const p = this.context.r15.add(0x1e8);
    out({ k: 'actor_spread', a: p.readFloat(), aBits: p.readU32(), overrideDeg: p.add(4).readS32(), c: p.add(8).readS32(), d: p.add(12).readS32() });
  } catch (e) { send({ k: 'error', where: 'actor_spread', error: String(e) }); }
} });

Interceptor.attach(at('0x141b35abb'), { onEnter() {
  try {
    const sp = this.context.rsp;
    out({ k: 'fan', count: this.context.rbx.toInt32(), step: sp.add(0x150).readFloat(), stepBits: sp.add(0x150).readU32() });
  } catch (e) { send({ k: 'error', where: 'fan', error: String(e) }); }
} });

out({ k: 'ready', script: 'poe2-spark-trace', base: m.base.toString(), qpf: freq });
