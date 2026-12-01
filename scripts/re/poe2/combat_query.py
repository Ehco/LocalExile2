"""Index and query a completed capture. All output, including errors, is JSON."""
import argparse
import hashlib
import json
import sqlite3
import statistics
import sys
from pathlib import Path


def compact(row):
    event = {**json.loads(row["body"]), "ref": {"file": row["file"], "line": row["line"]}}
    if event["kind"] == "pool_packet":
        b = bytes.fromhex(event["data"]["body_hex"])
        lead = b[15]
        width = 1 if lead < 128 else 2 if lead < 192 else 3 if lead < 224 else 4 if lead < 240 else 5
        bits = min(width * 7, 32)
        raw = int.from_bytes(b[15:15+width], "big") & ((1 << bits)-1)
        event["data"]["current"] = raw - (1 << bits) if raw & (1 << (bits-1)) else raw
    return event


def index(db, directory):
    files = sorted(directory.rglob("*.jsonl"))
    if not files:
        raise ValueError("no JSONL streams")
    with db:
        db.execute("BEGIN IMMEDIATE")
        db.execute("DROP TABLE IF EXISTS catalog")
        db.execute("CREATE TABLE catalog(category TEXT, body TEXT)")
        for fname, attr, group in [("findings.json", None, "category"),("support-findings.json",None,"category"),("coverage.json","records","status")]:
            if (directory/fname).is_file():
                data = json.loads((directory/fname).read_text())
                for rec in data[attr] if attr else data:
                    db.execute("INSERT INTO catalog VALUES(?,?)", (rec[group],json.dumps(rec)))
        db.execute("DROP TABLE IF EXISTS events")
        db.execute("DROP TABLE IF EXISTS streams")
        db.execute("""CREATE TABLE events(enc TEXT, seq INTEGER, run TEXT, kind TEXT, actor INTEGER, target INTEGER,
                   action INTEGER, parent INTEGER, file TEXT, line INTEGER, body TEXT, PRIMARY KEY(enc,seq))""")
        db.execute("CREATE TABLE streams(enc TEXT PRIMARY KEY, run TEXT, file TEXT, digest TEXT, gaps INTEGER, dropped INTEGER, complete INTEGER)")
        for path in files:
            previous = gaps = 0
            first = last = None
            digest = hashlib.sha256()
            rel = path.relative_to(directory).as_posix()
            with path.open("rb") as f:
                for line, raw in enumerate(f, 1):
                    digest.update(raw)
                    try:
                        e = json.loads(raw)
                    except ValueError:
                        if not raw.endswith(b"\n") and not f.peek(1) and first and last["kind"] != "end":
                            break  # Interrupted final write; the stream remains incomplete.
                        raise
                    if e["v"] != 1 or e["seq"] <= previous or not isinstance(e["data"], dict):
                        raise ValueError(f"invalid event {rel}:{line}")
                    if first is None:
                        if e["kind"] != "run":
                            raise ValueError(f"missing run header {rel}")
                        first = e
                    if e["run"] != first["run"] or e["encounter"] != first["encounter"] or (last and last["kind"] == "end"):
                        raise ValueError(f"mixed or terminated stream {rel}:{line}")
                    gaps += e["seq"] - previous - 1
                    previous = e["seq"]
                    last = e
                    db.execute("INSERT INTO events VALUES(?,?,?,?,?,?,?,?,?,?,?)", (
                        e["encounter"], e["seq"], e["run"], e["kind"], e["actor"], e["target"], e["action"], e["parent"],
                        rel, line, raw.decode().strip()))
            if first is None:
                raise ValueError(f"empty file {rel}")
            complete = int(last["kind"] == "end")
            dropped = last["data"].get("dropped") if complete else None
            if dropped is not None and dropped != gaps:
                raise ValueError(f"drop count mismatch {rel}")
            db.execute("INSERT INTO streams VALUES(?,?,?,?,?,?,?)", (
                first["encounter"], first["run"], rel, digest.hexdigest(), gaps, dropped, complete))
        for key in ("run,kind", "enc,action", "enc,parent", "enc,target"):
            db.execute(f"CREATE INDEX ix_{key.replace(',', '_')} ON events({key})")
    return {"streams": len(files), "events": db.execute("SELECT count(*) FROM events").fetchone()[0]}


