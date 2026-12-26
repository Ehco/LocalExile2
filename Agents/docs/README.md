# PoE2 technical notes

Use the [1.0 setup and verification guide](poe2-1.0.md) for the active profile and the [feature roadmap](../Roadmap.md) to choose work. Historical observations from other PoE2 builds can help identify where to start. Verify them on the target build before relying on specific values.

- [A rare monster's Hinder aura](poe2-hinder-aura.md)
- [Instance messages](poe2-client-messages.md)
- [Sailing to the Act 4 islands](poe2-island-travel.md)
- [Map generation and seed checks](re/011-level-generation.md)
- [Monster effectiveness in maps](poe2-monster-effectiveness.md)
- [NPCs and dialogue](poe2-npcs.md)
- [Skill gem requirements](poe2-gem-requirements.md)
- [Quest state and rewards](poe2-quests.md) and [Act 1 and 2 steps](poe2-quests-act1-2.md)
- [What opens the endgame hub](poe2-endgame-unlock.md)
- [Act 1 bosses](poe2-act1-bosses.md) and [monster skills](poe2-monster-skill-delivery.md)
- [Late bosses: from record to place](poe2-late-bosses.md)
- [Hit timing on build 26744644](poe2-hit-latency.md)
- Skill gems without a path of their own: `dotnet run --project scripts/dev/skill-routes` lists every skill of the local `data/poe2/gems.json` by the code its use reaches (`SkillDispatchPoe2`). Keep its output out of the repository.
- To check support stat mappings, run `dotnet run --project scripts/dev/skill-routes -- --supports` with matching local `gems.json` and `supports.json`. Supply the gems path after `--` for another extract. Each non-support row (including spirit and placeholder rows) is paired with one support at a time. Rows missing skill data or a support level are skipped. `--level N` requests the support level (default 1). `--json` includes each effective level and the sorted union of `SkillModifiers.Unapplied` per support. Each accepted pair counts at most once toward the gap total. An empty list does not verify combat behaviour. Keep all reports local.
- [PoE2 implementation history](../../PORTING-POE2.md) and [historical switch reference](../../HANDOFF-POE2.md)
- [Dodge roll distance](poe2-dodge-roll-distance.md)
