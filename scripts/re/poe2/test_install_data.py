"""Staging must not inherit output paths from standalone data generators."""
import contextlib
import hashlib
import io
import json
import os
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import client_constants  # noqa: E402
import install_data  # noqa: E402


class InstallDataTests(unittest.TestCase):
    def test_unreadable_object_identifies_the_asset_and_stops_staging(self):
        import monster_varieties

        with tempfile.TemporaryDirectory() as folder, patch.object(monster_varieties, "CACHE", folder), \
                patch.object(monster_varieties, "fetch") as fetch:
            Path(folder, "Metadata_Chests_Sample.ot").write_bytes(b"bad" + b"\xff\xfe")
            with self.assertRaisesRegex(ValueError, "Metadata/Chests/Sample.ot as utf-8 at byte 3"):
                monster_varieties.load(["Metadata/Chests/Sample"])
            fetch.assert_called_once_with(["Metadata/Chests/Sample.ot"])

    def test_verified_build_needs_no_profile_override_and_unknown_build_stops(self):
        with patch.dict(os.environ, Game_POE2_BUILD=""), \
                patch.object(sys, "argv", ["install_data.py", "--check"]), \
                patch.object(install_data, "preflight", return_value=[]), \
                patch.object(install_data, "steam_build", side_effect=["27491293", "27643583", "unverified"]):
            install_data.main()
            install_data.main()
            with self.assertRaisesRegex(SystemExit, "Set Game_POE2_BUILD"):
                install_data.main()

    def verify(self, manifest, steam='"installdir" "poe2" "buildid" "200"', files=("poe2/a.json",), profile=""):
        """Runs --verify on a stage and an installation made of temporary files. Returns what it prints."""
        with tempfile.TemporaryDirectory() as tmp:
            stage, bundles = Path(tmp) / "stage", Path(tmp) / "steamapps/common/poe2/Bundles2"
            bundles.mkdir(parents=True)
            (bundles / "_.index.bin").touch()
            if steam is not None:
                (Path(tmp) / "steamapps/appmanifest_2694490.acf").write_text(steam)
            for name in files:
                (stage / "data" / name).parent.mkdir(parents=True, exist_ok=True)
                (stage / "data" / name).write_text("[1]")
            if manifest is not None:
                (stage / "manifest.json").write_text(manifest if isinstance(manifest, str) else json.dumps(manifest))
            before = sorted(Path(tmp).rglob("*"))
            out = io.StringIO()
            with patch.dict(os.environ, Game_POE2_BUILD=profile), \
                    patch.object(sys, "argv", ["install_data.py", "--verify", str(stage), "--bundles", str(bundles)]), \
                    contextlib.redirect_stdout(out):
                try:
                    install_data.main()
                finally:
                    self.assertEqual(before, sorted(Path(tmp).rglob("*")))
            return out.getvalue()

    STAGE = {"profile": "1.0", "steamBuild": "200", "partial": False, "steps": ["passives"], "files": ["poe2/a.json"]}

    def test_verify_accepts_a_whole_stage_of_the_installed_build(self):
        self.assertIn("both Steam build 200", self.verify(self.STAGE))

    def test_explicit_profile_reaches_the_generator_and_manifest(self):
        with tempfile.TemporaryDirectory() as tmp:
            for value, expected in (("1.0.0", "1.0"), (" 1.0.1 ", "1.0.1")):
                stage = Path(tmp) / expected

                def generate(root, stage, steps, build):
                    self.assertEqual(os.environ["Game_POE2_BUILD"], expected)
                    (root / "data").mkdir()
                    return ["poe2/a.json"]

                with patch.dict(os.environ, Game_POE2_BUILD=value), \
                        patch.object(sys, "argv", ["install_data.py", "--stage", str(stage)]), \
                        patch.object(install_data, "preflight", return_value=[]), \
                        patch.object(install_data, "steam_build", return_value="200"), \
                        patch.object(install_data, "generate", generate):
                    install_data.main()
                manifest = json.loads((stage / "manifest.json").read_text())
                self.assertEqual(expected, manifest["profile"])
                self.assertIn("both Steam build 200", self.verify(manifest, profile=value))

    def test_matching_steam_ids_cannot_mix_profiles(self):
        with self.assertRaisesRegex(SystemExit, "expected 1.0.1"):
            self.verify(self.STAGE, profile="1.0.1")
        with self.assertRaisesRegex(SystemExit, "profile is 1.0.1"):
            self.verify(self.STAGE | {"profile": "1.0.1"})
        with self.assertRaisesRegex(SystemExit, "Set Game_POE2_BUILD"):
            self.verify(self.STAGE, profile="1.1")

    def test_verify_stops_on_a_stage_that_does_not_fit(self):
        for change, message in (({"steamBuild": "100"}, "Steam build 100, the installation is build 200"),
                                ({"profile": "0.5.5"}, "profile is 0.5.5"), ({"profile": None}, "profile is None"),
                                ({"partial": True}, "partial"), ({"partial": None}, "partial"),
                                ({"files": ["poe2/a.json", "poe2/gone.json"]}, "1 of its 2 files: poe2/gone.json"),
                                ({"files": []}, "misses"), ({"steps": None}, "no steps")):
            with self.subTest(change), self.assertRaisesRegex(SystemExit, message):
                self.verify(self.STAGE | change)
        for manifest, message in ((None, "No manifest.json"), ("{", "Unreadable"), ("[]", "no steps")):
            with self.subTest(manifest), self.assertRaisesRegex(SystemExit, message):
                self.verify(manifest)

    def test_verify_says_when_a_build_cannot_be_compared(self):
        for steam in (None, '"installdir" "poe2"', '"installdir" "another copy" "buildid" "100"'):
            with self.subTest(steam):
                self.assertIn("installation's build is not available", self.verify(self.STAGE, steam))
        for staged in ("unknown", None):
            with self.subTest(staged):
                self.assertIn("does not name its Steam build", self.verify(self.STAGE | {"steamBuild": staged}))

    def test_checkout_contains_all_inputs_for_a_full_stage(self):
        # Stub the private bundles and installed prerequisites. All generator
        # scripts, boss sources and the schema must come from this checkout.
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            bundles = root / "common" / "poe2" / "Bundles2"
            ooz = root / "Tools" / "ooz"
            steamdump = root / "bin" / "SteamDump"
            levelgen = root / "bin" / "LevelGen"
            for stub in (bundles / "_.index.bin", steamdump, levelgen,
                         ooz / "ooz_worker.mjs", ooz / "node_modules" / "ooz-wasm" / "package.json"):
                stub.parent.mkdir(parents=True, exist_ok=True)
                stub.touch()
            args = SimpleNamespace(bundles=bundles, stage=root / "stage")
            with patch.object(install_data, "OOZ", ooz), patch.object(install_data.shutil, "which", return_value="node"):
                sources = install_data.preflight(args, install_data.STEPS, steamdump, levelgen)
            self.assertIn(install_data.HERE.parent / "ot_components.py", sources)
            self.assertTrue((install_data.REPO / "Tools/ooz/ooz_worker.mjs").is_file())

    def test_the_client_table_is_found_by_its_code_and_checked(self):
        # A PE file of one section: the loop that XORs the table into the key, then the table.
        table = bytes(range(64))
        code = (b"\x90" * 16 + b"\x48\x8d\x0d" + (0x100 - 0x10 - 7).to_bytes(4, "little") + b"\x4c\x8d\x05" + bytes(4)
                + b"\x0f\x1f\x00" + b"\x0f\xb6\x01\x30\x02")
        section = b".text\0\0\0" + b"".join(n.to_bytes(4, "little") for n in (0x200, 0x1000, 0x200, 0x200)) + bytes(16)
        head = bytearray(b"MZ" + bytes(0x3a) + (0x40).to_bytes(4, "little") + b"PE\0\0" + bytes(20) + section)
        head[0x46:0x48] = (1).to_bytes(2, "little")
        exe = bytes(head).ljust(0x200, b"\0") + code.ljust(0x100, b"\0") + table.ljust(0x100, b"\0")
        with patch.object(client_constants, "SHA256", hashlib.sha256(table).hexdigest()):
            self.assertEqual(client_constants.hnc_mask(exe), table)
        with self.assertRaisesRegex(SystemExit, "not found"):
            client_constants.hnc_mask(exe)

    def test_the_client_table_needs_the_1_0_1_program_beside_the_bundles(self):
        with tempfile.TemporaryDirectory() as tmp, contextlib.redirect_stdout(io.StringIO()) as out:
            bundles = Path(tmp) / "Bundles2"
            rest = install_data.STEPS[:-1]
            self.assertEqual("client_constants", install_data.STEPS[-1])
            self.assertEqual(rest, install_data.without_client(install_data.STEPS, "1.0.1", bundles))
            self.assertIn("left out", out.getvalue())
            (Path(tmp) / "PathOfExileSteam.exe").touch()
            self.assertEqual(install_data.STEPS, install_data.without_client(install_data.STEPS, "1.0.1", bundles))
            self.assertEqual(rest, install_data.without_client(install_data.STEPS, "1.0", bundles))
            self.assertEqual(["passives"], install_data.without_client(["passives"], "1.0", bundles))

    def test_client_tables_reject_reordered_rows(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "poe2/client-tables").mkdir(parents=True)
            (root / "poe2/client-tables.json").write_text('{"rows":{"Quest":2}}')
            table = root / "poe2/client-tables/Quest.json"
            table.write_text('[{"_row":0},{"_row":1}]')
            self.assertEqual(len(install_data.validate(root, "client_tables", "unknown")), 2)
            table.write_text('[{"_row":1},{"_row":0}]')
            with self.assertRaisesRegex(ValueError, "Incomplete"):
                install_data.validate(root, "client_tables", "unknown")

    def test_later_stage_requires_all_three_catalogues(self):
        with tempfile.TemporaryDirectory() as tmp:
            data = Path(tmp)
            (data / "poe2").mkdir()
            for name in ("monster-varieties-later", "server-objects-later"):
                (data / f"poe2/{name}.json").write_text("[1]")
            with self.assertRaises(FileNotFoundError):
                install_data.validate(data, "monster_varieties_later", "unknown")
            (data / "poe2/monster-packs-later.json").write_text("[1]")
            outputs = [path for step in install_data.LATER_STEPS
                       for path in install_data.validate(data, step, "unknown")]
            self.assertEqual(outputs, ["poe2/monster-varieties-later.json", "poe2/monster-packs-later.json",
                                       "poe2/server-objects-later.json"])

    def test_endgame_stage_requires_both_indexes_and_a_full_base(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root / "poe2").mkdir()
            step = "monster_varieties_endgame"
            (root / "poe2/monster-varieties-endgame.json").write_text("[1]")
            with self.assertRaises(FileNotFoundError):
                install_data.validate(root, step, "unknown")
            (root / "poe2/monster-packs-endgame.json").write_text("{}")
            with self.assertRaisesRegex(ValueError, "Empty"):
                install_data.validate(root, step, "unknown")
            (root / "poe2/monster-packs-endgame.json").write_text('{"Test":[1]}')
            self.assertEqual(install_data.validate(root, step, "unknown"),
                             ["poe2/monster-varieties-endgame.json", "poe2/monster-packs-endgame.json"])
            with patch.object(sys, "argv", ["install_data.py", "--endgame", "--through", "passives"]), \
                    contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
                install_data.main()

    def test_late_boss_records_require_a_full_stage_and_nonempty_output(self):
        with patch.object(sys, "argv", ["install_data.py", "--late-bosses", "--through", "passives"]), \
                contextlib.redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            install_data.main()
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            path = root / "poe2/bosses-late.json"
            path.parent.mkdir()
            path.write_text("[]")
            with self.assertRaisesRegex(ValueError, "Empty"):
                install_data.validate(root, "bosses_late", "unknown")
            path.write_text('[{"id":"Test"}]')
            self.assertEqual(install_data.validate(root, "bosses_late", "unknown"), ["poe2/bosses-late.json"])

    def test_optional_stages_are_independent(self):
        with tempfile.TemporaryDirectory() as tmp:
            for n, args in enumerate([[], ["--later-acts"], ["--endgame"], ["--late-bosses"],
                                      ["--later-acts", "--endgame"], ["--later-acts", "--endgame", "--client-tables", "--late-bosses"]]):
                stage = Path(tmp) / str(n)

                def generate(root, stage, steps, build):
                    self.assertEqual("monster_varieties_endgame" in steps, "--endgame" in args)
                    self.assertEqual("monster_varieties_later" in steps, "--later-acts" in args)
                    self.assertEqual("bosses_late" in steps, "--late-bosses" in args)
                    self.assertNotIn("POE2_ENDGAME", os.environ)
                    (root / "data").mkdir()
                    return []

                with patch.dict(os.environ, Game_POE2_BUILD="1.0", POE2_ENDGAME="1"), \
                        patch.object(sys, "argv", ["install_data.py", "--stage", str(stage), *args]), \
                        patch.object(install_data, "preflight", return_value=[]), \
                        patch.object(install_data, "steam_build", return_value="unknown"), \
                        patch.object(install_data, "generate", generate):
                    install_data.main()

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
                    patch.object(sys, "argv", ["install_data.py", "--stage", str(stage),
                                               "--bundles", str(Path(tmp) / "common/poe2/Bundles2")]), \
                    patch.object(install_data, "preflight", return_value=[]), \
                    patch.object(install_data, "generate", generate):
                install_data.main()
            self.assertEqual(live.read_text(), "original")
            self.assertEqual((stage / "data/poe2/quest-objects.json").read_text(), "staged")


if __name__ == "__main__":
    unittest.main()
