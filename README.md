# LocalExile2 · Path of Exile 2

A local C# server for the **PoE2 1.0 Steam client**, built with .NET 10. The project is in development. A full campaign playthrough and endgame compatibility still need verification.

**[Open the feature tracker](https://ehco.github.io/LocalExile2/)** · [Roadmap and milestones](Agents/Roadmap.md) · [Give an AI a task](Agents/roadmap/START.md) · [Build and test](Agents/GettingStarted.md)

## What works

The automated server route starts in Clearfell Encampment, talks to Renly, travels into Clearfell, fights a monster, collects loot and returns to town. It uses private local PoE2 data and simulated input. The offline tests also cover combat, gear, stash, character saves and rejoining.

Live checks on Steam build **27491293** covered login, Clearfell Encampment, movement, sword combat and
inserting and removing jewels on **Echo of Kalandra**. The identified sword grants level 20 Reflection.
The double emerges in a flash of glass, takes on the character's appearance and uses equipped sword attacks.
Watch the [44-second showcase](https://youtu.be/MHzOqFWf6b4) or the [Short](https://youtube.com/shorts/S11qj7gQRoE).
[Try Echo of Kalandra](Agents/docs/poe2-1.0.md#try-echo-of-kalandra) covers the required local data,
skill bar, sockets and known limitations.

See [current status](Agents/Status.md) for the limits of these checks and the [1.0 guide](Agents/docs/poe2-1.0.md) for data generation, moving attacks, Renly and the sword.

## Run the tests

From the repository root with the .NET 10 SDK, run the following in PowerShell.

```powershell
dotnet build GameServer.slnx -c Release
dotnet test GameServer.slnx -c Release --no-build
```

The default suites run without an installed game, extracted tables or a test-name filter. Only the real-map integration test needs [a private PoE2 stage](Agents/docs/poe2-1.0.md#generate-a-private-trial-dataset). Set `LE2_STAGE` to that folder to include it.

## Contribute

Open a task in the [tracker](https://ehco.github.io/LocalExile2/) to see the evidence, source files and acceptance checks. **Claim on GitHub** opens a prefilled public issue. Submit it, refresh the tracker and check for overlap before editing. A pull request with the ID in its title marks the task in review. Completion requires proof on `main`.

Select **Work with AI** for the queue prompt, or **Copy AI prompt** on a task for a single assignment. The [AI guide](Agents/roadmap/START.md) explains permissions and handoff. With Python 3.11+ and the GitHub CLI signed in, preview the next assignment without posting anything.

```powershell
python -B scripts/dev/poe2_work.py next
```

Read [AGENTS.md](AGENTS.md) and the [technical notes](Agents/docs/README.md) before opening a PR. The archived [0.5.5 release](https://github.com/Ehco/LocalExile2/releases/tag/v0.5.5) remains available for older installations.

## Scope and attribution

LocalExile2 is an independent local testing and educational project. It has no affiliation with or endorsement from Grinding Gear Games or [LocalExile](https://github.com/LocalExile/LocalExile). It does not support unauthorized public servers. Game files, accounts, local data and keys stay on your machine. You need your own PoE2 installation for the private integration route. See the [license](LICENSE) and [third-party notices](THIRD-PARTY-NOTICES.md).

## Contributors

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
