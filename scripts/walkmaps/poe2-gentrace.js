// PoE2 level-generator trace (Frida; loaded by poe2_walkmap.py beside poe2-walkmap.js). The PoE2 twin of walkmaps.js
// `hookGeneration` (Agents/docs/re/011-level-generation.md §8): while the client generates an area, every random draw on
// the generating thread, then the finished tile grid, the seeds and the tile hash. poe2_walkmap.py writes them as
// data/walkability/<area>_seed<seed>.gen.json in the PoE1 trace format (and .doodads.json).
//
// Steam build 26744644 (PathOfExileSteam.exe sha256 dfc10ef7…10dcca). Every address is checked against its first 16
// bytes; on another build nothing is hooked ('refused'). Read-only: nothing in the client is written or called except
// ntdll!NtQueryInformationThread (to find the generating thread's TLS block, once per load).
//
// Cost (C-trace-tooling.md): outside a level load only the generator's entry is hooked (one JS call per load). The RNG,
// stage and doodad hooks are attached when the generator starts and detached when it returns. The RNG hooks run
// in JS on the generating thread only (a thread-id compare elsewhere), a 24-byte record per draw.
//
//   0x14200d7c0 generate(gen): "Generating terrain..."; gen +0x28 tile grid (+0x18 / +0x20 u64 w, h in tiles, +0x28
//     entries of 0x38: +0 tile, +8 def (+8 wstring .tdt), +0x30 i16 height, +0x34 / +0x35 flags, +0x36 rotation),
//     gen +0x30 params (+4 u32 seed asked, +8 u32 seed used: the RNG's seed after retries), gen +0x38 world (+0xa0
//     WorldAreas row, row +0 → id; +0xc4 u8 area level; +0x11c tile hash, 0x141d21350).
//   RNG: TLS[0] +0x20190 → { u32 seed; u8 disabled; mt19937 at +8 (MSVC double-buffer, 0x1390 bytes) }, seeded by
//     0x141faad90(seed, disabled). The LCG (MSVC rand) state is TLS[0] +0x170, set to the tile hash after the layout.
//   draws [kind, caller VA, argument, result(, extra)]:
//     'n' Next(n)        0x141faafe0: Uniform(max(n, 1)); 0 without a draw when the RNG is disabled.
//     'u' Uniform(urng,n) 0x141f1c020 called directly (MSVC _Rng_from_urng; n <= 1 draws nothing).
//     'g' Range(lo, hi)  0x141fab0b0: lo + Uniform(hi - lo + 1); lo without a draw when disabled. Written as
//                        ['g', caller, n = hi - lo + 1 (0: all 2^32), result - lo, lo], so [2] / [3] read like 'u'.
//     'i' IntRange(&{a,b}, urng) 0x141f196f0 (uniform_int_distribution<int>): ['i', caller, n, result - a, a].
//     'r' a raw mt19937 draw (0x140a65f30) not made inside the helpers above (e.g. the reseed 0x141faaf00 on a retry).
//     'l' LcgBelow(n)    0x14102ec20: LCG bits until < n (the PoE2 client has no LcgBits; PickIndex inlines the LCG).
//     'L' the LCG state changed outside 'l' since the last record (inlined LCG code): ['L', caller of the next record,
//         state before, state after].
const IMAGE_BASE = ptr('0x140000000');
const BUILD = 'Steam 26744644';
const FN = {
  generate: ['0x14200d7c0', '4c8bdc49894b08535657415441554156', 0xa44],
  next: ['0x141faafe0', '48895c24084889742410574883ec3065', 0xcc],
  range: ['0x141fab0b0', '48895c2408488974241048897c241841', 0xc2],
  intRange: ['0x141f196f0', '48895c2408574883ec30448b01bf0000', 0x89],
  uniform: ['0x141f1c020', '48895c240848896c2410488974241848', 0x99],
  raw: ['0x140a65f30', '448b1941b9700200004c8bc1453bd975', 0x40],
  lcgBelow: ['0x14102ec20', '40578d51ff8bf983f902730433c05fc3', 0xb5],
  // Doodad creation (PoE1 0x142042360, same prologue, beside "Generating doodads..." 0x1420042d0): (gen, record),
  // record +0 i32 x, +4 y (grid cells), +0x14 f32 angle, +0x30 type handle, +0x38 .ao handle.
  doodad: ['0x142004050', '4c8bdc49895310535657415441554156', 0x27d],
};
// Tile graph stage boundaries (PoE1 §3e/§3f). Matched by prologue and position to the PoE1 functions; the graph is
// found among the argument's candidate pointers by its shape (edges vector +0x10, nodes +0x28), see graphOf.
//   [name, va, first bytes, on entry only, confidence]
const STAGES = [
  ['special', '0x1420da030', '48895c24184889742420555741544156', false, 'high: calls relax'],
  ['relax', '0x1420db450', '488bc448895810448840184889480855', true, 'high: unique PoE1 prologue, 0x98-byte records'],
  ['route', '0x1420dd220', '48895c24185556574154415541564157', false, 'medium: PoE1 offset from relax'],
  ['virtualNode', '0x1420d62c0', '4885d20f842201000048894c24085553', false, 'high: node edge slots +0x58..+0x70'],
  ['corners', '0x1420ccc40', '48895c2410488974241855574156488d', false, 'low: PoE1 prologue, offset off by 0x2c0'],
];
const RECORD = 24, CAPACITY = 1 << 21;   // 48 MB of draws; more is counted in `dropped`
const MAX_NODES = 20000, MAX_POINTS = 4096, MAX_DOODADS = 400000;

