# Roadmap: Monsters

Part of the [Roadmap](../Roadmap.md); what already works in this area is in
[status/monsters.md](../status/monsters.md).
Items keep the Roadmap's priority groups, and are in rough priority order within each group.

## 2. The world

### Monsters: beyond `/spawn_mob`

- **Known:** spawning, levels, rarity, names, team, life, StateMachine / Transitionable types, walking, chasing and
  melee attacks all work ([10](../docs/protocol/10-chat-and-commands.md) §5, [11](../docs/protocol/11-skills.md) §6);
  areas are populated with their MonsterPacks and unique boss ([14](../docs/protocol/14-monster-packs.md));
  emerge monsters rise near the player ([10](../docs/protocol/10-chat-and-commands.md) §5).
  Inherited Life corpse/sinking flags and the source eligibility predicate are implemented for ordinary creation
  ([status](../status/monsters.md#partly-working)); integrated native evidence is scoped in
  [04](../docs/protocol/04-player-entity.md#44-life-0x141e6c2f0-55-bytes).
  Native TakeHit recovery stops locomotion and invalidates ordinary pending attacks for the same recovery interval.
  AI decisions now use 50 ms game-time steps with 100 ms bounded repaths and full-duration attack busy periods.
  Historical LocalExile controls verify chase response, turning, pacing and native pause; this port awaits a rerun.
  Automated cadence and lifecycle checks retain interruption and stage-completion guards.
- **Start:** the systems the 74 unsupported monster mods need (auras on allies, retaliation and on-death skills, ailments and
  curses on the player; [14](../docs/protocol/14-monster-packs.md) §5), stages of other bosses (`BossFights.cs` has Hillock's), pack
  `Grounds`, the 346 varieties with NPC / ControlZone / BlightTower … components (each needs its deserializer, schema.md).
  Emerge monsters: the official emerge distance and whether a pack rises together are unknown (the server's `.ais`
  files); types whose Transitionable lists more states (SpiderBoss: 3) are still created risen.
  Corpse consumers still need authoritative final-death registration, identity and one-use reservation/consumption.
  Preserve zero-Life, type, spectre and owned restrictions; dead snapshots also need Actor's conditional death bytes.
  Check every new component with `scripts/re/frida/check-components.js`.
- **Done when:** monsters in areas match the official game's (mods, rarity bonuses, emerge, boss bar).

### PoE2: monster actions, stun and strongboxes (Steam build 26744644)

- **Known:** PoE2 monsters spawn, chase, attack, hit and die; magic, rare and unique rarity follow WorldAreas
  (PORTING-POE2.md waves 23, 45, 49, 66).
  A basic action is `0x1c8` with skill id `HASH16 & 0x3fff` (statically; waves 80, 89): emerge monsters rise and
  bosses play their stances behind `Game_POE2_BOSS_BASIC_ACTIONS=1`, none seen live.
  Stun follows the game data and the actor animation `0x1fc` is decoded (wave 82, behind `Game_POE2_STUN=1`).
  The stun bar fills from `0x1cd`'s four build-up bytes, with freeze and electrocute (wave 92, behind
  `Game_POE2_STUN_BAR=1`); monster hits on the player carry their variety's types and ailments (wave 92); regular
  monsters use their whole skill set (wave 96, behind `Game_POE2_MONSTER_SKILLS=1`); monster mods act, auras, grounds
  and the glow behind `Game_POE2_MONSTER_MODS=1` (wave 98).
  None of these is seen live.
- **Start:** the live checks of waves 80, 82, 89, 92, 96 and 98 (does the client accept the basic action ids, a
  regular monster's full Actor skill list, the build-up bytes, the glow buff?).
  "Primed for stun": the client primes at 10 / 30 / 40 / 50 % build-up for normal / magic / rare / unique
  (`0x141e5829c`, wave 92), the code at poe2db's 40 / 50 / 60 / 70 % (`StunPoe2.PrimedShare`); settle it live.
  Freeze and electrocute from attacks (attack damage is not split by type yet), pin (byte 3 is never sent), the
  player's own poise bytes on monster hits.
  Monster Power per variety (poe2db: 0.5 to 3; wave 95 uses 1, which sets the flask charges per kill).
  The action end S→C `0x1ca` (its layout), so an emerge or stance ends cleanly.
  Bosses burrowing and emerging through the framework (the Devourer's Emerge3 / Submerge).
  The boss body moves still not followed (Agents/docs/poe2-act1-bosses.md, "Body moves"): ShieldCharge and TableCharge
  (the Miller's, the Crowbell's and Geonor's charges), MinotaurBurrow, the clips' MoveEvents (empty actions that move:
  the King's dodges, Candlemass's leap), Geonor's wolf shapeshift (the Transform action, MonsterShapeShift Id 7).
  Boss hits on the player with each move's own damage type and ailments (wave 92 uses the variety's; wave 89 records
  them in the audit's `--json`), and the ground damage over time of the vomit and breath moves; the six `UNSURE` moves
  of `boss_skill_audit.py`; PoB floors the monster damage table before the multiplier, we do not.
  Regular monster skills: multi-projectile spreads and lasers (circles today; the Geometry-class cones, lines and rings
  take their rows' shapes, PORTING-POE2.md "GeometryAttack and GeometrySpell: the record and the shape"), curses on the
  player, the Vile Hag's revive, the ranged larva's `multistage` 2 (mobile after emerging?).
  Geometry skills, after regenerating bosses.json and monster-skills.json: see live that the client now draws each
  slam's own row (`Game_POE2_GEOMETRY_SKILL_STATS`) and that the hits match it (`Game_POE2_GEOMETRY_HITS`); the timer
  that advances an expansion's bands (functor `0x143403d48`), the contact locator of origins 3 / 10 (the caster's cell
  today), GeometryAttack shape 5 (four rows) and the monster's own area mods in the area factor remain.
  Monster mods: monster energy shield, the enemy auras and the other daemon mods (beacons, volatile plants, mana
  siphon, healing nova …), the grounds' client build-up art.
  Monster hit timing gaps (`monster_hit_timing_audit.py`, PORTING-POE2.md "Animation keys the ACT lacks"): which part of
  an ACT `then` chain a swing plays (91 Act 1-3 moves; the statement parser's `then` at `0x14293864f` is the start);
  whether an .ao view inherits its source's AnimationController events (the skeleton casters' spellcast views);
  the charges' own rows (ShieldCharge / TableCharge: the travel, then ChargeEnd's contact) and the curses' start
  when their `+0x480` is clear; the Forward Circle and Cone, lateral Rectangle and Crescent sweeps (21 melees).
  The monsters' per-object speed roll (MonsterVarieties `_75`..`_76`, ±5 % for most; `0x141e4cbe3`, applied to the
  walk by `0x141da1540`): port it to the PoE2 walk once the key's type word is confirmed (Frida on `0x1418994c0`).
  Strongboxes with their monster waves (wave 68 leaves them out).
- **Done when:** bosses burrow and emerge, the stun bar fills, boss hits carry their ailments, monsters use their
  skills and mods, and strongboxes spawn their waves as in the official game.

## 4. Server design

- **Monster movement on the client's pathfinder:** monsters still use the fitted `WalkEstimator`.
  `ClientPathfinder` already paths them exactly as the client does.
  The decision loop now uses 50 ms game time and repaths no faster than 100 ms after a three-cell target change.
  Native response, turning, attack pacing and pause controls pass; official monster controller rules remain separate.
  The estimate walks at the client's rolled speed (the status's monster walk speed entry).
  Still missing are the client's monster controller (its own re-paths, frozen far monsters) and the 5–50 ms until the
  client applies an order ([07](../docs/protocol/07-latency-visibility-movement.md) §5, "Open").
- **PoE2 monster position sync** (PORTING-POE2.md wave 85): a drift bound, a resync and body-edge reach are written
  and off by default.
  Measure them live (`track_monsters.py`, body reach and resync), then turn on what helps.
  Find why the client draws monsters overlapping although its code makes a `blocking` monster (Monster.ot) a body to
  every other (PORTING-POE2.md, "Monster bodies on the client", *Open*); then decide `Game_POE2_MONSTER_BODIES`
  (off) on a fresh `track_monsters.py` record of a pack.
  Knockback is not sent yet.
  Check the walk on the client's paths live (`Game_POE2_MONSTER_CLIENT_PATH`, on): `scripts/re/frida/poe2-move-path.js`
  logs every client path, stop and re-path per monster, to compare with the server's `path` trace lines; settle with it
  the layer and the Pathfinding bytes taken as 0, and that a monster's attack-distance stats are its MonsterVarieties
  distances.
