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

## Reproduce the offline tests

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
`false`. Keep the generated files out of Git.

On Steam build **27353744**, all 17 steps completed and produced 21 JSON files, including 52 server-object types.
All 134 inventory definitions matched the installed table. The plain topology variant changes from 57 to 58.
Selecting the older variant on the new build prevented Clearfell Encampment from generating.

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

These are server checks. A live graphical 1.0 client session on Steam build 27491293 verified login, the character
list and Clearfell Encampment load on 2026-12-19. A second session (2026-12-19/20, a Ranger, client sha256
`e2631a38…`) verified:

- **Renly's reward.** A pick in the reward window (S→C `0xa8`) is C→S wire `0xb6`, one of the two ids 1.0 inserted
  before the buy, with the buy's 16-byte layout. `Poe2WireIds.Client100` maps it to `InstanceNpcsPoe2.RewardPickId`,
  which only claims a reward. Before, the id had no number and the pick did nothing.
- **Movement.** The client plays in lockstep on localhost and sends only the direction. `patch_position.py` now knows
  the 1.0 client (network mode at `+0x68c`, cell at `+0x44c`): the moves carry the cell and the echo no longer pulls
  the player back. Its `action-never` site drops the 46-cell rule for a `0x1c8` from-cell too, since the estimate
  between moves can be 50 or more cells off while a skill plays. The server also keeps the walk going through a 1.0
  skill with UsableWhileMoving (the bow attacks): the client walks on through them.
- **The weapon stance.** In lockstep the Actor's stance listener (`0x142224b40`) returns at once for a server object,
  so the player kept stance "default" after the first area: bow skills played a melee swing with no arrow
  (`PeekCombo failed! [ stance: default ]`). `patch_position.py`'s `stance` site lets it run.
- **Equipment changes.** The Actor update's skill-change bit is `0x04` on 1.0 (`0x08` on 0.5.5); `0x08` now opens
  a list of MinionType entries, and the client crashed reading a skill change as one (`0x1402b0811`, a weapon put
  back on).

Poisonburst Arrow still flies as a plain arrow: its burst and poison are not built.

## Before a playable release

1. Verify a disposable live session on the exact target build. Check login, character list, area load, movement,
   camp exits in both directions, combat and reconnect. Test a full backpack and a held stack across reconnects.
2. Verify message boundaries marked as estimates in `Poe2WireIds`. The 1.0 profile suppresses the old variable
   message for scripted events and links between quest objects. The Fallen Hooded One sequence needs a live check.
   The buff implementation list is empty upstream, so implementation-specific counts still need confirmation.
3. Check world generation with repeated seeds, NPC placement, objectives and save recovery in a second area.
   Compare with the older regression fixtures when they are available. Keep old saves backed up.
4. Publish a compatibility claim only for builds with recorded live results. Preserve the 0.5.5 release separately.
