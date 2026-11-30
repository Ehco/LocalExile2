"""Writes data/poe2/mtx-looks.json: what each worn cosmetic draws (PORTING-POE2.md, wave 94).

    python scripts/re/poe2/mtx_looks.py [Bundles2 folder]

The worn table (S->C 0x226) only marks a cosmetic worn; the model draws what the player object's Inventories
component carries (InstanceEquipmentPoe2.Worn). Each Inventories record has two cosmetic references before its own
art: (u16 ItemVisualIdentity HASH16, u32 MTXTypeGameSpecific HASH32, u8) read by 0x1426d6520 into +0x18 (a skin, an
attachment, a character effect) and (u16 ItemVisualEffect HASH16, u32 HASH32, u8) read by 0x1426d66f0 into +0x40 (a
weapon effect); both look the HASH32 up in Data/Balance/MTXTypeGameSpecific.dat (string 0x142f92860).

Written from the game data:
- "slots": each MicrotransactionSlot row: {"id", "name", "model": the visual slot it dresses (column _7, the
  Inventories visual slot: Weapon1 0 ... Amulet1 17, cosmetic-only 7 back, 18 character effect, 19 footprints,
  20/21 helmet attachments, 22 hip, 26 character skin; 31 = none, written null), "group": column _11 (what
  ItemisedVisualEffect _8 names), "weaponEffect": the slot's kind is a weapon effect (group 2)}.
- "looks": per MtxTypes HASH32 with an ItemisedVisualEffect or Pet row: {"hash", "visual": ItemVisualIdentity HASH16
  (0 none), "effect": ItemVisualEffect HASH16 (0 none), "groups": its slot groups, "stats": [[Stats row + 1, value]]
  (the client's stat keys), and for a pet "pet": {"row": Pet row, "type": its object type, "components": the
  components the client deserializes (.ot chain, Positioned first, parents first), "model": Animated's
  animated_object, "sharedStates": StateMachine's shared states}}.

Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
sys.path.insert(0, HERE)
BUNDLES = sys.argv[1] if len(sys.argv) > 1 else None
if BUNDLES:
    os.environ["POE2_BUNDLES"] = BUNDLES
sys.argv = sys.argv[:1] + ([BUNDLES] if BUNDLES else [])
import dat  # noqa: E402
import ot_components  # noqa: E402
import monster_varieties  # noqa: E402  (fetch and load of .ot chains from the Steam bundles)

OUT = os.path.join(dat.REPO, "data", "poe2", "mtx-looks.json")
NO_SLOT = 31
WEAPON_EFFECT_GROUP = 2


def hash16s(name):
    return [r.get("HASH16") or 0 for r in dat.table(name)]


def main():
    specific = [r["HASH32"] for r in dat.table("MtxTypeGameSpecific")]
    shop = {r["HASH32"] for r in dat.table("MtxTypes")} & set(specific)
    identities = hash16s("ItemVisualIdentity")
    effects = hash16s("ItemVisualEffect")

    slots = [{"id": r["Id"], "name": r["SlotName"] or r["Name"] or "", "model": None if r["_7"] in (None, NO_SLOT) else r["_7"],
              "group": r["_11"], "weaponEffect": r["_11"] == WEAPON_EFFECT_GROUP}
             for r in dat.table("MicrotransactionSlot")]

    looks = {}
    for r in dat.table("ItemisedVisualEffect"):
        if r["Mtx"] is None or r["Mtx"] >= len(specific) or specific[r["Mtx"]] not in shop:
            continue
        h = specific[r["Mtx"]]
        if h in looks:  # the first row of a cosmetic wins, as the Gateway's CosmeticEffects
            continue
        stats = [[s + 1, v] for s, v in zip(r["Stats"] or [], r["_7"] or [])]
        looks[h] = {"hash": h,
                    "visual": identities[r["VisualIdentity"]] if r["VisualIdentity"] is not None else 0,
                    "effect": effects[r["VisualEffect"]] if r["VisualEffect"] is not None else 0,
                    "groups": r["_8"] or [], "stats": stats}

    pets = [(i, r) for i, r in enumerate(dat.table("Pet"))
            if r["MtxTypeGameSpecific"] is not None and r["MtxTypeGameSpecific"] < len(specific)
            and specific[r["MtxTypeGameSpecific"]] in shop]
    files = monster_varieties.load([r["Id"] for _, r in pets])
    skipped = 0
    for i, r in pets:
        h = specific[r["MtxTypeGameSpecific"]]
        m = ot_components.merge(r["Id"], files, {})
        if m["missing"]:
            skipped += 1
            print(f"{r['Id']}: .ot missing for {', '.join(m['missing'])}", file=sys.stderr)
            continue
        look = looks.setdefault(h, {"hash": h, "visual": 0, "effect": 0, "groups": [], "stats": []})
        look["pet"] = {"row": i, "type": r["Id"], "components": m["components"][:m["read"]],
                       "model": m["animated_object"], "sharedStates": m["shared_states"],
                       "sharedTimers": len(m["shared_timers"] or [])}

    rows = sorted(looks.values(), key=lambda x: x["hash"])
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write('{"slots": [\n' + ",\n".join(" " + json.dumps(s, separators=(",", ":")) for s in slots) + "\n],\n")
        f.write('"looks": [\n' + ",\n".join(" " + json.dumps(r, separators=(",", ":")) for r in rows) + "\n]}\n")
    with_pet = sum(1 for r in rows if "pet" in r)
    print(f"{len(slots)} slots, {len(rows)} looks ({with_pet} pets, {skipped} pets without .ot) -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
