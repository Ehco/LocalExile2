"""PoE2 walk-map capture: saves the walkability grid of the area the PoE2 client loads, and its generation trace.

Usage (start it before the client, which it waits for; the grid is requested when the client loads the area):
    python scripts/walkmaps/poe2_walkmap.py [--area G1_town] [--seed 1] [--process PathOfExileSteam_le2.exe]
    python scripts/walkmaps/poe2_walkmap.py --follow        # every load, named by data/walkability/current.json

Writes the Gateway's grid in data/walkability/<area>_seed<seed>.bin, its dimensions in
<area>_seed<seed>.json ({"w":..,"h":..}), and the placed objects in
<area>_seed<seed>.objects.json: the server objects the level's rooms place (exits, waypoint, checkpoints, monsters...),
each {"type", "model", "room", "x", "y", "rotation"} in grid cells and radians (wave 19). The PoE2 client does not tell
which area it loads, so --area and --seed name the next one it loads: start this in the area before (or before the
client). With --follow it keeps running and names each load after data/walkability/current.json, which the PoE2
Gateway writes on every connection when Game_WALKMAPS=1 or Game_POE2_TOUR is set (a stale or used one is not trusted).

The generation trace (poe2-gentrace.js; Agents/docs/re/011-level-generation.md §8) is named by the area and seed the
client itself generated. It writes <area>_seed<seed>.gen.json (every random draw on
the generating thread, the seeds, the tile hash, the tile grid, the tile graph at its stage boundaries),
<area>_seed<seed>.doodads.json, and <area>_seed<seed>.failtrace.json for a generation that stalled unfinished.
--no-trace leaves it out. Existing walk maps and objects are kept; traces are rewritten. Nothing is sent anywhere;
data/ is git-ignored.
"""

import argparse
import json
import os
import struct
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
FRESH_SECONDS = 120


def log(text):
    print(f"[poe2-walkmap] {text}", flush=True)


def replace(tmp, path):
    """Retry a Windows file replacement while the Gateway has the capture open."""
    for _ in range(40):
        try:
            os.replace(tmp, path)
            return
        except PermissionError:
            time.sleep(0.05)
    os.replace(tmp, path)


def attach(name, wait):
    """Load the optional capture dependency only for a live run."""
    try:
        import frida
    except ImportError as exc:
        raise SystemExit("Live PoE2 walkmap capture requires the frida package.") from exc

    deadline = time.monotonic() + wait
    announced = False
    while True:
        try:
            return frida.attach(name)
        except frida.ProcessNotFoundError:
            if time.monotonic() >= deadline:
                raise SystemExit(f"{name} did not start within {wait} s")
            if not announced:
                log(f"waiting for {name} ...")
                announced = True
            time.sleep(1)
        except frida.PermissionDeniedError as exc:
            raise SystemExit(f"Permission denied attaching to {name}.") from exc


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--process", default="PathOfExileSteam_le2.exe", help="client process name")
    ap.add_argument("--area", default="G1_town", help="WorldAreas id of the area the client will load")
    ap.add_argument("--seed", type=int, default=1, help="the area's seed")
    ap.add_argument("--out", default=os.path.join(REPO, "data", "walkability"), help="output folder")
    ap.add_argument("--wait", type=int, default=600, help="seconds to wait for the client to start")
    ap.add_argument("--follow", action="store_true", help="keep running; name each load by current.json")
    ap.add_argument("--no-trace", action="store_true", help="do not load the generation trace")
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)

    session = attach(args.process, args.wait)
    done = threading.Event()
    used = set()

    def stem_now():
        if not args.follow:
            return os.path.join(args.out, f"{args.area}_seed{args.seed}")
        area = current_area(args.out)
        if area is None or area.get("nonce") in used or time.time() - float(area.get("written", 0)) > FRESH_SECONDS:
            return None
        used.add(area.get("nonce"))
        return os.path.join(args.out, f"{area['id']}_seed{area['seed']}")

    def on_walkmap(message, data):
        payload = message.get("payload") or {}
        kind = payload.get("type")
        if message.get("type") == "error":
            log(f"script error: {message.get('description') or message}")
        elif kind == "ready":
            log(f"walk-map hook installed in {payload.get('module')}" + ("" if args.follow else f"; load {args.area} in the client"))
        elif kind in ("refused", "skip", "error"):
            log(f"{kind}: {payload}")
        elif kind == "grid" and data is not None:
            stem = stem_now()
            if stem is None:
                log(f"a {payload['w']}x{payload['h']} grid without a fresh current.json; not saved")
                return
            save(stem, payload["w"], payload["h"], data)
            save_objects(stem, payload.get("objects") or [])
            if not args.follow:
                done.set()

    def on_trace(message, data):
        payload = message.get("payload") or {}
        kind = payload.get("type")
        if message.get("type") == "error":
            log(f"trace script error: {message.get('description') or message}")
        elif kind == "ready":
            log(f"generation trace installed ({payload.get('trace')})")
        elif kind in ("refused", "error"):
            log(f"trace {kind}: {payload.get('reason') or payload.get('message')}")
        elif kind in ("generation", "generation-failed"):
            save_trace(args.out, payload, data or b"")

    scripts = [("poe2-walkmap.js", on_walkmap)] + ([] if args.no_trace else [("poe2-gentrace.js", on_trace)])
    for name, handler in scripts:
        with open(os.path.join(HERE, name), encoding="utf-8") as f:
            script = session.create_script(f.read())
        script.on("message", handler)
        script.load()
    session.on("detached", lambda reason, *_: (log(f"client gone ({reason})"), done.set()))
    try:
        while not done.wait(1):
            pass
    except KeyboardInterrupt:
        pass


