# PoE2 1.0 and 1.0.1 build compatibility (CLIENT-06)

See the [v1.0.6 test report](../releases/v1.0.6.md#verification) for the three offline profiles and 1.0 staged tests. [PR #200](https://github.com/Ehco/LocalExile2/pull/200) records the contributor’s 1.0.1 client observations. The Steam results below cover the earlier 1.0 profile.

Results are grouped by the installed Steam build and test method. Each column heading dates all the observations below it. A date on a historical server run is the date it was documented. **Untested** means there is no dated observation for that combination.

## Local data and simulated input

| Check | 27353744 · 14 Dec 2026 | 27491293 · 21–22 Dec 2026 | 27643583 · 24 Dec 2026 |
| --- | --- | --- | --- |
| Data generation | Partial, 17 steps produced 21 JSON files | 23 steps produced 27 files. With later acts and client tables, 26 steps produced 203 files | 28 steps produced 206 files earlier in the day. A later fresh export stopped on chest data. See below. |
| Character selection | Untested | Untested | Separate Auth and Gateway processes accepted two disposable characters, one new and one returning |
| Town entry | Returned to camp with 18 XP | Staged Clearfell round trip passed | Returning character entered Clearfell Encampment, new character entered the Riverbank |
| Zone travel | Walked to Clearfell and returned | Camp, Clearfell and Grelwood seed-1 hashes matched | RealWorldPoe2Tests reached the Grelwood and returned across three seed pairs |
| Attack | Level-two monster defeated in five attacks | Untested | Staged Clearfell route defeated a monster |
| Loot | Picked up four gold | Untested | Clearfell route collected a drop and checked it on return |
| Quest hand-in | Untested | Untested | CheckMillerGem exercised reward selection and re-entry without a second reward |
| Reconnect | Untested | Untested | Both disposable characters logged in twice. The stack of seven and quest progress persisted. [Five upgrades survived immediate logout and a separate shutdown test](poe2-weapon-quality.md#craft-exit-and-reconnect). |

Sources include the [generation notes](poe2-1.0.md#generate-a-private-trial-dataset), [Clearfell route](poe2-1.0.md#run-the-clearfell-route), [Gateway test cases](../../tests/GameServer.Gateway.Tests/RealWorldPoe2Tests.cs) and [release test report](../releases/v1.0.5.md#verification).

### Repeating the 27643583 run

The original full export and the later installation both reported build 27643583. The bundle index and one data file changed during the investigation. The [reader tests](../../tests/GameServer.Data.Tests/BundleFileTests.cs) cover plain stored chunks, stored chunks prefixed with `CC 02`, normal compressed reads and invalid data. The corrected reader loaded the new index. A full export still failed at step 6. Four chest object records contained a UTF-16 byte order mark partway through the returned text. The first failure was DoryaniFloorChest at byte 188. No partial export was promoted.

For the follow-up checks, we used a copy of the earlier complete 206-file stage, regenerated the gem catalogue from the same build and compared all 1,494 gems. Only Fork's level records changed. The stage passed `install_data.py --verify`. That check compares build IDs and file presence. It cannot establish that every installed byte is unchanged.

Keep a known working stage until a [new export](poe2-1.0.md#run-the-complete-private-suite) completes. If the chest step fails, use an intact matching installation and a fresh output directory. Do not discard or substitute individual records.

### Test results before v1.0.6 on 24 December 2026

The Windows Release build produced zero warnings and errors. Using the complete stage described above, all 3,431 .NET tests passed (3,053 Core, 164 Data, 214 Gateway). The two offline profiles each passed 3,380 tests and skipped 18 private checks. The 114 Python tests include an unreadable object regression. See [build and test instructions](../GettingStarted.md) and [the complete private suite](poe2-1.0.md#run-the-complete-private-suite).

## Graphical client

| Check | 27353744 | 27491293 · 24 Dec 2026 · contributor run at `d48fa20f` | 27643583 |
| --- | --- | --- | --- |
| Data generation | Untested | See server table above | Untested |
| Character selection | Untested | Exited to character selection and pressed Play again | Untested |
| Town entry | Untested | Witch entered Clearfell Encampment | Untested |
| Zone travel | Untested | Arrived in Clearfell at (993, 482), returned to camp at (445, 276) | Untested |
| Attack | Untested | Chaos Bolt killed two Drowned. See the separate Contagion issue below. | Untested |
| Loot | Untested | Three and four gold collected, seven saved | Untested |
| Quest hand-in | Untested | Renly's reward and quest flags survived restart | Untested |
| Reconnect | Untested | Seven held orbs survived with both a full bag and room in the bag | Untested |

The [contributor’s live report](poe2-1.0.md#live-clearfell-route) also records two Contagion crashes on the older revision and the result after correcting the buff data. The [held stack check](poe2-1.0.md#a-held-stack-across-a-reconnect) includes before and after counts. These are observations on that revision only.
