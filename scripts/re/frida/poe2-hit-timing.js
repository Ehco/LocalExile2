// Steam build 26744644 (PathOfExileSteam_le2.exe): when each attack's hit really plays in the client against when our
// server's hit (S→C 0x1cd) is played. Read-only: it hooks, reads and logs; it never calls or writes game code.
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/hit-timing.log scripts/re/frida/poe2-hit-timing.js
//   python scripts/re/poe2/hit_timing_report.py logs/hit-timing.log --gateway-log logs/gateway.log --csv logs/hit-timing.csv
// One JSON line per event (run.py wraps it as {"type": "send", "payload": {...}}). Every payload has k (the kind),
// t (microseconds, QueryPerformanceCounter, one clock for every hook) and now (Date.now(), wall-clock ms, to line up with
// the Gateway's log). Object ids are the entity ids the server sends (Actor +8 → entity +0x88). Hooks (PORTING-POE2.md,
// "Hit timing tool"; each guarded on its first bytes, so another build refuses to start instead of crashing):
//   0x142159130  Actor message handler (actor, message): message id at +8. k "net_action" for 0x1c8 (object +0x10,
//                skill id u32 +0x34, sequence u16 +0x38), k "net_hit" for 0x1cd (hit = message +0x20: sequence u16
//                +0x90, detach index u8 +0x92 (0: the current action), apply-now u8 +0x98, target id u32 +0x94). This is the moment the message is read.
//   0x141e4d4d0  StartAction (actor, &action, &cell) → al: accepted. k "start": the action's id u16 +0x120, sequence
//                +0x122, flags +0x142, skill id (skill +0xf8 → +0x40), the caller (net: the 0x1c8 case; local: the
//                client's own use of a skill), and on return whether it is now current (Actor +0x238) or queued (+0x248).
//   0x141e66040  Actor PlayAnimation (actor, params): k "anim": the Animation.datc64 row the actor plays (Actor +0x380
//                on return; params +0 asked).
//   0x141e5b190  Actor animation-event listener (Actor +0x160, ?, layer, event), main layer; 0x141e5b410 the same for
//                layer 0xa (k "event", layer2 true). The event: kind +8, time in the clip +0xc (s), name std::string
//                +0x18, name hash +0x38; the animation row it routes on (Actor +0x380 / +0x398) and the action current
//                then (Actor +0x238). This is the client's own "this frame is the contact".
//   0x141e56ae0  Actor action hit (actor, hit): the 0x1cd case (k "hit_in"): applied now, or queued for its action.
//   0x141e58fa0  Actor ProcessDamagePackageInternal (attacker actor, hit, target entity, ?, action) (k "hit"): the hit
//                plays (the target's flinch, the hit's effects). Called for a queued hit when its action reaches it.
'use strict';
const m = Process.getModuleByName('PathOfExileSteam_le2.exe');
const B = ptr('0x140000000');
const at = v => m.base.add(ptr(v).sub(B));
const hexAt = (p, n) => Array.from(new Uint8Array(p.readByteArray(n))).map(b => b.toString(16).padStart(2, '0')).join('');
const guard = (va, hex) => {
  const got = hexAt(at(va), hex.length / 2);
  if (got !== hex) throw new Error(`bytes at ${va} are ${got}, not ${hex}: not Steam build 26744644`);
};
guard('0x142159130', '48895c24085556574154415541564157488dac2480feffff4881ec800200004c');
guard('0x141e4d4d0', '48895c24104c894424185556574154415541564157488bec4883ec404c8bfa48');
guard('0x141e66040', '488bc448895808488950105556574154415541564157488da8a8fdffff4881ec');
guard('0x141e5b190', '48895c241048896c24184889742420574883ec20498bf1498be8488bd9488b81a8fefffff6808c000000010f85940100');
guard('0x141e5b410', '48895c241048896c24184889742420574883ec20498bf1498be8488bd9488b81a8fefffff6808c000000010f853c0100');
guard('0x141e56ae0', '488bc44889580848896810488970204c8940185741544155415641574881ec40');
guard('0x141e58fa0', '48895c24204c894424185556574154415541564157488dac2410ffffff4881ec');

