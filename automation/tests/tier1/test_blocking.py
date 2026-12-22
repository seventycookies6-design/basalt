# Split by tools/split_tests.py; edit this area directly after merge.
"""Tier 1: blocking."""

from __future__ import annotations
import json
import re
from pathlib import Path
import pytest
from config import SERVER_DIR
from ._helpers import JUNK_NAME_WORDS, JUNK_PROCESS_WORDS, SoftOverlayPolicy, normalize_process_name, parse_time, picker_filter, picker_is_not_an_app, picker_merge, within_sleep_window



class TestSleepWindow:
    def test_same_day_window_includes_its_middle(self):
        assert within_sleep_window(13 * 60, 9 * 60, 17 * 60) is True

    def test_same_day_window_excludes_outside(self):
        assert within_sleep_window(8 * 60, 9 * 60, 17 * 60) is False
        assert within_sleep_window(18 * 60, 9 * 60, 17 * 60) is False

    def test_window_crossing_midnight_includes_late_evening(self):
        assert within_sleep_window(23 * 60, 22 * 60, 6 * 60) is True

    def test_window_crossing_midnight_includes_early_morning(self):
        assert within_sleep_window(2 * 60, 22 * 60, 6 * 60) is True

    def test_window_crossing_midnight_excludes_daytime(self):
        assert within_sleep_window(12 * 60, 22 * 60, 6 * 60) is False

    def test_boundaries_are_half_open(self):
        # Start is inclusive, end exclusive — so a window can't double-count.
        assert within_sleep_window(22 * 60, 22 * 60, 6 * 60) is True
        assert within_sleep_window(6 * 60, 22 * 60, 6 * 60) is False


class TestTimeParsing:
    @pytest.mark.parametrize("text,expected", [
        ("22:00", (22, 0)),
        ("06:45", (6, 45)),
        ("9:05", (9, 5)),
        ("2200", (22, 0)),
        ("10pm", (22, 0)),
        ("12am", (0, 0)),
    ])
    def test_accepted_formats(self, text, expected):
        assert parse_time(text) == expected

    @pytest.mark.parametrize("text", ["", "   ", "banana", "25:00", "12:99", "::"])
    def test_rejected_formats(self, text):
        assert parse_time(text) is None


class TestProcessNameNormalisation:
    @pytest.mark.parametrize("raw,expected", [
        ("slack", "slack"),
        ("Slack.exe", "Slack"),
        (r"C:\Users\me\AppData\Local\slack\slack.exe", "slack"),
        ('  "steam.EXE"  ', "steam"),
        ("C:/Program Files/App/thing.exe", "thing"),
    ])
    def test_normalisation(self, raw, expected):
        assert normalize_process_name(raw) == expected

    def test_protected_processes_list_covers_the_shell_and_the_app_itself(self):
        source = (Path(SERVER_DIR).parent / "DesktopApp" / "Services"
                  / "AppBlockerService.cs").read_text(encoding="utf-8")

        # Take the initialiser body only — splitting on the identifier alone
        # lands inside the doc comment above it.
        marker = "HashSet<string> CriticalProcesses"
        start = source.index(marker)
        block = source[source.index("{", start):source.index("};", start)].lower()

        for critical in ("explorer", "csrss", "winlogon", "lsass",
                         "flowshield", "powershell", "services", "lsass"):
            assert f'"{critical}"' in block, f"{critical} must never be terminable"


