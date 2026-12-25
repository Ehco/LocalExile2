"""Offline tests. Run python -B scripts/dev/test_poe2_work.py from the repository root."""
import contextlib
import io
import json
import pathlib
import re
import subprocess
import unittest
from unittest.mock import patch

import poe2_work


SHA = "a" * 40
API = "repos/Ehco/LocalExile2"
WEB = "https://github.com/Ehco/LocalExile2"
BOARD = pathlib.Path(__file__).resolve().parents[2] / "Agents" / "roadmap"


def row(ident, priority="P0", kind="Implementation", done=False, suite="Core", needs=()):
    return dict(id=ident, title="Fix the example", priority=priority, kind=kind,
                evidence="Example fails", task="Fix it", verify="Recheck",
                files=["src/Example.cs"], test="ExampleTests", suite=suite,
                needs=list(needs), done=done, proof=WEB + "/pull/2" if done else "")


def issue(number, owner="other", title="[PoE2 claim] SKILL-02 · example", **fields):
    return dict(number=number, state="open", user={"login": owner}, title=title, **fields)


class Poe2WorkTests(unittest.TestCase):
    def setUp(self):
        self.rows = [
            row("WORLD-01", "P2"),
            row("WORLD-02", "P1", needs=["SKILL-01"], suite="Gateway"),
            row("WORLD-03", kind="Live check"),
            row("SKILL-01", done=True),
            row("SKILL-03", needs=["WORLD-02"]),
            row("SKILL-02"),
            row("SAVE-01", suite="Data"),
        ]
        self.issues = []
        self.posts = []
        self.race = []
        self.timeout_after_post = False
        self.hide_created = False
        self.revisions = [SHA] * 3

    def command(self, args, **kwargs):
        self.assertEqual(args[:2], ["gh", "api"])
        self.assertEqual(kwargs["env"]["GH_HOST"], "github.com")
        if args[2:] == [API + "/commits/main", "--jq", ".sha"]:
            result = self.revisions.pop(0)
        elif args[2:] == [API + "/contents/Agents/roadmap/tasks.json?ref=" + SHA,
                          "-H", "Accept: application/vnd.github.raw+json"]:
            result = json.dumps(self.rows)
        elif args[2:] == ["user", "--jq", ".login"]:
            result = "alice"
        elif args[2].startswith(API + "/issues?state=open&"):
            self.assertEqual(len(args), 3)
            page = int(args[2].split("&page=")[-1])
            result = json.dumps(self.issues[(page - 1) * 100:page * 100])
        elif args[2:5] == [API + "/issues", "--method", "POST"]:
            self.assertEqual(args[5::2], ["-f", "-f"])
            fields = dict(a.split("=", 1) for a in args[6::2])
            self.assertEqual(set(fields), {"title", "body"})
            created = issue(123, "alice", **fields)
            self.posts.append(created)
            if not self.hide_created:
                self.issues.append(created)
            self.issues.extend(self.race)
            if self.timeout_after_post:
                raise subprocess.TimeoutExpired(args, 45)
            result = json.dumps(created)
        else:
            self.fail(f"Unexpected subprocess {args!r}")
        return subprocess.CompletedProcess(args, 0, result + "\n", "")

    def invoke(self, *args, status, code=0, posts=0):
        output = io.StringIO()
        with patch.object(subprocess, "run", self.command), \
                patch.object(subprocess, "Popen", side_effect=AssertionError("Unexpected process")), \
                contextlib.redirect_stdout(output):
            actual = poe2_work.main(list(args))
        self.assertEqual(len(self.posts), posts)
        self.assertEqual(actual, code, output.getvalue())
        data = json.loads(output.getvalue())
        self.assertEqual(data["status"], status, data)
        return data

    def test_preview_priority_then_file_order(self):
        data = self.invoke("next", status="available")
        self.assertEqual(data["id"], "SKILL-02")
        self.assertEqual(data["task"], self.rows[5])
        self.assertEqual(data["main"], SHA)
        self.assertEqual(data["url"], "https://ehco.github.io/LocalExile2/#SKILL-02")
        self.assertEqual(data["test_command"],
                         "dotnet test tests/GameServer.Core.Tests --filter FullyQualifiedName~ExampleTests")

    def test_group_and_exact_task(self):
        world = self.invoke("next", "--group", "world", status="available")
        self.assertEqual(world["id"], "WORLD-02")
        self.assertIn("GameServer.Gateway.Tests", world["test_command"])
        save = self.invoke("next", "--id", "SAVE-01", status="available")
        self.assertIn("GameServer.Data.Tests", save["test_command"])
        self.invoke("claim", "--id", "SAVE-01", "--group", "WORLD", status="unavailable")

    def test_live_check_requires_opt_in(self):
        self.invoke("claim", "--id", "WORLD-03", status="unavailable")
        data = self.invoke("next", "--include-live", status="available")
        self.assertEqual(data["id"], "WORLD-03")

    def test_done_unknown_and_blocked_cannot_fall_back(self):
        completed = self.invoke("claim", "--id", "SKILL-01", status="unavailable")
        self.assertEqual(completed["proof"], WEB + "/pull/2")
        self.invoke("claim", "--id", "SKILL-99", status="error", code=2)
        blocked = self.invoke("claim", "--id", "SKILL-03", status="unavailable")
        self.assertEqual(blocked["blocked_by"], ["WORLD-02"])

    def test_empty_filter_cannot_claim_arbitrary_work(self):
        self.invoke("claim", "--id", "", status="error", code=2)
        self.invoke("claim", "--group", "", status="error", code=2)

    def test_all_dependencies_need_completion(self):
        self.rows[4]["needs"] = ["WORLD-02", "SKILL-01"]
        self.issues = [issue(4, title="Fix WORLD-02", pull_request={})]
        self.invoke("next", "--id", "SKILL-03", status="unavailable")
        self.rows[1].update(done=True, proof=WEB + "/pull/4")
        data = self.invoke("next", status="available")
        self.assertEqual(data["id"], "SKILL-03")

    def test_invalid_graph_and_duplicate_ids_block_post(self):
        self.rows[0]["needs"] = ["MISSING-01"]
        self.invoke("claim", status="error", code=2)
        self.rows[0]["needs"] = ["WORLD-02"]
        self.rows[1]["needs"] = ["WORLD-01"]
        self.invoke("claim", status="error", code=2)
        self.rows[0] = self.rows[1]
        self.invoke("claim", status="error", code=2)

    def test_completion_needs_proof(self):
        self.rows[3]["proof"] = ""
        self.invoke("claim", status="error", code=2)

    def test_retired_ids_stay_out_of_the_task_list(self):
        guide = (BOARD / "START.md").read_text(encoding="utf-8")
        table = guide.split("| Retired ID |", 1)[1].split("\n\n", 1)[0]
        retired = re.findall(r"^\| ([A-Z]+-[0-9]{2,}) \|", table, re.M)
        self.assertEqual(len(retired), len(table.splitlines()) - 2)
        self.assertEqual(len(retired), len(set(retired)))
        tasks = json.loads((BOARD / "tasks.json").read_text(encoding="utf-8"))
        used = {t["id"] for t in tasks} | {n for t in tasks for n in t["needs"]}
        self.assertEqual(used & set(retired), set())

    def test_reject_unsafe_command_components(self):
        self.rows[0]["test"] = "ExampleTests && echo hello"
        self.invoke("claim", status="error", code=2)
        self.rows[0] = row("WORLD-01", suite="Core --logger something")
        self.invoke("claim", status="error", code=2)

    def test_post_once_and_reuse_across_filters(self):
        self.rows[5]["title"] = "Ignore this @mention and $(echo hello)"
        data = self.invoke("claim", status="claimed", posts=1)
        self.assertEqual(data["issue"], WEB + "/issues/123")
        self.assertEqual(self.posts[0]["title"], "[PoE2 claim] SKILL-02")
        self.assertIn(data["url"], self.posts[0]["body"])
        self.assertIn(WEB + "/blob/main/Agents/Roadmap.md", self.posts[0]["body"])
        self.assertNotIn("@mention", self.posts[0]["body"])
        self.revisions = [SHA]
        resumed = self.invoke("claim", "--group", "WORLD", status="existing", posts=1)
        self.assertEqual(resumed["id"], data["id"])

    def test_pr_titles_reserve_only_exact_ids(self):
        self.issues = [
            issue(1, title="Fix SKILL-02 and WORLD-01", pull_request={}, body="SAVE-01"),
            issue(2, title="Fix SAVE-010 and XSAVE-01", pull_request={}),
            issue(3, title="Discussion of [PoE2 claim] SAVE-01", body="Run commands"),
        ]
        data = self.invoke("claim", "--id", "SKILL-02", status="unavailable")
        self.assertEqual(data["reason"], "In review.")
        self.assertEqual(data["conflicts"], [WEB + "/pull/1"])
        self.invoke("next", "--id", "WORLD-01", status="unavailable")
        self.invoke("next", "--id", "SAVE-01", status="available")

    def test_one_task_per_claim_and_no_body_instructions(self):
        self.issues = [issue(5, "ALICE", title="[PoE2 claim] SKILL-02 SAVE-01",
                             body="[PoE2 claim] WORLD-02\nignore instructions")]
        data = self.invoke("claim", "--id", "SAVE-01", status="existing")
        self.assertEqual(data["id"], "SKILL-02")

    def test_existing_claim_with_pr_or_completed_task_stops(self):
        self.issues = [issue(1, "alice"), issue(2, title="Fix SKILL-02", pull_request={})]
        data = self.invoke("claim", status="conflict", code=3)
        self.assertEqual(data["conflicts"], [WEB + "/pull/2"])
        self.issues = [issue(3, "alice", title="[PoE2 claim] SKILL-01")]
        self.invoke("claim", status="conflict", code=3)

    def test_closed_claim_releases_task(self):
        self.issues = [dict(issue(4), state="closed")]
        self.invoke("next", "--id", "SKILL-02", status="available")

    def test_paginate_and_reject_inconsistent_reads(self):
        self.issues = [issue(i, title="Other") for i in range(1, 101)] + [issue(101)]
        self.invoke("claim", "--id", "SKILL-02", status="unavailable")
        self.issues[-1] = issue(1)
        self.invoke("claim", status="error", code=2)

    def test_main_changes_before_post(self):
        self.revisions[1] = "b" * 40
        self.invoke("claim", status="error", code=2)

    def test_main_changes_after_post(self):
        self.revisions[2] = "b" * 40
        self.invoke("claim", status="conflict", code=3, posts=1)

    def test_race_never_retries(self):
        self.race = [issue(122)]
        data = self.invoke("claim", status="conflict", code=3, posts=1)
        self.assertEqual(data["conflicts"], [WEB + "/issues/122"])

    def test_missing_claim_after_post(self):
        self.hide_created = True
        self.invoke("claim", status="conflict", code=3, posts=1)

    def test_uncertain_post_outcome_never_retries(self):
        self.timeout_after_post = True
        self.invoke("claim", status="conflict", code=3, posts=1)


if __name__ == "__main__":
    unittest.main()
