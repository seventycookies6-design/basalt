# Split by tools/split_tests.py; edit this area directly after merge.
"""Tier 1: desktop."""

from __future__ import annotations
import json
import re
from pathlib import Path
import pytest
from config import SERVER_DIR
from ._helpers import fit_window



# ======================================= tray and keyboard start a sprint (F4)

class TestSpaceShortcutSource:
    """
    Space on Today must start or end a sprint like the buttons do, but never
    while a text box (the intention field, the sealed phrase, the custom
    length) has focus — otherwise typing a space anywhere also toggled the
    sprint underneath the user.
    """

    TODAY_VM = Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels" / "TodayViewModel.cs"
    MAIN_XAML = Path(SERVER_DIR).parent / "DesktopApp" / "MainWindow.xaml"

    def source(self) -> str:
        return self.TODAY_VM.read_text(encoding="utf-8")

    def test_space_is_ignored_with_focus_in_a_text_box(self):
        source = self.source()
        guard = source.split("private bool CanUseSpaceShortcut()")[1].split("\n\n")[0]
        assert "Keyboard.FocusedElement is not TextBox" in guard, \
            "the Space shortcut must refuse while a text box has focus"

    def test_space_only_fires_on_today(self):
        source = self.source()
        guard = source.split("private bool CanUseSpaceShortcut()")[1].split("\n\n")[0]
        assert "AppPage.Today" in guard

    def test_space_reuses_the_same_toggle_as_the_buttons(self):
        source = self.source()
        assert "ToggleOrEndCommand = new RelayCommand(TogglePrimary, CanUseSpaceShortcut)" in source
        # TogglePrimary is exactly what StartSprintButton/StopSprintButton drive
        # (RequestEnd while running, StartSprint otherwise) — not a shortcut
        # around either.
        toggle = source.split("public void TogglePrimary()")[1].split("\n    }")[0]
        assert "RequestEnd()" in toggle and "StartSprint()" in toggle

    def test_the_window_binds_space_and_shift_shields_not_a_global_hook(self):
        xaml = self.MAIN_XAML.read_text(encoding="utf-8")
        assert '<KeyBinding Key="Space" Command="{Binding Today.ToggleOrEndCommand}"/>' in xaml
        for n in (1, 2, 3):
            assert f'Modifiers="Shift" Key="D{n}"' in xaml
        # Ctrl+1..N is page navigation (issue #37), one slot per nav-rail tab:
        # four since Plans replaced Blocked Apps and Schedule (#433). Shift
        # must never collide with it.
        for n in (1, 2, 3, 4):
            assert f'Modifiers="Ctrl" Key="D{n}"' in xaml
        assert "RegisterWindowsHookEx" not in xaml
        assert "SetWindowsHookEx" not in (Path(SERVER_DIR).parent / "DesktopApp" / "MainWindow.xaml.cs").read_text(
            encoding="utf-8"), "keyboard shortcuts must be WPF KeyBindings, not a global hook"


class TestGlobalHotkeySource:
    """The optional Ctrl+Alt+F hotkey (F4): off by default, per-user, no admin rights."""

    SETTINGS = Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "AppSettings.cs"
    WINDOW = Path(SERVER_DIR).parent / "DesktopApp" / "MainWindow.xaml.cs"
    SETTINGS_VM = Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels" / "SettingsViewModel.cs"
    SETTINGS_XAML = Path(SERVER_DIR).parent / "DesktopApp" / "Views" / "SettingsView.xaml"

    def test_the_setting_defaults_to_off(self):
        source = self.SETTINGS.read_text(encoding="utf-8")
        field = source.split("public bool GlobalHotkeyEnabled")[1].split("\n")[0]
        assert "= true" not in field, "the global hotkey must be off until the user turns it on"

    def test_registration_uses_registerhotkey_not_admin_rights(self):
        window = self.WINDOW.read_text(encoding="utf-8")
        assert 'DllImport("user32.dll"' in window
        assert "RegisterHotKey(" in window
        assert "UnregisterHotKey(" in window
        assert "runas" not in window.lower()

    def test_a_taken_combination_turns_the_setting_back_off(self):
        window = self.WINDOW.read_text(encoding="utf-8")
        setup = window.split("private void SetUpGlobalHotkey()")[1].split("\n    private ")[0]
        assert "if (RegisterHotKey(" in setup
        failure = setup.split("else")[1]
        assert "GlobalHotkeyEnabled = false" in failure
        assert "vm.Toast(" in failure, "a taken hotkey must tell the user, not fail silently"

    def test_the_hotkey_is_unregistered_on_close(self):
        window = self.WINDOW.read_text(encoding="utf-8")
        closing = window.split("protected override void OnClosing")[1]
        assert "UnregisterHotKey(" in closing

    def test_the_setting_persists_through_the_normal_settings_pipeline(self):
        vm = self.SETTINGS_VM.read_text(encoding="utf-8")
        assert "public bool GlobalHotkeyEnabled" in vm
        assert "_main.SaveSettings();" in vm.split("public bool GlobalHotkeyEnabled")[1].split("}\n    }")[0]

        xaml = self.SETTINGS_XAML.read_text(encoding="utf-8")
        assert 'AutomationProperties.AutomationId="GlobalHotkeyToggle"' in xaml
        assert "{Binding GlobalHotkeyEnabled}" in xaml


class TestTrayMenuSource:
    """
    The tray menu (F4): start with last settings, start via the window, and —
    while running — the time left plus an End sprint that goes through the F2
    flow rather than ending the sprint directly.
    """

    WINDOW = Path(SERVER_DIR).parent / "DesktopApp" / "MainWindow.xaml.cs"

    def source(self) -> str:
        return self.WINDOW.read_text(encoding="utf-8")

    def test_the_menu_is_rebuilt_before_it_opens(self):
        source = self.source()
        assert "menu.Opening += (_, _) => BuildTrayMenu(menu);" in source

    def test_idle_offers_last_settings_and_start(self):
        source = self.source()
        build = source.split("private void BuildTrayMenu(")[1].split("\n    private ")[0]
        assert '"Start sprint (last settings)"' in build
        # Since #270 the item goes through QuickStart(), which executes
        # StartCommand and brings F7's open-apps question forward if it appears.
        assert "QuickStart()" in build
        assert '"Start…"' in build

    def test_running_shows_time_left_and_end_sprint(self):
        source = self.source()
        build = source.split("private void BuildTrayMenu(")[1].split("\n    private ")[0]
        assert "RemainingText" in build
        assert "Enabled = false" in build, "the time-left row must not be clickable"
        assert '"End sprint"' in build
        assert "EndSprintFromTray()" in build

    def test_end_sprint_from_tray_goes_through_the_f2_flow(self):
        source = self.source()
        end = source.split("private void EndSprintFromTray()")[1].split("\n    }")[0]
        assert "BringToFront()" in end
        assert "vm.Today.StopCommand.Execute(null)" in end, \
            "the tray must trigger the same StopCommand as the Today button, not end the sprint directly"
        assert "EndSprint(" not in end


# ============================ every token pair meets WCAG AA (F21, DESIGN_SYSTEM.md §2)

