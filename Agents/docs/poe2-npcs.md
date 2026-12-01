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

Act 1, the types `server-objects.json` holds: the captures' (G1_town, G1_2, G1_3, G1_4) and, since 2026-12-01, the
ones the Gateway's generation places in the other Act 1 areas (`server_objects.py` runs `lg.ps1 poe2 objects`, every
Act 1 area; a type counts when it is under `Metadata/NPC/` or `Metadata/MiscellaneousObjects/` or is an NPCs row's Id).
"Shown" is the `visible` state's rule (the client hides the others); "Options" counts the NPCTalk rows by category.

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
| Story glyphs: HusbandEntranceGlyph "Draven's Dictum", WifeEntranceGlyph "Asinia's Proclamation", LostSonGlyph "Sorrowful Memoriam", LostDaughterGlyph "Grieving Epitaph" | Cemetery (G1_7, generated) | 671, 672, 673, 674 | own | Gossip 1 each | always | placed since 2026-12-01 (regenerate `server-objects.json`): before, no generated area's NPC had a row; not seen live |
| CanopyGlyph1 "Notice of Amnesty", HuntingGroundsSignpostGlyph "Ogham Village" | Hunting Grounds (G1_11) | 313, 964 | own | Gossip 1 each | always | as the Cemetery's glyphs |
| ManorGlyph1–3, ManorJournalGlyph1–2 ("Count's Orders", "Count's Decree", "Brutal Orders", "Geonor's Journal" ×2) | G1_14 (glyphs), Ogham Manor G1_15 (journals) | 320–324 | own | Gossip 1 each | always | as the Cemetery's glyphs |
| UnaGrimTangleSummon | Grim Tangle (G1_6), summoned at the 1_6 SummonAlly | 288 | own | Quests 2, Gossip 4 | from UnaGrimTangleSummonAllySummoned | quest object; created under her NPCs Id since 2026-12-01 (before: the `.ot` path, no NPCs Id, so no option); regenerate `quest-objects.json` |
| BitterGuy ("Lachlann the Lost") | Cemetery (G1_7) | 299 (Id `Metadata/Monsters/NPC/BitterGuy`) | own | Gossip 9, Quests 4 (incl. "Family Reunion", "The Gate") | `visible` 1 | **not served**: a monster-shaped NPC (Stats, ObjectMagicProperties, Buffs, Life, Inventories, Actor, Monster, NPC, InteractionAction, ControlZone, SectorEvents, a shared timer `idle_talking_timer`; MonsterVarieties row 198). Neither the server-object writer nor MonsterObjectPoe2 writes that list, and a monster's click attacks. The gate opens by its blockers instead (Poe2QuestObjects) |
| TormentNPC ("Delwyn") | Hunting Grounds (G1_11) | 693 (Id `Metadata/Monsters/NPC/Torment/TormentNPC`) | own | Gossip 14, Quests 2 | – | **not served**, as Lachlann (Monster components with NPC, InteractionAction, MinimapIcon; MonsterVarieties row 2274) |

Not in this file: the townspeople (Doodads the client draws itself), DogTrader_Entrance (client-only),
`FarrowTreeOfSoulsSummon` (an Expedition object with a Preload, serialised only from `ExpeditionQuestCatacombsUnlocked`).
The quest objects of wave 102 (`quest-objects.json`: Leitis in Ogham Village, the two summoned Unas) are the quest
waves'. Every summoned NPC is created under its NPCs Id with its Metadata `.ot`'s components, as the room-placed ones.

**Past Act 1** (`server-objects-later.json`, `Game_POE2_LATER_ACTS=1`, not seen live): the NPC types of the Act 2–4
and interlude areas and of the endgame hub, with their own NPCShop rows (wave 99). With `"talkFrom"` read strictly,
four variants lose options the prefix rule gave them and the client does not offer (no rows, no `_10`):
AlvaZigguratEncampmentPast, KaruiElderTavakaiBoat (`_10` is itself), BoatCaptainFemale_A4Boss, DjinnOrderInjured.
`POE2_EXTRA_OBJECTS=later python scripts/re/poe2/server_objects.py` writes it from the generation itself
(`lg.ps1 poe2 objects later`: every area the Gateway serves past Act 1 and the hub `G_Endgame_Town`): 230 types
against the 186 of the file written from a hand-made type list, which had left out the whole endgame hub (Doryani
413/412/414/416, Alva 624, Zelina 626, Zolin 627, Dannig 630, the catatonic Hooded One 637, Makoru 966, Farrow 207),
Act 3's FriendlyCauldronCrone and glyphs, Act 4's arena totems, the interlude's DromionLey and glyphs, and the Act 2
caravan's map table (NPCs row 329 `2_town/Objects/MapTable`, 18 Quests options with no script: served as talks; what
its options do in the real game is not known).

