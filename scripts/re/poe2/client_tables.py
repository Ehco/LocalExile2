"""Stage decoded client quest and skill tables. Row indices are the client's foreign keys."""
import json
import os
from pathlib import Path
import subprocess

import dat

BALANCE = r"^data/balance/[^/]*(quest|skill|gem|grantedeffect|actiontype|npctalk|passive|support|statset|spell|projectile)[^/]*\.datc64$"
REFERENCES = {"Stats", "NPCs", "WorldAreas", "MapPins", "BaseItemTypes", "Characters", "CostTypes",
              "BuffDefinitions", "MinionType", "ActionTypes"}
REQUIRED = {"Quest", "QuestStates", "QuestFlags", "NPCTalk", "SkillGems", "GemEffects", "ActiveSkills",
            "GrantedEffects", "GrantedEffectsPerLevel", "GrantedEffectStatSets", "GrantedEffectStatSetsPerLevel"}


def select(paths, schema):
    names = {t["name"].lower(): t["name"] for t in schema["tables"] if t.get("validFor", 3) & 2}
    selected = {Path(p).stem.lower() for p in paths if p.lower().endswith(".datc64")}
    selected -= {"uniquestashlayout", "uniquestashtypes", "touchinteractiontype"}
    return sorted({names[n] for n in selected if n in names} | REFERENCES), sorted(selected - names.keys())


def main():
    paths = subprocess.check_output([os.environ["POE2_STEAMDUMP"], dat.BUNDLES, "--list", BALANCE], encoding="utf-8")
    tables, unknown = select(paths.splitlines(), json.loads(Path(dat.SCHEMA).read_text(encoding="utf-8")))
    if REQUIRED - set(tables):
        raise ValueError(f"Missing client tables: {sorted(REQUIRED - set(tables))}")
    root = Path(__file__).resolve().parents[3] / "data/poe2"
    folder = root / "client-tables"
    folder.mkdir(parents=True, exist_ok=True)
    dat.fetch([f"Data/Balance/{name}.datc64" for name in tables])
    counts = {}
    for name in tables:
        rows = dat.table(name)
        if name in REQUIRED and not rows:
            raise ValueError(f"Empty client table: {name}")
        counts[name] = len(rows)
        with (folder / (name + ".json")).open("w", encoding="utf-8") as stream:
            json.dump(rows, stream, separators=(",", ":"), allow_nan=False)
    manifest = {"rows": counts, "withoutSchema": unknown}
    (root / "client-tables.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"{len(counts)} tables, {sum(counts.values())} rows, no schema for {unknown}")


if __name__ == "__main__":
    main()
