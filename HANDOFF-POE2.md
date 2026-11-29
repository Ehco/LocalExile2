# PoE2 port — handoff

Read this first if you are picking up the PoE2 work. It covers where things stand, how to rebuild the test setup
from nothing, how to run a live test, and what to do next. The wave-by-wave findings (addresses, message layouts,
live results) are in [PORTING-POE2.md](PORTING-POE2.md). This file points into it and does not repeat it.

Last updated 2026-11-13 (wave 37). **Steam pushed another client that day** (78,442,328 bytes, sha256 `37f3268e…`, Steam build 26650308); its key order is still 0.5.5f's. Wave 37 fixes the layout detection that called it PoE1 and patched the wrong offsets, adds `--layout` and a build fingerprint, and makes `patch` verify what it wrote — but **nothing else is checked against this build**: every message id and address below is 0.5.5e's.

**Where the 0.5.5f work left it (2026-11-10).** Steam replaced 0.5.5e on 2026-11-06 and
the 0.5.5e client no longer starts on the updated data. Waves 34 to 36 (PORTING-POE2.md) ported what changed: the key
layout in the exe, the login's `0x14`, the instance ids (everything from `0x2f1` up is 3 higher on the wire; the code
keeps 0.5.5e's ids and `Poe2WireIds` translates) and `0x29`. Seen live on 0.5.5f: login, the camp, NPCs, the walk,
skills, the change of area to Clearfell and a fight there. The addresses in this file and in PORTING-POE2.md, and
the Frida and walk-map scripts, are still 0.5.5e's: do not use them on 0.5.5f.

