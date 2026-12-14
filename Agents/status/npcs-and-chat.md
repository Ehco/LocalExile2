# Status: NPCs, shops and chat

Part of [Status](../Status.md); what to build next in this area is in
[roadmap/npcs-and-chat.md](../roadmap/npcs-and-chat.md).

## Works (verified with the real client)

- Chat commands `/commands` (`/com`; paged, `/com <name>` for one), `/raw <hex>`, `/set_stat`, `/set_speed`,
  `/set_level <1 to 100>` (saved to the account, sent in place), `/add_passive_points <n>`, `/add_passive <id>`
  (replies as chat lines).
  Code: `Program.Commands.cs` (`Commands`), `ChatCommands.cs`.
  Docs: [10](../docs/protocol/10-chat-and-commands.md).
- Chat lines and channels: what the player types comes back as a chat line from the character (S→C 0x17), local in
  the local colour, `#` global as "#Name: text" and `$` trade as "$Name: text".
  The global and trade channel joins (C→S 0x134, after entering an area and for `/global N` and `/trade N`) are
  answered with S→C 0x135 and "You have joined global chat channel N.", so they no longer time out and the Global and
  Trade tabs work.
  The client joins once per session, so every area entry sends 0x135 for the channels already joined.
  One player per server: nobody else sees the lines; party, guild and whisper lines are not echoed.
  Code: `Program.Chat.cs`, `ChatChannels.cs`.
- NPCs in every campaign town (acts 1-10, Oriath, the Karui Shores): each town room's own NPC lines, placed as the
  client places the room (checked against its walk-map capture of every town), with name, minimap icon, model and
  facing.
  Their collision footprints now come from inherited OT metadata, including later-act NPC Id aliases.
  The shared routing and overlap correction covers spawned NPCs in towns and hideouts.
  Native walking respected the three NPCs and both stashes in Lioneye's Watch; the guild stash receives
  its native HaveGuild access flag when locally available, so its client collision matches the server.
  League NPCs and later quest stages are not placed ([17](../docs/protocol/17-npcs.md) §2).
  Clicking walks to them and opens the dialogue window (S→C 0x84); talk options play (0x82 → 0x84 + index);
  Continue and Goodbye (C→S 0x85) are answered; Purchase Items opens the shop (S→C 0xc0 manager 1 + 0x8c) and buying
  (C→S 0x88) costs 1 Scroll of Wisdom; Sell Items: the sell window (S→C 0xb8) takes drops, Ctrl + click (first free
  cell) and Shift + click, Accept pays the quoted reward and Cancel returns them, and the player can walk
  afterwards; Respecialisation opens the character's passive tree (0x7b kind 0x5f), where Apply refunds (C→S 0x36) and
  Refund All (0x37) refund passives for the client's gold price;
  the normal tree's Apply refunds (0x36 with flag 0) spend saved refund points;
  Identify Items identifies the inventory for free, prints "N Items identified" in chat (S→C 0x17) and grays the
  option; `/npc`, `/npcs`, `/pos`.
  Dialogue options now enforce their required/excluded quest flags and save their start/finish flags.
  Code: `InstanceNpcs.cs`, `NpcCatalog.cs`, `TownNpcs.cs`, Gateway (`SpawnTownNpcs`, `TalkToNpc`).
  Docs: [17](../docs/protocol/17-npcs.md).

- **Trade between players** in one instance (two clients, 2026-10-28): the request shows the requester's waiting box
  and the other player's notification, Accept opens the window on both, offered items appear on both sides, Accept
  greys the accepting side's offer for both players, and both accepting swaps the items in one transaction for both saves.
  Cancel, decline, a disconnect or leaving the area return every offered item. See [28](../docs/protocol/28-player-trade.md).
- **Party** between players in one instance (two clients, 2026-10-29): "Invite to Party" shows the other player the
  invite notice, and Accept puts both into the party, shown on both clients. "Leave Party" removes the player, and a
  party left with one member is disbanded on both clients. Decline, kicks and disconnects are open.
  See [28](../docs/protocol/28-player-trade.md) §5.
  Mode integration refuses SSF, different leagues and terminal/departing owners at admission and settlement.
  Composed automated checks cover eligibility, item ownership and rollback when the second inventory save fails.
- PoE2: the camp vendors' windows with their Supplies and Buyback tabs, buying and selling (click and Ctrl + click),
  quest offers accepted at the talk's end, the Miller's reward, and tutorial hints marked done (C→S `0x23d`) seen live.
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) waves 27, 41, 44, 50, 52.

