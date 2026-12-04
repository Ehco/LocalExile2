# PoE2 Act 1 bosses: how each skill reaches the client

Every Act 1 boss of `data/poe2/bosses.json` (WorldAreas G1_* `Bosses_MonsterVarietiesKeys`, the King in the Mists and the
phase forms), each skill its script uses, how the data and the client deliver it, what the server sends, and its status.
Steam build 26744644, 2026-12-03. Code: `src/GameServer.Core/Protocol/Instance/Bosses/BossesAct1.cs`
(`Act1BossScripts`), `GeometryTriggerPoe2.cs`, `InstanceSessionPoe2.Bosses.cs`; tests `BossesAct1Poe2Tests`,
`Act1BossDeliveryPoe2Tests`, `GeometryTriggerPoe2Tests`, `BeiraSkillDeliveryPoe2Tests`, `BeiraFullSkillsPoe2Tests`. The framework is PORTING-POE2.md
waves 75 / 76 / 89; regular monsters are in [poe2-monster-skill-delivery.md](poe2-monster-skill-delivery.md).

## The delivery kinds

| Kind | Who draws it | What the server sends |
|---|---|---|
| action | the client plays the skill's Animation clip (and its .ot's voice lines and decals) | `0x1c8`; the hit at the clip's contact (or the script's telegraph time) |
| projectile / mortar | the client, from the `0x1c8` | `0x1c8`; its own copy of the shot or a circle at the landing. Whether the client draws a monster projectile is open (owned by the projectile agent) |
| triggered part | the client runs the part (GeometryAttack / GeometrySpell art, a projectile, a mortar, an ExecuteGEAL's MiscAnimated) from S→C `0x1f9` at each trigger point; the part's row comes from its record's `skill_behaviour_variation` | the trigger points of the GeometryTrigger row (`GeometryTriggerRun`), `0x1f9` per point (`Game_POE2_BOSS_TRIGGERED_PARTS`, on), a circle hit there (radius ours: the parts' GeometryAttack rows are not decoded) |
| triggered shot | the client fires a projectile skill the boss's clip releases at each contact (no data link: the server's AI) from S→C `0x1f9` | `0x1f9` of the shot's skill at the player (target object) per contact, the server's shot named after that action (`Game_POE2_BOSS_TRIGGERED_SHOTS`, on) |
| spawned object | the server (SpawnObject `+0x4d` = 2: the client refuses to spawn it) | `0x2f7` of the MiscObjects type at each point, removed after its default clip (`Game_POE2_SPAWNED_OBJECTS`, on) |
| daemon | the server: a move_daemon part's monster (MoveDaemon row → MonsterVarieties), the client only draws it | a dormant daemon woken at each trigger point (no AI, no damage taken), walked away from the boss at a clip event, removed when the clip ends (`Game_POE2_BOSS_DAEMONS`, on) |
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

## Beira of the Rotten Pack (G1_2, level 2)

