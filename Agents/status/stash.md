# Status: Stash

Part of [Status](../Status.md); what to build next in this area is in
[roadmap/stash.md](../roadmap/stash.md).

## Works (verified with the real client)

- Delve stash correction: publishes the native 41 × 4 inventory bounds;
  all fossil/resonator slots retain the 5000 limit.
  Empty legacy resonators migrate to stackable types with 1–4 independent yellow/orange Delve sockets.
  Automated layout/merge/reload coverage; confirmed working by the user in the real client.
  See protocol/18-stash.md.
- **Currency withdrawal (#249).** Ctrl + left click takes at most one normal inventory stack from the clicked slot;
  Ctrl + right click uses the separate `0xe3` bulk boolean to take as much of that stack as fits.
  Real-client/Gateway logs confirm bulk 0 takes 40 from 218, leaving 178;
  bulk 1 takes 178 as four stacks of 40 and one of 18.
  Automated tests cover quantity limits, existing-stack top-ups, partial/full inventory, rollback and save reloads.
- Stash: the Stash in Lioneye's Watch at (319, 272) opens the stash panel (S→C 0x7b kind 1) with the account's 11 tabs
  of the character's league (normal, premium, quad, currency, essence, fragment, map, flask, gem) from the tab list in
  S→C 0x21; each tab's contents come on the client's request (C→S 0xc7 → 0xc0 row 26 + 0xc8);
  items go into and out of tabs by click (0x28 / 0x2a) and Ctrl + click (C→S 0xe0 in, 0xe3 out, stacks onto stacks);
  special tabs hold only their own items (the map tab nothing yet), the currency, essence and fragment tabs each item
  in its own slot, from the game data's stash tables (18 §7);
  currency-tab limits come from `CurrencyItems.CurrencyTab_StackSize` (generally 10 000; lifeforce 50 000).
  Earlier real-client verification and Gateway logs show yellow lifeforce merging into one 50 000 stack in slot 99.
  Automated tests cover manual and quick merges, Harvest types, overflow and save reloads;
  Ctrl + click on currency goes to its affinity tab's slot (C→S 0xe1, live 2026-10-20) and a plain click on a currency
  slot picks up the stack; the tab settings' affinities (0xd3) are saved;
  the stash reopens on the account's last tab after a relog (0x7b affinity on the first open per connection) and keeps
  the panel's own tab while the connection lasts; tabs and items are account-wide (the account's row in
  `data/saves.db`).
  Verified live with normal, premium and the currency lifeforce slot; other special-tab slots need further checks.
  Guild stash: a second object in every hideout opens the guild stash panel (0x7b kind 2) with its own tabs (manager
  2), one per account until there are guilds (verified live).
  Code: `AccountStash.cs`, `StashCatalog.cs`, `InstanceStash.cs`, Gateway (`OpenStash`, `SendStashTab`).
  Docs: [18](../docs/protocol/18-stash.md).
- **Fast stash opens.** The client keeps only the stash tab it shows loaded: picking a tab unloads the others (S→C 0xc1)
  and resends the tab list with them marked not loaded. Area entry preloads only the tabs with shop currency.
  Before, each open got slower with every loaded tab (about 1.5 s with full currency, essence, fragment, gem and
  divination tabs). The user confirmed in the real client (2026-10-29) that opens became much faster, with no crash.
  Gateway tests cover the unload, the price tab that stays, the first open's two requests and the 0xc1 bytes.
  See protocol/18-stash.md §3.
- **Dev tab fill (`/item_tab <tab name> <count>`).** On a currency, essence, fragment, delve, blight, delirium or divination tab it
  adds up to `count` more, at most 1000 per command, of every item type that has its own slot, as far as each slot holds.
  Divination cards are filled to complete sets, which is what that tab shows.
  On a gem tab it adds one of every creatable gem variant not already there, as far as its 500 cells go.
  Tabs without a slot per type are refused with the reason.
  Blight, Delirium, Divination, Ultimatum and Breach tabs now publish their StashType sizes; the 12 × 12 default made the
  oils draw over the blight tab.
  Verified in the real client (2026-10-28): blight oils, all divination cards in both rows of the tab, and the gem tab's
  colour sub-tabs. Automated tests cover caps, in-place growth, reloads, refused tabs, tab lookup, cell fill and every
  real layout against its published size. Map and unique tabs remain open (roadmap).
