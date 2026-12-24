# Sailing to the Act 4 islands (PoE2 1.0)

How a character gets from Kingsmarch (`G4_town`) to an island and back: what the client's files say, and what the server
does with `Game_POE2_LATER_ACTS=1`. The example is the Isle of Kin (`G4_1_1`). Build 27491293, generated levels, a private
stage. Nothing here has been seen in a live client.

## The route in the files

The steps of the quest The Search (QuestStates), each with the flag it needs:

| Tracker | Flag | What sets it |
|---|---|---|
| Talk to Doryani | `Visited-G4_Town` | entering Kingsmarch |
| Take the Boat Charter from Rog | `AlvaKingsmarchCharterGiveSeen` | Alva's talk |
| Talk to Makoru: "Speak to Makoru to hire her ship." | `BoatCharterHeld` | the Boat Charter, a quest reward of Rog or Alva |
| Set Sail: "Pick an island and set sail." | `MakoruSetSail` | Makoru's "Introduction" (NPCTalk 719, needs `BoatCharterHeld`), the only row that sets it. It opens the World panel on Act 4 |
| Explore the Islands | `MakoruHaveSetSail` | not in NPCTalk |

After that:

1. Makoru's "Set Sail" (NPCTalk 716, needs `MakoruSetSail`) opens the same panel. The player picks an island's pin.
2. The client adds the area `G4_ship` to the islands with a row boat (ShipPlugin, PORTING-POE2.md wave 100). Rhodri on the
   ship offers "Travel to Shore", the ruleset event `rowtoshore`.
3. The boat goes from `RowBoatStart` to `RowBoatEnd`, both in the island's entrance room.
4. Rhodri or Kanu by the landed boat offer "Return to Ship", the ruleset event `returntoboat`. There the panel picks the next
   place. All of these options are hidden while `SettingSail` is set.

## Conditions of each island

`RequiredFlags` is the area's own column in WorldAreas. The pin columns are MapPins': the panel shows a pin once
`QuestFlags1` is set, and as visited with `QuestFlags2` (the area's own visit).

| Island | RequiredFlags | Pin shown after |
|---|---|---|
| `G4_1_1` Isle of Kin, `G4_2_1`, `G4_3_1`, `G4_5_1`, `G4_7`, `G4_8a`, `G4_11_1a` | `MakoruSetSail` | `Visited-G4_Town` |
| `G4_9_` Isle of Decay, `G4_14` Brinerot Cove | `MakoruSetSail` | they have no pin |
| `G4_4_1` Eye of Hinekora | `KaruiElderFreed` | `G4AscendancyIslandRevealed` or its visit |
| `G4_8b` Arastas, later | `G4CaptainSpearPiecesAcquiredSeen` | the same flag |
| `G4_11_1b` Ngakanu, later | `ExcavationHoodedMentorWeaponForged` | the same flag |
| `G4_13` Plunder's Point | `Act4TreasureMapsTurnedIn4` | the same flag |

So the pin of the Isle of Kin shows before Makoru has set sail. Whether the client then lets it be clicked, and what the
official server answers, is not known.

## Three characters

All stand in Kingsmarch and click the Isle of Kin's pin (C→S `0x5b`).

| Character | Flags | In the files | The server | Return |
|---|---|---|---|---|
| New to the port | `Visited-G4_Town` | not yet: `MakoruSetSail` is missing | travels. Entering the isle grants `MakoruSetSail` | Kingsmarch's pin, from anywhere on the isle |
| Makoru has set sail | and `MakoruSetSail` | travels | travels | the same |
| Has been there | and `Visited-G4_1_1` | travels | travels, by the port's connection, or by the isle's waypoint if the character has it | the same |

- The return works because a town's waypoint is active from the first visit. The player appears by the port's waypoint.
- Refused: an area the port has no connection to (`G4_1_2`, the Volcanic Warrens behind the isle), an island from another
  island, the Warrens from the isle (they are reached on foot), the isle from Act 1's camp. With its waypoint a pin works from anywhere.
- WorldAreas says that the islands have a waypoint, but the levels with a row boat place none. Nothing on the ground
  activates it there.

**The condition is not asked for (ours).** With it no character could reach an island today:

- Rog and Alva are not among the objects served by default (their layouts have not been seen live), so nobody gives the
  charter. `Game_POE2_LATER_OBJECTS=all` serves them.
- Makoru is served, but on the ship's deck, which is ground of its own. No walk from the port reaches it, and the server
  has no way on board.

Ask for `RequiredFlags` once both work, or once a live client shows what a pin does without the flag.

## Landing

The server has no ship: a player appears on the island at once. Without an exit back to the port that was by the first
exit, which on the Isle of Kin leads on to the Volcanic Warrens at the far end (seed 1: (1177, 1826), with the boat at
(825, 649)). Now it is on the ground next to `RowBoatEnd`. In every level tried the island's checkpoints and exits can be
reached from there. A player who comes back on foot from the area behind still appears by that exit.

| Way in | Islands |
|---|---|
| `RowBoatEnd` | `G4_1_1`, `G4_2_1`, `G4_3_1`, `G4_7`, `G4_11_1a`, `G4_11_1b`, `G4_14` |
| the ship's `WaypointBoat` or a waypoint | `G4_5_1`, `G4_8a`, `G4_8b` |
| an exit the server takes for the way to the port (not checked) | `G4_4_1`, `G4_9_`, `G4_13` |

## Visits that were none

Entering Kingsmarch granted the visits of the islands that connect to it alone (`G4_6`, `G4_7`, `G4_8a`, `G4_9_`,
`G4_11_1a`, `G4_13`, `G4_14`) and of its hideout. A new character had Explore Shrike Island, Explore Arastas and Explore
Ngakanu in the tracker, and those pins as visited. Kingsmarch now grants none of them, as the towns of Acts 2 and 3 do. A
visit that is already saved stays.

## Not supported

- The ship: `G4_ship`, boarding in the port, "Travel to Shore" and "Return to Ship". The option is offered on the isle and
  does nothing.
- `SettingSail`, `MakoruHaveSetSail` and the crew's lines on the way.
- Sailing from one island to another.

## Tests

- `LaterActsPoe2TestsIslands` (Core): the three characters, the refused pins, the visits, the landing.
- `LaterActsPoe2TestsIslands` (Gateway): the isle entered from the port, by its waypoint, at a login and on foot.
- `RealWorldPoe2TestsIslands` (Gateway, needs a private stage made with `install_data.py --later-acts`): seven islands'
  landings, the return, Makoru's deck, "Return to Ship" and the tracker.
