"""Offline check of the monsters' melee hits on the player against the client's own contact frame (PORTING-POE2.md,
"Monster hits on the client's contact frame"): before (the 0x1cd as the server sent it, applied at once) and after
(Game_POE2_MONSTER_HIT_SYNC: the plain melee timed by its Melee clip, its hit queued two server frames before the contact
or the sweep reaching the player, its life update at the server's strike).

    python scripts/re/poe2/monster_hit_sync_check.py <hit-timing.log> [--clips data/poe2/animation-clips.json]
        [--varieties data/poe2/monster-varieties.json]

<hit-timing.log> is the --log of scripts/re/frida/poe2-hit-timing.js (with poe2-pool-observe.js or alone). Per monster
action that names the player (a 0x1c8 of a monster, then a 0x1cd from it to the player with that action's sequence):
  - start lag: when the clip really began after the client read the 0x1c8 (a fired event's time since the read minus its
    clip time); the client walks a monster it finds out of range first (StartAction leaves it not current and asks
    Animation row 4, Run);
  - contact: the clip's "contact" event (ms after the read), the moment a queued hit waits for (0x141a487a0 ->
    0x14197d780); for a clip without one, its sweep reaching the player (the Melee class plays the target's queued hit
    there: 0x141a16550 -> 0x141a162a0 -> 0x14197d6b0). The sweep fires no event, so its moment is the server's model
    (Circle / Cone Left or Right without offsets, the player straight ahead: Poe2AnimationClock.SweepProgress) placed on
    the client's clock by the clip's melee_trail event (fired time minus its clip time);
  - before: our hit's read minus that contact (positive: the flinch played after the strike);
  - after: a queued hit sent two frames before the server's contact (the Melee entry Select(sequence) picks, its contact
    at the clip's rate) plays at the client's contact when it arrives no later, else at the action's end (the clip's
    length): after = 0 or (length - contact).
  - life: when the player's life update is read against that moment, for the swings the client started at once: sent
    with the queued hit (the first queued version), in the server frame of the strike, and one frame before it
    (Game_POE2_MONSTER_HIT_DAMAGE_AT_STRIKE, InstanceSessionPoe2.DeferredDamageLeadSeconds); negative = the life dropped
    before the strike.
"""
import argparse
import json
import math
import statistics
import sys
from collections import defaultdict

FRAME_MS = 33
LEAD_FRAMES = 2      # InstanceSessionPoe2.QueuedHitLeadSeconds
DAMAGE_LEAD_FRAMES = 1   # InstanceSessionPoe2.DeferredDamageLeadSeconds
M = 0xffffffff
MAT1, MAT2, TMAT = 0x8f7011ee, 0xfc78ff1f, 0x3793fdff


class Generator:
    """The client's animation-choice generator (Poe2AnimationClock.Random: 0x1421b71f0, 0x1404eeb30, 0x1404eec00)."""

    def __init__(self, seed):
        st = [seed & M, MAT1, MAT2, TMAT]
        for i in range(1, 8):
            p = st[(i - 1) & 3]
            st[i & 3] ^= (i + 0x6c078965 * (p ^ (p >> 30))) & M
        self.s = st
        for _ in range(8):
            self.next()

    def next(self):
        s0, s1, s2, s3 = self.s
        x = (s0 & 0x7fffffff) ^ s1 ^ s2
        y = (s3 ^ (s3 << 1)) & M
        z = (x ^ (x >> 1) ^ y) & M
        odd = z & 1
        self.s = [s1, s2 ^ (MAT1 if odd else 0), (y ^ (z << 10) ^ (MAT2 if odd else 0)) & M, z]

    def word(self):
        self.next()
        s0, _, s2, s3 = self.s
        t = (s0 + (s2 >> 8)) & M
        return s3 ^ t ^ (TMAT if t & 1 else 0)

    def uniform(self, bound):
        if bound <= 1:
            return 0
        q, r = M // bound, M % bound
        while True:
            v = self.word()
            if v // bound < q or r == bound - 1:
                return v % bound


def select(seed, weights):
    """Poe2AnimationClock.Select: the reservoir over the pool's weights."""
    rnd, total, chosen = Generator(seed), 0, -1
    for i, w in enumerate(weights):
        if w <= 0:
            continue
        total = (total + w) & M
        if (rnd.word() if total == 0 else rnd.uniform(total)) < w:
            chosen = i
    return chosen