- PoE2: the camp stash, Ctrl + click moves and stash folders seen live on Steam build 26744644.
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) waves 47, 52, 53.

## Partly working

- PoE2 bought stash tabs (Steam build 26744644; a Currency tab bought live 2026-12-01, its page not seen yet): every
  tab the shop sells is granted from the client's ShopItemToStashId (Normal, Premium, Merchant's, Currency, Quad,
  Essence, Fragment, Delirium, Flask, Gem, Augment, Expedition, Ritual, Breach, Abyss, Relic, Map, Unique; the tab
  bundles too), at its StashType size, saved per account. With stash folders the tab list is sent first without the
  folders, so the panel builds the new tab's own button (it had kept the first folder's button at that index).
  The nine slotted tabs keep each item in its layout's slot (all 566 slots fit their tabs; the slot columns are the
  ones the client's pages and its placement function `0x1425b77e0` read); Gem, Flask and Relic tabs take only their
  affinities' items. Map and Unique tabs keep their items in sub-stashes (tab records with flag 0x20 and a u64 key,
  each with an inventory whose 0xdf carries the key): a Map tab 16 tiers × 6 pages taking the waystones of their tier
  (Maps.Tier), a Unique tab one per enabled UniqueStashTypes category with each unique at its UniqueStashLayout cell;
  Ctrl + click routes into them and out, a request (0xe7) is answered with S→C 0xe8 (`Game_POE2_STASH_SUBSTASHES`,
  on). Slots stack to CurrencyItems.CurrencyTab_StackSize and a big stack leaves one inventory stack at a time (C→S
  0x99's count, Ctrl + left click), Ctrl + right click takes the rest in stacks (`Game_POE2_TAB_STACKS`, on); none of
  it seen live. "Upgrade to Premium" is refused. A Merchant's tab is listed in the trade list (the 0x23 entry's second
  list, 0x14e kind 2) and shown in the async trade stash (0x98 kind 0x49, `/merchant`). Wave 109 (static, not seen
  live): the client's price dialog lists an item (C→S `0x1bc` from the inventory, `0x1bb` in place or on the cursor;
  the price is the item's note "~b/o N code", Base flag bit 4, saved with the stash); a local buyer
  (`Game_POE2_MERCHANT_SALES`, on) buys every listed item at its price on the next area entry or at `/merchant sell`,
  the currency goes to the main inventory and S→C `0x2e1` gives the client's "Your {} has sold for {}." and the
  Sales History. The Earnings tab's inventory is not decoded (the currency does not go there).
  Per-type table: [PORTING-POE2.md](../../PORTING-POE2.md) wave 57; sub-stashes and stack limits: "Special stash tabs"
  there; tests `StashTabsPoe2Tests`, `SubStashesPoe2Tests`.

- Personal stash and gold are shared only within the same account and full league, including mode combinations.
  Guild stash storage is also league-scoped; Standard retains the legacy bank and other leagues use separate banks.
  SSF refuses guild opening, tab requests and inventory moves.
  Automated checks cover SSF guild-stash exclusion and ordinary guild-stash access.
  Stash sharing, forged requests and dropped-item isolation are covered by automated checks.
  Shared SSF town player presence remains separate from private dropped items.
  See [league modes](../docs/game/league-modes.md).
- **Crafting cells.** Delve crafting cells accept equipment, support swaps and retain their contents after reload.
  Lioneye's Watch now creates a guild stash beside its personal stash.
  Persistence checks pass; the real client opened the city guild stash and loaded its guild tab.
- PoE2: stash tabs bought in the shop (normal, premium, currency, quad) and the guild stash are built but not seen
  live; special tab pages are not done.
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) waves 57, 60.

## Not working yet

- Stash: a switch to an already loaded tab sends nothing, so it is missed if the player logs out without reopening the
  stash or moving an item; the special tabs' slot rules, tab folders (the tab order, names and colours are kept,
  2026-10-22), real guilds for the guild stash and stashes in other towns
  ([18](../docs/protocol/18-stash.md) "Open").
