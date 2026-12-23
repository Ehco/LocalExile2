"""Self-check of bosses.py's areas on hand-made rows (no game files needed).

    python scripts/re/poe2/test_bosses.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bosses  # noqa: E402


def area(name, level, rows, is_map=False):
    return {"Id": name, "AreaLevel": level, "IsMapArea": is_map, "Bosses_MonsterVarietiesKeys": rows}


AREAS = [area("G1_5", 5, [40, 40, 40]), area("G1_12", 12, [50]), area("MapCrypt", 65, [40], is_map=True), area("G1_town", 15, None)]
SECOND_FORM = "Metadata/Monsters/VoodooKing/VoodooKingBoss3"
BY_ID = {"Metadata/Monsters/VoodooKing/VoodooKingBoss2": 50, SECOND_FORM: 51}


class Areas(unittest.TestCase):
    def test_an_area_that_names_a_boss_three_times_is_listed_three_times(self):
        red_vale = {"area": "G1_5", "level": 5}
        self.assertEqual([red_vale] * 3, bosses.boss_areas(AREAS, BY_ID, with_maps=False)[40])
        self.assertEqual([red_vale] * 3 + [{"area": "MapCrypt", "level": 65}], bosses.boss_areas(AREAS, BY_ID)[40])

    def test_a_second_form_is_added_once_to_the_firsts_area(self):
        freythorn = [{"area": "G1_12", "level": 12}]
        self.assertEqual(freythorn, bosses.boss_areas(AREAS, BY_ID)[50])
        self.assertEqual(freythorn, bosses.boss_areas(AREAS, BY_ID)[51])


if __name__ == "__main__":
    unittest.main()