class TestTokenContrast:
    """
    DESIGN_SYSTEM.md §2 "Contrast" lists the pairs that matter and the ratio
    each one measured at; §13 asks that all of them meet WCAG AA. Normal text
    needs 4.5:1.

    The light theme is no longer decoration: F21 lets a customer run the app in
    it, so both themes are measured here, from design/tokens.json, in the same
    arithmetic WCAG 2.1 defines. Changing a colour in the JSON without checking
    what it lands on now fails this test rather than shipping.
    """

    ROOT = Path(SERVER_DIR).parent
    MINIMUM = 4.5

    #: (foreground token, background token) — exactly §2's "Contrast" table.
    PAIRS = (
        ("text", "bg"),
        ("text-muted", "bg"),
        ("text-faint", "surface"),
        ("primary", "bg"),
        ("primary-ink", "primary"),
        ("warn", "bg"),
        ("ok", "bg"),
        ("danger", "bg"),
    )

    def tokens(self) -> dict:
        return json.loads((self.ROOT / "design" / "tokens.json").read_text(encoding="utf-8"))

    @staticmethod
    def _resolve(theme: dict, name: str) -> tuple[str, float]:
        """A token as (hex, alpha). A {"ref": …} token follows what it points at."""
        value = theme[name]
        if isinstance(value, str):
            return value, 1.0
        base, alpha = TestTokenContrast._resolve(theme, value["ref"])
        return base, alpha * float(value.get("alpha", 1.0))

    @staticmethod
    def _channels(hex_colour: str) -> tuple[int, int, int]:
        digits = hex_colour.lstrip("#")
        assert len(digits) == 6, f"expected #RRGGBB, got {hex_colour!r}"
        return tuple(int(digits[i:i + 2], 16) for i in (0, 2, 4))  # type: ignore[return-value]

    @staticmethod
    def _relative_luminance(rgb: tuple[int, int, int]) -> float:
        """WCAG 2.1 relative luminance."""
        def linear(channel: int) -> float:
            value = channel / 255
            return value / 12.92 if value <= 0.03928 else ((value + 0.055) / 1.055) ** 2.4
        red, green, blue = (linear(c) for c in rgb)
        return 0.2126 * red + 0.7152 * green + 0.0722 * blue

    @classmethod
    def ratio(cls, foreground: str, background: str) -> float:
        light = cls._relative_luminance(cls._channels(foreground))
        dark = cls._relative_luminance(cls._channels(background))
        brighter, dimmer = max(light, dark), min(light, dark)
        return (brighter + 0.05) / (dimmer + 0.05)

    def test_the_maths_matches_the_published_examples(self):
        """A sanity check on the formula itself: black on white is 21:1."""
        assert self.ratio("#000000", "#FFFFFF") == pytest.approx(21.0, abs=0.01)
        assert self.ratio("#FFFFFF", "#FFFFFF") == pytest.approx(1.0, abs=0.01)
        assert self.ratio("#767676", "#FFFFFF") == pytest.approx(4.54, abs=0.01)

    @pytest.mark.parametrize("theme_name", ("dark", "light"))
    def test_every_documented_pair_passes_AA(self, theme_name):
        theme = self.tokens()["themes"][theme_name]
        failures = []
        for foreground, background in self.PAIRS:
            fg, fg_alpha = self._resolve(theme, foreground)
            bg, bg_alpha = self._resolve(theme, background)
            # Every pair in §2 is between two opaque tokens; a translucent one
            # would need the colour underneath it to mean anything.
            assert fg_alpha == 1.0 and bg_alpha == 1.0,                 f"{foreground} on {background} is not an opaque pair any more"
            measured = self.ratio(fg, bg)
            if measured < self.MINIMUM:
                failures.append(f"{theme_name}: {foreground} on {background} is "
                                f"{measured:.2f}:1, below {self.MINIMUM}:1")
        assert not failures, "; ".join(failures)

    def test_the_light_theme_carries_the_corrected_values(self):
        """
        The corrected light values are what make warn, ok, danger and
        text-faint pass above (text-faint is the stone grey from #336).
        Regressing any of them to the pre-#180 value would put the light
        theme back under AA.
        """
        theme = self.tokens()["themes"]["light"]
        assert theme["text-faint"] == "#606266"
        assert theme["ok"] == "#276A3E"
        assert theme["warn"] == "#7A5413"
        assert theme["danger"] == "#A3334A"


class TestSettingsIsGrouped:
    """F22: Settings is six labelled groups in a fixed order, and moving
    cards into them lost no control."""

    XAML = Path(SERVER_DIR).parent / "DesktopApp" / "Views" / "SettingsView.xaml"
    GROUPS = ["Licence", "Focus", "App", "Notifications", "Data", "About"]
    # every id the suite relies on; must survive the move
    KEPT_IDS = ["LicenseKeyInput", "ActivateProButton", "DevicesList",
                "StartWithWindowsToggle", "MinimizeToTrayToggle", "SoftOverlayToggle",
                "HardKillModeToggle", "GlobalHotkeyToggle", "ThemeSystemRadio",
                "GoalOffRadio", "ShortBreakMinutesInput", "ExportJournalButton",
                "NotificationsToggle", "NotifyTrialEndingToggle", "ExportDataButton",
                "DeleteEverythingButton", "VersionText", "CheckForUpdatesButton",
                "OpenLogButton", "ShowFirstRunButton"]

    def test_groups_exist_in_order(self):
        xaml = self.XAML.read_text(encoding="utf-8")
        positions = [xaml.find(f'AutomationProperties.AutomationId="SettingsGroup_{g}"')
                     for g in self.GROUPS]
        assert all(p >= 0 for p in positions), positions
        assert positions == sorted(positions), "groups out of order"

    def test_every_existing_id_survives(self):
        xaml = self.XAML.read_text(encoding="utf-8")
        for aid in self.KEPT_IDS:
            assert xaml.count(f'AutomationProperties.AutomationId="{aid}"') == 1, aid

    def test_shield_toggles_live_in_focus(self):
        xaml = self.XAML.read_text(encoding="utf-8")
        focus = xaml.index('SettingsGroup_Focus"')
        app = xaml.index('SettingsGroup_App"')
        for aid in ("SoftOverlayToggle", "HardKillModeToggle"):
            assert focus < xaml.index(f'"{aid}"') < app, f"{aid} belongs in Focus"

    def test_cards_sit_in_the_bound_groups(self):
        """Binding Groups table: App = Preferences, Appearance.
        About = Updates, then Advanced."""
        xaml = self.XAML.read_text(encoding="utf-8")
        app = xaml.index('SettingsGroup_App"')
        notifications = xaml.index('SettingsGroup_Notifications"')
        about = xaml.index('SettingsGroup_About"')

        assert app < xaml.index('"ThemeSystemRadio"') < notifications, \
            "Appearance (ThemeSystemRadio) belongs in App"

        for aid in ("OpenLogButton", "ShowFirstRunButton"):
            assert xaml.index(f'"{aid}"') > about, \
                f"Advanced ({aid}) belongs in About, after Updates"

    def test_rail_has_a_link_per_group(self):
        xaml = self.XAML.read_text(encoding="utf-8")
        for g in self.GROUPS:
            assert f'AutomationProperties.AutomationId="SettingsNav_{g}"' in xaml
            assert f'Tag="{g}"' in xaml

    def test_rail_jump_focuses_the_header(self):
        cs = (self.XAML.parent / "SettingsView.xaml.cs").read_text(encoding="utf-8")
        assert "BringIntoView" in cs and ".Focus()" in cs
        assert "ScrollChanged" in cs, "rail must follow scrolling"

    def test_rail_links_activate_with_enter(self):
        """WPF RadioButtons don't reliably fire Click on Enter, only Space --
        the code-behind must handle Key.Enter itself so every rail link
        activates with either key (constraints.md keyboard requirement)."""
        cs = (self.XAML.parent / "SettingsView.xaml.cs").read_text(encoding="utf-8")
        assert "Key.Enter" in cs

    def test_rail_collapses_on_narrow_windows(self):
        cs = (self.XAML.parent / "SettingsView.xaml.cs").read_text(encoding="utf-8")
        assert "RailBreakpoint = 900" in cs
        assert "SizeChanged" in cs

    def test_settings_scroll_and_rail_get_rowspan(self):
        """CRITICAL: at wide widths, Rail and SettingsScroll both sit in the
        Auto row (row 0) with no RowSpan, so SettingsScroll gets unlimited
        height and Settings can't scroll at 900px or wider. The code-behind
        must call Grid.SetRowSpan for both, in both layouts."""
        cs = (self.XAML.parent / "SettingsView.xaml.cs").read_text(encoding="utf-8")
        assert "Grid.SetRowSpan(SettingsScroll" in cs
        assert "Grid.SetRowSpan(Rail" in cs


class TestTimerRingDrains:
    """The sprint and break rings count down, so they drain from full rather
    than fill, and glide between the once-a-second ticks unless Windows'
    animation effects are off (DESIGN_SYSTEM.md §7)."""

    ROOT = Path(SERVER_DIR).parent / "DesktopApp" / "Views"

    def xaml(self):
        return (self.ROOT / "TodayView.xaml").read_text(encoding="utf-8")

    def code(self):
        return (self.ROOT / "TodayView.xaml.cs").read_text(encoding="utf-8")

    def test_both_rings_draw_the_time_left(self):
        xaml = self.xaml()
        # #431: each arc is a Path drawn from the time left (ProgressArc), so
        # the ring's gradient lies across the arc rather than a dash pattern.
        assert xaml.count("Path=RingRemaining, ElementName=Root, Converter={StaticResource ProgressArc}") == 2
        assert "Binding Progress, Converter={StaticResource ProgressArc}" not in xaml

    def test_the_ring_value_is_the_fraction_left(self):
        assert "1 - progress" in self.code()

    def test_it_glides_only_when_animation_effects_are_on(self):
        code = self.code()
        assert "Motion.AnimationsEnabled" in code
        assert "new DoubleAnimation" in code and "TimeSpan.FromSeconds(1)" in code

    def test_an_empty_ring_paints_no_dot(self):
        xaml = self.xaml()
        assert xaml.count("Path=RingRemaining, ElementName=Root, Converter={StaticResource PositiveVis}") == 2


