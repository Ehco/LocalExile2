# PoE2 quests: state, rewards and per-quest status (Steam build 26744644)

How the Gateway runs PoE2's quests, and where each quest the server can reach stands. Sources: the Quest,
QuestStates, QuestFlags, NPCTalk, NPCs, QuestRewardOffers, QuestRewards, QuestItems and QuestStaticRewards tables, the
`.ot` scripts of the quest NPCs, and the waves of [PORTING-POE2.md](../../PORTING-POE2.md) (27, 50, 97, 102, 103). The Act 1
and Act 2 main quests step by step (every QuestStates step, its setter and status, the gates) are in
[poe2-quests-act1-2.md](poe2-quests-act1-2.md).

## How a quest moves

- **Flags are the state.** The character's quest flags (QuestFlags Ids) are kept by the Gateway and saved by Auth. The
  client gets the whole set as a Player component update (`0x2f9`, `InstanceQuestsPoe2.PlayerQuestFlags`) whenever
  one changes. The client builds the quest tracker and the quest log from the flags itself: each QuestStates row is a
  step with FlagsPresent / FlagsMissing, and the lowest Order whose flags match is shown. No tracker message exists.
- **What sets flags on the server:** an NPC dialogue option (its start flags at once, or when the talk is closed for
  a Quests option; its finish flag), the NPC's "met" flag when its dialogue ends (NPCs `QuestFlags`), entering an
  area (WorldAreas FlagOnEntered, plus the flags a camp grants), a quest item picked up (QuestItems TriggeredQuestFlag,
  the "held" flag) or used / handed over (the "used" flag), a reward taken (QuestRewardOffers QuestFlag), a boss's fight
  and kill (`Game_POE2_BOSSES=1`, or `Game_POE2_QUEST_KILLS=1` at the boss's spot), the Act 1 quest objects
  (`Game_POE2_QUEST_OBJECTS=1`) and the NPC script calls the server carries out (EnableWaypoint, AreaTransitionTo,
  ForceInteractWithNPC, SendOpenScreen).
- **Not derivable from the client's data:** flags no table row, `.ot` script or NPCTalk row sets. They are set by the
  official server's own quest scripts, which the client does not ship: most "…Seen", "…Nearby", "…Received" and
  "…Active" steps (the client `.ot` files only read them, e.g. Baron's `PlayCharacterAudioEvent( ManorSeenCountBelow )`).
  The server leaves them unset; the tracker then skips those steps' texts.

## The quest reward window

A QuestReward dialogue option names a QuestRewardOffers row (NPCTalk `QuestRewardOffersKey`); its QuestRewards rows are
the items, in RewardOrder.

- **Window or hand-over.** QuestRewardOffers column `_6` (the row's `+0x3d`, `quests.json` "direct") is set on exactly
  the offers whose rewards are all quest items and that have no QuestFlag (UnaLute's Book of Specialisation,
  TreeOfSouls' Spikes, FindTheSuicideNote …; checked on all 139 rows). A direct offer of **one** item is handed over
  (into the main inventory, its held flag set). **Every other offer opens the window**, one item or several: live
  2026-12-01 the official client opened it for Renly's TheMiller (one Uncut Skill Gem, `_6` false). A direct offer of
  several quest items (CleanseTheSnakePit's three Venom Draughts, Act4RescueMedicineWoman's two totems) is a choice of
  one, so it opens the window too (not seen live). The client's window code reads the row's `+0x2c` (take button),
  `+0x3c`, `+0x3e` (title) and `+0x52` but not `+0x3d`: the choice is the server's.
- **Offered by the NPC itself** (2026-12-26; `InstanceSessionPoe2.UnseenReward`). Continue at the end of a talk opens the
  first reward the player may take whose QuestFlags1 flag ("…RewardSeen") is unset, and a click does the same when the
  speech has been heard already; so each is offered once, and one closed without a pick stays in the option list.
  Evidence: the client's search for an NPC's next talk (`0x142207490`, build 1.0.1) leaves out only AtlasTalk, not
  QuestReward; PoE1's official server sends the reward window right after the speech, with no option request between
  (LocalExile `Agents/docs/protocol/17-npcs.md`, capture 20261105-222849). No official PoE2 capture shows it yet.
  On `0xa8` the client's window hides the dialogue (`0x14115da10`) and reads the NPC of the last `0xa3`, so a reward
  offered at the click is sent after the option list.
- **S→C.** The choices go into the reward inventory `0x600` (manager 1: `0xdf` then `0xde`), then `0xa8`: u8 route,
  u32 BE inventory, u16 BE QuestRewardOffers row (bit 15 a flag, sent 0). Reader `0x1421662e0`; the local player's
  dispatcher `0x1421160a0` (case `0x142116d6a`) sets the dialogue state `+0x81d0` = 2 and calls the listeners at
  `+0x12d0`; the game UI's listener `0x140ff0780` (registered by `0x140fe08e0` at `0x140fe2501`) opens the panel at
  game UI `+0x860` through `0x140ddbce0` (inventory, row), which looks the row up (0x76-byte rows) and plays
  "FourQuestReward".
- **C→S, the pick.** C→S `0xa9` (the method `0x14047c3c0`, shared by 24 grid vtables, that places a held item taken from
  a manager-1 grid: item id, target inventory, x, y) puts the choice at that cell of the main inventory (the first free
  cell when it is taken); `0xad` (the grids' Ctrl + click `0x140476f80`) at the first free cell. Then the offer's gold,
  its QuestFlag (or the option's excluded "…RewardTaken" flag) and the item's held flag; the `0x600` grid is emptied
  and the dialogue ends (`0xa3`, object 0). That the panel's grid goes through `0xa9` is PoE1's rule (its `0x88`, seen
  live there); on PoE2 it is still to see live.
- **Closing the window** (Esc, `0xa4`) ends the dialogue and leaves the reward: the option is offered again.
- `Game_POE2_REWARD_WINDOW` is on by default; `0` gives the first item at once (the old behaviour).
- Code: `InstanceSessionPoe2.QuestObjects.cs` (`TakenInWindow`, `OpenRewardWindow`, `ClaimReward`),
  `InstanceSessionPoe2.QuestItems.cs` (`GiveQuestReward`), `Poe2Quests.RewardOffer.Direct`; tests
  `QuestRewardWindowPoe2Tests`, `Act1QuestObjectsPoe2Tests`.

## Act 1

Status: **works** (every step's flags have a setter, untested live where noted), **partial** (the quest completes;
some tracker steps or side flags have no setter), **blocked** (the quest cannot complete with the switches named).
Switches: B = `Game_POE2_BOSSES=1` (or `Game_POE2_QUEST_KILLS=1` for the kill flags and drops without the fight),
O = `Game_POE2_QUEST_OBJECTS=1`. Without B no Act 1 boss exists; without O the quest objects are not there.

| Quest (Quest row) | Status | Needs | What the server does | Missing, and why |
|---|---|---|---|---|
| Reaching Clearfell (0, TheMiller) | works; reward fixed | B for the Miller's fight in G1_1 | The camp grants MillerDefeated (and Visited-G1_1); Renly's / RenlyIntro's option 1 opens the reward window (Uncut Skill Gem); the pick sets MillerRewardTaken. Met-Renly moves Renly to the forge | G1_1 grants SamuelDyingWords before the encounter. The wounded man's option sets SamuelZombieAttackSeen. Cinematic timing remains open |
| Treacherous Ground (1, MudBurrower) | works | B | Renly 16 gives the quest; the Devourer's fight sets MudBurrowerQuestSeenMudBurrower, its death MudBurrowerQuestDefeatedMudBurrower; Renly 17 then 18: the reward window (Uncut Support Gem at iLv4) and 100 gold | none |
| Secrets in the Dark (2, TreeOfSouls) | partial | O, B | Una 13 gives the quest; the Red Vale's obelisks open in turn and drop Runed Artifacts 1–3 (held flags PickedUp1–3); Renly 19 forges them (the runes leave), Renly 20 hands over the Spikes (direct); the three stakes set RuneOne/Two/ThreeSpiked and the third TreeOfSoulsMentorReleased | Una at the tree: the "Summon Una" point (1_4 SummonAlly) sets UnaSummonAllySummoned and brings UnaTreeSummon (row 286), whose NPCTalk rows set UnaTreeIntroSeen ("The Hooded One"), UnaTreeQuestGiveSeen ("Gather the Runes") …; the kneeling Una's "The Wound" sets TreeOfSoulsReturnToUnaInClearfell (poe2-npcs.md). Not implemented: the Rust King fights out of the obelisks. Not derivable: TreeOfSoulsTreeSeen, TreeOfSoulsRedValeReceived, …RunesSeen, …FightActive, …AllRunesPickedUp, …RunesPickedUp (no row sets them) |
| The Mysterious Shade (4, ReviveHoodedMentor) | partial | O, B | UnaHoodedOneInjured 0 sends the player to the Grim Tangle; its summon point and Una there clear the roots (UnaGrimTangleOpenRoots; her script's GrimTangleRootsUnblocked opens the four roots blockers, sent since 2026-12-04); Lachlann's boss drops the ring; Una takes it (RingOfTheCountUsed) and the forced dialogues with the Hooded One play | Not derivable: GrimTangleEntranceSeen, GrimTangleRootsSeen (tracker texts only) |
| Finding the Forge (5, RenlysTools) | works | O (or `Game_POE2_BENCHES=1`) | Renly 23 introduces it; the Blacksmith's Chest in Ogham Farmlands gives the tools (CraftingBenchToolsHeld); Renly 24 takes them and the bench appears with `Game_POE2_BENCHES=1` | The chest giving the tools is our assignment: no table names the chest's drop |
| The Lost Lute (6, UnaLute) | works | O | Una 15 gives the quest; the Lute Box gives the Lute (UnaLuteSeenLute, held UnaLuteQuestHaveLute): its lid plays from the Chest's S→C 0x1e4 alone, its `open` state being UnaLuteQuestDeliveredLute's (Lutebox.ot; since 2026-12-03 the opening no longer sets it, which jumped the clip to its end); Una 16 takes it (its DirtyTransition sends her lute in place, [poe2-npcs.md](poe2-npcs.md) "What an option does"); Una 17 hands over the Book of Specialisation (direct); using it grants 2 + 2 points | none |
| Sorrow Among Stones (7, GraveyardFight) | blocked at the reward; partial | B, O | The bosses' fights and deaths set the Husband / Wife seen and defeated flags and drop the two key pieces; near the memorial gate's blockers with both, GraveyardKeysUsed and BitterGuyGraveyardGateOpened are set; Lachlann's boss sets BitterGuyDestroyed. Since 2026-12-04 the gate's blockers and the arena's exit gate are sent and close the way until those flags ([poe2-quests-act1-2.md](poe2-quests-act1-2.md)), and Lachlann's dialogue opens with his `bitterguy_interaction_start` | Lachlann in the Cemetery is served since 2026-12-01 ([poe2-npcs.md](poe2-npcs.md), monster-shaped NPCs; not seen live): his options set BitterGuyQuestReceived, his gate talks BitterGuyGraveyardGateOpened; BitterGuyTransformationConversationHad's transformation into his boss is the boss framework's. Not implemented: his Tomb / Mausoleum NPCs; G1_7 has no capture. Not derivable: BitterGuyTombNearby, BitterGuyMausoleumNearby; the reward (offer GraveyardFight): no NPCTalk row offers it |
| Ominous Altars (8, TheOutcast) | works; reward fixed | B | Finn 15 gives the quest, or the Finn the Hunting Grounds' "Summon Finn" point brings (NPCTalk 208, its `_5` CanopyQuestReceived; poe2-npcs.md); the King in the Mists' fight and death set the altar seen and boss defeated flags; Finn 16, then 17: the reward window with the Ruby, Sapphire and Topaz Charms (one is taken) | Not implemented: the ritual altars (Buffs and Life components) |
| The Trail of Corruption (9, TheExecutioner) | works; reward fixed | B, O | The Executioner's fight and death; Leitis in Ogham Village is released, her options set ExecutionerFemaleNPCIntroduction and ReturnToClearfell (she leaves); the camp's Leitis 1 opens the reward window (Uncut Skill Gem at iLv15) | Not derivable: ExecutionerFemaleNPCFreed |
| The Mad Wolf of Ogham (10, TheIronCount) | partial | B | Leitis 2 gives the quest; the Count's arena and fight set IronCountArenaEntered / IronCountSeen, his death IronCountKilled; the Hooded One 6 / 7 / 8 end the act (G2_1's waypoint; travel with `Game_POE2_QUEST_TRAVEL=1`) | Not derivable: ManorSeenCountBelow (the client only plays its audio); the reward (offer TheIronCount): no NPCTalk row offers it |
| Side drops (Crowbell, Beira, Candlemass, the King in the Mists) | works | B | Each boss drops its quest item once (book, Beira's head, Candlemass' essence, Gembloom Skull); using it sets its used flag, whose QuestStaticRewards row grants the points, and whose hidden PassiveSkills row (`QuestFlagRewardPassive<flag>`, 1.0 and later) grants the stats | none |
| League quests in Act 1 (The Runeseeker, Grim Portents, Grave Tidings, Ancient Beacons, The Hunt Begins) | not implemented | | Entering their areas sets the Visited flags | The league mechanics (Expedition, Ritual, Incursion, Tormented Spirits) are not served |

## Acts 2 and 3 (`Game_POE2_LATER_ACTS=1`, not seen live)

Wave 103 built the boss seen / kill flags and drops, the item hand-overs (Zarka, Shambrin, Oswald, Servi), the
held-before flags, Act 3's forced dialogues, Oswald's and the Matriarch's transitions and the caravan stops' flags.
Every reward offer of the two acts now opens the window except the direct single quest items (FindTheSuicideNote's
book, AscentToPower2's key, HornOfTheVastiri's key); CleanseTheSnakePit's three Venom Draughts are a choice.

| Quest (Quest row) | Status | Flags with no setter (not derivable unless noted) |
|---|---|---|
| Earning Passage (16, CaravanRescue) | works | none |
| The Trail of Corruption (17, OpenTheDesertGates) | partial | the three Halani gates' opened / broken flags, LockedGateSeen, A2FoundryEntranceSeen, InSandstormTown, EndOfA2GoingWrongWay (the gate mechanisms are not served) |
| The City of Seven Waters (18, BurnTheWaterGoddess) | works | none ("Ignite the Goddess" needs `Game_POE2_QUEST_OBJECTS=1` too) |
| A Theft of Ivory (19, StealTheMastodonTusks) | works | none |
| A Crown of Stone (20, PryTheFlameRuby) | partial | TitanValleySealActivated (the Titan seals are not served) |
| Tradition's Toll (23, FindTheSuicideNote) | works | none (the corpse object is not served: the note's source) |
| Ancient Vows (24, MysteriousRelics) | partial | OneMedallionHeld, OneMedallionUsed, MedallionUISeen (the medallion choice is not served) |
| Ascent to Power (25, AscentToPower) | partial | the Salt Golem's seen / killed flags, the Sanctum relic altar and ascendancy device flags, HaveAscendancy (the Trial of the Sekhemas is not served) |
| Legacy of the Vaal (26, SearchForTheVaalRepository) | partial | 19 flags: the time portal, the generators, the water level, Alva's summons, Aggorat's entrance (the objects are not served) |
| The Slithering Dead (28, CleanseTheSnakePit) | partial | CrazySnakeLadySeen, CrazySnakeLadyChestOpened |
| Treasures of Utzaal (29, RaidTheTreasureVault) | partial | Oswald's summon in the vault (TreasureVaultSummonedOswald, …SummonAllySeen, …OswaldLoreHeard) |
| Tribal Vengeance (30, KillTheBogWitch) | partial | ServiG3MoragQuestSeen |
| The Trials of Chaos (60, Ultimatum) and league quests (Expedition, Ritual, Incursion, Abyss, the Trial of Time) | not implemented | the trials and league mechanics are not served |

The table is regenerated by walking QuestStates for each quest and looking for a setter of every FlagsPresent flag
among: NPCTalk start / finish / `SetQuestFlag` script flags of the served NPCs (`server-objects*.json`,
`quest-objects.json`), `quests.json` (entered, granted, offers' QuestFlags, quest items' held / used, met flags) and
the flags the PoE2 server code names (bosses, quest objects, triggers).
