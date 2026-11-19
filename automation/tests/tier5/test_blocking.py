# Split by tools/split_tests.py; edit this area directly after merge.
"""Tier 5: blocking."""

from __future__ import annotations
import json
import re
import shutil
import subprocess
import time
from pathlib import Path
import psutil
import pytest
from core.installed_apps import STEAM_INSTALLED
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from core import state_verifier as verify
from ._helpers import DESKTOP



# ============================== blocklist is not enumerated across threads

class TestBlocklistThreadSafety:
    """
    The watcher ran on a timer thread and enumerated the same List<BlockedApp>
    the UI thread adds to and removes from. An enumeration racing a mutation
    throws "Collection was modified" from inside a timer callback.
    """

    def test_the_watcher_uses_a_private_snapshot(self):
        source = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(
            encoding="utf-8")
        tick = source.split("private void Tick()")[1].split("\n    }")[0]

        assert "settings.BlockedApps" not in tick, (
            "Tick must not enumerate AppSettings.BlockedApps directly — the UI "
            "thread mutates that list"
        )
        assert "_targets" in tick, "Tick should read the snapshot rebuilt by UpdateSettings"

    def test_updating_settings_rebuilds_the_snapshot(self):
        source = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(
            encoding="utf-8")
        update = source.split("public void UpdateSettings")[1].split("\n    }")[0]
        assert "_targets" in update and "ToList()" in update, \
            "UpdateSettings must refresh the snapshot, or the blocklist goes stale"

    @pytest.mark.ui
    def test_rapid_blocklist_edits_do_not_destabilise_the_app(self, fresh_app):
        """Churn the list while the watcher is running and confirm it survives."""
        fresh_app.navigate_to_tab("Today")
        fresh_app.start_sprint()          # watcher now enumerating every 2s
        time.sleep(1.0)

        fresh_app.navigate_to_tab("Blocked Apps")
        for index in range(3):
            fresh_app.add_blocked_app(f"churn-{index}")
            time.sleep(0.4)
        for index in range(3):
            fresh_app.remove_blocked_app(f"churn-{index}")
            time.sleep(0.4)

        assert fresh_app.current_page_title() == "Plans", "the app fell over"
        assert fresh_app.blocked_app_names() == [], fresh_app.blocked_app_names()

        fresh_app.navigate_to_tab("Today")
        fresh_app.stop_sprint()
        assert "early" in fresh_app.session_state().lower()


# ================================= the blocked-app list updates on screen

class TestBlockedAppNotifies:
    """BlockCount changes while the list is visible; without INotifyPropertyChanged
    the "blocked N ×" label renders once and then never changes."""

    def test_blocked_app_raises_property_changed(self):
        source = (Path(DESKTOP_DIR) / "Models" / "AppSettings.cs").read_text(
            encoding="utf-8")
        assert "class BlockedApp : INotifyPropertyChanged" in source
        block = source.split("class BlockedApp")[1].split("public class")[0]
        assert "public int BlockCount" in block and "Raise()" in block, \
            "BlockCount must notify, or the count on screen goes stale"


# ============================ sleep blocking actually blocks

class TestSleepBlockingEnforces:
    """
    Inside the sleep window the watcher previously dropped to the Soft shield
    unless hard-kill mode was on, so a scheduled block only wrote a log line.
    Nobody is at the keyboard at 2am to be nudged.

    #197 widened this: the Firm floor used to be applied only when no sprint
    was running, so a Soft sprint through the night switched the nightly block
    off. The assertion now holds the floor itself rather than the one line that
    used to express it -- TestTheSleepWindowNeverDropsBelowFirm has the detail.
    """

    def test_sleep_window_closes_apps(self):
        source = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(
            encoding="utf-8")
        tick = source.split("private void Tick()")[1].split("\n    }")[0]
        assert re.search(r"if \(sleepActive[^)]*\) shield = ShieldLevel\.Firm;", tick), \
            "a scheduled sleep block must close apps, not merely nudge"


# ============ blocking Steam left steamwebhelper running (F8, #58)

