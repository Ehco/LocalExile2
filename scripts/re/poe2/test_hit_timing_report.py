"""Self-check of hit_timing_report.py on a synthetic Frida log and Gateway log (no game needed).

    python scripts/re/poe2/test_hit_timing_report.py          (or: python -m unittest discover scripts/re/poe2 -p "test_*.py")

The fixture is written at run time: the Gateway's log has local HH:MM:SS times, so it is made in this machine's time
zone from the same wall clock as the Frida log.
"""
import csv
import datetime
import io
import json
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stdout

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hit_timing_report as report  # noqa: E402

T0_NOW = 1764482400000          # wall clock of the first record, ms (06:00 UTC: no local midnight in the run)
T0_US = 50_000_000              # QueryPerformanceCounter of the first record, µs
PLAYER, GUARD = 0x1000, 0x106c


def action(p, ident, seq, skill):
    return {"ptr": p, "id": hex(ident), "seq": seq, "flags": "0x8000", "skill": hex(skill)}


class Log:
    def __init__(self):
        self.lines, self.gateway = [], []

    def add(self, ms, **payload):
        payload.update(t=T0_US + int(ms * 1000), now=T0_NOW + int(ms))
        self.lines.append(json.dumps({"type": "send", "payload": payload}))

    def gw(self, ms, text):
        hms = datetime.datetime.fromtimestamp((T0_NOW + ms) / 1000).strftime("%H:%M:%S.%f")[:12]
        self.gateway.append(f"{hms} [gateway] 127.0.0.1:53081 => {text}")


def body_1c8(skill, seq=0xffff):
    # flags 0x0008 (no target object), compact x, y, target x, y (one byte each), u32 skill, u16 sequence, u8
    return "0008" + "0A0B0C0D" + f"{skill:08X}{seq:04X}00"


def body_1cd(target, seq=0xffff):
    # flags 0x4201, kind 0x11 (now + sequence), sequence, compact uint target, u16 0, u8 angle, four build-up bytes
    t = f"{target:02X}" if target < 0x80 else f"{0x80 | target >> 8:02X}{target & 0xff:02X}"
    return f"420111{seq:04X}" + t + "0000" + "40" + "00000000"


def fixture():
    log = Log()
    log.lines.append(json.dumps({"loaded": "scripts/re/frida/poe2-hit-timing.js"}))
    log.add(0, k="ready", script="poe2-hit-timing")
    # Two Rotting Guard swings (server 0x1c8, skill 0x102). Client: melee trail at 604 / 610 ms, our hit at 1250 / 1300.
    for n, (base, trail, hit) in enumerate([(1000, 604, 1250), (4000, 610, 1300)]):
        a = action(f"0xaa{n}", 0xc266, 0xffff, 0x102)
        # The Gateway writes the 0x1c8 21 ms before the client reads it (at base - 1), and its 0x1cd 1240 ms after.
        log.gw(base - 21, f"0x1c8 action 0x{GUARD:x} {body_1c8(0x102)}")
        log.gw(base - 21 + 1240, f"0x1cd hit 0x{GUARD:x} {body_1cd(PLAYER)}")
        log.add(base - 1, k="net_action", obj=GUARD, msgObj=GUARD, skill="0x102", seq=0xffff)
        log.add(base, k="start", obj=GUARD, type=None, source="net", caller="0x14215974a", action=a,
                accepted=True, current=True, queued=False, anim=0)
        log.add(base + 0.2, k="anim", obj=GUARD, asked=1, row=1, before=0, current=a)
        log.add(base + 100, k="event", obj=GUARD, layer2=False, layer=0, kind=0, name="footstep", hash="0xb7cd",
                clipTime=0.1, anim=1, current=a)
        log.add(base + trail, k="event", obj=GUARD, layer2=False, layer=0, kind=0x22, name="melee_trail", hash="0xce65",
                clipTime=0.6, anim=1, current=a)
        log.add(base + hit - 1, k="net_hit", obj=GUARD, msgObj=GUARD, target=PLAYER, seq=0xffff, now_flag=1)
        log.add(base + hit - 0.9, k="hit_in", obj=GUARD, target=PLAYER, seq=0xffff, now_flag=1, current=a)
        log.add(base + hit, k="hit", obj=GUARD, type=None, target=PLAYER, seq=0xffff, now_flag=1, action=a, current=a)
    # The player's own swing (local, skill 0x105, queued 50 ms behind the walk): contact 300 ms, our hit 450 ms.
    p = action("0xbb0", 0x1234, 7, 0x105)
    log.add(7000, k="start", obj=PLAYER, type="Metadata/Characters/Str/StrFourB", source="local", caller="0x141e4e2fb",
            action=p, accepted=True, current=False, queued=True, anim=4)
    log.add(7050, k="anim", obj=PLAYER, asked=1, row=1, before=4, current=p)
    log.add(7050 + 300, k="event", obj=PLAYER, layer2=False, layer=0, kind=0, name="contact", hash="0x9b8d",
            clipTime=0.33, anim=1, current=p)
    log.add(7050 + 450, k="hit", obj=PLAYER, type="Metadata/Characters/Str/StrFourB", target=GUARD, seq=7, now_flag=1,
            action=p, current=p)
    # A refused start: never paired.
    log.add(9000, k="start", obj=GUARD, type=None, source="net", caller="0x14215974a",
            action=action("0xcc0", 0xc266, 0xffff, 0x102), accepted=False, current=False, queued=False, anim=1)
    log.gateway.insert(0, "17:00:00.000 [gateway] 127.0.0.1:53081 monster-trace 1764482400000 spawn 4204 10,11 "
                          "Metadata/Monsters/Zombies/Farmer/FarmerZombieMedium")
    return log


class HitTimingReportTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        log = fixture()
        self.client = os.path.join(self.dir.name, "hit-timing.log")
        self.gateway = os.path.join(self.dir.name, "gateway.log")
        with open(self.client, "w", encoding="utf-8") as f:
            f.write("\n".join(log.lines) + "\n")
        with open(self.gateway, "w", encoding="utf-8") as f:
            f.write("\n".join(log.gateway) + "\n")

    def tearDown(self):
        self.dir.cleanup()

    def test_pairs_each_action_with_its_contact_and_our_hit(self):
        actions = report.pair(report.read_client(self.client), report.CONTACT_NAMES)
        self.assertEqual(3, len(actions))   # the refused start is not an action
        guard = [a for a in actions if a["obj"] == GUARD]
        self.assertEqual([604, 610], [round(a["contact_ms"]) for a in guard])
        self.assertEqual(["melee_trail", "melee_trail"], [a["contact"] for a in guard])
        self.assertEqual([1250, 1300], [round(a["hit_ms"]) for a in guard])
        player = next(a for a in actions if a["obj"] == PLAYER)
        self.assertEqual("queued", player["begin_how"])
        self.assertAlmostEqual(50, player["queued_ms"], places=3)
        self.assertAlmostEqual(300, player["contact_ms"], places=3)
        self.assertAlmostEqual(450, player["hit_ms"], places=3)

    def test_gateway_hit_offsets_and_transit(self):
        records = report.read_client(self.client)
        actions = report.pair(records, report.CONTACT_NAMES)
        day = datetime.date.fromtimestamp(T0_NOW / 1000)
        gw_actions, gw_hits, names = report.read_gateway(self.gateway, day)
        self.assertEqual(2, len(gw_actions))
        self.assertEqual(0x102, gw_actions[0]["skill"])
        self.assertEqual(PLAYER, gw_hits[0]["target"])
        self.assertEqual("Metadata/Monsters/Zombies/Farmer/FarmerZombieMedium", names[GUARD])
        report.add_gateway(actions, records, gw_actions, gw_hits)
        guard = [a for a in actions if a["obj"] == GUARD]
        self.assertEqual([1240, 1240], [a["gw_hit_ms"] for a in guard])
        self.assertEqual([20, 20], [a["transit_ms"] for a in guard])

    def test_summary_table_and_csv(self):
        out = io.StringIO()
        csv_path = os.path.join(self.dir.name, "hit-timing.csv")
        with redirect_stdout(out):
            code = report.main([self.client, "--gateway-log", self.gateway, "--csv", csv_path, "--dat-cache",
                                os.path.join(self.dir.name, "no-cache")])
        self.assertEqual(0, code)
        text = out.getvalue()
        self.assertIn("monsters hit the player", text)
        self.assertIn("player hits monsters", text)
        with open(csv_path, encoding="utf-8") as f:
            rows = list(csv.DictReader(f))
        self.assertEqual(2, len(rows))
        guard = next(r for r in rows if r["direction"] == "monsters hit the player")
        self.assertEqual("Metadata/Monsters/Zombies/Farmer/FarmerZombieMedium", guard["attacker"])
        self.assertEqual("0x102", guard["skill"])
        self.assertEqual("2", guard["count"])
        self.assertAlmostEqual(607.0, float(guard["contact_mean"]), places=3)
        self.assertAlmostEqual(604.0, float(guard["contact_min"]), places=3)
        self.assertAlmostEqual(1275.0, float(guard["hit_mean"]), places=3)
        self.assertAlmostEqual(668.0, float(guard["delta_mean"]), places=3)
        self.assertAlmostEqual(646.0, float(guard["delta_min"]), places=3)
        self.assertAlmostEqual(690.0, float(guard["delta_max"]), places=3)
        self.assertAlmostEqual(1240.0, float(guard["server_hit_mean"]), places=3)
        player = next(r for r in rows if r["direction"] == "player hits monsters")
        self.assertEqual("StrFourB", player["attacker"])
        self.assertAlmostEqual(150.0, float(player["delta_mean"]), places=3)
        # Playback rate at the contact: 0.33 s of clip in the 300 ms since PlayAnimation.
        self.assertAlmostEqual(1.1, float(player["rate_mean"]), places=3)
        with open(os.path.join(self.dir.name, "hit-timing-actions.csv"), encoding="utf-8") as f:
            detail = list(csv.DictReader(f))
        self.assertEqual(3, len(detail))

    def test_compact_codecs(self):
        self.assertEqual((0x1000, 2), report.compact_uint(bytes([0x90, 0x00]), 0))
        self.assertEqual((0x6c, 1), report.compact_uint(bytes([0x6c]), 0))
        self.assertEqual((-1, 1), report.compact_int(bytes([0x7f]), 0))
        # A real line of gateway-hitsync-session.log (2026-11-29): the Rotting Guard 0x106c's swing.
        body = report.parse_action_body("04880000100084D1827484D7826C00000102FFFF00")
        self.assertEqual((0x1000, 0x102, 0xffff), (body["target"], body["skill"], body["seq"]))

    def test_requested_durations(self):
        # Spark's Wand clips (player-clips.json): _01 1000 ms contact 425, _02 750 ms contact 386. Live 2026-12-01 the
        # contact fired at clip 0.425 s some 395 ms in: the 1000 ms clip, asked for 0.395 × 1.0 / 0.425 = 0.929 s.
        clips = {"animations": {"SparkAdditive": [299, True]},
                 "characters": {"IntFour.act": {"Wand": {"SparkAdditive": 0}}},
                 "chains": [[[{"clip": "a|01"}, {"clip": "a|02"}]]],
                 "clips": {"a|01": {"length": 1000, "contact": [425]}, "a|02": {"length": 750, "contact": [386]}}}
        def act(contact_ms, clip_s):
            return {"obj": PLAYER, "type": "Metadata/Characters/Int/IntFour", "source": "net", "skill": "0x115",
                    "contact": "contact", "contact_ms": contact_ms, "contact_clip_s": clip_s, "contact_anim": 299}
        got = report.requested_durations([act(395.0, 0.425), act(395.0, 0.425), act(360.0, 0.386)], clips)["0x115"]
        self.assertAlmostEqual(0.929, got["median_s"], places=3)
        self.assertEqual([750, 1000], got["clip_lengths_ms"])
        self.assertAlmostEqual(0.6995, got["duration_s"]["min"], places=3)   # the 750 ms clip at 0.7 s


if __name__ == "__main__":
    unittest.main()
