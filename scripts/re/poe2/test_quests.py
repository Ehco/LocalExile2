"""Self-check of quests.py's permanent rewards on hand-made rows (no game files needed).

    python scripts/re/poe2/test_quests.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")
"""
import os
import sys
import unittest
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import quests  # noqa: E402

FLAGS = ["CroneDropUsed", "UnaSkillBookUsed", "MedallionsUsedMaster", "MedallionSerpentActive", "MedallionHyenaActive",
         "SnakeLadyPotionUsedMaster", "SnakeLadyPotionUsed1", "SnakeLadyPotionHeld", "CroneDropHeld", "BloodMinionsUnlocked"]
STATS = ["base_cold_damage_resistance_%", "number_of_broken_faces", "num_charm_slots", "charm_duration_+%", "stun_threshold_+%"]


def static(flag, points=0, weapon_set=0, stats=(), values=()):
    return {"QuestFlag": FLAGS.index(flag), "_1": points, "_7": weapon_set, "RewardStats": list(stats), "RewardStatsValues": list(values)}


def passive(name, flag, *stats):
    row = {"Id": name, "QuestFlag": FLAGS.index(flag), "Stats": [s for s, _ in stats]}
    row.update({f"Stat{i}Value": stats[i - 1][1] if i <= len(stats) else 0 for i in range(1, 8)})
    return row


def item(base, held, used, own=None):
    return {"BaseItemType": base, "TriggeredQuestFlag": FLAGS.index(held), "QuestComplete": FLAGS.index(used), "Script": "skill_book",
            "QuestFlagUsed": FLAGS.index(own) if own else None}


TABLES = {
    "Stats": [{"Id": s} for s in STATS],
    "QuestStaticRewards": [static("CroneDropUsed", stats=[1], values=[1]), static("UnaSkillBookUsed", 2, 2)],
    "PassiveSkills": [
        passive("QuestFlagRewardPassiveCroneDropUsed", "CroneDropUsed", (0, 10)),
        passive("QuestFlagRewardPassiveMedallion", "MedallionsUsedMaster"),
        passive("QuestFlagRewardPassiveMedallionSerpentActive____", "MedallionsUsedMaster", (2, 1)),
        passive("QuestFlagRewardPassiveMedallionHyenaActive", "MedallionsUsedMaster", (3, 30), (2, 1)),
        passive("QuestFlagRewardPassiveSnakeLadyPotionUsed1", "SnakeLadyPotionUsed1", (4, 25)),
        passive("AscendancyWitch2Small10", "BloodMinionsUnlocked", (4, 15)),
    ],
    "BaseItemTypes": [{"Id": "CroneDrop"}, {"Id": "SnakeLadyPotionConsumable"}],
    "QuestItems": [item(0, "CroneDropHeld", "CroneDropUsed"),
                   item(1, "SnakeLadyPotionHeld", "SnakeLadyPotionUsedMaster", "SnakeLadyPotionUsed1")],
}


class PermanentRewards(unittest.TestCase):
    def test_the_hidden_passives_give_their_flags_stats(self):
        with mock.patch.object(quests.dat, "table", TABLES.__getitem__):
            rewards = quests.passive_rewards(FLAGS)
        self.assertEqual([["number_of_broken_faces", 2, 1], ["base_cold_damage_resistance_%", 1, 10]], rewards["CroneDropUsed"]["stats"])
        self.assertEqual({"points": 2, "weaponSet": 2, "stats": []}, rewards["UnaSkillBookUsed"])
        self.assertEqual([["stun_threshold_+%", 5, 25]], rewards["SnakeLadyPotionUsed1"]["stats"])

    def test_both_relics_name_the_shared_flag_and_are_told_apart_by_their_ids(self):
        with mock.patch.object(quests.dat, "table", TABLES.__getitem__):
            rewards = quests.passive_rewards(FLAGS)
        self.assertNotIn("MedallionsUsedMaster", rewards)
        self.assertEqual([["num_charm_slots", 3, 1]], rewards["MedallionSerpentActive"]["stats"])
        self.assertEqual([["charm_duration_+%", 4, 30], ["num_charm_slots", 3, 1]], rewards["MedallionHyenaActive"]["stats"])

    def test_an_ascendancy_node_behind_a_flag_is_no_reward(self):
        with mock.patch.object(quests.dat, "table", TABLES.__getitem__):
            self.assertNotIn("BloodMinionsUnlocked", quests.passive_rewards(FLAGS))

    def test_an_item_of_a_choice_names_its_own_flag(self):
        with mock.patch.object(quests.dat, "table", TABLES.__getitem__):
            items = quests.quest_items(FLAGS)
        self.assertNotIn("choice", items["CroneDrop"])
        self.assertEqual("SnakeLadyPotionUsed1", items["SnakeLadyPotionConsumable"]["choice"])


if __name__ == "__main__":
    unittest.main()
