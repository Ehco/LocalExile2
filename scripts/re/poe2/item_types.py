"""Writes data/poe2/item-types.json: the PoE2 item types the server drops (PORTING-POE2.md, wave 25), with what the item
data needs.

    python scripts/re/poe2/item_types.py

- The types: every BaseItemTypes row under Metadata/Items/Currency/, Metadata/Items/Gems/ and Metadata/Items/Gem/ (the gems,
  wave 30) and Metadata/Items/Flasks/ (the flasks, wave 32), Metadata/Items/Weapons/, Armours/, Rings/, Amulets/, Belts/ and Quivers/ (the
  equipment, wave 33) with a name players see (not "[DNT]" or another bracketed name), and the QuestItems rows' bases
  under Metadata/Items/QuestItems/ (the quest rewards' items, wave 50); since wave 70 also the runes, soul cores and
  talismans (Metadata/Items/SoulCores/: "socketable" {level, type, jewellery, effects [{category, itemClasses, stats}]}),
  jewels, waystones ("waystoneTier"), precursor tablets and relics, each with its itemClass and className, as the flasks
  and charms.
- Wave 70 per base: requirements {strength, dexterity, intelligence} (AttributeRequirements, left out when all are 0),
  block (ShieldTypes), spirit (ItemSpirit, the sceptres), weapon.reloadMs (crossbows), armour.movementPercent, and a
  charm's flask.buffs [{id (BuffDefinitions), values}] (UtilityFlaskBuffs), and runeSockets (the .it chain's Sockets
  socket_info: the most augment sockets the base may have).
- hash: the row's HASH32, the item data's first u32 (the reader 0x1421ecfc0 looks the type up by it).
- visualIdentity: the ItemVisualIdentity row's HASH16, the Base component's first u16 (0x1425a0e50).
- components: the .it chain merged as ot_components.merge_items does for PoE1 (parent-first, nothing first, "client"
  blocks not read): the reader calls each component's vtable +0x28 in this order. Currency is Base, Usable, Stack.
- maxStack: CurrencyItems StackSize (1 without a row).
- tags: the Tags Ids a mod's spawn weights look for (wave 39): the .it chain's Base `tag` entries, parents first, then the
  row's own Tags (the Withered Wand: default, wand, onehand, no_fire_spell_mods ...).
- implicits: the row's Implicit_Mods (wave 42), each {id, hash (HASH16), stats: [{id, min, max}]}; left out without any.

Every piece of equipment has itemClass, className, stance and wieldable (as the starting weapons below; what equipping it
shows on the model and gives the hands, wave 39); a weapon has weapon (WeaponTypes) and attack (its class's basic attack,
or null), an armour armour (ArmourTypes: armour, evasion, energyShield).

A weapon that grants a skill by itself (ItemInherentSkills: wands, staves ...) has "grants": the skill's GrantedEffects row,
name, cast time and per level [level, GEPL row, GESSPL row, minimum and maximum spell damage].

The classes' starting weapons (Characters StartWeapons, wave 26) are added with:
- itemClass: the ItemClasses row (the visible item's type is this + 1); stance: the ItemStances row named after the
  class, or null; wieldable: the WieldableClasses row of that class (the client's main_hand_weapon_type enum);
- weapon: WeaponTypes damage, attack time (ms), reach and critical chance (null for wands, which have no row);
- startingClasses: the Characters rows that start with it;
- attack: the basic attack the weapon gives (ActiveSkills player_melee_<class>, its GrantedEffects "...Player" row):
  the GEPL and GESSPL rows at level 1, or null for weapons without one (wands, staves, bows, crossbows).

Files come from the Steam bundles through scripts/re/poe2/steamdump and are cached in Tools/re/out/poe2.
"""
import json
import os
import re
import sys

import dat

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import ot_components  # noqa: E402  (parse and merge of .ot/.it files)

OUT = os.path.join(dat.REPO, "data", "poe2", "item-types.json")
PREFIX = "Metadata/Items/Currency/"
# The skill, support and uncut gems (wave 30): the gem window cuts an uncut gem into a skill gem that sits in a skill slot.
GEM_PREFIXES = ("metadata/items/gems/", "metadata/items/gem/")
# The flasks (wave 32): life and mana flasks, with Flasks.datc64 and ComponentCharges.datc64 values.
FLASK_PREFIX = "Metadata/Items/Flasks/"
# The equipment (wave 33): weapons, armours and jewellery, with WeaponTypes and ArmourTypes values.
GEAR_PREFIXES = ("Metadata/Items/Weapons/", "Metadata/Items/Armours/", "Metadata/Items/Rings/", "Metadata/Items/Amulets/",
                 "Metadata/Items/Belts/", "Metadata/Items/Quivers/")
