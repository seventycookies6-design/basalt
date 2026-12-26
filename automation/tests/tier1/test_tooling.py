"""Tier 1: tooling."""

from __future__ import annotations
import json
import subprocess
from pathlib import Path
import pytest
from config import SERVER_DIR

# ==================== configured ports reach the server (fix/test-ports)

class TestConfiguredPortsReachTheServer:
    """
    Two agents on the same machine each set FLOWSHIELD_SERVER_PORT /
    FLOWSHIELD_WEBSITE_PORT and expect the license server they spawn to
    actually listen there. Before this fix, `license_server()` spawned
    `node server.js` with no PORT in its environment, so `Server/server.js`
    (`process.env.PORT || 3000`) always bound port 3000 regardless of what
    config.py had resolved — and conftest.py's `server` fixture probed the
    literal port 3000 as well, so it never noticed.
    """

    SERVICES = SERVER_DIR.parent / "automation" / "core" / "services.py"
    CONFTEST = SERVER_DIR.parent / "automation" / "tests" / "conftest.py"

    def test_license_server_env_sets_the_configured_port(self):
        source = self.SERVICES.read_text(encoding="utf-8")
        assert 'env["PORT"] = os.environ.get("PORT", str(SERVER_PORT))' in source, (
            "the node process must be told SERVER_PORT, or it falls back to "
            "server.js's own default of 3000"
        )
        assert 'env=_server_env()' in source, (
            "license_server() must pass the port-aware environment to the "
            "node child process, not the bare _npm_env()"
        )

    def test_license_server_env_sets_website_url_too(self):
        source = self.SERVICES.read_text(encoding="utf-8")
        assert 'env["WEBSITE_URL"] = WEBSITE_URL' in source, (
            "server.js builds checkout success/cancel URLs from WEBSITE_URL; "
            "without it, checkout tests point at the wrong site port"
        )

    def test_conftest_reads_the_port_from_config_not_a_literal(self):
        source = self.CONFTEST.read_text(encoding="utf-8")
        assert "port_is_open(3000)" not in source, (
            "a hardcoded 3000 here defeats FLOWSHIELD_SERVER_PORT: the "
            "server fixture would skip (or wrongly pass) based on the "
            "default port instead of the one actually configured"
        )
        assert "port_is_open(SERVER_PORT)" in source
        assert "SERVER_PORT" in source.split("from config import")[1].split(")")[0], (
            "SERVER_PORT must be imported from config, the single source of "
            "truth for FLOWSHIELD_SERVER_PORT"
        )

class TestReportHistory:
    def test_report_is_generated_under_history_not_at_root(self, tmp_path, monkeypatch):
        import make_report

        monkeypatch.setattr(make_report, "PROJECT_ROOT", tmp_path)
        monkeypatch.setattr(make_report, "newest", lambda pattern: None)
        monkeypatch.setattr(make_report, "stripe_configured", lambda: False)
        monkeypatch.setattr(make_report, "stripe_section", lambda: "Test mode; not configured.")
        monkeypatch.setattr(make_report, "gallery", lambda: "No screenshots.")

        assert make_report.main() == 0
        report = tmp_path / "docs/history/FINAL_REPORT.md"
        assert "# Basalt" in report.read_text(encoding="utf-8")
        assert not (tmp_path / report.name).exists()

class TestOneDotnetTarget:
    """
    #415 moved the app from .NET 8 (out of support 10 Nov 2026) to .NET 10.
    Build output lands in bin/Release/<TargetFramework>, and conftest skips
    every app test when config.APP_EXE is missing, so a project, the test
    paths and CI's SDK that disagree on the version would skip the app tests
    instead of failing them.
    """

    ROOT = Path(SERVER_DIR).parent

    def _projects(self):
        return sorted(
            path for folder in ("DesktopApp", "automation")
            for path in (self.ROOT / folder).rglob("*.csproj")
            if not {"bin", "obj"} & set(path.parts)
        )

    def test_every_project_targets_the_framework_the_tests_look_in(self):
        import re
        from config import APP_EXE, DESKTOP_TFM

        assert DESKTOP_TFM == "net10.0-windows"
        assert APP_EXE.parent.name == DESKTOP_TFM
        projects = self._projects()
        assert (self.ROOT / "DesktopApp" / "FlowShield.csproj") in projects
        for project in projects:
            targets = re.findall(r"<TargetFrameworks?>([^<]+)</TargetFrameworks?>",
                                 project.read_text(encoding="utf-8"))
            assert targets == [DESKTOP_TFM], (
                f"{project.relative_to(self.ROOT)} targets {targets}, but the "
                f"tests look for build output under {DESKTOP_TFM}"
            )

    def test_ci_installs_the_sdk_for_that_framework(self):
        import re
        from config import DESKTOP_TFM

        workflow = (self.ROOT / ".github" / "workflows" / "ci.yml").read_text(encoding="utf-8")
        versions = re.findall(r"dotnet-version:\s*([\w.]+)", workflow)
        major = re.match(r"net(\d+)\.", DESKTOP_TFM).group(1)
        assert versions == [f"{major}.0.x"], (
            f"CI installs .NET {versions}, but the projects target {DESKTOP_TFM}"
        )
