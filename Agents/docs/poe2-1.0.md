# PoE2 1.0 and 1.0.1 development

The default PoE2 profile on main is **1.0**. Set `Game_POE2_BUILD=1.0.1` explicitly for the 1.0.1 inventory layout, gamepad controls and skill data.
The [0.5.5 release](https://github.com/Ehco/LocalExile2/releases/tag/v0.5.5) is archived for older installations.
Use separate data directories and disposable saves for each build. Keep the 0.5.5 checkout for regenerating its data.

## What this branch includes

- The corrected [0.5.5 release commit](https://github.com/Ehco/LocalExile2/commit/d89dac53bb497819fa11606cd73f6fd51a1a772b), including the inventory and stash fixes and [@fdarkam's early port](https://github.com/Ehco/LocalExile2/pull/1).
- [@sealils](https://github.com/sealils/LocalExile2/tree/49d4914c4825b6070fb9654db6052d138ce8591e) contributed PR #5 and the following 224 commits covering simulation, bosses, combat, areas and progression. The merge retains that history.
- [@overabstractor](https://github.com/overabstractor/LocalExile2/tree/c70a7e49c576598fd641d34f2182122f5e1f7e7f) contributed the 1.0 message mappings, layouts, stat changes, terrain variant and data tools used here. Their fork covers Steam builds 27347227 and 27353744. This branch leaves out viewer integration, automatic pickup, automatic ground cleanup and the client preparation package.

Both servers run PoE2 only. Leave `Game_CLIENT` unset or set it to `poe2`.
Keep `Game_BIND` on loopback. Local sessions share a development identity.
An unset `Game_POE2_BUILD`, `1.0` and `1.0.0` select 1.0. Use `0.5.5` only for legacy tests.
Leave `Game_POE2_ID_SHIFTS` unset to use the built-in mapping. Both servers print the selected profile at startup.
If using a custom `Game_GATEWAY_PORT`, set it in both environments so the login assignment matches the listener.

## Renly and moving attacks

This release adapts [osmnbtrclk’s PR #8](https://github.com/Ehco/LocalExile2/pull/8) to the Echo build.

- After the Miller quest, choose Renly's reward and place it in an empty backpack cell. The 1.0 client
  uses the same message for reward picks and vendor purchases. The server assigns fresh item IDs across
  windows so a delayed reward click cannot spend gold at the next shop.
- Hold a direction and fire a bow or use Lightning Arrow. The server continues walking during a ranged
  basic attack or a skill marked `UsableWhileMoving`. Turning or stopping preserves the pending shot.
  Explicit movement restrictions take priority. The server still estimates full walk speed between
  position reports, so individual attack slowdowns can cause differences.
- The optional movement helper recognizes the older four-site layouts and the six-site layout on
  Steam build 27491293. The two additional changes address action snapback and the weapon stance after
  area travel. The server never runs this helper automatically. Its `--check` mode is read-only.
  A partial upgrade creates a separate `.before-position-upgrade` backup and preserves the first backup.

**Lightning Arrow walk speed (COMBAT-07).** In the 1.0 server simulation, a Ranger walking east
from (200,200) covered 37 cells in one second with or without a single shot. With identical steering
and no position reports, all 2,501 paired samples per route matched at 1 ms intervals through 2.5 s.
`MovingAttacksPoe2Tests` uses an 800 ms synthetic bow and no clip data. Both runs share the cells below.
The final column gives the projectile spawn, distinct from the archer's cell at release.

| Input | 100 ms | 400 ms | 1 s | Spawn at 400 ms |
|---|---|---|---|---|
| East | (204,200) | (215,200) | (237,200) | (218,200) |
| Turn north at 100 ms | (204,200) | (204,211) | (204,233) | (206,209) |
| Block x ≥ 211 | (204,200) | (210,200) | (210,200) | (210,200) |
| Roll at 200 ms | (204,200) | (216,200) | (244,200) | Cancelled |

After the roll, x went from 264 to 301 between 1.5 and 2.5 s in both runs. Repeating the comparison
with local 1.0 data also gave 10,004 matching cell pairs. The straight shot first appeared at 209 ms
with the archer at (208,200) and the projectile at (215,200). Release timing depends on the data.
These samples measure the server estimate for one skill. A live client's speed may differ.

The contributor reported the live Ranger and reward results. Integration checks used simulated sessions
for the reward, shop, held shots, collision and steering, plus a read-only client layout check.
Run `python -B scripts/re/poe2/test_patch_position.py` to check the helper against synthetic fixtures.

The client exe that ships to an install must carry those patches: run
`python -B scripts/re/poe2/patch_position.py data/poe2/PathOfExileSteam.patched.exe` (six sites: position, echo,
action-lockstep, action-distance, action-never, stance) before copying it into the Steam install as
`PathOfExileSteam_le2.exe`. An unpatched copy rubber-bands on walks and rolls in a straight line.

## Equipment quality (ITEM-05)

See the [weapon and listed-item checks](poe2-weapon-quality.md) for build 27643583.

These are measurements of the 1.0 server. The [graphical client check](poe2-weapon-quality.md#graphical-client-check) shows the same sword values.

| Rarity | Server rule | Armourer's Scrap on a level 30 cuirass | Blacksmith's Whetstone on a level 90 two-handed sword |
| --- | --- | --- | --- |
| Normal | +5 | 0 to 5 | 0 to 5 |
| Magic | +2 | 0 to 2 | 0 to 2 |
| Rare | +1 | 1 to 2 | 0 to 1 |
| Unique | +1 | 1 to 2 | 0 to 1 |

`CraftingPoe2Tests.Armour_quality_spends_one_scrap_per_change_and_survives_a_reload`
uses a synthetic unique and runs each armour case up to 20. Each accepted use spends one Scrap.
The test checks the saved quality and restores a fresh session after every use.
At 19 even a +5 or +2 gain stops at 20. At 20 or on a wand, a Scrap produces no change or save.

The sword column is a separate one-use replay with local 1.0 data, a Corroded Longsword
at the first three rarities and Echo of Kalandra (Primordial Blade) for unique.
Each sword rejected a Scrap, spent one Whetstone and retained its quality after a JSON save and reload.
Neither run establishes the official gains. The client states the 20% maximum but no gain per use, so the
constants stay provisional.

## Summons after a gem change

The server registers the monster rows and levels that socketed gems and uncut gem tiers can reach on area entry.
A cut or upgrade reconciles persistent summons before the next queued spawn. Only the changed slot replaces its
summons. If the new monster definition is missing, the slot stays inactive without reserving Spirit. Unearth
also requires the requested level when the gem specifies one.

[SkillKindsPoe2Tests](../../tests/GameServer.Core.Tests/SkillKindsPoe2Tests.cs) compares a mid-area change with
a fresh entry and checks the missing definition, the other slot's pending summons and Spirit priority.
These are server tests. The client's handling of the expanded area-entry list still needs a live check.

## Reproduce the offline tests

Use the [offline checks](../GettingStarted.md#offline-checks) from a clean checkout. The contributor queue and proof for individual checks are in the [feature tracker](https://ehco.github.io/LocalExile2/).

The [build compatibility matrix](poe2-compatibility.md) lists dated results and untested cases for each Steam build.
The [v1.0.6 test report](../releases/v1.0.6.md#verification) separates offline tests,
private map tests and contributor playtests. Rerun the checks for each change.

[LocalSessionPoe2Tests](../../tests/GameServer.Core.Tests/LocalSessionPoe2Tests.cs) exercises both directions of the
login codec, character listing, Play, area entry, movement, inventory changes and rejoining. It uses synthetic
messages, an in-memory account store and a deterministic area assignment.
[CombatRoutePoe2Tests](../../tests/GameServer.Core.Tests/CombatRoutePoe2Tests.cs) checks that a kill only gives
one reward, a scroll stays on the ground until picked up, and a stash deposit survives rejoining.
[EndgamePoe2Tests](../../tests/GameServer.Core.Tests/EndgamePoe2Tests.cs) uses synthetic monsters and instance memory
to check a town portal out of a map and an Atlas portal back into it. The last target grants completion once across
overlapping visits. A named boss takes priority over other rare targets. Prepared waystone encounters
retain their kills across portals even with `Game_POE2_PROGRESSION_RULES` off.
[AttackEffectsPoe2Tests](../../tests/GameServer.Core.Tests/AttackEffectsPoe2Tests.cs) compares mana leech with
0%, 80% and 100% physical damage conversion. It also checks that supports can prevent guaranteed bleeding and ignite.
[JewelSocketsPoe2Tests](../../tests/GameServer.Core.Tests/JewelSocketsPoe2Tests.cs) exercises jewel insertion and
removal on a Primordial Blade in the main hand and backpack. It also checks rejected clicks and reloads a rolled jewel.
[ReflectionPoe2Tests](../../tests/GameServer.Core.Tests/ReflectionPoe2Tests.cs) checks the innate skill, its supports,
the double's attacks and their contact times, Cyclone release, weapon changes and the two animation requests using synthetic data.

[Poe2EndgameDataTests](../../tests/GameServer.Data.Tests/Poe2EndgameDataTests.cs) checks sparse Atlas tables in memory.
An empty weight list gives each biome weight 100. A short list gives omitted entries weight zero.
If a biome has no candidates, the Atlas draws from maps with a positive weight elsewhere. If none qualify, only
the hub remains. Missing or invalid tier levels fall back to 64 plus the tier unless a valid row exists.

The Bejewelled base implicit selects jewel sockets. A new Primordial Blade has two. To exercise the server path,
pick up a jewel, place it in an empty socket, and remove it with the cursor empty. On build 27491293, the socket
panel sends **put** as code `0x39` (wire `0x3e`, 18 bytes) and **take** as code `0x38` (wire `0x3d`, 19 bytes).
`InstanceGemsPoe2.ReadSocketClick` reverses the legacy socket directions for 1.0. Grid pickup and placement
remain code `0x2a` and `0x2c` (1.0 wire `0x2f` and `0x31`).

For a skill gem round trip, take the gem from inventory 63, place it in the bag, pick it up again
and return it to a different slot. Check that the skill reappears and its supports stay attached.
Inventory item IDs are local to their inventory. A bag ID matching a panel item must not redirect
the drop. A click on an existing support socket still requires a support gem.
The server also accepts a `0x61` drag with the held gem's hash, current cursor ID and item ID,
and a valid (slot, 0) target. This cursor form is covered by synthetic tests and still needs live
confirmation. Socket-bearing gems use the documented client default 7 at SkillGem +0x38 on 1.0.

For support engraving, 1.0 also sends `0x61` with the chosen support hash, source inventory and
uncut item ID, then inventory 63, the host skill item's current ID, `ff` and the zero-based socket.
The host ID changes after each successful edit. Check the crafting tier, compatibility, duplicate
support and socket availability before spending one uncut gem. A stale host or occupied socket
must leave the source intact. A target of `0, 0, ff, ff` engraves into the bag instead.

Socketed supports use the same SkillGem +0x38 default as the host. Loose supports retain the
inventory value 0. Check the icon separately from the Actor support references and damage.
With Combo Finisher I and Lightning Attunement on Falling Thunder, land six basic melee strikes
before using the slam. The skill record carries the required and current counts and stacking flag
(1.0 Stats keys 19180, 20045, 20046). A successful use resets its counter. The threshold and
damage bonus come from supports.json. Idle combo decay is not modeled.

After the route byte, both socket requests carry the inventory ID, item ID and zero-based socket index.
The third byte from the end (`m[^3]`) selects the host's own sockets (`0xff`) or an inherent skill's support
sockets (`0` for Echo's Reflection). A successful change replaces the host with a
fresh item ID, updates the cursor and refreshes equipped stats. A refused click leaves both items in place.
`SavedCraft.Sockets` still holds type hashes with zero for an empty socket. `SavedCraft.Jewels` stores full jewel
records by socket index, preserving mods, item level, corruption and names across reloads.

For a rune or soul core, use the normal item-on-item request (`0x8f`). The crafting rules check `crafting.json`
first. When that table lacks the core, the server can use the effects and jewellery flag from `item-types.json`
to fill a compatible empty augment socket. Only the full crafting table records whether a core fits unique items,
so the fallback excludes uniques. Both paths reject Bejewelled bases.

Build 27491293 has 95 essences with 180 class rows. A row with a text of its own is a special effect, not a guaranteed
modifier, and the server refuses it before anything changes, even when the row names a modifier:

| Essence | Eligible targets | Effect | Server |
|---|---|---|---|
| `CurrencyCorruptedEssenceDelirium` | rare body armours | Allocates a random notable passive; its modifier has the value 0 in the data | refused: which passives can come is not known |
| `CurrencyCorruptedEssenceAbyss` | rare items of its 29 classes | Mark of the Abyssal Lord, a prefix or suffix for desecration to replace | refused: the server has no such desecration step |
| `CurrencyPerfectEssenceAttribute` (no text) | rare amulets | 7–10% increased strength, dexterity or intelligence | removes a modifier and adds one of the three |

The last one needs a `mods.json` written by the current `mods.py`: earlier ones lack its three modifiers, and the essence
is refused. Where several modifiers of a row fit an item, each is as likely. That is the server's choice, not a confirmed rule.

A loopback check ran Auth and Gateway as separate processes with a disposable SQLite database and a local password
account. It verified login, character selection, movement and all 134 inventory grids. The harness moved seven scrolls
from (0,0) to (3,2) and verified the position by reconnecting. Camp and Clearfell both passed using simulated input.

The [Core portal tests](../../tests/GameServer.Core.Tests/EndgamePoe2Tests.cs) cover six entries per waystone
and reject late completion after the same map opens again. Clicking the hub's return portal and using
`/atlas enter` draw from the same six entries. A return click must match the current cast, run, area and instance.
Replacing the portal during the walk leaves the new portal and the entry count intact.
The [Gateway tests](../../tests/GameServer.Gateway.Tests/EndgamePoe2Tests.cs)
hold the first assignment open to check that a second portal waits for the same instance. These checks use
simulated sessions. Live portal travel still needs verification.

## Generate a private trial dataset

The staged generator supports **1.0** and **1.0.1**. It needs a locally installed Steam copy, Python 3,
Node.js with npm and .NET 10. For a non-default Steam library, pass `--bundles` with the path to its `Bundles2` directory.
Run the following from the repository root.

```powershell
$env:Game_POE2_BUILD = '1.0'
dotnet build scripts/re/poe2/steamdump/SteamDump.csproj -c Release
dotnet build scripts/re/levelgen/LevelGen.csproj -c Release
npm ci --prefix Tools/ooz --ignore-scripts --no-audit --no-fund
python -B scripts/re/poe2/install_data.py --check
python -B scripts/re/poe2/install_data.py --stage artifacts/poe2-trial
```

For **1.0.1**, use a matching installation. Build the same tools and install the same dependencies as above, then replace the profile and generator commands with these.

```powershell
$env:Game_POE2_BUILD = '1.0.1'
python -B scripts/re/poe2/install_data.py --check
if ($LASTEXITCODE) { throw 'Preflight failed' }
python -B scripts/re/poe2/install_data.py --stage artifacts/trial-101
if ($LASTEXITCODE) { throw 'Stage generation failed' }
python -B scripts/re/poe2/install_data.py --verify artifacts/trial-101
if ($LASTEXITCODE) { throw 'Stage verification failed' }
```

Keep the profile set for tests and both servers. Use `artifacts/trial-101` in place of `artifacts/poe2-trial` in the route examples. For the full suite below use the same 1.0.1 setting and a new folder such as `artifacts/full-101` throughout. A manifest for the other profile will fail verification. Setting the variable alone cannot convert a dataset.

The generator defaults to a fresh directory under `artifacts/`. It writes a manifest with the Steam build and filenames,
logs for each stage, and a private `data/` tree. Use `--stage` for a specific new directory. An existing destination
is rejected. Nothing is installed over active data. Only use output from a completed run with `partial` set to
`false`. Keep the generated files out of Git. During staging the generator ignores `QUEST_OBJECTS_OUT`,
so a standalone output override cannot overwrite an existing quest catalogue.

On Steam build **27491293**, all 23 steps produced 27 JSON files. Build detection worked with `Game_POE2_BUILD` unset. The staged Clearfell round trip passed,
and the seed-1 tile hashes for G1_town, G1_2 and G1_4 matched the values in the [level generation notes](re/011-level-generation.md).
With `--later-acts --client-tables`, the generator produced 203 files in 26 steps. Regenerate older stages
in a new folder for the Riverbank checks. They require quest definitions and the updated weapon stances.

On Steam build **27353744**, the first 17 steps completed and produced 21 JSON files, including 52 server-object types.
All 134 inventory definitions matched the installed table. The plain topology variant changes from 57 to 58.
Selecting the older variant on the new build prevented Clearfell Encampment from generating.

### Run the complete private suite

After building the tools above, generate a new stage with all optional inputs. On Steam build
**27643583**, this produced 206 files in 28 steps. Run from the repository root.

```powershell
$env:Game_POE2_BUILD = '1.0'
python -B scripts/re/poe2/install_data.py --stage artifacts/full --later-acts --endgame --client-tables --late-bosses
if ($LASTEXITCODE) { throw 'Stage generation failed' }
python -B scripts/re/poe2/install_data.py --verify artifacts/full
if ($LASTEXITCODE) { throw 'Stage verification failed' }
$env:LE2_STAGE = (Resolve-Path 'artifacts/full').Path
$env:LE2_LATER_SEEDS = '1'
dotnet test GameServer.slnx -c Release
```

`--late-bosses` adds [late boss records](poe2-late-bosses.md) for the script checks.
`LE2_LATER_SEEDS` opts into the slower serial audit. To repeat a subset, set
`LE2_LATER_AREAS` to a comma-separated list such as `G4_8b,G6_6_2,G5_15`. Leave it
unset to audit all later campaign areas. An audit can pass when a layout is missing
if the server offers a valid rescue destination. Read the area summary for coverage.

### Include endgame encounters in the private stage

Add `--endgame` to a full generation to include the optional map monster tables.
It works independently of `--later-acts`. For a fresh combined stage, run

```powershell
python -B scripts/re/poe2/install_data.py --stage artifacts/poe2-maps --later-acts --endgame
python -B scripts/re/poe2/install_data.py --verify artifacts/poe2-maps
```

The generator follows both the map's pack references and the pack's area references.
It writes `monster-varieties-endgame.json` and `monster-packs-endgame.json` under
the stage's `data/poe2`. The Gateway reads them from its corresponding private
data directory with `Game_POE2_ENDGAME=1`. Existing campaign rows take priority.
The additional tables do not grant hub access. A pack reference alone cannot
establish that a layout is reachable or that its objective can be completed.

### Generate the Echo catalogue

The private stage includes `mods.json` and `item-types.json`. The optional unique catalogue is a separate
step. For an Echo-only trial on build **27491293**, run the following after staging. Use the same local
`POE2_BUNDLES` path as the stage if Steam is installed elsewhere.

```powershell
$stage = (Resolve-Path 'artifacts/poe2-trial').Path
$env:POE2_CACHE = Join-Path $stage 'cache'
python -B scripts/re/poe2/uniques.py --echo-only "$stage/data/poe2/uniques.json"
if ($LASTEXITCODE) { throw 'Echo catalogue generation failed' }
```

This reads the staged `item-types.json` beside the destination and the local game tables. It creates a new
file with one unique and refuses to overwrite an existing file. It uses the eleven `IterExsilium` rolls,
matches the full import's equivalent mod IDs for save compatibility and omits website-only descriptive text.
Both import paths retain Bejewelled and resolve `UniqueGrantsReflection1` through `ModGrantedSkills` to
the Reflection gem. On this build the two implicit hashes are 28411 and 61743. The grant also has a
lookup-only row in `mods.json` and cannot roll as a random affix.

For the **full catalogue** instead, set `$env:POE2_UNIQUES_OUT` to a separate unused output path and run
`python -B scripts/re/poe2/uniques.py`. This path fetches the poe2db index and one page per unique.
Add `--offline` if those pages are already cached in `Tools/re/out/poe2db`. Clear the temporary
`POE2_UNIQUES_OUT` and `POE2_CACHE` settings after generation.

The Gateway reads `data/poe2/uniques.json` in its working directory. For a new test setup, copy the chosen
catalogue there alongside the matching staged data before starting the server. Keep a populated catalogue
intact when trying the one-item version in a separate setup. Run `python -B scripts/re/poe2/test_echo_catalog.py`
to check the lookup and overwrite guards with synthetic tables.

## Compare quest and skill data with the client

Run the normal private stage with `--later-acts --client-tables` for a full data comparison.
The first option adds monster varieties, packs and NPCs with their dialogue variants.
NPC definitions come from the NPC and dialogue tables, including variants absent from
a single generated map. This catalogue does not certify that every layout generates.
The second option adds `data/poe2/client-tables.json` and table files under
`data/poe2/client-tables/`. The manifest records undecoded names separately.
Keep these files private and install only a validated stage that matches the client.

The Gateway loads quest definitions and their ordered stages from `quests.json`.
A session's QuestStage checks required and excluded flags without awarding progress.
The client draws its tracker from the flags. SkillGems, GemEffects and GrantedEffects
keep their original row numbers. The skill engine can resolve weapon grants by the
linked ActiveSkills id when no effect-specific handler exists. Additional rows are
available through Poe2ClientTables. A data row alone does not implement an encounter,
NPC action or skill mechanic.

Use `Game_POE2_LATER_ACTS=1` on both processes. Enable `Game_POE2_QUEST_OBJECTS=1`,
`Game_POE2_QUEST_TRAVEL=1`, `Game_POE2_BOSSES=1`, `Game_POE2_GEMS=1` and
`Game_POE2_REWARD_WINDOW=1` on the Gateway. The optional `Game_POE2_LATER_OBJECTS=all`
includes NPC component layouts without live verification. Leave proximity kill credit
off. With the local default seed, G4_8b uses 2 and G6_6_2 uses 3 to avoid overlap
failures. G5_15 still fails terrain fill on the tested client data.

## Support gem sockets

The code of a socket (the Sockets component's byte is code × 2, plus 1 when it holds an item) says what the client puts
in it. Its check for a support gem (build 27491293, `0x14290f9b0`, called from `0x14213dc10`) wants **code 1**. In any
other socket it shows "This support can't be socketed into this skill" and sends nothing. The server sent 4, so no
support could be placed in any skill, although each gem's tooltip listed the skills it supports.
`Poe2Items.SupportSocketColour` now gives code 1 to cut skill gems, Jeweller's Orbs and Echo's Reflection.
Jewel sockets keep code 2.

Tried with client 1.0.0c in standalone mode, a local account and loopback listeners, with scripted mouse input: a
level 12 Witch with Echo and two Rubies in the main hand.

| Action on Reflection | Client | Server |
|---|---|---|
| Rapid Casting I into socket 1 | Drawn in the socket, capacity Int 1/3 | `0x3e` taken, the skill record lists one support |
| A second Rapid Casting I into socket 2 | "You already have 1 support of this category socketed in this skill." The gem stays on the cursor. | No request |
| Feeding Frenzy I into socket 2 | "This support can't be socketed into this skill". The gem stays on the cursor. | No request |
| Efficiency I into socket 5 | Drawn, Str 1/1 | `0x3e` taken, two supports in the record |
| Take Rapid Casting I out, put it into socket 3 | On the cursor, then in the socket | `0x3d`, then `0x3e` |
| Save, restart the servers, log in again | Supports in sockets 3 and 5, both Rubies in the sword | Loaded from the save |
| Take Efficiency I out after that | In the backpack | `0x3d`, one support in the record |

On the same client a Rusted Cuirass with an empty augment socket showed no ring with code 3 or 4, and a rune could not
be placed. What that socket needs is not known yet.

## Mouse movement

Generate item-types.json and player-clips.json from the same build. Use the
ItemClasses.ItemStance foreign key for weapons and shields. A Wooden Club uses
OneHandSword (row 3). The active mace record in 0x324 needs the stance name and
refresh byte on login and equipment changes. The default stance lacks DoubleSlam.
RealWorldPoe2Tests checks the Warrior's record, Rolling Slam contacts and every
Melee animation variant. Ordinary attack combo order is still estimated.

Rolling Slam checks the player's walkable cells through the last contact and sends one
stationary direction at recovery. A new movement command supersedes the pending stop.
For a live check, aim into a wall, release, then click along the wall during recovery.
The carry distance remains an estimate. See AreaAttackPoe2Tests for the offline cases.

In click-to-move mode, select Move on the skill bar and bind it to the left mouse button.
The server lists the built-in Move action on entry, stores the binding across areas and
rejoins, and walks toward the clicked cell after release. A new click redirects the route.
Long clicks refresh their direction after eight cells. Short clicks aim at the target
cell. Switching to direction input keeps the position reached during the click.
The existing direction controls remain available. The packed slot value uses 0xff2909
for Move so its wire id 0x20002909 fits the existing 24-bit skill field.

## A held stack across a reconnect

Checked live on 2026-12-24: the Steam client, build 27491293, against `main` at `d48fa20f`, a disposable character whose
save held 7 Orbs of Transmutation in the first stash tab and full stacks of 40 Scrolls of Wisdom in the bag. Each reconnect
is "Exit to character selection" and Play. The numbers are the same on the client and in the save.

| Step | 60 cells full | One cell free |
|---|---|---|
| Before | stash 7, bag 2400 | stash 7, bag 2360 |
| Orbs picked up from the stash | cursor 7, bag 2400 | cursor 7, bag 2360 |
| First reconnect | cursor 7, bag 2400 | the 7 orbs in the free cell, bag 2360 |
| Put back into the stash | stash 7 | stash 7 |
| Second reconnect | stash 7, once; bag 2400 | stash 7, once; bag 2360, the cell free again |

A click on the ground with the stack held does not drop it in the camp. The client asks whether to keep or destroy it.
The save lists an orb stack that came back into the bag as held until the next move of an item.

## Start at the Riverbank

Use the generated 1.0 data, a matching Bundles2 directory and the Node decoder. Set
`Game_POE2_CAMPAIGN_START=1` and `Game_POE2_BOSSES=1` for both servers before launching.
Leave `Game_POE2_START_AREA`, `Game_POE2_SPAWN` and `Game_POE2_ARRIVE` unset. Explicit test overrides take precedence.

Fresh characters start in G1_1 at the introduction room's first walkable default point.
Campaign login restores saved gems only, including after travel or removing the last gem.
Movement, dodge and the equipped weapon's attacks remain available. After MillerDefeated,
Renly offers one level 1 SkillGemUncutQuest1. Cutting it grants the chosen skill.
Characters.StartSkillGem and the uncut test grant apply only outside campaign mode.
Existing saved gems have no provenance and are preserved.

Upgrading a socketed skill requires a row for the exact base level of the uncut gem.
If that row is missing, both gems and the linked supports stay in place. Equipment
bonuses affect the active skill while the saved gem keeps its base level.
The campaign exit and town portal require MillerDefeated with bosses enabled. Rejoining
before the kill returns to the Riverbank. Characters with camp progress retain camp entry.
Riverbank entry grants SamuelDyingWords for TheMiller stage 6 until the opening cinematic
is implemented. For the wounded man, stage with `--later-acts`, set `Game_POE2_LATER_ACTS=1`
on both servers and enable `Game_POE2_QUEST_OBJECTS=1` and `Game_POE2_LATER_OBJECTS=all`
on Gateway. The default filter excludes his unverified layout on build 27491293.
He uses the spare default2 marker in the intro room. His interaction sets SamuelZombieAttackSeen.
The exact cinematic placement and synchronized stabbing animation remain unverified.
Without campaign mode the standard development login still enters camp directly.

On build 27491293, separate Auth and Gateway processes handled two logins each for a fresh
campaign character and a character with the Miller reward already claimed. The first retained
the introduction at the Riverbank. The second returned to camp with the reward flag intact.
Both retained the moved inventory stack. These checks used disposable saves and simulated input.

### Riverbank to Clearfell Encampment

A gate transfer from G1_1 to G1_town uses the town room's walkable entrance1.
The lumbermill transition is the exit object and can sit outside the walkable grid.
A capture without this marker uses the waypoint arrival or the usual camp spawn.
RealWorldPoe2Tests walks from the post-Miller landing to RenlyIntro and checks
that no return transfer fires. Waypoint and portal travel retain their own rules.

## Run the Clearfell route

The [real-map test](../../tests/GameServer.Gateway.Tests/RealWorldPoe2Tests.cs) uses the staged tables and the
installed bundles. The commands assume the stage path above. If that path already exists, generate to a new one
or check the existing stage against the installation first:

```powershell
python -B scripts/re/poe2/install_data.py --verify artifacts/poe2-trial
```

It stops on an unfinished or partial stage, missing files, another profile, or a Steam build other than the installed one.
If Steam's `appmanifest_2694490.acf` is not in the library, or describes another folder, it says that the builds were not
compared. The test applies the same rules before it plays a session. Keep optional gameplay switches at their defaults.

```powershell
$env:Game_POE2_BUILD = '1.0'
$env:LE2_STAGE = (Resolve-Path 'artifacts/poe2-trial').Path
dotnet test tests/GameServer.Gateway.Tests -c Release --logger 'console;verbosity=detailed'
```

For a non-default Steam library, set `Game_POE2_BUNDLES` to the same `Bundles2` path used during staging.
With the stage enabled, all 33 PoE2 Gateway tests passed on build 27353744. On seed 1, the test spoke to Renly,
walked to Clearfell, defeated a level-two monster in five attacks, collected four gold manually and returned
to camp with 18 XP. The simulated character finished the fight with 86 of 100 life. The default monster filter
skipped the Rotten Wolf variant with a Preload component. This run produced 99 monsters from 133 pack members.

`RealWorldPoe2TestsPacks` makes monsters of the same pack members with the scripted bosses off and on (build 27491293,
area seed 1, pack seed 100). `Game_POE2_BOSSES=1` also lets a monster have a Preload component. Without it, every such
member is skipped. Nothing else is, and with it no member is.

| Area | Members | Off | On | Packs short / empty | Skipped varieties (index of Preload, StateMachine, Transitionable) |
|---|---|---|---|---|---|
| G1_2 | 134 | 100 | 134 | 12 / 12 of 40 | RottenWolf1_ (12, none, none) |
| G1_6 | 181 | 168 | 181 | 3 / 0 of 26 | FungalWolf1_ (12, none, none) |
| G1_12 | 224 | 192 | 224 | 12 / 0 of 29 | PictMaleAxe (14, 12, 13), PictMaleAxeShield and PictMaleAxeAxe (13, none, 12), PictMaleAxeDagger (12, none, 13) |
| G1_13_1 | 278 | 202 | 278 | 17 / 0 of 40 | InfectedMercenaryCrossbow (14, 12, 13) |
| G1_13_2 | 154 | 142 | 154 | 10 / 1 of 40 | InfectedMercenaryCrossbowIncin (14, 12, 13) |
| G1_14 | 184 | 171 | 184 | 5 / 0 of 40 | InfectedMercenaryCrossbow (14, 12, 13) |

The other Act 1 areas with packs have no such variety. The index was read in the live 1.0 client from a boss (the
Devourer), not from a pack monster. Check one of these live before accepting Preload without the switch.

A second route in the same file goes from camp through Clearfell to the Grelwood (G1_4) and back, with wild areas from seeds
1, 2 and 1234567890. It checks the exits against the level graph, the way to every NPC and waypoint except wall notices, the talk with Una at
the Tree of Souls, and the layout, items, gold and experience on the way back after another seed was generated. Only one
Clearfell monster is placed. A failure names the area and seed. [Some other seeds](re/011-level-generation.md#seeds-that-stop-the-generator) cannot be generated yet.

These are server checks. Separate live checks on Steam build 27491293 covered login, the character list,
Clearfell Encampment, movement and sword combat. Quest progression past Renly still needs live verification.

### Live Clearfell route

Played on 2026-12-24 with the Steam client, build 27491293, against `main` at `d48fa20f`: seed 1, default switches,
loopback, a disposable Witch. She was level 1 for Renly and the first fight. After that her save was set to level 6, then 12.

| Step | Client | Save |
|---|---|---|
| Renly | dialogue, reward taken, quest complete | flags and reward kept after a server restart |
| Camp to Clearfell | arrives at (993, 482) every time | unchanged |
| Two Drowned at level 1 | both die, the bar moves | 0 to 36 experience, written at once |
| Two gold drops picked up | 3 and 4 gold | 0, 3, 7 gold, each at its click |
| Clearfell to camp | arrives at (445, 276) every time | 7 gold, 117515 experience, same items |
| Exit to character selection holding 7 orbs, bag empty | the 7 orbs are in the bag | 7, once |
| The same with 60 full cells, orbs from the stash | the 7 orbs stay on the cursor | 7 held, 2400 scrolls, 7 gold |
| Both exits with the orbs held and the bag full | still held | the same |

The tile hashes of client and server agree in both areas (892597717 and 13315637). Dying in Clearfell offers the
checkpoint and puts her there. Nothing was lost, doubled or blocked.

**Contagion crash on `d48fa20f`.** On that revision the generated buff table lacked the 1.0 list lengths.
The client closed within four seconds on both attempts when the server sent debuff row 497 with an empty list.
With the measured lengths from [CLIENT-02](https://ehco.github.io/LocalExile2/#CLIENT-02), the server withheld
the incomplete message. The same cast killed its targets and the client kept running. The route above used Chaos Bolt.
Regenerate the buff table when upgrading to v1.0.5.

### Ogham Manor stairs (WORLD-05)

`InAreaStairsPoe2Tests.Each_manor_stair_lands_once_and_rearms_after_walking_away` drives two
synthetic stair pairs in both directions. Each run walks onto the trigger, sends a ground move,
blocks the destination cell, or redirects a pending chest interaction with a ground move.
The test ticks for 2.5 seconds per leg, checks the arrival and stays in the same session.
It then moves 14 cells away and approaches the landing again to take the stairs back.

A separate 1.0 server run replayed the seed 1 G1_15 layout with local terrain. The upstream
layout yielded the two pairs below. Each row passed all four scenarios. The blocked case
removes just the destination cell from the walkable grid.

| From | Normal landing | Landing with the destination blocked |
|---|---|---|
| (551,2553) | (390,1305) | (390,1304) |
| (390,1305) | (551,2553) | (551,2552) |
| (1664,494) | (572,343) | (572,342) |
| (572,343) | (1664,494) | (1664,493) |

All 16 runs produced one arrival on each leg, no immediate return and no abandoned chest open.
The [seed-1 replay](../../tests/GameServer.Gateway.Tests/RealWorldPoe2TestsStairs.cs) on Steam build
27643583 compares walking with a simulated object interaction on every generated stair.
After each arrival the character walked 14 cells away and used the partner to return in
the same session. All eight round trips produced exactly two transitions and ended at
the original stair. Server-side object clicks now path to the exit trigger by entity ID.
The offline tests also cover stale cursor coordinates, a cancelled chest interaction and a landing
with no walkable cell within the search radius. In that last case the player stays on the source floor.

The graphical client was then checked on the same seed-1 floor (client 1.0.0c, build 27491293, closed
network, disposable account). A click on a stair's label is an ordinary interaction: C→S `01B7` with
skill `0x2000C266`, the stair's entity ID and its cell. The client does not move itself and waits for
the server's walk and position set.

- Each of the four stairs was taken by click and by the held move key. Every action gave one `0x1dd`
  to the normal landing above, without an area change or an automatic return. After walking away the
  partner led back in the same session.
- With (551,2553) made unwalkable in a test-only server build, the click landed on (551,2552).
- A click on a checkpoint, followed by a click on the stair during that walk, took the stair once.
  Passing the checkpoint lit it, but its map did not open.
- While the move key stays down through a stair, the client sends new move orders from the landing and
  the player walks on. That is new input, not a second arrival.

The first live click exposed a fault: the server ended its own walk but never told the client. The client
keeps its stored direction through `0x1dd`, so the character walked off the landing into the stairwell
while the server had it standing still. `EndActionsForTeleport` now returns a `0x64` stop at the old cell,
which stairs and checkpoint travel send before the `0x1dd` when the player is walking. A lift ride arrives
standing and needs none. With the stop, the picture and the server's cell agreed after every arrival.
Checkpoint travel was seen live only from a standstill; travel during a walk is covered by
`CheckpointTravelPoe2Tests`.

## Waystone recovery

The [first waystone replay](poe2-first-waystone.md) checks the hub unlock, Crypt objective,
portal count and SQLite reload with a staged character.

With the optional endgame enabled, `/atlas run <node>` prepares the layout and monsters before spending the waystone.
If generation fails or the entrance cannot reach every required target, the player stays in the hub with the waystone
and any earlier portals intact. Retry the command for a fresh seed. A successful run reuses the checked layout and
monsters on re-entry. The [server tests](../../tests/GameServer.Core.Tests/EndgamePoe2Tests.cs) use synthetic encounters
and check four-direction walk-grid connectivity. Live map traversal still needs verification.

If a map boss marker is blocked, preparation can place that boss one cell north, south, east or west on open
ground. The entrance must still reach the resulting position. A valid marker stays in place. This adjustment
leaves campaign placements and the underlying terrain unchanged.

After preparation, the Gateway waits for Auth to confirm the inventory write before publishing the new map.
A rejected save leaves the previous run intact. If the reply was lost, reconnect to check the stored inventory.
The Gateway cannot tell whether Auth committed the debit in that case and does not retry it. Open maps live
in memory, so the debit and map creation cannot survive every process failure as a single transaction.

If a new map replaces a pending transfer, the Gateway releases the discarded destination with its own ticket.
The test uses the Auth instance registry to verify that the abandoned instance is empty and can expire.

Generated hub exits and the World panel pin require endgame travel to be enabled for the session
and use the same access check as `/atlas hub`. A saved waypoint alone cannot unlock the hub.
`EndgamePoe2Tests` covers loaded quest flags, stale waypoints and the development override.
It also closes and reopens a temporary SQLite database after a synthetic dialogue. Fresh sessions
can use both routes only if the dialogue finished and its quest flag was saved.
When testing hub access, check the earned flag before the first hub entry with the override off.
Entering the hub can itself add flags that allow return visits. Check access again after reconnecting.

## Before a playable release

1. Repeat the [live Clearfell route](#live-clearfell-route) on the target build if it is not 27491293.
2. Verify message boundaries marked as estimates in `Poe2WireIds`. The 1.0 profile suppresses the old variable
   message for scripted events and links between quest objects. The Fallen Hooded One sequence works
   [without that link](poe2-npcs.md#the-release-on-the-10-client).
   Recheck the measured buff list lengths on each new client build before enabling additional effects.
3. Check world generation with repeated seeds, NPC placement, objectives and save recovery in a second area.
   Compare with the older regression fixtures when they are available. Keep old saves backed up.
4. Publish a compatibility claim only for builds with recorded live results. Preserve the 0.5.5 release separately.

## Optional Windows Waypoint profile

This section applies to deployments that already have the external Waypoint launcher
and a server batch file. A source checkout includes only the adapter. The build and
server tests above run independently of this launcher.

The Windows deployment uses Waypoint/Waypoint.exe with a sibling poe2.profile marker.
Its server root is the parent of that folder. Build Waypoint/Waypoint.slnx in Release
and publish Waypoint/src/Waypoint for win-x64. Keep scripts/dev/live.ps1 and the existing
启动服务端.bat at the server root in their respective paths. The adapter reads literal
Game_ settings from the batch file, fixes loopback ports 21265 and 6112 and starts only
Auth and Gateway. Stop after disconnecting. It signals only processes from this root.
Use the original console controls if you started with the batch file.

Run Waypoint.exe --check to exercise the profile and temporary settings round trip.
Use scripts/dev/live.ps1 -Action Check for server prerequisites without launching anything.

### Equipment and skill timing checks

For an isolated 1.0 session, use `Game_POE2_COMBAT_RULES=1` to apply combat rolls and mitigation.
`Game_POE2_GROUND_EFFECTS=1` and `Game_POE2_GROUND_OBJECTS=1` enable ground effects and their objects.
`Game_POE2_MONSTER_DEATH_ACTIONS=1` enables supported monster death actions with monster skills enabled.
These switches are opt-in. Check equipment changes with the same weapon before and after removing a ring.

Compare successive strikes using each part's contact times and stat set. A slower weapon stretches
the clip. The combo reset window uses the action queue interval as an approximation. Missing clips
still use fallback timing. Ground visuals must not add another damage tick. Offline tests exercise
server events and damage, and cannot confirm the rendered frame or every client-side effect.

### Armour and skill detail panels

The character sheet sends the physical armour rating separately from total armour.
The estimated reduction uses the same armour curve as combat, evaluated against the
same-level DefaultMonsterStats damage. Without a reference hit the estimate is zero.
Unequipping the last armour source must clear both values. Actual mitigation uses the incoming hit.

For attack and direct spell gems with level sets, the Actor serializer overlays damage,
rate and average hit values per part. Check both the initial Actor and the skill update after a
support change. These are pre-mitigation estimates without target conditions, critical rolls or
multi-hit aggregation. They do not cover every skill, including damage-over-time-only effects.
Verify the rendered panel separately in an authorized isolated setup.

The skill panel looks up a socketed gem by its inventory position before reading DPS
or per-use damage. SkillSlots1 uses the zero-based X coordinate in bits 16 through 23,
with 0x86 in the high byte and zero in the low 16 bits for the primary skill. For example,
a gem in the fourth column uses 0x86030000 regardless of its inventory item ID.
Keep the same ID on spawn, Actor changes, the bar, equipment rechecks and player actions.
Translate incoming casts, aim updates and binds to the existing compact ID. Saved bindings
keep their 24-bit skill field. Monster skills do not use this mapping.

For a live check in an isolated session, compare a damaging gem's number and expanded
details before and after moving it to another column. Rebind, cast, re-enter and remove
the gem. Offline tests check serialization and routing only.

For 1.0 gem entries in the skill list, the byte after the two optional fields selects
weapon sets. The default enables I and II (mask 3). A zero mask disables a gem even
with a matching weapon. This is independent of the bar bindings, the hand records
and the skill's actual weapon requirement. Per-skill set choices are not persisted.
Check both a full list and a bind merge. The detail view uses final duration and
average damage per hit in addition to the per-use average. Check projectile tabs
against their own stat sets. Conditional and target-specific estimates remain partial.

For expanded skill rows, keep each merged display stat list sorted by key for binary
lookup. Check CharacterPanelStats separately from the skill list. AttackTime and
CastTime read attack_duration_ms and spell_cast_duration_ms. Spell damage and cast
rate require casting_spell. NumProjectiles reads the volley total. In an isolated
client, check Falling Thunder's melee and projectile tabs and Spark's cast time,
damage and projectile count after changing supports. The offline checks cover the
row inputs only. The table's visibility still needs confirmation in game.

### Player ground and movement checks

The Gateway checks normal arrivals against the destination walk grid after selecting
the portal, entrance, waypoint or map start. A landing needs a cardinal step out.
Blocked or isolated cells use the nearest usable ground from the clamped position.
Stairs, lifts, checkpoints and resurrection also check the session's player blockers.
Explicit test overrides retain their coordinates. Missing or empty grids cannot
establish a safe landing. The walk grid does not validate client mesh height.

For movement, replay a shallow diagonal along a wall, a held click, a short click
and predictive turns. Check for duplicate orders and loss of fractional progress.
Keep refreshing long legs until a direction order reaches the waypoint.
