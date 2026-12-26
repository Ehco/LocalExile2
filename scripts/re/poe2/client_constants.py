"""The one constant of the client the Gateway needs for the latency answers (Poe2LatencyAnswers.cs): the 64-byte table
that keys the "HNC" side channel.

    python scripts/re/poe2/client_constants.py

Reads PathOfExileSteam.exe (or PathOfExile.exe) at POE2_EXE, or beside POE2_BUNDLES (default: the Steam install of
extractor.py), and writes data/poe2/client-constants.json. The table is found by the loop that XORs it into the key
(0x142609406 in 1.0.1: lea rcx, table; lea r8, its end) and checked against its known hash. It has not changed since
PoE1's 3.29.
"""
import hashlib
import json
import os
from pathlib import Path
import re
import struct
import sys

SHA256 = "0e88f29acc9cab88ee400ca78bbfeeeaebc333afb11f1ea9be3fd37aeb7cbc31"
# lea rcx, [rip+table]; lea r8, [rip+end]; padding; movzx eax, [rcx]; xor [rdx], al
LOOP = re.compile(rb"\x48\x8d\x0d(....)\x4c\x8d\x05....(?:(?!\x48\x8d\x0d).){0,32}?\x0f\xb6\x01\x30\x02", re.S)
OUT = Path(__file__).resolve().parents[3] / "data/poe2/client-constants.json"


def sections(exe):
    """(virtual address, raw offset, raw size) of each section of a PE file."""
    pe = struct.unpack_from("<I", exe, 0x3C)[0]
    count, optional = struct.unpack_from("<H", exe, pe + 6)[0], struct.unpack_from("<H", exe, pe + 20)[0]
    for i in range(count):
        _, address, size, offset = struct.unpack_from("<4I", exe, pe + 24 + optional + 40 * i + 8)
        yield address, offset, size


def hnc_mask(exe):
    layout = list(sections(exe))
    for match in LOOP.finditer(exe):
        at = match.start()
        here = next((a + at - o for a, o, n in layout if o <= at < o + n), None)
        if here is None:
            continue
        target = here + 7 + struct.unpack("<i", match[1])[0]
        table = next((exe[o + target - a:o + target - a + 64] for a, o, n in layout if a <= target < a + n), b"")
        if hashlib.sha256(table).hexdigest() == SHA256:
            return table
    raise SystemExit("The HNC table was not found in this client.")


def beside(bundles):
    """The client's program next to a Bundles2 folder, None without one (a copy of the bundles alone)."""
    paths = [Path(bundles).parent / name for name in ("PathOfExileSteam.exe", "PathOfExile.exe")]
    return next((path for path in paths if path.is_file()), None)


def client():
    if os.getenv("POE2_EXE"):
        return Path(os.environ["POE2_EXE"])
    from extractor import DEFAULT_BUNDLES
    bundles = os.getenv("POE2_BUNDLES") or DEFAULT_BUNDLES
    return beside(bundles) or sys.exit(f"No PathOfExileSteam.exe beside {bundles}. Set POE2_EXE.")


if __name__ == "__main__":
    mask = hnc_mask(client().read_bytes())
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps({"HncMask": mask.hex().upper()}) + "\n", encoding="utf-8")
    print(f"Wrote {OUT}")
