# PoE2 handoff

Start with the [current 1.0 guide](Agents/docs/poe2-1.0.md), [status](Agents/Status.md) and [feature roadmap](Agents/Roadmap.md). For a contributor assignment use the [queue guide](Agents/roadmap/START.md).

## Historical PoE2 switches

The tables and check ideas below describe earlier PoE2 builds. Verify the default in the current source before using any optional feature. For the historical installation record see the [former handoff](https://github.com/Ehco/LocalExile2/blob/965c2b49796275cbb06e1e192415cb5a9aea9ae3/HANDOFF-POE2.md).

## Switches of waves 80–107

Environment variables of the Gateway. The defaults are the merged code's.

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
| `Game_POE2_ALL_STASH_TABS` | off | `1` gives an account that enters one tab of each of the 14 special types it has none of (saved as if bought, points untouched); a list of names (`Currency,Essence`) only those | Fragment, Breach and Relic pages |
| `Game_POE2_CHARMS` | off | `1` lets charms trigger (kill charges for charms come either way) | 95 |
| `Game_POE2_FLASK_BUFF` | off | `1` also sends the `flask_effect_life` / `flask_effect_mana` buff on a flask use | 95 |
| `Game_POE2_TOWN_REFILL` | off | `1` keeps life, mana, energy shield and the flasks full in a town every tick (the behaviour before the healing well); off, the well does it (ClientStrings 7528, 888, 889) | healing well |
| `Game_POE2_CONTAGION_DEBUFF` | off | `1` sends Contagion's debuff (`0x1eb` row 499) with the 8 implementation values its client object reads; off, no buff whose implementation reads that list is sent (the empty list crashed the client) | Contagion crash, Buff list lengths on 1.0 |
| `Game_POE2_MONSTER_SKILLS` | off | `1` gives regular monsters their whole skill set and the skill AI | 96 |
| `Game_POE2_MONSTER_DEATH_ACTIONS` | off | `1` also sends a dead monster's `0x1c8` with its death skill | 96 |
| `Game_POE2_QUEST_TRAVEL` | off | `1` lets the Hooded One's "Travel East" travel to G2_1 (served only with `Game_POE2_LATER_ACTS=1`) | 97 |
| `Game_POE2_MERCHANT_SALES` | on | `0` turns off the local buyer of the Merchant's tabs (listed items sell at their price on the next area entry; `/merchant sell` sells at once either way); listing works regardless | 109 |
| `Game_POE2_BARKS` | on | `0` turns off the server's NPC barks (S→C `0x1f2`: the Tree of Souls' Hooded One calls for help when the player comes within 50 cells; S→C `0x2e5`: a vendor's line after a sale and a buyback; Agents/docs/poe2-npcs.md "Barks") | barks |
| `Game_POE2_MONSTER_MODS` | off | `1` rolls the allied auras, grounds on death and trails, and sends the magic / rare glow and a rare's size | 98 |
| `Game_POE2_LATER_OBJECTS` | `live` | which later object types are sent (with `Game_POE2_LATER_ACTS=1`): `live` only the 71 of 161 whose blob layout an Act 1 type showed live, `all` every type that can be written, `0` none | 99 |
| `Game_POE2_PASSIVE_RULES` | off | `1` allocates weapon set nodes and checks the client's point counts and connections on allocation and refund; stats of a set not in use go out as 0 | 101 |
| `Game_POE2_ASCENDANCY` | off | `1` handles the ascendancy choice once it is earned (`0x40`, a change `0x41`) and `/ascendancy`, the class byte's ascendancy bits, the ascendancy points in `0x3a` and ascendancy nodes | 101 |
| `Game_POE2_PASSIVE_DAMAGE` | off | `1` adds the passives' increased damage to the player's hits | 101 |
| `Game_POE2_QUEST_OBJECTS` | off | `1` serves Act 1's quest objects (the obelisks, the rune stakes, the summon point and Una, Leitis; `quest-objects.json`), the Lute Box and the Blacksmith's Chest (even without `Game_POE2_CHESTS`), the memorial gate's trigger, and Renly's tools hand-in; the camp's bench stays `Game_POE2_BENCHES`'; with `Game_POE2_LATER_ACTS=1` also Act 2's "Ignite the Goddess" | 102 |
| `Game_POE2_REWARD_WINDOW` | on | the reward window (`0xa8`) for every offer that is not the direct hand-over of one quest item (2026-12-01; wave 102 had it off and only for several items); `0` gives the first item at once | 102 |
| `Game_POE2_OPEN_SCREENS` | off | `1` runs an NPC script's SendOpenScreen (`0x98`: the respec tree `0x41`, the currency exchange `0x44`) | 102 |
| `Game_POE2_QUEST_KILLS` | off | `1` (with `Game_POE2_BOSSES` off) sets an Act 1 boss's seen and kill flags and drops its quest item when the player reaches its spot | 102 |
| `Game_POE2_QUEST_BLOCKERS` | on | the quest blockers (the Grim Tangle's roots, the memorial gate, the Cemetery arena's exit gate; from `quest-objects.json`, so with `Game_POE2_QUEST_OBJECTS=1`) are sent and stop the walk estimate until their flag; one whose flag this server cannot set is left out; with `Game_POE2_LATER_ACTS=1` also the Act 2 caravan's side ramp, which the client blocks itself (held, never sent); `0` sends and holds none ([poe2-quests-act1-2.md](Agents/docs/poe2-quests-act1-2.md)) | 2026-12-04 |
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
| `Game_POE2_HINEKORAS_LOCK` | off | `1` lets Hinekora's Lock be used: the item then answers the client's preview (`0x2ce`) with what a currency will make of it; an item locked before stays locked either way | ITEM-08 |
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
  sets one, without the trial, the flag and the gold the window's own choice needs (no server message opens that
  window). Ascendancy points come from `Game_POE2_QUEST_FLAGS=AscendancyPoints1,AscendancyPoints2`; `CanRespecAscendancy`
  there allows a change.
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
  checkpoint opens it, a node picked sends wire `0x356`); Resurrect after a travel; Ogham Manor's stairs. In an endgame
  map, the boss's checkpoint: its minimap icon and "Travel to Boss Checkpoint" on the area map.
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
- Wave 93: a node applied on the Genesis Tree logs "passives: Genesis tree: ..."; no "not framed" line after it.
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
  caravan's door at the council ramp, with the connection's index; the side ramp (seen live on 1.0: up and closed before
  the Perennial King, down and open to the Hooded One after, closed again once G3_1 was visited).
