# ITEM-1 · Critical hits with weapons and gems

[Open ITEM-1 in the tracker](https://ehco.github.io/LocalExile2/#ITEM-1) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22ITEM-1%22)

**178 cases across 65 methods.** Resolve the weapon and gem in the shared contact setup. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Check all three item inputs in the guide. The contact helper first passes a missing base to Create for a weapon in 156 cases and a skill gem in 22.
2. Look up the requested weapon or skill gem by the exact name built by the helper. Then check the critical damage support, socket host, requirements and active weapon set.
3. Run one weapon and one spell case first. Cases that already stop in Set are in STAT-2.

**Where to look**

[ItemCatalog.cs:482](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L482) · [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51)

## Verification

Verify the intended contact, critical roll and published result for each listed variant. Preserve negative cases, off-hand behavior and removal of conditional sources.

After [setup](README.md#reproduce-the-run), start with `GW-0468`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.ConditionalCriticalGatewayTests.A_dual_wielded_attack_gem_publishes_off_hand_rows_with_its_supports'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### OrdinaryCriticalAdmissionTests.cs · weapon · 20 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0565](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L59) `ConditionalCriticalGatewayTests.Ordinary_melee_captures_luck_after_approaching_before_the_swing(initiallyLucky: False)`
- [ ] [GW-0566](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L59) `ConditionalCriticalGatewayTests.Ordinary_melee_captures_luck_after_approaching_before_the_swing(initiallyLucky: True)`
- [ ] [GW-0567](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "ground-bow", source: "focus", initiallyLucky: False)`
- [ ] [GW-0568](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "ground-bow", source: "focus", initiallyLucky: True)`
- [ ] [GW-0569](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "ground-bow", source: "life", initiallyLucky: False)`
- [ ] [GW-0570](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "ground-bow", source: "life", initiallyLucky: True)`
- [ ] [GW-0571](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "ground-bow", source: "raw", initiallyLucky: False)`
- [ ] [GW-0572](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "ground-bow", source: "raw", initiallyLucky: True)`
- [ ] [GW-0573](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "melee", source: "focus", initiallyLucky: False)`
- [ ] [GW-0574](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "melee", source: "focus", initiallyLucky: True)`
- [ ] [GW-0575](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "melee", source: "life", initiallyLucky: False)`
- [ ] [GW-0576](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "melee", source: "life", initiallyLucky: True)`
- [ ] [GW-0577](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "melee", source: "raw", initiallyLucky: False)`
- [ ] [GW-0578](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "melee", source: "raw", initiallyLucky: True)`
- [ ] [GW-0579](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "object-bow", source: "focus", initiallyLucky: False)`
- [ ] [GW-0580](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "object-bow", source: "focus", initiallyLucky: True)`
- [ ] [GW-0581](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "object-bow", source: "life", initiallyLucky: False)`
- [ ] [GW-0582](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "object-bow", source: "life", initiallyLucky: True)`
- [ ] [GW-0583](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "object-bow", source: "raw", initiallyLucky: False)`
- [ ] [GW-0584](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OrdinaryCriticalAdmissionTests.cs#L24) `ConditionalCriticalGatewayTests.Ordinary_use_keeps_admitted_luck_while_its_confirmation_is_queued(path: "object-bow", source: "raw", initiallyLucky: True)`

### SharedCriticalContactTests.cs · weapon · 17 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0499](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "Cyclone", luck: -1)`
- [ ] [GW-0500](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "Cyclone", luck: 0)`
- [ ] [GW-0501](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "Cyclone", luck: 1)`
- [ ] [GW-0502](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "HeavyStrike", luck: -1)`
- [ ] [GW-0503](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "HeavyStrike", luck: 0)`
- [ ] [GW-0504](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "HeavyStrike", luck: 1)`
- [ ] [GW-0505](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "IceNova", luck: -1)`
- [ ] [GW-0506](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "IceNova", luck: 0)`
- [ ] [GW-0507](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L17) `ConditionalCriticalGatewayTests.An_area_skill_shares_its_critical_roll_across_all_targets(gem: "IceNova", luck: 1)`
- [ ] [GW-0517](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L111) `ConditionalCriticalGatewayTests.Area_targets_share_the_critical_roll_but_confirm_accuracy_independently`
- [ ] [GW-0534](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L77) `ConditionalCriticalGatewayTests.Different_projectiles_in_the_same_volley_share_the_roll`
- [ ] [GW-0548](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L156) `ConditionalCriticalGatewayTests.Later_prohibition_suppresses_a_shared_critical_roll_without_rerolling`
- [ ] [GW-0627](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L52) `ConditionalCriticalGatewayTests.Piercing_and_returning_hits_keep_the_original_skill_roll(returning: False)`
- [ ] [GW-0628](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L52) `ConditionalCriticalGatewayTests.Piercing_and_returning_hits_keep_the_original_skill_roll(returning: True)`
- [ ] [GW-0629](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L94) `ConditionalCriticalGatewayTests.Projectile_and_its_impact_area_share_the_original_spell_roll`
- [ ] [GW-0669](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L35) `ConditionalCriticalGatewayTests.Separate_area_uses_reroll_after_the_previous_action`
- [ ] [GW-0670](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SharedCriticalContactTests.cs#L130) `ConditionalCriticalGatewayTests.Shared_roll_compares_against_current_chance_after_a_source_changes_between_targets`

### ImpaleGatewayTests.cs · weapon · 16 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L124) `ConditionalCriticalGatewayTests.Accepted_zero_damage_skill_hits_consume_reflected_impales_without_spell_scaling(gem: "Cyclone", weapon: "Rusted Sword")`
- [ ] [GW-0472](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L124) `ConditionalCriticalGatewayTests.Accepted_zero_damage_skill_hits_consume_reflected_impales_without_spell_scaling(gem: "Fireball", weapon: "Rusted Sword")`
- [ ] [GW-0473](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L124) `ConditionalCriticalGatewayTests.Accepted_zero_damage_skill_hits_consume_reflected_impales_without_spell_scaling(gem: "IceNova", weapon: "Rusted Sword")`
- [ ] [GW-0474](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L124) `ConditionalCriticalGatewayTests.Accepted_zero_damage_skill_hits_consume_reflected_impales_without_spell_scaling(gem: "PoisonArrow", weapon: "Crude Bow")`
- [ ] [GW-0595](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L76) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_impale_from_their_own_physical_hit(gem: "Cyclone", weapon: "Rusted Sword", spell: False)`
- [ ] [GW-0596](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L76) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_impale_from_their_own_physical_hit(gem: "Fireball", weapon: "Rusted Sword", spell: True)`
- [ ] [GW-0597](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L76) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_impale_from_their_own_physical_hit(gem: "IceNova", weapon: "Rusted Sword", spell: True)`
- [ ] [GW-0598](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L76) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_impale_from_their_own_physical_hit(gem: "PoisonArrow", weapon: "Crude Bow", spell: False)`
- [ ] [GW-0599](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L76) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_impale_from_their_own_physical_hit(gem: null, weapon: "Crude Bow", spell: False)`
- [ ] [GW-0600](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L76) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_impale_from_their_own_physical_hit(gem: null, weapon: "Rusted Sword", spell: False)`
- [ ] [GW-0673](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L48) `ConditionalCriticalGatewayTests.Target_impale_avoidance_prevents_new_instances_but_does_not_discard_existing_ones(gem: "Cyclone", weapon: "Rusted Sword")`
- [ ] [GW-0674](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L48) `ConditionalCriticalGatewayTests.Target_impale_avoidance_prevents_new_instances_but_does_not_discard_existing_ones(gem: "Fireball", weapon: "Rusted Sword")`
- [ ] [GW-0675](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L48) `ConditionalCriticalGatewayTests.Target_impale_avoidance_prevents_new_instances_but_does_not_discard_existing_ones(gem: "IceNova", weapon: "Rusted Sword")`
- [ ] [GW-0676](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L48) `ConditionalCriticalGatewayTests.Target_impale_avoidance_prevents_new_instances_but_does_not_discard_existing_ones(gem: "PoisonArrow", weapon: "Crude Bow")`
- [ ] [GW-0677](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L48) `ConditionalCriticalGatewayTests.Target_impale_avoidance_prevents_new_instances_but_does_not_discard_existing_ones(gem: null, weapon: "Crude Bow")`
- [ ] [GW-0678](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ImpaleGatewayTests.cs#L48) `ConditionalCriticalGatewayTests.Target_impale_avoidance_prevents_new_instances_but_does_not_discard_existing_ones(gem: null, weapon: "Rusted Sword")`

### ConditionalCriticalGatewayTests.cs · weapon · 13 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0585](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: "BurningArrow", weapon: "Crude Bow", prohibited: False)`
- [ ] [GW-0586](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: "BurningArrow", weapon: "Crude Bow", prohibited: True)`
- [ ] [GW-0587](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: "Cyclone", weapon: "Rusted Sword", prohibited: False)`
- [ ] [GW-0588](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: "Cyclone", weapon: "Rusted Sword", prohibited: True)`
- [ ] [GW-0589](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: "Fireball", weapon: "Rusted Sword", prohibited: False)`
- [ ] [GW-0590](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: "Fireball", weapon: "Rusted Sword", prohibited: True)`
- [ ] [GW-0591](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: null, weapon: "Crude Bow", prohibited: False)`
- [ ] [GW-0592](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: null, weapon: "Crude Bow", prohibited: True)`
- [ ] [GW-0593](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: null, weapon: "Rusted Sword", prohibited: False)`
- [ ] [GW-0594](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L219) `ConditionalCriticalGatewayTests.Parsed_contacts_apply_general_and_only_the_attacking_weapons_penetration(gem: null, weapon: "Rusted Sword", prohibited: True)`
- [ ] [GW-0619](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L275) `ConditionalCriticalGatewayTests.Parsed_supported_hits_keep_skill_use_luck_and_use_the_context_multiplier(gem: "BurningArrow", weapon: "Crude Bow")`
- [ ] [GW-0662](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L303) `ConditionalCriticalGatewayTests.Released_ordinary_bow_keeps_use_luck_and_reads_prohibition_at_impact(cannotCrit: False)`
- [ ] [GW-0663](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L303) `ConditionalCriticalGatewayTests.Released_ordinary_bow_keeps_use_luck_and_reads_prohibition_at_impact(cannotCrit: True)`

### AreaAccuracyContactTests.cs · weapon · 12 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0508](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L63) `ConditionalCriticalGatewayTests.Area_attack_cannot_be_evaded_bypasses_accuracy_and_confirmation(gem: "Cyclone")`
- [ ] [GW-0509](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L63) `ConditionalCriticalGatewayTests.Area_attack_cannot_be_evaded_bypasses_accuracy_and_confirmation(gem: "HeavyStrike")`
- [ ] [GW-0510](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L13) `ConditionalCriticalGatewayTests.Area_attack_critical_confirmation_uses_the_contact_hit_chance(gem: "Cyclone", confirmation: 0, confirmed: True)`
- [ ] [GW-0511](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L13) `ConditionalCriticalGatewayTests.Area_attack_critical_confirmation_uses_the_contact_hit_chance(gem: "Cyclone", confirmation: 99, confirmed: False)`
- [ ] [GW-0512](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L13) `ConditionalCriticalGatewayTests.Area_attack_critical_confirmation_uses_the_contact_hit_chance(gem: "HeavyStrike", confirmation: 0, confirmed: True)`
- [ ] [GW-0513](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L13) `ConditionalCriticalGatewayTests.Area_attack_critical_confirmation_uses_the_contact_hit_chance(gem: "HeavyStrike", confirmation: 99, confirmed: False)`
- [ ] [GW-0514](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L118) `ConditionalCriticalGatewayTests.Area_attack_uses_real_Additional_Accuracy_support_in_its_hit_chance`
- [ ] [GW-0515](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L81) `ConditionalCriticalGatewayTests.Area_spell_does_not_roll_attack_accuracy_or_advance_defender_entropy`
- [ ] [GW-0516](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L145) `ConditionalCriticalGatewayTests.Area_sweep_can_miss_one_target_and_hit_another_without_reusing_evasion_state`
- [ ] [GW-0519](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L102) `ConditionalCriticalGatewayTests.Cancelled_area_attack_has_no_accuracy_or_critical_draw`
- [ ] [GW-0537](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L36) `ConditionalCriticalGatewayTests.Evaded_area_attack_neither_rolls_crit_nor_consumes_impales_or_on_hit_state(gem: "Cyclone")`
- [ ] [GW-0538](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AreaAccuracyContactTests.cs#L36) `ConditionalCriticalGatewayTests.Evaded_area_attack_neither_rolls_crit_nor_consumes_impales_or_on_hit_state(gem: "HeavyStrike")`

### InstantLeechContactTests.cs · weapon · 12 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0475](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_Claw_mastery_instant_percentage_follows_active_claws_and_Ghost_Reaver(ghost: False, claws: 0)`
- [ ] [GW-0476](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_Claw_mastery_instant_percentage_follows_active_claws_and_Ghost_Reaver(ghost: False, claws: 1)`
- [ ] [GW-0477](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_Claw_mastery_instant_percentage_follows_active_claws_and_Ghost_Reaver(ghost: False, claws: 2)`
- [ ] [GW-0478](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_Claw_mastery_instant_percentage_follows_active_claws_and_Ghost_Reaver(ghost: True, claws: 0)`
- [ ] [GW-0479](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_Claw_mastery_instant_percentage_follows_active_claws_and_Ghost_Reaver(ghost: True, claws: 1)`
- [ ] [GW-0480](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_Claw_mastery_instant_percentage_follows_active_claws_and_Ghost_Reaver(ghost: True, claws: 2)`
- [ ] [GW-0490](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L93) `ConditionalCriticalGatewayTests.Actual_Weapon_Master_grants_all_resource_instant_leech_once_while_wielding_a_claw(claws: 0)`
- [ ] [GW-0491](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L93) `ConditionalCriticalGatewayTests.Actual_Weapon_Master_grants_all_resource_instant_leech_once_while_wielding_a_claw(claws: 1)`
- [ ] [GW-0492](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L93) `ConditionalCriticalGatewayTests.Actual_Weapon_Master_grants_all_resource_instant_leech_once_while_wielding_a_claw(claws: 2)`
- [ ] [GW-0546](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L47) `ConditionalCriticalGatewayTests.Inactive_weapon_set_claws_count_only_after_switching_into_the_active_set(ghost: False)`
- [ ] [GW-0547](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L47) `ConditionalCriticalGatewayTests.Inactive_weapon_set_claws_count_only_after_switching_into_the_active_set(ghost: True)`
- [ ] [GW-0664](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L72) `ConditionalCriticalGatewayTests.Requirement_disabled_claw_does_not_enable_instant_mastery`

### AccuracyDamagePanelTests.cs · weapon · 11 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0526](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L14) `ConditionalCriticalGatewayTests.Damage_estimates_weight_landing_and_independent_critical_confirmation(gem: "BurningArrow", weapon: "Crude Bow")`
- [ ] [GW-0527](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L14) `ConditionalCriticalGatewayTests.Damage_estimates_weight_landing_and_independent_critical_confirmation(gem: "Cyclone", weapon: "Rusted Sword")`
- [ ] [GW-0528](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L14) `ConditionalCriticalGatewayTests.Damage_estimates_weight_landing_and_independent_critical_confirmation(gem: "Fireball", weapon: "Rusted Sword")`
- [ ] [GW-0529](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L14) `ConditionalCriticalGatewayTests.Damage_estimates_weight_landing_and_independent_critical_confirmation(gem: null, weapon: "Crude Bow")`
- [ ] [GW-0530](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L14) `ConditionalCriticalGatewayTests.Damage_estimates_weight_landing_and_independent_critical_confirmation(gem: null, weapon: "Rusted Sword")`
- [ ] [GW-0532](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L68) `ConditionalCriticalGatewayTests.Diagnostic_chance_alias_and_target_masteries_do_not_replace_reference_accuracy_for_DPS(gem: "BurningArrow")`
- [ ] [GW-0533](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L68) `ConditionalCriticalGatewayTests.Diagnostic_chance_alias_and_target_masteries_do_not_replace_reference_accuracy_for_DPS(gem: null)`
- [ ] [GW-0636](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L87) `ConditionalCriticalGatewayTests.Qualified_local_cannot_evade_updates_ordinary_estimates_and_clears_when_removed`
- [ ] [GW-0637](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Raw_cannot_evade_updates_estimates_and_both_reference_chances_and_removes_cleanly(gem: "BurningArrow")`
- [ ] [GW-0638](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Raw_cannot_evade_updates_estimates_and_both_reference_chances_and_removes_cleanly(gem: null)`
- [ ] [GW-0642](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AccuracyDamagePanelTests.cs#L107) `ConditionalCriticalGatewayTests.Real_accuracy_support_changes_selected_estimates_without_changing_actor_or_hit_ranges`

### GemProjectileAccuracyTests.cs · weapon · 11 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0542](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L82) `ConditionalCriticalGatewayTests.Gem_projectile_cannot_be_evaded_bypasses_both_accuracy_checks`
- [ ] [GW-0543](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L30) `ConditionalCriticalGatewayTests.Gem_projectile_passes_an_evading_target_and_confirms_the_later_hit`
- [ ] [GW-0544](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L98) `ConditionalCriticalGatewayTests.Gem_projectile_uses_real_Additional_Accuracy_support_for_both_checks`
- [ ] [GW-0555](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L141) `ConditionalCriticalGatewayTests.One_attack_projectile_volley_has_one_direct_hit_per_target`
- [ ] [GW-0613](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L11) `ConditionalCriticalGatewayTests.Parsed_gem_projectile_confirms_critical_hits_with_selected_accuracy(confirmation: 0, confirmed: True)`
- [ ] [GW-0614](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L11) `ConditionalCriticalGatewayTests.Parsed_gem_projectile_confirms_critical_hits_with_selected_accuracy(confirmation: 99, confirmed: False)`
- [ ] [GW-0623](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L57) `ConditionalCriticalGatewayTests.Piercing_and_returning_gem_contacts_confirm_before_damage_scaling(returning: False, confirmation: 0)`
- [ ] [GW-0624](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L57) `ConditionalCriticalGatewayTests.Piercing_and_returning_gem_contacts_confirm_before_damage_scaling(returning: False, confirmation: 99)`
- [ ] [GW-0625](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L57) `ConditionalCriticalGatewayTests.Piercing_and_returning_gem_contacts_confirm_before_damage_scaling(returning: True, confirmation: 0)`
- [ ] [GW-0626](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L57) `ConditionalCriticalGatewayTests.Piercing_and_returning_gem_contacts_confirm_before_damage_scaling(returning: True, confirmation: 99)`
- [ ] [GW-0671](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GemProjectileAccuracyTests.cs#L124) `ConditionalCriticalGatewayTests.Spell_projectile_never_rolls_attack_accuracy`

### CriticalDamagePanelTests.cs · weapon · 10 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0522](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L12) `ConditionalCriticalGatewayTests.Damage_average_and_DPS_follow_current_luck_and_the_actual_action_duration(gem: "Cyclone", weapon: "Rusted Sword")`
- [ ] [GW-0523](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L12) `ConditionalCriticalGatewayTests.Damage_average_and_DPS_follow_current_luck_and_the_actual_action_duration(gem: "Fireball", weapon: "Rusted Sword")`
- [ ] [GW-0524](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L12) `ConditionalCriticalGatewayTests.Damage_average_and_DPS_follow_current_luck_and_the_actual_action_duration(gem: null, weapon: "Crude Bow")`
- [ ] [GW-0525](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L12) `ConditionalCriticalGatewayTests.Damage_average_and_DPS_follow_current_luck_and_the_actual_action_duration(gem: null, weapon: "Rusted Sword")`
- [ ] [GW-0630](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Published_damage_average_weights_critical_hits_and_clears_the_bonus_under_prohibition(gem: "Cyclone", weapon: "Rusted Sword")`
- [ ] [GW-0631](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Published_damage_average_weights_critical_hits_and_clears_the_bonus_under_prohibition(gem: "Fireball", weapon: "Rusted Sword")`
- [ ] [GW-0632](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Published_damage_average_weights_critical_hits_and_clears_the_bonus_under_prohibition(gem: "IceNova", weapon: "Rusted Sword")`
- [ ] [GW-0633](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Published_damage_average_weights_critical_hits_and_clears_the_bonus_under_prohibition(gem: "PoisonArrow", weapon: "Crude Bow")`
- [ ] [GW-0634](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Published_damage_average_weights_critical_hits_and_clears_the_bonus_under_prohibition(gem: null, weapon: "Crude Bow")`
- [ ] [GW-0635](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalDamagePanelTests.cs#L44) `ConditionalCriticalGatewayTests.Published_damage_average_weights_critical_hits_and_clears_the_bonus_under_prohibition(gem: null, weapon: "Rusted Sword")`

### AttackAccuracyContactTests.cs · weapon · 9 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0556](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L107) `ConditionalCriticalGatewayTests.Ordinary_arrow_passes_an_evading_target_and_resolves_the_next_defender_once`
- [ ] [GW-0557](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L25) `ConditionalCriticalGatewayTests.Ordinary_attack_critical_confirmation_can_downgrade_a_landed_hit(weapon: "Crude Bow", confirmation: 0, damage: 1500)`
- [ ] [GW-0558](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L25) `ConditionalCriticalGatewayTests.Ordinary_attack_critical_confirmation_can_downgrade_a_landed_hit(weapon: "Crude Bow", confirmation: 99, damage: 1000)`
- [ ] [GW-0559](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L25) `ConditionalCriticalGatewayTests.Ordinary_attack_critical_confirmation_can_downgrade_a_landed_hit(weapon: "Rusted Sword", confirmation: 0, damage: 1500)`
- [ ] [GW-0560](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L25) `ConditionalCriticalGatewayTests.Ordinary_attack_critical_confirmation_can_downgrade_a_landed_hit(weapon: "Rusted Sword", confirmation: 99, damage: 1000)`
- [ ] [GW-0561](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L48) `ConditionalCriticalGatewayTests.Ordinary_hits_cannot_be_evaded_bypass_both_accuracy_checks(weapon: "Crude Bow", local: False)`
- [ ] [GW-0562](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L48) `ConditionalCriticalGatewayTests.Ordinary_hits_cannot_be_evaded_bypass_both_accuracy_checks(weapon: "Crude Bow", local: True)`
- [ ] [GW-0563](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L48) `ConditionalCriticalGatewayTests.Ordinary_hits_cannot_be_evaded_bypass_both_accuracy_checks(weapon: "Rusted Sword", local: False)`
- [ ] [GW-0564](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyContactTests.cs#L48) `ConditionalCriticalGatewayTests.Ordinary_hits_cannot_be_evaded_bypass_both_accuracy_checks(weapon: "Rusted Sword", local: True)`

### LeechContactTests.cs · gem · 7 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51) · `Null reference while creating the item`

- [ ] [GW-0539](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L64) `ConditionalCriticalGatewayTests.Evaded_melee_and_projectiles_cannot_create_leech(projectile: False)`
- [ ] [GW-0608](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L15) `ConditionalCriticalGatewayTests.Parsed_direct_hits_create_all_three_leech_instances(gem: "Cyclone", weapon: null)`
- [ ] [GW-0609](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L15) `ConditionalCriticalGatewayTests.Parsed_direct_hits_create_all_three_leech_instances(gem: "Fireball", weapon: null)`
- [ ] [GW-0610](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L15) `ConditionalCriticalGatewayTests.Parsed_direct_hits_create_all_three_leech_instances(gem: "IceNova", weapon: null)`
- [ ] [GW-0643](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L39) `ConditionalCriticalGatewayTests.Real_linked_leech_support_recovers_its_resource_at_accepted_contact(pool: "energy_shield", gem: "Fireball", support: "SupportGemEnergyShieldLeech", fraction: 0.014999999999999999)`
- [ ] [GW-0644](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L39) `ConditionalCriticalGatewayTests.Real_linked_leech_support_recovers_its_resource_at_accepted_contact(pool: "life", gem: "Fireball", support: "SupportGemLifeLeech", fraction: 0.02)`
- [ ] [GW-0645](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L39) `ConditionalCriticalGatewayTests.Real_linked_leech_support_recovers_its_resource_at_accepted_contact(pool: "mana", gem: "Cyclone", support: "SupportGemManaLeech", fraction: 0.02)`

### CriticalFinalGatewayTests.cs · weapon · 6 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0615](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalFinalGatewayTests.cs#L12) `ConditionalCriticalGatewayTests.Parsed_supported_contacts_use_Controlled_Destructions_less_critical_chance(gem: "Cyclone", weapon: "Rusted Sword", chance: 200)`
- [ ] [GW-0616](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalFinalGatewayTests.cs#L12) `ConditionalCriticalGatewayTests.Parsed_supported_contacts_use_Controlled_Destructions_less_critical_chance(gem: "Fireball", weapon: "Rusted Sword", chance: 100)`
- [ ] [GW-0617](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalFinalGatewayTests.cs#L12) `ConditionalCriticalGatewayTests.Parsed_supported_contacts_use_Controlled_Destructions_less_critical_chance(gem: "IceNova", weapon: "Rusted Sword", chance: 150)`
- [ ] [GW-0618](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalFinalGatewayTests.cs#L12) `ConditionalCriticalGatewayTests.Parsed_supported_contacts_use_Controlled_Destructions_less_critical_chance(gem: "PoisonArrow", weapon: "Crude Bow", chance: 200)`
- [ ] [GW-0646](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalFinalGatewayTests.cs#L37) `ConditionalCriticalGatewayTests.Real_unique_less_chance_mod_changes_default_attack_contact_and_removal_restores_it(weapon: "Crude Bow")`
- [ ] [GW-0647](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/CriticalFinalGatewayTests.cs#L37) `ConditionalCriticalGatewayTests.Real_unique_less_chance_mod_changes_default_attack_contact_and_removal_restores_it(weapon: "Rusted Sword")`

### OverleechContactTests.cs · weapon · 6 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0493](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OverleechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_attack_overleech_item_stat_retains_only_attack_instances(gem: "BurningArrow", weapon: "Crude Bow", attack: True)`
- [ ] [GW-0494](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OverleechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_attack_overleech_item_stat_retains_only_attack_instances(gem: "Cyclone", weapon: "Rusted Sword", attack: True)`
- [ ] [GW-0495](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OverleechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_attack_overleech_item_stat_retains_only_attack_instances(gem: "Fireball", weapon: "Rusted Sword", attack: False)`
- [ ] [GW-0496](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OverleechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_attack_overleech_item_stat_retains_only_attack_instances(gem: "IceNova", weapon: "Rusted Sword", attack: False)`
- [ ] [GW-0497](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OverleechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_attack_overleech_item_stat_retains_only_attack_instances(gem: null, weapon: "Crude Bow", attack: True)`
- [ ] [GW-0498](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OverleechContactTests.cs#L14) `ConditionalCriticalGatewayTests.Actual_attack_overleech_item_stat_retains_only_attack_instances(gem: null, weapon: "Rusted Sword", attack: True)`

### LeechConditionContactTests.cs · gem · 4 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51) · `Null reference while creating the item`

- [ ] [GW-0481](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechConditionContactTests.cs#L17) `ConditionalCriticalGatewayTests.Actual_Energy_Leech_support_uses_full_ES_more_and_leeching_quality_in_separate_buckets`
- [ ] [GW-0639](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechConditionContactTests.cs#L50) `ConditionalCriticalGatewayTests.Real_Energy_Leech_conditions_apply_to_the_committed_projectile_hit(full: False, leeching: True)`
- [ ] [GW-0640](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechConditionContactTests.cs#L50) `ConditionalCriticalGatewayTests.Real_Energy_Leech_conditions_apply_to_the_committed_projectile_hit(full: True, leeching: False)`
- [ ] [GW-0641](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechConditionContactTests.cs#L50) `ConditionalCriticalGatewayTests.Real_Energy_Leech_conditions_apply_to_the_committed_projectile_hit(full: True, leeching: True)`

### AilmentPanelGatewayTests.cs · weapon · 3 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0531](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AilmentPanelGatewayTests.cs#L8) `ConditionalCriticalGatewayTests.Default_attack_publishes_per_hand_ailment_rows_from_its_raw_hit`
- [ ] [GW-0666](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AilmentPanelGatewayTests.cs#L38) `ConditionalCriticalGatewayTests.Selected_skills_publish_their_ailment_rows_in_their_context(gem: "Cyclone", hand: "main_hand")`
- [ ] [GW-0667](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AilmentPanelGatewayTests.cs#L38) `ConditionalCriticalGatewayTests.Selected_skills_publish_their_ailment_rows_in_their_context(gem: "Fireball", hand: "spell")`

### ConditionalCriticalGatewayTests.cs · gem · 3 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51) · `Null reference while creating the item`

- [ ] [GW-0620](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L275) `ConditionalCriticalGatewayTests.Parsed_supported_hits_keep_skill_use_luck_and_use_the_context_multiplier(gem: "Cyclone", weapon: null)`
- [ ] [GW-0621](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L275) `ConditionalCriticalGatewayTests.Parsed_supported_hits_keep_skill_use_luck_and_use_the_context_multiplier(gem: "Fireball", weapon: null)`
- [ ] [GW-0622](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L275) `ConditionalCriticalGatewayTests.Parsed_supported_hits_keep_skill_use_luck_and_use_the_context_multiplier(gem: "IceNova", weapon: null)`

### LeechContactTests.cs · weapon · 3 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0540](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L64) `ConditionalCriticalGatewayTests.Evaded_melee_and_projectiles_cannot_create_leech(projectile: True)`
- [ ] [GW-0607](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L15) `ConditionalCriticalGatewayTests.Parsed_direct_hits_create_all_three_leech_instances(gem: "BurningArrow", weapon: "Crude Bow")`
- [ ] [GW-0611](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechContactTests.cs#L15) `ConditionalCriticalGatewayTests.Parsed_direct_hits_create_all_three_leech_instances(gem: null, weapon: "Crude Bow")`

### BloodChargesGatewayTests.cs · gem · 2 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51) · `Null reference while creating the item`

- [ ] [GW-0469](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BloodChargesGatewayTests.cs#L50) `ConditionalCriticalGatewayTests.A_kill_takes_a_blood_charge_and_gives_none`
- [ ] [GW-0470](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/BloodChargesGatewayTests.cs#L20) `ConditionalCriticalGatewayTests.A_surviving_enemy_gives_a_blood_charge_that_scales_the_next_hit_and_the_cost`

### GhostReaverContactTests.cs · gem · 2 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51) · `Null reference while creating the item`

- [ ] [GW-0482](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GhostReaverContactTests.cs#L29) `ConditionalCriticalGatewayTests.Actual_Ghost_Reaver_node_converts_two_source_categories_and_refund_restores_Life(gem: "Cyclone", weapon: null)`
- [ ] [GW-0483](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GhostReaverContactTests.cs#L29) `ConditionalCriticalGatewayTests.Actual_Ghost_Reaver_node_converts_two_source_categories_and_refund_restores_Life(gem: "Fireball", weapon: null)`

### InstantLeechContactTests.cs · gem · 2 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51) · `Null reference while creating the item`

- [ ] [GW-0486](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L114) `ConditionalCriticalGatewayTests.Actual_Gore_Dancer_Life_instant_percentage_survives_conversion_without_affecting_native_ES(ghost: False)`
- [ ] [GW-0487](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/InstantLeechContactTests.cs#L114) `ConditionalCriticalGatewayTests.Actual_Gore_Dancer_Life_instant_percentage_survives_conversion_without_affecting_native_ES(ghost: True)`

### LeechDoublingContactTests.cs · gem · 2 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:51](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L51) · `Null reference while creating the item`

- [ ] [GW-0488](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechDoublingContactTests.cs#L10) `ConditionalCriticalGatewayTests.Actual_Highwayman_mod_doubles_total_Life_recovery_once_and_clears_with_its_source(rings: 1)`
- [ ] [GW-0489](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/LeechDoublingContactTests.cs#L10) `ConditionalCriticalGatewayTests.Actual_Highwayman_mod_doubles_total_Life_recovery_once_and_clears_with_its_source(rings: 2)`

### OffHandPanelTests.cs · weapon · 2 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0468](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OffHandPanelTests.cs#L52) `ConditionalCriticalGatewayTests.A_dual_wielded_attack_gem_publishes_off_hand_rows_with_its_supports`
- [ ] [GW-0536](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/OffHandPanelTests.cs#L12) `ConditionalCriticalGatewayTests.Dual_wielding_publishes_the_off_hand_rows_from_that_weapon`

### SpellEffectiveCriticalPanelTests.cs · weapon · 2 cases

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0521](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellEffectiveCriticalPanelTests.cs#L33) `ConditionalCriticalGatewayTests.Character_stats_carry_the_defence_estimates_and_the_pools_spell_effective_chance`
- [ ] [GW-0668](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SpellEffectiveCriticalPanelTests.cs#L6) `ConditionalCriticalGatewayTests.Selected_spell_publishes_its_effective_and_twice_critical_chance`

### DualWieldPanelTests.cs · weapon · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0535](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/DualWieldPanelTests.cs#L35) `ConditionalCriticalGatewayTests.Dual_wielded_default_attack_averages_both_hands_in_the_dps_rows`

### GhostReaverContactTests.cs · weapon · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0484](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/GhostReaverContactTests.cs#L29) `ConditionalCriticalGatewayTests.Actual_Ghost_Reaver_node_converts_two_source_categories_and_refund_restores_Life(gem: null, weapon: "Crude Bow")`

### SecondaryPanelTests.cs · weapon · 1 case

Stopped at [ItemCatalog.cs:471](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/ItemCatalog.cs#L471) · Called from [ConditionalCriticalGatewayTests.cs:48](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ConditionalCriticalGatewayTests.cs#L48) · `Null reference while creating the item`

- [ ] [GW-0518](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/SecondaryPanelTests.cs#L8) `ConditionalCriticalGatewayTests.Bear_Trap_publishes_secondary_rows_from_its_own_base_damage`
