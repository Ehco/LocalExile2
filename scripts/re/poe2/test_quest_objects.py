"""Self-check of quest_objects.py's blockers that the client makes itself, on hand-made .ot files (no game files needed)."""
import contextlib
import io
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
_argv, sys.argv = sys.argv, sys.argv[:1]  # quest_objects.py takes its bundles from the command line when it is imported
import quest_objects  # noqa: E402
from quest_objects import ot_components  # noqa: E402
sys.argv = _argv

# 2_town/Objects/CaravanBlocker2.ot (build 27491293).
CARAVAN = '''version 3
extends "nothing"
BaseEvents { no_serialise = true }
Positioned { object_size = 10 blocking = true unblock_quest_flag = "A2PerennialKingSlain" }'''


class ClientMade(unittest.TestCase):
    def rows(self, text):
        log = io.StringIO()
        with contextlib.redirect_stderr(log):
            rows = quest_objects.client_made(["T"], {"T": ot_components.parse(text)})
        return rows, log.getvalue()

    def test_a_blocker_the_client_makes_keeps_its_size_and_flag(self):
        self.assertEqual([{"id": "T", "components": ["Positioned", "BaseEvents"], "clientMade": True,
                           "blocking": {"size": 10, "unblock_quest_flag": "A2PerennialKingSlain"}}], self.rows(CARAVAN)[0])

    def test_one_the_server_sends_or_that_blocks_nothing_is_left_out(self):
        for text, why in ((CARAVAN.replace("no_serialise = true", ""), "not made by the client"),
                          (CARAVAN.replace("no_serialise = true", "no_serialise = true server_only = true"), "not made by the client"),
                          (CARAVAN.replace("blocking = true", "blocking = false"), "no quest-flag blocking"),
                          (CARAVAN.replace('unblock_quest_flag = "A2PerennialKingSlain"', ""), "no quest-flag blocking")):
            with self.subTest(text=text):
                rows, log = self.rows(text)
                self.assertEqual([], rows)
                self.assertIn(why, log)

    def test_a_missing_file_is_left_out(self):
        with contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual([], quest_objects.client_made(["Gone"], {}))


if __name__ == "__main__":
    unittest.main()
