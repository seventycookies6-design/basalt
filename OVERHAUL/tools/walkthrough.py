"""Drive Basalt through its main flows and screenshot every step.

The overhaul's click-through: the layout audit captures pages at rest, this
captures what happens when someone actually uses them. Run it inside the VM's
desktop session, from the repo root, against a Release build:

    python OVERHAUL\\tools\\walkthrough.py C:\\basalt\\captures\\walk [step,step,...]

Each step is independent and logs PASS or FAIL with the reason, so one broken
flow doesn't hide the rest. Real settings are backed up and restored.
"""
from __future__ import annotations

import ctypes
import subprocess
import sys
import time
import traceback
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "automation"))
sys.path.insert(0, str(REPO / "automation" / "tests" / "tier3"))
sys.path.insert(0, str(REPO / "automation" / "capture"))

from PIL import ImageGrab  # noqa: E402
from core.settings_guard import preserve_user_settings  # noqa: E402
from desktop.app_controller import DesktopController  # noqa: E402

OUT = Path(sys.argv[1] if len(sys.argv) > 1 else r"C:\basalt\captures\walk")
ONLY = set(sys.argv[2].split(",")) if len(sys.argv) > 2 else None
THEME = sys.argv[3] if len(sys.argv) > 3 else "dark"
OUT.mkdir(parents=True, exist_ok=True)
RESULTS: list[tuple[str, str, str]] = []


class Quiet:
    def info(self, message):
        print("   ", message, flush=True)

    log = info

    def __getattr__(self, _name):
        return lambda *a, **k: None


def note(message: str) -> None:
    print(message, flush=True)


def shot(app, name: str, *, whole_screen: bool = False, settle: float = 0.9) -> None:
    time.sleep(settle)
    if whole_screen or app is None:
        ImageGrab.grab(all_screens=True).save(OUT / f"{name}.png")
    else:
        app.window.capture_as_image().save(OUT / f"{name}.png")
    note(f"    shot {name}")


def seed(first_run_completed: bool = True) -> None:
    from audit_layouts import seed_sample_data
    seed_sample_data(THEME, first_run_completed=first_run_completed)


def launch(*, clean: bool = False, first_run: bool = False, extra=None, short_timers: bool = True):
    app = DesktopController(Quiet())
    app.launch_app(clean_state=clean, show_first_run=first_run, dev_fields=False,
                   extra_args=extra or [], short_timers=short_timers)
    app.connect_window()
    time.sleep(2.0)
    ctypes.windll.user32.MoveWindow(app.window.handle, 120, 40, 1536, 900, True)
    time.sleep(0.8)
    app.focus(force=True)
    return app


def close(app) -> None:
    try:
        app.close_app()
    except Exception:
        pass
    subprocess.run(["taskkill", "/im", "FlowShield.exe", "/f"], capture_output=True)
    time.sleep(1.5)


def click_if(app, auto_id: str, timeout: float = 2.0) -> bool:
    if app.exists(auto_id, timeout=timeout, open_editors=False):
        app.click(auto_id)
        return True
    return False


# --------------------------------------------------------------------------- steps

def first_run():
    """A brand-new install: terms, the three welcome steps, the first Today."""
    app = launch(clean=True, first_run=True)
    try:
        shot(app, "01-terms-gate")
        assert click_if(app, "AcceptTermsButton", 6), "no terms gate on a clean install"
        app.element("FirstRunStepText", timeout=10)
        shot(app, "02-first-run-step1")
        note("    step text: " + app.text_of("FirstRunStepText"))
        app.click("FirstRunNextButton")
        shot(app, "03-first-run-step2")
        app.click("FirstRunNextButton")
        shot(app, "04-first-run-step3")
        if not click_if(app, "FirstRunFinishButton", 2):
            click_if(app, "FirstRunStartButton", 2)
        shot(app, "05-today-after-first-run")
    finally:
        close(app)