Her skills are bosses.json's UrchinHagBoss row (Actor ids `0x102` + the skill's place); her clips are
Carrion_Crone.act / .ao (animation-clips.json). Code: `Act1BossScripts.BeiraScript` and the helpers below it;
`InstanceSessionPoe2.BossDaemons.cs`; tests `BeiraFullSkillsPoe2Tests`, `BeiraSkillDeliveryPoe2Tests`.

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MeleeAtAnimationSpeedUnique | `melee`, attack_01 (contact 697 ms) | action | melee at the clip's contact | built |
| HagBossIceSpearBarrage → HagBossIceSpear ("ice spears") | the barrage is `empty_action_spell`, SpellProjectileCold → ice_spear_combo_01 (contacts 502, 950, 1400, 1704, 2171 ms; `face` events between them) with on_IceSpearCombo.ao (muzzle flashes at the same five times); its stat set is empty. HagBossIceSpear (6967) is `monster_projectile_spell` with no Animation and `projectile_uses_contact_position` / `_direction`: a skill fired inside another's clip. No data links the two | action + triggered shots | the barrage's `0x1c8`; at each contact `0x1f9` of HagBossIceSpear (flags `0x0418` + `0x20`, the player as target object, a sequence of its own), the server's shot (CarrionCroneIceSpear, 2100 units/s) whose hit names that action's clone (index 2); BaseEffectiveness 4.25 | built (which skill the clip fires is the server's AI: read from the flags and the muzzle flashes) |
| HagBossIceShard ("ice shards") | `monster_projectile_spell`, Puncture → charged_cleave_01 (13 contacts 1210–1318 ms), 13 projectiles, variation 1006, `distribute_projectiles_over_contact_points` | projectile (the client's own volley) | `0x1c8`; the record carries the stat set (13 shards); the hit names the volley's clone | built |
| GTCarrionCroneIceSpikeField / …EnemyTargeted ("Rotten!") | GeometryTrigger 508 / 519 → SOCarrionCroneIceSpike → SpawnObject 66 → MiscObjects CarrionCroneIceSpike (IceSpike.ot: its `on_offering_start_01` draws IceSpikeMarker.ao, the glyph, until the clip's contact at 200 ms) | spawned objects | `0x2f7` IceSpike at each point, the hit at its contact (GSCarrionCroneSpikeExplode's spell damage, BaseEffectiveness 4.5; radius 4 cells ours), removed after offering_start_01 (2000 ms) | built |
| GTCarrionCroneWolfSummon ("Feed!") | GeometryTrigger 510 (five waves, mode 3: one per contact of raise_freeze_01; polar from her, 30 → 80 cells by the wave's share, random turns, retrying) → SSMCarrionCroneRaiseWolves (alternate_minion 1051: RottenWolfHagSummonedDead) | summon at trigger points | a wolf woken per point at each contact, created in stance5 with `raising` 1 and its ChangeToStance4 (raise_01), `raising` 0 at `stop_beams` (2424 ms), ChangeToStance2 (revive_01) at `revive_wave` (3634 ms) | built |
| EGCarrionCroneRevive (the revive wave) | `execute_geal`, SkillID 1108 → ExecuteGEAL row 230: MiscAnimated 8331 CarrionCroneReviveWave (magic_wave.ao), MetadataIDs RottenWolfHagSummonedDead, `triggerer.DoAction(ChangeToStance2);` | triggered part | `0x1f9` at her cell at raise_freeze_01's `revive_wave` | built (the event → skill link is read from the names; the AI is server-side) |
| GTCarrionCroneFrostWaves ("Swell!") | GeometryTrigger 518 (eight waves, mode 3: one per contact of ice_nova_01, 641–1051 ms; polar from her, 10–11 cells, random turns) → MDCarrionCroneWave (`move_daemon`, SkillID 1038) → MoveDaemon row 38 → MonsterVarieties 94 MDCarrionCroneWave (InvisibleFireMoveDaemonCarrionCroneWave.ot: frostWave.ao attached on construction, looped in `move_daemon` 1; MovementSpeed 12). ice_nova_01 also has `move_daemons` 2417, `speed_up` 2484, `speed_down` 3092 ms | daemons | a daemon woken (`0x2f7`, no AI) at each point at its contact; at `move_daemons` `move_daemon` 1 and a walk straight away from her at its speed; removed when the clip ends (3733 ms). A player within 3 cells of one takes GSCarrionCroneWaveDamageShape's hit every 0.35 s (BaseEffectiveness 1.0) | built, ours (the band and rate: GeometryAttack 10712 not decoded; the speed changes and the end of the walk: server-side) |
| HagExpandingConeTest | `expanding_cone_waves`, SpellAreaOfEffectChaos → ice_nova_01; the client's ExpandingConeWaves action (factory `0x1413fc930`, vtable `0x1432c6a50`, contact `0x1419d9750`) draws its waves itself | action | `0x1c8`; a 35-cell cone of half-angle 30° at the clip's contact | built, ours (shape) |
| EGCarrionCroneCorpseDetonate ("Be still!") | `execute_geal`, SpellAreaOfEffect → detonate_corpses_01 (`detonate_corpses` 614 ms); ExecuteGEAL row 235 (Id 1113) collects corpses (`this.possible_corpses += triggerer;`), HagBossDetonateDead (`monster_detonate_dead_area`, 2000 ms fuse, IceCorpse_Explode.ao) explodes them | action | `0x1c8`; three 9-cell circles exploding after 2 s round the player | gap: the corpses it picks and the explosions at them (the GEAL's target rule, columns `_2` … `_5`, is not decoded) |
| GAHagBossIcicleCleave, GSCarrionCroneIceNova, HagBossSummonWolves, EGCarrionCroneMinionKill | in her GrantedEffects; no clip of hers or row of the others names them | — | not used | gap: which action the server's AI ties them to is not in the client |
| Phase two at 80 % | HagBoss.ot's shared state `raising_wolves` | state | set on entering | built, threshold a guide's (maxroll) |

The spears' and the revive wave's `0x1f9` run inside her current action (flag `0x10`: the Actor handler `0x14215b000`
skips its "can start" check and `0x141e5d780` runs the action at once: Actor `+0x350`, action `+0x3c8` `0x141981970`
→ its event handler `+0x200`, then ends it); the handler detaches the action with index 1 (`0x14215b733`), and the
projectiles' clone takes the counter's 2. Every boss and monster skill record now also carries its
`skill_behaviour_variation` (and art and hit-effect variations): GeometryAttack's base constructor `0x141998e60`
(stat `0x1733` at `0x141998ee5`), ExecuteGEAL's `0x1419d5190` (`0x1419d51fe`, the Id as text) and MoveDaemon's
`0x141ce8780` look their row up by it, so a part started without it had no row (`Game_POE2_SKILL_VARIATION_STATS`, on).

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
- The hit radius at a trigger point (GeometryAttack / GeometrySpell rows not decoded), the mortar parts' flight time
  (the kit's 40 cells/s).
- Origin 3's locator (a point of the boss's rig: taken as its cell), origin 6, the stat-scaled rows (the Rust King's
  cascades and combos), the rows that follow the caster's speed (the Putrid Wolf's icicles).
- The body moves of charges, leaps and teleports (the boss stays where the server has it).
- Which empty action triggers which GeometryTrigger or SpawnObject skill when the data does not link them (the
  Druid's pods, the Putrid Wolf's moonbeams, Beira's spears and revive wave): server AI.
- A daemon's motion (MoveDaemon's columns, read by the server only; Beira's `speed_up` / `speed_down` factors) and an
  ExecuteGEAL's target rule (Beira's corpse detonation).
