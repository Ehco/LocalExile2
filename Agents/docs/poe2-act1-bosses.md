# PoE2 Act 1 bosses: how each skill reaches the client

Every Act 1 boss of `data/poe2/bosses.json` (WorldAreas G1_* `Bosses_MonsterVarietiesKeys`, the King in the Mists and the
phase forms), each skill its script uses, how the data and the client deliver it, what the server sends, and its status.
Steam build 26744644, 2026-12-04. Code: `src/GameServer.Core/Protocol/Instance/Bosses/BossesAct1.cs`
(`Act1BossScripts`), `GeometryTriggerPoe2.cs`, `InstanceSessionPoe2.Bosses.cs`, `BossBodyMovesPoe2.cs` and
`InstanceSessionPoe2.BossBodyMoves.cs`; tests `BossesAct1Poe2Tests`, `Act1BossDeliveryPoe2Tests`,
`GeometryTriggerPoe2Tests`, `BeiraSkillDeliveryPoe2Tests`, `BossBodyMovesPoe2Tests`. The framework is PORTING-POE2.md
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
| stance / emerge | the client's basic action | `0x1c8` with the ActionTypes basic-action id (wave 89); an Emerge keeps the woken monster busy for its Emerge clip |
| body move | the client's DashToTarget / Teleport action moves the boss (lockstep, from the `0x1c8`) | the `0x1c8` (a teleport's target cell is its end, no target object); the server's estimate follows with no walk message, the circle or line hit lands where the boss lands (`Game_POE2_BOSS_BODY_MOVES`, on; "Body moves" below) |
| bar / phase | BossBase.ot's StateMachine | `0x2f9`: `boss_life_bar`, `first_aggro`, `disable_life_bar` on a reset, the script's states; `dead` at the death |