const exe = Process.enumerateModules().find(m => m.name.toLowerCase().endsWith('.exe'));
const at = va => exe.base.add(ptr(va).sub(IMAGE_BASE));
const vaOf = p => '0x' + p.sub(exe.base).add(IMAGE_BASE).toString(16);
const hex = (p, n) => Array.from(new Uint8Array(p.readByteArray(n))).map(b => b.toString(16).padStart(2, '0')).join('');
const inImage = (va, n) => at(va).compare(exe.base) >= 0 && at(va).add(n).compare(exe.base.add(exe.size)) <= 0;
const wstring = s => s.add(0x18).readU64().compare(7) > 0 ? s.readPointer().readUtf16String() : s.readUtf16String();
const handlePath = h => { try { return h.isNull() ? null : h.add(8).readPointer().readUtf16String(); } catch (e) { return null; } };

const mismatch = Object.entries(FN).find(([, [va, bytes]]) => !inImage(va, 16) || hex(at(va), 16) !== bytes);
if (!exe || mismatch) {
  send({ type: 'refused', reason: `generation trace: ${exe ? exe.name : 'no .exe'} is not PoE2 ${BUILD} (${mismatch ? mismatch[0] + ' ' + mismatch[1][0] : ''} does not match)` });
} else {
  install();
}

