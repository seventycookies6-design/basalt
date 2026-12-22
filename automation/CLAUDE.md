# Automation — rules for tests and scripts

Read [the root AGENTS.md](../AGENTS.md) in full first; its repo-wide rules and
commands still apply. Paths and commands below are relative to the repo root.

## Sharing a machine

Two worktrees on one PC share the server port (3000), the site port (5500), the
screen, and the app's real settings in `%APPDATA%\FlowShield` and the registry.

- Give each worktree its own ports with `FLOWSHIELD_SERVER_PORT` and
  `FLOWSHIELD_WEBSITE_PORT`. A run whose port is taken fails instead of testing
  the other worktree's server. To reuse a server you started by hand, set
  `FLOWSHIELD_REUSE_EXISTING_SERVICES=1`.
- A run that can touch real settings or the registry backs them up and restores
  them through `automation/core/settings_guard.py`, and waits for any other such
  run to finish. The full fast command includes one, so two of those queue.
- UI and Stripe tests run one at a time per machine.

For UI automation, also read [DesktopApp/CLAUDE.md](../DesktopApp/CLAUDE.md)
for covered and clipped controls and AutomationIds on layout panels.

## Testing gotchas

Each of these cost real time once. Don't rediscover them.

- **Put new tests in their area.** Tiers 1, 3 and 5 live in `tests/tier1/`,
  `tier3/` and `tier5/`, with shared helpers in each `_helpers.py`. After
  rebasing past a branch that still appends to the old single files, see
  `tools/split_tests.py`; its `--check` proves nothing was lost.
- **A conflict in a test file isn't always "keep both".** That's right only when
  both sides added tests. If one side rewrote or deleted a test, keeping both
  revives the old one. Compare test names against `main` before pushing.

- **Any script that launches the app** wraps its entry point in
  `preserve_user_settings()` — capture and one-off scripts included. The rule's
  test finds them by parsing for `launch_app`, so a new one cannot slip past a
  hand-written list (#141).

- **Wait for what happens, not for a duration.** A fixed sleep or probe
  timeout in the driver has twice caused failures that looked like product
  bugs: the terms-gate helper, and `start_sprint` probing for F7's open-apps
  question for a flat two seconds — which spends the whole three-second
  `--short-timers` cancel grace before a test can act (#146). Race the
  outcomes and return on the first one seen.

## Tiers and markers

The tier table in [README.md](../README.md#testing) describes the matching tier:
unit and model rules in tier 1, server integration in tier 2, UI in tier 3,
adversarial cases in tier 4, regressions in tier 5, email in tier 6, and device
limits in tier 7. Which tests are worth keeping is in
[AGENTS.md](../AGENTS.md#verifying); regressions go in tier 5 and must fail
without the fix.

Markers describe what a test needs, independently of its tier. `ui` drives the
desktop app, `stripe` needs Stripe test credentials, and `e2e` marks a full
end-to-end path. `touches_user_state` identifies tests that read or change real
FlowShield user state. See `automation/pytest.ini` and
`automation/tests/conftest.py` for the marker definitions and settings guard.
The fast command in the root excludes both `ui` and `stripe`; it still queues
when a collected test can touch real state.
