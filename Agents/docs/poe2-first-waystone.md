# First waystone run (ATLAS-06)

On 24 December 2026, a local 1.0 server replay with Steam build 27643583 spent one tier 1 waystone, credited the Crypt objective and recovered the finished node from SQLite. Input was simulated in process. On 25 December 2026 the same steps were [checked with the graphical client](#graphical-client-run) on client 1.0.1 from the same Steam build.

## Route and results

The [Doryani test](../../tests/GameServer.Gateway.Tests/RealWorldPoe2TestsHubUnlock.cs) positions a character near the generated NPC in the Nexus of Nightmare on campaign seed 3. Hub travel was refused before the dialogue. Finishing the first option granted `DoryaniGoToZigguratEndgameSeen` and allowed a simulated World panel travel request. [Campaign access to Doryani](poe2-endgame-unlock.md) still has gaps.

The [waystone continuation](../../tests/GameServer.Gateway.Tests/RealWorldPoe2TestsAtlas.cs) used those saved quest flags and one test waystone from the staged catalogue on a disposable level 65 Ranger. The Ranger wore a Runeforged Composite Bow and had 100 Dexterity from base stats and a connected 18-node passive allocation. The bow requires 97. It loaded the later acts and endgame, disabled the open-to-all override and allowed the boss component layout. The hub seed was 1 and its waypoint arrival was (636, 567). The server Atlas seed was 143542225.

| Check | Waystones | Portals left | Atlas |
| --- | ---: | ---: | --- |
| First hub visit | 1 | No open map | Hub and nodes 1–6 revealed |
| `/atlas run 5` | 0 | 5 of 6 | Crypt, level 65, seed 3373279907 |
| Kill objective and use `/atlas hub` | 0 | 5 | Node 5 complete, nodes 13–15 revealed |
| Reopen SQLite and rejoin the hub | 0 | 5 | Completion retained |
| `/atlas enter` | 0 | 4 | Returned to the same map instance |
| Clear Gateway state and reload saved Atlas | 0 | No open map | Same seed, node 5 complete, nodes 13–15 revealed |

The Ranger walked from the generated entrance at (222, 1126) toward Meltwax at (1460, 924). The boss started at its full level 65 base life of 16,388. It chased the Ranger and began 235 melee swings. The Ranger stepped away during each windup, fired the bow and moved back, surviving with all 810 life. This checks the regular monster AI in isolation. Other packs, monster rarity rolls and scripted boss abilities were outside the test. The replay uses server chat commands for map travel. It does not establish native Atlas panel behavior, full encounter balance or a complete campaign playthrough.

## Graphical client run

An isolated 1.0.1 client (Steam build 27643583) ran against this server with loopback listeners and disposable saves. It signed in with a local account in its standalone mode, so the Steam login was not part of this check. The options were `Game_POE2_BUILD=1.0.1`, `Game_POE2_LATER_ACTS=1`, `Game_POE2_ENDGAME=1`, `Game_POE2_QUEST_OBJECTS=1`, `Game_POE2_BOSSES=1`, `Game_POE2_GEMS=1`, `Game_POE2_COMBAT_RULES=1`, `Game_POE2_PASSIVE_RULES=1`, `Game_POE2_PASSIVE_DAMAGE=1`, `Game_POE2_MONSTER_DAMAGE=10` and `Game_POE2_PACKS=0`. `Game_POE2_ENDGAME_OPEN` stayed unset.

The character was a prepared level 92 Witch with 91 connected passives, a level 20 Essence Drain and four tier 1 waystones. It started in the Nexus of Nightmare without any hub flag. It did not play the campaign to get there.

| Step | Input | Waystones | Portals left | Result |
| --- | --- | ---: | ---: | --- |
| Doryani, "A Chance to Rebuild" | Native dialogue | 4 | No open map | `DoryaniGoToZigguratEndgameSeen` saved |
| `/atlas hub` | Chat command | 4 | No open map | Arrival at (636, 567), hub waypoint saved, nodes 1–6 listed |
| `/atlas run 1`, first attempt | Chat command | 3 | 5 of 6 | Seven Waters. The character died to the packs around the boss |
| Restart both servers and the client with `Game_POE2_PACKS=0` | | 3 | No open map | Hub still unlocked |
| `/atlas run 1` | Chat command | 2 | 5 | Seven Waters, level 65, seed 1675617574 |
| Walk to Manassa and defeat her | Native movement and skill | 2 | 5 | Node 1 complete, nodes 7, 8 and 17 revealed |
| `/atlas hub`, then `/atlas enter` | Chat commands | 2 | 4 | Same map instance |
| Character selection and back | Native menu | 2 | 4 | Completion and the open map retained |
| `/atlas hub`, then `/atlas enter` | Chat commands | 2 | 3 | Same map instance |
| Restart both servers and the client | | 2 | No open map | Node 1 complete, nodes 7, 8 and 17 still listed. `/atlas enter` is refused |

Manassa, the Serpent Queen had her full 475,252 life. The winning fight lasted about seven minutes, after one death and a resurrection at a checkpoint in the same map. Monster damage was reduced to 10% and the packs were left out, so this run says nothing about balance or a map with its regular packs.

An earlier level 65 attempt on the same build used the packs and the default monster damage. `/atlas hub` was refused before Doryani's dialogue and worked after it. The character opened node 4. Portals went from 6 to 5 to 4 after a trip to the hub. That character died before completing node 4 and again in node 1.

These gaps remain in the client:

- All hub and map travel in this run used chat commands. The hub has no map device to open the native Atlas panel. The World panel has a hub pin on its Act 6 map, but the client shows it only after the first visit. A separate check on the same build used that pin from the Clearfell Encampment waypoint and arrived at the hub.
- Doryani's "Travel to Utzaal" option in the Nexus opens an empty dialogue and does not travel.
- Reconnecting from the hub puts the character in Clearfell Encampment. `/atlas hub` works from there.
- The bosses of nodes 4 and 5 on this Atlas seed were not placed. Those maps fell back to defeating five rare monsters.

## Repeat the check

Use the [private data guide](poe2-1.0.md#generate-a-private-trial-dataset) with both `--later-acts` and `--endgame`. Point `LE2_STAGE` at that verified directory and run from the repository root.

```powershell
$env:Game_POE2_BUILD = '1.0'
dotnet test tests/GameServer.Gateway.Tests -c Release --filter FullyQualifiedName~RealWorldPoe2TestsHubUnlock --logger 'console;verbosity=detailed'
```

Look for the map seed, the objective completion and the second entry with four portals remaining. A stage that has later NPCs alone runs the dialogue check and reports the missing endgame portion in the test output.
