# Local merchant payouts (TRADE-08)

**Local sales pay the character's backpack.** The buyer removes a listing only when the full price fits. It fills matching partial stacks and then uses free cells in the 12 × 5 backpack. The currency's stack limit applies. The stash and inventory go into the same save request. There is no second balance to withdraw.

The automatic buyer tries once on the first tick of each area. If the backpack is full, free space and enter an area again or use `/merchant sell`. Setting `Game_POE2_MERCHANT_SALES=0` disables the automatic buyer. The explicit command still works.

Withdrawing an item removes its price, including bulk withdrawals and swaps. Splitting a priced stack leaves the price on the remaining stack. Returning the withdrawn portion to a separate cell creates no second listing unless the player prices it again.

## What the installation shows

On 24 December 2026, a read-only check of the 1.0 data tables on Steam build 27643583 found the following.

- `ClientStrings2` rows 266 and 275–276 describe a separate Earnings panel under Manage Shop. The sale notification also directs the seller there. These are interface labels and help text.
- None of the 138 `Inventories` rows or 26 `StashType` rows names an Earnings inventory. The two merchant listings in `StashType` are 12 × 12 shop grids. Those dimensions apply to listings only. The [older trade list notes](../../src/GameServer.Core/Protocol/Instance/InstanceStashPoe2.cs) describe a client-created currency page with a placeholder inventory ID.
- LocalExile2 serves no separate Earnings inventory and accepts no withdrawals from that panel.

## The client's Earnings tab

On 25 December 2026 the panel was opened with `/merchant` in the 1.0.0c client (Steam build 27491293) on a closed loopback network with a disposable save. The addresses below are for that build.

**The Earnings tab is a list of balances, not an inventory.** S→C `0x2e2` (1.0 wire `0x303`) carries a currency hash and an amount for each currency. The client splits every amount into stacks and places them on 12 × 12 pages it creates itself. A test-only server build sent the 24 priced currencies at 45 each, which fitted on one page. At 4,000 each the client added numbered pages. There is no fixed capacity to run out of.

The tab is labelled "Earnings (Remove-only)". Taking currency out is C→S `0x2e4` (1.0 wire `0x305`, writer `0x142164c90`): route, currency hash, amount and two bytes that are probably the target cell. This comes from the client's code. The bytes of a real withdrawal were not captured.

**The backpack remains the only destination.** LocalExile2 sends no balances, so the tab stays empty, and it ignores a withdrawal. The client's sale notice still adds "You can collect your earnings in your Hideout by Managing your Shop." That text is the client's own; local proceeds are already in the backpack.

The same session checked local sales. The listings were two wands priced at 3 and 45 Scrolls of Wisdom and one without a price.

| Case | Result |
| --- | --- |
| Area entry, full backpack, automatic buyer off | All three listings stayed |
| `/merchant sell`, full backpack | Refused with a chat line, all three listings stayed |
| `/merchant sell`, empty backpack | One notice and one history entry per wand, 48 scrolls in two stacks, the unpriced wand stayed |
| Area entry, automatic buyer on | The same payout and history without a command |
| Character selection and back | Still 48 scrolls and the same two history entries |

## Reconnect check

[StashTabsPoe2Tests](../../tests/GameServer.Core.Tests/StashTabsPoe2Tests.cs) exercises a sword listed for three scrolls. A full pack defers the sale. Depositing one item frees a cell. Neither the next tick nor area entry with the buyer disabled changes the listing. The next enabled visit saves three scrolls and the removal together, with one new sale record. Reopening the saved inventories under the same character ID restores the payout and shows one matching history record. Replaying the command pays nothing.

Sales History keeps up to 100 entries per character for the Gateway process. It now shares the vendor stock's character ID, so a rename keeps the records and reuse of the old name starts a fresh ledger. Restarting Gateway clears history. Saved proceeds stay in the backpack.

## Confirming a sale after a disconnect

The server sends a sale notification immediately. Gateway keeps the batch pending until Auth accepts the combined backpack and stash write. Opening Sales History before the save completes can therefore show the previous list. A failed save closes the session. At reconnect, Gateway compares the newly loaded backpack and stash with the pending snapshots. A match recovers an entry whose reply was lost. A mismatch discards the unconfirmed entry, including when another character has changed the shared stash since a lost reply. This check never credits currency, removes an item or replays a write.

The [Gateway reconnect tests](../../tests/GameServer.Gateway.Tests/Poe2InventorySavesTestsOverlap.cs) use local logins, Auth's control handler and disposable SQLite saves. An automatic sale adds three scrolls to a stack of four. A second character loading the shared stash can make Auth reject the first write. A disconnect can also lose the write before commit or its reply after commit. In all four cases, after allowing the normal buyer to collect any still-listed item, the next login finds seven scrolls, no listing and exactly one sale in the history message returned by `/merchant`.

An earlier connection can finish preparing its area after a newer login. Gateway compares the Auth load generations while visits overlap so the earlier one cannot replace the current receipt queue. The tests cover an earlier area finishing before and after payment is queued, including a disconnect while the write is still pending. Once the previous visit closes and its writes finish, a restarted Auth can begin at generation one again.

These tests inspect server state and outgoing messages. The client's own panel is covered by the graphical check above.
