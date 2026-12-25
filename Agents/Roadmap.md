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
| [BOSS-11](https://ehco.github.io/LocalExile2/#BOSS-11) | P1 | Investigation | Trace aggro after a distant hit and retreat | — |
| [BOSS-12](https://ehco.github.io/LocalExile2/#BOSS-12) | P1 | Regression | Pause a melee swing before contact | — |
| [BOSS-13](https://ehco.github.io/LocalExile2/#BOSS-13) | P1 | Regression | Apply two hits across energy shield depletion | — |
| [BOSS-14](https://ehco.github.io/LocalExile2/#BOSS-14) | P1 | Regression | Reconcile a walking monster at a leg change | — |
| [BOSS-15](https://ehco.github.io/LocalExile2/#BOSS-15) | P1 | Regression | Resume pursuit when a blocking body leaves | — |
| [BOSS-16](https://ehco.github.io/LocalExile2/#BOSS-16) | P1 | Investigation | Measure pursuit around a moving corner target | — |
| [BOSS-17](https://ehco.github.io/LocalExile2/#BOSS-17) | P1 | Regression | Order deferred life updates from two attackers | — |
| [BOSS-18](https://ehco.github.io/LocalExile2/#BOSS-18) | P1 | Regression | Cross the emergence radius repeatedly | — |
| [BOSS-19](https://ehco.github.io/LocalExile2/#BOSS-19) | P1 | Regression | Resolve a lethal hit during a lurking monster’s rise | BOSS-18 |
| [BOSS-20](https://ehco.github.io/LocalExile2/#BOSS-20) | P1 | Investigation | Check a projectile against a target crossing its line | — |
| [BOSS-21](https://ehco.github.io/LocalExile2/#BOSS-21) | P1 | Investigation | Switch from a ranged windup to melee distance | — |
| [BOSS-22](https://ehco.github.io/LocalExile2/#BOSS-22) | P1 | Regression | Remove an allied aura when its owner dies | — |
| [BOSS-23](https://ehco.github.io/LocalExile2/#BOSS-23) | P1 | Investigation | Trace an ally between two aura sources | BOSS-22 |
| [BOSS-24](https://ehco.github.io/LocalExile2/#BOSS-24) | P1 | Regression | Create one death ground for simultaneous lethal hits | — |
| [BOSS-25](https://ehco.github.io/LocalExile2/#BOSS-25) | P1 | Regression | Check curse rejection on a mixed pack | — |
| [BOSS-26](https://ehco.github.io/LocalExile2/#BOSS-26) | P1 | Regression | Place a pack beside a narrow arrival corridor | BOSS-07 |
| [BOSS-27](https://ehco.github.io/LocalExile2/#BOSS-27) | P1 | Investigation | Cross two phase thresholds with one hit | — |
| [BOSS-28](https://ehco.github.io/LocalExile2/#BOSS-28) | P1 | Regression | Reset Beira during the wolf revive wave | — |
| [BOSS-29](https://ehco.github.io/LocalExile2/#BOSS-29) | P1 | Investigation | Track Beira’s moving frost waves through a reset | — |
| [BOSS-30](https://ehco.github.io/LocalExile2/#BOSS-30) | P1 | Investigation | Check Rathbreaker’s pack on a lethal threshold crossing | — |
| [BOSS-31](https://ehco.github.io/LocalExile2/#BOSS-31) | P1 | Investigation | Trace placement priority when several bosses compete for one vacated spot | — |
| [BOSS-32](https://ehco.github.io/LocalExile2/#BOSS-32) | P1 | Regression | Avoid reserving room markers for preplaced boss forms | BOSS-31 |
| [BOSS-33](https://ehco.github.io/LocalExile2/#BOSS-33) | P1 | Regression | Suppress duplicate introduction effects on repeated arena entry | — |
| [BOSS-34](https://ehco.github.io/LocalExile2/#BOSS-34) | P1 | Investigation | Trace the Devourer’s burrow when the player moves before contact | — |
| [BOSS-35](https://ehco.github.io/LocalExile2/#BOSS-35) | P1 | Investigation | Check a retreat teleport against an enclosed arena edge | — |
| [BOSS-36](https://ehco.github.io/LocalExile2/#BOSS-36) | P1 | Investigation | Keep a vine cascade aligned while the caster turns | — |
| [BOSS-37](https://ehco.github.io/LocalExile2/#BOSS-37) | P1 | Investigation | Trace a volatile tree destroyed before its emergence clip ends | — |
| [BOSS-38](https://ehco.github.io/LocalExile2/#BOSS-38) | P1 | Regression | Exhaust the Rust King’s dormant soldiers midway through a summon | — |
| [BOSS-39](https://ehco.github.io/LocalExile2/#BOSS-39) | P1 | Regression | Check Candlemass barrage ownership across overlapping flights | — |
| [BOSS-40](https://ehco.github.io/LocalExile2/#BOSS-40) | P1 | Regression | Match triggered waves to irregular animation contacts | — |
| [BOSS-41](https://ehco.github.io/LocalExile2/#BOSS-41) | P1 | Regression | Isolate a supported trigger beside an undecoded row | — |
| [BOSS-42](https://ehco.github.io/LocalExile2/#BOSS-42) | P1 | Regression | Separate cooldown state for campaign copies of a boss | — |
| [BOSS-43](https://ehco.github.io/LocalExile2/#BOSS-43) | P1 | Investigation | Trace a locked move already in progress at phase change | — |
| [BOSS-44](https://ehco.github.io/LocalExile2/#BOSS-44) | P1 | Investigation | Track Doryani’s target identity at the mech handoff | — |
| [BOSS-45](https://ehco.github.io/LocalExile2/#BOSS-45) | P1 | Regression | Preserve summon identity across indirect monster references | — |
| [BOSS-46](https://ehco.github.io/LocalExile2/#BOSS-46) | P2 | Investigation | Distinguish boss event lines from move-specific lines | — |
| [BOSS-47](https://ehco.github.io/LocalExile2/#BOSS-47) | P2 | Investigation | Classify a late boss move with a missing gameplay event | — |
| [BOSS-48](https://ehco.github.io/LocalExile2/#BOSS-48) | P1 | Regression | Count triggered damage once when the payload has no action | BOSS-47 |
| [BOSS-49](https://ehco.github.io/LocalExile2/#BOSS-49) | P2 | Regression | Keep map-specific boss scaling out of campaign copies | — |
| [BOSS-50](https://ehco.github.io/LocalExile2/#BOSS-50) | P1 | Regression | Register a formerly trigger-only boss once it gains a selectable action | — |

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