## Against the wiki (2026-12-01)

Each NPC page of poe2wiki.net (wikitext through its `api.php`; the HTML pages are behind a bot check) and poe2db.tw's
The Hooded One page, option by option, against the NPCTalk rows (`DialogueOption`; NPCTalk index `tN` = the table row)
and what the server places. "Served" needs the regenerated `server-objects.json`, `server-objects-later.json` and
`quest-objects.json` (HANDOFF-POE2.md step 10) and, past Act 1, `Game_POE2_LATER_ACTS=1`.

| NPC | Options on the wiki | Data (NPCs row: NPCTalk rows) | Served? | Status / fix |
|---|---|---|---|---|
| Renly | Introduction, Clearfell, Ogham, The Miller, Fatherhood, The Grelwood, Finn, Twisted Animals, The Devourer (+ complete), Secrets in the Dark (the spikes), The Hooded One, Cemetery of the Eternals, The Village, Una's Music, Count Geonor | 275: t65–t92, every one (The Devourer t81, Devourer Slain t82, Runed Spikes / Take the Runed Spikes t84/t85, Count Geonor t79), plus Home, The Count, Onwards, Death of the Count, Renly's Tools, Tools Found, the rewards, Buy or Sell | yes (camp capture; variants by `_10`) | complete |
| Una | Introduction, Clearfell (start / later), Renly, Home, The Devourer, The Hooded One, The Grelwood, Finn, Cemetery of the Eternals, Secrets in the Dark (4 steps), Agnar, The Lost Lute, songs | 283: t93–t118 (Secrets in the Dark t106/t107, the three songs t111–t113, Ervig ×2) | yes | complete |
| Una (injured Hooded One) | The Count's Binding, The Mysterious Shade ("You found the ring!": Count Lachlann's Ring), The Seed, Find the Seed | 289: t119–t140 | yes | complete |
| Una (Tree of Souls) | The Red Vale, The Tree of Souls, The Wound, Secrets in the Dark (The Hooded One) | 286 (summoned): t151–t161; 287 (kneeling): t141–t150 | yes (quest objects; the kneeling one by the capture) | complete since the summon point (Hooded One fix) |
| Una (Grim Tangle) | Fey Spirits, The Grim Tangle, Spirits of the Grelwood, Ervig | 288: t162–t167 | **fixed**: created under the `.ot` path, which is no NPCs Id, so the client had no options; now under her Id `Metadata/NPC/Four_Act1/UnaGrimTangleSummon` (her `.ot`'s PlayTextAudio names it) | regenerate `quest-objects.json` |
| Finn | Introduction, Renly, Survival (+ after Devourer), Home, The Red Vale, Count Geonor, The Hooded One, Ominous Altars | 291: t187–t207; 294 (injured Hooded One): t168–t185 | yes | complete |
| Finn (Hunting Grounds, Freythorn) | Ominous Altars start / Freythorn ("Talk to Finn … in Hunting Grounds") | 292: t208–t209; 293: t210–t212 | **no**: no room line, tile object or point of G1_11 / G1_12 (seeds 1–6) places FinnHuntingGrounds or FinnCanopy (generated, seeds 1–6) | not derivable yet (his `SetStateTo(depart, 1)` scripts suggest a spawned NPC); the camp Finn's t202 still gives the quest |
| The Hooded One (camp) | Identify Items, Refund Passives (function); Act 2–3 options under the later NPCs | 279: t278–t289; 281: t290–t294 | yes; Refund Passives opens the tree (`Game_POE2_OPEN_SCREENS`) | complete |
| The Hooded One (Grelwood tree) | "first met in The Grelwood"; poe2db: barks HoodedOneHelpWild1–3, HoodedOneReleasedTalk | 300: none; NPCTextAudio 7704–7709 | no option, as the data; the barks are not sent | the Hooded One fix (the tree's talk is the summoned Una's); the S→C message that plays an NPCTextAudio is still unknown |
| Leitis | (no options listed) | 317: t226–t234; 318 (Ogham Village): t224–t225 | yes (camp; quest object in G1_13_2) | complete |
| Mortimer | Lurking Creatures, Introduction, The Mad Wolf, Thanes (the Rise of the Abyssal league) | 295 DogTrader: t213–t223 | no: the wiki says he is no longer in Clearfell; the camp's `DogTrader_Entrance` is client-only | matches the wiki |
| Lachlann the Lost | Introduction, Praetor Draven, Uprising, Ogham, Before Phaaryl, Asinia The Consort, Draven Defeated, Asinia Defeated | 299 `Metadata/Monsters/NPC/BitterGuy`: t251–t263 (and The Gate, Family Reunion) | **no**: placed by G1_7, but a monster-shaped NPC (see "Per NPC") | open: needs a writer for a Monster with NPC, InteractionAction, ControlZone, SectorEvents and a shared timer, and the click to talk instead of attack; the gate opens by its blockers meanwhile |
| Delwyn | (Hunting Grounds; dialogue not listed) | 693 `Metadata/Monsters/NPC/Torment/TormentNPC`: t1588–t1604 | **no**: placed by G1_11, monster-shaped | open, as Lachlann |
| Cemetery glyphs (Asinia's Proclamation, Draven's Dictum, Grieving Epitaph, Sorrowful Memoriam) | the Cemetery's "Environmental lore" | 671–674: one Gossip each | **fixed**: placed by the generated G1_7 but dropped (no row) | regenerate `server-objects.json` |
| Other generated Act 1 glyphs (Notice of Amnesty, Ogham Village signpost, the Manor's orders and Geonor's journals) | – | 313, 964, 320–324 | **fixed**, as the Cemetery's | as above |
| Act 1 glyphs no generation places | – | OldForestGlyph1, RedValeGlyph1, GrimTangleGlyph1–3, VillageGlyph1, BurningVillageGlyph1, LachlannDroppedLetter1, LachlannGraveGlyph, ClearfellPosting1/2, TheCountessLetterGlyph | no | the generation places none of them (seed 1 for every Act 1 area, seeds 2–6 for most); what places them is not found |
| Shambrin | Introduction, Balbala the Traitor, Blindness, The Faridun, Risu, The Hooded One, Zarka, Asala, Jamanra | 330: all, plus the quest and reward rows | yes (later file) | complete |
| Zarka, Sekhema Asala, Risu | (no options listed) | 331, 338, 360/361 | yes | – |
| Servi, Oswald, Alva (Act 3) | Servi: Introduction; Oswald: Explorer's Guide (journal); Alva: none in Act 3 | 407, 403 (+ OswaldDeathJournal 558), 393 and its variants | yes | complete |
| Doryani | Act 3: The Ruins of Utzaal; endgame: Devastation, The Immediate Danger, The Tower, Leylines | 411: 3 rows; 413: 101 rows incl. all four | Act 3 yes; **hub fixed** (not in the old later file) | regenerate the later file |
| Zelina (hub) | Introduction, The Trial of Chaos, Alva, The Demon of Atzoatl, Studying the Archives, Surface Cultures, The Maraketh, The Karui, The Ezomytes, Trarthus, The Azmeri, Oriath, Primevals, Precursors, Ritual Altars, Audience with the King, The King in the Mists | 626 BloodPriestFemale: all 17 and 9 more | **fixed** (hub) | as Doryani |
| Alva (hub) | Ziggurat Refuge | 624: 24 rows; Select Hideout / Select Guild Hideout | **fixed** (hub); the hideout list opens (`HideoutSelectionWindow` 0x1e, now in `Poe2Screens`) with `Game_POE2_OPEN_SCREENS` | the window's data is not sent (not seen live) |
| Dannig (hub), Zolin, Makoru, Farrow, the catatonic Hooded One | – | 630, 627, 966, 207, 637 | **fixed** (hub) | Dannig's BuyExpeditionItems / OpenExpeditionMap rows have no script: played as talks |

## Open

- What the real server does on a click on an NPC with no option (the tree's Hooded One): we open the dialogue
  (`0xa3` `0xff`) and the client shows it empty. The NPC component's "has dialogue" byte (sent 1) may be what the real
  server clears; not found in build 26744644. His barks (NPCTextAudio 7704–7706) need the S→C message that plays an
  NPCTextAudio on an object, not yet found.
- `TalkReach` 6 cells is ours; NPC.ot's InteractionAction has `interaction_distance_override = 15` (unit not checked).
- The IdentifyAll sound and an "items identified" chat line (PoE1 sends ClientStrings `IdentifyItemsChatMessage`).
