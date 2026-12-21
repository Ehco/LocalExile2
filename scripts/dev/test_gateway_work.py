"""Offline tests. Run python -B scripts/dev/test_gateway_work.py from the repository root."""

import contextlib
import io
import json
import subprocess
import unittest
from unittest.mock import patch

import gateway_work


SHA = "a" * 40
REPO = "Ehco/LocalExile2"
DOCS = "Agents/docs/gateway-failures"
API = "repos/" + REPO


def row(case, method, checked=" "):
    url = f"https://github.com/{REPO}/blob/{SHA}/tests/GameServer.Gateway.Tests/Example.cs#L42"
    return f"- [{checked}] [{case}]({url}) `ExampleTests.{method}(n: {int(case[3:])})`\n"


def issue(number, owner="other", title="[Gateway claim] GW-0097 · GEM-1", body="Gateway cases: GW-0097 GW-0098"):
    return dict(number=number, state="open", user={"login": owner}, title=title, body=body,
                html_url=f"https://github.com/{REPO}/issues/{number}")


class GatewayWorkTests(unittest.TestCase):
    def setUp(self):
        self.files = {
            "GEM-1.md": row("GW-0096", "Done", "x") + row("GW-0097", "Gem") + row("GW-0098", "Gem"),
            "ITEM-1.md": row("GW-0482", "Mixed"),
            "STAT-2.md": row("GW-0485", "Mixed"),
        }
        self.issues = []
        self.posts = []
        self.remote_main = SHA
        self.race = []
        self.timeout_after_post = False

    def command(self, args, **kwargs):
        """Only emulate the expected reads and one type of issue creation."""
        if args[:3] == ["git", "remote", "get-url"]:
            result = f"https://github.com/{REPO}.git"
        elif args[:2] == ["git", "rev-parse"]:
            result = SHA
        elif args[:2] == ["git", "ls-tree"]:
            self.assertIn(SHA, args)
            result = "\n".join(f"{DOCS}/{name}" for name in self.files)
        elif args[:2] == ["git", "show"]:
            self.assertTrue(args[-1].startswith(f"{SHA}:{DOCS}/"))
            result = self.files[args[-1].split("/")[-1]]
        elif args == ["gh", "api", API + "/commits/main", "--jq", ".sha"]:
            result = self.remote_main
        elif args == ["gh", "api", "user", "--jq", ".login"]:
            result = "alice"
        elif args[:2] == ["gh", "api"] and args[2].startswith(API + "/issues?state=open&"):
            self.assertEqual(len(args), 3)
            page = int(args[2].split("&page=")[-1])
            result = json.dumps(self.issues[(page - 1) * 100:page * 100])
        elif args[:5] == ["gh", "api", API + "/issues", "--method", "POST"]:
            fields = dict(a.split("=", 1) for a in args if "=" in a)
            self.assertEqual(set(fields), {"title", "body"})
            created = issue(123, "alice", **fields)
            self.posts.append(created)
            self.issues.extend([created] + self.race)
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
            actual = gateway_work.main(list(args))
        self.assertEqual(len(self.posts), posts)
        self.assertEqual(actual, code, output.getvalue())
        data = json.loads(output.getvalue())
        self.assertEqual(data["status"], status, data)
        return data

    def test_preview_an_argument_selects_the_whole_method(self):
        data = self.invoke("next", "--id", "GW-0098", status="available")
        self.assertEqual(data["ids"], ["GW-0098", "GW-0097"])
        self.assertEqual(data["selector"], "GameServer.Gateway.Tests.ExampleTests.Gem")

    def test_mixed_method_has_one_scope_across_groups(self):
        data = self.invoke("next", "--group", "STAT-2", status="available")
        self.assertEqual(data["ids"], ["GW-0485", "GW-0482"])
        self.assertEqual(data["group_files"], [DOCS + "/ITEM-1.md", DOCS + "/STAT-2.md"])

    def test_claim_once_then_reuse(self):
        self.invoke("claim", "--id", "GW-0098", status="claimed", posts=1)
        self.assertEqual(self.posts[0]["title"], "[Gateway claim] GW-0098 · GEM-1")
        self.assertEqual(self.posts[0]["body"].splitlines()[0], "Gateway cases: GW-0098 GW-0097")
        self.assertIn("https://ehco.github.io/LocalExile2/#GW-0098", self.posts[0]["body"])
        data = self.invoke("claim", status="existing", posts=1)
        self.assertEqual(data["issue"], self.posts[0]["html_url"])

    def test_checked_case_and_unknown_id_cannot_fall_back_to_other_work(self):
        self.invoke("claim", "--id", "GW-0096", status="unavailable")
        self.invoke("claim", "--id", "GW-9999", status="error", code=2)

    def test_open_pr_on_either_row_blocks_mixed_method(self):
        self.issues = [dict(issue(3, "alice", "Fix GW-0482", ""), pull_request={"url": "pr"})]
        self.invoke("claim", "--id", "GW-0485", status="unavailable")

    def test_pr_handoff_only_includes_rows_of_the_anchor_method(self):
        self.issues = [dict(issue(8, title="Fix GW-0097",
                                  body="Gateway cases: GW-0097 GW-0098 GW-0482\n\nDetails"), pull_request={})]
        self.invoke("next", "--id", "GW-0098", status="unavailable")
        self.invoke("next", "--id", "GW-0485", status="available")

    def test_read_all_pages_before_posting(self):
        self.issues = [issue(i, title="Unrelated", body=None) for i in range(1, 101)]
        self.issues.append(issue(101))
        self.invoke("claim", "--id", "GW-0098", status="unavailable")

    def test_closed_claim_does_not_hold_work(self):
        self.issues = [dict(issue(4), state="closed")]
        self.invoke("next", "--id", "GW-0097", status="available")

    def test_existing_claim_takes_priority_and_ignores_unrelated_body_text(self):
        self.issues = [issue(5, "ALICE", body="Gateway cases: GW-0097 GW-0098 GW-0482\nGW-0485")]
        data = self.invoke("claim", "--group", "ITEM-1", status="existing")
        self.assertEqual(data["ids"], ["GW-0097", "GW-0098"])

    def test_existing_claim_with_competing_pr_reports_conflict(self):
        self.issues = [issue(6, "alice"), dict(issue(7, title="Fix GW-0098"), pull_request={})]
        data = self.invoke("claim", status="conflict", code=3)
        self.assertEqual(data["conflicts"], [f"https://github.com/{REPO}/pull/7"])

    def test_stale_main_blocks_claim(self):
        self.remote_main = "b" * 40
        self.invoke("claim", status="error", code=2)

    def test_duplicate_checklist_id_blocks_claim(self):
        self.files["STAT-2.md"] += row("GW-0097", "Other")
        self.invoke("claim", status="error", code=2)

    def test_race_reports_conflict_without_second_post(self):
        self.race = [issue(122)]
        self.invoke("claim", "--id", "GW-0097", status="conflict", code=3, posts=1)

    def test_uncertain_post_outcome_never_retries(self):
        self.timeout_after_post = True
        self.invoke("claim", status="conflict", code=3, posts=1)


if __name__ == "__main__":
    unittest.main()
