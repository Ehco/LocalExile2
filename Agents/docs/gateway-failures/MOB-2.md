# MOB-2 · Hit chance and missing hit packets

[Open MOB-2 in the tracker](https://ehco.github.io/LocalExile2/#MOB-2) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22MOB-2%22)

**11 cases across 6 methods.** Check accuracy and evasion before network timeouts. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Load DefaultMonsterStats and MonsterTypes together. Both runs logged six hit-packet and three spitter evades at accuracy 0, evasion 15 and 5% hit chance. Check whether missing ratings explain the lost damage before changing timing.
2. For the five cancelled reads, contact completed before the read. Trace hit choice, entropy and clock, then immediate ActionHit and life loss for each damage type. Check the other four life-loss cases with the same inputs.
3. For the two player-side cases verify level-one evasion 67, modified 201 and blinded 160 where applicable. Confirm target-centre distance at 21 cells. Keep hit and miss coverage separate.

**Where to look**

[MonsterCatalog.cs:175](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/MonsterCatalog.cs#L175) · [Program.Monsters.cs:570](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/Program.Monsters.cs#L570) · [Program.Combat.cs:29](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/Program.Combat.cs#L29) · [MonsterHitPacketTests.cs:98](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L98)

## Verification

Repeat the two hit classes in fresh processes with controlled test inputs. Verify the five damage codes, life loss, explicit miss behavior and the accuracy boundary. A longer timeout alone is insufficient.

After [setup](README.md#reproduce-the-run), start with `GW-0345`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.AttackAccuracyProfileTests.Contact_uses_target_evasion_modifiers_and_current_blind'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### MonsterHitPacketTests.cs:35 · 5 cases

Stopped at [MonsterHitPacketTests.cs:35](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L35) · `Packet read cancelled after contact`

- [ ] [GW-1125](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L92) `MonsterHitPacketTests.A_monster_hit_is_an_immediate_hit_packet_with_its_damage_type(type: Chaos, code: 4)`
- [ ] [GW-1126](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L92) `MonsterHitPacketTests.A_monster_hit_is_an_immediate_hit_packet_with_its_damage_type(type: Cold, code: 1)`
- [ ] [GW-1127](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L92) `MonsterHitPacketTests.A_monster_hit_is_an_immediate_hit_packet_with_its_damage_type(type: Fire, code: 2)`
- [ ] [GW-1128](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L92) `MonsterHitPacketTests.A_monster_hit_is_an_immediate_hit_packet_with_its_damage_type(type: Lightning, code: 3)`
- [ ] [GW-1129](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L92) `MonsterHitPacketTests.A_monster_hit_is_an_immediate_hit_packet_with_its_damage_type(type: Physical, code: 0)`

### HostileProjectileTests.cs:61 · 2 cases

Stopped at [HostileProjectileTests.cs:61](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L61) · `Player life did not drop below 100`

- [ ] [GW-0995](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L39) `HostileProjectileTests.A_monster_shot_creates_its_object_and_hits_the_player_when_it_arrives(mortar: False)`
- [ ] [GW-0996](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L39) `HostileProjectileTests.A_monster_shot_creates_its_object_and_hits_the_player_when_it_arrives(mortar: True)`

### AttackAccuracyProfileTests.cs:26 · 1 case

Stopped at [AttackAccuracyProfileTests.cs:26](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyProfileTests.cs#L26) · `Expected 52, got 100`

- [ ] [GW-0345](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/AttackAccuracyProfileTests.cs#L20) `AttackAccuracyProfileTests.Contact_uses_target_evasion_modifiers_and_current_blind`

### HostileProjectileTests.cs:211 · 1 case

Stopped at [HostileProjectileTests.cs:211](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L211) · `Player life did not drop below 100`

- [ ] [GW-0994](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L197) `HostileProjectileTests.A_landing_behind_a_later_clock_read_still_commits_its_hit`

### MonsterHitPacketTests.cs:68 · 1 case

Stopped at [MonsterHitPacketTests.cs:68](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L68) · `Player life did not drop below 100`

- [ ] [GW-1124](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterHitPacketTests.cs#L56) `MonsterHitPacketTests.A_melee_contact_behind_a_later_clock_read_still_commits_its_hit`

### ProjectilePolicyBoundaryTests.cs:31 · 1 case

Stopped at [ProjectilePolicyBoundaryTests.cs:31](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectilePolicyBoundaryTests.cs#L31) · `Expected 100, got 90`

- [ ] [GW-1204](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectilePolicyBoundaryTests.cs#L11) `ProjectilePolicyBoundaryTests.Close_range_accuracy_uses_target_centre_for_direct_and_secondary_area_hits(area: False, targetDistanceX: 21, targetDistanceY: 0, areaDistance: 0, expectedLife: 100)`