class TestEveryProcessOfAnAppIsBlocked:
    """
    A blocklist entry held one process name, so blocking Steam closed steam.exe
    and left steamwebhelper (the store and chat windows) running.
    """

    @staticmethod
    def read(*parts) -> str:
        return (Path(DESKTOP_DIR).joinpath(*parts)).read_text(encoding="utf-8")

    def test_the_blocker_matches_every_process_of_an_entry(self):
        blocker = self.read("Services", "AppBlockerService.cs")
        assert "foreach (var processName in app.AllProcessNames) targets[processName] = app;" in blocker

    def test_old_single_process_entries_are_upgraded_on_load(self):
        vm = self.read("ViewModels", "BlockedAppsViewModel.cs")
        ctor = vm.split("public BlockedAppsViewModel(MainViewModel main)")[1].split("\n    }")[0]
        # Since F9 the top-up runs over every profile's list, not just the one
        # that happens to be active — a profile you switch to must not leak
        # through steamwebhelper either.
        assert "foreach (var profile in main.Settings.Profiles)" in ctor
        assert "UpgradeToFullSuggestions(profile.Apps)" in ctor
        assert ctor.index("UpgradeToFullSuggestions") < ctor.index("Apps = new ObservableCollection")

    def test_older_settings_files_still_load(self):
        model = self.read("Models", "AppSettings.cs")
        assert "public List<string> ExtraProcessNames { get; set; } = new();" in model

    @pytest.mark.ui
    @pytest.mark.skipif(not STEAM_INSTALLED, reason="the picker lists Steam only where it is installed")
    def test_a_firm_sprint_closes_steams_helper_too(self, fresh_app, tmp_path):
        import shutil
        import subprocess

        import psutil

        # A harmless stand-in: Windows' own ping, renamed to Steam's helper.
        helper = tmp_path / "steamwebhelper.exe"
        shutil.copy(Path(r"C:\Windows\System32\PING.EXE"), helper)
        proc = subprocess.Popen([str(helper), "-n", "600", "127.0.0.1"],
                                stdout=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            fresh_app.navigate_to_tab("Blocked Apps")
            fresh_app.set_text("AppSearchInput", "steam")
            time.sleep(0.6)
            fresh_app.click("PickApp_steam")
            time.sleep(0.8)

            fresh_app.navigate_to_tab("Today")
            fresh_app.select_shield("Firm")
            time.sleep(0.4)
            fresh_app.start_sprint()

            deadline = time.time() + 15
            while time.time() < deadline and psutil.pid_exists(proc.pid) and proc.poll() is None:
                time.sleep(0.5)
            assert proc.poll() is not None, "steamwebhelper kept running during a Firm sprint on Steam"
        finally:
            if proc.poll() is None:
                proc.kill()


class TestPerAppSwitchGuard:
    """
    The per-app on/off switch is a second way to edit the blocklist, so it must
    be disabled while a Sealed sprint holds the list shut — the same guard the
    Add box and Remove button already obey.
    """

    XAML = Path(DESKTOP_DIR) / "Views" / "BlockedAppsView.xaml"
    VM = Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs"

    def test_the_switch_binds_is_enabled_to_a_guard_property(self):
        xaml = self.XAML.read_text(encoding="utf-8")
        assert 'IsEnabled="{Binding DataContext.CanEditApps' in xaml, (
            "the switch must bind IsEnabled to a guard property on the viewmodel"
        )

    def test_the_guard_depends_on_the_sealed_state(self):
        vm = self.VM.read_text(encoding="utf-8")
        assert "CanEditApps => !IsSealed" in vm, (
            "CanEditApps must be false while a Sealed sprint is running"
        )
        assert "Raise(nameof(CanEditApps))" in vm, (
            "CanEditApps must notify when sprint state changes"
        )


class TestEnforcementBookkeepingIsForgottenWhenTheWindowCloses:
    """
    #196. _present and _closingAt were only cleared by BeginEnforcing and
    StopEnforcing, which a sprint calls. The sleep window has no such moment:
    Tick returns at the "nothing to enforce" guard, which sits above the
    per-tick cleanup, so a close deadline written at 05:59 survived to 22:00 the
    next night. The first sweep of the new window then found now >= deadline and
    went straight to KillAll -- no warning, no ten seconds to save -- and
    _present kept the sighting from counting as a distraction.
    """

    SERVICE = DESKTOP / "Services" / "AppBlockerService.cs"

    def _idle_guard(self, source: str) -> str:
        match = re.search(r"if \(!enforcing && !sleepActive\)(.*?)\n        \}", source, re.S)
        if match is None:
            # The shipped one-liner form.
            match = re.search(r"if \(!enforcing && !sleepActive\)([^\n]*)", source)
        assert match, "Tick's nothing-to-enforce guard was not found; update this regex"
        return match.group(1)

    def test_the_guard_clears_what_the_last_window_saw(self):
        guard = self._idle_guard(self.SERVICE.read_text(encoding="utf-8"))
        assert "_present.Clear()" in guard and "_closingAt.Clear()" in guard, (
            "a deadline left over from the last window kills the app on sight when "
            "the next one opens"
        )

    def test_the_pre_fix_guard_is_rejected(self):
        guard = self._idle_guard(
            "        var sleepActive = IsWithinSleepWindow(settings);\n"
            "        if (!enforcing && !sleepActive) return;\n"
        )
        assert "_closingAt.Clear()" not in guard

    def test_the_grace_period_is_still_what_it_promises(self):
        source = self.SERVICE.read_text(encoding="utf-8")
        assert "process.CloseMainWindow()" in source, "warn first"
        assert "now < deadline) continue" in source, "then wait out the grace period"
        grace = (DESKTOP / "Models" / "GracefulClose.cs").read_text(encoding="utf-8")
        assert "TimeSpan.FromSeconds(10)" in grace


class TestEmptyProfileForgetsEnforcementBookkeeping:
    """
    #269. During a sprint, switching to a profile with no enabled apps made
    Tick return before it forgot the old warning deadline and presence.
    Switching back after the grace period then killed a blocked app on its
    first sweep without a fresh warning.
    """

    SERVICE = DESKTOP / "Services" / "AppBlockerService.cs"

    def _empty_targets_branch(self, source: str) -> str:
        tick = source.split("private void Tick()", 1)
        assert len(tick) == 2, "AppBlockerService.Tick was not found; update this extraction"
        # Empty means no names and no folders to block by (overhaul item 25).
        head = re.search(r"if\s*\(\s*targets\.Count\s*==\s*0\s*&&\s*folderTargets\.Count\s*==\s*0\s*\)\s*", tick[1])
        assert head, "Tick's empty-targets return was not found; update this extraction"
        rest = tick[1][head.end():]
        if not rest.startswith("{"):
            return rest.split(";", 1)[0] + ";"          # the old one-line early return
        # Brace-match the block: it holds a nested lock (_gate) { ... }.
        depth = 0
        for i, ch in enumerate(rest):
            depth += ch == "{"
            depth -= ch == "}"
            if depth == 0:
                return rest[1:i]
        raise AssertionError("unbalanced braces after the empty-targets check")

    def test_empty_targets_clear_both_collections_under_the_lock(self):
        branch = self._empty_targets_branch(self.SERVICE.read_text(encoding="utf-8"))
        lock = re.search(r"lock\s*\(\s*_gate\s*\)\s*\{(?P<body>[^{}]*)\}", branch, re.S)
        assert lock, (
            "when the active profile has no enabled apps, Tick must clear its pending"
            " enforcement state under _gate before returning"
        )
        locked = lock.group("body")
        assert re.search(r"_present\s*\.\s*Clear\s*\(\s*\)", locked), (
            "an empty profile must forget which blocked apps were present"
        )
        assert re.search(r"_closingAt\s*\.\s*Clear\s*\(\s*\)", locked), (
            "an empty profile must forget old close deadlines so returning to it"
            " cannot kill an app without a fresh warning"
        )
        assert re.search(r"return\s*;", branch[lock.end():]), (
            "Tick must return after clearing pending enforcement state for an empty profile"
        )


class TestTheSleepWindowNeverDropsBelowFirm:
    """
    #197. The sleep window forced Firm only when no sprint was running
    ("sleepActive && !enforcing"), so starting a Soft sprint at 23:00 switched
    the nightly shield off for its whole length: blocked apps were noted and
    left running, which is strictly less enforcement than having no sprint at
    all. The floor belongs to the window, not to the sprint.
    """

    SERVICE = DESKTOP / "Services" / "AppBlockerService.cs"

    FLOOR = re.compile(r"if \(sleepActive[^)]*\) shield = ShieldLevel\.Firm;")

    def test_the_floor_does_not_depend_on_whether_a_sprint_is_running(self):
        source = self.SERVICE.read_text(encoding="utf-8")
        match = self.FLOOR.search(source)
        assert match, "the sleep window's Firm floor was not found; update this regex"
        assert "!enforcing" not in match.group(0), (
            "a Soft sprint must not be able to lower the nightly shield below Firm"
        )
        assert "shield < ShieldLevel.Firm" in match.group(0), (
            "raise a weaker shield to Firm and leave Firm and Sealed alone"
        )

    def test_the_pre_fix_line_is_rejected(self):
        match = self.FLOOR.search(
            "        if (sleepActive && !enforcing) shield = ShieldLevel.Firm;\n"
        )
        assert match and "!enforcing" in match.group(0)

    def test_soft_outside_the_window_still_only_nudges(self):
        source = self.SERVICE.read_text(encoding="utf-8")
        assert "var terminate = shield >= ShieldLevel.Firm || hardKill;" in source, (
            "Soft must still be notice-only when nothing else raises the floor"
        )


# ================================== blocklist profiles must not break anything

class TestBlocklistProfilesKeepTheirPromises:
    """
    F9 turned the one blocklist into a list of named ones. Four things had to
    survive that: a settings file written before profiles existed, Sealed's
    lock (now over the switcher as well as the list), enforcement reading one
    profile and not the union of all of them, and every `AutomationId` the
    suite already drives.
    """

    APP_SETTINGS = (DESKTOP_DIR / "Models" / "AppSettings.cs").read_text(encoding="utf-8")
    BLOCKER = (DESKTOP_DIR / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")
    BLOCKED_VM = (DESKTOP_DIR / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    TODAY_VM = (DESKTOP_DIR / "ViewModels" / "TodayViewModel.cs").read_text(encoding="utf-8")
    BLOCKED_XAML = (DESKTOP_DIR / "Views" / "BlockedAppsView.xaml").read_text(encoding="utf-8")
    TODAY_XAML = (DESKTOP_DIR / "Views" / "TodayView.xaml").read_text(encoding="utf-8")

    # ------------------------------------------ an old settings file still loads

    def test_the_old_settings_shape_still_has_a_home(self):
        """
        `BlockedApps` is the only blocklist a pre-F9 settings file has. It must
        still be a serialized property (not [JsonIgnore], not renamed), or every
        existing customer opens Basalt to an empty blocklist.
        """
        blocked = self.APP_SETTINGS.split("public List<BlockedApp> BlockedApps")[1].split("\n    }")[0]
        assert "set => _legacyBlockedApps = value;" in blocked
        declaration = self.APP_SETTINGS.split("public List<BlockedApp> BlockedApps")[0]
        assert not declaration.rstrip().endswith("[JsonIgnore]"), \
            "BlockedApps must stay serializable, or an old settings file has nowhere to land"

    def test_the_old_name_still_answers_with_the_list_in_use(self):
        """
        Everything written before F9 — the first run, the privacy export, the
        UI tests reading settings["BlockedApps"] — asks for BlockedApps and must
        get the profile actually being enforced.
        """
        blocked = self.APP_SETTINGS.split("public List<BlockedApp> BlockedApps")[1].split("\n    }")[0]
        assert "get => ActiveProfile.Apps;" in blocked

    def test_a_settings_file_with_no_profiles_is_migrated_not_emptied(self):
        ensure = self.APP_SETTINGS.split("public bool EnsureProfiles()")[1].split("\n    }")[0]
        assert "_legacyBlockedApps ?? new List<BlockedApp>()" in ensure, \
            "the pre-F9 list becomes the Default profile; it is never dropped"

    # ------------------------------------------------ Sealed locks the switcher

    def test_sealed_refuses_a_profile_switch_in_the_view_model(self):
        """
        Not by disabling the chips alone: UI Automation can still invoke a
        disabled or covered control (#134), so the refusal has to be in the
        view model, the same as the list's own Sealed guard.
        """
        switch = self.BLOCKED_VM.split("private void SelectProfile(BlocklistProfile? profile)")[1].split(
            "\n    }")[0]
        assert "if (IsSealed)" in switch
        assert "SetActiveProfile" in switch
        assert switch.index("if (IsSealed)") < switch.index("SetActiveProfile"), \
            "the Sealed check must come before the switch, not after it"

    def test_the_switcher_is_also_disabled_while_sealed(self):
        assert "public bool CanSwitchProfile => !IsSealed && !_main.IsLocked;" in self.BLOCKED_VM
        # #433: each blocklist's row on Plans is its own radio, inside the rows'
        # template, so it reaches the page's view model by name.
        assert 'IsEnabled="{Binding DataContext.CanSwitchProfile, ElementName=Root}"' in self.BLOCKED_XAML
        # #431: Today's switcher is the setup panel's blocklist dropdown.
        panel = (Path(DESKTOP_DIR) / "Views" / "SetupPanel.xaml").read_text(encoding="utf-8")
        assert 'IsEnabled="{Binding CanSwitchProfile}"' in panel

    def test_renaming_duplicating_and_deleting_are_sealed_too(self):
        """A Sealed sprint's blocklist cannot be renamed out from under it either."""
        guard = self.BLOCKED_VM.split("private bool GuardProfileEdit()")[1].split("\n    }")[0]
        assert "if (IsSealed)" in guard
        for command in ("RenameProfileCommand", "DuplicateProfileCommand", "DeleteProfileCommand"):
            line = self.BLOCKED_VM.split(f"{command} = new RelayCommand(")[1].split(";")[0]
            assert "CanEditProfiles" in line or "CanDeleteProfile" in line, \
                f"{command} must be refused while Sealed"
        assert "public bool CanEditProfiles => !IsSealed" in self.BLOCKED_VM
        assert "public bool CanDeleteProfile => CanEditProfiles" in self.BLOCKED_VM

    def test_a_resumed_sprint_comes_back_on_the_profile_it_started_with(self):
        """Otherwise a restart is a way round Sealed's lock (F3 + F9)."""
        assert "ActiveProfileId = S.ActiveProfile.Id," in self.TODAY_VM, \
            "the running sprint record must name the profile it is enforcing"
        resume = self.TODAY_VM.split("case SprintResume.Resume:")[1].split("break;")[0]
        assert "SetActiveProfile(saved.ActiveProfileId)" in resume

    # -------------------------------------- enforcement uses one profile only

    def test_the_blocker_enforces_the_active_profile_and_nothing_else(self):
        assert "_targets = settings.ActiveProfile.Apps.ToList();" in self.BLOCKER
        # The pre-sprint look reads one profile: the active one before Start
        # (F7), or a scheduled template's own list for its heads-up (F6),
        # which is the one that becomes active when the template starts.
        assert "RunningBlockedApps(settings.ActiveProfile);" in self.BLOCKER
        assert "foreach (var app in profile.Apps)" in self.BLOCKER
        assert "settings.Profiles" not in self.BLOCKER, \
            "the shield must never walk every profile — only the active one is enforced"

    def test_adds_and_removes_land_on_the_selected_profile_only(self):
        # The open blocklist, which is not always the one in use (overhaul item 16).
        assert "EditedApps.Add(app);" in self.BLOCKED_VM
        assert "EditedApps.RemoveAll(a =>" in self.BLOCKED_VM
        assert "_main.Settings.BlockedApps.Add(" not in self.BLOCKED_VM

    def test_today_says_which_blocklist_the_next_sprint_uses(self):
        assert 'AutomationProperties.AutomationId="TodayProfileCaption"' in self.TODAY_XAML
        assert '$"Blocking: {ActiveProfile.Name}"' in self.BLOCKED_VM

    # ------------------------------------------------ the existing ids survive

    @pytest.mark.parametrize("auto_id", [
        "NewAppNameInput", "AddAppButton", "BlockedAppsList", "BlockedAppsStatusText",
        "BlockedAppsEmptyText", "AppSearchInput", "AppSearchNotice", "AppPickerList",
        "RefreshProcessesButton",
    ])
    def test_every_blocked_apps_id_the_suite_drives_is_still_there(self, auto_id):
        assert f'AutomationProperties.AutomationId="{auto_id}"' in self.BLOCKED_XAML

    def test_the_per_row_ids_keep_their_shape(self):
        assert "StringFormat=RemoveApp_{0}" in self.BLOCKED_XAML
        assert "StringFormat=AppEnabledSwitch_{0}" in self.BLOCKED_XAML

    @pytest.mark.parametrize("auto_id", [
        "ProfileNameInput", "RenameProfileButton", "NewProfileButton",
        "DuplicateProfileButton", "DeleteProfileButton",
        "ConfirmDeleteProfileButton", "CancelDeleteProfileButton",
    ])
    def test_the_new_profile_controls_are_all_addressable(self, auto_id):
        assert f'AutomationProperties.AutomationId="{auto_id}"' in self.BLOCKED_XAML

    def test_the_new_ids_sit_on_controls_not_layout_panels(self):
        """#134: an id on a Border or a StackPanel is never surfaced."""
        for marker, control in (
            ('AutomationId="ProfileNameInput"', "TextBox"),
            ('AutomationId="NewProfileButton"', "Button"),
            ('AutomationId="DeleteProfileButton"', "Button"),
        ):
            before = self.BLOCKED_XAML.split(marker)[0]
            opening = before.rstrip().rsplit("<", 1)[-1].split()[0]
            assert opening == control, f"{marker} sits on <{opening}>, not <{control}>"


class TestQuickStartBringsOpenAppQuestionForward:
    """
    Issue #270: when a blocked app is already open, StartSprint shows F7's
    open-apps question and returns. Starting from the tray or global hotkey
    must bring that question into view instead of silently leaving it hidden.
    """

    WINDOW = Path(DESKTOP_DIR) / "MainWindow.xaml.cs"

    def source(self) -> str:
        return self.WINDOW.read_text(encoding="utf-8")

    def method(self, source: str, name: str) -> str:
        match = re.search(
            rf"\bprivate\s+(?:void|IntPtr)\s+{re.escape(name)}\s*\([^)]*\)\s*\{{",
            source,
        )
        assert match, f"MainWindow must define {name}() for issue #270 quick start handling"
        depth = 1
        for index in range(match.end(), len(source)):
            if source[index] == "{":
                depth += 1
            elif source[index] == "}":
                depth -= 1
                if depth == 0:
                    return source[match.end():index]
        assert False, f"could not find the end of MainWindow.{name}()"

    def test_the_tray_start_item_uses_quickstart(self):
        source = self.source()
        tray = self.method(source, "BuildTrayMenu")
        assert re.search(r"QuickStart\s*\(\s*\)", tray), \
            "the tray start item must use QuickStart() so F7's open-apps question is shown"

    def test_the_global_hotkey_uses_quickstart(self):
        source = self.source()
        hotkey = self.method(source, "WndProc")
        assert re.search(r"QuickStart\s*\(\s*\)", hotkey), \
            "the global hotkey must use QuickStart() so F7's open-apps question is shown"

    def test_quickstart_restores_and_selects_today_for_the_open_apps_question(self):
        source = self.source()
        quick_start = self.method(source, "QuickStart")
        assert re.search(r"StartCommand\s*\.\s*Execute\s*\(\s*null\s*\)", quick_start), \
            "QuickStart() must still execute Today.StartCommand"
        assert re.search(r"if\s*\([^)]*Today\.RunningAppsPanelVisible", quick_start), \
            "QuickStart() must detect when StartSprint shows F7's open-apps question"
        assert re.search(r"\.CurrentPage\s*=\s*AppPage\.Today", quick_start), \
            "QuickStart() must select Today when the open-apps question appears"
        assert re.search(r"\b(?:RestoreFromTray|BringToFront)\s*\(\s*\)", quick_start), \
            "QuickStart() must restore or bring the window forward for the open-apps question"


# ============================== #289 — a sweep that outlives its sprint

class TestBlockerSweepStopsWhenEnforcementEnds:
    """
    Tick copies IsEnforcing before it lists processes. A sprint ending
    (StopEnforcing) mid-sweep left that sweep closing apps during the break.
    Every close and kill must ask again, under the gate.
    """

    SOURCE = Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs"

    def _tick(self) -> str:
        source = self.SOURCE.read_text(encoding="utf-8")
        return source.split("private void Tick()", 1)[1].split("private ", 1)[0]

    def test_the_recheck_reads_enforcement_under_the_gate(self):
        source = self.SOURCE.read_text(encoding="utf-8")
        helper = source.split("private bool StillEnforcing()", 1)[1].split("private void Tick()", 1)[0]
        assert "lock (_gate)" in helper and "IsEnforcing" in helper
        assert "IsWithinSleepWindow" in helper, "the sleep window enforces without a sprint"

    def test_every_close_and_kill_is_preceded_by_the_recheck(self):
        tick = self._tick()
        for needle in ("KillAll(processes, shield);", "process.CloseMainWindow()"):
            for match in re.finditer(re.escape(needle), tick):
                before = tick[:match.start()]
                assert "StillEnforcing()" in before[-600:], (
                    f"{needle} must be preceded by a StillEnforcing() check (#289)")

    def test_the_sweep_rechecks_before_reporting_each_app(self):
        tick = self._tick()
        loop = tick.split("foreach (var (key, entry) in running)", 1)[1]
        assert "StillEnforcing()" in loop.split("bool firstSighting;", 1)[0]
class TestSealedToastNamesTheApp:
    """#324: removing or switching off a listed app mid-sprint names it in the refusal."""

    SOURCE = Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs"

    def _source(self):
        return self.SOURCE.read_text(encoding="utf-8")

    def _method(self, signature):
        return self._source().split(signature, 1)[1].split("\n    }", 1)[0]

    def test_the_named_and_general_sentences(self):
        helper = self._method("public static string SealedToast(")
        assert '$"{appName} and other blocklisted apps are sealed until this sprint ends."' in helper
        assert '"The blocklist is sealed until this sprint ends."' in helper
        assert "string.IsNullOrWhiteSpace(appName)" in helper, "no name falls back to the general sentence"

    @pytest.mark.parametrize("signature", [
        "private void RemoveApp(BlockedApp? app)",
        "public void ToggleApp(BlockedApp? app)",
    ])
    def test_listed_app_actions_pass_its_name(self, signature):
        assert "_main.Toast(SealedToast(app.DisplayName));" in self._method(signature)

    def test_every_sealed_refusal_goes_through_the_helper(self):
        source = self._source()
        assert source.count("sealed until this sprint ends") == 2, "only the helper's two sentences"
        assert source.count("_main.Toast(SealedToast(") == 6


@pytest.mark.ui
class TestBlockedAppsListKeepsItsViewport:
    """#377: profiles and websites consumed the default card's entire height.

    All five apps were saved, but the zero-height list exposed one stale UIA
    row and customers could not reach any of the apps they had added.
    """

    @pytest.mark.parametrize("compact", [False, True], ids=["default", "compact"])
    def test_the_fifth_app_can_be_seen_and_removed(self, fresh_app, compact):
        if compact:
            import ctypes

            scale = ctypes.windll.user32.GetDpiForWindow(fresh_app.window.handle) / 96
            fresh_app.window.wrapper_object().iface_transform.Resize(800 * scale, 540 * scale)
        fresh_app.navigate_to_tab("Blocked Apps")
        expected = {f"limit-probe-{index}" for index in range(5)}
        for process in sorted(expected):
            assert fresh_app.add_blocked_app(process), f"Add disabled for {process}"

        def saved_apps():
            return {app["ProcessName"] for app in verify.read_settings()["BlockedApps"]}

        assert saved_apps() == expected, "every distinct blocked app must be persisted"
        bounds = fresh_app.element("BlockedAppsList").rectangle()
        assert bounds.height() > 0 and bounds.width() > 0, "the blocked-app list has no viewport"
        assert len(fresh_app.blocked_app_names()) == 5

        # Since Plans (#433) the page is the one thing that scrolls; the
        # blocklist is open in it, and has no scroll of its own.
        scroll = fresh_app.element("PlansPageScroll").iface_scroll
        last_id = "RemoveApp_limit-probe-4"

        def reveal_last_app():
            button = fresh_app.element(last_id)
            if not scroll.CurrentVerticallyScrollable:
                assert fresh_app._is_on_screen(button), "nothing scrolls, yet the fifth row is clipped"
                return button
            # The picker can follow the apps when stacked, so the last app is
            # reached before the bottom of the whole page.
            for percent in range(0, 101, 5):
                scroll.SetScrollPercent(-1, percent)
                button = fresh_app.element(last_id)
                if fresh_app._is_on_screen(button):
                    return button
                time.sleep(0.1)
            pytest.fail("the fifth row is still clipped after scrolling")

        button = reveal_last_app()

        # Wheel input over a row must scroll back up the page, too. An inner
        # ListBox ScrollViewer can swallow it even when it cannot scroll. On
        # Plans (#433) the blocklist's name field is what sits above its apps
        # (Add by name moved below them).
        from pywinauto import mouse

        centre = button.rectangle().mid_point()
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline and not fresh_app._is_on_screen(fresh_app.element("ProfileNameInput")):
            mouse.scroll(coords=(centre.x, centre.y), wheel_dist=1)
        assert fresh_app._is_on_screen(fresh_app.element("ProfileNameInput")), "wheel input is trapped in the app list"

        button = reveal_last_app()
        # A real click proves reachability; Invoke can act on a clipped control.
        button.click_input()

        deadline = time.monotonic() + 5
        while time.monotonic() < deadline and saved_apps() != expected - {"limit-probe-4"}:
            time.sleep(0.1)
        assert saved_apps() == expected - {"limit-probe-4"}


class TestEditingABlocklistDoesNotPutItInUse:
    """
    Overhaul item 16. Two blocklists, "School" in use; pressing Edit (or Add
    an app) on "Weekend" to tidy it called SelectProfile, so the next sprint,
    or the one already running at Soft or Firm, enforced "Weekend" with a log
    line and no message. Opening a blocklist now changes what the page edits
    and nothing else; the list in use changes only through the row's radio or
    Use for sprints in the open blocklist.
    """

    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    XAML = (Path(DESKTOP_DIR) / "Views" / "BlockedAppsView.xaml").read_text(encoding="utf-8")

    def body(self, signature: str) -> str:
        return self.VM.split(signature, 1)[1].split("\n    }", 1)[0]

    @pytest.mark.parametrize("signature", [
        "private void EditProfile(BlocklistRow? row, EditorFocus focus)",
        "private void OpenForEditing(BlocklistProfile profile, EditorFocus focus)",
        "private void NewProfile(string? name)",
        "private void DuplicateEditedProfile()",
        "private void DoneEditing()",
    ])
    def test_opening_a_blocklist_never_switches_the_one_in_use(self, signature):
        body = self.body(signature)
        assert "SetActiveProfile" not in body
        assert "SelectProfile(" not in body

    def test_only_an_explicit_choice_changes_the_blocklist_in_use(self):
        # One call in the whole view model, inside SelectProfile, which only
        # the rows' radio and Use for sprints reach.
        assert self.VM.count("SetActiveProfile(") == 1
        assert "SetActiveProfile(" in self.body("private void SelectProfile(BlocklistProfile? profile)")
        callers = [line.strip() for line in self.VM.splitlines()
                   if "SelectProfile(" in line and "private void SelectProfile" not in line]
        assert len(callers) == 2, callers
        assert any(line.startswith("SelectProfileCommand = new RelayCommand(") for line in callers)
        assert any(line.startswith("UseEditedProfileCommand = new RelayCommand(") for line in callers)

    def test_edits_land_on_the_open_blocklist(self):
        assert "private List<BlockedApp> EditedApps => EditedProfile.Apps;" in self.VM
        assert "BlocklistProfile.EditedOf(_main.Settings.Profiles, _editedProfile, ActiveProfile)" in self.VM
        assert "_main.Settings.RenameProfile(EditedProfile.Id, ProfileNameText)" in self.VM
        assert "_main.Settings.RemoveProfile(EditedProfile.Id)" in self.VM

    def test_the_open_blocklist_says_whether_sprints_use_it(self):
        assert 'AutomationProperties.AutomationId="EditedBlocklistUseText"' in self.XAML
        assert 'AutomationProperties.AutomationId="UseEditedBlocklistButton"' in self.XAML
        assert 'Command="{Binding UseEditedProfileCommand}"' in self.XAML
        assert "() => CanSwitchProfile && !EditedIsInUse" in self.VM, \
            "Use for sprints is refused while Sealed or locked, like the radio"

    def test_deleting_the_blocklist_in_use_says_which_one_takes_over(self):
        delete = self.body("private void DeleteEditedProfile()")
        assert 'Sprints now use \\"{ActiveProfile.Name}\\".' in delete

    def test_another_blocklist_cannot_be_opened_while_sealed(self):
        edit = self.body("private void EditProfile(BlocklistRow? row, EditorFocus focus)")
        assert "if (!row.IsActive && !GuardProfileEdit()) return;" in edit


class TestThePickerNeverGivesAFalseReason:
    """
    Overhaul item 19. Add by name told someone typing "code" that it was "a
    protected system process", the search said "No app called X found" while
    the first scan of the PC was still running, and any text at all was
    stored as an app. The rules are in Models/AppPicker.cs (tier 1 runs
    them); this pins that the page uses them.
    """

    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    PICKER = (Path(DESKTOP_DIR) / "Models" / "AppPicker.cs").read_text(encoding="utf-8")
    BLOCKER = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")

    @staticmethod
    def names(source: str, declaration: str) -> set[str]:
        block = source.split(declaration, 1)[1].split("};", 1)[0]
        return set(re.findall(r'"([a-z0-9]+)"', block))

    def test_the_untrue_sentence_is_gone(self):
        assert "protected system process" not in self.VM
        assert "can't be blocked" not in self.VM

    def test_add_by_name_checks_the_text_and_then_gives_the_real_reason(self):
        add = self.VM.split("private void AddApp()", 1)[1].split("\n    }", 1)[0]
        assert "AppPicker.CheckTypedName(raw, IsKnownProgram)" in add
        assert "AppPicker.KindOfProtected(processName, IsProtected)" in add
        assert "_main.Toast(AppPicker.ProtectedReason(processName, kind));" in add
        assert add.index("CheckTypedName") < add.index("AddProcesses("), "refused before anything is stored"

    def test_the_search_knows_whether_the_first_scan_has_finished(self):
        apply_filter = self.VM.split("private void ApplyFilter()", 1)[1].split("\n    }", 1)[0]
        assert "AppPicker.SearchNotice(" in apply_filter and "_firstScanFinished" in apply_filter
        refresh = self.VM.split("private void RefreshPicker()", 1)[1].split("\n    }", 1)[0]
        assert refresh.index("_allEntries = merged;") < refresh.index("_firstScanFinished = true;") \
            < refresh.index("ApplyFilter();"), "set on the UI thread, with the results, before the notice is rebuilt"

    def test_every_named_developer_tool_and_terminal_is_one_the_blocker_spares(self):
        critical = self.names(self.BLOCKER, "CriticalProcesses = new(StringComparer.OrdinalIgnoreCase)")
        tools = self.names(self.PICKER, "DeveloperTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase)")
        terminals = self.names(self.PICKER, "Terminals = new HashSet<string>(StringComparer.OrdinalIgnoreCase)")
        assert tools and terminals
        assert tools <= critical, tools - critical
        assert terminals <= critical, terminals - critical
        assert {"code", "python"} <= tools


class TestTheShieldOnlySaysClosedWhenItIs:
    """
    Overhaul item 5. KillAll swallowed "access denied" on an app running as
    administrator and the sweep went on to Report(... Closed ...), so every
    twelve seconds Basalt said "closed by the shield" about an app that was
    still open, and the summary listed it as closed. The verdict is the pure
    rule tier 1 runs; this pins that the blocker asks it and obeys it.
    """

    BLOCKER = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")
    MAIN_VM = (Path(DESKTOP_DIR) / "ViewModels" / "MainViewModel.cs").read_text(encoding="utf-8")
    TODAY_VM = (Path(DESKTOP_DIR) / "ViewModels" / "TodayViewModel.cs").read_text(encoding="utf-8")

    def tick(self) -> str:
        return self.BLOCKER.split("private void Tick()", 1)[1].split("\n    [DllImport", 1)[0]

    def close_now(self) -> str:
        return self.BLOCKER.split("private bool CloseNow(", 1)[1].split("\n    }", 1)[0]

    def test_the_sweep_never_reports_closed_straight_after_a_kill(self):
        tick = self.tick()
        assert "KillAll(" not in tick, "every close goes through CloseNow, which checks what happened"
        assert tick.count("CloseNow(") == 2, "hard kill, and the end of the grace period"
        closed_reports = [line.strip() for line in tick.splitlines() if "BlockOutcome.Closed" in line]
        assert closed_reports == [
            "Report(pending.App, pending.Display, new List<Process>(), pending.Shield, BlockOutcome.Closed,"
        ], "the only closed report in the sweep is for an app that has gone"

    def test_the_verdict_comes_from_whether_the_processes_are_gone(self):
        body = self.close_now()
        assert "CloseAttempt.Decide(denied, stillRunning, attempts, alreadyReported)" in body
        closed = body.split("case CloseVerdict.Closed:", 1)[1].split("case CloseVerdict.Wait:", 1)[0]
        assert "BlockOutcome.Closed" in closed
        assert body.count("BlockOutcome.Closed") == 1, "closed is reported under the Closed verdict only"
        kill = self.BLOCKER.split("KillAll(List<Process> processes, ShieldLevel shield, bool quiet)", 1)[1].split(
            "\n    }", 1)[0]
        assert "gone = process.HasExited;" in kill
        assert "refused.Add(process);" in kill, "a refused kill is remembered, not swallowed"

    def test_could_not_close_is_said_once_per_sprint_and_retried_quietly(self):
        body = self.close_now()
        failed = body.split("case CloseVerdict.CouldNotClose:", 1)[1].split("default:", 1)[0]
        assert "_couldNotClose.Add(key);" in failed
        assert "BlockOutcome.CouldNotClose" in failed
        quiet = body.split("default:", 1)[1]
        assert "Report(" not in quiet and "Log." not in quiet
        assert "KillAll(processes, shield, quiet: alreadyReported)" in body
        for method in ("public void BeginEnforcing(ShieldLevel shield)", "public void StopEnforcing()"):
            assert "_couldNotClose.Clear();" in self.BLOCKER.split(method, 1)[1].split("\n    }", 1)[0]
        cleanup = self.tick().split("_present.IntersectWith(running.Keys);", 1)[1]
        assert "_couldNotClose" not in cleanup, "once per sprint: not forgotten when the app goes away"

    def test_the_customer_is_told_and_the_summary_is_corrected(self):
        handler = self.MAIN_VM.split("private void OnBlocked(object? sender, BlockEvent e)", 1)[1].split(
            "\n    }", 1)[0]
        assert "BlockOutcome.CouldNotClose => CloseAttempt.Message(e.DisplayName)," in handler
        assert "Today.RecordCouldNotClose(" in handler
        record = self.TODAY_VM.split("public void RecordCouldNotClose(string name)", 1)[1].split("\n    }", 1)[0]
        assert "_stoppedThisSprint.RecordCouldNotClose(name)" in record
        assert "_closedThisSprint--" in record, "the saved session's apps-closed count is not inflated either"

    def test_soft_logs_a_blocked_app_when_it_appears_not_every_sweep(self):
        tick = self.tick()
        soft = tick.split("if (!terminate)\n", 1)[1].split("continue;", 1)[0]
        assert soft.index("if (firstSighting)") < soft.index('Log.Info($"nudged blocked app'), \
            "the Soft line was written every two seconds for every open blocked app"


class TestGamesAreBlockedByTheFolderTheyRunFrom:
    """
    Overhaul item 25. A blocklist entry matched by exe name only, so a game
    started from Steam or Epic under a name nobody had typed ran through a
    sprint, and the picker listed no Steam or Epic games (AppCatalog reads
    shortcuts and the uninstall list, where launcher games are not). Entries
    can now block by install folder. The rule and the parsers run in tier 1;
    this pins the settings file's compatibility and the blocker's restraint.
    """

    BLOCKER = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")
    PATHS = (Path(DESKTOP_DIR) / "Services" / "ProcessPaths.cs").read_text(encoding="utf-8")
    LIBRARIES = (Path(DESKTOP_DIR) / "Services" / "GameLibraryService.cs").read_text(encoding="utf-8")
    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    SETTINGS = (Path(DESKTOP_DIR) / "Models" / "AppSettings.cs").read_text(encoding="utf-8")

    # ------------------------------------------- the settings file

    OLD_FILE = {
        # As written before folder entries existed: no Folders, no Library.
        "Profiles": [{
            "Id": "a", "Name": "Default", "Sites": ["youtube.com"],
            "Apps": [
                {"Name": "Steam", "ProcessName": "steam", "ExtraProcessNames": ["steamwebhelper"],
                 "IconPath": None, "IsEnabled": True, "BlockCount": 4, "AddedUtc": "2026-09-01T10:00:00Z"},
                {"Name": "", "ProcessName": "discord", "IsEnabled": False},
            ],
        }],
        "ActiveProfileId": "a",
    }

    def test_a_settings_file_without_the_new_fields_still_loads(self):
        from core.model_probe import probe
        out = probe({"cmd": "folder-entry-settings", "settings": self.OLD_FILE})
        steam, discord = out["apps"]
        assert steam["name"] == "Steam" and steam["processes"] == ["steam", "steamwebhelper"]
        assert discord["name"] == "discord" and discord["processes"] == ["discord"]
        for app in (steam, discord):
            assert app["isFolderEntry"] is False and app["folders"] == [] and app["library"] is None
        assert steam["summary"] == "steam.exe, steamwebhelper.exe", "an ordinary app reads as it always did"
        saved = out["saved"]["Profiles"][0]
        assert [a["ProcessName"] for a in saved["Apps"]] == ["steam", "discord"]
        assert saved["Apps"][0]["BlockCount"] == 4 and saved["Apps"][1]["IsEnabled"] is False
        assert saved["Sites"] == ["youtube.com"]

    def test_the_new_fields_are_optional_and_never_null(self):
        assert "set => _folders = value ?? new List<string>();" in self.SETTINGS
        assert "public string? Library { get; set; }" in self.SETTINGS
        copy = self.SETTINGS.split("public BlockedApp Copy() => new()", 1)[1].split("};", 1)[0]
        assert "Folders = new List<string>(Folders)," in copy and "Library = Library," in copy

    def test_a_folder_entry_blocks_nothing_by_name(self):
        """Its key ("steam:730") sits in ProcessName; it must never be taken for a process to close."""
        names = self.SETTINGS.split("public IEnumerable<string> AllProcessNames =>", 1)[1].split(";", 1)[0]
        assert names.strip().startswith("IsFolderEntry\n            ? Enumerable.Empty<string>()")

    # ------------------------------------------------ the blocker

    def folder_target(self) -> str:
        return self.BLOCKER.split("private (BlockedApp App, string Display)? FolderTarget(", 1)[1].split(
            "\n    }", 1)[0]

    def test_critical_processes_and_basalt_itself_are_spared_whatever_folder_they_are_in(self):
        body = self.folder_target()
        spared = "if (processId == Environment.ProcessId || CriticalProcesses.Contains(processName)) return null;"
        assert spared in body
        assert body.index(spared) < body.index("_paths.PathOf(processId)"), "spared before anything is looked up"
        assert "FolderBlock.TargetFor(processName, path, folders, CriticalProcesses.Contains)" in body
        tick = self.BLOCKER.split("private void Tick()", 1)[1].split("\n    [DllImport", 1)[0]
        sweep = tick.split("foreach (var process in SafeGetProcesses())", 1)[1]
        assert sweep.index("if (CriticalProcesses.Contains(name)) continue;") < sweep.index("FolderTarget(")

    def test_a_folder_too_broad_to_be_meant_never_reaches_the_sweep(self):
        targets = self.BLOCKER.split("FolderTargets(IEnumerable<BlockedApp> apps)", 1)[1].split("\n    }", 1)[0]
        assert "foreach (var folder in FolderBlock.Usable(blockedBy, GameLibraryService.KeepWhole," in targets
        assert targets.count("folders.Add(") == 1, "every folder that reaches the sweep came through Usable"
        assert "if (!app.IsEnabled || !app.IsFolderEntry) continue;" in targets
        for folder in ("SpecialFolder.Windows", "SpecialFolder.ProgramFiles)", "SpecialFolder.ProgramFilesX86",
                       "SpecialFolder.UserProfile", "AppContext.BaseDirectory"):
            assert folder in self.LIBRARIES.split("KeepWhole { get; }", 1)[1].split(".Where(", 1)[0], folder

    def test_folder_entries_go_through_the_same_sweep_as_any_other(self):
        """Soft notices, Firm and Sealed close, hard kill: one loop, no second path for games."""
        tick = self.BLOCKER.split("private void Tick()", 1)[1].split("\n    [DllImport", 1)[0]
        assert "else if (FolderTarget(folderTargets, name, process.Id) is { } byFolder) (app, display) = byFolder;" in tick
        assert "running[display] = entry;" in tick, "grouped and counted under the game's name"
        assert tick.count("foreach (var (key, entry) in running)") == 1
        assert "if (targets.Count == 0 && folderTargets.Count == 0)" in tick
        for method in ("public IReadOnlyList<string> RunningBlockedApps(BlocklistProfile profile)",
                       "public int AskToClose(string displayName, AppSettings settings)",
                       "private void ReportForeground("):
            assert "FolderTarget(folderTargets, name," in self.BLOCKER.split(method, 1)[1].split("\n    }", 1)[0], method

    # --------------------------------------------- staying timid

    def test_a_path_is_read_with_the_least_right_there_is(self):
        assert "private const uint QueryLimitedInformation = 0x1000;" in self.PATHS
        assert self.PATHS.count("OpenProcess(") == 2, "the declaration and one call"
        assert "OpenProcess(QueryLimitedInformation, false, processId)" in self.PATHS
        for forbidden in ("ReadProcessMemory", "WriteProcessMemory", "CreateRemoteThread", "TerminateProcess",
                          "SetWindowsHookEx", "PROCESS_ALL_ACCESS", "0x1F0FFF", "AdjustTokenPrivileges",
                          "SeDebugPrivilege"):
            assert forbidden not in self.PATHS, forbidden
        assert "known.Created == created" in self.PATHS, "remembered by process id and creation time"

    def test_finding_games_needs_no_admin_rights_and_no_network(self):
        source = self.LIBRARIES
        assert "Registry.CurrentUser.OpenSubKey(@\"Software\\Valve\\Steam\")" in source
        assert "Registry.LocalMachine" not in source
        assert '"Epic", "EpicGamesLauncher", "Data", "Manifests"' in source
        for forbidden in ("HttpClient", "WebRequest", "Process.Start", "runas", "File.Write", "File.Delete",
                          "SetValue(", "CreateSubKey"):
            assert forbidden not in source, f"reading libraries must never {forbidden}"

    # ------------------------------------------------- the picker

    def test_the_picker_lists_games_and_adds_them_by_folder(self):
        refresh = self.VM.split("private void RefreshPicker()", 1)[1].split("\n    }", 1)[0]
        assert "merged.AddRange(GameLibraries.PickerEntries(games));" in refresh
        assert "entry.IsFolderEntry ? AddFolderEntry(entry) : AddProcesses(" in self.VM
        add = self.VM.split("private bool AddFolderEntry(PickerEntry entry)", 1)[1].split("\n    }", 1)[0]
        assert "UsableFolders(entry.Folders)" in add
        assert "EditedApps.Add(app);" in add, "on the open blocklist, like any other app"
        on_list = self.VM.split("private bool IsOnList(PickerEntry entry) =>", 1)[1].split(";", 1)[0]
        assert "entry.IsFolderEntry" in on_list, \
            "an entry with no process names must not read as already added"

    def test_a_running_sprints_list_is_not_changed_under_it(self):
        follow = self.VM.split("private void FollowGameLibraries(GameLibraryScan scan)", 1)[1].split("\n    }", 1)[0]
        assert follow.strip().startswith("{\n        if (_main.IsSprintRunning) return;")
        assert "if (now.Count == 0 ||" in follow, "a launcher not found this time leaves the entry as it was"


class TestAProgramWithADottedNameIsNotCalledAWebsite:
    """
    Review of overhaul item 19. Add by name refused anything ending in .net,
    .io, .gg and the like as "a website, not a program", before it looked at
    the suggestions. Battle.net's process is Battle.net.exe and it is in the
    suggestions under that name, so typing "battle.net" (which had worked
    before the check existed) got a false reason. The rule is in tier 1; this
    pins that the page tells it which names are programs.
    """

    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    PICKER = (Path(DESKTOP_DIR) / "Models" / "AppPicker.cs").read_text(encoding="utf-8")
    SUGGESTIONS = json.loads((Path(DESKTOP_DIR) / "Data" / "app_suggestions.json").read_text(encoding="utf-8"))

    def test_the_suggestions_hold_a_process_that_ends_like_a_web_address(self):
        """The case this protects: without it the test below would pin nothing real."""
        endings = re.findall(r'"(\.[a-z]+)"', self.PICKER.split("WebsiteEndings =", 1)[1].split("};", 1)[0])
        assert ".net" in endings
        processes = [p for group in self.SUGGESTIONS["groups"] for app in group["apps"] for p in app["processes"]]
        assert "Battle.net" in processes
        assert any(p.lower().endswith(tuple(endings)) for p in processes)

    def test_add_by_name_asks_the_suggestions_and_the_running_processes(self):
        add = self.VM.split("private void AddApp()", 1)[1].split("\n    }", 1)[0]
        assert "AppPicker.CheckTypedName(raw, IsKnownProgram)" in add
        known = self.VM.split("private static bool IsKnownProgram(string name)", 1)[1].split("\n    }", 1)[0]
        assert "AppPicker.SuggestionFor(name, IsProtected) is not null" in known
        assert "Process.GetProcessesByName(name)" in known
        assert "process.Dispose();" in known, "the handles it opened are given back"

    def test_the_website_refusal_gives_way_to_a_known_program(self):
        check = self.PICKER.split("CheckTypedName(", 1)[1].split("\n    }", 1)[0]
        website = check.split("WebsiteEndings.Any(", 1)[1].split("return (TypedNameProblem.Website", 1)[0]
        assert "!(isKnownProgram?.Invoke(name) ?? false)" in website


class TestThePageFollowsTheBlocklistInUseWhenNoneIsOpen:
    """
    Review of overhaul item 16. With no blocklist open the page stands for
    the one sprints use, but choosing another on Today or by a row's radio
    refreshed the names and left the page's apps as the old list's. The
    welcome, opened again from Settings, then read "already blocked" off the
    old list and added beside it; and with another blocklist left open in the
    editor it added there, so the sprint it started blocked none of it.
    """

    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    FIRST_RUN = (Path(DESKTOP_DIR) / "ViewModels" / "FirstRunViewModel.cs").read_text(encoding="utf-8")

    def body(self, source: str, signature: str) -> str:
        return source.split(signature, 1)[1].split("\n    }", 1)[0]

    def test_choosing_a_blocklist_reloads_the_apps_unless_one_is_open(self):
        select = self.body(self.VM, "private void SelectProfile(BlocklistProfile? profile)")
        assert select.index("var shown = EditedProfile;") < select.index("SetActiveProfile(profile.Id)")
        after = select.split("_main.SaveSettings();", 1)[1]
        assert "if (ReferenceEquals(shown, EditedProfile))" in after
        kept, changed = after.split("else", 1)
        assert "ReloadEditedProfile();" not in kept, "the open blocklist stays the open one"
        assert "ReloadEditedProfile();" in changed, "the page's apps follow the blocklist in use"

    def test_the_reload_rebuilds_the_apps_from_the_edited_list(self):
        reload = self.body(self.VM, "private void ReloadEditedProfile()")
        assert "Apps.Clear();" in reload and "foreach (var app in EditedApps) Apps.Add(app);" in reload

    def test_the_welcome_reads_and_adds_to_the_blocklist_in_use(self):
        assert "public void ShowBlocklistInUse() => DoneEditing();" in self.VM
        done = self.body(self.VM, "private void DoneEditing()")
        assert "_editedProfile = null;" in done and "ReloadEditedProfile();" in done
        show = self.body(self.FIRST_RUN, "public void Show()")
        assert show.index("_main.BlockedApps.ShowBlocklistInUse();") < show.index("LoadApps(new());"), \
            "before any row asks whether its app is already blocked"
        assert "_main.BlockedApps.IsBlocked(entry)" in self.FIRST_RUN
        assert "_main.BlockedApps.AddEntry(row.Entry);" in self.FIRST_RUN


class TestAnAppThatWouldNotCloseIsNotAnnouncedAsClosingAgain:
    """
    Review of overhaul item 5. An app running as administrator refuses the
    close and is reported once as "could not be closed". Closed by its owner
    and opened again in the same sprint, it was a first sighting once more:
    the shield said "closing in 10 seconds", sent the Windows notification
    and counted it as closed, and the quiet retry that followed never took
    that back, so the summary read "closed once, could not be closed" about
    an app Basalt never closed. The second sighting is now counted as
    noticed, which is all the shield did.
    """

    BLOCKER = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")
    MAIN_VM = (Path(DESKTOP_DIR) / "ViewModels" / "MainViewModel.cs").read_text(encoding="utf-8")

    def warning(self) -> str:
        tick = self.BLOCKER.split("private void Tick()", 1)[1].split("\n    [DllImport", 1)[0]
        return tick.split("if (!alreadyClosing)", 1)[1].split("if (now < deadline) continue;", 1)[0]

    def test_the_warning_is_not_given_about_an_app_known_to_refuse(self):
        warning = self.warning()
        assert "if (firstSighting) Report(app, key, processes, shield, BlockOutcome.Closing, counts: true);" \
            not in warning, "the pre-fix line: every first sighting was announced as closing"
        reports = [line.strip() for line in warning.splitlines() if "Report(" in line]
        assert reports == ["if (firstSighting) Report(app, key, processes, shield, sighting, counts: true);"], \
            "one report, on the first sighting only, and still counted as a distraction"
        assert "var sighting = quiet ? BlockOutcome.Noted : BlockOutcome.Closing;" in warning
        assert warning.index("var sighting =") < warning.index(reports[0])

    def test_quiet_means_could_not_close_was_already_said_this_sprint(self):
        tick = self.BLOCKER.split("private void Tick()", 1)[1].split("\n    [DllImport", 1)[0]
        assert "quiet = _couldNotClose.Contains(key);" in tick

    def test_a_noted_sighting_is_not_counted_or_announced_as_a_close(self):
        report = self.BLOCKER.split("private void Report(BlockedApp app, string display,", 1)[1].split(
            "\n    }", 1)[0]
        assert "Terminated: outcome != BlockOutcome.Noted," in report
        handler = self.MAIN_VM.split("private void OnBlocked(object? sender, BlockEvent e)", 1)[1].split(
            "\n    }", 1)[0]
        assert "Today.RecordBlock(e.Terminated," in handler
        assert "_ => GracefulClose.Noted(e.DisplayName)," in handler
        assert "if (e.Outcome == BlockOutcome.Closing)" in handler, "only a real warning goes to Windows"


class TestAWholeLibraryEntryCoversGamesInstalledSinceBasaltStarted:
    """
    Review of overhaul item 25. "All Epic games" is saved with each game's
    own folder, and those folders were only read again when Basalt started.
    Basalt runs for days, so a game installed since was in none of them and
    ran through every sprint until the next restart, under an entry the
    picker describes as "Every game the Epic Games Launcher has installed".
    The same went for a Steam library added on a second drive. The blocker
    now reads the libraries again when enforcement begins and while it
    lasts, and adds what it finds to what the entry saved.
    """

    BLOCKER = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")
    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")

    def body(self, signature: str) -> str:
        return self.BLOCKER.split(signature, 1)[1].split("\n    }", 1)[0]

    def test_the_page_alone_reads_the_libraries_only_once(self):
        """Why the blocker has to: the page's scan runs from its constructor and nowhere else."""
        assert self.VM.count("RefreshPicker();") == 1
        assert self.VM.count("GameLibraryService.Discover()") == 1

    def test_a_library_entry_is_matched_on_its_saved_folders_and_todays(self):
        targets = self.body("FolderTargets(IEnumerable<BlockedApp> apps)")
        assert "var libraries = _libraries;" in targets
        assert ": FolderBlock.WithLibrary(app.Folders, libraries.FoldersOf(app.Library));" in targets
        assert "string.IsNullOrEmpty(app.Library)\n                ? app.Folders" in targets, \
            "a single game's entry is its own folder and nothing more"

    def test_the_libraries_are_read_again_when_enforcement_begins_and_while_it_lasts(self):
        tick = self.BLOCKER.split("private void Tick()", 1)[1].split("\n    [DllImport", 1)[0]
        assert tick.index("FollowLibraries(candidates);") < tick.index("var folderTargets = FolderTargets(candidates);")
        begin = self.body("public void BeginEnforcing(ShieldLevel shield)")
        assert "_libraryScanAfterUtc = DateTime.MinValue;" in begin, "each sprint starts from today's libraries"
        idle = tick.split("if (!enforcing && !sleepActive)", 1)[1].split("return;", 1)[0]
        assert "_libraryScanAfterUtc = DateTime.MinValue;" in idle, "and so does the sleep window"
        follow = self.body("private void FollowLibraries(List<BlockedApp> candidates)")
        assert "_libraryScanAfterUtc = DateTime.UtcNow + LibraryRescan;" in follow
        assert "LibraryRescan = TimeSpan.FromMinutes(" in self.BLOCKER

    def test_the_reading_is_off_the_sweep_and_only_when_a_library_is_blocked(self):
        follow = self.body("private void FollowLibraries(List<BlockedApp> candidates)")
        assert follow.index("!string.IsNullOrEmpty(app.Library))) return;") < follow.index("Task.Run("), \
            "nobody who blocks no whole library pays for a scan"
        assert "if (_libraryScanRunning ||" in follow, "one scan at a time"
        run = follow.split("Task.Run(", 1)[1]
        assert "try { _libraries = GameLibraryService.Discover(); }" in run
        assert "catch (Exception ex)" in run and "finally { lock (_gate) _libraryScanRunning = false; }" in run

    def test_the_settings_are_not_changed_under_a_running_sprint(self):
        follow = self.body("private void FollowLibraries(List<BlockedApp> candidates)")
        targets = self.body("FolderTargets(IEnumerable<BlockedApp> apps)")
        for body in (follow, targets):
            assert ".Folders =" not in body and "Save(" not in body and "_settingsService" not in body



class TestTheBlocklistEditorShowsWhatIsOpen:
    """
    Overhaul item 29. The open blocklist's Name box was empty, with example
    text, so nothing said which blocklist was being changed; New blocklist and
    Duplicate both made a copy; and the editor opened scrolled so its card's
    header was cut in half.
    """

    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    XAML = (Path(DESKTOP_DIR) / "Views" / "BlockedAppsView.xaml").read_text(encoding="utf-8")
    PAGE = (Path(DESKTOP_DIR) / "Views" / "PlansView.xaml.cs").read_text(encoding="utf-8")

    def body(self, signature: str) -> str:
        return self.VM.split(signature, 1)[1].split("\n    }", 1)[0]

    def test_opening_a_blocklist_puts_its_name_in_the_field(self):
        opened = self.body("private void OpenForEditing(BlocklistProfile profile, EditorFocus focus)")
        assert "ProfileNameText = profile.Name;" in opened
        assert opened.index("ProfileNameText = profile.Name;") < opened.index("EditorOpened?.Invoke"), \
            "the name is there before the view selects it"

    def test_a_rename_leaves_the_new_name_in_the_field(self):
        rename = self.body("private void RenameEditedProfile()")
        assert "ProfileNameText = EditedProfile.Name;" in rename
        assert 'ProfileNameText = "";' not in rename, "the field used to be emptied after a rename"

    def test_rename_is_disabled_until_the_name_differs_and_is_refused_in_the_view_model(self):
        line = self.VM.split("RenameProfileCommand = new RelayCommand(")[1].split(";")[0]
        assert "CanEditProfiles" in line and "CanRename" in line
        assert "public bool CanRename => PlanEditors.CanRename(ProfileNameText, EditedProfile.Name);" in self.VM
        # A disabled button can still be invoked by automation (#134).
        assert "if (!GuardProfileEdit()) return;" in self.body("private void RenameEditedProfile()")

    def test_enter_in_the_name_field_renames(self):
        field = self.XAML.split('AutomationProperties.AutomationId="ProfileNameInput"')[1].split("</TextBox>")[0]
        assert '<KeyBinding Key="Enter" Command="{Binding RenameProfileCommand}"/>' in field

    def test_new_blocklist_starts_empty(self):
        new = self.body("private void NewProfile(string? name)")
        assert "_main.Settings.AddProfile(" in new
        assert "EditedApps" not in new and "Sites" not in new, "New must not copy the list on screen"
        assert "DuplicateProfile" not in new
        assert "with nothing on it yet" in new, "the toast says what New made"
        assert "OpenForEditing(profile, EditorFocus.Name);" in new

    def test_duplicate_is_the_copy_and_says_so(self):
        duplicate = self.body("private void DuplicateEditedProfile()")
        assert "_main.Settings.DuplicateProfile(source.Id)" in duplicate
        assert "as a copy of" in duplicate

    def test_the_hint_describes_both_buttons_truthfully(self):
        hint = self.XAML.split('AutomationProperties.AutomationId="ProfileHint"')[1].split("/>")[0]
        assert "Duplicate adds a copy of this blocklist" in hint
        assert "New blocklist starts an empty one" in hint
        assert "starts as a copy" not in self.XAML

    def test_the_page_scrolls_an_opened_editor_by_the_shared_rule(self):
        opened = self.PAGE.split("private void OnEditorOpened(object sender, RoutedEventArgs e)")[1].split("\n    }")[0]
        assert "PlanEditors.ScrollOffsetFor(" in opened
        assert "BringIntoView" not in opened, "BringIntoView cut the card's header in half"
