# Roadmap: Stash

Part of the [Roadmap](../Roadmap.md); what already works in this area is in
[status/stash.md](../status/stash.md).
Items keep the Roadmap's priority groups, and are in rough priority order within each group.

## 1. Quality of life

Delve slot bounds, empty resonator socket layouts and stackable migration are implemented;
verify the corrected fossil/resonator presentation in the real client (18-stash.md).

### Stash: tab settings and the other special tabs

- **Known:** the stash opens on the last tab, tabs load and items move by click and Ctrl + click
  ([18](../docs/protocol/18-stash.md)); special tabs hold only their own items, the currency, essence and fragment
  tabs each item in its slot, and affinities (0xd3) are saved (18 §7).
  Currency stack limits follow the extracted table; lifeforce merging to 50 000 is verified in the real client.
  Switching to a loaded tab sends nothing to the server.
- **Start:** check live that the affinity window closes on S→C 0x136;
  tab rename / colour (0xd2), order (0xcc) and folders (0xd1); the unique and map tabs (their layouts:
  UniqueStashLayout / UniqueStashTypes, MapStashSpecialSubStashGroup / MapStashUniqueMapInfo), which `/item_tab`
  also needs. The divination and gem tabs show items (18 §7).
- **Done when:** tab settings are kept and every special tab takes its items as the real one does.

### PoE2: special stash tabs (Steam build 26744644)

- **Known:** every PoE2 tab type the shop sells can be bought (ShopItemToStashId), renamed and recoloured; the
  slotted tabs' slots and the special tabs' affinities come from the data (PORTING-POE2.md wave 57, per-type table);
  stash folders work (wave 53). None of the special pages is seen live.
- **Start:** check each special page live (the slot columns are the client's, checked statically; how the Gem and
  Flask pages arrange their items); the Map and Unique sub-stashes and the slot stack split live (the "To check live"
  list of PORTING-POE2.md "Special stash tabs"); renaming a Map page (`0xed` / `0xee` with the u64); whether the
  Fragment, Breach, Relic and Augment pages want sub-stash records too (their `GenerateExpectedSubStashKeys`); which
  tab an "Upgrade to Premium" purchase targets; the Merchant's tab
  live in the async trade stash (`/merchant`) with wave 109's listing and sale (`0x1bc`, `0x1bb`, `0x2e1`), then the
  Earnings tab (the seller's currency page `0x140ca8b80` listens to the main inventory set, `0x140caa640`: which
  inventory it shows is open) and the Sales History button's own request, if any; save the tab order
  C→S `0xec` (decoded and kept per session, wave 87); the flag message `0xef`.
- **Done when:** every PoE2 tab type can be bought and used, and tabs can be reordered.

### Special-tab crafting follow-up

Lifeforce limits and Delve equipment cells are implemented ([18](../docs/protocol/18-stash.md)).
Currency-tab limits now follow the extracted item data instead of the u16 wire maximum.