# The quest items (wave 50): Base and Quest (AbstractQuestItem.it), no stack.
QUEST_PREFIX = "Metadata/Items/QuestItems/"
# The .it the client gives every quest item with a QuestItems Script (see main).
USABLE_QUEST_ITEM = "Metadata/Items/QuestItems/AbstractUsableQuestItem"
# Wave 70: runes, soul cores and talismans (Base, Stack, SoulCore; SoulCores / SoulCoreStats values), jewels (Base,
# LocalStats, Mods), waystones (Metadata/Items/Maps/MapKeyTier*: Base, LocalStats, Mods, Quality, Map), precursor
# tablets (Metadata/Items/TowerAugment/) and relics (Metadata/Items/Relics/).
OTHER_PREFIXES = ("Metadata/Items/SoulCores/", "Metadata/Items/Jewels/", "Metadata/Items/Maps/MapKeyTier",
                  "Metadata/Items/TowerAugment/", "Metadata/Items/Relics/")


def load(types):
    """Parsed .it files of the types and their extends chains (types without a file are left out)."""
    files, frontier = {}, sorted(set(types))
    while frontier:
        dat.fetch([p + ".it" for p in frontier])
        nxt = []
        for p in frontier:
            f = dat.cached(p + ".it")
            if not os.path.exists(f):
                continue
            b = open(f, "rb").read()
            files[p] = ot_components.parse(b.decode("utf-16") if b[:2] in (b"\xff\xfe", b"\xfe\xff") else b.decode("utf-8"))
            nxt += [e for e in files[p]["extends"] if e != "nothing" and e not in files]
        frontier = sorted(set(nxt))
    return files


# The basic melee attack of each starting weapon's class (ActiveSkills Id).
MELEE = {"One Hand Mace": "player_melee_1hmace", "One Hand Axe": "player_melee_1haxe",
         "One Hand Sword": "player_melee_1hsword", "Dagger": "player_melee_dagger", "Flail": "player_melee_flail",
         "Spear": "player_melee_spear", "Warstaff": "player_melee_quarterstaff",
         "Two Hand Mace": "player_melee_2hmace", "Two Hand Axe": "player_melee_2haxe",
         "Two Hand Sword": "player_melee_2hsword", "Claw": "player_melee_claw",
         # The ranged weapons' basic attacks (K2): Bow Shot and Crossbow Shot fire a projectile ("projectile": true).
         "Bow": "player_melee_bow", "Crossbow": "player_melee_crossbow"}
RANGED = {"Bow", "Crossbow"}


def starting_weapons(bases):
    """Extra fields of the classes' starting weapons, by BaseItemTypes row."""
    classes, stances = dat.table("ItemClasses"), {r["Id"]: r["_row"] for r in dat.table("ItemStances")}
    weapons = {r["BaseItemType"]: r for r in dat.table("WeaponTypes")}
    wieldable = {r["ItemClass"]: r["_row"] for r in dat.table("WieldableClasses")}
    active = {r["Id"]: r["_row"] for r in dat.table("ActiveSkills")}
    effects = dat.table("GrantedEffects")
    per_level = {(r["GrantedEffect"], r["Level"]): r["_row"] for r in dat.table("GrantedEffectsPerLevel")}
    stat_sets = {(r["StatSet"], r["GemLevel"]): r["_row"] for r in dat.table("GrantedEffectStatSetsPerLevel")}
    out = {}
    for c in dat.table("Characters"):
        for row in c["StartWeapons"]:
            if row in out:
                out[row]["startingClasses"].append(c["_row"])
                continue
            klass = classes[bases[row]["ItemClass"]]["Id"]
            w = weapons.get(row)
            attack = None
            if klass in MELEE:
                e = next(e for e in effects if e["ActiveSkill"] == active[MELEE[klass]] and e["Id"].endswith("Player"))
                attack = {"effectsPerLevelRow": per_level[(e["_row"], 1)], "statSetsPerLevelRow": stat_sets[(e["StatSet"], 1)],
                          **({"projectile": True} if klass in RANGED else {})}
            out[row] = {"itemClass": bases[row]["ItemClass"], "stance": stances.get(klass.replace(" ", "")),
                        "wieldable": wieldable.get(bases[row]["ItemClass"]),
                        "weapon": w and {"minimumDamage": w["DamageMin"], "maximumDamage": w["DamageMax"],
                                         "attackMs": w["Speed"], "range": w["RangeMax"], "critical": w["CritChance"]},
                        "startingClasses": [c["_row"]], "attack": attack}
    return out


