'use strict';
// Build 26744644, PORTING-POE2.md "The Life pools". Hook only the client's decoded 0x1cf resource update.
// VA 0x141d965e0 stores msg+0x20 at pool+0x38. A handler observation is distinct from a rendered HUD frame.
const exe = Process.getModuleByName('PathOfExileSteam_le2.exe');
function bytes(rva, n) {
    return Array.from(new Uint8Array(exe.base.add(rva).readByteArray(n)), b => b.toString(16).padStart(2, '0')).join('');
}
if (bytes(0x1d9c120, 25) !== '48895c24084889742410574883ec204c8bc9488bfa0fb74a08' ||
    bytes(0x1d9660d, 8) !== '448b452044894138' ||
    bytes(0x1d9c354, 12) !== '86c2d901f6c2d901ffc2d901')
    throw new Error('Unrecognized PoE2 resource handler on this client');

const kernel = Process.getModuleByName('kernel32.dll');
const qpc = new NativeFunction(kernel.getExportByName('QueryPerformanceCounter'), 'int', ['pointer']);
const qpf = new NativeFunction(kernel.getExportByName('QueryPerformanceFrequency'), 'int', ['pointer']);
const clockCell = Memory.alloc(8);
qpf(clockCell);
const hz = clockCell.readU64().toNumber();
let serial = 0;
function emit(o) {
    qpc(clockCell);
    o.t = Math.round(clockCell.readU64().toNumber() * (1e6 / hz));
    o.now = Date.now();
    o.serial = ++serial;
    send(o);
}
const offsets = [0x1a8, 0x200, 0x240];
const names = ['life', 'mana', 'es'];
Interceptor.attach(exe.base.add(0x1d9c120), {
    onEnter(args) {
        try {
            const msg = args[1];
            if (msg.add(8).readU16() !== 0x1cf) return;
            const index = msg.add(0x2c).readU8();
            if (index >= offsets.length) return;
            const pool = args[0].add(offsets[index]);
            this.current = pool.add(0x38);
            this.update = {k: 'pool_observed', obj: msg.add(0x10).readU32(), pool: names[index],
                before: this.current.readS32(), decoded: msg.add(0x20).readS32(), field_0x34: pool.add(0x34).readS32()};
        } catch (e) { emit({k:'pool_gap', error:String(e)}); }
    },
    onLeave() {
        if (!this.update) return;
        try {
            this.update.after = this.current.readS32();
            emit(this.update);
        } catch (e) { emit({k:'pool_gap', error:String(e)}); }
    }
});
emit({k:'ready', script:'poe2-pool-observe', qpf:hz, timestamp_unit:'us'});
