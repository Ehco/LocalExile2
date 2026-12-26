# Supported skill interactions

The server checks compatible sockets and resolves the supported level before it chooses the combat row. The saved gem keeps its original level. Native attacks and registered spells spend their costs and available uses separately from crossbow ammunition. A failed use must preserve resources and timers.

Hit modifiers use the damage components of the attack or spell. Penetration applies to hits. Damaging ailments use the profile's duration and damage rules. The 1.0.1 profile also tracks ignition contributions per target. Damage over time cannot stun. Pinning, exposure, armour break, stored impales and secondary hits have separate lifetimes.

## Per-use effects

- Culmination and Vruun's Inevitability build on other melee strikes. The next paid use spends the stack count for damage or area. These bonuses can be used at zero stacks. They are independent of Combo Finisher.
- Shifting Rapid Casting counts distinct previously paid spell effects over eight seconds. Hit and Run checks walked distance before payment. An initial use is allowed. Relocation alone does not reset the distance gate.
- Ammo Conservation rolls once per fired bolt use, independently of projectile count. Short Fuse scales detonation times on grenades, delayed attack sets and area spells. The second tier also reduces damage. Ordinary duration and comet fall time are separate.
- On the registered skill path Perpetual Charge rolls separately for each eligible charge. Heightened Charges doubles the effective count for behaviours such as Barrage. Charge Profusion applies to skill gains on kills, stun and armour break. Passive and charm gains do not recursively trigger it. Individual skills still need their own charge payoff or generation code.
- Blazing Critical currently requires a landed critical attack on the combat rules path. It adds fire to subsequent gem attacks. The spell path has no verified equivalent critical event. Stormfire adds a lightning component to ignite ticks during a supported shock. Prolonged Electrocution applies a longer control window and a lightning damage taken modifier per elapsed second.
- Persistent Ground and Encroaching Ground affect supported ground surfaces. Growth is sampled by the server on ground ticks. The existing ground feature switch and client object creation settings are unchanged. Poison clouds use the same duration and growth for their scheduled damage areas. These changes do not implement missing ground producers, visual resizing or all higher-tier ground effects.

## Local data

Run the existing private [data generation steps](poe2-1.0.md#generate-a-private-trial-dataset) for the selected build. Refresh the gems file with `python -B scripts/re/poe2/gems.py` in the private staging checkout. Keep generated files outside Git.

- The optional `triggerDamage` section maps a child effect ID and gem level to attack basis points or a resolved lightning damage range. Missing levels produce no child hit. The primary skill still uses its original data.
- Shockwave Totem, Siege Ballista, Artillery Ballista and Dark Effigy read the child combat record under `totem` at the corresponding level. Placement also needs a matching monster variety and level. Older files without these entries cannot supply those attacks.
- Saves and the installed game require no migration for this change.

## Verification

Run `dotnet test tests/GameServer.Core.Tests -c Release --filter FullyQualifiedName~SkillSupportRegressionTests` for synthetic encounters. Repeat under both profiles and run the [full offline checks](../GettingStarted.md#offline-checks). The data tests in `scripts/re/poe2/test_gems.py` cover missing and reordered child stats.

The simulator uses a shared visited set for ignites and samples contact periodically. Chain targets resolve in one scheduled action. Projectile travel, visual effects, controller input, monster behaviour and client timing still require live comparison. Bone Shrapnel records a pin and kill condition without assigning an unverified base damage value. A parsed field alone does not establish gameplay parity.
