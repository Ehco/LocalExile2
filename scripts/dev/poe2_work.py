#!/usr/bin/env python3
"""Preview one PoE2 roadmap task on main. Only 'claim' posts a public issue."""
import argparse
import json
import os
import re
import subprocess
import sys
from typing import NamedTuple


REPO = "Ehco/LocalExile2"
API = "repos/" + REPO
WEB = "https://github.com/" + REPO
BOARD = "https://ehco.github.io/LocalExile2/#"
DOC = WEB + "/blob/main/Agents/Roadmap.md"
TASKS = "Agents/roadmap/tasks.json"
ID = re.compile(r"\b[A-Z]+-[0-9]{2,}\b")
CLAIM = re.compile(r"^\[PoE2 claim\]\s+(" + ID.pattern + ")", re.I | re.ASCII)
READ_ERRORS = (OSError, ValueError, KeyError, TypeError, AttributeError, subprocess.SubprocessError)


class Stop(Exception):
    """Only report static messages for failures involving external data."""


class Ticket(NamedTuple):
    number: int
    pr: bool
    mine: bool
    ids: list

    @property
    def url(self):
        return WEB + ("/pull/" if self.pr else "/issues/") + str(self.number)


def api(path, *args):
    proc = subprocess.run(["gh", "api", path, *args], stdout=subprocess.PIPE,
                          stderr=subprocess.PIPE, encoding="utf-8", timeout=45,
                          env=dict(os.environ, GH_HOST="github.com", GH_PROMPT_DISABLED="1"))
    if proc.returncode:
        raise Stop("GitHub API unavailable. Check gh authentication and connectivity.")
    return proc.stdout.strip()


def public_main():
    sha = api(API + "/commits/main", "--jq", ".sha")
    if not re.fullmatch("[0-9a-f]{40}", sha):
        raise Stop("Cannot verify the public main revision.")
    return sha


def roadmap(sha):
    # Pin the read to the canonical commit, regardless of local edits and fork remotes.
    data = json.loads(api(API + "/contents/" + TASKS + "?ref=" + sha,
                          "-H", "Accept: application/vnd.github.raw+json"))
    if not isinstance(data, list) or not data:
        raise Stop("No roadmap found on main.")
    rows = {}
    for row in data:
        ident = row["id"]
        if not ID.fullmatch(ident) or ident in rows:
            raise Stop("Malformed or duplicate roadmap ID.")
        # No command, branch, URL or argument supplied by a ticket is used here.
        if (row["priority"] not in ("P0", "P1", "P2")
                or row["kind"] not in ("Implementation", "Regression", "Investigation", "Live check")
                or row["suite"] not in ("Core", "Gateway", "Data")
                or not re.fullmatch("[A-Za-z_][A-Za-z_0-9]*", row["test"])
                or not isinstance(row["needs"], list)
                or not isinstance(row["done"], bool)
                or not isinstance(row["proof"], str)
                or row["done"] != bool(row["proof"].strip())
                or not isinstance(row["files"], list) or not row["files"]
                or not all(isinstance(s, str) and s.strip() for s in
                           [row["title"], row["task"], row["evidence"], row["verify"], *row["files"]])):
            raise Stop("Invalid roadmap task on main.")
        rows[ident] = row

    # Check the entire dependency graph, including tasks outside the requested group.
    unverified = set(rows)
    while unverified:
        ready = {i for i in unverified if all(n in rows and n not in unverified for n in rows[i]["needs"])}
        if not ready:
            raise Stop("Unknown or cyclic roadmap dependency.")
        unverified -= ready
    return rows


def tickets(rows, login):
    seen, active = set(), []
    for page in range(1, 101):
        endpoint = API + "/issues?state=open&sort=created&direction=asc&per_page=100&page=" + str(page)
        batch = json.loads(api(endpoint))
        if not isinstance(batch, list):
            raise Stop("Invalid issue list.")
        for obj in batch:
            if obj["state"] != "open":
                continue
            number = obj["number"]
            if type(number) is not int or number < 1 or number in seen:
                raise Stop("Inconsistent issue list. Refresh before claiming.")
            seen.add(number)
            # Claim titles reserve one ID. PR titles may name several. Ignore all bodies.
            title, pr = obj["title"], "pull_request" in obj
            if pr:
                ids = [i for i in ID.findall(title.upper()) if i in rows]
            else:
                match = CLAIM.match(title)
                ids = [match[1].upper()] if match and match[1].upper() in rows else []
            if ids:
                owner = (obj.get("user") or {}).get("login") or ""
                active.append(Ticket(number, pr, owner.casefold() == login.casefold(), ids))
        if len(batch) < 100:
            return sorted(active, key=lambda t: t.number)
    raise Stop("Issue pagination incomplete. No assignment selected.")


