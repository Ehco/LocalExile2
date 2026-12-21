# TREE-2 · Jewel slots and cluster sockets

[Open TREE-2 in the tracker](https://ehco.github.io/LocalExile2/#TREE-2) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22TREE-2%22)

**27 cases across 25 methods.** Verify socket mapping and cluster topology. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Check PassiveJewelSlots against the passive graph. Verify slot 0 maps to node 26725 and check the large slots and children of slot 11.
2. Resolve the requested cluster or unique jewel using the item and modifier inputs. Check the active socket and its parent allocation.
3. Test insertion, removal, refund and reload where covered. Inspect saved socket indices separately from graph node IDs.

**Where to look**

[PassiveTree.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/PassiveTree.cs) · [PassiveJewelTests.cs:36](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L36) · [PassiveJewelTests.cs:133](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L133)

## Verification

Show the intended socket mapping and allocation survive the selected transition. Verify the resulting bonuses and rejected placements.

After [setup](README.md#reproduce-the-run), start with `GW-1160`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.PassiveJewelTests.A_cluster_jewel_cannot_leave_while_jewels_are_inside_it'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### PassiveJewelTests.cs:789 · 3 cases

Stopped at [PassiveJewelTests.cs:789](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L789) · `Missing nullable value`

- [ ] [GW-1186](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L781) `PassiveJewelTests.The_Adorned_scales_a_corrupted_magic_jewel_in_another_socket(percent: 0, expectedFire: 15)`
- [ ] [GW-1187](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L781) `PassiveJewelTests.The_Adorned_scales_a_corrupted_magic_jewel_in_another_socket(percent: 100, expectedFire: 30)`
- [ ] [GW-1188](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L781) `PassiveJewelTests.The_Adorned_scales_a_corrupted_magic_jewel_in_another_socket(percent: 1000, expectedFire: 165)`

### PassiveJewelTests.cs:116 · 1 case

Stopped at [PassiveJewelTests.cs:116](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L116) · `Missing nullable value`

- [ ] [GW-1168](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L106) `PassiveJewelTests.A_jewel_with_additional_block_raises_attack_and_spell_block`

### PassiveJewelTests.cs:133 · 1 case

Stopped at [PassiveJewelTests.cs:133](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L133) · `Collection differs from expected entries`

- [ ] [GW-1190](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L129) `PassiveJewelTests.The_tree_knows_which_sockets_take_large_cluster_jewels`

### PassiveJewelTests.cs:142 · 1 case

Stopped at [PassiveJewelTests.cs:142](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L142) · `Collection differs from expected entries`

- [ ] [GW-1169](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L139) `PassiveJewelTests.A_large_cluster_socket_creates_three_medium_expansion_cells`

### PassiveJewelTests.cs:157 · 1 case

Stopped at [PassiveJewelTests.cs:157](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L157) · `Expected a value, got null`

- [ ] [GW-1191](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L152) `PassiveJewelTests.Voices_comes_in_the_four_empty_passive_variants`

### PassiveJewelTests.cs:198 · 1 case

Stopped at [PassiveJewelTests.cs:198](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L198) · `Missing nullable value`

- [ ] [GW-1166](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L189) `PassiveJewelTests.A_jewel_in_a_cluster_socket_counts_and_stops_when_the_cluster_leaves`

### PassiveJewelTests.cs:254 · 1 case

Stopped at [PassiveJewelTests.cs:254](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L254) · `Missing nullable value`

- [ ] [GW-1172](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L246) `PassiveJewelTests.A_medium_cluster_jewel_opens_its_small_socket`

### PassiveJewelTests.cs:275 · 1 case

Stopped at [PassiveJewelTests.cs:275](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L275) · `Missing nullable value`

- [ ] [GW-1176](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L267) `PassiveJewelTests.A_small_cluster_in_a_medium_socket_is_mapped_on_half_the_ring`

### PassiveJewelTests.cs:302 · 1 case

Stopped at [PassiveJewelTests.cs:302](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L302) · `Missing nullable value`

- [ ] [GW-1177](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L294) `PassiveJewelTests.A_small_cluster_with_notables_puts_one_notable_and_two_theme_smalls`

### PassiveJewelTests.cs:333 · 1 case

Stopped at [PassiveJewelTests.cs:333](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L333) · `Missing nullable value`

- [ ] [GW-1175](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L325) `PassiveJewelTests.A_small_cluster_in_a_large_tree_socket_uses_its_own_ring`

### PassiveJewelTests.cs:36 · 1 case

Stopped at [PassiveJewelTests.cs:36](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L36) · `Expected 26725, got null`

- [ ] [GW-1189](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L33) `PassiveJewelTests.The_pane_slots_map_to_the_ordinary_jewel_sockets`

### PassiveJewelTests.cs:363 · 1 case

Stopped at [PassiveJewelTests.cs:363](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L363) · `Missing nullable value`

- [ ] [GW-1173](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L355) `PassiveJewelTests.A_nested_cluster_leaves_while_the_outer_jewel_keeps_its_passives`

### PassiveJewelTests.cs:396 · 1 case

Stopped at [PassiveJewelTests.cs:396](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L396) · `Missing nullable value`

- [ ] [GW-1163](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L388) `PassiveJewelTests.A_cluster_jewel_opens_only_the_sockets_it_has`

### PassiveJewelTests.cs:445 · 1 case

Stopped at [PassiveJewelTests.cs:445](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L445) · `Missing nullable value`

- [ ] [GW-1160](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L437) `PassiveJewelTests.A_cluster_jewel_cannot_leave_while_jewels_are_inside_it`

### PassiveJewelTests.cs:491 · 1 case

Stopped at [PassiveJewelTests.cs:491](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L491) · `Missing nullable value`

- [ ] [GW-1162](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L483) `PassiveJewelTests.A_cluster_jewel_of_any_size_that_is_socketed_has_allocatable_nodes`

### PassiveJewelTests.cs:521 · 1 case

Stopped at [PassiveJewelTests.cs:521](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L521) · `Missing nullable value`

- [ ] [GW-1164](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L513) `PassiveJewelTests.A_cluster_jewels_node_budget_counts_its_sockets_as_passives`

### PassiveJewelTests.cs:565 · 1 case

Stopped at [PassiveJewelTests.cs:565](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L565) · `Missing nullable value`

- [ ] [GW-1178](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L557) `PassiveJewelTests.A_tree_socket_cluster_gives_the_theme_on_its_smalls_as_they_are_taken`

### PassiveJewelTests.cs:596 · 1 case

Stopped at [PassiveJewelTests.cs:596](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L596) · `Missing nullable value`

- [ ] [GW-1183](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L588) `PassiveJewelTests.Nested_cluster_jewels_both_give_their_theme`

### PassiveJewelTests.cs:626 · 1 case

Stopped at [PassiveJewelTests.cs:626](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L626) · `Missing nullable value`

- [ ] [GW-1165](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L618) `PassiveJewelTests.A_fully_allocated_cluster_adds_its_notables_on_top_of_the_theme`

### PassiveJewelTests.cs:657 · 1 case

Stopped at [PassiveJewelTests.cs:657](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L657) · `Missing nullable value`

- [ ] [GW-1171](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L649) `PassiveJewelTests.A_medium_cluster_counts_once_its_passives_are_allocated`

### PassiveJewelTests.cs:706 · 1 case

Stopped at [PassiveJewelTests.cs:706](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L706) · `Missing nullable value`

- [ ] [GW-1181](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L698) `PassiveJewelTests.Every_notable_is_added_once_the_cluster_is_allocated`

### PassiveJewelTests.cs:738 · 1 case

Stopped at [PassiveJewelTests.cs:738](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L738) · `Expected a value, got null`

- [ ] [GW-1185](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L731) `PassiveJewelTests.Rational_Doctrine_is_creatable_with_its_four_ground_mods`

### PassiveJewelTests.cs:767 · 1 case

Stopped at [PassiveJewelTests.cs:767](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L767) · `Expected a value, got null`

- [ ] [GW-1182](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L764) `PassiveJewelTests.Global_unique_jewels_create_unique_items_with_their_visuals_and_mods`

### PassiveJewelTests.cs:85 · 1 case

Stopped at [PassiveJewelTests.cs:85](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L85) · `Missing nullable value`

- [ ] [GW-1174](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L77) `PassiveJewelTests.A_percentage_strength_jewel_scales_the_character_pools`

### RadiusJewelTests.cs:628 · 1 case

Stopped at [RadiusJewelTests.cs:628](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L628) · `Missing nullable value`

- [ ] [GW-1235](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L620) `RadiusJewelTests.Only_one_Impossible_Escape_can_be_socketed`
