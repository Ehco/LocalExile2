# PoE2 monster skills: how each one's effect is delivered

Every skill a regular monster can use with `Game_POE2_MONSTER_SKILLS=1` (the 303 GrantedEffects entries of
`data/poe2/monster-skills.json`, 123 varieties), by how its effect reaches the screen and what the server sends for it.
Steam build 26744644, 2026-12-01. The table is generated: `python scripts/re/poe2/monster_skill_delivery.py` (with
`POE2_BUNDLES`; it mirrors `Poe2MonsterSkills.MoveOf`). The client findings behind it are in PORTING-POE2.md, "Hit timing
from animation data": *Released effects* and *Monster projectiles and other delivered effects*.

## The delivery kinds

| Delivery | Who draws it | What the server sends | Status |
|---|---|---|---|
| melee | the client's swing clip | `0x1c8` (target the player), `0x1cd` + damage at the clip's contact | built, hit timed by the clip |
| projectile | the client, from the `0x1c8` (`Projectile.ot`: `BaseEvents { no_serialise = true }`; ProjectileAction OnContact `0x141b190f0`) | the skill's record carries its stat set and projectile count (without them the client's volley fires nothing: PORTING-POE2.md, "Why no monster projectile was drawn"); `0x1c8` at the player's cell; its own copy of the client's volley (count, fan, range, cell steps, touch: `Poe2MonsterVolley`), each projectile's hit sent only when it touches the player, naming its clone (kind 0x31, the action's sequence, index 2 + k) | built; drawing not yet seen live |
| mortar | the client (MonsterMortar `0x141beb230`, its shell the MonsterMortar row named by `skill_behaviour_variation`) | the record carries the stat set and `skill_behaviour_variation` (the shell row); `0x1c8`; each shell of the volley lands at its fan point at the contact + its flight / the shell's speed, its area hit named like a projectile's (PORTING-POE2.md, "Projectile count and monster projectile flight") | built; the Flesh Larva's shell was not drawn before the record stats, not yet seen since |
| released effect | the server (DelayedBlast: the client only preloads the MiscAnimated) | the `.ao` as a PermanentServerEffect at the target (`0x2f7`), the hit at its contact, `0x2fa` at its end | built (the Vile Hag, 8ded32b) |
| ground effect | the server (a GroundEffect object) | wave 81's ground object, with `Game_POE2_GROUND_EFFECTS=1` | built behind the switch |
| cast area | the client plays the cast and what its class draws (Geometry*, EffectDriven*, TriggerBeam, MoveDaemon, UtulaRemoteSlam …) | `0x1c8`; a circle hit at the clip's contact; the record carries `skill_behaviour_variation` (2026-12-04, `Game_POE2_SKILL_VARIATION_STATS`): the GeometryAttack / GeometrySpell base `0x141998e60`, ExecuteGEAL `0x1419d5190` and MoveDaemon `0x141ce8780` find their row by it, so before it they had none | the hit lands; the class's own drawing and its true shape (cones, lines, beams) are not traced, and whether the server must place any of it is not known (UtulaRemoteSlam preloads MiscAnimated art like DelayedBlast). A MoveDaemon's daemon is a monster the server moves (Beira's frost waves: Agents/docs/poe2-act1-bosses.md) |
| spawned object | the server creates it (0x2f7): SpawnObject row (by `skill_behaviour_variation`) → MiscObjects (`SOTwigMonsterVinePod` 98 → TwigMonsterPod, `SOAzmeriPictBowSpore` 109 → AzmeriPictBowPodExplode, `FungalCascadeSpawn` 1003 → FungalMine1–3; Beira's `SOCarrionCroneIceSpike` 1044 → CarrionCroneIceSpike, triggered by her GeometryTrigger spike fields). Every SpawnObject row has `+0x4d` = 2, which the client's spawn check `0x141afa320` refuses (its client flag `0x1445e25c5`): the client never places these itself; the object is a networked type like any other (Positioned first, as for every type) | the objects at the trigger points (the boss framework, `Act1BossScripts.TriggeredSpawns`; the kits, `InstanceSessionPoe2.KitSpawns`), each removed when its default clip ends | built for Beira's two spike fields (GeometryTrigger 508 / 519), the Fungal Proliferator's FungalCascade (row 351: a line, origin 6, six mushrooms 8 cells apart) and the Skeleton Spriggans' vine pod (TriggerBeam row 54: one pod per contact at the beam's end, the target location); `Game_POE2_SPAWNED_OBJECTS=0` turns them off. Gaps: the Cultist Archer's spores (where the server drops them is not in the client), the mushrooms' burst and the pod's explosion timing (server AI) (PORTING-POE2.md, *Spawned objects of the regular monsters*) |
| summon | the server (dormant children woken, `0x2f7`) | `0x1c8`, the children's wake | built |
| body move | the client's action and the server's estimate | `0x1c8`; a teleport `0x1dd` | built |
| curse | the client's cast | `0x1c8` only | the curse is not applied |
| action | the cast only (howls, taunts, stance changes) | `0x1c8` (or nothing: not used) | built |

The player's own minions (`*PlayerSummoned`) appear in the file but fight through `InstanceSessionPoe2.MinionSkills.cs`,
not a kit.

## Every skill

