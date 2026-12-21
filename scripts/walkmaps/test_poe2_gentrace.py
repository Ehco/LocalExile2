"""The PoE2 generation trace's records as poe2_walkmap.py writes them; no client, game data or Frida attachment.

    .venv/Scripts/python -m unittest discover -s scripts/walkmaps -p "test_*.py"
"""
import contextlib
import io
import json
from pathlib import Path
import tempfile
import unittest

import poe2_walkmap

BASE, IMAGE = 0x7FF600000000, 0x140000000


def record(kind, argument, caller_va, result, extra=0):
    return poe2_walkmap.RECORD.pack(ord(kind), argument, caller_va - IMAGE + BASE if caller_va else 0, result, extra)


def payload(kind="generation", **more):
    p = {"type": kind, "area": "G1_2", "level": 2, "seed": 7, "finalSeed": 7, "tileHash": 123, "w": 2, "h": 1,
         "tiles": [[0, 0, "Metadata/a.tdt", 0, 0, 0, 0]], "base": hex(BASE), "imageBase": hex(IMAGE),
         "graphs": [], "relaxRecords": [], "client": "poe2", "build": "Steam 26744644", "params0": 0, "rng": None,
         "dropped": 0, "seconds": 1.5, "doodads": {"models": ["Art/x.ao"], "doodads": [[0, 3, 4, 1.5]]}}
    p.update(more)
    return p


class Poe2TraceTests(unittest.TestCase):
    def test_records_preserve_draw_ranges_and_caller_addresses(self):
        data = (record("n", 100, 0x14200b9a1, 42) + record("g", 6, 0x14200c000, 2, 5) + record("L", 1, 0x14200c010, 9)
                + record("r", 0, 0, 77))
        draws = poe2_walkmap.decode_draws(data + b"\x01\x02", BASE, IMAGE)
        self.assertEqual([["n", "0x14200b9a1", 100, 42], ["g", "0x14200c000", 6, 2, 5], ["L", "0x14200c010", 1, 9],
                          ["r", "0x0", 0, 77]], draws)

    def test_trace_records_the_generated_area_and_doodads(self):
        with tempfile.TemporaryDirectory() as d, contextlib.redirect_stdout(io.StringIO()):
            poe2_walkmap.save_trace(d, payload(), record("n", 2, 0x140001000, 1))
            gen = json.loads((Path(d) / "G1_2_seed7.gen.json").read_text(encoding="utf-8"))
            doodads = json.loads((Path(d) / "G1_2_seed7.doodads.json").read_text(encoding="utf-8"))
        for key in ("area", "level", "seed", "finalSeed", "tileHash", "w", "h", "tiles", "draws", "graphs", "relaxRecords",
                    "fillVertices", "paint", "dungeon", "dungeons", "subgraphs", "fills", "heights"):
            self.assertIn(key, gen)
        self.assertEqual([["n", "0x140001000", 2, 1]], gen["draws"])
        self.assertEqual({"area": "G1_2", "seed": 7, "models": ["Art/x.ao"], "doodads": [[0, 3, 4, 1.5]]}, doodads)

    def test_a_stalled_generation_goes_to_its_own_file(self):
        with tempfile.TemporaryDirectory() as d, contextlib.redirect_stdout(io.StringIO()):
            poe2_walkmap.save_trace(d, payload("generation-failed"), b"")
            self.assertEqual(["G1_2_seed7.failtrace.json"], sorted(p.name for p in Path(d).iterdir()))

    def test_a_trace_without_its_area_is_not_saved(self):
        with tempfile.TemporaryDirectory() as d, contextlib.redirect_stdout(io.StringIO()):
            poe2_walkmap.save_trace(d, payload(area=""), b"")
            self.assertEqual([], list(Path(d).iterdir()))


if __name__ == "__main__":
    unittest.main()
