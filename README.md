# LocalExile2 · PoE2 1.0 development

**PoE2 1.0 is the active server profile.** The [0.5.5 release](https://github.com/Ehco/LocalExile2/releases/tag/v0.5.5)
is archived for older installations. Start with the [1.0 test instructions](Agents/docs/poe2-1.0.md).

Live checks on Steam build **27491293** covered login, Clearfell Encampment, movement, sword combat and
inserting and removing jewels on **Echo of Kalandra**. The identified sword grants level 20 Reflection.
The double emerges in a flash of glass, takes on the character's appearance and uses equipped sword attacks.
Watch the [44-second showcase](https://youtu.be/MHzOqFWf6b4) or the [Short](https://youtube.com/shorts/S11qj7gQRoE).
[Try Echo of Kalandra](Agents/docs/poe2-1.0.md#try-echo-of-kalandra) covers the required local data,
skill bar, sockets and known limitations.

The repeatable Clearfell route on build 27353744 uses simulated client input.
The older client setup instructions below refer to 0.5.5.

[Renly and moving attacks](Agents/docs/poe2-1.0.md#renly-and-moving-attacks) covers reward choices,
walking during bow attacks and the optional weapon stance update for build 27491293.

## Important Notice
It's important to note that LocalExile2 is not an official Grinding Gear Games product, and it is not affiliated with or endorsed by Path of Exile 2 or Grinding Gear Games. LocalExile2 does not in any case sponsor nor support illegal public servers. If you use this project to run an illegal public server and not for testing and learning it is your own personal choice.

LocalExile2 is an independent project: it is not affiliated with, endorsed by, or maintained by the upstream [LocalExile](https://github.com/LocalExile/LocalExile) project for Path of Exile 1, and that project does not support or track PoE2.

This project is for fun and education only. It is intended for local-gameplay with no internet much like MMO Solutions (TrinityCore, AzerothCore, MangOS).
People contribute to this project with help from Claude Opus 5.5. Pull requests are welcome. I'm running only on two pro subs
and Im broke and unemployed, so help out folks.

## Getting started

The [1.0 guide](Agents/docs/poe2-1.0.md) covers the build, data generation and offline walkthrough.
The [older handoff](HANDOFF-POE2.md) preserves the 0.5.5 setup notes.

**[Open the Gateway tracker](https://ehco.github.io/LocalExile2/)** to claim work, see who is testing each
case, review verified fixes or copy a focused AI prompt. The [contributor guide](Agents/docs/gateway-failures/README.md)
explains the 1,617 baseline failures and how to verify results.

**[Start an AI contributor](Agents/docs/gateway-failures/START.md)** or select **Work with AI** in the tracker.
The queue checks current claims and pull requests before selecting a test method. Preview the next assignment with
`python scripts/dev/gateway_work.py next` after fetching main and signing in to the GitHub CLI.

## About the project
A local, from-scratch server for the **Path of Exile 2** Steam client, written in C# (.NET 10) to serve the client's
own network protocol. You play on your own machine against servers running on 127.0.0.1.

LocalExile2 is based on the [LocalExile](https://github.com/LocalExile/LocalExile) project — credit to its
authors and contributors for the work this builds on. It is an independent project and is not affiliated with LocalExile.

This project is not affiliated with or endorsed by Grinding Gear Games or by the LocalExile project. It contains **no game files, keys or game data**.
You need your own installed copy of the client, and everything the servers need is generated locally from it.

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

## Status on PoE2 0.5.5

The results below describe older November 2026 client sessions. The 1.0 test results are [tracked separately](Agents/docs/poe2-1.0.md).

The whole session is served by these servers: Steam login → character screen → camp → walking, and on the build before
the 2026-11-13 hotfix, the rest of the gameplay below as well.

| Stage | State | Seen live |
|---|---|---|
| Steam login: DH key exchange, Salsa20, token login, leagues | works | **2026-11-13 client** |
| Character list, character detail, Play | works | **2026-11-13 client** |
| Instance ticket, `0x14` instance info, Gateway opening, area load | works | **2026-11-13 client** |
| Player object, 121 inventories, lockstep frames (`0x2f5`/`0x2f4`), walking | works | **2026-11-13 client** |
| Camp NPCs, dialogue, quest flags, waypoint travel | works | 0.5.5f (2026-11-10) |
| Skills and the skill bar, Punch, the dodge roll, hits, monster death | works | 0.5.5f |
| Monster chase and swings, player death and resurrect | works | 0.5.5f |
| Town ↔ Clearfell through the exits, experience and levels | works | 0.5.5f |
| Passive tree: allocate, saved, stats in the sheet | works (the refund click does not go through yet) | 0.5.5f |
| Skill gems: the gem window's cut, the gem's skill | works; its ground hits are not seen live yet | 0.5.5f |
| Flasks, inventory moves, equipment drops | written, **not** seen live yet | — |

Login keys are generated from whichever client is installed and `patch` re-detects the layout and verifies what it
wrote before saving, so a Steam hotfix does not silently produce a broken client: the 2026-11-13 build is patched and
plays. The message ids are translated per build (`Poe2WireIds`: everything from `0x2f1` up is 3 higher on 0.5.5f and
that also held for the hotfix). Details: [PORTING-POE2.md](PORTING-POE2.md), waves 34–38.

### What it does not do yet

- **The game data is generated per machine, and a fresh checkout has none of it.** The client still logs in and plays,
  but against an empty world: walks go through walls (no walk map), no monsters, no NPCs, no exits, no quests, no
  drops, no skills from gems. The Gateway names the missing file when you enter an area. Generating it needs a live
  client, Frida and the Steam bundles — [HANDOFF-POE2.md](HANDOFF-POE2.md), "Setting up a machine".
- **Every address is PoE2 0.5.5e's.** Only the message ids are per build; the Frida scripts and the walk-map capture
  still pin 0.5.5e, so they refuse a newer exe (the capture checks the bytes it hooks) until they are re-pointed.
- **Written but not tested live:** flasks, inventory moves, equipment drops, `set_progress`. The handoff lists them
  with the wave that added each.

## Getting Started

**Full guide: [HANDOFF-POE2.md](HANDOFF-POE2.md).** It covers the PoE2 setup, the generated data, the live-test
procedure and a troubleshooting table, written for people and for AI agents.

In short (Windows, .NET 10 SDK, your own PoE2 Steam client):

```powershell
dotnet build GameServer.slnx -c Release

# server keys and a patched client, straight from the installed exe
New-Item -ItemType Directory -Force data\poe2 | Out-Null
dotnet run --project src/GameServer.Auth -c Release -- keygen "<install>\PathOfExileSteam.exe"
dotnet run --project src/GameServer.Auth -c Release -- patch "<install>\PathOfExileSteam.exe" data\poe2\PathOfExileSteam.patched.exe

# the two servers
$env:Game_CLIENT="poe2"; dotnet run --project src/GameServer.Gateway -c Release --no-build   # 6112
$env:Game_CLIENT="poe2"; $env:Game_LOGIN_PORT="<port>"; dotnet run --project src/GameServer.Auth -c Release --no-build

# the client: patched exe in, launched directly (the Steam launcher stub checks GGG's signature)
Copy-Item data\poe2\PathOfExileSteam.patched.exe "<install>\PathOfExileSteam_le2.exe"
$env:SteamAppId = $env:SteamGameId = "2694490"
Start-Process "<install>\PathOfExileSteam_le2.exe" -ArgumentList "--nopatch" -WorkingDirectory "<install>"
```

Two things that cost time if you miss them:

- **`<port>` is not fixed.** It is the port on the `127.0.0.1` entry of `<install>\gateway_list.txt` — that file is what
  the client dials, and each machine has its own. On the machine this was verified on the entry is
  `America;...;127.0.0.1:21262`, so Auth ran with `Game_LOGIN_PORT=21262`; other setups use 21265. Read your own file.
  Point the login hostname at it too: add `127.0.0.1 mel.login.pathofexile2.com` to
  `C:\Windows\System32\drivers\etc\hosts`, and set `gateway_auto_select=false` plus `gateway_id=<that region>` in
  `Documents\My Games\Path of Exile 2\poe2_production_Config.ini`. Undo both to play on the real servers.
- Every Steam login opens one local account (default `steam`) and, on first use, one character (default `Exile`, a
  Witch). They live in `data/saves.db`. Auth and the Gateway share `data/instance-secret.bin`, which the Gateway
  creates on first start.

## Ports

| Project | Role | Port |
|---|---|---|
| `GameServer.Auth` | login server; also generates keys and patches the client to trust them | the `gateway_list.txt` port (21262 or 21265), 127.0.0.1:20495 control |
| `GameServer.Gateway` | instance (game) server | 6112 |
| `GameServer.Patch` | local patching server, so the client never contacts the real patch servers; also edits the GGPK gateway list | 12995, http 8080 |
| `GameServer.Host` + `GameServer.DevClient` | dev account service (register accounts, create characters) | 7000 |
| `GameServer.Core` | protocol, crypto, accounts, instance registry | |
| `GameServer.Data` | GGPK / bundle / `.dat` readers | |
| `GameServer.Storage` | JSON account store | |

The PoE2 side lives in `src/GameServer.Core/Protocol/**/*Poe2.cs` (login dialect, crypt, instance messages, wire ids),
`src/GameServer.Gateway/Program.Poe2.cs` (the instance server) and `src/GameServer.Core/World/Poe2*.cs` (areas, monsters,
items, quests, passives, gems). Data generators are in `scripts/re/poe2/`, the walk-map capture in `scripts/walkmaps/`.

## Tests

```powershell
dotnet test tests/GameServer.Core.Tests -c Release   # 779 pass
dotnet test tests/GameServer.Data.Tests -c Release   # 34 pass
```

`GameServer.Gateway.Tests` needs a LocalExile checkout with `data/tables`; without one its 2538 tests fail before they
start. That is an environment gap, not a code failure.

The rules for working here (line endings, what never goes in git, one wave per commit) are in [AGENTS.md](AGENTS.md).

## Contributing

People and AI agents are both welcome. Start with [AGENTS.md](AGENTS.md): the rules, then
[HANDOFF-POE2.md](HANDOFF-POE2.md) (where the PoE2 port stands, how to rebuild a machine),
[Agents/Status.md](Agents/Status.md) (what works) and [Agents/Roadmap.md](Agents/Roadmap.md) (what to build next).
[Agents/docs/](Agents/docs/README.md) is the protocol reference; PoE2's differences are in
[PORTING-POE2.md](PORTING-POE2.md).
