# Status: World, movement and the network

Part of [Status](../Status.md); what to build next in this area is in
[roadmap/world.md](../roadmap/world.md).

## Works (verified with the real client)

- Instance connection: opening, encryption switch (0x11), framing, dispatcher.
  Code: `GameServer.Gateway`, `GameServer.Core/Protocol/Instance`.
  Docs: [02](../docs/protocol/02-instance-connection.md).
- Entering Lioneye's Watch: area (0x1d), local player id, world activation, HUD.
  Code: Gateway.
  Docs: [03](../docs/protocol/03-area-and-world.md).
- Player object (0x2b9) with its component blob; the character's name and class model.
  Code: `InstanceEntities.cs`.
  Docs: [04](../docs/protocol/04-player-entity.md).
- Inventories and passive slots the UI needs (empty).
  Code: Gateway.
  Docs: [05](../docs/protocol/05-inventories-and-ui.md).
- Latency acks (0x1b/0x1c) and the HNC side channel, answered from the read loop ahead of other handlers, the client's
  stale tick queue cleared on each connection (server delay 0xFFFF, so F1 NETWORK reads 0 and spikes only on overdue
  ticks; ticks or handlers over 50 ms are logged), visibility (wake zone), click-to-move. A full skill-list rebuild,
  which holds the send gate, takes 5–10 ms for a 10-gem character (180–270 ms before 2026-10-29).
  Code: Gateway, `Hnc.cs`, `ClientInbox.cs`.
  Docs: [07](../docs/protocol/07-latency-visibility-movement.md).
- The player's walk on the server is the client's own pathfinder and stepping, ported 1:1 (A* with the player's
  ellipse limit, waypoint pruning, Bresenham steps at the client's step time, NPCs and stashes as blockers): on a
  recorded session every one of 424 client paths matched, and the reported cell is exact or within one step (client
  frame timing).
  Walk-ups to NPCs, stashes, waypoints and area transitions use the client's range (object size + 3);
  clicks are timed by their socket read; monster paths port 1:1 too (1,235 of 1,235, 100 expansions + coarse pass).
  Code: `GameServer.Core/World/ClientPathfinder.cs`, `PlayerWalk.cs`.
  Docs: [07](../docs/protocol/07-latency-visibility-movement.md) §5.
- Server frames (S→C 0x2b6 frame length, 0x2b5 frame end every 33 ms): what a lockstep client's world runs on;
  ignored by a predictive client.
  Code: Gateway (`RunServerFrames`).
  Docs: [07](../docs/protocol/07-latency-visibility-movement.md) §6.
- Area transitions in every area, with their destinations, models (the arch highlighted on hover), rotation and
  height: fixed layouts from the atlas, generated layouts from the walk-map recorder's capture;
  verified town ↔ The Coast ↔ The Tidal Island and The Coast ↔ The Mud Flats; area change through them;
  Ctrl+click opens the Instance Manager (list, join, create); `/goto <area>`.
  Old-area stat and recovery writers retire before their socket closes and cannot replace current equipment qualification.
  Native requirement removal/restoration, four town/Coast transfers, spell payment, ES recovery and relog controls pass.
  Code: Gateway (`AreaTransitionCatalog.cs`), `scripts/walkmaps`, `scripts/re/atlas`, Auth's instance registry.
  Docs: [08](../docs/protocol/08-area-transitions.md), [09](../docs/protocol/09-area-change.md).
- Arrival points: entering through an exit (or `/goto`) puts the player next to the exit back;
  The Twilight Strand → Lioneye's Watch arrives at the town's `entrance1`;
  Resurrect at Checkpoint revives there, or next to the area's waypoint once the character has activated it.
  `/tp` (dev) teleports the player to a cell or next to a named monster, NPC, transition, waypoint or captured object.
  Code: `AreaLayout.Arrival`, `TeleportTargets.cs`, Gateway.
  Docs: [09](../docs/protocol/09-area-change.md) §4.
- Instances: one per town (all 12 act towns from WorldAreas `IsTown`);
  other areas get private instances that live 6 minutes once empty.
  Code: `InstanceRegistry.cs`, `WorldAreaTowns.cs`.
  Docs: [09](../docs/protocol/09-area-change.md).
- Walk maps and area transitions captured from the client on first visit (optional, `live.ps1 -Walkmaps`: without
  it nothing is recorded); the Gateway uses them for the areas it does not generate itself.
  Code: `scripts/walkmaps`, `live.ps1 -Walkmaps`.
  Docs: [GettingStarted](../GettingStarted.md) step 9, [08](../docs/protocol/08-area-transitions.md) §7.
- Waypoints: the Waypoint object where the area's layout is captured (Lioneye's Watch built in), activated on entry
  (towns), within 25 cells or on click (the client plays the activation), saved per character;
  clicking opens the World panel in travel mode (S→C 0x7b), its pins and connection lines show from the character's
  visited areas and activated waypoints (S→C 0x4c, quest flags in the Player component via 0x2ba), and picking a pin
  (C→S 0x4d, Ctrl → instance chooser) takes the player next to the destination's waypoint; `/waypoints [all | reset]`.
  Code: `InstanceWaypoints.cs`, `WaypointCatalog.cs`, `AreaVisitFlags.cs`, Gateway.
  Docs: [16](../docs/protocol/16-waypoints.md).
