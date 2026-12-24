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

## What remains

The grant definition describes available levels. On this server the equipped spell uses the first level and the tested weapon carries no nested skill item. The current comparison measures the server only. A matching price row does not establish when the client applies it. Keep the formula unchanged until a matching 1.0 vendor observation identifies the effective nested skill level and the order of rarity and quality adjustments. Record the item level, displayed skill level, quality, name, identification state, offer and credited total, including a control without a matching price.
