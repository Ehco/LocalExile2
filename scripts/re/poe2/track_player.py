"""PoE2 player-cell tracker for a client build whose addresses are not known (scripts/re/frida/poe2-track-player.js pins
0.5.5e's): finds the player's Positioned component in the client's memory by its cell, from outside the process (Windows
ReadProcessMemory: nothing is injected, hooked or written).

    python scripts/re/poe2/track_player.py <log> [--spawn 296,262 [--spawn x,y ...]] [--process PathOfExileSteam_le2.exe]

Run it while the player stands, unmoved, on the cell the Gateway spawned it on (G1_town's is 296, 262). Every object
holding that cell at +0x444/+0x448 behind a vtable of the client is a candidate; all are polled every 10 ms and each
change is written to <log> as {"id": candidate, "spawn": "x,y", "now": wall-clock ms, "cell": "x,y"}. The candidate
that follows the walk is the player's. Several --spawn cells track several objects at once (the player and monsters
standing on their placed cells). Ctrl-C, or the client closing, ends it.
"""
import argparse
import ctypes
import json
import struct
import time
from ctypes import wintypes

CELL_OFFSET = 0x444
PIECE = 8 * 1024 * 1024
MEM_COMMIT, MEM_PRIVATE, PAGE_READWRITE = 0x1000, 0x20000, 0x04
PROCESS_QUERY_INFORMATION, PROCESS_VM_READ = 0x0400, 0x0010
TH32CS_SNAPPROCESS, TH32CS_SNAPMODULE, TH32CS_SNAPMODULE32 = 0x02, 0x08, 0x10

k32 = ctypes.WinDLL("kernel32", use_last_error=True)


class MBI(ctypes.Structure):
    _fields_ = [("BaseAddress", ctypes.c_void_p), ("AllocationBase", ctypes.c_void_p),
                ("AllocationProtect", wintypes.DWORD), ("PartitionId", wintypes.WORD), ("RegionSize", ctypes.c_size_t),
                ("State", wintypes.DWORD), ("Protect", wintypes.DWORD), ("Type", wintypes.DWORD)]


class PROCESSENTRY32(ctypes.Structure):
    _fields_ = [("dwSize", wintypes.DWORD), ("cntUsage", wintypes.DWORD), ("th32ProcessID", wintypes.DWORD),
                ("th32DefaultHeapID", ctypes.c_size_t), ("th32ModuleID", wintypes.DWORD), ("cntThreads", wintypes.DWORD),
                ("th32ParentProcessID", wintypes.DWORD), ("pcPriClassBase", wintypes.LONG), ("dwFlags", wintypes.DWORD),
                ("szExeFile", ctypes.c_char * 260)]


class MODULEENTRY32(ctypes.Structure):
    _fields_ = [("dwSize", wintypes.DWORD), ("th32ModuleID", wintypes.DWORD), ("th32ProcessID", wintypes.DWORD),
                ("GlblcntUsage", wintypes.DWORD), ("ProccntUsage", wintypes.DWORD),
                ("modBaseAddr", ctypes.c_void_p), ("modBaseSize", wintypes.DWORD), ("hModule", wintypes.HMODULE),
                ("szModule", ctypes.c_char * 256), ("szExePath", ctypes.c_char * 260)]


k32.OpenProcess.restype = wintypes.HANDLE
k32.CreateToolhelp32Snapshot.restype = wintypes.HANDLE
k32.VirtualQueryEx.argtypes = [wintypes.HANDLE, ctypes.c_void_p, ctypes.POINTER(MBI), ctypes.c_size_t]
k32.VirtualQueryEx.restype = ctypes.c_size_t
k32.ReadProcessMemory.argtypes = [wintypes.HANDLE, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t,
                                  ctypes.POINTER(ctypes.c_size_t)]


def find_process(name):
    snap = k32.CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0)
    entry = PROCESSENTRY32(dwSize=ctypes.sizeof(PROCESSENTRY32))
    ok = k32.Process32First(snap, ctypes.byref(entry))
    while ok:
        if entry.szExeFile.decode(errors="replace").lower() == name.lower():
            k32.CloseHandle(snap)
            return entry.th32ProcessID
        ok = k32.Process32Next(snap, ctypes.byref(entry))
    raise SystemExit(f"no process named {name}")


def main_module(pid):
    snap = k32.CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid)
    entry = MODULEENTRY32(dwSize=ctypes.sizeof(MODULEENTRY32))
    if not k32.Module32First(snap, ctypes.byref(entry)):
        raise SystemExit("cannot list the client's modules (run at the same privilege level as the client)")
    k32.CloseHandle(snap)
    return entry.modBaseAddr, entry.modBaseSize


def read(process, address, size):
    buffer = ctypes.create_string_buffer(size)
    done = ctypes.c_size_t()
    if not k32.ReadProcessMemory(process, address, buffer, size, ctypes.byref(done)):
        return None
    return buffer.raw[:done.value]


def private_regions(process):
    """The client's own writable memory: its heaps. Mapped and write-combined (GPU) memory is left alone."""
    at, info = 0, MBI()
    while k32.VirtualQueryEx(process, at, ctypes.byref(info), ctypes.sizeof(info)):
        base = info.BaseAddress or 0
        if info.State == MEM_COMMIT and info.Type == MEM_PRIVATE and info.Protect == PAGE_READWRITE:
            yield base, info.RegionSize
        at = base + info.RegionSize


def search(process, module, spawn):
    base, size = module
    pattern = struct.pack("<ii", *spawn)
    found = []
    for region, length in private_regions(process):
        for off in range(0, length, PIECE):
            data = read(process, region + off, min(PIECE + len(pattern) - 1, length - off))
            if not data:
                continue
            at = data.find(pattern)
            while at >= 0:
                address = region + off + at
                obj = address - CELL_OFFSET
                head = read(process, obj, 8) if obj % 8 == 0 else None
                if head and len(head) == 8 and base <= struct.unpack("<Q", head)[0] < base + size:
                    found.append(address)
                at = data.find(pattern, at + 1)
    return found


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("log")
    ap.add_argument("--spawn", action="append", help="x,y (repeatable); default 296,262")
    ap.add_argument("--process", default="PathOfExileSteam_le2.exe")
    args = ap.parse_args()
    spawns = [tuple(int(v) for v in s.split(",")) for s in (args.spawn or ["296,262"])]

    pid = find_process(args.process)
    process = k32.OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, False, pid)
    if not process:
        raise SystemExit("cannot open the client (run at the same privilege level as the client)")
    started = time.time()
    module = main_module(pid)
    candidates, origin = [], []
    for spawn in spawns:
        found = search(process, module, spawn)
        print(f"{len(found)} candidates at {spawn}", flush=True)
        candidates += found
        origin += ["%d,%d" % spawn] * len(found)
    print(f"ready: {len(candidates)} candidates, searched in {time.time() - started:.1f} s", flush=True)
    if not candidates:
        raise SystemExit("none found: were the objects still on their cells?")

    last = [None] * len(candidates)
    with open(args.log, "w", encoding="utf-8") as log:
        while True:
            now, alive = int(time.time() * 1000), False
            for i, address in enumerate(candidates):
                data = read(process, address, 8)
                if not data or len(data) != 8:
                    continue
                alive = True
                cell = "%d,%d" % struct.unpack("<ii", data)
                if cell != last[i]:
                    last[i] = cell
                    log.write(json.dumps({"id": i, "spawn": origin[i], "now": now, "cell": cell}) + "\n")
                    log.flush()
            if not alive:
                print("the client is gone", flush=True)
                return
            time.sleep(0.01)


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        pass
