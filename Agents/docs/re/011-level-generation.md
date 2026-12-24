# PoE2 level generation

The Gateway uses `ServerLevelsPoe2` and `Poe2Level.Generate` with Steam `Bundles2`. The [1.0 setup guide](../poe2-1.0.md#generate-a-private-trial-dataset) covers the required local installation, .NET 10, Node.js and the locked decoder dependency. Run from the repository root. Set `LEVELGEN_POE2_BUNDLES` for a custom library.

```powershell
dotnet build scripts/re/levelgen/LevelGen.csproj -c Release
dotnet scripts/re/levelgen/bin/Release/net10.0/LevelGen.dll poe2 level 1 G1_town G1_2 G1_4
```

## A reproducible starting point

Steam build 27491293 with the 1.0 profile generated these three areas from seed 1 in the PoE2-only build.

| Area | Tile hash | Walkable cells | Placed objects |
|---|---:|---:|---:|
| G1_town | 892597717 | 21,190 | 81 |
| G1_2 | 13315637 | 520,562 | 30 |
| G1_4 | 326038131 | 911,636 | 51 |

Compare the same build, area and seed. A matching tile hash alone cannot establish that a quest object is reachable, that exits are paired correctly or that a player can return. Use the [Clearfell route](../poe2-1.0.md#run-the-clearfell-route) and [multi-seed task](https://ehco.github.io/LocalExile2/#WORLD-01) for those checks.

Use `scripts/re/levelgen/lg.ps1 poe2 files G1_town` to inspect the terrain files and identify missing or unparseable entries.
Use `scripts/re/levelgen/lg.ps1 poe2 graph G1_town` to inspect the topology, including room slots and edges.

## Seeds that stop the generator

The camp uses seed 1. Every other area gets a random seed, so a seed that stops the generator can reach a player.
On Steam build 27491293 with the 1.0 profile, 8 of 240 random seeds failed for G1_4 and none of the same 240 failed for G1_2.
Six stopped with `Mismatching ground types` and two with `Failed to find suitable fill tile/room`. Three seeds from an earlier sample also stop with `Mismatching ground types`, each in a fresh process:

```powershell
dotnet scripts/re/levelgen/bin/Release/net10.0/LevelGen.dll poe2 level 1090313099 G1_4
dotnet scripts/re/levelgen/bin/Release/net10.0/LevelGen.dll poe2 level 1397430462 G1_4
dotnet scripts/re/levelgen/bin/Release/net10.0/LevelGen.dll poe2 level 252594745 G1_4
```

Without a capture the Gateway then serves the area with no collision, objects or exits. `Poe2LaterRescue` sends players back to town only from later acts. The cause is open. No client trace of these seeds exists, so it is unknown whether the client can build them.

## The model of a waypoint a tile places

A tile's `.tmd` record can hold a name, a mesh and an `.ao` of its own. The server sends a waypoint or a transition with
the record's `.ao` when there is one, else with the virtual `<.tdt folder>/<name>.ao`
(`TileObject.OwnModel`, `LevelGenerationTests.A_waypoint_a_tile_places_has_its_records_own_model`).

Ogham Manor's waypoint (`Manor_Entrance_01.tmd`) has all three. With any other name the 1.0 client logs
"… is non-virtual and does not have a physical file" and stays on the loading screen. Tried on build 27491293, seed 1:

| Model sent | Client |
|---|---|
| `…/Features/Manor_Entrance_01_exact_Waypoint.ao`, the virtual name | Stays on the loading screen |
| the mesh, `;` and that name | Stays on the loading screen |
| the mesh, `;` and `…/Waypoints/Manor_Waypoint_01.ao` | Stays on the loading screen |
| `Metadata/Terrain/Doodads/Waypoints/Manor_Waypoint_01.ao`, the record's own | Loads. The waypoint is drawn and opens its panel |

Of the 13,476 `.tmd` files in that build, two more have a waypoint of this form, `waypoint_machinarium.tmd` and
`waypoint_doryani.tmd`. They were not tried.

## Comparing local traces

- **PoE2 trace diff:** `lg.ps1 poe2 diff <area> <seed> [trace]` (`Poe2Diff.cs`, `Poe2Trace.cs`) runs the port on PoE2's
  files with `LevelRandom.Poe2Log` on. That log records the PoE2 kinds: `n`, `g` for Range with its lo, `i` for a direct
  Uniform (the shuffles), `r` for a direct raw draw, and `l` for one LcgBelow(n) per pick (840 for the orientation).
  The command compares the port's draws with the trace's and reports, in order:
  - the client draws made before the port's first, skipped (the world-map pre-pass);
  - the first divergence: index, kind, caller VA, argument and result, with the port's `Type.Method:line` and stage;
  - the rest as resynced difference blocks;
  - then the graph snapshots, the tiles, the tile hash, the doodads (order and set) and the walk grid.

  `u`/`g`/`i` compare as one family, and a kind-only difference is reported apart. `L` records are skipped, and `r`
  records too unless `--raw` is given. The `LEVELGEN_POE2_*` switches apply. Options: `--from N`, `--no-align`,
  `--around N`, `--blocks N`, `--all`. Tests: `Poe2TraceDiffTests` (made-up traces). G1_town seed 1 matches the
  client's 1205 draws, its tiles and its tile hash. The port draws one orientation `l(840)` that the client does not,
  and the client makes 646 more draws after the doodads.
- **What the PoE2 Gateway serves:** `lg.ps1 poe2 level [seed] [area…]` (all of Act 1 without areas) runs
  `Poe2Level.Generate` with no switches, as the Gateway does, and prints per area the time, size, doodads, objects,
  tile hash, each exit's room and entrance index, and the self-check against a capture. `lg.ps1 poe2 <area> <seed>`
  and `poe2 all` compare the objects through `Poe2Objects` too, and list the league lines left out; without a capture
  they still build the walk grid and the objects. `poe2 all` runs the four captured areas: G1_town, G1_2, G1_3 (the
  Mud Burrow, a `.dgr`, recorded 2026-11-29) and G1_4.

For implementation history of the shared terrain algorithms, consult the [archived generator notes](https://github.com/Ehco/LocalExile2/blob/965c2b49796275cbb06e1e192415cb5a9aea9ae3/Agents/docs/re/011-level-generation.md). The active generator reads PoE2 files only.