def encounter(db, key):
    rows = db.execute("SELECT * FROM streams WHERE enc=? OR run=?", (key, key)).fetchall()
    if len(rows) != 1:
        raise ValueError("select an exact encounter id from streams")
    return rows[0]


def rows(db, condition, args, limit=65):
    return [compact(r) for r in db.execute("SELECT * FROM events WHERE " + condition + " ORDER BY seq LIMIT ?", (*args, limit))]


def find(db, args):
    cond = ["enc=?", "seq>?"]
    vals = [encounter(db, args.case)["enc"], args.after]
    for key in ("kind", "actor", "target"):
        if getattr(args, key) is not None:
            cond.append(f"{key}=?")
            vals.append(getattr(args, key))
    return rows(db, " AND ".join(cond), vals, args.limit)


def why(db, key, seq):
    stream = encounter(db, key)
    enc = stream["enc"]
    def one(n):
        return next(iter(rows(db, "enc=? AND seq=?", (enc, n), 1)), None)
    event = one(seq)
    if event is None:
        raise ValueError("missing event")
    chain, seen = [], set()
    node = event
    while node and node["seq"] not in seen:
        seen.add(node["seq"])
        chain.append(node)
        node = one(node["parent"]) if node["parent"] else None
    # Prefer the selected hit over other hits from the same cast. Spell rolls are siblings under spell_impact.
    root = next((e for e in chain if e["kind"] == "spell_impact"), None)
    root = root or next((e for e in chain if e["kind"] in ("hit", "dot_application", "flask")), event)
    result = db.execute("""WITH RECURSIVE tree(seq) AS (VALUES(?) UNION SELECT e.seq FROM events e
        JOIN tree t ON e.enc=? AND e.parent=t.seq) SELECT e.* FROM events e JOIN tree t ON e.seq=t.seq
        WHERE e.enc=? ORDER BY e.seq LIMIT 129""", (root["seq"], enc, enc)).fetchall()
    loadout = db.execute("SELECT * FROM events WHERE enc=? AND seq<=? AND kind='loadout' ORDER BY seq DESC LIMIT 1",
                         (enc, seq)).fetchone()
    links = {v for e in chain for v in (e["data"].get("contributors") or [])}
    stages = [compact(r) for r in result[:128]]
    data = [e["data"] for e in stages]
    outcome = next((d["outcome"].lower() for d in data if "outcome" in d), None)
    mitigation = next((e["data"]["damage"] for e in stages if e["kind"] == "mitigation"), None)
    shield = sum(d["before"]-d["after"] for d in data if d.get("pool")=="es" and d.get("cause")=="damage")
    if mitigation is not None and outcome == "hit":
        outcome = "fully_mitigated" if mitigation == 0 else "absorbed_by_es" if mitigation == shield else "damaging_hit"
    return {"selected": event, "outcome": outcome, "ancestors": chain[1:], "calculation": [compact(e) for e in result[:128]],
            "truncated": len(result) > 128, "contributions": [one(n) for n in sorted(links)],
            "loadout": compact(loadout) if loadout else None, "integrity": dict(stream),
            "independent_formula_evidence": None}


def recharge(db, key, reset=None):
    enc = encounter(db, key)["enc"]
    if reset is None:
        row = db.execute("SELECT max(seq) FROM events WHERE enc=? AND kind='recharge_reset'", (enc,)).fetchone()
        reset = row[0]
    reset_event = rows(db, "enc=? AND seq=? AND kind='recharge_reset'", (enc, reset), 1)
    if not reset_event:
        return {"status": "unknown", "missing": "measured interruption"}
    changes = rows(db, """enc=? AND kind='pool' AND json_extract(body,'$.data.cause')='recharge'
                          AND json_extract(body,'$.data.interruption')=?""", (enc, reset), 1)
    full = rows(db, """enc=? AND kind='pool' AND json_extract(body,'$.data.cause')='recharge'
             AND json_extract(body,'$.data.interruption')=? AND json_extract(body,'$.data.after')=json_extract(body,'$.data.maximum')""",
                (enc, reset), 1)
    first = changes[0] if changes else None
    return {"reset": reset_event[0], "eligible_s": first["data"]["eligible"] if first else None,
            "first_whole_point": first, "full": full[0] if full else None,
            "elapsed_to_full_s": full[0]["t"]-reset_event[0]["t"] if full else None}


