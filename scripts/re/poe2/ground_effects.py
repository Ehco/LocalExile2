"""Writes data/poe2/ground-effects.json: PoE2's ground effect types and their art rows (PORTING-POE2.md, wave 81).

    python scripts/re/poe2/ground_effects.py [out.json]

- "types": every GroundEffectTypes row: its Id (IgnitedGround, ChilledGround, CausticCloud ...) and the BuffDefinitions
  rows it puts on what stands in it (BuffDefinition1, BuffDefinition2: ignited_ground 180, chilled_ground 182,
  caustic_cloud 480 ...).
- "effects": every GroundEffects row: its GroundEffectTypes row, its art variation (column _1: the value of a skill's
  ground_<kind>_art_variation stat, e.g. CGEMudBurrowerVomit's ground_caustic_art_variation 1000), its version (column _2:
  2 for PoE2's art, 1 for the old one), the art's radius (column _4, world units), the AOFile list, its loop animation
  (column _8) and EndEffect ("fadeout"). The client's GroundEffect component reads the row as a u16 (0x141d8ae80, row
  stride 0xeb) and plays the row's animations on the object's Animated (0x141d895a5).

Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(REPO, "data", "poe2", "ground-effects.json")


def main():
    types = [{"row": r["_row"], "id": r["Id"], "buff": r["BuffDefinition1"], "buff2": r["BuffDefinition2"]}
             for r in dat.table("GroundEffectTypes")]
    effects = []
    for r in dat.table("GroundEffects"):
        if r["GroundEffectTypesKey"] is None:
            continue
        effects.append({
            "row": r["_row"], "type": r["GroundEffectTypesKey"], "variation": r["_1"], "version": r["_2"],
            "artRadius": round(r["_4"], 3), "ao": r["AOFile"], "loop": (r["_8"] or [None])[0], "end": r["EndEffect"] or None,
        })
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write('{"types":[\n' + ",\n".join(json.dumps(t, separators=(",", ":")) for t in types) + '\n],\n"effects":[\n'
                + ",\n".join(json.dumps(e, separators=(",", ":"), ensure_ascii=False) for e in effects) + "\n]}\n")
    print(f"{len(types)} types, {len(effects)} effects -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