## Partly working

- Ruthless selects its native shop/reward rows, item levels, rarity and purchase costs.
  Ordinary vendors offer no gems or jewellery; unlocked Siosa exchanges Uncarved Gemstones for eligible active gems.
  Support gems are excluded from deterministic rewards and the opening support chest.
  Supported flask vendors, Helena and Niko refill Ruthless pools and flasks.
  Automated checks cover native Ruthless shop rows, restricted stock and vendor resource/flask refills.
  Other vendor, quest-reward and pricing cases are covered by automated checks.
  See [league modes](../docs/game/league-modes.md).
- PoE2 (not yet seen live): a vendor's rolled stock belongs to the character for the Gateway's lifetime, not to one
  area visit, and gets one partial reroll per level gained at its next opening (the share is the server's own: the
  client and the shop tables hold no refresh rule). The camp's healing well fills life, mana and the flask bar on a
  click (ClientStrings 7528); the camp no longer refills them by itself unless `Game_POE2_TOWN_REFILL=1`.
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md) "Vendor stock refresh" (wave 71) and "The healing well" (wave 87).
- Quest rewards open the native reward inventory for every `QuestRewardOffers` row whose items the server can build,
  and grant the class-filtered choices (level-one gems, normal flasks; unbuildable magic armour rows are skipped).
  The item and claimed flag are saved together, with duplicate, prerequisite, full-inventory and save-failure guards.
  Tarkleigh's Freezing Pulse and Nessa's Combustion Support claims were checked live on a disposable character, and
  Tarkleigh's a1q4 Glyph Reward on 2026-10-26.
  See [quest rewards](../docs/protocol/17-npcs.md#quest-dialogue-and-first-rewards-2026-10-25).
- NPC sale visibility: offered items are hidden from the main inventory and shown only in Your Offer.
  Their original cells/items remain reserved in the durable save;
  take-back/cancel restores the view, disconnect/crash preserves items, and acceptance exchanges items/payment in one
  save.
  Recipe quotes cover rare sets, gem transformations, socket/quality salvage, upgrades and common equipment recipes.
  Acceptance pays the cached outputs atomically, refuses a full inventory and preserves ingredients on save failure.
  Exact affix prices and special league/unique recipes remain partial; real-client recipe verification is pending.
  See [vendor recipes](../docs/protocol/24-vendor-recipes.md) for supported cases and explicit limitations.
  Live visibility verification pending; see protocol/17-npcs.md.
- **Nessa's shop tabs:** Goods contains her supplies and the legacy MapWorlds catalogue, with automatic extra pages.
  Ordinary maps are white and deduplicated by name; 28 unique names have unique rarity, name and artwork.
  Full unique modifier sets and unique-area routing remain open.
  The gem vendors (Nessa, Yeena, Clarissa, Petarus and Vanja, Lani, Lilly Roth, Siosa) have the seven gem tabs, with
  the completed-quest/class progression, Siosa's and Lilly's all-class stock and the 3.29 cross-class supports
  (`GemVendorStock`); their gems cost the currency of their level-1 requirement tier (Wisdom, Transmutation, Alteration,
  Chance or Alchemy), the rest of the stock 1 Scroll of Wisdom. Nessa was checked live 2026-10-26; Lilly and Siosa are unit-tested only
  (their areas are not reachable/captured yet).
  Shops send one inventory per tab and their names in 0x8c.
  See [17](../docs/protocol/17-npcs.md) §5.
- PoE2 dialogue (2026-12-01): an NPC placed under an NPCs Id without an .ot of its own is built from its Metadata .ot
  (the Tree of Souls' kneeling Una with "The Wound", Clearfell's notice), a variant's options are its NPCs `_10`
  base's or none (the Grelwood's Hooded One in the tree has none, as the client showed live), and the Hooded One's
  "Identify Items" identifies the inventory; needs `server-objects.json` regenerated, not seen live.
  The Grelwood's Hooded One hangs in the Tree of Souls at his room line's fixed height (z −192, sent as Positioned's
  fixed height; a capture takes the line heights from its generation), the fallen one is placed (its Preload carries
  nothing; Farrow waits for his `serialisation_start_flag`), and the release is sent in place so the client plays the
  descent; not seen live, regenerate `server-objects.json` ([poe2-npcs.md](../docs/poe2-npcs.md) "Bound in the tree").
  Checked option by option against poe2wiki.net (Act 1 to the endgame hub): the NPCs the generated Act 1 areas place
  (the Cemetery's, Hunting Grounds' and Manor's story glyphs) and the endgame hub's (Doryani, Alva, Zelina, Zolin,
  Dannig …) are now in the server-objects files, the Grim Tangle's Una is created under her NPCs Id, and every
  `SendOpenScreen` name of the client's screen table is known (Alva's hideout list); regenerate the three files.
  Monster-shaped NPCs (Lachlann the Lost in the Cemetery, Delwyn in the Hunting Grounds) are written with the
  monster's components and the NPC's under their `"<Id>@<level>"` monster type, on the player's team, with their 13 and
  17 options, and an option's `SetStateTo` on the NPC itself is sent (Finn's leaving line); regenerate
  `server-objects.json`, not seen live.
  The server's call of an object's client Function (GEAL `CallOnClient`) is S→C `0x2ba` and an object's GEAL variables
  S→C `0x304` (`InstanceGealPoe2`); Count Geonor's pre-fight Functions, the Countess' `interloper` and Delwyn's lines
  are catalogued (`Poe2ClientFunctions`), but their triggers are server scripts, so only the `/geal <Function>` test
  command sends them; not seen live ([poe2-npcs.md](../docs/poe2-npcs.md) "The server's call of a client Function").
  Finn in the Hunting Grounds and Freythorn: the "Summon Finn" points beside the ritual altars are served with the quest
  objects and bring him (Hunting Grounds: "Ominous Altars", which gives the quest and sends him off; Freythorn:
  "Freythorn", and after the King in the Mists the boss point's "The King in the Mists" and the reward). A voiced
  option whose script ends the chat now plays its talk first (64 NPCTalk rows), and an option's other flags (NPCTalk
  `_5`: the glyphs' Read flags, Finn's CanopyQuestReceived) are set; regenerate `server-objects.json` and
  `quest-objects.json`, not seen live.
  Story glyphs that tiles place (a tile's `.tmd` record, which no capture holds) are served
  (`Game_POE2_TILE_NPCS`, on): the camp's "Proclamation", the Grelwood's "Count's Sentencing", Root Hollow's "The Way
  Out"; Ogham Village's "Count's Decree" comes from its pre-unique room, now placed by the dungeon generation.
  Live 2026-12-01: the camp's notice opens its text and plays its line. It is drawn with the model the client built
  for the tile record, `<mesh>;<.ao>`; that drawing is not seen live yet. Six Act 1 glyphs are in no game file but
  their tables.
  A status per NPC and the comparison: [poe2-npcs.md](../docs/poe2-npcs.md).
- PoE2: vendor stock per NPCShop, gambling and disenchanting for shards (wave 71), and guilds behind
  `Game_POE2_GUILDS=1` (wave 60) are built but not seen live.
  The gamble window's tabs are the client's GambleTabName strings (Weapons, Armour, Off-Hands, Jewellery, Augments,
  sent as ClientStrings rows); the gamble's rarity odds and its limited stock (S→C `0x2dd`, "{n}/100") are not in the
  data and stay ours / unbuilt.
  Wave 109: a unique's value (sale price) adds its UniqueGoldPrices Price, as the client's `0x1426fb140`; the Currency
  Exchange's messages are decoded (PORTING-POE2.md wave 109) but the exchange is not served (no market data).
  The later acts' and interludes' vendors sell from their own NPCShop rows behind `Game_POE2_LATER_ACTS=1` (wave 99),
  not seen live.
  Docs: [PORTING-POE2.md](../../PORTING-POE2.md).

## Not working yet

- NPC dialogue options, shops, league NPCs in towns, quest-stage variants of town NPCs, NPCs outside towns
  ([17](../docs/protocol/17-npcs.md) "Open");
  the 346 monster varieties with NPC, ControlZone, BlightTower … components.
- `data/room-points.json` gives angle 0 to the server objects (NPCs, stashes …) of version 35 and 36 rooms, every town
  room among them: `RoomFile` (`src/GameServer.Data/Terrain`) reads the third number of a line, which those versions
  fill with a 0, and `MonsterPacks.LoadObjects` passes it on.
  Town NPCs do not use it (`TownNpcs` copies the angles); the Twilight Strand's force walls are older rooms and keep
  theirs ([17](../docs/protocol/17-npcs.md) §2).
