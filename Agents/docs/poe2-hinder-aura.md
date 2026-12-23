# The Hinder aura on build 27491293

A rare monster can carry an aura that hinders the players near it. This is what the client and its tables say about
its reach and its slow, read without running the client, and what the server does with it.

## The modifier

| Table | Row | What it says |
|---|---|---|
| `Mods` | `MonsterHinderAura1` | a monster prefix from level 5, never on a magic monster, no stats, one template |
| `BuffTemplates` | 385 `MonsterHinderAura1` | `AuraRadius` 36, on enemies (`_4` is 3), arguments 6 and −30, buff `generic_buff_aura` |
| `GenericBuffAuras` | 6 | `hindered`: what the first argument picks |
| `BuffDefinitions` | 498 `hinder` | the debuff; its values are `hinder_movement_speed_+%_final` and `is_hindered` |
| `KeywordPopups` | `MonsterHinderAura1`, `Hinder` | 3.6 metres; 30 % slower movement unless something says otherwise |

The two sources agree on both numbers: 36 units are 3.6 metres (33.1 cells here), and −30 is the 30 %.
Other modifiers share `generic_buff_aura` with other arguments, for example a blinding aura, so the server knows this
one by its `Mods` Id.

## The slow

The client has the calculation of `movement_velocity_+permyriad` (`0xed`, function `0x14263d700`), the speed the player
walks at:

1. The slows multiply (`combined_movement_speed_+%_final_from_slows`, `0x1427fc470`). Hinder is one of 24.
2. The result is multiplied by 100 + `slow_potency_+%` (`0x1427929c0`) and cut to a whole percent (`0x1426411b8`). The
   potency is never under −100. It is −100 with `slows_have_no_potency_on_you`.
3. That multiplies the sum of the increases, a sprint's among them, and is rounded to a whole percent (`0x142641cd0`).
4. With `movement_speed_cannot_be_reduced_below_base` the result is at least 0.

| Player | Speed |
|---|---|
| nothing | −30 % |
| 10 % increased | 1.1 × 0.7: −23 % |
| sprinting | 1.5 × 0.7: +5 % |
| 50 % less slow potency | −15 % |

`immune_to_hinder` and `you_cannot_be_hindered` are only names in the client's tables. The server has to act on them.

## What the server does

- With `Game_POE2_MONSTER_MODS=1` a rare from level 5 can roll the aura. The other three enemy auras still cannot be
  rolled.
- Every frame it looks for a living bearer within the radius of the living player. The first one found is enough:
  several do not add up.
- When that changes, the player gets the debuff `hinder` (`0x1eb`) or loses it (`0x1ec`), and the whole stat list goes
  out again with the new `movement_velocity_+permyriad` (`0x1d3`), as for a sprint. The walk estimate changes at the
  same moment. So do the time a walk to a chest, an item or a person takes, and the length of a dodge roll.
- A level, a passive or a change of equipment sends the stat list too. The slow stays in it.
- The next area starts without it.

## Not known, or our choice

- Nothing here was seen in a live client. The client walks at the value it is sent (seen live for the player's own
  increase). I found no code that adds a debuff's values to the player's stats by itself. If there is some, the client
  would slow the player twice.
- The debuff ends as soon as the player is out of reach. The tables give the aura no lingering time, and the 4 seconds
  in the text are for a Hinder without its own duration.
- The distance is from the monster's centre to the player's cell.
- The conditional parts of the slow potency are not counted, except the sprint's: a charm used recently, a totem,
  no enemies close.
- The player's minions are not hindered.
- The ring round the monster (`BuffVisuals` 107) is not drawn: the server does not send the bearer its
  `generic_buff_aura`.
- A walk to a chest or a person that is under way when the slow begins or ends keeps its first arrival time.
