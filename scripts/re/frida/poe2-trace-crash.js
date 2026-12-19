// PoE2 1.0 (PathOfExileSteam_le2.exe): first-chance access violations with an image-relative backtrace, a few
// registers, the 0x40 bytes at r13, and whether the fault came from inside the Actor's stance listener (0x142224b40,
// which patch_position.py's "stance" site lets run in lockstep).
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --log logs/crash.log scripts/re/frida/poe2-trace-crash.js
// Found with it (2026-12-20): the Actor update's 0.5.5 skill-change bit read as 1.0's MinionType list (0x1402b0811).
const m = Process.getModuleByName('PathOfExileSteam_le2.exe');
const B = ptr('0x140000000');
const at = v => m.base.add(ptr(v).sub(B));
const va = p => (p.compare(m.base) >= 0 && p.compare(m.base.add(m.size)) < 0) ? '0x' + p.sub(m.base).add(B).toString(16) : p.toString();
const hex = p => { try { return Array.from(new Uint8Array(p.readByteArray(0x40))).map(x => x.toString(16).padStart(2, '0')).join(''); } catch (e) { return null; } };

let inStance = 0;
Interceptor.attach(at('0x142224b40'), { onEnter() { inStance++; }, onLeave() { inStance--; } });

Process.setExceptionHandler(d => {
  if (d.type !== 'access-violation') return false;
  const c = d.context;
  send({exc: d.type, at: va(d.address), mem: d.memory ? d.memory.address.toString() : null, inStance,
        regs: {rax: c.rax.toString(), rbx: c.rbx.toString(), rcx: c.rcx.toString(), rdx: c.rdx.toString(),
               rsi: c.rsi.toString(), rdi: c.rdi.toString(), r13: c.r13.toString(), r14: c.r14.toString()},
        r13: hex(c.r13), bt: Thread.backtrace(c, Backtracer.ACCURATE).slice(0, 24).map(va)});
  return false;   // the client handles or crashes as usual
});
send({k: 'ready'});
