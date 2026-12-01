"""Writes data/poe2/server-objects.json: the PoE2 server objects other than exits and monsters that the area captures
place (NPCs, the waypoint, the stash, ...), with the components the client deserializes for them and the quest flags
that drive their shared states (PORTING-POE2.md, wave 27).

    python scripts/re/poe2/server_objects.py ["G:/SteamLibrary/steamapps/common/Path of Exile 2/Bundles2"]

- The types: every type in data/walkability/*.objects.json (scripts/walkmaps/poe2_walkmap.py) under Metadata/NPC/ or
  Metadata/MiscellaneousObjects/ whose components include InteractionAction (NPCs, the waypoint, the stash, the well),
  except the exits (AreaTransition*, written by AreaTransitionObjectPoe2). The others are the client's own: live, an
  unknown type (DogTrader_Entrance, which extends "nothing") crashed the client on its 0x2f7 (type lookup 0x141693840
  found nothing), and the townspeople extend Doodad.
- The components: ot_components.py's merge of the .ot chain (Positioned first, then the sections parent-first; client
  blocks are not deserialized), as for the monsters (monster_varieties.py).
- The StateMachine's shared states with their .ot defaults, and PoE2's per_player_quest_flag_state_<state>_<value> =
  "Flag" rules: the server sets the state to the value when the player has the flag (Renly's "visible" goes to 0 with
  IronCountKilled, the injured Hooded One's to 1 with TreeOfSoulsMentorReleased).
- An NPCs row's Id is built from the .ot its Metadata column names (ot_of: the client's object-type register), and
  "ot" says which when it is not the Id's own (the Grelwood's kneeling Una).
- The NPC's dialogue options, one per NPCTalk row of the NPCs row with the type's Id, or of its base row (NPCs column
  _10) when it has none of its own; "talkFrom" names the row they are keyed on (null: no options). Each: index (what C→S 0xa1 sends),
  category (NPCTalkCategory Id: BuyItems opens the buy window), requires / excludes (the QuestFlags Ids of columns _3 /
  _4, PoE1's QuestFlag1 / QuestFlag2: the client offers the option when the player has all of the first and none of the
  second), start (QuestFlags1, set when the option is picked), finish (QuestFlag2, set after its talk; NEVER_SET is
  none) and the row's Script (SetQuestFlag(...) sets more flags; triggerer.FinishNPCChat() ends the dialogue at once).
  A QuestReward option also has "offer": its QuestRewardOffersKey's Id (Una's UnaLute, the Book of Specialisation;
  quests.json "rewardOffers" has the items; wave 50).

Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import glob
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, os.path.dirname(HERE))
sys.path.insert(0, HERE)
BUNDLES = sys.argv[1] if len(sys.argv) > 1 else None
sys.argv = sys.argv[:1] + ([BUNDLES] if BUNDLES else [])
import dat  # noqa: E402
import ot_components  # noqa: E402
import monster_varieties  # noqa: E402  (fetch and load of .ot chains from the Steam bundles)

OUT = os.path.join(REPO, "data", "poe2", "server-objects.json")
LATER_OUT = os.path.join(REPO, "data", "poe2", "server-objects-later.json")
PREFIXES = ("Metadata/NPC/", "Metadata/MiscellaneousObjects/")
# Written elsewhere: the exits and their arrival markers.
SKIP = ("Metadata/MiscellaneousObjects/AreaTransition",)


def main():
    placed = sorted({o["type"] for f in glob.glob(os.path.join(REPO, "data", "walkability", "*.objects.json"))
                     for o in json.load(open(f, encoding="utf-8"))
                     if o["type"].startswith(PREFIXES) and not o["type"].startswith(SKIP)})
    # POE2_EXTRA_OBJECTS=<file> (wave 90, opt-in: the default output is unchanged): more types, one "Metadata/…" token per
    # line, as `lg.ps1 poe2 objects <area>` prints them for the generated areas past Act 1 (their NPCs and waypoints).
    # Wave 99: the result then goes to data/poe2/server-objects-later.json (POE2_OBJECTS_OUT overrides), which the
    # Gateway reads only with Game_POE2_LATER_ACTS=1, so server-objects.json (Act 1, live-checked) stays as it is.
    later = bool(os.environ.get("POE2_EXTRA_OBJECTS"))
    out = os.environ.get("POE2_OBJECTS_OUT") or (LATER_OUT if later else OUT)
    if later:
        extra = {w for line in open(os.environ["POE2_EXTRA_OBJECTS"], encoding="utf-8") for w in line.split()
                 if w.startswith(PREFIXES) and not w.startswith(SKIP)}
        placed = sorted(set(placed) | extra)
    npcs = dat.table("NPCs")
    npc_rows = {r["Id"]: i for i, r in enumerate(npcs)}
    files = monster_varieties.load(sorted(set(placed) | {ot_of(npcs, npc_rows, t) for t in placed}))
    categories = [r["Id"] for r in dat.table("NPCTalkCategory")]
    flag_ids = [r["Id"] for r in dat.table("QuestFlags")]
    offer_ids = [r["Id"] for r in dat.table("QuestRewardOffers")]
    shops = npc_shops() if later else []

    def flags(v):
        return [flag_ids[i] for i in (v if isinstance(v, list) else [v] if v is not None else [])]

    talk = {}
    for r in dat.table("NPCTalk"):
        if r["NPCKey"] is not None and r["Category"] is not None:
            finish = flag_ids[r["QuestFlag2"]] if r["QuestFlag2"] is not None else None
            option = {
                "index": r["_1"] or 0, "category": categories[r["Category"]], "requires": flags(r["_3"]),
                # NEVER_SET is the table's "no flag" (the story glyphs' QuestFlags1, the finish column's): never set.
                "excludes": flags(r["_4"]), "start": [f for f in flags(r["QuestFlags1"]) if f != "NEVER_SET"],
                "finish": None if finish == "NEVER_SET" else finish, "script": r["Script"] or ""}
            if r["QuestRewardOffersKey"] is not None:
                option["offer"] = offer_ids[r["QuestRewardOffersKey"]]
            talk.setdefault(r["NPCKey"], []).append(option)
    rows = []
    for t in placed:
        ot = ot_of(npcs, npc_rows, t)
        m = ot_components.merge(ot, files, {})
        if m["missing"]:
            print(f"{t}: .ot missing for {', '.join(m['missing'])}", file=sys.stderr)
            continue
        if "InteractionAction" not in m["components"][:m["read"]]:
            continue
        if m["shared_timers"]:
            print(f"{t}: shared timers {m['shared_timers']} not written", file=sys.stderr)
            continue
        rows.append({"id": t, "components": m["components"][:m["read"]], "model": m["animated_object"],
                     "sharedStates": m["shared_states"], "questFlagStates": m["quest_flag_states"],
                     "talk": talk.get(npc_rows.get(t), []), "npcRow": npc_rows.get(t)})
        if ot != t:
            rows[-1]["ot"] = ot
        if t in npc_rows:
            rows[-1].update(talk_fields(npcs, npc_rows[t], talk))
        if later and t in npc_rows:
            rows[-1].update(later_fields(npcs, npc_rows[t], talk, shops))
        print(f"{t}: {', '.join(rows[-1]['components'])}", file=sys.stderr)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        f.write("[\n" + ",\n".join(" " + json.dumps(r, separators=(",", ":")) for r in rows) + "\n]\n")
    print(f"{len(rows)} types -> {out}", file=sys.stderr)


def npc_shops():
    """NPCs ShopSet row -> (NPCShops Id, NPCShop row): NPCs +ShopSet -> NPCShops (Id, _1, Shop) -> NPCShop, the row the
    buy window names (0xaf). Renly ShopSet 10 -> NPCShops G1_weapons -> NPCShop 12 G1_Weapons, as wave 71's constant;
    Shambrin 13 -> G2_Weapons 15, Zarka 14 -> G2_Magic 16, Risu 15 -> G2_Gamble 17, Oswald / Servi / Alva -> G3_*
    18-20, Act 4's Rog 19 -> G4_Magic 22, Dannig 20 -> G4_Weapons 21, Tujen 21 -> G4_Gamble 23, the interludes' three
    28-30 -> G6_Weapons / G6_Magic / G6_Gamble 27-29 (wave 99)."""
    return [(r["Id"], r["Shop"]) for r in dat.table("NPCShops")]


def ot_of(npcs, npc_rows, type_id):
    """The .ot an NPCs row's Id is created from: the row's Metadata column when set, else the Id itself. The client's
    object-type register files every NPCs row under its Id on the .ot its Metadata names (row +0x10; PoE1's
    Agents/docs/protocol/17-npcs.md "Types without an .ot", PoE2's GameObjectRegister 0x141e83130, PORTING-POE2.md wave
    68), so a room may place an Id with no .ot of its own: the Grelwood's Metadata/NPC/Four_Act1/UnaTreeSummonKneeling
    is Metadata/Monsters/NPC/UnaTreeSummonKneeling.ot, G1_2's ClearfellPosting3 Metadata/NPC/Info/StoryGlyphBase.ot.
    The object keeps the Id (its 0x2f7 type, the row the client takes the dialogue from)."""
    row = npc_rows.get(type_id)
    return (npcs[row]["Metadata"] or type_id) if row is not None else type_id


def talk_fields(npcs, row, talk):
    """The NPC's dialogue options: its own NPCTalk rows, else its base NPC's (NPCs column _10: RenlyIntro -> Renly,
    RisuCaravan -> RisuCouncil), else none. "talkFrom" names the NPCs Id the options are keyed on, null for none: the
    client offers no option for the Grelwood's Hooded One in the tree (row 300, no rows and no base; live 2026-12-01),
    where a type-name prefix rule gave him the camp Hooded One's."""
    if talk.get(row):
        return {"talkFrom": npcs[row]["Id"]}
    base = npcs[row]["_10"]
    if base is not None and talk.get(base):
        return {"talk": talk[base], "talkFrom": npcs[base]["Id"]}
    return {"talkFrom": None}


def later_fields(npcs, row, talk, shops):
    """Wave 99, the later-act file only: the NPC's shop ({"shop": NPCShops Id, "shopRow": NPCShop row})."""
    r, fields = npcs[row], {}
    if r["ShopSet"] is not None and 0 <= r["ShopSet"] < len(shops):
        fields["shop"], fields["shopRow"] = shops[r["ShopSet"]]
    return fields


if __name__ == "__main__":
    main()
