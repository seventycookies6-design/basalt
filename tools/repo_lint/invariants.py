"""Fast repository invariants replacing brittle source-scraping tests."""
from __future__ import annotations

import re
from pathlib import Path

REQUIRED_CRITICAL_PROCESSES = (
    "smss",
    "csrss",
    "wininit",
    "winlogon",
    "services",
    "lsass",
    "svchost",
    "dwm",
    "explorer",
    "applicationframehost",
    "flowshield",
)

LIVE_STRIPE_KEY_RE = re.compile(r"\bsk_live_[A-Za-z0-9]{10,}")
STALE_PRICE_RE = re.compile(r"\$19\.99\b")
STALE_GH_PAGES_RE = re.compile(r"github\.io/flowshield", re.IGNORECASE)
HOSTS_FILE_RE = re.compile(r"drivers[\\/]+etc[\\/]+hosts", re.IGNORECASE)
REQUIRE_ADMIN_RE = re.compile(r"requireAdministrator", re.IGNORECASE)
ICON_GEOMETRY_RE = re.compile(r"\b(?:StreamGeometry|PathGeometry)\b")
TARGET_FRAMEWORK_RE = re.compile(r"<TargetFramework>([^<]+)</TargetFramework>")

DOTNET_PROJECTS = (
    "DesktopApp/FlowShield.csproj",
    "automation/csharp/ModelProbe/ModelProbe.csproj",
    "automation/probe/LayoutProbe/LayoutProbe.csproj",
    "automation/probe/ThemeProbe/ThemeProbe.csproj",
)

EXPECTED_SUPPORT_EMAIL = "basaltbrand@gmail.com"
EXPECTED_WEBSITE_HOST = "basaltfocus.com"


def _read_text(path: Path) -> str | None:
    try:
        return path.read_text(encoding="utf-8", errors="ignore")
    except OSError:
        return None


def _check_timid_blocker(root: Path) -> list[str]:
    problems: list[str] = []
    blocker_path = root / "DesktopApp" / "Services" / "AppBlockerService.cs"
    blocker_text = _read_text(blocker_path)
    if blocker_text is None:
        return ["DesktopApp/Services/AppBlockerService.cs: missing"]

    match = re.search(
        r"CriticalProcesses\s*=\s*new\([^)]*\)\s*\{([^}]*)\}",
        blocker_text,
        re.DOTALL,
    )
    if not match:
        problems.append("DesktopApp/Services/AppBlockerService.cs: CriticalProcesses set missing")
    else:
        entries = {m.group(1).lower() for m in re.finditer(r'"([^"]+)"', match.group(1))}
        missing = sorted(set(REQUIRED_CRITICAL_PROCESSES) - entries)
        if missing:
            problems.append(
                "DesktopApp/Services/AppBlockerService.cs: CriticalProcesses missing "
                + ", ".join(missing)
            )

    desktop_dir = root / "DesktopApp"
    if desktop_dir.is_dir():
        for path in sorted(desktop_dir.rglob("*")):
            if not path.is_file():
                continue
            if any(part in {"bin", "obj"} for part in path.parts):
                continue
            if path.suffix.lower() not in {".cs", ".manifest", ".csproj", ".xaml"}:
                continue
            text = _read_text(path)
            if text is None:
                continue
            rel = path.relative_to(root).as_posix()
            if REQUIRE_ADMIN_RE.search(text):
                problems.append(f"{rel}: must not request requireAdministrator")
            if HOSTS_FILE_RE.search(text):
                problems.append(f"{rel}: must not touch the hosts file")
    return problems


def _check_secrets_and_claims(root: Path, tracked: list[str]) -> list[str]:
    problems: list[str] = []
    for rel in tracked:
        norm = rel.replace("\\", "/")
        path = root / Path(rel)
        if path.suffix.lower() not in {
            ".cs", ".xaml", ".js", ".ts", ".py", ".html", ".css",
            ".json", ".md", ".yml", ".yaml", ".ps1", ".sh", ".kt", ".swift", ".xml", ".csproj",
        }:
            continue
        text = _read_text(path)
        if text is None:
            continue
        if LIVE_STRIPE_KEY_RE.search(text):
            problems.append(f"{norm}: contains a live Stripe secret key")
        if norm.startswith(("Website/", "DesktopApp/")):
            if STALE_PRICE_RE.search(text):
                problems.append(f"{norm}: contains stale $19.99 price")
            if norm != "DesktopApp/Models/AppAddresses.cs" and STALE_GH_PAGES_RE.search(text):
                problems.append(f"{norm}: contains stale github.io/flowshield URL")

    for rel, needle in (
        ("DesktopApp/Models/HelpLinks.cs", EXPECTED_SUPPORT_EMAIL),
        ("DesktopApp/Models/AppAddresses.cs", f"https://{EXPECTED_WEBSITE_HOST}"),
        ("Website/config.js", EXPECTED_SUPPORT_EMAIL),
        ("Server/email.js", f"https://{EXPECTED_WEBSITE_HOST}"),
    ):
        text = _read_text(root / rel)
        if text is None:
            problems.append(f"{rel}: missing")
        elif needle not in text:
            problems.append(f"{rel}: expected {needle!r}")

    return problems


def _check_icons_and_notices(root: Path) -> list[str]:
    problems: list[str] = []
    icons_path = root / "DesktopApp" / "Styles" / "Icons.xaml"
    icons_text = _read_text(icons_path)
    if icons_text is not None and ICON_GEOMETRY_RE.search(icons_text):
        problems.append("DesktopApp/Styles/Icons.xaml: must not bundle StreamGeometry/PathGeometry icons")

    if (root / "DesktopApp" / "Assets" / "Icons").exists():
        problems.append("DesktopApp/Assets/Icons: bundled icon directory must not exist")

    csproj_path = root / "DesktopApp" / "FlowShield.csproj"
    csproj_text = _read_text(csproj_path)
    if csproj_text is None:
        problems.append("DesktopApp/FlowShield.csproj: missing")
    elif "THIRD-PARTY-NOTICES.txt" not in csproj_text:
        problems.append("DesktopApp/FlowShield.csproj: must ship THIRD-PARTY-NOTICES.txt")
    elif not (root / "DesktopApp" / "THIRD-PARTY-NOTICES.txt").is_file():
        problems.append("DesktopApp/THIRD-PARTY-NOTICES.txt: missing")

    return problems


def _check_dotnet_targets(root: Path) -> list[str]:
    targets: dict[str, str] = {}
    problems: list[str] = []
    for rel in DOTNET_PROJECTS:
        text = _read_text(root / rel)
        if text is None:
            problems.append(f"{rel}: missing")
            continue
        match = TARGET_FRAMEWORK_RE.search(text)
        if not match:
            problems.append(f"{rel}: missing <TargetFramework>")
            continue
        targets[rel] = match.group(1).strip()

    unique = sorted(set(targets.values()))
    if len(unique) > 1:
        detail = ", ".join(f"{k}={v}" for k, v in sorted(targets.items()))
        problems.append(f"mismatched .NET TargetFramework values: {detail}")
    return problems


def run_invariant_checks(root: Path, tracked: list[str]) -> list[str]:
    """Run fast, non-brittle product and build invariants."""
    return [
        *_check_timid_blocker(root),
        *_check_secrets_and_claims(root, tracked),
        *_check_icons_and_notices(root),
        *_check_dotnet_targets(root),
    ]
