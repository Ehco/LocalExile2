// Steam build 26744644 (PathOfExileSteam_le2.exe): how the client plays a stun (PORTING-POE2.md, "Wave 82" and the
// player's stun). Read-only: it hooks, reads and logs; it never calls or writes game code.
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --log logs/stun.log scripts/re/frida/poe2-trace-stun.js
// One JSON line per event, with now (Date.now(), to line up with logs/gateway.log). Object ids are the server's (Actor +8
// → entity +0x88). Hooks (each guarded on its first bytes, so another build refuses to start instead of crashing):
//   0x141e58090  the heavy stun bar's lambda (closure): k "bar". The hit's full byte (closure +0 → u8), crushing blow
//                (+8 → u8), immune (+0x18 → u8: cannot_be_heavy_stunned, a player's inherent immunity), blocked (+0x58 →
//                u8: an action that cannot be interrupted), and the target's bar (Actor +0x4e8 of +0x4e4) before.
//   0x141e60970  Actor vtable +0xe0, the hit reaction (actor, hit): k "react". The hit's stun ms (+0x50), flags (+0x52:
//                0x400 a stun), +0x55 (bit 0 heavy, bit 2 electrocute) and angle (+0x59); on return whether it played.
//   0x141e601a0  Actor vtable +0x100, InterruptActionsForDuration (actor, seconds, row, mode): k "interrupt". The
//                Animation row (r8) and mode (r9: 0 from S→C 0x1fc, 1 heavy stun, 2 electrocute, 3 light stun); on
//                return whether it ran. A row the Actor lacks shows in Client.txt ("doesn't have the animation").
//   0x1419eadc0 / 0x1419eadf0  set / clear Actor +0x2a1 bit 0x40, one of the windows that lift a player's heavy stun
//                immunity (0x141e578cc): k "window" on / off with the owner's id and the action's skill id (helper +8 →
//                action, +0xf8 → skill, +0x40) and action id (+0x120). The helper (vtable 0x143414810) belongs to the
//                actions ShieldBlock, Parry, ChannelShieldCharge, ShieldDrum and RuneWard (StunPoe2.WindowOf).
//   0x141e5ef30  Actor vtable +0x210, the ride on a mount (actor, mount): k "mount" (+0x2a2 bit 8 with +0x4a0, the other
//                window, 0x141e578d5).
// The live check (Game_POE2_STUN=1, Game_POE2_TRACE=1): let monsters hit the player. Each light stun is a "react" with
// flags & 0x400 and ms 500, then an "interrupt" with row 146-149 and mode 3 that returns true, and the character flinches.
// Every "bar" on the player has immune 1 unless a "window" is on: that is the player's inherent heavy stun immunity.
// The windows (PORTING-POE2.md wave 82, "When a player can be heavy-stunned"): Raise Shield, Parry, Shield Charge,
// Resonating Shield, Runic Reprieve. Each "window" on / off pair, against the gateway's 0x1c8 of the same skill, gives
// the client's open / close times to compare with the server's (StunPoe2.WindowOf: 0, Parry's close 0.3 s, Shield
// Charge's open 0.416 s, the action's end).
'use strict';
const m = Process.getModuleByName('PathOfExileSteam_le2.exe');
const B = ptr('0x140000000');
const at = v => m.base.add(ptr(v).sub(B));
const hexAt = (p, n) => Array.from(new Uint8Array(p.readByteArray(n))).map(b => b.toString(16).padStart(2, '0')).join('');
const guard = (va, hex) => {
  const got = hexAt(at(va), hex.length / 2);
  if (got !== hex) throw new Error(`bytes at ${va} are ${got}, not ${hex}: not Steam build 26744644`);
};
guard('0x141e58090', '40574883ec40488b01488bf90f57c980');
guard('0x141e60970', '48895c241048896c241848897c242041');
guard('0x141e601a0', '488bc448895810488970185557415441');
guard('0x1419eadc0', '40534883ec20488b4108488bd9488b90');
guard('0x1419eadf0', '40534883ec20488b4108488bd9488b90');
guard('0x141e5ef30', '48895c24105556574154415541564157');

const out = o => { o.now = Date.now(); send(o); };
const idOf = actor => { try { return actor.add(8).readPointer().add(0x88).readU32(); } catch (e) { return null; } };
const u8At = p => { try { return p.readPointer().readU8(); } catch (e) { return null; } };

Interceptor.attach(at('0x141e58090'), { onEnter(args) {
  try {
    const c = args[0], target = c.add(0x28).readPointer();
    out({ k: 'bar', id: idOf(target), full: u8At(c), crushing: u8At(c.add(8)), immune: u8At(c.add(0x18)),
      blocked: u8At(c.add(0x58)), bar: target.add(0x4e8).readS32(), threshold: target.add(0x4e4).readS32() });
  } catch (e) { out({ k: 'error', where: 'bar', error: String(e) }); }
} });

Interceptor.attach(at('0x141e60970'), {
  onEnter(args) {
    try {
      const hit = args[1];
      this.o = { k: 'react', id: idOf(args[0]), ms: hit.add(0x50).readU16(), flags: hit.add(0x52).readU16(),
        b55: hit.add(0x55).readU8(), angle: hit.add(0x59).readU8() };
    } catch (e) { this.o = { k: 'error', where: 'react', error: String(e) }; }
  },
  onLeave(r) { this.o.played = (r.toUInt32() & 0xff) !== 0; out(this.o); },
});

Interceptor.attach(at('0x141e601a0'), {
  onEnter(args) { this.o = { k: 'interrupt', id: idOf(args[0]), row: args[2].toUInt32(), mode: args[3].toUInt32() }; },
  onLeave(r) { this.o.ran = (r.toUInt32() & 0xff) !== 0; out(this.o); },
});

for (const [va, on] of [['0x1419eadc0', true], ['0x1419eadf0', false]])
  Interceptor.attach(at(va), { onEnter(args) {
    let owner = null, skill = null, action = null;
    try {
      const a = args[0].add(8).readPointer();
      owner = a.add(0xf0).readPointer().add(8).readPointer().add(0x88).readU32();
      action = a.add(0x120).readU16();
      skill = a.add(0xf8).readPointer().add(0x40).readU32();
    } catch (e) { }
    out({ k: 'window', on, owner, skill, action });
  } });

Interceptor.attach(at('0x141e5ef30'), { onEnter(args) {
  let mount = null;
  try { if (!args[1].isNull()) mount = args[1].add(0x88).readU32(); } catch (e) { }
  out({ k: 'mount', id: idOf(args[0]), mount });
} });

out({ k: 'ready' });
