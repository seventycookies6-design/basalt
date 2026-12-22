"""
Tier 1 -- the Get help diagnostics bundle (#400, Roadmap 4.3).

These run the real DiagnosticsService and HelpLinks through
`core.model_probe`, so what is proved is what .NET builds, not a Python copy.
Nothing here launches the app.
"""

from __future__ import annotations

import re
from pathlib import Path

import pytest

from config import WEBSITE_DIR
from core.model_probe import probe

LICENSE_KEY = "FS-7QXK-M2RT-9WNB-4HPD"
EMAIL = "someone.private@example.org"
LOG_EMAIL = "other.person+tag@mail.example.com"
DEVICE_ID = "0123456789abcdef0123456789abcdef"
DEVICE_TOKEN = "f" * 16 + "a1b2c3d4e5f60718293a4b5c6d7e8f90"
JOURNAL = "Fought with my landlord about the deposit"
INTENTION = "Finish the secret cancer research chapter"
RUNNING_INTENTION = "Write the resignation letter"

ENVIRONMENT = {"version": "1.2.3", "windows": "Windows 10.0, build 26100 (64-bit)", "runtime": ".NET 8.0.11"}


def settings_with_secrets() -> dict:
    return {
        "LicenseKey": LICENSE_KEY,
        "LicenseEmail": EMAIL,
        "LicenseStatus": "active",
        "IsPro": True,
        "DefaultSprintMinutes": 40,
        "Sessions": [{
            "StartedUtc": "2026-10-01T09:00:00Z", "PlannedMinutes": 25, "Completed": True,
            "Intention": INTENTION, "Journal": JOURNAL,
        }],
        "ActiveSprint": {
            "StartedUtc": "2026-10-02T09:00:00Z", "PlannedMinutes": 25,
            "Intention": RUNNING_INTENTION,
        },
    }


def entry(message: str, level: str = "INFO ", at: str = "2026-10-01 10:00:00.000") -> str:
    """A line as Services/Log writes it."""
    return f"{at} [{level}] {message}"


def redact(*lines: str) -> str:
    return "\n".join(probe({"cmd": "redact-log", "lines": list(lines)})["lines"])


def build(settings=None, lines=None, secrets=None, environment=ENVIRONMENT) -> str:
    request = {"cmd": "diagnostics", "settings": settings or {}, "log_lines": lines or []}
    if secrets:
        request["secrets"] = secrets
    if environment:
        request["environment"] = environment
    return probe(request)["text"]


class TestWhatTheBundleContains:
    def test_it_names_the_app_windows_and_runtime(self):
        text = build()
        assert "Basalt version: 1.2.3" in text
        assert "Windows 10.0, build 26100" in text
        assert ".NET runtime: .NET 8.0.11" in text

    def test_it_reports_this_pcs_real_windows_build_and_runtime(self):
        answer = probe({"cmd": "diagnostics", "settings": {}, "log_lines": [], "version": "7.8.9"})
        text = answer["text"]
        assert "Basalt version: 7.8.9" in text
        assert f"build {answer['os_build']}" in text
        assert answer["runtime"] in text

    def test_it_lists_ordinary_settings_as_they_are(self):
        text = build(settings_with_secrets())
        assert "DefaultSprintMinutes: 40" in text
        assert "IsPro: True" in text
        assert "LicenseStatus: active" in text

    def test_it_keeps_only_the_last_200_log_lines(self):
        text = build(lines=[entry(f"break started: {i} minute(s)") for i in range(500)])
        assert "break started: 499 " in text and "break started: 300 " in text
        assert "break started: 299 " not in text

    def read_folder(self, folder) -> str:
        return probe({"cmd": "diagnostics", "settings": {}, "log_dir": str(folder),
                      "environment": ENVIRONMENT})["text"]

    def day(self, folder, date: str, first: int, count: int) -> None:
        (folder / f"flowshield-{date}.log").write_text(
            "".join(entry(f"break started: {i} minute(s)") + "\n" for i in range(first, first + count)),
            encoding="utf-8")

    def test_a_full_newest_day_leaves_older_days_out(self, tmp_path):
        self.day(tmp_path, "2026-10-01", 9000, 3)
        self.day(tmp_path, "2026-10-02", 0, 300)
        text = self.read_folder(tmp_path)
        assert "break started: 9000 " not in text
        assert "break started: 299 " in text and "break started: 100 " in text
        assert "break started: 99 " not in text

    def test_a_short_newest_day_is_filled_from_the_day_before_in_order(self, tmp_path):
        """Just after midnight today's file holds a few lines only."""
        self.day(tmp_path, "2026-10-01", 1000, 300)
        self.day(tmp_path, "2026-10-02", 1, 2)
        (tmp_path / "flowshield-notes.log").write_text(entry("break cut short"), encoding="utf-8")
        text = self.read_folder(tmp_path)
        assert "break started: 1102 " in text and "break started: 1101 " not in text
        assert text.index("break started: 1299 ") < text.index("break started: 1 ")
        assert "break cut short" not in text, "only the app's own dated files are read"

    def test_a_missing_log_folder_still_gives_a_bundle(self, tmp_path):
        text = probe({"cmd": "diagnostics", "settings": {}, "log_dir": str(tmp_path / "nope"),
                      "environment": ENVIRONMENT})["text"]
        assert "(no log yet)" in text and "Basalt version: 1.2.3" in text