// One clock: QueryPerformanceCounter in microseconds.
const k32 = Process.getModuleByName('kernel32.dll');
const qpc = new NativeFunction(k32.getExportByName('QueryPerformanceCounter'), 'int', ['pointer']);
const qpf = new NativeFunction(k32.getExportByName('QueryPerformanceFrequency'), 'int', ['pointer']);
const cell = Memory.alloc(8);
qpf(cell);
const freq = cell.readU64().toNumber();
const micros = () => { qpc(cell); const c = cell.readU64(); return Math.round(c.toNumber() / freq * 1e6); };
const out = o => { o.t = micros(); o.now = Date.now(); send(o); };

const hex = v => '0x' + (v >>> 0).toString(16);
const entityId = actor => { try { return actor.add(8).readPointer().add(0x88).readU32(); } catch (e) { return null; } };
// Best effort: entity +8 → its details, whose +8 is the type path (a std::wstring). Kept only when it reads as one.
const paths = new Map();
function typePath(actor) {
  let entity;
  try { entity = actor.add(8).readPointer(); } catch (e) { return null; }
  const key = entity.toString();
  if (paths.has(key)) return paths.get(key);
  let path = null;
  try {
    const s = entity.add(8).readPointer().add(8);
    const len = s.add(0x10).readU64().toNumber(), cap = s.add(0x18).readU64().toNumber();
    if (len > 0 && len < 260 && cap >= len) {
      const text = (cap > 7 ? s.readPointer() : s).readUtf16String(len);
      if (text && text.startsWith('Metadata/')) path = text;
    }
  } catch (e) { path = null; }
  paths.set(key, path);
  return path;
}
const action = p => {
  if (p.isNull()) return null;
  try {
    let skill = null;
    try { const s = p.add(0xf8).readPointer(); if (!s.isNull()) skill = hex(s.add(0x40).readU32()); } catch (e) { skill = null; }
    return { ptr: p.toString(), id: hex(p.add(0x120).readU16()), seq: p.add(0x122).readU16(),
             flags: hex(p.add(0x142).readU16()), skill };
  } catch (e) { return { ptr: p.toString(), err: String(e) }; }
};
const stdString = s => {
  const len = s.add(0x10).readU64().toNumber(), cap = s.add(0x18).readU64().toNumber();
  if (len === 0 || len > 128) return '';
  return (cap > 15 ? s.readPointer() : s).readUtf8String(len);
};

const NET_CALL = at('0x14215974a');          // StartAction's return address in the 0x1c8 case
const STATE_CALL = at('0x142157eb4');        // the Actor state reader (creation)

Interceptor.attach(at('0x142159130'), { onEnter(args) {
  try {
    const msg = args[1], id = msg.add(8).readU16();
    if (id === 0x1c8) {
      out({ k: 'net_action', obj: entityId(args[0]), msgObj: msg.add(0x10).readU32(), skill: hex(msg.add(0x34).readU32()),
            seq: msg.add(0x38).readU16() });
    } else if (id === 0x1cd) {
      const hit = msg.add(0x20);
      out({ k: 'net_hit', obj: entityId(args[0]), msgObj: msg.add(0x10).readU32(), target: hit.add(0x94).readU32(),
            seq: hit.add(0x90).readU16(), index: hit.add(0x92).readU8(), now_flag: hit.add(0x98).readU8() });
    }
  } catch (e) { send({ k: 'error', where: 'handler', error: String(e) }); }
} });