def granted_skills():
    """The skill a weapon grants by itself (ItemInherentSkills: the Withered Wand's Chaos Bolt), by BaseItemTypes row:
    its GrantedEffects row and Id, ActiveSkills name, cast time (ms) and per level [level, GEPL row, GESSPL row,
    minimum, maximum spell damage] (the GESSPL's spell_minimum/maximum_base_*_damage, summed over damage types)."""
    gems, gem_effects, effects = dat.table("SkillGems"), dat.table("GemEffects"), dat.table("GrantedEffects")
    active, stats = dat.table("ActiveSkills"), [r["Id"] for r in dat.table("Stats")]
    per_level = {}
    for r in dat.table("GrantedEffectsPerLevel"):
        per_level.setdefault(r["GrantedEffect"], {})[r["Level"]] = r["_row"]
    sets = {}
    for r in dat.table("GrantedEffectStatSetsPerLevel"):
        sets[(r["StatSet"], r["GemLevel"])] = r
    out = {}
    for r in dat.table("ItemInherentSkills"):
        if not r["SkillsGranted"]:
            continue
        fx = gem_effects[gems[r["SkillsGranted"][0]]["GemEffects"][0]]
        if fx["GrantedEffect"] is None:
            continue
        e = effects[fx["GrantedEffect"]]
        levels = []
        for level, gepl in sorted(per_level.get(e["_row"], {}).items()):
            s = sets.get((e["StatSet"], level))
            if s is None:
                continue
            names = [stats[k] for k in s["FloatStats"] or []]
            values = s["BaseResolvedValues"] or []
            damage = lambda side: sum(v for n, v in zip(names, values) if n.startswith(f"spell_{side}_base_") and n.endswith("_damage"))
            levels.append([level, gepl, s["_row"], damage("minimum"), damage("maximum")])
        if levels:
            skill = active[e["ActiveSkill"]] if e["ActiveSkill"] is not None else None
            out[r["BaseItemType"]] = {"grants": {"effect": e["_row"], "id": e["Id"], "name": skill and skill["DisplayedName"],
                                                 "castMs": e["CastTime"], "levels": levels}}
    return out


def gear_values(bases):
    """Extra fields of every weapon, armour and piece of jewellery, by BaseItemTypes row: the item class and its name,
    the ItemStances row and WieldableClasses row of the class (what equipping it shows and swings: wands, sceptres,
    rings ... too, which have no WeaponTypes or ArmourTypes row), the WeaponTypes values and the class's basic attack for
    a weapon, the ArmourTypes values for an armour (waves 33 and 39)."""
    classes, stances = dat.table("ItemClasses"), {r["Id"]: r["_row"] for r in dat.table("ItemStances")}
    wieldable = {r["ItemClass"]: r["_row"] for r in dat.table("WieldableClasses")}
    attacks = basic_attacks()
    out = {}
    for r in bases:
        if r["Id"].startswith(GEAR_PREFIXES) and r["ItemClass"] is not None:
            klass = classes[r["ItemClass"]]["Id"]
            out[r["_row"]] = {"itemClass": r["ItemClass"], "className": klass, "stance": stances.get(klass.replace(" ", "")),
                              "wieldable": wieldable.get(r["ItemClass"])}
    for w in dat.table("WeaponTypes"):
        row = w["BaseItemType"]
        out.setdefault(row, {}).update({"weapon": {"minimumDamage": w["DamageMin"], "maximumDamage": w["DamageMax"],
                                                   "attackMs": w["Speed"], "range": w["RangeMax"], "critical": w["CritChance"]},
                                        "attack": attacks.get(out[row].get("className"))})
    for a in dat.table("ArmourTypes"):
        row = a["BaseItemType"]
        out.setdefault(row, {})["armour"] = {"armour": a["Armour"], "evasion": a["Evasion"], "energyShield": a["EnergyShield"],
                                             **({"movementPercent": a["IncreasedMovementSpeed"]} if a["IncreasedMovementSpeed"] else {})}
    # Wave 70: a shield's or buckler's block chance (ShieldTypes Block, percent), a sceptre's Spirit (ItemSpirit), a
    # crossbow's reload time (WeaponTypes ReloadTime, ms) and every base's attribute requirements (AttributeRequirements:
    # Str, Dex, Int; the level 1 bases need none).
    for s in dat.table("ShieldTypes"):
        if s["BaseItemType"] in out:
            out[s["BaseItemType"]]["block"] = s["Block"]
    for s in dat.table("ItemSpirit"):
        if s["BaseItemType"] in out:
            out[s["BaseItemType"]]["spirit"] = s["SpiritGranted"]
    for w in dat.table("WeaponTypes"):
        if w["ReloadTime"] and w["BaseItemType"] in out:
            out[w["BaseItemType"]]["weapon"]["reloadMs"] = w["ReloadTime"]
    for a in dat.table("AttributeRequirements"):
        if a["BaseItemType"] in out and (a["ReqStr"] or a["ReqDex"] or a["ReqInt"]):
            out[a["BaseItemType"]]["requirements"] = {"strength": a["ReqStr"], "dexterity": a["ReqDex"], "intelligence": a["ReqInt"]}
    for row, extra in out.items():
        if "className" not in extra:
            extra.update({"itemClass": bases[row]["ItemClass"], "className": classes[bases[row]["ItemClass"]]["Id"],
                          "wieldable": wieldable.get(bases[row]["ItemClass"])})
    return out


