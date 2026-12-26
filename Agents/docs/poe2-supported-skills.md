# Supported skill interactions

The server checks compatible sockets and resolves the supported level before it chooses the combat row. The saved gem keeps its original level. Native attacks and registered spells spend their costs and available uses separately from crossbow ammunition. A failed use must preserve resources and timers.

Hit modifiers use the damage components of the attack or spell. Penetration applies to hits. Damaging ailments use the profile's duration and damage rules. The 1.0.1 profile also tracks ignition contributions per target. Damage over time cannot stun. Pinning, exposure, armour break, stored impales and secondary hits have separate lifetimes.

## Per-use effects

- Culmination and Vruun's Inevitability build on other melee strikes. The next paid use spends the stack count for damage or area. These bonuses can be used at zero stacks. They are independent of Combo Finisher.
- Shifting Rapid Casting counts distinct previously paid spell effects over eight seconds. Hit and Run checks walked distance before payment. An initial use is allowed. Relocation alone does not reset the distance gate.
- Ammo Conservation rolls once per fired bolt use, independently of projectile count. Short Fuse scales detonation times on grenades, delayed attack sets and area spells. The second tier also reduces damage. Ordinary duration and comet fall time are separate.
- On the registered skill path Perpetual Charge rolls separately for each eligible charge. Heightened Charges doubles the effective count for behaviours such as Barrage. Charge Profusion applies to skill gains on kills, stun and armour break. Passive and charm gains do not recursively trigger it. Individual skills still need their own charge payoff or generation code.
- Blazing Critical requires a landed attack or spell critical on the combat rules path. It adds fire to subsequent gem attacks. Stormfire adds a lightning component to ignite ticks during a supported shock. Prolonged Electrocution applies a longer control window and a lightning damage taken modifier per elapsed second.
- Persistent Ground and Encroaching Ground affect supported ground surfaces. Growth is sampled by the server on ground ticks. The existing ground feature switch and client object creation settings are unchanged. Poison clouds use the same duration and growth for their scheduled damage areas. These changes do not implement missing ground producers, visual resizing or all higher-tier ground effects.

## Combat events and support timing

- Native attacks and registered casts share charge benefits. Potential and Ferocity use the effective charge count after retention and doubling. Tumult grants physical armour break for the paid use. A held channel retains the initial charge benefit. Releasing and starting again makes a new payment. Burgeon counts full seconds, and Steadfast checks the active channel when a hit arrives.
- On the combat rules path, attacks use weapon critical chance and spell hits use the individual payload's critical chance. Pinpoint changes the bonus portion of critical damage. Blindside and Leverage check the victim at impact. Inexorable uses elapsed whole seconds in the instance, resetting on a landed critical for that slot and gem. The precise reset clock still needs a client comparison.
- Armour break from heavy stun, freeze, electrocution and maim requires a new event. A completed break records which elements receive its bonus. Uruk's physical vulnerability remains on that enemy across breaks, up to 20%. Brittle Armour lets later physical hits contribute until thaw. Resistance inversion precedes penetration on elemental hits.
- Rage spent by a skill counts toward Relentless Rage. Retained rage and loss to a critical do not count. Faster poison changes the rate and duration together. Frostfire currently treats the frozen-target bonus as the first freeze charge and scales the extra charges separately. Verify that interpretation on rare and unique enemies.
- Ruthless counts uses. Rigwald reads the weapon set at use. Stoicism resets on a roll or travel skill. Reverberate only scales an existing aftershock chance. For a slam with Aftershock, the simulator rolls once on landing and repeats the first area after an estimated 300 ms. It does not repeat travel or schedule another aftershock. Multiple impact patterns and visuals still need live comparison.
- Action stun thresholds and Energy Barrier use the stun path when enabled. Shock reflection checks player immunity. Shock Siphon checks direct supported kills and culls. Elemental mana leech uses the elemental fraction of the hit and leaves physical life leech unchanged. Indirect kills, minion-specific paths and secondary effects still require separate checks.

## Hit conditions and delayed rewards

- Dauntless checks time since displacement before payment. Its damage uses whole quarters of a second. Rally uses the effective endurance charge count after retention. Action armour, evasion and recoup require a hit inside the action window. Recoup integrates each payment over eight seconds. Essence Harvest requires a persistent minion that died while its slot remained active.
- Daze from a full-life hit, physical spell critical, armour break or warcry changes subsequent stun buildup. A riposte requires an existing Parried debuff. The model checks an incoming melee hit during the first 300 ms of a flagged parry action. Automatic equipment grants, animation timing and the exact guard window still need live validation.
- Incisions stack on the target until bleeding spends them. A supported freeze can instead store additional life loss. The next eligible damage can spend this pool without increasing the stun damage or crossing a protected boss threshold. A frozen kill can create a chilled area using overkill.
- Native melee wind stacks use pre-defence physical damage and release after two seconds. Slicing attacks and delayed wind kills can award dismemberment effects once. The bladed-weapon condition checks the attacking hand separately from socket eligibility. Chunks use a delayed area hit near an eligible target or a radial fallback. Bounces and visual effects are unverified.
- Knockback advances over walkable cells and checks obstacles. It stops against pin and skips bosses. The default five-unit distance, interpolation and instantaneous relocation are server approximations. Barbs needs an actual thorns retaliation. Volatility uses a refreshed fuse and a timed bonus after the self-hit.
- Active Spirit reservations govern thorns, Mysticism, minion damage while missing mana and shorter incoming ailments. A deactivated slot contributes nothing to later hits. Triggered, minion and bespoke skill paths may lack individual events even where socket stats are mapped.