def first_run_keyboard():
    """The welcome from the keyboard: Enter goes forward at every step and never skips."""
    from pywinauto.keyboard import send_keys
    app = launch(clean=True, first_run=True)
    try:
        assert click_if(app, "AcceptTermsButton", 6), "no terms gate on a clean install"
        app.element("FirstRunStepText", timeout=10)
        time.sleep(1.0)
        for expected in ("Step 2 of 3", "Step 3 of 3"):
            app.focus(force=True)
            send_keys("{ENTER}")
            time.sleep(1.0)
            assert app.exists("FirstRunStepText", timeout=2, open_editors=False), \
                f"Enter closed the welcome before {expected}"
            seen = app.text_of("FirstRunStepText")
            note("    after Enter: " + seen)
            assert seen == expected, f"Enter gave {seen!r}, expected {expected!r}"
        shot(app, "06-first-run-step3-by-keyboard")
        send_keys("{ESC}")
        time.sleep(1.0)
        assert not app.exists("FirstRunStepText", timeout=1.5, open_editors=False), "Escape should still skip"
    finally:
        close(app)


def setup_panel():
    """Today's setup panel: lengths, custom length, cycles, blocklist."""
    seed()
    app = launch()
    try:
        app.navigate_to_tab("Today")
        app.click("SprintOptionsToggle")
        shot(app, "10-setup-panel")
        app.choose("SprintLength_Custom")
        app.set_text("CustomMinutesInput", "37")
        shot(app, "11-setup-custom-37")
        app.set_text("CustomMinutesInput", "0")
        shot(app, "12-setup-custom-invalid")
        app.set_text("CustomMinutesInput", "37")
        app.choose("Cycle_3")
        shot(app, "13-setup-cycle-3")
        app.click("SetupPanelDone")
        shot(app, "14-today-after-setup")
        note("    summary: " + app.text_of("SprintOptionsSummary"))
        app.set_text("IntentionInput", "Finish the essay conclusion")
        shot(app, "15-plan-typed")
    finally:
        close(app)


def plans_editors():
    """Plans: the blocklist editor and app picker, schedule, template and sleep editors."""
    seed()
    app = launch()
    try:
        app.navigate_to_tab("Plans")
        app.open_blocklist_editor()
        shot(app, "20-blocklist-editor")
        try:
            app.set_text("AppSearchInput", "note")
            shot(app, "21-blocklist-search-note")
            app.set_text("AppSearchInput", "zzzqqq")
            shot(app, "22-blocklist-search-nothing")
            app.set_text("AppSearchInput", "")
        except Exception as exc:
            note(f"    app search: {exc}")
        try:
            app.set_text("NewSiteInput", "youtube.com")
            app.click("AddSiteButton")
            shot(app, "23-blocklist-site-added")
        except Exception as exc:
            note(f"    add site: {exc}")
        click_if(app, "BlocklistDoneButton")
        try:
            app.click("AddScheduleButton")
            shot(app, "24-schedule-editor")
            click_if(app, "CancelScheduleButton")
        except Exception as exc:
            note(f"    schedule editor: {exc}")
        try:
            app.click("NewTemplateButton")
            shot(app, "25-template-editor")
            click_if(app, "CancelTemplateButton")
        except Exception as exc:
            note(f"    template editor: {exc}")
        try:
            app.open_sleep_editor()
            shot(app, "26-sleep-editor")
            click_if(app, "SleepEditorDoneButton")
        except Exception as exc:
            note(f"    sleep editor: {exc}")
    finally:
        close(app)


def sprint_flow():
    """Start, run, finish (five-second sprint), the summary, the journal line, the break."""
    seed()
    app = launch(extra=["--short-sprints"])
    try:
        app.navigate_to_tab("Today")
        app.set_text("IntentionInput", "Finish the essay conclusion")
        app.choose("Shield_Firm")
        app.start_sprint(confirm_open_apps=True)
        shot(app, "30-sprint-running", settle=0.4)
        click_if(app, "SprintDetailsToggle", 1)
        shot(app, "31-sprint-details", settle=0.3)
        deadline = time.time() + 30
        while time.time() < deadline and not app.exists("SummaryMinutesValue", timeout=1, open_editors=False):
            time.sleep(0.5)
        shot(app, "32-sprint-summary")
        note("    summary: " + app.text_of("SummaryMinutesValue"))
        try:
            app.set_text("JournalInput", "Conclusion written and trimmed to the word limit.")
            shot(app, "33-journal-typed")
            app.click("SaveJournalButton")
            shot(app, "34-after-journal")
        except Exception as exc:
            note(f"    journal: {exc}")
        if click_if(app, "StartBreakButton", 2):
            shot(app, "35-break-running", settle=0.5)
            time.sleep(4)
            shot(app, "36-after-break")
        else:
            note("    no break offered")
    finally:
        close(app)