def basic_attacks():
    """The basic melee attack of each weapon class with one (MELEE): its GEPL and GESSPL rows at level 1."""
    active = {r["Id"]: r["_row"] for r in dat.table("ActiveSkills")}
    effects = dat.table("GrantedEffects")
    per_level = {(r["GrantedEffect"], r["Level"]): r["_row"] for r in dat.table("GrantedEffectsPerLevel")}
    stat_sets = {(r["StatSet"], r["GemLevel"]): r["_row"] for r in dat.table("GrantedEffectStatSetsPerLevel")}
    out = {}
    for klass, skill in MELEE.items():
        e = next(e for e in effects if e["ActiveSkill"] == active[skill] and e["Id"].endswith("Player"))
        out[klass] = {"effectsPerLevelRow": per_level[(e["_row"], 1)], "statSetsPerLevelRow": stat_sets[(e["StatSet"], 1)],
                      **({"projectile": True} if klass in RANGED else {})}
    return out


def implicit_mods(bases):
    """The implicit mods of every row with BaseItemTypes Implicit_Mods (wave 42: the Iron Ring's RingImplicitPhysicalDamage1,
    Mods row 1586), by BaseItemTypes row: per mod its Id, HASH16 and stats as mods.py writes them (Stat1..Stat8 up to the
    first empty one, the count the client reads), each {id, min, max}."""
    mods, stats = dat.table("Mods"), [r["Id"] for r in dat.table("Stats")]
    out = {}
    for r in bases:
        implicits = []
        for k in r["Implicit_Mods"] or []:
            m, rolled = mods[k], []
            for i in range(1, 9):
                key = m[f"Stat{i}"]
                if key is None:
                    break
                lo, hi = m[f"Stat{i}Value"]
                rolled.append({"id": stats[key], "min": min(lo, hi), "max": max(lo, hi)})
            implicits.append({"id": m["Id"], "hash": m["HASH16"], "stats": rolled})
        if implicits:
            out[r["_row"]] = {"implicits": implicits}
    return out


def flask_values():
    """Extra fields of the flasks, by BaseItemTypes row: Flasks (life / mana per use, the recovery time in tenths of a
    second) and ComponentCharges (the charges and what a use costs)."""
    out = {}
    # A charm (Type 3, wave 70) names its effect through UtilityBuff: UtilityFlaskBuffs rows, each a BuffDefinitions row
    # (the Thawing Charm's utility_charm_freeze_immunity) with its stat values; its "recovery" is the buff's duration.
    buffs, utility = dat.table("BuffDefinitions"), dat.table("UtilityFlaskBuffs")
    for f in dat.table("Flasks"):
        out[f["BaseItemType"]] = {"flask": {"type": f["Type"], "lifePerUse": f["LifePerUse"], "manaPerUse": f["ManaPerUse"],
                                            "recoveryTenths": f["RecoveryTime"],
                                            **({"buffs": [{"id": buffs[utility[k]["BuffDefinition"]]["Id"],
                                                           "values": utility[k]["StatValues"]} for k in f["UtilityBuff"]]}
                                               if f["UtilityBuff"] else {})}}
    ids = {r["Id"]: r["_row"] for r in dat.table("BaseItemTypes")}
    for c in dat.table("ComponentCharges"):
        row = ids.get(c["BaseItemTypesKey"])
        if row is not None and row in out:
            out[row]["flask"].update({"maxCharges": c["MaxCharges"], "perCharge": c["PerCharge"]})
    return out


