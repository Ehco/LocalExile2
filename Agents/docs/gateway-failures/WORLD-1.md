# WORLD-1 · World data, admission and persistence

[Open WORLD-1 in the tracker](https://ehco.github.io/LocalExile2/#WORLD-1) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22WORLD-1%22)

**15 cases across 15 methods.** Separate world and save setup from behavior. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Choose one subsystem. For admission resolve Slayer for class 4, then the life flask and save before testing town entry or refusal. Use disposable storage.
2. For atlas and NPCs check AtlasNode, WorldAreas, MapKeys and object-types. For Delve check DelveUpgrades, DelveFlares and DelveDynamite. For cosmetics trace portal index 1 through MicrotransactionPortalVariations, MtxTypes and MtxTypeGameSpecific.
3. For GameData tests check database seeding, mod ranges, the gold base and tattoo definitions independently. Verify the selected catalog is populated before touching policies.

**Where to look**

[AtlasCatalog.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/AtlasCatalog.cs) · [GameDataReference.cs](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/GameDataReference.cs) · [Cosmetics.cs:58](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/Cosmetics.cs#L58) · [CharacterAreaAdmissionTests.cs:138](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CharacterAreaAdmissionTests.cs#L138)

## Verification

Demonstrate the selected operation and persisted result. On rejected admission verify the save and pending state stay intact.

After [setup](README.md#reproduce-the-run), start with `GW-0341`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AtlasCatalogTests.Loads_the_atlas_passive_nodes'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### CharacterAreaAdmissionTests.cs:138 · 5 cases

Stopped at [CharacterAreaAdmissionTests.cs:138](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CharacterAreaAdmissionTests.cs#L138) · `Expected a value, got null`

- [ ] [GW-0458](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CharacterAreaAdmissionTests.cs#L82) `CharacterAreaAdmissionTests.Accepted_Ruthless_town_admission_keeps_flask_charges_while_loading_validated_progress`
- [ ] [GW-0459](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CharacterAreaAdmissionTests.cs#L57) `CharacterAreaAdmissionTests.Accepted_ordinary_town_admission_refills_cancels_offers_and_migrates_gold_once`
- [ ] [GW-0460](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CharacterAreaAdmissionTests.cs#L102) `CharacterAreaAdmissionTests.Rejected_Ruthless_progress_does_not_normalize_inventory_or_pending_offers`
- [ ] [GW-0461](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CharacterAreaAdmissionTests.cs#L13) `CharacterAreaAdmissionTests.Rejected_area_admission_keeps_the_raw_save_flask_charges_and_pending_offers(problem: "future-normal")`
- [ ] [GW-0462](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CharacterAreaAdmissionTests.cs#L38) `CharacterAreaAdmissionTests.Unknown_saved_items_are_refused_before_legacy_gold_migration_or_town_refill`

### AtlasCatalogTests.cs:23 · 1 case

Stopped at [AtlasCatalogTests.cs:23](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AtlasCatalogTests.cs#L23) · `Expected true, got false`

- [ ] [GW-0341](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AtlasCatalogTests.cs#L20) `AtlasCatalogTests.Loads_the_atlas_passive_nodes`

### CosmeticTests.cs:22 · 1 case

Stopped at [CosmeticTests.cs:22](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CosmeticTests.cs#L22) · `No matching entry`

- [ ] [GW-0689](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CosmeticTests.cs#L20) `CosmeticTests.A_portal_effect_has_the_shop_name_and_its_animated_object`

### DelveEquipmentTests.cs:12 · 1 case

Stopped at [DelveEquipmentTests.cs:12](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveEquipmentTests.cs#L12) · `Expected a typed value, got null`

- [ ] [GW-0772](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveEquipmentTests.cs#L9) `DelveEquipmentTests.Upgrade_uses_the_next_native_price_and_cannot_upgrade_with_insufficient_azurite`

### DelveEquipmentTests.cs:26 · 1 case

Stopped at [DelveEquipmentTests.cs:26](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveEquipmentTests.cs#L26) · `Expected a typed value, got null`

- [ ] [GW-0770](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveEquipmentTests.cs#L23) `DelveEquipmentTests.Consumables_cost_azurite_and_respect_capacity_and_bulk_purchase_limits`

### DelveEquipmentTests.cs:44 · 1 case

Stopped at [DelveEquipmentTests.cs:44](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveEquipmentTests.cs#L44) · `Expected true, got false`

- [ ] [GW-0771](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DelveEquipmentTests.cs#L37) `DelveEquipmentTests.Equipment_is_persisted_per_account_and_league_and_a_failed_purchase_rolls_back`

### GameDataTests.cs:100 · 1 case

Stopped at [GameDataTests.cs:100](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L100) · `Expected true, got false`

- [ ] [GW-0979](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L94) `GameDataTests.A_fresh_database_gets_the_reference_tables_from_the_extracted_game_data`

### GameDataTests.cs:16 · 1 case

Stopped at [GameDataTests.cs:16](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L16) · `Expected a value, got null`

- [ ] [GW-0981](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L11) `GameDataTests.A_mod_range_override_changes_new_rolls_and_max_values`

### GameDataTests.cs:338 · 1 case

Stopped at [GameDataTests.cs:338](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L338) · `Expected a value, got null`

- [ ] [GW-0980](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L333) `GameDataTests.A_gold_multiplier_above_one_increases_the_pile`

### GameDataTests.cs:348 · 1 case

Stopped at [GameDataTests.cs:348](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L348) · `Null reference`

- [ ] [GW-0982](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameDataTests.cs#L344) `GameDataTests.A_tattoo_group_limit_can_be_raised_without_a_restart`

### StationaryCollisionTests.cs:11 · 1 case

Stopped at [StationaryCollisionTests.cs:11](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/StationaryCollisionTests.cs#L11) · `Collection was empty`

- [ ] [GW-1485](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/StationaryCollisionTests.cs#L8) `StationaryCollisionTests.Every_supported_npc_has_metadata_and_blocking_npcs_offer_a_safe_exit`
