# First trial altar (BUILD-05)

Steam build 27643583, 24 December 2026. The local data identifies the first trial altar and the conditions for a change of class. The first-choice screen still needs a verified interaction.

## What the saved flags mean

| Observation | Server consequence |
| --- | --- |
| Ascent to Power state 215 requires `G2_2SaltGolemBossKilled` without `HaveAscendancy`. | The character may choose a first class. |
| State 214 has the kill and class flags but lacks `AscendancyDevice1Used`. | Choosing a class and collecting passive points are distinct steps. |
| States 212 and 213 include `AscendancyDevice1Used`. The first floor device disables itself on that flag. | A repeat use must never award more points. |
| Balbala and Trialmaster dialogue uses the selector with argument 2 and requires both `HaveAscendancy` and `CanRespecAscendancy`. | A test class saved without the earned flag cannot be exchanged for another class through the paid choice handler. |

[PassiveRulesPoe2TestsAscendancy](../../tests/GameServer.Core.Tests/PassiveRulesPoe2TestsAscendancy.cs) covers both flags, a reload, class restrictions, repeat choices, nodes and gold. Before the fix a character with just the respec permission and a test class could change it and lose allocated nodes and gold.

## Check choices across classes

[PassiveRulesPoe2TestsAscendancyMatrix](../../tests/GameServer.Core.Tests/PassiveRulesPoe2TestsAscendancyMatrix.cs) runs on a small synthetic tree in the offline suite. To include a [matching private stage](poe2-1.0.md#generate-a-private-trial-dataset), set `Game_POE2_BUILD` and `LE2_STAGE` in the test shell, then run from the repository root.

```powershell
dotnet test tests/GameServer.Core.Tests -c Release --filter FullyQualifiedName~PassiveRulesPoe2TestsAscendancyMatrix
```

Cases with `staged: True` use the generated tree, passive nodes and refund prices. The test pairs each enabled, non-placeholder first choice with every character row and tries each direction of a change within a class. It follows free nodes to spend one point, checks the exact refund cost and repeats the change. A fresh session reads back the saved nodes, flags and gold after both accepted and refused requests.

The tests supply trial flags directly. They exercise the server's choice handlers and save callbacks without interacting with an altar or writing a character database.

## Remaining evidence

The first floor device inherits the interaction from `AscendancyDevice`. The two NPC options above are for respecs. They do not establish which argument opens a first selection, what input cancels it or when the point flags are awarded. The Gateway does not serve `Sanctum_1`. Rattlecage also appears in Geode, so a kill credited from the monster identity alone would grant misleading progress.

Record a completed first floor, cancellation, selection, reward use and re-entry on the same build. Compare to an unfinished floor and a Geode kill. Verify the class, device and point flags after each step before connecting the altar.
