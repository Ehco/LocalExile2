# Roadmap: World, movement and the network

Part of the [Roadmap](../Roadmap.md); what already works in this area is in
[status/world.md](../status/world.md).
Items keep the Roadmap's priority groups, and are in rough priority order within each group.

## 1. Quality of life

### A server tick loop

- Continuous player recovery has its own 16 ms elapsed-game-time loop (regeneration, flasks and self RF);
  native ES regeneration, source removal and transfer/relog controls pass.
  Broader recovery and self RF visual verification remains separate.
  See Status and protocol/20-damage.md.
- Same-character concurrent/relog connections still need an explicit stat-publication owner and ordering contract.
  The closed/retired connection guard and its limits are in
  [character stat lifecycle](../docs/dev/character-stat-lifecycle.md).
- **Known:** `Program.TickRate` (30/s) only bounds attack times; hits use timers, the AI a 100 ms loop.
  Queue/lock/send timings and shared per-pass blocker indexes are implemented; there is no unified instance loop yet.
- **Done when:** one 30 Hz loop per instance drives movement estimates, AI and combat.

### Remaining client-message layouts

- **Known:** fixed 0x020a and 0x0059 messages retain every partial prefix using their primary client writers.
  Existing 0x0099 and chat-channel layouts remain unchanged.
- **Start:** establish each remaining unknown layout from its client writer before adding a fixed length.
  Do not infer a complete message size from a TCP read or attribute old disconnects without a trace.
- **Done when:** every supported client request remains framed across split and coalesced reads.

### PoE2: the client messages left (Steam build 26744644)

- **Known:** every C→S id of the live logs is named and framed (PORTING-POE2.md wave 87,
  [poe2-client-messages.md](../docs/poe2-client-messages.md)); Exit to Character Selection (`0x173`) closes the
  connection, not seen live.
- **Start:** whether Exit to Character Selection returns to the character list; read the leave message's report
  (`0x355`, about 868 bytes); `0x62` modes 2 and 3 with a controller.
  The passive tree's alternative Choose / Confirm are in [progression.md](progression.md).
  The Act 2 caravan's stop travel (C→S `0x143`, wave 90): what the client expects back (the server answers `0x2f1`
  at once; the real server likely plays the 5 s travel first).
  The quest reward window's pick (wave 102): assumed to be the shop's `0xa9` / `0xad`, as PoE1's; log what the client
  sends.
  The build planner's `0x2ef` (wave 101) and the death panel's other buttons (wave 107) are not handled.
- **Done when:** every message the client sends during play is framed and either answered or knowingly ignored.

### PoE2: hit latency, live check (Steam build 26744644)

- **Known:** the client plays the server's messages by frames, at the frame's start; the Gateway now ends frames as
  long as they last, around each answer and the player's due work ([poe2-hit-latency.md](../docs/poe2-hit-latency.md)).
- **Start:** a live session with `Game_POE2_TRACE=1`, the recorder and `poe2-hit-timing.js`, then
  `scripts/re/poe2/hit_latency.py` against the 2026-12-01 numbers; watch the monsters' deferred damage
  (`DeferredDamageLeadSeconds`) in beat frames shortened by an answer.
  Then the target audit (§5) on the current build, and attack projectiles in flight at their touch time instead of the
  beat's step.
- **Done when:** the live "after" is measured, and the server's hits are drawn with the client's own contact.

## 2. The world

### Every area's layout at seed 1

- **Known:** generated areas only exist in the client; `live.ps1 -Walkmaps` captures an area's walk map, area
  transitions and waypoint when the client generates it ([08](../docs/protocol/08-area-transitions.md) §7).
  About 30 areas are captured; waypoint travel to an uncaptured one (The Submerged Passage) puts the player outside
  the map ([16](../docs/protocol/16-waypoints.md) "Open").
- **Start:** a dev command that walks the WorldAreas list with `/goto` and waits for each capture.
- **Done when:** every act area has its seed-1 capture, and every waypoint area its waypoint in it.

### Server-side level generation

- **Known:** the port reproduces the client's generator for every recorded trace and logged load
  ([re/011](../docs/re/011-level-generation.md), [status/world.md](../status/world.md)).
  `/tour <file>` with `live.ps1 -Walkmaps` records new (area, seed) loads; `levelgen tourlist` writes the lists.
- **Start:** the supported areas get random seeds, and a 5-seed tour of them found 4 loads the port gets wrong
  (1_2_15 at `0x14211532d`, 1_2_14_2 at `0x142031e88`, [re/011](../docs/re/011-level-generation.md) §8 Random seeds)
  and 202 seeds it cannot generate (the Gateway plays a new instance at such a seed at a replacement seed it can,
  `ServerLevels.PlayableSeed`; fixing the generator errors gives those seeds back).