## Paid effects, attached pulses and persistent supports

- Garukhan's Resolve checks the combo minimum before charging for an attack. Strike hits build the receiving skill's counter, including an extra stack on a successful Practiced Combo roll. The counter expires after six seconds and is consumed on use. When integrating a general finisher implementation, keep one counter per skill.

- Mana Burst tests full mana before payment and requires an actual mana debit. Mana Flare uses the critical hit position. Both spend one quarter of current mana for the fire pulse. Blood Nova uses current life on an attack hit. Its blood ground is still missing.
- Bone Shrapnel checks the pin at death, including culls, and models a physical burst based on 25% of maximum life. Eonyr's Thunder belongs to the electrocution that applied it. Secondary damage goes through mitigation and cannot recursively proc the same support.
- Static Shocks has its own attack and spell ranges and replaces the old pulse schedule on refresh. A Shocking Rift requires enough nearby shocked or electrocuted targets outside existing rifts. Only shock is consumed. The five pulses ramp in damage. The pull uses an estimated distance on the walk grid. Flame Pillar consumes remaining ignite damage and schedules a delayed area hit at the last position.
- Ancestral strikes reuse paid hit data twice at estimated intervals. The block condition uses a four-second window. Tear repeats existing persistent life recovery, flask, charge and charm handlers. Its standalone test checks charges without requiring the separate on-kill mana changes. Experience, drops and quest events still run once. Commiserate checks matching player ailments before removing them. Shatter Fang currently benefits the player only.
- Persistent supports use funded bonuses. Entering presence starts a timed intimidation. Staying inside never refreshes it. Atmospheric Mana only waives a spell cost when mana is insufficient in the low-mana window. Seraph's Heart rolls once per incoming hit under combat rules.
- Presentation is tracked separately. Pin art, terrain attachments, overload range and movement penalties go into the granted skill record using one-based keys from the selected build. Movement penalties are combined multiplicatively. Client rendering, movement prediction and walking latency are unverified. The generic spell chain and native attack projectile paths do not cover every bespoke skill behaviour.
- Other approximations include the shared flare cooldown, projectile speed as a separate damage multiplier, trigger targeting, the 20-second culling window, and a single-player simulation. Consult the [Bone Shrapnel description](https://poe2dat.com/en/gems/bone-shrapnel), [Eonyr's Thunder change history](https://poecaddy.com/patch-notes/changes/skill/eonyrs-thunder), [Sevira's Devotion](https://poe2db.tw/us/Seviras_Devotion) and [Primed for Electrocution](https://poe2db.tw/us/Primed_for_Electrocution) alongside the build's own descriptions.

## Local data

- Regenerate the local gem table to populate the optional per-level, per-set `spellCrit` field from `SpellCritChance` in hundredths of a percent. Older tables load with zero for missing bases. The simulator never substitutes an attack chance for a missing spell chance.

Run the existing private [data generation steps](poe2-1.0.md#generate-a-private-trial-dataset) for the selected build. Refresh the gems file with `python -B scripts/re/poe2/gems.py` in the private staging checkout. Keep generated files outside Git.

- The optional `triggerDamage` section maps a child effect ID and gem level to attack basis points or a resolved spell damage range. Regenerate it for Dismember, Concussive Runes, Bone Spire, Static Shocks, Shocking Rift and Lightning Burst. Missing levels produce no child hit. The primary skill still uses its original data.
- The optional `supportRecordKeys` map comes from the same build as the skills. Old tables remain readable. Missing keys leave diagnostics visible and emit no extra field.
- Shockwave Totem, Siege Ballista, Artillery Ballista and Dark Effigy read the child combat record under `totem` at the corresponding level. Placement also needs a matching monster variety and level. Older files without these entries cannot supply those attacks.
- Saves and the installed game require no migration for this change.

## Verification

Run `dotnet test tests/GameServer.Core.Tests -c Release --filter FullyQualifiedName~SkillSupportRegressionTests` for synthetic encounters. Repeat under both profiles and run the [full offline checks](../GettingStarted.md#offline-checks). The data tests in `scripts/re/poe2/test_gems.py` cover missing and reordered child stats.

The simulator uses a shared visited set for ignites and samples contact periodically. Chain targets resolve in one scheduled action. Projectile travel, visual effects, controller input, monster behaviour and client timing still require live comparison. A parsed field alone does not establish gameplay parity.