| Monster | Skill | Role | ActiveSkills (client class) | Delivery | Server | Status |
|---|---|---|---|---|---|---|
| Blood Carrier (`BloodCarrier1`) | `LivingBloodGroundLarger` | death | `monster_cast_ground_effect` (CastGroundEffect) | ground effect | on death: circle round the corpse + ground | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Blood Carrier (`BloodCarrier1`) | `LivingBloodBurstLarger` | death | `geometry_spell` (GeometrySpell) | cast area | on death: circle round the corpse | server circle at the contact; the class's own drawing not traced |
| Blood Carrier (`BloodCarrier1`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Blood Collector (`BloodCollector1__`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Blood Collector (`BloodCollector1__`) | `LivingBloodGroundMedium` | death | `monster_cast_ground_effect` (CastGroundEffect) | ground effect | on death: circle round the corpse + ground | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Blood Collector (`BloodCollector1__`) | `MASExtraAttackDistance20` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Courtesan (`BloodCourtesan1`) | `LivingBloodGroundSmall` | part | `monster_cast_ground_effect` (CastGroundEffect) | ground effect | part of a move | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Courtesan (`BloodCourtesan1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Courtesan (`BloodCourtesan1`) | `CourtesanBloodBurstBeam` | move | `empty_action_spell` (EmptyActionSpell) | ground effect (its part) | action (no damage) | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Courtesan (`BloodCourtesan1`) | `CourtesanBloodSpearAreaOfEffect` | part | `geometry_spell` (GeometrySpell) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Courtesan (`BloodCourtesan1`) | `CourtesanBloodSpearEmptyAction` | move | `empty_action_spell_2` (EmptyActionSpell2) | cast area (its part) | area (spell) | server circle at the contact; the class's own drawing not traced |
| Courtesan (`BloodCourtesan1`) | `CourtesanBloodSpear` | part | `geometry_projectiles_spell` (GeometryProjectiles) | projectile | part of a move | client-drawn; server hits as part of a move |
| Courtesan (`BloodCourtesan1`) | `CourtesanBloodSpear2` | part | `geometry_projectiles_spell` (GeometryProjectiles) | projectile | part of a move | client-drawn; server hits as part of a move |
| Courtesan (`BloodCourtesan1`) | `CourtesanBloodSpear3` | part | `geometry_projectiles_spell` (GeometryProjectiles) | projectile | part of a move | client-drawn; server hits as part of a move |
| Blood Cretin (`BloodCretin1`) | `LivingBloodGroundSmall` | death | `monster_cast_ground_effect` (CastGroundEffect) | ground effect | on death: circle round the corpse + ground | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Blood Cretin (`BloodCretin1`) | `LivingBloodBurstSmall` | death | `geometry_spell` (GeometrySpell) | cast area | on death: circle round the corpse | server circle at the contact; the class's own drawing not traced |
| Blood Cretin (`BloodCretin1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Bone Stalker (`TombStalker1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Bone Stalker (`TombStalker1`) | `GATombStalkerConeSlam` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bone Stalker (`TombStalker1`) | `TombStalkerLeapSlam` | move | `leap_slam` (LeapSlam) | body move | dash | moves the monster (estimate / 0x1dd) |
| Bramble Hulk (`BrambleHulk1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Bramble Hulk (`BrambleHulk1`) | `BrambleHulkSlam` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Bramble Hulk (`BrambleHulk1`) | `BrambleHulkAllyEnrage` | move | `execute_geal` (ExecuteGEAL) | cast area | action (no damage) | the action plays; nothing else to deliver |
| Bramble Hulk (`BrambleHulk1`) | `BrambleHulkSlamLeap` | move | `dash_attack_to_target` (DashAttackToTarget) | body move | dash | moves the monster (estimate / 0x1dd) |
| Bramble Hulk (`BrambleHulk1`) | `BrambleHulkSlamTriggered` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Cultist Brute (`PictBigMale`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Brute (`PictBigMale`) | `MeleeAtAnimationSpeedAzmeriBigPictSweep` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Brute (`PictBigMale`) | `GAAzmeriPict2HFabricationSlam` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Cultist Archer (`PictFemaleBow`) | `MeleeAtAnimationSpeedBow` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Archer (`PictFemaleBow`) | `AzmeriPictBowRainOfSpores` | move | `rain_of_spores` (RainOfSpores) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Cultist Archer (`PictFemaleBow`) | `MPWAzmeriPictBowSnipe` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Cultist Archer (`PictFemaleBow`) | `SOAzmeriPictBowSpore` | part | `spawn_object` (SpawnObject) | spawned object | part of a move | gap: the object is not spawned |
| Cultist Archer (`PictFemaleBow`) | `GAAzmeriVirulentPod` | part | `geometry_spell` (GeometrySpell) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Cultist Daggerdancer (`PictFemaleDaggerDagger`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Witch (`PictFemaleStaff`) | `MPSAzmeriPictStaffProj` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Cultist Witch (`PictFemaleStaff`) | `MPSAzmeriPictStaffProj2` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Cultist Witch (`PictFemaleStaff`) | `AzmeriPictStaffTeleport` | move | `teleport_no_los` (Teleport) | body move | teleport (0x1dd) | moves the monster (estimate / 0x1dd) |
| Cultist Witch (`PictFemaleStaff`) | `CGEAzmeriPictStaffSwampGround` | move | `monster_cast_ground_effect_location` (CastGroundEffect) | ground effect | action (no damage) | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Cultist Warrior (`PictMaleAxe`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Warrior (`PictMaleAxe`) | `EASAzmeriPictMaleEffigy` | move | `empty_action_spell` (EmptyActionSpell) | action | not used (no damage, no cooldown) | not used by the server |
| Cultist Warrior (`PictMaleAxeAxe`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Warrior (`PictMaleAxeAxe`) | `AzmeriPictMaleDetonateDead` | move | `monster_detonate_dead_area` (MonsterDetonateDeadArea) | cast area | detonate dead (circle at a corpse) | server circle at the contact; the class's own drawing not traced |
| Cultist Warrior (`PictMaleAxeDagger`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Warrior (`PictMaleAxeDagger`) | `AzmeriPictMaleDetonateDead` | move | `monster_detonate_dead_area` (MonsterDetonateDeadArea) | cast area | detonate dead (circle at a corpse) | server circle at the contact; the class's own drawing not traced |
| Cultist Warrior (`PictMaleAxeShield`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Cultist Warrior (`PictMaleAxeShield`) | `AzmeriPictMaleDetonateDead` | move | `monster_detonate_dead_area` (MonsterDetonateDeadArea) | cast area | detonate dead (circle at a corpse) | server circle at the contact; the class's own drawing not traced |
| Rotting Crow (`CrowCarrion`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Maw Demon (`PaleFrog1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Maw Demon (`PaleFrog1`) | `PaleFrogShieldCharge` | move | `shield_charge` (ShieldCharge) | body move | dash | moves the monster (estimate / 0x1dd) |
| Fungal Proliferator (`FungusZombieFungalmancer`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Proliferator (`FungusZombieFungalmancer`) | `FungalCascade` | move | `geometry_trigger` (GeometryTrigger) | cast area | action (no damage) | the action plays; nothing else to deliver; its part `FungalCascadeSpawn`'s objects created by the server (KitSpawns) |
| Fungal Proliferator (`FungusZombieFungalmancer`) | `FungalCascadeSpawn` | part | `spawn_object` (SpawnObject) | spawned object | part of a move | server creates the objects (KitSpawns, placed by `FungalCascade`); removed at their default clip's end |
| Fungal Zombie (`FungusZombieLarge`) | `FungusZombieCausticOnDeathLarge` | death | `monster_cast_ground_effect` (CastGroundEffect) | ground effect | on death: circle round the corpse + ground | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Fungal Zombie (`FungusZombieLarge`) | `FungusZombieExplodeOnDeathLarge` | death | `geometry_spell` (GeometrySpell) | cast area | on death: circle round the corpse | server circle at the contact; the class's own drawing not traced |
| Fungal Zombie (`FungusZombieLarge`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Zombie (`FungusZombieMedium`) | `FungusZombieCausticOnDeathMedium` | death | `monster_cast_ground_effect` (CastGroundEffect) | ground effect | on death: circle round the corpse + ground | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Fungal Zombie (`FungusZombieMedium`) | `FungusZombieExplodeOnDeathMedium` | death | `geometry_spell` (GeometrySpell) | cast area | on death: circle round the corpse | server circle at the contact; the class's own drawing not traced |
| Fungal Zombie (`FungusZombieMedium`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Gargoyle Demon (`GargoyleGolemRed`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Skulking Ghoul (`Ghoul`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Ghoul Commander (`GhoulCommander`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Ghoul Commander (`GhoulCommander`) | `GhoulCommanderVomit` | move | `effect_driven_spell` (EffectDrivenSpell) | cast area | area (spell) | server circle at the contact; the class's own drawing not traced |
| Ghoul Commander (`GhoulCommander`) | `GhoulCommanderDash` | move | `dash_attack_to_target` (DashAttackToTarget) | body move | dash | moves the monster (estimate / 0x1dd) |
| Ghoul Commander (`GhoulCommander`) | `GhoulCommanderHowl` | move | `execute_geal` (ExecuteGEAL) | cast area | not used (no damage, no cooldown) | not used by the server |
| Vile Hag (`UrchinHag1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Vile Hag (`UrchinHag1`) | `ReviveUrchin` | move | `necromancer_revive_skeleton` (ReviveSkeleton) | action | not used | not used by the server |
| Vile Hag (`UrchinHag1`) | `UrchinCollectorDelayedBlast` | move | `delayed_blast` (DelayedBlast) | released effect | area (ranged) + released effect | server places the effect; hit at its contact (8ded32b) |
| Vile Hag (`UrchinHag1`) | `HagRaiseDeadAoE` | move | `execute_corpse_geal` (ExecuteGEAL) | cast area | not used | not used by the server |
| Infernal Hound (`HellhoundPlayerSummoned`) | `MinionMelee` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Flesh Larva (`HuhuGrubLarvaeEmerge1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Flesh Larva (`HuhuGrubLarvaeRanged1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Flesh Larva (`HuhuGrubLarvaeRanged1`) | `HuhuGrubLarvaeMortar` | move | `monster_mortar` (MonsterMortar) | mortar | mortar | client-drawn; server shot timed at the contact, hit names the action's clone |
| Flesh Larva (`HuhuGrubLarvaeRanged1`) | `HuhuGrubRangedStanceChange` | move | `empty_action_spell` (EmptyActionSpell) | action | not used | not used by the server |
| Death Knight (`DeathKnight1`) | `DeathKnightSlamEAA` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Death Knight (`DeathKnight1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Death Knight (`DeathKnightNecropolis`) | `DeathKnightSlamEAA` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Death Knight (`DeathKnightNecropolis`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Death Knight (`DeathKnightNecropolisElite`) | `DeathKnightSlamEAA` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Death Knight (`DeathKnightNecropolisElite`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Death Knight (`DeathKnightNecropolisElite`) | `GADeathKnightOverheadslamforward` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Death Knight (`DeathKnightNecropolisElite`) | `GADeathKnightOverheadslam` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryAxeAxe`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenaryAxeIncin`) | `MeleeAtAnimationSpeedFire` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenaryAxe__`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenaryCrossbow`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenaryCrossbow`) | `MPWInfectedMercenarySnipe` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Decrepit Mercenary (`InfectedMercenaryCrossbow`) | `MPWInfectedMercenaryMinigun` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Decrepit Mercenary (`InfectedMercenaryCrossbow`) | `BurstShotArmourPiercingBoltMonster` | move | `fragmentation_rounds` (CrossbowBurstShot) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryCrossbow`) | `BurstShotIncendiaryBoltMonster` | move | `incendiary_shot` (CrossbowBurstShot) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryCrossbow`) | `RapidShotIncendiaryBoltMonster` | move | `rapid_shot` (CrossbowRapidShot) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryCrossbow`) | `GAInfectedMercIncendiaryBoltImpact` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryCrossbowIncin`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenaryCrossbowIncin`) | `BurstShotIncendiaryBoltMonster` | move | `incendiary_shot` (CrossbowBurstShot) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryCrossbowIncin`) | `RapidShotIncendiaryBoltMonster` | move | `rapid_shot` (CrossbowRapidShot) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryCrossbowIncin`) | `MPWInfectedMercenarySnipeIncin` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Decrepit Mercenary (`InfectedMercenaryCrossbowIncin`) | `GAInfectedMercIncendiaryBoltImpact` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Decrepit Mercenary (`InfectedMercenaryMaulIncin`) | `MeleeAtAnimationSpeedFire` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenarySword`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenarySwordSword_`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Decrepit Mercenary (`InfectedMercenarySwordTorchIncin`) | `MeleeAtAnimationSpeedFire` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Bramble Ape (`BrambleMonkey1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Skullslinger (`PitifulFabrication01`) | `MPWAzmeriPitifulFabricationSkullThrow` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Ribrattle (`PitifulFabrication02`) | `AzmeriFabricationDespair` | move | `despair` (ChaosWeakness) | curse | curse (action only) | action only; the curse is not applied |
| Ribrattle (`PitifulFabrication02`) | `AzmeriFabricationTemporalChains` | move | `temporal_chains` (TemporalChains) | curse | curse (action only) | action only; the curse is not applied |
| Ribrattle (`PitifulFabrication02`) | `AzmeriFabricationEnfeeble` | move | `enfeeble` (Enfeeble) | curse | curse (action only) | action only; the curse is not applied |
| Spinesnatcher (`PitifulFabrication03_`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Porcupine Crab (`QuillCrab`) | `QuillCrabSpikeBurstEmptyAction` | move | `empty_action_attack` (EmptyActionAttack) | projectile (its part) | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Porcupine Crab (`QuillCrab`) | `QuillCrabSpikeBurst` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Porcupine Crab (`QuillCrab`) | `QuillCrabSpikeShrapnelAudio` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Porcupine Crab (`QuillCrab`) | `QuillCrabSpikeShrapnel` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Porcupine Crab (`QuillCrabBig`) | `QuillCrabSpikeBurstEmptyAction` | move | `empty_action_attack` (EmptyActionAttack) | projectile (its part) | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Porcupine Crab (`QuillCrabBig`) | `QuillCrabSpikeBurst` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Porcupine Crab (`QuillCrabBig`) | `QuillCrabSpikeShrapnelAudio` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Porcupine Crab (`QuillCrabBig`) | `QuillCrabSpikeShrapnel` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab Matriarch (`QuillCrabBigPoisonElite`) | `QuillCrabSpikeBurstEmptyAction` | move | `empty_action_attack` (EmptyActionAttack) | projectile (its part) | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Venomous Crab Matriarch (`QuillCrabBigPoisonElite`) | `QuillCrabSpikeBurstPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab Matriarch (`QuillCrabBigPoisonElite`) | `QuillCrabSpikeShrapnelAudioPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab Matriarch (`QuillCrabBigPoisonElite`) | `QuillCrabSpikeShrapnelPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab Matriarch (`QuillCrabBigPoisonElite`) | `CGEQuillCrabCausticGround` | part | `monster_cast_ground_effect_location` (CastGroundEffect) | ground effect | part of a move | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Venomous Crab Matriarch (`QuillCrabBigPoison_`) | `QuillCrabSpikeBurstEmptyAction` | move | `empty_action_attack` (EmptyActionAttack) | projectile (its part) | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Venomous Crab Matriarch (`QuillCrabBigPoison_`) | `QuillCrabSpikeBurstPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab Matriarch (`QuillCrabBigPoison_`) | `QuillCrabSpikeShrapnelAudioPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab Matriarch (`QuillCrabBigPoison_`) | `QuillCrabSpikeShrapnelPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab (`QuillCrabPoison`) | `QuillCrabSpikeBurstEmptyAction` | move | `empty_action_attack` (EmptyActionAttack) | projectile (its part) | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Venomous Crab (`QuillCrabPoison`) | `QuillCrabSpikeBurstPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab (`QuillCrabPoison`) | `QuillCrabSpikeShrapnelAudioPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Venomous Crab (`QuillCrabPoison`) | `QuillCrabSpikeShrapnelPoison` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Rabid Dog (`RabidDog`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Raging Spirit (`RagingSpiritPlayerSummoned`) | `MinionMeleeStep` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Risen Arbalest (`RisenArbalest__`) | `RisenArbalestRainOfArrows` | move | `rain_of_arrows` (RainOfArrows) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Risen Arbalest (`RisenArbalest__`) | `RisenArbalestSnipe` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Risen Arbalest (`RisenArbalest__`) | `EmptyActionAttackArbalestMultiShot` | move | `empty_action_attack` (EmptyActionAttack) | projectile (its part) | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Risen Arbalest (`RisenArbalest__`) | `RisenArbalestMultiShot` | part | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | part of a move | client-drawn; server hits as part of a move |
| Risen Arbalest (`RisenArbalest__`) | `RisenArbalestBasicProjectile` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Scarecrow Beast (`ScarecrowBeast`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Scarecrow Beast (`ScarecrowBeast`) | `DTTScarecrowLeap` | move | `dash_attack_to_target` (DashAttackToTarget) | body move | dash | moves the monster (estimate / 0x1dd) |
| Scarecrow Beast (`ScarecrowBeast`) | `EASScarecrowCrowStorm` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Scarecrow Beast (`ScarecrowBeast`) | `GAScarecrowLeapSlam` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Scarecrow Beast (`ScarecrowBeast`) | `GAScarecrowComboAttack1` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Scarecrow Beast (`ScarecrowBeast`) | `GAScarecrowComboAttack2` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Scarecrow Beast (`ScarecrowBeast`) | `GAScarecrowBeastBlade` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Scarecrow Beast (`ScarecrowBeast`) | `CrowScarecrowCrows` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Tendril Sentinel (`TendrilSentinel1__`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Tendril Sentinel (`TendrilSentinel1__`) | `WalkEmergeBetrayal` | part | `walk_emerge` (WalkEmerge) | body move | part of a move | moves the monster (estimate / 0x1dd) |
| Tendril Sentinel (`TendrilSentinel1__`) | `MASExtraAttackDistance12` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Tendril Sentinel (`TendrilSentinel1__`) | `EmptyActionAttackOssuaryWitchLance` | move | `empty_action_attack` (EmptyActionAttack) | cast area (its part) | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Tendril Sentinel (`TendrilSentinel1__`) | `OssuaryWitchLance` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Tendril Sentinel (`TendrilSentinel1__`) | `OssuaryWitchRemoteHandSlam` | move | `utula_remote_slam` (UtulaRemoteSlam) | cast area | area (ranged) | server circle at the contact; the class's own drawing not traced |
| Bone Crawler (`BoneConstructPlayerSummoned`) | `MinionMelee` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Bone Crawler (`BoneConstructPlayerSummoned`) | `DATTBoneConstructPlayerSummoned` | move | `dash_attack_to_target` (DashAttackToTarget) | body move | dash | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Bone Crawler (`BoneConstructPlayerSummoned`) | `GABoneConstructPlayerSummoned` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Eternal Knight (`SkeletalKnight`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Eternal Knight (`SkeletalKnight`) | `SkeletalKnightCleave` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Eternal Knight (`SkeletalKnight`) | `GASkeletalKnightShieldBash` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Eternal Knight (`SkeletalKnight`) | `MPSSkeletalKnightShieldProjectile` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Eternal Knight (`SkeletalKnight`) | `GASkeletalKnightShieldBashImpact` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Knight-Gaunt (`SkeletalReaper`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Knight-Gaunt (`SkeletalReaper`) | `EASSkeletalReaperSubmerge` | move | `empty_action_spell` (EmptyActionSpell) | action | action (no damage) | the action plays; nothing else to deliver |
| Knight-Gaunt (`SkeletalReaper`) | `GASkeletalReaperEmergeReap` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Dread Servant (`SkeletonGolemancer`) | `SSMBoneGolemancerSkeletons` | move | `summon_specific_monsters_on_target` (SummonSpecificMonsters) | summon | summon | wakes dormant children (0x2f7) |
| Dread Servant (`SkeletonGolemancer`) | `GSSkeletonTornadoWave` | move | `geometry_spell` (GeometrySpell) | cast area | not used (no damage, no cooldown) | not used by the server |
| Dread Servant (`SkeletonGolemancer`) | `MPSSkeletonMancerBasicProj` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Dread Servant (`SkeletonGolemancer`) | `GSSkelemancerGhostflameImpact` | part | `geometry_spell` (GeometrySpell) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Dread Servant (`SkeletonGolemancer`) | `SkelemancerSkelenado` | part | `monster_spark` (Spark) | projectile | part of a move | client-drawn; server hits as part of a move |
| Ancient Ezomyte (`RustedSoldierBow`) | `MeleeAtAnimationSpeedBow` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Ancient Ezomyte (`RustedSoldierBow`) | `MPWMonsterLightningArrow` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Ancient Ezomyte (`RustedSoldierBow`) | `GSMonsterLightningArrow` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Ancient Ezomyte (`RustedSoldierCrossbow`) | `MeleeAtAnimationSpeedBow` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Ancient Ezomyte (`RustedSoldierCrossbow`) | `MPWMonsterLightningArrow` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Ancient Ezomyte (`RustedSoldierCrossbow`) | `GSMonsterLightningArrow` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Ancient Ezomyte (`RustedSoldierOneHandSword`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Ancient Ezomyte (`RustedSoldierOneHandSwordShield`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Rattler (`GraveSkeletonBow`) | `MeleeAtAnimationSpeedBow` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Rattler (`GraveSkeletonCasterFire`) | `MPSBasicSkeletonProjectileFire` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Risen Rattler (`GraveSkeletonCasterFire`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Rattler (`GraveSkeletonCasterLightning`) | `MPSBasicSkeletonProjectileLightning` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Risen Rattler (`GraveSkeletonCasterLightning`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Rattler (`GraveSkeletonOneHandSwordShield`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Rattler (`GraveSkeletonOneHandSword__`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Rattler (`GraveSkeletonUnarmed`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Rattler (`FungalSkeletonOneHandSword`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Rattler (`FungalSkeletonOneHandSwordShield`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Rattler (`FungalZombieOneHandSword`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Rattler (`FungalZombieOneHandSwordShield`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Skeletal Sniper (`SkeletonArcherPlayerSummoned`) | `MinionMeleeBow` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Sniper (`SkeletonArcherPlayerSummoned`) | `GasShotSkeletonSniperMinion` | move | `sniper_gas_shot` (SniperGasShot) | cast area | area (slam at reach) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Arsonist (`SkeletonArsonistPlayerSummoned`) | `FireBombSkeletonMinion` | move | `fire_grenade` (Grenade) | mortar | not used (no damage, no cooldown) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Arsonist (`SkeletonArsonistPlayerSummoned`) | `DestructiveLinkSkeletonBombadierMinion` | move | `bombadier_destructive_link` (BombadierDestructiveLink) | cast area | area (slam at reach) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Brute (`SkeletonBrutePlayerSummoned_`) | `MinionMeleeStep` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Brute (`SkeletonBrutePlayerSummoned_`) | `BoneshatterBruteMinion` | move | `boneshatter_minion` (TraumaStrike) | cast area | area (slam at reach) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Brute (`SkeletonBrutePlayerSummoned_`) | `ShatteringRoarSkeletalBruteMinion` | move | `brute_warcry` (BruteWarcry) | action | action (no damage) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Cleric (`SkeletonClericPlayerSummoned_`) | `HealSkeletonClericMinion` | move | `add_buff_to_target` (AddBuffToTarget) | action | not used (no damage, no cooldown) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Cleric (`SkeletonClericPlayerSummoned_`) | `ResurrectSkeletonClericMinion` | move | `revive_minion` (ReviveMinion) | action | not used | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Cleric (`SkeletonClericPlayerSummoned_`) | `DoLiterallyNothing` | part | `do_nothing` (DoNothing) | action | part of a move | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Frost Mage (`SkeletonFrostMagePlayerSummoned`) | `FrostBoltSkeletonMageMinion` | move | `skeleton_mage_minion_frostbolt` (Fireball) | projectile | area (spell) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Frost Mage (`SkeletonFrostMagePlayerSummoned`) | `IceArmourSkeletonMageMinion` | move | `apply_rimeshield` (ApplyRimeshield) | action | action (no damage) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Reaver (`SkeletonReaverPlayerSummoned`) | `MinionMeleeStep` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Reaver (`SkeletonReaverPlayerSummoned`) | `EnrageSkeletonReaverMinion` | move | `reaver_add_enrage_buff` (AddBuffToTarget) | action | action (no damage) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Storm Mage (`SkeletonStormMagePlayerSummoned_`) | `ArcSkeletonMageMinion` | move | `arc` (Arc) | cast area | area (spell) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Storm Mage (`SkeletonStormMagePlayerSummoned_`) | `DeathStormSkeletonStormMageMinion` | move | `death_storm` (DeathStorm) | cast area | area (spell) | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Skeletal Warrior (`SkeletonWarriorPlayerSummoned`) | `MinionMeleeStep` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
| Wretched Rattler (`RetchSkeletonOneHandSword`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Wretched Rattler (`RetchSkeletonOneHandSwordShield`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Bloom Serpent (`BloomSerpentEmerge1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Bloom Serpent (`BloomSerpentEmerge1`) | `SnakeFlowerManProjectile` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Wheelbound Hag (`SpinningWheelHag`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Hungering Stalker (`Stalker`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Hungering Stalker (`Stalker`) | `MeleeStalkerDoubleStrike` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Hungering Stalker (`Stalker`) | `TauntStalker` | move | `execute_geal` (ExecuteGEAL) | cast area | action (no damage) | the action plays; nothing else to deliver |
| Bramble Rhoa (`BrambleRhoa`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Bramble Rhoa (`BrambleRhoa`) | `BrambleRhoaTableCharge` | move | `table_charge` (TableCharge) | body move | dash | moves the monster (estimate / 0x1dd) |
| Bramble Rhoa (`BrambleRhoa`) | `MeleeAtAnimationSpeedStonebackRhoaFeet` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Enforcer (`CorruptedEliteBloater`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Enforcer (`CorruptedEliteBloater`) | `MAASCountEnforcerPullBite` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Enforcer (`CorruptedEliteBloater`) | `EGCountsEnforcerPull` | move | `execute_geal` (ExecuteGEAL) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Iron Enforcer (`CorruptedEliteBloater`) | `EASCountEnforcerPullFail` | move | `empty_action_spell` (EmptyActionSpell) | action | not used (no damage, no cooldown) | not used by the server |
| Iron Enforcer (`CorruptedEliteBloater`) | `GACountsGuardBloaterTentacleHit` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Iron Sharpshooter (`CorruptedEliteRanger_`) | `MPACountsGuardSpike` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Iron Sharpshooter (`CorruptedEliteRanger_`) | `EAACountsGuardRangedBarrage` | move | `empty_action_attack` (EmptyActionAttack) | action | area (slam at reach) | server circle at the contact; what the action fires is not traced |
| Iron Sharpshooter (`CorruptedEliteRanger_`) | `MDIronSniperLaser` | move | `move_daemon` (MoveDaemon) | cast area | area (spell) | server circle at the contact; the class's own drawing not traced |
| Iron Sharpshooter (`CorruptedEliteRanger_`) | `GSIronSniperLaserDamage` | part | `geometry_spell` (GeometrySpell) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Iron Sharpshooter (`CorruptedEliteRanger_`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Spearman (`CorruptedEliteSpear_`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Spearman (`CorruptedEliteSpear_`) | `MAASCountGuardSpearCombo` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Spearman (`CorruptedEliteSpear_`) | `DTTCountsGuardSpearLeap` | move | `dash_to_target` (DashToTarget) | body move | dash | moves the monster (estimate / 0x1dd) |
| Iron Spearman (`CorruptedEliteSpear_`) | `GACountsGuardLeapAttack1` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Iron Spearman (`CorruptedEliteSpear_`) | `GACountsGuardLeapAttack2` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Iron Spearman (`CorruptedEliteSpear_`) | `MAASLeapAttack` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Guard (`CorruptedEliteToothy`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Guard (`CorruptedEliteToothy`) | `GSIronGuardToothZone` | move | `geometry_spell` (GeometrySpell) | cast area | area (spell) | server circle at the contact; the class's own drawing not traced |
| Iron Thaumaturgist (`CorruptedEliteGuard`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Iron Thaumaturgist (`CorruptedEliteGuard`) | `GPSCourtGuardFireball` | move | `geometry_projectiles_spell` (GeometryProjectiles) | projectile | not used (no damage, no cooldown) | not used by the server |
| Iron Thaumaturgist (`CorruptedEliteGuard`) | `MPSCorruptedCourtGuardFireball` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Iron Thaumaturgist (`CorruptedEliteGuard`) | `EDSCorruptedMageFlamethrower` | move | `effect_driven_spell` (EffectDrivenSpell) | cast area | area (spell) | server circle at the contact; the class's own drawing not traced |
| Skeleton Spriggan (`TwigMonster`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Skeleton Spriggan (`TwigMonster`) | `SOTwigMonsterVinePod` | part | `spawn_object` (SpawnObject) | spawned object | part of a move | server creates the objects (KitSpawns, placed by `TBTwigMonsterPodBeam`); removed at their default clip's end |
| Skeleton Spriggan (`TwigMonster`) | `GSTwigMonsterVinePod` | part | `geometry_spell` (GeometrySpell) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Skeleton Spriggan (`TwigMonster`) | `TBTwigMonsterPodBeam` | move | `trigger_beam` (TriggerBeam) | cast area | area (spell) | server circle at the contact; the class's own drawing not traced; its part `SOTwigMonsterVinePod`'s objects created by the server (KitSpawns) |
| Skeleton Spriggan (`TwigMonsterCaster`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Skeleton Spriggan (`TwigMonsterCaster`) | `SOTwigMonsterVinePod` | part | `spawn_object` (SpawnObject) | spawned object | part of a move | server creates the objects (KitSpawns, placed by `TBTwigMonsterPodBeam`); removed at their default clip's end |
| Skeleton Spriggan (`TwigMonsterCaster`) | `GSTwigMonsterVinePod` | part | `geometry_spell` (GeometrySpell) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Skeleton Spriggan (`TwigMonsterCaster`) | `TBTwigMonsterPodBeam` | move | `trigger_beam` (TriggerBeam) | cast area | area (spell) | server circle at the contact; the class's own drawing not traced; its part `SOTwigMonsterVinePod`'s objects created by the server (KitSpawns) |
| Vile Imp (`MeleeUrchin1`) | `UrchinSlingProjectile` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Vile Imp (`MeleeUrchin1`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Vile Imp (`MeleeUrchin1`) | `UrchinLeapGeometryAttack` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Vile Imp (`MeleeUrchin1`) | `DTTUrchinKid` | move | `dash_to_target` (DashToTarget) | body move | dash | moves the monster (estimate / 0x1dd) |
| Vile Imp (`SlingUrchin1`) | `UrchinSlingProjectile` | move | `monster_projectile_weapon` (MonsterProjectileWeapon) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Vile Imp (`SlingUrchin1`) | `MeleeAtAnimationSpeedComboTEMP` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Vile Imp (`SlingUrchin1`) | `UrchinLeapGeometryAttack` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Voracious Werewolf (`WerewolfMoonClan1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Pack Werewolf (`WerewolfPack1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Pack Werewolf (`WerewolfPack1`) | `WerewolfPackHowlEAS` | move | `empty_action_spell` (EmptyActionSpell) | action | action (no damage) | the action plays; nothing else to deliver |
| Werewolf Prowler (`WerewolfProwler1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Werewolf Prowler (`WerewolfProwler1`) | `WerewolfProwlerHowlEAS` | move | `empty_action_spell` (EmptyActionSpell) | action | action (no damage) | the action plays; nothing else to deliver |
| Werewolf Prowler (`WerewolfProwler1`) | `MeleeAtAnimationSpeed2` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Tendril Prowler (`WerewolfProwlerRed1`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Tendril Prowler (`WerewolfProwlerRed1`) | `WerewolfProwlerHowlEAS` | move | `empty_action_spell` (EmptyActionSpell) | action | action (no damage) | the action plays; nothing else to deliver |
| Tendril Prowler (`WerewolfProwlerRed1`) | `MeleeAtAnimationSpeed2` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Wolf (`FungalWolf1_`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Rotten Wolf (`RottenWolf1_`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Rotten Wolf (`RottenWolf1_`) | `TauntWolfRespond` | move | `empty_action_spell` (EmptyActionSpell) | action | action (no damage) | the action plays; nothing else to deliver |
| Frost Wraith (`WraithSpookyCold`) | `SpookyWraithProjectileCold` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Frost Wraith (`WraithSpookyCold`) | `SpookyWraithProjectileExplosionCold` | part | `geometry_spell` (GeometrySpell) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Frost Wraith (`WraithSpookyCold`) | `GraveyardSpookyGhostExplode` | move | `geometry_spell` (GeometrySpell) | cast area | area (spell) | server circle at the contact; the class's own drawing not traced |
| Frost Wraith (`WraithSpookyCold`) | `GraveyardGhostDashToTarget` | move | `dash_to_target` (DashToTarget) | body move | dash | moves the monster (estimate / 0x1dd) |
| Frost Wraith (`WraithSpookyCold`) | `GraveyardGhostDashToTargetFar` | move | `dash_to_target` (DashToTarget) | body move | dash | moves the monster (estimate / 0x1dd) |
| Lightning Wraith (`WraithSpookyLightning`) | `SpookyGhostLightningBounce` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Undertaker (`CoffinWretch1`) | `CoffinWretchBabySoulrend1` | move | `monster_soulrend` (MonsterSoulrend) | projectile | not used (no damage, no cooldown) | not used by the server |
| Undertaker (`CoffinWretch1`) | `CoffinWretchBabySoulrend2` | move | `monster_soulrend` (MonsterSoulrend) | projectile | not used (no damage, no cooldown) | not used by the server |
| Burdened Wretch (`StatueWretch`) | `BurdenedWretchSlam` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Burdened Wretch (`StatueWretch`) | `BurdenedWretchSlamCloseRange` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BurdenedWretchSlamUnique` | move | `geometry_attack` (GeometryAttack) | cast area | area (slam at reach) | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam2` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam3` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam4` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam5` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam6` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam7` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Bearer of Penitence (`StatueWretchElite`) | `BearerOfPenitenceSlam8` | part | `geometry_attack` (GeometryAttack) | cast area | part of a move | server circle at the contact; the class's own drawing not traced |
| Burning Dead (`BurnedLumberjackOneHandAxe_`) | `MeleeAtAnimationSpeedFire` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Burning Dead (`BurnedLumberjackUnarmed`) | `MeleeAtAnimationSpeedFire` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Rotting Guard (`CourtGuardZombieAxe`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Rotting Guard (`CourtGuardZombieUnarmed`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieGoodScythe_`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieGoodScythe_`) | `MASExtraAttackDistance4` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieGood_`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieGood_`) | `MASExtraAttackDistance4` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieMedium`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieMediumHoe`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieSkinny`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Risen Farmhand (`FarmerZombieSkinny`) | `MASExtraAttackDistance4` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Fungal Artillery (`FungalArtillery1__`) | `FungalArtilleryMortar` | move | `monster_projectile_spell` (MonsterProjectileSpell) | projectile | projectile | client-drawn; server shot timed at the contact, hit names the action's clone |
| Fungal Artillery (`FungalArtillery1__`) | `FungalArtilleryFungalGroundFromMortar` | part | `monster_cast_ground_effect_location` (CastGroundEffect) | ground effect | part of a move | server ground object (Game_POE2_GROUND_EFFECTS=1) |
| Lumbering Dead (`LumberingDrownedDryOneHandAxe`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Lumbering Dead (`LumberingDrownedDryOneHandAxePhysics__`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Lumbering Dead (`LumberingDrownedDryUnarmed`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Lumbering Dead (`LumberingDrownedDryUnarmedPhysics`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Drowned (`LumberingDrownedOneHandAxe`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Drowned (`LumberingDrownedOneHandAxePhysics`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Drowned (`LumberingDrownedUnarmed`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Drowned (`LumberingDrownedUnarmedPhysics`) | `MeleeAtAnimationSpeed` | move | `melee` (Melee) | melee | melee | hit at the clip's contact |
| Raised Zombie (`PlayerSummonedZombie_`) | `MinionMeleeStep` | move | `melee` (Melee) | melee | melee | the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit |
