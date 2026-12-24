"""Self-check of atlas_locations.py on hand-made graphs (no game files needed).

    python scripts/re/poe2/test_atlas_locations.py   (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")
"""
import contextlib
import io
import os
import struct
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import atlas_locations as atlas  # noqa: E402

# One Location is 500 world units, 178.57 of the graph's; the world's origin is at x -2946.43, y 7321.43.
STEP = 500 / 2.8


def place(cx, cy):
    """The graph position of the middle of a cell."""
    return -10000 + 19750 / 2.8 + (cx + .5) * STEP, 10000 - 7500 / 2.8 - (cy + .5) * STEP


def psg(nodes, orbit=0, tail=b""):
    """nodes: (id, (x, y), linked ids), each in a group of its own."""
    d = struct.pack("<BBB3BI", 3, 1, 3, 1, 12, 24, 0) + struct.pack("<I", len(nodes))
    for node, (x, y), links in nodes:
        d += struct.pack("<ffIIBI", x, y, 0, 0, 0, 1) + struct.pack("<IIII", node, orbit, 0, len(links))
        d += b"".join(struct.pack("<Ii", other, 0) for other in links)
    return d + tail


class Locations(unittest.TestCase):
    def test_a_position_is_its_cell_and_the_first_cell_of_a_block_moves_one_over(self):
        for cell in ((8, 7), (9, 4), (0, 1), (1, 0), (-1, -1), (-54, 26), (64, 72), (15, 16)):
            self.assertEqual(cell, atlas.location(*place(*cell)))
        for cx, cy in ((0, 0), (16, 0), (-16, 32)):
            self.assertEqual((cx + 1, cy), atlas.location(*place(cx, cy)))

    def test_a_cell_begins_at_its_lower_edge_below_zero_too(self):
        for cx in (-3, 2):
            x, y = place(cx, 5)
            self.assertEqual(((cx, 5), (cx, 5)), (atlas.location(x - .49 * STEP, y), atlas.location(x + .49 * STEP, y)))
            self.assertEqual((cx - 1, 5), atlas.location(x - .51 * STEP, y))

    def test_the_graphs_nodes_and_links_are_read_both_ways(self):
        nodes = atlas.read_nodes(psg([(25, place(8, 7), []), (30, place(9, 4), [25]), (31, place(6, 8), [25, 30])]))
        self.assertEqual({25: [30, 31], 30: [25, 31], 31: [25, 30]}, {n: v[2] for n, v in nodes.items()})
        self.assertEqual({(8, 7): 25, (9, 4): 30, (6, 8): 31}, atlas.by_location(nodes))

    def test_what_would_make_a_location_wrong_or_ambiguous_ends_the_script(self):
        x, y = place(8, 7)
        with self.assertRaisesRegex(SystemExit, r"25 and 30 share the Location \(8, 7\)"):
            atlas.by_location(atlas.read_nodes(psg([(25, (x, y), []), (30, (x + 1, y), [])])))
        with self.assertRaisesRegex(SystemExit, "orbit 2"):
            atlas.read_nodes(psg([(25, (x, y), [])], orbit=2))
        with self.assertRaisesRegex(SystemExit, "1 trailing"):
            atlas.read_nodes(psg([(25, (x, y), [])], tail=b"\0"))

    def test_the_hub_must_be_where_the_client_expects_it(self):
        def run(hub_node):
            tables = {
                "PassiveSkills": [{"_row": 0, "PassiveSkillGraphId": 25}, {"_row": 1, "PassiveSkillGraphId": 30}],
                "EndgameMapAtlas": [{"_row": 1, "Passives": hub_node, "Map": [0]}, {"_row": 2, "Passives": 1 - hub_node, "Map": []}],
                "WorldAreas": [{"Id": "G_Endgame_Town"}], "EndgameMaps": [{"WorldArea": 0}],
                "PassiveSkillTrees": [{"Id": t, "PassiveSkillGraph": "Layout"} for t in atlas.TREES],
            }
            with tempfile.TemporaryDirectory() as d:
                path = os.path.join(d, "Layout.psg")
                with open(path, "wb") as f:
                    f.write(psg([(25, place(8, 7), [30]), (30, place(9, 4), [])]))
                out = io.StringIO()
                with mock.patch.object(atlas.dat, "table", tables.__getitem__), mock.patch.object(atlas.dat, "fetch"), \
                        mock.patch.object(atlas.dat, "cached", lambda _: path), contextlib.redirect_stdout(out):
                    atlas.main(["--nodes"])
                return out.getvalue()

        text = run(0)
        self.assertIn("EndgameMapStandard: 2 nodes on 2 Locations, 1 with their map in the table, 0 without", text)
        self.assertIn("  (8, 7) node 25 row 1 G_Endgame_Town -> [(9, 4)]", text)
        self.assertIn("  (9, 4) node 30 row 2 drawn -> [(8, 7)]", text)
        with self.assertRaisesRegex(SystemExit, "is not the hub"):
            run(1)


if __name__ == "__main__":
    unittest.main()