- Wave 100: seed-1 traces of `G2_10_1 1` or `MapSeepage 1` (priorities), `P3_5 1` or `MapAlpineRidge 1` (FileGroups),
  `MapUberBoss_CopperCitadel 1` against `MapCrypt 1` (no shrine draw), `G4_1_1 1` (ShipPlugin's sub-area).
- Wave 101 (`Game_POE2_PASSIVE_RULES=1`): `0x3c` byte 5 on set I / II nodes, the node kept on its set, "Weapon Set"
  points, the sheet following a swap, a multi-node Apply not refused; with `Game_POE2_ASCENDANCY=1` and
  `AscendancyPoints1`, `/ascendancy Titan` and an ascendancy node; whether anything sends `0x41`.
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
  endgame town button send; what the Atlas panel shows without the server's blocks, and whether a node's Traverse
  arrives (the log's "Atlas panel: Location"); `/atlas run N` with a waystone,
  completion by a boss or the rares, `/atlas enter`, the rescue to the hub.
- Wave 106 (`Game_POE2_BENCHES=1`): the bench and its helpers with no error; with `CraftingBenchToolsUsed` the tools
  drawn and the bench targetable (else the league set or bit); `0098 00 47`, the window and the hammer cursor; `007A`
  salvaging an armour into Scraps and a Shard; `0371 00 47` on close (framed, read as code `0x36e`), with no "not
  framed" line after either; the Reforging Bench's `0x98` kind `0x3e` and its confirm message. With
  `Game_POE2_QUEST_OBJECTS=1` too: the Blacksmith's Chest's tools handed to Renly light the bench on the next entry.
- Wave 107 (`Game_POE2_PROGRESSION_RULES=1`): killed monsters stay dead on re-entry within 6 min, a fresh area after;
  the mana globe full after Resurrect (always); whether the client plays the level-up on the `0x2f9` alone.