Still open from 2026-11-05: the live test of wave 30 (the gem window) showed an uncut gem cut and the skill gem's
skill usable (PORTING-POE2.md, "Wave 30 follow-up"); its hits at the ground are written but not seen live yet.
Waves 29 and 31 to 33 are not tested live; wave 28 (the passive skill tree) was, except the refund click (see "Wave 28
follow-ups"). First thing: check Rolling Slam's hits live, then the "To check live" lists of waves 29 to 33.

## Where it stands

The real PoE2 Steam client (0.5.5e, patched with our login keys) logs in to our Auth with its Steam ticket and
enters Clearfell Encampment, served by our Gateway. Characters are created on the client's create screen and chosen
on its character screen; the player enters as the saved character (name, class model, level). The player has a HUD
and inventories, the area is drawn, and the player walks. The server's estimate of where the player is stops at
walls. Walking into the camp's gate takes the player to Clearfell, and its exit back returns to the camp. Clearfell's
monsters chase the player and hit it. The player has Punch and the dodge roll on its skill bar; Punch on a monster
walks the player to it and punches; the monster loses life and dies, and the kill gives experience (the level is saved).
At 0 life the player dies, gets the death screen and can resurrect at the area's arrival point. The camp's NPCs,
waypoint, stash and well are there; an NPC's dialogue plays its talks and sets the character's quest flags, which
are saved and drive the NPCs' states; the waypoint opens the World panel and travels to an activated waypoint. The
passive tree allocates and refunds nodes, saves them, and their stats reach the character sheet.

| Part | State | Where |
|---|---|---|
| Login crypto (DH, DSA, Salsa20) | Works; ported unchanged from PoE1. The patched client accepts our handshake. `patch` also takes the 0.5.5f exe (wave 34, not started yet) | `ClientLayout.Poe2_055e` / `Poe2_055f` in `LoginKeys.cs`; waves 1–3, 34 |
| Login messages | Mapped and tested: `0x04`, `0x05`, `0x0e`, `0x10`, `0x11`, `0x12`, `0x13`, `0x14`, `0x15`, `0x16`, `0x18`, `0x1b` (`LoginDialect.Poe2`) | `LoginMessagesPoe2.cs`; waves 4–6, 16 |
| Auth for the PoE2 client | `Game_CLIENT=poe2`: every Steam ticket opens one local account (a default Witch on first use). Characters of PoE2's 12 classes are created in the Standard family of leagues and chosen with Play; Play goes to Clearfell Encampment. | `LoginServerSession.cs`, `Poe2Classes.cs`, `GameServer.Auth/Program.cs`; waves 15–16 |
| Instance opening, encryption, area message | Done | `InstanceOpeningPoe2.cs`, `InstanceProtocolPoe2.cs`, `AreaInstancePoe2.cs`; waves 7–8 |
| Player object, inventories, enter area | Done. The player has the saved name, class (object type) and level, and its class's base life, mana and attributes at that level, plus its passives (no items) | `PlayerObjectPoe2.cs`, `Poe2CharacterStats.cs`, `InstanceInventoriesPoe2.cs`; waves 9–10, 16–17 |
| Lockstep frames (`0x2f5` / `0x2f4`) | Done; the world is drawn | wave 11 |
| Movement (C→S `0x63`, S→C `0x64`) | Done, with a server-side walk estimate | `InstanceMovementPoe2.cs`, `DirectionWalk.cs`; wave 12 |
| Gateway in PoE2 mode | `Game_CLIENT=poe2` | `Program.Poe2.cs`, `InstanceSessionPoe2.cs`; wave 13 |
| Walkability | Clearfell Encampment and Clearfell (seed 1); the estimate stops at walls (median 2 cells off live) | `scripts/walkmaps/poe2_walkmap.py`, `AreaLayouts.LoadCells`; wave 14 |
| Exits, change of area | Town ↔ Clearfell: exits from a capture of the level generation, `0x2f1` / `0x29` transfer, arrival by the exit back. Exits are taken by walking into them | `AreaTransitionObjectPoe2.cs`, `Poe2Areas.cs`, `poe2-walkmap.js`; wave 19 |
| Monsters | Placed from the captures at the area's level: types (`0x21`), blob, wake zone. No AI, attacks or hits; life is a placeholder | `MonsterObjectPoe2.cs`, `Poe2Monsters.cs`, `scripts/re/poe2/monster_varieties.py`; wave 20 |
| Skills, skill bar, attacks | Punch and the dodge roll in the Actor; the picker's list `0x66`, slot binding `0x5c`, skill use `0x1a5` echoed with `0x1c8` for targeted uses. No damage; slots kept per session only | `SkillsPoe2.cs`, `Poe2StartingSkills.cs`, `InstanceSkillsPoe2.cs`, `scripts/re/poe2/dat.py`; wave 21 |
| Hits, monster death | Punch hits land after the approach (`0x1cf` life, `0x1d3` stats); monster life from DefaultMonsterStats × LifeMultiplier; death at 0. No loot, no action hit `0x1fb` | `InstanceCombatPoe2.cs`, `InstanceSessionPoe2.cs`, `Poe2Monsters.cs`; wave 22 |
| Monster AI, player death | Aggro, chase (MoveTo `0x1e0`, no pathing), swings (`0x1c8`) and hits on the player; the death screen `0x6d`, resurrect C→S `0x6c` (teleport `0x1dd`) | `InstanceSessionPoe2.Monsters.cs`, `Poe2Monsters.AttackOf`; wave 23 |
| Experience, levels | A kill's experience in the Player component (`0x2f9`); a new level raises and refills life and mana and is saved to Auth; the total experience and the gold are saved at each change (`set_progress`, wave 29, untested live) | `InstanceSessionPoe2.Experience.cs`, `InstanceProgressionPoe2.cs`, `scripts/re/poe2/experience_levels.py`; waves 24, 29 |
| Drops, pickup | A kill may drop currency on the ground (`0x2f7` WorldItem, 35 % or `Game_POE2_DROP_CHANCE`), a gold pile (50 %, wave 29), an uncut gem (4 %, wave 30) and a white piece of PoE2 equipment of its level (12 %, wave 33; untested live); a click walks to it and puts it in the main inventory (`0x2fa`, `0xde`), a gold pile into the character's gold (`0x2db`). The main inventory and the cursor are saved (`set_items`, wave 31) | `InstanceSessionPoe2.Loot.cs`, `Poe2Inventory.cs`, `Poe2Items.cs`, `scripts/re/poe2/item_types.py`; waves 25, 29 |
| Starting weapon | The class's starting weapon in the main hand (`0xde` into Weapon1), drawn on the model, usable (Mods `+0x263` = 7) and swung with Default Attack at the weapon's values; monster damage scaled to 50 % (`Game_POE2_MONSTER_DAMAGE`). The weapon's own attack (Mace Strike, skill `0x104`, weapon set I source `0x40`) is granted and usable since the Actor's weapon records go out again (`0x324`); equipment is not saved | `Poe2StartingSkills.cs`, `InstanceSkillsPoe2.cs`, `InstanceSessionPoe2.Loot.cs`, `InstanceItems.cs`, `PlayerObjectPoe2.cs`, `Poe2Items.cs`; wave 26 and its follow-up |
| NPCs, dialogue, quest flags, waypoints | The town's NPCs, waypoint, stash and well are drawn; a click on an NPC opens its dialogue (`0xa3`), its options (`0xa1` / `0xa4`) set the quest flags (start, finish and Script flags) and play their talks, Buy opens an empty buy window (`0xaf`). The flags are saved per character (Auth), sent as a Player update (`0x2f9`) and recompute the NPCs' states (objects created again). The waypoint activates (town, click, 25 cells; `0x5a`), opens the World panel (`0x98`) and travels (`0x5b` → `0x2f1`, arrival by the waypoint), all live. No shop stock | `ServerObjectPoe2.cs`, `Poe2ServerObjects.cs`, `Poe2Quests.cs`, `InstanceSessionPoe2.Npcs.cs`, `InstanceSessionPoe2.Quests.cs`, `InstanceNpcsPoe2.cs`, `InstanceQuestsPoe2.cs`, `InstanceWaypointsPoe2.cs`, `scripts/re/poe2/server_objects.py`, `quests.py`; wave 27 |
| Flasks | A new character has a Lesser Life and a Lesser Mana Flask (inventory 12); a use (`0x70`) spends charges and recovers over the flask's time (`0x1cf`); kills give charges, resurrecting refills; untested live | `InstanceFlasksPoe2.cs`, `InstanceSessionPoe2.Flasks.cs`; wave 32 |
| Inventory moves | A click picks an item up to the cursor (`0x39`), a click with an item held places it (`0x38`: free cell, stack merge, swap, Shift for one); main inventory and cursor only, untested live | `InstanceItemsPoe2.cs`, `InstanceSessionPoe2.Items.cs`, `Poe2Inventory.cs`; wave 31 |
| Skill gems | A skill gem in the skill slots inventory (63) grants its skill (Actor skill list, `0x66`); the gem window's cut (`0x5f` / `0x60`) turns an uncut gem of the inventory into one; the gems are saved (`set_gems`); a new character starts with its class's gem (Characters StartSkillGem) and kills drop uncut gems. The cut and the skill's use work live (2026-11-05); its hits at the ground (two slams for Rolling Slam, `gems.json` combat values) are not seen live yet; supports and spirit gems refused | `Poe2Gems.cs`, `InstanceGemsPoe2.cs`, `InstanceSessionPoe2.Gems.cs`, `scripts/re/poe2/gems.py`, `cs_sigs.py`; wave 30 |
| Passive skill tree | The tree screen shows the character's nodes (`0x3a`), allocates (`0x3c`, with the attribute chosen); the allocations are saved per character (Auth `set_passives`) and their stats fold into the sheet (`0x1d3`). Points: (level − 1) + `Game_POE2_PASSIVE_POINTS`. The gold goes out (`0x2db`, `Game_POE2_GOLD`) and refunds (`0x3e`, `0x48`) cost GoldRespecPrices' gold server-side, but the client does not let a refund click through yet; no quest rewards, weapon sets, jewels or ascendancies | `InstancePassivesPoe2.cs`, `InstanceSessionPoe2.Passives.cs`, `Poe2Passives.cs`, `Poe2CharacterStats.cs`, `scripts/re/poe2/passives.py`, `scripts/re/frida/poe2-trace-refund.js`; wave 28 |

**Tests.** 773/773 pass:

```bash
dotnet test tests/GameServer.Core.Tests -c Release
```

**Git.**
- Branch `poe2-client-static-private`: the wave commits and the handoff commit, on top of `origin/main`
  (`a3da89a`, the upstream wave 1 checkpoint). The handoff commit holds this file and the tools marked "added with
  this handoff" below.
- **Nothing is pushed.** Upstream is https://github.com/Ehco/LocalExile2. It also has a `poe2-port` branch, still at
  `a3da89a`. Pushing, forking or opening a PR is the branch owner's call.

## Repository map for the PoE2 work

- **Protocol (Core, socket-free, unit-tested):**
  - `src/GameServer.Core/Protocol/Login/LoginMessagesPoe2.cs`, `LoginDialect` and the codec table switch in
    `LoginMessages.cs`, and the dialect parameter of `LoginMessageStream.cs`;
  - `src/GameServer.Core/Protocol/Instance/*Poe2.cs`;
  - `src/GameServer.Core/World/DirectionWalk.cs`.
- **Auth:** `src/GameServer.Core/Protocol/Login/LoginServerSession.cs` (answers both dialects; `SteamAccount`,
  `Poe2ClassRow`), `AccountService.LoginTrusted`, and in `src/GameServer.Auth/` the `Poe2Login` settings in
  `Program.cs` and the fixed start area of `InstanceDirectory.AssignStart`.
- **Server:** `src/GameServer.Gateway/Program.Poe2.cs` (branches off before the PoE1 startup) and
  `src/GameServer.Gateway/AreaLayouts.cs` (`LoadCells`, walk maps).
- **Tests:** `tests/GameServer.Core.Tests/*Poe2Tests.cs`, `DirectionWalkTests.cs`.
- **Quest state:** `Character.QuestFlags` / `Waypoints` in `src/GameServer.Core/Accounts/Models.cs`, the
  `set_quest_flags` / `set_waypoints` control ops (`InstanceControl.cs`, `InstanceDirectory.cs`), the tables in
  `src/GameServer.Core/World/Poe2Quests.cs`.
- **Passive tree:** `Character.Passives` (node | chosen node << 16), the `set_passives` control op, the nodes in
  `src/GameServer.Core/World/Poe2Passives.cs`, the sheet's modifiers in `Poe2CharacterStats.For`.
- **Live-test tools (added with this handoff):**
  - `scripts/dev/poe2-login-harness/`: the PoE2 login stand-in. It answers the handshake, token login, character
    list and Play, and sends the client to the Gateway on 6112.
  - `scripts/re/frida/poe2-track-player.js`: logs the client's own player cell.
  - `scripts/re/frida/poe2-trace-weapon-check.js`: logs the client's weapon requirement checks per skill (the hand
    types it used, the requirement, the verdict). Start it with `--follow` before the client; the client must not be
    started from an elevated PowerShell, or Frida cannot attach.
  - `scripts/dev/poe2_walk_compare.py`: compares the Gateway's echoes with that log.
