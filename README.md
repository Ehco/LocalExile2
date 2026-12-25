# LocalExile2

A local C# server for **Path of Exile 2**, built with .NET 10. PoE2 **1.0** remains the default. The **1.0.1** profile adds gamepad controls. Start in Clearfell Encampment for testing, or opt into the Riverbank introduction and the Bloated Miller fight. The campaign and endgame are still in development.

[Latest source release](https://github.com/Ehco/LocalExile2/releases/latest) · [Feature tracker](https://ehco.github.io/LocalExile2/) · [Build guide](Agents/GettingStarted.md) · [PoE2 data setup](Agents/docs/poe2-1.0.md#generate-a-private-trial-dataset)

## What you can test

| Area | Examples | Coverage |
| --- | --- | --- |
| Campaign | Earn Renly’s reward, leave camp, fight in Clearfell and return with loot. | [Routes and client observations](Agents/docs/poe2-1.0.md#run-the-clearfell-route) |
| Combat | Check hit timing, projectile chains, summons, dodge rolls and boss phases. | [Skills](Agents/docs/poe2-gem-requirements.md) · [Act 1 bosses](Agents/docs/poe2-act1-bosses.md) |
| Inventory | Move items between inventories, review a vendor offer and reconnect with a full backpack. | [Saves and trading](Agents/Status.md) |
| Endgame | Check a map’s objectives before spending a waystone and re-enter through a portal. | [Hub access](Agents/docs/poe2-endgame-unlock.md) · [Waystone recovery](Agents/docs/poe2-1.0.md#waystone-recovery) |

The [v1.0.6 release notes](Agents/releases/v1.0.6.md) cover gamepad bindings, stair travel, weapon quality and save fixes. Endgame is opt-in. A complete campaign playthrough and a live waystone run still need verification.

## Build and test

Install the **.NET 10 SDK** and run these commands from the repository root. The offline suite works without an installed game.

```powershell
dotnet build GameServer.slnx -c Release
dotnet test GameServer.slnx -c Release --no-build
```

**To test real maps**, follow the [private data guide](Agents/docs/poe2-1.0.md#generate-a-private-trial-dataset). It uses your own Steam installation, Python 3.11+ and Node.js. The map tests skip until you point `LE2_STAGE` at a matching dataset. They use simulated input.

**Upgrading?** Back up saves and keep your working data. For PoE2 1.0.1, set `$env:Game_POE2_BUILD = '1.0.1'` for the exporter, tests and both servers. [Generate and verify a separate dataset](Agents/docs/poe2-1.0.md#generate-a-private-trial-dataset) from a matching installation to pick up the new attack timing and animation data. Keep private data out of Git and bind local servers to loopback. The [0.5.5 archive](https://github.com/Ehco/LocalExile2/releases/tag/v0.5.5) remains available for older installations.

## Server mods

Put a mod in `mods/<Name>/<Name>.dll` under the Gateway's working folder. It loads within a few seconds, also while you play. Type `/mods` in game to list what loaded. A mod is C# code with the server's own rights, so install only what you trust. [Write your own](Agents/docs/modding.md), starting from [the sample](samples/HelloMod/HelloMod.cs).

## Pick up a task

1. Open the [tracker](https://ehco.github.io/LocalExile2/) and choose an available task. Each entry includes evidence, source files and acceptance checks.
2. Use **Claim on GitHub**, submit the issue and refresh to check for overlapping work. Put the task ID in your pull request title.
3. Include a reproducible check with the change. The tracker reads completion evidence from `main`.

For an AI assistant, use **Copy AI prompt** on a single task or **Work with AI** for the [queue guide](Agents/roadmap/START.md). With Python and the GitHub CLI signed in, preview the next assignment without posting anything.

```powershell
python -B scripts/dev/poe2_work.py next
```

[Contributor instructions](AGENTS.md) · [Roadmap](Agents/Roadmap.md) · [Technical notes](Agents/docs/README.md)

## Contributors

Thanks to [@keepprogress](https://github.com/keepprogress) for testing weapon quality and fixing stair travel, and [@liberodark](https://github.com/liberodark) for the PoE2 1.0.1 and gamepad work in v1.0.6.

Thanks to [@keepprogress](https://github.com/keepprogress), [@hoecakes](https://github.com/hoecakes) and [@Huey10086](https://github.com/Huey10086) for the v1.0.5 contributions, and [@mingyue8621](https://github.com/mingyue8621) for the [Riverbank start and click-to-move](https://github.com/Ehco/LocalExile2/pull/10).

<details>
<summary>Project origins and earlier contributions</summary>

LocalExile2 builds on the work of the [LocalExile contributors](https://github.com/LocalExile/LocalExile/graphs/contributors).

- [@fdarkam](https://github.com/fdarkam) brought the PoE2 port from login and character creation through
  Clearfell gameplay on 0.5.5e and 0.5.5f, including combat, area travel and progression
  ([PR #1](https://github.com/Ehco/LocalExile2/pull/1), waves 3–36).
- [@sealils](https://github.com/sealils) (Catwarezz) contributed work on movement, skill bar saves, minion gems,
  level generation, combat, items and stash support for Steam build 26744644 in
  [PR #5](https://github.com/Ehco/LocalExile2/pull/5). This branch also incorporates
  [their later work](https://github.com/sealils/LocalExile2/commit/49d4914c4825b6070fb9654db6052d138ce8591e)
  on later acts, endgame, monster behavior, skills and server timing.
- [@overabstractor](https://github.com/overabstractor) mapped the 1.0 login and instance messages, inventory layouts,
  stat IDs and table changes. The 1.0 server and staged data tools adapt
  [their work](https://github.com/overabstractor/LocalExile2/tree/c70a7e49c576598fd641d34f2182122f5e1f7e7f).
- [@osmnbtrclk](https://github.com/osmnbtrclk) contributed the 1.0 reward message, moving attacks, stance and levelgen build fixes in [PR #8](https://github.com/Ehco/LocalExile2/pull/8).

</details>

## Scope and license

LocalExile2 is an independent educational project for local testing. It has no affiliation with or endorsement from Grinding Gear Games or [LocalExile](https://github.com/LocalExile/LocalExile). It does not support unauthorized public servers. Source releases exclude the game client, generated game data, accounts, saves and keys.

[License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md)