Interceptor.attach(at('0x141e4d4d0'), {
  onEnter(args) {
    try {
      this.actor = args[0]; this.slot = args[1];
      this.action = args[1].readPointer();
      const r = this.returnAddress;
      this.source = r.equals(NET_CALL) ? 'net' : r.equals(STATE_CALL) ? 'state' : 'local';
      this.ret = r.sub(m.base).add(B).toString();
      this.info = action(this.action);
    } catch (e) { this.actor = null; send({ k: 'error', where: 'start', error: String(e) }); }
  },
  onLeave(retval) {
    if (this.actor === null) return;
    try {
      const cur = this.actor.add(0x238).readPointer(), queued = this.actor.add(0x248).readPointer();
      out({ k: 'start', obj: entityId(this.actor), type: typePath(this.actor), source: this.source, caller: this.ret,
            action: this.info, accepted: (retval.toUInt32() & 0xff) !== 0,
            current: !this.action.isNull() && cur.equals(this.action), queued: !this.action.isNull() && queued.equals(this.action),
            anim: this.actor.add(0x380).readU32() });
    } catch (e) { send({ k: 'error', where: 'start-leave', error: String(e) }); }
  }
});

Interceptor.attach(at('0x141e66040'), {
  onEnter(args) {
    try { this.actor = args[0]; this.asked = args[1].readU32(); this.before = args[0].add(0x380).readU32(); }
    catch (e) { this.actor = null; }
  },
  onLeave() {
    if (this.actor === null) return;
    try {
      const row = this.actor.add(0x380).readU32();
      out({ k: 'anim', obj: entityId(this.actor), asked: this.asked, row, before: this.before,
            current: action(this.actor.add(0x238).readPointer()) });
    } catch (e) { send({ k: 'error', where: 'anim', error: String(e) }); }
  }
});

function onEvent(listener, layer, event, second) {
  try {
    const actor = listener.sub(0x160);
    const kind = event.add(8).readS32();
    // The listener acts on these kinds only (bit test against 0x7ffefffc0001): 0 (StandardEventType) and 18..46 but 32.
    // The others (sounds and the like) are left out of the log.
    if (!(kind === 0 || (kind >= 18 && kind <= 46 && kind !== 32))) return;
    let layerId = null;
    try { layerId = layer.isNull() ? null : layer.add(0x4c).readS32(); } catch (e) { layerId = null; }
    out({ k: 'event', obj: entityId(actor), layer2: second, layer: layerId,
          kind, name: stdString(event.add(0x18)), hash: hex(event.add(0x38).readU16()),
          clipTime: event.add(0xc).readFloat(), anim: actor.add(second ? 0x398 : 0x380).readU32(),
          current: action(actor.add(0x238).readPointer()) });
  } catch (e) { send({ k: 'error', where: 'event', error: String(e) }); }
}
Interceptor.attach(at('0x141e5b190'), { onEnter(args) { onEvent(args[0], args[2], args[3], false); } });
Interceptor.attach(at('0x141e5b410'), { onEnter(args) { onEvent(args[0], args[2], args[3], true); } });

Interceptor.attach(at('0x141e56ae0'), { onEnter(args) {
  try {
    const hit = args[1];
    out({ k: 'hit_in', obj: entityId(args[0]), target: hit.add(0x94).readU32(), seq: hit.add(0x90).readU16(), index: hit.add(0x92).readU8(),
          now_flag: hit.add(0x98).readU8(), current: action(args[0].add(0x238).readPointer()) });
  } catch (e) { send({ k: 'error', where: 'hit_in', error: String(e) }); }
} });

Interceptor.attach(at('0x141e58fa0'), { onEnter(args) {
  try {
    const hit = args[1], target = args[2];
    // The fifth argument (the action the hit belongs to, or null) is on the stack: rsp + 0x28 at entry.
    const act = this.context.rsp.add(0x28).readPointer();
    out({ k: 'hit', obj: entityId(args[0]), type: typePath(args[0]),
          target: target.isNull() ? hit.add(0x94).readU32() : target.add(0x88).readU32(), seq: hit.add(0x90).readU16(),
          now_flag: hit.add(0x98).readU8(), action: action(act), current: action(args[0].add(0x238).readPointer()) });
  } catch (e) { send({ k: 'error', where: 'hit', error: String(e) }); }
} });

out({ k: 'ready', script: 'poe2-hit-timing', base: m.base.toString(), qpf: freq });
