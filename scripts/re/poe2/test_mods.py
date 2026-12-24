"""Item modifier table regression checks, without a client, generated files or network access."""
import contextlib
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parent))
import mods  # noqa: E402


def mod(row, name, weight=0):
    return {"_row": row, "Id": name, "HASH16": row, "Name": "", "GenerationType": 2, "Domain": 1, "Level": 1, "ModType": 0,
            "IsUnscalable": False, "Families": [0], "SpawnWeight_Tags": [0], "SpawnWeight_Values": [weight],
            "ImplicitTags": [], "Tags": [], "Stat1": 0, "Stat1Value": [7, 10], "Stat2": None}


class EssenceModTests(unittest.TestCase):
    def generate(self, essence_mods):
        tables = {
            "Tags": [{"Id": "default"}], "Stats": [{"Id": "test_stat"}], "ModFamily": [{"Id": "TestFamily"}],
            "GoldModPrices": [], "Words": [],
            "Mods": [mod(0, "Named"), mod(1, "ChoiceA"), mod(2, "ChoiceB"), mod(3, "Spawns", 1), mod(4, "Unused")],
            "BaseItemTypes": [{"Id": "test/Essence"}], "Essences": [{"BaseItemType": 0}],
            "ItemClasses": [{"Id": "Ring"}, {"Id": "Amulet"}],
            "EssenceTargetItemCategories": [{"ItemClasses": [0]}, {"ItemClasses": [1]}], "EssenceMods": essence_mods,
        }
        with tempfile.TemporaryDirectory() as folder:
            out = Path(folder) / "mods.json"
            with patch.object(mods.dat, "table", tables.__getitem__), patch.object(mods, "load_poe2db", return_value=[]), \
                    patch.object(mods, "OUT", str(out)), patch.object(mods, "WORDS_OUT", str(Path(folder) / "words.json")), \
                    contextlib.redirect_stderr(io.StringIO()):
                mods.main()
            return {m["id"]: m for m in json.loads(out.read_text(encoding="utf-8"))}

    def test_every_mod_an_essence_can_choose_is_in_the_table(self):
        out = self.generate([{"Essence": 0, "TargetItemCategory": 0, "Mod": 0, "OutcomeMods": []},
                             {"Essence": 0, "TargetItemCategory": 1, "Mod": None, "OutcomeMods": [1, 2, 3]}])
        self.assertEqual({"Named", "ChoiceA", "ChoiceB", "Spawns"}, set(out))
        self.assertEqual([["test/Essence", ["Ring"]]], out["Named"]["essences"])
        for name in ("ChoiceA", "ChoiceB", "Spawns"):
            self.assertEqual([["test/Essence", ["Amulet"]]], out[name]["essences"])
        self.assertEqual(("essence", [["default", 0]]), (out["ChoiceA"]["source"], out["ChoiceA"]["spawnWeights"]))
        self.assertEqual("regular", out["Spawns"]["source"])

    def test_rows_without_a_mod_or_a_target_add_nothing(self):
        out = self.generate([{"Essence": 0, "TargetItemCategory": 0, "Mod": None, "OutcomeMods": []},
                             {"Essence": 0, "TargetItemCategory": None, "Mod": 0, "OutcomeMods": [1]},
                             {"Essence": None, "TargetItemCategory": 0, "Mod": 0, "OutcomeMods": [1]}])
        self.assertEqual({"Spawns"}, set(out))
        self.assertNotIn("essences", out["Spawns"])


if __name__ == "__main__":
    unittest.main()
