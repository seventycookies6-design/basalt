# Linux app — Rust and egui

Read [the root AGENTS.md](../AGENTS.md) first. This is a preview (#474). It isn't
offered to customers, so never add a site claim, download link or purchase path.

- `core/`: the rules, with no window, process or network code. Where they
  overlap, `DesktopApp/Models` is the source of truth.
- `app/`: the window, `/proc`, launcher entries, notifications.

```bash
cargo test
cargo build && ./target/debug/basalt --data-dir /tmp/basalt-try
```

`cargo test` doesn't rebuild the app, so run `cargo build` before trying it.
Always pass `--data-dir`: without it you use a person's real history in
`~/.local/share/basalt`.

## Decisions the code can't explain

- **Asks, never forces.** Windows kills an app that ignores the close request.
  Here most apps end on SIGTERM without offering to save, so the 10-second
  warning comes first and SIGKILL is never sent. An app that stays is reported.
- **No warning, no close.** If the notification fails, or the desktop says do not
  disturb is on, apps are left open. COSMIC and GNOME may not say, so check there.
- **Uncertain means left alone.** Flatpak and Snap apps match by id only. Web
  apps and Steam games aren't listed, because their launcher starts the whole
  browser or Steam. Java and Wine programs can't be told apart, so they are
  protected.
- **Enforcement has its own thread.** Wayland stops drawing a hidden window, so
  nothing may depend on a frame.
- **Closing the window mid-sprint minimises it**, because there is no tray icon.
- **Colours** are read from `design/tokens.json` when it is built, so there is no
  generated file to update.
- **No network code.** Adding any means a privacy policy change in the same pull
  request.