class TestWhatTheBundleNeverContains:
    def test_the_license_key_never_appears(self):
        text = build(settings_with_secrets(), lines=[f"license activated for key {LICENSE_KEY}"])
        assert LICENSE_KEY not in text
        assert "7QXK" not in text

    def test_a_key_in_the_log_that_isnt_in_settings_is_still_removed(self):
        text = build(lines=["typed FS-ABCD-EFGH-JKMN-PQRS into the box"])
        assert "ABCD-EFGH" not in text

    def test_the_email_never_appears_in_settings_or_log_lines(self):
        text = build(settings_with_secrets(),
                     lines=[f"signed in as {EMAIL}", f"mail to {LOG_EMAIL} bounced"])
        assert EMAIL not in text and "someone.private" not in text
        assert LOG_EMAIL not in text and "other.person" not in text
        assert "[redacted]" in text

    def test_an_email_nobody_told_us_about_is_removed_from_the_log_too(self):
        assert "stranger@elsewhere.net" not in build(lines=["contact stranger@elsewhere.net now"])

    def test_the_device_id_and_a_device_token_never_appear(self):
        text = build(lines=[f"seat {DEVICE_ID}", f"release token {DEVICE_TOKEN}"],
                     secrets=[DEVICE_ID])
        assert DEVICE_ID not in text and DEVICE_TOKEN not in text

    def test_a_named_token_in_a_log_line_loses_its_value(self):
        text = build(lines=["request failed token=abc123def secret: hunter2 Authorization: Bearer xyz789"])
        for leaked in ("abc123def", "hunter2", "xyz789"):
            assert leaked not in text

    def test_a_path_in_a_log_message_never_appears(self):
        text = build(lines=[entry(r"migrated settings from C:\Users\Jane Doe\AppData\a.json to D:\me\b.json")])
        assert "Jane" not in text and "a.json" not in text and "b.json" not in text
        assert "migrated settings from [redacted]" in text

    @pytest.mark.parametrize("name,tail", [("Jane Doe", "Doe"), ("Sean O'Brien", "Brien")])
    def test_a_user_folder_in_a_shown_value_loses_the_whole_name(self, name, tail):
        """The last scrub, for a value that reaches the bundle another way."""
        text = build({"LastRunVersion": rf"C:\Users\{name}\AppData\x"})
        assert tail not in text
        assert r"LastRunVersion: C:\Users\[redacted]\AppData\x" in text

    def test_the_user_and_machine_names_are_removed_as_whole_words(self):
        text = build({"LastRunVersion": "ann on ANN-PC banner"}, secrets=["ann", "ANN-PC"])
        assert "LastRunVersion: [redacted] on [redacted] banner" in text

    def test_the_seat_token_and_device_id_are_removed_wherever_they_turn_up(self):
        settings = {"LicenseSeatToken": "seat.tok-en_42xyz", "LicenseDeviceId": DEVICE_ID,
                    "LastRunVersion": f"seat.tok-en_42xyz {DEVICE_ID}"}
        text = build(settings, lines=[entry("could not release device: seat.tok-en_42xyz refused")])
        assert "tok-en" not in text and DEVICE_ID not in text
        for name in ("LicenseSeatToken", "LicenseDeviceId"):
            assert re.search(rf"^{name}: \[redacted\]\r?$", text, re.M), name

    def test_blocklists_and_templates_never_appear(self):
        settings = {
            "Profiles": [{"Id": "p1", "Name": "Quietlist", "Sites": ["private-site.example"],
                          "Apps": [{"Name": "Hushapp", "ProcessName": "hushproc",
                                    "Folders": [r"D:\Games\Secretgame"]}]}],
            "ActiveProfileId": "p1",
            "Templates": [{"Id": "t1", "Name": "Therapy homework"}],
        }
        text = build(settings)
        for private in ("Quietlist", "private-site", "Hushapp", "hushproc", "Secretgame", "Therapy"):
            assert private not in text, private

    def test_journal_intentions_and_history_never_appear(self):
        text = build(settings_with_secrets())
        for private in (JOURNAL, INTENTION, RUNNING_INTENTION, "Sessions", "ActiveSprint"):
            assert private not in text
        assert "Journal entries, sprint intentions, blocklists and sprint history are not included" in text

    def test_every_text_setting_not_on_the_allow_list_is_redacted(self):
        """A text field added to AppSettings later must not leak by default."""
        answer = probe({"cmd": "diagnostics-seeded"})
        text, allowed = answer["text"], set(answer["allowed"])
        assert allowed, "no allow-list at all would mean nothing is checked"
        for name, marker in answer["markers"].items():
            if name in allowed:
                assert re.search(rf"^{name}: .*{marker}", text, re.M), f"{name} should be shown"
            else:
                assert marker not in text, f"{name} leaked into the bundle"
                assert re.search(rf"^{name}: \[redacted\]\r?$", text, re.M), f"{name} should say [redacted]"

    def test_the_allow_list_has_no_key_email_or_notes(self):
        allowed = probe({"cmd": "diagnostics-seeded"})["allowed"]
        for risky in ("LicenseKey", "LicenseEmail", "PendingReleaseNotes", "ActiveProfileId"):
            assert risky not in allowed


