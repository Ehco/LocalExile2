"""Self-check of gems.py's level requirement on hand-made rows (no game files needed).

    python scripts/re/poe2/test_gems.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gems  # noqa: E402


class SupportRecordTests(unittest.TestCase):
    def test_only_known_record_keys_use_the_order_of_the_supplied_build(self):
        pin = "virtual_pinned_art_variation"
        mark = "active_skill_show_overload_range"
        self.assertEqual({mark: 1, pin: 3}, gems.support_record_keys([mark, "unused", pin]))
        self.assertEqual({pin: 1}, gems.support_record_keys([pin]))
        self.assertFalse(gems.support_record_keys([]))


class SpellCritTest(unittest.TestCase):
    def test_crit_is_per_payload_and_optional_on_old_tables(self):
        row = dict(AdditionalStats=[], AdditionalStatsValues=[], FloatStats=[], BaseResolvedValues=[], BaseMultiplier=0)
        sets = gems.level_sets([], [], [row, dict(row, SpellCritChance=750)], [1, 2], [0, 1])
        self.assertNotIn("spellCrit", sets[0])
        self.assertEqual(750, sets[1]["spellCrit"])


class TriggerTest(unittest.TestCase):
    def test_static_shocks_keeps_attack_and_spell_ranges_separate(self):
        spell = "TriggeredStaticShocksPlayer"
        attack = "TriggeredStaticShocksAttackPlayer"
        effects = [{"Id": spell, "StatSet": 1}, {"Id": attack, "StatSet": 2}]
        stats = ["main_hand_weapon_minimum_lightning_damage", "main_hand_weapon_maximum_lightning_damage",
                 "spell_minimum_base_lightning_damage", "spell_maximum_base_lightning_damage"]
        rows = [{"StatSet": i, "GemLevel": 7, "FloatStats": [3, 2, 1, 0], "BaseResolvedValues": [18, 4, 30, 9]}
                for i in (1, 2)]
        rows.append({"StatSet": 2, "GemLevel": 8, "FloatStats": [2, 3], "BaseResolvedValues": [1, 3]})
        self.assertEqual({spell: {7: {"min": 4, "max": 18}}, attack: {7: {"min": 9, "max": 30}}},
                         gems.trigger_damage(effects, rows, stats))

    def test_physical_spire_and_slicing_use_distinct_child_scaling(self):
        effects = [{"Id": "TriggeredBoneSpirePlayer", "StatSet": 8}, {"Id": "TriggeredSupportDismemberPlayer", "StatSet": 9}]
        rows = [{"StatSet": 8, "GemLevel": 3, "FloatStats": [1, 0], "BaseResolvedValues": [27, 17]},
                {"StatSet": 9, "GemLevel": 4, "BaseMultiplier": -4600}]
        names = ["spell_minimum_base_physical_damage", "spell_maximum_base_physical_damage"]
        self.assertEqual({"TriggeredBoneSpirePlayer": {3: {"min": 17, "max": 27}},
                          "TriggeredSupportDismemberPlayer": {4: {"scale": 5400}}}, gems.trigger_damage(effects, rows, names))

    def test_children_read_exact_levels_and_named_damage_in_either_order(self):
        effects = [{"Id": "LivingLightningZapSpell", "StatSet": 7},
                   {"Id": "TriggeredArmourExplosionPlayer", "StatSet": 3}]
        rows = [{"StatSet": 7, "GemLevel": 3, "FloatStats": [1, 0], "BaseResolvedValues": [17, 4]},
                {"StatSet": 3, "GemLevel": 2, "BaseMultiplier": -2500},
                {"StatSet": 7, "GemLevel": 2, "FloatStats": [1], "BaseResolvedValues": [12]},
                {"StatSet": 9, "GemLevel": 1}]
        stats = ["spell_minimum_base_lightning_damage", "spell_maximum_base_lightning_damage"]
        self.assertEqual({"LivingLightningZapSpell": {3: {"min": 4, "max": 17}},
                          "TriggeredArmourExplosionPlayer": {2: {"scale": 7500}}},
                         gems.trigger_damage(effects, rows, stats))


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


if __name__ == "__main__":
    unittest.main()