- **To be implemented with their leagues (out of scope for now):** the 202 areas whose level the client builds from
  data the server sends (`data/areas-unavailable.txt`). They come with each league's server side, not with the
  generator:
  - Delve (82): the mine cells and biomes (`Delve_*`); the client needs the server's cell data.
    An initial Delve_Main block, hub entrance and mine return gate now work with native generation and captured movement.
    The initial Crawler has attached wheels, engine idle and a torch; the hub's native equipment console is placed.
    Equipment purchases/upgrades have account/league persistence; the chart's route request is parsed.
    Remaining: validate/price selected routes against a persistent mine graph, route-bound Crawler movement with
    player-speed catch-up and waiting, darkness stacks/resistance, flare/dynamite use, encounters and rewards.
    Also finish shared sulphite migration, equipment cable visual tiers and other biome sections.
    This does not add Delve to the server level generator's supported areas.
  - Heist (80): the contract and blueprint areas; the layout comes from the heist plan.
  - Synthesis (24): the memories (`Synthesis_Main*`, `Synthesis_Single*`).
  - Incursion (10): the temples (`Incursion_Temple*`); the client needs the room hash of the opened and upgraded
    rooms ("Unknown Incursion Temple room hash").
  - Sanctum (4): the floors (`SanctumCellar`, `SanctumCrypt`, `SanctumNave`, `SanctumVaults`); the client rebuilds
    the floor graph from the rooms the server sends.
  - Deepwater (2): the 3.29 league's DeepwaterEncounter and DeepwaterEncounterVoyage, built from a biome grid the
    server sends; the only seed-1 traces the port does not match.
- For a daily labyrinth: port the rest of `0x1424e30f0` (connections, secrets) and send the layout message
  (`0x141ec7220`: seed, node, difficulty).
- **Done when:** any seed gets its layout without a capture.

### Area transitions without a walk-map run

- **Known:** every area gets its area transitions and destinations, but a generated area only has them once `live.ps1
  -Walkmaps` captured its layout for that seed ([08](../docs/protocol/08-area-transitions.md) §7). 11 atlas
  connections are unresolved, 41 are point-only, and four object types are sent as plain AreaTransition.
- **Start:** reproduce the client's level generator (the atlas already parses graphs, rooms and tiles), or ship
  captures for fixed seeds.
- **Done when:** a new seed gets its area transitions without Frida.

### PoE2: checkpoint travel and in-area transitions (Steam build 26744644)

- **Known:** PoE2 checkpoints light up and are saved per character; areas the server generates or captures have
  their exits (PORTING-POE2.md waves 19, 65).
  The current checkpoint (S→C `0x6b`) and the client's own travel (the area map: S→C wire `0x355`, `0x98` kind
  `0x2a`, C→S wire `0x356`; C→S `0x354` asks for the list) are decoded and built, as are Resurrect at the current one
  and Ogham Manor's stairs (paired by their rooms' `uniqueXN` tags) (wave 86), none seen live.
- **Start:** wave 86's "To check live" 1–3: the map's nodes, the pick's teleport, whether the official game lets the
  map travel from anywhere (the server requires standing at a lit checkpoint); the live check of `0x6b`
  (`Game_POE2_CHECKPOINT_CURRENT=1`); Ogham Manor's boss elevator (client scripts).
- **Done when:** a player travels between lit checkpoints and takes in-area stairs as in the official game.

### PoE2: level generation past Act 1 (Steam build 26744644)

- **Known:** `lg.ps1 poe2 census` runs the generator over the 436 WorldAreas rows with topologies; 417 generate
  (PORTING-POE2.md waves 88, 91, 100: edge priorities, quoted FileGroups, the EndgameMaps check, generator +0xb).
  Only Act 1's four captured areas are checked.
  The 88 later campaign areas are served behind `Game_POE2_LATER_ACTS=1` (wave 90), not seen live; G4_3_2 and P3_6
  still send the player to a town.
  The later towns' NPCs, vendors, varieties and packs are generated (wave 99, `*-later.json`); the caravan's 26
  ExitTransition objects are mapped to its connections, one exit to each destination at each ramp.
  Act 4's port places no exit (the World panel covers it).
- **Start:** a seed-1 trace of each act's first areas (`Game_POE2_TOUR`, then `lg.ps1 poe2 diff`), of `MapCrypt 1`
  and `P3_1 1` for the league rolls, of `G2_7 1` or `G3_12 1` for `MatchAllTileKeys`, of `G2_10_1 1` and `P3_5 1` for
  wave 100's priorities and FileGroups; the client's exit labels for multi-entrance rooms.
  The TerrainPlugins hooks (wave 100): ShipPlugin's `G4_ship` sub-area in the Act 4 areas, PairedRoomLayout +0x40
  (P3_5, MapAlpineRidge, MapKarst), Sanctum, Ultimatum, TreasureVault, IncursionTemple (it needs server state); where
  generator +0xd (the map_boss swap) becomes 1.
  The 19 areas that stop, among them G4_3_2 (no tile for `Ledges_8_01.arm` slot (5, 2); the client's tile store
  lookup needs reading) and P3_6 ("Could not fix heights", also three maps).
  The live check of the later NPCs (`Game_POE2_LATER_OBJECTS`, then `all`); which caravan ramp the real server opens
  and the exit index; the later acts' monster skill and emerge tables; the later towns' waypoint types (Act 3's
  `WaypointTimePresent`); Act 4's boat travel (its UI and message).
  Then `Game_POE2_LATER_ACTS` on by default.
