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
3. action: an actor that starts an action (S->C 0x1c8) is put on the action's start cell at once in lockstep
   (0x141e50048 compares it with the actor's cell): a monster whose path the server estimated, or the player after an
   approach the client walked, jumped there. With two jumps changed the rule outside lockstep applies in every mode:
   only from 46 cells away (0x844 squared). The lockstep test always skips to that rule, and the rule's own "only
   outside lockstep" test is gone.

4. Steam build 27491293 additionally keeps a distant action start from moving the player, and
   lets the client refresh its weapon stance across area changes.

The older 26744644 and 27347227 layouts use four sites. Every site must match exactly once.
"""
from pathlib import Path
import argparse
import os
import sys

NOP = b"\x90"

# (name, code before, the jump, code after, its replacement or None for NOPs).
SITES = [
    # mov rax,[rdi+1a0h]; cmp byte [rax+669h],2; | je | ; mov rax,[rdi+188h]; mov rcx,[rax+8]; mov rax,[rcx+98h];
    # mov rcx,[rax+444h] (the player's cell)
    ("position", bytes.fromhex("488b87a001000080b86906000002"), bytes.fromhex("741e"),
     bytes.fromhex("488b8788010000488b4808488b8198000000488b8844040000"), None),
    # call [rax+1d8h] (the network mode); cmp eax,1; | jne <place> | ; the squared distance to the echoed cell
    ("echo", bytes.fromhex("ff90d801000083f801"), bytes.fromhex("0f8551010000"),
     bytes.fromhex("498b4608488b8898000000418b57282b9144040000"), None),
    # call [rax+1d8h] (mode); cmp eax,2; | jne +2b -> jmp +2b | ; mov r9,[rbx+8]; mov r8d,[rdi]  (lockstep: place at once)
    ("action-lockstep", bytes.fromhex("ff90d801000083f802"), bytes.fromhex("752b"),
     bytes.fromhex("4c8b4b08448b07"), bytes.fromhex("eb2b")),
    # call [rax+1d8h] (mode); cmp eax,1; | jne <skip> | ; mov r9,[rbx+8]; mov r8d,[rdi]; mov rax,[r9+98h]
    ("action-distance", bytes.fromhex("ff90d801000083f801"), bytes.fromhex("0f8581000000"),
     bytes.fromhex("4c8b4b08448b07498b8198000000"), None),
]

# The same four places in the 1.0.0 client (Steam build 27347227).
SITES_100 = [
    ("position", bytes.fromhex("488b87a001000080b88c06000002"), bytes.fromhex("741e"),
     bytes.fromhex("488b8788010000488b4808488b8198000000488b884c040000"), None),
    ("echo", bytes.fromhex("ff90f801000083f801"), bytes.fromhex("0f8551010000"),
     bytes.fromhex("488b4608488b8898000000418b56282b914c040000"), None),
    ("action-lockstep", bytes.fromhex("ff90f801000083f802"), bytes.fromhex("752c"),
     bytes.fromhex("4c8b4b08498b8998000000"), bytes.fromhex("eb2c")),
    ("action-distance", bytes.fromhex("ff90f801000083f801"), bytes.fromhex("0f858e000000"),
     bytes.fromhex("4c8b4b08498b8198000000"), None),
]

# Steam build 27491293 includes the stance and action changes from PR #8. The mode's vtable slot moved to +0x1f8, its byte to +0x68c, the cell to +0x44c.
SITES_100_LATE = [
    # mov rax,[rdi+1a0h]; mov [rsp+38h],rsi; cmp byte [rax+68ch],2; | je | ; mov rax,[rdi+188h]; mov rcx,[rax+8];
    # mov rax,[rcx+98h]
    ("position", bytes.fromhex("488b87a0010000488974243880b88c06000002"), bytes.fromhex("741e"),
     bytes.fromhex("488b8788010000488b4808488b8198000000"), None),
    # call [rax+1f8h]; cmp eax,1; | jne <place> | ; mov rax,[rsi+8]; mov rcx,[rax+98h]; mov edx,[r14+28h]; sub edx,[rcx+44ch]
    ("echo", bytes.fromhex("ff90f801000083f801"), bytes.fromhex("0f8551010000"),
     bytes.fromhex("488b4608488b8898000000418b56282b914c040000"), None),
    # call [rax+1f8h]; cmp eax,2; | jne +2c -> jmp +2c | ; mov r9,[rbx+8]; mov rcx,[r9+98h]
    ("action-lockstep", bytes.fromhex("488b01ff90f801000083f802"), bytes.fromhex("752c"),
     bytes.fromhex("4c8b4b08498b8998000000"), bytes.fromhex("eb2c")),
    # call [rax+1f8h]; cmp eax,1; | jne <skip> | ; mov r9,[rbx+8]; mov rax,[r9+98h]; mov edx,[rax+450h]
    ("action-distance", bytes.fromhex("488b01ff90f801000083f801"), bytes.fromhex("0f858e000000"),
     bytes.fromhex("4c8b4b08498b81980000008b9050040000"), None),
    # The promotion's 46-cell rule (squared 0x844) that the two action sites leave: a 0x1c8 from-cell further off
    # still put the player there. In lockstep the server only estimates the cell between moves, and a skill the 1.0
    # client walks through (or stands for, when it is aimed at a monster) puts the estimate 50+ cells off (live
    # 2026-12-20: 51 and 57). imul edx,edx; imul ecx,ecx; add edx,ecx; cmp edx,844h; | jb <skip> -> jmp | ; movd xmm2,r8d
    ("action-never", bytes.fromhex("0fafd20fafc903d181fa44080000"), bytes.fromhex("7252"),
     bytes.fromhex("66410f6ed0"), bytes.fromhex("eb52")),
    # The Actor's stance listener (0x142224b40, vtable slot 0x143a92a28): for a server object (id below 0x40000000)
    # it returns at once while the network mode is not 0, so in lockstep the player keeps stance "default" in every
    # area after the first (traced live 2026-12-20: mode 2, Lightning Arrow "PeekCombo failed! [ stance: default ]",
    # a melee swing and no arrow). mov rcx,[rcx+78h]; mov rax,[rcx]; call [rax+1f8h]; test eax,eax; | jne <end> | ;
    # mov rcx,[r15+8]; mov rax,[r15+228h]
    ("stance", bytes.fromhex("488b4978488b01ff90f801000085c0"), bytes.fromhex("0f854b0a0000"),
     bytes.fromhex("498b4f08498b8728020000"), None),
]

BUILDS = {"26744644": SITES, "27347227": SITES_100, "27491293": SITES_100_LATE}


def locate(data):
    """[(name, offset of the jump, its replacement, already patched)] of the build whose sites are all there exactly
    once, or exits."""
    errors = []
    for build, sites in BUILDS.items():
        try:
            found = locate_sites(data, sites)
        except ValueError as e:
            errors.append(f"{build}: {e}")
            continue
        print(f"build {build}")
        return found
    sys.exit("not a build this patch knows:\n  " + "\n  ".join(errors))


def locate_sites(data, sites):
    found = []
    for name, before, jump, after, replacement in sites:
        new = replacement or NOP * len(jump)
        counts = data.count(before + jump + after), data.count(before + new + after)
        if counts not in ((1, 0), (0, 1)):
            raise ValueError(f"the {name} code was not found exactly once (unpatched, patched: {counts})")
        done = counts == (0, 1)
        found.append((name, data.index(before + (new if done else jump) + after) + len(before), new, done))
    return found


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("exe", help="the key-patched client copy to change in place")
    ap.add_argument("--check", action="store_true", help="only say which places are patched")
    args = ap.parse_args()
    if os.path.basename(args.exe).lower() == "pathofexilesteam.exe":
        sys.exit("refusing the install's own exe: give the patched copy")
    data = Path(args.exe).read_bytes()

    sites = locate(data)
    for name, at, _, done in sites:
        print(f"{name}: {'patched' if done else 'unpatched'} at file offset 0x{at:x}")
    todo = [(at, new) for _, at, new, done in sites if not done]
    if args.check or not todo:
        return

    # The copy as it was before the first patch.
    backup = args.exe + ".before-position"
    # A four-site 1.0 copy may be upgraded in place. Preserve the earliest backup and
    # keep a separate rollback copy for a partial upgrade, even if the first backup is gone.
    if len(todo) != len(sites):
        backup += "-upgrade"
    if not os.path.exists(backup):
        with open(backup, "xb") as original:
            original.write(data)
    elif Path(backup).read_bytes() != data:
        sys.exit(f"existing backup differs: {backup}. Use a separate copy.")
    expected = bytearray(data)
    for at, new in todo:
        expected[at:at + len(new)] = new
    with open(args.exe, "r+b") as f:
        for at, new in todo:
            f.seek(at)
            f.write(new)
    if Path(args.exe).read_bytes() != bytes(expected):
        with open(args.exe, "wb") as f:
            f.write(data)
        sys.exit("the file did not change as expected; restored")
    print(f"patched {len(todo)} place(s); the copy without them is {backup}")


if __name__ == "__main__":
    main()