function install() {
  const span = name => [at(FN[name][0]), at(FN[name][0]).add(FN[name][2])];
  // The RNG hooks are plain JS (live 2026-11-29 the CModule version crashed the client: its globals were read-only to
  // the script, and once loaded the client faulted executing in the module's region on its next generation). The cost
  // is one JS call per draw on the generating thread only: a few thousand to tens of thousands per area.
  const spans = ['next', 'range', 'intRange', 'uniform'].map(span);
  const within = (p, i) => p.compare(spans[i][0]) >= 0 && p.compare(spans[i][1]) < 0;
  const nested = p => within(p, 0) || within(p, 1) || within(p, 2);
  const buffer = Memory.alloc(CAPACITY * RECORD);
  let count = 0, dropped = 0, lcg = null, lcgLast = 0;
  function push(kind, caller, arg, result, extra) {
    if (count >= CAPACITY) { dropped++; return; }
    const r = buffer.add(count * RECORD);
    r.writeU32(kind.charCodeAt(0)); r.add(4).writeU32(arg >>> 0); r.add(8).writePointer(caller);
    r.add(16).writeU32(result >>> 0); r.add(20).writeU32(extra >>> 0);
    count++;
  }
  function lcgCheck(caller) {
    if (lcg === null) return;
    const v = lcg.readU32();
    if (v !== lcgLast) { push('L', caller, lcgLast, v, 0); lcgLast = v; }
  }
  const u32 = p => p.toUInt32();
  function enter(ctx) { ctx.on = ctx.threadId === thread; if (ctx.on) ctx.caller = ctx.returnAddress; return ctx.on; }
  const rngHooks = [
    ['next', {
      onEnter(a) { if (!enter(this)) return; this.a = u32(a[0]); if (!nested(this.caller)) lcgCheck(this.caller); },
      onLeave(r) { if (this.on) push('n', this.caller, this.a, u32(r), 0); } }],
    ['uniform', {
      onEnter(a) { if (!enter(this)) return; this.a = u32(a[1]); if (!nested(this.caller)) lcgCheck(this.caller); },
      onLeave(r) { if (this.on && !nested(this.caller)) push('u', this.caller, this.a, u32(r), 0); } }],
    ['range', {
      onEnter(a) { if (!enter(this)) return; this.a = u32(a[0]); this.b = Math.max(u32(a[1]), this.a); lcgCheck(this.caller); },
      onLeave(r) { if (this.on) push('g', this.caller, this.b - this.a + 1, u32(r) - this.a, this.a); } }],
    ['intRange', {
      onEnter(a) {
        if (!enter(this)) return;
        try { this.a = a[0].readU32(); this.b = a[0].add(4).readU32(); } catch (e) { this.on = false; return; }
        lcgCheck(this.caller);
      },
      onLeave(r) { if (this.on) push('i', this.caller, this.b - this.a + 1, u32(r) - this.a, this.a); } }],
    ['raw', {
      onEnter() { if (!enter(this)) return; if (!nested(this.caller) && !within(this.caller, 3)) lcgCheck(this.caller); },
      onLeave(r) { if (this.on && !nested(this.caller) && !within(this.caller, 3)) push('r', this.caller, 0, u32(r), 0); } }],
    ['lcgBelow', {
      onEnter(a) { if (!enter(this)) return; this.a = u32(a[0]); if (!nested(this.caller)) lcgCheck(this.caller); },
      onLeave(r) { if (!this.on) return; push('l', this.caller, this.a, u32(r), 0); if (lcg !== null) lcgLast = lcg.readU32(); } }],
  ];
  const ntQuery = new NativeFunction(Process.getModuleByName('ntdll.dll').getExportByName('NtQueryInformationThread'),
    'int', ['pointer', 'int', 'pointer', 'uint', 'pointer']);
  const basic = Memory.alloc(0x30);
  // TLS[0] of the calling thread (the exe's static TLS slot: the client reads gs:[0x58] → [0]).
  const tlsBlock = () => {
    if (ntQuery(ptr(-2), 0, basic, 0x30, NULL) !== 0) return null;
    return basic.add(8).readPointer().add(0x58).readPointer().readPointer();
  };

  let thread = null, outerSp = ptr(0), gen = null, seed = 0, params0 = 0, listeners = [], tls = null;
  let graphs = [], relaxRecords = [], doodads = [], doodadModels = new Map(), started = 0;
  const drawCount = () => count;

  function attachLoadHooks() {
    for (const [name, callbacks] of rngHooks)
      listeners.push(Interceptor.attach(at(FN[name][0]), callbacks));
    for (const [name, va, bytes, onEntry] of STAGES) {
      if (hex(at(va), 16) !== bytes) { send({ type: 'refused', reason: `graph stage ${name} (${va}) does not match` }); continue; }
      listeners.push(Interceptor.attach(at(va), {
        onEnter(a) {
          this.on = this.threadId === thread;
          if (!this.on) return;
          try {
            this.graph = graphOf(a[0]);
            if (this.graph === null) { this.on = false; return; }
            if (name === 'route') snapshot('beforeRoute', this.graph);
            if (onEntry) {
              snapshot(name, this.graph);
              this.on = false;
              if (name === 'relax') relaxRecords.push(relaxRecordsOf(a[1]));
            }
          } catch (e) { this.on = false; send({ type: 'error', message: `graph ${name}: ${e}` }); }
        },
        onLeave() {
          if (!this.on) return;
          try { snapshot(name, this.graph); } catch (e) { send({ type: 'error', message: `graph ${name}: ${e}` }); }
        },
      }));
    }
    listeners.push(Interceptor.attach(at(FN.doodad[0]), {
      onEnter(a) {
        if (this.threadId !== thread || doodads.length >= MAX_DOODADS) return;
        try {
          const r = a[1], model = handlePath(r.add(0x38).readPointer());
          if (!model) return;
          if (!doodadModels.has(model)) doodadModels.set(model, doodadModels.size);
          doodads.push([doodadModels.get(model), r.readS32(), r.add(4).readS32(), Math.round(r.add(0x14).readFloat() * 1e4) / 1e4]);
        } catch (e) { send({ type: 'error', message: 'doodad: ' + e }); }
      },
    }));
    Interceptor.flush();
  }

  function detachLoadHooks() {
    for (const l of listeners) l.detach();
    listeners = [];
    Interceptor.flush();
  }

  Interceptor.attach(at(FN.generate[0]), {
    onEnter(a) {
      // A call on the traced thread no deeper than the traced one: that generation threw and never returned.
      // So did one that stalled and was sent as failed, when another thread generates next.
      if (thread !== null && ((this.threadId === thread && this.context.sp.compare(outerSp) >= 0) || sentFailed === gen)) {
        stop();
        detachLoadHooks();
      }
      if (thread !== null) return;
      try {
        gen = a[0];
        const params = gen.add(0x30).readPointer();
        params0 = params.readU32();
        seed = params.add(4).readU32();
        tls = tlsBlock();
        count = 0;
        dropped = 0;
        lcg = tls === null ? null : tls.add(0x170);
        lcgLast = lcg === null ? 0 : lcg.readU32();
        graphs = []; relaxRecords = []; doodads = []; doodadModels = new Map();
        started = Date.now();
        thread = this.threadId;
        outerSp = this.context.sp;
        attachLoadHooks();
      } catch (e) {
        send({ type: 'error', message: 'generation start: ' + e });
        stop();
        detachLoadHooks();
      }
    },
    onLeave() {
      if (thread === null || this.threadId !== thread) return;
      detachLoadHooks();
      try { sendTrace('generation'); } catch (e) { send({ type: 'error', message: 'generation: ' + e }); }
      stop();
    },
  });

  function stop() {
    thread = null;
    gen = null;
  }

  // The trace as it stands. The draws go as raw 24-byte records (u32 kind, u32 argument, u64 caller, u32 result, u32
  // extra); poe2_walkmap.py turns them into [kind, caller VA, argument, result(, extra)].
  function sendTrace(type) {
    const world = gen.add(0x38).readPointer();
    const row = world.add(0xa0).readPointer();
    let area = '';
    try { area = row.isNull() ? '' : row.readPointer().readUtf16String(); } catch (e) { area = ''; }
    const grid = gen.add(0x28).readPointer();
    const w = grid.isNull() ? 0 : grid.add(0x18).readU64().toNumber(), h = grid.isNull() ? 0 : grid.add(0x20).readU64().toNumber();
    const tiles = [];
    if (!grid.isNull() && w * h <= 1 << 20) {
      const entries = grid.add(0x28).readPointer();
      for (let y = 0; y < h; y++)
        for (let x = 0; x < w; x++) {
          const e = entries.add((y * w + x) * 0x38);
          if (e.readPointer().isNull()) continue;
          const def = e.add(8).readPointer();
          tiles.push([x, y, def.isNull() ? null : wstring(def.add(8)), e.add(0x30).readS16(), e.add(0x36).readU8(),
                      e.add(0x34).readU8(), e.add(0x35).readU8()]);
        }
    }
    const params = gen.add(0x30).readPointer();
    let rng = null;
    try {
      const r = tls === null ? NULL : tls.add(0x20190).readPointer();
      rng = r.isNull() ? null : { seed: r.readU32(), disabled: r.add(4).readU8() };
    } catch (e) { rng = null; }
    const n = drawCount();
    send({ type, client: 'poe2', build: BUILD, area, level: world.add(0xc4).readU8(), seed, finalSeed: params.add(8).readU32(),
           params0, rng, tileHash: world.add(0x11c).readU32(), w, h, tiles, records: n, dropped,
           base: exe.base.toString(), imageBase: IMAGE_BASE.toString(), graphs, relaxRecords,
           doodads: { models: Array.from(doodadModels.keys()), doodads }, seconds: (Date.now() - started) / 1000 },
         buffer.readByteArray(n * RECORD));
  }

  // A generation that has drawn nothing for 8 s unfinished: the client threw and hangs on its error (PoE1 §8).
  let seen = -1, still = 0, sentFailed = null;
  setInterval(() => {
    if (thread === null || gen === null) { seen = -1; return; }
    const n = drawCount();
    if (n !== seen) { seen = n; still = 0; return; }
    if (++still < 4 || sentFailed === gen) return;
    sentFailed = gen;
    try { sendTrace('generation-failed'); } catch (e) { send({ type: 'error', message: 'failed generation: ' + e }); }
  }, 2000);

  // The tile graph: edges vector +0x10, nodes +0x28 (vectors of pointers). The stage functions take it at different
  // depths of their first argument (PoE1: arg, *arg, *(arg+0x20), *(*(arg+0x78)+0x20)); the first that has the shape wins.
  function graphOf(a0) {
    const tries = [() => a0, () => a0.readPointer(), () => a0.add(0x20).readPointer(), () => a0.add(0x78).readPointer().add(0x20).readPointer()];
    for (const t of tries) {
      try { const g = t(); if (isGraph(g)) return g; } catch (e) { }
    }
    return null;
  }
  function vectorLength(p, size) {
    const b = p.readPointer(), e = p.add(8).readPointer();
    if (b.isNull() && e.isNull()) return 0;
    const n = e.sub(b).toInt32();
    return n < 0 || n % size !== 0 ? -1 : n / size;
  }
  function isGraph(g) {
    if (g.isNull()) return false;
    const nodes = vectorLength(g.add(0x28), 8), edges = vectorLength(g.add(0x10), 8);
    if (nodes <= 0 || nodes > MAX_NODES || edges < 0 || edges > MAX_NODES) return false;
    const n = g.add(0x28).readPointer().readPointer();
    const len = n.add(0x30).readU64().toNumber();
    return len < 256;   // node +0x20 tag: a std::wstring
  }
  function vector(p, size, max) {
    const n = vectorLength(p, size);
    if (n < 0 || n > max) throw new Error(`vector of ${n}`);
    const out = [];
    for (let i = 0, q = p.readPointer(); i < n; i++, q = q.add(size)) out.push(q);
    return out;
  }
  // [stage, draws so far, nodes, edges], as walkmaps.js: node [x +0x4c, y +0x50, tag +0x20, height +0x48, edge slots
  // +0x58..+0x70, placed +0x88]; edge [node +0x20, node +0x28, type +0x38, points +8, flags, v-end points +0x4c,
  // end offsets +0x70, widths +0x80 / +0x84]. Laid out as PoE1's; unchecked in PoE2 beyond the node edge slots.
  function snapshot(name, graph) {
    const nodes = vector(graph.add(0x28), 8, MAX_NODES).map(p => p.readPointer());
    const edges = vector(graph.add(0x10), 8, MAX_NODES).map(p => p.readPointer());
    const ni = new Map(nodes.map((n, i) => [n.toString(), i])), ei = new Map(edges.map((e, i) => [e.toString(), i]));
    const idx = (m, p) => p.isNull() ? null : (m.has(p.toString()) ? m.get(p.toString()) : -1);
    const typePath = e => { try { return wstring(e.add(0x38).readPointer().add(8)); } catch (x) { return null; } };
    graphs.push([name, drawCount(),
      nodes.map(n => [n.add(0x4c).readS32(), n.add(0x50).readS32(), wstring(n.add(0x20)), n.add(0x48).readS32(),
                      [0, 1, 2, 3].map(k => idx(ei, n.add(0x58 + 8 * k).readPointer())), n.add(0x88).readU8()]),
      edges.map(e => [idx(ni, e.add(0x20).readPointer()), idx(ni, e.add(0x28).readPointer()), typePath(e),
                      vector(e.add(8), 8, MAX_POINTS).map(p => [p.readS32(), p.add(4).readS32()]),
                      [e.add(0x48).readU8(), e.add(0x49).readU8(), e.add(0x4a).readU8(), e.add(0x6d).readU8()],
                      [0, 1, 2, 3, 4, 5, 6, 7].map(k => e.add(0x4c + 4 * k).readS32()),
                      [0, 1, 2, 3].map(k => e.add(0x70 + 4 * k).readS32()), [e.add(0x80).readS32(), e.add(0x84).readS32()]])]);
  }
  // The relaxation's placement records (0x98 bytes each, the vector in its second argument), as walkmaps.js.
  function relaxRecordsOf(list) {
    return vector(list, 0x98, MAX_NODES).map(r => {
      const n = r.add(0x78).readPointer();
      return [n.add(0x4c).readS32(), n.add(0x50).readS32(), r.add(0x70).readS32(), r.add(0x74).readS32(),
              r.add(0x40).readU8(), r.add(0x41).readU8(), [0, 1, 2, 3].map(k => r.add(0x80 + 4 * k).readU32()), r.add(0x91).readU8()];
    });
  }

  send({ type: 'ready', module: exe.name, trace: BUILD });
}