def overlaps(active, ident, number):
    return [t.url for t in active if t.number != number and
            (ident in t.ids or (t.mine and not t.pr))]


def post(result, rows, login):
    ident = result["id"]
    if public_main() != result["main"]:
        raise Stop("Main changed before posting. Refresh and retry.")
    title = "[PoE2 claim] " + ident
    body = (f"I am working on {ident}.\n\n[Tracker]({BOARD}{ident}) · "
            f"[Roadmap and contribution guide]({DOC})")
    # A timeout may still mean the issue exists. Never retry, close or edit automatically.
    result.update(status="conflict", reason="Posting or verification incomplete. Inspect open issues.")
    try:
        number = json.loads(api(API + "/issues", "--method", "POST",
                                "-f", "title=" + title, "-f", "body=" + body))["number"]
        if type(number) is not int or number < 1:
            return result
        result["issue"] = WEB + "/issues/" + str(number)
        after = tickets(rows, login)
        current = public_main()
        if current != result["main"]:
            return dict(result, current_main=current, reason="Main changed during claim. Stop and recheck.")
        conflicts = overlaps(after, ident, number)
        if conflicts or Ticket(number, False, True, [ident]) not in after:
            return dict(result, conflicts=conflicts, reason="Claim missing or overlapping. Stop and coordinate.")
    except (Stop, *READ_ERRORS):
        return result
    del result["reason"]
    result["status"] = "claimed"
    return result


def assignment(args):
    sha = public_main()
    rows = roadmap(sha)
    if args.id is not None and args.id not in rows:
        raise Stop("Unknown PoE2 task ID.")
    if args.group is not None and args.group not in {i.split("-")[0] for i in rows}:
        raise Stop("Unknown PoE2 group.")
    login = api("user", "--jq", ".login")
    if not login or login == "null":
        raise Stop("Sign in to github.com using gh first.")
    active = tickets(rows, login)
    mine = next((t for t in active if t.mine and not t.pr), None)
    reserved = {i for t in active for i in t.ids}

    def eligible(i):
        row = rows[i]
        return (not row["done"] and (args.include_live or row["kind"] != "Live check")
                and all(rows[n]["done"] for n in row["needs"]))

    if mine:
        ident = mine.ids[0]
    else:
        available = (i for i in rows if i not in reserved and eligible(i)
                     and (not args.id or args.id == i)
                     and (not args.group or i.startswith(args.group + "-")))
        ident = min(available, key=lambda i: rows[i]["priority"], default=None)
        if not ident:
            matches = [t for t in active if args.id in t.ids]
            result = dict(status="unavailable", main=sha, id=args.id, issue=None,
                          url=BOARD + args.id if args.id else BOARD.rstrip("#"),
                          reason="No matching open task is ready and unclaimed.",
                          conflicts=[t.url for t in matches])
            if args.id:
                row = rows[args.id]
                blocked = [n for n in row["needs"] if not rows[n]["done"]]
                if row["done"]:
                    result.update(reason="Completed on main.", proof=row["proof"])
                elif matches:
                    result["reason"] = "In review." if any(t.pr for t in matches) else "Already claimed."
                elif blocked:
                    result.update(reason="Unresolved prerequisites.", blocked_by=blocked)
                elif row["kind"] == "Live check" and not args.include_live:
                    result["reason"] = "A live check requires --include-live."
            return result

    row = rows[ident]
    result = dict(status="existing" if mine else "available", main=sha, id=ident,
                  url=BOARD + ident, issue=mine.url if mine else None, task=row,
                  test_command="dotnet test tests/GameServer." + row["suite"] +
                               ".Tests --filter FullyQualifiedName~" + row["test"])
    if mine:
        conflicts = overlaps(active, ident, mine.number)
        if conflicts or not eligible(ident):
            result.update(status="conflict", conflicts=conflicts,
                          reason="Existing claim overlaps, is complete, has prerequisites or requires --include-live.")
        return result
    return result if args.command == "next" else post(result, rows, login)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("command", choices=("next", "claim"))
    parser.add_argument("--id", type=str.upper, help="Select a task such as SKILL-01.")
    parser.add_argument("--group", type=str.upper, help="Limit new work to a group such as WORLD.")
    parser.add_argument("--include-live", action="store_true", help="Allow tasks requiring a live check.")
    args = parser.parse_args(argv)
    try:
        result = assignment(args)
    except Stop as exc:
        result = {"status": "error", "reason": str(exc)}
    except READ_ERRORS:
        result = {"status": "error", "reason": "Cannot verify task state. Check gh and API responses."}
    print(json.dumps(result, sort_keys=True))
    return {"error": 2, "conflict": 3}.get(result["status"], 0)


if __name__ == "__main__":
    sys.exit(main())
