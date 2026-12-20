# Roadmap: Quests

Part of the [Roadmap](../Roadmap.md); what already works in this area is in
[status/quests.md](../status/quests.md).
Items keep the Roadmap's priority groups, and are in rough priority order within each group.

## 3. Gameplay

### Quests

- **Known:** the quest engine, a1q1 "Enemy at the Gate" and a1q4 "Breaking Some Eggs"
  ([12](../docs/protocol/12-quests.md) §1–6): quest flags
  saved per character, one script per quest (events → flags; flags → exits), S→C 0x2ba steps a Transitionable.
- **Start:** the next quests act by act, each checked against the real game's behavior.
  The Strand's visual pieces (the gate's animation, the Doorman;
  [12](../docs/protocol/12-quests.md) §6) and a1q4's waterfall animation (§4) are low priority.
- **Done when:** the campaign's quests can be played through, with their world changes, logs and rewards.

### PoE2: the rest of Act 1's quests (Steam build 26744644)

- **Known:** the Act 1 quests are audited step by step (PORTING-POE2.md wave 97): met flags, Renly at the forge,
  boss "seen" flags, quest items handed over, gem rewards with gold and the act's end are built, not seen live.
  The client builds the tracker from the flags.
  Wave 102 serves the obelisks, the rune stakes, the summon point and Una, Leitis, the Lute Box, the Blacksmith's Chest
  and the memorial gate's trigger (`Game_POE2_QUEST_OBJECTS=1`), SendOpenScreen (`Game_POE2_OPEN_SCREENS=1`) and
  quest kills without bosses (`Game_POE2_QUEST_KILLS=1`), not seen live. The reward window `0xa8` is on for every
  offer but direct single quest items. Per-quest status: [poe2-quests.md](../docs/poe2-quests.md).
- **Start:** wave 102's live checks (each object's blob, legacy reward picks and 1.0 Ctrl-click, the respec tree's refund
  mode); the Blacksmith's Chest's tools are our own assignment.
  Not served yet: the ritual altars (Buffs and Life components), the memorial gate object (nothing on this build
  places it), what really shows the "Summon Finn" points by the ritual altars (served from entry while the altars are
  not; the real server's rule, most likely the altar finishing, is not in the bundles: [poe2-npcs.md](../docs/poe2-npcs.md)
  "Per NPC"), the Rust
  King fights out of the obelisks, the tree Hooded One's barks (NPCTextAudio 7704–7706: the S→C message that plays an
  NPCTextAudio is not found; poe2-npcs.md "Open" has the leads), Delwyn's encounter lines and Count Geonor's
  pre-fight sequence (the message is found, S→C `0x2ba`; their triggers, the sighting zones' radius, the miners'
  fight and the Countess' placement, are server scripts: poe2-npcs.md "The server's call of a client Function"), Lachlann's idle bark timer, and the
  flag that transitions the fallen Hooded One's HoodedMentorController (linked since 2026-12-04; its questcomplete
  would hide him; [poe2-npcs.md](../docs/poe2-npcs.md) "A later visit"). Live checks of 2026-12-04: the roots, gate
  and exit-gate blockers, Lachlann's options for his `@level` type and his interaction start, the controller link.
  The step-by-step list of what is still open: [poe2-quests-act1-2.md](../docs/poe2-quests-act1-2.md).
  The proximity "Nearby" / "Seen" flags (the tree, the Mausoleum, ManorSeenCountBelow), the Riverbank (G1_1) prologue,
  and TheIronCount's reward offer, which no Act 1 NPCTalk row references.
- **Done when:** Act 1 can be played through with every quest step, object and reward of the official game.

### PoE2: the rest of Act 2's and Act 3's quests (Steam build 26744644)

- **Known:** the Act 2 and Act 3 quests are audited (PORTING-POE2.md wave 103): boss flags and drops, hand-overs,
  held-before flags, forced dialogues, transitions and the caravan stops' flags are built behind
  `Game_POE2_LATER_ACTS=1`, not seen live; the later NPCs are served since wave 99.
- **Start:** the quest objects: the Halani gate mechanisms, the Titan seals and the Rite of Flame altar, the Water
  Goddess' fires and the Essence drop (per step: [poe2-quests-act1-2.md](../docs/poe2-quests-act1-2.md)), the caravan's
  blockers (CaravanBlocker / 2, CaravanUnblocker: Poe2QuestBlocking takes them once quest_objects.py lists them), the relic altar and the relics, the Waterways and Machinarium altars and
  generators, the elevator and the time portal, the Sunken City entrance, and the corpse and glyph objects (the
  suicide note, the venom, the Kuam glyph).
  The proximity "Seen" flags with no setter (LockedGateSeen, A2FoundryEntranceSeen, G3_Town_Water_Seen,
  AggoratEntranceSeen, G3_2_2EntranceSeenNoCrystal, TimePortalSeen) and the summon-ally flags (Alva's, Oswald's).
  Act 3's past and present (G3InThePast is never cleared; DoryaniGoToZigguratPresentSeen has no setter).
  The `globals.X.TriggerInteraction` / `SetStateTo` script calls (the Hooded One's reveal chain, the matriarch gate,
  the relic altar).
  The sources of the Clan Relics, Spirit Draught 2, the Gemcrust Skull, the Burning Heart and the Soul Core
  consumable; the Trial of the Sekhemas and the Trial of Chaos.
  `quests.py`: its first-area rule should skip areas with RequiredFlags and never write NEVER_SET (the server filters
  both at run time; fixing the generator means regenerating `quests.json`).
- **Done when:** Acts 2 and 3 can be played through with every quest step, object and reward of the official game.
