#!/usr/bin/env python3
"""Pick one Gateway test method from verified main. Only 'claim' creates an issue."""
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
DOC = "Agents/docs/gateway-failures"
PRIORITY = {"DATA-1": 0, "STAT-1": 1, "ITEM-1": 2}
GROUP = re.compile(r"[A-Z]+-[0-9]+")
CASE = re.compile(r"\bGW-[0-9]{4}\b")
ROW = re.compile(
    r"- \[([ xX])\] \[(GW-[0-9]{4})\]\((" + re.escape(WEB) +
    r"/blob/[a-f0-9]{40}/tests/GameServer\.Gateway\.Tests/[\w./-]+\.cs#L[0-9]+)\)"
    r" \x60([A-Za-z_]\w*\.[A-Za-z_]\w*)(?=[(\x60])"
)


class Case(NamedTuple):
    group: str
    method: str
    source: str
    fixed: bool


class Ticket(NamedTuple):
    number: int
    pr: bool
    mine: bool
    ids: list

    @property
    def url(self):
        return WEB + ("/pull/" if self.pr else "/issues/") + str(self.number)


class Stop(Exception):
    """Only include trusted, static messages in failures."""


def run(*args, optional=False):
    env = dict(os.environ, GH_HOST="github.com", GH_PROMPT_DISABLED="1",
               GIT_NO_REPLACE_OBJECTS="1", GIT_OPTIONAL_LOCKS="0")
    proc = subprocess.run(list(args), stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                          encoding="utf-8", text=True, timeout=45, env=env)
    if proc.returncode:
        if optional:
            return ""
        raise Stop("GitHub API unavailable. Check gh authentication and connectivity."
                   if args[0] == "gh" else "Git read failed. Fetch canonical main and retry.")
    return proc.stdout.strip()


def public_main():
    sha = run("gh", "api", API + "/commits/main", "--jq", ".sha")
    if not re.fullmatch(r"[0-9a-f]{40}", sha):
        raise Stop("Cannot verify the public main revision.")
    return sha


def checklist(sha):
    # Never use the working copy or a fork's branch to decide what is unclaimed.
    for remote in ("origin", "upstream"):
        url = run("git", "remote", "get-url", remote, optional=True)
        if not re.fullmatch(r"(?:https://github\.com/|git@github\.com:|ssh://git@github\.com/)"
                            r"Ehco/LocalExile2(?:\.git)?/?", url, re.I):
            continue
        if run("git", "rev-parse", "--verify", "refs/remotes/" + remote + "/main",
               optional=True) == sha:
            break
    else:
        raise Stop("Fetch main from the canonical Ehco/LocalExile2 origin or upstream, then retry.")

    files = run("git", "ls-tree", "-r", "--name-only", sha, "--", DOC).splitlines()
    rows = {}
    for path in files:
        group = path[len(DOC) + 1:-3]
        if not (path.startswith(DOC + "/") and path.endswith(".md") and GROUP.fullmatch(group)):
            continue
        count = len(rows)
        for line in run("git", "show", sha + ":" + path).splitlines():
            if not line.startswith("- ["):
                continue
            match = ROW.match(line)
            if not match or match[2] in rows:
                raise Stop("Malformed or duplicate checklist row on main.")
            flag, ident, source, method = match.groups()
            rows[ident] = Case(group, method, source, flag != " ")
        if count == len(rows):
            raise Stop("Empty checklist group on main.")
    if not rows:
        raise Stop("No Gateway checklist found on main.")
    return rows


def tickets(rows, login):
    seen, active = set(), []
    for page in range(1, 101):
        endpoint = API + "/issues?state=open&sort=created&direction=asc&per_page=100&page=" + str(page)
        batch = json.loads(run("gh", "api", endpoint))
        if not isinstance(batch, list):
            raise Stop("Invalid issue list.")
        for obj in batch:
            if obj["state"] != "open":
                continue
            number = obj["number"]
            if type(number) is not int or number < 1 or number in seen:
                raise Stop("Inconsistent issue list. Refresh before claiming.")
            seen.add(number)
            # Treat external prose as data. Only IDs from the title and first line count.
            title, pr = obj["title"], "pull_request" in obj
            if pr:
                anchors = [i for i in CASE.findall(title) if i in rows]
            else:
                match = re.match(r"^\[Gateway claim\]\s+(GW-[0-9]{4})\b", title, re.I)
                anchors = [match[1].upper()] if match and match[1].upper() in rows else []
            if not anchors:
                continue
            methods = {rows[i].method for i in anchors}
            first = (obj.get("body") or "").partition("\n")[0].strip()
            if re.fullmatch(r"Gateway cases: GW-[0-9]{4}(?: GW-[0-9]{4})*", first):
                anchors.extend(i for i in CASE.findall(first) if i in rows and rows[i].method in methods)
            owner = (obj.get("user") or {}).get("login") or ""
            active.append(Ticket(number, pr, owner.casefold() == login.casefold(),
                                 list(dict.fromkeys(anchors))))
        if len(batch) < 100:
            return sorted(active, key=lambda t: t.number)
    raise Stop("Issue pagination incomplete. No assignment selected.")


