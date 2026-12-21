# PoE2 port — handoff

For the 1.0 development branch, start with [1.0 status and tests](Agents/docs/poe2-1.0.md).
The client observations and setup instructions below were written for 0.5.5.

Read this first if you are picking up the PoE2 work. It covers where things stand, how to rebuild the test setup
from nothing, how to run a live test, and what to do next. The wave-by-wave findings (addresses, message layouts,
live results) are in [PORTING-POE2.md](PORTING-POE2.md). This file points into it and does not repeat it.

Last updated 2026-11-30 (waves 53–107; wave 102 is not merged yet). The client is **Steam build 26744644**
(78,442,840 bytes, sha256 `dfc10ef7…`, PORTING-POE2.md wave 37 and on); the addresses in the waves from 37 on are
this build's. Earlier waves (up to 36) were mapped on 0.5.5e / 0.5.5f: their addresses are kept for history and
moved on this build, while their message layouts and ids still hold unless a later wave says otherwise.

Most of the later waves are decoded statically and unit-tested but not seen live yet; each row below and each wave says
which. Live on build 26744644: login, the camp, NPCs, walking, combat with Chaos Bolt and Unearth, equipping with the
look and the skill bar, vendors and selling, the stash and its folders, the shop's balance, `/points` and purchases,
gem cutting and upgrades, the tutorial hints, the Mud Burrow's capture, and the level generator's live traces.
Waves 80–107 (2026-11-30) are static work and unit tests, none seen live; several sit behind switches that are off
by default until they are ("Switches of waves 80–107" and "Waves 80–107: what to check live", below).

## Where it stands

The real PoE2 Steam client (Steam build 26744644, patched with our login keys) logs in to our Auth with its Steam ticket and
enters Clearfell Encampment, served by our Gateway. Characters are created on the client's create screen and chosen
on its character screen; the player enters as the saved character (name, class model, level). The player has a HUD
and inventories, the area is drawn, and the player walks. The server's estimate of where the player is stops at
walls. Walking into the camp's gate takes the player to Clearfell, and its exit back returns to the camp. Clearfell's
monsters chase the player and hit it. The player has Punch and the dodge roll on its skill bar; Punch on a monster
walks the player to it and punches; the monster loses life and dies, and the kill gives experience (the level is saved).
At 0 life the player dies, gets the death screen and can resurrect at the area's arrival point. The camp's NPCs,
waypoint, stash and well are there; an NPC's dialogue plays its talks and sets the character's quest flags, which
are saved and drive the NPCs' states; the waypoint opens the World panel and travels to an activated waypoint. The
passive tree allocates and refunds nodes, saves them, and their stats reach the character sheet.