- Pause: the Escape menu outside towns and hideouts pauses the area (C→S 0x1d4 → S→C 0x1d3): the Gateway's clock
  stops, monsters neither move nor swing, regeneration and flasks wait, and the client pauses its world;
  closing the menu resumes.
  Code: `InstancePause.cs`, Gateway (`SetPaused`).
  Docs: [22](../docs/protocol/22-pause.md).

- Instance framing retains split 0x020a and 0x0059 messages at their primary-writer lengths of 3 and 16 bytes.
  Every-split and coalesced tick/chat regressions pass; integrated native transfers preserve subsequent commands.
  Unknown message layouts and existing 0x0099 handling remain unchanged.
  Docs: [instance framing](../docs/protocol/02-instance-connection.md#fixed-message-boundaries-across-tcp-reads).
- PoE2 (Steam build 26744644): the server's port of the client's level generator rebuilds the camp, Clearfell, the
  Mud Burrow and the Grelwood at seed 1 tile for tile, with the same tile hash, walk grid and objects as the live
  client's traces and captures; exits set into cliffs are taken from the nearest walkable cell.
  The generation recorder (`poe2_walkmap.py` with `poe2-gentrace.js`) traced them live.
  On 1.0 (build 27491293), with its rewritten world-map step, the camp, Clearfell and the Grelwood at seed 1 have the
  client's tile hash (compared offline with the client's log).
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) waves 65, 79 and Agents/docs/re/011-level-generation.md.

## Partly working

- League isolation is enforced by full league for towns and instance selection.
  SSF wilderness instances and Gateway ground-item state additionally belong to the stable character ID.
  Another character, including one reusing a deleted name, cannot inherit or join that state.
  Automated league/SSF instance checks pass.
  Shared peer presence preserves SSF town visibility while mutable world state remains private.
  Multi-client world joining and pickup boundaries remain covered by automated checks.
  See [league modes](../docs/game/league-modes.md).
- **Predictive actor collision.** Player paths include living monsters and published players in the same instance.
  Monster paths use their `MonsterVarieties.ObjectSize` clearance and avoid other living bodies, including friendlies.
  A 50 ms correction loop sweeps monster movement and separates overlaps in the server's estimate only (no packets:
  the client paths around bodies itself); death releases the occupied space and the corpse stays in the area.
  Chasers spread around the player on rings (`MonsterSurround`); the AI decides every 100 ms.
  Automated regressions cover direct chases for negative footprints and player-body clearance for new and reused slots.
  Further automated checks cover short attack reach, stationary-blocked slots, bounded crowd escape and queued
  channel/Rage refreshes.
  Combined regressions cover silent channel updates, removed gems and projectile contacts before crowd movement.
  AI and correction passes share indexed body snapshots; surround reservations use spatial queries and cached rings.
  Queue age, send/wire/socket timings and hot combat-lock timings are measured independently of tick latency.
  The extended crowd changes still need a real-client check.
  A player boxed in by estimated bodies follows the client through them instead of being pulled back.
  Native-client checks cover a normal zombie, unique Hillock and an injected remote player object.
  Two authenticated clients in the same instance still need an end-to-end check.
  Remote player creation, movement, life and departure are replicated; party formation and shared combat remain open.
  Code: `LivingCollision.cs`, `ClientState.LivingCollision.cs`, `Program.LivingCollision.cs`, `InstancePlayers.cs`.
  Docs: [07](../docs/protocol/07-latency-visibility-movement.md).
- **Spawn points.** Logins, Resurrect in Town and one-way entries other than The Twilight Strand → Lioneye's Watch use
  the area's spawn: the town's fixed point, or the walkable cell farthest from any edge in a generated area.
- **Area seeds.** A new instance of an area the Gateway generates itself gets a random seed (`Game_RANDOM_SEEDS=0`
  pins it to 1); towns, hideouts and the areas still read from captures use seed 1. A seed the port cannot generate
  (2 of 21 for The Coast, 5 of 21 for 1_2_12) is played at the first of 8 replacements derived from it that the port
  generates (`ServerLevels.PlayableSeed`, sent in 0x1d): before, such a map had no walk grid, area transitions or
  waypoint.
