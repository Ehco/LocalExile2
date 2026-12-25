"""Self-check of gems.py's level requirement on hand-made rows (no game files needed).

    python scripts/re/poe2/test_gems.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gems  # noqa: E402


class SupportTest(unittest.TestCase):
    def test_fork_penalty_is_not_an_unconditional_damage_multiplier(self):
        names = ["support_fork_forked_projectile_damage_+%_final", "support_test_damage_+%_final"]
        sets = [{"ConstantStats": [0, 1], "ConstantStatsValues": [-30, 20]}]
        self.assertEqual(20, gems.support(sets, names, 0, {"CostMultiplier": 110})["more"])


class AttackTimeTest(unittest.TestCase):
    def test_per_level_attack_time_keeps_the_speed_multiplier(self):
        row = {"AttackSpeedMultiplier": -20, "_23": 1000}
        level, _ = gems.attack_skill({}, None, row, [], {})
        self.assertEqual({"speed": -20, "attackMs": 1000}, level)

    def test_zero_or_missing_attack_time_leaves_the_stat_set_in_effect(self):
        for extra in ({}, {"_23": 0}):
            level, _ = gems.attack_skill({}, None, {"AttackSpeedMultiplier": 0, **extra}, [], {})
            self.assertNotIn("attackMs", level)


class RequiredLevelsTest(unittest.TestCase):
    def test_the_progressions_level_wins_and_the_effects_fills_in_where_it_is_zero(self):
        self.assertEqual([[1, 1], [2, 3], [3, 6]], gems.required_levels({3: 6, 1: 0, 2: 3}, {1: 1.0, 2: 9.0, 3: 9.0}))

    def test_a_single_level_gem_takes_the_whole_part_of_its_effects_level(self):
        self.assertEqual([[1, 65]], gems.required_levels({1: 0}, {1: 65.9}))

    def test_a_fixed_level_gem_has_only_its_own_level(self):
        self.assertEqual([[8, 26]], gems.required_levels({8: 26}, {1: 1.0}))

    def test_a_level_without_a_row_needs_nothing(self):
        self.assertEqual([[1, 0]], gems.required_levels({1: 0}, {}))
        self.assertEqual([], gems.required_levels({}, {1: 5.0}))


class InherentGoldTest(unittest.TestCase):
    def test_prices_are_listed_by_skill_level(self):
        rows = [{"Skill": 7, "Level": 2, "Price": 52}, {"Skill": 7, "Level": 1, "Price": 28}, {"Skill": 9, "Level": 1, "Price": 40}]
        self.assertEqual({7: [28, 52], 9: [40]}, gems.inherent_gold(rows))

    def test_a_missing_level_is_refused(self):
        with self.assertRaises(ValueError):
            gems.inherent_gold([{"Skill": 7, "Level": 1, "Price": 28}, {"Skill": 7, "Level": 3, "Price": 99}])


if __name__ == "__main__":
    unittest.main()