def socketable_values():
    """Wave 70: a rune's, soul core's or talisman's SoulCores values, by BaseItemTypes row: its level requirement, type
    (SoulCoreTypes Id: Rune, SoulCore ...) and per SoulCoreStatCategories entry (the item it is socketed in: Martial
    Weapon, Caster Weapon, Armour ...) the stats it gives, each {id, value}."""
    stats, types = [r["Id"] for r in dat.table("Stats")], dat.table("SoulCoreTypes")
    categories = dat.table("SoulCoreStatCategories")
    per_core = {}
    for s in dat.table("SoulCoreStats"):
        per_core.setdefault(s["SoulCore"], []).append(
            {"category": categories[s["StatCategory"]]["Id"] if s["StatCategory"] is not None else None,
             "itemClasses": categories[s["StatCategory"]]["TargetItemClasses"] if s["StatCategory"] is not None else [],
             "stats": [{"id": stats[k], "value": v} for k, v in zip(s["Stats"], s["StatsValues"])]})
    out = {}
    for c in dat.table("SoulCores"):
        out[c["BaseItemType"]] = {"socketable": {"level": c["RequiredLevel"],
                                                 "type": types[c["Type"]]["Id"] if c["Type"] is not None and c["Type"] < len(types) else None,
                                                 "jewellery": c["CanSocketInJewellery"], "effects": per_core.get(c["_row"], [])}}
    return out


def rune_sockets(chain):
    """Wave 70: the most augment (rune) sockets a base may have, from its .it chain's Sockets `socket_info` (the child's
    wins): "count:item level:weight" entries, so "1:5:100 2:5:100" (AbstractBodyArmour, AbstractTwoHandWeapon,
    AbstractStaff) gives 2 and "1:5:100" (AbstractArmour, AbstractWeapon, AbstractWand, AbstractSceptre) 1. Jewellery's,
    belts' and quivers' "0:1:1 1:9999:100 ..." need an item level no item has: 0. None without a socket_info."""
    info = None
    for p in chain:
        f = dat.cached(p + ".it")
        if not os.path.exists(f):
            continue
        b = open(f, "rb").read()
        m = re.search(r'socket_info\s*=\s*"([^"]*)"', b.decode("utf-16") if b[:2] in (b"\xff\xfe", b"\xfe\xff") else b.decode("utf-8"))
        if m:
            info = m.group(1)
    if info is None:
        return None
    counts = [int(c) for c, level, _ in (e.split(":") for e in info.split()) if int(level) <= 100]
    return max(counts, default=0)


def waystone_values():
    """Wave 70: a waystone's tier (Maps Tier), by BaseItemTypes row."""
    return {m["BaseItemType"]: {"waystoneTier": m["Tier"]} for m in dat.table("Maps")}


