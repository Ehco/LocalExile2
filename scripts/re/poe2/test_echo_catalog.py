"""Echo catalogue regression checks, without a client, generated files or network access."""
from contextlib import redirect_stderr
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import mods  # noqa: E402
import uniques  # noqa: E402


class EchoCatalogTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.output = Path(self.folder.name) / "uniques.json"
        blade = {"id": "test/FourTwoHandSwordUnique3", "name": "Primordial Blade", "dropLevel": 90,
                 "requirements": {"strength": 84, "dexterity": 84}}
        self.output.with_name("item-types.json").write_text(json.dumps([blade]), encoding="utf-8")
        names = ["SwordImplicitBejewelledDummyStat1", "UniqueGrantsHeraldOfAsh1", "UniqueGrantsReflection1"]
        names.extend(f"IterExsiliumRoll{i}" for i in range(11))
        self.rows = [{"Id": name, "HASH16": h, "Families": [], "GenerationType": 3, "Domain": 1,
                      "Stat1": 1 if i == 2 else i, "Stat1Value": [1, 1], "Stat2": None}
                     for i, (name, h) in enumerate(zip(names, [28411, 23954, 61743, *range(11)]))]
        self.tables = {
            "BaseItemTypes": [{"Id": blade["id"], "Name": blade["name"], "Implicit_Mods": [0]},
                              {"Id": "Metadata/Items/Gems/SkillGemReflection", "Name": "Reflection"}],
            "Mods": self.rows, "ModFamily": [],
            "Stats": [{"Id": "dummy_stat_display_nothing" if i == 1 else f"test_{i}"} for i in range(len(names))],
            "Words": [{"_row": 0, "Wordlist": 6, "Text": "Echo of Kalandra", "HASH32": 2584912558}],
            "UniqueStashLayout": [{"IsAlternateArt": False, "RenamedVersion": None, "WordsKey": 0,
                                   "ItemVisualIdentityKey": 0, "UniqueStashTypesKey": 0}],
            "UniqueStashTypes": [{"Id": "Sword"}], "ItemVisualIdentity": [{"HASH16": 54589}],
            "UniqueGoldPrices": [], "SkillGems": [{"BaseItemType": 1}], "ModGrantedSkills": [{"Mod": 2, "Skill": 0}],
        }

    def test_a_new_catalogue_keeps_the_hand_entered_sources(self):
        source = {"area": "G1_4"}
        old = [{"name": "Echo of Kalandra", "source": source}, {"name": "Gone", "source": {"monster": "X"}}, {"name": "Plain"}]
        self.output.write_text(json.dumps(old), encoding="utf-8")
        blank = {"baseType": None, "mods": [], "implicit": [], "level": 1, "attributes": {}, "release": None}
        errors = io.StringIO()
        for listed in ([("Echo of Kalandra", "/x", "Primordial Blade", "weapon"), ("Plain", "/y", "Primordial Blade", "weapon")],) * 2:
            with patch.object(uniques.dat, "table", self.tables.__getitem__), patch.object(uniques, "OUT", str(self.output)), \
                    patch.object(uniques, "page", return_value=""), patch.object(uniques, "parse", return_value=blank), \
                    patch.object(uniques, "unique_list", return_value=listed), redirect_stderr(errors):
                uniques.main()
            echo, plain = json.loads(self.output.read_text(encoding="utf-8"))
            self.assertEqual(source, echo["source"])
            self.assertNotIn("source", plain)
        self.assertEqual(1, errors.getvalue().count("dropped: Gone"))

    def test_local_echo_preserves_both_implicits_without_web_pages(self):
        with patch.object(uniques.dat, "table", self.tables.__getitem__), patch.object(uniques, "page", side_effect=AssertionError):
            uniques.main(self.output)
            with self.assertRaisesRegex(SystemExit, "Refusing"):
                uniques.main(self.output)
        sword, = json.loads(self.output.read_text(encoding="utf-8"))
        self.assertEqual([28411, 61743], [m["hash"] for m in sword["mods"] if m.get("implicit")])
        self.assertEqual(11, len([m for m in sword["mods"] if not m.get("implicit")]))
        self.assertEqual([{"id": "dummy_stat_display_nothing", "min": 1, "max": 1}], sword["mods"][-1]["stats"])
        self.assertEqual("unique", mods.source_of(self.rows[2], False))
        self.assertIsNone(mods.source_of(self.rows[1], False))

    def test_unrelated_grant_with_the_same_dummy_stat_does_not_substitute(self):
        self.tables["ModGrantedSkills"][0]["Mod"] = 1
        with patch.object(uniques.dat, "table", self.tables.__getitem__), self.assertRaisesRegex(ValueError, "Reflection"):
            uniques.main(self.output)
        self.assertFalse(self.output.exists())


if __name__ == "__main__":
    unittest.main()