def read_log(path):
    rows = []
    for line in open(path, encoding='utf8'):
        try:
            p = json.loads(line).get('payload')
        except (ValueError, AttributeError):
            continue
        if p and 't' in p:
            rows.append(p)
    rows.sort(key=lambda p: p['t'])
    return rows


def sweep_ms(clip):
    """The clip time (ms) a Circle or Cone pattern swinging Left or Right reaches a target straight ahead (no offsets),
    the earliest of the clip's patterns (Poe2AnimationClock.SweepProgress, FractionAt); None for any other pattern."""
    best = None
    for p in clip.get('patterns') or []:
        if p['shape'] not in ('Circle', 'Cone') or p['direction'] not in ('Left', 'Right') or p['angle'] <= 0:
            return None
        if any(p['offset']) or any(p['localOffset']) or p['shape'] == 'Cone' and p.get('width'):
            return None
        h = p['angle'] / 2
        start = (h - p['rotation']) if p['direction'] == 'Left' else (p['rotation'] + h)
        progress = (start % (2 * math.pi)) / p['angle']
        if progress > 1:
            continue
        keys = p['keys']
        frac = None
        if progress <= keys[0][1]:
            frac = keys[0][0]
        for k in range(1, len(keys)):
            t0, p0, t1, p1 = keys[k - 1][0], keys[k - 1][1], keys[k][0], keys[k][1]
            if frac is None and progress <= p1:
                frac = t0 + (progress - p0) / (p1 - p0) * (t1 - t0) if p1 > p0 else t1
        if frac is not None:
            best = min(best, frac) if best is not None else frac
    return round(best * clip['length']) if best is not None else None


