# Weapon quality checks (ITEM-05)

Server and item serialization checks, 24 December 2026, PoE2 1.0, Steam data build 27643583. The [existing armour and sword results](poe2-1.0.md#equipment-quality-item-05) cover quality gains and reloads. The client tooltip and the displayed value still need direct observation.

## Private catalogue check

A local probe read individual rows of `item-types.json` from the [private stage](poe2-1.0.md#generate-a-private-trial-dataset). It kept repeated base IDs separate. It used `Poe2Items.Create` with item level 90, each of the four rarity flags and starting quality 0 or 19. These combinations test server rules, including synthetic rarity combinations that may never drop.

| Target rows | Count | Accepted | Refused |
| --- | ---: | --- | --- |
| Weapon component, including 40 warstaves | 448 | Blacksmith's Whetstone | Arcanist's Etcher |
| Wand, Staff or Sceptre class | 20, 20, 16 | Arcanist's Etcher | Blacksmith's Whetstone |

For each case the probe called `Poe2Crafting.Apply` with both currencies. From zero the server applied 5, 2, 1 and 1 points for normal, magic, rare and unique. From 19 each ended at 20 and refused another use. These gains remain provisional. No target accepted both currencies.

For the 502 supported rows, comparing the item payloads before and after each accepted use found one changed byte containing the expected quality in all 4,016 comparisons. Two Energy Blade rows include the unsupported `Transformed` component. Their crafting rules ran but serialization was excluded.

## Regressions

[CraftingPoe2TestsQuality](../../tests/GameServer.Core.Tests/CraftingPoe2TestsQuality.cs) covers the inventory message, stack sizes, save and reload for five weapon categories at the cap. A staff takes an Etcher. A warstaff takes a Whetstone.

The 1.0 `ClientStrings.ItemErrorInAsyncTrade` rule disallows modifying a listed item. Previously, using an Etcher on a listed wand or taking an Etcher from a listed stack changed both entries. The session now refuses either operation before consuming currency or saving. Withdraw the listing before crafting with it.
