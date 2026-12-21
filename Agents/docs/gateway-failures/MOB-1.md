# MOB-1 · Monster and projectile assets

[Open MOB-1 in the tracker](https://ehco.github.io/LocalExile2/#MOB-1) · [All groups](README.md) · [Setup](README.md#reproduce-the-run) · [Compare results](README.md#compare-a-rerun) · [Find claims](https://github.com/Ehco/LocalExile2/issues?q=is%3Aopen%20%22MOB-1%22)

**9 cases across 9 methods.** Resolve varieties, clips, release timing and art scale. Claim the group or one source file [before starting](README.md#claim-work).

## Investigation

1. Check MonsterVarieties, MonsterTypes, object-types and the selected variety. Verify speed-roll bounds and monster-domain tags for the mod pool.
2. For the mortar resolve the granted effect and projectile, then monster-contacts.json and projectile-clips.json. Check the release time, range and contact point.
3. For the area presentation check the MiscAnimated entry ending in rifire_white.ao and its scaling value of 200. Verify the encoded scale for callback=false. The other route needs its own test row if investigated.

**Where to look**

[MonsterCatalog.cs:156](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/MonsterCatalog.cs#L156) · [SkillCatalog.cs:1003](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/SkillCatalog.cs#L1003) · [Microtransactions.cs:241](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/Microtransactions.cs#L241) · [Program.Projectiles.cs:367](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/Projectiles/Program.Projectiles.cs#L367)

## Verification

Verify the expected projectile and variety are selected, with the native range, timing, speed and art scale. For life-loss failures see MOB-2.

After [setup](README.md#reproduce-the-run), start with `GW-0997`. This filter runs the entire method, including sibling rows. Use the [group runner](README.md#run-a-group) for the rest.

```powershell
$method = 'GameServer.Gateway.Tests.HostileProjectileTests.A_mortar_skill_resolves_its_projectile_and_sends_its_own_stats_with_the_attack'
dotnet test tests/GameServer.Gateway.Tests -c Release --no-build --filter "FullyQualifiedName=$method"
```

## Case checklist

Each ID opens its test definition. The stop link points to the first repository line in the recorded failure. Both links use the tested revision. Check a case only with [passing evidence](README.md#record-the-result).

### MonsterMods.cs:219 · 1 case

Stopped at [MonsterMods.cs:219](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/MonsterMods.cs#L219) · `Null reference`

- [ ] [GW-1130](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterModsTests.cs#L39) `MonsterModsTests.The_pool_holds_monster_domain_affixes_up_to_the_level_with_a_weight_for_the_tags`

### Program.Monsters.cs:62 · 1 case

Stopped at [Program.Monsters.cs:62](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/src/GameServer.Gateway/Program.Monsters.cs#L62) · `Null reference`

- [ ] [GW-1133](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterSpeedRollTests.cs#L125) `MonsterSpeedRollTests.A_variety_without_a_range_spawns_at_its_base_speed`

### HostileProjectileTests.cs:175 · 1 case

Stopped at [HostileProjectileTests.cs:175](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L175) · `Expected a value, got null`

- [ ] [GW-0997](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L169) `HostileProjectileTests.A_mortar_skill_resolves_its_projectile_and_sends_its_own_stats_with_the_attack`

### HostileProjectileTests.cs:82 · 1 case

Stopped at [HostileProjectileTests.cs:82](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L82) · `Expected a value, got null`

- [ ] [GW-0998](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/HostileProjectileTests.cs#L77) `HostileProjectileTests.The_mortar_and_wand_clips_come_from_the_extracted_rig_lists`

### MonsterContactsTests.cs:21 · 1 case

Stopped at [MonsterContactsTests.cs:21](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterContactsTests.cs#L21) · `Expected a value, got null`

- [ ] [GW-1122](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterContactsTests.cs#L16) `MonsterContactsTests.The_spitter_mortar_resolves_its_animation_key_minimum_range_and_clip`

### MonsterContactsTests.cs:43 · 1 case

Stopped at [MonsterContactsTests.cs:43](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterContactsTests.cs#L43) · `Expected a value, got null`

- [ ] [GW-1123](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterContactsTests.cs#L38) `MonsterContactsTests.The_spitters_release_comes_from_its_clip_and_its_stat_set`

### MonsterSpeedRollTests.cs:107 · 1 case

Stopped at [MonsterSpeedRollTests.cs:107](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterSpeedRollTests.cs#L107) · `Null reference`

- [ ] [GW-1132](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterSpeedRollTests.cs#L102) `MonsterSpeedRollTests.A_goatman_spawns_with_a_walk_speed_inside_its_five_percent_band`

### MonsterSpeedRollTests.cs:93 · 1 case

Stopped at [MonsterSpeedRollTests.cs:93](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterSpeedRollTests.cs#L93) · `Null reference`

- [ ] [GW-1134](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/MonsterSpeedRollTests.cs#L91) `MonsterSpeedRollTests.The_catalog_reads_each_variety_s_roll_range`

### ProjectileAreaPresentationTests.cs:26 · 1 case

Stopped at [ProjectileAreaPresentationTests.cs:26](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectileAreaPresentationTests.cs#L26) · `Expected true, got false`

- [ ] [GW-1203](https://github.com/Ehco/LocalExile2/blob/701093a79f6743ee9259fa40bc8e3d6f12721e6c/tests/GameServer.Gateway.Tests/ProjectileAreaPresentationTests.cs#L10) `ProjectileAreaPresentationTests.Native_area_art_scales_to_the_detonation_radius_for_both_presentation_routes(callback: False)`
