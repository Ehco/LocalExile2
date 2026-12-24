# Late bosses: from record to place

What the server does with the bosses of Act 4, the interludes, the trials and the pinnacle arenas. Traced on Steam build
27491293 with a private stage, generated levels and a private `bosses-late.json`. Nothing here was seen in a live client.

A late boss needs four things, each of which can fail alone:

1. **An area the Gateway serves.** `Game_POE2_LATER_ACTS=1` serves the `G4_`, `G6_` and `G3_10` areas,
   `Game_POE2_ENDGAME=1` the arenas in `EndgameMaps`. `Sanctum_1` to `Sanctum_4`
   are served by neither.
2. **A place.** With `Game_POE2_BOSSES=1` the Gateway takes the room points named exactly `mapboss`, then the
   `BossRoomMinimapIcon` objects. Without one it logs `no spot for …: not placed`.
3. **A variety it can write.** The boss must be in `monster-varieties.json` with components the server writes.
4. **A script.** `RegisterLate` makes one from `bosses-late.json`, keeps a script that is already registered and skips a record
   without a move to pick. Such a boss, and without that file every boss with no script of its own, plays the moves of `bosses.json` in one phase.

## Samples

Seed 1. "Usable move" is the first of the first phase.

| Area | Boss Id (under `Metadata/Monsters/`) | Script, moves per phase | Usable move | Without `bosses-late.json` | Placement | Result |
|---|---|---|---|---|---|---|
| `G4_7` (Act 4) | `Bird2/MutantBird2NOUltimatum` | late: 19, 20, 23 | `EAAMutantBirdVomitPeck` | 29 moves | `mapboss` | created |
| `G4_4_2` (Act 4) | `YamaBoss/YamaBoss` | late: 6, 9, 12, 14 | `MeleeAtAnimationSpeedChaos` | 18 moves | `mapboss` | **not created**: its components include `InteractionAction`, `NPC` and `MinimapIcon` |
| `G6_2` (interlude) | `Asala/AsalaDreamBoss` | late: 16 | `MAASAsalaSwordCombo` | 29 moves | `mapboss` | created |
| `G3_10` (trial) | `Ultimatum/ChimeraUltimatumBoss__` | late: 12 | `GAChimeraBossGroundslam` | 24 moves | **none**: the room's point is `mapboss4` | not placed, like the area's other three bosses |
| `MapUberBoss_Monolith` (pinnacle) | `AtlasBosses/DemonClawBoss/DemonClawBoss` | late: 12, 22 | `MPSDemonClawBossFireball` | 49 moves | `mapboss` | **not created**: no variety record |

Of the other bosses, `SirenMonster/SirenBoss` (`G4_3_2`) and `RitualWendigo/RitualWendigoBoss` (`MapUberBoss_Ritual`) also have
components the server does not write. "Created" means that the server can build the monster object, not that the fight was played.

## Missing records

- By default the generator leaves out `bosses-late.json`. Use `install_data.py --late-bosses` to stage the late scripts.
- `monster_varieties.py` leaves out the bosses of map areas (`boss_varieties`). The pinnacle arenas are map areas, so 25 of
  their 28 bosses have no variety, and `POE2_LATER_ACTS=1` does not add them.

## Fallback

Of 409 late records 396 get a script and 13 have no move to pick. Only one of the 13 has an
area: the Core of the Blight, in two maps. The fallback plays every skill `bosses.json` counts as a move, so it has more moves than the
late script, and no phases or adds.

## Missing room points

These areas have a boss point under another name and no icon, so nothing is placed (seed 1):

| Point | Areas |
|---|---|
| `mapboss1` | `MapMothersoul_Female`, `MapMothersoul_Male` and their `_Quest` areas, `MapUberBoss_IronCitadel`, `MapUberBoss_IronCitadel_Quest`, `RitualLeagueBoss` |
| `mapboss1`, `mapboss2` | `ChayulaLeague_TowerBoss`, `MapUberBoss_StoneCitadel`, `MapUberBoss_StoneCitadel_Quest` |
| `mapboss4` | `G3_10` |
| `mapbossWG`, `mapboss1WG` | `ExpeditionSubArea_OlrothBoss`, `ExpeditionLeagueBoss`; `MapUberBoss_JadeCitadel` |
| `force:mapboss` | `ExpeditionSubArea_MedvedBoss` |

`G4_11_2` (`mapbossWG`), `G4_3_2` and `G6_3` (`force:mapboss`) place their boss at the icon. `G4_11_2` has one place for three
listed bosses, the stages of one fight. What the suffixes, the numbers and `force:` mean is not known, so the server does not
use these points yet. Some seeds of some areas cannot be generated at all
([level generation](re/011-level-generation.md#seeds-that-stop-the-generator)).

## Repeat the check

`BossesLateScriptsPoe2Tests` needs no private data. For the samples, follow the
[private data guide](poe2-1.0.md#generate-a-private-trial-dataset) and include `--late-bosses`
when generating a fresh stage. The generator verifies `data/poe2/bosses-late.json` and records
it in the stage manifest. Set `LE2_STAGE` to that folder before running the Gateway tests.
Without this file, the placement tests still run and the script cases skip.
