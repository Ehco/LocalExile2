# First waystone run (ATLAS-06)

On 24 December 2026, a local 1.0 server replay with Steam build 27643583 spent one tier 1 waystone, credited the Crypt objective and recovered the finished node from SQLite. Input was simulated in process. A graphical client run is still outstanding.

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

## Repeat the check

Use the [private data guide](poe2-1.0.md#generate-a-private-trial-dataset) with both `--later-acts` and `--endgame`. Point `LE2_STAGE` at that verified directory and run from the repository root.

```powershell
$env:Game_POE2_BUILD = '1.0'
dotnet test tests/GameServer.Gateway.Tests -c Release --filter FullyQualifiedName~RealWorldPoe2TestsHubUnlock --logger 'console;verbosity=detailed'
```

Look for the map seed, the objective completion and the second entry with four portals remaining. A stage that has later NPCs alone runs the dialogue check and reports the missing endgame portion in the test output.