class TestTheLog:
    """The log names apps, sites, lists and paths; only listed text gets out."""

    @pytest.mark.parametrize("message,kept", [
        ("blocked app added: hushproc, hushhelper", "blocked app added: [redacted]"),
        ("blocked app removed: hushproc", "blocked app removed: [redacted]"),
        ("blocked website added: private-site.example", "blocked website added: [redacted]"),
        ('blocklist profile renamed: "Hush" to "Hush 2"', "blocklist profile renamed: [redacted]"),
        ("toast: Released HUSH-PC (hush). That seat is free for another device.", "toast: [redacted]"),
        ("soft notice: Hushapp allowed for 5 minutes", "soft notice: [redacted] allowed for 5 minutes"),
        ("hushproc blocked at shield Firm; closing in 5 s", "[redacted] blocked at shield Firm; closing in 5 s"),
        ('sprint started: 25m at shield Sealed, blocklist "Hush"',
         "sprint started: 25m at shield Sealed, blocklist [redacted]"),
        ("Basalt starting (args: --server=https://hush.example)", "Basalt starting (args: [redacted])"),
        ("something nobody listed about hushproc", "[message not included]"),
    ])
    def test_a_message_keeps_its_shape_and_loses_the_private_part(self, message, kept):
        assert redact(entry(message)) == entry(kept)

    def test_an_exception_keeps_its_type_and_frames_but_no_message_or_folder(self):
        out = redact(
            entry(r"saving settings failed :: System.IO.IOException: Cannot open C:\Users\hush\s.json", "ERROR"),
            "Hushjournal: the second line of an exception message",
            "   at my landlord's (hush)",
            r" ---> System.UnauthorizedAccessException: Access to 'D:\hush\x' is denied.",
            r"   at System.IO.File.Open(String path, FileMode mode)",
            r"   at FlowShield.Services.SettingsService.Save(AppSettings s) in C:\Users\Jane Doe\src\SettingsService.cs:line 42",
            "   --- End of inner exception stack trace ---",
        )
        assert "hush" not in out.lower() and "Jane" not in out and "landlord" not in out
        assert "saving settings failed :: System.IO.IOException" in out
        assert " ---> System.UnauthorizedAccessException" in out
        assert "at System.IO.File.Open(String path, FileMode mode)" in out
        assert "at FlowShield.Services.SettingsService.Save(AppSettings s) in SettingsService.cs:line 42" in out

    def test_a_line_that_is_not_part_of_the_log_format_is_dropped(self):
        assert redact("Hushjournal: no timestamp on this line") == ""


class TestSupportLinks:
    def test_the_support_page_is_the_one_the_site_ships(self):
        links = probe({"cmd": "help-links"})
        assert links["support_url"] == "https://seventycookies6-design.github.io/flowshield/support.html"

    def test_the_app_and_the_site_give_the_same_support_email(self):
        links = probe({"cmd": "help-links"})
        assert links["has_support_email"] is True
        address = links["support_email"]
        for name in ("legal.html", "support.html"):
            page = (Path(WEBSITE_DIR) / name).read_text(encoding="utf-8")
            assert f'href="mailto:{address}">{address}</a>' in page, f"{name} gives another address"
        config = (Path(WEBSITE_DIR) / "config.js").read_text(encoding="utf-8")
        assert f'supportEmail: "{address}"' in config
