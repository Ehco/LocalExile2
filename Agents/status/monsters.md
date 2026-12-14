# Status: Monsters

Part of [Status](../Status.md); what to build next in this area is in
[roadmap/monsters.md](../roadmap/monsters.md).

## Works (verified with the real client)

- Monsters belong to the area instance: re-entering it finds the living ones where they were, with their damage, and
  the dead stay dead; a new instance gets fresh packs.
  Code: `InstanceStore.cs`, `PopulateArea`, Gateway.
  Docs: [14](../docs/protocol/14-monster-packs.md) §2.
- Monsters: `/spawn_mob <row, Id or name>[@level] [friendly] [rarity] [name]`, `/mobs`, `/despawn`, `/mob_walk`,
  `/ai`: any of 10 345 of the 10 691 MonsterVarieties at a level and rarity, with full life for its level, hostile
  (red) or friendly, that chases the player when near (Move action 0x1ab, client pathing).
  Code: `MonsterObject`, `MonsterCatalog.cs`, Gateway.
  Docs: [10](../docs/protocol/10-chat-and-commands.md) §5.
- Monster packs in areas: on entry the area fills with its MonsterPacks at the area level (The Coast: crab and Drowned
  packs, some magic, at least 2 with a rare; cannibal packs at the bonfires) and the unique boss at the camp's
  `mapboss` point with its boss pack (Fire Fury beside the campfire, verified live 2026-10-18);
  room points are found by fitting rooms to the doodads `-Walkmaps` captures.
  The Tidal Island's boat rooms are too sparse to fit and use their captured placement: Hailrake stands on the wreck.
  Code: `MonsterPacks.cs`, Gateway (`PopulateArea`), `scripts/walkmaps`, `scripts/re/atlas room-points`.
  Docs: [14](../docs/protocol/14-monster-packs.md).
