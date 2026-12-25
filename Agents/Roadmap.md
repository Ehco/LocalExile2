# LocalExile2 · PoE2 feature roadmap

[Open the interactive tracker](https://ehco.github.io/LocalExile2/) · [Pick up a task with an AI](roadmap/START.md) · [What works today](Status.md) · [Build and test](GettingStarted.md)

The goal is a reproducible local PoE2 1.0 session. A character should be able to finish an encounter, claim the reward, move to another zone and come back with the right inventory, build and progress. The milestones below define what contributors can demonstrate at each step.

## Milestones

| Stage | What to demonstrate | Start here |
|---|---|---|
| 1 · Reliable sessions | Check the installed build, select the right character and retain gold, gear and cursor items across reconnects, failed writes and full bags. | [Build check](https://ehco.github.io/LocalExile2/#CLIENT-03) · [Save order](https://ehco.github.io/LocalExile2/#SAVE-02) · [Full bag](https://ehco.github.io/LocalExile2/#ITEM-01) |
| 2 · First playable route | Start before the Miller encounter, earn Renly’s reward once, reach the Grelwood on several seeds and return through the right instance. Repeat in a local session. | [Start area](https://ehco.github.io/LocalExile2/#QUEST-01) · [Generation](https://ehco.github.io/LocalExile2/#WORLD-01) · [Live route](https://ehco.github.io/LocalExile2/#WORLD-02) |
| 3 · Combat and character builds | Compare hit timing, converted damage and Spirit before and after equipment changes. Test weapon-set passives and confirm that Echo’s Reflection uses the copied attack. | [Reflection](https://ehco.github.io/LocalExile2/#SKILL-01) · [Damage](https://ehco.github.io/LocalExile2/#COMBAT-01) · [Weapon sets](https://ehco.github.io/LocalExile2/#BUILD-01) |
| 4 · Campaign progression | Verify distinct boss credit, quest hand-ins, checkpoints, zone transitions and access to later acts. Recheck the endgame unlock after rejoining. | [Red Vale](https://ehco.github.io/LocalExile2/#BOSS-01) · [Caravan](https://ehco.github.io/LocalExile2/#WORLD-06) · [Hub unlock](https://ehco.github.io/LocalExile2/#QUEST-10) |
| 5 · Economy and endgame | Preserve value through crafting, partial stacks, vendor trades and stash moves. Run a waystone and verify objective credit, portals and Atlas recovery. | [Salvage](https://ehco.github.io/LocalExile2/#ITEM-02) · [Sale quote](https://ehco.github.io/LocalExile2/#TRADE-03) · [Atlas](https://ehco.github.io/LocalExile2/#ATLAS) |
| 6 · Release evidence | Publish build-specific results for simulated and live sessions. Include known gaps and explicitly mark anything untested. | [Compatibility matrix](https://ehco.github.io/LocalExile2/#CLIENT-06) |

## Using the list

Areas can proceed in parallel. Each task’s `needs` field lists the actual prerequisites. **P0** covers data loss, build compatibility and first-route blockers. **P1** fills gameplay and reliability gaps. **P2** extends coverage and optional features.

**Implementation** tasks describe a specific change. **Regression** tasks ask for a repeatable check and a fix if it reproduces a problem. **Investigation** tasks require evidence before changing behavior. **Live check** tasks require an authorized local playtest. A passing server simulation alone cannot complete a live check.

Select an ID for the evidence, work, acceptance criteria, files and focused test. The [task list on main](roadmap/tasks.json) records completion and proof. The tracker reads open claims and pull requests directly from GitHub. A closed issue alone does not mark a task complete. Historical archive-dependent test counts have no bearing on these milestones.

## Task index

### [Saves & recovery](https://ehco.github.io/LocalExile2/#SAVE)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [SAVE-01](https://ehco.github.io/LocalExile2/#SAVE-01) | P0 | Live check | Recover a held stack across a full-backpack reconnect | — |
| [SAVE-02](https://ehco.github.io/LocalExile2/#SAVE-02) | P0 | Regression | Order inventory writes through error and transfer paths | — |
| [SAVE-03](https://ehco.github.io/LocalExile2/#SAVE-03) | P0 | Implementation | Keep purchased items and gold in one durable transaction | SAVE-02 |
| [SAVE-04](https://ehco.github.io/LocalExile2/#SAVE-04) | P0 | Implementation | Preserve saved uniques when the catalogue is incomplete | — |
| [SAVE-05](https://ehco.github.io/LocalExile2/#SAVE-05) | P0 | Implementation | Keep nested jewels recoverable across missing item data | SAVE-04 |
| [SAVE-06](https://ehco.github.io/LocalExile2/#SAVE-06) | P1 | Regression | Restore unsold items when both cursor and bag are occupied | — |
| [SAVE-07](https://ehco.github.io/LocalExile2/#SAVE-07) | P1 | Regression | Keep the active weapon set synchronized on rejoin | — |
| [SAVE-08](https://ehco.github.io/LocalExile2/#SAVE-08) | P1 | Investigation | Isolate shared stash updates across overlapping local sessions | SAVE-02 |
| [SAVE-09](https://ehco.github.io/LocalExile2/#SAVE-09) | P0 | Regression | Order cursor and stash writes on the normal path | — |

### [Items & crafting](https://ehco.github.io/LocalExile2/#ITEM)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [ITEM-01](https://ehco.github.io/LocalExile2/#ITEM-01) | P0 | Regression | Preserve a ground stack when the backpack is full | — |
| [ITEM-02](https://ehco.github.io/LocalExile2/#ITEM-02) | P0 | Implementation | Pay the entire salvage reward or keep the gear | — |
| [ITEM-03](https://ehco.github.io/LocalExile2/#ITEM-03) | P1 | Investigation | Carry item level through a successful Orb of Chance | — |
| [ITEM-04](https://ehco.github.io/LocalExile2/#ITEM-04) | P1 | Implementation | Connect source restrictions to the unique drop pool | — |
| [ITEM-05](https://ehco.github.io/LocalExile2/#ITEM-05) | P1 | Live check | Validate quality gains by rarity and gear type | — |
| [ITEM-06](https://ehco.github.io/LocalExile2/#ITEM-06) | P1 | Regression | Distinguish unique augment permissions from socket effects | — |
| [ITEM-07](https://ehco.github.io/LocalExile2/#ITEM-07) | P2 | Investigation | Classify special essence effects before applying them | — |
| [ITEM-08](https://ehco.github.io/LocalExile2/#ITEM-08) | P2 | Investigation | Define the Hinekora’s Lock preview lifecycle | — |
| [ITEM-09](https://ehco.github.io/LocalExile2/#ITEM-09) | P2 | Live check | Verify active omen feedback in the inventory | — |
| [ITEM-10](https://ehco.github.io/LocalExile2/#ITEM-10) | P0 | Regression | Keep a rolled jewel intact across a sword save | — |

### [World & travel](https://ehco.github.io/LocalExile2/#WORLD)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [WORLD-01](https://ehco.github.io/LocalExile2/#WORLD-01) | P0 | Regression | Exercise a second zone across multiple seeds | — |
| [WORLD-02](https://ehco.github.io/LocalExile2/#WORLD-02) | P0 | Live check | Verify Clearfell travel in a live 1.0 session | — |
| [WORLD-03](https://ehco.github.io/LocalExile2/#WORLD-03) | P0 | Regression | Keep town portals tied to the originating instance | — |
| [WORLD-04](https://ehco.github.io/LocalExile2/#WORLD-04) | P1 | Implementation | Distinguish boss checkpoints on the area map | — |
| [WORLD-05](https://ehco.github.io/LocalExile2/#WORLD-05) | P1 | Live check | Check both directions of the Ogham Manor stairs | — |
| [WORLD-06](https://ehco.github.io/LocalExile2/#WORLD-06) | P1 | Implementation | Align the Act 2 caravan ramps with collision | — |
| [WORLD-07](https://ehco.github.io/LocalExile2/#WORLD-07) | P1 | Investigation | Define Act 4 island access and return rules | — |
| [WORLD-08](https://ehco.github.io/LocalExile2/#WORLD-08) | P1 | Investigation | Recheck later-act generation failures on 1.0 | — |
| [WORLD-09](https://ehco.github.io/LocalExile2/#WORLD-09) | P1 | Implementation | Recover a waystone run with no reachable objective | — |
| [WORLD-10](https://ehco.github.io/LocalExile2/#WORLD-10) | P2 | Investigation | Connect a native Atlas selection to the server layout | — |
| [WORLD-11](https://ehco.github.io/LocalExile2/#WORLD-11) | P0 | Regression | Complete the seed-1 Clearfell round trip in simulation | — |
| [WORLD-12](https://ehco.github.io/LocalExile2/#WORLD-12) | P1 | Implementation | Ride the Ogham Manor lift to Count Geonor's arena | — |
| [WORLD-13](https://ehco.github.io/LocalExile2/#WORLD-13) | P1 | Investigation | Resolve saved checkpoint order after one marker disappears | — |
| [WORLD-14](https://ehco.github.io/LocalExile2/#WORLD-14) | P1 | Regression | Distinguish waypoint zero from the first lit checkpoint | — |
| [WORLD-15](https://ehco.github.io/LocalExile2/#WORLD-15) | P1 | Regression | Restore independent revive points in two areas | WORLD-13 |
| [WORLD-16](https://ehco.github.io/LocalExile2/#WORLD-16) | P1 | Regression | Start another lift ride after checkpoint interruption | WORLD-12 |
| [WORLD-17](https://ehco.github.io/LocalExile2/#WORLD-17) | P1 | Investigation | Resolve two exits reached during one movement update | — |
| [WORLD-18](https://ehco.github.io/LocalExile2/#WORLD-18) | P1 | Investigation | Separate return gate arming from a blocked move | — |
| [WORLD-19](https://ehco.github.io/LocalExile2/#WORLD-19) | P1 | Regression | Use the last portal scroll through competing inputs | WORLD-03 |
| [WORLD-20](https://ehco.github.io/LocalExile2/#WORLD-20) | P1 | Investigation | Trace death between portal payment and cast contact | WORLD-19 |
| [WORLD-21](https://ehco.github.io/LocalExile2/#WORLD-21) | P1 | Regression | Repeat a caravan stop selection during departure | WORLD-06 |
| [WORLD-22](https://ehco.github.io/LocalExile2/#WORLD-22) | P1 | Investigation | Compare blocked waypoint landings with different approach directions | — |

### [Campaign & quests](https://ehco.github.io/LocalExile2/#QUEST)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [QUEST-01](https://ehco.github.io/LocalExile2/#QUEST-01) | P0 | Implementation | Start fresh characters before the Miller fight | — |
| [QUEST-02](https://ehco.github.io/LocalExile2/#QUEST-02) | P0 | Regression | Retry Renly’s reward with a full backpack | — |
| [QUEST-03](https://ehco.github.io/LocalExile2/#QUEST-03) | P0 | Regression | Carry the Red Vale artifacts to the Tree of Souls | — |
| [QUEST-04](https://ehco.github.io/LocalExile2/#QUEST-04) | P0 | Live check | Verify the Fallen Hooded One on the 1.0 client | — |
| [QUEST-05](https://ehco.github.io/LocalExile2/#QUEST-05) | P1 | Implementation | Open the Grim Tangle roots at the quest cue | — |
| [QUEST-06](https://ehco.github.io/LocalExile2/#QUEST-06) | P1 | Regression | Trace the Act 1 finale into the Vastiri Outskirts | — |
| [QUEST-07](https://ehco.github.io/LocalExile2/#QUEST-07) | P1 | Implementation | Implement the missing Water Goddess quest interaction | — |
| [QUEST-08](https://ehco.github.io/LocalExile2/#QUEST-08) | P1 | Investigation | Trace the Halani Gates switches and progression | — |
| [QUEST-09](https://ehco.github.io/LocalExile2/#QUEST-09) | P1 | Regression | Validate the Act 3 quest handoff after Doryani | — |
| [QUEST-10](https://ehco.github.io/LocalExile2/#QUEST-10) | P1 | Investigation | Verify campaign completion unlocks the Ziggurat Refuge | — |

### [Skills & supports](https://ehco.github.io/LocalExile2/#SKILL)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [SKILL-01](https://ehco.github.io/LocalExile2/#SKILL-01) | P0 | Implementation | Time Reflection hits from the copied attack | — |
| [SKILL-02](https://ehco.github.io/LocalExile2/#SKILL-02) | P1 | Investigation | Check Reflection’s Cyclone channel lifecycle | — |
| [SKILL-03](https://ehco.github.io/LocalExile2/#SKILL-03) | P1 | Live check | Verify Echo support sockets in a local session | — |
| [SKILL-04](https://ehco.github.io/LocalExile2/#SKILL-04) | P1 | Implementation | Reject gem upgrades with missing level data | — |
| [SKILL-05](https://ehco.github.io/LocalExile2/#SKILL-05) | P1 | Investigation | Trace gem requirements through gear changes | — |
| [SKILL-06](https://ehco.github.io/LocalExile2/#SKILL-06) | P1 | Investigation | Inventory PoE2 skill dispatch coverage | — |
| [SKILL-07](https://ehco.github.io/LocalExile2/#SKILL-07) | P1 | Implementation | Apply pierce and chain supports to attack projectiles | — |
| [SKILL-08](https://ehco.github.io/LocalExile2/#SKILL-08) | P2 | Implementation | Resolve forked projectiles without repeated hits | SKILL-07 |
| [SKILL-09](https://ehco.github.io/LocalExile2/#SKILL-09) | P1 | Implementation | Apply support speed to projectile travel | — |
| [SKILL-10](https://ehco.github.io/LocalExile2/#SKILL-10) | P1 | Implementation | Apply minion supports per summoning skill | — |
| [SKILL-11](https://ehco.github.io/LocalExile2/#SKILL-11) | P1 | Implementation | Refresh minion definitions after a gem upgrade | — |
| [SKILL-12](https://ehco.github.io/LocalExile2/#SKILL-12) | P0 | Implementation | Reconcile Spirit reservations after gear changes | — |
| [SKILL-13](https://ehco.github.io/LocalExile2/#SKILL-13) | P0 | Regression | Grant Reflection from the identified Echo sword | — |

### [Combat & movement](https://ehco.github.io/LocalExile2/#COMBAT)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [COMBAT-01](https://ehco.github.io/LocalExile2/#COMBAT-01) | P0 | Implementation | Mitigate converted attack damage by type | — |
| [COMBAT-02](https://ehco.github.io/LocalExile2/#COMBAT-02) | P1 | Implementation | Respect linked accuracy modifiers on attacks | — |
| [COMBAT-03](https://ehco.github.io/LocalExile2/#COMBAT-03) | P1 | Regression | Test shield block and evasion in one encounter | — |
| [COMBAT-04](https://ehco.github.io/LocalExile2/#COMBAT-04) | P1 | Regression | Test leech across tick sizes and pool limits | — |
| [COMBAT-05](https://ehco.github.io/LocalExile2/#COMBAT-05) | P1 | Regression | Check held attacks across overlapping interruptions | — |
| [COMBAT-06](https://ehco.github.io/LocalExile2/#COMBAT-06) | P1 | Regression | Test crossbow reload and swap boundaries | — |
| [COMBAT-07](https://ehco.github.io/LocalExile2/#COMBAT-07) | P1 | Investigation | Measure walking speed during mobile attacks | — |
| [COMBAT-08](https://ehco.github.io/LocalExile2/#COMBAT-08) | P2 | Implementation | Resolve conditional dodge roll distance | — |
| [COMBAT-09](https://ehco.github.io/LocalExile2/#COMBAT-09) | P1 | Implementation | Preserve charge credit when an attack misses | — |

### [Passives & ascendancy](https://ehco.github.io/LocalExile2/#BUILD)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [BUILD-01](https://ehco.github.io/LocalExile2/#BUILD-01) | P0 | Implementation | Use only active weapon-set passives in combat | — |
| [BUILD-02](https://ehco.github.io/LocalExile2/#BUILD-02) | P0 | Implementation | Validate passive nodes and attribute choices | — |
| [BUILD-03](https://ehco.github.io/LocalExile2/#BUILD-03) | P1 | Implementation | Prevent passive refunds that overdraw a point pool | — |
| [BUILD-04](https://ehco.github.io/LocalExile2/#BUILD-04) | P1 | Implementation | Check eligibility before changing ascendancy | — |
| [BUILD-05](https://ehco.github.io/LocalExile2/#BUILD-05) | P2 | Implementation | Connect the trial altar to ascendancy selection | BUILD-04 |
| [BUILD-06](https://ehco.github.io/LocalExile2/#BUILD-06) | P1 | Implementation | Apply passive damage across attack routes | BUILD-01 |
| [BUILD-07](https://ehco.github.io/LocalExile2/#BUILD-07) | P2 | Investigation | Identify secondary passive-tree choice flows | — |

### [Monsters & bosses](https://ehco.github.io/LocalExile2/#BOSS)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [BOSS-01](https://ehco.github.io/LocalExile2/#BOSS-01) | P0 | Implementation | Track the three Red Vale Rust Kings independently | — |
| [BOSS-02](https://ehco.github.io/LocalExile2/#BOSS-02) | P1 | Regression | Interrupt the Miller’s summoning roar | — |
| [BOSS-03](https://ehco.github.io/LocalExile2/#BOSS-03) | P1 | Investigation | Measure the Miller’s charge contact and landing | — |
| [BOSS-04](https://ehco.github.io/LocalExile2/#BOSS-04) | P0 | Live check | Verify Geonor’s transformation and final kill credit | — |
| [BOSS-05](https://ehco.github.io/LocalExile2/#BOSS-05) | P1 | Regression | Test hits across Ketzuli’s intermissions | — |
| [BOSS-06](https://ehco.github.io/LocalExile2/#BOSS-06) | P1 | Implementation | Apply a timed monster curse to the player | — |
| [BOSS-07](https://ehco.github.io/LocalExile2/#BOSS-07) | P1 | Investigation | Check 1.0 monster packs with Preload | — |
| [BOSS-08](https://ehco.github.io/LocalExile2/#BOSS-08) | P2 | Implementation | Support a rare monster’s Hinder aura | — |
| [BOSS-09](https://ehco.github.io/LocalExile2/#BOSS-09) | P1 | Regression | Finish a rare-monster map after portal travel | — |
| [BOSS-10](https://ehco.github.io/LocalExile2/#BOSS-10) | P2 | Investigation | Audit Act 4 and pinnacle boss placement | — |

### [Vendors & stash](https://ehco.github.io/LocalExile2/#TRADE)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [TRADE-01](https://ehco.github.io/LocalExile2/#TRADE-01) | P1 | Implementation | Quote skill gems by their level and quality | — |
| [TRADE-02](https://ehco.github.io/LocalExile2/#TRADE-02) | P2 | Investigation | Account for granted skills in vendor valuations | TRADE-01 |
| [TRADE-03](https://ehco.github.io/LocalExile2/#TRADE-03) | P1 | Implementation | Keep sale acceptance tied to the displayed quote | — |
| [TRADE-04](https://ehco.github.io/LocalExile2/#TRADE-04) | P1 | Implementation | Use partial stacks when planning multi-item payouts | — |
| [TRADE-05](https://ehco.github.io/LocalExile2/#TRADE-05) | P1 | Investigation | Keep buyback consistent across both sale routes | — |
| [TRADE-06](https://ehco.github.io/LocalExile2/#TRADE-06) | P1 | Regression | Keep vendor stock isolated across character changes | — |
| [TRADE-07](https://ehco.github.io/LocalExile2/#TRADE-07) | P1 | Regression | Validate unique and waystone pages after folder edits | — |
| [TRADE-08](https://ehco.github.io/LocalExile2/#TRADE-08) | P2 | Investigation | Define where local merchant proceeds should appear | TRADE-04 |

### [Atlas & waystones](https://ehco.github.io/LocalExile2/#ATLAS)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [ATLAS-01](https://ehco.github.io/LocalExile2/#ATLAS-01) | P1 | Implementation | Apply the waystone drop chance modifier | — |
| [ATLAS-02](https://ehco.github.io/LocalExile2/#ATLAS-02) | P2 | Investigation | Define monster potency for map encounters | — |
| [ATLAS-03](https://ehco.github.io/LocalExile2/#ATLAS-03) | P1 | Regression | Keep portal counts correct during rapid re-entry | — |
| [ATLAS-04](https://ehco.github.io/LocalExile2/#ATLAS-04) | P1 | Implementation | Recover a failed Atlas save | — |
| [ATLAS-05](https://ehco.github.io/LocalExile2/#ATLAS-05) | P2 | Regression | Validate sparse biome and map tier tables | — |
| [ATLAS-06](https://ehco.github.io/LocalExile2/#ATLAS-06) | P2 | Live check | Verify the first waystone run in a local session | QUEST-10, ATLAS-03 |
| [ATLAS-07](https://ehco.github.io/LocalExile2/#ATLAS-07) | P1 | Regression | Merge overlapping Atlas completion lists in either order | ATLAS-04 |
| [ATLAS-08](https://ehco.github.io/LocalExile2/#ATLAS-08) | P1 | Regression | Reject a changed Atlas seed without partial updates | ATLAS-07 |
| [ATLAS-09](https://ehco.github.io/LocalExile2/#ATLAS-09) | P1 | Regression | Keep waystone reward modifiers local to the active run | ATLAS-01 |
| [ATLAS-10](https://ehco.github.io/LocalExile2/#ATLAS-10) | P1 | Regression | Complete mixed objectives in opposite kill orders | BOSS-09 |
| [ATLAS-11](https://ehco.github.io/LocalExile2/#ATLAS-11) | P1 | Regression | Check a stale return portal after the last use | ATLAS-03 |
| [ATLAS-12](https://ehco.github.io/LocalExile2/#ATLAS-12) | P1 | Investigation | Audit reachability of outer Atlas islands | — |
| [ATLAS-13](https://ehco.github.io/LocalExile2/#ATLAS-13) | P1 | Regression | Check Atlas coordinates at the zero and one ring limits | — |
| [ATLAS-14](https://ehco.github.io/LocalExile2/#ATLAS-14) | P2 | Investigation | Resolve equal-distance biome seeds across cultures | — |
| [ATLAS-15](https://ehco.github.io/LocalExile2/#ATLAS-15) | P1 | Investigation | Trace cached layouts across changes to map rules | — |
| [ATLAS-16](https://ehco.github.io/LocalExile2/#ATLAS-16) | P1 | Regression | Reveal a shared neighbour only once across two completions | — |
| [ATLAS-17](https://ehco.github.io/LocalExile2/#ATLAS-17) | P1 | Regression | Distinguish a successful leaf completion from a refused replay | ATLAS-16 |
| [ATLAS-18](https://ehco.github.io/LocalExile2/#ATLAS-18) | P1 | Regression | Separate progress for two characters sharing one layout seed | — |
| [ATLAS-19](https://ehco.github.io/LocalExile2/#ATLAS-19) | P1 | Regression | Keep rolled values aligned across incomplete waystone modifiers | — |
| [ATLAS-20](https://ehco.github.io/LocalExile2/#ATLAS-20) | P1 | Regression | Match the charged waystone to the activated tier when several are carried | ATLAS-19 |
| [ATLAS-21](https://ehco.github.io/LocalExile2/#ATLAS-21) | P1 | Regression | Clamp adjusted monster probabilities without changing unrelated rolls | — |
| [ATLAS-22](https://ehco.github.io/LocalExile2/#ATLAS-22) | P1 | Regression | Round fractional pack density only after combining modifiers | — |
| [ATLAS-23](https://ehco.github.io/LocalExile2/#ATLAS-23) | P1 | Regression | Report the current map’s modifiers after returning to the hub | ATLAS-20 |
| [ATLAS-24](https://ehco.github.io/LocalExile2/#ATLAS-24) | P1 | Regression | Keep independent portal budgets for identical map rolls | — |
| [ATLAS-25](https://ehco.github.io/LocalExile2/#ATLAS-25) | P1 | Regression | Complete a node while its map preparation is suspended | — |
| [ATLAS-26](https://ehco.github.io/LocalExile2/#ATLAS-26) | P1 | Regression | Count every live named boss in a multi-boss objective | — |
| [ATLAS-27](https://ehco.github.io/LocalExile2/#ATLAS-27) | P1 | Regression | Choose rare targets when every named entry starts inactive | — |
| [ATLAS-28](https://ehco.github.io/LocalExile2/#ATLAS-28) | P1 | Investigation | Resolve objective eligibility when rolled and displayed rarities disagree | — |
| [ATLAS-29](https://ehco.github.io/LocalExile2/#ATLAS-29) | P1 | Regression | Validate Atlas save replies against owner and submitted nodes | ATLAS-04 |
| [ATLAS-30](https://ehco.github.io/LocalExile2/#ATLAS-30) | P1 | Regression | Release the map transfer queue after the first assignment throws | ATLAS-03 |
| [ATLAS-31](https://ehco.github.io/LocalExile2/#ATLAS-31) | P1 | Regression | Drain a second completion queued behind a failed Atlas write | ATLAS-04 |

### [Client & compatibility](https://ehco.github.io/LocalExile2/#CLIENT)

| Task | Priority | Type | Goal | Requires |
|---|---|---|---|---|
| [CLIENT-01](https://ehco.github.io/LocalExile2/#CLIENT-01) | P0 | Investigation | Pin the 1.0 message ID boundaries | — |
| [CLIENT-02](https://ehco.github.io/LocalExile2/#CLIENT-02) | P1 | Investigation | Verify buff list lengths for 1.0 | — |
| [CLIENT-03](https://ehco.github.io/LocalExile2/#CLIENT-03) | P0 | Regression | Detect mismatched data stages before a playtest | — |
| [CLIENT-04](https://ehco.github.io/LocalExile2/#CLIENT-04) | P1 | Regression | Rejoin the right character after a stale selection | — |
| [CLIENT-05](https://ehco.github.io/LocalExile2/#CLIENT-05) | P2 | Live check | Check the local guild panel and its stash | — |
| [CLIENT-06](https://ehco.github.io/LocalExile2/#CLIENT-06) | P1 | Live check | Publish a tested build compatibility matrix | WORLD-02, CLIENT-03 |
| [CLIENT-07](https://ehco.github.io/LocalExile2/#CLIENT-07) | P0 | Regression | Drive login, Play, movement and rejoin in memory | — |
| [CLIENT-08](https://ehco.github.io/LocalExile2/#CLIENT-08) | P1 | Regression | Drain frame timing debt across consecutive stalls | — |
| [CLIENT-09](https://ehco.github.io/LocalExile2/#CLIENT-09) | P1 | Regression | Release two scheduled player events across a stalled frame | CLIENT-08 |
| [CLIENT-10](https://ehco.github.io/LocalExile2/#CLIENT-10) | P1 | Regression | Preserve a cleared gamepad binding during keyboard edits | — |
| [CLIENT-11](https://ehco.github.io/LocalExile2/#CLIENT-11) | P1 | Regression | Check complete ground item tails on both builds | CLIENT-06 |
| [CLIENT-12](https://ehco.github.io/LocalExile2/#CLIENT-12) | P1 | Regression | Compare checkpoint and NPC interaction fields with trailing components | CLIENT-06 |