- **Level generator port.** `GameServer.Data/Terrain/Generation` reproduces the client's level generator: the tile
  grid, the walkability and projectile grids, the doodads, every cell's ground height (`CellHeights.cs`) and the area
  transitions and waypoints (`AreaObjects.cs`: the tiles' objects, and a room's `Waypoint` line where no tile places
  one, as The Ledge's `waypoint.arm`).
  1669 of the 1671 seed-1 traces match the client in tile hash, both grids, every random draw the port makes and every doodad,
  and 2884 of the 2886 loads the 3.29.3 client logged match by tile hash (`scripts/re/levelgen/gate.ps1`); of the 118
  loads the client itself failed to generate, the port fails 112 the same way (115 expected once the gate reruns:
  the Sanctum Cellar, Nave and Vaults now fail as the client does). The 34 areas the client cannot
  generate at seed 1 (and that need no server data) were toured at random seeds the port generates: all 73 loads match.
  An unattended tour of every WorldAreas row with a topology (2026-10-27, `scripts/re/levelgen/tourloop.py`, which
  restarts and logs in the client by itself) left 234 of the 1932 rows with no client-side level to match: 17 without a
  topology, 202 that need data from the server (Incursion temples, Delve cells and biomes, Heist contracts, Synthesis
  memories, the Sanctum floors, the Deepwater biome grid; they come with each league's server side, see the
  [roadmap](../roadmap/world.md)), and 15 the client cannot generate at any seed tried (the
  list is written to data/areas-unavailable.txt). The port matches a load of every other row.
  A tour of 3 random seeds per matching area: all 519 match. Every traced load at another seed of that tour (1215,
  `lg.ps1 loads`) matches in draws, grids, doodads, heights and transitions too, the last one (a shrine's ground,
  2_6_2) since 2026-10-29. A 5-seed tour of every supported area, stopped after 475 stops (101 areas): 469 match in
  every layer and in the rooms' monster points; 4 do not (1_2_15 at 3 seeds, 1_2_14_2 at 1), and the port cannot
  generate 202 of the 7700 seeds (re/011 §8).
  Every load with a height capture matches cell for cell, and every one of the 186 with a transitions capture
  matches exactly (186 expected once the gate reruns: one capture was cut short by the recorder, now repaired).
  Act 5's crater effects in The Slave Pens (`GlowyFX`, `SlavePensIntroGround`: `server_only` types the client draws
  only when the server creates them) are sent at their end state (Transitionable 3); the client draws them
  (2026-10-29, seed 1).
  The Gateway generates the supported areas itself (`ServerLevels.cs`): those whose seed-1 trace passes every gate
  check (`gate-baseline.json`); their walk grid, projectile grid, cell heights, transitions and waypoint, and the
  doodads, rooms and quest tile objects the monster points and a1 quests are fitted to, need no capture.
  Entering any other area tells the player it is generated on the client and not supported by the server yet.
  The client's stages after the doodads (mesh variation, ground clutter, critters) are client-only and not ported.
  The Labyrinth's boss ends use the layout the client builds with seed 0; the server sends no daily layout.
  Code: `GameServer.Data/Terrain/Generation`, `scripts/re/levelgen`.
  Docs: [re/011](../docs/re/011-level-generation.md).
