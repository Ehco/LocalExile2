# ITEM-7 · Unique items and special modifiers

[Open ITEM-7 in the tracker](https://ehco.github.io/LocalExile2/#ITEM-7) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22ITEM-7%22)

**6 cases across 4 methods.** Verify unique definitions, artwork and native mods. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Trace the tested unique from the definition to its resolved base. Check Words, UniqueStashLayout and ItemVisualIdentity for the selected artwork.
2. Check the tested native modifier ID and stat in Mods and Stats. For Militant Faith verify the jewel exists before replacing its modifiers.
3. Test Headhunter creation and identification separately from visual identity. Check the Tabula modifier in every tested mod section.

**Where to look**

[UniqueCatalog.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/UniqueCatalog.cs) · [ModCatalog.cs:115](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ModCatalog.cs#L115) · [TimelessJewelCatalog.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/TimelessJewelCatalog.cs)

## Verification

Verify the original unique, its identity and the expected resistance or defence effect. Run all argument rows for the selected method.

After [setup](README.md#reproduce-the-run), start with `GW-0184`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AscendancyGatewayIntegrationTests.Ancient_orb_reforges_a_unique_within_its_class_and_rarity'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### SpecialLocalDefenceTests.cs:73 · 3 cases

Stopped at [SpecialLocalDefenceTests.cs:73](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpecialLocalDefenceTests.cs#L73) · `Null reference`

- [ ] [GW-1458](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpecialLocalDefenceTests.cs#L69) `SpecialLocalDefenceTests.Tabulas_native_mod_removes_ES_from_every_mod_list_even_while_unidentified(section: Explicit)`
- [ ] [GW-1459](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpecialLocalDefenceTests.cs#L69) `SpecialLocalDefenceTests.Tabulas_native_mod_removes_ES_from_every_mod_list_even_while_unidentified(section: Hidden)`
- [ ] [GW-1460](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpecialLocalDefenceTests.cs#L69) `SpecialLocalDefenceTests.Tabulas_native_mod_removes_ES_from_every_mod_list_even_while_unidentified(section: Implicit)`

### DevotionStatsTests.cs:59 · 1 case

Stopped at [DevotionStatsTests.cs:59](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L59) · `Null reference`

- [ ] [GW-0779](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L43) `DevotionStatsTests.Militant_faith_resistance_mod_reaches_the_resistance_pools`

### UniqueBeltGatewayTests.cs:66 · 1 case

Stopped at [UniqueBeltGatewayTests.cs:66](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/UniqueBeltGatewayTests.cs#L66) · `Null reference`

- [ ] [GW-0184](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/UniqueBeltGatewayTests.cs#L63) `AscendancyGatewayIntegrationTests.Ancient_orb_reforges_a_unique_within_its_class_and_rarity`

### UniqueBeltGatewayTests.cs:87 · 1 case

Stopped at [UniqueBeltGatewayTests.cs:87](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/UniqueBeltGatewayTests.cs#L87) · `Null reference`

- [ ] [GW-0198](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/UniqueBeltGatewayTests.cs#L85) `AscendancyGatewayIntegrationTests.Headhunter_has_its_ordinary_art_not_the_alternate_one`
