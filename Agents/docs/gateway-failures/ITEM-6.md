# ITEM-6 · Base lookups, flags and components

[Open ITEM-6 in the tracker](https://ehco.github.io/LocalExile2/#ITEM-6) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22ITEM-6%22)

**73 cases across 56 methods.** Check the item record before downstream queries. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Use the exact base in the linked test. Check name, metadata ID and hash resolution alongside item-types components. A missing base also breaks calls to Defences, Requirements and roll pools.
2. For crafting, compare Supported, Unmodifiable and operation-specific flags on the real target. For equipment, check ArmourTypes, ShieldTypes, WeaponTypes and ComponentAttributeRequirements.
3. For wand timing confirm animation-contacts.json after resolving the wand. For cluster jewels check the hash-to-base mapping before socket behavior.

**Where to look**

[ItemCatalog.cs:281](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L281) · [ItemCatalog.cs:451](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L451) · [ItemRolls.cs:29](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemRolls.cs#L29)

## Verification

Run positive and negative base lookups. Demonstrate the intended refusal, equipment value, tag set or native release timing survives a fresh process.

After [setup](README.md#reproduce-the-run), start with `GW-0020`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AlchemyTests.An_unmodifiable_normal_base_is_refused'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### ItemCatalog.cs:281 · 26 cases

Stopped at [ItemCatalog.cs:281](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L281) · `Null reference`

- [ ] [GW-0390](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L257) `BodySlotDefenceTests.Backpack_body_and_its_body_ES_modifier_do_not_change_other_equipment`
- [ ] [GW-0391](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L81) `BodySlotDefenceTests.Body_shield_and_aura_sources_keep_their_own_increases_and_exclusions(excludeShield: False, es: 811)`
- [ ] [GW-0392](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L81) `BodySlotDefenceTests.Body_shield_and_aura_sources_keep_their_own_increases_and_exclusions(excludeShield: True, es: 558)`
- [ ] [GW-0393](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L220) `BodySlotDefenceTests.ES_to_life_uses_local_body_ES_before_body_scaling_or_armour_doubling(full: False, doubled: False, life: 59)`
- [ ] [GW-0394](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L220) `BodySlotDefenceTests.ES_to_life_uses_local_body_ES_before_body_scaling_or_armour_doubling(full: False, doubled: True, life: 59)`
- [ ] [GW-0395](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L220) `BodySlotDefenceTests.ES_to_life_uses_local_body_ES_before_body_scaling_or_armour_doubling(full: True, doubled: False, life: 121)`
- [ ] [GW-0396](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L220) `BodySlotDefenceTests.ES_to_life_uses_local_body_ES_before_body_scaling_or_armour_doubling(full: True, doubled: True, life: 121)`
- [ ] [GW-0397](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L204) `BodySlotDefenceTests.Local_body_ES_prohibitions_remain_zero_before_body_scaling(prohibition: "local_no_energy_shield")`
- [ ] [GW-0398](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L204) `BodySlotDefenceTests.Local_body_ES_prohibitions_remain_zero_before_body_scaling(prohibition: "local_unique_tabula_rasa_no_requirement_or_energy_"···)`
- [ ] [GW-0399](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L126) `BodySlotDefenceTests.Native_no_body_armour_removes_body_AR_but_keeps_ordinary_body_evasion_and_ES`
- [ ] [GW-0400](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L273) `BodySlotDefenceTests.Removing_body_clears_its_scaled_pool_and_published_values_without_losing_other_sources`
- [ ] [GW-0401](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L238) `BodySlotDefenceTests.Requirement_disabled_body_supplies_no_scaled_or_doubled_defence`
- [ ] [GW-0403](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BodySlotDefenceTests.cs#L110) `BodySlotDefenceTests.The_native_Unbreakable_passive_doubles_only_body_armour`
- [ ] [GW-1387](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ResurrectionSuppressionTests.cs#L97) `ResurrectionSuppressionTests.Checkpoint_resurrection_publishes_restored_full_ES_after_aura_death_stats_even_if_tick_cached_the_same_chance`
- [ ] [GW-1419](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L274) `ShieldDefenceStatsTests.Backpack_shields_and_backpack_shield_increases_do_not_contribute`
- [ ] [GW-1420](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L242) `ShieldDefenceStatsTests.ES_to_life_uses_local_shield_ES_before_shield_and_global_increases(full: False, percent: 50, life: 50)`
- [ ] [GW-1421](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L242) `ShieldDefenceStatsTests.ES_to_life_uses_local_shield_ES_before_shield_and_global_increases(full: True, percent: 0, life: 100)`
- [ ] [GW-1422](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L161) `ShieldDefenceStatsTests.Local_quality_and_mods_finish_before_shield_and_global_increases`
- [ ] [GW-1423](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L56) `ShieldDefenceStatsTests.Native_shield_armour_stat_increases_all_three_shield_defences_only`
- [ ] [GW-1424](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L225) `ShieldDefenceStatsTests.Necromantic_Aegis_removes_player_shield_defences_without_removing_other_items`
- [ ] [GW-1425](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L259) `ShieldDefenceStatsTests.Only_the_active_shield_receives_the_shield_increase_after_weapon_swap`
- [ ] [GW-1426](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L330) `ShieldDefenceStatsTests.Removing_the_shield_clears_its_scaled_pool_and_published_panel_values`
- [ ] [GW-1427](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L289) `ShieldDefenceStatsTests.Requirement_disabled_shields_add_neither_local_defences_nor_their_global_shield_increase`
- [ ] [GW-1428](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L71) `ShieldDefenceStatsTests.Shield_and_global_increases_add_instead_of_multiplying`
- [ ] [GW-1429](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L86) `ShieldDefenceStatsTests.The_real_Shield_Defences_passive_applies_to_all_three_ratings`
- [ ] [GW-1430](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ShieldDefenceStatsTests.cs#L101) `ShieldDefenceStatsTests.The_real_shield_ES_passive_affects_only_shield_ES`

### OrdinaryWandAttackTests.cs:68 · 5 cases

Stopped at [OrdinaryWandAttackTests.cs:68](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L68) · `Expected a typed value, got null`

- [ ] [GW-1141](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L228) `OrdinaryWandAttackTests.A_default_wand_attack_cancelled_before_its_native_release_creates_no_projectile(cancellation: "death")`
- [ ] [GW-1142](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L228) `OrdinaryWandAttackTests.A_default_wand_attack_cancelled_before_its_native_release_creates_no_projectile(cancellation: "move")`
- [ ] [GW-1143](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L228) `OrdinaryWandAttackTests.A_default_wand_attack_cancelled_before_its_native_release_creates_no_projectile(cancellation: "transfer")`
- [ ] [GW-1144](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L106) `OrdinaryWandAttackTests.Ground_default_wand_use_stays_in_place_and_damages_only_after_projectile_contact`
- [ ] [GW-1145](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L176) `OrdinaryWandAttackTests.Object_default_wand_use_aims_at_the_target_but_hits_the_first_actual_collision`

### DefaultWandReleaseTimingTests.cs:16 · 4 cases

Stopped at [DefaultWandReleaseTimingTests.cs:16](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefaultWandReleaseTimingTests.cs#L16) · `Expected a typed value, got null`

- [ ] [GW-0697](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefaultWandReleaseTimingTests.cs#L10) `DefaultWandReleaseTimingTests.Ordinary_wand_release_uses_the_selected_native_contact_even_for_fast_attacks(sequence: 4097, contactMs: 366)`
- [ ] [GW-0698](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefaultWandReleaseTimingTests.cs#L10) `DefaultWandReleaseTimingTests.Ordinary_wand_release_uses_the_selected_native_contact_even_for_fast_attacks(sequence: 4098, contactMs: 233)`
- [ ] [GW-0699](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefaultWandReleaseTimingTests.cs#L10) `DefaultWandReleaseTimingTests.Ordinary_wand_release_uses_the_selected_native_contact_even_for_fast_attacks(sequence: 4106, contactMs: 300)`
- [ ] [GW-0700](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefaultWandReleaseTimingTests.cs#L10) `DefaultWandReleaseTimingTests.Ordinary_wand_release_uses_the_selected_native_contact_even_for_fast_attacks(sequence: 4112, contactMs: 200)`

### DefenceBaseRollTests.cs:172 · 4 cases

Stopped at [DefenceBaseRollTests.cs:172](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L172) · `Null reference`

- [ ] [GW-0734](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L169) `DefenceBaseRollTests.Explicit_rolls_do_not_draw_an_unwanted_new_base_roll(roll: 0)`
- [ ] [GW-0735](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L169) `DefenceBaseRollTests.Explicit_rolls_do_not_draw_an_unwanted_new_base_roll(roll: 16)`
- [ ] [GW-0736](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L169) `DefenceBaseRollTests.Explicit_rolls_do_not_draw_an_unwanted_new_base_roll(roll: 31)`
- [ ] [GW-0737](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L169) `DefenceBaseRollTests.Explicit_rolls_do_not_draw_an_unwanted_new_base_roll(roll: 32)`

### MirrorTests.cs:74 · 3 cases

Stopped at [MirrorTests.cs:74](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L74) · `Null reference`

- [ ] [GW-1116](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L71) `MirrorTests.Non_equipment_is_refused(id: "Metadata/Items/Flasks/FlaskUtility1")`
- [ ] [GW-1117](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L71) `MirrorTests.Non_equipment_is_refused(id: "Metadata/Items/Jewels/JewelStr")`
- [ ] [GW-1118](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L71) `MirrorTests.Non_equipment_is_refused(id: "Metadata/Items/Maps/MapTier1_1")`

### ItemRolls.cs:29 · 2 cases

Stopped at [ItemRolls.cs:29](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemRolls.cs#L29) · `Null reference`

- [ ] [GW-1532](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TransmutationDataTests.cs#L74) `TransmutationDataTests.Level_one_flask_pool_agrees_with_coe_and_can_only_roll_a_prefix`
- [ ] [GW-1533](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TransmutationDataTests.cs#L54) `TransmutationDataTests.Level_one_wand_pool_agrees_with_the_pinned_coe_beta_probe`

### DefenceBaseRollTests.cs:154 · 2 cases

Stopped at [DefenceBaseRollTests.cs:154](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L154) · `Null reference`

- [ ] [GW-0747](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L151) `DefenceBaseRollTests.Newly_created_armour_draws_one_ordinary_roll_including_both_endpoints(roll: 0)`
- [ ] [GW-0748](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L151) `DefenceBaseRollTests.Newly_created_armour_draws_one_ordinary_roll_including_both_endpoints(roll: 31)`

### ItemCatalog.cs:451 · 1 case

Stopped at [ItemCatalog.cs:451](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L451) · `Null reference`

- [ ] [GW-1611](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponLocalGatewayTests.cs#L274) `WeaponLocalGatewayTests.Requirement_disabled_main_hand_uses_unarmed_damage_and_no_local_panel_sources`

### AlchemyTests.cs:64 · 1 case

Stopped at [AlchemyTests.cs:64](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlchemyTests.cs#L64) · `Null reference`

- [ ] [GW-0020](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlchemyTests.cs#L61) `AlchemyTests.An_unmodifiable_normal_base_is_refused`

### AlchemyTests.cs:84 · 1 case

Stopped at [AlchemyTests.cs:84](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlchemyTests.cs#L84) · `Null reference`

- [ ] [GW-0030](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlchemyTests.cs#L82) `AlchemyTests.Unknown_unsupported_and_no_Mods_bases_are_refused`

### AlterationTests.cs:36 · 1 case

Stopped at [AlterationTests.cs:36](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L36) · `Null reference`

- [ ] [GW-0047](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L33) `AlterationTests.An_unmodifiable_magic_base_is_refused`

### AlterationTests.cs:45 · 1 case

Stopped at [AlterationTests.cs:45](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L45) · `Null reference`

- [ ] [GW-0048](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L43) `AlterationTests.An_unsupported_base_and_a_base_without_mods_are_refused`

### AnnulmentTests.cs:139 · 1 case

Stopped at [AnnulmentTests.cs:139](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L139) · `Null reference`

- [ ] [GW-0080](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L136) `AnnulmentTests.An_unmodifiable_rare_base_is_refused`

### AnnulmentTests.cs:157 · 1 case

Stopped at [AnnulmentTests.cs:157](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L157) · `Null reference`

- [ ] [GW-0081](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L154) `AnnulmentTests.An_unsupported_magic_item_is_refused`

### AugmentationTests.cs:31 · 1 case

Stopped at [AugmentationTests.cs:31](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L31) · `Null reference`

- [ ] [GW-0371](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L28) `AugmentationTests.An_unmodifiable_magic_base_is_refused`

### AugmentationTests.cs:42 · 1 case

Stopped at [AugmentationTests.cs:42](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L42) · `Null reference`

- [ ] [GW-0372](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L39) `AugmentationTests.An_unsupported_base_is_refused`

### ChanceTests.cs:122 · 1 case

Stopped at [ChanceTests.cs:122](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChanceTests.cs#L122) · `Null reference`

- [ ] [GW-0420](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChanceTests.cs#L119) `ChanceTests.An_unsupported_weapon_is_refused`

### ChaosTests.cs:162 · 1 case

Stopped at [ChaosTests.cs:162](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L162) · `Null reference`

- [ ] [GW-0457](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L160) `ChaosTests.Unknown_unsupported_and_no_Mods_bases_are_refused`

### ChaosTests.cs:32 · 1 case

Stopped at [ChaosTests.cs:32](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L32) · `Null reference`

- [ ] [GW-0450](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L29) `ChaosTests.An_unmodifiable_rare_base_is_refused`

### CritTests.cs:17 · 1 case

Stopped at [CritTests.cs:17](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CritTests.cs#L17) · `Expected a value, got null`

- [ ] [GW-0690](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CritTests.cs#L13) `CritTests.A_weapons_base_critical_chance_comes_from_weapon_types`

### DefenceBaseRollTests.cs:183 · 1 case

Stopped at [DefenceBaseRollTests.cs:183](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L183) · `Null reference`

- [ ] [GW-0749](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceBaseRollTests.cs#L180) `DefenceBaseRollTests.Non_armour_creation_does_not_invent_a_defence_roll_or_consume_its_random_draw`

### ExaltedTests.cs:141 · 1 case

Stopped at [ExaltedTests.cs:141](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L141) · `Null reference`

- [ ] [GW-0917](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L139) `ExaltedTests.Unknown_unsupported_no_Mods_and_empty_pool_bases_are_refused`

### ExaltedTests.cs:42 · 1 case

Stopped at [ExaltedTests.cs:42](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L42) · `Null reference`

- [ ] [GW-0909](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L39) `ExaltedTests.An_unmodifiable_rare_base_is_refused`

### FractureTests.cs:88 · 1 case

Stopped at [FractureTests.cs:88](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L88) · `Null reference`

- [ ] [GW-0953](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L85) `FractureTests.An_unmodifiable_base_is_refused`

### FractureTests.cs:97 · 1 case

Stopped at [FractureTests.cs:97](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L97) · `Null reference`

- [ ] [GW-0948](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L94) `FractureTests.A_class_the_game_cannot_fracture_is_refused`

### ItemRollsTests.cs:27 · 1 case

Stopped at [ItemRollsTests.cs:27](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRollsTests.cs#L27) · `Null reference`

- [ ] [GW-1045](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemRollsTests.cs#L25) `ItemRollsTests.A_wand_has_its_chain_tags`

### ItemWeaponStatsTests.cs:10 · 1 case

Stopped at [ItemWeaponStatsTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L10) · `Null reference`

- [ ] [GW-1059](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ItemWeaponStatsTests.cs#L25) `ItemWeaponStatsTests.Native_Driftwood_Wand_without_mods_retains_its_extracted_range_and_duration`

### MirrorTests.cs:91 · 1 case

Stopped at [MirrorTests.cs:91](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L91) · `Null reference`

- [ ] [GW-1115](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L88) `MirrorTests.An_unmodifiable_base_is_refused`

### PassiveJewelTests.cs:421 · 1 case

Stopped at [PassiveJewelTests.cs:421](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L421) · `Null reference`

- [ ] [GW-1170](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PassiveJewelTests.cs#L418) `PassiveJewelTests.A_made_cluster_jewel_carries_its_enchantments`

### RegalTests.cs:40 · 1 case

Stopped at [RegalTests.cs:40](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L40) · `Null reference`

- [ ] [GW-1372](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L37) `RegalTests.An_unmodifiable_magic_base_is_refused`

### RegalTests.cs:49 · 1 case

Stopped at [RegalTests.cs:49](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L49) · `Null reference`

- [ ] [GW-1373](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L47) `RegalTests.An_unsupported_base_and_a_base_without_mods_are_refused`

### SacredOrbTests.cs:61 · 1 case

Stopped at [SacredOrbTests.cs:61](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SacredOrbTests.cs#L61) · `Expected a value, got null`

- [ ] [GW-1417](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SacredOrbTests.cs#L58) `SacredOrbTests.Sacred_orb_uses_the_native_currency_type_and_stack_metadata`

### TransmutationDataTests.cs:91 · 1 case

Stopped at [TransmutationDataTests.cs:91](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TransmutationDataTests.cs#L91) · `Null reference`

- [ ] [GW-1540](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TransmutationDataTests.cs#L88) `TransmutationDataTests.Upstream_supported_map_keys_can_be_upgraded_and_serialized`

### VaalTests.cs:112 · 1 case

Stopped at [VaalTests.cs:112](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalTests.cs#L112) · `Null reference`

- [ ] [GW-1581](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalTests.cs#L109) `VaalTests.An_unsupported_weapon_is_refused`
