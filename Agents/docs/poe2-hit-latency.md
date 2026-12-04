# PoE2: where a hit's time goes (Steam build 26744644)

How long a player action takes from the client's message to the server's answer, to the server's hits and to what the
client draws, measured on the recorded live session of 2026-12-01 afternoon, and what the server did to make it
shorter. The numbers come from `scripts/re/poe2/hit_latency.py` (and `hit_timing_report.py`) on:

- `logs/gateway-session-1201-afternoon.log`: the Gateway with `Game_POE2_TRACE=1` (every C→S chunk, every `0x1c8` and
  `0x1cd` written, ms clock);
- `logs/combat-client-20261201b.log`: `scripts/re/frida/poe2-hit-timing.js` in the client (when the client applied each
  `0x1c8` and `0x1cd`, its action starts, animation events, hits);
- `logs/combat-20261201-141935/`: the combat recorder (`Game_POE2_MEASURE_DIR`): each release, impact and hit with the
  session time it was due and the host clock it ran at.

Run:

```bash
python scripts/re/poe2/hit_latency.py --gateway-log logs/gateway-session-1201-afternoon.log \
    --client-log logs/combat-client-20261201b.log --recorder logs/combat-20261201-141935
```

The session was the Witch casting Spark (462 cast attempts, 1,788 player inputs) in Clearfell and the Grelwood, the
server at `508abbd` (before the action queue, the projectile geometry and the cast-time records: §5).

## 1. The client plays the server's messages by frames

On localhost the client runs in lockstep: it plays the world only by the frames the server ends (PORTING-POE2.md, wave
11). How it does that, read from the client:

| What | Where |
|---|---|
| S→C `0x2f5` (wire `0x2f8`, class `0x143522758`, u8): the frame length. The intake calls the world's vtable `+0x178` = `0x140b2afc0` at once when the message is read: `mov [rcx+0x124], edx` | intake `0x1421439a0` (`0x142143a4a`) |
| S→C `0x2f4` (wire `0x2f7`, class `0x14351ca00`, no body): a frame end. In lockstep (world `+0x669`, the network mode, and `+0x892`) the intake puts a separator after the world messages read so far (vector world `+0x6d8`) and queues a frame with the world's `+0x124` of that moment (`0x14181a300`: deque `+0x6b0`, count `+0x6d0`) | `0x142143a61`–`0x142143ac0` |
| Each client update (`0x14213fac0`, lockstep branch from `0x14213fb1a`) adds its time × the catch-up speed `+0x69c` to the accumulator `+0x698`; the speed is 1.01 one frame behind, 1.5 from 2, 2 from 30, 5 from 60 (`0x14213fbf2`–`0x14213fc43`), back to 1 once the queue empties | `0x14213fb55`–`0x14213fc5a`, `0x14213fde4` |
| It runs every queued frame the accumulator covers, each by its own length: world vtable `+0x3c0` (thunk `0x14213e320`) → `0x14213fec0`, which pops the frame (`0x142140091`), applies the frame's messages up to the separator (`0x1421400b4`, the world handler `0x142143b00`), then advances the objects by the frame's length | `0x14213fc70`–`0x14213fcf6` |
| After that the accumulator is capped at the next queued frame's length, or at `+0x124` when none is queued | `0x14213fd78`–`0x14213fdcf` |

So:

- a message waits on the client for its frame's end, and is applied at the frame's **start** (in world time), then the
  frame advances; an action read in a frame has already played that frame's length when it is first drawn;
- a client that has run out of frames keeps one frame length banked (the cap) and runs the next frame as soon as it
  arrives;
- every frame keeps the length that was current when its end was read, so frames can have any length from 1 to 255 ms.

The Gateway ended a frame every 33 ms (a `PeriodicTimer`, 1 ms system timer: the trace shows the beat's messages
31–34 ms apart), after the session's `Tick` for that beat.

## 2. Measured: where the time went (before)

**Server → client** (Gateway write to the client applying it; `hit_latency.py` §1):

