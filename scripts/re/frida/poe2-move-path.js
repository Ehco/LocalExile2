// Steam build 26744644 (PathOfExileSteam_le2.exe): how the client walks a monster between the server's messages, and
// when a queued attack is in range. Read-only: it hooks, reads and logs; it never calls or writes game code.
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/move-path.log scripts/re/frida/poe2-move-path.js
// Run it with poe2-hit-timing.js (same clock) or alone; one JSON line per event, each with k (the kind), t (microseconds,
// QueryPerformanceCounter) and now (Date.now(), to line up with the Gateway's log). obj is the entity id the server
// sends (entity +0x88); cell is the object's own grid cell (Positioned = entity +0x98, +0x444/+0x448).
// What it settles (PORTING-POE2.md, "Monster positions on the client's view", "The client's walk-in range test"):
//   1. Why a monster's Move goes idle: for each path the client computes, the start cell, the goal, the waypoint count
//      and whether the path reached the goal; when it stops; when its 0.25 s re-path timer restarts it.
//   2. The walk-in range test's real inputs for monsters: the sizes (+0x1f8/+0x1f9/+0x1fa), the action's parameters
//      (min/max distance, the target's size byte), and the verdict, frame by frame while a queued attack walks in.
// Hooks (each guarded on its first bytes, so another build refuses to start instead of crashing):
//   0x141e5e000  Actor walk from a direction (actor, restart) — the S→C 0x64 case and the Actor tick. k "dir": the
//                direction (Actor +0x400/+0x404), the cell.
//   0x141e5e7e0  Actor Move re-aim (actor), called by the tick when the re-path timer (Actor +0x3dc, 0.25 s for a
//                monster, 0.05 s with a Player component) has run out. k "repath".
//   0x141e50b10  Actor start the movement slot (actor): the Move, or an attack queued to walk into range (+0x240).
//                k "move_start": the slot action's id +0x120, skill (+0xf8 → +0x40), its target object (+0x148) with
//                its cell and sizes, and our sizes.
//   0x141dd95f0  Pathfinding MoveTo (pf, &goal, params, range) → al. k "moveto": the goal cell, the params block (the
//                min, max distance − 1, the target size byte, the precision, the no-line-of-sight byte), range, result.
//   0x141dd9d60  Pathfinding path (pf) → al. k "path": waypoints found (+0x518), whether the goal was reached (al),
//                the flags +0x560.
//   0x141dd8ed0  Pathfinding in-range test (pf, goal x|y, params, range, out) → al. k "inrange": the cells, d², the
//                params, our sizes, the verdict. Logged only when the verdict changes for that object, or once per
//                0.1 s, to keep the volume down.
//   0x141dda180  Pathfinding stop (pf, ?) . k "stop".
'use strict';
const m = Process.getModuleByName('PathOfExileSteam_le2.exe');
const B = ptr('0x140000000');
const at = v => m.base.add(ptr(v).sub(B));
const hexAt = (p, n) => Array.from(new Uint8Array(p.readByteArray(n))).map(b => b.toString(16).padStart(2, '0')).join('');
const guard = (va, hex) => {
  const got = hexAt(at(va), hex.length / 2);
  if (got !== hex) throw new Error(`bytes at ${va} are ${got}, not ${hex}: not Steam build 26744644`);
};
guard('0x141e5e000', '488bc4488958105556574154415541564157488d68a14881');
guard('0x141e5e7e0', '40574883ec40488b8140020000488bf94885c00f84630100');
guard('0x141e50b10', '405355565741544155415641574883ec680f297424500f29');
guard('0x141dd95f0', '48895c241848896c2420574883ec4048899140050000488d');
guard('0x141dd9d60', '405356574883ec604c8b994005000033f689b17405000048');
guard('0x141dd8ed0', '488bc4448948204889501055535657488d68a94881eca800');
guard('0x141dda180', '40534883ec30488bd90fb68960050000f6c1010f845d0100');

const k32 = Process.getModuleByName('kernel32.dll');
const qpc = new NativeFunction(k32.getExportByName('QueryPerformanceCounter'), 'int', ['pointer']);
const qpf = new NativeFunction(k32.getExportByName('QueryPerformanceFrequency'), 'int', ['pointer']);
const clk = Memory.alloc(8);
qpf(clk);
const freq = clk.readU64().toNumber();
const micros = () => { qpc(clk); return Math.round(clk.readU64().toNumber() / freq * 1e6); };
const out = o => { o.t = micros(); o.now = Date.now(); send(o); };
const hex = v => '0x' + (v >>> 0).toString(16);

// An entity: its id, its cell and its Positioned sizes (+0x1f8 object_size, +0x1f9 secondary_object_size, +0x1fa the
// targeting size; Positioned constructor 0x141de5750).
function entity(e) {
  if (e === null || e.isNull()) return null;
  try {
    const pos = e.add(0x98).readPointer();
    return { obj: e.add(0x88).readU32(), cell: [pos.add(0x444).readS32(), pos.add(0x448).readS32()],
             size: [pos.add(0x1f8).readS8(), pos.add(0x1f9).readS8(), pos.add(0x1fa).readS8()] };
  } catch (e2) { return null; }
}
const ofActor = a => { try { return entity(a.add(8).readPointer()); } catch (e) { return null; } };
// The Pathfinding component: +8 is the entity (as the Actor's).
const ofPf = pf => ofActor(pf);
// MoveTo's params block (0x141986570): [0] min − 1, [4] max − 1, [8] the target's size byte, [0xc] precision,
// [0x10] the no-line-of-sight byte, [0x14]/[0x18] a location.
const params = p => ({ min1: p.readU32(), max1: p.add(4).readU32(), tsize: p.add(8).readS8(), prec: p.add(0xc).readU32(),
                       los: p.add(0x10).readU8(), loc: [p.add(0x14).readS32(), p.add(0x18).readS32()] });
