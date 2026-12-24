# Dodge roll distance

How far a dodge roll goes when something changes its distance, and what the server sends for it (COMBAT-08). Read from the
tables and the Steam client of build 27491293 without running it. Nothing here has been tried with a live client. The roll
itself, its path and its speed are in the notes of `InstanceSessionPoe2.Dodge.cs`.

## The client's rule

When the roll starts, `0x141df6ac0` reads `dodge_roll_travel_distance` from the stats of the roll's action (on the earlier
build, its skill record's over the player's) and multiplies it by √(1 + `movement_velocity_+permyriad` / 10000). The result is cut to a whole
number of cells, and a roll is at least 10.

`dodge_roll_travel_distance` is a virtual stat. The client's function for it (`0x142822e80`) adds three parts:

| Part | Stat | When |
|---|---|---|
| Base | `dodge_roll_base_travel_distance` | always; the roll's own stat set has 46 |
| Recent | `dodge_roll_travel_distance_+_if_dodge_rolled_recently` or `…_if_not_dodge_rolled_recently` | by `have_dodge_rolled_recently`; one of the two, never both |
| Surrounded | `dodge_roll_travel_distance_+_while_surrounded` | by `virtual_is_surrounded` |

- **Recently** is the past 4 seconds (`KeywordPopups`). `have_dodge_rolled_recently` comes from an invisible buff of that name.
- **Surrounded** (`0x142802290`, `0x1428023a0`): `always_is_surrounded`, or `number_of_enemies_surroundering` at or above the
  number needed. That is 5 (`GameConstants` `BaseRequiredEnemiesToBeConsideredSurrounded`) plus
  `required_enemies_to_be_considered_surrounded_offset`, at least 1. The enemies counted are those within 3 metres
  (`KeywordPopups`).

What gives these stats:

| Source | Stats |
|---|---|
| `AbyssModBootsAmanamuSuffixDodgeRollDistance` | base +1 to +2 |
| `TimeInfluenceDodgeRoll1` and `2` | base +3 to +5 |
| The rune `RuneOfTheAncients16` in boots | base +3 |
| `UniqueDodgeRollDistance1` | base +10 |
| `UniqueLioneyeDodgeRoll1` | +20 when not recent, −10 when recent |
| The passive Tactical Retreat | +5 while surrounded |
| `UniqueLessEnemiesToBeSurrounded1` | 2 to 4 enemies fewer |

## What the server does

The client's action does not add the parts up itself, so the server sends the sum. `InstanceSessionPoe2.RollTravel` works it
out when a roll starts, from the allocated passives and the worn items. If the roll's skill record has another distance, the
record goes out again before the roll's `0x1c8`, in the same reply. The walk estimate uses the same number, with the movement
speed on top of it once.

| Roll, with +20 when not recent and −10 when recent | Record | Cells |
|---|---|---|
| The first | base 46, travel 66 | 66 |
| Again within 4 seconds | base 46, travel 36 | 36 |
| Again 4 seconds or more after the last one | base 46, travel 66 | 66 |

A character without any of these stats rolls 46 cells as before and is sent nothing more.

## Not verified, or ours

- When the four seconds begin is not in the client: the buff comes from the server. Here they begin with the roll.
- The distance to an enemy is taken from its centre to the player's.
- That a roll in its last 100 ms can have its record replaced under it follows from the code: the action holds its stats by a
  counted reference (`0x141c175b0`). The record update itself is the one a weapon swap uses.
- The skill's tooltip shows the distance of the last roll until the next one.
- A roll in the last area does not count as recent in the next.
- `dodge_roll_speed_+%`, the buffs that grant distance (Cast on Dodge Roll and two others) and the other effects of being
  surrounded or of a recent roll are not applied.
