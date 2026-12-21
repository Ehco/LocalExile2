# STAT-3 · Other stat keys and panel rows

[Open STAT-3 in the tracker](https://ehco.github.io/LocalExile2/#STAT-3) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22STAT-3%22)

**123 cases across 87 methods.** Validate named stats and row IDs across consumers. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Choose one test file below. Identify the unresolved name or unexpected key and check the exact Stats row and name mapping. Inspect every inner failure when the test uses Assert.All.
2. Check CharacterPanelStats, BuffDefinitions or Mods where the consumer needs those tables. Validate local versus global and source versus computed keys before changing any formulas.
3. For resource, charge and panel changes compare the raw value with the published value, then remove the source and verify recomputation.

**Where to look**

[StatCatalog.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/StatCatalog.cs#L11) · [PanelStatsTests.cs:26](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatsTests.cs#L26) · [AilmentPanelStatsTests.cs:91](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AilmentPanelStatsTests.cs#L91)

## Verification

Run the class in a fresh process and compare each listed key and observable effect. Count a failing aggregate assertion once per reported test case.

After [setup](README.md#reproduce-the-run), start with `GW-0002`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AilmentPanelStatsTests.Every_row_of_every_context_exists_in_Stats_dat'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### EnergyShieldPanelStatsTests.cs:24 · 12 cases

Stopped at [EnergyShieldPanelStatsTests.cs:24](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L24) · `Missing nullable value`

- [ ] [GW-0853](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L125) `EnergyShieldPanelStatsTests.An_explicit_display_override_wins_until_removed_without_changing_recovery(value: 0)`
- [ ] [GW-0854](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L125) `EnergyShieldPanelStatsTests.An_explicit_display_override_wins_until_removed_without_changing_recovery(value: 777)`
- [ ] [GW-0855](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L174) `EnergyShieldPanelStatsTests.Fractional_per_minute_totals_use_the_existing_ES_publication_rounding(percent: 150, expected: 2)`
- [ ] [GW-0856](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L174) `EnergyShieldPanelStatsTests.Fractional_per_minute_totals_use_the_existing_ES_publication_rounding(percent: 250, expected: 2)`
- [ ] [GW-0858](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L113) `EnergyShieldPanelStatsTests.Nonpositive_regeneration_inputs_publish_zero(input: "base_energy_shield_regeneration_rate_per_minute", value: -60)`
- [ ] [GW-0859](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L113) `EnergyShieldPanelStatsTests.Nonpositive_regeneration_inputs_publish_zero(input: "energy_shield_recovery_rate_+%", value: -100)`
- [ ] [GW-0860](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L113) `EnergyShieldPanelStatsTests.Nonpositive_regeneration_inputs_publish_zero(input: "energy_shield_regeneration_rate_+%", value: -100)`
- [ ] [GW-0861](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L82) `EnergyShieldPanelStatsTests.Percentage_regeneration_uses_each_refreshed_maximum_energy_shield`
- [ ] [GW-0862](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L48) `EnergyShieldPanelStatsTests.Published_total_combines_flat_percentage_regeneration_and_recovery_modifiers`
- [ ] [GW-0863](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L141) `EnergyShieldPanelStatsTests.Recharge_changes_native_prediction_but_never_the_regeneration_row`
- [ ] [GW-0865](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L97) `EnergyShieldPanelStatsTests.The_existing_recovery_prohibitions_keep_their_distinct_scopes(prohibition: "cannot_recharge_energy_shield", expected: 222)`
- [ ] [GW-0866](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPanelStatsTests.cs#L97) `EnergyShieldPanelStatsTests.The_existing_recovery_prohibitions_keep_their_distinct_scopes(prohibition: "no_energy_shield_recharge_or_regeneration", expected: 0)`

### LeechLimitPanelTests.cs:10 · 11 cases

Stopped at [LeechLimitPanelTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L10) · `Missing nullable value`

- [ ] [GW-1064](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L55) `LeechLimitPanelTests.Actor_defaults_are_limits_even_without_a_leech_source_and_do_not_recover_resources`
- [ ] [GW-1065](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L76) `LeechLimitPanelTests.Actual_passive_sources_change_only_their_resource_limit(node: 1382, pool: "mana", expected: 8400)`
- [ ] [GW-1066](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L76) `LeechLimitPanelTests.Actual_passive_sources_change_only_their_resource_limit(node: 15852, pool: "energy_shield", expected: 1680)`
- [ ] [GW-1067](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L76) `LeechLimitPanelTests.Actual_passive_sources_change_only_their_resource_limit(node: 22356, pool: "life", expected: 16800)`
- [ ] [GW-1075](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L166) `LeechLimitPanelTests.Explicit_zero_raw_and_virtual_replacements_preserve_companion_consistency`
- [ ] [GW-1076](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L149) `LeechLimitPanelTests.Low_life_condition_hides_life_and_mana_limits_but_preserves_ES_and_restores_at_boundary`
- [ ] [GW-1077](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L115) `LeechLimitPanelTests.Refreshed_full_maxima_drive_caps_while_reservation_does_not_reduce_them`
- [ ] [GW-1078](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L135) `LeechLimitPanelTests.Signed_prohibitions_clear_published_caps_then_zero_restores_them(input: "base_cannot_leech_life", pool: "life", expected: 0)`
- [ ] [GW-1079](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L135) `LeechLimitPanelTests.Signed_prohibitions_clear_published_caps_then_zero_restores_them(input: "base_cannot_leech_mana", pool: "mana", expected: 0)`
- [ ] [GW-1080](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L135) `LeechLimitPanelTests.Signed_prohibitions_clear_published_caps_then_zero_restores_them(input: "cannot_leech_energy_shield", pool: "energy_shield", expected: 0)`
- [ ] [GW-1081](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitPanelTests.cs#L135) `LeechLimitPanelTests.Signed_prohibitions_clear_published_caps_then_zero_restores_them(input: "cannot_leech_or_regenerate_mana", pool: "mana", expected: 0)`

### EnergyShieldPublicationTests.cs:11 · 7 cases

Stopped at [EnergyShieldPublicationTests.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L11) · `Missing nullable value`

- [ ] [GW-0867](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L196) `EnergyShieldPublicationTests.ES_current_changes_publish_without_redundant_prediction_and_a_larger_maximum_does_not_refill`
- [ ] [GW-0868](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L147) `EnergyShieldPublicationTests.Queued_ES_applies_the_current_alive_or_dead_state_at_the_send_gate(deadAtSend: False)`
- [ ] [GW-0869](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L147) `EnergyShieldPublicationTests.Queued_ES_applies_the_current_alive_or_dead_state_at_the_send_gate(deadAtSend: True)`
- [ ] [GW-0870](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L125) `EnergyShieldPublicationTests.Queued_ES_reads_recovery_sources_after_acquiring_the_send_gate`
- [ ] [GW-0871](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L97) `EnergyShieldPublicationTests.Queued_ES_samples_clamped_current_and_cleared_prediction_even_if_old_state_was_already_sent(oldStateAlreadySent: False)`
- [ ] [GW-0872](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L97) `EnergyShieldPublicationTests.Queued_ES_samples_clamped_current_and_cleared_prediction_even_if_old_state_was_already_sent(oldStateAlreadySent: True)`
- [ ] [GW-0873](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EnergyShieldPublicationTests.cs#L173) `EnergyShieldPublicationTests.Two_queued_ES_publications_deduplicate_at_the_gate_and_unchanged_repeats_emit_nothing`

### RecentEnemyHitGatewayTests.cs:13 · 7 cases

Stopped at [RecentEnemyHitGatewayTests.cs:13](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.cs#L13) · `Missing nullable value`

- [ ] [GW-1347](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.Review.cs#L21) `RecentEnemyHitGatewayTests.Full_send_acknowledges_recent_values_and_tick_corrects_return_to_previous_tuple(fortification: False)`
- [ ] [GW-1348](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.Lifecycle.cs#L10) `RecentEnemyHitGatewayTests.Old_death_notification_cannot_clear_a_resurrected_players_new_contact`
- [ ] [GW-1349](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.Composition.cs#L12) `RecentEnemyHitGatewayTests.Parsed_chaos_contacts_keep_armour_Fortification_suppression_and_ES_bypass_order(command: "/blockhit spell chaos 100", damage: 26, armourAndSuppressionDraws: 1)`
- [ ] [GW-1350](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.Composition.cs#L12) `RecentEnemyHitGatewayTests.Parsed_chaos_contacts_keep_armour_Fortification_suppression_and_ES_bypass_order(command: "/hit chaos 100", damage: 26, armourAndSuppressionDraws: 1)`
- [ ] [GW-1351](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.Composition.cs#L12) `RecentEnemyHitGatewayTests.Parsed_chaos_contacts_keep_armour_Fortification_suppression_and_ES_bypass_order(command: "/spellhit chaos 100", damage: 16, armourAndSuppressionDraws: 2)`
- [ ] [GW-1352](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.cs#L104) `RecentEnemyHitGatewayTests.Parsed_enemy_contacts_use_prior_history_and_leave_base_armour_and_attack_bonus_unchanged`
- [ ] [GW-1353](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitGatewayTests.StatWriters.cs#L49) `RecentEnemyHitGatewayTests.Unchanged_Rage_build_cannot_acknowledge_recent_values_without_sending_player_stats`

### ArcaneMightTests.cs:139 · 5 cases

Stopped at [ArcaneMightTests.cs:139](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L139) · `Missing nullable value`

- [ ] [GW-0087](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L137) `ArcaneMightTests.Both_query_forms_apply_the_same_signed_spell_increase(source: "active_skill_additive_spell_damage_modifiers_apply"···, value: 200, spell: 20, expected: 40)`
- [ ] [GW-0088](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L137) `ArcaneMightTests.Both_query_forms_apply_the_same_signed_spell_increase(source: "additive_spell_damage_modifiers_apply_to_attack_da"···, value: 1, spell: 20, expected: 20)`
- [ ] [GW-0089](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L137) `ArcaneMightTests.Both_query_forms_apply_the_same_signed_spell_increase(source: "additive_spell_damage_modifiers_apply_to_attack_da"···, value: 150, spell: -20, expected: -30)`
- [ ] [GW-0090](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L137) `ArcaneMightTests.Both_query_forms_apply_the_same_signed_spell_increase(source: "additive_spell_damage_modifiers_apply_to_attack_da"···, value: 150, spell: 1, expected: 1.5)`
- [ ] [GW-0091](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L137) `ArcaneMightTests.Both_query_forms_apply_the_same_signed_spell_increase(source: "additive_spell_damage_modifiers_apply_to_attack_da"···, value: 175, spell: 20, expected: 35)`

### ArcaneMightTests.cs:43 · 5 cases

Stopped at [ArcaneMightTests.cs:43](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L43) · `Missing nullable value`

- [ ] [GW-0124](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L39) `ArcaneMightTests.Real_skill_quality_improves_its_candidate_before_comparing_independent_grants(effect: "HeavyStrikeAltY", quality: 20, expected: 170)`
- [ ] [GW-0125](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L39) `ArcaneMightTests.Real_skill_quality_improves_its_candidate_before_comparing_independent_grants(effect: "KineticBolt", quality: 0, expected: 200)`
- [ ] [GW-0126](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L39) `ArcaneMightTests.Real_skill_quality_improves_its_candidate_before_comparing_independent_grants(effect: "KineticBolt", quality: 1, expected: 202)`
- [ ] [GW-0127](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L39) `ArcaneMightTests.Real_skill_quality_improves_its_candidate_before_comparing_independent_grants(effect: "KineticBolt", quality: 20, expected: 250)`
- [ ] [GW-0128](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L39) `ArcaneMightTests.Real_skill_quality_improves_its_candidate_before_comparing_independent_grants(effect: "KineticBoltAltY", quality: 20, expected: 250)`

### DamageConversionHistoryTests.cs:26 · 5 cases

Stopped at [DamageConversionHistoryTests.cs:26](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DamageConversionHistoryTests.cs#L26)

- [ ] [GW-0692](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DamageConversionHistoryTests.cs#L291) `DamageConversionHistoryTests.A_real_Fireball_plan_and_hitless_Righteous_Fire_keep_their_native_base_and_added_damage_boundary` — `Missing native stat damage_+%`
- [ ] [GW-0693](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DamageConversionHistoryTests.cs#L266) `DamageConversionHistoryTests.A_released_converted_ranged_packet_retains_its_charges_and_modifiers_when_sources_change` — `Missing native stat physical_damage_%_to_convert_to_fire`
- [ ] [GW-0694](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DamageConversionHistoryTests.cs#L249) `DamageConversionHistoryTests.Ordinary_melee_ranged_and_attack_gem_paths_apply_charge_more_once(held: 0, expected: 200)` — `Missing native stat damage_+%`
- [ ] [GW-0695](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DamageConversionHistoryTests.cs#L249) `DamageConversionHistoryTests.Ordinary_melee_ranged_and_attack_gem_paths_apply_charge_more_once(held: 1, expected: 208)` — `Missing native stat damage_+%`
- [ ] [GW-0696](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DamageConversionHistoryTests.cs#L249) `DamageConversionHistoryTests.Ordinary_melee_ranged_and_attack_gem_paths_apply_charge_more_once(held: 3, expected: 224)` — `Missing native stat damage_+%`

### ImpaleStatsTests.cs:6 · 5 cases

Stopped at [ImpaleStatsTests.cs:6](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleStatsTests.cs#L6) · `Missing nullable value`

- [ ] [GW-0999](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleStatsTests.cs#L31) `ImpaleStatsTests.Completed_source_totals_set_chance_effect_extra_hits_and_duration_once`
- [ ] [GW-1000](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleStatsTests.cs#L9) `ImpaleStatsTests.General_attack_spell_and_weapon_local_sources_keep_their_scope`
- [ ] [GW-1001](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleStatsTests.cs#L47) `ImpaleStatsTests.Panel_and_hit_chances_clamp_the_completed_sum(source: -20, expected: 0)`
- [ ] [GW-1002](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleStatsTests.cs#L47) `ImpaleStatsTests.Panel_and_hit_chances_clamp_the_completed_sum(source: 200, expected: 100)`
- [ ] [GW-1003](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleStatsTests.cs#L21) `ImpaleStatsTests.Spell_critical_chance_and_effect_apply_only_to_the_appropriate_hit`

### InherentAttributeBonusTests.cs:153 · 5 cases

Stopped at [InherentAttributeBonusTests.cs:153](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L153) · `Missing nullable value`

- [ ] [GW-1005](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L150) `InherentAttributeBonusTests.Exact_native_inputs_classify_only_the_resource_pools_they_can_change(name: "gain_no_inherent_bonus_from_dexterity", key: 18387, life: False, mana: False, energyShield: False)`
- [ ] [GW-1006](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L150) `InherentAttributeBonusTests.Exact_native_inputs_classify_only_the_resource_pools_they_can_change(name: "gain_no_inherent_bonus_from_intelligence", key: 18388, life: False, mana: True, energyShield: True)`
- [ ] [GW-1007](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L150) `InherentAttributeBonusTests.Exact_native_inputs_classify_only_the_resource_pools_they_can_change(name: "gain_no_inherent_bonus_from_strength", key: 15532, life: True, mana: False, energyShield: False)`
- [ ] [GW-1008](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L150) `InherentAttributeBonusTests.Exact_native_inputs_classify_only_the_resource_pools_they_can_change(name: "gain_no_maximum_life_from_strength", key: 7964, life: True, mana: False, energyShield: False)`
- [ ] [GW-1009](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L150) `InherentAttributeBonusTests.Exact_native_inputs_classify_only_the_resource_pools_they_can_change(name: "gain_no_maximum_mana_from_intelligence", key: 7965, life: False, mana: True, energyShield: False)`

### ArcaneMightTests.cs:21 · 4 cases

Stopped at [ArcaneMightTests.cs:21](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L21) · `Missing nullable value`

- [ ] [GW-0092](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L19) `ArcaneMightTests.Conditional_grants_require_context_in_both_query_forms(wand: False, retaliation: False, expected: 0)`
- [ ] [GW-0093](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L19) `ArcaneMightTests.Conditional_grants_require_context_in_both_query_forms(wand: False, retaliation: True, expected: 50)`
- [ ] [GW-0094](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L19) `ArcaneMightTests.Conditional_grants_require_context_in_both_query_forms(wand: True, retaliation: False, expected: 25)`
- [ ] [GW-0095](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L19) `ArcaneMightTests.Conditional_grants_require_context_in_both_query_forms(wand: True, retaliation: True, expected: 50)`

### DevotionStatsTests.cs:13 · 3 cases

Stopped at [DevotionStatsTests.cs:13](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L13) · `Missing nullable value`

- [ ] [GW-0781](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L11) `DevotionStatsTests.Per_ten_devotion_scales_with_whole_steps(devotion: 10, expectedResistance: 2)`
- [ ] [GW-0782](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L11) `DevotionStatsTests.Per_ten_devotion_scales_with_whole_steps(devotion: 145, expectedResistance: 28)`
- [ ] [GW-0783](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L11) `DevotionStatsTests.Per_ten_devotion_scales_with_whole_steps(devotion: 9, expectedResistance: 0)`

### OrdinaryRegenerationTests.cs:8 · 3 cases

Stopped at [OrdinaryRegenerationTests.cs:8](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryRegenerationTests.cs#L8) · `Missing nullable value`

- [ ] [GW-1138](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryRegenerationTests.cs#L103) `OrdinaryRegenerationTests.Actor_publication_and_resource_writer_share_modifiers_and_clear_removed_sources`
- [ ] [GW-1139](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryRegenerationTests.cs#L134) `OrdinaryRegenerationTests.Fortification_regeneration_matches_the_panel_multiplier_and_prohibition(prohibited: False, multiplier: 1.8)`
- [ ] [GW-1140](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryRegenerationTests.cs#L134) `OrdinaryRegenerationTests.Fortification_regeneration_matches_the_panel_multiplier_and_prohibition(prohibited: True, multiplier: 0)`

### AttackAccuracyProfileTests.cs:38 · 2 cases

Stopped at [AttackAccuracyProfileTests.cs:38](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyProfileTests.cs#L38) · `Missing nullable value`

- [ ] [GW-0343](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyProfileTests.cs#L36) `AttackAccuracyProfileTests.Bow_release_freezes_raw_accuracy_conditions_and_next_release_observes_removal(local: False)`
- [ ] [GW-0344](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyProfileTests.cs#L36) `AttackAccuracyProfileTests.Bow_release_freezes_raw_accuracy_conditions_and_next_release_observes_removal(local: True)`

### ConvertedChargesGatewayTests.cs:10 · 2 cases

Stopped at [ConvertedChargesGatewayTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConvertedChargesGatewayTests.cs#L10) · `Missing nullable value`

- [ ] [GW-0687](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConvertedChargesGatewayTests.cs#L58) `ConvertedChargesGatewayTests.Affliction_and_absorption_charges_take_the_other_two_types`
- [ ] [GW-0688](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConvertedChargesGatewayTests.cs#L29) `ConvertedChargesGatewayTests.Held_endurance_charges_become_brutal_charges_with_the_flag_and_raise_the_stun_threshold`

### AilmentPanelStatsTests.cs:91 · 1 case

Stopped at [AilmentPanelStatsTests.cs:91](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AilmentPanelStatsTests.cs#L91) · `All 16 stat-name checks failed in one test`

- [ ] [GW-0002](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AilmentPanelStatsTests.cs#L85) `AilmentPanelStatsTests.Every_row_of_every_context_exists_in_Stats_dat`

### ArcaneMightTests.cs:169 · 1 case

Stopped at [ArcaneMightTests.cs:169](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L169) · `Missing nullable value`

- [ ] [GW-0086](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L167) `ArcaneMightTests.Actor_and_skill_ratios_are_alternatives_not_additive_percentages`

### ArcaneMightTests.cs:184 · 1 case

Stopped at [ArcaneMightTests.cs:184](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L184) · `Missing nullable value`

- [ ] [GW-0096](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L182) `ArcaneMightTests.Independent_actor_percentage_sources_keep_the_highest_grant`

### ArcaneMightTests.cs:211 · 1 case

Stopped at [ArcaneMightTests.cs:211](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L211) · `Missing nullable value`

- [ ] [GW-0129](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ArcaneMightTests.cs#L207) `ArcaneMightTests.Weapon_local_and_global_added_components_each_receive_the_transfer_once`

### AttackAccuracyProfileTests.cs:60 · 1 case

Stopped at [AttackAccuracyProfileTests.cs:60](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyProfileTests.cs#L60) · `Missing nullable value`

- [ ] [GW-0346](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyProfileTests.cs#L56) `AttackAccuracyProfileTests.Final_aliases_and_unscoped_local_actor_keys_cannot_grant_always_hit`

### AttributeResourceTests.cs:14 · 1 case

Stopped at [AttributeResourceTests.cs:14](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttributeResourceTests.cs#L14) · `Missing nullable value`

- [ ] [GW-0351](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttributeResourceTests.cs#L87) `AttributeResourceTests.Idle_raw_attributes_publish_reservation_changes_and_clamp_resources_without_refilling(dead: False)`

### BloodChargesTests.cs:12 · 1 case

Stopped at [BloodChargesTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BloodChargesTests.cs#L12) · `Expected a value, got an empty nullable`

- [ ] [GW-0389](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BloodChargesTests.cs#L8) `BloodChargesTests.The_stats_exist_and_the_buff_row_is_BuffDefinitions_blood_scythe_charge`

### ChargeEffectsTests.cs:52 · 1 case

Stopped at [ChargeEffectsTests.cs:52](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeEffectsTests.cs#L52) · `Expected a value, got an empty nullable`

- [ ] [GW-0465](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeEffectsTests.cs#L48) `ChargeEffectsTests.The_conversion_stats_exist_in_Stats_dat_and_name_the_three_unique_mods`

### ChargeGainsTests.cs:23 · 1 case

Stopped at [ChargeGainsTests.cs:23](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeGainsTests.cs#L23) · `Missing endurance_charge_on_kill_%`

- [ ] [GW-0466](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargeGainsTests.cs#L20) `ChargeGainsTests.Every_gain_stat_exists_in_Stats_dat`

### ChargePanelStatsTests.cs:31 · 1 case

Stopped at [ChargePanelStatsTests.cs:31](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargePanelStatsTests.cs#L31) · `Expected a value, got an empty nullable`

- [ ] [GW-0467](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChargePanelStatsTests.cs#L23) `ChargePanelStatsTests.Every_charge_stat_exists_in_Stats_dat`

### CrowdRegressionTests.cs:71 · 1 case

Stopped at [CrowdRegressionTests.cs:71](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CrowdRegressionTests.cs#L71) · `Missing nullable value`

- [ ] [GW-0691](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CrowdRegressionTests.cs#L96) `CrowdRegressionTests.A_failed_initial_channel_payment_never_starts_a_timer`

### DevotionStatsTests.cs:32 · 1 case

Stopped at [DevotionStatsTests.cs:32](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L32) · `Missing nullable value`

- [ ] [GW-0780](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DevotionStatsTests.cs#L30) `DevotionStatsTests.No_devotion_removes_the_raw_per_devotion_stat`

### FlaskModifierGatewayTests.cs:105 · 1 case

Stopped at [FlaskModifierGatewayTests.cs:105](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskModifierGatewayTests.cs#L105) · `Missing nullable value`

- [ ] [GW-0337](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskModifierGatewayTests.cs#L103) `AscendancyGatewayIntegrationTests.The_native_passive_and_belt_sources_use_raw_charge_gain_and_Mana_rate_keys`

### FortificationGatewayTests.cs:29 · 1 case

Stopped at [FortificationGatewayTests.cs:29](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FortificationGatewayTests.cs#L29) · `Missing nullable value`

- [ ] [GW-0933](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FortificationGatewayTests.cs#L36) `FortificationGatewayTests.Accepted_melee_commit_rejects_closed_leaving_dead_and_projectile_owners(closed: False, leaving: False, dead: False, projectile: False, expected: True)`

### FortificationStateTests.cs:11 · 1 case

Stopped at [FortificationStateTests.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FortificationStateTests.cs#L11) · `Missing nullable value`

- [ ] [GW-0934](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FortificationStateTests.cs#L6) `FortificationStateTests.Real_Behemoth_nodes_supply_maximum_regeneration_and_speed_inputs`

### GamblerRuntimeTests.cs:8 · 1 case

Stopped at [GamblerRuntimeTests.cs:8](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GamblerRuntimeTests.cs#L8) · `Missing nullable value`

- [ ] [GW-0978](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GamblerRuntimeTests.cs#L12) `GamblerRuntimeTests.Live_projectile_contacts_apply_less_and_triple_once_without_multiplying_stored_impale(spell: False)`

### InherentAttributeBonusTests.cs:170 · 1 case

Stopped at [InherentAttributeBonusTests.cs:170](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L170) · `Missing nullable value`

- [ ] [GW-1026](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InherentAttributeBonusTests.cs#L167) `InherentAttributeBonusTests.Unsourced_Dexterity_evasion_key_is_not_an_alias_for_broad_Dexterity_or_Iron_Reflexes`

### Issue75UpstreamCompositionTests.cs:53 · 1 case

Stopped at [Issue75UpstreamCompositionTests.cs:53](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75UpstreamCompositionTests.cs#L53) · `Missing nullable value`

- [ ] [GW-1033](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75UpstreamCompositionTests.cs#L47) `Issue75UpstreamCompositionTests.Chronological_projectile_kill_keeps_impales_and_leech_excludes_reflected_damage`

### Issue75UpstreamCompositionTests.cs:96 · 1 case

Stopped at [Issue75UpstreamCompositionTests.cs:96](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75UpstreamCompositionTests.cs#L96) · `Missing nullable value`

- [ ] [GW-1034](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/Issue75UpstreamCompositionTests.cs#L90) `Issue75UpstreamCompositionTests.Default_per_Brutal_Charge_coefficient_does_not_disable_ordinary_stun`

### LeechLimitsTests.cs:175 · 1 case

Stopped at [LeechLimitsTests.cs:175](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitsTests.cs#L175) · `Expected a value, got an empty nullable`

- [ ] [GW-1082](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechLimitsTests.cs#L173) `LeechLimitsTests.Every_generated_stat_exists_in_the_native_catalog`

### ManaAddedLightningTests.cs:35 · 1 case

Stopped at [ManaAddedLightningTests.cs:35](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ManaAddedLightningTests.cs#L35) · `Missing nullable value`

- [ ] [GW-1095](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ManaAddedLightningTests.cs#L41) `ManaAddedLightningTests.The_attack_hit_has_added_lightning_min_and_max_equal_to_percent_of_maximum_mana`

### MeleeContextTests.cs:22 · 1 case

Stopped at [MeleeContextTests.cs:22](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MeleeContextTests.cs#L22) · `Missing nullable value`

- [ ] [GW-1097](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MeleeContextTests.cs#L31) `MeleeContextTests.Generic_attack_damage_scales_the_added_pool_bonus_like_the_type_stat`

### OrdinaryRangedShotTests.cs:11 · 1 case

Stopped at [OrdinaryRangedShotTests.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryRangedShotTests.cs#L11) · `Missing nullable value`

- [ ] [GW-1137](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryRangedShotTests.cs#L8) `OrdinaryRangedShotTests.Capture_freezes_general_and_weapon_impale_settings_until_the_next_shot`

### PanelStatDefaultsTests.cs:20 · 1 case

Stopped at [PanelStatDefaultsTests.cs:20](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatDefaultsTests.cs#L20) · `Expected a value, got an empty nullable`

- [ ] [GW-1157](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatDefaultsTests.cs#L15) `PanelStatDefaultsTests.Exact_Character_template_coefficients_and_Brand_limit_have_native_keys`

### PanelStatDefaultsTests.cs:51 · 1 case

Stopped at [PanelStatDefaultsTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatDefaultsTests.cs#L51) · `Missing nullable value`

- [ ] [GW-1156](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatDefaultsTests.cs#L47) `PanelStatDefaultsTests.Brand_gate_comes_from_native_type_and_compatible_Foulgrasp_owns_two_once`

### PanelStatsTests.cs:145 · 1 case

Stopped at [PanelStatsTests.cs:145](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatsTests.cs#L145) · `Expected a value, got an empty nullable`

- [ ] [GW-1158](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatsTests.cs#L133) `PanelStatsTests.Defence_row_stats_exist_in_Stats_dat`

### PanelStatsTests.cs:26 · 1 case

Stopped at [PanelStatsTests.cs:26](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatsTests.cs#L26) · `Found an unresolved stat name`

- [ ] [GW-1159](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PanelStatsTests.cs#L23) `PanelStatsTests.Every_stat_in_the_table_exists_in_Stats_dat`

### PowerOfPurposeGatewayTests.cs:13 · 1 case

Stopped at [PowerOfPurposeGatewayTests.cs:13](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PowerOfPurposeGatewayTests.cs#L13) · `Missing nullable value`

- [ ] [GW-1202](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/PowerOfPurposeGatewayTests.cs#L35) `PowerOfPurposeGatewayTests.Real_Mental_Conditioning_raw_flag_enables_conversion_and_display_alone_does_not`

### RadiusJewelTests.cs:100 · 1 case

Stopped at [RadiusJewelTests.cs:100](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L100) · `Missing nullable value`

- [ ] [GW-1208](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L98) `RadiusJewelTests.Cold_steel_swaps_physical_and_cold_damage`

### RadiusJewelTests.cs:119 · 1 case

Stopped at [RadiusJewelTests.cs:119](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L119) · `Missing nullable value`

- [ ] [GW-1216](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L117) `RadiusJewelTests.Fireborn_moves_the_other_damage_types_to_fire`

### RadiusJewelTests.cs:141 · 1 case

Stopped at [RadiusJewelTests.cs:141](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L141) · `Missing nullable value`

- [ ] [GW-1212](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L139) `RadiusJewelTests.Energy_from_within_moves_life_percent_to_energy_shield`

### RadiusJewelTests.cs:157 · 1 case

Stopped at [RadiusJewelTests.cs:157](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L157) · `Missing nullable value`

- [ ] [GW-1220](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L155) `RadiusJewelTests.Healthy_mind_doubles_life_percent_into_mana_percent`

### RadiusJewelTests.cs:173 · 1 case

Stopped at [RadiusJewelTests.cs:173](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L173) · `Missing nullable value`

- [ ] [GW-1210](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L171) `RadiusJewelTests.Energised_armour_doubles_energy_shield_percent_into_armour_percent`

### RadiusJewelTests.cs:214 · 1 case

Stopped at [RadiusJewelTests.cs:214](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L214) · `Missing nullable value`

- [ ] [GW-1211](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L207) `RadiusJewelTests.Energy_from_within_conversion_reaches_the_life_pool`

### RadiusJewelTests.cs:291 · 1 case

Stopped at [RadiusJewelTests.cs:291](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L291) · `Missing nullable value`

- [ ] [GW-1214](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L284) `RadiusJewelTests.Fevered_mind_replacement_removes_the_allocated_notable_stats`

### RadiusJewelTests.cs:479 · 1 case

Stopped at [RadiusJewelTests.cs:479](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L479) · `Missing nullable value`

- [ ] [GW-1238](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L472) `RadiusJewelTests.Tempered_flesh_subtracts_the_allocated_strength`

### RadiusJewelTests.cs:766 · 1 case

Stopped at [RadiusJewelTests.cs:766](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L766) · `Missing nullable value`

- [ ] [GW-1232](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L758) `RadiusJewelTests.Might_of_the_Meek_scales_non_keystone_passives`

### RadiusJewelTests.cs:797 · 1 case

Stopped at [RadiusJewelTests.cs:797](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L797) · `Missing nullable value`

- [ ] [GW-1233](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L789) `RadiusJewelTests.Might_of_the_Meek_suppresses_notables`

### RadiusJewelTests.cs:937 · 1 case

Stopped at [RadiusJewelTests.cs:937](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L937) · `Missing nullable value`

- [ ] [GW-1296](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RadiusJewelTests.cs#L929) `RadiusJewelTests.Unnatural_Instinct_removes_allocated_smalls_and_grants_unallocated_ones`

### RecentEnemyHitsTests.cs:8 · 1 case

Stopped at [RecentEnemyHitsTests.cs:8](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitsTests.cs#L8) · `Expected 20680, got null`

- [ ] [GW-1354](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RecentEnemyHitsTests.cs#L6) `RecentEnemyHitsTests.Real_node_stat_keys_and_four_second_reminder_are_required_inputs`

### RuthlessRuntimeCatalogTests.cs:23 · 1 case

Stopped at [RuthlessRuntimeCatalogTests.cs:23](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RuthlessRuntimeCatalogTests.cs#L23) · `Missing nullable value`

- [ ] [GW-1390](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RuthlessRuntimeCatalogTests.cs#L34) `RuthlessRuntimeCatalogTests.Runtime_actor_skills_and_support_resolution_use_the_selected_mode(ruthless: False, effectName: "Grace")`

### SpellCastTimingTests.cs:14 · 1 case

Stopped at [SpellCastTimingTests.cs:14](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellCastTimingTests.cs#L14) · `Missing nullable value`

- [ ] [GW-1462](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellCastTimingTests.cs#L10) `SpellCastTimingTests.Fireball_native_base_and_server_duration_apply_cast_speed_once(speed: 0, duration: 750, cps: 133)`

### SpellPanelStatsTests.cs:11 · 1 case

Stopped at [SpellPanelStatsTests.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellPanelStatsTests.cs#L11) · `Missing nullable value`

- [ ] [GW-1483](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellPanelStatsTests.cs#L16) `SpellPanelStatsTests.Real_fireball_uses_its_modified_packet_with_floored_ranges_and_fractional_average`

### TattooTests.cs:204 · 1 case

Stopped at [TattooTests.cs:204](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L204) · `Missing nullable value`

- [ ] [GW-1510](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L190) `TattooTests.Journey_Makanui_installs_the_chosen_keystone_stats`

### TattooTests.cs:223 · 1 case

Stopped at [TattooTests.cs:223](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L223) · `Missing nullable value`

- [ ] [GW-1506](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L211) `TattooTests.Counting_tattoos_aggregate_per_allocated_copy_and_tribe`

### TattooTests.cs:241 · 1 case

Stopped at [TattooTests.cs:241](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L241) · `Missing nullable value`

- [ ] [GW-1515](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/TattooTests.cs#L233) `TattooTests.Tribe_recovery_requires_the_ancestral_tattoo`

### WarcryAdmissionTests.cs:41 · 1 case

Stopped at [WarcryAdmissionTests.cs:41](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WarcryAdmissionTests.cs#L41) · `Missing nullable value`

- [ ] [GW-1589](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WarcryAdmissionTests.cs#L139) `WarcryAdmissionTests.Shared_cast_entry_refuses_before_legacy_cooldown_or_payment`
