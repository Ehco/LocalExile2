"""Self-check of hit_latency.py on a synthetic Gateway trace and Frida log (no game needed).

    python scripts/re/poe2/test_hit_latency.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")

The Gateway's log has local HH:MM:SS.fff times: the fixture is written in this machine's time zone from the same wall
clock as the Frida log's "now".
"""
import datetime
import io
import json
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stdout

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hit_latency  # noqa: E402

T0 = 1764482400000   # unix ms of the first line (06:00 UTC: no local midnight in the run)


def hms(ms):
    return datetime.datetime.fromtimestamp(ms / 1000).strftime("%H:%M:%S.%f")[:-3]


class HitLatencyTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()
        g = []
        c = [{"k": "ready", "now": T0}]
        # A beat at T0+33: a monster's 0x1c8, read 7 ms later.
        g.append(f"{hms(T0 + 33)} [gateway] 127.0.0.1:1 => 0x1c8 action 0x106c 00")
        c.append({"k": "net_action", "obj": 0x106c, "msgObj": 0x106c, "skill": "0x102", "now": T0 + 40})
        # A use at T0+45, answered at once (mid-frame), read with the next beat's frame at T0+66 + 6.
        g.append(f"{hms(T0 + 45)} [gateway] 127.0.0.1:1 C→S chunk 01A5000000011500")
        g.append(f"{hms(T0 + 45)} [gateway] 127.0.0.1:1 => 0x1c8 action 0x1000 00")
        g.append(f"{hms(T0 + 66)} [gateway] 127.0.0.1:1 => 0x64 move echo 00 object 0x106c")
        c.append({"k": "net_action", "obj": 0x1000, "msgObj": 0x1000, "skill": "0x115", "now": T0 + 72})
        # The player's hit on the beat at T0+99, read 8 ms later.
        g.append(f"{hms(T0 + 99)} [gateway] 127.0.0.1:1 => 0x1cd hit 0x1000 4090")
        c.append({"k": "hit_in", "obj": 0x1000, "target": 0x106c, "now": T0 + 107})
        self.gw = os.path.join(self.dir, "gateway.log")
        self.cl = os.path.join(self.dir, "client.log")
        with open(self.gw, "w", encoding="utf-8") as f:
            f.write("\n".join(g) + "\n")
        with open(self.cl, "w", encoding="utf-8") as f:
            for p in c:
                f.write(json.dumps({"type": "send", "payload": p}) + "\n")

    def test_answers_and_beats_are_told_apart(self):
        ev = hit_latency.read_gateway(self.gw, datetime.date.fromtimestamp(T0 / 1000))
        srcs = [(e["id"], e["obj"], e["src"]) for e in ev if e["dir"] == "out"]
        self.assertEqual(srcs, [(0x1c8, 0x106c, "beat"), (0x1c8, 0x1000, "answer"), (0x64, None, "beat"),
                                (0x1cd, 0x1000, "beat")])

    def test_the_replay_removes_the_wait_for_the_beat(self):
        out = io.StringIO()
        with redirect_stdout(out):
            hit_latency.main(["--gateway-log", self.gw, "--client-log", self.cl])
        text = out.getvalue()
        self.assertIn("0x1c8 player answer: n     1  median   27.0", text)
        self.assertIn("0x1c8 others beat  : n     1  median    7.0", text)
        self.assertIn("0x1cd player beat  : n     1  median    8.0", text)
        self.assertIn("wait for the beat's frame end: n     1  median   21.0", text)
        self.assertIn("after (the client's own wait): n     1  median    6.0", text)


if __name__ == "__main__":
    unittest.main()
