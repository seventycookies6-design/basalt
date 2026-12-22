"""
Capture the app for the site: a running sprint and History, in both themes.

Run it in a VM's desktop session after a Release build. Set the VM's clock to a
Sunday afternoon first: the sample sprints then fill "This week", and no sleep
block is on. Real settings are backed up and restored around it.

    python automation/capture/capture_screens.py [output folder]
"""
import ctypes
import sys
import time
from pathlib import Path

AUTOMATION = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(AUTOMATION), str(AUTOMATION / "capture")]

from audit_layouts import seed_sample_data  # noqa: E402
from core.settings_guard import preserve_user_settings  # noqa: E402
from desktop.app_controller import DesktopController  # noqa: E402

OUT = Path(sys.argv[1] if len(sys.argv) > 1 else AUTOMATION.parent / "reports" / "site-captures")


class Printer:
    def log(self, message):
        print(message, flush=True)

    def __getattr__(self, _):
        return lambda *a, **k: None


def grab(app, name):
    ctypes.windll.user32.SetCursorPos(1900, 1000)  # no tooltip or hover in the picture
    time.sleep(1.5)
    image = app.window.capture_as_image()
    width, height = image.size
    image.crop((8, 2, width - 8, height - 8)).save(OUT / f"{name}.png")  # without the resize border


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    with preserve_user_settings():
        for theme in ("light", "dark"):
            seed_sample_data(theme)
            app = DesktopController(Printer())
            app.launch_app(clean_state=False, show_first_run=False, dev_fields=False)
            try:
                app.connect_window()
                time.sleep(2)
                ctypes.windll.user32.MoveWindow(app.window.handle, 120, 60, 1100, 780, True)
                app.focus(force=True)
                app.navigate_to_tab("History")
                grab(app, f"history-{theme}")
                app.navigate_to_tab("Today")
                app.set_text("IntentionInput", "Finish the essay conclusion")
                app.choose("SprintLength_45")
                app.start_sprint(confirm_open_apps=True)
                time.sleep(4)
                grab(app, f"sprint-{theme}")
            finally:
                app.close_app()


if __name__ == "__main__":
    main()
