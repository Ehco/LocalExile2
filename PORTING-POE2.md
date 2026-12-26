# LocalExile2 · PoE2 development history

These numbered notes document the development of the PoE2 port. They include historical observations and references to tools and builds that have since changed. For active instructions, use [1.0 development](Agents/docs/poe2-1.0.md), [current status](Agents/Status.md) and the [feature roadmap](Agents/Roadmap.md).

The [original project notes](https://github.com/Ehco/LocalExile2/blob/965c2b49796275cbb06e1e192415cb5a9aea9ae3/PORTING-POE2.md) remain in Git history. The current build runs only the PoE2 server.

## Wave 1.5 — live capture against the real client (2026-10-31)

`scripts/re/capture_login_session.py` + `login_capture_stub2.py` captured the
real client's first login message by redirecting `gateway_list.txt` (UTF-16LE,
gateway named `America` to match `gateway_id=America` in
`poe2_production_Config.ini`) to a local stub:

- **The client connects at the login screen and speaks FIRST**, before any
  credentials: C→S `0002 | 0080 | <128 B ephemeral DH public> | 0000` — 134
  bytes, byte-for-byte the same framing as PoE1's login handshake.
- The static DH half is still in play (no static public on the wire), so the
  client static private key must be in the binary — raw 384-byte blob at
  SPKI+0x350 (recon finding 7).
- The stub's dummy S→C reply (right framing, wrong key/sig) was accepted at
  the transport level; the client stays connected awaiting a valid DSA
  signature (`data/login-capture2.txt` has the full dump).

**Consequence:** `LoginKeys`/`LoginHandshake`/`LoginCrypto` port as-is once the
PoE2 `ClientImage` offsets are derived — the wire format of the first exchange
is unchanged.

## Wave 2 — live handshake exchange captured (2026-10-31, post-restart run pending)

`login_capture_stub2.py` (server-speaks-first) + the LOG IN click:

- The PoE2 client **connects to the gateway at the login screen** (no click
  needed) and immediately sends its 134-byte C→S `0x0002` — framing identical
  to PoE1 (`0002 | 0080 | <128 B ephemeral DH public> | 0000`). **Client
  speaks first**, same as PoE1.
- The stub's dummy S→C `0x0002` reply (right framing, dummy key+sig) got
  **no response** — the client stayed connected ~90 s, sent nothing more, then
  the connection dropped on idle timeout. So either the S→C framing differs
  in PoE2 or the client silently discarded the unverifiable signature. The
  code path in recon finding 7 matches PoE1's, where a failed DSA check
  ("General Rhoa Failure #3") ends the handshake without a reply, so silent
  discard is the expected result.

**Consequence:** the login handshake is close to PoE1's; the port's next
concrete deliverable is a *real* S→C `0x0002`. Both inputs are now mapped
(`ClientLayout.Poe2_055e`): `GameServer.Auth keygen` reads the client static
private and the DSA domain, and `patch` swaps the verify key `y` and the
server static public at SPKI-0x180. Wave 3 does exactly that.

## Wave 3 — handshake accepted by the patched client (2026-11-03)

Setup: `GameServer.Auth keygen` + `patch` on the PoE2 exe (636 bytes differ, all inside
the server static public at SPKI-0x180 and the DSA `y`), a small harness that
answers the client's `0x0002` with the repo's unchanged `ServerHandshake` and
decrypts everything the client sends next with the resulting ciphers.
Redirect: hosts maps `mel.login.pathofexile2.com` to 127.0.0.1 and
`gateway_id=Australia`, so the client dials port 21265 (no `gateway_list.txt`
edit needed).

Launching the patched copy: the Steam launcher stub (`PathOfExile_x64Steam.exe`)
checks GGG's Authenticode signature, so run the patched copy directly from the
install dir with `--nopatch`. Without `SteamAppId=2694490` (and
`SteamGameId`) in the environment the client quits before
`Steam is loaded!`; with them it starts normally.

Result (client build `d46f4c27…`, `poe2_production/tags/0.5.5e`, revision 326410):

- The client connects at the login screen, sends its 134-byte `0x0002`, and
  **accepts the locally signed S→C `0x0002`** (190 B) — it carries on instead
  of going silent as it did with the dummy reply in wave 2.
- **C→S decrypts with the PoE1 key derivation unchanged.** The proof is the
  heartbeat: after the first message the client sends a 2-byte message every
  10 s, and every one decrypts to `0001` (the field-less `0x01` that PoE1
  already lists, probably a keepalive). A wrong key or IV split would give
  random bytes.
- **First message is `0x05` (token login, the Steam path)**, 229 bytes with a
  159-byte token. Wave 4 maps its PoE2 layout from the writer.
- No credentials are needed: on Steam the client logs in with the ticket by
  itself.

Don't commit the harness log: the token is a live Steam session ticket and
ids A/B identify the machine.

## Wave 4 — login accepted, client reaches character select (2026-11-03)

Static mapping of the PoE2 login message classes (`PathOfExileSteam.exe`,
same build), then a live run that answers the token login.

- **S→C factory `0x14214fbe0`** (ids 1–0x47) has the same id set as PoE1's
  `0x14219c350`, plus `0x16` (class `0x143509e58`, layout not mapped). The
  dispatch is the switch at `0x1420e82b0` (on `msg+8`, ids 2–0x47).
- **S→C `0x04` gained a leading u32** (vtable `0x143509ed8`, read
  `0x14214dbe0`): `u32, u16 result, wstr, bytes[32], u8 flags0, u8 flags1,
  blob`. Dispatch case 4 tests the u16 at `+0x14` (0 = state 3, `+0xee0`) and on
  success appends a 0x78-byte record to the vector at `login+0xef0` holding
  the u32, the blob and the flag bits (flags0 bits 0–7, flags1 bits 0–1).
- **C→S `0x05` keeps PoE1's fields but splits the token** (vtable
  `0x143506370`, write `0x1420e3670`, sender `0x1420e7f80`): `u16 token
  length, u8 realm|0x40, bytes[32] id B, bytes[32] id A, u8, token bytes`.
  The capture parses cleanly: realm byte `0x40` (realm 0), last u8 0,
  159-byte token. (Wave 3's guess of "token first" was wrong: only the length
  comes first.)
- **C→S `0x18` (character list request) gained a u32** (sender
  `0x140f03f10`, u32 class `0x143506270`): it echoes the `0x04` u32 from the
  record at `login+0xef0`, and is sent only in state 3 with that record
  present.
- Unchanged and checked: `0x06`/`0x07` (writer `0x1420e3240`), `0x03` still
  sends version 2 (sender `0x1420e7c70`), wstr reader `0x141cfb540`, blob
  reader `0x14087cd70`, and `0x1b`'s outer shape (`raw64, vec32, u8`, so an
  empty league list works).

Code: `LoginDialect.Poe2` in `LoginCodec`/`LoginMessageStream` swaps in
`LoginResultPoe2`, `TokenLoginPoe2` and the u32 `0x18`
(`LoginMessagesPoe2.cs`, tests in `LoginMessagePoe2Tests.cs`).

Live run: the harness decoded the client's `0x05` with the PoE2 dialect and
answered `0x04` (u32 0, result 0, flags0 `0x20`) plus an empty `0x1b`. The
client accepted both, left the login screen for the character-select scene
(no UI yet) and sent `0018 00000000`, then kept up the 10 s keepalive while it
waited for the character list.

Wave 5 maps the character list the client waits for here.

## Wave 5 — character list and Play (2026-11-03)

- **S→C `0x15` (character list)** (vtable `0x143509f98`, write `0x14214df90`,
  read `0x14214e210`): `u32, u8 count + entries, u8 selected, u8 slots, u16,
  u16, blob, compact count + (u16, compact int) pairs, u32, u32`. PoE1 was
  `u8 count + entries, u8, u8, blob`.
  - The leading u32 must equal the `0x04` u32: dispatch `0x1420e86b4` looks
    the login record up by it and drops the list otherwise.
  - When the selected index points at an entry, the blob is parsed into 31
    records of 0x80 bytes (PoE1: 17), the equipment preview (wave 18), and
    the blob plus the remaining fields go to the listeners at `login+0xd08`.
    The last u32 is a hash-map key (a missing key gives an empty result), so
    zeros are safe. An empty blob is fine.
  - The compact ints are the instance protocol's: PoE2's signed encoder
    `0x141cfc050` matches `InstanceProtocol.CompactInt` byte for byte, and
    `LoginReader` now reads both forms.
- **Entry (0x58 bytes, write `0x142716570`)**: PoE1's entry plus a u8 (wire
  position 4) and two u16s (positions 10–11): `wstr name, wstr league, u8,
  u8 (new), u8 level, u32, u8 class, u16, u16, u16 (new), u16 (new), u8, u8`.
  Live: level 12 with class byte 3 rendered as **"Probe — Level 12 Duelist —
  Hideout — Standard League"** with Play / Create / Delete enabled. The client
  takes the max level into `login+0xee8`, as PoE1 does.
- **C→S `0x0e` (Play)** (vtable `0x143506470`, write `0x1420e47e0`, sender
  `0x1420e9ff0`): `u8 flags, compact count, count × (u32, u32)`. Flags are
  the realm byte (`0x143a0c068`) in bits 0–6 and a bool argument in bit 7.
  PoE1 sent `u8 realm, u32 index`. Captured after Play: `000E 00 01
  00000000 00000000` (one pair (0, 0)); the client then showed "Contacting
  Server..." — waiting for the instance assignment `0x14`, as in PoE1.
- **C→S `0x10` is new and not mapped.** The client sends it by itself right
  after `0x15`: `0010 00 00000000`. Its writer sets the id indirectly; the
  id-immediate scans that found the others found nothing.
- Seen while searching, not in the codec yet: `0x0c` (delete, sender
  `0x140ed80a0`) now builds `wstr, u8, u32` (PoE1: `wstr, u8`), and the
  classes used for `0x2a`/`0x2b` and `0x3a`/`0x42` write a u32 after their
  u8.

Code: `CharacterListPoe2`, `CharacterEntryPoe2`, `PlayPoe2` and
`LoginReader.CompactUInt/CompactInt`, in the PoE2 dialect.

Next: map C→S `0x10`, then PoE2's S→C `0x14` (instance assignment, read
`0x14214ee60`), which Play waits for. Then wire the PoE2 dialect into
`LoginServerSession`/`GameServer.Auth` (which local account a Steam token
maps to is an open design choice).

## Wave 6 — 0x10, 0x16 and the instance assignment 0x14 (2026-11-03)

- **C→S `0x10`** (vtable `0x143506350`, write `0x1420e4b70`): `u32 record id,
  u8 index` (wave 5 read the capture the wrong way round; the bytes are all
  zero either way).
  - Path: the character screen (`0x140f08950`) queues (record id, key of its
    per-character cache at `screen+0x2b8`) through `0x1420ea450` when that
    character's cached entry is missing or flagged dirty (`+0x3d`). The login
    update `0x1420e6d40` pops the queue on a timer and sends `0x10` only if
    the login record with that id (the `0x04` u32) exists.
  - The id was set through a register (`mov ebx, 0x10`), which is why the
    id-immediate scans missed it. Found by listing message vtables whose
    writer emits exactly 5 field bytes.
  - Live: `0010 00000000 00` now decodes as `CharacterDetailRequestPoe2`.
    The client goes on without an answer.
- **S→C `0x16`** (vtable `0x143509e58`, write `0x14214ddd0`, read
  `0x14214de80`): `u32, u16, u16`. Dispatch `0x1420e8f26` hands all three to
  the listeners at `login+0x288`. New in PoE2 and probably the answer to
  `0x10`, which is not verified. It is in the codec as the shape-named
  `U32U16U16`.
- **S→C `0x14`** (read `0x14214ee60`, dispatch case at `0x1420e9078`) is
  unchanged from PoE1's `InstanceInfo`: `str host, u16 port, u32 address,
  u16 area hash, u32 ticket, bytes[64] key, bytes[8], u8`. The area hash is
  looked up through `0x1423e3f10`.
  - Live: Play was answered with `InstanceInfo("127.0.0.1", 6112,
    0x7f000001, 0x3f70, ticket 1, key, zeros, 0)`, as
    `LoginServerSession.InstanceAssignment` builds it. The client showed the
    **Clearfell Encampment** loading screen and connected to
    `127.0.0.1:6112`.
  - `0x3f70` is the HASH16 of `G1_town` in PoE2's
    `data/balance/worldareas.datc64`. The early columns (Id, Name, Act,
    IsTown, HasWaypoint, Connections, AreaLevel, HASH16) still parse with
    `scripts/re/worldareas.py`.
- **Instance opening (C→S, plaintext)**, captured:
  `000F 00000001 000E 12BEA056029C953E6AE9B7C8 7F000001 00000000 04`, which
  is 29 bytes. PoE1's `InstanceProtocol.TryReadOpening` expects 30.
  - The ticket and address are the ones `0x14` gave, in PoE1's positions.
  - The tail is a single byte `0x04` where PoE1 sent realm `0x40` and a flag
    byte.
  - The client then waits on the loading screen for the server.

Tooling notes:

- The Steam install has loose `Bundles2/*.bundle.bin` files and no
  `Content.ggpk`, so `GameFileSystem.Open`/`ggdump` can't read it. Parsing
  `Bundles2/_.index.bin` with `GameIndex.Parse` and reading each bundle from
  disk works, with bundle names relative to the install root.
- PoE2's index needs the Node `ooz-wasm` decoder (`npm ci` in `Tools/ooz`);
  `ManagedOodleDecoder` fails on it. (`Tools/ooz/node_modules` is ignored by
  the `node_modules/` rule in `.gitignore`.)

Code: `CharacterDetailRequestPoe2` (`0x10`) and `U32U16U16` (`0x16`) in the
PoE2 dialect; `0x14` reuses `InstanceInfo`.

Next: the PoE2 instance opening (29 bytes; what the last byte means), then
the instance server's reply (done in wave 7). In parallel, wire the PoE2 dialect into
`LoginServerSession`/`GameServer.Auth`; which local account a Steam token
maps to is an open design choice.

## Wave 7 — the instance opening (2026-11-03)

- **Where it is sent from.** The instance tick `0x142120cf0` logs "Connect
  time to instance server" and then calls `0x14211fac0(this, byte
  [0x14458c75d])`, PoE2's version of PoE1's `0x142148500`. That function
  sets the state (`+0x2270`) to 2, sends `0x0F` then `0x0E`, and flushes with
  `0x142198110`.
- **`0x0F`** (vtable `0x1434e5c08`): u32 ticket, from the 0x14 info at
  `+0x34`. Unchanged from PoE1.
- **`0x0E`** (vtable `0x1434e5798`, size 0x38, write `0x141f373a0`, read
  `0x141f37490`):

  | Field | Size | Source |
  |---|---|---|
  | digest | bytes[8] | hash over the 8-byte constant at `0x142f0bc40`, the 0x14 `Data8` (info `+0x78`) and the time |
  | time | u32 | `0x142c28850`, Unix seconds |
  | address | u32 | the 0x14 info at `+0x30` |
  | u32 | u32 | always 0 |
  | packed | u8 | bits 0–3: the function's byte argument (global `0x14458c75d`, 4 live); bits 4, 5, 6, 7: bools at `+0x2c`, `+0x2d`, `+0x2f`, `+0x2e` (all 0) |

  - That is 29 bytes with `0x0F`. PoE1 sent `bytes[12], u32, u32, u8 realm
    0x40, u8 flag`.
  - PoE2 dropped the realm byte and folded the flag into the low nibble.
  - The capture fits exactly: time `0x6AE9B7C8` is 3 s after the login
    server's `0x1b` time. So PoE1's "12-byte digest" was probably also 8
    bytes of hash plus the time (not re-checked on PoE1).
- **Live, 2026-11-03** (two runs): `InstanceOpeningPoe2.TryRead` parsed both
  openings. Each had ticket 1, the address from 0x14, flag 4, all bools 0,
  and the client clock in the time field.
- **The server's answer is not verified.**
  - We answered with PoE1's plaintext `00 11`. The client kept the connection
    open and sent nothing on it. PoE1's client also waits there for the
    area message.
  - We then sent PoE1's `0x1d` (`AreaInstance` for `0x3f70`), encrypted with
    `InstanceKeyring.Ciphers(ticket)`. The client logged nothing after
    "Connect time to instance server" (PoE1 logs "Generating level …") and
    exited 33 s later. Both sockets closed and no dump was written.
  - So one or more of these is wrong for PoE2: `0x11` as the encryption
    switch, the instance keying, or `0x1d`'s id or layout.

Code: `InstanceOpeningPoe2` (`TryRead`, `Length` = 29) next to
`InstanceProtocol`; `InstanceOpeningPoe2Tests`.

Next (done in wave 8): map PoE2's instance S→C dispatcher (PoE1: the vtable at `this+8`,
slot 0), especially the `0x11` case (which Salsa20 pair it installs, and
from which key bytes) and the area message (PoE1 `0x1d`). Then retry the
probe.

## Wave 8 — instance dispatcher, encryption switch and area message (2026-11-03)

- **Dispatcher.** The instance S→C dispatcher is `0x1421220f0`, found through
  its log strings. It reads the id from `msg+8`; ids above `0x12f` take a
  separate path. Otherwise `id - 0xd` indexes a byte table at `0x14212593c`
  and then dword targets at `0x1421258bc`.
  - Ids with their own case: `0x0d, 0x11, 0x18–0x1a, 0x1d–0x25, 0x28, 0x29,
    0x5a, 0x6b, 0x6d, 0xa5, 0xa6, 0xb2–0xb4, 0xc6, 0xc7, 0xca, 0xce, 0xdc,
    0xeb, 0x100`. The other 213 ids go to the default.
- **`0x11`** (case `0x1421221be`) switches to encryption as in PoE1, with
  two changes.
  - **It now carries one byte.** After a bare `00 11` the client took our
    first encrypted byte as that field and decrypted from the second.
    - It then reported "Unable to deserialise packet with pid 6628. Last PID
      was 17" (and pid 40109 on a second run, with another key).
    - Re-encrypting our bytes offline with the logged keys reproduces both
      pids exactly at that one-byte offset, and no other offset or key
      variant matches.
    - We send `00 11 00`. The case itself only uses constants.
  - **The keying is unchanged.** The cipher pair comes from `0x14219f500(info
    + 0x38, flag 1)`, the same constructor and flag the login connection
    uses (`0x1420e8388`). `info + 0x38` is a raw copy of the 0x14 key: login
    dispatch `0x1420e91dd` copies `msg+0x3c` to it, and Data8 follows at
    `+0x78`. So `InstanceKeyring.Ciphers(ticket)` works as is.
  - The side channel (`0x14212ac80` → `0x1421c52f0`) is PoE1's HNC: the key
    XORed with the 64 bytes at `0x142f10980`, then the same six byte swaps.
- **The area message moved from `0x1d` to `0x1e`** (class `0x1435079d8`,
  write `0x14211cb00`, read `0x14211d340`, case `0x14212269f`, which logs
  "Client-Safe Instance ID" and "Generating level").
  - PoE2's `0x1d` handler compares a u16 at `+0x18` with clocks, so it is
    probably PoE1's `0x1c` pong, shifted by one.
  - **Layout:** PoE1's `AreaInstance` fields keep their wire order, with
    struct offsets 0xc higher. New fields:
    - a u8 (`+0x10`) first;
    - a u32 (`+0x24`) after the old `B28`;
    - a u16 (`+0x1e`) when flag `+0x2d` bit 3 is set;
    - two lists at the end: a u8 count of 8-byte items (`+0x100`) and a
      vec16<u16> (`+0x118`).
  - League stats are now behind flag `+0x2d` bit 7. Terrain and three lists
    are behind `+0x2e` bits 0–3.
- **Live, 2026-11-03:** we sent `00 11 00`, then `AreaInstancePoe2(id 1,
  0x3f70, seed 1, level 0)` encrypted with `InstanceKeyring.Ciphers(1)`.
  - The client logged **"Client-Safe Instance ID = 1"** and **"Generating
    level 15 area "G1_town" with seed 1"**.
  - It then sent its first encrypted message, which decrypts to a sane id:
    `009A 003533F5 D53A64F181` (11 bytes). This is probably PoE1's `0x7d`
    "area generated", but its layout is not mapped.
  - The client stays on the Clearfell Encampment loading screen. The server
    still has to send the player and enter-area messages (PoE1: `0x22` +
    `0x2b9`, then `0x21`).

Code: `InstanceProtocolPoe2.StartEncryption`, `AreaInstancePoe2` (id
`0x1e`, flag-gated parts off), tests in `InstanceOpeningPoe2Tests`.

Next: map C→S `0x9a`, then find PoE2's ids and layouts for the local player
entity and enter area (dispatcher cases `0x22`/`0x23`/`0x24` are the
likely shifted ones), and get past the loading screen.

## Wave 9 — local player, enter area and create object (2026-11-03)

- **Almost every instance message now starts with a u8 after its id.** We
  saw it on `0x11`, `0x1e`, C→S `0x9a`, and on the writers of `0x1f`–`0x25`.
  - The dispatcher's default case (`0x142125628`) uses this byte (`msg+0x10`)
    to route the message. It picks the local player in `instance+0x48` whose
    slot byte (`+0x181`) matches, or the first one if none does.
  - It then hands the message to `0x142106bb0`, the per-player dispatcher for
    ids ≥ `0x3a`.
  - **Local players** are PoE2's local co-op. They are created at connection
    time, with slot 0 (ctor `0x142103a60`, called from `0x141628d20`). Each
    holds a name (`+0x160`), a slot (`+0x181`) and an entity id (`+0x184`).
- **The S→C factory is `0x142170500`.** It maps `id - 0xd` straight to a
  dword table at `0x1421731dc`, for ids up to `0x36b`. A second factory,
  `0x142186c20`, builds the world group, PoE1's `0x1a8`+ ids.
  - Compared with PoE1's instance group, PoE2 ids are shifted by +1 and gain
    the leading u8:
    - `0x1f` = PoE1 `0x1e` (u32, str);
    - `0x20` = PoE1 `0x1f` (u8, u32);
    - `0x21` = PoE1 `0x20`;
    - `0x24` = PoE1 `0x22`/`0x23` (u32).
  - New: `0x22` = u8, then a u8 count of (u8 slot, wstr name). It assigns
    slots to local players by name.
- **C→S `0x9a`** is PoE1's `0x7d` with the u8: `00`, u32 BE tile hash, u32 BE
  doodad hash. The live values equal the client's "Tile hash: 892597717" and
  "Doodad hash: 979693953" log lines.
- **S→C `0x24`** (local player; write `0x141f3ce30`; case `0x142123014`) is
  u8 route, u8 slot, u32 entity id.
  - It sets the matching local player's `+0x184`.
  - Through `0x142133390` it also stores the id in the world's per-slot
    arrays (`+0x608`, `+0x630`).
- **S→C `0x23` is enter area** (class `0x14350b338`, write `0x142157e80`,
  read `0x1421582b0`, case `0x14212306d`). It holds PoE1 `0x21`'s fields,
  moved into one entry per local player:
  - u8 route;
  - compact u32 (`+0x1f8`);
  - u8 with three bits (`+0x1fc`/`+0x1fd`/`+0x1fe`);
  - u8 count of entries, each: two stash tab lists (`0x142176240`, u16 count
    first), a u8 count of u32 pairs, a wstr and bytes[3] (PoE1's flags);
  - u8 count of a second list (`+0x110`).
  - The case ends by setting the instance state (`+0x2270`) to **3**.
- **S→C `0x2f7` is create object**, PoE1's `0x2b9` (class `0x14350c4f0`,
  write `0x141f6c540`). Its handler is `0x1421343c0`, which logs "Unknown
  object type serialized by server".
  - The entity header (`0x141f4b740`) gained a u8: u32 id, u32, u8, u16.
  - Then a u32 object type, and the component blob behind a **compact**
    length (PoE1 used a u16).
  - The handler looks the id up in the world's `+0x630` array (filled by
    `0x24`). It then finds the local player with that `+0x184`, which raises
    event `0xe794fcda`, as in PoE1.
  - It only runs while the world is active (`+0x84a`, PoE1 `+0xb7a`).
    Otherwise messages queue at `+0x6b0`.
  - Activation is `0x14212fd90` (world vtable `0x1435083e8` slot `0x278`). It
    sets `+0x84a`, replays the queue through `0x1421343c0` and frees it. It
    is called from `0x1416820a0`, slot `0x220` of the vtables `0x14339d1a0`
    and `0x1430e1b08`.
- **Live, 2026-11-03:** we answered `0x9a` with `0024 00 00 00001000`, then a
  minimal `0x23` (one empty entry): `0023 00 00 00 01 0000 0000 00 0000
  000000 00`.
  - About 14 s later the client crashed: access violation at `0x1401506fe`,
    reading a null object at `+0x248`.
  - The crash dump's stack holds the return address `0x1421232cb`, right after
    case `0x23` sets state 3.
  - So `0x23` is accepted and moves the client into the game. It then needs
    the player entity, just as PoE1 crashed on `0x21` without one.

Code: `InstanceProtocolPoe2.ReadAreaGenerated`, `SetLocalPlayer`, `EnterArea`,
`CreateObject` (header and length only). Tests are in `InstanceWorldPoe2Tests`.

Next: the PoE2 player entity. Send `0x2f7` with the character's object type
before `0x23`, and map PoE2's component blob for a character. PoE1's order
was traced live with Frida ([04](https://github.com/Ehco/LocalExile2/blob/965c2b49796275cbb06e1e192415cb5a9aea9ae3/Agents/docs/protocol/04-player-entity.md));
PoE2's components and order will differ.

## Wave 10 — player entity, inventories and the in-game HUD (2026-11-03)

- **The client spawns the player and shows the HUD.** Tested live with this
  sequence after `0x9a`:
  1. `0x24` local player;
  2. `0x2f7` for `Metadata/Characters/Int/IntFour`, with a 242-byte blob;
  3. 121 × `0xdf` inventories;
  4. `0x23` with a player record.

  The client logs "[LOADING SCREEN] (Clearfell Encampment) Duration = 1.8
  seconds" and stays connected. It sends C→S `0x1c` (u8 + u32) every 100 ms
  and once `0062 00 01`. The HUD shows Life 100, Shield 50, the weapon sets
  and the skill bar. With the position at (200, 200) the minimap marker sits
  inside the encampment. **The 3D world is not drawn yet:** the screen stays
  grey.
- **Player blob.** The object type key is the PoE1 MurmurHash2 of the path:
  `IntFour` → `0xa7000ea0`, found by the type lookup `0x141693840`.
  - PoE2 has no per-class `.ot`; `Character.ot` lists Stats, Positioned,
    Pathfinding, Buffs, Life, Animated, Player, PlayerClass, Inventories and
    Actor, plus client-side Render, Targetable and BuffOrbs.
  - The blob reader is `0x141e712a0`: u8 flags (bit0 → `+0x8d|1`, bit1 →
    `+0x8d|4`), base data (`0x141e715a0`), each component's vtable `+0x98`
    deserializer, then tasks (u8 count × u16 id + `0x141e7dd60`).
  - Live Frida trace of the component order and sizes (zero blob, life > 0):

    | Component | Deserializer | Bytes |
    |---|---|---|
    | Positioned | `0x141dd89a0` | 17: i32 x, i32 y, f32 rotation, u16, **three** flag bytes (PoE1: two) |
    | Stats | `0x142181160` | 13 |
    | Pathfinding | — | 0 |
    | Buffs | `0x141db5080` | 2 |
    | Life | `0x141d8c260` | 125 |
    | Animated | `0x141da66c0` | 1 |
    | Player | `0x141dcf4a0` | 39 |
    | PlayerClass | — | 0 |
    | Inventories | `0x1416e6d70` | 2 |
    | Actor | `0x1416d8210` | 40 (48 when life is 0) |

  - Life: pool `+0x1a8` (life), base `+0x200`, pool `+0x240` (energy shield),
    base `+0x298`, pools `+0x2e0` and `+0x330`, three (u32, i16) at `+0x380`,
    one more at `+0x398`, flags u8. A pool is PoE1's u32 current, u32, u16,
    u32, u32; a base is 14 bytes.
  - Current life ≤ 0 sends the object down the death path (`0x141d87120`),
    which crashed. Mana is not in the third, fifth or sixth pool: values put
    at blob offsets 98, 116 and 134 left the mana orb at 0.
- **S→C `0xdf` = add inventory**, PoE1's `0xc0` (class `0x1431064e0`, read
  `0x140ca2c20`).
  - Inventory messages now go through the per-local-player dispatcher
    `0x142106bb0`: `0xde` changes an inventory (PoE1 `0xbf`), `0xdf` adds one
    and `0xe0` removes one (PoE1 `0xc1`).
  - `0xdf` is u8 route, u8 manager (`0x142115810`), u32 BE inventory id, then
    the inventory object (`0x1425aa790`). That object is unchanged from PoE1:
    u8 kind (`+0x140`), u8 row (`+0x144`), u8 width, u8 height, u8 flags,
    compact item count (`0x1425aaa50`). Flag bits 3 and 4 add a u64 and four
    u32.
  - PoE1's two trailing bytes are gone.
  - Without inventories, the UI built on entering throws "Invalid inventory
    id". The throw is in `0x14042daa0`, after the lookup `0x141cf1b70` (a
    sorted vector at manager `+0x168`) fails.
  - As on PoE1, we register an empty inventory for every Inventories row
    (id = row + 1). `data/balance/inventories.datc64` (0.5.5e) has 121 rows
    with PoE1's columns.
- **The `0x23` second list is one record per local player.** It is required.
  The per-player handler `0x14210c170` takes the record whose u32 matches the
  player's entity id. Without one, it returns before setting up the weapon
  sets.
  - Record layout: u32 BE entity id; u8 (bits 0–5 entry index, bit 6 →
    `+7`, bit 7 → `+6`); u8 flags (bit 0 → `+8`, bit 1 → `+9`, bit 2 →
    `+0xa`); u8 `+5`; three u8 rows of
    `Data/Balance/CharacterShapeshiftBasicSkills.dat` (`0x141f4d170`, `0xff`
    = none), copied to the local player's `+0x7980`; u16 BE count of u16.
  - The weapon inventory panels map rows 2/3, 14/15 and 79/80 to sets 0/1/2
    (`0x142606af0`). They read the set's row without a null check
    (`0x14049849b`), so all three rows must be valid. The table has exactly
    three rows; we send 0, 1, 2.

Code: `InstanceInventoriesPoe2` (`AddInventory`, `PlayerDefaults`),
`PlayerObjectPoe2` (position, life, energy shield; everything else zero), and
`InstanceProtocolPoe2.EnterArea(params uint[] localPlayerIds)` with the player
records. Tests are in `InstanceInventoriesPoe2Tests`, `PlayerObjectPoe2Tests`
and `InstanceWorldPoe2Tests`.

Next:
- why the world stays grey (a missing message, or a Positioned/Render flag
  such as PoE1's "shown" bits);
- mapping Player (name, class, experience), Stats and mana;
- C→S `0x1c` and `0x62`.

## Wave 11 — server frames: the world is drawn (2026-11-03)

The grey world was the lockstep network mode, not the player entity.

- **Cause.** On localhost the client's Network Mode `auto` picks lockstep, as
  PoE1's did (`networking_type=auto` in `poe2_production_Config.ini`). A
  lockstep client advances its world only by the frames the server ends, so
  without them nothing ran.
  - Nothing was drawn: the view stayed the fog colour behind the HUD, with a
    thin vertical line at the centre.
  - Nothing advanced: mana did not regenerate.
  - The minimap and the HUD were still shown.
- **The frame messages moved by +0x3f.** PoE1's `0x2b5` / `0x2b6` are built
  by a second, world-group message factory (`0x142186c20`):
  - `0x2f4`, id only (class `0x143506450`): PoE1's frame end `0x2b5`.
  - `0x2f5`, a u8 at `+0x10` (class `0x14350c330`, write `0x141f3d870`, read
    `0x141f3d8d0`): PoE1's frame length `0x2b6`.
- **Live test.** After `0x23`, the harness sent `0x2f5 21` (33 ms), then one
  `0x2f4` every 33 ms. Clearfell Encampment and the Witch model were drawn,
  and mana regenerated.
  - This holds with the plain 242-byte blob: object flags 0, Animated 0. The
    wake-zone flag (blob byte 0 bit 1) and an AO path in Animated are not
    needed.
- **Mana is the third Life pool**, at blob offset 98 (component `+0x2e0`).
  The HUD showed the 30 sent there.
- **Positioned `+0x440`.** The value `0x7fffffff` is a sentinel, not a bad
  height: "take the height from the terrain" (`0x141de5510`).

Code:
- `InstanceProtocolPoe2.FrameLength` / `FrameEnd` (`0x2f5` / `0x2f4`).
- `PlayerObjectPoe2` gains `Mana`.
- Tests are in `InstanceWorldPoe2Tests` and `PlayerObjectPoe2Tests`.

Next:
- **Movement.** A click on the ground sends no PoE1-style move. It sends C→S
  `0x63`: 10 bytes `0063 00 BF81 BF81 000000` on the click, then
  `0063 00 0000 0000 00`. The lockstep moves need an answer from the server.
- Mapping Player (name, class, experience) and Stats; life and mana maxima
  currently come from defaults (HUD 100/28, 30/34).
- C→S `0x1c` (every 100 ms) and `0x62`.

## Wave 12 — direction movement (2026-11-03)

PoE2 does not send PoE1's "use Move at a cell" (`0x25`, or lockstep `0x18e`)
for a click on the ground. While the button is held it sends the direction
from the player to the cursor, and a zero direction on release. In lockstep
the client only sends it; the player walks once the server echoes it.

- **C→S `0x63`** (write `0x141f3a6e0`, sender `0x142113a1d`): u8 slot (the
  local player's `+0x181`, PoE2's route byte), then four signed compact ints
  (PoE1's `CompactInt`; client writer `0x141cfc050`), then u8.
  - dx, dy: a vector of length about 180 (±127 on a diagonal, ±180 on an
    axis); 0, 0 = stop.
  - x, y: the player's cell (Positioned `+0x444/+0x448`). It is sent only
    outside lockstep (network mode `+0x661` ≠ 2); in lockstep it is 0, 0.
  - u8: 1 when stat `0x5746` is non-zero.
  - Outside lockstep the sender also starts the walk itself
    (`0x141e4fb40`).
  - While the button is held, the client steers around obstacles: each turn
    is a new `0x63`.
- **S→C `0x64`** (world group: factory `0x142186c20`, class `0x14350c250`,
  read `0x141f6b260`; handler `0x1421497c0`, case at `0x142149852`):
  - Layout: the object header (`0x141f4b800`: u32 object id, u32, u8, u16,
    big-endian), dx, dy, x, y as signed compact ints, then u8 bool.
  - A zero direction stops the object.
  - Otherwise, if (x, y) is not the object's cell, the client first puts it
    there. In predictive mode it does so only from 46 cells away (squared
    distance ≥ `0x844`); closer, it bends the direction instead. Then it
    stores the direction (`+0x400`) and walks (`0x141e4fb40`).
  - So x, y must be the server's idea of the player's cell. Sending a stale
    cell teleports the player back.
- **S→C `0x65`** (class `0x14350c150`): the object header alone. Its case
  resets `+0x8b0`/`+0x8c8`; it is not mapped further.
- **Live test.** The harness answered every `0x63` with a `0x64` carrying the
  same direction. The cell came from a walk estimate: 37 cells/s along the
  previous direction, PoE1's measured speed.
  - Frida (Positioned `+0x444/+0x448` every 100 ms): the client walks between
    echoes at about 3.7 cells per 100 ms along an axis, so the estimate holds.
  - Corrections at each new echo were 1–2 cells.

Code: `InstanceMovementPoe2` with `ReadDirectionMove` (`0x63`),
`DirectionMoveEcho` (`0x64`) and `TryReadCompactInt` (the reader for
`InstanceProtocol.CompactInt`). Tests are in `InstanceMovementPoe2Tests`.

Next:
- A server-side walker that follows the area's walkable grid, so the echoed
  cell matches the client's path around obstacles.
- Wiring frames, `0x63`/`0x64` and the PoE2 player into the Gateway.
- Player (name, class, experience) and Stats; C→S `0x1c` and `0x62`.

## Wave 13 — the Gateway serves the PoE2 client (2026-11-03)

`Game_CLIENT=poe2` runs the Gateway as the PoE2 instance server
(`Program.Poe2.cs`). It branches before the PoE1-only startup, so it needs no
PoE1 client (HNC mask), data tables or saves. Per connection it:

1. reads `InstanceOpeningPoe2`;
2. asks Auth to resolve the ticket. Auth does not log PoE2 clients in yet, so
   for a ticket Auth does not know it falls back to Clearfell Encampment, seed
   1, instance 1, and logs that;
3. sends `0x11` in plaintext, then the encrypted area `0x1e`;
4. hands each decrypted client message to `InstanceSessionPoe2`;
5. once the player is in the world, ends a server frame (`0x2f4`) every
   33 ms. Every encrypted write goes through one gate, since the Salsa20
   stream must see bytes in wire order.

`InstanceSessionPoe2` (Core, tested without sockets):
- **On the client's `0x9a`:** sends `0x24`, the `0x2f7` player (IntFour, the
  242-byte blob, standing in cell 200,200), the 121 inventories, `0x23`, and
  `0x2f5` 33 ms. The frames start from there.
- **On each `0x63`:** answers with `0x64` at the cell `DirectionWalk` puts the
  player in.
  - `DirectionWalk` is a straight line from the cell centre at 37 cells/s.
  - When the client reports its own cell (outside lockstep), the walk
    restarts from it.
- **Framing (`Split`):** the client messages of known length are `0x1c`,
  `0x5c`, `0x62`, `0x9a`, `0x17a`, `0x221`, `0x2e6`, `0x357` and `0x63`.
  - A message cut off at the end of a read waits for the next read.
  - Any other id drops the rest of the read; the client writes one message
    per chunk. Seen on entering: `0xbc`, `0x2e8`, `0x13d`.

**Live test (2026-11-03).** The harness ran only the login, with the
Gateway's keyring (`INSTANCE_SECRET`, the Gateway's `Game_INSTANCE_SECRET` file). The client connected to the
Gateway on 6112, entered Clearfell Encampment, and walked around the camp on
the Gateway's `0x64` echoes.

Limits:
- No PoE2 walkability grid, so the walk estimate ignores walls. A player held
  against a wall is put through it at the next echo.
- The character's class, name, level and stats are not used: every player is
  the IntFour template.
- Auth does not log PoE2 clients in (the dialect is not wired into
  `LoginServerSession`); a Steam token still needs mapping to a local
  account.

## Wave 14 — walkability (2026-11-03)

The server's walk estimate now uses the client's walk map, so a player held
against a wall stays there instead of being echoed through it.

**Where the grid comes from.** PoE1's walk-map hook (right after the
provider call in `0x1410ddb90`) has a twin in PoE2:
- `0x1412ac690(ctx, provider)` stores the area's walkability provider at
  ctx `+0xf0`, then asks it for the grid.
- In Clearfell Encampment the request is skipped (ctx `+0xf8` is 1), so
  the hook never fires.
- The capture asks the provider itself. Of the two providers set per load,
  the walkability one has vtable `0x14339dd90`. Its vtable `+0x50`
  (`0x141687dc0`) is `(provider, out, rect)`:
  - `rect` is `{x0, y0, x1, y1}` in grid cells;
  - `out` is filled with `{i32 w, h; vector walk; vector projectile}`, as
    in PoE1;
  - the area's size in 23-cell tiles is provider `+0x68` / `+0x70`.
- G1_town is 33 × 30 tiles, a 759 × 690 grid.

`scripts/walkmaps/poe2_walkmap.py` (with `poe2-walkmap.js`) waits for the
client, hooks the provider setter and asks for the grid 3 s after the area
load. It writes `data/walkability/<area>_seed<seed>.bin` and `.json`, the
PoE1 walk-map format. The client does not tell which area it loads, so
`--area` / `--seed` name it (default `G1_town`, seed 1). The files are game
data and stay out of git (`data/` is ignored).

**The PoE2 player walks on values ≥ 1** (`InstanceSessionPoe2.Walkable`).
PoE1's player needs 2. Live:
- of 230 client cells sampled every 100 ms, 56 were on a 1 and none on a 0;
- a held walk stopped where the 1s end.

**Spawn.** The old spawn (200, 200) is a 0, outside the camp: the client
only stood there because the server put it there. The spawn is now
(296, 262), the walkable cell farthest from any blocked one (43 cells), as
PoE1 picks its town spawns.

**`DirectionWalk`** steps the estimate a quarter cell at a time:
- A step into a cell the player cannot walk on is refused, and so is a
  diagonal step between two blocked cells (a wall corner). When that
  happens, the walk slides along the wall on the free axis, the larger
  component first, at full speed (a held diagonal walk ran on along x at
  ~3.7 cells per 100 ms). With no free axis, it waits against the wall
  while the key is held.
- A walker standing on a blocked cell (a spawn or an echo off the walkable
  ground) walks freely until it is back on walkable ground.
- Without a walk map, the Gateway logs it and the walk goes through walls,
  as before.

**Live check (2026-11-03).** 23 echoes were compared with the client's own
cell, polled every 50 ms with wall-clock times:
- the median gap is 2 cells; 4 echoes were 10–20 cells off;
- 3 of those 4 are slides along slanted walls: the client follows the
  wall's slope, for example moving slightly +y on a (+1, −1) walk;
- the 4th comes from the client turning gradually after a direction
  change.

An offline replay of the same walks gave the same median and the same
outliers for every slide model tried:
- rotations of ±45° and ±90°;
- a tangent from the nearby blocked cells;
- the best of 8, 16 or 32 directions.

So the axis slide stays until the client's collision code is mapped.

Limits:
- Slides along slanted walls and turns after a direction change still put
  the estimate up to ~20 cells off. The stop echo then snaps the client to
  it.
- Objects the server creates (NPCs, the stash) do not block the estimate;
  the client may walk around them.
- Only Clearfell Encampment has an id for its walk map until Auth serves
  PoE2 areas.

## Wave 15 — Auth logs the PoE2 client in (2026-11-04)

`Game_CLIENT=poe2` now also runs Auth for the PoE2 Steam client, so live tests
no longer need the login harness. Auth listens on `Game_LOGIN_PORT=21265`
(the port the redirected client dials).

- **Login dialect.** The connection decodes with `LoginDialect.Poe2`.
  `LoginServerSession` answers the PoE2 messages next to the PoE1 ones (their
  types differ: `TokenLoginPoe2`, `U32Message 0x18`, `PlayPoe2`).
- **Steam login.** The client sends only its Steam ticket, which cannot be
  checked offline. Every ticket opens one local account, `Game_POE2_ACCOUNT`
  (default `steam`), created on first use with a random password
  (`AccountService.LoginTrusted`). The answer is the PoE2 `0x04` (record id 0,
  result 0, verified flag) and an empty `0x1b`: only the outer shape of `0x1b`
  is checked on PoE2, not its entries.
- **Default character.** PoE2's character creation (`0x12`) is not mapped, so
  an account with no character gets one: `Game_POE2_CHARACTER` (default
  `Exile`), a level 1 Witch. If the name is taken by another account, Auth logs
  it and the character screen stays empty.
- **Character list `0x15`.** Echoes the `0x18` record id. The class byte is
  the row of PoE2's `Characters.datc64` (0.5.5e, 12 rows): Marauder 0, Witch 1
  (`IntFour`), Ranger 2, Duelist 3, Shadow 4, Templar 5, then Warrior,
  Sorceress, Huntress, Mercenary, Monk, Druid (6–11). Row 3 showed "Duelist"
  in wave 5. PoE2 has no Scion; `Poe2ClassRow` gives it the Witch.
- **Play `0x0e`.** The first u32 of the first pair is taken as the
  character's index (a guess: only one character was tested). Auth's instance
  registry puts the character in Clearfell Encampment (`0x3f70`, seed 1) and
  issues the ticket, so the Gateway resolves it through Auth instead of
  falling back.
- `0x10` (character details) stays unanswered, as before.
- The token and machine ids are redacted in Auth's log. Before login, bytes
  Auth cannot decode are counted, not dumped, since they may hold the ticket.
- Auth creates the Steam account at startup and stops if its name is invalid
  (3–32 letters, digits, `_` or `-`). It warns when `Game_BIND` is not a
  loopback address: anyone reaching the port then logs in without a password.
- Two logins at once create the default character once
  (`AccountService.EnsureCharacter`).

**Live test (2026-11-04).** Auth (`Game_CLIENT=poe2 Game_LOGIN_PORT=21265`)
and the Gateway, no harness:
- the client logged in by itself;
- it listed "Exile", level 1, and pressed Play by itself (the only
  character is preselected);
- Auth issued the ticket for instance 1 of `0x3f70`, and the Gateway resolved
  it ("not resolved" never logged);
- the client entered Clearfell Encampment and the player walked (150 `0x64`
  echoes).

Limits:
- One account for every Steam ticket: a server for one player.
- The character still plays as the IntFour template, whatever its class,
  name or level.
- Every PoE2 login starts in Clearfell Encampment.

## Wave 16 — character creation, several characters, the saved character in game (2026-11-04)

The PoE2 client now creates characters, chooses between them, and enters the
game as the character it chose: its name, class (model) and level come from
the save.

- **Classes.** `CharacterClass` keeps PoE1's values 0–6 (Characters.dat
  IntegerIds) and appends PoE2's own classes: Warrior 7, Sorceress 8,
  Huntress 9, Mercenary 10, Monk 11, Druid 12. `Poe2Classes` maps each class to
  its row of PoE2's `Characters.datc64` (0.5.5e, 12 rows), its object type and
  its default CharacterStartStates Id:

  | Row | Class | Object type | Start state |
  |---|---|---|---|
  | 0 | Marauder | `Metadata/Characters/Str/StrFour` | `StrFourDefault` |
  | 1 | Witch | `Metadata/Characters/Int/IntFour` | `IntFourDefault` |
  | 2 | Ranger | `Metadata/Characters/Dex/DexFour` | `DexFourDefault` |
  | 3 | Duelist | `Metadata/Characters/StrDex/StrDexFour` | `StrDexFourDefault` |
  | 4 | Shadow | `Metadata/Characters/DexInt/DexIntFour` | `DexIntFourDefault` |
  | 5 | Templar | `Metadata/Characters/StrInt/StrIntFour` | `StrIntFourDefault` |
  | 6 | Warrior | `Metadata/Characters/Str/StrFourb` | `StrFourBDefault` |
  | 7 | Sorceress | `Metadata/Characters/Int/IntFourb` | `IntFourBDefault` |
  | 8 | Huntress | `Metadata/Characters/Dex/DexFourb` | `DexFourBDefault` |
  | 9 | Mercenary | `Metadata/Characters/StrDex/StrDexFourb` | `StrDexFourBDefault` |
  | 10 | Monk | `Metadata/Characters/DexInt/DexIntFourb` | `DexIntFourBDefault` |
  | 11 | Druid | `Metadata/Characters/StrInt/StrIntFourb` | `StrIntFourBDefault` |

  CharacterStartStates rows 0–11 are these defaults; their Characters key
  (the u64 at row byte 8) is the row number. Rows 12 on are act and premade
  states (`WitchActTwo`, `WarriorGamepadPremade`, …), not mapped: creating
  with one is refused as an invalid class.
- **Leagues `0x1b`.** The create screen needs one: the sender of `0x12`
  throws when no league is selected. A PoE2 league entry is PoE1's without
  the trailing `RawC4`, with one more byte `C2` (`+0xc2`) after `C1` (reader
  `0x142716e10`; outer message unchanged). Auth sends the Standard family
  without Ruthless (Standard, Hardcore, SSF Standard, SSF Hardcore). The
  screen showed the Standard card with its Solo Self-Found and Hardcore boxes.
- **C→S `0x12` create** (vtable `0x143506430`, write `0x1420e4cc0`, sender
  `0x1420e9ce0`, create screen `0x140ece810`): UTF-8 `Str` name, UTF-8 `Str`
  league, u32 login record id, u32 0, u32 0, `WStr` start state, 32-byte
  password digest. PoE1 had UTF-16 name and league and two u32s.
- **S→C `0x13` result** (vtable `0x143509e98`): u16 result, bool tracking,
  u32 login record id (new; it only picks the record for the tracking POST).
  On 0, the create screen (listener `0x140ed2ab0`, then `0x140ecee50`) looks
  the new character up by exact name in the last `0x15` (skipping entries
  whose `B51` has bit 3) and sends Play with it. As on PoE1, Auth sends the
  list first, then `0x13`.
- **Play `0x0e`.** One pair per local player slot (the screen has two):
  `A` is the character's index in the `0x15` list, `B` the login record id
  (`0x1420e9ff0` looks the record up by `B`, then bounds-checks `A`). Wave 15's
  guess was right.
- **C→S `0x10` is answered by S→C `0x11`**, not `0x16`.
  - `0x11` (writer `0x14214e6b0`, reader `0x14214e7d0`): u32 record id,
    u8 index, then the tail of `0x15` for one character (u16, u16, u16-counted
    blob, compact pair list, u32, u32).
  - Dispatch `0x1420e8cc6` decodes the blob into 31 records of `0x80` bytes
    and hands it to the listeners at `login+0xd08`. The character screen's
    listener `0x140f0c090` caches the entry and clears its dirty flag, which
    ends the `0x10` requests.
  - Auth answers with an empty detail, for the last `0x18` record and an
    existing index only. The blob (the character's appearance) is not mapped.
  - `0x16` goes to `login+0x288`, where the screen's listener `0x140f0b340`
    only passes it to its two slot panels: a UI notice. Not sent.
- **The player object from the save.** The Gateway takes the name, class and
  level Auth resolved for the ticket. It creates the player as the class's
  object type (`StrFourb` for a Warrior). It writes the start of the Player
  component (`0x141dcf4a0`), after Animated at blob offset 160:
  - u32-counted UTF-16 name;
  - u8 Characters row (compared with PlayerClass `+0x158`);
  - u32 experience (`0x141dd1360` derives the level, `+0x204`).

  The rest of the component stays zero:
  - u32, u32, u16, u16;
  - two flag sets (`0x141deebf0`, u16 count);
  - 5 raw bytes;
  - two u16 dat keys;
  - u8 flags;
  - u8, u8;
  - a u8 count of u32;
  - a u8 count (`0x141deecb0`).

  An empty name gives PoE1's 39 bytes.
- **Experience.** PoE2 0.5.5e's `ExperienceLevels.datc64` matches PoE1's
  (level 2 at 525, 3 at 1760, 100 at 4 250 334 444). The Gateway takes the
  level's start from `data/tables/ExperienceLevels.json`, as PoE1 does.
  Without that file the experience is 0 and the client shows level 1, which
  is right for new characters.

**Live test (2026-11-04).** Auth and the Gateway, `Game_CLIENT=poe2`:
- the client logged in. The `0x1b` leagues decoded; `0x10` got its `0x11`.
- It pressed Play on "Exile" by itself. The character panel showed "Exile,
  Level 1 Witch".
- "Exit to Log In Screen" brought back the character screen.
- Create → Standard → Warrior → "Brakka":
  - Auth decoded `0x12` (`StrFourBDefault`) and sent the list, then `0x13`;
  - the client played the new character's intro, then sent Play `(1, 0)`;
  - the Gateway created the player as `StrFourb`;
  - the character panel showed "Brakka, Level 1 Warrior", with the Warrior's
    portrait and model.
- Back on the character screen, both characters were listed. Selecting
  "Exile" and pressing Play sent `(0, 0)` and entered the Witch.

Limits:
- "Exit to Character Selection" sends C→S `0x173` (3 bytes) to the Gateway
  and waits for an answer we do not know. "Exit to Log In Screen" works.
- The `0x11` detail is empty: the character screen shows each class's default
  look, not the character's gear.
- Only the class defaults are mapped among the start states.
- PoE1 and PoE2 share the save database. PoE1's create request refuses the
  PoE2 classes, but a PoE2 character is not hidden from a PoE1 client that
  logs into the same account (the Steam account has a random password, so
  this takes a dev password reset).
- Every PoE2 character still starts in Clearfell Encampment, with the
  Gateway's fixed life, mana and an empty skill bar (wave 17 sends the
  class's life and mana).

## Wave 17 — the class's life, mana and attributes (2026-11-04)

The player now enters with its class's base life, mana and attributes at its
level, instead of fixed pools and zero stats.

- **The Stats component is PoE1's stats list** (`0x142181160`): a compact
  count of (compact key, compact value) pairs, each set by `0x1426acb60`, then
  12 bytes (sent as zeros). `PlayerObjectPoe2.Stats` fills the list;
  `BlobWriter.Stats` writes it as for PoE1.
- **Stat keys** (client key = PoE2 Stats.datc64 row + 1, checked live on the
  character panel): `maximum_life` `0xef`, `maximum_mana` `0xf0`, `strength`
  `0x233`, `intelligence` `0x236`, `dexterity` `0x239`.
- **The client derives none of them.** These are live results from
  2026-11-04, level-1 Witch:

  | Stats sent | Panel |
  |---|---|
  | none | Life 28, Mana 34, attributes 0 |
  | the three attributes only (Str 15, Dex 8, Int 9) | those attributes, still Life 28, Mana 34 |
  | `maximum_life` 77 and `maximum_mana` 55 with the attributes | exactly those values |

  The HUD's maximums follow the panel. So, as on PoE1, the server sends the
  final values.
- **The rules** (`Poe2CharacterStats`), before passives, items and buffs:
  - **Life:** Characters BaseMaxLife (16, every class) + `life_per_level`
    (12) × level + 2 per Strength.
  - **Mana:** BaseMaxMana (30) + `mana_per_level` (4) × level + 2 per
    Intelligence.
  - **Attributes:** the class row's BaseStrength, BaseDexterity and
    BaseIntelligence (Characters row bytes 68, 72, 76). The class's own
    attribute is 15 and the others 7; a hybrid class has 11 in each of its
    two and 7 in the third. The "Fourb" classes have the same attributes as
    their "Four" counterparts.
  - **Where the numbers come from:**
    - `life_per_level`, `mana_per_level`, and the `*_per_level` attributes
      (all 0) are in `Metadata/Characters/Character.ot`'s Stats.
    - The per-attribute bonuses are the client's own attribute tooltips.
    - With zero attributes at level 1, the rules give the client's own
      default, 28 and 34.

  Dexterity's +8 accuracy per point is not sent, because the accuracy stat
  key is not mapped.
- **The Gateway** sends the class's sheet at the saved level, with the life
  and mana pools set to their maximums, and logs it
  (`Exile: level 1 Witch (…IntFour), life 42, mana 64`).

**Live test (2026-11-04).** Auth and the Gateway ran with `Game_CLIENT=poe2`:

| Character | Panel | HUD |
|---|---|---|
| "Exile", level 1 Witch | Life 42, Mana 64, Str 7, Dex 7, Int 15 | Life 42/42 |
| "Brakka", level 1 Warrior | Life 58, Mana 48, Str 15, Dex 7, Int 7 | Life 58/58 |

Limits:
- **Mana starts low.** The HUD's mana starts near 32 (32/64, 32/48) whatever
  pool is sent, then regenerates to full in about 20 seconds. Life starts at
  the pool sent. Something else sets the starting mana: perhaps the second
  mana pool at `+0x330`, sent as zeros.
- **No accuracy, evasion or spirit.** Accuracy and evasion are left to the
  client (the panel shows its own 5% evasion), and spirit is 0.
- **No passives or items.** Characters have no passive tree or gear yet.

## Wave 18 — the character screen's preview blob (2026-11-04)

The Data blob of `0x15` (for its selected entry) and `0x11` is what the
character screen shows the character wearing. It is now mapped and encoded
(`CharacterPreviewPoe2`). Auth does not fill it yet, because PoE2 characters
have no items: the saves hold none, and CharacterStartStates names no
starting gear.

- **Decoder `0x1420e5c10`.** The blob is read as 31 records of `0x80` bytes,
  one per visual slot, each by `0x1426c41a0`. A blob that ends early throws,
  so all 31 records are sent. An empty blob gives an empty preview
  (`0x1420eb1e0`).
- **A record** is PoE1's `VisibleItem` record (the in-game visible
  equipment) without its slot byte, and with three trailing bytes instead of
  one:

  | Field | Reader → record offset |
  |---|---|
  | u8 type: 0 = empty, and nothing follows; else the ItemClasses row + 1 | → `+0` |
  | skin: u16 ItemVisualIdentity HASH16, u32 MTXTypeGameSpecific HASH32, u8 | `0x1426c3d80` → `+0x18` |
  | effect: u16 ItemVisualEffect HASH16, u32 MTXTypeGameSpecific HASH32, u8 | `0x1426c3f50` → `+0x40` |
  | u8 ItemStances row (17-byte rows) | `0x1426c4fd0` → `+8` |
  | u16 ItemVisualIdentity HASH16 (the item's own look) | `0x1426c4c50` → `+0x68` |
  | u8, u8, u8 | → `+0x78`, `+0x79`, `+0x7a` |

  A present record is 21 bytes. The hashes are looked up by key: a missing
  key gives an empty reference.
- **Visual slots.** A record's position is the visual slot of an equipment
  inventory: the Inventories.datc64 u32 at row byte 23 (31 for none).

  | Slot | Inventory |
  |---|---|
  | 0 | Weapon1 |
  | 1 | Offhand1 |
  | 2 | Weapon2 |
  | 3 | Offhand2 |
  | 4 | Weapon3 |
  | 5 | Offhand3 |
  | 6 | BodyArmour1 |
  | 8 | Helm1 |
  | 9 | Gloves1 |
  | 10 | Boots1 |
  | 14 | Ring1 |
  | 15 | Ring2 |
  | 16 | Belt1 |
  | 17 | Amulet1 |

  No inventory uses the other slots up to 30. They are probably for
  cosmetics only.
- **Data used for the test.**
  - BaseItemTypes (PoE2): the ItemClasses key is at row byte 8, the
    ItemVisualIdentity key at row byte 124.
  - ItemVisualIdentity: HASH16 is at row byte 40, as on PoE1.
  - ItemStances rows: Wand 2, Staff 5, TwoHandMace 7, Shield 9, Spear 10,
    Crossbow 12, Talisman 19.
- **Auth.** `LoginServerSession.Poe2Preview` (character → visible items)
  fills the `0x15` selected entry's blob and each `0x11`. Auth leaves it
  unset, so the blobs stay empty, as before.

**Live test (2026-11-04).** Auth set the hook for the test only, then the
experiment was removed:

| Character | Items sent | Character screen |
|---|---|---|
| "Exile", Witch | Withered Wand in slot 0 (type 9, look `0x8a43`, stance 2) | holds a glowing wand in her right hand; before, she was empty-handed |
| "Brakka", Warrior | Felled Greatclub in slot 0 (type 18, look `0x0153`, stance 7) | holds the club |
| "Brakka", Warrior | the club, plus Rusted Greathelm in slot 8 (type 26, `0x1ff7`) and Rusted Cuirass in slot 6 (type 25, `0xb16e`) | also wears the helm and the plate cuirass |

Limits:
- **Not filled yet.** Nothing fills the preview until characters have items.
  The in-game player's visible equipment (the PoE2 Inventories component,
  sent as 2 zero bytes) is not mapped either.
- **Unknown fields.** The three trailing bytes and the u8 after each
  reference are sent as zeros; what they do is not known.

## Wave 19 — leaving the town: exits, the change of area and Clearfell (2026-11-04)

The player walks out of Clearfell Encampment into Clearfell (G1_2), arrives by
its exit back to the town, and walks back. Each area's exits come from a capture
of the client's own level generation.

- **The exit object**, `Metadata/MiscellaneousObjects/AreaTransition`
  (`AreaTransitionObjectPoe2`). The client's readers consumed it exactly, live:

  | Part | Bytes | Reader / note |
  |---|---|---|
  | object flags | u8 `0x02` | bit 1 → `+0x8d` bit 2; create object (`0x1421343c0`) then puts the object in the wake zone (`0x141e73d70`, PoE1's separate `0x1a9`). Without it the exit is neither drawn nor on the map |
  | base data count | u8 0 | |
  | Positioned | 17 | i32 x, i32 y, f32 rotation, u16, three u8 (the player's layout; grid position at component `+0x444`/`+0x448`) |
  | Animated | u8 bit 0, then `WStr32` .ao | |
  | AreaTransition (`0x1416e2dc0`) | 4 or 5 | u8 state (7 bits + top bit), u8 variant 2 + u16 WorldAreas HASH16 (`0x141d9bca0`), then a compact index **only** when a flag of the area is set (`[[object +8] +0x78] +0x98`, byte `+0x14`) and the state is 0 |
  | Stats | 7 | compact count, u32, u8, u8 |
  | ObjectMagicProperties | 4 | `08 00 00 00`, normal and identified (a clear bit 3 shows "Unidentified", `0x1403e1960`); reader `0x141dd5850` on build 26744644 (wave 49; `0x141dc8190` lies in a copy constructor there) |
  | MinimapIcon (`0x141d91260`) | u8 | bit 1 shown (`+0x39`, object `+0x8d` \|= 8), bit 2 `+0x38`, bit 0 → u16 icon, bit 3 → variant |
  | InteractionAction (`0x141d81480`), tasks | u8, u8 | |

  The index: live, the town's exits read one and Clearfell's read none. A sent
  index in Clearfell shifts every later component, and the client stops on
  "Buffer Underflow" (thrown via `0x1421bffd0`; found by tracing each
  component reader's stream position). The Gateway sends it in towns only.
- **The change of area.**
  1. S→C `0x2f1` (`ChangeArea`): u8 route, u16 destination HASH16, u8. The
     client shows the loading screen and answers C→S `0x355` (3 bytes), then a
     C→S `0x362` of 868 bytes (PoE1's `0x2cb` analogue; not framed, dropped).
  2. The Gateway asks Auth's control `transfer` (ticket, area) for the
     destination ticket, on `0x355` or after 2 s.
  3. S→C `0x29` (`ConnectInstance`, reader `0x142152020`): PoE1's `0x27` with
     the route byte first and one more u8 last. u8 route, str host, u16 port,
     u32 IPv4 (big-endian), u32, u16 area HASH16, u32 ticket, u8, u8, 64-byte
     instance key, 8 bytes, u8. The client opens a new instance connection with
     the ticket ("Got Instance Details from login server").
  4. The Gateway serves the new connection the destination area. It remembers
     which area the ticket left (`Poe2Areas.CameFrom`) to place the arrival.
- **Taking an exit.** Clicking an exit sends nothing yet (the client is in WASD
  mode, and the exits are not targetable). The session takes the exit when the
  walk estimate comes within 6 cells of it (`ExitReach`), once the player has
  been out of reach of every exit (an arrival is beside one).
- **Where the exits are: a capture of the level generation.** The client
  generates each level itself and meets every object its rooms place, server
  ones included. For each, `0x141ff3490` asks the spawn predicate `0x1415a16b0`
  (vtable `[+0xa0]`, call returning to `0x141ff3844`) whether the client creates
  it:
  - `rdx` = the room's object record: `+0` type handle, `+8` .ao handle (a
    handle's `+8` points to its UTF-16 path);
  - `r14` = the room; `[r14]` is its .arm handle (still the caller's register on
    entry);
  - caller `rsp + 0x70` = i32 x, i32 y in grid cells (the room placed and
    turned), f32 world x, y, z, f32 angle in radians.

  `scripts/walkmaps/poe2_walkmap.py` now also writes
  `<area>_seed<seed>.objects.json`: exits, arrival markers, waypoint,
  checkpoints, monsters, chests. The level's objects come before its
  walkability provider. The login scene's come before its other provider, and
  the world maps' (generated while the grid settles) after. So the script keeps
  the objects met since the previous provider. Decoration, flow fields and sound
  objects are left out.
- **Where each exit leads.** A level's graph (`.tgr`) labels the node of each
  exit room `entranceK`: the area's K-th WorldAreas connection.
  - Clearfell's `felling_*.tgr`: `town_N` is entrance1 (G1_town),
    `mud_entrance` entrance2 (G1_3), `exit_woods` entrance3 (G1_4).
  - The town's: entrance1 by the lumbermill (G1_1), entrance2–4 by its three
    gates (G1_2).

  The capture names the room and model, not the node, so `Poe2Areas` maps a
  fragment of either to the destination. Only the town and Clearfell have rules.
- **Arrival.** Each exit room has an `AreaTransition_Auto` marker 14–18 cells
  from the exit: the arrival by that exit. Without a marker (the town's gates),
  the arrival is the first walkable cell 8–20 cells from the exit. A login into a
  non-town area arrives by its entrance1.
- **Act 1 areas** (WorldAreas: id `+0`, Connections `+22`, HASH16 at row byte
  42) are in `Poe2Areas.Act1`. The walk maps and captures are named by their id.

Clearfell, seed 1:

| Object | Grid | Room |
|---|---|---|
| exit to G1_town (generic_cylinder) | (1001, 474) | `lumbermill_exteriorN.arm` |
| its arrival marker | (1001, 460) | |
| exit to G1_4 The Grelwood | (280, 999) | `exit_woods.arm` |
| exit to G1_3 Mud Burrow (generic_cylinder_vert) | (655, 1406) | `mud_entrance_woods_2.arm` |
| waypoint | (585, 1344) | `mud_entrance_woods_2.arm` |
| camp: 3 CourtGuardZombie, CampsiteChest | around (1140, 1360) | `campsite_03.arm` |

**Live test (2026-11-04).**
- Walking into the town's north gate sends `0x2f1`. The client loads Clearfell
  (instance 2, seed 1) and arrives at (1001, 460), beside an exit drawn and
  labelled "Clearfell Encampment".
- Walking into that exit returns to the town at (317, 197), by the north gate.
- The Clearfell walk map (1656 × 1656) was captured on the way.

Limits:
- Only the town and Clearfell are captured. Each further area needs one visit
  with the capture running, and its exit rules in `Poe2Areas`.
- The layouts are those of seed 1 (Auth's seed). Another seed needs its own
  capture.
- Exits are taken by walking into them; the click is not mapped.
- The town's gates are still not drawn.
- C→S `0x362` is not framed.

## Wave 20 — monsters, and the wake zone outside towns (2026-11-04)

Clearfell's camp has its three CourtGuardZombies, drawn where the level puts
them. Outside towns the player is drawn and updated too: it had been frozen
there since wave 19.

- **The wake zone.** Outside towns, the client draws and updates only the
  objects in its wake zone. Create object (`0x1421343c0`) puts an object there
  when bit 1 of its flags byte is set (`+0x8d` |= 4, then `0x141e73d70`). Towns
  wake everything, so the player (flags 0) worked in the camp.
  - Symptom in Clearfell: the player was not drawn, the camera did not follow,
    and mana did not regenerate.
  - The world itself ran: its frame step `0x142130840` was called 30 times a
    second and emptied its message queue (Frida).
  - Wave 19 found the same bit for the exits. The player, the exits and the
    monsters now all send `0x02`.
- **Pause** (no effect on the freeze, kept because it matches PoE1).
  - C→S `0x1ff` (4 bytes, `0x142129330` / `0x1421293a0`) is PoE1's `0x1d4` with
    the route byte: u8 route, then u8 1 = pause or 0 = resume. The client counts
    its requests (instance `+0x2734`) and sends only the first pause and the
    last resume, where `0x141003e60` allows a pause (not in towns). It sends one
    pair while it loads Clearfell.
  - S→C `0x1fe` (world group, class `0x14350c430`, read `0x142184420`) is
    PoE1's pause state `0x1d3` behind the world message header: u8 flags, bit 0
    → `+0x20`, bit 1 → `+0x21`.
  - While the state is set (1.0.1: world `+0x8c0`) the client's frame step
    (`0x14252e190`) advances its objects by 0 and its Life component's tick
    (`0x1421f6f00`) returns: walks, animations, buff times and life drains stand
    still and go on by themselves. Messages are still applied, so what the
    server does during a pause shows at once.
  - So the session runs on a game clock that stands still too
    (`InstanceSessionPoe2.Pause.cs`): `Handle`, `Tick`, `DueTick` and
    `PlayerDueAt` turn the caller's time into it, every other time in the
    session is the game's. Before, only the monsters and a few timers waited:
    damage over time, grounds and the player's own times ran on. Seen in the
    1.0.1 client on 2026-12-25: damage over time and minions wait for the resume.
  - The session answers each request with its state. `0x1ff` and C→S `0x23d`
    are now framed. `0x23d` (4 bytes: u8 route, u8 code) is "tutorial done", not
    part of the pause: code = Tutorial.datc64 row + 1 (2 the life flask's, from
    `0x140f55790`; 7 the stash's Ctrl+click when the stash closes, `0x140f2acfb`;
    `0x10` the shop or cosmetics tab; `0x63` sprint). The server sets the row's
    QuestFlagComplete (`InstanceSessionPoe2.Tutorials.cs`): each tutorial checks
    its flag when it starts (CTRLClick `0x140f2a77d`, Sprint `0x140f68aa9`) and,
    unset, started again every time (the stash hint stayed on screen, live).
- **Monster types: S→C `0x21`** (read `0x14215aac0`, write `0x14215a9e0`). It is
  PoE1's `0x20` with the route byte:
  - u8 route, u16 count and u16 preload (big-endian);
  - count × raw little-endian u16 MonsterVarieties row;
  - count × u8 level.

  The client registers `"<variety Id>@<level>"` for each pair. Create object
  `0x2f7` then names that path's hash. `InstanceProtocolPoe2.MonsterTypes` and
  `MonsterObjectPoe2.TypePath` build them.
- **The monster blob** (`MonsterObjectPoe2`). Its components are the base
  type's .ot chain: Positioned first, then the sections parent-first. A
  CourtGuardZombie has 14 (Frida, component vtables in deserialize order):

  | Component | Bytes |
  |---|---|
  | object flags, base data count | u8 `0x02`, u8 0 |
  | Positioned | 17: i32 x, i32 y, f32 rotation, u16 team, three u8 |
  | Stats | 7: compact count, u32, u8, u8 |
  | ObjectMagicProperties | 4: `08 00 00 00`, identified (wave 49 below) |
  | BaseEvents, Pathfinding | 0 |
  | Buffs | 2 |
  | Life | 107: pool (life) + 14, pool + 14, pool, 3 × 6, 6, u8 (the player's is longer) |
  | Animated | u8 bit 0, then `WStr32` .ao |
  | Inventories | 2 |
  | Actor | 40 |
  | Monster, Functions | 0 |
  | Transitionable (`0x142180490`) | u8 state 1..num_states (7 bits) |
  | StateMachine (`0x14214cc50` → `0x141dfa4a0`) | u8 shared-state count, u8 shared-timer count, per state a compact value and a u8 |
  | tasks | u8 |

  The StateMachine throws when its count is not the type's. CourtGuardZombie's
  .ot has one shared state, PoE2's `define_shared_checkpoint_state = "dead;"`.
  Live, each zombie blob was read 310/310 (188 bytes and its 59-character
  model). Other components are not written yet: `Poe2Monsters.InArea` leaves
  such varieties out with a note.
- **Which monsters.** The area captures (wave 19) list the monsters the level
  places. `data/poe2/monster-varieties.json` lists the varieties the server
  can create: MonsterVarieties row, components and shared states.
  `scripts/re/poe2/monster_varieties.py` writes it:
  - the varieties are the captured `Metadata/Monsters/` types that are
    MonsterVarieties Ids (row size 1030: Id `+0`, BaseMonsterTypeIndex `+72`);
  - each base type's .ot chain is merged with `ot_components.py`, which now
    also reads `define_shared_checkpoint_state`;
  - the files come from the Steam bundles through
    `scripts/re/poe2/steamdump` (moved into the repository from the session
    scratch).
- **Area level.** The monsters take the area's level, WorldAreas' i32
  AreaLevel at row `+38` (`Poe2Areas.Area.Level`): the town 15, Clearfell 2.
  These match the client's "Generating level N area" log lines.
- **Testing far from an entrance.** The Gateway's `Game_POE2_SPAWN=x,y` puts a
  login at that cell. Transfers still arrive by their exit.
  - Auth's `Game_POE2_START_AREA=<hash16 hex>` logs straight in to that area.
  - Clearfell's camp: `Game_POE2_START_AREA=9875`, `Game_POE2_SPAWN=1154,1297`.

**Live test (2026-11-04).**
- Login to Clearfell: the player is drawn at the town exit, and its mana fills.
- With the spawn by the camp, the three zombies stand around its fire, at
  (1116, 1371), (1158, 1364) and (1158, 1326).
- Walking back to the town and out again still works.

Limits:
- The monsters stand still: no AI, no attacks, no hits (waves 21–23).
- Their life is a placeholder 30. Their stats (MonsterVarieties' life,
  damage, level scaling) are not read.
- Only varieties made of the base components, Transitionable and StateMachine
  are written. Two varieties are in the captures so far.

## Wave 21 — skills, the skill bar and a targeted attack (2026-11-04)

The player has Punch and the dodge roll. Punch shows in the skill picker, can be
put on a slot of the skill bar, and a left click on a monster with it makes the
player walk to the monster and punch. Nothing is hit yet (wave 22).

- **The Actor's skill list** (`ActorSkillsPoe2`, `SkillsPoe2.cs`). The Actor
  body (`0x142147300`) reads it on create through `0x142149510`, right after its
  flags byte. A record (`0x142188d50`) is:
  - u32 skill id, u8 stats source (0 = the Actor's stats);
  - a GrantedEffectsPerLevel reference (u8, u32 row) and a
    GrantedEffectStatSetsPerLevel reference (u8, u32 row);
  - u8 flags, u8 supports, u32 × 3, u8;
  - a compact stats list (the skill's own stats), u8.

  The list ends with three empty lists (PoE1's soul budgets, a new u8 list,
  cooldowns). Skill ids share the manager with the type's basic actions
  (ActionTypes HASH16 & 0x3fff), so the server's start at `0x102`.
- **The starting skills** (`Poe2StartingSkills`, read with the new
  `scripts/re/poe2/dat.py`):
  - Punch: GrantedEffects MeleeUnarmedPlayer, GEPL and GESSPL row 40. Its stats
    are the class's unarmed weapon (Characters WeaponSpeed 606 ms, MinDamage 2,
    MaxDamage 5/6/8, MaxAttackDistance), sent as final values in the player's
    stats and the skill's;
  - the dodge roll: Characters StartingSkill, GEPL 899, GESSPL 905.
- **The skill picker's list: S→C `0x66`** (reader `0x142153f60`, game-state
  case `0x142106d28`). Without it the picker is empty whatever the Actor has.
  - u8 route, u8 merge (0 replaces the list `0x1421386c0`; else updates
    `0x142138af0`), u8 count;
  - on build 26744644 the local player's case is `0x142116218`: merge 0 →
    `0x142148000` (clears the list at `+0x140`, inserts each entry in id
    order), else `0x142148430`, which binary-searches each entry by id and
    only overwrites the one it finds. An id the list lacks is copied to the
    vector's end without growing it: lost. Both then refresh the bar
    (`0x1421246e0`). So a skill learned in a session (a cut gem, a weapon's
    first skill) needs the full list; with a merge it stayed off the bar and
    the picker until the next area (live 2026-11-30). The session keeps the
    ids the client's list holds (`SkillListUpdate`): a merge when it has them
    all, else the full list with the new ones added;
  - count × 64-byte entries: u32 id, u8, five bytes of slot bits (bit n = bar
    slot n; slot 0 is the left mouse button), u8 × 3, 3 bytes, 24, 24.

  The SkillsList UI (`0x140c6b060`) keeps an entry when its id is in the
  Actor's skill manager and its GrantedEffects is not hidden (+0x6e). It groups
  them by the id's high bits: skills, the `+0x318` group, actions. `0x255`,
  thought to be the bar in wave 20, is a one-time 112-byte copy into
  `game+0x80c8`.
- **Putting a skill on a slot: C→S `0x5c`** (8 bytes, sent by `0x142112ea4`):
  u8 route, u8, u8 slot, u32 skill id. The client binds it locally
  (`0x142138c90`), but the bar shows the icon only after the server's `0x66`
  merge with the new slot bits. The session keeps the slots for the session
  and answers with each changed skill's mask (the old skill of the slot loses
  its bit).
- **Skill use: C→S `0x1a5`** (built by `0x14210faa0`), PoE1's `0x24`/`0x25` in
  one message:
  - u8 route, u32 skill id, u16 flags (`0x0400`), u8 sequence (`0xff`),
    u8 options;
  - options bit 3: a u32 target object id follows;
  - i32 x, i32 y: absolute with a target, else relative to the player.

  19 bytes, or 23 with a target. Live: Space sends the dodge roll with a
  relative cell; a click on a zombie sends Punch with its id and cell.
- **The echo: S→C `0x1c8`** (read `0x141f69830`), PoE1's action started
  `0x1ab`: object header (u32 id, u32, u8, u16), u16 flags (bit `0x80`: a u32
  target id follows), compact actor x, y, compact target x, y, u32 skill id,
  u16 sequence (`0xffff`: the client starts it), u8. As in PoE1, an attack on
  an object waits for it; the session answers a targeted use of a granted skill
  from the player's estimated cell.
- C→S `0x67`/`0x68` (the client toggling entry flags, `0x1421134a0` /
  `0x1421132f0`) and `0x173`, `0xbc`, `0x13d`, `0x1ac` are framed but not
  answered.

**Live test (2026-11-04).**
- Punch shows in the picker of the left mouse slot and binds; its icon appears.
- A click on the Rotting Guard by Clearfell's fire: the player walks to it and
  punches (the animation plays). The dodge roll rolls on Space.

Limits:
- No damage, no monster reaction (wave 22).
- The slots are not saved between sessions.
- The dodge roll is not echoed; the client runs it by itself.
- Untargeted uses (a punch at the ground) get no answer.

## Wave 22 — hits and monster death (2026-11-04)

Punching a Rotting Guard takes its life down; at 0 it dies and can no longer be
targeted. Loot needs items on the ground, so it moves to the items wave.

- **Where object messages go.** The world handler (`0x1421343c0`, which also
  runs create object) sends ids `0x1af`–`0x2a6` through a jump table to the
  object's components (index tables `0x14213647c` / `0x142136440`):

  | Ids | Component | Handler |
  |---|---|---|
  | `0x1c5` | remove from the world (`0x141e717a0`) | — |
  | `0x1c6` / `0x1c7` | enter / leave the wake zone | `0x141e73d70` / `0x141e740a0` |
  | `0x1c8`–`0x1ce`, `0x1d8`–`0x1dc`, `0x1f9`–`0x1fc`, `0x222`, `0x223`, `0x295` | Actor | `0x1421497c0` |
  | `0x1cf`–`0x1d1`, `0x296` | Life | `0x141d8ea60` |
  | `0x1d2`, `0x2a4`–`0x2a6` | Animated | `0x141da8a40` |
  | `0x1d3`–`0x1d7` | Stats | `0x1421820a0` |
  | `0x1eb`–`0x1ed` | Buffs | `0x141db52d0` |
  | `0x1dd`–`0x1ea` (most) | Positioned | `0x141dda7c0` |

  PoE1's ids `0x1a8`+ map to `0x1c5`+ with gaps: action started `0x1ab` →
  `0x1c8`, action target `0x1ad` → `0x1cb`, life `0x1b1` → `0x1cf`, stats
  `0x1b3` → `0x1d3`. The action hit (PoE1 `0x1af`) is `0x1fb`: header, u16
  sequence, u32 target, u16 flags, u8 kind, then a u16-length opaque blob
  (`0x141f4d500`); not sent yet (the blood and the impact sound).
- **Life: S→C `0x1cf`** (read `0x141f6cb20`). Object header, u8 flags (pool in
  bits 0–2; bit 7 compact current, bit 6 u32 → `+0x24`, bit 5 u32 → `+0x28`,
  bit 4 u16 → `+0x2e`), u8 (`+0x30`, passed to the death slot), then the fields.
  - Pools: 0 life `+0x1a8`, 1 `+0x200`, 2 energy shield `+0x240`, 3 `+0x298`,
    4 mana `+0x2e0`, 5 `+0x330`.
  - The store `0x141d88f20` copies every field whether its bit is set or not,
    so the server sends all of them (0, as in the blob).
  - Life going from ≥ 1 to ≤ 0 calls the owner's death slot (vtable `+0x130`);
    back above 0, its revive slot (`+0x158`).
- **Stats: S→C `0x1d3`** (read `0x141f6de60`): PoE1's `0x1b3` with a u8 after the
  header, then compact count and (compact key, compact value) pairs. At death
  the server sets `hide_mini_life_bar` (`0x2733`): as in PoE1, the mini life
  bar otherwise keeps its last sliver.
- **Monster life.** `monster_varieties.py` now also writes each variety's
  combat columns (Name, Life/Damage/ExperienceMultiplier, AttackSpeed,
  attack distances, MovementSpeed, ObjectSize) and
  `data/poe2/default-monster-stats.json` (DefaultMonsterStats by level: life,
  damage, experience, accuracy, evasion, armour). A Rotting Guard at level 2
  has 20 × 100 % = 20 life. The monster's Stats component now carries
  `maximum_life`, which the life bar needs for its fraction.
- **The hit** (`InstanceSessionPoe2`). A targeted use of an attack skill
  (`AttackPoe2.Of`: the skill's main-hand damage, attack time and reach) on a
  live monster starts an approach: the player walks at the walk speed until
  within reach, the swing starts once the previous one has ended, and the hit
  lands at half the attack time. The session's `Tick` then rolls the damage
  and sends `0x1cf`. A move before the hit cancels it, the walk estimate placed
  where the approach had got.

**Live test (2026-11-04).** The Rotting Guard by Clearfell's fire: the first
punch took its bar to about 70 %; it died on the fourth (2–8 per punch), its
bar hidden, and could no longer be targeted.

Limits:
- No loot (items on the ground are the items wave), no action hit `0x1fb`
  (blood, sound), no flinch.
- No experience (wave 24). Monsters do not fight back (wave 23).
- Monsters do not move, so the approach aims at their placed cell.

## Wave 23 — monsters fight back, the player's death (2026-11-04)

The area's monsters now chase the player, attack it in reach and take its
life; at 0 the client shows the death screen and "Resurrect at Checkpoint"
revives the player. Code: `InstanceSessionPoe2.Monsters.cs`.

- **Monster attack data.** `monster_varieties.py` adds MaxAgroRange, the type's
  DamageSpread and the variety's first GrantedEffects row (its attack) with
  that effect's GrantedEffectsPerLevel / GrantedEffectStatSetsPerLevel rows by
  level. `Poe2Monsters.AttackOf` builds the attack: the level's Damage ×
  DamageMultiplier, ± DamageSpread, the variety's AttackSpeed as the attack
  time, MaximumAttackDistance as the reach.
  - A level 2 Rotting Guard: 10.26 × 120 % = 12 (10–15) per hit every 2.5 s.
  - PoE1's server (and Path of Building) also multiply the damage by the attack
    time in seconds. For PoE2 that gave 25–37 per hit against a 58-life
    Warrior, so it is left out until PoE2's rule is known.
  - The attack is the first entry of the monster's Actor skill list (id
    `0x102`, the same layout as the player's), so the client knows the skill
    its actions name.
- **AI** (`MonsterTick`, every frame; each monster decides every 0.25 s).
  - Aggro within MaxAgroRange cells (as PoE1 reads it; 105 for the Rotting
    Guard); a hit from the player provokes a monster from any distance.
  - Out of reach (MaximumAttackDistance + 2 cells), it walks to the edge of
    its reach on the line to the player, at MovementSpeed cells/s; the order is
    renewed once the target point has moved 3 cells.
  - In reach and free, it swings: S→C `0x1c8` with skill `0x102`, flags
    `0x0408` and the player as the target. The hit lands at half the attack
    time if the player is still within reach + 3 cells, and sends `0x1cf` on
    the player.
  - The server estimates each monster's cell along its walk;
    the player's approach now aims at that cell.
  - The monsters wait 2 s after the player enters (the client is still
    loading), start a pack 0.25 s apart, and stop while the client has the
    game paused (C→S `0x1ff`: loading, the Esc menu), as everything does.
- **The chase is a MoveTo.** PoE1's chase (`0x1c8` with the Move action
  `0x2909`, the client pathing) left PoE2's monsters standing. S→C `0x1e0`
  (Positioned, read `0x141f6d540`) makes them glide to the point: object
  header, u32 x, u32 y, u32 height marker (`0x7fffffff`: terrain), u32 float
  duration, three u8 (0).
- **The death screen: S→C `0x6d`** (read `0x142154590`). Found from the
  `death_screen` panel:
  - the panel's constructor `0x1403af980` is built by the HUD at
    `0x140fcf1ec` into HUD `+0xa88`; its setup is `0x1403b0f60`;
  - HUD vtable `+0x5c0` (`0x140fee6d0`) calls the setup from a task
    (`0x141016e40`) queued by in-game `0x141010240`;
  - that function is a listener at instance `+0x12f0`, fired by the instance
    dispatcher's case `0x12` (`0x142123e6f`), which is id `0x6d`.

  Format: u8 (`+0x10`), u8 flags (bit 0 → `+0x1a`, bit 1 → `+0x1b`, bit 2 →
  `+0x18`, bit 3 → `+0x19` = hide, bit 4 → `+0x1c`). The panel takes (bit 2,
  bit 0, bit 1). With flags 0 it shows "You have Died" and "Resurrect at
  Checkpoint".
- **Resurrect: C→S `0x6c`** (4 bytes; live `00 6c 00 00` from "Resurrect at
  Checkpoint", followed by an unframed `0x178`, 8 bytes). As PoE1's server, the
  session answers:
  - the death screen hidden (`0x6d` with bit 3);
  - full life (`0x1cf` from 0 runs the client's revive);
  - a teleport to where the player entered: S→C `0x1dd` (Positioned, read
    `0x141f6d1c0`): object header, u32 x, u32 y, u32 height marker, u32
    float z;
  - every monster calms down (no aggro, 2 s wait), and the living ones heal
    to full.
- A dead player's moves and skill uses get no answer.
- **An attack at the ground is echoed** (`0x1c8` toward the player's cell plus
  the use's relative x, y). Unanswered, the client sent no further skill use.
  The dodge roll still gets no answer; the client runs it alone.

**Live test (2026-11-04).** Spawned by Clearfell's fire (`SPAWN=1154,1297`),
next to three Rotting Guards:
- they glided to the player and their swings took its life (58 → 0 in about
  6 s for the three);
- "You have Died" showed with "Resurrect at Checkpoint", and the click
  revived the player at full life;
- seven punches in a row while being hit killed one guard.

Limits:
- No experience (wave 24), no loot (items).
- The chase glides straight through walls: MoveTo has no pathing. Whether the
  client animates the walk is not checked.
- Damage, aggro range and speed units are PoE1's reading of the columns, not
  checked against PoE2 (wave 89: Path of Building PoE2 confirms that monster
  base damage ignores the attack time).
- No action hit `0x1fb`, no stun, no flinch, no player regeneration.
- The "in town" button and hardcore death are not handled.

## Wave 24 — experience (2026-11-04)

A kill gives the player experience; the client's experience bar and its level
follow. Code: `InstanceSessionPoe2.Experience.cs`, `InstanceProgressionPoe2.cs`.

- **The experience is a component update: S→C `0x2f9`** (world group, read
  `0x141f6c8d0`). PoE1's `0x2ba` has no PoE2 counterpart.
  - Format: object header, compact length, then that many bytes: the
    component's index in the object's list, then that component's update.
  - The world handler (case at `0x142136123`) picks the component by that
    first byte and calls its vtable `+0xb0` with the rest.
  - A player's components: Positioned 0, Stats 1, Pathfinding 2, Buffs 3,
    Life 4, Animated 5, Player 6.
- **The Player update** (reader `0x141dd0b90`) starts with u16 flags, read raw
  (little-endian):
  - bit 0: u32 experience, raw. It goes to the same setter as at the
    player's creation (`0x141dd1360`), which derives the level;
  - bit 1, bit 3: flags (`0x141deebf0`);
  - bit 2: u16 at `+0x200`; bit 6: u16 at `+0x202`;
  - bit 4: more fields; high byte bit 0: 5 raw bytes.

  So the experience is `02f9`, header, `07`, `06 01 00`, u32 LE total.
- **The gain** is PoE1's rule (`Progression.MonsterExperience`):
  - DefaultMonsterStats' Experience at the monster's level × the variety's
    ExperienceMultiplier, with the level penalty, capped at the start of the
    last level;
  - every monster counts as normal rarity;
  - it goes to the killer only (no range rule; there is one player).
  - A level 2 Rotting Guard gives 18 (multiplier 100 %).
- **The level table**: `scripts/re/poe2/experience_levels.py` writes
  `data/tables/ExperienceLevels.json` from PoE2's ExperienceLevels. Its 100 rows
  match PoE1's (level 2: 525). Without it the experience is 0 and kills level
  nobody up.
- **A new level**:
  - sends the class's new maximum life and mana (`0x1d3`, `Poe2CharacterStats`)
    and refills both (`0x1cf`, life pool and mana pool);
  - the Gateway saves it to Auth (`set_level`), so the character comes back at
    that level's start. The experience into the level is not saved.

**Live test (2026-11-04).** A level 1 Warrior killed a Rotting Guard in
Clearfell. The bar's tooltip read "Level 1 (3%)", "Current Exp: 18 / Next
Level: 525".

Limits:
- The level-up (30 kills at level 1) is checked by unit tests only: the new
  maximums, the refill and the save to Auth.
- The experience into a level is lost when the player leaves the area or logs
  out.
- No rarity, no party share, no PoE2 death penalty.

## Wave 25 — monster drops and the pickup (2026-11-04)

A kill can drop a currency item where the monster fell; a click on its label walks
the player there and puts it in the main inventory. Code:
`InstanceSessionPoe2.Loot.cs`, `WorldItemObjectPoe2.cs`, `Poe2Inventory.cs`,
`Poe2Items.cs`, `scripts/re/poe2/item_types.py`.

- **The item data is PoE1's** (reader `0x1421ecfc0`, wire `0x1421ecef0`):
  - u32 type HASH32, u16 flags (bit 9 → one u64), then each component's data
    through its vtable `+0x28`, in the .it chain's order;
  - on the wire: u16 big-endian length, then that.
  - Base (vtable `0x1435736b0`, read `0x1425a0e50`, as PoE1): u16 visual
    HASH16, u8, u8 (`+0xc7` corrupted), u16 flags, u8; the rest hangs on flags.
  - Usable (vtable `0x143573580`): its read is `ret`, no data.
  - Stack (vtable `0x143574c88`, read `0x1425cd230`): u16 LE count.
  - Currency is Base, Usable, Stack (Item → AbstractCurrency →
    StackableCurrency).
- **The item types**: `scripts/re/poe2/item_types.py` writes
  `data/poe2/item-types.json`: the 568 currency rows players see, with HASH32,
  grid size, drop level, ItemVisualIdentity HASH16, components and CurrencyItems
  stack size. Scroll of Wisdom is `AF0B8850`, visual 2083, stack 40.
- **The ground item** is `Metadata/MiscellaneousObjects/WorldItem`, created with
  `0x2f7`:
  - .ot: Positioned, BaseEvents, Animated, WorldItem, InteractionAction (+ client
    Render, Targetable);
  - Positioned is the PoE2 player's (17 bytes); object flags `0x02` put it in the
    wake zone, as the exits;
  - WorldItem (vtable `0x1434d86b8`, read `0x141e02860`): u32 (non-zero → one
    more u32), u8 flags, u32 visual override (0: the item's), then the item data.
- **The drop** is our own rule, not PoE2's: 35 % per kill
  (`Game_POE2_DROP_CHANCE`, 0–100), then Scroll of Wisdom 60, Orb of
  Transmutation 25, Orb of Augmentation 15 among those whose drop level the
  monster reaches. (Wave 67 replaces these numbers.)
- **The pickup click** is a skill use, C→S `0x1a5`:
  - skill `0x2000C266`, flags `0x0400`, options `08`, the item's entity id as
    target, then x, y;
  - live: `01A5 00 2000C266 0400 FF 08 00001007 00000483 00000519`.
  - The server echoes it at once (`0x1c8`, as PoE1's server does), the client
    walks, and on arrival (2 cells away by the walk estimate) the server sends
    the removal and the inventory change. A move cancels it.
- **Remove object: S→C `0x2fa`**, the object header only (read `0x141f4b800`;
  PoE1's `0x2bb`).
- **Inventory change: S→C `0xde`** (read `0x142158b20`, body `0x1427174f0`):
  - u8 route, u8 manager, u32 inventory id, u32 revision;
  - u32 count + the removed item ids;
  - u32 count + per added item (`0x1425aae20`): u32 id, u8 x, u8 y, wire item;
  - u8 flag.
  - The main inventory is id 1, 12 × 5. Revisions start at 1.
  - Stacks of the same type grow first: a grown stack is removed and added
    again under a new id. With no room the item stays on the ground.

**Live test (2026-11-04).** With `Game_POE2_DROP_CHANCE=100` a Rotting Guard
dropped a Scroll of Wisdom with its label. A click on it: the server sent
`0x2fa` and `0xde`, the label went away, and the inventory showed the scroll at
the first cell, "Stack Size: 1/40". An Orb of Augmentation's label and tooltip
("Stack Size: 1/30") were checked earlier.

Limits:
- The inventory lives in the session: it is lost on leaving the area or
  logging out, and not in the save database.
- Only currency drops. No gold (it needs its own counter), no rarity, no
  equipment, no moving items in the inventory, no dropping them.

## Wave 26 — the starting weapon (2026-11-04)

A class with a starting weapon has it in the main hand, sees it on its model and
swings it. Code: `Poe2StartingSkills.cs`, `InstanceSessionPoe2.Loot.cs`,
`InstanceItems.cs`, `PlayerObjectPoe2.cs`, `Poe2Items.cs`,
`CharacterPreviewPoe2.cs`, `Program.Poe2.cs`, `scripts/re/poe2/item_types.py`.

- **The weapons**: `item_types.py` adds each class's Characters StartWeapons row
  to `data/poe2/item-types.json` (580 types): ItemClasses row, ItemStances row,
  WeaponTypes values (damage, attack time, reach, critical), the classes that
  start with it, its basic attack (ActiveSkills `player_melee_*`, GEPL and GESSPL
  rows) and its WieldableClasses row. The Warrior's Wooden Club: class 12,
  6–10 damage, 690 ms, reach 13, Mace Strike rows 400, wieldable 5.
- **In the main hand**: S→C `0xde` into the Weapon1 inventory (Inventories row 2,
  2 × 4), sent right after the empty inventories (`0xdf`), before enter area.
  The player's Inventories records (`VisibleItem`) show it on the model:
  visual slot 0, the ItemVisualIdentity, the stance, type = ItemClasses row + 1
  (`0x1425afac0`; `0x77` none).
- **Usable**: Mods `+0x263`, the u8 right after the level requirement. 0 makes
  the client treat the item as unusable: its popup says "You cannot use this
  item" (`0x1425d1300` → `0x1425d39b0` → `[+0x1964]` → ClientStrings 328, fetched
  by `0x1423bf2b0` with id − 1), and a worn weapon's slot is drawn red. An item
  without Mods gets 7 there (`0x1425d15ff`); we send 7. Verified live: the slot
  is no longer red.
- **The hand weapon types**:
  - stat key 3 `main_hand_weapon_type` / key 4 `off_hand_weapon_type` take the
    WieldableClasses row (0 unarmed, 5 one hand mace). It indexes the client's
    per-weapon bool tables at `0x142f65698` (two-handed?), `+0x20` (one-handed),
    `+0x40`, `+0x60`, `+0x80` (melee);
  - the Actor component's hand records: `+0x2c8` main / `+0x2cc` off, three
    records of stride `0x28` read by the Actor body (`0x142147300`) as u8, u8,
    WStr32; defaults at `+0x924` / `+0x928`. We send the weapon's type
    (ItemClasses row + 1, 13 for the club) in the first.
- **The skill's weapon check** (skill constructor `0x141e848f0`):
  - `+0x188` = stat `0x97f` skill_number_of_triggers ≤ 1;
  - `+0x18c` / `+0x191` / `+0x192` from `0x141e859c0`: stat `0x4795`
    active_skill_use_parent_weapon_type, else the caller's types →
    `0x141e85dc0` → per hand `0x141e862c0`;
  - `+0x193` from stats `0x64e`, `0x71a` skill_unusable, `0x97f`, `0x3f87`;
  - the skill button (`0x140c67b90`, 4th argument the current mana) greys the
    skill when `+0x18c` ≠ 0, `+0x190` = 0, `+0x188` = 0 or `+0x193` ≠ 0, among
    other flags. "[Not enough mana]" is only the label: the cost struct
    (`0x141e87300`: mana 0x2ac2, life 0x3333, ES 0x3659, rage 0x3356…) is 0.
- **Which attack**:
  - Mace Strike (`player_melee_1hmace`, ActiveSkillWeaponRequirement 2 "One Hand
    Mace", WieldableClasses [5]) stays greyed with all of the above sent. Its
    data equals Punch's but for the requirement. Not solved. Leads not yet
    followed:
    - which of the Actor's hand records the check reads depends on
      `[comp+0x210]` → `[+0xd8]` → … → `[+0x158]+0x20` and on the skill's `+0xdc`
      byte; the defaults at `+0x924` / `+0x928` may be the ones used;
    - other flags of the skill button (`[rsp+0x41]`, `[rsp+0x42]`) and `+0x193`;
    - the re-evaluation callers of `0x141e859c0`: `0x141e89b60`, `0x141d82bc0`,
      `0x141e88940`;
    - stats not sent yet: `0x532c` has_main_hand_weapon_stats, `0x532d`
      has_off_hand_weapon_stats, `0x390e` skill_disabled_by_stat.
  - Punch (`player_melee_unarmed`, an Unarmed skill) is offered but the client
    never sends it with a weapon in hand.
  - Default Attack (`player_melee`, GrantedEffects MeleePlayer, GEPL and GESSPL
    row 0; requirement 36 "Any Melee Weapon and Unarmed", WieldableClasses
    3, 8, 4, 9, 5, 10, 0, 16, 14, 1, 17, 20, 26) works: the picker shows it lit,
    the client sends `0x1a5` and its hits land. We give it, with the weapon's
    values, in Punch's slot; unarmed classes keep Punch.
- **Monster damage scale**: three Rotting Guards killed the Warrior in 4 s at the
  data's damage. Our own playability rule, not the game's: monster hit damage is
  scaled to 50 % (`Poe2Monsters.DamageScalePercent`, env
  `Game_POE2_MONSTER_DAMAGE`). No PoE2 rule lowering it was found: the zombie's
  GESSPL 26777 (StatSet 1334 MeleeAtAnimationSpeed) has BaseMultiplier 0.

**Live test (2026-11-04).** The Warrior entered Clearfell with the Wooden Club in
the main hand (tooltip normal, slot not red). With Punch in the slot the clicks
on a Rotting Guard sent nothing. With Default Attack bound from the picker, the
clicks sent `01A5 … 0400 FF 08 …`, two Rotting Guards died (`0x1d3`, and their
drops) and the third was hurt. At 50 % a Rotting Guard hits for about 6.

Limits:
- Bow and crossbow classes get Default Attack too, which their weapons do not
  meet, and there are no projectiles; wand and staff classes (no weapon values)
  keep Punch with the weapon in hand, which the client will likely refuse. Only
  the Warrior was tested.
- The weapon is given again at each entry; equipment is not saved and cannot be
  moved. (Wave 39: equipment moves and is saved; the weapon is given only to a save
  without equipment and without it.)
- The weapon's own basic attack (Mace Strike etc.) is not usable: fixed in the
  wave 26 follow-up below (after wave 27).

## Wave 27 — NPCs, dialogue, quest flags and waypoints (2026-11-04)

The town's NPCs, waypoint, stash and well exist; a click on an NPC opens its
dialogue and its options set the character's quest flags, which the client
keeps and the NPCs' states follow; the waypoint activates, opens the World panel
and travels. Code: `ServerObjectPoe2.cs`, `Poe2ServerObjects.cs`,
`InstanceNpcsPoe2.cs`, `InstanceQuestsPoe2.cs`, `InstanceWaypointsPoe2.cs`,
`Poe2Quests.cs`, `InstanceSessionPoe2.Npcs.cs`, `InstanceSessionPoe2.Quests.cs`,
`Program.Poe2.cs`, `InstanceDirectory.cs`, `scripts/re/poe2/server_objects.py`,
`scripts/re/poe2/quests.py`.

- **Server objects.** `scripts/re/poe2/server_objects.py` writes
  `data/poe2/server-objects.json`: the types the captures place under
  `Metadata/NPC/` and `Metadata/MiscellaneousObjects/` with an
  InteractionAction (21 in Clearfell Encampment), their .ot components
  (`ot_components.py`), StateMachine shared states and defaults, the
  `per_player_quest_flag_state_<state>_<value> = "Flag"` rules, and the
  NPCTalk rows of the type's NPCs row.
  - An NPCs Id is built from the .ot of the row's Metadata column (the client's
    object-type register; the Grelwood's kneeling Una), and a row without
    NPCTalk rows offers its NPCs `_10` base's (RenlyIntro → Renly), else none
    (the Grelwood's Hooded One in the tree, live 2026-12-01): the file's
    `ot` and `talkFrom`, [poe2-npcs.md](Agents/docs/poe2-npcs.md).
  - 19 objects are created with `0x2f7` after the monsters
    (`ServerObjectId(i) = MonsterId(monster count) + i`; dropped items come
    after them). Every blob is read exactly. The minimap shows Finn, Stash,
    Una, the well and the waypoint; Una has her quest marker.
  - An unknown type crashes the client (type lookup `0x141693840`):
    DogTrader_Entrance (extends "nothing") and the townspeople (Doodads) are
    the client's own and are not sent.
  - Blob per component (`ServerObjectPoe2.Blob`): Positioned 17 bytes,
    Animated (u8 1 + WStr32 .ao), InteractionAction u8 0, NPC u8 1 u8 0xff
    (reader `0x141d96820`), MinimapIcon u8 2, Stats 7 bytes, Transitionable
    u8, StateMachine (u8 count, u8 0 timers, per state compact value + u8 2),
    BaseEvents / Pathfinding / Functions nothing, HideoutDoodad nothing
    outside a hideout.
  - The town places every variant of an NPC (Una, UnaAfterIronCount, ...);
    the `visible` state of each follows the player's flags, so the client
    shows the one for its progress.
- **Talking.** A click on an NPC is C→S `0x1a5` with skill `0x2000C266` and
  the NPC as target (as a pickup). The server echoes `0x1c8`, walks the
  estimate to `TalkReach` (6 cells), then sends **S→C `0xa3`**: PoE1's `0x84`.
  Object header (the NPC), u8 mode (0xff = the option list), u8 player slot
  (the local player's `+0x181`, 0).
  - World handler `0x1421343c0`, case `0x1421349ed`, then
    `0x1421065a0(player, id, mode)`. Id 0 ends the dialogue; the dialogue
    state is at `+0x8150`, the NPC id at `+0x8154`.
  - The client builds the option list itself from NPCTalk and the player's
    quest flags: an option needs all of its column `_3` flags and none of its
    `_4` flags (PoE1's QuestFlag1 / QuestFlag2). That is why the flags must
    reach the client.
- **Options.** C→S **`0xa1`** (4 bytes: route, NPCTalk column `_1`, the
  option's index among the NPC's rows) and **`0xa4`** (3 bytes: Goodbye, Esc,
  or Continue at the end of a talk), PoE1's `0x82` / `0x85`.
  - BuyItems answers **S→C `0xaf`**, PoE1's `0x8c` buy window, with the NPC's stock
    since wave 39.
  - Any other option sets its start flags (`QuestFlags1`, and the Script's
    `SetQuestFlag(...)`, delays ignored), then plays its talk: `0xa3` with the
    index as mode. `0xa4` then sets the finish flag (`QuestFlag2`; `NEVER_SET`
    is none) and sends `0xa3` 0xff (back to the options); `0xa4` on the option
    list sends `0xa3` with id 0 (end).
  - A Script with `triggerer.FinishNPCChat()` ends the dialogue at once (`0xa3`
    id 0) and sets both flag columns (Una's "Use Ring", the Music options).
  - The server refuses an option the flags exclude. Without the table's row
    it plays the talk anyway.
- **Quest flags.** PoE2 has no message of its own, as PoE1 has none: the set
  goes in a Player component update, **S→C `0x2f9`** component 6
  (`InstanceQuestsPoe2.PlayerQuestFlags`), u16 LE flags bit 1 (`0x0002`), then
  the whole set. Reader `0x141dd0b90` (wave 24's) takes the set into a
  temporary and hands it to the setter `0x141dd2ad0`; bit 3 is the second set
  (`+0x260`), the high byte's bit 0 five raw bytes (`+0x278`).
  - A flag set (`0x141deebf0`, PoE1's `0x141e83340`): u16 LE block count,
    then per block u8 block (row >> 6) and u64 LE bits. A flag is a
    QuestFlags.datc64 row (6252 in 0.5.5e). The creation blob carries the two
    sets after the experience and four scalars (`PlayerObjectPoe2.QuestFlags`);
    the session sends the first again anyway, after the area's objects.
  - Storage: Auth's account store, on the PoE2 character (`Character.QuestFlags`,
    `Waypoints`): control ops `set_quest_flags` / `set_waypoints` (the whole
    list) and both lists in `resolve`. The Gateway saves at each change.
  - Entering an area sets its WorldAreas `FlagOnEntered` flags
    (`Visited-G1_town`, `Visited-G1_2`): Una's "Home" gossip needs
    `Visited-G1_2`.
  - When a flag changes an NPC's states, the object is removed (`0x2fa`) and
    created again (`0x2f7`) with the new states; the NPC whose dialogue is
    open waits for the dialogue's end.
  - `scripts/re/poe2/quests.py` writes `data/poe2/quests.json`: the flag Ids in
    row order, the waypoint areas (below) and each area's entry flags.
- **Waypoints.** The character's activated waypoints are **S→C `0x5a`**
  (class `0x142153b40`, reader `0x142153c00`), PoE1's `0x4c` with the route
  byte: u8 route, u32 BE, 22 raw bytes.
  - The instance dispatcher (`0x1421220f0`, switch base 0xd, byte table
    `0x14212593c`) case `0x142123878` copies the 22 bytes to instance
    `+0x2318`, calls the listeners at `+0xff0` with the u32 and the bitset,
    and compares the current area's bit before and after (`0x141f68b30`):
    turned on by a later `0x5a`, the client plays the waypoint's activation
    (`0x142121fe0`, state 2). Areas of the kinds in mask `0x4109008`
    (`0x141f68d10`) count as always on.
  - Bit order (`0x141f68930`, built once, at most 0xaf = 175 entries): the
    WorldAreas rows (stride 0x2e0) with HasWaypoint (`+0x15`) whose `+0x1b4`
    is 1 (a town), 2 (an area) or 31; column `_45` of the extracted table.
    0.5.5e has 103: G1_town bit 0, G1_2 bit 1, G1_4 bit 2 ...
  - The server activates a town's waypoint on arrival and any waypoint on a
    click or within 25 cells (PoE1's rules), saves the list and sends `0x5a`
    again.
  - A click on the waypoint then sends **S→C `0x98`** kind 0 (PoE1's `0x7b`
    OpenUi with the route byte; reader `0x142155300`), its first u32 the
    waypoint object: the World panel opens.
  - A pin sends **C→S `0x5b`** (10 bytes; sender `0x142110920`, vtable
    `0x1434e6548`, writer `0x141f396f0`, from the pin click `0x140bb4a70`):
    u8 route, u16 BE destination HASH16 (the pin's WorldAreas row `+0x2a`),
    u32 BE (the panel's `+0x340`, the waypoint `0x98` named), u8 Ctrl. PoE1's
    `0x4d`.
  - The server checks the destination's waypoint is activated and not this
    area's, then changes area as for an exit (`0x2f1`, the `0x29` transfer);
    the new connection arrives 8–20 cells from the destination's waypoint
    object (`Poe2Areas.WaypointArrival`; `CameFrom` remembers `ByWaypoint`).
    Ctrl (PoE1's instance chooser) travels too.

**Live test (2026-11-04).** In Clearfell Encampment the 19 objects appeared
with their minimap icons. Una: Introduction, Clearfell and Secrets in the Dark
played; Buy or Sell items opened an empty buy window; Goodbye closed it. The
quest flags went out with `0x2f9` after the objects and after each option; Auth
saved them (6 after the tour); after a relog Una's Introduction had changed
state in her list. The camp's waypoint was lit on arrival, its pin lit on the
World panel; in Clearfell the waypoint lit up on approach (`0x5a` bit 1,
"2 waypoints saved"); the pin click sent `0x5b` both ways (`005B 00 9875
00001006 00` from the camp, `005B 00 3F70 00001007 00` from Clearfell), the
transfer arrived 8 cells from the destination's waypoint. Two fixes came out
of it:
- Clearfell's arrival markers (AreaTransition_Auto) sit in the exit tiles'
  blocked border, 14 cells outside the walkable ground: the player arrived
  "off the map", the server's estimate walked through walls from there (a
  blocked start cell walks freely) and every echo pulled the client back. A
  marker off the walkable ground now gives way to a walkable cell 8–20 cells
  from the exit (`Poe2Areas.Arrival`): the gate now lands on (993, 482).
- The World panel hid the camp's pin, and the map's border, while the
  character lacked `Visited-G1_1`: MapPins reveal a pin when any of its
  `QuestFlags1` is set (the camp's and the border's need The Riverbank
  visited; Clearfell's needs `Visited-G1_town`). Auth enters new characters
  in the camp, so entering an area now also grants the flags the game expects
  there (`quests.json` "granted": the area's WorldAreas `RequiredFlags`,
  `MillerDefeated` in Act 1, and in a town the `FlagOnEntered` of the act's
  first areas, those connecting to the town alone: `Visited-G1_1`).

Ruled out (do not retry):
- `0x87` (reader `0x142154aa0`: u8, u32, u8, a 17-byte block) as the talk
  message: read and ignored with any mode; its 6-byte PoE1 layout stopped the
  client ("Unable to deserialise packet with pid 62466").
- `0xda` as the buy window: the trade close (listener `0x140de08d0`), which
  crashes at `0x140de0a90` on an empty trade list.

Limits:
- The shop's stock and buying came in wave 39; selling, Disenchant and the
  NPCShop data did not. QuestReward options give a single quest item since
  wave 50 (Una's book), otherwise nothing; Music options end the dialogue (their `Script2` interlude is the client's).
- The Script's `ForceInteractWithNPC`, `DirtyTransition` and delays are
  ignored; `DirtyStateMachine` is covered by the state recomputation.
- A click on the stash or the guild stash does nothing (the healing well is usable since the healing well fix, wave 87's
  "The healing well"). RenlyIntro's ControlZone component is not written.
- `TalkReach` 6 is a guess (NPC.ot `object_size` 5 + 1); the approach is a
  straight line and can stop on a wall. The dialogue state is not cleared
  when the player walks away. Every click on the waypoint resends `0x98`.
- Travel is possible between the areas with a capture only (the town and
  Clearfell); the destination's waypoint must have been activated.

## Wave 26 follow-up — the weapon's own attack usable (2026-11-04)

Mace Strike, the Wooden Club's own attack, is offered, binds and hits. Code:
`Poe2StartingSkills.cs` (`WeaponAttackId`, `WeaponSetOneSource`),
`InstanceSkillsPoe2.WeaponRecords`, `InstanceSessionPoe2.EnterWorld`,
`scripts/re/frida/poe2-trace-weapon-check.js`.

- **What was wrong.** Two things: the server did not grant the weapon's attack at
  all since wave 26 (only Default Attack), and once granted the client judged
  it with the wrong hands. Traced live with Frida (the new script hooks the
  per-skill evaluation `0x141e859c0`, the per-hand check `0x141e862c0` and the
  type lookup `0x14268cdb0`): every skill was evaluated with hand types
  **37, 119** whatever the Actor blob held, that is Unarmed (ItemClasses row 36
  + 1) and none (`0x77`).
- **The weapon check**, now mapped:
  - hand types are **ItemClasses row + 1**, `0x77` none (`0x1425afac0` on an
    ItemClasses foreign key; `0x14268cdb0` maps a type to the WieldableClasses
    row of that ItemClasses row);
  - `0x141e859c0(skill, out, types)` → `0x141e85dc0` (the skill's
    ActiveSkillTypes rules, both hands) → `0x141e862c0(type, isMain, stats,
    requirement)` per hand: with a requirement list (the
    ActiveSkillWeaponRequirement's WieldableClasses rows, at the holder's
    `+0x136`) the hand's row must be in it; stats `0x4c09`, `0x26ca`, `0x26cb`,
    `0x52a7`, `0x65a9`, `0x53e7`/`0x53e8`, `0xf80`/`0xf81`, `0x56f8`, `0x1f22`
    bend the rule. The result is two bools (main, off) and a status (0 usable,
    2 not: `+0x18c`, which the skill button greys);
  - **which hands**: the skill's `+0xdc` byte, the skill record's second byte
    (wave 21 called it the stats source): bits 7–6 the weapon set, bits 5–0
    the Actor hand record. Set 1 or 2 reads the Actor's record (`+0x2c8` +
    `0x28` × record: u32 main, u32 off, name); **set 0 reads the Actor's
    defaults `+0x924` / `+0x928`** (37, `0x77`). Our skills had 0, hence the
    unarmed verdict; Default Attack passed anyway because its requirement
    (36, "Any Melee Weapon and Unarmed") accepts the empty off hand.
- **S→C `0x324`** (world group, vtable `0x14350c450`, reader `0x141f6b3a0`;
  the Actor handler `0x1421497c0`, case `0x14214b15e`): the Actor's three
  weapon records again. Object header, u8 (passed to the Actor's vtable
  `+0x3d0`), then 3 × (u8 main type, u8 off type, wstr: u16 BE unit count +
  UTF-16). The server sends it after the skill list with (13, `0x77`) twice
  (the current hands and weapon set I) and an empty set II; the trace then
  showed types 13, 119.
- **The fix**: the weapon's attack is granted as a third skill (`0x104`, the
  item type's GEPL/GESSPL rows, the weapon's values) with source byte `0x40`
  (weapon set I, record 0), and `0x324` follows the skill list.

**Live test (2026-11-04).** Mace Strike lit in the picker, bound to the left
button (`0x5c` skill `0x104`); clicks on Rotting Guards sent `0x1a5` with
`0x104`, the hits landed (`0x1cf`) and a guard died (`0x1d3`, `0x2f9`). Before
the source byte the trace read 37/119 and the button said "[Not enough mana]"
at full mana (a decoy label, as in wave 26).

Limits:
- Weapon set II and the weapon swap: wave 48. Default Attack keeps
  source 0 (it works through the empty off hand).
- The creation blob's first record still sends off hand 0 (the client resets
  it to `0x77`); `0x324` is what the client keeps.
- C→S `0x16` (7 bytes) appears while the skill picker is open; unframed, it
  is dropped.
- Frida cannot attach to a client started from an elevated PowerShell
  ("unable to access process"); start it from a normal one.


## Wave 28 — the passive skill tree (2026-11-04)

The tree screen (P) shows the character's allocated nodes, allocates and refunds
them, and the nodes' stats reach the character sheet. Code:
`InstancePassivesPoe2.cs` (S→C `0x3a`, C→S `0x3c` / `0x3e` / `0x48`),
`InstanceSessionPoe2.Passives.cs`, `Poe2Passives.cs` (the nodes and their
stats), `Poe2CharacterStats.For(row, level, modifiers)`, the Auth op
`set_passives` (`Character.Passives`), `scripts/re/poe2/passives.py`.

- **Data.** `passives.py` writes `data/poe2/passives.json` from
  PassiveSkills.datc64: one entry per row with a PassiveSkillGraphId (8783),
  the id the client allocates and the server lists; its stats as (Stats Id,
  client key = Stats row + 1, StatNValue), SkillPointsGranted and the
  IsKeystone / IsNotable / IsAttribute / IsJewelSocket flags. An attribute node
  ("Attribute", IsAttribute) carries no stat: the client sends the generic
  node chosen (generic_attribute_strength / dexterity / intelligence, rows
  300–302, graph ids `0x66b9` / `0x3a4f` / `0xdebe`) and that node's stat
  counts. The 11 IsMultipleChoice ascendancy nodes and their 36 options are
  not handled.
- **S→C `0x3a`** (reader `0x142152800`, class size `0xb8`; the per-player
  dispatcher case `0x142107efd` hands it to the tree at `0x142108058` →
  `0x141e9b870`): u8 route; u16 BE quest points (`+0xa8` → tree `+0x2c8`,
  added to the level's), u16 BE (`+0xaa` → `+0x2d8`), u16 BE weapon set
  points (`+0xac` → `+0x2cc`, both sets); u8 level (`+0xaf` → `+0x2c4`); u8
  class (`+0xae` → `+0x2b8`); a flag set (u16 BE count of (u8 block, u64);
  sent empty); u8 flags (bit 1: no lists follow); then five lists:
  - `+0x18`, u16 BE n × (u16 BE node, u8 weapon set): the allocated nodes,
    sorted, diffed against the tree's `+0x1a8` (new nodes go through
    `0x141ea0a90(tree, record, set)`, dropped ones through `0x141ea0ee0`);
  - `+0x30` and `+0x48`, u16 BE n × raw u16 (`0x1421749d0`): unused here;
  - `+0x60`, u16 BE n × raw u32 (node | u16 << 16): copied into the tree's
    `+0x208` list (not the choices; sent empty);
  - `+0x78`, **u8** n × raw u32 (node | chosen node << 16, sorted by node):
    the attribute choices; it replaces the tree's `+0x1d8` list, which
    `0x141eb1690` searches by node to find a node's chosen record.
  The points shown are (level − 1) × 1 (`[+0x168]->+0x10`) + `+0x2c8` +
  the nodes' SkillPointsGranted (`+0x2d0`) − the allocated count
  (`0x141ea1580`). Live with `Game_POE2_PASSIVE_POINTS=10` at level 5:
  "Skill Points: 14", "Weapon Set: 40 (40)" with 40 in `+0xac`.
- **The client's checks** (`0x141e9e100` after every tree message →
  `0x141e9d510`, predicate `0x141e9dca0` per allocated node): the node must be
  reachable from the class start in the connectivity bytes built by
  `0x141ebb3a0` (one byte per node, bit = weapon set), an ascendancy node must
  match the class, and an attribute node (record `+0x1b3` non-null) must have
  a chosen record in `+0x1d8` that is one of its options (`0x141eb1120`).
  Otherwise "Removing N invalid/unconnected passive skills" (log hashes
  `f4ab7330` / `f4ab733c`) and the node is undone. A click allocates through
  `0x141e9cc00` with the chosen record ("Successfully allocated passive
  skill", `f4ab5ad5`), so the server is told only on Apply.
- **C→S** (sender `0x1409ac830`): `0x3c` allocate, 9 bytes: u8 route, u16 BE
  node, u8, u16 BE chosen node or 0, u8 (`003C 00 0F60 00 0000 00`, `003C 00
  3455 00 66B9 00`), one per node of the path, sent on Apply; `0x3e` refund,
  6 bytes: u8 route, u16 BE node, u8; `0x3f` refund all, 3 bytes. `0x46` /
  `0x47` / `0x48` and `0x361` / `0x362` are the Atlas and Genesis trees'
  (BUILD-07, below wave 101). The client checks the connection itself; the server checks the
  points, keeps the node with its choice and sends the whole tree again (the
  client undoes a click the tree comes back without). A node the server
  already has costs no point when asked for again (the client re-sends what it
  had dropped).
- **Stats.** `Poe2CharacterStats.For(row, level, modifiers)` folds
  base_strength / dexterity / intelligence, additional_all_attributes,
  base_maximum_life, maximum_life_+%, base_maximum_mana and maximum_mana_+%
  into the sheet (life = (16 + 12 × level + 2 × strength + flats) ×
  (100 + %) / 100, mana likewise with intelligence) and sends every other stat
  summed by key in the player's Stats update (`0x1d3`); the maximums move,
  the pools are not refilled.
- **Saving.** The allocations (node | choice << 16) go to Auth with
  `set_passives` at every change and come back in the ticket; the sheet on
  entering counts them.
- **Gold and the refund.** A refund costs gold: `Data/Balance/GoldRespecPrices.dat`
  (100 rows, level → cost: 15 at level 1, 19, 25, 31, 39 ... 10 129 at 100;
  `passives.py` writes it to `data/poe2/gold-respec-prices.json`). The
  character's gold is **S→C `0x2db`** (reader `0x14086d300`, class `0x20`;
  dispatcher `0x1420ee490`, case `0x1420f14b6`): u8 route, u32 BE amount,
  stored at `+0x39d0` of the player state (`[[state+0x1b0]+0x39d0]`, what the
  script function `GEAL::GetCurrentGoldAmount`, `0x14190a830`, returns; the
  inventory panel shows it). The tree's Apply bar (`0x140a12880`) shows the
  pending refunds' total against it, and the request builder `0x1409ad790` →
  `0x1409e3500(out, state, node, panel, flag)` (u32 cost, u8 affordable)
  queues a refund only while the gold covers it. The Gateway sends `0x2db`
  after the tree on entering (`Game_POE2_GOLD`, the same at each entry, not
  saved) and again after each refund; a refund (`0x3e`) or refund all (`0x3f`)
  costs the level's price per node and is refused whole (tree and gold sent
  back unchanged) when the gold is short.

**Live test (2026-11-04).** Normal nodes allocate, stay allocated after Apply,
are saved and reloaded, and the character sheet moves (Melee Damage, Armour,
Life Regeneration); an Attribute node chosen as Strength gives +5 Strength
and +10 life. Before the lists were told apart: nodes in `+0x30` stayed
unallocated; choices in `+0x60` left every attribute node "invalid" and the
nodes behind it unconnected. The gold shows (500 in the inventory, parsed by
`0x14086d300` per Frida), but **a click on an allocated node still does
nothing**: traced with `scripts/re/frida/poe2-trace-refund.js`, neither the
model's can-unallocate (`0x141eb0cb0(tree, node, budget, flag)`, vtable slot
after `0x141e9cf50` unallocate at `0x1434dcf98`) nor the cost `0x1409e3500`
nor the queue `0x1409b5e50` is called: the screen rejects the click before the
model. Only the Apply bar's refresh `0x140a12880` ran (from `0x140a1b0d0`).
Open: what the screen checks first (a tree mode as PoE1's respec mode at an
NPC, a flag in the `0x3a` flag set, or the `+0xaa` refund points); a node
allocated and undone in the same Apply batch does unallocate client-side
("Successfully unallocated", hash `f4ab5b1d`, no message).

**Quest passive points (follow-up, untested live).** PoE2's quest points are
not a quest's reward but a quest flag's: `Data/Balance/QuestStaticRewards`
(131 rows) gives per QuestFlag, beside its RewardStats, the passive skill
points in column `_1` (the row's `+0x10`) and the weapon set passive skill
points in `_7` (`+0x5c`). Read from the values: the twelve skill book flags
(FinalLetterSkillBookUsed, CrowbellSkillBookUsed, UnaSkillBookUsed ...
InterludeFinalSkillBookUsed, with SacrificialHeartDestroyed and A4Tattoo4Used)
give 2 and 2, which is PoE2's 24 quest points; G5_6_7_FishCaught 1 and 0;
LogbookQuestRune1Used 1 and 1; the test rows SplitPointsTestFlag and
SplitPassiveTestFlagOne only `_7` (30, 6), the "split" (weapon set) points.
`quests.py` writes them to `quests.json` `passiveRewards` (flag Id →
points, weapon set points, the RewardStats as [Stats Id, key = row + 1,
value]; 106 flags, the Split* rows left out). The session (`Poe2Quests`,
`InstanceSessionPoe2.Passives.cs`) sends the flags' points plus
`Game_POE2_PASSIVE_POINTS` in `0x3a` `+0xa8` and their weapon set points
in `+0xac`, counts them and the allocated nodes' SkillPointsGranted in the
points left (the client's sum, `0x141ea1580`), sends `0x3a` again when a
flag with points is set, and folds the flags' stats (base_spirit 30 for a
Spirit Draught, base_maximum_life 20 for ManorGargoyleUsed, resistances) into
the sheet like the passives' (`0x1d3` again when one is set). Every rewarding
flag is set by using an item (the skill books, the draughts): wave 50 makes the
quest items usable (C→S `0x70`) and Una's book obtainable.

Limits:
- The quest flags' points are granted (above); of the items that set them only
  Una's book can be obtained (wave 50); `Game_POE2_PASSIVE_POINTS` still adds to
  every character.
- The refund is implemented server-side but not reachable from the client yet
  (above). The refund points field (`+0xaa`) is sent as 0 and the per-node
  weapon set byte as 0; how the client asks for a node on a weapon set (`0x3c`'s
  u8 at offset 5 is the candidate) is not decoded, so the weapon set points can
  be shown but not spent.
- Jewel sockets, ascendancies, the IsMultipleChoice nodes and PoE2's
  "allocated by a jewel" stats are out.

## Wave 29 — experience and gold saved, gold piles (2026-11-05)

Written without a live test (the client was closed for the night): unit-tested
only, to be checked in game first thing. Code: `Character.Experience` /
`Character.Gold` (`Models.cs`), `AccountService.SetProgress`, the control op
`set_progress` (`InstanceControl.cs`, `InstanceDirectory.cs`),
`InstanceSessionPoe2.Experience.cs` (`ProgressChanged`),
`InstanceSessionPoe2.Loot.cs`, `Poe2Items.RollGold`, `Program.Poe2.cs`.

- **Saving.** The character's total experience and gold go to Auth together
  (`set_progress`, the Gateway's `SavePoe2Progress`) whenever either moves: a
  kill, a gold pile taken, a passive refund. `resolve` returns both; on entering
  the player's experience is the saved total (at least the level's start) and
  its gold the saved amount (`Game_POE2_GOLD` only for a character with none).
  This closes "the experience into a level is not saved" from wave 24.
- **Gold piles.** A kill also rolls a gold pile (`Poe2Items.RollGold`: 50 %,
  3 + 2 × level to 8 + 4 × level coins, our own numbers; wave 67 replaces them), a WorldItem of
  `Metadata/Items/Currency/GoldCoin` (BaseItemTypes row 1943, "Gold", stack
  up to 10 000) dropped where the monster fell, after the currency roll on the
  same generator. A click walks to it as to any item; on arrival the pile
  leaves the ground (`0x2fa`) and its stack goes to the character's gold
  (`0x2db`), not to the inventory. Nothing drops without the item type in
  `data/poe2/item-types.json`.

To check live: the gold pile's look on the ground (the client may draw gold
with its own object type rather than a WorldItem), the pickup (PoE2 picks gold
up by walking over it: the client may send something other than the item
click `0x1a5` / `0x2000c266`), the gold label after the pickup, and the
experience and gold after a relog.

## Wave 30 — skill gems (2026-11-05)

Written without a live test: the data, the server model and the message
layouts come from the tables and the disassembly; the client's reactions are
to be checked in game (list at the end). Code: `Poe2Gems.cs`,
`InstanceGemsPoe2.cs`, `InstanceSessionPoe2.Gems.cs`, `SkillsPoe2.cs`
(additional stat sets), `Poe2Inventory.Take`, `Poe2Items.RollUncutGem`, the
Auth op `set_gems` (`Character.Gems`), `scripts/re/poe2/gems.py`,
`item_types.py` (the gems), `cs_sigs.py`.

- **PoE2's gems.** A skill gem is an item (`Metadata/Items/Gems/SkillGem*`,
  641 bases; .it chain Base, SkillGem, Quality, Sockets for an active gem, Base,
  SkillGem, Quality for a support) that sits in the skill slots inventory
  (Inventories row 62 `SkillSlots1`, type 41, 15 × 1; `DefaultAttackSkills1`
  94 and `AscendancySkills1` 95 beside it) and grants its effect's skill. It is
  made by cutting an **uncut gem**: `SkillGemUncut1`…`20` (BaseItemTypes
  4902+, `UncutGems.datc64` tier = the gem level; Base, Usable, Stack),
  `SupportGemUncut`, `ReservationGemUncut` (spirit). SkillGems: GemType 0
  skill, 1 support (its effect IsSupport), 2 spirit; GemColour 1 red, 2 green,
  3 blue, 4 white; MinLevelReq; the attribute percents; GemEffects (the first
  is the regular gem) → GrantedEffect → ActiveSkill, StatSet and
  AdditionalStatSets. `gems.py` writes `data/poe2/gems.json` (1188 gems, 47
  uncut): per gem level the GEPL row and the GESSPL rows (StatSet first, then
  the additional ones, by (StatSet, GemLevel)). Rolling Slam: base 589, GEPL
  6113, GESSPL 7797 + 7837 (first slam) + 7877 (second slam).
- **The Actor skill record** takes one more stat-set reference per additional
  stat set and one more (empty) stats list each (`GrantedSkillPoe2.
  AdditionalStatSetRows`, wave 21's format); the earlier skills had one set.
- **The gem window** is the client's "SkillCrafter" (strings
  `SkillCrafterWindow`, `GemcuttingNew/…`, `UncutGemCannotBeCraftedError`,
  `Data/Balance/SkillCraftingData.dat`, `UncutGems.dat`). Its confirm
  (`0x140a4ca20`) sends **C→S `0x5f`** (vtable `0x1434e5198`, writer
  `0x141f388f0`: 2 1 4 4 4): u8 route, u32 BE the selected entry's `+0x8c`,
  u32 BE the uncut gem's inventory (`+0x424`, looked up with `0x141cf1b70`),
  u32 BE its item (`+0x428`); with a target it calls `0x142113800` → **`0x60`**
  (writer `0x141f39f80`: 2 1 4 4 4 4 1): inventory, item, target, the entry,
  u8. **Open:** what `+0x8c` is (`Poe2Gems.Resolve` tries the BaseItemTypes
  row, the HASH32, the SkillGems row and the GemEffects row, in that order) and
  the field order on the wire (the builders' store order is assumed).
- **The server** (`CutGem`): the uncut gem leaves its inventory (`0xde`; the
  main inventory or a stash tab: the window sends the inventory of the item it
  was opened on, live 2026-11-30 `005F 00 900D0738 00000800 00000005` from
  stash tab 0, which the server ignored while it took the main inventory only), the
  gem becomes an item of the skill slots (`0xde` to inventory 63; SkillGem
  data as PoE1's: i32 experience, u32 variant, u8 flags, u16 — not verified on
  the PoE2 reader), its skill joins the Actor (**S→C `0x2f9` to component 8,
  the Actor: u8 flags `0x08` then the whole skill list**, the update path of
  `0x142149510`, wave 21; not seen live) and the picker (`0x66` in full: a
  merge cannot add an entry, see "The skill picker's list" above). Skill
  ids: `0x112` + slot. The gems are saved (`set_gems`, row | level << 16 |
  slot << 24) and come back as skills on entering. Supports and spirit gems
  are refused (no socket model yet). **A new character starts with its class's
  gem socketed**: Characters `StartSkillGem` (Rolling Slam for the Warrior
  `StrFourb`, Spark `IntFourb`, Lightning Arrow `DexFour`, Whirling Slash
  `DexFourb`, Unearth `IntFour`, Fragmentation Rounds `StrDexFourb`, Falling
  Thunder `DexIntFourb`, Volcano `StrIntFourb`; the four `Four` Str classes
  have unused ones), `gems.json`'s "starting"; a saved character without
  gems gets it too, and it is saved. Kills drop uncut gems (4 %, the highest
  tier the level reaches; wave 67: by the tiers' DropLevel); `startingUncutGem` is a test knob only.
- **`scripts/re/poe2/cs_sigs.py`**: the catalogue of every C→S message
  builder (callers of the send helper `0x14211fa00`, 514 sites): id, vtable,
  builder, the writer slot (the one that starts with `movzx ecx, word ptr
  [rcx+8]; call htons`) and its writes. That is how `0x5f` / `0x60` were
  found; the catalogue (`cs.txt`) is the map for the inventory, flask and item
  messages.

To check live: the gem window opens on the uncut gem and lists gems; what
`0x5f` carries (the Gateway logs the chunk with `Game_POE2_TRACE=1`); whether
the client accepts the skill gem item in inventory 63 and the Actor update
(the picker should offer Rolling Slam); the uncut gem item in the inventory;
the uncut drops on the ground.

## Wave 31 — inventory moves and the saved inventory (2026-11-05)

Written without a live test. Code: `InstanceItemsPoe2.cs`,
`InstanceSessionPoe2.Items.cs`, `Poe2Inventory` (`Find`, `Remove`, `Restore`,
`Place`), `SavedItem` (`Models.cs`), the Auth op `set_items`.

- **The messages** come from the C→S catalogue (`cs_sigs.py`), by the shape of
  PoE1's `0x28` / `0x2a` plus the route byte:
  - **C→S `0x39`, pick up** (19 − 1 = 18 bytes; built by `0x142113b90` from the
    inventory panel's click record `{u32 inventory, u32 item, u32, u16}`,
    writer `0x141f36d30`): u8 route, u32 BE inventory id (the panel's
    `+0x6f0`), u32 BE item id, u32 BE, u8 `0xff`, u8, u8;
  - **C→S `0x38`, place** (19 bytes; `0x142113c90(session, inventory, x, y,
    u16)`, writer `0x141f36fc0`, from `0x14047d990` with the panel's
    `+0x6f0`): u8 route, u32 BE inventory id, u32 BE x, u32 BE y, u8 (1 with
    Shift: one of the held stack, as PoE1's `+0x1d`), u8 `0xff`, u8, u8.
  The byte order inside each is the builders' store order, not seen on the
  wire; the ids are confirmed by their callers (the inventory panel
  `0x14047d5f0` / `0x14047d990`, the gem panel `0x140aa14a3` "SkillGem",
  `0x140a87400`).
- **The server** keeps the cursor as PoE2's `Cursor1` inventory (row 12, id
  13): a pick-up removes the item from its inventory (`0xde`) and adds it to
  the cursor (`0xde`); a placement puts the held item at the cell (free cell;
  a stack of its type grows, the rest stays held; another item is swapped
  onto the cursor; two items under it or a cell off the grid refuse), with
  Shift one of the stack. The main inventory (id 1), the cursor and (wave 39)
  the equipment are moved; the flasks and the skill slots refuse for now.
- **Saving.** The main inventory and the cursor go to Auth after each change
  (`set_items`, `SavedItem`: inventory, cell, type HASH32, stack) and come
  back on entering (`0xde` after the starting weapon; what was held returns
  to the inventory where it fits; unknown types are dropped). Since wave 39 the
  item level, rarity, level requirement and explicit mods are kept too. This closes "the inventory is not
  saved" from wave 25.

To check live: the two ids and their field order (the Gateway's trace shows
the chunks; a wrong order shows as a refused move), a swap, a stack merge,
Shift-click, and the inventory after a relog. The gem panel's `0x39`
(`0x140aa14a3`) on a socketed gem is not answered: the skill list cannot
remove a skill.

## Wave 32 — flasks (2026-11-05)

Written without a live test. Code: `InstanceFlasksPoe2.cs`,
`InstanceSessionPoe2.Flasks.cs`, `Poe2Items.FlaskValues` / `CreateFlask`,
`Poe2Inventory.Replace`, `item_types.py` (the flasks).

- **The data.** `Flasks.datc64` (31 rows: Type 1 life / 2 mana, LifePerUse,
  ManaPerUse, RecoveryTime in tenths of a second) and `ComponentCharges.datc64`
  (MaxCharges, PerCharge, by base item): Lesser Life Flask
  (`Metadata/Items/Flasks/FourFlaskLife1`, BaseItemTypes 2623) recovers 50
  life over 3 s, 60 charges, 10 a use; Lesser Mana Flask (`FourFlaskMana1`,
  2632) 50 mana over 2 s. The .it chain is Base, Quality, LocalStats,
  Charges, Mods, Usable, Flask (1 × 2); `item_types.py` writes them with a
  `flask` object. The flask bar is Inventories row 11 `Flask1` (type 10, 5 ×
  2), id 12.
- **C→S `0x70`, use a flask** (11 bytes; the flask bar `0x14047775d` →
  `0x142110150(session, inventory, item)`, writer `0x141f38ae0` "2 1 4 4"):
  u8 route, u32 BE the bar's inventory id (`+0x6f0`), u32 BE the flask's item
  id (the builder looks the item up by id in the inventory, `0x141cf1b70`).
  PoE1's `0x70` named a slot in 6 bytes.
- **The server** gives a new character the two flasks full (0xde on
  entering, after the inventory), spends a use's charges (the flask sent
  again, 0xde) and recovers the amount over the flask's time in the ticks
  (0x1cf life, or the mana pool, 4 then, 1 in the code now: wave 82; the server now keeps a mana value, which
  nothing spends yet); a flask without the charges does nothing. Every kill
  gives each flask 1 charge (ours; PoE2's number is a flask stat) and
  resurrecting refills them. The flasks are saved with the inventory (their
  cell and type; they come back full).

To check live: the id and its two fields; whether the client expects the
Charges component as PoE1's signed compact (the item would not parse
otherwise) and shows the recovery; the flask bar's slots (PoE2 shows two).

## Wave 33 — equipment drops (2026-11-05)

Written without a live test. Code: `Poe2Items.RollGear` / `IsGearBase` /
`ArmourValues`, `InstanceSessionPoe2.Loot.cs`, `item_types.py` (the
equipment).

- **The bases.** `item_types.py` now covers `Metadata/Items/Weapons/`,
  `Armours/`, `Rings/`, `Amulets/`, `Belts/` and `Quivers/` (3612 item types
  in all) with every weapon's WeaponTypes values and WieldableClasses row and
  every armour's ArmourTypes values (`armour`, `evasion`, `energyShield`), the
  item class and its name. PoE2's own bases are the "Four…" files
  (FourOneHandMace1 Wooden Club, FourBodyStr1 Rusted Cuirass, FourBow1 Crude
  Bow ...); the others under the same folders are PoE1's, dev items
  (Keyblade) or skill-made ones (Energy Blade), so `IsGearBase` keeps the
  "Four" ones.
- **The drop** is ours, not PoE2's (wave 67 replaces it): 12 % per kill, one base among those whose
  DropLevel the monster's level reaches, each as likely, normal rarity, item
  level the monster's, level requirement the base's. It goes out as the
  currency does (a WorldItem, the item data from the base's .it chain: Base,
  Mods, Weapon or Armour, Sockets ...; the Armour component's u8 roll is 0),
  is picked up into the inventory at its grid size, moved and saved like the
  rest.
- **Not done:** mods (magic and rare items): `dat.py` could not read PoE2's
  `Mods.datc64` with the schema it has (rows are 693 bytes, the schema 661:
  every "StatNValue" column is a min/max pair), so every drop is white. Wave 39
  reads the table and makes magic items with currency; drops stay white; **equipping** (a move into Weapon1, Body
  Armour ...) is refused by wave 31's rule: it needs the model's Inventories
  component update, the weapon records (`0x324`) and the attack's values
  again, which are the next step; attribute requirements are not checked.

To check live: a dropped armour's look on the ground and in the inventory
(the Armour component), a weapon's tooltip values, the inventory after a
relog with gear in it.

## Wave 30 follow-up — the gem window live, attacks at the ground (2026-11-05)

**Attribute requirements** (found 2026-11-29): the client's checker `0x141e0b1f0` tests a gem's or item's strength,
dexterity and intelligence against the virtual stats `0x3876`–`0x3878` (`virtual_*_for_requirements`) and, for gems
and the tooltip's red number, `0x4d41`–`0x4d43` (`virtual_*_for_gem_requirements`), not against `0x233`/`0x239`/`0x236`;
the "Current Intelligence" in its warning is the Player's cached `0x236` (`0x141ddfb10`). The client does not compute
them: the server sends them with the attributes (`Poe2CharacterStats.Sheet.Stats`), equal to them without omniscience.

Live test of wave 30 with `Game_POE2_UNCUT_GEM=1` (an Uncut Skill Gem
(Level 1) in the inventory). Code: `InstanceItems.cs` (the SkillGem data),
`InstanceGemsPoe2.ActorSkills` / `Hand` / `HandOf`, `Poe2Items.Load`,
`InstanceSessionPoe2.Slams.cs`, `InstanceSkillsPoe2.ReadAim`,
`Poe2Gems.Combat`, `gems.py` (the combat values).

- **The cut request** came as `005F 00 3AA94A61 00000001 00000001`: the key
  is the chosen gem's item **HASH32** (Rolling Slam's), then the main
  inventory and the uncut gem's item id, in the builder's store order.
  `Poe2Gems.Resolve` finds it by hash.
- **Three crashes, three fixes:**
  - "An unexpected disconnection occurred" on entering: `item-types.json`
    repeats some ids (BaseItemTypes has duplicate Ids), so its dictionary
    threw; `Poe2Items.Load` keeps the first of each id.
  - "Buffer underflow" when cutting, with the Actor update first sent as the
    whole create list: an update's skill change (`0x14218b780`, flags bit 3)
    is u8 added, u8 removed, the added records, the removed u32 ids, then
    u8 n × (u32, u32, u32) and u8 c × u8, both sent empty.
  - "Buffer underflow" again, and on entering with a socketed gem: PoE2's
    **SkillGem** item component (reader `0x1421e7240`, vtable `0x1435157d8`)
    is 16 bytes, i32 experience, u32 (`+0x34`), u32 (`+0x30`), u8 flags
    (`+0x10`), u8 (`+0x38`), u16 (a support index, `0x1421e8490`); we sent
    PoE1's 11. Found by listing the item component readers by their read
    pattern.
- **Greyed "[Not enough mana]" at full mana** once cut: the decoy label of
  wave 26. The gem's skill had source byte 0, so the client judged Rolling
  Slam (a mace skill) with the Actor's default hands, unarmed. A gem's skill
  now takes the starting skills' hand: the main hand's stats and source
  `0x40` (weapon set I) with a weapon, 0 unarmed. Rolling Slam then lit up
  and played (the roll and both slams) on use.
- **Attacks at the ground.** Rolling Slam is used at the ground: `0x1a5`
  without a target, the aim relative to the player (here (28, 48)). The
  server echoed `0x1c8` but hit nothing, so the slams were harmless. Now a
  ground attack queues its hits (`InstanceSessionPoe2.Slams.cs`):
  - the data (`gems.py`, a fourth element per level in `gems.json`): the
    main stat set's `total_attack_time_+_ms` (Rolling Slam 1000) and
    `attack_maximum_action_distance_+` (20), and the hits: the main set's,
    or the additional sets' when the main one has `base_deal_no_damage`
    (Rolling Slam: First Slam, GESSPL BaseMultiplier −2500 = 75 %,
    `active_skill_base_area_of_effect_radius` 14; Second Slam, 5000 = 150 %,
    `active_skill_base_secondary_area_of_effect_radius` 18);
  - ours: hit k of n lands at (k + 1)/(n + 1) of the attack time; the first
    centre is the weapon's reach towards the aim, the later ones the reach
    plus the action distance plus 3 cells of roll, where the player ends;
    radii are game units / (250 / 23) per cell plus 2 cells of slack; each
    monster inside takes the attack's roll times the multiplier.
  - A basic attack at the ground (Default Attack, Mace Strike) hits once in
    front of the player the same way.
- **C→S `0x1a8`** (15 bytes: u8 route, i32 BE x, i32 BE y, u32 BE skill id)
  comes every ~70 ms while the button of an action is held: the client's
  re-aim, relative to the player. Framed now; the server keeps the use's
  aim (during a roll the relative values shrink as the player moves, which
  the server does not model).

Not done: the hits are not tested live yet; a ground attack's hits are not
cancelled by a move or a dodge; the skill's own damage stats (added damage,
"more" multipliers other than BaseMultiplier) are not read; a gem used on a
target object still hits that one only, at the weapon's damage.

## Wave 34 — the 0.5.5f client's key layout (2026-11-10)

Steam replaced 0.5.5e by **0.5.5f** on 2026-11-06 (Steam build id 26476662,
exe SHA-256 `7e0d36655e6e788202d2d588429c45064bbf87caec95938ebb19a317947c834e`,
78 440 792 bytes). The 0.5.5e patched exe no longer starts on the updated
data (its `ItemVisualIdentity` rows do not parse), and `GameServer.Auth patch`
refused the new exe ("no known key layout").

- **The handshake is unchanged.** The login connect function (0.5.5e
  `0x1420e7410`, 0.5.5f `0x1420f62e0`) makes the same calls in the same
  order. The DSA domain (p, q, g), the static group and the client's static
  private are the same values in both builds, so a `data/login-keys.json`
  generated from 0.5.5e stays valid: only `patch` has to be run again.
- **Only the order of the blobs moved** (offsets from the SPKI):

  | Blob | 0.5.5e | 0.5.5f |
  |---|---|---|
  | Server static public | −0x180 | −0x300 |
  | Client static private (268-bit exponent) | +0x350 | −0x180 |

  What follows the SPKI in 0.5.5f is unrelated data.
- **`ClientLayout.Poe2_055f`** maps it; `ClientLayout.Poe2` is now
  `Poe2_055e`. Detection (`ClientLayout.Fits`) had to get stricter, because
  the static group's subgroup is half of all values (p = 2q + 1): the server
  static public must also be full-size, and a PoE2 client static private at
  most 268 bits. Without that the 0.5.5f layout fits the 0.5.5e image too
  (it has another subgroup element at −0x300), and a short exponent passes
  for a public value one time in two.
- `patch` on 0.5.5f changes 636 bytes, as before: the server static public
  and the DSA `y`.

Not done: nothing else is checked against 0.5.5f. Every address in this file
and in `scripts/re/poe2/`, `scripts/walkmaps/` and `scripts/re/frida/` is a
0.5.5e address; the message ids and layouts are not compared between the two
builds; the `.datc64` readers are not rerun on the new data; the patched
0.5.5f exe has not been started. `scripts/re/poe2_login_keys.py` still
checks the 0.5.5e offsets.

## Wave 35 — 0.5.5f live: the login's `0x14`, the data, where it stops (2026-11-10)

First runs of the patched 0.5.5f client against Auth and the Gateway, and
the generators rerun on the 0.5.5f bundles. No address of the 0.5.5f exe was
looked up: everything here comes from the client's behaviour and its log.

**Unchanged from 0.5.5e, seen live:**
- the handshake with our keys, and login `0x05`, `0x04`, `0x1b`, `0x18`,
  `0x15`, `0x10` / `0x11`, `0x0e` (the three characters are listed, Play is
  sent);
- the instance opening `0x0F` / `0x0E` (29 bytes, flag 4), the `0x11` answer
  and the keying, the area message `0x1e` (the client logs `Generating level
  15 area "G1_town" with seed 1`, tile hash `0x3533f5d5`), C→S `0x9a`, S→C
  `0x24`.

**Login S→C `0x14` gained a field.** With PoE1's layout the client stayed on
"Contacting Server..." and logged nothing. Found by sending filler after the
message, each 4-byte group carrying its own number:
- 48 more bytes changed nothing; with 70 000 the client logged `Got Instance
  Details`, connected to `127.0.0.1:6112` (host and port were right) and
  sent an opening whose ticket came from the filler;
- the next message id it then read was 679, the low half of group 679: it
  had taken 2718 filler bytes. That run's ticket was `0x0a9cac70`, and
  `0x0a9c` = 2716: a u16 length read where the ticket starts, 2716 bytes of
  field (the 75 bytes left of our message and 2641 of filler), then the
  ticket, the key, Data8 and the last byte (77 bytes): 2641 + 77 = 2718.

So 0.5.5f reads: str host, u16 port, u32, u16 area hash, **u16 length +
bytes**, u32 ticket, bytes[64], bytes[8], u8 (`InstanceInfoPoe2`,
`LoginDialect.Poe2`'s `0x14`). What the field holds is not known. Sent
empty, the client accepts it: `Got Instance Details`, and the opening
echoes our ticket and address (the Gateway's opening line logs them now).
The instance's own `0x29` (ConnectInstance, a change of area) may have
gained the same field: not checked.

**Where it stops: the first S→C `0x2f7`.** On the loading screen the client
shows "Unable to deserialise packet with pid 4096. Last PID was 759". 759 is
`0x2f7`, and 4096 (`0x1000`) is the low half of the player's object id,
which follows the id in our create-object message: the client read `0x2f7`
as a message with a 2-byte body. Id `0x2f7` is no longer the create-object
message, so instance message ids moved in 0.5.5f (`0x1e` and `0x24` did
not). Which ids moved, and by how much, needs 0.5.5f's message tables (the
factories of waves 9 and 11); not done. Until then the Gateway cannot take a
0.5.5f client past the loading screen.

**Data.** `scripts/re/poe2/table_changes.py` (new) compares the tables of
the old cache with the new bundles. 0.5.5e → 0.5.5f, for the 50 tables the
generators read:
- 27 are identical;
- one row size changed: ItemVisualIdentity, 968 → 992. The 24 bytes are at
  the end of the row: the schema's 90 columns decode the same values
  (HASH16 still at +40);
- rows added, and where (row numbers go on the wire): Stats +18 from row
  27279; QuestFlags +395, appended; WorldAreas +6 (hideouts at rows 51 and
  89–91, two appended; the HASH16s and the 103 waypoint areas are
  unchanged); ActiveSkills +1 at 1103; GrantedEffects +1 at 8229;
  GrantedEffectsPerLevel from 33697; GrantedEffectStatSetsPerLevel from
  40876; ActionTypes +1 at 912; NPCs +2 from 976. The rows the code
  hard-codes (Punch 40 / 40, the dodge roll 899 / 905, player_melee 0, the
  stat keys) are all below the first differences.

  The generators run unchanged. Regenerated: `gems.json` (19 gems' effect
  rows and 836 level rows renumbered), `item-types.json` (26 currency stack
  sizes 10 → 20), `quests.json` (6647 flags, 4 hideout areas). The other six
  files come out identical.

**Live-test notes.** Steam must be running and signed in before the client
starts, or it logs "Unable to init Steam API" and quits. A wrong message
does not always make the client complain: on a length it cannot satisfy it
waits, silently.

## Wave 36 — 0.5.5f in game: the instance ids and `0x29` (2026-11-10)

The 0.5.5f client is in game again: the camp and its NPCs, the walk, a
dialogue, skills, the change of area to Clearfell and a fight there, 75 s
without an error on the last run. Like wave 35, all of it comes from what
the client does and says; no address of the 0.5.5f exe was looked up.

**Message ids: everything from `0x2f1` up is 3 higher**
(`Poe2WireIds.Client055f`).
- The player's create-object message followed by filler, under one
  candidate id per run: under `0x2fa` the client read all of it and then
  complained about the filler's first two bytes ("pid 32897. Last PID was
  762"). So `0x2f7` → `0x2fa`.
- With only the ids from `0x2f7` up moved, the client took our frame end
  `0x2f4` for a change of area ("Instance sent change area notification that
  does not exist"): `0x2f1` → `0x2f4`, so the frames moved too (`0x2f4` /
  `0x2f5` → `0x2f7` / `0x2f8`).
- What the client sends confirms both ends: on entering, `0x62`, `0x9a`,
  `0xbc`, `0x13d`, `0x14c`, `0x17a` and `0x2e8` under their 0.5.5e ids, and
  0.5.5e's `0x357` as `0x35a`; on leaving, `0x355` as `0x358`.
- So three ids were inserted between `0x2e8` and `0x2f1`. Where exactly is
  not known: the code uses no id of `0x2e9`–`0x2f0`.
- Wave 35's reading of the first error was wrong in one point: `0x2f7` is
  not a message with a 2-byte body, it is the frame end (no body), and the
  client's reader passed over the two zero bytes that followed before it
  named `0x1000`.

The code keeps 0.5.5e's ids, the ones in this file. `Poe2WireIds` holds the
client build's shifts and is applied where bytes leave and arrive (the
Gateway's `Send`, `InstanceSessionPoe2.Split`). `Game_POE2_ID_SHIFTS`
overrides the table (`2f1:3`: hex first id, shift; `0:0` for none).

**S→C `0x29` (connect to instance) changed like the login's `0x14`.** With
0.5.5e's layout the client answered "Server sent area hash for area that
doesn't exist". Three runs, each with other bytes after the IPv4 address:
- the area hash repeated: no error, but the client waited (a length read
  from the pattern);
- area, `0000`, ticket, key: a new connection with our ticket, then garbage
  after its `0x11` (the key was read 2 bytes further);
- area, `0000`, ticket, `0000`, key: Clearfell.

So 0.5.5f reads: u8 route, str host, u16 port, u32 IPv4, u16 area hash,
**u16 length + bytes**, u32 ticket, u8, u8, bytes[64], bytes[8], u8. The
u32 that preceded the area in 0.5.5e is gone.

**The method, for the next update.**
- The client names what it could not read in a message box (window class
  `#32770`, title "Exception"): "Unable to deserialise packet with pid X.
  Last PID was Y". Send the message under test, then bytes that name their
  own offset (byte i = 0x80 + i): X says where the client stopped.
- A client that waits instead (no box, it quits about 26 s later) has read a
  length it cannot satisfy.
- The ids the client itself sends on entering are a free check of the table.
- The client logs in and presses Play by itself only when it has the
  foreground; a click posted to its window does it otherwise.

**Live-test notes.**
- "Character invalid" on entering is the passive tree: the client logs "18
  character passive skills allocated but only allowed 0". A character with
  allocated passives needs `Game_POE2_PASSIVE_POINTS` again.
- C→S seen and not framed: `0x2e8` and `0x14c` on entering (as in 0.5.5e),
  `0x2a` (14 bytes, several in a row), and an 868-byte chunk that starts
  with wire id `0x362` when leaving the camp.

Not checked on 0.5.5f: the waypoint travel, death and resurrect, the gem
window, flasks, inventory moves, the passive tree's own messages, pickups
(an object was removed, `0x2fa`, without an error). They use ids below
`0x2e9` or moved with the rest; none raised an error in these runs.

## Wave 37 — the 2026-11-13 client: layout detection and the build fingerprint (2026-11-13)

Steam pushed two more clients after 0.5.5f. On 2026-11-13 the installed
`PathOfExileSteam.exe` was 78,441,304 bytes (sha256 `2a410fbd…`, the 0.5.5e key
order) and then, after a second update that afternoon, 78,442,328 bytes
(sha256 `37f3268e…`, the **0.5.5f** key order; Steam build id 26579160 →
26650308). Neither is 0.5.5f's recorded image (78,440,792 bytes,
`7e0d3665…`), so this project has no name for them yet; the fingerprint says
"unrecognised build" and the layout is left to the heuristics.

**The bug.** `ClientLayout.Known` was tried in the order [PoE1 3.29.3b, PoE2
0.5.5e, PoE2 0.5.5f] and the first fit won. The PoE1 layout constrains nothing
but the subgroup of the value at `+0x4d0` and the non-zeroness of the one at
`+0x350`; a 0.5.5f-shaped image satisfies both, because `+0x350` holds a
full-size value (3071 bits) and `+0x4d0` a valid subgroup element. The 0.5.5e
image escaped only by luck: its `+0x4d0` blob was 3008 bits, exactly the
"full size" cutoff. So on the updated client `patch` reported
"PoE1 3.29.3b", wrote the new server static public into the decoy slot at
`+0x4d0` (383 bytes changed there instead of at `-0x300`) and produced a
client that cannot complete the handshake — with exit code 0 and no warning.

**The fix.**
- `ClientLayout.Known` is ordered **most specific first** (0.5.5f, 0.5.5e,
  PoE1): a layout that pins the size of the client static private must beat
  one that does not.
- `ClientImage.DetectAll` returns every layout that fits; `probe` prints the
  tie and names the one it used.
- `--layout "<name>"` forces one; spaces and dots are optional (`poe2055f`).
- `ClientImage.Fingerprint` prints size + sha256 and names the build when it
  is known, else says "unrecognised build (layout detected by heuristic)".
- `patch` calls `VerifyPatched` before writing: the patched bytes must
  re-detect the same layout and carry both new values, so a wrong-offset
  patch fails loudly instead of shipping.
- `tests/GameServer.Core.Tests/ClientLayoutDetectionTests.cs` pins all of it,
  including the tie itself (both layouts fit, the specific one wins) and that
  the PoE1 decoy blobs are left untouched.

**Verified on the 2026-11-13 image:** `probe` → "2 layouts fit these bytes
(PoE2 0.5.5f, PoE1 3.29.3b) — taking the most specific, PoE2 0.5.5f";
`keygen` reads the client static private at `-0x180`; `patch` changes 638
bytes, all inside the verify key and the `-0x300` server static public, and
verifies.

**Not done.** Nothing else is checked against this build. Every message id,
layout and address in this file is 0.5.5e's (0.5.5f moved the world group by 3,
wave 36); the wire-id shifts for the 2026-11-13 client are **not** derived —
`Game_POE2_ID_SHIFTS` overrides the table when they are. The data generators
have not been rerun on its bundles, and the patched exe has not been started.

## A later client — Steam build 26744644 (2026-11-29)

Steam build 26744644, 78,442,840 bytes, sha256 `dfc10ef7…`. Its key order
is **0.5.5e's** again (the only layout that fits): the login connect function `0x1420f68b0` references SPKI+0,
SPKI−0x180 and SPKI+0x350. `keygen` and `patch` work (638 bytes changed, verified).

Seen live with the default wire ids (`Poe2WireIds.Client055f`): Steam login, character list, Play, the camp, menus
loading, and WASD walking (18 `0x63`, 18 `0x64`).

**Movement mode.** The client must be set to WASD (config `[UI] use_wasd_to_move`). In click-to-move mode, which
was on here, a ground click is `0x1a5` with skill `0x20002909` (Move) and the release is `0x1ad` (8 bytes: u8 route,
u32 skill id, u8); the server answers neither, so the player does not move.

**Data on this build.** The table generators run unchanged (`experience_levels`, `passives`, `quests`, `gems`,
`item_types`, `server_objects`). `poe2-walkmap.js` has this build's four sites and provider vtable, and captured
the camp (759 × 690, 81 objects). Seen live: walls, the camp's NPCs and dialogue, quest flags saved, the starting
weapon equipped. Walking through the camp gate to Clearfell works (`0x2f1`, `0x29`); its capture gave 1656 × 1656,
19 objects, and the generators give 2 monster varieties and 21 server object types from both areas. In Clearfell the
monsters chase (gliding, no walk animation), hit and kill the player; once an attack is bound on the skill bar a
kill works and gives experience. A Witch's wand has no basic attack here (no `WeaponTypes` row), so the bar offers
Punch. Drops land, and a gold pile and a scroll were picked up into the inventory.

`networking_type=predictive` in the config does not change the walk: all 152 `0x63` of that run still had x, y = 0, 0,
so the client stayed in lockstep and the server's estimate still places the player.

**Smooth movement (pull-backs and hitching), confirmed live.** Three causes.

*Pull-back at walls and objects, fixed by an optional client patch.* In lockstep the echo `0x64` puts the client on
the server's cell, and the server only estimated it: the client steers round obstacles, the estimate did not (7 to
13 % of held walks ended 5 or more cells apart, at worst 32). A steering rule fitted to one recording did not help on
the next, so it is not in the code. Instead `scripts/re/poe2/patch_position.py` removes the sender's lockstep test
(the network mode is at `+0x669` on this build; `0x142122ff7`, `74 1e` → `90 90`), so `0x63` carries the client's
cell, which the Gateway already takes. Live: 38 of 38 moves carried a cell and were echoed unchanged, no jump of 3 or
more cells, and walls just stop the player. `scripts/re/poe2/track_player.py` records the client's cell without its
addresses (it finds the player in memory by the spawn cell, from outside the process); it loses the player at a change
of area.

*Uneven frames, fixed in the Gateway.* With Windows' 15.6 ms timer the 33 ms frames came 31 or 46 ms apart (13 % about
46). The Gateway now asks for 1 ms (`timeBeginPeriod`), and they come 32 to 34 ms apart.

*Small pull back at turns, fixed by the same patch script.* The world handler's `0x64` case puts a lockstep client on
the echoed cell whenever it differs (8 backward steps of 0.7 to 1.4 cells in 37 s of walking). Its test for mode 1
(`0x142159271`, `0f 85 …` → NOPs) is removed, so under 46 cells (`0x844` squared) the client keeps its place and only
bends its direction: no backward step in 36 s. The recorder sees whole cells, so on a diagonal about every seventh
frame shows no change: those 63 to 73 ms gaps are not pauses.

**Skill gem crash, fixed (live).** The Actor skill record of an effect with a GrantedEffects MinionType (Unearth, the
Witch's starting gem; 51 skill gems) carries the minion list, and the client stopped on "Buffer Underflow" without it.
`gems.py` now writes `effect.minion` into `gems.json` (rerun it) and the record sends an empty list. With that, the
saved gem entered and Unearth played and used mana.

**The camp's gates.** Its three gates to Clearfell are all real openings of the walk map, but none is drawn, so the
north and south ones looked like walking through a wall. Only the east one is an exit (`Poe2Areas.MainExit`); seen live.

**Skill bar.** Saved on the character (`set_skill_slots`) and restored on entering, as each change of area is a new
session.

**Monster animations (live).**
- *Walking.* Monsters chase with direction moves (S→C `0x64`, as the player walks) instead of MoveTo (`0x1e0`), which
  only glides them: the client walks them with their walk animation and their own collision. (The 0x1c8 Move of wave
  23 named skill `0x2909`; this build's ids for the type's actions are `0x2000xxxx`, Move `0x20002909`.)
- *Attacking.* The 0x1c8 case of the Actor handler (`0x142159130`, case at `0x14215949a`) finds the skill by id and
  asks `0x141e97870` to build the action, which refuses an unusable skill (status `+0x18c`, hand flags `+0x188` /
  `+0x190`). A monster's hand records stayed the blob's empty ones, so its attack failed the weapon check and no
  swing ever played; a Frida trace of that case showed "skill found, no action made" for the monsters and "action
  made" for the player. The Gateway now sends `0x324` with an unarmed main hand (type 37, ItemClasses "Unarmed") after
  each monster, and the attack's final numbers (the main hand stats) in its skill and Stats.
- *Hit timing.* PoE2 rigs carry no "contact" event; the swing is the `.ao`'s MeleeTrailEventType (time, end_time).
  `monster_varieties.py` writes `contactMs`, the middle of the Melee clips' trails (`.act` Melee pool) averaged:
  Rotting Guard 604 ms (axe), 538 ms (unarmed), of a 2.5 s attack. The hit lands then, not at half the attack time
  (1.25 s, about 0.65 s late live). Rerun `monster_varieties.py`. Superseded by the animation clock ("Hit timing from
  animation data"): the hit is the clip's contact event or its damage pattern's sweep, not the trail's middle; the
  averaged `contactMs` remains only for the clock's gaps.
- *Test aid.* `Game_POE2_ARRIVE=G1_2:1138,1306` puts every entry into that area at that cell (here 20 cells from the
  Rotting Guards). A stat for movement speed (`base_movement_velocity_+%`, key `0xad`, +100) did not change the
  client's 36 cells/s.

**Movement speed.** The client walks at `movement_velocity_+permyriad` (key `0xec`, a virtual stat: the final
increase in 1/100 %); its speed functions (`0x141dda6c0` and five more) read it with `virtual_action_speed_+%` and
`movement_velocity_cap`. `base_movement_velocity_+%` alone left it at 36 cells/s. `Poe2CharacterStats` folds
`base_movement_velocity_+%` (passives) into `0xec`, and the server's walk estimate goes as much faster. Live, +100 %:
73 cells/s. `Game_POE2_MOVE_SPEED` (percent) adds it as a test aid.

**Weapon skills (the wand).** `ItemInherentSkills` gives a weapon its own skill (SkillGems row → GemEffects →
GrantedEffects): the Witch's Withered Wand grants Chaos Bolt (`WeaponGrantedChaosboltPlayer`, 5–9 chaos at level 1,
750 ms cast). `item_types.py` writes `grants` (253 item types); the server grants the skill of weapon set I and hits
with it as a projectile: on the targeted monster, or the first one within 2.5 cells of its line (60 cells, 80 cells/s:
ours). The caster does not walk. Live: it hits and kills.

**Monsters and the player in combat (live).** The server's monsters went straight at the player through walls while
the client walked them round, so they drifted apart (79 cells, a Rotting Guard stuck on a wall that could not be hit),
and a 0x1c8 put the actor on the server's cell. Now:
- monsters route on the walk map (`GridPath`: A* away from walls, the farthest clear point of the route, planned again
  every 0.25 s); live the server's monster cells stayed within 7 cells (median) of the client's;
- `patch_position.py` also takes out the lockstep branch of `0x141e50048`, which put an actor starting an action on
  its start cell: now only from 46 cells away, as outside lockstep;
- a melee reach (Punch 8) is in world units, not cells: the server walks the player up to the target's body;
- a basic attack at the ground out of reach: the client walks there first, and the server follows (re-aims steer it).

**Monster positions (static RE and unit tests; not yet measured live).** A Chaos Bolt passed visibly through a monster
the server's estimate had elsewhere. How the client walks a monster told a direction:
- *No path of its own.* A `0x64` is a direction, not a destination: the client walks the object straight along it at
  its own speed, with its collision, until the next `0x64` or a stop. Only the server's legs route round walls.
- *Correction without a snap.* The world handler's `0x64` case (`0x142159220`…`0x1421593c8`) leaves a stop (0, 0)
  alone. With a direction, when the sent cell is not the object's: in mode 1 (what `patch_position.py` gives every
  object, its NOP at `0x142159271`) and under 46 cells (`0x844` squared), it keeps the object where it is and aims the
  direction (same length) from the object at the sent cell's world point plus the sent vector, 180 units (16.6 cells)
  ahead on the server's line (`0x1421a3680`: world = (cell + 0.5) × 250/23; `0x14010d9b0` adds, `0x14010d960`
  subtracts, `atan2` at `0x142c54b08`). So the same move sent again with the server's
  current cell pulls a drifted client back onto the server's line without a jump. It does not fix a lag along the line,
  so the speeds must match. On an unpatched (lockstep) client each such move puts the object on the sent cell.
- *Speed.* `0x141dda660` (Positioned): the override `+0x554` when not negative; else the base `+0x550` × (1 + stat `0xec`
  / 10000) × (1 + stat `0xc39` / 100) × `+0x55c`, capped by stat `0x44a` (a type whose data byte `+0x59` is negative
  skips the stats: base × scale). The constructor `0x141dda860` sets `+0x550` from the u16 at `+0x5a` of the type's
  data, `+0x554` to −1 and `+0x55c` to 1. That u16 is the `.ot`'s `base_speed` (`Pathfinding { base_speed = 14 }` in
  RenlyIntro.ot; key parser `0x141dd8b50`), 10 by default (data constructor `0x141dccee0`: dword `+0x58` = `0x000aff00`);
  no monster `.ot` here sets it. `0x141da1540` multiplies `+0x550` by a float at `+0x230` of another object (not
  followed): possibly where a variety's MovementSpeed comes in. So the unit and what a monster's speed is made of are
  not known; the server takes MovementSpeed as cells per second. `track_monsters.py` prints the fields and measures the
  walk. No acceleration code was looked for.
Built (`MonsterWalk`, used by monsters and minions):
- while walking, the move is sent again every 0.25 s with the estimate's cell (before: only on a turn of 12 or more);
- the estimate keeps a fractional position (each re-plan rounded it to whole cells) and a bolt is checked against it;
- a route's straight legs keep half the body (ObjectSize / 2, at most 2 cells) clear of walls (`GridPath.Next`'s
  `body`): a line that grazes a corner stops the client's body there;
- monsters near the player head for a free place round it (turned up to 90°), not all for the one cell the client
  then pushes them apart from;
- `Game_POE2_MONSTER_SPEED` (percent) scales every monster's and minion's estimate speed once a measure shows a
  difference; `Game_POE2_MONSTER_CORRECT` (seconds; 0 = only on a turn, the old behaviour) sets the correction's
  interval, to compare both live; `Game_POE2_TRACE=1` logs `monster-trace` lines: the spawns and each move with the estimate it starts.

To measure (in game, the client patched with `patch_position.py`, the Gateway with `Game_POE2_TRACE=1`): enter an area
with monsters (`Game_POE2_ARRIVE` helps), press Esc (the server's monsters wait), run
`python scripts/re/poe2/track_monsters.py record logs\monsters.jsonl --gateway-log <the Gateway's log>`, wait for
`ready`, close the menu and fight; Ctrl-C ends it. Then
`python scripts/re/poe2/track_monsters.py compare logs\monsters.jsonl <the Gateway's log>` prints, per monster, the
distance between the client's cell and the server's estimate (median, 90 %, max) and the client's speed against the
server's. A client speed off the server's by a constant factor is what `Game_POE2_MONSTER_SPEED` is for.

**Held attacks** (wave 84 decodes the held continuations and replaces what follows). A held button swings once. The client sends one `0x1a5`, then `0x1a8` only when the aim
changes, and no release. A Frida trace of the `0x1c8` case showed no pending action of the client's own (unlike
PoE1's lockstep, where it waits for its sequence): the action starts on the server's `0x1c8` (`0x141e5d180`, which
counts up the actor's `+0x348`; `0x1ca` counts it down and ends the action only outside lockstep). Answering each use
with `0x1ca` did not help, and repeating on re-aims was unreliable (they stop with a still mouse).

**Checkpoints (not yet seen live).** The level places `Metadata/MiscellaneousObjects/Checkpoint` objects: 5 in
Clearfell (the first at (1037, 534), by the camp exit; room `lumbermill_exteriorN.arm`, model
`Doodads/Checkpoints/EzomyteCheckpoint.ao`), 6 in the Grelwood. They were left out ("components ... not written").
Code: `InstanceSessionPoe2.Checkpoints.cs`, `ServerObjectPoe2`, `CheckpointsPoe2Tests`.
- *The object.* `CheckpointBase.ot`: Positioned (object_size 2, blocking), BaseEvents, Animated, MinimapIcon (icon
  `CheckpointNotActive`), StateMachine (`define_shared_checkpoint_state = "checkpoint_state = 0"`,
  `define_shared_state = "reveal_minimap = 0;"`), ControlZone (empty), InteractionAction (distance 10). The blob is
  the other server objects' with ControlZone written as nothing: its .ot section is empty, PoE1's reader is a bare
  `ret`, and in this build the .ot type's vtable `0x1433b7bc8` (name `0x1416f4a40` → "ControlZone") builds the
  component in slot 19 `0x141702c90` with vtable `0x1433cea10`, whose slots 12 to 23 are all `ret 0` (`0x14010c9b0`).
  ControlZone is written for the checkpoint only (`ServerObjectPoe2.ControlZoneTypes`); RenlyIntro stays out.
- *Activation.* The client's own scripts do the rest: `on_state_checkpoint_state_1` plays `activate` then
  `idle_on` and sets the minimap icon `Checkpoint`; `create_state_checkpoint_state_1`/`_2` show it lit;
  `reveal_minimap_1` runs `RevealMinimapInRadius(20)`. Nothing shows the client sending anything for an approach,
  so the server decides, as for the waypoint: within 12 cells (each axis; the interaction distance 10 plus the
  object_size) it sets both states to 1 and sends **S→C `0x2f9`** to the StateMachine (component 4) with the
  creation blob's StateMachine data: `02 00 01 02 01 02` (PoE1's 0x2ba StateMachine update reads the creation
  layout). A click (`0x1a5` with the checkpoint as target) walks up and does the same. Fallback if the client refuses
  the update: `Game_POE2_CHECKPOINT_RECREATE=1` sends `0x2fa` and `0x2f7` with the lit states instead.
- *Resurrect at Checkpoint* revives 4 cells from the checkpoint activated or walked by last, on the side of the
  entry point (the first walkable cell), else at the entry point as before. The Gateway keeps each character's lit
  checkpoints per area instance while it runs (`Poe2Checkpoints`, by their order among the area's checkpoints); they
  are not saved with the character.
- *Travel* between checkpoints: wave 86 decodes `checkpoint_state` 2 (the current checkpoint, S→C `0x6b`) and the
  client's own travel (the area map: S→C wire `0x355`, `0x98` kind `0x2a`, C→S wire `0x356`; wave 86, "The client's
  checkpoint travel"). State 15 (icon hidden) is not used.
- *To check live* (entering Clearfell from the camp arrives at (1001, 460), about 75 cells from the first one): the
  checkpoints drawn and on the minimap unlit (the 7 creation blobs read exactly, no "Buffer Underflow"); walking to
  (1037, 534) logs `checkpoint 0 of area 0x9875 activated` and `=> 0x02f9`, and the client plays the activation,
  switches the icon and reveals the minimap round it; die there, "Resurrect at Checkpoint" lands beside it. With
  `Game_POE2_TRACE=1`, note any C→S message on the approach or the click (a checkpoint's own interaction or the travel
  map's) for the travel.

**Open on this build:**
- Unearth's Bone Crawlers: see wave 51 (the monsters fighting them, and the gem's stats, are not seen live yet).
- Held skills: wave 84 (held continuations, object re-aims, key release, the repeat rate), not seen live yet.
- The monster sync of "Monster positions" is not measured live yet, nor the client's monster speed source; wave 85
  adds bodies, a drift bound and a resync, all off by default.
- No action hit (`0x1fb`): hits have no impact sound or blood.
- The arrival by a gate is a step or two from it, so a held movement key takes it straight back.
- Flasks are not tried (`Game_POE2_FLASKS=0` here).

## Wave 38 — items can no longer be destroyed by a bad move, and one bad message no longer ends the session (2026-11-13)

Audit of the item and message paths (three analysts over wave 36's code) turned up two ways a player
loses an item, and two ways one malformed message freezes or drops the client. All four are fixed, and
the item ones are pinned by regression tests that failed against the shipped code.

**The item losses.** `Place` returns the item a swap pushes out (`Displaced`) *or* the part of the held
stack that did not fit (`Rest`) — never both — but `PlaceItem` restored them with an `else if`. A
shift-place (`One`) of a stack onto a different item's cell is the one case that needs both: the item
being swapped out *and* the `StackSize - 1` left behind. The second was silently dropped: five scrolls
shift-placed onto a transmute became one in the grid, one held, and **three gone**. Separately,
`PickUpItem` removed the item from its inventory *before* asking the cursor to take it, so an item too
big for the 4x4 cursor was destroyed by the removal alone (the add returned null and the change message
for the removal had already been built).

Both are now lossless by construction rather than by rollback: `Poe2Inventory.Overlaps` peeks at the
cell read-only, `Poe2Inventory.CanHold` answers whether the cursor can take back *everything* a move
would hand it (ignoring the entry that is about to leave), and both moves check that **before anything
moves** — a move that could not be undone is simply refused, and the client keeps what it has. The two
restores afterwards are independent, not `else if`. A pick up also checks `FreeCell` before the
inventory changes.

**The frozen sessions.** `Program.Poe2.cs` dispatched client messages and ran the 33 ms frame tick with
no exception isolation: one exception out of `session.Handle` closed the connection, and one out of
`Tick` ended the frame task silently, so the client stopped receiving `0x2f5` with nothing in the log.
Both are now `try`/`catch` per message and per frame — the exception is logged with the message id and
the loop continues. Socket/IO/`OperationCanceledException` still propagate, so a dead connection ends
the loop as before.

**Proof.** `InstanceItemsPoe2Tests` gained two regressions written against the old code and failing on
it: a pick up the cursor cannot hold leaves the item in its inventory (`Empty` reply, item still there,
nothing held), and a shift-place that swaps keeps the rest of the stack (four inventory changes, the
swapped item held, and all five scrolls still countable after both are placed back). Both now pass;
`GameServer.Core.Tests` 779/779, `GameServer.Data.Tests` 34/34, build clean.

**Not done.** Nothing here was tried against the live client — these are offline-verified semantics
only. Still unvalidated on the 2026-11-13 build: every message id and address (see wave 37), the
`0x39`/`0x38` ids this wave's tests drive assumed unchanged, and the cursor's 4x4 size.

## Wave 87 — a sweep of the unhandled client messages (2026-11-30)

Static work on Steam build 26744644, checked against every live log in `logs/` (79 `gateway*.log` files of
2026-11-29); nothing tried live. Code: `Poe2ClientMessages` (names, lengths, readers),
`InstanceSessionPoe2.ClientMessages.cs` (the handlers), hooks in `InstanceSessionPoe2.cs` (`Split`, `CanFrame`,
`Handle`), `.Sprint.cs`, `.Flasks.cs` and the Gateway's `Program.Poe2.cs`. Tests: `ClientMessagesPoe2Tests` (19). The
full catalogue (every C→S id with its layout, builder, live count and status) is
[Agents/docs/poe2-client-messages.md](Agents/docs/poe2-client-messages.md).

**Method.** Each "C→S chunk" line of the logs was split with the lengths of the client's writers and each "not framed"
line counted; the builders come from `cs_sigs.py` with this build's addresses (519 call sites), and ids built without
the send helper were found by their immediates near a send call.

**The cost of an unframed id.** An id the split does not know stops it, and the rest of the read is dropped. Live:
`0354 00 | 023D0002 | 0354 00` lost the tutorial-done `0x23d` (gateway-prev19.log 20:00:44.758);
`00BC000100 | 02E80000 | 014C… | 014C…` lost both chat channel joins on every entry; `0x2e8` alone dropped 156 reads,
`0x354` 262.

**Decoded** (code ids; from `0x2f1` up the wire id is 3 higher).

| Wire | Code | Seen | Decoded |
|---|---|---|---|
| `0x354` | `0x351` | 286 | Tutorial hint panel, route only (builder `0x140f28e30`, beside the `0x23d` builders) |
| `0x62` | `0x62` | 210 | "user_input_mode" (`0x14016fa60`; writer `0x141f48d70`): u8 mode; mode 2 adds two u32, mode 3 one |
| `0x14c` | `0x14c` | 156 | Join a chat channel (chat setup `0x141016430`): u16 channel (`0xffff` any), u8 kind (0 global, 1 trade), u8, u8 |
| `0x2e8` | `0x2e8` | 143 | The option "sprint_continues_with_move_input", u8 |
| `0xec` | `0xec` | 38 | Stash tab positions (builder `0x142102db0`, writer `0x141f4caf0`): u8 kind, u8 n, n × (u16 tab, u16 position) |
| `0x15b` | `0x15b` | 20 | Point packages request (Steam checkout) |
| `0x1aa` | `0x1aa` | 19 | Re-aim of a held action onto an object: u32 object, u32 skill (wave 84) |
| `0x178` | `0x178` | 16 | Controller target lock (writer `0x141f51680`): u8 flags, then a u32 object only when bit 0 is clear |
| `0x2e6` | `0x2e6` | 16 | Input toggle, u8 |
| `0x321` | `0x31e` | 5 | Client error report (`0x1401102b0`, from the exception reporter): u16 n, n ASCII; live: "Buffer Underflow" |
| `0x358` | `0x355` | 70 | Leaving: the builder `0x14212f340` adds a ~0x360-byte client report. The 83 "`0x0362` not framed, 868 B dropped" lines are that report; message `0x362` itself (MTX analytics) was never sent |
| `0x20b` / `0x20d` / `0x211` | same | 2 | Shop window, u32 each |
| `0x200` | `0x200` | 5 | Friend request answer: wstr, u8, u8 |
| `0x173` | `0x173` | 1 | "FourLogOut", Exit to Character Selection, route only (PoE1's `0x153`) |
| `0x31f` | `0x31c` | 0 | "crossplay_disabled" (negated), u8 |

Not in any log and not found as a builder: an inventory sort, and destroy. The item filter and hotkeys are client
settings. Charms have no use message: they trigger on the player's own ailments, which no monster applies yet.

**Built.**
- *Framing.* Every id seen live is framed (`Poe2ClientMessages.Length`); `0x62` by its mode, `0x178` by its flags,
  `0xec` by its count, `0x31e` by its text, `0x200` by its wide string. A read is no longer cut at them.
- *`0x1aa` and `0x1a9`* are framed here and answered by wave 84's hold handler, which runs first; this wave's
  `HandleClientMessage` runs after it for the rest (the integrator's merge of waves 84 and 87).
- *`0x31e`.* The client's error reports are kept (`ClientErrors`) and logged by the Gateway ("client error report:
  Buffer Underflow"). Such a line means that the S→C message just before it does not match the client's reader.
- *`0x173`.* Exit to Character Selection: the session sets `ExitRequested` and the Gateway closes the connection, as
  PoE1 answers `0x153`. On by default; `Game_POE2_EXIT_TO_SELECT=0` leaves the client waiting as before.
- *`0x2e8`.* With the option on, letting the dodge roll's key go keeps a sprint while the player walks.
- *`0xec`.* The personal stash tabs' positions are kept for the session (`StashTabPositions`), not saved.
- *Flasks in town.* Their charges refill every tick in a town (`RefillFlaskCharges`, an `0xde` per flask). Since the
  healing well fix only with `Game_POE2_TOWN_REFILL=1` (life, mana and energy shield too): see "The healing well".
- **The healing well** (2026-12-01). `Metadata/MiscellaneousObjects/HealingWell` (HealingWell.ot: Positioned
  object_size 8, BaseEvents server_only, InteractionAction, Animated, MinimapIcon "HealingWell", StateMachine; client
  section: display_text HealingWellLabel "Well", `globals.wells += this`, a client-only state "active" whose 1 plays
  `active_01` and 0 `inactive_01` then `idle_01`, preloads `healing_buff.epk` and `Well_UseAudio.ao`). The camp's is at
  (349, 237). A click sends the interact action on it, C→S `0x1a5` skill `0x2000c266` with the target option
  (gateway-ring.log 2026-11-30: `01A5 00 2000C266 0402 FF 08 0000100B 0000015D 000000ED`), which nothing answered: the
  client sent it again at every click. Now the well is usable as the stash is (`IsUsable`, `IsHealingWell`): the
  action `0x1c8`, the walk into reach, then the use (`InstanceSessionPoe2.Wells.cs`). What it does is the client's own
  text, ClientStrings 7528 TutorialHealingWellDescription: "Wells are used to replenish your Life, Mana, and refill your
  equipped Flasks"; the flask (888) and the charm (889) descriptions both say "Refill at Wells or by killing monsters".
  So life and mana go to their maximums (`0x1cf` per pool that moved), every flask and charm of the flask bar to its
  most charges with its mods (`0xde` each, saved with the inventory); energy shield is not named and is left. The same
  strings say the town does not refill by itself, so the wave 87 town refill is off by default
  (`Game_POE2_TOWN_REFILL=1` brings it back). Tutorial row 84 HealingWellTutorial (QuestFlagComplete 4751,
  CompletedHealingWellTutorial) is the client's (`0x23d`). Not done: the well's "active" look. HealingWell.ot declares
  it with `define_state`, which the .ot parser `0x141e04520` hands to `0x141e061f0` with shared = 0 (`define_shared_state`
  passes 1), so it is a client-side state the server's StateMachine data (empty for this type) does not carry, and no
  script of the type sets it; a listener class watching an object's "active" state exists (vtable `0x1433d3b30`, slots
  `0x141eff300` / `0x141eff3d0`), but what sets the well's was not found.
- *Ignored on purpose:* `0x14c`, `0x15b`, `0x351`, `0x62`, `0x178`, `0x200`, `0x20b` / `0x20d` / `0x211`, `0x31c`.

**Found, not fixed.** The passive tree's alternative Choose / Confirm are likely one id higher on this build: the
builder `0x1409a5390` sends wire `0x364` (7 bytes) and `0x365` (5), while the code expects wire `0x363` / `0x364`
(`InstancePassivesPoe2.ChooseAltId` `0x360`, `ConfirmAltId` `0x361`). Wave 93 confirmed it statically and moved them
to `0x361` / `0x362`.

**To check live.** Esc → Exit to Character Selection (the character list, or the login screen?); after entering, no
"not framed" lines for `0x0354` or `0x02e8`, and the tutorial-done `0x23d` arrives; the option "Sprint continues with
move input"; a flask used in town gets its charges back; any "client error report" line (find the S→C message before
it); `0x62` modes 2 and 3 with a controller.

## Wave 93 — a protocol audit: every S→C builder against its reader, the C→S ids against their builders (2026-11-30)

Static work on Steam build 26744644, checked against every live log in `logs/`; nothing tried live. Code:
`InstancePassivesPoe2.ChooseAltId` `0x360` → **`0x361`**, `ConfirmAltId` `0x361` → **`0x362`**. Tests:
`ProtocolAuditPoe2Tests` (10). The tables are in [Agents/docs/poe2-client-messages.md](Agents/docs/poe2-client-messages.md)
("The S→C side" and the passive rows). Scratch tools (not committed): `sigs93.py` dumped every reader of the main
factory `0x142180510` (table `0x14218320c`) and the world factory `0x142197070`; `cscheck.py` compared the session's
C→S `FixedLengths` with wave 87's builder list.

**The "Buffer Underflow" (C→S `0x31e`).** The five reports in the logs (2026-11-29 16:09–16:23: gateway-equipcrash,
-unequip, -armourok, -es, -wandoff) each come 0.8–1.1 s after an equipment change, after `0xde` ×2, `0x324`, one to
three `0x2f9` and `0x1d3`. `0x324` (wire `0x327`, reader `0x141f79f90`: header, u8, 3 × (u8, u8, wstr)) and `0x1d3`
(`0x141f7ca50`) match their builders byte for byte. What remains is the `0x2f9` component updates: the look and the
Actor's skill change went to component 7 (PlayerClass, no data), fixed that day to Inventories 8 / Actor 9
(`InstanceEquipmentPoe2.InventoriesComponent`). No report came after it (logs from 16:24 on: about 1,466 `0x324`, 270
`0x2f9`, 184 `0x1d3`). **Verdict:** the underflow was the misrouted `0x2f9`, already fixed; no current message is short.

**S→C.** Common reads: the object header `0x141f5a300` (u32, u32, u8, u16), compact u32 `0x1408746f0`, compact i32
`0x141d09160` (sign bit 0x40 / 0x20 / 0x10 / 0x08 by length; the server's `CompactInt` ranges fit), wstr `0x141d08540`.
Every builder the server has matches its reader, among them `0x1cf` (hdr, flags, u8, [ci32], [u32], [u32], [u16]),
`0x1d3` (hdr, u8, cu32, n × (cu32, ci32)), `0x1e0` (hdr 4 4 4 4 1 1 1), `0x1eb` (flag order 0, 1, 7, 2, 3, 4, 5,
extras, count), `0x1ec` (hdr 2), `0x1fc` (hdr 4 2) and the guild's `0x168`–`0x16c` (details `0x141f44b60`: 3 wstr,
u64, u16). Never seen live, so only statically right: `0x6b`, `0xff`, `0x1d5`, `0x1e0`, `0x1eb` / `0x1ec`, `0x1fc`,
`0x169`–`0x16c`.

**The Life pools.** `0x1cf`'s handler `0x141d9c120` (jump table `0x141d9c354`): 0 → `+0x1a8`, 1 → `+0x200`, 2 →
`+0x240` (with the energy shield's recharge flag), 3 → `+0x298`, 4 → `+0x2e0`, 5 → `+0x330`; the constructor
`0x141d93aa0` ties the first three to `life_` / `mana_` / `energy_shield_recovery_per_minute` (stats 0x584–0x586). So
mana is pool 1, as the code has (`ManaPool = 1`); wave 32's "4" was the older reading.

**C→S.** Every `FixedLengths` entry was resolved against its writers. One mismatch, fixed: the tree's apply loop
`0x1409a5390` switches on `[+0x2f0]` (mode 0: `0x3c` / `0x3e`; mode 1: `0x46` / `0x47` through `[+0x1b0]`; mode 2: the
immediates wire **`0x364`** at `0x1409a5477`, vtable `0x1434fc540`, the class of `0x46`, u8 route, u16, u16 = 7 bytes,
and wire **`0x365`** at `0x1409a5716`, vtable `0x1434fb5e8`, the class of `0x47`, u8 route, u16 = 5 bytes, to the
instance with the route byte `+0x181`). The ids are raw wire ids (the same loop's `0x3c` is seen live as `003C`), so
code `0x361` / `0x362`. With the old ids a `0x364` was split as a 5-byte Confirm and a `0x365` stopped the split. Wire
`0x363` has no C→S builder. Both are framed only (no handler, as before). Left as they are: `0x2a` frames at 14 bytes
against a writer sum of 11 (every live `0x2a` is 14: a nested field the signature misses), and `0x355` at 3 against 8
(live, `0358 00` and the ~868-byte report of wave 87).

**Switches.** None.

**To check live.** Which tree action sends wire `0x364` / `0x365` (mode 2), and what the two u16 carry
(`Game_POE2_TRACE=1`, no "not framed" line after it).

## Wave 39 — item mods, the Orbs of Transmutation and Augmentation (2026-11-29)

Written without a live test, on build 26744644. Code: `Poe2ModTable.cs`, `Poe2Currency.cs`,
`InstanceSessionPoe2.Currency.cs`, `InstanceItemsPoe2.ReadUseOn`, `MagicProperties.cs` (the PoE2 mod), `Models.cs`
(`SavedItem`), `scripts/re/poe2/mods.py`, `dat.py` (`OVERRIDES`), `item_types.py` (`tags`).

- **Mods.datc64.** Every `StatNValue` column is a min/max pair (8 bytes, not the schema's i32): 8 × 4 bytes make the
  rows' 693 against the schema's 661. The client confirms it: the mod reader's stat lookup (`0x1426b6fb0`, index 0–7)
  takes Stat1..Stat4 at `+0x1e` / `+0x2e` / `+0x3e` / `+0x4e` and Stat5..Stat8 at `+0x12e` / `+0x196` /
  `+0x1df` / `+0x1ef`, which fit only with 8-byte values. `dat.py` overrides the eight columns as `interval`
  (data/schema is unchanged). With it: Strength1 "of the Brute", suffix (GenerationType 2), level 1, 5–8
  `additional_strength`; SpawnWeight_Tags at `+158` pair with the last column, SpawnWeight_Values. PoE2's weights
  are 0 or 1 only. `mods.py` writes `data/poe2/mods.json`: the item domain's (Domain 1) prefixes and suffixes that
  can spawn and are not essence-only, 1662 mods, with the HASH16, kind, level, ModType, families, stats (to the first
  empty one) and the spawn weights by tag.
- **Item tags.** A mod's spawn tags match the item's: the `.it` chain's Base `tag` entries (Item.it `default`,
  AbstractWand `wand`, `onehand`) and the BaseItemTypes row's Tags (the Withered Wand's `no_fire_spell_mods` ...).
  `item_types.py` writes them as `tags`. The first spawn tag the item has decides, as in PoE1: the wand's level 1
  item level 1 candidates (the starting wand's) are Apprentice's (spell damage) and Beryl (mana) prefixes, and the
  cast speed, mana regeneration, life / mana on kill and Intelligence suffixes.
- **The item data.** The Mods component (reader `0x1421f3870` on this build) is wave 26's; its magic properties
  (`0x1423d3830`) read u16 flags (bits 0–2 rarity, bit 3 identified), u8 `+0x7a`, bit 9 u8 + u8, the lists of bit 4
  (implicit), 6 (enchant), 10, then for identified items the name (bit 7 / bit 8) and bit 5 (explicit), then bit 11 as a
  **u32** (`+0x1f0`), not PoE1's hidden list. A mod (`0x1426b69e0`) is u16 HASH16, **u8** (the mod's `+0x38`;
  meaning not known, 0 sent), then a signed compact (`0x141e34250`) per stat, as many as the row's stats. A magic
  wand with Apprentice's 30 %: flags `0x0029`, `01`, `A6B1 00 1E`. A normal item's bytes are unchanged.
- **C→S `0x8f`, use an item on an item** (19 bytes, live capture): u8 route, u32 BE the orb's inventory and item id,
  u32 BE the target's. Orb of Transmutation (main inventory, item 3) on the equipped wand (Weapon1, inventory 3,
  item 1): `008F 00 00000001 00000003 00000003 00000001`. PoE1's `0x71`.
- **The server** (main inventory, cursor and main hand): the target is replaced (`0xde`: its id removed, the changed
  item added under a new id) and one orb taken from its stack (`0xde`; the last one removed). Anything else (an
  unknown item, a scroll, a magic item for Transmutation, a full one for Augmentation, no mod that fits) gets no
  answer and spends nothing. The rules are the orbs' CurrencyItems texts: Transmutation "a Magic item with 1
  modifier" (prefix or suffix, by weight), Augmentation "a new random modifier", up to one prefix and one suffix; no
  two mods of a family. The level requirement becomes 80 % of the highest mod level when that is higher (PoE1's rule).
- **Saved.** `SavedItem` keeps the item level (0 = 1), rarity, level requirement and explicit mods (`SavedMod`: HASH16,
  values); old saves read as before. A mod the table does not know, or with the wrong value count, is dropped on
  loading (the client stops on an unknown mod), and an item left without mods is normal. The main hand is saved once it
  is crafted; on entering it takes the starting weapon's place when it is of the same type (the starting weapon's
  `0xde`, then its removal and the crafted wand's addition).
- **Combat.** The main hand's granted spell (Chaos Bolt, 5–9 at level 1) takes the wand's `spell_damage_+%`: each
  damage × (100 + increase) / 100, server side only. No other mod stat changes combat yet.

To check live:
- the orb's use: the two `0xde` in the Gateway's trace, the orb stack one lower, the wand's tooltip with its affix
  (name "Apprentice's Withered Wand" composed by the client) and the mod line; whether the client leaves the targeting
  cursor by itself;
- that the replaced wand (new item id) stays drawn on the model and Chaos Bolt stays usable (its skill names no item);
- the mod's extra u8: a wrong guess shows as "Buffer Underflow" or a wrong mod line on the first magic item;
- a relog: the wand comes back magic.

Not done: rares by orb (Regal, Exalted), the cursor's 0x8f from a stash. Implicit mods, magic and rare drops and the
worn mods in the character sheet came in wave 42.

## Wave 40 — equipping: the equipment inventories, the model, the hands and the save (2026-11-29)

Written without a live test; decoded statically on Steam build 26744644. Code: `Poe2Equipment` (World),
`InstanceEquipmentPoe2`, `InstanceSessionPoe2.Equipment.cs`, the equipment paths in `InstanceSessionPoe2.Items.cs`,
`Poe2CharacterStats.Armour` / `EvasionRating`, `item_types.py` (every piece of equipment's class).

- **The rows** (Inventories.datc64 on this build, `dat.py`): BodyArmour1 1, Weapon1 2, Offhand1 3, Helm1 4, Amulet1 5,
  Ring1 6, Ring2 7, Gloves1 8, Boots1 9, Belt1 10 (inventory id row + 1; visual slots 6, 0, 1, 8, 17, 14, 15, 9, 10, 16,
  as wave 18). `0x39` from an equipment inventory takes the item off; `0x38` into one puts the held item at the first
  cell (whatever cell the click names), swapping what was there onto the cursor. Refused: an item whose class does not
  belong there (weapons in the main hand; Shield, Buckler, Focus, Quiver in the off hand; each armour piece and piece of
  jewellery in its own; a ring in either ring), a two-handed weapon with an off hand held (a bow takes a quiver), an off
  hand under a two-hander. Not done: dual wielding, attribute and level requirements; weapon set II (rows 14, 15) is wave 48.
- **The component indexes (live, traced 2026-11-29).** The player's components in order are Positioned 0, Stats 1,
  Pathfinding 2, Buffs 3, Life 4, Animated 5, Player 6, PlayerClass 7 (no data), **Inventories 8, Actor 9**. This wave
  first counted without PlayerClass (7 and 8): the look went to PlayerClass and was dropped, and the Actor's skill updates
  went to Inventories, where they were read as look records (slots 18, 13, 180), cleared both hands and later stopped
  the client on "Buffer Underflow". With 8 and 9 the hands draw and clear per slot, and skill removals work (the wand's
  Chaos Bolt leaves the bar and comes back). An empty record is the type byte alone: padded to the full record, the
  client read the padding as more (empty main hand) records, so taking the shield off hid the wand.
- **The model: S→C `0x2f9` to component 8, Inventories.** The component's vtable is `0x1434def40` (made by
  `0x141d8ffb0`; its name getter `0x141d8fd70` "Inventories" at slot `+0x70`). The world handler's `0x2f9` case calls
  the component's `+0xb0` (`0x1421458a4`), here `0x141d90280`, and the create slot `+0x98` jumps to it: an update is
  the creation blob's bytes. u8 n × (u8 visual slot, the character screen's record, reader `0x1426d6940`), then u8 m ×
  u32 skill id (raw, little-endian). Each record replaces its visual slot only (`0x141d92070`, then the model's vtable
  `+0xe8`): the server sends every equipment slot, an empty record (type 0) where nothing is worn. Each listed skill is
  found in the Actor's list and its weapon check is run again on the Actor's current hand records (`+0x2c8` + `0x28` ×
  record, or the defaults `+0x924` / `+0x928` for set 0) by `0x141e93f80`, which sets the skill's `+0x18c`, `+0x191`,
  `+0x192`; the server lists every skill.
- **The hands: `0x324`** (wire `0x327`) first, with the main hand's type (ItemClasses row + 1; Unarmed 37 for an empty
  hand) and the off hand's (`0x77` none). On entering it now carries the off hand too.
- **The skills.** The starting skills are made again for the main hand (`Poe2StartingSkills.For`: Punch or Default
  Attack with the weapon's values, the weapon's own attack, the skill it grants), the gem skills take the new hand's
  stats and source byte. A changed skill is removed and added again in two Actor updates: the update's skill change
  (`0x14219bbd0`, Actor update `0x142158e80`) reads both counts, then runs the additions (`0x14219b580`) before the
  removals (`0x14219b930`), so one update would drop the new record. A skill that is gone (the weapon's attack when it
  comes off) leaves the skill bar; the changed ones get a `0x66` merge with their slots.
- **The stats** (`0x1d3`): the main hand's values (every key, 0 when gone: `main_hand_weapon_type` 0 unarmed), and the
  armour pieces' ArmourTypes values summed into the sheet: `armour` (key `0xeb`, Stats row 234), `evasion_rating`
  (`0x114`, row 275), both virtual and sent as finals, and `base_maximum_energy_shield` folded into the maximum energy
  shield (`0xf1`; the pool gains the change, as with passives).
- **The save.** The equipment goes with `set_items` (its inventory ids); on entering it is worn again (`0xde` after the
  inventories) and the player object is made for it (look, skills, stats, energy shield). The class's starting weapon
  is given only when the save holds no equipment and no item of its type (a new character, or a save from before this
  wave); taking it off no longer brings a second one.
- **`item_types.py`** now gives every piece of equipment `itemClass`, `className`, `stance`, `wieldable` and, for a
  weapon, its class's basic `attack` (before: only the starting weapons and the bases with WeaponTypes / ArmourTypes
  rows; wands, sceptres, jewellery and quivers had no class, so no look or hand type). Rerun it; without the rerun the
  server still knows where an item goes from its base's folder.

To check live (`Game_POE2_TRACE=1`, a gear drop with `Game_POE2_DROP_CHANCE=100`):
- the client sends `0x38` with the equipment inventory's id (2–11) and what cell; the place answer is `0xde` × 2, then
  `0x327` (wire), `0x2fc` (wire) Actor removal and addition (component 8, first byte `08`), `0x2fc` to component 7
  (payload `07 0a` then ten (slot, record) pairs, `n` and the skill ids), `0x66`, `0x1d3`;
- the model: the cuirass on the body, the weapon in the hand, and empty slots cleared when an item comes off; no
  "Buffer underflow" (a wrong length would show it on the `0x2fc` to component 7);
- the skill bar after a weapon swap: Default Attack and Mace Strike lit with the new values, Punch after unequipping
  (if a skill greys, the `0x324` hand types or the recheck list are the suspects);
- the character panel's armour, evasion and energy shield (keys `0xeb`, `0x114` not checked against the panel);
- the equipment after a relog and after a change of area, and that no second club appears.

## Wave 41 — the camp vendors' stock and buying for gold (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. Code:
`InstanceNpcsPoe2.cs` (the messages), `InstanceSessionPoe2.Shops.cs` (the session),
`Poe2Shops.cs` (the stock), `InstanceItems.cs` (the PoE2 price), tests in `ShopPoe2Tests.cs`.

**Finding the readers on this build.** The S→C factory moved: the switch is at
`0x142180530` (`add eax, -0xd; cmp eax, 0x362`), its dword table at image base +
`0x218320c`, the default case `0x1421831f0` (0.5.5e's `ifact_map.py` constants are
stale). C→S builders were found by their vtables: the writers start with `movzx ecx,
word ptr [rcx + 8]; call [htons]` (332 of them); a RIP-relative `lea` of a writer's vtable
with a u16 id stored nearby gives the id.

**The stock (ours).** The client files name the shops but not what they sell, as in
PoE1, so the stock is our own table (`Poe2Shops`), not NPCShop data: Renly sells PoE2's
own bases (`Poe2Items.IsGearBase`) up to drop level 5 in a Weapons and an Armour tab
(10 + 5 × drop level gold); Una, Finn and any other BuyItems NPC sell the two Lesser
flasks (15), Scrolls of Wisdom (5), Orbs of Transmutation (40) and Augmentation (60).
The vendor keeps its stock (a bought line is sent again). The NPCShop row in `0xaf` is 0.

- **Price.** The Base component's flag bit 7 (`InstanceItems.cs`), re-read in PoE2's Base
  reader `0x1425b17b0` (the one that raises "Attempt to set visual identity to NULL"
  through `0x1425b2ab0`): at `0x1425b1d01` it reads a u8 (record +5) and a u32 (+8) into a
  0x28-byte record at the Base's +0xb8, *then* PoE1's u8-counted list of (u32 item type
  HASH32, compact amount; the entry reader `0x1419a2c00` is the compact uint). PoE1 has
  no u8/u32. We send 0 and 0, and the price as one entry of `GoldCoin`.
- **Tabs.** Each tab is a manager-1 inventory (`0xdf` manager 1, id `0x400` + tab, then
  `0xde` manager 1 with the priced items, item ids from `0x10000`), a 12 × 11 grid of
  Inventories row 77 (kind 53; the row is a guess). The window (setup `0x1406168d0`, the VendorBuy art 1060 × 1116,
  inner rect twelve by eleven cells) anchors its tab bar 96 up from its bottom, and the bar is the tab row plus the grid:
  a twelfth row pushed the tabs onto the "Buy or Sell" title (live 2026-11-29, fixed with 11). The 0xaf byte after the
  NPCShop row is the number of named stock tabs; every inventory listed after them is a "Buyback" tab (ClientStrings
  `VendorTabBuyback`), and the next byte switches to the async-trade title (0 for camp vendors). The server keeps the
  session's sold items in a buyback grid listed last; a buy from it pays back the gold the sale gave.
- **`0xaf`** (class 0x50, vtable `0x143520d58`, reader `0x142166530`): u8 route, u32 BE
  NPC, u16 BE NPCShop row, u8, u8 has tabs, u16 BE n + n × u32 BE (the tab inventories,
  `0x141f5bad0`), u16 BE m + m tabs (`0x142185990`, 0x38-byte elements). A tab
  (`0x1426faa40`): compact uint id (+0x34), u32 BE ClientStrings row (0xffffffff: none),
  the name (`0x141d08540`, the usual wide string), u8 enabled (+0x30). PoE1's `0x8c`
  choice plus the ClientStrings row.

**Buying.** The buy pays from `_gold` (S→C `0x2db` with the new total, saved through
`onProgress`), the item goes to the main inventory (saved through `onItems`) and the
line is sent again to its tab (`0xde` manager 1, the same id). Not enough gold or no room:
only `0x2db` again.

- **C→S `0xa9`** (built at `0x14047c4ff`, vtable `0x1434fc888`, writer `0x141f4bba0`):
  u8 route, u32 BE item, u32 BE inventory (the window's +0x6f0), u8 x, u8 y, u8, u8
  flags, compact uint — PoE1's `0x88` with the route byte. Taken for the buy by its layout.
  A stackable item goes onto stacks first; anything else to the cell given, else the first
  free one.
- **C→S `0xad`** (8 bytes, built at `0x140477b39` beside it, writer `0x141f47720`): u8
  route, u32 BE item, u8. Taken for PoE1's `0x8a` (Ctrl + click). The class is a generic
  "u32 + u8" one (S→C `0xda` uses its vtable too). Wave 52: it is the Ctrl + click quick sell from the main inventory.
- **C→S `0xaa`** (21 bytes, writer `0x141f4c1b0`: route, four u32, u8, u8): unknown,
  framed only so the split goes on past it.

**For selling (done in wave 44).** The trade messages are PoE1's with `+0x21` and the route
byte: S→C **`0xd9`** opens the trade (reader `0x142167090`: u8 route, u32 other, u32 mine,
u32 theirs, u8 flags, wide string name, u32 NPC row, u16 — PoE1's `0xb8` without its
last u32 and two u16), S→C `0xda` closes it (u32, u8; wave 27). C→S `0xd2` is the
"u32 + u8" class (PoE1's `0xb1` answer); `0xd3` / `0xd4` (writers `0x141f4c450`,
`0x141f4c710`) and `0xd7` / `0xd8` sit where PoE1's offer `0xb2` and accept `0xb6` /
`0xb7` would. Whether PoE2's buy window's Sell side uses this trade is not known.

**To check live** (the Gateway's trace of client messages):
1. Una → "Buy or Sell Items" (BuyItems, option 21): the trace shows `0xdf`, `0xde` and
   `0xaf`; the window shows one tab "Supplies" with 5 items and a gold price each. Renly
   (option 25): two tabs. A client stop or a "deserialise" error on `0xde` points at the
   price's u8/u32; one on `0xaf` at the tab element.
2. A click on a shop item, then on the inventory: expect C→S `00A9 00 0001xxxx
   00000001 xx yy ..` and the item in the inventory, the gold down. Ctrl + click: `00AD 00
   0001xxxx ..`. Any other id from the window is the real one; its bytes say the layout.
   On 1.0 (live 2026-12-20) a click on a shop item sent wire `00B6 00 00010001 00000001 01 00 00 00 00`: the
   reward pick's ID (`RewardPickId`) with the same layout, which the session buys with when no reward is open.
   Chat `/gold <amount>` (or `/gold set <amount>`) gives gold to test with.
3. The Sell side of the window: which C→S messages it sends (`0xd2`–`0xd8`?).

## Wave 45 — ranged monsters: the Vile Imp's sling (2026-11-29)

Static work and unit tests on Steam build 26744644; nothing here has been tried live yet. Before it, every monster
used its melee (wave 23's pick of the ActiveSkills `melee` effect), so the Vile Imps walked up and punched. Code:
`Poe2Monsters.RangedOf` / `Skill`, `InstanceSessionPoe2.Monsters.cs` (the throw, `MonsterShotsTick`), tests in
`RangedMonstersPoe2Tests.cs`.

**The data (`monster_varieties.py`, rerun it).** A variety's `ranged` entry is its first monster projectile skill
(ActiveSkills `monster_projectile_weapon`, `_weapon_no_los`, `_spell`) whose projectile resolves:
- *The projectile.* The skill's stat set has the constant `monster_projectile_variation`; it is the `Id` (not the row)
  of a MonsterProjectileAttack row (weapon skills) or MonsterProjectileSpell row (spells), whose `Projectile` is the
  Projectiles row. Vile Imp: GrantedEffects 1732 `UrchinSlingProjectile`, stat set 1923, variation 1001 →
  MonsterProjectileAttack row 157 → Projectiles 1086 `Metadata/Projectiles/SlingUrchinProjectile` (ProjectileSpeed
  2250 units/s, 207 cells/s; CollisionRadius 2). The link resolves for 584 of the game's 585 monster projectile skills
  (one weapon skill has no variation). PoE1's server did not know this link for weapon projectiles.
- *The release.* The effect's `Animation` (Animation.dat: the sling's is 63, `Snipe`) is the `.act` key of the clip
  the client plays (`UrchinSling.act`: `Snipe = "projectile_01"`), and that clip's `StandardEventType` "contact" in the
  `.ao` (`UrchinSlingOveralls.ao`: 0.896 s) is when the shot leaves: `releaseMs` 896 of the 1320 ms attack.
  `UrchinSling.ot`'s `on_event_contact_for_projectile_01` hides the rock in the hand there.
- *The stat set's other constants:* `spell_maximum_action_distance_+%` −40 (`actionDistance`); implicit
  `base_is_projectile`, `projectile_uses_contact_position`, `action_attack_or_cast_time_uses_animation_length`,
  `projectile_ballistic_angle_from_reference_event`. No AdditionalStatSets and no MinionType: the record is the plain
  one. The generator also writes `minion` / `attackMinion` when an effect has a MinionType (none of the 14 varieties
  here has one).
- *The range is ours.* MonsterVarieties' Minimum/MaximumAttackDistance are the melee's (4 / 6 for the imps), and the
  AI files (`UrchinSling.ais`) are not in the client's bundles. The server takes 50 cells × (1 + the stat / 100):
  30 cells for the sling (`Poe2Monsters.BaseShotCells`).
- Both `SlingUrchin1` and `MeleeUrchin1` have the sling (and share `UrchinSling.act` / `.ais`), so both throw.

**The skill records.** A monster with both gets two: its melee at `0x102` (with its combo's five additional stat
sets, as before) and the projectile skill at `0x103` (its own GEPL and GESSPL rows, `[[1, 22044, 27480]]` for the
imp); one with only a projectile skill gets it at `0x102`. Each carries one stat-set reference and one stats list per
AdditionalStatSets entry and the minion list exactly when its effect has a MinionType (`Poe2Monsters.Skill`).

**The fight.** Each decision (0.25 s), in order: in melee reach (MaximumAttackDistance + 2) it swings its melee; in
range of its projectile with a clear line (no unwalkable cell between) it stops and throws; else it walks: out of
range only until the player is 0.8 of the range away (24 cells), in range with the line blocked on towards the
player. So a ranged monster keeps its distance and throws, and melees only a player who comes to it.
- *The throw.* `0x1c8` from the monster's cell at the player's cell with the projectile skill's id, flags `0x0408` and
  no target object, so the client throws at the cell the server checks. `Game_POE2_RANGED_TARGET=1` adds the player
  as the target object (flag `0x80`), to compare in case the client then aims at the player's place at the release.
- *The shot.* At the release the server's shot leaves the monster's cell towards that cell and flies at the
  projectile's speed, 10 cells past the range. Each tick its path since the last is checked: it strikes the player
  within CollisionRadius + 1.5 cells, stops at an unwalkable cell, else flies on. A player who walks off the line during
  the 0.9 s throw is missed.
- *The hit.* `0x1cd` from the monster on the player (flags `0x4201`, as PoE1's Sand Spitter hits on the official
  servers; kind 1, applied at once), then the shield and life updates (`0x1cf`) and at 0 the death screen. The damage
  is the melee's (level Damage × DamageMultiplier, no PoE2 rule for a monster projectile is known).

**To check live** (Clearfell, the imps' packs; `Game_POE2_TRACE=1`):
1. Entering Clearfell with the new `monster-varieties.json`: no "Buffer Underflow" or stop on the imps' creation (two
   skill records now).
2. An imp 10 to 30 cells away stops and throws: its sling animation and the rock flying (the client draws its own
   projectile; the server creates no object). No throw animation: the action was refused (the skill unusable, for
   example the weapon check of wave 26744644's "Attacking"); try `Game_POE2_RANGED_TARGET=1`.
3. Standing still, the rock hits about 1 s after the throw starts, with the hit's effect and the life loss. Walking
   sideways during the wind-up, the rock misses and no life is lost. If the drawn rock follows the player while the
   server misses (or the other way round), compare with `Game_POE2_RANGED_TARGET=1`.
4. Walking up to an imp: it melees within about 8 cells.
5. The range: whether real imps throw from much nearer or farther than 30 cells (`BaseShotCells`).

## Wave 42 — implicit mods, magic and rare drops, the worn mods in the sheet (2026-11-29)

Written without a live test, on Steam build 26744644. Code: `Poe2Items` (`ImplicitMod`, `RollImplicits`, `Create`,
`RollGear`), `Poe2Currency` (`RollDropRarity`, `AffixLimits`, `SheetModifiers`), `Poe2ModTable` (`Word`, `RareName`),
`InstanceSessionPoe2.Currency.cs` (save and restore), `InstanceSessionPoe2.Equipment.cs` (`EquipmentModifiers`),
`Models.cs` (`SavedItem`), `item_types.py` (`implicits`), `mods.py` (`words.json`); tests in `ImplicitsPoe2Tests.cs`.

- **Implicit mods.** BaseItemTypes `Implicit_Mods` names Mods rows of GenerationType 3 (588 entries on 519 rows): the
  Iron Ring's row 1586 RingImplicitPhysicalDamage1 (HASH16 6949, 1 and 4 added physical), the Lazuli Ring's 20–30
  mana, the amulets' attributes, life, energy shield, the belts', a few weapons' (the Hardwood Spear has one). Live
  2026-11-29 the Iron Ring and the Penumbra Ring showed no stats: the server sent no implicit list. `item_types.py`
  now writes `implicits` per type ({id, hash, stats: [{id, min, max}]}, Stat1..Stat8 to the first empty one, as
  `mods.py`): 398 of the 3612 types.
- **On the wire** the implicit list is the magic properties' bit 4, the first list the reader `0x1423d3830` reads
  (`test r12b, 0x10` at `0x1423d39b3`, u8 count, `0x1426b69e0` per mod into `+0x88`), before bit 6 and bit 10, read
  for unidentified items too. Each mod as wave 39's: u16 HASH16, u8 (0), a compact per stat. The Iron Ring: flags
  `0x0018` (normal, identified, bit 4), `00`, `01 251B 00 01 04`. A magic ring adds bit 5 (`0x0039`), its explicit
  list after. An item without implicits is unchanged.
- **Rolls.** Every item the server makes (`Poe2Items.Create`) gets its type's implicits: drops roll them on the
  session's generator, the rest (a vendor's line, the starting weapon) take the type's own fixed roll (a generator
  seeded by its HASH32), so a shop's line is the item it sells. The orbs keep them (they only count explicits).
- **Rare names.** The reader's bit 8 is PoE1's: u8 n × u32 Words HASH32 (`0x1423d3c30`, each looked up by
  `0x142413e40`); bit 7 a custom name (u32 length, UTF-16). `mods.py` writes `data/poe2/words.json`, Words.datc64 lists
  1 and 2 (179 and 431 words), and a rare gets a word of each by the item's tags ("Dire" + " Bind"). Whether the
  client needs the name (or makes one itself) is not known: it is sent.
- **Drops (ours; wave 67 moves them to item rarity and Rarity.datc64's 4–6 rare mods).** A gear drop (12 %) is rare with 6 %, magic with 24 %, else normal. A magic one gets 1–2 mods, a
  rare one 3–6, each as an orb rolls it (an open kind, by weight among the mods the tags and item level allow, no two of
  a family). The limits are 1 / 3 prefixes and suffixes, moved by the implicits' `local_maximum_prefixes_allowed_+` /
  `local_maximum_suffixes_allowed_+` (the Penumbra Ring: 5 prefixes, 1 suffix as a rare; Augmentation uses the same
  limits). The level requirement follows the mods (wave 39's rule).
- **Saved.** `SavedItem` gains `Implicits` (the rolls; null: rolled again from the type, as a save from before, so the
  rings already found get theirs) and `Name` (a rare's words); a rare comes back rare. A saved implicit that is not one
  of the type's rows, or has the wrong value count, is dropped.
- **The sheet.** The worn items' implicit and explicit stats the sheet already folds go into it
  (`additional_strength` / `_dexterity` / `_intelligence` / `_all_attributes`, `base_maximum_life`, `maximum_life_+%`,
  the mana and energy shield ones, `base_movement_velocity_+%`): equipping, entering with them worn, and an orb on the
  main hand that changes them send `0x1d3`; the maximum life and mana move as with a passive (not refilled). The rest
  (resistances, added damage, accuracy, rarity ...) is shown by the tooltip only.

To check live (`Game_POE2_TRACE=1`, `Game_POE2_DROP_CHANCE=100`):
- an Iron Ring's tooltip: "Adds 1 to 4 Physical Damage to Attacks" under its properties; in the trace its Mods data
  `01 01 07 00 00 00 18 00 00 01 25 1B 00 01 04`; a ring found before this wave shows it after a relog;
- a magic and a rare drop's colour and tooltip; a rare's name (two words). If the rare stops the client ("Buffer
  Underflow" or an unknown word), the name's bit 8 is the suspect: send the rare without it (`NameWords` empty);
- a Lazuli Ring worn: the character panel's mana +20–30, and the same after a relog.

Not done: Regal and Exalted Orbs; corrupted implicits; the other mod stats in the server's numbers (resistances,
added damage on attacks, accuracy, cast speed); PoE2's own drop rarity rules (item rarity, monster rarity).

## Wave 49 — magic and rare monsters (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. Code: `Poe2MonsterRarity` (World),
`MonsterObjectPoe2.WriteMagicProperties`, `Poe2Monster.Rolled`, `Poe2MonsterPacks.Place` (`packOf`),
`InstanceSessionPoe2.Rarity.cs` (drops), `Program.Poe2Rarity.cs` (Gateway), `scripts/re/poe2/monster_mods.py`
(writes `data/poe2/monster-mods.json`), tests in `MonsterRarityPoe2Tests.cs`.

**The blob.** ObjectMagicProperties' reader on this build is **`0x141dd5850`** (the only caller of the base magic
properties `0x1423d3830` besides the item Mods reader `0x1421f3870`; wave 19's `0x141dc8190` is inside a copy
constructor). It reads the base magic properties into the component's `+0xc8`, then one **u8** of flags: bit 0 →
`+0x2d0`, bit 1 → a u16 key into `Data/Balance/FlavourText.dat` (`+0x2c0`), the other bits nothing. The base
(`0x1423d3830`) re-read in full for monsters: u16 flags (bits 0–2 rarity → `+0x7c`, bit 3 identified → `+0x78`),
u8 `+0x7a`; bit 9: u8 + u8; lists of bit 4 (`+0x88`), 6 (`+0xb8`), 10 (`+0xd0`); only when identified: bit 7 a
u32-counted UTF-16 name, else bit 8 a u8 n × u32 Words key (`0x142413e40`, the key index of
`Data/Balance/Words.dat`, PoE1's HASH32), then bit 5 the explicit list (`+0xa0`); bit 11 a u32 (`+0x1f0`); then
`0x1423d1680`. A mod (`0x1426b69e0`): u16 HASH16, u8 (`+0x38`), then one compact (`0x141e34250`) per stat of the row,
counted to its first empty stat (`0x1426b6fb0`).

**Every object is identified.** The target panel's mod text under the life bar (`0x1403e1960`; callers `0x1403e87f0`,
the targeted entity's panel, and `0x14029ad20`, `0x1403a8350`) takes the entity's ObjectMagicProperties
(`0x1401539f0`, name at `0x1434e8f88`) and, when the identified byte (`+0xc8 +0x78`) is 0, writes `<unmet>{` +
ClientStrings id `0x14c` (row 331 `ItemPopupUnidentified`, "Unidentified"; ids are row + 1); identified, it lists the
mods (up to 8 lines), nothing for a normal object without mods. The four zero bytes sent until 2026-12-01 drew
"Unidentified" under every normal monster live. So every PoE2 object carrying the component (monsters, monster-shaped
NPCs, chests, area transitions) writes it identified, through `MagicProperties.WriteObjectPoe2`:

| Monster | ObjectMagicProperties bytes |
|---|---|
| normal | `08 00 00 00` |
| magic, "of Fleeting" 30 / 30 | `29 00` `00` `01 9ed8 00 1e 1e` `00` |
| rare, name words a, b, two affixes | `2a 01` `00` `02 <u32 a> <u32 b>` `02 <mod> <mod>` `00` |

The rest of the blob is unchanged; a magic or rare monster's Stats add `movement_velocity_+permyriad` (`0xec`) when its
mods change its walk. The rarity's own mods (below) are not sent: PoE2's bit 11 is a u32, not the hidden list PoE1
sent them in.

**The data** (`monster_mods.py`):
- *The rarity's own mods* (Mods Domain 3, GenerationType 3; each has `monster_rarity` too: MonsterMagic 1, MonsterRare 2,
  MonsterUnique 3). Magic (MonsterMagic1–14): `monster_slain_experience_+%` 250, `monster_life_+%_final_from_rarity` 148,
  `monster_dropped_item_quantity_+%` 400, item rarity +25, `monster_rarity_damage_+%_final` **0**, flask charges 50;
  rare (MonsterRare1–16): 400, 700, 1980, 167, **0**, `base_movement_velocity_+%` 10, `base_actor_scale_+%` 10;
  unique: 750, 2800, 2400, 1500, −35. So in PoE2's data magic and rare monsters have more life but no more damage than
  normal ones; only their affixes add damage. `MagicMonsterLifeScalingPerLevel` / `RareMonsterLifeScalingPerLevel`
  are in the schema but not in this build's bundles.
- *Affixes*: 74 monster-domain prefixes and suffixes that can spawn. The prefixes are the rare-only (`magic` weight 0)
  auras, beacons, volatile and on-death mods (BuffTemplate, no stats, or skills): none can roll here. 31 suffixes roll.
- *Names*: Words list 3 (167 prefixes, "Acid") and 4 (211 suffixes, "viper"), weighted by the monster's tags (1000 for a
  matching tag, default 0). `Rarity.datc64`: Magic MinMods 1, MaxMods 2, MaxPrefix 1, MaxSuffix 1; Rare 4–6, 3, 3 (the
  items' numbers; there is no monster row).
- *Tags*: each variety's MonsterVarieties Tags (CourtGuardZombie: `undead`, `zombie`, `very_slow_movement`, ...).

**The rules.**
- *Which packs*: replaced by the area's WorldAreas numbers (wave 66). Kept where an area has none, or with
  `Game_POE2_RARITY=ours`: 15 % of spread packs are magic throughout, 8 % have one rare member, at least one rare pack
  in an area of 4 or more packs (`Game_POE2_MAGIC_PACKS`, `Game_POE2_RARE_PACKS` set the percentages). The capture's
  own monsters stay normal (its bosses are unique, wave 66).
- *Affixes*: by spawn weight against the monster's tags plus `default` and `magic` / `rare` (the first matching tag
  decides), at most the monster's level, a family once; how many is the area's (wave 66), else magic 1–2 (at most
  one prefix and one suffix), rare 2–4 (at most three of each). A mod with a buff, a granted skill, an on-death monster, no stats or a stat that needs a
  system the server lacks (`Poe2MonsterRarity.NeedsSystem`: the ghost of Last Gasp, the immunity pulse, damage moved to
  the pack) does not roll. Since every rollable mod is a suffix, a magic monster has one affix and a rare up to three.
- *Applied* (`Poe2MonsterRarity.With`): life × (1 + monster_life_+%_final_from_rarity) × (1 + maximum_life_+%);
  the attack's damage × (1 + damage_+% + physical_damage_+%) × (1 + monster_rarity_damage_+%_final) × (1 + the four
  `non_skill_base_all_damage_%_to_gain_as_*`, added as more of the one-type hit); the attack time and the swing's
  contact ÷ (1 + attack_and_cast_speed_+% + attack_speed_+%); the walk × (1 + base_movement_velocity_+%) on the server
  and as `0xec` to the client; experience × (1 + monster_slain_experience_+%) (a magic Rotting Guard × 3.5, a rare × 5);
  drops rolled 1 + item quantity / 100 times, at most 8 (ours): magic 5, rare 8 (wave 67: the quantity, rarity and
  higher-level gear go into one drop roll instead). Shown but not applied: resistances,
  accuracy, evasion and armour ratios, critical chance, stun, ailments on hit, hexproof, leech, projectiles, area, life
  regeneration, item rarity, actor scale.

**To check live** (Clearfell; the Gateway logs each magic or rare monster: `rare Gravegnaw (MonsterIncreasedSpeed1, ...)
life N`):
1. The area loads with no "Buffer Underflow": the first magic or rare monster's blob is read through. A stop there
   points at the mod's u8 or the trailing flags byte.
2. A magic monster's name plate is blue with its affix in the name ("Rotting Guard of Fleeting"), a rare's yellow with
   its Words name ("Gravegnaw") and its affixes listed; their life bars hold the larger life (life updates `0x1cf`
   reach 0 at the kill).
3. Whether the client draws the champion glow by itself. PoE1 needed hidden buffs (`monster_magic_effect_buff`,
   `monster_rare_effect_buff`); PoE2's Buffs component is still sent empty.
4. A Fleeting monster walks faster and stays on the server's line (`track_monsters.py compare`).
5. A rare kill gives about five times the experience and a heap of drops.

## Wave 66 — magic, rare and unique monsters by the area's own numbers (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. It replaces wave 49's "which packs" rule
(15 % magic, 8 % rare, one rare per 4 packs) with what the game data holds. Code: `Poe2MonsterRarity.AreaRules`,
`PackRarities(upgrade, rules, random)`, `AffixCount(..., rules)`, `Apply(..., rules)`; `Poe2MonsterPacks.Pack`
(`Weight`, `Leader`, `Additional`, `Upgrade`), `Members`, `Place(..., rows)`; `Program.Poe2Rarity.cs`;
`monster_mods.py` (the `areas` of `data/poe2/monster-mods.json`), `monster_varieties.py` (the new pack fields of
`data/poe2/monster-packs.json`). Tests: `MonsterRarityPoe2Tests`, `MonsterPacksPoe2Tests` (fixed seeds, per area).
Run `monster_varieties.py` then `monster_mods.py` again: the packs now place 4 more varieties (UrchinHag1, the two
FungalZombieOneHandSword and the Fungalmancer).
The pack table and its varieties come from the game data for every Act 1 area (`ACT1` in `monster_varieties.py`: the
area's MonsterPacks rows and its Bosses varieties), not only the captured ones, so an area the server generates without
a capture (waves 65, 76) gets its packs: the Gateway places them on the generated walk grid as on a captured one, away
from the arrival and the exits. A pack member whose variety the script cannot write is left out with a log line.

**What is not in the client.** The spawn is the server's. The client has no rarity constant: no GameConstants row,
no `enable_rarity` / `disable_rarity` in any of the 1842 monster `.ot` files (base types of all MonsterVarieties and
their parents), and its only strings on the subject are the stash search keys `map_magic_monsters`,
`map_rare_monsters`, `map_packsize` (`0x142fdac78`..., the waystone properties). `MonsterPackCounts` is empty,
`AdditionalMonstersFromMapStats` is not in the bundles. The Stats table names the server's model:
`map_upgrade_pack_to_magic_%_chance`, `map_upgrade_pack_to_rare_%_chance`, `map_number_of_magic_packs_+%`,
`map_number_of_rare_packs_+%`, `map_additional_rare_in_rare_pack_chance_+%`, `map_magic_pack_size_+%`,
`map_all_monster_packs_magic_and_allow_rare_chance_%`: packs are upgraded to magic or rare by a chance, magic is a
property of the whole pack, a rare pack has a rare (and a base chance, not in the data, of another).

**WorldAreas** (row 736 bytes; the columns are unnamed in the community schema, so the meaning of each is ours, from
how they vary over the 448 rows and from the patch notes):

| Offset | Column | Values | Read as | Confidence |
|---|---|---|---|---|
| `+0x1f6` | `_54` | Riverbank 0, Clearfell 2000, Grelwood 1000, Red Vale 5000, Molten Vault 24000, maps 5000 (Rugosa 7500, Slick 8000) | least magic packs × 1000 | medium |
| `+0x1fa` | `_55` | Riverbank 0, Clearfell 1000, Grelwood 2000, Utzaal 22000, Spires of Deshar 12500, maps 5000 (Rugosa 7500) | least rare monsters × 1000 | medium |
| `+0x297` | `_73` | 0 (G1_1, G1_2), 300, 400, 500 (rest of act 1), 600 (acts 2–4, maps), unclaimed hideout 5000 | each pack's chance to be magic, 1/10000 | medium |
| `+0x29b` | `_74` | 0 to G1_6, 200 G1_7, 300 rest of act 1, 400 acts 2–4, maps, hideout | each pack's chance to have a rare, 1/10000 | medium |
| `+0x262` | `_66` | [0] act 1 start; [95, 5], [55, 45], [24, 76]; G3_9 [0, 92, 8]; maps [100, 25, 8, 2] | weights of 1, 2, 3, ... affixes of a magic monster; [0] = not set | medium |
| `+0x252` | `_65` | Clearfell [0, 70, 30], act 2 [0, 0, 66, 34], act 3 [0, 0, 55, 45] / [0, 5, 95], act 4 [0, 6, 94]; maps [0, 50, 25, 15, 5, 4, 1]; Red Vale [70, 30]; boss arenas, towns [0] | weights of 1, 2, 3, ... affixes of a rare monster | medium |
| `+0x1c8` | `_47` | Riverbank 6000, Clearfell 12000, Grelwood 25000, maps ~40000, hideout 7400 | probably the area's monster amount (not used: the pack count is ours) | low |

Why: the 0.1.1 patch notes say "Unclaimed Hideout Areas now have substantially more Magic Monsters, and fewer Rare
Monsters" (the hideout row has `_73` 5000 against the maps' 600, and a small `_47`), "A number of Maps now contain 50 %
more Magic Monsters / Rare Monsters" (Rugosa 7500 / 7500 against the maps' 5000 / 5000) and "Map areas now contain a
minimum of 3 Rare Monsters" (a per-area minimum: the maps' `_55` is 5 on this build). The affix weights give exactly
poe2wiki's and Fextralife's ranges in the campaign (magic 1–2, rare 2–4), and more in maps ("Atlas passives can
increase this beyond 2–4"); read as counts of monsters instead, `_66` would need a meaning for "0 with 95 %". The
places with none are right: the Riverbank (no magic or rare monsters), towns, trials and boss arenas. The Bosses
column (`Bosses_MonsterVarietiesKeys`, named) lists each area's unique boss; poe2db's life for Beira of the Rotten
Pack, 568 at level 2, is DefaultMonsterStats' 20 × LifeMultiplier 98 % × (1 + MonsterUnique2's 2800 %).

**MonsterPacks** (`+0x39` `_8` and `+0xa6` `_18` unnamed, the rest named):
- `_8`: one weight per WorldAreas entry (Grelwood: werewolf pack 15, prowler 10, sling urchins 5, fungus zombies 5;
  Clearfell's three 1 each), as PoE1's `__col9` ([14](https://github.com/Ehco/LocalExile2/blob/965c2b49796275cbb06e1e192415cb5a9aea9ae3/Agents/docs/protocol/14-monster-packs.md)). High confidence.
- `BossMonsterSpawnChance` / `BossCount` / `BossMonsters`: the pack's leader (Clearfell's imps: a Vile Hag at 75 %).
- `AdditionalMonsters` / `AdditionalCounts`: members every pack of the row has (the imps' second Hag, the werewolves'
  Prowler, the fungus zombies' two swordsmen and two Fungalmancers). Medium: it could also be what only an upgraded
  pack adds; `Game_POE2_PACK_EXTRAS=0` leaves leaders and additional members out.
- `_18`: false on 56 of 1116 rows, the big single monsters, patrols and formations (G1-mudgolem, G1-brambleburrower,
  G2-twoheadedtitan, G3-livingvaalguardpatrol1–4, the expedition elites, the incursion bosses): read as "can be
  magic or rare". Low–medium.

**The rules now** (`Poe2MonsterRarity`, where the area has a row in `monster-mods.json` `areas`, 327 of them):
1. Each pack that can be upgraded rolls once in 10000: below `rareChance` it has a rare, below `rareChance` +
   `magicChance` it is magic.
2. Then normal packs, at random, are made rare until the area has `rareMonsters` rares, and magic until it has
   `magicPacks` magic packs; a fraction is the chance of one more (3.5 → 3 or 4). Never more than the packs; a pack
   none of whose members found a spot does not count.
3. A rare pack's rare is one member at random (ours; wave 49 took the first). A magic pack's members of one variety
   share one roll (ours, after PoE1 3.19.0's "monsters that are the same or very similar will have the same magic
   monster modifier").
4. The affixes: `AffixCount` by the area's weights, and with them no prefix / suffix cap (Rarity.datc64's 1 / 1 and
   3 / 3 are the items'); without them magic 1–2 and rare 2–4 as before. Every rollable monster affix is a suffix, so
   a Clearfell rare has 2 or 3 suffixes now, not 1–3.
5. The area's bosses are unique wherever they are placed (scripted or by the level generation): MonsterUnique1–14,
   life × 29, damage × 0.65, experience × 8.5, no affixes, its own name. `Game_POE2_UNIQUE_BOSSES=0` keeps them normal.
6. The packs: a row by its weight, MinCount–MaxCount members by entry weight, the leader at its chance, the
   additional members.

What it gives, per area (the tests' numbers; 40 packs unless said):

| Area | magic packs | rare monsters | rare affixes |
|---|---|---|---|
| G1_1 The Riverbank | 0 | 0 | — |
| G1_2 Clearfell | 2 | 1 | 2 (70 %), 3 |
| G1_4 The Grelwood | 1.8 on average (≥ 1, 4 % each) | 2 | 2 (20 %), 3 (80 %) |
| G2_1 Vastiri Outskirts | 3.7 (≥ 3.5, 6 % each) | 1.6 (4 % each) | 3 (66 %), 4 |
| maps (MapBluff) | ≥ 5 (6 % each) | ≥ 5 (4 % each) | 2–7, mostly 2–3 |

**Switches.** `Game_POE2_MAGIC_PACKS` / `Game_POE2_RARE_PACKS` (percent): as before where an area has no rules, and
now also replace every area's per-pack chance (the minimums stay). `Game_POE2_RARITY=ours`: wave 49's rule
everywhere. `Game_POE2_UNIQUE_BOSSES=0`, `Game_POE2_PACK_EXTRAS=0`, `Game_POE2_PACKS=0` (no packs) as said.

**Not known:** the base chance of a second rare in a rare pack (0 here), whether the counts are minimums or
additions (minimums here: the 0.1.1 wording), whether a magic pack shares its roll per pack or per instance, the units
of `_47`, what `_14`, `_58`, `_76` / `_77` (one or two foreign rows with percent weights) mean.

**To check live** (the Gateway logs per area `rarity rules: at least 2 magic packs and 1 rares, per pack 0% magic,
0% rare; 2 magic, 1 rare of 20 packs`, then each magic, rare or unique monster):
1. Clearfell: two blue packs and one yellow monster; the Riverbank: none. A rare's name plate lists 2 or 3 affixes.
2. A Vile Hag stands with most imp packs (a second one in 75 %): the Hag's model, AI and attack work (it is new to
   `monster-varieties.json`).
3. The Grelwood's fungus zombie packs bring two swordsmen and two Fungalmancers.
4. Where the level generation places Beira of the Rotten Pack: orange name plate and the boss bar, about 29 × the life
   of a normal one of its level (no "Buffer Underflow" on the rarity-3 blob with no mods).

## Wave 108 — dropping the cursor item, /destroy, and the 2026-11-30 "not framed" sweep (2026-11-30)

Static work on Steam build 26744644, from a live report (gateway.log 18:45:36–18:45:55: an item taken onto the cursor,
then clicks on the ground; the client sent `002B00` nine times and the Gateway dropped each as "not framed"). Code:
`InstanceSessionPoe2.Drop.cs`, `Poe2ClientMessages` (`DropHeldId`, `CommandId`, `LeavingId`, `ShopEventsId`), the
hook in `InstanceSessionPoe2.ClientMessages.cs`, `0x355` moved out of `FixedLengths`; `scripts/re/poe2/cs_sigs.py`.
Tests: `DropHeldPoe2Tests` (9, 11 cases), `ClientMessageCatalogPoe2Tests` (2). The tables are in
[Agents/docs/poe2-client-messages.md](Agents/docs/poe2-client-messages.md) ("What the 2026-11-30 logs showed").

**C→S `0x2b`, drop the cursor item** (vtable `0x1434fb548`, writer `0x141f4c130` "2 1"): u8 route, nothing else.
- Built by `0x140171a00`, the click that lands outside the panels with an item held (its item argument null: the item
  of the cursor inventory, the local player's inventory list entry 12), and by the gem warning's Drop callback
  `0x14019d020` (vtable `0x142f90ed8`). After sending, the client flushes and fires an item-dropped event
  (`0x140190e00`); the item stays on its cursor until the server's inventory change.
- The client's rules (ClientStrings ids in the code are the row + 1, `0x1423cfdc0`):
  - only where WorldAreas PVPType (`+0xed`, `0x142482d70`: none = 5, else row + 1) is 4 or 5;
  - an item with reclaimable cosmetic effects: refused (InGameStateCannotDropCosmetic);
  - in a town (IsTown `+0x14`), a hideout (IsHideout `+0x12a`) or Site of the Chosen (HASH16 `0xb5be`), unless the
    item is a GiftBox (ItemClasses row 89, `0x1425c0b80` = row + 1 = `0x5a`; still not in a hideout): no `0x2b`. A quest
    item gets a red "QuestItem" line; any other the popup "You cannot drop that item here. Destroy it instead?"
    (InGameStateCannotDropInTown, `0x1401726e0`, Keep / Destroy, with the gem and incubator warnings);
  - elsewhere, socketed gems (or fossils, an incubator) ask "Drop item with gem in it?" first; otherwise `0x2b` at once.
- **The server** (ours): the cursor item leaves the cursor (`0xde` on Cursor1, saved through `ItemsChanged`) and lies
  at the player's cell as a WorldItem (`0x2f7`, as monster drops), picked up again by the pickup click (`0x1a5`,
  `BeginPickup`). Nothing held: nothing. In a town it is refused (the client does not send it there; GiftBoxes do not
  exist on our server). Where the official server puts the item is not in the client; the player's cell is PoE1's
  choice (wave 25).

**C→S `0x17`, a generic chat command** (vtable `0x1434fbf50`, writer `0x141f464a0`): u8 route, u8 command (Commands
row + 1), wstr argument (at most 300 characters, 1000 for command `0x36`). The chat box's matcher `0x14211cc30` sends it
for a Commands row with SendsGenericCommandPacket instead of the line (`0x16`); the town popup's Destroy
(`0x1401728f0` → `0x14211e270(session, 9, "")`) sends command 9, Commands row 8 DestroyCursorItem. The server removes
the cursor item (`0xde`). A quest item is kept (the client's popup never offers it; the official answer to a typed
`/destroy` of one is not known). The other commands are framed and get no answer.

**The sweep.** The 15 `gateway*.log` of 2026-11-30 have three "not framed" ids besides `0x2b` and the town portal's
`0xd0` (another wave's):
- "`0x0362` not framed, 868 B dropped" (26 lines, every area change) is the leave message's tail. Wire `0x358`
  (code `0x355`) is written by its vtable's slot 1 `0x141f56400`: u8 route, u16 BE n, n bytes (u16 6 and the 0x360 bytes
  of `0x1411ece60`); live always 871 bytes. It was framed at 3. Now framed whole.
- Wire `0x362` (code `0x35f`), 6–8 bytes after shop purchases (`0362 00 0002 1018`): the shop's UI event log. Its
  builder `0x1406f57b0` is called by the shop's buttons ("Points", "Packs", "PurchasePress" …) with one event byte
  each, buffers them and sends them on event `0x28` (slot 1 `0x141f56bd0`: u8 route, u16 BE n, n bytes), then clears
  the buffer; nothing waits for an answer. Framed and ignored.
- `cs_sigs.py` took the first vtable slot that writes the id; the send helper `0x14212f0f0` calls slot 1. Slot 5 had
  given "2 1 4 1" and "2 1 4 1 1" for the two above (wave 87 and 93's rows), and wrong writers for `0x2a`, `0x55`,
  `0x67`, `0x74`, `0x102`, `0x2c4` and code `0x303` / `0x310`. The script now reads slot 1 and has this build's
  addresses; the unhandled rows of the catalogue were corrected.

**The safety net.** `ClientMessageCatalogPoe2Tests` walks every id the session can frame and fails when one is missing
from the catalogue of `poe2-client-messages.md` or is listed there as "Not handled". It found `0x1a6` / `0x1a7`
(wave 84's, framed and handled, catalogued as not handled), now corrected.

**To check live.**
- Take an item onto the cursor in Clearfell, click the ground: the item leaves the cursor and lies at the character's
  feet with its label; the Gateway logs no "not framed" for `0x002b`. Click it: it is picked up into the inventory.
  Relog: the dropped item is not in the inventory (and not duplicated).
- With a socketed item (a gem in a weapon), the "Drop item with gem in it?" popup, then Drop.
- In Clearfell Encampment: clicking outside the panels with an item held shows "Destroy it instead?"; Destroy sends
  `0017 00 09 0000` and the item is gone; Keep keeps it.
- Change area: no "`0x0362` not framed, 868 B dropped"; buy in the shop: no "`0x0362` not framed, 6–8 B".

## Wave 98 — magic and rare monster modifiers: effects and visuals (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. Code: `Poe2MonsterModEffects.cs` (auras, grounds,
resistances, slow and curse shares, the stun factor), `InstanceSessionPoe2.MonsterMods.cs` (the glow, the aura tick,
trails, grounds on death), `Poe2MonsterRarity.cs` (`ModsOn`, `CanRoll(mod, full)`, `ClientStats`, the new fields),
one-line hooks in `InstanceSessionPoe2.cs`, `.Curses.cs`, `.SpellAilments.cs`, `.Stun.cs`, `.Buffs.cs`;
`scripts/re/poe2/monster_mods.py` now also writes each affix's `monster` (Mods MonsterMetadata) and `aura`
(`{buff, radius, allies}` from its BuffTemplate), additively (an older file still loads). Tests: `MonsterModsPoe2Tests`
(17). **Data:** `data/poe2/monster-mods.json` was regenerated with this script at the merge.

**Before this wave** (waves 49, 66, 67): only plain-stat mods rolled (31 suffixes; every prefix is a buff or a daemon);
the name is Words lists 3 / 4 by the variety's tags (PoE1's scheme; MonsterVarieties has no name columns); the blob is
ObjectMagicProperties (`0x141dd5850`), read through by the client many times live (gateway-prev10, -looktrace5,
-bigmerge, 2026-11-29). The rarity's own mods were rechecked against `Mods.datc64`: all match.
`monster_rarity_damage_+%_final` is 0 for magic and rare, −35 for unique.

**Decoded.**
- *The nameplate* lists the explicit mods' stats through the stat descriptions, as PoE1. PoE2's
  `monster_stat_descriptions.csd` has 33 entries (`hexproof` "[Hexproof]", "Burns Ground on Death", "Chills Ground on
  Death", `monster_slow_potency_+%_final`, the nova and aura texts); the rarity's own mods have no list to go in (PoE2's
  bit 11 is a u32) and are not sent.
- *The prefixes are daemons and buffs.* Grounds on death (MonsterBurning/Chilled/ShockedGroundOnDeath1) name
  `GroundOnDeath/*DaemonParent` (server-only; the client's `*GroundOnDeathParent.ot` holds only the build-up effect);
  their numbers are in GenerationType 3 mods (MonsterGroundFireOnDeath1, row 6969: 3750 %/min of max damage, radius 16,
  6000 ms; MonsterGroundIceOnDeath1, 7087: radius 16, 6000 ms). Trails (`Monster*GroundTrail1`) name the Archnemesis
  walker daemons; no row gives their numbers. Allied auras: MonsterPhysicalDamageAura1 / IncreasedSpeedAura1 /
  EnergyShieldAura1 / ResistanceAura1 → BuffDefinitions 102 / 104 / 107 / 106, AuraRadius 50. Enemy auras (Temporal,
  Hinder, PreventRecovery, FlaskRemoval → 1885, 1407, 110, 1881). Beacons, volatile plants, mana siphon, healing nova
  and the rest are each a `MonsterMods/*` daemon.
- *Visuals.* BuffDefinitions 82 `monster_magic_effect_buff` and 83 `monster_rare_effect_buff` exist as in PoE1, where
  the server adds them. The rare's size is MonsterRare9 `base_actor_scale_+%` 10; the client stat `actor_scale_+%` is
  key `0x77a` (Stats row 1913 + 1).

**Built.**
- *Always on (server only):* resistances on the player's and minions' hits (`MonsterTakenMore` × the mean over the
  hit's types of 1 − resistance, cap 75 + `base_maximum_*`); the rarity's `curse_effect_on_self_+%_final_from_rarity`
  (magic 0.85, rare 0.7, unique 0.5) on the curses, `hexproof` keeps them off; `slow_potency_+%_final_from_rarity` ×
  "of Freedom" on chill and Temporal Chains; the stun threshold × (1 + `stun_threshold_+%`) × (1 +
  `poise_threshold_+%_final_from_rarity`) (Stone Skin 3.5, rare 2.25; `MonsterStunThresholdFactor`, also with wave
  92's bar).
- *Behind `Game_POE2_MONSTER_MODS=1` (off by default):* the pool adds the allied auras, the grounds on death and the
  trails; the glow (`0x1eb` row 82 / 83, infinite, right after creation); a rare's `actor_scale_+%` 10 in its creation
  Stats; the auras every 0.5 s over the allies within AuraRadius (`0x1eb` on entering, `0x1ec` on leaving; physical
  damage, speed, resistances; the ES aura only shows); with `Game_POE2_GROUND_EFFECTS=1` too, the ground at the corpse
  and a trail patch every 0.5 s after 4 cells walked (r 8, 4 s, at most 8, the fire trail 1000 %/min: ours), hurting the
  player through wave 81's grounds.

**To check live** (`Game_POE2_MONSTER_MODS=1`). A magic pack glows blue and a rare gold (if the area load stops, the
buff is the suspect); a rare is 10 % larger; an aura rare's nameplate and the aura on its pack, and the drift of allies
under the speed aura (`track_monsters.py compare`: no stat is sent for it); whether a "Heated" / "of Flames" monster's
nameplate shows a line for a mod with no stats; a fire-resistant rare takes less from fire spells.

**Not done.** Monster energy shield, armour / evasion, accuracy, crits, armour break, leech, projectiles, chains, area
(shown, not applied); the enemy auras and every daemon mod but the grounds; the daemon objects (the grounds' client
build-up art). The ailments on hit against the player came with wave 92's `Game_POE2_PLAYER_AILMENTS` (the
variety's own stats; the mods' `global_poison_on_hit`, `always_ignite` … are not read there).

## Wave 80 — monsters that wait hidden emerge near the player (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. The live symptom: in the Mud Burrow (G1_3) the
larvae appeared out of nowhere (`logs/gateway-crash-siregg.log`, a G1_3 entry with 51 monsters, most of them
HuhuGrubLarvaeEmerge1 and HuhuGrubLarvaeRanged1). The official game drops them from the ceiling or raises them from
their burrows as the player comes near.
Code: `World/Poe2MonsterEmerge.cs`, `InstanceSessionPoe2.Emerge.cs`, two calls in `InstanceSessionPoe2.Monsters.cs`,
`Poe2Monster.Emerge`, `Program.Poe2Emerge.cs` (one line in `Program.Poe2.cs`), `scripts/re/poe2/monster_emerge.py`
(writes `data/poe2/monster-emerge.json`). Tests: `MonsterEmergePoe2Tests` (9).

**What was decoded.**
- *How the client is told a monster waits.* Nothing new on the wire: the creation blob already puts every monster in
  its waiting state (Transitionable 1, every shared state 0). The type's client script hides it:
  - `HuhuGrubLarvaeEmerge.ot`: `Transitionable {}`, `Actor { basic_action = "Emerge" }`, client
    `create_untransitioned = { PlayAnimation( mobile_emerge_01_roof ); PauseAnimation(); DisableRendering(); }` and
    `on_start_Emerge = { EnableRendering(); AddEffectPack( '.../MudGrub/Roof_Fade_In.epk' ); … }`. The larva waits
    invisible on the ceiling and shows only when its Emerge action starts.
  - `HuhuGrubLarvaeRanged.ot`: `define_shared_state = "multistage"`; state 0 freezes it in its burrow (visible),
    state 1 attaches the hole effect, state 2 makes it mobile (server side); `basic_action = "Emerge"`.
  - So the server's job is the emerge *action*. It was never sent: the larva showed only when its first attack
    (`0x1c8`) replaced the paused clip.
- *The emerge action (S→C `0x1c8`).* A basic action, not a skill. The `.ot` key parser `0x141e49e50` looks the name
  up in ActionTypes and pushes the row's HASH16 into the type's `+0x120` list; the Actor adds one skill per entry with
  id HASH16 | `0x20000000` (`0x142198dc0`, corrected 2026-11-30 in "Town portal"; this wave first used PoE1's
  `& 0x3fff`, which names no PoE2 skill). ActionTypes: Emerge HASH16 16641 → skill id **`0x20004101`**; Emerge2 →
  `0x2000239b`; Emerge3 → `0x2000239a`. The server starts it with `InstanceSkillsPoe2.ActionStarted(id, cell, cell, 0x0101, 0x0408)`,
  PoE1's layout, which raised Gravel Eaters live on PoE1 (Agents/docs/protocol/10-chat-and-commands.md §5).
- *The Transitionable update (S→C `0x2f9`).* ClientTransitionable vtable `0x143522078`; creation reader `0x1421908e0`
  (u8: low 7 bits the state, bit 7 a flag); update reader `0x142190700` (u8 target state; it steps the state one at a
  time, running each step's `on_transition` events). `ComponentUpdate(id, transitionableIndex, [2])` is the PoE2 form
  of PoE1's `0x2ba`.
- *Aggro sounds.* In 60+ of the varieties the server writes, the client `on_transition` is the aggro sound
  (`Roll( 1, 2, { PlayEffect( '.../LumberingZombieAggroAudio.ao' ); } )`: Lumbering Drowned, Quill Crabs, Court
  Guards …). The official server evidently steps them 1 → 2 on aggro.
- *Which varieties.* `monster_emerge.py` sorts the 204 varieties of `monster-varieties.json`: 6 emerge (the hidden
  HuhuGrubLarvaeEmerge1; HuhuGrubLarvaeRanged1 lurking in its burrow; the bosses MastodonBoss, MudBurrowerHeadBoss,
  DevourerBossDuoHead (Emerge3) and EzomyteReaperBoss) and 71 aggro. The rule: an untransitioned script (or a shared
  state's `create_state_<s>_0`) with DisableRendering / DisableTargetable / PauseAnimation; the action is the basic
  action whose `on_start_<action>` undoes it, else `Emerge`. `emergeMs` is the clip's last `.ao` event (the roof drop
  567 ms, the burrow 276 ms), a lower bound.
- No pack or variety flag says "emerge" (MonsterPackEntries and MonsterPacks have nothing for it): when a monster rises
  is the official server's AI (`.ais`, not in the client).

**What was built.**
- `Poe2MonsterEmerge` loads the table; the Gateway marks the area's monsters (`Poe2Monster.Emerge`) after the bosses.
- A **hidden** waiting monster counts as dead everywhere (no AI, no target, no hit, not a corpse), like a boss's
  dormant add; a **lurking** one is visible and hittable, and the AI leaves it alone.
- It **rises** when the player comes within 24 cells, or a lurking one when it is hit: `0x1c8` with its emerge skill
  id at its own cell, then `0x2f9` Transitionable → 2, or its StateMachine waiting state at 1 (the ranged larva's
  hole). It is aggroed but busy for max(1 s, emergeMs + 0.3 s), then chases and attacks as any other.
- An **aggro** variety steps its Transitionable to 2 once, the first time it aggroes (its aggro sound).
- A boss its type creates hidden (the Devourer: `create_untransitioned = { DisableRendering(); }`) rises when its fight
  starts (`BossRise`): the emerge action, then the Transitionable at 2 or its waiting state at 1. Without it the boss
  fought with its life bar up and no model (live 2026-12-20). Hidden adds a boss wakes rise the same way.
  A boss whose `.ot` is `immobile` does not walk (`BossScriptPoe2.Immobile`: the Devourer's head and tail).
- **Switches:** on by default; `Game_POE2_EMERGE=0` turns all of it off. `Game_POE2_EMERGE_CELLS` sets the rise
  distance (default 24, as PoE1; ours).

**To check live.**
1. The Mud Burrow's larvae drop from the ceiling with the fade-in effect when the player comes near, and only then.
2. The ranged larvae come out of their burrows (multistage 1) and spit. They are `immobile` until multistage 2 in the
   `.ot`, while the server's AI still chases with them, so the estimate may drift. (With `Game_POE2_MONSTER_SKILLS=1`
   they stay put: wave 96's kit reads the `immobile` flag.)
3. No action end is sent after the clip (the `0x1ca` layout is not decoded). Check that the first chase (`0x64`)
   moves the larva after its emerge.
4. Clearfell's Lumbering Drowned and Quill Crabs play their aggro sound (a 1 in 2 roll).
5. Whether a pack rises together: the 24 cells and rising one by one are ours.

## Wave 85 — monster position sync: bodies, drift, resync and melee reach (2026-11-30)

Static RE and unit tests on Steam build 26744644; nothing seen live yet. The routing round bodies is **off by default**
until it is measured live. Code: `World/MonsterCrowd.cs`, `MonsterWalk` (`Drift`, `Displace`, `Synced`),
`InstanceSessionPoe2.MonsterSync.cs`. Tests: `MonsterSyncPoe2Tests` (11).

**What the client does with a monster's direction move** (the world handler `0x142159130`, case `0x64` at
`0x1421591c2`).
- *Objects in a set are skipped.* In mode 1 the case looks the id up in the set at `+0x610`/`+0x618` of the `+0x78`
  object (`0x142ba2830`) and skips the message when it is found (presumably objects the client drives itself;
  monsters are not in it).
- *Stops* (0, 0), and a move whose cell is already the object's, skip the correction.
- *Under 46 cells* (`dist² < 0x844`, mode 1) it bends the direction, as "Monster positions" in "A later client" says.
- *From 46 cells* (`0x1421593c8`) it hard-sets the object: world = (cell + 0.5) × 250/23, then Positioned
  `0x141de8e70`. **A `0x64` is a hard resync from 46 cells.**
- *The walk is a Move action, not a glide* (`0x141e5e000`): the target is the point 180 units (16.6 cells) ahead
  (`0x1421a36c0`), clamped to the object's constraint box (`0x141e5e970`); it builds the Actor's Move action (skill
  `0x20002909`, `0x141e97870`) or re-targets the running one; a zero direction ends it (`0x141e54260`).
- *The walk goes on by itself* (Actor tick `0x141e50ec0`, `0x141e516f8`): while the direction is not zero and no action
  runs, the tick starts a new Move from where the object got to. By PoE1's analogy (`0x141e4d890`, 100 expansions,
  other objects as blockers) the client goes round other monsters and the player; that the PoE2 Move calls the same
  pathfinder is inferred, not traced.

**Where the server drifted.**
- *Stacking.* The server's estimates walked through one another; the client's monsters do not. In the live
  `monster-trace` lines a stop under 2 cells from another monster's leg end within 1.5 s happened in 210 of 1403
  nearby pairs (`gateway-crash-siregg.log`) and 208 of 3618 (`gateway-prev19.log`).
- *Lag along the line.* Each detour round a body makes the client lag along the line; the bend does not fix that.
- *Melee reach far too long.* A monster's reach was its MaximumAttackDistance in cells, centre to centre, + 2: a
  Rotting Guard (7) swung from 9 cells. The same number goes to the client as `maximum_attack_distance`, which for the
  player's weapons is in world units (Punch 8 = 0.74 cells).

**What was built.**
- `MonsterCrowd`: bodies are circles of radius (ObjectSize + 1) / 2 cells, at most 3; two monsters keep
  (a + b) / 2 + 1 apart (the spacing `ChaseGoal` already used); the player's radius is 1. `Walkable` blocks the cells
  inside a body within 17 cells of the mover (not the body it chases, not one it already overlaps); `Separate` pushes
  an overlapping estimate out to the other body's edge; `MeleeReach` measures reach between the bodies' edges.
- `MonsterWalk.Drift` bounds the client's distance from the estimate (5 % of every cell walked, plus every push).
- The session: with the crowd on, each tick pushes every walking estimate (bosses excepted) out of the bodies, and a
  chase routes round the near bodies (`GridPath` with the crowd, at most 4000 nodes; a hemmed-in monster falls back to
  the plain route). The melee check uses the monster's fractional estimate.
- A monster that stops with drift at or above `Game_POE2_MONSTER_RESYNC` cells is hard-set with `0x1dd` before its
  action; `ResyncMonsters` is the on-demand form.
- `Game_POE2_TRACE=1` adds `push` and `resync` lines; `track_monsters.py compare` reads them.
- **Switches** (all off by default): `Game_POE2_MONSTER_CROWD=1` turned on the routing round bodies and the
  separation (both since removed: the client draws its monsters overlapping, "Monster bodies on the client"); `Game_POE2_MONSTER_BODY_REACH=1` measures melee reach between body edges in world units (a Rotting
  Guard reaches 4.6 cells instead of 9); `Game_POE2_MONSTER_RESYNC=<cells>` sets the resync drift (0 = never).

No capture of an official PoE2 server exists here. In lockstep (the client's default) every `0x64` places the object,
so each official move is a hard sync; with `patch_position.py` only 46 cells or more snap, which is why the server
keeps the drift bound and the resync.

**To check live** (`patch_position.py`, `Game_POE2_TRACE=1`, `track_monsters.py record` / `compare` in Clearfell's
Rotting Guard packs):
1. `Game_POE2_MONSTER_CROWD=1`: the median and p90 distance fall against the "Monster positions" baseline, and no
   monster freezes in a crowd.
2. `Game_POE2_MONSTER_BODY_REACH=1`: guards walk up to the player before they swing, and the swing connects.
3. `Game_POE2_MONSTER_RESYNC=2`: the teleports before a swing look acceptable, with no client complaint about `0x1dd`.
4. The Gateway's CPU with 20+ chasing monsters.

## Wave 96 — regular monsters with their whole skill set and AI hints (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. Code: `scripts/re/poe2/monster_skills.py` →
`data/poe2/monster-skills.json` (123 monsters, 303 skills; it reads `monster-varieties.json` and `bosses.json`),
`Poe2MonsterSkills.cs` (the table, the kit, the move rules), `InstanceSessionPoe2.MonsterSkills.cs` (the AI), hooks in
`.Monsters.cs` (the kit decides before the generic melee and chase; a kit monster's generic ranged is off),
`InstanceSessionPoe2.cs` (`DamageMonster`: on-death skills), `MonsterObjectPoe2.cs` (`Poe2Monster.Kit`), the Gateway's
`Program.Poe2MonsterSkills.cs`. Tests: `MonsterSkillsPoe2Tests` (10).

**Decoded.**
- *What the data lacks.* MonsterVarieties names an `AISFile` (`HuhuGrubLarvae.ais` …), but no `.ais` is in the Steam
  bundles (steamdump `--list "\.ais$"`: 0), which confirms wave 45; no MonsterSkillsShape or monster AI table exists;
  `SummonedSpecificMonstersOnDeath` has 0 rows. Use rates, kiting and fleeing are not game data. What is: the
  GrantedEffects with their ActiveSkills kinds, CastTime and Animation key; GEPL cooldowns; the stat sets' constant
  stats (ranges, radii, `alternate_minion`, `number_of_monsters_to_summon`, teleport distance, the ground art); GESSPL
  BaseMultiplier and the float spell damage; the Tags (ranged, caster, monster_barely_moves,
  monster_has_on_death_mechanic, monster_summons_adds, raises_dead); the `.ot`'s `Pathfinding { immobile = true }`
  (HuhuGrubLarvaeRanged1 only, freed by `SetImmobile( false )` at `multistage` 2, which the server never sets).
- *Parts.* An effect with no Animation key that is not a melee, charge, dash or curse is fired by another skill (the
  Porcupine Crab's `QuillCrabSpikeBurstEmptyAction` → `QuillCrabSpikeBurst`; the Scarecrow's `DTTScarecrowLeap` →
  `GAScarecrowLeapSlam`); each part goes to the move whose Id shares the most words with it, as wave 89's audit does.
- *On death:* by Id only (`FungusZombieExplodeOnDeath*`, `FungusZombieCausticOnDeath*`), and the Blood Carrier's and
  Blood Cretin's unattached parts through `monster_has_on_death_mechanic`.
- *Summons:* `alternate_minion` is a SummonedSpecificMonsters Id (the Dread Servant's skill 1050 summons
  GraveSkeletonUnarmedStance2 ×3).
- *Monster spell damage:* wave 78's formula with each stat set's effectiveness matches poe2db exactly (the Flesh Larva
  at level 55, HuhuGrubLarvaeMortar: 126.9–190.4, 1.3 s cast, 2.5 s cooldown).

**Built** (behind **`Game_POE2_MONSTER_SKILLS=1`**, off by default).
- *The kit* (`Poe2MonsterSkills.Build`): every skill with level rows goes in the Actor list as id 0x102 + k, as the
  bosses' records; the variety's melee and projectile keep their numbers and their `SkillId` moves with them (the Vile
  Imp has 3 records instead of 2, its melee at 0x103). A move per self-started skill: melee, projectile, mortar (40),
  area (a slam at reach, a spell area at 30 × (1 + %), rains at shot range), dash (10–40 cells), teleport (player
  within 15), summon (40, needs a dormant child), Detonate Dead (a corpse within 10 of the target), curse (30, 8 s
  minimum), action (howls and buffs). Not used: revives, raise-dead, spawn_object, stances, walk_emerge. An attack hits
  for the monster's hit × (1 + BaseMultiplier); a spell by the formula × `Game_POE2_MONSTER_DAMAGE` × the rarity's
  share. The action time is the CastTime unless it is the default 1000 ms (always for a spell); a hit lands at 60 %.
- *The AI*, at each free decision once aggroed: a ready cooldown move (cooldowns start at a random point of their
  first half, so packs do not fire together); else an everyday ranged move when out of melee reach; in reach, an even
  roll between the swing and an alternative; an immobile monster stands; a ranged or caster monster steps 10 cells back
  from a player within max(reach + 4, 35 % of its range), at most every 3 s, and walks to 80 % of its range; a melee
  monster chases as before. Projectiles join wave 45's shots; areas, mortars, detonations and leap landings hit a
  circle (`0x1cd`, then the damage); a leap moves the estimate; a teleport sends `0x1dd`; a summon wakes the nearest
  dormant children; a ground skill lays wave 81's ground (with `Game_POE2_GROUND_EFFECTS=1`); on death each on-death
  skill hits round the corpse after 0.4 s.
- *Gateway:* non-boss monsters with an entry get the kit; each summoner gets count × 2 dormant children (60 per area
  at most).
- **`Game_POE2_MONSTER_DEATH_ACTIONS=1`** (off) also sends the dead monster's `0x1c8` with its death skill (a corpse's
  action is unproven).

No new S→C message: `0x1c8`, `0x1cd`, `0x1cf`, `0x1dd`, `0x2f7`, `0x64`.

**To check live.** 1. The main risk: does the client accept a regular monster's full Actor list on entering
Clearfell, and play the melee at its moved id? 2. The Mud Burrow's ranged larvae stay in their burrow and their mortar
(`0x1c8` 0x103) plays and lands. 3. Whether the client plays the triggered parts itself (the crab's spike burst, the
Arbalest's multishot, the Witch's teleport with and without our `0x1dd`, the Dread Servant's skeletons). 4. The Fungal
Zombie's explosion (`0x1cd` from a corpse), also with `Game_POE2_MONSTER_DEATH_ACTIONS=1`. 5. The kiting distance and
step-back rate (ours).

**Not done; ours.** Use rates, the kite rule, the default radius (12 units), the summon, dash and teleport ranges and
the on-death delay are ours. Not modelled: multi-projectile spreads, cones and lasers (circles), curses on the player
other than Elemental Weakness (the action only), the Vile Hag's revive, the larva's `multistage` 2.

### A monster's timed curse on the player (BOSS-06, 2026-12-24)

Static work and unit tests on Steam build 27491293; not tried live. Code: `Poe2MonsterSkills.CurseOf`,
`InstanceSessionPoe2.MonsterCurses.cs`; tests: `MonsterSkillsPoe2Tests` (`.Curses.cs`). Only a monster with a kit
(`Game_POE2_MONSTER_SKILLS=1`) casts it.

**The data.** Fourteen curse skills belong to monsters. `VoidMageElementalWeakness` (GrantedEffects 1981, the Gemling
Mage, `TheLieutenantMage_`) names every number once: cast 1000 ms, cooldown 8000 ms, `curse_delay_duration_ms` 1500,
`active_skill_base_area_of_effect_radius` 26 (23.9 cells), `base_skill_effect_duration` 8000,
`base_skill_buff_all_elements_resistance_%_to_apply` −30, `spell_maximum_action_distance_+%` −30. Its buff is
BuffDefinitions 87 `curse_elemental_weakness` (one value, `elemental_resistance_%_from_curse`; not CancelOnDeath). Not
applied, their data leaves something open: Ribrattle's Despair, Temporal Chains and Enfeeble (`curse_apply_as_aura`,
`infinite_skill_effect_duration`, no radius) and the Serpent Shaman's Vulnerability (no radius; 4000 ms in the stat set
and 6000 or 8000 ms by level).

**Built.** Cast from up to 21 cells (30 less 30 %) at the player's cell. At the cast's contact (its clip's, else 60 % of
the cast time) the curse is on its way and lands 1.5 s later on a player within the radius (and the areas' slack of 2).
A mage killed, stunned or frozen before the contact curses nobody. For 8 s the fire, cold and lightning resistances are
30 lower, before the cap: under `Game_POE2_COMBAT_RULES=1` for every typed hit and damage over time, without it for the
typed hits of `Game_POE2_PLAYER_AILMENTS`; with neither the hits have no type and the buff is only shown. A repeat
replaces the curse (the time starts again, nothing adds up); the end, a resurrection or another area gives the
resistances back; a pause stops its time.

**Ours.** The curse centred on the player's cell when the cast began, its landing without its caster once cast, and a
repeat's refresh (as the player's own curses, wave 64; the row's MergeMode 6 is not traced). The player's own curse
effect and curse avoidance stats are not read.

**Not placed yet.** No area the server serves places a Gemling Mage: its two packs in G5_11 have a count of 0 (patrols,
their members under AdditionalMonsters), which `monster_varieties.py` leaves out, and `monster_skills.py` writes kits for
Act 1's varieties only. **To check live** once one is placed: the curse's icon and its 8 s on the player's bar, and the
resistances on the character sheet.

## Wave 77 — the Act 2 and Act 3 bosses, scripted on the boss framework (2026-11-29)

The 25 bosses and sub-bosses of the Act 2 and Act 3 story areas, each a `BossScriptPoe2` on wave 75's framework
(`src/GameServer.Core/Protocol/Instance/Bosses/BossesAct2And3.cs`, `RegisterAct2And3Bosses`), behind the
framework's `Game_POE2_BOSSES=1` (off by default). The server serves no Act 2 or Act 3 area yet: the scripts wait for
their areas and are checked by unit tests (`BossesAct2And3Poe2Tests`). Nothing here is seen live. The trials
(Trial of the Sekhemas, Trial of Chaos), Akthi and Anundr (the Khari Crossing, an interlude) and Tavakai (Act 4) are
wave 78's.

**Where the numbers come from (static, build 26744644).**
- The list: WorldAreas Bosses_MonsterVarietiesKeys of the G2_* / G3_* rows, plus two sub-bosses QuestFlags names
  (`G2_3MutewindWomanSpearCorrodedBossKilled`: L'im the Impaler; `G2_4_2LargeEtchedBeetleBossKilled`: the Ninth
  Treasure of Keth) and Iktab (with Ekbab in the Bone Pits, no Bosses entry).
- Life: DefaultMonsterStats.MonsterLife × LifeMultiplier × 29 (the unique rarity's MonsterUnique2,
  monster_life_+%_final_from_rarity 2800). poe2db's Titan Grotto page gives Zalmarath at level 22 26,535 = 305 × 3.00
  × 29; its monster page gives the 915 without the rarity.
- Hit: DefaultMonsterStats.Damage × DamageMultiplier (Zalmarath 129, poe2db "103 to 155" = ±20 % spread), then
  MonsterUnique5's −35 % final and the server's Game_POE2_MONSTER_DAMAGE scale; a move × (1 + its GESSPL
  BaseMultiplier / 10000). An action move (empty_action_*) has no multiplier of its own: the script gives it the
  multiplier of the triggered hit it fires (EAARathbreakerLacerateSlam → GARathbreakerLacerate*: 2.05 ×).
- Spells: a move whose stat set (or its triggered hit's) has spell_minimum/maximum_base_*_damage float stats deals
  wave 78's monster spell damage (float × BaseEffectiveness × (3.885209 + c (L − 1)) × (1 + DamageIncrementalEffectiveness)^(L − 1)
  × (1 + BaseMultiplier / 10000), c = 0.3885 with an incremental, 0.2137 without; no DamageMultiplier). The script
  writes it as `DamageMore` over the attack at the boss's area level (Zalmarath's GSTitanBossMegaBlast at L22: fire
  1.0 × 1.3 × 12.04 × 1.305 = 20.4, 0.158 × his 129 attack). 350 moves get it; B3 checked the formula at L47 to L74
  only, so the Act 2 / Act 3 levels (16 to 45) are extrapolated.
- Telegraphs: the move's `DelaySeconds` is the first gameplay event (contact, else the melee trail's start) of the clips
  the variety's .act gives the effect's Animation key (`monster_varieties.py`'s clip readers), `ActionSeconds` the
  clips' last event (Zalmarath's GSTitanBossMegaBlast: 5.8 s of 8.64 s; Mighty Silverfist's EAAQuadrillaBossSpin 3.62 s).
  0.8 s (ours) where the clips say nothing.
- Moves: the variety's GrantedEffects whose ActiveSkills kind the AI chooses (a GrantedEffectsPerLevel cooldown, the
  basic attack, charges, dashes, teleports, projectiles, summons); the cooldowns are the data's. Summons resolve their
  variety through the skill's `alternate_minion` stat → SummonedSpecificMonsters (BalbalaSpawnClone → BalbalaClone_,
  SSMPerennialKingVolatileBeetle → EtchedBeetles/MediumEtchedBeetleSummon, SSMGiantSnakeBossVomit →
  MarakethSkeletonUnarmedSnakeBossMinion, SSMGiantSnakeBossRagingSpirits → RagingSpirit, SSMDredgeFiendShamanBossZombie*
  → BogCorpse*Summon, SSMQueenOfFilth* → QueenOfFilthAura*, SSMNecroBulletHellOrb* → the soul orbs).
- Lines: NPCTextAudio rows whose NPCs entry is the variety (`Kabala_Summon_*`, `Forgemaster_50Percent_*`,
  `ZarokhBoss_*`, `ViperNapuatzi_Intro_*`); the client plays them from the action (`0x1c8`) through the .ot's
  `on_effect_start_<effect>` / `PlayCharacterAudioEvent`, so the server sends none.
- Item drop delay: the .ot's `monster_delay_item_drops_millis` (Balbala 7500, Rudja 8500, Jamanra the Abomination
  11000, Doryani's Triumph 35000).
- Quest items: QuestItems rows named for the bosses (Balbala's Barya `SanctumKeyQuest`, Kabala Clan Relic
  `MedallionSerpentClan`, Sun Clan Relic `MedallionHyenaClan`, Mastodon Tusks, The Flame Ruby `EyeOfTheTitan`, the
  Chimeral Inscribed Ultimatum `UltimatumKeyQuest`, Silverfist's Book of Specialisation `QuadrillaSkillBook`, The Flame
  Core, the Large Soul Core, Ignagduk's Ghastly Spear `BogWitchBroom`, The Hammer of Kamasa). The table links no item
  to a monster: the pairing is from the Ids and the guides, so the scripts do not drop them yet.

**Not in the bundles.** The .ais (server-side AI) is missing (`TitanBoss.ais` fails to fetch), so the move order and
weights (basic 4, others 2), the area sizes (12 cells for an area attack, 10 for a spell;
GeometryAttack holds the shapes in undecoded columns), the summon counts (the guides' "packs", "about six snakes") and
the phase thresholds (maxroll's act 2 / act 3 boss guides) are ours. Each phase's added GrantedEffects exist on the
variety (the generator checks every name). Life in the table is the unique's (×29) for the boss-bar varieties; L'im and the
Ninth Treasure have no boss bar and are shown without the rarity.

| Boss | Area (level) | Life ×, damage × | Life / hit at the area level | Phases (life ≤) | Kill flag | Quest item |
|---|---|---|---|---|---|---|
| Rathbreaker | G2_1 (16) | 203 %, 281 % | 9,301 / 84 | 60 % Call the Pack | `G2_1RathbreakerBossKilled` | — |
| Balbala, the Traitor | G2_2 (19) | 188 %, 250 % | 12,212 / 88 | — | `G2_2BalbalaKilled` | SanctumKeyQuest |
| Jamanra, the Risen King | G2_3 (20) | 333 %, 375 % | 24,046 / 140 | 25 % Sandstorm | `G2_3PerennialKingHumanBossKilled` | — |
| L'im the Impaler | G2_3 (20) | 230 %, 173 % | 573 / 65 | — | `G2_3MutewindWomanSpearCorrodedBossKilled` | — |
| The Ninth Treasure of Keth | G2_4_2 (22) | 150 %, 227 % | 458 / 94 | — | `G2_4_2LargeEtchedBeetleBossKilled` | — |
| Kabala, Constrictor Queen | G2_4_1 (21) | 266 %, 240 % | 21,291 / 94 | — | `G2_4_1SerpentClanCasterBossKilled` | MedallionSerpentClan |
| Azarian, the Forsaken Son | G2_4_3 (23) | 250 %, 300 % | 24,288 / 130 | — | `G2_4_3ForsakenSonKilled` | MedallionHyenaClan |
| Ekbab, Ancient Steed | G2_5_2 (22) | 200 %, 270 % | 17,690 / 112 | 35 % Iktab slain | `G2_5_2MastodonBossKilled` | MastodonTusks |
| Iktab, the Deathlord | G2_5_2 (22) | 200 %, 208 % | 17,690 / 86 | 35 % Ekbab slain | `—` | — |
| Zalmarath, the Colossus | G2_7 (22) | 300 %, 313 % | 26,535 / 129 | 50 % Decimation, 35 % Constructs | `G2_7TitanBossKilled` | EyeOfTheTitan |
| Tor Gul, the Defiler | G2_9_2 (30) | 300 %, 350 % | 51,591 / 210 | 50 % Raging spirits | `G2_9_2SkeletonSnakeBossKilled` | — |
| Rudja, the Dread Engineer | G2_10_2 (18) | 225 %, 275 % | 13,050 / 92 | 50 % Enraged | `G2_10_2RudjaBossKilled` | — |
| Jamanra, the Abomination | G2_12 (31) | 600 %, 200 % | 110,838 / 125 | 50 % Obsidian Shards, 25 % Obsidian Turbine | `G2_12_2PerennialKingBossKilled` | — |
| Rootdredge | G3_1 (33) | 240 %, 200 % | 50,878 / 136 | — | `G3_1DredgeFiendShamanBossKilled` | — |
| Mighty Silverfist | G3_3 (34) | 250 %, 463 % | 57,275 / 329 | — | `G3_3QuadrillaBossKilled` | QuadrillaSkillBook |
| Xyclucian, the Chimera | G3_5 (36) | 288 %, 250 % | 76,922 / 192 | 75 % High Ground, 50 % High Ground, 25 % High Ground | `—` | UltimatumKeyQuest |
| Blackjaw, the Remnant | G3_6_1 (37) | 263 %, 281 % | 75,889 / 225 | 50 % Enraged slams | `G3_6_1BlackJawKilled` | SoulCoreConsumable |
| Zicoatl, Warden of the Core | G3_6_2 (38) | 288 %, 208 % | 89,700 / 173 | — | `G3_6_2VaalStatueBossKilled` | VaalSoulGem |
| Ignagduk, the Bog Witch | G3_7 (40) | 288 %, 250 % | 104,651 / 225 | 75 % Effigies | `G3_7IgnagdukBogWitchKilled` | BogWitchBroom |
| Mektul, the Forgemaster | G3_9 (41) | 300 %, 250 % | 117,711 / 234 | 50 % Reheat | `G3_9VaalForgeMasterKilled` | VaalForgermasterHammer |
| The Queen of Filth | G3_11 (41) | 288 %, 300 % | 113,003 / 281 | — | `G3_11QueenOfFilthKilled` | — |
| Ketzuli, High Priest of the Sun | G3_12 (42) | 288 %, 250 % | 122,106 / 243 | 66 % Intermission, 33 % Intermission | `G3_12VaalSunWorshipperBossKilled` | — |
| Viper Napuatzi | G3_14 (43) | 288 %, 250 % | 131,795 / 252 | 75 % Arakaali, 50 % Shield wall shrinks | `G3_14ViperNapuatziKilled` | — |
| Doryani, Royal Thaumaturge | G3_17 (45) | 330 %, 300 % | 176,184 / 325 | 50 % Mounts the mech | `—` | — |
| Doryani's Triumph | G3_17 (45) | 420 %, 450 % | 224,234 / 488 | 50 % Flight | `—` | — |

**Moves per boss** (GrantedEffects the AI chooses, cooldown from GrantedEffectsPerLevel; the triggered hits they fire are left out):

- **Rathbreaker** — moves: `MeleeAtAnimationSpeedBoss`, `RathbreakerCharge` (8 s), `GARathbreakerEnrageSlam` (5 s), `EGHyenaDogpileBig`, `GTRathbreakerBossSpawnPack`, `TCRathbreakerDrivebyCharge` (8 s), `EAARathbreakerLacerateSlam` (15 s). Adds: HyenaMonsterBossMinion, HyenaCentaurSpearBossMinion_. open; after the kill spearmen (Sun Clan Scavengers) jump down from the cliffs.
- **Balbala, the Traitor** — moves: `BalbalaTeleportStrike1` (10 s), `BalbalaTeleportStrike2` (10 s), `BalbalaFlickerCloneStrike` (26 s), `BalbalaSpawnClone`, `BalbalaMinionFinisher`, `BalbalaWhirl` (13.5 s), `BalbalaHideAndSeekDisappear` (40 s), `BalbalaTeleportToClone` (6.5 s), `MeleeAtAnimationSpeedBoss`, `BalbalaCloneMelee`, `BalbalaCloneKnifeThrow` (10 s), `BalbalaFlickerCloneStrikeEnd`, `MPSBalbalaCoin` (16 s), `BalbalaGlaiveProjectileLeft` (6 s), `BalbalaGlaiveProjectileRight` (6 s), `EAABalbalaDaggerSummonMultiThrow` (26 s), `BalbalaReverseKnifeFirestorm`, `EAABalbalaCombo` (26 s). Adds: BalbalaClone_. Golden Barya rune: an untouched rune spawns a Shadow of Balbala (BalbalaClone); stepping on it dispels it and she slams it (burning ground). Hide and Seek: she vanishes (state hiding) while poison gas spreads from the centre until found..
- **Jamanra, the Risen King** — moves: `MeleeAtAnimationSpeedBoss`, `DTTPerennialKingDash` (8 s), `GSPerennialKingBigBeam` (12 s), `GAPerennialKingSwordSlam` (32 s), `CTSPerennialKingStance3` (20 s), `DPPerennialKingCorruptionBall` (10 s), `SSMPerennialKingCorruptionTotem`, `TBPerennialKingBall` (10 s), `MAASPerennialKingTripleSlash` (15 s), `SSMPerennialKingVolatileBeetle`, `GTPerennialKingVolatileBeetles`, `MDPerennialKingObsidianBall` (20 s). Adds: PerennialKingCorruptionTotem, MediumEtchedBeetleSummon. Flameblast: the sword thrown into the ground, safe in the small circle around it.
- **L'im the Impaler** — moves: `MeleeAtAnimationSpeedComboTEMP`, `EAAFarudinSpearThrow` (8 s), `GTFarudinSpearArenaLeftElite` (30 s), `GTFarudinSpearCascadeElite` (10 s), `GTFarudinSpearCascadeSlow` (10 s). Adds: none. optional named Faridun Impaler in the Halani Gates; spear arena from both sides (GTFarudinSpearArena*).
- **The Ninth Treasure of Keth** — moves: `MeleeAtAnimationSpeedUniqueWithDirectionalKnockback`, `GSBeetleBossNuke`, `TBBeetleBossLaserFront`, `TBBeetleBossLaserBack`, `TBBeetleBossLaserLeft`, `TBBeetleBossLaserRight`. Adds: LargeEtchedBeetleBossMinion. The Lost City sub-boss (not in the Bosses column; QuestFlags names its kill); Adorned Beetles with it.
- **Kabala, Constrictor Queen** — moves: `MeleeAtAnimationSpeedUnique`, `SerpentClanCurseBoss` (6 s), `DeceleratingProjectileSerpentClanBoss`, `GSSerpentCasterBossSnakeSwarm` (25 s), `GTSerpentClanBossDeceleratingProjectiles` (12 s), `DeceleratingProjectileSerpentClanBossIdleForImpact`, `SerpentClanTailWhip` (8 s), `EASSerpentBossCurseWallNuke` (25 s). Adds: none. Bone Cage (EASSerpentBossCurseWallNuke): she submerges, Bone Walls close all but one entrance, then an arena-wide physical detonation applying Vulnerability (20 s); tail whip grows as life falls.
- **Azarian, the Forsaken Son** — moves: `MeleeAtAnimationSpeedFire`, `ForsakenCyclone` (8 s), `EASForsakenSonDoubleSlam` (10 s), `EASForsakenSonDoubleLacerate` (15 s), `MPWForsakenSonRubbleToss` (6 s), `MPWForsakenSonRubbleTossBreakThings` (20 s). Adds: none. the arena shrinks quickly; burning pitch in the corners.
- **Ekbab, Ancient Steed** — moves: `MeleeAtAnimationSpeed`, `MastodonCharge` (10 s), `MastodonSlam` (3 s), `MastodonAttackLeftTurn` (3.25 s), `MastodonAttackRightTurn` (3.25 s), `MastodonSlamBackTurn` (4.25 s), `MastodonLeftTurn` (3.25 s), `MastodonRightTurn` (3.25 s), `MastodonSlamComboLeftTurn` (3.25 s), `MastodonSlamComboRightTurn` (3.25 s), `MastodonDualSwipe` (3.25 s), `MastodonAttackRightTurnHalf` (3.25 s), `MastodonAttackLeftTurnHalf` (3.25 s). Adds: none. duo with Iktab; killing one empowers the other (shared states mastodondeath / necromancerdeath).
- **Iktab, the Deathlord** — moves: `BoneCultistClusterBurst`, `GTBoneStorm` (12.5 s), `GTBoneStormSingle` (14 s), `GTNecroMeteor` (12 s), `MastodonNecroMeteor`, `TeleportMastodonNecromancerBoss` (6.5 s), `GTNecroLightningMarker` (12 s), `EDSNecroExplodingBall` (22.5 s), `GTNecroMateorEnraged` (14 s), `GTNecroLightningEnraged` (14 s), `SSMNecroBulletHellOrb` (22.5 s), `SSMNecroBulletHellOrbDeath`, `SSMNecroBulletHellOrbVolatile`. Adds: none. after Iktab dies two spheres: a tracking sphere that explodes on contact and a roaming one firing projectiles.
- **Zalmarath, the Colossus** — moves: `MAASTitanBossSwordOuter`, `MAASTitanBossSwordMid`, `MAASTitanBossSwordInner`, `MAASTitanBossArmSweepSlam` (15 s), `MAASTitanBossArmSweepSlamLeft` (15 s), `MAASTitanBossSwordThrustLeft`, `MAASTitanBossSwordThrustMid`, `MAASTitanBossSwordThrustRight`, `MAASTitanBossSwordThrustMidRight`, `EASTitanBossMultiStabLeft` (3 s), `EASTitanBossMultiStabRight` (3 s), `EASTitanBossLaserBeam` (20 s), `EASTitanBossLaserBeamRoof` (30 s), `EASTitanFissueSlam` (12.5 s), `EASTitanSweepEndToIdle`, `EASTitanSweepEndToSlam`, `GSTitanBossMegaBlast` (30 s), `GATitanArmSlam` (8 s), `EGTitanBossSpawnWisps`, `GATitanArmSlam2` (8 s), `GATitanArmSlam3` (8 s), `GATitanBossChiselSlam` (9 s), `MPWTitanBossRockThrow` (10 s), `SOStationaryLaserTarget` (10 s). Adds: TitanBossWisp. the body is immobile (Pathfinding immobile false but movement 0); target the hand; roof falls and fissures.
- **Tor Gul, the Defiler** — moves: `MAASGiantSnakeBossSweepLeft` (12 s), `MAASGiantSnakeBossSweepRight` (12 s), `MAASGiantSnakeBossSweepLeft90` (12 s), `MAASGiantSnakeBossSweepRight90` (12 s), `EASGiantSnakeBossVomit` (22 s), `EASGiantSnakeBossFlameBreathStart` (21 s), `GASkeletonSnakeBossHeadSlam` (12 s), `GTSkeletonSnakeBossSoulerCoasterBarrage` (16 s), `SSMGiantSnakeBossVomit`, `EASGiantSnakeBossFlameBlastTrap` (20 s), `SSMGiantSnakeBossRagingSpirits`, `EAAGiantSnakeBossMultiSlam` (18 s), `GTGiantSnakeBossFlameBlastArena`, `EASGiantSnakeBossBasicSlamLeft90Near` (6 s), `EASGiantSnakeBossBasicSlamRight90Near` (6 s). Adds: MarakethSkeletonUnarmedSnakeBossMinion, RagingSpirit. poison spew raises skeletons (SSMGiantSnakeBossVomit); flame breath over a third of the arena.
- **Rudja, the Dread Engineer** — moves: `MeleeAtAnimationSpeedUnique`, `MPWRudjaGasGrenade` (6.5 s), `MPWRudjaTarGrenade` (6.5 s), `MPWRudjaFlashbang` (3 s), `MPWRudjaExplosiveGrenade` (6.5 s), `EASRudjaFlamethrowerLeft` (12.5 s), `EASRudjaFlamethrowerRight` (12.5 s), `MPWRudjaExplosiveGrenadeUnderhand` (6.5 s), `RudjaDodgeBackward` (3 s), `RudjaDodgeForward` (3 s), `EASRudjaFlameSpin` (40 s), `MPWRudjaExplosiveGrenadeTargetLocationLow` (8 s), `MPWRudjaExplosiveGrenadeTargetLocationHigh` (8 s), `RudjaDodgeLeft` (3 s), `RudjaDodgeRight` (3 s), `EAARudjaEnragedAttacks`, `MAASRudjaEnragedAttacks`. Adds: none. oil ground ignites from the flamethrower; dragging her through an undetonated grenade staggers her.
- **Jamanra, the Abomination** — moves: `GSPerennialKingBasicLightningZap`, `MASPerennialKingSandWhip` (6 s), `EASPerennialKingBeaconBolts` (15 s), `EASPerennialKingLightningSpray` (22.5 s), `EASPerennialKingBeaconOrbitStart` (30 s), `CTS3PerennialKingMultistab` (25 s), `MPWPerennialKingGlassSpearToss` (18 s), `GPAPerennialKingGlassSpearMultiToss` (13 s), `GAPerennialKingGlassSwordSlam` (18 s), `EAAPerennialKingGlassSwordFence` (15 s), `GAPerennialKingAxeCleave` (26 s), `MDPerennialKingObsidianStorm` (32 s), `MDPerennialKingTornado` (35 s), `SOPerennialKingObsidianMinigun` (15 s). Adds: PerennialKingCorpseFriend1. Sandstorm (CTS5PerennialKingSandstorm): hide behind Sekhema Asala's shield; King's Attendants rush the player meanwhile; tornadoes roam (MDPerennialKingTornado).
- **Rootdredge** — moves: `MeleeAtAnimationSpeedUnique`, `EGDredgeFiendBossZombieCall` (22.5 s), `EGDredgeShamanBossDetonateDead` (12.5 s), `GSDredgeShamanBossVolatileDeadSingle` (5 s), `GSDredgeShamanBossVolatileDead` (12.5 s), `GTDredgeFiendShamanBossZombieLeft` (10 s), `GTDredgeFiendShamanBossZombieRight` (10 s), `DredgeFiendShamanBossQuicksand` (6.5 s), `GTDredgeFiendShamanBossZombieBullrush` (10 s), `GTDredgeFiendShamanBossZombieWall` (10 s), `GTDredgeFiendShamanBossZombieCircleOffensive` (12.5 s), `GTDredgeFiendShamanBossZombieCircleDefensive` (12.5 s), `SSMDredgeFiendShamanBossZombieOffense`, `SSMDredgeFiendShamanBossZombieDefense`. Adds: BogCorpseOffensiveSummon, BogCorpseDefensiveSummon. corpses detonate (Detonate Dead); Volatile Curse marks the zombies.
- **Mighty Silverfist** — moves: `MeleeAtAnimationSpeedUnique`, `EAAQuadrillaBossCleaveLeft` (6.5 s), `EAAQuadrillaBossCleaveRight` (6.5 s), `EAAQuadrillaBossSpin` (16 s), `EAAQuadrillaBossSlam` (12 s), `DTTQuadrillaCommandoRoll` (8 s). Adds: none. open jungle arena. Reward: Book of Specialisation: 2 weapon set passive points.
- **Xyclucian, the Chimera** — moves: `MeleeAtAnimationSpeedUnique`, `GAChimeraBossGroundslam` (10 s), `DTTChimeraBossLeap` (9 s), `MPSChimeraWetlandsBossLightningBreath` (20 s), `MPSChimeraWetlandsBossChaosSpray` (20 s), `MPSChimeraWetlandsBossChaosSprayPillar` (20 s), `GSChimeraWetlandsBossFrostBreath` (20 s), `GSChimeraWetlandsBossFireSpray` (15 s), `MPSChimeraWetlandsBossFireball` (15 s), `MPSChimeraWetlandsBossFireballPillar`, `EASChimeraWetlandsBossDragonBreath` (20 s), `EAAChimeraBossForwardDash180` (7 s), `EAAChimeraBossWindBlast180` (10 s), `EAAChimeraBossDodgeBackwards` (5 s), `CTS5ChimeraBossGroundToOffscreen` (18 s), `CTS5ChimeraBossPillarToOffscreen` (10 s), `CTS3ChimeraBossOffScreenToPillar`. Adds: none. stone pillars block most ranged attacks.
- **Blackjaw, the Remnant** — moves: `MeleeAtAnimationSpeedFire`, `GABlackJawSlam` (8 s), `CTS4BlackJaw` (18 s), `EAABlackJawTripleSlam` (16 s), `DTTBlackJawLeap` (10 s), `EASBlackJawFireBreathLacerate` (16 s), `EASBlackJawFireBreathSpin` (14 s), `EASBlackJawFireBreathR` (8 s), `EASBlackJawFireBreathL` (8 s), `GABlackJawSlamFire` (8 s). Adds: none. braziers blaze (EGBlackJawBrasierBlaze).
- **Zicoatl, Warden of the Core** — moves: `MeleeAtAnimationSpeedUniqueDoNotFaceTarget`, `MeleeAtAnimationSpeedUniqueDoNotFaceTargetOffhand`, `EASVaalStatueBossSnakeBarrage` (8 s), `EASVaalBossStatueLaserCrisCross` (11 s), `EGVaalStatueBossWallToBallLasers` (16 s), `MDVaalBossStatueFrontToBack` (11 s), `MDVaalBossStatueFocusExplosion` (11 s), `MDVaalBossStatueLeftRightCombo` (11 s), `MDVaalBossStatueBallLightning` (8 s), `GSVaalStatueBossTriangleSlam` (16 s). Adds: none. lightning fonts around the room arc to each other and fire lasers at the boss (Lightning Conduit, Arcing Surge).
- **Ignagduk, the Bog Witch** — moves: `GSIgnagdukBoneBlast`, `GTIgnagdukSpikeCascadeLeft` (15 s), `GTIgnagdukSpikeCascadeRight` (15 s), `GTIgnagdukBoneWall1` (12.5 s), `GTIgnagdukBoneWall2` (12.5 s), `GTIgnagdukBoneWall3` (12.5 s), `DTTIgnagdukBogWitchDashBone` (6 s), `GTIgnagdukBoneBlast` (17.5 s), `TCIgnadukBroomChargeNoEnd` (20 s), `TCIgnadukBroomChargeNoStartNoEnd`, `TCIgnadukBroomChargeNoStart`, `TCIgnadukBroomChargeCrash`, `TCIgnadukBroomChargeIntro` (20 s), `MPSIgnagdukBigFireProj` (5 s), `MPSIgnagdukBigFireProj2` (5 s), `EASIgnagdukFirewall` (15 s), `GPSIgnagdukFireSpray` (20 s), `GTIgnagdukFireSuck` (17.5 s), `DTTIgnagdukBogWitchDashFlame` (3 s), `EASIgnagdukBossFireWave` (15 s), `GSIgnagdukFlamethrower` (20 s), `GTIgnagdukBoneSpearArc` (8 s), `EASIgnagdukArenaBoneSpearSummon` (15 s). Adds: none. bone clusters; two effigies send flame walls across the arena. Reward: +30 Spirit (guide).
- **Mektul, the Forgemaster** — moves: `MeleeAtAnimationSpeedBoss`, `DTTForgeBossLeap` (8 s), `EASForgeBossBrandExplosion` (22.5 s), `EAAVolcanicFissure` (12 s), `GTVaalForgeBossSunder1` (15 s), `DTTForgeBossLeapLava`, `MDForgeBossWaves1`, `MDForgeBossWaves2`, `MDForgeBossWaves3`, `MDForgeBossWaves4`, `SOFissureSlamSpike` (10 s), `EGDetonateWarcry` (12 s). Adds: none. timer: molten gold covers the aqueduct in under 4 minutes; stalagmites explode as the gold nears or on his warcry.
- **The Queen of Filth** — moves: `MeleeAtAnimationSpeedUnique`, `GSAntiAttackDebuff` (8 s), `GSAntiCasterDebuff` (8 s), `GSAntiMinionDebuff` (8 s), `EASSummonSpecificInbreds` (25 s), `GPSQueenOfFilthCorpseBall` (30 s), `EASQueenOfFilthDoubleSlam` (15 s), `EASQueenOfFilthRollSlam` (15 s), `GAQueenOfFilthOverheadSlam` (1 s), `SSMQueenOfFilthVulnerability` (12 s), `SSMQueenOfFilthEnfeeble` (12 s), `MAASQueenOfFilthCombo` (8 s), `SSMQueenOfFilthTempChains` (12 s). Adds: AnchoriteFlathead, QueenOfFilthAuraVulnerability, QueenOfFilthAuraEnfeeble, QueenOfFilthAuraTempChains. mushroom patches creep and chain-explode; Family Meeting summons flatheads.
- **Ketzuli, High Priest of the Sun** — moves: `MPSSunWorshipperBasicProj`, `SunWorshipperFireLaser` (30 s), `EASSunWorshipperSummonSuns` (30 s), `EASSunWorshipperSummonSunWall`, `CTS3SunWorshipperEnrageDash` (22 s), `DTTSunWorshipperEnrageDash`, `SGLSunWorshipperEyeLaser` (18 s), `GPSSunWorshipperStarSwarm` (20 s), `EASSunWorshipperSummonNeutronStar` (5 s), `EASSunWorshipperSummonOrbitSun` (5 s), `EASSunWorshipperDodgeForwards` (4 s), `EASSunWorshipperDodgeBackwards` (5 s), `EASSunWorshipperDodgeLeft` (5 s), `EASSunWorshipperDodgeRight` (5 s), `EASSunWorshipperDodgeForwardsShort` (5 s). Adds: SunWorshipperBossBlackhole, SunWorshipperBossSunWall. black hole suns slow the player the closer they are.
- **Viper Napuatzi** — moves: `MeleeAtAnimationSpeedBoss`, `GSViperNapuatziSpinSlam` (15 s), `EGViperNapuatziSnakeSacrifice` (30 s), `ViperNapuatziSnakeSpark`, `EASViperNapuatziCrissCrossCascade` (40 s), `MAASViperNapuatziCombo` (7 s), `MAASViperNapuatziSerpentStrike` (40 s), `ViperNapuatziLightningSpear` (10 s), `EASViperNapuatziProjectileBarrage` (17.5 s), `EASViperNapuatziSnakeRelease` (15 s), `MAASViperNapuatziCombo2` (7 s), `MAASViperNapuatziStepThrust` (5 s), `MAASViperNapuatziStepSwipes` (5 s), `MAASViperNapuatziDashThrust` (5 s), `MPSViperNapuatziPoisonSpray`, `EASViperNapuatziDashForward` (5 s), `EASViperNapuatziDashBackward` (5 s), `EASViperNapuatziDashLeft` (5 s), `EASViperNapuatziDashRight` (5 s), `MAASViperNapuatziJumpStab` (5 s), `MAASViperNapuatziJumpStabMoving` (5 s), `MAASViperNapuatziStepSweep` (5 s). Adds: ViperLegionnaireShieldNapuatzi, ViperNapuatziSnakeMinion. shield guard wall around the arena; Arakaali's Sting poisons the guards, a side-to-side wave shrinks the arena; stragglers remain after her death.
- **Doryani, Royal Thaumaturge** — moves: `GSDoryaniHumanBossBasicLightningZap`, `MPSDoryaniHumanBossCrystalTossLeft` (12 s), `MPSDoryaniHumanBossCrystalTossRight` (12 s), `EASDoryaniHumanBossMultiLightningZap` (50 s), `GSDoryaniHumanBossLightningClap` (25 s), `SODoryaniHumanBossSolarOrb` (8 s), `MPSDoryaniHumanBossFireballPrimary` (4.5 s), `EDSDoryaniHumanBossFlameblast` (12 s), `EDSDoryaniHumanBossFlameblastSelf` (20 s), `GSDoryaniHumanBossBeamBlast` (12.5 s), `EASDoryaniHumanBossCrystalTraps` (28 s), `EASDoryaniHumanBossActivateMechanism` (40 s), `DTTDoryaniHumanBossJumpAround` (15 s), `DTTDoryaniHumanBossJumpToArenaMiddle`, `CGEDoryaniIonCannon` (20 s), `GTDoryaniLightningStorm` (20 s), `DTTDoryaniHumanBossDeathJumpShort`, `DTTDoryaniHumanBossDeathJumpMedium`, `DTTDoryaniHumanBossDeathJumpLong`. Adds: none. crystal traps (Soul Trap), Price of Progress altar beams.
- **Doryani's Triumph** — moves: `MeleeAtAnimationSpeedUnique`, `GADoryaniCrabBodySlam` (35 s), `EDADoryaniCrabClawSlam` (20 s), `GSDoryaniCrabBrazierSlam` (15 s), `GSDoryaniCrabDiscoLazer` (35 s), `GSDoryaniCrabFlamethrower` (35 s), `GSDoryaniCrabFlamethrower90Right` (35 s), `GSDoryaniCrabFlamethrowerCorrupt` (35 s), `GSDoryaniCrabFrostLaser` (40 s), `GSDoryaniCrabFrostLaser90Left` (40 s), `GSDoryaniCrabFrostLaserCorrupt` (40 s), `EAADoryaniCrabLegToss` (27.5 s), `MASDoryaniCrabSweep180` (15 s), `EASDoryaniCrabLightningCage` (45 s), `EAADoryaniCrabComboSlam` (32.5 s), `EASDoryaniCrabExplode` (40 s), `EASDoryaniCrabPlatformDetach` (50 s). Adds: none. pylons (state pylons_active); orbital strike lasers from the detached legs.

**Approximations to replace.**
- Ekbab and Iktab: killing one empowers the other; the framework has no partner hook yet, so each enters its
  empowered phase at 35 % of its own life.
- Mektul's four-minute molten gold, Kabala's Bone Cage walls, Viper Napuatzi's shrinking shield wall, Xyclucian's
  pillars and Zicoatl's fonts are arena objects the server does not place: only the boss's own moves run.
- Doryani mounts Doryani's Triumph at 50 %: the script hands over to the mech (`NextVariety`, `HandOver`).

**Next.** The areas themselves (levels, exits, the boss rooms' `mapboss` points); then live: each boss's `0x1c8`
actions against the client's animations, the telegraph timings (the clips' contact events), the area shapes from
GeometryAttack, the quest item drops, and the lines.

## Wave 51 — minions: the monsters fight them, the gem's stats, engagement (2026-11-29)

Unearth's Bone Crawlers (`InstanceSessionPoe2.Minions.cs`) were raised, fought and followed the player live, but the
monsters only ever went for the player, the minions were at the player's level with our limit (5) and time, and they
were sometimes slow to engage. Built (unit tests in `MinionsPoe2Tests`; not yet seen live):
- *Monsters fight minions.* At each decision a monster goes for whoever hit it in the last 4 s (the player, or the
  minion whose hit `Provoke` records), else the nearest of the player and the live minions (its target counts 3 cells
  nearer, so that it does not swap between two). A minion in its aggro range wakes it as the player does. The chase,
  the swing (`0x1c8` with the minion's id as the target object, at the minion's cell) and the hit work as on the player;
  the hit takes the minion's life (`0x1cf` on the minion) and at 0 the minion dies as at the end of its time (life 0
  plays the death, the body stays raisable). The swing's target is kept from its start (`SwingTarget`), so a hit lands
  on whom it was aimed at. A minion's life is its type's (DefaultMonsterStats life × the variety's LifeMultiplier 35 at
  the minion's level: 7 at level 2); PlayerMinionIntrinsicStats has no life stat (only `global_always_hit`, crit,
  stun duration).
- *The gem's stats.* `gems.py` writes, for an effect with a MinionType, per gem level: `minionLevel` from
  MinionGemLevelScaling (the minion's level is twice the gem's: 2 at gem level 1, 40 at 20), `minionLimit` from the
  level's `base_` + the MinionType's LimitStat (SkeletalConstruct: `number_of_skeletal_constructs_allowed`; Unearth
  8 at gem level 1, 20 at 20) and `durationMs` from `base_skill_effect_duration` (Unearth 15000, a constant stat).
  Rerun `gems.py`. The session registers the minion type at each level its socketed minion gems raise it at with the
  area's types (`0x21`; a type registered later is not known to work), made by the Gateway with
  `Poe2Minion(level)` (life and damage at that level, `Poe2Monsters.InArea`). A gem cut since entering raises the
  player's level's minion. Without the values the old ones stay (the player's level, 5, 15 s).
  The damage keeps `Poe2Monsters.DamageScalePercent` (50) as every monster's; Unearth's own spell damage (its cone,
  `spell_minimum_base_physical_damage`) was not dealt then (it is now, see below). `minion_aggro_radius_+%` (300 + 5 per level) is not used: our
  aggro range (40) stays.
- *Engagement.* A monster waking up or starting a swing at the player has every minion without a live target decide
  at once, that monster first (before: at its own next decision, up to 0.1 s later, and only for monsters it ranked
  first). The order of choice is now: the alerting monster, monsters after the player, monsters after a minion or within
  20 cells of the player, any in its aggro range; the nearest of each, its own target counting 3 cells nearer. A
  raised minion waits 0.3 s before it acts, alerted or not.
- *Following.* A minion with no target starts following once more than 10 cells from the player and replans its
  route (`GridPath`, `MonsterWalk`) at every decision until within 5 cells (before: one leg to where the player was,
  then it stood until the player was 10 cells off again). The minions' timers (life, swing, raise) stand still in a pause.

To check live (Witch with Unearth, Clearfell): kill two or three monsters, raise them, let a pack come. Expect in the
Gateway log `0x1c8` from monsters with the minions' ids as targets and `0x1cf` on the minions; the Bone Crawlers'
death animation at 0 and their bodies raisable again; a monster that a minion hit turning on it even with the player
nearer. The minions should start for a pack as soon as it wakes (not after it has reached the player) and trail the
player at a walk instead of in steps. If the client shows the minion at another level than the server's (its life
bar's maximum), the type's `@level` registration is what to look at. A minion on a client that refuses `0x1cf` below
its maximum would keep full life on screen while the server's goes down.

### Unearth's cone, its corpses, and walking through minions (1.0.1, 2026-12-25)

On a 1.0.1 client Unearth played no spikes and hurt nothing, corpses past the minion limit stayed, casts could freeze the
frames for up to 1.9 s, and the player's own minions blocked the player's way. Addresses are the 1.0.1 exe's.

- *The spikes.* The client draws them (ActionTypes BoneCone, `0x141dbdd40`) from the skill record's stats alone, and a missing
  stat counts as 0: `active_skill_area_of_effect_radius` (`0x42b7`, the length), `bone_cone_angle` (`0x461f`, of 360),
  `unearth_base_cone_speed_multiplier` (`0x471b`) and the base radius (`0x42b6`). `Poe2SkillRecordStats.PlayerAreaStats` adds
  them. Only the 1.0.1 keys were read, so the other builds get none.
- *The hit.* Unearth now goes through the skill engine (`UnearthUse`, `UnearthRelease`): its mana, cast time and the held key, its
  spell damage once on every monster whose body the cone touches, then the raise, which can use what the hit just killed.
- *The corpses.* The cone takes every corpse as far as its hit reaches, and the nearest, up to the limit, become minions.
- *The freeze.* A monster killed on its walk kept walking in the server's estimate. The raise asks for every corpse's cell, which
  made up all its re-paths since the death at once, and the cell was far from the body. Its walk now ends at the death.
- *The way through.* Bit 15 of Positioned's team word is Is Minion. The client lets a walker through a friendly body only when the
  bit differs between the two (`0x1421cce30`, `0x1421cb210`, `0x142104380`), so a minion is created with `0x8000`
  (`MinionTeam`). The Reflection copy is a player object with team 0 and still blocks.

Seen on a 1.0.1 client: the spikes, the damage, the corpses used up, no freeze, and walking through the Bone Crawlers. Tests:
`UnearthPoe2Tests`, `MinionsPoe2Tests`, `MonsterClientPathPoe2Tests`.

### The number of active minions (1.0.1, 2026-12-25)

The client shows how many minions a skill has out, but counts them itself, from the player's list of its own minions in the
Actor. The server never sent that list. Read from the client:

- *Where.* The Actor's update (`0x2f9`, component 9; reader `0x142546a10`) reads the list with flag `0x08`, the skills with
  `0x04`. All little-endian: u8 flags, u32, u32, u16 n, n × 20 bytes (`0x1425403c0`):

  | Field | Sent |
  |---|---|
  | u32 object | the minion |
  | u32 skill | the Actor skill id |
  | u16 action hash | 0; compared for the action `0xebe2` only |
  | u32 MinionType row | below 122: the client uses a row past the table's end without a check and would crash |
  | u8 | 0; 1 plays an event on the minion when its entry goes |
  | u32 entry id | unique, not 0: the minion's object id |
  | u8 change | 0 adds, 1 removes the entry with that id, 2 changes it |

  The two u32 before the count are the manager's +8 and +0xc, sent as its constructor sets them (`0x7fffffff`). The first is
  read for the `skill_eternal_march_*` stats only, no reader of the second was found.
- *What it draws* (`0x140297d20`, `0x14029ba00`). With keyboard and mouse a minion frame beside the buffs: the skill's icon
  and the number of listed minions that exist with life left (`0x140295110`), one per skill and MinionType. When the last is
  gone the frame stays 5 s, crossed out. None in a town. The skill's own icon on the skill bar has the number with the
  gamepad layout only (`0x140e0fda0`).
- *MinionType rows.* Unearth 72 (SkeletalConstruct), Raise Zombie 7, the skeletons 9, the Infernal Hound 59, from the skills'
  GrantedEffects. Raging Spirits' names none: 19 (RagingSpiritMinion) is by the row's name.

`InstanceMinionListPoe2` (the message) and `InstanceSessionPoe2.MinionCount.cs`, for client 1.0.1 only. Once a frame the
server compares its minions with what the client was told and sends the difference, so a raise, the end of a minion's time, a
kill, the limit and a skill switched off need nothing of their own. The player's creation has no list, so a new area starts
from an empty one. A persistent minion leaves the list when it dies and is a new entry when it returns; whether the game's own
server keeps its entry meanwhile is not known.

Seen on a 1.0.1 client with Unearth: the icon and its number. The other minion skills, the limit, a kill and a change of area
are covered by `MinionCountPoe2Tests` only.

## Wave 64 — minion skills, curses and marks, offerings, Spirit, heralds and warcries (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live. Code: `Poe2SkillKinds` (which skill is what),
`InstanceSessionPoe2.MinionSkills.cs`, `.Curses.cs`, `.Buffs.cs`, the minion code of wave 51 (`.Minions.cs`), tests in
`SkillKindsPoe2Tests`. Rerun `gems.py` and `monster_varieties.py`.

- **Which monster a skill summons.** The stat sets name only a `display_minion_monster_type` (Raise Zombie 1, the
  skeletons 2, the hound 8, Raging Spirits 20), and DisplayMinionMonsterType is empty on this build, so the variety is
  the MonsterVarieties row named for the skill: `Zombies/PlayerSummoned/PlayerSummonedZombie_` (Raised Zombie, row 1661),
  `Skeletons/PlayerSummoned/Skeleton{Warrior,Reaver,Brute_,Archer,FrostMage,StormMage_,Arsonist,Cleric_}PlayerSummoned`
  (1653–1660), `Hellhound/HellhoundPlayerSummoned` (1818), `RagingSpirit/RagingSpiritPlayerSummoned` (30).
  `monster_varieties.py` writes all twelve (13 components each, `DiesAfterTime` last, as the Bone Crawler). Their
  attacks: the warriors, reaver, brute, zombie, hound and spirit `melee` (MinionMeleeStep / MinionMelee); the Sniper's
  MinionMeleeBow, the Arsonist's FireBombSkeletonMinion (`fire_grenade`), the mages' frost bolt and arc are their first
  effect, with MaximumAttackDistance 80: the server makes a minion with a distance of 30 or more **ranged** (it attacks
  from up to 40 cells with a clear line; the hit lands after the cast and a flight at 80 cells/s, ours). The Cleric's
  first effect is `add_buff_to_target`: it heals the most hurt minion by twice its damage roll instead (ours).
- **gems.py** writes per level `reservation` (GrantedEffectsPerLevel Reservation: Skeletal Warrior 60, Arsonist 90, Brute
  165, mages 120, heralds 30, Archmage 100), `baseDamage` (the two BaseResolvedValues of a level's
  spell_minimum/maximum_base or secondary_* float stats: Detonate Dead 19–28, Seismic Cry 7–10 at level 1) and `stats`
  (K3_STATS: the durations, radii, curse delay and effects, resummon time, minion counts, offering, herald and warcry
  stats; additional stat sets' constants under the main set's). The minion values (level, limit, duration) are also
  written for an effect without MinionType whose set has `display_minion_monster_type` (Raise Zombie: level 2 at gem
  level 1, 10 allowed, 20 s; Raging Spirits 10 allowed, 5 s), the limit from its `base_number_of_*_allowed`. Loaded as
  `Poe2Gems.Combat.Reservation`, `.BaseMinimum`/`BaseMaximum`, `.Stats` (`Stat(id)`); the tags as `Poe2Gems.Tags(gem)`.
- **Minion types** are registered on entering with the area's, one per (variety, the gem's `minionLevel`), made by the
  Gateway (`MinionOf`, `Poe2Monsters.InArea`). The minion limit now counts per skill.
- **Raise Zombie** takes the clicked corpse or the nearest to the aim within 15 cells (a monster's or a dead minion's),
  spends its mana only then, and raises a zombie 0.4 s later for 20 s (limit 10).
- **Persistent minions** (the Skeletal gems, Summon Infernal Hound): switched on while the Spirit fits (below), they
  summon `skill_desired_amount_override` / `skill_desired_initial_amount` minions (Warriors 2, the others 1) beside the
  player, which never expire, follow and fight as the Bone Crawlers; one that dies comes back after
  `minion_base_resummon_time_ms` (12 s) while the skill stays on (not while the player is dead). Its body stays for
  Unearth. A use of the skill (PoE2's "on Command") sends its minions at the monster nearest the aim for 4 s. The hound
  burns monsters within `infernal_familiar_minion_burn_radius` (25 units) for 20 % of its life per second.
  The minions' own command skills (the Arsonist's detonation, the Reaver's enrage, the Brute's warcry, the Frost Mage's
  shield, the Storm Mage's strike, the Sniper's gas arrow) are not done.
- **The supports of a summoning skill** (SKILL-10; 1.0 data, build 27491293, not seen live) go onto its own minions as
  they are summoned: more or less maximum life, damage dealt and damage taken (`MinionLifeMore`, `MinionDamageMore`,
  `MinionDamageTakenMore`). Each is once on top of the offerings. The client's texts say "Minions from Supported Skills
  deal / take / have X% more …" without naming a kind of damage, so the hound's burn has it too; the Cleric's heal does
  not. In the data these are Feeding Frenzy I / II and Meat Shield I / II, and for life Loyalty and Romira's Requital,
  which only take companions: no skill served so far is one. A minion keeps what it was summoned with; a support put in
  or taken out counts from the next summoning (ours: what the real server does was not found). The variety's definition
  is shared by every skill and stays as it is; only the minion's own copy has the other life. Supports that change the
  minions' own attacks through the skill's minion types (Fire Attunement, Brutality) still do nothing for them.
- **Raging Spirits** (persistent): a fire spell gem the player uses (tags fire and spell, not minion) summons
  `skill_raging_spirits_max_per_action` (2) spirits for 5 s, at most 10; the monsters do not go for them.
- **Offerings** impale the skeleton nearest the aim (it dies and, persistent, comes back): Bone Offering, every minion
  takes `bone_offering_damage_taken_+%_final` (−15 %) for 8 s; Pain Offering, the minions within its radius (60 units)
  deal `pain_offering_damage_+%` (+20 %) more and attack `pain_offering_attack_and_cast_speed_+%` faster; Soul Offering,
  the player's spells +20 % (`PlayerSpellDamageMore`, for the spells' code). The bone spike object is not created; Bone
  Offering's hit threshold shield is not done.
- **Detonate Dead**: the corpse near the aim explodes after `explosion_delay_ms` (400): its level's fire damage plus 5 %
  (`corpse_explosion_monster_life_permillage_physical`) of the corpse's life on the monsters within 26 units.
- **Curses** land after `curse_delay_duration_ms` (1.5 s) on the monsters within the radius (15 units at level 1: 1.4
  cells + 2 slack) up to `skill_curses_cannot_apply_to_targets_above_level`, for `base_skill_effect_duration`; one curse
  per monster (a new one replaces it). Applied: Enfeeble's `base_skill_buff_damage_+%_final_to_apply` (−20 %: the
  monster's hits on the player and the minions), Temporal Chains' `base_skill_debuff_action_speed_+%_final_to_inflict`
  (−40 %: its walk speed and attack times), the resistance curses' `base_skill_buff_*_damage_resistance_%_to_apply`
  (Flammability, Hypothermia, Conductivity −23, Elemental Weakness −40, Despair −35: a hit of that element takes as much
  more, the monsters' own resistances being 0 here). A hit's elements: the gem's tags for the player's skills (GemTags
  0 fire, 1 cold, 2 lightning, 3 chaos, 30 physical), chaos for the wand's bolt, physical otherwise; the minion's kind
  for minions. Vulnerability's armour and the marks' crit and ailment stats have no server counterpart (shown only).
  **Marks** take the clicked monster or the nearest to the aim; one mark of a kind at a time.
- **Spirit** = the player's `base_spirit` (0x3edf, the Spirit Draught's 30) + `spirit` (0x3ee1) stats + `Game_POE2_SPIRIT`.
  Persistent skills switch on in slot order while they fit (checked every 0.5 s, so a gem cut or socketed later too);
  a persistent minion skill reserves Reservation × (minions − `first_X_minions_have_0_base_spirit_reservation`):
  Skeletal Warriors' two are free. A use of a persistent buff toggles it (the client's toggle is not mapped). Each
  change sends `0x1d3` with `spirit` and, on 1.0.1, `spirit_reserved` (0x6f77; free Spirit `0x14265c2f0`). Not
  `spirit_reservation`: that is a skill's own cost, read from the skill record, which has the player's value for a stat it
  lacks. Until 2026-12-26 the player had it, and the dodge roll did not roll with a gem in that reserves Spirit. Spirit gems
  (GemType 2) can now be cut from an uncut spirit gem.
- **Heralds and buffs.** Herald of Ash: a kill with an overkill of at least 20 % of the monster's life burns the
  monsters within 12 units for half the overkill over 3 s (1000 %/min). The other heralds, Archmage, Blink and Ghost
  Dance only reserve and show their buff.
- **Warcries** taunt the monsters within their radius (40 units) and empower the next attacks (their power, normal 1,
  magic 2, rare 5, per `warcry_empowers_per_X_monster_power`, at least one): Infernal Cry's add 30 %; Seismic Cry hits
  the area with its secondary damage at once.
- **Buffs shown** through the skill engine's `ApplyBuff` / `RemoveBuff` (S→C `0x1eb` / `0x1ec`, sent when
  data/poe2/buffs.json has the row; `BuffMessage` / `BuffRemovedMessage` replace them in tests). Buffs used:
  `curse_enfeeble`, `curse_vulnerability`, `curse_temporal_chains`, `curse_{fire,cold,lightning,chaos}_weakness`,
  `curse_elemental_weakness`, `snipers_mark`, `freezing_mark`, `voltaic_mark`, `offering_defensive`,
  `pain_offering_buff`, `soul_offering`, `herald_of_{ash,ice,thunder,agony,blood}`, `archmage_reservation`,
  `blink_reservation`, `ghost_dance`, `infernal_cry`.

To check live (Witch, Clearfell, `Game_POE2_SPIRIT=200`, `Game_POE2_TRACE=1`): cut and socket Skeletal Arsonist and
Raise Zombie (or give them with the test aids). Expect the arsonist created beside the player on entering (`0x2f7` with
team 0), throwing from range at a pack; killed, back 12 s later. Raise Zombie on a corpse: the corpse goes, a zombie
rises. Enfeeble on a pack: after 1.5 s the monsters' hits on the player fall by a fifth (the Gateway log's `0x1cf`). If
the client refuses a minion type (Buffer Underflow on its `0x2f7`), compare its .ot chain with the Bone Crawler's.

## Wave 78 — the bosses from Act 4 on: Act 4, the interludes, the trials, the maps and the pinnacles (2026-11-29)

Static work on Steam build 26744644, on wave 75's boss framework; nothing here has been tried live (no Act 4+,
interlude, trial or map area is served yet). Code: `Poe2BossesLate` (World), `BossesLate.cs`
(`RegisterLateBosses`, Protocol/Instance/Bosses), `scripts/re/poe2/bosses_late.py` (writes
`data/poe2/bosses-late.json`), tests in `BossesLatePoe2Tests.cs`. Without the file no late boss is registered and the
framework's `FromData` default plays them. Everything runs behind wave 75's `Game_POE2_BOSSES=1`. Write the file with
`python scripts/re/poe2/bosses_late.py` (needs `.venv`, the user-local .NET for steamdump and `npm ci` in `Tools/ooz`).

**Scope** (WorldAreas `Bosses_MonsterVarietiesKeys`): the Act 4 rows (11 bosses), the Act 6 rows (the three
interludes, 21 placements), the trials (Sanctum_1..4 and G3_10, filed under acts 2 and 3), and every IsMapArea row with
bosses (119 map placements, 36 pinnacle / league placements); plus, from wave 75's inventory, the two act 3 extras
(Design: the Bodach; Programming_Lite: Xipocado), Tavakai's second and third stages (`KaruiCaptainBoss_2`, `_3`), and
the 223 BossHealthBar varieties in no area's Bosses column (the STANDALONE, CRUEL, boss rush and league copies:
"standalone", no area). 371 varieties, 8354 skills, 2244 lines. The [DNT] Dog Trader of four maps and the BossRush_*
test areas are left out. A variety another wave registered first (an Act 1–3 copy) keeps that wave's script, and one
with no move to pick (the Devourer's trap heads) falls back to the framework's `FromData`.

**What the data gives** (`bosses_late.py`; per boss in `data/poe2/bosses-late.json`):

| Field | From |
|---|---|
| life, damage, experience multipliers, attack time, reach, size, speed, poise, crit, boss bar, damage spread, resistances | MonsterVarieties, MonsterTypes |
| kill flag | MonsterVarieties Questflag → QuestFlags |
| drop and tier mods | Special_Mods / Endgame_Mods with their stats (MonsterUniqueT2Boss / T3Boss, MonsterMapBossT1..3, MonsterMapBossPinnacle) |
| phases' switches, drop delay | the base type's .ot: define_shared_state, set_monster_delay_item_drops_millis |
| moves | every GrantedEffects entry: ActiveSkills id (the kind), Animation key → the .act's clip → the .ao's clip length and first gameplay event, GEPL cooldown and stored uses, each stat set's effectiveness, float damage, shape stats, BaseMultiplier |
| adds | the stat sets' minion stats → SummonedSpecificMonsters Id → MonsterVarieties |
| lines | NPCTextAudio rows whose NPCs entry is the variety (NPCs.Metadata = the variety Id), grouped by move |

**Stripped tables.** MonsterMapBossDifficulty, MonsterMapDifficulty and every `*LifeScalingPerLevel` table (Boss,
Sanctum, SanctumFodder, Breach boss, Abyss boss, Primordial boss, Lake boss) are in the bundles with their rows and
stat columns (`map_hidden_monster_life_+%_final`, `map_hidden_monster_damage_+%_final`, item quantity and rarity,
`ailment_threshold_pluspercent_final_for_map_boss`) but every value is 0; AtlasUberMonsterLifeScalingPerLevel,
UltimatumLifeScalingPerLevel and BossKillEvent are not in the bundles. The map boss scaling is the server's: 0 here,
`Game_POE2_MAP_BOSS_LIFE` / `Game_POE2_MAP_BOSS_DAMAGE` (percent) set one for map placements. It is not 0 live:
poe-vault gives the Arbiter of Ash 5.04 M life, against 14,887 × 9.90 × 29 = 4.27 M from the data (× 1.18).

**The numbers** (`Poe2BossesLate`; checked against poe2db's resolved monster pages):
- *Life*: DefaultMonsterStats life × LifeMultiplier — poe2db's figure, exact for Yama the White (L47 5,526, L65
  17,240) and the Arbiter of Ash (L74 147,381, L68 81,744) — then × 29 for the unique rarity (wave 66).
- *Attack*: DefaultMonsterStats damage × DamageMultiplier ± DamageSpread (Yama L47 315–473, Arbiter L74
  1007–1510), × the move's (1 + BaseMultiplier / 10000) and active_skill_damage_+%_final.
- *Spells* (new; holds for every monster spell skill): a hit's base = the float stat
  (`spell_minimum/maximum_base_<type>_damage`, 0.8 / 1.2) × the stat set's BaseEffectiveness ×
  (3.885209 + c × (L − 1)) × (1 + DamageIncrementalEffectiveness)^(L − 1), with c = 0.3885 when the incremental
  effectiveness is 0.0175 (nearly every boss skill) and 0.2137 when it is 0. No DamageMultiplier. 3.885209 is
  GameConstants `SkillDamageBaseEffectiveness`; its `SkillDamageIncrementalEffectiveness` row reads 0 (stripped), so
  c is fitted: within 0.6 % of poe2db for Yama at L47 (chaos cloud 4.75: 183.6–275.5; eye blast 10; time freeze
  slam 40: 1546–2320; jump projectiles 4) and the Arbiter at L74 and L68 (fireball 1: 91.54–137.3 and 76.52–114.8;
  impact 4.5; donut nuke 200: 18,307–27,461; the pulsing-ball explosion, no incremental: 15.59 and 14.56). A damage
  over time per second = `base_<type>_damage_to_deal_per_minute` × BaseEffectiveness × the same / 3.6 (Soulrend 124.2,
  eye blast 335.6). Confidence: high for c = 0.3885 (three levels, two bosses), medium for 0.2137 (two points).
- *Timing*: GrantedEffects CastTime is 1000 ms for nearly all boss skills; the move is the clip the variety's .act
  gives the skill's Animation key. Its MoveEventType end_time is the clip's length (how long the boss is busy), its
  first StandardEventType among contact, slam, target, fire, projectile, impact, cast, explode, release is when it
  lands (the telegraph's time). Of the first 145 bosses' 3603 skills, 1679 have a length and 966 a landing; the others
  default to 1000 / 500 ms.
  Yama: chaos cloud 3800 / 1400 ms, eye blast 2533 / 400, time freeze 7821 / 1531, Soulrend 2000 / 1568.
- *Range*: an attack's MaximumAttackDistance + `attack_maximum_action_distance_+`; a spell, projectile or summon 50
  cells × (1 + `spell_maximum_action_distance_+%`) (wave 45's base). *Area*: `active_skill_base_area_of_effect_radius`
  ÷ 10.87 when given, else 10 cells (ours), × (1 + `active_skill_area_of_effect_radius_+%_final`).
- *Rewards*: the boss's own mods add item rarity / quantity, experience, the map key chance and a guaranteed rare
  (MonsterMapBossT3: quantity +800 %, rarity +3200 %, experience +9000 %, 25 % key, a rare); the Arbiter sums
  +4800 + 3200 + 9500 % rarity. The .ot's drop delay (Yama 6399 ms, the Arbiter 5500). The unique drop tables are not
  in the bundles.

**Moves and phases.** A move is picked by the AI when it has its own action (an Animation key) and is an attack, a
spell, a projectile, a summon, or a body move (dodge, dash, teleport, stance, plain action) with a cooldown; the
skills without an animation are the hits those trigger. Kinds by ActiveSkills id (`Poe2BossesLate.KindOf`). The
phases are the guides' (poe-vault: Act 4, Ogham / Vastiri / Kriar interludes, Zarokh, the Trialmaster, Xesht, the
Arbiter of Ash), each change matched to the boss's GrantedEffects by id (`Poe2BossesLate.Phases`); a map copy
(`…MAP_`, `…Map`) plays its campaign variety's:

| Boss | Phases (life ≤) |
|---|---|
| The Blind Beast | 75 % Raging Combo |
| Krutog, Lord of Kin | 80 % sulphite eat / vomit / burp |
| Captain Hartlin | 80 % Spirit Barrage |
| Scourge of the Skies | 80 % Blood Spit; 75 % Plagueling, blood mortars |
| Great White One | 85 % Tornado Dive |
| Diamora, Song of Death | 85 % Scream, Water Gun; 70 % Water Bubble; 65 %, 35 % intermissions |
| The Prisoner | 85 % Frost Slam; 50 % spear (the unarmed moves stop; regenerates until a ballista hits); 20 % Blood Tendrils |
| Yama the White | 85 % Retreating Bolts, Leaping Kick; 75 % clones on the pillars; 65 % Premonition |
| Torvian, Hand of the Saviour | 25 % Holy Beam, Axe Bomb |
| Benedictus | 75 % Earth Eruption; 65 % boulders, lightning pillars; 60 % shrunken arena; 40 % lightning beam |
| Tavakai, the Chieftain | 95 % Hulking Slam; 80 % Sunder, Raging Combo; 50 % the Fallen; 15 % the Consumed |
| Siora | 90 % Hide in the Storm; 75 % Chaos Cyclone |
| Oswin | 90 % Bell Smash; 75 % Ice Crash |
| Azmadi | 75 % Zarokh's gift; 60 % Omnislash |
| Lythara | 50 % wisps |
| Rakkar | 70 % Ice Armour |
| Stormgore | 65 % Slam Combo, Leap Slam; 50 % Lightning Frenzy |
| Zelina | 50 % Blood Circle |
| Anundr | 75 % Eruption; 30 % Poison Barrage |
| Zarokh, the Temporal | 60 %, 30 % Time Trial; 50 % temporal traps |
| The Arbiter of Ash | 55 % the sword: the melee set starts, Bullet Hell and the multi-seed stop |
| Xesht, We That Are One | 60 % arm slams, Tul and Esh together |

The other bosses fight in one phase with every picked move (no guide gives numbers; the .ais is not in the bundles).
Weights: the basic attack 4, the rest 2 (ours, as wave 77). The adds a summon move names are registered for the
framework's dormant pre-placement, one per move (the counts are the .ais's).

**Lines.** 1040 NPCTextAudio rows; a move takes the group whose words (less the boss prefix all its groups share)
appear in its effect id (YamaBoss_SoulRend → YamaSoulrend); the fight events by name: Emerge / Approach (engage),
Death / Defeat, Knockdown / HeavyStun, PlayerKill / KillsPlayer. The client plays most of them itself from the .ot's
effect events, so the server sends none in this wave; they are in the data for when a line needs a send.

**Not 1:1, and why.** The move order, the weights and the add counts (the .ais); the map boss and per-content life
scaling (stripped tables); the unique drop tables and the pinnacle rewards (server-side); the area shapes (the
geometry skills' shapes are not decoded); the arena mechanics (Diamora's gaze, the Prisoner's ballistas, Torvian's
mages, Benedictus' mazes, Zarokh's time trial, the Arbiter's seed circles, Tavakai's totems: objects and state
machines the server lacks, kept as phase notes); the partner fights (Sigbert / Godwin, Wulfric / Elswyth: one's
death empowers the other); and the areas themselves (none served yet; bosses whose types carry NPC or
InteractionAction wait for wave 75's creatable list).

**To check live** (once an Act 4 area is served, with `Game_POE2_BOSSES=1`):
1. Yama at L47: life 160,243 (5,526 × 29), the basic attack 205–307 after the unique's −35 %, chaos cloud 120–179
   after it (both before `Game_POE2_MONSTER_DAMAGE`); the cloud lands 1.4 s into its 3.8 s action.
2. Below 85 % Yama starts jumping back (DTTYamaJumpBackwards), below 65 % casts the time stop.
3. A kill sets `G4_4_2YamaKilled` and the drop comes after 6.4 s.

## Wave 89 — boss skill fidelity, boss basic actions, one boss damage scale (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. Everything here runs behind wave 75's
`Game_POE2_BOSSES=1`. Code: `scripts/re/poe2/boss_skill_audit.py`, `scripts/re/poe2/boss_basic_actions.py` (writes
`BossBasicActionsPoe2.Table.cs`), `BossBasicActionsPoe2.cs`, `InstanceSessionPoe2.BossBasicActions.cs`, one-line hooks
in the framework (EnterPhase, ResetBoss, WakeDormant), `Poe2Bosses.DamageScale`, 190 `DamageMore` rewrites in
`BossesAct2And3.cs` and hand fixes in `BossesAct1.cs`. Tests: `BossFidelityPoe2Tests` (9);
`BossesAct2And3Poe2Tests.ActionMovesCarryTheirHitsMultiplier` now expects 2.0 (Rathbreaker's lacerates; the old 2.05
was the charge slash's).

**The moves against the game data.** `boss_skill_audit.py` reads every move of `BossesAct1.cs` and
`BossesAct2And3.cs` (657 moves) and compares it with the GrantedEffects data at the boss's level: the cooldown with
GrantedEffectsPerLevel, the damage with the stat set's BaseMultiplier, BaseEffectiveness, DamageIncrementalEffectiveness
and float damage stats, and the ailment stats. A move's damage comes from the effect itself when it is an attack, has
spell float stats or its own BaseMultiplier; otherwise from the boss's triggered effect that shares the most words with
it (words a third of the boss's effects share do not count). `--fix` rewrites the Act 2/3 `DamageMore` values, each with
its source in a comment.
- *The main error:* wave 77's generator gave every move of a boss the ratio of one spell, so attacks hit at a fraction
  of their damage (Tor Gul's basic sweeps at × 0.161 instead of × 2.0).
- *Act 1 fixes by hand:* the Rust King's skeleton summon 20 s → 3 s (GEPL); the Devourer's epic burrow × 3.0; the
  Brambleghast's vine cascade × 1.25; the Crowbell's leap slam 3.0 → 1.5 (3.0 was the trigger's), its enraged leap
  2.35, slam wave 1.3, bell slam 1.8, enraged double slam 1.25, bell charge 1.4; the King in the Mists' vine cascade
  0.75. The full table of changes, with sources, is in the audit's output.
- *Checked and left:* Asinia's bone storm 8.0, the King's spore bomb 18.75, the Executioner's × 3.3, Candlemass's
  leap × 2.5, Geonor's lacerate × 4, the Hammer Slam × 4.2 and Beira's runes 4.5 are right. Six moves whose word match
  is not trustworthy are kept and listed in the script's `UNSURE` (Jamanra's obsidian ball, Kabala's snake swarm,
  Azarian's double lacerate, Iktab's teleport, Zalmarath's stationary laser, the Abomination's lightning spray). The
  59 "pacing" cooldowns of effects without a GEPL cooldown are the server's AI pacing and are kept.
- *Damage over time only:* Tor Gul's vomit, Xyclucian's dragon breath and Napuatzi's spear ground have only a ground
  damage per minute in the data; their `DamageMore` stays an approximation of the hit. The Devourer's burrow spam and
  goop are left at 1.
- *Ailments are recorded, not applied:* the framework's hits on the player carry no damage type or ailment yet. Each
  move's ailment stats are in the audit's `--json` (Candlemass's ignite, the Putrid Wolf's bleed and freeze,
  Napuatzi's poison, Doryani's shock …).

**Cross-checks.**
- *poe2db, Beira at level 2:* B3's spell formula gives exactly poe2db's ranges (Ice Spear 14.78–22.18, BaseEffectiveness
  4.25; spike explode 15.65–23.48, 4.5; detonate 43.49–65.23, 12.5; wave 3.479–5.218, 1.0). The cast times, cooldowns
  (Ice Shard 6.5 s, wolves 25 s, frost waves 11 s, detonate 10 s), the attack time 1.695 s, the basic attack 11–16 and
  the basic actions (ChangeToStance1 and 2) match too.
- *Path of Building PoE2* (`Data/Spectres.lua`, `Data/Misc.lua`, `Modules/CalcActiveSkill.lua`): the 67 varieties in
  both agree on DamageMultiplier, attack time, DamageSpread and LifeMultiplier, and PoB's `monsterDamageTable` is our
  DefaultMonsterStats Damage. 617 of PoB's 619 monsters set `baseDamageIgnoresAttackSpeed = true` (none false), and
  `CalcActiveSkill.lua` multiplies by the attack time only without it: **monster base damage ignores the attack time**,
  so `Poe2Monsters.AttackOf` is right to leave it out (wave 23's open question). One difference is kept: PoB floors
  the table value before the multiplier, we do not (up to 2 % at level 1).

**Boss basic actions.** ActionTypes has its HASH16 in column 1 (Move 10505 = `0x2909`, as PoE1). The skill id is
`HASH16 & 0x3fff`:

| Action | HASH16 | Skill id |
|---|---|---|
| ChangeToStance1 … 5 | 5831, 5828, 5829, 5826, 5827 | `0x16c7`, `0x16c4`, `0x16c5`, `0x16c2`, `0x16c3` |
| ChangeToStance1Immediate | 7768 | `0x1e58` |
| Emerge, Emerge2, Emerge3 | 16641, 9115, 9114 | `0x0101`, `0x239b`, `0x239a` |
| FollowPath | 54564 | `0x1524` |

None collides with the boss skills (`0x102` + k). The `.ot` `basic_action` lines along the extends chain of the 407 boss
varieties give 238 with stance or emerge actions; they agree with wave 76's hand-made Act 1 list. **Corrected
(2026-11-30, "Town portal"):** the PoE2 Actor has no `& 0x3fff`; `0x142198dc0` sets bit 29 (`0x142198f68`), so the ids
the `0x1c8` must name are HASH16 | `0x20000000` (ChangeToStance1 `0x200016c7`, Emerge `0x20004101`). The table above
gives PoE1's masked ids; the server now sends the bit-29 ones (`BossBasicActionsPoe2.SkillId`,
`Poe2MonsterEmerge.Entry.ActionId`).
- Built: entering phase n plays the phase's `EnterBasicAction`, or ChangeToStance(n+1) when the variety declares it; a
  reset plays ChangeToStance1Immediate, else ChangeToStance1; a woken dormant monster whose type declares Emerge plays
  it. Each is S→C `0x1c8` in place (flags `0x0408`, the action's id, sequence `0xffff`). The Act 1 phases name
  theirs: Beira's phase two, the Miller's enrage, the Executioner's "impatient" and the Crowbell's bell, all
  ChangeToStance2.
- **Switch:** off unless `Game_POE2_BOSS_BASIC_ACTIONS=1` (per session `InstanceSessionPoe2.BossBasicActions`).

**One boss damage scale.** `Poe2Bosses.DamageScale` is the single playability scale on boss hits, attacks and spells
alike. It defaults to the monsters' `DamageScalePercent / 100` (**0.5**), which the bosses took before, so the default
changes nothing. `Game_POE2_BOSS_DAMAGE_SCALE` sets it (`1` or `1.0` for the game's numbers). `BossDamage` and
`BossContextPoe2.Hit` multiply by `HitRescale` (DamageScale over the monsters' scale); `Act1BossScripts.SpellDamage`
takes the scale directly; the late bosses' and Act 2/3's spells are ratios of the hit and follow it.

**To check live.**
1. `Game_POE2_BOSSES=1 Game_POE2_BOSS_BASIC_ACTIONS=1`, Beira at 80 % (G1_2): does the client play the stance change
   from `0x1c8` with skill id `0x16c4`, or reject an id it does not know? Does a reset play ChangeToStance1 (`0x16c7`)?
2. The Devourer's tail and the King's treant woken with Emerge (`0x0101`) rise rather than pop in.
3. `Game_POE2_BOSS_DAMAGE_SCALE=1`: boss hits double against the default, and Beira's Ice Spear hits for about
   9.6–14.4 (poe2db's 14.78–22.18 × the unique's 0.65).

## Wave 43 — sprinting (2026-11-29)

Static work on Steam build 26744644; not tried live yet. Code: `InstanceSessionPoe2.Sprint.cs`,
`DirectionWalk.SetSpeed`, `SprintPoe2Tests`.

Live before: the tutorial says holding Space sprints, but the player kept walking at its normal speed.

**How PoE2 sprints.** There is no sprint skill (no GrantedEffects, ActiveSkills or ActionTypes row) and no sprint
message. Sprinting is a state the server gives:
- *The buff.* BuffDefinitions row 2737 `post_dodge_roll_sprint` (invisible) has Stats `base_move_speed_+%_from_sprint`
  (Stats row 173, client key `0xae`) and `sprint_blend_time_override_ms` (`0x5735`), and GrantedFlags `is_sprinting`
  (row 22341, key `0x5746`). Beside it: `minimum_sprint_period` (grants `must_sprint`, `0x579a`), `sprint_speed_delay`
  (`base_movement_velocity_+%`), `sprint_heavy_stunnable`. None of these names is in the client: the server applies
  them.
- *The numbers.* `Metadata/Characters/Character.ot` Stats: `sprint_movement_speed_+% = 50`,
  `dodge_roll_sprint_minimum_time_ms = 100`, `dodge_roll_sprint_turn_rate = 150`, `sprint_end_stun_linger_duration_ms =
  200`. The stat calculator's `virtual_sprint_movement_speed_+%` (`0x14220aa30`) is `sprint_movement_speed_+%` + the
  per-minion part (`0x65a6` × `0x65a7`), so a player sprints at +50 %.
- *When.* The dodge roll's timeline (`Metadata/Characters/Timelines/base_dodge_roll/base_dodge_roll.atl`,
  `GP_dodge_roll_base_01`) has a gameplay event `sprint_start` at 0.5, after the dodge window (`ActiveDodgeEventType`
  0–0.53). The `.act` has `DodgeRollSprint`, `Sprint`, `SprintEnd` and `SprintEndBonk` animations
  (`base_sprint.atl`).
- *What the client reads.* The C→S `0x63` sender (`0x142122f4d`) sets its last byte from the player's Stats key
  `0x5746` (`0x142123030`, while actor `+0x3e7` is 1). The Actor reads `0x5746` from the current action's stats source
  (`0x141980e30`) when actions start and end (`0x141e5d180`, `0x141e4ef20`, `0x141e50ec0`), and Positioned reads it
  with `dodge_roll_sprint_turn_rate` (`0x141dd9b20`). The speed is still `movement_velocity_+permyriad` (`0xec`,
  `0x141dda660`), which the server sends as the final value ("A later client", "Movement speed").
- *The key.* The client code has the input `use_dodge_roll_no_sprint` (`0x1400462d0`) and the option
  `sprint_continues_with_move_input` (`0x140955c50`), and an action component `SprintComponentClient`
  (`SetupSprint` `0x14141ede0`: animation set-up). The input manager (`0x14017f270`) sends C→S **`0x1ad`** (8 bytes,
  builder `0x14211f3e0`: u8 route, u32 skill id, u8) when a skill's key is let go; `0x1ac` (3 bytes, `0x14211f360`)
  can follow.

**Built.** The session (`InstanceSessionPoe2.Sprint.cs`):
- a dodge roll use (`0x1a5` with the dodge roll's id) starts holding the key. From 0.5 s after it, while the key is held
  and the player walks, the sprint starts: S→C `0x1d3` with the player's whole stat list plus `is_sprinting` 1,
  `base_move_speed_+%_from_sprint` 50 and `0xec` raised by 5000 (+50 %), and the walk estimate goes 1.5 times as
  fast (the player's own movement increase adds: +10 % gives +60 %, 1.6 times the base);
- the sprint ends on `0x1ad` with the dodge roll's id, on `0x1ac` while sprinting, on a stop (`0x63` with 0, 0), on any
  other skill use and at death: `0x1d3` with the stats back (`0x5746` and `0xae` at 0), the walk at its own speed. A
  `0x1ac` before the sprint starts does not take back the hold (it also follows plain clicks);
- `0x1ad` is framed (8 bytes); the `0x64` echo already carries the `0x63`'s sprint byte back.

Not done: the buff itself (S→C `0x1eb` with row 2737; the format is not decoded here), `must_sprint`, the turn rate,
sprint ending on a hit or a heavy stun.

**To check live** (`Game_POE2_TRACE=1`, WASD on):
1. Walk, tap Space: the trace shows `0x1a5` with skill `0x103`; note what follows the release (`01AD 00 00000103 00`,
   `01AC 00`, or nothing) and how soon. A tap must not sprint.
2. Walk and hold Space: about 0.5 s after the `0x1a5` the Gateway sends `0x1d3` to the player. Expected: the Sprint
   animation, about 55 cells/s (`track_player.py`), and the next `0x63` ending in `01` instead of `00`. If the
   client does not sprint, try the buff (`0x1eb`) next; if it sprints but the `0x63` byte stays 0, the flag is read
   from the action's stats, not the player's.
3. Let go of Space while walking: the trace shows the release message and a `0x1d3` back; the walk slows to 37
   cells/s and `0x63` ends in `00` again. With the option `sprint_continues_with_move_input`, note whether the client
   still sends the release.
4. Stand still and hold Space: no sprint until the player walks with it held.

## Wave 44 — selling to the camp vendors (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. Code: `InstanceNpcsPoe2.cs` (the
messages), `InstanceSessionPoe2.Sale.cs` (the session), `Poe2Inventory.cs` (an inventory of manager 1), tests in
`SalePoe2Tests.cs`. The live report was "selling does nothing".

**Which option sells.** NPCTalk's texts (`scripts/re/poe2/dat.py NPCTalk`): BuyItems is **"Buy or Sell items"** and
SellItems is **"Disenchant Items"** (Una's options 21 and 22). PoE2 has one vendor window; its Sell side is PoE1's NPC
sale, the trade with no other party. So "Buy or Sell items" now sends the buy window (wave 41) and then opens the sale
on it; "Disenchant Items" opens the sale alone (for gold, as the disenchant's own reward is not known).

**S→C `0xd9`** (factory case `0x142180fc4`, class size 0x50, reader `0x142167090`): u8 route, u32 BE other (+0x40; 0 =
an NPC sale), u32 BE mine (+0x38), u32 BE theirs (+0x3c), u8 flags (+0x48), wide string name (+0x18), u32 BE NPCs row
(+0x44), u16 BE (+0x4a). The game UI's listener `0x140ff0b50` (registered by `0x140fe08e0`; its struct is the message
+ 0x18) on other = 0: hides the dialogue panels (+0x848, +0x850), plays "SellingItem", shows the vendor sell panel
(+0x880 when `0x140600f40` accepts the NPCs row, else +0x878) and, for a row in range of NPCs.dat (0xbf-byte rows),
gives the NPC to `0x1408f0ed0`. We send `0xffffffff` (no row: the server does not have NPCs.dat; Una is row 283),
flags `0x11` (PoE1's: bit 0 the active trade, for Ctrl + click; bit 4 no mouse-over before Accept) and the name from
the NPC type ("UnaHoodedOneInjured": Una). First the two offers: `0xdf` manager 1, ids `0x410` / `0x411` (a new pair
for each sale in the same window, up to `0x41f`), the main inventory's row 0 (12 × 5) as PoE1's offers.

**S→C `0xda`** (case `0x142180fe4`, the "u8 route, u32, u8" class `0x1434fba00`): u32 BE trade, u8 accepted. The
listener `0x140ff1310` plays "AcceptItem" when accepted and, for trade 0, hides both vendor sell panels.

**C→S** (builders found through the send function `0x14212f0f0`'s callers, ids by the immediate stored at +8):

| Id | Bytes | Sender | Layout | PoE1 |
|---|---|---|---|---|
| `0xd2` | 8 | `0x1421237a0`, the trade window's Cancel `0x140de7e50`, Esc `0x140fef440` (when a vendor sell panel is open) | u8 route, u32 BE trade (0), u8 answer | `0xb1` |
| `0xd3` | 17 | `0x142123800` (a drop of the held item on the offer, `0x140481480`: the held item's +0x47c inventory, +0x480 id), `0x142123910` (Ctrl + click, `0x140476f80`: the grid's +0x6f0, x = y = 0xff) | u8 route, u32 BE inventory, u32 BE item, u16, u8 x, u8 y, u16 (low byte first); writer `0x141f4c450` | `0xb2` |
| `0xd4` | 13 | `0x142123a10` (Shift + click in a grid, `0x140443a10`), `0x140481210` (a click in the offer: inventory 0) | u8 route, u32 BE item, u32 BE inventory, u16; writer `0x141f4c710` | `0xb3` |
| `0xd6` | 13 | `0x140479a60`, `0x140481300` | as `0xd4` (class `0x1434fb628`) | `0xb5` |
| `0xd7` | 7 | Accept, `0x140de7c20` only (flags 0x10 set, 0x04 clear; `[+0x1a8]+0x2185` = 0) | u8 route, u32 BE the revision of theirs (its +0x1e8) | `0xb6` |
| `0xd8` | 5 | the same, once accepted (flag 0x04, not 0x08) | u8 route, u16 0; writer `0x141f47e60` | `0xb7` |

Accept and Cancel live in the trade window class (`0x140de3be0` and `0x140de5cd0` both register `0x140de7e50` as
the button handler); that the vendor sell panel is one of them is taken, not checked.

**The session.** An item from the main inventory or the cursor goes into "Your Offer" (`0xd3`, the cell given when
free, else the first free one; also `0x2a` / `0x2c` naming the offer, and `0xd4` / `0xd6` from an inventory); the
vendor's offer is sent again on each change: the sum of `Poe2Shops.SellPrice` as GoldCoin stacks in its grid.

**The price is the client's own** (static, build 26744644; live 2026-11-29 a Golden Visage showed 330 and paid about 10
under our old rule). With the vendor window open the tooltip (`0x14178ae80`) shows `0x1426fb8e0`:
`max(1, (int)(value × 0.11)) × stack` (GameConstants SellPriceMultiplier), 0 for BaseItemTypes column 25 (GoldCoin, the
`*Gamble` bases) and quest items. The value (`0x1426fb140`): GoldBaseTypePrices Cost of the base (gems: the per-level and
per-quality tables, supports 228); unidentified × 1.5 magic / × 6 rare; identified: + each explicit mod's GoldModPrices
Value + base × BasePricePercent / 100, then × 1 magic / × 2 rare; quality × (100 + q) / 100. Implicits and item level do
not count. `item_types.py` writes `gold` / `unsellable`, `mods.py` each mod's `gold`; rerun both after pulling.
`Poe2Shops.ItemValue` / `SellPrice` follow it.
`0xd4` / `0xd6` on an offered item (inventory 0) takes it back. Accept (`0xd7`, or `0xd2` with a non-zero answer)
adds the gold (`0x2db`, saved through onProgress), the items are gone (onItems), `0xda` accepted; with the buy window
open a new sale opens on it, otherwise the dialogue ends (`0xa3` object 0, as PoE1 needed). Cancel (`0xd2` 0),
Goodbye and any other end of the dialogue put the offered items back in the main inventory (or the cursor) and send
`0xda`. Offered items are saved as main inventory items, so a disconnect mid-sale loses nothing. The revision in
`0xd7` is not checked. Buying (wave 41) is unchanged: its senders on this build match wave 41's reading.

**To check live** (the Gateway's trace of client messages):
1. Una → "Buy or Sell items": the trace shows `00DF`, `00DE`, `00AF`, then `00DF` ×2 and `00D9`; the window shows the
   stock and a sell area. If `0xd9` hides the buy window, or the sell side stays empty, the window may want the sale
   only from a button: note any C→S message a "Sell" tab or button sends.
2. Ctrl + click a flask in the inventory: expect `00D3 00 00000001 <item> 0000 FF FF ....`, the flask in "Your Offer"
   and gold (3 for a Lesser Life Flask) in the vendor's offer. A drag onto the offer: `00D3` with the cursor inventory
   (13) and a cell, or `002C` with inventory `0x410`. A click on the offered item: `00D4 00 <item> 00000000 ....`.
3. Accept: `00D7 00 <revision>`; the gold goes up, the flask is gone, `AcceptItem` plays, the window stays usable.
   Any other id from the Accept button is the real one.
4. Cancel / Esc: `00D2 00 00000000 00`, the flask back in the inventory. A client stop on `0xda` (wave 27 saw one at
   `0x140de0a90` on an empty trade list) means the NPC sale needs a different close.
5. "Disenchant Items": the same window alone, if it opens; what the real disenchant gives is still to find.

## Wave 46 — support gems and the skills' mana cost (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. Code: `InstanceGemsPoe2` (`ReadSocketClick`,
`Supported`, `Skill` with supports, `SavedSupports`), `InstanceSessionPoe2.Gems.cs` (`SocketGem`, `CutSupport`, the
gem items with sockets), `SkillsPoe2.cs` (`SkillSupportPoe2`, the record's supports list), `Poe2Gems` (`Support`,
`EncodeSupport`), `gems.py` (`support`), tests in `GemSupportsPoe2Tests.cs`.

- **The socket panel's messages.** The socket element (`0x140a8aca0` / `0x140a8aed0`, and the gem panel
  `0x140aa4f73`) keeps the item's inventory at `+0x318`, the socket index at `+0x31c` (checked below 6), a second index
  at `+0x328` (−1 normally), and gets the item id from `0x140a88d40`. **C→S `0x39`, take out** (18 bytes; builders
  `0x1421230c0` and, with `+0x328` set, `0x1421232d0`; vtable `0x1434fc8e8`): u8 route, u32 BE inventory, u32 BE item,
  u32 BE socket, u8 the second index (`0xff` without), u16. **C→S `0x38`, put in** (19 bytes; `0x1421231c0` /
  `0x142123350`; vtable `0x1434fbf10`): the same, with a u8 before the second index (the panel's key state bit 15
  from `0x142e9db68`, or 0). Field order is the builders' store order. They have the length and id that wave 31 took for
  the grid moves (this build sends `0x2a` / `0x2c` for those), so the session takes them as socket clicks when the item
  named is a gem of the skill slots and the inventory is the skill slots or one the grid moves do not know.
- **The Sockets component** (reader `0x1425ad0b0`) is PoE1's: u8 (bit 0 / 1 special, count << 2, link groups << 5),
  per socket u8 (colour << 1 | has item) and the item (`0x1421fd410`: u32 type hash, u16 flags, the components), a
  u8 per link group. A skill gem now has **two sockets** (`SupportSocketCount`; PoE2 gems start with two), with
  the supports in them. They were white (4); the 1.0 client needs code 1
  ([1.0 notes](Agents/docs/poe2-1.0.md#support-gem-sockets)).
- **The record's supports** (reader `0x1421991a0`): u8 n × (GEPL reference, u32). Each support is a 0x78-byte element of
  the skill's `+0x158` list, read by the same GEPL reference reader (`0x142696040`: u8, u32 GEPL row, a stat-set
  reference u8 + u32 GESSPL row, one more per AdditionalStatSets entry); the u32 lands at the element's `+0x58`, meaning
  unknown, 0 sent. Brutality I: u8 0, GEPL 19917, u8 0, GESSPL 25133, u32 0.
- **The server.** `0x38` with a support gem held puts it in the empty socket; `0x39` gives it back to the empty cursor.
  The answer: the cursor's `0xde`, the skill slots' `0xde` (the gem item with its sockets, under a new id) and the Actor
  update with the skill again (an added id replaces the skill). Refused, nothing sent: no held support, a skill gem
  held, the same support already in the gem, a full socket, a socket out of range. An uncut support gem is cut (`0x5f`)
  into a support gem in the main inventory. Compatibility (AllowedActiveSkillTypes) is left to the client.
- **What a support does on the server** (`gems.py` writes `support` per support level: GEPL CostMultiplier, the
  combined percent of its unconditional `support_*damage_+%_final` stats, `base_skill_area_of_effect_+%`, its
  `support_*cost_+%_final`): the skill's mana cost × each CostMultiplier (Magnified Area 130, Brutality 120) × each cost
  final (Efficiency −30); each area hit's damage × each more damage (Brutality +25 %, Multishot −35 %); the hits' radii ×
  √(1 + area increase). Rounded half away from zero. Rolling Slam with Brutality: 17 mana, slams at 93.75 % and
  187.5 %.
- **The mana cost shown.** The skill's cost getter `0x141e953b0` reads its stats (`+0x170`: the record's stats list over
  its source) through `0x141e958c0`: `mana_cost` (key `0x2ac2`, Stats row 10945 + 1, virtual), `life_cost` `0x3333`,
  `es_cost` `0x3659`, `rage_cost` `0x3356`, `ward_cost`, the per-minute ones and `divinity_cost`. The record had no cost
  stat, so the bar showed none. A gem skill's record now carries `base_mana_cost` (`0x2ac3`, the level's CostAmounts) and
  `mana_cost` (with the supports), as PoE1's server does; the server spends the same `mana_cost`.
- **Saved** in the `set_gems` list: a support is `row | socket << 16 | level << 20 | slot << 24 | 1 << 31`
  (`Poe2Gems.EncodeSupport`; skill gems never have the top bit). On entering the supports go back in their sockets and
  in the skill's record; a support of an empty slot is dropped.
- **`gems.py` fix.** The mana loop reused `kind`, so 326 skill gems were written with a cost type index as their kind
  and could not be cut. Rerun `gems.py`: 512 skill, 633 support, 43 spirit gems.

To check live (`Game_POE2_TRACE=1`):
1. On entering with a saved gem: no "Buffer Underflow" (the gem item now has two sockets); the gem panel shows two empty
   support sockets; the skill bar and tooltip show the mana cost (Rolling Slam 14). If the cost stays hidden, try
   sending only `mana_cost`, then look for a "can afford" check reading another stat.
2. Cut an uncut support gem (a drop or `Game_POE2_DROP_CHANCE`), pick the support up, click a socket: expect C→S
   `0038 00 <inventory> <gem item> <socket> ..`. The inventory id the panel sends decides whether `IsGemSocket` takes it
   (63 the skill slots, or an unknown one); the reply `0xde`, `0xde`, `0x2f9`; the support shown in the socket and in the
   skill's tooltip, the cost up by its multiplier. A "Buffer Underflow" on the `0x2f9` points at the supports' u32.
3. Take the support out (`0039 ..`): it comes back on the cursor. Relog: the supports are back.

Not done: Jeweller's Orbs (a third to fifth socket), spirit gems. The supports' other stats: wave 46 follow-up below.

## Wave 46 follow-up — what the support gems do, and which skills they support (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. Code: `SupportsPoe2.cs` (`SupportsPoe2`,
`SkillModifiers`), `Poe2Supports.cs` (the data), `InstanceSessionPoe2.Supports.cs` (the hit), `InstanceGemsPoe2`
(`SupportedStats`, `SupportedCombat`, `Skill`), `supports.py`, tests in `SupportsPoe2Tests.cs`.

- **The data.** `scripts/re/poe2/supports.py` writes `data/poe2/supports.json` (633 supports, 556 skill gems), keyed by
  the gem's BaseItemTypes row like gems.json, which `Poe2Gems.Load` reads beside it (`Gem.SupportData`,
  `Gem.SkillData`): per support GrantedEffects AllowedActiveSkillTypes, AddedActiveSkillTypes and
  ExcludedActiveSkillTypes (ActiveSkillType Ids), IgnoreMinionTypes, SkillGems CraftingLevel and Tier, and per level the
  GEPL CostMultiplier and the stats (StatSet constants, the level's additional stats, implicit stats as 1); per skill
  gem ActiveSkills ActiveSkillTypes and MinionActiveSkillTypes and CannotBeSupported. Without the file every support
  is taken and only gems.json's `support` values count (wave 46).
- **Which skill a support supports.** The type lists are postfix expressions (ActiveSkillType rows 72–74 are `OR`,
  `AND`, `NOT`): a type pushes whether the skill has it, any true left passes (Path of Building's
  `doesTypeExpressionMatch`). Allowed empty: any skill (Efficiency); excluded empty: none. The skill's types are its own
  plus the added types of the supports that apply, repeated until none joins; the exclusion sees the support's own
  added types (Unleash excludes `HasSeals AND NOT SupportedByUnleash`). The minion types count for the allowed list
  unless IgnoreMinionTypes (Rapid Attacks takes Unearth for its Bone Crawlers' attacks). Brutality takes Rolling Slam
  and Spark; Controlled Destruction (`Damage Spell AND`) and Rapid Casting take Spark, not Rolling Slam.
- **Refused on the server.** `0x38` with a support the skill cannot take changes nothing (the client refuses it too);
  a saved incompatible support stays in its socket but is not in the record and does nothing.
- **The support's level** is its item's SkillGem i32 (`Poe2Gems.Gem.ItemExperience`): `Gem.SupportLevel` clamps it to
  the support's levels. On this build 630 supports have one level (I / II / III are separate gems), Uncut Support Gem
  (Level n) decides which: the cut is refused for a support whose CraftingLevel is above n, or 0 (lineage supports).
  Act 1's Level 1 cuts 84 supports.
- **What applies** (`SkillModifiers`, from the stat names): cost (GEPL CostMultiplier × `support_*cost_+%_final`),
  "more"/"less" damage (`<head>damage[_x]_+%_final[_y]`: the damage types and the kind of skill from the head —
  Brutality physical, Fire Attunement's cold and lightning, Controlled Destruction spell, Retreat melee; with a
  condition word it applies only to a hit that meets it: Execute's target on low life, ≤ 35 %), damage gained as extra
  (`non_skill_base_all_damage_%_to_gain_as_x`) and converted, no damage of a type (Brutality's no elemental or chaos),
  attack / cast speed (increased and `*skill_speed_+%_final`), projectiles (additional, pierce chance, chains, fork,
  speed), area (increased and more; radius × √), duration, cooldown recovery, the supports' own cooldown (Hourglass),
  limit (Overabundance), ailment chance / effect / duration / never, critical chance, cannot crit, accuracy, Culling
  Strike (Culling Strike I: rare and unique, 10 % / 5 %), life and mana on cull, life and mana leech of the physical
  attack damage, minion damage / damage taken / life / level. The rest goes to `Unapplied` (277 of the 633 supports have
  at least one: buffs a support grants, stun and armour break, charges, seals, combos); every
  stat is in `SkillModifiers.Stats` for the skills' own code.
- **The record and the tooltip.** The client's skill tooltip shows the skill record's stats (it derives none: PoE1's
  server sends final values too), and the server's hits read the same stats (`AttackPoe2.Of`). So the supports' damage
  goes into the hand's stats of the gem's record (`SupportedStats`): the physical min / max through the supports, the
  gained elements as their own min / max (`main_hand_minimum_fire_damage` 0x103 …), the totals the sum, attacks and
  damage per second with the attack speed; the base attack duration stays the weapon's. The record's supports list has
  the compatible supports only. Rolling Slam unarmed (2–8, 1.65/s, 14 mana) with Brutality I and Rapid Attacks I:
  3–10 physical and total, 190 attacks per second × 100, 17 mana. The slams' own multipliers (75 %, 150 %) are not
  touched any more: wave 46 multiplied them by the "more" and would now count it twice.
- **The hit** (`DamageMonsterWith`, for a gem skill's area hits and targeted attacks): the conditional "more" the
  server can judge (target on low life or full life, the player on low life), Culling Strike, the life / mana on cull
  and the leech (given at once, whole points, the fractions kept). The action time takes the supports' speed
  (`Combat.ActionTimeMultiplier`).
- **The skill engine** (`InstanceSessionPoe2.SkillEngine.cs`): its cast takes `SupportedCombat`, then `SupportsCast`
  (a spell's damage through the supports by element in `DamageMore`, the area, the added projectiles), its action time
  the speed, and its `HitMonster` the conditional "more", culling and leech. No support needs its own behaviour for
  these; one that triggers or grants something can still be registered by its GrantedEffects Id.

To check live: socket Brutality I into Rolling Slam; the tooltip's damage and cost should be 3–10 and 17 unarmed (if
the tooltip shows 4–12 or so the client applies the supports itself and `SupportedStats` must go); try Controlled
Destruction on Rolling Slam (refused); Rapid Attacks I: the slams come faster and the tooltip's attacks per second go
up; an Uncut Support Gem (Level 1) offers only level-1 supports in the gem window.

Not done: the projectile, chain, pierce, fork, ailment and duration values are computed but the skills that use them
are K1–K3's; cooldowns (Hourglass, Expanse) are not enforced; of the minion modifiers, the added gem level (the others are
applied since SKILL-10, "The supports of a summoning skill" in wave 64); the supports' granted buffs (Ice Bite, Innervate,
Arcane Surge) and triggers.

## Wave 61 — the skill engine: a behaviour per skill, buffs on the wire (2026-11-29)

Static work and unit tests, not tried live. Code: `SkillEnginePoe2.cs` (`SkillCastPoe2`, `SkillBehaviourPoe2`,
`SupportBehaviourPoe2`, `SkillRegistryPoe2`), `InstanceSessionPoe2.SkillEngine.cs`, `InstanceBuffsPoe2.cs`,
`Poe2Buffs.cs`, `scripts/re/poe2/buffs.py`, `gems.py` (more fields), `SkillEnginePoe2Tests`.

- **Registry.** A skill's behaviour is registered under its ActiveSkills Id (`spark`), else its GrantedEffects Id (a
  weapon's skill: `FireboltPlayer`), in one partial method per category (`RegisterSpellSkills`, `RegisterAttackSkills`,
  `RegisterSpiritSkills`, `RegisterSupportSkills`), each implemented in its own file. A use (`0x1a5`) of such a skill
  goes to the engine before the older paths: its cast (the gem level's data with the supports, the aim relative to the
  player, the action's start and time), the cooldown (GEPL Cooldown, StoredUses one by one) and mana check, the `0x1c8`
  echo, then the behaviour; a held button repeats it when the action ends, a re-aim (`0x1a8`) and the release (`0x1ac`)
  reach it, a move keeps it when it is usable while moving. A skill without a behaviour keeps the older paths.
- **Helpers.** A scheduler (each entry runs with its own time, so a strike after a release is worked out where the
  monsters were then), hits (`0x1cd` and `0x1cf` with the supports' hooks), area, cone and line queries, projectiles
  (flight against the monsters' predicted positions, pierce, chain, an end callback), damage over time, buffs, objects.
  The schedule, the cooldowns and the buffs stand still in a pause.
- **Buffs (`0x1eb` / `0x1ec`).** The world factory is `0x142197070` on this build (`world_sigs.py` still has
  `0x142186c20`). `0x1eb`'s reader `0x141f7a960` is PoE1's add buff (0x1c1) with u16 flags and a u32 skill id in the
  skill association: header, u16 instance, u16 BuffDefinitions row, u32 source, u16 source skill, u16 flags (bit 0
  compact u32 u8 u16; bit 1 f32 duration; bit 7 f32 rate; bit 2 u16 stacks; bit 3 u16 u32 u8; bit 4 u16 visual; bit 5
  u8), a u16 when the row's bool at +0xfe is set, a u32 per GrantedStats entry when its +0x7c bool is set, a u32-counted
  u32 list: the row's Implementation data, which some implementations index at once ("Contagion crash" below).
  `0x1ec` (header, u16 instance) is the Buffs component's removal (traced there). `buffs.py` writes what each row needs.
- **gems.json** gains, per effect, the cast time, ActiveSkillTypes, weapon requirement and stat sets (flags and
  constant stats), and per level the cooldown, stored uses, spirit, attack speed and each stat set's level stats,
  resolved base damage by element, damage over time and BaseMultiplier. Rerun `gems.py` and `buffs.py`.

Open: the cooldown on the skill bar (the record's cooldown u32 is still 0), ground effects' objects, whether `0x1eb`
shows on a monster as a debuff, the element bits of `0x1cd`.

## Wave 50 — the Act 1 quest reward items: Una's Book of Specialisation, used from the inventory (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. Code: `InstanceSessionPoe2.QuestItems.cs`,
`Poe2Quests` (`QuestItem`, `RewardOffer`), `NpcTalk.Offer`, the `0x70` dispatch in `InstanceSessionPoe2.cs`,
`Program.Poe2.cs` (`Game_POE2_QUEST_FLAGS`), `quests.py`, `server_objects.py`, `item_types.py`, tests in
`QuestItemsPoe2Tests.cs`.

- **The use message is C→S `0x70`**, the one the flask bar was taken for in wave 32: u8 route, u32 BE inventory id,
  u32 BE item id (11 bytes). The C→S catalogue on this build (`cs_sigs.py` with the send function `0x14212f0f0`, htons
  import `0x142e9dfa0`, raw writer `0x1421a8400`) lists `0x70` once, built by `0x14211f5f0(state, inventory, item)`
  (vtable `0x1434fb8a0`, writer `0x141f473a0` "2 1 4 4"), whose only caller is the inventory panel at `0x14047a08d`
  (the panel's `+0x6f0` inventory id, the item under the cursor). The builder looks the inventory up first: when its
  `+0x140` is 10 (the flask bar's InventoryIdKey) it calls the `0x8c` builder `0x14211f900` with the slot instead (the
  flask key presses seen live on this build, `InstanceFlasksPoe2.ReadUseFlaskSlot`). So a right-click in the main inventory sends `0070 00 00000001 <item>`;
  PoE1's `0x58`. The other ids near it are not this: `0x8d` (u32, u32; builder `0x14211f9c0`, from `0x140184cc0`) and
  `0x7a` (u32, u32; from `0x14043cc80`) were left aside.
- **The item → flag link is QuestItems** (Data/Balance, 194-byte rows): BaseItemType, the flag held while carrying it
  (TriggeredQuestFlag: `UnaSkillBookHeld`), and in the column the shared schema calls QuestComplete the flag using it
  sets (`UnaSkillBookUsed`, whose QuestStaticRewards row gives 2 passive and 2 weapon set points, wave 28), then the
  Script (`skill_book` for both Act 1 books and Candlemass' Essence, `consume_quest_item_create_item` for the Gembloom
  Skull, SpiritDraught1). Act 1: UnaSkillBook and CrowbellSkillBook (Book of Specialisation), ManorGargoyleDrop
  (Candlemass' Essence, +20 life), SpiritDraught1 (Gembloom Skull, +30 spirit), FinnsPotion (Vagrant's Brew),
  CroneDrop (Head of the Winter Wolf). `quests.py` writes them to `quests.json` `questItems` (221 items).
- **A quest item with a Script is a usable stack** (2026-12-01): the client's QuestItems pass `0x1426de0e0` (called from
  `0x1421fe240`) walks the 0xc2-byte rows and registers the base of every row whose Script (+0x66) is not empty with
  `Metadata/Items/QuestItems/AbstractUsableQuestItem` (`0x1426de3e5` → `0x1426de9b0`): Base, Quest, Usable, Stack, not
  its InheritsFrom's Base, Quest. Its item data so carries the Stack's u16 (the item reader `0x1421fd410` calls each
  component's vtable +0x28: Base `0x1425b17b0` 7 bytes here, Quest `0x14358a3d8` and Usable nothing, Stack's u16). Sent as
  Base, Quest, Beira's head crashed the client at her kill (live 2026-12-01, `logs\client-beira-kill.dmp`: the 62-byte
  `0x2f7` of the WorldItem, a 44-byte blob, and `Utility::BufferUnderflow` (throw info `0x143a16f50`) thrown by
  InteractionAction's reader `0x141d8eb30` at offset 0x2c of 0x2c, the item having taken InteractionAction's byte and the
  task count as its Stack). `item_types.py` builds those 95 bases (the Act 1 books, Beira's head, Candlemass' Essence, the
  Gembloom Skull, the Act 2–4 and interlude books ...) from AbstractUsableQuestItem now.
- **Obtaining: QuestRewardOffers / QuestRewards.** An NPCTalk QuestReward row names its offer (QuestRewardOffersKey;
  `server_objects.py` writes it as the option's `offer`): Una's option 17 (needs `UnaLuteQuestDeliveredLute`, excludes
  `UnaLuteQuestRewardTaken`) offers `UnaLute`, whose single QuestRewards row is the UnaSkillBook. The offer's QuestFlag
  is the "taken" flag where it has one (TheMiller → `MillerRewardTaken`); UnaLute has none, and offers with column `_6`
  set (UnaLute, TreeOfSouls, FindTheSuicideNote ...) all hold one quest item. `quests.py` writes `rewardOffers` (139
  offers: taken flag, items with level and stack). The quest items' bases (Base, Quest; 184 under
  Metadata/Items/QuestItems/) are now in `item-types.json`.
- **The server.** A QuestReward option whose offer holds exactly one quest item puts it in the main inventory (`0xde`,
  saved), then sets the offer's taken flag (or the option's excluded `...RewardTaken` flags) and the item's held flag,
  and plays the talk as before. A `0x70` from the main inventory on a quest item with a used flag the character lacks
  removes it (`0xde`), drops the held flag when it was the last of its type and sets the used flag, which sends the
  tree again with the points (`0x3a`) and the stats (`0x1d3`) through wave 28's code. Anything else is ignored; the
  flask bar's `0x70` is unchanged.
- **Reaching it.** The lute (`UnaLuteQuestHaveLute`) is found in an area we do not serve (Una's quest option needs
  `Visited-G1_11`). Test aid: `Game_POE2_QUEST_FLAGS=UnaLuteQuestDeliveredLute` (QuestFlags Ids, comma-separated) gives
  every entering character the flags; they are saved with the next flag change.

To check live (`Game_POE2_TRACE=1`, `Game_POE2_QUEST_FLAGS=UnaLuteQuestDeliveredLute`, a character in the camp):
1. Una lists the reward option; choosing it logs `=> 0x00de` and the Book of Specialisation (2 × 2) shows in the main
   inventory with its name and tooltip (its data ends with the Stack's u16: a usable quest item, see above; Quest reads
   nothing on this build).
2. The option is gone from Una's list afterwards (`UnaLuteQuestRewardTaken`).
3. Right-click the book: the trace shows C→S `0070 00 00000001 <item id>` (a different id or length is the real
   message: note its bytes); the book disappears, `0x3a` follows and the tree's "Skill Points" rises by 2 and "Weapon
   Set" shows 2. Whether the client asks first (PoE2 may confirm "use the book?") and whether it sends anything else.
4. Relog: the book stays used (`UnaSkillBookUsed` saved), the points stay.

Not done: the reward window for offers of several items or a choice (TheOutcast's charms, the gems of TheMiller and
MudBurrower, PoE1's `0x87` analog not looked for on this build); the Crowbell's book and the other drops (boss kills in
areas we do not serve); the Gembloom Skull's "create item" part of its script; the held flag on picking a quest item
up from the ground.

## Wave 97 — the Act 1 quest audit: quests, NPC dialogue, rewards (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. Code: `Poe2QuestTriggers` (transition flags per
NPC type, boss "seen" flags, the script parsers), `ServerObjectPoe2.TransitionFlag`, `InstanceSessionPoe2.QuestScripts.cs`,
`GiveQuestReward`, a line in `StartFight`; `quests.py` (offers' `gold` and RewardOrder, `npcMetFlags`, the side-area
rule for `granted`). Tests: `Act1QuestsPoe2Tests` (9), the several-items test of `QuestItemsPoe2Tests`. **Data:**
`data/poe2/quests.json` was regenerated (G1_10 no longer grants IronCountKilled, the Act 1 Kalguur sub-area no longer
grants its catacomb flag, offers carry `gold`, `npcMetFlags` for 249 NPCs).

**Sources.** Quest (rows 0–11 Act 1), QuestStates (0–113), QuestRewardOffers / QuestRewards, NPCs (`QuestFlags`: the
"met" flag), NPCTalk, WorldAreas; the `.ot` scripts of Renly, RenlyIntro, Una, UnaAfterHealHoodedMentor and the Hooded
One; poe2db's quest pages for the rewards. The client builds the quest tracker from the flags itself (the QuestStates
row); no tracker message is needed. The only flag request in the live logs is `0x23d` (codes 2, 7, 12, 16, all known).

**Decoded.**
- *"Talk to the Blacksmith" with no blacksmith:* Renly.ot's `create_untransitioned` hides him (DisableRendering,
  HideMinimapIcon, DisableTargetable), and the server created every NPC untransitioned, so the forge Renly was never
  seen; RenlyIntro at the gate was the only Renly. Both key on `Met-Renly`: Renly's `create_transitioned` shows him at
  the forge, RenlyIntro's hides RenlyIntro.
- *Met flags* (NPCs `QuestFlags`: Met-Renly rows 275–278, Met-Una, Met-Finn, Met-HoodedOne, Met-Leitis) were never set,
  so the gossip options that need them never showed.
- *Rewards:* QuestRewardOffers `_14` is the offer's gold (MudBurrower 100, CaravanRescue 200, the Act 2 offers 400). The
  untiered `SkillGemUncut` / `SupportGemUncut` rewards carry a RewardLevel that poe2db shows as the item level (iLv4;
  the Executioner's iLv15 is "Uncut Skill Gem Level 5", as the DropLevel curve says); they were given at tier 0.
- *Quest items handed over:* the QuestItems "used" flag is often set by a dialogue (UnaLuteQuestDeliveredLute,
  TreeOfSoulsRedValeRunesForged, RingOfTheCountUsed); the item stayed in the inventory.
- *Script calls in Act 1's NPCTalk:* the Hooded One's options 7 (`EnableWaypoint(G2_1)`) and 8 (the same,
  `AreaTransitionTo(G2_1, false, 0.1)`, `FinishNPCChat()`); `ForceInteractWithNPC(globals.una_injured /
  hooded_one_injured)`; DirtyTransition, SendOpenScreen, IdentifyItems.
- *Granted flags:* Root Hollow (G1_10, level 15, off the level 4 Grelwood) required IronCountKilled, so walking in
  completed The Mad Wolf of Ogham early.

**Built.**
- The met flag is set at the end of a dialogue; NPCs with a transition flag (Renly and RenlyIntro: Met-Renly; Una and
  UnaAfterHealHoodedMentor: UnaLuteQuestDeliveredLute; HoodedMentorOldForestInTree: TreeOfSoulsMentorReleased) are
  created transitioned (2) or not (1), again when it changes; Renly moves to the forge once the window is gone.
- Quest items whose used flag is set leave the inventory with their held flags; the forced dialogues open.
- `EnableWaypoint` activates the waypoint (G2_1), so the World panel can travel there. **`Game_POE2_QUEST_TRAVEL=1`**
  (off by default) also runs `AreaTransitionTo`; G2_1 is only served with wave 90's `Game_POE2_LATER_ACTS=1`.
- The boss "seen" flags are set at a fight's start (needs `Game_POE2_BOSSES=1`, as every kill flag does).
- `GiveQuestReward`: an untiered uncut gem becomes `Poe2Drops.UncutFor(kind, RewardLevel)` at that item level; the
  offer's gold is paid (`0x2db`); charms are made as flasks; an offer of several items gives the first in RewardOrder
  (the choice window's message is not found).
- `quests.py`: an area more than 5 levels above its lowest non-town connection grants nothing.

**Audit, by quest** (QuestStates steps; "bosses" means `Game_POE2_BOSSES=1`).
- *Reaching Clearfell:* works from the camp (G1_1, the Riverbank, is not served; the camp grants MillerDefeated);
  Renly's reward is fixed (Uncut Skill Gem, Level 1).
- *Treacherous Ground:* works; "Kill the Devourer" fixed (bosses); the reward is an Uncut Support Gem at iLv4 + 100 gold.
- *Secrets in the Dark:* the tree's ProximityTrigger is client-side (no server trigger); the Red Vale's obelisks are
  missing; the runes leave the inventory at Renly; the Grelwood rune spike objects are missing (the Spikes' right-click
  sets TreeOfSoulsMentorReleased, wave 50's shortcut); HoodedMentorOldForest has no talks in the table.
- *The Mysterious Shade:* the Grim Tangle's roots and Una's summon object are not served; the revival's forced
  dialogues work and the ring is taken.
- *Finding the Forge:* Renly 24 sets nothing and the crafting bench is not served.
- *The Lost Lute:* the Lutebox quest chest is not served (the lute needs `Game_POE2_QUEST_FLAGS`); the delivery takes
  the lute and Una holds it; the 2 respec points are not modelled.
- *Sorrow Among Stones:* the seen flags are fixed (bosses); the "Nearby" proximity flags and the memorial gate are
  missing; Lachlann's NPC and his reward option are not in `server-objects.json` (no G1_7 capture).
- *Ominous Altars:* the ritual altars are missing; the King in the Mists' seen flag is fixed; TheOutcast gives its
  first charm (Ruby).
- *The Trail of Corruption:* works with bosses; Leitis in Ogham Village is not served, so the camp's Leitis stays
  hidden and her reward (now Uncut Skill Gem Level 5 at iLv15) is unreachable.
- *The Mad Wolf of Ogham:* ManorSeenCountBelow (proximity) is missing; the kill works with bosses; "Travel East" lights
  G2_1; no Act 1 NPCTalk row offers TheIronCount's reward.

**To check live.** 1. A new character: RenlyIntro at the gate; after his dialogue closes he goes and Renly stands at
the forge; watch for a script error from `globals.renly_intro` on a later entry. 2. Re-entry with Met-Renly: Renly at
the forge, nobody at the gate. 3. The Miller's and Treacherous Ground's rewards (the gem, +100 gold, the gem cuts a
support). 4. Finn's and Una's Renly gossip. 5. The lute leaves on delivery and Una idles with it. 6. With bosses on,
"Kill the Devourer" when the fight starts. 7. "Travel East" lights the Vastiri Outskirts pin; with
`Game_POE2_QUEST_TRAVEL=1 Game_POE2_LATER_ACTS=1` it travels there.

## Wave 102 — Act 1's missing quest pieces: quest objects, the reward window, NPC screens, quest kills (2026-11-30)

Static work and unit tests on Steam build 26744644; nothing tried live, and every client-visible part is behind a
switch that is off by default. Code: `Poe2QuestObjects` and `Poe2Screens` (Core/World, new),
`InstanceSessionPoe2.QuestObjects.cs` (new; the uses, the triggers, the reward window, SendOpenScreen),
`InstanceNpcsPoe2.QuestRewardWindow`, `ChestObjectPoe2` (QuestDrop, QuestFlags, NoLoot), `Poe2Quests.RewardOffer.Row`,
`ServerObjectPoe2.ControlZoneTypes` (the obelisk and the summon point), Leitis' entry in
`Poe2QuestTriggers.TransitionFlags`; in GameServer.Data `AreaObjects.Poe2QuestTiles` and `Poe2Level.QuestTiles` (a
tile's objects, kept apart from `Objects`); the Gateway's `Program.Poe2QuestObjects.cs` (new) and
`ServerLevelsPoe2.AreaData.QuestTiles`. Tests: `Act1QuestObjectsPoe2Tests` (15). **Data:** the new file
`data/poe2/quest-objects.json` (8 types, in `server-objects.json`'s row shape), written by the new
`scripts/re/poe2/quest_objects.py`; the quest chests come from `chests.json` (rows 40 and 806). `lg.ps1 poe2 objects`
prints the quest tiles and the typed room points; G1_town, G1_2, G1_3 and G1_4 stay exact.

**Decoded.**
1. *The quest reward window is S→C `0xa8`.* In the main factory `0x142180510` it has its own class (vtable
   `0x143520e38`, reader `0x1421662e0`): u8 route, u32 BE, u16 BE; bit 15 goes to a flag at `+0x1e` and `& 0x7fff` to
   `+0x1c`. That is PoE1's `0x87` (u32 reward inventory, u16 QuestRewardOffers row | flag << 15) with the route byte.
   The local player dispatcher `0x1421160a0` handles it at `0x142116d6a`: dialogue state `+0x81d0` = 2, the listeners
   at `+0x12d0` with (inventory, row), and the sound "FourQuestReward" (`0x14351dbd8`). `0xa6` has the same layout but
   the shared class `0x1434fb900` and the dispatcher's default case: not the window. The pick is assumed to be PoE1's
   (the shop's buy, C→S `0xa9`, or `0xad` with Ctrl). Follow-up (2026-12-01): the game UI's listener at `+0x12d0` is
   `0x140ff0780` (registered at `0x140fe2501`), which opens the panel at game UI `+0x860` through `0x140ddbce0`; `0xa9`
   is built by `0x14047c3c0`, a slot shared by 24 grid vtables (an item held from a manager-1 grid placed into a
   cell). Live, the official server opened the window for Renly's single gem, so the server now opens it for every
   offer but the direct hand-over of one quest item (QuestRewardOffers `_6`), by default:
   [poe2-quests.md](Agents/docs/poe2-quests.md).
2. *The client's screen table* (24-byte entries: UTF-16 name, length, the `0x98` kind; CharacterPassiveTreeScreen's at
   `0x142f6a900`) confirms WaypointScreen 0, StashScreen 1, GuildStashScreen 2 and gives CharacterPassiveTreeScreen
   **`0x41`**, CurrencyExchangeWindow **`0x44`**, UnifiedCraftingBench `0x2b`, SkillGemPanel `0x46`, SalvageWindow
   `0x47` (wave 106's) and the rest (`Poe2Screens`).
3. *No respec points from quests on this build.* QuestStaticRewards has no refund column (`_1` passive points, `_5`
   ascendancy points, `_7` weapon set points); the Book of Specialisation gives "two Weapon Set Passive Skill Points";
   poe2db's "2 respec points" for The Lost Lute are those. The only Act 1 respec is the Hooded One's
   RespecPassivePoints, script `SendOpenScreen( CharacterPassiveTreeScreen, 1 )`: `0x98` kind `0x41` with 1. Una's book
   has both `_1` = 2 and `_7` = 2 while its text names only the weapon set points: wave 28 may give 2 passive points
   too many.
4. *Where the quest objects come from:* the Red Vale's rust obelisks (`1_5/Objects/QuestChestBase`, room lines of
   `encounter_N.arm`; 3 placed); the Tree of Souls' rune stakes (`1_4/Objects/TreeOfSoulsNailStake1`–`3`, the objects
   of the tile `grimtangletransitiondown_02.tmd`); Leitis (`NPC/Four_Act1/ExecutionerFemaleNPC`,
   `villagearena_02.tmd`, (1807, 1944) in G1_13_2); Una's Lute Box (`Chests/QuestChests/Una/Lutebox`, a typed room
   point: the "x y angle type" lines after the room's `-1` in `feature_una_quest_01.arm`, (1208, 1168) in G1_13_1); the
   Blacksmith's Chest (`1_13_2/Objects/BlacksmithChest`, a typed point of `blacksmith.arm`); the Grim Tangle's summon
   point (`1_6 SummonAlly`, a room line) and Una there (`Monsters/NPC/UnaGrimTangleSummon`, no line: summoned, BaseEvents
   `serialisation_start_flag UnaHoodedOneInjuredGoToGrimTangle`). The memorial gate (`1_7 GraveyardArenaDoor`) is placed
   by nothing on this build; its blockers (`GraveyardArenaDoorBlocker`, `unblock_quest_flag_all GraveyardKeysUsed`) are.
   The component lists are `ot_components.merge`'s up to the client's read count (Preload dropped: the client builds
   none). Not servable now: the ritual altars (Buffs and Life), Lachlann (`Monsters/NPC/BitterGuy`, a monster with NPC,
   ControlZone, SectorEvents and a shared timer).
5. *Act 1 levels place no boss monster:* every Act 1 boss exists only through wave 75's framework.

**Built.**
- With **`Game_POE2_QUEST_OBJECTS=1`**: the quest object types join the server objects (the bench's row is left out:
  wave 106's `Poe2Benches` serves the bench); the tiles' objects and Una are placed; the quest chests at their typed
  points even without `Game_POE2_CHESTS`. A click on an obelisk opens the next (activate, quest_drop, unclickable,
  transitioned), sets TreeOfSoulsRedValeObeliskSeen / …Two / …Three and drops Runed Artifact 1–3; each stake (with
  TreeOfSoulsRunesTakenFromRenly) sets its Spiked flag, and the third TreeOfSoulsMentorReleased; the summon point sets
  UnaGrimTangleSummonAllySummoned and Una appears; Leitis is released (`released` 3) with ExecutionerSlain and leaves
  with ExecutionerFemaleNPCReturnToClearfell; the Lute Box gives the Lute and sets UnaLuteSeenLute; the Blacksmith's
  Chest gives Renly's tools (ours: no table names them), which Renly's option 24 takes (wave 106's hand-in, run with
  this switch too); within 20 cells of the memorial gate's blockers with both key pieces, GraveyardKeysUsed (the keys
  go) and BitterGuyGraveyardGateOpened are set.
- With **`Game_POE2_REWARD_WINDOW=1`**: an offer of several items (TheOutcast's charms) puts the choices in a manager-1
  inventory (`0x600`, `0xdf` and `0xde`) and sends `0xa8` with the offer's row (`quests.json`'s order is the
  QuestRewardOffers order: 139 offers, checked); `0xa9` or `0xad` on a choice gives it with the offer's gold and its
  taken flag, empties the window's inventory and ends the dialogue. Off: the first item, as wave 97.
- With **`Game_POE2_OPEN_SCREENS=1`**: an NPCTalk script's SendOpenScreen sends `0x98` with the screen's kind (the
  Hooded One's respec: the tree `0x41` with 1; Finn's currency exchange `0x44`).
- With **`Game_POE2_QUEST_KILLS=1`** and `Game_POE2_BOSSES` off: reaching an Act 1 boss's `mapboss` point or
  BossRoomMinimapIcon (within 25 cells) sets its seen and kill flags and drops its quest item (keys, ring, books); the
  fight is skipped.
- The Gateway loads the level's points (`WithPoints`) when the quest objects or the quest kills are on.

**To check live.** 1. `0xa8` with TheOutcast's charms (Finn, option 17): the window on the `0x600` grid; whether the
pick is `0xa9` or `0xad` (log any unknown message); whether emptying the grid closes it. 2. The respec (`0x98` kind
`0x41`, 1): the tree in refund mode, and whether refunds then reach `0x36` / `0x37`. 3. Each quest object's blob (the
obelisk and the summon point with ControlZone, the stakes, Leitis, Una): no crash, visible and clickable where placed.
4. Leitis after the Executioner, and her options giving ReturnToClearfell (camp Leitis appears, her reward is
reachable). 5. The Lute Box at Una's home drops the Lute. 6. The stakes' `interaction_requires_exact_position` walk;
three clicks release the Hooded One. The reward pick is inferred from PoE1, the positions are exact only for captured
areas, and the obelisks skip the Rust King fights.

## Wave 103 — the Act 2 and Act 3 quest audit: boss flags, hand-overs, forced dialogues, caravan stops (2026-11-30)

Static work on Steam build 26744644; nothing tried live. Sources: the Quest rows 16–25 and 98 (Act 2), 26–30 and 60
(Act 3), QuestStates 114–310, 679–684 and 887–892, QuestRewardOffers / QuestRewards, QuestItems, NPCs (met flags),
NPCTalk (every Act 2/3 option), CaravanStops, WorldAreas, QuestFlags and MonsterVarieties through `dat.py`; the `.ot`
scripts of AlvaSanctum, DoryaniPast, OswaldZigguratEncampment, MarakethMatriarchWalk, HoodedMentorReveal and
AlvaTownFollow; poe2db's quest page, whose every Act 2/3 reward matches the offers item for item (poe2wiki is behind a
bot block). Code: `Poe2LaterQuests` (Core/World, new), `InstanceSessionPoe2.LaterQuests.cs` (new) with one-line hooks
in `.Bosses.cs` (the fight's start, the death), `.Loot.cs` (the drop), `.Quests.cs` (implied flags, hand-overs, the
granted filter) and `.QuestScripts.cs` (ForceInteract), `Poe2QuestTriggers` (transition flags of
OswaldZigguratEncampment and MarakethMatriarchWalk, `ForcedGlobal`), `Poe2Travel` and `.Travel.cs`. Tests:
`Act2And3QuestsPoe2Tests` (7); every flag, variety and item name checked against QuestFlags, MonsterVarieties (each
with a registered boss script) and `item-types.json`. No data file regenerated: the filters run at run time.

**Decoded.**
1. *The tracker's boss flags are not the varieties' kill flags.* MonsterVarieties sets G2_1RathbreakerBossKilled,
   G2_4_3ForsakenSonKilled and the like, which no QuestStates row reads; the tracker and the NPCs read RathbreakerSeen /
   RathbreakerDefeated, ForsakenSonSeen / Killed, FlameRubyBossSeen / TitanQuestBossKilled and so on, which nothing in
   the tables sets (server-side arena triggers). Without them Act 2 stops at its first step (Zarka's "Earning Passage"
   needs RathbreakerDefeated).
2. *DesertSandstormSeen* is set by nothing in the data, yet the middle of Act 2 needs it (Zarka #1 "Dispelling the
   Sandstorm", Asala #11 "The Horn of the Vastiri", Zarka #23 the Trail of Corruption reward, Zarka #17 the Sekhemas
   trial). It is set here with Jamanra's death at the Halani Gates (an inference: he flees into the sandstorm).
3. *Items handed over by a flag that is not their "used" flag.* Zarka #4–#6 set ZarkaA2RubyReceived / TusksReceived /
   EssenceReceived, while QuestStates 138 "Take the Horn of the Vastiri" needs the QuestItems used flags
   (EyeOfTheTitanUsed, EssenceOfTheWaterGodUsed, MastodonTusksUnavailable), which nothing else sets. Shambrin #14 sets
   SuicideNoteDelivered (the used flag is SuicideNoteUnavailable); Oswald #11 TreasureVaultHamerDelivered (the Hammer
   has no used flag); Servi #7 CrazySnakeLadyPotionDelivered.
4. *"Held before" flags.* Zarka #17 needs SanctumKeyHeldBefore and the Trials of Chaos tracker UltimatumKeyHeldBefore;
   no setter exists. They are the "has ever held" flags of Balbala's Barya (held flag SanctumIntroNewHaveQuestTexts) and
   the Inscribed Ultimatum (UltimatumQuestKeyHeld).
5. *CaravanStops QuestFlag (+0x28) is where the caravan stands, not a condition.* Rows 3 and 8 have InSandstormTown and
   InQuarry; QuestStates 136 reads "You have returned to the Sandstorm. Use the Horn of the Vastiri"; stop 3 has the
   script `globals.clearsandstorm.CallOnClient( ClearTheSand )` and the terrain `master_Sandstorm.tsi`. Nothing sets
   either flag, so wave 90's reading (the flag required) made stops 3 and 8 unreachable. **The travel now sets the
   stop's flag instead of requiring it** (wave 90's test is updated).
6. *Act 3's forced dialogues.* DoryaniPast #0 / #1 call `ForceInteractWithNPC( globals.alva_chamber )` and AlvaSanctum
   #0 `ForceInteractWithNPC( globals.doryani_chamber )`; the `.ot` `on_construction_complete` handlers set those
   globals to AlvaSanctum and DoryaniPast.
7. *Transition flags.* OswaldZigguratEncampment's create_untransitioned hides him (as Renly's does); his introduction
   (#0, OswaldG3IntroSeen) runs DirtyTransition(). MarakethMatriarchWalk's create_transitioned hides her and its
   on_transition walks her to the council; #1, the Earning Passage reward, runs DirtyTransition().
8. *Granted flags.* G2_11 and G3_15 require NEVER_SET, so entering them granted NEVER_SET; the caravan granted
   Visited-G2_11, Visited-G2_13 and Visited-ExpeditionSubArea_Kalguur_Act2 (quests.py's "first area" rule, meant for
   Visited-G1_1), and Visited-G2_13 alone made Ascent to Power's "Find a Relic Altar" show on boarding.
9. *Script calls.* Already handled: EnableWaypoint and AreaTransitionTo for G3_1 (Asala #21) and G4_town (Alva #16;
   travel needs `Game_POE2_QUEST_TRAVEL=1`), SetQuestFlag, FinishNPCChat, IdentifyItems, SendOpenScreen. Not handled:
   `globals.X.SetStateTo` / `.TriggerInteraction` (the Hooded One's reveal chain, Risu's matriarch_gate, Balbala's
   relic altar), ForEachInRangeOfType / ForEachOfType (the Water Goddess' fires, the Sunken City entrance), CallOnBoth,
   Call, Delay, RevealAtlasNode. The met flags (Met-Zarka … Met-Doryani) are covered by wave 97's `npcMetFlags`.

**Built.** With `Game_POE2_LATER_ACTS=1` (and `Game_POE2_BOSSES=1` for every fight):
- the seen and kill flags of 18 quest bosses and their campaign copies (Rathbreaker, Jamanra at the Gates, Azarian,
  Ekbab, Iktab, Zalmarath, Tor Gul, Rudja, Jamanra the Abomination; Xyclucian, Zicoatl, Ignagduk, Mektul, the Queen of
  Filth, Ketzuli, Napuatzi, Doryani and his mech), set at the fight's start and the death;
- the boss quest items (the Flame Ruby, the Tusks, Balbala's Barya, the Large Soul Core, Ignagduk's spear, the Hammer,
  the Temple Door Idol, the books of Kabala and Silverfist);
- implied flags (Zarka's Received flags → the used flags; SuicideNoteDelivered → SuicideNoteUnavailable; held →
  held-before) and the hand-overs of the Hammer and the Corpse-snake Venom;
- Act 3's forced dialogues (`ForcedNpcTypes`), Oswald's and the Matriarch's transitions, the caravan stops' flags.

Always on: NEVER_SET is never granted, and an Act 2/3 town does not grant the visit of a connection that needs flags
(Act 1's result is unchanged; a test checks it).

**The audit** (works / fixed here / partly / missing; every NPC step also needs the later NPCs, wave 99). Act 2: the
bosses' steps, the item hand-overs, "Take the Horn", "Return to the Sandstorm" (stop 3), the Matriarch's walk, Ascent
to Power's Barya and Zarka's trial step are **fixed**; the Halani gate mechanisms, LockedGateSeen (proximity), the
Water Goddess' intro, fires and Essence drop, the Titan seals and Rite of Flame altar, the relic altar and relics
(Ancient Vows), the suicide note's corpse and the Trial of the Sekhemas (the Sanctum is not served) are **missing**;
the Hooded One's reveal re-opens only on another click. Act 3: the bosses, Oswald's introduction, the Temple Door Idol
and the Hammer are **fixed**; the Waterways and Machinarium altars, generators and summons, the water level, the
elevator and time portal, the past/present state (G3InThePast is never cleared, DoryaniGoToZigguratPresentSeen has no
setter), the venom's corpse and the Trial of Chaos are **missing**; Doryani is a monster in the Black Chambers, so
only Alva's side of their forced dialogue is served. Rewards with a choice (the Venom Draughts, the charms, the belts)
give the first. Not mapped (sources unknown): SpiritDraught2, the GemcrustSkull, the BurningHeart, the
SoulCoreConsumable, QuadrillaBossDrop. FinalLetterSkillBook, SerpentClanCasterBossDrop and QuadrillaSkillBook give 2 +
2 points once used.

**To check live** (`Game_POE2_LATER_ACTS=1 Game_POE2_BOSSES=1`, with the later NPCs). Kill Rathbreaker in G2_1: the
tracker goes to "Speak to Zarka" and his "Earning Passage" appears. Kill Jamanra at the Halani Gates: "Dispelling the
Sandstorm" appears (and whether the real game sets DesertSandstormSeen elsewhere). Give Zarka the Flame Ruby: it leaves,
and after all three items "Take the Horn of the Vastiri" shows. Pick the Sandstorm on the caravan's World panel (`0x143`
stop 3): the travel is accepted and the tracker shows "Use the Horn". Oswald hidden before his introduction and at his
spot after. Boarding the caravan no longer shows "Find a Relic Altar" (and the Trial of the Sekhemas pin still shows).
In the Black Chambers Doryani's dialogue opens Alva's.

## Wave 48 — weapon set II and the weapon swap (2026-11-29)

Written without a live test; decoded statically on Steam build 26744644. Code: `Poe2Equipment` (rows, `MainRow` /
`OffRow` / `SetOf`), `InstanceEquipmentPoe2` (the three messages), `InstanceSessionPoe2.Equipment.cs` (`SwapWeaponSet`,
`HandRecords`), `InstanceSkillsPoe2.WeaponRecords` (three records as given), `PlayerObjectPoe2.WeaponSet`, the save
(`Character.WeaponSet`, Auth `set_weapon_set`, `Program.Poe2.cs`), tests in `WeaponSetPoe2Tests.cs`.

- **The rows.** Inventories Weapon2 14 and Offhand2 15 (server inventory ids 15, 16), visual slots 2 and 3 (row byte 23;
  Weapon1 0, Offhand1 1): the model has its own slots for set II. A third set (Weapon3 79, Offhand3 80, slots 4, 5) exists
  for stat `0x433f` and is not used. Set II takes what set I takes (moves `0x39` / `0x38`, the same refusals; a set's two
  hands must go together, the other set's do not matter). Items stay in their rows on a swap (PoE1's server traded them,
  13-items.md "Weapon swap"; this client looks each set up by its own rows).
- **C→S `0xfe`** (4 bytes; builder `0x142124600`, class vtable `0x14339fd58`, writer `0x1415ecae0`): u8 route, u8 the set
  wanted, from 0. PoE1's `0xdd` with the route byte. The swap key calls `0x142124490`: the next set after the active one
  (2 sets, 3 with `0x433f`; the count is the Stats type data's `+0x21`) that has an inventory registered (rows 2/3, 14/15,
  79/80 through `0x141d06820`). The inventory panel's set tabs call `0x142124600` directly (`0x14044ad61`,
  `0x140a8018d`). Nothing is sent for the set already active. In lockstep (network mode `+0x669` = 2) the client then
  waits (session `+0x7b10` = 1, no other swap); otherwise it refuses while `[+0x198] +0x424` (a cooldown) is above 0 and
  switches its own Stats component at once (`0x141e54520` → Stats vtable `+0xf0`).
- **S→C `0x1d5`** (world group, vtable `0x1434fe6b8`, reader `0x141f78700`: object header, u8): the Stats component's
  active weapon set. The world handler gets the Stats component (`0x140153bc0`, at `0x1421454ff`) and its handler
  `0x1421924f0` routes `0x1d3`–`0x1d7`; `0x1d5` calls the Stats vtable (`0x143522278`) `+0xf0`, `0x141e09f80`: below the set
  count it stores the set at `+0x168`, recomputes (`+0x118`) and tells the listeners; else it logs an error. PoE1's
  `0xde` carried it in the instance group.
- **S→C `0xff`** (instance group, the generic "u8" class `0x1434fb548`, made by `0x14216a700`): the instance handler's
  case at `0x142117846` only clears `+0x7b10`, ending the wait. The u8 is not read.
- **The creation blob.** The player's Stats (reader `0x1421915b0`) with weapon sets (type data `+0x20`, on for the player)
  reads after the stat pairs: u8 the active set (`+0x168`), u8, 3 × u8, u8 n × (u8, a compact-counted stat list;
  `0x142192270`), u32 `+0x1b0`, u8 `+0x1b4`, u8 `+0x1b5`. The first is the saved set; the lists are two empty ones,
  `0x40` and `0x41` (set I and II). The Life pools' listener (`0x141e0baf0`, from Life's post-init `0x141d942d0`)
  registers only on these weapon-set lists, which fall back to the base list (`0x1426bf120`, `0x1426bf600`); with none,
  a `0x1d3` changed the stats but not the life, mana and shield maximums (each pool's `+0x38` via `0x141d99a00`) until
  the next entry. With them the maximums follow an equip live (2026-11-29). Writing stats into `0x40`/`0x41` themselves
  would shadow the base list.
- **The hands.** A skill's `+0xdc` (the record's source byte) picks a hand record in the weapon check `0x141e98120`: bits
  7–6 = 1 or 2 read record (bits 5–0) at `+0x2c8` + `0x28` × record, 0 or 3 the defaults `+0x924`. The set bits do not
  select the record, and nothing seen compares them with the active set. The server keeps every hand skill on `0x40`
  (record 0) and puts the active set's hands in record 0 of `0x324`, then set I's and set II's in records 1 and 2 (an
  empty main hand is Unarmed in the active set, none in the other).
- **The swap** (`SwapWeaponSet`): `0x1d5` with the new set, then what a change of both hands sends (wave 40: `0x324`, the
  skills made again for the new main hand as additions, the Inventories update with every skill's recheck, the skill
  bar merge, `0x1d3` with the main hand's values and the active set's defences), then `0xff`. A request for the active set
  or a set out of range gets `0x1d5` with the active set and `0xff` (a client outside lockstep has already switched).
  The inactive set's items give no defences; an item put into it sends its hand record (and the look) only.
- **Saved.** The set II items go with `set_items` (ids 15, 16); the active set with Auth `set_weapon_set` (`Character.WeaponSet`,
  resolved into the Gateway's ticket). On entering, the blob names the set and the player is made for its hands.

To check live (`Game_POE2_TRACE=1`, a second weapon from a drop or a vendor):
- the set II slots in the inventory panel (the I / II tabs): placing a weapon there sends `0x38` with inventory 15
  (row 14 + 1), answered by `0xde` × 2 and `0x327` (wire) with the third record changed; the weapon drawn on the back
  (visual slot 2), not in the hand;
- the swap key (X): the trace shows `00FE 00 01` (if another id or length comes, it is the real one); the answer `0x1d5`,
  `0x327`, `0x2fc` …, `0x1d3`, `0x00ff`. The panel's tab follows; the weapons change hands on the model (if both sets stay
  where they are, the model needs set II's look in slots 0/1 while active: the first suspect);
- the skill bar: Default Attack's damage the new weapon's, the weapon's own attack lit or greyed for the new hands
  (if all grey after the swap, record 0 is not what `0x40` reads: try set II's skills on `0x81` / `0x82`);
- a second X back to set I; a relog and a change of area with set II active (the panel and hands come back on II);
- whether the client sends its swap again with no answer (the `0xff` wait) or plays a swap animation of its own.

Not done: the third set, the weapon-set passive points (`0x3c`'s weapon set byte is not decoded), dual wielding, a skill
bound to one set (PoE2's per-set skills) and the client's own auto-swap for it.

## Wave 101 — the passive tree's rules: weapon set nodes, point counts, connections, respec, ascendancy (2026-11-30)

Static work on Steam build 26744644; nothing tried live. poe2wiki and poe2db are behind a bot block; maxroll's guide
and a Steam thread (19 + 2 + 2 points at level 21) agree with the client code below. Code:
`scripts/re/poe2/passive_tree.py` (new) → **`data/poe2/passive-tree.json`** (178 KB: the class roots, each node's
neighbours and flags — asc, ascStart, weaponPoints, points, free, option, multipleChoice, jewel, attribute —, the 37
Ascendancy rows and the ascendancy point flags; `passives.json` and `quests.json` are unchanged), `Poe2PassiveTree`
(Core/World: `Spend`, `Unconnected`, `AscendancyOf`, `AscendancyAt`, `AscendancyPoints`), `Poe2Passives` (save
records, `Split`, `IsRecord`, `ModifiersOf(saved, activeSet)`; the Gateway's entering sheet uses `ModifiersOf`),
`InstancePassivesPoe2` (`CharacterPassives(..., ascendancyPoints, weaponSets)`, the parameter that was `refundPoints`;
`ClassByte`; `Allocate.WeaponSet`; `ReadChoose` / `ReadConfirm`; `ReadAscendancyChoice`),
`InstanceSessionPoe2.Passives.cs`. Tests: `PassiveRulesPoe2Tests` (17; also against the real `passive-tree.json`: the
Warrior's root 47175, Titan / Warbringer / Smith of Kitava, 8 points).

**Decoded.**
1. *C→S `0x3c`, the bytes that were unknown* (wave 28). The apply loop `0x1409a5390` (mode 0) builds it from the pending
   entry (32 bytes: +0 node handle, +8 chosen option, +0x18 u8, +0x19 allocate / refund): byte 5 = `[entry+0x18]` =
   **the weapon set** (0 the main tree, 1 / 2 set I / II); byte 8 = `[handle+0x1c] != -1`, an **override** node (its id
   then from `0x1426af7c0`, a 0x51-byte row table: jewels or tattoos, not followed). `0x3e`'s last byte is the same
   flag; a refund has no weapon set byte.
2. *`0x46` / `0x47` and wire `0x364` / `0x365`* (code `0x361` / `0x362`). The same loop switches on the screen's mode
   `[+0x2f0]`: mode 1 sends `0x46` / `0x47` to the `[+0x1b0]` connection (route `+0x3a54`), mode 2 sends wire `0x364` /
   `0x365` to the instance (route `+0x181`). Choose = u8 route, u16 BE node, u16 BE chosen option or 0; Confirm = u8
   route, u16 BE node. The character tree is mode 0; mode 1 is the Atlas and mode 2 the Genesis Tree, and "Confirm" is
   a refund ("The Atlas and Genesis trees' requests", below) (callers `0x14099a820` ← `0x1404c4390`, `0x1409967f0`, `0x140996dc0` ←
   `0x140d068b0`, the AscendancySelectorWindow, not followed to the end).
3. *`0x3a` +0xaa is the ascendancy points*, not refund points: `0x141eac700` compares the ascendancy nodes (`+0x2dc` −
   `+0x2e8` − `+0x2e4`) with `+0x2d8`, which `0x3a`'s second u16 fills. PoE2 has no refund points.
4. *The class byte* of `0x3a` (+0xae → tree +0x2b8): the Characters row in bits 0–4 (capped at 11), the Ascendancy
   ClassNo in bits 5–7 (capped at 6); `0x141eafea0` / `0x141eb5d30` → `0x142611000(row, classNo)` look the Ascendancy
   row up. An ascendancy start node is a root when its ascendancy is the character's.
5. *The client's point counts.* The PassiveSkills record in memory is the `.datc64` row (+0x30 graph id, +0x66
   Ascendancy, +0x76 IsAscendancyStartingNode, +0x87 SkillPointsGranted, +0x8c IsMultipleChoiceOption, +0x151
   WeaponPointsGranted, +0x155 IsFree). Passive available = (level − 1) + quest points (+0x2c8) + Σ SkillPointsGranted
   (`0x141eaf940`); spent = allocated − weapon set nodes + the larger set's count − ascendancy nodes − options outside
   an ascendancy (+ a u16 list at +0x1c0, not mapped) (`0x141eafb80`). So **a weapon set node costs a regular point,
   and sets I and II share them** (the larger count). Weapon set: available = quest weapon set points (+0x2cc) + Σ
   WeaponPointsGranted, spent = the larger set's count (`0x141eaf9d0`). Ascendancy: spent = ascendancy nodes − the
   IsFree ones − the options among them, against +0x2d8. The per-node adds are in `0x141eaf090`. Weapon Master
   (Witchhunter, graph 8272) grants 100 weapon set points.
6. *C→S `0x41` = the ascendancy choice* (4 bytes; sender `0x140d0bfd0`, by the string "AscendancyChoiceResponse"; class
   `0x14339fd58`): u8 route, u8 the Ascendancy row (row pointer / 165). A row with a BaseAscendancy (the Abyssal Lich)
   goes another way (`0x1421221a0`): it is `0x40`, which on 1.0 is also the first choice (below).
7. *Ascendancy points come from quest flags:* QuestStaticRewards column `_5` = 2 for `AscendancyPoints1..4` (8 in
   all). Related flags: `CanRespecAscendancy`, `ChangedAscendancy`, `AscendancyDevice2Used..4Used`,
   `AscendancyDevices1And2Used`, `SekhemaPillarUsed`, `TrialmasterDefeatedInCombat`, `UtlimatumTrialComplete`.
8. *The `.psg`:* version 3; roots of 8 bytes (u32 node, u32); connections are (u32 node, i32 curve) pairs. The 6 roots
   are the class starts (PassiveSkills Characters [0, 6] 47175 the Warrior's …), each ascendancy's start node next to
   its class's; 5152 graph nodes. Wave 28's live allocations fit (Melee Damage 3936 next to the Warrior start).
9. *C→S `0x2ef`* (`0x140d02e90`, to the `[+0x1b0]` connection): a string, a u32 and two u16 row indices (75- and
   31-byte rows); it looks like the build planner. Not handled.
10. *A node's choices* (build 27491293). The record the client's check reads at +0x1b3 (`0x141eb1120`, wave 28) is the
   row's VariantType (+0x1a3 on 1.0, whose columns from SkillPointsGranted on sit 0x10 lower): a PassiveSkillVariantTypes
   row, and PassiveSkillVariants lists the PassiveSkills of each. Every attribute node has GenericAttribute (Strength,
   Dexterity, Intelligence), 14 ascendancy notables and 7 quest reward nodes of the graph have types of their own
   (Formative Years, Lucid Dreaming ...). PathfinderAlternateAttribute (Damage, Defences, Cost Efficiency) is no node's
   type: Traveller's Wisdom's stat `display_travellers_wisdom_extra_attribute_options` offers it on attribute nodes.
   `passives.py` writes both as "choices" and "attributeChoices". The IsMultipleChoice nodes (two on 1.0) have no
   type: their options are nodes of the graph, allocated by themselves.

**Built** (behind the switches; off, the tree works as in wave 28).
- **`Game_POE2_PASSIVE_RULES=1`.** The weapon set byte is kept, echoed in `0x3a` and saved. The passive, weapon set and
  ascendancy pools are checked as the client counts them (a pool already overdrawn stays; a node is refused only when it
  raises the overdraft); a node outside the graph or without a PassiveSkills row, a weapon set byte above 2 and a
  choice the node does not offer are refused (the choices are point 10's; the 435 graph nodes without a row are all
  dead ends on 1.0); a node the connection check would drop is refused (main nodes connect through main nodes, set
  nodes through main nodes and their own set's, ascendancy nodes from their start and only for the character's
  ascendancy). A refund still costs GoldRespecPrices gold per node (`0x2db`, times the node's factor below); one that would cut other nodes off is
  refused with the tree and the gold unchanged; Refund all clears everything, records included. A set node's stats
  count only while its set is in use, on the sheet, in the combat rules' stats (wave 104) and in the charge and flask
  stats (wave 95) alike: a weapon swap sends the passive stats again, a stat that went away as 0, and renews the
  combat stats at once. Charges above a maximum that went down stay until the next gain of their type.
- **`Game_POE2_ASCENDANCY=1`.** An earned `0x40` or `0x41` (below), or the chat test aid **`/ascendancy [name | 1-3]`** (no
  server message opens the window), sets the ascendancy; a change drops the old one's nodes; `0x3a` carries the class byte with
  the ascendancy and the ascendancy points; a new AscendancyPoints flag sends `0x3a` again; ascendancy nodes allocate.
  For testing: `Game_POE2_QUEST_FLAGS=AscendancyPoints1,AscendancyPoints2`.
- **`Game_POE2_PASSIVE_DAMAGE=1`.** The passives' increased damage applies in `HitMonster` after the supports, and to
  the attacks outside the skill engine (basic, melee gem, projectile) as taken when the attack starts:
  damage_+%, attack_damage_+% and physical_damage_+% for attacks, spell_damage_+% for spells, melee_, projectile_ and
  area_damage_+% (with attack_area_ / spell_area_) by type; conditional and weapon-kind stats are not counted.
- The other trees' Choose / Confirm and refused choices are logged ("passives: ..."). `0x41` is framed at 4 bytes (it
  was unframed and stopped the split).
- **Save records** in the same int list (Auth sorts and dedupes and has no new field; graph ids start at 4): `set | node
  << 16` (set 1–3) records a node on a weapon set, `classNo << 16` the ascendancy. They are written only with a switch
  on. A Gateway older than this wave reading such a save would list fake nodes 0–3 in `0x3a` (the client drops them)
  and count a weapon set node's stats twice.
- Not done: jewel sockets (jewel items, the socket inventory and the override path of `0x3c` byte 8; a socket node
  allocates like any node); keystones (they send their raw stats; the stat engine implements none). Attributes, life,
  mana and ES were already in the sheet (wave 28).

**Earning and changing an ascendancy (BUILD-04, 2026-12-24).** Static, on Steam build 27491293; the addresses are its own.
- *Two messages.* The ascendancy window (`0x140ea7510`) gets the character's class byte. Without an ascendancy in it the
  choice goes out as `0x40` (wire `0x45`). With one the window is in change mode (`+0x781`) and sends `0x41` (wire `0x46`).
  A row with a BaseAscendancy goes out as `0x40` in both.
- *A change costs gold* (CalculateAscendancyGraphRefundCost): the refund of the ascendancy's nodes. A node costs
  (`0x1422cb420`) the level's GoldRespecPrices, times 0 when it is IsFree or IsMultipleChoice, times AscendancyRespecCost
  (GameConstants, 5) when it is an ascendancy's. An ordinary refund is checked and charged by the same function. The
  window's button is off when the gold does not cover it, for the character's own ascendancy, and for a row with a
  BaseAscendancy.
- *What earns the first.* Ascent to Power (QuestStates 215) says to choose at the altar with G2_2SaltGolemBossKilled
  (Rattlecage) and without HaveAscendancy. With HaveAscendancy (214) it says to fetch the points, as the altar's own
  label does (`AscendancyDevice.ot`).
- *What allows a change.* "Change Ascendancy" of the Trialmaster and of Balbala (NPCTalk 27 and 491) needs HaveAscendancy
  and CanRespecAscendancy.
- *The server.* A first choice needs G2_2SaltGolemBossKilled or a trial's points and sets HaveAscendancy. A change needs
  `0x41`, CanRespecAscendancy and the gold. Anything else is refused and logged, with the nodes, the class and the gold as
  they were. `/ascendancy` asks for none of it and sets no flag.
- *Open.* What sets CanRespecAscendancy and whether a change uses it up. ChangedAscendancy is only among the flags of some
  premade characters (CharacterStartQuestState), beside HaveAscendancy; the server does not set it. The Trial of Chaos marks
  its end with UtlimatumTrialComplete, a flag of the session (SessionQuestFlags), so it earns nothing here. The altar
  itself, its points and the AscendancyDevice flags are not served.

**To check live.** With `Game_POE2_PASSIVE_RULES=1` and a Book of Specialisation used (or `Game_POE2_QUEST_FLAGS` with
a skill book flag and `Game_POE2_PASSIVE_POINTS`): a node on set I and set II (`0x3c` byte 5 = 1 / 2 in
`Game_POE2_TRACE`), still on its set after Apply and after re-entering; "Weapon Set" points drop by the larger set's
count; the sheet follows a weapon swap. A path of several nodes in one Apply logs no "not connected" (the client's
order is assumed to be path order). Refund, once the click goes through (wave 28): a leaf against a middle node. With
`Game_POE2_ASCENDANCY=1` and `AscendancyPoints1`: `/ascendancy Titan` shows Titan's subtree with 2 points, an
ascendancy node allocates, and whether the character panel or portrait needs the Player component's class byte (still
the plain row). Whether anything sends `0x41`, and from which screen.

### The Atlas and Genesis trees' requests (BUILD-07)

Static, on Steam build 27491293 (1.0); nothing here was seen live. It names what wave 101 left open as "the other trees'
Choose / Confirm". The second one is a refund: the confirmation is the Apply button, which sends both kinds.

**Which tree.** The passive tree screen shows three trees and takes the kind from the second byte of the tree's graph file
(`.psg`), which it keeps as the first int of the loaded graph (`[screen+0x2f8]`). The apply loop `0x140afc2b0` (`0x1409a5390`
before) picks the message by it:

| Kind | Graph (`PassiveSkillTrees`) | Allocate, code → 1.0 wire | Refund | Reset | Sent to |
|---|---|---|---|---|---|
| 0 | Default, Royale: the character's tree | `0x3c` → `0x41` | `0x3e` → `0x43` | `0x3f` → `0x44` | the character's connection `[+0x1a8]`, route `+0x181` |
| 1 | Atlas, EndgameMap, EndgameMapStandard | `0x46` → `0x4b` | `0x47` → `0x4c` | `0x48` → `0x4d` | the account session's connection (the object at `[+0x1b0]`), route its `+0x3c5c` |
| 2 | BrequelTree: the Genesis Tree | `0x361` → `0x391` | `0x362` → `0x392` | none found | the character's connection |

- Allocate is u8 route, u16 BE node, u16 BE option or 0; refund is u8 route, u16 BE node; reset is u8 route.
- The two EndgameMap graphs have kind 1 but no root node. The loop does not tell them from the Atlas tree.
- **The reset** is the screen's "reset all" button. Its two callers (`0x140bbf6a0`, `0x140bbf770`) switch on the open tab:
  the character's sends `0x44` (`0x1424f7f10`), the Atlas's `0x4d` (`0x140b58400`), any other nothing. Each goes out only
  after the server granted the reset: bit 0 of the flags in `0x3a` (`+0xb0`), or in the Atlas's `0x48` (`+0x7c`). This server
  grants neither. It read code `0x48` as the character's until now, so an Atlas reset would have cleared the character's
  tree and charged its gold.

**Pending and confirmed.** What the player clicks is the client's alone until it is applied: a list at `[screen+0x3f8]`
(32 bytes an entry: node, option, weapon set `+0x18`, allocate or refund `+0x19`).

| Player's action | Client | Sent |
|---|---|---|
| Select: click a node (`0x140b05c40`) | adds an entry, after checking the points and the path | nothing |
| Replace: click a pending node again, or pick another option | takes the entry out; adds the new one unless it is what the server confirmed already | nothing |
| Cancel (`0x140afcc90`) | restores the nodes and clears the list | nothing |
| Confirm: Apply | puts the entries in an order that keeps each allocation connected (`0x140b0b3f0`), sends them, clears the list | one allocate or refund for each entry |
| Ctrl + click with nothing pending | adds the entry and applies it at once | one request |

So every request that arrives is confirmed, and a node that was cancelled or replaced never arrives. While the
character's reset is granted, Ctrl + click waits for Apply too.

**What must survive a reload.** On entering, the client knows of these trees what the server's messages say:

| Tree | 1.0 wire | Fields after the route byte | Kept at |
|---|---|---|---|
| Atlas | `0x48` | u32 points of the main tree, 6 × u32 points by `AtlasPassiveSkillSubtrees` row, a set of ids (u16 n × (u8 block, u64)), u8 flags (bit 0 the reset, bit 1 no lists follow), u16 n × raw u16 nodes, u8 n × raw u32 | `[[+0x1b0]+0x3ca8]` |
| Genesis | `0x390` | 5 × u32 points by `BrequelPassiveSubtrees` row (Currency, Rings, Amulets, Belts, Breachstones), 5 × u32 unlock progress by the same row, u8 no lists follow, u8 n × raw u16 nodes, u8 n × raw u32 | `[[+0x1b0]+0x3cb8]` |

- **Both belong to the account, not to the character.** The object at `[+0x1b0]` is the client's
  `ClientInstanceAccountSession`, which also has the guild: a handler that takes one by that type (`0x140d1e2b0`,
  `EndgameMapRitualLineUpdatedHandler`) reads the same `+0x3cd0` that the Atlas page reads through `[+0x1b0]`
  (`0x140d198fa`). So a save of these trees goes with the account's state, beside the characters.
- To save, for each tree: the allocated nodes (graph ids of that tree's own graph, so apart from the character's), the
  points earned (the main and the six of the Atlas, the five of the Genesis Tree), the Genesis Tree's five unlock
  numbers (a node with a threshold opens once its branch's number reaches it, `0x1422b0950`) and the Atlas's id set. The
  client counts the points spent from the nodes. The u32 list has the shape of the character's choices (node, option `<< 16`);
  with 1.0's graphs, where neither tree has a multiple choice node, it stays empty.
- Nothing pending is to be saved.
- `0x49` adds or removes one id of the Atlas's set (u32 id, a flag); `0x4a` resets other fields of the same object.

**On this server** both trees' requests are read (`ReadOtherTree`), logged as "Atlas tree: allocate node 100 (not kept)" and
dropped. No answer goes back, and the character's nodes, points, gold and save stay as they were. The nodes' numbers may be
the same as the character's, so they must never reach its handlers. Tests: `PassiveRulesPoe2TestsOtherTrees`.

**Unresolved.**
- An option other than 0 on either tree. The log marks it.
- Whether an account has one Atlas and one Genesis Tree, or one for each league. The object's type does not say.
- What raises the Genesis Tree's unlock numbers, what the Atlas's ids (1 to 5,028) stand for, and what `0x4a` carries.
- What the server answers to a request, and whether the reset costs anything. The character's still costs the price of
  every node here, which is our choice from wave 28; the client's text calls it a one-time grant.

## Wave 47 — the camp stash (2026-11-29)

Static, on build 26744644 (none of it seen live yet). PoE1's stash (Agents/docs/protocol/18-stash.md) carries over
with the ids moved and the route byte; the tab record is PoE1's, field for field. Code: `InstanceStashPoe2`,
`InstanceSessionPoe2.Stash.cs`, `StashPoe2Tests`.

**Finding the tables on this build.** `msg_sigs.py` / `ifact_map.py` / `cs_sigs.py` hold older addresses. Here the
message factory is `0x142180510` (id − 0xd into the dword table at `0x14218320c`, 0x363 entries, default
`0x1421831f0`); the raw read is `0x1421a82d0`, the raw write `0x1421a8400`, the C→S send `0x14212f0f0`, htons
`0x142e9dfa0`. The instance dispatcher `0x1421317e0` switches at `0x142131868` (ids 0xd–0x100: byte table `0x142135140`
→ dword table `0x1421350c0`; 0x130–0x24e: `0x142135280` → `0x142135234`); its default `0x142134e16` hands the
message to the local player whose `+0x181` is the route byte, through the local player dispatcher `0x1421160a0`
(ids 0x3a–0x132 at `0x14211611c`: byte table `0x14211a800` → dword table `0x14211a76c`).

**The panel.** S→C **`0x98` kind 1** (`InstanceWaypointsPoe2.OpenUi`, already used for the World panel). The local
player case (`0x14211615f`) calls `0x142120660` (kind, the four u32; 0x54 kinds, jump table `0x142121ed4`). Kind 1
(`0x14212080c`) clamps the second u32 to 0x16 and calls `0x1404fdb50`, which tells the listeners at local player
`+0xfd0` (u32 a, u32 b): PoE1's `0x7b` kind 1 (a = the Stash object, b = an affinity, 0x16 = keep the panel's tab).
Kind 2 (`0x142120852`, listeners at `+0xb48`) has the same clamp: PoE1's guild stash. The server sends
`0098 00 01 <stash object> 00000016 00000000 00000000` once the click's walk has brought the player within
`TalkReach` (the Stash object `Metadata/MiscellaneousObjects/Stash` is a server object of the camp capture;
`IsUsable` now takes it; the GuildStash beside it is not opened).

**The tab list.** Enter area `0x23` (reader `0x142167d10`) reads per local-player entry two lists with
`0x1421864c0` (u16 BE count; vector resize `0x14218b0d0`; records `0x141cf0030`, 0x68 bytes). The record reader is
PoE1's `0x141d4d1f0` read for read: u32 inventory id (+0x28), u32 (+0x2c), wstr name (`0x141d08540`), str id
(`0x14087fb30`), u16 position (+0x38), two flag bytes (+0x3d, +0x3e), u16 parent (+0x3a), R, G, B, u8 StashType
(+0x34), then the flag-dependent u64 (0x20), u8 (0x10), 4 affinity bytes (0x40). `0x1421864c0` has no other caller
here (PoE1's `0x136` list message has no reader that uses it). The server sends the tabs in the first list, as PoE1's
`0x21`: four NormalStash tabs "1" to "4" (StashType row 0, 12 × 12 on this build; `InstanceStashPoe2.Tabs`).

**The tab contents, without a request.** The panel's tab lists are at local player `+0x1b0` → `+0x3b10 + kind ×
0x18` (`0x140b14200`: `(kind + 0x276) × 0x18`). When a tab is shown, `0x140b152f3` sends a tab whose `+0x3e` bit 1
(loaded) is set straight to the page builder `0x140b14200` (which also builds folders, type 0x10) and queues any other
for a request (`0x142102cd0`). So every tab goes out **loaded**, its inventory created on entering with `0xdf`
(manager 0, Inventories row 26 `StashInventoryId`, InventoryIdKey 17, as PoE1; inventory id 0x800 + tab), appended to
the entry's one buffer of 14-byte `0xdf`s, and filled with `0xde`. PoE1 sent the contents only on request; here a full
stash is in every entry (4 × 144 cells at most).

**C→S `0xe7`** (6 bytes, PoE1's tab request `0xc7`): u8 route, u8 stash kind, u16 BE tab index. Vtable
`0x1434fbf90`, writer `0x141f4c920` (u8 at +0x18, u16 at +0x1a); the tick `0x1420fd5b0` sends one per 0xc8 ms from the
deque at local player `+0x3e80`, newest first (as PoE1's `0x142148880`); the push `0x142102cd0` stores the page's
kind (`dl`, page `+0x4f0`) in the entry's byte 0 and the tab (`r8w`) in its u16 at +2. Framed and kept
(`StashTabRequests`), not answered: **PoE1's S→C `0xc8` (tab loaded) was not found on this build.** Neither
dispatcher's cases near the shifted id read "u16 tab, u32 inventory, u8 kind" (the local player's 0xe1–0xe6 are
inventory messages; the factory's 0xe8 class "u8, u16, u32" (reader `0x141f4ea90` → `0x141f5be10`) has no case in
either dispatcher), and no `or …+0x3e], 2` sets the loaded bit in place.

**Moves.** The grid's moves (`0x2a` / `0x99` / `0x2c`) name the tab's inventory id; `InventoryOf` takes the tabs, so
pick up, place, swap and stack work in a tab as in the inventory.

**Saved per account.** `Account.Poe2Stash` (the account's row in `data/saves.db`, through Auth): "resolve" returns it
(`Stash`); a move that changes the stash sends `"set_items"` with `Items` and `Stash`, which
`AccountService.SetItemsAndStash` writes in one `IAccountStore.UpdateCharacterAndAccount` (`SqliteAccountStore`: one
transaction), so an item moved between the inventory and the stash is saved in one place. Other moves save the
inventory alone, as before. Two sessions of an account may overlap (a second login, or a save still on its way during a
character switch), and each save is a whole snapshot, so "resolve" numbers every load (`Session`) and Auth refuses a
"set_items" of a session once a newer one loaded the character, or with a stash any character of the account
(`InstanceDirectory.Handle`); the Gateway then closes the refused session.
On entering, a saved item on a taken cell (or of another inventory id) goes to the first free cell of its tab, then of
any tab; items of an unknown type are left out, as the inventory does.

**To check live** (Gateway with `Game_POE2_TRACE=1`, in the camp):
1. Entering: no client complaint on `0x23` (the tab records) or the `0xdf` buffer (its four row-26 inventories at
   0x800–0x803).
2. Click the stash: the log shows `0x98 open ui kind 1 (stash)` and the panel opens with tabs "1"–"4". If it does not
   open, note any C→S message after the click (a stash-specific use message would be the real trigger).
3. Switch tabs: a C→S chunk starting `00E7 00 00 000n` means the client did not take the loaded bit, and its page stays
   empty; the S→C tab-loaded message is then still needed (search the instance handlers for a reader of u16 tab, u32
   inventory id, u8 kind that sets `+0x3e |= 2` on a tab record under local player `+0x3b10`).
4. Drop an item from the inventory onto a tab cell: C→S `002C 00 00000800 …`, two `0xde`, the log line
   `… items and … stash items saved`; take it out again (`002A 00 00000800 …`). Relog (and with another character
   of the account): the item is in the tab where it was left.
5. Ctrl + click: `0x101` / `0x102` / `0x106`, handled in wave 52.

## Wave 52 — Ctrl + click: quick sell, quick stash moves (2026-11-29)

Static, on build 26744644 (none of it seen live yet). Code: `InstanceStashPoe2` (`ReadQuickDeposit`,
`ReadQuickDepositAffinity`, `ReadQuickWithdraw`), `InstanceSessionPoe2.Stash.cs` (`QuickDeposit`, `QuickWithdraw`,
`MoveWhole`), `InstanceSessionPoe2.Shops.cs` (`CtrlClickWithVendor`, `Sell`), tests in `StashPoe2Tests`, `ShopPoe2Tests`.

**What PoE2 does** (public guides; no official source): Ctrl + left click sells an inventory item to the open vendor
and moves items between the inventory and the stash (an affinity tab takes its items whatever tab is shown); a vendor
with a Disenchant option opens it on Ctrl + click of the NPC, Alt + click opens Buy or Sell. Right click uses an item
(wave 50, `0x70`); Shift + click splits a stack (`0x99`, wave 31) and moves items in a trade (`0xd4`, wave 44).

**The grid's handlers.** Every item grid (vtable `0x142fee468` and 24 others) has the left click at slot `+0xae8`
(`0x140456dd0` → `0x140476080`: `0x2a`, or `0x99` with the split window), and **Ctrl + click at `+0xb10`,
`0x140476f80`**. The grid's `+0x6f8` is its inventory, whose `+0x144` is the Inventories row (0 MainInventory1, 0x61
ExpandedInventory1, 0x1a StashInventoryId …); `+0x720` is the game UI, whose virtuals say which panel is open.
`0x140476f80` reads the local player's entry in a 0x1c-byte table (`[+0x490]`): a trade id other than -1 sends
`0xd3` (x = y = 0xff, wave 44). With no trade, in this order:
- the vendor window open (UI `+0x6d8`) and the grid the main inventory (row 0 or 0x61): **C→S `0xad`** (8 bytes, built
  inline at `0x140477b39`, vtable `0x1434fba00`, writer `0x141f47720`): u8 route, u32 BE item, u8 1 for row 0x61. It
  also stores the item's screen position (`0x1445a50e8`, the fly-to-vendor). So `0xad` is the **quick sell**, not
  PoE1's `0x8a` buy as wave 41 took it;
- other panels (UI `+0x7f8`, `+0x8e0`, `+0x780` the map device `0x107`, `+0x798` `0x109` Expedition, `+0x7a0` `0x10a`
  ThreeToOne, `+0x7a8` `0x10b` DivinationCardTrade, `0xe08`, and `0x108`, `0x112`, `0x11f`, `0x121`–`0x123`,
  `0x126`, `0x128`, `0x129`, `0x83` for the league panels): each sends its own message with flag 1 from the main
  inventory and 0 from the panel's own inventory;
- the stash open (`0x1415a44a0`, Shift read through `GetKeyState(VK_SHIFT)` `0x142e9db68`): `0x14047a0b0`, which sends
  one of the three below (PoE1's `0xe0` / `0xe1` / `0xe3` with the route byte; the stash kind byte carries the flags).

| Id | Bytes | Builder (vtable / writer) | Layout | PoE1 |
|---|---|---|---|---|
| `0x101` | 20 | `0x142123fe0` (`0x1434fc968` / `0x141f4e300`) | u8 route, u16 BE tab, u32 BE item, u8 kind \| flags << 6, u16 token, u64 | `0xe0` into the tab shown |
| `0x102` | 11 + 3n | `0x142124100` (`0x1434fc028` / `0x141f4e5c0`) | u8 route, u32 BE item, u8 kind \| flags << 6, u8, u8 (token), u8 n, n × (u16 BE tab, u8 affinity) | `0xe1` affinity tab |
| `0x106` | 12 | `0x142124250` (`0x1434fc5a8` / `0x141f4eb60`) | u8 route, u16 BE tab, u32 BE item, u8 kind \| bulk << 7, u16 token | `0xe3` out of a tab |

No quick equip was found: none of the handler's messages names an equipment slot, so equipping stays pick up + place
(wave 40). The Ctrl + click on a *shop* item is not in `0x140476f80` (the shop grid fails the main-inventory check and
falls through to the panels); its message is not found.

**The session.** `0xad` with a main inventory item and the vendor window open sells it as `0xae` sells the held item
(`Poe2Shops.SellPrice`; `0xde`, `0x2db`, saved); an id of the open shop's lines still buys (wave 41), so nothing breaks
if the reading is wrong. `0x101` / `0x102` move the main inventory's item (the item ids count per inventory and these
name none; the handler sends them from the main inventory) into the tab (`0x102`: the first tab named), onto its
stacks first; `0x106` moves the tab's item into the main inventory. Whole or nothing (room checked first); each move
is `0xde` from, `0xde` to, and saved with the stash in one call. Since the slots stack to CurrencyTab_StackSize ("Special
stash tabs"), `0x106` takes one inventory stack and its bulk bit as much as fits; `0x101`'s u64 names a Map page. `0x101`, `0x106` are framed; `0x102` is measured by its count.

**To check live** (`Game_POE2_TRACE=1`):
1. Una's "Buy or Sell items", Ctrl + click a flask in the inventory: expect `00AD 00 <item> 00`, the flask gone, the gold
   up (3 for a Lesser Life Flask). If another id comes, it is the quick sell; `00D3` means the client thinks a trade is
   open.
2. Ctrl + click a shop item: note the id (expected not `00AD`).
3. The stash open on tab 1, Ctrl + click an inventory item: `0101 00 0000 <item> 00 ....`, the item in tab 1; Ctrl +
   click it in the tab: `0106 00 0000 <item> 00 ....`, back in the inventory. A `0102` (affinity) is unlikely with
   normal tabs only.
4. Ctrl + click with nothing open: whatever comes (if anything) is the quick equip's message.

## Wave 53 — stash folders (2026-11-29)

Static on Steam build 26744644; "Create new folder" seen live (2026-11-29: the button had stayed greyed, the folder
now appears). Code: `InstanceStashPoe2` (`MoveTabId`, `ReadMoveTab`, `TabList`, `Folder`, `FolderIndex`),
`InstanceSessionPoe2.Stash.cs` (`MoveStashTab`, `StashTabs`), the account's `Poe2StashFolders` (Auth
`"set_stash_folders"`, `resolve`), tests in `StashPoe2Tests`.

- **C→S `0xf1`** (8 bytes; builder `0x142102fb0`, writer `0x141f4d730`, PoE1's `0xd1`): u8 route, u8 stash kind, u16 BE
  tab, u16 BE folder. The folder is a folder's index (move the tab in), `0xffff` (take it out), or the tab's own index
  ("Create new folder" in the panel, `0x140b37590`, or the tab editor's folder option `0x1402ad230`). For an existing
  folder or `0xffff` the client moves the tab itself; for a new folder it disables the panel's button and waits.
- **S→C `0x14e`** (the tab list again, PoE1's `0x136`; reader `0x142168370`, handled in the local player's pre-filter
  `0x1420fd9b0`): u8 route, u8 kind, then the same list as the `0x23` entry. The button is enabled again only where the
  panel builds a new folder button from that list (`0x140b3aa78`), so every `0xf1` is answered with the whole list.
- **A folder** is a tab record of StashType 16 (`Folder`) after the normal tabs (index = tab count + folder), with
  inventory id 0 and not loaded; each normal tab's parent (+0x3a) names its folder. The panel shows a folder only
  while a tab is in it, so an emptied folder is removed and the later folders move down one index.
- **Saved** per account as the folders' names and their tabs' indices; a folder's `0xed` renames it (wave 57).

Not done: dragging a tab onto a normal tab (answered with the list unchanged), the tab order `0xec`, `0xef`.

## Wave 56 — the microtransaction shop: points, purchases, owned cosmetics, equipping (2026-11-29)

On build 26744644. Seen live 2026-11-29: the balance, `/points` and a purchase. The owned lists' crash fix and
equipping are static only. Code: `InstanceShopPoe2` (the messages),
`InstanceSessionPoe2.Microtransactions.cs` (the session), `Poe2Microtransactions` (data/poe2/mtx.json,
`scripts/re/poe2/mtx.py`), `Account.Poe2ShopPoints` / `Poe2Microtransactions` (saved by Auth's "set_shop"), tests in
`MtxShopPoe2Tests`.

**The catalogue is not ours.** The shop's categories, items, prices and art come from the web: the client's
EShopResource requests "shop data" over HTTPS (Client.txt: `[EShopResource] Attempting to request shop data`, then
`Loaded cached shop data from disk`) and caches it in `%LOCALAPPDATA%\Path of Exile 2\ShopData\<sha256>.json`
(1.4 MB here, `{"retrieved-at", "data": [...]}`; each item: `id`, `name`, `cost`, `guild`, `items` for a bundle,
`itemHash`, `forSaleIfOwned` ...). Site settings and the featured pages come the same way; the item videos from
web.poecdn.com. On our server the client loaded its cached catalogue and played a shop item's video (Client.txt,
2026-11-29): the listing needs nothing from us. Nothing here writes the cache or the client's files.

**What goes over the instance connection** (all to the local player, u8 route 0 after the id; C→S builders found as
in wave 47, readers through the factory `0x142180510`, the local player dispatcher `0x1420fd9b0`, whose four switches
cover 0x43–0x36f):

| Id | Dir | Layout | Where | Confidence |
|---|---|---|---|---|
| `0x144` | C→S | u8 route (3 bytes) | the shop opening (`0x140716e20`, with `0x225`), the details pages (`0x140d9ca10`, `0x140da3110`, which then show `+0x42f0`) | high: seen live `014400` with every shop open |
| `0x14a` | S→C | u8 route, u32 BE points → local player `+0x42f0`, u32 → `+0x42fc` (added to the points by the console details panel `0x140d90db0`), u32 the guild's points → `+0x42f4`, u32 → `+0x42f8`; listeners `+0x2530` | class `0x1434fc068`, read `0x141f552a0`, case `0x14210044a` | high for the layout and `+0x42f0` (the label `player_mtx_points_label` formats it, `0x140282040`); the other three are sent 0 |
| `0x140` | C→S | u8 route, wstr the item's catalogue `id`, wstr (empty from the cart), u32 BE its `cost`, u8 1 = guild item | vtable `0x1434fbb80`, writer `0x141f50410`, built by `0x1406bd290` | high for the layout (writer and builder read); not seen live |
| `0x141` | S→C | u8 route, u16 BE result | the "u8, u16" class `0x1434fb5e8`, case `0x1421005ad` → listeners `+0x24b0` | medium-high: the purchase manager's handler `0x140718d50` takes the u16 (0 = next item, then PurchaseComplete) |
| `0x225` | C→S | u8 route, u8 lists (PoE1's `0x1f2` bits) | vtable `0x1434fbfb0`, writer `0x141f52450` | high: seen live `02250007` (shop) and `02250001` |
| `0x227` | S→C | u8 route, u32 BE n, n PoE1 records (u8, u32 BE MtxTypes HASH32, u32 BE id, raw u64, wstr, wstr, u8, u8 0, u8 0), u8 list bits (0 records → `+0x40e0`, 1 store owned → `+0x40f8`, 3 guild → `+0x4110`) | class `0x1435215e8`, read `0x142172360`, record `0x141f40c20` (the last two bytes are two optionals, `0x141f5add0` / `0x141f5af80`), case `0x1420ff850` | high: reader and handler read |
| `0x228` | S→C | u8 route, u8 flags (bit 0 guild → `+0x4140`, else `+0x4128`; bit 1 report the last one as new), compact count, a Hideouts row byte each (16-byte entries: the row and its table) | read `0x1421725f0`, case `0x1420ff9de` | high; sent empty, after an `0x229` |
| `0x229` | S→C | u8 route, 16 raw bytes: one bit per Hideouts row (85 rows, row r = byte r/8 bit r%8) → the bitset at local player `+0x4020`, sized on the first one (`+0x3f4d` set) | class `0x143520c58`, read `0x142170b80`, case `0x1420ffae1` | high: PoE1's `0x1f6`; sent all clear |
| `0x22c` | C→S | u8 route, u8 MicrotransactionSlot Id, u32 BE record id (0 = unequip), u8 option (9 bytes) | vtable `0x1434fc718`, writer `0x141f52580`; Equip `0x140ea4bd0`, unequip `0x140ea7420` (cosmetics class vtable `0x14316a4d8`) | high: writer and both senders read; not seen live |
| `0x226` | S→C | u8 route, u8 n records (as `0x227`'s, upserted by id into `+0x40e0`), u8 n worn (u8 slot, u32 BE record id, u32 BE hash, raw u64, u8 option), u8 n skill slots (u32 raw key + target `0x1426a2030`), u8 n of a 32-byte list, u8 flags (bits 0–2, default 1) | class `0x1435211b8`, read `0x142171f50`, dispatcher `0x1421160a0` case `0x14211806c` (worn table `+0x7b38`, 0x3d slots of 24 bytes, emptied first) | high for the layout (PoE1's `0x1f3` with the route); not seen live |
| `0x16` | C→S | u8 route, compact wstr, u8 n + n × u32 BE linked items | vtable `0x1434fc698`, writer `0x141f46140`, sender `0x14211e460` | high: seen live (`0016 00 0001 2F 00` was "/") |
| `0x18` | S→C | u8 route, PoE1's chat line `0x17` (wstr sender, wstr text, wstr guild, u16 flags, u8, u8, 8 bytes, u8, u8 n) | read `0x142160660` → `0x1421b7970`, instance case `0x142132e78` | medium: reader matches PoE1's field for field; not sent live yet |

*The purchase.* The cart's buy (EShopCart::DoBuyAction `0x1407bbe50` → `0x1407186c0`) queues the cart's items in a
purchase manager (singleton `0x140718570`: queue `+0x88` of 0x50-byte entries, index `+0xa0`, ready `+0xac`, timer
`+0xa8`); its tick (`0x1407145f0`) sends the item at the index (`0x1406bd290` → `0x140`) when ready, then waits.
`0x141` code 0 moves to the next item 0.2 s later and, after the last, plays PurchaseComplete; any other code is shown
from the language's BackendErrors table (`0x1425dcef0`) and ends the purchase (`0x140719190`). So every `0x140` gets a
`0x141`. The codes used are BackendErrors rows + 1, as PoE1's `0x12d` (the + 1 is not checked on PoE2):
102 MicrotransactionDoesNotExist, 93 MultiplePurchasesNotAllowed, 257 NotEnoughPointsForTransaction.

*The grant.* MtxTypes column 18 is the catalogue's item id: 837 of the cached catalogue's 881 cosmetics match one,
every match with the catalogue's `itemHash` as its HASH32 (the 44 others are "Guild..." copies of personal items).
`scripts/re/poe2/mtx.py` writes those MtxTypes rows that have an MtxTypeGameSpecific row (6193) to
`data/poe2/mtx.json`; a purchase finds its row there, so the server needs no copy of the web catalogue. Bundles,
mystery boxes and stash tabs have no MtxTypes row (`itemHash` 0): they have their own branches (*Bundles* below, waves
57–59); guild items are refused (no guild, no guild points), as is an item already owned. A successful item pays its
`cost` (as the client sends it) from the account's points and is owned: the server answers both owned lists (`0x227`
records and store owned), `0x14a` with the new balance and `0x141` 0, in that order, and saves the points and the owned
list with the account. The owned record's id is the MtxTypes row + 1, its hash the HASH32, as PoE1's MtxCatalog.

*The order, and the greyed Equip button* (live 2026-12-01: a cosmetic or a pet bought in the shop showed its Equip
button greyed). The 0x141 handler (`0x140718d50`), after the cart's last item, plays PurchaseComplete, shows the
ClientStrings message and at once refreshes the shop's open page: shop panel `0x1407704f0`, its page list `+0x4c8`
indexed by `+0x388`, the page's vtable `+0x410`. The item page (EquipButton "equip_button_bottom", the button at
`+0x438`, vtable `0x143087078`, built by `0x1407bf200`) refreshes in `0x1407d0500`: it shows the button when the item is
the player's (`0x1407d07b0`) and sets it enabled (`0x1427c1cf0`) only when `0x1407d0ac0` is true, that is when the
catalogue item's `itemHash` (`+0xa8`) has an MTXTypeGameSpecific row (`0x140eb25e0`) whose hash (`+0x10`) is in the owned
records list (local player `+0x40e0`, the `0x227` list 0). With the server's old order, `0x141` first and the lists
after it, that refresh ran before the new record was in the list, which explains the greyed button; reopening the page
refreshes it again (the page's open, `0x1407d33e0`, calls the same `+0x410`), and the cosmetics panel could still
equip the item, as the 2026-11-30 log shows. Whether anything else refreshes the page on a later `0x227` (its replace,
`0x1421024d0`, fires the records' events `+0x2e30` / `+0x2cb0` / `+0x2d30`) was not traced.
Every purchase now sends what it grants first (`InstanceShopPoe2.Completed`: the owned lists, a box's `0x238`, a tab's
`0xdf` and `0x14e`), then the balance, then `0x141`. The Equip click itself (`0x1407c6a80` → `0x1407c6e20`) finds the
record by hash with record byte `+0x08` bit 0 clear (sent 0) and opens the "Equip Cosmetic" menu.

*The owned lists.* `0x225` was not framed before (the shop's lists stayed unanswered): now records and store owned get
the account's owned microtransactions, hideouts and the guild's lists empty. Live 2026-11-29, the first answer to the
shop's `0x225 07` (`0x227` 0, `0x227` 1, `0x228`, all empty) crashed the client at `0x1408d66a5` in `0x1408d65e0`.
That function is the hideout test, not the cosmetics' one. Its argument is a Hideouts row (93 bytes: the `0x5d` the
divide recovers). A row with IsEnabled (`+0x32`) and an MtxType (`+0x45`) is looked up in the `0x228` lists (`+0x4128`,
the guild's `+0x4140`). Any other row is looked up in the bitset at `+0x4020`, and nothing checks that the bitset exists.
Only S→C `0x229` sizes that bitset, from the Hideouts row count (`0x1401f4d50`). The `0x228` set the hideout list's loaded
flag, so the shop drew its hideout tiles, and the bitset was read through a null pointer. The record layout was never
at fault. Now an `0x229` (no hideout unlocked) goes before every `0x228`, and `SendOwnedLists` is on again (default
true; `Game_POE2_MTX_LISTS=0` turns the lists and the worn table off).

*Equipping.* The Equip button calls the cosmetics class's equip method (`0x140ea4bd0`: record id, slot, option). It finds
the record in the records list (`+0x40e0`) and sends `0x22c`; an effect that resets data asks first. Unequip
(`0x140ea7420`) sends record 0. The client changes nothing until the server answers. The answer is `0x226`, PoE1's
`0x1f3`, handled by another dispatcher (`0x1421160a0`, which also takes `0x232` one slot, `0x233` / `0x235` skill
slots). The handler empties the 0x3d-slot worn table, fills a slot per entry, and fires each changed slot's listeners.
Its records are upserted by id into the local player's records list (`0x142107210`), so a worn item is known as owned
even before the shop asks. The server keeps the worn cosmetics per character (`Character.Poe2Cosmetics`: slot,
MtxTypes HASH32, option; Auth's "set_cosmetics", returned by "resolve"). It wears only an owned microtransaction's
record (its row + 1) in a MicrotransactionSlot Id from 1 to 60, and answers every `0x22c` with the whole table, so a
refused pick leaves the client as it was. On entering an area it sends the table again when something owned is worn.
The pets are slots 18 and 19.

*Bundles.* No game table lists a bundle's contents (MtxTypes, MicrotransactionCombineFormula and ShopItemToStashId
have none): they are only in the catalogue, where a bundle is an item with `items: [{quantity, item}]`, each `item` a
whole catalogue item, never a bundle (the parser `0x140eb0bb0` reads `items` into the item's `+0x1c0`, 0x28-byte
`{wstr id, u32 quantity}` entries, and parses each content as an item of its own; `cost` is `+0x110`, `baseCost`
`+0x114`, `forsale` / `forSaleIfOwned` the bytes `+0x129` / `+0x12a`, "discounted" `+0x12b` when baseCost > cost).
`mtx.py` writes them to `data/poe2/mtx-bundles.json` from the cached catalogue: 115 bundles of the 2026-11-29
catalogue, 573 cosmetic parts (all in `mtx.json`, by id or else by `itemHash`: `TransmutedPeddlersRain` is MtxTypes'
`GuildTransmutedPeddlersRain`) and 25 others (`itemHash` 0: stash tabs, `CharacterSlot`, `GuildMemberSlot`, mystery
boxes). 99 bundles are cosmetics only; 4 mix tabs and cosmetics (`CurrencyHoardersBundle`, `SpeedrunnersMappingBundle`
...); 10 are tabs, slots or guild slots alone, 2 mystery boxes. Supporter packs and point packs are not in it: they
are the payment packages (`EShopPaymentPackages`, `packageContents`, bought through Steam), never a `0x140`.
- The cart sends a bundle like any item: DoBuyAction collects the cart entries' ids (`0x1407bc3b0`) and the purchase
  manager queues one entry each (`0x1407186c0`), with the item's `cost` (`+0x110`) and its byte `+0x128`; nothing
  expands a bundle or lowers its price for parts owned (the shop only shows ClientStrings `ShopPanelPartiallyOwnedItem`
  "{0}/{1} Already Owned"). So one `0x140` with the bundle's id and cost, answered by one `0x141`.
- The server (`InstanceSessionPoe2.Bundles.cs`, one branch at the top of `Buy`): a guild bundle is refused (no guild
  points); every part that is not a cosmetic must be accepted by `IPoe2ShopPartGrants.CanGrant` (for the stash-tab,
  account and mystery-box work; none yet, so such a bundle is refused as MicrotransactionDoesNotExist and the log
  names each part), else the whole bundle is refused before anything is paid; a bundle whose parts are all owned
  cosmetics is refused as already owned; then the client's price is paid (a mismatch with the catalogue's cost is
  logged), the cosmetics not owned are owned, the other parts granted, and the account saved. Partly owned bundles
  cost the full price, as the client asks it.

**Buy Points.** The page's Buy Points (EShopPointPage::BuyPoints `0x140765c20`) buys one of the payment packages the
server sends (C→S `0x15b` → S→C `0x15c`, then C→S `0x145` with two wide strings for the packages list, answered by a
string message, `0x158` / `0x159`, not decoded) through EShopPaymentPackagePurchaseHandler: on Steam
BuyPackSteamAsync (`0x14075b680`, C→S `0x156`, `0x150` with four strings), then the Steam overlay's
MicroTxnAuthorizationResponse (SteamMTXAuthorizeResultHandler). The amounts are fixed packages and the money step is
Steam's: there is no client text entry for an amount, and no server message opens one. The options:
- *A chat command* (done): the chat box is a real text entry, and C→S `0x16` brings every line the client does not
  handle itself (Commands.dat has no "points"). `/points <amount>` adds, `/points set <amount>` sets, `/points` shows;
  digits with `,`/`_` separators, clamped to the client's u32 (4 294 967 295), an add stops there. Answered with a chat
  line (`0x18`) and the balance (`0x14a`), so an open shop's label follows. The first `0x144` of each session also gets
  a chat line saying so.
- *Payment packages that grant on click*: the packages JSON (`0x159`?) and the Steam purchase messages are not
  decoded, and the client would wait for Steam's authorisation callback, which only Valve sends. Not done.
- *A local page at the button's URL*: the Steam client's Buy Points opens no URL (it is the overlay checkout), and the
  web URLs are in the exe: patching the client is ruled out. Not possible.

**Not done.** *The pet itself.* The worn table marks the pet worn, but a pet in the world is a server object. Pet.dat
maps the MTXTypeGameSpecific row to its object type: Bandit Otter Pet (MtxTypes 6215, `Metadata/Items/Pets/WhiteOtterPet`)
is Pet row 477, `Metadata/Pet/OtterPet/WhiteOtter` (GameSpecific row 7725, `.ot` / `.ao` / `.act` in the bundles). No
pet object is spawned: its `.ot` components, its creation blob and how it follows the player are not decoded. The model's
cosmetic references are not sent either (PoE1, Agents/docs/protocol/23 §3), so a worn skin or effect may change nothing
on the character until those are decoded. Also not done: the Cosmetics tab's other C→S messages (`0x22d`–`0x231`, the
skill-slot picks, the toggles that write `+0x8121` / `+0x8122`), the single-slot `0x232`, guild points, bundles (their
contents are only in the web catalogue), mystery boxes, and `0x15b` / `0x145`.

**To check live** (Gateway with `Game_POE2_TRACE=1`, `data/poe2/mtx.json` written):
1. Open the shop: `=> 0x14a shop points N`, the chat line about `/points`, then `0x227 owned list 0` / `1`, `0x229
   hideout unlocks`, `0x228`. The shop's top bar shows N points and the client does not stop. If it stops anyway, note
   the address, then try `Game_POE2_MTX_LISTS=0` to compare.
2. Type `/points 1000` in the chat box: the log shows `shop: /points add 1000: N -> N+1000` and `shop points ... saved`;
   the chat shows the line, the shop's balance changes. If nothing comes back, the trace shows whether `0016 00 ...`
   arrived; if the chat line is not drawn, try S→C `0x0d` (u8 route + wstr, the message box) instead.
3. Buy a cosmetic of 50 points or less (a pet): C→S `0140 00 <wstr id> 0000 00000032 00`, `=> 0x227 owned list 0` /
   `1`, `=> 0x14a`, `=> 0x141 purchase result 0` (in that order), the balance down, the item shown as owned (ALREADY
   OWNED), its page's Equip button enabled at once, and listed in My Cosmetics. A BackendErrors text instead of
   PurchaseComplete: note it (the code's + 1 may be off by one).
4. Buy it again (refused), a stash tab bundle (refused, "Microtransaction does not exist" if the + 1 holds), and with
   too few points. Buy a cosmetics bundle (an armour pack): one `0140 00 <wstr bundle id> ...`, `shop: bought bundle
   ...: N cosmetics owned`, one `0x141` 0, PurchaseComplete; buy it again: refused as already owned. Relog and change
   area: the points and the owned items stay (account `saves.db`).
5. The owned pet: its Equip button is enabled. Click it: `022C 00 12 00001848 00` (slot 18, record 6216), `shop:
   cosmetic slot 18 wears BanditOtterPet`, `=> 0x226 worn cosmetics: 1 records`, `1 worn cosmetics saved`; the
   button turns to Unequip. Change area or relog: the `0x226` comes with the area. No otter appears (no pet object yet).
   Unequip: `022C 00 12 00000000 00` and slot 18 emptied.

## Wave 94 — worn cosmetics drawn: skins, weapon effects, attachments, pets, stats (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. **Off by default:** `Game_POE2_MTX_DRAW=1` turns it
on; set it for the Gateway and for Auth (Auth draws the character screen). Code: `Poe2CosmeticLooks` (Core/World: the
data and the dressing), `InstanceSessionPoe2.CosmeticLooks.cs`, `PetObjectPoe2`, Auth's `Poe2Preview` through
`Poe2CosmeticLooks.DressPreview`; `scripts/re/poe2/mtx_looks.py` → `data/poe2/mtx-looks.json` (60 slots, 5273 looks,
490 pets; `ElderDarkseer` has no .ot; run after `mtx.py`, 13 s). Tests: `CosmeticLooksPoe2Tests` (15).

**Why nothing was drawn.** The worn table `0x226` (wave 56) only fills the client's 0x3d-slot table, from which the
client draws cursors and flask skins itself. Everything worn on the character comes from the player object's
**Inventories** records, which the character screen reads too and which the server sent without a cosmetic. PoE1 does
the same (protocol/23 §3, `Program.Equipment.cs` `Looks`); the PoE2 record is PoE1's with the slot byte first.

**Decoded.**
- *The record's two cosmetic references* (record reader `0x1426d6940`, type u8, 0 = empty): `0x1426d6520` → `+0x18`,
  a u16 ItemVisualIdentity row (getter `0x140788e40`) then the u32 MTXTypeGameSpecific HASH32 and a u8 (skin,
  attachment, character effect); `0x1426d66f0` → `+0x40`, a u16 ItemVisualEffect row (getter `0x14175bf20`), the same
  u32 and u8 (weapon effect). Then the stance, the item's own ItemVisualIdentity and three u8s. The worn hash is the
  MtxTypes HASH32 (`mtx.py` keeps only rows whose hash is also MTXTypeGameSpecific's).
- *The visual slots* (the update's per-slot setter `0x141d92070` takes any slot below 0x1f; a sorted list at component
  `+0x120`, 0x88 bytes a slot): `MicrotransactionSlot._7`. The item slots 0–5 hands, 6 body, 8 helmet, 9 gloves, 10
  boots, 14–15 rings, 16 belt, 17 amulet (Inventories row byte 23); cosmetic-only 7 back, 18 character effect, 19
  footprints, 20–21 helmet attachments, 22 hip, 26 character skin; 31 is "none" (pets, portal, HUD, cursor, flasks,
  charms, portrait, social frame, Weapon Added Effect, skill gem effects, shapeshift skins). `_11` is the slot's group,
  `ItemisedVisualEffect._8` the groups a cosmetic fits.
- *ItemisedVisualEffect* (4783 rows of 283 bytes): `Mtx`, `VisualIdentity` (the art of every wearable group),
  `VisualEffect` (all 240 weapon effects), `Stats` + `_7` (footprints `footstep_effect_variation`, apparitions
  `imp_variation`), `_8` the groups.
- *Pets:* `Pet.dat` (491 rows) gives each pet's MTXTypeGameSpecific row and object type; `Metadata/Pet/Pet.ot` has
  Positioned, Stats, Pathfinding, Buffs, Life, Animated, Actor, PetAi, Functions (436 of the 490 shop pets exactly).
  PetAi (reader `0x141ddc120`, from the type vtable `0x1434e8a80`; writer `0x141ddc0c0`): u32 owner object → `+0x34`,
  then a u32 → `+0x70` (PoE1's was the owner alone).
- The character screen reads the same record (`0x1426c41a0` → `0x1426c3d80` / `0x1426c3f50`). No PoE2 portal object
  exists on the server yet.

**Built** (with `Game_POE2_MTX_DRAW=1`).
- *Dressing* (`Poe2CosmeticLooks.Dress`): a skin or attachment in the item record's first reference (only with an item
  in the slot), a weapon effect in the second, a cosmetic-only slot as its own record (type 1, the art as both, no
  stance); a cosmetic whose groups miss its slot's group, or an unknown hash, draws nothing.
- *Session:* every look the session sends (`WornLooks`) is dressed, so an equipment change keeps the skins. On entering,
  after the worn table: the dressed look (`0x2f9` to Inventories, component 8; the hands with `Game_POE2_HAND_LOOK`),
  the cosmetics' stats (`0x1d3`, all three lists; slot 55's skill gem effect stats are left out) and the pets; again
  after a pick (`0x22c`) that changed something. An emptied cosmetic-only slot gets an empty record, a dropped stat 0.
- *Pets:* one object per worn Pet slot (18 right, 19 left, 6 cells out), `0x2f7` under the Pet.dat type, team 0, PetAi
  naming the player, Animated u8 0; a pick removes the old pets (`0x2fa`) first; `PetTick` walks a pet more than 14
  cells away back to its spot with `0x64` on `GridPath`. A type the blob cannot write (Brackets, StatTracking, NPC,
  shared timers) is logged and not spawned.
- *The pet's speed* (live 2026-12-01: a LandSharkPet "teleported now and then"). The client walks a pet told a `0x64` at
  its own Positioned speed (`0x141dda660`: the type's Pathfinding base_speed × (1 + the pet's own stat `0xec` / 10000) ×
  …); a pet's Stats carry only its maximum life, so 37: `Metadata/Pet/Pet.ot`'s `base_speed = 37`, and the only five
  pet `.ot`s of 511 under `Metadata/Pet/` that set one (GoblinBandDrums/Lyre, LineOfAntsBase, PotFabrication1/2) also
  set 37. The server's estimate ran at the player's speed × 1.15 (85.1 cells/s with `Game_POE2_MOVE_SPEED=100`, every
  pet move in the 2026-11-30 logs). A `0x64` bends a lagging object back onto the server's line but does not close a lag
  along it, so the gap grew with every second of following until a move came 46 cells or more from the client's pet,
  which the client hard-sets (`0x1421593c8`): the teleport. Replaying every pet `0x64` of the thirteen 2026-11-30 session
  logs against that client handling at 37 cells/s gives a snap at a gap of 46.1–61.0 cells about every 1.1–1.4 s of
  continuous following (e.g. `gateway-dodge-session.log` 19:16:44.755, client (406, 287) → server (364, 311), 48.4
  cells), and stops with the client's pet a median 23 cells short of where the server had it. `PetObjectPoe2.Speed`
  (37) is now the estimate's speed, so no move lands far from the client's pet.
  *Ground truth for the rest:* no capture of an official server holds a pet (the PoE1 captures, 2026-10-29/30, are
  local and hold none); no `.ot` key, stat or GameConstants row gives a follow distance, so the 14 / 6 cells stay ours.
  Five pet `.ot`s (TriceratopsPet, LightningTriceratopsPet, JusticeGriffonFoalPet, GiantRat, OtterPet/Otters) handle
  `Positioned.on_position_set` with GGG's comments "when forced-teleported to owner" / "when teleported to owner": the
  official server puts a pet that is left behind beside its owner. At what distance is not in the client. Built: a pet
  whose estimate (at 37) is 46 cells or more from the player is stopped (`0x64` 0, 0) and put on its spot beside the
  player with `0x1dd` (Positioned's position set, which those hooks answer), then follows again (`PetTeleport`,
  `TeleportPetToOwner`; log `cosmetics: pet 0x…: 46 cells or more behind, put beside the player at …`). The 46 is the
  client's own `0x64` snap distance (`0x1421593c8`), the user's choice of trigger, not GGG's. With the player at 74
  cells/s the pet is put beside it about once a second of running; at 37 it does not fall behind.
  *The reverted try (0cd52ec):* it sent the pet the player's `movement_velocity_+permyriad` and, worse, let the estimate
  run on past each waypoint (`MonsterWalk.Overrun`/`WalkOn`) without a stop: at its spot the estimate overshot the
  goal by a cell each 33 ms frame, so every frame went a `0x64` of the opposite diagonal (`gateway-pet-shaking.log`
  07:27:35.052–35.448, (−127,−127) at (335, 238) and (127, 127) at (333, 236) round the goal (334, 237); 07:27:37.988–
  39.077, 33 alternating moves round (266, 266)): the shaking. Walking at the player's speed it also reached its spot
  (6, 3) cells from the player, 6.7 cells, which reads as "under" the player; the original pet never got there.
- `Game_POE2_MTX_LISTS=0` still turns off the worn table and the drawing with it; `Game_POE2_EQUIP_LOOK=0` turns off the
  look updates (the stats and pets still go). Logs: `cosmetics: look: …`, `… stats: …`, `… pet 0x… <type> …`.

**To check live** (Gateway and Auth with `Game_POE2_MTX_DRAW=1 Game_POE2_TRACE=1`, after `mtx_looks.py`). 1. A body
armour skin while wearing body armour (`cosmetics: look: slot 6 skin …`, the model changes; a "Buffer Underflow" is
unlikely, the record keeps its size). 2. A weapon skin and a weapon effect on the main hand. 3. Back and helmet
attachments (visual slots 7, 20), and gone on unequip. 4. A pet (the Bandit Otter, slot 18): it appears and follows,
no life bar, does not block; gone on unequip; if the create stops the client, try a plain pet (the Kiwi). 5. Footprints
and apparitions. 6. The character screen after logging out. 7. Armour off and on with a skin worn.

**Not done.** The official distance of the teleport to the owner (46 is ours). The pets' idle-relaxed animation and talking-pet audio (PoE1's `pet_slot1` / `pet_slot2`), their second
PetAi u32 (sent 0), Positioned's "not blocking" flag, the pause; the portrait (the Player component's u16 is not decoded
on PoE2), the social frame, HUD, charm and flask skins, Weapon Added Effect, shapeshift skins, skill gem effects
(`skill_art_variation`), the footprints' VisualEffect; a level-up's stats update may drop a footprint stat until the
next pick or area.

## Wave 57 — stash tabs bought in the shop, renamed and recoloured (2026-11-29; every tab type 2026-12-01)

Static, on build 26744644 (none of it seen live yet). Code: `InstanceStashTabsPoe2` (the products, sizes, `0xed` /
`0xee`), `InstanceSessionPoe2.StashTabs.cs` (purchase, rename, colour, the slotted tabs' placement),
`InstanceSessionPoe2.Bundles.cs` (bundles with tabs), `Poe2StashLayouts` (`data/poe2/stash-layouts.json`,
`scripts/re/poe2/stash_layouts.py`), `Account.Poe2StashTabs` (Auth's `"set_stash_tabs"`), tests in `StashTabsPoe2Tests`.

**The products.** The cached catalogue (`ShopData/<sha256>.json`, 2026-11-29) has 27 personal stash tab items (tags
`PoE2StashTabs`) and 16 guild ones; none carries a StashType and none has an MtxTypes row. The client's own table
**ShopItemToStashId** (36 rows: `Id2` the catalogue id, `StashId` the StashType row) maps them: `PremiumStashTab` 1,
`CurrencyTab` 3, `MapTab` 5, `PremiumQuadTab` 7, `EssenceTab` 8, `FragmentTab` 9, `UniqueTab` 4, `FlaskTab` 17,
`GemTab` 18, `SocketableTab` 19, `ExpeditionTab` 20, `RitualTab` 21, `BreachTab` 22, `AbyssTab` 23, `DeliriumTab` 15,
`TradeStashTab` 2, the PoE1 leftovers (`BlightTab`, `DivinationTab`, `DelveTab`) and every `Guild…` copy. Two catalogue
ids have no row and are added by name, the only part not read from a table: `StashTab` (the Extra Stash Tab, NormalStash
0) and `RelicTab` (RelicStash 24). The bundles of tabs are catalogue bundles (`data/poe2/mtx-bundles.json`, their
`items`): `StashTabBundle` 6 × `StashTab`, `PremiumStashTabBundle` 6 × `PremiumStashTab`, `QuadTabBundle` 4 ×
`PremiumQuadTab`, `TradeStashTabBundle` 6 × `TradeStashTab`, and the mixed ones (`ExilesStashBundleAncients`
thirteen tabs, `CurrencyHoardersBundle` / `CurrencyCollectorsBundle` a Currency tab and cosmetics,
`SpeedrunnersMappingBundle` / `MappersAzmerianStarterKit` a Map tab and cosmetics). `BuyBundle` appends a bundle's tab parts itself (with its
cosmetics, in one purchase). Refused: `UpgradeToPremiumStashTab` (no ShopItemToStashId row; which tab it upgrades is
not in the cart's `0x140`, maybe its second wstr: not derived), guild tabs without a guild (with one: wave 60).

**Sizes.** StashType columns 3 and 4 are the inventory's width and height, as on PoE1 (18-stash §4): Normal, Premium,
Merchant's, Relic 12 × 12, Quad 24 × 24; the special tabs count their slots' cells (Currency 53 × 4, Essence 88 × 4,
Fragment 18 × 6, Map 12 × 8, Flask 250 × 4, Gem 250 × 2, Socketable 232 × 1, Expedition 24 × 4, Ritual 42 × 1, Breach
13 × 5, Abyss 12 × 3, Delirium 60 × 1, Unique 146 × 4). A bought tab's inventory is `0xdf` with Inventories row 26
(StashInventoryId, kind 17), the type's size, id 0x800 + its index (tabs 4 … after the free four, never moved). The
session takes the sizes from the data at construction (`stashLayouts:`), so a saved tab comes back at its size.

**The purchase.** `Buy` gives a stash tab item to `BuyStashTabs` first: refused as a cosmetic is (guild, price above
the balance; also a stash that would pass 100 tabs); else the price is paid and the server sends, per tab, its `0xdf`,
then the whole list `0x14e` (the new records loaded, `+0x3e` bit 1, so the panel builds the page on the inventory
without asking, as wave 47's tabs), then the balance `0x14a` and `0x141` 0 last (wave 56, "The order"). What the real
server sends is not known (no capture); this is the smallest set that gives the client a usable tab. PoE1's tab-loaded
`0xc8` (the folder wave's `0xe8`, u8 route, u8 kind, u16 tab, u32 inventory) is not needed with the loaded bit and is not
sent. The folders' indices move up by the new tabs (they follow the tabs in the list), which the list tells the client.
With folders that list alone is not enough (live 2026-12-01: a Currency tab bought with four folders was not shown).
The panel's rebuild `0x140b38d30` groups the records by index (a tab in no folder under its own index, the tabs of a
folder under the folder's) and creates a button only for an index it has none for (`0x140c90f70` a tab's,
`0x140c91130` a folder's: button `+0x38` bit 0x02); an index it has a button for is only renamed, moved and recoloured,
and the buttons of indices that are no longer a group are removed (their tabs' pages kept by index, `0x140c91860`). So
the new tab at the first folder's old index kept that folder button. The server therefore sends, before the full list,
one without the folders (every tab out of its folder, the new tabs not in it yet), which removes the folder buttons as
taking each tab out of its folder would; the full list then builds the new tab's button and the folders' anew. Every
bought type goes through it (tests: `A_tab_bought_with_folders_gets_its_own_button`). Folder changes never need it: a
new folder takes the next index, a removed one moves only folders down.
New tabs are named by their number for Normal and Premium ("5" …), else by their StashType Id without "Stash"
("Currency", "Quad", "Essence" …; the real names are not known); premium (`+0x3d` 0x02) is every bought type but
NormalStash. The account saves the tabs and the points in one write (`"set_stash_tabs"` with `StashTabPoints`, a bundle
too), so a paid tab is never lost nor free; `"resolve"` returns them and the session creates them before it places the
saved stash.

**What a tab holds and where** (`Poe2StashLayouts`, `StashPlacement`, `SlotTarget`):
- *General tabs* (Normal, Premium, Quad, PC-bang Premium: StashTabAffinities lists them in every row's ShowInStashes) and
  the Merchant's tab hold any item at any cell.
- *Slotted tabs*: one layout table each, one row per slot, the cell the client shows it at and the item it holds
  (StoredItem / BaseItemType; none: a spare slot). x is FirstSlotIndex; five tables fill one row (y 0: Currency,
  Essence, Delirium, Ritual, Socketable), four name the row in a column the shared schema labels otherwise (Abyss `_8`,
  Expedition and Fragment `SlotSize`, Breach `_6` with x `_5` and the size `_7` / `_8`). **Checked against the client**
  (2026-12-03): every slotted page is the grid page on the tab's one inventory, each slot a grid element limited to a
  rectangle of its cells (`0x140c9f990`, then `0x140434b30` with {x0, y0, x1, y1}), so a slot's cells are inventory
  cells and a click in a slot is the grid's own move (`0x2a` / `0x2c` naming the cell): there is no slot message. The
  pages set the rectangle from the row: Currency (`0x140cb3173`, CurrencyStashTabLayout +0x20 FirstSlotIndex, +0x24
  Width, +0x28 Height), Essence (`0x140cbbce5`), Delirium (`0x140cb44d9`), Ritual (`0x140cecc58`), Augment
  (`0x140cee9be`) the same offsets, y0 0 and y1 Height. The client's "where does this item go in that tab" function
  `0x1425b77e0` (one branch per stash inventory type, each loading its table) reads the other four: Fragment x +0x10
  (FirstSlotIndex), width +0x14, height +0x18, y **+0x21** (the schema's `SlotSize`); Expedition x +0x25
  (FirstSlotIndex), y **+0x29** (`SlotSize`), width +0x2d, height +0x31; Breach x +0x24 (`_5`), y +0x28 (`_6`), width
  +0x2c (`_7`), height +0x30 (`_8`); Abyss x +0x35 (FirstSlotIndex), y **+0x39** (`_8`), width +0x3d, height +0x41.
  So the columns `stash_layouts.py` takes are the client's, for all nine. The fit check stays: with those columns all
  566 slots lie inside their StashType's width × height and none overlap (`stash_layouts.py` stops otherwise). A held
  item goes into its own slot wherever it is dropped, onto what is there; dropped on a spare slot (Generic rows of
  Currency and Essence, Delirium's map slots) it stays there; the CraftingSlot (Currency, Essence: 2 × 4) takes any item
  that fits. Ctrl + click: its own slot, else a spare slot of its type with room, else a free spare slot, else nowhere.
  Stacks in a slot go up to CurrencyItems.CurrencyTab_StackSize and leave one inventory stack at a time ("Special
  stash tabs: sub-stashes and stack limits" below).
- *Special grid tabs* (Gem, Flask, Relic): any cell, only items whose affinities list the tab: an item's
  StashTabAffinityByBaseItemType row and its class category's StashtabAffinityByItemClassCategory row, each affinity's
  StashType rows in StashTabAffinities ShowInStashes (Gem: skill, support, meta and uncut gems, 1238 bases; Flask:
  flasks and charms; Relic: relics). How the client arranges the Gem and Flask pages (PoE1's gem tab sorts its gems
  into sub-tabs itself) is not seen on PoE2.
- *Sub-stash tabs* (Map / Waystone, Unique): their own inventory takes nothing; their items live in sub-stashes, tab
  records with a u64 key and inventories of their own ("Special stash tabs: sub-stashes and stack limits" below).

| Tab (catalogue id) | StashType | Size | Purchase | Contents | Not done / unknown |
|---|---|---|---|---|---|
| Extra Stash Tab (`StashTab`, bundle ×6) | 0 Normal | 12 × 12 | granted | any item, any cell | not renamable (not premium) |
| Premium (`PremiumStashTab`, bundle ×6) | 1 | 12 × 12 | granted | any item | — |
| Merchant's (`TradeStashTab`, bundle ×6) | 2 | 12 × 12 | granted, in the trade list | any item | prices, listing and selling (async trade) not built |
| Currency (`CurrencyTab`) | 3 | 53 × 4 | granted | 37 currency slots, 14 spare, crafting slot; slots stack to CurrencyTab_StackSize ("Special stash tabs") | — |
| Unique (`UniqueTab`) | 4 | 146 × 4 | granted | a sub-stash per category, each unique at its UniqueStashLayout cell ("Special stash tabs") | how the category view lays its items out |
| Map (`MapTab`) | 5 | 12 × 8 | granted | 16 tiers × 6 pages of sub-stashes, waystones by Maps.Tier ("Special stash tabs") | page rename / colour |
| Quad (`PremiumQuadTab`, bundle ×4) | 7 | 24 × 24 | granted | any item | — |
| Essence (`EssenceTab`) | 8 | 88 × 4 | granted | 82 essence slots, 4 spare, crafting slot; CurrencyTab_StackSize stacks | — |
| Fragment (`FragmentTab`) | 9 | 18 × 6 | granted | 22 slots over its 6 rows (2 × 2 keys) | — |
| Delirium (`DeliriumTab`) | 15 | 60 × 1 | granted | 29 item slots, 31 spare (its map slots) | — |
| Flask (`FlaskTab`) | 17 | 250 × 4 | granted | flasks and charms, any cell | the client's ordering (FlaskStashBaseTypeOrdering) |
| Gem (`GemTab`) | 18 | 250 × 2 | granted | gems, any cell | the client's sub-tabs |
| Augment (`SocketableTab`) | 19 | 232 × 1 | granted | 223 rune / soul core slots | its sub-groups' pages |
| Expedition (`ExpeditionTab`) | 20 | 24 × 4 | granted | 32 slots in 3 rows | — |
| Ritual / Omens (`RitualTab`) | 21 | 42 × 1 | granted | 40 slots | — |
| Breach (`BreachTab`) | 22 | 13 × 5 | granted | 29 slots in 4 rows | — |
| Abyss (`AbyssTab`) | 23 | 12 × 3 | granted | 21 slots in 3 rows | — |
| Relic (`RelicTab`, no table row) | 24 | 12 × 12 | granted | relics, any cell | its sub-groups (RelicStashTabSubGroup) |
| Upgrade to Premium (`UpgradeToPremiumStashTab`) | — | — | refused (DoesNotExist) | — | which tab the cart names |

Not seen live: none of the special pages. Each "granted" row is covered by `StashTabsPoe2Tests` (bought, listed with its
type and size, saved, back after a relog); the slot cells are the data's in the client's own columns (above), the
affinities the data's, the page drawing the client's.

**The Merchant's tab** (`InstanceStashPoe2.TradeTabs`, `ListedTabs`). A Merchant's tab is listed in the **trade list**,
not the personal one: the 0x23 entry's second list (the entry's handler `0x1420fd140` copies the first list to the stash
manager's kind-0 list +0x3b10, the second to the kind-2 list +0x3b40) and `0x14e` kind 2 (`0x1420fecf0`: list +0x3b10 +
kind × 0x18). After either, the client runs `0x1420fb8c0` on the kind-2 list: every record's parent (+0x3a) becomes the
list's length, then it appends a Folder record (type 16, inventory 0xffffffff, position 0) named ClientStrings
`AsyncTradeStashTabName`, so the Merchant's tabs sit in one client-made folder, and the seller's currency stash (type
0xcb, colour 0xfff3da90, position 0xfffd, +0x3d |= 1, +0x3e |= 3) named `AsyncTradeStashPanelSellerCurrencyStashName`.
The page factory's kind-2 case builds the seller's currency page `0x140ca8b80` for a record with +0x3e bit 0 and, for any
other, the Merchant's page: the grid page `0x140c9eb20` with vtable `0x1431104f8` on the record's inventory, which a
kind-2 page looks up in manager 0 (`0x140c9ee40`), as the personal one. So the server sends each Merchant's tab as a
loaded record (+0x3e 0x02, bit 0 clear) on its own manager-0 inventory, 0x800 + the order bought, created on entering
like every tab. The panel is the async trade stash (`AsyncTradeStashPanelTitle`, game UI +0x700: container `0x140b182b0`
with kind 2, built by `0x140fd4090` beside the personal stash's +0x6f8), opened by S→C `0x98` kind **0x49** (local
player listeners +0x1050 → `0x140ff1820`, which needs an area loaded): the NPCTalk "Manage Shop" option's script
`triggerer.SendOpenScreen( AsyncTradeStashWindow )` (rows 1649 Ange, `Metadata/NPC/Hideout/Ange`, and 1984 the
hideout's Man In The Box; category 34 ManageAsyncTrade; `Poe2QuestObjects` maps the screen to 0x49), which the server
sends from the option as any SendOpenScreen (wave 102) where that NPC is served.
Each list counts its own indices (C→S `0xe7`, `0xed`, `0xee`, `0xf1`, `0x101`, `0x106` name a tab by its place in the
list of their kind): the session maps them to the stored order (`StorageOf`), and the folders keep stored indices,
which were the list's own while no Merchant's tab sat among the bought ones (saves stay valid). A Merchant's tab is
renamed and recoloured with kind 2 and answered with the kind-2 list; Ctrl + click with kind 2 in the kind byte's low
bits moves into and out of it. Buying one sends its `0xdf` and the trade list (no personal list, so no folder rebuild).
No hideout with Ange is served yet, so the chat command **`/merchant`** sends that `0x98` kind 0x49 itself (with a
Merchant's tab; else a chat line says there is none). What the async trade itself needs (an item's price, the listing,
the "recently priced" lockout of ClientStrings 8841, the sale log, the seller's currency) is not decoded.

**The pages** (the page factory `0x140cbe5a0`, from the page builder `0x140b14200`): for the personal (kind 0), guild
(1) and kind 3 lists it switches on the record's StashType through the table at `0x140cbf098`: Normal, Premium and
PC-bang Premium (0, 1, 10) the grid page `0x140c9eb20`; Currency 3 `0x140cb28d0`; Unique 4 `0x140cf1f10`; Map 5
`0x140cf9d10`; Quad 7 `0x140cbf100`; Essence 8 and 11 `0x140cbb780`; Fragment 9 `0x140ccd130`; Delirium 15
`0x140cb3c40`; Flask 17 `0x140cc08c0`; Gem 18 `0x140cd09f0`; Augment 19 `0x140cee1c0`; Expedition 20 `0x140cbdc10`;
Ritual 21 `0x140cec760`; Breach 22 `0x140cae740`; Abyss 23 `0x140ca02d0`; Relic 24 `0x140ce90f0`; the PoE1 types 6,
12, 13, 14 theirs (a Folder record, 16, takes `0x140ca3260` before the switch). **Type 2 (TradeStash) gets no page
there**: a Merchant's tab gets its page only in the trade list (kind 2: the seller's currency page `0x140ca8b80` when
record `+0x3e` bit 0 is set, else the Merchant's grid page, vtable `0x1431104f8`), where the server lists it ("The
Merchant's tab" above). Before the switch, `0x140b42290` looks the type
up in **StashAvailabilities** (`Id` the StashType row, `_1`, `Message`): `_1` 1 (Divination, Delve, Blight, Ultimatum:
"currently not supported in this game version") gets the placeholder page `0x140cf0c10`; no row, `_1` 0 (Breach) or 2
(Augment, Expedition, Ritual, Abyss, Relic) the type's own page. None of the four unsupported types is in the shop's
catalogue.

**C→S `0xed` and `0xee`** (the tab settings), found as `0xf1` was: the builders near `0x142102fb0` index the tab lists
the same way (`(kind + 0x276) × 0x18`, records 0x68):

| Id | Bytes | Builder (vtable / writer) | Layout | PoE1 |
|---|---|---|---|---|
| `0xed` | 16 + name | `0x142103490` (`0x1434fc048` / `0x141f4cec0`) | u8 route, u8 kind (+0x18), u16 BE tab (+0x1a), u64 raw sub-stash (+0x20, a map tab's), compact wstr name (+0x28, `0x141d08330`) | `0xcd` rename |
| `0xee` | 18 | inline in the tab settings at `0x1402ac07c` (`0x1434fb5c8` / `0x141f4d2f0`) | u8 route, u8 kind, u16 BE tab, u64 raw sub-stash, u32 BE colour (htonl `0x142e9dea8`) | `0xce` colour |
| `0xef` | 15 | `0x142103890` (`0x1434fc228` / `0x141f4d520`) | u8 route, u8 kind, u16 BE tab, u64 raw, u8 on (sets or clears record `+0x3d` bit 0x08) | not handled |
| `0xec` | 5 + 4n | `0x142102db0` (`0x1434fc438` / `0x141f4caf0`) | u8 route, u8 kind, u8 n, n × (u16 BE tab, u16 BE position) | `0xcc` order, not handled |

`0xed`'s builder sends nothing for a name over 0x1f characters and renames the record itself before sending; `0xee`'s
caller stores the colour in the record's `+0x2c` (the tab record's second u32). The server keeps a bought premium tab's
name and colour with the account and answers both with the list `0x14e`, which puts back a refused change and (PoE1,
verified there) closes the settings; a folder's `0xed` renames the folder (wave 53). The free tabs and bought normal
tabs are not renamed.

**Data.** `scripts/re/poe2/stash_layouts.py` writes `data/poe2/stash-layouts.json`: the StashType sizes, the shop's
tabs (ShopItemToStashId), the nine slotted tabs' slots and what each special tab holds (13 types). Without it no tab can
be bought; a file of the first version (sizes and the Currency slots only) still loads but has no shop list: run the
script again.

**To check live** (Gateway with `Game_POE2_TRACE=1`, in the camp, `/points 1000`):
1. Buy a Premium Stash Tab (40): `=> 0xdf`, `=> 0x14e`, `=> 0x14a`, `=> 0x141 purchase result 0`, the balance down by
   40, the log `shop: bought PremiumStashTab: 1 tab(s) of StashType 1 (PremiumStash)`. Open the stash: a fifth tab "5". If the panel does not show
   it, send `0xe8` (`00E8 00 00 0004 00000804`) after the list; if the client stops on `0x14e`, check the record
   (premium flag, colour u32).
2. Drop an item in tab 5, relog: it is there, with tab 5.
3. Tab settings on tab 5: rename (`00ED 00 00 0004 0000000000000000 …`) and recolour (`00EE … 00RRGGBB`?): note the
   colour u32's byte order from the bytes. Relog: name and colour kept. Tabs 1–4 offer no rename (not premium).
4. Buy a Premium Quad Stash Tab: a 24 × 24 page; a Currency Stash Tab: its page with the slots; drop a Scroll of Wisdom
   anywhere on it: it lands in its slot (x 14). Note what a plain click on a currency slot sends (PoE1 sends a split).
5. Each special tab (Essence, Fragment, Delirium, Ritual, Augment, Abyss, Expedition, Breach): bought, its page drawn
   with its slots; an item of its kind dropped anywhere goes to its slot; for Abyss, Expedition, Fragment and Breach
   check an item of the second or third row lands in the slot the page draws it in (the y column). Gem and Flask tabs:
   a gem / flask goes in, a sword does not; note how the page arranges them. Relic tab likewise with a relic.
6. Map and Unique tabs: bought and listed; they take nothing (note what the client sends when the page opens: the
   sub-stash requests, `0xe7` with a u64?). Merchant's tab: bought, `=> 0xdf`, `=> 0x14e` with kind byte 02; it is not
   in the stash panel's tabs. Type `/merchant` (or, where Ange is served, her "Manage Shop"): `=> 0x98` kind 0x49 opens
   the async trade stash with one folder of Merchant's tabs (the client's) holding it, and the seller's currency stash;
   drop an item in it and relog: it is there. Note what the client sends to price an item.
8. With stash folders (the live case of 2026-12-01: each free tab in a folder of its own), buy a Currency tab with the
   stash open: `=> 0xdf`, `=> 0x14e` twice (first with the four tabs only), then the balance and the result; the panel
   shows a "Currency" tab beside the folders, which opens its slotted page, and the folders still hold their tabs.
7. Buy the Exile's Stash Bundle: thirteen tabs in one purchase, `shop: bought bundle … tabs …`. Relog: every tab and its
   items back (`saves.db`, the account's `Poe2StashTabs`).

## Special stash tabs: sub-stashes and stack limits (2026-12-04)

Static, on build 26744644 (the 2026-11-29 exe; none of it seen live). Code: `InstanceSessionPoe2.SubStashes.cs`,
`InstanceStashPoe2` (`SubStash`, `SubStashInventoryId`, `TabLoaded`), `InstanceStash.Tab.SubStash`,
`InstanceInventoriesPoe2.AddInventory(subStash:)`, `Poe2StashLayouts` (map tiers, unique slots, tab stacks),
`InstanceSessionPoe2.Stash.cs` / `.Items.cs` (Ctrl + click, the split), `scripts/re/poe2/stash_layouts.py`; tests in
`SubStashesPoe2Tests`. Switches: **`Game_POE2_STASH_SUBSTASHES`** (on; `=0` the Map and Unique tabs take nothing, as
before) and **`Game_POE2_TAB_STACKS`** (on; `=0` every stack keeps the item's own size and C→S `0x99` takes the whole
stack, as before).

**Sub-stashes are tab records with a u64 key.** The tab record reader `0x141cf0030` reads a raw u64 into record +0x00
when +0x3d has bit 0x20 (the flag wave 47 called "hidden": PoE1's map-tab key). The panel's rebuild `0x140b13c20` gives
such a record no button and no page group (`test byte [rbx+0x3d], 0x20` at `0x140b13d5a`, `0x140b13db0`, `0x140b14075`);
instead the page of the tab its parent (+0x3a) names takes it through its vtable +0x420:
- from the page's own init: the Map page's `0x140cfc110` walks the kind's list (`+0x1b0` → `(kind + 0x276) × 0x18`) and
  calls +0x420 for every record with flag 0x20 whose parent is its tab; the Unique page's constructor does the same at
  `0x140cf2afa` (parent = page +0x432, key ≠ 0);
- from S→C **`0xe8`** (reader `0x141f4ea90` → `0x141f5be10`: u8 route, u8 kind, u16 BE tab, u32 BE inventory; the stash
  manager's pre-filter `0x1420fd9b0` case `0x1420fda20`): the record's +0x28 = inventory, its loaded bit set, the +0x330
  listeners told (kind, tab); the panel's `0x140b13560` hands a flag-0x20 record to its parent's page (+0x420), any
  other to the page builder `0x140b14200`. This is PoE1's `0xc8`, which wave 47 did not find (it is not a case of the
  local player dispatcher, only of the pre-filter).

**Each sub-stash has its own inventory.** The 0xdf inventory reader (`0x140ca8880` → `0x1425bb0f0`) reads, after
kind, row, width, height and flags, a raw u64 when flags bit 3 is set (bit 4: four u32) and passes it to the inventory
constructor `0x1425b4ca0`, which keeps it at +0x158. The inventory manager files inventories by id (`0x141cfefb0`,
sorted vector searched by `0x141cfed30`; row 26 skips the per-row table), so every sub-stash needs an id of its own.
The page's +0x420 creates a grid on the record's inventory (`0x140cfc680` → `0x1404afe40`) when the record's +0x28 is
not 0 and the page has none yet (`0x140cfb05d`).

**The Map tab** (StashType 5, page `0x140cf9d10`, vtable `0x143125528`): the constructor reads
`Data/Balance/WaystoneStashTabSubGroups.dat` (`0x140cf7b38`), walks its 32-byte rows and builds a tier button
(`0x140cf9280`) and a tier panel (`0x140cf8160`) per row, keyed by the row's Tier (`0x140cfa60b`). The init
(`0x140cfc110`) creates **six page entries per tier** (`cmp eax, 6` at `0x140cfc45f`; entry +0x108 tier, +0x10c page,
+0x114 record index 0xffff, label `page + 1` through `0x140255c60`, colour +0x160 `0xff638000`). The +0x420
(`0x140cfaf70`) splits a record's key into the tier (`movzx edx, al`) and the page (`shr r8, 8`) and finds the entry in
its two-level table (`0x140cfce90`); the record's name and +0x2c colour rename / recolour the page button only when they
differ (`0x140cf7ec0`). Selecting a page (`0x140cfb950`) asks for its record (`0x142102cd0`, C→S `0xe7`) when the
entry has no grid. So a Map tab has 16 × 6 sub-stashes, key `tier | page << 8`, each a 12 × 8 inventory (StashType's
size); a waystone's tier is its **Maps** row's Tier (Maps.BaseItemType; the 16 `MapKeyTier1`–`16` bases, ItemClass 35
as WaystoneStashTabSubgroups says).

**The Unique tab** (StashType 4, page `0x140cf1f10`, vtable `0x143127650`): the +0x420 (`0x140cf5510`) takes the key −
1 as a row of 0x35-byte UniqueStashTypes rows (`imul rdx, rdi, 0x35`), skips an IsDisabled one (`cmp byte [rdx+0x34],
0`), finds the category view whose row it is (+0x5b8) and gives it the record's inventory (`0x140cf15d0`). So one
sub-stash per enabled category, key `row + 1`. Inside a category each unique has its UniqueStashLayout cell: x `_3`,
y `_4`, the size OverrideWidth / OverrideHeight or the category's Width / Height; in the data the cells never overlap
within a category and fit StashType's 146 × 4 (Body Armour's 73 at x 0, 2 … 144 make the 146; Mace's and Spear's
height 4 the 4), which `stash_layouts.py` checks. A unique item is found by its name word (the item's first name word,
Words HASH32: wave 70) and its art (ItemVisualIdentity HASH16; IsAlternateArt rows share the word); all 411 non-legacy
uniques of `uniques.json` land in the category `uniques.json` names. How the category view lays its items out (by cell
or by unique) was not traced (`UniqueStashSubStash::UpdateInventoryViews`, `0x140cf5bd0`).

**The server** sends every sub-stash loaded, as the tabs (wave 47): its inventory (0xdf with the key) on entering and
with a purchase (after the tab's own 0xdf, before the list), its record in every personal list after the folders (so no
tab or folder index moves; parent the tab's list index, type the tab's, name `1`–`6` / the category's Name, colour
`0xff638000` / 0), and answers a C→S `0xe7` for a sub-stash record with `0xe8`. Inventory ids `0x10000 + storage ×
0x100 + sub` (sub = tier row × 6 + page, or the UniqueStashTypes row), below the `0x200000` the grid moves leave for
the id (`ReadGridPickUp` masks bits 21 up). Item ids count per inventory, and C→S `0x106` names only a tab and an item,
so each sub-stash counts its items from `(sub + 1) << 16`. A click places onto a page only a waystone of its tier (any
cell), onto a category only a unique of it (moved to its cell wherever dropped); the tab's own inventory takes nothing.
Ctrl + click (`0x101`) puts a waystone on the page its u64 names when it is the waystone's tier (that u64 is what the
page sends; 0 from elsewhere), else the tier's first page with room; a unique on its cell when free. `0x106` takes an
item out by the sub-stash record's index or by the tab's (the item id names the sub-stash). Saved with the stash under
the sub-stash inventory id; a saved item a sub-stash no longer takes goes to a normal tab.

**Stack limits.** CurrencyItems.CurrencyTab_StackSize (> 0; build 26744644: 5000 for 932 bases, 50 000 for the Harvest
seeds, Verisium and the Perandus coin, 10 000 for gold, 1 for five unique Verisium ores) is a base's stack in a slotted
tab's slot; elsewhere, and for a base without it, CurrencyItems.StackSize (item-types.json `maxStack`). The client's
own reader of the column was not found (a scan for `[reg + 0x81]` dword loads, the column's offset, found only unrelated
structures); PoE1 verified the same column's meaning live (Agents/docs/protocol/18-stash.md §7, 50 000 lifeforce). A
stack leaves a slot one inventory stack at a time: the grid's left click (`0x140456dd0`) sends **C→S `0x99` with the
count** `min(stack +0x18, the type's Stack maximum +0x10 → +0x28)` for any item with a Stack component (builder
`0x142122030`: edx inventory, r8d item, r9d count), so a plain click on a slot of 4000 asks for 40; the split window
sends the count chosen. The server now takes that count (at most one stack of the item's own size) and leaves the
rest; before, `0x99` took the whole stack. Ctrl + left click out (`0x106`) takes at most one stack, Ctrl + right click
(bulk) as much as fits, in stacks of the item's size (PoE1's #249 rule); placing or Ctrl + clicking into a slot merges
up to the tab's size.

**Not done / not known.** Renaming or recolouring a Map page (`0xed` / `0xee` with the u64; the builder renames
through `0x142104120`): answered with the list, which puts it back. The Fragment, Breach, Relic and Augment pages also
compute "expected sub-stash keys" (`GenerateExpectedSubStashKeys`: Fragments `0x140ccc160`, Breach `0x140cad060`,
Relics `0x140ce8270`; FragmentStashTabSubStashGroup, BreachStashTabSubStashGroup, RelicStashTabSubGroup,
SocketableStashTabSubGroup): whether they need sub-stash records too (wave 57 serves them as one inventory) is not
decoded. The guild's Map and Unique tabs get no sub-stashes. Gem and Flask tab ordering (FlaskStashBaseTypeOrdering)
is the client's.

**To check live** (Gateway with `Game_POE2_TRACE=1`, `stash_layouts.py` rerun, `/points 1000`):
1. Buy a Map Stash Tab: `=> 0xdf` ×97, `=> 0x14e`; open it: the 16 tiers with pages 1–6 each, no client complaint. Drop a
   waystone of tier 3 on page 2 of tier 3: two `0xde`, saved; on tier 4: refused. Ctrl + click a waystone with the page
   shown: `0101 … <8 bytes>` (note the u64), it lands on that page. Relog: it is there.
2. Click a page and watch for `00E7 00 00 <index>`: the server answers `0xe8`; a page that stays empty means the grid is
   not built from the list and `0xe8` is needed on entering too.
3. Buy a Unique Stash Tab: the categories (Claw, Dagger, Sword … disabled). Drop a unique: it lands in its category at its
   cell; note whether the category shows it at that cell (the view's layout).
4. A Currency tab with 120 Scrolls of Wisdom in their slot (three Ctrl + clicks): a plain click sends `0099 … 00000028`
   (40), the cursor gets 40 and 80 stay; Ctrl + click out: 40; Ctrl + right click: the rest as stacks of 40.

## Raise Shield (2026-12-25)

Played in the graphical client 1.0.1 on 2026-12-25 with `Game_POE2_COMBAT_RULES=1`: the row in the gem tab, turning and moving
with the shield up. Code: `InstanceSessionPoe2.RaiseShield.cs`; tests in `RaiseShieldPoe2Tests.cs`.

A shield names its skill in the display implicit `ShieldImplicitDisplayRaiseShield1` (100 tower and crest shields), which
has no stat, and there is no ItemInherentSkills row, so the server granted nothing. It now grants the gem Raise Shield
(GrantedEffects `ShieldBlockPlayer`, level 1) as skill `FirstSkillId + 4`, with the hand source byte `0x40` even beside a
wand or a bare hand (ActiveSkills WeaponRequirements 31 is checked against that record). It is one held animation as
Cyclone's: `0x1c8` when it goes up, `0x1cc` when the button is let go, 250 ms at the least. While it is up a monster's hit
from the front is blocked without a roll (ours: the front is the half plane of the aim; needs `Game_POE2_COMBAT_RULES`).

**Walking** (first live test 2026-12-25: the player stood still with the shield up)**.** All addresses here and below are the 1.0.1 exe's.
The ShieldBlock action (action id `0xffec`, vtable `0x143896938`) holds a direction walk back unless the skill's record has
`can_perform_skill_while_moving` (`0x4616`; vtable +0x50). The record is the only place the client takes it from, and ours
did not have it. The walk's penalty comes from the record too: `movement_speed_+%_final_while_performing_action` (`0x460f`,
-50; factor `0x141c31670`), given back at `movement_speed_acceleration_+%_per_second_while_performing_action` (`0x4651`,
160 a second) after the action. The record now has them and the turn's duration (`0x45a9`, 100 ms), and the walk estimate
follows (`DirectionWalk.SetSlowdown`). Left out: `movement_speed_while_performing_action_locked_duration_%` (`0x4d0d`, 50 in
the data). With it the client starts to give the speed back once half of the animation has played (`0x142222aff`), about 2 s
into a hold. Whether retail's record carries it is not known.

**Turning.** The client sends the held skill's re-aims (`0x1a8`, `0x1aa`) and, in lockstep, does not turn by itself. `0x1cb`
cannot answer them: it is refused for an action that is performed while walking (`0x14223b860`). S→C `0x1df` (wire `0x1f4`;
reader `0x1424816c0`, Positioned's case `0x142101007`) can: object header, float orientation (atan2(dy, dx) + π/2), u8 lock.
A locked object ignores every orientation, its own walk's too, which would otherwise turn the player where he goes. So the
shield locks it; a turn is the message without the lock and then with it; and every end of the shield (let go, a stun, a
roll, another skill, the shield taken off, death) sends it without the lock, before the messages of what ended it. The
blocked side is the same aim. How the client blends the legs of a player who walks sideways is not known.

**The gem tab.** The mouse and keyboard skill panel (`SkillGemPanel::UpdateSkillGemInventories`, `0x140bfae10`) does not list
the Actor's skills. It goes over the inventories and, for worn items, makes a row per skill gem nested in the item's Mods
component (the two lists at +0x210 and +0x228), as Echo of Kalandra's Reflection has one. A shield that grants Raise Shield
now goes out with that gem nested (`Poe2Shields.RaiseShieldGem`): written with the item, not saved in it, level 1, no support
sockets, since the server has no supports for it. No table names the nested gem of a shield (ItemInherentSkills has none);
that retail nests it is concluded from the panel's code and from players' reports of a Raise Shield row. The gamepad's panel
(`0x1407d3ea0`) lists Actor skills but skips our ids. A wand's Chaos Bolt lacks its row for the same reason; not done.

Not done: the bash after a block, stun build-up from blocked hits, the shield dropped by a click to move, levels above 1 and
supports, a buckler's Parry (`BucklerImplicitDisplayParry1`) and a spear's Spear Throw
(`SpearImplicitDisplaySpearThrow1`), which are named the same way.

## Wave 58 — mystery boxes: bought, kept unopened, opened with the reveal (2026-11-29)

Static, on build 26744644 (nothing seen live yet). Code: `InstanceMysteryBoxesPoe2` (the messages),
`InstanceSessionPoe2.MysteryBoxes.cs` (the session), `Poe2MysteryBoxes` (data/poe2/mystery-boxes.json,
`scripts/re/poe2/mystery_boxes.py`), `Account.Poe2MysteryBoxes` (saved by Auth's "set_mystery_boxes", returned by
"resolve"), tests in `MysteryBoxesPoe2Tests`.

**What a box is.** An MtxTypes row of its own, `Metadata/Items/MicrotransactionCurrency/MysteryBox...` (Curse of the
Allflame: row 7912, HASH32 459828111; Return of the Ancients: 7910, 2239170795), with an MtxTypeGameSpecific row of
Category 19 (the panel's art, `Art/2DItems/Effects/MysteryChest/...`) and column 11 `open_box`. `MysteryBoxes.dat`
(97 rows: MtxTypesKey, BK2File the opening video, BoxId and BundleId the shop ids, Logo, Gradient) ties the shop's box
and its five-box bundle to the row; rows whose MtxTypes Id ends in `Tencent` reuse the global shop ids (row 95) and are
skipped. An unopened box is an **owned record** with the box's HASH32 (one record per box, each its own id); the
cosmetics panel stacks one hash's records in one tile (its +0x4e0 vector of 0x18-byte record heads: id, hash, flags,
u64) and the MysteryBoxWindow shows the count (vector size / 24, `0x140da3110`).

**The prizes.** No table holds a box's contents or weights. The shop's web catalogue (the client's cache,
`%LOCALAPPDATA%\Path of Exile 2\ShopData\<sha256>.json`, read only) lists each box's `contents` (56 each, all 50
points: "guaranteed to cost at least as much as the box"); `mystery_boxes.py` finds each by its shop id in MtxTypes
column 18 (the first row with an MtxTypeGameSpecific row, as `mtx.py`) and gives each weight 1. The server rolls by
weight among the prizes the account does not own, all of them when every one is owned (whether the real game avoids
duplicates is not known).

| Id | Dir | Layout | Where | Confidence |
|---|---|---|---|---|
| `0x23a` | C→S | u8 route, u32 BE the box's record id (7 bytes) | the generic "u8, u32" class (vtable `0x1430b5960`, writer `0x14086ffd0`); built by the MysteryBoxWindow's open `0x140da4810` (the last record of its tile) and the panel's tile click `0x140920a10` (the first record; it opens the window instead for a box, `0x1409211e8` → `0x140da3110`) | high for the layout; medium that the window's button is the only box path |
| `0x242` | S→C | u8 route, u32 BE the prize's MtxTypeGameSpecific HASH32, 8 raw bytes | class `0x143520a60`, read `0x1408a5f10`, case `0x142101133` → local player `+0x2bb0` (u32, u64) | high for the layout and the listener: the window registers `0x140da4290` there (`0x140da37b0`), looks the hash up in MTXTypeGameSpecific (`0x1423f5da0`, an unknown hash is ignored), keeps the row (`+0x3f8`) and the u64 (`+0x438`, pushed into the prize tooltip's list by `0x140da4b10` when not 0), builds the prize tile, plays the reveal; nothing while the window shows no box (`+0x3c0`) |
| `0x238` | S→C | u8 route, u8, u8 (the list: 0,0 records `+0x40e0`; 1,0 store owned `+0x40f8`; 1,1 guild `+0x4110`), one 0x227 record (`0x141f40c20`), u8 flag | class `0x14351d028`, read `0x1420fb240`, case `0x14210080c` | high: upserts by id (`0x142102360`), a new hash fires `+0x2e30` with the flag (`0x14210f280`), then `+0x2cb0`; does not touch the owned bitset `+0x4020` that 0x227 replaces |
| `0x239` | S→C | u8 route, u8, u8 (the list, as 0x238), u32 BE record id | class `0x1434fbb30`, read `0x141f4f410`, case `0x142101041` | high: removes the record (`0x14210ab60`), fires `+0x2d30` |

Nearby, not used: `0x2a2` (C→S, the Salvage Box's recycle: u8, a list of (u32 record, u32 count) from local player
`+0x4300`, u32 the box; `0x140d9e380`, RecyclingMysteryBoxWindow `0x140d97a20`), `0x23e` and `0x249` (C→S u32 from
other panels of the same family, `0x140da9690`, `0x140d85580`).

*The server.* A purchase (`0x140`) of a box's shop id adds one box, of its bundle's the bundle's count (5): the price is
paid, `0x141` 0 and the balance go out, then a `0x238` (records list) per new box record; ids start at `0x40000000`,
above every MtxTypes row + 1 the other records use, given again each session. A guild purchase or too few points is
refused (NotEnoughPoints). The boxes are saved per account (a HASH32 per box, duplicates kept). A `0x23a` of an
unopened box rolls the prize, owns it (saved with the shop's owned list) and answers `0x242` (the prize, u64 0), the
prize's `0x238` in the records and the store owned lists (only if it was not owned), then the box's `0x239`; the reveal
goes first because the window plays it only while it still shows the box's tile. Any other record id is logged and
gets nothing. The owned list (`0x227`, when `SendOwnedLists`) lists the unopened boxes with the records but not with
the store's owned list (an unopened box is not "already owned": the catalogue sells boxes with `forSaleIfOwned` false).

**Not done / not known.** The `0x238` flag's meaning (sent 0; it reaches the `+0x2e30` listeners); the u64 of `0x242`
(sent 0); whether the real server sends the three answers in this order; the official weights; hideout prizes are
granted as records (the hideout list `0x228` stays empty); the two saves of a purchase ("set_shop" and
"set_mystery_boxes") are separate calls.

**To check live** (Gateway with `Game_POE2_TRACE=1`, `data/poe2/mtx.json` and `data/poe2/mystery-boxes.json`
written; the box needs the panel to show owned records, see wave 56's owned lists):
1. `/points 100`, buy one Curse of the Allflame Mystery Box: `shop: bought MysteryPackCurseOfTheAllflameBox: 1 × ...`,
   `1 unopened mystery boxes saved`. The box shows in the cosmetics panel (a "Loading…" panel means the records list
   was never loaded: 0x227 is off).
2. Click the box, then Open: C→S `023A 00 40000000`, `shop: opened ... (record 1073741824): <prize>`; the window plays
   the opening video and shows the prize. Nothing at all: the window ignored `0x242` (check the hash is in
   MTXTypeGameSpecific); the box left but no reveal: try `0x239` after a delay.
3. Relog: the remaining boxes and the prize stay. Buy the bundle: five boxes, the tile counts 5.

## Wave 59 — the shop's account services: character slots, the character rename (2026-11-29)

Static, on build 26744644 (none of it seen live yet). Code: `InstanceSessionPoe2.ShopServices.cs` (`InstanceShopServicesPoe2`,
the purchase), `Program.Poe2ShopServices.cs` (the Gateway's save), `AccountService.SetCharacterSlots` /
`MaxCharactersOf` / `RenameCharacter`, `Account.Poe2CharacterSlots` (Auth's "set_character_slots"), `RenameCharacterPoe2` /
`RenameCharacterResultPoe2` (login), tests in `ShopServicesPoe2Tests`.

**What the catalogue sells besides cosmetics.** Of the cached catalogue's 696 top-level entries (572 with a price), the
ones that are neither an MtxTypes cosmetic (`itemHash` ≠ 0), a stash tab, a bundle nor a mystery box come down to one:
`CharacterSlot` (Extra Character Slot, 30 points, tags AccountFeatures). `CharacterSlotBundle` (180 points, ten
`CharacterSlot`s) is a bundle of it. The other account features have an MtxTypes row and are already granted as
cosmetics (Hideout Music Player `1724796870`, the Tracking Scrolls, the Item Display Case, the map devices, Skin Transfer
`3551001385`, a consumable that the owned list keeps as owned once); `CursorPack` is a bundle; `GuildMemberSlotBundle`
(ten `GuildMemberSlot`, `guild` true) and `GuildHideoutMusicPlayer` are guild items. **There is no character name change
in the PoE2 shop**, and nothing is league-specific: every entry has `requiresLeague` false.

| Product | Status here |
|---|---|
| `CharacterSlot`, `CharacterSlotBundle` | granted: +1 / +10 slots, saved per account |
| `GuildMemberSlotBundle`, `GuildHideoutMusicPlayer` | refused with every guild item (no guild, no guild points) |
| `CursorPack`, the Legends of Wraeclast packs, the tracking scroll bundle | bundles: refused (`MicrotransactionDoesNotExist`) |
| Hideout Music Player, Tracking Scrolls, Display Case, map devices, Skin Transfer | MtxTypes rows: granted as cosmetics (wave 56) |

**Character slots.** The login's `0x15` B29 is the account's slot count (01-login §7; the create screen's button is
enabled while the account has fewer characters). Auth's limit was `AccountService.MaxCharacters` (24) for every
account; now `MaxCharactersOf(account)` adds `Account.Poe2CharacterSlots`, at most 255 (BackendErrors row 380
TooManyCharacterSlots: "You can not have more than 255 character slots on a single account."; 0x15 counts entries and
slots in a byte). Both the list's B29 and the create refusal (`0x13` TooManyCharacters) use it. A purchase in game:
`0x140` with `CharacterSlot` / `CharacterSlotBundle` (not a guild item) is handled before the cosmetics; refused with
`0x141` 381 (TooManyCharacterSlots + 1) when the account would pass 255 slots, 257 above the balance, 102 when the
Gateway did not get the account's slots from Auth. Else the points are paid, the slots added, and both go to Auth in one
write ("set_character_slots": `CharacterSlots`, `ShopPoints`); the client gets `0x141` 0 and the balance `0x14a`. The
client needs nothing more in game: the new count shows when the character screen opens (it asks for `0x15` with `0x18`
each time). "resolve" returns `CharacterSlots` and `CharacterSlotBase` (Auth's MaxCharacters).

**The character rename** (login, not the shop). The client has one at character select:
SelectCharacterState::RenameCharacterResult (`0x140f13710`) and a `RenameCharacterWindow` (`0x140f16ae0` builds it,
`0x1405844c0` opens it with the character's index and name; old name `+0x400`, new `+0x420`).
- C→S `0x3d` (vtable `0x14351c9c0`, write `0x1420f4a30`, read `0x1420f4b40`, sender `0x1420f9b00`): str old name, str
  new name (u16 BE length + UTF-8), u8 play, u32 BE login record id. PoE1's `0x3d` was two wide strings and a bool. The
  window's OK goes through the listener `0x140f23d80`.
- S→C `0x3e` (vtable `0x143520700`, read `0x14215efc0`): u16 BE result, u8 play, u32 BE record id (PoE1: u16, bool).
  Dispatch case `0x3e` (`0x1420f8b8a`) hands (record, result, play) to the listeners at login `+0xc88`. On 0
  RenameCharacterResult renames the entry of that record's list in place (old → new) and, with play, sends Play itself
  (`0x140f11b40`); other codes are BackendErrors rows + 1.
- The window opens from two character list events (`0x140f0e060` registers them): `+0x388` → `0x140f11780` (rename
  only) and Play `+0x408` → `0x140f11b40`, whose third argument opens the window with play set. What raises them (a
  rename entry on a character, an expired name flag in the `0x15` entry, cf. BackendErrors 373 CharacterIsExpired) is
  not found yet: the rename may not be reachable from the screen without that flag.
- Auth answers `0x3d` with `0x3e` alone: the new name passes the create rules (3–23 letters, digits, `_`, `-`; result
  23 / 24 / 22), is not another character's (21) and the old one is the account's (16). The store renames the record by
  id and, in SQLite, moves the Gateway's save of that name (`characters` table) in the same transaction, setting aside a
  stale save under the new name. Free: no shop product grants a rename.

**To check live** (Gateway with `Game_POE2_TRACE=1`):
1. Open the shop, `/points 500`, buy an Extra Character Slot (Account Features): C→S `0140 00 <wstr CharacterSlot> 0000
   0000001E 00`, `shop: bought CharacterSlot for 30 points: 1 character slot, 25 in all (1 bought)`, Auth `[auth]
   <char>: 1 bought character slots, shop points 470`; the shop shows PurchaseComplete and 470 points. A BackendErrors
   text instead: note it.
2. Log out to character select: the 0x15 in Auth's log has B29 25; create characters until 25 (the button greys out
   only at 25). Buy the bundle: 35.
3. With `CharacterSlotBase` 24 and 231 bought (set by hand in `saves.db`), buy one more: "You can not have more than 255
   character slots on a single account." and nothing paid.
4. Rename: if the character screen offers a rename (a right-click or a menu on a character), rename one: Auth logs
   `renamed <old> to <new>`, the list shows the new name, Play enters with it, its items and progress kept. A taken
   name shows "A character with this name already exists."

## Wave 60 — guilds: the guild, its stash, guild points (2026-11-29)

Static, on build 26744644, then live on 1.0 (build 27491293, 2026-12-24: "CLIENT-05" below), and **off unless the
Gateway runs with `Game_POE2_GUILDS=1`**. Code: `InstanceGuildPoe2` (the messages,
`IGuildPoints`), `InstanceSessionPoe2.Guild.cs` (the session), `Account.Poe2Guild` / `Poe2GuildStash` (Auth's
"set_guild"; the guild stash with the inventory in "set_items"), tests in `GuildPoe2Tests`. No log had a guild message
before CLIENT-05.

**Where the guild lives.** The log strings "Joined guild named", "Left guild", "Guild member added / updated / removed",
"Guild details changed" and "Guild invite added / removed with index" are all in the local player dispatcher's
pre-filter `0x1420fd9b0` (its four switches; the class sizes and readers from the factory `0x142180510`). The guild
state is a 0x88-byte object at local player `+0x40a0` (null: no guild): the details at `+0x00`, the members at `+0x70`
(a vector of 0x30-byte records). The RTTI names the handlers' owners: `GuildPage`, `GuildPanel_Gamepad`, `GuildBar`,
`GuildTagEditor`, `PlayerContextMenu` (Kick / Promote / Cancel invitation), `ClientInstanceAccountSession`.

*The records.* Details (writer `0x141f44ab0`, reader `0x141f44b60`): wstr name (`+0x00`), wstr tag (`+0x20`), wstr
status message (`+0x40`), raw u64 (`+0x60`), u16 BE (`+0x68`). Member (writer `0x141f44bf0`): wstr account name
(`+0x00`), raw u64 (`+0x20`), u8 member type (`+0x28`), u8 (`+0x29`). The client finds the player's own entry by the
account name `0x1420fce30` gives (the character's account); `0x140b071d0` returns 5 when it is not in the list.

| Id | Dir | Layout | Where | Confidence |
|---|---|---|---|---|
| `0x166` | S→C | u8 route, u16 BE index, details, wstr | class `0x143520a80`, write `0x14216d060`, case `0x1420fefa9` | high for the layout; not sent |
| `0x167` | S→C | u8 route, u16 BE index (invite removed) | "u8, u16" class, case `0x1420feffd` | high; not sent |
| `0x168` | S→C | u8 route, details, u16 BE n, n members | class `0x143520860` (0xa0), write `0x14216d320`, read `0x14216d4c0` → `0x142186e80` (u16 BE count), case `0x1420ff169` (state to `+0x40a0`, listeners `+0x1830`) | high for the layout; the player as the one member |
| `0x169` | S→C | u8 route (left the guild) | route-only class, case `0x1420ff431` (state freed, listeners `+0x18b0`) | high |
| `0x16a` | S→C | u8 route, member (added, or updated when the name is known) | class `0x143521788`, write `0x14216d6a0`, case `0x1420ff4f5` | high; not sent |
| `0x16b` | S→C | u8 route, wstr account (member removed) | "u8, wstr" class `0x1434fb5a8`, case `0x1420ff6f6` | high; not sent |
| `0x16c` | S→C | u8 route, details (changed) | class `0x1435214a8`, write `0x14216d950`, case `0x1420ff2e7` (`0x142102a10`, listeners `+0x1ab0`) | high |
| `0x160` | C→S | u8 route, wstr name: **create** | `0x140aca810` (the create entry's box `+0x420`); `0x140ab64b0` sends it, or `0x16e` when its `+0x310` is set | medium-high (the create window's code, near `create_guild_entry` `0x140ac9150`) |
| `0x16e` | C→S | u8 route, wstr: **rename** | `0x140acb470`: the guild bar's box, sent when it differs from the state's `+0x00` | medium-high |
| `0x16d` | C→S | u8 route, wstr: **status message** | `0x140acb670`: sent when it differs from `+0x40` | medium-high |
| `0x165` | C→S | u8 route, wstr account: **remove** | `0x142104720`; `0x140a6d560` sends the player's own account when the state is set: **leave**; `0x140ad83a0` / `0x140c488a0` a member's (kick) | medium-high |
| `0x161` | C→S | u8 route, wstr name | `0x140a6d5c0`, from the player menus, beside the party's `0x100` / `0x200` | medium: taken to be the invite |
| `0x162` / `0x163` | C→S | u8 route, u16 BE | `0x140ac7370` / `0x140ac73e0`, `0x140c780b0` / `0x140c78130` | low-medium: accept / decline an invite |
| `0x16f` | C→S | u8 route, wstr (empty) | `0x140d8b210` | unknown; logged |
| `0x15f` | S→C | u8 route, u16 BE → listeners `+0x1b30`, next to the guild's | case `0x14210041c` | low: maybe a guild error code; not sent |

*The member type.* The member frame (`0x140b05e70`) maps the type to a badge tier: 1 → 2 and 4 → 1 (both
`GuildSilverStar`), 2 → 3 (`GuildGoldStar`), 3 → 4, 0 → none; the member list (`0x140abfa60`) keeps 0–4 in five
categories, and `0x140ac3800` skips 5. **Type 3 = leader** (high, live): in build 27491293 the type getter `0x1424d8b60`
(5: the account is not in the list) is compared with 3 by every leader's control, such as the name box `0x140c37ac0`, and
the panel puts type 3 under "Leader". Type 2, taken from the gold star before, gets none of those controls.
`Game_POE2_GUILD_LEADER_TYPE` overrides it.

*The client's own account name.* The client finds its own member entry by account name, and takes that name from the
area's player list: `0x1424d05f0` looks its character's name up at instance session `+0x2998`, which only S→C `0xc6`
(`0xd3` on 1.0; `0xd4` removes) fills. Layout (class vtable `0x143ac6268`, read `0x14253fc50`, record `0x14215c0f0`,
dispatcher case `0x14250b6e6`): u8, wstr account, wstr, raw u64, u8 flags (4: online, the next fields follow), wstr
character, u8 level, u8 class, u16 BE area, u16 BE, wstr league, wstr, u8, u8 0. With guilds on the server sends the
player's own entry on entering, guild or not, before `0x168`. Fields whose meaning is not known are 0 or empty.

**The session.** One guild per account, whose only member and leader is the account (`ticket.Account`). Created from the
Guild panel (`0x160`: the name, trimmed, letters, digits and spaces, at most 30; the tag defaults to the name's first
six letters and digits in upper case) or with `/myguild create <name> [TAG]`; answered with `0x168` and a chat line.
`0x16e` and `0x16d` change the name and the status message (`0x16c`); `/myguild tag <TAG>` the tag (2–6 letters or
digits; no panel message for the tag was found). `0x165` with the player's own account leaves, which disbands: `0x169`
and the guild removed from the account; the guild stash's items stay with the account for a next guild. Entering an
area with a guild sends `0x168` last. `/guild` is the client's own command (Commands row 43, WarpToGuildHideout), hence
`/myguild` (`/myguild` alone shows the guild).

**The guild stash.** The camp's `Metadata/MiscellaneousObjects/GuildStash` server object (logged at (349, 338)) is
usable with guilds on. The guild's tab inventories are in **inventory manager 2**: the `0xdf` / `0xde` manager byte goes
through `0x142124d40` (0 → local player `+0x1b8`, 1 → `+0x358`, 2 → `+0x1b0` → `+0x3c18`), a stash page of kind 1 looks
its inventory up there (`0x140c9ee40`: page `+0x431` 1 → `+0x3c18`, 0 and 2 → `+0x1b8`), and the item grid treats a
row-26 inventory of that manager as the guild's (`0x140447100`). As PoE1 (manager 2, `0x7b` kind 2). The panel is
`0x98` kind 2 (`0x142120852`, listeners `+0xb48`). The click, once in reach, sends the first time the tabs' inventories
(`0xdf` manager 2, ids 0x900 + tab: the grid's moves name only the inventory id, so they are apart from the personal
0x800 + tab) and their saved items (`0xde` manager 2), then every time the tab list `0x14e` kind 1 (normal tabs
"Guild 1" …, loaded) and `0x98 00 02 <object> 00000016 0 0`. Nothing of the guild stash goes out on entering. Moves use
the grid's messages; Ctrl + click with the guild stash open carries kind 1 in the kind byte's low bits (`0x101`,
`0x102`, `0x106`, wave 52) and is handled before the personal stash's. A move that changes the guild stash saves the
inventory, the guild stash (and the personal stash if it changed too) in one "set_items". The guild starts with one
tab; each Premium Guild Stash Tab bought adds one (at most 32).

**Guild points.** The guild has a points balance (`SavedGuild.Points`); `/myguild points [set] <amount>` adds or sets
it (answered with the chat line and `0x14a` carrying it in the guild field). The shop code reaches the guild through
`IGuildPoints` (`HasGuild`, `GuildPoints` for `0x14a`'s third u32 / local player `+0x42f4`, `SpendGuildPoints`,
`GuildMicrotransactions` for `0x227` list 3); the only edit in the shop is one line in `Buy`: a `0x140` with the guild
flag while the player has a guild is paid from the guild's points (`BuyForGuild`), else refused as before. A purchase
of `GuildStashTab` adds a tab (with the stash already opened, its `0xdf` and the new list follow the result); a guild
cosmetic is granted to the guild's owned list by its MtxTypes row, the catalogue id's or, for the catalogue's "Guild…"
copies that have none, the personal item's (`GuildKaruiWellDecoration` → `KaruiWellDecoration`); anything else
(the other guild tabs, member slots, bundles) is refused (MicrotransactionDoesNotExist). The account's points are not
touched.

**CLIENT-05, live** (build 27491293, 2026-12-24; the client in standalone mode in a closed loopback network, two disposable
local accounts). Before the change the panel created a guild, but showed no member, no name box and no status box. After it:

| Step (code ids) | Seen |
|---|---|
| Guilds on, no guild | the panel offers "Create guild"; the guild stash answers "needs a guild" and stays shut |
| Create | `0x160` → `0x168`; the player under "Leader" with a Leave button; name, status and tag shown |
| Rename, status message | `0x16e` / `0x16d` → `0x16c`; the panel shows both |
| Guild stash | opens on one tab "Guild 1"; a stack dragged in stays in cell (2,2); a wand goes in and back with Ctrl + click |
| Rejoin | the same name, status, tag, member and tab contents; the client logs one member |
| Second account | no guild and no stash; its own new guild has an empty tab, and the first account's is unchanged |
| Separate session, guilds off | the panel offers "Create guild", creating and the guild stash do nothing; the personal stash works |
| Guilds on again | the first account's guild and tab contents are as they were |

Not checked live: leaving, `/myguild tag`, guild points and a second tab (points 4, 6 and 7 below).

**To check live** (Gateway with `Game_POE2_GUILDS=1` and `Game_POE2_TRACE=1`):
1. Log in without a guild: nothing changes. Open the Guild panel (the social menu), note any C→S chunk.
2. Create a guild in the panel: `0160 00 <wstr name>`, the log `guild: created … <TAG>`, `0x168` back; the panel shows
   the guild with the player as its one member, under "Leader". If the client stops on `0x168`, start without
   `Game_POE2_GUILDS` (nothing is sent) and bisect: the details' u16 or u64, or the member's last byte.
3. Change area / relog: `0x168` is sent last on entering; the panel still shows the guild. Note whether the tag shows
   over the character or in chat lines (the tag's source on the character is not known).
4. Change the status message and the name in the panel: `016D` / `016E`, `0x16c` back. `/myguild tag ABC`.
5. Click the camp's guild stash: `0xdf` (manager 2), `0x14e` kind 1, `0x98` kind 2; the guild stash panel opens on
   "Guild 1". Put an item in, take it out, Ctrl + click both ways (`0101 … 01 …` with kind 1); relog: the item is where
   it was left (`… guild stash items saved`).
6. `/myguild points 500`, then buy a Premium Guild Stash Tab in the shop's guild page: `0140 … 01`, `0x141` 0, the
   guild balance down 50, a second tab in the guild stash.
7. Leave the guild in the panel: `0165 00 <own account>`, `0x169`; the panel offers to create one again.

## Wave 63 — attack skills from their gems' data: strikes, slams, projectiles, jumps, crossbow ammo, stun (2026-11-29)

Written without a live test. Every player attack gem now lands as its data says instead of one weapon swing. Code:
`SkillsPoe2.Attacks.cs` (`AttacksPoe2`, `AttackShapePoe2`), `InstanceSessionPoe2.Attacks.cs`, `Poe2Gems` (the attack
values), `AttackPoe2.Of` (ranged hands), `InstanceGemsPoe2.HandOf` / `Supported`, `gems.py`, `item_types.py`;
tests `AttackSkillsPoe2Tests`.

- **The data** (`gems.py`; rerun it, and `item_types.py`):
  - per gem `skillTypes` (ActiveSkillTypes Ids) and `weapons` (the WieldableClasses rows of ActiveSkills
    WeaponRequirements: Rolling Slam / Boneshatter `[5, 10]` any mace, Lightning Arrow `[6]` bow, the crossbow gems `[18]`,
    spears `[17]`, quarterstaves `[16]`);
  - per level `speed` = GEPL AttackSpeedMultiplier (Boneshatter −40: 60 % of the weapon's speed; Ice Strike +40);
  - each hit `[multiplier, radius, projectiles, pierce, chains, stun %, flags]`: base_number_of_projectiles,
    projectile_base_number_of_targets_to_pierce (255 with always_pierce), number_of_chains,
    active_skill_hit_damage_stun_multiplier_+%_final, flags 1 projectile / 2 area / 4 hidden. A set's level stats
    (GESSPL AdditionalStats) now override its constants (Fragmentation Rounds' pierce 2 is a level stat);
  - a crossbow ammo gem's `shot`: the gem's GemEffects AdditionalGrantedEffects (Fragmentation Rounds' main effect is
    "Load Fragmentation Rounds", the shot is FragmentationRoundsPlayer): its GEPL / GESSPL rows, hits, speed, the bolts
    a load gives (`base_number_of_crossbow_bolts`: 1, Armour Piercing Rounds 12, Rapid Shot 100) and the load time (the
    load effect's CastTime, 600–1500 ms);
  - `item_types.py`: the basic attacks of bows (Bow Shot, `player_melee_bow`), crossbows (Crossbow Shot), two-handed
    maces/axes/swords and claws, `projectile: true` for the two ranged ones. Before, a bow or crossbow had no basic attack.
  - `Poe2Gems.Load` also takes K0's names (the effect's `types`, `attackSpeed`).
- **The shape** (`AttacksPoe2.ShapeOf`, from the skill types; the gem must be an `Attack`, not a persistent buff):
  CrossbowAmmoSkill → ammo; Rain → arrows on the aimed area; Jumping/Travel/Movement with a ranged attack or a negative
  reach → escape (a hit, then a jump back: Escape Shot, Disengage, Rake, Wave of Frost); with Channel → charge (Shield
  Charge, Rampage, Gathering Storm); with Jumping/Travel → leap (Leap Slam, Vaulting Impact, Thunderous Leap,
  Stampede); a hit with the projectile flag → projectiles (Lightning Arrow, the spears, the grenades, Molten Blast);
  MeleeSingleTarget → strike; anything else → slam (melee areas in front). 102 of K0's 109 K2 gems get a shape; the
  others are buffs or have no hit (Magma Barrier, Wind Dancer, Ice-Tipped Arrows, Trail of Caltrops, Charged Staff,
  Toxic Domain, Walking Calamity).
- **Numbers**: the hit's damage is the main hand's (the skill's final stats) × (1 + BaseMultiplier / 10 000), with the
  supports' more damage; the attack time is the weapon's × 100 / (100 + speed) plus total_attack_time_+_ms.
- **Geometry and timing (ours)**: hit k of n at (k + 1)/(n + 1) of the attack time (the contact at half for one hit);
  a strike walks into reach (the client does) and hits its target, or the nearest monster round the aimed point, plus
  the hit's area; a slam keeps wave 30's geometry; projectiles leave at the contact from the player's cell, fanned 8°
  apart (60° at most), fly 60 cells at Chaos Bolt's 350 cells/s, are stopped by walls, strike each monster once
  within 4 cells of their line, pierce, splash their area round the monster struck, then chain to the nearest monster
  within 30 cells; a rain hits the aimed area 0.3 s after the contact; a leap lands at the aim (30 cells at most, the
  last walkable cell on the line) at the contact; a charge rushes 30 cells at 3× the walk speed; an escape jumps 12
  cells back. The server's walk estimate is placed where the action takes the player. A new use drops the last one's
  hits not landed yet; a move drops only melee ones.
- **The weapon requirement**: a gem attack whose `weapons` the main hand is not in is refused (no echo, no mana). The
  client greys it itself from the skill record's source byte and the hand records (wave 26 follow-up); a gem's skill
  now takes weapon set I's source whenever the hand holds a weapon (`HandOf`), not only when the weapon's basic attack
  is granted: with a bow and no Bow Shot (before `item_types.py` above) Lightning Arrow was judged unarmed.
- **Ranged hands**: `AttackPoe2.Of` makes any attack with a bow or crossbow in the main hand (stat key 3 = 6 / 18) a
  projectile with an attack's hit (`Ranged`, flags `0x4201`), 60 cells; Bow Shot and Crossbow Shot fly like Chaos
  Bolt.
- **Crossbow ammo** (ours, the client's ammo state is not mapped): a use with no bolt loaded loads (no damage, the load
  time), the next fires the shot (Fragmentation Rounds: 10 bolts at 20 %, pierce 2), one bolt a use. Whether the client
  wants the shot effect as an Actor skill of its own is not known; it is not granted.
- **Mana** is now also spent for a gem attack on a monster and for each repeat of a held gem attack (it was only the
  first use at the ground); a held attack ends without mana.
- **Stun** (superseded by wave 82's numbers and messages; this was ours, after PoE2's described rules): threshold
  the monster's maximum life; a hit builds damage × (100 + stun %) / 100; one hit of 15 % of the threshold interrupts
  (0.35 s), a build-up reaching it heavy-stuns for 3 s and starts again; lost 4 s after the last hit. A stunned monster
  stops (its walk stopped, the swing in progress dropped, no decision until it ends).

To check live (each class with its starting gem, `Game_POE2_TRACE=1`): Boneshatter / Earthquake / Rolling Slam with the
club; Lightning Arrow and Escape Shot with the bow (the arrows' hits land, Escape Shot's jump ends where the server
puts the player); Fragmentation Rounds with the crossbow (what the client plays on the first use: a load or a shot —
if a shot, swap the order in `BeginSkillAttack`); Falling Thunder / Killing Palm with the quarterstaff; Leap Slam's
landing cell against the client's; a bow gem with a mace in hand greyed; a heavy-stunned monster standing still.

Not done: Spear Throw (the spear's implicit `local_display_grants_spear_throw_skill`, not granted yet), Crossbow Shot's
own bolts (Basic Bolt reload), charges (power/frenzy/endurance: Falling Thunder's bolts, consumers), combo stacks
(Tempest Bell, Whirling Slash's stages), Boneshatter's shockwave on a heavy-stunned target, Lightning Arrow's beams
(their own target count), channelled skills held (Snipe, Shield Charge's hold), cooldowns, ailments and conversions,
Parry and Raise Shield (block), and monsters' stun bar and animation.

## Wave 62 — the player's spells and elemental ailments (2026-11-29)

Static work and unit tests on the skill engine, not tried live. Code: `World/Poe2Spells.cs` (the spell of a gem level,
its kind), `InstanceSessionPoe2.Spells.cs` (the behaviours, registered by GrantedEffects Id: 33 skill gems' spells and
23 weapon or other player spells, `Poe2SpellKeys`), `InstanceSessionPoe2.SpellAilments.cs`, `SpellsPoe2Tests`; small
hooks in `InstanceSessionPoe2.cs` (shock in `DamageMonster`) and `.Monsters.cs` (a frozen monster stands, a chilled one
walks slower).

- **The spell of a use.** The gem level's stat sets from gems.json (wave 61): each set's constant and level stats
  (added up when a stat is in both: Frost Bomb's radius 24 + 0 at level 1, + 7 at level 20), its resolved damage by
  element (Spark level 1: lightning 1–10) and its damage over time per minute. A weapon's own spell (a staff's
  Firebolt, a wand's Bone Blast) is found in the gem table by its GrantedEffects Id at the GEPL row the weapon grants;
  the Withered Wand's Chaos Bolt stays on its live-tested path. The kind comes from a table of effects
  (`Poe2Spells.KindOverrides`) or the ActiveSkillTypes: Channel, Projectile (with `base_is_projectile`), Chains, Nova,
  Orb, Storm, Wall, Area; a damaging spell of no shape is a strike on the target (Power Siphon); curses, buffs, minions
  and spells without damage are left to the others.
- **Timing.** The engine's cast time (`base_spell_cast_time_ms`, else CastTime); the spell leaves at two thirds of it
  (Chaos Bolt's contact) as a cancellable entry: a new use before it drops it, a walk does not.
- **Kinds.** Projectiles: n of them (+ the supports' extra) in the client's fan from the client's spawn ("Projectile
  flight and collision" below; with `Game_POE2_PROJECTILE_GEOMETRY=0` a fan of our own, 30° (Spark 70°)), all round with
  `projectiles_nova`; speed from Projectiles.dat by name for six spells (Spark 1000, Fireball and Firebolt 1040, Frostbolt
  300, Ball Lightning 400, Bonestorm 2700 world units/s), else 1500; range `projectile_maximum_range_override`, else
  the duration at that speed (at most 150 cells), else 70 cells; a wall of the walk map stops one; each strikes the first
  live monster its cells touch by the client's test (`always_pierce`: every one, once; before, within 4 cells of its
  line); Spark's sparks fly the client's own
  wandering paths instead ("Spark's sparks" below); an explosion set (Firebolt, Fireball,
  Frostbolt) bursts where it stops; Ball Lightning discharges at the nearest monster in its radius every
  `ball_lightning_base_hit_frequency_ms`. Areas at the aim (at most 70 cells away), after `base_skill_detonation_time`
  (Frost Bomb) or `comet_fall_time_ms`; novas round the player; chains (Arc): the monster aimed at or nearest the aim,
  then `number_of_chains` jumps to the nearest monster not struck within `arc_chain_distance` (30 cells without);
  Flame Wall: a hit on the monsters on a wall of `wall_maximum_length` across the aim, then its burn while they stand in
  it, three walls at most; storms: a bolt every `lightning_storm_hit_frequency_ms` / `fire_storm_fireball_delay_ms` /
  `rain_hit_delay_ms` at a random monster in the larger radius, hitting in the smaller; orbs: Orb of Storms' chaining
  bolt every `orb_of_storms_base_bolt_frequency_ms` (at most `orb_of_storms_maximum_number_of_hits`), Solar Orb's pulse
  every `solar_orb_base_pulse_frequency_ms`; Contagion: its chaos damage over time on one enemy (the one clicked, else the nearest to the cursor), passed
  on to the monsters round one that dies with it (and its `contagion` buff); Living Bomb: in the monster aimed at, bursts
  round it at the end of its duration or its death; Essence Drain and Soulrend: their damage over time on the monster
  hit; Profane Ritual and Tornado: a burning circle; Incinerate: one action for the hold (the engine's echo off), a hit
  in a cone (`incinerate_cone_angle` each side) every cast while held, steered by the re-aims; Flameblast: a stage per
  repeat, the burst on release (20 + 6 units a stage, +75 % damage a stage); Lightning Warp: the burst at the monster
  aimed at (no teleport). Damage over time: one per skill and element on a monster (the stronger kept, refreshed), a
  tick every 0.25 s (ignite, contagion as their buffs). The client drains the bar itself at
  `life_lost_per_minute_nonlethal`, sent (`0x1d3`) when a monster's rate changes, and gets a `0x1cf` only at the drain's end,
  a hit or the death (`InstanceSessionPoe2.LifeDrain.cs`; Agents/docs/poe2-client-messages.md, "Damage over time on the
  life bar", also on the steps of low-life monsters). The death does not wait for the next tick: the client's bar stops at
  its last point, so the kill is dealt when the life has run out (`DotDeathTick`, seen live 2026-12-26).
- **The hit.** Each element rolled, times the supports' more damage (the engine applies it to attack hits only), one
  `HitMonster` with `0x1cd` flags `0x4080 | 1 << element` (physical 0x01, fire 0x02, cold 0x04, lightning 0x08, chaos
  0x10: Chaos Bolt's live `0x4090` and the melee hits' physical bit fit it; the others are not seen live), the cull
  (`spells_have_culling_strike`, `kill_enemy_on_hit_if_under_10%_life`: 10 %), then the ailments.
- **Ailments** (threshold: the monster's maximum life; PoE2's base values as we know them). Chill: a cold hit slows the
  monster's walk by 10 % + its share of the threshold (at most 50 %, × `active_skill_chill_effect_+%_final`) for 2 s.
  Freeze: cold damage × (1 + `active_skill_hit_damage_freeze_multiplier_+%_final`) builds up (lost after 4 s without a
  cold hit); at the threshold the monster is frozen for 4 s: its swing is lost, it stands. Shock: chance = the lightning's
  share of the threshold × (1 + `active_skill_shock_chance_+%_final`); 20 % more damage taken (× `shock_effect_+%`) from
  every hit for 4 s. Ignite: chance = the fire's share × (1 + `active_skill_ignite_chance_+%_final`); 20 % of the fire
  damage a second for 4 s. Each goes out as its buff (`chilled` with the slow, `shocked` with the damage taken,
  `frozen`, `ignited`).
- **Units.** A radius stat is taken as decimetres: cells = units × 10 / (250/23) (Ice Nova's 32: 29 cells), plus 1.5
  cells of slack. The engine's helpers and Rolling Slam divide by 250/23 instead (2.9 cells): one of the two is ten times
  off. The live monsters' `MaximumAttackDistance` (Rotting Guard 7) works as cells, and the player walks 36 cells (about
  3.9 m) a second, which favours decimetres; Ice Nova's reach live settles it.

To check live: Spark at a Rotting Guard (the hit about 0.5–0.8 s after the cast, a cast every 0.7 s while held); Ice Nova
with one monster at 2.5 m and one at 4 m (the radius); Frost Bomb's burst after 4 s and its 6 s cooldown; Flame Wall
burning monsters that walk through it; Contagion spreading on a kill; a freeze after two or three Ice Novas on a weak
monster; the element bits of `0x1cd` (a cold hit `0x4084`); the chilled / shocked / frozen buffs on a monster.

**Spark's sparks** (2026-12-01, `src/GameServer.Core/World/Poe2SparkPath.cs`, `Poe2TinyMt.cs`). The server flew each
spark straight and struck the first monster on that line; the client draws them wandering, so damage landed where no
spark was drawn and drawn sparks went through monsters. The client's sparks are deterministic from data the server
has, and the server now flies the same paths (`Game_POE2_SPARK_PATHS=0`: straight, as before):
- *The class.* ActionTypes `0x7859` (constructor `0x141bdc680`, vtable `0x14347c410`; live, every Spark hit's current
  action had id `0x7859`). Each spark is its own detached clone of the cast (`0x141b2ba50` / `0x141b2af90`: the cast's
  counter `0x14142b780` gives 2, 3, 4 … in firing order; the default fan `0x141b359d0` fires left to right).
- *The random source.* A TinyMT32 at the clone's `+0x698` (mat1 `0x8f7011ee`, mat2 `0xfc78ff1f`, tmat `0x3793fdff`;
  init_by_array `0x1415deb00`, a step shifting the other way round from the reference), seeded in the spark's start
  (vtable `+0x8c8`, `0x141bdd570`, at `0x141bdd638`) from the action sequence (`+0x122`: `0xffff` for the server's
  `0x1c8`), the clone index (`+0x124`), the repeats left (`+0x398`: `spell_repeat_count`, `0x141a47f50`) and the
  caster's object id. Nothing comes from the network or a clock. Draws go through MSVC's `_Rng_from_urng`
  (`0x1404eec00`) and the client's float distribution (`0x1404fd600` / `0x1404fe230`: k in [0, trunc(max − min + 1) ×
  1000], k / that × (max − min) + min).
- *The start.* Duration `+0x6ac` = Uniform(d ± x), d = `skill_effect_duration`, x = min(`spark_random_duration_%`,
  100) % of d (one draw even at 0); the first leg Uniform(10, 15) cells (at most `spark_pathing_width_bounds` when over
  4; `0x141bddf50`) straight at the aim; heading `+0x6b0` and base `+0x6c8` = atan2 of the aim; a corridor from the
  spawn ±500 cells along the aim (`+0x6dc` → `+0x6d4`); each leg at Uniform(0.8, 1.2) × the projectile speed.
- *Each next leg* (arrival, vtable `+0x840` → `0x141bdccc0` → `0x141bdcd50`, always mode 0, so the wall and bounce
  branches are not reached from it): a new heading (`0x141bdd9f0`: turns of 30–60° within ±90° of the base,
  weighted by how far the heading is from the limits; within 0.5 cell of the corridor's edge (`spark_pathing_width_bounds`
  20) the heading is reset to the base ∓ 50° and turns only back; ±45° without a corridor), a new length, the leg
  trunc(cos, sin × length); a leg ending beyond the bounds (`0x1421a6830`) is cut to at most one cell.
- *The end and the hit list* (vtable `+0x1c0`, `0x141bddff0`, every frame): after the duration, or once 150 cells
  (`0x57e4`) from the start; the spark's own hit list (`+0x570`) is cleared every
  `spark_min_time_between_target_clearing_ms` (660) since its spawn (100 ms for behaviour variations 1, 2 and 4;
  Spark's GrantedEffects SkillID, its variation, is 5), so a spark that goes on (pierce) can strike a monster again in
  a later window. The server keeps one hit list per spark with the same windows.
- *Checked* against the client's own machine code run under an emulator (unicorn): the seed's state, the first raw
  draws for three keys, the float and integer distributions, the corridor distance, the vector scale and normalise,
  and the CRT's cosf / sinf / atan2f within an ulp (`SparkPathPoe2Tests`; the vectors come from
  `scripts/re/poe2/spark_vectors.py`, which needs `unicorn`).
- *The spawn, the fan and the touch* are the generic projectile code's ("Projectile flight and collision" below): a
  spark starts at the cell of the player's cell centre + 65 world units along the facing (the clip's contact position
  (0, −65, 0), all four of Spark's clips), aims at the client's fan points (Spark's Projectiles row has
  UseTargetLocation, so each aims at the target's distance, not 150 units), and touches a monster when the distance²
  between the cell it steps into and the monster's cell is under (ObjectSize + 1)² (Spark's CollisionRadius 1). An
  earlier note read the fan's width from the caster's Actor `+0x1e8`: that read (`0x141b2992d`) is the Actor's
  attached-object contact handle (`0x141b1f480`), and the fan's width comes from the action (`0x141b29270`).
- *Not derived yet.* What Spark does after a wall stops a leg (the move does not enter the blocked cell; the server
  takes the next leg from there); frame timing (a leg ends on the frame that reaches it).
  `scripts/re/frida/poe2-spark-trace.js` logs every spark's seed, generator state, start, legs and arrivals and the
  fan's step.

**Projectile flight and collision** (2026-12-03, `src/GameServer.Core/World/Poe2Projectiles.cs`, the session's
`SpellFlyCells` / `SparkFlyCells`; switch `Game_POE2_PROJECTILE_GEOMETRY`, on). The server flew every player projectile
from the player's cell in a fan of its own and struck any monster within 4 cells of the line, so damage landed where
nothing was drawn and drawn projectiles passed through monsters. Static work on Steam build 26744644; the fan step, the
facing and the stepped cells were run under an emulator against the client's code (`scripts/re/poe2/spark_vectors.py`,
`ProjectilesPoe2Tests`); not seen live.
- *The contact event* (`0x141b193e3`, the projectile action's contact): the event's `+0x48` vector is the timeline's
  StandardEventType "contact" "position" (model space, world units; x negated when the Positioned is mirrored, `+0x1e4`
  bit 0x10; scaled by the Render scale `+0x218` when the event names no bone; replaced by a locator of an attached
  object when the Actor's `+0x1e8` handle is set, `0x141b1f480`, which no player spell's timeline sets).
  `scripts/re/poe2/player_clips.py` writes it as each clip's `contactAt` in `data/poe2/player-clips.json` (regenerate
  the file; without it the server logs a gap and starts the projectiles 30 units ahead). The origin is the caster's
  cell centre, (cell + 0.5) × 250/23; the facing is the caster's Positioned `+0x44c` (`0x141b1f680`), which the turn to
  the target sets (`0x14197d4a0` → `0x141de9a10`): fmod(atan2f(dy, dx) + π/2, 2π), + 2π when negative.
- *The release* (`0x141b19860`): c = the contact turned by the facing, (x cos φ − y sin φ, x sin φ + y cos φ), is the
  spawn offset with `projectile_uses_contact_position` (stat row 0x1131), the direction with
  `projectile_uses_contact_direction` (0x192b), and is added to the target with
  `maintain_projectile_direction_when_using_contact_position` (0x15da). `use_scaled_contact_offset` (0x1a00, Glacial
  Lance) takes another branch, not ported.
- *Fire* (`0x141b19bd0`): the aim A = the action's target cell centre (`+0x150`; on the caster's own cell it is moved
  first, "Aim at the own cell and point-blank releases" below); |A − O| is raised to 60 +
  `minimum_projectile_target_distance_+` × 250/23; the spawn S = O + c, or without a contact O + unit(A − O) ×
  (`projectile_firing_forward_distance_override` or 30), or O with `projectiles_not_offset`, a trap or a mine; S is then
  walked out from O's cell and `check_for_targets_between_initiator_and_projectile_source` may pull it back (below); the
  target T = S + unit(c) × |A − O| with a contact direction, else A.
- *The fan* (`0x141b359d0`, the step `0x141b15b40`): the parameters come from `0x141b29270` through the action's
  vtable: the width a (`+0xa30`, `0x141b2d1b0`: `total_projectile_spread_angle_override`, else 60), the fixed spread
  (`+0xa38`, `0x141b2d220`: −1 with `projectile_remove_default_spread`, else `fixed_projectile_spread`), the parallel
  offset (`additional_projectiles_fired_with_distance_offset`); m = (100 + `multiple_projectiles_projectile_spread_+%`)
  / 100, D = |T − S|; step = clamp(atan(a m / D), min(`minimum_per_projectile_spread_angle_degrees`, cap), cap), cap =
  min(2π, m × 120°) / (n − 1); a fixed spread gives max(deg, 0) × π/180 / (n − 1). The k-th projectile (k = 0 … n − 1,
  the clone index 2 + k) aims at S + R((k − (n − 1)/2) × step) unit(T − S) × L, L = D when the Projectiles row's
  UseTargetLocation (`+0x3c`, the action's `+0xa88`) or `reverse_projectile_spread` is set, else 150. The aim and spawn
  cells are floor(world × 0.092).
- *The steps* (`0x141dea180` walks the line stepper `+0x208`: setup `0x141ed6ca0`, next `0x141ed72b0`): from a whole
  cell, the longer axis one cell a step (x on a tie), the other floor(acc), acc = start + 0.49 (positive slope) or 0.5,
  plus the slope each step in single precision; the k-th cell at k / steps of the leg's time.
- *The touch* (`0x141dea740`): the terrain test first (the cell's walk value against the size + 1, result 2: the
  projectile does not enter; the server's walk map stands in for the projectile layer), then the grid query
  `0x141dfdb80` → `0x141e00b30`: an object e collides when (e − c)² < (max(s + r, 1) − 1)², s = max(e's object_size,
  secondary_object_size) (a monster: its MonsterVarieties ObjectSize), r = the projectile's Positioned `+0x1f8` + 1, and
  `+0x1f8` is the Projectiles row's CollisionRadius (`+0x3d`, written by the clone `0x141b2bcf2`; CollisionCandidateRadius
  `+0x5b` goes to `+0x1f9`, the size others see). The filter `0x141deb190` (team table `0x142f1cc20`) and the
  projectile's own callback (Positioned `+0x1d8`) decide the hit. Spark 1, Fireball / Frostbolt / Ball Lightning /
  Bonestorm 2, the wand and arrow rows 1; for a spell whose row the server does not know by name, the base
  Projectile.ot object_size 1 (not derived).
- *Elsewhere*: the wand's Chaos Bolt cast at the ground and the attack projectiles (bow, wand volleys) keep their own
  flights and use the same touch test at their sampled cells (radius 1, the WandProjectile / DefaultArrow rows).
  Not ported: the projectile's height layer (`+0x499`, the terrain value the move compares), a continuing move's
  sub-cell start, and the frame quantisation of the steps.

**Aim at the own cell and point-blank releases** (2026-12-04, `Poe2Projectiles.OwnCellAim` / `SpawnWalk` / `Between`,
the session's `StartAim`, `ProjectileRelease`, `AttackRelease`; switch `Game_POE2_OWN_CELL_AIM`, on). A Spark cast at
the player's own feet went in a fixed direction of ours, and a point-blank Spark started 65 units (6 cells) ahead of
the player, past a monster standing in melee range, so the server missed what the client struck. Static work on Steam
build 26744644; the seeded draw is checked against the client's code under an emulator; not seen live.
- *The start* (`0x141b17400`, which every projectile action class calls first; vtable `+0xc8` `0x14197b870`): when the
  action's target cell `+0x150` is the caster's own (`+0x444`, or `+0x158` with `+0x142` bit 13) and the skill is not
  `projectiles_rain` (vtable `+0x810`, `0x141b16960`: stat `0x2668`), it seeds a TinyMT32 with five words (the inlined
  init_by_array `0x140bf0170`, the 5-word form of `0x1415deb00`): the action sequence `+0x122` (0xffff for the
  server's `0x1c8`), the clone index `+0x124` (0 for the action itself: the base constructor `0x14197a3b0` zeroes it, only
  the clone `0x141987cd0` sets it), the hit count `+0x5a0` (0 from the projectile constructor `0x141b15c20`, counted by
  `0x141b27600`), the repeats left `+0x398` and the caster's id (entity `+0x88`). One float θ in [0, 6.28318]
  (`0x1436232a8`; `0x1404fd600` / `0x1404fe230`), and the target cell becomes (x − trunc(sin θ × −60), y + trunc(cos θ ×
  60)) (`0x141b17548`–`0x141b17593`, sinf `0x140225680`, cosf `0x140225670`, `0x143624a08` −60, `0x143623600` 60),
  stored with `0x141988600`. The start then turns the caster to `+0x150` (`0x141a4a500`, vtable `+0x718` / `+0x18`, →
  `0x14197d540`), so the cast leaves that way. No clock is in the seed: every own-cell cast of one player goes the same
  way, about 60 cells off. The server moves the cast's aim the same way when the use arrives (`StartAim`; spells and gem
  projectile attacks, not a monster target, not a rain).
- *The fire* does the same draw (`0x141b1a03a`–`0x141b1a0f4`) when floor(O × 0.092) is still the target cell at the
  release (the player walked onto it), with the facing the start left.
- *The spawn walk* (`0x141b332e0`, `0x141b1a3c2`): a Bresenham walk from O's cell to S's cell (the longer axis one cell
  a step, an error term from −steps / 2); each cell the projectile layer lets through (`0x141d1af50` layer 1, value
  ≥ 1; the server's walk map stands in) moves S to that cell's centre unless the centre is A′ itself; a refused cell or
  A′'s ends it. So S is always a cell centre, before the first wall between the player and the hand.
- *A target between* (`check_for_targets_between_initiator_and_projectile_source`, `0x141b1a3c7`–`0x141b1a5d8`): when
  S ≠ O, a corridor from O to S in cells (× 0.092), CollisionCandidateRadius × 250/23 × 0.092 wide (the Projectiles
  row's `+0x5b`, `0x141b1a4b5`; `0x141b33520`), and each object an axis-aligned square of half side its targeting size
  (Positioned `+0x1fa`, a monster's ObjectSize) round its cell (not the cell's centre, `0x141b33940`); they overlap on
  the x, y, along and across axes (`0x141535550` projects the corners; inclusive). The filter (`0x1419a6ac0` →
  `0x1419a72c0`) keeps live, targetable hostiles (team table `0x142f1cc20`) and the one whose cell is nearest
  trunc(O × 0.092) (squared). The spawn moves to the projection of that object's cell centre P on O–S: t = (P − O)·(S −
  O) / |S − O|², O when t ≤ 0, S when t ≥ 1, unless that point is A′. Spark (CollisionCandidateRadius 2), Essence Drain,
  Lightning Arrow (1), Poisonburst Arrow (1), Lightning Spear (3), Stormcaller Arrow and Snipe set it (Escape Shot and
  Falling Thunder's projectiles too, which the server does not release as projectiles). A monster in melee range now
  gets the spark's first cells; without the row (Essence
  Drain, Stormcaller Arrow, Snipe: their Projectiles row is not known by name) the check is skipped and the gap logged.
- *Fire backwards* (`projectile_cannot_fire_backwards`, `0x48ab`, `0x141b1a6b9`): without a contact direction and with
  the spawn farther from the caster than the aim, the target becomes S + (A − O) × |A′ − O| / |A − O|.
- *The attacks* (`InstanceSessionPoe2.Attacks.cs`): a gem's projectile volley (Lightning Arrow, the spears, the
  grenades' former path) now leaves from the same release (its effect's main stat set's flags, the clip's contact, the
  fan), computed once for the volley at its release; its speed is the Projectiles row's ProjectileSpeed when the row is
  known by name (Lightning Arrow 5400, Poisonburst Arrow 3260, Lightning Spear 2500 units/s; before, all flew at the
  wand row's 3800), and its touch radius the row's CollisionRadius.
- *Checked* (`ProjectilesPoe2Tests`, the emulated `owncell` vectors of `scripts/re/poe2/spark_vectors.py`: the 5-word
  state, θ and the cell offset for five seeds; the walk, the corridor, the fire-backwards rule; a point-blank Spark and
  Lightning Arrow, own-cell casts of both).
- *Not derived*: which Projectiles row a player skill fires when the row's name is not the skill's (the client takes it
  from the skill's metadata, not a table); the walls of the projectile layer (the walk map stands in); the order of two
  equally near candidates in one 23-cell tile (the client's object list order).

**The early skills' hit shapes** (2026-12-04): every skill gem a character can find in Acts 1–2 (uncut tiers 1–5 in
gems.json), what the server does with it and how far that is the client's. "Client" means derived from the client's
code or data; "ours" a server model.

| Skill | Server shape | Client-derived | Ours / not done |
|---|---|---|---|
| Spark | projectiles, wandering paths | seed, legs, corridor, end, fan, contact spawn, cell steps, touch, hit list windows, own cell, point-blank corridor | wall bounce of a leg; projectile layer |
| Essence Drain, Frost Darts, Fireball | projectiles | contact spawn, fan, steps, touch, own cell, walk; Frost Darts' speed (row 1961) | Essence Drain's row (no between check yet); Frost Darts' explosion mortars; Fireball's ring |
| Ice Nova, Bone Cage | nova round the player | radius stat | radius unit (wave 62), slack |
| Frost Bomb, Volcano, Entangle | area at the aim after its delay | delay stats | 70-cell cast range |
| Flame Wall | wall across the aim | `wall_maximum_length` | wall width, three walls |
| Contagion, Living Bomb, Orb of Storms, Arc | their wave 62 kinds | stats | target choice, chain reach without `arc_chain_distance` |
| Lightning Arrow, Poisonburst Arrow, Lightning Spear, Stormcaller Arrow, Snipe, Twister, Rolling Magma, Explosive Spear | projectile volley | release (contact, fan, own cell, walk, between), row speed and touch radius (the first three) | the flight is sampled, not stepped by cells; Stormcaller's bolt, Poisonburst's cloud, Lightning Spear's split, Twister's wander and hit interval, Rolling Magma's bounces, Explosive Spear's detonation |
| Explosive Grenade, Flash Grenade | area at the aim after `base_skill_detonation_time` (was: a colliding arrow) | fuse, area radius, no collision in flight | the ballistic arc (`projectile_ballistic_angle_from_reference_event`) and the bounces (`ballistic_projectiles_always_bounce`): the burst is at the aim |
| Freezing Salvo | area at the aim on landing (was: a colliding arrow) | ProjectileNoCollision + GroundTargetedProjectile | the seals' repeats, the flight speed (no row by name) |
| Lightning Rod, Vine Arrow, Toxic Growth | rain on the aim | — | the 0.3 s fall |
| Escape Shot, Disengage, Rake | hit, then a jump back | — | the arrow fired at the ground (`projectiles_fire_at_ground`, `projectile_distance_override` 20), the jump distance |
| Boneshatter, Killing Palm, Whirling Slash, Lunar Assault, Armour Breaker, Cull the Weak, Fangs of Frost, Staggering Palm | strike on the target | walk-in range test, contact timing | strike radius 1.5 cells without a radius stat |
| Rolling Slam, Earthquake, Furious Slam, Frozen Locus, Glacial Cascade, Falling Thunder, Tempest Bell, Wind Blast, Wing Blast | slam areas in front | contact timing, radius stats | the centres (reach, roll distance 3), aftershocks, Falling Thunder's charged projectiles |
| Shield Charge | charge | — | distance and speed |
| Crossbow ammo (Armour Piercing, Fragmentation, Permafrost, High Velocity, Incendiary) | load, then a volley | bolts and load time from the data | the shot's release geometry (its effect's flags are not in the gem's sets) |
| Raise Zombie, Unearth, Skeletal Sniper / Arsonist, Enfeeble, Infernal Cry, heralds, Spirit skills | minions, curses, warcries, buffs (waves 51, 64) | — | not hit shapes; their own waves |

Not done: infusions and remnants (Spark's and Ice Nova's infused sets, Fireball's ring, Frost Bomb's exposure),
knockback, the teleport of Lightning Warp, Bonestorm's charge, Flameblast's cooldown during the channel, Ember
Fusillade's hover, Frost Wall's blocking crystals, corpse targeting (Detonate Dead, Volatile Dead), monster resistances,
crits, spell damage from passives and the wand, cast speed.

## Wave 81 — ground effects (2026-11-30)

Static work and unit tests on Steam build 26744644; nothing tried live. The grounds are **off by default** until the
client object is seen live. Code: `World/Poe2GroundEffects.cs`, `Protocol/Instance/GroundEffectObjectPoe2.cs`,
`InstanceSessionPoe2.GroundEffects.cs` (with `BossGroundPoe2`), one-line hooks in `InstanceSessionPoe2.Spells.cs`
(`SpellReleaseAt`) and `InstanceSessionPoe2.Bosses.cs` (`StartMove`), `scripts/re/poe2/ground_effects.py` (writes
`data/poe2/ground-effects.json`). Tests: `GroundEffectsPoe2Tests` (14).

PoE1 in this repo has no GroundEffect objects: `FlaskGrounds.cs` draws the art as an `EffectObject` and keeps the effect
on the server, and PoE1's GroundEffect reader (`schema.md`, `0x141e1b500`) was never used.

**The object type (high confidence).** Five `.ot` files under `Metadata/Effects/Spells/ground_effects/`:
`ServerGroundEffect` (abstract), `ServerOnlyGroundEffect` (`server_only`, `no_serialise`), `ClientOnlyGroundEffect`
(`client_only`), `FillGroundEffect` (no Animated), and `VisibleServerGroundEffect`, the one the server sends:
BaseEvents, Positioned (`object_size = 0`, not blocking), Animated, GroundEffect (`object_type = "Server"`), Buffs and a
client Render. Deserialize order: Positioned, BaseEvents, Animated, GroundEffect, Buffs.

**The GroundEffect component (high confidence on the layout, medium on the meanings).** Name getter `0x141d889b0`,
vtables `0x1434df038` (GroundEffect) and `0x143522658` (ClientInternalGroundEffect), constructor `0x141d88bb0` (size
0xa8; the time left at +infinity, `+0x5e` = 1). Slot 17 `0x141d8a9f0` writes, slot 19 `0x141d8ae80` reads the creation:
1. a u16 GroundEffects row, checked against the row count (stride 0xeb);
2. the sub-reader `0x141d8ab30` (writer `0x141d8a830`): a u8 of flags, a u32 holding the f32 time left in seconds
   (`+0x58`), then per flag bit 0 a u8 radius (`+0x48`), bit 1 a u16, bit 2 and bit 3 a u8 each, bit 4 three u32 (a
   growth), bit 5 fading, bit 6 `+0x5e`; the writer sets each bit when its field is not zero, so the server's object
   sends bit 6;
3. with Animated, a u8 and an f32 (the animation and its start time, to `0x141d51080`).

The tick (slot 10, `0x141d891e0`) counts the time down (skipped at +infinity), ends the effect at 0 and plays the row's
EndEffect at the fade time. The radius byte is compared in grid cells. Slot 22 (`0x141d8ae40`) reads the sub-blob without
the row and is likely the component update; it is not used. That the time is in seconds is medium confidence (as the
buffs' f32 durations of `0x1eb`).

**The tables.** GroundEffectTypes (53 rows: Id, Stat, two BuffDefinitions; IgnitedGround → `ignited_ground`,
ChilledGround → `chilled_ground`, CausticCloud → `caustic_cloud`, ShockedGround → `shocked_ground`). GroundEffects (377
rows), keyed by (type, art variation, version 2 = PoE2's art), with the art radius, AOFiles, the loop and EndEffect.
Skills name their art with `ground_<kind>_art_variation` stats (fire, ice, lightning, caustic, blood, maelstrom,
quicksand, oil, tar, sulphite, spores, vortex_lightning, temporal_anomaly, generic_ground); e.g. the Devourer's
`CGEMudBurrowerVomit` caustic 1000 → row 174 (`MudBurrower/acidic_ground.ao`). What a kind does comes from its buff's
`base_<type>_damage_taken_per_minute` stats (`caustic_cloud` chaos, `vortex` cold, `ground_sulphite` lightning and
physical, `quicksand_aura` physical and cold); the ignited, chilled and shocked grounds have no stats and are treated as
ignite, chill and shock (ours).

**What the server does** (with the grounds on).
- A ground is a circle with a kind, a side, a damage over time a second, a key with a limit (the oldest goes) and an
  end, on the skill engine's scheduler (a pause stops their time).
- Every 0.25 s a monster's ground hurts the player (energy shield, then life, `0x1cf`; the strongest ground of each
  kind and type, no stacking), with the kind's buff (`0x1eb`) while the player stands in it and `0x1ec` on leaving. The
  player's ground hurts monsters through `SpellAddDot`; chilled ground chills (30 % slow) and shocked ground shocks (20 %
  more damage taken), lasting 0.5 s after the monster leaves (ours).
- The spells with `CreatesGroundEffect` (each kind ours, from the skill descriptions): Incinerate's burning ground
  (8 s), Ice Nova's chilled ground (8 s), Lightning Warp's shocked ground, Corpse Cloud's caustic cloud (drawn only).
- The bosses: every move whose skill is `monster_cast_ground_effect_location` lays its ground at the move's aim at its
  hit time (radius and duration from the skill's stats; damage 25 % of the move's average hit a second, ours). Two
  script moves are paired with their boss's ground skill (the Devourer's goop, Asinia's delayed blast). Scripts can call
  `b.LeaveGround(…)`. Beira has no ground skill in the data.
- With the objects on, each ground is a `VisibleServerGroundEffect` (Positioned at the centre, team 1 for a monster's;
  Animated with the row's first AOFile; GroundEffect with the row, flags `0x41`, the seconds and the radius in cells),
  removed with `0x2fa` one second after its end (ours) or at once when a newer ground of its key replaces it.

**Switches.** `Game_POE2_GROUND_EFFECTS=1` turns the server-side grounds on (off by default: a ground the client cannot
draw would hurt from nothing); `Game_POE2_GROUND_OBJECTS=1` also sends the client object (off by default).

**Not done.** The player side of chill and shock and the slows of tar, oil and quicksand (the buffs show, nothing
changes); consecrated ground's regeneration; the component update (slot 22); the client-only grounds of monster mods;
the attack skills' grounds (Oil Grenade, Jagged Ground, Briarpatch, Holy Descent, Shocking Leap); Lachlann's cold
ground; the art scale (the art radius is not used).

**To check live.**
1. `Game_POE2_GROUND_EFFECTS=1 Game_POE2_GROUND_OBJECTS=1` and Ice Nova: the chilled ground draws round the player
   with no "Buffer Underflow" and fades after 8 s. If it does not draw, try without the Animated `.ao`; if the size is
   wrong, the radius byte is not the scale.
2. Whether the client ends the art itself at the time left (seconds), or 1000 times later (milliseconds).
3. With `Game_POE2_BOSSES=1`, the Devourer or a `FromData` boss with a CGE skill: the ground lies where the move aimed,
   life drops while standing in it, and the `caustic_cloud` buff shows and goes.

## Wave 82 — light stun, heavy stun, and the client's stun messages (2026-11-30)

Static work on Steam build 26744644; not tried live. Code: `StunPoe2.cs`, `InstanceSessionPoe2.Stun.cs`, hooks in
`InstanceSessionPoe2.cs` (`StunTick`, the skill-use guard), `.Monsters.cs` (`StunPlayer` in `DamagePlayer`) and
`.Attacks.cs` (melee hits marked; wave 63's stun rules moved out). Tests: `StunPoe2Tests` (10), two in
`AttackSkillsPoe2Tests`. This wave replaces wave 63's stun numbers.

**Decoded.**
- **S→C `0x1fc` is the actor animation**, PoE1's `0x1d1` (the TakeHit recovery seen live on PoE1). World factory
  `0x142197070` (vtable `0x1434fe658`, reader `0x141f796c0`): the object header, a u32 BE float (the duration in
  seconds) and a u16 BE. The Actor handler (`0x142159130`, case `0x1fc` at `0x142159ef0`) calls the Actor vtable
  `+0x100` = `0x141e601a0(duration, row, 0)` (InterruptActionsForDuration), which resets the queued actions, cancels the
  current one and plays the row for the duration. The u16 is an **Animation.datc64 row** (1088 rows, no longer a u8):
  TakeHit 5, Block 66, Knockdown 122, TakeHitForward / Backward / Left / Right 146–149, HeavyStun 231, HeavyStunBack
  232, HeavyStunForward 233, ElectrocuteForward … Right 262–265. It finds the row in the Actor's own animations
  (`0x141e63680`) and only logs when it lacks it. **Live 2026-11-30 it played nothing on the player**: Client.txt has
  "InterruptActionsForDuration attempting to interrupt object that doesn't have the animation:
  Metadata/Characters/Int/IntFour, anim: 231" (27 times) and "anim: 5" (34), against two FungusZombie varieties for
  231. Character.act has no TakeHit (only the directional four) and HeavyStun only inside weapon stance blocks.
- **The client's own stuns ride on the action hit `0x1cd`** (reader `0x1419a3de0`): flag `0x400` adds a u16 BE after
  the four build-up bytes, the stun in ms (`0x1419a3fa5`, hit `+0x50`), as PoE1's `0x1af`; a heavy stun byte `0xff`
  ("full", +∞) heavy-stuns. In ProcessDamagePackageInternal (`0x141e58fa0`) the heavy stun lambda `0x141e58090`, on a
  full byte, a crushing blow or a full bar, resets the bar, marks the hit heavy (`+0x55` bit 0), sets `+0x50` to the
  target's `base_heavy_stun_duration_ms` (`0x432a`; 1000 when 0, `0x141e58467`) and drops `0x400`. Then (`0x141e59ac7`)
  the target Actor's vtable (ClientActor `0x14351fde0`): `+0xe0` = `0x141e60970` for a heavy or `0x400` hit, `+0xd8` =
  `0x141e60d20` for `0x400` with flag `0x40` (Block 66, mode 3), `+0xe8` = `0x141e60be0` for an electrocute (`+0x55` bit
  2: rows 262–265, mode 2). `+0xe0` takes the angle a = angle byte × 360 / 255 − facing (`+0x44c`) + 180, mod 360: a
  heavy hit plays HeavyStunForward 233 when a is in 90–270, the target is_sprinting (`0x5746`) or has all_hits_stun_you
  (`0x5ada`), else HeavyStunBack 232; HeavyStun 231 when the Actor lacks the row (`0x141e63b30`), the directional TakeHit
  last; mode 1 (Actor `+0x2a3` bit 0, heavy-stunned). A `0x400` hit plays TakeHitBackward 147 (a > 315 or ≤ 45),
  TakeHitForward 146 (135–225), TakeHitLeft 148 (225–315), TakeHitRight 149, mode 3. All go through `+0x100` for `+0x50`
  / 1000 s. A hit without `0x400` or a heavy stun plays no flinch.
- **A player is immune to heavy stun** (`0x141e575c0`, `0x141e578b5`–`0x141e57938`, kept in the lambda's immune flag):
  an Actor whose type has a Player component (ActorType `+0xe8`, the "Player" index set at `0x141e4ae4d`, -1 for a
  monster) unless `player_is_not_inherently_immune_to_heavy_stun` (`0x6667`), Actor `+0x2a1` bit `0x40`, `+0x2a2` bit 8
  with `+0x4a0`, `all_hits_stun_you` without `must_sprint`, or its own hit with `self_hits_apply_heavy_stun` (`0x69c2`);
  `cannot_be_heavy_stunned`, `is_player_minion` (`0x482`) and a heavy stun in progress always protect. The lambda then
  returns before the gain: no build-up, and a full byte does nothing. What lifts it is below.
- **When a player can be heavy-stunned** (the client's own states, and where the stats come from):
  - *Actor `+0x2a1` bit `0x40` is an action's shield window.* `0x1419eadc0` / `0x1419eadf0` are slots 20 / 21 of the
    vtable `0x143414810` (no RTTI; destructor `0x1419eaba0` clears the bit too), a 0x18-byte action helper (`+8` the
    action, `+0x10` on) built by the factory `0x1419efaf0`, which static init (`0x14011b78d`) keeps at `0x1445f1db8`. Only
    five action constructors read it; each pushes the helper into its action's list `+0x2e8` (tag `0xe`) and keeps it in
    a field. Their names come from the action registry `0x14198dcd0` (name → FNV-1a folded to 16 bits, the id the base
    constructor `0x141a152d0` / `0x141a455a0` gets) and ActionTypes.datc64; the skills from ActiveSkills.ActionType:

    | Action (hash) | Constructor | Skills (ActiveSkills row) | Set | Cleared |
    |---|---|---|---|---|
    | ShieldBlock (`0xffec`) | `0x141576ec0` | Raise Shield `shield_block` (747), Kinetic Bash `hazardous_holdout` (748) | start (`+0x1a0` `0x141c7a130`) | contact (`+0x7b8` `0x141c7a230`) |
    | Parry (`0xe1f0`) | `0x1415a1f70` | Parry `parry` (941) | start (`0x141a25790`) | `end_parry` (`0xc8e6`, `+0x200` `0x141a258e0`; 0.3 s into `GP_buckler_parry_base_01`), else its end (`+0x168` `0x141a25920`) |
    | ChannelShieldCharge (`0xcff7`) | `0x141c1e470` | Shield Charge `channel_shield_charge` (6) | `begin_block` (`0xc354`, 0.416 s into `GP_shield_charge_start_base_01`; `+0x888` `0x141c20c10` from `0x141c1ec70`) | `end_block` (`0xaab9`, end clip; `+0x890`), its finish (`+0x30`, `+0x2c0`) |
    | ShieldDrum (`0xd8b1`) | `0x141486950` | Resonating Shield `resonating_shield` (749) | start (`0x141c7e9a0`) | end (`0x141c7ec00`) |
    | RuneWard (`0xb086`) | `0x141410940` | Runic Reprieve `runic_reprieve` (1138) | start (`0x1419c3310`) | contact (`0x1419c33f0`) |

    The action slots: `+0x1a0` is the action's start (the base `0x141a4a500`; called per repeat by `0x141a487a0`),
    `+0x168` its end, `+0x200` the animation-event reaction (`0x141a48fd0`), which calls `+0x7b8` on `contact`
    (`0x9b8d`, `0x141a493ef`). The event names were matched by their hash (FNV-1 folded, `| 0x8000`) against the
    `.atl` timelines. ShieldBlock's factory `0x1414842d0` builds a mine, trap or totem action instead for a skill with
    `is_remote_mine`, `is_trap` or `is_totem` (no window there). The client sets all of this itself when it plays the
    action, so in lockstep from the server's `0x1c8`: no message or stat is needed.
  - *Actor `+0x2a2` bit 8 with `+0x4a0` is riding a mount.* `0x141e5ef30` is the ClientActor's vtable `+0x210` (the ride:
    `+0x4a0` the mount entity, bit 8 on the rider, bit `0x10` and `+0x4a0` back on the mount; it reads `is_a_mount` and
    "Pathfinding"), called from the Actor's creation state reader `0x142156c70` (`0x142157ad2`) and the frame update
    `0x141e50ec0`. The mounts are `Metadata/Monsters/Mounts/Rhoa/*MountPlayerSummoned.ot` (`is_a_mount`), skills Rhoa
    Mount `summon_rhoa_mount` (ActionTypes SummonRhoaMount, MountMinion, DismountMinion, ToggleMountMinion). The server
    has no mounts.
  - *The stats* (every table column that refers to Stats, build 26744644): `player_is_not_inherently_immune_to_heavy_stun`
    comes only from the buff `runic_fortress` (BuffDefinitions 3142, with `passive_block_does_not_prevent_heavy_stun_build_up`)
    and Queen's Procession's stat set (GrantedEffectStatSets 8281 `QueensProcessionReservationPlayer`, with
    `self_hits_apply_heavy_stun`; buff `queens_procession_reservation` 3212); no mod, passive or map. `all_hits_stun_you`
    only from the buff `sprint_heavy_stunnable` (2853) and `must_sprint` only from `minimum_sprint_period` (2758): a
    sprinting player is heavy-stunnable once the minimum sprint is over (Character.ot `dodge_roll_sprint_minimum_time_ms
    = 100`, `sprint_end_stun_linger_duration_ms = 200`). These are server buffs: the client is heavy-stunnable then only
    if the server sends the stats.
  - *The bar during these actions.* All six skills' stat sets have `active_skill_does_not_decay_heavy_stun_during_action`
    (the decay `0x141e50ec0` skips while the current action has it, `0x141e52ff2`, key `0x478e`) and
    `active_skill_heavy_stun_decay_after_action_delay_ms = 2000` (put into the decay timer `+0x4bc` at the action's end,
    `0x141e538fa`, key `0x478f`).
  The light stun is dropped (`0x141e57f1d`) when the target is heavy-stunned or electrocuted (`+0x2a3` bits 0, 2), in an
  action its vtable says cannot be interrupted (`+0x2f0`, `+0x260`, `+0x270`), or has `cannot_be_stunned`,
  `virtual_cannot_be_light_stunned`, `keystone_unwavering_stance`.
- **The player's numbers** (`Metadata/Characters/Character.ot`): `base_heavy_stun_duration_ms = 3000`,
  `stun_base_duration_override_ms = 500`, `poise_decay_delay_ms = 2000`, `poise_decay_%_per_second = 50`,
  `light_stun_threshold_+%_final_per_number_of_times_stunned_in_past_duration_from_ot = 50` over
  `x_ms_for_number_of_times_stunned_in_past_duration_from_ot = 4000`, its own hits' physical and melee stun 50 % more.
- **`is_heavy_stunned`** (`0x4684`) is a stat the client reads, not one it sets: the stun bar's "stunned"
  (`0x1403adddf`), `hits_cannot_be_evaded_vs_heavy_stunned_enemies` (`0x141e7c9e0`), a "stunned, electrocuted or
  immobilised" test (`0x14239bd70`, with `is_light_stunned` `0x4683`, `is_electrocuted`, `you_count_as_immobilised`).
- **The enemy stun bar.** The UI (`0x1403adda1`…) fills it as `min(1, Actor +0x4e8 / poise_threshold)` plus
  `hunters_mark_build_up`; with `is_heavy_stunned` it shows "stunned". Shader `PShad_EnemyLifeBarStun`.
- **The Actor's poise.** Four 0x1c-byte entries at Actor `+0x4d8` (heavy stun first): decay % a second, decay delay,
  gain a minute, threshold, current, fraction, delay timer. Set up in `0x141e688a0`, kept by the stat listener
  `0x141e68e90`, and **decayed by the client** each frame (`0x141e50ec0`). The current values come in through the Actor
  state reader `0x142156c70` (per entry a u8 of flags: bit 0 i32 current, bit 1 f32 fraction, bit 2 f32 timer), which
  is the Actor component's state on creation, **not an update message**: no handler writing `+0x4e8` was found. So the
  stun bar's value has no known update message. (Wave 92: the bar fills from the four build-up bytes at the end of
  each `0x1cd`.)
- **Stat keys:** `is_light_stunned` `0x4683`, `is_heavy_stunned` `0x4684`, `is_electrocuted` `0x4685`, `is_dazed`
  `0x4bdf`, `poise_threshold` `0x43df`, `base_heavy_stun_duration_ms` `0x432a`, `cannot_be_heavy_stunned` `0x48b6`.
- **Game data** (`Monster.ot`): `base_heavy_stun_duration_ms = 2000`, `stun_base_duration_override_ms = 500`,
  `poise_decay_delay_ms = 8000`, `poise_decay_%_per_second = 5`, physical and melee stun multipliers 100 and 33.
  poe2db's Stun page: 100 % light stun chance at a hit of the full threshold, linear, none under 15 %; the player's
  physical and melee damage 50 % more each; primed for stun at 40/50/60/70 % build-up for normal/magic/rare/unique.
- **The Life handler.** `0x141d9c120` reads the pools in order life, mana, energy shield, rage, ward, divinity (mana
  `+0x200`, ward `+0x2e0`). The code's `InstanceCombatPoe2.ManaPool` is 1, which agrees; wave 32's note "the mana pool
  4" is that older reading (4 is ward on this build). The live check of the mana updates is still open.

**Built.**
- `StunPoe2`: light stun chance, stun damage, the primed share, a `Poise` per target with decay, light and heavy
  outcomes; `ActorAnimation` (`0x1fc`). Ours: the threshold is maximum life; the player uses the monsters' durations
  and decay; a hit with at least +100 % stun multiplier on a primed target heavy-stuns (crushing blow); bosses and
  unique monsters are not light-stunned; the light stun has its own `Random` so the damage rolls do not move.
- Monsters hit by the player or its minions (always on): a stun drops the swing, stops the walk and holds the decisions
  until it ends (light 0.5 s, heavy 2 s). A monster's stun messages and walk stop now follow its `0x1cf`.
- **Switch:** `Game_POE2_STUN=1` (off by default) sends a monster's stun as `0x1fc` (TakeHit 0.5 s / HeavyStun 2 s), a
  heavy one with `is_heavy_stunned` 1 and 0 at its end, and lets monster hits stun the player (physical, melee unless a
  projectile, against maximum life).
- **The player's stun is the client's own** (`InstanceSessionPoe2.Stun.cs`; `HitOnPlayer` / `CarryPlayerStun`, called
  where a monster's, boss's or kit area's `0x1cd` on the player is built, the damage dealt first): a light stun goes out
  as the hit's flag `0x400` and 500 ms (`StunPoe2.WithLightStun`), so the client plays its directional flinch; no `0x1fc`
  on the player. The player is heavy-stunnable only as the client allows (`StunPoe2.PlayerHeavyStunnable(now)`: the
  stats, and the action window of `StunPoe2.WindowOf`, followed from each player `0x1c8` in `NotePlayerActions`
  (`NoteHeavyStunWindow`): open from the action's start plus Shield Charge's 0.416 s, closed at Parry's 0.3 s, the
  action's end (`_attackFreeAt`, so a move's cancel too), the next action, or a stun; no mount;
  `PlayerHeavyStunnableOverride` for tests). During an action with the no-decay flag the player's poise does not decay,
  nor for the stat's delay after it (`Poise.NoDecayUntil`). Then it builds up and a full bar sends the player's
  `base_heavy_stun_duration_ms` 3000 (`0x1d3`, all three lists) before the hit with byte `0xff` (`StunPoe2.WithHeavyStun`),
  held 3 s with `is_heavy_stunned`. Otherwise it builds nothing, as the client's bar. The player's light stun threshold
  grows 50 % per stun in the past 4 s; its decay is Character.ot's (2 s, 50 %/s). Both stuns, as the client's
  InterruptActionsForDuration, end the attack in progress and the walk and drop skill uses until they end; a held
  skill's hold goes on after. Tests: `StunPoe2Tests` (15), `HeavyStunWindowPoe2Tests` (8), one in `RangedMonstersPoe2Tests`; the two held-skill stun tests
  now set the override and expect 3 s.

**To check live** (`Game_POE2_STUN=1`, `Game_POE2_TRACE=1`).
1. A big Heavy Strike or Boneshatter on a Clearfell monster plays its heavy stun animation for 2 s; a medium hit plays
   TakeHit sometimes. If `0x1fc` disconnects, the u16 is wrong (try PoE1's u8 + bool).
2. The monster's stun bar shows "stunned" only (its fill stays empty: Actor `+0x4e8` is not sent).
3. Several zombies on a low-level character (`Game_POE2_STUN=1`): each light stun is a `0x1cd` with flag `0x400` in
   the trace, and the character flinches (TakeHitForward … Right) for 0.5 s; Client.txt gains no "InterruptActionsForDuration
   … doesn't have the animation" line for IntFour; no heavy stun. With `scripts/re/frida/poe2-trace-stun.js`: per
   light stun a "react" (flags & 0x400, ms 500) and an "interrupt" (row 146–149, mode 3, ran true); every "bar" on the
   player has immune 1, and "window" shows which actions lift it (`+0x2a1` bit `0x40`).
   The windows: use Raise Shield, Parry, Shield Charge, Resonating Shield (and Runic Reprieve, Kinetic Bash) near a
   zombie pack with the script running. Each use gives a "window" on with that skill's id; compare its time and the
   "off" with the gateway's `0x1c8` of that skill: on at once (Shield Charge about 0.416 s later), off at Parry's
   `end_parry` (0.3 s), a bash's contact, or the action's end. If the times scale with attack speed, `WindowOf`'s
   seconds need the action's speed. A heavy-stunning hit during a window: the "bar" has immune 0 and the HeavyStun
   animation plays for 3 s; outside one, immune 1.
4. A stun while the player dodge-rolls or channels: if the client drops it (no "interrupt", the action goes on), the
   server's 0.5 s hold is wrong for that action; the action's `+0x260` / `+0x270` / `+0x2f0` would then need modelling.
5. Frida on `0x142156c70` and `0x141e601a0` against a real server's stun, to find what sets `+0x4e8`.

**Not done.** The stun bar's fill; freeze and electrocute bars (both wave 92); daze, pin, knockback. Monsters still get `0x1fc`, which fails for a variety without the row (two FungusZombies);
their stuns could ride on the player's `0x1cd` the same way (the heavy byte in place, as `TrackHit`; the light stun
needs the hit rebuilt at the attack sites). The windows' event times are not scaled by the action's speed, and a
ShieldBlock / RuneWard contact (the shield bash) is not seen, so the server's window can run past the client's to the
action's end. Mounts are not served. The sprint's buffs (`sprint_heavy_stunnable`, `minimum_sprint_period`) are not
sent, so a sprinting player stays immune on both sides (the sprint code's to add, with the 100 / 200 ms of Character.ot).
Blocked hits during the shield actions are not modelled (they hit).

## Wave 92 — the stun bar's build-up, freeze and electrocute, and the ailments the player suffers (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. Code: `HitBuildupPoe2` (the byte codec, `Add` on
an action hit's last four bytes), `Poe2AilmentConstants`, `Poe2HitTypes` (World; the loader of
`data/poe2/monster-hit-types.json`), `InstanceSessionPoe2.StunBar.cs`, `InstanceSessionPoe2.PlayerAilments.cs`, the
flask bar as a move target in `.Flasks.cs`; `scripts/re/poe2/monster_hit_types.py` (new; needs dat.py's cache and
`monster-varieties.json`). Tests: `HitBuildupPoe2Tests` (17).

**Decoded.**
- *No message writes Actor `+0x4e8`.* The Actor update (`0x2f9` → vtable `+0xb0` = `0x142158e70` → `0x142158e80`;
  ClientActor vtable `0x14351fde0`) reads u8 flags with parts 8 skill list, 0x10 `+0xb90`, 2 u8 → `+0x1c8`, 0x20 u16 →
  `+0x460`, 1 `+0x2a1` bit 3, 4 `+0x8fa`: no poise. The only writers of `+0x4e8` / `+0x504` / `+0x520` / `+0x53c` (a
  disp32 scan of `.text`) are the creation reader `0x142156c70`, the decay `0x141e50ec0`, the constructor and reset,
  and four lambdas, `0x141e58090` (heavy stun), `0x141e58480` (freeze), `0x141e587d0` (electrocute), `0x141e58c30`
  (pin), called only from `0x141e575c0`, which the Actor's ProcessDamagePackageInternal (vtable `+0x318` =
  `0x141e58fa0`) calls for S→C `0x1cd`.
- **The four bytes at the end of `0x1cd`** (reader `0x1419a3de0`, hit `+0x89..+0x8c`, read unless a miss) are the
  build-ups, in the order heavy stun, freeze, electrocute, pin (the lambdas' stats confirm it: `0x4b7b` / `0x519b`
  freeze, `0x47ed` electrocute, `0x47ee` pin). The code had called them "four ailment bytes" and sent `U32(0)`.
- *The byte is a small float* (`0x141e47240`): e = byte >> 5, m = byte & 31; e ≥ 1 gives (1 + m/32) × 2^(e−7), e = 0
  gives m × 2^−11; 0 is nothing, `0xff` is "full" (`0x14019fc40`); the largest finite value, `0xfe`, is 1.9375.
- *The scale* (`0x141e57f50`): gain = value × DamageScale × `intermediary_poise_threshold` (`0x48bb`) / max(0.01, the
  threshold's flat and % modifiers and the Actor's `+0x4c0` entries), rounded, added, clamped to the threshold
  (`+0x4e4`). DamageScale is from GameConstants.datc64 (filled by name in `0x14265e150`): HeavyStunDamageScale 0.58
  (player 0.65), FreezeDamageScale 2.1 (2.0), ElectrocuteDamageScale 1.7, PinDamageScale 4.2; FreezeDuration 4 s
  (player 2), ElectrocuteDuration 5 s (2), PinDuration 3 s. So the byte is the hit's damage for that bar as a share of
  the target's base threshold; the client applies the modifiers and the decay itself.
- *A full heavy-stun bar on the client* (`0x141e5837e`) resets the bar, pushes a temporary threshold bonus to
  `+0x4c0`, and sets the hit's `+0x50` to `base_heavy_stun_duration_ms`: the client plays the heavy stun by itself.
- *The client's monster threshold* (`0x1423c65e0`): DefaultMonsterStats.PoiseThreshold (row `+0x34`) at the level ×
  (1 + `monster_base_relative_poise_threshold_+%_final`) + `base_poise_threshold` (40 at level 2, where the life is 20).
  MonsterVarieties' new PoiseThreshold column (100 for most) is read as that percentage (ours).
- **Primed for stun on the client** (`0x141e5829c`, `0x141e57b40`): build-up ≥ 10 % normal, 30 % magic, 40 % rare,
  50 % unique (ObjectMagicProperties `+0x144`). Wave 82's code uses poe2db's 40/50/60/70; left unchanged, for a live look.
- *GameConstants for the ailments* (monsters and player): ShockChanceMultiplier 25, IgniteChanceMultiplier 20,
  MiscAilmentChanceMultiplier 25, BaseShockMagnitude 20, ChillEffectMultiplier 100, ChillMaxEffect 50; bleeding 900,
  ignite and poison 1200 % a minute; durations bleed 5 s, chill 8 (player 2), shock 8 (player 4), poison 2, ignite 4;
  PlayerAilmentThresholdLifeFactor 0.5.
- *The monsters' hit types* (`monster_hit_types.py`): a melee's `active_skill_base_physical_damage_%_to_convert_to_*`
  (MeleeAtAnimationSpeedFire 40 % fire), a spell projectile's `spell_*_base_*_damage`, and the ailment stats of the
  effect and the variety's mods; 204 varieties, 61 typed hits (GraveSkeletonCasterFire, RustedSoldierBow 70 %
  lightning, the Burned lumberjacks, UrchinHagBoss cold, the Quill Crab poison variants).
- *The flask bar* is Inventories row 11 "Flask1", 5 × 2: flasks at x 0 and 1, charms from x 2; it was not a move
  target, so a charm could not be put there.

**Built.**
- **`Game_POE2_STUN_BAR=1`** (off by default): the player's, its skills' and minions' action hits on a monster carry
  the build-up bytes (`TrackHit` at the 4 call sites). The heavy stun share is byte 0; with the bar on, the server's
  threshold is the client's (DMS PoiseThreshold × variety %, else the maximum life) × wave 98's
  `MonsterStunThresholdFactor`, and its own build-up is the stun damage × 0.58. Spell cold damage builds freeze
  (byte 1, the server bar × 2.1, frozen 4 s, replacing wave 62's freeze while on); spell lightning of a skill with
  `base_lightning_damage_can_electrocute` or `active_skill_electrocutes_as_though_dealt_damage_+%_final` builds
  electrocute (byte 2, × 1.7, 5 s: held as by a heavy stun, `is_electrocuted` `0x4685`, ElectrocuteForward row 262 via
  `0x1fc` with `Game_POE2_STUN=1`). Both bars decay as the client's (8 s, then 5 %/s).
- **`Game_POE2_PLAYER_AILMENTS=1`** (off by default): monster and boss hits on the player (`DamagePlayer` takes the
  attacker) are split by the variety's types; a shock raises the hit; the ailments go against 0.5 × maximum life: chill
  (100 × share, 5–50 %, 2 s, `chilled` and the slow), freeze (cold × 2.0, 2 s held, skill uses dropped, `frozen`),
  shock (share × 25 % × the stats; 20 % more taken, 4 s), ignite (share × 20 %; 20 %/s of the fire, 4 s), poison
  (20 %/s of physical + chaos, 2 s, stacking), bleed (15 %/s of physical, 5 s); damage over time through
  `GroundDamagePlayer` every 0.25 s; own `AilmentRandom`; cleared on resurrect.
- *The flask bar* takes moves (`FlaskBarOf`, `FlaskBarAccepts`: a life flask at x 0, a mana flask at x 1, charms in the
  open cells, `local_charm_slots` / `num_charm_slots` of the worn items, a worn belt one at least, ours; row 0 only).

**Merged with wave 95** (`d279770`): wave 95's charm system is the only one. This wave's `InstanceSessionPoe2.Charms.cs`
and its kill line are gone; charms fire only with **`Game_POE2_CHARMS=1`**, not with the ailments alone. The ailments
call wave 95's hooks: `OnPlayerAilment` (freeze, shock, ignite, poison, bleed), `OnPlayerDamageTaken` (a typed hit's
fire, cold, lightning, chaos), `PlayerAilmentImmune` first (and in `StunPlayer`); `CleansePlayerAilment` is
implemented in `PlayerAilments.cs`. The Stone Charm on a stun is wave 95's stun watch only. The resistance charms are
folded into wave 95 (`CharmResistance` in `FlaskRules.cs`; the buff now carries its UtilityFlaskBuffs value).

**To check live.** 1. `Game_POE2_STUN_BAR=1`, Heavy Strike / Boneshatter on a Clearfell monster: the bar fills by the
hit's share, decays after 8 s, the heavy stun plays at full (if it plays twice, ours and the client's, turn
`Game_POE2_STUN` off; a disconnect on `0x1cd` means the bytes are wrong). 2. Ice Nova / Frostbolt: the freeze part;
Spark with an electrocuting support: the electrocute part. 3. Whether the client's 10/30/40/50 % is "primed for stun".
4. `Game_POE2_PLAYER_AILMENTS=1` against Grave Skeleton casters, Rusted Soldier archers and Burned lumberjacks: the
ailment buffs on the HUD, the client's own chill slow (the walk estimate does not slow), a frozen character.
5. A charm put into the flask bar with a belt worn: the client accepts the move.

**Not done.** Attacks build no freeze or electrocute (attack damage is not split by type); pin (byte 3) is never sent;
bosses use their variety's types, not each move's; the player's hits taken carry no build-up bytes (its poise bar is not
fed); `poise_threshold_+%_final_from_rarity` is not in the client-side byte (the client applies it); the chill does not
slow the walk estimate.

## Wave 104 — the player's offence and defence to PoE2's rules (2026-11-30)

Static work and unit tests on Steam build 26744644; nothing tried live. Every rule change is behind
**`Game_POE2_COMBAT_RULES=1`** (off by default); two small data fixes are always on: the energy shield recharge starts
4 s after the last damage (was 2 s), and leech counts at most 40000 damage. Code: `Poe2CombatRules` (Core/World: the
constants and pure formulas), `InstanceSessionPoe2.CombatRules.cs` (the switch; its own RNG `CombatRandom`, seed 104, so
the damage rolls do not move; the per-Id stat sum of passives, quest rewards and worn items' global stats, cached for
0.25 s and dropped on a tree or equipment change; `PlayerArmour`, `PlayerEvasion`, `PlayerResistance`,
`PlayerBlockChance`, `PlayerAccuracy`, `PlayerAttackCriticalChance` / `Bonus`, `PlayerPenetration`, `AvoidHit`,
`MitigatePart`, `PlayerAttackRoll`, `RulesTakenMore`, `LifeRegenTick`, `LeechTick`), with hooks in `DamagePlayer`,
`PlayerHitTaken`, the ailment DoTs on the player, `HitMonster` and `Land`, `MonsterTakenMore`, the spell ailments, the
supports' leech, `EnergyShieldTick`, `ManaTick` and `Tick`. Tests: `CombatRulesPoe2Tests` (26 cases).

**Sources.** `Metadata/Characters/Character.ot` (energy_shield_recharge_rate_per_minute_% 750,
character_inherent_mana_regeneration_rate_per_minute_% 240, base_maximum_all_resistances_% 75,
maximum_physical_damage_reduction_% 90, the 50 % block cap, base_evasion_rating 7, accuracy_rating_per_level 6,
unarmed_base_critical_strike_chance 500, base_critical_hit_damage_bonus 100,
accuracy_rating_+%_final_at_max_distance_scaled −90, can_evade_spells 1); `Metadata/Monsters/Monster.ot` (physical
reduction cap 75, resistances cap 75, crit bonus 30); GameConstants (BaseShieldRegenCooldownTimeMs 4000,
DefaultMaxEvadeChancePercent 95, BasePercentDamageDeflected 40, EffectiveMaxDamageForLeech 40000,
ShockChanceMultiplier 25, IgniteChanceMultiplier 20, ChillEffectMultiplier 100, ChillMaxEffect 50, the DoT rates and
durations, the chill and shock durations); ResistancePenaltyPerAreaLevel (0 to level 15, then −10, −20, −30, −40, −50,
−60 from 16, 33, 45, 54, 60, 65; HideoutResistPenalties has the same steps per act); ClientStrings
`DexterityDescription` "1 Dexterity = +8 Accuracy"; Path of Building PoE2 for the formulas. Tables dumped with
`dat.py` (`dat.CACHE` set to the main checkout's `Tools/re/out/poe2`), the `.ot` files with `dat.fetch`.

**Built (gated).**
- Player attacks: critical strikes (the weapon's chance, 5 % unarmed, × (1 + increased) × more, at most 100 %; +100 %
  damage); the hit chance 1.25 · acc / (acc + 0.3 · eva), 5–100 %, with entropy, accuracy = 6 a level + 8 a dexterity +
  flat, × increased, −90 % at 90 units (a miss sends no `0x1cd`; spell bolts skip the roll); monster armour A / (A + 10
  · D), at most 75 %; a curse lowers the resistance (`1 − (res − 23)`) instead of multiplying; penetration lowers a
  positive resistance to 0 at most (`base_reduce_enemy_*_resistance_%`).
- An attack gem's hit by type (COMBAT-01, `MitigateAttack`): after the crit and the conditional more the hit is split by
  its conversion, armour takes its share of the physical part only and each other part meets its own resistance, once.
  Leech and the attack's ailments come from the parts left, and the ailments' ticks are not resisted again.
- Spell ailments on monsters: shock chance × 25 % and ignite × 20 % of the hit's share (about 4× and 5× fewer), chill
  100 × share, at most 50 %; ignite, bleed and poison from the hit before mitigation, resisted as damage over time.
- The player's defences: evasion (the same formula, entropy, spells evadable), block (the shield's Block × (1 +
  block_chance_+%), at most 50 + additional_maximum_block_%), armour against hits (at most 90 %), resistances from the
  stats and an active charm with the area penalty on fire, cold and lightning, capped at 75 + the max stats, floor −200.
- Recovery: life regeneration (0 base; the percent, flat and increased stats), mana regeneration × (1 +
  mana_regeneration_rate_+%), the ES recharge's rate and delay stats, leech over time (2 % of the pool a second).
- Harder overall later on (the act penalties, monster armour, misses against high-evasion monsters, fewer spell
  ailments, leech over time); easier against monster hits. Early game is nearly unchanged (a level 1 monster's accuracy
  32 against the base evasion 7, and the player's against monster evasion 24, both hit 100 %).

**Not done.** The passives' and items' added, increased and more damage on attacks (wave 101's
`Game_POE2_PASSIVE_DAMAGE` covers the passives' increased damage), conversion and gain as per type for spells (the
hit is one number) and for a warcry's gained fire (a multiplier), spell crits, monster crits (+30 %), deflection (no
deflection rating summed), armour against elemental damage (`armour_%_applies_to_*`), the monster ailment threshold from DefaultMonsterStats instead of maximum life, the ailment
durations on monsters (the data says chill and shock 8 s against non-players, the server keeps 2 s and 4 s, the wiki
says 4), accuracy, evasion and armour multipliers per variety, and the 50 % monster damage scale
(`Game_POE2_MONSTER_DAMAGE`; consider 100 once the rules are live).

**To check live.** A missed attack: whether the client wants a miss flag in `0x1cd` or nothing (what is sent), and an
evade text on an evaded monster hit. Whether the character panel's resistances include the area penalty (no resist stat
is sent). ES recharging 4 s after damage on the HUD. The monster ailment durations. Dexterity's +8 accuracy against the
panel.

## Wave 83 — skill cooldowns, stored uses and charges (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. Code: `SkillCooldownsPoe2.cs`,
`InstanceSessionPoe2.Cooldowns.cs`, `SkillChargesPoe2.cs`, `InstanceSessionPoe2.Charges.cs`, small edits in
`SkillsPoe2.cs` (`GrantedSkillPoe2.CooldownMs`), `InstanceGemsPoe2.Skill` and `InstanceSessionPoe2.SkillEngine.cs`.
Tests: `SkillCooldownsPoe2Tests` (16).

**Decoded** (`fn.py`, `callers.py`, `bytepat.py`).
- *The skill record's three u32s.* The record reader `0x1421991a0` reads `u32, u32, u32, u8` after the supports into a
  16-byte block and passes it to the skill constructor `0x141e92eb0`, which copies it to skill `+0xe0`. The third u32
  is skill **`+0xe8`** (PoE1's `+0xc8`).
- *Base cooldown getter `0x141e94d90`:* 4000 with `skill_cooldown_is_4_seconds` (`0x234c`), else
  `skill_cooldown_time_override_ms` (`0x26ba`), else **skill `+0xe8`**. The client takes the cooldown from the
  record, not from GEPL.
- *The cooldown record* (constructor `0x141e9bf30`, 0x48 bytes, in the manager at `+0x160`): the uses, the base ms (the
  getter + `virtual_cooldown_modifier_ms` `0x171e`, not below 100 with `0x520f`), the GEPL row, the skill id, the
  group (`0x26bb`, else skill `+0xf0`).
- *The lookup* `0x141e98f40` / `0x141e99040` returns no record unless the skill's stats have
  **`virtual_total_cooldown_count`** (`0x437e`) above 0. It is used by the skill bar UI and the use gates.
- *Consuming a use* (`0x141e98600`, called by about 16 action classes on an action's start) refuses when the entries
  reach the uses, so the client refuses the use itself and greys the icon. The recovery % is
  `virtual_cooldown_speed_+%` (`0xc9a`). `0x141e9c070` pushes the entry as in PoE1.
- *S→C:* no message starts a cooldown; the client starts it when it plays the action. The Actor update reader
  `0x142158e80` has no cooldown flag; the create list's trailing cooldown list (wave 21) is read on create only and is
  still sent empty.
- *Stat keys:* `base_cooldown_speed_+%` `0xc99`, `virtual_cooldown_speed_+%` `0xc9a`, `virtual_cooldown_modifier_ms`
  `0x171e`, `base_cooldown_modifier_ms` `0x171f`, `skill_cooldown_is_4_seconds` `0x234c`,
  `skill_cooldown_time_override_ms` `0x26ba`, `base_added_cooldown_count` `0x2431`, `base_cooldown_speed_+%_final`
  `0x437c`, `base_cooldown_count` `0x437d`, `virtual_total_cooldown_count` `0x437e`,
  `support_hourglass_display_cooldown_time_ms` `0x4935`.

**Built.**
- *The record.* A gem skill with a cooldown carries its base ms in the record's third u32; its stats get
  `base_cooldown_count` and `virtual_total_cooldown_count` (the uses) and `virtual_cooldown_speed_+%` (the supports'
  recovery) when not 0. **Switch:** on by default; `Game_POE2_COOLDOWN_BAR=0` turns it off.
- *A cast's cooldown* (`SkillCooldownPoe2.Of`): GEPL Cooldown and StoredUses, the 4-second and override stats,
  Hourglass's cooldown for a skill without one, `base_cooldown_modifier_ms`, `base_added_cooldown_count`, and the
  supports' and the player's recovery.
- *The server's records* (`SkillCooldownsPoe2`): a spent use is an entry with its own rate; only the oldest recovers
  (uses come back one at a time); a use is ready while the entries are fewer than the uses or the next is back within
  50 ms (ours); nothing recovers during a pause; a use with none left is refused with nothing sent and nothing paid. It
  replaces the skill engine's old cooldown list.
- *Charges* (`SkillChargesPoe2`): endurance, frenzy and power, up to 3 each, all ending 15 s after the last gain (both
  numbers ours, from the wiki), shown as the BuffDefinitions `endurance_charge` (31), `frenzy_charge` (30) and
  `power_charge` (32) with the count in the stacks. A skill consumes them by its stat names (our reading): Falling
  Thunder, Flicker Strike, Rain of Arrows, Barrage, Spiral Volley, Pinnacle of Power, Ancestral Cry. `GainCharges` is the
  entry point; **no source of charges is wired yet** (wave 95 wires them).

**To check live.**
1. Frost Bomb or Flameblast: the icon greys and sweeps; a press during the cooldown sends nothing or gets no echo.
2. Frost Wall or Blink (3 uses): the uses counter, and whether the client recovers them one at a time.
3. A support with cooldown recovery: the tooltip and the sweep's speed.
4. A passive with cooldown recovery: the record sends the supports' % only; if the client does not add the player's
   `base_cooldown_speed_+%` itself, the server allows uses earlier than the client.
5. Hourglass on a skill without a cooldown.
6. Charges, with a Gateway hook calling `GainCharges`: the count shows.

## Wave 95 — flasks, charms and charge generation (2026-11-30)

Static work and unit tests on Steam build 26744644; not tried live. Code: `Poe2FlaskRules.cs` (kill charges, a use with
its mods, charm triggers and immunities, `PlayerAilmentPoe2`), `InstanceSessionPoe2.FlaskRules.cs` (a use with mods,
kill and per-minute charges, the end of a recovery at full, the charms, the hooks `OnPlayerAilment`,
`OnPlayerDamageTaken`, `PlayerAilmentImmune` and `partial void CleansePlayerAilment`),
`InstanceSessionPoe2.ChargeSources.cs` (stat bags, charge gains with the data's limits, kill / heavy-stun / stun /
armour-break sources, the death watch); small edits in `SkillChargesPoe2.cs`, `.Charges.cs`, `.Flasks.cs` (the old one
charge per kill is gone), `InstanceSessionPoe2.cs` (`KillRewards`), the hit sites that note the skill, `.Stun.cs`.
Tests: `FlaskRulesPoe2Tests` (23), the kill test of `InstanceFlasksPoe2Tests` by rarity.

**Decoded** (game data).
- `Character.ot`: `max_endurance_charges`, `max_frenzy_charges`, `max_power_charges` = 3, no charge duration;
  `character_inherent_mana_regeneration_rate_per_minute_%` 240 (the server's 4 %/s). `Monster.ot`:
  `monster_base_flask_charges_percent_of_monster_power` 50; the rarity mods add 50 (MonsterMagic6), 150 (MonsterRare6,
  MonsterUnique6). A kill gives every flask (50 + rarity %) of the monster's Power, as poe2db's "Flasks" says.
- *Monster Power* (poe2db): normal 1, magic 2, rare 5 × a per-variety base (0.5 to 3, in no table we read: 1 here), a
  unique 20. Flask charges per kill: 0.5, 2, 10, 40; charms get half the Power: 0.5, 1, 2.5, 10.
- *Flask and charm bases* (Flasks + ComponentCharges): amounts, recovery time, max and per-use charges; a charm's
  `recoveryTenths` is its duration. *Charm triggers* are the implicits: `local_flask_use_on_affected_by_freeze` (Thawing),
  `…_bleed`, `…_poison`, `…_ignite`, `…_shock`, `local_flask_use_on_stunned` (Stone), `…_slow` (Silver),
  `local_flask_use_on_{fire,cold,lightning,chaos}_damage_taken` (Ruby, Sapphire, Topaz, Amethyst),
  `local_flask_use_on_killing_rare_or_unique_enemy` (Golden), `local_charm_trigger_when_cursed` (Cleansing); the effects
  are BuffDefinitions `utility_charm_*` (rows 56–70).
- *The flask mod pool* (domain 2) and the global flask and charm stats (charges gained, used, kept, per minute;
  recovery amount and rate; instant at low life; charm duration …) are read; minion-heal and guard prefixes have no
  effect yet.
- *Charge sources:* Killing Palm (power, 1 / 2 / 3 by rarity), Cull the Weak (frenzy), Enduring Impact I/II (endurance on
  heavy stun), Wing Blast (power on stun), Break Endurance and Armour Break II/III (endurance on armour break), the
  passives' and buffs' on-kill and "one more" chances, the supports' `skill_cannot_generate_X_charges`, the unique
  charms' `charm_grants_{power,frenzy}_charge_when_used`. Warcries consume endurance charges in PoE2, they grant none.
  The duration is 15 s (the wiki, 0.2.0) × the duration stats.
- `flask_effect_life` (BuffDefinitions 5) and `flask_effect_mana` (12) are invisible buffs with one value, the recovery
  per minute.

**Built.**
- *Kills:* every flask and charm in the flask bar gains its kill charges × its "gained" modifiers; fractions are kept per
  flask bar cell; a flask's chance of one more rolls on `ChargeRandom`. A minion's or a burn's kill counts for the
  flasks, not for a skill's charges. Generation per minute, added once a second.
- *A use* (`Poe2FlaskRules.UseOf`): charges per use and max with the modifiers, the chance to keep them, the instant
  share at once and the rest over the time, the "costs" prefixes, low life / mana at 35 %. A life recovery ends at full
  life and a mana one at full mana, unless a stat keeps it. `0x8c` on a charm's slot does nothing.
- *Charms* (behind **`Game_POE2_CHARMS=1`**, off by default; kill charges for charms work without it): a trigger uses
  every charm whose implicit names it, if it has the charges and its effect is not on; a use spends the charges (`0xde`),
  applies its buffs for the duration, records the immunities, calls `CleansePlayerAilment`, runs its on-use mods. The
  triggers: `OnPlayerAilment` and `OnPlayerDamageTaken` (from wave 92's ailments), a new player stun (watched each
  tick), a rare or unique kill. Death ends the charms' effects.
- *Charges:* the maximum is Character.ot's 3 plus the stats, the duration 15 s × the increases; the killing or stunning
  skill is the last player skill that hit the monster (K2 attacks: the last one started); heavy stuns and stuns are
  caught by watching the monsters' poise; `OnMonsterArmourBroken` waits for armour break. Death takes every charge (no
  `0x1ec`: CancelOnDeath is assumed).
- **`Game_POE2_FLASK_BUFF=1`** (off by default): a life or mana flask use also sends `flask_effect_life` /
  `flask_effect_mana` with the recovery per minute.

**To check live.** 1. Kills with a used flask: a charge every second normal kill, 2 for a magic one, 10 for a rare.
2. Dense / Seething / Simmering flasks: the time and the instant part. 3. A life flask near full life: the client's
flask animation against the server's recovery that ends at full. 4. `Game_POE2_FLASK_BUFF=1`: does the bar show the
effect, and does the client then predict recovery too? 5. `Game_POE2_CHARMS=1`, a Golden Charm on a rare kill (the
`0xde`, the buff and its icon); a Stone Charm with `Game_POE2_STUN=1`. 6. Charges with Killing Palm, Cull the Weak or
Enduring Impact: the orbs, the 15 s, and whether the client drops them on death.

**Not done.** Monster Power per variety (1 here; poe2db: 0.5 to 3); `Poe2SkillKinds.Power` (warcries, wave 64) gives a
unique 10 where the data says 20, left alone. Guard, minion flask heal, the Golden Charm's rarity on drops, charm
resistances on the player's defences, parry, block, perfect timing, combo and crit charges. Whether PoE2 refreshes an
active flask effect instead of stacking recoveries.

## Wave 84 — held, channelled and repeating skills (2026-11-30)

Static RE of this build's input path and of the live traces (`gateway-held*.log`, `gateway-equip.log`,
`gateway-bigmerge.log`, `gateway-release.log`, 2026-11-29), and unit tests; not tried live. Code: `InstanceHeldPoe2.cs`
(the messages), `InstanceSessionPoe2.HeldSkills.cs` (the hold), hooks in `InstanceSessionPoe2.cs` (`HandleHeld` before
the uses, the `0x1a8` branch now `ReAimHeld`, `HeldTick`). Tests: `HeldSkillsPoe2Tests` (12). It replaces "Held attacks
(open)" in "A later client".

**What the client sends while a button is held** (the builders sit together; wave 21's addresses are an older
client's):

| Id | Builder | Layout | When |
|---|---|---|---|
| `0x1a5` | `0x14211ef20` | u8 route, u32 skill, u16 flags, u8 sequence `0xff`, u8 options, [u32 object], i32 x, i32 y | a press, and each re-send while held |
| `0x1a6` | `0x1401863a0` (inline) | u8 route, i32 x, i32 y (absolute), u32 skill | instead of `0x1a5` when the input action's `+0x211` bit 0 is set; never seen live |
| `0x1a7` | `0x14211f130` | u8 route, u32 object, u32 skill | the same with an object; never seen live |
| `0x1a8` | `0x14211f1b0` | u8 route, i32 x, i32 y (relative), u32 skill | re-aim of the action in progress, about 70 ms apart while the cursor moves |
| `0x1a9` | `0x14211f1b0` | as `0x1a8`, the cell absolute | the re-aim outside lockstep for a skill the Actor allows (`0x141e69620`) |
| `0x1aa` | `0x14211f1b0` | u8 route, u32 object, u32 skill | the re-aim with the cursor on an object (live: `01AA 00 0000100C 00000112`, 22 in the logs) |
| `0x1ac` | `0x14211f360` | u8 route | the mouse button let go (also right after a plain click) |
| `0x1ad` | `0x14211f3e0` | u8 route, u32 skill, u8 | a skill's key let go (live: Move `0x20002909` only) |

- **A held continuation is `0x1a5` with options bit 4 and no press flag.** Of about 1,700 uses in the logs, every one
  with flags `0x0400` lacks options bit 4, and the ~415 without `0x0400` all have it: `0x1B` when the cursor comes onto
  a monster, `0x13` at the ground when it leaves it, `0x10` when the held target died (gateway-equip.log 15:53:27.271:
  `01A5 00 00000105 0000 FF 1B 00001046 …`, with no `0x1ac` in between). Bit 0 skips the builder's stop of the player's
  movement; bit 1 is not traced.
- **Re-aims are not proof of a hold:** `0x1a8`/`0x1aa` go on after `0x1ac` while the action plays
  (gateway-bigmerge.log 16:50:36.860). The hold is from the press to `0x1ac`.
- **Replies:** none new. The client starts each action from the server's `0x1c8` and repeats nothing by itself; `0x1ca`
  did not make it repeat. The server keeps starting each next action of the hold.

**Built.**
- A held continuation of the held skill becomes the hold's target (a live monster) or aim (the ground) for its next
  action; the action in progress plays on and nothing is sent. Before, it was answered as a new use: the swing or cast
  in progress was cut (gateway-equip.log 27.271, 213 ms into a Chaos Bolt) and a channel restarted (Flameblast lost its
  stages). **Switch:** on by default; `Game_POE2_HELD_QUEUE=0` turns it off.
- `0x1aa`/`0x1a7` onto a live monster make it the hold's target; `0x1a9`/`0x1a6` are made relative and handled as
  `0x1a8`. Wave 87 also frames `0x1aa` and `0x1a9`; after the merge this handler answers them, and wave 87's handler
  runs after it for the other messages.
- `0x1ad` with the held skill's id ends the hold as `0x1ac` does (a channel gets its `Release`).
- *The rate.* A held repeat starts at the end of the last action when that was within the last frame (`HeldCatchUp`,
  33 ms): 606 ms punches now start every 0.606 s (before every 0.627 s), and a 0.75 s Chaos Bolt no longer loses up to
  4 %.
- Unchanged: a held attack goes on at its monster while it lives, then at the ground; a held spell goes on while
  walking, a melee hold ends on a move; each repeat pays its mana; Incinerate is one steered action, Flameblast a stage
  per repeat (wave 62); a held crossbow ammo skill loads, fires and loads again (wave 63).

**To check live** (`Game_POE2_TRACE=1`): hold Chaos Bolt on the ground and sweep the cursor over a monster (no cut
cast, the next bolt at it, mana once a cast; 13 `0x1c8` in a 10 s hold); hold Punch on a Rotting Guard until it dies
(the swings go on at the ground, then onto the next monster); Flameblast held while moving the cursor keeps its stages;
a key-bound skill held then let go (`0x1ac` or `0x1ad`); whether `0x1a9` appears with the patched client.

**Not done.** Ending a lockstep channel on release (the `0x1ca` layout is not decoded); combo and stage skills other
than Flameblast (Whirling Slash, Tempest Bell); the client's own crossbow ammo state; options bits 0–1 and the input
action's `+0x211` bit 0.

### Cyclone's least channel time and its mana on 1.0, and the copy's channel (2026-12-23)

Read from the client's data and code on Steam build 27491293; nothing here was compared with a live session.

| Value (`GrantedEffectStatSets` `CyclonePlayer`, `GrantedEffectsPerLevel`) | | What the client makes of it |
|---|---|---|
| `channel_start_lock_cancelling_of_attack_time_%`, with `channel_start_lock_cancelling_scales_with_attack_speed` | 230 | `minimum_channel_time_ms` (`0x1427f8fc0`): that share of `main_hand_total_base_attack_duration_ms` (the weapon's time alone, `0x1427110c0`) over 1 + `main_hand_attack_speed_+%` (the gem's own +230% is in it, `0x142710510`). So 2.3 strokes: 557.6 ms with an 800 ms sword, whose stroke is 242.4 ms |
| cost type `ManaPerMinute` (gem level 1: 438, level 19: 2737), with `attack_speed_modifiers_apply_to_over_time_cost` | | `mana_cost_per_minute` (`0x1427d1ac0`): the base times 1 + the increases of attack speed and cost, times the final ones; the gem's own +230% is not among them. The stroke shortens as the rate rises, so a stroke costs the same at any attack speed: 11.06 mana at level 19 with that sword |
| `channel_end_duration_as_%_of_use_time` | 180 | The time of the closing animation (`0x141d79c00`). Not used here |
| `main_channelling_action_sustains_every_%_of_attack_time` | 600 | `main_channelling_action_sustains_every_ms` (`0x1427f95f0`): an interval inside the channel, not its length. Not used here |

A channel action's method returns the least time in seconds (`0x141c149f0`); its callers were not traced.

**Built.** `gems.py` writes `manaPerMinute` beside `mana` (34 skills have one). Each stroke of Cyclone, the player's and the
Reflection's, pays for its own time when it starts; before, Cyclone cost nothing with the game's data, because its cost
type was not exported. The Reflection keeps one channel (one `0x1c8`, one hit and one payment a stroke, one `0x1cc`)
where it started and finished one for every stroke, less than half of the least time. The channel ends with the first
stroke that is over after the least time when no target is in reach or the copy has another attack to use, and at the
end of the stroke in progress when the owner cannot pay or the copy's skills change. Dismissing the copy ends it at once.
The copy skips dormant monsters and bosses away for an intermission when choosing a target and again at contact.
If the only target disappears mid-swing, the copy finishes the minimum channel time without reporting hits on it.

**Ours, not the game's:** taking the mana by the stroke (the data has a rate only); going on for as long as a target is in
reach. **Missing observation:** how long the game's own Reflection holds Cyclone on a target that stays, with Cyclone alone and
with a second sword skill, and whether it moves while it channels. A capture of its `0x1c8` and `0x1cc` with the owner's
mana updates would settle all three.

**Not done.** `gems.json` must be generated again, or Cyclone goes on costing nothing. The other 33 skills with a cost a
minute are still charged only their cost a use. The skill bar shows no cost for Cyclone (the record carries `mana_cost`
only). The player's own Cyclone may still end after one stroke. The copy's strokes hit one monster each.

## Held retarget — a held re-aim onto another monster (2026-11-30)

Static RE of Steam build 26744644 (capstone with `scripts/re/poe2/pe2.py`; no decompiled client), and unit tests; the
first pass was tried live on 2026-11-30, and the second pass (below) follows from those logs. Code:
`InstanceHeldPoe2.ActionTarget`, `HeldRetarget` in `InstanceSessionPoe2.HeldSkills.cs`; the stun fix in
`InstanceSessionPoe2.Stun.cs`, `.PlayerAilments.cs` and `HeldTick`. Tests: seven more in `HeldSkillsPoe2Tests`.

**The bug.** While a skill is held, the cursor moves onto another monster: the client sends `0x1aa` (or `0x1a7`), the
hold takes the monster for its next action, and nothing is sent back. The target highlight stays on the first monster;
with clicks, each `0x1c8` names the target and the highlight follows.

**What the client does on a re-aim.**
- *In lockstep, nothing by itself.* The re-aim builder `0x14211f1b0` sends `0x1a8` / `0x1a9` / `0x1aa`, then calls the
  local Player component's vtable `+0x110` only when the network mode (`[+0x1a0]+0x669`) is not 2 (`0x14211f318`). This
  client runs in mode 2 (lockstep, "A later client"). The press builder `0x14211ef20` skips its own `+0x108` call the
  same way.
- *Outside lockstep, what the official client does itself.* Player component (vtable `0x1433b9330` / `0x1434e8770`; its
  name getter `0x1416dff80` → "Player") `+0x110` = `0x141de1cd0` (this, skill, &cell, object):
  - it keeps the cell and object for the held skill's next use (`+0x214` skill, `+0x218` object, `+0x21c` cell);
  - it hands the object to the action in progress only when that action's vtable `+0x150` says yes, through `+0x158`.
    Of the 1,213 action vtables (those with `0x14197b260` at `+0x50`), 1,211 return false at `+0x150`
    (`0x140108d20`, `xor al, al`). So an ordinary attack or spell never takes a new target object mid-action;
  - it sets the object on the queued next action (Actor `+0x248`, same skill) with SetTargetEntity `0x141988680`;
  - then it calls the Actor's vtable `+0x128` = `0x141e69710` with the cell. That function checks the action may be
    re-aimed (`0x141e69620`). Unless the action's `+0x240` is set, it then **clears the action's target object**
    (`0x141988680` with null) and calls the action's vtable `+0x128` with the cell. That slot is a no-op in 1,171 of
    the 1,213 vtables; steered actions have their own.
- *The server's way into the same function:* S→C **`0x1cb`** (world group, vtable `0x1434fe530`, reader
  `0x141f789d0`). It carries the object header (u32, u32, u8, u16), a u16 action sequence, and an i32 x and i32 y
  absolute cell, all big-endian. Actor handler `0x142159130`, case `0x142159d80`:
  - a negative sequence, or an actor that is not predicted (`+0x250`), passes;
  - `0x141e69620` must allow the re-aim;
  - the current action's `+0x122` must equal the sequence. The `0x1c8` case sets `+0x122` from its u16 (`+0x38`), and
    the server sends `0xffff` there;
  - it then calls Actor `+0x128` with skill 0. This is PoE1's `0x1ad`. There is no S→C message that hands an object
    to the action in progress.
- *A new `0x1c8` mid-action.* StartAction `0x141e4d4d0` (`0x141e4da2a`–`0x141e4db43`) keeps the current action only
  when it has `+0x144` bit 4, the same skill and the same `+0x120`. It then takes the new cell and clears its target
  object. Otherwise the action starts again: the cut that wave 84 removed. The `0x1c8` case sets a new action's
  object with `0x141988680` (`0x14215970c`).
- *The highlight* (second pass, below): drawn from the input target selector, not from the action's `+0x148`.

**Built (first pass).** With `Game_POE2_HELD_RETARGET=1`, a re-aim onto a live monster other than the hold's target,
while an action of the held skill plays (`_attackFreeAt`), is answered with `0x1cb`. It carries the player, sequence
`0xffff` and the monster's cell. The same monster moving (the client sends `0x1aa` again at each cell), another skill,
or no action in progress sends nothing. **Switch:** off by default.

**Live, 2026-11-30, and the second pass.** Logs: `gateway-retarget-session.log` (with the switch),
`gateway-hitsync-session.log`, `gateway-stun-session.log`, `gateway-hitfix-session.log` (without). Reported: with the
switch the target never switched, and after the first target died held casting stopped altogether.

- *Why held casting stopped: a heavy stun of the player, with or without the switch.* In every log, a held Chaos Bolt
  (`0x105`) that stopped while the button stayed held stopped at a monster's hit that heavy-stunned the player: `0x1cd`,
  `0x1cf`, `0x1fc` (HeavyStun) and `0x1d3` (`is_heavy_stunned` 1) in one tick, `0x1d3` alone 2 s later. Retarget session:
  the first target `0x1015` died at 17:47:03.768, the client re-sent the use at the ground (options `0x10`), two bolts
  went at the ground (03.976, 04.735), the stun came at 04.902 and no bolt followed; the client went on sending `0x1a8`
  until its release at 07.203, past the stun's end (06.880), and sent no new press. Also 17:09:50.650
  (stun session) and 17:26:16.734 (hitfix session). `StunPlayer` (`InstanceSessionPoe2.Stun.cs`) set `_held` to null on
  a heavy stun, as `FreezePlayer` did on a freeze; the target's death was a coincidence (its death path, the hold going
  on at the ground, worked: 03.976, 04.735).
- *The switch did nothing in that session.* The retarget log has no `0x1aa` and no `0x1cb`: the cursor never came onto a
  monster while an action played (all 38 re-aims are `0x1a8` at 20 to 40 cells; the monsters stood 5 to 13 cells away).
  The "never switches" there is the stopped hold.
- *The aim already follows.* When the cursor comes onto another monster mid-hold, the client re-sends the use with it
  (options `0x1B`), and the hold's next `0x1c8` names it: hitsync 17:38:05.796 → 05.996 (`0x106B` → `0x105F`),
  09.037 → 09.230 (`0x1060` → `0x106C`); stun session 17:08:39.088 → 39.768 (ground → `0x1018`, then every swing on it).
  The `0x1c8` case sets the new action's object (SetTargetEntity `0x141988680`, from `0x14215970c`), so each repeat aims
  at, and is the action of, the new monster. A continuation via StartAction's `+0x144` bit 4 path is not needed: each
  repeat is a new action from the server.
- *The highlight is the client's input target selector, which no server message sets.* Targetable component (getter
  `0x140195c20`, key "Targetable" `0x1433cfb18`): `0x1417e96e0` turns the outline on (`+0x6b` = 1, `+0x6c` = same team,
  render flag 4 at `+0x38c`, the colour in `0x1417e9890`), `0x1417e9b00` turns it off. Their only callers are
  `0x1401a55f0` and `0x1401762a0`, both input code. `0x1401a55f0` is the target selector's vtable `+0x168` (vtable
  `0x142f99148`, slot at `0x142f992b0`): SetTarget `0x1401a3510` calls it with the old target after changing `+0xa8`;
  it switches the outline off the old target and on the new one. SetTarget's 27 callers are all input or UI code
  (`0x14016e8f0`…`0x1401ac6a0`, `0x140238570`, `0x140e4dd20`…`0x140e5d100`, `0x141013670`), none in the Actor or the
  message handlers. The selector's per-frame update `0x1401a4530` picks the target (vtable `+0xe0` `0x1401a6ea0`,
  `+0x110` `0x1401a8160`) and applies it (`+0x138` `0x1401a9f30`: `+0xa8` through SetTarget, `+0xb0` and `+0xc0`
  beside it). `0x1401a6ea0` sets a flag in the candidate (`+0xd`) when the selector option `+0x1dc` is on, the input's
  current skill (`[[selector +0xd8] +0x3e8] +0x168`) is not of skill types `0x30` / `0x22` (`0x141e955b0`), the current
  target is alive (`+0x1e0` > 0) and within the selector's radius (vtable `+0x178`); `0x1401a8160` sets or clears the
  same flag. It reads as a sticky target while a skill is used, released when the target dies; what the flag does in
  the picker was not followed to the end. The use builder `0x1401863a0` names the selector's `+0xa8`, `+0xb0` or `+0xc0`
  depending on the input action's `+0x210` bits, so a continuation can name the hovered monster while `+0xa8` (the
  outline) stays sticky. The action listeners (`+0x2e8`) are not involved: the four types the Actor's factories add
  (`0x14142b180` → vtable `0x1431df970`, `0x14142b3f0` → `0x1431dfde8`, `0x1419efd70` → `0x14346acc0`, `0x1419eff90`
  → `0x14346a478`) all have the no-op `0x14010c9b0` at `+0x98`. The first pass's inference (the highlight follows the
  action's `+0x148`) is wrong.

**Built (second pass).**
- A heavy stun or a freeze of the player no longer ends the hold: the attack in progress is lost, `HeldTick` starts
  nothing while `PlayerStunBlocks`, and the next action of the hold starts when the stun ends (from its end, not from
  the last action's). A continuation the client sends during the stun (the cursor onto a monster, the target dead) is
  no longer dropped with the other uses: it names the hold's next target. The hold still ends on `0x1ac`, the held
  skill's `0x1ad`, a melee hold's move, death, too little mana for a gem, or an area change.
- `0x1cb` stays behind `Game_POE2_HELD_RETARGET=1`, off: it can only move the action in progress (drop its object,
  re-aim its cell), which the next `0x1c8` already does for the next repeat; it cannot move the highlight. Whether the
  official server sends it in lockstep is not known (no capture of the official server).
- *Why it is worse for ordinary skills* (2026-12-01, a census of the 1,213 action vtables with `0x14197b260` at
  `+0x50`). `0x141e69710` drops the target object and then calls the action's vtable `+0x128` with the new cell.
  `+0x128` is the no-op `0x14010c9b0` in 1,173 vtables. SetTargetEntity `0x141988680` calls the action's `+0x580` with
  the new object before it stores it; that slot is the no-op in 1,204 vtables. Only 2 vtables have `0x141970f00`
  there, which copies the old target's cell into `+0x150`. So on a Spark or a Chaos Bolt in progress, `0x1cb` makes
  the action stop following its monster: it aims at its `+0x150`, the `0x1c8` cell from the start of the cast. It
  never aims at the new monster, and the server's own release still goes at the first one. No log has ever carried a
  `0x1cb`. `gateway-retarget-session.log`, the session called "worse", has no `0x1aa` at all: its hold stopped at
  the heavy stun, fixed since. Live 2026-12-01 (`gateway-session-1201-afternoon.log`, switch off), every repeat named
  the monster the client last named (54 of 54: 30 after a `0x1B` continuation, 24 after a `0x1aa`).
- Tests: `HeldSkillsPoe2Tests` (two more: the hold through a heavy stun, a continuation during the stun).

**Not settled.** Which selector slot a held left-click's continuation names (the input action's `+0x210` bits), and
whether the selector option `+0x1dc` (the sticky target) is on by default. Both are client-local: the server neither
reads nor sets them.

**To check live** (`Game_POE2_STUN=1`, `Game_POE2_TRACE=1`, switch off):
1. Hold Chaos Bolt on a monster next to a zombie pack until a hit heavy-stuns you (the HeavyStun animation; `0x1fc` then
   `0x1d3` in the log). Keep holding: a `0x1c8 action 0x1000` must follow within one frame of the stun's end (`0x1d3`
   alone, about 2 s later), and the bolts must go on until the release.
2. Hold Chaos Bolt on monster A, then move the cursor onto monster B (A alive, B near). Note in the log whether the
   client sends `01A5…0000FF1B<B>` and whether the next `0x1c8 action 0x1000` names B; note on screen whether the outline
   stays on A. If the outline stays on A while the bolts go to B, the selector is sticky (`+0x1dc`) and the continuation
   names the hover slot (`+0xb0`/`+0xc0`): the client's own behaviour, the same with the official server. If the client
   sends no `0x1B` continuation at all while A lives, the bolts staying on A is also the client's choice.
3. Let A die while holding with the cursor on B: the outline should move to B (the sticky rule ends with the target's
   life) and the client sends a `0x1B` continuation naming B; the next bolt must name B.

## Targeting — what the client names, what its action aims at, what the server did (2026-12-01)

Measured on `gateway-session-1201-afternoon.log` and `logs/combat-20261201-141935/server/` (a level 6 Witch: Spark
`0x115`, Contagion `0x114`, Bone construct `0x112`, dodge `0x103`; 416 uses, 965 `0x1a8`, 41 `0x1aa`, 366 `0x1ac`).
Static RE of Steam build 26744644 (capstone, `scripts/re/poe2/fn.py`). Code: `ReleaseAim` in
`InstanceSessionPoe2.Spells.cs`, `SkillProjectile.Target` in `.Attacks.cs`. Tests: two in `SpellsPoe2Tests`, one in
`AttackSkillsPoe2Tests`, one log replay in `HeldSkillsPoe2Tests`.

**What the client sends.**
- *A use on an object.* The input action `0x1401863a0` picks the object from the target selector
  (`+0xa8` / `+0xb0` / `+0xc0` by its `+0x210` bits). `0x14211ee50` then passes the object's own grid position to the
  `0x1a5` builder `0x14211ef20`: `[entity +0x98] +0x444`, or for the interaction `0x2000c266` the position of the
  object's component `0x617d33d0`. So a `0x1a5`'s x, y with a target is where the client shows that monster, not the
  cursor. Without a target, the builder subtracts the player's grid position (`+0x444`, `+0x448`).
- *Re-aims.* `0x14211f1b0` sends `0x1aa` when the selector has an object, else `0x1a8`. A `0x1a8` therefore means no
  object under the aim.

**What the client's action aims at.** The `0x1c8` case stores the message's cell in the action's `+0x150`
(`0x141988600`, from `0x14215969b`), then its object in `+0x148` (SetTargetEntity `0x141988680`, `0x14215970c`). The
action's target getter `0x141971330` reads the object's grid position (`[+0x148] +0x98 +0x444`) when it has one, else
`+0x150`. The turn-to-target `0x14197d4a0` does the same with the object's world position × 0.092 (23/250, world
units to cells); about 30 action classes call it. So an action with a target object aims at that monster where the
client shows it, whenever it reads its target. The `0x1c8` cell only matters without an object.

**What the server did, against what the client asked** (per `0x1c8` of the player, the client's last indication
before it):

| Client named | Server `0x1c8` | Count |
|---|---|---|
| a monster (press) | the same monster | 334 |
| the ground (press) | the ground | 91 |
| the ground (continuation `0x13`/`0x10`, or `0x1a8`) | the ground | 114 |
| a monster (continuation `0x1B`, or `0x1aa`) | the same monster | 54 |
| a monster (press of Bone construct `0x112`) | the ground, at the monster's cell (a minion skill raises at a cell) | 12 |

The target object is never lost or swapped. Two things were wrong instead:
1. *The release aimed at the cast's start.* A targeted cast took the monster's cell at the use (`CastOf`), and the
   spell left a release time later (Spark: 2/3 of 0.7 s) towards that old cell. The client's action aims at the
   monster where it is then. Fixed: at the release the aim is the target monster's cell at that moment (where it fell,
   once dead), else the use's absolute cell; the aim is taken from the player's cell at the release. A bow or
   crossbow volley at a monster turns the same way at its release.
2. *The server's monster positions differ from the client's* (monster sync, not targeting; the causes and the anchor
   on the press are in "Monster positions on the client's view" below). The press's cell is
   the client's view of the monster. Against the server's estimate at the same moment, for 88 targeted presses of
   Spark: 10 within a cell, 39 within 4 cells, and 23 off by 10 cells or more. Examples: a fast walker
   (`0x100f`, 37 cells/s), shown by the client still at the cell of the last `0x64` (14:32:10.621) 0.2 s later, while
   the server had it 8 cells on. A boss (`0x10c6`, G1_4, 14:35:10–14:35:20), shown by the client at (884, 1278) for
   13 s while the server had it at (826, 1228), 77 cells away. The server aims and hits on its own estimate, so a hit
   the server lands can look like a miss on screen, and the other way round. Tools:
   `scripts/re/poe2/position_drift.py` for the player.

**Also seen, for the hit-timing work.** 73 of the 459 Spark casts in the recorder were never released: a use while a
cast plays was answered at once, its cast dated to the old one's end. Followed in "The action queue" below.

**The player's melee walk-up** now ends where the client's own range test holds ("The client's walk-in range test",
*The player's melee reach*); before it stopped at the weapon range in world units plus `ReachSlack` (2 cells).

## Monster positions on the client's view (2026-12-01)

Measured on `logs/gateway-session-1201-afternoon.log` (every message, `monster-trace` lines, `Game_POE2_MONSTER_CROWD`
on) with `logs/combat-client-20261201b.log` (poe2-hit-timing.js: each monster's PlayAnimation rows and actions), static
RE of Steam build 26744644. Code: `MonsterWalk.Anchor`, `AnchorOnUse` (`InstanceSessionPoe2.MonsterSync.cs`),
`Poe2AnimationClips.ActionSeconds`, `ClipSecondsOf` (`.AnimationClock.cs`), `StartMove` (`.Bosses.cs`), `KitUse`
(`.MonsterSkills.cs`). Tests: `MonsterAnchorPoe2Tests` (5). Offline check: `scripts/re/poe2/monster_sync.py`.

**How the client moves a monster between messages** (adds to wave 85's "What the client does with a monster's
direction move").
- *The walk.* `0x141e5e000` (from the `0x64` case, the direction in Actor `+0x400`/`+0x404`) aims the Move action at
  the object's own grid cell (`+0x444`) plus the direction turned into cells (`0x1421a36c0`: 180 units, 16.6 cells),
  clamped by Positioned `+0x4c0` when the object has a constraint box (`0x141e5e970`; none was seen on monsters), and
  builds the Move (`0x141e97870`, skill `0x20002909`, slot `+0x240`) or re-targets the running one (its `+0x150`, then
  each of its parts' `+0x98`). A zero direction ends it (`0x141e54260`). Before that, Positioned `+0x480` > 0 with
  `+0x484` at or above the speed (`0x141dda660`) skips the walk.
- *How the Move walks* (decoded 2026-12-01). The movement slot is started by `0x141e50b10`: it takes the action's goal
  (vtable `+0xd8`: a target object's own cell `+0x98 +0x444`, read live, else the action's `+0x150`), its parameters
  (`0x141986570`) and range, and calls the Pathfinding component's MoveTo (`0x141dd95f0`). MoveTo asks the in-range test
  (`0x141dd8ed0`, next section) and, when it fails, paths (`0x141dd9d60`): a goal 136 cells or more away is first
  pulled to 126 cells on the line; the search is `0x141edeb10`, a jump-point search in PoE1's 272-cell window that
  falls back on PoE1's A* (`0x141edc7d0`), both decoded and ported in "The client's monster path search" below. With no
  waypoint the Pathfinding stops (`0x141dda180`) and
  MoveTo reports failure; with waypoints it walks them (`0x141dd97d0`), and when the A* did not reach the goal it
  walks to where the search ended and stands there. The Move action stays in the slot either way.
- *The re-path timer* (Actor tick `0x141e50ec0`). `0x141e50b10` sets Actor `+0x3dc` to 0.25 s, or 0.05 s for an
  object with a Player component (`0x141e50c3a`: `0x143622afc` / `0x143622984`); every tick takes the frame's time
  off it down to 0 (`0x141e52a5e`). While the direction (`+0x400`) is not zero, the slot holds the Move (`0x2909`) and
  the timer has run out, `0x141e5e7e0` aims the Move again at the object's own cell + the direction (16.6 cells) and
  starts it again (`0x141e50b10`); with no movement action at all the tick builds a new Move (`0x141e5e000`). So
  between our messages the client re-paths a walking monster every 0.25 s from where it got to.
- *During an action* (`+0x2a0` bit 2, the action in `+0x238`) the direction is kept but not walked: `0x141e5e2fb`
  asks the action (`0x4e2e`) and, unless the new direction turns back against the last one (the dot product at
  `0x141e5e341` / `0x141e5e36a` negative) and the action lets itself be cut (vtable `+0x290`), returns without moving.
  The stop that follows clears the direction. So **a walk the server sends before the client's action ends is not
  walked at all.**
- *The speed* is the Pathfinding speed `0x141dda660`: base × (1 + `0xec` / 10000) × (1 + `0xc39` / 100) × `+0x55c`,
  at most stat `0x44a`. In the 2026-11-29 tracker logs (`track-combat1.log` against `gateway-combat1.log`, Rotting
  Guards) the client walked 7.3 cells/s where MonsterVarieties MovementSpeed is 7, and fitting a factor on the traced
  speed to the presses below is best at 1.0: the server's cells per second are the client's.
- *Snaps* only from 46 cells (`0x1421593c8`, Positioned `0x141de8e70`); a stop never moves the object, and a correction
  under 46 cells only bends the direction. A lag along the line, a detour or an idle walk stays until a snap.

**What the client's view showed.** 128 targeted presses (`0x1a5` with a target, any skill but the interaction): the
server's estimate at the press was within 1 cell 12 times, within 4 cells 50, 10 or more off 32 (median 5.4, p90 18.9).
By cause:
- *The client stopped short and stays there.* A monster that stops keeps whatever gap it had: 0x1011 shown at
  (1212, 701) for 2.5 s while the server had (1212, 697); 0x107d 13 cells off for 1 s; most presses on standing
  monsters were 3–13 cells off.
- *The client's walk goes idle by itself.* Against the server's walking time (2267 s), the client's walk animation
  (row 4) was off for 251 s (11 %), in 654 episodes that start a median 40–110 ms after a `0x64` and last until the next
  (~0.23 s). 8 % of all direction moves were followed by such an idle walk; 3.6 % with no other body within 10 cells
  of the monster, 12 % with one 3–5 cells away, 15 % when the line to the Move's aim point crosses a wall. Decoded
  above: the path to the aim point (16.6 cells ahead, through bodies and walls) ends short when the A* cannot reach it,
  the monster stands at the path's end, and only the next re-path (at most 0.25 s after the last, from the timer) or
  the next `0x64` (also 0.25 s apart while walking) moves it on; the 40–110 ms of walking before is the short path.
  It is the lag along the line: a Fungus Zombie (9 cells/s) shown 14 cells behind after 14 s of chasing.
- *A boss walked during its own action.* 31 of 2440 walk starts reached the client while its previous action still
  played (the client's action outlived the server's `FreeAt`), 7 of them the Carnivorous Plant Eater's: its `0x105`
  (row 52) started 14:34:46.475 and was still current when the walk came at 47.490, so the client never moved it
  while the server walked it 30 cells to (854, 1247); the presses at 14:34:48–14:35:05 were 11–26 cells off. Its
  later 13 s at (884, 1278) were after the fight's reset put both back there.
- *Not causes:* the speed (above), messages too rare (a correction goes every 0.25 s while walking), moves without a
  message (the crowd's `push` lines are followed by a move at once; 203 in the session).

**Built.**
- *The client's view as the estimate* (`Game_POE2_MONSTER_ANCHOR`, on). A `0x1a5` that targets a live monster
  (not the interaction `0x2000c266`, which sends another component's position) puts the estimate on its x, y, the
  client's own `[entity +0x98] +0x444` (`0x14211ee50` → `0x14211ef20`), before the use is answered, so the cast aims
  and lands where the monster is drawn; a walking estimate goes on from there to its leg's end at the same speed (the
  next correction is then sent from the client's cell, and bends nothing); drift is cleared; a melee swing not yet
  landed is measured from there. No message: the client is already there. `monster-trace` logs an `anchor` line.
- *An action lasts its clip.* Monster.ot sets `action_attack_or_cast_time_uses_animation_length = 1`, so the client's
  action is the clip's length whether or not the clip has a `contact` event. A boss move (`StartMove`) and a kit move
  (`KitUse`) now keep the monster busy for the longer of the server's time and the clip
  (`Poe2AnimationClips.ActionSeconds`: the pool entry the sequence picks, as `Swing` does; a skill without an Animation
  plays `Melee`), so its next walk is sent when the client walks it.

**Before and after** (`python scripts/re/poe2/monster_sync.py logs/gateway-session-1201-afternoon.log --anchor`):
the aim of each targeted use is now the client's cell (0 cells off, from a median 5.4). The 42 later presses on a
monster pressed within the 60 s before: within 1 cell 6 → 18, within 4 cells 17 → 30, 10+ off 13 → 5, median 5.2 →
2.1 (the replay keeps the anchored offset on the old server's moves). All 128: within 1 cell 12 → 24, within 4 cells
50 → 63, 10+ 32 → 24, median 5.4 → 4.2 (the first press on each monster is measured before it can anchor). The boss
fix cannot be replayed from a log; a live log shows it as fewer walk starts inside a client action (31 before).

**Since ported.** Monsters the player does not target kept the drift (a monster swinging at the player from where the
client does not show it: the 280 walked-in swings of "Monster hits on the client's contact frame", which the next
section shows are drift, not a range rule). The server now walks each estimate as the client does, with the client's
own path search: "The client's monster path search" below. The press cell is whole cells.

## The client's walk-in range test (2026-12-01)

Static RE of Steam build 26744644; checked offline against `logs/gateway-session-1201-afternoon.log`, not live. Code:
`World/Poe2ClientReach.cs`, `MonsterSwingInRange` / `MonsterReach` (`InstanceSessionPoe2.MonsterSync.cs`). Tests:
`ClientReachPoe2Tests` (6). Offline check: `scripts/re/poe2/client_reach.py`. Switch: `Game_POE2_MONSTER_CLIENT_REACH`
(on).

**Where a started action walks in.** StartAction (`0x141e4d4d0`) puts the `0x1c8`'s action in the queued slot
(`+0x248`) and runs the queue (`0x141e4ef20`). After the can-use test (`+0x1f0`), the queue asks the action's vtable
`+0x48` (`0x14197b170`) whether it may start where it stands: yes for flags `+0x142` bit 0 or 6, an action that
answers `+0x50`, `skill_does_not_pathfind` (client stat key `0x4940`), effect type `0xc8` or the effect `0xed4c`;
otherwise only for an owner whose component (`0x140154a20`) has `+0x20c` set and whose action answers no to `+0x78`.
A monster's melee answers no. Then (`0x141e4fe3b`) the walk is stopped (`0x141e54260`) and, with the movement slot
empty, the queued action moves into it (`0x141e50030`, which also hard-sets the object on the `0x1c8`'s cell from
46 cells, as a `0x64`) and starts (`0x141e50b10` → MoveTo `0x141dd95f0`) towards the target object's own cell, read
live every frame. MoveTo asks the test below first: when it holds the arrival fires at once and the swing starts in
the same frame (the 307 swings "current at once"); otherwise the client walks (Animation row 4, Run) and the swing
starts on the first frame the test holds (the 280 walked in, a median 230 ms late).

**The test** (`0x141dd8ed0`, for a target size of 0 or more `0x141dd92e0`). Whole grid cells: d² = (target cell −
own cell)², both objects' Positioned `+0x444`. The parameters (`0x141986570`): min − 1 (vtable `+0x218`), max − 1
(`+0x228`), both at most `0x400`; T = the target's targeting size (`+0x248`: target Positioned `+0x1fa`); a
no-line-of-sight byte (`+0x240`: `skill_no_los_required`). A = the mover's larger size (`+0x1f8`, `+0x1f9`).
1. d² < (min − 1 − T)² (when min − 1 is not 0): out (too close).
2. d² ≤ (T + 1 + A)²: in (the bodies touch).
3. d² > (max − 1 + T)²: out (the step range, vtable `+0x258`, is 0 for monsters).
4. Otherwise in when the cells are the same, T ≥ max − 1, no line is needed, or the terrain line (`0x141d1d4f0`) is
   clear, or blocked within T of the target.

**The numbers.**
- *Sizes.* Positioned's constructor (`0x141de5750`) copies object_size (`+0x1f8`), secondary_object_size (`+0x1f9`)
  and the targeting size (`+0x1fa`: object_targeting_size if the .ot sets it, else the larger of the two) from the
  type's Positioned data (parser `0x141de3a40`; default 0, `0x141dd0ec3`). The player (Character.ot): 0, 4, 3. A
  monster: the Monster component writes the MonsterVarieties ObjectSize (row `+0x1c`) over object_size
  (`0x141da1027`); no monster .ot of ours sets a secondary or targeting size (only RogueExileBase and TotemBase do).
- *Melee max* (the Melee class, ActionTypes 28, vtable `0x14321e7c0`, factory `0x1413d40d0`; `+0x220` =
  `0x141a17520`, `+0x228` = `+0x220` − `+0x258`). With `melee_swing_not_scaled_by_area_modifiers` (Monster.ot) it is
  `main_hand_maximum_attack_distance` (`0x4cd`; off hand `0x4ce`, both the smaller) + `attack_maximum_action_distance_+`
  (`0x431e`) (`0x141a4b270`). For an owner with a Monster component whose target's body is larger than its targeting
  size (the player: 4 > 3) it is at least A + 4 − 3 + 2. *Min* (`+0x218` = `0x141a4b1a0`):
  `main_hand_minimum_attack_distance` (`0x13a`).
- So a monster swings at the player from up to max(MaxAtk + 2, A + 5) cells; the old MaximumAttackDistance + 2 was the
  same for 281 of 283 varieties (BogCorpse summons: 7 → 8). The lower bound is 0–2 cells for most (MinimumAttackDistance
  4–6) and up to 10 for a few.

**What the live swings show** (`client_reach.py --log logs/gateway-session-1201-afternoon.log`, the 251 monster
`0x1c8` that name the player, judged from the cells they carry): 229 in range by the client's test, 10 too close (the
client steps them out first), 12 out (kit and boss moves with longer ranges). So the server's swings were in the
client's range on the server's own positions; the 280 walk-ins are the client's view of the monster drifting from the
estimate (previous section), not a different rule.

**Built.** A monster's melee swing starts when this test holds on the estimate's whole cell (`MonsterSwingInRange`,
the line of sight not replayed: the server does not have `0x141d1d4f0`); too close, it still swings (its chase would
not step it out). `MonsterReach` (the chase's stop, the hit's check) is the test's farthest distance.

**The player's melee reach** (2026-12-03; code `Poe2ClientReach.PlayerMeleeMaximumDistance`, `HandMaximumDistance`,
`MeleeStepDistance`, the step in `InRange` / `Reach`; `InstanceSessionPoe2.PlayerAttackTime.cs` `PlayerMeleeReach`,
`WalkUp`, used by `BeginAttack` and the gem strikes; tests `PlayerAttackTimePoe2Tests`, `InstanceCombatPoe2Tests`; switch
`Game_POE2_PLAYER_CLIENT_REACH`, on).
- *Max* (Melee +0x228 = +0x220 − +0x258, `0x1413d33c0`). The player has neither melee_swing_not_scaled_by_area_modifiers
  nor use_melee_pattern_range_for_maximum_action_distance (0x2dcb), so +0x220 is the branch at `0x141a1763f`:
  attack_maximum_action_distance_+ − trunc(A / −100 × H) + step, H the hands' maximum attack distance (`0x141a4ecb0`:
  off alone 0x4ce, both min(0x4ce, 0x4cd), else 0x4cd), A `0x14197cec0` = 100 + total_skill_area_of_effect_radius_+%_
  including_final (≥ 0) for an action without its own area terms (vt+0x4b8/+0x4c0); the step cancels in +0x228. The
  body clamp (`0x141a1777c`) is for an owner with a Monster component only. The records send no area stat: A = 100.
- *Step* (+0x258, `0x141a4de40`, attacks only): melee_conditional_step_distance (0x3e30) / s rounded (`0x1405258b0`)
  when s = 1 + main_hand_attack_speed_+% × vt+0x758 / 100 > 1. The queue (`0x141e4ec57`) and MoveTo pass it as the range
  test's fourth argument; past (max − 1 + T)² the test (`0x141dd9439`) still holds within (max − 1 + S + T)² when the
  stepped point's terrain lets it (`0x141d1d4f0`, `0x141d1d070`, `0x141dfc230`; not replayed: taken as in range). Gem stat
  sets in gems.json carry values of 10–17.
- *Bodies:* the player's Positioned 0/4/3 (A = 4), the monster's ObjectSize (T).
- *Live check* (logs 2026-11-29, `gateway-held/release/speed/combat3.log`, `track-combat2.log`; Punch, max 8, Rotting
  Guards of ObjectSize 3, the client's `0x63` cells): 9 walk-ins stopped at d² 58–100, none past (8 − 1 + 3)² = 100; the
  two tracked frame by frame stopped on the first frame inside after frames at d² 121 and 106. The server stopped them
  ~3 cells from the guard (8 / 10.87 + 2) where the client stood ~10.
- *Not derived:* whether the local player's queue walks at all: `0x14197b170` lets an action start where it stands
  for an owner whose Player component has +0x20c set and whose action answers no to +0x78 (Melee: +0x70, false), and the
  queue's walk-up branch (`0x141e4ec03`–`0x141e4ed1c`, d² > 400) runs only with +0x20c clear; what sets +0x20c was not
  traced. The live walk-ins show the client walking. A ground attack (no target object, T unknown) keeps the old reach.

**Not derived.** That a monster's `main_hand_maximum/minimum_attack_distance` are its MonsterVarieties
MaximumAttackDistance / MinimumAttackDistance (the client's stat source for a monster was not traced); the server used
that number before too. `poe2-move-path.js` logs the test's parameters (`max1`, `min1`, `tsize`) per object to settle
it. The PoE2 goal test inside the band (does the client step a too-close monster out?) was not traced.

## The client's monster path search (2026-12-03)

Static RE of Steam build 26744644, checked by running the client's own machine code under an emulator (unicorn) on 7000
generated walk grids: every path, reached flag and result of the port matched. Code: `World/Poe2Pathfinder.cs`
(`Find`, `Older`), `MonsterWalk.ClientPath` (the walk), `InstanceSessionPoe2.WalkArea`, `ClientPathOf`
(`.MonsterSync.cs`), the Gateway sets `WalkArea` from the level's cells. Tests: `Poe2PathfinderTests` (303 emulator
cases embedded, `Poe2PathfinderVectors.cs`), `MonsterClientPathPoe2Tests` (8). Tools: `scripts/re/poe2/pathfind_vectors.py`
(the emulator: `python pathfind_vectors.py 3000 2 out.json`, then `POE2_PATH_VECTORS=out.json dotnet test --filter
Poe2Pathfinder`; `cs` writes the embedded set), `monster_sync.py --model path`. **Switch:** `Game_POE2_MONSTER_CLIENT_PATH`
(on; `0`: the straight leg to the server's next corner, as before).

**The call.** MoveTo (`0x141dd95f0`) → path (`0x141dd9d60`) → `0x141edeb10(&goal, entity, params, Pathfinding +0x53d,
waypoints +0xd4, count +0x518, &reached, +0x53e, Pathfinding +0xd0, 0, Pathfinding +0x53c)`. The params come from the
action (`0x141986570`); for a monster's Move (factory `0x141cdea10`, vtable `0x143401840`): min 0, max 0 (`+0x220`
`0x141990a90` is 0 without a target object), target size −1, `+0xc` 1, line-of-sight byte 1 (`0x141986640`: 1 without a
Player component), so only the goal cell itself is "in range" and no line of sight is asked. A goal 136 cells or more
away is first pulled to 126 (`0x14016cc10`). The waypoints come back end first, the start last.

**The jump-point search** (`0x141edeb10`, about 1300 instructions with `0x141ee16a0` straight and `0x141ee1b10` diagonal
jumps, `0x141ee13f0` the cell test, `0x141ee15b0` the side test).
- *Nodes.* The pool `0x1445f1dc0` (`0x1419d2080`): 0x110 × 0x110 nodes of 16 bytes round the start (window origin
  start − 0x88), u16 search generation (`0x1445a5110`, +1 a search), u8 coarse progress, u8 flags (low nibble: the
  direction back to the parent, 8 for the start; 0x10 closed; 0x20 a wall; 0x80 passed by a jump), f32 g, h, f. The
  heap at pool +0x121000 is MSVC's `push_heap`/`pop_heap` on f (comparator `0x1419d1e10`: a.f > b.f); a popped entry
  whose f is no longer the node's is skipped.
- *The cell test* (`0x141ee13f0`): a closed node answers from its flags (1 a wall, else 2). Outside the map: closed, 2.
  Walk value ≤ the mover's object_size (Positioned `+0x1f8`; `0x141d1af50`: the terrain's nibble, 5 meaning 255): a
  wall (0x10 | 0x20), 1. Inside the circle of radius² `(int)((0.433 e)²)` round the start–goal midpoint, or with
  `e > |n − start| + |n − goal|`: open, 0; else closed, 2. `e = clamp(2 |goal − start|, 20, 136)` (50 instead of 20 for
  an object whose stat `0x46c3` names an object with a Player component, `0x141edc720`). No expansion limit.
- *The heuristic* (`0x141edc670`, as PoE1's): the distance to the goal outside [min, max] plus 0.001 × |cross product
  with the start–goal line|.
- *The search.* The start expands all 8 neighbours (cost 1, diagonals 1.4142). Every other node, with parent direction
  d: a diagonal d jumps diagonally, then straight along its first part; then a straight jump along d (a diagonal's
  second part); then each side `Sides[d][0]`/`[1]` (table `0x142f1f550`): an open side gets the node as a provisional
  parent at an infinite g, a wall side starts a diagonal jump past it (`Sides[d][2]`/`[3]`). A jump runs at most
  `min(cap, (int)(5 × max(0, (n − goal) · u_d / (k + h)) + 3 + 0.2 × (g + h − h0)))` cells (a diagonal × 0.7071; `cap` =
  clamp((int)(0.33 h0), 5, 22); k = max + tolerance). It stops at a closed or blocked cell, at an open one already
  reached as cheaply, at its length, at a forced neighbour (a wall beside it whose forward diagonal is open), at the
  goal (checked within k of it), and pushes that cell; a diagonal jump also starts the two straight jumps from every
  cell it passes. Every passed cell keeps its parent direction (flag 0x80), so the path is walked back cell by cell.
- *Bodies* (`0x141ee1020`, `0x141ee0930`, the filter `0x141ee0180`). The bodies are gathered by 23-cell tile, lazily:
  first the tiles within R = mover size − 1 + terrain `+0x138` of the start, then one tile row or column more whenever
  a jump's end leaves the cells all of whose bodies are known (`0x141ee1350`). Terrain `+0x138` is the largest blocking
  body + 1, at least 3 (`0x141d18111`, raised by `0x141d1ccf0` for every blocking object the client registers: the
  player's is 5). A body counts when it is not the mover, not owned by it and not on another layer; then the filter
  compares bit 15 of the two Positioned team words (`+0x1e0`) and, when it is the same, counts the body without asking
  the team table `0x142f1cc20` (only a differing bit 15 asks it). By the code every monster would be a body to every
  other; the client draws them overlapping, so the server passes only the player and the minions ("Monster bodies on
  the client"). Each counted body is stamped as a ring of walls between radius r − 2 (at least 1) and
  r = mover max(object_size, secondary) + the body's max(object_size, secondary), the centre too for r ≤ 2 (its inside
  cannot be reached from outside). Pushing: `0x141df03c0` lets a mover through a body whose pushiness (type data
  `+0x14`, `base_pushiness`; Monster.ot sets none, Character.ot 30) is non-zero and at least 10 below its own; a monster's
  is 0, so it pushes nothing (`CanPushObjectsOutOfMovement` `0x141dee9e0` is not reached).
- *The result.* Found: the goal cell popped with h = 0. Else the end is the explored cell of least h. A monster (a
  Monster component) whose goal 10 cells or more away was not reached searches again with the older search, guided by a
  coarse pass (below). The waypoints keep a cell where the line (`0x141eeb010`, Bresenham) from its parent to the last
  kept one crosses narrow ground or a stamped wall; at most 136. The result is true when reached, or when the straight
  line start–goal crosses no narrow ground (`0x141d1d070`); the waypoints are walked either way.
- *The older search* (`0x141edc7d0`): when the start stands in a body (d² < (mover + body size)², the bodies gathered
  first, `0x141ee03a0`) or on ground too narrow, and for a monster's missed goal. PoE1's A* (`ClientPathfinder`, the same
  constants) with PoE2 changes: from a node it expands only the 3 cells ahead of a straight parent step or 5 of a
  diagonal one (all 8 from the start; tables `0x142f1f6b8`, `0x142f1f670`), also in the coarse pass; a cell is in a body
  when d² < (mover + body size)² for a body on the tiles within R (`0x141ede210`, `0x141ede680`); an open node's step
  costs 21 when the node itself is in a body. At most 100 expansions (1000 for a unique monster or a pet, 10 when the
  Pathfinding's `+0xd0` byte is set, none with the ellipse for a Player). Called after a miss it runs the coarse pass
  first (cells of 11.5, at most 300 expansions); called for a blocked start it runs again with the coarse pass when it
  misses and the straight line is blocked.

**The walk** (`MonsterWalk.ClientPath`). A direction move (`0x64`) re-paths at once: the new or re-targeted Move both
call `0x141e50b10` (`0x141e5e748`), which restarts the 0.25 s timer; the aim is the object's cell + floor(direction ×
0.092) (`0x1421a36c0`, `0x140168860`: 180 units are 16 cells). The timer re-paths from where the object got to. Between,
it walks the waypoints at its speed and stands at the end. The server's estimate does the same from its own position
(the client's when the server last saw it), with the player's and the minions' bodies where its estimates have them;
the server's own leg (its target and stop time) stays its plan, and its stop leaves the estimate where the walk got to.

**Before and after** (`monster_sync.py` on `logs/gateway-session-1201-afternoon.log`, 128 targeted presses, each the
client's own cell of a monster), the logged orders replayed, `--model path` running the client's search itself under
the emulator with the player's body from its echoed `0x64`:

| model | within 1 cell | within 4 | 10+ | median |
| --- | --- | --- | --- | --- |
| server's straight legs (before) | 12 | 50 | 32 | 5.4 |
| client's path walk | 12 | 44 | 33 | 5.7 |
| server, anchored on each press | 24 | 63 | 24 | 4.2 |
| client's path walk, anchored | 26 | 59 | 26 | 4.4 |
| 42 repeat presses, anchored: straight / path | 18 / 20 | 30 / 31 | 5 / 4 | 2.1 / 1.0 |

So the path walk helps where the estimate starts from the client's cell (repeat presses: median 2.1 → 1.0), and is no
better over the whole session. The replay is not the new server: it keeps the old server's orders (directions from
the old estimate, which the client bends towards the sent cell), starts every monster at its spawn and knows the
player only at its echoes, so the remaining error mixes the drift of those orders with the walk. Only a live log with
the switch on (the `path` trace lines against `poe2-move-path.js`) measures the walk itself.

**Not derived.**
- The layer the mover walks (Positioned `+0x498`, or 1/2 by `+0x1e6`/`+0x1e7` flags) is taken as 0, the layer the walk
  grid capture holds; Pathfinding `+0x53c` (smoothing the waypoints, `0x141edfedf`), `+0x53d` and `+0xd0` as 0 (no writer
  was found in the Pathfinding's code).
- Terrain `+0x138` counts every blocking object the client has registered; the server takes every monster of the
  instance and the player.
- The node pool keeps earlier searches' nodes on the client; the port starts each search empty. A jump that meets a
  closed node of this search asks its flags, so an old node's g is never read; the emulator runs agree.
- `0x141b95df0` (the mover between two cells): the first segment of the path is then checked from its exact position
  (`0x141eead80`); the port treats the mover as on its cell.
- The timer runs out on the first frame after 0.25 s; the port re-paths at exactly 0.25 s. A monster in an action does
  not walk (the server already holds its walk until the client's action ends).

## Monster bodies on the client (2026-12-04)

Static RE of Steam build 26744644 against the client's own drawing (the 2026-11-29 tracks) and a replay of
`logs/gateway-session-1201-afternoon.log`. Code: `World/Poe2Bodies.cs` (new), `ClientPathOf` and `MonsterBodiesEnabled`
(`InstanceSessionPoe2.MonsterSync.cs`), `MonsterWalk.KnownCell`; wave 85's `MonsterCrowd` separation and routing, `Displace`
and the `push` trace lines are removed. Tests: `MonsterBodiesPoe2Tests` (5), `MonsterSyncPoe2Tests` (the crowd's 6 tests
removed). Tools: `scripts/re/poe2/monster_sync.py --bodies --packs <cells> --no-push`. **Switches:**
`Game_POE2_MONSTER_CROWD` is gone; `Game_POE2_MONSTER_BODIES=1` (off) makes the other monsters bodies by the client
code's rule.

**What the client's code does.** There is no separation steering and no push between monsters.
- *A body* is a whole-cell disc. The path search stamps it as a ring ("The client's monster path search"); the
  Positioned walk (`0x141dea180`) checks every cell the stepper `0x141ed72b0` enters with `0x141dea740`, which looks
  for bodies round that cell (`0x141dfdb80`, per 23-cell tile `0x141e00b30`) and refuses the step when
  d² < (max(body sizes + mover sizes + 1, 1) − 1)² for a body the lambda `0x141deb190` counts: reason 3, the
  object stops (the listeners `0x141dfd740`) until its Actor re-paths.
- *Who counts.* The terrain's tile lists hold 16-byte entries sorted by a category (insert `0x141d11e40`): 0 for a
  `blocking` object (Positioned type data `+0x1a`, parser `0x141de3fc0`; flag `+0x1e4` bit 3), 1 for `+0x1e5` bit 6
  with `+0x1e2` 0, 2 for a non-blocking one or one with `+0x1e6` bit 0, 3 for `static` (`+0x20`), 4 for type `+0x29`;
  bit 7 marks an entry left out (`+0x1e4` bit 0). The path search takes category 0 (`0x141ee124b`), the walk check 0
  and 1 (`0x141e00bb3`). Both filters (`0x141ee0180`, `0x141deb190`) then compare bit 15 of the two Positioned team
  words (`+0x1e0`) and count the body when it is the same, asking the team table `0x142f1cc20` only when it differs.
  Monster.ot sets `blocking = true` and `team = 0`, Character.ot `blocking = true`, `team = 1`, `base_pushiness = 30`
  (steamdump); the server sends monsters team 1, the player and minions 0, and the three Positioned flag bytes after
  the team (`0x141de6120`) as 0, which leave `blocking` and `+0x1e6` bit 0 as the type has them. **By the code every
  monster is a body to every other.**
- *Pushing* (`0x141df03c0`): only a body whose pushiness (type `+0x14`, capped by `+0x47a`, plus `+0x478`;
  `0x141df0260`) is not 0 and at least 10 below the mover's, with no owner; Monster.ot sets none, so nothing pushes a
  monster aside.
- *Passing through.* The Pathfinding walk (`0x141dd97d0`) gives its move the NoCollisionCallback (`0x141dd9945`) when
  the Player component's `+0x3e4` or the Pathfinding's `+0x53d` is set; `+0x53d` is the stat
  virtual_phase_through_objects (client key `0x10a2`, Stats row 4257), copied by the Actor on a stat change
  (`0x141e68bb0`, `0x141e691cf`). The path search's filter skips the bodies on a flag of its own context (`+0x30`).

**What the client shows.** It lets monsters overlap.
- *The tracks* (`logs/track-combat1.log`, `track-combat2.log`, 2026-11-29: each monster's own `+0x444` every 10 ms;
  three trackers that share one spawn cell read one object and are left out): Rotting Guards 3 and 4 (ObjectSize 3,
  6 cells by the rule) stood 2 cells apart at (998, 1320) / (998, 1318) and both on (919, 1250) while walking; among
  guards 3–5, 79 samples of 100 ms had a walking pair closer than 6 cells (not counting 0) in one track, 8 in the
  other.
- *The 2026-12-01 session:* monsters spawned well inside each other's sizes (Rotten Wolves 1 cell apart, urchins 1–3)
  were pressed 20–150 cells from their spawns, so they walked; by the rule neither could have taken a step.
- *The replay* (`monster_sync.py`, 128 targeted presses, each the client's own cell of a monster; 86 "in packs", another
  monster's logged position within 10 cells): the client's path walk with the other monsters as bodies and the walk
  cut (`--model path --bodies`) is further from the client than without them (`--model path`):

| model | all: median | in packs: within 1 / within 4 / 10+, median | packs, anchored: median | 42 repeat presses, anchored: median |
| --- | --- | --- | --- | --- |
| the live server (straight legs, wave 85's pushes) | 5.4 | 7 / 34 / 19, 5.0 | 4.2 | 2.1 |
| the client's path walk, monsters pass through each other | 5.7 | 7 / 29 / 18, 5.5 | 4.3 | 1.0 |
| the client's path walk, monsters as bodies | 7.4 | 4 / 26 / 39, 8.1 | 6.2 | 2.2 |

The first row is the session's own estimates (its `push` lines came with a new move at once, so `--no-push` replays
the same); the others replay its orders through the client's own search under the emulator.

**Decided.** The server does not keep monsters apart, since the client does not: a walking estimate is the client's
path walk round the player's and the minions' bodies only, as since `a74585c`. Wave 85's circles (radius
(ObjectSize + 1) / 2), the routing round them and the pushes out of them moved the estimates where the client never
drew its monsters, and are removed with `Game_POE2_MONSTER_CROWD`. `ChaseGoal`'s spread of goals round the player
stays: it is the server's AI, not a position rule. The code's rule is ported (`Poe2Bodies.Blocks`, `WalkUntilBlocked`
on the stepper's cells; the other monsters' cells from the paths already made, `MonsterWalk.KnownCell`, so a search
never starts another) behind `Game_POE2_MONSTER_BODIES=1`.

**Open.** Why the client skips monsters that its code counts: a monster's virtual_phase_through_objects (the stat
calculators `0x1422fc2be` … read key `0x10a2`), the path context's `+0x30`, the entries' category on the client (a
`+0x1e6` bit 0 or `+0x1e4` bit 0 set elsewhere), or a server field. `poe2-move-path.js` with a read of Pathfinding
`+0x53d` and the monster's tile entry byte would settle it. Whether the player and the minions are bodies to a monster
on the client was not checked either (the walk-in range test stops a swinging monster first).

## The action queue — when a use waits for the player's action (2026-12-01)

Static RE of Steam build 26744644 (capstone, `scripts/re/poe2/fn.py`; StartAction `0x141e4d4d0`, the queue pass
`0x141e4ef20`, its test `0x141e4e340`, the action base vtable slots), the client trace `logs/combat-client-20261201b.log`
(frida `poe2-hit-timing.js`: every StartAction with current / queued, every animation event with the current action),
the recorder `logs/combat-20261201-141935/server/` and `gateway-session-1201-afternoon.log`. Code:
`InstanceSessionPoe2.ActionQueue.cs` (new), the gate in `HandleLocked`, `QueueTick` in `Tick`, `MoveKeepsAction` and the
`0x63` branch, the stun's `CutPlayerAction`, `Poe2PlayerClips.LockWindows` (`lock`), `scripts/re/poe2/player_clips.py`
(`lock`). Tests: `ActionQueuePoe2Tests` (13, one a replay of logged inputs); `InstanceCombatPoe2Tests` and
`SpellsPoe2Tests` each changed one test. **Switch:**
`Game_POE2_ACTION_QUEUE`, on (`0` as before). **Data:** `data/poe2/player-clips.json` gains `"lock"` per clip; rerun
`player_clips.py` (without it the same-skill rule still applies, the rest answers at once and logs a gap).

**What the client does with a server `0x1c8` during an action: it cuts it, always.** The `0x1c8` case sets the action's
flag `0x8000` (`+0x142`); StartAction puts it in the queued slot (`+0x248`, `0x141e4dc00`) and runs the queue pass
`0x141e4ef20`. The pass's test `0x141e4e340` returns true at once for that flag (`test r15w, r15w; js` at
`0x141e4e3ed`, after only the dead and `+0x2a1` bit 2 gates), and the pass then ends the current action (Actor vtable
`+0x130` at `0x141e4f461`) and promotes the new one. The trace agrees: of 1,466 player `0x1c8` the client read, every one
became the current action at once (`current` true, `queued` false), including 16 Sparks over a Spark before its
contact and 19 over a dodge roll. The only waits in the pass are crossbow on crossbow (skill types `0x74` / `0x75`,
CrossbowSkill / CrossbowAmmoSkill; 0x141e955b0 takes the ActiveSkillType row + 1) and a Move refused during a roll.

**So the rule lives on the server, and it is the client's own for a local action** (the path a non-lockstep client
takes for its own input, which the server's Actor must agree with). For the use Q against the current action C,
`0x141e4e340` with the pass's arguments (`edx` 0, `r9b` 0):
- no action in progress: Q starts; within 30 ms of C's start (Actor `+0x41c` = 0.03 at the promotion `0x141e4f922`,
  counted down per frame `0x141e52a24`): Q waits;
- C's vtable `+0x3c0` (`0x141982cc0` in 1,212 of the 1,213 action vtables): Q a dodge roll (action type `0xed4c`) or of
  skill type CanCancelActions (`0xc8`, row 199), C neither, cancels C at once (`0x141e4e766`; its preconditions C
  `+0x270`, Positioned `+0x480` and Actor `+0x43c` were not traced);
- C's lock_cancelling windows (the clip's LockCancellingEventType events, hash `0xb566`, `time` to `end_time`): the
  action's vtable `+0x2a0` (`0x141986e80`, 953 vtables) is "the clip time is past the last window's start" (through
  `+0x2a8` = `0x141986ef0`; a clip without a window is always past it); `+0x290` (`0x141986ba0`, the base of the 786 with
  `0x141a49ce0`) is "cancellable": outside every window (the event's vtable `+0x48` gives its end), not before the first
  window with `cannot_cancel_skill_before_contact_point` (Stats `0x22e3`), never with `skill_cannot_be_interrupted`
  (`+0x260`, `0x1ac0`) or `skill_cannot_be_stunned` (`+0x270`, `0x1ac1`);
- Q without the press flag `0x0400` (a continuation) before the lock: waits (`0x141e4eba6`); C not cancellable: waits
  (`0x141e4eb1a`);
- C a dodge roll with `player_allow_dodge_roll_cancel` (`0x4e79`, Character.ot 1): Q starts unless it is a move or an
  interaction (`0x141e4eb3b`-`0x141e4eb88`);
- Q a move (action `0x2909`) or an interaction (`0xc266`: pickup, talk, chest): starts (`0x141e4e7e4`);
- Q the same skill as C: waits (`0x141e4ed3b`; also on every earlier path); C of type Travel (`0x4f`): waits;
- else Q starts before C's lock and waits after its start (`0x141e4ed77`, `sete` on `+0x2a0`).
A waiting Q is dropped once now passes its arrival + `action_allowed_queue_time_override_ms` (Stats `0x448f`; the dodge
roll 100, the grenades and crossbow ammo 1000) or 400 ms (`0x190`, `0x141e4efc5`-`0x141e4f02a`), except a move and a
channel (type Channel `0x30`, vtable `+0x300` `0x141989ae0`). A newer use replaces it (`0x141e4db61`-`0x141e4dc00`).
A direction move cancels C (`0x141e5e000`, against the facing) only when C's `+0x290` allows it (`0x141e5e3e6`).

Spark's clips (`spell_mortar/spark.atl`): `_01` 1000 ms, lock 300-700, contact 425; `_02` 750 ms, the same; `_03` 583 ms
lock 217-402; `_04` 500 ms lock 157-350. Live the event fired 291-302 ms into each cast (the `_01` clip at the client's
rate); the dodge roll's clip is locked 17-800 of 1000 ms.

**The 73.** Pairing each recorder Spark cast with the client's action by wall clock (the recorder's `utc_anchor_ms`,
9-37 ms apart): 64 got a `0x1c8`, 9 got none (refused). Of the 64, the client cut 53 before their contact (the next
`0x1c8` came first) and played 11 to their contact (391-401 ms in), sparks drawn, that the server never landed. In 8 of
the 11 the server had dated the cast to the end of a Spark less than 0.7 s before, and the next use (a pickup in 5,
Bone construct, Spark) dropped its late release after the client's contact; in 3 (434.317, 436.788, 617.386 of the
streams) the cast was not dated late, and what put its release past the next pickup or Spark is not in the recorder
(it keeps only `0x1a5`-`0x1ad`, not the `0x63` moves). Of the 386 released, 8 were cut by the client before contact
(server lands, nothing drawn): the next `0x1c8` (3 pickups, 2 Bone construct, 2 Spark, 1 dodge roll) came 359-396 ms
in, after the server's release (360 ms: the `_02` clip) but before the client's contact (392-401 ms: the `_01` clip;
the clip and duration the client asks for, "Hit timing from animation data"). All 8 came inside the client's lock
window (its event 293-309 ms in), where the rule below holds all of them but the roll.

**Built.**
- A use during the player's action goes through the rule above (`GateUse`, after the held continuations and the stun).
  Starting now, the use's own path ends the action (its `CancelAttack`, after the cost and cooldown checks: a refused use
  cuts nothing) and the new action starts now, not at the old one's end. Waiting, it gets no answer; `QueueTick` answers
  it, as if it came then, in the first frame the rule lets it start, and its `0x1c8` goes out then; past its queue time
  it is dropped. Its button let go while it waited (`0x1ac`, its `0x1ad`): one action, no hold.
- The current action (skill, start, end, the duration its clip was asked for) is noted from every player `0x1c8`
  (`NotePlayerAction`); the lock windows come from `player-clips.json` scaled like the contacts.
- A direction move against the facing within the lock keeps the action (`MoveKeepsAction`); one that cancels an action
  the client stands for now drops its casts not released yet too (the client never releases them).
- The dodge roll is an action of 1 s from its start for the rule (it sets no `_attackFreeAt`); a use that cuts it after
  its window ends its movement there (`EndRollForSprint`). A stun drops the waiting use (InterruptActionsForDuration
  `0x141e601a0` drops the queued actions, as `StunPlayer` notes).

**Replay** (the recorder's 0x1a5-0x1ad inputs of both streams into a session with the user's gems, no monsters, moves or
items; a client that starts each `0x1c8` at once and draws a cast when the next `0x1c8` comes after its contact):
before, 465 Spark casts, 383 drawn and landed, 20 drawn and never landed, 3 landed and not drawn, 58 landed more than
50 ms after the client's contact (up to 1.97 s); after, 413 casts, 403 drawn and landed, none drawn and not landed, 1
landed and not drawn (a held repeat dated back a frame, `HeldStartTime`, then a roll in that frame), none landed later
than the contact. Of 150 uses that waited (median 0.24 s, at most 0.42), 89 started, 34 were replaced by a newer use
and 27 (all Spark, of 250 Spark presses) were dropped for waiting over 400 ms. Live the clip mismatch above stays
(`_02` against `_01`).

**Not modelled.** The walk-up branch for a target over 20 cells away (`0x141e4ebff`-`0x141e4ed1c`), crossbow ammo, C
channelled (as before), the Actor timers `+0x420` (0.2 s, set at `0x141e4ee78`) and `+0x424` (from the Actor's state,
`0x142158577`; added to the queue time), taken as 0, a re-aim of the waiting use (the Player component's `+0x110` sets
its object), and the `+0x210`/`+0xe8` component test before the queue timeout (`0x141e4ef7e`; taken as passed for the
player). Actions without a clip key (BoneConstructPlayer) are gaps.

**To check live** (`Game_POE2_TRACE=1`, the hit-timing frida script, the recorder):
1. Click Spark about twice a cast: one `0x1c8` per cast, each at the end of the last; every cast's sparks hit and land
   (`hit_timing_report.py`: no cast drawn without a server hit); a click in the first ~0.3 s of a cast does nothing.
2. Spark, then Contagion at once (before ~0.28 s): Contagion cuts the cast, no sparks, no Spark damage. Contagion late in
   the cast: the sparks fly, Contagion follows at its end.
3. Spark then a pickup: early, the pickup cuts it; late, the sparks fly and the pickup follows.
4. Spark with a WASD key away from the aim in the middle of the cast: the cast completes, then the walk.

## Hit latency — frames as long as they last, the player's work at its time (2026-12-04)

Static RE of Steam build 26744644 (capstone, `scripts/re/poe2/fn.py`, `around.py`, `bytepat.py`) and the session of
2026-12-01 afternoon (`gateway-session-1201-afternoon.log`, `combat-client-20261201b.log`, the recorder
`logs/combat-20261201-141935/`; `scripts/re/poe2/hit_latency.py`). Code: `Poe2FrameClock.cs` (new),
`InstanceSessionPoe2.FrameSync.cs` (new: `PlayerDueAt`, `DueTick`, the player's scheduled entries), the Gateway's
`Program.Poe2Frames.cs` (new: the frame loop) and the read loop's flush in `Program.Poe2.cs`. Tests: `FrameSyncPoe2Tests`
(9). Switches `Game_POE2_PRECISE_FRAMES` and `Game_POE2_PLAYER_DUE`, both on. The whole write-up, with the tables, is
[Agents/docs/poe2-hit-latency.md](Agents/docs/poe2-hit-latency.md).

- **The client's frames.** Wire `0x2f8` (code `0x2f5`) sets world `+0x124` when read (intake `0x1421439a0` → world
  vtable `+0x178` = `0x140b2afc0`). Wire `0x2f7` (code `0x2f4`) queues a frame with the `+0x124` of that moment
  (`0x14181a300`, deque `+0x6b0`, count `+0x6d0`) behind a separator in the message vector `+0x6d8`. Each update
  (`0x14213fac0`) runs the queued frames its accumulator `+0x698` covers, each by its own length (`+0x3c0` →
  `0x14213fec0`: the frame's messages, then the objects advance), speeds up from one frame behind (1.01, 1.5, 2, 5)
  and caps the accumulator at the next frame's length or `+0x124` (`0x14213fdca`).
- **Measured.** The player's `0x1c8` sent in answer to a use (mid-frame) was applied a median 24 ms after it was sent,
  7 ms when sent just before a frame end (n 327 / 279); the difference is the wait for the next 33 ms beat (median 17).
  The player's releases, impacts and hits ran a median 15–17 ms after their time (up to 33; recorder due time against
  its host clock), because `Tick` ran on the beat. A cast was drawn 33 ms into its clip (applied at its frame's start)
  and its damage with the visible contact or a beat later.
- **Now.** Frames are as long as the time they cover; a client message's answers go in a 1 ms frame of their own,
  ended at once (`Poe2FrameClock.Flush`); the frame loop wakes for the player's due work (`PlayerDueAt`) and runs it
  alone (`DueTick`). The monsters stay on the beat (their leads are timed against its frames). Replayed on the session:
  the answers' transit 25 → 7 ms median.
- **To check live:** `hit_latency.py` on a new session against these numbers; the monsters' deferred damage in beat
  frames an answer shortened.

## Held skill and a direction move — the player put forward and back (2026-11-30)

Static RE of Steam build 26744644 and the live logs (`gateway.log` 18:13 on, `gateway-stun-session.log`,
`gateway-hitsync-session.log`, `gateway-hitfix-session.log`); unit tests, not tried live. Code: `NotePlayerActions`,
`MoveKeepsAction`, `UseDuringStun` in `InstanceSessionPoe2.HeldSkills.cs`, the `0x63` branch and the stun gate in
`InstanceSessionPoe2.cs`, `DirectionWalk.PauseUntil` / `SetCell`. Tests: six more in `HeldSkillsPoe2Tests`.

**The bug.** Holding Chaos Bolt and a WASD key at once, the player was put forward and then back.

**What the logs show** (the `0x63` cells are the client's own: the position patch is on).
- *Each `0x63` during a hold started the held skill again within 1–32 ms*: 18:16:03.597 → 03.603, 03.668, 03.768 (four
  `0x1c8` in 171 ms); stun session 17:08:41.286 → 41.383 (97 ms apart) → 41.745; 18:14:39.256 → 39.288; 18:16:01.477 →
  01.491; 18:17:29.934 → 29.964; 18:18:02.332 → 02.336. The `0x63` branch's `CancelAttack(dropCasts: false)` still
  dropped a wand bolt not yet released (`_attack`, projectile) and set `_attackFreeAt` to now, so `HeldTick` sent the
  next action at once. Each one restarted the cast in the client (no bolt left while steering).
- *The client stands while its cast plays, the key held*: 18:14:34.711–35.445 (one ground cast, no cut, 0.73 s, cell
  1241,532 unchanged), 18:16:01.477–02.257, 18:14:39.256–39.997, stun session 17:08:41.368–41.725, 17:15:00.432–00.951.
  The walk estimate walked meanwhile (37 or 73 cells/s).
- *So the next repeat put the player forward, and the next report back*: stun session 17:09:03.075 `0x1c8` from 643,548
  while the client reported 624,525 at 03.286, and the `0x1c8` at 03.295 from 624,525; 17:14:45.851 from 1311,560, the
  client at 1292,545 at 45.872, the `0x1c8` at 45.892 from 1292,545; 18:17:23.545 from 1166,645, 84 cells from the
  client's last report.

**The client.**
- *The from-cell is applied.* StartAction `0x141e4d4d0` keeps the `0x1c8` cell at Actor `+0x3bc` (`0x141e4dc1d`); when
  the queued action (`+0x248`) is promoted, `0x141e50030` puts a lockstep client (mode 2) there whenever it differs
  (`0x141e5008e`–`0x141e50144`); mode 1 only from 46 cells. No flag keeps the position; `0x80000000` would skip it but
  also becomes the action's `+0x180` (only the creation blob uses it, `0x142157e8a`). The server's cell must be the
  client's. (The client with `patch_position.py`, used live, takes it only from 46 cells: "The player's from-cell".)
- *A direction move during an action* (`0x64` → Actor `+0x400`, `0x141e5e000`): with an action in progress (`+0x2a0`
  bit 1), its vtable `+0x50` (`0x14197b260`: `can_perform_skill_while_moving` 0x473f and not
  `cannot_perform_skills_while_moving` 0x4b3d, Stats.datc64 row + 1) lets the walk go on beside it. Otherwise: if the
  skill has `active_skill_enable_movement_cancelling` (0x4e2e), or the direction points away from the facing (dot
  product < 0, `0x141e5e302`–`0x141e5e373`), the action is cancelled when its gates allow (`+0x420`, vtable `+0x290`,
  `0x141e5e379`–`0x141e5e40d`) and the player walks; else nothing happens. The direction stays, and each frame
  without a movement action the Actor tries it again (`0x141e516f8`–`0x141e5171b`): the walk starts when the action
  ends.
- *Walking beside an action is slowed*: the action's vtable `+0xe0` (`0x14198a400`) = 1 + `movement_speed_+%_final_
  while_performing_action` / 100 × (1 + `virtual_movement_speed_penalty_%_while_performing_action` / 100) into Actor
  `+0x440` → Positioned `+0x55c`; `+0xe8` (`0x14198a4d0`) the ramp per second; after `movement_speed_while_performing_
  action_locked_duration_%` of the action (`0x141e5249f` → `0x141e50570`) it ramps back to 1. Chaos Bolt's set: −70,
  160, 50. Not used yet (below).
- *Why the client stands with Chaos Bolt*: the wand's Chaos Bolt record (`Poe2StartingSkills.Granted`) carries no stats,
  and the action's stats come from the record (`0x141980e30`), so `+0x50` is false. The live stand-stills fit: forward
  moves wait; 18:17:29.934 (against the facing) walked at full speed through four `0x1c8`.

**Built.**
- Each player `0x1c8` the server sends (`NotePlayerActions`, on every answer and frame): the walk estimate takes its
  from-cell, keeping the direction (`DirectionWalk.SetCell`), and, for a skill whose record lacks
  `can_perform_skill_while_moving`, pauses until the action ends (`PauseUntil(_attackFreeAt)`); the facing is the
  `0x1c8` aim minus the from-cell.
- A `0x63` during such an action, not against its facing (or a stop): the action and the hold go on, nothing is sent
  but the `0x64`; the estimate stands until the action ends, then walks the stored direction. The next repeat's
  from-cell is the standing cell. Against the facing: as before (the action dropped, a melee hold ended), and the walk
  goes now. A melee attack still walking into reach keeps the older rule.
- *A press during a heavy stun or a freeze* (live `gateway.log` 18:32:16.453: Chaos Bolt on `0x1086` pressed during the
  stun of 15.252–17.264, held to 18.464, never answered): it becomes the hold (`UseDuringStun`), so its first action
  starts when the stun ends and the next ones while the button is held; a release before then starts nothing. Sent at
  once, the `0x1c8` would wait in the queued slot behind the stun, where an action older than
  `action_allowed_queue_time_override_ms` (400 ms when 0, `0x141e4efc5`–`0x141e4f02a`) is dropped.

**Not settled.**
- Whether the Actor's stats include the GrantedEffectStatSets flags from the data as well as the record: the stand-
  stills say no for the wand's Chaos Bolt. Sending `can_perform_skill_while_moving` in the record would let the player
  walk while casting, as PoE2 does, and then the estimate must walk at the action's factor (above); not done.
- The backward cancel's gates (`+0x420`, vtable `+0x290`/`+0x300`): 17:08:41.368 and 18:16:01.477 pointed away from the
  facing and did not move, both against walls.
- What the client's input does with a press during the stun beyond sending it (the server never answered one).

**To check live** (`Game_POE2_TRACE=1`, the position patch on):
1. Hold Chaos Bolt on a monster and hold a key towards it: one `0x1c8` per cast (none right after a `0x63`), each from the
   cell of the last `0x63`; the player stands until the release, then walks; no jump.
2. The same with a key away from the monster: note whether the player walks (and whether bolts leave).
3. Get heavy-stunned, then press Chaos Bolt on a monster and keep holding: a `0x1c8` within a frame of the stun's end
   (the lone `0x1d3`), then one per cast.

## Dodge roll — the server's `0x1c8`, the roll's distance and the walk estimate (2026-11-30)

Static RE of Steam build 26744644 (capstone with `scripts/re/poe2/pe2.py`, `fn.py`, `around.py`, `callers.py`, `xref.py`,
`bytepat.py`; the action class found from its lambda's RTTI `.?AV<lambda_1>@?1??OnStartAction@DodgeRoll@Actions@@MEAAXXZ@`)
and the data; unit tests, not tried live. Code: `InstanceSessionPoe2.Dodge.cs` (new), the roll's record stats in
`Poe2StartingSkills.For`, hooks in `InstanceSessionPoe2.cs` (`RollTick` first in `Handle` and `Tick`, the use branch
after `HandleHeld`, the `0x63` branch, `HeldTick`), `EndRollForSprint` in `.Sprint.cs`, `DirectionWalk.Direction`. Tests:
`DodgeRollPoe2Tests` (9); four older tests changed (the roll used to get no answer).

**The bug.** Space never rolled; holding it sprinted. The client sends `02E60001` (the roll key), `01A5 00 00000103 0400
FF 00 <i32 x> <i32 y>` (the roll's skill `0x103`, the press flag `0x0400`, options 0, no target, the cursor's cell
relative to the player), `01A8 … 00000103` re-aims while the key is held, `01AC00`, `02E60000`
(`gateway-sprintbug-session.log` 17:32:01.885–01.996, 17:32:10.553–10.709). The server answered nothing.

**Why.** This client runs in lockstep (`[+0x1a0]+0x669` == 2): the press builder `0x14211ef20` skips its local Player
component call, so the client starts no action by itself ("Held retarget"). An action starts only from the server's
S→C `0x1c8` (Actor handler `0x142159130`: the message's target cell at `+0x24` goes to action `+0x150` through
`0x141988600`, the from-cell at `+0x2c` to StartAction `0x141e4d4d0`). The roll got none.

**The roll's action** (ActionTypes DodgeRoll `0xed4c`; vtable **`0x14343d450`**, copy constructor `0x141ab5a40`,
0x478 bytes):
- *OnStartAction* `0x141ab5b40` (vtable `+0x1a0`): works out the distance (`0x141ab6890`), creates a movement controller
  (0xb8 bytes, vtables `0x14346a178` / `0x143469ea0` / `0x14346ae38`; action `+0x430`, listener type 8 in `+0x2e8`) and
  starts it (`0x141b9a610`) with {distance, `dodge_roll_additional_pathfinder_pushiness_modifier` (`0x5121`),
  `dodge_roll_phasing_without_visual` (`0x478c`), flags 0, 1, 1, 1, 1}.
- *The distance* `0x141ab6890`: action `+0x45c` = (int)(`dodge_roll_travel_distance` (`0x57fa`) ×
  √(1 + `movement_velocity_+permyriad` (`0xec`) / 10000)) (`sqrtss` `0x14020d650`, `cvttss2si`), both from the
  action's stats (`0x141980e30` → skill `+0x170`). The client's stat calculator makes `0x57fa` =
  `dodge_roll_base_travel_distance` (`0x457d`) + `…_if_dodge_rolled_recently` (`0x57fb`) or `…_if_not_…` (`0x57fc`) +
  `…_while_surrounded` (`0x5b29`) (`0x1423c0870`, registered at `0x1400e3fc0`). The skill's stats object (vtable
  `0x143595e50`, built by the record reader `0x1421991a0` at `0x1421998be`) is the record's list over a parent: the
  hand's item stats for a skill with a hand source byte, else the owner's (`0x1421997ef`), so `0xec` is the player's.
- *The data.* GrantedEffects 25 DodgeRollPlayer (CastTime 750, StatSet 1634); GEPL 899: no cooldown, no stored uses,
  CooldownGroup 67, no cost; GrantedEffectStatSets 1634 ConstantStats `action_allowed_queue_time_override_ms` 100,
  **`dodge_roll_base_travel_distance` 46**, the pushiness 5, `dodge_roll_stun_threshold_+%_final` 100,
  `active_skill_override_turn_duration_ms` 200; its ImplicitStats include
  `action_attack_or_cast_time_uses_animation_length` and `dynamic_target_updating_prioritises_movement_vector`. Every
  roll clip in `Art/Models/CharactersFour/Animations/BaseDodgeRoll/OneRig.amd` (`dodge_*_01`; Character.act `DodgeRoll =
  "dodge_roll_*_01"`) is 1000 ms with 500 units of root motion = 46 cells (250/23 units a cell); the `_moving` and
  `_sprinting` clips 580–639 units, the `_bwd` ones −500.
- *Without a travel distance the roll does not move*: the controller's start `0x141b9a810` logs "Trying to do
  pathfinding action movement with base travel distance <= 0" (`0x14346b110`) and returns (`0x141b9abc4`). Our record
  carried no stats.
- *The direction* (`0x141b9a610`): when the Actor has a direction walk (`+0x400`/`+0x404`, from the `0x64` echo) and the
  controller's flag `+0x5e` (always 1 for the roll), the walk's direction; else from the player's cell (Positioned
  `+0x444`/`+0x448`) towards the action's target cell (`+0x150`, the `0x1c8`'s target); the same cell: the facing
  `+0x44c`. `+0x3f` (a backward roll, `DodgeRollBack`) when the angle is π/2 or more off the facing.
- *The end cell* (`0x141b9ba60`): the from-cell + the direction × max(distance, 10) cells (`0x1401528b0`; the vector
  (0, −d) turned by the angle in `0x1421a6b50`), then the pathfinder's last node (`0x141edeb10`); no path: the from-cell.
- *The speed* (`0x141b9bfe0`): the distance left (`0x141b9b7e0`: the distance × (1 − progress)) over the animation's time
  left ((`+0x1bc` − `+0x1b8`) / rate − `+0x1a4` / rate); Positioned moves the player (`0x141df09d0`).
- *Re-aims*: the action's vtable `+0x128` is the no-op `0x14010c9b0`, so a `0x1a8` (Actor `+0x128` `0x141e69710`) changes
  nothing; the end cell is fixed at the start (`+0x3d`).
- *Moves*: a direction move never cancels the roll (`0x141e5e000` jumps past the cancel for `0xed4c` at `0x141e5e388`),
  and StartAction refuses a Move (`+0x120` == `0x2909`) while the roll plays (`0x141e4d5e7`–`0x141e4d5fc`).
- *Cancelling the roll*: with `player_allow_dodge_roll_cancel` (`0x4e79`, Character.ot 1) the Actor lets a queued action
  cut the roll in a window of its animation (event `0xb566`; `0x141e4eb3b`–`0x141e4eb88`, `0x141e4f981`–`0x141e4fa20`).
- *The sprint chain*: the roll's event handler (vtable `+0x200`, `0x141ab6010`) on `sprint_start` (event `0xb91f`), when
  `0x141b857c0` allows it (the player's `cannot_sprint` `0x596b` 0, Actor `+0x916` 0, `+0x2a2` bit `0x20`, `+0x915`),
  adds the sprint listener (type `0x15`, `0x141ab6920`), switches to `DodgeRollSprint` and re-targets the controller
  (`0x141b9b5c0`); with `dodge_roll_use_additive_move_anim` (`0x5f2f`) and a direction it plays `DodgeRollMoveCancel`.

**Built.**
- The roll's `0x1a5` is answered with its `0x1c8`: from the walk estimate's cell, target that cell + the use's cell,
  skill `0x103`, the use's flags, no target object, sequence `0xffff`. It replaces the action in progress (its pending
  hit is dropped).
- The roll's record carries `dodge_roll_base_travel_distance` and `dodge_roll_travel_distance`, 46.
- The server estimates a 1 s roll using the player's movement speed, including the sprint's +5000 while sprinting.
  It starts in the walk direction when moving, otherwise towards the aim or the last action's facing. The estimate
  checks every crossed cell, diagonal corners, quest gates and checkpoints. A reported cell can correct the estimate
  during a roll if the path to it is clear.
- **WASD steering.** Hold a movement key, tap Space and change direction during the roll. The server bends the
  remaining distance up to 30° either side of the launch direction. That limit is an initial tuning choice.
  The `0x63` message identifies directions only, so the server recognises axis and diagonal movement as WASD.
  A stationary launch, a cursor re-aim, a release or a reversal keeps the current trajectory. The usual `0x64`
  echo carries the input. Walking resumes in the full requested direction when the roll finishes.
- A held skill's next action waits for the roll's end. A roll pressed during a roll gets no answer unless it comes in
  the roll's last 100 ms (the queued slot drops the roll's action after its `action_allowed_queue_time_override_ms`,
  read at `0x141e4efc5`); then it starts at once, from the player's cell then. Queued for the first roll's end with its
  predicted end cell, chained rolls threw the player back whenever the client's roll had ended elsewhere.
- A roll blocked on its straight line goes round by the client's path search (`Poe2Pathfinder.Find`, `RollPath`), as far
  as the roll's distance. Stopped at the wall, the next roll started cells away from the client's player. Monster bodies
  in the way are not modelled.
- The sprint (wave 43) is unchanged; when it starts at the roll's `sprint_start` (0.5 s) the estimate ends the roll's
  movement there and walks on in the direction at the sprint's speed (our model of the re-targeted controller).

**Not settled** (the live checks below).
- The roll's play rate (we take 1.0 s: the clip's length, `action_attack_or_cast_time_uses_animation_length`) and
  whether the movement is linear; chained rolls along walls and through monsters.
- What the controller does after the sprint chain (`0x141b9b5c0`; the `_sprinting` clips' 639 units).
- A skill used during the roll: a server `0x1c8` is never queued by the client (flag `0x8000`, "The action queue"); the
  action queue now holds the use until the roll's lock window ends (`dodge_roll_*_01`: 17-800 ms of 1000) and sends its
  `0x1c8` then; a move or a pickup waits for the roll's end. Where the player stands when that action starts (the roll
  cut at 0.8 s) against the walk estimate is not checked.
- Avoiding hits: the dodge window is the timeline's `ActiveDodgeEventType` 0–0.5285 s; 279 GrantedEffectStatSets carry
  `base_skill_can_be_avoided_by_dodge_roll` (Stats row 18274), 28 `base_skill_cannot_be_avoided_by_dodge_roll_or_
  blocked`. The server's rule is not in the client and the monsters' hit code belongs to another change, so no hit is
  avoided yet.

**To check live** (`Game_POE2_TRACE=1`, `scripts/re/poe2/track_player.py`):
1. Stand, put the cursor away from the player, tap Space: the log shows `0x1a5 … 00000103` then `=> 0x1c8` with skill
   `0x103`; the character rolls about 46 cells towards the cursor in about 1 s and stands at the end. Walk off: the
   `0x64` echo is at that cell and the player does not jump back. If the roll plays without moving, the record's `0x57fa`
   is not read (the client logs "base travel distance <= 0").
2. Walk with WASD and tap Space with the cursor elsewhere. Keep D held, then add W halfway through the roll.
   Compare the visible turn and the next reported cell with the estimate in `DodgeSteeringPoe2Tests`. The client's
   response and turn limit still need live comparison. Repeat near a wall and check for a snap on landing.
3. Roll into a wall: note where the client stops against the server's cut.
4. Hold Space while walking: the roll, then at about 0.5 s the sprint (`0x1d3` with `is_sprinting`); compare the cell
   reached 1 s later with the echoes (a gap means the controller goes on rolling after `sprint_start`).
5. Tap Space twice 0.2 s apart: one roll; 0.95 s apart: two rolls back to back.
6. Roll, then click a monster at once: the punch's `0x1c8` from-cell against where the client stands when it swings.
7. Boots with movement speed: the roll lengthens by √(1 + increase).

## The player's from-cell — the walk estimate's drift measured (2026-11-30)

Static RE of Steam build 26744644 and today's live logs (`logs/gateway*.log`, `Game_POE2_TRACE=1`, the client patched
by `patch_position.py`); unit tests, not yet tried live. Code: `scripts/re/poe2/position_drift.py`,
`InstanceSessionPoe2.Loot.cs` (`PickupReach`), `HoldWalk` in `InstanceSessionPoe2.Stun.cs` (the stun and the freeze),
the `0x63` branch of `InstanceSessionPoe2.cs`, the Gateway's `0x1dd` log line. Tests: `LootPoe2Tests` (two),
`StunPoe2Tests` (two).

**The report.** The player was "snapped" while fighting. Each player `0x1c8` carries the server's cell of the player
(the from-cell, from `DirectionWalk`), the client sends its own cell only in `0x63` (a direction change or a stop), and
the estimate in between drifts: e.g. `gateway-contagionfix-session.log` 18:55:06.759, from (996, 880), the client's
`0x63` 66 ms later at (1007, 892).

**What the client does with the from-cell** (the `0x1c8` case of the world handler, `0x142159130`):
- A `0x1c8` with a sequence (not `0xffff`) for an actor with predicted actions (`+0x250`) confirms the client's own
  action: no new action, the actor is put on the cell only from 92 cells (`0x844` × 4 = `0x2110`, `0x1421594c0`–
  `0x142159534` → `0x141de86b0`). The server's `0xffff` takes the other path.
- Otherwise the action is built (`0x141e97870`), the from-cell goes to the action's `+0x180` (`0x1421596c3`) and through
  StartAction (`0x141e4d4d0`) to Actor `+0x3bc` (`0x141e4dc24`); the only reader of `+0x3bc` is the promotion
  `0x141e50030`. There `0x80000000` skips the placement in every mode (`0x141e50054`); the creation blob uses it
  (`0x142157e8a`), with the action's `+0x180` set to the actor's own cell (`0x142157e6a`–`0x142157e83`). Sent in a
  `0x1c8`, `+0x180` would get `0x80000000` too; its readers are not mapped, so it is not used.
- Lockstep (mode 2) places the actor whenever the cell differs (`0x141e5007e`–`0x141e500a0`, then `0x141e500fb`–
  `0x141e50144` → `0x141de8e70`); mode 1 only from 46 cells (squared distance `0x844`, `0x141e500c8`–`0x141e500f6`).
  `patch_position.py`'s "action" sites (`0x141e5007e` `75 2b` → `eb 2b`, `0x141e500c2` NOPs) make every mode take the
  46-cell rule. `PathOfExileSteam_le2.exe` (the live client) has all four patches (`patch_position.py --check`).
- *So with the live client an offset under 46 cells moves nothing.* The logs agree. Of 15 casts 5 or more cells off
  while the client stood (`scripts/re/poe2/position_drift.py`'s classes, read one by one): 8 times its next `0x63` was
  in the cell it stood in (±2); 6 times it had walked into the target's range by itself and ended 10–26 cells from
  the from-cell; once (an NPC) it walked to about where the estimate had it. Of 10 walking casts 6 to 31 cells off, the
  client's stop (sent one client frame after the `0x1c8`, 12–24 ms, when the action starts) was at its own cell each
  time, not the from-cell (an 11th, 18:17:23.545, stopped on the from-cell: there the estimate was right and the
  interpolation, across a dodge roll, wrong). The two other cited cases were not drift:
  18:54:23–48 is eight deaths and resurrects at (1178, 897) (`0x6c` → `0x1dd`), after the client's last `0x63`.

**The tool.** `position_drift.py` (HANDOFF-POE2.md, live test step 8) decodes every `0x63` and player `0x1c8` and the
player's teleports (the Gateway now logs `0x1dd teleport <object> x,y`; older logs: a bare `0x1dd` within 50 ms of a
resurrect or a checkpoint travel). Today's logs (19 files, one a copy), 336 casts with a known client cell:

| client | casts | median | p90 | max | ≥ 5 | ≥ 10 | ≥ 46 |
|---|---|---|---|---|---|---|---|
| standing (the next report agrees) | 252 | 0 | 0 | 43 | 13 | 10 | 0 |
| walking (interpolated) | 84 | 1.4 | 9.6 | 31.5 | 16 | 8 | 0 |
| moved alone (lower bound) | 407 | 0 | 2.0 | 28 | 31 | 23 | 0 |

The causes, read in the logs at each offset of 5 or more:
- *Pickups* (interaction `0x2000c266` on a ground item): the largest standing offsets (11–43 cells) and the only
  from-cells of 46 or more today (69, `gateway-contagion-crash2.log` 18:16:07.604, on an older build). The estimate
  walked to 2 cells from the item; the client does not walk within 20 cells (fixed below).
- *Walking into a pack or along a wall*: 19:02:49.264 (`gateway-stunfix-session.log`), 34 cells walked by the estimate
  in 0.66 s, 9 by the client in 1.05 s. The player blocks and is blocked (`Character.ot` Positioned `blocking = true`,
  `base_pushiness = 30`); the estimate ignores bodies. Not done.
- *The dodge roll* (`0x1a5` `0x103`): the client stands or rolls while the estimate walks (17:26:15.387, 17:09:03.075,
  19:02:46.376). The dodge roll's own work.
- *An action's end*: 18:55:06.759 and 18:47:49.829, the client still in an action the server had ended (its walk 0.2 s
  later than the estimate's).
- *NPC talk*: 17:26:07 (`gateway-hitfix-session.log`), 26 cells (`TalkReach` 6 is ours; the client's rule is below).

**Speed.** `Character.ot` `Pathfinding { base_speed = 37 }` is the player's base (Positioned `+0x550`); the speed
(`0x141dda660`) is base × (1 + max(`0xec`, −10000) / 10000) × (1 + `0xc39` / 100) × `+0x55c`, capped by `0x44a`.
`Game_POE2_MOVE_SPEED=100` only adds `base_movement_velocity_+%` 100 to the sheet, which goes to the client as `0xec`
10000 (×2.0) and to the estimate as ×2.0: the same factor. Measured between `0x63` reports with no action between them
(333 spans of 66–82 cells/s, least squares of distance on time): 73.1 cells/s with an intercept of −0.3 cells; the
estimate walks 74 (1.2 % fast, under a cell a second). Not changed.

**When the client sends `0x63`**: the input (`0x140175b80`) calls the sender `0x142122ea0` every frame with the WASD or
mouse direction (`+0x440`) or 0, 0; the sender rounds it and sends only a change (`0x142122f32`–`0x142122f40`). So a held
direction is reported once, and the stop when an action starts (the input sees the action) comes one frame after the
`0x1c8`. The server cannot wait for that stop before answering: it follows the answer.

**The interaction distance** (`0x14198e180`, the target's): a target with the WorldItem component 20 cells
(`0x14198e1fb`), kinds 2 and 3 its Positioned `+0x1f8` + 30, any other `+0x1f8` + 13 (`0x14198e202`–`0x14198e210`); the
target's InteractionAction override (`+0x1da`, `+0x1db` for kinds 2 and 3) raises it unless it ignores the minimum
(`+0x1d8`, `0x14198e233`–`0x14198e255`). WorldItem.ot has no override. Live: 8 walks to an item stopped 19.4–19.9 cells
from it, and items 11–17.9 cells away were taken with no step.

**Built.**
- *Pickup reach 20* (`PickupReach`, was 2 with a slack of 5): the estimate walks only what the client walks, max(0,
  distance − 20), and takes the item on arrival.
- *A stun or a freeze holds the walk* (`HoldWalk`) instead of placing the estimate standing: InterruptActionsForDuration
  (`0x141e601a0`) leaves the stored direction (Actor `+0x400`), which the Actor tries again each frame it has no action
  (`0x141e516f8`–`0x141e5171b`), so the client walks on when the stun ends with no new `0x63`. A `0x63` during the stun
  turns the walk but no longer ends the hold; a cleansed freeze ends it.

**After.** The same logs with the pickup rule applied to the from-cells that came from a pickup approach (a model of
the fix; it changes 12 from-cells): known cells ≥ 5 from 29 to 27, ≥ 10 from 18 to 16, max 43 → 33;
with the moved-alone lower bounds, ≥ 5 from 60 to 53, ≥ 10 from 41 to 33, p90 3.0 → 2.3. The stun hold cannot be
replayed from the logs (no walking stun among the offsets). Live, after the next session: `position_drift.py` on its
log.

**Not done.** Bodies blocking the estimate; the NPC and chest reach (`+0x1f8` not mapped); the action-end timing of
skills like `0x114`; the client's 1.2 % slower walk.

## Hit timing tool — the client's own hit frame against our `0x1cd` (2026-11-30)

A measuring tool, static work on Steam build 26744644; not yet run live. The server's hit times so far were taken
from the game data (wave "A later client", *Hit timing*: `contactMs`, the middle of the Melee clips' trails, averaged)
and checked by eye. This measures them in the running client instead, on one clock: when the client's own animation
fires the action's gameplay event (its "contact"), and when the client plays our `0x1cd`. Code:
`scripts/re/frida/poe2-hit-timing.js`, `scripts/re/poe2/hit_timing_report.py` (self-check
`test_hit_timing_report.py`), and the Gateway's `0x1cd` log line (`=> 0x1cd hit <attacker> <hex body>`). How to run
it: HANDOFF-POE2.md, "Running a live test", step 6.

**The client file.** Frida attaches to `PathOfExileSteam_le2.exe`, the patched copy. Against `PathOfExileSteam.exe`
(sha256 `dfc10ef7…`), same size and sections, `.text` differs in 15 bytes only, the three patch sites: `0x141e5007e`,
`0x141e500c2`–`c7`, `0x142122ff7`–`f8` and `0x142159271`–`76`. No hooked prologue is among them; the script compares
32 (48) bytes at every hook and refuses another build.

**The hooks** (all functions start in `.pdata`):
- *`0x142159130`, the Actor message handler* `(actor, message)`, id at message `+8`. `0x1c8` is its `je 0x14215949a`
  at `0x142159167`; `0x1cd` is the jump table's entry 4 (bytes at `0x14215af28`, offsets at `0x14215aedc`) →
  `0x14215a7c3`, which calls `0x141e56ae0(actor, message + 0x20)`. The tool logs the read of each `0x1c8` (object
  `+0x10`, skill id u32 `+0x34`, sequence u16 `+0x38`) and `0x1cd`.
- *`0x141e4d4d0`, StartAction* `(actor, &action, &cell)`. The `0x1c8` case calls it at `0x142159745` (return
  `0x14215974a`, the tool's "net"); the client's own skill use at `0x141e4e2f6` ("local"); the Actor's state reader
  at `0x142157eaf`. It returns `al` = 1 when it takes the action (`0x141e4dc6c`), 0 when it refuses (`0x141e4dc84`).
  It moves the new action into the queued slot (Actor `+0x248`, `0x141e4dc00`) and processes the queue
  (`0x141e4ef20`), so the action is either current at return (Actor `+0x238`) or waits. The action: id u16 `+0x120`
  (the low half of the skill's id; `0x2909` Move), sequence u16 `+0x122` (the `0x1c8`'s `+0x38`, `0x142159689`),
  flags `+0x142` (`0x8000` set by the `0x1c8` case), the skill `+0xf8` (its `+0x40` is the skill id, as in wave 26's
  weapon check).
- *`0x141e66040`, the Actor's PlayAnimation* `(actor, params)`. It writes the row it plays into Actor `+0x380`
  (`0x141e66b54`); `0x440` (1088, the row count of Animation.datc64) is "none" (`0x141e66160`). Params `+0` is the
  row asked for.
- *`0x141e5b190`, the Actor's animation-event listener.* The Actor's sub-object at `+0x160` has the vtable
  `0x1433b7d48`; its `+0x80` is the thunk `0x1416ea370` → `0x141e5b190(Actor + 0x160, ?, layer, event)`, and its `+0x88`
  is `0x1416ea3c0` → `0x141e5b410`, the same for layer `0xa` (`[layer + 0x4c] == 0xa`, `0x141e5b441`), which routes on
  Actor `+0x398` instead of `+0x380`. For the event kinds of the mask `0x7ffefffc0001` (0, and 18 to 46 but 32) it
  calls the current action's vtable `+0x200` with the event (`0x141e5b23a`; the action's own reaction to its
  animation), then `0x141e5b860(actor, Actor +0x380, layer, event)`. That function looks the event up in the Actor
  type's (`+0x450`) table `+0x150` by animation row, then by the event's name hash: the table the `.ot` parser
  `0x141e477a0` builds from handler names `on_animation_event_<event>_for_<animation>` (the event through the hash
  `0x141d493e0`, the animation through `0x141e47500`, a lookup of Animation.datc64 by Id over 0x6a-byte rows, which is
  that table's row size). So it is the moment the client fires a clip's event for the action that plays it.
- *The event object* (constructor `0x141d49310`; `.ao` reader `0x141d4d660`): kind u32 `+8`, time in the clip f32
  `+0xc` (`0x141d4edc4`), name std::string `+0x18`, name hash u16 `+0x38` (`0x141d49370`). The hash is FNV-1 from 0
  (`h = h × 0x1000193 ^ byte`, up to a `#`), folded `(h >> 16 ^ h) | 0x8000`. Checked: the `.ao` reader's switch
  (`0x141d4ebf0`) on the hash has `start_face` `0xb091`, `end_face` `0x9d15`, `move` `0xa175`, `poise` `0xa0cb`,
  `melee_trail` `0xce65` (kind `0x22`), `start_target_update` `0xffa0`, `subobject_collidable` `0xc1fa`, the names the
  `.ao` files have (385 cached files: 5711 `contact`, 105 `melee_trail` events). `contact` is `0x9b8d`, the constant of
  143 sites in the action classes (`0x1413dcecb`: `mov r8d, 0x9b8d; call 0x141d476e0`, the clip's event by name,
  whose time the action keeps).
- *`0x141e56ae0`, the action hit* `(actor, hit)`: hit `+0x98` (the kind's bit 0) applies it now; otherwise it waits in
  Actor `+0x288` (0xe0-byte entries) for its action. Now: the action of sequence `+0x90` (and `+0x92`) among Actor
  `+0x270`, else the current `+0x238` or `+0x240`; the target is `0x141e80670(id +0x94)`; then the Actor vtable `+0x318`.
- *`0x141e58fa0`, ProcessDamagePackageInternal* `(attacker actor, hit, target entity, ?, action)`: the slot `+0x318` of
  the Actor vtables `0x1434f0bc8` and `0x14351fde0` (ClientActor). The fifth argument is the action (`0x141e56c1a`).
  This is when our hit plays, queued or not; the attacker is the Actor it is called on, in both directions.
- Ids: the entity is Actor `+8`, its id `+0x88` (`0x1421597e1` compares a message's object id with it).

**Timing.** Every record has `t`, QueryPerformanceCounter in µs, read in the hook, and `now`, the wall clock in ms
for the Gateway's log. The report pairs by the action's pointer: the contact is the first event of the wanted names
fired while that action is current; our hit is the hit whose fifth argument is that action (else the attacker's
first hit without one before its next action). Both are ms after the action began (StartAction when it was current
at once, else the first record that sees it current). It also gives the playback rate at the contact (the event's
clip time over the ms since PlayAnimation), and with the Gateway log the server's own `0x1c8` → `0x1cd` and the
`0x1c8`'s transit (same machine, wall clocks).

**To settle on the first live run.**
- The type path (entity `+8` → `+8`, a std::wstring) is read on trust and kept only when it starts with `Metadata/`;
  monsters are named from the Gateway's spawn lines anyway, and the player by its own (local) actions.
- The skill id read through the action's `+0xf8` is inferred (`0x141e4d5db`, `0x141e5babf` read the action's skill
  there); the action id `+0x120` is logged beside it.
- Which event names the monsters' melee clips fire through the listener (the `.ao` data says `melee_trail`, no
  `contact`), and whether the layer `0xa` listener repeats an event of the main one.
- Whether the first PlayAnimation after a StartAction is the action's own.
- The tracer's cost: every Actor message and every gameplay animation event goes through JavaScript.

## Contagion crash — the buff implementation list, the crash catcher and the skill audit (2026-11-30)

Static work on Steam build 26744644 against two live crashes. Code: `InstanceBuffsPoe2.AddBuff` (`data`),
`Poe2Buffs.Buff` (`Implementation`, `List`, `Sendable`), `InstanceSessionPoe2.ApplyBuff` / `RemoveBuffNow` /
`ForgetBuffs` / `RemoveWorldObject` (SkillEngine.cs), `SpellInfect` / `ContagionDebuffData` (Spells.cs), the corpse
and minion removals (Minions.cs, MinionSkills.cs); `scripts/re/poe2/buff_impls.py` (new), `buffs.py` (two fields);
`scripts/re/frida/poe2-crash.js` (new). Tests: `BuffMessagesPoe2Tests` (7). **Data:** `data/poe2/buffs.json` was
regenerated: every row gains `implementation` and `list`; the other fields are unchanged (3218 rows compared). A
buffs.json without `list` sends no buff at all (the Gateway says so at start): rerun `buffs.py` with `POE2_EXE` set.

**The crashes.** Both times the client stopped sending right after the server's first `0x1eb` for Contagion, and the
connection dropped some 9 s later (the crash dump):
- `logs\gateway-stun-session.log`: the cast `01A5 … 0114 …` at 17:06:24.298, the client's ticks (`0x1c`) every 100 ms
  up to 24.926, two `0x1eb` at 24.981 (the two monsters in the area), then nothing from the client; the disconnect at
  33.515.
- `logs\gateway-contagion-crash2.log`: the cast at 18:18:04.792, its release, the client's last tick at 05.469, fourteen
  `0x1eb` at 05.478 (fourteen monsters), nothing from the client after; the burst of `0x1ec` at 18:18:10.488 is the
  server ending those buffs 5 s later for a client already gone; the disconnect at 18:18:16.153.
- `logs\hit-timing-session1.log` (the same session): the last event is a monster hit at `now` 1796080685448, which on
  the Gateway's clock (monster-trace 1796076383062 = 17:06:23.062) is 18:18:05.448, 30 ms before the `0x1eb` burst;
  then `{"detached": …, "reason": "process-terminated"}`.

**The cause, in the client.**
1. The world handler `0x142143b00` sends `0x1eb`–`0x1ed` to the Buffs component (jump table at `0x14214544e`, case
   `0x1421454c1`: getter `0x1401553e0` "Buffs", handler `0x141dc2990`). A new instance goes `0x141d806f0` (the
   message's fields into a buff description; the trailing list from the message's `+0x90` to `+0x80`), `0x141dd0ca0`
   → `0x141d7f180` (the buff object, 0x1d8 bytes; the list to its `+0xa0`) and `0x141dc3180` (the add).
2. `0x141dc3180` hashes the row's Implementation string (BuffDefinitions `+0x74`, FNV-1a over the UTF-16 bytes), looks
   it up in the registry `0x141d7f070` and calls the entry's `+0x30` factory with the buff. ContagionDebuff
   (row 499) is registered at `0x1416625e0` with the factory `0x1416675e0` → `0x14166be30`.
3. `0x14166be30` reads `mov ecx, [rax + 8]` (`0x14166beb0`) and `mov ecx, [rax + 0x10]` (`0x14166bebd`) with
   `rax` = the buff's `+0xa0`: elements 2 and 4 of the list, no bound check. The server sent the list empty (count 0),
   so `rax` is the empty vector's null begin: a read of address 8, the client dies inside the `0x1eb` it was reading.
   Nothing else in the candidate list explains a crash at the first `0x1eb`: the layout matches the reader (row 499
   has no `+0xfe` u16 and `IsRecovery` false, so no values), the instance ids are new, the monsters exist and have
   Buffs. The removal path is safe as well: `0x141dc3430` (`0x1ec`) searches the instance and returns when it has
   none, and the world handler drops a message for an object it does not have (`0x141e80670` finds none).

**What ContagionDebuff reads** (the object `0x14166be30`, vtables `0x1433dffd8` and `0x1433e0390`; 8 u32s):
- [0]: the distance of its spread query on the dead monster (`0x142019890`: a square of that many grid cells round the
  monster's cell, plus a world value, walked by `0x14201a770`), passed by the Life listener (`0x142019780`, added to
  the Life component's `+0x50` list by the constructor; with its flag set, so the corpse effect below plays) and the
  Actor listener (`0x1420197a0`, flag clear) to `0x1418af930`. That the Life event is the death is inferred.
- [2] → `+0x1c` (no reader found); [4] → `+0x18`: when not 0 the object also registers on the Actor's `+0x648` event
  list and `0x1420197d0` fires it when a value computed from the buff's skill (`0x1419a7c20`, `0x1404ff0d0`) is under it.
- [5]: a MiscAnimated HASH32 (`0x1423f5da0`, the table's hash map; MiscAnimated is loaded through `0x1401d59d0`), the
  effect `0x141f20470` spawns on the corpse with a random rotation; when that row is InvisibleMiscAnimated, [7] is a
  MiscEffectPacks row (`0x140bd12f0`, rows of 0x36 bytes) played on the monster instead.
- [1], [3], [6] are not read. MiscAnimated has the default art's spread effect as `ContagionSpread` (row 716,
  `contagion_sml.ao`, HASH32 4263802907) and each microtransaction's own (`ContagionSpreadArcane` …).

**Every implementation.** `buff_impls.py` lists the client's 198 registrations (`0x141d84680`, with the three helpers
that take the name in `rcx`, e.g. `0x141661570`) and, per factory, the list elements read by it, its callees (3 deep)
and the vtables it stores (a vtable ends where another referenced one begins: this client has no RTTI locators
between them). 416 Implementation strings are in BuffDefinitions; 195 are registered (the rest: no object, the list is
not read; three of the unregistered names are strings in the binary for something else). 44 implementations read the
list, used by 65 rows: ContagionDebuff 8, EntangleVine 5, RecordSkillUseLocations 5, ParriedDebuff 4,
SupportStaticCharge 3, PlagueBearerBuff 3, BloodSandArmour 3 … (FrostWallSegmentEffects' 20 is an unaligned read the
heuristic counts; the row is withheld either way). The reads found are a lower bound (deeper callees are not followed).
CurseDebuff, Chill and FreezeBuff read none.

**The fix.**
- `0x1eb` carries the list (`AddBuff`'s `data`). `ApplyBuff` sends a row only when `Sendable`: its `list` is known and
  the data given covers it. Otherwise the buff is kept on the server (its effects, its end) and counted in
  `BuffsWithheld`; no `0x1eb`, and so no `0x1ec` later.
- Contagion: by default its debuff is withheld (the damage over time and the spread on death are the server's, as
  before). With **`Game_POE2_CONTAGION_DEBUFF=1`** it is sent with [radius, 0, 0, 0, 0, ContagionSpread, 0, 0]: the
  skill's area radius in its stat's units times the supports' area factor, the default art's spread effect, and the
  values that keep the Actor trigger off. On 1.0.1 [5] is InvisibleMiscAnimated and [7] the effect pack ContagionDeath
  (800), PoE2's own art for the death. The radius' unit (the query is in grid cells) and [2] are not settled.
- A buff's record knows whether its `0x1eb` went out: a refresh or removal sends `0x1ec` only then. An object the
  server takes out of the world (a corpse raised or exploded, a minion's corpse, a timed removal) loses its buff records
  without a message (`RemoveWorldObject`).

**To check live** (with the crash catcher, HANDOFF-POE2.md step 7):
1. Default: cast Contagion on a pack (the Riverbank's or Clearfell's zombies). The client keeps running; the Gateway's
   trace shows no `0x1eb`; the monsters lose life over 5 s, one dying passes it to its neighbours. No debuff icon.
2. `Game_POE2_CONTAGION_DEBUFF=1`: the same. The client keeps running; the monsters show the Contagion debuff
   (BuffVisuals 520) for 5 s; on a death the green spread burst plays on the corpse. In the crash log's `lastTaken`,
   each `0x1eb` row reads `contagion` with `list.length` 8 and `first` [17, 0, 0, 0, 0, 4263802907, 0, 0] at level 1.
   Then whether the client draws its own spread to monsters within [0] cells (compare a few radii) and whether a
   neighbour shows a second debuff when the server's spread `0x1eb` arrives.
3. If it crashes: the `crash` line's `at` and `backtrace` say where; send them with `lastTaken`.

### Contagion's wisps (1.0.1, 2026-12-25)

The purple particles that fly from the dead monster to each one Contagion spreads to are MiscEffectPacks 784
(ContagionSpread, `contagion_Spread.epk`), played on the **new victim**. Their start, `contagionSpreadSourcePosition`, is
the `root` bone of the object in the victim's variable `0xc79154f7` (`0x1419402a0`). Neither the debuff nor the death
starts the pack (the debuff's list names ContagionDeath, 800, only), so the server sends both, per victim:

1. `0x322`: the variable `0xc79154f7` is the dead monster.
2. `0x323`: the task AddEffectPack (`0x2d87`) with row 784 + 1; it ends by itself after the row's 2 s.

`InstanceContagionPoe2`, sent by `ContagionSpread` for client 1.0.1 only: a
wrong length makes the client's reader throw. An object the client lacks is skipped; a removed corpse clears the variable.
Seen in the graphical client 1.0.1 on 2026-12-25: the wisps fly from the corpse to the monsters infected.

### Contagion's burst on the wrong enemy (1.0.1, 2026-12-25)

A cast also shows a burst (MiscEffectPacks 783, ContagionApply) that the client's action draws by itself, on an enemy it picks
by itself: at the contact event `0x141e444d0` takes the enemies within 20 cells of the action's cell (`+0x178`, the `0x1c8`'s;
the target object `+0x170` is not read) and sorts them (`0x141e46870`): those without the caster's team's `contagion` first,
then the most `siphon_damage` (Essence Drain) debuffs, the lowest life in percent, a random number. It draws on the first
1 + `contagion_number_of_additional_targets` (`0x4bb7`). The server's `0x1eb` comes about 0.37 s after the `0x1c8`, the
contact at about 0.395 s, so the afflicted enemy already had its Contagion and came last: with a neighbour near, the burst was
on the neighbour. So on 1.0.1 every cast sends the player that stat at -1 (`0x1d3`; the client then
draws on none) and the release plays 783 on the enemy it afflicts, as the wisps' `0x323` does. The action's burst on the ground
when no enemy is near (`0x14173c730`) stays the client's. Seen in the same client: the burst plays on the enemy afflicted.

**The skill audit.** Every player skill kind of the skill engine against the client's readers and handlers. "Verified":
the layout and the preconditions are the reader's and the handler's (statically), or seen live; "fixed": changed
here; "unverified": the reason given. All `0x1eb` rows below were checked against `buffs.json`'s implementation and
list; the hits (`0x1cd`), damage (`0x1cf`) and actions (`0x1c8`) are live-tested message shapes (Chaos Bolt, the
Rotting Guards, Unearth) and are not repeated per row.

| Skill or kind | Code | Messages | Status | Reason |
|---|---|---|---|---|
| Contagion | Spells.cs `SpellContagion`, `SpellInfect` | `0x1eb` contagion (ContagionDebuff, list 8), `0x1cf` dot | fixed | withheld by default; with the switch the 8 values; [0]'s unit and the client's own spread not seen live |
| Essence Drain, Incinerate's burn, the dot parts of projectiles | Spells.cs `SpellAddDot` | `0x1cd`, `0x1cf` | verified | no buff sent (the dot's buff argument is null) |
| Ignite (spells) | SpellAilments.cs | `0x1eb` ignited (Implementation "Ignite" not registered: no object), `0x1cf` | verified | row 0: no values, no extra; Herald of Ash's burn (Buffs.cs `BurnTick`) sends hits only |
| Chill, freeze, shock (spells; the stun bar's freeze) | SpellAilments.cs, StunBar.cs | `0x1eb` chilled (Chill, list 0, 1 value + u16), frozen (FreezeBuff, list 0, u16), shocked (no implementation, 1 value + u16) | verified | the values are the magnitudes the rows' stats name |
| Curses (Vulnerability, Enfeeble, Despair, Temporal Chains, the elemental curses) | Curses.cs | `0x1eb` curse_* (CurseDebuff, list 0, 1 value, 2 for Temporal Chains, + u16) | unverified | layout verified; the values are sent as 0 (the curse's GrantedStats values are not in buffs.json), so the client's own numbers for the debuff are 0 |
| Marks (Sniper's, Freezing, Voltaic, Bloodhound's) | Curses.cs | `0x1eb` snipers_mark / freezing_mark / voltaic_mark (no implementation; 1, 1, 3 values + u16), mark_tracker (MarkTrackerBuff not registered) | unverified | layout verified; values sent as 0, as the curses |
| Heralds, Archmage, Blink, Ghost Dance | Buffs.cs `Activate` | `0x1eb` herald_* / archmage_reservation / blink_reservation (no implementation), ghost_dance ("GhostDance" not registered); `0x1d3` spirit | verified | no values, no extra, no duration (until removed); the spirit stats (`0x3ee1`, `0x3ef3`) not seen live |
| Warcries (Infernal, Seismic, Fortifying, Ancestral) | Buffs.cs `Warcry` | `0x1eb` infernal_cry (no implementation), Seismic's hits | verified | the others show no buff |
| Offerings (Bone, Pain, Soul) | MinionSkills.cs | `0x1eb` offering_defensive, pain_offering_buff (no values), soul_offering (1 value + u16, sent 0) on the player and the minions (MonsterObjectPoe2 has Buffs) | unverified | Soul Offering's value is 0 |
| Minions (Raise Zombie, the Skeletons, the Hound, Raging Spirits), Unearth | Minions.cs, MinionSkills.cs | `0x2f7` the monster blob, `0x324` hands, `0x2fa` | verified | Unearth's raise live (2026-11-29); the others share the blob; the corpse taken now drops its buffs (fixed) |
| Detonate Dead, corpse explosions | MinionSkills.cs `UseCorpse` | `0x2fa`, area hits | fixed | the corpse's buff records go with it (a later `0x1ec` named a removed object; harmless to the client, wrong on the wire) |
| Projectiles (Spark, Fireball, Frostbolt, Firebolt, Freezing Shards, Lightning Bolt, Bone Blast …), Ball Lightning | Spells.cs `SpellLaunch`, `SpellFly` | `0x1cd`, `0x1cf` | verified | no projectile object is sent; the client draws its own from `0x1c8` (Chaos Bolt live); the element bits of `0x1cd` other than chaos are inferred; each hit (strike, Ball Lightning's pulse, the explosion where it stops) names the cast itself while a cast of that skill is the client's current action (kind `0x11`, sequence `0xffff`), else the cast's first detached clone (kind `0x31`, index 2: `PlayerProjectileHit`, poe2-client-messages.md "Which action a `0x1cd` plays with"). Live 2026-12-01 the clone alone was found at 141 of 803 Spark hits (it lives 110–160 ms past the contact), the cast was current at 786: to check live that every Spark hit now shows its hit effect |
| Areas, novas, chains, storms, orbs, Living Bomb, Lightning Warp | Spells.cs | `0x1cd`, `0x1cf` | verified | as above; Lightning Warp does not move the player |
| Channels (Incinerate, Flameblast) | Spells.cs `SpellUse` | the first use's `0x1c8`, no echo after | unverified | the action's shape is the live one; a hold of a channel not seen live |
| Flame Wall, Profane Ritual, Tornado, the spells' grounds | Spells.cs `SpellWall`, GroundEffects.cs | none (server burn), or `0x2f7` VisibleServerGroundEffect with `Game_POE2_GROUND_OBJECTS=1` | unverified | the ground object's blob is wave 81's static reading, not live |
| Charges (Killing Palm …), flasks, charms | Charges.cs, ChargeSources.cs, FlaskRules.cs | `0x1eb` power/frenzy/endurance_charge (no implementation, stacks), flask_effect_* (1 value), charm rows | verified | charm rows go through the same gate (none of the flask or charm rows needs a list) |
| Ground buffs on the player, monster auras and glows | GroundEffects.cs, MonsterMods.cs | `0x1eb` of 57 ground rows and the aura rows | verified | none needs a list (checked against buffs.json) |

Not covered: the attacks (`Attacks.cs`, `HeldSkills.cs`; another agent's), whose `0x1eb` uses go through the same
`ApplyBuff` gate.

## Buff list lengths on 1.0 (CLIENT-02, 2026-12-23)

Static work on Steam build 27491293; no client was run and no capture used. It repeats "Every implementation" of
"Contagion crash" above for 1.0.

**What was wrong.** `buff_impls.py` had the registration function's address of build 26744644. On a 1.0 client it found no
registration, took every implementation for one the client does not know, and `buffs.py --lists` wrote `{}` to
`buff-lists.json`. From that file `buffs.py` gave every row `"list": 0`, "the list may be empty". So a freshly staged
`buffs.json` switched the crash guard off: `ApplyBuff` sent Contagion's debuff with an empty list by default.

**In the client.** Same steps, new addresses. The Buffs component's add `0x1420cc920` hashes the row's Implementation,
looks it up in the registry `0x1420b7f20` and calls the entry's `+0x30` factory with the buff in `rdx`. The list is at the
buff's `+0xa0`, its end at `+0xa8`. A registration is `0x1420bd900`. ContagionDebuff (factory `0x1418a68b0`, object
`0x1418aba70`) still reads elements 0, 2, 4, 5 and 7.

**The measurement.** `buff_impls.py` now stops when it finds next to no registrations. It also counts what it missed before:
- a float's `movd`, a `cmp` and a sign extension, not only `mov` (AlternatingShrineBuff, MidnightStarReservation ...);
- the later fragments of a long function (`.pdata` splits it; IgneousShieldBuff);
- jumps out of a function, and up to 80 slots of a vtable instead of 40.

It leaves out a read that a check of the length skips when the list is empty. Chill does that (`0x141b26fd0`: fewer than 2
elements, no read), so `chilled` goes out with an empty list as before.

| | Count |
|---|---|
| Rows of BuffDefinitions | 3665, 835 with an Implementation |
| Implementations in them | 462, 223 of them registered in the client |
| Need a list | 61, used by 108 rows |
| Read it only after a check | 17 |

| Implementation | u32s | Rows, for example |
|---|---|---|
| ContagionDebuff | 8 | `contagion`, a debuff |
| LunarBlessingBuff | 3 | `wolf_lunar_blessing`, an active skill's buff: `0x14245e1f0` reads elements 2 and 1, no check |
| LocustDashImpl | 3 | `queens_procession_reservation` |
| StealthReservationBuff | 1 | `stealth_reservation` |
| Chill | 0 | `chilled`, checks the length |

A second script that follows the buff's pointer itself, from the factory through registers, stack and vtables, found no
read that `buff_impls.py` had missed. Both are lower bounds: a read deeper than three calls, or through a pointer kept
elsewhere, is not seen. The other way round an object's own field at `+0xa0` can be taken for the list; a buff is then
withheld that need not be.

**Unknown stays unknown.** `buff-lists.json` now names every implementation of the build, the zeros too. One it does not name
gets `"list": null` and is never sent; `buffs.py` prints it. A `buffs.json` in which no row needs a list was made from the
empty file, so `Poe2Buffs.Load` takes its zeros for unknown and the Gateway asks for new data at start.

**Open.** What the elements mean is known for Contagion only, so the other 107 rows are withheld. The message's reader was not
traced again on this build. To check live: Contagion on a pack with fresh data (the client keeps running), and a chilled
monster (the icon still shows).

## Wave 65 — the Gateway generates the Act 1 levels itself (2026-11-29)

Static, on build 26744644 (the generated levels are not played live yet). Code: `ServerLevelsPoe2` (Gateway: policy,
cache, self-check), `Poe2Level` / `Poe2Objects` (GameServer.Data: the generation the Gateway serves, the exit rooms'
indexes, the league filter, the comparison with a capture), `Poe2Areas.Exits` (the entrances), `Program.Poe2.cs`
(`Poe2Walkability`, `Poe2Layout`, `Poe2AreaMonsters` take the area's data); tests in `ServerLevelsPoe2Tests`,
`Poe2LevelTests`, `Poe2AreasTests`. The levelgen port reproduces G1_town, G1_2 and G1_4 at seed 1 exactly (waves of
2026-11-29, Agents/docs/re/011-level-generation.md §3, §6c, §8); this wave puts it behind the PoE2 area load, as
`ServerLevels` does for PoE1.

**What an area is served from.** At the opening, once the ticket names the area, `ServerLevelsPoe2.Shared.Load(area,
seed)` starts; the Gateway awaits it after `0x1e`, while the client loads.
- A capture (`data/walkability/<area>_seed<seed>.bin` / `.json` / `.objects.json`) wins by default.
- Without one the area is generated: walk grid (PoE2's collision stamp), objects, exit rooms. Generation takes 0.6 to
  2.1 s per Act 1 area; it runs on the thread pool, one at a time (the game file caches are not thread-safe), and each
  (area, seed) is kept while among the last 8. The log says `poe2 levels: generated G1_5 seed 1 in 1520 ms: …`.
- `Game_POE2_SERVER_LEVELS=1` prefers the generator even where a capture exists (for testing); `=0` turns it off (the
  captures only, as before). A failed generation falls back to the capture, if any.
- The game files: the Steam install's `Bundles2` (default `C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\Bundles2`,
  env `Game_POE2_BUNDLES` elsewhere), Node and `Tools/ooz` (`npm ci` there) for the Oodle blocks.
- The walk grid, the objects and the monster packs (`Poe2MonsterPacks.Place`, now over the served grid) all come from
  the same source; the rooms' monster lines (Clearfell's three zombies, the Grimtangle's spawners) are among the objects.

**The objects.** Every typed line of the placed rooms, record by record, room by room, line by line (the capture's
order: the checkpoints' and the camp's exit indexes follow it), then the tile objects (`AreaObjects.Transitions`).
Left out: the client-only types (poe2-walkmap.js's NOT_SERVER) and **league objects**: a type whose `.ot` (or a type
it extends) sets `league_category` in its server part. That is the client's filter as the captures show it: every such
line is missing from all three (Clearfell's 7 `Abyss/AbyssLeagueDoodadNoBlocking`, "Abyss"; the camp's
`FarrowTown_Sitting` and `CraftingBenchExpedition`, "Expedition2"), and no captured type has one (the Grelwood's
`FarrowTreeOfSoulsSummon` has no key and is captured). With it, G1_town, G1_2 and G1_4 seed 1 match their captures in
type, cell, model, room, angle and order (81, 19, 43 objects), and the walk grids cell for cell.

**Exits for areas never captured.** A level graph's exit node says which connection it is: "entranceK" (the K-th
WorldAreas connection, `Poe2Areas.Act1`), and the generated level keeps each placed room's descriptions
(`Poe2Level.Entrances`: room path → K; a suffix as in "entrance1disabled" or "entrance3east" keeps K). `Poe2Areas.Exits`
takes a hand rule first (`ExitRules`: the camp, whose one room holds all five entrances, and G1_2 / G1_4, which agree
with the graph), else the room's K. A `.dgr` whose rooms name no entrance (Ogham Manor) falls back on the room's file
name ("entr…" first connection, "exit…" second; logged as by name). A captured area with an exit no rule names is
generated too, for its rooms' K. Exits whose room has no entrance (the Grelwood's boss room, Ogham Manor's stairs) are
left out with a note, as before.

**The self-check.** At start (env `Game_POE2_LEVEL_CHECK=0` skips it), in the background, every captured Act 1 (area,
seed) is generated and compared with its capture: `poe2 levels: self-check G1_2 seed 1: generation matches the capture:
walk grid 1656x1656 identical; objects: all 19 objects match (type, cell, model, room, angle, order)`, or "DIFFERS
FROM" with the counts. `lg.ps1 poe2 level [seed] [area…]` runs the same generation and check offline.

**Act 1 at seed 1** (`lg.ps1 poe2 level 1`):

| Area | Result | Exits (room → connection) |
|---|---|---|
| G1_town | generated, matches the capture | the hand rules (lumbermill → G1_1, east gate → G1_2) |
| G1_1 | generated (after the margins fix below) | `arena_riverside_fastflow` entrance1 → G1_town |
| G1_2 | generated, matches the capture | entrance1 → G1_town, entrance2 → G1_3, entrance3 → G1_4 |
| G1_3 | generated, matches the capture and the trace (wave 79) | `entrance_1_flipcavemouth` entrance1 → G1_2; the boss room's two: none |
| G1_4 | generated, matches the capture | entrance1 → G1_2, entrance2 → G1_5, entrance3 → G1_6 (boss room's two: none) |
| G1_5 | generated | `entrance_redvale` entrance1 → G1_4 |
| G1_6, G1_7, G1_8 | generated since wave 79 (unchecked) | see wave 79 |
| G1_9, G1_11, G1_13_2 | generated since wave 79 (unchecked) | see wave 79 |
| G1_10 | generated (after the .tmd v6 fix below; turned since wave 79) | `entrance_1` entrance1 → G1_4 |
| G1_12 | generated since wave 79 (unchecked) | see wave 79 |
| G1_13_1 | generated | `hunting_grounds` entrance1 → G1_11, `village_transition_01` entrance2 → G1_13_2 |
| G1_14 | generated | `entrance_1` entrance1(disabled) → G1_13_2, `exit_2` entrance2 → G1_15 |
| G1_15 | generated | `entry` (by name) → G1_14; four stairs (in-area, uniqueA/B pairs) left out |

None of the generated areas but the three is checked against the client (no capture or trace).

**Two small port fixes on the way.**
- A tile graph on its own map with several outer buffer margins (G1_1's master `OuterBufferSize 3 3 3 0`) threw
  "not ported"; the map now takes the four margins (top, right, bottom, left, `DungeonTiler.Margins`) and the layout
  sits at the top-left one. PoE1 masters with one number are unchanged.
- `.tmd` version 6 (the Grimtangle's `thickwall/CvWW_01.tmd`, met in G1_10): 45-byte records, x, y, z, a quaternion
  (the angle is 2·atan2(qz, qw)), the four string offsets and a byte (taken as the flip).

**Next blockers.** The `.dgr` dungeon layout on PoE2 and the subgraph map of G1_12 are done in wave 79 (traces of the
dungeons it generates unchecked are still wanted); Ogham Manor's in-area stairs (pairs by their "uniqueA0/A1/B0" descriptions); checking the generated areas against
captures (walk G1_1, G1_5, G1_10, G1_13_1, G1_14, G1_15 with `poe2_walkmap.py --follow` running, then
`lg.ps1 poe2 level 1`); whether "entrance1disabled" (the camp's lumbermill, Hunting Grounds' way back) means anything
to the client; seeds other than 1.

**To check live** (Gateway and Auth as usual, a character in the camp):
1. Start the Gateway: the log has `poe2 levels: Fallback (…)` and three `self-check … matches the capture` lines.
2. Walk camp → Clearfell → the Grelwood (captures). Then the Grelwood's Red Vale exit: `generated G1_5 seed 1 in …`,
   `walk map G1_5_seed1 (1656x1656, generated)`, `exits (1270, 929) → G1_4`; the player arrives on walkable ground by
   the exit back, walls hold, the exit back leads to the Grelwood.
3. The same for the Grimtangle (G1_6) and Clearfell's Mud Burrow (G1_3): generated since wave 79 (G1_3 is captured
   too and matches).
4. With `Game_POE2_SERVER_LEVELS=1`: camp and Clearfell are generated (`(…, generated)` in the walk map line) and play
   as with the captures.

## Wave 79 — the PoE2 `.dgr` dungeon layout: turned graphs and turned subgraphs (2026-11-29)

Static, on build 26744644, against the Mud Burrow (G1_3) seed 1 trace and capture recorded the same day (9 112 trace
records, 51 × 59 tiles, tile hash 1292631133; walk grid 1173 × 1357; 68 objects). Code: `LevelGenerator.cs`
(`DungeonTiler.Poe2`, `Layout`, `Record`, `PlaceOverlap`), `TileGraph.Turn` (`tileGraph`), `Orientation.SubgraphCorner`
(`TileKey.cs`); tests `DungeonGraphTurnTests`; levelgen `poe2 all` now runs G1_3 too. Details in
Agents/docs/re/011-level-generation.md §3c2 (turn, AllowInteriorOverlapFixes) and §3c3 (turned subgraphs).

**One PoE2 difference behind seven of the eight stops: the `.dgr` graph is turned.** `0x141fff370` calls the dungeon
graph's vtable slot 0 (`0x141d220b0`) with the record's orientation right after loading it, as the tile graph path
does: the nodes move to their turned positions, node orientations compose with the code, the sizes swap for odd codes
(no lock swap). The port kept the graph unturned and only turned the anchor corners, so G1_3's "(best)" node fell at
cell (2, 3), inside the boss room (orientation 2 turns it to (2, 2)). With the turn, **G1_3 seed 1 matches the client
in every checked layer**: all 1 969 draws the port makes (topology pick, exist rolls, layout, tiler, doodads; the
client's remaining 7 066 are client-only stages), the 3 009 tiles, the tile hash, the 40 doodads in order, the walk
grid and all 68 objects (type, cell, model, room, angle, order). The world-map pre-pass picks the same topology the
client does: `mudburrows_SW.dgr`, pair #6 of 8, orientation 2 (`Next(0xffffffff)` = 1791095845, `l(8)` = 6).

**Turned subgraph records** (G1_8, G1_12): a graph node's record keeps the parent's orientation, and its corner is the
node rectangle's corner for that orientation less the same corner of the record's rectangle (`0x14200f1d0` →
`0x142007ce0` → `0x142007090`, the anchor table `0x142f16228`). PoE1 still throws "not ported" there.

**AllowInteriorOverlapFixes** (G1_6): the .tsi key sets master +0x162 (parser `0x14293b160` → copy `0x141fa2f40`), and
`0x1420ae640` then lets a shared slot's sides move their points to the middle without the shared-slot test. The
Grimtangle's master sets it. PoE2 only in the port.

**Act 1 at seed 1 after this wave** (`lg.ps1 poe2 level 1`): all 17 areas generate.

| Area | Graph, orientation | Depends on | Checked |
|---|---|---|---|
| G1_3 | `mudburrows_SW.dgr`, 2 | turn | trace and capture: exact |
| G1_6 | `grimtangle_dungeon_W.dgr`, 2 | turn, AllowInteriorOverlapFixes | no (tile hash 2022138971) |
| G1_7 | `graveyard_W_S.dgr`, 3 | turn | no (999278234) |
| G1_8 | `mausoleum_E_3.dgr`, 6, + `_secretchamber.dgr` | turn, turned subgraph | no (1819364532) |
| G1_9 | `tomb_W_3.dgr`, 2 | turn | no (1522363209) |
| G1_10 | `RootHollow_3.dgr`, 6 (one node) | turn: its level changed (3124417920 → 4118416472) | no |
| G1_11 | `HuntingGroundsS_W.dgr`, 5 (mirrored) | turn | no (3478871457) |
| G1_12 | `CanopyW_S.dgr`, 3, + `_CanopyW_S.dgr`, `Trees_Subscene.dgr` | turn, turned subgraphs | no (1182573276) |
| G1_13_2 | `village_EW.dgr`, 5 (mirrored) | turn | no (1479620283) |

G1_1, G1_5, G1_13_1, G1_14 and G1_15 are unchanged (orientation 0); the captured G1_town, G1_2 and G1_4 still match.

**Which trace would check what** (each a `poe2-gentrace.js` trace and a walk-map capture of seed 1):
- G1_6: AllowInteriorOverlapFixes (its first moved point is the shared slot at tile (12, 39));
- G1_8 or G1_12: the turned subgraph corner (G1_12 also three dungeon records on one map);
- G1_11 or G1_13_2: a mirrored turn (codes 5), the directed edges' chirality flip;
- G1_7, G1_9, G1_10: the same path as G1_3, for confidence (G1_10 a one-node `.dgr`).

Not done: PoE1 behaviour is unchanged (every change is gated on `AreaInfo.Poe2`), but `gate.ps1` was not run (no
PoE1 game files or traces on this machine).

## Wave 88 — the level generator past Act 1: Acts 2–4, the interludes, the endgame (2026-11-30)

Static work in the level generator; no area past Act 1 is checked against a client capture. Code:
`scripts/re/levelgen/Poe2Census.cs` (`lg.ps1 poe2 census [seed] [area regex] [--out file.jsonl] [--timeout s]` and
`lg.ps1 poe2 tdtscan [regex]`), `TerrainCache.Poe2`, `TileWalk.Parse(data, poe2)`, `DoodadHull.DisableRotation`,
`Overlays` (comments, `LeadingNumber`), `Poe2Exits` and `Poe2Level.EntranceSets`; `ServerLevelsPoe2` opens its terrain
cache with `Poe2 = true`. Tests: `Poe2LaterActsTests` (Data, 3).

**The census.** `poe2 census` runs `Poe2Level.Generate` (what the Gateway serves) over every WorldAreas row that lists
topologies: 436 rows in build 26744644 (Acts 1–4, the three interludes, 99 endgame maps, hideouts, league and side
areas, the act world maps; no Act 5 rows). Per area it prints where generation stops, or what it made (size, walkable
cells, doodads, exits with their destination, waypoint, arrival markers, checkpoints) and which connections no exit
leads to. At seed 1:

| Group | Areas | Generate before | Generate after |
|---|---|---|---|
| campaign (G1–G4, P1–P3, world maps) | 110 | 62 | 94 |
| maps (`Map*`) | 154 | 40 | 45 |
| hideouts | 87 | 85 | 86 |
| other | 85 | 66 | 74 |
| all | 436 | 253 | 299 |

Of the 137 that still stop, 125 stop on unported features (the league feature rolls of the endgame maps and Interlude
3, overlay `required=`, `MatchAllTileKeys` overlays). Act 1 is unchanged (every tile hash, walk count and doodad count;
G1_town, G1_2, G1_3 and G1_4 still match their captures). Five Act 2–3 areas that generated before lay out differently
(G2_1, G2_3, G2_4_2, G2_9_2, G3_2_1), most likely because their act's world-map pre-pass now resolves its trimmed tag
alternatives (not checked against a trace).

**What was decoded.**
1. *`.tdt` walk data over a base tile* (PoE2 parser `0x142927f70`). For a tile naming a base tile, each field is read
   only when the tile's own flags byte says so: the 0x200 byte after the hull planes and each sub-tile's three extra
   bytes with `own & 1`, each sub-tile's middle byte with `own & 8`, the byte map and hull with `own & 0x10`. The port
   read the middle byte always, so 264 tiles (`own = 0x12`: Act 3's town, 3_1, 3_2_2, 3_5, 3_10; Act 4's 4_1_2,
   4_2_*, 4_4_1, 4_5_2; Doryani's arena) misaligned into "Unknown data compression". `tdtscan`: 0 failures of 23 509
   after, 264 before. Gated on `TerrainCache.Poe2`.
2. *Hull `disable_rotation = true`* (key handler `0x141d7bb00`, hull `+0x88`): the PoE2 stamps (`0x141d26270`
   triangles, `0x141d264f0` circles) take no rotation. `material_section` (`0x141d7ae80`) is not collision; every key
   that is not a shape is skipped. 14 areas threw on these.
3. *`.toy` overlay comments:* PoE2 comments lines out with `//` (18 areas). `limit=` and `required=` are read by
   `0x141fae230` as leading blanks then digits, clamped to 255 (P1_4's `limit=[1]` is 0). The overlay room record
   gains `required=` at `+9`; what the placement does with it is **not decoded** (G2_8, G4_7 still stop on it).
4. *Tag alternatives with spaces* (`"Gates_N, Gates_FN"` in Act 2's world map) are trimmed. Against the client's
   `G2_WorldMap_seed0.gen.json` trace the port now matches 7 383 of 7 580 draws, up to the world map's overlay pass.
5. *A doubled slash in a subgraph path* is one slash (G3_14 generates).
6. *`specialchance10` room tags without a number* (the Abyss intro rooms): the number is read only when the tokens
   leave room for it (`Abyss_Intro` generates).
7. *Exits in later acts* (`Poe2Exits`). From Act 2 on one exit room often carries several `entranceK` descriptions,
   and the connections list the caravan town once per way in (G2_2 `entrance_01.arm` "entrance1 default entrance3"
   with [G2_town, G2_3, G2_town]; G2_1's "entrance1disabled entrance2 entrance3"). Act 1's rule dropped such rooms;
   the resolver keeps the single-index rule first, then gives an exit the one area its room's enabled descriptions
   agree on. **The Act 2 caravan town (`G2_town`) and Act 4's port (`G4_town`) place no AreaTransition object**: their
   26 and 16 connections are travelled another way, not decoded. Boss-arena transitions stay unresolved.
8. *PoE2 league feature counts* (`0x141e311a0`, decoded, **not ported**). The count struct is {chance, repeat, extra,
   base, most}: count = base; one roll at chance (chance over 100 adds chance / 100 first); while repeat > 0 and count
   < most, roll at repeat until a failure; then one roll at extra. `0x141e30a10` fills chance per league row from
   WorldAreaLeagueChances and two stats; `0x141e30790` the rest. Every endgame map has shrines 12 (19 at 33) and
   Interlude 3's areas Incursion 100: the rolls and what the features then place need a client trace first.

**Still to do.** A seed-1 trace of a few areas per act (`Game_POE2_TOUR` with `G2_1 1`, `G2_2 1`, `G3_1 1`, `G4_1_1 1`,
`P1_1 1`, then `lg.ps1 poe2 diff`); only Act 1's world-map pre-pass was checked. The destinations of multi-entrance
rooms (G2_1's two Trading Town exits) need the client's exit labels. Not ported: overlay `required=`,
`MatchAllTileKeys`, dungeon edges of several priorities (G2_10_1), the league feature rolls (all maps, P3_*), G4_3_2's
missing coral tile, the Act 2 and Act 4 towns' travel. `Poe2Areas` (Core) still lists Act 1 only, so the Gateway serves
none of these areas yet. (Wave 91 ports `required=`, `MatchAllTileKeys` and the league rolls; wave 90 serves the later
acts behind `Game_POE2_LATER_ACTS=1`.)

## Wave 91 — the level generator parts wave 88 left: league rolls, overlays, the world-map change (2026-11-30)

Static work in the level generator on Steam build 26744644 (`fn.py`, capstone over the unpatched exe); nothing is
client-visible (every Act 1 area has league chance 0, no `MatchAllTileKeys` overlay and no `required=`). Code:
`Poe2LeagueFeatures` (new; `ExtraTerrainFeatures.RollPoe2` uses it when `AreaInfo.LoadPoe2` gives the area its
tables), `ExtraRoomPool` (`Tiles` / `AddTile` / `Store` / `Candidates`: the pool's tile store, which the mission-room
tiler and `Fill.PoolCandidates` fall back to; PoE2's ExtraTerrainFeatures path `Data/Balance/`), `Overlays`
(`required=` and `MatchAllTileKeys`, PoE2 only; PoE1 still throws), `lg.ps1 poe2 tiles <.tst> [regex]`. Tests:
`Poe2LeagueFeatureTests`. Switches: none.

**The census** (seed 1, 436 rows): 299 → **411** generate (376 with exits, 27 partial, 8 none); campaign 94 → **104**
of 110, maps 45 → 143 of 154. No area that generated before stops or changed (tile hash, walkable cells, doodads);
`lg.ps1 poe2 all` keeps G1_town, G1_2, G1_3 and G1_4 exact. Newly generating: the endgame maps that stopped only on the
league rolls, P3_1–P3_4, G2_7, G2_8, G2_12, G3_12, G4_7, P2_3, the Expedition logbooks, MapOrnateChambers, the Copper
Citadel; none checked against a trace. Left (25): 5 "No walkable area" (G_login, G6_WorldMap, Sanctum_1/3/4), 4 "Could
not fix heights" (P3_6, MapRavine, MapMesa, MapUniqueInitialTower), 3 edge priorities (G2_10_1, MapSeepage,
MapWaywardIsle), 2 "Failed to find room that fits", 2 index out of range (MapAlpineRidge, MapAzmerianRanges), 2 overlap
tiles (MapFlotsam, ExpeditionLogBook_Reef), 2 `map_boss` (IncursionTemple*), HideoutPietyArena, G3_WorldMap, G4_3_2,
P3_5 (group "Upper"), MapRockpools.

**Decoded.**
1. *League feature rolls* (`0x14200b950`, called by the generator `0x14200d7c0` at `0x14200dcac`). Nothing rolls in a
   town (+0x14), a hideout (+0x12a), area types 0xf, 0x13, 0x20, 0x21, 0x23, 0x27, an area tagged (+0x133/+0x13b) with
   the Tags row of hash 0x939d55cf, or with area stats 0x562f, 0x24c4, 0x2436. Four CoreLeagues rows (0xfe bytes a row,
   `0x14266b540`) roll in order: 0 Shrines → generator +0x188/+0x189 (the pool's shrine count); 2 Breach → that many
   `BrequelExpandingEncounter` (stat 0x60c6: one `BrequelHiveEncounter`); 9 StoneCircles → one `StoneCircle`; 0xb
   Incursion → that many `IncursionEncounter`, then the area's `Incursion2EncounterTilePerArea` tile (else SpecialTiles
   row 3 `DefaultIncursion`, `0x14163cd40`) into the pool's tile store (generator +0xd0 = pool +0x90; `.tdt` by
   `0x141d16bb0`, `.tst` by `0x141d16620`). Rows 2, 9, 0xb only while generator +0xb is 0 and the type is not 0x27.
   `0x141e30a10` (jump table `0x141e30fbc`): chance = WorldAreaLeagueChances[+off] × (100 + stat 0x3b30) / 100 + stat
   0x3b3f (row 0: +0x24, repeat +0x28; 2: +0x40; 9: +0x64; 0xb: +0x68). `0x141e30790` zeroes it on a stat block, a
   needed chance ≤ 0, +0xa0 equal to the caller's flag or a most (+0x8a) of 0, and clamps (+0xb1 rows only below).
   `0x141e311a0`: count = base; a chance over 100 adds chance / 100 and rolls the rest; repeats while they succeed and
   count < most; one extra roll; the roll functor (+0x10 = `0x142011fe0`) is `Next(100) < chance` between 0 and 100.
   Every endgame map has shrines 12 (19, 33 on some): one `Next(100)`; Interlude 3 has Incursion 100: no draw.
2. *Overlay `required=`* is stored at the room record +9 (`0x141faf06d`), and nothing reads it: the PoE2 overlay placer
   `0x141fb1150` (pass runner `0x141fb0910`; draws: spot `0x141fb120c`, group `0x141fb1402`, room `0x141fb16d3`,
   orientation `Next(840)` `0x141fb173f`) reads the limit (+8), mask (+0xa), +0xb, +0xc, tag requirements (+0x10) and
   weight (+0x28), and no code in `0x141fa0000`–`0x141fd0000` reads a +9 byte of these records. The port keeps it
   (`OverlayRoom.Required`) and it changes nothing.
3. *MatchAllTileKeys* (group flag 0x40, `0x141fb1559`): for each orientation o of the room's mask, `0x141fb24f0` checks
   that every keyed slot (room data +0x168, 0x78 bytes) finds at its cell turned by o (with DungeonTiler's SlotShift;
   turn table `0x142f16228`) the origin of a tile with the slot's tag and a key, turned by the tile's orientation, equal
   to the slot's key turned by o (0x4e-byte compare). Each matching orientation adds the room once at its weight; the
   orientation drawn later (`Next(840)`) is still any of the mask's.
4. *Wave 88's five changed Act 2/3 layouts* (G2_1, G2_3, G2_4_2, G2_9_2, G3_2_1) are the closer ones: the
   tag-alternatives pass `0x141ffd460` splits at ',' with `0x14032dc90`, which trims each part with `iswspace`
   (`0x142c33304`), then draws `Next(count)` (`0x141ffd538`); the world-map pre-pass runs the same preparation.
5. *Dungeon edges of several priorities* (not ported): the PoE2 shuffle `0x141fb78d0` (from the layout `0x1420bb9d0`
   at `0x1420bbde5`) shuffles each list of the layout's group vector (+0x18, 0x38-byte groups) with `0x141fcee60`
   functors (`Next(count)` then a uniform shuffle; the trace's `0x141fcee7f` / `0x141fceee9`), and `0x1420b2260` runs
   them. How the vector is ordered by priority was not found.
6. *G4_3_2* (not fixed): `Ledges_8_01.arm` slot (5, 2) wants E[coral_abyss, coral_ledge, coral_abyss, -]
   G[coral_abyss, -, -, coral_abyss] H[0,1,0,0]; the nearest tile is `AbyssLedge/St_Ledge_01.tdt` (turned: the same
   edges and grounds, H[0,0,1,1]); zeroing heights at ground-less corners does not find it; the client's store lookup
   needs reading.

**To check live** (traces, `Game_POE2_TOUR`, then `lg.ps1 poe2 diff`). `MapCrypt 1` for the shrine roll (one
`Next(100)` at `0x142011ff6` right after the topology pick) and its placement; `P3_1 1` for the Incursion row and the
waygate tile; `G2_7 1` or `G3_12 1` for MatchAllTileKeys; `G2_1 1` / `G3_2_1 1` for the trimmed world-map pre-pass.
(Wave 100 ports item 5's priority order and corrects item 1: generator +0xb gates rows 0, 2 and 0xb, not 2, 9 and
0xb.)

## Hit timing from animation data (2026-11-30)

Monster, kit, boss and minion hits land when the clip the client plays reaches its contact, at the client's clip rate.
Static work on Steam build 26744644 (PathOfExileSteam.exe), checked against the live Frida measurements of
`scripts/re/frida/poe2-hit-timing.js` (logs/hit-timing-session1, 2026-11-30); not yet seen live with the clock on.
Code: `src/GameServer.Core/World/Poe2AnimationClock.cs` (the client's rules), `Poe2AnimationClips.cs` (the data and the
resolver), `InstanceSessionPoe2.AnimationClock.cs` (the session); data: `data/poe2/animation-clips.json` from
`scripts/re/poe2/animation_clips.py`; tests: `tests/GameServer.Core.Tests/Poe2AnimationClockTests.cs`.
Switches: `Game_POE2_ANIMATION_CLOCK` (on; `0` restores the averaged `contactMs` and the half-way contact),
`Game_POE2_ACTION_SEQUENCES` (on; `0` sends every monster action with sequence 0xffff, below).

**Which clip plays.**
- The variety's MonsterVarieties ACTFiles give each Animation key (an Animation.dat Id: `Melee`, `Snipe`, a skill's
  GrantedEffects Animation) a pool of clips; its AOFiles give the rig. The Animated component's `Model`, when the server
  sends one, names the .ao; without it the resolver requires every AOFile to give the same timing (else a gap).
- The ACT parser `0x142934d90` reads the modifiers `weight`, `speed`, `attack_time`, `min_speed`, `max_speed`,
  `min_duration`, `max_duration`, `max_slow_time`, `variation`, `item_animation_slot`, `item_animation_name`,
  `visual_variants`.
- The selector (`0x141e64460` with a requested duration, `0x141e63e00` without) seeds the generator with the animation
  request's +8: the action's sequence (`action+0x122`, written from the 0x1c8 packet's u16 by the Actor handler at
  `0x142159684`) plus an addend; 0 falls back to the Actor's counter `+0x2b2`. The addend first cited here
  (`action+0x398`, `0x141994d71`) belongs to another action class (`0x141994bd0`, whose duration is 0.3 s over the mine
  throwing speed), so the monster melee's addend is not located; the live trace shows it constant (each of the 27
  measured 0xffff swings of 15 monsters with a two-clip pool played entry 0: its trail or contact time is entry 0's), as
  PoE1's request builder `0x141ba3104` adds the intrinsic
  `attack_repeat_count`, 0 for an ordinary attack (Agents/docs/protocol/11-skills.md). The server seeds with the
  sequence alone. It walks the pool in ACT order, skips an entry by min/max_duration (pool entry flags 4/8,
  +0x20/+0x24) and min/max_speed (flags 1/2, +0x18/+0x1c; speed = clip length / duration) and a weight of 0, and keeps
  the reservoir choice: total += weight, taken when Uniform(total) < weight.
- The generator: seed `0x1421b71f0`, raw word `0x1404eeb30`, bounded draw `0x1404eec00`; instruction for instruction
  PoE1's `0x141e9fa80` family (the same test vectors pass).
- **Action sequences.** GGG's servers number a monster's actions (PoE1 live 2026-10-30, a Sand Spitter's spits 0x80bc,
  0x80bd, …, each hit carrying its spit's sequence: Agents/docs/dev/ranged-monster-actions-port.md). The server's
  monster, kit, boss and minion actions now do the same (`NextActionSequence`: per object, 0x8001 to 0xfffe and round
  again; GGG's start value is not known and changes nothing but which entry plays), so the client plays the whole
  variety of a pool, and the server times the entry the same seed picks (`Poe2AnimationClips.Swing`). Before, every
  0x1c8 carried 0xffff and a monster always played one entry (WerewolfProwler1's attack_01, contact 697 ms, measured
  689–694 ms). Emerge, death and boss basic actions keep 0xffff. Switch: `Game_POE2_ACTION_SEQUENCES=0` (all 0xffff).
  Untested live.

**The clip's rate.**
- Monster.ot's Stats set `action_attack_or_cast_time_uses_animation_length = 1` for every variety served (645 of 645):
  a monster's attack or cast lasts its clip, not MonsterVarieties AttackSpeed. Measured: UrchinHag1 contact 697 ms at
  697–698 ms, SlingUrchin1 Snipe 896 ms at 885–903 ms (rate 0.99–1.01).
- The Actor's setup `0x141e66040` plays a clip at length / requested duration (`0x141e64d40`: length ms / 1000 /
  duration); below 1 it clamps to natural speed (`actor+0x8f1`) when the Actor resource's `slow_animations_go_to_idle`
  (+0x102, registered by `0x141e4ab50`) is set and the Animation row's second bool (+9) is not, and always for TakeHit
  (row 5) and TakeHitForward..Right (0x92..0x95) (`0x141e66400`). Monster.ot sets the flag false.
- The SlowAnimationHandler `0x141b8d9b0` (events found by `0x141b8d600`, ids 0xe252 / 0xb230 = slow_begin / slow_end)
  keeps PoE1's rule: budget B (ACT attack_time, else the length), span S, E = B·S/L; T ≤ B is linear; else the span
  takes P = min(max_slow_time or 8·E, T − B + E) (8.0 at `0x143623304`) and the rest (L − S) / (T − P), 1 when clamped.
  Two of the cached .ao files carry slow events.
- The action speed multiplies the clip's progress apart from the request (PoE1's body +0x1f8): `ActionClock` settles the
  elapsed time at each change of the monster's action speed (Temporal Chains, chill) and stops while it is frozen; the
  plain melee and throw are retimed mid-swing, kit, boss and minion moves take the speed at their start.

**Which event is the hit.**
- A clip's StandardEventType `contact` (from the .amd unless `exclude_metadata_events`, plus the .ao chain's
  AnimationController list, child first). The live trace fires it as the swing's gameplay event.
- Without one, a melee clip's damage pattern (the .ao's `Melee` section, parser `0x141d47f60`; shapes Cone, Rectangle,
  Circle, Hourglass, Crescent at `0x1434dcee0`; directions Forward, Left, Right at `0x1434dcf30`). The pattern as the
  parser stores it: shape +0, key_frames +8 (a vector of [time, progress] floats), width +0x20, length +0x24, angle
  +0x28, x_axis_scale +0x2c, direction +0xb0, local_offset +0xb4, offset +0xbc, rotation +0xc4,
  increment_damage_stage +0x9b, defer_damage_prediction +0x9c. The swing driver `0x141a1ade0` (slot +8 of the interface
  vtable `0x1431e9648`, an action's +0x418, registered on the actor's Melee component's listener list +0xb8 by
  `0x141a18cfc`) hands each pattern the progress range of the call (p0, p1 in xmm2/xmm3): shape 2 Circle → `0x141a1c290`
  → PushSwingCircle `0x141a2eaa0`; 0/3 Cone/Hourglass → `0x141a1b490` → `0x141a1b5d0` (geometry `0x141a19ad0`; for an
  Hourglass again with the opposite pattern `0x141d47c70`); 1 Rectangle → `0x141a1bbb0`; 4 Crescent → `0x141a1c350`.
- **Circle and Cone, Left and Right (ported, `Poe2AnimationClock.SweepProgress`).** Angles are π − atan2(dx, dy)
  (`0x142c54b08` atan2f) of the facing, the swing state's +0x18/+0x1c; the centre angle c = rotation + facing angle b (a
  mirrored actor, +0x1e4 & 0x10, uses 2π − rotation). A call sweeps [c − h + 2h·p0, c − h + 2h·p1] Left and
  [c + h − 2h·p1, c + h − 2h·p0] Right, h = angle/2 (`0x141a2ed64`/`0x141a2eda2` circle, `0x141a1b7ba`/`0x141a1b7fa`
  cone; mirrored, the directions swap). The hit test (`0x141a33ca0` for the arc, `0x141a3d470` for the x_axis_scale
  ellipse, the radial check `0x141a313a0`) keeps an entity whose integer offset d from the centre has
  min(d·n1, d·n2) ≥ 0 (max for an arc over π, `0x141a33dcc`), n1, n2 the edge normals at mid ∓ (w/2 − π/2): a bearing
  test, the ranges only gating (|d| ≤ R + the entity's radius byte +0x1fa, `0x141a399c7`). The centres:
  - Circle: the actor's cell + trunc(0.092 × (R(c)·offset + R(b)·local_offset) × scale) per axis (`0x141a2ede0`).
    **This corrects the first port**, which turned the offset by b and the local_offset by c.
  - Cone: the apex P = the actor's cell + R(c)·(0.092·scale·offset) + R(b)·(0.092·scale·local_offset)
    + R(c + π)·(0, R − R') (`0x141a19ad0`), the test's centre floor(P + 0.5) per axis (`0x1405258b0`, `0x141a1b953`).
    R' = R / (1 − m / (R·sin h)), m = min(width·0.092, R·sin h − 1) (`0x1401528a0` is min): with width 0, R' = R and
    the apex is the offsets' point (R·sin h ≥ 1 cell: every cone in the data).
  The scale is the action's +0x588 (`0x141a18e21`: the Melee type's float, else the actor's scale); the server takes 1.
  The hit is the progress p at which the target's bearing enters the swept arc, turned into clip time through the
  pattern's key_frames [[clip fraction, progress], ...] (their times reach 1.0 at most: fractions of the clip). Every
  pattern of the clip must be timed (the first hit is the earliest pattern's), else the swing is a gap.
- Rotting Guard (CourtGuardZombieAxe, attack_01, a target 6 cells ahead): p 0.5033, clip fraction 0.2337, 584 ms of 2500
  (its melee trail 521–611 ms; the averaged `contactMs` was 604). Fungal zombies (attack_01, Cone Left, rotation −27°,
  142°): the target straight ahead at p 0.690, 0.5837 of the clip, 797 ms (trail 716–824 ms); attack_02 (Right) 814 ms.
  Fungal rattlers: sword(_shield)_01 787 ms, _02 698 ms.
- **The range R** (`0x141a18e60`, the action's vtable +0x800; ported as `Poe2AnimationClock.MeleeRange`), which the
  Forward shapes and a cone's width need: with `use_melee_pattern_range` (client stat key 0x2355) the pattern's length
  (+0x24) / 10.87 + `virtual_main_hand_total_attack_distance_+` (0x2361 when the action's +0x395, "main hand", is set;
  `virtual_off_hand_…` 0x2360 else); else vtable +0x808 (`0x141a18c20`): `main_hand`/`off_hand_maximum_attack_distance`
  (0x4cd / 0x4ce) + `melee_strike_bonus_attack_distance` (0x26fc); then × the area modifier / 100 (`0x14197cec0`)
  unless `melee_swing_not_scaled_by_area_modifiers` (0x4356); + the attacker's object size (Positioned +0x1f8) unless
  its MonsterVarieties byte +0x2cd is set (`0x141a18eb7`, read through the Monster component +0x18 → +0x10; set for
  every Act 1 variety); × the actor scale with `scale_melee_range_to_actor_scale` (0x2356: Positioned data +0x74 ×
  Positioned +0x474); and, for an attacker with a Monster component, at least the target's body + the attacker's
  size − the target's targeting size + 2 when that body is larger than the targeting size (the player: size + 3,
  `0x141a19050`). **This corrects the note that monsters do not set `use_melee_pattern_range`:** Monster.ot's Stats set
  it, `scale_melee_range_to_actor_scale` and `melee_swing_not_scaled_by_area_modifiers` for every monster (only
  `MonsterIgnoreMeleePatternRange.ot` clears it). So a monster's R is its pattern's length / 10.87 × its
  ModelSizeMultiplier / 100 (the Monster component writes it to Positioned data +0x74, `0x141da101e`; +0x474 is 1
  unless the Positioned creation data's flag 0x20 sends a scale, which the server does not), at least size + 3 against
  the player. The virtual stat (`0x1423255c0`, registered by `0x1400b3d60`) is a sum of conditional range stats only
  (melee_range_+, main_hand_weapon_range_+, melee_weapon_range_+, the weapon-type table `0x14444e430`, killed-recently,
  fortified, max-frenzy, one-handed, two-handed, dual-wielding, shield, five-nearby-enemies, projectile-hit-recently);
  no Act 1 variety's mods carry one (`MonsterVarieties` Mods, Mods2 and the rest), so it is 0 for them.
- **The swing's facing** (`0x141a15a20`, vtable +0x818): the action's +0x438 (the swing state's +0x18) is the 0x1c8's
  target cell (+0x150/+0x154) less the actor's cell, scaled to (vtable +0x808 + the object size unless +0x2cd) / its
  length and rounded floor(x + 0.5) per axis (`0x14016cb70`); +0x430 is the actor's cell. The sweeps turn from this
  rounded vector (`Poe2AnimationClock.SwingFacing`, the hand's maximum distance taken as MaximumAttackDistance).
- **Forward Rectangle (ported, `Poe2AnimationClock.RectangleProgress`).** `0x141a1bbb0` (Forward, not mirrored):
  L = R × 10.87 world units, f = the unit of R(c)·(0, −L), the cell centre O = (cell + 0.5) × 10.87 (`0x1421a3680`),
  S = R(c)·offset·scale + R(b)·local_offset·scale; a call with [p0, p1] hands `0x141a2e480` the segment
  O + S + f·L·p0 → O + S + f·L·p1 and the width (+0x20). There, everything × 0.092 into cells, a segment under 1e-4 is
  skipped, the quad is the segment ± n·width/2 (n = (−u.y, u.x)), its bounding box picks candidates (`0x14016cd20`)
  and `0x141a2e860` keeps one whose square of half side T (targeting size +0x1fa) round its cell (+0x444: the cell,
  not its centre) overlaps the quad on the x, y, u and n axes (a separating-axis test, `0x141535550` projecting the
  corners; touching counts). The progress ranges of successive calls follow each other, so the hit is the progress at
  which the sweep from 0 first touches the target. The Rotten Wolf's attack_02 (156.069 units, 121.387 wide, scale
  0.9): R = 12.92 cells, a player 4 cells ahead is touched at 1.5 / 12.92 = 0.116 of the sweep, 223 ms into the 866 ms
  clip. A lateral (Left/Right) Rectangle crosses the box with a line of thickness 1 (`0x141a1be01`): not ported.
- **A Cone with a width (ported).** As read before (`0x141a19ad0`), the apex moves back by R' − R along the centre line,
  now with R known; Forward Cones and Circles (`0x141a1b6db`, the ring `0x141a2f018`) stay gaps.

**Released effects (a hit that lands after the contact).** Some casts release something at their contact that hits
later; the contact is then the release, not the hit. Live 2026-11-30 (logs\gateway.log, 19:15): the Vile Hag
(UrchinHag1, Clearfell) cast skill 0x104 and our `0x1cd` followed 33 ms later (02.639 → 02.672, 04.290 → 04.323,
07.689 → 07.722), the client applying it at once (hit-timing-session2/3: `now_flag` 1, ~30 ms after StartAction); no
blast was shown, so the damage read as belonging to nothing, seconds after the 2.67 s cast ended. What the data says:
- Skill 0x104 is GrantedEffects 6936 `UrchinCollectorDelayedBlast` (ActiveSkills `delayed_blast`, client class
  "DelayedBlast", CastTime 2500, cooldown 5000, stat set 6715 with no delay, duration or radius stat). The clip is
  `spellcast_01` (Hag1/Hag2.ao, 2666 ms, `contact` 0): the release at the cast's start.
- The class: "DelayedBlast" is registered by `0x1413e94e0` (`0x1413e9bfe`, `call 0x14198dcd0`) with the action
  factory `0x1413f4160` (id 0x7c41, the action id the tracer logged; vtable `0x1431cfbb0`, base `0x141a455a0`) and the
  resource list `0x1413e72f0`. The action itself only picks the clip (`0x1413e7070`, vt+0x720: art variation 1–3 →
  Animation 0x2b SpellAreaOfEffectFire, else 0x21 SpellAreaOfEffect, the 33 the tracer saw).
- The art: GrantedEffects +0x9f (schema `_21`) is the skill's default `skill_art_variation`: the skill stat builder
  writes it as stat 0x153 when non-zero (`0x141e9696a`; the Mtx skills confirm the column: MtxPolymorphCat1..5 11..15,
  MtxCoinFlip* 1..3). 6936 has 10. `0x1413e7120` maps the variation (a jump table at `0x1413e72c8` on variation − 1)
  to a MiscAnimated HASH32 (loaded through `0x1401d59d0` / `0x1423f5da0`): 1 AvariusDelayedBlast, 2–3
  GoreDelayedBlast, 4 AnkhDelayedBlast, 5 ElderGuardianHolyDelayedBlast, 6 PillarsOfVastiriDelayedBlast, 7
  BetrayalJanusDelayedBlast, 8 AtlasExileBoss1DelayedBlast, 9 SanctumPurifierDelayedBlast, **10 HagDelayedBlast
  (`0xab846421`, row 5322)**, else DelayedBlastEffect. No other code names these hashes (an immediate search of the
  image finds only `0x1413e7280`): the client preloads the art and never plays it; **the server places it**, as a
  MiscAnimated effect object (11-skills.md, the effect script `0x142087910`).
- HagDelayedBlast's .ao, `Act1_FOUR/UrchingCollector/UrchinCollector_Blast_02.ao` (rig `flameblast/rig_match.amd`,
  version 2: `animate` 2670 ms, `cancel` 250 ms): its server-side AnimationController gives `animate` a `contact` at
  **1.470 s**; the client part agrees (Explode sound 1.419 s, the explode particles and a screen shake at 1.469 s). Its
  2.67 s matches the cast's 2.666 s clip: the rune is laid at the cast's start, bursts during the cast and fades as it
  ends. MiscAnimated column 4, the radius its art is drawn for: 300 world units (27.6 cells).
- So the hit lands 1.47 s after the release, ~1.47 s after the 0x1c8, not 0 ms.
The server (`Poe2MonsterSkills.ReleasedData`, `MonsterMove.Released` / `LandsAfterSeconds`, `KitUse`'s Area case):
at the release it creates the .ao as a `Metadata/Effects/PermanentServerEffect` (Positioned, BaseEvents, Animated: the
NPC objects' layout, `ServerObjectPoe2`) at the target cell, removed (0x2fa) when its 2.67 s clip ends; the hit
(`0x1cd`, then the damage) goes to the player within the radius at release + 1.47 s, if the hag still lives. The radius
is the skill's radius stat, else the art's (300 units) instead of the kit's default 12 units. Switch:
`Game_POE2_RELEASED_EFFECT_OBJECTS=0` drops the object (the timing stays). Data: `monster_skills.py` writes
`released` (`DELAYED_BLAST_ART` mirrors `0x1413e7120`). Tests: `MonsterSkillsPoe2Tests` (the hag's kit, the session's
object, hit and removal, the generated entry).
- *Other kit moves of the same kind* (static survey of the 303 kit skills): only the delayed blast is built. Not done:
  `utula_remote_slam` (the Tendril Sentinel's OssuaryWitchRemoteHandSlam, art variation 2,
  `base_skill_effect_duration` 700): its resource list `0x14158aab0` / `0x14158bc30` preloads OssuaryWitchRemoteSlam1/2
  (a travelling upheaval) and OssuaryWitchRemoteSlamImpact (row 2933, radius 90), whose .ao have no `contact`, so the
  travel time is not in the data read so far; the crossbow bursts and rains (`incendiary_shot`, `fragmentation_rounds`,
  `rain_of_arrows`, `rain_of_spores`: ranged areas at 60 % of the cast, their projectiles not flown); the boss
  framework's delayed blasts (EASWifeMonsterDelayedBlast's 1.2 s is ours; most of their MiscAnimated .ao files are not
  in the bundles). The larva's mortar is not one: the client draws its shell itself (*Monster projectiles* below); the
  whole survey is Agents/docs/poe2-monster-skill-delivery.md.
- *Not known:* the real damage radius (the art's is used); when the server plays the `cancel` clip (the caster's death
  or stun is the likely cause; ours: a dead hag's blast does no damage, the rune stays to its end); ServerEffect.ot's
  LimitedLifespan data (hence PermanentServerEffect and a removal).
- *Live check:* in Clearfell with `Game_POE2_MONSTER_SKILLS=1`, let a Vile Hag cast: the flame rune should appear
  under the player at the `0x1c8`, the gateway log should show `0x2f7` with the `0x1c8`, the `0x1cd` about 1.47 s later
  (with the explosion and screen shake) and `0x2fa` about 2.67 s after the `0x2f7`; standing out of the rune takes no
  damage. If the client drops on the `0x2f7`, set `Game_POE2_RELEASED_EFFECT_OBJECTS=0` and report it.

**Monster projectiles and other delivered effects (2026-12-01).** Live 2026-12-01 (logs\gateway.log, the Mud Burrow
G1_3 from 06:40): the ranged Flesh Larvae (HuhuGrubLarvaeRanged1) played their ranged attack, but no shell was seen.
The server sent each mortar as `0x1c8` skill `0x103`, flags `0x0408`, from the larva's cell at the player's cell, a real
sequence (e.g. 0x102c at 37.723: (825, 758) → (842, 767), sequence 0x8001), nothing on that larva until its `0x1cd`
1.28 s later (kind 0x01, no sequence); 34 mortars, 27 such hits. What the client does with a monster projectile:
- *The client draws it; no server sends one.* `Metadata/Projectiles/Projectile.ot` (every projectile's base) has
  `BaseEvents { no_serialise = true }`; GGG's PoE1 server sent no object for a Sand Spitter's mortar either
  (Agents/docs/dev/ranged-monster-actions-port.md). The shell is not a Hag-style server effect.
- *The chain, static, build 26744644.* The action's animation-event handler `0x141a48fd0` calls the action's vtable
  `+0x7b8` on the clip's `contact` (hash `0x9b8d`, when its `+0x360` is 0). For a projectile action that is
  ProjectileAction OnContact `0x141b190f0` (MonsterMortar's `+0x7b8` `0x141beb010` first stores
  `monster_mortar_number_of_forks`): unless `projectiles_rain` (`0x2668`), it takes the event's position
  (`projectile_uses_contact_position`) and fires (`0x141b19860` → the volley `0x141b19bd0`). The volley's count is
  `number_of_projectiles_override`, else vtable `+0x918` (MonsterMortar `0x141beae10`: 1 when its MonsterMortar row's
  byte `+0x38` is set, else `0x141b1b390`): `virtual_base_number_of_projectiles` (`0x142339653`: max(1,
  `base_number_of_projectiles`) while `skill_fires_projectiles`, else 0), and `skill_fires_projectiles` is virtual
  (`0x14238fd10`: `skill_projectiles_are_arrows` or `base_is_projectile` or `show_number_of_projectiles`). The larva's
  stat set 5510 has `base_is_projectile`: one shell. Each projectile is spawned by vtable `+0x958` (`0x141b29550`:
  the type from the action's `+0x498`, a terrain check of the spawn cell, `0x141b2963c`), the action takes the entity
  at `0x141b22030`, and MonsterMortar aims it at the cell (`0x141beb230`, slot `+0x8c8`, "mortar_projectile_distance_
  override"). The firing action is a detached clone (`0x14142b780` / `0x141987cd0`, PORTING's projectile hits of
  2026-12-01). Nothing on the way reads the network: no check of the sequence, the flags or a target object was found.
- *The shell's data.* ActionTypes `MonsterMortar` (id `0x8af4`) is registered at `0x141448d25` with the factory
  `0x14144a770` (vtable `0x143301ae8`; is_trap / is_remote_mine / is_totem / skill_is_deploy_skill pick other
  classes) and the resource list `0x141538b40`, which, as the row lookup `0x141beb1b0` ("MonsterMortar Variation not
  recognized"), reads stat `0x1733` `skill_behaviour_variation`. The skill stat builder writes that stat from
  GrantedEffects `+0x9b` (schema `SkillID`, `0x141e9699f`, next to the art variation's `+0x9f`). HuhuGrubLarvaeMortar's
  is 1000: MonsterMortar 1000 → Projectiles `Metadata/Projectiles/HuhuGrubLarvaeMortar` (Mortar.ao, 750 units/s,
  UseTargetLocation). `monster_skills.py` now writes it as the skill's `projectile` (+ `mortar`: 1000).
- *The stance.* The larva's ACT (HuhuGrubLarvaeLarge.act) has `SpellProjectile` only inside `stance stance2`
  (`static_spell_projectile_01`, 1300 ms, `contact` 666 ms), and MonsterVarieties gives HuhuGrubLarvaeRanged1 Stance
  "stance2": the client creates it in that stance (the ranged animation the player saw exists in no other).
  `animation_clips.py` read top-level keys only, so the server had no clip for the mortar and released it at 60 % of
  the 1.3 s cast (780 ms). It now reads the variety's stance block over the top-level keys (`act_block`, `"stance"` in
  the file; 184 of 645 varieties have a Stance, 169 change keys); other stance blocks stay out. The shell now leaves at
  666 ms.

**Built** (`InstanceSessionPoe2.MonsterProjectileHit`, `KitCircle`'s `projectileSequence`, `MonsterShot.Sequence`):
- A monster projectile's hit (the wave-45 throw, a kit projectile, a boss shot, a mortar's landing) names the action
  that fired it: kind 0x31, that `0x1c8`'s sequence, the first detached clone (index 2), as GGG's PoE1 server sent the
  Sand Spitter's mortar hits (kind 3, skill index 2, the spit's sequence) and as the player's projectile hits do since
  this morning. Without it the client played the hit with no action at all (no impact of the shell). Same switch as the
  player's: `Game_POE2_PROJECTILE_HIT_ACTION=0` (or `Game_POE2_ACTION_SEQUENCES=0`) restores kind 0x01.
- The mortar flies at its projectile's speed (69 cells/s for the larva) instead of our 40 cells/s.
- `scripts/re/frida/poe2-projectile-trace.js` logs every step of the chain above (contact → OnContact → count →
  volley → spawn → entity → mortar cell), to find live where the larva's shell stops.
- The audit of all 303 kit skills by delivery is `Agents/docs/poe2-monster-skill-delivery.md`
  (`scripts/re/poe2/monster_skill_delivery.py`).

**Why no monster projectile was drawn (2026-12-03, static; `Poe2SkillRecordStats`).** The count above was not 1: it
was 0, for every monster projectile skill (the larva's shell, Beira's 13 shards and spear, every kit and boss shot),
because the client takes a skill's stats from its Actor record only, and our monster records carried none:
- *A skill's stats are its record's.* The record reader `0x1421991a0` builds the skill's stats object (vtable
  `0x143595e50`, constructor `0x1426befd0`) from the record's compact list over the owner's stats; its lookup
  `0x1426bf120` binary-searches that list, then asks the parent. An action's stats (`0x141980e30` → `0x141980eb0`) are
  that object unless the action has its own (`+0x1e8`), which only the server side fills (`0x141982140` returns at
  once when the client flag `0x1445e25c5` is set). The skill stat builder `0x141e96660` (stat set stats, then
  GrantedEffects `+0x9b` / `+0x9f` / `+0xa3` → `skill_behaviour_variation` / `skill_art_variation` /
  `damage_hit_effect_index`) runs only for preloading (the variety's resource walk `0x141d9f780` → `0x141da0920`, and
  `0x141e4ad10`): it is what GGG's server sends, not what the client computes. (The dodge roll showed the same: its
  travel distance had to be in the record, *Dodge roll*.)
- *The count.* `0x141b1b390` = max(`object_innate_minimum_number_of_projectiles_to_fire_is_1` ≠ 0,
  `virtual_base_number_of_projectiles` (+ arrows, + `0x141b1b230`'s `unscaled_number_of_additional_projectiles` and
  `combined_projectile_count_+permyriad_final`)); the volley `0x141b19bd0` returns at `0x141b19c93` when it is 0, before
  it creates the clone (`0x141b19ecf`). The player fires because Character.ot's Stats set
  `object_innate_minimum_number_of_projectiles_to_fire_is_1 = 1` (so Spark's clone exists live); Monster.ot does not
  (only RogueExileBase.ot), so every monster volley was empty. The virtuals are the client's calculators:
  `skill_fires_projectiles` (`0x14238fd10`, registered at `0x1400d4fe0`) = `skill_projectiles_are_arrows` or
  `base_is_projectile` or `show_number_of_projectiles`; `virtual_base_number_of_projectiles` (`0x142339540`, registered
  at `0x1400ba520`) = 0 without it, else max(1, `base_number_of_projectiles`) (with
  `lightning_strike_base_number_of_projectiles_per_power_charge`: removed charges × it + the base, at least 0).
- *The type* comes from the record too: MonsterProjectileSpell's factory reads `monster_projectile_variation` at
  `0x14144a526` into `+0x6a0` (the MonsterProjectileSpell row), MonsterProjectileWeapon's `+0x7b8` at `0x141bfac42`,
  MonsterMortar `skill_behaviour_variation` (`0x141beb1b0`). With no stat every one looked up variation 0.
- *The urchins* fire through the same chain (MonsterProjectileWeapon `+0x7b8` `0x141bfac20` → `0x141b190f0`), so their
  stones cannot have been drawn either; what UrchinSling.ot does at the contact is hide the rock in the sling
  (`on_event_contact_for_projectile_01 = { HideMeshSegment( UrchinMonster_RockShape ); }`). The Vile Hag's rune is a
  server object (*Released effects*), not a projectile.

Built: a skill whose stat set fires projectiles (the calculator's rule) or a MonsterMortar kind carries, in its record
(`GrantedSkillPoe2.SkillStats`, after the hand's stats, never copied into the monster's Stats component), its stat set's
constant stats, its implicit flags (1), `skill_behaviour_variation` / `skill_art_variation` /
`damage_hit_effect_index` from GrantedEffects `+0x9b` / `+0x9f` / `+0xa3` when not 0 (monster-skills.json and
bosses.json now write them as `skillId`, `artVariation`, `hitEffect`; a kit mortar falls back on its `projectile.mortar`
until the files are regenerated), and the two virtuals above. The keys are Stats row + 1
(`Poe2SkillStatKeys.cs`, written by `scripts/re/poe2/skill_stat_keys.py`). Kits (`Poe2MonsterSkills.Build`) and bosses
(`Poe2Bosses.SkillsFor`) both; a part started by S→C `0x1f9` (`Act1BossScripts.TriggeredParts`: Candlemass's candle
rain, Asinia's spirit mortars) is an action of the same record, so it gets the same stats. On by default,
`Game_POE2_PROJECTILE_SKILL_STATS=0` sends none. Since 2026-12-04 the record also carries
`unscaled_number_of_additional_projectiles` from its decoded calculator (`0x142338b80`, "Projectile count and monster
projectile flight" below), so a skill with `number_of_additional_projectiles` (98 skills) fires them all. Not done: the
GESSPL per-level AdditionalStats (four projectile skills: MPAMudBurrowerBloodProj, the Doryani crystal tosses, RapidShotIncendiaryBolt)
are not in the json. The Geometry kinds' records carry their row, arc stat and area factor too (*GeometryAttack and
GeometrySpell: the record and the shape*, below).

**Still not known.** Whether anything later in the chain stops a draw: the spawn's type check (object type `+0x2d0` = 2
with the client flag, `0x141b29617`) and terrain check (`0x141b2963c`), and OnContact's line walk to the target
(`0x141a325c0`). Run the tracer: an `on_contact` without `spawn` points at
OnContact's own branches (`+0x4b8`, the target terrain check `0x141d1af50` / `0x141d1d070`), a `spawn` without
`entity` at the spawn's terrain check, no `event` at all at the contact never reaching the action. The mortar's ground
speed as its arc's (the arc is built in `0x141beb230` from the MonsterMortar row's `+0x4e`, `+0x67`, `+0x3c`, not
decoded) is assumed. A stance change later in a fight (a boss's ChangeToStance1 with `Game_POE2_BOSS_BASIC_ACTIONS=1`,
the larva's own HuhuGrubRangedStanceChange, which the kit does not use) is not followed: the clips stay the creation
stance's. *Live check* (Mud Burrow, `Game_POE2_MONSTER_SKILLS=1`, the regenerated `monster-skills.json` and
`animation-clips.json`): the larva's `0x1c8` 0x103, its `0x1cd` with kind `0x31` and the same sequence about 0.67 s +
distance / 69 cells/s later; with the tracer, one `spawn` and one `entity` per mortar.

**Projectile count and monster projectile flight (2026-12-04, static, build 26744644; `Poe2ProjectileCount`,
`Poe2MonsterVolley`).** A monster's projectile hit the player wherever the server's own straight line passed within the
row's CollisionRadius + 1.5 cells of the player (ours), a mortar at the player's cell after distance / speed, and a
volley was always one projectile; a player's projectile gem fired one on the client (its record carried no count) while
the server flew the gem's and supports' count. Now:
- *The count* (`0x141b1b390`, the base action's vtable `+0x918` `0x141b1b510`; the volley `0x141b19bd0` takes
  `number_of_projectiles_override` 0x16a8 first): b = `virtual_base_number_of_projectiles` (+ `base_number_of_arrows`
  for an attack with `skill_projectiles_are_arrows`; the action's kind is its vtable `+0x10` `0x141988e30`: 0 with
  ActiveSkillType row 1 Attack, 1 with row 2 Spell, else 2, read through `0x141e955b0` / `0x140a6c500`), m =
  `object_innate_minimum_number_of_projectiles_to_fire_is_1` ≠ 0; `number_of_projectiles_does_not_get_modified` gives
  max(m, b); else n = max(0, `0x141b1b230`(b, apply 1, extra 0)) and, with `virtual_maximum_number_of_projectiles` M,
  min(M, max(n, m)), else max(m, n). `0x141b1b230`: unless `modifiers_to_projectile_count_do_not_apply`, trunc((100 +
  extra) / 100 × (10000 + `combined_projectile_count_+permyriad_final`) / 10000 × (b + the action's `+0xad8`
  (`0x141b1b4e0`: action fields a server-started cast leaves 0) + u)) in single precision, at least 0, u =
  `unscaled_number_of_additional_arrows` for an arrow attack, else `unscaled_number_of_additional_projectiles`. A
  MonsterMortar (`0x141beae10`) fires one when its row's byte `+0x38` is set.
- *`unscaled_number_of_additional_projectiles`* (calculator `0x142338b80`, registered at `0x1400ba2b0`):
  `number_of_additional_projectiles` + (`base_number_of_projectiles_in_spiral_nova` − 1 when set) +
  `additional_1_projectile` ≠ 0 + an attack's `attacks_`, a melee skill's `melee_attacks_`, a totem's `totem_`, a spell's
  `spells_number_of_additional_projectiles`, a spell projectile skill's
  `spell_projectile_skills_fire_X_additional_projectiles_in_a_circle`, and the hit-recently, movement-recently, mirage
  archer and retreating-throw (last movement skill 0x216) ones. The types enter as their ActiveSkillType FlagStats
  (`skill_is_attack`, `casting_spell`, `skill_is_projectile_skill`, `skill_is_melee_skill`).
  `unscaled_number_of_additional_arrows` (`0x1423393a0`): that + `number_of_additional_arrows` + the dash and 3000
  accuracy conditionals.
- *Checked* against the client's own code under unicorn: `scripts/re/poe2/projectile_count_vectors.py` runs
  `0x142338b80`, `0x141b1b230` and `0x141b1b390` with their stat lookups hooked (the action's stats object
  `0x141980e30` → vtable[0]; the calculator's `0x1426c23a0`, `0x1422073c0`, `0x142207440`), 26 vectors in
  `ProjectileCountPoe2Tests`.
- *The records* carry what the client would compute, since its record lookup runs no calculator: monster and boss
  projectile skills `unscaled_number_of_additional_projectiles` (with their `types` from monster-skills.json); a
  player's projectile gem (its main stat set fires projectiles) `skill_fires_projectiles`,
  `virtual_base_number_of_projectiles`, `unscaled_number_of_additional_projectiles` (with its compatible supports'
  `number_of_additional_projectiles`) and its release and fan stats (`Poe2SkillRecordStats.PlayerProjectileStats`). The
  server's player count is the same formula with Character.ot's innate minimum of one; an attack's volley fans with the
  client's fan (`AttacksPoe2.ClientVolley`, default width 60) instead of 8° steps.
- *The range* (`0x141b1ba30`, read by the launch `0x141b20070` at `0x141b205cb` unless the Projectiles row's
  UseTargetLocation, vtable `+0xa88` `0x141b22010`): `projectile_maximum_range_override`, else
  `projectile_maximum_duration_override_ms` × the speed (vtable `+0x970`, cells per second) / 1000, else max(0, 1 + an
  attack's `projectile_attack_range_+%` / 100) × 150 (`0x143623888`); the launch scales the vector to the fan point (when
  at least 0.1, `0x143622a14`) to that × 250/23 units. With UseTargetLocation the projectile flies to its fan point.
- *The speed* (vtable `+0x970`, `0x141b2d400`): the row's ProjectileSpeed (`+0x38`, `0x141b2d3b0`) × 0.092 × (1 + the
  virtual `projectile_speed_+%` (`0x141b2d280`) / 100) × the action's `+0x4cc` (1 when 0) / the scale divisor; a monster
  record carries no virtual speed, so the row's speed.
- *A monster volley* (`Poe2MonsterVolley`): released from the monster's cell centre at the action's target cell
  (`Poe2Projectiles.Fire`; the monster clips carry no contact position, so `projectile_uses_contact_position` starts 30
  units ahead, logged as a gap), fanned (`Poe2Projectiles.Fan` with the skill's fan stats), each projectile the clone 2 +
  k, stepping its cells (`LineCells`, the k-th at k / steps of its time) and touching the player when (e − c)² <
  (max(4 + r + 1, 1) − 1)² with the row's CollisionRadius r and the player's body (Character.ot secondary_object_size 4).
  The server tests each cell when the projectile reaches it against the player's cell then: the hit (`0x1cd` naming that
  clone) and the damage go out only on a touch; a wall (the walk map) stops it. Kit shots, wave 45's throws and a boss's
  own projectile (`BossShoot` without a script speed) fly this way.
- *A mortar shell* (MonsterMortar's start, vtable `+0x8c8` `0x141beb230`): its arc branch (the speed from the shell
  .ao's contact time, the `projectile_spread_radius` scatter from a TinyMT seeded at `0x1419a7c20` with eight words)
  runs only when its sixth argument or the action's `+0x6bd` is set. The volley from the contact passes 0 down
  (OnContact `0x141b19767` → the release `0x141b19860`'s fifth argument → the volley's eighth → the spawn `0x141b29550`
  → `0x141b20070`'s seventh → `+0x8c8`'s sixth), and `+0x6bd` is set only around a fork (`0x141beb160`). So the first
  shells take the plain branch (`0x141beb34e` → `0x141b23500` at the projectile's speed): each flies to its fan point
  (the MonsterMortar rows' projectiles have UseTargetLocation) and its area strikes there after |point − spawn| / speed,
  naming its clone. The Fungus Behemoth's three shells fan round the aim.
- *Data*: `monster_skills.py` writes each skill's `types` and its projectile's `useTarget` and a mortar's `single`;
  `monster_varieties.py` the ranged `useTarget`. Without `useTarget` (an older file) the earlier line flies and a gap
  is logged.
- Switches: `Game_POE2_PROJECTILE_COUNT` (on: the counts and records), `Game_POE2_MONSTER_PROJECTILE_FLIGHT` (on: the
  client's flight). Not seen live. Not ported: the forks' arc and scatter (`monster_mortar_number_of_forks`), ballistic
  projectiles' gravity (`projectile_ballistic_*`) and height, `use_scaled_contact_offset`, monster contact positions,
  a monster without a kit (its record has no stat set, so the client fires 0 and the server flies one), the
  conditional additional projectiles the server does not track (hit recently, movement skills, mirage archer, totems),
  and the player's passive and gear `number_of_additional_projectiles`.

**Spawned objects of the regular monsters (2026-12-03).** The SpawnObject parts of the Act 1 monsters are created by
the server, as Beira's spikes (wave 76, *Spike fields*: every SpawnObject row has `+0x4d` = 2, which the client's spawn
check `0x141afa320` refuses while its flag `0x1445e25c5` is set). `monster_skills.py` now writes each kit skill's
GeometryTrigger, SpawnObject and TriggerBeam rows (`trigger`, `spawn`, `beam`, from `spawned_objects.py`), and the kit
(`Poe2MonsterSkills.SpawnsOf`, `InstanceSessionPoe2.KitSpawns`) creates the objects; `Game_POE2_SPAWNED_OBJECTS=0`
turns them off for the kits too. Decoded statically (build 26744644):
- *FungalCascade* (the Fungal Proliferator; GeometryTrigger row 351, SkillID 1007 → FungalCascadeSpawn, SpawnObject
  row 24 → FungalMine1–3, the types `FungalBurstCascade1–3`): six waves over 500 ms from the cast's first contact
  (mode 2), shape 3, origin 6, direction 3, outer 30, inner 5, the distance generator type 4 with step 8, `+0x87` set,
  no reachability test (`+0x92`). *Origin 6* (`0x141a0a7e0`'s case `0x141a0a943`): the caster's cell plus its facing
  scaled to the row's `+0x40` cells (9 here; `0x14016d170` → `0x141df2f10`: the facing (cos, −sin) of Positioned
  `+0x44c`, × 10.869565, × the distance, × 0.092, each floored; negated when the action's stat `0x266d` is set, vtable
  `+0x530` `0x14197d470`), plus the start position's offset from the caster. *Shape 3, a line* (`0x141a0bc61`): the
  arc slot `+0x488` takes the row's inner (the width) and the span `+0x4a4` its outer (the length) (`0x141a0ae3e`); a
  point is the origin + the direction (`+0x464`) scaled to b′ × the length + its perpendicular (−dy, dx) scaled to
  (a − ½) × the width (`0x14016cc10`: each component floor(x + ½)), b′ the distance value (b^(1/e) for an exponent
  other than 0 and 1) minus ½ when `+0x87` is set. (The Act 1 boss audit decoded the same line independently; the merged `GeometryTriggerRun` keeps one: the client's integer direction `+0x464` scaled in single precision by `0x14016cc10`, which a double unit vector misses at the ½ boundaries, e.g. after the `+0x48` turn, which the client rounds per component.) So the cascade is a line of six mushrooms 8 cells apart, the first
  9 cells in front of the caster, along target − that point, one every 83 ms. The mushrooms' type
  (FungalBurstCascade.ot: Positioned, StateMachine `burst`, BaseEvents, Animated, Transitionable) grows over its
  default clip `animate` (1000 ms); its only scripted change is `on_state_burst_1` (animate_01, then hidden). Neither
  FungalCascade nor FungalCascadeSpawn has damage stats; which server event sets `burst` and with which skill (the only
  candidate in the data, FungalBurstDaemon's FungalMineExplode 10654, is tied to them by name only) is not in the
  client. Built: the mushrooms, removed when `animate` ends (ours, as the IceSpike's removal); no burst, no damage.
- *TBTwigMonsterPodBeam* (the Skeleton Spriggans; TriggerBeam row 54, SkillID 1025): the class "TriggerBeam"
  (registered at `0x1413eb50e`, creator `0x1413fa8c0`, vtable `0x14329b180`, the row at `+0x418`). Its contact (vtable
  `+0x7b8`, `0x1414ec250`) first moves the action's target location (`0x141b58350`) only when the row's `+0x39` is set
  (a random point `+0x3d`…`+0x39` cells from `+0x428`, 20 tries of the reachability test `0x141d1d070`), then draws a
  client-local beam (`0x141b585c0`: MiscBeams `+0x14`) from the caster's bones (`+0x5c`, R_Weapon / L_Weapon) to the
  target object (`+0x45` set) or the target location `+0x150` (`0x1414ec5b0`). Row 54 has `+0x39` = 0 and `+0x45` = 0:
  the beam ends on the action's own target location, and the triggered SOTwigMonsterVinePod (its
  `generic_skill_trigger_id` 1 = the beam's `generic_skill_trigger_skills_with_id`; SpawnObject row 10, placement 4: the
  triggering action's target location) places one pod there per contact (unarmed_beam_01: one `contact`, 559 ms). The
  pod (`seed_Thorn.ot`: Positioned, BaseEvents `server_only`, Animated `seed_Thorn.ao`) is removed when its default
  clip emerge_01 (416 ms) ends (ours); its explosion (seed_Thorn.ao's cast_01 has a `contact` at 644 ms,
  GSTwigMonsterVinePod's GeometryAttack row 912 draws `TwigMonsterSeedExplode`) is played by the server's AI, whose
  timing is not in the client: the hit stays the kit's circle at the target at the beam's contact, for
  GSTwigMonsterVinePod's own spell damage (BaseEffectiveness 2.5).
- *AzmeriPictBowRainOfSpores* (the Cultist Archer): not built. Its SkillID is 0 (no class row); the class
  "RainOfSpores" (registered at `0x14147834e` with the creator `0x14147e600`, vtable `0x1431e74e0`; its `+0x444` holds
  the `contact` event hash `0x9b8d`) draws client-local arrows: per arrow index (`0x141438ed0`, under 10) a `shooting_up` one from the bow, and
  `0x141438d00` a falling one at the action's target location `+0x150` with a random heading (the client's own rand,
  `gs:[0x58]` + 0x170: not the server's). Where the server places SOAzmeriPictBowSpore (SpawnObject row 12, placement
  4, the BloomPod type, whose default clip `emerge_01` has a `primed` event at 1 s and whose rig gives no length) for
  `base_number_of_arrows` 2 is the server's: not derivable from the client. The kit keeps its circle at the target.

**GeometryAttack and GeometrySpell: the record and the shape (2026-12-04, static; `Poe2GeometryAttack`,
`Poe2SkillRecordStats`).** Every monster and boss skill of ActiveSkills `geometry_attack` / `geometry_spell` (and their
`_channelled` kinds: ActiveSkills ActionType 241 "GeometryAttack" / 242 "GeometrySpell") is the client's Geometry action
class: creator `0x14147e330` (registered for both names at `0x1414782c4` / `0x1414782de`), constructor `0x141998e60`,
vtable `0x14336a2f0`. 1618 boss and 277 kit skills; with GeometryTrigger, GeometryProjectiles and GeometryMortars
(GeometryTrigger's creator `0x1413fbfa0` looks its row up the same way at `0x1413fc0ef`) every Geometry* kind finds its row
by its record's `skill_behaviour_variation`.
- *The row* (GeometryAttack.datc64, 338-byte rows, found by its first column = GrantedEffects SkillID): the constructor
  reads `skill_behaviour_variation` (stat `0x1733`) from the action's stats and keeps the row at `+0x548`
  (`0x141999054`), its GeometryChannel at `+0x418` and its ExecuteGEAL (`+0x101`) at `+0x558`. Our records carried no
  stat for these skills (only projectile and mortar kinds got theirs in c472d19), so every slam, cone and wave the client
  drew used the row whose Id is 0, whatever the skill. Every Geometry* kind's record (`Poe2SkillRecordStats.GeometryKinds`)
  now carries `skill_behaviour_variation` (also with `Game_POE2_SKILL_VARIATION_STATS`, 14eb111, which gives every skill
  its GrantedEffects variations), `geometry_attack_arc_angle` and the action's area factor (below) when not 0; the stat
  set stays off, as for every skill that fires no projectile. The list is sorted by key.
- *The stats the class reads* (every `call r8` with a stat key in the class's own vtable slots and their callees, 3
  deep): `skill_behaviour_variation`, `geometry_attack_arc_angle` (`0x1962`, `0x1419a0090`: added to the row's arc) and
  `total_skill_area_of_effect_radius_+%_including_final` (`0x1450`, through `0x14197cec0`: the factor (100 + it) / 100;
  the function's other inputs, vtable `+0x4b8` `0x141a45ff0` and `+0x4c0` `0x141a460c0`, read combo, seal and totem
  stats no monster has). The client takes stats from the record only, so the server computes that virtual stat as the
  client's calculators do: `0x1422e7c70` (registered at `0x1400a5160`) = round(isqrt(100 × max(0, 100 +
  `total_skill_area_of_effect_+%_including_final`)) (`0x141979980`) × max(0, (100 +
  `active_skill_area_of_effect_radius_+%_final`) / 100) × max(0, (100 + `blight_tower_skill_area_of_effect_radius_+%_final`)
  / 100) − 100), and that input `0x1422e7b50` (at `0x1400a5100`) = round((100 + `skill_area_of_effect_+%`) × max(0, (100 +
  `skill_area_of_effect_+%_final`) / 100) − 100), single precision, rounded half away from zero; `skill_area_of_effect_+%`
  is the sum `0x1422e5410`, which adds `base_skill_area_of_effect_+%` as it is (`0x1422e690a`; its other terms are stats
  no monster skill has). 78 geometry skills have an `active_skill_area_of_effect_radius_+%_final`, 8 a
  `base_skill_area_of_effect_+%`. The monster's own area modifiers (rare mods) are not added.
- *The placement* (`0x14199ead0`, at the contact: vtable `+0x7b8` `0x141999a00` → `0x14199a580` → `0x14199a8b0`): the
  centre is point(`+0x2c`) (`0x14199faf0`), plus `+0xf8` / `+0xfc` turned by the facing's angle a (Positioned `+0x44c`;
  (cos a·f8 − sin a·fc, cos a·fc + sin a·f8), `0x14199ecb2`); the direction is point(`+0x39`) − point(`+0x3d`)
  (`0x14199f490` subtracts what `0x14199eef0` wrote into the zeroed vector), turned by `+0xf4` degrees (`0x14199ee03`),
  the caster's facing when zero (`0x14199ed4b`). One point enum for all three (jump tables `0x1419a0058`,
  `0x14199f45c`, `0x14199fab4`): 2 the caster's cell (the action's start for `+0x3d`), 3 the contact event's locator on
  the caster (`0x141df3bb0`: the event's offset `+0x48` turned by the caster, `0x141df3860`), 4 the action's target
  location (`+0x474`), 5 the target object's cell, 6 the caster's cell + its facing × `+0x41` cells (`0x14016d170`), 10
  another locator (`0x141d49530`), 11 the parent action's target, 12 the start position; 1, 7, 8, 9 assert
  (`0x14219ef40`); 13 none. Origins in the data: 2 (91), 3 (460), 4 (291), 10, 11, 12.
- *The sizes* (grid cells): `+0x30` the radius and the rectangle's length (0: the distance from the action's start
  `+0x46c` to its target `+0x474`), `+0x34` the rectangle's width (`0x1419a0170`: else `+0x30`) or the ring's inner
  radius (`0x1419a0270`); `+0x45` lets the area factor scale the radius, the width and the inner radius (`0x1419a0320`,
  `0x1419a0170`, `0x1419a0270`), `+0xa3` the length (`0x1419a0410`), and `+0xec` the actor's scale scales all of them
  (Positioned data `+0x74` × Positioned `+0x474`: ModelSizeMultiplier / 100). `+0x71` the arc in degrees (+
  `geometry_attack_arc_angle`, × π/180; not above 0: a full turn). So GSCarrionCroneSpikeExplode (Id 10685, row 1649) is a
  10-cell circle round its target location (`+0x24` = 100 was its expansion, not a radius; it was our 4 cells).
- *The collection* (`0x14199c890`, its switch on `+0x28`), T the target's Positioned `+0x1fa` (its targeting size, the
  player's 3), d its cell − the centre, sizes truncated (`cvttss2si`): 1 a circle |d|² ≤ (r + T)² (`0x1419aba90` →
  `0x1419af640`); 2 a sector: that and d within ± half the arc (`0x1419a5330` builds the two edge normals of the
  direction turned by ±(π/2 − half); `0x1419ade10` takes the smaller dot product, the larger for an arc over π, ≥ 0; no
  T); 3 a rectangle from the centre's cell middle towards centre + direction, the length rounded per component
  (`0x1419abdf0` → `0x14016cb70`), the width across (`0x1419afad0` → `0x1419ab070`), against the square ±T round the
  target's cell on the world axes and the rectangle's (`0x1419aae30`); 4 a ring sector max(inner − T, 0)² ≤ |d|² ≤
  (outer + T)² and the sector (`0x1419aeb60`); 5 (four rows) is not built. Each target once (the action's hit list,
  `0x14199aff0`).
- *The expansion*: `+0x7a` = 0 collects the whole shape at the contact (`0x14199a9d5`). Otherwise the shape grows over
  `+0x24` ms (`+0x4fc`; with `+0x111` the length / `+0x24` cells per second, `0x14199a1b0`; divided by the action's speed
  with `+0xf3`, `0x14199a150`) in steps of `+0x7a` ms (`+0x504`), each collecting a band [from, to] of it
  (`0x14199c890`'s fraction arguments): circles and sectors a ring [r·from, r·to], rectangles the stretch [L·from, L·to],
  rings [inner + (outer − inner)·from, …]; `+0x9f` 2 and 4 mirror the fractions (1 − to, 1 − from), 3 and 4 instead turn a
  sub-sector (to − from) × the arc wide by (from + to − 1) × the arc / 2 (a full turn for circles and arc-less rings).
  The timer that advances the fractions (the functor `0x143403d48`, its call `0x1419b05b0` → `0x14199aff0` is the hit
  callback) was not traced: the server collects step k (fractions (k − 1)·step / E … k·step / E) when the expansion
  reaches its end. A rectangle swept round its arc (`+0x9f` 3 / 4, six rows) is taken whole at the contact.

Built (on by default): the records (`Game_POE2_GEOMETRY_SKILL_STATS=0` sends none; the projectile kinds keep
`Game_POE2_PROJECTILE_SKILL_STATS`), and the hits (`Game_POE2_GEOMETRY_HITS=0` restores the circles, cones and lines):
`bosses.py` / `monster_skills.py` write each Geometry-class skill's row as "geometry" (`geometry_attacks.py`); a kit's area
move, its leap's slam and its on-death skill (`KitGeometry`), a boss's circle, cone or line move whose skill has a row
(`ScheduleBossHit`, the Act 1 spells' `SpellHits`, the late bosses' spell moves, the Act 1 triggered parts at their
points) and Beira's spike explosions hit in the row's shape; a kit move's radius for its AI is the row's (it was 12 area
units, 11 cells, for every one). The kit takes a part's row only when the move's own action fires it (not a
GeometryTrigger's or a TriggerBeam's part, which go off elsewhere). Not built: origin 3 / 10 (the rig's locator at the
contact) stands at the caster's cell, as GeometryTriggerRun's origin 3; the server's targets are the player only; the
monster's own area mods; shape 5.
The IceSpike's life is its offering_start_01 (2000 ms); its `thrust` timer is server-side: nothing more to derive.

**Not known (gaps, logged once per variety and key, counted at startup).**
- The key-frame interpolation is taken as linear: the caller that turns clip time into progress (it calls the listener's
  slot +8 with p0, p1) was not located; searched: every `call [reg+8]` with xmm2 and xmm3 set before it, the Melee
  component's functions (name getter `0x141d61c60`, vtables `0x1434dbb60`, `0x1435bd950`), the listener vector
  readers. The data (fractions, monotone progress) is all that says linear. Nor is it known whether a pattern's first
  call comes at its first key frame, which a Forward cone (its whole sector at once) would need.
- Forward patterns of every shape and a cone's width need the range R (above): Rectangle/Forward alone is 166 of the
  581 melee varieties (the Bone Construct, many skeletons). Rectangle Left/Right need `0x141a2e480`'s segment test.
  Hourglass and Crescent do not occur in the data. The ranges' gating (a target beyond R or inside a ring's inner
  radius is never hit) is left to the server's reach.
- `then` chains (`Melee = A then B`), and the `speed` / `variation` / unknown modifiers on a timed key.
- **The clip rate on live.** Two effects (log analysis of hit-timing-session1, PlayAnimation `0x141e66040`):
  - Every actor's events fire up to one client frame early (30–37 ms frames under Frida): the first animation update
    after PlayAnimation advances the clip in the same frame (the player's `start_target_update`, clip 7.4 ms, fires
    0.1–0.3 ms after PlayAnimation in 47 of 47 actions). Mean leads: player contact 4.9 ms (−2.9…10.3, n 35),
    SlingUrchin 5.4 ms, Fungalmancer spellcast 8.8 ms, UrchinHag −0.4 ms, werewolf 2–7 ms. Frame jitter, not a rate;
    the server does not model it.
  - Monster Melee clips with no `contact` event play faster than the data says, constant per variety: fungus zombies
    about 1.024 (trail at 715.8 ms leads by 19.5–26 ms in all 15 swings, every object alike, the frame period at the
    start 29–135 ms), rattlers about 1.033, the Bone Construct about 1.13 (16 footsteps, lead 46 → 90 ms). Clips with a
    contact play at 1.0 (UrchinHag, werewolf), and the Fungalmancer's own spellcast too, so it is not the object's
    action speed. Ruled out: a duration in our 0x1c8 (it has none), ACT modifiers (none on these pools), the varieties'
    mods, rarity, MonsterVarieties AttackSpeed (1650 ms for the zombies: rate 0.83, not 1.024), the per-object rolls
    `0x141da9640` copies from MonsterVarieties (`_75/_76` the visual scale `actor+0x230`, rolled `0x141e4cbe3`;
    `_92/_93` the idle play's speed `0x141e5fc90`; `_99/_100` no reader found). Where it applies: PlayAnimation's
    request +0x4c (f32) with kind +0x50 (1: a duration, `0x141e64d40` rate = length / duration; 0: the speed itself;
    2: none) goes to `actor+0x3c8` (`0x141e663f6`), so the Melee action asks for a duration or speed of its own; its
    request builder was not found. A gap: the server times these clips at rate 1, about 2–4 % (15–25 ms) late on the
    zombies' sweep. To settle it, log the request's +0x4c/+0x50 and `actor+0x3c8` at `0x141e66040` and follow the
    caller.
- Player attacks and spells: see **The player** below (its own gaps are listed there).
- Startup on this data (`MeleeCoverage`, a target 6 cells ahead). Before the cone port, with only the entry seed 0xffff
  picks: 581 melee varieties, 126 by a contact event, 179 by a Circle sweep, 276 gaps. Now every entry of a pool must
  be timed (with real sequences any entry plays), and a clip with an unported pattern beside a ported one is a gap:
  116 by contact events, 216 by sweeps, 249 gaps: 166 Rectangle/Forward, 34 Cone with a width, 19 without contact or
  pattern, 14 Circle/Forward, 10 Rectangle Left/Right, 1 Cone/Forward, 2 sweeps that miss a target straight ahead, 2
  AOFiles that disagree, 1 ACT modifier.

**The player.** The player's attacks and spells land at the contact of the clip the client plays for them. Code:
`Poe2PlayerClips` (Core World), `InstanceSessionPoe2.PlayerClock.cs` (used by `BeginAttack`, `UseAtGround`, the gem
attacks of `BeginSkillAttack` and, one line, the spells' release in `Spells.cs`); data: **`data/poe2/player-clips.json`**
from `scripts/re/poe2/player_clips.py` (new file; `animation-clips.json` is unchanged); tests `Poe2PlayerClipsTests`.
- *The ACT language* (`Metadata/Characters/Character.act`, each class's ACT is `parent` CharacterFemale/Character plus
  `with_tag ClassSpecific replace "_strdex_" "_int_"`). Read by the statement parser `0x142937c90` (`with_tag`
  `0x142938253`, `then` `0x142938650`), the value parser `0x142936380` (`timeline` `0x142936449`, `replace`
  `0x142937152`) and the entry-modifier parser `0x142934d90` (`min_duration` `0x142935486`). `Template::x = value;`
  defines, `Key = Template::x replace A "b" …;` copies with text replaced in the clip names and the timeline path,
  `Key::variant` and `"@Key"` refer, `"delete"` removes, `value; then value;` chains (Melee's a/b swings), `tag`,
  `timeline`; `stance Name ["wildcard"] { … }` nests (keys and wildcard inherited; `*` is the wildcard), and
  `with_tag T timeline "p"` / `with_tag T::variant` (the Wand stance: `HasAlternating::alternating`, so Chaosbolt becomes
  the a/b chain) change the tagged keys. The generator evaluates it as the files are written: 6 class ACTs × 85
  stances, 4 328 distinct key chains, 15 968 clips (15 610 with a `contact`); 10 clips named by the ACT are missing from
  their timeline (Blade Dance, Forge Hammer's 03–05).
- *Timelines* (.atl JSON, reader `0x141d40e80`: `view` `0x141d40fc8`, `of` `0x141d41044`, `inherit_animation_events`
  `0x141d41687`): an animation is a view `of` a clip of the timeline's rig .amd ("metadata", inherited through
  "extends"; length from the .amd), inherits the events of the animations it lists in order, and its own events
  replace an inherited one with the same `id` field by field (Chaos Bolt's `GP_chaos_bolt_base_02` moves `contact` to
  0.4165 s). The hit is the `contact` StandardEventType (hash `0x9b8d`); every contact is kept (multi-contact clips).
  The files allow trailing commas.
- *The stance* (`0x141e61800`): main hand ItemStances Id (ItemClasses ItemStance), its +9 alternative row's Id when
  there is an off hand (two-handers → OneHandSword), else "Unarmed" unless the off hand's row has +8 set (Shield,
  SpiritShield, Buckler, ThrownShield: then that Id alone); the off hand's Id appended; "StaffSpiritShield" → "Staff",
  "TalismanSceptre" → "Talisman" (strings `0x1434efbd0`, `0x1434efcf0`); "Town" appended in town; empty → "default".
- *The key*: GrantedEffects Animation → Animation Id (Chaosbolt 426, Contagion 431, BoneCone 439 for Unearth); the row's
  bool +0x1a sends it to the additive layer 0xa (`0x141a4853d` → `0x141e67890`), else the base layer (`0x141e66040`).
- *The request* (the generic action's animation, `0x141a482a0`): row, seed = action sequence + use counter (+8,
  `0x141a4831e`), layer, and from `0x141a48000` either a rate or a requested duration: duration = (vt+0x6f0 × `0x141a4e260`
  + vt+0x730) × the action-speed factor for a timed action, else rate 1 / factor (and with stat 0x2dca a rate
  1 / (vt+0x6f0 × factor)). The chooser `0x141e64d40` then picks the entry by `0x141e64460` (bands: skip when min_duration >
  d or d ≥ max_duration; min/max_speed against length / d) and plays it at rate length / 1000 / d (`0x141e64eb9`).
  Without a duration (`0x141e63e00`) the bands are tested against each entry's length / rate instead. The server takes
  d = the action time it computes (cast time, attack time with the supports).
- *The requested duration* (decoded 2026-12-01). In `0x141a48000`, d = (base × vt+0x6f0 + vt+0x730) × xmm8, xmm8 = 1
  unless the action is a channel (+0x21d: `0x141a46b40`, channel_start_duration_as_%_of_cast_time). The base
  `0x141a4e260` takes, by the action's kind (vt+0x10: vt+0x738 is "kind 1", a spell; vt+0x740 "kind 0", an attack), the
  skill's **virtual_base_spell_cast_time_ms** (stat key 0x21e6, `0x141a4e4e9`) / 1000 for a spell, or
  main_hand_total_base_attack_duration_ms (0x1f7b; off hand 0x1f7c, by action +0x395; the two averaged when the action
  alternates hands) for an attack. When that value is 0 it logs "Skill {} missing attack d…" (`0x143425000`) and
  returns **1.0 s**; a skill that is neither logs "…is neither an attack nor a spell" (`0x143425070`) and takes 1.0 s
  too. vt+0x6f0 (`0x141a4e8e0`, spell branch) is 1 / max(0.01, (1 + combined_cast_speed_+% (0x1cb1) / 100) × (1 +
  combined_cast_speed_+%_final (0x1cb2) / 100) × the action speed (`0x141a4f260`, Actor +0x3d8)); attacks use
  main_hand_attack_speed_+% (0x11c, off hand 0x11d) and vt+0x758. vt+0x730 (`0x141a4eb90`) adds
  total_cast_time_+_ms (0x44ad) or total_attack_time_+_ms (0x3f9a). The stats are the skill's own (its record's stats,
  through `0x141980e30`), and **our records carried no virtual_base_spell_cast_time_ms, so every spell asked for
  1.0 s.** Live (logs/combat-client-20261201b.log, the Witch: 395 Spark, 19 Unearth and 3 Contagion casts with a
  contact) every cast played its 1000 ms `_01` clip, contact at clip 0.425 s some 395 ms in (Spark 10–90 % 391–400 ms),
  whatever the cast time (Spark 700, Unearth 950, Contagion 1000 ms): `hit_timing_report.py --player-clips` gives a
  requested duration of 0.93 s for all three (1.0 s less the one-frame lead). The server timed Spark at 0.7 s (`_02`,
  release 360 ms): its release came ~35–50 ms before the client's contact, and the client's cast lasted 1.0 s against the
  server's 0.7 s. Fixed: a spell gem's record carries virtual_base_spell_cast_time_ms = the server's base cast time
  (`InstanceSessionPoe2.BaseCastMs`) and the supports' cast speed as combined_cast_speed_+% / _final
  (`InstanceGemsPoe2.CastTimeStats`); the weapon-granted skill carries its CastTime; the player's main hand stats carry
  main_hand_total_base_attack_duration_ms = the weapon's (or unarmed) attack time. The client and the server now time
  the same clip from the same d. Check live: `--player-clips` should give Spark ~0.7 s (less the frame lead), Unearth
  ~0.95, Contagion ~1.0.
- *Rate below 1*: the Actor clamps to natural speed when its resource's `slow_animations_go_to_idle` is set
  (`0x141e66400`); Character.ot names none and the field's default is not read, so a clip that would play slower than
  natural (d > length) is a gap.

  | Skill (Witch, Wand stance) | d (s) | Clip, contact | Model (ms) | Measured contact (ms, session 1) | Our hit before (ms) |
  |---|---|---|---|---|---|
  | Contagion (0x114) | 1.0 | `contagion_wand_unarmed_01a`, 1000 ms, 425 | 425 | 394.8 (n = 1) | release at 667 |
  | Unearth (0x112, BoneCone) | 0.95 | `bone_cone_wand_unarmed_01a`, 1000 ms, 425 | 403.75 | 392–403, mean 397.5 (n = 6) | release at 633 |
  | Chaos Bolt (0x105), weapon-granted | 0.75 | `chaos_bolt_wand_unarmed_01a/b`, 1000 ms, 500 | 375 | 489–503, mean 495 (n = 83) | 500 + flight |
  | Spark (0x115) | 0.7 | `spark_wand_unarmed_02a/b`, 750 ms, 386 | 360.3 | 391–400 (10–90 %, n = 395; 2026-12-01) | release at 360.3 |

  All these were measured with the 1.0 s fallback (*The requested duration* above): each skill played its 1000 ms
  clip at rate 1, so Contagion's matched by luck and Unearth's, Chaos Bolt's and Spark's did not. With the cast time in
  the records, the model column is what the client should now show, less the one-frame lead (0–30 ms under the
  tracer, which the monsters show too). The weapon-granted skill is no longer a gap.
- *Coverage* (Witch; the player GrantedEffects with a cast time, in the Unarmed, Wand, OneHandSword, Staff, Bow and
  TwoHandMace stances, at their base cast time): of 1 224 (effect, stance) pairs whose key the stance has, 835 are timed;
  306 would play below natural speed, 41 carry an unmodelled ACT modifier, 38 have no contact event, 2 chains differ
  between their `then` parts. Before: none (every player hit at 0.5 or 0.667 of the action). Default Attack / Punch:
  Unarmed Punch (`attack_unarmed_01`, 833 ms, contact 508) at 0.606 s lands at 369.6 ms (not measured live yet).
- *Gaps* (logged once per class, effect and stance, `[poe2] animation clock gap: player …`): the `then` chain's order (a
  chain whose parts time alike is timed: Chaos Bolt's a/b, Melee's a/b mostly), more than one passing entry that time
  differently (the client's use counter, action +0x398, is not the server's), the slow clamp, a gem's hit count against
  the clip's contact count (the gem's hits keep the even shares then). The attack's own duration: next entry.
- *The attack duration* (decoded 2026-12-03; code `World/Poe2AttackTime.cs`, `InstanceSessionPoe2.PlayerAttackTime.cs`,
  `InstanceGemsPoe2.AttackTimeStats`, `Poe2StartingSkills.OffHandStats`; tests `PlayerAttackTimePoe2Tests`). For an
  attack (kind 0) d = base / 1000 / max(0.01, (1 + hand_attack_speed_+% / 100) × vt+0x758) + total_attack_time_+_ms /
  1000 (+ stat 0x45e1 / 1000 under vt+0x4f8's condition, `0x141a4eb90`):
  - *the base* (`0x141a4e260`): main_hand_total_base_attack_duration_ms (0x1f7b) when the action's +0x395 is set, else
    off_hand_total_base_attack_duration_ms (0x1f7c); halved together when vt+0x748 (alternating; false for the Melee
    class, ActionTypes 28) and both hands can use the skill (`0x141a4ecb0` = 3). 0 logs "missing attack d…" and takes 1.0 s.
  - *the speed* (vt+0x6f0 `0x141a4e8e0`, attack branch `0x141a4ea0a`): main_hand_attack_speed_+% (0x11c) or
    off_hand_attack_speed_+% (0x11d) by the same +0x395. vt+0x758 (base `0x141a4f380`) = max(0, action speed × (1 +
    action +0x3e0 / 100)); the action speed `0x141a4f260` = max(0, 1 + action +0x3d8 / 100) (× a totem term,
    `skill_is_totemified`); +0x3d8 is skill_consume_frenzy_charge_to_gain_skill_speed_+%_final when a charge was consumed
    (`0x141a4b501`), +0x3e0 support_measured_speed_attack_speed_+%_final_per_stack × the stacks (`0x141a4a2e1`). The Melee
    class's vt+0x758 (`0x141a18860`) multiplies 1 + support_crescendo_non_final_strike_attack_speed_+%_final / 100 in
    (not on the final strike, `0x141a187a0`). So 1 for an attack without those supports. (The earlier note "the action
    speed, Actor +0x3d8" is the action's own +0x3d8; the Actor's action speed moves the clip apart from the request.)
  - *the hand, +0x395* (set at the action's start `0x141a4a500` → `0x141a48200` → `0x141a4ef50`): the clip key part the
    action plays (`0x141e63160`) decides when it names a hand: +0x224, set by the ACT modifiers `with_main_hand` (1),
    `with_off_hand` (2), `with_both_hands` (3) (value parser `0x1429364e7`/`0x14293652b`/`0x14293656e` → the part's vt+0x48
    `0x141d35f50`); +0x395 = (tag ≠ 2). Untagged: by the hands that pass the skill's weapon test (`0x141a4ecb0`, per hand
    `0x141a4ed30` → `0x141e94880`; no item, 0x77, never passes): main alone or neither → main; off alone → off; both →
    (low byte of sequence + hit counter +0x141, 0 at the start) even → main (`not bl; and bl, 1`). The player's 0x1c8
    carries sequence 0xffff, so a dual-wielded untagged attack is timed by the **off hand**. The only tagged key in the
    class ACTs is `Melee::dual_alternating` (a `with_main_hand`, then b `with_off_hand`; the DaggerDagger,
    OneHandSwordOneHandSword, ThrownOneHandAxe* stances); `player_clips.py` now writes the part's `"hand"`.
  - *What the client computes*: none of these virtual stats (a spell record without virtual_base_spell_cast_time_ms
    asked for 1.0 s although the builder `0x141e96660` writes base_spell_cast_time_ms), and the builder writes no attack
    speed from the GEPL row. So the server sends the whole speed.
  **Built.** A gem attack's record carries main_hand_attack_speed_+% (and off_hand_attack_speed_+% with a weapon in the
  off hand) = the GEPL AttackSpeedMultiplier × the supports' increased and more attack speed, as one whole percent
  (`AttacksPoe2.SpeedPercent`; the PoE1 server folds "more" in the same way); the player's and the attacks' stats carry
  off_hand_base_weapon_attack_duration_ms, off_hand_total_base_attack_duration_ms and off_hand_maximum_attack_distance
  for a weapon in the off hand (a shield, buckler or focus has no weapon values, so none). Before, a dual-wielded attack
  found 0 in 0x1f7c and asked for 1.0 s, and a gem attack asked for its weapon's time (Boneshatter's −40 % ignored). The
  server times every player attack with the same numbers (`PlayerAttackClock`: the hand by `UsesMainHand` with sequence
  0xffff, the base of that hand, the record's percent, total_attack_time_+_ms after the speed), in the gem strikes, the
  basic attack, the area attacks and the skill engine; before, these took four different formulas (the gem path ignored
  the supports' speed, the skill engine sped up the added time). The dual Melee chain's parts are timed each with its
  hand (`Poe2PlayerClips.Contact`'s `durationOfHand`); parts that then time differently stay a gap (which part plays,
  `0x141e63160`'s index from the Player component's +0x8b8, is not decoded).
  *Not ported:* the client's weapon test `0x141e94880` (skill types 1/3/0x14/0x74-0x76, stats 0x26ca/0x26cb/0x52a7/
  0x53e7/0x53e8, the class table `0x142f79a00`): the server takes "the off hand holds a weapon its gem allows"
  (`OffHandUsable`); the crescendo, measured-speed and consumed-frenzy factors (the server models none of those
  supports); total_attack_time_+_ms is taken from the gem's stat set as the client's own (the server does not send it).
  Not measured live: no log has a player attack with a Frida trace (the logs' player skills are spells, Punch, the roll).
- *The hit message*: unchanged. The player's melee 0x1cd already carries kind 0x11 with the player's 0x1c8 sequence
  (0xffff); spell hits come after the release (projectile flight, delays) with kind 0x01.

**The hit message.** With the clock the melee action hit (S→C 0x1cd) goes at the contact with kind 0x11 and the
sequence of the monster's swing (apply now, matched to that action: PoE1's 0x1af kind 3, which GGG's server sends with
the action's own sequence); before it went with kind 0x01. Projectile and area hits keep kind 0x01 (their action may be
over). A swing timed by its clip's `contact` event sends it queued instead (next paragraph).

**Monster hits on the client's contact frame (2026-12-01).** Measured on the live session of 2026-12-01
(`logs/combat-client-20261201b.log`: poe2-hit-timing.js and poe2-pool-observe.js; `logs/gateway.log`), static work on
Steam build 26744644. Code: `InstanceSessionPoe2.AnimationClock.cs` (`DefaultMeleeKey`, `MonsterHitSync`,
`QueuedHitLeadSeconds`, `ClockedHit`, `ClientPlaysQueued`, `QueuesHit`), `Monsters.cs` (`MeleeHitOnPlayer`,
`DeferredDamage`, `DeferredDamageLeadSeconds`, `RefreshPlayerPools`) and `MonsterSkills.cs` (the plain and the kit
melee), `Poe2AnimationClock` (`MeleeRange`, `SwingFacing`, `RectangleProgress`, the wide cone), `Poe2MonsterSkills`
(`MonsterMove.MeleeAction`), `InstanceSkillsPoe2.ActionHit` (`applyNow`). Tests: `MonsterHitSyncPoe2Tests`,
`Poe2AnimationClockTests`. Offline checks: `scripts/re/poe2/monster_hit_sync_check.py` and the per-skill audit
`scripts/re/poe2/monster_hit_timing_audit.py`. Data: `monster_varieties.py` writes `modelSizeMultiplier` (rerun it;
without it the scale is 1).
- *The plain melee had no clip.* 177 of the 250 varieties with a melee in monster-varieties.json attack with a
  GrantedEffects row that has no Animation (the ActiveSkills `melee` rows 1195–1199). `animation_clips.py` leaves such
  rows out of a variety's `skills`, so the server found no ACT key: a clock gap, timed by the averaged `contactMs` (a
  Werewolf Prowler's 727 ms, between its attack_01's contact at 697 and its attack_02's at 758). The client plays
  Animation row 1, `Melee`, for those. PlayAnimation `0x141e66040` asked row 1 at every such 0x1c8: the 307 swings that
  started at once, and the 280 the client first walked into range (row 4, Run, then row 1). The contact or trail each
  clip fired was the Melee entry that `Poe2AnimationClock.Select` picks with the action's sequence (80 of 80).
  `AnimationKeyOf` now gives the attack effect the `Melee` key, so these swings are timed by their clip (its contact
  event, else its sweep).
- *The client's queue.* The 0x1cd handler `0x141e56ae0` applies a hit at once when the kind's bit 0 (hit `+0x98`) is
  set. Otherwise (`0x141e56ccb`) it inserts a copy of the hit (`0x141e6cd90`) into the attacker's Actor `+0x288`
  (0xe0-byte entries), kept sorted by sequence `+0x90`, detach index `+0x92` and the low five bits of `+0x93` (the
  count; the compare `0x141993040` ignores the target). Two players:
  - `0x14197d780` (the action's hit) takes the equal range of the action's sequence, index and hit counter (`+0x141`;
    lower and upper bound `0x141e6d0d0` / `0x141e6d1a0`), plays every entry of it for every target (`0x141e56e20`) and
    increments the counter. It is called from `0x141a487a0` (the contact-event path, vtable `+0x7b0` of the Melee class
    `0x14321e7c0` and the other attack actions) and from many skills' own steps.
  - `0x14197d6b0` (one target) looks the same key up with the target `+0x94` too (`0x14198d720`, which refuses while
    the Actor is already playing that key, `+0x9b0`), plays that one entry through the Actor's vtable `+0x318` and
    removes it, leaving the counter. The Melee class reaches it from its sweep: the swing driver (`0x141a1ade0`, the
    `+0x418` interface) hands each pattern the frame's progress range; the shape functions (Circle `0x141a2eaa0`, Cone
    `0x141a1b5d0`, Rectangle `0x141a1bbb0`, Crescent `0x141a1c350`) collect the entities their shape takes and give each
    to `0x141a166c0`, which records it once per pattern (`0x141a17b60`, an 0x18-byte entry, `+0xe` set once handled)
    and calls vtable `+0x838` (`0x141a16550`) → `+0x840` (`0x141a162a0`) → `0x141a4d810` (the base action's `+0x480`)
    → `0x14197d6b0`, twice for a swing with both hands (`0x141a4ecb0` = 3).
  So a swept swing's queued hit plays in the frame the client's own sweep takes the player, and a contact-timed one at
  the contact; a queued hit its action never reaches (the sweep missed, or it came after the contact) waits for the
  action's end (`0x141e53890`) or its detached clone's removal (`0x141e5a7c0`), each through `0x141e57020` and the
  Actor's vtable `+0x320`. **This corrects the earlier note** that `0x141a20110` is the damage pattern's step: that
  function (only caller `0x14159f810`, one skill's) queries a square round a cell (`0x141a41d90`), plays `0x14197d6b0`
  for each entity in it and then `0x14197d780`; `0x141a1fcf0` (caller `0x14159f5f0`) is its sibling.
- *Why the opt-in was early.* `Game_POE2_MONSTER_HIT_SYNC=1` sent the hit with the swing's 0x1c8 as kind 0x11 with
  sequence 0xffff. Bit 0 was set, so the client applied it on arrival, about 0.7 s before the strike.
- *What was off live.* Of 870 monster actions, 280 were not current when StartAction returned: the client asked Run,
  walked the monster into range and swung a median 230 ms later (up to 2 s; the check reports this as the start lag).
  Those swings' hits, applied at the server's contact, played that much before the visible strike (a Fungal zombie's
  200 ms before its trail). For swings started at once, the hit came within a frame or two of the client's contact on a
  contact-event clip, and 30–130 ms after the trail's start on a swept one. The Werewolf Prowler's hit (no key, so the
  averaged contact) came a median 61 ms after its contact (n 3; 65 max). The sling's shots arrived 126–136 ms after the
  release, which is their flight (14–30 cells at 207 cells/s, in whole frames).
- *The rule now* (`MonsterHitSync`, on; `Game_POE2_MONSTER_HIT_SYNC=0` turns it off). A melee swing at the player that
  its clip times by a `contact` event, or that the Melee class times by its damage pattern's sweep
  (`ClientPlaysQueued`; a kit move only when its ActiveSkills row is `melee`, `MonsterMove.MeleeAction`), decides its hit
  (reach, evasion, block, damage) two server frames before that moment and sends the 0x1cd queued: kind 0x10, with the
  swing's sequence. The client handles a frame's messages before it advances its animations, and a clip started in a
  frame already advances in that frame; an event fires in the frame whose advance crosses it. So the contact event or
  the sweep can come up to a client frame earlier than the server's count (live: contact events 0–28 ms before their
  clip time counted from the 0x1c8's read; the "rate ~1.03" of the swept monsters' trails below is the same step, not a
  rate), and a hit read two frames ahead is queued before it. The client then plays the flinch, the sound and the stun
  at its own contact or sweep, however late it started the swing. Throws and the gap fallbacks keep kind 0x11 at the
  server's contact (a throw's hit belongs to the shot's clone; where the client's projectile plays a queued hit was not
  found).
- *The life update* (`DeferredDamage`, on; `Game_POE2_MONSTER_HIT_DAMAGE_AT_STRIKE=0` sends it with the hit again). It
  cannot ride in the hit: the 0x1cd carries no amount (reader `0x1419a3de0`: flags, kind, sequence, detach index,
  part/count, the `0x80` u32, miss, target, the build-up bytes), and the 0x1cf handler (`0x141d9c120` →
  `0x141d965e0`) sets the pool when it is read, queued hits or not. Sent with the queued hit it dropped the life two
  frames before the strike. The damage's messages (energy shield, life, ailments, death screen) now go one server frame
  before the server's strike (`DeferredDamageLeadSeconds`: the client's clip runs up to a client frame ahead of the
  server's count, so that frame is read in the client's strike frame), the pools re-read when they go out
  (`RefreshPlayerPools`: a later hit may have taken more).
- *Offline check* (`monster_hit_sync_check.py logs/combat-client-20261201b.log`; a sweep's moment is the model placed
  on the client's clock by the clip's `melee_trail` event, the player straight ahead). The contact-timed plain melee
  (the Werewolf Prowlers, n 3): the hit from a median 61 ms after the client's contact to 0, none stuck. The swept
  plain melee (fungal zombies, n 6): from 17 ms after the client's sweep (started at once, n 4) and 268–302 ms before it
  (walked in, n 2) to 0, none stuck. The life update against the client's moment, swings started at once: with the
  queued hit −19 ms median (−15 to −33), in the server's strike frame +47 (31–51), one frame before it +14 (0 to 18).
  `logs/hit-timing-session3.log`: hits 67 → 0 (prowler) and −119 → 0 (a walked-in zombie), the life −35 → −2.
- *The Werewolf Prowler's 760 ms* (settled). Before the Melee key, its plain melee was a clock gap timed by the averaged
  `contactMs` 727; the server sends a hit in the first frame at or after its deadline, frames 33 ms apart from the
  0x1c8's, so 727 went out in frame 23 at 759 ms (frame 22 is 726). The client read it 753–755 ms after the 0x1c8
  (attack_01's contact fired at 689–693): that is the 61–65 ms "after the contact" above. Now timed by its own clip and
  queued, it plays at 697 or 758 (attack_02), whichever the sequence picks.
- *Also fixed.* A kit melee's damage named no monster, so the player's evasion and block never applied to it, and its
  hit types and ailments were lost. `KitUse` now passes the monster to `DamagePlayer`.
- *Skill coverage* (`monster_hit_timing_audit.py`, the 109 varieties of the Act 1 packs, the plain melee and every move
  skill; as of 2026-12-01, superseded by "Animation keys the ACT lacks" below, which also covers Acts 2 and 3). Melee:
  23 timed by contact events and 70 by sweeps the server ports, all queued. Melee gaps (fallback timing, apply-now):
  PictBigMale's attack_01 (Circle/Forward), StatueWretchElite's GroundSlam clip (no event, no pattern), 15 plain melees
  whose `MeleeCombo` / `MeleeFire` key the variety's ACT lacks (BloodCarrier1, five Picts, three Incinerator
  mercenaries, two Burned Lumberjacks, Stalker, CorruptedEliteRanger_, MeleeUrchin1, SlingUrchin1: the client plays
  their Animation.dat fallback, Melee, found since), and three keys with no ACT entry (PitifulFabrication02's and
  CorruptedEliteGuard's Melee, FarmerZombieGood_'s OffFrenzy). The other kit moves (66: areas, slams, projectiles, the
  mortar, detonations, a teleport, a summon, actions) land at their clips' contact events; with no event (fallback
  time): five dashes and leaps, the Courtesan's blood draw, the Burdened Wretch's slam, the Reaper's submerge; with no
  clip: the werewolves' howl_01b, the two skeleton casters' and the Rusted Soldier bow's clips (statement views, read
  since), and three kit projectiles whose key the ACT lacks (InfectedMercenaryCrossbow, SkeletalKnight,
  RustedSoldierCrossbow).
- *Open.* Why the client walked 32 % of the swings into range: its range test is now mapped ("The client's walk-in
  range test"), and the server's swings met it on the server's own cells (229 of 251 in the session log; the old reach
  was the same rule for 281 of 283 varieties), so the walk-ins are the client's view drifting from the estimate
  ("Monster positions on the client's view"). Until that drift is fixed, those swings' life update stays early by the
  walk, though their flinch now waits for the strike. Also open: a sweep the client's view misses (the player beside
  the line on the client) plays its queued hit only at the action's end; the throws' queued play; the Forward Circle
  and Cone and the lateral Rectangle.

**Animation keys the ACT lacks (2026-12-04).** Static work on Steam build 26744644, checked against the live Frida logs
of 2026-11-30 and 2026-12-01 (`logs/combat-client-20261201b.log`, `logs/hit-timing-session1.log` to `-session3.log`:
`poe2-hit-timing.js` logs each PlayAnimation's asked row and the row it played); not yet seen live with the change.
Code: `animation_clips.py` (`fallbacks`, `class_defaults`, `text_views`, the statement `then`, `act_movement_speed`),
`Poe2AnimationClips` (`PlayedKey`, `FallbacksEnabled`, `ThenPartsMustAgree`), the audit `monster_hit_timing_audit.py`
(now the Act 1-3 packs, `--speeds`); tests `Poe2AnimationFallbackTests`, `test_animation_clips.py`.
Switches: `Game_POE2_ANIMATION_FALLBACK` (on), `Game_POE2_ACT_THEN_PARTS` (on). Rerun `animation_clips.py`.
- *The fallback.* PlayAnimation `0x141e66040` resolves the asked row with `0x141e63680`: it binary-searches the
  actor's ACT entries of its stance (`+0x218`, else the stance table `+0x210` indexed by `+0x2be`; 16-byte
  {row, entry} pairs) for the row. When the ACT lacks it, it reads the Animation.dat row's `+0xa` (`0x141e63905`; the
  shared schema calls the column `Mainhand_AnimationKey`, it is the fallback), turns the reference into a row index
  (`0x14261af40`: (ptr − base) / 0x6a) and looks that up instead, recursively; at the end of the chain it returns no
  entry and PlayAnimation plays nothing (`0x141e66237`). The log shows it: every MeleeCombo (row 749) MeleeUrchin1 and
  SlingUrchin1 asked played row 1 Melee (7 swings), every MeleeChaos row 1 too (3), and every DeathWhileMoving (row 141)
  of the Fungus zombies and others Death (81); no asked row played anything else but the player's base-layer
  overrides (Idle → IdleLayerBaseStatic, `0x141e65750`'s remap while a layer-10 animation plays). Chains in
  the data: MeleeCombo, MeleeFire, MeleeChaos → Melee; OffMelee → Melee; OffFrenzy → Frenzy; SpellProjectileFire /
  Cold / Lightning / Chaos → SpellProjectile → SpellAreaOfEffect; SpellAreaOfEffectFire → SpellProjectileFire → …;
  SpellNova* → SpellAreaOfEffect*; DeathWhileMoving → Death (350 rows have one). `animation_clips.py` writes them as
  `fallbacks`; `Poe2AnimationClips.PlayedKey` follows them for `Swing`, `ActionSeconds`, `KeyLengthMs` and `KeyEventMs`.
- *The row an action asks for.* The action start `0x141a4a500` takes it from `0x141a4df00` (attacks through
  `0x141a48200` → `0x141a4ef50`, which then picks the hand: below): the skill's GrantedEffects Animation (`+0x71`,
  through `0x14197b320`); else the class's vtable `+0x720`; else (logged as an error, hash `0x879dc77b`) Channel (93)
  for a channelled skill (`+0x300`), SpellAreaOfEffect (33) for a spell, Melee (1) for an attack, Idle otherwise (the
  kind is vtable `+0x10` = `0x141988e30`: 0 when the skill has ActiveSkillType Attack, 1 Spell, else 2;
  `0x141e955b0` compares type row + 1). For a spell, rows 31–42 become the SpellNova rows 47–51 when the skill has
  `virtual_projectiles_nova` (stat `0x4fab`; not modelled: no Act 1-3 monster skill seen with it). The classes read
  (registered by name through `0x14198dcd0`, factory → vtable):
  - Melee (vtable `0x14321e7c0`): `+0x720` = `0x140108820`, 1 (Melee): the plain melee's `DefaultMeleeKey`.
  - MonsterProjectileWeapon (factory `0x141465970`, vtable `0x14348b038`; its start `0x141bfab70` ends in
    `0x141b17400` → `0x141a4a500`): `+0x720` = `0x141bfae90`, Throw (56), or SpectralThrow (119) when the skill's
    `animation_effect_variation` (stat `0x514`) is 1. TriggeredMonkeyBomb, the Black Strider's web, the javelins, the
    Spiker's spike: they named no Animation.
  - MonsterProjectileSpell (factory `0x14144a3a0`, vtable `0x143486888`, start `0x141becbc0` → `0x141b17400`): the
    constructor keeps the `Data/Balance/MonsterProjectileSpell.dat` row whose Id is the skill's
    `monster_projectile_variation` (stat `0x329`; `0x14144a53d` → `0x1423e9a10`) at `+0x6a0`, and `+0x720`
    (`0x141becdb0`) is that row's Animation (`+0x14`).
  - Not used: ShieldCharge (vtable `0x1434addf8`) and TableCharge return 0 and play their own rows (PaleFrog1's charge
    asked ChargeEnd, row 11, 0.7 s after it started, its contact 0.3 s in); the curses TemporalChains, Enfeeble and
    ChaosWeakness (vtables `0x14329ca18`, `0x1432c58c8`, `0x1432b6fc0`) return SpellBuff (`0x1413e4520`), but their
    start `0x141b0cb60` runs `0x141a4a500` only when their `+0x480` is set, and `0x141aa2d30` otherwise, so their row
    is not settled.
  `class_defaults` writes these into a variety's `skills` for a GrantedEffects row without an Animation.
- *The hand.* `0x141a4ef50` sets the action's main-hand flag `+0x395` from the clip key's hand tag (the ACT entry
  `+0x224`) or the usable hands (`0x141a4ecb0`; with both, the parity of sequence + hit counter); an off-hand swing plays
  the row's `+0x12` (Melee → OffMelee). Monsters are sent with an unarmed main hand and no off hand (`0x324`), so they
  swing with the main hand. The Werewolf Prowler's OffMelee rows in the log (approach_attack_01) are its second melee
  skill MeleeAtAnimationSpeed2 (1196), whose Animation is OffMelee, not a hand.
- *Views.* An .ao's AnimationController names clips cut from another by statements: `view_of = "run_01"
  view_name = "temp_strafe_left_01" view_begin = 220 view_end = 999` (the reader `0x141d4d660` at `0x141d4d720`, the
  view made by `0x141d46270`; `0x141d50900` reads view_begin — at most the source's length, leaving length − begin —
  and view_end ≥ begin, leaving end − begin; whole ms). `animation_clips.py` read only the JSON form; now both. That
  gave 290 missing clips (the werewolves' howl_01a / b, SkeletonBasic.ao's spellcast_unarmed_0N_fire / cold /
  lightning / chaos and attack_bow_lightning_01, …): none is missing now. A view keeps the source's .amd events in its
  range and its own AnimationController events, as before. Open: whether it also gets the source's AnimationController
  events (the Daemon's `view_exclude_event = "StandardEvent"` lines suggest a view inherits events): the skeleton
  casters' spellcast views have no contact of their own, their source spellcast_unarmed_01 has one at 804 ms.
- *`then` statements.* An ACT writes a chain inline (`Melee = "a" then "b";`) or as statements (`Melee = "attack_02";
  then "attack_01";`, Carrier.act, Frog.act; the statement parser `0x142937c90` reads `then` at `0x14293864f`, calls the
  key builder's vtable `+0x20` and parses the next part with `0x1429376c0`). `animation_clips.py` read the inline form
  only, so a statement chain was timed by its first part. Which part a swing plays was not found: the ACT entry's
  `+0x21c` redirect in `0x141e63680` is the moving-animation row (taken while the actor moves during its action:
  `0x14197b890` → `0x141e50a00`), not a `then` part. So a chain is timed only when every part times it alike
  (`Game_POE2_ACT_THEN_PARTS=0`: by its first part); 215 keys of the 722 varieties have one.
- *Coverage now* (Act 1-3 packs, 378 varieties: the plain melee, the kit moves, and the ranged skill of a variety
  monster-skills.json does not know). Melee: 56 by contact events and 194 by sweeps, all queued. Gaps: 91 `then`
  chains whose parts time differently (BloodCarrier1, the Picts with a combo, the Death Knights, the Jungle Chieftain,
  the Mutewind bandits, …), 21 sweeps the server does not port (PictBigMale, the Vaal zealots, Spiker3_, …), 20 skills
  whose key and its fallbacks are not in the ACT, so the client plays nothing (TombStalker1's LeapSlam, TrenchHag's and
  CorruptedEliteGuard's Melee, FarmerZombieGood_'s OffFrenzy, InfectedMercenaryCrossbow's and SkeletalKnight's
  SpellProjectile, RustedSoldierCrossbow's LightningArrow, the Black Strider's and Spiker's Throw, …), 5 with no
  Animation and no read class default (the two charges, PitifulFabrication02's three curses). Timed by no event
  (fallback time): five dashes, five no-damage actions (the howls: howl_01b is a view with no contact), four
  projectiles (the skeleton casters' views, RustedSoldierBow's attack_bow_lightning_01), the Courtesan's blood draw,
  the Burdened Wretch's slam. Act 1 alone: melee 20 by contact, 76 by sweep; 12 `then` gaps (7 of them were timed by
  their first part before: PictFemaleBow, the three Death Knights, ScarecrowBeast, SpinningWheelHag,
  CorruptedEliteToothy).
- *Walk speeds* (`monster_hit_timing_audit.py --speeds`). The server walks a monster at MonsterVarieties
  MovementSpeed (cells/s), which fits the client (Rotting Guards: 7 against 7.3 measured, "Monster positions" above).
  The ACT's `movement_speed` (world units/s, per stance; `0x142937fb7` hands it to the ACT builder) matches
  MovementSpeed × 250/23 within a cell/s for 252 of the 378 varieties and not for 126 (FungusZombieMedium 400 units/s =
  36.8 cells/s against 9; HuhuGrubLarvaeRanged1's stance2 0): it is the clips' reference speed, not the walk. What the
  server lacks is the client's per-object roll: the Actor's setup draws a percent uniform in MonsterVarieties
  `_75`..`_76` (`0x141e4cbe3`: TinyMT32 init_by_array `0x1418994c0` keyed by [object id, the object type's u32 at its
  data +8], drawn by `0x1404ff0d0` → `0x1404eec00`), keeps 1 + percent / 100 as the actor scale `+0x230`, and
  `0x141da1540` multiplies the Pathfinding speed `+0x550` by it when the variety's byte `+0x2d2` (`_84`, set for all 928
  varieties served) is set. 525 of them roll in −5..5, 38 in −10..10, 245 not at all; the Rotting Guard's 7.3 is
  inside 7 ± 5 %. Porting it needs the type word confirmed (PoE1's `MonsterSpeedRoll` takes it as the type hash and is
  not confirmed live either).

**Hit paths on the clock** (audit): the plain melee and throw (`Monsters.cs`), every kit move (`MonsterSkills.cs`
`KitUse`: melee, projectile, area, mortar, detonate, dash, teleport, summon all wait the clip's contact), boss moves
without a hand-read telegraph (`Bosses.cs` `StartMove`; a move with `DelaySeconds` keeps its telegraph), minion attacks
(`Minions.cs`) and, since this change, the Skeletal Cleric's heal (`MinionSkills.cs` `DecideHealer`, which waited half
its attack time). The remaining `ContactPoint` / `ContactMs` uses are the gap fallbacks of these paths and the player's
own actions.

**Validation** (live hit-timing-session1, monsters' 0x1c8 at sequence 0xffff; ms after the action began; the measured
event is the first contact-like event the client fired):

| Attacker | Key | Model | Measured | Note |
|---|---|---|---|---|
| UrchinHag1 | Melee | 697 (contact) | 697–698 (n 2) | |
| WerewolfProwler1 | Melee | 697 (attack_01 contact) | 689–694 (n 3) | frame lead |
| SlingUrchin1 | Snipe | 896 (contact) | 885–903 (n 40) | frame lead |
| FungusZombieFungalmancer | SpellAreaOfEffect | 766 (contact) | 752–767 (n 24) | frame lead |
| UrchinHag1 | SpellAreaOfEffect | 0 (contact) | 0.05–0.36 (n 18) | |
| FungusZombie Large/Medium/Fungalmancer | Melee | 797 (attack_01 sweep, straight ahead) | trail start 690–697 at clip 716 (n 20) | the sweep has no event; the frame step, not a rate |
| FungalZombieOneHandSword(Shield) | Melee | 787 (_01 sweep) | trail start 686–700 at clip 719–724 (n 4) | the frame step |
| WerewolfProwler1 | OffMelee | 397 (approach_attack_01 sweep) | no event fired | |
| BoneConstructPlayerSummoned | Melee | 667 (Rectangle/Forward, 6 cells ahead, now ported) | footsteps only | |
| Werewolf Prowler/Pack | Frenzy | gap (clip missing in the rig) | no event fired | |

A sweep's hit fires no animation event, so the swept monsters' hits are checked only against their trails here; a
second session with the Frida hit tool and real sequences would also show both clips of each pool playing.

## Wave 100 — the level generator's stops: edge priorities, quoted FileGroups, EndgameMaps, generator +0xb (2026-11-30)

Static work in the level generator on Steam build 26744644 (`fn.py` over the unpatched exe); nothing is client-visible
(the Gateway serves no area this changes by default, and every Act 1 area is unchanged). Code: `DungeonLayout.Run`
(edge groups of several priorities run in ascending order, PoE2 only; PoE1 still throws), `DungeonTiler.FileGroups`
(quoted file paths, PoE2 only), `Poe2LeagueFeatures` (`EndgameRow`, `GeneratorFlagB` and the row gating below). Tests:
`Poe2LevelGenStopsTests` (Data, 3; made-up EndgameMaps and WorldAreas). Switches: none.

**The census** (seed 1, 436 rows): 411 → **417** generate (380 with exits, 29 partial, 8 none), 25 → 19 stop (16
invalid-op, 3 layout). New: G2_10_1, MapSeepage, MapWaywardIsle (edge priorities), P3_5, MapAlpineRidge,
MapAzmerianRanges (FileGroups). No area that generated before stops. MapUberBoss_CopperCitadel and
MapUberBoss_JadeCitadel change: their EndgameMaps row has +0xf0 set, so they skip the shrine roll. `lg.ps1 poe2 all`
keeps G1_town, G1_2, G1_3 and G1_4 exact. Left (19): 5 "No walkable area" (G_login, G6_WorldMap, Sanctum_1/3/4), 4
"Could not fix heights" (P3_6, MapRavine, MapMesa, MapUniqueInitialTower), 2 "Failed to find room that fits"
(MapRiverside, MapUniqueMegalith), 2 overlap tiles (MapFlotsam, ExpeditionLogBook_Reef), 2 `map_boss`
(IncursionTemple, IncursionTemplePresent), HideoutPietyArena ("empty"), G3_WorldMap (outer buffer), G4_3_2 and
MapRockpools (coral_abyss tiles).

**Decoded.**
1. *Dungeon edge groups of several priorities.* Functor `0x143501aa8` → `0x141fb7b60`, a loop at `0x1420bba30` in the
   layout `0x1420bb9d0`, fills the edge vector. Void edges (+0x61) go to the layout's +0/+8 list, which `0x141fb77a0`
   stable-sorts. The others are placed by `0x141fb7f30`, a flat map: a lower_bound with a *signed* byte compare on the
   priority (`0x141fb7f9a`) and an insert there (`0x141fba890`), so the group vector ascends by priority. The shuffle
   `0x141fb78d0` and the runner `0x1420b2260` walk it in order (slots +8, +0x18, +0x28, each map in key order; the
   three slot functors `0x143501a48`, `0x1435018c0`, `0x1435019f8` share +0x10 = `0x141fcee60`). The port's
   `SortedDictionary<sbyte>` order is therefore the client's, and the throw is lifted for PoE2.
2. *Quoted FileGroups paths.* PoE2 `.fgp` files quote the file names too (`filegroups_graphs.fgp` of P3_5,
   AlpineRidge, AzmerianRanges: `"Upper"` then `"Metadata/…/_Upper_….dgr"`; Act 3's `3_1` lists groups back to back).
   A quoted line with a '/' is now a file of the open group. This is a rule that reads every shipped file right, not
   the client's parser, which was not found (the group lookup `0x141f9b060` is reached from `0x14200c640`, the "No
   files listed for group" error).
3. *The world-area lookup in the league rolls* (`0x14200b981`). `0x140b29e50` opens `Data/Balance/EndgameMaps.dat`
   (string `0x1430eacd8`) and `0x142422bf0` finds the area's row by the table's index on WorldAreas (+0). With a row,
   the town, hideout, type and tag checks are skipped and the row's +0xf0 (the last bool of a 0xf1-byte row) alone
   blocks the rolls. 174 rows; +0xf0 is set on G_Endgame_Town, the unique, merchant and Hilda maps, claimable
   hideouts, the Jade and Copper Citadels, the Expedition logbooks, Delirium and Chayula areas, Reactors 01–04 and
   others.
4. *Generator +0xb* (constructor `0x141ffe7a0` at `0x141ffea23`): set for a town (+0x14), a hideout (+0x12a), area
   types 0xf/0x1f/0x20/0x21/0x23, or a HASH16 (+0x2a) of 0xb5be, 0x3064, 0x5074, 0xde57, 0x91b9, 0x9d57 or 0xcb44. In
   `0x14200b950` it skips shrines (`0x14200bb42`), Breach (`0x14200bc47`) and Incursion (`0x14200be51`); StoneCircles
   roll regardless, only their feature is kept out for type 0x27 (`0x14200be06`), and type 0x27 also skips Breach and
   Incursion. **This corrects wave 91**, which had +0xb gate rows 2, 9 and 0xb: it gates rows 0, 2 and 0xb.
5. *The objects at world +0xd0 are TerrainPlugins.* The world-area handle +0x1cc (WorldAreas `TerrainPlugins`, a
   0xe-byte row: Id, +8 hash, +0xc, +0xd) is made an object by `0x141e861b0`, from the constructor at `0x141ffeaf4` and
   from the server's world+0x58 list through `0x141e85fc0`; rows with +0xd set (CaravanTravel, ZigguratTown, PortTown)
   are skipped in the client. The factories come from the registry `0x141d11d30`, keyed by a u16 hash of the name
   (registrations at `0x141d119b6`, `0x1416844e6`); every object sets +0xa = 1.

   | Plugin | Factory | Areas | Hooks the generator uses |
   |---|---|---|---|
   | UltimatumPlugin | `0x141d23f70` | G3_10 | +0x20, +0x30 |
   | SanctumPlugin | `0x141d240b0` | Sanctum_1–4 | +0x20, +0x30 |
   | TreasureVaultPlugin | `0x141d24230` | G3_15 | +0x60 |
   | PairedRoomLayoutPlugin | `0x141d24320` | P3_5, MapAlpineRidge, MapKarst | +0x40 (`0x141f0ff40`) |
   | ShipPlugin | `0x141d24420` | G4_1_1, G4_2_1, G4_3_1, G4_7, G4_9_, G4_11_1a/b, G4_13, G4_14 | +0x20 (`0x141f12470`) |
   | IncursionTemplePlugin | `0x141d244b0` (vt `0x1434f8880`) | IncursionTemple, IncursionTemplePresent | +0x20, +0x30, +0x48 |

   Call sites: +0x10 at `0x14200dae3` (before the rolls), +0x18 at `0x14200ba94` (in the rolls), +0x20 at
   `0x142008b3f` (the sub-area stage `0x142008af0`), +0x30 at `0x141fff565` (after the dungeon graph loads), +0x40 at
   `0x141fffa7f` (after the room layout), +0x48 at `0x14200dd04`, +0x58 at `0x14200deba`, +0x60 at `0x14200df04`, +0x68
   at `0x14200e07b`. Every plugin's +0x10 and +0x18 is the no-op `0x14010c9b0`, so the "league-object loop before the
   rolls" changes nothing. ShipPlugin +0x20 adds WorldAreas `G4_ship` as a sub-area (`0x1420086e0`): the client's Act 4
   areas above get it, the port's do not. The Incursion hook reads plugin state (+0x298) the server supplies. **Not
   ported.**
6. *map_boss.* `0x141ff92e0` is the SwapOutMapBossNodes lambda (thunk `0x141ffd3f0`, vtable `0x143502998`), used in
   `0x141fff370` at `0x141fff5e4` only when generator +0xd ≠ 0 and the master has a room set: it renames map_boss /
   map_boss1–3 to no_boss / no_boss1–3 when the room set has that tag. +0xd is 0 from the constructor and
   `0x142005ff0`; where it becomes 1 was not found.
7. *G4_3_2* (open): the slot wants H[0,1,0,0] with grounds [abyss,-,-,abyss]; no orientation of
   `AbyssLedge/St_Ledge_01.tdt` gives it (best [0,0,1,1]), and the mismatch is at a corner with a ground.

**To check live** (traces, then `lg.ps1 poe2 diff`). `G2_10_1 1` or `MapSeepage 1` for the priority order and the
shuffle draws; `P3_5 1` or `MapAlpineRidge 1` for the FileGroups pick (their PairedRoomLayoutPlugin +0x40 is not
ported, so their upper and lower room pairs will differ); `MapUberBoss_CopperCitadel 1` (no shrine draw) against
`MapCrypt 1` (one `Next(100)`); `G4_1_1 1` for ShipPlugin's sub-area.

## Wave 90 — Acts 2–4 and the interludes served by the Gateway (2026-11-30)

Static work on Steam build 26744644 and the generator; nothing tried live. Everything is behind
**`Game_POE2_LATER_ACTS=1`** (off by default); off, the Gateway serves Act 1 exactly as before. It needs the game files
(`Game_POE2_BUNDLES`, Node and `Tools/ooz`) as the generator does; without them the Gateway logs it and serves Act 1.
Code: `Poe2Campaign` (Data: WorldAreas → the 88 later campaign areas `G2_…`–`G4_…` and `P…_` with topologies, no world
maps, maps or hideouts; CaravanStops; QuestFlags Ids; `EntrancePoints`), `Poe2Areas` (`ServeLaterActs`: Act 1's table
wins for its ids and hashes; `Area.Act`; `Exits` takes the room destinations and entrance points), `Poe2Travel` (the
caravan, `CaravanDestination`, `TownConnection`, `CaravanExit`, `FallbackArrival`), `InstanceSessionPoe2.Travel.cs`,
the Gateway's `Program.Poe2LaterActs.cs` with hooks in `Program.Poe2.cs` and `ServerLevelsPoe2.cs`; `lg.ps1 poe2
objects <area> [seed]` and `lg.ps1 poe2 serve [seed] [area…]` (`LEVELGEN_SERVE_POINTS=1` lists the entrance points).
Tests: Core `LaterActsPoe2Tests` (8), Data `Poe2CampaignTests` (4), Gateway `LaterActsPoe2Tests` (6).

**Decoded.**
1. *WorldAreas columns for serving* (0.5.5e schema, as `quests.py` reads it): Id +0, Name +8, Act +0x10, IsTown +0x14,
   HasWaypoint +0x15, Connections +0x16, AreaLevel +0x26, HASH16 +0x2a, Topologies +0x60, IsMapArea +0xdc, IsHideout
   +0x12a. The AreaTransition reader reads an exit's index when `[[object+8]+0x78]+0x98` byte +0x14 is set (wave 19):
   +0x14 is IsTown, so a later town's exits carry an index as the camp's do (an inference).
2. *The Act 2 caravan's travel* (`CaravanTravelClientPlugin`, ruleset `ClientCaravan`; G2_town has WorldAreas Ruleset
   72). The World panel's pin click handler `0x140bb5730` finds the CaravanStops row (0xa8 bytes) whose map pin (+0x48)
   is the clicked pin, and the area's client plugin `"CaravanTravel"` (`0x1430f0548`, hash `0xc58f1a7b`). With it, it
   calls **StopCaravanTown** `0x1415ed500(plugin, &stop, player, 1)`, which moves the client's caravan (the stop's
   timings +0x1c/+0x20/+0x24 = 1000/750/5000 ms) and, for the local player, sends **C→S `0x143` {u8 route, u8
   CaravanStops row}** (`0x1415edea6`–`0x1415edf28`). Without it, or for a pin with no stop, the handler sends
   **`0x5b`** with the area's HASH16 (`0x140bb5a0f`), as a waypoint pin. `0x1418ee1a0` is the GEAL binding
   `StopCaravanTown(n)` (1-based).
   - **CaravanStops** (12 rows): Area +0, the stop's town terrain +0x10 (`2_town/master_N_intro.tsi`), QuestFlag +0x28
     (rows 3 `InSandstormTown`, 8 `InQuarry`), map pin +0x48, the stop's other areas +0x68. Stops: 0 G2_1, 1 G2_2, 2
     G2_3a, 3 G2_3s, 4 G2_4_1, 5 G2_5_1, 6 G2_6, 7 G2_8, 8 G2_10_1, 9 G2_12, 10 G2_13, 11 the Act 2 Expedition area.
   - The caravan's way out: `town_Worship.arm` places 26
     `Metadata/Terrain/Gallows/Act2/2_town/Objects/ExitTransition` objects (AreaTransition_Animate, `disable_auto`, a
     Transitionable shown on "transition"), 13 by the council ramp (563, 297) and 13 by the side ramp (386, 349): the
     town's 13 connections twice (rooms `entrance1`–`entrance26`); which goes where is **not decoded**. `MapTable.ot`
     (server-only, "AsalaMapTableName") is the travel table.
3. *Multi-exit town rooms by their "entranceK" points:* a room with several ways out names one point per entrance near
   its exit. Checked on the camp's live-checked rules (entrance1 (143, 369) 28 cells from the lumbermill exit → G1_1;
   entrance2–4 by the gates → G1_2; entrance5 G2_1, no exit); the same rule names the Act 3 camp's exits ((255, 803) →
   G3_1, (507, 996) → G3_3, the past town's (2357, 263) → G3_14).
4. *Act 4's port* places no exit and no boat travel object (NPCs `LilyRothsCrew/BoatCaptainFemale`,
   `KaruiWarshipCaptain`, `RowBoatEnd`); no "Sail" message was found (only `PilotRowBoat`); the World panel's `0x5b`
   covers it here.

**Built.**
- The later areas are served from WorldAreas (monster level, town flag, the quests' entry flags), with exits from wave
  88's entrance sets after the rules and the single index, and else the nearest "entranceK" point of the exit's room
  within 40 cells; every generated area gets a fallback arrival (marker, waypoint, first exit, first NPC) for arrivals
  without an exit back.
- C→S **`0x143`** (framed, 4 bytes) travels to the stop's area (the stop exists, its flag is set, the player is in the
  caravan town); a **`0x5b`** without the destination's waypoint travels from a town to one of its own connections
  (G1_town → G2_1, the port → its islands, the caravan's stops). Both send the usual `0x2f1` (`LaterActsTravel`).
- The caravan's way out (`Poe2CaravanExits`): one plain AreaTransition at the first ExitTransition object, to the area
  the player came from when it is a stop's, else the parked stop, else stop 0.
- An area that does not generate sends the player to a town at once (`Poe2LaterRescue`: its connection that is a town,
  else its act's town).
- Opt-in script inputs (default output unchanged, so no manifest bump): `POE2_LATER_ACTS=1 monster_varieties.py` adds
  the later areas' packs (471 MonsterPacks rows in 70 areas); `POE2_EXTRA_OBJECTS=<file> server_objects.py` adds object
  types (e.g. `lg.ps1 poe2 objects` output) for the Act 2–4 NPCs and waypoints. Without them the later towns have no
  NPCs and the levels' unknown monsters are left out.

**`lg.ps1 poe2 serve 1`.** Wave 90 alone: 74 of 88 generate. After the merge with wave 91 (checked at the integration):
**84 of 88**; the four that send the player to a town are G2_10_1 (edge priorities), G4_3_2 (the ledge tile), P3_5 (group
"Upper") and P3_6 ("Could not fix heights"). The Act 3 camp has 3 exits, the caravan one way out, Act 2's areas lead
back to it by their entrance sets.

**To check live.** Enter G2_1 by the World panel from the camp, walk into the caravan; the arrival spots. In the
caravan: does a pin click send `0x143` (the plugin) or `0x5b`? What does the client expect after `0x143` (the server
answers `0x2f1` at once; the real server probably lets the 5 s travel play and shows one ExitTransition)? Is an exit
index of 0 right there, and are a later town's exits read with an index at all? The Act 3 camp's three exits; Act 4's
boat. The Act 2–4 NPCs after regenerating `server-objects.json` with `POE2_EXTRA_OBJECTS` (a wrong component list can
crash the client). None of the later layouts is checked against a capture (wave 88).
(Wave 99 maps the 26 ExitTransition objects to the connections and serves the later NPCs; wave 103 makes the `0x143`
travel set the stop's quest flag instead of requiring it.)

## Wave 99 — the later acts populated: NPCs, vendors, monster packs, the caravan's exits (2026-11-30)

Static work on Steam build 26744644; nothing tried live. Everything is behind `Game_POE2_LATER_ACTS=1` (wave 90, off by
default); the Act 1 files are unchanged. Code: `Poe2ServerObjects` (`LaterPath`, `LoadLater`, `Layout`, `WithLater`:
Act 1 wins), `ServerObjectPoe2.AllowControlZone`, `Poe2Monsters` and `Poe2MonsterPacks` (`LaterPath`, `WithLater`),
`Poe2Shops` (`NpcShops`, `ShopRow(npcType)`, `VendorOfShop`, `ShopsOf`; the session keys vendor stock by NPCShop row),
`Poe2Travel.CaravanDoors` / `CaravanExit` (the exit index is now the connection's), the Gateway's
`Poe2LaterObjectTypes`, `Poe2LaterVarieties` and `Poe2LaterPacks` hooked into the three lazy tables (the caravan exit
gets the character's quest flags), `LEVELGEN_OBJECTS_OF=<regex>` for `lg.ps1 poe2 objects`, and the scripts below.
Tests: Core `LaterActsPopulatePoe2Tests` (5), Gateway `LaterObjectsPoe2Tests`. At the integration the Core later-act
and endgame tests (wave 105) were put in one xUnit collection, since both change `Poe2Areas`' static later-act table.

**Data** (opt-in script inputs; the default outputs are unchanged, so no manifest bump):
- `POE2_EXTRA_OBJECTS=<types file> python scripts/re/poe2/server_objects.py` now writes
  **`data/poe2/server-objects-later.json`** (`POE2_OBJECTS_OUT` overrides) with `shop`, `shopRow` and `talkFrom`; the
  types file is `lg.ps1 poe2 objects` run over the generated later areas. Here: 186 types (161 new) from every object
  type of the 74 generated later areas (seed 1).
- `POE2_LATER_ACTS=1 python scripts/re/poe2/monster_varieties.py` now writes **`monster-varieties-later.json`** (645
  varieties, a superset of the 204 of Act 1) and **`monster-packs-later.json`** (540 packs in 85 areas), and no longer
  rewrites `default-monster-stats.json`.
- `scripts/re/poe2/object_types_check.py` (new) checks a later types file against the Act 1 one.

**Decoded.**
1. *Vendor shops come from the data:* NPCs `ShopSet` → **NPCShops** (Id, _1, Shop) → the NPCShop row the buy window
   (`0xaf`) names. Act 1 resolves to wave 71's constants (Renly 12, Una 13, Finn 14). Act 2: Shambrin
   (MarakethTrader) G2_Weapons 15, Zarka (MarakethMystic, …Swamp, …VastiriOutskirts) G2_Magic 16, Risu (Caravan,
   Council) G2_Gamble 17. Act 3: Oswald G3_Weapons 18, Servi G3_Magic 19, Alva (all variants) G3_Gamble 20. Act 4:
   Dannig G4_Weapons 21, Rog G4_Magic 22, Tujen G4_Gamble 23. Each interlude's three vendors (P1 Renly, Una, Finn; P2
   Asala, Zarka, Risu; P3 Delwyn, Doryani, Hilda) use G6_Weapons, G6_Magic and G6_Gamble (27–29). Others: Kaimana
   KaimanaJewellery 53, Ruhaki A4KaruiWeaponVendor 48, Marius A4TwilightCasterVendor 47, Torbik
   InterludeCasterVendor 46, the Ferryman RuneVendor 45. A variant with no NPCTalk rows of its own takes its base
   NPC's options from NPCs column `_10` (RisuCaravan → RisuCouncil), a case Act 1's prefix rule misses.
2. *The component lists of the 161 new types.* Build 26744644 has no `.otc` files (the Steam index lists none). Every
   type the server sends in Act 1 (NPC.ot, Stash, Waypoint, CheckpointBase, HealingWell) is `BaseEvents server_only =
   true`; DogTrader_Entrance, which crashed the client, is `client_only` and `no_serialise`. `object_types_check.py`:
   none bad (every chain resolves, every type is server_only, the merge matches, no Transitionable is no_serialise);
   55 have a component list identical to an Act 1 type; 16 the same blob layout (the components that carry data, in
   the same order; BaseEvents, Pathfinding, Functions, ControlZone and HideoutDoodad write nothing); 82 a new layout
   that only drops or reorders components seen live (mostly Positioned, Animated, InteractionAction, NPC, MinimapIcon
   without StateMachine); 8 cannot be written (Preload, Buffs/Life/Actor, TriggerableBlockage, AreaTransition) and are
   left out. Act 1's 25 types pass the same checks.
3. *The caravan's 26 ExitTransition objects* (wave 90 left them open). Only `town_Worship.arm` places them, and the
   generator keeps the room's order (`LEVELGEN_OBJECTS_OF=ExitTransition lg.ps1 poe2 objects G2_town`): 7 at the
   council ramp (563, 297), 5 more there, 13 at the side ramp (386, 344/349), then 1 at the council ramp. G2_town's 26
   connections are its 13 destinations twice. Reading the k-th object as the exit to connection k gives the council
   ramp connections 0–11 and 25 and the side ramp 12–24: **each ramp has exactly one exit to each destination**. The
   room's points agree (entrance1 (236, 237) is the way in from G2_1, entrance2–26 at (386, 328) by the side ramp).
   The ramps are client-only doodads (`globals.ramp1` the side ramp, `ramp2` the council ramp). CaravanBlocker2 at the
   side ramp has `unblock_quest_flag = "A2PerennialKingSlain"`, so the side ramp opens after that quest. The other
   2_town rooms are backdrops with no exits. (Corrected on 1.0, below: the side ramp is the way to the Hooded One.)

**Built.** With `Game_POE2_LATER_ACTS=1` the Gateway loads the three `*-later.json` files: the later towns' NPCs,
vendors, stashes and other objects, the later varieties and packs (new varieties take the default skill and emerge
tables, which cover Act 1 only). Each later vendor sells from its own NPCShop row. The caravan's way out is the
ExitTransition of the connection back at the council ramp (until the 1.0 correction below, at the side ramp once
`A2PerennialKingSlain` was set), with the connection's index. **`Game_POE2_LATER_OBJECTS`** picks the later types: `live` (the default since the
integration, `398e7ed`) keeps only the 71 of 161 whose blob layout an Act 1 type showed live (most vendors fall
outside it); `all` sends every type that can be written; `0` none. The wave itself defaulted to `all`.

**`lg.ps1 poe2 all`:** G1_town, G1_2, G1_3 and G1_4 exact. The four later areas that did not generate are wave 100's.

**To check live** (`Game_POE2_LATER_ACTS=1`). Enter G2_town, G3_town, G4_town and the P1–P3 towns: the NPCs appear with
no crash (then `Game_POE2_LATER_OBJECTS=all`, and note any type that crashes). Talk to the Act 2–4 and interlude
vendors: each buy window opens on its own shop (the `0xaf` row) and tab kind (Rog is G4_Magic). The caravan: the door at
the council ramp, with the connection's exit index instead of 0; the side ramp as below. The Act 2–4 packs' skills and
emerges.

**The caravan's side ramp on 1.0 (build 27491293, static, then seen live on 2026-12-24).** Three blockers of object_size 10 stand at
(386, 351), across the whole 9-cell ramp: CaravanBlocker (`block_quest_flag = CaravanStopping`), CaravanBlocker2
(`unblock_quest_flag = A2PerennialKingSlain`) and CaravanUnblocker (`block_quest_flag_all = Visited-G3_1`). Their
BaseEvents is `no_serialise` without `server_only`, so the client makes them itself. The ramp is therefore open only from
A2PerennialKingSlain until Visited-G3_1, and on the generated floor (seeds 1 and 2) it is the only way from the deck to
HoodedMentorReveal at (378, 800). MiniQuestStates row 13, "Sin Reveal", starts and ends with the same two flags; its scene
`2_town/master_Worship.tsi` is what makes the client lower `globals.ramp1` (`0x141817160`: the scene's name contains
"worship"). The client looks at two copies of the row. On entering, the caravan's view (`0x141815240`) reads the area's
`+0x690`, which is a byte of the area message `0x1e` (message `+0x29`, after the level). When a quest flag changes in the
town, `0x141815470` reads session `+0x2328`, which S→C `0x134` (wire `0x146`) sets.

Moving the way out to the side ramp was wrong in both states: while the ramp is open, everyone on the way to the Hooded
One came within the exit's reach and left for the parked stop; once it closed again, nobody could come near the exit. The
way out now stays at the council ramp. `quest_objects.py` writes the three types with `"clientMade"`; the Gateway holds
them on its own walk, never sends them, and while they leave the ramp open names the reveal's scene in `0x1e` and in
`0x134`. An older `quest-objects.json` has none of them: the exit is the same, the ramp is not held and no scene is sent.

Live, seed 1, with `Game_POE2_LATER_OBJECTS=0`: with `0x134` alone the ramp stayed up while the player walked through it.
With the row in `0x1e` it lies down on the sand, with the paved way to the shrine, and the player walked from the deck
(386, 318) to (379, 767) and was not taken anywhere. Before the king's death and after `Visited-G3_1` it stands up, and
the client and the server both stop at y 340. On `main` the player on the open ramp was sent to G2_1.

## Wave 105 — the endgame: the hub, the map device, waystones and an Atlas (2026-11-30)

Static work on Steam build 26744644 and its tables; nothing tried live. Everything is behind **`Game_POE2_ENDGAME=1`**
(off by default; it needs the game files as the generator does); `Game_POE2_ENDGAME_OPEN=1` opens the hub to any
character (a test aid). Code: Core `Poe2Atlas`, `Poe2Waystones`, `Poe2Endgame`, `InstanceSessionPoe2.Endgame.cs`; Data
`Poe2EndgameData` (`Load` / `Build` from the tables, offsets in its doc) and `Poe2Areas.ServeEndgame` (a third table
after Act 1 and the later acts); Gateway `Program.Poe2Endgame.cs` with small hooks in `Program.Poe2.cs` and
`Poe2Rarity.cs`; the save's `Character.Poe2Atlas`; `lg.ps1 poe2 atlas [seed]` (the hub, the biomes' maps and weights,
the tiers, a layout's first rings). Tests: Core `EndgamePoe2Tests` (7), Data `Poe2EndgameDataTests` (2), Gateway
`EndgamePoe2Tests` (1).

**Decoded.**
1. *The hub.* WorldAreas row 428 `G_Endgame_Town` "The Ziggurat Refuge": HASH16 6510, level 65, IsTown, act 10,
   topology 1272 `ZigguratTown_Present` (`Hideouts/Ziggurat_present/Graphs/ziggurat_town.dgr`, one room `town.arm`).
   RequiredFlags = QuestFlags 4845 `DoryaniGoToZigguratEndgameSeen`, FlagOnEntered = 3808 `Visited-G_Endgame_Town`;
   also 59 `EndGameAvailable`, 60 `EndGameEnabled`, 514 `InterludesComplete3`, 347 `DoryaniGoToZigguratPresentSeen`. No
   WorldAreas row lists the hub as a connection: it is reached by travel. EndgameMaps row 0 is the hub (the Atlas's
   start node); WorldMapQuickTravelButtons row 0 ("Current Town") has EndgameArea = 428, so in the endgame the World
   panel's town button leads there. TN_WorldMap (row 110, "Atlas", `maps_test_01.dgr`) is the Atlas's world-map area.
   The generator makes the hub (1288 × 1426, `lg.ps1 poe2 objects G_Endgame_Town`): Doryani, Alva, Dannig, Farrow, the
   BloodPriestFemale, VaalTimeScientist, the Hooded One, the stash and guild stash, 3 crafting benches, a healing well,
   the waypoint and **6 TownPortal** objects.
2. *The device's portals.* `town.arm` places the 6 `Metadata/MiscellaneousObjects/TownPortal` at (632, 382), (595,
   394), (597, 434), (615, 444), (588, 416), (612, 381), a ring of about 30–34 cells round the waypoint (621, 414). No
   map device object is in the room (MapDevices rows are hideout and league devices). Read: the town's device opens 6
   portals, as in PoE1. Which object is the device (the waypoint, or an NPC: RequestMapDeviceTalk takes an NPC) is a
   live question.
3. *The Atlas panel's C→S* (RTTI lambdas → `_Func_impl` vtables → code). `WorldScreen::RequestMapDeviceTalk(NPC&,
   int, optional<Location>)`, lambda `0x140bf7310`: **`0xa0`** {u8 route, u8, u32 device object id} through the builder
   `0x1421233f0` (writer `2 1 1 4`), then pans the Atlas (`0x140b99f50`); also built at `0x140bb1190`.
   `WorldMapEndgamePage::SelectEndGamePin(EndgameMapPin*, bool)` `0x140b96790` (the pin's Location is pin+0x320, two
   i32) has three modes by page bytes: `+0x61f` collects pins into `+0x648` and, when enough (stat 0x670d + 5), sends
   **`0x18d`** with the Location list; `+0x620` sends **code `0x365` / wire `0x368`** {u8 route, i32 x, i32 y} on the
   instance connection; `+0x621` sends **`0x2f0`** {route, i32 x, i32 y} on another connection (route byte `+0x3a54`).
   Which UI action sets each mode is not decoded (UpdateDeliriumSelection, UpdateRitualSelection and
   UpdateArchonOfCorruptionSelection exist). `CreateBlockUIElements` lambda_10 `0x140bf9340`: **code `0x35b` / wire
   `0x35e`** {route, u64 0, u8 index} (into a 0x18-byte list, 0x10 without one), likely a block's region action button
   (EndgameRegionActionButtons). The client **generates the Atlas itself** (`Endgame::MapCellBlockKey` /
   `MapCellBlock`, `StartProcessingBlock`, `Terrain::Endgame::Generation::BiomeEdgesCache`, EndgameMapConstants:
   CityRadius 4, TowerMinRadius 10, HiddenMapChance 5000, MaxExtraContentPerBlock 2 …), and per-location state lives on
   `ClientInstanceAccountSession` (handlers such as `EndgameMapBreachCityRevealedHandler(session, Location)`). The
   S→C endgame state (nodes revealed and completed) and the message that opens a node's map were not found on this
   build; "The Atlas panel's Locations" below has them for 1.0.
4. *Waystones.* Maps.datc64 (16 rows): BaseItemType 801–816 → tier 1–16 (`item-types.json` `waystoneTier`); MapTiers:
   tier N → area level 64 + N (65–80). Waystone mods are Mods domain 6 "Map…" rows (spawn tags
   `map_key_low/medium/high/highest`), each with its effect and reward stats
   (`map_map_item_drop_chance_+%_final_from_map`, `map_item_drop_rarity_+%_final_from_map`,
   `map_pack_size_+%_final_from_map`, `map_monster_potency_+%_final_from_map`, the magic and rare pack stats).
   `mods.json` has no domain-6 rows, so dropped waystones carry no mods yet.
5. *Atlas data.* EndgameMaps: 174 rows, one per area (125 with WorldAreas bosses). EndgameMapLocations: Map → biomes
   with i32 weights (0 = never: the citadels, quest maps). EndgameMapBiomes: Water, Mountain, Grass, Forest, Swamp,
   Desert, the Ezomyte / Faridun / Vaal / Breach cities (BossWorldArea = the citadels, the Hive Colony), Ocean, Island,
   Oriath. EndgameMapObjectives: row 0 MapBoss "Defeat the Map Boss", row 3 RareMonsters "Defeat all Rare Monsters".

**Built.**
- `Poe2Atlas`: the rules (hub, land biomes, maps with biome weights, bosses), `Generate(rules, seed)` (ours, not the
  client's: a hex grid of 10 rings round the hub, 1 cell in 8 empty but never the hub's ring, biomes grown from seeds,
  maps drawn by weight, links to grid neighbours; 284 nodes at seed 1) and `State` (completed nodes; revealed = linked
  to a completed node; `Complete` returns the newly revealed ones).
- `Poe2Waystones.Run(tier, stats, tiers)` → `MapRun` (area level; item quantity, rarity, pack size, magic / rare pack
  share, waystone chance, potency), `Adjust(AreaRules)`, `PackCells`, `StatsOf(mods, table)`.
- `Poe2Endgame`: the switch, the unlock flags (DoryaniGoToZigguratEndgameSeen, EndGameAvailable, EndGameEnabled,
  Visited-G_Endgame_Town), the per-character Atlas state, the open map (node, run, seed, instance, 6 portals,
  completed) with `Activate` / `TakePortal` / `Entered` / `Complete`.
- The session: `/atlas` (the Atlas), `/atlas hub` (travel to the hub once unlocked), `/atlas run N` (in the hub: the
  first waystone of the main inventory opens node N's map, one portal taken), `/atlas enter` (back into the open map
  while it has portals); a C→S `0x5b` with the hub's hash travels there when unlocked. On a map the objective is the
  boss when one is placed, else the rares, else none (logged); the last objective kill completes the node, with chat
  lines and the `OnAtlas` save. Drops in a map get the run's quantity and rarity.
- The Gateway: the monster level from the tier, pack cells scaled by pack size, the rarity rules adjusted, the transfer
  with the map's seed (a new instance) or its instance on re-entry (`TransferPoe2(instance:)`), the rescue to the hub
  when a map does not generate. The map run's monsters go through wave 107's `Poe2InstanceMonstersFor` (the merge
  resolved `Program.Poe2.cs` that way), so with `Game_POE2_PROGRESSION_RULES=1` a re-entered map keeps its kills.
- Save: `Character.Poe2Atlas` (`SavedAtlasPoe2(Seed, Completed)`, null for old saves), the control field `Atlas`, Auth's
  op `set_atlas`, returned by `resolve`.

**To check live.** `/atlas hub`: the hub loads (its NPCs need `server-objects-later.json`, wave 99). What a click on
the hub's device or waypoint sends (`0xa0`? `0x5b`?) and what the World panel's endgame town button sends; the client's
Atlas panel stays empty or shows its own: capture the S→C endgame state and the activate message. `/atlas run N` with a
waystone: the map loads at the tier's level, a boss or rare kill completes it, `/atlas enter` re-enters the same
instance, a map that does not generate returns to the hub. Maps have no packs yet (`monster_varieties.py` does not
write EndgameMaps' MonsterPacks): a map without one gets only its boss (with `Game_POE2_BOSSES=1`) and may have no
objective.

### The Atlas panel's Locations (WORLD-10)

Static, on Steam build 27491293 (1.0) and its tables; nothing here was seen live. Ids are 1.0's wire ids, the code's in
brackets. It asks which of the server's nodes a node picked on the client's Atlas is. **The answer is none yet**, so such
a pick is refused and spends nothing.

**What a Location is.** 1.0 no longer lays the Atlas out itself. It takes the nodes from a passive graph (`0x142b4e560`):
PassiveSkillTrees row 3 `EndgameMap` (717 nodes) when the character's league number is 0x39, else row 5
`EndgameMapStandard` (611). A node's Location is the cell its graph position falls in (`0x142b4f9b0`, `0x142b4fad0`):

    X = (x + 10000) / 20000 * 56000 - 19750        cell = floor(floor(X * 0.092) / 46), so 500 units
    Y = (10000 - y) / 20000 * 56000 - 7500         (0, 0) of a 16 x 16 block is kept empty: that node moves to x + 1

`scripts/re/poe2/atlas_locations.py` computes them from the installed game (`--nodes` lists them; its self-check needs no
game). Both graphs give every node a Location of its own, and the node at **(8, 7)** is the one whose EndgameMapAtlas row
has EndgameMaps row 0, the hub. The client compares with the same (8, 7) in its code (`0x140cc4ac4`, `0x140d7f85f`), which
is the check on the formula. So a Location names exactly one EndgameMapAtlas row (the row whose `Passives` is the node's).

**Why that does not name a node of ours.** `Poe2Atlas` is the server's own hex grid: its cells and ids only look like
Locations. Going by the map instead does not work either. Only 101 of the 717 nodes (40 of the 611) have their map in the
table; the client draws the others from seeds the server sends, which this server does not.

**What the panel sends** when a node is picked:

| Player's action | 1.0 wire (code) | Fields after the route byte |
|---|---|---|
| Click a node | nothing | it opens the popup (`0x140cf81a0`) |
| Traverse on the popup (`0x140dc9dc0`) | `0x106` (`0xf8`) | i32 x, i32 y |
| Traverse, the node's area has a waypoint (the hub) | `0x66` (`0x5b`) | as from the World panel |
| Use an item on the cursor on a node (`0x140d537d0`) | `0xa0` | u32 inventory, u32 item, u16, u16, u8, i32 x, i32 y |
| Choose maps for a Ritual, for Delirium, for the Archon of Corruption (`0x140d2f070`) | `0x19f` (`0x18d`), `0x395` (`0x365`), `0x311` (`0x2f0`) | a list of Locations; i32 x, i32 y; the same |

`0x106` carries no waystone: which one is used is up to the server. The last row is wave 105's three modes of
SelectEndGamePin, `+0x687` to `+0x689` now; none of them runs a map.

**The state behind a pin** is two bits and a flag, and each value has its own picture in EndgameMapPins (`0x1417f7fc0`):

| Value | EndgameMapPins | Traverse (`0x140cc4930`) |
|---|---|---|
| 0 | UnavailablePin: a locked node | no |
| 1 | AvailablePin: a revealed node | yes |
| 2 | FailedPin | only where the map may be run again (`0x142254150`) |
| 3 | CompletePin | no |
| 4 | ActivePin: its map is open | by the value it had |

A few kinds of map (EndgameMaps `+0x7c`) are exceptions. The button is the client's courtesy: the server has to check.

**What the server has to send**, all on the account session's connection (as the Atlas tree's messages). A Location is
i32 x, i32 y. A block is 16 x 16 of them, named by i16 x, i16 y: the Location over 16, rounded down.

| 1.0 wire (code) | Fields after the route byte | Effect |
|---|---|---|
| C→S `0x327` (`0x303`) | u8 n, n × (i16 x, i16 y), little-endian | asks for the blocks in view it does not have |
| `0x328` (`0x304`) | 3 Locations (the first is the current node), u8, u8 league number, 3 × u32 seed, u8 | the Atlas as a whole |
| `0x329` (`0x305`) | as `0x328`, then u8 n, n × (u32, i16 x, i16 y, u8, u8, u8 flags and up to three optional parts) | the blocks asked for; without them the panel has no pins |
| S→C `0x327` (`0x303`) | as C→S | drops these blocks, so that the client asks again |
| `0x32a` (`0x306`) | u8 n, n × (Location, u8 content or 0xff, u8: bits 0-5 the value above, bit 6 the current node, bit 7), u8 n, n × (Location, u16 stat, i16) | changes single nodes |
| `0x32c` (`0x308`) | Location, count, that many Locations, its block (as in `0x329`), u8 flags | completes a node (value 3) and reveals the listed ones (value 1) |

So **after a completion** two things are to be refreshed: the node itself, 4 to 3 (or 2 after a failure), and each node
linked to it that was locked, 0 to 1. `0x32c` does both at once.

**On this server** (`Game_POE2_ENDGAME=1`) the Traverse message is read (`InstanceAtlasPoe2`) and answered with a chat line
and a log line with the Location. It opens no map and takes no waystone or portal, whatever its numbers are, also when
they are those of a revealed node of ours. `/atlas run N` stays the way to run a map; it refuses a locked, completed or
unknown node before it takes the waystone. Tests: `EndgamePoe2TestsAtlasLocations`, with one revealed, one locked and one
completed node by both ways.

**To connect them**, in this order: lay the server's Atlas out from the client's graph, so that a node has a Location
(saves keep the seed and ids of today's layout and need a way over); choose the seeds and draw the same maps from them as
the client; answer `0x327`; then run the node of `0x106` through the same checks as the command and send `0x32c`.

**Unresolved.** How the seeds become maps (`0x14223b2e0`, `0x14223a480` and the block job `0x140d21fd0`), the optional parts
of a block, the other two Locations of `0x328`, and bit 7 of `0x32a`. What a client shows while no blocks come. `0xa0` has
another shape than code `0x95`, which the id shifts make of it, so its number in the code is not settled.

## Wave 86 — the current checkpoint, checkpoint travel, Resurrect at it, and in-area stairs (2026-11-30)

Static work on Steam build 26744644; nothing tried live (the follow-up's travel neither). Code: `InstanceCheckpointsPoe2.cs`,
`InstanceSessionPoe2.Checkpoints.cs`, `InstanceSessionPoe2.InArea.cs`, `World/Poe2InAreaExits.cs`,
`AreaTransitionObjectPoe2.InAreaTarget`, `Poe2Areas.Exits` (`roomTags`), `Poe2InAreaTransitions.cs` (Data),
`Poe2Level.RoomTags`, `ServerLevelsPoe2.AreaData.RoomTags`, `Program.Poe2Checkpoints.cs`, the levelgen command
`poe2 rooms <area> [seed]`. Tests: `CheckpointTravelPoe2Tests` (19), `CheckpointsPoe2Tests`,
`Poe2InAreaTransitionsTests` (Data), `InAreaStairsPoe2Tests` (Gateway).

**RE tooling on this build.** With wave 50's constants (send `0x14212f0f0`, htons `0x142e9dfa0`, raw writer
`0x1421a8400`) `cs_sigs.py` works again (519 send sites). The S→C message factory is `0x142180510` (`id − 0xd`,
`cmp eax, 0x362`, dword table `0x14218320c`, default `0x1421831f0`): `ifact_map.py` with those maps 317 ids. The
instance dispatcher is `0x1421317e0` (byte table `0x142135140`, dword table `0x1421350c0`); its default hands the
message to the local player's dispatcher `0x1421160a0`, where `0x98` (open a panel) calls `0x142120660`. The scripts
in `scripts/re/poe2` still carry the older addresses.

**Decoded.**
- **S→C `0x6b`: the current checkpoint.** Factory case `0x142180a9d`: a 0x20-byte class (vtable `0x1430b5960`), the
  shared "u8 route, u32" layout. The dispatcher's case (`0x1421336dc`) compares the u32 with the id at instance
  `+0x2274`; if it differs it sets the old object's StateMachine `checkpoint_state` to 1 and the new one's to 2, stores
  the id and fires the checkpoint-changed event. An object created later with that id gets state 2 on creation
  (`0x142137280`). `CheckpointBase.ot`'s `create_state_checkpoint_state_2` draws it lit. Wire: `00 6b 00 <u32 BE id>`.
- **The client's checkpoint travel** (the follow-up, found from the RTTI name
  `CheckPointQuickTravelTutorial::CheckpointsArrived(span<tuple<u8, bool, Location>>)`). Wire ids throughout; the code
  numbers those from `0x2f1` up 3 lower (`Poe2WireIds.Client055f`).
  - *S→C wire `0x355` (code `0x352`): the area's destinations.* Factory `0x142180510` → class size 0x30, vtable
    `0x143521078`, reader `0x14217b230`, writer `0x14217b130`: u8 route, u8 n, n × (u8 = bit 7 boss flag | bits 0–6
    number, u16 BE x, u16 BE y). The dispatcher (`0x1421317e0`, ids `0x262`–`0x355` through the byte table
    `0x14213537c` / dword table `0x142135348`) reaches `0x142134ba6`: sort and dedup (`0x14213ac30`), store at instance
    `+0x2330`, fire the event at `+0x1cf0` with the span.
  - *Who reads it.* The area map screen ("AreaMapScreen"; `0x140d048c0` subscribes when it gets an instance and builds
    at once from `+0x2330`; `0x140d054e0` makes a node per entry, `0x140d03560` stores number `+0x588`, cell `+0x58c`,
    boss flag `+0x594`). Icons: AreaNodeWaypoint… without the flag, AreaNodeBossCheckpoint… with it. Hover text
    (ClientStrings, id − 1 = row): the flag "Travel to Boss Checkpoint" (`0x20fb`), else a number above 0 "Travel to
    Checkpoint" (`0x20fa`), else "WarpWaypointButtonHover" (Travel to Waypoint); the node at the screen's current number
    (`+0x320`) "You are here" (`0x20fc`, `0x140d05abf`). So **number 0 is the area's waypoint, checkpoints are 1 and
    up**. The cell is a grid cell: `0x14179e190` maps (cell + 0.5) × 250/23. The other listener is the tutorial's
    `CheckpointsArrived` (`0x140f29bc0`): from 3 entries on it points at a `Metadata/MiscellaneousObjects/Checkpoint`.
  - *C→S wire `0x354` (code `0x351`) asks for it.* Its only builder is `CheckPointQuickTravelTutorial`'s start
    (`0x140f28e30`, vtable slot 17 of `0x143171fb8`): unless its Tutorial row's flag is set (hash `0x6b29abb6`;
    Tutorial row 99, QuestFlagComplete 5549), it subscribes to `+0x1cf0`, then sends `0x354` (route only). Wave 87 took it
    for a "hint panel".
  - *S→C `0x98` kind `0x2a` opens the map.* The local player's dispatcher (`0x1421160a0` → `0x142120660`, table
    `0x142121ed4`, case `0x142121621`) fires the player's event `+0x36d0` with the message's first and second u32
    (`+0x1c`, `+0x20`, reader `0x142164d50`). The in-game UI's listener `0x140ffe4d0` (registered in `0x140fe08e0`)
    closes the other panels, opens the area map (UI `+0x970`) and passes the second u32 to `0x140d046d0`, the screen's
    current number. The first u32 is unused there.
  - *C→S wire `0x356` (code `0x353`) is the pick.* A node's click handler `0x140d05970` sends vtable `0x14339fd58`
    (writer "u16, u8 route, u8"): the node's number. It checks nothing but that the screen has an instance, then
    flushes (`0x1421a8560`); in town it also plays "idle_town_speedup". Nothing in the client requires standing at a
    checkpoint: the server decides.
  - *What the server answers* is not in the client: no message waits for an answer to `0x356`. The server puts the
    player beside the destination with the in-area teleport (`0x1dd`) and names a checkpoint current (`0x6b`).
  - *The live logs* (gateway-stun-session.log 17:06–17:18, gateway-wp-session.log and the later sessions) have no
    `0x356` and no unexplained C→S: the server never sent `0x355` or opened the map, so the map had no nodes; the
    clicks on checkpoints were plain `0x1a5` uses.
- **Ogham Manor's stairs.** `lg.ps1 poe2 rooms G1_15 1`: `stairs_down_1.arm` and `stairs_up_1.arm` are both
  `uniqueA1`, `stairs_up_2.arm` and `stairs_down_2.arm` both `uniqueB0`. Their AreaTransition_Animate objects: A (551,
  2553) ↔ (390, 1305), B (1664, 494) ↔ (572, 343). The rule taken: rooms sharing a letter are the two ends of one
  in-area way. The boss elevator is clicked, not walked into: "The manor's lift" below.
- **The checkpoint's footprint.** `CheckpointBase.ot`: `object_size = 2`, `blocking = true`. The server sends the
  checkpoint at the client's own cell; what was wrong is that the server's walk estimate ignored it.

**Built.**
- **`0x6b`** (`InstanceCheckpointsPoe2.CurrentCheckpoint`), on entering and whenever the current checkpoint changes (an
  activation, walking by another lit one, a travel). **Off by default** until seen live: `Game_POE2_CHECKPOINT_CURRENT=1`
  turns it on.
- **The current checkpoint is saved**: the lit list keeps the current one last (saved with `set_checkpoints`), so a new
  session revives at the right one.
- **Resurrect at Checkpoint** revives beside the current checkpoint, including one travelled to.
- **Travel, the client's way** (follow-up; `InstanceCheckpointsPoe2.List` / `OpenMap` / `ReadTravel`,
  `InstanceSessionPoe2.Checkpoints.cs`). The destination list (`0x355`: the activated waypoint as 0, each lit checkpoint
  as its position among the area's checkpoints + 1) goes out on entering once a checkpoint is lit, whenever it changes,
  and in answer to `0x354` in an area with checkpoints. A click on a checkpoint walks up, activates it (or makes it
  current) and sends `0x98` kind `0x2a` (its object, its number). A pick (`0x356`) travels when the player stands
  within 12 cells of a lit checkpoint and the number is another lit checkpoint (then current, `0x6b`) or the activated
  waypoint; anything else is refused and logged ("checkpoint travel to number … refused: …"). The guess before (a
  click on a far lit checkpoint teleported) is gone: such a click now walks up. On by default;
  `Game_POE2_CHECKPOINT_TRAVEL=0` turns the list, the map and the pick off. The Gateway logs
  `0x352 checkpoint list (wire 0x355)` and `0x98 open ui kind 42 (area map, checkpoint travel)`.
  Guesses: standing at a lit checkpoint as the condition (the client has none); the waypoint as destination 0 once
  activated; the map opened on every click on a checkpoint. The boss flag: "Boss checkpoints" below.
- **Footprint:** the walk estimate treats the cells within 2 of a checkpoint as blocked. On by default;
  `Game_POE2_CHECKPOINT_BLOCK=0` turns it off.
- **In-area transitions:** the generated level keeps its rooms' unique tags; each paired transition becomes an exit of
  the area itself with `InAreaTarget` = the partner's cell. Walking into one teleports the player to the partner
  (`0x1dd`); it must walk off before any transition is taken again. On by default; `Game_POE2_IN_AREA=0` turns it off.
- **The manor's lift** (WORLD-12, build 27491293; `Poe2Teleports`, `Program.Poe2Lifts.cs`, `InstanceSessionPoe2.Lifts.cs`).
  - *The pair.* A room's transition line ends with `transition="teleportN[disabled][-label]"` and leads to the point
    named `telepadN` in whichever placed room has it. `boss_entry.arm` has "teleport5-Arena" and `telepad6`, `boss.arm`
    "teleport6-%areaname%" and `telepad5`. The rule also pairs the stairs and the arena ways of G1_6, G1_7 and G1_11;
    only the lift is served from it.
  - *The object* is created under its own type (`1_15/Objects/BossElevatorTransitionDown`, `…Up`): AreaTransition kind 1
    (within the area) with the name shown as variant 0 + u32 ClientStrings row + 1 ("Arena"), or variant 2 + HASH16 for
    the area's own name; after InteractionAction a StateMachine with no states and no timers.
  - *InteractionAction's byte must be 1.* Bit 0 lands at the component's `+0x50` (reader `0x1421e18e0`) and the check
    `0x1421e1be0` refuses the interaction when it is 0: the player is teleported, but does not walk in, the lift stays
    and the label stays up (live). Everything else is still sent 0.
  - *The ride.* The click is echoed (`0x1c8`), the player walks to `interaction_distance_override` (5 cells), then
    `interaction_duration` (4 s) and `teleport_delay` (1.5 s) pass before `0x1dd` to the telepad. A second `0x1c8` on the
    `…End` object there plays the walk out. The client moves the lift itself.
  - *Moves and uses during the ride are not answered.* The client asks for them but plays its action on. Answering them
    left the player below the floor, or in the lift with the server's estimate elsewhere (live).
  - *The way back is hidden from a lone player, by the client.* `0x141909a20` checks whether every player of the area
    stands in a sector named `hide_teleports` (name hash `0xb149`); if so, `0x14190a180` hides all its area transitions.
    `boss.arm` lays that sector over the arena. The same objects are drawn at the top and not in the arena (live). The
    server creates the lift up all the same; the town portal leads out of the arena. No message that lifts the rule, for
    example after the fight, was found.

**To check live.**
1. `Game_POE2_CHECKPOINT_CURRENT=1`, Clearfell: activate two checkpoints; the log shows `0x2f9`, then `0x6b`; the
   current one looks lit (state 2) and the previous one goes back to 1.
2. Light three checkpoints in Clearfell. The log shows `0x352 checkpoint list (wire 0x355)` after each, and on
   re-entering. Click one of them: the player walks up, the log shows `0x98 open ui kind 42`, and the area map opens
   with a node per lit checkpoint (and the waypoint once activated). The node you stand at says "You are here"; the
   others say "Travel to Checkpoint" / "Travel to Waypoint". Click another node: with `Game_POE2_TRACE=1` the log shows
   `C→S chunk 0356 00 <number>`, then `checkpoint travel to checkpoint k at (x, y)`, and the player is beside it with no
   rubber-band. Not passing means: no nodes (the list not taken), the map not opening (kind `0x2a` wrong), or a pick
   with no move (the teleport is not the official answer; note what the client shows).
3. Open the map without standing at a checkpoint and pick a node: the log shows `refused: … stands at no lit
   checkpoint`. If the official game allows that, drop the condition. On a fresh character, the tutorial's `0354 00`
   on entering is answered with the list (`0x352` right after it).
4. Die after a travel: Resurrect at Checkpoint lands beside the travelled-to checkpoint.
5. Walking past Clearfell's first checkpoint (1037, 534) no longer puts the estimate inside it.
6. Ogham Manor (G1_15, generated): the four stairs drawn; walking into one puts the player at its partner, and the
   client does not try an area change.
   Seen on build 27491293 for one staircase, by walking onto it. A direct click on it is not answered (WORLD-05).

### Boss checkpoints (WORLD-04)

Static, on Steam build 27491293 (1.0) and its files; nothing here was seen live.

**Which type it is.** `Metadata/MiscellaneousObjects/Checkpoints/Checkpoint_Endgame_Boss` (MiscObjects row
`EndgameBossCheckpoint`). Its `.ot` says so: `BaseEvents { server_only = true  set_boss_checkpoint = true }`, and once lit
its minimap icon is `BossCheckpointActive`. The client's `BossCheckPointTutorial` waits for an object of that type
(`0x1410c8d00`). Of the 29 `.ot` files named after checkpoints only `CheckpointEndgameBoss_Conquerors` has the key too, by
extending it.
The names do not tell: `CheckpointBoss`, `CheckpointBoss_Rustking` and the like extend the ordinary checkpoint, with its
icon and without the key.

**Where it stands.** In the endgame maps only, whose other checkpoints are `Checkpoint_Endgame` (row `EndgameCheckpoint`).
183 of the 189 `Map…` areas generate with seed 1: 134 of them place it, 7 of those more than once, 121 of the 145 in a room
named for the boss. No campaign area does, so the campaign has no boss checkpoint to show. Neither map type was in
`server-objects.json`, so the maps had no checkpoints at all.

**Built.**
- `server_objects.py` writes both types (from the two MiscObjects rows) and `"baseEvents": {"bossCheckpoint": true}` for a
  type whose `.ot` chain has the key. **Run `install_data.py` again to get them**; with an older file the maps stay without
  checkpoints.
- `ServerObjectPoe2.IsBossCheckpoint` carries it to the area map's entry (bit 7 of the number's byte in `0x352`, wire
  `0x355`). Numbers, lighting, travel and Resurrect are the ordinary checkpoints'. Both types have the live-tested
  checkpoint's components and states, so their creation data has the same layout.
- A map's lit checkpoints belong to its instance: a return through a portal finds them lit, a new run starts unlit. They are
  not saved with the character, so a Gateway restart puts them out. Ours; the campaign's are saved as before.
- Some checkpoints stand on a wide pedestal that is not walkable (`MapSanctuary`'s boss, all of `MapOrnateChambers`: the
  nearest ground is 10 cells off). Travel and Resurrect looked no further than 8 cells and then took a cell on the pedestal;
  they now look as far as the activation reach (12).

**Left as they were.** `CheckpointTutorial` (G1_1), `CheckpointBoss_Rustking` (G1_5) and Acts 4 and 5's `CheckpointBoss` are
still not checkpoints to the server, though their `.ot` extends `Checkpoint`: they do not light. Counting them would move the
numbers, and an area's lit checkpoints are saved by number.

**To check live** (`Game_POE2_ENDGAME=1`, a map with a boss): both kinds are drawn; walking up lights them, the boss's with
its own minimap icon; on the area map its node says "Travel to Boss Checkpoint" and the others do not.

## Wave 107 — the progression rules checked 1:1: experience, death, resurrect, instance memory (2026-11-30)

Static work and unit tests on Steam build 26744644; nothing tried live. Everything that changes play is behind
**`Game_POE2_PROGRESSION_RULES=1`** (off by default); the one change always on is that Resurrect now sends the refilled
mana (`0x1cf` pool 1, a message seen live many times). Code: `Poe2ProgressionRules` (`Enabled`, `DeathPenaltyApplies`,
`DeathExperienceLoss`, `HighLevelFactor` / `WithHighLevelFactor`), `Poe2InstanceMonsters` (per-instance monster
memory), `InstanceSessionPoe2.Experience.cs` (`ProgressionRules`, `DeathExperiencePenalty()`: `0x2f9` with the new
total, then the save; the 95+ factor in `GainExperience`), `.ChargeSources.cs` (the death watch's first tick takes the
penalty), `.Monsters.cs` (Resurrect sends the mana), the Gateway's `Program.Poe2Progression.cs`
(`Poe2InstanceMonstersFor`) and four lines in `Program.Poe2.cs`. Tests: `ProgressionRulesPoe2Tests` (10).

**The audit.**

| Rule | Before | Correct (source) | Now |
|---|---|---|---|
| Experience curve | `data/tables/ExperienceLevels.json`, 100 rows | this build's `ExperienceLevels.datc64` equals it row for row (`dat.table`) | already right |
| Monster experience | DefaultMonsterStats Experience × the variety's ExperienceMultiplier; rarity through `monster_slain_experience_+%` folded into the multiplier (wave 49) | same (PoB2, poe2db) | already right (the shared `Progression.RarityMultiplier` is PoE1's, unused here) |
| Level penalty | `3 + level/16`, `((L+5)/(L+5+d^2.5))^1.5`, at least 1 % | the same in every PoE2 source found | already right |
| Level 95+ | none | PoE1's × 1/(1 + 0.1 (L − 94)); PoE2 players report the same drop, no official number | added, gated (PoE1's curve assumed) |
| Death experience penalty | none | none in the campaign (WorldAreas acts 1–4, 6 = the interludes); in the endgame (act 10, not towns) 10 % of the current level's span, never below the level's start, none at 100 (game8, gamerblurb, Steam threads; ClientStrings 2601 "Revive at Checkpoint … no experience penalty" confirms one exists) | added, gated |
| Life / mana per level | 16 + 12 L + 2 Str; 30 + 4 L + 2 Int; no attributes per level | `Character.ot` life_per_level 12, mana_per_level 4, attributes per level 0; Characters BaseMaxLife 16, BaseMaxMana 30 for every class | already right (accuracy_rating_per_level 6 is not sent: its key is not mapped) |
| Refill on level-up; cleared on death; flasks refilled on resurrect; monsters healed when the player dies | done | same | already right |
| Mana on resurrect | refilled on the server, **not sent** | the client must be told | fixed, always on (only when it changed) |
| Instance lifetime | Auth's InstanceRegistry: 6 min after the last player leaves | about 5–8 min | kept |
| Re-entering keeps killed monsters | no: monsters rolled anew on every entry | killed monsters stay dead | fixed, gated (`Poe2InstanceMonsters`: rolled once, the killed ones left out on re-entry, forgotten 6 min after the last player leaves) |
| Resurrect options; town portals | "Resurrect at Checkpoint" only; no portals | the client also has "Resurrect in Town" (ClientStrings 757), "in Hideout" (758), "Revive at Checkpoint" with revive coins (2600); `BasicTownPortal`, the HUD portal button (7348, 7453), Portal objects 1086 / 1087 | the resurrect options not built; town portals in "Town portal" below |

**Decoded.** The `0x6d` reader on this build is `0x142163fe0` (wave 93), wave 23's layout (u8 `+0x10`; flags bit 0
`+0x1a`, bit 1 `+0x1b`, bit 2 `+0x18`, bit 3 `+0x19`, bit 4 `+0x1c`). The death panel's click handler `0x1403b42f0`:
the button at `+0x340` calls `0x14212edb0(game+0x1a8, 1)`, `+0x348` the `0x6c` sender `0x142122300`, `+0x350` / `+0x358`
are gated on `+0x3b1` (likely the revive-coin purchase). `0x6c` is u16 id, **u8 = the game object's `+0x181`**, u8 0:
the "route" byte is state set before the click, not the button's own; which `0x6d` flags show "Resurrect in Town" is not
mapped. WorldAreas Act: 1–4 the acts, 6 the interludes, 10 the endgame (191 map areas, G_Endgame_Town, the Expedition
sub-areas). The level-up has no server message (none known in PoE1 either): the client derives the level from the
`0x2f9` experience.

**Integration.** Wave 105's map run passes through `Poe2InstanceMonstersFor` (the conflict in `Program.Poe2.cs` was
resolved that way), so a map instance keeps its kills with the rules on.

**Risks.** The death penalty and the 95+ factor come from third-party sources (poe2wiki is behind bot protection).
Survivors come back at full life at their spawn point, not where they were left (PoE1's `SavedMonster` keeps both). The
memory is per Gateway process: an Auth restart reuses instance ids, so a stale entry younger than 6 min could match.

**To check live.** With the switch: kill some monsters in Clearfell, go to the camp and come back within 6 minutes: the
killed ones are gone and the Gateway logs "instance …: N monsters left, K killed before"; after 6+ minutes away the
area is fresh. Die with mana spent and resurrect: the mana globe is full. Level up: whether the client plays the
level-up effect and the passive point hint on the `0x2f9` alone. The death penalty in an endgame area (wave 105): the
bar drops 10 % of the level. Chests and bosses (already kept) agree with the monster memory after re-entry.

## Town portal — the HUD's "Create a Portal to Town", the portal back and travel both ways (2026-11-30)

Live 2026-11-30: five clicks on the HUD's portal button each sent C→S `00D000` and the Gateway dropped them ("0x00d0
not framed"). Static work on Steam build 26744644 since, unit-tested, not seen live. On by default
(`Game_POE2_TOWN_PORTAL=0` turns it off). Code: Core `TownPortalPoe2.cs` (the messages and `PortalObjectPoe2`),
`InstanceSessionPoe2.TownPortal.cs`, `World/Poe2TownPortals.cs` (the open portals, the act's town, the town's marker);
Gateway `Program.Poe2TownPortal.cs` (switches, the arrival), with hooks in `InstanceSessionPoe2.cs` (one line in
`HandleLocked`, one in `Tick`), `Poe2ClientMessages.Framed`, `Poe2Areas.Transfer` (`ByPortal`, `At`) and
`Program.Poe2.cs` (the session's settings, `Poe2Spawn`, `TransferPoe2`). Tests: Core `TownPortalPoe2Tests` (16).

**Decoded.**
- **C→S `0xd0`**, route only. Builder `0x1421236f0`: nothing is sent while the local player's byte `+0x8c08` is set or
  its stat key `0x45f0` is not 0 (`disable_player_portals`, Stats row 17903 + 1); otherwise `0xd0` with the route byte
  `+0x181`, then a flush (`0x1421a8560`). Callers: the input action handler `0x14016ff10`, action **0x42** (jump
  table `0x140170bd0` / byte table `0x140170c50`, case `0x140170b84`), and the controller's radial menu `0x140176950`
  (`0x140176b4c`). It carries no item, no position, no count. ClientStrings 7348 `HUDPortalButtonDescriptionNoKey`
  "Create a Portal to Town", 7453 `HUDPortalButtonDescription` "Create a Portal to Town ({0})" ({0}: the key, as the
  NoKey variant shows). The `002B00` dropped in the same log is the item discard, not the portal.
- **The cast.** Character.ot lists `basic_action = "BasicTownPortal"`; ActionTypes row 512 BasicTownPortal, HASH16
  38745 (`0x9759`), so the player's Actor has skill **`0x20009759`**. The client registers the action type by name at
  `0x14146e1e4` ("BasicTownPortal", between "WalkEmerge" and "CaptureMonsterRope").
  `Metadata/Characters/Timelines/townportal/townportal_base.atl`, `portal_unarmed_01`: `lock_cancelling` 0–2.2097 s,
  `contact` at **1.5 s**, the CombatPortal surge sounds and `portal_summon_boss` charge effects.
- **Basic actions: the skill id is HASH16 | `0x20000000`** (not PoE1's `& 0x3fff`). The .ot parser `0x141e49e50`
  pushes each `basic_action`'s ActionTypes HASH16 (the row's u16 at +8) into the Actor type's `+0x120` list
  (`0x141e4a094`–`0x141e4a0c8`). The ClientActor constructor `0x142156ad0` passes that list to `0x142198dc0`
  (`0x142156b8c`–`0x142156b97`), which builds one skill per entry with the constructor `0x141e93930(skill, owner, u32 id,
  u16 action)`: id = HASH16 with `bts r15d, 0x1d` (`0x142198f68`) → skill `+0x40` (u32), action = HASH16 → `+0x44`
  (u16). Granted skills (the record reader `0x1421991a0` → constructor `0x141e92eb0`) take the record's u32 id and their
  GEPL's action. The `0x1c8` case of the Actor handler (`0x14215953e`) binary-searches the skill manager's sorted
  `+0x148` list (vtable `+0x168`) for the message's u32 skill (`+0x34`); **no such skill: the action is never built
  and the message is dropped** (`0x142159674` → `0x142159751`). So the `0x1c8` must name `0x20009759`. Live evidence of
  the rule: the client's own Interaction is C→S `0x1a5` skill `0x2000C266` (Interaction HASH16 49766), and our echoes of
  it play. The player's 22 basic actions (Character.ot): Move `0x20002909`, Interaction `0x2000c266`,
  InteractionChannelled `0x2000d24f`, BasicTownPortal `0x20009759`, RevivePlayer `0x20008ae1`, Emote `0x200066ca`, …
  No skill-list entry is needed: the Actor has them from its type.
- **No client-side block during the cast.** The `0xd0` builder's `+0x8c08` is on its game-state object (`+0x188` the
  local player, `+0x1a8` the connection), not on the action. It is written only by the S→C `0x96` case of the
  dispatcher `0x1421160a0` (`0x14211618a`, the message's byte `+0x18`) and by `0x14173b2a0` / `0x14173b8f0` /
  `0x14173bcb0` / `0x14173c1c4`; the skill-use builder `0x14211ef20` checks it too (`0x14211ef60`): an input lock. The
  client therefore sends `0xd0` for every press, cast or not; the cast's own `lock_cancelling` (0–2.21 s) only keeps
  another action from cutting it.
- **S→C `0xb2`: the portal list** (PoE1's `0x8f`). Found from the strings `on_map_portal_opened` /
  `on_map_portal_closed` (`0x14351ee50` / `0x14351ee38`), referenced only by the handler **`0x142141b30`**, called from
  the instance dispatcher `0x1421317e0` at `0x14213384a`, its case `0x1421337c2` = id `0xb2` (byte table
  `0x142135140`, dword table `0x1421350c0`). Factory: size `0x40`, vtable `0x143521b48`, reader **`0x142165270`**:
  u8 `+0x10` (route), u8 flags (bit 0 → `+0x3a`, bit 1 → `+0x3b`), u8 `+0x36`, u8 `+0x39`, u32 BE device `+0x30`, u16
  BE `+0x34`, u8 `+0x37`, u8 `+0x38`, u8 n, then n entries of 0x50 bytes: u32 BE object `+0x20`, u16 BE area HASH16
  `+0x24`; when the area is not 0: u16 BE variation `+0x48`, u8 `+0x4a`, u8 `+0x4c`, u8 `+0x4d`, wstr owner
  (`0x141d08540`), then a u16 BE length and that many bytes (`0x14087fb30`, `+0x28`). PoE1's layout plus the route
  byte and the trailing string. The handler finds each object (`0x141e80670`), its Portal component by name
  (`0x140e6e900`, "Portal" `0x1434e90c4`) and calls its vtable `+0xc8` with the area, the entry and the "opened" flag
  (new or changed entry); an entry listed before whose area is now 0 closes it (`+0xd0`). With device 0 the device's
  events are skipped. The handler keeps entries for objects that do not exist yet, as PoE1's.
- **The object.** `Metadata/MiscellaneousObjects/MultiplexPortal` (extends PortalBase): Positioned (object_size 1, not
  blocking), BaseEvents (server only), StateMachine (standard_portal 1, portal, map_device_index -1, map_device_large
  0), Animated (`portal2.ao`), Portal, Transitionable, MinimapIcon (icon 4), InteractionAction
  (interaction_distance_override 20). The Portal creation reader **`0x141de33e0`** reads one u8, the type, and stores
  it in the "portal" state (`0x141de3440`, "Tried to set multiplex portal type twice"), as PoE1. MultiplexPortal.ot
  names the types: 1 Player, 2 Town, 3 Map Device, 4 Map Return, **5 Camp Teleport** (label OwnedPortalDescription
  "Portal to {0} - {1}" with `portal_owner`, or MyPortalDescription), 6 Return To Parent Area, 7 Return To Child Area.
  Transitionable (`0x1421908e0`): u8, low 7 bits the state. PlayerPortal.ot (portal_to "town") and TownPortal.ot
  (`server_only`, `no_serialise`) also exist: **TownPortal is a marker**, placed 6 times in the camp's town_1.arm round
  the waypoint ((306, 250), (290, 230), (296, 273), (266, 233), (274, 276), (257, 253)) and 6 times in the hub's
  town.arm (wave 105): where the portals back stand.
- **Limits.** One rule is the client's: no `0xd0` while `disable_player_portals` is set. A Portal Scroll
  (`CurrencyPortal`, BaseItemTypes row 27, Usable, stack 40) still exists and drops.

**Built.**
- `0xd0` is framed (3 bytes). Outside a town it starts the cast: S→C `0x1c8` on the player, skill `0x20009759`, flags
  `0x0408` (the server-started basic action layout of waves 80 and 89), e.g. `01C8 00001000 00000000 00 0000 0408 <from
  x y> <same cell> 20009759 FFFF 00`. Live 2026-11-30 the first version named `0x1759`: the client dropped it, no cast
  played, and the player pressed five more times. Presses until the cast's `lock_cancelling` ends (2.21 s) are ignored
  (log "ignored, the cast is still locked"); one after it casts again. At the contact (1.5 s) a MultiplexPortal opens
  3 cells east of the player (or at the player), and the character's earlier portal closes (`0xb2` area 0, `0x2fa`).
  The list goes 0.1 s after the create and again 0.6 s later (PoE1's lesson: a list in the same read as the create is
  lost). It leads to the town of the area's act (WorldAreas Act; the one with the character's waypoint first).
- A Portal Scroll right-clicked in the main inventory (C→S `0x70`) spends one and does the same.
- The camp (or any town the portal leads to) shows the portal back at its first TownPortal marker, listed once before
  its create (so it stands idle rather than opening), leading to the area it was opened in.
- A click on a portal (`0x1a5` on its object) walks to it (2 cells); the field portal then changes area to the town
  and the player arrives beside the marker; the portal back changes area into the **same instance**
  (`TransferPoe2(instance:)`) and the player arrives at the portal's cell; that closes the portal. An instance that
  is gone (6 min after its last player) gives a new one of the area.
- Entering the portal's own area and instance again shows it standing.
- Saved: the open portal is per character in the Gateway's memory (`Poe2TownPortals`, as PoE1's `OpenPortals`); the
  client keeps nothing for it.
- Switches: `Game_POE2_PORTAL_CAST=0` (no cast, the portal at once), `Game_POE2_PORTAL_TYPE=1..7` (default 1),
  `Game_POE2_PORTAL_SCROLL_COST=1` (the button needs and spends a Portal Scroll; off).

**Not settled statically.** Which portal type the official server creates (1 Player as PoE1's scroll portal, or 5
Camp Teleport whose label names the area and owner), whether the button spends a Portal Scroll, the flags of the
cast's `0x1c8` (bit `0x08` of `0x0408` is unexplained; the client ORs `0x8000` in and keeps them at action `+0x142`),
what the official server does with a press during the cast (we ignore it until the lock ends), and whether the portal
stays open while the player is in town (PoE1's does; it closes when taken back).

**To check live** (`Game_POE2_TRACE=1`).
1. In Clearfell, click the HUD portal button once. The log no longer shows "0x00d0 not framed" but "portal: 0xd0:
   casting a portal to G1_town", `0x1c8 action 0x1000 … 20009759FFFF00`, then about 1.5 s later "town portal 0x… opens
   at …", a `0x2f7` of MultiplexPortal and `0xb2` twice. In the client the character plays the portal cast (both hands
   charging, the surge sound) and the portal appears to its right as the cast peaks, with the label "Town Portal" (type
   1). No "Buffer Underflow" report (`client error report:` lines). If no cast plays, settle it objectively: run
   `scripts/re/frida/poe2-hit-timing.js` (it hooks the Actor handler `0x142159130` and StartAction `0x141e4d4d0`) and
   check that the `0x1c8` read with skill `0x20009759` is followed by a "net" StartAction (none: the skill lookup failed;
   one returning 0: StartAction refused it).
   Then press the button 5 times quickly: one cast, one portal; the log shows "ignored, the cast is still locked" for
   the presses after 1.5 s. A press 3 s later casts a second time and replaces the portal.
2. If the cast plays but no portal is drawn, or a report appears: retry with `Game_POE2_PORTAL_TYPE=5`, then with
   `Game_POE2_PORTAL_CAST=0`, and note which draws.
3. Click the portal: the player walks to it, the camp loads, the player stands beside the portal back near the
   waypoint ("arrives at … by the town portal"), and the portal back reads "Clearfell" or "Town Portal".
4. Click the portal back: Clearfell loads in the same instance (the killed monsters stay dead with
   `Game_POE2_PROGRESSION_RULES=1`; the log's `0x29 connect to instance N` repeats the first N), the player stands at
   the portal's cell, and no portal stands any more.
5. Open a portal, leave by the area's exit and come back by the waypoint: the portal stands again where it was.
6. In the camp the button does nothing (log "no portal from G1_town").

## Wave 67 — drops from the game data where it has them (2026-11-29)

Static work on Steam build 26744644; not tried live. Code: `Poe2Drops` (new, World), `Poe2Currency.RollDropRarity` /
`DropRarityChances` / `RareModCounts`, `Poe2Items.DropChance` / `IsGearBase` / `UnreleasedClasses`,
`InstanceSessionPoe2.Loot.cs` (`DropLoot`), `Program.Poe2.cs` (`Game_POE2_GOLD_CHANCE`); tests in `DropsPoe2Tests.cs`.
It replaces the invented constants of waves 25, 29, 30, 33, 42 and 49's drop rolls.

**What the client's data has** (read with `dat.py`; no new data file: everything is already in `item-types.json`,
`gems.json` and `monster-mods.json`):
- *BaseItemTypes DropLevel* gates every drop: currency (Orb of Transmutation 1, Regal / Exalted / Alchemy / Artificer's
  5, Chaos / Chance / Gemcutter's 12, Lesser Jeweller's 25, Divine / Vaal / Annulment / Mirror 35, Hinekora's Lock 46,
  the Greater orbs 46 / 72, the Perfect ones 72 / 79), gear, flasks (Lesser 1, Medium 4, Greater 10 ...), charms (Ruby
  / Sapphire / Topaz 5 ... Golden 50), runes (Lesser 5, 11), jewels (20), waystones (58+).
- *The uncut gem tiers*: UncutGemTiers names a BaseItemTypes row per tier, and its DropLevel is the tier's level:
  Uncut Skill Gem (Level 1–14) 1, 4, 7, 11, 15, 19, 23, 27, 32, 37, 42, 47, 53, 59, then 62 for 15–20; Support (1–5) 1, 16,
  33, 45, 55; Spirit (4–14) 11 ... 59, 62 for 15–20. The wave-30 rule took the tier from the monster's level directly
  (a level 2 monster dropped tier 2).
- *The rarities' own mods* (wave 49): item quantity +400 / +1980 / +2400 %, item rarity +25 / +167 / +1500 %, and
  `monster_drop_higher_level_gear` 0 / 1 / 2 for magic, rare and unique monsters.
- *Rarity.datc64*: Magic 1–2 mods, Rare 4–6 (the Orb of Alchemy's "4 modifiers" agrees; wave 42 rolled 3–6).
- *UniqueStashTypes*: Claw, Dagger, Sword, Axe, Flail, Trap and the two-handed sword and axe have no unique
  (TotalCount 0): PoE2 has their "Four" bases but not the weapons. They no longer drop (`UnreleasedClasses`, with the
  fishing rod); nor do the unsellable bases (the gamble placeholders, the ascendancy gloves).
- *Not in the bundles* although the schema has them: DropPool, GoldActScaling, GoldConstants, GoldPriceFromItemLevel,
  BossKillEvent, ItemisedCorpse. `MonsterMapDifficulty` / `MonsterMapBossDifficulty` are there but every
  quantity / rarity / life / damage value is 0. BaseItemTypes' unnamed bool after FragmentBaseItemType (`_22`) is set on
  240 rows (keys, scouting reports, PoE1 leftovers): a "not a world drop" candidate, none of them in the drop lists.
- *Server-side, unknowable from the client*: the drop chance per monster, the share of each kind, the currency
  weights, the gold amounts, the base weights, unique items (UniqueStashLayout has their Words names and art, not their
  bases or mods), bosses' specific drops. These are ours, below, after public knowledge.

**The rules** (`Poe2Drops.Roll(tables, context, random)`):
1. *How many items*: `Game_POE2_DROP_CHANCE` (default 10) % × (1 + quantity / 100), the whole part always, the fraction as
   a chance, at most 40: a normal monster 0.1, magic 0.5, rare 2.08, unique 2.5 (+ a guaranteed rare).
2. *The kind of each* (‰, ours): gear 630, currency 250, flask 50, charm 25, uncut skill gem 25, support 15, spirit 5,
   among the kinds that have something at the item level.
3. *Item level*: the monster's level + its higher-level gear (a rare's +1, a unique's +2).
4. *Gear*: a PoE2 base of a released class the item level reaches, each as likely; magic 24 % and rare 6 % (ours) ×
   (1 + rarity / 100), normal what is left (a rare monster: 64 % / 16 %; a unique: 4 % / 96 %); rares 4 / 5 / 6 mods by
   7 : 4 : 1 (PoE1's odds). A unique monster or a boss drops no normal gear and always a rare (0.2.0g).
5. *Currency*: `Poe2Drops.Currency`, 37 orbs, shards and quality currency by weight; the "rare" ones (regal and up)
   × (1 + rarity / 100), PoE2's rarity making currency rarer rather than more (0.2.0g). PoE1's leftovers (Orb of
   Alteration, Portal Scroll, Scouring, Chromatic ...) do not drop.
6. *Flasks and charms*: by DropLevel, magic at times, never rare. *Uncut gems*: the highest tier the item level reaches;
   tiers that share the last DropLevel need 4 more each (Level 16 at 66 ... 20 at 82, ours).
7. *Gold* apart: 25 % × (1 + quantity / 100) piles (`Game_POE2_GOLD_CHANCE`), each 2 + 0.6 L + 0.012 L² coins (L the
   area level: 3 at 1, 14 at 15, 45 at 40, 127 at 80) × 0.75–1.25 × (1 + rarity / 100); 4 % × (1 + rarity / 100) of the
   piles are "rare gold", × 5 (0.2.0g's rare gold).
8. *Guarantees for chests* (0.2.0g): a magic chest at least one magic item, a rare or unique chest a rare one.

Simulated on the real tables (1500 kills, 10 % magic, 2 % rare): level 10 gives about 270 items (200 gear, 70 currency
and gems, 15 flasks and charms) and 650 gold piles worth 11 700 gold; level 75 about 140 000 gold.

**For chests** (the chest work): `Poe2Drops.Roll(new Poe2DropTables(types, gems, mods), new Poe2DropContext(level,
rarity, quantity, itemRarity, Poe2DropSource.Chest), random)` returns the items to place, gold included.

**Sources and confidence** (the numbers in `Poe2Drops` say which are ours): the 0.2.0g patch notes and GGG's loot post
(rarity tiers for gear, currency and gold, normal items cut at high rarity, bosses no normal items, the unique / rare
chest guarantees): high for the rules, none for numbers. PoE1's drop rules (16 % base drop chance, quantity as more
items, rarity × magic / rare): medium as PoE2's. The currency weights, kind shares, drop and gold chances and gold sizes:
low, ours, ordered by the public picture (wiki currency pages, trade prices) and Act 1 play. The poe2wiki.net pages were
behind a bot check here; poe2db has no drop-rate page.

**To check live** (Clearfell, Gateway `Game_POE2_TRACE=1`):
1. Kill normal monsters: roughly one item in ten kills and a gold pile in four; mostly armour and jewellery, Scrolls of
   Wisdom and Transmutation Shards; no sword, axe, dagger or claw; gold 2–5 a pile at level 1–3.
2. A magic pack drops a few items; a rare monster 2–3 items plus 5 gold piles, its gear one item level above the area's.
3. A Regal Orb or Exalted Orb now and then from level 5; no Chaos Orb below level 12.
4. `Game_POE2_DROP_CHANCE=100 Game_POE2_GOLD_CHANCE=100`: every normal kill drops one item and one pile.
5. Uncut gems: (Level 1) in the first areas, (Level 2) from area level 4, an Uncut Support Gem now and then.
6. A charm or a flask on the ground: its label, the pickup, the tooltip (a charm has no Flask values in the item types:
   check its charges show).

Not done: unique items, bosses' own drops (the quest items, first-kill bonuses), runes, soul cores, jewels and waystones
(not in `item-types.json` yet; most are past Act 1 anyway), the player's own item quantity and rarity (no stat summed
yet), area-specific drops, the PoE1 character-level penalty (not known for PoE2).

## Wave 68 — chests and breakable containers (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet, and the Gateway sends no chest unless
`Game_POE2_CHESTS=1`. Code: `ChestObjectPoe2.cs`, `Poe2Chests.cs` (World), `InstanceSessionPoe2.Chests.cs`,
`Program.Poe2Chests.cs` (Gateway), `scripts/re/poe2/chests.py` (writes `data/poe2/chests.json`), tests in
`ChestsPoe2Tests.cs`. Small edits: `InstanceSessionPoe2.cs` (constructor `chests` / `openedChests` / `onChests`, the
use handler, the move, the tick, the creations), `InstanceSessionPoe2.Loot.cs` (dropped items' ids after the chests),
`InstanceSessionPoe2.Slams.cs` (an area hit breaks breakables), `Program.Poe2.cs`.

**The object type (high confidence).** The client's GameObjectRegister loader (`0x141e83130`) walks the Chests rows
(`imul 0x19a`) and registers each Id on the .ot named at row `+0xd1` (InheritsFrom), as it does the NPCs rows
(`imul 0xbf`, `+0x10`). So a row without an .ot of its own (`Metadata/Chests/MossyBoulder1`, the Ezomyte figurines) is
created as `ObjectTypeHash(Id)` with `Metadata/Chests/Chest.ot`'s components: Positioned, BaseEvents, Animated,
Chest, Stats, ObjectMagicProperties, InteractionAction (client: Render, Targetable). Chest.ot names no model: the row's
first AOFiles entry goes in Animated. One captured type disagrees with itself: the Grelwood's `HagCauldron` is Chests
row 565 with InheritsFrom `Chests/Chest`, while its own .ot adds a StateMachine (`open`); which one the register's entry
builds is not known, so it is left out (`chests.json` "ambiguous"). Clearfell's `CampsiteChest` (row 564) is its own
InheritsFrom and has the StateMachine.

**The Chest component (high confidence on the layout, not seen live).** The component pool is registered by
`0x140067df0` (`"Chest"`, pool `0x1445da5f0`); its factory `0x141dc4df0` allocates 0x190 bytes and the constructor
`0x141dc5220` installs vtable `0x1434e6be8` (the `ClientChest` factory `0x1416f04b0` builds on it with `0x1433b8280`).
Slot 19 (`+0x98`, the creation reader for every component on this build: ObjectMagicProperties' slot 19 forwards to its
reader `0x141dd5850` at slot 22, ControlZone's is `ret 0`) is **`0x141dc50d0`**: u8 flags (bit 0 opened `+0x168`,
bit 1 `+0x169`, bit 2 `+0x16a`, bit 3 `+0x16c`, bit 4 `+0x16b`), u8 `+0x16d`, u8 `+0x16e`, then the vtable's `+0x108`.
Slot 17 `0x141dc4ff0` (the writer) emits exactly those 3 bytes. Slots 20 and 22 (the update readers; 21 forwards to
20, and the `0x2f9` case calls `+0xb0`) are `ret 0`: a component update carries nothing. Slot 24 `0x141dc56c0` is the
client's own open: it refuses while `+0x168`, `+0x169` or `+0x16b` is set, sets `+0x168` and calls `+0xe8`. The server
sends the flags 0 (closed) or 1 (opened) and two zero bytes.

**The opening is S→C `0x1e4` (decoded, high confidence; live 2026-12-01 showed the gap it fills).** Re-creating the
chest with the opened bit (as PoE1's opening encounter did) showed a figurine already broken, with no animation: the
creation only shows the open clip's end. The world factory `0x142197070` builds message `0x1e4` (class vtable
`0x1435229d8`); its reader `0x141f7b0a0` reads the object header, u8 flags (bit 0 → `+0x20`, bit 1 → `+0x21`, bit 2 →
`+0x22`), u8 → `+0x23`, u32 big-endian → `+0x24` (the writer `0x141f7b000` mirrors it). The world handler `0x142143b00`
finds the object by the header's id (`0x1421444a3`) and switches on id − `0x1af` (byte table `0x142145bc4`): `0x1e4` is
case `0x142145509`, which takes the object's Chest (`0x140196dd0`) and copies `+0x20` → Chest `+0x168`, `+0x21` →
`+0x169`, `+0x23` → `+0x16e`, `+0x22` → `+0x16b`. When `+0x168` turns on, it looks up the `+0x24` object
(`0x141e80670`) and calls the Chest's vtable `+0xe8` with it: ClientChest (vtable `0x1433b8280`) has `0x1416f0940`
there, which runs `+0x110` = `0x141dc5810`, the clip lookup `0x141dc5c20` (the Chest data's own name, else
`open_front` / `open_left` / `open_right` / `open_back` by the opener's side when the model has them, else `open`) and
the play (`0x141d51080`), with the `.ao`'s SoundEvents for the clip (EzomyteStatueGreen01.ao: "Small" at 0,
"Small_Shatter" at 0.41 s; MossyRockChest1.ao: the roll's impact at 0.41 s). A change of `+0x21`, `+0x23` or `+0x22`
calls `+0xf8`, `+0x108` or `+0x38`; the server sends them as the creation's (0), so none runs. The server sends
`01e4 <chest> 00000000 00 0000 01 00 <player>` (`ChestObjectPoe2.OpenedMessage`).

**The blob** (`ChestObjectPoe2.Blob`): object flags 02, no base data; Positioned the server objects' 17 bytes;
Animated 01 + `WStr32` model; Chest 3 bytes; Stats the empty 7 bytes; ObjectMagicProperties a normal monster's
`08 00 00 00` (identified, as every object's; with `Game_POE2_CHEST_RARITY=1` a magic or rare chest writes its rarity as a monster's, identified, no
mods); InteractionAction 00; StateMachine (CampsiteChest) `01 00` + the `open` value + 02; MinimapIcon 02;
Transitionable 1 closed, 2 opened (a guess, for the 137 types that have one); tasks 00. A boulder at (1160, 1348):
`0200 88040000 44050000 00000000 0000 000000 01 04000000 <m.ao> 000000 00000000000000 08000000 00 00`.

**The data** (`chests.py`, medium confidence on the unnamed columns). 961 writable chest types (of 1033 rows), 51
clusters with chests. Columns read: `drops` = `_6` (1 an urn, 0 its "Empty" twin, 2 a boulder or a figurine, 4 a
basket, 6 an effigy, 10 a chest or strongbox, 20 a large strongbox; `_42` is 100 × `_6` on every ordinary row, an item
quantity in percent); `breakable` = `_8` (true for urns, boulders, baskets, figurines, barrels; false for chests,
strongboxes, the tutorial chest); MinLevel / MaxLevel; ChestEffects (the mossy chests' rarity glow); the .ot Chest
section's `rarity` (Magic / Rare) and the `*MagicAndRare` rows. Chest.ot's own keys are few (`opening_destroys`,
`drop_slots = 2`, `item_drop_delay`, `large`); PoE1's `open_on_damage` is not an .ot key here, hence `_8`. ChestClusters:
Id, chests, weights (`_2`), min, max (`_3`, `_4`), spread (`_5`): `MossyBoulders` (1–3, 8), `FigurineGreen` (3–5, 15).

**Where chests spawn.**
- *The level.* A room line or a tile .tmd record whose type is a chest. The room lines are in the captures: Clearfell
  seed 1 has the CampsiteChest "Abandoned Stash" at (1160, 1348) (`1_2/Rooms/Unique/campsite_03.arm`; campsite_01/02
  place it too), the Grelwood the HagCauldron (left out). Act 1's tiles hold a few more as .tmd records
  (`x y 1 wx wy z angle quaternion flip 1 "model.ao" "" "" "Type"`): the Grim Tangle's `GrimTangleBoulder1–6`, the
  canopy's `CarverTribeWickerBasket01–03` and `EzomyteChest_01–04` (the `*_chest.tmd` tile variants); none in the 178
  tile files Clearfell's and the Grelwood's captured generations use under the names that match their .tdt. The walk-map
  recorder hooks room lines only, so tile chests come with the generator's objects (`Poe2Chests.FromLevel` takes any
  `Poe2Areas.PlacedObject` list, `Poe2Chests.InArea` also the generator's rooms).
- *Scattered by the server (ours).* No table ties chests to areas: WorldAreas, MonsterPacks, Environments have no such
  column, `SpawnAdditionalChestsOrClusters` is stat-driven (maps), and the woods' `.ddt` doodad tables and Clearfell's
  rooms hold no chest. The pools (`Poe2Chests.Pools`): Act 1's outdoor areas (G1_2, G1_4–G1_7) get the mossy chests and
  trunks (one in five their `MagicAndRare` twin: magic 70 %, rare 30 %), and the MossyBoulders and FigurineGreen clusters;
  one chest per 100 000 walkable cells (at most 8) and one cluster per 40 000 (at most 16), on open ground 40 cells from
  the arrival and the exits and 20 from each other, clear of the monsters and server objects. Clearfell (520 562
  walkable cells) gets 5 chests and 13 clusters. The list is rolled from (area, seed, instance), so it is the same at
  every entry into the instance.

**The flow (the click as the NPCs', medium confidence; the open itself unverified).**
- A click is C→S `0x1a5` with the interaction `0x2000C266` and the chest as target (as an NPC's or a ground item's):
  echoed (`0x1c8`), the walk estimate goes to 3 cells past the object size (ours), and on arrival the chest opens.
- An attack skill (Punch, a weapon's attack, a bolt) on a breakable is echoed the same way and breaks it at the swing's
  contact (a bolt after its flight); a slam's area hit breaks every breakable within its radius. A chest that is no
  breakable ignores attacks; a click on a breakable opens it too. A move before the open cancels it.
- The open: `0x1e4` with the player as the opener, on the object the client has (its open clip plays), then the
  StateMachine (`open` = 1) and Transitionable (2) as component updates (`0x2f9`) when the type has them, so it matches
  the chest an area entry creates opened (`InstanceSessionPoe2.ChestOpenedMessages`). Then the drops: the chest's `drops` rolls of a monster's drop at the area level (currency,
  gold, uncut gem, equipment, magic or rare at times; a magic chest 1.5 × the rolls, a rare 2 ×), on the chest's cell; a
  breakable's rolls land 35 % of the time (ours). This is the one place (`RollChestDrops`) to switch to the monster loot
  tables when they land.
- The opened chests are kept per area instance while the Gateway runs (`Poe2OpenedChests`): a return finds them open.

**Not done.** Strongboxes and their waves (`StrongboxPacks` names the MonsterPacks; no strongbox is placed); the
CampsiteController's `complete` state (its minimap icon) when the stash is opened; the HagCauldron; tile chests until the
generator gives its objects; bolts breaking breakables on their way; chests blocking the server's walk estimate; `opening_destroys` (no Act 1 type
sets it). The Lute Box's `open` state is `per_player_quest_flag_state_open_1 = UnaLuteQuestDeliveredLute` in its .ot
(`on_or_create_state_open_1` jumps to the clip's end), yet the opening sets it to 1 as every `open` state: whether it
should follow the flag instead is not settled.

**To check live** (Clearfell from the camp, `Game_POE2_CHESTS=1`, `Game_POE2_TRACE=1`):
1. The area loads with no "Buffer Underflow" and no "Unknown object type": the log lists `N chests`. A stop at the first
   chest points at the blob (try `Game_POE2_CHEST_SCATTER=0`, the CampsiteChest alone at (1160, 1348)).
2. The chests and boulders are drawn with their labels ("Chest", "Boulder", "Figurine").
3. Click a mossy chest: the player walks up, `=> 0x01e4`, the lid opens (its animation and sound), items fall.
4. Punch a boulder or a figurine: it breaks at the swing with its shatter animation and sound. Slam near a cluster (a mace's Rolling Slam): all break.
5. Leave and come back to the same instance: the opened ones stay open. Note any C→S message on the click other than
   `0x1a5` (a chest's own interaction).
6. With `Game_POE2_CHEST_RARITY=1`, a magic chest's label turns blue.

**Crash risks.** A wrong byte in the blob stops the area's load at the first chest (hence the switch, off by default).
An unknown type crashes the client (wave 27): every type sent is a Chests row (registered) or a captured .ot type.

## Wave 69 — the modifier pools, 1:1 with poe2db (2026-11-29)

Static work on Steam build 26744644; not tried live. Code: `scripts/re/poe2/mods.py`, `scripts/re/poe2/poe2db_mods.py`
(new) and its output `scripts/re/poe2/poe2db-mods.json` (committed community data), `Poe2ModTable` (pools, options,
domains, affix rolls, tiers, essences), `Poe2Currency.AffixLimits` (one line); tests in `ModsPoe2Tests.cs`.

**What the game data has** (`dat.py`, `Mods.datc64` and friends):
- *The pools are exact.* An item draws from its BaseItemTypes.ModDomain (1 equipment, 2 LifeFlask / ManaFlask /
  UtilityFlask = flasks and charms, 11 jewels), GenerationType 1 / 2, the first of the mod's SpawnWeight_Tags that the
  item has. With that rule the item's candidates equal poe2db's "Base" table for 63 class pages: Rings 203, Amulets 209,
  Belts 135, Wands 185, Bows 140, Body Armours (str) 144, every armour slot and attribute, Foci, Quivers, Bucklers,
  Sceptres, Staves, Quarterstaves, Crossbows, Spears, maces, Life / Mana Flasks 57, Charms 51, Ruby 50 ... Diamond 160.
  The few extras are one-off bases (a str_dex buckler, a "cannon" crossbow) and old tiers poe2db hides
  (LifeGainedFromEnemyDeath8 ...).
- *Mods.Tags are tags the mod gives the item*: the wands' and foci's element spell damage prefixes add
  `no_cold_spell_mods` ... so a wand gets one element; the Withered Wand's base already has four of them (chaos only).
  The roll now adds them to the item's tags before drawing.
- *Mods.ImplicitTags are the mod's own tags* ("attribute", "life", "attack", "unveiled_mod" ...): written as `modTags`
  for omens and "of a type" crafting.
- *The weights are not in the client*: every SpawnWeight_Values entry is 0 or 1 (7933 ones). poe2db shows them per class
  (the `new ModsView({...})` JSON of each class page, `DropChance`): Strength 1000 on rings, 500 on str/dex armour, 250
  on spears and sceptres; spell damage on wands 1000 down to 50 by tier; chaos resistance 250. A page's weight belongs
  to the first of the mod's spawn tags its base has, so `mods.py` puts it on that (mod, tag).
- *Essences*: EssenceMods.datc64 (Essence, EssenceTargetItemCategories, Mod) — the Lesser Essence of the Body gives a
  ring IncreasedLife2 and armour / belts IncreasedLife3; the Perfect ones and the essence-only rows never spawn.
- *Corrupted implicits*: GenerationType 5 (Domains 1 and 11, the Vaal Orb's; poe2db calls them corrupted
  enchantments); GenerationType 3 with weights in Domain 1 are the CorruptionUpgrade rows. *Desecrated*: Domain 28's
  prefixes and suffixes for items (Amanamu / Kurgal / Ulaman; the "Map..." rows there are waystone mods).
- *Unused columns checked*: GenerationWeight is empty on every item mod, MaxLevel 100, CraftingItemClassRestrictions
  empty; SpawnLevel_Override is 1 on 197 desecrated rows and 30 on four armour / evasion suffixes (meaning not known; not
  used). HASH16 stays unique over all 2676 rows.

**mods.json** now keeps every row an item can get with `source` (regular, desecrated, corrupted, corruption_upgrade,
essence), `domain`, `modTags`, `addsTags`, `essences` ([essence BaseItemTypes Id, [ItemClasses Ids]]) and the weights;
a weight poe2db does not know (it shows 1, or 0 for flasks and charms) is a guess marked `"guess"`: the median of the
mod's known weights on other tags, else of its family's, else 1000 (regular) / 1 (other pools). 2475 (mod, tag) weights
come from poe2db, 2343 are guesses: on released equipment almost none (the tri-attribute armour, a few jewellery cast
speed rows), but all of the flasks, charms, jewels, traps and the corrupted / desecrated pools.

**The roll** (`Poe2ModTable`): `Candidates` / `Roll(tags, itemLevel, kind, existing, random, options)` with
`ModRollOptions(Source, MinimumLevel, RequiredModTag, ExcludedModTag, Filter, Domain)`; `RollAffix` / `RollAffixes`
(an open kind under the rarity's limits), `RollCorruptedImplicit` (an enchantment, the magic properties' bit 6 list:
a guess), `Ladder` / `TierOf`, `EssenceMods(essence, itemClass)`, `Chances`. Affix limits: magic 1 + 1, rare 3 + 3,
a rare jewel 2 + 2, flasks and charms never rare; the rings' implicits move them as before. The orbs and drops use the
same `Roll`, so they get the weights, domains and added tags without a change.

**Sources and confidence**: the pools, levels, ranges, families, tags and essences are the client's (high; poe2db agrees
on every class). The weights are poe2db's (medium: poe2db's own numbers, which the client does not carry); the guesses
low. The poe2wiki.net pages answered "Access Denied" here.

**To check live** (Gateway with the regenerated `mods.json`):
1. Transmute and augment ten Iron Rings: the suffixes are mostly attributes, life / mana on kill, resistances, chaos
   resistance rarer (250 against 1000); never a flask or jewel mod.
2. A Withered Wand: only chaos spell damage among the element prefixes; after a fire prefix on another wand, no cold.
3. A magic Lesser Life Flask drop: a flask mod (recovery, charges), not an equipment one.
4. A Vaal corrupted implicit (when the Vaal Orb lands, wave 72): its line shows above the implicits; if the client stops
   on it, send it in the implicit list instead (`Rolled`).

Not done: the weights of flasks, charms, jewels and the special pools (nobody publishes them), SpawnLevel_Override,
rune and soul core stats (SoulCoreStats, not Mods rows: wave 72's), jewels as bases (wave 70), Talisman / Claw / Dagger
pools exist but the classes do not drop.

## Wave 70 — item bases, their properties, and unique items (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live. Code: `Poe2ItemProperties` (new, World),
`Poe2Uniques` (new, World), `Poe2Items.ItemType` (new fields), `Item.NoData` (`InstanceItems.cs`),
`InstanceSessionPoe2.Equipment.cs` (`EquipmentModifiers`, `MainHand`, the Spirit message), `InstanceSessionPoe2.Currency.cs`
(`Restored`: a saved unique), `InstanceSessionPoe2.Uniques.cs` (`Game_POE2_UNIQUE`), `Program.Poe2.cs` (loads the
uniques), `scripts/re/poe2/item_types.py`, `scripts/re/poe2/uniques.py` (new, writes `data/poe2/uniques.json`); tests
in `ItemBasesPoe2Tests.cs`.

**Every base in item-types.json** (`item_types.py`, rerun it; 4144 types, was 3796). Added: runes, soul cores and
talismans (`Metadata/Items/SoulCores/`, 305: Base, Stack, SoulCore), jewels (9), waystones (`Maps/MapKeyTier*`, 16:
Base, LocalStats, Mods, Quality, Map), precursor tablets (`TowerAugment/`, 8) and relics (10), each with its item class.
Per base, from the client's tables:
- `requirements` (AttributeRequirements, columns Str / Int / Dex: Silk Robe 37 Int, Full Plate 54 Str, Plated Buckler
  18 Dex, Shrine Sceptre 17 Str and 38 Int; the level 1 bases need none, left out);
- `block` (ShieldTypes: the Leather Buckler 20 %), `spirit` (ItemSpirit: the sceptres' 100), a crossbow's `weapon.reloadMs`
  (WeaponTypes ReloadTime), `armour.movementPercent` (ArmourTypes IncreasedMovementSpeed, when set);
- `runeSockets`: the .it chain's Sockets `socket_info` ("count:item level:weight"): 2 on body armour, two-handed weapons
  and staves, 1 on other weapons (wands and sceptres included), helmets, gloves, boots, shields, bucklers, foci; jewellery,
  belts and quivers list sockets only at item level 9999: 0;
- a charm's `flask.buffs` (Flasks UtilityBuff → UtilityFlaskBuffs → BuffDefinitions: the Thawing Charm's
  `utility_charm_freeze_immunity`; its RecoveryTime is the duration);
- a rune's `socketable` (SoulCores: level, SoulCoreTypes Id, CanSocketInJewellery; SoulCoreStats per
  SoulCoreStatCategories: the Lesser Desert Rune gives a Martial Weapon 4–6 added fire, a Wand or Staff 6 % gained as fire,
  Armour 10 % fire resistance); `waystoneTier` (Maps Tier).

**The item data of the new components (medium confidence, not seen live).** `Item.Supported` had no `Spirit`, `Belt` or
`SoulCore`, so a sceptre, a belt or a rune could not be sent at all (`Payload` threw). They are now data-less, like
`Shield` and `Usable`: their values are per type (ItemSpirit, SoulCores); statically, each component's name object
(found by its name string: `SoulCore` `0x14352b558`, `Spirit` `0x14352b098`, `Belt` `0x14352b068`) leads through slot 0
to an instance vtable whose reader (slot 5) is `ret 0`, the chain that gives SkillGem's reader `0x1421f7690` and Mods'
`0x1421f3870` as documented. The same chain gave Armour a `ret 0` too, although Armour reads its u8 (seen live), so the
evidence is weak: the first sceptre, belt or rune on the wire is the test. Waystones' `Map` keeps PoE1's 3 bytes
(unverified on PoE2).

**Properties from the base, local mods and quality** (`Poe2ItemProperties`). The server adds flat local values first,
then scales by the sum of local increases and quality. Physical weapon damage rounds to the nearest integer.
- a weapon: physical (base + local flat) × (100 + local_physical_damage_+% + quality) / 100, the local added fire / cold /
  lightning / chaos, the attack time ÷ (1 + local_attack_speed_+%), the critical chance + local_critical_strike_chance,
  the reach × local_+%_weapon_range. The character sheet and attack skills use the equipped weapon's damage by type
  plus its total range. On build 27491293 the minimum and maximum keys from Stats are cold `0x100/101`, fire
  `0x104/105`, lightning `0x108/109`, chaos `0x10c/10d`, physical `0x110/111` and total `0x290/291`.
  Supports process those damage types individually before the server sums the hit range.
- On the unique sword, socketed jewels contribute global modifiers. The sword's own rolls grant extra fire per Ruby,
  cold per Sapphire and lightning per Emerald. The model treats Diamond's “each Damage Types” as all five types
  including physical. This interpretation still needs a live comparison. With 150% increased physical damage,
  a Ruby and an Emerald at 10% each, `JewelStatsPoe2Tests` expects 160–298 physical plus 16–30 fire and 16–30 lightning.
  Echo's sword level roll applies to socketed skill gems whose weapon list contains only swords. With +5 equipped,
  level 14 Perforate uses its level 19 attack and mana cost. Its saved level stays 14. The innate Reflection stays 20.
- armour, evasion, energy shield: (base + local flat) × (100 + local increases + quality) / 100 (wave 42's
  `LocalDefences` plus quality and unique mods);
- block: ShieldTypes × (100 + local_block_chance_+%) / 100; Spirit: ItemSpirit × (100 + local_spirit_+%) / 100, quality
  not counted. A worn sceptre's Spirit goes into `base_spirit` (key `0x3edf`), the pool of wave 64, and an equipment
  change that moves the pool sends the Spirit stats again;
- requirements: base × (100 + local_attribute_requirements_+%) / 100 + the flat `local_*_requirement_+`, none with
  `local_no_attribute_requirements`; `MeetsRequirements` (attributes and level; the server does not refuse yet: the
  client checks them itself against the `_for_requirements` stats);
- flasks: charges × local_max_charges_+%, cost × local_charges_used_+%, recovery × (100 + local_flask_amount_to_recover_+%
  + quality); charms: duration × (100 + local_charm_duration_+% + quality). Not used by the flask code yet;
- a socketed rune's stats for its host (`SocketedStats`: the category naming the host's class first, then Martial Weapon
  / Armour / All).
The sheet's worn mods now count only the active weapon set's (before: both sets) and take a unique's mods.

**Uniques** (`uniques.py`, `data/poe2/uniques.json`; `Poe2Uniques`). The client has their names (Words wordlist 6) and
art (UniqueStashLayout → ItemVisualIdentity) but no base and no mods. poe2db.tw has a page per unique (the list
`/us/Unique_item`: 432 names) whose mod cards give each line's Family, Domain, GenerationType and stat ids with their
ranges; the generator matches each to the Mods row with the same generation type, domain, stats (in any order: poe2db
lists a maximum before its minimum) and ranges, the family breaking ties. 2151 lines match, 8 do not (hidden jewel and
map lines, "Blood Magic" on Mask of the Sanguimancer, Prism of Belief's skill levels: no such Mods row in this client).
Every one of the 432 has a base; 6 have no name word (Splinter of Lorrata, Reverie, Safrin's Resolve, Eshtera's Path,
Zaida's Longevity, Byrnabas: not in this client's Words); 21 are legacy (no UniqueStashLayout row). A line the popup
shows among the implicits is the unique's own implicit (50, such as Carnage Heart's Strength): it replaces the base's
implicit; the base's own Implicit_Mods lines are left to the type's roll. Each entry has the level and attributes poe2db
shows, the release and the stash type. Drop restrictions (boss-only, area-only) are on neither poe2db's pages nor in
the data: open.
- *The item* (`Poe2Uniques.Create`): the base, rarity 3, the name as one Words HASH32 (the magic properties' bit 8, as
  PoE1's uniques, `Agents/docs/protocol/13-items.md` §2e), the art as the Base component's visual identity, each mod
  rolled in its range, the unique's level requirement; unidentified for a drop (no name, no explicit list: the client
  shows the base's name). The Wicked Quill: flags `0x012B` (unique, identified, explicit list, name words), `00`, `01`
  and its word, then its three mods.
- *Saved*: as any item (rarity, name word, mods); `Restored` takes a rarity 3 item to `Poe2Uniques.Restore`, which gives
  the art back and keeps only the unique's own mods with a value per stat.
- *For the drops*: `Droppable(itemLevel, types)` (not legacy, a name word, a base the server can send, its DropLevel
  reached) and `Create(unique, types, random, itemLevel, identified: false)`; the weights are the drop code's. A Chance
  Orb: `ForBase(baseId)` and `Create`.
- *Test aid*: `Game_POE2_UNIQUE="The Wicked Quill|Bramblejack"` puts those uniques in the main inventory at each entry
  without one.

To check live (`Game_POE2_TRACE=1`):
1. `Game_POE2_UNIQUE="The Wicked Quill"`: the wand in the inventory in the unique colour, with its name, its art and its
   lines (Chaos Bolt from the base). A stop or "Buffer Underflow" on it points at the name (bit 8).
2. A sceptre (`Game_POE2_UNIQUE="The Dark Defiler"`, a Rattling Sceptre), a belt and a rune: no stop on their creation
   (the data-less Spirit, Belt and SoulCore). If one stops, that component reads data after all.
3. Equip the sceptre: the Spirit in the character panel goes up by 100; take it off: down again.
4. A magic weapon with "Adds 2 to 4 Physical Damage" or "10% increased Attack Speed": the character panel's damage and
   attacks per second follow the tooltip; an armour piece with quality: the panel's armour as the tooltip's.
5. Relog with the unique: it comes back unique with the same rolls.

Open areas include drop weights and boss-only uniques, server-side equipment requirement checks, flask use of
`Poe2ItemProperties.Flask`, unique mechanics beyond their stats and the passive tree's jewel sockets.
Wave 72 covers Artificer's Orbs and socketed item data.

## Wave 71 — where items come from: boss quest items, socketables, the unique pool, the vendors, the disenchant (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live. Code: `Poe2Drops.cs`, `Poe2Shops.cs`,
`InstanceSessionPoe2.Loot.cs` / `.Shops.cs` / `.Sale.cs` / `.Npcs.cs`; tests in `DropsPoe2Tests.cs`, `LootPoe2Tests.cs`,
`VendorsPoe2Tests.cs` (new), `ShopPoe2Tests.cs`, `SalePoe2Tests.cs`, all on fixed seeds. No new data file: everything read
here is already in `item-types.json`, `quests.json` and `mods.json`, or is a constant with its table named below.

**What the client data says** (dat.py on build 26744644; confidence high unless marked):

| Fact | Table |
|---|---|
| The Act 1 shops are NPCShop rows 12 `G1_Weapons`, 13 `G1_Magic`, 14 `G1_Gamble` (G2_* 15–17 and so on); the rows hold no item lists. Renly has BuyItems, Una BuyItems and SellItems ("Disenchant Items"), Finn BuyItems and CurrencyExchange. | NPCShop, NPCTalk (server-objects.json) |
| The buy price is the item's own value: the Scroll of Wisdom's GoldBaseTypePrices cost is 25 and Una sells one for 25 (public guides); GameConstants has only the sale's SellPriceMultiplier (0.11), no buy multiplier. | GoldBaseTypePrices, GameConstants |
| The gamble bases are the 51 HiddenItem rows `…Gamble` ("Random Ring" 1000, "Random Amulet" 1500, body armour 350, gloves / boots 250 …), DropLevel 1 (the Str/Dex hybrids 4–6). | BaseItemTypes, GoldBaseTypePrices |
| Disenchanting: rarity 1 → Transmutation Shard, 2 → Regal Shard, 3 → Chance Shard, BaseValue 1. | ItemDisenchantValues |
| Runes: the Lesser elemental / Iron / Robust / Adept / Resolve / Tempered / Ward / Charging runes 5, Lesser Body / Mind 11, Lesser Stone / Vision 16, Lesser Rebirth / Inspiration 21, the normal tier 31–45, Greater 52–62, Perfect 65. The named, Ancient, "Rune of X", Warding, Olroth's Legacy, Warping and Aldur runes sit outside that ladder (league and boss content). Soul cores ("Soul Core of X") 35, the named ones 65. Jewels 20. Waystone Tier 1 58. ThreeToOneRecipes: 3 lesser → 1 normal → 1 greater per line (a bench recipe, not a drop). | BaseItemTypes, ThreeToOneRecipes |
| The Act 1 bosses' MonsterVarieties Ids (Beira `Hags/UrchinHagBoss`, Candlemass `Gargoyle/GargoyleBoss/ManorGargoyleBoss`, the Crowbell `CrowBell/CrowBellBoss_`, the King in the Mists `VoodooKing/VoodooKingBoss2`/`3`, Asinia `WifeMonster/WifeMonster`, Draven `HusbandMonster/HusbandMonster`, Lachlann `BitterGuy/BitterGuyBoss` …) and their quest items (QuestItems: CroneDrop, ManorGargoyleDrop, CrowbellSkillBook, SpiritDraught1, GraveyardKey1 / 2, RingOfTheCount). Which boss drops which item is not in the data: names and public knowledge (I3-drops.md; medium-high for the King's skull, high for the rest). | MonsterVarieties, QuestItems |
| The boss .ot files delay their drops (`set_monster_delay_item_drops_millis`: the Crowbell 1200, Candlemass 2600, the Bloated Miller 3300 ms). Not done. | monster .ot |

**Drops** (`Poe2Drops`):
- **Boss quest items.** `BossQuestItems` maps a boss variety to its quest item; `DropLoot` adds it to the kill's drops
  unless the character has had it (`HadQuestItem`: its held or used flag, or one in the main inventory or on the ground).
  Picking up a quest item now sets its held flag (QuestItems' TriggeredQuestFlag), as a reward given does (wave 50).
  None of these bosses is spawned by the server yet.
- **Runes, soul cores, jewels, waystones.** New kinds (weights 15 / 4 / 6 / 12 per mille, ours, low) picked from whatever
  the item types hold by Id (`Socketables`: the rune ladder, the 15 generic soul cores, Ruby / Emerald / Sapphire, the
  waystone tiers), gated by DropLevel and by `Item.CanSerialize`: the SoulCore component's data is not known, so runes
  and soul cores only drop once their bases are in `item-types.json` and the component can be written. A jewel drops
  magic or rare. A kind with nothing at the level takes no share and draws nothing, so wave 67's rolls are unchanged
  until then (tested).
- **Uniques.** `Poe2DropTables.Uniques` (`Poe2UniquePool`: entries of name, base, weight, DropLevel and an optional
  `OnlyFrom` source, plus the builder) and `InstanceSessionPoe2.Uniques`. A gear drop is a unique at `UniqueChance`
  0.25 % × (1 + rarity / 100) (ours, low: no public weight exists; one in 400 gear items, one in 25 from a unique boss),
  by weight among the entries the item level reaches; a restricted entry only from its source (`Poe2DropContext.SourceId`,
  the monster's variety, or `AreaId`, the area it was killed in). Without a pool nothing is drawn. The unique tables
  (wave 70) fill the pool. The client does not say where a unique drops: an entry of `data/poe2/uniques.json` without a
  `source` is global, and a confirmed one is entered by hand as `"source":{"monster":"<MonsterVarieties Id>"}` or
  `{"area":"<WorldAreas Id>"}` (`uniques.py` keeps it when it writes the file again).

**Vendors** (`Poe2Shops.Stock`, per vendor by the NPC type's last segment, `VendorOf`):
- Renly: two tabs, Weapons (One / Two Hand Mace, Warstaff, Spear, Bow, Crossbow, Quiver; 12 lines) and Armour (body,
  helmet, gloves, boots, shield, buckler, belt; 16 lines), the wiki's "martial weapons and armours".
- Una: Supplies (Scrolls of Wisdom, the two highest life and mana flask tiers the level reaches; restocked) and
  Equipment (wands, staves, sceptres, foci, rings, amulets; 12 lines): "magic items merchant" (classes medium confidence).
- Finn: every gamble base of a released class with a base to become; bought once. **The tabs** are the client's own
  strings, ClientStrings rows 8994 `GambleTabNameWeapons` "Weapons", 8995 Armour, 8996 Off-Hands, 8997 Jewellery, 8998
  Augments (`Poe2Shops.GambleTabs`, in that order, an empty tab left out). The client never names those rows in code
  (no immediate `0x2322`–`0x2327` near the buy window); they reach the window only as the `0xaf` tab element's u32
  ClientStrings **row** (reader `0x1426faa40`, row lookup `0x142567f30`: index × 0x34), whose text the setup shows when
  the tab's name is empty, so the server sends the row and an empty name. Which base goes in which tab is in no table
  of this build: GamblePrices (schema: BaseItemType, BaseCost, BaseCostPerlevel, CostExponentPerLevel, NewTab, TabName
  → ClientStrings, InShop / NotInShop → NPCShop, QuestFlag) is not in the bundles, and every gamble base is ItemClass
  HiddenItem. The tabs follow the bases' own folders, which NPCShopGamblerVisualIdentity (rows 0–51, the 52 gamble
  bases) lists in tab order: `Items/Weapons/` Weapons; `Armours/BodyArmours|Helmets|Gloves|Boots` Armour;
  `Armours/Shields` (the buckler too), `Armours/Focii`, `Quivers` Off-Hands; `Amulets`, `Rings`, `Belts` Jewellery;
  `Runes` Augments (no rune gamble line is sold yet: runes are not gear bases). A bought gamble base becomes a random
  base of its stem (`FourBodyStrGamble` → `FourBodyStr1`, `2` …; not the hybrids), at the character's level, 70 %
  magic, 27 % rare, 3 % unique from the pool (else rare). **The odds are not derived** (kept, `Poe2Shops.GambleMagic`):
  NPCShop's gamble rows (14 … 35) hold empty arrays and the mode 3; NPCVendorDialogue's Finn / Alva / Risu / Hilda /
  Cruelty `Gamble{Normal,Magic,Rare,Unique}` rows (Finn 16–19) are voice lines whose conditions
  (NPCVendorDialogueConditions 9–12) carry a rarity and no weight; GamblePrices is absent; ItemClasses has no gamble
  column. The normal outcome those lines show is one our odds never give.
  **Limited stock** (not built): with the window in mode 3 outside act 10 (and the area's WorldAreas +0x12a clear), the
  setup (`0x1406168d0` → `0x140619bf0` → `0x140619ce0`) shows ClientStrings 8199 `NpcBuyWindowRemainingNumberOfGamblesLabel`
  "{0}/{1}" with {0} = the stash manager's byte list +0x3a38 at index act − 1 and {1} = 100 (a constant), and the popup
  8200 "This vendor has limited stock. More stock is accrued by killing Unique Monsters, up to the given limit." The
  list comes from S→C **`0x2dd`** (stash manager case `0x142100a22`, reader `0x142178350`: u8 route, compact uint n,
  n bytes). Not sent, so the label reads 0/100 while the server does not limit gambles. How much stock a unique kill
  adds is the server's (the `.ot` script call `AddGamblerStock` exists in the client's function names; no client `.ot`
  calls it), so the limit is not built.
  **A gamble line has no stats, by the data** (seen live 2026-12-01: names, art and prices, no mods, requirements or
  properties, while Una's and Renly's lines show theirs). Each gamble base is a BaseItemTypes row of ItemClasses 62
  `HiddenItem` with InheritsFrom `Metadata/Items/Item` and no `.it` file of its own; `Item.it` declares only `Base`
  (client `RenderItem`), so the item has no Mods component (no item level, requirement, rarity or mods) and no
  Armour / Weapon values, and its art is its class's first base (`FourOneHandSwordGamble` uses `FourOneHandSword1`'s
  ItemVisualIdentity). The blob is the type, the flags and Base with its price, which is all the type can carry
  (`VendorsPoe2Tests.A_gamble_line_is_its_base_alone_with_the_price`). The client's "A random {0}" texts
  (ClientStrings HiddenItemOfRarity / OfClass / OfBaseType, ids 0x167f–0x1681, built by `0x14269da60` from the tooltip
  `0x1425e4ed0`) come from an item's Imprint component (`0x141d0a740`: kind +0x58 — 2 ItemClassCategories,
  3 BaseItemTypes, 4 rarity — and index +0x5c), which the gamble bases do not have, so their tooltip is name and price
  only. Renly's and Una's rolled lines are whole items (Mods, Armour / Weapon), made as ground loot is.
- Rolled lines: different bases of the classes the character's level reaches, item level = the character's level,
  40 % magic (ours, low; campaign vendors sell normal and magic), identified, priced at `ItemValue`, sold once (the line
  leaves the tab, S→C `0xde` with the id removed). At a level up a third of the lines reroll (`Refresh`, ours: "vendors
  refresh a portion of their stock whenever you level up"); see "Vendor stock refresh" below for what is derived.
- The `0xaf` window names the NPCShop row (12 / 13 / 14).
- **Vendor stock refresh** (checked against the client and data, 2026-12-01). What is known:
  - The stock is the server's alone. The client receives it as the window's inventories (S→C `0xdf` + `0xde` per tab,
    manager 1, then `0xaf`) at each opening and keeps nothing between openings, so every opening shows the stock as the
    server has it then; there is no "stock changed" message to send.
  - The client has no refresh rule: the image has no "Restock", "VendorRefresh", "ShopRefresh", "RefreshStock",
    "NewStock" or "VendorStock" (ASCII or UTF-16), ClientStrings has no vendor restock text, and the two shop tables
    have no level or refresh column. NPCShop (181-byte rows) is all zero for G1–G6 Weapons / Magic; its i32 at +0x74 is 3 for every gamble shop, 2 for the Expedition dealers, 4 for
    ExpeditionSaga, 5 for Cadiro, 0 otherwise, which matches the buy window's modes (`0x140619600`: 0 Buy or Sell, 2
    Deal, 3 Gamble, 4 Exchange). NPCShops (Id, i32, Shop) has a dense index in its i32: G1_weapons 0, G1_Magic 1,
    G2_Weapons 2, G2_Magic 3 … Endgame_Magic 13, OutskirtsVendor 14 … KaimanaJewellery 30 (20 and 21 unused), and -1 for
    every gamble shop, Cadiro, Einhar, Kirac, the Expedition dealers, A5GladiatorVendor, P3UniqueVendor,
    ChayulaFarmerHub and the rune gamble. That fits a per-character stock slot for the shops that sell rolled items (the
    gamble shops sell the fixed list of gamble bases), but its use is not in the client.
  - So which vendors refresh, how much and when cannot be derived. The level-up trigger and "a portion" are the public
    description; `RefreshPercent` (34) is ours.
  What the server does: the stock belongs to the character for the Gateway's lifetime (`Poe2VendorStocks`, keyed by
  NPCShop row; `Program.Poe2.cs` keeps one per character), not to an area visit: each area is a new session, and the
  session's stock was rolled anew at every return to town, so the level-up refresh never showed. A stock last seen at an
  earlier level gets one `Refresh` per level gained, each at that level (`Poe2Shops.RefreshTo`), when the vendor is next
  opened, and the whole refreshed stock goes out in that opening's `0xdf` / `0xde` / `0xaf`. A line bought stays gone on
  later visits. Not saved with the character: a Gateway restart rolls the stocks anew (saving needs an Auth field).
- Belts and sceptres are left out while their Belt / Spirit components cannot be written (`Item.CanSerialize`).

**The disenchant.** Una's SellItems opens the same sale (`0xd9`, which the client shows as its Disenchant panel); only
magic, rare and unique items go in, the vendor's side shows the shards (a rare with six explicit mods gives two, 0.1
patch note), and Accept puts them in the main inventory (refused without room) and ends the dialogue. No gold.

**Not done.** The boss drop delay; uniques until the unique tables are merged; the gambler's limited stock (S→C
`0x2dd`, the accrual per unique kill not derivable) and the gamble's rarity odds (not in the data); the stock saved per character; Finn's currency exchange; salvaging (the Salvage Bench); QuestReward offers of
several items; omens and other league currency as drops; the official kind shares, currency weights and gold (server
data; wave 67's numbers stand).

**To check live** (`Game_POE2_TRACE=1`, a character in the camp):
1. Renly → "Buy or Sell Items": two tabs of weapons and armour, some blue; the tooltip's price matches the window's.
   Buy one: it leaves the tab and the gold drops by its price. Level up, open again: about a third changed.
2. Una: Scrolls of Wisdom at 25, flasks, then caster weapons and jewellery; `0xaf` row 13. Finn: "Random Ring" and the
   other gamble bases, each with its name, its class's art and its price and no stats (seen live 2026-12-01; see the
   Finn bullet above), in the tabs Weapons, Armour, Off-Hands, Jewellery (the client's own names, from the row in
   `0xaf`; a wrong row would show another string or "1", "2" …); buying one gives a magic or rare item of its class with
   its stats. The "remaining gambles" label reads 0/100 (no `0x2dd` sent).
3. Una → "Disenchant Items": a normal item is refused; a magic item shows one Transmutation Shard on her side; Accept
   gives it and closes the window. Note what the client's Disenchant panel sends if it is not `0xd3` / `0xd7`.
4. With a boss spawned later: its quest item drops once; picking it up shows the quest tracker's change.

## Wave 109 — the vendor economy: Merchant's tab listings and sales, unique prices, the Currency Exchange's protocol (2026-12-04)

Static work on Steam build 26744644 (exe 78,442,840 bytes); nothing here is seen live. Code: `InstanceAsyncTradePoe2.cs`
(messages), `InstanceSessionPoe2.Merchant.cs` (session), `Poe2MerchantLedger.cs`, `Item.Note` (`InstanceItems.cs`),
`SavedItem.Note`, `Poe2Shops.ItemValue` (uniques), `Poe2Uniques.Unique.Gold`, `uniques.py` (`gold`); tests in
`StashTabsPoe2Tests.cs`. Switch: **`Game_POE2_MERCHANT_SALES`** (on; `0` turns the local buyer off, listing stays).

**Listing (the client's price dialog).** RTTI names the dialog `UI::Controls::InGame::AsyncTrade::PriceItemDialog`
(show `0x140c89bf0`, OK/cancel callbacks stored at `+0x2e0` / `+0x320`) with three entry points, each a lambda:
- `ShowForItemInInventoryThenMoveToStash` (`0x140c8e8b0`, lambda `0x140ca4df0` → `0x140c8eb00`) sends **C→S `0x1bc`**
  (vtable `0x1434fc928`, writer `0x141f521e0`): u8 route, u8 (the source inventory's `+0x144` is 0x61), u32 BE item, wide
  string note, u32 BE the Merchant's tab inventory, u8 x, u8 y. The source inventory is not sent; the server takes the
  main inventory's item (the ids count per inventory, as `0x101`).
- `ShowForExistingItemInStashTabInventory` (`0x140c8e800`, lambda `0x140ca4e60`) and `ShowForItemOnCursorAndPlace`
  (`0x140c8e630`, lambda `0x140ca4fb0`, which then sends the place message `0x14211eac0`) send **C→S `0x1bb`** (vtable
  `0x1434fc608`, writer `0x141f51ef0`): u8 route, u32 BE inventory, u32 BE item | (has note) << 31, wide string note
  (always written; the catalogue's `2 1 4 4` missed the tail jump to `0x141d08330`).
- The note: `0x140c8e390` trims the amount box (`+0x368`), refuses empty or "0", and `0x14176b9a0` writes
  `"~b/o" + " " + amount + " " + code` (string pointer `0x142f7a770` → `0x1430ab270` "~b/o"; `0x1430ab260` is "~price"),
  the code from **ItemNoteCode.dat** (`0x1408954e0`; 24 rows, CurrencyItem → CurrencyItems → BaseItemType: exalted,
  divine, chaos, the greater / perfect tiers, alch, annul, regal, transmute, aug, chance, vaal, artificers,
  fracturing-orb, mirror, wisdom; `InstanceAsyncTradePoe2.NoteCodes`).
- The item carries it in its **Base component, flag bit 4** (reader `0x1425b17b0` at `0x1425b1bf2`: `0x1421d08f0`, u32
  little-endian character count + UTF-16LE into Base `+0x60`, the field the dialog reads back), before bit 7's price
  list. The server answers `0x1bb` / `0x1bc` with the item again (`0xde`: a new id with the note), saves it with the stash
  (`SavedItem.Note`), and drops the note of an item taken out of a Merchant's tab (pick-up, Ctrl + click).
- The ClientStrings the panel uses are in **ClientStrings2** (rows 240–271: AsyncTradeStashTabName "Shop",
  AsyncTradeStashPanelSellerCurrencyStashName "Earnings", the Sales History texts), not ClientStrings.

**Selling.** No other player buys here. The client's half of a sale is **S→C `0x2e1`** (factory case `0x142181721`, reader
`0x14217c3f0`; stash manager `0x1420fd9b0` case `0x142101198`): u8 route, compact uint n, n records (`0x142187a40`:
u64 raw, not used by the notification and not decoded; u32 BE price currency HASH32; u32 BE amount, clamped to the
currency's stack size for display; u8 in this league; the sold item, u16 BE length + item data `0x1421fd340`), u8 new.
New = 1 runs the listeners at stash manager `+0x9b0` (game UI `0x140fefeb0`, registered in `0x140fe08e0`: the sound and,
per record, `0x140c86630`'s "Your {} has sold for {}." / "...in another league" from ClientStrings2 240–243, item name
`0x140c85e60`, price "{amount}x <<itemvisual:...>> {name}" `0x140c860d0`) and appends to the Sales History when it is
loaded (`+0x3eb1`, `0x14210b010`, listeners `+0x930`); new = 0 replaces the history (`0x142108c80`). The server's local
buyer (ours: the client has no buyer) buys every listed item whose note parses at its price, when the character next
enters an area (first tick) or at **`/merchant sell`**; the currency goes into the main inventory in stacks (a sale
whose currency does not fit waits), the sale goes to the character's ledger (last 100, kept for the Gateway's
lifetime) and out as `0x2e1` new. `/merchant` sends the history (`0x2e1` new = 0) before the panel.
- **Open:** the Earnings tab. The client adds it itself (`0x1420fb8c0`: record type 0xcb, inventory 0xffffffff, `+0x3e` |= 3,
  only when the trade list has a tab); its page `0x140ca8b80` listens to the main inventory set (`0x140c9ee40`: kinds
  0 and 2 → game `+0x1b8`) through `OnInventoryAdded` `0x140caa640` (vtable `0x14311e6c0`). Which inventory it accepts is
  not decoded (no Inventories row names it; "AsyncTradeStashInv" is a string without code references), so earnings
  are not put there. The C→S of the Sales History button (`0x140b19110`), if any, is not found. The buyer's side
  (secure, purchase: S→C `0x1bd`–`0x1c0`, `0x2e2`, `0x2e3`, the buy window's async-trade title, GameConstants
  AsyncTradeGoldCostMultiplier / AsyncTradeWeaponGoldCostMultiplier read by `0x14265e150`, which this build's
  GameConstants does not have) is not needed locally and not decoded.

**Prices audited** (`0x1426fb140`, `0x1426fb8e0`, re-read in full):
- **Uniques were wrong.** For rarity 3 (identified or not) the value is the base + **UniqueGoldPrices** Price of the item's
  first name word (`0x1424ea630` table, `0x1406ade80` lookup by the Words row; "Unique item {} has no entry in
  UniqueGoldPrices" / "Unique item without a name!" → the base alone), then quality. The server took the base alone.
  UniqueGoldPrices has 582 rows (Name → Words, Price; 120 are 0; Kaom's Heart 43522, Bramblejack 9091). `uniques.py`
  now writes `gold` per unique; `Poe2Shops.ItemValue` adds it.
- Everything else matches: the mod list summed is the Mods component's explicit list (component `+0xb8` = magic
  properties `+0x18` + `0xa0`), mod value `Value + base × BasePercent / 100` (`0x1426fb7d7`), the multipliers GameConstants
  rows 60–63 and SellPriceMultiplier 58 (0.11). The sale price (`0x1426fb8e0`) is 0 for BaseItemTypes column 25, an item
  class flag (`+0x102`), `0x1425b3810`, a quest item without `+0x78` and the item's `+0x29` / `+0x2a` bytes; ItemClasses
  rows 66 / 71 (`0x1421fd900` returns row + 1: 0x43, 0x48; HeistContract, HeistBlueprint) sell for 1 each. The quality
  adds a stat (`0x1fb8`) of the item's stats component to the Quality component's value; the server has none.
- Buy prices stay the item's value (no buy multiplier in GameConstants, wave 71); the client only shows the server's
  Base price list.

**Vendor refresh and the gamble** are unchanged (wave 71): the client has no refresh rule and the gamble's odds and
`0x2dd` stock accrual are not in the data.

**The Currency Exchange (decoded, not built).** Wire ids on this build (code ids, `Poe2WireIds`, are 3 lower). Opening:
S→C `0x98` kind `0x44` (dispatcher `0x142120660` case `0x1421219a3`, listeners `+0x700`); the window (`0x140d173b0`)
then sends C→S `0x33b` until S→C `0x33c` arrives, and Place Order says "closed" (row 7752) until then.

| Dir | Id | Layout after route | Where | Meaning |
|---|---|---|---|---|
| C→S | `0x33b` | — | `0x140d173b0`, `0x1406574e0` / writer `0x141f4c130` | the orders, please |
| C→S | `0x343` | u32 lower hash, u32 higher hash | `0x140d17560`, `0x14030ef90` / `0x141f473a0` | market query for a pair |
| C→S | `0x344` | u32 hash | `0x140d17560` / `0x14086ffd0` | the items tradable against one item |
| C→S | `0x349` | u32 want hash | `0x140d17560` | the gold fee of the I Want item |
| C→S | `0x33d` | u32 want hash, u32 have hash, u32 want amount, u32 have amount | `0x140d19310` → `0x14211c800` / `0x141f551c0` | place |
| C→S | `0x33e` | u32 order | `0x140d19da0`, `0x140d1a010` | close (forfeits the gold) |
| C→S | `0x340` | u32 order, u8 side (1 bought, 0 unspent), u8 single, u8 noCtrl, u8 x, u8 y | `0x140d1a0a0` → `0x14211c870` / `0x141f553f0` | collect |
| S→C | `0x33c` | compact n, n × order, u8 slots | reader `0x142178580`, stash case `0x142101259` → `+0x6b0` → `0x140d15d00` | the orders; opens the exchange |
| S→C | `0x346` | order, u8 | `0x142179080` → `+0x730` → `0x140d16190` | one order inserted / replaced / removed |
| S→C | `0x347` | u32 lo, u32 hi, 2 × (compact n, n × {u16 a, u16 b, 8 raw stock}) | `0x142178c50` → `+0x7b0` → `0x140d16bf0` | the market (available, competing) |
| S→C | `0x345` | u32 hash, compact n, n × u32 raw HASH32 | `0x142178eb0`, local player case `0x14211a380` | the item list |
| S→C | `0x34a` | u32 hash, u32 fee, u8 flag | `0x141f4f790`, case `0x14211a398` | the fee: cost = amount × fee (flag 0) or ceil(amount ÷ fee) |
| S→C | `0x34c` | u16 BackendErrors row + 1 | `0x141f47ee0` → `0x140d16e30` | an error (0x261 MarketDisabled: "closed") |
| S→C | `0x34b` | — | stash case `0x142101346` → `+0x830` → `0x140fefd50` | "One of your Currency Exchange orders has been completed" |
| S→C | `0x348` | u8 | stash case `0x14210153d` | slot count only |

An order (reader `0x1421dc120`): 8 raw bytes, u32 id, wide string league, 4 raw bytes, u8 in this league, u32 want
hash, u32 have hash, u32 have offered, u32 have left, u32 want received, u32 (`+0x40`, open), 2 × u16 (open), 2 × u16 the
competing ratio, u8 status (0 Listed, 1/2 Completed, 3 Cancelled, 4 none). The client checks the amounts (1–999,999,
each side of the reduced ratio ≤ 65,000) and warns above market by more than a tenth. The PC window never reads
CurrencyExchange.dat's GoldPurchaseFee: the fee is whatever `0x34a` says (that the official server sends GoldPurchaseFee
with flag 0 is an inference). **Not built:** there is no data for the market's liquidity (no table holds stocks or
ratios; the official market is other players' orders), the order slot count is the server's, and two raw fields of the
order are not decoded. A local exchange would have to invent its counterparty; left open. `Game_POE2_OPEN_SCREENS=1`
still opens the empty window (Finn's CurrencyExchange option).

**To check live** (`Game_POE2_TRACE=1`, a Merchant's tab bought, `/merchant`):
1. Ctrl + click (or drag) an inventory item onto a Merchant's tab: the "Set Item Price" dialog; List Item sends `01BC ...`
   (or `01BB` + a place for a drag); the item shows in the tab with its price. A "Buffer Underflow" on the `0xde` points at
   the note (Base flag bit 4).
2. Right-click a listed item: the dialog shows its price; changing it sends `01BB`.
3. `/merchant sell`: the item leaves, the currency arrives, the notification "Your ... has sold for ..." shows and the
   Sales History lists it. Log the C→S the Sales History and the Earnings tab send.

## Wave 72 — crafting: every orb, the quality currencies, sockets, essences, runes and omens (2026-11-29)

Static work on Steam build 26744644; nothing here has been tried live yet. Code: `Poe2Crafting.cs` (every rule),
`Poe2CraftingData.cs` (`data/poe2/crafting.json`), `scripts/re/poe2/crafting.py`, `Poe2Currency.Apply` (the other
currencies go to `Poe2Crafting`), `InstanceSessionPoe2.Currency.cs` (`UseItemOn`, the omens, `SavedCraft`),
`InstanceSessionPoe2.QuestItems.cs` (`0x70` on an omen), `Models.cs` (`SavedCraft`); tests in `CraftingPoe2Tests.cs`.

- **The data.** CurrencyItems' `Action` names each rule (`reroll`, `add_mod_to_rare`, `corrupt_item` ...) and
  `CurrencyUseType` how it is used: 2 "right click this item then left click an item" (C→S `0x8f`, wave 39), 1 a
  right-click use (the omens, `toggle_item`: C→S `0x70`, wave 50), 3 neither (shards, runes, soul cores).
  TieredCurrency gives the Greater / Perfect orbs' minimum modifier level: Transmutation and Augmentation 44 / 70,
  Regal, Exalted and Chaos 35 / 50. Essences (95) with EssenceMods (178) and EssenceTargetItemCategories (50 class
  lists); SoulCores (313: 221 runes, 52 soul cores, 35 idols, ...) with SoulCoreStats (526) by SoulCoreStatCategories.
  `crafting.py` writes the three into `data/poe2/crafting.json` (rerun it like `mods.py`). The `.it` files give the
  augment socket limit (`Sockets socket_info`: AbstractBodyArmour and the two-handed bases list 2, the rest 1) and the
  quality limit (`Quality max_quality = 20`). The corruption implicits are Mods Domain 1 GenerationType 5 (108 rows).
- **The rules** (the CurrencyItems texts, quoted in `Poe2Crafting`): Regal "Upgrades a Magic item to a Rare item,
  adding 1 modifier"; Exalted "Augments a Rare item with a new random modifier"; Chaos (PoE2's) "Removes a random
  modifier and augments a Rare item with a new random modifier"; Alchemy "a Normal or Magic item to a Rare item with 4
  random modifiers"; Alteration, Scouring (both exist on this build), Annulment "Removes a random modifier", Divine
  (the explicit values), Blessed (the implicit values), Sacred (the armour's base roll), Fracturing "a rare item with
  at least 4 modifiers", Mirror "a Mirrored copy" of a non-unique item (the copy goes to the main inventory; nothing
  changes a mirrored item), Orb of Chance (unique or destroyed; the unique comes from `UniqueRoller`, refused without
  it; never destroys a worn item here), Artificer's Orb (an empty augment socket up to the limit), Jeweller's Orbs (a
  skill gem's 3 / 4 / 5 sockets), Whetstone / Scrap / Etcher / Bauble / Prism (+5 / +2 / +1 quality by rarity, up to
  20: **unconfirmed**, PoE1's numbers). No fractured mod is removed or rerolled. Every rule refuses corrupted items
  except where the data says otherwise; a refusal spends nothing (no answer, as wave 39).
- **Vaal Orb** (equipment): always corrupted, then as likely (ours, **unconfirmed** odds) one of nothing, a corruption
  implicit (a GenerationType 5 row, sent in the magic properties' enchant list, bit 6), one more augment socket past
  the limit, or the explicit values rerolled. Corrupted is the Base component's u8 `+0xc7` bit 0, PoE1's; unchecked on
  this build.
- **Essences.** Lesser / normal / Greater: magic → rare, the magic mods kept, the class's guaranteed mod added (item
  level ignored). Perfect, Corrupted and the alloys: a rare item loses a random mod that makes room for it, then gets
  it. The mod must be in `mods.json`: the 44 essence-only rows need wave 69's table. Special rows (a notable passive,
  the Mark of the Abyssal Lord) are refused.
- **Runes, soul cores, idols** go into the first empty augment socket of an item their SoulCoreStats rows name (a class
  list, or "All" / "Martial Weapon" / "Armour" by the item's components), as the socket's nested item (the Sockets
  component, wave 46); the client computes their stats. The C→S message is taken to be `0x8f` (the rune held or in the
  inventory, then the item). The 1.0 item types include SoulCore effects. If `crafting.json` lacks a core, the
  server checks those effects and the jewellery flag on the item type. Unique items require an explicit compatibility
  flag in the crafting table.
- **Bejewelled bases** have inherent jewel sockets. Neither Artificer's nor Vaal Orbs can add augment sockets.
  The socket panel uses the same requests as support gems. On 1.0, put uses code `0x39` (wire `0x3e`, 18 bytes)
  and take uses code `0x38` (wire `0x3d`, 19 bytes). Legacy builds use `0x38` for put and `0x39` for take.
  In either socket request, the third byte from the end selects the item's own sockets (`0xff`) or a granted
  skill's support sockets (`0` for Echo's Reflection). Grid pickup and place keep codes `0x2a` and `0x2c`. See the
  [1.0 server tests](Agents/docs/poe2-1.0.md#reproduce-the-offline-tests).
- **Omens.** A right-click (`0x70`) on an omen in the main inventory makes it active (again: inactive); the next
  currency whose rule it changes uses it and one leaves its stack (`0xde`). Supported: Whittling, Sinistral / Dextral
  Erasure (Chaos), Alchemy, Coronation (Regal), Exaltation (Exalted), Annulment, Crystallisation (Perfect essences),
  Greater Exaltation / Annulment, Homogenising Coronation / Exaltation (ours: the same ModType), Corruption (Vaal),
  the Blessed (Divine), Chance. Omens are not in `item-types.json` either: their `Toggleable` component's data and the
  active state's message are not known.
- **Saved.** `SavedItem.Craft` (`SavedCraft`) keeps quality, corruption, fractured count, mirrored state, enchants,
  socket hashes (zero for empty) and the defence roll. The optional `Jewels` map keeps full items by socket index,
  so taking out a rolled jewel after a reload returns its mods. Saves with only the hash array remain readable.

To check live (`Game_POE2_TRACE=1`; put the orbs in the inventory with the stash or a vendor):
1. A Regal, an Exalted and a Chaos Orb on a magic / rare wand: two `0xde`, the tooltip's new mods and rare name.
2. Armourer's Scrap on a normal armour: `0xde` with the Quality byte 5 and the tooltip's "Quality: +5%" (if the game
   shows 10 %, change `NormalQuality`).
3. Artificer's Orb on a body armour: an empty socket drawn. A "Buffer Underflow" or a wrong socket points at
   `AugmentSocketColour` (white, 4).
4. A Vaal Orb: "Corrupted" in the tooltip (else the Base flag differs on this build); a corruption implicit's line.
5. A Fracturing Orb on a rare with 4 mods: the fractured line.
6. A Mirror: the copy in the inventory, "Mirrored".
7. Relog: quality, corruption, sockets and the fractured mod are still there.

Not done: catalysts (the quality type is the magic properties'
bit 9, not written), the salvage bench, shards turning into orbs at a full stack (CurrencyItems FullStack_BaseItemType),
Vaal Orbs on gems, the rune / soul core / omen item data, Chance's unique table (`UniqueRoller`), the Abyss /
desecration omens and currencies, the Incursion and other league currencies.

### Hinekora's Lock (ITEM-08)

Static, on Steam build 27491293 (1.0) and its tables; nothing here was seen live. Ids are 1.0's wire ids, the code's in
brackets. **`Game_POE2_HINEKORAS_LOCK=1` lets the lock be used; without it the lock is refused and not spent, as
before.**

**The item.** CurrencyItems action `hinekoras_lock`, used like an orb (`0x9a` (`0x8f`)). By its own text it lets an item
foresee what the next currency does to it, and any change to the item takes that away. The client offers it
(`0x142155950`) unless:

| The target | ClientStrings |
|---|---|
| has no Mods component | ItemErrorTargetNoMods |
| is not identified | ItemErrorTargetNotIdentified |
| is mirrored | ItemErrorItemMirrored |
| is locked already | ItemErrorAlreadyHasHinekorasLock |
| is of the class UniqueFragment | ItemErrorWrongBaseType |

A corrupted item is not refused. To the client a locked item is one bit, the top one of the Mods component's flag byte
(`0x1429070d0`, kept at `+0x24c`): no seed and no result comes with it. The lowest bit of that byte is the mirrored
flag. We sent it as the second one, which was a guess and is corrected.

**The preview** (`0x1404d7970`, `0x1404c55c0`). With a currency on the cursor, the client asks half a second after the
cursor comes to a locked item, once each time:

| 1.0 wire (code) | Fields after the route byte | |
|---|---|---|
| C→S `0x2ef` (`0x2ce`) | u16 number, u32 inventory, u32 item, u32 target inventory, u32 target item | the fields of `0x9a` (`0x8f`) with a number |
| C→S `0x2f0` (`0x2cf`) | u16 number, 3 × (u32 inventory, u32 item) | a currency that takes a second item first |
| C→S `0x2f1` (`0x2d0`) | u16 number, u32 HASH32 of the currency's type, u32 inventory, u16, u16, u32 target inventory, u32 target item, u8 | a currency without an item id; its use seems to be `0x9b` (`0x90`), which has the same fields but the number |
| S→C `0x2f2` (`0x2d1`) | u16 number, **little-endian** u32 code and u64 count, then the items (u16 length and the item) | the answer (`0x1421710e0`) |

Code 0 shows the first item of the answer, and an answer without one is allowed for. Any other code shows the failed
picture (`0x1404c5a10`), without a text. The client uses `0x579` itself when it cannot ask: ItemErrorGenericFailure.

**Leaving** the item, going to another one or closing the panel removes the view (`0x1404efe40`) and sends nothing. An
answer that comes later has another number than the next request and is dropped. **Using** the currency sends the same
`0x9a` as on any item: it does not say that a result was shown. So the server has to come to the same result again by
itself.

**On this server** the lock is a seed on the item (`Item.Foresight`, saved in `SavedCraft`), and `Poe2Crafting.Apply`
draws from it and the currency's Id instead of from its own chance. A preview is the same call with its result only
sent. There is nothing to keep and nothing to cancel, and the item shown is the item made. What happens to the lock:

| | The lock |
|---|---|
| A currency, rune or essence that changes the item | gone |
| A jewel put in or taken out; a support in the weapon's own skill | gone |
| A preview, of the same or another currency; a use that is refused | stays |
| Moving the item, a price note, logging out | stays |
| A Mirror of Kalandra | stays on the original, which does not change; the copy has none |

A preview is answered with the failure code when the item is not locked, when either item is not there, when the use
itself would be refused, and for `0x2f0` and `0x2f1`, whose use the server does not know. An item that would be
destroyed (Orb of Chance) is answered with code 0 and no item. Active omens count as in the use, and only the use takes
them. Tests: `CraftingPoe2TestsForesight`.

**Ours, not the game's:** the seed; that a currency shows the same result every time it is asked; that a jewel or a
support counts as a change; the lock staying on a mirrored original.

**To check live** (`Game_POE2_HINEKORAS_LOCK=1`, `Game_POE2_TRACE=1`): a lock on a rare item, then its tooltip; an
Exalted Orb on the cursor over it: after half a second `0x2ef`, and the item with one more modifier; away and back: the
same item; the click: that very item, without the lock. A mirrored item should now say so in its tooltip.

## Wave 106 — the camp's crafting stations: the Salvage Bench and the Reforging Bench (2026-11-30)

Static work on Steam build 26744644; nothing tried live. Everything is behind **`Game_POE2_BENCHES=1`** (off by
default). Code: `Poe2Benches` (Core/World: the switch, the 3 bench types with a `swap` rule on the tools flag, `With`
and `WithTransitions`, the league flag ids and `LeagueBits`, the rule in `Salvage` and `QualityCurrency`),
`InstanceBenchesPoe2` (ids, readers, `OpenSalvageBench`), `InstanceSessionPoe2.Benches.cs`,
`PlayerObjectPoe2.LeagueQuestFlags` (the Player's second flag set, empty by default so the bytes do not change), and 3
lines in the Gateway's `Program.Poe2.cs` (with the switch the bench types join the object types, `WithTransitions` is
applied and `session.Benches` set). Tests: `BenchesPoe2Tests` (17 with the integration's framing and wave 102 tests).

**Decoded.**
1. *The camp's stations.* `G1_town_seed1.objects.json` has always placed them; the server dropped them because
   `server-objects.json` has no type for them. `.../1_town_ExileEncampment/Objects/CraftingBenchEzomyte` is the
   **Salvage Bench** (text "CraftingBench", model `CraftingBench_Ezomyte01.ao`; HideoutDoodads row 1130 uses the same
   `.ao`, inherits `TransmutationBench` and maps to the "Default" row of HideoutSalvageBenchInterfaceVisuals); its
   server-side InteractionAction, client-side Targetable, Transitionable and MinimapIcon all use
   `required_league_quest_flag` / `per_player_league_quest_flag` = `CraftingBenchToolsUsed`.
   `CraftingBench_DisableRendering` × 8 and `CraftingBench_EnableRendering` × 8 are the forge's doodads (shared state
   `swap`, `per_player_league_flag_state_swap_1 = CraftingBenchToolsUsed`). `CraftingBenchVaalHammerAct1Act2` is the
   **Reforging Bench** (text "CraftingBenchThreeToOne", league flag `CraftingBenchVaalHammerUsed`, earned in Act 3).
   Renly's forge is the Salvage Bench: his option 24 (needs `CraftingBenchToolsHeld`; script
   `globals.craftingbench.DirtyTransition(); globals.enabledisable.DirtyStateMachine();`) is the tools hand-in wave 97
   left open. The components (`ot_components.merge`): the Salvage Bench Positioned, BaseEvents, Animated,
   InteractionAction, StateMachine (no states), Transitionable, MinimapIcon; the helpers Positioned, BaseEvents,
   Animated (no `.ao`), StateMachine (`swap` 0); the Reforging Bench Positioned, BaseEvents, Animated,
   InteractionAction, MinimapIcon, Transitionable. `ServerObjectPoe2` writes all of them.
2. *League quest flags* are not QuestFlags rows: the client has a built-in sorted list of 2146 {UTF-16 name, length,
   u32 id} at `0x142f5dad0` (lookup `0x1425ac260`; an unknown name gives `0x12e7`). Ids start at 1;
   `CraftingBenchToolsUsed` = `0xfba`, `CraftingBenchVaalHammerUsed` = `0xfef`; PoE1's ids match (UnlockedHideouts 3,
   HaveHideout 200, UnlockedMapDevice 350). **Assumed from PoE1:** the Player's second flag set is the league set, and
   the client tests bit `id − 1`.
3. *The Salvage Bench window.* Opened by S→C **`0x98` kind `0x47`** (dispatcher `0x142120660`, case `0x142121b61`): the
   listeners at local player `+0x3b50` get {first u32, first u32 ≠ 0}; the window (game UI `+0x960`, built by
   `0x141006540` → `0x140ddfdf0`, player hook `0x140de0da0`, shown by `0x140de1240`) plays "FourSalvageBench", loads
   HideoutSalvageBenchDoodads / Visuals (`0x140de1a00`) and puts the cursor in mode `0xd` (`0x140de12a0` →
   `0x1417685b0`). A click on an item grid in that mode (`0x14043cc80`, at `0x14043f747`) sends C→S **`0x7a`** (11
   bytes, class `0x1434fb8a0`, writer `0x141f473a0`): u8 route, u32 BE inventory (the grid's `+0x6f0`), u32 BE item;
   first the client checks (`0x141f36ca0`) that the item is in the main or expanded inventory (row 0 or 0x61), of an
   ItemClasses row whose byte `+0x94` allows salvage, with quality or a socket (else its own error, `0x1ff8` …), then
   plays "FourSalvage" and marks the grid busy (`+0x348 = 4`). Closing sends **wire `0x371`** (code `0x36e`, 4 bytes:
   u8 route, u8 the kind `0x47`; from `0x140de114b`, writer `0x1415ecae0`).
4. *The Reforging Bench (ThreeToOne)* (game UI `+0x7a0`, built by `0x1410029f0` → `0x140510600`, grid child `+0x2f8`).
   Opened by S→C **`0x98` kind `0x3e`** (case `0x1421217c3`, listeners `+0x4fd0`; `0x140ffde10` → `0x140ffde60` shows
   it and calls `0x140510050(first u32, second u32 ≠ 0)`; kind `0x3a` opens the `+0x798` Expedition panel the same
   way). Its inventories are Inventories rows 91 ThreeToOneInput and 89 ThreeToOneOutput. Ctrl + click sends C→S
   **`0x10a`** (class `0x1434fbb30`, built in `0x140476f80`): u8 route, u8 from-output, u8 from-main, u32 BE item (0,1
   from the main inventory, 0,0 from the input, 1,0 from the output). **The confirm button's message was not found**
   (the panel family's direct sends `0x258`–`0x25a` belong to other panels), so the reforge is not served. Its rules
   (maxroll, the wiki): three of a base and rarity give one unidentified item of them at the lowest item level, three
   copies of a unique reroll it, waystones go up a tier, essences / catalysts / soul cores give a random one of their
   kind, runes go Lesser → normal → Greater, distilled emotions up a tier; `ThreeToOneRecipes` (176 rows) holds the
   upgrade lines (an empty output means "random of the kind"; column `_3` is 300 on every row, unknown).
5. *Salvage rules* (poe2wiki and the web, not the client): one quality currency per 5 % quality, plus a chance of one
   more for the rest (remainder / 5, ours); one Artificer's Shard per socket; socketed runes are lost; the currency by
   kind: martial weapon Whetstone, wand / staff / sceptre Etcher, armour Scrap, flask or charm Bauble; gems are not
   salvaged.

**Built** (with the switch). The bench and its 16 helpers are in the camp, created transitioned with the tools flag.
A click on the bench (usable only with `CraftingBenchToolsUsed`) walks up and sends `0x98` kind `0x47`; `0x7a` with the
window open removes the main inventory item and puts the currency stacks into the main inventory (nothing without
room, or for an item that gives nothing); the close message clears the window. Renly's option with
`craftingbench.DirtyTransition` takes the tools, removes `CraftingBenchToolsHeld`, sets `CraftingBenchToolsUsed` (kept
with the quest flags and saved by Id; `FlagRows` keeps it out of the client's quest set) and creates the bench
(transitioned) and its helpers (`swap` 1) again. The Player's second flag set carries the league bits.

**The framing, fixed at the integration.** As merged, `0x7a` and the close message were in neither
`InstanceSessionPoe2.FixedLengths` nor `Poe2ClientMessages`, so the live split would have stopped at them and dropped
the rest of the read; and `InstanceBenchesPoe2.CloseUiId` was `0x371`, the wire id, while the session compares code ids
(`Poe2WireIds.Client055f`: ids from `0x2f1` up are 3 higher on the wire, as wave 93's wire `0x364` / `0x365` = code
`0x361` / `0x362`). Both are now in `FixedLengths` (`SalvageLength` 11, `CloseUiLength` 4) and `CloseUiId` is code
`0x36e`. `BenchesPoe2Tests` feeds wire bytes (`007A …`, `0371 00 47`, then a hint panel `0354 00`) through
`InstanceSessionPoe2.Split` with the client's numbering, and salvages and closes with them.

**With wave 102** (merged after this wave): wave 102's quest-objects.json also has a row for the bench, and wave 102
had its own tools hand-in. The bench is this wave's: `Poe2QuestObjects.Merge` leaves the bench row out, the Gateway
adds `Poe2Benches.With` after it, and `Poe2Benches.WithTransitions` alone gives the bench its transition flag (wave
102's entry in `Poe2QuestTriggers.TransitionFlags` is gone), so the camp has one bench of one type. Renly's hand-in is
this wave's `DeliverBenchTools`, run with `Game_POE2_BENCHES=1` **or** `Game_POE2_QUEST_OBJECTS=1` (the Blacksmith's
Chest gives the tools there); with only the quest objects on, Finding the Forge completes but no bench is served.

**To check live** (`Game_POE2_BENCHES=1`). Enter the camp: the bench and its 16 helpers with no client error (a
"Buffer Underflow" or crash points at the components). With `Game_POE2_QUEST_FLAGS=CraftingBenchToolsUsed`, or after
handing the tools to Renly and entering again (the league flag reaches the client only on the next entry: the league
set's update bit, 0x08 in PoE1, is not checked on PoE2): the tools drawn on the bench, the forge doodads swapped, the
bench targetable with its minimap icon (if not, the league set or bit `id − 1` is wrong: try bit `id` or another set).
Click it: the trace shows `0098 00 47 <bench>`, the window opens and the cursor turns into a hammer. Click an armour
with quality and a socket: `007A 00 <inv> <item>`, the item goes, Scraps and an Artificer's Shard appear (a grid that
stays busy wants another answer). Close: `0371 00 47` on the wire (the session reads code `0x36e`). Once a character has the Act 3 flag, `0x98` kind `0x3e` on the
Reforging Bench should open the ThreeToOne panel: capture its confirm button's message.

## Wave 75 — the boss framework (2026-11-29)

Static work and unit tests on Steam build 26744644; nothing here has been tried live, and nothing about bosses is placed
or sent unless `Game_POE2_BOSSES=1`. Code: `Poe2Bosses` (World: data/poe2/bosses.json), `BossEnginePoe2.cs` (the script
types and the registry), `InstanceSessionPoe2.Bosses.cs` (the fight and `BossContextPoe2`), `MonsterObjectPoe2` (shared
state values, component indexes, the no-data components), `Program.Poe2Bosses.cs` (placement), `AreaObjects.RoomPoints` /
`Poe2Level.Points` / `RoomDef.Points` (the rooms' named points), `ServerLevelsPoe2.WithPoints`, `scripts/re/poe2/bosses.py`,
`monster_varieties.py` (the boss varieties). Tests: `BossesPoe2Tests`, `Poe2RoomPointsTests`, `ServerLevelsPoe2Tests`.
The per-boss work (Act 1, Acts 2–3, the rest) builds on it in waves of its own; the inventory of every boss and the API
are in the agents' notes (`bosses/B0-bosses.md`, `bosses/B0-framework.md`).

**The bosses in the data.** WorldAreas `Bosses_MonsterVarietiesKeys` names each area's boss: 69 areas outside the maps
(Act 1 G1_1–G1_15, Act 2, Act 3, Act 4, the interludes P1–P3, the Trials of the Sekhemas `Sanctum_1–4` and of Chaos
`G3_10`, the Abyss arenas, two test areas) and 137 map areas. Their MonsterVarieties rows carry `BossHealthBar` (409 rows
have it), `Questflag` (the QuestFlags row the kill sets: Beira's `G1_2UrchinHagBossKilled`), the multipliers and the
GrantedEffects (9 to 64 skills a boss; by ActiveSkills kind over the campaign: `geometry_attack` 430, `geometry_spell`
275, `empty_action_*` 380, `melee` 201, `geometry_trigger` 155, projectiles 137, `monster_cast_ground_effect_location`
49, `execute_geal` 48, `spawn_object` 40, `summon_specific_monsters_*` 32, `change_to_stance*` 30). Several fights are
several varieties (Count Geonor → Geonor, the Putrid Wolf; Jamanra; Doryani → Doryani's Triumph; Tavakai's three).
`bosses.py` writes the 83 bosses outside the maps with every skill (rows by level as `monster_varieties.py` writes an
attack's, cast time, animation key, first-level cooldown and BaseMultiplier, the main stat set's constant stats and
flags); poe2db's 568 life for Beira at level 2 is DefaultMonsterStats 20 × 98 % × MonsterUnique's 29.

**Where a boss stands (high confidence).** The boss room's .arm has a named point `mapboss` (Clearfell's
`1_2/Rooms/Unique/boss_hagwitch_3.arm`: (107, 135), beside its `BossRoomMinimapIcon` line at (106, 136), `HagArena` audio
and `checkpoint2`); the capture has no boss (the server spawns it), as PoE1's Hillock at `mapboss`
(Agents/docs/protocol/12-quests.md §6). `RoomDef` keeps the points now and `Poe2Level.Points` places them; a captured area
takes its generation's when the grid sizes agree, else the boss stands at the room's minimap icon.

**The framework the client has (BossBase.ot, high confidence).** Every campaign boss type extends
`Metadata/Monsters/BossBase` (Beira's `Hags/HagBoss.ot`: `extends "Metadata/Monsters/Monster"`, `extends
"Metadata/Monsters/BossBase"`). Its StateMachine shared states, documented in the file's own comments, are the whole
boss protocol: `boss_life_bar` ("controls when to show the big life bar (also requires the checkbox in MonsterVarieties
to be checked)"; `on_state_boss_life_bar_1` → `SetStaticLifeBarVisibilty(True)`), `hidden` (unaggro + hidden monster
buff), `light`, `introsequence` (the boss starts in stance 2 and plays `ChangeToStance1BossFightStart` on a proximity
trigger; BossBase's Actor has `leveled_starting_effects = "CTS1BossFightStart"`, GrantedEffects 2735), `disable_life_bar`,
`intro_zoom`, `intro_pan`, `use_offset_camera_controller`, `door_type` (1 the force field door
`Metadata/MiscellaneousObjects/BossForceFieldDoor`, a TriggerableBlockage; 2 the prisoner door), `roaming`,
`first_aggro`, `room_marker`, `arena_sector_id`, `use_custom_sector_removal_handling`, `quick_death_enabled`,
`quick_death`, `am_final_boss_in_fight`, `part_of_multiple_boss_fight`, `use_shared_skill_events`, `bb_collidable`,
`bb_visible`, and the checkpoint state `dead` ("saved to the character checkpoint"). Its Render has
`hide_mini_life_bar = true`, Monster `is_boss = true`, Stats `set_additional_life_scaling_index = 6` (BossLifeScalingPerLevel).
The server sets these with the StateMachine component update (`0x2f9`, the creation layout; flag 0x02 only on the
states the server set, flag 0 on the others so the reader `0x141e3f4a0` keeps the .ot default: `arena_sector_id = 1`,
`am_final_boss_in_fight = 1`, `bb_visible = 1` were all sent as a set 0 before 2026-12-01): `boss_life_bar` 1 and
`first_aggro` 1 when the fight starts, `door_type` when the script has one, `dead` 1 at the death. **A reset hides the bar
with `disable_life_bar` 1** (`on_state_disable_life_bar_1` → `SetStaticLifeBarVisibilty( False )`): BossBase.ot has no
handler for `boss_life_bar` 0, so the bar stayed on screen after the player's death (live 2026-12-01, Beira); the next
attempt sets `disable_life_bar` 0 (`on_state_disable_life_bar_0` shows it) and `boss_life_bar` 1 again. The client also has `BossBarDisplay::AddEntity(GameObject const&)` (lambda RTTI
`0x14445cbf0`, its std::function target at `0x1403cadf0`, made in `0x1403a78a0`, which first tests the object's `+0xc8`);
which component calls it was not traced.
- **Voice lines and telegraphs are the client's.** The boss .ot ties its lines to its skills
  (`on_effect_start_GTCarrionCroneWolfSummon = { PlayTextAudio( CarrionCroneSummonWolvesRandom, … ) }`, `Life
  on_death = { … PlayTextAudio( CarrionCroneDeath, … ) }`), and a skill's ground decals and effects come with its action:
  the server sends the action (`0x1c8` with the skill's Actor id and the aimed cell) and times the hit.
- **The no-data components.** Boss types add `Preload` (every one), `ControlZone`, `Transitionable`, and a few `NPC`,
  `InteractionAction`, `MinimapIcon`, `TriggerableBlockage`, `SectorEvents`, `Brackets` or shared timers. Preload's two .ot
  type vtables (`0x1433b99a0`, `0x1433b9a88`, name getter `0x141701650`) have `ret 0` as slot 19, the component builder:
  the client builds no Preload component, so it takes neither bytes nor a component index (0.5.5).
  **1.0 builds it** (no bytes, but an index; component list read from the live client: StateMachine 12, Preload 13,
  Transitionable 14 on the Devourer), so every component after it moves up by one. ControlZone is built and reads
  nothing (wave 27). With the switch on, `MonsterObjectPoe2` accepts both; 69 of the 78 boss types outside the maps can then be
  written; blocked: the Crowbell (SectorEvents), Doryani in the past and Jamanra the Risen King (NPC, InteractionAction),
  the Mastodon (Brackets), the Bodach and Yama (MinimapIcon), Diamora (TriggerableBlockage), the two Viper Napuatzi (a shared
  timer).

**The server's fight** (`InstanceSessionPoe2.Bosses.cs`; numbers ours unless said):
1. *Placement* (Gateway, `Poe2Bosses.Place`): each boss of the area's row at the next `mapboss` point, one the row names
   several times (the Red Vale's three Rust Kings) at as many, each with an id of its own; the kill is remembered by it
   for the instance, and the killed one's point stays empty unless another boss had none (a second form). Unique
   (wave 66); its Actor list holds every skill of bosses.json in order (ids `0x102` + k), the first with the melee's
   numbers, so any action names a skill the client knows. A script's `Adds` and `NextVariety` are created as dormant
   monsters at the boss's cell (their types registered on entering, the objects sent when woken).
2. *Start*: the player within the script's trigger (else the variety's MaxAgroRange) or a hit; the intro stance change,
   the intro action if the script names one, the bar. *The intro stance change* (BossBase.ot `introsequence`: "boss
   starts off in stance2, then does change to stance1 when a proximity trigger is triggered"): a variety whose
   MonsterVarieties `Stance` is `stance<n>`, n > 1 (animation-clips.json `stance`: Beira, Draven, Asinia, the Rotten
   Druid, the Brambleghast, the Executioner, Candlemass, the King in the Mists stance2, the Crowbell stance5) is created in
   that ACT stance, whose block holds its pre-emerge Idle and, mostly, `ChangeToStance1 = "emerge_01"`. The fight starts
   with the boss's `CTS1BossFightStart` (GrantedEffects 2735, ActiveSkills `change_to_stance1`, ActionTypes
   ChangeToStance1; BossBase.ot's server `Actor { leveled_starting_effects }`, which `bosses.py` now appends to each boss's
   skills as `"starting": true`, after the MonsterVarieties effects so the other ids do not move), busy for the
   ChangeToStance1 clip; without it, the ChangeToStance1 basic action the .ot declares. A reset plays
   ChangeToStance<n>(Immediate) back when declared (Beira's ChangeToStance2). No phase changes into the creation stance
   (`BossBasicActionsPoe2.ForPhase`): Beira's phase 2 played ChangeToStance2, her pre-emerge stance, before.
3. *Moves*: every decision (0.25 s) when free, the current phase's moves whose cooldown is over and whose range fits, by
   weight; the action, then the hit after its delay (the telegraph time): a melee on the player still in reach, a circle
   at the aimed cell, a cone or a line from the boss, a shot (wave 45's flight), repeated `Hits` times; a move without a
   telegraph time of its own takes its hit from the clip its skill's Animation plays (`Poe2AnimationClock`: the first
   `contact`), and a `HitPerContact` move hits at every contact of the clip (Beira's ice spear barrage: five). A shot of
   speed 0 flies at the variety's own projectile (its `monster_projectile_variation`'s Projectiles row). The damage is the
   melee's (level Damage × DamageMultiplier × rarity, × `Game_POE2_MONSTER_DAMAGE`) × (1 + the skill's BaseMultiplier /
   10000) unless the script says. No move fits: it walks to the player.
4. *Phases*: entered at their life fraction; a hit that would cross the threshold leaves the boss at it; on entering,
   shared states, an optional action, an untargetable time.
5. *Death*: `dead` 1, the kill flag and the script's flags (saved, sent; the NPCs they move are created again), the
   Gateway remembers the kill for the instance, the second stage is woken. The drop is the boss drop of wave 67.
6. *Reset*: Resurrect at Checkpoint, or the player out of the script's arena for its time: back to the spawn, full life,
   phase one, every shared state back to the creation's with `disable_life_bar` 1 (one update), the cooldowns, the
   untargetable time and the pending hits and script steps of the attempt dropped (`BossContextPoe2.Schedule` checks the
   attempt), the monsters the fight woke removed (`0x2fa`) and kept back again (a woken second stage's own fight cleared
   too: Count Geonor fights again).
7. *Without a script* a boss fights from its data (`BossScriptPoe2.FromData`): its melee, its projectile skills, and an
   area at the target for its other starting skills with their radius stat, each with its cooldown or 4 s.

**Not done / not known.** Ground effects that stay (`monster_cast_ground_effect_location`: wave 81), the
`geometry_trigger` / `execute_geal` / `spawn_object` parts of a skill (they follow events in the .ais / .ots, server
files not in the bundles: the scripts stand in for them), the intro skill (`CTS1BossFightStart` is not among a variety's
GrantedEffects; the server now adds it from BossBase.ot's Actor, see *Start*: whether the client takes the extra record
is to see live), arena
doors and the instant-teleport sectors, the BossRoomMinimapIcon's `boss_dead` (the object is `server_only`), damage to
minions from boss moves, boss loot tables (uniques, quest items).

**To check live** (`Game_POE2_BOSSES=1`, `Game_POE2_TRACE=1`; Clearfell with its capture and the generator on):
1. The log has `boss Beira of the Rotten Pack at (x, y)` and no "Buffer Underflow" on her creation (25 shared states,
   Preload and the 21 skill records); a stop there points at the Actor list (try a boss with fewer skills) or Preload.
2. Walking up: her name plate and the big life bar at the top on `boss_life_bar` 1 (if not, compare the component index
   12 against the client's list).
3. Her moves: animations with their ice decals and voice lines; standing in a decal costs life, walking out of it does
   not.
4. Her death: `G1_2UrchinHagBossKilled` in the quest flags, the drop, no respawn on re-entry into the instance.

## Wave 76 — the Act 1 bosses (2026-11-29)

Static work on Steam build 26744644, on wave 75's framework; nothing here has been tried live yet, and it all sits
behind wave 75's `Game_POE2_BOSSES=1` (off by default). Code: `Protocol/Instance/Bosses/BossesAct1.cs`
(`RegisterAct1Bosses`, `Act1BossScripts`), tests in `BossesAct1Poe2Tests.cs`. Per-boss research, sources and live steps:
the B1 notes (scratchpad `bosses/B1-act1.md`), summarised here.

**Which bosses.** The thirteen WorldAreas G1_* `Bosses_MonsterVarietiesKeys` (the Bloated Miller, Beira of the Rotten
Pack, the Devourer, the Brambleghast, the Rust King, the Rotten Druid (G1_6 and G1_10), Lachlann of Endless Lament,
Draven, Asinia, the Crowbell, the Executioner, Candlemass, Count Geonor), the King in the Mists (Freythorn; not in the
column, a ritual boss) and the phase forms and second bodies: the Devourer's tail, Geonor, the Putrid Wolf, the
treant King. Each script is registered under the campaign row and its `CampaignSTANDALONE` copy (same effects).

**What the data gives** (dat.py; high confidence):
- *Life*: DefaultMonsterStats life × LifeMultiplier × 29 (wave 66's unique rarity). The Bloated Miller at level 1:
  15 × 1.05 × 29 = 457, poe2wiki's 457; Beira 568 (poe2db). poe2db's own figure is before the rarity (Geonor 318).
- *Moves*: each variety's GrantedEffects; every move of the scripts names one of them (a test checks it against the
  game's list), with the effect's GEPL cooldown and its BaseMultiplier as the damage (the framework's default) unless
  the move says otherwise (a triggered part's multiplier: the Miller's saw, the Brambleghast's hammer vines ×4.2).
- *Kill flags*: MonsterVarieties `Questflag` (`G1_2UrchinHagBossKilled` ...; the framework sets it) and the quest
  flags the NPCs read, set with it (`KillFlags`): MillerDefeated, MudBurrowerQuestDefeatedMudBurrower,
  TreeOfSoulsRedValeBossSlain, BitterGuyDestroyed / HusbandDefeated / WifeDefeated, EinharCrowbellSlain,
  CanopyQuestBossDefeated, ExecutionerSlain, IronCountKilled.
- *Adds*: the summon skills' `alternate_minion` → SummonedSpecificMonsters → MonsterVarieties (Beira's
  `RottenWolfHagSummonedDead`, the Devourer's `HuhuGrubLarvaeEmergeSummoned1_`, Lachlann's wife ghost and surge, the
  Rotten Druid's `FungusBehemothVine`, Asinia's `WifeMonsterBoneWall`); the Miller's and the Rust King's name a
  GameObjectRegister entry, taken as `LumberingDrownedUnarmedHighAggroRangeMiller` and `RustedSoldierOneHandSwordBoss`
  (medium). None of them was in monster-varieties.json until 2026-12-01 (live: "RottenWolfHagSummonedDead not in
  data/poe2/monster-varieties.json: Beira of the Rotten Pack cannot summon it"): `monster_varieties.py` took the
  captures', packs' and WorldAreas' varieties only. `boss_adds()` now adds every boss skill's `alternate_minion` variety
  (bosses.json) and every MonsterVarieties Id the boss scripts name (79 varieties, the Act 1 adds and phase forms among
  them); `animation_clips.py` and `monster_skills.py` follow from that file.
- *States* (the `.ot`): `sitting` (Geonor on his chair), `faded` (the Brambleghast), `pre_emerge_hidden` (the Rust King
  until the obelisks), `hiddenz` / `with_bell` / `enrage` (the Crowbell), `raising_wolves` (Beira), `spirits` (Draven,
  Asinia), `big_wolf_time` / `removed` (Geonor's transformation: `removed` takes away his collision and rendering).
- *Voice lines* come with the actions (the `.ot`s' `on_effect_start_*` / animation events), e.g. "Saw you in half!",
  "No noose this time. I'll remove your head myself!".

**What is ours** (the `.ais` are not in the bundles): the thresholds from the guides (Beira's phase 2 at 80 %, the
Devourer's tail at 75 %, Draven and Asinia's spirits at 75 %, the King in the Mists' treant at 25 %, Geonor's wolf at
33 % (poe2wiki; maxroll says 25 %), the Putrid Wolf's Blood Moon at 50 %); the Miller's enrage, the Crowbell's bell and
the Executioner's "I grow impatient!" at 50 % (no source has a number); every radius, cone, line, telegraph time and
weight (from the guides' descriptions and the skills' range stats).

**Beira's moves, after a public guide** (\"Rotten!\" / \"Swell!\" / \"Be still!\" / \"Feed!\" are the lines her .ot plays on
`GTCarrionCroneIceSpikeField` (and `…EnemyTargeted`), `GTCarrionCroneFrostWaves`, `EGCarrionCroneCorpseDetonate` and
`GTCarrionCroneWolfSummon`): Ice Spikes are 9 (round the player) or 18 (round her) small runes scattered with gaps that
impale after 2.7 s (`ScatterCircles`); Creeping Frost Nova charges 1 s, then a ring crawls out at 9 cells/s to 30 cells,
hitting every 0.35 s a player within 3 cells of its front (`CreepingNova`: several instances, none inside or outside
the ring); AoE Spikes are three large circles (9 cells, one on the player) exploding after 2 s; the wolf summon deals no
damage. *The ice spears* are `HagBossIceSpearBarrage` (6969, `empty_action_spell`, Animation SpellProjectileCold →
`ice_spear_combo_01` with its `on_IceSpearCombo.ao` effect, 3333 ms, contacts 502, 950, 1400, 1704, 2171 ms): one spear
(HagBossIceSpear's hit, its CarrionCroneIceSpear projectile at 2100 units/s) per contact. The script named the part
`HagBossIceSpear` (6967), which has no Animation: live 2026-12-01 her most frequent move played no clip, and the user saw
only the arm lift and "Rotten!" of the rune field (Revive → `raise_01`) while invisible spears and shards hit. The shard
cone and the expanding cone now time from their clips' first contact (charged_cleave_01 1210 ms, ice_nova_01 641 ms). Her hits should Chill and Freeze: the framework's hits carry no ailment on the player yet (needs player
ailments). The runes are server-created IceSpike objects at the GeometryTrigger's points (*How Beira's skills reach the
client*, *Spike fields*).

**How Beira's skills reach the client** (her second live fight, 2026-12-01 14:26, `logs\gateway.log` and the observer
`logs\combat-client-20261201b.log`: she moved and played every clip, but no runes, shards, spears or rising wolves were
seen). Her Actor skill ids are bosses.json order from `0x102` (`0x104` HagBossIceShard, `0x105` the barrage, `0x110`
GTCarrionCroneWolfSummon, `0x115` the targeted spike field, `0x117` CTS1BossFightStart). What each one is in the data
and what the client did with it:
- *Ice shards* (`0x104`, `monster_projectile_spell`, stat set 6746: `base_number_of_projectiles` 13,
  `monster_projectile_variation` 1006, `distribute_projectiles_over_contact_points`): the client built its
  MonsterProjectileSpell action (id `0x8227`, factory at `0x14144a49f`, vtable `0x143486888`: `+0x7b8` OnContact →
  `0x141b190f0`, the same ProjectileAction path as the larva's mortar) and fired all 13 `contact` events of
  charged_cleave_01 (1210–1318 ms), yet no shard was drawn: the same gap as the Flesh Larva's shell. Cause (2026-12-03):
  her record carried no stats, so the volley's count (`virtual_base_number_of_projectiles`) was 0 and the variation 0;
  the record now carries the stat set (13 shards, variation 1006: *Why no monster projectile was drawn*, wave 63's
  *Monster projectiles*). The server now names the volley's detached clone on the shard hit (kind `0x31`,
  the action's sequence, index 2: `BossMoveCastPoe2.Shot` from the skill's `base_is_projectile`), as every monster
  projectile's hit; the drawing should follow from the record's stats (to be seen live).
- *Ice spears* (`0x105`, HagBossIceSpearBarrage, `empty_action_spell`, stat set 6747 empty): the clip and its
  `on_IceSpearCombo.ao` play; the spears are HagBossIceSpear (6967, `monster_projectile_spell`, no Animation), which no
  stat of the barrage triggers, so the server's AI fires them. How a server makes a client draw a triggered projectile is
  not found: the candidate S→C `0x1fb` (reader `0x141f795a0`: object header, u16 ActionTypes id `+0x20`, u32 skill id
  `+0x24`, u16 sequence `+0x28`, u8 detach index `+0x2a`, u16-length byte blob `+0x30` via `0x141f5bfa0`; Actor case
  `0x14215a39b`) finds the actor's detached action with that sequence and index (list `+0x270`) or creates one for the
  skill (`0x141e97b30`, flags `+0x142` |= `0x80`), detaches it (`0x141987cd0`) and hands it the blob (vtable `+0x418`),
  but MonsterProjectileSpell's `+0x418` is the empty `0x14010c9b0`: it would create the clone the spear hits name, not
  the spears. Not sent. *Since 2026-12-04* each spear is S→C `0x1f9` of HagBossIceSpear at each contact (flags
  `0x0418` | `0x20`, the player as target object, a sequence of its own; `0x141e5d780` runs a `0x10` action at once,
  action `+0x3c8` `0x141981970` → its event handler), its shot's hit naming that action's clone:
  Agents/docs/poe2-act1-bosses.md, "Beira of the Rotten Pack" (`Game_POE2_BOSS_TRIGGERED_SHOTS`).
- *Spike fields* (`0x10c` / `0x115`, `geometry_trigger`): GrantedEffects `+0x9b` (SkillID, matched against the table's
  first column, not the row index) 1164 / 1175 are GeometryTrigger rows 508 / 519, whose GrantedEffect is
  SOCarrionCroneIceSpike (5936, `spawn_object`, SkillID 1044 → SpawnObject row 66, register name `my_icicles` →
  MiscObjects 428 `CarrionCroneIceSpike`, type `Metadata/Effects/Spells/monsters_effects/Act1_FOUR/CarrionCrone/IceSpike`:
  its EffectHASH32 0x756196c7 is that path's type hash). Decoded statically (2026-12-01, `scripts/re/poe2/spawned_objects.py`):
  - *Who places the spikes: the server.* The client's SpawnObject action (class "SpawnObject" registered at
    `0x141ce3a78`, creator `0x141cea660`, vtable `0x14344e9f0`, row at `+0x418`) spawns at its contact (vtable `+0x7b8`
    `0x141afa3d0` → `0x141afa680`: the type from the MiscObjects list `0x141afa410`, a client-local entity `0x14197cc00`,
    the place from `SpawnObject::GetPlacementReference` `0x141afad50` and the turn from `0x141afb070`) only when its
    `+0x800` `0x141afa320` agrees: with the client flag `0x1445e25c5` set (the start-up `0x140118400` sets it at
    `0x14011842d`) it refuses SpawnObject `+0x4d` = 2, and all 171 rows have 2. So `PlaceObject` is dead code for this
    build's data, the server creates the object (0x2f7), and IceSpike's type is like any other: Positioned first
    (`ot_components.py`'s merge: the object-type constructor creates Positioned before it loads any .ot, so an `extends
    "nothing"` type has one too; the live NPC objects follow the same merge), Animated, StateMachine (no shared states
    or timers).
    `serialise_animation_progress` (type `+0xc2` → component `+0x185`) only adds a field when the Animated flags byte's
    0x08 is set (the writer `0x141db38d0`); the server sends 0.
  - *SpawnObject's columns*: `+0x24` the placement reference (4: the action's target location `+0x150`; 2 the owner,
    5 the target object, 11 the current action's target, 12 the start position), `+0x40` the orientation (7: a random turn
    in [0, 2π), `0x141afb1d9`), `+0x4d` who spawns (above), `+0x04` the MiscObjects list (weighted by `+0x14`, empty: even).
  - *GeometryTrigger's columns* (the class "GeometryTrigger", creator `0x1413fbfa0`, base vtable `0x14341bc88` →
    `0x14322e4b8`; the shared schema is misaligned from `+0x65`, so the row is read raw): `+0x24` waves, `+0x28` duration
    ms, `+0x2c` shape (1, 2, 4 polar, 3 a line; `0x141a0bbe0`), `+0x30` origin (2 the caster, 4 the target location),
    `+0x34` / `+0x38` outer / inner distance in grid cells (the origin is a grid position and `0x14016cc10` adds the
    offset unscaled), `+0x3c` arc (0 → 360°), `+0x44` direction (4: target − caster), `+0x4c` / `+0x50` the angle's and
    distance's generators (`0x141a0cd50`: 1 a random walk ±½·u^0.4, 2 the wave's share, 3 one minus it, 4 evenly spread;
    counts `+0x54` / `+0x6b`, their growth per wave `+0xd2` / `+0xd6`, steps `+0x58` / `+0x6f`, mirrors `+0x65` /
    `+0x66`), `+0x61` mode (`0x141a0a3e0` at the contact: 1 all waves at once, 2 a detached clone firing wave k at
    k × duration / waves (tick `0x141a0a570`, ceil `0x14019fc50`), 3 one wave per contact event), `+0x67` the distance
    exponent, `+0x83` a per-trigger delay, `+0x73` the GroundMarker art the client draws at each point (empty for 508 /
    519: the client draws nothing there). The client's slots at a point (`+0x810` `0x141471aa0`, `+0x818`
    `0x1414721d0`) only draw that marker: the part itself is the server's to use.
  - *So*: 508 fires ten waves 0.1 s apart from her first `contact` (Revive's, 0.32 s live), wave w has 3 + ⌊w/2⌋ spikes
    at random angles on a ring 20 + 10.5 w cells from her; 519 fires six waves 1/6 s apart, one spike each, the first on
    the player's cell and then 7.5 w cells from it. `Act1BossScripts.TriggeredSpawns` (on by default,
    `Game_POE2_SPAWNED_OBJECTS=0` falls back to `ScatterCircles`) creates an IceSpike at each walkable point (the client's
    reachability test `0x141d1d070` is not decoded), removes it when `offering_start_01` ends (2000 ms; ours: the type's
    `thrust` timer and its idle / end clips are server-side) and hits a player within 4 cells (ours: the explosion's
    GeometryAttack row 10685 is not decoded) at the clip's contact (200 ms) for GSCarrionCroneSpikeExplode's spell damage
    (BaseEffectiveness 4.5). Needs bosses.json regenerated (`python scripts/re/poe2/bosses.py`: its "trigger" /
    "spawn"); without them the move keeps the circles.
  - *S→C `0x1f9`* "instant / triggered action" (reader `0x141f78d50`, Actor case `0x142159f0e` → `0x14215b000`) is how a
    server makes a client run a triggered part: u32 skill id, u16 sequence, u16 flags (0x20 target object, 0x2000 start
    position, 0x200 an undecoded structure), then the target location (`InstanceSkillsPoe2.TriggeredAction`). Not sent
    for a SpawnObject part (it draws nothing on the client); sent (flags `0x0418`: bit 0x10 makes the handler skip the
    actor's "can start" check, the part running inside the boss's own action) at each trigger point of a part the
    client draws itself (GeometryAttack / GeometrySpell, projectile, mortar): `Act1BossScripts.TriggeredParts`,
    `Game_POE2_BOSS_TRIGGERED_PARTS` (on). Not yet seen live.
  - *The rest of the placement* (decoded 2026-12-03 for the other Act 1 bosses): the line (shape 3, 0x141a0bc61:
    +0x488 the width, row +0x38, +0x4a4 the length, row +0x34; the distance value b^(1/e), less ½ when +0x87 is set,
    × the length along the direction, (a − ½) × the width across it, each rounded half up by 0x14016cc10); direction
    7 (0x141a0ac06: a turn uniform in [0, 2π)); origin 12 (0x141a0a9a1: the start position, else the caster: the
    server's 0x1c8 has none) and 3 (0x141a0a8a3: the contact event's locator on the caster's rig, taken as its cell);
    the jitter (+0x5c, 0x141a0b4ba: a turn of √n cells, n uniform in [0, jitter], only without retrying); the retrying
    placement (+0xda, 0x141a0b04f / 0x141a0b660: one slot per pair, the unreachable ones tried again with fresh random
    generator values up to ten times, the last taking every point when +0x92 is set). Still not decoded: origin 6
    (ahead by row +0x40 × a factor from the action's +0x530), the stat scaling, the origin offsets, +0xe8, mode 4.
    Per boss: Agents/docs/poe2-act1-bosses.md.
- *Wolves rising* (`0x110`, GeometryTrigger 1166 → SSMCarrionCroneRaiseWolves, `alternate_minion` 1051,
  `number_of_monsters_to_summon` 1; the row's first count 5): raise_freeze_01 has five `contact`s (400–800 ms, all fired
  live), `stop_beams` 2424 and `revive_wave` 3634 ms. RottenWolfHagSummonedDead is created in its Stance `stance5`
  (WolfZombie.act: Idle `underground_idle_01`), whose `ChangeToStance4` is `raise_01` (2.5 s); stance4's
  `ChangeToStance2` is `revive_01` (3 s) into stance2 (run_01). WolfSummonedDead.ot declares Emerge, ChangeToStance2 and
  ChangeToStance4 and the shared state `raising` (`on_or_create_state_raising_1` adds the corpse beam from her,
  `wolf_corpseBeam.epk`; `_0` removes it). Live, all four wolves were created at the action's start with no action:
  they appeared buried. Now (`RaiseWolf`, `BossMovePoe2.OnSummoned`): one wolf per contact (5 of the 6 kept back),
  each with `raising` 1 and ChangeToStance4 at once, `raising` 0 at her `stop_beams`, ChangeToStance2 at her
  `revive_wave`, and it fights after revive_01. One wave per contact is the data's: GeometryTrigger 510 has mode 3
  (one wave per contact event, `0x141a0a3e0`) and five waves; which event the server's AI ties the beam and revive
  steps to is inferred from the event names and order (the AI file is server-side).
- *Traced 2026-12-04* (Agents/docs/poe2-act1-bosses.md, "Beira of the Rotten Pack"): HagExpandingConeTest
  (`expanding_cone_waves`: the client's ExpandingConeWaves action draws its waves from the `0x1c8`);
  GTCarrionCroneFrostWaves (GeometryTrigger 518 → MDCarrionCroneWave, `move_daemon` → MoveDaemon row 38 → the daemon
  monster MDCarrionCroneWave, which the server wakes at each point and moves at ice_nova_01's `move_daemons` event,
  `Game_POE2_BOSS_DAEMONS`); the revive wave (EGCarrionCroneRevive, ExecuteGEAL "1108": CarrionCroneReviveWave and the
  wolves' ChangeToStance2) as `0x1f9` at `revive_wave`; every skill record's `skill_behaviour_variation`, which the
  client's GeometryAttack / ExecuteGEAL / MoveDaemon actions look their row up by (`Game_POE2_SKILL_VARIATION_STATS`).
  Still a gap: EGCarrionCroneCorpseDetonate's corpse choice (`execute_geal`, ExecuteGEAL "1113").

**Spell damage.** The spell moves (Beira's spear, shards, cone, runes, nova and detonation; the Brambleghast's orb; the
Rotten Druid's mortars; Asinia's runes, bone cone and bone storm; the King's projectiles and spore bomb; Candlemass's
breath and candle mortar; the Putrid Wolf's breath and moonbeams) hit for the monster spell formula B3 matched against
poe2db (wave 78): float × BaseEffectiveness × (3.885209 + 0.3885 (L − 1)) × 1.0175^(L − 1), no DamageMultiplier, then
the unique −35 % and the playability scale every monster hit takes (`Act1BossScripts.SpellDamage`; a move's `.Spell(…)`
keeps its shape and resolves it with that damage). Attack moves keep the framework's hit (Damage × DamageMultiplier).

**Basic actions.** Several `.ot`s declare `basic_action` stance changes and emerges (Beira and the Miller ChangeToStance1 /
2, the Executioner 1–3, Candlemass 3, the Crowbell 1–4, the Devourer's head and tail and the Putrid Wolf Emerge); wave 89
plays them (on by default since 2026-12-01, `Game_POE2_BOSS_BASIC_ACTIONS=0` turns them off). Beira's ChangeToStance2 is
*not* her phase 2: Carrion_Crone.act's `stance stance2` holds only `Idle = "idle_pre_emerge_01"`, the stance she is
created in (MonsterVarieties Stance), so she starts the fight with ChangeToStance1 (wave 75's intro stance change) and a
reset sends her back with ChangeToStance2. Nine of the Act 1 bosses are created so (wave 75, *Start*).

**Transformations.** Count Geonor at 33 % and the King in the Mists at 25 % call `Act1BossScripts.Transform`: the first
form's bar off, its hiding states set, untargetable and idle for good, and the next variety (pre-placed dormant from
`NextVariety`) woken at its cell with its own full bar. The second form's death sets the fight's kill flag.

**Not done / limits.** The King's teleports and dashes, hexes (Ritual of Dance / Meditation), the Rotten Druid's
warp and teleport, Asinia's body swap teleport (played as a melee), the Devourer's burrow (no untargetable time under
ground), the Brambleghast's orb (a straight shot), lingering ground effects (wave 81), the
Eternal Knights of the graves, the Executioner's reinforcements by script (a summon here), the Count's intro action
(`CTS1BossFightStart` is not among his effects). The Crowbell's type is not creatable yet (SectorEvents, wave 75).
The Mud Burrow (G1_3), the Grim Tangle (G1_6), the Cemetery (G1_7), the Mausoleum and the Tomb (G1_8, G1_9), the
Hunting Grounds (G1_11), Freythorn (G1_12) and Ogham Village (G1_13_2) are not generated yet (wave 65): their scripts
are ready for when they are.

**To check live** (`Game_POE2_BOSSES=1`, `Game_POE2_TRACE=1`):
1. The Riverbank: the Bloated Miller stands up as you come near (bar, orange name, 457 life at level 1), saws in a
   line, charges, raises Drowned every 12 s or so; below half he uses the enraged charge. Killing him sets
   MillerDefeated (the camp's reward dialogue opens).
2. Clearfell: Beira's ice spikes under the player, the shard semicircle; at 80 % her wolves rise and the arena fills
   with runes. The kill: `G1_2UrchinHagBossKilled`.
3. The Grelwood's boss room (when the exit is generated) and the Red Vale: the Brambleghast appears from `faded`, the
   Rust King emerges; their adds.
4. Ogham Manor: Candlemass; Count Geonor gets up from his chair, at a third of his life he vanishes and the Putrid
   Wolf appears with a full bar; its death sets `G1_15BaronBossKilled` and IronCountKilled.
For each: whether the client plays each action (an unknown skill id leaves the boss frozen), whether the telegraphs
match the server's hit times, and the hit damage against poe2db's numbers.
