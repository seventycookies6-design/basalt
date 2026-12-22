"""Temporary: pictures of every screen, for the Linux port. Removed before merge."""
import datetime as dt
import json
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))

from config import SETTINGS_PATH  # noqa: E402
from core.diagnostics import DiagnosticLogger  # noqa: E402
from core.settings_guard import preserve_user_settings  # noqa: E402
from desktop.app_controller import DesktopController  # noqa: E402

OUT = Path("winshots")


def iso(t):
    return t.strftime("%Y-%m-%dT%H:%M:%SZ")


def seed(theme, **extra):
    now = dt.datetime.now(dt.timezone.utc)
    sessions = []
    for day in range(45, -1, -1):
        for n in range([1, 2, 0, 3, 1, 2, 1][day % 7]):
            start = now - dt.timedelta(days=day, hours=2 + 2 * n)
            minutes = [25, 45, 60][(day + n) % 3]
            done = (day + n) % 6 != 0
            sessions.append({
                "StartedUtc": iso(start),
                "EndedUtc": iso(start + dt.timedelta(minutes=minutes if done else 8)),
                "PlannedMinutes": minutes, "Shield": 1 + (day + n) % 3, "Completed": done,
                "AppsClosed": day % 4, "NudgesSent": n, "TurnedBack": day % 2,
                "Intention": "Chapter 4 notes" if n == 0 else "",
                "Journal": "Finished the outline" if day % 3 == 0 else "",
            })
    app = lambda name, p: {"Name": name, "ProcessName": p, "IsEnabled": True}  # noqa: E731
    s = {
        "FirstRunCompleted": True, "Theme": theme, "Sessions": sessions, "MomentumScore": 186.0,
        "CurrentStreak": 8, "DailyGoalKind": 1, "DailyGoalTarget": 90,
        "LastSessionDayLocal": now.strftime("%Y-%m-%dT00:00:00"),
        "ActiveProfileId": "a1",
        "Profiles": [
            {"Id": "a1", "Name": "Default", "Apps": [app("Steam", "steam"), app("Discord", "discord"), app("Spotify", "spotify")],
             "Sites": ["youtube.com", "reddit.com"]},
            {"Id": "a2", "Name": "Exams", "Apps": [app("Steam", "steam")], "Sites": []},
        ],
        "IsSleepBlockEnabled": True,
    }
    s.update(extra)
    SETTINGS_PATH.parent.mkdir(parents=True, exist_ok=True)
    SETTINGS_PATH.write_text(json.dumps(s, indent=1), encoding="utf-8")