- **Reverse-engineering tools:**
  - `scripts/re/poe2/` (`pe2.py`, `fn.py`, `around.py`, `callers.py`, `bytepat.py`; added with this handoff;
    `msg_sigs.py` / `world_sigs.py` for the S→C readers and `cs_sigs.py` for the C→S builders, wave 30):
    static disassembly of the PoE2 exe. The exe defaults to this machine's `G:\SteamLibrary\...` path; set
    `POE2_EXE` elsewhere.
  - `scripts/re/frida/run.py`: the Frida runner, also used for PoE1.
  - `scripts/walkmaps/poe2-walkmap.js` + `poe2_walkmap.py`: walk-map capture.
  - `scripts/re/poe2_login_keys.py`: checks the login key blobs on any build.
    - It ignores `POE2_EXE`: pass the exe path as its argument.
    - Its default is `C:\Program Files (x86)\Steam\...`.

## Setting up a machine

Once per machine. Everything generated here lives in `data/`, which git ignores. Never commit any of it.

1. **Software.**
   - .NET 10 SDK. On this machine it is user-local: `export DOTNET_ROOT="$USERPROFILE/.dotnet" PATH="$USERPROFILE/.dotnet:$PATH"`.
   - Python 3 with `frida` (17.x), `capstone` (5.x), `numpy` and `pefile`.
     - On this machine they are in the repo's `.venv` (git-ignored; frida 17.25.2, capstone 5.0.7). The Python on
       PATH has neither frida nor capstone.
     - Elsewhere: `python -m venv .venv && .venv/Scripts/pip install frida capstone numpy pefile`.
     - Every `python` command below means `.venv/Scripts/python`.
   - Steam, signed in to an account that owns PoE2, running.
