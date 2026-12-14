# PoE2 1.0 development

This branch runs the PoE2 server in either the original 0.5.5 profile or an experimental 1.0 profile.
The [0.5.5 release](https://github.com/Ehco/LocalExile2/releases/tag/v0.5.5) remains the reference for older installations.
Use separate data directories and disposable saves for each build. Keep the 0.5.5 checkout for regenerating its data.

## What this branch includes

- The corrected [0.5.5 release commit](https://github.com/Ehco/LocalExile2/commit/d89dac53bb497819fa11606cd73f6fd51a1a772b), including the inventory and stash fixes and [@fdarkam's early port](https://github.com/Ehco/LocalExile2/pull/1).
- [@sealils](https://github.com/sealils/LocalExile2/tree/49d4914c4825b6070fb9654db6052d138ce8591e) contributed PR #5 and the following 224 commits covering simulation, bosses, combat, areas and progression. The merge retains that history.
- [@overabstractor](https://github.com/overabstractor/LocalExile2/tree/c70a7e49c576598fd641d34f2182122f5e1f7e7f) contributed the 1.0 message mappings, layouts, stat changes, terrain variant and data tools used here. Their fork covers Steam builds 27347227 and 27353744. This branch leaves out viewer integration, automatic pickup, automatic ground cleanup and the client preparation package.

The login connection selects its own codec, keeping the PoE1 and older PoE2 messages separate. The PoE2 instance
profile is selected once at process startup. The default remains 0.5.5. Set `Game_CLIENT=poe2` and
`Game_POE2_BUILD=1.0` in both server environments for 1.0. Leave `Game_POE2_ID_SHIFTS` unset to use the built-in mapping.

## Reproduce the offline tests

From the repository root with .NET 10 in PowerShell, run each profile in a fresh test process.

```powershell
dotnet build GameServer.slnx
if ($LASTEXITCODE) { throw 'Build failed' }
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
| 0.5.5 | 2,349 passed | 139 passed | 32 passed | 1,032 / 1,617 |
| 1.0 | 2,349 passed | 139 passed | 32 passed | 1,033 / 1,616 |

All Gateway failures also occurred on the 0.5.5 release in the same environment. The earlier run lacked PoE1
fixtures. One timing-sensitive projectile test passed only on the 1.0 run. That difference does not establish a fix.
The shared walkability comparison still needs the original PoE1 captures.

[LocalSessionPoe2Tests](../../tests/GameServer.Core.Tests/LocalSessionPoe2Tests.cs) exercises both directions of the
login codec, character listing, Play, area entry, movement, inventory changes and rejoining. It uses synthetic
messages, an in-memory account store and a deterministic area assignment. The Gateway separately accepted and
closed a loopback connection in the 1.0 profile. Neither check establishes real client playability.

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
python -B scripts/re/poe2/install_data.py
```

The generator creates a fresh directory under `artifacts/`. It writes a manifest with the Steam build and filenames,
logs for each stage, and a private `data/` tree. Use `--stage` for a specific new directory. An existing destination
is rejected. Nothing is installed over active data. Only use output from a completed run with `partial` set to
`false`. Keep the generated files out of Git.

On Steam build **27353744**, all 17 steps completed and produced 21 JSON files, including 52 server-object types.
All 134 inventory definitions matched the installed table. The plain topology variant changes from 57 to 58.
Selecting the older variant on the new build prevented Clearfell Encampment from generating.

## Before a playable release

1. Verify a disposable live session on the exact target build. Check login, character list, area load, movement,
   camp exits in both directions, combat and reconnect. Test a full backpack and a held stack across reconnects.
2. Verify message boundaries marked as estimates in `Poe2WireIds`. The 1.0 profile suppresses the old variable
   message for scripted events and links between quest objects. The Fallen Hooded One sequence needs a live check.
   The buff implementation list is empty upstream, so implementation-specific counts still need confirmation.
3. Check world generation with repeated seeds, NPC placement, objectives and save recovery in a second area.
   Compare with the older regression fixtures when they are available. Keep old saves backed up.
4. Publish a compatibility claim only for builds with recorded live results. Preserve the 0.5.5 release separately.