class Shots:
    def __init__(self):
        self.log = DiagnosticLogger("winshots")
        self.ctrl = DesktopController(self.log)

    def shot(self, name):
        from core.diagnostics import ScreenCapture
        time.sleep(0.5)
        ScreenCapture.capture_window(self.ctrl.hwnd, OUT / f"{name}.png", name)
        print("shot", name, flush=True)

    def screen(self, name):
        from core.diagnostics import ScreenCapture
        time.sleep(0.4)
        ScreenCapture.capture_screen(OUT / f"{name}.png")

    def attempt(self, what, *steps):
        for step in steps:
            try:
                step()
            except Exception as exc:  # noqa: BLE001
                print(f"SKIP {what}: {str(exc)[:200]}", flush=True)
                self.shot(f"skip-{what}")
                return

    def open(self, theme, extra_args=None, first=False, size=None, **extra):
        self.ctrl.kill_stray_instances()
        if first:
            self.ctrl.launch_app(clean_state=True, show_first_run=True, dev_fields=False)
        else:
            seed(theme, **extra)
            self.ctrl.launch_app(clean_state=False, dev_fields=False, extra_args=extra_args)
        self.ctrl.connect_window()
        time.sleep(1.5)
        self.ctrl.focus()
        if size:
            import ctypes
            ctypes.windll.user32.MoveWindow(self.ctrl.hwnd, 40, 20, *size, True)
            time.sleep(0.6)

    def tree(self, name):
        import io
        from contextlib import redirect_stdout
        out = io.StringIO()
        with redirect_stdout(out):
            self.ctrl.window.print_control_identifiers(depth=14)
        (OUT / f"{name}.txt").write_text(out.getvalue(), encoding="utf-8")

    def pages(self, t):
        c = self.ctrl
        from pywinauto import mouse

        def wheel(by):
            r = c.window.rectangle()
            mouse.scroll(coords=((r.left + r.right) // 2 + 100, (r.top + r.bottom) // 2), wheel_dist=by)

        self.shot(f"{t}-today")
        self.attempt(f"{t}-setup", lambda: c.click("SprintOptionsToggle"), lambda: self.shot(f"{t}-setup-panel"),
                     lambda: c.click("SetupPanelDone"))
        self.attempt(f"{t}-momentum", lambda: c.click("TodayProgressToggle"), lambda: self.shot(f"{t}-today-progress"))
        self.attempt(f"{t}-plans", lambda: c.navigate_to_tab("Plans"), lambda: self.shot(f"{t}-plans"),
                     lambda: c.choose("PlansSchedulesTab"), lambda: self.shot(f"{t}-plans-schedules"),
                     lambda: c.click("AddScheduleButton"), lambda: self.shot(f"{t}-plans-add-schedule"),
                     lambda: c.click("CancelScheduleButton"),
                     lambda: c.click("EditSleepBlockingButton"), lambda: self.shot(f"{t}-plans-sleep"),
                     lambda: c.click("SleepEditorDoneButton"))
        self.attempt(f"{t}-presets", lambda: c.choose("PlansPresetsTab"), lambda: self.shot(f"{t}-plans-presets"),
                     lambda: c.click("NewTemplateButton"), lambda: self.shot(f"{t}-plans-new-template"),
                     lambda: c.click("CancelTemplateButton"))
        self.attempt(f"{t}-blocklists", lambda: c.choose("PlansBlocklistsTab"), lambda: self.shot(f"{t}-plans-blocklists"),
                     lambda: c.click("EditBlocklist_Default"), lambda: self.shot(f"{t}-plans-blocklist-edit"),
                     lambda: wheel(-10), lambda: self.shot(f"{t}-plans-blocklist-edit-2"),
                     lambda: wheel(-30), lambda: self.shot(f"{t}-plans-blocklist-edit-3"))
        self.attempt(f"{t}-history", lambda: c.navigate_to_tab("History"), lambda: self.shot(f"{t}-history"),
                     lambda: wheel(-6), lambda: self.shot(f"{t}-history-2"), lambda: wheel(-30),
                     lambda: self.shot(f"{t}-history-3"))
        self.attempt(f"{t}-settings", lambda: c.navigate_to_tab("Settings"), lambda: self.shot(f"{t}-settings"))
        for group in ("Focus", "App", "Notifications", "Data", "About"):
            self.attempt(f"{t}-settings-{group}", lambda: c.choose(f"SettingsNav_{group}"),
                         lambda: self.shot(f"{t}-settings-{group.lower()}"), lambda: wheel(-30),
                         lambda: self.shot(f"{t}-settings-{group.lower()}-end"))

    def sprints(self):
        c = self.ctrl
        for shield in ("Soft", "Firm", "Sealed"):
            self.open(1, extra_args=["--short-sprints"] if shield == "Soft" else None)
            self.attempt(f"sprint-{shield}", lambda: c.select_shield(shield), lambda: self.shot(f"ready-{shield}"),
                         c.start_sprint, lambda: time.sleep(2), lambda: self.shot(f"running-{shield}"))
            if shield == "Soft":
                self.attempt("details", lambda: c.click("SprintDetailsToggle"), lambda: self.shot("running-details"))
                time.sleep(75)
                self.shot("complete")
                self.attempt("break", lambda: c.click("DismissJournalButton"), lambda: self.shot("complete-after"))
                continue
            self.attempt(f"end-{shield}", lambda: time.sleep(16), lambda: self.shot(f"running-{shield}-later"),
                         lambda: c.click("StopSprintButton"), lambda: self.shot(f"end-panel-{shield}"),
                         lambda: time.sleep(9), lambda: self.shot(f"end-panel-{shield}-ready"))


def main():
    OUT.mkdir(exist_ok=True)
    s = Shots()
    s.open(0, first=True)
    s.shot("first-1-terms")
    s.attempt("first", s.ctrl.accept_terms_if_shown, lambda: s.shot("first-2"),
              lambda: s.ctrl.click("FirstRunNextButton"), lambda: s.shot("first-3"),
              lambda: s.ctrl.click("FirstRunNextButton"), lambda: s.shot("first-4"),
              lambda: s.ctrl.click("FirstRunNextButton"), lambda: s.shot("first-5"))
    s.open(1)
    s.attempt("tree", lambda: s.tree("tree-today"))
    s.pages("dark")
    s.open(2)
    s.pages("light")
    s.open(1, size=(820, 620))
    s.shot("small-today")
    s.open(1, size=(1500, 950))
    s.shot("wide-today")
    s.sprints()
    s.ctrl.close_app()


if __name__ == "__main__":
    with preserve_user_settings():
        main()