2. **Pin the client build.** Everything is mapped against PoE2 0.5.5e (`poe2_production/tags/0.5.5e`, revision
   326410). The exe SHA-256 is `d46f4c27576122afc41a428eef96b3b4c75592a16827ed8c2204508ab06a455d`. A Steam update
   moves every address in PORTING-POE2.md.
   - **Steam moved to 0.5.5f on 2026-11-06** (SHA-256 `7e0d3665…947c834e`), and the 0.5.5e patched exe does not
     start on the updated data. `keygen` / `patch` take the 0.5.5f exe (wave 34) and the 0.5.5e keys stay valid; the
     login, the data generators and the instance protocol are good for 0.5.5f (waves 35 and 36). The addresses are
     still 0.5.5e's. After a game update, `scripts/re/poe2/table_changes.py` says what moved in the data, and
     PORTING-POE2.md, wave 36, has the method that found the moved message ids without the exe.
   - `poe2-walkmap.js` checks the bytes of the functions it hooks and refuses to run on another build.
   - `poe2-track-player.js` does not check them, and only attaches to a process named `PathOfExileSteam_le2.exe`.
3. **Server keys and patched client.** Run from the repo root, with `<install>` the PoE2 folder (here
   `G:\SteamLibrary\steamapps\common\Path of Exile 2`):
   ```bash
   dotnet run --project src/GameServer.Auth -- keygen "<install>/PathOfExileSteam.exe"
   ```
   ```bash
   dotnet run --project src/GameServer.Auth -- patch "<install>/PathOfExileSteam.exe" data/poe2/PathOfExileSteam.patched.exe
   ```
   - Create `data/poe2/` first (`mkdir -p data/poe2`). `patch` does not create its output folder, and it reports a
     missing folder as "file not found".
   - `keygen` writes `data/login-keys.json` and refuses to overwrite it. PoE1's Auth uses the same path.
     - On a machine with a PoE1 setup, give PoE2 its own file.
     - Pass it as keygen's 3rd argument, patch's 4th and the harness's 1st.
   - `patch` changes 636 bytes, all in the server static public and the DSA `y`.
   - On this machine both files already exist (copied from the session scratch folders on 2026-11-04).
   - Optional, Steam build 26744644: for smooth movement (no pull-backs at walls or turns), also run
     `python scripts/re/poe2/patch_position.py data/poe2/PathOfExileSteam.patched.exe` (PORTING-POE2.md, "A later
     client").
4. **Instance key secret.** `data/instance-secret.bin` is shared by the Gateway and the harness. The Gateway
   creates it on first start if it is missing. It already exists here.
5. **Redirect the login server.**
   - Add `127.0.0.1 mel.login.pathofexile2.com` to `C:\Windows\System32\drivers\etc\hosts`.
   - In `Documents\My Games\Path of Exile 2\poe2_production_Config.ini`, set `gateway_auto_select=false` and
     `gateway_id=Australia`.
   - The client then dials `127.0.0.1:21265` (the Australia entry of `gateway_list.txt`). That file is not edited.
   - Both are in place on this machine. **Undo them to play on the real servers.**
6. **Walk map of Clearfell Encampment.** Without it the Gateway logs "no walk map" and walks go through walls.
   Capture it once:
   ```bash
   python scripts/walkmaps/poe2_walkmap.py
   ```
   - Start it before the client and let the client load the camp (a normal live test, below).
   - It writes `data/walkability/G1_town_seed1.bin` + `.json` (759 × 690). It exists here.
   - The Gateway loads the walk map when the client connects. During the capture session, walks still go through
     walls; reconnect the client to use the new map.
7. **Monster varieties.** Without `data/poe2/monster-varieties.json` the Gateway logs "no monsters". Write it from
   the captures (`*.objects.json`) and the Steam bundles (`npm ci` in `Tools/ooz` first):
   ```bash
   python scripts/re/poe2/monster_varieties.py
   ```
   - Rerun it after capturing a new area. It exists here.
8. **Experience levels.** Without `data/tables/ExperienceLevels.json` the player stays level 1 and kills give nothing:
   ```bash
   python scripts/re/poe2/experience_levels.py
   ```
9. **Item types.** Without `data/poe2/item-types.json` monsters drop nothing:
   ```bash
   python scripts/re/poe2/item_types.py
   ```

10. **Server objects** (wave 27). Without `data/poe2/server-objects.json` the town has no NPCs, waypoint or stash.
    Write it from the captures and the Steam bundles (needs `.venv` and the user-local .NET for steamdump):
    ```bash
    python scripts/re/poe2/server_objects.py
    ```
    - It exists here (21 types). Rerun it after capturing a new area, and after wave 27 (its `talk` entries became
      objects with the options' flags; an older file does not load).
11. **Quest tables** (wave 27). Without `data/poe2/quests.json` the quest flags are kept but never sent to the client,
    and the World panel knows no waypoint (the Gateway logs it):
    ```bash
    python scripts/re/poe2/quests.py
    ```
    - It exists here (6252 flags, 103 waypoint areas, 402 areas with entry or granted flags). Rerun it after wave 27's
      live fixes ("granted" flags).
12. **Passive nodes** (wave 28). Without `data/poe2/passives.json` the tree works but no node grants a stat (the
    Gateway logs it):
    ```bash
    python scripts/re/poe2/passives.py
    ```
    - It exists here (8783 nodes). It also writes `data/poe2/gold-respec-prices.json` (100 levels), the refund's cost.
13. **Gems** (wave 30). Without `data/poe2/gems.json` no gem grants a skill and no uncut gem drops; the item types
    must hold the gems too (rerun `item_types.py` after wave 30: it now covers `Metadata/Items/Gems/`):
    ```bash
    python scripts/re/poe2/gems.py
    python scripts/re/poe2/item_types.py
    ```
    - A `gems.json` older than 2026-11-29 lacks `effect.minion`: rerun `gems.py`, or a minion gem crashes the client.
    - Both exist here (1188 gems, 47 uncut, 12 starting; 3612 item types with the flasks and the equipment, waves 32–33).

## Running a live test

From the repo root, in separate terminals or background jobs. Logs go to `logs/`, which git ignores
(`mkdir -p logs` once).

1. **Build** before the first run and after any change. Stop Auth and the Gateway first, or MSB3027 reports a
   locked DLL.
   ```bash
   dotnet build GameServer.slnx -c Release
   ```
2. **Gateway** (port 6112):
   ```bash
   Game_CLIENT=poe2 dotnet run --project src/GameServer.Gateway -c Release --no-build > logs/gateway.log 2>&1
   ```
3. **Auth** (port 21265, the port the redirected client dials):
   ```bash
   Game_CLIENT=poe2 Game_LOGIN_PORT=21265 dotnet run --project src/GameServer.Auth -c Release --no-build > logs/auth.log 2>&1
   ```
   - Every Steam login opens the account `Game_POE2_ACCOUNT` (default `steam`). It is created on first use, with
     the character `Game_POE2_CHARACTER` (default `Exile`, a Witch) when it has none.
   - Accounts and characters go in the save database (`data/saves.db`), shared with a PoE1 setup on the same
     machine: a character name must be unique across both.
   - Auth and the Gateway share `data/instance-secret.bin`, and the Gateway resolves each ticket through Auth's
     control port (20495).
   - **Before wave 15** the login was answered by `scripts/dev/poe2-login-harness` instead. It is kept for
     experiments: run it instead of Auth with
     `INSTANCE_SECRET=data/instance-secret.bin dotnet run --project scripts/dev/poe2-login-harness -- data/login-keys.json 21265 logs/harness.log`.
     Without `INSTANCE_SECRET` it serves its own scripted instance on 6112 and clashes with the Gateway. It
     hard-codes port 6112 and ticket 1, and is not in the solution (`dotnet run` builds it).
4. **Client.** Copy the patched exe into the install folder under the name the Frida scripts expect, and launch it
   directly (PowerShell):
   ```powershell
   $dir = "G:\SteamLibrary\steamapps\common\Path of Exile 2"
   Copy-Item data\poe2\PathOfExileSteam.patched.exe "$dir\PathOfExileSteam_le2.exe"
   $env:SteamAppId = $env:SteamGameId = "2694490"
   Start-Process "$dir\PathOfExileSteam_le2.exe" -ArgumentList "--nopatch" -WorkingDirectory $dir
   ```
   - Do not use the Steam launcher stub (`PathOfExile_x64Steam.exe`): it checks GGG's signature.
   - Without `SteamAppId` / `SteamGameId` the client quits before "Steam is loaded!".
   - The client logs in by itself with the Steam ticket. It may sit on the title screen for a few minutes first.
   - On launch it presses Play by itself on the preselected (last played) character.
   - To get back to the character screen, use "Exit to Log In Screen": the client logs in again by itself.
     "Exit to Character Selection" waits for a Gateway answer that is not mapped (C→S `0x173`).
   - Create → league → class → name creates the character, plays its intro, then enters the game with it.
   - Set the movement option to **WASD** (in Options). Click-to-move is not served: the player stays put
     (PORTING-POE2.md, "A later client").
   - Walk with WASD (W sometimes sent nothing during testing) or by holding the mouse on the ground.
5. **Optional, check the walk estimate.** Start the tracker before step 4.
   - `--follow` makes it wait for the client process.
   - It starts tracking only when the client reads the player object, on entering the area. Attached later, it
     logs nothing.
   - Delete `logs/track.log` first. `--log` appends, and the compare script takes the date from the first entry.
   ```bash
   python scripts/re/frida/run.py PathOfExileSteam_le2.exe --follow --log logs/track.log scripts/re/frida/poe2-track-player.js
   ```
   Walk around, then:
   ```bash
   python scripts/dev/poe2_walk_compare.py logs/gateway.log logs/track.log
   ```
   Wave 14's run gave a median gap of 2 cells.

**After each test:**
- close the client;
- delete `<install>\PathOfExileSteam_le2.exe`;
- stop Auth and the Gateway (or the harness);
- delete `logs/track.log`, and `logs/harness.log` if you used the harness.

**Never commit or share the harness log.** Its raw dumps can carry the live Steam session ticket and machine ids.
Auth redacts the ticket and the machine ids in its own log.

## Rules and pitfalls

- **Line endings.** There is no `.gitattributes`. This machine's git has `core.autocrlf=true`, so the working
  tree is CRLF.
  - Most files are stored CRLF. The PoE2 C# files, `DirectionWalk.cs` and the walk-map scripts are stored LF.
  - `sed -i` silently converts a file to LF. Edit with a tool that keeps the file's endings, or renormalize with
    Python: `s.replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')`.
- **Stage explicit paths, never `git add -A`.** It easily picks up a log or a local experiment.
- **No game data in git:** no keys, exes, walk maps, captures or harness logs.
  - Ignored: `data/` (except `data/schema/`), `Game*.exe`, `PathOfExile*.exe`, `*.log`, `logs/`, `*secret*`.
  - Other exes are not ignored. Check `git status` before each commit.
- **Commit messages:** conventional (`feat:`, `fix:`, `docs:`), one wave per commit, with no attribution trailers.
- **Address convention:** VAs at image base `0x140000000`. Frida scripts translate them to the live module base.
- **PoE2 differs from PoE1 where you might not expect it:**
  - the player walks on walk-map values ≥ 1 (PoE1 needs 2);
  - movement is a direction, not a target cell;
  - the walk-map request is skipped in town, so the capture asks the provider itself.

  Check against PORTING-POE2.md before copying PoE1 logic.
- **`git push` hung** on the upstream maintainer's machine; see "Repo/push convention" in PORTING-POE2.md. Ask
  before pushing anything.

## How the reverse engineering was done

This is the method used for waves 4–14, so the next wave does not start from zero:

1. **Static.**
   - Find the message class through its factory / vtable, then read its read/write functions.
   - Tools: `scripts/re/poe2/fn.py <va>` (whole function), `around.py <va>` (a call site), `callers.py <va>`
     (direct callers), `bytepat.py` (byte search).
   - PORTING-POE2.md lists the factory, dispatch switch and handler addresses for each mapped id.
2. **Dynamic.**
   - Frida with `scripts/re/frida/run.py`: hook the function, log its arguments, or call it with a
     `NativeFunction` (that is how the walk grid is read).
   - Guard each hook on the function's first bytes. A wrong address on a new build then refuses to run instead of
     crashing the client.
3. **Live.**
   - Put the new message into the Gateway (or the harness's scripted instance) and watch the client.
   - Record the result in a new wave section of PORTING-POE2.md, with addresses, layout and live result.
   - Add tests for every encoder and decoder in `tests/GameServer.Core.Tests`.

## Wave 27 follow-ups (NPCs, dialogue, quest flags, waypoints)

The findings are in PORTING-POE2.md, wave 27. Tested live on 2026-11-04: the server objects, the dialogue and its
talks, the empty buy window, the quest flags (sent, saved, reloaded, the option list following them), the waypoint
activation on approach, the World panel's pins and the travel both ways, the arrival by the gate and by the waypoint.

**Still to see live:**
- A flag that changes an NPC's state (`Use Ring` needs the ring; none is reachable yet): the object is removed and
  created again. Watch for a client complaint on the re-creation of an NPC.
- A Music option (ends the dialogue; its interlude is the client's `Script2`).

**Left out (wave 27 scope):**
- The shop (Next steps 7). QuestReward and SellItems options do nothing; Music options end the dialogue.
- A click on the stash, the guild stash or the healing well does nothing (`IsUsable` is NPCs and the waypoint
  only). RenlyIntro is left out: its ControlZone component is not supported.
- The Script's `ForceInteractWithNPC` (Una's "The Seed" opens the Hooded One's dialogue) and delays are ignored.

**Known issues:**
- `TalkReach` 6 is a guess (NPC.ot `object_size` 5 + 1). The approach is a straight line, so it can stop on a wall.
- The dialogue state (`_talkingTo`) is not cleared when the player walks away. What the client sends then is not
  checked.
- Every click on the waypoint resends `0x98`.
- Travel with Ctrl (PoE1's instance chooser) travels like a plain click.

**RE notes for what is left:**
- The world handler `0x1421343c0` has special cases `0xa3`, `0x181`, `0x1f2`, `0x1f3`, `0x1fd`, `0x1fe`, `0x2ba`,
  `0x2f7`–`0x302`. Its component table covers `0x1af`–`0x2a6`.
- The Player component (vtable `+0xc0`) takes `0x1ae`–`0x1b2`, `0x26f`, `0x270`.
- Object messages read their header with `0x141f4b800` (u32 id `+0x10`, u32 `+0x14`, u8 `+0x18`, u16 `+0x1a`).
  Its direct callers are the object-message readers.
- `NPCDialogueWindow` is named at `0x1405f3050`. `0x1405f1280` builds a conversation and logs "0-step empty
  conversation".
- `scripts/re/poe2/dat.py NPCTalk` / `NPCTalkCategory` / `NPCs` / `QuestFlags` / `WorldAreas` read the dialogue and
  quest data. PoE2 categories: 3 Gossip, 6 Quests, 7 QuestReward, 12 BuyItems, 13 SellItems, 21 Music.
- `scripts/re/poe2/msg_sigs.py` and `world_sigs.py` list every S→C reader's field signature: that is how `0x5a`
  (u8, u32, 22 bytes) was found. C→S writers start with `movzx ecx, word ptr [rcx+8]; call htons` and write with
  `0x142197fb0` (raw) / `0x141cfc050` (u32); their classes are built by `0x14211fa00` callers that store the id.
- `Game_POE2_TRACE=1` on the Gateway logs every C→S chunk and S→C id.

## Wave 28 follow-ups (the passive skill tree)

The findings are in PORTING-POE2.md, wave 28. Tested live on 2026-11-04: allocation of normal and attribute nodes,
Apply, the saved tree on re-entry, the character sheet, the gold shown in the inventory.

**Open: the refund click.** A click on an allocated node does nothing in the client although the gold (500) is
there; the model's can-unallocate and the cost function are never called (Frida, `poe2-trace-refund.js`), so the
screen itself declines first. Next: find the screen's node click handler (hook the model's allocate `0x141e9cc00`
on a click on a free node and read the caller; the vtable at `0x1434dcf90`–`0x1434dcfb0` holds allocate,
unallocate, validate, can-unallocate, node cost), then what it checks for an allocated node (a tree mode, the `0x3a`
flag set, the `+0xaa` field). The server side (`0x3e` / `0x48`, the cost, `0x2db` again) is in place and unit-tested.

**Left out (wave 28 scope):**
- PoE2's quest passive points (+2 per rewarding quest): `Game_POE2_PASSIVE_POINTS` stands in for them. The quest
  tables name no such reward; find how the official server grants them (a quest flag per reward, most likely) and
  grant them from the character's flags.
- The respec cost (gold) and the refund points field (`+0xaa`); weapon set points and the per-node weapon set
  (both sent as 0); jewel sockets; ascendancy nodes and the IsMultipleChoice nodes; `0x46` / `0x47` (`0x360` /
  `0x361`).
- A node's SkillPointsGranted is counted by the client (`+0x2d0`) but not by the server's points.
- Gold: wave 29 drops it and saves it (untested live); `Game_POE2_GOLD` only seeds a character without any.

## Wave 33 follow-ups (equipment drops)

The findings are in PORTING-POE2.md, wave 33. Nothing tested live. Next, in order: **equipping** (moves into the
equipment inventories: the model's Inventories component update, the weapon records `0x324`, the main hand's stats
and the weapon's attack again, PoE1's `Program.Equipment.cs` is the template); **mods** (fix `dat.py` on PoE2's
`Mods.datc64`, then magic and rare rolls with the PoE2 `Mods` component writer, checked live on one item first);
attribute and level requirements; the drop table itself (PoE2's rarity and class weights).

## Wave 32 follow-ups (flasks)

The findings are in PORTING-POE2.md, wave 32. Nothing tested live. Next: the live check of `0x70` and of the flask
item's data; mana costs of skills (the server keeps a mana value now); the flask's own stats (charges per kill,
recovery rate) from its mods once items have mods; the flask bar's slot count.

## Wave 31 follow-ups (inventory moves)

The findings are in PORTING-POE2.md, wave 31. Nothing tested live. Next: confirm `0x39` / `0x38` and their field
order in the trace; then moves to the equipment (Weapon1 ... with the model's Inventories component, the weapon
records `0x324` and the attack's values), the flasks (wave 32) and out of the skill slots (a skill removal: the
Actor list only adds, so the player object may have to be created again); dropping an item on the ground (the
catalogue's `0x0` from `0x140479b20`, "2 1 4 4 1 1 1 1", is the candidate); the stash.

## Wave 30 follow-ups (skill gems)

The findings are in PORTING-POE2.md, wave 30 and its follow-up. The cut (`0x5f` sends the gem's HASH32), the skill
gem item (16-byte SkillGem data) and the Actor update work live. Next: see Rolling Slam's two slams land (the
`0x1cf` on the zombies), then the skill's own damage stats, the starting gem and flasks together on entering
(`Game_POE2_GEMS`, `Game_POE2_FLASKS`, both on by default); then support gems
(the Sockets component of a skill gem, the support's effect on the skill), spirit gems, gem levels above 1 (uncut
tiers, `0x72`-like level-up messages are not mapped), the gem window's requirements (attributes, level).

## Next steps

In rough order. Each is a wave of its own.

1. **The rest of the character** (waves 16–17 did the name, class, level, life, mana and attributes):
   - why the HUD's mana starts near 32 whatever pool is sent (perhaps the second mana pool at `+0x330`);
   - the accuracy and spirit stat keys; items;
   - the inventory: equipment moves and saved equipment (wave 31 moves and saves the main inventory);
   - items: saved equipment and the weapon swap (wave 26 and its follow-up give the starting weapon, Default Attack and
     the weapon's own attack, PORTING-POE2.md). The character screen's preview is mapped and encoded (wave 18,
     `CharacterPreviewPoe2`, `LoginServerSession.Poe2Preview`) but has nothing to show yet. The in-game player's
     visible equipment (the Inventories component) is not mapped;
   - the act and premade start states (CharacterStartStates rows 12 on);
   - optionally, the Gateway's fallback for unknown tickets (`ResolvePoe2Ticket`), once the harness is retired.
2. **Exit to Character Selection.** Its C→S `0x173` waits for a Gateway answer.
3. **Unmapped client messages.** C→S `0x1c` (every 100 ms) and `0x62`, and the ids the Gateway drops on entering:
   `0xbc`, `0x2e8`, `0x13d`, `0x14c`.
4. **Walk estimate accuracy.**
   - Map the client's collision / slide code; slanted walls still put the estimate up to ~20 cells off.
   - Make server objects (NPCs, stash) block the walk.
   - Retest in game the latest `DirectionWalk` fixes (the diagonal corner rule, the non-finite distance guard).
     They are covered by unit tests only.
5. **More areas.** Wave 19 did the town and Clearfell. For each further Act 1 area:
   - visit it with `poe2_walkmap.py --area <id>` running, started in the area before;
   - add its exit rules to `Poe2Areas` (room fragments → destinations, from its `.tgr` entranceK labels).

   Also open: the exit click, the town gates not drawn, C→S `0x362`.
6. **Combat** (waves 21–24 did the skills, the attack, hits, monster death, monster AI, the player's death and
   experience, waves 25–26 drops and the starting weapon): monster pathing (the chase glides through walls), PoE2's monster damage rule. Then items, gems and quests. PoE1's
   Gateway is the template; re-verify every id against PoE2.
7. **The shop** (left out of wave 27): `0xaf`'s stock (its line list u16 n + n × u32 and its 0x38-byte tab elements,
   reader `0x142175980`), NPCShop data, buy and sell transactions, SellItems ("Disenchant Items") and QuestReward
   options. PoE1's `Program.Npcs.cs` and `NpcShops.cs` are the template.

## Wave index

| Wave | Content | Commit |
|---|---|---|
| 0–2 | Recon, live handshake capture | upstream (`a3da89a` and earlier) |
| — | Client static private key at SPKI+0x350 | `75ec7da` |
| 3 | Patched client accepts the local handshake | `d46d2d1` |
| 4 | Login dialect: `0x04`, `0x05`, `0x18` | `af50ce8` |
| 5 | Character list `0x15`, Play `0x0e` | `24bac9d` |
| 6 | `0x10`, `0x16`, instance assignment `0x14` | `73d8229` |
| 7 | Instance opening | `a7d5a91` |
| 8 | Dispatcher, encryption switch, area message | `ae4526e` |
| 9 | Local player, enter area, create object | `8512ad9` |
| 10 | Player entity, inventories, HUD | `6bcbdb5` |
| 11 | Lockstep server frames, world drawn | `9716c3a` |
| 12 | Direction movement `0x63` / `0x64` | `a127b4d` |
| 13 | Gateway serves the PoE2 client | `f4bdbf4` |
| 14 | Walkability, walls-aware walk estimate | `2ab0c47` |
| — | This handoff and its tools | `4c82166` |
| 15 | Auth logs the PoE2 Steam client in | `8fc43e3` |
| 16 | Character creation, several characters, the saved character in game | `414e331` |
| 17 | The class's life, mana and attributes | `d8e0479` |
| 18 | The character screen's preview blob | `d43585c` |
| 19 | Exits, change of area, Clearfell | `2ccb9c0` |
| 20 | Monsters, the wake zone, pause | `81e63c0` |
| 21 | Skills, the skill bar, a targeted attack | `a23df43` |
| 22 | Hits and monster death | `0c7e0c5` |
| 23 | Monster AI, the player's death | `c4d6390` |
| 24 | Experience | `d078b42` |
| 25 | Monster drops, the pickup | `199bdc1` |
| 26 | The starting weapon | `13f1f9a` |
| 27 | NPCs, dialogue, quest flags, waypoints | `910c0b3` (first half), `6cc9bd7`, `354eddb` |
| 26 (follow-up) | The weapon's own attack usable | `8e206dd` |
| 28 | The passive skill tree | `a141524` |
| 29 | Experience and gold saved, gold piles (untested live) | `0c6155e` |
| 30 | Skill gems; the cut and the skill live, its hits at the ground written | `140eb42`, `7c7701f`, the two commits after `32a302c` |
| 31 | Inventory moves, saved inventory (untested live) | `f0fdf2f` |
| 32 | Flasks (untested live) | `957a5fa` |
| 33 | Equipment drops, white (untested live) | `32a302c` |
| 34 | The 0.5.5f client's key layout | `a911858` |
| 35 | 0.5.5f live: login `0x14`, the data; stops at the first `0x2f7` | `be2aecb` |
| 36 | 0.5.5f in game: instance ids +3 from `0x2f1` (`Poe2WireIds`), `0x29` | the commit after `be2aecb` |
