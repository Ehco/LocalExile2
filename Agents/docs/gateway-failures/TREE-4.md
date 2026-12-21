# TREE-4 · Tattoos and Timeless jewels

[Open TREE-4 in the tracker](https://ehco.github.io/LocalExile2/#TREE-4) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22TREE-4%22)

**26 cases across 24 methods.** Trace passive overrides, constraints and seeded transforms. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Check PassiveSkillTattoos, PassiveSkillTattooTargetSets, PassiveSkillOverrides, base items and Words. Resolve each requested name and its allowed targets.
2. Check graph geometry and adjacent nodes for replacements, group limits and keystones. For Timeless jewels verify the family, seed and radius independently.
3. Compare the original node with its transformed state and then remove the effect. Preserve the test’s exact seed and graph hash.

**Where to look**

[TattooCatalogue.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/TattooCatalogue.cs) · [TimelessJewelCatalog.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/TimelessJewelCatalog.cs) · [TimelessJewelEngine.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/TimelessJewelEngine.cs)

## Verification

Verify catalogue counts, limits, deterministic transformations and resulting character stats. Run the negative and restoration cases too.

After [setup](README.md#reproduce-the-run), start with `GW-1501`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.TattooTests.A_fire_tattoo_replaces_the_small_strength_node_in_the_pools'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### TimelessJewelTests.cs:150 · 3 cases

Stopped at [TimelessJewelTests.cs:150](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L150) · `Expected a value, got null`

- [ ] [GW-1519](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L145) `TimelessJewelTests.A_vaal_keystone_uses_the_selected_conqueror_version(conqueror: 1, name: "Divine Flesh", stat: "keystone_divine_flesh")`
- [ ] [GW-1520](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L145) `TimelessJewelTests.A_vaal_keystone_uses_the_selected_conqueror_version(conqueror: 2, name: "Immortal Ambition", stat: "keystone_soul_tether")`
- [ ] [GW-1521](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L145) `TimelessJewelTests.A_vaal_keystone_uses_the_selected_conqueror_version(conqueror: 3, name: "Corrupted Soul", stat: "keystone_corrupted_defences")`

### TattooTests.cs:107 · 1 case

Stopped at [TattooTests.cs:107](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L107) · `Expected a value, got null`

- [ ] [GW-1503](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L104) `TattooTests.A_tattoo_only_replaces_its_target_type`

### TattooTests.cs:118 · 1 case

Stopped at [TattooTests.cs:118](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L118) · `Expected a value, got null`

- [ ] [GW-1512](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L115) `TattooTests.Makanga_adjacency_fields_are_loaded_from_the_override`

### TattooTests.cs:144 · 1 case

Stopped at [TattooTests.cs:144](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L144) · `Expected 8, got 0`

- [ ] [GW-1508](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L134) `TattooTests.Honoured_Makanga_is_inactive_below_eight_allocated_neighbours`

### TattooTests.cs:165 · 1 case

Stopped at [TattooTests.cs:165](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L165) · `Null collection argument`

- [ ] [GW-1504](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L163) `TattooTests.Conditional_Makanga_stats_are_mapped`

### TattooTests.cs:182 · 1 case

Stopped at [TattooTests.cs:182](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L182) · `Expected 48, got 0`

- [ ] [GW-1509](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L180) `TattooTests.Journey_Makanui_has_the_48_base_keystones_and_never_picks_the_target`

### TattooTests.cs:249 · 1 case

Stopped at [TattooTests.cs:249](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L249) · `Expected a value, got null`

- [ ] [GW-1505](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L245) `TattooTests.Counting_tattoo_markers_are_mapped`

### TattooTests.cs:282 · 1 case

Stopped at [TattooTests.cs:282](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L282) · `Expected 76, got 75`

- [ ] [GW-1513](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L265) `TattooTests.Ngamahu_Makanga_is_inactive_above_one_allocated_neighbour`

### TattooTests.cs:40 · 1 case

Stopped at [TattooTests.cs:40](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L40) · `Expected 0, got null`

- [ ] [GW-1511](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L30) `TattooTests.Limits_use_the_client_limit_categories`

### TattooTests.cs:55 · 1 case

Stopped at [TattooTests.cs:55](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L55) · `Null reference`

- [ ] [GW-1502](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L49) `TattooTests.A_limit_refuses_a_second_tattoo_from_the_same_group_but_allows_replacement`

### TattooTests.cs:76 · 1 case

Stopped at [TattooTests.cs:76](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L76) · `Expected a value, got null`

- [ ] [GW-1507](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L71) `TattooTests.Every_pilot_tattoo_maps_to_at_least_one_client_stat`

### TattooTests.cs:8 · 1 case

Stopped at [TattooTests.cs:8](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L8) · `Expected 100, got 0`

- [ ] [GW-1514](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L6) `TattooTests.The_catalogue_has_all_100_tattoos_and_the_expected_targets`

### TattooTests.cs:97 · 1 case

Stopped at [TattooTests.cs:97](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L97) · `Expected 4, got 14`

- [ ] [GW-1501](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L82) `TattooTests.A_fire_tattoo_replaces_the_small_strength_node_in_the_pools`

### TimelessJewelTests.cs:108 · 1 case

Stopped at [TimelessJewelTests.cs:108](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L108) · `Expected a value, got null`

- [ ] [GW-1523](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L103) `TimelessJewelTests.A_vaal_small_passive_matches_the_pob_lookup_table`

### TimelessJewelTests.cs:126 · 1 case

Stopped at [TimelessJewelTests.cs:126](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L126) · `Expected a value, got null`

- [ ] [GW-1522](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L121) `TimelessJewelTests.A_vaal_notable_matches_the_pob_lookup_table`

### TimelessJewelTests.cs:210 · 1 case

Stopped at [TimelessJewelTests.cs:210](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L210) · `Expected a value, got null`

- [ ] [GW-1527](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L205) `TimelessJewelTests.Karui_adds_strength_to_an_attribute_small_passive`

### TimelessJewelTests.cs:224 · 1 case

Stopped at [TimelessJewelTests.cs:224](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L224) · `Expected a value, got null`

- [ ] [GW-1530](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L219) `TimelessJewelTests.Templar_replaces_an_attribute_small_with_devotion`

### TimelessJewelTests.cs:239 · 1 case

Stopped at [TimelessJewelTests.cs:239](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L239) · `Expected a value, got null`

- [ ] [GW-1526](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L234) `TimelessJewelTests.Kalguur_adds_ward_to_an_attribute_small`

### TimelessJewelTests.cs:253 · 1 case

Stopped at [TimelessJewelTests.cs:253](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L253) · `Expected a value, got null`

- [ ] [GW-1524](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L248) `TimelessJewelTests.Elegant_Hubris_blanks_a_small_passive`

### TimelessJewelTests.cs:26 · 1 case

Stopped at [TimelessJewelTests.cs:26](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L26) · `Expected a value, got null`

- [ ] [GW-1516](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L23) `TimelessJewelTests.A_glorious_vanity_item_carries_the_alternate_tree_mod`

### TimelessJewelTests.cs:46 · 1 case

Stopped at [TimelessJewelTests.cs:46](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L46) · `Expected a value, got null`

- [ ] [GW-1528](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L43) `TimelessJewelTests.Militant_Faith_carries_two_distinct_current_devotion_mods`

### TimelessJewelTests.cs:62 · 1 case

Stopped at [TimelessJewelTests.cs:62](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L62) · `Expected a value, got null`

- [ ] [GW-1517](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L59) `TimelessJewelTests.A_legacy_revision_uses_the_legacy_conqueror_name_and_v0_keystone`

### TimelessJewelTests.cs:81 · 1 case

Stopped at [TimelessJewelTests.cs:81](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L81) · `Expected a value, got null`

- [ ] [GW-1525](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L78) `TimelessJewelTests.Elegant_Hubris_uses_the_displayed_x20_seed`

### TimelessJewelTests.cs:93 · 1 case

Stopped at [TimelessJewelTests.cs:93](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L93) · `Expected true, got false`

- [ ] [GW-1531](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L90) `TimelessJewelTests.The_graph_carries_the_client_tree_geometry`