- Emerge monsters (Gravel Eaters, Dripping Dead, the Twilight Strand's Drowned …) are created buried, cannot be hit
  while buried, and rise when the player comes within 24 cells: the client plays their emerge clip (Emerge action
  0x0101, then Transitionable 2), and they fight, die and give experience like other monsters.
  The ones the client shows targetable while they wait (Tide Striders, Blood Elementals …) can be hit and rise when
  hit; unique bosses keep their own entrance state.
  Their packs are placed again (The Coast's `Act1-SandspitterEmerge`, the Mud Flats' `Act1-ZombieMiredEmerge`);
  an instance keeps buried ones buried and risen ones risen.
  Verified live 2026-10-25 (`/spawn_mob` Gravel Eater, packs on The Coast, the Mud Flats, the Twilight Strand, and
  lurking Tide Striders on Tidal Island).
  Code: `MonsterEmerge.cs`, `Program.Emerge.cs`, Gateway.
  Docs: [10](../docs/protocol/10-chat-and-commands.md) §5.
- Monster hit reaction: a positive hit that leaves a monster alive and takes at least a tenth of its maximum life
  requests native Actor TakeHit recovery (S→C 0x1d1, animation type 5).
  Stun immunity, an absent TakeHit profile or an existing recovery prevents it; a killing blow gets no flinch.
  A randomly chosen extracted clip length supplies the duration profile, with a 0.4 s minimum.
  The actor's native ACT selects and fits the presented clip; the server does not force a rig index.
  Recovery stops server and client movement, holds AI and invalidates old ordinary swing echoes and contacts.
  Historical LocalExile moving-Drowned samples held one cell through recovery, then resumed a fresh AI walk.
  This standalone port has fresh automated coverage; native integration remains pending in the
  [port record](../docs/dev/ranged-monster-actions-port.md).
  Rig-only 0x1b2 did not stop locomotion; it is no longer used as the enemy's recovery packet.
  Thresholds and duration profiles remain a bounded local policy rather than a complete official stun formula.
  The weapon impact sound and the target's blood come from S→C 0x1af "action hit", sent on melee and attack-gem hits
  and on monster hits on the player (2026-10-25; not yet checked live after the timing cap).
  GGG's server sends it too, but with the monster action's own sequence and skill index 2, where we send 0xffff and 0
  (Sand Spitters, live capture 2026-10-30; [port record](../docs/dev/ranged-monster-actions-port.md) "Live reference").
  A level 1 Sand Spitter hits for 5–7 here and a constant 4 on live (5 on a crit); the cause is not known.
  Code: `HitReaction.cs`, `MonsterCatalog.TakeHit`, Gateway (`SendMonsterFlinch`), `scripts/re/monster_takehit.py` →
  `data/monster-takehit.json`.
  Docs: [11](../docs/protocol/11-skills.md).
- Magic and rare monsters roll their mods from Mods.dat (monster domain, spawn weights by the monster's tags, level,
  one per family): magic one affix shared by the monsters of one name in an instance, rare two to four (poewiki
  "Rarity"), with a rare name from the Words.dat monster lists.
  Magic monsters glow blue and rare ones gold: the server puts the hidden champion buff on them
  (`MonsterRarityBuffs`, BuffDefinitions 66 / 67; [14](../docs/protocol/14-monster-packs.md) §2).
  The client shows them on hover (verified live 2026-10-25: "Gorewalker" / "Extra Life", "Quick Hungry Corpse" /
  "Hasted").
  Their life, hit, attack time, walk (sent as movement_velocity_+%, the client walks at the same speed), resistances,
  physical reduction, block, evasion, critical strikes and regeneration act on the server (each checked live); the
  instance keeps them.
  Only the 37 mods the server can honour roll; the other 74 are listed in [14](../docs/protocol/14-monster-packs.md)
  §5.
  Code: `MonsterMods.cs`, `Program.MonsterMods.cs`, `MagicProperties.cs`.
  Docs: [14](../docs/protocol/14-monster-packs.md) §5.
- Monster decisions use 50 ms of elapsed game time, with no catch-up burst after pauses or slow steps.
  Chase repaths use a separate 100 ms budget and require at least three cells of Manhattan target change.
  A ranged chaser stands off one cell inside its reach (MonsterVarieties `MaximumAttackDistance`: the Sand Spitter's
  30), moving inward only when that ring is full, instead of taking a melee contact cell (`MonsterSurround.Asker.Ranged`;
  live 2026-10-29: Spitters came in close). `MinimumAttackDistance` is not read yet.
  Attack busy time covers the full attack duration; pending swing and stage generations prevent duplicate work.
  Three native AI-enable controls issued one chase each after 43, 38 and 50 ms.
  Four deliberate turns produced four chase orders at 249 ms intervals without duplicate orders between turns.
  Drowned attack starts remained 2432 and 2428 ms apart for a 2.4 s attack.
  Actual Escape-menu pause held 30 samples at one cell without actions; resume continued the existing path.
  Automated cadence, pause, interruption and stage-completion checks pass; quoted native controls are historical
  LocalExile evidence, not a fresh run of this standalone port.
  Code: `MonsterAiCadence.cs`, `Program.Monsters.cs`.
  Evidence: `artifacts/wand-ai-validation/ai-native-response-*.json`, `ai-native-turns.json`,
  `ai-native-attack-pacing.json` and `ai-native-menu-{paused,resumed}.json`.
  Docs: [11](../docs/protocol/11-skills.md) §6.
- Monsters fight back: their first granted effect as a non-pathing skill with MonsterVarieties attack time, reach and
  level damage; they swing (animated) when in reach and the player's life goes down after evasion, armour and block;
  only monsters with a critical strike chance from their data or mods crit (none from their data yet; of Deadliness);
  walking away dodges; death plays and blocks moving; the death screen (S→C 0x55) shows "Resurrect in Town" /
  "Resurrect at Checkpoint" (hardcore: "Exit"), and both buttons work (C→S 0x54; in town: the last town); `/heal`.
  Code: `MonsterAttack`, `Resurrect`, Gateway.
  Docs: [11](../docs/protocol/11-skills.md) §6–7.

## Partly working

- PoE2 monster positions on the client's view (PORTING-POE2.md, "Monster positions on the client's view"; unit-tested
  and replayed on the 2026-12-01 logs, not seen live). A use that targets a monster (`0x1a5`) carries the client's own
  cell of it; the server takes it as its estimate (`Game_POE2_MONSTER_ANCHOR`, on), so a cast aims where the monster
  is drawn. A boss's or a kit monster's action now lasts its clip, as the client plays it; a walk sent before was
  ignored by the client (a boss stood 30 cells from the server's estimate). `scripts/re/poe2/monster_sync.py` measures
  the server against the client's view from a Gateway log. A walking monster's estimate is the client's own walk
  (PORTING-POE2.md, "The client's monster path search"; `Game_POE2_MONSTER_CLIENT_PATH`, on; not seen live): the
  client's path search (`0x141edeb10`, a jump-point search with PoE1's A* behind it, `Poe2Pathfinder`) ported and
  matched path for path against the client's code run under an emulator, re-pathed every 0.25 s to the Move's aim,
  round the player's and the minions' bodies, standing at a short path's end. Monsters are not bodies to each other:
  the client draws them overlapping (tracked Rotting Guards on one cell while walking; replaying the 2026-12-01 log with
  them as bodies moves the estimates further from the client), so wave 85's separation and routing round bodies
  (`Game_POE2_MONSTER_CROWD`) are removed (PORTING-POE2.md, "Monster bodies on the client"). The client code's own body
  rule is ported behind `Game_POE2_MONSTER_BODIES=1` (off) until it is known why the client skips them.
