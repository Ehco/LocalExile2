# GEM-1 · Arcane Might and effect constants

[Open GEM-1 in the tracker](https://ehco.github.io/LocalExile2/#GEM-1) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22GEM-1%22)

**26 cases across 2 methods.** Find key 11814 in skill-owned effect stats. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. For each of the 24 effect rows, resolve EffectRow and read level 1, quality 0. Inspect GrantedEffectStatSets constant arrays as well as level-dependent rows.
2. Check the skill-owned mapping for key 11814 before computing the ratio. Verify the grant does not leak to unrelated skills.
3. The other two cases report physical minimum 100. Resolve the actor’s named stats, then follow the expected 130 and 170 into packet construction.

**Where to look**

[SkillCatalog.cs:1003](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/SkillCatalog.cs#L1003) · [SkillCatalog.cs:1037](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/SkillCatalog.cs#L1037) · [ArcaneMightTests.cs:82](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L82) · [Program.Rage.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/Program.Rage.cs#L11)

## Verification

Run both methods. Each ratio should match its own argument, the unrelated skill should get no increase and both packet minimums should match.

After [setup](README.md#reproduce-the-run), start with `GW-0097`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### ArcaneMightTests.cs:82 · 24 cases

Stopped at [ArcaneMightTests.cs:82](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L82) · `Key 11814 absent from effect stats`

- [ ] [GW-0097](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "GigaKineticBlastMercenary", ratio: 200)`
- [ ] [GW-0098](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "HeavyStrikeAltMercenary", ratio: 150)`
- [ ] [GW-0099](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "HeavyStrikeAltY", ratio: 150)`
- [ ] [GW-0100](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticBlast", ratio: 150)`
- [ ] [GW-0101](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticBlastAltMercenary", ratio: 200)`
- [ ] [GW-0102](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticBlastAltX", ratio: 150)`
- [ ] [GW-0103](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticBlastAltY", ratio: 150)`
- [ ] [GW-0104](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticBolt", ratio: 200)`
- [ ] [GW-0105](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticBoltAltY", ratio: 200)`
- [ ] [GW-0106](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticBoltMercenary", ratio: 200)`
- [ ] [GW-0107](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticFusillade", ratio: 150)`
- [ ] [GW-0108](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticFusilladeAltX", ratio: 150)`
- [ ] [GW-0109](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticRain", ratio: 200)`
- [ ] [GW-0110](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticRainAltX", ratio: 200)`
- [ ] [GW-0111](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticRainAltXMercenary", ratio: 200)`
- [ ] [GW-0112](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "KineticRainKineticInstability", ratio: 200)`
- [ ] [GW-0113](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "PowerSiphon", ratio: 150)`
- [ ] [GW-0114](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "PowerSiphonAltX", ratio: 150)`
- [ ] [GW-0115](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "PowerSiphonAltY", ratio: 150)`
- [ ] [GW-0116](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "PowerSiphonMercenary", ratio: 150)`
- [ ] [GW-0117](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "SomaticShell", ratio: 150)`
- [ ] [GW-0118](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "TriggeredSupportGreaterKineticInstability", ratio: 150)`
- [ ] [GW-0119](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "TriggeredSupportKineticInstability", ratio: 150)`
- [ ] [GW-0120](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L79) `ArcaneMightTests.Inventoried_skill_constants_load_without_grant_leakage(effect: "VaalPowerSiphon", ratio: 150)`

### ArcaneMightTests.cs:127 · 2 cases

Stopped at [ArcaneMightTests.cs:127](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L127)

- [ ] [GW-0121](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L115) `ArcaneMightTests.Ordinary_weapon_components_use_actual_melee_context_with_the_transfer(melee: False, physical: 130, fire: 130)` — `Expected 130, got 100`
- [ ] [GW-0122](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L115) `ArcaneMightTests.Ordinary_weapon_components_use_actual_melee_context_with_the_transfer(melee: True, physical: 170, fire: 150)` — `Expected 170, got 100`
