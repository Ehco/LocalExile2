"""Offline replay checks for archive provenance, clocks and index integrity."""
import json
import sqlite3
import tempfile
import unittest
from pathlib import Path

from combat_archive import import_trace
from combat_query import compact, index


class ReplayTest(unittest.TestCase):
    def test_client_microseconds_pool_identity_and_interrupted_index(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            archive = root / "capture.log"
            trace = [
                dict(k="ready", script="poe2-pool-observe", qpf=10_000_000, t=500, now=1),
                dict(k="pool_observed", obj=4096, pool="es", serial=2, before=0, after=1, decoded=1, t=1000, now=1),
                dict(k="pool_observed", obj=4096, pool="es", serial=4, before=1, after=2, decoded=2, t=101000, now=101),
            ]
            archive.write_text("".join(json.dumps({"payload": row})+"\n" for row in trace))
            with self.assertRaises(ValueError):
                import_trace(archive, root, "client", 200, 300)
            self.assertEqual(list(root.glob("*.jsonl")), [])
            import_trace(archive, root, "client", 1, 102)
            stream, = root.glob("*.jsonl")
            with self.assertRaises(FileExistsError):
                import_trace(archive, root, "client", 1, 102)
            with sqlite3.connect(":memory:") as db:
                db.row_factory = sqlite3.Row
                self.assertEqual(index(db, root)["events"], 4)
                hits = [compact(r) for r in db.execute("select * from events where kind='client_pool' order by seq")]
                self.assertEqual([h["t"] for h in hits], [0.0, 0.1])
                self.assertEqual((hits[1]["actor"],hits[1]["target"],hits[1]["parent"]), (None,4096,None))
                self.assertEqual(hits[1]["ref"]["line"], 3)
                end = compact(db.execute("select * from events where kind='end'").fetchone())
                self.assertEqual(end["data"]["gaps_in_selected_pool_serials"], 1)
                stream.write_bytes(b"\n".join(stream.read_bytes().splitlines()[:-1])+b'\n{"v":')
                self.assertEqual(index(db,root)["events"],3)
                self.assertEqual(tuple(db.execute("select complete,dropped from streams").fetchone()), (0,None))


if __name__ == "__main__":
    unittest.main()