class TestWindowFitsTheWorkArea:
    """
    #296: on a 768 px-tall screen the 1180 × 760 window opened with its title
    bar above the screen and its bottom under the taskbar. Start-up and
    restoring from the tray now fit it inside the work area of its monitor.
    """

    SOURCE = Path(SERVER_DIR).parent / "DesktopApp" / "Infrastructure" / "WindowFit.cs"
    XAML = Path(SERVER_DIR).parent / "DesktopApp" / "MainWindow.xaml"
    MIN = (800, 540)

    def requested(self):
        xaml = self.XAML.read_text(encoding="utf-8-sig")
        size = re.search(r'Height="(\d+)" Width="(\d+)"', xaml)
        minimum = re.search(r'MinHeight="(\d+)" MinWidth="(\d+)"', xaml)
        assert size and minimum, "MainWindow.xaml no longer sets its size this way; update this test"
        assert (int(minimum.group(2)), int(minimum.group(1))) == self.MIN
        return int(size.group(2)), int(size.group(1))

    def centred(self, screen_w, screen_h):
        """Where CenterScreen puts the window: against the whole screen, as the VM saw."""
        w, h = self.requested()
        return ((screen_w - w) / 2, (screen_h - h) / 2, w, h)

    @pytest.mark.parametrize("screen,work", [
        ((1366, 768), (0, 0, 1366, 728)),   # the most common laptop screen, 40 px taskbar
        ((1024, 768), (0, 0, 1024, 728)),   # the VM bench (#296)
        ((1280, 720), (0, 0, 1280, 672)),
        ((1920, 1080), (0, 0, 1920, 1040)),
    ])
    def test_the_whole_window_lands_inside_the_work_area(self, screen, work):
        left, top, w, h = fit_window(self.centred(*screen), work, *self.MIN)
        wl, wt, ww, wh = work
        assert left >= wl and top >= wt, "the title bar must be on-screen"
        assert left + w <= wl + ww and top + h <= wt + wh, "nothing may run off the side or under the taskbar"

    def test_a_screen_that_has_room_is_left_alone(self):
        window = self.centred(1920, 1080)
        assert fit_window(window, (0, 0, 1920, 1040), *self.MIN) == window

    def test_1024_by_768_fills_the_work_area_exactly(self):
        # The VM saw [-78, -20, 966, 740]; now it starts at the corner.
        assert fit_window(self.centred(1024, 768), (0, 0, 1024, 728), *self.MIN) == (0, 0, 1024, 728)

    def test_never_below_the_minimum_and_the_title_bar_wins(self):
        # A 800 × 600 screen with a 48 px taskbar: shrinks to its 552 px.
        assert fit_window((-50, -30, 1180, 760), (0, 0, 800, 552), *self.MIN) == (0, 0, 800, 552)
        # Smaller than the minimum: the top-left corner stays on-screen.
        assert fit_window((0, 0, 1180, 760), (0, 0, 640, 432), *self.MIN) == (0, 0, 800, 540)

    def test_a_second_monitor_keeps_its_offset(self):
        # Work area of a monitor to the right of the primary one.
        assert fit_window((1500, 100, 1180, 760), (1366, 0, 1366, 728), *self.MIN) == (1500, 0, 1180, 728)

    def test_the_mirror_matches_the_app(self):
        source = self.SOURCE.read_text(encoding="utf-8")
        assert "Math.Max(minWidth, Math.Min(window.Width, workArea.Width))" in source
        assert "Math.Max(minHeight, Math.Min(window.Height, workArea.Height))" in source
        assert "Math.Max(workArea.Left, Math.Min(window.Left, workArea.Right - width))" in source
        assert "Math.Max(workArea.Top, Math.Min(window.Top, workArea.Bottom - height))" in source


# ============================== Mica on the main window, with its fallback (#430)

class TestBackdropPolicy:
    """
    DESIGN_SYSTEM.md Part A, Depth: Mica is the window's base, and "with
    transparency effects off, on Windows 10, in battery saver or when the
    window is inactive, Mica and acrylic become solid token surfaces and
    nothing else changes. High contrast uses system colours only."

    The decision is Models/BackdropPolicy.cs, run here through ModelProbe so
    the C# itself answers. Each case changes one condition from the all-clear
    one, so a rule that stopped falling back would fail its own line.
    """

    @staticmethod
    def decide(*cases: dict) -> list[dict]:
        from core.model_probe import probe
        return probe({"cmd": "backdrop-decide", "cases": list(cases)})["answers"]

    def test_mica_only_when_every_condition_allows_it(self):
        assert [a["backdrop"] for a in self.decide({})] == ["Mica"]

    @pytest.mark.parametrize("change, reason", [
        ({"transparency": False}, "transparency effects are off"),
        ({"build": 19045}, "no Mica"),
        ({"batterySaver": True}, "battery saver is on"),
        ({"active": False}, "the window is inactive"),
        ({"hardware": False}, "software"),
        ({"applied": False}, "DWM did not accept"),
    ])
    def test_each_fallback_condition_gives_the_solid_colour(self, change, reason):
        answer = self.decide(change)[0]
        assert answer["backdrop"] == "Solid", f"{change} must fall back to solid, got {answer}"
        assert reason in answer["reason"], answer

    def test_high_contrast_wins_over_everything(self):
        """High contrast uses system colours whatever else is true."""
        answers = self.decide({"highContrast": True},
                              {"highContrast": True, "transparency": False, "active": False},
                              {"highContrast": True, "build": 19045})
        assert {a["backdrop"] for a in answers} == {"HighContrast"}

    def test_the_first_windows_11_build_is_the_line(self):
        answers = self.decide({"build": 21999}, {"build": 22000})
        assert [a["backdrop"] for a in answers] == ["Solid", "Mica"]

    def test_the_dwm_switch_follows_the_build(self):
        """38 (DWMWA_SYSTEMBACKDROP_TYPE) from 22621; 1029 on 21H2; none on Windows 10."""
        from core.model_probe import probe
        apis = {build: probe({"cmd": "backdrop-api", "build": build})
                for build in (19045, 22000, 22620, 22621, 26300)}
        assert apis[19045] == {"api": "None", "requests": False}
        assert apis[22000]["api"] == apis[22620]["api"] == "MicaEffect"
        assert apis[22621]["api"] == apis[26300]["api"] == "SystemBackdrop"
        assert probe({"cmd": "backdrop-api", "build": 26300, "highContrast": True})["requests"] is False, \
            "high contrast withdraws the Mica request"


class TestBackdropIsLiveAndReadOnly:
    """
    The policy only decides; Services/WindowBackdrop.cs gathers the conditions
    and must re-decide when any of them changes while the app runs, and must
    only ever read Windows' settings.
    """

    DESKTOP = Path(SERVER_DIR).parent / "DesktopApp"

    def source(self) -> str:
        return (self.DESKTOP / "Services" / "WindowBackdrop.cs").read_text(encoding="utf-8")

    def test_the_main_window_attaches_it(self):
        window = (self.DESKTOP / "MainWindow.xaml.cs").read_text(encoding="utf-8")
        hook = window.split("protected override void OnSourceInitialized(")[1].split("\n    }")[0]
        assert "new WindowBackdrop(this)" in hook and ".Attach()" in hook

    def test_it_uses_the_documented_attribute(self):
        source = self.source()
        assert "DWMWA_SYSTEMBACKDROP_TYPE = 38" in source
        assert "DWMSBT_MAINWINDOW = 2" in source
        assert "DwmExtendFrameIntoClientArea" in source, \
            "Mica only shows behind the client area when the frame is extended into it"

    def test_every_condition_is_watched(self):
        source = self.source()
        for hook in ("Activated", "Deactivated", "WM_SETTINGCHANGE", "WM_POWERBROADCAST",
                     "WM_DWMCOMPOSITIONCHANGED", "RenderCapability.TierChanged"):
            assert hook in source, f"the backdrop is not re-decided on {hook}"

    def test_it_reads_the_settings_and_never_writes_them(self):
        source = self.source()
        assert "EnableTransparency" in source and "SystemParameters.HighContrast" in source
        assert "SystemStatusFlag" in source, "battery saver is read from GetSystemPowerStatus"
        for write in ("SetValue", "CreateSubKey", "DeleteValue", "LocalMachine"):
            assert write not in source, f"WindowBackdrop must not call {write}"

    def test_each_backdrop_paints_from_a_resource(self):
        """Solid is the token, high contrast the system colour, Mica the clear brush."""
        source = self.source()
        assert '"MicaFallback"' in source
        assert "SystemColors.WindowBrushKey" in source
        assert '"BackdropClear"' in source
        theme = (self.DESKTOP / "Styles" / "Theme.xaml").read_text(encoding="utf-8-sig")
        assert '<SolidColorBrush x:Key="BackdropClear" Color="Transparent"/>' in theme


