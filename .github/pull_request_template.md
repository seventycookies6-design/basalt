## What and why

<!-- One or two sentences. -->

Closes #

## Checks

- [ ] Rebased on the latest `main`
- [ ] `dotnet build -c Release` — 0 warnings
- [ ] Tests that cover the change — which, and the result (CI runs the full fast suite):
- [ ] UI tests run locally, if the app's behaviour or screens changed — result:
- [ ] Tests kept, and why each earns its place, or "none" with how the change was proved

## Heads-up for the other person

- [ ] Changes `Server/` — needs *Manual Deploy* on Render after merge
- [ ] Changes customer-facing wording (site, app, emails) — new wording is true of the shipped build
- [ ] Needs a site publish or a release after merge
- [ ] Touches shared settings, ports, or test infrastructure

## Merging

Whoever merges this, person or agent, reads the diff, runs the tests that cover it and posts that review as a comment first (see "Who merges" in `AGENTS.md`). Agents merge once it tests clean.

## Screenshots

<!-- For anything visible. Never a Blocked Apps capture from a real machine — it lists running processes. -->
