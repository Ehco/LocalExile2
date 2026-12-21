"""Offline checks for the PoE2 Gateway's grid and placement files."""
import contextlib
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import poe2_walkmap as walkmap


class WalkmapTests(unittest.TestCase):
    def test_incomplete_grid_is_recovered_and_complete_files_are_preserved(self):
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()):
            stem = str(Path(folder) / "G1_2_seed7")
            grid = Path(stem + ".bin")
            grid.write_bytes(b"partial")
            walkmap.save(stem, 2, 1, bytes([0, 1]))
            walkmap.save(stem, 1, 1, bytes([9]))
            self.assertEqual(bytes([0, 1]), grid.read_bytes())
            self.assertEqual({"w": 2, "h": 1}, json.loads(Path(stem + ".json").read_text()))

    def test_objects_retain_transform_and_are_scoped_to_the_seed(self):
        with tempfile.TemporaryDirectory() as folder, contextlib.redirect_stdout(io.StringIO()):
            stem = Path(folder) / "G1_10_seed1"
            placed = dict(type="Metadata/MiscellaneousObjects/Checkpoint", model="test.ao",
                          room="test.arm", x=32, y=5, rotation=1.25)
            walkmap.save_objects(str(stem), [placed])
            walkmap.save_objects(str(stem), [])
            walkmap.save_objects(str(Path(folder) / "G1_10_seed2"), [])
            self.assertEqual([placed], json.loads(stem.with_suffix(".objects.json").read_text()))
            self.assertEqual([], json.loads((Path(folder) / "G1_10_seed2.objects.json").read_text()))
            self.assertEqual([], list(Path(folder).glob("*.tmp")))

    def test_gateway_reader_can_briefly_hold_a_capture_open(self):
        with patch.object(walkmap.os, "replace", side_effect=[PermissionError(), None]) as replace, \
                patch.object(walkmap.time, "sleep") as sleep:
            walkmap.replace("grid.tmp", "grid")
        self.assertEqual(2, replace.call_count)
        sleep.assert_called_once()


if __name__ == "__main__":
    unittest.main()