def end_early():
    """Ending a Firm sprint early: the grace window, then the typed phrase."""
    seed()
    app = launch()
    try:
        app.navigate_to_tab("Today")
        app.choose("Shield_Firm")
        app.start_sprint(confirm_open_apps=True)
        time.sleep(1)
        note("    end button: " + app.end_button_label())
        app.click("StopSprintButton")
        shot(app, "40-end-in-grace")
        if app.exists("StopSprintButton", timeout=1.5, open_editors=False):
            # Still running: the grace period was over, or the panel wants an answer.
            app.wait_out_grace_period()
            app.click("StopSprintButton")
            shot(app, "41-end-panel")
            try:
                app.set_text("EndPhraseInput", "end my sprint")
                shot(app, "42-end-phrase-typed")
                app.wait_until_control_enabled("EndAnywayButton", timeout=40)
                app.click("EndAnywayButton")
            except Exception as exc:
                note(f"    end panel: {exc}")
        shot(app, "43-after-ending-early")
    finally:
        close(app)


def soft_notice():
    """Shield I: a blocked app comes forward and the notice covers it."""
    from test_soft_shield import TestSoftShowsTheNotice as Soft
    helper = Soft()
    seed()
    app = launch()
    process = None
    try:
        app.navigate_to_tab("Plans")
        app.add_blocked_app(helper.TARGET)
        app.navigate_to_tab("Today")
        app.set_text("IntentionInput", "Finish the essay conclusion")
        app.choose("Shield_Soft")
        app.start_sprint(confirm_open_apps=True)
        time.sleep(1.5)
        process = helper._decoy()
        helper._bring_forward(process)
        overlay = helper._overlay()
        assert overlay is not None, "the Soft notice never appeared"
        shot(None, "50-soft-notice", whole_screen=True, settle=0.6)
        time.sleep(6)
        shot(None, "51-soft-notice-buttons-live", whole_screen=True, settle=0.2)
    finally:
        if process is not None:
            process.kill()
        close(app)


def firm_close():
    """Shield II: an open blocked app at Start, then one opened mid-sprint."""
    from test_soft_shield import TestSoftShowsTheNotice as Soft
    helper = Soft()
    seed()
    app = launch()
    opened = []
    try:
        app.navigate_to_tab("Plans")
        app.add_blocked_app(helper.TARGET)
        app.navigate_to_tab("Today")
        app.choose("Shield_Firm")
        opened.append(helper._decoy())
        app.focus(force=True)
        app.click("StartSprintButton")
        shot(app, "60-firm-open-apps-question")
        if not click_if(app, "CloseThemNowButton", 3):
            note("    no open-apps question")
        shot(app, "61-firm-after-closing", settle=2.5)
        opened.append(helper._decoy())
        shot(None, "62-firm-midsprint-warning", whole_screen=True, settle=2.0)
        shot(None, "63-firm-midsprint-after", whole_screen=True, settle=8.0)
        note("    sprint blocks text: " + (app.text_of("SprintBlocksText") if app.exists("SprintBlocksText", timeout=1, open_editors=False) else "(none)"))
    finally:
        for process in opened:
            try:
                process.kill()
            except Exception:
                pass
        close(app)


