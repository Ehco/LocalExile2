# PoE2 1.0 development

The default PoE2 profile on main is **1.0**.
The [0.5.5 release](https://github.com/Ehco/LocalExile2/releases/tag/v0.5.5) is archived for older installations.
Use separate data directories and disposable saves for each build. Keep the 0.5.5 checkout for regenerating its data.

## What this branch includes

- The corrected [0.5.5 release commit](https://github.com/Ehco/LocalExile2/commit/d89dac53bb497819fa11606cd73f6fd51a1a772b), including the inventory and stash fixes and [@fdarkam's early port](https://github.com/Ehco/LocalExile2/pull/1).
- [@sealils](https://github.com/sealils/LocalExile2/tree/49d4914c4825b6070fb9654db6052d138ce8591e) contributed PR #5 and the following 224 commits covering simulation, bosses, combat, areas and progression. The merge retains that history.
- [@overabstractor](https://github.com/overabstractor/LocalExile2/tree/c70a7e49c576598fd641d34f2182122f5e1f7e7f) contributed the 1.0 message mappings, layouts, stat changes, terrain variant and data tools used here. Their fork covers Steam builds 27347227 and 27353744. This branch leaves out viewer integration, automatic pickup, automatic ground cleanup and the client preparation package.

The login connection selects its own codec, keeping the PoE1 and older PoE2 messages separate. The PoE2 instance
profile is selected once at process startup. Set `Game_CLIENT=poe2` in both server environments.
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

The contributor reported the live Ranger and reward results. Integration checks used simulated sessions
for the reward, shop, held shots, collision and steering, plus a read-only client layout check.
Run `python -B scripts/re/poe2/test_patch_position.py` to check the helper against synthetic fixtures.

## Try Echo of Kalandra

Live checks on Steam build **27491293** covered equipping the sword, casting its level 20 Reflection,
sword attacks and inserting and removing jewels. Use a disposable local character with a working 1.0 client
and Gateway. This repository does not supply a configured Steam client or a prebuilt character.

### Get the sword

1. [Generate the matching tables and unique catalogue](#generate-a-private-trial-dataset).
   Check the Gateway's active `data/poe2/` directory. It needs `uniques.json` with **Echo of Kalandra**,
   `item-types.json` with the Primordial Blade and `gems.json` with `ReflectionPlayer`.
   The server reads from the repository root. Generating a trial stage alone leaves the active files unchanged.
2. To give the sword to a test character, set `$env:Game_POE2_UNIQUE = 'Echo of Kalandra'` in the Gateway's
   PowerShell session before starting it. Leave a contiguous 2 × 4 space in the backpack and enter an area.
   The switch checks the backpack at each area entry, so it can give another copy after the first is equipped.
   Clear it with `$env:Game_POE2_UNIQUE = $null` and restart the Gateway after the test.
3. Check the displayed requirements. The test blade required level 90, 84 Strength and 84 Dexterity.
   Equip the identified unique in the active main hand with the off hand empty.
   A regular Primordial Blade has jewel sockets but grants no Reflection.

### Use Reflection and the sockets

- Select a skill-bar slot and assign **Reflection** from the skill picker. No separate Reflection gem is needed.
  In a combat area, aim at open ground near enemies and use the bound key or mouse button.
  Let the cast finish. Recasting replaces the double, and removing the sword or switching away dismisses it.
- To see the double attack, equip a compatible sword melee skill gem such as **Perforate** and keep mana available.
  It spends the owner's mana. With no eligible attack gem, the double follows you.
  For **Cyclone**, hold its assigned button to keep spinning and release it to stop.
- For a jewel, pick it up and left-click an empty socket **on the blade**. With an empty cursor, right-click
  the socketed jewel to take it out. The two Bejewelled sockets reject runes and soul cores.
  The sword gains extra fire damage from Rubies, cold from Sapphires and lightning from Emeralds.
  Diamonds grant all three. Compatible support gems go in **Reflection's own support sockets** in the Skills panel.
  Server tests cover five support sockets and keeping their contents on the sword across reloads.
  Placing supports in these sockets still needs a live client check.

### If something is missing

- If **the sword is missing**, check for free space and the Gateway's `PoE2 uniques` count.
  A zero count means the unique catalogue did not load any entries. Check the file for the exact name.
- If **Reflection is missing**, check identification, active weapon set and the matching skill table.
  The weapon grants the skill independently of the tooltip text. Check the picker even if the grant line is absent.
- If **the double only hits once**, the server currently models the first melee contact of a copied attack.
  Some later stages and channel behaviour are incomplete.
- The double uses the owner's class and visible gear.
  On 1.0 the server requests the client's original `MirroredBladeEmerge` (468) and
  `MirroredBladeMinionSurplusDeath` (470) clips. The [recorded Clearfell fight](https://youtu.be/MHzOqFWf6b4?t=33)
  shows shards and a glass double during emergence. The character model then returns to its normal appearance.
  A persistent glass treatment and dedicated Reflection sound remain unverified. The server adds neither
  replacement audio nor substitute visual effects.

## Reproduce the offline tests

For the [PR #9 Gateway comparison and contributor checklist](gateway-failures/README.md), see the 1,617 cases
that failed on both revisions without the private PoE1 extract. The historical profile results below are a separate run.

From the repository root with .NET 10 in PowerShell, run each profile in a fresh test process.

```powershell
dotnet build GameServer.slnx
if ($LASTEXITCODE) { throw 'Build failed' }
New-Item -ItemType Directory -Force data/tables | Out-Null
foreach ($profile in '0.5.5', '1.0') {
    $env:Game_POE2_BUILD = $profile
    dotnet test tests/GameServer.Core.Tests --no-build
    if ($LASTEXITCODE) { throw "Core failed on $profile" }
    dotnet test tests/GameServer.Data.Tests --no-build
    if ($LASTEXITCODE) { throw "Data failed on $profile" }
    dotnet test tests/GameServer.Gateway.Tests --no-build --filter FullyQualifiedName~Poe2
    if ($LASTEXITCODE) { throw "PoE2 Gateway failed on $profile" }
}
```

Results on Windows with .NET SDK 10.0.405, 14 December 2026, with no private fixtures in the checkout.

| Profile | Core | Data | PoE2 Gateway | Full Gateway passed / failed |
|---|---:|---:|---:|---:|
| 1.0 | 2,356 passed | 139 passed | 32 passed | 1,033 / 1,616 |
| 0.5.5 | 2,356 passed | 139 passed | 32 passed | 1,032 / 1,617 |

All 1,616 Gateway failures on 1.0 also occurred on the earlier baseline. These runs lack the PoE1 fixtures.
Some timing-sensitive results varied between runs. A monster chase timing test failed once on 0.5.5 and passed
on both profiles when run alone. The shared walkability comparison still needs the original PoE1 captures.
The real-map test below was skipped in the table above and run separately with a private stage.

[LocalSessionPoe2Tests](../../tests/GameServer.Core.Tests/LocalSessionPoe2Tests.cs) exercises both directions of the
login codec, character listing, Play, area entry, movement, inventory changes and rejoining. It uses synthetic
messages, an in-memory account store and a deterministic area assignment.
[CombatRoutePoe2Tests](../../tests/GameServer.Core.Tests/CombatRoutePoe2Tests.cs) checks that a kill only gives
one reward, a scroll stays on the ground until picked up, and a stash deposit survives rejoining.
[AttackEffectsPoe2Tests](../../tests/GameServer.Core.Tests/AttackEffectsPoe2Tests.cs) compares mana leech with
0%, 80% and 100% physical damage conversion. It also checks that supports can prevent guaranteed bleeding and ignite.
[JewelSocketsPoe2Tests](../../tests/GameServer.Core.Tests/JewelSocketsPoe2Tests.cs) exercises jewel insertion and
removal on a Primordial Blade in the main hand and backpack. It also checks rejected clicks and reloads a rolled jewel.
[ReflectionPoe2Tests](../../tests/GameServer.Core.Tests/ReflectionPoe2Tests.cs) checks the innate skill, its supports,
the double's attacks, Cyclone release, weapon changes and the two animation requests using synthetic data.

The Bejewelled base implicit selects jewel sockets. A new Primordial Blade has two. To exercise the server path,
pick up a jewel, place it in an empty socket, and remove it with the cursor empty. On build 27491293, the socket
panel sends **put** as code `0x39` (wire `0x3e`, 18 bytes) and **take** as code `0x38` (wire `0x3d`, 19 bytes).
`InstanceGemsPoe2.ReadSocketClick` reverses the legacy socket directions for 1.0. Grid pickup and placement
remain code `0x2a` and `0x2c` (1.0 wire `0x2f` and `0x31`).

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

A separate loopback check ran Auth and Gateway as processes with a disposable SQLite database, synthetic credentials
and simulated input. It verified all 134 inventory grids, movement and a seven-scroll stack moved from (0,0) to (3,2).
The stack reappeared at (3,2) after login. Both camp and Clearfell passed this check.
The stock Steam client was not used. The existing `scripts/dev/live.ps1` launcher requires a standalone
client layout and local login configuration that the Steam install alone does not provide.

## Generate a private trial dataset

The staged generator in this branch targets **1.0**. It needs a locally installed Steam copy, Python 3,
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

The generator creates a fresh directory under `artifacts/`. It writes a manifest with the Steam build and filenames,
logs for each stage, and a private `data/` tree. Use `--stage` for a specific new directory. An existing destination
is rejected. Nothing is installed over active data. Only use output from a completed run with `partial` set to
`false`. Keep the generated files out of Git. During staging the generator ignores `QUEST_OBJECTS_OUT`,
so a standalone output override cannot overwrite an existing quest catalogue.

On Steam build **27491293**, all 23 steps produced 27 JSON files. The staged Clearfell round trip passed,
and the seed-1 tile hashes for G1_town, G1_2 and G1_4 matched the values in the level generation notes.

On Steam build **27353744**, the first 17 steps completed and produced 21 JSON files, including 52 server-object types.
All 134 inventory definitions matched the installed table. The plain topology variant changes from 57 to 58.
Selecting the older variant on the new build prevented Clearfell Encampment from generating.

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

## Run the Clearfell route

The [real-map test](../../tests/GameServer.Gateway.Tests/RealWorldPoe2Tests.cs) uses the staged tables and the
installed bundles. The commands assume the stage path above. If that path already exists, generate to a new one
or use the existing stage after checking its manifest. Keep optional gameplay switches at their defaults.

```powershell
$env:Game_POE2_BUILD = '1.0'
$env:LE2_STAGE = (Resolve-Path 'artifacts/poe2-trial').Path
New-Item -ItemType Directory -Force data/tables | Out-Null
dotnet test tests/GameServer.Gateway.Tests --filter FullyQualifiedName~RealWorldPoe2Tests --logger 'console;verbosity=detailed'
```

For a non-default Steam library, set `Game_POE2_BUNDLES` to the same `Bundles2` path used during staging.
With the stage enabled, all 33 PoE2 Gateway tests passed on build 27353744. On seed 1, the test spoke to Renly,
walked to Clearfell, defeated a level-two monster in five attacks, collected four gold manually and returned
to camp with 18 XP. The simulated character finished the fight with 86 of 100 life. The default monster filter
skipped the Rotten Wolf variant with a Preload component. This run produced 99 monsters from 133 pack members.

These are server checks. Separate live checks on Steam build 27491293 covered login, the character list,
Clearfell Encampment, movement and [sword combat](#try-echo-of-kalandra).
The full route and quest progression still need live verification.

## Before a playable release

1. Complete the live Clearfell route on the target build, including camp exits in both directions and reconnect.
   Test a full backpack and a held stack across reconnects.
2. Verify message boundaries marked as estimates in `Poe2WireIds`. The 1.0 profile suppresses the old variable
   message for scripted events and links between quest objects. The Fallen Hooded One sequence needs a live check.
   The buff implementation list is empty upstream, so implementation-specific counts still need confirmation.
3. Check world generation with repeated seeds, NPC placement, objectives and save recovery in a second area.
   Compare with the older regression fixtures when they are available. Keep old saves backed up.
4. Publish a compatibility claim only for builds with recorded live results. Preserve the 0.5.5 release separately.
