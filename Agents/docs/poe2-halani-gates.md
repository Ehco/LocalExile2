# The Halani Gates: switches and progression (PoE2 1.0)

What the client's files say about the three gates of The Halani Gates (G2_3), in which order they open, and what the
server does today. Build 27491293, 12 generated levels (seeds 1–12, both directions of the level). Nothing here has been
seen in a live client. [Act 1 and 2 steps](poe2-quests-act1-2.md) has the whole quest.

## What a level places

Types are under `Metadata/QuestObjects/Four_Act2/`. Every level has one of each.

| Object | Room | What its `.ot` says |
|---|---|---|
| `Gates_Switch` ("Gate Mechanism") | `bridge_1` | clickable (InteractionAction); state `activated`, kept by checkpoints |
| `Gates_BlockerDoor` | `bridge_1` | TriggerableBlockage, `start_blocked`; Transitionable plays its opening |
| `Gates_Gate1` | `bridge_1` | state `open`; Transitionable plays its opening; not blocking |
| `Gates_Switch2` ("Gate Mechanism") | `bridge_2` | as `Gates_Switch`, but **no InteractionAction**: the player cannot use it |
| `Gates_BlockerDoor` | `bridge_2` | as the first |
| `Gates_Gate2` | `bridge_2` | as `Gates_Gate1`; `open` 1 also renames the sectors `gate` to `gate_clear` |
| `G2_3_Gate3Trigger` (a named point) | `boss_endcap` | server only, not sent |
| `Gates_Gate3` | `boss_endcap` | as `Gates_Gate1` |
| `Gates_MovingCaravan/*` | `caravan_start` | states `Gate1`, `Gate2`, `Gate3`, `walking` |

`bridge_1` and `bridge_2` have `_reverse` variants. Each has four spawners (`SpawnerEncounter1_1`, `SpawnerEncounter2_1`).

## What closes the way

The three gates span the caravan's road, which the player's ground does not enter: they never close the player's way. The
two blocker doors do. Each stands on the only bridge, 17 cells wide. Closing that row of cells gives, from the waypoint
and the same in all 12 levels:

| Closed | Switch 1 | Switch 2 | Jamanra's arena |
|---|---|---|---|
| none (the server today) | reached | reached | reached |
| door 1 | reached | no | no |
| door 2 | reached | reached | no |
| both (a new instance) | reached | no | no |

So the terrain alone orders the first two: switch 2 cannot be reached before door 1 opens, nor the arena before door 2.
Nothing on the ground closes the way at the third gate.

## The order

QuestStates' tracker steps (a later step is tested first, so the furthest flag wins):

| Row | Needs | Message |
|---|---|---|
| 147 | Visited-G2_3 (entering) | Assist Asala in opening the Gates |
| 146 | G2_3FirstGateOpened | Open the second Gate |
| 145 | G2_3SecondGateOpened | Open the third Gate |
| 144 | G2_3ThirdGateBrokenSeen | Press on with Asala: "The third Gate mechanism has been destroyed." |
| 143 | OpenTheDesertGatesSeenBoss | Defeat Jamanra |
| 142 | DesertSandstormSeen | Return to the Caravan |

| State | Condition | How sure |
|---|---|---|
| First gate opened | the player uses `Gates_Switch`; door 1 opens | supported: it is the only clickable one, and door 1 closes everything past it. That door 1 opens with this gate, and when (the four spawners suggest a fight first), is not stated |
| Second gate opened | Asala works `Gates_Switch2`; door 2 opens | supported: it is not clickable, her monster has the skill `EASAsalaGateCrankPush`, which puts her on its target, and her lines go FirstGateOpen, SecondGateReached, SecondGateOpened. What makes her start is not stated |
| Third gate broken | coming near `G2_3_Gate3Trigger` | inferred from the name and the place of the point. Its radius is not stated. No level has a third switch |

No NPCTalk row reads or sets any of the three flags, and no client file names what sets them. They only move the tracker.

## Repeated and out of order

- **Repeated.** `activated` is a checkpoint state without an event back to 0, so a used switch stays used. The flags are a
  set: setting one again changes nothing.
- **Out of order.** With SecondGateOpened but not FirstGateOpened the tracker still asks for the third gate, as the
  furthest step wins. By the ground this can only happen to a character brought past door 1, by a party or a checkpoint.
- **No gate flag at all** (the server today). Jamanra can be fought at once, and his fight and death set the same flags.
  The sandstorm and Zarka's steps after it need none of the gate flags.

## Before serving them

- The doors must open together with their switch. A door that is served without its switch closes the act.
- The server's quest blockers (`Poe2QuestBlocking`) follow quest flags. The doors use TriggerableBlockage, which the server
  does not write, and their state belongs to the instance: a returning character with FirstGateOpened still finds a new
  instance's door 1 closed.
- Asala must be able to reach switch 2, or the server must open the second gate in another way and mark it as its own.

## Still open

1. When each door opens: at the click, or once the spawners' monsters are dead.
2. What starts Asala at switch 2, and what happens if the player has not summoned her (`2_3/Objects/SummonAsala`).
3. The radius of `G2_3_Gate3Trigger`, and whether it also starts the caravan's `Gate3`.
4. Who sets LockedGateSeen besides Risu: G2_3a has a server-only `LockedGateProximityTrigger`.

A live check that would settle 1 to 3: enter a new instance, note the door's collision before and after the first click and
after the last monster, walk to switch 2 with and without Asala, then approach the third gate slowly.

## Tests

- `RealWorldPoe2TestsGates` (private stage): the placement and the table under "What closes the way", in four levels.
- `Act2And3QuestsPoe2TestsGates`: Jamanra's flags with none, one, an out-of-order one and all of the gate flags.
