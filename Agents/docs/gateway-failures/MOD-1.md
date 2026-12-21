# MOD-1 · Crafting modifier selection

[Open MOD-1 in the tracker](https://ehco.github.io/LocalExile2/#MOD-1) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22MOD-1%22)

**85 cases across 64 methods.** Rebuild the modifier pool and check the selection predicate. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Check Mods.json and Stats.json together. Inspect the requested ID or generation type and the row’s stat names, domain, tags and group.
2. For Single lookups verify exactly one match. For First predicates identify which condition removes the candidate. Check crafted, fractured and opposite Eldritch implicits where exercised.
3. Compare the local roll and refusal rules with the same currency’s Gateway tests in ITEM-2.

**Where to look**

[ModCatalog.cs:115](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ModCatalog.cs#L115) · [ItemRolls.cs:29](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemRolls.cs#L29)

## Verification

Show the intended modifier was selected and the remaining affixes, rarity, limits and refusal conditions match the original tests. Keep deterministic seeds.

After [setup](README.md#reproduce-the-run), start with `GW-0043`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AlterationTests.A_magic_flask_rerolls_one_prefix_from_the_two_flask_mods'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### AugmentationTests.cs:9 · 12 cases

Stopped at [AugmentationTests.cs:9](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L9) · `No matching entry`

- [ ] [GW-0365](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L134) `AugmentationTests.A_full_magic_item_has_no_affix_to_add`
- [ ] [GW-0366](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L142) `AugmentationTests.A_magic_flask_with_a_prefix_has_no_affix_to_add`
- [ ] [GW-0367](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L74) `AugmentationTests.A_magic_item_with_a_prefix_has_exactly_the_six_open_suffixes`
- [ ] [GW-0368](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L91) `AugmentationTests.A_magic_item_with_a_suffix_has_exactly_the_seven_open_prefixes`
- [ ] [GW-0369](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L179) `AugmentationTests.Adding_an_affix_preserves_other_properties_and_an_unidentified_item_stays_unidentified`
- [ ] [GW-0373](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L56) `AugmentationTests.Corrupted_and_mirrored_magic_items_are_refused(corrupted: False, mirrored: True)`
- [ ] [GW-0374](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L56) `AugmentationTests.Corrupted_and_mirrored_magic_items_are_refused(corrupted: True, mirrored: False)`
- [ ] [GW-0375](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L70) `AugmentationTests.Non_magic_items_are_refused(rarity: Normal)`
- [ ] [GW-0376](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L70) `AugmentationTests.Non_magic_items_are_refused(rarity: Rare)`
- [ ] [GW-0377](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L70) `AugmentationTests.Non_magic_items_are_refused(rarity: Unique)`
- [ ] [GW-0378](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L163) `AugmentationTests.The_added_affix_is_on_the_open_side_and_the_existing_affixes_stay`
- [ ] [GW-0379](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AugmentationTests.cs#L110) `AugmentationTests.The_added_affix_uses_the_coe_weights`

### RegalTests.cs:9 · 12 cases

Stopped at [RegalTests.cs:9](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L9) · `No matching entry`

- [ ] [GW-1367](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L91) `RegalTests.A_full_magic_item_becomes_rare_with_three_affixes`
- [ ] [GW-1368](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L135) `RegalTests.A_full_magic_item_has_the_remaining_eleven_candidates`
- [ ] [GW-1369](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L28) `RegalTests.A_magic_flask_is_refused_because_flasks_are_magic_only`
- [ ] [GW-1370](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L75) `RegalTests.A_magic_wand_becomes_rare_with_one_more_affix_and_a_rare_name`
- [ ] [GW-1374](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L61) `RegalTests.Corrupted_and_mirrored_magic_items_are_refused(corrupted: False, mirrored: True)`
- [ ] [GW-1375](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L61) `RegalTests.Corrupted_and_mirrored_magic_items_are_refused(corrupted: True, mirrored: False)`
- [ ] [GW-1381](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L71) `RegalTests.Non_magic_items_are_refused(rarity: Normal)`
- [ ] [GW-1382](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L71) `RegalTests.Non_magic_items_are_refused(rarity: Rare)`
- [ ] [GW-1383](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L71) `RegalTests.Non_magic_items_are_refused(rarity: Unique)`
- [ ] [GW-1384](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L165) `RegalTests.Regal_preserves_other_properties_and_sets_the_identified_rare`
- [ ] [GW-1385](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L144) `RegalTests.The_added_affix_uses_the_coe_rare_pool_weights`
- [ ] [GW-1386](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/RegalTests.cs#L123) `RegalTests.The_rare_pool_keeps_the_magic_mod_and_opens_both_sides`

### AnnulmentTests.cs:10 · 10 cases

Stopped at [AnnulmentTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L10) · `No matching entry`

- [ ] [GW-0070](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L146) `AnnulmentTests.A_corrupted_magic_item_is_refused`
- [ ] [GW-0072](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L32) `AnnulmentTests.A_magic_item_loses_its_only_affix_and_stays_magic`
- [ ] [GW-0073](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L150) `AnnulmentTests.A_mirrored_magic_item_is_refused`
- [ ] [GW-0076](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L54) `AnnulmentTests.A_rare_item_can_drop_to_one_mod_and_stays_rare`
- [ ] [GW-0077](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L43) `AnnulmentTests.A_rare_item_loses_one_affix_and_keeps_its_name`
- [ ] [GW-0079](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L163) `AnnulmentTests.An_unknown_or_no_Mods_base_is_refused`
- [ ] [GW-0082](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L170) `AnnulmentTests.Annulment_preserves_non_explicit_mods_and_other_properties`
- [ ] [GW-0083](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L132) `AnnulmentTests.Non_magic_and_non_rare_items_are_refused(rarity: Normal)`
- [ ] [GW-0084](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L132) `AnnulmentTests.Non_magic_and_non_rare_items_are_refused(rarity: Unique)`
- [ ] [GW-0085](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L73) `AnnulmentTests.One_random_explicit_is_removed`

### FractureTests.cs:9 · 10 cases

Stopped at [FractureTests.cs:9](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L9) · `No matching entry`

- [ ] [GW-0949](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L28) `FractureTests.A_four_mod_rare_gets_one_random_explicit_fractured_first`
- [ ] [GW-0950](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L60) `FractureTests.A_rare_with_only_three_explicits_is_refused`
- [ ] [GW-0951](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L68) `FractureTests.An_already_fractured_item_is_refused`
- [ ] [GW-0952](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L103) `FractureTests.An_unknown_or_no_Mods_target_is_refused`
- [ ] [GW-0954](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L81) `FractureTests.Corrupted_or_mirrored_items_are_refused(corrupted: False, mirrored: True)`
- [ ] [GW-0955](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L81) `FractureTests.Corrupted_or_mirrored_items_are_refused(corrupted: True, mirrored: False)`
- [ ] [GW-0956](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L75) `FractureTests.Non_rare_items_are_refused(rarity: Magic)`
- [ ] [GW-0957](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L75) `FractureTests.Non_rare_items_are_refused(rarity: Normal)`
- [ ] [GW-0958](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L75) `FractureTests.Non_rare_items_are_refused(rarity: Unique)`
- [ ] [GW-0959](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/FractureTests.cs#L50) `FractureTests.The_fractured_mod_is_one_of_the_original_explicits_and_its_values_do_not_change`

### AlterationTests.cs:9 · 9 cases

Stopped at [AlterationTests.cs:9](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L9) · `No matching entry`

- [ ] [GW-0043](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L104) `AlterationTests.A_magic_flask_rerolls_one_prefix_from_the_two_flask_mods`
- [ ] [GW-0044](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L120) `AlterationTests.Alteration_preserves_non_explicit_mods_and_other_properties`
- [ ] [GW-0045](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L25) `AlterationTests.An_empty_pool_is_refused_instead_of_stripping_the_item`
- [ ] [GW-0049](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L57) `AlterationTests.Corrupted_and_mirrored_magic_items_are_refused(corrupted: False, mirrored: True)`
- [ ] [GW-0050](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L57) `AlterationTests.Corrupted_and_mirrored_magic_items_are_refused(corrupted: True, mirrored: False)`
- [ ] [GW-0051](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L67) `AlterationTests.Non_magic_items_are_refused(rarity: Normal)`
- [ ] [GW-0052](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L67) `AlterationTests.Non_magic_items_are_refused(rarity: Rare)`
- [ ] [GW-0053](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L67) `AlterationTests.Non_magic_items_are_refused(rarity: Unique)`
- [ ] [GW-0054](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AlterationTests.cs#L71) `AlterationTests.The_reroll_count_is_50_50_and_each_side_appears_at_most_once`

### ChaosTests.cs:10 · 9 cases

Stopped at [ChaosTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L10) · `No matching entry`

- [ ] [GW-0446](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L39) `ChaosTests.A_rare_flask_is_refused`
- [ ] [GW-0448](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L54) `ChaosTests.A_rare_wand_is_rerolled_with_a_new_name_and_four_to_six_affixes`
- [ ] [GW-0449](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L46) `ChaosTests.An_empty_pool_is_refused_instead_of_stripping_the_item`
- [ ] [GW-0451](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L156) `ChaosTests.Corrupted_and_mirrored_rare_items_are_refused(corrupted: False, mirrored: True)`
- [ ] [GW-0452](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L156) `ChaosTests.Corrupted_and_mirrored_rare_items_are_refused(corrupted: True, mirrored: False)`
- [ ] [GW-0453](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L150) `ChaosTests.Non_rare_items_are_refused(rarity: Magic)`
- [ ] [GW-0454](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L150) `ChaosTests.Non_rare_items_are_refused(rarity: Normal)`
- [ ] [GW-0455](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L150) `ChaosTests.Non_rare_items_are_refused(rarity: Unique)`
- [ ] [GW-0456](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L83) `ChaosTests.The_rare_count_distribution_matches_coe_affix_number_generation`

### ExaltedTests.cs:10 · 9 cases

Stopped at [ExaltedTests.cs:10](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L10) · `No matching entry`

- [ ] [GW-0906](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L49) `ExaltedTests.A_rare_flask_is_refused`
- [ ] [GW-0908](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L56) `ExaltedTests.A_rare_wand_gets_exactly_one_more_affix_and_keeps_its_name_and_mods`
- [ ] [GW-0910](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L135) `ExaltedTests.Corrupted_and_mirrored_rare_items_are_refused(corrupted: False, mirrored: True)`
- [ ] [GW-0911](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L135) `ExaltedTests.Corrupted_and_mirrored_rare_items_are_refused(corrupted: True, mirrored: False)`
- [ ] [GW-0912](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L149) `ExaltedTests.Exalted_preserves_non_explicit_mods_and_other_properties`
- [ ] [GW-0913](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L129) `ExaltedTests.Non_rare_items_are_refused(rarity: Magic)`
- [ ] [GW-0914](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L129) `ExaltedTests.Non_rare_items_are_refused(rarity: Normal)`
- [ ] [GW-0915](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L129) `ExaltedTests.Non_rare_items_are_refused(rarity: Unique)`
- [ ] [GW-0916](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ExaltedTests.cs#L73) `ExaltedTests.The_pool_for_a_four_mod_rare_wand_matches_coe`

### MirrorTests.cs:9 · 9 cases

Stopped at [MirrorTests.cs:9](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L9) · `No matching entry`

- [ ] [GW-1109](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L80) `MirrorTests.A_corrupted_item_is_refused`
- [ ] [GW-1110](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L104) `MirrorTests.A_fractured_item_can_be_mirrored_and_keeps_its_fractured_mods`
- [ ] [GW-1111](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L28) `MirrorTests.A_rare_wand_copy_is_mirrored_and_keeps_every_property`
- [ ] [GW-1112](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L64) `MirrorTests.A_unique_item_is_refused`
- [ ] [GW-1113](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L84) `MirrorTests.An_already_mirrored_item_is_refused`
- [ ] [GW-1114](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L97) `MirrorTests.An_unknown_or_no_Mods_target_is_refused`
- [ ] [GW-1119](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L60) `MirrorTests.Non_unique_equipment_is_mirrorable(rarity: Magic)`
- [ ] [GW-1120](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L60) `MirrorTests.Non_unique_equipment_is_mirrorable(rarity: Normal)`
- [ ] [GW-1121](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MirrorTests.cs#L60) `MirrorTests.Non_unique_equipment_is_mirrorable(rarity: Rare)`

### AnnulmentTests.cs:85 · 1 case

Stopped at [AnnulmentTests.cs:85](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L85) · `No matching entry`

- [ ] [GW-0074](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L83) `AnnulmentTests.A_prefix_lock_never_removes_the_locked_prefix`

### AnnulmentTests.cs:99 · 1 case

Stopped at [AnnulmentTests.cs:99](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L99) · `No matching entry`

- [ ] [GW-0069](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AnnulmentTests.cs#L97) `AnnulmentTests.A_cannot_roll_attack_craft_protects_attack_affixes`

### ChaosTests.cs:133 · 1 case

Stopped at [ChaosTests.cs:133](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L133) · `No matching entry`

- [ ] [GW-0445](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ChaosTests.cs#L131) `ChaosTests.A_prefix_lock_keeps_the_prefixes_and_the_craft_is_consumed`

### EldritchEmberTests.cs:49 · 1 case

Stopped at [EldritchEmberTests.cs:49](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchEmberTests.cs#L49) · `No matching entry`

- [ ] [GW-0822](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchEmberTests.cs#L47) `EldritchEmberTests.Normal_implicits_are_removed_and_eater_implicits_stay`

### EldritchIchorTests.cs:51 · 1 case

Stopped at [EldritchIchorTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchIchorTests.cs#L51) · `No matching entry`

- [ ] [GW-0847](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/EldritchIchorTests.cs#L49) `EldritchIchorTests.Normal_implicits_are_removed_and_exarch_implicits_stay`
