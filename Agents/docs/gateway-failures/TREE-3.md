# TREE-3 · Radius jewels and saved jewels

[Open TREE-3 in the tracker](https://ehco.github.io/LocalExile2/#TREE-3) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22TREE-3%22)

**82 cases across 37 methods.** Resolve jewels before radius, threshold and save logic. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Check the named jewel, base, Words entry and native mods before dereferencing or saving it. Eight cases reach ToSaved with a null reference, including two Timeless cases.
2. Verify the passive graph geometry, socket centre, radius and affected node set. Compare allocated and unallocated nodes and threshold criteria.
3. For Impossible Escape check the catalogue size and selected keystone. Use disposable saves for round trips and compare modifiers before and after reload.

**Where to look**

[RadiusJewelCatalogue.cs:293](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/RadiusJewelCatalogue.cs#L293) · [ThresholdJewels.cs:50](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ThresholdJewels.cs#L50) · [CharacterSaves.cs:424](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/CharacterSaves.cs#L424) · [UniqueCatalog.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/UniqueCatalog.cs)

## Verification

Verify the correct inclusion and exclusion of nodes, final stat deltas and serialized jewel state. A later failure in the calculation stays open.

After [setup](README.md#reproduce-the-run), start with `GW-1205`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.RadiusJewelTests.A_brute_force_solution_converts_strength_to_intelligence_in_the_pools'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### RadiusJewelCatalogue.cs:293 · 19 cases

Stopped at [RadiusJewelCatalogue.cs:293](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/RadiusJewelCatalogue.cs#L293) · `Null reference`

- [ ] [GW-1207](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L335) `RadiusJewelTests.Coated_shrapnel_grants_trap_and_mine_physical_damage_to_passives`
- [ ] [GW-1215](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L251) `RadiusJewelTests.Fevered_mind_replaces_notables_with_mana_cost_and_spell_damage`
- [ ] [GW-1217](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L262) `RadiusJewelTests.Fortress_covenant_replaces_notables_with_minion_damage_taken`
- [ ] [GW-1226](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L378) `RadiusJewelTests.Light_of_meaning_selects_one_of_its_variants`
- [ ] [GW-1228](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L348) `RadiusJewelTests.Martial_artistry_grants_unarmed_melee_attack_speed`
- [ ] [GW-1236](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L461) `RadiusJewelTests.Pugilist_and_Tempered_jewels_have_the_expected_scaling_count`
- [ ] [GW-1237](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L273) `RadiusJewelTests.Quickening_covenant_replaces_notables_with_reduced_minion_movement_speed`
- [ ] [GW-1239](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L365) `RadiusJewelTests.The_breach_jewels_scale_the_matching_resistance(name: "The Blue Dream", source: "base_lightning_damage_resistance_%", target: "add_power_charge_on_kill_%_chance", scale: 100, expected: 40)`
- [ ] [GW-1240](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L365) `RadiusJewelTests.The_breach_jewels_scale_the_matching_resistance(name: "The Blue Nightmare", source: "base_lightning_damage_resistance_%", target: "additional_spell_block_%", scale: 50, expected: 20)`
- [ ] [GW-1241](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L365) `RadiusJewelTests.The_breach_jewels_scale_the_matching_resistance(name: "The Green Dream", source: "base_cold_damage_resistance_%", target: "add_frenzy_charge_on_kill_%_chance", scale: 100, expected: 40)`
- [ ] [GW-1242](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L365) `RadiusJewelTests.The_breach_jewels_scale_the_matching_resistance(name: "The Green Nightmare", source: "base_cold_damage_resistance_%", target: "base_spell_suppression_chance_%", scale: 70, expected: 28)`
- [ ] [GW-1243](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L365) `RadiusJewelTests.The_breach_jewels_scale_the_matching_resistance(name: "The Red Dream", source: "base_fire_damage_resistance_%", target: "endurance_charge_on_kill_%", scale: 100, expected: 40)`
- [ ] [GW-1244](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L365) `RadiusJewelTests.The_breach_jewels_scale_the_matching_resistance(name: "The Red Nightmare", source: "base_fire_damage_resistance_%", target: "additional_block_%", scale: 50, expected: 20)`
- [ ] [GW-1274](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L449) `RadiusJewelTests.The_per_node_scaling_primary_rule_is_read(name: "Anatomical Knowledge", target: "base_maximum_life", per: 0, value: 3, divisor: True)`
- [ ] [GW-1275](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L449) `RadiusJewelTests.The_per_node_scaling_primary_rule_is_read(name: "Eldritch Knowledge", target: "chaos_damage_+%", per: 10, value: 5, divisor: False)`
- [ ] [GW-1276](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L449) `RadiusJewelTests.The_per_node_scaling_primary_rule_is_read(name: "Spire of Stone", target: "totem_life_+%", per: 10, value: 3, divisor: False)`
- [ ] [GW-1277](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L449) `RadiusJewelTests.The_per_node_scaling_primary_rule_is_read(name: "Static Electricity", target: "attack_maximum_added_lightning_damage", per: 0, value: 1, divisor: True)`
- [ ] [GW-1278](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L449) `RadiusJewelTests.The_per_node_scaling_primary_rule_is_read(name: "Tempered Flesh", target: "base_strength", per: 1, value: -1, divisor: False)`
- [ ] [GW-1279](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L449) `RadiusJewelTests.The_per_node_scaling_primary_rule_is_read(name: "Transcendent Flesh", target: "base_strength", per: 1, value: -1, divisor: False)`

### RadiusJewelTests.cs:432 · 11 cases

Stopped at [RadiusJewelTests.cs:432](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L432) · `Expected a value, got null`

- [ ] [GW-1263](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Anatomical Knowledge", mods: 2, baseName: "Cobalt Jewel", limit: 0)`
- [ ] [GW-1264](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Eldritch Knowledge", mods: 1, baseName: "Cobalt Jewel", limit: 0)`
- [ ] [GW-1265](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Pugilist", mods: 1, baseName: "Viridian Jewel", limit: 0)`
- [ ] [GW-1266](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Spire of Stone", mods: 2, baseName: "Crimson Jewel", limit: 1)`
- [ ] [GW-1267](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Static Electricity", mods: 1, baseName: "Viridian Jewel", limit: 0)`
- [ ] [GW-1268](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Tempered Flesh", mods: 2, baseName: "Crimson Jewel", limit: 0)`
- [ ] [GW-1269](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Tempered Mind", mods: 2, baseName: "Cobalt Jewel", limit: 0)`
- [ ] [GW-1270](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Tempered Spirit", mods: 2, baseName: "Viridian Jewel", limit: 0)`
- [ ] [GW-1271](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Transcendent Flesh", mods: 4, baseName: "Crimson Jewel", limit: 0)`
- [ ] [GW-1272](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Transcendent Mind", mods: 4, baseName: "Cobalt Jewel", limit: 0)`
- [ ] [GW-1273](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L429) `RadiusJewelTests.The_per_node_scaling_jewels_have_the_expected_item(name: "Transcendent Spirit", mods: 4, baseName: "Viridian Jewel", limit: 0)`

### RadiusJewelTests.cs:324 · 10 cases

Stopped at [RadiusJewelTests.cs:324](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L324) · `Expected a value, got null`

- [ ] [GW-1253](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "Coated Shrapnel", mods: 2, baseName: "Crimson Jewel", limit: 0)`
- [ ] [GW-1254](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "Martial Artistry", mods: 2, baseName: "Crimson Jewel", limit: 1)`
- [ ] [GW-1255](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Blue Dream", mods: 2, baseName: "Cobalt Jewel", limit: 0)`
- [ ] [GW-1256](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Blue Nightmare", mods: 3, baseName: "Cobalt Jewel", limit: 1)`
- [ ] [GW-1257](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Green Dream", mods: 2, baseName: "Viridian Jewel", limit: 0)`
- [ ] [GW-1258](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Green Nightmare", mods: 3, baseName: "Viridian Jewel", limit: 1)`
- [ ] [GW-1259](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Light of Meaning", mods: 2, baseName: "Prismatic Jewel", limit: 1)`
- [ ] [GW-1260](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Perandus Pact", mods: 2, baseName: "Prismatic Jewel", limit: 1)`
- [ ] [GW-1261](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Red Dream", mods: 2, baseName: "Crimson Jewel", limit: 0)`
- [ ] [GW-1262](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L321) `RadiusJewelTests.The_passive_addition_jewels_have_the_expected_item(name: "The Red Nightmare", mods: 3, baseName: "Crimson Jewel", limit: 1)`

### CharacterSaves.cs:424 · 8 cases

Stopped at [CharacterSaves.cs:424](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/CharacterSaves.cs#L424) · `Null reference`

- [ ] [GW-1205](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L36) `RadiusJewelTests.A_brute_force_solution_converts_strength_to_intelligence_in_the_pools`
- [ ] [GW-1206](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L61) `RadiusJewelTests.A_radius_jewel_is_refused_in_a_cluster_socket`
- [ ] [GW-1221](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L188) `RadiusJewelTests.Healthy_mind_has_a_one_item_limit`
- [ ] [GW-1225](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L396) `RadiusJewelTests.Light_of_meaning_life_addition_reaches_the_life_pool`
- [ ] [GW-1229](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L723) `RadiusJewelTests.Might_in_All_Forms_counts_radius_dex_and_int_toward_the_melee_bonus`
- [ ] [GW-1294](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L679) `RadiusJewelTests.Threshold_jewels_apply_only_when_the_radius_attribute_total_is_met`
- [ ] [GW-1518](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L180) `TimelessJewelTests.A_timeless_jewel_replaces_the_allocated_nodes_stats_in_the_pools`
- [ ] [GW-1529](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TimelessJewelTests.cs#L160) `TimelessJewelTests.Only_one_Historic_timeless_jewel_can_be_socketed`

### RadiusJewelTests.cs:24 · 6 cases

Stopped at [RadiusJewelTests.cs:24](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L24) · `Expected a value, got null`

- [ ] [GW-1280](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L21) `RadiusJewelTests.The_six_pilot_jewels_carry_the_expected_conversion(name: "Brute Force Solution", from: "base_strength", to: "base_intelligence")`
- [ ] [GW-1281](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L21) `RadiusJewelTests.The_six_pilot_jewels_carry_the_expected_conversion(name: "Careful Planning", from: "base_intelligence", to: "base_dexterity")`
- [ ] [GW-1282](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L21) `RadiusJewelTests.The_six_pilot_jewels_carry_the_expected_conversion(name: "Efficient Training", from: "base_intelligence", to: "base_strength")`
- [ ] [GW-1283](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L21) `RadiusJewelTests.The_six_pilot_jewels_carry_the_expected_conversion(name: "Fertile Mind", from: "base_dexterity", to: "base_intelligence")`
- [ ] [GW-1284](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L21) `RadiusJewelTests.The_six_pilot_jewels_carry_the_expected_conversion(name: "Fluid Motion", from: "base_strength", to: "base_dexterity")`
- [ ] [GW-1285](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L21) `RadiusJewelTests.The_six_pilot_jewels_carry_the_expected_conversion(name: "Inertia", from: "base_dexterity", to: "base_strength")`

### RadiusJewelTests.cs:847 · 5 cases

Stopped at [RadiusJewelTests.cs:847](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L847) · `Expected a value, got null`

- [ ] [GW-1287](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L844) `RadiusJewelTests.Thread_of_Hope_selects_the_ring_variant(variant: "Large Ring", ring: 3)`
- [ ] [GW-1288](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L844) `RadiusJewelTests.Thread_of_Hope_selects_the_ring_variant(variant: "Massive Ring", ring: 5)`
- [ ] [GW-1289](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L844) `RadiusJewelTests.Thread_of_Hope_selects_the_ring_variant(variant: "Medium Ring", ring: 2)`
- [ ] [GW-1290](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L844) `RadiusJewelTests.Thread_of_Hope_selects_the_ring_variant(variant: "Small Ring", ring: 1)`
- [ ] [GW-1291](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L844) `RadiusJewelTests.Thread_of_Hope_selects_the_ring_variant(variant: "Very Large Ring", ring: 4)`

### RadiusJewelTests.cs:90 · 5 cases

Stopped at [RadiusJewelTests.cs:90](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L90) · `Expected a value, got null`

- [ ] [GW-1245](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L87) `RadiusJewelTests.The_damage_and_defence_conversion_jewels_have_the_expected_item(name: "Cold Steel", mods: 1, baseName: "Viridian Jewel")`
- [ ] [GW-1246](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L87) `RadiusJewelTests.The_damage_and_defence_conversion_jewels_have_the_expected_item(name: "Energised Armour", mods: 2, baseName: "Crimson Jewel")`
- [ ] [GW-1247](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L87) `RadiusJewelTests.The_damage_and_defence_conversion_jewels_have_the_expected_item(name: "Energy From Within", mods: 2, baseName: "Cobalt Jewel")`
- [ ] [GW-1248](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L87) `RadiusJewelTests.The_damage_and_defence_conversion_jewels_have_the_expected_item(name: "Fireborn", mods: 1, baseName: "Crimson Jewel")`
- [ ] [GW-1249](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L87) `RadiusJewelTests.The_damage_and_defence_conversion_jewels_have_the_expected_item(name: "Healthy Mind", mods: 2, baseName: "Cobalt Jewel")`

### RadiusJewelTests.cs:241 · 3 cases

Stopped at [RadiusJewelTests.cs:241](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L241) · `Expected a value, got null`

- [ ] [GW-1250](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L238) `RadiusJewelTests.The_notable_replacement_jewels_have_the_expected_item(name: "Fevered Mind", mods: 2, baseName: "Cobalt Jewel", level: 1)`
- [ ] [GW-1251](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L238) `RadiusJewelTests.The_notable_replacement_jewels_have_the_expected_item(name: "Fortress Covenant", mods: 4, baseName: "Cobalt Jewel", level: 20)`
- [ ] [GW-1252](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L238) `RadiusJewelTests.The_notable_replacement_jewels_have_the_expected_item(name: "Quickening Covenant", mods: 3, baseName: "Viridian Jewel", level: 20)`

### ThresholdJewels.cs:50 · 2 cases

Stopped at [ThresholdJewels.cs:50](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ThresholdJewels.cs#L50) · `Null reference`

- [ ] [GW-1292](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L659) `RadiusJewelTests.Threshold_aliases_use_the_client_stat_targets`
- [ ] [GW-1293](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L639) `RadiusJewelTests.Threshold_jewel_mods_parse_into_attribute_conditions`

### RadiusJewelTests.cs:553 · 2 cases

Stopped at [RadiusJewelTests.cs:553](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L553) · `Expected a value, got null`

- [ ] [GW-1218](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L550) `RadiusJewelTests.Global_only_radius_jewels_have_an_item_but_no_radius_conversion(name: "Pitch Darkness")`
- [ ] [GW-1219](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L550) `RadiusJewelTests.Global_only_radius_jewels_have_an_item_but_no_radius_conversion(name: "Sudden Ignition")`

### RadiusJewelTests.cs:505 · 1 case

Stopped at [RadiusJewelTests.cs:505](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L505) · `Expected a value, got null`

- [ ] [GW-1231](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L502) `RadiusJewelTests.Might_of_the_Meek_has_the_expected_item`

### RadiusJewelTests.cs:527 · 1 case

Stopped at [RadiusJewelTests.cs:527](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L527) · `Expected a value, got null`

- [ ] [GW-1230](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L524) `RadiusJewelTests.Might_in_All_Forms_has_the_expected_item`

### RadiusJewelTests.cs:569 · 1 case

Stopped at [RadiusJewelTests.cs:569](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L569) · `Expected a value, got null`

- [ ] [GW-1213](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L563) `RadiusJewelTests.Every_threshold_jewel_has_a_creatable_item`

### RadiusJewelTests.cs:583 · 1 case

Stopped at [RadiusJewelTests.cs:583](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L583) · `Expected a value, got null`

- [ ] [GW-1209](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L577) `RadiusJewelTests.Combat_Focus_can_be_selected_by_base`

### RadiusJewelTests.cs:590 · 1 case

Stopped at [RadiusJewelTests.cs:590](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L590) · `Expected 48, got 0`

- [ ] [GW-1222](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L588) `RadiusJewelTests.Impossible_Escape_has_a_keystone_variant_item`

### RadiusJewelTests.cs:612 · 1 case

Stopped at [RadiusJewelTests.cs:612](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L612) · `Null reference`

- [ ] [GW-1223](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L609) `RadiusJewelTests.Impossible_Escape_migrates_a_legacy_row_value_to_the_keystone_hash`

### RadiusJewelTests.cs:716 · 1 case

Stopped at [RadiusJewelTests.cs:716](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L716) · `Expected a value, got null`

- [ ] [GW-1227](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L713) `RadiusJewelTests.Lioneyes_Fall_has_an_item_source_but_no_server_conversion`

### RadiusJewelTests.cs:824 · 1 case

Stopped at [RadiusJewelTests.cs:824](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L824) · `Expected a value, got null`

- [ ] [GW-1224](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L821) `RadiusJewelTests.Intuitive_Leap_has_the_allocation_rule`

### RadiusJewelTests.cs:874 · 1 case

Stopped at [RadiusJewelTests.cs:874](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L874) · `Expected a value, got null`

- [ ] [GW-1286](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L870) `RadiusJewelTests.Thread_of_Hope_does_not_bypass_jewel_sockets`

### RadiusJewelTests.cs:889 · 1 case

Stopped at [RadiusJewelTests.cs:889](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L889) · `Expected a value, got null`

- [ ] [GW-1295](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L886) `RadiusJewelTests.Unnatural_Instinct_has_the_small_swap`

### RadiusJewelTests.cs:919 · 1 case

Stopped at [RadiusJewelTests.cs:919](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L919) · `Collection was empty`

- [ ] [GW-1234](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L915) `RadiusJewelTests.Nodes_in_ring_are_between_the_client_radii`
