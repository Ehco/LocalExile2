# Gateway failure checklist

**[Open the interactive tracker](https://ehco.github.io/LocalExile2/)** to claim a case, find contributors by
GitHub username, filter by status or copy a case or group prompt. Select **Work with AI** or give an agent the
[AI queue start guide](START.md) for one method at a time.

The [tracker on main](tracker/index.html) uses the original failures as a baseline. It reads open issues, open PRs
and the current checkboxes on `main`. **My local checks** and progress imports stay in your browser.

**1,617 failed cases · 898 test methods · 24 work groups.** Pick a group below, [claim one file or method](#claim-work) and use its checklist to reproduce the failure. Each `GW-####` link opens the test at the recorded revision. Each section also links to the first line where execution stopped.

> **Start with the data.** Both runs lacked the private PoE1 tables. Many tests stopped before reaching the behavior in their names. A failed case is evidence to investigate. The number of distinct bugs is still unknown.

## Where to start

1. **Have the matching PoE1 data?** Take [DATA-1](DATA-1.md). Check the 13 missing files, run the suite in a fresh process and share counts by group. That first rerun can save hundreds of duplicate investigations.
2. **Working on a shared lookup?** Coordinate [STAT-1](STAT-1.md) and [ITEM-1](ITEM-1.md) through [ITEM-5](ITEM-5.md). Together these account for 800 cases. One person can verify each catalog before others work on individual mechanics.
3. **Want a small assignment?** [GEM-1](GEM-1.md) covers two methods. Its first filter reproduced all 24 missing-key cases in isolation. [MOB-2](MOB-2.md) has 11 cases to investigate after monster ratings load.
4. **Only have PoE2 or a clean clone?** Reproduce the missing-input symptom, improve setup diagnostics, check the test’s data dependencies or review a proposed fix. Report any missing data and leave affected cases open until someone with the matching inputs verifies them.

## Claim work

1. Open a case such as [GW-0097](https://ehco.github.io/LocalExile2/#GW-0097). Check its group for related work. Contact the linked owner if the same method or dependency is already being investigated.
2. Choose **Claim** for a single case or the available rows of its method. **Continue to GitHub** opens a public issue draft. Submit it with your GitHub account. Keep the title prefix, anchor ID and first body line unchanged.
3. Return to the tracker and **Refresh** to confirm your username. The tracker checks every three minutes while visible. A draft reserves nothing. If submissions overlap, the lowest open claim number takes priority. Coordinate in that issue and close the duplicate.
4. Record your branch, blocker or PR in the issue. Close it to release the claim. Before releasing work for review, confirm the PR appears on the tracker for all affected IDs.

| Shared status | What everyone sees |
| --- | --- |
| Available | No active reservation or checked fix for the row. A related method warning links to work on sibling cases. |
| Claimed | An open claim issue links to the contributor who filed it. |
| In review | An open PR names the case. A related claim stays visible while open. |
| Fixed | The exact box is checked on `main`. This takes precedence over issues and PRs. See the linked line for evidence. |
| Unconfirmed | GitHub data is loading, incomplete or rate-limited. Claims are disabled until the tracker can verify the state. |

The tracker uses public GitHub reads. Submit claims and updates on GitHub. No tokens are needed in the tracker.
Closing an issue, merging a PR without checking the relevant boxes, or checking an item locally cannot mark a case fixed.

### Format for a manual claim or PR

For a claim, start the issue title with `[Gateway claim] GW-0097`. For a PR, include an exact ID in its title, for example `Verify Arcane Might constants for GW-0097`. Use the actual IDs. Start the issue or PR body with one space-separated list as shown below. Only IDs from the method named in the title are included from that line. Use a separate claim for a different method.

```text
Gateway cases: GW-0097 GW-0098

Branch or PR:
Base and head commits / SDK / profile / available inputs:
Reproduction filter and counts:
First failing line before and after:
Passes with data alone / still failing / untested / new failures:
Next action or blocker:
```

### Give this to an AI contributor

Replace `GEM-1` and `GW-0097` with the agreed scope. A human can manage the claim and review the patch.

```text
Read AGENTS.md, Agents/docs/gateway-failures/README.md and
Agents/docs/gateway-failures/GEM-1.md. Start with GW-0097 and its method’s
argument rows. Check for overlapping work before editing. Find the test on
current main and reproduce it in an isolated checkout. Confirm the required
data loads. If blocked, identify the missing input and stop short of claiming
a fix. If it passes with data alone, report that result. Otherwise trace the
first remaining failure, make the smallest justified fix and add or retain
regression coverage. Preserve the assertions, test discovery and production
data paths. Run the group, then compare the full suite on the same inputs.
Return IDs, tested revisions, profile, commands, before/after counts, next
failing line, changed files and remaining risks. Keep private data out of
the patch. Leave publication and issue updates to the contributor.
```

## Pick a checklist

Each baseline case appears once, grouped by its first observed failure and the code that uses it. Counts are the original totals, including any boxes checked later. Two methods have argument rows in both ITEM-1 and STAT-2. Coordinate ownership of GW-0482 through GW-0485 and GW-0607 through GW-0612.

### Start with the shared inputs

| Checklist | Cases | First task |
| --- | ---: | --- |
| [DATA-1 · Missing files](DATA-1.md) | 84 | Check 13 named inputs and the extraction report. |
| [STAT-1 · Shared character setup](STAT-1.md) | 191 | Resolve the area-of-effect stat before character creation. |
| [ITEM-1 · Critical hits with weapons and gems](ITEM-1.md) | 178 | Resolve the weapon and gem in the shared contact setup. |
| [ITEM-2 · Currency actions through Gateway](ITEM-2.md) | 178 | Get the target base and currency into the test inventory. |
| [ITEM-3 · Currency rules and local rolls](ITEM-3.md) | 78 | Resolve item bases before testing roll eligibility. |
| [ITEM-4 · Armour, shields and defence rolls](ITEM-4.md) | 136 | Resolve equipped bases and native defence ranges. |
| [ITEM-5 · Other item creation callers](ITEM-5.md) | 39 | Check the first unresolved item in each integration test. |

### Items, modifiers and stats

| Checklist | Cases | First task |
| --- | ---: | --- |
| [ITEM-6 · Base lookups, flags and components](ITEM-6.md) | 73 | Check the item record before downstream queries. |
| [ITEM-7 · Unique items and special modifiers](ITEM-7.md) | 6 | Verify unique definitions, artwork and native mods. |
| [MOD-1 · Crafting modifier selection](MOD-1.md) | 85 | Rebuild the modifier pool and check the selection predicate. |
| [MOD-2 · Weapon and character modifiers](MOD-2.md) | 65 | Check the requested native rows and stat locality. |
| [MOD-3 · Flasks and Eldritch pools](MOD-3.md) | 26 | Inspect flask bases, modifier domains and pool filters. |
| [STAT-2 · Rage, critical hits and spell damage](STAT-2.md) | 99 | Resolve stat keys used to set combat state. |
| [STAT-3 · Other stat keys and panel rows](STAT-3.md) | 123 | Validate named stats and row IDs across consumers. |

### Skills, passives and jewels

| Checklist | Cases | First task |
| --- | ---: | --- |
| [GEM-1 · Arcane Might and effect constants](GEM-1.md) | 26 | Find key 11814 in skill-owned effect stats. |
| [GEM-2 · Aura lookup, reservation and shields](GEM-2.md) | 28 | Trace effect IDs into buff rows and raw bonuses. |
| [GEM-3 · Gem, skill and projectile metadata](GEM-3.md) | 20 | Resolve effects, requirements, cost and skill flags. |
| [TREE-1 · Passive tree and masteries](TREE-1.md) | 12 | Check graph membership, node IDs and mastery effects. |
| [TREE-2 · Jewel slots and cluster sockets](TREE-2.md) | 27 | Verify socket mapping and cluster topology. |
| [TREE-3 · Radius jewels and saved jewels](TREE-3.md) | 82 | Resolve jewels before radius, threshold and save logic. |
| [TREE-4 · Tattoos and Timeless jewels](TREE-4.md) | 26 | Trace passive overrides, constraints and seeded transforms. |

### World and combat

| Checklist | Cases | First task |
| --- | ---: | --- |
| [WORLD-1 · World data, admission and persistence](WORLD-1.md) | 15 | Separate world and save setup from behavior. |
| [MOB-1 · Monster and projectile assets](MOB-1.md) | 9 | Resolve varieties, clips, release timing and art scale. |
| [MOB-2 · Hit chance and missing hit packets](MOB-2.md) | 11 | Check accuracy and evasion before network timeouts. |

## What the two runs establish

| Full Gateway run | Passed | Failed | Skipped | Total |
| --- | ---: | ---: | ---: | ---: |
| [Before PR #9](https://github.com/Ehco/LocalExile2/commit/b96590393fdb894c1f3b9cdf158450f9b51dfdb1) | 1,032 | 1,617 | 1 | 2,650 |
| [PR #9 merge tree](https://github.com/Ehco/LocalExile2/commit/701093a79f6743ee9259fa40bc8e3d6f12721e6c) | 1,032 | 1,617 | 1 | 2,650 |

All 2,650 named outcomes matched. All 1,617 failures matched on first repository location and message after normalizing checkout paths. No additional Gateway failures were observed in this comparison. The 279 first-stop locations include shared helpers and cached setup errors.

The runs used Windows, .NET SDK 10.0.405, Release, `Game_POE2_BUILD=1.0`, no `LE2_STAGE` and no private PoE1 extract. The one skip was the [real-map walk](../../../tests/GameServer.Gateway.Tests/RealWorldPoe2Tests.cs). A separate run with a private PoE2 stage for build 27491293 passed all 33 tests matching `FullyQualifiedName~Poe2`. The full suite also includes inherited PoE1 tests. The [earlier profile comparison](../poe2-1.0.md#reproduce-the-offline-tests) used a different revision.

### Shared checks before editing code

| Observation | Check first |
| --- | --- |
| 84 explicit missing-file errors | [DATA-1](DATA-1.md) lists each input, count and extraction entry. A single missing bench table surfaces in 44 results. |
| 609 null references in [ItemCatalog.Create](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) | [Load](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L482) requires `data/tables/BaseItemTypes.json`, `data/tables/ItemVisualIdentity.json` and `data/item-types.json` together. Resolve the specific base before inspecting crafting or combat. |
| 191 stops in [shared character setup](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AscendancyGatewayIntegrationTests.cs#L149) | [StatCatalog](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/StatCatalog.cs#L11) needs `data/tables/Stats.json`. Check `active_skill_base_area_of_effect_radius` before the ascendancy definition. |
| Modifier selection returns no match | [ModCatalog](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ModCatalog.cs#L115) requires both `Mods.json` and `Stats.json` under `data/tables/`. Check tags and generation types next. |
| Missing effects, zero bonuses or null aura IDs | [SkillCatalog](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/SkillCatalog.cs#L1003) needs `GrantedEffects`, `GrantedEffectsPerLevel` and `GrantedEffectStatSetsPerLevel` tables. Check `GrantedEffectStatSets` for constants and `GrantedEffectQualityStats` for quality. |

## Reproduce the run

Use a disposable checkout at the repository root in PowerShell with .NET 10. Use the same data and build configuration on both sides of a code comparison. Keep any client installation separate. These tests need no running game client.

```powershell
$env:Game_POE2_BUILD = '1.0'
$env:LE2_STAGE = $null
New-Item -ItemType Directory -Force data/tables | Out-Null
dotnet build GameServer.slnx -c Release
if ($LASTEXITCODE) { throw 'Build failed' }
```

The empty folder lets [TestEnvironment](../../../tests/GameServer.Gateway.Tests/TestEnvironment.cs) locate the root. It supplies no game data. Use a clean checkout for the missing-data baseline. Keep existing extracts intact.

For the data-backed comparison, follow [Getting Started, section 7](../../GettingStarted.md#7-extract-the-game-data) in a separate checkout with your own compatible **PoE1 3.29.3b** archive at `Client/Content.ggpk` and the listed prerequisites. The [PoE2 stage](../poe2-1.0.md#generate-a-private-trial-dataset) serves different tests.

```powershell
.\scripts\dev\extract-data.ps1 -List
.\scripts\dev\extract-data.ps1
```

Check [the manifest](../../../scripts/dev/extract-data.ps1), `logs/extract-<name>.log`, `data/extract-report.json` and `data/extract-stamps.json`. Verify the expected files, rows and names even if the stamps look current. Restart the test process after extraction because catalogs cache lookups. Keep client files, generated tables, keys, saves, raw logs and TRX files private.

### Run a group

Start with the example on its page. For a whole group set `$group` below. This reads the checkboxes and selects each distinct method once. A theory filter runs every argument row, so the result count may exceed the checklist count. Rebuild after code changes.

```powershell
$group = 'GEM-1'
$project = 'tests/GameServer.Gateway.Tests'
$pattern = '^- \[[ xX]\] \[(GW-\d{4})\]\([^)]+\) `([^`]+)`'
$cases = @(Get-Content "Agents/docs/gateway-failures/$group.md" -Encoding UTF8 | ForEach-Object {
    if ($_ -cmatch $pattern) {
        [pscustomobject]@{ Id = $Matches[1]; Name = "GameServer.Gateway.Tests.$($Matches[2])" }
    }
})
if (!$cases.Count) { throw 'No cases found. Check the group ID.' }
$filters = $cases | ForEach-Object { 'FullyQualifiedName=' + $_.Name.Split('(')[0] } | Sort-Object -Unique
$trx = "$group-$([guid]::NewGuid()).trx"
dotnet test $project -c Release --no-build --filter ($filters -join '|') --logger "trx;LogFileName=$trx"
```

### Compare a rerun

A failing test run normally returns a nonzero exit code. In the same session, read the fresh report below. Treat any missing, skipped, ambiguous or renamed case as unresolved until reconciled. Match the full displayed name including parameters. Some arguments already contain `···` in the runner’s output. Two passing rows share one such display name. Every listed failure had a unique name.

For GW-0386 and GW-0890, data enumeration failed before individual rows could run. After extraction the original name may disappear. Check the generated recipe or essence cases against the expected input count and verify all of them passed before closing either ID.

```powershell
[xml]$report = Get-Content "$project/TestResults/$trx" -Raw -Encoding UTF8 -ErrorAction Stop
$byName = [System.Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($r in $report.TestRun.Results.UnitTestResult) {
    if ($byName.ContainsKey($r.testName)) { $byName[$r.testName] = 'Ambiguous' }
    else { $byName.Add($r.testName, $r.outcome) }
}
$comparison = foreach ($case in $cases) {
    $state = if ($byName.ContainsKey($case.Name)) { $byName[$case.Name] } else { 'Unmatched' }
    [pscustomobject]@{ Id = $case.Id; Outcome = $state; Test = $case.Name }
}
$comparison | Group-Object Outcome | Select-Object Name, Count
$comparison | Where-Object Outcome -ne Passed | Format-Table Id, Outcome, Test -Wrap
```

Before submitting a fix, follow [AGENTS.md](../../../AGENTS.md). Rebuild on current `main` plus the change. Compare the full runs with identical inputs, including failures outside the claimed group. Keep a separate name for each report.

```powershell
dotnet test tests/GameServer.Core.Tests -c Release --no-build
dotnet test tests/GameServer.Data.Tests -c Release --no-build
$trx = "full-gateway-$([guid]::NewGuid()).trx"
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --logger "trx;LogFileName=$trx"
```

## Record the result

- **Passed with data alone** — link the tested revision and sanitized counts. Record the missing input and how it was restored. No gameplay change is needed for that result.
- **Fixed in code** — link the PR, passing case IDs, regression test and full-suite comparison. Explain any new failures or skips.
- **Still failing or blocked** — keep the box open. Record the next stop, required input or repro condition. If one shared fix moves the failure, keep its ID and update the tracking thread.
- **Review and close** — change `[ ]` to `[x]` only for exact cases with passing evidence. Link the issue or PR next to the affected section. Preserve IDs, original names and counts. Track new failures separately. Avoid bypassing assertions, removing theory rows, fabricating fixtures or changing production paths to make a run appear green.