def model_contact(clips, variety_id, effect, key_of, seq, sweeps=False):
    """The server's contact (ms) and the clip's length for the swing, or None when the clock cannot time it by an event
    (with `sweeps`, also by a sweep: the third value is "contact" or "sweep", plus the clip)."""
    v = clips['varieties'].get(variety_id)
    if not v or not v.get('usesAnimationLength'):
        return None
    key = key_of(v, effect)
    pool = (v['acts'].get(key) or {}).get('pool') if key else None
    if not pool or any(e.get('speed') or e.get('other') or e.get('variation') for e in pool):
        return None
    rig = clips['rigs'].get(v['aos'][0], {}).get('clips', {})
    entry = pool[select(seq, [round(e.get('weight', 1)) for e in pool])]
    clip = rig.get(entry['clip']) or {}
    contact = (clip.get('events') or {}).get('contact')
    if not sweeps:
        return (contact[0], clip['length']) if contact else None
    if contact:
        return contact[0], clip['length'], 'contact', clip
    swept = sweep_ms(clip)
    return (swept, clip['length'], 'sweep', clip) if swept is not None else None


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    ap.add_argument('log')
    ap.add_argument('--clips', default='data/poe2/animation-clips.json')
    ap.add_argument('--varieties', default='data/poe2/monster-varieties.json')
    a = ap.parse_args(argv)
    clips = json.load(open(a.clips, encoding='utf8'))
    varieties = {v['id']: v for v in json.load(open(a.varieties, encoding='utf8'))}
    rows = read_log(a.log)
    player = 4096
    acts, types = {}, {}
    for p in rows:
        k, o = p['k'], p.get('obj')
        if o is None or o == player:
            continue
        if k == 'net_action':
            acts[(o, p['seq'])] = {'net': p['t'], 'skill': p['skill']}
        elif k == 'start':
            if p.get('type'):
                types[o] = p['type'].split('@')[0]
            act = acts.get((o, (p.get('action') or {}).get('seq')))
            if act is not None and 'current' not in act:
                act['current'] = p['current']
        elif k == 'event' and p.get('current'):
            act = acts.get((o, p['current'].get('seq')))
            if act is None:
                continue
            ms = (p['t'] - act['net']) / 1000
            if 'lag' not in act and p['clipTime'] > 0.05 and not p['name'].startswith('foot'):
                act['lag'] = ms - p['clipTime'] * 1000
            if p['name'] == 'contact' and 'contact' not in act:
                act['contact'], act['clip_ms'] = ms, round(p['clipTime'] * 1000)
            if p['name'] == 'melee_trail' and 'trail' not in act:
                act['trail'] = (ms, round(p['clipTime'] * 1000))
        elif k == 'net_hit' and p.get('target') == player:
            act = acts.get((p['msgObj'], p['seq']))
            if act is not None and 'hit' not in act:
                act['hit'] = (p['t'] - act['net']) / 1000

    def before_key(v, effect):            # the clips' skills map only (before: a melee without an Animation had none)
        return v.get('skills', {}).get(str(effect))

    def after_key(v, effect):             # InstanceSessionPoe2.AnimationKeyOf with DefaultMeleeKey
        return v.get('skills', {}).get(str(effect)) or 'Melee'

    by = defaultdict(lambda: {'before': [], 'after': [], 'lag': [], 'stuck': 0, 'n': 0, 'keyed_before': 0,
                              'life_hit': [], 'life_strike': [], 'life_lead': [], 'by': ''})
    for (o, seq), act in acts.items():
        if 'hit' not in act or o not in types:
            continue
        v = varieties.get(types[o])
        if not v or v.get('attackEffect') is None:
            continue
        m = model_contact(clips, types[o], v['attackEffect'], after_key, seq, sweeps=True)
        if m is None:
            continue
        contact, length, source, clip = m
        if source == 'contact':
            if 'contact' not in act or abs(contact - act['clip_ms']) > 2:   # not the plain melee's clip (a kit move or a throw)
                continue
        else:
            # The sweep's moment on the client's clock: its melee_trail fired at act['trail'][0] for clip time [1].
            if 'trail' not in act or act['trail'][1] != (clip.get('trail') or [None])[0]:
                continue
            act['contact'] = act['trail'][0] + contact - act['trail'][1]
        row = by[types[o].split('/')[-1]]
        row['by'] = source
        row['n'] += 1
        row['keyed_before'] += model_contact(clips, types[o], v['attackEffect'], before_key, seq) is not None
        row['before'].append(act['hit'] - act['contact'])
        row['lag'].append(act.get('lag', 0))
        # The queued hit leaves two frames before the server's contact frame and is read with the transit the 0x1c8
        # had, so it is read (relative to the 0x1c8's read) at that frame; it plays at the client's contact unless that
        # already fired.
        arrive = max(0, -(-contact // FRAME_MS) - LEAD_FRAMES) * FRAME_MS
        strike = -(-contact // FRAME_MS) * FRAME_MS
        if act.get('lag', 0) <= 50:       # started at once: a walked-in swing strikes later by its start lag
            row['life_hit'].append(arrive - act['contact'])
            row['life_strike'].append(strike - act['contact'])
            row['life_lead'].append(max(0, -(-contact // FRAME_MS) - DAMAGE_LEAD_FRAMES) * FRAME_MS - act['contact'])
        if arrive <= act['contact']:
            row['after'].append(0.0)
        else:
            row['stuck'] += 1
            row['after'].append(length - act['contact'])

    def q(v):
        if not v:
            return '-'
        s = sorted(v)
        return f"med {statistics.median(s):6.0f}  p90 {s[int(len(s) * 0.9)]:6.0f}  |max| {max(abs(x) for x in s):6.0f}"

    allb, alla, allh, alls = [], [], [], []
    print(f"{'variety':32s} {'by':7s} {'n':>4s} {'keyed before':>12s}  before (hit - contact, ms)              "
          f"after (queued)                          stuck  start lag > 50 ms")
    for name, r in sorted(by.items(), key=lambda kv: -kv[1]['n']):
        allb += r['before']
        alla += r['after']
        allh += r['life_hit']
        alls += r['life_strike']
        late = sum(1 for x in r['lag'] if x > 50)
        print(f"{name:32s} {r['by']:7s} {r['n']:4d} {r['keyed_before']:12d}  {q(r['before']):40s} {q(r['after']):40s} "
              f"{r['stuck']:5d}  {late}")
    print(f"{'ALL':32s} {'':7s} {len(allb):4d} {'':12s}  {q(allb):40s} {q(alla):40s}")
    print()
    print("life update read - the client's moment, swings started at once (a walked-in one strikes later by its start lag):")
    print(f"  with the queued hit (two frames ahead): {q(allh)}")
    print(f"  in the server's strike frame:           {q(alls)}")
    print(f"  one frame before it (the server now):   {q([x for r in by.values() for x in r['life_lead']])}")
    return 0


if __name__ == '__main__':
    sys.exit(main())
