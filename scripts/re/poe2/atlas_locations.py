"""Prints the Locations of the 1.0 client's fixed Atlas (PORTING-POE2.md, "The Atlas panel's Locations"): the pair of i32
an Atlas message carries for a node. Nothing is written: the list is the game's data.

    python scripts/re/poe2/atlas_locations.py [--nodes]

The client lays the Atlas out from a passive graph (0x142b4e560 on Steam build 27491293): PassiveSkillTrees row EndgameMap,
or EndgameMapStandard outside the current league. A node's Location is the cell of its position, by the client's transform
(0x142b4f9b0, 0x142b4fad0), and its EndgameMapAtlas row is the one whose Passives is the node's PassiveSkills row.

--nodes lists every node: its Location, graph id, EndgameMapAtlas row, maps (none: the client draws the map from the seeds
the server sends) and the Locations it links to. Ends with an error when two nodes share a Location or the hub
(EndgameMaps row 0) is not where the client's own check has it, so a new build that moves them is noticed.
"""
import argparse
import math
import os
import struct
import sys
from collections import defaultdict

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dat  # noqa: E402

TREES = ("EndgameMap", "EndgameMapStandard")
HUB = (8, 7)   # compared as such by the client (0x140cc4ac4, 0x140d7f85f)


def f32(v):
    return struct.unpack("<f", struct.pack("<f", v))[0]


CELLS_PER_UNIT = f32(23 / 250)   # 0x143bd5774: world units to grid cells; 46 of those, 500 units, are one Location


def location(x, y):
    """The Location of a graph position: the graph's 20000 units become 56000 world units, y turned over."""
    world = (f32(f32(f32(f32(v + 10000) * f32(1 / 20000)) * 56000) + offset) for v, offset in ((x, -19750), (-y, -7500)))
    cx, cy = (math.floor(f32(v * CELLS_PER_UNIT)) // 46 for v in world)
    # The client keeps the first cell of every 16 x 16 block empty.
    return (cx + 1, cy) if cx % 16 == 0 and cy % 16 == 0 else (cx, cy)


def read_nodes(d):
    """A .psg's nodes (the format is in passive_tree.py): graph id -> (x, y, linked ids, both ways)."""
    p = 0

    def take(fmt):
        nonlocal p
        v = struct.unpack_from(fmt, d, p)
        p += struct.calcsize(fmt)
        return v[0] if len(v) == 1 else v

    version, _kind, orbits = take("<BBB")
    if version != 3:
        raise SystemExit(f"graph version {version}, expected 3")
    p += orbits
    for _ in range(take("<I")):
        take("<II")
    at, links = {}, defaultdict(set)
    for _ in range(take("<I")):
        x, y, *_ = take("<ffIIB")
        for _ in range(take("<I")):
            node, orbit, _index = take("<III")
            if orbit:
                raise SystemExit(f"node {node} is on orbit {orbit}: its place is not its group's")
            at[node] = x, y
            for _ in range(take("<I")):
                other, _curve = take("<Ii")
                links[node].add(other)
                links[other].add(node)
    if p != len(d):
        raise SystemExit(f"{len(d) - p} trailing bytes")
    return {node: (x, y, sorted(links[node])) for node, (x, y) in at.items()}


def by_location(nodes):
    """Location -> graph id. Two nodes on one Location would make a pin ambiguous."""
    out = {}
    for node, (x, y, _) in nodes.items():
        other = out.setdefault(location(x, y), node)
        if other != node:
            raise SystemExit(f"nodes {other} and {node} share the Location {location(x, y)}")
    return out


def main(argv=None):
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    args.add_argument("--nodes", action="store_true", help="list every node")
    listed = args.parse_args(argv).nodes
    graph_of = {r["_row"]: r["PassiveSkillGraphId"] for r in dat.table("PassiveSkills")}
    atlas = {graph_of[r["Passives"]]: r for r in dat.table("EndgameMapAtlas") if r["Passives"] is not None}
    areas, maps = dat.table("WorldAreas"), dat.table("EndgameMaps")
    trees = {r["Id"]: r["PassiveSkillGraph"] + ".psg" for r in dat.table("PassiveSkillTrees")}
    dat.fetch([trees[t] for t in TREES])
    for tree in TREES:
        with open(dat.cached(trees[tree]), "rb") as f:
            nodes = read_nodes(f.read())
        places = by_location(nodes)
        hub = atlas.get(places.get(HUB))
        if hub is None or hub["Map"] != [0]:
            raise SystemExit(f"{tree}: the node at {HUB} is not the hub")
        fixed = sum(1 for n in nodes if n in atlas and atlas[n]["Map"])
        print(f"{tree}: {len(nodes)} nodes on {len(places)} Locations, {fixed} with their map in the table, "
              f"{sum(1 for n in nodes if n not in atlas)} without an EndgameMapAtlas row; the hub is at {HUB}")
        if not listed:
            continue
        for place, node in sorted(places.items()):
            row = atlas.get(node)
            named = [areas[maps[m]["WorldArea"]]["Id"] for m in row["Map"]] if row else []
            linked = [location(*nodes[n][:2]) for n in nodes[node][2]]
            print(f"  {place} node {node} row {row['_row'] if row else '-'} {', '.join(named) or 'drawn'} -> {linked}")


if __name__ == "__main__":
    main()
