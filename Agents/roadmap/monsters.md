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
  Emerge monsters (e.g. `HuhuGrubLarvaeEmerge.ot`, a Transitionable with `basic_action = "Emerge"`) are created
  unrendered and only appear on `on_start_Emerge`, which the server never sends, so larvae pop in when they attack.
  The server tracks stun and heavy stun (wave 63), but the client's stun bar messages are not mapped.
- **Start:** how a basic action (not a skill) is encoded in the monster's action start (`0x1c8`) and the Emerge
  action's id; the same path gives burrowing (the Devourer), spawn-in and death animations.
  Then the stun bar / heavy stun messages, and strongboxes with their monster waves (wave 68 leaves them out).
  The boss framework (bosses' health bar, arena lock, phases) is in progress as its own work.
- **Done when:** larvae rise from the ground near the player, bosses burrow and emerge, the stun bar fills, and
  strongboxes spawn their waves as in the official game.

## 4. Server design

- **Monster movement on the client's pathfinder:** monsters still use the fitted `WalkEstimator`.
  `ClientPathfinder` already paths them exactly as the client does.
  The decision loop now uses 50 ms game time and repaths no faster than 100 ms after a three-cell target change.
  Native response, turning, attack pacing and pause controls pass; official monster controller rules remain separate.
  The estimate walks at the client's rolled speed (the status's monster walk speed entry).
  Still missing are the client's monster controller (its own re-paths, frozen far monsters) and the 5–50 ms until the
  client applies an order ([07](../docs/protocol/07-latency-visibility-movement.md) §5, "Open").