def current_area(out):
    try:
        with open(os.path.join(out, "current.json"), encoding="utf-8") as f:
            area = json.load(f)
        return area if "id" in area and "seed" in area else None
    except (OSError, ValueError):
        return None


def save(stem, w, h, cells):
    name = os.path.basename(stem)
    # Both files, or a capture cut off between them would be kept forever without its .json.
    if os.path.exists(stem + ".bin") and os.path.exists(stem + ".json"):
        log(f"{name}.bin already exists; kept")
        return
    with open(stem + ".bin.tmp", "wb") as f:
        f.write(cells)
    replace(stem + ".bin.tmp", stem + ".bin")
    with open(stem + ".json", "w", encoding="utf-8") as f:
        json.dump({"w": w, "h": h}, f)
    walkable = sum(1 for c in cells if c >= 1)   # the PoE2 player walks on 1 too (InstanceSessionPoe2.Walkable)
    log(f"saved {name}.bin ({w}x{h}, {walkable} walkable cells)")


def save_objects(stem, objects):
    name = os.path.basename(stem) + ".objects.json"
    if os.path.exists(stem + ".objects.json"):
        log(f"{name} already exists; kept")
        return
    with open(stem + ".objects.json.tmp", "w", encoding="utf-8") as f:
        json.dump(objects, f, indent=1)
    replace(stem + ".objects.json.tmp", stem + ".objects.json")
    log(f"saved {name} ({len(objects)} objects)")


RECORD = struct.Struct("<IIQII")   # u32 kind, u32 argument, u64 caller, u32 result, u32 extra (poe2-gentrace.js)


def decode_draws(data, base, image_base):
    """Decode each draw as [kind, caller VA, argument, result], with the low end as a fifth value for
    'g' / 'i' (their argument is the range's size, their result the offset into it)."""
    draws = []
    for kind, argument, caller, result, extra in RECORD.iter_unpack(data[:len(data) - len(data) % RECORD.size]):
        k = chr(kind)
        va = f"0x{caller - base + image_base:x}" if caller else "0x0"
        draws.append([k, va, argument, result, extra] if k in "gi" else [k, va, argument, result])
    return draws


def trace_document(payload, data):
    """Build a LevelGen trace for one PoE2 area load, leaving unobserved stages empty."""
    base, image_base = int(payload["base"], 16), int(payload["imageBase"], 16)
    gen = {k: payload.get(k) for k in ("type", "area", "level", "seed", "finalSeed", "tileHash", "w", "h", "tiles")}
    gen["draws"] = decode_draws(data, base, image_base)
    gen.update(graphs=payload.get("graphs") or [], relaxRecords=payload.get("relaxRecords") or [], fillVertices=None,
               paint=None, dungeon=None, dungeons=[], subgraphs=[], fills=[], heights=[])
    gen.update({k: payload.get(k) for k in ("client", "build", "params0", "rng", "dropped", "seconds")})
    return gen


def save_trace(out, payload, data):
    if not payload.get("area"):
        log("a generation trace without the area's id; not saved")
        return
    gen = trace_document(payload, data)
    stem = os.path.join(out, f"{gen['area']}_seed{gen['seed']}")
    suffix = ".gen.json" if payload["type"] == "generation" else ".failtrace.json"
    with open(stem + suffix + ".tmp", "w", encoding="utf-8") as f:
        json.dump(gen, f)
    replace(stem + suffix + ".tmp", stem + suffix)
    dropped = f", {gen['dropped']} DROPPED (buffer full)" if gen.get("dropped") else ""
    log(f"{os.path.basename(stem)}{suffix}: {len(gen['draws'])} draws{dropped}, {len(gen['tiles'] or [])} tiles, "
        f"{gen['w']}x{gen['h']}, tile hash {gen['tileHash']}, seed {gen['seed']} (used {gen['finalSeed']}), "
        f"{len(gen['graphs'])} graph stages, {gen.get('seconds')} s")
    if payload["type"] != "generation":
        return
    # An area that places none still gets its (empty) list, so a load with none is told apart from one not captured.
    doodads = payload.get("doodads") or {"models": [], "doodads": []}
    with open(stem + ".doodads.json.tmp", "w", encoding="utf-8") as f:
        json.dump({"area": gen["area"], "seed": gen["seed"], "models": doodads["models"], "doodads": doodads["doodads"]}, f)
    replace(stem + ".doodads.json.tmp", stem + ".doodads.json")


if __name__ == "__main__":
    main()
