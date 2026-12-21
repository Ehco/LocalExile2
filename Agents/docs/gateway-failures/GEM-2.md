# GEM-2 · Aura lookup, reservation and shields

[Open GEM-2 in the tracker](https://ehco.github.io/LocalExile2/#GEM-2) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22GEM-2%22)

**28 cases across 13 methods.** Trace effect IDs into buff rows and raw bonuses. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Start with Determination and Grace, including HardMode variants. Trace EffectRow to EffectId before BuffRow. The 20 null keys occur before the bonus calculation.
2. Verify the aura marker, BuffDefinitions and reservation data for each tested effect. Inspect Discipline’s raw bonus at levels 1 and 20, including quality.
3. Compare the raw bonuses of 60 and 217 with pool totals 62 and 224. Check restore, recharge and publication only after the base values load.

**Where to look**

[SkillCatalog.cs:1003](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/SkillCatalog.cs#L1003) · [AuraCatalog.cs:60](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/AuraCatalog.cs#L60) · [DefenceAuraScalingTests.cs:30](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L30) · [DisciplineEnergyShieldTests.cs:65](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L65)

## Verification

Verify the correct aura IDs, reservation, rounding and pool values. Confirm quality and removing an aura affect only the intended fields.

After [setup](README.md#reproduce-the-run), start with `GW-0381`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AuraTests.Simple_aura_reservations_come_from_GrantedEffectsPerLevel'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### AuraCatalog.cs:60 · 20 cases

Stopped at [AuraCatalog.cs:60](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/AuraCatalog.cs#L60) · `Null key in the buff lookup`

- [ ] [GW-0701](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L83) `DefenceAuraScalingTests.Aura_effect_truncates_flat_and_more_stats_before_character_calculation(family: "Determination", ruthless: False, flat: 1539, more: 73)`
- [ ] [GW-0702](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L83) `DefenceAuraScalingTests.Aura_effect_truncates_flat_and_more_stats_before_character_calculation(family: "Determination", ruthless: True, flat: 0, more: 88)`
- [ ] [GW-0703](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L83) `DefenceAuraScalingTests.Aura_effect_truncates_flat_and_more_stats_before_character_calculation(family: "Grace", ruthless: False, flat: 2317, more: 43)`
- [ ] [GW-0704](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L83) `DefenceAuraScalingTests.Aura_effect_truncates_flat_and_more_stats_before_character_calculation(family: "Grace", ruthless: True, flat: 0, more: 88)`
- [ ] [GW-0705](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L127) `DefenceAuraScalingTests.Both_defence_auras_feed_Iron_Reflexes_with_shared_increases_counted_once`
- [ ] [GW-0706](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L96) `DefenceAuraScalingTests.Determination_flat_is_global_while_shield_increases_remain_scoped_to_the_shield`
- [ ] [GW-0707](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L162) `DefenceAuraScalingTests.Fully_reduced_aura_effect_keeps_reservation_without_negative_defences(family: "Determination")`
- [ ] [GW-0708](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L162) `DefenceAuraScalingTests.Fully_reduced_aura_effect_keeps_reservation_without_negative_defences(family: "Grace")`
- [ ] [GW-0709](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L112) `DefenceAuraScalingTests.Grace_flat_and_shield_sources_keep_global_dexterity_and_more_ordering`
- [ ] [GW-0710](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Determination", ruthless: False, level: 1, quality: 0, flat: 90, more: 40)`
- [ ] [GW-0711](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Determination", ruthless: False, level: 20, quality: 0, flat: 1026, more: 49)`
- [ ] [GW-0712](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Determination", ruthless: False, level: 20, quality: 20, flat: 1026, more: 49)`
- [ ] [GW-0713](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Determination", ruthless: True, level: 1, quality: 0, flat: 0, more: 40)`
- [ ] [GW-0714](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Determination", ruthless: True, level: 20, quality: 20, flat: 0, more: 59)`
- [ ] [GW-0715](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Grace", ruthless: False, level: 1, quality: 0, flat: 136, more: 20)`
- [ ] [GW-0716](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Grace", ruthless: False, level: 20, quality: 0, flat: 1545, more: 29)`
- [ ] [GW-0717](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Grace", ruthless: False, level: 20, quality: 20, flat: 1545, more: 29)`
- [ ] [GW-0718](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Grace", ruthless: True, level: 1, quality: 0, flat: 0, more: 40)`
- [ ] [GW-0719](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L62) `DefenceAuraScalingTests.Native_levels_quality_and_mode_supply_their_own_flat_and_more_values(family: "Grace", ruthless: True, level: 20, quality: 20, flat: 0, more: 59)`
- [ ] [GW-0720](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceAuraScalingTests.cs#L145) `DefenceAuraScalingTests.Removing_Grace_clears_its_scaled_flat_and_more_contributions_from_the_panel`

### DisciplineEnergyShieldTests.cs:65 · 3 cases

Stopped at [DisciplineEnergyShieldTests.cs:65](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L65)

- [ ] [GW-0794](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L54) `DisciplineEnergyShieldTests.Native_gem_levels_and_quality_supply_ES_once_to_the_pool_and_panel(level: 1, quality: 0, flat: 60, maximum: 62)` — `Expected 60, got 0`
- [ ] [GW-0795](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L54) `DisciplineEnergyShieldTests.Native_gem_levels_and_quality_supply_ES_once_to_the_pool_and_panel(level: 20, quality: 0, flat: 217, maximum: 224)` — `Expected 217, got 0`
- [ ] [GW-0796](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L54) `DisciplineEnergyShieldTests.Native_gem_levels_and_quality_supply_ES_once_to_the_pool_and_panel(level: 20, quality: 20, flat: 217, maximum: 224)` — `Expected 217, got 0`

### AuraTests.cs:20 · 1 case

Stopped at [AuraTests.cs:20](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AuraTests.cs#L20) · `Expected Tuple (0, 5000), got null`

- [ ] [GW-0381](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AuraTests.cs#L16) `AuraTests.Simple_aura_reservations_come_from_GrantedEffectsPerLevel`

### DisciplineEnergyShieldTests.cs:192 · 1 case

Stopped at [DisciplineEnergyShieldTests.cs:192](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L192) · `Expected 62, got 0`

- [ ] [GW-0798](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L185) `DisciplineEnergyShieldTests.Removing_Discipline_clears_maximum_current_and_published_ES_without_leaving_a_recharge_bonus`

### DisciplineEnergyShieldTests.cs:237 · 1 case

Stopped at [DisciplineEnergyShieldTests.cs:237](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L237) · `Expected 0, got 62`

- [ ] [GW-0797](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L229) `DisciplineEnergyShieldTests.Recharge_uses_the_Discipline_maximum_and_existing_aura_rate_after_the_delay`

### DisciplineEnergyShieldTests.cs:278 · 1 case

Stopped at [DisciplineEnergyShieldTests.cs:278](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L278) · `Expected 62, got 0`

- [ ] [GW-0802](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DisciplineEnergyShieldTests.cs#L265) `DisciplineEnergyShieldTests.Town_suppression_preserves_saved_intent_and_restores_the_ES_pool_outside_town`

### OwnAuraRestrictionTests.cs:19 · 1 case

Stopped at [OwnAuraRestrictionTests.cs:19](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OwnAuraRestrictionTests.cs#L19) · `PurityOfElements failed the aura check`

- [ ] [GW-1155](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OwnAuraRestrictionTests.cs#L14) `OwnAuraRestrictionTests.Actual_Aura_metadata_and_native_flags_do_not_classify_reservation_or_buff_names`