class TestSleepEditorDoneSavesOrReverts:
    """
    Overhaul item 18: Done on the sleep editor only hid it, so typed times
    stayed in the boxes and the status line described them as in force. Done
    now saves valid edits, drops ones that cannot be saved, and says which.
    The real rule (Models/SleepWindowEdit.cs) is run through ModelProbe.
    """

    SAVED = {"savedStart": 22 * 60, "savedEnd": 6 * 60}

    def done(self, start, end, culture="en-GB"):
        # The messages name times as the PC writes them (item 20); en-GB is a
        # 24-hour PC, which keeps these the sentences they always were.
        from core.model_probe import probe
        result = probe({"cmd": "sleep-window-done", "start": start, "end": end,
                        "culture": culture, **self.SAVED})
        for key in ("message", "problem"):
            if result.get(key):
                result[key] = result[key].replace("\u202f", " ").replace("\u00a0", " ")
        return result

    def test_untouched_times_say_nothing(self):
        result = self.done("22:00", "06:00")
        assert result["outcome"] == "Unchanged" and result["message"] == ""
        assert (result["start"], result["end"]) == (22 * 60, 6 * 60)

    def test_the_same_time_typed_another_way_is_not_a_change(self):
        assert self.done("2200", "6:00")["outcome"] == "Unchanged"

    def test_valid_edits_are_saved_and_named(self):
        result = self.done("23:30", "07:15")
        assert result["outcome"] == "Save"
        assert (result["start"], result["end"]) == (23 * 60 + 30, 7 * 60 + 15)
        assert result["message"] == "Sleep window saved: 23:30 to 07:15."

    @pytest.mark.parametrize("start, end", [
        ("25:99", "06:00"),      # not a time
        ("22:00", "soon"),       # not a time
        ("", "06:00"),           # emptied
        ("07:00", "07:00"),      # a window that never opens
    ])
    def test_edits_that_cannot_be_saved_keep_the_saved_window(self, start, end):
        result = self.done(start, end)
        assert result["outcome"] == "Revert"
        assert (result["start"], result["end"]) == (22 * 60, 6 * 60)
        assert result["message"] == "Those times weren't saved. The sleep window is still 22:00 to 06:00."
        assert result["problem"], "Save window must have a reason to show for the same input"

    def test_the_status_line_reads_the_saved_window_not_the_boxes(self):
        vm = (Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels" / "SleepBlockingViewModel.cs").read_text(encoding="utf-8")
        refresh = vm.split("public void RefreshStatus()")[1].split("\n    }")[0]
        assert "StartText" not in refresh and "EndText" not in refresh, \
            "the status and the Plans row describe what is saved, never what is being typed"
        assert "_main.Settings.SleepBlockStartTime" in refresh and "_main.Settings.SleepBlockEndTime" in refresh

    def test_closing_the_editor_never_leaves_typed_times_in_the_boxes(self):
        """
        Item 18's promise, under item 29's buttons. Done (save or revert, and
        say which) became Save window and Cancel, like every other editor on
        Plans: Save closes only when it saved, and Cancel, or another editor
        opening, puts the saved window back before the editor hides.
        """
        root = Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels"
        schedule = (root / "ScheduleViewModel.cs").read_text(encoding="utf-8")
        save = schedule.split("SaveSleepCommand = new RelayCommand(")[1].split("});")[0]
        assert "if (Sleep.TrySave()) SleepEditorVisible = false;" in save
        assert "CloseSleepEditorCommand = new RelayCommand(CancelSleep);" in schedule
        cancel = schedule.split("private void CancelSleep()")[1].split("\n    }")[0]
        assert cancel.index("Sleep.CancelEditing();") < cancel.index("SleepEditorVisible = false;")
        sleep = (root / "SleepBlockingViewModel.cs").read_text(encoding="utf-8")
        assert "public void CancelEditing() => ShowSaved();" in sleep
        try_save = sleep.split("public bool TrySave()")[1].split("\n    }")[0]
        assert try_save.index("SleepWindowEdit.Problem(") < try_save.index("Apply(start, end);")
        assert "EditProblemText = problem;" in try_save and "return false;" in try_save


class TestLogFilesRollAndExpire:
    """
    Overhaul item 31: the log's file name was fixed at the first write, so a
    copy left in the tray wrote every later day into the first day's file, no
    file was ever removed, and an error was logged without its stack trace.
    The real rules (Models/LogFiles.cs) are run through ModelProbe.
    """

    def rules(self, now, names=()):
        from core.model_probe import probe
        return probe({"cmd": "log-files", "now": now, "names": list(names)})

    def test_each_local_day_has_its_own_file(self):
        assert self.rules("2026-11-18T23:59:59")["name"] == "flowshield-2026-11-18.log"
        assert self.rules("2026-11-19T00:00:00")["name"] == "flowshield-2026-11-19.log"

    def test_fourteen_days_are_kept_and_older_files_go(self):
        result = self.rules("2026-11-18T09:00:00", [
            "flowshield-2026-11-18.log",      # today
            "flowshield-2026-11-04.log",      # 14 days old: kept
            "flowshield-2026-11-03.log",      # 15 days old: goes
            "flowshield-2025-12-31.log",      # last year: goes
        ])
        assert result["keepDays"] == 14
        assert result["expired"] == ["flowshield-2026-11-03.log", "flowshield-2025-12-31.log"]

    def test_only_our_own_dated_files_are_ever_removed(self):
        result = self.rules("2026-11-18T09:00:00", [
            "settings.json", "notes-2020-01-01.log", "flowshield-old.log",
            "flowshield-2020-01-01.log.bak", "flowshield-2020-13-45.log",
            "flowshield-2027-01-01.log",      # a clock set forward, then back
        ])
        assert result["expired"] == []

    def test_an_error_is_described_with_its_trace_and_inner_exception(self):
        described = self.rules("2026-11-18T09:00:00")["described"]
        assert "InvalidOperationException: outer problem" in described
        assert "FormatException: inner problem" in described, "the inner exception is usually the real cause"
        assert "   at " in described and "ThrowsDeep" in described, "the stack trace names the method"


class TestARefusedScheduledStartSaysSo:
    """
    Overhaul item 13b: a scheduled start that met a running sprint, a break
    or the open-apps question was dropped with a log line. It is now reported
    in one sentence and kept to be offered once the way is clear. The real
    rules (Models/ScheduleRefusal.cs) are run through ModelProbe.
    """

    def rules(self, **request):
        from core.model_probe import probe
        return probe({"cmd": "schedule-refusal", **request})

    @pytest.mark.parametrize("state, reason, because", [
        ({"sprintRunning": True}, "SprintRunning", "a sprint was already running"),
        ({"onBreak": True}, "OnBreak", "a break was running"),
        ({"openAppsQuestion": True}, "OpenAppsQuestion", "Basalt was waiting for your answer about open apps"),
    ])
    def test_the_sentence_names_the_template_the_time_and_the_reason(self, state, reason, because):
        result = self.rules(kind="Start", template="Homework evening", **state)
        assert result["reason"] == reason and result["reported"] is True
        # .NET writes en-US times with a narrow no-break space before PM.
        sentence = result["sentence"].replace("\u202f", " ")
        assert sentence == f"Homework evening did not start at 5:00 PM because {because}."
        assert "!" not in result["sentence"] and "!" not in result["title"]

    def test_the_time_is_written_as_the_pc_writes_times(self):
        result = self.rules(kind="Start", sprintRunning=True, culture="de-DE")
        assert "did not start at 17:00 because" in result["sentence"]

    def test_behind_a_gate_nothing_is_said(self):
        result = self.rules(kind="Start", gated=True, sprintRunning=True)
        assert result["reason"] == "Gated" and result["reported"] is False, \
            "a copy whose trial has ended must not notify about sprints it cannot start"

    def test_a_heads_up_or_a_missed_offer_is_not_reported(self):
        for kind in ("HeadsUp", "OfferMissed"):
            assert self.rules(kind=kind, sprintRunning=True)["reported"] is False

    def test_a_start_whose_card_was_shown_stays_quiet(self):
        """Start now on the card starts the sprint; the start that follows minutes later meets it."""
        assert self.rules(kind="Start", sprintRunning=True, cardWasShown=True)["reported"] is False

    def test_the_refused_start_waits_then_is_offered_within_the_late_window(self):
        late = self.rules()["lateWindowMinutes"]
        assert self.rules(busy=True, minutesSinceStart=10)["next"] == "Wait"
        assert self.rules(busy=False, minutesSinceStart=10)["next"] == "Offer"
        assert self.rules(busy=False, minutesSinceStart=late)["next"] == "Offer"
        assert self.rules(busy=False, minutesSinceStart=late + 1)["next"] == "Drop"
        assert self.rules(busy=True, minutesSinceStart=late + 1)["next"] == "Drop"

    def test_a_schedule_deleted_switched_off_or_skipped_is_never_offered(self):
        assert self.rules(busy=False, stillWanted=False, minutesSinceStart=1)["next"] == "Drop"


class TestAddressesAreNotFrozenIntoSettings:
    """
    Overhaul item 12: LicenseServerUrl and WebsiteUrl were saved into
    settings.json with their defaults, so every copy that had run kept the old
    addresses after a host move. A settings file now holds an address only
    when someone chose a different one. The real AppSettings and
    Models/AppAddresses.cs are run through ModelProbe.
    """

    OLD_SERVER = "https://flowshield-license-server.onrender.com"
    OLD_WEBSITE = "https://seventycookies6-design.github.io/flowshield"

    def addresses(self, settings=None, **request):
        from core.model_probe import probe
        return probe({"cmd": "app-addresses", "settingsJson": json.dumps(settings or {}), **request})

    def test_a_file_that_saved_the_defaults_holds_no_override(self):
        result = self.addresses({"LicenseServerUrl": self.OLD_SERVER, "WebsiteUrl": self.OLD_WEBSITE + "/"})
        assert result["server"] == result["defaultServer"] and result["website"] == result["defaultWebsite"]
        assert result["savesServerKey"] is False and result["savesWebsiteKey"] is False, \
            "the next save must not write the default back into the file"

    def test_an_old_file_with_the_old_default_gets_the_new_default_after_a_move(self):
        """The rule as the build after a host move runs it: this build's address is then an earlier default."""
        default = self.addresses()["defaultServer"]
        moved = self.addresses(stored=default, newDefault="https://license.example.test")
        assert moved["moved"] == "https://license.example.test"
        assert self.addresses(stored=default.upper() + "/", newDefault="https://license.example.test")["moved"] \
            == "https://license.example.test", "case and a trailing slash are not a different address"

    def test_a_missing_or_empty_value_means_this_builds_default(self):
        for settings in ({}, {"LicenseServerUrl": "", "WebsiteUrl": "   "}, {"LicenseServerUrl": None}):
            result = self.addresses(settings)
            assert result["server"] == result["defaultServer"]
            assert result["website"] == result["defaultWebsite"]
            assert result["savesServerKey"] is False

    def test_a_real_override_survives_a_save_and_a_move(self):
        result = self.addresses({"LicenseServerUrl": " http://localhost:3000 ", "WebsiteUrl": "http://localhost:5500"})
        assert result["server"] == "http://localhost:3000" and result["website"] == "http://localhost:5500"
        assert result["savedServer"] == "http://localhost:3000" and result["savedWebsite"] == "http://localhost:5500"
        assert result["rereadServer"] == "http://localhost:3000" and result["rereadWebsite"] == "http://localhost:5500"
        assert self.addresses(stored="http://localhost:3000")["moved"] == "http://localhost:3000"

    def test_launch_arguments_and_the_dev_field_set_an_override_and_emptying_it_clears_it(self):
        chosen = self.addresses(setServer="http://127.0.0.1:59999", setWebsite="http://localhost:5501")
        assert chosen["server"] == "http://127.0.0.1:59999" and chosen["savedServer"] == "http://127.0.0.1:59999"
        assert chosen["website"] == "http://localhost:5501"
        cleared = self.addresses({"LicenseServerUrl": "http://127.0.0.1:59999"}, setServer="")
        assert cleared["server"] == cleared["defaultServer"] and cleared["savesServerKey"] is False

    def test_help_opens_under_the_website_in_force(self):
        build = self.addresses()
        assert build["supportPage"] == build["defaultWebsite"] + "/support.html"
        assert self.addresses({"WebsiteUrl": "http://localhost:5500/"})["supportPage"] \
            == "http://localhost:5500/support.html"

    def test_the_launch_arguments_still_go_through_the_settings(self):
        app = (Path(SERVER_DIR).parent / "DesktopApp" / "App.xaml.cs").read_text(encoding="utf-8")
        assert 'ViewModel.Settings.LicenseServerUrl = serverArg["--server=".Length..].Trim();' in app
        assert 'ViewModel.Settings.WebsiteUrl = websiteArg["--website=".Length..].Trim();' in app


class TestTheWindowRemembersWhereItWas:
    """
    Overhaul item 28: the window opened centred at its default size on every
    launch. Its size, position and maximised state are now saved, and checked
    against the monitors of the day so it never opens off screen. The real
    rule (Models/WindowPlacement.cs) is run through ModelProbe. Rectangles
    are [left, top, width, height] in device-independent pixels.
    """

    PRIMARY = [0, 0, 1920, 1040]
    SECOND = [1920, 0, 2560, 1400]        # to the right of the primary
    LEFT_OF = [-1280, 0, 1280, 984]       # a monitor at negative coordinates

    def place(self, saved, areas, **extra):
        from core.model_probe import probe
        return probe({"cmd": "window-placement", "saved": saved, "workAreas": areas, **extra})["place"]

    def test_a_window_inside_a_work_area_opens_exactly_where_it_was(self):
        assert self.place([300, 120, 1000, 700], [self.PRIMARY]) == [300, 120, 1000, 700]
        assert self.place([2100, 200, 1400, 900], [self.PRIMARY, self.SECOND]) == [2100, 200, 1400, 900]
        assert self.place([-1200, 50, 900, 600], [self.PRIMARY, self.LEFT_OF]) == [-1200, 50, 900, 600]

    def test_nothing_saved_opens_as_a_first_launch_does(self):
        assert self.place(None, [self.PRIMARY]) is None

    def test_a_window_on_a_monitor_that_is_gone_comes_back_onto_the_nearest_one(self):
        placed = self.place([2100, 200, 1400, 900], [self.PRIMARY])
        assert placed == [520, 140, 1400, 900], "moved fully inside the remaining screen, at its own size"
        left, top, width, height = placed
        assert left >= 0 and top >= 0 and left + width <= 1920 and top + height <= 1040

    def test_a_window_straddling_two_monitors_goes_to_the_one_holding_most_of_it(self):
        # 300 px on the primary, 700 px on the second.
        assert self.place([1620, 100, 1000, 700], [self.PRIMARY, self.SECOND]) == [1920, 100, 1000, 700]

    def test_a_smaller_screen_shrinks_the_window_but_never_below_its_minimum(self):
        laptop = [0, 0, 1366, 728]
        assert self.place([200, 100, 1600, 900], [laptop]) == [0, 0, 1366, 728]
        tiny = [0, 0, 640, 440]
        assert self.place([200, 100, 1600, 900], [tiny]) == [0, 0, 800, 540], \
            "when even the minimum does not fit, the top-left corner wins so the title bar is reachable"

    def test_a_window_dragged_partly_off_screen_is_pulled_back_inside(self):
        assert self.place([-400, -50, 1000, 700], [self.PRIMARY]) == [0, 0, 1000, 700]
        assert self.place([1500, 800, 1000, 700], [self.PRIMARY]) == [920, 340, 1000, 700]

    @pytest.mark.parametrize("saved", [
        [0, 0, 0, 700], [0, 0, 1000, -5], [None, 0, 1000, 700], ["inf", 0, 1000, 700], [0, "nan", 1000, 700],
    ])
    def test_a_rectangle_that_is_not_one_is_ignored(self, saved):
        assert self.place(saved, [self.PRIMARY]) is None

    def test_no_monitor_reported_leaves_the_default(self):
        assert self.place([300, 120, 1000, 700], []) is None

    def test_the_placement_round_trips_through_the_settings_file(self):
        from core.model_probe import probe
        settings = {"WindowLeft": 300.5, "WindowTop": 120, "WindowWidth": 1000, "WindowHeight": 700,
                    "WindowMaximized": True}
        result = probe({"cmd": "window-placement", "settingsJson": json.dumps(settings),
                        "workAreas": [self.PRIMARY]})
        assert result["place"] == [300.5, 120, 1000, 700] and result["maximized"] is True
        fresh = probe({"cmd": "window-placement", "settingsJson": "{}", "workAreas": [self.PRIMARY]})
        assert fresh["place"] is None and fresh["maximized"] is False
        partly = probe({"cmd": "window-placement", "settingsJson": json.dumps({"WindowLeft": 5}),
                        "workAreas": [self.PRIMARY]})
        assert partly["place"] is None, "a file with only some of the numbers has no rectangle"



# ===================================== warnings you can see (overhaul item 24)

class TestTheOnScreenBand:
    """
    Overhaul item 24: the warning before Firm or Sealed closes an app was a
    Windows notification, so with Do Not Disturb on the customer saw nothing
    and the app vanished ten seconds later. A small band of Basalt's own now
    says it as well. Its words and rules (Models/NoticeBand.cs) are run
    through ModelProbe.
    """

    def copy(self, **request):
        from core.model_probe import probe
        return probe({"cmd": "notice-band-copy", **request})

    def for_notification(self, kind, **request):
        from core.model_probe import probe
        return probe({"cmd": "notice-band-notification", "kind": kind, **request})["band"]

    def countdown(self, left_ms, **request):
        from core.model_probe import probe
        return probe({"cmd": "notice-band-countdown", "leftMs": left_ms, **request})

    def rules(self, **request):
        from core.model_probe import probe
        return probe({"cmd": "notice-band-rules", **request})

    def test_the_lines_read_as_written(self):
        said = self.copy(name="Discord", seconds=10, minutesFocused="45 minutes focused",
                         cycleLabel="Sprint 2 of 3")
        assert said["closing"] == "Discord closes in 10 seconds. Save your work."
        assert said["closingNow"] == "Discord is closing."
        assert said["closed"] == "Discord was closed."
        assert said["sprintComplete"] == "Sprint complete. 45 minutes focused."
        assert said["breakOver"] == "Break over. Sprint 2 of 3 is starting."
        assert said["width"] == 420

    def test_one_second_is_singular_and_the_count_never_reads_zero(self):
        assert self.copy(seconds=1)["closing"] == "Discord closes in 1 second. Save your work."
        assert self.copy(seconds=0)["closing"] == "Discord closes in 1 second. Save your work."
        assert self.countdown(9001)["seconds"] == 10, "rounded up: 9.001 s left still reads 10"
        assert self.countdown(1000)["seconds"] == 1
        assert self.countdown(1)["seconds"] == 1

    def test_could_not_close_is_the_sentence_the_toast_already_uses(self):
        said = self.copy(name="Steam")
        assert said["couldNotClose"] == said["toastCouldNotClose"]
        assert said["couldNotClose"].startswith("Basalt could not close Steam.")

    def test_a_break_that_starts_nothing_does_not_say_a_sprint_is_starting(self):
        assert self.copy()["breakOver"] == "Break over."
        assert self.copy(minutesFocused="")["sprintComplete"] == "Sprint complete."

    def test_no_line_shouts(self):
        said = self.copy(name="Discord", minutesFocused="1 minute focused", cycleLabel="Sprint 3 of 3")
        for key, line in said.items():
            if isinstance(line, str):
                assert "!" not in line, (key, line)

    def test_the_switch_says_what_the_band_cannot_do(self):
        caption = self.copy()["switchCaption"]
        assert "exclusive full screen" in caption and "cannot appear there" in caption, \
            "a game in exclusive full screen draws over every window; the switch must say so, not promise"
        assert "always" not in caption.lower()

    def test_the_end_of_a_sprint_and_of_a_break_bring_a_band(self):
        done = self.for_notification("SprintComplete", title="Sprint complete", sprintJustEnded=True,
                                     minutesFocused="45 minutes focused")
        assert done == {"kind": "SprintComplete", "text": "Sprint complete. 45 minutes focused.",
                        "app": "", "process": "", "graceSeconds": 0}
        carrying_on = self.for_notification("BreakOver", title="Break over", cycleLabel="Sprint 2 of 3")
        assert carrying_on["text"] == "Break over. Sprint 2 of 3 is starting."
        assert self.for_notification("BreakOver", title="Break over")["text"] == "Break over."

    def test_a_paused_cycle_does_not_claim_its_next_sprint_is_starting(self):
        from core.model_probe import probe
        paused_title = probe({"cmd": "notice-band-notification", "kind": "BreakOver"})["pausedTitle"]
        band = self.for_notification("BreakOver", title=paused_title, cycleLabel="Sprint 2 of 3")
        assert band["text"] == "Break over."

    @pytest.mark.parametrize("kind", [
        "FiveMinutesLeft", "SprintStarted", "SprintInterrupted", "ScheduledSprint",
        "TrialEnding", "UpdateReady", "AppClosing",
    ])
    def test_nothing_else_puts_a_band_up(self, kind):
        # Five minutes left would interrupt the sprint it is about. AppClosing's
        # band comes from the blocker's own event, with the countdown, not from
        # the notification.
        assert self.for_notification(kind, title="x", sprintJustEnded=True,
                                     minutesFocused="45 minutes focused", cycleLabel="Sprint 2 of 3") is None

    def test_a_sprint_that_finished_while_basalt_was_closed_has_no_band(self):
        assert self.for_notification("SprintComplete", title="Sprint complete", sprintJustEnded=False,
                                     minutesFocused="45 minutes focused") is None

    def test_the_countdown_counts_then_waits_for_the_close(self):
        assert self.countdown(10000)["phase"] == "Counting"
        assert self.countdown(1)["phase"] == "Counting"
        assert self.countdown(0)["phase"] == "Finishing"
        limit = self.countdown(0)["finishingLimitSeconds"]
        assert self.countdown(-(limit * 1000 - 1))["phase"] == "Finishing"
        assert self.countdown(-limit * 1000)["phase"] == "Over", \
            "a close that never reports back must not leave the band up"

    def test_the_countdown_never_outlives_the_close(self):
        assert self.countdown(7000, appRunning=False)["phase"] == "Gone", \
            "most apps close when asked: the band must stop counting the moment the app has gone"
        assert self.countdown(-1000, appRunning=False)["phase"] == "Gone"

    def test_the_countdown_stops_when_the_shield_comes_down(self):
        assert self.countdown(7000, enforcing=False)["phase"] == "Over"
        assert self.countdown(7000, enforcing=False, appRunning=False)["phase"] == "Over", \
            "the sprint ended: Basalt closed nothing, so it does not say it did"

    def test_a_newer_message_replaces_the_older(self):
        closing = {"kind": "AppClosing", "app": "Discord"}
        assert self.rules(incoming=closing)["replaces"] is True
        assert self.rules(shown={"kind": "SprintComplete"}, incoming=closing)["replaces"] is True
        assert self.rules(shown=closing, incoming={"kind": "AppClosed", "app": "Discord"})["replaces"] is True
        assert self.rules(shown=closing, incoming={"kind": "AppClosing", "app": "Steam"})["replaces"] is True
        assert self.rules(shown=closing, incoming={"kind": "CouldNotClose", "app": "Steam"})["replaces"] is True
        assert self.rules(shown=closing, incoming={"kind": "SprintComplete"})["replaces"] is True

    def test_another_apps_close_does_not_take_a_running_countdown_away(self):
        result = self.rules(shown={"kind": "AppClosing", "app": "Discord"},
                            incoming={"kind": "AppClosed", "app": "Steam"})
        assert result["replaces"] is False
        same = self.rules(shown={"kind": "AppClosing", "app": "Discord"},
                          incoming={"kind": "AppClosed", "app": "discord"})
        assert same["replaces"] is True, "names are compared without case"

    def test_the_follow_up_stays_on_the_screen_the_warning_was_on(self):
        closing = {"kind": "AppClosing", "app": "Discord"}
        assert self.rules(shown=closing, incoming={"kind": "AppClosed", "app": "Discord"})["keepsScreen"] is True
        assert self.rules(shown=closing, incoming={"kind": "CouldNotClose", "app": "Discord"})["keepsScreen"] is True
        assert self.rules(shown=closing, incoming={"kind": "AppClosed", "app": "Steam"})["keepsScreen"] is False
        assert self.rules(incoming={"kind": "AppClosed", "app": "Discord"})["keepsScreen"] is False
        assert self.rules(shown=closing, incoming=closing)["keepsScreen"] is False, \
            "a new warning looks for the app's window again"

    def test_sprint_and_break_messages_go_to_the_primary_screen(self):
        assert self.rules(incoming={"kind": "SprintComplete"})["usesPrimaryScreen"] is True
        assert self.rules(incoming={"kind": "BreakOver"})["usesPrimaryScreen"] is True
        for kind in ("AppClosing", "AppClosed", "CouldNotClose"):
            assert self.rules(incoming={"kind": kind, "app": "Discord"})["usesPrimaryScreen"] is False, kind

    def test_the_warning_carries_the_grace_period_it_counts_down(self):
        band = self.rules(incoming={"kind": "AppClosing", "app": "Discord"})["incoming"]
        assert band["graceSeconds"] == 10
        assert band["text"] == "Discord closes in 10 seconds. Save your work."

    def test_it_is_on_by_default_off_with_its_switch_and_never_over_the_soft_notice(self):
        assert self.rules()["defaultOn"] is True
        assert self.rules(switchOn=True, softNoticeUp=False)["shouldShow"] is True
        assert self.rules(switchOn=False, softNoticeUp=False)["shouldShow"] is False
        assert self.rules(switchOn=True, softNoticeUp=True)["shouldShow"] is False

    def test_every_message_goes_away_by_itself(self):
        stays = self.rules()["staySeconds"]
        assert set(stays) == {"AppClosing", "AppClosed", "CouldNotClose", "SprintComplete", "BreakOver"}
        assert all(3 <= seconds <= 10 for seconds in stays.values()), stays
        assert stays["CouldNotClose"] > stays["AppClosed"], "two sentences take longer to read than one"


# ================================ a compact always-on-top timer (overhaul item 23)

class TestTheMiniTimer:
    """
    Overhaul item 23: the countdown lived in the tray overflow. A small
    always-on-top window now shows it. When it is on screen (MiniTimerState),
    where it opens (MiniTimerPlacement) and what it says (MiniTimerCopy) are
    pure rules in Models/MiniTimer.cs, run through ModelProbe. Rectangles are
    [left, top, width, height].
    """

    PRIMARY = [0, 0, 1920, 1040]
    SECOND = [1920, 0, 2560, 1400]
    LEFT_OF = [-1280, 0, 1280, 984]

    SPRINT_AWAY = {"op": "refresh", "sprint": True, "away": True}
    SPRINT_HERE = {"op": "refresh", "sprint": True, "away": False}
    BREAK_AWAY = {"op": "refresh", "break": True, "away": True}
    NOTHING = {"op": "refresh", "away": True}
    ASK = {"op": "ask", "sprint": True}
    DISMISS = {"op": "dismiss"}

    def walk(self, *steps):
        from core.model_probe import probe
        return [state["open"] for state in probe({"cmd": "mini-timer-state", "steps": list(steps)})["after"]]

    def place(self, saved=None, areas=None, primary=None, **extra):
        from core.model_probe import probe
        areas = [self.PRIMARY] if areas is None else areas
        request = {"cmd": "mini-timer-place", "workAreas": areas,
                   "primary": self.PRIMARY if primary is None else primary, **extra}
        if saved is not None:
            request["savedLeft"], request["savedTop"] = saved
        place = probe(request)["place"]
        return None if place is None else place[:2]

    def words(self, **request):
        from core.model_probe import probe
        return probe({"cmd": "mini-timer-copy", **request})

    # ------------------------------------------------------- when it is open

    def test_it_opens_by_itself_when_basalt_goes_out_of_the_way_during_a_sprint(self):
        assert self.walk(self.SPRINT_HERE, self.SPRINT_AWAY) == [False, True]

    def test_it_goes_again_when_the_main_window_comes_back(self):
        assert self.walk(self.SPRINT_AWAY, self.SPRINT_HERE) == [True, False], \
            "one countdown on screen is enough"

    def test_it_stays_through_the_break_and_closes_when_nothing_is_running(self):
        assert self.walk(self.SPRINT_AWAY, self.BREAK_AWAY, self.NOTHING) == [True, True, False]

    def test_it_never_opens_when_nothing_is_running(self):
        assert self.walk(self.NOTHING, {"op": "ask"}, {"op": "refresh", "away": False}) == [False, False, False]

    def test_with_the_switch_off_it_does_not_open_by_itself_but_can_be_asked_for(self):
        off = {**self.SPRINT_AWAY, "switch": False}
        assert self.walk(off, self.ASK, off) == [False, True, True]

    def test_switching_it_off_closes_one_that_opened_by_itself(self):
        assert self.walk(self.SPRINT_AWAY, {**self.SPRINT_AWAY, "switch": False}) == [True, False]

    def test_asked_for_it_stays_while_the_main_window_is_in_front(self):
        assert self.walk(self.SPRINT_HERE, self.ASK, self.SPRINT_HERE, self.SPRINT_AWAY, self.SPRINT_HERE,
                         {"op": "refresh", "break": True}, self.NOTHING) \
            == [False, True, True, True, True, True, False]

    def test_the_close_button_hides_it_for_the_rest_of_that_sprint(self):
        assert self.walk(self.SPRINT_AWAY, self.DISMISS, self.SPRINT_HERE, self.SPRINT_AWAY, self.BREAK_AWAY) \
            == [True, False, False, False, False], "closed by hand, it must not come back by itself"

    def test_the_next_sprint_starts_fresh(self):
        assert self.walk(self.SPRINT_AWAY, self.DISMISS, self.BREAK_AWAY, self.SPRINT_AWAY) \
            == [True, False, False, True]
        assert self.walk(self.SPRINT_AWAY, self.DISMISS, self.NOTHING, self.SPRINT_AWAY) \
            == [True, False, False, True]

    def test_asking_brings_back_one_that_was_closed_by_hand(self):
        assert self.walk(self.SPRINT_AWAY, self.DISMISS, self.ASK, self.SPRINT_HERE) == [True, False, True, True]

    def test_the_close_button_closes_one_that_was_asked_for(self):
        assert self.walk(self.ASK, self.DISMISS, self.SPRINT_AWAY) == [True, False, False]

    def test_asking_during_a_break_opens_it(self):
        assert self.walk({"op": "ask", "break": True}, self.NOTHING) == [True, False]

    # ------------------------------------------------------- where it opens

    def test_it_first_opens_in_the_bottom_right_corner_of_the_primary_screen(self):
        assert self.place() == [1920 - 230 - 24, 1040 - 76 - 24]
        assert self.place(areas=[self.LEFT_OF, self.PRIMARY, self.SECOND]) == [1666, 940], \
            "the primary screen, whichever order the screens are reported in"

    def test_it_opens_exactly_where_it_was_left(self):
        assert self.place([300, 120]) == [300, 120]
        assert self.place([2400, 700], areas=[self.PRIMARY, self.SECOND]) == [2400, 700]
        assert self.place([-900, 50], areas=[self.PRIMARY, self.LEFT_OF]) == [-900, 50]

    def test_it_can_sit_flush_against_an_edge(self):
        assert self.place([0, 0]) == [0, 0]
        assert self.place([1920 - 230, 1040 - 76]) == [1690, 964]

    def test_a_screen_that_is_gone_brings_it_onto_the_nearest_one(self):
        left, top = self.place([2400, 700], areas=[self.PRIMARY])
        assert [left, top] == [1690, 700], "moved fully inside the remaining screen"
        left, top = self.place([-900, 50], areas=[self.PRIMARY])
        assert [left, top] == [0, 50]

    def test_it_is_pulled_back_when_left_partly_off_screen(self):
        assert self.place([-100, -30]) == [0, 0]
        assert self.place([1900, 1030]) == [1690, 964]

    @pytest.mark.parametrize("saved", [["nan", 100], [100, "inf"], ["inf", "inf"]])
    def test_a_damaged_position_falls_back_to_the_first_run_corner(self, saved):
        assert self.place(saved) == [1666, 940]

    def test_a_position_far_off_every_screen_still_lands_on_one(self):
        left, top = self.place([1e9, -1e9])
        assert 0 <= left <= 1920 - 230 and 0 <= top <= 1040 - 76

    def test_at_150_percent_the_bigger_window_still_fits_inside(self):
        # The window reports its size in screen pixels: 230 x 76 at 150% is 345 x 114.
        placed = self.place(size=[345, 114], gap=36)
        assert placed == [1920 - 345 - 36, 1040 - 114 - 36]
        assert self.place([1800, 1000], size=[345, 114]) == [1575, 926]

    def test_no_screen_reported_places_nothing(self):
        assert self.place(areas=[], primary=[0, 0, 0, 0]) is None

    def test_a_screen_smaller_than_the_timer_keeps_its_top_left_corner_reachable(self):
        tiny = [0, 0, 200, 60]
        assert self.place([500, 500], areas=[tiny], primary=tiny) == [0, 0]

    def test_it_is_roughly_230_by_76_and_has_no_position_until_it_is_moved(self):
        from core.model_probe import probe
        result = probe({"cmd": "mini-timer-place", "primary": self.PRIMARY, "workAreas": [self.PRIMARY]})
        assert (result["width"], result["height"]) == (230, 76)
        assert result["savedByDefault"] is False

    # ---------------------------------------------------------- what it says

    def test_a_sprint_names_its_shield_and_a_break_says_break(self):
        for shield in ("Soft", "Firm", "Sealed"):
            assert self.words(shield=shield)["title"] == shield
            assert self.words(shield=shield, onBreak=True)["title"] == "Break", \
                "during a break the sprint's shield is down, so it is not named"

    def test_the_plan_is_one_line_and_a_break_shows_none(self):
        assert self.words(plan="  Write chapter 3 ")["planLine"] == "Write chapter 3"
        assert self.words(plan="")["planLine"] == ""
        assert self.words(plan="Write chapter 3", onBreak=True)["planLine"] == ""

    def test_a_screen_reader_hears_what_the_figures_count(self):
        assert self.words(remainingSeconds=840)["countdownName"] == "14 minutes left in this sprint"
        assert self.words(remainingSeconds=299, onBreak=True)["countdownName"] == "Break · 4:59"

    def test_its_words(self):
        said = self.words()
        assert said["openLabel"] == "Mini timer"
        assert said["switchLabel"] == "Show the mini timer when Basalt is out of the way"
        assert said["openBasalt"] == "Open Basalt"
        assert said["switchOnByDefault"] is True
        for key, line in said.items():
            if isinstance(line, str):
                assert "!" not in line, (key, line)
        for word in ("end the sprint", "End sprint", "Cancel"):
            assert word not in said["hide"], "the close button hides the timer; it does not end anything"


class TestOneTimeFormat:
    """
    Overhaul item 20: Today wrote "ends 10:10 AM" while Plans, the sleep
    window and Settings wrote "18:00" and "d MMM, HH:mm" whatever the PC was
    set to. Models/TimeText.cs is now the one place a shown time or date is
    formatted, and the one rule for reading a typed time. Run through
    ModelProbe for a 12-hour PC (en-US) and two 24-hour ones (en-GB, de-DE).
    """

    WHEN = "2026-11-14T22:05:00"

    @staticmethod
    def _plain(value):
        # Windows may put a narrow no-break space before AM and PM.
        return value.replace(" ", " ").replace(" ", " ") if isinstance(value, str) else value

    def text(self, culture, when=None, **extra):
        from core.model_probe import probe
        out = probe({"cmd": "time-text", "culture": culture, "when": when or self.WHEN, **extra})
        return {k: self._plain(v) for k, v in out.items()}

    def parse(self, culture, typed):
        from core.model_probe import probe
        return probe({"cmd": "time-text-parse", "culture": culture, "text": typed})

    def test_a_twelve_hour_pc_reads_twelve_hour_everywhere(self):
        text = self.text("en-US")
        assert text["time"] == text["time_of_day"] == text["minute_of_day"] == "10:05 PM"
        assert text["date"] == "11/14/2026"
        assert text["date_and_time"] == "11/14/2026, 10:05 PM"
        assert text["day_and_month"] == "November 14"

    @pytest.mark.parametrize("culture, date, day_and_month", [
        ("en-GB", "14/11/2026", "14 November"),
        ("de-DE", "14.11.2026", "14. November"),
    ])
    def test_a_twenty_four_hour_pc_reads_twenty_four_hour_everywhere(self, culture, date, day_and_month):
        text = self.text(culture)
        assert text["time"] == text["time_of_day"] == text["minute_of_day"] == "22:05"
        assert text["date"] == date
        assert text["date_and_time"] == f"{date}, 22:05"
        assert text["day_and_month"] == day_and_month

    @pytest.mark.parametrize("culture", ["en-US", "en-GB", "de-DE"])
    def test_history_writes_the_same_time_and_date(self, culture):
        text = self.text(culture)
        assert text["history_time"] == text["time"] and text["history_date"] == text["date"]

    def test_a_text_box_holds_what_a_keyboard_types(self):
        from core.model_probe import probe
        raw = probe({"cmd": "time-text", "culture": "en-US", "when": self.WHEN})
        assert raw["typed"] == "10:05 PM", "an ordinary space, so the box's text can be retyped"

    @pytest.mark.parametrize("culture, example", [("en-US", "10:00 PM"), ("en-GB", "22:00"), ("de-DE", "22:00")])
    def test_the_hint_and_the_error_give_an_example_in_the_pcs_format(self, culture, example):
        text = self.text(culture, when="2026-11-14T22:00:00", typedText=" soon ")
        assert text["hint"] == text["sleep_hint"] == f"Type a time such as {example}."
        assert text["not_a_time"] == f"\"soon\" isn't a valid time. Type it like {example}."
        assert "HH:mm" not in text["hint"] + text["not_a_time"]

    @pytest.mark.parametrize("culture", ["en-US", "en-GB", "de-DE"])
    @pytest.mark.parametrize("typed, minutes", [
        ("22:30", 22 * 60 + 30),        # 24-hour, on every PC
        ("06:00", 6 * 60),
        ("6:00", 6 * 60),
        ("2230", 22 * 60 + 30),
        ("10:30 PM", 22 * 60 + 30),     # 12-hour, on every PC
        ("10:30 PM", 22 * 60 + 30),  # as Windows itself writes it
        ("10pm", 22 * 60),
        ("12:00 AM", 0),
        (" 23:59 ", 23 * 60 + 59),
    ])
    def test_a_typed_time_is_read_in_either_format(self, culture, typed, minutes):
        assert self.parse(culture, typed) == {"ok": True, "minutes": minutes}

    @pytest.mark.parametrize("culture", ["en-US", "en-GB", "de-DE"])
    @pytest.mark.parametrize("typed", ["", "   ", "soon", "25:00", "24:00", "22:75", "14/11/2026", "2026-11-14", "7"])
    def test_what_is_not_a_time_of_day_is_refused(self, culture, typed):
        assert self.parse(culture, typed) == {"ok": False, "minutes": None}

    @pytest.mark.parametrize("culture", ["en-US", "en-GB", "de-DE"])
    @pytest.mark.parametrize("minute", [0, 6 * 60 + 5, 12 * 60, 17 * 60, 23 * 60 + 59])
    def test_what_basalt_shows_it_can_read_back(self, culture, minute):
        from core.model_probe import probe
        when = f"2026-11-14T{minute // 60:02d}:{minute % 60:02d}:00"
        shown = probe({"cmd": "time-text", "culture": culture, "when": when})
        for key in ("typed", "time"):      # the box's text, and the raw form with Windows' own space
            assert self.parse(culture, shown[key]) == {"ok": True, "minutes": minute}, (key, shown[key])

    def test_a_schedule_reads_in_the_pcs_format(self):
        from core.model_probe import probe
        request = {"cmd": "schedule-text-in", "start": "2026-09-28T17:00:00", "now": "2026-09-28T09:00:00"}
        us = {k: self._plain(v) for k, v in probe({**request, "culture": "en-US"}).items()}
        assert us == {"time": "5:00 PM", "next_up": "Next: tonight 5:00 PM, Homework evening"}
        de = probe({**request, "culture": "de-DE"})
        assert de == {"time": "17:00", "next_up": "Next: tonight 17:00, Homework evening"}

    def test_the_sleep_editor_names_times_as_the_pc_writes_them(self):
        from core.model_probe import probe
        saved = {"savedStart": 22 * 60, "savedEnd": 6 * 60}
        ok = probe({"cmd": "sleep-window-done", "start": "11:30 PM", "end": "7:15", "culture": "en-US", **saved})
        assert ok["outcome"] == "Save" and (ok["start"], ok["end"]) == (23 * 60 + 30, 7 * 60 + 15)
        assert ok["message"] == "Sleep window saved: 11:30 PM to 7:15 AM."
        bad = probe({"cmd": "sleep-window-done", "start": "soon", "end": "06:00", "culture": "en-US", **saved})
        assert bad["message"] == "Those times weren't saved. The sleep window is still 10:00 PM to 6:00 AM."
        assert bad["problem"] == "\"soon\" isn't a valid time. Type it like 10:00 PM."
        same = probe({"cmd": "sleep-window-done", "start": "10:00 PM", "end": "6:00 AM", "culture": "en-US", **saved})
        assert same["outcome"] == "Unchanged", "the saved window, as the box shows it, is not an edit"


class TestCopyThatWasNotTrueAsWritten:
    """
    Overhaul item 21. Each of these said something the build did not do: the
    tray balloon claimed "Still guarding" with nothing guarded, the trial
    notice said "tomorrow" in the final hours, Delete everything promised a
    seat was freed that offline is not, and the sprint-complete notice wrote
    "Momentum 196.0". The real sentences (Models/ShellCopy.cs) through ModelProbe.
    """

    def copy(self, **state):
        from core.model_probe import probe
        out = probe({"cmd": "shell-copy", **state})
        return {k: v.replace(" ", " ") if isinstance(v, str) else v for k, v in out.items()}

    def test_closing_to_the_tray_only_claims_what_is_running(self):
        idle = self.copy()["closed_to_tray"]
        assert "guard" not in idle.lower() and "sprint" not in idle and "sleep window" not in idle
        assert idle.startswith("Basalt is still running in the tray.")
        assert self.copy(sprintRunning=True)["closed_to_tray"].startswith("Your sprint is still running.")
        assert self.copy(sleepWindowOpen=True)["closed_to_tray"].startswith("The sleep window is still open.")
        both = self.copy(sprintRunning=True, sleepWindowOpen=True)["closed_to_tray"]
        assert both.startswith("Your sprint is still running.")
        for text in (idle, both):
            assert "reopen" in text and "!" not in text

    @pytest.mark.parametrize("now, ends, expected", [
        ("2026-11-19T09:00:00", "2026-11-19T18:05:00", "Your free trial ends today at 6:05 PM"),
        ("2026-11-19T17:50:00", "2026-11-19T18:05:00", "Your free trial ends today at 6:05 PM"),
        ("2026-11-19T21:00:00", "2026-11-20T09:10:00", "Your free trial ends tomorrow at 9:10 AM"),
    ])
    def test_the_trial_notice_says_today_when_it_is_today(self, now, ends, expected):
        assert self.copy(now=now, trialEnds=ends)["trial_ending"] == expected

    def test_the_trial_notice_writes_the_time_as_the_pc_does(self):
        text = self.copy(now="2026-11-19T09:00:00", trialEnds="2026-11-19T18:05:00", culture="de-DE")
        assert text["trial_ending"] == "Your free trial ends today at 18:05"

    @pytest.mark.parametrize("momentum, shown", [(196.0, "196"), (195.5, "196"), (0.0, "0"), (12.4, "12")])
    def test_momentum_is_a_whole_number_in_the_sprint_complete_notice(self, momentum, shown):
        assert self.copy(minutes=45, momentum=momentum)["sprint_complete"] == f"45 minutes done. Momentum {shown}."

    def test_delete_everything_promises_only_an_attempt_and_reports_the_result(self):
        text = self.copy()
        assert "will try to free this PC's seat first" in text["delete_seat_line"]
        assert "is freed" not in text["delete_seat_line"]
        assert "seat was freed" in text["seat_released"]
        assert "could not be reached" in text["seat_not_released"]
        assert "still holds one of your license's seats" in text["seat_not_released"]
        for sentence in text.values():
            assert "!" not in sentence and "licence" not in sentence

    def test_one_thing_has_one_name(self):
        text = self.copy()
        assert "blocklist" in text["data_loss_warning"] and "block list" not in text["data_loss_warning"]
        assert text["apps_on_blocklist"] == "apps on the blocklist"
        assert text["keep_sleep_window"].endswith("to keep your sleep window.")
        assert text["cancelled_caption"] == "Sprint canceled.", "American spelling in customer text"