def compare(db, left, right, target):
    def side(key):
        enc = encounter(db, key)["enc"]
        values = db.execute("""SELECT * FROM events WHERE enc=? AND target=? AND kind='pool'
            AND json_extract(body,'$.data.cause')='damage' ORDER BY seq""", (enc, target)).fetchall()
        hits = [compact(v) for v in values]
        return {"case": key, "integrity": dict(encounter(db,key)), "count": len(hits), "total_removed": sum(e["data"]["before"]-e["data"]["after"] for e in hits),
                "events": [e["ref"] for e in hits[:64]], "loadout": rows(db, "enc=? AND kind='loadout'", (enc,), 2),
                "first_hit": hits[0]["seq"] if hits else None}
    a, b = side(left), side(right)
    return {"left": a, "right": b, "difference_points": b["total_removed"]-a["total_removed"],
            "basis": "recorded resource mutations on target; confirm matching state, inputs and completeness before attribution"}


def run():
    parser = argparse.ArgumentParser()
    parser.add_argument("db")
    sub = parser.add_subparsers(dest="op", required=True)
    sub.add_parser("index").add_argument("directory", type=Path)
    sub.add_parser("streams")
    p = sub.add_parser("catalog")
    p.add_argument("category")
    p = sub.add_parser("rolls")
    p.add_argument("case")
    p.add_argument("--target",type=int,required=True)
    for name in ("find", "why", "recharge"):
        p = sub.add_parser(name)
        p.add_argument("case")
        if name == "why":
            p.add_argument("seq", type=int)
        if name == "recharge":
            p.add_argument("--reset", type=int)
        if name == "find":
            p.add_argument("--kind")
            p.add_argument("--actor", type=int)
            p.add_argument("--target", type=int)
            p.add_argument("--after", type=int, default=0)
            p.add_argument("--limit", type=int, choices=range(1, 129), default=10, metavar="1..128")
    p = sub.add_parser("compare")
    p.add_argument("left")
    p.add_argument("right")
    p.add_argument("--target", type=int, required=True)
    args = parser.parse_args()
    with sqlite3.connect(args.db) as db:
        db.row_factory = sqlite3.Row
        if args.op == "index": return index(db, args.directory)
        if args.op == "streams": return [dict(r) for r in db.execute("SELECT * FROM streams ORDER BY run,enc")]
        if args.op == "catalog":
            return [json.loads(r["body"]) for r in db.execute("SELECT body FROM catalog WHERE category=?", (args.category,))]
        if args.op == "rolls":
            enc = encounter(db,args.case)["enc"]
            samples = db.execute("""SELECT body FROM events WHERE enc=? AND target=? AND kind IN ('hit','damage_roll')
                AND (json_type(body,'$.data.rolled')='integer' OR json_type(body,'$.data.raw')='integer') ORDER BY seq""",
                (enc,args.target))
            values = []
            for row in samples:
                event=json.loads(row[0])
                d=event["data"]
                values.append(d["raw"] if "raw" in d else d["rolled"])
            return {"count":len(values), "minimum":min(values,default=None),"maximum":max(values,default=None),
                    "mean":statistics.mean(values) if values else None,"median":statistics.median(values) if values else None,
                    "raw_query":{"case":args.case,"target":args.target,"kinds":["hit","damage_roll"]},
                    "scope":"sample of emitted rolls, pooled across recorded skills and types for this target"}
        if args.op == "why": return why(db, args.case, args.seq)
        if args.op == "find": return find(db, args)
        if args.op == "recharge": return recharge(db, args.case, args.reset)
        return compare(db, args.left, args.right, args.target)


if __name__ == "__main__":
    try:
        print(json.dumps(run(), allow_nan=False))
    except (ValueError, KeyError, OSError, sqlite3.Error) as exc:
        print(json.dumps({"error": str(exc)}))
        sys.exit(1)
