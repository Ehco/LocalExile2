# Supported skill interactions

The server checks compatible sockets and resolves the supported level before it chooses the combat row. The saved gem keeps its original level. Native attacks and registered spells spend their costs and available uses separately from crossbow ammunition. A failed use must preserve resources and timers.

Hit modifiers use the damage components of the attack or spell. Penetration applies to hits. Damaging ailments use the profile's duration and damage rules. The 1.0.1 profile also tracks ignition contributions per target. Damage over time cannot stun. Pinning, exposure, armour break, stored impales and secondary hits have separate lifetimes.

## Local data

Run the existing private [data generation steps](poe2-1.0.md#generate-a-private-trial-dataset) for the selected build. Refresh the gems file with `python -B scripts/re/poe2/gems.py` in the private staging checkout. Keep generated files outside Git.

- The optional `triggerDamage` section maps a child effect ID and gem level to attack basis points or a resolved lightning damage range. Missing levels produce no child hit. The primary skill still uses its original data.
- Shockwave Totem, Siege Ballista, Artillery Ballista and Dark Effigy read the child combat record under `totem` at the corresponding level. Placement also needs a matching monster variety and level. Older files without these entries cannot supply those attacks.
- Saves and the installed game require no migration for this change.

## Verification

Run `dotnet test tests/GameServer.Core.Tests -c Release --filter FullyQualifiedName~SkillSupportRegressionTests` for synthetic encounters. Repeat under both profiles and run the [full offline checks](../GettingStarted.md#offline-checks). The data tests in `scripts/re/poe2/test_gems.py` cover missing and reordered child stats.

The simulator uses a shared visited set for ignites and samples contact periodically. Chain targets resolve in one scheduled action. Projectile travel, visual effects, controller input, monster behaviour and client timing still require live comparison. Bone Shrapnel records a pin and kill condition without assigning an unverified base damage value. A parsed field alone does not establish gameplay parity.
