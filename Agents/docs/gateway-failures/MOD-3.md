# MOD-3 · Flasks and Eldritch pools

[Open MOD-3 in the tracker](https://ehco.github.io/LocalExile2/#MOD-3) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22MOD-3%22)

**26 cases across 18 methods.** Inspect flask bases, modifier domains and pool filters. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Resolve the actual flask base and check Flasks and ComponentCharges. For effect scaling resolve the native mod before reading its domain and value bounds.
2. Check rarity-dependent kill charges separately from flask level, duration and utility scaling. Verify effect flags stay unscaled where specified.
3. For the two Eldritch cases compare the selected helmet’s tags and implicit generation types against the expected pool.

**Where to look**

[ItemCatalog.cs:328](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L328) · [ModCatalog.cs:115](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ModCatalog.cs#L115) · [FlaskCharges.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/FlaskCharges.cs) · [ItemRolls.cs:29](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemRolls.cs#L29)

## Verification

Verify the charge or effect values at each supplied level and the inclusion of the intended modifiers in the correct pools.

After [setup](README.md#reproduce-the-run), start with `GW-0760`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.DefenceMoreMultiplierTests.A_final_halfway_value_rounds_up_after_more_composition'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### ItemCatalog.cs:333 · 11 cases

Stopped at [ItemCatalog.cs:333](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L333) · `Null reference`

- [ ] [GW-0760](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L95) `DefenceMoreMultiplierTests.A_final_halfway_value_rounds_up_after_more_composition`
- [ ] [GW-0761](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L39) `DefenceMoreMultiplierTests.Basalt_retains_the_product_of_aura_and_scaled_flask_more_factors(flaskEffect: 0, combinedPercent: "107.6", expectedArmour: 3234)`
- [ ] [GW-0762](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L39) `DefenceMoreMultiplierTests.Basalt_retains_the_product_of_aura_and_scaled_flask_more_factors(flaskEffect: 15, combinedPercent: "112.79", expectedArmour: 3315)`
- [ ] [GW-0763](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L39) `DefenceMoreMultiplierTests.Basalt_retains_the_product_of_aura_and_scaled_flask_more_factors(flaskEffect: 25, combinedPercent: "116.25", expectedArmour: 3369)`
- [ ] [GW-0764](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L68) `DefenceMoreMultiplierTests.Both_flasks_keep_their_typed_scope_and_exact_products`
- [ ] [GW-0765](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L104) `DefenceMoreMultiplierTests.Exact_more_composition_still_saturates_the_final_native_rating`
- [ ] [GW-0766](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L82) `DefenceMoreMultiplierTests.Iron_Reflexes_uses_both_exact_more_factors_and_one_final_armour_round`
- [ ] [GW-0767](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L56) `DefenceMoreMultiplierTests.Stibnite_retains_the_product_after_native_flask_effect_scaling(flaskEffect: 0, combinedPercent: "71.6", expectedEvasion: 4082)`
- [ ] [GW-0768](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L56) `DefenceMoreMultiplierTests.Stibnite_retains_the_product_after_native_flask_effect_scaling(flaskEffect: 15, combinedPercent: "75.89", expectedEvasion: 4184)`
- [ ] [GW-0769](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DefenceMoreMultiplierTests.cs#L56) `DefenceMoreMultiplierTests.Stibnite_retains_the_product_after_native_flask_effect_scaling(flaskEffect: 25, combinedPercent: "78.75", expectedEvasion: 4252)`
- [ ] [GW-1554](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/UtilityFlasksTests.cs#L30) `UtilityFlasksTests.The_flasks_come_from_Flasks_dat_BuffDefinitions_and_ComponentCharges`

### FlaskEffectScalingTests.cs:18 · 11 cases

Stopped at [FlaskEffectScalingTests.cs:18](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L18) · `Null reference`

- [ ] [GW-0919](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L151) `FlaskEffectScalingTests.Level_scaled_effect_leaves_flags_and_independent_Onslaught_values_unscaled`
- [ ] [GW-0920](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L48) `FlaskEffectScalingTests.Native_flat_and_level_pair_scales_each_flask_category_once(level: 10, global: -50, life: 35, mana: 25, armour: 750)`
- [ ] [GW-0921](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L48) `FlaskEffectScalingTests.Native_flat_and_level_pair_scales_each_flask_category_once(level: 100, global: 40, life: 98, mana: 70, armour: 2100)`
- [ ] [GW-0922](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L48) `FlaskEffectScalingTests.Native_flat_and_level_pair_scales_each_flask_category_once(level: 20, global: -40, life: 42, mana: 30, armour: 900)`
- [ ] [GW-0923](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L107) `FlaskEffectScalingTests.Native_local_prefix_and_magic_only_source_join_effect_while_quality_and_duration_stay_separate(seconds: 4.8239999999999998)`
- [ ] [GW-0924](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L141) `FlaskEffectScalingTests.Native_low_life_more_recovery_is_not_multiplied_by_the_new_global_effect`
- [ ] [GW-0925](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L131) `FlaskEffectScalingTests.Native_partial_instant_recipe_preserves_the_independent_duration_and_rate_factors`
- [ ] [GW-0926](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L67) `FlaskEffectScalingTests.Raw_flat_and_per_level_replacements_are_independent(flat: -60, perLevel: 0, global: -60, life: 28, armour: 600)`
- [ ] [GW-0927](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L67) `FlaskEffectScalingTests.Raw_flat_and_per_level_replacements_are_independent(flat: 0, perLevel: 0, global: 0, life: 70, armour: 1500)`
- [ ] [GW-0928](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L67) `FlaskEffectScalingTests.Raw_flat_and_per_level_replacements_are_independent(flat: 0, perLevel: 1, global: 100, life: 140, armour: 3000)`
- [ ] [GW-0929](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskEffectScalingTests.cs#L121) `FlaskEffectScalingTests.Real_instant_recipe_keeps_quality_and_instant_duration_rules_and_ignores_magic_utility_effect`

### ItemCatalog.cs:328 · 1 case

Stopped at [ItemCatalog.cs:328](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L328) · `Null reference`

- [ ] [GW-0931](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlasksTests.cs#L19) `FlasksTests.The_small_flasks_come_from_Flasks_dat_and_ComponentCharges`

### EldritchEmberTests.cs:124 · 1 case

Stopped at [EldritchEmberTests.cs:124](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchEmberTests.cs#L124) · `No collection entry matched`

- [ ] [GW-0825](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchEmberTests.cs#L122) `EldritchEmberTests.The_pools_match_the_coe_observed_base_mods`

### EldritchIchorTests.cs:128 · 1 case

Stopped at [EldritchIchorTests.cs:128](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchIchorTests.cs#L128) · `No collection entry matched`

- [ ] [GW-0850](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchIchorTests.cs#L126) `EldritchIchorTests.The_pools_match_the_coe_observed_base_mods`

### FlaskChargesTests.cs:24 · 1 case

Stopped at [FlaskChargesTests.cs:24](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskChargesTests.cs#L24) · `Expected 3.5, got 1`

- [ ] [GW-0918](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FlaskChargesTests.cs#L20) `FlaskChargesTests.Kills_give_1_3_5_6_and_11_charges_by_rarity_from_the_monster_mods`
