"""Exercise the optional movement helper on synthetic fixtures. No client or game files needed."""
from contextlib import redirect_stdout
import io
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import patch_position as position  # noqa: E402


def fixture(sites, changed=0):
    return b"".join(before + ((replacement or position.NOP * len(jump)) if i < changed else jump)
                    + after + b"\xcc" * 16
                    for i, (_, before, jump, after, replacement) in enumerate(sites))


class PositionTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.copy = Path(tmp.name) / "movement-fixture.bin"

    def apply(self, *flags):
        with patch.object(sys, "argv", ["patch_position.py", str(self.copy), *flags]), redirect_stdout(io.StringIO()):
            position.main()

    def test_read_only_and_idempotent_for_each_profile(self):
        for build, sites in position.BUILDS.items():
            with self.subTest(build=build):
                self.copy = self.copy.with_name(build + ".bin")
                backup = Path(str(self.copy) + ".before-position")
                data = fixture(sites)
                self.copy.write_bytes(data)
                self.apply("--check")
                self.assertEqual(data, self.copy.read_bytes())
                self.assertFalse(backup.exists())
                self.apply()
                self.apply()
                self.assertEqual(fixture(sites, len(sites)), self.copy.read_bytes())
                self.assertEqual(data, backup.read_bytes())

    def test_partial_upgrade_keeps_both_rollback_points(self):
        sites = position.BUILDS["27491293"]
        before = Path(str(self.copy) + ".before-position")
        before.write_bytes(fixture(sites))
        self.copy.write_bytes(fixture(sites, 4))
        self.apply()
        self.assertEqual(fixture(sites, 6), self.copy.read_bytes())
        self.assertEqual(fixture(sites), before.read_bytes())
        self.assertEqual(fixture(sites, 4), Path(str(before) + "-upgrade").read_bytes())

    def test_missing_or_ambiguous_site_leaves_file_alone(self):
        sites = position.BUILDS["27491293"]
        for data in (fixture(sites[:-1]), fixture(sites + sites[-1:])):
            self.copy.write_bytes(data)
            with self.assertRaises(SystemExit):
                self.apply()
            self.assertEqual(data, self.copy.read_bytes())
            self.assertEqual([self.copy], list(self.copy.parent.iterdir()))

    def test_existing_backup_cannot_be_overwritten(self):
        data = fixture(position.SITES)
        self.copy.write_bytes(data)
        before = Path(str(self.copy) + ".before-position")
        before.write_bytes(b"earlier copy")
        with self.assertRaises(SystemExit):
            self.apply()
        self.assertEqual(data, self.copy.read_bytes())
        self.assertEqual(b"earlier copy", before.read_bytes())


if __name__ == "__main__":
    unittest.main()
