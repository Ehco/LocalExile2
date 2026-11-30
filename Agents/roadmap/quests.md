# Roadmap: Quests

Part of the [Roadmap](../Roadmap.md); what already works in this area is in
[status/quests.md](../status/quests.md).
Items keep the Roadmap's priority groups, and are in rough priority order within each group.

## 3. Gameplay

### Quests

- **Known:** the quest engine, a1q1 "Enemy at the Gate" and a1q4 "Breaking Some Eggs"
  ([12](../docs/protocol/12-quests.md) §1–6): quest flags
  saved per character, one script per quest (events → flags; flags → exits), S→C 0x2ba steps a Transitionable.
- **Start:** the next quests act by act, each checked against the real game's behavior.
  The Strand's visual pieces (the gate's animation, the Doorman;
  [12](../docs/protocol/12-quests.md) §6) and a1q4's waterfall animation (§4) are low priority.
- **Done when:** the campaign's quests can be played through, with their world changes, logs and rewards.

### PoE2: the rest of Act 1's quests (Steam build 26744644)

- **Known:** the Act 1 quests are audited step by step (PORTING-POE2.md wave 97): met flags, Renly at the forge,
  boss "seen" flags, quest items handed over, gem rewards with gold and the act's end are built, not seen live.
  The client builds the tracker from the flags.
- **Start:** the reward choice window (PoE1's `0x87` analog, not found on this build; TheOutcast's three charms give
  the first today).
  The quest objects not served: the Lutebox, the Grelwood's rune spikes, the Red Vale's obelisks, the ritual altars,
  the memorial gate and the crafting bench.
  The out-of-town quest NPCs: Leitis in Ogham Village (so the camp's Leitis shows), Lachlann, Una in the Grim Tangle,
  the Hooded One's talks in the tree.
  The proximity "Nearby" / "Seen" flags (the tree, the Mausoleum, ManorSeenCountBelow), the Riverbank (G1_1) prologue,
  and TheIronCount's reward offer, which no Act 1 NPCTalk row references.
- **Done when:** Act 1 can be played through with every quest step, object and reward of the official game.
