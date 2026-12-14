"""Run from repository root after building CombatMeasure in Release. The held case starts only after an exclusive, fsynced prediction."""
import argparse
import datetime
import hashlib
import json
import math
import os
import statistics
import subprocess
import zipfile
from pathlib import Path

PROJECT = "scripts/dev/combat-measure"
RULE = "monster-armour-punch-v1"
CASE = "armour-17"
ARMOUR = 17


def stamp():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def write_new(path, data):
    with path.open("x", encoding="utf8") as f:
        json.dump(data, f, indent=2, allow_nan=False)
        f.flush()
        os.fsync(f.fileno())


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def command(mode, folder):
    subprocess.run(["dotnet", "run", "--project", PROJECT, "-c", "Release", "--no-build", "--", mode, str(folder)], check=True)


def read(folder):
    result = {}
    for path in folder.glob("*.jsonl"):
        events = [json.loads(s) for s in path.read_text().splitlines()]
        assert events[-1]["kind"] == "end" and events[-1]["data"]["dropped"] == 0
        for i, e in enumerate(events, 1):
            assert i == e["seq"] and (e["parent"] is None or 0 < e["parent"] < i)
            e["ref"] = f"{folder.name}/{path.name}#{i}"
        result[events[0]["run"]] = events
    return result


def select(events, kind, **conditions):
    return [e for e in events if e["kind"] == kind and all(e["data"].get(k) == v for k, v in conditions.items())]


def dealt(events, target=4097):
    return [e for e in select(events, "pool", pool="life", cause="damage") if e["target"] == target]


def removed(e):
    return e["data"]["before"] - e["data"]["after"]


def main(root):
    root.mkdir(parents=True, exist_ok=True)
    if not (root / "baseline").exists():
        command("baseline", root / "baseline")
    cases = read(root / "baseline")
    plain = dealt(cases["armour-0"])[0]
    d = select(cases["armour-0"], "attack_defence")[0]["data"]["afterCritical"]
    assert d == removed(plain)
    direct = []
    for a in [0, 1000]:
        event = dealt(cases[f"armour-{a}"])[0]
        observed = removed(event)
        formula = max(1, math.floor(d * (1-min(.75, a/(a+10*d)))+.5))
        assert formula == observed
        direct.append({"armour": a, "damage": observed, "event": event["ref"]})
    prediction = {"v": 1, "rule": RULE, "case": CASE, "at": stamp(), "family": "legacy physical player attack against monster armour",
                  "formula": "max(1, floor(D*(1-min(0.75,A/(A+10*D)))+0.5))",
                  "prerequisites": ["positive integral post-crit D", "CombatRules=true", "no later damage adjustments or overkill",
                                    "same seeded roll, item state, monster life and skill as baseline"],
                  "inputs": {"D": d, "A": ARMOUR}, "quantity": "monster life removed", "unit": "points",
                  "expected": max(1, math.floor(d*(1-min(.75, ARMOUR/(ARMOUR+10*d)))+.5)),
                  "training": direct, "sources": ["src/GameServer.Core/Protocol/Instance/InstanceSessionPoe2.CombatRules.cs#PlayerAttackRoll",
                  "src/GameServer.Core/World/Poe2CombatRules.cs#ArmourReduction"], "counterexamples": [],
                  "boundaries": ["other attack paths", "secondary damage", "unmeasured equipment", "official server equivalence"]}
    path = root / "prediction.json"
    if (root / "held").exists():
        raise FileExistsError("Held result exists. Reproduce in a fresh output directory.")
    write_new(path, prediction)
    commitment = digest(path)
    started = stamp()
    command("held", root / "held")
    assert digest(path) == commitment
    obs = dealt(read(root / "held")[CASE])[0]
    error = removed(obs) - prediction["expected"]
    verdict = {"v": 1, "case": CASE, "rule": RULE, "prediction_sha256": commitment, "test_started": started, "finished": stamp(),
               "observed": removed(obs), "error_points": error, "verdict": "pass" if error == 0 else "fail", "event": obs["ref"],
               "evidence_domain": "emulator session"}
    write_new(root / "verdict.json", verdict)
    summarize(root, cases, direct, verdict, error)


