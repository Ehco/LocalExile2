"""Prints the delivery audit of every regular monster skill (Agents/docs/poe2-monster-skill-delivery.md's table).

    python scripts/re/poe2/monster_skill_delivery.py > table.md

For each skill of data/poe2/monster-skills.json (monster_skills.py): its ActiveSkills kind, the client's action class
(ActiveSkills ActionType -> ActionTypes Id, the class the 0x1c8 builds), how its effect reaches the screen (the
delivery), what the server does with it (Poe2MonsterSkills.MoveOf's rules, mirrored in server_kind below) and the status.
The delivery kinds:
- melee: the swing is the client's animation; the server hits at the clip's contact.
- projectile / mortar: the client draws the projectile itself from the monster's 0x1c8 (Metadata/Projectiles/
  Projectile.ot: BaseEvents no_serialise, never sent by a server); the server flies its own copy and sends the hit.
- released effect: a MiscAnimated the server places (DelayedBlast: the client only preloads it).
- ground effect: a GroundEffect object the server creates (wave 81, Game_POE2_GROUND_EFFECTS=1).
- cast area: the client plays the cast and whatever its action class draws; the server hits a circle, or for a
  Geometry-class skill with its "geometry" row the client's own shape (Poe2GeometryAttack).
- body move, summon, curse/buff/action: no projectile or object of the skill's own.
- spawned object: an object the server creates (spawn_object: every SpawnObject row is server-spawned); built for the
  boss framework's GeometryTrigger parts only (Beira's spike fields), not for the regular monsters.
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import dat  # noqa: E402

SKIPPED = {"necromancer_revive_skeleton", "execute_corpse_geal", "spawn_object", "walk_emerge", "do_nothing",
           "face_last_target", "revive_minion", "transform"}
CURSES = {"despair", "temporal_chains", "enfeeble", "vulnerability", "elemental_weakness"}
TIMED_CURSES = {"elemental_weakness"}   # Poe2MonsterSkills.CurseOf: laid on the player
RANGED_AREAS = {"rain_of_arrows", "rain_of_spores", "incendiary_shot", "fragmentation_rounds", "rapid_shot", "delayed_blast",
                "utula_remote_slam", "firestorm_monster"}
DASHES = {"dash_to_target", "dash_attack_to_target", "leap_slam", "shield_charge", "table_charge"}
GROUND = "monster_cast_ground_effect_location"
SHAPES = {1: "circle", 2: "sector", 3: "rectangle", 4: "ring sector"}   # GeometryAttack +0x28 (geometry_attacks.py)


def server_kind(s, parts, monster):
    """The server's move kind for a skill (Poe2MonsterSkills.MoveOf), or why it is not a move."""
    a = s["active"]
    if s.get("role") == "death":
        return "on death: circle round the corpse" + (" + ground" if a.startswith("monster_cast_ground_effect") else "")
    if s.get("role") == "part":
        return "part of a move"
    if a in SKIPPED or a.startswith("change_to_stance") or "StanceChange" in s["id"]:
        return "not used"
    shot = s.get("projectile") or next((p.get("projectile") for p in parts if p.get("projectile")), None)
    spell = s.get("spell") or next((p.get("spell") for p in parts if p.get("spell")), None)
    if a in CURSES:
        return "curse (timed)" if a in TIMED_CURSES else "curse (action only)"
    if a.startswith("summon_specific_monsters"):
        return "summon" if s.get("summon") else "not used (no summon data)"
    if a == "monster_detonate_dead_area":
        return "detonate dead (circle at a corpse)"
    if a.startswith("teleport"):
        return "teleport (0x1dd)"
    if a in DASHES:
        return "dash"
    if a in ("melee", "blade_flurry"):
        return "melee"
    if a == "monster_mortar":
        return "mortar"
    if shot and (a.startswith("monster_projectile") or a.startswith("empty_action") or a in ("monster_spark", "monster_soulrend", "decelerating_projectile")):
        return "projectile"
    if a in RANGED_AREAS:
        return "area (ranged)" + (" + released effect" if s.get("released") else "")
    has_damage = spell or s.get("multiplier") or any(p.get("multiplier") for p in parts) or monster_attacks(a, parts)
    if has_damage and spell:
        return "area (spell)"
    if has_damage:
        return "area (slam at reach)"
    if s.get("cooldownMs"):
        return "action (no damage)"
    return "not used (no damage, no cooldown)"


def monster_attacks(a, parts):
    return a == "melee" or "attack" in a or a == "monster_projectile_weapon" or any("attack" in p["active"] for p in parts)


DELIVERY = {
    "melee": "melee", "blade_flurry": "melee",
    "monster_projectile_weapon": "projectile", "monster_projectile_spell": "projectile", "monster_spark": "projectile",
    "monster_soulrend": "projectile", "decelerating_projectile": "projectile", "geometry_projectiles_spell": "projectile",
    "geometry_projectiles_attack": "projectile", "skeleton_mage_minion_frostbolt": "projectile",
    "monster_mortar": "mortar", "monster_mortar_attack": "mortar", "fire_grenade": "mortar",
    "delayed_blast": "released effect",
    "monster_cast_ground_effect": "ground effect", GROUND: "ground effect",
    "spawn_object": "spawned object",
    "summon_specific_monsters_on_target": "summon",
    "dash_to_target": "body move", "dash_attack_to_target": "body move", "leap_slam": "body move",
    "shield_charge": "body move", "table_charge": "body move", "teleport_no_los": "body move", "walk_emerge": "body move",
    "despair": "curse", "temporal_chains": "curse", "enfeeble": "curse", "elemental_weakness": "curse",
}