def overlays():
    """The on-screen band when Firm closes an app, and the mini timer while Basalt is minimised."""
    from test_soft_shield import TestSoftShowsTheNotice as Soft
    helper = Soft()
    seed()
    app = launch()
    decoy = None
    try:
        app.navigate_to_tab("Plans")
        app.add_blocked_app(helper.TARGET)
        app.navigate_to_tab("Today")
        app.set_text("IntentionInput", "Finish the essay conclusion")
        app.choose("Shield_Firm")
        app.start_sprint(confirm_open_apps=True)
        time.sleep(1.5)
        decoy = helper._decoy()
        shot(None, "64-band-closing", whole_screen=True, settle=2.0)
        shot(None, "65-band-closed", whole_screen=True, settle=4.5)
        app.focus(force=True)
        if click_if(app, "MiniTimerButton", 2):
            shot(None, "66-mini-timer-asked-for", whole_screen=True, settle=1.2)
        app.window.minimize()
        shot(None, "67-mini-timer-while-minimised", whole_screen=True, settle=2.0)
        app.window.restore()
        time.sleep(1.0)
    finally:
        if decoy is not None:
            try:
                decoy.kill()
            except Exception:
                pass
        close(app)


def history():
    """History: the explainer, and the journal export dialog."""
    seed()
    app = launch()
    try:
        app.navigate_to_tab("History")
        shot(app, "70-history")
        if click_if(app, "MomentumExplainerButton"):
            shot(app, "71-history-explainer")
        try:
            app.click("HistoryExportButton")
            shot(None, "72-history-export-dialog", whole_screen=True, settle=1.5)
            note("    dialog: " + str(app.dismiss_dialog()))
        except Exception as exc:
            note(f"    export: {exc}")
    finally:
        close(app)


def lock_screen():
    """Trial over: what a customer who hasn't paid sees, and that Start refuses."""
    seed()
    app = launch(extra=["--expire-trial"])
    try:
        app.element("TrialEndedText", timeout=12)
        shot(app, "80-lock-screen")
        app.set_text("LockLicenseKeyInput", "FS-AAAA-BBBB-CCCC-DDDD")
        app.click("LockActivateButton")
        shot(app, "81-lock-bad-key", settle=4.0)
        if app.exists("LockLicenseDetailText", timeout=2, open_editors=False):
            note("    detail: " + app.text_of("LockLicenseDetailText"))
    finally:
        close(app)


def recovery():
    """A damaged settings file: the notice on Today, and Restore a backup in Settings."""
    from config import SETTINGS_PATH
    app = launch(clean=True)
    try:
        app.navigate_to_tab("Plans")
        app.add_blocked_app("notepad")
        app.add_blocked_app("mspaint")
        time.sleep(1.0)
    finally:
        close(app)
    SETTINGS_PATH.write_text("this is not a settings file", encoding="utf-8")
    app = launch()
    try:
        app.navigate_to_tab("Today")
        note("    notice: " + app.text_of("RecoveryNoticeTitle") + " | " + app.text_of("RecoveryNoticeText"))
        shot(app, "90-recovery-notice")
        app.navigate_to_tab("Settings")
        app.click("SettingsNav_Data")
        app.click("BackupsToggle")
        shot(app, "91-settings-backups")
        app.navigate_to_tab("Today")
        app.click("RecoveryNoticeDismiss")
        app.wait_until_gone("RecoveryNoticeTitle")
    finally:
        close(app)


STEPS = [first_run, first_run_keyboard, setup_panel, plans_editors, sprint_flow, end_early, soft_notice,
         firm_close, overlays, history, lock_screen, recovery]


def main() -> None:
    with preserve_user_settings():
        for step in STEPS:
            if ONLY and step.__name__ not in ONLY:
                continue
            note(f"== {step.__name__}: {step.__doc__.strip()}")
            started = time.time()
            try:
                step()
                RESULTS.append((step.__name__, "PASS", f"{time.time() - started:.0f}s"))
            except Exception as exc:
                traceback.print_exc()
                RESULTS.append((step.__name__, "FAIL", f"{type(exc).__name__}: {exc}"[:300]))
                try:
                    ImageGrab.grab(all_screens=True).save(OUT / f"FAIL-{step.__name__}.png")
                except Exception:
                    pass
            subprocess.run(["taskkill", "/im", "FlowShield.exe", "/f"], capture_output=True)
            subprocess.run(["taskkill", "/im", "charmap.exe", "/f"], capture_output=True)
            time.sleep(1.5)
    note("\n== RESULTS")
    for name, outcome, detail in RESULTS:
        note(f"{outcome}  {name}  {detail}")


if __name__ == "__main__":
    main()