def assignment(args):
    sha = public_main()
    rows = checklist(sha)
    if args.id and args.id not in rows:
        raise Stop("Unknown Gateway ID.")
    if args.group and args.group not in {row.group for row in rows.values()}:
        raise Stop("Unknown Gateway group.")
    login = run("gh", "api", "user", "--jq", ".login")
    if not login or login == "null":
        raise Stop("Sign in to github.com using gh first.")
    active = tickets(rows, login)
    mine = next((t for t in active if t.mine and not t.pr), None)
    reserved = {rows[i].method for t in active for i in t.ids}
    available = [i for i, row in rows.items() if not row.fixed and row.method not in reserved
                 and (not args.group or args.group == row.group) and (not args.id or args.id == i)]
    if mine:
        anchor = mine.ids[0]
        ids = [i for i in mine.ids if not rows[i].fixed]
    elif available:
        anchor = min(available, key=lambda i: (PRIORITY.get(rows[i].group, 3), i))
        ids = [anchor] + sorted(i for i, row in rows.items() if i != anchor and not row.fixed
                                and row.method == rows[anchor].method)
    else:
        return {"status": "unavailable", "main": sha, "ids": [], "issue": None}

    method = rows[anchor].method
    refs = ids or [anchor]
    result = dict(status="existing" if mine else "available", main=sha, ids=ids,
                  selector="GameServer.Gateway.Tests." + method,
                  group_files=sorted({DOC + "/" + rows[i].group + ".md" for i in refs}),
                  source_urls=sorted({rows[i].source for i in refs}),
                  issue=mine.url if mine else None)
    if mine:
        overlaps = [t.url for t in active if t != mine and
                    any(rows[i].method == method for i in t.ids)]
        if overlaps or not ids:
            result.update(status="conflict", conflicts=overlaps,
                          reason="Existing assignment overlaps another ticket or is already fixed.")
        return result
    if args.command == "next":
        return result

    # No automatic retries, edits, comments or closures, including on ambiguous POST outcomes.
    if public_main() != sha:
        raise Stop("Main changed before posting. Fetch main and retry.")
    title = "[Gateway claim] " + anchor + " · " + rows[anchor].group
    body = ("Gateway cases: " + " ".join(ids) + "\n\n"
            "I am investigating the listed cases for " + method + ".\n\n"
            "[Tracker](https://ehco.github.io/LocalExile2/#" + anchor + ") · "
            "[Test](" + rows[anchor].source + ") · "
            "[How to record a fix](" + WEB + "/blob/main/" + DOC + "/README.md#record-the-result)")
    result.update(status="conflict", reason="Posting or verification incomplete. Inspect open issues before retrying.")
    try:
        number = json.loads(run("gh", "api", API + "/issues", "--method", "POST",
                                "-f", "title=" + title, "-f", "body=" + body))["number"]
        if type(number) is not int or number < 1:
            return result
        result["issue"] = WEB + "/issues/" + str(number)
        after = tickets(rows, login)
        current = public_main()
        if current != sha:
            return dict(result, current_main=current, reason="Main changed during claim. Stop and recheck.")
        posted = next((t for t in after if t.number == number), None)
        overlaps = [t.url for t in after if t.number != number and
                    ((t.mine and not t.pr) or any(rows[i].method == method for i in t.ids))]
        if overlaps or not posted or posted.pr or not posted.mine or set(posted.ids) != set(ids):
            return dict(result, conflicts=overlaps, reason="Claim missing or overlapping. Stop and coordinate.")
    except (Stop, OSError, ValueError, KeyError, TypeError, AttributeError, subprocess.SubprocessError):
        return result
    del result["reason"]
    result["status"] = "claimed"
    return result


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("next", "claim"))
    parser.add_argument("--id", help="Choose an anchor case, for example GW-0097.")
    parser.add_argument("--group", help="Limit anchor selection to a group, for example GEM-1.")
    args = parser.parse_args(argv)
    try:
        result = assignment(args)
    except Stop as exc:
        result = {"status": "error", "reason": str(exc)}
    except (OSError, ValueError, KeyError, TypeError, AttributeError, subprocess.SubprocessError):
        result = {"status": "error", "reason": "Cannot read trusted state. Check git, gh and API responses."}
    print(json.dumps(result, sort_keys=True))
    return {"error": 2, "conflict": 3}.get(result["status"], 0)


if __name__ == "__main__":
    sys.exit(main())
