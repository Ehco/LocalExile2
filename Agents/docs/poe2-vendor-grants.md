# Granted skills and vendor prices (TRADE-02)

## Installation check

The private 1.0 stage for Steam build 27643583 was checked on 24 December 2026. To repeat the comparison, generate [client tables](poe2-1.0.md#compare-quest-and-skill-data-with-the-client) and match each `ItemInherentSkills.BaseItemType` to `item-types.json` by row. A base has a candidate price if any of its `SkillsGranted` entries matches `GoldInherentSkillPricesPerLevel.Skill`. Both reference `SkillGems` rows. Matching by the effect ID or the weapon's item level would mix different keys.

| Staged base class | At least one matching skill price | No match |
| --- | ---: | ---: |
| Wand | 12 | 3 |
| Staff | 13 | 5 |
| Sceptre | 14 | 2 |
| Trap tool | 0 | 4 |
| Amulet | 0 | 3 |

56 of 58 base rows are present in the generated item catalogue. The price table has 600 distinct pairs covering 30 skills at levels 1–20. Of those skills, 29 appear in the inherent grants. Withered Wand's Chaos Bolt has a price row at each of those levels. Frigid Wand's Shard of Winter has none. Echo of Kalandra's nested Reflection also has none.

## Server comparison

[ShopPoe2TestsGems](../../tests/GameServer.Core.Tests/ShopPoe2TestsGems.cs) compares otherwise identical synthetic weapons at item level 50 and zero quality. It reads the outgoing gold stack, checks the credited balance and compares the buyback price.

| Control | Base gold | Unique bonus | Quoted | Paid | Buyback |
| --- | ---: | ---: | ---: | ---: | ---: |
| Normal | 400 | 0 | 44 | 44 | 44 |
| Same base with a granted spell | 400 | 0 | 44 | 44 | 44 |
| Named unique with the grant | 400 | 1,000 | 154 | 154 | 154 |

A capacity check exposed a separate loss. When the wallet could take only 43 gold, the server still removed the 44-gold item and credited 43. Quick sales, held sales and the offer window now keep the item if the full quote cannot fit. Exactly 44 free still succeeds.

## Client rule and observation

The sale value was read in client build 27491293 (1.0.0c): the sale price is at `0x142b943d0`, the item value at `0x142b93bd0` and its base at `0x142b935f0`. For an item that is not itself a gem, the client takes the first item of the first nested list in the Mods component, which is where the server writes `InherentSkill`. It looks up that skill's `SkillGems` row and the nested item's own level in `GoldInherentSkillPricesPerLevel` and adds an exact match to the `GoldBaseTypePrices` cost. The sum is the base for everything after it: rarity multipliers, percentage modifiers, a unique's own price and quality.

- The nested skill's level counts. The weapon's item level does not.
- A grant definition without a nested item adds nothing, and neither does a skill without a price row.
- An unidentified item carries no nested skill on the wire, so its quote has no such term.

`gems.py` writes the price rows to `gems.json` as `inherentGold`, and `Poe2Shops.ItemValue` applies them. An older `gems.json` without the field leaves the term at zero, so regenerate it.

On 25 December 2026 the same client build was run on closed loopback with a disposable save. A test-only server build attached a nested skill to backpack wands. The offer is the client's own tooltip price in Una's window and the credit is the change in saved gold after each sale. Both wand bases cost 10 gold.

| Wand | Item level | Displayed skill | Quality | State | Offer | Credited |
| --- | ---: | --- | ---: | --- | ---: | ---: |
| Withered | 50 | none | 0 | Normal | 1 | 1 |
| Withered | 80 | Chaos Bolt 10 | 0 | Normal | 120 | 120 |
| Withered | 1 | Chaos Bolt 11 | 0 | Normal | 144 | 144 |
| Withered | 50 | Chaos Bolt 8 | 20 | Normal | 97 | 97 |
| Withered | 50 | Chaos Bolt 2 | 0 | Magic, one modifier | 47 | 47 |
| Withered | 50 | Chaos Bolt 4 | 0 | Rare, identified, no modifiers | 48 | 48 |
| Withered | 50 | Chaos Bolt 7 | 0 | Rare, identified, two modifiers | 290 | 290 |
| Withered | 50 | hidden | 0 | Rare, unidentified | 6 | 6 |
| Withered | 50 | Chaos Bolt 6 | 0 | Unique, named Taryn's Shiver (price 18,309) | 2,068 | 2,068 |
| Frigid | 50 | Shard of Winter 3, no price row | 0 | Normal | 1 | 1 |

The unique's quote is (10 + 483 + 18,309) × 0.11, so its bonus is counted once. That name was placed on a wand base only to get a priced unique with a priced skill; it is not a real item combination.

## Limits

The server attaches a nested skill only to Echo of Kalandra, whose Reflection has no price row. Ordinary granted weapons still go to the client without one, so today no item from the server changes price and both sides agree on the lower quote. When those weapons start to carry their skill, the price follows without another change. The client rule and quotes come from build 27491293; build 27643583 was compared only by its tables.