| Part | State | Where |
|---|---|---|
| Login crypto (DH, DSA, Salsa20) | Works; ported unchanged from PoE1. The patched client accepts our handshake. `patch` also takes the 0.5.5f exe (wave 34, not started yet) | `ClientLayout.Poe2_055e` / `Poe2_055f` in `LoginKeys.cs`; waves 1–3, 34 |
| Login messages | Mapped and tested: `0x04`, `0x05`, `0x0e`, `0x10`, `0x11`, `0x12`, `0x13`, `0x14`, `0x15`, `0x16`, `0x18`, `0x1b` (`LoginDialect.Poe2`) | `LoginMessagesPoe2.cs`; waves 4–6, 16 |
| Auth for the PoE2 client | `Game_CLIENT=poe2`: every Steam ticket opens one local account (a default Witch on first use). Characters of PoE2's 12 classes are created in the Standard family of leagues and chosen with Play; Play goes to Clearfell Encampment. | `LoginServerSession.cs`, `Poe2Classes.cs`, `GameServer.Auth/Program.cs`; waves 15–16 |
| Instance opening, encryption, area message | Done | `InstanceOpeningPoe2.cs`, `InstanceProtocolPoe2.cs`, `AreaInstancePoe2.cs`; waves 7–8 |
| Player object, inventories, enter area | Done. The player has the saved name, class (object type) and level, and its class's base life, mana and attributes at that level, plus its passives and its worn equipment's stats (waves 40, 42, 70) | `PlayerObjectPoe2.cs`, `Poe2CharacterStats.cs`, `InstanceInventoriesPoe2.cs`; waves 9–10, 16–17 |
| Lockstep frames (`0x2f5` / `0x2f4`) | Done; the world is drawn | wave 11 |
| Movement (C→S `0x63`, S→C `0x64`) | Done, with a server-side walk estimate | `InstanceMovementPoe2.cs`, `DirectionWalk.cs`; wave 12 |
| Sprinting | Holding Space after a dodge roll: the player's Stats get `is_sprinting` and +50 % movement speed, the walk estimate follows; ends on release, stop or another skill. Not tried live | `InstanceSessionPoe2.Sprint.cs`; wave 43 |
| Dodge roll | Space: the server answers the roll's `0x1a5` with its `0x1c8` (lockstep: the client starts no action itself), the record carries `dodge_roll_travel_distance` 46 (without it the roll does not move), the walk estimate rolls 46 cells × √(1 + movement speed) in 1 s along the WASD direction or towards the aim. Not tried live | `InstanceSessionPoe2.Dodge.cs`; PORTING-POE2.md "Dodge roll" |
| Gateway in PoE2 mode | `Game_CLIENT=poe2` | `Program.Poe2.cs`, `InstanceSessionPoe2.cs`; wave 13 |
| Walkability | Clearfell Encampment, Clearfell and the Grelwood from their captures (seed 1); without a capture the Gateway generates the area itself (waves 65, 76: all 17 Act 1 areas generate at seed 1). Wave 88: `lg.ps1 poe2 census` runs the generator over all 436 WorldAreas rows with topologies; wave 91 (league feature rolls, `MatchAllTileKeys`, `required=`) brings it to 411 generating, 104 of the 110 campaign rows, and wave 100 (dungeon edges of several priorities, quoted FileGroups, the EndgameMaps check and generator +0xb in the league rolls) to 417 (Acts 2–4 and the interludes are unchecked against captures and served only with `Game_POE2_LATER_ACTS=1`, wave 90). The four captured areas' generation (G1_town, G1_2, G1_3, G1_4) matches their captures cell for cell and object for object; `Game_POE2_SERVER_LEVELS=1` prefers the generator, a start-up self-check logs any drift. The estimate stops at walls (median 2 cells off live). Generated areas untested live | `scripts/walkmaps/poe2_walkmap.py`, `ServerLevelsPoe2.cs`, `Poe2Level.cs`; waves 14, 65, 76, 88, 91, 100 |
| Exits, change of area | Town ↔ Clearfell ↔ the Grelwood: exits from a capture of the level generation, or from the server's own generation (wave 65: each exit room's graph node "entranceK" is the area's K-th connection; the hand rules of `Poe2Areas.ExitRules` still win), `0x2f1` / `0x29` transfer, arrival by the exit back. Exits are taken by walking into them. Wave 90 (off unless `Game_POE2_LATER_ACTS=1`, untested live): Acts 2–4 and the interludes (88 areas from WorldAreas; 84 generate at seed 1, the other four send the player to a town), exits by entrance sets and "entranceK" points, fallback arrivals, the Act 2 caravan (C→S `0x143` stop travel, one way out), a `0x5b` from a town to its own connections. Wave 99: the caravan's 26 ExitTransition objects are its connections, one exit to each destination at each ramp (the side ramp once `A2PerennialKingSlain` is set), with the connection's exit index; wave 103: the stop travel sets the stop's quest flag instead of requiring it | `AreaTransitionObjectPoe2.cs`, `Poe2Areas.cs`, `poe2-walkmap.js`, `Poe2Level.FindEntrances`, `Poe2Campaign.cs`, `Poe2Travel.cs`, `InstanceSessionPoe2.Travel.cs`, `Program.Poe2LaterActs.cs`; waves 19, 65, 90, 99, 103 |
| Monsters | Placed from the captures or generated levels at the area's level: types (`0x21`), blob, wake zone; AI, attacks and life from later waves (23, 45, 49, 66). Wave 99 (with `Game_POE2_LATER_ACTS=1`): the later acts' varieties and packs (`monster-varieties-later.json`, 645 varieties; `monster-packs-later.json`, 540 packs in 85 areas); their skill and emerge tables still cover Act 1's varieties only | `MonsterObjectPoe2.cs`, `Poe2Monsters.cs`, `scripts/re/poe2/monster_varieties.py`; waves 20, 99 |
| Skills, skill bar, attacks | Punch and the dodge roll in the Actor; the picker's list `0x66`, slot binding `0x5c`, skill use `0x1a5` echoed with `0x1c8` for targeted uses; damage, gem skills and the saved skill bar came with later waves (22, 30, 61–64). Wave 81: ground effects (burning, chilled, shocked, caustic …) from spells and boss skills, server-side, off unless `Game_POE2_GROUND_EFFECTS=1`; the client object behind `Game_POE2_GROUND_OBJECTS=1`. Wave 83: cooldowns and stored uses on the skill bar (the record's third u32, `virtual_total_cooldown_count`) and on the server; charges consumed by skills (sources since wave 95). Wave 84: held continuations (`0x1a5` options bit 4), re-aims onto objects and absolute cells (`0x1aa`, `0x1a9`), key release (`0x1ad`), a steady repeat rate. Untested live | `SkillsPoe2.cs`, `Poe2StartingSkills.cs`, `InstanceSkillsPoe2.cs`, `InstanceSessionPoe2.GroundEffects.cs`, `.Cooldowns.cs`, `.Charges.cs`, `.HeldSkills.cs`, `scripts/re/poe2/dat.py`; waves 21, 81, 83, 84 |
| Hits, monster death | Punch hits land after the approach (`0x1cf` life, `0x1d3` stats); monster life from DefaultMonsterStats × LifeMultiplier; death at 0; loot from wave 25, the action hit `0x1cd` from the combat waves. Wave 92 (off unless `Game_POE2_STUN_BAR=1`, untested live): `0x1cd`'s last four bytes are the heavy stun, freeze, electrocute and pin build-ups, so the client's stun bar fills; the server's bars follow the client's threshold, freeze and electrocute from spells. Wave 98: monster resistances, hexproof and the rarity's curse, slow and stun shares act on the player's hits. Wave 104 (off unless `Game_POE2_COMBAT_RULES=1`, untested live): accuracy against evasion with entropy and falloff, attack crits, monster armour, a curse lowering the resistance, penetration, spell shock and ignite chances × 25 % / × 20 %; wave 101's `Game_POE2_PASSIVE_DAMAGE=1` adds the passives' increased damage | `InstanceCombatPoe2.cs`, `InstanceSessionPoe2.cs`, `Poe2Monsters.cs`, `HitBuildupPoe2.cs`, `InstanceSessionPoe2.StunBar.cs`, `Poe2CombatRules.cs`, `InstanceSessionPoe2.CombatRules.cs`; waves 22, 92, 98, 101, 104 |
| Monster AI, player death | Aggro, chase (MoveTo `0x1e0`, no pathing), swings (`0x1c8`) and hits on the player; the death screen `0x6d`, resurrect C→S `0x6c` (teleport `0x1dd`). Ranged monsters (Vile Imps) throw their projectile skill from range, the shot flies and can be dodged, its hit sends `0x1cd` from the monster (wave 45, untested live). Wave 80: emerge monsters (the Mud Burrow's larvae) wait hidden or in their burrows and rise near the player (the Emerge basic action, `0x1c8` skill `0x0101`, and the Transitionable `0x2f9`), and aggro sounds play. Wave 82: light and heavy stun from the game data (always on for monsters; the `0x1fc` animation and player stun behind `Game_POE2_STUN=1`). Wave 85: bodies, routing round them, a drift bound, resync and body-edge reach (all off by default). Wave 92: typed monster hits and the player's ailments (chill, freeze, shock, ignite, poison, bleed) behind `Game_POE2_PLAYER_AILMENTS=1`. Wave 96: regular monsters fight with their whole skill set from the game data (cooldowns, projectiles, mortars, slams, leaps, teleports, summons, Detonate Dead, on-death explosions; immobile monsters stay put, ranged ones keep their range) behind `Game_POE2_MONSTER_SKILLS=1`. Wave 104 (`Game_POE2_COMBAT_RULES=1`): the player's evasion, block, armour and resistances with the act penalties against monster hits, life regeneration, leech over time; the ES recharge starts after 4 s (always). Wave 107: Resurrect sends the refilled mana. Untested live | `InstanceSessionPoe2.Monsters.cs`, `.Emerge.cs`, `.Stun.cs`, `.MonsterSync.cs`, `.PlayerAilments.cs`, `.MonsterSkills.cs`, `MonsterCrowd.cs`, `Poe2MonsterSkills.cs`, `Poe2HitTypes.cs`, `Poe2Monsters.AttackOf` / `RangedOf`; waves 23, 45, 80, 82, 85, 92, 96, 104, 107 |
| Quest reward items | Una's QuestReward option (offer UnaLute) puts the Book of Specialisation in the main inventory (`0xde`); a right-click on a quest item there (C→S `0x70`, the inventory panel's use message on build 26744644) consumes it and sets its QuestItems "used" flag (`UnaSkillBookUsed`), which grants the QuestStaticRewards points and stats; `Game_POE2_QUEST_FLAGS` gives flags for testing (the lute is in an area not served). Boss drops (the Crowbell's book) not done. Wave 97: the uncut gem rewards at their RewardLevel's item level, the offer's gold, an offer of several items gives its first (the choice window's message is not found), and quest items handed over in a dialogue leave the inventory. Wave 103 (`Game_POE2_LATER_ACTS=1`): the Act 2/3 bosses drop their quest items, and Zarka's, Shambrin's, Oswald's and Servi's hand-overs take them and set the items' used flags. Wave 102 and 2026-12-01: every offer that is not the direct hand-over of one quest item opens the reward window (S→C `0xa8`, the choices in inventory `0x600`; the pick taken as `0xa9` at its cell, or `0xad`), on by default (`Game_POE2_REWARD_WINDOW=0` gives the first item): live, the official server opened it for Renly's single gem ([poe2-quests.md](Agents/docs/poe2-quests.md)). Untested live | `InstanceSessionPoe2.QuestItems.cs`, `.QuestScripts.cs`, `.QuestObjects.cs`, `Poe2Quests.cs`, `scripts/re/poe2/quests.py`, `server_objects.py`, `item_types.py`; waves 50, 97, 102, 103 |
| Act 1 quest objects | Off unless `Game_POE2_QUEST_OBJECTS=1`. The Red Vale's obelisks (open in turn, drop Runed Artifact 1–3), the Tree of Souls' rune stakes (the third releases the Hooded One), the Grim Tangle's summon point and Una, Leitis in Ogham Village (released after the Executioner), the Lute Box and the Blacksmith's Chest at their typed room points, the memorial gate's trigger at its blockers (`data/poe2/quest-objects.json`, `quest_objects.py`). `Game_POE2_OPEN_SCREENS=1` runs SendOpenScreen (the respec tree `0x41`); `Game_POE2_QUEST_KILLS=1` (bosses off) sets an Act 1 boss's flags at its spot. Not served: the ritual altars, the memorial gate object. 2026-12-04 (on by default, untested live): the quest blockers (the roots, the memorial gate's blockers, the arena's exit gate, opening in place) close the way until their flag, the server's walk estimate too; the fallen Hooded One's controller is linked (`0x304` object values); Lachlann's and Shambrin's dialogues open with their interaction-start Function. The Act 1–2 main quests step by step: [poe2-quests-act1-2.md](Agents/docs/poe2-quests-act1-2.md). Untested live | `Poe2QuestObjects.cs`, `Poe2QuestBlocking.cs`, `Poe2MentorController.cs`, `InstanceSessionPoe2.QuestObjects.cs`, `.QuestBlockers.cs`, `.ObjectLinks.cs`, `Program.Poe2QuestObjects.cs`, `AreaObjects.Poe2QuestTiles`, `scripts/re/poe2/quest_audit.py`; wave 102, 2026-12-04 |
| Ctrl + click | The grids' Ctrl + click handler (`0x140476f80`) decoded: with the vendor window open a main inventory item is sold (C→S `0xad`, priced as the held-item sale); with the stash open an item moves into the tab shown (`0x101`), its affinity tab (`0x102`) or out of a tab (`0x106`). No quick equip exists in the handler; the Ctrl + click buy's message is not found. Untested live | `InstanceSessionPoe2.Stash.cs`, `InstanceSessionPoe2.Shops.cs`, `InstanceStashPoe2.cs`; wave 52 |
| Microtransaction shop | The catalogue is the client's own (web, cached in `%LOCALAPPDATA%`); the server answers the balance (`0x144` → `0x14a`), the owned lists (`0x225` → `0x227`, then `0x229` before `0x228`: the missing `0x229` was the shop crash) and purchases (`0x140` → what it grants (the owned lists, a box's `0x238`, a tab's `0xdf` / `0x14e`), the balance `0x14a`, then `0x141` last: the `0x141` handler refreshes the shop page at once, and its Equip button is enabled only for a record already in the list, so the old order left a bought item's Equip greyed, live 2026-12-01): a cosmetic (an MtxTypes row, `data/poe2/mtx.json`) is paid from the account's shop points and owned; a bundle (`data/poe2/mtx-bundles.json`) owns all its cosmetics and appends its stash tabs for its one price, but one with a slot or mystery box part is refused until `IPoe2ShopPartGrants` has a grant for it (`InstanceSessionPoe2.Bundles.cs`, `Poe2ShopBundles.cs`); every stash tab the shop sells is granted (ShopItemToStashId, wave 57); a mystery box (`data/poe2/mystery-boxes.json`) is kept unopened and opened with the box window's reveal (C→S `0x23a` → `0x242`, `0x238` / `0x239`, wave 58); Extra Character Slots raise the account's character limit (`set_character_slots`, wave 59); guild items are refused. Points come from the chat command `/points <amount>` (`0x16`, answered with the `0x18` chat line), clamped to the client's u32; Buy Points is Steam's checkout and does nothing. Points and owned items are saved with the account (`set_shop`). Equip (`0x22c`) wears an owned cosmetic, answered with the worn table `0x226` (also sent on entering an area) and saved per character (`set_cosmetics`). Wave 94 (off unless `Game_POE2_MTX_DRAW=1`, for the Gateway and Auth): worn skins, weapon effects and attachments are drawn through the Inventories records (and on the character screen), the cosmetics' stats are sent, and a worn pet is an object that follows the player. Balance, `/points` and a purchase seen live; the lists' fix, equipping and drawing untested live | `InstanceShopPoe2.cs`, `InstanceSessionPoe2.Microtransactions.cs`, `.CosmeticLooks.cs`, `Poe2Microtransactions.cs`, `Poe2CosmeticLooks.cs`, `PetObjectPoe2.cs`, `scripts/re/poe2/mtx.py`, `mtx_looks.py`; waves 56, 94 |
| Chests and breakables | Off unless `Game_POE2_CHESTS=1`. The level's chests (Clearfell's CampsiteChest) and an Act 1 pool scattered by the server (mossy chests, boulder and figurine clusters; ours); a click walks up and opens, an attack or a slam breaks a breakable: S→C `0x1e4` (reader `0x141f7b0a0`, world handler case `0x142145509`) sets the Chest opened and plays its open clip (the figurines' shatter); an area entry creates an opened chest with the Chest component's opened bit (3 bytes, reader `0x141dc50d0`), which shows the clip's end, the drops come from `Poe2Drops.RollItems` with our own amounts (a breakable 10 % one item, a chest 1–2, magic 2–3, rare 2–4); opened chests stay open for the instance. No strongboxes; untested live | `ChestObjectPoe2.cs`, `Poe2Chests.cs`, `InstanceSessionPoe2.Chests.cs`, `Program.Poe2Chests.cs`, `scripts/re/poe2/chests.py`; wave 68 |
| Minions | Unearth raises Bone Crawlers (team 0) from corpses in front of the player, near the aim or at its feet; they go for the monsters after the player, swing and hit (`0x1c8`), follow the player, and die after the gem's duration or when the monsters' hits take their life (`0x1cf` on the minion; the body stays raisable). The monsters go for the nearest of the player and its minions, or for whoever hit them last. Level (MinionGemLevelScaling), life, damage, limit and duration from the gem's level; the targeting of minions is not seen live yet. Wave 64 (not seen live): Raise Zombie, the eight Skeletal gems and Summon Infernal Hound as persistent minions (Spirit, resummon after 12 s, a use commands them), Raging Spirits, the offerings, Detonate Dead, curses and marks on the monsters, heralds and warcries | `InstanceSessionPoe2.Minions.cs`, `.MinionSkills.cs`, `.Curses.cs`, `.Buffs.cs`, `Poe2SkillKinds`, `MinionsPoe2Tests`, `SkillKindsPoe2Tests`, `gems.py`, `monster_varieties.py`; waves 51, 57 |
| Magic, rare and unique monsters | Each area's WorldAreas numbers (unnamed columns, our reading) set its least magic packs and rares, each pack's chance to be magic or have a rare, and the affix counts; the area's bosses are unique; packs, for every Act 1 area with or without a capture, get their row weights, leaders and additional members (wave 66; wave 49's 15 % / 8 % where an area has no numbers). ObjectMagicProperties carries the rarity, the affixes (Mods Domain 3, by the monster's tags) and a rare's Words name, decoded statically; the rarity's own mods give life (magic × 2.48, rare × 8), experience (× 3.5, × 5) and item quantity (+400 %, +1980 %), rarity (+25 %, +167 %) and a rare's +1 item level for its drops (wave 67); affixes' damage gains, attack and movement speed act. Wave 98: resistances, hexproof, the rarity's curse and slow shares and stun threshold act; with `Game_POE2_MONSTER_MODS=1` the allied auras, grounds on death and trails roll and act, and the magic / rare glow (`0x1eb` 82 / 83) and a rare's size are sent. Untested live | `Poe2MonsterRarity.cs`, `Poe2MonsterModEffects.cs`, `MonsterObjectPoe2.WriteMagicProperties`, `InstanceSessionPoe2.Rarity.cs`, `.MonsterMods.cs`, `Program.Poe2Rarity.cs`, `Poe2MonsterPacks.cs`, `scripts/re/poe2/monster_mods.py`; waves 49, 66, 98 |
| Bosses | Off unless `Game_POE2_BOSSES=1`. The framework of wave 75: each boss WorldAreas names for the area stands at its boss room's `mapboss` point (generated levels' room points; a capture takes its generation's, else the boss room's minimap icon), unique, with all its skills (bosses.json) in its Actor list; a script per variety (`BossRegistryPoe2`, one partial method per act group) or its data's generic one picks weighted moves with cooldowns and ranges, resolves their hits after the telegraph time (circle, cone, line, projectile, melee), holds phases at their life thresholds, wakes dormant adds, shows the big life bar (BossBase's `boss_life_bar` shared state, `0x2f9`), sets the kill flag and `dead`, resets on Resurrect or leaving the arena (2026-12-01, first live fight, Beira: the reset hides the bar with `disable_life_bar` 1, BossBase.ot has no handler for `boss_life_bar` 0; it restores the creation states, drops the attempt's pending hits and puts the woken adds back; a boss created in its pre-emerge stance (MonsterVarieties Stance, nine Act 1 bosses) starts with BossBase's CTS1BossFightStart, now in its Actor list, and returns to that stance on a reset; Beira's spears are her barrage's, one per clip contact; her wolf summon wakes one wolf per contact of its clip, which rises from its buried stance5 (ChangeToStance4, the `raising` beam) and is revived at her `revive_wave` (ChangeToStance2); her shard hits name the volley's clone; her shards, spears and spike runes are still not drawn (wave 76, *How Beira's skills reach the client*); the bosses' adds are in monster-varieties.json; a usable quest item drop (Beira's head) no longer crashes the client, item-types.json builds the 95 scripted quest items from AbstractUsableQuestItem). Wave 89: every move audited against the game data (190 Act 2/3 multipliers fixed, Act 1 fixes), the stance and emerge basic actions (on by default since 2026-12-01), one boss damage scale `Game_POE2_BOSS_DAMAGE_SCALE` (default 0.5). Wave 81: ground skills lay their grounds (with the grounds on). Decoded statically, untested live | `BossEnginePoe2.cs`, `InstanceSessionPoe2.Bosses.cs`, `.BossBasicActions.cs`, `Poe2Bosses.cs`, `Program.Poe2Bosses.cs`, `scripts/re/poe2/bosses.py`, `boss_skill_audit.py`; waves 75, 89 |
| Experience, levels | A kill's experience in the Player component (`0x2f9`); a new level raises and refills life and mana and is saved to Auth; the total experience and the gold are saved at each change (`set_progress`, wave 29, untested live). Wave 107: the curve, monster experience, the level penalty and life / mana per level checked 1:1 against this build; with `Game_POE2_PROGRESSION_RULES=1` (untested live) the endgame's 10 % death penalty, the level 95+ penalty, and an instance that keeps its killed monsters for 6 min | `InstanceSessionPoe2.Experience.cs`, `InstanceProgressionPoe2.cs`, `scripts/re/poe2/experience_levels.py`, `Poe2ProgressionRules.cs`, `Poe2InstanceMonsters.cs`, `Program.Poe2Progression.cs`; waves 24, 29, 107 |
| Drops, pickup | A kill rolls its drops with `Poe2Drops` (wave 67): items at 10 % × (1 + item quantity) (`Game_POE2_DROP_CHANCE`), each gear (63 %), currency (25 %), a flask or charm, or an uncut skill, support or spirit gem of the highest tier its DropLevel allows; gold piles apart (25 % × quantity, `Game_POE2_GOLD_CHANCE`, size by area level × rarity). The monster's rarity brings its own quantity, rarity and item level (wave 49 data); gear is a PoE2 base of a released class, magic or rare by 24 % / 6 % × (1 + rarity), rares with Rarity.datc64's 4–6 mods; a unique monster drops a rare and no normal gear. Only the DropLevels, tiers, rarity mods and mod counts are game data: the rates are ours (sources in the wave). Wave 71: an Act 1 boss drops its quest item once (`Poe2Drops.BossQuestItems`: Beira, Candlemass, the Crowbell, the King in the Mists, Asinia, Draven, Lachlann; none is spawned yet) and picking a quest item up sets its held flag; runes, soul cores, jewels and waystones drop by DropLevel once the item types hold them (and the SoulCore component can be written); a gear drop is a unique at 0.25 % × (1 + rarity) from `InstanceSessionPoe2.Uniques` (the unique tables fill it; none yet). A click walks to an item and puts it in the main inventory (`0x2fa`, `0xde`), a gold pile into the character's gold (`0x2db`). The main inventory and the cursor are saved (`set_items`, wave 31). Untested live since wave 67 | `Poe2Drops.cs`, `InstanceSessionPoe2.Loot.cs`, `Poe2Inventory.cs`, `Poe2Items.cs`, `Poe2Currency.RollDropRarity`, `scripts/re/poe2/item_types.py`; waves 25, 29, 33, 42, 58, 71 |
| Vendors, disenchant | Wave 71: Renly (NPCShop G1_Weapons) sells martial weapons, quivers and armour, Una (G1_Magic) Scrolls of Wisdom, flasks, caster weapons and jewellery, Finn (G1_Gamble) the gamble bases ("Random Ring" …, bought once, turned into a random magic / rare / unique item of the class); lines are rolled at the character's level, normal or magic, sold once, and a third reroll per level gained (`RefreshTo`, applied at the next opening; the share is ours, no client rule exists); the stock is the character's for the Gateway's lifetime (`Poe2VendorStocks`, not one area visit: it was rolled anew at every return to town); the supplies restock. Prices are the client's own item value (the Scroll of Wisdom's 25 gold; a unique adds its UniqueGoldPrices Price since wave 109, rerun `uniques.py`), the `0xaf` NPCShop row is set. Una's "Disenchant Items" pays ItemDisenchantValues' shards (magic → Transmutation, rare → Regal, unique → Chance), not gold. Which classes Una sells, the counts, the magic share and the gamble odds are ours. Wave 99 (`Game_POE2_LATER_ACTS=1`): every later vendor sells from its own NPCShop row (NPCs ShopSet → NPCShops → NPCShop; Act 2 15–17, Act 3 18–20, Act 4 21–23, the interludes 27–29). Untested live | `Poe2Shops.cs`, `InstanceSessionPoe2.Shops.cs`, `InstanceSessionPoe2.Sale.cs`, `InstanceSessionPoe2.Npcs.cs`; waves 41, 44, 71, 99 |
| Starting weapon | The class's starting weapon in the main hand (`0xde` into Weapon1), drawn on the model, usable (Mods `+0x263` = 7) and swung with Default Attack at the weapon's values; monster damage scaled to 50 % (`Game_POE2_MONSTER_DAMAGE`). The weapon's own attack (Mace Strike, skill `0x104`, weapon set I source `0x40`) is granted and usable since the Actor's weapon records go out again (`0x324`); equipment is saved since wave 40 | `Poe2StartingSkills.cs`, `InstanceSkillsPoe2.cs`, `InstanceSessionPoe2.Loot.cs`, `InstanceItems.cs`, `PlayerObjectPoe2.cs`, `Poe2Items.cs`; wave 26 and its follow-up |
| NPCs, dialogue, quest flags, waypoints | The town's NPCs, waypoint, stash and well are drawn; a click on an NPC opens its dialogue (`0xa3`), its options (`0xa1` / `0xa4`) set the quest flags (start, finish and Script flags) and play their talks, Buy opens the vendor window (`0xaf`; stock since waves 41 and 71). The flags are saved per character (Auth), sent as a Player update (`0x2f9`) and recompute the NPCs' states (objects created again; the Tree of Souls' two Hooded Ones get the release in place, `0x2f9` to their Transitionable and StateMachine, so the client plays it). Room lines with a fixed height (the Hooded One bound 192 units up the Tree of Souls) are created at it: Positioned flags0 bit 2 (reader `0x141de6120`), a capture taking the heights from its generation. The waypoint activates (town, click, 25 cells; `0x5a`), opens the World panel (`0x98`) and travels (`0x5b` → `0x2f1`, arrival by the waypoint), all live. Wave 86 (untested live): the current checkpoint (S→C `0x6b`, off unless `Game_POE2_CHECKPOINT_CURRENT=1`), saved; travel between lit checkpoints by a click while standing at one; Resurrect at the current one; the checkpoints block the walk estimate; Ogham Manor's in-area stairs (`InstanceSessionPoe2.Checkpoints.cs`, `.InArea.cs`, `InstanceCheckpointsPoe2.cs`, `Poe2InAreaExits.cs`). Wave 97 (untested live): the NPCs' "met" flags are set, NPCs are created transitioned by their flag (Renly moves to the forge after RenlyIntro), the boss "seen" flags at a fight's start, the talks' `EnableWaypoint` and `ForceInteractWithNPC`; the Hooded One's "Travel East" travels to G2_1 with `Game_POE2_QUEST_TRAVEL=1` (and `Game_POE2_LATER_ACTS=1`). Wave 99 (`Game_POE2_LATER_ACTS=1`, untested live): the Act 2–4 and interlude towns' NPCs and objects from `server-objects-later.json`, filtered by `Game_POE2_LATER_OBJECTS` (default `live`). Wave 103 (same switch, untested live): the Act 2/3 bosses' seen and kill flags, DesertSandstormSeen at Jamanra's first death, the implied used and held-before flags, Act 3's forced dialogues, Oswald's and the Matriarch's transitions; NEVER_SET and flag-gated visits are never granted (always) (`Poe2LaterQuests.cs`, `InstanceSessionPoe2.LaterQuests.cs`). 2026-12-01 ([poe2-npcs.md](Agents/docs/poe2-npcs.md), with a status per NPC): an NPCs Id is built from its Metadata `.ot` (the Tree of Souls' kneeling Una and Clearfell's notice are placed), a variant's options are its NPCs `_10` base's and nothing else (the Grelwood's Hooded One in the tree has none, as the client showed live), NEVER_SET is never set by an option, and "Identify Items" identifies the inventory (untested live; regenerate `server-objects.json`). Barks (untested live): S→C `0x1f2` plays an NPCTextAudio line at an object; the Tree of Souls' Hooded One says HoodedOneHelpWild1–3 when the player comes near, and a vendor says its sell and buyback line (S→C `0x2e5`) (`Game_POE2_BARKS`, on); Count Geonor starts his fight with CTS1BossFightStart, which plays his intro line. The story glyphs a tile's `.tmd` places are served (`Game_POE2_TILE_NPCS`, on) and Ogham Village's pre-unique glyph room is generated (2026-12-01, untested live) | `ServerObjectPoe2.cs`, `Poe2QuestTriggers.cs`, `Poe2ServerObjects.cs`, `Poe2Quests.cs`, `InstanceSessionPoe2.Npcs.cs`, `InstanceSessionPoe2.Quests.cs`, `InstanceSessionPoe2.Barks.cs`, `Poe2Barks.cs`, `InstanceNpcsPoe2.cs`, `InstanceQuestsPoe2.cs`, `InstanceWaypointsPoe2.cs`, `scripts/re/poe2/server_objects.py`, `quests.py`; waves 27, 86, 97, 99, 103 |
| Flasks | A new character has a Lesser Life and a Lesser Mana Flask (inventory 12); the flask keys (`0x8c`) spend charges and recover over the flask's time (`0x1cf`), live; kills give charges; resurrecting and a click on the healing well refill them (the town's own refill of wave 87 only with `Game_POE2_TOWN_REFILL=1`: the client data names the well, PORTING-POE2.md "The healing well"). Wave 95 (untested live): flasks to the data's rules (kill charges by monster Power and rarity, the flask mods and global stats on a use, recovery ends at full); charms trigger on their implicit behind `Game_POE2_CHARMS=1` (kill charges without it); the flask bar takes moves (wave 92); endurance, frenzy and power charges from their skill and passive sources | `InstanceFlasksPoe2.cs`, `InstanceSessionPoe2.Flasks.cs`, `.FlaskRules.cs`, `.ChargeSources.cs`, `Poe2FlaskRules.cs`; waves 32, 87, 92, 95 |
| Client messages | Every C→S id of the live logs is named and framed (wave 87); handled: client error reports (`0x31e`, logged), Exit to Character Selection (`0x173`: the Gateway closes the connection), the sprint-with-move option (`0x2e8`); the stash tab order (`0xec`) kept per session; the rest ignored on purpose. Untested live. Wave 93: every S→C builder matches its reader; the passive tree's alternative Choose / Confirm are framed at their real ids (code `0x361` / `0x362`); the "Buffer Underflow" reports were the misrouted `0x2f9`, fixed. The catalogue is `Agents/docs/poe2-client-messages.md` | `Poe2ClientMessages.cs`, `InstanceSessionPoe2.ClientMessages.cs`; waves 87, 93 |
| Inventory moves | A click picks an item up to the cursor (`0x39`), a click with an item held places it (`0x38`: free cell, stack merge, swap, Shift for one); the main inventory, cursor, equipment and stash (waves 40, 47); live. Wave 108: the cursor item dropped onto the ground outside towns (`0x2b`, at the player's cell, picked up again as a drop) and the town popup's Destroy (`0x17` command 9); untested live | `InstanceItemsPoe2.cs`, `InstanceSessionPoe2.Items.cs`, `.Drop.cs`, `Poe2Inventory.cs`; waves 31, 108 |
| Currency on items | An item used on another (`0x8f`, the layout from a live capture): the Orb of Transmutation makes a normal item magic with one mod, the Orb of Augmentation adds the missing prefix or suffix, by the item's tags and item level (`data/poe2/mods.json`); since wave 72 every crafting currency of the build (Regal, Exalted, PoE2's Chaos, Alchemy, Alteration, Scouring, Annulment, Divine, Blessed, Sacred, Vaal, Chance, Fracturing, Mirror, the Greater / Perfect tiers' minimum mod levels, the quality currencies, Artificer's and Jeweller's Orbs, essences, runes and soul cores into augment sockets, the crafting omens; `Poe2Crafting`, `data/poe2/crafting.json`); the target is replaced and one orb spent (`0xde` each); rarity and mods are saved, a crafted main hand too; the wand's increased spell damage raises its Chaos Bolt. Bases carry their implicit mods (BaseItemTypes Implicit_Mods, the magic properties' bit 4) and the worn items' attribute, life, mana and energy shield mods go into the sheet (wave 42). The magic item's data (an extra u8 per mod) is decoded statically; untested live | `Poe2ModTable.cs`, `Poe2Currency.cs`, `InstanceSessionPoe2.Currency.cs`, `MagicProperties.cs`, `Poe2Crafting.cs`, `scripts/re/poe2/mods.py`, `crafting.py`, `dat.py`; waves 39, 42, 72 |
| Skill gems | A skill gem in the skill slots inventory (63) grants its skill (Actor skill list, `0x66`); the gem window's cut (`0x5f` / `0x60`) turns an uncut gem of the inventory or a stash tab into one, and the new skill reaches the skill bar at once (the full `0x66` list: a merge cannot add an entry); the gems are saved (`set_gems`); a new character starts with its class's gem (Characters StartSkillGem) and kills drop uncut gems. The cut and the skill's use work live (2026-11-05); its hits at the ground are not seen live yet; supports (wave 46) and spirit gems (wave 64) are handled by later waves, and gem levels show live | `Poe2Gems.cs`, `InstanceGemsPoe2.cs`, `InstanceSessionPoe2.Gems.cs`, `scripts/re/poe2/gems.py`, `cs_sigs.py`; wave 30 |
| Passive skill tree | The tree screen shows the character's nodes (`0x3a`), allocates (`0x3c`, with the attribute chosen); the allocations are saved per character (Auth `set_passives`) and their stats fold into the sheet (`0x1d3`). Points: (level − 1), the quest flags' passive and weapon set points (QuestStaticRewards: 2 + 2 per skill book, sent in `0x3a`; untested live) + `Game_POE2_PASSIVE_POINTS`, and the nodes' SkillPointsGranted; the flags' permanent stats (a Spirit Draught's spirit, +life, resistances) go into the sheet. The gold goes out (`0x2db`, `Game_POE2_GOLD`) and refunds (`0x3e`, `0x48`) cost GoldRespecPrices' gold server-side, but the client does not let a refund click through yet. Wave 101 (untested live): `0x3c` byte 5 is the weapon set and `0x3a` +0xaa the ascendancy points; `Game_POE2_PASSIVE_RULES=1` allocates weapon set nodes and checks the client's point counts and connections on allocation and refund; `Game_POE2_ASCENDANCY=1` sets the ascendancy (`0x41`, `/ascendancy`) and allocates its nodes with its points; `Game_POE2_PASSIVE_DAMAGE=1` adds the passives' increased damage to hits. No jewels or keystones | `InstancePassivesPoe2.cs`, `InstanceSessionPoe2.Passives.cs`, `Poe2Passives.cs`, `Poe2CharacterStats.cs`, `scripts/re/poe2/passives.py`, `scripts/re/frida/poe2-trace-refund.js`, `Poe2PassiveTree.cs`, `passive_tree.py`; waves 28, 101 |
| Endgame | Off unless `Game_POE2_ENDGAME=1` (`Game_POE2_ENDGAME_OPEN=1` opens it to any character). The Ziggurat Refuge (G_Endgame_Town) by `/atlas hub` or a `0x5b` once the campaign unlocks it; a server-side Atlas (ours: 10 rings of maps by biome weight, saved per character with `set_atlas`); `/atlas run N` spends a waystone and opens the map at its tier's level (65–80) with its quantity, rarity and pack size and 6 portals, `/atlas enter` re-enters; the boss or the rares complete a node and reveal its neighbours. The client's Atlas panel, its S→C state and the device's activation are not found; its C→S `0xa0`, `0x18d`, `0x2f0`, `0x35b`, `0x365` are decoded, not handled. Untested live | `Poe2Atlas.cs`, `Poe2Waystones.cs`, `Poe2Endgame.cs`, `Poe2EndgameData.cs`, `InstanceSessionPoe2.Endgame.cs`, `Program.Poe2Endgame.cs`; wave 105 |
| Crafting benches | Off unless `Game_POE2_BENCHES=1`. The camp's Salvage Bench and its 16 forge doodads, drawn by the league quest flag `CraftingBenchToolsUsed` (the Player's second flag set), which Renly's tools hand-in sets; the bench opens its window (`0x98` kind `0x47`) and salvages an item (C→S `0x7a`) into quality currencies and Artificer's Shards; `0x7a` and the close (code `0x36e`, wire `0x371`) are framed. With wave 102's `Game_POE2_QUEST_OBJECTS=1` the Blacksmith's Chest gives the tools, and the hand-in runs with either switch. The Reforging Bench's confirm message is not found. Untested live | `Poe2Benches.cs`, `InstanceBenchesPoe2.cs`, `InstanceSessionPoe2.Benches.cs`; waves 102, 106 |

**Tests.** Core 1745/1745 and Data 131/131 pass, and the Gateway's PoE2 tests (22) pass; the rest of the Gateway
suite fails the same 1617 PoE1 tests with and without this branch on a machine without PoE1 data (compared by test
name). One Gateway test is flaky, so a run shows 1617 or 1618 failures; 1617 is the baseline:

```bash
dotnet test tests/GameServer.Core.Tests -c Debug
dotnet test tests/GameServer.Data.Tests -c Debug
```

**Git.**
- Branch `poe2-build-26744644`, on top of `origin/main` (`b24abba`): the waves up to 52 in their own commits, then
  `29329c1` with waves 53–79 and this file's refresh.
- Branch `poe2-rd-next`, on `b103696`: waves 80–107, one merge per wave, and the integrator's commits that set the
  defaults (the wave index lists them). Wave 102 merged last, with wave 106's bench as the bench's owner and wave
  106's `0x7a` / close framing fixed in the same merge. Wave 92 merged with wave 95 in `d279770`, which keeps wave
  95's charms. `398e7ed` makes `Game_POE2_LATER_OBJECTS` default to `live`; `f62e13f` puts the Core later-act and
  endgame tests in one xUnit collection; the merge of waves 105 and 107 passes wave 105's map run through wave 107's
  `Poe2InstanceMonstersFor`. `lg.ps1 poe2 all` is exact at the head.
- Pushing or opening a PR is the branch owner's call. Upstream is https://github.com/Ehco/LocalExile2.

## Repository map for the PoE2 work

- **Protocol (Core, socket-free, unit-tested):**
  - `src/GameServer.Core/Protocol/Login/LoginMessagesPoe2.cs`, `LoginDialect` and the codec table switch in
    `LoginMessages.cs`, and the dialect parameter of `LoginMessageStream.cs`;
  - `src/GameServer.Core/Protocol/Instance/*Poe2.cs`;
  - `src/GameServer.Core/World/DirectionWalk.cs`.
- **Auth:** `src/GameServer.Core/Protocol/Login/LoginServerSession.cs` (answers both dialects; `SteamAccount`,
  `Poe2ClassRow`), `AccountService.LoginTrusted`, and in `src/GameServer.Auth/` the `Poe2Login` settings in
  `Program.cs` and the fixed start area of `InstanceDirectory.AssignStart`.
- **Server:** `src/GameServer.Gateway/Program.Poe2.cs` (branches off before the PoE1 startup) and
  `src/GameServer.Gateway/AreaLayouts.cs` (`LoadCells`, walk maps).
- **Tests:** `tests/GameServer.Core.Tests/*Poe2Tests.cs`, `DirectionWalkTests.cs`.
- **Quest state:** `Character.QuestFlags` / `Waypoints` in `src/GameServer.Core/Accounts/Models.cs`, the
  `set_quest_flags` / `set_waypoints` control ops (`InstanceControl.cs`, `InstanceDirectory.cs`), the tables in
  `src/GameServer.Core/World/Poe2Quests.cs`.
- **Passive tree:** `Character.Passives` (node | chosen node << 16), the `set_passives` control op, the nodes in
  `src/GameServer.Core/World/Poe2Passives.cs`, the sheet's modifiers in `Poe2CharacterStats.For`.
- **Live-test tools (added with this handoff):**
  - `scripts/dev/poe2-login-harness/`: the PoE2 login stand-in. It answers the handshake, token login, character
    list and Play, and sends the client to the Gateway on 6112.
  - `scripts/re/frida/poe2-track-player.js`: logs the client's own player cell.
  - `scripts/re/frida/poe2-trace-weapon-check.js`: logs the client's weapon requirement checks per skill (the hand
    types it used, the requirement, the verdict). Start it with `--follow` before the client; the client must not be
    started from an elevated PowerShell, or Frida cannot attach.
  - `scripts/dev/poe2_walk_compare.py`: compares the Gateway's echoes with that log.
  - `scripts/re/frida/poe2-hit-timing.js` + `scripts/re/poe2/hit_timing_report.py`: when each attack's hit plays in
    the client (its own animation event) against when our `0x1cd` plays, both directions (step 6 below).
  - `scripts/re/frida/poe2-projectile-trace.js`: where a monster's projectile is made on the client, or where the
    client gives up on it (the contact event, ProjectileAction OnContact, the count, the volley, the spawn, the entity,
    MonsterMortar's cell). Run it like the hit-timing tool (`--log logs/projectile-trace.log`). PORTING-POE2.md,
    *Monster projectiles and other delivered effects*.
  - `scripts/re/frida/poe2-spark-trace.js`: every spark of Spark as the client flies it (its seed words, the generator's
    state after its start, its duration, speed and corridor, each leg and arrival), the caster's Actor `+0x1e8` (an
    attached-object contact handle, not the fan's width) and the fan's step: compare with `Poe2SparkPath.Fly` and
    `Poe2Projectiles` (PORTING-POE2.md, "Spark's sparks", "Projectile flight and collision").
  - `scripts/re/frida/poe2-move-path.js`: how the client walks each monster between our messages (every path it
    computes: start, goal, waypoints, reached or not; its stops; the 0.25 s re-path) and the walk-in range test's real
    inputs and verdicts (sizes, min/max, d²). Run it like the hit-timing tool (`--log logs/move-path.log`).
    PORTING-POE2.md, *Monster positions on the client's view* and *The client's walk-in range test*. Its paths can be
    compared with `Poe2Pathfinder` (*The client's monster path search*), which matches the client's code run under an
    emulator (`scripts/re/poe2/pathfind_vectors.py`).
  - `scripts/re/frida/poe2-crash.js`: the crash catcher. Where the client dies (the faulting VA, registers, a
    backtrace) and the last 200 S→C messages it took, the buff messages with their decoded fields (step 7 below).
  - `scripts/re/poe2/position_drift.py`: from the Gateway logs alone (`Game_POE2_TRACE=1`, the position patch on), how
    far each player `0x1c8`'s from-cell was from the client's own cell, interpolated between its `0x63` reports; also
    the client's walking speed between reports (`--speed`). Step 8 below.
- **Reverse-engineering tools:**
  - `scripts/re/poe2/` (`pe2.py`, `fn.py`, `around.py`, `callers.py`, `bytepat.py`; added with this handoff;
    `msg_sigs.py` / `world_sigs.py` for the S→C readers and `cs_sigs.py` for the C→S builders, wave 30):
    static disassembly of the PoE2 exe. The exe defaults to this machine's `G:\SteamLibrary\...` path; set
    `POE2_EXE` elsewhere.
  - `scripts/re/poe2/rtti_fn.py <substring>`: names functions from the lambdas they wrap in `std::function` (the exe
    keeps those lambdas' type_info, e.g. `Stop@Positioned@Components@Game` → `0x141df2460`); `vtdump.py <slot or
    function>`: the vtable holding it, its slots and its constructors.
  - `scripts/re/frida/run.py`: the Frida runner, also used for PoE1.
  - `scripts/walkmaps/poe2-walkmap.js` + `poe2_walkmap.py`: walk-map capture; with `poe2-gentrace.js` (Steam build
    26744644) also the level generator's trace, and `Game_POE2_TOUR` on the Gateway visits (area, seed) pairs without
    playing (Agents/docs/re/011-level-generation.md §8, "PoE2").
  - `scripts/re/poe2_login_keys.py`: checks the login key blobs on any build.
    - It ignores `POE2_EXE`: pass the exe path as its argument.
    - Its default is `C:\Program Files (x86)\Steam\...`.

## Setting up a machine

Once per machine. Everything generated here lives in `data/`, which git ignores. Never commit any of it.

1. **Software.**
   - .NET 10 SDK. On this machine it is user-local: `export DOTNET_ROOT="$USERPROFILE/.dotnet" PATH="$USERPROFILE/.dotnet:$PATH"`.
   - Python 3 with `frida` (17.x), `capstone` (5.x), `numpy` and `pefile`.
     - On this machine they are in the repo's `.venv` (git-ignored; frida 17.25.2, capstone 5.0.7). The Python on
       PATH has neither frida nor capstone.
     - Elsewhere: `python -m venv .venv && .venv/Scripts/pip install frida capstone numpy pefile`.
     - Every `python` command below means `.venv/Scripts/python`.
   - Steam, signed in to an account that owns PoE2, running.
2. **Pin the client build.** The current mapping is Steam build 26744644 (sha256 `dfc10ef7…`, PORTING-POE2.md wave
   37). A Steam update moves every address in PORTING-POE2.md. Earlier builds: 0.5.5e (revision 326410, sha256
   `d46f4c27…`) and 0.5.5f (sha256 `7e0d3665…`, waves 34–36). After a game update, `scripts/re/poe2/table_changes.py`
   says what moved in the data, and PORTING-POE2.md, wave 36, has the method that found the moved message ids without
   the exe.
   - `poe2-walkmap.js` checks the bytes of the functions it hooks and refuses to run on another build.
   - `poe2-track-player.js` does not check them, and only attaches to a process named `PathOfExileSteam_le2.exe`.
3. **Server keys and patched client.** Run from the repo root, with `<install>` the PoE2 folder (here
   `G:\SteamLibrary\steamapps\common\Path of Exile 2`):
   ```bash
   dotnet run --project src/GameServer.Auth -- keygen "<install>/PathOfExileSteam.exe"
   ```
   ```bash
   dotnet run --project src/GameServer.Auth -- patch "<install>/PathOfExileSteam.exe" data/poe2/PathOfExileSteam.patched.exe
   ```
   - Create `data/poe2/` first (`mkdir -p data/poe2`). `patch` does not create its output folder, and it reports a
     missing folder as "file not found".
   - `keygen` writes `data/login-keys.json` and refuses to overwrite it. PoE1's Auth uses the same path.
     - On a machine with a PoE1 setup, give PoE2 its own file.
     - Pass it as keygen's 3rd argument, patch's 4th and the harness's 1st.
   - `patch` changes 636 bytes, all in the server static public and the DSA `y`.
   - On this machine both files already exist (copied from the session scratch folders on 2026-11-04).
   - Optional, Steam build 26744644: for smooth movement (no pull-backs at walls or turns), also run
     `python scripts/re/poe2/patch_position.py data/poe2/PathOfExileSteam.patched.exe` (PORTING-POE2.md, "A later
     client").
4. **Instance key secret.** `data/instance-secret.bin` is shared by the Gateway and the harness. The Gateway
   creates it on first start if it is missing. It already exists here.
5. **Redirect the login server.**
   - Add `127.0.0.1 mel.login.pathofexile2.com` to `C:\Windows\System32\drivers\etc\hosts`.
   - In `Documents\My Games\Path of Exile 2\poe2_production_Config.ini`, set `gateway_auto_select=false` and
     `gateway_id=Australia`.
   - The client then dials `127.0.0.1:21265` (the Australia entry of `gateway_list.txt`). That file is not edited.
   - Both are in place on this machine. **Undo them to play on the real servers.**
6. **Walk map of Clearfell Encampment.** Without it the Gateway generates the camp itself from the Steam install's
   `Bundles2` (wave 65; `Game_POE2_BUNDLES` for another install, `npm ci` in `Tools/ooz` first); without either it logs
   "no walk map" and walks go through walls. A capture is the reference the generation is checked against:
   ```bash
   python scripts/walkmaps/poe2_walkmap.py
   ```
   - Start it before the client and let the client load the camp (a normal live test, below).
   - It writes `data/walkability/G1_town_seed1.bin` + `.json` (759 × 690). It exists here.
   - The Gateway loads the walk map when the client connects. During the capture session, walks still go through
     walls; reconnect the client to use the new map.
7. **Monster varieties.** Without `data/poe2/monster-varieties.json` the Gateway logs "no monsters". Write it from
   the captures (`*.objects.json`) and the Steam bundles (`npm ci` in `Tools/ooz` first):
   ```bash
   python scripts/re/poe2/monster_varieties.py
   ```
   - Rerun it after capturing a new area. It exists here. A file older than 2026-11-29 lacks `contactMs`: the
     monsters then hit at half their attack time, late against their swing. One without `ranged` entries (wave 45)
     leaves the Vile Imps walking up to melee.
   - With `POE2_LATER_ACTS=1` (waves 90, 99, opt-in) it writes the varieties and packs with the areas past Act 1 to
     their own files, `data/poe2/monster-varieties-later.json` (645 varieties) and `monster-packs-later.json` (540
     packs in 85 areas), read only with `Game_POE2_LATER_ACTS=1`; it does not rewrite `default-monster-stats.json`, and
     the default output is unchanged. Both exist here.
   - Then `python scripts/re/poe2/monster_mods.py` (waves 49, 66, 98): `data/poe2/monster-mods.json`, the monster mods,
     rare names, the varieties' tags and each area's rarity numbers. Without it every monster is normal; a file older
     than wave 66 (no `areas`) falls back to wave 49's percentages. Since wave 98 each affix also has `monster` and
     `aura` (for `Game_POE2_MONSTER_MODS=1`); an older file still loads. Regenerated here at the wave 98 merge.
   - **Bosses** (wave 75, used only with `Game_POE2_BOSSES=1`): `python scripts/re/poe2/bosses.py` writes
     `data/poe2/bosses.json` (83 bosses of the acts, interludes, trials and arenas, 2097 skills: rows by level, cast time,
     cooldown, BaseMultiplier, constant stats, the kill quest flag). `monster_varieties.py` now also writes every boss
     variety (110 varieties instead of 29; the others are unchanged): rerun both after a game update. Without
     `bosses.json` the Gateway logs "no bosses" and places none.
   - **Monster skills** (wave 96, used only with `Game_POE2_MONSTER_SKILLS=1`): after `monster_varieties.py` and
     `bosses.py` (it reads both), `python scripts/re/poe2/monster_skills.py` writes `data/poe2/monster-skills.json`
     (123 monsters, 303 skills). It exists here. Since 2026-11-30 a delayed blast also carries `released` (its effect's
     MiscAnimated, .ao, detonation and length; only the Vile Hag's UrchinCollectorDelayedBlast today), which the script
     reads from the effect's .ao through `animation_clips.py`; an older file still loads, and the blast then hits at the
     cast's contact as before (PORTING-POE2.md, "Hit timing from animation data", *Released effects*). Since 2026-12-01
     a mortar carries its shell as `projectile` (+ `mortar`, the MonsterMortar Id its `skill_behaviour_variation`
     names: the Flesh Larva's 1000, 750 units/s); an older file flies it at 40 cells/s. Rerun after pulling. Since
     2026-12-04 each skill also has its `types` (ActiveSkillTypes) and its projectile `useTarget` (UseTargetLocation)
     and, for a mortar, `single` (the MonsterMortar row's byte +0x38); without `useTarget` the monster projectiles keep
     the earlier straight line (`Game_POE2_MONSTER_PROJECTILE_FLIGHT`). `monster_varieties.py` writes `useTarget` in
     each `ranged` entry too. Rerun both (varieties first).
     Since 2026-12-04 both files carry a Geometry-class skill's GeometryAttack row as `geometry`
     (`geometry_attacks.py`; 1618 boss and 277 kit skills): rerun `bosses.py`, then `monster_skills.py`; an older file
     keeps the circles, cones and lines (`Game_POE2_GEOMETRY_HITS`). `POE2_BOSSES_OUT` / `POE2_MONSTER_SKILLS_OUT` write
     elsewhere to compare.
   - **Animation clips** (hit timing): after `monster_varieties.py` (it reads `monster-varieties.json` and
     `-later.json` when present), `python scripts/re/poe2/animation_clips.py ["<install>\Bundles2"]` (or `POE2_BUNDLES`)
     writes `data/poe2/animation-clips.json` (645 varieties, 741 rigs, 16866 clips, 2.5 MB; a few minutes on a cold
     cache). Without it every hit keeps the earlier timing and the Gateway's startup line says so. Rerun it after a game
     update or a new variety (PORTING-POE2.md, "Hit timing from animation data"). Since 2026-12-01 a variety's
     MonsterVarieties `Stance` block of its ACT is read over the top-level keys (the Flesh Larva's SpellProjectile exists
     only in `stance2`; 17830 clips): rerun after pulling. Since 2026-12-04 it also writes `fallbacks` (Animation.dat's
     fallback key for a key the ACT lacks: MeleeCombo → Melee), a projectile skill's class default key when its
     GrantedEffects row names no Animation (Throw, the MonsterProjectileSpell row's), each variety's `actMovementSpeed`,
     and reads the .ao statement views and the ACT statement `then` (722 varieties, 781 rigs, 18787 clips, no clip
     missing): rerun after pulling. An older file loads; its MeleeCombo swings stay gaps and the startup line says so.
     `python scripts/re/poe2/monster_hit_timing_audit.py` lists every Act 1-3 monster skill's timing and gaps
     (`--speeds` the walk speeds; PORTING-POE2.md, "Animation keys the ACT lacks").
   - **Player clips** (the player's hit timing): `python scripts/re/poe2/player_clips.py` (with `POE2_BUNDLES`) writes
     `data/poe2/player-clips.json` (the six class ACTs' stances, keys and timeline contacts, 6 MB; rerun it for contacts
     relative to a clip's own view, which older files had negative or too late). Without it the
     player's hits keep the earlier shares (0.5 / 0.667 of the action), logged as gaps (PORTING-POE2.md, "The player").
   - **Monster hit types** (wave 92): after `monster_varieties.py`, with dat.py's cache, `python
     scripts/re/poe2/monster_hit_types.py` writes `data/poe2/monster-hit-types.json` (204 varieties, 61 typed hits, the
     levels' poise thresholds). Without it `Game_POE2_STUN_BAR` falls back to the maximum life and every monster hit is
     physical. It exists here.
8. **Experience levels.** Without `data/tables/ExperienceLevels.json` the player stays level 1 and kills give nothing:
   ```bash
   python scripts/re/poe2/experience_levels.py
   ```
9. **Item types.** Without `data/poe2/item-types.json` monsters drop nothing:
   ```bash
   python scripts/re/poe2/item_types.py
   ```

10. **Server objects** (wave 27). Without `data/poe2/server-objects.json` the town has no NPCs, waypoint or stash.
    Write it from the captures and the Steam bundles (needs `.venv` and the user-local .NET for steamdump):
    ```bash
    python scripts/re/poe2/server_objects.py
    ```
    - It exists here (21 types). Rerun it after capturing a new area, and after wave 27 (its `talk` entries became
      objects with the options' flags; an older file does not load).
    - Rerun it (and the later file below) after 2026-12-01: NPCs Ids are built from their Metadata `.ot` (27 types: the
      Tree of Souls' kneeling Una and Clearfell's notice join) and every NPC names its options' source (`talkFrom`)
      and its BaseEvents `serialisation_start_flag` (`baseEvents`; without it the Grelwood's fallen Hooded One, a type
      with a Preload, is not placed).
      Until then the Gateway says the file has no `talkFrom` and keeps the earlier variant rule
      ([poe2-npcs.md](Agents/docs/poe2-npcs.md)). Since 2026-12-01 it also runs `lg.ps1 poe2 objects` (every Act 1
      area; needs the Steam bundles and Tools/ooz; `POE2_ACT1_GENERATED=0` skips it) and writes the NPCs the generated
      areas place (41 types: the Cemetery's, the Hunting Grounds' and the Manor's story glyphs join).
    - Rerun it after the tile glyphs (2026-12-01): `lg.ps1 poe2 objects` also prints the NPCs the tiles place ("tile
      npc") and every NPC a tile of the level's tile sets can place ("tileset npc"), and the dungeon generation places
      pre-unique rooms, so ClearfellPosting1, OldForestGlyph1, GrimTangleGlyph1–3 and VillageGlyph1 join (48 types). The
      later file (`POE2_EXTRA_OBJECTS=later`) gets the later acts' tile NPCs and Holten's HoltenGlyph the same way.
    - Rerun it after the monster-shaped NPCs (2026-12-01): types with shared timers are no longer left out and a type
      with a Monster component carries its MonsterVarieties row (`"monster"`), so Lachlann the Lost (G1_7) joins (42
      types) and Delwyn (G1_11) is written. An older file leaves both out ("components … not written").
    - With `POE2_EXTRA_OBJECTS=later` (or `=<file>` of types; waves 90, 99) it writes the types the generation places
      past Act 1 (`lg.ps1 poe2 objects later`: every later area and the endgame hub) with Act 1's to **`data/poe2/server-objects-later.json`**
      (`POE2_OBJECTS_OUT` overrides; `server-objects.json` stays as it is), with each vendor's `shop`, `shopRow` and
      `talkFrom`: the Act 2–4 and interlude towns' NPCs, vendors and waypoints, read only with `Game_POE2_LATER_ACTS=1`.
      Regenerate it after 2026-12-01: the file here (186 types, from a hand-made list) lacks the endgame hub's NPCs
      (230 types with `later`). `python scripts/re/poe2/object_types_check.py` checks its component lists
      against the Act 1 file; `Game_POE2_LATER_OBJECTS` picks which types are sent.
    - **Chests** (wave 58): `python scripts/re/poe2/chests.py` writes `data/poe2/chests.json` (the Chests rows, their
      components, ChestClusters). Without it, `Game_POE2_CHESTS=1` logs "no chests".
    - **Quest objects** (wave 102, used only with `Game_POE2_QUEST_OBJECTS=1`): `python scripts/re/poe2/quest_objects.py
      ["<install>\Bundles2"]` writes `data/poe2/quest-objects.json` (8 types in `server-objects.json`'s row shape: the
      obelisk, the three stakes, the summon point, Una, Leitis, and the bench, whose row the Gateway leaves to
      `Game_POE2_BENCHES`). The quest chests come from `chests.json`. Without it the Gateway logs "no quest objects".
      Regenerate it after 2026-12-01: the Grim Tangle's Una is written under her NPCs Id
      (`Metadata/NPC/Four_Act1/UnaGrimTangleSummon`); an older file has her under the `.ot` path, which the Gateway
      re-keys to the Id when it loads. Regenerate it after 2026-12-04 too: it adds the quest blockers (the Grim Tangle's
      roots, the memorial gate's blockers, the Cemetery arena's exit gate, each row with its `"blocking"`) and the fallen
      Hooded One's `HoodedMentorController`; without them the Gateway sends neither. `QUEST_OBJECTS_OUT=<path>` writes
      elsewhere to compare first.
11. **Quest tables** (wave 27). Without `data/poe2/quests.json` the quest flags are kept but never sent to the client,
    and the World panel knows no waypoint (the Gateway logs it):
    ```bash
    python scripts/re/poe2/quests.py
    ```
    - It exists here (6252 flags, 103 waypoint areas, 402 areas with entry or granted flags). Rerun it after wave 27's
      live fixes ("granted" flags), and after the quest passive points (wave 28 follow-up: `passiveRewards`, 106 flags;
      without it no quest flag grants points or stats). On build 26744644 it writes 6647 flags and 406 areas.
    - Rerun it after wave 97 (offers' `gold` and RewardOrder, `npcMetFlags`, the side-area rule that stops Root Hollow
      granting IronCountKilled); regenerated here at the merge.
12. **Passive nodes** (wave 28). Without `data/poe2/passives.json` the tree works but no node grants a stat (the
    Gateway logs it):
    ```bash
    python scripts/re/poe2/passives.py
    ```
    - It exists here (8783 nodes). It also writes `data/poe2/gold-respec-prices.json` (100 levels), the refund's cost.
    - **The tree's shape** (wave 101, used with `Game_POE2_PASSIVE_RULES=1` / `Game_POE2_ASCENDANCY=1`):
      `python scripts/re/poe2/passive_tree.py` writes `data/poe2/passive-tree.json` (the class roots, each node's
      neighbours and point flags from the `.psg`, the 37 Ascendancy rows, the ascendancy point flags; 178 KB). It exists
      here.
13. **Gems** (wave 30). Without `data/poe2/gems.json` no gem grants a skill and no uncut gem drops; the item types
    must hold the gems too (rerun `item_types.py` after wave 30: it now covers `Metadata/Items/Gems/`):
    ```bash
    python scripts/re/poe2/gems.py
    python scripts/re/poe2/item_types.py
    ```
    - A `gems.json` older than 2026-11-29 lacks `effect.minion`: rerun `gems.py`, or a minion gem crashes the client.
    - Both exist here (1188 gems, 47 uncut, 12 starting; 3612 item types with the flasks and the equipment, waves 32–33).
14. **Item mods** (wave 39). Without `data/poe2/mods.json` no currency orb changes an item (the Gateway logs it); the
    item types need their `tags` (rerun `item_types.py` after wave 39):
    ```bash
    python scripts/re/poe2/mods.py
    python scripts/re/poe2/item_types.py
    ```
    - Since wave 69: 2676 mods in pools (2076 regular prefixes and suffixes of the equipment, flask / charm and jewel
      domains, 299 desecrated, 114 Vaal corrupted implicits, 110 corruption upgrades, 77 essence-only rows), with
      poe2db's weights from the committed `scripts/re/poe2/poe2db-mods.json` (refresh it with
      `python scripts/re/poe2/poe2db_mods.py`). An older file still loads (every mod regular, weights 0/1).
      `dat.py` reads PoE2's `Mods.datc64` with its stat values as min/max pairs (`dat.OVERRIDES`).
    - Since wave 42 `mods.py` also writes `data/poe2/words.json` (610 rare name words) and `item_types.py` the bases'
      `implicits` (398 types): rerun both, or the rings show no implicit and rares drop without a name.
    - Since wave 70 `item_types.py` also writes the runes, soul cores, talismans, jewels, waystones, tablets and relics
      (4144 types) and per base `requirements`, `block`, `spirit`, `runeSockets`, a crossbow's `reloadMs`, a charm's
      `buffs`, a rune's `socketable`: rerun it, or sceptres show no Spirit and no rune can exist.
    - **Uniques** (wave 70). Without `data/poe2/uniques.json` no unique exists (`Game_POE2_UNIQUE` and a saved unique
      come back as their plain base). The client's data has no unique's base or mods, so the generator reads poe2db.tw
      (one page per unique, cached in `Tools/re/out/poe2db`; `--offline` reads the cache only) and matches each line
      to its Mods row:
      ```bash
      python scripts/re/poe2/uniques.py
      ```
      432 uniques, 2151 mod lines matched (8 not: hidden map / jewel lines), 21 legacy (no UniqueStashLayout row).
15. **Shop microtransactions** (wave 56). Without `data/poe2/mtx.json` the shop opens and shows the points, but every
    purchase is refused (the Gateway logs it):
    ```bash
    python scripts/re/poe2/mtx.py
    ```
    - 6193 microtransactions on build 26744644 (MtxTypes rows with an MtxTypeGameSpecific row, by their shop id).
    - It also writes `data/poe2/mtx-bundles.json` (115 bundles and their parts) from the client's cached catalogue
      (the newest file in `%LOCALAPPDATA%\Path of Exile 2\ShopData`, or a path as its argument): open the in-game shop
      once first. Without it a bundle is refused like before; rerun after the shop catalogue changes.
    - The shop's catalogue is the client's own (downloaded from the web, cached under
      `%LOCALAPPDATA%\Path of Exile 2\ShopData`); nothing to set up for it.
    - **Stash tabs** (wave 57): `python scripts/re/poe2/stash_layouts.py` writes `data/poe2/stash-layouts.json`
      (25 StashType sizes, 38 shop tab items, the slots of 9 slotted tabs, what 13 special tabs hold; since 2026-12-04
      943 CurrencyTab_StackSize stacks, 16 map tiers and 16 waystones, 34 unique categories and 449 unique cells). Without
      it no stash tab can be bought; a file written before 2026-12-01 has no shop list, one before 2026-12-04 no Map /
      Unique sub-stashes nor tab stacks (the Gateway says so): run it again.
    - **Cosmetic looks** (wave 94, used only with `Game_POE2_MTX_DRAW=1`): after `mtx.py`,
      `python scripts/re/poe2/mtx_looks.py ["<install>\Bundles2"]` writes `data/poe2/mtx-looks.json` (60 slots, 5273
      looks, 490 pets; 13 s). It exists here.

## Running a live test

From the repo root, in separate terminals or background jobs. Logs go to `logs/`, which git ignores
(`mkdir -p logs` once).

1. **Build** before the first run and after any change. Stop Auth and the Gateway first, or MSB3027 reports a
   locked DLL.
   ```bash
   dotnet build GameServer.slnx -c Release
   ```
2. **Gateway** (port 6112):
   ```bash
   Game_CLIENT=poe2 dotnet run --project src/GameServer.Gateway -c Release --no-build > logs/gateway.log 2>&1
   ```
3. **Auth** (port 21265, the port the redirected client dials):
   ```bash
   Game_CLIENT=poe2 Game_LOGIN_PORT=21265 dotnet run --project src/GameServer.Auth -c Release --no-build > logs/auth.log 2>&1
   ```
   - Every Steam login opens the account `Game_POE2_ACCOUNT` (default `steam`). It is created on first use, with
     the character `Game_POE2_CHARACTER` (default `Exile`, a Witch) when it has none.
   - Accounts and characters go in the save database (`data/saves.db`), shared with a PoE1 setup on the same
     machine: a character name must be unique across both.
   - Auth and the Gateway share `data/instance-secret.bin`, and the Gateway resolves each ticket through Auth's
     control port (20495).
   - **Before wave 15** the login was answered by `scripts/dev/poe2-login-harness` instead. It is kept for
     experiments: run it instead of Auth with
     `INSTANCE_SECRET=data/instance-secret.bin dotnet run --project scripts/dev/poe2-login-harness -- data/login-keys.json 21265 logs/harness.log`.
     Without `INSTANCE_SECRET` it serves its own scripted instance on 6112 and clashes with the Gateway. It
     hard-codes port 6112 and ticket 1, and is not in the solution (`dotnet run` builds it).
4. **Client.** Copy the patched exe into the install folder under the name the Frida scripts expect, and launch it
   directly (PowerShell):
   ```powershell
   $dir = "G:\SteamLibrary\steamapps\common\Path of Exile 2"
   Copy-Item data\poe2\PathOfExileSteam.patched.exe "$dir\PathOfExileSteam_le2.exe"
   $env:SteamAppId = $env:SteamGameId = "2694490"
   Start-Process "$dir\PathOfExileSteam_le2.exe" -ArgumentList "--nopatch" -WorkingDirectory $dir
   ```
   - Do not use the Steam launcher stub (`PathOfExile_x64Steam.exe`): it checks GGG's signature.
   - Without `SteamAppId` / `SteamGameId` the client quits before "Steam is loaded!".
   - The client logs in by itself with the Steam ticket. It may sit on the title screen for a few minutes first.
   - On launch it presses Play by itself on the preselected (last played) character.
   - To get back to the character screen, use "Exit to Log In Screen": the client logs in again by itself.
     "Exit to Character Selection" (C→S `0x173`) makes the Gateway close the connection (wave 87, untested live).
   - Create → league → class → name creates the character, plays its intro, then enters the game with it.
   - Set the movement option to **WASD** (in Options). Click-to-move is not served: the player stays put
     (PORTING-POE2.md, "A later client").
   - Walk with WASD (W sometimes sent nothing during testing) or by holding the mouse on the ground.
   - To test a fight without the walk, start the Gateway with `Game_POE2_ARRIVE=G1_2:1138,1306`: every entry into
     Clearfell then arrives beside its Rotting Guards.
5. **Optional, check the walk estimate.** Start the tracker before step 4.
   - `--follow` makes it wait for the client process.
   - It starts tracking only when the client reads the player object, on entering the area. Attached later, it
     logs nothing.
   - Delete `logs/track.log` first. `--log` appends, and the compare script takes the date from the first entry.
   ```bash
   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/track.log scripts/re/frida/poe2-track-player.js
   ```
   Walk around, then:
   ```bash
   python scripts/dev/poe2_walk_compare.py logs/gateway.log logs/track.log
   ```
   Wave 14's run gave a median gap of 2 cells.
6. **Optional, measure the hit timing.** It measures, in the client, when each attack's hit really plays against
   when ours does, for monsters hitting the player and the player hitting monsters. The addresses and how they were
   found are in PORTING-POE2.md, "Hit timing tool".
   - Start the Gateway of step 2 with `Game_POE2_TRACE=1` (the monsters' names) and its output in `logs/gateway.log`:
     `Game_CLIENT=poe2 Game_POE2_TRACE=1 dotnet run --project src/GameServer.Gateway -c Release --no-build > logs/gateway.log 2>&1`.
     Its `=> 0x1c8 action` and `=> 0x1cd hit` lines carry the object and the skill, sequence or target.
   - Delete `logs/hit-timing.log` first (`--log` appends). Start the tracer before step 4, in a second shell; it
     refuses to start on another client build (it checks the bytes of every function it hooks).
   ```bash
   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/hit-timing.log scripts/re/frida/poe2-hit-timing.js
   ```
   - Fight: let monsters swing at the player, and attack them. `Game_POE2_ARRIVE=G1_2:1138,1306` starts next to the
     Rotting Guards. Ctrl-C the tracer when done (it never stops the client).
   ```bash
   python scripts/re/poe2/hit_timing_report.py logs/hit-timing.log --gateway-log logs/gateway.log --csv logs/hit-timing.csv
   ```
   - The report prints, per direction, one row per (attacker type, skill, animation, started by our `0x1c8` or by the
     client): the count, the client's contact (its first gameplay animation event while that action is current), our
     hit (when the client plays our `0x1cd`), and hit − contact, in ms after the action began: mean [min..max]. With
     the Gateway log it adds the server's own `0x1c8` → `0x1cd` time and the `0x1c8`'s transit. `--contact` chooses
     the event names taken as the contact (default `contact`, then `melee_trail`, …); every event the action fired is
     listed anyway. The CSV has the same rows; `logs/hit-timing-actions.csv` has one row per action.
   - The Animation names come from `dat.py`'s cache (`Tools/re/out/poe2`); in a worktree pass
     `--dat-cache <repo>/Tools/re/out/poe2`. Without it the rows show the Animation.datc64 row number.
   - Self-check without the game: `python scripts/re/poe2/test_hit_timing_report.py`.
7. **Recommended, catch a crash.** `poe2-crash.js` costs nothing until the client raises an exception; then it logs
   one `{"k": "crash"}` line: the time (the Gateway log's clock), the faulting instruction as a VA at the image base
   `0x140000000` (feed it to `scripts/re/poe2/fn.py` / `around.py`) with its bytes, the memory access, the registers
   (image addresses named), a backtrace (image VAs, other modules as name+offset) and `lastTaken`: the last 200 S→C
   messages the client took (the instance dispatcher's ids, the world handler's ids with the object, and for
   `0x1eb` / `0x1ec` the Buffs component's view: instance, BuffDefinitions Id, display byte, the trailing list's
   length and first values). How it was built: PORTING-POE2.md, "Contagion crash". Like the hit-timing tool it
   checks the bytes of what it hooks, and it can run alone or with it (one runner, both scripts):
   ```bash
   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/client-crash.log scripts/re/frida/poe2-crash.js scripts/re/frida/poe2-hit-timing.js
   ```
   After a crash, `logs/client-crash.log` ends with the `crash` line, then `{"detached": …, "reason":
   "process-terminated"}`. A first-chance exception the client handles itself also logs a line (at most 20 a minute);
   the one it does not survive is the last before the detach.

8. **Optional, measure the player's position drift.** Nothing to start: run the Gateway of step 6 with
   `Game_POE2_TRACE=1` and the client with the position patch (setup step 3), play (walk, fight, pick things up), then
   ```bash
   python scripts/re/poe2/position_drift.py logs/gateway.log --speed --list 20 --min 5
   ```
   Without a log it reads every `logs/gateway*.log` written today. Per log it prints the offsets (cells, the largest
   axis difference) of the player's `0x1c8` from-cells against the client's cell: 'standing' (after a stop the next
   report confirms), 'walking' (interpolated between two reports), 'teleported' (a `0x1dd`), and apart from them
   'moved alone' (the client moved without a report: a lower bound). `>=46` counts the ones the patched client would
   put the player on (PORTING-POE2.md, "The player's from-cell"). `--list` names the worst with their times, to read in
   the log. The baseline of 2026-11-30 is in that section.

**After each test:**
- close the client;
- delete `<install>\PathOfExileSteam_le2.exe`;
- stop Auth and the Gateway (or the harness);
- delete `logs/track.log`, `logs/hit-timing.log` and `logs/client-crash.log`, and `logs/harness.log` if you used the
  harness.

**Never commit or share the harness log.** Its raw dumps can carry the live Steam session ticket and machine ids.
Auth redacts the ticket and the machine ids in its own log.

## Switches of waves 80–107

Environment variables of the Gateway (`Game_CLIENT=poe2`). The defaults are the merged code's.

| Switch | Default | What it does | Wave |
|---|---|---|---|
| `Game_POE2_EMERGE` | on | `0` leaves emerge monsters as before (created risen, no aggro step) | 80 |
| `Game_POE2_EMERGE_CELLS` | 24 | the distance (cells) at which a waiting monster rises | 80 |
| `Game_POE2_GROUND_EFFECTS` | off | `1` turns the server-side ground effects on (damage, ailments, buffs) | 81 |
| `Game_POE2_GROUND_OBJECTS` | off | `1` also sends the `VisibleServerGroundEffect` object to the client | 81 |
| `Game_POE2_STUN` | off | `1` sends the monsters' stuns (`0x1fc`, `is_heavy_stunned`) and lets monster hits light-stun the player, carried in their `0x1cd` (flag `0x400`, 500 ms: the client's own flinch); a player is immune to heavy stun except as the client lifts it: during Raise Shield, Kinetic Bash, Parry, Shield Charge, Resonating Shield and Runic Reprieve actions (their heavy stun window, `StunPoe2.WindowOf`) or with the stats `player_is_not_inherently_immune_to_heavy_stun` / `all_hits_stun_you`; then a full bar heavy-stuns it for 3 s (byte `0xff`); monsters are stunned either way | 82 |
| `Game_POE2_COOLDOWN_BAR` | on | `0` leaves the cooldown out of the skill records (no sweep on the bar) | 83 |
| `Game_POE2_HELD_QUEUE` | on | `0` answers a held continuation as a new use, as before | 84 |
| `Game_POE2_ACTION_QUEUE` | on | `0` answers a use during the player's action at once and dates its cast to the end of the one in progress, as before. On, the client's own queue rule (0x141e4e340): the same skill again, and another after the cast's lock_cancelling start, wait for its end (dropped after 400 ms or the skill's `action_allowed_queue_time_override_ms`) and get their `0x1c8` then; another skill before the lock, a move or a pickup outside the lock, a dodge roll cut the cast now; a move against the facing inside the lock keeps it, outside it drops the cast's release too. The lock windows need `player-clips.json` from `player_clips.py` of 2026-12-01 ("lock"); an older file keeps the same-skill rule and otherwise answers at once (a gap, logged) | the action queue |
| `Game_POE2_PRECISE_FRAMES` | on | `0` goes back to a frame end (`0x2f4`) every 33 ms, each 33 ms long. On, each frame is as long as the time it covers (a `0x2f5` before its `0x2f4` when the length changes, then 33 again), and the answers to a client message go in a 1 ms frame of their own at once: the client reads a use's `0x1c8` on arrival (median 24 → 7 ms on the 2026-12-01 session) and starts the action at the server's time, not 0–33 ms earlier ([poe2-hit-latency.md](Agents/docs/poe2-hit-latency.md)) | hit latency |
| `Game_POE2_PLAYER_DUE` | on | `0` leaves the player's timed work (a cast's release and hits, a melee hit, a held skill's next cast, a waiting use) to the next 33 ms beat (it ran a median 16–17 ms late). On, the frame loop wakes at its time and sends it framed at once; the monsters stay on the beat. Needs `Game_POE2_PRECISE_FRAMES` | hit latency |
| `Game_POE2_HELD_RETARGET` | off | `1` answers a held re-aim onto another monster during the action (`0x1aa` / `0x1a7`) with S→C `0x1cb`, the new monster's cell: the action drops its old target object without starting again. Keep off: for an ordinary attack or spell the cell is ignored (action vtable `+0x128` is a no-op in 1,173 of 1,213), so the cast in progress only stops following its monster; the next `0x1c8` already names the new one. Never sent in any log | held retarget, targeting |
| `Game_POE2_MONSTER_BODIES` | off | `1` makes the other monsters bodies to a monster's client path walk, by the client code's rule (`Poe2Bodies`: the filters `0x141ee0180` / `0x141deb190`, the walk check `0x141dea740`, a step closer than the two ObjectSizes refused). Off because the client draws monsters overlapping. `Game_POE2_MONSTER_CROWD` (wave 85's separation) is removed | monster bodies on the client |
| `Game_POE2_MONSTER_BODY_REACH` | off | `1` measures melee reach between body edges, in world units | 85 |
| `Game_POE2_MONSTER_RESYNC` | 0 | the drift (cells) from which a stopping monster is hard-set with `0x1dd`; 0 never | 85 |
| `Game_POE2_MONSTER_ANCHOR` | on | `0` stops taking a targeted use's cell (`0x1a5`, the client's own view of the monster) as the server's monster position | monster positions on the client's view |
| `Game_POE2_MONSTER_CLIENT_PATH` | on | `0` goes back to the straight leg to the server's next route corner for a walking monster's estimate, instead of the client's own path search (`0x141edeb10`, `Poe2Pathfinder`: re-pathed every 0.25 s to the Move's aim, standing at a short path's end) | the client's monster path search |
| `Game_POE2_MONSTER_CLIENT_REACH` | on | `0` goes back to MaximumAttackDistance + 2 cells (centre to centre) for a monster's melee swing, instead of the client's own walk-in range test (`0x141dd8ed0`: whole cells, the bodies' sizes, the minimum distance) | the client's walk-in range test |
| `Game_POE2_PLAYER_CLIENT_REACH` | on | `0` goes back to the weapon range in world units + 2 cells for the player's melee walk-up and reach, instead of the client's range test with the player's Melee maximum (hands' distance + `attack_maximum_action_distance_+`), the step distance and the bodies (player 0/4/3, the monster's ObjectSize) | PORTING-POE2.md, "The player", *The player's melee reach* |
| `Game_POE2_CHECKPOINT_CURRENT` | off | `1` sends the current checkpoint (S→C `0x6b`) | 86 |
| `Game_POE2_CHECKPOINT_TRAVEL` | on | `0` turns off checkpoint travel on the area map (the list `0x355`, the map `0x98` kind `0x2a`, the pick `0x356`) | 86 |
| `Game_POE2_CHECKPOINT_BLOCK` | on | `0` lets the walk estimate pass through checkpoints | 86 |
| `Game_POE2_IN_AREA` | on | `0` leaves the in-area transitions (Ogham Manor's stairs) out | 86 |
| `Game_POE2_EXIT_TO_SELECT` | on | `0` leaves the client waiting on Exit to Character Selection, as before | 87 |
| `Game_POE2_BOSS_BASIC_ACTIONS` | on | the bosses' stance and emerge basic actions (`0x1c8`: the intro's ChangeToStance1 where a boss has no CTS1BossFightStart, the reset's way back to the creation stance, phase stances, emerges); `0` turns them off | 89 |
| `Game_POE2_BOSS_DAMAGE_SCALE` | 0.5 | the factor on every boss hit; `1` for the game's numbers | 89 |
| `Game_POE2_LATER_ACTS` | off | `1` serves Acts 2–4 and the interludes, the caravan's stop travel (`0x143`) and town connection travel (needs the game files); since wave 99 also the later towns' objects, varieties and packs (`*-later.json`), since wave 103 the Act 2/3 quest triggers | 90, 99, 103 |
| `Game_POE2_STUN_BAR` | off | `1` sends the build-up bytes of `0x1cd` and runs the client-aligned stun, freeze and electrocute bars | 92 |
| `Game_POE2_PLAYER_AILMENTS` | off | `1` splits monster hits on the player by type and applies chill, freeze, shock, ignite, poison and bleed | 92 |
| `Game_POE2_MTX_DRAW` | off | `1` draws worn cosmetics (skins, effects, attachments, pets, stats); set it for the Gateway and Auth | 94 |
| `Game_POE2_CHARMS` | off | `1` lets charms trigger (kill charges for charms come either way) | 95 |
| `Game_POE2_FLASK_BUFF` | off | `1` also sends the `flask_effect_life` / `flask_effect_mana` buff on a flask use | 95 |
| `Game_POE2_TOWN_REFILL` | off | `1` keeps life, mana, energy shield and the flasks full in a town every tick (the behaviour before the healing well); off, the well does it (ClientStrings 7528, 888, 889) | healing well |
| `Game_POE2_CONTAGION_DEBUFF` | off | `1` sends Contagion's debuff (`0x1eb` row 499) with the 8 implementation values its client object reads; off, no buff whose implementation reads that list is sent (the empty list crashed the client) | Contagion crash |
| `Game_POE2_MONSTER_SKILLS` | off | `1` gives regular monsters their whole skill set and the skill AI | 96 |
| `Game_POE2_MONSTER_DEATH_ACTIONS` | off | `1` also sends a dead monster's `0x1c8` with its death skill | 96 |
| `Game_POE2_QUEST_TRAVEL` | off | `1` lets the Hooded One's "Travel East" travel to G2_1 (served only with `Game_POE2_LATER_ACTS=1`) | 97 |
| `Game_POE2_MERCHANT_SALES` | on | `0` turns off the local buyer of the Merchant's tabs (listed items sell at their price on the next area entry; `/merchant sell` sells at once either way); listing works regardless | 109 |
| `Game_POE2_BARKS` | on | `0` turns off the server's NPC barks (S→C `0x1f2`: the Tree of Souls' Hooded One calls for help when the player comes within 50 cells; S→C `0x2e5`: a vendor's line after a sale and a buyback; Agents/docs/poe2-npcs.md "Barks") | barks |
| `Game_POE2_MONSTER_MODS` | off | `1` rolls the allied auras, grounds on death and trails, and sends the magic / rare glow and a rare's size | 98 |
| `Game_POE2_LATER_OBJECTS` | `live` | which later object types are sent (with `Game_POE2_LATER_ACTS=1`): `live` only the 71 of 161 whose blob layout an Act 1 type showed live, `all` every type that can be written, `0` none | 99 |
| `Game_POE2_PASSIVE_RULES` | off | `1` allocates weapon set nodes and checks the client's point counts and connections on allocation and refund; stats of a set not in use go out as 0 | 101 |
| `Game_POE2_ASCENDANCY` | off | `1` handles the ascendancy choice (`0x41`, `/ascendancy`), the class byte's ascendancy bits, the ascendancy points in `0x3a` and ascendancy nodes | 101 |
| `Game_POE2_PASSIVE_DAMAGE` | off | `1` adds the passives' increased damage to the player's hits | 101 |
| `Game_POE2_QUEST_OBJECTS` | off | `1` serves Act 1's quest objects (the obelisks, the rune stakes, the summon point and Una, Leitis; `quest-objects.json`), the Lute Box and the Blacksmith's Chest (even without `Game_POE2_CHESTS`), the memorial gate's trigger, and Renly's tools hand-in; the camp's bench stays `Game_POE2_BENCHES`' | 102 |
| `Game_POE2_REWARD_WINDOW` | on | the reward window (`0xa8`) for every offer that is not the direct hand-over of one quest item (2026-12-01; wave 102 had it off and only for several items); `0` gives the first item at once | 102 |
| `Game_POE2_OPEN_SCREENS` | off | `1` runs an NPC script's SendOpenScreen (`0x98`: the respec tree `0x41`, the currency exchange `0x44`) | 102 |
| `Game_POE2_QUEST_KILLS` | off | `1` (with `Game_POE2_BOSSES` off) sets an Act 1 boss's seen and kill flags and drops its quest item when the player reaches its spot | 102 |
| `Game_POE2_QUEST_BLOCKERS` | on | the quest blockers (the Grim Tangle's roots, the memorial gate, the Cemetery arena's exit gate; from `quest-objects.json`, so with `Game_POE2_QUEST_OBJECTS=1`) are sent and stop the walk estimate until their flag; one whose flag this server cannot set is left out; `0` sends none ([poe2-quests-act1-2.md](Agents/docs/poe2-quests-act1-2.md)) | 2026-12-04 |
| `Game_POE2_MENTOR_CONTROLLER` | on | the fallen Hooded One's HoodedMentorController is placed by him and linked (`0x304`, object values); `0` leaves it out | 2026-12-04 |
| `Game_POE2_INTERACTION_START` | on | a dialogue with Lachlann or Shambrin opens with their `*_interaction_start` client Function (`0x2ba`); `0` does not call it | 2026-12-04 |
| `Game_POE2_COMBAT_RULES` | off | `1` turns on PoE2's hit and defence rules (accuracy, crits, armour, evasion, block, resistances with act penalties, penetration, regeneration, leech over time) | 104 |
| `Game_POE2_ENDGAME` | off | `1` serves the endgame hub, the server-side Atlas, waystone runs and map completion (needs the game files) | 105 |
| `Game_POE2_ENDGAME_OPEN` | off | `1` opens the hub to any character (test aid) | 105 |
| `Game_POE2_BENCHES` | off | `1` serves the camp's Salvage Bench: the objects, the window, salvaging, Renly's tools hand-in (also with `Game_POE2_QUEST_OBJECTS=1`), the league flag set in the Player | 106 |
| `Game_POE2_ANIMATION_CLOCK` | on | `0` turns off the animation clock: monster, kit, boss and minion hits go back to the averaged `contactMs` / half the attack time, and the melee 0x1cd to kind 0x01 (`animation-clips.json`) | hit timing |
| `Game_POE2_ANIMATION_FALLBACK` | on | `0` makes an ACT key a variety lacks a clock gap again; on, it plays the key's Animation.dat fallback chain as the client's ACT lookup does (0x141e63680, the row's +0xa: MeleeCombo / MeleeFire → Melee, OffFrenzy → Frenzy, SpellProjectileFire → SpellProjectile → SpellAreaOfEffect), so those swings are timed by the clip the client plays (needs `animation-clips.json` from 2026-12-04) | hit timing |
| `Game_POE2_ACT_THEN_PARTS` | on | a key whose ACT `then` chain's parts hit at different times is a clock gap (which part a swing plays is not known); `0` times it by its first part | hit timing |
| `Game_POE2_MONSTER_HIT_SYNC` | on | a monster's melee hit on the player whose clip times it by a `contact` event, or (the Melee class) by its damage pattern's sweep, goes queued (0x1cd kind 0x10, the swing's sequence) two server frames before that moment, so the client plays the flinch at its own contact frame (0x141e56ae0 queues it, 0x14197d780 plays it) or when its own sweep takes the player (0x141a16550 → 0x14197d6b0); `0` applies it at once at the server's contact again (2026-12-01; the earlier opt-in sent kind 0x11 at the swing's start, which the client applied at once: the early hits) | hit timing |
| `Game_POE2_MONSTER_HIT_DAMAGE_AT_STRIKE` | on | the damage of such a queued hit (the life and energy shield updates, ailments, death screen) goes one server frame before the server's strike instead of with the hit two frames before it (the 0x1cd carries no amount and the client sets the pool when it reads the 0x1cf); the life update is re-read when it goes out; `0` sends it with the hit again | hit timing |
| `Game_POE2_ACTION_SEQUENCES` | on | `0` sends every monster, kit, boss and minion action (0x1c8) and melee hit (0x1cd) with sequence 0xffff again, so each monster plays one fixed clip of its pool; on, each object numbers its actions 0x8001, 0x8002, … as GGG's servers do, and the clip the client picks is the one the server times | hit timing |
| `Game_POE2_PROJECTILE_HIT_ACTION` | on | `0` sends the player's projectile hits (spells, Chaos Bolt, attack-gem and bow projectiles) as kind 0x01 with no action again; on, they name the cast while it is the client's current action (kind 0x11) and else its first detached clone (kind 0x31, sequence 0xffff, index 2: `InstanceSessionPoe2.PlayerProjectileHit`). Since 2026-12-01 it also binds a monster's projectile hits (the ranged throw, kit projectiles, boss shots, a mortar's landing) to the firing `0x1c8`'s own sequence and index 2 (`InstanceSessionPoe2.MonsterProjectileHit`) | projectile hits |
| `Game_POE2_PROJECTILE_SKILL_STATS` | on | `0` sends monster and boss skill records without stats again; on, a skill whose stat set fires projectiles (`base_is_projectile` / `show_number_of_projectiles`) or a MonsterMortar kind carries its constant stats, implicit flags, `skill_behaviour_variation` / `skill_art_variation` / `damage_hit_effect_index` and `skill_fires_projectiles` / `virtual_base_number_of_projectiles` in its record (`Poe2SkillRecordStats`): the client reads a skill's stats from its record only, and with none every monster volley fired 0 projectiles | monster projectiles drawn |
| `Game_POE2_GEOMETRY_SKILL_STATS` | on | `0` sends the Geometry* kinds' records (geometry_attack / spell / trigger / projectiles / mortars, monsters and bosses) without their geometry stats again (the row itself stays with `Game_POE2_SKILL_VARIATION_STATS`); on, they carry `skill_behaviour_variation` (the row the client's Geometry action draws: without it every slam and cone used row Id 0) even with the variation switch off, `geometry_attack_arc_angle` and the area factor `total_skill_area_of_effect_radius_+%_including_final` as the client's calculators make it (PORTING-POE2.md, "GeometryAttack and GeometrySpell: the record and the shape") | monster slams, cones, waves |
| `Game_POE2_GEOMETRY_HITS` | on | `0` hits geometry skills with the circles, cones and lines as before; on, a kit's area move, leap slam and on-death skill, a boss's circle / cone / line move, Act 1's spells and triggered parts, the late bosses' spells and Beira's spike explosions hit in the skill's GeometryAttack row's shape, placed and expanding as the client's (`Poe2GeometryAttack`). Needs bosses.json and monster-skills.json regenerated with "geometry" | monster and boss area hits |
| `Game_POE2_PROJECTILE_COUNT` | on | `0` keeps the earlier counts (a spell's base + supports, an attack's hit count, 8° attack fans) and records without the count; on, the server's projectile count is the client's volley count (`Poe2ProjectileCount`: 0x141b1b390, 0x141b1b230, the calculator 0x142338b80 of `unscaled_number_of_additional_projectiles`), monster and boss records carry `unscaled_number_of_additional_projectiles`, a player projectile gem's record carries its count, release and fan stats, and an attack's volley fans as the client's (PORTING-POE2.md "Projectile count and monster projectile flight") | additional projectiles, multi-projectile volleys |
| `Game_POE2_MONSTER_PROJECTILE_FLIGHT` | on | `0` flies monster projectiles as before (a straight line from the monster's cell, CollisionRadius + 1.5 cells wide; a mortar at the player's cell after distance / speed); on, each projectile of the client's volley (`Poe2MonsterVolley`: count, release 30 units ahead, fan, range 150 cells or UseTargetLocation's fan point, cell steps) strikes the player only when a stepped cell touches the player's cell then (CollisionRadius against the player's body 4), naming its clone 2 + k; a mortar shell lands at its fan point. Needs `useTarget` in monster-skills.json / monster-varieties.json (rerun the generators), else it keeps the earlier line and logs a gap | monster throws, kit shots, boss shots, mortars |
| `Game_POE2_PROJECTILE_GEOMETRY` | on | `0` keeps the earlier projectiles: straight from the player's cell, the server's own 30° / 70° fan, a monster struck within 4 cells of the line; on, the player's spell projectiles start at the clip's contact position turned by the player's facing, fan as the client's (atan(60 / distance)), step the client's cells and strike by the client's touch test (ObjectSize + CollisionRadius), and the wand and bow projectiles use the same touch test (PORTING-POE2.md "Projectile flight and collision"); since 2026-12-04 a gem attack's volley also leaves from the client's release at its Projectiles row's speed when the row is known by name, grenades burst at the aim after their fuse and ground-targeted shots that never collide land at the aim (PORTING-POE2.md "Aim at the own cell and point-blank releases") | Spells, Spark, wand / bow projectiles, gem projectile attacks |
| `Game_POE2_SPARK_PATHS` | on | `0` flies Spark's sparks straight from the player as before; on, each spark flies the client's own wandering path (same seed: the action sequence, the clone index, the repeats, the player's id; same legs, corridor and end), so the server strikes what the client draws (PORTING-POE2.md "Spark's sparks") | Spark |
| `Game_POE2_OWN_CELL_AIM` | on | a projectile skill (spell or attack) aimed at the player's own cell goes where the client's projectile action sends it: its start moves the target cell by a seeded draw (the action sequence, the clone index, the hit count, the repeats, the player's id: always the same way for one player, about 60 cells off) and turns the player to it, and the release does it again when the player stands on the target then; `0` keeps the earlier own-cell rule (a fixed direction). With `Game_POE2_PROJECTILE_GEOMETRY` the release also walks the spawn out from the player's cell (walls stop it) and, for Spark, Essence Drain and the arrows (`check_for_targets_between_initiator_and_projectile_source`), pulls it back onto the nearest monster in the corridor to the hand, so a point-blank cast strikes it (PORTING-POE2.md "Aim at the own cell and point-blank releases") | Spark, Lightning Arrow, all projectile skills |
| `Game_POE2_PROJECTILE_HIT_CAST` | on | `0` names the cast's detached clone on every player projectile hit, as before 2026-12-01's second pass; on, a hit while a cast of that skill is the client's current action names the cast (kind 0x11): the clone lives only 110–160 ms past the contact, so most hits found no action (poe2-client-messages.md "Which action a `0x1cd` plays with") | projectile hits |
| `Game_POE2_PROGRESSION_RULES` | off | `1` turns on the endgame death penalty, the level 95+ penalty and the instance monster memory | 107 |
| `Game_POE2_SPAWNED_OBJECTS` | on | a boss's GeometryTrigger move whose part is a SpawnObject skill (Beira's spike fields) creates the part's objects (0x2f7) at the trigger points the client's generators give, each hitting at its clip's contact; `0` keeps the script's circles (PORTING-POE2.md wave 76, *Spike fields*). Also the regular monsters' kits (FungalCascade's mushrooms, the vine pod: PORTING-POE2.md, *Spawned objects of the regular monsters*). Needs bosses.json and monster-skills.json regenerated with their "trigger" / "spawn" / "beam" | wave 76 |
| `Game_POE2_BOSS_TRIGGERED_PARTS` | on | a boss's GeometryTrigger move whose part the client draws itself (a GeometryAttack / GeometrySpell, a projectile or a mortar: the Brambleghast's vine cascade, Candlemass's candles, Asinia's mortars) starts that part on the client at each trigger point with S→C `0x1f9` (flags `0x0418`); `0` sends nothing there (the server's hits stay) (Agents/docs/poe2-act1-bosses.md) | wave 76 |
| `Game_POE2_BOSS_BODY_MOVES` | on | a boss leap or dash (DashToTarget / DashAttackToTarget: the Putrid Wolf's jump, Draven's dash, the Crowbell's leap) or teleport (Teleport: the Devourer's eruption, the King in the Mists) moves the server's estimate as the client's action moves the boss (between `leave_ground` and `hit_ground` to the end `0x141b0e240` works out; a teleport to the `0x1c8`'s target cell at the first contact), its record carries the distances the client reads, and its hit lands where it lands; `0` keeps the boss where the server has it and the records without those stats (Agents/docs/poe2-act1-bosses.md, "Body moves") | wave 76 |
| `Game_POE2_BOSS_TRIGGERED_PARTS` | on | a boss's GeometryTrigger move whose part the client draws itself (a GeometryAttack / GeometrySpell, a projectile or a mortar: the Brambleghast's vine cascade, Candlemass's candles, Asinia's mortars) starts that part on the client at each trigger point with S→C `0x1f9` (flags `0x0418`); `0` sends nothing there (the server's hits stay). Also Beira's revive wave (EGCarrionCroneRevive at `revive_wave`) (Agents/docs/poe2-act1-bosses.md) | wave 76 |
| `Game_POE2_BOSS_TRIGGERED_SHOTS` | on | a boss move whose clip releases a projectile skill of its own at each contact (Beira's ice spears: HagBossIceSpear from HagBossIceSpearBarrage) starts that skill on the client with S→C `0x1f9` at the player (target object) and names it on the shot's hit; `0` leaves the shots the server's alone (the spears invisible, as live 2026-12-01) | Beira 2026-12-04 |
| `Game_POE2_BOSS_DAEMONS` | on | a boss's GeometryTrigger move whose part is a `move_daemon` skill (Beira's frost waves: MDCarrionCroneWave) wakes the part's daemon monster at each trigger point (no AI, no damage taken), moves it away from the boss at the clip's `move_daemons` event and removes it when the clip ends; `0` (or no daemon in monster-varieties.json) keeps the script's crawling ring. Needs bosses.json ("daemon") and monster-varieties.json regenerated | Beira 2026-12-04 |
| `Game_POE2_SKILL_VARIATION_STATS` | on | every boss and monster skill record carries its GrantedEffects variations (`skill_behaviour_variation` …), not only a projectile's or mortar's: the client's GeometryAttack (`0x141998e60`), ExecuteGEAL (`0x1419d5190`), MoveDaemon and GeometryTrigger actions find their row by it; `0` sends them for projectiles and mortars only, as before | Beira 2026-12-04 |
| `Game_POE2_TILE_NPCS` | on | the NPCs a tile's `.tmd` places (Act 1's story glyphs: the camp's "Proclamation", the Grelwood's "Count's Sentencing", Root Hollow's "The Way Out"; [poe2-npcs.md](Agents/docs/poe2-npcs.md) "Tile NPCs"), each with its record's model as the client names it (`<mesh>;<.ao>`), from the level's generation (a captured area takes its generation's); `0` leaves them out | story glyphs |

Waves 91, 93 and 100 have no switch (the level generator's new parts touch no Act 1 area; the tree's alternative ids
are framing only); wave 103 rides on `Game_POE2_LATER_ACTS`, with `Game_POE2_BOSSES=1` for its fights. Two changes are
always on: the ES recharge delay of 4 s and the leech cap (wave 104), and Resurrect sending the mana (wave 107). Script
inputs of waves 90 and 99, off unless set: `POE2_LATER_ACTS=1` (`monster_varieties.py`), `POE2_EXTRA_OBJECTS=<file>`
(`server_objects.py`), `LEVELGEN_SERVE_POINTS=1` (`lg.ps1 poe2 serve`), `LEVELGEN_OBJECTS_OF=<regex>` (`lg.ps1 poe2
objects`).

**Chat commands for testing** (type them in the chat box, Enter):
- `/ascendancy [name | 1-3]` (wave 101, `Game_POE2_ASCENDANCY=1`): lists the class's ascendancies and the points, or
  sets one (no server message opens the trials' selector window). Ascendancy points come from
  `Game_POE2_QUEST_FLAGS=AscendancyPoints1,AscendancyPoints2`.
- `/atlas` (wave 105, `Game_POE2_ENDGAME=1`): shows the Atlas; `/atlas hub` travels to The Ziggurat Refuge once unlocked
  (or with `Game_POE2_ENDGAME_OPEN=1`); `/atlas run N` (in the hub) spends the first waystone of the main inventory on
  node N's map; `/atlas enter` goes back into the open map while it has portals.

## Waves 80–107: what to check live

Each wave's "To check live" in PORTING-POE2.md has the steps; in short:
- Hit latency (`Game_POE2_PRECISE_FRAMES`, `Game_POE2_PLAYER_DUE`): a fight with `Game_POE2_TRACE=1`, the recorder and
  `poe2-hit-timing.js`, then `scripts/re/poe2/hit_latency.py` against the numbers in
  [poe2-hit-latency.md](Agents/docs/poe2-hit-latency.md); no hitch in the monsters' walks and swings; the life drop of a
  monster's hit still with its strike.
- Wave 80: the Mud Burrow's larvae drop from the ceiling or leave their burrows near the player, and only then; the
  first chase after an emerge moves them; the aggro sounds.
- Wave 81 (`Game_POE2_GROUND_EFFECTS=1 Game_POE2_GROUND_OBJECTS=1`): Ice Nova's chilled ground draws with no
  "Buffer Underflow" and fades after 8 s; whether the time is seconds; a boss's ground hurts while standing in it.
- Wave 82 (`Game_POE2_STUN=1`): the heavy stun animation for 2 s; the stun bar's "stunned" state; the player light-stunned
  by several zombies: its directional flinch for 0.5 s, no Client.txt "doesn't have the animation" line, no desync
  (`scripts/re/frida/poe2-trace-stun.js`).
- Wave 83: a cooldown skill greys and sweeps; the uses counter (Frost Wall, Blink) and whether uses come back one at
  a time; recovery from supports and passives; Hourglass.
- Wave 84: a held Chaos Bolt swept over a monster (no cut cast); a held Punch going on after a kill; Flameblast's
  stages while re-aiming; `0x1ac` or `0x1ad` on a key release; whether `0x1a9` appears.
- Wave 85: body reach and resync (`track_monsters.py`). Monster bodies on the client: whether pack members overlap on
  the client with today's server (`track_monsters.py record` on a pack; the 2026-11-29 tracks did), and why the client
  skips them although Monster.ot sets `blocking` (`poe2-move-path.js` logs each re-path; the leads are in the section);
  the Gateway's CPU with 20+ chasing monsters.
- Wave 86: the lit current checkpoint (`Game_POE2_CHECKPOINT_CURRENT=1`); travel on the area map (a click on a lit
  checkpoint opens it, a node picked sends wire `0x356`); Resurrect after a travel; Ogham Manor's stairs.
- Wave 87: Exit to Character Selection; no "not framed" lines on entering; the sprint option; flasks in town; any
  "client error report"; the passive tree's alternative Choose / Confirm ids.
- Wave 88: seed-1 traces of the later acts against the generator (`Game_POE2_TOUR`, `lg.ps1 poe2 diff`).
- Wave 89 (`Game_POE2_BOSSES=1`): Beira leaves her pre-emerge idle at the fight's start (CTS1BossFightStart, her 23rd
  Actor skill `0x117`), casts her ice spear barrage (ice_spear_combo_01, five spears), raises her wolves after 80 % (one
  per contact of raise_freeze_01, each climbing out of the ground with a beam from her, then reviving about 3.6 s after
  her cast and fighting about 3 s later) and
  goes back to the pre-emerge idle (`ChangeToStance2`, `0x200016c4`) when the player dies; the big bar leaves the screen on
  the death; her head drops without a crash; emerges of woken adds; `Game_POE2_BOSS_DAMAGE_SCALE=1` doubles boss hits.
- The mana pool index of `0x1cf` (the code sends 1, which wave 93's reading of the Life handler confirms): mana
  updates land on the mana globe.
- Wave 90 (`Game_POE2_LATER_ACTS=1`): G2_1 by the World panel from the camp, then the caravan: does a pin click send
  `0x143` or `0x5b`, and what does the client expect after `0x143`? Exit indexes in later towns; the Act 3 camp's three
  exits; Act 4's boat; the Act 2–4 NPCs after `POE2_EXTRA_OBJECTS`.
- Wave 91: seed-1 traces of `MapCrypt 1` (the shrine roll), `P3_1 1` (Incursion), `G2_7 1` or `G3_12 1`
  (`MatchAllTileKeys`), `G2_1 1` / `G3_2_1 1` (the trimmed world-map pre-pass).
- Wave 92 (`Game_POE2_STUN_BAR=1`): Heavy Strike fills a monster's stun bar, it decays after 8 s, a full bar stuns
  (once; a disconnect on `0x1cd` means the bytes are wrong); freeze and electrocute from Ice Nova and Spark; whether
  the client's primed thresholds (10/30/40/50 %) are what the code's 40/50/60/70 % should be. With
  `Game_POE2_PLAYER_AILMENTS=1`: the ailment buffs on the HUD from Grave Skeleton casters and Rusted Soldier archers; a
  charm moved into the flask bar.
- Wave 93: which tree action sends wire `0x364` / `0x365`; no "not framed" line after it.
- Wave 94 (`Game_POE2_MTX_DRAW=1` for the Gateway and Auth): a body armour skin, a weapon effect, attachments, a pet
  that follows, footprints, the character screen.
- Wave 95: flask charges per kill (half a charge per normal kill, 2 magic, 10 rare); Seething at low life; with
  `Game_POE2_CHARMS=1` a Golden Charm on a rare kill; charges from Killing Palm, their 15 s and death;
  `Game_POE2_FLASK_BUFF=1`.
- Wave 96 (`Game_POE2_MONSTER_SKILLS=1`): the client accepts a regular monster's full Actor list on entering Clearfell
  (the main risk); the ranged larvae's mortar; triggered parts; the Fungal Zombie's explosion.
- Wave 97: RenlyIntro at the gate, then Renly at the forge; the rewards (gem, 100 gold); the gossip after Met-Renly;
  the lute leaving on delivery; "Travel East" lights G2_1.
- Wave 98 (`Game_POE2_MONSTER_MODS=1`): the blue and gold glows, a rare 10 % larger, aura nameplates, fire resistance.
- Wave 99 (`Game_POE2_LATER_ACTS=1`): the Act 2–4 and interlude towns' NPCs with no crash (then
  `Game_POE2_LATER_OBJECTS=all`, noting any type that crashes); each later vendor's buy window on its own shop; the
  caravan's door at the council ramp before the Perennial King and at the side ramp after, with the connection's index.
- Wave 100: seed-1 traces of `G2_10_1 1` or `MapSeepage 1` (priorities), `P3_5 1` or `MapAlpineRidge 1` (FileGroups),
  `MapUberBoss_CopperCitadel 1` against `MapCrypt 1` (no shrine draw), `G4_1_1 1` (ShipPlugin's sub-area).
- Wave 101 (`Game_POE2_PASSIVE_RULES=1`): `0x3c` byte 5 on set I / II nodes, the node kept on its set, "Weapon Set"
  points, the sheet following a swap, a multi-node Apply not refused; with `Game_POE2_ASCENDANCY=1` and
  `AscendancyPoints1`, `/ascendancy Titan` and an ascendancy node; whether anything sends `0x41` or wire `0x364` /
  `0x365`.
- Wave 102: Renly's TheMiller (option 1, one Uncut Skill Gem) and TheOutcast's charms (Finn, option 17) open `0xa8` on
  the `0x600` grid; whether the pick is `0xa9` (dragging the choice into the inventory) or `0xad` and whether the
  emptied grid closes the window. With
  `Game_POE2_OPEN_SCREENS=1`, the Hooded One's respec opens the tree (`0x98` kind `0x41`, 1) in refund mode. With
  `Game_POE2_QUEST_OBJECTS=1`: each quest object's blob with no crash (the obelisks and the summon point with
  ControlZone, the stakes, Leitis, Una), visible and clickable; Leitis after the Executioner and her ReturnToClearfell;
  the Lute Box drops the Lute; three stake clicks release the Hooded One. With `Game_POE2_QUEST_KILLS=1` (bosses off):
  an Act 1 boss's spot sets its flags and drops its item.
- Wave 103 (`Game_POE2_LATER_ACTS=1 Game_POE2_BOSSES=1`): Rathbreaker's kill opens Zarka's "Earning Passage"; Jamanra
  at the gates opens "Dispelling the Sandstorm"; the Flame Ruby leaves on hand-over; caravan stop 3 accepted with "Use
  the Horn" after; Oswald hidden before his introduction; no "Find a Relic Altar" on boarding; Doryani's dialogue opens
  Alva's.
- Wave 104 (`Game_POE2_COMBAT_RULES=1`): what a missed attack and an evaded hit should send; the panel's resistances
  with the act penalty; ES recharging 4 s after damage; monster ailment durations; Dexterity's +8 accuracy.
- Wave 105 (`Game_POE2_ENDGAME=1`): `/atlas hub` loads the hub; what the hub's device or waypoint and the World panel's
  endgame town button send; capture the S→C Atlas state and the activate message; `/atlas run N` with a waystone,
  completion by a boss or the rares, `/atlas enter`, the rescue to the hub.
- Wave 106 (`Game_POE2_BENCHES=1`): the bench and its helpers with no error; with `CraftingBenchToolsUsed` the tools
  drawn and the bench targetable (else the league set or bit); `0098 00 47`, the window and the hammer cursor; `007A`
  salvaging an armour into Scraps and a Shard; `0371 00 47` on close (framed, read as code `0x36e`), with no "not
  framed" line after either; the Reforging Bench's `0x98` kind `0x3e` and its confirm message. With
  `Game_POE2_QUEST_OBJECTS=1` too: the Blacksmith's Chest's tools handed to Renly light the bench on the next entry.
- Wave 107 (`Game_POE2_PROGRESSION_RULES=1`): killed monsters stay dead on re-entry within 6 min, a fresh area after;
  the mana globe full after Resurrect (always); whether the client plays the level-up on the `0x2f9` alone.

## Rules and pitfalls

- **Line endings.** There is no `.gitattributes`. This machine's git has `core.autocrlf=true`, so the working
  tree is CRLF.
  - Most files are stored CRLF. The PoE2 C# files, `DirectionWalk.cs` and the walk-map scripts are stored LF.
  - `sed -i` silently converts a file to LF. Edit with a tool that keeps the file's endings, or renormalize with
    Python: `s.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')`.
- **Stage explicit paths, never `git add -A`.** It easily picks up a log or a local experiment.
- **No game data in git:** no keys, exes, walk maps, captures or harness logs.
  - Ignored: `data/` (except `data/schema/`), `Game*.exe`, `PathOfExile*.exe`, `*.log`, `logs/`, `*secret*`.
  - Other exes are not ignored. Check `git status` before each commit.
- **Commit messages:** conventional (`feat:`, `fix:`, `docs:`), one wave per commit, with no attribution trailers.
- **Address convention:** VAs at image base `0x140000000`. Frida scripts translate them to the live module base.
- **PoE2 differs from PoE1 where you might not expect it:**
  - the player walks on walk-map values ≥ 1 (PoE1 needs 2);
  - movement is a direction, not a target cell;
  - the walk-map request is skipped in town, so the capture asks the provider itself.

  Check against PORTING-POE2.md before copying PoE1 logic.
- **`git push` hung** on the upstream maintainer's machine; see "Repo/push convention" in PORTING-POE2.md. Ask
  before pushing anything.

## How the reverse engineering was done

This is the method used for waves 4–14, so the next wave does not start from zero:

1. **Static.**
   - Find the message class through its factory / vtable, then read its read/write functions.
   - Tools: `scripts/re/poe2/fn.py <va>` (whole function), `around.py <va>` (a call site), `callers.py <va>`
     (direct callers), `bytepat.py` (byte search).
   - PORTING-POE2.md lists the factory, dispatch switch and handler addresses for each mapped id.
2. **Dynamic.**
   - Frida with `scripts/re/frida/run.py`: hook the function, log its arguments, or call it with a
     `NativeFunction` (that is how the walk grid is read).
   - Guard each hook on the function's first bytes. A wrong address on a new build then refuses to run instead of
     crashing the client.
3. **Live.**
   - Put the new message into the Gateway (or the harness's scripted instance) and watch the client.
   - Record the result in a new wave section of PORTING-POE2.md, with addresses, layout and live result.
   - Add tests for every encoder and decoder in `tests/GameServer.Core.Tests`.

## Wave 27 follow-ups (NPCs, dialogue, quest flags, waypoints)

The findings are in PORTING-POE2.md, wave 27. Tested live on 2026-11-04: the server objects, the dialogue and its
talks, the empty buy window, the quest flags (sent, saved, reloaded, the option list following them), the waypoint
activation on approach, the World panel's pins and the travel both ways, the arrival by the gate and by the waypoint.

**Still to see live:**
- A flag that changes an NPC's state (`Use Ring` needs the ring; none is reachable yet): the object is removed and
  created again. Watch for a client complaint on the re-creation of an NPC.
- A Music option (ends the dialogue; its interlude is the client's `Script2`).

**Left out (wave 27 scope):**
- The shop sells (wave 39, not tried live): BuyItems opens the buy window on our stock and a buy pays gold; selling is not done (Next steps 7). A QuestReward option hands over its offer's item when that is a single direct quest item (wave 50: Una's Book of Specialisation); any other offer opens the reward window `0xa8` (wave 102, the default since 2026-12-01; Agents/docs/poe2-quests.md); SellItems options do nothing; Music options end the dialogue.
- A click on the stash or the guild stash does nothing (`IsUsable` is NPCs and the waypoint only). The healing
  well is usable since the healing well fix (PORTING-POE2.md, "The healing well"). RenlyIntro is served with its (empty) ControlZone; wave 97 hides it and shows the forge Renly after Met-Renly.
- The Script's delays are ignored; `ForceInteractWithNPC`, `EnableWaypoint` and `AreaTransitionTo` run since wave 97,
  `IdentifyItems()` since 2026-12-01 (its IdentifyAll sound is not sent). What each category does, per NPC:
  [poe2-npcs.md](Agents/docs/poe2-npcs.md).

**Known issues:**
- `TalkReach` 6 is a guess (NPC.ot `object_size` 5 + 1). The approach is a straight line, so it can stop on a wall.
- The dialogue state (`_talkingTo`) is not cleared when the player walks away. What the client sends then is not
  checked.
- Every click on the waypoint resends `0x98`.
- Travel with Ctrl (PoE1's instance chooser) travels like a plain click.

**RE notes for what is left:**
- The world handler `0x1421343c0` has special cases `0xa3`, `0x181`, `0x1f2`, `0x1f3`, `0x1fd`, `0x1fe`, `0x2ba`,
  `0x2f7`–`0x302`. Its component table covers `0x1af`–`0x2a6`.
- The Player component (vtable `+0xc0`) takes `0x1ae`–`0x1b2`, `0x26f`, `0x270`.
- Object messages read their header with `0x141f4b800` (u32 id `+0x10`, u32 `+0x14`, u8 `+0x18`, u16 `+0x1a`).
  Its direct callers are the object-message readers.
- `NPCDialogueWindow` is named at `0x1405f3050`. `0x1405f1280` builds a conversation and logs "0-step empty
  conversation".
- `scripts/re/poe2/dat.py NPCTalk` / `NPCTalkCategory` / `NPCs` / `QuestFlags` / `WorldAreas` read the dialogue and
  quest data. PoE2 categories: 3 Gossip, 6 Quests, 7 QuestReward, 12 BuyItems, 13 SellItems, 21 Music.
- `scripts/re/poe2/msg_sigs.py` and `world_sigs.py` list every S→C reader's field signature: that is how `0x5a`
  (u8, u32, 22 bytes) was found. C→S writers start with `movzx ecx, word ptr [rcx+8]; call htons` and write with
  `0x142197fb0` (raw) / `0x141cfc050` (u32); their classes are built by `0x14211fa00` callers that store the id.
- `Game_POE2_TRACE=1` on the Gateway logs every C→S chunk and S→C id.

## Wave 28 follow-ups (the passive skill tree)

The findings are in PORTING-POE2.md, wave 28. Tested live on 2026-11-04: allocation of normal and attribute nodes,
Apply, the saved tree on re-entry, the character sheet, the gold shown in the inventory.

**Open: the refund click.** A click on an allocated node does nothing in the client although the gold (500) is
there; the model's can-unallocate and the cost function are never called (Frida, `poe2-trace-refund.js`), so the
screen itself declines first. Next: find the screen's node click handler (hook the model's allocate `0x141e9cc00`
on a click on a free node and read the caller; the vtable at `0x1434dcf90`–`0x1434dcfb0` holds allocate,
unallocate, validate, can-unallocate, node cost), then what it checks for an allocated node (a tree mode, the `0x3a`
flag set, the `+0xaa` field). The server side (`0x3e` / `0x48`, the cost, `0x2db` again) is in place and unit-tested.

**Left out (wave 28 scope):**
- Quest passive points are granted from the character's quest flags (QuestStaticRewards columns `_1` / `_7`, in
  `quests.json` `passiveRewards`; PORTING-POE2.md, wave 28), and the rows' stats go into the sheet. The flags are
  set by using the quest items (wave 50: a right-click, C→S `0x70` from the main inventory, consumes the item and sets
  its QuestItems flag); only Una's Book of Specialisation can be obtained so far (her QuestReward option, reached with
  `Game_POE2_QUEST_FLAGS=UnaLuteQuestDeliveredLute`). Check live with wave 50's list: "Skill Points" goes up by 2 and
  "Weapon Set" shows 2.
- Wave 101 settled what wave 28 left: `+0xaa` is the ascendancy points (PoE2 has no refund points), `0x3c` byte 5 is
  the weapon set and byte 8 an override node, `0x46` / `0x47` and wire `0x364` / `0x365` come from other tree screens;
  weapon set nodes and ascendancies are behind its switches. Left: jewel sockets (the override path), keystones, which
  screen sends the other trees' messages.
- Gold: wave 29 drops it and saves it (untested live); `Game_POE2_GOLD` only seeds a character without any.

## Wave 47 follow-ups (the camp stash)

The findings are in PORTING-POE2.md, wave 47. Nothing tested live; its "To check live" lists the steps. Built: the
four tabs in `0x23` (sent loaded), their inventories (`0xdf` row 26, ids 0x800–0x803) filled on entering, the click
on the Stash object (`0x98` kind 1), moves in and out with the grid's moves, and the stash saved per account with the
inventory in one `set_items`. Open: PoE1's S→C tab loaded (`0xc8`) is not found on this build, so a C→S `0xe7` tab
request gets no answer; Ctrl + click into and out of a tab; the guild stash (`0x98` kind 2: wave 60); tab settings
(rename, colour, affinities), more tab types, a second character of the account online at the same time (the last
save wins).

## Wave 56 follow-ups (the microtransaction shop)

The findings are in PORTING-POE2.md, wave 56. The balance, `/points` and a purchase were seen live; its "To check live"
lists the remaining steps. Built: the
balance (`0x14a`, the points a u32 at local player `+0x42f0`), the owned lists, purchases of single cosmetics paid from
the account's points, `/points [set] <amount>` in the chat box, the points and owned items saved per account
(`Account.Poe2ShopPoints`, `Poe2Microtransactions`; Auth's "set_shop", returned by "resolve"). **Adding points:** open
the chat box (Enter), type `/points 1000` and press Enter; `/points set 0` resets, `/points` shows the balance; the most
is 4 294 967 295. Equipping: `0x22c` → `0x226` (the worn table), saved per character (`Character.Poe2Cosmetics`,
"set_cosmetics"). `Game_POE2_MTX_LISTS=0` turns the owned lists and the worn table off. Open: the pet object and the
model's cosmetic references are wave 94 (behind `Game_POE2_MTX_DRAW=1`, untested live), bundles with slot or box parts (`IPoe2ShopPartGrants`; tab parts are granted since 2026-12-01), mystery box
prize weights (none in the data: every prize weighs 1), guild points, the
payment packages flow (`0x15b` / `0x15c`, `0x145`, `0x156`, `0x150`: Steam's checkout), whether the purchase error codes
need the BackendErrors row + 1 as in PoE1. Two characters of one account online at once: the last save wins, as for the
stash.

## Wave 60 follow-ups (guilds)

The findings are in PORTING-POE2.md, wave 60. Nothing tested live, and **off by default**: the Gateway turns guilds on
with `Game_POE2_GUILDS=1` (the guild message on entering, `0x168`, is unverified). Built: the guild messages (S→C
`0x166`–`0x16c`, C→S `0x160` create, `0x16e` rename, `0x16d` status message, `0x165` leave), one guild per account with
the account as leader, `/myguild` in the chat box (`create <name> [TAG]`, `tag`, `motd`, `rename`, `leave`,
`points [set] <amount>`), the camp's GuildStash object opening the guild stash (`0x98` kind 2, tabs in inventory
manager 2, ids 0x900 + tab, listed with `0x14e` kind 1), guild points and the shop's guild purchases (Premium Guild
Stash Tab, guild cosmetics) through `IGuildPoints`, all saved per account (`Account.Poe2Guild`, `Poe2GuildStash`;
Auth's "set_guild", the guild stash with the inventory in "set_items"). Open: the leader's member type (2 is a guess;
`Game_POE2_GUILD_LEADER_TYPE` overrides it), where the tag over the character comes from, the guild's points in the
shop's `0x14a` (a hook for the shop code: `IGuildPoints.GuildPoints`), the guild's owned list (`0x227` list 3), the
donation of account points to the guild, invites (`0x161`, `0x162` / `0x163`) and `0x16f`.

## Wave 33 follow-ups (equipment drops)

The findings are in PORTING-POE2.md, wave 33. Nothing tested live. Next, in order: **equipping** (moves into the
equipment inventories: the model's Inventories component update, the weapon records `0x324`, the main hand's stats
and the weapon's attack again, PoE1's `Program.Equipment.cs` is the template); **mods** (fix `dat.py` on PoE2's
`Mods.datc64`, then magic and rare rolls with the PoE2 `Mods` component writer, checked live on one item first;
wave 39 did the data and magic items through Transmutation and Augmentation, wave 42 implicits and magic and rare
drops with the Words name; Regal / Exalted are next);
attribute and level requirements; the drop table itself (PoE2's rarity and class weights).

## Wave 32 follow-ups (flasks)

The findings are in PORTING-POE2.md, wave 32. Nothing tested live. Next: the live check of `0x70` and of the flask
item's data; mana costs of skills (the server keeps a mana value now); the flask's own stats (charges per kill,
recovery rate) from its mods are wave 95, the flask bar's cells wave 92 (both untested live).

## Wave 31 follow-ups (inventory moves)

The findings are in PORTING-POE2.md, wave 31. Nothing tested live. Next: confirm `0x39` / `0x38` and their field
order in the trace; then (equipment moves are wave 39) the flasks (wave 32) and out of the skill slots (a skill removal: the
Actor list only adds, so the player object may have to be created again). Dropping an item on the ground is C→S `0x2b`
(wave 108). The stash is wave 47.

## Wave 30 follow-ups (skill gems)

The findings are in PORTING-POE2.md, wave 30 and its follow-up. The cut (`0x5f` sends the gem's HASH32), the skill
gem item (16-byte SkillGem data) and the Actor update work live. Next: see Rolling Slam's two slams land (the
`0x1cf` on the zombies), then the skill's own damage stats, the starting gem and flasks together on entering
(`Game_POE2_GEMS`, `Game_POE2_FLASKS`, both on by default); support gems and the skills' mana cost are built
statically (wave 46: two support sockets per skill gem, the socket panel's `0x38` / `0x39`, the record's supports
list, `mana_cost` in the skill's stats) and wait for the live checks listed there; then spirit gems, gem levels above
1 (uncut tiers, `0x72`-like level-up messages are not mapped), the gem window's requirements (attributes, level),
Jeweller's Orbs (more sockets), the supports' compatibility rules (AllowedActiveSkillTypes; the client is trusted).

## Next steps

In rough order. Each is a wave of its own.

1. **The rest of the character** (waves 16–17 did the name, class, level, life, mana and attributes):
   - why the HUD's mana starts near 32 whatever pool is sent (perhaps the second mana pool at `+0x330`);
   - the accuracy and spirit stat keys; items;
   - items: equipment moves, the model's Inventories update, the hands, skills and defences, and saved equipment are
     wave 39 (untested live; see its "To check live"). Weapon set II and the swap are wave 48 (untested live). Open: dual wielding, the
     server's check of attribute and level requirements on equipping (wave 70 has the values,
     `Poe2ItemProperties.MeetsRequirements`; the client checks them itself), a bow's quiver look. The character screen's preview is mapped and encoded (wave 18,
     `CharacterPreviewPoe2`, `LoginServerSession.Poe2Preview`) but Auth does not fill it from the saved equipment yet;
   - the act and premade start states (CharacterStartStates rows 12 on);
   - optionally, the Gateway's fallback for unknown tickets (`ResolvePoe2Ticket`), once the harness is retired.
2. **Exit to Character Selection.** Wave 87 closes the connection on C→S `0x173`; check live whether the client
   returns to the character list or to the login screen.
3. **Client messages.** Every id of the live logs is framed (wave 87). Left: save the stash tab order (`0xec`), read
   the leave report (`0x355`), which tree screen sends the alternative Choose / Confirm (wire `0x364` / `0x365`, their
   layout decoded in wave 101), the caravan's answer to `0x143` (wave 90), the Atlas panel's messages (wave 105), the death panel's other resurrect options (`0x6c`'s route byte,
   `0x6d`'s flags; wave 107), the reward window's pick (`0xa9` or `0xad`, wave 102).
4. **Walk estimate accuracy** (measure with `position_drift.py`, step 8 of the live test).
   - Map the client's collision / slide code; slanted walls still put the estimate up to ~20 cells off.
   - Make server objects (NPCs, stash) and monster bodies block the walk (`Character.ot`: `blocking = true`,
     `base_pushiness = 30`); a fight's walk into a pack is the largest walking drift left (31 cells, PORTING-POE2.md
     "The player's from-cell").
   - The NPC and chest approaches: the client's reach for a target without WorldItem is its Positioned `+0x1f8` + 13
     (`0x14198e202`-`0x14198e210`) or the InteractionAction override; `+0x1f8` is not mapped (TalkReach 6 is ours).
   - Retest in game the latest `DirectionWalk` fixes (the diagonal corner rule, the non-finite distance guard).
     They are covered by unit tests only.
5. **More areas.** Wave 19 did the town and Clearfell; wave 65 generates the Act 1 areas the levelgen port lays out
   (all 17 Act 1 areas since wave 79's turned `.dgr` graphs; G1_town, G1_2, G1_3, G1_4 checked against captures),
   exits included (the graphs' entranceK). Next:
   - traces of the dungeons generated unchecked (G1_6, G1_7, G1_8, G1_9, G1_11, G1_12, G1_13_2, G1_10; wave 79 lists
     what each would verify); Ogham Manor's in-area stairs are wave 86 (its boss elevator is left out);
   - past Act 1 (waves 88, 90, 91, 99, 100): seed-1 traces of a few areas per act; the later areas that still do not
     generate (G4_3_2's ledge tile, P3_6's heights) and the TerrainPlugins hooks (ShipPlugin's G4_ship sub-area,
     PairedRoomLayout); Act 4's boat; the live check of the later NPCs (`Game_POE2_LATER_OBJECTS`) and of the caravan's
     ramps; the later varieties' skill and emerge tables; then `Game_POE2_LATER_ACTS` on by default;
   - the endgame (wave 105): the client's Atlas panel and its S→C state, packs for the maps, waystone mods;
   - capture the generated areas once (`poe2_walkmap.py --follow` running) and check them with `lg.ps1 poe2 level 1`.

   Also open: the exit click, the town gates not drawn. (The "C→S `0x362`" was the leave message's report, wave 87.)
6. **Combat** (waves 21–24 did the skills, the attack, hits, monster death, monster AI, the player's death and
   experience, waves 25–26 drops and the starting weapon): monster pathing (the chase glides through walls; wave 85's crowd
   routing waits for a live measure), the live checks of the stun bar (wave 92), the player's ailments (wave 92) and
   the monster skill sets (wave 96); boss ailments per move (wave 92 uses the variety's types); attack damage split by
   type (freeze and electrocute from attacks), pin, the player's poise bytes; Monster Power per variety (wave 95); wave
   104's rules live, then the passives' and items' added and more damage, conversion, spell and monster crits.
   Then items, gems and quests. PoE1's
   Gateway is the template; re-verify every id against PoE2.
7. **The shop, selling** (wave 39 did the stock and buying, wave 44 the sale, statically on build 26744644): check
   wave 39's list live first (`0xaf` with tabs, the PoE2 price, C→S `0xa9` / `0xad`), then wave 44's (the sale `0xd9`
   beside the buy window, C→S `0xd3` / `0xd4` / `0xd7` / `0xd2`), then wave 71's stock per vendor, the gamble and the
   disenchant's shards; the reward window `0xa8` and its pick (on by default since 2026-12-01).

## Wave index

| Wave | Content | Commit |
|---|---|---|
| 0–2 | Recon, live handshake capture | upstream (`a3da89a` and earlier) |
| — | Client static private key at SPKI+0x350 | `75ec7da` |
| 3 | Patched client accepts the local handshake | `d46d2d1` |
| 4 | Login dialect: `0x04`, `0x05`, `0x18` | `af50ce8` |
| 5 | Character list `0x15`, Play `0x0e` | `24bac9d` |
| 6 | `0x10`, `0x16`, instance assignment `0x14` | `73d8229` |
| 7 | Instance opening | `a7d5a91` |
| 8 | Dispatcher, encryption switch, area message | `ae4526e` |
| 9 | Local player, enter area, create object | `8512ad9` |
| 10 | Player entity, inventories, HUD | `6bcbdb5` |
| 11 | Lockstep server frames, world drawn | `9716c3a` |
| 12 | Direction movement `0x63` / `0x64` | `a127b4d` |
| 13 | Gateway serves the PoE2 client | `f4bdbf4` |
| 14 | Walkability, walls-aware walk estimate | `2ab0c47` |
| — | This handoff and its tools | `4c82166` |
| 15 | Auth logs the PoE2 Steam client in | `8fc43e3` |
| 16 | Character creation, several characters, the saved character in game | `414e331` |
| 17 | The class's life, mana and attributes | `d8e0479` |
| 18 | The character screen's preview blob | `d43585c` |
| 19 | Exits, change of area, Clearfell | `2ccb9c0` |
| 20 | Monsters, the wake zone, pause | `81e63c0` |
| 21 | Skills, the skill bar, a targeted attack | `a23df43` |
| 22 | Hits and monster death | `0c7e0c5` |
| 23 | Monster AI, the player's death | `c4d6390` |
| 24 | Experience | `d078b42` |
| 25 | Monster drops, the pickup | `199bdc1` |
| 26 | The starting weapon | `13f1f9a` |
| 27 | NPCs, dialogue, quest flags, waypoints | `910c0b3` (first half), `6cc9bd7`, `354eddb` |
| 26 (follow-up) | The weapon's own attack usable | `8e206dd` |
| 28 | The passive skill tree | `a141524` |
| 29 | Experience and gold saved, gold piles (untested live) | `0c6155e` |
| 30 | Skill gems; the cut and the skill live, its hits at the ground written | `140eb42`, `7c7701f`, the two commits after `32a302c` |
| 31 | Inventory moves, saved inventory (untested live) | `f0fdf2f` |
| 32 | Flasks (untested live) | `957a5fa` |
| 33 | Equipment drops, white (untested live) | `32a302c` |
| 34 | The 0.5.5f client's key layout | `a911858` |
| 35 | 0.5.5f live: login `0x14`, the data; stops at the first `0x2f7` | `be2aecb` |
| 36 | 0.5.5f in game: instance ids +3 from `0x2f1` (`Poe2WireIds`), `0x29` | the commit after `be2aecb` |
| 37 | The 2026-11-13 client (Steam build 26744644): layout detection, the build fingerprint, `patch` verifies | `39cca9f` |
| 38 | Items survive a bad move; one bad message no longer ends the session | `31e8562` |
| 39 | Item mods, Orbs of Transmutation and Augmentation (untested live) | `29329c1` |
| 40 | Equipping: equipment moves, the model, hands, skills, defences, saved equipment (untested live) | `29329c1` |
| 41 | The camp vendors' stock and buying for gold (`0xaf`, `0xa9`) | `29329c1` |
| 42 | Implicit mods, magic and rare drops (unidentified since 2026-11-29), the worn mods in the sheet | `29329c1` |
| 43 | Sprinting: Space after a dodge roll, `is_sprinting` and +50 % speed (live) | `29329c1` |
| 45 | Ranged monsters: the Vile Imp's sling, its shot dodgeable (untested live) | `29329c1` |
| 46 | Support gems in the sockets (`0x38` / `0x39`), the skills' mana cost; the follow-up: what supports do | `29329c1` |
| 47 | The camp stash: tabs, moves, saved per account (live) | `29329c1` |
| 49 | Magic and rare monsters: ObjectMagicProperties, affixes, rare names (untested live) | `29329c1` |
| 52 | Ctrl + click: quick sell `0xad`, quick stash moves `0x101` / `0x102` / `0x106` (sell live) | `29329c1` |
| 53 | Stash folders: C→S `0xf1`, S→C `0x14e`, folder records, saved per account (live) | `29329c1` |
| 51 | Minions: monsters fight the Bone Crawlers, their level, life, limit and time from the Unearth gem, event-driven engagement (untested live) | `29329c1` |
| 64 | Minion skills beyond Unearth (Raise Zombie, the Skeletal gems, Infernal Hound, Raging Spirits), offerings, Detonate Dead, curses and marks, Spirit and persistent skills, heralds, warcries (untested live) | `29329c1` |
| 50 | Quest reward items: Una's Book of Specialisation given and used (`0x70`), its points granted (untested live) | `29329c1` |
| 44 | Selling to the camp vendors: the NPC sale `0xd9` / `0xda`, C→S `0xd2`–`0xd8` (untested live) | `29329c1` |
| 48 | Weapon set II and the weapon swap: C→S `0xfe`, S→C `0x1d5` / `0xff`, the saved set (untested live) | `29329c1` |
| 56 | The microtransaction shop: balance `0x14a`, purchases `0x140` / `0x141`, owned lists `0x227` / `0x229` / `0x228`, `/points`, equipping `0x22c` → `0x226`, saved per account and character (partly live) | `29329c1` |
| 57 | Stash tabs bought in the shop, renamed and recoloured; since 2026-12-01 every tab type (ShopItemToStashId), the nine slotted tabs' slots and the special tabs' affinities from `stash-layouts.json`, tab bundles; 2026-12-03 the slot columns checked against the client, the Merchant's tabs in the trade list (`0x23`'s second list, `0x14e` kind 2; the async trade stash `0x98` kind 0x49, `/merchant`) (untested live) | `29329c1`, this branch |
| — | Special stash tabs: the Map tab's 16 × 6 and the Unique tab's per-category sub-stashes (tab records with flag 0x20 and a u64 key, inventories with the key, S→C `0xe8`), Ctrl + click into and out of them; slot stacks to CurrencyTab_StackSize, C→S `0x99`'s count, one-stack withdrawals; `Game_POE2_STASH_SUBSTASHES`, `Game_POE2_TAB_STACKS` (untested live; PORTING-POE2.md "Special stash tabs") | this branch |
| 58 | Mystery boxes: bought, kept unopened, opened with the reveal `0x23a` → `0x242` (untested live) | `29329c1` |
| 59 | Account services: Extra Character Slots, the character rename at character select (untested live) | `29329c1` |
| 60 | Guilds: create / rename / leave (`0x160`–`0x16e`, `0x168`), the guild stash (`0x98` kind 2, manager 2), guild points for guild purchases, saved per account; off unless `Game_POE2_GUILDS=1` (untested live) | `29329c1` |
| 61 | The skill engine: a behaviour per skill (registry), costs, cooldowns, area / projectile / damage-over-time helpers, buffs `0x1eb` / `0x1ec` (untested live) | `29329c1` |
| 62 | The player's spells (56 registered), elemental ailments: chill, freeze, shock, ignite (untested live) | `29329c1` |
| 63 | Attack skills from their gems' data: strikes, slams, projectiles, leaps, charges, crossbow ammo, stun (untested live) | `29329c1` |
| 65 | The Gateway generates the Act 1 levels itself (walk grid, objects, exits from the graphs' entranceK), captures win by default, the start-up self-check (untested live) | `29329c1` |
| 66 | Magic, rare and unique monsters by each area's WorldAreas numbers (least magic packs and rares, per-pack chances, affix counts), unique bosses, pack rows with leaders and additional members (untested live) | `29329c1` |
| 67 | Drops from the game data where it has them (Poe2Drops: DropLevel gates, uncut gem tiers, the monster rarity's quantity / rarity, Rarity.datc64's mod counts; the rest our estimates), one roll for kills and chests (untested live) | `29329c1` |
| 68 | Chests and breakables (off unless `Game_POE2_CHESTS=1`; partly live) | `29329c1` |
| 69 | The modifier pools 1:1: domains (equipment, flasks / charms, jewels), poe2db's weights per tag, the tags a mod adds, desecrated / corrupted / essence pools, tiers, jewel and flask affix limits, the roll API (untested live) | `29329c1` |
| 70 | Item bases and uniques: every class in item-types.json (runes, soul cores, jewels, waystones, tablets, relics), base properties (requirements, block, Spirit, rune sockets), local mods and quality in weapon damage and defences, sceptres' Spirit in the pool, sceptres / belts / runes sendable, 432 uniques (`uniques.json`, `Poe2Uniques`) created, saved and worn (untested live) | `29329c1` |
| 71 | Where items come from: Act 1 boss quest items, runes / soul cores / jewels / waystones by DropLevel, the unique pool hook, the vendors' stock per NPCShop (Renly, Una, Finn's gamble) at the client's prices, the disenchant's shards (untested live) | `29329c1` |
| 72 | Crafting: every orb and its Greater / Perfect tier, quality currencies, Artificer's and Jeweller's Orbs, Vaal, Chance, Fracturing, Mirror, essences, runes into augment sockets, omens; crafted state saved (untested live) | `29329c1` |
| 75 | The boss framework: bosses.json, boss varieties, placement at `mapboss`, scripts per variety with phases, weighted moves, telegraphed hits, dormant adds, the big life bar, kill flags, resets; off unless `Game_POE2_BOSSES=1` (untested live) | `29329c1` |
| 76 | The Act 1 bosses on the boss framework (17 scripts: Beira, the Devourer, the Miller, Geonor and the rest; phases from guides, untested live) | `29329c1` |
| 77 | The Act 2 and Act 3 bosses on the boss framework (25 scripts, data-driven; their areas are not served yet) | `29329c1` |
| 78 | The bosses from Act 4 on (interludes, trials, maps, pinnacles: 371 varieties from the data; the monster spell damage formula) | `29329c1` |
| 79 | The PoE2 `.dgr` dungeon layout: turned graphs and subgraphs; all 17 Act 1 areas generate, G1_3 matches its trace | `29329c1` |
| 80 | Emerge monsters rise near the player: the Emerge basic action (`0x1c8` skill `0x0101`), the Transitionable step `0x2f9`, aggro sounds (untested live) | `03c8a52` |
| 81 | Ground effects: the GroundEffect component decoded, grounds from spells and boss skills; off unless `Game_POE2_GROUND_EFFECTS=1`, the object behind `Game_POE2_GROUND_OBJECTS=1` (untested live) | `3174845`, `0bf750c` |
| 82 | Light and heavy stun from the game data, the actor animation `0x1fc`, player stun behind `Game_POE2_STUN=1` (untested live) | `8548502` |
| 83 | Skill cooldowns and stored uses on the bar and on the server, charges consumed by skills (untested live) | `c7fb5d3` |
| 84 | Held skills: continuations, object and absolute re-aims, key release, the repeat rate (untested live) | `1e1b612`, `34b9a31`, `e35b5db` |
| 85 | Monster position sync: bodies, crowd routing, drift bound, resync, body reach; all off by default (untested live) | `693ad9c`, `96b182a` |
| 86 | The current checkpoint `0x6b` (off unless `Game_POE2_CHECKPOINT_CURRENT=1`), travel on the area map (`0x355`, `0x98` kind `0x2a`, `0x356`), Resurrect at it, the checkpoints' footprint, Ogham Manor's in-area stairs (untested live) | `135d0cd`, `0054be1` |
| 87 | The client messages of the live logs named and framed; error reports, Exit to Character Selection, the sprint option, flasks refilled in town (untested live) | `c5cd689`, `e35b5db` |
| 88 | The level generator past Act 1: the census of 436 areas (299 generate), PoE2 `.tdt` base tiles, hull keys, overlay comments, exits by entrance sets | `77bae48` |
| 89 | Boss moves audited against the game data, the stance and emerge basic actions (`Game_POE2_BOSS_BASIC_ACTIONS=1`), one boss damage scale (untested live) | `2e205fa` |
| 90 | Acts 2–4 and the interludes served behind `Game_POE2_LATER_ACTS=1`: WorldAreas, exits by entrance sets and points, the Act 2 caravan (`0x143`), town connection travel, the rescue from areas that do not generate (untested live) | `71c5e8c` |
| 91 | The level generator's league feature rolls, `MatchAllTileKeys` and `required=`, the pool's tile store: the census 299 → 411 of 436 | `f7e64f8` |
| 92 | The stun bar's build-up bytes in `0x1cd`, freeze and electrocute (`Game_POE2_STUN_BAR=1`), typed monster hits and the player's ailments (`Game_POE2_PLAYER_AILMENTS=1`), the flask bar as a move target (untested live) | `2482b97`, `d279770` |
| 93 | Protocol audit: every S→C builder against its reader, the tree's alternative ids moved to `0x361` / `0x362`, the "Buffer Underflow" explained | `7542a11` |
| 94 | Worn cosmetics drawn: skins, weapon effects, attachments, pets, stats, the character screen (`Game_POE2_MTX_DRAW=1`, untested live) | `bf9ef28` |
| 95 | Flasks to the data's rules, charms (`Game_POE2_CHARMS=1`), the flask buff (`Game_POE2_FLASK_BUFF=1`), charge sources (untested live) | `87c9292` |
| 96 | Regular monsters with their whole skill set and AI hints (`Game_POE2_MONSTER_SKILLS=1`, untested live) | `2127462` |
| 97 | The Act 1 quest audit: Renly at the forge, met flags, tiered gem rewards with gold, quest items handed over, the act end (`Game_POE2_QUEST_TRAVEL=1`) (untested live) | `c39dea2` |
| 98 | Magic and rare monster mods: resistances, hexproof, curse / slow / stun shares; auras, grounds, trails and the glow behind `Game_POE2_MONSTER_MODS=1` (untested live) | `dbea002` |
| 99 | The later acts populated behind `Game_POE2_LATER_ACTS=1`: the towns' NPCs and vendors (`server-objects-later.json`, `Game_POE2_LATER_OBJECTS`, default `live`), shops by NPCShop row, the later varieties and packs, the caravan's 26 exits mapped to its connections (untested live) | `2ba1b94`, `f62e13f`, `398e7ed` |
| 100 | The level generator's stops: edge groups of several priorities, quoted FileGroups, the EndgameMaps check, generator +0xb; TerrainPlugins decoded; the census 411 → 417 of 436 | `75591bd` |
| 101 | The passive tree's rules: weapon set nodes, the client's point counts and connections (`Game_POE2_PASSIVE_RULES=1`), the ascendancy `0x41` and `/ascendancy` (`Game_POE2_ASCENDANCY=1`), the passives' damage (`Game_POE2_PASSIVE_DAMAGE=1`), `passive-tree.json` (untested live) | `71b16e6` |
| 102 | Act 1's missing quest pieces: the quest objects, quest chests and the memorial gate's trigger (`Game_POE2_QUEST_OBJECTS=1`, `quest-objects.json`), the reward window `0xa8` (`Game_POE2_REWARD_WINDOW=1`), SendOpenScreen (`Game_POE2_OPEN_SCREENS=1`), quest kills without bosses (`Game_POE2_QUEST_KILLS=1`); merged with wave 106's bench (untested live) | `e75f319`, `6a1038b` |
| 103 | The Act 2 and Act 3 quest audit: boss seen and kill flags, quest item drops and hand-overs, held-before flags, forced dialogues, transitions, the caravan stops' flags set by the travel (untested live) | `ca4e705` |
| 104 | Combat rules: accuracy, crits, armour, evasion, block, resistances with act penalties, penetration, regeneration, leech over time (`Game_POE2_COMBAT_RULES=1`); the 4 s ES recharge delay (untested live) | `1d24de9` |
| 105 | The endgame: The Ziggurat Refuge, a server-side Atlas, waystone runs, 6 portals, map completion, `/atlas` (`Game_POE2_ENDGAME=1`); the Atlas panel's C→S decoded (untested live) | `82a4df5` |
| 106 | The camp's Salvage Bench: objects, league quest flags, the window `0x98` kind `0x47`, salvaging `0x7a`, Renly's tools hand-in (`Game_POE2_BENCHES=1`); the Reforging Bench decoded in part (untested live). `0x7a` and the close (code `0x36e`, wire `0x371`) framed at wave 102's merge | `7f9c389`, `6a1038b` |
| 107 | Progression rules checked 1:1; the endgame death penalty, the level 95+ penalty, the instance monster memory (`Game_POE2_PROGRESSION_RULES=1`); Resurrect sends the mana (untested live) | `cd462ef` |
| 108 | Dropping the cursor item (`0x2b`) and `/destroy` (`0x17`); the 2026-11-30 "not framed" sweep: the leave report (`0x355`) and the shop's event log (`0x35f`) framed; `cs_sigs.py` reads the writer from vtable slot 1; a catalogue test for every framed id (untested live) | this branch |
| 109 | The vendor economy: Merchant's tab listings (C→S `0x1bb` / `0x1bc`, the note in Base flag bit 4), the local buyer and the sold notification / Sales History (S→C `0x2e1`, `Game_POE2_MERCHANT_SALES`), uniques' UniqueGoldPrices value, the Currency Exchange's protocol decoded (not built) (untested live) | this branch |

- The healing well fills life, mana and the flask bar on a click (PORTING-POE2.md, "The healing well"); its glow
  (the client-only "active" state) is not driven by the server. Check live: the walk up, the `0xde` per flask, no
  client complaint; and that the camp no longer refills by itself (`Game_POE2_TOWN_REFILL=1` brings that back).
