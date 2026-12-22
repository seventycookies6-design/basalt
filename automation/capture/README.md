# Making the site's product captures

The homepage shows two real screens: a running sprint and History, each in a
light and a dark file in `Website/media/`. No test can tell that a picture
still matches the app, so retake them before publishing the site if either
screen has changed, and check that the alt text still gives the right numbers.

Everything here runs **inside a VM's desktop session**, never on someone's
desk: it moves windows and starts sprints.

1. Raise the VM to 1920x1080, or the app window is clipped.
2. Build Release, and set the clock to a Sunday afternoon, so the sample
   sprints fill "This week" and no sleep block is on.
3. Run `python automation/capture/capture_screens.py`.
4. Copy the four files over the ones in `Website/media/`.
5. Set the clock back, and delete the future-dated file in
   `%APPDATA%\FlowShield\logs`. The UI tests read the newest log by name, so
   every test that checks the log fails while it's there.

## What the sample data is, and is not

`seed_sample_data.py` invents the history — three well-known apps and thirteen
sprints with a student's journal lines — and writes it through the settings
file's own unprotected envelope (`Protected: false`), which `SettingsService.Load`
already supports. **Nothing in the resulting screenshots is drawn by anything
but the shipped app.** Momentum and the streak are computed with the app's own
rules rather than typed in, so the numbers on screen agree with each other and
with the trend chart.

It is never a real blocklist and never a real licence: the app is in its free
trial in every capture.

## Layout audit captures

`audit_layouts.py` captures the main pages and overlays from the local Release
build at the supported review sizes. It reuses the sample blocklist and sprint
history, selects the requested appearance, and restores the real AppData and
trial settings when it exits. Its HTML index groups PNGs by page and labels the
actual window DIP and physical pixel size.

By default, sizes that fit the current work area use the on-screen capture path;
larger sizes use `automation/probe/LayoutProbe`, which starts the real WPF app
in-process and renders its content without a display-sized window. Use
`--offscreen` to force every requested size through that renderer. Offscreen
pages with scrollable content also get a `-full` PNG, and the index marks those
images as offscreen.

Build and run a focused audit from the repository root:

```powershell
cd DesktopApp; dotnet build -c Release; cd ..
python automation/capture/audit_layouts.py --sizes laptop-125,ultrawide-125 --theme dark
python automation/capture/audit_layouts.py --offscreen --sizes 1080p-125,ultrawide-125 --theme dark
```

Use `--sizes` and `--pages` with comma-separated labels to narrow a run,
`--theme dark|light|both` to select appearance, or `--out DIR` to choose where
the review sheet is written. By default, output goes to a timestamped folder
under `reports/ui-audit/` (gitignored).