- PoE2: the other 13 Act 1 areas generate at seed 1 and are served without a capture, but are not checked against a
  live trace; lit checkpoints and waypoints are saved per character (not seen live since the fix); chests and
  breakables are behind `Game_POE2_CHESTS=1` (opening seen live, amounts are ours); the opening is S→C `0x1e4`, which
  plays the open or shatter animation (decoded from the client, not seen live yet: the earlier re-creation showed the
  broken figurine with no animation).
  Not seen live: the current checkpoint (S→C `0x6b`, behind `Game_POE2_CHECKPOINT_CURRENT=1`) is saved; checkpoint
  travel the client's way (the destination list S→C wire `0x355`, a click on a lit checkpoint opening the area map with
  `0x98` kind `0x2a`, the map's pick C→S wire `0x356` answered with a teleport beside it while standing at a lit
  checkpoint); Resurrect at Checkpoint uses the current one, checkpoints block the walk estimate, and Ogham Manor's
  in-area stairs move the player within the area.
  `lg.ps1 poe2 census` runs the generator over all 436 WorldAreas rows with topologies: 417 generate (Acts 1–4,
  interludes, world maps, endgame maps, hideouts), with the league feature rolls, `MatchAllTileKeys`, `required=`,
  dungeon edges of several priorities, quoted FileGroups and the EndgameMaps check ported; only Act 1's four captured
  areas are checked.
  Acts 2–4 and the interludes are served behind `Game_POE2_LATER_ACTS=1` (not seen live): 88 areas from WorldAreas,
  84 of them generating at seed 1; exits by entrance sets and "entranceK" points, arrivals without an exit back, the
  Act 2 caravan's stop travel (C→S `0x143`) and way out, travel from a town to its connections (`0x5b`), and an area
  that does not generate sends the player to a town.
  With the same switch the later towns get their NPCs, vendors and objects from `server-objects-later.json`
  (`Game_POE2_LATER_OBJECTS`, default `live`), the later areas their varieties and packs, the caravan's 26
  ExitTransition objects are mapped to its connections, and a stop's travel sets the stop's quest flag.
  The endgame is served behind `Game_POE2_ENDGAME=1` (not seen live): The Ziggurat Refuge, a server-side Atlas with
  saved progress, waystone runs (area level, quantity, rarity, pack size, magic and rare packs) with 6 portals, and
  completion by the map boss or the rares.
  The town portal (not seen live; on unless `Game_POE2_TOWN_PORTAL=0`): the HUD's "Create a Portal to Town" (C→S
  `0xd0`) or a Portal Scroll casts BasicTownPortal and opens a MultiplexPortal beside the player, listed in S→C `0xb2`,
  to the act's town; the town shows the portal back at its TownPortal marker; both ways travel, the way back into the
  same instance at the portal, which then closes. One portal per character, none from a town.
  On 1.0 the portal object has its own component order and six shared states (`PortalObjectPoe2`):
  the client counts the `//` comment after PortalBase's last state as a state of its own.
  Every C→S message of the live logs is named and framed; client error reports are logged, Exit to Character
  Selection closes the connection, and flasks refill in town.
  Every S→C message the server builds matches its client reader; the passive tree's alternative Choose / Confirm are
  framed at their real ids, and the "Buffer Underflow" reports of 2026-11-29 were a misrouted `0x2f9`, fixed since.
  The Salvage Bench's `0x7a` and window close (code `0x36e`, wire `0x371`) are framed too (wave 106), and the quest
  reward window is S→C `0xa8` (wave 102). On 1.0, its wire ID is `0xb5` and Renly's pick uses `0xb6`.
  The server reserves `0xfe01` internally for this pick. Legacy numbering stays separate.
  The catalogue is [poe2-client-messages.md](../docs/poe2-client-messages.md).
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) waves 65, 68, 79, 86–88, 90, 91, 93, 99, 100, 102, 103, 105, 106, and
  "Town portal".
- PoE2 lockstep frames (not seen live; on unless `Game_POE2_PRECISE_FRAMES=0`): each frame is as long as the time it
  covers (S→C `0x2f5` before its `0x2f4` when the length changes), the answers to a client message go in a 1 ms frame
  of their own at once, and the player's timed work (a release, its hits, a held skill's next cast, a waiting use) runs
  at its time instead of at the next 33 ms beat (`Game_POE2_PLAYER_DUE`).
  Measured on the 2026-12-01 session: the player's `0x1c8` was applied by the client a median 24 ms after it was sent
  (7 ms when sent on the beat), and the player's releases and hits ran a median 16–17 ms after their time; replayed
  with the frame ended at once, 25 → 7 ms.
  The monsters stay on the beat.
  Code: `Poe2FrameClock.cs`, `InstanceSessionPoe2.FrameSync.cs`, `Program.Poe2Frames.cs`.
  Docs: [poe2-hit-latency.md](../docs/poe2-hit-latency.md).

## Not working yet

- Area transitions of a generated area the Gateway does not generate itself need a `-Walkmaps` capture for its seed.
  Quest objects with extra components are sent as plain AreaTransition, so The Twilight Strand's gate appears without
  its animation; the Doorman and the opening tutorial's wall are not created ([12](../docs/protocol/12-quests.md) §6).
  Only quests a1q1 and a1q4 are scripted; the client builds the quest tracker from the flags.
- The client's lockstep network mode (also what "auto" picks on localhost): the player is drawn (the Gateway sends
  server frames) but cannot move or use objects.
  Only Predictive is supported; the Gateway asks for it once per connection
  ([07](../docs/protocol/07-latency-visibility-movement.md) §6).
- Waypoint travel to a generated area without a `-Walkmaps` capture for its seed puts the player at an arbitrary cell
  (The Submerged Passage, seed 1); quest flags are derived from visited areas and waypoints, not from quests
  ([16](../docs/protocol/16-waypoints.md) "Open").
