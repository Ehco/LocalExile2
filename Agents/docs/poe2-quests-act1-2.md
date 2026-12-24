# PoE2 Act 1 and Act 2 main quests, step by step (Steam build 26744644)

Every step of the Act 1 and Act 2 main quests (Quest Type 0) as the client's QuestStates table lists them, what each
step needs, what sets it on our server, and its status. The overview, the reward window and the side quests are in
[poe2-quests.md](poe2-quests.md); the NPCs and their options in [poe2-npcs.md](poe2-npcs.md).

**How to read it.** The client shows the step with the lowest Order whose FlagsPresent it has and whose FlagsMissing it
lacks (no tracker message; [poe2-quests.md](poe2-quests.md) "How a quest moves"). Steps are listed from the start of the
quest (highest Order) to its end; "n" is the QuestStates row. "Set by" is what `scripts/re/poe2/quest_audit.py` finds
(below) and the server code that carries it out.

Status:
- **works (tests)**: a setter exists and a unit test covers it (test class named; not seen live unless noted);
- **works (data)**: set by a generic mechanism (an NPCTalk option's flags, an area's FlagOnEntered, a quest item's
  held / used flag, an offer's QuestFlag) whose tests use other rows; the row is the data's;
- **fixed**: changed in this audit (2026-12-04);
- **open**: nothing on our server sets it, with the reason. A step whose flag is never set is skipped by the tracker
  (the next matching step shows); it blocks nothing unless a later step or an NPC option needs it.

Switches: **O** `Game_POE2_QUEST_OBJECTS=1`, **B** `Game_POE2_BOSSES=1` (or **K** `Game_POE2_QUEST_KILLS=1` for the kill
flags without the fight), **L** `Game_POE2_LATER_ACTS=1`, **T** `Game_POE2_QUEST_TRAVEL=1`. These are opt-in (the user runs
them on). The 2026-12-04 additions are on by default: `Game_POE2_QUEST_BLOCKERS`, `Game_POE2_MENTOR_CONTROLLER`,
`Game_POE2_INTERACTION_START` (`=0` turns each off).

## What this audit changed (2026-12-04)

| Change | Evidence | Switch |
|---|---|---|
| **Quest blockers.** The Grim Tangle's roots (4 × `QuestObjects/Four_Act1/GrimTangleRootsBlocking`, `1_6/Rooms/entrance_1.arm`), the memorial gate (3 × `1_7/Objects/GraveyardArenaDoorBlocker`, `arena_gate.arm`) and the Cemetery arena's exit gate (`1_7/Objects/GraveyardArenaExitDoor`, `arena(_flip).arm`, model `GraveyardExitGate.ao`) were never sent: the player walked through the roots before Una cleared them and out of the Cemetery before Lachlann's fight, and the exit gate was not drawn. They are server_only objects whose Positioned blocks by quest flag (GrimTangleRootsUnblocked, GraveyardKeysUsed, BitterGuyDestroyed). Now sent (quest-objects.json), and the server's walk estimate stops at their footprint (Chebyshev ≤ object_size: 6, 6, 3) while they block. The exit gate opens in place with BitterGuyDestroyed (its on_transition `open`). A blocker whose unblock flag this server cannot set in its configuration is not sent (the roots and the gate need O, the exit gate B or K) | Client: Positioned keys parsed by `0x141de43f0`; evaluated per entry by `0x141de0e60` (player flag test `0x141de0a20` against the entry's unblock byte), called from the collision test `0x141ee0180` on each query, so a flag set later opens the way at once. `Poe2QuestBlocking`, `InstanceSessionPoe2.QuestBlockers.cs` | `Game_POE2_QUEST_BLOCKERS` (on) |
| **Lachlann's click path.** His `.ot` has a client Function `bitterguy_interaction_start` (talking 1, ControlZone radius 15, `idle_01_01`) that no client script calls; his ControlZone `on_exit` undoes it. Shambrin (`MarakethTrader.ot`) has the same pair (`shambrin_interaction_start`). They are the only two `*_interaction_start` Functions of the build. The server now calls the NPC's one (S→C `0x2ba`) when its dialogue opens. Lachlann is also placed by the rooms as a monster type with a level (`arena_gate.arm`: `"Metadata/Monsters/NPC/BitterGuy@0"`, `entrance_grimtangle.arm`: `…BitterGuy@9`), which supports serving him as `"<Id>@<level>"` (wave of 2026-12-01) | `Poe2ClientFunctions.InteractionStart`, `InstanceSessionPoe2.Npcs.cs` (TalkTick) | `Game_POE2_INTERACTION_START` (on) |
| **HoodedMentorController link.** The fallen Hooded One's `create_transitioned` calls `controller.IfState( questcomplete, … )`; the controller (`1_4/Objects/HoodedMentorController`, server_only, Positioned/Transitionable/empty StateMachine) is placed by no room line. The server now spawns it at his cell and links the two as object variables: S→C `0x304` with an object value (`controller` on him, `mentor` on it). Decoded: the value reader `0x141e8d110` takes type 1 itself, u8 count, u8 1, count × u32 **little-endian** entity ids (an id not yet known is resolved when its object arrives, `0x141e81850`). An unprefixed script name compiles to opcode `0x1b` (`0x14273b230`), looked up by `0x142202c80`: locals, the object's own variables, its parents, then globals, so the variable set on him is found. The controller stays untransitioned: which flag makes the real server transition it (its questcomplete would hide him) is in no client file | `InstanceGealPoe2.SetValues`, `Poe2MentorController`, `InstanceSessionPoe2.ObjectLinks.cs` | `Game_POE2_MENTOR_CONTROLLER` (on) |
| The audit itself: `scripts/re/poe2/quest_audit.py` (setters per step); `quest_objects.py` writes the new types and each row's `"blocking"`; `ot_components.py` keeps the Positioned quest-flag keys | | |

Coverage lives in `QuestWalkthroughPoe2Tests` (Core) and the [metadata parser tests](../../scripts/re/poe2/test_ot_components.py).

## Act 1

### Reaching Clearfell (Quest 0, TheMiller)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 6 | The wounded man's words | SamuelDyingWords | G1_1 entry before MillerSeen | server fallback for the missing prologue, sent in the initial player flags |
| 5 | Kill the Bloated Miller | MillerSeen | the Miller's fight start (`Poe2QuestTriggers.SeenFlags`), B | works (tests: `BossesAct1Poe2Tests`) |
| 4, 3 | Miller slain; spend a passive point | MillerDefeated | the camp grants it (Auth enters the camp; quests.json "granted") | works (data) |
| 2 | Talk to the Blacksmith | MillerDefeated, Visited-G1_town | entering the camp | works (tests: `Act1QuestsPoe2Tests` Renly hidden until met, at the forge after) |
| 1 | Take Renly's reward | MillerRewardSeen | Renly / RenlyIntro option 1 (QuestReward) | works (tests: `QuestRewardWindowPoe2Tests`); live 2026-12-01 the official client opened the window for this offer |
| 0 | Complete | MillerRewardTaken | the pick in the reward window (offer TheMiller: Uncut Skill Gem) | works (tests: `QuestRewardWindowPoe2Tests`) |

### Secrets in the Dark (Quest 2, TreeOfSouls)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 44, 43 | To the Grelwood | TreeOfSoulsQuestReceived (+ Visited-G1_4) | Una option 13 (Quests); entering G1_4 | works (tests: `NpcSessionPoe2Tests`) |
| 42 | The Tree of Souls found; summon Una | TreeOfSoulsTreeSeen | – | open: no client file sets it (the in-tree Hooded One's ProximityTrigger only shows the title card) |
| – | The bound Hooded One | – | room line with fixed height z −192 (25d5e48); no option (NPCs 300 has none); bark 7704–7706 on approach | works (tests: `TreeOfSoulsReleasePoe2Tests`, `BarksPoe2Tests`); "only Goodbye" is the data's |
| – | Summon Una at the tree | UnaSummonAllySummoned (point's click) | 1_4 SummonAlly, O | works (tests: `Act1QuestObjectsPoe2Tests` tree summon point) |
| 41 | Gather the runes | UnaTreeQuestGiveSeen | the summoned Una's option 1 "Gather the Runes" (also the kneeling Una's), O | works (tests: `Act1QuestObjectsPoe2Tests`, `NpcDialoguePoe2Tests`) |
| 40–38, 36–34, 33–31, 27, 26 | The Red Vale received / runes seen / guardians' fight | TreeOfSoulsRedValeReceived, …RunesSeen, …FightActive | – | open: no row or `.ot` sets them; the tracker skips to the pick-up steps |
| 37, 35 | Activate the obelisks | TreeOfSoulsRedValeObeliskSeen | the first obelisk's click (1_5 QuestChestBase), O | works (tests: obelisks open in turn) |
| 28–25 | Collect the runes | TreeOfSoulsRedValeRunesPickedUp1–3 | the Runed Artifacts' held flags (each obelisk drops one), O | works (tests: `Act1QuestObjectsPoe2Tests` walkthrough). Open: an artifact left on the ground is lost when the character leaves or reconnects; its obelisk comes back open and drops nothing |
| 26 | Destroy the Rust King | TreeOfSoulsRedValeBossActive | the Rust King boss's fight start, B | works (tests: `BossesAct1Poe2Tests`); the Rust King out of the obelisks is not served (open) |
| 24 | Take the spikes from Renly | TreeOfSoulsRedValeRunesForged | Renly option 19 (the runes leave the inventory) | works (tests: `Act1QuestObjectsPoe2Tests`); needs all three, and a right-click on one does not forge them (its QuestItems row has no Script) |
| 23, 22 | Return to the Grelwood | TreeOfSoulsRunesTakenFromRenly | Renly option 20 (offer TreeOfSouls, direct: the Spikes, held flag) | works (tests: `QuestRewardWindowPoe2Tests` direct offer) |
| 21–16 | Stab the rune stakes | TreeOfSoulsRuneOne/Two/ThreeSpiked | each stake's click with the spikes (1_4 TreeOfSoulsNailStake1–3), O | works (tests: the three rune stakes) |
| 15 | Released; speak to Una | TreeOfSoulsMentorReleased | the third stake (Spikes used) | works (tests: release in place, `TreeOfSoulsReleasePoe2Tests`); live 2026-12-24 |
| – | The fallen Hooded One | – | placed (row 301), descends in place; created transitioned on a later visit; controller linked | **live** 2026-12-24 on 27491293, [without the controller link](poe2-npcs.md#the-release-on-the-10-client). Open: the controller's transition flag (questcomplete) |
| 14 | Return to Una in Clearfell | TreeOfSoulsReturnToUnaInClearfell | the kneeling Una's "The Wound" (option 4) or UnaHoodedOneInjured option 0 | works (data); `Act1QuestObjectsPoe2Tests` covers the kneeling Una's lines; "The Wound" live 2026-12-24 |
| 13 | Complete | UnaHoodedOneInjuredGoToGrimTangle | UnaHoodedOneInjured option 0 (camp) | works (data); live 2026-12-24 |

### The Mysterious Shade (Quest 4, ReviveHoodedMentor)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 55, 51 | Roots block the way | GrimTangleRootsSeen | – | open: no row or `.ot` sets it (the roots' own objects carry no flag) |
| 54–52 | Through the Grim Tangle | UnaHoodedOneInjuredGoToGrimTangle (+ Visited-G1_6 / GrimTangleEntranceSeen) | Una; entering G1_6 | works (data). GrimTangleEntranceSeen: open (the Grelwood's server-only `1_4/Objects/GrimTangleSeen` marker has no flag or radius in the files) |
| – | **The roots block the path** | until GrimTangleRootsUnblocked | 4 roots blockers (G1_6), O | **fixed** (were not sent; `QuestWalkthroughPoe2Tests`) |
| 50 | Speak to Una about the roots | UnaGrimTangleSummonAllySummoned | the 1_6 SummonAlly click, O | works (tests: the grim tangle summon point brings Una) |
| 49 | Roots cleared | UnaGrimTangleOpenRoots | the Grim Tangle Una's option 0 "Fey Spirits" (her song in place); its script also sets GrimTangleRootsUnblocked, 8 s after the song starts (NPCTalk 163 of 1.0: `Delay( 8.0, …SetQuestFlag )`). A player who left before that gets it on the next entry, as her option is not offered again (ours) | works (tests: sings in place, `QuestWalkthroughPoe2TestsSong`); the visual roots (`QuestObjects/Four_Act1/GrimTangleRoots`, open with UnaGrimTangleOpenRoots) are open: no room line of 1_6 or Grim Tangle tile places them |
| 48 | Find Lachlann's grave | Visited-G1_7 | entering G1_7 | works (data) |
| 47 | Bring the ring | RingOfTheCountHeld | the ring's held flag (Lachlann's boss drop), B | works (data; boss drops: `BossesAct1Poe2Tests`) |
| 46 | Una revives him | RingOfTheCountUsed | UnaHoodedOneInjured option 1 "Use Ring" (DirtyStateMachine: the convulse in place) | works (tests: use ring convulses in place) |
| 45 | Complete | UnaFindTheSeedSeen | UnaHoodedOneInjured option 4 | works (data) |

### Sorrow Among Stones (Quest 7, GraveyardFight)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 91 | Lachlann's request | BitterGuyQuestReceived | Lachlann's option 0 (script SetQuestFlag) | works (tests: `MonsterNpcPoe2Tests` a click talks) |
| – | **Lachlann's click** | – | a click walks up, his `bitterguy_interaction_start` (S→C `0x2ba`), then his options | **fixed** (the Function call; `QuestWalkthroughPoe2Tests`); his options showing for a `@level` type: to check live |
| 90, 75, 85, 80 | Tomb / Mausoleum nearby | BitterGuyTombNearby, BitterGuyMausoleumNearby | – | open: the rooms place server-only `TombProximityTrigger` / `MausoleumProximityTrigger` markers (no_serialise, no data); their flag and radius are server script |
| 89, 74, 84, 79 | Visit the Tomb / Mausoleum | Visited-G1_9 / Visited-G1_8 | entering | works (data) |
| 88, 73, 83, 78 | Asinia / Draven found | BitterGuyWifeSeen / BitterGuyHusbandSeen | the fights' start, B | works (tests: `BossesAct1Poe2Tests`) |
| 87, 72, 82, 77 | Pick up the key piece | …WifeDefeated / …HusbandDefeated | the bosses' deaths, B | works (tests) |
| 86, 81, 76, 71 | Key pieces held | GraveyardKey1Held, GraveyardKey2Held | the pieces' held flags | works (tests: memorial gate) |
| 70 | Gate opened; follow Lachlann | GraveyardKeysUsed | coming within 20 cells of the gate's blockers with both pieces (`Poe2QuestObjects.GateTriggers`), O; Lachlann's "The Gate" (option 12) sets BitterGuyGraveyardGateOpened | works (tests: near the memorial gate with both keys). The gate object itself (`GraveyardArenaDoor`) is placed by nothing in the build (open) |
| – | **The memorial gate blocks the arena** | until GraveyardKeysUsed | 3 blockers, O | **fixed** (sent; the walk estimate stops at them) |
| 69 | The reunion goes wrong | BitterGuyTransformationConversationHad | Lachlann option 7 (FinishNPCChat) | works (data); his transformation into BitterGuyBoss is the boss framework's (B) |
| 68 | Complete | BitterGuyDestroyed | Lachlann's boss's death (`BossesAct1` KillFlags), B or K | works (tests: `BossesAct1Poe2Tests` quest flags on death) |
| – | **The arena's exit gate** | until BitterGuyDestroyed | `GraveyardArenaExitDoor`, opens in place, B or K | **fixed** (sent, drawn, blocks, opens; `QuestWalkthroughPoe2Tests`) |
| – | Reward | offer GraveyardFight (Uncut Support Gem, level 8) | – | open: no NPCTalk row offers it and no other table names when it is given |

### The Trail of Corruption (Quest 9, TheExecutioner)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 105 | Through the Hunting Grounds | UnaFindTheSeedSeen | UnaHoodedOneInjured option 4 | works (data) |
| 104–102 | Hunting Grounds, Farmlands, Village | Visited-G1_11 / G1_13_1 / G1_13_2 | entering | works (data) |
| 101 | The Executioner spotted | ExecutionerSeen | the fight's start, B | works (tests) |
| 100 | Free the woman | ExecutionerSlain | his death, B or K | works (tests) |
| 99 | Talk to her | ExecutionerFemaleNPCFreed | – | open: no row or `.ot` sets it; Leitis is released by ExecutionerSlain (server rule, `Poe2QuestObjects.ServerRules`), O |
| 98 | She returns to Clearfell | ExecutionerFemaleNPCReturnToClearfell | Leitis option 1 (DirtyTransition: her portal in place), O | works (tests: Leitis leaves through her portal) |
| 97 | Complete (reward) | ExecutionerFemaleNPCIntroductionTown | the camp Leitis' option 1 (QuestReward, offer TheExecutioner: Uncut Skill Gem level 15) | works (data; reward window tested generically) |

### The Mad Wolf of Ogham (Quest 10, TheIronCount)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 113 | Leitis' request | LeitisIronCountQuestGivenSeen | the camp Leitis' option 2 | works (data) |
| 112 | The Manor | Visited-G1_15 | entering | works (data) |
| 111 | The Count spotted below | ManorSeenCountBelow | – | open: Count Geonor's `first_encounter` Function plays it on the client (S→C `0x2ba`, `/geal` test aid) but its trigger (the `CountFirstSighting` marker's zone radius) is a server script |
| 110, 109 | The arena; face him | IronCountArenaEntered, IronCountSeen | the fight's start (`SeenFlags`), B | works (tests) |
| 108 | Slain | IronCountKilled | his (and the Putrid Wolf's) death, B or K | works (tests: Count Geonor turns into the Putrid Wolf …) |
| 107 | Speak to the Hooded One | HoodedOneEndOfActGossipSeen | HoodedMentor option 6 / 7 | works (tests: `Act1QuestsPoe2Tests`) |
| 106 | Complete | TravelledToPlainsOfVastiri | HoodedMentor option 8: EnableWaypoint(G2_1), AreaTransitionTo(G2_1) with T; entering G2_1 grants it | works (tests: the travel east activates the Vastiri waypoint and travels only when switched on) |
| – | Reward | offer TheIronCount (Uncut Support Gem, level 15) | – | open: no NPCTalk row offers it |

### Act 1 gates

| Gate | Rule (data) | Server | Status |
|---|---|---|---|
| Camp → Clearfell (G1_2) and the Grelwood areas | WorldAreas RequiredFlags MillerDefeated | granted on entering the camp | works (data) |
| Grim Tangle → Cemetery (G1_7) | RequiredFlags UnaGrimTangleOpenRoots; the roots blockers until GrimTangleRootsUnblocked | blockers sent (O) | **fixed** |
| Cemetery → arena | the memorial gate blockers until GraveyardKeysUsed | sent (O) | **fixed** |
| Cemetery arena → Hunting Grounds (G1_11 …) | RequiredFlags BitterGuyDestroyed + GraveyardKeysUsed; the exit gate until BitterGuyDestroyed | sent (B or K) | **fixed** |
| Ogham Village → Manor (G1_14, G1_15) | RequiredFlags ExecutionerSlain | no object in the files gates it | works (data) |
| Root Hollow (G1_10) | RequiredFlags IronCountKilled | – | works (data) |
| Waypoints | an area's waypoint activates when walked up to; the World panel lists the activated ones | `InstanceSessionPoe2.Quests.cs` | works (live, wave 27) |
| Note | entering an area grants its RequiredFlags (`Poe2LaterQuests.Granted`, for characters Auth drops in): an exit the client lets through skips the steps those flags stand for. The blockers above are what holds a player back in the official game too | | open: whether the official server refuses a transfer into an area whose RequiredFlags the character lacks is not in the client files |

## Act 2 (L; not seen live)

### Earning Passage (Quest 16, CaravanRescue)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 120 | Speak to the Hooded One | Visited-G2_1 | entering G2_1 | works (data) |
| 119 | Find a caravan | HoodedOneDockA2Intro | HoodedMentorDock option 0 | works (data) |
| 118 | Hyenic raiders | MarakethMysticVastiriOutskirtsIntroHeard | MarakethVastiriOutskirts option 0 | works (data) |
| 117, 116 | Rathbreaker seen / defeated | RathbreakerSeen, RathbreakerDefeated | his fight and death, B + L | works (tests: `Act2And3QuestsPoe2Tests`) |
| 115 | Enter the caravan | …ArduraCaravanUnlocked | MarakethVastiriOutskirts option 1 | works (data) |
| 114 | Complete | Visited-G2_town | entering | works (data) |

### The Trail of Corruption (Quest 17, OpenTheDesertGates)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 163, 162 | Boarded; speak to the Hooded One | Visited-G2_town, HoodedOneA2OurNextMoveOneSeen | entering; HoodedMentorCaravan option 0 | works (data) |
| 161, 160 | Consult Asala; scouts | CaravanMatriarchSeen, AsalaA2PursuingTheBeastSeen | Asala's met flag / option 0; MatriarchCouncil option 2 | works (data) |
| 159, 150 | The Halani Gates closed | LockedGateSeen | Risu option 1 (RisuCaravan / RisuCouncil) | works (data); the gates' own sighting is not served |
| 158–155 | Mawdun Quarry, Mine | AsalaClosedGatesChatSeen, Visited-G2_10 / G2_10_2 | MatriarchCouncil option 6 / 23; entering | works (data). A2FoundryEntranceSeen (156): open, no setter in the files |
| 154, 153 | Rudja seen / defeated | RudjaFoundrySeen, RudjaFoundryDefeated | his fight and death, B + L | works (tests: quest bosses set seen and kill flags) |
| 152, 151 | Question the defector | DefectorTalkedToAtGates | Risu option 0 script | works (data) |
| 149–147 | Traitor's Passage | RisuRevealedTraitorsPassage, AsalaResponseAboutBurialSpiresSeen, Visited-G2_2 | Risu option 2; MatriarchCouncil option 8; entering | works (data) |
| 146–143 | The Halani Gates' mechanisms | Visited-G2_3; G2_3FirstGateOpened, …SecondGateOpened, …ThirdGateBrokenSeen | entering; – | open: the gate mechanisms (`QuestObjects/Four_Act2/Gates/Gate1–3`, `Switch`, the moving caravan) are not served and no client file names those flags; their order and conditions: [poe2-halani-gates.md](poe2-halani-gates.md) |
| 142, 141 | Jamanra; the sandstorm | OpenTheDesertGatesSeenBoss, DesertSandstormSeen | his first fight (`Poe2LaterQuests`), B + L | works (tests) |
| 140, 139 | Recreate the Horn | ZarkaHornQuestGiven, AsalaA2HornOfVastiriQuestGiveSeen | granted entering Keth / the Badlands / the Valley; MatriarchCouncil option 11 | works (data) |
| 138 | Everything provided | EyeOfTheTitanUsed, EssenceOfTheWaterGodUsed, MastodonTusksUnavailable | Zarka's QuestReward options 19–21 (the items handed over) | works (tests: giving Zarka the flame ruby) |
| 137 | The Horn | AncientGateKeyHeld | the key's held flag (Zarka's direct offer) | works (data) |
| 136 | Back in the sandstorm | InSandstormTown | – | open: the caravan's `2_town/Objects/ClearSandstorm` object reads it (required_quest_flag) but nothing names its setter |
| 135 | The sandstorm dispelled | SandstormHornUsed | granted entering G2_8 / G2_9 | works (data); the Horn's use on ClearSandstorm (its client Function `ClearTheSand` via `globals.clearsandstorm.CallOnClient`) is not served (open) |
| 134–131 | Deshar, the Spires | MatriarchSpiresGossipSeen, Visited-G2_8 / G2_9_1 / G2_9_2 | MatriarchCouncil option 16; entering | works (data) |
| 130–128 | Jamanra flees; Tor Gul | PerennialKingFleeSeen, GiantSkeletonSnakeBossSeen / …Defeated | the fights, B + L | works (tests) |
| 127, 126 | The Dreadnought | MatriarchGrantedArea_G2_12_1, Visited-G2_12_2 | MatriarchCouncil option 18; entering G2_12 | works (data) |
| 125, 124 | Defeat Jamanra | PerennialKingFinalSeen, A2PerennialKingSlain | the final fight and death, B + L | works (tests) |
| 123 | Going the wrong way | EndOfA2GoingWrongWay | – | open: no setter in the files |
| 122 | Speak to the Hooded One | HoodedOneA2Revealed | HoodedMentorReveal options 3 / 4 | works (data) |
| 121 | Complete | TravelledToAct3 | granted entering G3_1 | works (data) |

### The City of Seven Waters (Quest 18, BurnTheWaterGoddess)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 185–182 | Keth, the Lost City, the Shrines | AsalaA2HornOfVastiriQuestGiveSeen, Visited-G2_4_1/2/3 | MatriarchCouncil option 11; entering | works (data) |
| 181, 180 | Azarian seen / killed | ForsakenSonSeen, ForsakenSonKilled | his fight and death, B + L | works (tests: quest bosses' flags) |
| 179 | Her plea | WaterGoddessPleaMade | the Water Goddess' options 2 / 3 | works (data) |
| 178, 177 | Burn her; the Essence | WaterGoddessBurned, WaterGoddessEssenceDropped | "Ignite the Goddess" (below) | works (tests), with `Game_POE2_QUEST_OBJECTS=1` and `Game_POE2_LATER_ACTS=1`; not seen live |
| 176 | Return to the caravan | EssenceOfTheWaterGodHeld | the Essence's held flag | works (tests) |
| 175, 174 | Reward | EssenceOfTheWaterGodRewardSeen / …Taken | Zarka option 20; the offer | works (data) |

**The burning** (build 27491293; `Poe2LaterQuests.GoddessBurn`). The tracker and her options' script speak of the
Everburning Cinders (`QuestObjects/Four_Act2/WaterGoddess_Fire`), but none of 24 generated Buried Shrines levels places
them. Each places one `QuestObjects/Four_Act2/WaterGoddess_BurnInteract` ("Ignite the Goddess") on the goddess instead, a
room line of `2_4_2/Rooms/Unique/boss_01.arm`.

- From the files: the object is not targetable until it transitions, and its interaction distance is 32. The goddess'
  `burned` state plays `burn_01` (10 s) and leaves her charred; she stands on an altar, 25 cells from walkable ground.
- Ours: her plea transitions the object; the click sets WaterGoddessBurned and removes it; the Essence falls when `burn_01`
  ends, on the first walkable cell from her towards the player, once they are within 50 cells, and sets
  WaterGoddessEssenceDropped. An Essence never picked up falls again on a later visit; one the character has had does not.
- Open: `drop_item` and `late` of her states and the `WaterGoddessFailed` object beside her are not used. The level's tiles
  place her twice on one cell (WaterGoddessUnnamed, WaterGoddessNamed) and both are served; no file says when one replaces
  the other.

### A Theft of Ivory (Quest 19, StealTheMastodonTusks)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 193–191 | The Badlands, the Bone Pits | AsalaA2HornOfVastiriQuestGiveSeen, Visited-G2_5_1 / G2_5_2 | option 11; entering | works (data) |
| 190, 189 | Ekbab and Iktab | MastodonTusksBossSeen, MastodonTusksBossKilled, BonePitsNecromancerBossKilled | their fights and deaths, B + L | works (tests: quest bosses' flags) |
| 188–186 | The Tusks to Zarka; reward | MastodonTusksHeld, …RewardSeen, …RewardTaken | the drop's held flag; Zarka option 21; the offer | works (data) |

### A Crown of Stone (Quest 20, PryTheFlameRuby)

| n | Step | Needs | Set by | Status |
|---|---|---|---|---|
| 173, 172 | The Valley of the Titans | AsalaA2HornOfVastiriQuestGiveSeen, Visited-G2_6 | option 11; entering | works (data) |
| 171 | The Ancient Seals | TitanValleySealActivated | – | open: the seals (`2_6` AncientSeal objects) are not served; no client file names the flag |
| 170, 169 | The Titan Grotto | TitanGrottoEntranceOpen, Visited-G2_7 | granted entering G2_7; entering | works (data); the grotto is reachable without the seals (open, as above) |
| 168, 167 | Zalmarath | FlameRubyBossSeen, TitanQuestBossKilled | the Rite of Flame fight and death, B + L | works (tests: quest bosses' flags); the altar that invokes the Rite is not served |
| 166–164 | The Flame Ruby; reward | FlameRubyHeld, EyeOfTheTitanRewardSeen / …Taken | held flag; Zarka option 19; the offer | works (tests: giving Zarka the flame ruby) |

### Act 2 gates

| Gate | Rule (data) | Status |
|---|---|---|
| The caravan's stops | WorldAreas RequiredFlags (RisuRevealedTraitorsPassage, ZarkaHornQuestGiven, SandstormHornUsed, GiantSkeletonSnakeBossDefeated …); the caravan travels by its stops (S→C `0x143`, `Poe2Travel`) | works (data) |
| The caravan's ramps | `2_town/Objects/CaravanBlocker` (block CaravanStopping), `CaravanBlocker2` (unblock A2PerennialKingSlain) and `CaravanUnblocker` (block_all Visited-G3_1), object_size 10, all at (386, 351) of `town_Worship.arm`, across the whole side ramp. They are `no_serialise` without `server_only`: the client makes them itself and the server must not send them. The side ramp is open from A2PerennialKingSlain until Visited-G3_1 and leads down to the Hooded One's reveal ((378, 800)). MiniQuestStates row 13 ("Sin Reveal") has the same two flags, and the client lowers the ramp for its scene | works with `Game_POE2_LATER_ACTS=1` (tests; seen live on 1.0): the server's walk holds the blockers (`Poe2QuestBlocking.Held`), the town is entered in the reveal's scene (S→C `0x1e`, and `0x134` for later changes, 1.0 only) while they leave the ramp open (`Poe2Travel.SideRampOpen`), and the way out to the parked stop is always the council ramp's. CaravanStopping is never set ([poe2-client-messages.md](poe2-client-messages.md), the caravan's stop travel) |
| The Halani Gates (G2_3) | two blocker doors on the bridges ([poe2-halani-gates.md](poe2-halani-gates.md)) | open (not served) |
| The Titan Grotto (G2_7) | RequiredFlags TitanGrottoEntranceOpen (the seals) | open: granted on entering |

## Regenerating

```bash
python scripts/re/poe2/quest_audit.py             # Act 1 and Act 2 (Quest rows 0–25)
python scripts/re/poe2/quest_audit.py 7,10        # chosen Quest rows
```

It reads `data/poe2/server-objects*.json`, `quest-objects.json`, `quests.json`, `bosses*.json` and the PoE2 server code's
string literals, and needs `POE2_BUNDLES` for QuestStates / QuestFlags. Rerun `quest_objects.py` first for the 2026-12-04
types (`QUEST_OBJECTS_OUT` writes elsewhere to compare).
