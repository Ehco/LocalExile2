# Roadmap: NPCs, shops and chat

Part of the [Roadmap](../Roadmap.md); what already works in this area is in
[status/npcs-and-chat.md](../status/npcs-and-chat.md).
Items keep the Roadmap's priority groups, and are in rough priority order within each group.

## 2. The world

### NPCs: dialogue options, shops and the other towns

- **Known:** NPC objects, every campaign town's NPCs and the dialogue window (S→C 0x84, C→S 0x85) work
  ([17](../docs/protocol/17-npcs.md)).
  The client picks the NPCTalk row itself (`0x141e76d40`).
  Dialogue quest flags and the class gem choices in reward offers 0 and 8 are implemented and live-checked.
- **Start:** the remaining quest reward offers and offer 8's magic-armour choices.
  NPCDialogueWindow's option handler is `0x140723d60` / `0x14071f6d0`.
  Shops from NPCShop / ShopSets.
  Common vendor recipes and transactional quoted settlement are implemented.
  Verify quote/acceptance in the real client; complete special league/unique recipes and audit all affix sale prices.
  See [vendor recipes](../docs/protocol/24-vendor-recipes.md) for the remaining scope.
  Nessa now stocks the deduplicated legacy MapWorlds catalogue and unique map identities.
  Complete unique modifiers and unique-area routing remain separate follow-up work.
  Quest-stage variants of town NPCs (Dialla withered, Innocence in Bannon's place, Lilly in town) and the league NPCs
  of the town rooms (`TownNpcs`, [17](../docs/protocol/17-npcs.md) §2).
- **Done when:** talk options play their text, Nessa and Tarkleigh trade, and town NPCs follow quest progress.

### PoE2: cosmetics in the world, guild tag and character rename (Steam build 26744644)

- **Known:** the PoE2 shop sells, owns and equips cosmetics, and guilds can be created (PORTING-POE2.md waves 56,
  60); worn cosmetics are drawn and pets follow the player behind `Game_POE2_MTX_DRAW=1` (wave 94), not seen live.
  The guild tag over the character, what opens the character rename window, and a few bytes of the mystery box
  reveal (`0x242`) and the owned record update (`0x238`) are not decoded.
- **Start:** the live check of wave 94 (a body skin, a weapon effect, an attachment, a pet, the character screen);
  the portrait (the Player component's u16), skill gem effects (`skill_art_variation`), shapeshift skins, Weapon Added
  Effect and the footprints' VisualEffect; the pets' idle-relaxed animation and talking-pet audio; where the client
  reads the guild tag; the rename flag in the character list entry.
- **Done when:** equipped cosmetics and pets show in game, the guild tag shows, and a character can be renamed.
