"""Self-check of server_objects.py's NPC rules on hand-made NPCs rows (no game files needed).

    python scripts/re/poe2/test_server_objects.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")

The rows are build 26744644's (scripts/re/poe2/dat.py NPCs 283-301), cut down to the columns the rules read.
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import server_objects as so  # noqa: E402

NPCS = [
    {"Id": "Metadata/NPC/Four_Act1/HoodedMentor", "Metadata": "", "_10": None},                       # 279
    {"Id": "Metadata/NPC/Four_Act1/HoodedMentorAfterIronCount", "Metadata": "", "_10": 0},            # 280
    {"Id": "Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree",                                       # 300
     "Metadata": "Metadata/NPC/Four_Act1/HoodedMentorOldForestInTree", "_10": None},
    {"Id": "Metadata/NPC/Four_Act1/UnaTreeSummonKneeling",                                             # 287
     "Metadata": "Metadata/Monsters/NPC/UnaTreeSummonKneeling", "_10": None},
    {"Id": "Metadata/NPC/Four_Act2/MarakethMatriarchWalk",                                             # build 27491293: 335
     "Metadata": "Metadata/NPC/Four_Act2/MarakethMatriarchCouncil", "_10": None},
]
ROWS = {r["Id"]: i for i, r in enumerate(NPCS)}
TALK = {0: [{"index": 0, "category": "Gossip"}], 3: [{"index": 4, "category": "Quests"}]}


class NpcRules(unittest.TestCase):
    def test_an_npcs_id_is_built_from_its_own_ot_else_from_its_metadatas(self):
        una, una_ot = "Metadata/NPC/Four_Act1/UnaTreeSummonKneeling", "Metadata/Monsters/NPC/UnaTreeSummonKneeling"
        walk, council = "Metadata/NPC/Four_Act2/MarakethMatriarchWalk", "Metadata/NPC/Four_Act2/MarakethMatriarchCouncil"
        hooded, stash = "Metadata/NPC/Four_Act1/HoodedMentor", "Metadata/MiscellaneousObjects/Stash"
        self.assertEqual(sorted([una, una_ot, walk, council, hooded, stash]),
                         so.ot_candidates(NPCS, ROWS, [una, walk, hooded, stash]))
        files = dict.fromkeys([una_ot, walk, council, hooded, stash], {})   # the game has no .ot under Una's Id
        self.assertEqual(una_ot, so.ot_of(NPCS, ROWS, una, files))
        self.assertEqual(walk, so.ot_of(NPCS, ROWS, walk, files))
        self.assertEqual(hooded, so.ot_of(NPCS, ROWS, hooded, files))
        self.assertEqual(stash, so.ot_of(NPCS, ROWS, stash, files))
        # Neither file: the row's name (then reported as missing), never a type the row does not name.
        self.assertEqual(council, so.ot_of(NPCS, ROWS, walk, {}))
        self.assertEqual(hooded, so.ot_of(NPCS, ROWS, hooded, {}))

    def test_options_are_the_rows_own_else_its_base_columns_else_none(self):
        self.assertEqual({"talkFrom": "Metadata/NPC/Four_Act1/HoodedMentor"}, so.talk_fields(NPCS, 0, TALK))
        self.assertEqual({"talk": TALK[0], "talkFrom": "Metadata/NPC/Four_Act1/HoodedMentor"}, so.talk_fields(NPCS, 1, TALK))
        # The Hooded One in the Grelwood's tree: no rows, no base. A name prefix would have given him the camp's options.
        self.assertEqual({"talkFrom": None}, so.talk_fields(NPCS, 2, TALK))
        self.assertEqual({"talkFrom": "Metadata/NPC/Four_Act1/UnaTreeSummonKneeling"}, so.talk_fields(NPCS, 3, TALK))

    def test_the_generation_lists_room_lines_tile_npcs_and_the_tile_sets_npcs(self):
        # `lg.ps1 poe2 objects` lines as Poe2.cs prints them (Root Hollow, seed 1, 2026-12-01).
        out = ("== G1_10\n"
               "   2 Metadata/MiscellaneousObjects/Checkpoint first (500, 400)\n"
               "   quest tile Metadata/Terrain/Gallows/Act1/1_4/Objects/TreeOfSoulsNailStake1 (1260, 632)\n"
               "   tile npc Metadata/NPC/Four_Act1/GrimTangleGlyph1 (849, 846)\n"
               "   tileset npc Metadata/NPC/Four_Act1/GrimTangleGlyph3\n")
        self.assertEqual({"Metadata/MiscellaneousObjects/Checkpoint", "Metadata/NPC/Four_Act1/GrimTangleGlyph1",
                          "Metadata/NPC/Four_Act1/GrimTangleGlyph3"}, so.objects_types(out))

    def test_a_monster_shaped_npc_has_its_monster_varieties_row(self):
        # Hand-made MonsterVarieties rows (the columns read); in build 26744644 Lachlann's NPCs Id is row 198's Id.
        rows = [{"Id": "Metadata/Monsters/Other", "LifeMultiplier": 150}, {"Id": "Metadata/Monsters/NPC/BitterGuy", "LifeMultiplier": 100}]
        varieties = so.monster_rows(rows)
        self.assertEqual({"row": 1, "lifeMultiplier": 100}, varieties["Metadata/Monsters/NPC/BitterGuy"])
        self.assertNotIn("Metadata/NPC/Four_Act1/Finn", varieties)

    def test_base_events_start_flag_is_read_from_the_server_part_of_the_chain(self):
        # FarrowTreeOfSoulsSummon.ot's BaseEvents (build 26744644), cut down; the fallen Hooded One's has none.
        import ot_components
        farrow = ot_components.parse('version 3\nextends "nothing"\nBaseEvents\n{\n\tserver_only = true\n\n'
                                     '\tserialisation_start_flag = "ExpeditionQuestCatacombsUnlocked"\n}\nPreload\n{\n}\n')
        fallen = ot_components.parse('version 3\nextends "nothing"\nBaseEvents\n{\n}\nPreload\n{\n}\n')
        files = {"F": farrow, "H": fallen}
        self.assertEqual("ExpeditionQuestCatacombsUnlocked",
                         ot_components.merge("F", files, {})["base_events"].get("serialisation_start_flag"))
        self.assertIsNone(ot_components.merge("H", files, {})["base_events"].get("serialisation_start_flag"))

    def test_an_option_names_its_other_flags_and_whether_it_is_voiced(self):
        # NPCTalk 208 (Finn in the Hunting Grounds, "Ominous Altars"), cut to the columns read; QuestFlags rows renumbered.
        flags = ["NEVER_SET", "CanopyQuestReceived", "FinnHuntingGroundIntroduced"]
        row = {"_1": None, "_3": [], "_4": [1], "_5": [2, 1], "QuestFlags1": [2], "QuestFlag2": 2, "Category": 0,
               "Script": "triggerer.FinishNPCChat(); SetStateTo(depart, 1);", "NPCTextAudioKeys": [7638],
               "QuestRewardOffersKey": None}
        option = so.talk_option(row, ["Quests"], flags, [])
        self.assertEqual(["CanopyQuestReceived"], option["sets"])
        self.assertTrue(option["voiced"])
        self.assertEqual(("FinnHuntingGroundIntroduced", ["FinnHuntingGroundIntroduced"]), (option["finish"], option["start"]))
        # A story glyph: start and finish NEVER_SET, its Read flag only in _5; no NPCTextAudio, no "voiced".
        glyph = dict(row, _4=[], _5=[1], QuestFlags1=[0], QuestFlag2=0, Script="", NPCTextAudioKeys=[])
        option = so.talk_option(glyph, ["Gossip"], flags, [])
        self.assertEqual((None, [], ["CanopyQuestReceived"]), (option["finish"], option["start"], option["sets"]))
        self.assertNotIn("voiced", option)


if __name__ == "__main__":
    unittest.main()
