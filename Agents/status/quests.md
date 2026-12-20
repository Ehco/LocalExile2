# Status: Quests

Part of [Status](../Status.md); what to build next in this area is in
[roadmap/quests.md](../roadmap/quests.md).

## Works (verified with the real client)

- Quests: flags per character in the save, one script per quest (`Quests.cs`), `/quest_flag`. a1q1: new characters
  start on The Twilight Strand's beach and log in there until they reach a town;
  coming within 60 cells of Hillock sets `a1q1-SeenHillock` ("Kill Hillock");
  Hillock has the boss life bar at the top of the screen once he aggroes (StateMachine `boss_life_bar`, 0x2ba), unique
  life (311 at level 1) and a second stage: at half life he pulls out his sword (ZombieBossExtract, Transitionable → 2)
  and his life fills up again; the force wall (`Tutorial_Blocker_3`, the room's angle and scale 2.7) stands across the
  way to the gate until he dies, and the server closes the way on its own walk map too (`QuestBarriers`), so its
  position estimate stops where the client stops; after his death the quest log says to enter the gate (every
  character has `CompletedAllTutorials`); his death levels the character to 2, removes the wall and creates the gate
  into Lioneye's Watch (the Gateway checks the flag too); Portal Scrolls do nothing on the Strand (its area mod
  MapNoPortals); no Resurrect in Town before a town.
  Code: `Quests.cs`, `BossFights.cs`, `QuestBarriers.cs`, `AreaModCatalog.cs`, Gateway.
  Docs: [12](../docs/protocol/12-quests.md) §5–6.
- a1q4 "Breaking Some Eggs" in The Mud Flats (played through live, seed 1): the three Rhoa Nests stand at the captured
  tile records and each drops its glyph once per instance while the character still needs it.
  Picking a glyph up sets `a1q4-KnowsAboutGlyphs` and `a1q4-HaveGlyphN`; coming near the Glyph Wall sets
  `a1q4-SeenGlyphWall`.
  Using the wall with all three glyphs takes them, sets `a1q4-PlacedGlyphs` and plays the wall's transition (0x2ba to
  Transitionable).
  The client's invisible wall then opens, and the exit into The Submerged Passage appears; until then the server's
  walk estimate stops at the same invisible wall as the client.
  Progress is in the save: after a server restart the wall stays done and the passage open.
  Tarkleigh's "Glyph Reward" offers the six skill gems and sets `a1q4-QuestRewardTaken`.
  Needs the area's `-Walkmaps` capture (`1_1_3_seed<seed>.objects.json`).
  Code: `GlyphQuest.cs`, `Program.Quests.cs`, `Quests.cs`.
  Docs: [12](../docs/protocol/12-quests.md) §1–4.
- a1q5 "Mercy Mission" (played through live, The Tidal Island seed 1): Nessa gives the quest and Bestel his clue
  through their own NPCTalk rows, and the quest tracker follows the flags.
  Hailrake stands at the shipwreck's `mapboss` (the medicine_boat room's captured placement) and drops the Medicine
  Chest, unless Nessa has it, the character carries one or one lies on the instance's ground.
  `a1q5-HaveMedicineChest` follows the carried chest; Nessa's "The Medicine Chest" takes it with
  `a1q5-NessaCongratulated` in one save, and a chest found after that is taken away.
  Needs the area's `-Walkmaps` captures (seed 1 has them): without them Hailrake is not placed.
  Her two rewards give a normal flask (item level 4) and a support gem of the class, once each.
  Progress survives relogs and server restarts.
  Code: `MercyMission.cs`, `Program.MercyMission.cs`, `QuestRewardCatalog.cs`.
  Docs: [12](../docs/protocol/12-quests.md) §7.

## Partly working

- New characters pick up their class weapon, talk to the dying exile and kill the biting zombie for their skill gem.
  The support gem comes from its chest, which requires the player to walk into range.
  Placements use captured room data and gem claims are saved once; existing characters keep their items and progress.
  The complete Witch weapon, zombie/gem and chest/support-gem sequence was checked live.
  Tutorial popup acknowledgements and force walls 1/2 remain unimplemented, and placement still needs local captures.
  See [opening encounter](../docs/protocol/12-quests.md#opening-encounter-2026-10-25).
- PoE2: the Act 1 bosses drop their quest items once (wave 71), and boss kills set their quest flags (wave 76); the
  bosses are behind `Game_POE2_BOSSES=1` and not seen live.
  The Act 1 quests are audited step by step (not seen live): the NPCs' "met" flags are set, Renly moves from the gate
  to the forge, the boss "seen" flags are set at a fight's start, quest items handed over in a dialogue leave the
  inventory, gem rewards come at their reward level with the offer's gold, and the act's end lights G2_1's waypoint
  (and travels there with `Game_POE2_QUEST_TRAVEL=1`).
  Act 1's quest objects are served behind `Game_POE2_QUEST_OBJECTS=1` (not seen live): the Red Vale's obelisks, the
  Tree of Souls' rune stakes, the Tree of Souls' and the Grim Tangle's summon points and the Una each brings (the
  tree's holds the tree's talk: "The Hooded One", "Gather the Runes" …; [poe2-npcs.md](../docs/poe2-npcs.md)), Leitis in Ogham Village, the Lute Box, the
  Blacksmith's Chest with Renly's tools, and the memorial gate's trigger. Every summoned ally (the two Unas, Finn) comes
  out of its point's portal and is shown at its clip's end; the quest-flag changes the client animates (the Tree of
  Souls' release, the summoned Una's lines and walk, an option's DirtyStateMachine / DirtyTransition: Una's lute and
  song, the ring's convulsion, Leitis' portal) are sent in place, and the fallen Hooded One lies by the tree on a
  later visit, linked to his HoodedMentorController (S→C `0x304` with an object value; `Game_POE2_MENTOR_CONTROLLER`).
  The quest blockers close the way as the official game does (`Game_POE2_QUEST_BLOCKERS`, on by default; not seen
  live): the Grim Tangle's roots until Una clears them, the memorial gate until the keys are used, the Cemetery arena's
  exit gate (drawn, opening in place) until Lachlann is put to rest; the walk estimate stops at them too. Lachlann's and
  Shambrin's dialogues open with their `*_interaction_start` client Function (S→C `0x2ba`).
  Every Act 1 and Act 2 main quest step, its setter and status: [poe2-quests-act1-2.md](../docs/poe2-quests-act1-2.md).
  The quest reward window (S→C `0xa8`) opens for every offer that is not the direct hand-over of one quest item, as
  the official server does for Renly's single gem (on by default, `Game_POE2_REWARD_WINDOW=0` gives the first item;
  the 1.0 Renly pick uses wire `0xb6` and cannot fall through to a shop purchase), NPC
  scripts' SendOpenScreen (the respec tree) behind `Game_POE2_OPEN_SCREENS=1`, and without the boss framework
  `Game_POE2_QUEST_KILLS=1` sets an Act 1 boss's flags at its spot; quest data has no respec points on this build.
  Acts 2 and 3 are audited too (not seen live, behind `Game_POE2_LATER_ACTS=1`): the bosses' seen and kill flags and
  quest item drops, the item hand-overs to Zarka, Shambrin, Oswald and Servi, the held-before flags, Act 3's forced
  dialogues, Oswald's and the Matriarch's transitions and the caravan stops' flags; NEVER_SET and flag-gated visits
  are no longer granted.
  Per-quest status of Acts 1–3 (works, partial, blocked, what is not derivable):
  [poe2-quests.md](../docs/poe2-quests.md).
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) waves 71, 76, 97, 102, 103.

## Not working yet

Nothing yet.