def delivery_of(a):
    if a in DELIVERY:
        return DELIVERY[a]
    if a.startswith(("geometry_", "effect_driven", "execute_", "trigger_beam", "move_daemon", "rain_of", "incendiary",
                     "fragmentation", "rapid_shot", "utula", "monster_detonate", "arc", "death_storm", "sniper",
                     "boneshatter", "bombadier", "expanding")):
        return "cast area"
    return "action"


def status(delivery, kind, s):
    delivery = delivery.split(" (")[0]
    if kind == "action (no damage)" and delivery in ("action", "cast area"):
        return "the action plays; nothing else to deliver"
    if delivery == "action" and kind.startswith("area"):
        return "server circle at the contact; what the action fires is not traced"
    if kind.startswith("not used") or kind == "part of a move" and delivery == "spawned object":
        if delivery == "spawned object":
            return "gap: the object is not spawned"
        return "not used by the server"
    if delivery == "melee":
        return "hit at the clip's contact"
    if delivery in ("projectile", "mortar"):
        if kind in ("projectile", "mortar"):
            return "client-drawn; server shot timed at the contact, hit names the action's clone"
        return "client-drawn; server hits as " + kind
    if delivery == "released effect":
        return "server places the effect; hit at its contact (8ded32b)" if s.get("released") else "gap: art not resolved"
    if delivery == "ground effect":
        return "server ground object (Game_POE2_GROUND_EFFECTS=1)"
    if delivery == "cast area":
        g = s.get("geometry")
        if g and g["shape"] in (1, 2, 3, 4):
            return (f"the client's shape: GeometryAttack row {g['row']} ({SHAPES[g['shape']]}, {g['radius']} cells), "
                    "named in the record; server hit in it (Poe2GeometryAttack)")
        if g:
            return f"GeometryAttack row {g['row']} named in the record; shape {g['shape']} not built: server circle"
        return "server circle at the contact; the class's own drawing not traced"
    if delivery == "summon":
        return "wakes dormant children (0x2f7)"
    if delivery == "body move":
        return "moves the monster (estimate / 0x1dd)"
    if delivery == "curse":
        return ("lands on the player after its delay (0x1eb, the resistances lowered)" if kind == "curse (timed)"
                else "action only; the curse is not applied")
    return kind


def trigger_supported(t):
    """Poe2MonsterSkills / GeometryTriggerData.Supported's mirror."""
    return (t["shape"] in (1, 2, 3, 4) and t["origin"] in (2, 4, 5, 6) and t["mode"] in (1, 2, 3) and t["waves"] > 0
            and not t["jitter"] and not t["statScaled"] and not t["retry"] and not t["randomOffset"]
            and t["offset"] in (None, [0, 0]) and not t["followsSpeed"] and 1 <= t["angle"]["type"] <= 4
            and 1 <= t["distance"]["type"] <= 4)


def spawned_part(move, parts):
    """The part whose objects the kit creates for a move (Poe2MonsterSkills.SpawnsOf's mirror), or None."""
    def server(p):
        return (p.get("spawn") or {}).get("serverSpawns") and (p["spawn"].get("objects") or [])
    t = move.get("trigger")
    if t and trigger_supported(t):
        return next((p for p in parts if p["effect"] == t["effect"] and server(p)), None)
    b = move.get("beam")
    trigger_id = (move.get("stats") or {}).get("generic_skill_trigger_skills_with_id", 0)
    if b and b["relocateMax"] == 0 and trigger_id > 0:
        return next((p for p in parts if server(p) and (p.get("stats") or {}).get("generic_skill_trigger_id") == trigger_id), None)
    return None


def main():
    path = os.environ.get("POE2_MONSTER_SKILLS") or os.path.join(REPO, "data", "poe2", "monster-skills.json")
    data = json.load(open(path, encoding="utf-8"))
    actions = {r["Id"]: r for r in dat.table("ActiveSkills")}
    types = dat.table("ActionTypes")
    print("| Monster | Skill | Role | ActiveSkills (client class) | Delivery | Server | Status |")
    print("|---|---|---|---|---|---|---|")
    for m in data["monsters"]:
        by_id = {s["id"]: s for s in m["skills"]}
        placed = {}     # part id -> the move that places its objects
        for s in m["skills"]:
            if (p := spawned_part(s, [by_id[x] for x in s.get("parts") or [] if x in by_id])) is not None:
                placed[p["id"]] = s["id"]
        for s in m["skills"]:
            parts = [by_id[p] for p in s.get("parts") or [] if p in by_id]
            a = s["active"]
            row = actions.get(a)
            cls = types[row["ActionType"]]["Id"] if row and row.get("ActionType") is not None else "?"
            kind = server_kind(s, parts, m)
            d = delivery_of(a)
            if d == "action" and (own := [delivery_of(p["active"]) for p in parts if delivery_of(p["active"]) != "action"]):
                d = own[0] + " (its part)"      # an empty action fires its part (the crab's spike burst)
            name = m.get("name") or m["id"].split("/")[-1]
            state = ("the player's minion: InstanceSessionPoe2.MinionSkills.cs, not a kit" if "PlayerSummoned" in m["id"]
                     else f"server creates the objects (KitSpawns, placed by `{placed[s['id']]}`); removed at their default clip's end"
                     if s["id"] in placed
                     else status(d, kind, s) + (f"; its part `{p['id']}`'s objects created by the server (KitSpawns)"
                                                if (p := spawned_part(s, parts)) is not None else ""))
            print(f"| {name} (`{m['id'].split('/')[-1]}`) | `{s['id']}` | {s.get('role', 'move')} | `{a}` ({cls}) | {d} | {kind} | "
                  f"{state} |")


if __name__ == "__main__":
    main()
