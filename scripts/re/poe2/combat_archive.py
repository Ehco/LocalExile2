"""Import a bounded single-instance slice of an existing local trace. Clocks remain separate."""
import argparse
import datetime
import hashlib
import json
import re
from pathlib import Path

from hit_timing_report import CONTACT_NAMES, GATEWAY_LINE, GATEWAY_HIT, GATEWAY_SPAWN, parse_action_body, parse_hit_body


def file_hash(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def import_trace(path, output, mode, begin, end, connection=None):
    digest = file_hash(path)
    prefix = f"{digest}/{begin}/{end}/{connection}/{mode}".encode()
    enc = hashlib.sha256(prefix).hexdigest()[:32]
    case = "archive-" + mode
    output.mkdir(parents=True, exist_ok=True)
    seq = invalid = 0
    pointers = {}
    selected = set()
    frequency = anchor = None
    origin = None
    with (output / (enc + ".jsonl")).open("x", encoding="utf8") as out:
        def emit(kind, data, line=None, t=None, actor=None, target=None, skill=None, parent=None, action=None, start=False):
            nonlocal seq
            seq += 1
            source = {"type": "local_client_observation" if mode == "client" else "emulator_calculation",
                      "locator": f"logs/{path.name}" + (f":{line}" if line else "")}
            event = dict(v=1, run=case, encounter=enc, seq=seq, kind=kind, t=t, actor=actor, target=target,
                         skill=skill, parent=parent, action=seq if start else action, host_tick=None, source=source, data=data)
            out.write(json.dumps(event, separators=(",", ":")) + "\n")
            return seq
        emit("run", {"mode": "archived_local_" + mode, "source_sha256": digest, "range_unix_ms": [begin,end],
                     "clock": "client_qpc" if mode == "client" else "gateway_wall_time", "timestamp_unit": "s",
                     "time_origin": "first selected record", "timestamp_resolution_s": None if mode == "client" else .001,
                     "build_attribution": "HANDOFF-POE2.md (build 26744644), historical binary not rehashed",
                     "formula_evidence": None, "connection": connection})
        with path.open(encoding="utf-8-sig") as raw:
            for line, text in enumerate(raw, 1):
                if mode == "client":
                    try: p = json.loads(text).get("payload") or {}
                    except (ValueError, AttributeError):
                        invalid += 1
                        continue
                    if p.get("k") == "ready" and p.get("script") == "poe2-hit-timing":
                        frequency = p["qpf"]
                        if begin <= p["now"] <= end:
                            pointers.clear()
                    if not begin <= p.get("now", 0) <= end or "t" not in p: continue
                    if not frequency: raise ValueError("missing QPC header")
                    k = p.get("k")
                    if k not in {"net_hit","hit","start","event","net_action"}: continue
                    if k == "event" and p.get("name") not in CONTACT_NAMES: continue
                    origin = p["t"] if origin is None else origin
                    t = (p["t"]-origin)/frequency
                    a = p.get("action") if k != "event" else p.get("current")
                    skill = int(a["skill"], 0) if isinstance(a,dict) and a.get("skill") else None
                    actor = p.get("obj")
                    ptr = (actor, a.get("ptr")) if a else None
                    parent = pointers.get(ptr) if ptr else None
                    start = k == "start" and bool(p.get("accepted"))
                    info = {key:p[key] for key in ("seq","type","name","source","accepted","current","now_flag","now","t") if key in p}
                    # Drop process addresses from exported snapshots; linkage uses only the pointer inside this input stream.
                    if isinstance(info.get("current"), dict): info["current"] = {k:v for k,v in info["current"].items() if k != "ptr"}
                    info.update(qpf=frequency, opcode_sequence=p.get("seq"), amount=None)
                    kind = {"hit":"client_hit", "start":"client_action", "event":"client_contact",
                            "net_hit":"client_received_hit","net_action":"client_received_action"}[k]
                    row = emit(kind, info, line, t, actor, p.get("target"), skill, None if start else parent,
                               None if start else parent, start)
                    if start and ptr: pointers[ptr] = row
                else:
                    if f" {connection} " not in text: continue
                    spawn = GATEWAY_SPAWN.search(text)
                    if spawn:
                        hms = datetime.time.fromisoformat(text[:12])
                        ms = ((hms.hour*60+hms.minute)*60+hms.second)*1000+hms.microsecond//1000
                        anchor = int(spawn.group(1))-ms
                    action, hit = GATEWAY_LINE.match(text), GATEWAY_HIT.match(text)
                    if not (hit or action) or anchor is None: continue
                    match = hit or action
                    hms = datetime.time.fromisoformat(match.group(1))
                    wall = anchor + ((hms.hour*60+hms.minute)*60+hms.second)*1000 + hms.microsecond//1000
                    if not begin <= wall <= end: continue
                    body = (parse_hit_body if hit else parse_action_body)(match.group(3))
                    origin = wall if origin is None else origin
                    kind = "gateway_hit" if hit else "gateway_action"
                    emit(kind, {**body, "body_hex":match.group(3), "wall_time":match.group(1), "amount":None},
                         line,(wall-origin)/1000,int(match.group(2),16),body["target"],body.get("skill"),start=bool(action))
                selected.add(kind)
        emit("end", {"dropped": None, "invalid_lines_in_file": invalid, "sampling": "bounded archival slice",
                     "clock_uncertainty_s": None, "kinds": sorted(selected)})
    if "client_hit" not in selected and "gateway_hit" not in selected: raise ValueError("range contained no combat hits")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=["client","gateway"])
    parser.add_argument("path", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("begin", type=int)
    parser.add_argument("end", type=int)
    parser.add_argument("--connection")
    a = parser.parse_args()
    if a.mode=="gateway" and not a.connection: parser.error("--connection is required for a gateway slice")
    import_trace(a.path,a.output,a.mode,a.begin,a.end,a.connection)
