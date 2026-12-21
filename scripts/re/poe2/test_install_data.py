"""Staging must not inherit output paths from standalone data generators."""
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import install_data  # noqa: E402


class InstallDataTests(unittest.TestCase):
    def test_quest_output_override_is_ignored_while_staging(self):
        with tempfile.TemporaryDirectory() as tmp:
            live = Path(tmp) / "live.json"
            live.write_text("original")
            stage = Path(tmp) / "stage"

            def generate(root, stage, steps, build):
                self.assertIn("quest_objects", steps)
                default = root / "data/poe2/quest-objects.json"
                default.parent.mkdir(parents=True)
                Path(os.environ.get("QUEST_OBJECTS_OUT", default)).write_text("staged")
                return ["poe2/quest-objects.json"]

            with patch.dict(os.environ, Game_POE2_BUILD="1.0", QUEST_OBJECTS_OUT=str(live)), \
                    patch.object(sys, "argv", ["install_data.py", "--stage", str(stage)]), \
                    patch.object(install_data, "preflight", return_value=[]), \
                    patch.object(install_data, "generate", generate):
                install_data.main()
            self.assertEqual(live.read_text(), "original")
            self.assertEqual((stage / "data/poe2/quest-objects.json").read_text(), "staged")


if __name__ == "__main__":
    unittest.main()
