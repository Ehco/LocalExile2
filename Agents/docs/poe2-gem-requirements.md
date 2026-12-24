# Skill gem requirements

What level and attributes a skill gem asks for, where the client checks them, and what the server refuses while they are
short (SKILL-05). Read from the Steam client of build 27491293 without running it, and from its tables. Nothing here has
been tried with a live client.

## What a gem asks for

**Level.** `0x14290a450` takes the gem's own level, kept within the levels its item may have. It looks up the
`ItemExperiencePerLevel` row of the gem's `ItemExperienceType` and uses its `Level`. Where that is 0 it uses the
`ActorLevel` of the granted effect's `GrantedEffectsPerLevel` row, cut to a whole number.

| Gems | Character level needed |
|---|---|
| Regular (634 skill, 47 spirit) | 1, 3, 6, 10, 14, 18, 22, 26, 31, 36, 41, 46, 52, 58, 64, 66, 72, 78, 84, 90 at gem levels 1 to 20 |
| Fixed level (Cast on Melee Kill, Cast when Stunned, Cast on Death ...) | the regular level of that gem level: 26 at 8, 41 at 11, 58 at 14 |
| Supports, at support level 1 | mostly 1; 83 named ones (Bhatair's Vengeance ...) ask for 65 and 2 for 25 |

`gems.py` writes these pairs as `requiredLevels`.

**Attributes.** `0x14290c070` works each one out from that character level `L`, not from the gem's level, and the
`SkillGems` row's `StrengthRequirementPercent`, `DexterityRequirementPercent` or `IntelligenceRequirementPercent` `p`:

    floor((p / 100) ^ 0.9 × ((L − 3) × 1.7 + 5) + 0.5) + 4, and nothing when that is 7 or less

| Gem level | Character level | One attribute at 100 % | Two at 50 % |
|---|---|---|---|
| 2 | 3 | 9 | 0 |
| 5 | 14 | 28 | 17 |
| 10 | 36 | 65 | 37 |
| 15 | 64 | 113 | 62 |
| 20 | 90 | 157 | 86 |

poe2db's per-level tables of Spark, Rolling Slam (100 %) and Explosive Shot (50 % and 50 %) give the same numbers at every
level compared, among them the three where the sum ends in a half (18, 58 and 78). They print 4 at gem level 1, which the
client counts as nothing. A live session of 2026-11-29 had already shown 9 intelligence for a level 2 gem.

A support asks for 5 of the attribute of its colour, behind one flag that was not followed up. That is not added to the
requirement of the skill gem it is in.

**Modifiers.** `0x1429186a0` multiplies the attributes by `global_gem_attribute_requirements_+%` and
`global_item_attribute_requirements_+%` summed, then by a factor of a Gemling passive, and rounds again. `0x14210c9d0` compares them with the player's
`virtual_*_for_gem_requirements` stats, which the server sends. `can_fulfill_dexterity_requirements_with_intelligence` lets
intelligence stand in for dexterity. `ignore_gem_level_requirement`, `global_no_attribute_requirements` and
`global_skill_gems_no_attribute_requirements` switch checks off; no passive or item mod in the server's tables gives them.

## Where the client checks

- `0x14210b480` says whether an item can be used and gives an answer for each weapon set. A gem fails when its level, or
  the level of a gem in one of its sockets, is above the character's, or when an attribute is short in that set.
- `0x140536840` lists the reasons (`LevelRequirementError`, `StrRequirementError` ...). The skill panel shows such a list
  under `SkillPanelCannotUseSkillWarningTitle`.
- `0x1401a3470` is a different question: whether a gem could take its *next* level.
- `0x14213dc10` checks a support before it goes into a socket. For attributes it adds the support's 5 to
  `support_gem_strength_requirement` (`_dexterity_`, `_intelligence_`), the total of the supports in use, which comes from
  the server. This server does not send that total, so the client compares each support's 5 alone.

## What the server does

`InstanceSessionPoe2.GemUnusable` makes the same comparison with the stats the client was sent, for the weapon set in use.

| Action | While a requirement is short |
|---|---|
| Cut a gem, upgrade it, put a support in or take it out | allowed; no check of the client's that refuses it was found |
| Take off the item that gave the attribute, swap weapon sets | allowed; the gem, its supports, its place on the bar and the save do not change |
| Use the skill on the ground, on an object, on a breakable | refused: no answer, no mana, no cooldown |
| Go on holding it | the hold ends at the next swing, as if the button was let go; a channel gets its finish |
| A use waiting for the action in progress | refused when its turn comes |
| Echo of Kalandra's copy using it | it leaves the copy's skills |
| A persistent skill | goes off within half a second and gives its Spirit back; it comes back on with the requirement (ours) |

Everything works again as soon as the attribute or the level is back. Refusing the use instead of anything earlier follows
from the client, which keeps such a gem in its slot and marks it. How the game treats a persistent skill that is already
on was not found: switching it off like one whose Spirit no longer fits is this server's choice.

A `gems.json` written before `requiredLevels` refuses nothing. Run `scripts/re/poe2/gems.py` again to have the check.

## Not done

- The supports' attribute total is neither sent nor enforced, and what happens to supports already socketed when it is
  exceeded is unknown.
- Items' own requirements are still not checked (`Poe2ItemProperties.MeetsRequirements` has no caller).
- `all_attributes_+%` is not in the server's attributes, so it does not help with a requirement either.
