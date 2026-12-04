# PoE2 Act 1 bosses: how each skill reaches the client

Every Act 1 boss of `data/poe2/bosses.json` (WorldAreas G1_* `Bosses_MonsterVarietiesKeys`, the King in the Mists and the
phase forms), each skill its script uses, how the data and the client deliver it, what the server sends, and its status.
Steam build 26744644, 2026-12-03. Code: `src/GameServer.Core/Protocol/Instance/Bosses/BossesAct1.cs`
(`Act1BossScripts`), `GeometryTriggerPoe2.cs`, `InstanceSessionPoe2.Bosses.cs`; tests `BossesAct1Poe2Tests`,
`Act1BossDeliveryPoe2Tests`, `GeometryTriggerPoe2Tests`, `BeiraSkillDeliveryPoe2Tests`. The framework is PORTING-POE2.md
waves 75 / 76 / 89; regular monsters are in [poe2-monster-skill-delivery.md](poe2-monster-skill-delivery.md).

## The delivery kinds

| Kind | Who draws it | What the server sends |
|---|---|---|
| action | the client plays the skill's Animation clip (and its .ot's voice lines and decals) | `0x1c8`; the hit at the clip's contact (or the script's telegraph time) |
| projectile / mortar | the client, from the `0x1c8` | `0x1c8`; its own copy of the shot or a circle at the landing. Whether the client draws a monster projectile is open (owned by the projectile agent) |
| triggered part | the client runs the part (GeometryAttack / GeometrySpell art, a projectile, a mortar) from S→C `0x1f9` at each trigger point | the trigger points of the GeometryTrigger row (`GeometryTriggerRun`), `0x1f9` per point (`Game_POE2_BOSS_TRIGGERED_PARTS`, on), a circle hit there (radius ours: the parts' GeometryAttack rows are not decoded) |
| spawned object | the server (SpawnObject `+0x4d` = 2: the client refuses to spawn it) | `0x2f7` of the MiscObjects type at each point, removed after its default clip (`Game_POE2_SPAWNED_OBJECTS`, on) |
| summon | the server | a dormant add woken (`0x2f7`): at the trigger points when the summon is a GeometryTrigger part, else round the target |
| stance / emerge | the client's basic action | `0x1c8` with the ActionTypes basic-action id (wave 89) |
| bar / phase | BossBase.ot's StateMachine | `0x2f9`: `boss_life_bar`, `first_aggro`, `disable_life_bar` on a reset, the script's states; `dead` at the death |

The phase thresholds are not in the client (the `.ais` AI files are server-side and not in the bundles): every threshold
below is a guide's (maxroll, poe2wiki) or ours, as the script says. The fight's start is BossBase.ot's
`CTS1BossFightStart` (GrantedEffects 2735, every boss's `"starting"` skill) for a boss created in a stance of its own;
the death plays the `.ot`'s `on_death` lines on the client from `dead` and the Life component.

Status words: **built** (sent as the data says), **built, ours** (sent, a number in it is ours), **action only** (the
clip plays; what the skill triggers is not delivered), **gap**.

## The Bloated Miller (G1_1, level 1)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| SwollenMillerMeleeCombo2 / Slap / Backhand / TrampleCombo | `melee` (DoubleStrike, HeavyStrike, Backstab, DualStrike) | action | melee at the clip's contact (TrampleCombo a 15-cell circle round him) | built |
| SwollenMillerSlam | `geometry_attack`, GroundSlam (slam_01 contact 1803 ms), melee_range_+ 45 | action | a 45 × 6 line | built, ours (shape) |
| SwollenMillerChargeNear / Far | `shield_charge`, no Animation | body move | a line hit; the boss is not moved | gap: the charge's movement (and what the client plays for a `shield_charge` without Animation) |
| TCSwollenMillerChargeEnraged | `table_charge`, ChargeStart | body move | a line hit | gap: the movement |
| GTSwollenMillerZombieSummon | `geometry_trigger` 492 → SSMMillerZombieHoardSpawn (alternate_minion 1046, 1 each), SummonMinion (get_angry_01 contact 928 ms) | summon at trigger points | ten Drowned over 2 s from the contact, a random turn round him (direction 7), 25–70 cells out, a refused point drawn again (retry) | built (10 adds) |
| Enrage | ChangeToStance2 at 50 % | stance | basic action | built, threshold ours |

## The Devourer (G1_3, level 3) and its tail

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MeleeMudBurrowerBite / Left / RightCleave | `melee` | action | melee | built |
| MPAMudBurrowerBloodProj | `monster_projectile_weapon` | projectile | the shot | built (drawing: projectile agent) |
| MudBurrowerBurrowSpam / EpicBurrowNoRetarget | `minotaur_burrow` / `teleport` | body move | a circle at the player | gap: no submerge, no move, no untargetable time |
| GAMudBurrowerHeadSlam | `geometry_attack`, GroundSlam | action | a cone | built, ours (shape) |
| MudBurrowerGoopGT | `geometry_trigger` 355 → MPAMudBurrowerGoopSmallBall (14 waves, one per contact of spit_epic_01) | triggered projectiles | a 45-cell cone | gap: origin 6 (ahead by row +0x40) is not decoded |
| The tail at 75 % | MudBurrowerTailBoss_ (no bosses.json row) | summon | woken, untargetable 2 s | built, threshold a guide's |

## The Brambleghast (G1_4, level 4)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MeleeAtAnimationSpeedBoss | `melee` | action | melee | built |
| GTAzmeriCarnivorousPlantVineCascade | `geometry_trigger` 530 (a line, origin 3, his facing) → GAAzmeriCarnivorousPlantVineCascade (×1.25), root_cascade_01 contact 921 ms | triggered part | five `0x1f9` 0.3 s apart at 0, 21, 42, 64, 85 cells ahead, ±3 cells across; a 6-cell hit at each | built, ours (radius; origin 3 is his locator, taken as his cell) |
| CarnivorousPlantOrbProjectile | `oshabi_orb_projectile` | projectile | a straight spell shot | built, ours (the orb's path) |
| EASAzmeriCarnivorousPlantScreechVines | `empty_action_spell` | action + summon | vines woken | built (what the empty action triggers is server AI) |
| EASCarnivorousPlantBossHammerSlam | `empty_action_spell` | action | a 14-cell circle ×4.2 | built, ours (shape, delay) |
| GTCarnivorousPlantBossVolatileTrees | `geometry_trigger` 533 (round the player, 260°, 7–27 cells, mode 3, retry) → SOCarnivorousPlantBossVolatileTrees (SpawnObject 74, TreeVolatileSpawner, seed_drop_01 4 s), wall_02's six contacts | spawned object, then summon | a spawner `0x2f7` at each of six points; a volatile tree woken there when its clip ends | built (6 adds; the tree standing up after the spawner is inferred from the type's name) |
| `faded` | `.ot` state | state | set at creation, cleared at aggro | built |

## The Rust King (G1_5, level 5)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| RustKingMeleeClawSwipe / WeaponSlash | `melee` | action | melee | built |
| RustKingMeleeCombo | `melee`, Flurry; RustKingComboGT* rows (lines, stat-scaled) | action + triggered parts | a 22-cell line, three hits | action only for the parts: the stat scaling (+0x60 / +0xa4) is not decoded |
| RustKingClawCascadeEAA | `empty_action_attack`; RustKingClawCascadeGTMedium / Far (stat-scaled lines) | action + triggered parts | a 40-cell line | action only for the parts (same) |
| RustKingSwordRainEAA | `empty_action_attack`, Snipe | action | three circles at the player | built, ours |
| RustKingHurricaneProjectile | `geometry_projectiles_attack`, Stomp | projectile | a 60-cell cone | built, ours (shape) |
| RustKingBossSummonSkeletonsGT | `geometry_trigger` 357 → RustKingBossSummonSkeleton (alternate_minion 1011), sword_summon_01's 18 contacts | summon at trigger points | one soldier per contact for 17 waves, evenly round him 60 → 55 cells out (no reachability test: a point in a wall moves to the nearest walkable cell) | built (17 adds) |
| `pre_emerge_hidden` | `.ot` state | state | set at creation, cleared at aggro | built |

## The Rotten Druid (G1_6 / G1_10)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MeleeAtAnimationSpeedUnique | `melee` | action | melee | built |
| MMSFungusBehemothProjectile / EASFungusBehemothBarrage | `monster_mortar` / `empty_action_spell` | mortar | circles at the player | built, ours |
| GPSFungusBehemothTreeTrunk | `geometry_projectiles_spell` | projectile | a 10-cell circle ×3.5 | built, ours |
| FungusBehemothWarpEnemiesToSwamp | `izaro_warp` | action | a 26-cell circle | gap: the warp |
| SOFungusBehemothSpawnPod | `spawn_object` (FungusPod1–3) | spawned object | not used (which action triggers it is server AI) | gap |

## Lachlann of Endless Lament (G1_7, level 7)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| BitterGuyMelee / SweepMelee | `melee` | action | melee | built |
| BitterGuySlam | `geometry_attack`, LeapSlam | action | a 12-cell circle ahead | built, ours |
| BitterGuyBrutusSlam | `brutus_ground_slam`: a 60° cone, 3–5 effects, 1 s waves | action | a 50-cell cone | built, ours (one hit for the waves) |
| BitterGuySummonWife / Swarm | `summon_specific_monsters_in_front` | summon | wife ghost / surge woken | built |
| CGEBitterGuyColdGroundDegen | ground | ground | not used | gap |

## Draven and Asinia (G1_8, G1_9, level 8)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| Draven's melee, cleaves, combo | `melee` | action | melee / cones | built |
| HusbandMonsterBlazingLance | `fire_wake_spear` | action | a 50-cell line | built, ours |
| DTTHusbandDash | `dash_attack_to_target` | body move | a line hit | gap: the movement |
| Asinia's GSWifeMonsterBoneCone, EASWifeMonsterDelayedBlast | spells | action | a cone / three circles | built, ours |
| GTWifeMonsterUnstableProj | `geometry_trigger` 507 → MMSWifeMonsterSpiritMortar, explode_01 (first contact 2500 ms) | triggered mortars | thirty `0x1f9` over 1.2 s at random turns round her 6–72 cells out, a 6-cell hit where each lands | built, ours (radius, flight speed) |
| GTWifeMonsterBoneWall | `geometry_trigger` 511 → SSMWifeMonsterBoneWall (38 walls round the player) | summon at trigger points | a 9-cell circle | gap: the 38 walls (8 adds) |
| Spirits at 75 % | `spirits` state | state | set | built, threshold a guide's |

## The Crowbell (G1_11, level 10)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| Melee swipes, slashes, combos (and the bell's) | `melee` | action | melee | built |
| CrowbellDoubleSlamEAA / BellSlamEAA / SlamWaveEAA / BellWhirlEAA | `empty_action_attack*` (their TriggerGA parts have no GeometryTrigger row) | action | circles / lines | built, ours |
| DTTCrowbellLeapSlam, CrowbellBellCharge | `dash_to_target`, `shield_charge` | body move | circle / line hits | gap: the movement |
| The bell at 50 % | ChangeToStance2, `with_bell`, `enrage` | stance + states | sent | built, threshold ours. The type is not creatable yet (SectorEvents) |

## The King in the Mists (G1_12, level 11) and the treant

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MPSVoodooKing2/3SpellProjectile | `monster_projectile_spell` | projectile | the shot | built (drawing: projectile agent) |
| GTVoodooKingVineCascade | `geometry_trigger` 535: a line, no part (null key) | action | a cone ×0.75 | action only: the row triggers nothing the server could use |
| GAVoodooKingVineSlam | `geometry_attack`, GroundSlam | action | a 14-cell circle | built |
| GPSVoodooKingBugBomb | `geometry_projectiles_spell` | projectile | a 12-cell circle | built, ours |
| EASVoodooKingSummonEffigy / DeathAuraEffigy | `empty_action_spell` | summon | totems woken | built |
| Teleports, dashes, hexes | `teleport_no_los`, `empty_action_spell` | body move / curse | not used | gap |
| The treant at 25 % | the hand-over to VoodooKingBoss3 | transform | `bb_visible` / `bb_collidable` 0, the treant woken | built, threshold a guide's |

## The Executioner (G1_13_2, level 13)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MAASExecutionerBoss / ShortRange / TriggerSlam | `melee` | action | melee / a 60-cell line ×3.3 | built, ours (line) |
| GAExecutionerMegaSlam, EASExecutionerGuillotineDrop, EAAExecutionerLeapSlam | `geometry_attack` / empty actions | action | circles | built, ours |
| ExecutionerChannelledSlam | `supercharged_slam`, no Animation | channel | a 16-cell circle at 3 s | gap: the channel's stages and end clip (`channel_skill_end_animation_duration_override_ms` 1866) |
| EAAExecutionerSummonTaunt | `empty_action_spell`, Taunt | summon | minions woken | built |
| "I grow impatient!" at 50 % | ChangeToStance2 | stance | basic action | built, threshold ours |

## Candlemass, the Living Rite (G1_15, level 15)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MeleeAtAnimationSpeedFire, MAASManorGargoyleSweep / Cleave | `melee` | action | melee / cone / line | built |
| DTTManorGargoyleLeapSlam | `empty_action_attack`, LeapSlam | body move | a circle | gap: the movement |
| EASManorGargoyleFlameBreath | `empty_action_spell` | action | six cone hits | built, ours |
| GTManorGargoyleProjectileBarrage | `geometry_trigger` 500 (a line along target − caster, centred on the player: 140 × 100 cells, √ distance, jitter 15) → MMSManorGargoyleCandleProjectile, crouch_forward_01's 20 contacts | triggered mortars | four `0x1f9` per contact (80), a 7-cell spell hit where each lands | built, ours (radius, flight speed) |

## Count Geonor and Geonor, the Putrid Wolf (G1_15, level 15)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| CTS1BossFightStart | BossBase.ot starting effect | intro action | at aggro (his `.ot` plays "No noose this time") | built (his GEAL pre-fight sequence: another agent) |
| TCBaronBossHumanImpale, EASBaronWolfLeapMid, EAABaronWolfBloodTeleSlam, DTTBaronBossCorruptWolfJump | charges, leaps, teleports | body move | line / circle hits | gap: the movement |
| GABaronHumanEpicThrust, EAABaronHumanLacerateSlam, EAABaronWolfBloodBallDash | attacks / empty actions (GTBaronHumanFrostWallL/R: no part) | action | lines / cones | built, ours |
| The Putrid Wolf's melee, breath, icicles, moonbeams | `melee`, `geometry_spell`, GTBaronBossIcicles (follows speed, no part), EASBaronCorruptWolfMoonbeams (empty action; GTBaronCorruptWolfMoonbeams is not linked to it in the data) | action | cones / circles | built, ours; the icicle objects (SOBaronBossIcicles) and moonbeam points are a gap |
| The wolf at 33 %, Blood Moon at 50 % | transform; `moonlight` | transform / state | sent | built, thresholds a guide's |

## What is not derivable from the client

- The phase thresholds and every telegraph time a script gives (the `.ais` files are server-side).
- The mortar parts' flight time (the kit's 40 cells/s). (The hit shape of a GeometryAttack / GeometrySpell part, at a
  trigger point or as a move of its own, is its row's since 2026-12-04, with bosses.json regenerated:
  `Game_POE2_GEOMETRY_HITS`, PORTING-POE2.md, "GeometryAttack and GeometrySpell: the record and the shape"; the "ours
  (shape)" circles, cones and lines in the tables above are then replaced by the row's shape.)
- Origin 3's locator (a point of the boss's rig: taken as its cell), origin 6, the stat-scaled rows (the Rust King's
  cascades and combos), the rows that follow the caster's speed (the Putrid Wolf's icicles).
- The body moves of charges, leaps and teleports (the boss stays where the server has it).
- Which empty action triggers which GeometryTrigger or SpawnObject skill when the data does not link them (the
  Druid's pods, the Putrid Wolf's moonbeams): server AI.