def summarize(root, cases, direct, verdict, error):
    findings = [{"category": "directly_verified", "case": c, "rule": RULE, "evidence": [e["event"]]} for c, e in zip(["armour-0","armour-1000"], direct)]
    findings += [{"category": "held_out_success" if error == 0 else "counterexample", **verdict},
                 {"category": "untested_extrapolation", "rule": RULE, "case": "other monsters, official formula",
                  "missing": "independent capture with known roll, stats and pre/post mitigation"}]
    measurements = {}
    for key in ("A", "A-support", "B", "AB", "BA", "BB"):
        ev = dealt(cases[key])
        measurements[key] = {"life_removed_on_4097": sum(map(removed, ev)), "refs": [e["ref"] for e in ev],
                             "rolls": [e["data"] | {"ref": e["ref"]} for e in select(cases[key], "damage_roll")],
                             "costs": [e["data"]["cost"] for e in select(cases[key], "pool", cause="cost")]}
    assert measurements["A"]["life_removed_on_4097"] != measurements["A-support"]["life_removed_on_4097"]
    full = select(cases["recovery"], "pool", cause="recharge")
    reset = select(cases["recovery"], "recharge_reset")[0]
    assert full and full[-1]["data"]["after"] == full[-1]["data"]["maximum"]
    heal = select(cases["recovery"], "pool", cause="flask")
    cap = select(cases["recovery"], "flask_cap_end")
    flask = select(cases["recovery"], "flask")[0]
    actual = sum(e["data"]["after"]-e["data"]["before"] for e in heal)
    lost = sum(e["data"]["cap_loss"] for e in heal) + sum(e["data"]["remaining"] for e in cap)
    assert actual + lost == flask["data"]["life"]
    overlaps = select(cases["overlap"], "pool", cause="flask")
    during = [e for e in select(cases["overlap"], "pool", cause="damage") if overlaps[0]["t"] <= e["t"] <= overlaps[-1]["t"]]
    assert during
    measurements["overlap"] = {"incoming": [e["ref"] for e in during], "flask": [e["ref"] for e in overlaps]}
    measurements["recovery"] = {"reset": reset["ref"], "eligible_s": full[0]["data"]["eligible"], "first_point_s": full[0]["t"],
        "full_s": full[-1]["t"], "full_ref": full[-1]["ref"], "flask": flask["ref"], "nominal": flask["data"]["life"],
        "actual": actual, "lost_to_cap": lost, "charges_spent": flask["data"]["spent"]}
    findings.append({"category": "discrepancy", "case": "A", "reported_roll_type": select(cases["A"], "damage_roll")[0]["data"]["type"],
        "downstream_elements": dealt(cases["A"])[0]["data"]["elements_used_by_adjust_hit"],
        "evidence": [select(cases["A"], "damage_roll")[0]["ref"], dealt(cases["A"])[0]["ref"]],
        "missing": "typed resistant target and independent reference to establish gameplay impact"})
    write_new(root / "findings.json", findings)
    write_new(root / "measurements.json", measurements)
    command("benchmark", root / "benchmark")
    benchmark = json.loads((root / "benchmark/benchmark.json").read_text())
    off, on = ([t["elapsed_ms"] for t in benchmark["trials"] if t["enabled"] == enabled] for enabled in (False, True))
    write_new(root / "overhead.json", {"scope": benchmark["scope"], "pairs": len(off), "off_median_ms": statistics.median(off),
        "on_median_ms": statistics.median(on), "paired_delta_median_ms": statistics.median(y-x for x,y in zip(off,on)),
        "raw": "benchmark/benchmark.json", "client_frame_cost_ms": None})
    pack_benchmark(root / "benchmark")
    command("extras", root / "extras")
    if error: raise AssertionError(verdict)


def pack_benchmark(folder):
    # Keep benchmark replicas out of the agent query index; retain every raw recorder event.
    streams = sorted(folder.glob("*.jsonl"))
    with zipfile.ZipFile(folder/"streams.zip", "x", zipfile.ZIP_DEFLATED) as out:
        for p in streams:
            out.write(p,p.name)
    with zipfile.ZipFile(folder/"streams.zip") as check:
        assert check.testzip() is None
    for p in streams:
        p.unlink()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    main(parser.parse_args().directory)
