# Weapon quality checks (ITEM-05)

Server and item serialization checks, 24 December 2026, PoE2 1.0, Steam data build 27643583. The [existing armour and sword results](poe2-1.0.md#equipment-quality-item-05) cover quality gains and reloads. The [graphical client check](#graphical-client-check) covers the tooltip and the displayed value.

## Private catalogue check

A local probe read individual rows of `item-types.json` from the [private stage](poe2-1.0.md#generate-a-private-trial-dataset). It kept repeated base IDs separate. It used `Poe2Items.Create` with item level 90, each of the four rarity flags and starting quality 0 or 19. These combinations test server rules, including synthetic rarity combinations that may never drop.

| Target rows | Count | Accepted | Refused |
| --- | ---: | --- | --- |
| Weapon component, including 40 warstaves | 448 | Blacksmith's Whetstone | Arcanist's Etcher |
| Wand, Staff or Sceptre class | 20, 20, 16 | Arcanist's Etcher | Blacksmith's Whetstone |

For each case the probe called `Poe2Crafting.Apply` with both currencies. From zero the server applied 5, 2, 1 and 1 points for normal, magic, rare and unique. From 19 each ended at 20 and refused another use. These gains remain provisional. No target accepted both currencies.

For the 502 supported rows, comparing the item payloads before and after each accepted use found one changed byte containing the expected quality in all 4,016 comparisons. Two Energy Blade rows include the unsupported `Transformed` component. Their crafting rules ran but serialization was excluded.

## Craft, exit and reconnect

A local test driver connected to separate Auth and Gateway processes on loopback with the 1.0 profile and data from Steam build 27643583. It used a disposable character, a local catalogue containing Echo of Kalandra and five item-level 90 swords. It compared the inventory updates, saved items and the bytes sent on the next login.

| Sword | Starting quality | After one Whetstone | After reconnect |
| --- | ---: | ---: | ---: |
| Normal | 0 | 5 | 5 |
| Magic | 0 | 2 | 2 |
| Rare | 0 | 1 | 1 |
| Echo of Kalandra | 0 | 1 | 1 |
| Normal near the cap | 19 | 20 | 20 |

Only the quality byte changed on each sword. An Armourer's Scrap on a sword and another Whetstone at the cap both failed without spending currency. Five of ten Whetstones and all four Scraps remained. The unique retained its name and modifiers. Three unsupported omens stayed in the save through both logins. This replay did not look at the client. It does not establish an omen indicator; the [omen check](poe2-client-messages.md#omens-in-the-inventory-item-09) does.

To exercise the race, hold a write lock on a **disposable** save for 800 ms, perform the five uses in quick succession, and request character selection immediately. Before the fix, Gateway closed the connection while the lock was held. A second login can invalidate the first session's pending writes. Gateway now stops the frame loop and waits for queued inventory and Atlas writes before closing the connection. The first independent SQLite read after disconnect showed all five changes, and every item matched on re-entry.

[Exit tests](../../tests/GameServer.Gateway.Tests/Poe2InventorySavesTests.cs) check both successful and rejected writes queued by a final frame. The [shutdown tests](../../tests/GameServer.Gateway.Tests/Poe2GatewaySessionsTests.cs) cover a separate risk. Stopping Gateway during the same SQLite delay previously left only the first sword upgraded, with nine Whetstones remaining. After the change all five changes persisted with five Whetstones left. A normal Gateway stop now waits up to eight seconds for all active sessions together, then reports a timeout and returns a failure code if work remains. Keep Auth running until Gateway has stopped.

Waiting cannot recover a write that Auth rejects. Abrupt process termination and independent saves such as quest flags are outside this guarantee.

## Graphical client check

Contributor run on 24 December 2026 at `27b96f37`, client 1.0.0c, Steam build 27491293, with server data generated from that same build. The client was a local copy in standalone mode with a local password account, in a network namespace with loopback only. The Steam ticket login is not covered. Mouse input was scripted. The items were written into a disposable save. All five are item level 90 two-handed swords: four with the Corroded Longsword base and Echo of Kalandra.

| Sword | Quality shown and saved before | Shown and saved after one Whetstone | Physical damage shown | After restarting servers and client |
| --- | ---: | ---: | --- | ---: |
| Normal | none | +5% | 9–14 to 9–15 | +5% |
| Magic | none | +2% | 9–14, unchanged by rounding | +2% |
| Rare | none | +1% | 11–19, unchanged by rounding | +1% |
| Echo of Kalandra | none | +1% | 160–298 to 162–300 | +1% |
| Normal near the cap | +19% | +20% | 11–17, unchanged by rounding | +20% |

The save was read after each use. Each accepted use took one Whetstone, ten down to five.

- **At the cap:** another Whetstone on the +20% sword showed "Item already at max quality." and left the sword and the five Whetstones as they were.
- **Incompatible currency:** an Armourer's Scrap on the normal sword changed nothing, showed no message and left all four Scraps.

**Stated gain: none.** The Whetstone's text is "Improves the quality of a martial weapon", without a number. The client's explanation of Quality gives "up to a default maximum of 20%" and "Martial Weapons gain 1% more Physical damage per Quality". This confirms the cap for these items. The gains of 5, 2, 1 and 1 come from the server, so the client showing them does not confirm the official amounts. They remain provisional.

The client on build 27643583 was not tested.

## Regressions

[CraftingPoe2TestsQuality](../../tests/GameServer.Core.Tests/CraftingPoe2TestsQuality.cs) covers the inventory message, stack sizes, save and reload for five weapon categories at the cap. A staff takes an Etcher. A warstaff takes a Whetstone.

The 1.0 `ClientStrings.ItemErrorInAsyncTrade` rule disallows modifying a listed item. Previously, using an Etcher on a listed wand or taking an Etcher from a listed stack changed both entries. The session now refuses either operation before consuming currency or saving. Withdraw the listing before crafting with it.
