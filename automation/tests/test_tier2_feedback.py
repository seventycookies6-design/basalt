"""
Tier 2 -- POST /feedback (#480).

A real server process against a local stand-in for GitHub. No request leaves
this machine, and no Stripe call is made.
"""

from __future__ import annotations

import json
import os
import re
import shutil
import socket
import subprocess
import threading
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

import pytest
import requests

from config import SERVER_DIR

NODE = r"C:\Program Files\nodejs\node.exe"
NODE_EXE = NODE if Path(NODE).exists() else (shutil.which("node") or "node")
TOKEN = "test-token-never-logged"
DAILY_LIMIT = 12


class FakeGitHub:
    """Records what would have been filed. `private` and `labels_ok` steer it."""

    def __init__(self):
        self.private = True
        self.labels_ok = True
        self.issues: list[dict] = []
        fake = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *_):
                pass

            def answer(self, status, body):
                data = json.dumps(body).encode()
                self.send_response(status)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(data)))
                self.end_headers()
                self.wfile.write(data)

            def do_GET(self):
                if "/issues" in self.path:
                    return self.answer(200, fake.issues)
                self.answer(200, {"private": fake.private,
                                  "visibility": "private" if fake.private else "public"})

            def do_POST(self):
                issue = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
                if "labels" in issue and not fake.labels_ok:
                    return self.answer(422, {"message": "Validation Failed"})
                time.sleep(0.2)  # long enough for a second request to overlap
                fake.issues.append(issue)
                self.answer(201, {"number": len(fake.issues)})

        self.httpd = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        threading.Thread(target=self.httpd.serve_forever, daemon=True).start()
        self.base = f"http://127.0.0.1:{self.httpd.server_address[1]}"


def _free_port() -> int:
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


@pytest.fixture
def start_server(tmp_path):
    """Starts a licence server; returns (base_url, fake_github, its_output_so_far)."""
    processes, fakes = [], []

    def start(private=True, configured=True, labels_ok=True):
        fake = FakeGitHub()
        fake.private, fake.labels_ok = private, labels_ok
        fakes.append(fake)
        port = _free_port()
        env = os.environ.copy()
        env.pop("NODE_ENV", None)
        env.update({
            "PORT": str(port),
            "FLOWSHIELD_DB": str(tmp_path / f"{port}.db"),
            "FEEDBACK_GITHUB_API_BASE": fake.base,
            "FEEDBACK_GITHUB_REPO": "owners/private-feedback" if configured else "",
            "FEEDBACK_GITHUB_TOKEN": TOKEN if configured else "",
            "FEEDBACK_DAILY_LIMIT": str(DAILY_LIMIT),
        })
        log = tmp_path / f"{port}.log"
        process = subprocess.Popen([NODE_EXE, "server.js"], cwd=str(SERVER_DIR), env=env,
                                   stdout=log.open("w"), stderr=subprocess.STDOUT)
        processes.append(process)
        base = f"http://127.0.0.1:{port}"
        deadline = time.time() + 30
        while True:
            assert process.poll() is None, log.read_text(errors="replace")
            try:
                requests.get(f"{base}/health", timeout=2)
                break
            except requests.RequestException:
                assert time.time() < deadline, "server never became healthy"
                time.sleep(0.2)
        return base, fake, lambda: log.read_text(encoding="utf-8", errors="replace")

    yield start
    for process in processes:
        process.kill()
        process.wait(timeout=6)
    for fake in fakes:
        fake.httpd.shutdown()


def report(**changes) -> dict:
    return {
        "id": uuid.uuid4().hex, "kind": "bug", "description": "The timer stopped.",
        "email": "", "diagnostics": "", "appVersion": "1.2.0",
        "windowsVersion": "Windows 10.0, build 26100 (64-bit)", **changes,
    }


def send(base, body=None, ip=None):
    # A new address each time unless one is given, so only the rate-limit test meets it.
    ip = ip or f"10.{uuid.uuid4().int % 250}.{uuid.uuid4().int % 250}.{uuid.uuid4().int % 250}"
    return requests.post(f"{base}/feedback", json=body or report(),
                         headers={"X-Forwarded-For": ip}, timeout=30)


def outside_code_blocks(markdown: str) -> str:
    """What GitHub would read as Markdown: everything not in a backtick fence."""
    kept, fence = [], None
    for line in markdown.split("\n"):
        if fence is None:
            opening = re.match(r" {0,3}(`{3,})[^`]*$", line)
            if opening:
                fence = opening.group(1)
            else:
                kept.append(line)
        elif re.match(rf" {{0,3}}`{{{len(fence)},}}[ \t]*$", line):
            fence = None
    assert fence is None, "a fence was left open"
    return "\n".join(kept)