| Message | Sent | n | median | p10 | p90 | max |
|---|---|---|---|---|---|---|
| player `0x1c8` | answer to the use (mid-frame) | 327 | **24 ms** | 9 | 38 | 60 |
| player `0x1c8` | on the beat (a held repeat, a waiting use) | 279 | 7 ms | 3 | 13 | 41 |
| monster `0x1c8` | on the beat | 850 | 7 ms | 4 | 13 | 54 |
| player `0x1cd` (hits) | on the beat | 828 | 7 ms | 4 | 13 | 37 |
| monster `0x1cd` | on the beat | 383 | 7 ms | 4 | 14 | 31 |

The 7 ms of a message sent just before a frame end is the client's own wait for its next update; an answer sent
mid-frame waited for the next beat first: for the 181 player answers whose next beat is in the trace, that wait was a
median **17 ms** (p10 4, p90 29, max 34), all of the difference.

**The server's timed work** (the recorder's due session time against its host clock; `hit_latency.py` §3). The session
worked a cast's release, its projectiles' hits and the damage over time in `Tick`, so each ran at the first beat after
its time:

| Work | n | median late | p10 | p90 | max |
|---|---|---|---|---|---|
| Spark release | 272 + 117 | 17.3 / 15.8 ms | 3.8 / 2.5 | 30.2 / 29.6 | 40.8 / 31.7 |
| spell impact | 612 + 230 | 16.9 / 16.8 ms | 3.8 / 3.3 | 29.7 / 31.0 | 33.0 / 61.1 |
| hit on a monster | 703 + 265 | 15.7 / 15.0 ms | 1.1 / 0.1 | 29.6 / 30.1 | 33.0 / 61.1 |
| damage over time tick | 541 | 16.0 ms | 3.1 | 29.2 | 32.8 |
| monster action (decided on the beat) | 166 + 37 | 0.1 ms | 0.1 / 0.0 | 2.2 / 0.4 | 18.8 / 11.6 |

(G1_4 / G1_2 encounters.) The 61 ms are beats that ran late (the Gateway busy).

**Server processing of the use itself** is not a cost: 325 of the 416 `0x1a5` were answered in the millisecond they were
read. 78 got their first `0x1c8` later (median 284 ms): 68 of them are a hold's continuations (no press flag `0x0400`),
which the server answers with the hold's next cast at the end of the one in progress. 13 got none before the next use.

**What the player saw.** Put together, for a use sent at phase `p` of the beat (0–33 ms after the last frame end):