- **Done when:** every campaign area generates, matches a capture, and is served.

### PoE2: the endgame and the Atlas panel (Steam build 26744644)

- **Known:** behind `Game_POE2_ENDGAME=1` the hub, a server-side Atlas (ours, not the client's generation), waystone
  runs, 6 portals and map completion are built and saved (PORTING-POE2.md wave 105), not seen live.
  The Atlas panel's C→S `0xa0`, `0x18d`, `0x2f0`, `0x35b` and `0x365` are decoded and not handled.
- **Start:** the S→C endgame state (nodes revealed and completed) and the device's activation message; the client's
  own Atlas generator (`MapCellBlock`) and mapping our nodes to its Locations; packs for endgame maps
  (`monster_varieties.py` from EndgameMaps' MonsterPacks); waystone mods in `mods.json` (domain 6) and on drops; deaths
  consuming portals; tablets and towers (EndgameMapTablets, EndgameMapAtlasTowers) and map content.
- **Done when:** the Atlas panel shows the character's progress and maps run from the device as in the official game.

## 3. Gameplay

### The game's start and resurrection

- **Known:** items, equipment, the skill bar, experience and passives are saved per character in `data/saves.db`
  ([saves](../docs/saves.md)) ([13](../docs/protocol/13-items.md) §7, [11](../docs/protocol/11-skills.md) §11,
  [15](../docs/protocol/15-progression.md)), and every login starts at the last town's spawn point
  ([09](../docs/protocol/09-area-change.md) §4).
  This follows the real game on purpose: the area and position a character was in are not saved, because the real
  client never logs anyone into them.
  New characters start on The Twilight Strand and log in there until they enter a town;
  the ground weapon, dying-exile/zombie skill-gem encounter and support chest are implemented and live-checked.
  Tutorial popup acknowledgements and force walls 1/2 remain open, and placements still need local captures.
  Hillock's death (quest a1q1) opens the gate into Lioneye's Watch ([12](../docs/protocol/12-quests.md) §6).
  The death screen's "Resurrect in Town" goes to the last town, with a loading screen, and is not offered before the
  character has one; "Resurrect at Checkpoint" goes next to the area's activated waypoint, else to the area's arrival
  point ([09](../docs/protocol/09-area-change.md) §7).
- **Done when** (low priority: the start and the gate work, these are visual): the Strand's gate plays its opening
  when Hillock dies, the force wall blocks the way while he lives and the Doorman opens the door
  ([12](../docs/protocol/12-quests.md) §6, "The gate's animation");
  "Resurrect at Checkpoint" goes to the last activated checkpoint of the area, with no loading screen.
  Waypoints are checkpoints, and the activated waypoint is done;
  the separate `Metadata/MiscellaneousObjects/Checkpoint` objects are not placed yet, so "last activated" across
  several checkpoints is open.
  Dying in a boss arena revives just outside the arena's door, even with a checkpoint activated;
  dying in a map revives in the hideout (hideouts exist, [21](../docs/protocol/21-hideouts.md); maps do not).
- **One-way entries:** the arrival next to the exit back needs an exit back.
  Lioneye's Watch from The Twilight Strand uses the town's named point `entrance1` (`AreaLayout.OneWayArrivals`,
  [08](../docs/protocol/08-area-transitions.md) §3): in the real game the player comes out on the town side of the
  gate.
  Other one-way links fall back to the area's spawn until their named entrance points are added.

## 4. Server design

- **Lockstep network mode:** the server would decide every position and the client play it back by server frames,
  which makes client and server identical by construction.
  Found so far: the frame protocol (S→C 0x2b6 / 0x2b5, already sent), the client's lockstep messages (0x018e, 0x018f,
  0x0192, 0x0195, 0x0196) and the target update 0x1ad.
  Still needed: the client's action sequence (0x1ad is ignored without it), every action through the lockstep messages
  (NPCs, stashes, transitions, items, skills), and stepping every object by the server's frames
  ([07](../docs/protocol/07-latency-visibility-movement.md) §6).
- **HNC packets from the client** (type 0xDD): what the server should do with them
  ([07](../docs/protocol/07-latency-visibility-movement.md)).
- **Server-side world simulation** (monsters, combat): no project for it yet; add one when it is needed.
- **Several players** in one instance: player presence, poses, life, departure and body blockers are published.
  Verify two authenticated connections together, then add party admission to private instances and shared combat.
  Trade between players and party invite / accept / leave work. Next: friend requests (C→S 0x80) and the friend list,
  and party Decline, kicks and disconnects ([28](../docs/protocol/28-player-trade.md) "Open").
  The native remote-player body and normal/unique monster clearance have single-client checks.
  See [status/world.md](../status/world.md) and [07](../docs/protocol/07-latency-visibility-movement.md).
