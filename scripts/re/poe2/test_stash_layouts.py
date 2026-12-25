"""Self-check of stash_layouts.py's sub-stash page groups on hand-made rows (no game files needed).

    python scripts/re/poe2/test_stash_layouts.py   (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import stash_layouts  # noqa: E402

CLASSES = [{"Id": "Other"}, {"Id": "ItemisedSanctum"}, {"Id": "UltimatumKey"}]
KEYS = {"Trial/Sanctum1": 1, "Trial/Ultimatum1": 2}
ROWS = {"FragmentStash": 9, "BreachStash": 22, "RelicStash": 24}
NAMED = [i for groups in stash_layouts.SUB_STASHES.values() for g in groups if isinstance(g[3], list) for i in g[3]]
BASES = [{"Id": i, "ItemClass": 0} for i in NAMED] + [{"Id": i, "ItemClass": c} for i, c in KEYS.items()]


def groups(bases=BASES, holds=None, slots=None):
    return stash_layouts.sub_stashes(bases, CLASSES, ROWS, {"9": set(KEYS)} if holds is None else holds, slots or {})


class StashLayoutsTests(unittest.TestCase):
    def test_a_group_has_its_bases_and_an_item_class_those_the_tab_holds(self):
        out = groups()
        self.assertEqual({"9", "22", "24"}, set(out))
        trials = {g["name"]: g["items"] for g in out["9"] if g["kind"] == 2}
        self.assertEqual({"Trial of the Sekhemas": ["Trial/Sanctum1"], "Trial of Chaos": ["Trial/Ultimatum1"]}, trials)
        self.assertEqual(["Unique Tablets"], [g["name"] for g in out["9"] if g.get("unique")])
        self.assertEqual(list(range(8)), [g["group"] for g in out["24"]])

    def test_a_base_that_is_gone_stops_the_script(self):
        with self.assertRaisesRegex(SystemExit, "no base"):
            groups([b for b in BASES if not b["Id"].endswith("BreachAugment")])
        with self.assertRaisesRegex(SystemExit, "item class"):
            groups(holds={})

    def test_a_base_with_a_slot_of_its_own_belongs_on_no_page(self):
        with self.assertRaisesRegex(SystemExit, "slot of its own"):
            groups(slots={"24": [{"item": stash_layouts.RELICS + "SanctumRelic1x2"}]})


if __name__ == "__main__":
    unittest.main()
