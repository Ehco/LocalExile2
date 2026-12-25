# What opens The Ziggurat Refuge

How a character earns the endgame hub (`G_Endgame_Town`) with `Game_POE2_ENDGAME=1` and without `Game_POE2_ENDGAME_OPEN`.
Traced on Steam build 27491293 in the game tables, generated levels and server sessions. Doryani's two options were
also tried in a graphical client of build 27643583 (standalone mode, isolated loopback network, disposable prepared character).

## The accepted flags

`Poe2Endgame.UnlockFlags` accepts any one of four:

| Flag | Where the tables use it | What gives it on the server |
|---|---|---|
| `DoryaniGoToZigguratEndgameSeen` | The hub's `RequiredFlags`; steps 1 and 7 of The Edge of Oblivion | **Doryani's "A Chance to Rebuild"** (NPCTalk row 2598, `Four_Act6/DoryaniEndgameTransition`), once it is heard. The only dialogue option that sets any of the four |
| `Visited-G_Endgame_Town` | The hub's `FlagOnEntered` | Entering the hub, so it keeps the hub open but cannot open it first |
| `EndGameAvailable` | `RequiredFlags` of 245 areas, none in the campaign; conditions of some options | Entering one of those areas; none is a campaign area |
| `EndGameEnabled` | Conditions of some options; the Endgame row of `Acts` | Nothing found |

The preset characters of `CharacterStartQuestState` also hold these flags. The server does not use them.

## The route

1. `G6_6_2` (Nexus of Nightmare) is the Beast's area. The generated level places Doryani there, and the default
   `Game_POE2_LATER_OBJECTS=live` serves him. `G6_7`, a transition area marked `[DNT]`, places him too.
2. His first option has no required flag. It sets `A6BeastDoryaniSpokenTo` and `DoryaniGoToZigguratEndgameSeen` when the talk is over.
3. His second option, "Travel to Utzaal", then closes the dialogue, sets `TravelledToEGZiggurat` and travels to the hub. `/atlas hub`
   travels too. The unlock flag is saved, so this also works after a reconnect.
4. The first visit sets `Visited-G_Endgame_Town`. The client shows the hub's pin on the Act 6 map of the World panel only from then on.
   Opened from a waypoint, the pin travels to the hub. The server would accept that travel before the visit, but the client offers no pin.

| Character | Hub |
|---|---|
| New, or in Act 4 | locked |
| Every campaign area entered, the Beast's flags held, Doryani not heard | locked |
| Doryani heard | open |
| The same after a reconnect, before and after the first visit | open |

## What still stops a normal character

The unlock works from Doryani on. On the campaign seeds a character cannot walk to him yet:

- No exit is created from `G6_1` to `G6_5`, from `G6_5` to `G6_6_1` or from `G6_6_1` to `G6_6_2`.
- The ground of `G6_6_2` is in separate parts joined by `PortalTransition` and other transitions the server does not create.
  Its waypoint and Doryani are in different parts.
- The Beast is not placed: its room points are `mapboss1` and `force:mapboss2`, and the server uses `mapboss`. `bosses.json` names no
  kill flag for it, so nothing sets `Beast_Killed`. The hub does not ask for that flag.
- The exit beside Doryani (`AreaTransitionEndgameTown`) is not created. "Travel to Utzaal" uses it in its script
  (`globals.endgame_transition.TriggerInteraction`); the server sends the player to the hub's waypoint instead.

His first option also has no condition for the Beast in the table. Whether the client hides him until the Beast is dead is not known.

## Repeat the check

`EndgamePoe2TestsUnlock` needs no private data. `RealWorldPoe2TestsHubUnlock` needs `LE2_STAGE` with the later NPCs: generate the
stage with `install_data.py --later-acts` (see [PoE2 1.0 development](poe2-1.0.md)).
