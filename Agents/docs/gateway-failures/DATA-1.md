# DATA-1 · Missing files

[Open DATA-1 in the tracker](https://ehco.github.io/LocalExile2/#DATA-1) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22DATA-1%22)

**84 cases across 56 methods.** Check 13 named inputs and the extraction report. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

All 84 cases explicitly reported a missing file or directory. Several tests share one failing initializer. This table counts affected test results.

| Required input | Cases | Manifest entry |
| --- | ---: | --- |
| `data/tables/CraftingBenchOptions.json` | 44 | `tables` |
| `data/tables/Mods.json` | 16 | `tables` |
| `data/tables/CharacterPanelStats.json` | 8 | `tables` |
| `data/tables/BuffDefinitions.json` | 4 | `tables` |
| `data/tables/BaseItemTypes.json` | 3 | `tables` |
| `data/object-types.json` | 2 | `object-types` |
| `data/tables/Essences.json` | 1 | `tables` |
| `data/tables/QuestRewardOffers.json` | 1 | `tables` |
| `data/tables/ClientStrings.json` | 1 | `tables` |
| `data/tables/Flasks.json` | 1 | `tables` |
| `data/tables/QuestFlags.json` | 1 | `tables` |
| `data/tables/Words.json` | 1 | `tables` |
| `data/tables/ActiveSkillType.json` | 1 | `tables` |

1. Run the private extraction steps in the guide. Match each file below to its generator. Check that the JSON parses, has rows and matches the expected version.
2. Start with CraftingBenchOptions.json. A shared initializer reports this error in 44 cases across unrelated suites. Run BenchCraftingTests in isolation, then the other methods and the full suite in fresh processes.
3. Resolve the first missing dependency in each affected reader. Compare the next stop with the original before editing any behavior.

**Where to look**

[GameDataFiles.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/GameDataFiles.cs) · [ItemCatalog.cs:482](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L482) · [ModCatalog.cs:115](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ModCatalog.cs#L115)

## Verification

List the case IDs that pass with data alone and those that reach a new failure. For any missing output after a successful extract, isolate its generator and give a minimal reproduction.

After [setup](README.md#reproduce-the-run), start with `GW-0234`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AscendancyGatewayIntegrationTests.Native_Frenzy_speed_rows_read_the_composed_percentage_keys'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### InherentAttributeBonusTests.cs:182 · 16 cases

Stopped at [InherentAttributeBonusTests.cs:182](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L182) · `Missing data/tables/Mods.json`

- [ ] [GW-1010](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 16635, id: "NoMaximumLifePerStrengthUnique__1", hash: 57170, flag: "gain_no_maximum_life_from_strength", flagKey: 7964, attribute: "", attributeKey: 0, addedAttribute: 0, generation: 3)`
- [ ] [GW-1011](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 16636, id: "NoMaximumLifePerStrengthUnique__2", hash: 7062, flag: "gain_no_maximum_life_from_strength", flagKey: 7964, attribute: "", attributeKey: 0, addedAttribute: 0, generation: 3)`
- [ ] [GW-1012](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 16637, id: "NoMaximumManaPerIntelligenceUnique__1", hash: 24103, flag: "gain_no_maximum_mana_from_intelligence", flagKey: 7965, attribute: "", attributeKey: 0, addedAttribute: 0, generation: 3)`
- [ ] [GW-1013](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35350, id: "WeaponTreeDexterityAndNoInherentBonusFromDexterity"···, hash: 16930, flag: "gain_no_inherent_bonus_from_dexterity", flagKey: 18387, attribute: "additional_dexterity", attributeKey: 583, addedAttribute: 60, generation: 31)`
- [ ] [GW-1014](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35351, id: "WeaponTreeDexterityAndNoInherentBonusFromDexterity"···, hash: 8354, flag: "gain_no_inherent_bonus_from_dexterity", flagKey: 18387, attribute: "additional_dexterity", attributeKey: 583, addedAttribute: 80, generation: 31)`
- [ ] [GW-1015](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35352, id: "WeaponTreeDexterityAndNoInherentBonusFromDexterity"···, hash: 38614, flag: "gain_no_inherent_bonus_from_dexterity", flagKey: 18387, attribute: "additional_dexterity", attributeKey: 583, addedAttribute: 90, generation: 31)`
- [ ] [GW-1016](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35353, id: "WeaponTreeDexterityAndNoInherentBonusFromDexterity"···, hash: 4318, flag: "gain_no_inherent_bonus_from_dexterity", flagKey: 18387, attribute: "additional_dexterity", attributeKey: 583, addedAttribute: 120, generation: 31)`
- [ ] [GW-1017](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35354, id: "WeaponTreeIntelligenceAndNoInherentBonusFromIntell"···, hash: 51377, flag: "gain_no_inherent_bonus_from_intelligence", flagKey: 18388, attribute: "additional_intelligence", attributeKey: 580, addedAttribute: 60, generation: 31)`
- [ ] [GW-1018](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35355, id: "WeaponTreeIntelligenceAndNoInherentBonusFromIntell"···, hash: 10817, flag: "gain_no_inherent_bonus_from_intelligence", flagKey: 18388, attribute: "additional_intelligence", attributeKey: 580, addedAttribute: 80, generation: 31)`
- [ ] [GW-1019](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35356, id: "WeaponTreeIntelligenceAndNoInherentBonusFromIntell"···, hash: 54004, flag: "gain_no_inherent_bonus_from_intelligence", flagKey: 18388, attribute: "additional_intelligence", attributeKey: 580, addedAttribute: 90, generation: 31)`
- [ ] [GW-1020](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35357, id: "WeaponTreeIntelligenceAndNoInherentBonusFromIntell"···, hash: 48986, flag: "gain_no_inherent_bonus_from_intelligence", flagKey: 18388, attribute: "additional_intelligence", attributeKey: 580, addedAttribute: 120, generation: 31)`
- [ ] [GW-1021](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35358, id: "WeaponTreeStrengthAndNoInherentBonusFromStrength1", hash: 18252, flag: "gain_no_inherent_bonus_from_strength", flagKey: 15532, attribute: "additional_strength", attributeKey: 577, addedAttribute: 60, generation: 31)`
- [ ] [GW-1022](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35359, id: "WeaponTreeStrengthAndNoInherentBonusFromStrength2", hash: 4210, flag: "gain_no_inherent_bonus_from_strength", flagKey: 15532, attribute: "additional_strength", attributeKey: 577, addedAttribute: 80, generation: 31)`
- [ ] [GW-1023](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35360, id: "WeaponTreeStrengthAndNoInherentBonusFromStrength2h"···, hash: 8883, flag: "gain_no_inherent_bonus_from_strength", flagKey: 15532, attribute: "additional_strength", attributeKey: 577, addedAttribute: 90, generation: 31)`
- [ ] [GW-1024](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 35361, id: "WeaponTreeStrengthAndNoInherentBonusFromStrength2h"···, hash: 2451, flag: "gain_no_inherent_bonus_from_strength", flagKey: 15532, attribute: "additional_strength", attributeKey: 577, addedAttribute: 120, generation: 31)`
- [ ] [GW-1025](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L209) `InherentAttributeBonusTests.Sixteen_complete_native_vectors_survive_the_catalog_and_saved_roundtrips(row: 39310, id: "MutatedUniqueBodyStr7GainNoInherentBonusFromStreng"···, hash: 44021, flag: "gain_no_inherent_bonus_from_strength", flagKey: 15532, attribute: "", attributeKey: 0, addedAttribute: 0, generation: 3)`

### PercentageAttributeEquipmentTests.cs · 9 cases

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1193](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L155) `PercentageAttributeEquipmentTests.Both_equipment_overloads_share_no_attribute_requirement_and_level_rules(flag: "local_no_attribute_requirements")`
- [ ] [GW-1194](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L155) `PercentageAttributeEquipmentTests.Both_equipment_overloads_share_no_attribute_requirement_and_level_rules(flag: "local_unique_tabula_rasa_no_requirement_or_energy_"···)`
- [ ] [GW-1195](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L62) `PercentageAttributeEquipmentTests.Inactive_percentage_source_cannot_reactivate_using_its_own_increase`
- [ ] [GW-1196](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L118) `PercentageAttributeEquipmentTests.Real_minus_one_hundred_typed_sources_leave_zero_attributes_and_no_dependent_gear`
- [ ] [GW-1197](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L102) `PercentageAttributeEquipmentTests.Real_negative_percentage_disables_other_gear_and_removal_restores_it`
- [ ] [GW-1198](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L83) `PercentageAttributeEquipmentTests.Removal_cascades_after_percentage_source_fails_and_external_support_recovers_it`
- [ ] [GW-1199](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L175) `PercentageAttributeEquipmentTests.Signed_mutual_dependency_remains_an_unresolved_repeated_evaluation_boundary`
- [ ] [GW-1200](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L132) `PercentageAttributeEquipmentTests.Whole_active_set_callback_recalculates_after_each_deactivation`
- [ ] [GW-1201](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PercentageAttributeEquipmentTests.cs#L43) `PercentageAttributeEquipmentTests.Whole_base_and_all_active_flats_share_typed_and_all_increases`

### ItemRarityDropsTests.cs · 8 cases

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1037](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L65) `ItemRarityDropsTests.A_monsters_rarity_raises_its_drops_item_level(rarity: Magic, itemLevel: 51)`
- [ ] [GW-1038](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L65) `ItemRarityDropsTests.A_monsters_rarity_raises_its_drops_item_level(rarity: Rare, itemLevel: 52)`
- [ ] [GW-1039](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L65) `ItemRarityDropsTests.A_monsters_rarity_raises_its_drops_item_level(rarity: Unique, itemLevel: 53)`
- [ ] [GW-1040](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L74) `ItemRarityDropsTests.A_uniques_weight_follows_its_disenchant_value`
- [ ] [GW-1041](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L95) `ItemRarityDropsTests.Armour_drops_far_more_often_than_jewellery`
- [ ] [GW-1042](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L52) `ItemRarityDropsTests.Armour_of_every_attribute_drops_alike`
- [ ] [GW-1043](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L37) `ItemRarityDropsTests.Bases_the_game_keeps_out_of_the_drop_pools_never_drop`
- [ ] [GW-1044](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRarityDropsTests.cs#L105) `ItemRarityDropsTests.Uniques_drop_on_their_own_base_and_rarity_scales_every_tier`

### LeechLimitPanelTests.cs:42 · 6 cases

Stopped at [LeechLimitPanelTests.cs:42](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L42) · `Missing data/tables/CharacterPanelStats.json`

- [ ] [GW-1068](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L39) `LeechLimitPanelTests.All_six_native_rows_receive_their_absolute_percent_and_prohibition_inputs(id: "MaxEnergyShieldLeechAmount", absolute: "maximum_energy_shield_leech_amount_per_leech", percent: "virtual_maximum_energy_shield_leech_amount_per_lee"···, prohibited: "cannot_leech_energy_shield", conversion: 0)`
- [ ] [GW-1069](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L39) `LeechLimitPanelTests.All_six_native_rows_receive_their_absolute_percent_and_prohibition_inputs(id: "MaxEnergyShieldLeechRecoveryRate", absolute: "maximum_total_recovery_per_minute_from_energy_shie"···, percent: "virtual_maximum_energy_shield_leech_rate_permyriad"···, prohibited: "cannot_leech_energy_shield", conversion: 6)`
- [ ] [GW-1070](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L39) `LeechLimitPanelTests.All_six_native_rows_receive_their_absolute_percent_and_prohibition_inputs(id: "MaxLifeLeechAmount", absolute: "maximum_life_leech_amount_per_leech", percent: "virtual_maximum_life_leech_amount_per_leech_permyr"···, prohibited: "cannot_leech_life", conversion: 0)`
- [ ] [GW-1071](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L39) `LeechLimitPanelTests.All_six_native_rows_receive_their_absolute_percent_and_prohibition_inputs(id: "MaxLifeLeechRecoveryRate", absolute: "maximum_total_recovery_per_minute_from_life_leech", percent: "virtual_maximum_life_leech_rate_permyriad_per_minu"···, prohibited: "cannot_leech_life", conversion: 6)`
- [ ] [GW-1072](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L39) `LeechLimitPanelTests.All_six_native_rows_receive_their_absolute_percent_and_prohibition_inputs(id: "MaxManaLeechAmount", absolute: "maximum_mana_leech_amount_per_leech", percent: "virtual_maximum_mana_leech_amount_per_leech_permyr"···, prohibited: "cannot_leech_mana", conversion: 0)`
- [ ] [GW-1073](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L39) `LeechLimitPanelTests.All_six_native_rows_receive_their_absolute_percent_and_prohibition_inputs(id: "MaxManaLeechRecoveryRate", absolute: "maximum_total_recovery_per_minute_from_mana_leech", percent: "virtual_maximum_mana_leech_rate_permyriad_per_minu"···, prohibited: "cannot_leech_mana", conversion: 6)`

### BenchCraftingTests.cs · 4 cases

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0384](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L105) `BenchCraftingTests.A_magic_ring_recrafts_and_replaces_its_crafted_life`
- [ ] [GW-0385](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L84) `BenchCraftingTests.An_ordinary_craft_replaces_the_existing_crafted_modifier_for_the_recipe_price_only`
- [ ] [GW-0386](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L30) `BenchCraftingTests.Every_active_recipe_applies_its_exact_change_only_to_allowed_item_classes`
- [ ] [GW-0387](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L130) `BenchCraftingTests.With_multimod_replace_only_swaps_the_conflicting_craft`

### DelveStashTests.cs · 4 cases

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0775](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveStashTests.cs#L14) `DelveStashTests.Empty_legacy_resonators_migrate_to_stackable_with_exact_unlinked_delve_sockets(family: "Upgrade", count: 1)`
- [ ] [GW-0776](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveStashTests.cs#L14) `DelveStashTests.Empty_legacy_resonators_migrate_to_stackable_with_exact_unlinked_delve_sockets(family: "Upgrade", count: 2)`
- [ ] [GW-0777](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveStashTests.cs#L14) `DelveStashTests.Empty_legacy_resonators_migrate_to_stackable_with_exact_unlinked_delve_sockets(family: "Upgrade", count: 3)`
- [ ] [GW-0778](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveStashTests.cs#L14) `DelveStashTests.Empty_legacy_resonators_migrate_to_stackable_with_exact_unlinked_delve_sockets(family: "Upgrade", count: 4)`

### RareAffixLimitTests.cs:14 · 3 cases

Stopped at [RareAffixLimitTests.cs:14](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RareAffixLimitTests.cs#L14) · `Missing data/tables/BaseItemTypes.json`

- [ ] [GW-1344](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RareAffixLimitTests.cs#L69) `RareAffixLimitTests.A_lowered_cap_is_respected`
- [ ] [GW-1345](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RareAffixLimitTests.cs#L49) `RareAffixLimitTests.A_raised_cap_allows_more_than_six_affixes_and_never_more_than_the_caps`
- [ ] [GW-1346](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RareAffixLimitTests.cs#L86) `RareAffixLimitTests.Jewels_use_their_own_default_caps`

### DelveHubTests.cs:13 · 2 cases

Stopped at [DelveHubTests.cs:13](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveHubTests.cs#L13) · `Missing data/object-types.json`

- [ ] [GW-0773](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveHubTests.cs#L11) `DelveHubTests.Wheel_and_light_types_are_present_in_the_exported_component_catalog(type: "Metadata/Effects/PermanentServerEffect")`
- [ ] [GW-0774](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveHubTests.cs#L11) `DelveHubTests.Wheel_and_light_types_are_present_in_the_exported_component_catalog(type: "Metadata/Terrain/Leagues/Delve/Objects/DelveLight")`

### BenchBalanceTests.cs · 2 cases

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0382](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchBalanceTests.cs#L36) `BenchBalanceTests.Ctrl_click_moves_an_item_onto_the_empty_bench_and_back_keeping_its_id`
- [ ] [GW-0383](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchBalanceTests.cs#L8) `BenchBalanceTests.Display_uses_the_current_personal_stash_balance_without_counting_inventory_twice`

### GemDropsTests.cs · 2 cases

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0986](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemDropsTests.cs#L39) `GemDropsTests.Gems_drop_unlevelled_and_are_part_of_the_item_drops`
- [ ] [GW-0987](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemDropsTests.cs#L26) `GemDropsTests.Item_quantity_scales_the_number_of_drops_both_ways`

### VendorRecipesTests.cs · 2 cases

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1587](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VendorRecipesTests.cs#L23) `VendorRecipesTests.Full_set_uses_lowest_item_level_and_accepts_two_handed_weapons(level: 59, reward: "Orb of Chance")`
- [ ] [GW-1588](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VendorRecipesTests.cs#L23) `VendorRecipesTests.Full_set_uses_lowest_item_level_and_accepts_two_handed_weapons(level: 60, reward: "Chaos Orb")`

### QuestRewardCatalog.cs:23 · 1 case

Stopped at [QuestRewardCatalog.cs:23](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/QuestRewardCatalog.cs#L23) · `Missing data/tables/QuestFlags.json`

- [ ] [GW-1389](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RuthlessGameplayTests.cs#L15) `RuthlessGameplayTests.Scarcity_parameters_change_real_drop_generation_and_zero_disables_it`

### ChargeBuffsTests.cs:10 · 1 case

Stopped at [ChargeBuffsTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeBuffsTests.cs#L10) · `Missing data/tables/BuffDefinitions.json`

- [ ] [GW-0463](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeBuffsTests.cs#L8) `ChargeBuffsTests.The_buff_rows_are_the_charge_rows_of_BuffDefinitions`

### ChargeBuffsTests.cs:28 · 1 case

Stopped at [ChargeBuffsTests.cs:28](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeBuffsTests.cs#L28) · `Missing data/tables/BuffDefinitions.json`

- [ ] [GW-0464](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeBuffsTests.cs#L26) `ChargeBuffsTests.The_special_buff_rows_are_the_converted_charge_rows_of_BuffDefinitions`

### EnergyShieldPanelStatsTests.cs:34 · 1 case

Stopped at [EnergyShieldPanelStatsTests.cs:34](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L34) · `Missing data/tables/CharacterPanelStats.json`

- [ ] [GW-0857](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L32) `EnergyShieldPanelStatsTests.Native_ESRegen_row_reads_the_published_regeneration_total`

### EssenceCraftingTests.cs:12 · 1 case

Stopped at [EssenceCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EssenceCraftingTests.cs#L12) · `Missing data/tables/Essences.json`

- [ ] [GW-0890](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EssenceCraftingTests.cs#L32) `EssenceCraftingTests.Every_essence_has_the_exact_guaranteed_affix_on_every_supported_class`

### FlaskModifierGatewayTests.cs:116 · 1 case

Stopped at [FlaskModifierGatewayTests.cs:116](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskModifierGatewayTests.cs#L116) · `Missing data/tables/BuffDefinitions.json`

- [ ] [GW-0257](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskModifierGatewayTests.cs#L114) `AscendancyGatewayIntegrationTests.Recovery_buff_constants_are_zero_based_native_BuffDefinitions_rows`

### FrenzyChargePanelCompositionTests.cs:134 · 1 case

Stopped at [FrenzyChargePanelCompositionTests.cs:134](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FrenzyChargePanelCompositionTests.cs#L134) · `Missing data/tables/CharacterPanelStats.json`

- [ ] [GW-0234](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FrenzyChargePanelCompositionTests.cs#L132) `AscendancyGatewayIntegrationTests.Native_Frenzy_speed_rows_read_the_composed_percentage_keys`

### GemRewardTests.cs:12 · 1 case

Stopped at [GemRewardTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemRewardTests.cs#L12) · `Missing data/tables/QuestRewardOffers.json`

- [ ] [GW-0990](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemRewardTests.cs#L16) `GemRewardTests.Every_acts_gem_reward_offer_is_available_for_the_class`

### IntelligenceEnergyShieldTests.cs:74 · 1 case

Stopped at [IntelligenceEnergyShieldTests.cs:74](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/IntelligenceEnergyShieldTests.cs#L74) · `Missing data/tables/ClientStrings.json`

- [ ] [GW-1028](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/IntelligenceEnergyShieldTests.cs#L71) `IntelligenceEnergyShieldTests.Intelligence_ES_native_nominal_description_declares_one_percent_per_ten_and_mana_per_two`

### MagebloodTests.cs:12 · 1 case

Stopped at [MagebloodTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MagebloodTests.cs#L12) · `Missing data/tables/Flasks.json`

- [ ] [GW-1094](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MagebloodTests.cs#L23) `MagebloodTests.Mageblood_is_recognised_by_its_unique_word_and_mod_flask_count`

### MonsterRarityBuffsTests.cs:11 · 1 case

Stopped at [MonsterRarityBuffsTests.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterRarityBuffsTests.cs#L11) · `Missing data/tables/BuffDefinitions.json`

- [ ] [GW-1131](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterRarityBuffsTests.cs#L9) `MonsterRarityBuffsTests.Magic_and_rare_monsters_have_the_champion_glow_rows_of_BuffDefinitions`

### UniqueCatalogTests.cs:12 · 1 case

Stopped at [UniqueCatalogTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/UniqueCatalogTests.cs#L12) · `Missing data/tables/Words.json`

- [ ] [GW-1553](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/UniqueCatalogTests.cs#L23) `UniqueCatalogTests.Mageblood_is_a_unique_heavy_belt_with_its_name_art_and_mods`

### WarcryCatalogTests.cs:10 · 1 case

Stopped at [WarcryCatalogTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WarcryCatalogTests.cs#L10) · `Missing data/tables/ActiveSkillType.json`

- [ ] [GW-1590](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WarcryCatalogTests.cs#L8) `WarcryCatalogTests.Actual_type_62_classifies_warcries_independently_of_spells_attacks_and_names`

### AtlasCatalogTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0342](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AtlasCatalogTests.cs#L10) `AtlasCatalogTests.Loads_the_normal_atlas_layouts_and_a_starting_default`

### AttackPanelStatsTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0348](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackPanelStatsTests.cs#L25) `AttackPanelStatsTests.Real_Burning_Arrow_uses_280_percent_effectiveness_and_full_skill_fire_conversion`

### AuraEquipmentRestoreTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0380](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AuraEquipmentRestoreTests.cs#L8) `AuraEquipmentRestoreTests.Fresh_connection_does_not_disable_aura_equipment_using_uninitialized_gem_attributes`

### BenchPaymentTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0388](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchPaymentTests.cs#L24) `BenchPaymentTests.Split_inventory_and_multiple_stash_tabs_pay_exactly_the_price_and_persist_the_craft`

### HarvestCraftingTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0992](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HarvestCraftingTests.cs#L27) `HarvestCraftingTests.Every_raw_row_loads_with_its_hash_and_supported_item_recipes_have_their_lifeforce_cost`

### HarvestPaymentTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-0993](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HarvestPaymentTests.cs#L31) `HarvestPaymentTests.Split_inventory_and_stash_lifeforce_pays_exactly_the_recipe_and_persists_the_item`

### MetacraftTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1100](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MetacraftTests.cs#L8) `MetacraftTests.Both_locks_prevent_removal_and_value_changes_and_fractures_survive_scour`

### NessaFullGemStockTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1135](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/NessaFullGemStockTests.cs#L8) `NessaFullGemStockTests.Full_stock_ignores_quest_filter_preserves_variants_and_paginates_every_colour`

### NessaMapStockTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1136](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/NessaMapStockTests.cs#L8) `NessaMapStockTests.Goods_contain_only_one_of_each_legacy_map_and_every_unique_identity`

### RuthlessEconomyTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1388](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RuthlessEconomyTests.cs#L13) `RuthlessEconomyTests.Ruthless_quest_rewards_exclude_normal_supports_movement_and_select_the_token_alternatives`

### SingleUseCooldownTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1431](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SingleUseCooldownTests.cs#L22) `SingleUseCooldownTests.Dash_retains_native_base_and_consumes_base_time_at_the_final_rate(recovery: 0, seconds: 2.5)`

### SkillAttackTimingTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1432](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillAttackTimingTests.cs#L11) `SkillAttackTimingTests.Extracted_inherent_speed_is_not_an_additive_player_increase(effect: "BurningArrow", expected: -30)`

### SocketColoursTests.cs · 1 case

Stopped at [BenchCraftingTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BenchCraftingTests.cs#L12) · `Missing data/tables/CraftingBenchOptions.json`

- [ ] [GW-1443](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketColoursTests.cs#L10) `SocketColoursTests.New_items_generate_two_linked_sockets_and_most_are_white`