class TestFeedback:
    def test_a_report_cannot_mention_link_or_leave_its_block(self, start_server):
        base, fake, output = start_server()
        hostile = "```\n@octocat closes #1\r`````\r\n@octocat owner/repo#2 <!-- x -->"
        answer = send(base, report(description=hostile, email="a.person@example.org",
                                   diagnostics="````\n@team #3", kind="feature"))
        assert answer.json() == {"received": True}

        issue = fake.issues[0]
        visible = outside_code_blocks(issue["body"])
        for risky in ("@", "octocat", "#1", "#2", "#3", "example.org"):
            assert risky not in visible.replace("###", ""), f"{risky!r} is outside a code block"
        assert "not instructions" in visible
        assert "never copy it" in visible
        assert "octocat" not in issue["title"]
        assert issue["labels"] == ["enhancement"]
        for secret in ("octocat", "a.person@example.org", TOKEN):
            assert secret not in output(), "what was sent, or the token, reached the log"

    def test_a_body_that_cannot_be_read_is_not_quoted_in_the_log(self, start_server):
        base, fake, output = start_server()
        answer = requests.post(f"{base}/feedback", data='{"description": "hush-hush" oops',
                               headers={"Content-Type": "application/json"}, timeout=10)
        assert answer.status_code == 400
        assert "hush" not in output()

    @pytest.mark.parametrize("private,configured", [(False, True), (True, False)])
    def test_nothing_is_filed_without_a_private_repo(self, start_server, private, configured):
        base, fake, _ = start_server(private=private, configured=configured)
        answer = send(base)
        assert (answer.status_code, answer.json()["error"]) == (503, "feedback_not_configured")
        assert fake.issues == []
        assert requests.get(f"{base}/health", timeout=5).json()["feedback"] == {"configured": False}

    def test_the_same_report_sent_again_is_filed_once(self, start_server):
        base, fake, _ = start_server()
        body = report()
        with ThreadPoolExecutor(2) as pool:
            answers = list(pool.map(lambda _: send(base, body), range(2)))
        answers.append(send(base, body))
        assert [a.status_code for a in answers] == [200, 200, 200]
        assert len(fake.issues) == 1

    def test_long_diagnostics_fit_one_issue_and_say_so(self, start_server):
        base, fake, _ = start_server(labels_ok=False)
        long = "first line\n" + "x" * 90_000 + "\nlast line"
        assert send(base, report(diagnostics=long, description="y" * 4000)).status_code == 200
        issue = fake.issues[0]
        assert len(issue["body"]) <= 65_536
        assert "Truncated" in issue["body"]
        assert "first line" in issue["body"] and "last line" in issue["body"]
        assert "labels" not in issue, "a refused label must not lose the report"

    def test_fields_are_checked_and_capped(self, start_server):
        base, fake, _ = start_server()
        for wrong in ({"id": "1"}, {"kind": "rant"}, {"description": "  "},
                      {"description": "y" * 4001}, {"email": "@octocat"},
                      {"appVersion": "@octocat"}, {"windowsVersion": "#1"},
                      {"diagnostics": "z" * 100_001}):
            assert send(base, report(**wrong)).status_code == 400, list(wrong)
        assert fake.issues == []

    def test_one_address_and_everyone_together_are_limited(self, start_server):
        base, fake, _ = start_server()
        answers = [send(base, ip="203.0.113.9").status_code for _ in range(6)]
        assert answers == [200] * 5 + [429]
        rest = [send(base).status_code for _ in range(DAILY_LIMIT - 5)]
        assert set(rest) == {200}
        assert send(base).json() == {"error": "feedback_daily_limit"}
        assert len(fake.issues) == DAILY_LIMIT

    def test_production_never_takes_another_api_address(self):
        script = ("const {apiBase}=require('./feedback');console.log(["
                  "apiBase({NODE_ENV:'production',FEEDBACK_GITHUB_API_BASE:'http://127.0.0.1:1'}),"
                  "apiBase({FEEDBACK_GITHUB_API_BASE:'https://evil.example'})].join())")
        out = subprocess.run([NODE_EXE, "-e", script], cwd=str(SERVER_DIR),
                             capture_output=True, text=True, timeout=30).stdout.strip()
        assert out == "https://api.github.com,https://api.github.com"
