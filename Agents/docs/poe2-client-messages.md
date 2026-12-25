# PoE2 client messages (C→S, instance connection)

This page lists every message the PoE2 Steam client (build 26744644) sends on the instance connection, as far as the
static catalogue and the live logs show them. Each row gives the name, the layout, the builder and how the Gateway
handles it. Wave 87 made the list (PORTING-POE2.md, "Wave 87"). The code side is `Poe2ClientMessages` and
`InstanceSessionPoe2.ClientMessages.cs`.

## Ids

The code numbers messages the way PoE2 0.5.5e did. On builds 0.5.5f and 26744644, the ids from `0x2f1` up are 3
higher on the wire (`Poe2WireIds.Client055f`), so the table gives both. The Gateway's log prints wire ids: "C→S 0x0354
not framed" is code `0x351`. The table's wire column is not 1.0's: `Poe2WireIds.Client100` has those shifts.

### The 1.0 boundaries

The 1.0 shifts next to `0x10b`, `0x230`, `0x2bb` and `0x340` were guesses. They were checked statically on Steam build
27491293 (nothing here was seen live): the client's builders (send helper `0x142506d30`), its instance factory
(`0x14255a816`, wire `0x12`–`0x3a0`) and its world factory (`0x142571c85`, wire `0x1c0`–`0x351`), each message's field
sizes paired in order with this page's. "Supported" are the ids the server sends or reads.

| Code ids | Shift | Pairs that pin it (code → wire) | Supported there |
|---|---|---|---|
| `0xe8`–`0x10b` | 14 | `0x107` → `0x115`, `0x10a` → `0x118`, `0x10b` → `0x119` | `0x101`, `0x102`, `0x106`, `0x10a` |
| `0x10c`–`0x113` | uncertain, 14–18 | `0x112` has the fields of wire `0x120`–`0x123` alike | none |
| `0x114`–`0x1c8` | 18 | `0x114` → `0x126`, `0x115` → `0x127`, `0x126` → `0x138` | `0x140`, `0x141`, `0x144`, `0x14a` and on |
| `0x221`–`0x231` | 27 | `0x22c` → `0x247`, `0x22d` → `0x248`, `0x230` → `0x24b`, `0x231` → `0x24c` | `0x221`, `0x225`–`0x229`, `0x22c` |
| `0x232`–`0x237` | uncertain, 27–28 | | none |
| `0x238`–`0x23d` | 28 | `0x238` → `0x254`, `0x239` → `0x255`, `0x23b` → `0x257`, `0x23d` → `0x259` | `0x238`–`0x23a`, `0x23d` |
| `0x23e`–`0x247` | 29 | `0x240` → `0x25d`, `0x242` → `0x25f`, `0x244` → `0x261`; wire `0x25a` is new | `0x242` |
| `0x248`–`0x24e` | 30 | `0x24c` → `0x26a`; wire `0x265` is new | none |
| `0x24f`–`0x258` | uncertain, 30–32 | | none |
| `0x259`–`0x2ba` | 32 | `0x25c` → `0x27c`, `0x273` → `0x293`, `0x2b8` → `0x2d8`, `0x2ba` → `0x2da` | `0x2ba` |
| `0x2bb`–`0x2c2` | uncertain, 32–33 | | none |
| `0x2c3`–`0x2f0` | 33 | `0x2c3` → `0x2e4`, `0x2c4` → `0x2e5`, `0x2d0` → `0x2f1` | `0x2db`, `0x2e1`, `0x2e5`, `0x2e6`, `0x2e8` |
| `0x318`–`0x346` | 45 | `0x33d` → `0x36a`, `0x340` / `0x341` → `0x36d` / `0x36e` (one function builds both), `0x346` → `0x373` | `0x31c`, `0x31e`, `0x324` |
| `0x347`–`0x350` | uncertain, 45–47 | | none |
| `0x351`–`0x357` | 47 | `0x351` → `0x380`, `0x352` → `0x381`, `0x353` → `0x382`, `0x355` → `0x384` | `0x351`–`0x353`, `0x355`, `0x357` |
| `0x358` | uncertain, 47–48 | | none |
| `0x359`–`0x36a` | 48 | `0x35f` → `0x38f`, `0x361` / `0x362` → `0x391` / `0x392`, `0x36a` → `0x39a` | `0x35f`, `0x361`, `0x362` |
| `0x36b`–`0x36d` | uncertain, 48–49 | | none |
| `0x36e` | 49 | `0x36e` → `0x39f` (sent with the constant `0x47` by the salvage window) | `0x36e` |

- The passive tree's apply loop on 1.0 (`0x140afc2b0`) sends wire `0x4b` / `0x4c` and `0x391` / `0x392`, the same two modes
  as `0x46` / `0x47` and `0x361` / `0x362` before.
- The old map read `0x391` (allocate, 7 bytes) as `0x362` (refund, 5 bytes), did not frame `0x38f`, `0x392` and `0x39f`, and
  sent the mystery box's prize as `0x25e`, which the client only sends.
- An uncertain id keeps the shift of the range below it. Pin it before using it.

## How the table was made

- **Builders.** `scripts/re/poe2/cs_sigs.py`, run with this build's addresses (send `0x14212f0f0`, raw writer
  `0x1421a8400`, htons import `0x142e9dfa0`), finds every caller of the send helper. For each one it gives the id the
  caller stores, the class vtable, and the writer's field sizes in write order (`2 1 4` = id, u8, u32;
  `c141d08330` is the wide-string writer).
  - A writer that branches shows each of its writes once, so its sizes are a lower bound. `0x62`, `0x178` and `0x355`
    are longer than their signature (see below).
  - Some ids are built outside the helper (`0x1c`, `0x1a9`, `0x1aa`, `0x63`). They were found by their immediates
    near a call of the send function.
- **Live.** Every `gateway*.log` in `logs/` (2026-11-29, `Game_POE2_TRACE=1`): each "C→S chunk" line was split with
  these lengths, and each "not framed" line counted. The "Live" column counts the messages found at the start of a
  read. For ids that follow a variable-length message in the same read, that is a lower bound.
- **Status.**
  - Handled: answered or acted on.
  - Recorded: kept as session state; nothing is due.
  - Ignored: framed and dropped on purpose.
  - Not handled: the Gateway knows no length for it. An id the split does not know stops it, and the rest of the
    client's read is dropped with it.

## What wave 87 found in the logs

| Wire id | Code id | Seen | Context | What it is |
|---|---|---|---|---|
| `0x1c` | `0x1c` | 173,833 | every 100 ms | Heartbeat: u8 route and a changing u32. Framed and ignored. |
| `0x354` | `0x351` | 286 (262 dropped reads) | on entering, around the tutorial's `0x23d` | The checkpoint list request of CheckPointQuickTravelTutorial's start (`0x140f28e30`), route only; answered with S→C wire `0x355` (wave 86 follow-up). Unframed, it also dropped the `0x23d` sent in the same read. |
| `0x2e8` | `0x2e8` | 143 (156 dropped) | on entering | The option "sprint_continues_with_move_input" (string `0x1430b9990`), u8. Unframed, it also dropped the two `0x14c` after it. |
| `0x14c` | `0x14c` | 156 (92 dropped) | on entering | Join a chat channel: global (`00`) or trade (`01`), channel `0xffff`. |
| `0x62` | `0x62` | 210 | on entering | "user_input_mode": u8 mode, then 8 more bytes for mode 2 or 4 for mode 3 (writer `0x141f48d70`). It used to be framed at a fixed 4 bytes. |
| `0xec` | `0xec` | 38 (37 dropped) | on entering, and when stash folders change | The stash tabs' positions (builder `0x142102db0`). The builder writes each tab record's `+0x38` itself before it sends. |
| `0x15b` | `0x15b` | 20 | opening the shop | Asks for the point packages (Steam checkout). |
| `0x1aa` | `0x1aa` | 19 | holding Chaos Bolt over monsters | A held action re-aimed onto an object: u32 object, u32 skill. It is the object branch of the `0x1a8` builder `0x14211f1f3`. |
| `0x178` | `0x178` | 16 (22 dropped) | after a resurrect | Controller target lock (writer `0x141f51680`): u8 flags, then u32 object unless bit 0 is set. |
| `0x2e6` | `0x2e6` | 16 | in combat | The dodge roll's key (input state `+0x420`): 1 before the roll's `0x1a5`, 0 after its `0x1ac`. Its release ends the sprint's hold (wave 43). |
| `0x321` | `0x31e` | 5 | right after an S→C `0x1d3` | The client's error report: u16 n, then n ASCII bytes, for example "Buffer Underflow". Built by `0x1401102b0`, called from the exception reporter `0x14011c650`. |
| `0x358` and "`0x362`" | `0x355` | 70 / 83 | leaving an area | The leave message carries a report of about 868 bytes (struct `0x1411ece60`). The "`0x0362` not framed, 868 B" lines are that report, not message `0x362`. |
| `0x20b` / `0x20d` / `0x211` | same | 2 each | the shop | Shop window messages (`0x1408b2be0` …), u32. |
| `0x200` | `0x200` | 5 (old logs) | none on this build | Friend request answer (wstr, u8, u8). The 4-byte `0200…` reads in the first logs (12:26–12:42) used another build's numbering. |
| `0x173` | `0x173` | 1 | Esc → Exit to Character Selection | "FourLogOut". The client waits for an answer. PoE1 answers its `0x153` by closing the connection. |
| `0xbc`, `0x13d`, `0x17a`, `0x221`, `0x35a`, `0x137` | same, `0x357` for `0x35a` | 143, 78, 143, 142, 143, 4 | on entering; the challenges panel | UI and loading notifications. Already framed; ignored. |

No log shows a sort, and split stack (`0x99`) has been handled since wave 31. PoE2's inventory panel has no sort
button. Dropping and destroying the cursor item were found in wave 108 (below: `0x2b`, and `0x17` command 9). The flask keys (`0x8c`) and the right-click use (`0x70`) were seen live and answered (`0xde`). Charms have no
use message: they trigger by themselves (waves 92 and 95, `Game_POE2_CHARMS=1`), and a flask key on a charm's cell does
nothing.

## What the 2026-11-30 logs showed (wave 108)

Every `gateway*.log` of 2026-11-30 in `logs/` (15 files), read for "C→S 0x…. not framed". Wire ids.

