// PoE2 1.0 (PathOfExileSteam_le2.exe, sha256 e2631a38...): how the client picks the player's animation stance.
//   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/stance.log scripts/re/frida/poe2-trace-stance.js
// 0x142224b40 builds the stance from the Inventories component: for each weapon set it asks 0x1421e3820 for the
// visual record of an Inventories.dat row's visual slot (byte +0x17), reads the record's type (ItemClasses row + 1),
// then 0x142224810 joins the hands' ItemStances Ids into the stance string ("" -> "default").
const m = Process.getModuleByName('PathOfExileSteam_le2.exe');
const B = ptr('0x140000000');
const at = va => m.base.add(ptr(va).sub(B));
const va = p => (p.compare(m.base) >= 0 && p.compare(m.base.add(m.size)) < 0) ? '0x' + p.sub(m.base).add(B).toString(16) : p.toString();
const wstr = p => { try { return p.isNull() ? null : p.readUtf16String(); } catch (e) { return '?'; } };
// An MSVC std::wstring: data inline below 8 units, else a pointer; size at +0x10, capacity at +0x18.
const stdw = p => { try { const cap = p.add(0x18).readU64().toNumber(); return (cap > 7 ? p.readPointer() : p).readUtf16String(p.add(0x10).readU64().toNumber()); } catch (e) { return '?'; } };

let n = 0;
const LIMIT = 400;

Interceptor.attach(at('0x1421e3820'), {
  onEnter(args) { this.comp = args[0]; this.slot = args[1].toInt32() & 0xff; },
  onLeave(ret) {
    if (n++ > LIMIT) return;
    let type = null, bytes = null;
    if (!ret.isNull()) { try { type = ret.readU32(); bytes = ret.readByteArray(0x20); } catch (e) { type = '?'; } }
    const arr = []; try { const a = this.comp.add(0x120).readPointer(), b = this.comp.add(0x128).readPointer();
      for (let p = a; p.compare(b) < 0 && arr.length < 24; p = p.add(0x88)) arr.push([p.readU8(), p.add(8).readU32()]); } catch (e) {}
    send({k: 'slot', slot: this.slot, ret: va(ret), type,
          raw: bytes ? Array.from(new Uint8Array(bytes)).map(x => x.toString(16).padStart(2, '0')).join('') : null,
          records: arr});
  }
});

Interceptor.attach(at('0x142224810'), {
  onEnter(args) { this.out = args[0]; this.main = args[2]; this.off = args[3]; },
  onLeave() {
    if (n++ > LIMIT) return;
    const name = r => { try { if (r.isNull()) return null; const d = r.add(8).readPointer(); return d.isNull() ? '(no row)' : wstr(d.readPointer()); } catch (e) { return '?'; } };
    send({k: 'stance', main: va(this.main), mainId: name(this.main), off: va(this.off), offId: name(this.off), stance: stdw(this.out)});
  }
});

send({k: 'ready', base: m.base.toString()});
