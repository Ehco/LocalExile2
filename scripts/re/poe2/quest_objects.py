"""Writes data/poe2/quest-objects.json: the quest objects of Acts 1 (wave 102) and 2 the server can create, with the components
the client deserializes for them, in the same row shape as data/poe2/server-objects.json (scripts/re/poe2/server_objects.py).

    python scripts/re/poe2/quest_objects.py ["C:/Program Files (x86)/Steam/steamapps/common/Path of Exile 2/Bundles2"]

- The types: TYPES below. Where the level puts each one (build 26744644):
  - CraftingBenchEzomyte: a room line of the camp's town_1.arm (the camp capture has it). Its row is written but not
    served from here: the Gateway's Poe2QuestObjects.Merge leaves it out, and Poe2Benches (wave 106, Game_POE2_BENCHES=1)
    serves the bench;
  - QuestChestBase (the Red Vale's rust obelisks): room lines of 1_5's encounter_N.arm rooms;
  - TreeOfSoulsNailStake1-3 (the rune stakes): Woods/GrimTangle/areatransitions/grimtangletransitiondown_02.tmd, a tile's
    objects (GameServer.Data AreaObjects.Poe2QuestTiles);
  - ExecutionerFemaleNPC (Leitis in Ogham Village): Woods/Village/Huts/villagearena_02.tmd, a tile's objects;
  - 1_6 SummonAlly (the Grim Tangle's summon point): a room line;
  - Metadata/NPC/Four_Act1/UnaGrimTangleSummon (NPCs row 288, Una with "Fey Spirits" ...): no level line; the server
    summons her at the SummonAlly. Created under the NPCs Id, as the Tree's Una below (her .ot's on_state_sing_1 names
    it: PlayTextAudio( UnaNewAfterSinging, 'Metadata/NPC/Four_Act1/UnaGrimTangleSummon' )), with the components of
    Metadata/Monsters/NPC/UnaGrimTangleSummon.ot (her Metadata column); before, she was created under the .ot path,
    which no NPCs row has as its Id, so the client had no options to offer;
  - 1_4 SummonAlly (the Tree of Souls' "Summon Una" point, ControllerObjectDisplayTextSummonUna): a room line of
    1_4/Rooms/tree_of_souls.arm (the G1_4 capture: (1255, 539), model player_portal/rig.ao). Its .ot preloads
    Metadata/NPC/Four_Act1/UnaTreeSummon and its MinimapIcon hides with UnaSummonAllySummoned;
  - Metadata/NPC/Four_Act1/UnaTreeSummon (NPCs row 286, Una with "The Hooded One", "Gather the Runes" ...): no level
    line; the server summons her at that point. Created under the NPCs Id (the client keys her dialogue on it, and her
    .ot's scripts name it: PlayTextAudio( …, 'Metadata/NPC/Four_Act1/UnaTreeSummon' )) with the components of the .ot
    her Metadata column names (Metadata/Monsters/NPC/UnaTreeSummon.ot; server_objects.ot_of). Her shared timer
    (stabthetree) is written as StateMachine's u32 + u8 (client reader 0x141e3ee40; "sharedTimers");
  - 1_11 SummonFinn, 1_12 SummonFinn, 1_12 SummonFinnBoss (the "Summon Finn" points, display_text
    ControllerObjectDisplayTextSummonFinn, model player_portal/rig.ao): room lines of the ritual rooms, each beside its
    ritual altar (1_11 ritual_01..05.arm, which tags it "finn_summon"; 1_12 ritual_N_0M.arm; the boss point in
    arena_bloodsparrow.arm beside CanopyBossRitualAltar). Their .ot preloads the Finn they bring;
  - Metadata/NPC/Four_Act1/FinnHuntingGrounds and FinnCanopy (NPCs rows 292, 293; NPCTalk 208-209 and 210-212): no
    level line; the server summons each at its point (Poe2QuestObjects.Summons);
  - QuestObjects/Four_Act1/GrimTangleRootsBlocking (the Grim Tangle's roots blocker: Positioned object_size 6, blocking,
    unblock_quest_flag GrimTangleRootsUnblocked, model Tools/Blocker_Proj_1_1_01.ao): four room lines of
    1_6/Rooms/entrance_1.arm, by the area's waypoint and SummonAlly. The Grim Tangle Una's "Fey Spirits" (NPCTalk 162)
    sets the flag (triggerer.Delay( 8.0, {SetQuestFlag(GrimTangleRootsUnblocked);}));
  - 1_7 GraveyardArenaDoorBlocker (the memorial gate's blockers: object_size 6, blocking, unblock_quest_flag_all
    GraveyardKeysUsed) and 1_7 GraveyardArenaExitDoor (the arena's exit door: object_size 3, blocking,
    unblock_quest_flag_all BitterGuyDestroyed; Transitionable: create_transitioned idle_open, on_transition open): room
    lines of the Cemetery's arena;
  - 1_4 HoodedMentorController (Positioned, Transitionable, an empty StateMachine; server_only): the object the fallen
    Hooded One's Preload names. No room line places it; the server spawns it by him and links them (S→C 0x304,
    Poe2MentorController).
  - QuestObjects/Four_Act2/WaterGoddess_BurnInteract ("Ignite the Goddess", Act 2, used only with
    Game_POE2_LATER_ACTS=1): a room line of 2_4_2/Rooms/Unique/boss_01.arm, on the Water Goddess in the Buried Shrines.
    WaterGoddess_Fire (the Everburning Cinders), which her options' script names, is placed by no generated level.
  Each row gets "blocking" (Positioned object_size and its quest-flag keys) when the type blocks.
- CLIENT_MADE below, with "clientMade": blockers the client makes itself (BaseEvents no_serialise, not server_only). The
  Gateway never sends them; it stops its own walk where they close the way (Poe2QuestBlocking.Held). Used only with
  Game_POE2_LATER_ACTS=1:
  - 2_town CaravanBlocker (block_quest_flag CaravanStopping), CaravanBlocker2 (unblock_quest_flag A2PerennialKingSlain) and
    CaravanUnblocker (block_quest_flag_all Visited-G3_1), object_size 10: room lines of 2_town's town_Worship.arm, all at
    (386, 351) across the caravan's side ramp, the way down to the Hooded One's reveal.
  The quest chests (Una/Lutebox and 1_13_2 BlacksmithChest: named points of 1_13_1's Road/feature_una_quest_01.arm and
  1_13's Unique/blacksmith.arm, "x y angle type" lines after the room's -1) are Chests rows, which chests.py writes to
  data/poe2/chests.json with their models; the Gateway takes them from there.
- The components: ot_components.py's merge of the .ot chain, as server_objects.py, up to the client's "read" count. Preload
  is kept: it carries no creation data, and the 1.0 client gives it a component index (0.5.5's builds none; the server
  leaves it out of the indexes there, MonsterObjectPoe2.NotBuilt).
- "talk": an NPC's NPCTalk rows, by the NPCs row whose Id or Metadata is the type (UnaGrimTangleSummon's row Id is
  Metadata/NPC/Four_Act1/UnaGrimTangleSummon, its Metadata the Monsters/NPC type); each option as server_objects.py's
  talk_option writes it ("sets", "voiced").

Left out, with the reason printed: the ritual altars (Buffs and Life components, which no server object writes), Lachlann
(Monsters/NPC/BitterGuy: a monster with NPC, Transitionable, SectorEvents and a shared timer) and the memorial gate
(1_7 GraveyardArenaDoor: no room line, point or tile object of build 26744644 places it).
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, os.path.dirname(HERE))
sys.path.insert(0, HERE)
BUNDLES = sys.argv[1] if len(sys.argv) > 1 else os.environ.get("POE2_BUNDLES")
sys.argv = sys.argv[:1] + ([BUNDLES] if BUNDLES else [])
import dat  # noqa: E402
import ot_components  # noqa: E402
import monster_varieties  # noqa: E402
from server_objects import ot_candidates, ot_of, talk_option  # noqa: E402

# QUEST_OBJECTS_OUT writes elsewhere (to compare a new output with the one in data/poe2 first).
OUT = os.environ.get("QUEST_OBJECTS_OUT") or os.path.join(REPO, "data", "poe2", "quest-objects.json")
TYPES = [
    "Metadata/Terrain/Gallows/Act1/1_town_ExileEncampment/Objects/CraftingBenchEzomyte",
    "Metadata/Terrain/Gallows/Act1/1_5/Objects/QuestChestBase",
    "Metadata/Terrain/Gallows/Act1/1_4/Objects/TreeOfSoulsNailStake1",
    "Metadata/Terrain/Gallows/Act1/1_4/Objects/TreeOfSoulsNailStake2",
    "Metadata/Terrain/Gallows/Act1/1_4/Objects/TreeOfSoulsNailStake3",
    "Metadata/Terrain/Gallows/Act1/1_6/Objects/SummonAlly",
    "Metadata/NPC/Four_Act1/UnaGrimTangleSummon",
    "Metadata/NPC/Four_Act1/ExecutionerFemaleNPC",
    "Metadata/Terrain/Gallows/Act1/1_4/Objects/SummonAlly",
    "Metadata/NPC/Four_Act1/UnaTreeSummon",
    "Metadata/Terrain/Gallows/Act1/1_11/Objects/SummonFinn",
    "Metadata/Terrain/Gallows/Act1/1_12/Objects/SummonFinn",
    "Metadata/Terrain/Gallows/Act1/1_12/Objects/SummonFinnBoss",
    "Metadata/NPC/Four_Act1/FinnHuntingGrounds",
    "Metadata/NPC/Four_Act1/FinnCanopy",
    "Metadata/QuestObjects/Four_Act1/GrimTangleRootsBlocking",
    "Metadata/Terrain/Gallows/Act1/1_7/Objects/GraveyardArenaDoorBlocker",
    "Metadata/Terrain/Gallows/Act1/1_7/Objects/GraveyardArenaExitDoor",
    "Metadata/Terrain/Gallows/Act1/1_4/Objects/HoodedMentorController",
    "Metadata/QuestObjects/Four_Act2/WaterGoddess_BurnInteract",
]
CLIENT_MADE = [
    "Metadata/Terrain/Gallows/Act2/2_town/Objects/CaravanBlocker",
    "Metadata/Terrain/Gallows/Act2/2_town/Objects/CaravanBlocker2",
    "Metadata/Terrain/Gallows/Act2/2_town/Objects/CaravanUnblocker",
]
BLOCK_KEYS = ("block_quest_flag", "unblock_quest_flag", "block_quest_flag_all", "unblock_quest_flag_all")
LEFT_OUT = {
    "Metadata/Terrain/Gallows/Act1/1_12/Objects/CanopyRitualAltar": "Buffs and Life components",
    "Metadata/Terrain/Gallows/Act1/1_12/Objects/CanopyBossRitualAltar": "Buffs and Life components",
    "Metadata/Terrain/Gallows/Act1/1_11/Objects/HuntingGroundsRitualAltar": "Buffs and Life components",
    "Metadata/Monsters/NPC/BitterGuy": "a monster (Actor, Monster, Inventories, SectorEvents) with a shared timer",
    "Metadata/Terrain/Gallows/Act1/1_7/Objects/GraveyardArenaDoor": "nothing in build 26744644 places it",
}
WRITABLE = {"Positioned", "BaseEvents", "Animated", "InteractionAction", "NPC", "MinimapIcon", "Stats", "Pathfinding",
            "Transitionable", "StateMachine", "Functions", "ControlZone", "Preload"}


def blocking_of(positioned):
    """Positioned's quest-flag blocking (the client applies it to its own walk; the server's estimate follows it), or None."""
    if str(positioned.get("blocking", "false")).lower() != "true" or not any(k in positioned for k in BLOCK_KEYS):
        return None
    return {"size": int(positioned.get("object_size", 0)), **{k: positioned[k] for k in BLOCK_KEYS if k in positioned}}


def client_made(types, files):
    """The rows of blockers the client makes itself. A type that the server would have to send, or that blocks nothing, is
    left out: holding it closed without the client doing the same would only pull the two walks apart."""
    rows = []
    for t in types:
        m = ot_components.merge(t, files, {})
        events, blocking = m["base_events"], blocking_of(m["positioned"])
        why = (f".ot missing for {', '.join(m['missing'])}" if m["missing"]
               else "not made by the client" if events.get("no_serialise") != "true" or events.get("server_only") == "true"
               else "no quest-flag blocking" if blocking is None else None)
        if why:
            print(f"{t}: left out ({why})", file=sys.stderr)
            continue
        rows.append({"id": t, "components": m["components"][:m["read"]], "clientMade": True, "blocking": blocking})
        print(f"{t}: made by the client, {blocking}", file=sys.stderr)
    return rows


def main():
    npcs = dat.table("NPCs")
    npc_ids = {r["Id"]: i for i, r in enumerate(npcs)}
    files = monster_varieties.load(sorted(set(ot_candidates(npcs, npc_ids, TYPES)) | set(LEFT_OUT) | set(CLIENT_MADE)))
    ots = {t: ot_of(npcs, npc_ids, t, files) for t in TYPES}
    npc_rows = {}
    for i, r in enumerate(npcs):
        for key in (r["Id"], r.get("Metadata")):
            if key:
                npc_rows.setdefault(key, i)
    categories = [r["Id"] for r in dat.table("NPCTalkCategory")]
    flag_ids = [r["Id"] for r in dat.table("QuestFlags")]
    offer_ids = [r["Id"] for r in dat.table("QuestRewardOffers")]

    talk = {}
    for r in dat.table("NPCTalk"):
        if r["NPCKey"] is not None and r["Category"] is not None:
            talk.setdefault(r["NPCKey"], []).append(talk_option(r, categories, flag_ids, offer_ids))
    for t, why in LEFT_OUT.items():
        print(f"{t}: left out ({why})", file=sys.stderr)
    rows = []
    for t in TYPES:
        m = ot_components.merge(ots[t], files, {})
        if m["missing"]:
            print(f"{t}: .ot missing for {', '.join(m['missing'])}", file=sys.stderr)
            continue
        components = m["components"][:m["read"]]
        unknown = [c for c in components if c not in WRITABLE]
        if unknown:
            print(f"{t}: left out (components {unknown})", file=sys.stderr)
            continue
        row = npc_rows.get(t)
        rows.append({"id": t, "components": components, "model": m["animated_object"],
                     "sharedStates": m["shared_states"], "questFlagStates": m["quest_flag_states"],
                     "talk": talk.get(row, []) if "NPC" in components else [], "npcRow": row if "NPC" in components else None})
        if m["shared_timers"]:
            # define_shared_timer entries: StateMachine's data carries a u32 + u8 per timer after the states (the client
            # throws unless the counts match the type; reader 0x141e3ee40, InstanceEntities.StateMachineData).
            rows[-1]["sharedTimers"] = len(m["shared_timers"])
        if ots[t] != t:
            rows[-1]["ot"] = ots[t]
        if blocking := blocking_of(m["positioned"]):
            rows[-1]["blocking"] = blocking
        print(f"{t}: {', '.join(components)}", file=sys.stderr)
    rows += client_made(CLIENT_MADE, files)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write("[\n" + ",\n".join(" " + json.dumps(r, separators=(",", ":")) for r in rows) + "\n]\n")
    print(f"{len(rows)} types -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