| Wire id | Code id | Seen | Size | Example | Context | What it is | Status |
|---|---|---|---|---|---|---|---|
| `0x2b` | `0x2b` | 9 (gateway.log 18:45:36–18:45:55) | 3 B | `002B00` | an item taken onto the cursor (`0x2a`) in the main inventory, then clicks outside the panels; the item stayed held and was put back with `0x2c` | Drop the cursor item (builder `0x140171a00`, the click outside the panels; and the gem warning's Drop `0x14019d020`). Route only. | Handled: the item leaves the cursor (`0xde`) and lies at the player's cell (`0x2f7` WorldItem); picked up again as any drop |
| `0x358` | `0x355` | 26 (in 11 of the 15 logs) | 871 B | `0358 00 0362 0600 …` ("`0x0362` not framed, 868 B dropped") | every area change | Leaving, with its client report: u8 route, u16 BE n (`0x362`), n bytes (u16 6, the 0x360-byte struct of `0x1411ece60`). The writer is vtable slot 1 `0x141f56400`. | Handled; framed whole now (it was framed at 3 bytes, the report left over as "`0x0362`") |
| `0x362` | `0x35f` | 3 (gateway-stun-session.log 17:01:36, 17:08:09; gateway.log 18:47:14) | 6–8 B | `0362 00 0002 1018`, `0362 00 0003 101818`, `0362 00 0001 11` | after buying cosmetics in the shop, between the shop's `0x1ff` pause requests | The shop's UI event log (builder `0x1406f57b0`, called by the shop's buttons "Points", "Packs", "PurchasePress" …): one byte per event, sent on event `0x28`. u8 route, u16 BE n, n bytes (writer slot 1 `0x141f56bd0`). The builder clears its buffer and waits for nothing. | Ignored (framed) |
| `0xd0` | `0xd0` | 5 (gateway.log 18:46:00–18:46:01) | 3 B | `00D000` | the town portal | Another wave's (the town portal) | Not handled here |

The catalogue rows of `0x355` and `0x35f` were wrong before: `cs_sigs.py` took the first vtable slot whose first
8 instructions write the id, which is slot 5 for these two (`2 1 4 1`, `2 1 4 1 1`), while the send helper `0x14212f0f0`
calls slot 1 (`call [rax+8]`). The script now takes slot 1. The same fault gave wrong writers for `0x2a`, `0x55`,
`0x67`, `0x74`, `0x102`, `0x2c4` and code `0x303` / `0x310`; the unhandled ones' rows below now show slot 1's writes.

**The drop, from the client's code** (`0x140171a00`, item argument null: the cursor inventory, the local player's
inventory list entry 12):
- Only where WorldAreas PVPType is none or row 3; elsewhere nothing happens.
- An item with reclaimable cosmetic effects is refused with ClientStrings InGameStateCannotDropCosmetic.
- In a town (IsTown, `+0x14`), a hideout (IsHideout, `+0x12a`) or Site of the Chosen (HASH16 `0xb5be`; `0x3064`
  and `0x3960` are not WorldAreas on this build), unless the item is a GiftBox (ItemClasses row 89: allowed in towns,
  not in hideouts), no `0x2b` is sent. A quest item gets a red "QuestItem" line; any other item gets the popup
  InGameStateCannotDropInTown "You cannot drop that item here. Destroy it instead?" (`0x1401726e0`: Keep / Destroy;
  with gems or an incubator it warns that they are lost). Destroy (`0x1401728f0`) runs Commands row 8
  DestroyCursorItem through `0x14211e270`: C→S `0x17`, command 9, no argument.
- Elsewhere, an item with socketed gems asks "Drop item with gem in it?" (InGameStateWarningDropItemWithGems; fossils
  and incubators likewise) and sends `0x2b` on Drop (`0x14019d020`); any other item sends `0x2b` at once.
- After sending, the client only flushes and fires an item-dropped event (`0x140190e00`). The item stays on its cursor
  until the server's inventory change. ClientStrings ids in the code are the row + 1 (`0x1423cfdc0`).

The cell of the ground item is the server's to choose; ours is the player's cell (as PoE1's server, wave 25). Our server
refuses a typed `/destroy` of a quest item; the official server's answer to that is not known.

## The catalogue

Rows use the 0.5.5 numbering unless a profile is specified. The 1.0-only reward pick has a reserved
code ID because its wire ID already means something else on the older client.

| Code id | Wire id | Name | Layout after the id | Builder (first) | Live | Status |
|---|---|---|---|---|---|---|
| `0x16` | `0x16` | Chat | u8 route, wstr line | - | 369 | Handled (/points, guild commands; other lines ignored) |
| `0x17` | `0x17` | ChatCommand | u8 route, u8 command (Commands row + 1), wstr argument (at most 300 characters, 1000 for `0x36`); sent by the chat box's matcher `0x14211cc30` for a Commands row with SendsGenericCommandPacket, and by `0x14211e270` | `0x14022baf0` (+1) |  | Handled (wave 108): command 9 DestroyCursorItem (the town popup's Destroy, or `/destroy`) removes the cursor item; the other commands (/played, /age, /remaining, /deaths, /whois, /itemlevel …) are read and get no answer |
| `0x1c` | `0x1c` | Heartbeat | u8 route, u32 (changes every send) | - | 173833 | Ignored (every 100 ms; not catalogued: built outside the send helper) |
| `0x27` | `0x27` | - | writer: `2 1 4 4 4 2 2` | `0x1416fd930` |  | Not handled (catalogued, not seen live) |
| `0x2a` | `0x2a` | GridPickUp | u8 route, u32 inventory, u32 item | `0x14211e9d0` | 172 | Handled (wave 31) |
| `0x2b` | `0x2b` | DropHeldItem | u8 route (the click outside the panels `0x140171a00`; the gem warning's Drop `0x14019d020`) | `0x140171a00` (+1) | 9 | Handled (wave 108): the cursor item onto the ground at the player's cell; refused in a town |
| `0x2c` | `0x2c` | GridPlace | u8 route, u32 inventory, u32 x, u32 y, u8, u8, u8 | `0x14211eac0` | 105 | Handled (wave 31) |
| `0x2d` | `0x2d` | - | writer: `2 1 1 2 8 4 4` | `0x14211ebe0` |  | Not handled (catalogued, not seen live) |
| `0x35` | `0x35` | QuickEquip | writer: `2 1 1 4 4 4 4`; live on 1.0.1 (wire `0x3a`) 16 bytes: u8 route, u8, u32 inventory, u32 item, u32 target inventory | `0x140449810` (+3) | 14 (1.0.1) | Handled on 1.0: the gamepad's inventory equips the item, the worn one takes its place |
| `0x38` | `0x38` | Place | u8 route, u32 inventory, u32 item, u32 socket, u8 flags, u8 inherent skill, u16 | `0x1421231c0` (+1) |  | 19 bytes. On 1.0 (wire `0x3d`), take a jewel or support onto the empty cursor. Legacy socket clicks and the grid fallback use place. |
| `0x39` | `0x39` | PickUp | u8 route, u32 inventory, u32 item, u32 socket, u8 inherent skill, u16 | `0x1421230c0` (+1) |  | 18 bytes. On 1.0 (wire `0x3e`), put a held jewel or support into an empty socket. Legacy socket clicks and the grid fallback use pickup. In both layouts, the third byte from the end selects the host's own sockets (`0xff`) or an inherent skill (Echo's Reflection is `0`). |
| `0x3c` | `0x3c` | AllocatePassive | see InstancePassivesPoe2; byte 5 the weapon set (0 the main tree, 1 / 2 set I / II), byte 8 an override node (wave 101) | `0x1409a5390` | 2 | Handled (wave 28; the weapon set with `Game_POE2_PASSIVE_RULES=1`, wave 101) |
| `0x3e` | `0x3e` | RefundPassive | see InstancePassivesPoe2; the last byte is the override flag, no weapon set byte (wave 101) | `0x1409a5390` |  | Handled (wave 28) |
| `0x3f` | `0x3f` | RefundAllPassives | u8 route; the character's reset, found on 1.0 only (wire `0x44`, `0x1424f7f10`; class `0x143a866b0`, as `0x48`), its code id from the shift (BUILD-07) | - |  | Handled (wave 28, as `0x48`) |
| `0x40` | `0x40` | FirstAscendancyChoice | `0x41`'s fields and class. On 1.0 (wire `0x45`, `0x1424f7f80`) the choice of a character without an ascendancy, and of any row with a BaseAscendancy | `0x1421221a0` |  | Framed at 4 bytes; handled with `Game_POE2_ASCENDANCY=1` once a trial has earned it (not seen live) |
| `0x41` | `0x41` | AscendancyChoice | u8 route, u8 the Ascendancy row (row pointer / 165; by the string "AscendancyChoiceResponse", class `0x14339fd58`); on 1.0 (wire `0x46`, `0x140ea8200`) only to change an ascendancy, the first choice and a row with a BaseAscendancy being `0x40` | `0x140d0bfd0` |  | Framed at 4 bytes; handled with `Game_POE2_ASCENDANCY=1` when a change is allowed and paid for (wave 101, not seen live) |
| `0x46` | `0x46` | AllocateAtlasPassive | u8 route, u16 BE node, u16 BE chosen option or 0; the apply loop's mode 1, the Atlas tree, sent to the `[+0x1b0]` connection (route `+0x3a54`) (BUILD-07) | `0x1409a5390` (+1) |  | Read and logged (wave 101) |
| `0x47` | `0x47` | RefundAtlasPassive | u8 route, u16 BE node; mode 1 as `0x46`, a refund (BUILD-07) | `0x1409a5390` (+1) |  | Read and logged (wave 101) |
| `0x48` | `0x48` | ResetAtlasPassives | u8 route; on 1.0 (wire `0x4d`, `0x140b58400`) sent to the `[+0x1b0]` connection from the Atlas tab. Until BUILD-07 taken for the character's, `0x3f` | `0x1409d3ac0` |  | Read and logged (BUILD-07) |
| `0x4b` | `0x4b` | - | writer: `2 1 2` | `0x140c4a350` (+1) |  | Not handled (catalogued, not seen live) |
| `0x4c` | `0x4c` | - | writer: `2 1 1` | `0x140c16150` (+2) |  | Not handled (catalogued, not seen live) |
| `0x55` | `0x55` | - | writer (slot 1 `0x141f57aa0`): `2 1 c142cc9f00 4 4 c142cc9f00 1 1 1` | `0x14211ec70` |  | Not handled (catalogued, not seen live) |
| `0x58` | `0x58` | - | writer: `2 1 2` | `0x140332320` |  | Not handled (catalogued, not seen live) |
| `0x59` | `0x59` | - | writer: `2 1 4 4` | `0x14026c870` |  | Not handled (catalogued, not seen live) |
| `0x5b` | `0x5b` | WaypointTravel | u8 route, u16 area, u32, u8 | `0x140420716` (+6), `0x140bb5a0f` | 2 | Handled (wave 27; from a town, any of its connections with Game_POE2_LATER_ACTS=1, wave 90) |
| `0x5c` | `0x5c` | SetSkillSlot | u8 route, u8 slot, u32 skill | `0x1421223d4` | 13 | Handled (wave 21) |
| `0x5d` | `0x5d` | BindInteract | u8 route, u8 gamepad button (0-23) to interact with | `0x1402e1be0` |  | Handled: answered with S→C `0x6a`, which sets it (`InstanceSessionPoe2.Gamepad.cs`; decoded on 1.0.1) |
| `0x5e` | `0x5e` | - | writer: `2 1 2` | `0x142122b80` |  | Not handled (catalogued, not seen live) |
| `0x5f` | `0x5f` | CutGem | u8 route, u32 gem key, u32 the uncut gem's inventory (`1` main, `0x800`+ a stash tab), u32 item | `0x140a50190` (+1) | 1 | Handled (wave 30; from a stash tab too: live `005F 00 900D0738 00000800 00000005`) |
| `0x60` | `0x60` | CutGemIntoSlot | u8 route, 4 × u32, u8 | `0x142122d30` | 2 | Handled (wave 30) |
| `0x61` | `0x61` | - | writer: `2 1 4 4 4 4 4 1 1` | `0x142122dd0` |  | Not handled (catalogued, not seen live) |
| `0x62` | `0x62` | InputMode | u8 route, u8 mode, then u32, u32 for mode 2, or one u32 for mode 3 | `0x14016fa60` (+1) | 210 | Ignored (wave 87: framed by mode) |
| `0x63` | `0x63` | DirectionMove | u8 route, compact ints, u8 | `0x142122f4d` | 4941 | Handled (wave 12) |
| `0x67` | `0x67` | - | writer (slot 1 `0x141f48370`): `2 1 4 1 5 1 1 1 1 1 1 1 1 1 1` | `0x1421225c0` (+3) |  | Not handled (catalogued, not seen live) |
| `0x68` | `0x68` | - | writer: `2 1` | `0x1402dfcd0` |  | Not handled (catalogued, not seen live) |
| `0x6c` | `0x6c` | Resurrect | u8 = the game object's `+0x181` (set before the click, not by the button), u8 0; the death panel `0x1403b42f0`'s button `+0x348` (wave 107) | `0x142122300` | 16 | Handled (wave 23) |
| `0x70` | `0x70` | UseItem | u8 route, u32 inventory, u32 item | `0x14211f5f0` |  | Handled (flasks wave 32, quest items wave 50) |
| `0x71` | `0x71` | - | writer: `2 1 4 2 2 4 1 1` | `0x1421251d0` |  | Not handled (catalogued, not seen live) |
| `0x72` | `0x72` | - | writer: `2 1 4 2 2 4 1 1 4` | `0x142125250` |  | Not handled (catalogued, not seen live) |
| `0x74` | `0x74` | - | writer (slot 1 `0x141f498b0`): `2 1 4 2 2 1 4` | `0x142106b30` |  | Not handled (catalogued, not seen live) |
| `0x75` | `0x75` | - | writer: `2 1 4 1` | `0x140237c10` (+1) |  | Not handled (catalogued, not seen live) |
| `0x76` | `0x76` | - | writer: `2 1 4` | `0x140238570` (+3) |  | Not handled (catalogued, not seen live) |
| `0x77` | `0x77` | - | writer: `2 1 4` | `0x1409206d5` (+1) |  | Not handled (catalogued, not seen live) |
| `0x78` | `0x78` | - | writer: `2 1 1` | `0x1402261b0` |  | Not handled (catalogued, not seen live) |
| `0x79` | `0x79` | - | writer: `2 1 1` | `0x14017abfa` |  | Not handled (catalogued, not seen live) |
| `0x7a` | `0x7a` | Salvage | u8 route, u32 BE inventory (the grid's `+0x6f0`), u32 BE item; sent by a grid click while the Salvage Bench's cursor mode `0xd` is on (class `0x1434fb8a0`, writer `0x141f473a0`) | `0x14043cc80` (+1) |  | Framed at 11 bytes; handled with `Game_POE2_BENCHES=1` (wave 106) |
| `0x7b` | `0x7b` | - | writer: `2 1 4 1 4 1` | `0x140ea1a10` (+1) |  | Not handled (catalogued, not seen live) |
| `0x7c` | `0x7c` | - | writer: `2 1 4 4 1` | `0x140ea2200` |  | Not handled (catalogued, not seen live) |
| `0x7d` | `0x7d` | - | writer: `2 1 4 4` | `0x140ea2320` |  | Not handled (catalogued, not seen live) |
| `0x7e` | `0x7e` | - | writer: `2 1 4 1 1` | `0x140ea1aa0` |  | Not handled (catalogued, not seen live) |
| `0x7f` | `0x7f` | - | writer: `2 1 4 4 1` | `0x140ea1b30` |  | Not handled (catalogued, not seen live) |
| `0x80` | `0x80` | - | writer: `2 1 4 4 1` | `0x140ea2520` |  | Not handled (catalogued, not seen live) |
| `0x81` | `0x81` | - | writer: `2 1 4 1` | `0x140ea2050` |  | Not handled (catalogued, not seen live) |
| `0x82` | `0x82` | - | writer: `2 1 4` | `0x140ea24a0` |  | Not handled (catalogued, not seen live) |
| `0x83` | `0x83` | - | writer: `2 1 4 4 4` | `0x1405d8500` (+1) |  | Not handled (catalogued, not seen live) |
| `0x84` | `0x84` | - | writer: `2 1 4 1` | `0x1405d83e0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x85` | `0x85` | - | writer: `2 1 4` | `0x1405d5670` |  | Not handled (catalogued, not seen live) |
| `0x8c` | `0x8c` | UseFlaskSlot | u8 route, u32 flask bar slot | `0x14211f900` | 15 | Handled (build 26744644 flask keys) |
| `0x8d` | `0x8d` | - | writer: `2 1 4 4` | `0x14211f9c0` |  | Not handled (catalogued, not seen live) |
| `0x8e` | `0x8e` | - | writer: `2 1 4 4 4` | `0x140184cc0` |  | Not handled (catalogued, not seen live) |
| `0x8f` | `0x8f` | UseItemOn | u8 route, 4 × u32 | `0x14211faa0` | 27 | Handled (currency, waves 39, 72) |
| `0x90` | `0x90` | UseTypeOn | u8 route, u32 currency type, u32 target inventory, u32 target item, u8, u32, u16, u16 (live on 1.0.1, wire `0x9b`: 0, 1, 1, 0; not understood) | `0x14211f870` | 2 (1.0.1) | Handled: as `0x8f` with the first item of that type in the main inventory |
| `0x92` | `0x92` | - | writer: `2 1 4 4 4` | `0x14211fc60` |  | Not handled (catalogued, not seen live) |
| `0x93` | `0x93` | - | writer: `2 1 4 4 4 4` | `0x14211fcd0` |  | Not handled (catalogued, not seen live) |
| `0x95` | `0x95` | - | writer: `2 1 4 4 4 2 2` | `0x14017b060` |  | Not handled (catalogued, not seen live) |
| `0x99` | `0x99` | GridStackPickUp | u8 route, u32 inventory, u32 item, u32 count, 3 × u8 (the grid's left click `0x140456dd0` sends it for any item with a Stack component, the count min(stack, the type's Stack maximum); the split window the count chosen) | `0x142122030` |  | Handled: takes the count, at most one stack of the item's size ("Special stash tabs", `Game_POE2_TAB_STACKS`) |
| `0x9a` | `0x9a` | AreaGenerated | u8 route, u32 tile hash, u32 doodad hash | `0x1421303e0` | 143 | Handled (enters the world) |
| `0x9d` | `0x9d` | - | writer: `2 1 c141d08330 1 1` | `0x142104630` |  | Not handled (catalogued, not seen live) |
| `0x9f` | `0x9f` | - | writer: `2 1 c141d08330` | `0x140d4a5c0` |  | Not handled (catalogued, not seen live) |
| `0xa0` | `0xa0` | MapDeviceTalk | u8 route, u8, u32 device object (WorldScreen::RequestMapDeviceTalk lambda `0x140bf7310`; also `0x140bb1190`) | `0x1421233f0` |  | Not handled (wave 105: decoded statically, not framed) |
| `0xa1` | `0xa1` | ChooseTalk | u8 route, u8 option | `0x1405f74a0` (+1) | 20 | Handled (wave 27) |
| `0xa4` | `0xa4` | CloseTalk | u8 route | - | 21 | Handled (wave 27) |
| `0xa9` | `0xa9` | Buy | u8 route, u32 item, u32 inventory, u8 x, u8 y, u8, u8, compact uint | - | 2 | Handled (waves 41, 71); with the reward window open, assumed to be the pick of a choice (wave 102, PoE1's; not seen live) |
| `0xaa` | `0xaa` | ShopOther | u8 route, 4 × u32, u8, u8 | `0x14047c5b0` |  | Handled (framed) |
| `0xab` | `0xab` | - | writer: `2 1 4 4 1 1 c1408752b0 1 1` | `0x1421234d0` |  | Not handled (catalogued, not seen live) |
| `0xac` | `0xac` | - | writer: `2 1` | `0x140df9390` |  | Not handled (catalogued, not seen live) |
| `0xad` | `0xad` | CtrlClickSell | u8 route, u32 item, u8 | `0x140476f80` | 3 | Handled (wave 52); on a reward window choice, its pick (wave 102, assumed) |
| `0xae` | `0xae` | SellHeld | u8 route | `0x1404882e3` | 16 | Handled (wave 44) |
| `0xb5` | `0xb5` | - | writer: `2 1` | `0x14211ffa0` |  | Not handled (catalogued, not seen live) |
| `0xb6` | `0xb6` | - | writer: `2 1` | `0x14211fe30` |  | Not handled (catalogued, not seen live) |
| `0xb7` | `0xb7` | - | writer: `2 1` | `0x140b26410` (+2) |  | Not handled (catalogued, not seen live) |
| `0xb8` | `0xb8` | - | writer: `2 1 4` | `0x1403320f0` (+4) |  | Not handled (catalogued, not seen live) |
| `0xb9` | `0xb9` | - | writer: `2 1 4` | `0x1421200d0` |  | Not handled (catalogued, not seen live) |
| `0xba` | `0xba` | - | writer: `2 1` | `0x140c43260` (+1) |  | Not handled (catalogued, not seen live) |
| `0xbb` | `0xbb` | - | writer: `2 1 c141d08330 1` | `0x142124350` |  | Not handled (catalogued, not seen live) |
| `0xbc` | `0xbc` | EnterUiState | u8 route, u8, u8 (three builders: panels 0x140ae4264, 0x140b2660a, local player 0x142120490) | `0x140ae4264` (+2) | 143 | Ignored (sent on entering) |
| `0xc1` | `0xc1` | - | writer: `2 1 4` | `0x140afe4e0` (+1) |  | Not handled (catalogued, not seen live) |
| `0xcc` | `0xcc` | - | writer: `2 1 1` | `0x142124430` |  | Not handled (catalogued, not seen live) |
| `0xcf` | `0xcf` | - | writer: `2 1 1` | `0x140d76570` (+1) |  | Not handled (catalogued, not seen live) |
| `0xd0` | `0xd0` | CreateTownPortal | u8 route (the HUD's "Create a Portal to Town"; not sent while the player's `+0x8c08` is set or its stat `disable_player_portals` is not 0; input action 0x42 in `0x14016ff10`, the controller menu `0x140176950`) | `0x1421236f0` | 5 | Handled ("Town portal": the BasicTownPortal cast `0x1c8` skill `0x20009759`, the portal, S→C `0xb2`; `+0x8c08` is an input lock set by S→C `0x96`, not by the cast, so presses during the cast arrive and the server ignores them until its `lock_cancelling` ends, 2.21 s) |
| `0xd1` | `0xd1` | - | writer: `2 1 4` | `0x140c85760` |  | Not handled (catalogued, not seen live) |
| `0xd2` | `0xd2` | TradeAnswer | u8 route, u32, u8 | `0x1406520e0` (+16) | 4 | Handled (wave 44) |
| `0xd3` | `0xd3` | TradeOffer | u8 route, u32, u32, u16, 4 × u8 | `0x142123800` |  | Handled (wave 44) |
| `0xd4` | `0xd4` | TradeMove | u8 route, u32, u32, u8, u8 | `0x140481210` (+1) |  | Handled (wave 44) |
| `0xd5` | `0xd5` | - | writer: `2 1 4 4 1 1` | `0x140479a60` |  | Not handled (catalogued, not seen live) |
| `0xd6` | `0xd6` | TradeMoveAll | u8 route, u32, u32, u8, u8 | `0x140479a60` (+1) |  | Handled (wave 44) |
| `0xd7` | `0xd7` | TradeAccept | u8 route, ... | - |  | Handled (wave 44) |
| `0xd8` | `0xd8` | TradeUnaccept | u8 route, u16 | `0x140de7c20` |  | Handled (wave 44) |
| `0xdb` | `0xdb` | - | writer: `2 1 4` | `0x142124ce0` |  | Not handled (catalogued, not seen live) |
| `0xe7` | `0xe7` | RequestStashTab | u8 route, u8 kind, u16 tab | `0x1420fd5b0` | 10 | Handled (wave 47); a Map / Unique sub-stash record's is answered with S→C `0xe8` ("Special stash tabs") |
| `0xea` | `0xea` | - | writer: `2 1` | `0x140ae0a10` |  | Not handled (catalogued, not seen live) |
| `0xec` | `0xec` | StashTabOrder | u8 route, u8 kind, u8 n, n × (u16 tab, u16 position) | `0x142102db0` | 38 | Recorded (wave 87; per session, not saved) |
| `0xed` | `0xed` | RenameStashTab | u8 route, u8 kind, u16 tab, wstr | `0x142103490` | 8 | Handled (wave 57) |
| `0xee` | `0xee` | ColourStashTab | u8 route, u8 kind, u16 tab, u32 colour | - |  | Handled (wave 57) |
| `0xef` | `0xef` | - | writer: `2 1 1 2 8 1` | `0x142103890` |  | Not handled (catalogued, not seen live) |
| `0xf1` | `0xf1` | MoveStashTab | u8 route, u8 kind, u16 tab, u16 folder | `0x142102fb0` | 13 | Handled (stash folders) |
| `0xf2` | `0xf2` | - | writer: `2 1 1 2` | `0x1402ac600` |  | Not handled (catalogued, not seen live) |
| `0xf3` | `0xf3` | - | writer: `2 1 1 c141d08330` | `0x142103110` |  | Not handled (catalogued, not seen live) |
| `0xf4` | `0xf4` | - | writer: `2 1 1 2 1 1 1 c140140ee0 c140152c00 c141046060 c140152c00 c140191210 c141046060 c140152c00 c140140ec0 c14010c060 c142c26cc0` | `0x1402a0750` (+1) |  | Not handled (catalogued, not seen live) |
| `0xf8` | `0xf8` | AtlasTraverse | u8 route, i32 x, i32 y: a node's Location (the Traverse button of the Atlas panel's popup; 1.0 wire `0x106`) | `0x140c07300` (+1) |  | Refused (WORLD-10: read with Game_POE2_ENDGAME=1, a chat line, nothing opened or spent) |
| `0xf9` | `0xf9` | - | writer: `2 1 1` | `0x1404ef5b0` |  | Not handled (catalogued, not seen live) |
| `0xfa` | `0xfa` | - | writer: `2 1 4 4` | `0x140642760` |  | Not handled (catalogued, not seen live) |
| `0xfb` | `0xfb` | - | writer: `2 1 1` | `0x140628170` (+2) |  | Not handled (catalogued, not seen live) |
| `0xfe` | `0xfe` | SwapWeaponSet | u8 route, u8 set | `0x142124600` | 1 | Handled |
| `0x100` | `0x100` | - | writer: `2 1 c141d08330 1 1` | `0x140a6d7e0` (+2) |  | Not handled (catalogued, not seen live) |
| `0x101` | `0x101` | QuickDeposit | see InstanceStashPoe2; its raw u64 is the Map page shown (sub-stash key) | `0x1403b4d30` (+2) | 7 | Handled (wave 52; sub-stashes) |
| `0x102` | `0x102` | QuickDepositAffinity | see InstanceStashPoe2 | `0x142124100` |  | Handled (wave 52) |
| `0x103` | `0x103` | - | writer: `2 1` | `0x140498310` (+8) |  | Not handled (catalogued, not seen live) |
| `0x106` | `0x106` | QuickWithdraw | see InstanceStashPoe2 | `0x142124250` | 2 | Handled (wave 52) |
| `0x107` | `0x107` | CtrlClickMapDevice | u8 route, u32, 4 × u8, u32 | `0x142123b30` |  | Not handled (no map device) |
| `0x108` | `0x108` | - | writer: `2 1 4 1 1` | `0x142123c30` |  | Not handled (catalogued, not seen live) |
| `0x10a` | `0x10a` | CtrlClickThreeToOne | u8 route, u8 from-output, u8 from-main, u32 BE item (0,1 from the main inventory, 0,0 from the input, 1,0 from the output; class `0x1434fbb30`), with the Reforging Bench open | `0x140476f80` |  | Not handled (wave 106) |
| `0x10b` | `0x10b` | CtrlClickDivinationTrade | u8 route, u32, u8, u8 | `0x140476f80` |  | Not handled |
| `0x112` | `0x112` | - | writer: `2 1 4 1 1` | `0x142123c90` |  | Not handled (catalogued, not seen live) |
| `0x114` | `0x114` | - | writer: `2 1 4 1 1 1 4` | `0x1404aa8c0` |  | Not handled (catalogued, not seen live) |
| `0x115` | `0x115` | - | writer: `2 1 4 4 1` | `0x140456ff0` |  | Not handled (catalogued, not seen live) |
| `0x11f` | `0x11f` | - | writer: `2 1 4 1` | `0x142123e10` |  | Not handled (catalogued, not seen live) |
| `0x121` | `0x121` | - | writer: `2 1 4 1` | `0x142123cf0` |  | Not handled (catalogued, not seen live) |
| `0x122` | `0x122` | - | writer: `2 1 4 1` | `0x142123d50` |  | Not handled (catalogued, not seen live) |
| `0x123` | `0x123` | - | writer: `2 1 4 1 1` | `0x142123db0` |  | Not handled (catalogued, not seen live) |
| `0x126` | `0x126` | - | writer: `2 1 4 1 1 1` | `0x142123f70` |  | Not handled (catalogued, not seen live) |
| `0x127` | `0x127` | - | writer: `2 1 4 4 1 1` | `0x14054f521` |  | Not handled (catalogued, not seen live) |
| `0x128` | `0x128` | - | writer: `2 1 4 1 4 1 1` | `0x142123e70` |  | Not handled (catalogued, not seen live) |
| `0x129` | `0x129` | - | writer: `2 1 4 1 4 1 1` | `0x142123ef0` |  | Not handled (catalogued, not seen live) |
| `0x12e` | `0x12e` | - | writer: `2 1` | `0x1408d3850` |  | Not handled (catalogued, not seen live) |
| `0x131` | `0x131` | - | writer: `2 1 2` | `0x1408d37c0` |  | Not handled (catalogued, not seen live) |
| `0x135` | `0x135` | - | writer: `2 1 32 1 1 c141d08330` | `0x140db1660` |  | Not handled (catalogued, not seen live) |
| `0x136` | `0x136` | - | writer: `2 1 4 4` | `0x14041c560` |  | Not handled (catalogued, not seen live) |
| `0x137` | `0x137` | ChallengesPanel | u8 route, u8 | `0x1404b47b0` (+1) | 4 | Ignored ("challenges_panel") |
| `0x13d` | `0x13d` | ChatReady | u8 route | `0x141016430` | 78 | Ignored (chat setup 0x141016430, on entering) |
| `0x140` | `0x140` | ShopPurchase | u8 route, wstr, wstr, u32, u8 | `0x1406bd290` | 3 | Handled (wave 56) |
| `0x143` | `0x143` | CaravanStop | u8 route, u8 CaravanStops row (StopCaravanTown, from the World panel in the Act 2 caravan) | `0x1415ed500` |  | Handled when Game_POE2_LATER_ACTS=1 (wave 90; not seen live) |
| `0x144` | `0x144` | ShopBalanceRequest | u8 route | `0x1405a57a0` (+3) | 7 | Handled (wave 56) |
| `0x145` | `0x145` | ShopPackagePrices | u8 route, wstr, wstr | `0x140763e60` |  | Not handled (Steam checkout) |
| `0x148` | `0x148` | - | writer: `2 1` | `0x1408441c0` |  | Not handled (catalogued, not seen live) |
| `0x149` | `0x149` | - | writer: `2 1 c141d08330 1` | `0x140834800` (+1) |  | Not handled (catalogued, not seen live) |
| `0x14c` | `0x14c` | JoinChatChannel | u8 route, u16 channel (0xffff any), u8 kind (0 global, 1 trade), u8, u8 | `0x142138850` | 156 | Ignored (wave 87) |
| `0x152` | `0x152` | - | writer: `2 1 8` | `0x141019fe2` |  | Not handled (catalogued, not seen live) |
| `0x156` | `0x156` | - | writer: `2 1` | `0x142107a90` |  | Not handled (catalogued, not seen live) |
| `0x15b` | `0x15b` | ShopPointPackages | u8 route | `0x140763d30` | 20 | Ignored (wave 87; Steam checkout) |
| `0x160` | `0x160` | GuildCreate | u8 route, wstr | `0x140ab64b0` (+1) | 3 | Handled when Game_POE2_GUILDS=1 (wave 60) |
| `0x161` | `0x161` | GuildInvite | u8 route, wstr | `0x140a6d5c0` |  | Handled when Game_POE2_GUILDS=1 |
| `0x162` | `0x162` | GuildAcceptInvite | u8 route, u16 | `0x140ac7370` (+1) |  | Handled when Game_POE2_GUILDS=1 |
| `0x163` | `0x163` | GuildDeclineInvite | u8 route, u16 | `0x140ac73e0` (+1) |  | Handled when Game_POE2_GUILDS=1 |
| `0x164` | `0x164` | - | writer: `2 1 c141d08330 1` | `0x140c15df0` |  | Not handled (catalogued, not seen live) |
| `0x165` | `0x165` | GuildRemoveMember | u8 route, wstr | `0x142104720` |  | Handled when Game_POE2_GUILDS=1 |
| `0x16d` | `0x16d` | GuildSetStatus | u8 route, wstr | `0x140ab91f0` (+1) |  | Handled when Game_POE2_GUILDS=1 |
| `0x16e` | `0x16e` | GuildRename | u8 route, wstr | `0x140ab64b0` (+1) |  | Handled when Game_POE2_GUILDS=1 |
| `0x16f` | `0x16f` | Guild0x16f | u8 route, wstr | `0x140d8b210` |  | Handled when Game_POE2_GUILDS=1 |
| `0x173` | `0x173` | ExitToCharacterSelect | u8 route ("FourLogOut") | `0x14212edb0` | 1 | Handled (wave 87: the connection is closed; Game_POE2_EXIT_TO_SELECT=0 turns it off) |
| `0x178` | `0x178` | TargetLock | u8 route, u8 flags, [u32 object unless flags bit 0] | `0x1401355a0` (+5) | 16 | Ignored (wave 87) |
| `0x179` | `0x179` | - | writer: `2 1` | `0x142124c00` |  | Not handled (catalogued, not seen live) |
| `0x17a` | `0x17a` | AreaAudioReady | u8 route (act environment / vocal sounds loader) | `0x140f90670` (+1) | 143 | Ignored (on entering) |
| `0x17c` | `0x17c` | - | writer: `2 1 2` | `0x140645d80` (+2) |  | Not handled (catalogued, not seen live) |
| `0x17e` | `0x17e` | - | writer: `2 1` | `0x1404fc3d0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x188` | `0x188` | - | writer: `2 1` | `0x14051d590` (+1) |  | Not handled (catalogued, not seen live) |
| `0x18a` | `0x18a` | - | writer: `2 1` | `0x14051e130` |  | Not handled (catalogued, not seen live) |
| `0x18d` | `0x18d` | EndgamePinPath | u8 route, a list of Atlas Locations (WorldMapEndgamePage::SelectEndGamePin, its multi-pin mode `+0x61f`: the maps of a Ritual) | `0x140b96790` |  | Not handled (wave 105) |
| `0x190` | `0x190` | - | writer: `2 1` | `0x140e6a520` |  | Not handled (catalogued, not seen live) |
| `0x194` | `0x194` | - | writer: `2 1` | `0x14062dd25` |  | Not handled (catalogued, not seen live) |
| `0x198` | `0x198` | - | writer: `2 1 c141d08330 4 1` | `0x142125070` |  | Not handled (catalogued, not seen live) |
| `0x19c` | `0x19c` | - | writer: `2 1 4 1` | `0x140c2dec0` (+2) |  | Not handled (catalogued, not seen live) |
| `0x19e` | `0x19e` | - | writer: `2 1 1` | `0x142104cb0` |  | Not handled (catalogued, not seen live) |
| `0x1a1` | `0x1a1` | - | writer: `2 1` | `0x140fd0ca0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x1a5` | `0x1a5` | UseSkill | u8 route, u32 skill, u16 flags, ... target or cell | `0x14211ef20` | 1700 | Handled (wave 21 on; the dodge roll `0x103` answered with its `0x1c8`, PORTING-POE2.md "Dodge roll"; the interact action `0x2000c266` on the healing well since "The healing well") |
| `0x1a6` | `0x1a6` | UseSkillAt | u8 route, i32 x, i32 y (absolute cell), u32 skill; the input action `0x1401863a0` sends it instead of `0x1a5` when its byte `+0x211` has bit 0 (vtable `0x1434fb6c8`) | `0x140184cc0` (+1) |  | Handled (wave 84: framed at 15 bytes, taken as a re-aim of the held skill; not seen live) |
| `0x1a7` | `0x1a7` | UseSkillOnObject | u8 route, u32 object, u32 skill (vtable `0x1434fb8a0`); the object branch of the same input action | - |  | Handled (wave 84: framed at 11 bytes, taken as a re-aim onto the object; not seen live) |
| `0x1a8` | `0x1a8` | Aim | u8 route, i32 dx, i32 dy, u32 skill | `0x14211f1f3` | 3193 | Handled (re-aim of a held use; the dodge roll's are ignored: its action's `+0x128` is a no-op) |
| `0x1a9` | `0x1a9` | AimAtCell | u8 route, i32 x, i32 y, u32 skill (absolute cell) | - |  | Handled (framed by wave 87; wave 84's hold handler takes it as the relative 0x1a8) |
| `0x1aa` | `0x1aa` | AimAtObject | u8 route, u32 object, u32 skill | - | 19 | Handled (framed by wave 87; wave 84's hold handler: the hold goes on at the monster, also through a heavy stun; with `Game_POE2_HELD_RETARGET=1` answered with S→C `0x1cb`, see below) |
| `0x1ac` | `0x1ac` | ReleaseHeld | u8 route | `0x14211f360` | 1643 | Handled |
| `0x1ad` | `0x1ad` | ReleaseSkillKey | u8 route, u32 skill, u8 | `0x14211f3e0` | 15 | Handled (sprint, wave 43; a held skill's key, wave 84) |
| `0x1b4` | `0x1b4` | - | writer: `2 1` | `0x1406363f0` |  | Not handled (catalogued, not seen live) |
| `0x1bb` | `0x1bb` | AsyncTradeSetPrice | u8 route, u32 BE inventory, u32 BE item (bit 31: a note follows), wstr note (written always; writer `0x141f51ef0` jumps to `0x141d08330`) | `0x140251bf0` (+2), price dialog lambdas `0x140ca4e60`, `0x140ca4fb0` |  | Handled (wave 109: the price on a Merchant's tab item or the held item) |
| `0x1bc` | `0x1bc` | AsyncTradePriceAndMove | u8 route, u8 (source inventory +0x144 = 0x61), u32 BE item, wstr note, u32 BE tab inventory, u8 x, u8 y (writer `0x141f521e0`) | `0x140c8eb00` (lambda `0x140ca4df0`) |  | Handled (wave 109: a main inventory item priced into a Merchant's tab) |
| `0x1ff` | `0x1ff` | PauseRequest | u8 route, u8 | `0x142138aa0` (+1) | 153 | Handled |
| `0x200` | `0x200` | FriendRequestAnswer | u8 route, wstr account, u8, u8 ("FourSocialFriendAccept") | `0x140a6d6f0` | 3 | Ignored (wave 87) |
| `0x206` | `0x206` | - | writer: `2 1 4 4` | `0x140456ff0` |  | Not handled (catalogued, not seen live) |
| `0x20b` | `0x20b` | Shop0x20b | u8 route, u32 (shop window 0x1408b2be0) | `0x1408b2be0` | 2 | Ignored (wave 87) |
| `0x20d` | `0x20d` | Shop0x20d | u8 route, u32 | `0x1408b2c60` | 2 | Ignored (wave 87) |
| `0x211` | `0x211` | Shop0x211 | u8 route, u32 | `0x1408b2ce0` | 2 | Ignored (wave 87) |
| `0x213` | `0x213` | - | writer: `?` | `0x1408b2d60` |  | Not handled (catalogued, not seen live) |
| `0x217` | `0x217` | - | writer: `?` | `0x1408b33a0` |  | Not handled (catalogued, not seen live) |
| `0x219` | `0x219` | - | writer: `?` | `0x1408b3470` |  | Not handled (catalogued, not seen live) |
| `0x21b` | `0x21b` | - | writer: `?` | `0x1408b3220` |  | Not handled (catalogued, not seen live) |
| `0x21d` | `0x21d` | - | writer: `?` | `0x1408b3310` |  | Not handled (catalogued, not seen live) |
| `0x221` | `0x221` | InstanceDetailsReady | u8 route (after "Got Instance Details from login server") | `0x14101be30` | 142 | Ignored (on entering) |
| `0x224` | `0x224` | - | writer: `2 1 4` | `0x14080ea7c` |  | Not handled (catalogued, not seen live) |
| `0x225` | `0x225` | ShopListsRequest | u8 route, u8 | `0x1406a1e92` (+7) | 7 | Handled (wave 56) |
| `0x22c` | `0x22c` | PickCosmetic | u8 route, u8, u32, u8 | `0x140ea4bd0` (+4) | 1 | Handled (wave 56) |
| `0x22d` | `0x22d` | - | writer: `2 1 4 4` | `0x140ea70e0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x22e` | `0x22e` | - | writer: `2 1 4 1` | `0x140ea7150` (+1) |  | Not handled (catalogued, not seen live) |
| `0x22f` | `0x22f` | - | writer: `2 1 4` | `0x140ea7520` |  | Not handled (catalogued, not seen live) |
| `0x230` | `0x230` | - | writer: `2 1 1 1` | `0x140ea7740` |  | Not handled (catalogued, not seen live) |
| `0x231` | `0x231` | - | writer: `2 1 4 1` | `0x140ea77b0` |  | Not handled (catalogued, not seen live) |
| `0x23a` | `0x23a` | MysteryBoxOpen | u8 route, u32 | `0x140920a10` (+2) | 1 | Handled (wave 58) |
| `0x23b` | `0x23b` | - | writer: `2 1 4 4 4 4 4` | `0x140465580` |  | Not handled (catalogued, not seen live) |
| `0x23c` | `0x23c` | - | writer: `2 1 4 4 4` | `0x142126730` |  | Not handled (catalogued, not seen live) |
| `0x23d` | `0x23d` | TutorialDone | u8 route, u8 code | `0x14016ff10` (+29) | 109 | Handled |
| `0x23e` | `0x23e` | - | writer: `2 1 4` | `0x140da9690` |  | Not handled (catalogued, not seen live) |
| `0x240` | `0x240` | - | writer: `2 1 4 c1421e74c0 c1421e74c0 1` | `0x142126810` |  | Not handled (catalogued, not seen live) |
| `0x241` | `0x241` | - | writer: `2 1 4` | `0x14093d9a0` |  | Not handled (catalogued, not seen live) |
| `0x244` | `0x244` | - | writer: `2 1 2 2 1` | `0x142105460` |  | Not handled (catalogued, not seen live) |
| `0x247` | `0x247` | - | writer: `2 1 1 4` | `0x140ea2120` (+1) |  | Not handled (catalogued, not seen live) |
| `0x248` | `0x248` | - | writer: `2 1 4` | `0x140ea7f50` |  | Not handled (catalogued, not seen live) |
| `0x249` | `0x249` | - | writer: `2 1 4` | `0x140d85580` |  | Not handled (catalogued, not seen live) |
| `0x24b` | `0x24b` | - | writer: `2 1 4` | `0x140d56f80` |  | Not handled (catalogued, not seen live) |
| `0x24c` | `0x24c` | - | writer: `2 1 4 4 4` | `0x140d56be0` |  | Not handled (catalogued, not seen live) |
| `0x24e` | `0x24e` | - | writer: `2 1 4` | `0x140e1c2c9` |  | Not handled (catalogued, not seen live) |
| `0x259` | `0x259` | - | writer: `2 1` | `0x1404b8b10` |  | Not handled (catalogued, not seen live) |
| `0x25a` | `0x25a` | - | writer: `2 1` | `0x1404f7560` |  | Not handled (catalogued, not seen live) |
| `0x25c` | `0x25c` | - | writer: `2 1 1 1 1` | `0x140d6d1c0` |  | Not handled (catalogued, not seen live) |
| `0x25d` | `0x25d` | - | writer: `2 1 1` | `0x140d6d5f9` |  | Not handled (catalogued, not seen live) |
| `0x25e` | `0x25e` | - | writer: `2 1` | `0x140fabb91` (+1) |  | Not handled (catalogued, not seen live) |
| `0x25f` | `0x25f` | - | writer: `2 1 1` | `0x140d72390` (+1) |  | Not handled (catalogued, not seen live) |
| `0x273` | `0x273` | - | writer: `2 1` | `0x1404dfced` |  | Not handled (catalogued, not seen live) |
| `0x278` | `0x278` | - | writer: `2 1` | `0x140db7f60` |  | Not handled (catalogued, not seen live) |
| `0x279` | `0x279` | - | writer: `2 1` | `0x140db82b0` |  | Not handled (catalogued, not seen live) |
| `0x27b` | `0x27b` | - | writer: `2 1 1` | `0x140db80e0` |  | Not handled (catalogued, not seen live) |
| `0x280` | `0x280` | - | writer: `2 1` | `0x142126a60` |  | Not handled (catalogued, not seen live) |
| `0x294` | `0x294` | - | writer: `2 1` | `0x14018faf0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x299` | `0x299` | - | writer: `2 1 4 4` | `0x140e35456` |  | Not handled (catalogued, not seen live) |
| `0x29f` | `0x29f` | - | writer: `2 1 4` | `0x1404aa390` |  | Not handled (catalogued, not seen live) |
| `0x2a2` | `0x2a2` | - | writer: `2 1 4` | `0x140d9e380` |  | Not handled (catalogued, not seen live) |
| `0x2a7` | `0x2a7` | - | writer: `2 1 4` | `0x140e3d050` |  | Not handled (catalogued, not seen live) |
| `0x2aa` | `0x2aa` | - | writer: `2 1 4` | `0x140e3cfe0` |  | Not handled (catalogued, not seen live) |
| `0x2af` | `0x2af` | - | writer: `2 1 4` | `0x140e44f4d` |  | Not handled (catalogued, not seen live) |
| `0x2b8` | `0x2b8` | - | writer: `2 1 4 4 4` | `0x140480420` (+1) |  | Not handled (catalogued, not seen live) |
| `0x2c3` | `0x2c3` | - | writer: `2 1 4 1` | `0x140e2e906` (+2) |  | Not handled (catalogued, not seen live) |
| `0x2c4` | `0x2c4` | - | writer (slot 1 `0x141f54770`): `2 1 1 ? 1 1` | `0x142125b50` |  | Not handled (catalogued, not seen live) |
| `0x2c9` | `0x2c9` | - | writer: `2 1 4 2` | `0x142126df6` |  | Not handled (catalogued, not seen live) |
| `0x2cd` | `0x2cd` | - | writer: `2 1` | `0x140df9320` |  | Not handled (catalogued, not seen live) |
| `0x2ce` | `0x2ce` | ForeseeUseItemOn | u8 route, u16 number, 4 × u32 as `0x8f` | 1.0 `0x1404c57b0` (writer `0x14216cd60`) |  | Handled (Hinekora's Lock, ITEM-08; not seen live) |
| `0x2cf` | `0x2cf` | ForeseeUseTwoItemsOn | u8 route, u16 number, 6 × u32: the currency, a second item, the target | 1.0 `0x1404c57b0` (writer `0x14216cfe0`) |  | Answered as failed (ITEM-08; not seen live) |
| `0x2d0` | `0x2d0` | ForeseeUseTypeOn | u8 route, u16 number, u32 the type's HASH32, u32 inventory, u16, u16, u32, u32 the target, u8 | `0x14042e9d0`, 1.0 `0x1424fc3d0` |  | Answered as failed (ITEM-08; not seen live) |
| `0x2d5` | `0x2d5` | - | writer: `2 1 1` | `0x140e20790` |  | Not handled (catalogued, not seen live) |
| `0x2d6` | `0x2d6` | - | writer: `2 1 1` | `0x140e10e70` (+2) |  | Not handled (catalogued, not seen live) |
| `0x2d7` | `0x2d7` | - | writer: `2 1` | `0x140fcd750` |  | Not handled (catalogued, not seen live) |
| `0x2da` | `0x2da` | - | writer: `2 1 1` | `0x1408f4c70` |  | Not handled (catalogued, not seen live) |
| `0x2e0` | `0x2e0` | - | writer: `2 1` | `0x140c88eb0` |  | Not handled (catalogued, not seen live) |
| `0x2e4` | `0x2e4` | - | writer: `2 1 4 4 1 1` | `0x140ce7570` |  | Not handled (catalogued, not seen live) |
| `0x2e6` | `0x2e6` | InputToggle | u8 route, u8 on (input state +0x420) | `0x140172ab9` | 16 | Handled (the dodge roll's key: sent before the roll's `0x1a5` and after its `0x1ac`; its release ends the sprint's hold, `InstanceSessionPoe2.Sprint.cs`) |
| `0x2e8` | `0x2e8` | SprintContinuesWithMove | u8 route, u8 on (option "sprint_continues_with_move_input") | `0x141016430` (+1) | 143 | Recorded (wave 87: a released dodge key keeps a sprint while walking) |
| `0x2e9` | `0x2e9` | - | writer: `2 1 4 2` | `0x140c3cbb0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x2ef` | `0x2ef` | - | writer: `2 1 4 c141d08330 2 2`: a string, a u32 and two u16 row indices (75- and 31-byte rows), to the `[+0x1b0]` connection; likely the build planner (wave 101) | `0x140d02e90` |  | Not handled (catalogued, not seen live) |
| `0x2f0` | `0x2f0` | EndgamePinSelectOther | u8 route, i32 x, i32 y (an Atlas pin's Location; SelectEndGamePin mode `+0x621`: the Archon of Corruption's map, sent on the account session's connection) | `0x140b96790` |  | Not handled (wave 105) |
| `0x2f1` | `0x2f1` | - | writer: `2 1 4` | `0x140d02b20` |  | Not handled (catalogued, not seen live) |
| `0x2fe` | `0x301` | - | writer: `2 1 c141d08330 1 1` | `0x14211cc30` |  | Not handled (catalogued, not seen live) |
| `0x303` | `0x306` | AtlasBlocksRequest | writer (slot 1 `0x141f55b40`): u8 route, u8, then a u16-counted blob. On 1.0 (wire `0x327`, writer `0x14216df70`) u8 route, u8 n, n × (i16 x, i16 y, raw): the Atlas blocks to send, on the account session's connection | `0x142108110` |  | Not handled (WORLD-10: decoded statically, not framed) |
| `0x310` | `0x313` | - | writer (slot 1 `0x141f58320`): `2 1 2 2 ?` | `0x14215c790` |  | Not handled (catalogued, not seen live) |
| `0x31a` | `0x31d` | - | writer: `2 1 4 1` | `0x140a6f0c0` |  | Not handled (catalogued, not seen live) |
| `0x31c` | `0x31f` | CrossplaySetting | u8 route, u8 allowed (option "crossplay_disabled", negated) | `0x14101c320` |  | Ignored (wave 87) |
| `0x31e` | `0x321` | ClientErrorReport | u8 route, u16 n, n ASCII ("Buffer Underflow") | `0x1401102b0` | 5 | Handled (wave 87: logged) |
| `0x323` | `0x326` | - | writer: `2 1 1 c1421e74c0 c1421e74c0 1` | `0x1421247b0` |  | Not handled (catalogued, not seen live) |
| `0x338` | `0x33b` | - | writer: `2 1` | `0x1406574e0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x33a` | `0x33d` | - | writer: `2 1 4 4 4 4` | `0x14211c800` |  | Not handled (catalogued, not seen live) |
| `0x33b` | `0x33e` | - | writer: `2 1 4` | `0x1403314b0` (+2) |  | Not handled (catalogued, not seen live) |
| `0x33d` | `0x340` | - | writer: `2 1 4 1 1 1 1 1` | `0x1402fbbe0` (+1) |  | Not handled (catalogued, not seen live) |
| `0x340` | `0x343` | - | writer: `2 1 4 4` | `0x14030ef90` (+1) |  | Not handled (catalogued, not seen live) |
| `0x341` | `0x344` | - | writer: `2 1 4` | `0x14030ef90` (+3) |  | Not handled (catalogued, not seen live) |
| `0x346` | `0x349` | - | writer: `2 1 4` | `0x140310e00` (+1) |  | Not handled (catalogued, not seen live) |
| `0x351` | `0x354` | CheckpointListRequest | u8 route | `0x140f28e30` | 286 | Handled: answered with the checkpoint list, S→C wire `0x355` (wave 86 follow-up) |
| `0x353` | `0x356` | CheckpointTravel | u8 route, u8 the area map node's number (0 the waypoint, checkpoints 1 and up) | `0x140d05970` |  | Handled: travel beside it (wave 86 follow-up, not seen live) |
| `0x355` | `0x358` | Leaving | u8 route, u16 BE n, n bytes: u16 6 and the 0x360-byte client report (struct `0x1411ece60`; writer slot 1 `0x141f56400`); 871 bytes live | `0x14212f340` | 96 | Handled (framed whole by wave 108; the report is not read) |
| `0x356` | `0x359` | - | writer: `2 1` | `0x140110480` |  | Not handled (catalogued, not seen live) |
| `0x357` | `0x35a` | AreaReady | u8 route | `0x140ba82e0` | 143 | Ignored (on entering) |
| `0x359` | `0x35c` | - | writer: `2 1 4 4 1 1` | `0x1421082c0` |  | Not handled (catalogued, not seen live) |
| `0x35a` | `0x35d` | - | writer: `2 1 4 4` | `0x14025d830` |  | Not handled (catalogued, not seen live) |
| `0x35b` | `0x35e` | EndgameBlockAction | u8 route, u64 0, u8 index (WorldMapEndgamePage::CreateBlockUIElements lambda_10 `0x140bf9340`; 0x10 without a choice) | `0x140bf9362` (+3) |  | Not handled (wave 105) |
| `0x35f` | `0x362` | ShopEventLog | u8 route, u16 BE n, n event bytes (the shop's buttons append one byte each; event `0x28` sends; writer slot 1 `0x141f56bd0`) | `0x1406f57b0` | 3 | Ignored (wave 108: framed; the builder waits for nothing) |
| `0x360` | `0x363` | - | no C→S builder on this build (wave 93) | - |  | Not framed |
| `0x361` | `0x364` | AllocateGenesisPassive | u8 route, u16 BE node, u16 BE chosen option or 0 (class `0x1434fc540`, as `0x46`; the apply loop's mode 2, the Genesis Tree, route `+0x181`) | `0x1409a5390` |  | Framed (wave 93), read and logged (wave 101) |
| `0x362` | `0x365` | RefundGenesisPassive | u8 route, u16 BE node (class `0x1434fb5e8`, as `0x47`; mode 2, a refund) | `0x1409a5390` |  | Framed (wave 93), read and logged (wave 101) |
| `0x364` | `0x367` | - | writer: `2 1 4 4` | `0x14043cc80` (+1) |  | Not handled (catalogued, not seen live) |
| `0x365` | `0x368` | EndgamePinSelect | u8 route, i32 x, i32 y (an Atlas pin's Location; SelectEndGamePin mode `+0x620`: Delirium's map) | `0x140b96790` |  | Not handled (wave 105) |
| `0x36a` | `0x36d` | - | writer: `2 1 4 1` | `0x140fce010` (+1) |  | Not handled (catalogued, not seen live) |
| `0x36e` | `0x371` | CloseUi | u8 route, u8 the `0x98` kind of the window closed (`0x47` the Salvage Bench; writer `0x1415ecae0`) | `0x140de114b` |  | Framed at 4 bytes; handled with `Game_POE2_BENCHES=1` (wave 106; `CloseUiId` is code `0x36e`) |
| `0xfe01` | `0xb6` | RewardPick (1.0 only) | Buy placement layout with a compact final field | Renly, PR #8 | 16 bytes | Claim an open quest reward only. Ignore stale picks. |

The builder list's ids `0x0`–`0x1b` that are missing here belong to the login connection's dialect, or to builders
whose id the catalogue could not read.

## The S→C side: the server's messages against the client's readers (wave 93)

Every S→C message the PoE2 server builds was compared with its reader on build 26744644: the main factory
`0x142180510` (dword table `0x14218320c`) and the world factory `0x142197070`; raw read `0x1421a82d0`, object header
`0x141f5a300` (u32, u32, u8, u16), compact unsigned `0x1408746f0`, compact signed `0x141d09160`, wstr `0x141d08540`.
Wire ids are the code's from `0x2f1` up plus 3. No layout mismatch was found.

| Wire | Code | Reader | Checked |
|---|---|---|---|
| `0x24`, `0x5a`, `0x6b`, `0x6d`, `0x98`, `0xff`, `0x141`, `0x14a`, `0x229`, `0x239`, `0x242`, `0x2db`, `0x2f4` | same, `0x2f1` | fixed shapes | reads match |
| `0xe8` | same | `0x141f4ea90` → `0x141f5be10`: u8 route, u8 kind, u16 BE tab, u32 BE inventory (stash manager pre-filter `0x1420fd9b0` case `0x1420fda20`: PoE1's tab loaded `0xc8`) | match; sent for a sub-stash record's request ("Special stash tabs") |
| `0xdf` | same | `0x140ca8880` → `0x1425bb0f0`: flags bit 3 adds a raw u64 (the sub-stash key, inventory +0x158), bit 4 four u32 | match (key sent for sub-stash inventories) |
| `0x166`–`0x16c` | same | details `0x141f44b60` (3 wstr, u64, u16), member (wstr, u64, u8, u8) | match; `0x168` and `0x16c` live on 1.0 (PORTING-POE2.md, wave 60) |
| `0xd3` (1.0) | `0xc6` | `0x14253fc50` in build 27491293: the area's player list, where the client finds its own account name (layout: PORTING-POE2.md, wave 60) | match; live on 1.0, sent with guilds on |
| `0x64`, `0x1c8`, `0x1cd`, `0x1cf`, `0x1d3`, `0x1d5`, `0x1dd`, `0x1e0`, `0x1fc`, `0x1fe`, `0xa3` | same | world readers | match |
| `0x1eb` / `0x1ec` | same | `0x141f7a960` / `0x141f7af10` | flag order 0, 1, 7, 2, 3, 4, 5 matches; the trailing u32 list is the row's Implementation data, which the client indexes without a bound check (ContagionDebuff reads 8: an empty list crashed the client). `0x1ec` is the Buffs component's removal (`0x141dc2990` case `0x141dc2a8e`), an unknown instance is ignored. PORTING-POE2.md "Contagion crash" |
| `0x327` | `0x324` | `0x141f79f90`: u8, 3 × (u8, u8, wstr) | match |
| `0x2fa` / `0x2fc` / `0x2fd` | `0x2f7` / `0x2f9` / `0x2fa` | header + u32 + compact blob / compact length + bytes / header | match |
| `0xb2` | same | `0x142165270` (vtable `0x143521b48`; dispatcher case `0x1421337c2`, handler `0x142141b30`): u8, u8 flags, u8, u8, u32 device, u16, u8, u8, u8 n, n × (u32 portal, u16 area; if area: u16 variation, u8, u8, u8, wstr owner, u16-length string) | added with the town portal (PoE1's `0x8f`); not seen live |
| `0x1e4` | same | `0x141f7b0a0` (world, vtable `0x1435229d8`; handler `0x142143b00` case `0x142145509`): object header, u8 flags (bit 0 opened, bits 1, 2 → Chest `+0x169`, `+0x16b`), u8 → Chest `+0x16e`, u32 opener object. The opened bit turning on calls the Chest's vtable `+0xe8` (ClientChest `0x1416f0940`) with the opener: the open clip plays | added for the chest and breakable opening (PORTING-POE2.md wave 68, "The opening is S→C `0x1e4`"); not seen live |
| `0x1f2` | same | `0x1421962c0` (world, vtable `0x143522cd8`): object header, u16 NPCs row (speaker), u16 NPCTextAudio row, u32 delay ms, u8 mode, u8 interrupt, u32 bone hash | added with the barks (below); not seen live |
| `0x2ba` | same | `0x141f5a780` (world, class 0x68, vtable `0x143522a78`; handler `0x142143b00` case `0x1421444fb` → `0x141d885f0`): object header (unused by the case), u8 target kind (1: compact unsigned entity id; 3, 4, 8, 9 other forms), u32 BE Function name hash (`0x14010bf70`: MurmurHash2 over UTF-16LE), u8 argument mask (arg1…arg8), per set bit u8 count, u8 type (1: count × u32 BE entity ids; 0xb: count × i32 BE; other types by `0x1434fc7a0`) | added: a client Function's call, the server's `CallOnClient` (poe2-npcs.md, "The server's call of a client Function"); not seen live |
| `0x304` | `0x301` | `0x141f7b4c0` (world, class 0x38, vtable `0x1435227f8`; handler case `0x142145937` → `0x141e7fa60`): object header, compact length, bytes: u8 n, n × (u32 LE name hash, u8, u8 count, u8 type, value; 0xb is count × i32 LE; 1 (read by `0x141e8d110` itself) is count × u32 LE entity ids, an id the client does not have yet resolved when its object arrives (`0x141e81850`); count 0 removes the variable) | added: an object's GEAL variables (`this.x`, and an unprefixed name: lookup `0x142202c80`); integers for Count Geonor's rolls, an object for the fallen Hooded One's `controller` (2026-12-04); not seen live |
| `0x322` (1.0.1) | `0x2fe` | `0x1424832d0` (1.0.1, world factory `0x142586090`, class 0x38, vtable `0x143ae2d78`, shared with `0x31d`, `0x320` and `0x321`; handler `0x142531fb0` case `0x142533fb4` → `0x1421ae3f0`): the layout of `0x304` above | an object's GEAL variables on 1.0.1. The `0x304` of this code is not sent on 1.0: shifted it would be `0x328`, the Atlas; Contagion's wisps use `0x322` |
| `0x323` (1.0.1) | `0x2ff` | `0x142483390` (1.0.1, class 0x40, vtable `0x143ae2f78`; handler case `0x1425336c0` → the object's task list `0x1421bf860`): object header, u16 BE GameObjectTasks HASH16, u16 BE length (not compact), the task's own bytes. AddEffectPack (`0x2d87`, `0x141b28f70`): u8 flags, by flag u32 LE MiscEffectPacks row + 1 (1), f32 delay (8), f32 duration (2), f32 elapsed (4) | starts a client task on an object, here an effect pack; Contagion's wisps |
| `0x2e5` | same | `0x14217aff0` (instance factory `0x142180510`, class 0x20, vtable `0x143521528`): u8 route, u16 BE vendor event (NPCVendorDialogueConditions `_5`), u32 BE NPC object | added with the vendor lines (below); not seen live |
| `0x146` (1.0) | `0x134` | `0x142545cc0` (1.0, class `0x143ac7148`, writer `0x14216ac20`, dispatcher case `0x14250bec8`): u8 route, u8 (session `+0x2305`), u32 (`+0x2970`; a callback instead once in the world), u8 MiniQuestStates row (`+0x2328`), the scene a town takes at its next quest flag change; the one it is entered in is `0x1e`'s byte after the level (`+0x29`) | added with the caravan's side ramp (PORTING-POE2.md wave 99): sent before the local player, with the first two fields at their initial 0 because their meaning was not found; accepted live, where it does not lower the ramp on entering |

`0x2f4` / `0x2f5` (wire `0x2f7` / `0x2f8`, the lockstep frames): `0x2f5` sets world `+0x124` when it is read (intake
`0x1421439a0` → world vtable `+0x178` = `0x140b2afc0`); each `0x2f4` queues a frame with the `+0x124` of that moment, so
frames may differ in length; the client runs a frame once its accumulator covers that frame's length, applying its
messages at its start (`0x14213fac0` → `0x14213fec0`). The Gateway's frames and the measured waits are in
[poe2-hit-latency.md](poe2-hit-latency.md).

`0x1cb` (a new aim for the action in progress, "held retarget" in PORTING-POE2.md): reader `0x141f789d0` (vtable
`0x1434fe530`): object header, u16 action sequence, i32 x, i32 y (absolute cell), big-endian. The Actor handler's case
`0x142159d80` needs a negative sequence (or an actor that is not predicted), a re-aimable action (`0x141e69620`) and the
action's `+0x122` equal to the sequence (the `0x1c8` u16, `0xffff` from this server). It then calls the Actor's vtable
`+0x128` (`0x141e69710`), which the client's own re-aim outside lockstep also reaches (Player `+0x110`, `0x141de1cd0`).
The action drops its target object (`0x141988680` with null, unless its `+0x240`) and gets the cell through its vtable `+0x128`, a no-op in 1,173 of the 1,213 action vtables: an ordinary attack or spell then aims at its `0x1c8` cell, not at the new one ("Held retarget", why it is worse). The message carries
no object. The server sends it after a held `0x1aa` / `0x1a7` onto another monster, behind `Game_POE2_HELD_RETARGET=1`
(off by default). It cannot move the target highlight: the outline (Targetable `0x1417e96e0` on, `0x1417e9b00` off) is
switched only by input code, from the input target selector's `+0xa8` (SetTarget `0x1401a3510` → selector vtable
`+0x168` `0x1401a55f0`); no server message sets the selector. A held skill's next target reaches the client as the
next action's `0x1c8` object, which the hold already sends ("Held retarget", second pass).

`0x1c8`'s from-cell (compact x, y at `+0x2c`) is a position, not a hint ("Held skill and a direction move" in
PORTING-POE2.md). With sequence `0xffff` the Actor handler (case `0x14215949a`, `0x14215953e` on) builds the action and
calls StartAction `0x141e4d4d0`, which stores the cell at Actor `+0x3bc` (`0x141e4dc1d`) and the action in the queued
slot `+0x248`. When the queue promotes it (`0x141e50030`), a lockstep client (network mode 2) is put at that cell whenever
it differs (`0x141e5008e`–`0x141e50144`, `0x141de8e70`); mode 1 only from 46 cells (`0x844` squared). A cell of
`0x80000000` skips it, which only the Actor's creation blob uses (`0x142157e8a`); the same cell also becomes the action's
`+0x180`, so this server does not send it. No flag of the message keeps the current position. The queued slot does not
hold a `0x1c8`'s action: the case marks it `0x8000` (`+0x142`), the queue's test `0x141e4e340` passes that flag at once
(`0x141e4e3ed`), and the pass ends the current action and promotes the new one (live: 1,466 of 1,466 became current at
once). The client's own queue rule (lock_cancelling windows, the same skill waiting, the 400 ms
`action_allowed_queue_time_override_ms`) is the server's to apply before it sends the `0x1c8` ("The action queue" in
PORTING-POE2.md). The sequence path
(`>= 0` with a predicted actor) only corrects from 92 cells (`0x2110` squared) and starts nothing.

The `0x1c8`'s u32 skill (`+0x34`) must be a skill of the Actor's manager (vtable `+0x168`, sorted list `+0x148`,
searched by the skill's u32 `+0x40` at `0x14215954d`–`0x142159651`); an unknown id builds no action and the message
is dropped silently. A **basic action** (an `.ot` `basic_action`, e.g. Character.ot's Move, Interaction,
BasicTownPortal) is such a skill from the Actor's type, with **id = ActionTypes HASH16 | `0x20000000`** (the ClientActor
constructor `0x142156ad0` → `0x142198dc0`, `bts r15d, 0x1d` at `0x142198f68`; action u16 `+0x44` = HASH16): Interaction
`0x2000C266` (the client's own `0x1a5`), BasicTownPortal `0x20009759`, Emerge `0x20004101`, ChangeToStance2
`0x200016c4`. PoE1's `HASH16 & 0x3fff` names nothing here (the town portal's first `0x1c8` with `0x1759` played no
cast, live 2026-11-30). No skill-list entry is needed for them.

The dodge roll plays only from this `0x1c8` too (skill `0x103`, the target cell the client's aim, "Dodge roll" in
PORTING-POE2.md). Its action (DodgeRoll `0xed4c`, vtable `0x14343d450`) rolls max(distance, 10) cells, the distance
`dodge_roll_travel_distance` (`0x57fa`, from the skill record) × √(1 + `movement_velocity_+permyriad` / 10000)
(`0x141ab6890`), towards the target cell, or along the Actor's direction walk when it has one (`0x141b9a610`); with
no travel distance it does not move (`0x141b9abc4`). Its own queue time is 100 ms (its
`action_allowed_queue_time_override_ms`).

The pools of `0x1cf` (handler `0x141d9c120`): 0 life `+0x1a8`, 1 mana `+0x200`, 2 energy shield `+0x240`, 3 `+0x298`,
4 `+0x2e0`, 5 `+0x330`; the constructor `0x141d93aa0` ties `+0x1a8` / `+0x200` / `+0x240` to the stats
`life_` / `mana_` / `energy_shield_recovery_per_minute`, so mana is pool 1.

**Damage over time on the life bar** (1.0.1, read in the client; the drain seen there on 2026-12-25). The Life component's tick (`0x1421f6f00`,
not run in a pause) calls the life pool's frame `0x1421f85a0`: each of these stats of the object × dt / 60 comes off the
life, its value as sent by `0x1d3`:

| key | stat | reason | at 0 |
| --- | --- | --- | --- |
| `0xc59` | `total_damage_taken_per_minute_to_life` | 1 | the client plays the death |
| `0x49c8` | `total_self_damage_taken_per_minute_to_life` | `0x15` | the same |
| `0x1b0d` | `virtual_life_degeneration_per_minute` | 5 | the same |
| `0xc5c` | `total_self_nonlethal_damage_taken_per_minute_to_life` | `0x15` | stops at 1 |
| `0x4d7f` | `life_lost_per_minute_nonlethal` | 5 | stops at 1 (`0x1421f7c2a`) |

The server sends the last (1.0.0: `0x4d7d`), so a death stays its own to tell. The pool keeps the part of a point as a
float at `+0x30`, negative while it drains (`0x1421f7b92`); `0x1cf`'s first u32 is stored there as it is (`0x1421f6b78`).
While the drain runs the server sends no `0x1cf` for the damage over time it deals; it sends one for a hit, a death, the
drain's end, and when the client's bar must have come apart from its own (`MonsterLifeUpdates`). A whole point left in that
fraction is not drawn until a drain runs, so the server keeps it above -1.

The bars over the monsters and at the top draw whole points and do not ease: both take `0x1421f9890`, the pool's int life
(`+0x38`) / int maximum (`+0x34`), when that int changes (mini bar: listener `0x1402a8280`, drawn at `0x1402ab550`; target:
`0x140480fb0` and `0x140485400`, drawn at `0x140485ba0`). The fraction at `+0x30` is not in it. So a monster of 20 life
falls 5 % at a time whatever is sent. The official game's bars were seen (2026-12-25) to fall in steps in low-level areas
too and evenly in high-level ones, where a point is under 1 % of the bar.

The last four bytes of `0x1cd` (reader `0x1419a3de0`, hit `+0x89..+0x8c`, read unless the hit is a miss) are the
heavy stun, freeze, electrocute and pin build-ups, each a small float (`0x141e47240`: e = byte >> 5,
m = byte & 31, (1 + m/32) × 2^(e−7), or m × 2^−11 for e = 0; `0xff` full), as a share of the target's base threshold
(wave 92). The server sends them with `Game_POE2_STUN_BAR=1` and zeros otherwise, as before; no other message sets
the stun bar.

**Which action a `0x1cd` plays with** (projectile hits, 2026-12-01). The kind byte (reader `0x1419a3de0`): bit 0 apply
now (`+0x98`), `0x10` u16 sequence (`+0x90`), `0x20` u8 detach index (`+0x92`), `0x40` u8 (`+0x93`, its top 3 bits the
skill part `0x141980eb0` reads stats for), `0x80` u32 (`+0x9c`), `0x02` u8 miss (`+0x58`), then the target. The handler
(`0x141e56ae0`) and ProcessDamagePackageInternal (`0x141e59bb3`) find the action: with an index, the owner Actor's
detached list `+0x270` entry whose `+0x122` and `+0x124` match; without one, the current action `+0x238` (and `+0x240`
in the handler) by sequence; no sequence, none. Only with an action does the package get the skill's stats, the
action's `+0x450` / `+0x458` calls, the hit-dealt signal with the action (`+0x548`) and the action's hit events
(`0x141e5ebd0` id `0x6876`, script event `0xec622361` on action `+0xa8`). An action detaches by cloning itself
(vtable `+0x7a0`; base copy constructor `0x14197a7b0` copies the id `+0x120` and sequence `+0x122`, zeroes `+0x124`,
shares the counter `+0x188`) and `0x141987cd0` (index into `+0x124`, flag `+0x144` |= 2, pushed on `+0x270`), with the
index from the counter (`0x14142b780` → `0x141987ee0`: created at {1, 0}, returns byte + 1, so 2 for the first clone).
Live, every player spell hit reached the package with a null action (`poe2-hit-timing.js`, the server sent kind
`0x01`); GGG's PoE1 server names index 2 on a bow shot's hit.

*The clone is short-lived* (second pass, live `logs/combat-client-20261201b.log`, Spark, 803 hits). A clone is in
`+0x270` only until it finishes (`Finish` `0x141987e30` sets `+0x144` bit 4); the Actor's update then flushes and
erases it (`0x141e52624`: vtable `+0x110` = `0x141e5a7c0`, erase at `0x141e5a8db`). The generic ProjectileAction volley
(`0x141b19bd0`) detaches a clone only when vtable `+0x818` (`0x141b16990`: spiral or sequential firing stats) says so,
with index = the parent's `+0x124` + 1 (`0x141b19edf`), and finishes it right after firing (`0x141b19f6d`) unless
`0x141b2d7d0` keeps it for a sequential volley; Spark's index-2 clone comes from the counter path of its own action
class (not decoded). The clone is made in the animation pass of the contact frame, after that frame's messages (each
hit sent with the release logs `hit_in` before the frame's `contact` event). Live, an index-2 hit found the clone only
from the contact to 110–160 ms after it (141 of 803); the release's
own hits (zero flight: a monster beside the player) came before it and the farther hits after it, all with no
action. Without an action the handler passes a zeroed stats pair (`0x141e56c00`) instead of the skill's
(`0x141980eb0`; Spark's stats include `damage_hit_effect_index` 1009): no hit effect. The cast itself was the current
action (`+0x238`, sequence `0xffff`, Spark) at 786 of the 803 hits. The clone and the cast share the action id
(`+0x120`), the skill (`+0xf8`) and the sequence, so the stats, the action's hit calls (all 100 projectile action
vtables have `+0x450` = `0x14010c9b0`, a no-op; `+0x458` is the base `0x141a4c6e0` in 97) and the hit events
(`0x141e5ebd0`: the Actor's table `+0x450` by action id) are the same with either. A queued hit (kind bit 0 clear,
queued in `+0x288` at `0x141e56ccb`, sorted by (sequence, index, `+0x93` & 0x1f, target) `0x141993040`) does not help:
at the action's hit point (`0x14197d780`, key byte = skill part << 5 | the action's counter `+0x141`) or end
(`0x141e5a7c0`) the queue's pass (`0x141e56e20` → `0x141e57020`) plays only entries with bit 0 set; an unconfirmed one
goes to Actor vtable `+0x320` (`0x14010c9b0`) or stays until a confirming message (Actor case `0x14215a7d4` →
`0x141e567d0`, key + apply flag), which looks the action up as the hit itself does.

So the server binds a player projectile's hit to the cast while a cast of that skill is the client's current action
(kind `0x11`, sequence `0xffff`: `InstanceSessionPoe2.PlayerProjectileHit`), and to the first clone (kind `0x31`,
index 2, `InstanceSkillsPoe2.ProjectileHit`) once the action has ended or a move has dropped it
(`Game_POE2_PROJECTILE_HIT_CAST=0`: always the clone; `Game_POE2_PROJECTILE_HIT_ACTION=0`: kind `0x01`). A hit after
both the cast and the clone have ended still plays with no action. Not decoded: what the projectile itself draws on
contact (Spark's `impact_01`, `spark_projectile.ao`). Spark's own action class (`0x7859`, vtable `0x14347c410`) makes one
clone per spark (indices 2, 3, … from the cast's counter) and flies each on a path seeded from the sequence, the index,
the repeats and the caster's id (PORTING-POE2.md, "Spark's sparks"); no message carries a seed.

**Stuns ride on `0x1cd`** (the player's stun, wave 82). Flag `0x400` makes the reader (`0x1419a3fa5`) read one more
u16 BE after the four bytes, the stun in milliseconds (hit `+0x50`), as PoE1's `0x1af`. A heavy stun byte of `0xff`
(or a full bar on the client) marks the hit heavy (`+0x55` bit 0, lambda `0x141e58090`), with `+0x50` the target's
`base_heavy_stun_duration_ms` (1000 without the stat). ProcessDamagePackageInternal (`0x141e59ac7`) then calls the
target Actor's vtable `+0xe0` (`0x141e60970`): a heavy hit plays HeavyStunForward (the angle byte − facing + 180° within
90–270°, or `is_sprinting`, or `all_hits_stun_you`) or HeavyStunBack (Animation rows 233 / 232; HeavyStun 231, then the directional TakeHit, when the Actor lacks them), a
`0x400` hit TakeHitForward / Backward / Left / Right (146–149) from the angle byte against the facing. Both go through
vtable `+0x100` (`0x141e601a0`, InterruptActionsForDuration): mode 1 heavy, 3 light. `+0xd8` (flag `0x40`, blocked) plays
Block (66), `+0xe8` (`+0x55` bit 2) Electrocute (262–265). A player is immune to heavy stun (`0x141e578b5`) unless
`player_is_not_inherently_immune_to_heavy_stun` or `all_hits_stun_you`, or an Actor state the server does not see.
`0x1fc` calls the same `+0x100` with mode 0 and the row as given: live 2026-11-30 the player (IntFour) has no row 231 or
5 (Client.txt "InterruptActionsForDuration attempting to interrupt object that doesn't have the animation"), so the
server stuns the player through `0x1cd` with `Game_POE2_STUN=1`, and monsters still through `0x1fc`.

`0x3a` (the passive tree, wave 101): its second u16 (+0xaa) is the **ascendancy points**, not refund points
(`0x141eac700` compares the ascendancy nodes with `+0x2d8`, which it fills); its class byte (+0xae → tree +0x2b8) holds
the Characters row in bits 0–4 and the Ascendancy ClassNo in bits 5–7 (`0x141eafea0` / `0x141eb5d30` →
`0x142611000`). The server sends the ascendancy bits and points with `Game_POE2_ASCENDANCY=1`.

`0x98` (open a panel; dispatcher `0x142120660`) kinds decoded in wave 106: **`0x47`** the Salvage Bench window (case
`0x142121b61`, listeners at local player `+0x3b50`, {first u32, first u32 ≠ 0}; sent with the bench object, behind
`Game_POE2_BENCHES=1`), **`0x3e`** the Reforging Bench (ThreeToOne) panel (case `0x1421217c3`, listeners `+0x4fd0`;
not sent), `0x3a` the Expedition panel (`+0x798`). Wave 102 read the client's screen table (24-byte entries: UTF-16
name, length, kind; CharacterPassiveTreeScreen's at `0x142f6a900`), which an NPC script's `SendOpenScreen( Name, n )`
uses: WaypointScreen 0, StashScreen 1, GuildStashScreen 2, UnifiedCraftingBench `0x2b`, CharacterPassiveTreeScreen
**`0x41`** (the Hooded One's respec sends it with 1), CurrencyExchangeWindow **`0x44`**, SkillGemPanel `0x46`,
SalvageWindow `0x47` and the rest (`Poe2Screens`); sent behind `Game_POE2_OPEN_SCREENS=1`. **`0x49`** is
AsyncTradeStashWindow, the async trade stash with the Merchant's tabs (listeners `+0x1050` → `0x140ff1820`, the panel at
game UI `+0x700`; Ange's "Manage Shop"; the `/merchant` command sends it, PORTING-POE2.md wave 57).

`0x2e1` (stash manager case `0x142101198`, reader `0x14217c3f0`; wave 109): the Merchant's tabs' sold items. u8 route,
compact uint n, n × (u64 raw, meaning not decoded; u32 BE price currency BaseItemTypes HASH32; u32 BE amount; u8 in this
league; u16 BE length + the sold item), u8 new. New = 1 fires the stash manager's `+0x9b0` listeners (game UI
`0x140fefeb0`: sound FourCurrencyExchangeCompleteOrder, ClientStrings2 AsyncTradeSoldItemNotification per record) and
appends to a loaded Sales History; 0 replaces the Sales History. The server sends 1 for each local sale and 0 with
`/merchant` (PORTING-POE2.md, wave 109).

The Currency Exchange (wave 109, decoded statically, not built): wire ids on build 26744644 (code ids are 3 lower).
C→S `0x33b` request orders (route only), `0x343` market query (u32 lower hash, u32 higher hash), `0x344` item market
list (u32 hash), `0x349` gold fee of the I Want item (u32 hash), `0x33d` place (u32 want hash, u32 have hash, u32 want
amount, u32 have amount), `0x33e` close (u32 order), `0x340` collect (u32 order, u8 side, u8 single, u8 noCtrl, u8 x,
u8 y). S→C `0x33c` the orders (compact n, orders, u8 slots; until it arrives the window says "closed"), `0x346` one
order, `0x347` the market (u32, u32, two vectors of {u16 a, u16 b, 8 raw stock}), `0x345` item list, `0x34a` the fee
(u32 hash, u32 fee, u8: 0 cost = amount × fee, else ceil(amount ÷ fee)), `0x34c` an error (u16 BackendErrors row + 1),
`0x34b` "an order completed". The layouts, addresses and what stays open: PORTING-POE2.md, wave 109.

`0x2dd` (stash manager case `0x142100a22`, reader `0x142178350`): u8 route, compact uint n, n bytes into the stash
manager's +0x3a38, the gamble vendors' remaining stock per act (index act − 1), which the buy window in mode 3 shows as
"{n}/100" (`0x140619bf0`; PORTING-POE2.md, wave 71's Finn). Not sent.

`0xa8` (the quest reward window, wave 102): its own class in the main factory (vtable `0x143520e38`, reader
`0x1421662e0`): u8 route, u32 BE the reward inventory, u16 BE the QuestRewardOffers row, bit 15 a flag (`+0x1e`; the
row `& 0x7fff` at `+0x1c`), PoE1's `0x87` with the route byte. The local player dispatcher `0x1421160a0` (case
`0x142116d6a`) sets the dialogue state `+0x81d0` = 2, calls the listeners at `+0x12d0` with (inventory, row) and plays
"FourQuestReward"; the game UI's listener there is `0x140ff0780`, which opens the panel at game UI `+0x860` through
`0x140ddbce0`. The server sends it after the choices' inventory (`0x600`, manager 1: `0xdf`, `0xde`) for every offer
that is not the direct hand-over of one quest item (QuestRewardOffers `_6`; the official server opened it for Renly's
single gem, live 2026-12-01); `Game_POE2_REWARD_WINDOW=0` gives the first item instead. `0xa6` has the same layout,
but the shared class `0x1434fb900` and the dispatcher's default case: not the window. See [poe2-quests.md](poe2-quests.md).

`0x1f2` (an NPC says an NPCTextAudio line: voice, speech bubble and subtitle; the server's SendTextAudio) was found by
the NPCTextAudio row size: `imul rcx, rdi, 0x8f` at `0x142143d07` is in the world handler `0x142143b00`, case
`0x142143bb1`. The case looks up the NPCs row (`Data/Balance/NPCs.dat`, row size `0xbf`) and the NPCTextAudio row (a row
past a table is read as none) and calls the instance's vtable `+0x220` (`0x14168e240` in the game's instance vtables
`0x1430f7228` / `0x1433b2608`) with (speaker, line, object, delay, mode, 0, interrupt, 1, bone). Object 0 plays the
line with no object; an object the client does not have yet keeps the line until it is created (instance `+0x878`).
The bone is a hash looked up in the object's ClientAnimationController (`0x14286f260`); 0 is the object itself. The
client's own GEAL PlayTextAudio (`0x1418d3560`) and QueueTextAudio (`0x1418d2a50`) reach the same `+0x220` with
mode 1 and 2 and interrupt 0, so the server sends mode 1 (Play) and 0. The player (`0x14168d460`, slot `+0x228`): the
row's chance (`_14`, +0x7a, percent), a line with a priority (`_7`, +0x3a) waits for the lines playing
(`0x14168c7a0`) and is dropped instead in mode 1 when it would have to wait, interrupt set fades out lower-priority
lines (`0x14168ca70`), and the row's Id is kept for its `_8` ms (+0x3e, `0x14168dbb5`; the barks' 100000) so that a
repeat within that time is dropped (`0x14168d5b4`). See [poe2-npcs.md](poe2-npcs.md) ("Barks").

`0x2e5` (a vendor says its line for an event; the vendor lines in [poe2-npcs.md](poe2-npcs.md) "Barks"): the per-player
dispatcher `0x1421160a0` (case `0x14211a41e`, its third jump table `0x14211aa40` / `0x14211ab38` from `0x261`) looks the object
up (0: the NPC in dialogue, `+0x81d8`) and calls the instance's slot `+0x230` (`0x14168e570`, at `0x1430f7458` /
`0x1433b2838`) with the u16 kind, which plays the NPC's NPCVendorDialogue row for it. The client plays the open, close
and buy kinds (the vendor window `0x140612f30` / `0x140613160`, the buy callback `0x14064f640`); the server sends sell (1)
and buyback (7).

`0x6d` (the death panel, wave 107): reader `0x142163fe0`, wave 23's layout (u8 `+0x10`; flags bit 0 `+0x1a`, bit 1
`+0x1b`, bit 2 `+0x18`, bit 3 `+0x19`, bit 4 `+0x1c`). Which flags show "Resurrect in Town" (ClientStrings 757) and "in
Hideout" (758) is not mapped; the panel's buttons `+0x350` / `+0x358` (gated on `+0x3b1`) are likely the revive-coin
purchase.

The five "Buffer Underflow" reports (`0x31e`) in the logs all come from 2026-11-29 16:09–16:23, after an equipment
change. That was the Actor's and the look's `0x2f9` going to the component one below their own (7 = PlayerClass,
fixed then to Inventories 8 / Actor 9). No report followed in the later logs (about 1,500 `0x324`, 270 `0x2f9`,
180 `0x1d3`).

## Open points

- **The Atlas and Genesis trees' requests** (`0x46`–`0x48`, `0x361` / `0x362`; mapped statically in BUILD-07,
  PORTING-POE2.md). Still to see live: any of them, and what the server answers. The ascendancy selector's opening
  message for `0x41` is open too.
- **Inventory omen feedback (ITEM-09).** In a local 1.0 item catalogue, all 45 toggleable types
  used `Metadata/Items/Currency/Omen...`. The old `/Omens/` check matched none. The new check
  recognizes all 45. This identifies the item type only.
  - On build 27643583, restoring an Omen of Greater Exaltation with `Toggleable` used to throw in
    `Item.Payload` before the first right-click. The server now preserves the original stack off the
    inventory grid until it has a compatible writer. It remains unavailable and inactive. The
    [recovery test](../../tests/GameServer.Core.Tests/CraftingPoe2Tests.cs) checks the backpack,
    personal stash and guild stash across a catalogue change. The component layout is unknown.
  - With the existing serializable test fixture, a right-click toggles `ActiveOmens` without a reply.
    A refused Exalt and a successful Armourer's Scrap preserve the active omen. An Exalt on a rare
    wand spends the omen and adds two modifiers. Cancelling first leaves the omen and adds one modifier.
  - A live check still needs the original component, the inventory indicator after both clicks
    and a comparison with the server state after each craft.
- **The leave report (`0x355`).** Framed whole since wave 108 (u16 n, then u16 6 and 0x360 bytes); its contents are
  not read. Read struct `0x1411ece60` to learn what it carries; its size suggests performance figures.
- **The caravan's stop travel (`0x143`, wave 90).** Statically from StopCaravanTown `0x1415ed500`, behind
  `Game_POE2_LATER_ACTS=1` and never seen live. The server answers with `0x2f1` at once; the client may expect its
  caravan's 5 s travel to play first. Whether the client has the CaravanTravel plugin (and sends `0x143`) or sends a
  plain `0x5b` from the pin is also to see. On 1.0 (StopCaravanTown `0x141815a90`) the client reads the stop from the
  quest flags `Act2CaravanLocation0`–`3` while `CaravanStopping` is set, and shows that stop's doors at both ramps. Its
  listener for these flags (`0x1418158e0`) may answer with `0x143` (wire `0x155`), which this server takes as a travel:
  the server sets none of them until that was seen live.
- **The quest reward window's pick (wave 102).** On 1.0, Renly's window opens with server wire `0xb5`
  (code `0xa8`). The client returns wire `0xb6` for placement. The server measures the same body as a buy
  (`0xb8`), checks the open offer and ignores a stale pick. See [PR #8](https://github.com/Ehco/LocalExile2/pull/8).
  Confirm the older `0xa9` and Ctrl-click `0xad` paths on 0.5.5 separately.
- **The Atlas panel (wave 105, WORLD-10).** `0xa0`, `0x18d`, `0x2f0`, `0x303`, `0x35b` and `0x365` are decoded statically
  and not framed. `0xf8` runs a node's map and is refused: the Location it names is no node of the server's Atlas. The
  Locations, the S→C state and what is missing are in PORTING-POE2.md, "The Atlas panel's Locations".
- **`0xec`** is kept for the session only. Tab lists sent later still give each tab its index as its position. Keeping
  the order needs a field in the account's stash save.