- PoE2 monster melee swings start on the client's own walk-in range test (PORTING-POE2.md, "The client's walk-in range
  test"; `Game_POE2_MONSTER_CLIENT_REACH`, on; unit-tested and checked on the 2026-12-01 log, not seen live): whole
  cells, the two bodies' sizes (the player 0/4/3, a monster its ObjectSize), MinimumAttackDistance and
  MaximumAttackDistance. The old reach was the same rule for 281 of 283 varieties, and the session's swings met it on
  the server's cells, so the client's walk-ins come from position drift. `scripts/re/poe2/client_reach.py` checks a log.

- Inherited Life corpse eligibility and sinking flags flow from object-types manifest v4 through `MonsterCatalog`
  into ordinary monster creation.
  The combined object-types format retains the stationary collision footprints and models alongside Life data.
  Explicit false, native defaults, missing inheritance and the Player veto have focused extraction and Core tests.
  The ordinary corpse path requires zero Life; a life-1 boss stage remains alive, with sinking handled independently.
  Six integrated native cases at source `dbfe717`, recorded by `53edc77`, cover ordinary alive/dead, Raised Zombie
  false, Hillock life 1, sinking and an owned Spectral Wolf forced false by that source's separate summon runtime.
  This branch preserves the ordinary flag math and fields; it has no independent native pass or owned-actor runtime.
  The Core helper retains an optional owned guard; corpse identity, final-death registration and consumption remain open.
  Code: `MonsterLifeData.cs`, `MonsterObject`, `MonsterCatalog.cs`, `Program.Monsters.cs`, `ot_components.py`.
  Docs: [04](../docs/protocol/04-player-entity.md#44-life-0x141e6c2f0-55-bytes).
- Monster walk speed on the server includes the client's per-monster speed roll: Actor setup draws a uniform percent
  in the MonsterVarieties row's range (the Goatmen ±5 %, the 7.60–8.40 band measured live for a base of 8; most rows
  none) from a TinyMT32 state keyed by the object id and its type, and the walk estimate, swing range and contact
  checks use that speed.
  The range, the generator and the key order come from the decompile and pass the tests; whether the key's type word
  is the 0x2b9 type hash, and so whether the exact value matches the client's, is not checked live yet
  (`scripts/re/frida/trace-movement.js` prints each monster's seed words, range and multiplier).
  Code: `MonsterSpeedRoll.cs`, `AnimationVariantSelector.cs`, `MonsterCatalog.cs`, Gateway (`SpawnMonster`).
  Docs: [07](../docs/protocol/07-latency-visibility-movement.md) §5 ("Monsters on the client").
- Monster mods' accuracy (of the Marksman, of Precision): the monster's accuracy is raised in its swing, but only the
  tests check it; live, the player was never evaded.
  Code: `MonsterMods.cs`.
  Docs: [14](../docs/protocol/14-monster-packs.md) §5.
- PoE2: monster packs for every Act 1 area from MonsterPacks and WorldAreas, magic, rare and unique monsters by
  each area's own numbers, and a data-driven boss framework with scripts for the Act 1 bosses and later ones (behind
  `Game_POE2_BOSSES=1`); decoded statically and unit-tested; Beira was the first fought live (2026-12-01).
  Phase thresholds come from guides (the AI files are server-side).
  Boss moves are audited against the game data (Act 2/3 attack multipliers fixed), their stance and emerge basic
  actions are sent as `0x1c8` (on by default), a boss created in its pre-emerge stance starts with BossBase's
  CTS1BossFightStart and returns to that stance on a reset, a reset hides the big bar (`disable_life_bar`) and drops the
  attempt's hits and adds, the bosses' adds are generated with the monsters. Beira's whole skill set is delivered as
  the data and the client say, unit-tested, not yet seen live (2026-12-04): her wolves rise one per contact of her
  summon clip at their GeometryTrigger row's points and revive at her revive wave, whose art (EGCarrionCroneRevive)
  starts with `0x1f9`; her spike fields create their IceSpike objects server-side (`Game_POE2_SPAWNED_OBJECTS`); each
  ice spear is a HagBossIceSpear the server starts with `0x1f9` at each contact of the barrage's clip
  (`Game_POE2_BOSS_TRIGGERED_SHOTS`); her frost waves are MDCarrionCroneWave daemons woken at the row's points and moved
  out at her clip's `move_daemons` event (`Game_POE2_BOSS_DAEMONS`); her shards' and spears' records carry their
  projectile stats, and every skill record its `skill_behaviour_variation`, without which the client's GeometryAttack,
  ExecuteGEAL, MoveDaemon and GeometryTrigger actions have no row (`Game_POE2_SKILL_VARIATION_STATS`). The other Act 1 bosses' GeometryTrigger moves now place their points as the client
  does (the line shape, the random direction, the jitter, the retrying placement) and use the part there: the Miller's
  ten Drowned, the Rust King's ring of seventeen soldiers, the Brambleghast's volatile-tree spawners, and the parts the
  client draws (the Brambleghast's vine cascade, Candlemass's candles, Asinia's mortars) started with S→C `0x1f9`
  (`Game_POE2_BOSS_TRIGGERED_PARTS`, on); not yet seen live. Their leaps and teleports (the client's DashToTarget and
  Teleport actions: the Putrid Wolf's jump, Draven's dash, the Crowbell's leap, the Devourer's eruption, the King in the
  Mists' teleport) are followed by the server's estimate as the client moves them, the skill records carry the
  distances the client reads, and the hit lands where the boss lands (`Game_POE2_BOSS_BODY_MOVES`, on); Geonor and the
  King hand over with their own transform action while the next form emerges, timed by the clips' events; not yet seen
  live. Per boss and skill:
  [poe2-act1-bosses.md](../docs/poe2-act1-bosses.md). One scale
  sets boss damage
  (`Game_POE2_BOSS_DAMAGE_SCALE`, default 0.5; Path of Building PoE2 confirms base damage ignores the attack time).
  Emerge monsters (the Mud Burrow's larvae) wait hidden or in their burrows and rise when the player comes within 24
  cells: the Emerge basic action (`0x1c8`, skill `0x0101`) and the Transitionable step (`0x2f9`); monsters whose
  Transitionable carries their aggro sound step it on aggro.
  Monsters are light- and heavy-stunned by the game data's rules; the `0x1fc` animation and player stun are behind
  `Game_POE2_STUN=1`.
  A drift bound, a resync and body-edge melee reach are written and off by default (`Game_POE2_MONSTER_BODY_REACH=1`,
  `Game_POE2_MONSTER_RESYNC`).
  Monster hits land on the clip the client plays: the plain melee of an attack without an Animation is timed by its
  `Melee` clip (177 of 250 melee varieties were clock gaps before); a key the variety's ACT lacks plays its
  Animation.dat fallback as the client's ACT lookup does (MeleeCombo / MeleeFire → Melee, OffFrenzy → Frenzy, the
  spell chains; `Game_POE2_ANIMATION_FALLBACK`), a monster projectile skill without an Animation its class's row (Throw,
  or the MonsterProjectileSpell row's), the .ao statement views (`view_of`) are read (no clip of the Act 1-3 monsters is
  missing), and a `then` chain whose parts hit at different times is a gap (`Game_POE2_ACT_THEN_PARTS`); Act 1-3 melee
  timed: 56 by contact, 194 by sweep, gaps listed by `monster_hit_timing_audit.py` (PORTING-POE2.md, "Animation keys
  the ACT lacks"). A swing timed by its clip's `contact` event or
  by its damage pattern's sweep (Circle, Cone with or without a width, Forward Rectangle: the Rotting Wolf, Bone
  Stalker, Rabid Dog, Bramble Rhoa) sends its hit queued two frames ahead, so the client plays the flinch at its own
  contact or when its own sweep reaches the player, even when it walked the monster into range first; the life update
  follows one frame before the server's strike, not with the hit (`Game_POE2_MONSTER_HIT_SYNC`,
  `Game_POE2_MONSTER_HIT_DAMAGE_AT_STRIKE`, both on; PORTING-POE2.md, "Monster hits on the client's contact frame").
  A walked-in swing's life update is still early by the walk. Monster projectiles (throws, kit shots, a boss's own
  projectile, mortar shells) fly the client's volley: its count, fan, range, cell steps and touch with the row's
  CollisionRadius against the player's body, and the hit (naming its own clone, 2 + k) goes out only when a stepped cell
  touches the player's cell at that moment, so walking out of the line dodges it; a shell lands at its fan point after
  its flight (`Game_POE2_MONSTER_PROJECTILE_FLIGHT`, on, once `monster_skills.py` / `monster_varieties.py` are rerun for
  `useTarget`; PORTING-POE2.md, "Projectile count and monster projectile flight"). Unit-tested, not seen live.
  The stun bar fills from the four build-up bytes at the end of `0x1cd` (heavy stun, freeze, electrocute, pin), with
  the client's threshold, freeze and electrocution from spells, behind `Game_POE2_STUN_BAR=1`.
  Regular monsters fight with their whole skill set from `data/poe2/monster-skills.json` (cooldowns, casts,
  projectiles, mortars, slams, leaps, teleports, summons, Detonate Dead, curses; immobile monsters stay put, ranged
  ones keep their range and step back; on-death explosions), behind `Game_POE2_MONSTER_SKILLS=1`. How each skill's
  effect is delivered (client-drawn projectiles and mortars, whose hits now name the firing action's clone; the Vile
  Hag's server-placed blast; grounds; spawned objects built for Beira's spike fields, the Fungal Proliferator's
  mushroom line and the Skeleton Spriggans' vine pods; not the Cultist Archer's spores) is tabled in
  [poe2-monster-skill-delivery.md](../docs/poe2-monster-skill-delivery.md). No monster projectile was drawn (the
  larva's shell, Beira's shards): the client reads a skill's stats from its Actor record only, and with none the volley's
  count was 0; a projectile or mortar skill's record now carries its stat set and projectile count
  (`Game_POE2_PROJECTILE_SKILL_STATS`, on), with `unscaled_number_of_additional_projectiles` from the client's own
  calculator, so `number_of_additional_projectiles` (98 skills) fires them all (`Game_POE2_PROJECTILE_COUNT`, on);
  unit-tested, not yet seen live (PORTING-POE2.md, "Why no monster projectile was drawn").
  The same held for every geometry skill (slams, cones, waves of monsters and bosses): with no `skill_behaviour_variation` in its record the client drew the GeometryAttack row whose Id is 0. Geometry records now
  carry their row, arc stat and area factor (`Game_POE2_GEOMETRY_SKILL_STATS`), and the server hits in the row's own
  shape (circle, sector, rectangle, ring sector, placed from the caster or the target and expanding in the client's
  steps), not a default 11-cell circle at the target or a script's guess (`Game_POE2_GEOMETRY_HITS`; needs bosses.json and
  monster-skills.json regenerated); unit-tested, not yet seen live (PORTING-POE2.md, "GeometryAttack and GeometrySpell:
  the record and the shape").
  Monster mods: resistances, hexproof, the rarity's curse and slow shares and stun threshold act; with
  `Game_POE2_MONSTER_MODS=1` the allied auras, grounds on death and trails roll and act, and the magic and rare glow
  and a rare's size are sent.
  The later acts' varieties and packs (645 varieties, 540 packs in 85 areas) are served behind
  `Game_POE2_LATER_ACTS=1`; their skill and emerge tables still cover Act 1's varieties only.
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) waves 66, 75–78, 80, 82, 85, 89, 92, 96, 98, 99.

## Not working yet

- Area monsters: pack counts, magic/rare chances and rare mod counts are our own numbers;
  74 monster mods need systems the server lacks (auras on allies, monster skills, ailments on the player …) and do
  not roll;
  Drowned ignore their ground types; how near the player must come before an emerge monster rises is our choice;
  the boss life bar and boss stages exist for Hillock only (`BossFights.cs`;
  other bosses with `BossHealthBar` get the bar too); monsters respawn on every entry;
  a new (area, seed) needs a `-Walkmaps` visit for its unique boss ([14](../docs/protocol/14-monster-packs.md) §4).
