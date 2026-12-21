# MOD-2 · Weapon and character modifiers

[Open MOD-2 in the tracker](https://ehco.github.io/LocalExile2/#MOD-2) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22MOD-2%22)

**65 cases across 41 methods.** Check the requested native rows and stat locality. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Check Mods and Stats for each native row. Compare its ID, stat order, IsLocal flags and generation type. Look up fixed row numbers against the matching version.
2. For the 29 cases at ItemWeaponStatsTests.cs line 17, verify one modifier supplies every requested local stat. For pools and panels verify global attributes reach the correct recipient.
3. Separate base weapon timing and range from local damage and global multipliers. Test the equipped source alongside an inactive or removed source.

**Where to look**

[ModCatalog.cs:115](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ModCatalog.cs#L115) · [ItemWeaponStatsTests.cs:17](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L17) · [SupportedSpellPanelTests.cs:290](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L290)

## Verification

Verify the selected native row, then the resulting range, resource total, supported spell or aura. Run the neighboring local and global cases.

After [setup](README.md#reproduce-the-run), start with `GW-1035`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.ItemModStatsTests.Global_stats_of_equipped_items_are_summed_by_client_key'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### ItemWeaponStatsTests.cs:17 · 29 cases

Stopped at [ItemWeaponStatsTests.cs:17](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L17) · `No matching entry`

- [ ] [GW-1047](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L72) `ItemWeaponStatsTests.Each_local_damage_type_keeps_its_range_and_elemental_increases_exclude_chaos`
- [ ] [GW-1048](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L112) `ItemWeaponStatsTests.Every_native_mod_section_contributes_to_the_same_local_item_value`
- [ ] [GW-1049](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L47) `ItemWeaponStatsTests.Fractional_local_physical_damage_rounds_halfway_up_instead_of_to_even`
- [ ] [GW-1051](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L148) `ItemWeaponStatsTests.Large_completed_values_saturate_and_reduced_ranges_do_not_wrap_or_invert`
- [ ] [GW-1052](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L127) `ItemWeaponStatsTests.Local_attack_speed_changes_only_the_item_duration_with_existing_integer_ms_rounding(speed: -100, expected: 66700)`
- [ ] [GW-1053](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L127) `ItemWeaponStatsTests.Local_attack_speed_changes_only_the_item_duration_with_existing_integer_ms_rounding(speed: -50, expected: 1334)`
- [ ] [GW-1054](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L127) `ItemWeaponStatsTests.Local_attack_speed_changes_only_the_item_duration_with_existing_integer_ms_rounding(speed: 0, expected: 667)`
- [ ] [GW-1055](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L127) `ItemWeaponStatsTests.Local_attack_speed_changes_only_the_item_duration_with_existing_integer_ms_rounding(speed: 100, expected: 334)`
- [ ] [GW-1056](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L127) `ItemWeaponStatsTests.Local_attack_speed_changes_only_the_item_duration_with_existing_integer_ms_rounding(speed: 20, expected: 556)`
- [ ] [GW-1057](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L127) `ItemWeaponStatsTests.Local_attack_speed_changes_only_the_item_duration_with_existing_integer_ms_rounding(speed: 2147483647, expected: 1)`
- [ ] [GW-1058](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L54) `ItemWeaponStatsTests.Local_quality_adds_actual_quality_while_a_maximum_quality_cap_does_not`
- [ ] [GW-1060](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L35) `ItemWeaponStatsTests.Physical_flat_increase_and_quality_multiply_before_one_half_up_item_round`
- [ ] [GW-1061](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L63) `ItemWeaponStatsTests.Quality_prohibition_removes_all_physical_quality_but_keeps_local_increases(unidentified: False)`
- [ ] [GW-1062](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L63) `ItemWeaponStatsTests.Quality_prohibition_removes_all_physical_quality_but_keeps_local_increases(unidentified: True)`
- [ ] [GW-1063](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L135) `ItemWeaponStatsTests.Signed_local_sources_cancel_before_saturation_and_completed_ranges_stay_nonnegative`
- [ ] [GW-1594](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L172) `WeaponLocalGatewayTests.Actual_granted_attack_replaces_every_range_with_the_final_Brutality_packet(effect: "BurningArrow", type: "Metadata/Items/Weapons/TwoHandWeapons/Bows/Bow1", zeroHit: True)`
- [ ] [GW-1595](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L172) `WeaponLocalGatewayTests.Actual_granted_attack_replaces_every_range_with_the_final_Brutality_packet(effect: "Cyclone", type: "Metadata/Items/Weapons/OneHandWeapons/OneHandSword"···, zeroHit: False)`
- [ ] [GW-1596](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L104) `WeaponLocalGatewayTests.Actual_ordinary_ranged_capture_uses_projectile_increases_for_local_and_added_ranges(type: "Metadata/Items/Weapons/OneHandWeapons/Wands/Wand1", maximumPhysical: 18.75)`
- [ ] [GW-1597](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L104) `WeaponLocalGatewayTests.Actual_ordinary_ranged_capture_uses_projectile_increases_for_local_and_added_ranges(type: "Metadata/Items/Weapons/TwoHandWeapons/Bows/Bow1", maximumPhysical: 23.75)`
- [ ] [GW-1598](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L131) `WeaponLocalGatewayTests.Actual_socketed_attack_skills_consume_typed_weapon_damage_and_spells_stay_independent(effect: "BurningArrow", type: "Metadata/Items/Weapons/TwoHandWeapons/Bows/Bow1", attack: True)`
- [ ] [GW-1599](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L131) `WeaponLocalGatewayTests.Actual_socketed_attack_skills_consume_typed_weapon_damage_and_spells_stay_independent(effect: "Cyclone", type: "Metadata/Items/Weapons/OneHandWeapons/OneHandSword"···, attack: True)`
- [ ] [GW-1600](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L131) `WeaponLocalGatewayTests.Actual_socketed_attack_skills_consume_typed_weapon_damage_and_spells_stay_independent(effect: "Fireball", type: "Metadata/Items/Weapons/OneHandWeapons/Wands/Wand1", attack: False)`
- [ ] [GW-1602](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L222) `WeaponLocalGatewayTests.Dual_wield_hands_keep_independent_local_durations_and_the_same_character_speed_factor`
- [ ] [GW-1603](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L257) `WeaponLocalGatewayTests.Inactive_set_local_sources_stay_absent_until_swapped_in_and_clear_when_removed(row: 14, stat: "virtual_total_main_hand_chance_to_bleed_on_hit_%")`
- [ ] [GW-1604](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L257) `WeaponLocalGatewayTests.Inactive_set_local_sources_stay_absent_until_swapped_in_and_clear_when_removed(row: 15, stat: "virtual_total_off_hand_chance_to_bleed_on_hit_%")`
- [ ] [GW-1605](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L156) `WeaponLocalGatewayTests.Local_no_physical_weapon_does_not_suppress_character_added_physical_damage`
- [ ] [GW-1607](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L85) `WeaponLocalGatewayTests.Ordinary_wand_and_bow_release_freeze_local_typed_damage_before_later_item_changes(type: "Metadata/Items/Weapons/OneHandWeapons/Wands/Wand1")`
- [ ] [GW-1608](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L85) `WeaponLocalGatewayTests.Ordinary_wand_and_bow_release_freeze_local_typed_damage_before_later_item_changes(type: "Metadata/Items/Weapons/TwoHandWeapons/Bows/Bow1")`
- [ ] [GW-1609](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L51) `WeaponLocalGatewayTests.Real_equipped_weapon_packet_reaches_ordinary_attacks_with_the_actual_attack_modifier_scope`

### SupportedSpellPanelTests.cs:290 · 15 cases

Stopped at [SupportedSpellPanelTests.cs:290](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L290) · `No matching entry`

- [ ] [GW-1486](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L180) `SupportedSpellPanelTests.Brutality_clears_every_spell_hit_bound_and_average_when_Fireball_has_no_physical_damage`
- [ ] [GW-1487](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L109) `SupportedSpellPanelTests.Historical_support_range_and_average_controls_remain_exact_when_critical_strikes_are_disabled(combined: False, perUse: 1599, dps: 2131, fireMin: 12, fireMax: 19, coldMin: 0, coldMax: 0)`
- [ ] [GW-1488](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L109) `SupportedSpellPanelTests.Historical_support_range_and_average_controls_remain_exact_when_critical_strikes_are_disabled(combined: True, perUse: 75979, dps: 101305, fireMin: 11, fireMax: 18, coldMin: 595, coldMax: 893)`
- [ ] [GW-1489](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L227) `SupportedSpellPanelTests.Hitless_Righteous_Fire_keeps_weapon_damage_and_added_support_damage_out_of_spell_hit_rows`
- [ ] [GW-1490](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L30) `SupportedSpellPanelTests.Item_supports_ignore_links_but_duplicate_physical_and_item_supports_do_not_stack`
- [ ] [GW-1491](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L11) `SupportedSpellPanelTests.Item_supports_publish_native_records_and_change_the_same_hit_used_by_the_panel`
- [ ] [GW-1492](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L85) `SupportedSpellPanelTests.Local_level_and_quality_apply_to_actual_gems_and_not_virtual_item_supports`
- [ ] [GW-1493](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L160) `SupportedSpellPanelTests.Multiple_real_supports_compose_in_the_final_spell_rows_and_leave_absent_types_explicitly_zero`
- [ ] [GW-1494](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L138) `SupportedSpellPanelTests.Real_linked_supports_publish_the_same_spell_hit_ranges_as_combat(support: "SupportGemAddedColdDamage", level: 20, change: "cold")`
- [ ] [GW-1495](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L138) `SupportedSpellPanelTests.Real_linked_supports_publish_the_same_spell_hit_ranges_as_combat(support: "SupportGemAdditionalLevel", level: 3, change: "level")`
- [ ] [GW-1496](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L138) `SupportedSpellPanelTests.Real_linked_supports_publish_the_same_spell_hit_ranges_as_combat(support: "SupportGemControlledDestruction", level: 20, change: "more")`
- [ ] [GW-1497](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L138) `SupportedSpellPanelTests.Real_linked_supports_publish_the_same_spell_hit_ranges_as_combat(support: "SupportGemLesserMultipleProjectiles", level: 20, change: "less")`
- [ ] [GW-1498](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L51) `SupportedSpellPanelTests.Screenshot_support_mods_are_filtered_by_skill_compatibility_and_use_the_rolled_level`
- [ ] [GW-1499](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L73) `SupportedSpellPanelTests.Socketed_attack_more_damage_mod_has_a_native_support_record_and_applies_once_to_combat`
- [ ] [GW-1500](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SupportedSpellPanelTests.cs#L196) `SupportedSpellPanelTests.Unlinking_and_removing_the_real_support_restore_the_original_spell_without_stale_damage_types`

### LifeManaPoolSourceTests.cs:127 · 8 cases

Stopped at [LifeManaPoolSourceTests.cs:127](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L127) · `Null reference`

- [ ] [GW-1086](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 13591, id: "LifePerDexterityUnique__1", key: 4995, coefficient: 1, life: 168, mana: 110)`
- [ ] [GW-1087](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 13772, id: "MaximumLifePer10DexterityUnique__1", key: 5473, coefficient: 2, life: 167, mana: 110)`
- [ ] [GW-1088](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 14152, id: "LifePerLevelUnique__1", key: 369, coefficient: 2, life: 185, mana: 110)`
- [ ] [GW-1089](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 14153, id: "ManaPerLevelUnique__1", key: 370, coefficient: 2, life: 165, mana: 130)`
- [ ] [GW-1090](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 16634, id: "IncreasedLifePerIntelligenceUnique__1", key: 7963, coefficient: 1, life: 181, mana: 110)`
- [ ] [GW-1091](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 21199, id: "LifePer10IntelligenceUnique__1", key: 9749, coefficient: 2, life: 171, mana: 110)`
- [ ] [GW-1092](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 39378, id: "MutatedUniqueRing26ManaPerLevel", key: 370, coefficient: 2, life: 165, mana: 130)`
- [ ] [GW-1093](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LifeManaPoolSourceTests.cs#L121) `LifeManaPoolSourceTests.Exact_native_item_rows_feed_real_pool_bonus_consumers(row: 39622, id: "DivergentMaximumLifePer10DexterityUnique__1", key: 5473, coefficient: 2, life: 167, mana: 110)`

### OwnAuraGatewayTests.cs:39 · 8 cases

Stopped at [OwnAuraGatewayTests.cs:39](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OwnAuraGatewayTests.cs#L39) · `No matching entry`

- [ ] [GW-1147](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectileFrameworkRouteTests.cs#L11) `OwnAuraGatewayTests.A_projectile_without_catalog_metadata_is_refused_before_costs_or_area_damage`
- [ ] [GW-1148](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectileSkillPresentationTests.cs#L27) `OwnAuraGatewayTests.Captured_KB_bursts_use_secondary_art_and_the_equipped_variation(effect: "KineticBlast", variation: 0, ao: "Metadata/Effects/Spells/cluster_burst/mini.ao")`
- [ ] [GW-1149](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OwnAuraGatewayTests.cs#L143) `OwnAuraGatewayTests.Duplicate_curse_admission_uses_the_requested_gems_accepted_supports(route: "ground")`
- [ ] [GW-1150](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectileSkillPanelTests.cs#L6) `OwnAuraGatewayTests.Metadata_free_projectile_parameters_preserve_the_skill_return_prohibition`
- [ ] [GW-1151](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectilePanelTests.cs#L28) `OwnAuraGatewayTests.Projectile_panel_publishes_final_GMP_quantity_without_feeding_it_back_into_release(effect: "Fireball")`
- [ ] [GW-1152](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectileParameterPanelTests.cs#L7) `OwnAuraGatewayTests.Projectile_parameters_project_split_conversion_and_prohibition_from_the_release_profile(conversion: False, cannotSplit: False, primary: 5, split: 2)`
- [ ] [GW-1153](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OwnAuraProjectileRetirementTests.cs#L7) `OwnAuraGatewayTests.Reconciliation_cannot_restore_remembered_auras_on_a_retired_projectile_owner`
- [ ] [GW-1154](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OwnAuraLifecycleTests.cs#L11) `OwnAuraGatewayTests.Remembered_duplicate_aura_skips_only_the_gem_with_unmet_instance_requirements`

### MergedDefenceCompositionTests.cs:57 · 2 cases

Stopped at [MergedDefenceCompositionTests.cs:57](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MergedDefenceCompositionTests.cs#L57) · `No matching entry`

- [ ] [GW-1098](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MergedDefenceCompositionTests.cs#L54) `MergedDefenceCompositionTests.Callback_qualification_keeps_hidden_attribute_exemptions_and_level_gate(stat: "local_no_attribute_requirements")`
- [ ] [GW-1099](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MergedDefenceCompositionTests.cs#L54) `MergedDefenceCompositionTests.Callback_qualification_keeps_hidden_attribute_exemptions_and_level_gate(stat: "local_unique_tabula_rasa_no_requirement_or_energy_"···)`

### ItemModStatsTests.cs:18 · 1 case

Stopped at [ItemModStatsTests.cs:18](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemModStatsTests.cs#L18) · `Null reference`

- [ ] [GW-1035](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemModStatsTests.cs#L21) `ItemModStatsTests.Global_stats_of_equipped_items_are_summed_by_client_key`

### ItemWeaponStatsTests.cs:105 · 1 case

Stopped at [ItemWeaponStatsTests.cs:105](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L105) · `No matching entry`

- [ ] [GW-1050](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L103) `ItemWeaponStatsTests.Global_physical_and_attack_modifiers_are_left_for_the_character_pipeline`

### ItemWeaponStatsTests.cs:93 · 1 case

Stopped at [ItemWeaponStatsTests.cs:93](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L93) · `Expected a typed value, got null`

- [ ] [GW-1046](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L91) `ItemWeaponStatsTests.Complete_native_elemental_enchant_removes_weapon_physical_without_removing_its_elements`
