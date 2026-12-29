# Rust app — Linux and Windows, egui

Read [the root AGENTS.md](../AGENTS.md) first. Both are previews (Linux #474,
Windows #473). Neither is offered to customers, so never add a site claim,
download link or purchase path. On Windows, `DesktopApp/` stays the product until
Miles and Keenan decide otherwise.

- `core/`: the rules, with no window, process or network code. Where they
  overlap, `DesktopApp/Models` is the source of truth.
- `app/src/windows/`: the Windows version of the files with the same names one
  folder up. Everything else is shared.
- `app/`: the window, `/proc`, launcher entries, notifications. The window copies
  the Windows app (`DesktopApp/Views`, `Styles/Theme.xaml`): when a screen changes
  there, change it here. `app/src/kit.rs` has the controls.

```bash
cargo test
cargo build && ./target/debug/basalt --data-dir /tmp/basalt-try
```

From Linux, `cargo clippy --target x86_64-pc-windows-gnu --all-targets` checks the
Windows code (it needs `mingw-w64`). CI runs its tests on real Windows.

`cargo test` doesn't rebuild the app, so run `cargo build` before trying it.
Always pass `--data-dir`: without it you use a person's real history in
`~/.local/share/basalt` or `%APPDATA%\Basalt Preview`.

## Decisions the code can't explain

The Windows ones are at the end.

- **On Linux it asks, never forces.** Most apps end on SIGTERM without offering to save, so the 10-second
  warning comes first and SIGKILL is never sent. An app that stays is reported.
- **No warning, no close.** If the notification fails, or the desktop says do not
  disturb is on, apps are left open. COSMIC and GNOME may not say, so check there.
- **Uncertain means left alone.** Flatpak and Snap apps match by id only. Web
  apps and Steam games aren't listed, because their launcher starts the whole
  browser or Steam. Java and Wine programs can't be told apart, so they are
  protected.
- **Enforcement has its own thread.** Wayland stops drawing a hidden window, so
  nothing may depend on a frame.
- **Closing the window minimises it** while a sprint, schedule or sleep blocking
  needs Basalt, because there is no tray icon. Quit is in Settings.
- **What can't match Windows.** Segoe can't be shipped, so text is Selawik
  (Microsoft's open stand-in with the same widths) and icons come from the open
  Fluent set (`app/assets/build_icons.py`). Wayland doesn't let an app put a
  window on top, see which app is in front, or read a browser's title, so there
  is no mini timer, full-screen notice or website list.
- **Colours** are read from `design/tokens.json` when it is built, so there is no
  generated file to update.
- **No network code.** Adding any means a privacy policy change in the same pull
  request.

**Windows**

- **It ends an app that stays open**, as `DesktopApp` does, because many hide in
  the tray when asked to close. The order is warning, 10 seconds, close request,
  10 more seconds, end. `DesktopApp` asks at once and ends after 10.
- **Warnings are Basalt's own windows, not toasts.** Windows hides toasts without
  saying so, and nothing may be closed after a warning nobody saw. For the same
  reason apps are left open while the PC is locked or a game has the screen to
  itself.
- **It never opens `%APPDATA%\FlowShield`.** That holds a customer's license,
  history and journal. Bringing them over needs its own design and tests.
- **DirectX, not OpenGL**, because virtual machines often have no OpenGL.
- **Not there yet:** trial and license, updates, websites, tray icon, mini timer,
  full-screen notice, hotkey, `flowshield://`, Store apps that aren't open, game
  libraries, installer.
