// Steam build 26744644: where the PoE2 client dies, and what it was reading. Read-only: it hooks, reads and logs.
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/client-crash.log scripts/re/frida/poe2-crash.js
//   (with the hit-timing tool too: ... scripts/re/frida/poe2-crash.js scripts/re/frida/poe2-hit-timing.js)
// Every native exception the client raises (first chance: a crash is the one it does not survive) is sent once as
// {"k": "crash"}: the time (HH:mm:ss.fff, the Gateway log's clock, and Date.now() ms), the exception type, the faulting
// instruction as a VA at the image base 0x140000000 (what scripts/re/poe2/fn.py and around.py take) with its bytes, the
// memory access, the registers, a backtrace (image VAs; other modules as name+offset) and the last S→C messages the
// client took (PORTING-POE2.md "Contagion crash", "Crash catcher"):
//   0x1421317e0  the instance dispatcher (state, ?, &message): every S→C message, id at message +8.
//   0x142143b00  the world handler (world, message): object messages, the object id at message +0x10.
//   0x141dc2990  the Buffs component's handler (buffs, message), 0x1eb–0x1ed: for 0x1eb the instance (+0x20), the
//                BuffDefinitions row's Id (+0x28 → the row's +0, a UTF-16 string), the flags' display byte (+0x88) and
//                the trailing implementation list (+0x90 begin / +0x98 end: its length and first u32s); for 0x1ec the
//                instance. These are the client's own copies of what the Gateway sent.
// Each hook is guarded on its first bytes, so another build refuses to start instead of crashing. Messages are kept
// in memory only (the last 200) and sent with the crash, so the tool costs nothing until something goes wrong.
'use strict';
(() => {
  const image = Process.findModuleByName('PathOfExileSteam_le2.exe') || Process.enumerateModules()[0];
  const B = ptr('0x140000000');
  const at = v => image.base.add(ptr(v).sub(B));
  const inImage = p => p.compare(image.base) >= 0 && p.compare(image.base.add(image.size)) < 0;
  const where = p => {
    if (p === null || p === undefined) return null;
    if (inImage(p)) return '0x' + p.sub(image.base).add(B).toString(16);
    const mod = Process.findModuleByAddress(p);
    return mod ? `${mod.name}+0x${p.sub(mod.base).toString(16)}` : p.toString();
  };
  const hexAt = (p, n) => Array.from(new Uint8Array(p.readByteArray(n))).map(b => b.toString(16).padStart(2, '0')).join('');
  const guard = (va, hex) => {
    const got = hexAt(at(va), hex.length / 2);
    if (got !== hex) throw new Error(`bytes at ${va} are ${got}, not ${hex}: not Steam build 26744644`);
  };
  guard('0x1421317e0', '488bc4488958104c894018488948085556574154415541564157488da8b8f9ff');
  guard('0x142143b00', '48895c24105556574154415541564157488dac2480feffff4881ec800200000f');
  guard('0x141dc2990', '48895c24085556574154415541564157488dac2410fcffff4881ecf00400004c');

  const pad = (n, w) => String(n).padStart(w, '0');
  const clock = () => {
    const d = new Date();
    return `${pad(d.getHours(), 2)}:${pad(d.getMinutes(), 2)}:${pad(d.getSeconds(), 2)}.${pad(d.getMilliseconds(), 3)}`;
  };
  const hex = v => '0x' + (v >>> 0).toString(16);

  // The last messages, oldest first. The clock ones (several a second) are left out, as the Gateway's PacketHistory
  // does: the 0x1c tick answers and the 0x2b5 frame ends.
  const Kept = 200;
  const taken = [];
  const keep = o => { o.time = clock(); taken.push(o); if (taken.length > Kept) taken.shift(); };
  const skipped = new Set([0x1c, 0x2b5]);

  Interceptor.attach(at('0x1421317e0'), { onEnter(args) {
    try {
      const msg = args[2].readPointer();
      if (msg.isNull()) return;
      const id = msg.add(8).readU16();
      if (!skipped.has(id)) keep({ in: hex(id) });
    } catch (e) { }
  } });

  Interceptor.attach(at('0x142143b00'), { onEnter(args) {
    try {
      const msg = args[1];
      const id = msg.add(8).readU16();
      if (skipped.has(id)) return;
      keep({ world: hex(id), object: hex(msg.add(0x10).readU32()) });
    } catch (e) { }
  } });

  // A buff message as the Buffs component takes it.
  Interceptor.attach(at('0x141dc2990'), { onEnter(args) {
    try {
      const buffs = args[0], msg = args[1];
      const id = msg.add(8).readU16();
      const o = { buffs: hex(id), component: buffs.isNull() ? 'null (the object has no Buffs component)' : buffs.toString(),
                  object: hex(msg.add(0x10).readU32()), instance: msg.add(0x20).readU16() };
      if (id === 0x1eb) {
        try { o.row = msg.add(0x28).readPointer().readPointer().readUtf16String(64); } catch (e) { o.row = null; }
        o.source = hex(msg.add(0x64).readU32());
        o.display = msg.add(0x88).readU8();
        const begin = msg.add(0x90).readPointer(), end = msg.add(0x98).readPointer();
        const n = begin.isNull() ? 0 : end.sub(begin).toInt32() / 4;
        o.list = { length: n, begin: begin.toString(), first: [] };
        for (let k = 0; k < Math.min(n, 12); k++) o.list.first.push(begin.add(4 * k).readU32() >>> 0);
      }
      keep(o);
    } catch (e) { keep({ buffs: 'unreadable', err: String(e) }); }
  } });

  const registers = ['rip', 'rsp', 'rbp', 'rax', 'rbx', 'rcx', 'rdx', 'rsi', 'rdi', 'r8', 'r9', 'r10', 'r11', 'r12', 'r13', 'r14', 'r15'];
  // A client that raises and handles its own exceptions in a loop would flood the log: at most 20 reports a minute.
  let reports = 0, windowStart = Date.now();
  Process.setExceptionHandler(d => {
    if (Date.now() - windowStart > 60000) { windowStart = Date.now(); reports = 0; }
    if (reports++ >= 20) return false;
    const regs = {};
    for (const r of registers) try { regs[r] = d.context[r].toString() + (inImage(d.context[r]) ? ` (${where(d.context[r])})` : ''); } catch (e) { }
    let code = null;
    try { code = hexAt(d.address, 16); } catch (e) { }
    let stack = [];
    try { stack = Thread.backtrace(d.context, Backtracer.ACCURATE).slice(0, 32).map(where); } catch (e) { }
    if (stack.length === 0) try { stack = Thread.backtrace(d.context, Backtracer.FUZZY).slice(0, 32).map(where); } catch (e) { }
    send({
      k: 'crash', time: clock(), now: Date.now(), type: d.type, at: where(d.address), code,
      memory: d.memory ? { operation: d.memory.operation, address: d.memory.address.toString() } : null,
      thread: Process.getCurrentThreadId(), registers: regs, backtrace: stack, lastTaken: taken.slice(),
    });
    return false;   // the client's own handling (or its crash) goes on
  });

  send({ k: 'ready', script: 'poe2-crash', base: image.base.toString(), module: image.name, now: Date.now() });
})();
