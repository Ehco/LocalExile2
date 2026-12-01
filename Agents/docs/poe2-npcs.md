# PoE2 NPCs and their dialogue (Steam build 26744644)

What decides which NPC stands where, which options its dialogue offers, and what each option does on our server, with
a status per NPC. The wire is in [PORTING-POE2.md](../../PORTING-POE2.md) wave 27 (S→C `0xa3`, C→S `0xa1` / `0xa4`)
and the later waves it names; the code is `InstanceSessionPoe2.Npcs.cs`, `ServerObjectPoe2.cs`,
`Poe2ServerObjects.cs` and `scripts/re/poe2/server_objects.py` (which writes `data/poe2/server-objects.json`).

## Which object, which options

- **The object.** A room places an NPC by its NPCs.datc64 `Id`. The client's object-type register files every NPCs row
  under its Id on the `.ot` its `Metadata` column names (row `+0x10`; PoE1's [17](protocol/17-npcs.md) §2 "Types
  without an .ot", PoE2's GameObjectRegister `0x141e83130`, PORTING-POE2.md wave 68). So the server creates the object
  under the Id (its `0x2f7` type) with the components of the Metadata `.ot`. `server_objects.py` does that since
  2026-12-01 (`ot_of`; the row's `"ot"`): before, an Id without an `.ot` of its own was dropped, which left out the
  Grelwood's kneeling Una (`Metadata/NPC/Four_Act1/UnaTreeSummonKneeling` → `Metadata/Monsters/NPC/UnaTreeSummonKneeling.ot`)
  and Clearfell's notice (`ClearfellPosting3` → `Metadata/NPC/Info/StoryGlyphBase.ot`).
- **The options.** The client builds the option list itself (`0xa3` mode `0xff`) from the NPCTalk rows of the NPC's
  NPCs row; a row with none takes its **base** row's (NPCs column `_10`, a row pointer at `+0x66`: RenlyIntro → Renly,
  RisuCaravan → RisuCouncil), and a row with neither has no option. An option shows when the player has every flag of
  NPCTalk `_3` and none of `_4`; the server refuses an option the flags exclude. `server_objects.py` copies the base's
  rows into the variant and names the source (`"talkFrom"`: the own Id, the base's, or null for none).
  - Live 2026-12-01: the Grelwood's Hooded One in the Tree of Souls (`HoodedMentorOldForestInTree`, row 300: no NPCTalk
    rows, no `_10`, no NPCAudios) opened with no option. The client is right: he has none in the data. The server
    gave him the camp Hooded One's options by the earlier rule (the longest type Id prefixing his), which the client
    does not use; that rule is kept only for a `server-objects.json` written before `"talkFrom"` (the Gateway says so
    at start: rerun `python scripts/re/poe2/server_objects.py`).
  - **The Hooded One in the tree: every source searched.** No NPCTalk row has NPCKey 300 or 301 (the fallen one), and
    neither row has a `_10` base or NPCAudios. Every other Hooded One row (279–282, 351–355, 386–392, 528–533, 578, 579,
    612, 618, 636, 637, 723, 725, 751, 757, 767) belongs to the camp, a later act or an interlude, and none is placed
    in the Grelwood (G1_4 capture). His only lines are NPCTextAudio 7704–7706 `HoodedOneHelpWild1–3` ("Mortal!
    Please...!", "Help me...!", "Free me...!", NPCs [300]); no NPCTalk row, no `.ot` script and no Script2 names them
    (his `.ot` only plays idle_tree_01, `DisableHighlighting()`, the release interlude, and a ProximityTrigger that shows
    the "Tree of Souls" title card until the release; build 26744644 has no `.otc` for him; the room's
    `HoodedMentorController` is server_only with an empty StateMachine). The real server must play them (as barks):
    which S→C message plays an NPCTextAudio is not known, so they are not sent. 7707–7709 (`HoodedOneReleasedTalk`,
    `…GiveQuest`, `…OldForestWildDepart`, NPCs [301, 279]) are no NPCTalk row's either. poe2db's Secrets in the Dark
    lists no Hooded One line; its step 3 is "Find the Tree of Souls … Summon Una and ask her for advice".
  - **The tree's talk is Una's, summoned there** (wave 102's quest objects, `Game_POE2_QUEST_OBJECTS=1`; since
    2026-12-01). `tree_of_souls.arm` places the "Summon Una" point `Metadata/Terrain/Gallows/Act1/1_4/Objects/SummonAlly`
    (G1_4 (1255, 539), model `player_portal/rig.ao`; Render `ControllerObjectDisplayTextSummonUna`, Preload
    `Metadata/NPC/Four_Act1/UnaTreeSummon`, MinimapIcon `hide_flag = "UnaSummonAllySummoned"`, `visible` 0 with
    TreeOfSoulsMentorReleased). It was not served. A click sets `UnaSummonAllySummoned` (QuestFlags 3849), the point
    goes (`activated` 1) and Una (NPCs row 286 `UnaTreeSummon`, created under that Id with
    `Metadata/Monsters/NPC/UnaTreeSummon.ot`'s components and its one shared timer, `stabthetree`) appears at the
    point's cell, `spawned` 1 (created for the character only from that flag on: she has no room line and no
    serialisation_start_flag). Her NPCTalk rows 151–161, each for its flags: "The Hooded One" (151, Gossip,
    NPCTextAudio 9759 UnaNewTreeQuestGive "This shade... Is it... still alive? … only ancient runes can break it",
    until the release), "Gather the Runes" (152, Quests, FinishNPCChat: UnaTreeQuestGiveSeen, 9761 the Red Vale),
    "Gather more Runes" (153, with TreeOfSoulsRedValeRunesPickedUp), "Forge the Runes" (154, with …AllRunesPickedUp),
    "The Wound" (155, after the release), "The Red Vale" (156), "The Tree of Souls" (157/158 with the spikes, 159
    family gossip), "Shadowed Dreams" (160, 7537 UnaOnHoodedOneInTree, until the release), "Agnar" (161, after
    UnaTreeIntroSeen). Her `.ot` then does the rest on the client: `usethespikes` 1 (TreeOfSoulsRedValeRunesForged)
    calls out after 30 s, `spikesused` 1 (TreeOfSoulsRuneSpiked) "Good. Now the others!", `walk` 1
    (TreeOfSoulsMentorReleased) walks her to the kneeling Una, who takes over. Not derived: the delay before
    `spawned` 1 (she is created in it, so her portal_exit_01 is not played).
  - The kneeling Una (row 287) the room places beside the tree is hidden and untargetable until
    `TreeOfSoulsMentorReleased` (`spikesused` 1; her `.ot`'s `on_or_create_state_spikesused_*`), then offers "The
    Wound" (option 4: `TreeOfSoulsReturnToUnaInClearfell`, which makes her and the fallen Hooded One invisible again)
    and her gossip. Her rows 141–150 are the summoned Una's (the same options and texts).
- **Flags.** NEVER_SET is the table's "no flag": never set as an option's start flag (the story glyphs' QuestFlags1)
  nor as its finish flag.

## What an option does

By NPCTalkCategory and the row's Script (`ChooseTalk`):

| Category | Server |
|---|---|
| Gossip | sets the start flags, plays the talk (`0xa3` with the index); Continue (`0xa4`) sets the finish flag and lists the options |
| Quests | as Gossip, but the start flags are set when the talk is accepted (`0xa4` at its end); a Script with `FinishNPCChat()` ends the chat at once with both flags and runs `EnableWaypoint`, `AreaTransitionTo` (`Game_POE2_QUEST_TRAVEL=1`) and `ForceInteractWithNPC` |
| QuestReward | the offer's quest item, or the reward window (`Game_POE2_REWARD_WINDOW=1`); the quest waves |
| BuyItems | the buy window (`0xaf`) on the NPCShop's stock (waves 41, 71) |
| SellItems | "Disenchant Items": the NPC sale (`0xd9`), paid in shards (wave 71) |
| IdentifyItems | `triggerer.IdentifyItems()`: every unidentified magic, rare or unique item of the main inventory is identified (replaced, `0xde`), free, then the options again (`0xa3` `0xff`, as PoE1's server answers the same row). The script's `SendSoundEffect(IdentifyAll)` is not sent (its PoE2 message is not known) |
| Music | `FinishNPCChat()`: ends the chat (the interlude is the client's Script2) |
| RespecPassivePoints, CurrencyExchange, ChangeAscendancy, SelectHideout, RespecAtlasPassivePoints | `SendOpenScreen(…)` + `FinishNPCChat()`: ends the chat; the screen (`0x98` with the client's screen kind) opens only with `Game_POE2_OPEN_SCREENS=1` (wave 102, not seen live) |
| BuySanctumRelics | no script: plays as a talk (the relic shop is not built) |

## Per NPC

Act 1, the types `server-objects.json` holds (captures of G1_town, G1_2, G1_3, G1_4). "Shown" is the `visible`
state's rule (the client hides the others); "Options" counts the NPCTalk rows by category.

| NPC (type) | Area | NPCs row | Options from | Options | Shown | Status |
|---|---|---|---|---|---|---|
| Renly | camp | 275 | own | Gossip 17, Quests 6, QuestReward 4, BuyItems 1 | until IronCountKilled | live: talks, quests, the Miller's reward, the shop |
| RenlyIntro | camp gate | 277 | Renly (`_10`) | as Renly | until Met-Renly (transition) | live (2026-11-29, the Devourer quest) |
| RenlyAfterIronCount, RenlyVisitedAct2 | camp | 276, 278 | Renly (`_10`) | as Renly | IronCountKilled; Visited-G2_1 | not seen live |
| Una | camp | 283 | own | Gossip 16, Quests 4, Music 3, QuestReward 1, BuyItems 1, SellItems 1 | until TreeOfSoulsMentorReleased | live: talks, the lute, the shop, Disenchant |
| UnaAfterHealHoodedMentor, UnaAfterIronCount, UnaVisitedAct2 | camp | 284, 285, 290 | Una (`_10`) | as Una | UnaFindTheSeedSeen; IronCountKilled; Visited-G2_1 | not seen live |
| UnaHoodedOneInjured | camp | 289 | own | Gossip 12, Quests 7, QuestReward 1, BuyItems 1, SellItems 1 | TreeOfSoulsMentorReleased until UnaFindTheSeedSeen | not seen live ("Use Ring" hands over to the Hooded One, `ForceInteractWithNPC`) |
| Finn | camp | 291 | own | Gossip 16, Quests 2, QuestReward 1, BuyItems 1, CurrencyExchange 1 | until TreeOfSoulsMentorReleased | live: talks, the gamble shop; Currency Exchange ends the chat (screen behind the switch) |
| FinnHoodedMentorInjured | camp | 294 | own | Gossip 14, Quests 2, QuestReward 1, BuyItems 1, CurrencyExchange 1 | TreeOfSoulsMentorReleased until UnaFindTheSeedSeen | not seen live |
| HoodedMentor | camp | 279 | own | Gossip 7, Quests 3, IdentifyItems 1, RespecPassivePoints 1 | UnaFindTheSeedSeen until IronCountKilled | Identify Items fixed 2026-12-01 (it played an empty talk); Refund Passives behind the switch; "Follow the Beast's trail" travels with `Game_POE2_QUEST_TRAVEL=1` |
| HoodedMentorAfterIronCount, HoodedMentorVisitedAct2 | camp | 280, 282 | HoodedMentor (`_10`) | as HoodedMentor | IronCountKilled; Visited-G2_1 | not seen live |
| HoodedMentorInjured | camp | 281 | own | Quests 2, Gossip 1, IdentifyItems 1, RespecPassivePoints 1 | TreeOfSoulsMentorReleased until UnaFindTheSeedSeen | not seen live |
| ExecutionerFemaleNPCTown (Leitis) | camp | 317 | own | Gossip 7, Quests 1, QuestReward 1 | ExecutionerFemaleNPCReturnToClearfell | not seen live |
| HoodedMentorOldForestInTree | Grelwood, Tree of Souls | 300 | none | none (the data's; barks 7704–7706 not sent) | until TreeOfSoulsMentorReleased (transition) | live 2026-12-01: no option, as the data says; the tree's talk is the summoned Una's |
| UnaTreeSummon (summoned) | Grelwood, Tree of Souls | 286 | own | Gossip 7, Quests 4 | from UnaSummonAllySummoned (the "Summon Una" point, 1_4 SummonAlly); hidden from TreeOfSoulsMentorReleased (walk 1) | served since 2026-12-01 with the quest objects (regenerate `quest-objects.json`); not seen live |
| HoodedMentorOldForest (fallen) | Grelwood | 301 | none | none | released 1 with TreeOfSoulsMentorReleased; never targetable (its `.ot`) | not placed: its Preload is not written (the client builds no Preload component; adding it is wave 75's bosses' rule) |
| UnaTreeSummonKneeling | Grelwood, Tree of Souls | 287 | own | Gossip 6, Quests 4 | TreeOfSoulsMentorReleased until TreeOfSoulsReturnToUnaInClearfell | placed since 2026-12-01 (regenerate `server-objects.json`); not seen live |
| ClearfellPosting3 ("Notice of Criminality") | Clearfell | 306 | own | Gossip 1 (its text, NPCTextAudio 7619) | always | placed since 2026-12-01; not seen live |

Not in this file: the townspeople (Doodads the client draws itself), DogTrader_Entrance (client-only),
`FarrowTreeOfSoulsSummon` (an Expedition object with a Preload, serialised only from `ExpeditionQuestCatacombsUnlocked`).
The quest objects of wave 102 (`quest-objects.json`: Leitis in the Red Vale, Una at the Grim Tangle) are the quest
waves'. Una at the Grim Tangle is created as `Metadata/Monsters/NPC/UnaGrimTangleSummon`, the `.ot` path, where the
NPCs row's Id is `Metadata/NPC/Four_Act1/UnaGrimTangleSummon`: by the register above the client keys her options on the
Id, so she may open with none (not seen live).

**Past Act 1** (`server-objects-later.json`, `Game_POE2_LATER_ACTS=1`, not seen live): 161 more NPC types of the
Act 2–4 and interlude towns, with their own NPCShop rows (wave 99). With `"talkFrom"` read strictly, four variants
lose options the prefix rule gave them and the client does not offer (no rows, no `_10`): AlvaZigguratEncampmentPast,
KaruiElderTavakaiBoat (`_10` is itself), BoatCaptainFemale_A4Boss, DjinnOrderInjured. The file predates `ot_of`:
regenerate it (`POE2_EXTRA_OBJECTS=<types> python scripts/re/poe2/server_objects.py`, HANDOFF-POE2.md step 10) to add
the later NPCs placed under an Id without an `.ot` of its own.

## Open

- What the real server does on a click on an NPC with no option (the tree's Hooded One): we open the dialogue
  (`0xa3` `0xff`) and the client shows it empty. The NPC component's "has dialogue" byte (sent 1) may be what the real
  server clears; not found in build 26744644. His barks (NPCTextAudio 7704–7706) need the S→C message that plays an
  NPCTextAudio on an object, not yet found.
- `TalkReach` 6 cells is ours; NPC.ot's InteractionAction has `interaction_distance_override = 15` (unit not checked).
- The IdentifyAll sound and an "items identified" chat line (PoE1 sends ClientStrings `IdentifyItemsChatMessage`).