The phase thresholds are not in the client (the `.ais` AI files are server-side and not in the bundles; ActiveSkills
`AIFile` / `AiScript` name them; no stat, MonsterVarieties column or `.ot` handler of an Act 1 boss tests its life: the
`.ot` files' only life reads are `GlobalAudioParamEvents life_percent_param`, the music): every threshold below is a
guide's (maxroll, poe2wiki) or ours, as the script says. What the data does give is how each phase change looks: the
stance its ACT names, the action whose clip is the transformation and the events in it (below, per boss). The fight's
start is BossBase.ot's
`CTS1BossFightStart` (GrantedEffects 2735, every boss's `"starting"` skill) for a boss created in a stance of its own;
the death plays the `.ot`'s `on_death` lines on the client from `dead` and the Life component.

Status words: **built** (sent as the data says), **built, ours** (sent, a number in it is ours), **action only** (the
clip plays; what the skill triggers is not delivered), **gap**.

## The Bloated Miller (G1_1, level 1)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| SwollenMillerMeleeCombo2 / Slap / Backhand / TrampleCombo | `melee` (DoubleStrike, HeavyStrike, Backstab, DualStrike) | action | melee at the clip's contact (TrampleCombo a 15-cell circle round him) | built |
| SwollenMillerSlam | `geometry_attack`, GroundSlam (slam_01 contact 1803 ms), melee_range_+ 45 | action | a 45 × 6 line | built, ours (shape) |
| SwollenMillerChargeNear / Far | `shield_charge` (ActionTypes ShieldCharge), no Animation; `shield_charge_extra_distance` 0 / 25 / 50, `base_movement_velocity_+%` 69 | body move | a line hit; the boss is not moved | gap: its start, stop and speed are measured ("Live client" below), the server does not follow them |
| TCSwollenMillerChargeEnraged | `table_charge` (TableCharge), ChargeStart | body move | a line hit | gap: measured ("Live client" below), not followed; its side step is not decoded |
| GTSwollenMillerZombieSummon | `geometry_trigger` 492 → SSMMillerZombieHoardSpawn (alternate_minion 1046, 1 each), SummonMinion (get_angry_01 contact 928 ms) | summon at trigger points | ten Drowned over 2 s from the contact, a random turn round him (direction 7), 25–70 cells out, a refused point drawn again (retry) | built (10 adds) |
| Enrage | ChangeToStance2 (SwollenMiller.act `ChangeToStance2 = get_angry_01`; stance2: `movement_speed` 386.4 against 175, Run `run_01`) at 50 % | stance | basic action | built, threshold ours |

### Charge measurements (BOSS-03)

On 24 December 2026, the [server test](../../tests/GameServer.Core.Tests/BossBodyMovesPoe2Tests.cs)
isolated each scripted move with a stationary player and one sample per millisecond. A second
run substituted the private PoE2 1.0 **Steam build 27643583** boss table for the synthetic one.
The arena, monster stats, forced stun and input remained controlled. Both runs started each
action at 250 ms with the Miller at (200,200). Contact means the first loss of player life
relative to that action. The actor IDs below come from the staged table.

| Effect | Fixture row | 27643583 row / actor skill ID | Player cell | Clear | Wall behind player | Wall before player | Heavy stun or death |
|---|---:|---|---|---:|---:|---|---|
| SwollenMillerChargeNear | 8209 | 8220 / 259 | (218,200) | 800 ms | 800 ms | No hit | No hit |
| SwollenMillerChargeFar | 8211 | 8222 / 268 | (240,200) | 800 ms | 800 ms | No hit | No hit |
| TCSwollenMillerChargeEnraged | 3280 | 3285 / 276 | (232,200) | 1000 ms | 1000 ms | No hit | No hit |

Previously all three scripted charges dealt damage through the solid column at x = 209
and while the Miller was heavy-stunned. The server now checks the straight route to the
player at contact and cancels the queued charge on heavy stun. A wall at x = 209 or one
cell before the player stops damage. A wall one cell behind the player allows the original
hit. Separate heavy stun and death controls interrupt the wind-up at +200 ms.

The boss remained at (200,200) at each damaging contact. At +1100 ms it was at (203,200)
on clear and blocked routes and (200,200) for both interruptions. The line fallback has no
landing event. These last positions reflect subsequent movement.

Run `dotnet test tests/GameServer.Core.Tests -c Release --filter FullyQualifiedName~Sample_Miller --logger "console;verbosity=detailed"`
for the synthetic cases. To repeat the comparison in a disposable checkout, replace the
fixture's `Poe2Bosses.Parse` call with `Poe2Bosses.Load` of the private stage's
`data/poe2/bosses.json`. Match each skill by effect name because the row numbers differ.

#### Reading the server trace

With the optional Gateway combat recorder enabled via `Game_POE2_MEASURE_DIR`, the
`run` header reports the protocol profile and the build declared in the monster animation
file. A missing stamp stays null. Earlier Gateway traces always named build 26744644.
Neither header establishes the build of a connected client.

Match `boss_charge_start` to `boss_charge_check` by encounter, actor, skill and action
sequence. The first row gives the starting cell, aim and planned contact time in seconds.
The second gives both positions at the check, life lost and any refusal (`blocked` or
`interrupted`). A fight that ends before the check may have only the first row. A null
landing means the server has no landing event. Keep this distinct from the boss position
at contact. Check the final dropped-event count before interpreting an absent row.

#### Riverbank seed 1

On 24 December 2026, the [Gateway regression](../../tests/GameServer.Gateway.Tests/RealWorldPoe2TestsMiller.cs)
generated the Riverbank from Steam build 27643583 (tile hash 3935790039). The server placed
the Miller at the map boss point (1247,1204) with the level 1 monster, skill, hit and animation
records. It isolated one charge per run. Each stationary player position was reachable from
the entrance. In the blocked cases an obstacle in the generated terrain interrupted the
direct route. The test added no walls.

| Charge | Clear target | Hit message and life loss after start | Blocked target | Blocked result |
|---|---|---:|---|---|
| Near | (1240,1187) | 800 ms | (1243,1186) | No hit or life loss |
| Far | (1231,1167) | 800 ms | (1287,1208) | No hit or life loss |
| Enraged | (1238,1173) | 1000 ms | (1241,1173) | No hit or life loss |

All six actions began at 250 ms. The boss stayed at the starting cell through each damaging
contact. The server recorded no landing. At +1100 ms the boss was at (1246,1203) except in
the blocked Far case, where it was at (1249,1204). These were simulated sessions with
direct player placement. The "clear" targets are clear for a walking player only: the live
client stops the Miller's wider body on all three routes (next section). The Far blocked
target (1287,1208) lies on the exit to the Clearfell Encampment and cannot be used live.

With [private data](poe2-1.0.md#generate-a-private-trial-dataset) and `LE2_STAGE` set, run
`dotnet test tests/GameServer.Gateway.Tests -c Release --filter FullyQualifiedName~Miller_charges_on_the_generated --logger "console;verbosity=detailed"`.

#### Live client

Measured on 25 December 2026 with the 1.0.0c client, **Steam build 27491293**, in a closed
loopback network with a disposable save. The Riverbank was seed 1 with the Miller at
(1247,1204). A private test build of the server placed him and the player, then started one
charge through the normal `StartMove`. The boss's position was read from the client's own
object about every 35 ms. Times count from the server's `0x1c8`. Each position is the
body's centre, so the middle of cell 1247 is 1247.5. The rows are 8209 (Near), 8211 (Far)
and 3280 (Enraged), actor skill IDs 259, 268 and 276. The client draws no contact event the
reader could see: "stop" is the last movement of the body. Except where stated the skill
record carried no charge stats, which is what the server sends.

| Charge | Player | Distance | Moves from | Stops at | Boss at stop | To player | Server's hit |
|---|---|---:|---:|---:|---|---:|---:|
| Near | (1237,1204) | 10 | 1037 ms | 1072 ms | (1246.4,1204.5) | 8.9 | 800 ms |
| Near | (1229,1204) | 18 | 795 ms | 1064 ms | (1239.5,1204.5) | 10.0 | 800 ms |
| Far | (1222,1204) | 25 | 821 ms | 1493 ms | (1233.0,1204.5) | 10.5 | 800 ms |
| Far, twice | (1207,1204) | 40 | 811, 815 ms | 2381, 2387 ms | (1218.6,1204.5) | 11.1 | 800 ms |
| Enraged | (1215,1204) | 32 | 825 ms | 1560 ms | (1226.3,1204.5) | 10.8 | 1000 ms |
| Enraged | (1197,1204) | 50 | 795 ms | 2232 ms | (1207.9,1204.5) | 10.4 | 1000 ms |
| Near, blocked | (1240,1187) | 18 | 815 ms | 1120 ms | (1244.9,1199.7) | 13.0 | 800 ms |
| Near, blocked, twice | (1243,1186) | 18 | 805, 819 ms | 1076, 1091 ms | (1246.3,1198.5) | 12.3 | none |
| Far, blocked | (1231,1167) | 40 | 811 ms | 1109 ms | (1243.9,1197.0) | 32.0 | 800 ms |
| Far, blocked | (1238,1173) | 32 | 823 ms | 1095 ms | (1245.2,1198.5) | 25.9 | 800 ms |
| Enraged, blocked, twice | (1241,1173) | 32 | never | – | (1247.5,1204.5) | 31.6 | none |
| Enraged, side step, twice | (1238,1173) | 32 | 54, 60 ms | 2628, 2631 ms | (1236.1,1184.0) | 10.7 | 1000 ms |
| Enraged, side step | (1232,1173) | 34 | 56 ms | 1862 ms | (1236.7,1184.8) | 12.0 | 1000 ms |
| Far, heavy stun at 0.4 s | (1207,1204) | 40 | never | – | (1247.5,1204.5) | 40 | none |
| Enraged, heavy stun at 0.4 s | (1197,1204) | 50 | never | – | (1247.5,1204.5) | 50 | none |
| Far, heavy stun at 1.1 s | (1207,1204) | 40 | 813 ms | 1147 ms | (1238.4,1204.5) | 30.9 | 800 ms |
| Enraged, heavy stun at 1.1 s | (1197,1204) | 50 | 814 ms | 1147 ms | (1237.0,1204.5) | 39.5 | 1000 ms |

The last column is the time the server schedules, not a sample from these runs: "none"
where its own route check (any walkable cell) or the stun refuses the hit.

- **Start**: the body leaves about 0.8 s after the action, in the charge's first clip.
- **Contact**: it stops 10 to 11 cells from the player, centre to centre.
- **Obstacles**: it stops at the last cell on the straight line whose walk map value is at
  least the Miller's object size, 5. A walkable cell is not enough. Four blocked routes
  agree within about a cell. `BossBodyMovesPoe2.ChargeStop` and its tests hold this rule and
  the contact distance.
- **Speed**: about 31 cells/s until 1.0 s, then 16 cells/s (Near, Far) or 26.5 (Enraged).
- **Table charge**: with the straight way blocked it may first walk sideways for about a second
  and then charge, or not move at all. The server sent no walk message in between. How the
  client picks its way is not decoded.
- **Interruption**: a heavy stun in the wind-up prevents the movement. One during the charge
  stops the body at the next sample.

Two further runs, 12 charges, sent the skill's own stats in the record. The shield charges on clear ground:

| Stats sent | Charge | Distance | Stops at | Landing |
|---|---|---:|---:|---|
| `shield_charge_extra_distance`, `shield_charge_continue_past_target` | Near | 18 | 1770 ms | on the player's cell |
| the same | Far | 25 | 5551 ms | 58 cells past the player |
| the same and `movement_velocity_+permyriad` 6900 | Near | 18 | 1463 ms | on the player's cell |
| the same | Far | 25, 40 | 3812, 4378 ms | 58 cells past the player |

The third stat raises the loop to about 27 cells/s; `base_movement_velocity_+%` does nothing
there. The Far row's extra distance is 50, so 8 of the 58 cells are unexplained. These stats
change nothing for Enraged's stop. **No capture shows whether an official server sends them.**

**The server differs from this client**: it deals the hit at a fixed 0.8 or 1.0 s at any
distance (1.6 s before contact for Far at 40 cells), also where the client's body cannot
reach the player, and leaves the boss at his starting cell. This investigation did not change that.

**Missing samples**: build 27643583 with a live client; MediumNear (8210) and the plain table
charge (3279), which the script does not use; a moving player; the client's own contact
event; any official server session. The Far landing without the speed stat at 40 cells was
cut off by the next sample.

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
| MudBurrowerEpicBurrowNoRetarget | `teleport` (Teleport, no `skill_behaviour_variation`), Teleport = submerge_emerge_01 (contact 1200 ms) | body move | `0x1c8` aimed at the player's cell at the cast, no target object; the estimate on that cell from the contact; a 16-cell circle there | built (circle ours; its 2.2 s ours: the clip's `geotrigger` is at 3000 ms) |
| MudBurrowerBurrowSpam | `minotaur_burrow` (MinotaurBurrow) | body move | a circle at the player | gap: MinotaurBurrow not decoded; no untargetable time (the clip's `stop_collidable` / `start_collidable`) |
| GAMudBurrowerHeadSlam | `geometry_attack`, GroundSlam | action | a cone | built, ours (shape) |
| MudBurrowerGoopGT | `geometry_trigger` 355 → MPAMudBurrowerGoopSmallBall (14 waves, one per contact of spit_epic_01) | triggered projectiles | a 45-cell cone | gap: origin 6 (ahead by row +0x40) is not decoded |
| Start of the fight | `create_untransitioned` hides him; boss.arm's `mapboss` is at the arena's edge, 76 cells from its middle | Emerge3, then Transitionable 2 | at 85 cells (so by the middle), arena 155 cells; he does not walk (`immobile`), the NoRetarget burrow reaches any cell of it | built, ours (distances) |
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

WorldAreas names him three times for the Red Vale. The server remembers each one's death by itself, but places none yet:
the generated level (1.0, seeds 1-12) has no `mapboss` point and no boss icon. Its three `Encounter_*` rooms each have a
`1_5/Objects/TheRustKingInert` point beside the obelisk instead. How he comes out of the obelisk is open.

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
| DTTHusbandDash | `dash_attack_to_target`, ShadowDash = dash_slice_01 (leave_ground 766, hit_ground 934 ms), 46–64 cells, `walk_emerge_extra_distance` −11 | body move | the dash followed; a 5-cell line from where he left to the player's cell then, at hit_ground | built (width ours) |
| Asinia's GSWifeMonsterBoneCone, EASWifeMonsterDelayedBlast | spells | action | a cone / three circles | built, ours |
| GTWifeMonsterUnstableProj | `geometry_trigger` 507 → MMSWifeMonsterSpiritMortar, explode_01 (first contact 2500 ms) | triggered mortars | thirty `0x1f9` over 1.2 s at random turns round her 6–72 cells out, a 6-cell hit where each lands | built, ours (radius, flight speed) |
| GTWifeMonsterBoneWall | `geometry_trigger` 511 → SSMWifeMonsterBoneWall (38 walls round the player) | summon at trigger points | a 9-cell circle | gap: the 38 walls (8 adds) |
| Spirits at 75 % | `spirits` state | state | set | built, threshold a guide's |

## The Crowbell (G1_11, level 10)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| Melee swipes, slashes, combos (and the bell's) | `melee` | action | melee | built |
| CrowbellDoubleSlamEAA / BellSlamEAA / SlamWaveEAA / BellWhirlEAA | `empty_action_attack*` (their TriggerGA parts have no GeometryTrigger row) | action | circles / lines | built, ours |
| DTTCrowbellLeapSlam | `dash_to_target`, LeapSlam = leapslam_01 (leave_ground 736, hit_ground 1306 ms), `walk_emerge_extra_distance` −7 | body move | the leap followed; a 12-cell circle where he lands, at hit_ground | built (radius ours) |
| CrowbellBellCharge | `shield_charge`, `shield_charge_extra_distance` 30 | body move | a line hit | gap: ShieldCharge |
| The bell at 50 % | ChangeToStance3 (CrowBell.act stance3 "no enrage, with bell", `grabbing_bell_01`), `with_bell` | stance + states | sent; the bell's moves (stance3's keys) | built, threshold ours. Stance2 ("enrage, no bell": `enrage_01`, the *Enraged moves) is not used: when the real fight enters it is server AI. The type is not creatable yet (SectorEvents) |

## The King in the Mists (G1_12, level 11) and the treant

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MPSVoodooKing2/3SpellProjectile | `monster_projectile_spell` | projectile | the shot | built (drawing: projectile agent) |
| GTVoodooKingVineCascade | `geometry_trigger` 535: a line, no part (null key) | action | a cone ×0.75 | action only: the row triggers nothing the server could use |
| GAVoodooKingVineSlam | `geometry_attack`, GroundSlam | action | a 14-cell circle | built |
| GPSVoodooKingBugBomb | `geometry_projectiles_spell` | projectile | a 12-cell circle | built, ours |
| EASVoodooKingSummonEffigy / DeathAuraEffigy | `empty_action_spell` | summon | totems woken | built |
| VoodooKingTeleport | `teleport_no_los` (Teleport), teleport_01 (contact 704 ms), `teleport_additional_distance_between_self_and_target` 15 | body move | `0x1c8` aimed at his new cell, no target object; the estimate there from the contact | built; the cell is ours (the player's distance + 15, away from the player: the AI is server-side) |
| VoodooKingDashForward / Back / Left / Right, hexes | `empty_action_spell` (move_fwd … 500 ms: a clip MoveEvent) | body move / curse | not used | gap: the clips' MoveEvents are not followed |
| The treant at 25 % | his EASVoodooKingBecomeATree (morph_01, 10466 ms; the .ot's TransformIntoTreant line) with the treant's Emerge (morph_01 on VoodooKingBoss3.ao, 10466 ms) | transform | his action, `bb_visible` / `bb_collidable` 0, the treant woken with its Emerge and busy for it | built, threshold a guide's |

## The Executioner (G1_13_2, level 13)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MAASExecutionerBoss / ShortRange / TriggerSlam | `melee` | action | melee / a 60-cell line ×3.3 | built, ours (line) |
| GAExecutionerMegaSlam, EASExecutionerGuillotineDrop, EAAExecutionerLeapSlam | `geometry_attack` / empty actions | action | circles | built, ours |
| ExecutionerChannelledSlam | `supercharged_slam`, no Animation | channel | a 16-cell circle at 3 s | gap: the channel's stages and end clip (`channel_skill_end_animation_duration_override_ms` 1866) |
| EAAExecutionerSummonTaunt | `empty_action_spell`, Taunt | summon | minions woken | built |
| "I grow impatient!" at 50 % | EASExecutionerChangeTo2h (WeaponBuff = 1h_to_2h_taunt_01, 2033 ms; GuillotineExecutioner.act has no two-handed stance: stance2 is his pre-emerge stance, stance3 the leap's end) | action | the action, no stance change | built, threshold ours |

## Candlemass, the Living Rite (G1_15, level 15)

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| MeleeAtAnimationSpeedFire, MAASManorGargoyleSweep / Cleave | `melee` | action | melee / cone / line | built |
| DTTManorGargoyleLeapSlam | `empty_action_attack`, LeapSlam = leap_slam_01 (`leave_temp` 1899, `hit_temp` 2233 ms) | body move | a circle | gap: an empty action moves only by its clip's MoveEvents, not followed |
| EASManorGargoyleFlameBreath | `empty_action_spell` | action | six cone hits | built, ours |
| GTManorGargoyleProjectileBarrage | `geometry_trigger` 500 (a line along target − caster, centred on the player: 140 × 100 cells, √ distance, jitter 15) → MMSManorGargoyleCandleProjectile, crouch_forward_01's 20 contacts | triggered mortars | four `0x1f9` per contact (80), a 7-cell spell hit where each lands | built, ours (radius, flight speed) |

## Count Geonor and Geonor, the Putrid Wolf (G1_15, level 15)

**Rooms.** Ogham Manor has no `mapboss` point, only the two rooms' minimap icons, each in the folder of its boss
(`Metadata/Monsters/Gargoyle/GargoyleBoss/Objects/BossRoomMinimapIcon`, `Metadata/Monsters/Baron/Objects/BossRoomMinimapIcon`;
Steam build 27491293, seeds 1-3). The level lists Candlemass's first, `bosses.json` Geonor first and the wolf second.
Handed out in order, Geonor stood in Candlemass's room, the wolf awake in his and Candlemass nowhere. `Poe2Bosses.Assign`
keeps a boss out of another's room: each has its own, and the wolf only comes from Geonor. The `Game_POE2_QUEST_KILLS`
shortcuts follow the same rule (his room gives the wolf's flags).

**The change into the wolf.** `EASBaronBossHumanTransformToCorruptWolf` and the wolf's Emerge start together. His `.ot`
handles `removed` 1 with RemoveCollidability, DisableRendering and PauseAnimation, but leaves him targetable: the client
went on aiming at the invisible Geonor, whom the server lets take no damage, and the wolf in the same place was never
hit. The `hidden_monster` buff changed nothing. So his object is removed (`0x2fa`, `LeaveFight`) at `remove_me`
(3434 ms), and a reset creates it again. BossBase.ot has no handler for `boss_life_bar` 0, so his bar stayed beside the
wolf's; `disable_life_bar` 1 hides it.

**The end of the fight.** A death in the wolf phase, or leaving the arena for longer than its reset takes, puts the wolf
back and starts again with Geonor. The wolf's death finishes him too (`FinishFirstForm`, the King in the Mists as well):
otherwise a later Resurrect at Checkpoint brought him back at full life, and the next entry to the instance placed him
again.

**Seen live** (Steam build 27491293, both fights on, kill shortcuts and packs off; the bosses' life lowered in a private
copy of the data, the player put into the arena because the boss elevator is not served). Geonor turned at a third of
his life; the wolf's object came at once, his went 3.4 s later, and every later attack named the wolf. One bar at a
time. The change set no kill flag. After a death in the wolf phase Geonor was back with full life and the second fight
ran to the end. The wolf's death set `G1_15BaronBossKilled` and `IronCountKilled` once, dropped the loot and moved the
quest on to the Hooded One; entering the same instance again placed neither form. The King in the Mists was not checked:
his clip has no `remove_me`, and his first form's object stays.

**Open.** At half life (`moonlight` 1) the wolf's `.ot` puts its moonlight at the closest
`Metadata/MiscellaneousObjects/ArenaMiddle`, which the server does not send: the client logs "Expression passed to
function gave an empty result" once and the fight goes on.

| Skill | Data | Delivery | Server | Status |
|---|---|---|---|---|
| CTS1BossFightStart | BossBase.ot starting effect | intro action | at aggro (his `.ot` plays "No noose this time") | built (his GEAL pre-fight sequence: another agent) |
| TCBaronBossHumanImpale | `table_charge`, ChargeStart / Charge (`movespeed_1370u`) / ChargeEnd | body move | a line hit | gap: TableCharge |
| GABaronHumanEpicThrust, EAABaronHumanLacerateSlam | attacks / empty actions (GTBaronHumanFrostWallL/R: no part) | action | lines / cones | built, ours |
| His wolf form: EASBaronWolfLeapMid / Long / Long2, EAABaronWolfBloodTeleSlam, EAABaronWolfBloodBallDash, EASBaronWolfWerewolfSummon, DTTBaronWolfBloodPortalIn / Out | keys of BaronHumanFormWolf.act only (Flurry, TempestFlurry, Teleport, SpellAreaOfEffect, SummonMinion, DodgeLeft / Right); MonsterShapeShift Id 7 turns BaronBossHumanForm into BaronBossHumanFormWolf through his `transform` skills (BaronBossShapeShiftToWolf / FromWolf, ActionTypes Transform; EASBaronBossHumanShapeshiftToWolf, cd 40 s, plays the same clip) | shapeshift | not used: his human ACT has none of these keys | gap: the Transform action (factory `0x1414e9b20`) is not decoded |
| DTTBaronBossCorruptWolfJump (the Putrid Wolf) | `dash_to_target`, DodgeForward = attack_jump_01 (leave_ground 1066, hit_ground 1499, dash_slash 1540 ms), `leap_slam_minimum_distance` 25, `walk_emerge_extra_distance` −15 | body move | the leap followed (each leap ends 15 cells short of the player); a 15-cell circle at the landing at hit_ground | built (radius: the gap the slash reaches, ours) |
| EAABaronCorruptWolfBloodTeleSlam | `empty_action_attack`, Teleport = blood_teleport_slam_01 (tele_out 1413, tele_in 1540, reappear 2540 ms), state `tele_hide` | body move | a circle at the player | gap: an empty action does not move him; the server's own move is AI |
| The Putrid Wolf's melee, breath, icicles, moonbeams | `melee`, `geometry_spell`, GTBaronBossIcicles (follows speed, no part), EASBaronCorruptWolfMoonbeams (empty action; GTBaronCorruptWolfMoonbeams is not linked to it in the data) | action | cones / circles | built, ours; the icicle objects (SOBaronBossIcicles) and moonbeam points are a gap |
| The wolf at 33 % | his EASBaronBossHumanTransformToCorruptWolf (transform_to_corrupted_wolf_01, 4000 ms: `transform` 1834, `remove_me` 3434 ms) with the wolf's Emerge (the same clip on BaronPhase3.ao, 6800 ms; its root move at 3433 ms against his `remove_me` 3434: the clips start together) | transform | his action; big_wolf_time 2 then 3 (QueueTextAudio: the dialogue pair; `transform_dialogue_option` drawn 1 or 2 at aggro, ours), seen_phase_change 1; the wolf woken at his cell with its Emerge, busy 6.8 s; `removed` 1 at remove_me | built, threshold a guide's |
| Blood Moon at 50 % | `moonlight` | state | sent | built, threshold a guide's |

## Body moves

The client moves a boss for these action classes itself, from the server's `0x1c8` (lockstep); the server only follows
(`BossBodyMovesPoe2`, `Game_POE2_BOSS_BODY_MOVES`, on). Static, build 26744644; `scripts/re/poe2/action_registry.py`
lists every ActionTypes name with its factory (the registry `0x14198dcd0`), `stat_reads.py` the stats a range of code
reads. The event names are matched by their hash (FNV-1, folded `(h >> 16 ^ h) | 0x8000`).

- **DashToTarget / DashAttackToTarget** (factories `0x1413fc770` / `0x141484e90`, vtables `0x1432762a8` /
  `0x14321b560`): the event slot `0x141b0d9e0` starts the move on `leave_ground` (`0xf1d5`) and keeps the time to the
  next `hit_ground` (`0xf2b2`); the start (`0x141b0dfd0`) works out the end (`0x141b0e240`) from the boss's cell and the
  target object's cell at that moment: d = |target − boss| raised to `leap_slam_minimum_distance`, cut to
  `skill_maximum_travel_distance` when not 0, then the vector scaled to d + `walk_emerge_extra_distance` (rounded half
  up, `0x14016cc10`) when the extra is above 0 or d above −extra, else the target itself; a Bresenham walk
  (`0x141b121c0`) stops it at the last accepted cell (the server: its walk map). Distance / time is the speed.
- **Teleport** (`teleport`, `teleport_no_los`; factory `0x1413f8ea0`, vtable `0x1432d8548`): the start (`0x141517c10`)
  keeps the `0x1c8`'s target cell; `skill_behaviour_variation` 2–7 compute other cells (`0x141ae88f0`: behind the target
  by `teleport_additional_distance_between_self_and_target` and both radii, along the facing by
  `leap_slam_minimum_distance` …), none of the Act 1 teleports has one; the first contact (`0x141517420`) sets the
  position. So the server names the end as the target cell and no target object.
- **Record stats**: the client reads these stats from the skill's Actor record only, so a boss skill of these classes
  carries its `leap_slam_minimum_distance`, `skill_maximum_travel_distance`, `walk_emerge_extra_distance` and
  `teleport_additional_distance_between_self_and_target` (`BossBodyMovesPoe2.RecordStats`).
- **Not followed**: ShieldCharge (registered `0x141477c1a`, factory `0x14147adb0`, vtable `0x143230c68`). Its target:
  `0x141c7bc20` keeps the start cell (+0x180 → +0x470) and, when `shield_charge_extra_distance` (`0x1c6`) is not 0,
  moves the action's target cell (+0x150) on along the line by that many cells (the vector × max(0, (extra + d) / d),
  `0x14016cb70`): 0 / 25 / 50 cells for the Miller's Near / MediumNear / Far charges when the record carries the stat
  (measured: 0 for Near, 58 for Far). Its speed
  `0x141a7ee30` = (`movement_velocity_+permyriad` + a per-clip constant) / 10000 × the action speed × the actor's
  `+0x550`, the constants chosen by the charge clip set's name (`0x141c7e1f0`: 525.8, 819.7, 447 …). Its start,
  its stop on contact and at obstacles are measured for the Miller ("Live client" above), not decoded
  (`SetupCollisionCallback`). TableCharge (`0x141477be7`, factory `0x14147acb0`; the Miller's
  and Geonor's charge loops carry a `movespeed_<n>u` event), MinotaurBurrow (`0x1414781d3`), LeapSlam
  (`0x141477c4d`), Transform (`0x1413ebcde`), and the clips' MoveEvents (`MoveEventType` in the `.ao`, `position` in
  units over `time`–`end_time`; the `.ao` reader's case at `0x141d4ec91`): the empty actions that move by their clip
  (the King's dodges, Candlemass's leap, Geonor's charge ends) are not followed.

## What is not derivable from the client

- The phase thresholds and every telegraph time a script gives (the `.ais` files are server-side).
- The mortar parts' flight time (the kit's 40 cells/s). (The hit shape of a GeometryAttack / GeometrySpell part, at a
  trigger point or as a move of its own, is its row's since 2026-12-04, with bosses.json regenerated:
  `Game_POE2_GEOMETRY_HITS`, PORTING-POE2.md, "GeometryAttack and GeometrySpell: the record and the shape"; the "ours
  (shape)" circles, cones and lines in the tables above are then replaced by the row's shape.)
- Origin 3's locator (a point of the boss's rig: taken as its cell), origin 6, the stat-scaled rows (the Rust King's
  cascades and combos), the rows that follow the caster's speed (the Putrid Wolf's icicles).
- Where the AI sends a teleport (the `0x1c8`'s target cell: the King's is ours), and the server-side moves of empty
  actions (the Putrid Wolf's blood teleport slam).
- Which empty action triggers which GeometryTrigger or SpawnObject skill when the data does not link them (the
  Druid's pods, the Putrid Wolf's moonbeams, Beira's spears and revive wave): server AI.
- A daemon's motion (MoveDaemon's columns, read by the server only; Beira's `speed_up` / `speed_down` factors) and an
  ExecuteGEAL's target rule (Beira's corpse detonation).