class TestAppSuggestions:
    """The picker's built-in suggestions (F8)."""

    DESKTOP = Path(SERVER_DIR).parent / "DesktopApp"

    @classmethod
    def data(cls) -> dict:
        import json

        return json.loads((cls.DESKTOP / "Data" / "app_suggestions.json").read_text(encoding="utf-8"))

    @classmethod
    def critical(cls) -> set[str]:
        import re

        source = (cls.DESKTOP / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")
        block = source.split("CriticalProcesses = new(")[1].split("};")[0]
        return {name.lower() for name in re.findall(r'"([^"]+)"', block)}

    def apps(self):
        return [(g, a) for g in self.data()["groups"] for a in g["apps"]]

    def test_the_groups_the_checklist_asks_for(self):
        names = [g["name"] for g in self.data()["groups"]]
        assert names[:2] == ["Chat", "Games & launchers"]
        assert "Browsers" in names

    def test_every_app_has_a_name_and_processes(self):
        for _, app in self.apps():
            assert app["name"].strip(), app
            assert app["processes"], f"{app['name']} has no processes"
            assert isinstance(app["verified"], bool), app["name"]
            for process in app["processes"]:
                assert process == process.strip() and process, app["name"]
                assert not process.lower().endswith(".exe"), f"{process}: no .exe suffix"
                assert "\\" not in process and "/" not in process

    def test_nothing_protected_is_ever_suggested(self):
        critical = self.critical()
        assert "explorer" in critical and "flowshield" in critical   # the parse worked
        for _, app in self.apps():
            for process in app["processes"]:
                assert process.lower() not in critical, f"{app['name']} suggests protected {process}"

    def test_no_process_belongs_to_two_apps(self):
        seen = {}
        for _, app in self.apps():
            for process in app["processes"]:
                assert process.lower() not in seen, f"{process} is in {seen.get(process.lower())} and {app['name']}"
                seen[process.lower()] = app["name"]

    def test_app_names_are_unique(self):
        names = [a["name"].lower() for _, a in self.apps()]
        assert len(names) == len(set(names))

    def test_steam_covers_its_helper(self):
        steam = next(a for _, a in self.apps() if a["name"] == "Steam")
        assert {p.lower() for p in steam["processes"]} == {"steam", "steamwebhelper"}

    def test_xbox_uses_the_names_seen_on_a_clean_install(self):
        # Checked on Miles's VM in #53: the Xbox app runs as XboxPcApp with an XboxPcTray helper.
        # XboxPcAppAdminServer is left out: it runs elevated, and the timid blocker can't close it.
        # #348, on Windows 11 (DESKTOP-QI8SG30): the Start menu's XBOX entry is
        # XboxPcAppCE in the package manifest, so the Store scan finds the app by
        # that name; listing it here folds that row into this suggestion.
        xbox = next(a for _, a in self.apps() if a["name"] == "Xbox app")
        assert xbox["processes"] == ["XboxPcApp", "XboxPcAppCE", "XboxPcTray"] and xbox["verified"] is True

    def test_browsers_warn_that_the_whole_browser_closes(self):
        browsers = next(g for g in self.data()["groups"] if g["name"] == "Browsers")
        assert "whole browser" in browsers["note"].lower()
        assert {"chrome", "msedge", "firefox"} <= {p for a in browsers["apps"] for p in a["processes"]}

    def test_the_file_is_built_into_the_app(self):
        project = (self.DESKTOP / "FlowShield.csproj").read_text(encoding="utf-8")
        assert 'EmbeddedResource Include="Data\\app_suggestions.json"' in project
        picker = (self.DESKTOP / "Models" / "AppPicker.cs").read_text(encoding="utf-8")
        assert '"FlowShield.app_suggestions.json"' in picker


class TestPickerSearch:
    ENTRIES = [
        {"name": "Discord", "processes": ["Discord"], "source": "Suggested"},
        {"name": "Steam", "processes": ["steam", "steamwebhelper"], "source": "Suggested"},
        {"name": "Microsoft Edge", "processes": ["msedge"], "source": "Suggested"},
        {"name": "Obsidian", "processes": ["Obsidian"], "source": "Installed"},
        {"name": "Adobe Reader", "processes": ["AcroRd32"], "source": "Running"},
    ]

    @pytest.mark.parametrize("query,expected", [
        ("", ["Discord", "Steam", "Microsoft Edge", "Obsidian", "Adobe Reader"]),
        ("steam", ["Steam"]),
        ("webhelper", ["Steam"]),                  # finds an app by any of its processes
        ("msedge.exe", ["Microsoft Edge"]),
        ("o", ["Obsidian", "Discord", "Microsoft Edge", "Adobe Reader"]),
        ("zzz", []),
    ])
    def test_matches_and_order(self, query, expected):
        assert picker_filter(self.ENTRIES, query) == expected

    def test_the_mirror_matches_the_app(self):
        source = (Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "AppPicker.cs").read_text(encoding="utf-8")
        filt = source.split("public static List<PickerEntry> Filter(")[1]
        assert "e.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1" in filt
        assert ".ThenBy(e => e.Source)" in filt
        assert "e.Processes.Any(p => p.Contains(q, StringComparison.OrdinalIgnoreCase))" in filt


# ====================================================== per-app on/off switch

class TestPerAppSwitch:
    """Roadmap 2.4: each blocked-app row has an on/off switch wired to ToggleApp."""

    XAML = Path(SERVER_DIR).parent / "DesktopApp" / "Views" / "BlockedAppsView.xaml"
    VM = Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels" / "BlockedAppsViewModel.cs"

    def test_the_switch_automation_id_is_in_the_xaml(self):
        xaml = self.XAML.read_text(encoding="utf-8")
        assert "AppEnabledSwitch" in xaml, \
            "each blocked-app row must expose an AppEnabledSwitch AutomationId"

    def test_toggle_app_exists_in_the_viewmodel(self):
        vm = self.VM.read_text(encoding="utf-8")
        assert "ToggleApp" in vm, "BlockedAppsViewModel must expose ToggleApp"
        assert "ToggleAppCommand" in vm, "ToggleApp must be reachable as a command"


# ===================== what is already open, before a sprint (F7 / 1.8)

class TestPreSprintRunningApps:
    """
    Roadmap 1.8: before a sprint starts, if blocked apps are running, list them
    and offer Close them now or Start anyway.

    The point is the chance to save, so the wording has to be honest about what
    each shield will actually do — promising a close at Soft, which closes
    nothing, would be worse than saying nothing.
    """

    DESKTOP = Path(SERVER_DIR).parent / "DesktopApp"
    VM = DESKTOP / "ViewModels" / "TodayViewModel.cs"
    SERVICE = DESKTOP / "Services" / "AppBlockerService.cs"
    XAML = DESKTOP / "Views" / "TodayView.xaml"

    def test_the_list_names_each_app_once(self):
        """
        Steam runs seven processes. "Steam, Steam, Steam, Steam" is not a list,
        and it is the same reason #138 counts apps rather than processes.
        """
        source = self.SERVICE.read_text(encoding="utf-8")
        body = source.split("public IReadOnlyList<string> RunningBlockedApps", 1)[1]
        body = body.split("\n    }", 1)[0]
        # The name is the entry's, or for a whole game library the game's (overhaul item 25).
        assert "seen.Add(display)" in body
        assert "display = app.DisplayName;" in body

    def test_looking_is_not_enforcing(self):
        """It runs before the sprint does; it must not close anything."""
        source = self.SERVICE.read_text(encoding="utf-8")
        body = source.split("public IReadOnlyList<string> RunningBlockedApps", 1)[1]
        body = body.split("\n    }", 1)[0]
        for forbidden in ("Kill(", "CloseMainWindow(", "BeginEnforcing"):
            assert forbidden not in body, f"the pre-sprint look must not {forbidden}"

    def test_soft_does_not_promise_a_close_it_will_not_do(self):
        source = self.VM.read_text(encoding="utf-8")
        explanation = source.split("RunningAppsExplanation =>", 1)[1].split(";", 1)[0]
        assert "ShieldLevel.Soft" in explanation
        assert "they stay open" in explanation
        assert "asked to close" in explanation, "Firm and above say what happens"

    def test_the_panel_offers_both_answers(self):
        xaml = self.XAML.read_text(encoding="utf-8")
        for automation_id in ("RunningAppsTitle", "RunningAppsList",
                              "CloseThemNowButton", "StartAnywayButton"):
            assert f'AutomationProperties.AutomationId="{automation_id}"' in xaml

    def test_the_panel_puts_no_id_where_nothing_can_find_it(self):
        """
        A Border is not surfaced to UI Automation. An id on one can never be
        resolved, which cost a whole VM run: the panel opened, exists() said it
        had not, and the driver never answered it.
        """
        xaml = self.XAML.read_text(encoding="utf-8")
        panel = xaml.split("What is already open, before the shield goes up", 1)[1]
        panel = panel.split("</Border>", 1)[0]
        for tag in ("<Border", "<StackPanel", "<ItemsControl"):
            for element in panel.split(tag)[1:]:
                head = element.split(">", 1)[0]
                assert "AutomationProperties.AutomationId" not in head, (
                    f"an AutomationId is on a {tag[1:]}, where nothing can find it"
                )

    def test_answering_does_not_ask_again(self):
        """
        Both answers call back into StartSprint. Without the latch that is a
        loop: panel, answer, panel, answer.
        """
        source = self.VM.read_text(encoding="utf-8")
        assert "if (!_runningAppsAnswered)" in source
        assert "_runningAppsAnswered = false;" in source, (
            "the latch has to reset, or the next sprint is never checked"
        )


class TestSoftOverlayPolicy:
    """
    Roadmap 1.7: at Soft, a blocked app coming to the front gets a full-screen
    notice — once, not on every sweep of the blocker, and not at all for five
    minutes after "Allow 5 minutes".
    """

    DESKTOP = Path(SERVER_DIR).parent / "DesktopApp"
    MODEL = DESKTOP / "Models" / "SoftOverlayPolicy.cs"
    BACK_TO_WORK_QUIET_SECONDS = 5

    def test_a_blocked_app_coming_to_the_front_is_shown_once(self):
        """
        The blocker sweeps every two seconds. Showing the notice on every sweep
        while Discord is still in front would be a flashing box, not a nudge.
        """
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        for tick in range(1, 20):
            assert not policy.should_show("Discord", tick * 2), (
                "the notice must appear once per sighting, not once per sweep"
            )

    def test_going_away_and_coming_back_is_a_new_sighting(self):
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        assert policy.left_the_foreground() is True, "a notice was up and must come down"
        assert policy.should_show("Discord", 60)

    def test_nothing_to_take_down_when_no_notice_was_up(self):
        policy = SoftOverlayPolicy()
        assert policy.left_the_foreground() is False

    def test_another_blocked_app_gets_its_own_notice(self):
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        assert policy.should_show("Steam", 2)
        assert not policy.should_show("Steam", 4)

    def test_allow_five_minutes_is_five_minutes_for_that_app_only(self):
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        policy.allow_five_minutes("Discord", 0)

        # Returning inside the window says nothing.
        assert not policy.should_show("Discord", 1)
        assert policy.left_the_foreground() is False
        assert not policy.should_show("Discord", 299)

        # Another blocked app is not covered by Discord's allowance.
        assert policy.should_show("Steam", 10)

        policy.left_the_foreground()
        assert policy.should_show("Discord", 301), (
            "five minutes is five minutes, not the rest of the sprint"
        )

    def test_the_allowance_ends_even_if_the_app_never_left_the_foreground(self):
        """
        Overhaul item 14. Before it the allowed app was remembered as an
        answered sighting, so staying in it kept the notice away until the
        sprint ended: "Allow 5 minutes" was "allow for the rest of the sprint".
        """
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        policy.allow_five_minutes("Discord", 0)
        for tick in range(1, 150):
            assert not policy.should_show("Discord", tick * 2), "quiet inside the five minutes"
        assert policy.should_show("Discord", 300), (
            "the allowance is up: the notice returns over the app that stayed in front"
        )
        assert not policy.should_show("Discord", 302), "and once, not on every sweep"
        assert policy.tries == 2

    def test_back_to_work_goes_quiet_just_long_enough_to_get_out_of_the_way(self):
        """
        Bringing Basalt forward takes a moment. Without the quiet window the
        notice reappears in the gap, over the window it just asked for.
        """
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        policy.back_to_work("Discord", 0)
        assert not policy.should_show("Discord", 1)
        policy.left_the_foreground()
        assert policy.should_show("Discord", 30), (
            "going back to the distraction later must nudge again"
        )

    def test_the_quiet_seconds_expiring_do_not_interrupt_what_you_are_doing(self):
        """
        The few quiet seconds after Back to work or Close running out bring
        nothing back while the app is still in front: the notice was answered.

        This test used to say the same of "Allow 5 minutes": someone still in
        Discord at minute six got nothing until they left and came back. That
        made the button mean "allow for the rest of the sprint", so overhaul
        item 14 changed it on purpose; the allowance's own tests are above.
        The notice's input lock is what keeps a returning notice from being
        answered by a keystroke meant for the app.
        """
        for answer in ("back_to_work", "close_it"):
            policy = SoftOverlayPolicy()
            policy.should_show("Discord", 0)
            getattr(policy, answer)("Discord", 0)
            for tick in range(1, 400, 2):
                assert not policy.should_show("Discord", tick), answer

    def test_app_names_are_matched_without_case(self):
        policy = SoftOverlayPolicy()
        policy.allow_five_minutes("Discord", 0)
        assert not policy.should_show("discord", 10)

    def test_an_allowance_does_not_outlive_its_sprint(self):
        policy = SoftOverlayPolicy()
        policy.allow_five_minutes("Discord", 0)
        policy.reset()
        assert policy.should_show("Discord", 10), (
            "a new sprint starts with no allowances carried over"
        )

    def test_the_mirror_counts_tries_and_turned_back_like_the_probe(self):
        """
        1.0.10: the same sequence the probe runs against the real C#
        (test_tier1_models.py), so the mirror cannot drift from it unnoticed.
        Close and Back to work count as turned back; Allow does not.
        """
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        policy.close_it("Discord", 1)
        policy.left_the_foreground()
        assert policy.should_show("Steam", 30)
        policy.back_to_work("Steam", 31)
        policy.left_the_foreground()
        assert policy.should_show("Discord", 60)
        policy.allow_five_minutes("Discord", 61)
        assert policy.tries == 3
        assert policy.turned_back == 2
        policy.reset()
        assert (policy.tries, policy.turned_back) == (0, 0), "a new sprint counts again"

    def test_close_answers_the_sighting_rather_than_clearing_it(self):
        """
        After Close the app may stay in front with its own "save changes?"
        prompt up. Cleared like Back to work, the sighting came back as a
        "2nd try" over that prompt once the quiet window ran out.
        """
        policy = SoftOverlayPolicy()
        assert policy.should_show("Discord", 0)
        policy.close_it("Discord", 0)
        assert not policy.should_show("Discord", 10), "still the same sighting: the app never left"
        assert policy.left_the_foreground() is False, "Close already took the notice down"
        assert policy.should_show("Discord", 11), "left and came back: a fresh sighting"

    # ---- the mirror above proves the rules are right; these prove the C# has
    # them. Without this half, `if (false && !isNewSighting)` in ShouldShow
    # left every Python test passing while the notice flashed on every sweep.

    def _model(self) -> str:
        return " ".join(self.MODEL.read_text(encoding="utf-8").split())

    def _body(self, signature: str) -> str:
        source = self.MODEL.read_text(encoding="utf-8")
        assert signature in source, f"{signature} is gone from SoftOverlayPolicy.cs"
        return " ".join(source.split(signature, 1)[1].split("\n    }", 1)[0].split())

    def test_the_windows_in_the_model_match_this_mirror(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert "TimeSpan.FromMinutes(5)" in source, "Allow 5 minutes has to be five minutes"
        assert f"TimeSpan.FromSeconds({self.BACK_TO_WORK_QUIET_SECONDS})" in source

    def test_the_model_returns_early_for_a_sighting_it_has_already_answered(self):
        body = self._body("public bool ShouldShow(string displayName, DateTime nowUtc)")
        assert ("var isNewSighting = !string.Equals(_sighting, displayName, "
                "StringComparison.OrdinalIgnoreCase);") in body, (
            "the same-sighting test has to compare the remembered app with this one, "
            "without case"
        )
        assert "if (!isNewSighting) return false;" in body, (
            "once per sighting is this line; short-circuiting it (false && ...) "
            "makes the notice appear on every two-second sweep"
        )
        assert "if (IsQuiet(displayName, nowUtc)) return false;" in body, (
            "an allowance has to be checked where the notice is decided"
        )
        for dead in ("false &&", "true ||", "&& false", "|| true"):
            assert dead not in body, f"{dead} disables a rule while leaving it in the source"

    def test_the_sighting_is_remembered_even_when_nothing_is_drawn(self):
        """
        Otherwise a quietened app is a new sighting every sweep, and the moment
        the few quiet seconds after Back to work are up the notice lands again
        on a window that is on its way out. (Until overhaul item 14 this also
        kept an allowed app quiet for as long as it stayed in front. That was
        the bug: an allowance now ends where the app stands, by its own rule
        in ShouldShow, pinned below.)
        """
        body = self._body("public bool ShouldShow(string displayName, DateTime nowUtc)")
        assert body.index("_sighting = displayName;") < body.index("if (!isNewSighting)")

    def test_each_answer_maps_to_its_own_window(self):
        source = self._model()
        allow = self._body("public void AllowFiveMinutes(string displayName, DateTime nowUtc)")
        assert "Quieten(displayName, nowUtc, AllowWindow);" in allow
        assert "_allowedUntil[displayName] = nowUtc + AllowWindow;" in allow, (
            "the allowance's own end has to be recorded, or it never ends while "
            "the app stays in front (overhaul item 14)"
        )
        show = self._body("public bool ShouldShow(string displayName, DateTime nowUtc)")
        assert "if (AllowanceEnded(displayName, nowUtc)) isNewSighting = true;" in show
        assert (show.index("if (AllowanceEnded(displayName, nowUtc))")
                < show.index("if (!isNewSighting) return false;")), (
            "the ended allowance has to be read before the same-sighting return"
        )
        back = self._body("public void BackToWork(string displayName, DateTime nowUtc)")
        assert "TurnedBack++;" in back, "Back to work counts as turned back (1.0.10)"
        assert "Quieten(displayName, nowUtc, BackToWorkQuiet);" in back
        assert "AllowWindow = TimeSpan.FromMinutes(5)" in source
        assert (f"BackToWorkQuiet = TimeSpan.FromSeconds"
                f"({self.BACK_TO_WORK_QUIET_SECONDS})") in source

    def test_close_keeps_the_sighting_in_the_model(self):
        """Close answers the sighting; only leaving the foreground clears it."""
        close = self._body("public void CloseIt(string displayName, DateTime nowUtc)")
        assert "TurnedBack++;" in close, "Close counts as turned back (1.0.10)"
        assert "_quietUntil[displayName] = nowUtc + BackToWorkQuiet;" in close
        assert "_showing = false;" in close
        assert "_sighting = null;" not in close and "Quieten(" not in close, (
            "clearing the sighting re-shows the notice over the app's own save prompt"
        )

    def test_a_quiet_window_is_recorded_per_app_and_read_back(self):
        quieten = self._body(
            "private void Quieten(string displayName, DateTime nowUtc, TimeSpan window)")
        assert "_quietUntil[displayName] = nowUtc + window;" in quieten, (
            "the window has to be stored against the app, or it silences everything"
        )
        assert "_sighting = null;" in quieten, (
            "clearing the sighting is what makes coming back later a new one"
        )
        assert "_showing = false;" in quieten

        is_quiet = self._model()
        assert ("_quietUntil.TryGetValue(displayName, out var until) && nowUtc < until"
                in is_quiet), "a window that is never compared against the clock never ends"

    def test_the_notice_is_taken_down_only_when_one_was_up(self):
        body = self._body("public bool LeftTheForeground()")
        assert "var wasShowing = _showing;" in body
        assert "_showing = false;" in body
        assert "return wasShowing;" in body, (
            "returning true unconditionally would ask MainWindow to close a "
            "notice that was never opened"
        )

    def test_reset_forgets_every_allowance(self):
        body = self._body("public void Reset()")
        assert "_quietUntil.Clear();" in body
        assert "_allowedUntil.Clear();" in body
        assert "_sighting = null;" in body
        assert "_showing = false;" in body

    def test_the_policy_decides_nothing_about_closing_anything(self):
        """Soft notes distractions. A policy that could close one is the wrong shape."""
        source = self.MODEL.read_text(encoding="utf-8")
        for forbidden in ("Kill(", "CloseMainWindow(", "Process"):
            assert forbidden not in source, f"the Soft notice policy must not mention {forbidden}"

    def test_the_sentence_names_the_app_and_when_the_blocklist_holds_until(self):
        """DESIGN_SYSTEM.md §7's own example: "Discord is on your blocklist until 5:45 PM"."""
        source = self.MODEL.read_text(encoding="utf-8")
        sentence = source.split("public static string Sentence", 1)[1]
        sentence = sentence.split("=>", 1)[1].split(";", 1)[0]
        assert "{displayName} is on your blocklist until" in sentence

    def test_the_time_left_is_specific(self):
        source = self.MODEL.read_text(encoding="utf-8")
        body = source.split("public static string TimeLeft", 1)[1].split("\n    }", 1)[0]
        assert "1 minute left in this sprint" in body
        assert "minutes left in this sprint" in body

    def test_the_copy_keeps_to_the_house_voice(self):
        """DESIGN_SYSTEM.md §9: no exclamation marks, no emoji, no scolding."""
        source = self.MODEL.read_text(encoding="utf-8")
        quoted = re.findall(r'"([^"]*)"', source)
        for text in quoted:
            assert "!" not in text, f"exclamation mark in product copy: {text!r}"
            assert text.isascii(), f"non-ascii (emoji?) in product copy: {text!r}"


# ================================================ blocklist profiles (F9)

class TestBlocklistProfileRules:
    """
    The three rules a blocklist profile lives by (F9, roadmap 3.8): the one
    list that existed before becomes the Default profile, there is always at
    least one profile, and an active id naming nothing still resolves to a
    list the shield can enforce.

    Unit-by-source, like the settings-model tests above: it reads the C# rather
    than running it.
    """

    SETTINGS = Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "AppSettings.cs"
    PROFILE = Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "BlocklistProfile.cs"
    MAIN_VM = Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels" / "MainViewModel.cs"

    def source(self) -> str:
        return self.SETTINGS.read_text(encoding="utf-8")

    def method(self, signature: str) -> str:
        return self.source().split(signature)[1].split("\n    }")[0]

    # ------------------------------------------------------------- migration

    def test_the_old_single_blocklist_becomes_the_default_profile(self):
        ensure = self.method("public bool EnsureProfiles()")
        assert "Profiles.Count == 0" in ensure
        assert "DefaultProfileName" in ensure
        assert "_legacyBlockedApps" in ensure, \
            "the list from a settings file written before profiles must carry over"
        assert "changed = true" in ensure

    def test_the_legacy_list_is_what_the_old_property_name_still_writes_into(self):
        source = self.source()
        blocked = source.split("public List<BlockedApp> BlockedApps")[1].split("\n    }")[0]
        assert "set => _legacyBlockedApps = value;" in blocked
        assert "get => ActiveProfile.Apps;" in blocked

    def test_migration_runs_once_at_startup_before_anything_reads_the_list(self):
        main = self.MAIN_VM.read_text(encoding="utf-8")
        ctor = main.split("public MainViewModel(")[1].split("\n    public SettingsService")[0]
        assert "Settings.EnsureProfiles()" in ctor
        assert ctor.index("Settings.EnsureProfiles()") < ctor.index("new AppBlockerService("), \
            "profiles must exist before the blocker takes its first snapshot"

    # -------------------------------------------- never delete the last one

    def test_the_last_profile_cannot_be_deleted(self):
        remove = self.method("public bool RemoveProfile(string? id)")
        assert "if (Profiles.Count <= 1) return false;" in remove, \
            "there is always at least one blocklist"

    def test_deleting_the_active_profile_moves_the_active_id(self):
        remove = self.method("public bool RemoveProfile(string? id)")
        assert "ActiveProfileId = Profiles[0].Id" in remove

    def test_the_view_model_hides_delete_on_the_only_profile(self):
        vm = (Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels"
              / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
        assert "public bool CanDeleteProfile => CanEditProfiles && Profiles.Count > 1;" in vm

    # ----------------------------------------------- resolving the active id

    def test_a_missing_active_id_falls_back_rather_than_throwing(self):
        active = self.source().split("public BlocklistProfile ActiveProfile")[1].split("\n    }")[0]
        assert "FindProfile(ActiveProfileId)" in active
        assert "if (Profiles.Count > 0) return Profiles[0];" in active, \
            "an id naming a deleted profile must still resolve to a list"
        assert "Profiles.Add(seeded)" in active, \
            "with no profiles at all, one is seeded rather than returning null"

    def test_an_empty_id_never_matches_a_profile(self):
        find = self.source().split(
            "public BlocklistProfile? FindProfile(string? id) =>")[1].split(";")[0]
        assert "string.IsNullOrEmpty(id)" in find
        assert "? null" in find

    def test_ensureprofiles_settles_a_dangling_active_id(self):
        ensure = self.method("public bool EnsureProfiles()")
        assert "if (FindProfile(ActiveProfileId) is null)" in ensure
        assert "ActiveProfileId = Profiles[0].Id;" in ensure

    # ------------------------------------------------------ keeping it simple

    def test_a_profile_is_a_name_and_a_list_and_nothing_more(self):
        profile = self.PROFILE.read_text(encoding="utf-8")
        for rule in ("Schedule", "TimeWindow", "DaysOfWeek", "ShieldLevel"):
            assert rule not in profile, \
                f"a profile carries no {rule}: per-profile rules are the complexity F9 refuses"

    def test_the_suggested_profiles_are_offered_not_created(self):
        source = self.source()
        assert '"School", "Gaming break", "Everything"' in source
        ensure = self.method("public bool EnsureProfiles()")
        assert "SuggestedProfileNames" not in ensure, \
            "the suggestions are names to pick from, not profiles the app makes"


class TestPickerListsOnlyInstalledApps:
    """The picker shows an app only when it is on this PC, so every row can
    carry the app's own icon from its installed exe (nothing is bundled)."""

    SUGGESTIONS = [
        {"name": "Discord", "processes": ["Discord"]},
        {"name": "Slack", "processes": ["slack"]},
        {"name": "Steam", "processes": ["steam", "steamwebhelper"]},
    ]

    def test_uninstalled_suggestions_are_left_out(self):
        found = [{"name": "Discord", "processes": ["Discord"]},
                 {"name": "Steam Helper", "processes": ["steamwebhelper"]},
                 {"name": "Obsidian", "processes": ["Obsidian"]}]
        assert picker_merge(self.SUGGESTIONS, found) == ["Discord", "Steam", "Obsidian"]

    def test_nothing_found_means_nothing_suggested(self):
        assert picker_merge(self.SUGGESTIONS, []) == []

    def test_the_mirror_matches_the_app(self):
        source = (Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "AppPicker.cs").read_text(encoding="utf-8")
        merge = source.split("public static List<PickerEntry> Merge(")[1].split("public static")[0]
        assert "covered.Add(covering)" in merge
        assert "!covered.Contains(r)" in merge

    def test_the_picker_does_not_open_on_the_whole_catalogue(self):
        root = Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels"
        blocked = (root / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
        first_run = (root / "FirstRunViewModel.cs").read_text(encoding="utf-8")
        assert "_allEntries = AppPicker.Suggestions(" not in blocked
        assert "LoadApps(AppPicker.Suggestions(" not in first_run

    def test_icons_only_come_from_the_installed_exe(self):
        catalog = (Path(SERVER_DIR).parent / "DesktopApp" / "Services" / "AppCatalog.cs").read_text(encoding="utf-8")
        assert "ExtractAssociatedIcon(exePath)" in catalog
        assets = Path(SERVER_DIR).parent / "DesktopApp" / "Assets" / "Icons"
        # The folder held only the Lucide notice, and went with Lucide (#430).
        shipped = list(assets.iterdir()) if assets.exists() else []
        assert not [p for p in shipped if p.suffix.lower() in (".png", ".ico", ".svg")], \
            "no third-party app logos are shipped"


class TestPickerSkipsThingsThatArentApps:
    """Real Start Menu and uninstall entries from a developer's PC (22 Sep 2026)."""

    @pytest.mark.parametrize("name,process", [
        ("Check for FxSound updates", "updater"),
        ("Discord", "Update"),                       # Squirrel's shortcut target, not Discord
        ("Uninstall Cisco Packet Tracer", "unins000"),
        ("Visual Studio Installer", "setup"),
        ("Roblox Studio", "RobloxStudioInstaller"),
        ("Python 3.12 Module Docs (64-bit)", "python"),
        ("Microsoft Visual C++ v14 Redistributable (x64) - 14.51.36247", "VC_redist.x64"),
        ("Microsoft Windows Desktop Runtime - 8.0.26 (x64)", "windowsdesktop-runtime-8.0.26-win-x64"),
        ("Microsoft .NET SDK 10.0.401 (x64)", "dotnet-sdk-10.0.401-win-x64"),
        ("Microsoft ASP.NET Core 8.0.25 - Shared Framework (x64)", "AspNetCoreSharedFrameworkBundle-x64"),
        ("Parsec Virtual Display Driver", "uninstall"),
        ("Dell SupportAssist OS Recovery Plugin for Dell Update", "DellUpdateSupportAssistPlugin"),
        ("Windows 11 Installation Assistant", "Windows10UpgraderApp"),
        ("Logi Download Assistant", "logi_download_assistant"),
        ("Microsoft OneDrive", "OneDriveSetup"),
        ("Python 3.12.10 (64-bit)", "python-3.12.10-amd64"),   # the installer the uninstall entry names
    ])
    def test_junk_is_left_out(self, name, process):
        assert picker_is_not_an_app(name, process)

    @pytest.mark.parametrize("name,process", [
        ("Discord", "Discord"), ("Steam", "steam"), ("Roblox Player", "RobloxPlayerBeta"),
        ("Google Chrome", "chrome"), ("Notion", "Notion"), ("Cursor", "Cursor"),
        ("Modrinth App", "Modrinth App"), ("VMware Workstation Pro", "vmware"),
        ("Canva", "Canva"), ("FxSound", "FxSound"), ("Parsec", "parsecd"),
        ("Python 3.12 (64-bit)", "python"), ("OneDrive", "OneDrive"),
    ])
    def test_real_apps_stay(self, name, process):
        assert not picker_is_not_an_app(name, process)

    def test_the_mirror_matches_the_app(self):
        root = Path(SERVER_DIR).parent / "DesktopApp"
        picker = (root / "Models" / "AppPicker.cs").read_text(encoding="utf-8")
        for word in JUNK_NAME_WORDS + JUNK_PROCESS_WORDS:
            assert f'"{word}"' in picker, word
        catalog = (root / "Services" / "AppCatalog.cs").read_text(encoding="utf-8")
        assert "AppPicker.IsNotAnApp(name, process)" in catalog


# ================================== Store and Xbox apps (#348)

class TestStoreAppsAreBlockedTimidly:
    """
    #348. A classic Store app's window belongs to ApplicationFrameHost, which
    frames every Store app at once; the app's own process has no main window.
    The blocker finds the app behind the frame, asks the frame to close, and
    never touches the frame host itself.
    """

    DESKTOP = Path(SERVER_DIR).parent / "DesktopApp"
    BLOCKER = DESKTOP / "Services" / "AppBlockerService.cs"
    WINDOWS = DESKTOP / "Services" / "PackagedWindows.cs"
    CATALOG = DESKTOP / "Services" / "AppCatalog.cs"
    MODEL = DESKTOP / "Models" / "PackagedApp.cs"

    def critical(self) -> set[str]:
        import re
        source = self.BLOCKER.read_text(encoding="utf-8")
        start = source.index("HashSet<string> CriticalProcesses")
        block = source[source.index("{", start):source.index("};", start)]
        return {name.lower() for name in re.findall(r'"([^"]+)"', block)}

    def shared_hosts(self) -> set[str]:
        import re
        source = self.MODEL.read_text(encoding="utf-8")
        start = source.index("HashSet<string> SharedHosts")
        block = source[source.index("{", start):source.index("};", start)]
        return {name.lower() for name in re.findall(r'"([^"]+)"', block)}

    def test_the_frame_host_is_never_closed(self):
        assert "applicationframehost" in self.critical()
        assert "applicationframehost" in self.shared_hosts()

    def test_no_suggestion_is_a_shared_host(self):
        import json
        data = json.loads((self.DESKTOP / "Data" / "app_suggestions.json").read_text(encoding="utf-8"))
        hosts = self.shared_hosts()
        assert {"gamelaunchhelper", "wwahost"} <= hosts
        for group in data["groups"]:
            for app in group["apps"]:
                for process in app["processes"]:
                    assert process.lower() not in hosts, f"{app['name']} suggests shared host {process}"

    def test_the_frame_lookup_only_reads_and_asks(self):
        source = self.WINDOWS.read_text(encoding="utf-8")
        for forbidden in ("Kill(", "TerminateProcess", "OpenProcess", "SendMessage(", "Process."):
            assert forbidden not in source, f"PackagedWindows must not use {forbidden}"
        assert "WM_CLOSE = 0x0010" in source and "PostMessage(frame, WM_CLOSE" in source

    def test_graceful_close_falls_back_to_the_frame(self):
        source = self.BLOCKER.read_text(encoding="utf-8")
        ask = "process.CloseMainWindow() || PackagedWindows.CloseFramesOf(process.Id)"
        sweep = source.split("private void Tick", 1)[1].split("if (!graceful)", 1)[1]
        # The kill is CloseNow, which also checks the app went (overhaul item 5).
        assert sweep.index(ask) < sweep.index("CloseNow(key, app, processes, shield, counts: false", sweep.index(ask))
        soft = source.split("public int AskToClose(", 1)[1].split("\n    }", 1)[0]
        assert ask in soft

    def test_the_soft_notice_names_the_app_inside_a_frame(self):
        source = self.BLOCKER.read_text(encoding="utf-8")
        body = source.split("private void ReportForeground(", 1)[1].split("\n    }", 1)[0]
        resolve = body.index("PackagedWindows.AppProcessBehind(window)")
        assert resolve < body.index("Process.GetProcessById((int)pid)")
        # Basalt's own windows are still checked after the swap.
        assert resolve < body.index("pid == (uint)Environment.ProcessId")

    def test_the_picker_reads_store_apps_per_user_and_skips_windows(self):
        source = self.CATALOG.read_text(encoding="utf-8")
        assert 'Safely("Store apps", () => found.AddRange(StoreApps()))' in source
        body = source.split("private static IEnumerable<PickerEntry> StoreApps()", 1)[1].split("\n    }\n", 1)[0]
        assert "Registry.CurrentUser" in body and "Registry.LocalMachine" not in body
        assert "IsUnderWindows(folder)" in body
        assert "AppPicker.IsNotAnApp(" in body

    def test_running_store_apps_are_found_through_their_frames(self):
        source = self.CATALOG.read_text(encoding="utf-8")
        running = source.split("private static IEnumerable<PickerEntry> Running()", 1)[1].split(
            "private static IEnumerable<PickerEntry> StoreApps()", 1)[0]
        assert "PackagedWindows.Frames()" in running
        assert "IsUnderWindows(path)" in running.split("PackagedWindows.Frames()", 1)[1]


class TestTheEditedBlocklistIsNotTheOneInUse:
    """
    Overhaul item 16: opening a blocklist to change it never changes which
    one sprints use. The rule is BlocklistProfile.EditedOf, run for real.
    """

    @staticmethod
    def edited(names, opened, in_use):
        from core.model_probe import probe
        return probe({"cmd": "blocklist-edited", "names": names, "opened": opened, "inUse": in_use})

    def test_nothing_opened_edits_the_blocklist_in_use(self):
        answer = self.edited(["School", "Weekend"], None, "School")
        assert answer["edited"] == "School"
        assert answer["text"] == "Sprints use this blocklist."

    def test_opening_another_blocklist_leaves_the_one_in_use_alone(self):
        answer = self.edited(["School", "Weekend"], "Weekend", "School")
        assert answer["edited"] == "Weekend"
        assert answer["inUse"] == "School"
        assert answer["text"] == 'Sprints use "School", not this blocklist.'

    def test_a_deleted_blocklist_falls_back_to_the_one_in_use(self):
        answer = self.edited(["School", "Weekend"], "Exams", "Weekend")
        assert answer["edited"] == "Weekend"
        assert answer["text"] == "Sprints use this blocklist."


class TestTheWebsiteNoticeMatchesHonestly:
    """
    Overhaul item 15, on the real matcher (Models/WebsiteTitleMatch.cs).
    Before: x.com was accepted and never matched; mail.google.com reduced to
    "google" and fired on every Google page; apple.com and medium.com fired
    on any title holding that word. It is still a notice and nothing more.
    """

    @staticmethod
    def match(title: str, site: str, process: str = "chrome"):
        from core.model_probe import probe
        return probe({"cmd": "site-match", "process": process, "title": title, "sites": [site]})["site"]

    # ------------------------------------------------------- short names

    @pytest.mark.parametrize("title", [
        "Home / X - Google Chrome",
        "(3) Home / X - Google Chrome",
        "Ada Lovelace (@ada) / X \u2014 Mozilla Firefox",
        "X - Google Chrome",
        "x.com - Brave",
    ])
    def test_x_is_seen_where_x_puts_its_name(self, title):
        assert self.match(title, "x.com") == "x.com"

    @pytest.mark.parametrize("title", [
        "Malcolm X - Wikipedia - Google Chrome",
        "Project X - Google Chrome",
        "Generation X: a novel - Books - Google Chrome",
        "netflix.com - Brave",
        "Netflix.com shows this week - Google Chrome",
    ])
    def test_x_is_not_every_title_with_an_x(self, title):
        assert self.match(title, "x.com") is None

    def test_the_old_address_is_the_same_site(self):
        assert self.match("Home / X - Google Chrome", "twitter.com") == "twitter.com"
        assert self.match("Twitter outage explained - Google Chrome", "x.com") == "x.com"

    # -------------------------------------------------------- subdomains

    @pytest.mark.parametrize("title", [
        "Calculus notes - Google Docs - Google Chrome",
        "weather today - Google Search - Google Chrome",
        "Google - Google Chrome",
        "Google Maps - Google Chrome",
    ])
    def test_gmail_is_not_every_google_page(self, title):
        assert self.match(title, "mail.google.com") is None

    def test_gmail_is_seen_as_gmail(self):
        assert self.match("Inbox (3) - ada@example.com - Gmail - Google Chrome",
                          "mail.google.com") == "mail.google.com"
        assert self.match("mail.google.com - Brave", "mail.google.com") == "mail.google.com"

    def test_a_subdomain_needs_both_halves_of_its_name(self):
        assert self.match("My Mix - YouTube Music - Google Chrome", "music.youtube.com") == "music.youtube.com"
        assert self.match("Lofi beats - YouTube - Google Chrome", "music.youtube.com") is None
        assert self.match("Budget - Google Docs - Google Chrome", "docs.google.com") == "docs.google.com"
        assert self.match("Budget - Google Sheets - Google Chrome", "docs.google.com") is None

    def test_the_whole_site_still_covers_its_subdomains(self):
        assert self.match("My Mix - YouTube Music - Google Chrome", "youtube.com") == "youtube.com"
        assert self.match("music.youtube.com - Brave", "youtube.com") == "youtube.com"

    @pytest.mark.parametrize("site", ["m.facebook.com", "www.facebook.com", "en.facebook.com", "web.facebook.com"])
    def test_another_door_to_the_same_site_goes_by_the_sites_name(self, site):
        host = site.removeprefix("www.")
        assert self.match("(2) Facebook - Google Chrome", site) == host

    # --------------------------------------- names that are everyday words

    @pytest.mark.parametrize("title,site", [
        ("Apple Pie Recipe - Allrecipes - Google Chrome", "apple.com"),
        ("an apple a day - Google Search - Google Chrome", "apple.com"),
        ("How to cook a medium rare steak - Google Chrome", "medium.com"),
        ("Medium shirts for men - Shop - Google Chrome", "medium.com"),
        ("Economic outlook 2027 - Reuters - Google Chrome", "outlook.live.com"),
        ("Amazon rainforest - Wikipedia - Google Chrome", "amazon.com"),
    ])
    def test_an_everyday_word_in_a_sentence_is_not_the_site(self, title, site):
        assert self.match(title, site) is None

    @pytest.mark.parametrize("title,site", [
        ("iPhone 17 - Apple - Google Chrome", "apple.com"),
        ("Apple (United Kingdom) - Google Chrome", "apple.com"),
        ("A story | by Ann | Medium - Google Chrome", "medium.com"),
        ("Medium and 2 more pages - Personal - Microsoft\u200b Edge", "medium.com"),
        ("Mail - Ann - Outlook - Google Chrome", "outlook.live.com"),
        ("Amazon.com: desk lamp - Google Chrome", "amazon.com"),
    ])
    def test_an_everyday_word_is_the_site_where_a_title_names_its_site(self, title, site):
        process = "msedge" if "Edge" in title else "chrome"
        assert self.match(title, site, process) == site

    # ------------------------------------------------- what did not change

    def test_a_name_of_its_own_still_matches_as_a_whole_word(self):
        assert self.match("Reddit thread about YouTube - Google Chrome", "youtube.com") == "youtube.com"
        assert self.match("Top youtuber news - Google Chrome", "youtube.com") is None

    def test_it_is_still_only_a_notice(self):
        source = (Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "WebsiteTitleMatch.cs").read_text(
            encoding="utf-8")
        assert "Process" not in source.replace("processName", ""), "the matcher never touches a process"
        xaml = (Path(SERVER_DIR).parent / "DesktopApp" / "Views" / "BlockedAppsView.xaml").read_text(
            encoding="utf-8")
        assert 'Text="Websites, notice only"' in xaml


class TestThePickerTellsTheTruth:
    """
    Overhaul item 19, on the real rules in Models/AppPicker.cs. The search
    said "No app called X found" while it was still looking; Add by name
    stored text that could never be a program; and "code" or "python" were
    refused as "a protected system process", which they are not.
    """

    PROTECTED = ["explorer", "svchost", "cmd", "powershell", "windowsterminal", "flowshield",
                 "python", "pythonw", "node", "dotnet", "msbuild", "devenv", "code", "claude"]

    def typed(self, text, name=None):
        from core.model_probe import probe
        request = {"cmd": "picker-typed-name", "typed": text, "protected": self.PROTECTED}
        if name is not None:
            request["name"] = name
        return probe(request)

    def notice(self, query, results, scanned):
        from core.model_probe import probe
        return probe({"cmd": "picker-notice", "query": query, "results": results, "scanned": scanned,
                      "protected": self.PROTECTED})["notice"]

    # ------------------------------------------------ still looking

    def test_an_empty_result_during_the_first_scan_says_still_looking(self):
        notice = self.notice("Minecraft", 0, False)
        assert notice == "Still looking through the apps on this PC."
        assert "No app called" not in notice

    def test_after_the_scan_an_empty_result_says_not_found_and_what_to_do(self):
        assert self.notice(" Minecraft ", 0, True) == \
            "No app called \u201cMinecraft\u201d found. Type the name of its program file under Add by name."

    @pytest.mark.parametrize("scanned", [False, True])
    def test_nothing_is_said_when_there_are_results_or_no_search(self, scanned):
        assert self.notice("disc", 3, scanned) == ""
        assert self.notice("", 0, scanned) == ""
        assert self.notice("   ", 0, scanned) == ""

    # ------------------------------------------- the real reason

    @pytest.mark.parametrize("name", ["code", "python", "node", "devenv", "claude"])
    def test_a_developer_tool_is_refused_for_what_it_is(self, name):
        out = self.typed(name)
        assert out["problem"] == "None", "the text is a fine program name; the refusal is the blocker's rule"
        assert out["kind"] == "DeveloperTool"
        assert out["reason"] == f"Basalt never closes common developer tools, and \u201c{name}\u201d is one of them."
        assert "system process" not in out["reason"]

    def test_a_windows_process_a_terminal_and_basalt_each_get_their_own_reason(self):
        assert self.typed("explorer")["kind"] == "Windows"
        assert "is part of Windows" in self.typed("explorer")["reason"]
        assert self.typed("powershell")["kind"] == "Terminal"
        assert "terminals and command prompts" in self.typed("powershell")["reason"]
        assert self.typed("flowshield")["kind"] == "Basalt"
        assert self.typed("flowshield")["reason"] == "That is Basalt itself, which it never closes."

    def test_the_search_gives_the_same_reason_even_mid_scan(self):
        assert self.notice("code", 0, False) == \
            "Basalt never closes common developer tools, and \u201ccode\u201d is one of them."
        assert "never closes Windows system processes" in self.notice("explorer", 0, True)

    def test_an_ordinary_app_has_no_reason(self):
        out = self.typed("discord")
        assert out["kind"] == "None" and out["reason"] == ""

    def test_no_reason_carries_an_exclamation_mark(self):
        for name in self.PROTECTED:
            assert "!" not in self.typed(name)["reason"]

    # ------------------------------- text that cannot be a program

    @pytest.mark.parametrize("text", [
        "slack", "Slack.exe", '"C:\\Program Files\\Slack\\slack.exe"', "D:/apps/tool.exe",
        "notepad++", "com.docker.backend", "Rainbow Six", "limit-probe-3",
    ])
    def test_a_name_or_an_exe_path_is_accepted(self, text):
        out = self.typed(text)
        assert out["problem"] == "None" and out["message"] == ""

    @pytest.mark.parametrize("text,problem,says", [
        ("https://www.youtube.com/watch?v=1", "Website", "Add it under Websites, notice only."),
        ("youtube.com", "Website", "That is a website, not a program."),
        ("www.reddit.com", "Website", "Websites"),
        ("Discord.lnk", "Shortcut", "pick the app under Find an app"),
        ("C:\\Users\\Ada\\Desktop\\Steam.url", "Shortcut", "path to its .exe file"),
        ("C:\\Games", "NotAProgramPath", "Paste the path to the .exe file"),
        ("C:\\Games\\Fortnite\\", "NotAProgramPath", "Find an app"),
        ("what?", "NotAName", "cannot contain ?"),
        ("a|b", "NotAName", "Type the name of its program file, such as slack"),
        ("C:", "NotAName", "cannot contain :"),
        ("...", "NotAName", "pick it under Find an app"),
        ("x" * 300, "NotAName", "That cannot be a program's name."),
        ("   ", "Empty", "Type a program's name first."),
    ])
    def test_text_that_cannot_be_a_program_is_refused_with_what_to_do(self, text, problem, says):
        out = self.typed(text)
        assert out["problem"] == problem
        assert says.lower() in out["message"].lower()
        assert "!" not in out["message"]


class TestClosedMeansGone:
    """
    Overhaul item 5, on the real rule (CloseAttempt in Models/StoppedApps.cs).
    A blocked app running as administrator refuses the close; the refusal was
    swallowed and Basalt said "closed by the shield" about it every twelve
    seconds, and listed it as closed in the summary.
    """

    @staticmethod
    def verdicts(tries):
        from core.model_probe import probe
        return probe({"cmd": "close-attempt",
                      "tries": [{"denied": d, "running": r} for d, r in tries]})["verdicts"]

    @staticmethod
    def summary(steps):
        from core.model_probe import probe
        return probe({"cmd": "stopped-apps-honest", "steps": steps})

    def test_gone_is_closed(self):
        assert self.verdicts([(False, False)]) == ["Closed"]

    def test_a_refused_close_is_reported_once_and_then_retried_quietly(self):
        tries = [(True, True)] * 6
        assert self.verdicts(tries) == ["CouldNotClose"] + ["KeepTrying"] * 5

    def test_it_is_never_called_closed_while_it_is_still_running(self):
        for denied in (False, True):
            assert "Closed" not in self.verdicts([(denied, True)] * 8)

    def test_an_app_that_is_slow_to_go_is_waited_for_not_reported(self):
        assert self.verdicts([(False, True), (False, False)]) == ["Wait", "Closed"]

    def test_an_app_that_never_goes_is_reported_once_even_without_a_refusal(self):
        assert self.verdicts([(False, True)] * 7) == \
            ["Wait", "Wait", "CouldNotClose", "Wait", "Wait", "KeepTrying", "Wait"]

    def test_a_later_close_that_works_is_closed(self):
        assert self.verdicts([(True, True), (True, True), (False, False)]) == \
            ["CouldNotClose", "KeepTrying", "Closed"]

    def test_the_message_gives_the_likely_reason_and_basalts_limit(self):
        from core.model_probe import probe
        message = probe({"cmd": "close-attempt", "tries": [], "app": "Steam"})["message"]
        assert message == ("Basalt could not close Steam. It may be running as administrator, "
                           "which Basalt never does.")
        assert "!" not in message

    # ---------------------------------------------------- the summary card

    def test_the_summary_lists_it_as_could_not_be_closed(self):
        out = self.summary([{"app": "Steam", "closed": True}, {"app": "Steam", "couldNotClose": True}])
        assert out["text"] == "Steam \u00b7 could not be closed"
        assert out["takenBack"] == 1, "the sprint's apps-closed count follows"
        assert out["title"] == "What Basalt caught this sprint", "nothing was stopped, so it does not say so"

    def test_apps_that_did_close_keep_their_count(self):
        out = self.summary([
            {"app": "Discord", "closed": True},
            {"app": "Steam", "closed": True}, {"app": "Steam", "couldNotClose": True},
            {"app": "Discord", "closed": True},
        ])
        assert out["text"].splitlines() == ["Discord \u00b7 closed 2 times", "Steam \u00b7 could not be closed"]
        assert out["title"] == "What Basalt stopped this sprint"

    def test_an_app_closed_once_and_refused_once_says_both(self):
        out = self.summary([
            {"app": "Steam", "closed": True},
            {"app": "Steam", "closed": True}, {"app": "Steam", "couldNotClose": True},
        ])
        assert out["text"] == "Steam \u00b7 closed once, could not be closed"

    def test_a_refusal_with_nothing_counted_takes_nothing_back(self):
        out = self.summary([{"app": "Steam", "couldNotClose": True}])
        assert out["takenBack"] == 0 and out["text"] == "Steam \u00b7 could not be closed"


class TestGameLibraryFilesAreReadTolerantly:
    """
    Overhaul item 25: Steam's and Epic's own files say what is installed and
    where. They are another program's files, so every odd shape gives the
    best reading available, or nothing, and never an error. Run on the real
    parsers (Models/GameLibraries.cs).
    """

    LIBRARIES = (
        '"libraryfolders"\n{\n'
        '\t"contentstatsid"\t\t"-123456"\n'
        '\t"0"\n\t{\n'
        '\t\t"path"\t\t"C:\\\\Program Files (x86)\\\\Steam"\n'
        '\t\t"label"\t\t""\n'
        '\t\t"apps"\n\t\t{\n\t\t\t"730"\t\t"35000000000"\n\t\t}\n'
        '\t}\n'
        '\t"1"\n\t{\n\t\t"path"\t\t"D:\\\\SteamLibrary"\n\t}\n'
        '}\n'
    )

    MANIFEST = (
        '"AppState"\n{\n'
        '\t"appid"\t\t"730"\n'
        '\t"Universe"\t\t"1"\n'
        '\t"name"\t\t"Counter-Strike 2"\n'
        '\t"StateFlags"\t\t"4"\n'
        '\t"installdir"\t\t"Counter-Strike Global Offensive"\n'
        '\t"UserConfig"\n\t{\n\t\t"language"\t\t"english"\n\t}\n'
        '}\n'
    )

    EPIC = {
        "FormatVersion": 0,
        "bIsIncompleteInstall": False,
        "AppCategories": ["public", "games", "applications"],
        "DisplayName": "Fortnite",
        "InstallLocation": "C:\\Program Files\\Epic Games\\Fortnite",
        "AppName": "Fortnite",
        "MainGameAppName": "Fortnite",
    }

    @staticmethod
    def libraries(vdf):
        from core.model_probe import probe
        return probe({"cmd": "game-steam-libraries", "vdf": vdf})["folders"]

    @staticmethod
    def steam(acf, library="D:\\SteamLibrary"):
        from core.model_probe import probe
        return probe({"cmd": "game-steam-manifest", "acf": acf, "library": library})["game"]

    @staticmethod
    def epic(text):
        from core.model_probe import probe
        return probe({"cmd": "game-epic-manifest", "json": text})["game"]

    # ------------------------------------------------ libraryfolders.vdf

    def test_every_library_folder_is_read_with_its_backslashes_unescaped(self):
        assert self.libraries(self.LIBRARIES) == ["C:\\Program Files (x86)\\Steam", "D:\\SteamLibrary"]

    def test_the_older_number_to_path_shape_is_read_too(self):
        old = ('// written by an older Steam\n"LibraryFolders"\n{\n'
               '\t"TimeNextStatsReport"\t"1700000000"\n'
               '\t"1"\t\t"D:\\\\Games\\\\Steam"\n'
               '\t"2"\t\t"E:\\\\More"\n}\n')
        assert self.libraries(old) == ["D:\\Games\\Steam", "E:\\More"]

    def test_single_backslashes_and_unquoted_words_are_kept_as_written(self):
        odd = '"libraryfolders" { "0" { "path" "D:\\Games\\Steam" } 1 { path E:\\Steam } }'
        assert self.libraries(odd) == ["D:\\Games\\Steam", "E:\\Steam"]

    def test_a_library_listed_twice_is_one_library(self):
        twice = '"libraryfolders" { "0" { "path" "D:\\\\Steam" } "1" { "path" "d:\\\\steam" } }'
        assert self.libraries(twice) == ["D:\\Steam"]

    @pytest.mark.parametrize("text", [
        None, "", "   ", "not a vdf file at all", '"libraryfolders"', '"libraryfolders" {',
        '{{{{ "', '"libraryfolders" { "0" { "label" "no path here" } }', '"somethingelse" { "0" { "path" "D:\\\\S" } }',
    ])
    def test_a_missing_or_broken_file_is_no_libraries_not_an_error(self, text):
        assert self.libraries(text) == []

    def test_a_file_cut_off_halfway_still_gives_what_it_had(self):
        cut = self.LIBRARIES[: self.LIBRARIES.index('"1"')]
        assert self.libraries(cut) == ["C:\\Program Files (x86)\\Steam"]

    # ------------------------------------------------- appmanifest_*.acf

    def test_a_manifest_gives_the_name_and_the_games_own_folder(self):
        game = self.steam(self.MANIFEST)
        assert game == {
            "store": "steam", "id": "730", "name": "Counter-Strike 2", "key": "steam:730",
            "folder": "D:\\SteamLibrary\\steamapps\\common\\Counter-Strike Global Offensive",
        }

    @pytest.mark.parametrize("library", ["D:\\SteamLibrary\\", "D:/SteamLibrary", "D:/SteamLibrary/"])
    def test_the_library_folder_may_be_written_any_way(self, library):
        assert self.steam(self.MANIFEST, library)["folder"] == \
            "D:\\SteamLibrary\\steamapps\\common\\Counter-Strike Global Offensive"

    def test_a_quote_inside_a_name_is_read(self):
        game = self.steam(self.MANIFEST.replace("Counter-Strike 2", 'Say \\"Hello\\"'))
        assert game["name"] == 'Say "Hello"'

    @pytest.mark.parametrize("installdir", ["..", ".", "..\\\\..\\\\Windows", "C:\\\\Windows", "a/b",
                                            "...", ". ."])
    def test_an_install_folder_that_is_not_one_folder_name_is_refused(self, installdir):
        """The manifest must not be able to point a block outside the games folder."""
        assert self.steam(self.MANIFEST.replace("Counter-Strike Global Offensive", installdir)) is None

    @pytest.mark.parametrize("acf", [
        None, "", "garbage", '"AppState" { "appid" "730" "name" "No folder" }',
        '"AppState" { "appid" "730" "installdir" "NoName" }', '"AppState" { "name" "x" "installdir" "y" }',
        '"AppState" { "appid" "730" "name" "" "installdir" "Empty name" }',
    ])
    def test_a_manifest_without_a_game_in_it_is_nothing(self, acf):
        assert self.steam(acf) is None

    def test_steams_own_runtime_packages_are_not_games(self):
        redist = self.MANIFEST.replace('"730"', '"228980"').replace(
            "Counter-Strike 2", "Steamworks Common Redistributables")
        assert self.steam(redist) is None

    # ------------------------------------------------------ Epic's .item

    def test_an_epic_manifest_gives_the_name_and_the_install_folder(self):
        assert self.epic(json.dumps(self.EPIC)) == {
            "store": "epic", "id": "Fortnite", "name": "Fortnite", "key": "epic:Fortnite",
            "folder": "C:\\Program Files\\Epic Games\\Fortnite",
        }

    def test_forward_slashes_a_trailing_separator_and_a_trailing_comma_are_fine(self):
        text = ('{ "DisplayName": "Rocket League", "AppName": "Sugar", '
                '"InstallLocation": "D:/Epic/rocketleague/", }')
        assert self.epic(text)["folder"] == "D:\\Epic\\rocketleague"

    @pytest.mark.parametrize("change", [
        {"bIsIncompleteInstall": True},
        {"MainGameAppName": "SomeOtherGame"},                 # add-on content inside another game
        {"AppCategories": ["public", "engines"]},             # Unreal Engine installs the same way
        {"DisplayName": ""},
        {"InstallLocation": None},
    ])
    def test_what_is_not_an_installed_game_is_left_out(self, change):
        assert self.epic(json.dumps({**self.EPIC, **change})) is None

    @pytest.mark.parametrize("text", [None, "", "{ not json", "[]", '"a string"', "null"])
    def test_a_broken_epic_manifest_is_nothing_not_an_error(self, text):
        assert self.epic(text) is None

    # ------------------------------------------------------- the picker

    def test_the_picker_offers_each_library_and_each_game_under_games(self):
        from core.model_probe import probe
        entries = probe({"cmd": "game-picker",
                         "steamFolders": ["C:\\Program Files (x86)\\Steam\\steamapps\\common",
                                          "D:\\SteamLibrary\\steamapps\\common"],
                         "games": [
                             {"store": "steam", "id": "730", "name": "Counter-Strike 2",
                              "folder": "D:\\SteamLibrary\\steamapps\\common\\Counter-Strike Global Offensive"},
                             {"store": "epic", "id": "Fortnite", "name": "Fortnite",
                              "folder": "C:\\Program Files\\Epic Games\\Fortnite"},
                             {"store": "epic", "id": "Sugar", "name": "Rocket League",
                              "folder": "D:\\Epic\\rocketleague"},
                         ]})["entries"]
        assert [e["name"] for e in entries] == [
            "All Epic games", "All Steam games", "Counter-Strike 2", "Fortnite", "Rocket League"]
        assert {e["group"] for e in entries} == {"Games"}
        assert all(e["processes"] == 0 for e in entries), "blocked by folder, not by exe name"
        by_name = {e["name"]: e for e in entries}
        steam = by_name["All Steam games"]
        assert steam["library"] == "steam" and steam["id"] == "PickApp_steam_all"
        assert steam["folders"] == ["C:\\Program Files (x86)\\Steam\\steamapps\\common",
                                    "D:\\SteamLibrary\\steamapps\\common"]
        assert "Steam itself stays open" in steam["note"]
        assert sorted(by_name["All Epic games"]["folders"]) == [
            "C:\\Program Files\\Epic Games\\Fortnite", "D:\\Epic\\rocketleague"]
        assert by_name["Counter-Strike 2"]["label"] == "Steam game"
        assert by_name["Fortnite"]["id"] == "PickApp_epic_Fortnite"
        assert len({e["id"] for e in entries}) == len(entries), "every entry has its own id"

    def test_a_pc_without_launchers_offers_no_games(self):
        from core.model_probe import probe
        assert probe({"cmd": "game-picker", "steamFolders": [], "games": []})["entries"] == []

    def test_a_game_is_found_by_searching_its_name(self):
        from core.model_probe import probe
        entries = probe({"cmd": "game-picker", "query": "fort", "steamFolders": [],
                         "games": [{"store": "epic", "id": "Fortnite", "name": "Fortnite",
                                    "folder": "C:\\Program Files\\Epic Games\\Fortnite"}]})["entries"]
        assert [e["name"] for e in entries] == ["Fortnite"]


class TestAFolderEntryBlocksWhatIsInsideItsFolder:
    """
    Overhaul item 25, the rule (FolderBlock in Models/GameLibraries.cs): a
    process is blocked by a folder entry when its executable is inside one
    of the entry's folders. Matching by exe name missed games started from a
    launcher.
    """

    COMMON = "D:\\SteamLibrary\\steamapps\\common"
    KEEP_WHOLE = ["C:\\Windows", "C:\\Program Files", "C:\\Program Files (x86)", "C:\\ProgramData",
                  "C:\\Users\\ada", "C:\\Users\\ada\\AppData\\Local\\FlowShield"]
    CRITICAL = ["explorer", "svchost", "flowshield", "cmd", "code"]

    def rule(self, exe, folders, process="game"):
        from core.model_probe import probe
        return probe({"cmd": "folder-block", "exe": exe, "process": process, "folders": folders,
                      "critical": self.CRITICAL, "keepWhole": self.KEEP_WHOLE, "neverInside": ["C:\\Windows"]})

    def blocked(self, exe, folders, process="game"):
        return self.rule(exe, folders, process)["blockedBy"] is not None

    # ------------------------------------------------ inside and outside

    def test_an_exe_inside_the_folder_is_blocked_at_any_depth(self):
        assert self.blocked(self.COMMON + "\\Counter-Strike Global Offensive\\game\\bin\\win64\\cs2.exe",
                            [self.COMMON])
        assert self.blocked("C:\\Games\\Doom\\doom.exe", ["C:\\Games\\Doom"])

    def test_an_exe_outside_the_folder_is_not(self):
        assert not self.blocked("C:\\Program Files (x86)\\Steam\\steam.exe", [self.COMMON])
        assert not self.blocked("D:\\SteamLibrary\\steamapps\\downloading\\tool.exe", [self.COMMON])
        assert not self.blocked("E:\\SteamLibrary\\steamapps\\common\\Game\\game.exe", [self.COMMON])

    def test_the_steam_client_is_outside_its_own_games_folder(self):
        common = "C:\\Program Files (x86)\\Steam\\steamapps\\common"
        for client in ("steam.exe", "bin\\cef\\cef.win7x64\\steamwebhelper.exe", "steamservice.exe"):
            assert not self.blocked("C:\\Program Files (x86)\\Steam\\" + client, [common])

    def test_a_folder_that_only_starts_the_same_is_not_inside(self):
        assert not self.blocked("C:\\GamesOther\\doom.exe", ["C:\\Games"])
        assert not self.blocked("C:\\Games2\\Doom\\doom.exe", ["C:\\Games"])
        assert not self.blocked("D:\\SteamLibrary\\steamapps\\common2\\x.exe", [self.COMMON])

    def test_case_does_not_matter(self):
        assert self.blocked("d:\\steamlibrary\\STEAMAPPS\\Common\\Game\\GAME.EXE", [self.COMMON])
        assert self.blocked(self.COMMON + "\\Game\\game.exe", [self.COMMON.upper()])

    @pytest.mark.parametrize("folder", [
        "D:\\SteamLibrary\\steamapps\\common", "D:\\SteamLibrary\\steamapps\\common\\",
        "D:\\SteamLibrary\\steamapps\\common\\\\", "D:/SteamLibrary/steamapps/common/",
        "D:\\SteamLibrary\\.\\steamapps\\other\\..\\common", '"D:\\SteamLibrary\\steamapps\\common"',
        "\\\\?\\D:\\SteamLibrary\\steamapps\\common",
    ])
    def test_a_trailing_separator_or_another_spelling_is_the_same_folder(self, folder):
        assert self.blocked(self.COMMON + "\\Game\\game.exe", [folder])
        assert not self.blocked("D:\\SteamLibrary\\steamapps\\commonplace\\game.exe", [folder])

    def test_dot_dot_cannot_walk_an_exe_into_a_folder_or_out_of_one(self):
        assert not self.blocked(self.COMMON + "\\..\\..\\steam.exe", [self.COMMON])
        assert self.blocked("D:\\Elsewhere\\..\\SteamLibrary\\steamapps\\common\\Game\\game.exe", [self.COMMON])

    def test_the_folder_itself_and_a_path_that_is_not_full_match_nothing(self):
        assert not self.blocked(self.COMMON, [self.COMMON])
        assert not self.blocked("Game\\game.exe", [self.COMMON])
        assert not self.blocked(None, [self.COMMON])
        assert not self.blocked(self.COMMON + "\\Game\\game.exe", ["steamapps\\common", ""])

    def test_any_one_of_several_folders_is_enough(self):
        folders = ["C:\\Program Files (x86)\\Steam\\steamapps\\common", self.COMMON]
        out = self.rule(self.COMMON + "\\Hades\\x64\\Hades.exe", folders)
        assert out["blockedBy"] == self.COMMON + "\\"
        assert out["child"] == "Hades", "a whole-library entry names the game by its folder"

    # ----------------------------------------------------- what is spared

    @pytest.mark.parametrize("process", ["explorer", "svchost", "FlowShield", "cmd", "code"])
    def test_a_critical_process_inside_a_blocked_folder_is_spared(self, process):
        exe = self.COMMON + "\\Game\\" + process + ".exe"
        assert self.blocked(exe, [self.COMMON], process="game"), "the folder does block an ordinary program"
        assert not self.blocked(exe, [self.COMMON], process=process)

    @pytest.mark.parametrize("folder", [
        "C:\\", "C:", "D:\\", "\\\\nas\\games", "C:\\Windows", "C:\\Windows\\System32", "C:\\Program Files",
        "C:\\Program Files (x86)", "C:\\ProgramData", "C:\\Users", "C:\\Users\\ada",
        "C:\\Users\\ada\\AppData\\Local", "C:\\Users\\ada\\AppData\\Local\\FlowShield", "relative\\folder", "",
    ])
    def test_a_folder_too_broad_to_block_by_is_ignored(self, folder):
        """Not offered by the picker; a hand-edited settings file must not turn Basalt on the whole PC."""
        out = self.rule("C:\\Windows\\System32\\notepad.exe", [folder])
        assert out["usable"] == [] and out["blockedBy"] is None
        assert not self.blocked("C:\\Users\\ada\\AppData\\Local\\FlowShield\\FlowShield.exe", [folder])

    @pytest.mark.parametrize("folder", [
        "C:\\Program Files (x86)\\Steam\\steamapps\\common", "D:\\Games", "D:\\SteamLibrary\\steamapps\\common",
        "C:\\Program Files\\Epic Games\\Fortnite", "C:\\Users\\ada\\Games", "\\\\nas\\games\\Steam",
    ])
    def test_a_games_folder_is_usable(self, folder):
        assert len(self.rule("C:\\x.exe", [folder])["usable"]) == 1


class TestFolderEntriesLiveInTheSettingsFile:
    """Overhaul item 25: the new fields are optional, so every older file loads as it did."""

    @staticmethod
    def load(apps):
        from core.model_probe import probe
        return probe({"cmd": "folder-entry-settings", "settings": {
            "Profiles": [{"Id": "a", "Name": "Default", "Apps": apps}], "ActiveProfileId": "a"}})

    def test_an_app_saved_before_folder_entries_is_an_ordinary_app(self):
        out = self.load([{"Name": "Steam", "ProcessName": "steam", "ExtraProcessNames": ["steamwebhelper"]}])
        app = out["apps"][0]
        assert app["isFolderEntry"] is False and app["folders"] == [] and app["library"] is None
        assert app["processes"] == ["steam", "steamwebhelper"]
        assert app["summary"] == "steam.exe, steamwebhelper.exe"

    @pytest.mark.parametrize("folders", [None, []])
    def test_a_null_or_empty_folder_list_is_an_ordinary_app(self, folders):
        app = self.load([{"Name": "Slack", "ProcessName": "slack", "Folders": folders}])["apps"][0]
        assert app["isFolderEntry"] is False and app["processes"] == ["slack"]

    def test_a_folder_entry_survives_a_save_a_clone_and_a_duplicate(self):
        entry = {"Name": "All Steam games", "ProcessName": "steam:all", "Library": "steam",
                 "Folders": ["C:\\Program Files (x86)\\Steam\\steamapps\\common",
                             "D:\\SteamLibrary\\steamapps\\common"]}
        out = self.load([entry])
        for app in (out["apps"][0], out["duplicate"][0]):
            assert app["isFolderEntry"] is True and app["library"] == "steam"
            assert app["folders"] == entry["Folders"]
            assert app["processes"] == [], "its key is not a process name, and blocks nothing by name"
            assert app["category"] == "Games"
            assert app["summary"] == ("any program in C:\\Program Files (x86)\\Steam\\steamapps\\common"
                                      " and 1 more folder")
        saved = out["saved"]["Profiles"][0]["Apps"][0]
        assert saved["Folders"] == entry["Folders"] and saved["Library"] == "steam"


class TestAProgramThatEndsLikeAWebAddressIsStillAProgram:
    """
    Review of overhaul item 19, on the real rule in Models/AppPicker.cs.
    "battle.net" typed into Add by name was refused as a website: its
    process is Battle.net.exe. A name the page knows as a program (one of
    its suggestions, or one that is running) is never called a website; a
    name it does not know still is.
    """

    def typed(self, text, known=()):
        from core.model_probe import probe
        return probe({"cmd": "picker-typed-name", "typed": text, "protected": [], "known": list(known)})

    @pytest.mark.parametrize("text", ["battle.net", "Battle.net", "draw.io", "OP.GG"])
    def test_a_known_program_is_accepted(self, text):
        out = self.typed(text, known=["Battle.net", "draw.io", "op.gg"])
        assert out["problem"] == "None" and out["message"] == ""

    @pytest.mark.parametrize("text", ["battle.net", "youtube.com", "twitch.tv"])
    def test_an_unknown_name_that_ends_like_an_address_is_still_a_website(self, text):
        assert self.typed(text)["problem"] == "Website"
        assert self.typed(text, known=["Steam"])["problem"] == "Website"

    def test_knowing_a_program_excuses_nothing_else(self):
        known = ["Battle.net", "what?", "Discord.lnk"]
        assert self.typed("https://battle.net", known)["problem"] == "Website"
        assert self.typed("www.battle.net", known)["problem"] == "Website"
        assert self.typed("what?", known)["problem"] == "NotAName"
        assert self.typed("Discord.lnk", known)["problem"] == "Shortcut"

    def test_the_exe_name_was_always_accepted(self):
        assert self.typed("Battle.net.exe")["problem"] == "None"


class TestAWholeLibraryEntryFollowsTheLibrary:
    """
    Review of overhaul item 25, on the real rule (FolderBlock.WithLibrary
    and Usable in Models/GameLibraries.cs). "All Epic games" is saved with
    each game's folder as it was; a game installed since is only in what
    the library has today. The entry covers both, never fewer than it
    saved, and a folder too broad to be meant is refused from either.
    """

    KEEP_WHOLE = TestAFolderEntryBlocksWhatIsInsideItsFolder.KEEP_WHOLE
    CRITICAL = TestAFolderEntryBlocksWhatIsInsideItsFolder.CRITICAL
    SAVED = ["C:\\Program Files\\Epic Games\\Fortnite"]
    NEW_GAME = "D:\\Epic\\RocketLeague"

    def rule(self, exe, saved, today=None, process="game"):
        from core.model_probe import probe
        request = {"cmd": "folder-block", "exe": exe, "process": process, "folders": saved,
                   "critical": self.CRITICAL, "keepWhole": self.KEEP_WHOLE, "neverInside": ["C:\\Windows"]}
        if today is not None:
            request["libraryToday"] = today
        return probe(request)

    def test_a_game_installed_since_is_missed_by_the_saved_folders_alone(self):
        """The failure: this is all the sweep had."""
        assert self.rule(self.NEW_GAME + "\\Binaries\\Win64\\RocketLeague.exe", self.SAVED)["blockedBy"] is None

    def test_a_game_installed_since_is_blocked_once_the_library_is_read_again(self):
        out = self.rule(self.NEW_GAME + "\\Binaries\\Win64\\RocketLeague.exe", self.SAVED,
                        today=self.SAVED + [self.NEW_GAME])
        assert out["blockedBy"] == self.NEW_GAME + "\\"
        assert out["usable"] == [self.SAVED[0] + "\\", self.NEW_GAME + "\\"], "each folder once"

    @pytest.mark.parametrize("today", [[], ["D:\\Epic\\RocketLeague"]])
    def test_what_the_entry_saved_is_never_dropped(self, today):
        """A launcher that could not be read, or a game it no longer lists, takes nothing away."""
        out = self.rule(self.SAVED[0] + "\\FortniteClient.exe", self.SAVED, today=today)
        assert out["blockedBy"] == self.SAVED[0] + "\\"

    @pytest.mark.parametrize("broad", [
        "C:\\", "D:", "C:\\Windows\\System32", "C:\\Program Files", "C:\\Users\\ada",
        "C:\\Users\\ada\\AppData", "Games\\Relative", "",
    ])
    def test_a_folder_too_broad_is_refused_from_the_library_as_from_the_settings(self, broad):
        out = self.rule("C:\\Windows\\System32\\notepad.exe", self.SAVED, today=[broad])
        assert out["blockedBy"] is None
        assert out["usable"] == [self.SAVED[0] + "\\"]

    def test_a_critical_process_in_a_folder_the_library_added_is_still_spared(self):
        today = self.SAVED + [self.NEW_GAME]
        assert self.rule(self.NEW_GAME + "\\explorer.exe", self.SAVED, today, process="explorer")["blockedBy"] is None
        assert self.rule(self.NEW_GAME + "\\FlowShield.exe", self.SAVED, today, process="FlowShield")["blockedBy"] is None



class TestPlansEditorsBehaveOneWay:
    """
    Overhaul item 29: Plans' four inline editors (a blocklist, the sleep
    window, a schedule, a template) share their rules. PlanEditors, run for
    real through ModelProbe.
    """

    @staticmethod
    def ask(request):
        from core.model_probe import probe
        return probe(request)

    # ---- the name field holds the blocklist's own name

    @pytest.mark.parametrize("typed,current,can", [
        ("School", "School", False),         # the name it already has
        ("  School  ", "School", False),     # spaces alone are not a change
        ("", "School", False),
        ("   ", "School", False),
        ("Weekend", "School", True),
        ("school", "School", True),          # a change of capitals is a rename
        ("x" * 60, "x" * 40, False),         # cut to the length cap, it is the same name
    ])
    def test_rename_waits_for_a_name_the_blocklist_does_not_have(self, typed, current, can):
        assert self.ask({"cmd": "plans-can-rename", "typed": typed, "current": current})["can"] is can

    # ---- New starts empty, Duplicate copies: each label is true

    def test_new_blocklist_is_empty_and_duplicate_is_a_copy(self):
        answer = self.ask({"cmd": "plans-new-blocklist", "apps": ["steam", "discord"], "sites": ["youtube.com"]})
        assert answer["new"] == {"name": "New blocklist", "apps": [], "sites": []}
        assert answer["duplicate"]["apps"] == ["steam", "discord"]
        assert answer["duplicate"]["sites"] == ["youtube.com"]
        assert answer["duplicate"]["name"] == "Default copy"
        assert answer["inUse"] == "Default", "neither is put in use (overhaul item 16)"

    # ---- a disabled Save always has its reason

    def test_save_schedule_says_why_it_is_disabled(self):
        def reason(has_template, days):
            return self.ask({"cmd": "plans-save-reason", "hasTemplate": has_template, "days": days,
                             "name": "x"})["schedule"]
        assert reason(True, 0) == "Pick at least one day"
        assert reason(False, 3) == "Make a template first"
        assert reason(False, 0) == "Make a template first"
        assert reason(True, 1) == ""

    @pytest.mark.parametrize("name,reason", [
        ("", "Give the template a name"),
        ("   ", "Give the template a name"),
        ("Homework", ""),
    ])
    def test_save_template_says_why_it_is_disabled(self, name, reason):
        answer = self.ask({"cmd": "plans-save-reason", "hasTemplate": True, "days": 1, "name": name})
        assert answer["template"] == reason

    def test_the_reasons_follow_the_house_style(self):
        answer = self.ask({"cmd": "plans-save-reason", "hasTemplate": True, "days": 0, "name": ""})
        for text in (answer["schedule"], answer["template"]):
            assert "!" not in text and not text.endswith(".")

    # ---- one inline editor at a time

    @pytest.mark.parametrize("opening,open_now,close", [
        ("Template", [], []),
        ("Template", ["Template"], []),                       # reopening on another row
        ("Template", ["Schedule"], ["Schedule"]),
        ("Blocklist", ["Sleep", "Schedule", "Template"], ["Sleep", "Schedule", "Template"]),
        ("Sleep", ["Blocklist"], ["Blocklist"]),
        ("Schedule", ["Schedule", "Blocklist"], ["Blocklist"]),
    ])
    def test_opening_an_editor_closes_every_other(self, opening, open_now, close):
        answer = self.ask({"cmd": "plans-editors-to-close", "opening": opening, "open": open_now})
        assert answer["close"] == close

    # ---- an opened editor is not cut off under its card's header

    @staticmethod
    def scroll(offset, viewport, card_top, editor_top, editor_height):
        from core.model_probe import probe
        return probe({"cmd": "plans-editor-scroll", "offset": offset, "viewport": viewport,
                      "cardTop": card_top, "editorTop": editor_top, "editorHeight": editor_height})["offset"]

    def test_a_tall_editor_under_the_header_keeps_the_header(self):
        # The blocklist editor: 900 tall in a 600 viewport, 60 under its card's top.
        assert self.scroll(0, 600, 0, 60, 900) == 0
        assert self.scroll(400, 600, 300, 360, 900) == 300, "the card's top, not the editor's first pixel"

    def test_a_tall_editor_far_down_its_card_shows_its_own_top(self):
        # Eight rows above it: the header cannot stay, the name field must.
        offset = self.scroll(0, 600, 0, 500, 900)
        assert offset == 488
        assert offset <= 500, "the editor's top is never above the view"

    def test_an_editor_that_fits_moves_the_page_as_little_as_possible(self):
        assert self.scroll(100, 600, 150, 200, 300) == 100, "already in view: the page stays put"
        assert self.scroll(0, 600, 500, 560, 300) == 260, "below the view: just far enough to show its end"
        assert self.scroll(700, 600, 500, 560, 300) == 500, "above the view: back to the card's top"

    def test_the_page_never_scrolls_above_its_top(self):
        assert self.scroll(0, 600, 0, 4, 2000) == 0
