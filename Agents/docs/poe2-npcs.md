# PoE2 NPCs and their dialogue (Steam build 26744644)

What decides which NPC stands where, which options its dialogue offers, and what each option does on our server, with
a status per NPC. The wire is in [PORTING-POE2.md](../../PORTING-POE2.md) wave 27 (S→C `0xa3`, C→S `0xa1` / `0xa4`)
and the later waves it names; the code is `InstanceSessionPoe2.Npcs.cs`, `ServerObjectPoe2.cs`,
`Poe2ServerObjects.cs` and `scripts/re/poe2/server_objects.py` (which writes `data/poe2/server-objects.json`).

## Which object, which options

- **The object.** A room places an NPC by its NPCs.datc64 `Id`. The client's object-type register files every NPCs row
  under its Id on the `.ot` its `Metadata` column names (row `+0x10`; PoE1's [17](https://github.com/Ehco/LocalExile2/blob/965c2b49796275cbb06e1e192415cb5a9aea9ae3/Agents/docs/protocol/17-npcs.md) §2 "Types
  without an .ot", PoE2's GameObjectRegister `0x141e83130`, PORTING-POE2.md wave 68). So the server creates the object
  under the Id (its `0x2f7` type) with the components of the Metadata `.ot`. `server_objects.py` does that since
  2026-12-01 (`ot_of`; the row's `"ot"`): before, an Id without an `.ot` of its own was dropped, which left out the
  Grelwood's kneeling Una (`Metadata/NPC/Four_Act1/UnaTreeSummonKneeling` → `Metadata/Monsters/NPC/UnaTreeSummonKneeling.ot`)
  and Clearfell's notice (`ClearfellPosting3` → `Metadata/NPC/Info/StoryGlyphBase.ot`).
  - **An own `.ot` comes first** (2026-12-24, build 27491293). 135 NPCs rows name another `.ot` although the game has one
    under their Id. The caravan's `MarakethMatriarchWalk` names the Council's; the client reads her own (with `Stats` and
    `Pathfinding`), failed with "Buffer Underflow" and stayed on the town's loading screen. With her own components it
    enters. Rerun `server_objects.py` for both files (`--later-acts` in `install_data.py`).
- **The options.** The client builds the option list itself (`0xa3` mode `0xff`) from the NPCTalk rows of the NPC's
  NPCs row; a row with none takes its **base** row's (NPCs column `_10`, a row pointer at `+0x66`: RenlyIntro → Renly,
  RisuCaravan → RisuCouncil), and a row with neither has no option. An option shows when the player has every flag of
  NPCTalk `_3` and none of `_4`; the server refuses an option the flags exclude. `server_objects.py` copies the base's
  rows into the variant and names the source (`"talkFrom"`: the own Id, the base's, or null for none).
- **What a click starts at once** (1.0.1; `InstanceSessionPoe2.DirectTalk`). The client's dialogue (`0x1424ff590`) also takes an
  option's index with no list open: the first voiced talk still to be heard, one with a QuestFlags1 flag the player lacks
  (`NpcTalk.Unheard`; the client's search is `0x142207490`). The client's "has a quest" marker (`0x1418ed0f0`) follows the
  same rule, so an Introduction the server left in the list kept Una's marker up after her quest was taken. Continue then
  opens the option list. A posting's or story glyph's text (category Glyph) plays at every click and its end closes the
  dialogue; a glyph with several texts keeps its list. A talk whose script ends the chat (Finn leaves after his) comes
  after the others. Confirmed in game 2026-12-25: the marker goes, and Clearfell's Proclamation opens without a prompt.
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
    the "Tree of Souls" title card until the release; build 26744644 has no `.otc` for him; the
    `HoodedMentorController` the fallen one's Preload names, which no room line places, has an empty StateMachine
    and no talk). The real server must play them (as barks):
    the server now sends one on the approach with S→C `0x1f2` ("Barks" below). 7707–7709 (`HoodedOneReleasedTalk`,
    `…GiveQuest`, `…OldForestWildDepart`, NPCs [301, 279]) are no NPCTalk row's either. poe2db's Secrets in the Dark
    lists no Hooded One line; its step 3 is "Find the Tree of Souls … Summon Una and ask her for advice".
  - **Bound in the tree, then released** (fixed 2026-12-01: live he stood on the ground by the waypoint, clickable,
    with only "Goodbye"). `1_4/Rooms/tree_of_souls.arm` places two Hooded Ones. The bound one,
    `73 56 0 -0.642298 … 0 1 1 -192 1 "…/hoodedmentor.ao" "…/HoodedMentorOldForestInTree"`, is the only line of the
    room with a fixed height: z −192 (negative is up), 192 units up the trunk, where his idle_tree_01 pose belongs. A
    walk-map capture records no height and the server sent none, so the client put him on the terrain at (1292, 562),
    about 40 cells from the waypoint. Now the Gateway takes a captured area's line heights from its generation at the
    same seed (`ServerLevelsPoe2.WithHeights`, `Poe2Areas.WithHeights`; `RoomDoodad.FixedHeight`), and
    `ServerObjectPoe2` writes Positioned's fixed height: flags0 bit 2, then i32 −z / 7.8125 and f32 z. Positioned's
    creation reader on build 26744644 is `0x141de6120` (x `+0x444`, y `+0x448`, rotation `+0x44c`, u16 `+0x1e0`, three
    flag bytes; flags0 bit 5 adds three i32, flags1 bit 2 four i32, flags0 bit 2 the i32 `+0x440` and the f32
    `+0x48c`); `0x141df2d40` takes `+0x48c` as the z when `+0x440` is not `0x7fffffff`. His click still opens no
    option (row 300 has none); `create_untransitioned` only turns his highlight off.
    The fallen one, `69 52 … "…/HoodedMentorOldForest"` (NPCs row 301, (1288, 558), no fixed height), was not placed:
    its `.ot` has a Preload, which carries nothing (the client builds no Preload component, wave 75), but the server
    could not tell it from FarrowTreeOfSoulsSummon, whose BaseEvents `serialisation_start_flag`
    (ExpeditionQuestCatacombsUnlocked) keeps it away. `server_objects.py` now writes each type's `"baseEvents"` (that
    flag or null); with it the fallen one is placed and Farrow waits for his flag (its `AppearFlag`). An older
    `server-objects.json` keeps both out (the Gateway says so). The release, TreeOfSoulsMentorReleased (the third
    stake), is sent **in place** to both (S→C `0x2f9`, `Poe2QuestTriggers.PlayedInPlace`), not by creating them again:
    the bound one's Transitionable goes to 2 (`on_transition`: idle_tree_descend_01, the interlude
    `A1_OldForest_ReleaseSin`, then hidden), the fallen one's `released` to 1 (`on_state_released_1`: shown,
    idle_tree_descend_01, then idle_laying_01; never targetable) and his Transitionable to 2 (his `on_transition` is
    `SetStateTo( released, 1 )`: the release is his transition). Created again, each would run only its `create_*`
    events: the bound one hides, the fallen one lies down still hidden by `create_untransitioned`. **After the
    release** no Hooded One talks in the Grelwood: row 301 has no option and his `.ot` keeps him untargetable; the
    kneeling Una (287) holds the talk ("The Wound"), and his options are the camp's HoodedMentorInjured (281, from
    TreeOfSoulsMentorReleased: Quests 2, Gossip 1, Identify Items, Refund Passives).
  - **A later visit** (fixed 2026-12-03; live he was invisible): the fallen one is created **transitioned** with
    `released` 1 (`Poe2QuestTriggers.TransitionFlags`). `create_untransitioned` is his only event that hides him
    (DisableRendering) and no later create event shows him again (`create_state_released_1` lays him down and hides
    him only with `visible` 0), so created untransitioned he stayed hidden; `create_transitioned` does not hide him.
    It calls `controller.IfState( questcomplete, 0, lie down, SetStateTo( questcomplete, 1 ) )` (questcomplete 1 hides
    him through `on_exit_state_questcomplete_0`). `controller` is a script variable (an unprefixed name is the object's
    `this.` or the `globals.` one: the compiler's "… is ambiguous as it is not a local variable, and it has not
    previously been referred to with the 'this' or 'globals' prefixes" near `0x1435a2300`); no client file sets it. It
    points at the HoodedMentorController, the object his Preload names
    (`Metadata/Terrain/Gallows/Act1/1_4/Objects/HoodedMentorController.ot`: Positioned, Transitionable, an empty
    StateMachine; its client part sets `this.mentor.SetStateTo( questcomplete, 1 )` when transitioned). Its BaseEvents
    `server_only = true` is the flag of every object the server sends (NPC.ot, Waypoint.ot, Stash.ot), so the real
    server spawns it and links the two. Unset, the call fails in the interpreter (`0x142704ca0`: "Attempted to call a
    function on an empty value", `0x142708786`; all 39 of its errors throw GEAL::FuncError, ThrowInfo `0x143a165a8`),
    and the client catches it (catch funclet `0x142e552d0`, "Error executing GEAL on {}: {}", then carries on).
    **Linked since 2026-12-04** (`Poe2MentorController`, `Game_POE2_MENTOR_CONTROLLER`, on by default; not seen live):
    the server places the controller at his cell (before him) and sends S→C `0x304` with an object value both ways,
    `controller` on him and `mentor` on it. The value form: the reader `0x141e8d110` takes type 1 itself, u8 count, u8
    1, count × u32 little-endian entity ids (an id the client does not have yet is resolved when its object arrives,
    `0x141e81850`). An unprefixed name compiles to opcode `0x1b` (`0x14273b230`; `this.` is `0x19`, `globals.` `0x1a`)
    and is looked up by `0x142202c80`: the event's locals, the object's own variables and its parents, then the
    globals, so `controller` set on him is found. The link is sent again whenever either is created again. The
    controller is created untransitioned: which flag transitions it (its questcomplete hides him) is not in the client
    files, so he lies there as before; `visible` 0 (TreeOfSoulsReturnToUnaInClearfell) still hides him, by creating him
    again. Whether his create event runs after the `0x304` that follows his creation is to check live.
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
    (TreeOfSoulsMentorReleased) walks her to the kneeling Una, who takes over; those two are sent in place
    (`Poe2QuestTriggers.PlayedInPlace`: created again, `create_state_walk_1` only hid her and the lines were lost).
    Since 2026-12-03 the point is a summon point as Finn's (`Poe2QuestObjects.Summons`): its `activated` 1 goes in
    place (`on_state_activated_1` opens the portal; it was created again, whose `create_state_activated_1` only hides
    it) and Una is created in `spawned` 0 (`on_or_create_state_spawned_0`: portal_exit_01, untargetable), then
    `spawned` 1 in place at the clip's end, 2666 ms (`Art/Models/NPC/Una/rig.amd`, "once"; the reading of that delay
    is Finn's, in his row of "Per NPC").
  - The kneeling Una (row 287) the room places beside the tree is hidden and untargetable until
    `TreeOfSoulsMentorReleased` (`spikesused` 1; her `.ot`'s `on_or_create_state_spikesused_*`), then offers "The
    Wound" (option 4: `TreeOfSoulsReturnToUnaInClearfell`, which makes her and the fallen Hooded One invisible again)
    and her gossip. Her rows 141–150 are the summoned Una's (the same options and texts).
- **Flags.** NEVER_SET is the table's "no flag": never set as an option's start flag (the story glyphs' QuestFlags1)
  nor as its finish flag.
- **Monster-shaped NPCs** (since 2026-12-01: Lachlann the Lost, NPCs row 299; Delwyn, row 693). Their `.ot` extends
  `Metadata/Monsters/Monster` (Lachlann through `Metadata/Monsters/NPC/NPCMonsterBase`), so the object carries the
  monster's components and the NPC's: Lachlann Positioned, Stats, ObjectMagicProperties, BaseEvents, Pathfinding,
  Buffs, Life, Animated, Inventories, Actor, Monster, Functions, StateMachine (`visible`, `pathed`, `boss_dead`,
  `idle_talking` and the shared timer `idle_talking_timer`), NPC, Transitionable, MinimapIcon, InteractionAction,
  ControlZone, SectorEvents, Preload; Delwyn the base list, InteractionAction, NPC, MinimapIcon, StateMachine
  (`chase_state`, `in_maps`, `sacred_encounter`). `server_objects.py` writes them with `"monster"` (MonsterVarieties
  row and LifeMultiplier: 198 and 2274, whose Ids are the NPCs Ids) and `"sharedTimers"`.
  - *The type.* The client's GameObjectRegister (`0x141e83130`) files the MonsterVarieties rows (`imul 0x406`, Id and
    BaseType at `+0x48`) under their Ids as it does the NPCs rows; a monster's object is created under the
    `"<variety Id>@<level>"` type S→C `0x21` registers (wave 20). The server registers the NPC's row at the area's
    monster level with the area's monsters and creates it under that type (`ServerObjectPoe2.CreationPath`). The real
    game's talkable monster NPCs (the Expedition's Dannig, Tujen, Gwennen as monsters in the logbook camps) are such
    monsters; how the client picks the NPCs row for a `"@level"` type (the NPC type data's `+0x10`, read by the debug
    dump `0x141da4060`) was not followed in the code: **to check live** that Lachlann's options show.
  - *The blob.* The monster components as `MonsterObjectPoe2` writes a normal monster without skills (life: the
    level's DefaultMonsterStats × LifeMultiplier, both 100 %, sent full: the NPC type data names the Life component as
    the one that must be alive to talk, `0x141da3a20`), then the NPC's components as any NPC's. SectorEvents and
    ControlZone take a component index and no bytes: their component vtables (`0x1434e8610` from the type data's
    builder `0x141df8770`; `0x1434e6f80`) have `ret 0` at slot 22, the creation reader (ObjectMagicProperties'
    `0x1434e7bb8` has its reader `0x141dd5850` there, MinimapIcon's `0x1434e0440` its `0x141d9e920`). Preload is not
    built (no bytes, no index).
  - *Talk, not attack.* `NPCMonsterBase.ot` and `TormentNPC.ot` set Positioned `team = 1`, `Character.ot`'s team,
    where `Monster.ot` has 0; the server sends them the player's team (0 on our wire, the monsters 1). The client's
    click builder for an interaction (`0x14018cb30`: skill `0xC266`, or the InteractionAction type data's `+0x1f2`)
    is the NPCs'; which input path picks it over the attack for a same-team object was not traced (the target
    predicate `0x1401a7ae0` leaves out an object whose InteractionAction answers for the player unless Targetable
    `force_targetable`, `+0x19`). Followed further 2026-12-03, still open: `0x141d8ed70` (InteractionAction, player) is
    the predicate's "answers" test; the builder `0x14018cb30` has no direct caller and sits in the vtable at `0x142f91e30` (the predicate
    in `0x142f992d0`), so which input handler owns the pair was not found. **To check live**: a click on Lachlann walks
    up and opens his options. The rooms themselves place him as such a type: `1_7/Rooms/unique/arena_gate.arm` names
    `"Metadata/Monsters/NPC/BitterGuy@0"`, `entrance_grimtangle.arm` `"…/BitterGuy@9"`.
  - *The interaction start* (since 2026-12-04, `Game_POE2_INTERACTION_START`, on by default): `BitterGuy.ot`'s client
    Function `bitterguy_interaction_start` (unless `talking` is 1: talking 1, `SetControlZoneRadius( 15 )`,
    `idle_01_01`) is called by no client script; his ControlZone (radius 0, "players, alive") `on_exit` undoes it
    (`idle_looking_around_01`, talking 0). Shambrin's `MarakethTrader.ot` has the same pair
    (`shambrin_interaction_start`: idle_to_talk_01, talk_01); they are the build's only `*_interaction_start`
    Functions. The server calls the NPC's one (S→C `0x2ba`) when its dialogue opens, before the `0xa3`
    (`Poe2ClientFunctions.InteractionStart`).
  - *Not the boss.* Lachlann's option 7 (Quests, with BitterGuyReadyToTransform, until BitterGuyDestroyed: `DoAction(
    Transform ); triggerer.FinishNPCChat(); SetInstanceLocalQuestFlag( … )`) only ends the chat and sets its flags here: the transformation into `Metadata/Monsters/BitterGuy/BitterGuyBoss` (his
    Preload names it and `BitterGuyBossCRUEL`) is the boss framework's (`BossEnginePoe2`), which keeps the boss as its
    own monster object. Hand-over: when the boss fight starts from this option, the NPC object is removed (or set
    `visible` 0, his `on_or_create_state_visible_0` hides him) and the boss is created; `boss_dead` / `pathed` are
    his checkpoint states for after the fight.

### The release on the 1.0 client

Checked live on 2026-12-24: the Steam client, build 27491293, against `main` at `d48fa20f`, seed 1. The disposable save
stood at the last stake: two stakes spiked, the Runed Spikes in the bag, Una summoned. Settings:
`Game_POE2_QUEST_OBJECTS=1`, `Game_POE2_PACKS=0`, `Game_POE2_START_AREA` and `Game_POE2_ARRIVE` for the Grelwood's
waypoint, the rest at their defaults. `Game_POE2_MENTOR_CONTROLLER` was on, but the 1.0 profile sends no `0x304`, so the
two objects were not linked.

| Step | Hooded One | Una and the quest |
|---|---|---|
| Before | one, up the trunk, "The Hooded One" | "Stab the last Rune Spike into the Tree of Souls" |
| Click on the last Runic Seal | descends once, lies on the ground about 5 s later | kneels beside him, "Speak to Una about what you have just witnessed"; the Spikes leave the bag |
| To Clearfell and back by the exits | one, lying there on the first frame, no descent | the same step, the same bag |
| Reconnect | the same | the same; her menu offers "The Wound" |
| "The Wound" | gone at once | "Return to Clearfell Encampment and speak to Una" |
| Reconnect | gone | gone from the tree, the same step |
| To the camp by the waypoint | one, lying in the shelter | "The Count's Binding", Accept Quest: Quest Complete, then "The Mysterious Shade" |
| Back to the tree | gone | gone |

The save gained TreeOfSoulsRuneThreeSpiked, TreeOfSoulsMentorReleased, TreeOfSoulsReturnToUnaInClearfell and
UnaHoodedOneInjuredGoToGrimTangle, each once. Not looked at: the bark on the approach, the summoned Una's walk and the
first two stakes.

## Tile NPCs and the story glyphs

The story glyphs (NPCs rows with Metadata `Metadata/NPC/Info/StoryGlyphBase`: NPC `marker_enabled = false`, MinimapIcon
8, InteractionAction) are NPCs like any other: a click opens their one Gossip option, whose NPCTextAudio is the text.
What places them, searched 2026-12-01 over every `.arm`, `.tmd`, `.tgt`, `.tgr`, `.tdt`, `.ot`, `.dgr`, `.et`, `.gt`,
`.tsi`, `.tst`, `.rs`, `.gft`, `.ecf`, `.toy` and `.datc64` of build 26744644's bundles and the client exe:

- **A room line** (an `.arm` object line typed with the NPCs Id): the Cemetery's, Hunting Grounds', Manor's glyphs and
  Clearfell's ClearfellPosting3 (`1_2/Rooms/Unique/campsite_01..03.arm`). `lg.ps1 poe2 objects` lists them.
- **A tile's `.tmd` record** whose type is the NPCs Id (the record names the model, e.g.
  `Encampment_01_notice.ao`, or a `…_REPLACE_storyglyph` mesh fragment). The server creates them as it creates a
  tile's area transitions (`AreaObjects.Poe2TileNpcs`, placed like `AreaObjects.Transitions`; `Poe2Level.TileNpcs`).
  The walk-map recorder captures room lines only, so no capture has them and the earlier search (`.arm` / `.tgr` /
  `.tdt`) missed them.
  - *The model* (`TileObject.ClientModel`). A story glyph's type has no model of its own: it is a virtual `.ot` that
    GameObjectRegister (`0x141e83130`) files under the NPCs Id, with parent `StoryGlyphBase`, and that has no
    `animated_object`. The glyph's look is the record's model, which the server sends in Animated. The client's
    Animated creation reader (`0x141db3d80`; flags bit 0 without bit 1, a WStr32) loads that string with the plain
    loader `0x140bcfc00`, a lookup in the resource cache by name (hash `0x1421a55c0`). On a miss it builds the .ao from
    its file (`0x140c0fb50` → `0x141d3afa0`); the parser `0x142638250` then looks for a registered virtual file and
    otherwise stops with "… is non-virtual and does not have a physical file". This is what happened live with
    `Metadata/Terrain/Woods/Lumbermill/Encampment_01_notice.ao`: the bundles have no such file. Sending no model left
    the glyph clickable but not drawn (live 2026-12-01).
  - *Where the client gets the model.* When the client loads a tile's `.tmd`, the record callback `0x141d0ec60`
    keeps each record's model handle in its 0x58-byte entry (+0x38), whatever the record's type. For a record with
    a mesh it goes through `0x141d3b4b0`, which names the model mesh + `;` + .ao. That function builds the model as
    a virtual .ao: parent `Metadata/FmtParent`, `fmt_table` the mesh. The virtual file is registered under the name
    less `.ao` in the registry `0x1426de9b0` only while `0x141d3a920` constructs it, and then unregistered
    (`0x1426deb80`). The handle is cached under the full name in the same cache as `0x140bcfc00`'s, the same
    manager with the same hash seed `0xde59dbf86f8bd67c` (`0x141d6cb70`). The walk-map captures list these names
    for the client's own doodads: G1_2 seed 1 has
    `Art/Models/Terrain/Woods/Tiles/Lumbermill/Encampment_01_notice.fmt;Metadata/Terrain/Woods/Lumbermill/Encampment_01_notice.ao`,
    Clearfell's copy of the camp's record typed `Doodad`. The camp's own record is typed ClearfellPosting1, so it
    places no doodad there (`0x1420415e0`'s type filter).
  - The server therefore sends `<mesh>;<.ao>` for a record with a mesh (the camp's notice, the Grelwood's
    `GrimtangleTransitionDown_02_notice`), and the record's own .ao for one without (Root Hollow's
    `GraveEdge04.ao`, a file).
  - **To check live**: the notice is drawn, which needs the tile loaded before the object arrives. The cache
    keeps the handle while the tile's entry holds it.
  - Not traced: what the client's record +0x30 holds for a record without an .ao of its own (the binary form, the
    Grim Tangle's `boss_01_REPLACE_storyglyph`, placed in no Act 1 area). `ClientModel` takes it to be the virtual
    `<.tdt folder>/<name>.ao`.
  - The room-line glyphs keep their line's .ao, a file in every Act 1 case (`LEVELGEN_OBJECTS_OF=Glyph lg.ps1 poe2
    objects` prints each model, "(no file)" when the bundles lack it): `Lumbermill/notice01.ao` (ClearfellPosting3,
    CanopyGlyph1, VillageGlyph1, ManorGlyph2/3), `PrisonIsland/StatueofJustice_Plaque_01.ao` (the Cemetery's four),
    `HuntingGrounds/MainPost01.ao`, `Manor/CaptainNote.ao`, `WardenOffice/LoreObject01.ao`, `Manor/ReadingStand_05.ao`.

  Their height is the record's z plus the tile's height (`Poe2PlacedObject.OfTileNpc`; 0 stands on the terrain). Without it the
  camp's notice lay at the foot of its post (live 2026-12-25); its record has z −151.711.

  Their lean, size and mirroring (`Poe2Pose`, `PositionedPoe2`): a line's quaternion holds its whole rotation, its scale and flip
  follow. Clearfell's ClearfellPosting3 is a sheet lying flat in its model, stood up by the quaternion and drawn at 0.5; without
  them a big one lay askew (live 2026-12-26). The client's own placement (1.0.1 `0x14245fe20`) sets angle, scale (+0x47c),
  mirror, height and, when the quaternion's x or y is not 0, rotz(−angle) · quaternion (+0x4d4); a mirroring room or tile
  negates its y and z (`0x142452e50`). Positioned's creation data has all of them. Of the 16 808 server objects the campaign's
  areas place (seed 1), 337 lean, 887 have a size of their own and 6 328 are mirrored. Whether retail's server sends the mirror
  bit is not known; the client applies it to what it places itself.

  The tile glyphs:
  - ClearfellPosting1 "Proclamation" (304, NPCTextAudio 7618 IronCountStory3Glyph): `Woods/Lumbermill/Encampment_01.tmd`
    cell (277, 203), a tile of `1_town_ExileEncampment/tiles.tst` (`"…/Encampment_01.tdt" FI R270`): the camp. Seed 1
    (272, 205).
  - OldForestGlyph1 "Count's Sentencing" (307, 7621 IronCountTreeOfSoulsGlyph "…condemned to hang from these
    branches…"): `Woods/GrimTangle/areatransitions/GrimtangleTransitionDown_02.tmd` cell (24, 46), the tile with the
    Tree of Souls' rune stakes, in `1_4/tiles.tst`: the Grelwood. Seed 1 (1266, 598).
  - GrimTangleGlyph1 "The Way Out" (309, 7731 'ocean' rune): `Woods/GrimTangle/thickwall/CcSS_glyph_01.tmd`, a tile
    tagged `glyph`. The only Act 1 room that asks for that tag is `1_4a/Rooms/feature_1.arm` (its one tagged slot, a
    corner key), so Root Hollow (G1_10, the 1_4a graphs) places it in every seed (seed 1 (849, 846)).
- **A pre-unique room**: VillageGlyph1 "Count's Decree" (325, 7624) is a line of `1_13/Rooms/Unique/story_glyph_01.arm`,
  tagged `preunique` and listed in 1_13's `generate.rs` (`… story_glyph_01.arm" I`). Ogham Village (G1_13_2) uses the
  1_13 graphs (Topologies 316–327, WorldAreas row 125); they are dungeon graphs, whose pre-unique stage (PoE2
  `0x1420cdf30`, called from `0x1420ce230` after the shrines) was not ported, so nothing placed the room. (Corrected
  2026-12-26: the first port tried the view's openings, as the tile graphs do, and the Decree hung in the air 70 cells from
  its post. The dungeon stage, 1.0.1 `0x14248eeb0`, shuffles the fill records and takes the first that fits; seed 1's tile
  hash is now the client's, 285288087.) Ported
  2026-12-01 ([re/011](re/011-level-generation.md) §3c2); seeds 1–3 place the glyph. The only other pre-unique room of
  the build is Holten's (`P1_4/Rooms/Unique/story_glyph_01.arm`, HoltenGlyph).

Not placeable from the data (no file of the bundles or the exe names them outside NPCs, NPCTalk, NPCTextAudio and
QuestFlags, which hold the texts and each glyph's read flag, NPCTalk `_5`):
RedValeGlyph1 "Rusted Grave" (308; its NPCTalk row 238 has no NPCTextAudio either), BurningVillageGlyph1 "Lachlann's
Letter" (314, 7703), LachlannDroppedLetter1 "Mysterious Orders" (312, 7616), LachlannGraveGlyph "Grave of Count
Lachlann" (915, 7701), ClearfellPosting2 "Count's Decree" (305, no NPCTalk row) and TheCountessLetterGlyph "Savvy
Letter" (303, no NPCTalk row; its text 9541 CountessA1Letter). GrimTangleGlyph2 and GrimTangleGlyph3 are on tiles that
Act 1 never requests: `CcSS_glyph_02` (Glyph2) is tagged `glyph02`, which no room or graph of the game names;
`StMM_glyph_01` (Glyph3) is tagged `glyph` with a straight key that feature_1.arm's corner slot does not take; Glyph3's
other tiles, `feature/boss_01.tdt` (tag `bosstile`; the Grim Tangle boss room asks for `MrBossman`) and
`feature/GrimTangle_RootShadow_glyph_1.tdt` (tag `bossglyph`), are asked for by nothing. `server-objects.json` has rows
for Glyph2 and Glyph3 (they are in the tile sets, `"tileset npc"`), so a tile placing them is served.

## Lore objects

The list of every lore object is the client's own: the NPCs rows with an NPCTalk row of the category `Glyph` (5). Build
1.0.1 has 164 with a text (161 that can be built: `GargoyleGlyphInterlude`, `GrottoGlyph` and `GraveyardGlyph` have no `.ot`);
`server_objects.py` with `POE2_EXTRA_OBJECTS=campaign-npcs` writes a row for each. The staged test `Every_lore_object_can_be_read`
clicks every one of them, so a new build's additions are checked. What is not in the option rows is in `Poe2LoreObjects`
(2026-12-25):

- **Gates.** A shared state `unlocked`, `targetable` or `conquerors` whose 0 is `DisableTargetable(); HideMinimapIcon();`: the
  encounter beside the object sets it to 1 (VampireGlyphAct1-5 "Sanguar Codex", FlameWraithGlyph, RashidaGlyph,
  LocustmasterGlyph, BathysphereGlyph_, ChattersawBook, SinBook, NunLandmarkGlyph, GardensPainterGlyph_,
  GraveyardCaretakerLandmark, PietyLetterGlyph, the Conquerors ones). Those encounters are not served, so the objects could
  never be clicked: they start open. **If an encounter is built, close its object's gate again and open it at the end.**
  A state with a quest flag rule stays the flag's (FaustusBoatGlyph's `reveal`, HarbourBoatshedKeyUsed).
- **Glyph walls** (a Transitionable: Wayfarer's Stones, Varashta's Etchings, Testament of Keth ...): `on_transition` lights
  the wall. The server transitions it in place with the flag its text sets when read (that this is the real trigger is an
  assumption). The Architect's diaries are clickable only when transitioned, so they are created so.
- **Nothing to read**: the Hunting Grounds' signpost's one text requires NEVER_SET, and the Abandoned Rhoa's are used up. A
  click opens no window (before: an empty one).

## What an option does

By NPCTalkCategory and the row's Script (`ChooseTalk`):

| Category | Server |
|---|---|
| Gossip | sets the start flags, plays the talk (`0xa3` with the index); Continue (`0xa4`) sets the finish flag (and the row's other `_5` flags, below) and lists the options |
| Quests | as Gossip, but the start flags are set when the talk is accepted (`0xa4` at its end); a Script with `FinishNPCChat()` ends the chat with both flags and runs `EnableWaypoint`, `AreaTransitionTo` (`Game_POE2_QUEST_TRAVEL=1`) and `ForceInteractWithNPC`: after its talk (on Continue) when the row has NPCTextAudio (as for a Gossip row), else at once |
| QuestReward | the offer's quest item, or the reward window (`Game_POE2_REWARD_WINDOW=1`); offered without a pick after the finishing speech (`poe2-quests.md`, "The quest reward window") |
| BuyItems | the buy window (`0xaf`) on the NPCShop's stock (waves 41, 71) |
| SellItems | "Disenchant Items": the NPC sale (`0xd9`), paid in shards (wave 71) |
| IdentifyItems | `triggerer.IdentifyItems()`: every unidentified magic, rare or unique item of the main inventory is identified (replaced, `0xde`), free, then the options again (`0xa3` `0xff`, as PoE1's server answers the same row). The script's `SendSoundEffect(IdentifyAll)` is not sent (its PoE2 message is not known) |
| Music | `FinishNPCChat()`: ends the chat (the interlude is the client's Script2) |
| RespecPassivePoints, CurrencyExchange, ChangeAscendancy, SelectHideout, RespecAtlasPassivePoints | `SendOpenScreen(…)` + `FinishNPCChat()`: ends the chat; the screen (`0x98` with the client's screen kind) opens only with `Game_POE2_OPEN_SCREENS=1` (wave 102, not seen live) |
| BuySanctumRelics | no script: plays as a talk (the relic shop is not built) |

Any option's `SetStateTo( state, value )` on the NPC itself (no object, or `this.`; since 2026-12-01) changes that
shared state and sends it (StateMachine component update `0x2f9`, as the checkpoints'), so the client runs the NPC's
`on_state_<state>_<value>`: Finn in the Hunting Grounds and Freythorn (`SetStateTo(depart, 1)`) says his leaving line
and goes through his portal. Calls on other objects (`globals.x.SetStateTo`, `.Do({ … })`) are not carried out.

**`DirtyStateMachine()` / `DirtyTransition()`** (since 2026-12-03) are the real server's own "send this component again":
an option whose script calls one on the NPC itself has the NPC's quest-flag change sent **in place** (S→C `0x2f9` to its
StateMachine / Transitionable), so the client runs its `on_state_*` / `on_transition` event; any other flag change
creates the NPC again, which runs only the `create_*` events (`Poe2QuestTriggers.DirtyScript`,
`ServerObjectPoe2.DirtyFlags`). Act 1: Una's "The Lost Lute" hand-in (NPCTalk 16 on Una and her variants,
DirtyTransition: `on_transition` plays idle_relaxed_01 with the lute), UnaHoodedOneInjured's "Use Ring" (option 2,
DirtyStateMachine: `on_state_convulse_1`, her and the Hooded One's convulse_01, then stand_up_01), the Grim Tangle Una's
"Fey Spirits" (option 0, DirtyStateMachine: `on_state_sing_1`, sing_01, her song and the A1_GrimTangleEvent interlude)
and Leitis' return to Clearfell (option 1, DirtyTransition: `on_transition`, portal_enter_02, hidden after 2.667 s).
Before, each was created again: no lute pick-up, no convulsion, no song, no portal. Calls on other objects
(`globals.craftingbench.DirtyTransition()`, `ForEachOfType( …GrimTangleRoots, (){ DirtyStateMachine(); } )`) are not
the NPC's. RenlyIntro's walk to the forge has none (it comes from Met-Renly) and stays a re-creation.

**A voiced option whose script ends the chat** (since 2026-12-01): 64 NPCTalk rows have both NPCTextAudio and
`triggerer.FinishNPCChat()` (Quests 36, Gossip 22, Music 6: Finn's "Ominous Altars" 208/209 with 7638/7639, Una's
"Gather the Runes" 152, Lachlann's options, the Hooded One's end of act). Ended at the choice, as before, their lines were
never heard; the server now plays the talk and ends the chat on its Continue. Music keeps ending at once (live: the
client's Script2 plays the song).

**An option's other flags** (NPCTalk column `_5`, since 2026-12-01: server_objects.py's "sets"): `_5` lists every flag
the option sets (the finish flag on 1458 of the 1464 rows that fill it); 166 rows have more. They are set with the
finish flag: Finn's "Ominous Altars" in the Hunting Grounds gives the quest, CanopyQuestReceived (the camp Finn's row 202
does it through QuestFlags1); the story glyphs set their Read flag (ReadClearfellPosting1 …, whose start and finish
are NEVER_SET); "Follow the Beast's trail" TravelledToPlainsOfVastiri. A QuestReward row's extras (A Crown of Stone
Reward's EyeOfTheTitanUsed) are left to the reward paths, which hand the items over themselves.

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
| UnaHoodedOneInjured | camp | 289 | own | Gossip 12, Quests 7, QuestReward 1, BuyItems 1, SellItems 1 | TreeOfSoulsMentorReleased until UnaFindTheSeedSeen | live 2026-12-24: stands by him, "The Count's Binding" ends the quest; "Use Ring" not seen live (it hands over to the Hooded One, `ForceInteractWithNPC`) |
| Finn | camp | 291 | own | Gossip 16, Quests 2, QuestReward 1, BuyItems 1, CurrencyExchange 1 | until TreeOfSoulsMentorReleased | live: talks, the gamble shop (its HiddenItem lines are Base alone: name, art and price, no stats; PORTING-POE2.md wave 71); Currency Exchange ends the chat (screen behind the switch) |
| FinnHoodedMentorInjured | camp | 294 | own | Gossip 14, Quests 2, QuestReward 1, BuyItems 1, CurrencyExchange 1 | TreeOfSoulsMentorReleased until UnaFindTheSeedSeen | not seen live |
| HoodedMentor | camp | 279 | own | Gossip 7, Quests 3, IdentifyItems 1, RespecPassivePoints 1 | UnaFindTheSeedSeen until IronCountKilled | Identify Items fixed 2026-12-01 (it played an empty talk); Refund Passives behind the switch; "Follow the Beast's trail" travels with `Game_POE2_QUEST_TRAVEL=1` |
| HoodedMentorAfterIronCount, HoodedMentorVisitedAct2 | camp | 280, 282 | HoodedMentor (`_10`) | as HoodedMentor | IronCountKilled; Visited-G2_1 | not seen live |
| HoodedMentorInjured | camp | 281 | own | Quests 2, Gossip 1, IdentifyItems 1, RespecPassivePoints 1 | TreeOfSoulsMentorReleased until UnaFindTheSeedSeen | not seen live |
| ExecutionerFemaleNPCTown (Leitis) | camp | 317 | own | Gossip 7, Quests 1, QuestReward 1 | ExecutionerFemaleNPCReturnToClearfell | not seen live |
| HoodedMentorOldForestInTree | Grelwood, Tree of Souls | 300 | none | none (the data's); bark 7704–7706 on the approach (S→C `0x1f2`, "Barks") | until TreeOfSoulsMentorReleased (transition, sent in place: the descent and the ReleaseSin interlude) | live 2026-12-01: no option, as the data says; the tree's talk is the summoned Una's. He stood on the ground: fixed 2026-12-01 with his line's fixed height (z −192, "Bound in the tree"), live 2026-12-24 up the trunk; the descent too. The bark is not seen live |
| UnaTreeSummon (summoned) | Grelwood, Tree of Souls | 286 | own | Gossip 7, Quests 4 | summoned by the "Summon Una" point (1_4 SummonAlly; UnaSummonAllySummoned keeps her there on a later entry): out of the portal (spawned 0), then spawned 1 after 2666 ms; hidden from TreeOfSoulsMentorReleased (walk 1, in place: she walks to the kneeling Una) | served since 2026-12-01 with the quest objects (regenerate `quest-objects.json`); portal exit and in-place lines since 2026-12-03; not seen live |
| HoodedMentorOldForest (fallen) | Grelwood | 301 | none | none | released 1 and transitioned with TreeOfSoulsMentorReleased (sent in place: he descends and lies down); never targetable (its `.ot`) | placed since 2026-12-01 (the Preload carries nothing; regenerate `server-objects.json` for its `"baseEvents"`); not seen live; invisible on a visit after the release: fixed 2026-12-03, created transitioned ("A later visit"); his HoodedMentorController placed and linked since 2026-12-04 (S→C `0x304`, regenerate `quest-objects.json`; not linked on 1.0). Live 2026-12-24 on 27491293 ("The release on the 1.0 client") |
| UnaTreeSummonKneeling | Grelwood, Tree of Souls | 287 | own | Gossip 6, Quests 4 | TreeOfSoulsMentorReleased until TreeOfSoulsReturnToUnaInClearfell | placed since 2026-12-01 (regenerate `server-objects.json`); live 2026-12-24 ("The release on the 1.0 client") |
| ClearfellPosting3 ("Notice of Criminality") | Clearfell | 306 | own | Gossip 1 (its text, NPCTextAudio 7619) | always | placed since 2026-12-01; not seen live |
| Story glyphs: HusbandEntranceGlyph "Draven's Dictum", WifeEntranceGlyph "Asinia's Proclamation", LostSonGlyph "Sorrowful Memoriam", LostDaughterGlyph "Grieving Epitaph" | Cemetery (G1_7, generated) | 671, 672, 673, 674 | own | Gossip 1 each | always | placed since 2026-12-01 (regenerate `server-objects.json`): before, no generated area's NPC had a row; not seen live |
| CanopyGlyph1 "Notice of Amnesty", HuntingGroundsSignpostGlyph "Ogham Village" | Hunting Grounds (G1_11) | 313, 964 | own | Gossip 1 each | always | as the Cemetery's glyphs |
| ManorGlyph1–3, ManorJournalGlyph1–2 ("Count's Orders", "Count's Decree", "Brutal Orders", "Geonor's Journal" ×2) | G1_14 (glyphs), Ogham Manor G1_15 (journals) | 320–324 | own | Gossip 1 each | always | as the Cemetery's glyphs |
| Tile glyphs: ClearfellPosting1 "Proclamation", OldForestGlyph1 "Count's Sentencing", GrimTangleGlyph1 "The Way Out" | camp (G1_town), Grelwood (G1_4), Root Hollow (G1_10) | 304, 307, 309 | own | Gossip 1 each (7618, 7621, 7731) | always | placed since 2026-12-01 ("Tile NPCs" below; regenerate `server-objects.json`); not seen live |
| VillageGlyph1 "Count's Decree" | Ogham Village (G1_13_2) | 325 | own | Gossip 1 (7624) | always | placed since 2026-12-01: its room is a pre-unique room, which the dungeon generation now places ("Tile NPCs" below); seen on its post 2026-12-26 |
| UnaGrimTangleSummon | Grim Tangle (G1_6), summoned at the 1_6 SummonAlly | 288 | own | Quests 2, Gossip 4 | summoned by the point (UnaGrimTangleSummonAllySummoned keeps her there on a later entry), out of the portal as the Tree's Una; before 2026-12-03 she stood at the point from the area's start in spawned 0 | quest object; created under her NPCs Id since 2026-12-01 (before: the `.ot` path, no NPCs Id, so no option); regenerate `quest-objects.json`. Her song ("Fey Spirits", DirtyStateMachine) is sent in place since 2026-12-03 |
| BitterGuy ("Lachlann the Lost") | Cemetery (G1_7) | 299 (Id `Metadata/Monsters/NPC/BitterGuy`) | own | Gossip 9, Quests 4 (incl. "Family Reunion", "The Gate") | `visible` 1 | served since 2026-12-01 as a monster-shaped NPC (above: MonsterVarieties row 198 at the area's level, the player's team, his shared timer); regenerate `server-objects.json`; not seen live. Since 2026-12-04 his dialogue opens with his `bitterguy_interaction_start` (S→C `0x2ba`; "The interaction start"). "The Gate" (option 12) sets BitterGuyGraveyardGateOpened; option 7's transformation is the boss framework's. His idle bark (`LachlannWildGetOnWithIt_Random`) is his client timer `idle_talking_timer` while `idle_talking` is 1: when the server starts either is not in the client files, so neither is sent |
| TormentNPC ("Delwyn") | Hunting Grounds (G1_11) | 693 (Id `Metadata/Monsters/NPC/Torment/TormentNPC`) | own | Gossip 14, Quests 2 | – | served since 2026-12-01, as Lachlann (MonsterVarieties row 2274; no model in his `.ot`); not seen live. His lines (Delwyn_Wild_FirstCallout_* by ascendancy, SubsequentCallout, MapsCallout*, SacredWisp*, PlayerDies) are client Functions (`PlayFirstEncounterLineStory`, `PlaySubsequentEncounterLineStory`, `PlayFirstKillLine`, `PlayFightAudio`, `PlayerDeathAudio` …, `arg1` the player, each played only on that player's client) the server calls with GEAL `CallOnClient`, S→C `0x2ba` ("The server's call of a client Function"). They belong to his hunt (the Delwyn* quest flags), which is not served, so nothing sends them on its own; `/geal <Function>` calls one on him (test aid) |
| FinnHuntingGrounds, FinnCanopy | Hunting Grounds (G1_11), Freythorn (G1_12) | 292, 293 | own | Quests 2; Quests 2, QuestReward 1 | summoned (`emerged` 1); Hunting Grounds: until he has spoken (t208/t209 finish flags) | served since 2026-12-01 with the quest objects (regenerate `quest-objects.json`); not seen live. Brought by the "Summon Finn" points, room lines of the ritual rooms beside their altar: `1_11/Objects/SummonFinn` (1_11 ritual_01..05.arm, tagged "finn_summon"; (969, 862) with seed 1, the altar at (1000, 862)), `1_12/Objects/SummonFinn` (ritual_1..3_0N.arm, one per CanopyRitualAltar) and `1_12/Objects/SummonFinnBoss` (arena_bloodsparrow.arm, by CanopyBossRitualAltar); each .ot's Preload names its Finn. A click sets `activated` 1 (the portal, in place) and Finn is created at the point in `emerged` 0 (`on_or_create_state_emerged_0`: emerge_portal_01), then `emerged` 1 in place at that clip's end, 2666 ms (since 2026-12-03, `Poe2QuestObjects.Summon.EmergeMs`): `Art/Models/NPC/Finn/rig.amd` emerge_portal_01 is a 2666 ms "once" clip whose end the .ot hands to idle_01 itself (`on_end_emerge_portal_01`), the idle `emerged` 1 starts with targeting; the same .ot hides him `Delay( 2.933 )` after leave_through_portal_01, that clip's 2933 ms, so its hand-overs follow the clip lengths. That the real server's own timer is that length is this reading (no file gives it). On a later entry he is created in `emerged` 1; the Hunting Grounds click also sets SummonedFinnHuntingGround (QuestFlags 4537: named as the other summon points' hide_flags, SummonedAlvaWaterways …; no client file names it), so he is there on a later entry until he has spoken; Freythorn has no flag, a summon lasts the instance. **Shown:** the points' `visible` starts at 0 with no quest-flag rule (the 1_4 / 1_6 SummonAlly have `visible = 1` and a rule); no client file or string (`finn_summon`, `SummonedFinn`) says what sets it, and the altars' StateMachine (`current_state` 3 "finished") is server_only. The boss point shows with CanopyQuestBossDefeated (QuestStates 94: defeating the King "cleanses the altar"); the others from entry, because the ritual altars are not served. **Not proven:** that the real server shows them when the altar beside them finishes. The altars (`HuntingGroundsRitualAltar.ot`, `CanopyRitualAltar.ot`: InanimateObject with Stats and Life, `current_state` 0 monsters around, 1 ready, 2 the revived monsters' fight, 3 finished, 4 reward bought, `interaction_enabled`) are the Ritual league's encounter: serving them means its revive-and-fight and its reward shop, not only their components, so they are still not served (checked 2026-12-03) |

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

## Barks

A bark is an NPCTextAudio line an NPC says on its own (voice, speech bubble, subtitle). The client plays one from a
script (`PlayTextAudio` / `QueueTextAudio` in an `.ot` or `.ao`) or from the server's **S→C `0x1f2`** (object, NPCs row
of the speaker, NPCTextAudio row, delay, mode, interrupt, bone; layout and handler in
[poe2-client-messages.md](poe2-client-messages.md), `InstanceNpcsPoe2.TextAudio`). The client keeps each played line's
Id for the row's `_8` ms (the Act 1 barks' 100000) and drops a repeat within that time, so the server may send on
every trigger. `Game_POE2_BARKS=0` turns the server's barks off (on by default; `Poe2Barks`,
`InstanceSessionPoe2.Barks.cs`).

Act 1's barks (NPCTextAudio rows of the Act 1 NPCs that no NPCTalk row plays; build 26744644), by who plays them:

| Lines | Speaker | Played by | Status |
|---|---|---|---|
| 7704–7706 HoodedOneHelpWild1–3 "Mortal! Please...!" / "Help me...!" / "Free me...!" | the Hooded One in the Tree of Souls (G1_4 Grelwood, NPCs 300; not the Riverbank or Clearfell) | the server: no client file names them | **sent** (`0x1f2`, mode Play) when the player comes within 50 cells of him until TreeOfSoulsMentorReleased, one of the three at random. The 50 cells, the circle and the flag are his `.ot`'s client ProximityTrigger (radius in grid cells around the object's grid position: `0x141dbb8c0`, circle test `0x141dbb164`), which shows the "Tree of Souls" title card on the same approach; that the real server's bark uses it, and its pick among the three, are not in the client files. Not seen live |
| 9513–9515 LeitisWildShout_Random | Leitis (ExecutionerFemaleNPC) | her `.ot`: ProximityTrigger radius 250, "players, alive", once, unless awakened or transitioned | the client's; served with her quest object |
| 9516–9517 LeitisWildAtExecutioner(_2) | Leitis | the Executioner's `.ot` (GuillotineExecutioner) | the client's, with his fight |
| 7548 UnaTreeIdleCallOut, 7549 UnaTreeKeepGoing | the Tree's Una (UnaTreeSummon) | her `.ot`: `on_timer_stabthetree` (a 30 s state timer) and `on_state_spikesused_1` | the client's |
| 7683–7694 LachlannWildGetOnWithIt_Random | Lachlann (BitterGuy) | his client `on_timer_idle_talking_timer` while the shared state `idle_talking` is 1 | not played: no file says when the server sets `idle_talking` or starts the shared timer |
| 8277–8281 RustKingSpecialA, …SpecialBRandom, …Obelisk, …SwordSummon; every Act 1 boss's move and death lines | the bosses | their `.ot` skill events (`on_effect_start_<effect>`, Life `on_death`) | the client's: the server sends the move (wave 75). A boss's intro line is its `.ot`'s `on_effect_start_CTS1BossFightStart`, played when the server starts that action (BossBase's introsequence, wave 89) |
| Count_NoNooseThisTime "No noose this time..." | Count Geonor (MonsterVarieties 1542) | `BaronHumanForm.ot`'s client Actor `on_effect_start_CTS1BossFightStart` (QueueTextAudio, with `PlayCharacterAudioEvent( IronCountRemoveHeadReply )`) | **sent** since 2026-12-01: his fight starts with CTS1BossFightStart (BossBase's starting effect, in his Actor list from bosses.json) as every BossBase boss's; the framework only sent it for a variety created in stance n > 1 and his Stance is "", so `GeonorScript`'s intro names it. Not seen live. His ACT's pre-fight stance2 (`sit_idle_01`, ChangeToStance1 `emerge_01` 7066 ms) is not used: what creates him in stance2 is not in the client files, so he stands up without the emerge. His pre-fight Functions (`first_encounter` / `second_encounter`: Count_DigYouFools2–4 by the variables `pre_fight_dialogue_1/2`; `third_encounter`: Count_YesMore; `listen_to_countess`) are the server's calls, S→C `0x2ba` ("The server's call of a client Function"); their triggers are not served |
| 7661 FinnWildLeavingHuntingGrounds | Finn in the Hunting Grounds (NPCs 292) | `FinnHuntingGrounds.ot`'s client `on_state_depart_1` (PlayTextAudio, then `leave_through_portal_01`) | the client's: the server sets `depart` 1 on his options' `SetStateTo( depart, 1 )` ("What an option does") |
| 7637 FinnWildHuntingGrounds "Well, this is ominous." | Finn in the Hunting Grounds | no client file names it (his `.ot` plays only 7661) | not sent: no trigger in the files (his `emerged` 1 only shows him and starts `idle_relaxed`) |
| 9532 CountessA1SoMean | the Countess in Ogham Manor (NPCs 302, `Metadata/Terrain/Gallows/Act1/1_15/Objects/Countess.ot`) | her `.ot`'s client `on_state_time_to_go_1` (QueueTextAudio) | the client's once the server sets the shared state `time_to_go` 1 (her `encounter_sequence` 4 plays `baron_leave_01`); when the server sets either is not in the client files, so neither is sent |
| 9530 CountessA1OpenerHim, 9531 …OpenerHer | the Countess | her client Function `interloper` (by `IsMalePlayer()`) | not played: the server's call is S→C `0x2ba` ("The server's call of a client Function"), but nothing places the Countess (no 1_15 room, tile or `.ot` names her) and when the server calls it is in its scripts |
| 9533–9540 CountessA1PlayerDies1–2, Encouraging1–6 | the Countess | no client file names them | not sent: no trigger in the files. 9541 CountessA1Letter is the text of TheCountessLetterGlyph (NPCs 303), which nothing places ("Tile NPCs") |
| 7707 HoodedOneReleasedTalk, 7708 HoodedOneGiveQuest, 7709 HoodedOneOldForestWildDepart (`_8` 1000000), 9781 HoodedOneNewReleaseThanks, 9783 HoodedOneNewTravelEast | the released Hooded One (NPCs 301, 279) | the server (no client file names them: `HoodedMentorOldForest.ot` only plays `idle_tree_descend_01` / `idle_laying_01` on `released` 1; no table of the build references the rows) | not sent: no file says when (the release sequence after the third stake is server logic) |
| 7662 LachlannWildShout_Random, 7664 …OpeningGate, 7668 …WalkToGraves, 7669 …FindGraves, 7670 …ReturnToFight, 7695–7696 …ReturnWithKeys | Lachlann | the server (`BitterGuy.ot` names none) | not sent: their triggers (his walk to the gate and the graves, the keys' return) are not in the files |
| 8276 RustKingEmerge "This is our land. We stand united!" (NPCs [440]) | the Rust King | no `.ot` names it | not sent: the Rust King's fights out of the obelisks are not served |
| 11722, 11724 (HusbandBoss_Glyph2), 11730–11731 (WifeBoss_Glyph2); 11725–11728 (HusbandBoss_Glyph3), 11732 (WifeBoss_Glyph3) | the Cemetery's glyphs LostDaughterGlyph (674) and LostSonGlyph (673) | not barks: each glyph's one Gossip option plays one row of these groups (NPCTalk 1585 "Draven's Epitaph" 11723, 1584 "Asinia's Memoriam" 11733); the others are the same texts' other takes and the other parent's text for the same glyph | not sent: no NPCTalk row or file names them (every table referencing NPCTextAudio searched, 2026-12-01) |
| 7528, 7545, 7551, 7556–7569, 7652, 7673–7677, 7710–7724, 8012–8013, 8200–8201, 9758, 9771–9772 (gossip and story lines) | Una, Renly, Finn, Lachlann, the Hooded One, the Clearfell guards, Mortimer | no NPCTalk row, no script | not sent: no trigger in the files |

**The vendors' lines** (since 2026-12-01) are NPCVendorDialogue rows (199; loader `0x141683d80`): NPC[] (NPCs rows),
NPCAudio (the NPCTextAudio `_Random` group head), DialogueCondition[] (NPCVendorDialogueConditions rows, whose `_5` is
the event: 0 buy, 1 sell, 2 shop open, 3 close after a purchase, 4 close without one, 5 Expedition take, 7 buyback;
Rarity, ItemClass and Words narrow a buy). Act 1: Renly rows 0–3 (BuyArmour 12141 ArmourBuy, BuyWeapon 12163 WeaponBuy,
Sell 12205, OpenShop 12185), Finn 16–21 (GambleNormal / Magic / Rare / Unique 13246 / 13226 / 13270 / 13283 by rarity,
OpenShop 13297, Sell 13313), Una 22–26 (BuyFlaskLife 13330, BuyFlaskMana 13344, BuyGeneric 13354, OpenShop 13399, Sell
13414); no Act 1 vendor has a close or buyback row. The client picks the NPC's row for an event and plays it
(`0x141698f20`, row match `0x1416992e0`, through the instance's text audio slot `+0x220`):
- open: the vendor window `0x140612f30` when it gets its NPC, once per opening after a close (window `+0x580`); close:
  `0x140613160` (kind 3 when an item was bought, window `+0x584`, else 4); buy: `0x14064f640` with the bought item, once
  it is in the player's inventory. The client's own; nothing from the server.
- sell and buyback: no client code passes these kinds. They come from **S→C `0x2e5`** (u8 route, u16 kind, u32 NPC
  object; reader `0x14217aff0`, per-player dispatcher `0x1421160a0` case `0x14211a41e` → instance `+0x230`
  `0x14168e570`), which the server sends after a sale in the vendor window (C→S `0xae` / `0xad`) with kind 1 and after a
  buyback with kind 7 (`InstanceSessionPoe2.Shops.cs`, `InstanceNpcsPoe2.VendorDialogue`; with `Game_POE2_BARKS`). That
  the real server sends it on the sale itself is inferred from the client having no other path. The Disenchant sale
  (`0xd9`, paid in shards) sends nothing: whether it counts as a sell event is not in the files.

## The server's call of a client Function

A server script's GEAL `CallOnClient( f )` runs the Function `f` of an object's `client { Functions { } }` section on
the client. The client never runs `CallOnClient`, `CallOnClientForPlayer` or `CallOnBoth` itself: the builtin table
`0x1400e7470` names them (UTF-16 `0x143599aa8`, `0x143599ac8`, `0x1435999c0`) and the second table `0x1426dfbf0` marks
them kind 2 with `SendGlobalConversation`, the server-side builtins. The call reaches the client as **S→C `0x2ba`**
(world group; `InstanceGealPoe2.CallFunction`, layout in [poe2-client-messages.md](poe2-client-messages.md)): the
target object, the Function's name hash and up to 8 arguments (`arg1`…). The world handler `0x142143b00` takes code
`0x2ba` first (`0x142143b74` → `0x1421444fb`) and calls **`0x141d885f0`**, which binds the arguments, finds the
object's Functions component and runs the entry with that hash. The earlier search missed it: it followed the callers
of `0x141d88560`, and `0x141d885f0` does its own binary search of the same sorted 0x20-byte entries.

A name's hash is `0x14010bf70`: MurmurHash2 (seed 0) over its UTF-16LE form; the client's own table of the argument
names (`0x142f20658`, `0x142f1cb78`: `arg1` 0xb22c108d …) matches it. A Function that reads a variable (`this.x`)
gets it from **S→C `0x304`** (code `0x301`; `InstanceGealPoe2.SetVariables`), which sets an object's GEAL variables.

The Functions the server calls in Act 1 (`Poe2ClientFunctions`):

| Object | Functions | What they need | When the server calls them |
|---|---|---|---|
| Count Geonor (MonsterVarieties 1542; `BaronHumanForm.ot`) | `first_encounter`, `second_encounter`, `third_encounter`, `listen_to_countess` | `pre_fight_dialogue_1` / `_2` before the first two (the bracket `pre_fight_encounter_dialogue` 1–3: Count_DigYouFools2/3/4; the .ot's note gives the server's roll as 1–3) | not in the files. The encounters are named after the server-only markers `CountFirstSighting` (`hole_upper.arm` (251, 156)), `CountSecondSighting` (`hole_mid.arm` (233, 170)) and `CountThirdSighting` (`boss_entry.arm` (47, 145)): Transitionable and an empty ControlZone, whose radius a server script sets (GEAL `SetControlZoneRadius`, builtin `0x142050b90`), so the zone is not known. `listen_to_countess` "is called by the final miner that dies" (his .ot): `boss.arm`'s `BaronMinerPleb_` ×4 and `BaronMinerPlebThrower1/2`, which the server does not place |
| The Countess (NPCs 302) | `interloper` | – (plays by the local player's `IsMalePlayer()`) | not in the files; nothing places her (no Ogham Manor room, tile or `.ot` names her) |
| Lachlann (NPCs 299, `BitterGuy.ot`), Shambrin (`MarakethTrader.ot`) | `bitterguy_interaction_start`, `shambrin_interaction_start` | – | **called** since 2026-12-04 when the NPC's dialogue opens ("Monster-shaped NPCs", "The interaction start") |
| Delwyn (NPCs 693, `TormentNPC.ot`) | `PlayFirstEncounterLineStory`, `PlaySubsequentEncounterLineStory`, `…LineMaps` ×2, `PlayFirstKillLine`, `PlaySubsequentKillLine`, `PlayFightAudio`, `PlayerDeathAudio` | `arg1` the player (each plays only on that player's client), none for `PlayerDeathAudio` | his hunt's (the Delwyn* quest flags), not served |

Apart from the interaction starts, nothing calls them on its own yet. The chat command **`/geal <Function>`** (a test aid, `InstanceSessionPoe2.Geal.cs`)
calls one on the nearest object of the area that has it: its rolled variables (`0x304`), then the call with the player
as `arg1` where it takes one. Not seen live.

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
| Finn (Hunting Grounds, Freythorn) | Ominous Altars start / Freythorn ("Talk to Finn … in Hunting Grounds") | 292: t208–t209; 293: t210–t212 | **fixed** (2026-12-01): summoned at the "Summon Finn" points (see "Per NPC"); his options play their talk (7638/7639, 7658) before FinishNPCChat and `SetStateTo(depart, 1)`, and t208 gives the quest (its `_5` CanopyQuestReceived) | the points' real show condition is not in the bundles (shown from entry; the boss point after the King) |
| The Hooded One (camp) | Identify Items, Refund Passives (function); Act 2–3 options under the later NPCs | 279: t278–t289; 281: t290–t294 | yes; Refund Passives opens the tree (`Game_POE2_OPEN_SCREENS`) | complete |
| The Hooded One (Grelwood tree) | "first met in The Grelwood"; poe2db: barks HoodedOneHelpWild1–3, HoodedOneReleasedTalk | 300: none; NPCTextAudio 7704–7709 | no option, as the data; 7704–7706 sent as a bark (`0x1f2`) | the Hooded One fix (the tree's talk is the summoned Una's); the bark not seen live |
| Leitis | (no options listed) | 317: t226–t234; 318 (Ogham Village): t224–t225 | yes (camp; quest object in G1_13_2) | complete |
| Mortimer | Lurking Creatures, Introduction, The Mad Wolf, Thanes (the Rise of the Abyssal league) | 295 DogTrader: t213–t223 | no: the wiki says he is no longer in Clearfell; the camp's `DogTrader_Entrance` is client-only | matches the wiki |
| Lachlann the Lost | Introduction, Praetor Draven, Uprising, Ogham, Before Phaaryl, Asinia The Consort, Draven Defeated, Asinia Defeated | 299 `Metadata/Monsters/NPC/BitterGuy`: t251–t263 (and The Gate, Family Reunion) | **fixed** (2026-12-01): placed by G1_7 and written as a monster-shaped NPC ("Which object, which options") | regenerate `server-objects.json`; check live that his 13 options show and a click talks |
| Delwyn | (Hunting Grounds; dialogue not listed) | 693 `Metadata/Monsters/NPC/Torment/TormentNPC`: t1588–t1604 | **fixed**, as Lachlann (placed by G1_11) | as Lachlann (17 options) |
| Cemetery glyphs (Asinia's Proclamation, Draven's Dictum, Grieving Epitaph, Sorrowful Memoriam) | the Cemetery's "Environmental lore" | 671–674: one Gossip each | **fixed**: placed by the generated G1_7 but dropped (no row) | regenerate `server-objects.json` |
| Other generated Act 1 glyphs (Notice of Amnesty, Ogham Village signpost, the Manor's orders and Geonor's journals) | – | 313, 964, 320–324 | **fixed**, as the Cemetery's | as above |
| Act 1 glyphs on tiles and in a pre-unique room | – | ClearfellPosting1, OldForestGlyph1, GrimTangleGlyph1, VillageGlyph1 (304, 307, 309, 325) | **fixed** (2026-12-01) | tile `.tmd` records and Ogham Village's pre-unique room ("Tile NPCs"); the earlier search had read `.arm` / `.tgr` / `.tdt` only, and the captures record room lines only |
| Act 1 glyphs nothing places | – | GrimTangleGlyph2, GrimTangleGlyph3, RedValeGlyph1, BurningVillageGlyph1, LachlannDroppedLetter1, LachlannGraveGlyph, ClearfellPosting2, TheCountessLetterGlyph | no | not derivable ("Tile NPCs": the evidence per glyph) |
| Shambrin | Introduction, Balbala the Traitor, Blindness, The Faridun, Risu, The Hooded One, Zarka, Asala, Jamanra | 330: all, plus the quest and reward rows | yes (later file) | complete |
| Zarka, Sekhema Asala, Risu | (no options listed) | 331, 338, 360/361 | yes | – |
| Servi, Oswald, Alva (Act 3) | Servi: Introduction; Oswald: Explorer's Guide (journal); Alva: none in Act 3 | 407, 403 (+ OswaldDeathJournal 558), 393 and its variants | yes | complete |
| Doryani | Act 3: The Ruins of Utzaal; endgame: Devastation, The Immediate Danger, The Tower, Leylines | 411: 3 rows; 413: 101 rows incl. all four | Act 3 yes; **hub fixed** (not in the old later file) | regenerate the later file |
| Zelina (hub) | Introduction, The Trial of Chaos, Alva, The Demon of Atzoatl, Studying the Archives, Surface Cultures, The Maraketh, The Karui, The Ezomytes, Trarthus, The Azmeri, Oriath, Primevals, Precursors, Ritual Altars, Audience with the King, The King in the Mists | 626 BloodPriestFemale: all 17 and 9 more | **fixed** (hub) | as Doryani |
| Alva (hub) | Ziggurat Refuge | 624: 24 rows; Select Hideout / Select Guild Hideout | **fixed** (hub); the hideout list opens (`HideoutSelectionWindow` 0x1e, now in `Poe2Screens`) with `Game_POE2_OPEN_SCREENS` | the window's data is not sent (not seen live) |
| Dannig (hub), Zolin, Makoru, Farrow, the catatonic Hooded One | – | 630, 627, 966, 207, 637 | **fixed** (hub) | Dannig's BuyExpeditionItems / OpenExpeditionMap rows have no script: played as talks |

## Open

- What the real server does on a click on an NPC with no option (the tree's Hooded One): we open the dialogue
  (`0xa3` `0xff`) and the client shows it empty. The NPC component's creation data (reader `0x141da3f80`): the first
  byte against the component's `+0x20` (built 1, `0x141da3930`; a change calls its vtable `+0xc8` / `+0xc0`), the
  second against `+0x21`, seeded from the type's `marker_enabled` (vtable `+0xd0` on a change); what `+0xc0`/`+0xc8`
  do (talkable?) was not followed.
- **Barks whose trigger is the server's** ("Barks" above): the released Hooded One's lines, Lachlann's walk and
  `idle_talking`, the Countess' (`time_to_go`, PlayerDies, Encouraging), Finn's 7637. The message is known (`0x1f2`);
  when the real server sends each is not in the client files.
- **When the server calls the client Functions** ("The server's call of a client Function"): the message is known
  (S→C `0x2ba`); the triggers are server scripts (Count Geonor's sighting zones' radius, the miners' fight, the
  Countess' placement, Delwyn's hunt), as is the Caravan stop's `globals.clearsandstorm.CallOnClient( ClearTheSand )`.
- `TalkReach` 6 cells is ours; NPC.ot's InteractionAction has `interaction_distance_override = 15` (unit not checked).
- The IdentifyAll sound and an "items identified" chat line (PoE1 sends ClientStrings `IdentifyItemsChatMessage`).
