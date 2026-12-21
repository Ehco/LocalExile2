# GEM-3 · Gem, skill and projectile metadata

[Open GEM-3 in the tracker](https://ehco.github.io/LocalExile2/#GEM-3) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22GEM-3%22)

**20 cases across 15 methods.** Resolve effects, requirements, cost and skill flags. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Cross-check the skill gem in BaseItemTypes and GemEffects with its granted effect. Verify the relevant level, stat set and quality rows.
2. Inspect ActiveSkillType, weapon restrictions, attack classification and projectile references where required. For support tests confirm the support and target are both resolvable.
3. Compare the expected requirement, cost, effectiveness, critical chance or record flag at the level used in the case. Check both game modes where present.

**Where to look**

[SkillCatalog.cs:1003](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/SkillCatalog.cs#L1003) · [ItemCatalog.cs:482](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L482)

## Verification

Verify each tested level and classification. Run adjacent spell, attack and support cases to catch cross-skill leakage.

After [setup](README.md#reproduce-the-run), start with `GW-0350`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AttributeGatewayTests.Socketed_gem_requirements_disable_the_worn_item_and_its_skills'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### SkillEffectivenessTests.cs:38 · 6 cases

Stopped at [SkillEffectivenessTests.cs:38](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L38)

- [ ] [GW-1435](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L36) `SkillEffectivenessTests.Real_effectiveness_offsets_include_the_implicit_hundred_percent(effect: "Cyclone", level: 1, expected: 8160)` — `Expected 8160, got 0`
- [ ] [GW-1436](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L36) `SkillEffectivenessTests.Real_effectiveness_offsets_include_the_implicit_hundred_percent(effect: "Fireball", level: 1, expected: 30000)` — `Expected 30000, got 0`
- [ ] [GW-1437](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L36) `SkillEffectivenessTests.Real_effectiveness_offsets_include_the_implicit_hundred_percent(effect: "KineticBlast", level: 1, expected: 14000)` — `Expected 14000, got 0`
- [ ] [GW-1438](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L36) `SkillEffectivenessTests.Real_effectiveness_offsets_include_the_implicit_hundred_percent(effect: "KineticBlast", level: 20, expected: 15500)` — `Expected 15500, got 0`
- [ ] [GW-1439](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L36) `SkillEffectivenessTests.Real_effectiveness_offsets_include_the_implicit_hundred_percent(effect: "KineticBlastAltX", level: 1, expected: 10000)` — `Expected 10000, got 0`
- [ ] [GW-1440](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L36) `SkillEffectivenessTests.Real_effectiveness_offsets_include_the_implicit_hundred_percent(effect: "PowerSiphon", level: 1, expected: 9000)` — `Expected 9000, got 0`

### AttributeGatewayTests.cs:84 · 1 case

Stopped at [AttributeGatewayTests.cs:84](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttributeGatewayTests.cs#L84) · `Missing nullable value`

- [ ] [GW-0350](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttributeGatewayTests.cs#L81) `AttributeGatewayTests.Socketed_gem_requirements_disable_the_worn_item_and_its_skills`

### GameModeAilmentIntegrationTests.cs:43 · 1 case

Stopped at [GameModeAilmentIntegrationTests.cs:43](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameModeAilmentIntegrationTests.cs#L43) · `Expected true, got false`

- [ ] [GW-0984](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GameModeAilmentIntegrationTests.cs#L38) `GameModeAilmentIntegrationTests.Chill_slows_attack_and_spell_timers_once_in_both_modes(league: "Standard")`

### GemLevelsTests.cs:20 · 1 case

Stopped at [GemLevelsTests.cs:20](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemLevelsTests.cs#L20) · `Missing nullable value`

- [ ] [GW-0988](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemLevelsTests.cs#L37) `GemLevelsTests.The_level_follows_the_experience_up_to_the_cap`

### GemRequirementsTests.cs:22 · 1 case

Stopped at [GemRequirementsTests.cs:22](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemRequirementsTests.cs#L22) · `Expected 24, got 0`

- [ ] [GW-0989](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemRequirementsTests.cs#L17) `GemRequirementsTests.A_gems_level_requirement_is_the_PlayerLevelReq_of_its_level`

### GemSupportsTests.cs:13 · 1 case

Stopped at [GemSupportsTests.cs:13](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemSupportsTests.cs#L13) · `Gem support tables unavailable`

- [ ] [GW-0991](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemSupportsTests.cs#L18) `GemSupportsTests.Compatibility_uses_native_skill_types(active: "Cyclone", support: "SupportIncreasedAreaOfEffect", expected: True)`

### InstantLocationSkillTests.cs:24 · 1 case

Stopped at [InstantLocationSkillTests.cs:24](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLocationSkillTests.cs#L24) · `Expected True, got False`

- [ ] [GW-1027](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLocationSkillTests.cs#L20) `InstantLocationSkillTests.Catalog_classification_keeps_noninstant_and_unimplemented_movement_off_both_routes(effectId: "Frostblink", location: True, objectTarget: True)`

### ManaCostTests.cs:21 · 1 case

Stopped at [ManaCostTests.cs:21](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ManaCostTests.cs#L21) · `Expected 6, got 0`

- [ ] [GW-1096](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ManaCostTests.cs#L18) `ManaCostTests.Holy_strike_costs_the_six_mana_the_client_spends_per_use`

### OrdinaryWandAttackTests.cs:96 · 1 case

Stopped at [OrdinaryWandAttackTests.cs:96](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L96) · `Expected a value, got an empty nullable`

- [ ] [GW-1146](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryWandAttackTests.cs#L89) `OrdinaryWandAttackTests.Ordinary_projectile_selection_and_wand_release_use_the_extracted_native_assets`

### SkillEffectivenessTests.cs:24 · 1 case

Stopped at [SkillEffectivenessTests.cs:24](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L24) · `Expected 17730, got 0`

- [ ] [GW-1434](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillEffectivenessTests.cs#L21) `SkillEffectivenessTests.An_attack_gems_effectiveness_is_its_levels_DamageEffectiveness`

### SkillProjectileTests.cs:20 · 1 case

Stopped at [SkillProjectileTests.cs:20](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillProjectileTests.cs#L20) · `Expected true, got false`

- [ ] [GW-1441](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillProjectileTests.cs#L16) `SkillProjectileTests.A_projectile_row_named_after_the_effect_is_used(effect: "Fireball", expected: "Metadata/Projectiles/Fireball")`

### SkillTypesTests.cs:19 · 1 case

Stopped at [SkillTypesTests.cs:19](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillTypesTests.cs#L19) · `Expected true, got false`

- [ ] [GW-1442](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SkillTypesTests.cs#L17) `SkillTypesTests.Attack_gems_are_attacks`

### SpellCriticalStrikeTests.cs:23 · 1 case

Stopped at [SpellCriticalStrikeTests.cs:23](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellCriticalStrikeTests.cs#L23) · `Expected 500, got null`

- [ ] [GW-1463](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellCriticalStrikeTests.cs#L19) `SpellCriticalStrikeTests.Each_spell_uses_its_own_extracted_base(effect: "Fireball", expected: 500)`

### VaalSkillRecordFlagTests.cs:13 · 1 case

Stopped at [VaalSkillRecordFlagTests.cs:13](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSkillRecordFlagTests.cs#L13) · `Expected true, got false`

- [ ] [GW-1568](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/VaalSkillRecordFlagTests.cs#L10) `VaalSoulCompositionTests.Both_real_catalog_lookups_set_resource_flags_only_for_actual_Vaal_definitions(effect: "VaalFireball", enabled: True)`

### WeaponRestrictionIgniteAimTests.cs:37 · 1 case

Stopped at [WeaponRestrictionIgniteAimTests.cs:37](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponRestrictionIgniteAimTests.cs#L37) · `Collection differs from expected entries`

- [ ] [GW-1616](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/WeaponRestrictionIgniteAimTests.cs#L35) `WeaponRestrictionIgniteAimTests.Burning_arrow_needs_a_bow_and_carries_its_ignite_chance`
