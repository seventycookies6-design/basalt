"""Tests for the Tier 1 repository policy checker."""
from __future__ import annotations

import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from tools.repo_lint.check import (  # noqa: E402
    check_mojibake_text,
    find_forbidden_paths,
    pr_body_problem,
    run_repo_checks,
)
from tools.repo_lint.invariants import run_invariant_checks  # noqa: E402


def test_mojibake_flags_only_repairable_cp1252_damage_with_line_number():
    text = "first line\ncaf\u00e9 and na\u00efve\nthis is damaged \u00e2\u20ac\u201d text\n"
    problems = check_mojibake_text("sample.txt", text)
    assert len(problems) == 1
    assert "sample.txt:3" in problems[0]
    assert "\u00e2\u20ac\u201d" in problems[0]


def test_genuine_accents_and_unrepairable_suspicious_text_are_clean():
    assert check_mojibake_text("sample.txt", "caf\u00e9 na\u00efve \u00e9l\u00e8ve") == []
    assert check_mojibake_text("sample.txt", "x \u00e2\u0081 y") == []


def test_mojibake_scan_skips_frozen_paths():
    assert check_mojibake_text("design/mockups/sample.txt", "\u00e2\u20ac\u201d") == []
    assert check_mojibake_text("docs/history/sample.txt", "\u00e2\u20ac\u201d") == []


def test_forbidden_paths_and_explicit_allowlist():
    tracked = [
        "nested/.stripe_keys.json", "state.db", "vendor/node_modules/a.js",
        "bin/app.exe", "obj/a.o", "dist/site.js", "logs/run.log",
        "reports/out.txt", "screenshots/cap.png", "src/ok.py",
    ]
    forbidden, allowed = find_forbidden_paths(tracked)
    assert set(forbidden) == set(tracked[:-1])
    assert allowed == []
    vm_reports = ["reports/vm/README.md", "reports/vm/2027-01-01-a-future-run.md"]
    forbidden, allowed = find_forbidden_paths(vm_reports)
    assert forbidden == []
    assert allowed == vm_reports


def test_a_quoted_mojibake_example_is_allowed_only_on_its_own_line():
    damaged = "\u00e2\u20ac\u201d"
    example = f'  // renders as mojibake, an em dash becomes "{damaged}" in the first line\n'
    assert check_mojibake_text("Server/email.js", example) == []
    # The same quote in another file, or real damage elsewhere in the file, still fails.
    assert len(check_mojibake_text("Server/other.js", example)) == 1
    problems = check_mojibake_text("Server/email.js", example + f"const dash = '{damaged}';\n")
    assert len(problems) == 1 and "Server/email.js:2" in problems[0]


def test_pr_body_requires_numbered_issue_and_exempts_steward():
    assert pr_body_problem("Closes #383", "feature/checker") is None
    assert pr_body_problem("Part of #12", "feature/checker") is None
    assert pr_body_problem("closes #9", "feature/checker") is None
    assert pr_body_problem("Closes #", "feature/checker") is not None
    assert pr_body_problem("plain body", "feature/checker") is not None
    assert pr_body_problem("plain body", "docs-steward/run-123") is None


def test_real_repository_has_no_lint_problems():
    assert run_repo_checks(ROOT) == []


def test_invariants_catch_critical_regressions(tmp_path: Path):
    def write(rel: str, text: str) -> None:
        p = tmp_path / rel
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text(text, encoding="utf-8")

    write(
        "DesktopApp/Services/AppBlockerService.cs",
        'public static readonly HashSet<string> CriticalProcesses = new(StringComparer.OrdinalIgnoreCase) { "explorer" };',
    )
    write(
        "DesktopApp/Models/AppPicker.cs",
        'public static readonly IReadOnlySet<string> DeveloperTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "code", "python" };\n'
        'public static readonly IReadOnlySet<string> Terminals = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "powershell" };',
    )
    write("DesktopApp/app.manifest", "<requestedExecutionLevel level='requireAdministrator' />")
    write("DesktopApp/Models/HelpLinks.cs", 'public const string SupportEmail = "wrong@example.com";')
    write("DesktopApp/Models/AppAddresses.cs", 'public const string Website = "https://github.io/flowshield";')
    write("DesktopApp/Models/Pricing.cs", 'public const string Price = "$14.99";')
    write("AppleApps/Basalt/Pricing.swift", 'static let price = "$14.99"')
    write("tools/setup_stripe_store.js", "const UNIT_AMOUNT = 1999;")
    write("DesktopApp/Services/SettingsService.cs", "File.WriteAllText(SettingsPath, json);")
    write(
        "DesktopApp/Services/DataPrivacyService.cs",
        "public static void Export(string path, AppSettings settings)\n    {\n        var x = settings.LicenseSeatToken;\n    }\n",
    )
    write("DesktopApp/Styles/Icons.xaml", "<StreamGeometry />")
    write("DesktopApp/FlowShield.csproj", "<Project><PropertyGroup><TargetFramework>net10.0-windows</TargetFramework></PropertyGroup></Project>")
    write("automation/csharp/ModelProbe/ModelProbe.csproj", "<Project><PropertyGroup><TargetFramework>net8.0-windows</TargetFramework></PropertyGroup></Project>")
    write("automation/probe/LayoutProbe/LayoutProbe.csproj", "<Project><PropertyGroup><TargetFramework>net10.0-windows</TargetFramework></PropertyGroup></Project>")
    write("automation/probe/ThemeProbe/ThemeProbe.csproj", "<Project><PropertyGroup><TargetFramework>net10.0-windows</TargetFramework></PropertyGroup></Project>")
    write("Website/config.js", 'supportEmail: "basaltbrand@gmail.com"')
    write("Website/index.html", "<p>$19.99 https://seventycookies6-design.github.io/flowshield</p>")
    write("Server/email.js", 'const SITE = "https://basaltfocus.com";')
    write("Server/leak.js", 'const k = "' + "sk_" + "live_" + '1234567890abcdef";')

    tracked = [p.relative_to(tmp_path).as_posix() for p in tmp_path.rglob("*") if p.is_file()]
    problems = "\n".join(run_invariant_checks(tmp_path, tracked))
    assert "CriticalProcesses missing" in problems
    assert "missing DeveloperTools: code, python" in problems
    assert "missing Terminals: powershell" in problems
    assert "requireAdministrator" in problems
    assert "live Stripe secret key" in problems
    assert "stale $19.99 price" in problems
    assert "mismatched product prices across surfaces" in problems
    assert "must replace settings atomically via File.Replace" in problems
    assert "must not write SettingsPath in place" in problems
    assert "Export must not serialize LicenseSeatToken" in problems
    assert "stale github.io/flowshield URL" in problems
    assert "StreamGeometry/PathGeometry" in problems
    assert "THIRD-PARTY-NOTICES.txt" in problems
    assert "mismatched .NET TargetFramework" in problems
    assert "wrong@example.com" not in problems and "basaltbrand@gmail.com" in problems
