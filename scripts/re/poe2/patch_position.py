"""Optional client patch for smooth movement in lockstep (PORTING-POE2.md, "A later client"): a few bytes, on a copy of
the client. Run it on the output of `GameServer.Auth patch`, never on the install's exe.

    python scripts/re/poe2/patch_position.py data/poe2/PathOfExileSteam.patched.exe [--check]

1. position: the C->S 0x63 sender fills x, y only outside lockstep, and the server, which then has to estimate where the
   player walked, puts the client back where its estimate says: the player is pulled back at walls and objects. Without
   that jump the client always sends its cell, which the Gateway already takes (InstanceSessionPoe2: a move with a cell
   restarts the walk there).
2. echo: the S->C 0x64 handler puts a lockstep client on the echoed cell, which is the client's own a moment ago: a
   small pull back at each turn. Without its mode test it does what it does outside lockstep: under 46 cells away it
   keeps its place and only bends its direction to the server's line.

Made for Steam build 26744644; the code around each jump has to match exactly once, or nothing is written.
"""
import argparse
import os
import shutil
import sys

# (name, code before, the jump, code after). The jump is replaced by as many NOPs.
SITES = [
    # mov rax,[rdi+1a0h]; cmp byte [rax+669h],2; | je | ; mov rax,[rdi+188h]; mov rcx,[rax+8]; mov rax,[rcx+98h];
    # mov rcx,[rax+444h] (the player's cell)
    ("position", bytes.fromhex("488b87a001000080b86906000002"), bytes.fromhex("741e"),
     bytes.fromhex("488b8788010000488b4808488b8198000000488b8844040000")),
    # call [rax+1d8h] (the network mode); cmp eax,1; | jne <place> | ; the squared distance to the echoed cell
    ("echo", bytes.fromhex("ff90d801000083f801"), bytes.fromhex("0f8551010000"),
     bytes.fromhex("498b4608488b8898000000418b57282b9144040000")),
]


def locate(data):
    """[(name, offset of the jump, its bytes, already patched)], or exits unless every site is there exactly once."""
    found = []
    for name, before, jump, after in SITES:
        nops = b"\x90" * len(jump)
        counts = data.count(before + jump + after), data.count(before + nops + after)
        if counts not in ((1, 0), (0, 1)):
            sys.exit(f"the {name} code was not found exactly once (unpatched, patched: {counts}): "
                     "not a build this patch knows")
        done = counts == (0, 1)
        found.append((name, data.index(before + (nops if done else jump) + after) + len(before), jump, done))
    return found


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("exe", help="the key-patched client copy to change in place")
    ap.add_argument("--check", action="store_true", help="only say whether the jump is there")
    args = ap.parse_args()
    if os.path.basename(args.exe).lower() == "pathofexilesteam.exe":
        sys.exit("refusing the install's own exe: give the patched copy")
    data = open(args.exe, "rb").read()

    sites = locate(data)
    for name, at, jump, done in sites:
        print(f"{name}: {'patched' if done else 'unpatched'} at file offset 0x{at:x}")
    todo = [(at, jump) for _, at, jump, done in sites if not done]
    if args.check or not todo:
        return

    # The copy as it was before the first patch.
    backup = args.exe + ".before-position"
    if len(todo) == len(sites):
        shutil.copyfile(args.exe, backup)
    expected = bytearray(data)
    for at, jump in todo:
        expected[at:at + len(jump)] = b"\x90" * len(jump)
    with open(args.exe, "r+b") as f:
        for at, jump in todo:
            f.seek(at)
            f.write(b"\x90" * len(jump))
    if open(args.exe, "rb").read() != bytes(expected):
        with open(args.exe, "wb") as f:
            f.write(data)
        sys.exit("the file did not change as expected; restored")
    print(f"patched {len(todo)} place(s); the copy without them is {backup}")


if __name__ == "__main__":
    main()
