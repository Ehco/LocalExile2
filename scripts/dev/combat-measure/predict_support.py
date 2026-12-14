"""Preregister a spell-family prediction from Ice Nova and the extracted support row, then execute the unused Spark case."""
import argparse
import json
import math
from pathlib import Path

from validate import command, digest, read, select, stamp, write_new


def run(root):
    trained = read(root / "baseline")["A-support"]
    sample = select(trained, "damage_roll")[0]
    cast = select(trained, "cast_attempt")[0]
    data = json.loads(Path("data/poe2/gems.json").read_text(encoding="utf8"))
    spark = next(g for g in data["skills"] if g["row"] == 498)
    support = next(g for g in data["skills"] if g["row"] == 4218)
    lo, hi = spark["levels"][0][3]["sets"][0]["damage"]["lightning"]
    factor = cast["data"]["DamageMore"] * (1 + support["levels"][0][3]["support"]["more"]/100)
    lookup = {str(i): math.floor(i*factor+.5) for i in range(lo, hi+1)}
    case = "spark-held"
    rule = "spell-support-applied-on-two-paths"
    path = root / "support-prediction.json"
    if (root / "held-support").exists(): raise FileExistsError("Use a new evidence directory")
    prediction = dict(v=1, rule=rule, case=case, at=stamp(), family="registered spell hit using SpellCast.More",
        formula="round_away(raw * cast.DamageMore * (1+SupportValues.more/100))",
        prerequisites=["same support row, level and compatibility", "no other damage multipliers", "measured projectile must hit"],
        training=[{"event":cast["ref"]},{"event":sample["ref"]}], sources=[
            "src/GameServer.Core/Protocol/Instance/InstanceSessionPoe2.Supports.cs#SupportsCast",
            "src/GameServer.Core/Protocol/Instance/InstanceSessionPoe2.Spells.cs#SpellSupports",
            "data/poe2/gems.json#skills[row=4218].levels[level=1]", "data/poe2/gems.json#skills[row=498].levels[level=1]"],
        quantity="factor applied to each raw lightning roll", unit="multiplier", expected=factor, inputs={"per_roll":lookup},
        counterexamples=[], boundaries=["other support families","damage over time","official server behaviour"])
    write_new(path,prediction)
    seal = digest(path)
    started = stamp()
    command("held-support",root/"held-support")
    hits = select(read(root/"held-support")[case],"damage_roll")
    assert digest(path)==seal
    errors = [{"event":h["ref"],"raw":h["data"]["raw"],"expected_points":lookup[str(h["data"]["raw"])],
               "actual_points":h["data"]["amount"],"error_points":h["data"]["amount"]-lookup[str(h["data"]["raw"])]} for h in hits]
    passed = bool(hits) and all(h["data"]["more"]==factor for h in hits) and all(e["error_points"]==0 for e in errors)
    result = {"v":1, "case":case,"rule":rule,"prediction_sha256":seal,"test_started":started,"finished":stamp(),
              "expected_factor":factor,"observed_factors":sorted({h["data"]["more"] for h in hits}),"comparisons":errors,
              "verdict":"pass" if passed else "fail" if hits else "inconclusive","scope":"emulator spell hits"}
    write_new(root/"support-verdict.json",result)
    findings = [{"category":"directly_verified","case":"A-support","rule":rule,"evidence":[cast["ref"],sample["ref"]]},
                {"category":"held_out_success" if passed else result["verdict"],**result},
                {"category":"untested_extrapolation","case":"official spell multiplier","rule":rule,
                 "missing":"independent matched combat reference"}]
    write_new(root/"support-findings.json",findings)
    if not passed: raise AssertionError(result)


if __name__ == "__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("directory",type=Path)
    run(parser.parse_args().directory)
