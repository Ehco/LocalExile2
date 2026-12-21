# ITEM-5 · Other item creation callers

[Open ITEM-5 in the tracker](https://ehco.github.io/LocalExile2/#ITEM-5) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22ITEM-5%22)

**39 cases across 32 methods.** Check the first unresolved item in each integration test. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Choose a single test file. Identify the base, gem, flask or jewel passed into Create at the linked caller. Confirm the exact identifier exists in the correct catalog.
2. Check required item components, active requirements, links and weapon set where relevant. Follow the first remaining failure into its own consumer.
3. For inventory persistence use a disposable test save. For combat or skill tests compare inputs before and after the active item changes.

**Where to look**

[ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · [ItemCatalog.cs:482](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L482)

## Verification

Run the named method including all argument rows and its neighboring class. Show that the equipped, removed or restored state satisfies the original assertions.

After [setup](README.md#reproduce-the-run), start with `GW-0001`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.ActorScaleGatewayTests.Real_passive_item_and_cosmetics_add_then_remove_without_feedback_or_precedence_changes'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### SocketedGemBonusesTests.cs · 6 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1444](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L15) `SocketedGemBonusesTests.Local_bonuses_follow_the_native_gem_family_and_active_support_scope(id: "SkillGemFireball", stat: "local_socketed_cold_gem_level_+", expectedLevel: 0, expectedQuality: 0)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L18)
- [ ] [GW-1445](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L15) `SocketedGemBonusesTests.Local_bonuses_follow_the_native_gem_family_and_active_support_scope(id: "SkillGemFireball", stat: "local_socketed_fire_gem_level_+", expectedLevel: 3, expectedQuality: 0)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L18)
- [ ] [GW-1446](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L15) `SocketedGemBonusesTests.Local_bonuses_follow_the_native_gem_family_and_active_support_scope(id: "SkillGemFireball", stat: "local_socketed_fire_gem_quality_+", expectedLevel: 0, expectedQuality: 3)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L18)
- [ ] [GW-1447](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L15) `SocketedGemBonusesTests.Local_bonuses_follow_the_native_gem_family_and_active_support_scope(id: "SkillGemFireball", stat: "local_socketed_support_gem_level_+", expectedLevel: 0, expectedQuality: 0)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L18)
- [ ] [GW-1448](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L15) `SocketedGemBonusesTests.Local_bonuses_follow_the_native_gem_family_and_active_support_scope(id: "SupportGemAdditionalLevel", stat: "local_socketed_active_skill_gem_quality_+", expectedLevel: 0, expectedQuality: 0)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L18)
- [ ] [GW-1449](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L15) `SocketedGemBonusesTests.Local_bonuses_follow_the_native_gem_family_and_active_support_scope(id: "SupportGemAdditionalLevel", stat: "local_socketed_support_gem_level_+", expectedLevel: 3, expectedQuality: 0)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SocketedGemBonusesTests.cs#L18)

### WeaponLocalGatewayTests.cs · 6 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1592](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L382) `WeaponLocalGatewayTests.Active_shield_base_block_cannot_be_replaced_by_the_larger_inactive_shield` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L32)
- [ ] [GW-1593](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L418) `WeaponLocalGatewayTests.Actual_Faster_Attacks_timing_cannot_gain_a_dual_wield_factor_from_the_inactive_set` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L32)
- [ ] [GW-1601](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L296) `WeaponLocalGatewayTests.An_inactive_dual_pair_grants_neither_inherent_speed_nor_block_to_the_active_single_wand` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L32)
- [ ] [GW-1606](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L202) `WeaponLocalGatewayTests.Local_speed_is_applied_once_to_the_item_duration_and_stays_out_of_character_speed` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L32)
- [ ] [GW-1610](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L403) `WeaponLocalGatewayTests.Requirement_disabled_active_shield_supplies_no_base_block` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L32)
- [ ] [GW-1612](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L238) `WeaponLocalGatewayTests.Socketed_attack_timing_inherits_local_speed_once_without_rescaling_skill_increases` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L32)

### PassiveJewelTests.cs · 5 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1161](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L844) `PassiveJewelTests.A_cluster_jewel_is_refused_by_a_passive_socket` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L852)
- [ ] [GW-1167](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L51) `PassiveJewelTests.A_jewel_in_an_allocated_socket_adds_its_global_mods` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L60)
- [ ] [GW-1179](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L44) `PassiveJewelTests.Cluster_jewels_are_not_normal_jewels` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L46)
- [ ] [GW-1180](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L219) `PassiveJewelTests.Cluster_jewels_fit_a_socket_by_size` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L221)
- [ ] [GW-1184](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L816) `PassiveJewelTests.Placing_a_jewel_in_an_allocated_socket_moves_it_to_the_passive_pane` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L824)

### Issue75MainMergeTests.cs · 4 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1029](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75MainMergeTests.cs#L14) `Issue75MainMergeTests.Gambler_critical_kill_leeches_direct_damage_and_awards_one_soul_with_output_held(spell: False)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulGatewayTests.cs#L38)
- [ ] [GW-1030](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75MainMergeTests.cs#L14) `Issue75MainMergeTests.Gambler_critical_kill_leeches_direct_damage_and_awards_one_soul_with_output_held(spell: True)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulGatewayTests.cs#L38)
- [ ] [GW-1031](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75MainMergeTests.cs#L57) `Issue75MainMergeTests.Mode_catalog_equipment_preserves_saved_base_roll_and_fractional_Ward_conversion(ruthless: False)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75MainMergeTests.cs#L68)
- [ ] [GW-1032](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75MainMergeTests.cs#L57) `Issue75MainMergeTests.Mode_catalog_equipment_preserves_saved_base_roll_and_fractional_Ward_conversion(ruthless: True)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75MainMergeTests.cs#L68)

### ActorScaleGatewayTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-0001](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ActorScaleGatewayTests.cs#L47) `ActorScaleGatewayTests.Real_passive_item_and_cosmetics_add_then_remove_without_feedback_or_precedence_changes` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ActorScaleGatewayTests.cs#L43)

### ArcaneMightTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-0123](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L89) `ArcaneMightTests.Real_item_mods_and_mastery_keep_their_own_grant_contracts` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L92)

### AttackBaseCriticalGatewayTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-0347](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackBaseCriticalGatewayTests.cs#L29) `AttackBaseCriticalGatewayTests.Actual_pools_apply_grants_and_raw_increases_then_clear_them(armed: True, chance: 800)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackBaseCriticalGatewayTests.cs#L18)

### AttributeGatewayTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-0349](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttributeGatewayTests.cs#L53) `AttributeGatewayTests.Complete_class_passive_and_equipment_bucket_drives_every_attribute_bonus_once` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttributeGatewayTests.cs#L20)

### FlaskGroundsTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-0930](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskGroundsTests.cs#L22) `FlaskGroundsTests.The_flasks_implicits_make_their_grounds_with_the_tables_radii` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskGroundsTests.cs#L17)

### GameDataTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-0983](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L313) `GameDataTests.The_default_socket_capacity_still_matches_the_game` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L316)

### GameModeMergeIntegrationTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-0985](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameModeMergeIntegrationTests.cs#L35) `GameModeMergeIntegrationTests.Projectile_kill_commits_mode_rewards_once_while_output_is_held(ruthless: False)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameModeMergeIntegrationTests.cs#L39)

### InherentAttributeBonusTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1004](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L269) `InherentAttributeBonusTests.Duplicate_real_Life_flags_sum_but_suppress_the_inherent_grant_only_once` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L273)

### ItemModsTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1036](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemModsTests.cs#L17) `ItemModsTests.A_new_driftwood_wand_has_its_spell_damage_implicit` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemModsTests.cs#L19)

### LeechLimitPanelTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1074](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L93) `LeechLimitPanelTests.Equipped_native_mods_and_removal_flow_through_the_full_source_pipeline` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L97)

### RageGatewayTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1343](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RageGatewayTests.cs#L26) `RageGatewayTests.Actual_default_attack_panel_keeps_fixed_hundred_chaos_at_integer_Rage_boundaries(held: 15)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RageGatewayTests.cs#L71)

### SkillCosmeticBindingTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1433](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillCosmeticBindingTests.cs#L76) `SkillCosmeticBindingTests.Replacement_retires_A_key_even_after_clearing_its_MTX(clear: False)` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillCosmeticBindingTests.cs#L47)

### StashTabLoadingTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1484](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/StashTabLoadingTests.cs#L35) `StashTabLoadingTests.Only_currency_and_grid_tabs_with_shop_currency_load_on_area_entry` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/StashTabLoadingTests.cs#L27)

### VaalSoulCompositionTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1569](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulCompositionTests.cs#L23) `VaalSoulCompositionTests.Override_removal_restores_cost_and_gain_without_refilling_the_budget` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulGatewayTests.cs#L38)

### VaalSoulGatewayTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1571](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulGatewayTests.cs#L170) `VaalSoulGatewayTests.A_stale_death_notification_cannot_collect_souls_without_a_lethal_mutation` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulGatewayTests.cs#L38)

### VaalSoulMainCompositionTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1570](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulMainCompositionTests.cs#L33) `VaalSoulCompositionTests.Raw_attribute_replacements_preserve_mana_support_payment_and_Vaal_budget_publication` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulGatewayTests.cs#L38)

### VaalUnsupportedAdmissionTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1572](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalUnsupportedAdmissionTests.cs#L10) `VaalSoulGatewayTests.Vaal_preflight_does_not_disable_the_same_gems_ordinary_partner(cost: "full")` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSoulGatewayTests.cs#L38)

### WeaponRestrictionIgniteAimTests.cs · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · `Null reference while creating the item`

- [ ] [GW-1615](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponRestrictionIgniteAimTests.cs#L44) `WeaponRestrictionIgniteAimTests.An_inactive_bow_leaves_the_model_and_greys_out_bow_skills_until_it_qualifies` · [caller](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponRestrictionIgniteAimTests.cs#L47)