const actionInfo = p => {
  if (p.isNull()) return null;
  try {
    let skill = null;
    try { const s = p.add(0xf8).readPointer(); if (!s.isNull()) skill = hex(s.add(0x40).readU32()); } catch (e) { skill = null; }
    let target = null;
    try { target = entity(p.add(0x148).readPointer()); } catch (e) { target = null; }
    return { id: hex(p.add(0x120).readU16()), seq: p.add(0x122).readU16(), skill, target,
             aim: [p.add(0x150).readS32(), p.add(0x154).readS32()] };
  } catch (e) { return { err: String(e) }; }
};

Interceptor.attach(at('0x141e5e000'), { onEnter(args) {
  try {
    const a = args[0];
    out({ k: 'dir', self: ofActor(a), dir: [a.add(0x400).readS32(), a.add(0x404).readS32()], restart: args[1].toUInt32() & 0xff,
          slot: actionInfo(a.add(0x240).readPointer()), current: actionInfo(a.add(0x238).readPointer()) });
  } catch (e) { send({ k: 'error', where: 'dir', error: String(e) }); }
} });

Interceptor.attach(at('0x141e5e7e0'), { onEnter(args) {
  try {
    const a = args[0];
    out({ k: 'repath', self: ofActor(a), dir: [a.add(0x400).readS32(), a.add(0x404).readS32()] });
  } catch (e) { send({ k: 'error', where: 'repath', error: String(e) }); }
} });

Interceptor.attach(at('0x141e50b10'), { onEnter(args) {
  try {
    const a = args[0];
    out({ k: 'move_start', self: ofActor(a), slot: actionInfo(a.add(0x240).readPointer()),
          current: actionInfo(a.add(0x238).readPointer()), timer: a.add(0x3dc).readFloat() });
  } catch (e) { send({ k: 'error', where: 'move_start', error: String(e) }); }
} });

Interceptor.attach(at('0x141dd95f0'), {
  onEnter(args) {
    try {
      this.pf = args[0];
      const g = args[1].readPointer();
      this.o = { k: 'moveto', self: ofPf(args[0]), goal: [g.readS32(), g.add(4).readS32()], params: params(args[2]),
                 range: args[3].toInt32(), flags: args[0].add(0x560).readU8() };
    } catch (e) { this.pf = null; send({ k: 'error', where: 'moveto', error: String(e) }); }
  },
  onLeave(r) {
    if (this.pf === null) return;
    try { this.o.ok = r.toUInt32() & 0xff; this.o.waypoints = this.pf.add(0x518).readU32(); out(this.o); }
    catch (e) { send({ k: 'error', where: 'moveto-leave', error: String(e) }); }
  }
});

Interceptor.attach(at('0x141dd9d60'), {
  onEnter(args) { this.pf = args[0]; },
  onLeave(r) {
    try {
      const g = this.pf.add(0x540).readPointer();
      out({ k: 'path', self: ofPf(this.pf), reached: r.toUInt32() & 0xff, waypoints: this.pf.add(0x518).readU32(),
            goal: g.isNull() ? null : [g.readS32(), g.add(4).readS32()], flags: this.pf.add(0x560).readU8() });
    } catch (e) { send({ k: 'error', where: 'path', error: String(e) }); }
  }
});

const lastRange = new Map();
Interceptor.attach(at('0x141dd8ed0'), {
  onEnter(args) {
    try {
      this.pf = args[0];
      const v = args[1];
      this.goal = [v.and(0xffffffff).toUInt32() | 0, v.shr(32).toUInt32() | 0];
      this.p = params(args[2]);
      this.range = args[3].toInt32();
    } catch (e) { this.pf = null; send({ k: 'error', where: 'inrange', error: String(e) }); }
  },
  onLeave(r) {
    if (this.pf === null) return;
    try {
      const self = ofPf(this.pf);
      if (self === null) return;
      const ok = r.toUInt32() & 0xff, key = self.obj, now = micros(), last = lastRange.get(key);
      if (last && last.ok === ok && now - last.t < 100000) return;
      lastRange.set(key, { ok, t: now });
      const dx = this.goal[0] - self.cell[0], dy = this.goal[1] - self.cell[1];
      out({ k: 'inrange', self, goal: this.goal, d2: dx * dx + dy * dy, params: this.p, range: this.range, ok });
    } catch (e) { send({ k: 'error', where: 'inrange-leave', error: String(e) }); }
  }
});

Interceptor.attach(at('0x141dda180'), { onEnter(args) {
  try { out({ k: 'stop', self: ofPf(args[0]), arg: args[1].toUInt32() & 0xff, flags: args[0].add(0x560).readU8() }); }
  catch (e) { send({ k: 'error', where: 'stop', error: String(e) }); }
} });

send({ k: 'ready', build: 26744644 });
