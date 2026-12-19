"""Takes files out of the PoE2 Steam bundles through scripts/re/poe2/steamdump, for dat.py and monster_varieties.py.

With POE2_STEAMDUMP set to a built steamdump.exe one process stays open (`--serve`) and answers every request: opening the
bundle index takes seconds, and the generators ask for thousands of files in small batches. Without it, `dotnet run`
each time, as before."""
import atexit
import os
import subprocess
import threading

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_BUNDLES = (os.getenv("POE2_BUNDLES") or os.getenv("Game_POE2_BUNDLES")
                   or r"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\Bundles2")
_open = {}


def close():
    while _open:
        _, p = _open.popitem()
        try:
            p.stdin.close()
        except BrokenPipeError:
            pass
        try:
            p.wait(10)
        except subprocess.TimeoutExpired:
            p.kill()
            p.wait()
        finally:
            p.stdout.close()


def _server(exe, bundles, cache):
    key = (exe, bundles, os.path.abspath(cache))
    if key not in _open or _open[key].poll() is not None:
        if not _open:
            atexit.register(close)
        _open[key] = subprocess.Popen([exe, bundles, os.path.abspath(cache), "--serve"], stdin=subprocess.PIPE,
                                      stdout=subprocess.PIPE, text=True, encoding="utf-8", bufsize=1)
    return _open[key]


def dump(bundles, cache, paths):
    """Writes each path to the cache; returns steamdump's lines ("<path>: not found" for the missing ones)."""
    # SteamDump flattens forward slashes. Backslashes, drives and protocol delimiters are unsafe.
    for path in paths:
        if not path or path in (".", "..") or any(c in path for c in "\\:\r\n\0"):
            raise ValueError(f"Invalid bundle path: {path!r}")
    exe = os.environ.get("POE2_STEAMDUMP")
    if not exe:
        out = []
        # Batches: Windows refuses a command line over 32 k characters.
        for i in range(0, len(paths), 300):
            cmd = [os.environ.get("LE2_DOTNET", "dotnet"), "run", "--project", os.path.join(HERE, "steamdump"), "-c", "Release", "--", bundles, cache] + paths[i:i + 300]
            r = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")
            if r.returncode:
                raise SystemExit(f"steamdump failed ({r.returncode}): {r.stdout[-2000:]}{r.stderr[-2000:]}")
            out += r.stdout.splitlines()
        return out
    p = _server(exe, bundles, cache)

    def ask():
        try:
            for path in paths:
                p.stdin.write(path + "\n")
            p.stdin.write("\n")
            p.stdin.flush()
        except BrokenPipeError:
            pass  # The reader reports the extractor's exit.

    writer = threading.Thread(target=ask)
    writer.start()
    out = []
    while True:
        line = p.stdout.readline()
        if not line:
            raise SystemExit("steamdump closed")
        if line.strip() == "#done":
            break
        out.append(line.rstrip("\r\n"))
    writer.join()
    return out
