# TREE-1 · Passive tree and masteries

[Open TREE-1 in the tracker](https://ehco.github.io/LocalExile2/#TREE-1) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22TREE-1%22)

**12 cases across 10 methods.** Check graph membership, node IDs and mastery effects. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Verify PassiveSkills, PassiveSkillMasteryGroups, PassiveSkillMasteryEffects and the passive-graphs output. Confirm the tree loads before querying nodes.
2. Check Block Mastery node 5368 and its four effects. For each other test resolve the supplied graph or node hash to the expected name.
3. Follow allocation into the relevant weapon, life, mana, defence or spell calculation. Check graph membership before changing the consumer.

**Where to look**

[PassiveTree.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/PassiveTree.cs) · [PassiveTreeTests.cs:16](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveTreeTests.cs#L16)

## Verification

Run the node and mastery checks, then the named consumer. Verify both the selected node identity and its effect.

After [setup](README.md#reproduce-the-run), start with `GW-0130`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.ArmourAttackDamageTests.The_real_Steel_Willed_node_supplies_two_percent_per_complete_450_final_armour'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### LifeManaPoolSourceTests.cs:151 · 3 cases

Stopped at [LifeManaPoolSourceTests.cs:151](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L151) · `Null reference`

- [ ] [GW-1083](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L148) `LifeManaPoolSourceTests.Actual_negative_passive_vectors_remain_signed_without_claiming_tree_admission(graph: 20931, name: "Crimson Power", coefficient: -6, expectedLife: 98)`
- [ ] [GW-1084](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L148) `LifeManaPoolSourceTests.Actual_negative_passive_vectors_remain_signed_without_claiming_tree_admission(graph: 24063, name: "Sanguine Power", coefficient: -3, expectedLife: 128)`
- [ ] [GW-1085](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L148) `LifeManaPoolSourceTests.Actual_negative_passive_vectors_remain_signed_without_claiming_tree_admission(graph: 56940, name: "The Apostate", coefficient: -12, expectedLife: 38)`

### ArmourAttackDamageTests.cs:35 · 1 case

Stopped at [ArmourAttackDamageTests.cs:35](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArmourAttackDamageTests.cs#L35) · `Expected a value, got null`

- [ ] [GW-0130](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArmourAttackDamageTests.cs#L32) `ArmourAttackDamageTests.The_real_Steel_Willed_node_supplies_two_percent_per_complete_450_final_armour`

### EnergyShieldPanelStatsTests.cs:70 · 1 case

Stopped at [EnergyShieldPanelStatsTests.cs:70](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L70) · `Expected true, got false`

- [ ] [GW-0864](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L65) `EnergyShieldPanelStatsTests.Removing_the_real_energy_shield_mastery_publishes_zero_in_the_next_full_update`

### ForestTrackingTests.cs:23 · 1 case

Stopped at [ForestTrackingTests.cs:23](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ForestTrackingTests.cs#L23) · `Null reference`

- [ ] [GW-0932](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ForestTrackingTests.cs#L20) `ForestTrackingTests.Real_node_counts_complete_groups_for_weapon_added_and_supported_attacks(evasion: -450, expected: 0)`

### PassiveTreeTests.cs:16 · 1 case

Stopped at [PassiveTreeTests.cs:16](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveTreeTests.cs#L16) · `PassiveTree.Loaded was false`

- [ ] [GW-1192](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveTreeTests.cs#L13) `PassiveTreeTests.Block_mastery_has_its_four_effects`

### SpellNoDamageTests.cs:128 · 1 case

Stopped at [SpellNoDamageTests.cs:128](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellNoDamageTests.cs#L128) · `Expected a value, got null`

- [ ] [GW-1479](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellNoDamageTests.cs#L125) `SpellNoDamageTests.Rampager_supplies_the_raw_key_without_admitting_the_class_or_allocating_its_node`

### WeaponLocalGatewayTests.cs:323 · 1 case

Stopped at [WeaponLocalGatewayTests.cs:323](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L323) · `Expected a typed value, got null`

- [ ] [GW-1613](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L321) `WeaponLocalGatewayTests.The_real_dual_wield_speed_passive_applies_only_after_its_weapon_pair_becomes_active`

### WeaponLocalGatewayTests.cs:343 · 1 case

Stopped at [WeaponLocalGatewayTests.cs:343](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L343) · `Expected a typed value, got null`

- [ ] [GW-1591](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L341) `WeaponLocalGatewayTests.A_real_bow_speed_passive_cannot_read_a_bow_stored_behind_the_active_wand`

### WeaponLocalGatewayTests.cs:361 · 1 case

Stopped at [WeaponLocalGatewayTests.cs:361](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L361) · `Expected a typed value, got null`

- [ ] [GW-1614](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L359) `WeaponLocalGatewayTests.The_real_shield_spell_block_passive_and_base_block_wait_for_the_active_shield`

### WhispererSpellAttackTests.cs:23 · 1 case

Stopped at [WhispererSpellAttackTests.cs:23](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WhispererSpellAttackTests.cs#L23) · `Expected a value, got null`

- [ ] [GW-1617](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WhispererSpellAttackTests.cs#L20) `WhispererSpellAttackTests.The_real_Whisperer_node_enables_the_fixed_transfer_stat`