- the cast became visible `33 − p` + 7 ms after the use was read (24 ms median), already `33 ms` into its clip (it is
  applied at its frame's start and the frame is played at once): the first 33 ms of every cast were never drawn;
- its contact (the clip's release) was drawn with the beat whose frame holds it, `p` ms earlier than the server's
  release time;
- the server's release and hits ran at the first beat after their time (`L`, 0–33 ms) and were drawn with that beat.

So the damage of a hit was drawn with the visible contact or one beat (33 ms) after it, depending on the two phases
(about half of the hits for a uniform phase), and every hit was drawn on the 33 ms beat, whatever its own time.
Both are server-side.

## 3. What the server does now

Both are behind `Game_POE2_PRECISE_FRAMES` (on; `0` brings back the fixed 33 ms beat and everything with it).

- **Frames as long as they last** (`Poe2FrameClock`, Core). Each frame end carries the whole milliseconds since the last
  (a `0x2f5` before the `0x2f4` when that differs from the client's `+0x124`); the lengths add up to the real time, so
  the client's world keeps the server's clock. After a frame shorter than the beat a `0x2f5` 33 goes back, so a client
  waiting for frames banks a whole beat again (the cap) and runs the next one on arrival.
- **Answers in a frame of their own, at once** (`Poe2FrameClock.Flush`, the Gateway's read loop). When a client
  message has answers, the frame in progress ends 1 ms short of now, the answers follow, then a 1 ms frame end: the
  client reads them on arrival and applies them 1 ms before the server's time, instead of at the next beat and at the
  last frame end. The beat's own tick still runs every 33 ms.
- **The player's timed work at its time** (`InstanceSessionPoe2.PlayerDueAt` / `DueTick`, `Game_POE2_PLAYER_DUE`, on).
  The frame loop wakes at the next beat or at the player's next due work, whichever is first, runs that work alone
  and sends it framed as above. The player's work: what a use and the player's ticks schedule (their scheduled
  entries are marked, and what those schedule in turn), the pending melee, bolt, skill and area hits, attack projectiles
  not released yet, the held skill's next action at the end of the last one, and a waiting use at each moment the
  client's queue rule (`0x141e4e340`, InstanceSessionPoe2.ActionQueue.cs) can change its answer. The monsters' work
  stays on the beat: their queued hits and deferred damage are timed against the beat's frames
  (InstanceSessionPoe2.AnimationClock.cs, `QueuedHitLeadSeconds`; .Monsters.cs, `DeferredDamageLeadSeconds`).
- The Gateway now writes a frame's messages and its end in one write (`SendBatch`), built under the send gate so the
  frame lengths are worked out in wire order.

## 4. After (replayed on the same session)

- **The player's `0x1c8` answers**: each answer's logged transit less its own wait for the beat (`hit_latency.py` §2):
  median **25 → 7 ms** (mean 24.8 → 8.3, p90 38 → 13); what is left is the client's update wait.
- **The cast's start**: drawn at its first millisecond rather than 33 ms in.
- **The player's timed work**: run at its time (the 1 ms timer: `timeBeginPeriod(1)` at the Gateway's start) instead of
  a median 15–17 ms (up to 33) late, and read by the client on arrival; a release and its hits are in the frame that
  ends at their time, so the damage is drawn with the client's own contact.
- Not measured live yet (the client was not run for this change): the logs above are the "before"; a new
  `poe2-hit-timing.js` session with `Game_POE2_TRACE=1` and the recorder gives the "after" with the same script.

## 5. Targets: did the server hit what the client clicked

Spark casts at a monster (`cast_attempt` with a target; `hit_latency.py` §4), on the session's build:

| Encounter | hit the clicked monster | hit others only | hit nothing | cut before the release |
|---|---|---|---|---|
| G1_4 | 137 | 57 | 4 | 24 |
| G1_2 | 61 | 17 | 2 | 3 |

On that build the server flew its own fan from its own estimate of the player and the monsters. Since then:

- the server takes the client's own cell of the targeted monster from the `0x1a5` (`1425a0b`,
  `Game_POE2_MONSTER_ANCHOR`; offline the aim went from a median 5.4 cells off to 0);
- Spark's sparks fly the client's wandering paths (`6bf268d`) and every player projectile starts, fans, steps and
  touches as the client's do (`08bec55`, `Game_POE2_PROJECTILE_GEOMETRY`);
- the melee walk-up and reach are the client's range test `0x141dd8ed0` → `0x141dd92e0` (`c370131`,
  `Game_POE2_PLAYER_CLIENT_REACH`);
- a use during an action waits or cuts as the client's queue `0x141e4e340` says (`6bf6131`, `Game_POE2_ACTION_QUEUE`),
  and now starts at the exact moment the queue would promote it (`DueTick`), not at the next beat.

What the frames add to the targeting: the player's walk (`0x64` echo) and a cast now start on the client at the server's
time instead of up to 33 ms earlier (§2), so the server's estimate of the player's cell at a release no longer lags the
client's by that much walking (37 cells/s: up to 1.2 cells). The audit must be run again on a session of the current
build; "hit others only" is expected for Spark (its sparks wander) and is not by itself a miss.

## 6. What is left

- A live session to measure the "after" (§4) and to watch the monsters' frames: a beat frame after an answer or due
  work is shorter than 33 ms, so a monster action started on that beat is applied later in world time than before by
  up to a beat; the queued hits are held for the client's contact and are not affected, the deferred damage
  (`DeferredDamageLeadSeconds`) may show up to a beat earlier or later than the strike in such frames.
- An attack projectile in flight (`ProjectilesTick`) is still stepped on the beat; its touch time is not worked out
  ahead as the spells' are.
- C→S `0x1b`'s lag frames (PoE1's world `+0xb98`; PoE2's `+0x6ac` holds the most frames behind,
  `0x14213fbec`) were not seen in the traces: the client's own view of its backlog is not logged.
