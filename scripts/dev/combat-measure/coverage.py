"""Generate the coverage inventory against this exact result set, including per-field evidence and gaps."""
import argparse
import json
from pathlib import Path


def generate(root):
    events = {}
    for folder in ("archive", "baseline", "held", "extras", "held-support"):
        for p in (root / folder).glob("*.jsonl"):
            for no, line in enumerate(p.open(encoding="utf8"), 1):
                e = json.loads(line)
                e["ref"] = f"{folder}/{p.name}#{no}"
                events.setdefault(e["run"], []).append(e)
    records = []
    def add(key, status, scope, refs, gap=None):
        records.append(dict(measurement=key, status=status, scope=scope, refs=refs, missing=gap))
    def observed(keys, case, kind, scope, predicate=lambda _: True, gap=None, live=False):
        hits = [e["ref"] for e in events.get(case,[]) if e["kind"] == kind and predicate(e)]
        for key in keys.split():
            add(key, ("observed_live" if live else "verified_offline") if hits else "blocked", scope,
                hits[:2], gap if hits else f"run {case} with a measured {kind}")
    def pending(keys, file, gap, blocked=False):
        for key in keys.split():
            add(key,"blocked" if blocked else "implemented_but_unverified","PoE2", [file] if file else [],gap)
    observed("outgoing.client_hit", "archive-client", "client_hit", "archived client handler; delivery only",
             lambda e:e["actor"]==4096, "pool payload and independent roll/formula",True)
    observed("incoming.client_hit", "archive-client", "client_hit", "archived client handler; delivery only",
             lambda e:e["target"]==4096, "client HUD delta and independent formula",True)
    observed("gateway.wire_hit", "archive-gateway","gateway_hit","archived local gateway, emitted action-hit packet",live=True)
    observed("timing.client_contact", "archive-client","client_contact","archived client QPC; animation contact or trail",live=True)
    observed("timing.client_skill_start_hook","archive-client","client_action","archived client action handler",live=True)
    observed("timing.client_receipt","archive-client","client_received_hit","archived net_hit hook",live=True)
    observed("timing.clock_resolution","archive-client","client_hit","QPC converted by probe to rounded microseconds; original frequency retained",live=True)
    observed("monster.identity player.identity","recovery","initial","entity id scoped to encounter, two same-variety monsters")
    for pool,key,case,cause in [("life","life","recovery","damage"),("es","energy_shield","recovery","recharge"),("mana","mana","A","cost")]:
        observed(f"resource.{key}.current resource.{key}.maximum resource.{key}.delta resource.{key}.timestamp",
                 case,"pool","player; before, after and maximum in points; session seconds",
                 lambda e:e["target"]==4096 and e["data"]["pool"]==pool and e["data"]["cause"]==cause)
    observed("monster.life.current monster.life.maximum monster.life.removed","A","pool","individual monster resource mutation",
             lambda e:e["target"]==4097)
    observed("damage.outgoing damage.roll_range damage.roll_value damage.weapon damage.attacker damage.target damage.skill",
             "armour-0","hit","seeded Punch, unarmed (weapon=null), per-hit entity IDs and skill")
    observed("damage.incoming damage.incoming_roll","recovery","hit","zombie attack fixed roll, resolved through session")
    observed("resource.mana.cost","A","pool","Ice Nova payment",lambda e:e["data"]["cause"]=="cost")
    observed("resource.mana.regeneration","A","pool","whole-point accumulator",lambda e:e["data"]["cause"]=="regeneration")
    observed("resource.es.interruption","recovery","recharge_reset","timer reset in damage path")
    observed("resource.es.delay resource.es.rate resource.es.time_to_full","recovery","pool","one uninterrupted recharge; eligibility, first whole point and completion in measurements.json",
             lambda e:e["data"]["cause"]=="recharge")
    observed("flask.charges flask.nominal flask.duration","recovery","flask","extracted Lesser Life Flask")
    observed("flask.actual_over_time","recovery","pool","individual heal mutations",lambda e:e["data"]["cause"]=="flask")
    observed("flask.cap_loss","recovery","flask_cap_end","unused balance stopped at cap; also inspect per-tick cap_loss")
    observed("overlap.damage_while_healing","overlap","pool","separate mutation events during scheduled flask effect",lambda e:e["data"]["cause"]=="damage" and 2.8<=e["t"]<=5.8)
    observed("timing.input","A","input","session.Handle entry, simulated client command")
    observed("timing.cast timing.gem_levels damage.support_levels","A-support","cast_attempt","accepted cast confirmed by later release; supports and level")
    observed("timing.swing","armour-0","attack","scheduled swing and release deadlines, actual impact distinct")
    observed("timing.release","A","release","spell released on session scheduler")
    observed("timing.impact","A","spell_impact","individual target at spell impact")
    observed("timing.damage_application","A","pool","source-side mutation",lambda e:e["target"]==4097)
    observed("timing.resource_packet","A","pool_packet","batch generated on calling frame; send/receipt separate")
    observed("damage.type damage.typed_rolls","A","damage_roll","Ice Nova cold component")
    observed("damage.modifier_order","A","modifiers","support behaviours, passives and conditional factors; no nonzero passive in fixture")
    observed("damage.critical_check defence.armour","armour-1000","attack_defence","critical RNG sample and applied armour")
    observed("damage.final_life damage.final_es","recovery","pool","incoming damage consumed both pools",lambda e:e["data"]["cause"]=="damage")
    observed("defence.resistance defence.penetration defence.curse_inputs","A","resistance","recorded path had zero penetration and curse; recorded element differs from cold roll")
    observed("defence.evasion_check","recovery","evasion_check","eligible attacker, high accuracy; this hit landed")
    observed("defence.block_check","recovery","block_check","zero block chance; roll legitimately absent")
    observed("defence.equipment_state defence.passives_state","recovery","loadout","initial empty loadout; see defences for hitter snapshot")
    observed("defence.active_buffs","A","buff","on-target buff instance, stacks, expiry and replacement")
    observed("defence.debuff_ailment","A","buff","Ice Nova target buff")
    observed("dot.application dot.duration","B","dot_apply","Contagion per-target key, nominal rate and expiration")
    observed("dot.tick dot.pre_mitigation_contribution","B","dot_tick","unrounded remainder and integral contribution")
    observed("dot.refresh dot.nonstacking","BB","dot_apply","second Contagion application",lambda e:e["data"]["mode"]=="refresh")
    observed("dot.expiration","B","dot_end","Contagion timer expiry",lambda e:e["data"]["reason"]=="expired")
    observed("dot.aggregate_removal","B","dot_application","contributor event references before combined pool mutation; only one contributor in B")
    observed("support.comparison","A-support","pool","matched A and A-support, same seeded stats and timeline",lambda e:e["target"]==4097)
    for c in ("A","B","AB","BA"):
        observed("sequence."+c,c,"cast_attempt","Ice Nova A, Contagion B, delay 2 s in ordered trials")
    observed("timing.action_causality timing.multi_target","A","spell_impact","two same-variety targets share cast parent")
    observed("data.tables data.build","A","run","extract file SHA256, target build, exact core MVID, fixture version in manifest")
    obs="src/GameServer.Core/Protocol/Instance/InstanceSessionPoe2."
    pending("resource.life.regeneration",obs+"CombatRules.cs#LifeRegenTick","positive life regen on an injured character")
    pending("resource.leech.amount resource.leech.duration resource.leech.rate",obs+"CombatRules.cs#LeechTick","eligible supported hit with nonzero leech and missing life/mana")
    pending("flask.instant_recovery flask.mana_recovery",obs+"FlaskRules.cs#UseFlaskWithRules","instant mod or missing mana on flask use; fractional shared carry must be retained")
    pending("damage.added damage.conversion",obs+"Supports.cs#SupportsCast","per-type pre/post conversion ledger across equipped weapon and support; aggregate DamageMore loses per-roll breakdown",True)
    pending("damage.positive_critical","src/GameServer.Core/Protocol/Instance/InstanceSessionPoe2.CombatRules.cs#PlayerAttackRoll","critical roll that succeeds")
    observed("defence.miss","miss","avoid","seeded Punch against high evasion",lambda e:e["data"]["outcome"]=="miss")
    observed("defence.blocked","shield","defence_outcome","Splintered Tower Shield, successful block roll",lambda e:e["data"]["outcome"]=="Blocked")
    observed("defence.fully_mitigated","armoured","mitigation","positive incoming roll, Rusted Cuirass, final zero",lambda e:e["data"]["damage"]==0)
    observed("defence.fully_absorbed_by_es","absorbed","pool","positive hit fully charged to ES; linked hit has no life loss",lambda e:e["data"]["pool"]=="es" and e["data"]["cause"]=="damage")
    observed("damage.support_projection","A-projection","support_projection","conditional verbose capture of actual intermediate type vectors on mean ranges; base, after conversion, gain and final",gap="nonzero conversion fixture and per-hit allocation remain unverified")
    observed("damage.random_samples","rolls","hit","each seeded raw roll; rolls CLI gives descriptive statistics")
    observed("support.held_out_spell","spark-held","damage_roll","Spark level 1, Controlled Destruction, rounded per-hit amounts; preregistration and verdict in support-prediction.json and support-verdict.json")
    observed("defence.equipment_armour","armoured","defences","active item table and aggregated player armour",lambda e:e["data"]["armour"]>0)
    pending("defence.immunity",obs+"FlaskRules.cs#PlayerAilmentImmune","positive immunity test during an otherwise eligible ailment application")
    pending("defence.equipment_modifiers defence.nonzero_passives defence.nonzero_curse",obs+"CombatRules.cs","equipped stat and allocated node and cursed target changing the calculation")
    pending("owner.minion",obs+"Minions.cs","compare a spawned minion hit with its owner and instance id")
    observed("owner.projectile","spark-held","spell_impact","Spark impacts retain player, target, cast and release parent",
             gap="distinct simultaneous projectile instances from different casters remain untested")
    pending("owner.monster_projectile",obs+"Monsters.cs#MonsterShotsTick","capture an overlapping monster projectile from its release until impact")
    pending("owner.trigger",obs+"Spells.cs#SpellBombTick","Living Bomb timer or death trigger; other triggers need their own source links")
    pending("owner.reflect","","identify a PoE2 reflected-damage execution path and capture original and reflected applications",True)
    pending("owner.ground",obs+"GroundEffects.cs#AddGround","friendly and hostile grounds with overlapping coverage; hostile spec exposes side but not always caster identity")
    pending("dot.stronger_replacement dot.stacking",obs+"PlayerAilments.cs","two unequal strength instances, plus two stackable poisons; attribute fractional carry before final rounding")
    pending("dot.multi_source_postmitigation_total",obs+"Spells.cs#SpellDotTick","aggregate damage can round or cap at death; there is no unique per-source final allocation",True)
    pending("resource.monster_mana resource.monster_es","","monster pool implementation and actor state capture",True)
    pending("resource.mana_damage_removed","","a mechanic that removes mana as damage rather than paying a cost",True)
    pending("client.pool_component_observation","scripts/re/frida/poe2-pool-observe.js","guard and fields verified against build 26744644 client code; observe one 0x1cf with decoded/before/after in a new client run")
    pending("client.hud_resource_change client.resource_update_timestamp","scripts/re/frida/poe2-hit-timing.js","targeted pool/HUD observation in same encounter; hit hook does not expose HUD amount",True)
    pending("evidence.game_text evidence.official_reference","","versioned item text or matched independent capture of these exact stats and rolled values",True)
    pending("timing.cross_clock_uncertainty","","synchronization samples bracketing the server and client events; QPC resolution alone is insufficient",True)
    pending("overhead.live_client_frame_time","","repeat matched recording on/off server workload with patched client in-world",True)
    pending("client.new_local_run","live-attempt.json","instrumented local Auth/Gateway on 21265/6112 and fresh combat in client",True)
    return {"v":1,"records":records}


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("directory",type=Path)
    a=p.parse_args()
    (a.directory/"coverage.json").write_text(json.dumps(generate(a.directory),indent=2)+"\n")