def main():
    bases = dat.table("BaseItemTypes")
    starts = starting_weapons(bases)
    rows = [r for r in bases if (r["Id"].startswith((PREFIX, FLASK_PREFIX, *GEAR_PREFIXES, *OTHER_PREFIXES))
                         or r["Id"].lower().startswith(GEM_PREFIXES))
            and r["Name"] and not r["Name"].startswith("[")]
    socketables = socketable_values()
    waystones = waystone_values()
    flasks = flask_values()
    gear = gear_values(bases)
    grants = granted_skills()
    implicits = implicit_mods(bases)
    rows += [bases[row] for row in sorted(starts)]
    # The quest items (wave 50): the QuestItems rows' bases under Metadata/Items/QuestItems/ (the Books of
    # Specialisation, Candlemass' Essence, the Gembloom Skull ...), which quest rewards give; quests.json "questItems"
    # has the flags they set.
    quest = {r["BaseItemType"] for r in dat.table("QuestItems") if r["BaseItemType"] is not None}
    rows += [bases[row] for row in sorted(quest) if bases[row]["Id"].startswith(QUEST_PREFIX)
             and bases[row]["Name"] and not bases[row]["Name"].startswith("[")]
    # Several campaign and endgame reward bases live outside the usual quest folders.
    rewards = {r["Reward"] for r in dat.table("QuestRewards")
               if r["RewardOffer"] is not None and r["Reward"] is not None}
    rows += [bases[i] for i in sorted(rewards - {r["_row"] for r in rows})
             if bases[i]["Name"] and not bases[i]["Name"].startswith("[")]
    visuals = dat.table("ItemVisualIdentity")
    classes = dat.table("ItemClasses")
    tag_ids = [t["Id"] for t in dat.table("Tags")]
    stacks = {r["BaseItemType"]: r["StackSize"] for r in dat.table("CurrencyItems") if r["BaseItemType"] is not None}
    # The vendor price (Poe2Shops.ItemValue): GoldBaseTypePrices Cost, and BaseItemTypes' unnamed bool at +0x102 (column
    # 25), which the client's sell price 0x1426fb8e0 reads as "not sellable" (GoldCoin, the gamble bases).
    gold = {r["BaseItemType"]: r["Cost"] for r in dat.table("GoldBaseTypePrices")}
    # A quest item with a QuestItems Script (skill_book, consume_quest_item_create_item ...: one the player uses) is built
    # by the client from AbstractUsableQuestItem (Base, Quest, Usable, Stack), not from its row's InheritsFrom: the
    # QuestItems pass 0x1426de0e0 (from 0x1421fe240) walks the 0xc2-byte rows and, for each whose Script (+0x66) is not
    # empty, registers the row's base with "Metadata/Items/QuestItems/AbstractUsableQuestItem" (0x1426de3e5 ->
    # 0x1426de9b0). So its item data carries the Stack's u16: Beira's head (CroneDrop) sent as Base, Quest left the
    # WorldItem two bytes short and the client threw BufferUnderflow in the next component, InteractionAction
    # (0x141d8eb30), at the kill (live 2026-12-01, client-beira-kill.dmp).
    usable = {r["BaseItemType"] for r in dat.table("QuestItems") if r["BaseItemType"] is not None and r["Script"]}
    files = load([r["Id"] for r in rows] + [r["InheritsFrom"] for r in rows if r["InheritsFrom"]] + [USABLE_QUEST_ITEM])
    out = []
    for r in rows:
        own = r["Id"] if r["Id"] in files else USABLE_QUEST_ITEM if r["_row"] in usable else r["InheritsFrom"]
        if own not in files:
            print(f"{r['Id']}: no .it in its chain", file=sys.stderr)
            continue
        m = ot_components.merge(own, files, {}, first=())
        if m["missing"]:
            print(f"{r['Id']}: .it missing for {', '.join(m['missing'])}", file=sys.stderr)
            continue
        visual = r["ItemVisualIdentity"]
        tags = [tag for p in m["chain"] for tag in files.get(p, {}).get("tags", [])] + [tag_ids[k] for k in r["Tags"] or []]
        out.append({"id": r["Id"], "row": r["_row"], "name": r["Name"], "hash": r["HASH32"], "width": r["Width"],
                    "height": r["Height"], "dropLevel": r["DropLevel"],
                    "visualIdentity": visuals[visual]["HASH16"] if visual is not None else 0,
                    "components": m["components"][:m["read"]], "maxStack": stacks.get(r["_row"], 1),
                    "tags": list(dict.fromkeys(tags)),
                    **({"gold": gold[r["_row"]]} if r["_row"] in gold else {}), **({"unsellable": True} if r["_25"] else {}),
                    **gear.get(r["_row"], {}), **starts.get(r["_row"], {}), **flasks.get(r["_row"], {}),
                    **grants.get(r["_row"], {}), **implicits.get(r["_row"], {}), **socketables.get(r["_row"], {}),
                    **waystones.get(r["_row"], {}),
                    **({"runeSockets": sockets} if (sockets := rune_sockets(m["chain"])) is not None and "Mods" in m["components"] else {}),
                    **({"itemClass": r["ItemClass"], "className": classes[r["ItemClass"]]["Id"]}
                       if r["ItemClass"] is not None and r["_row"] not in gear and r["Id"].startswith(OTHER_PREFIXES + (FLASK_PREFIX,)) else {})})
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write("[\n" + ",\n".join(" " + json.dumps(r, separators=(",", ":")) for r in out) + "\n]\n")
    print(f"{len(out)} item types -> {OUT}", file=sys.stderr)


if __name__ == "__main__":
    main()
