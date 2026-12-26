# Where work is tracked

Work lives in GitHub issues and pull requests — not Markdown trackers.

| Where | What it holds |
| --- | --- |
| **Issues [#37](https://github.com/seventycookies6-design/basalt/issues/37) (Keenan) and [#38](https://github.com/seventycookies6-design/basalt/issues/38) (Miles)** | Live order of work per person |
| **Issue [#408](https://github.com/seventycookies6-design/basalt/issues/408)** | Android app and cross-device sync |
| **[`LEGAL_CHECKLIST.md`](LEGAL_CHECKLIST.md)** | Legal items and owner gates |

## Labels

| Label | For |
| --- | --- |
| `bug` | Something is broken for a customer |
| `enhancement` | A feature or improvement |
| `design` | Visual language work, by `DESIGN_SYSTEM.md` |
| `infrastructure` | Tests, CI, tooling, process |
| `documentation` | Docs and trackers |
| `ready` | Specified and unblocked |
| `blocked` | Waiting on another item, a person, or an owner decision (say what in the issue) |
| `owner-decision` | Only Keenan can settle it: money, legal identity, trademarks, live keys |
| `security` · `accessibility` · `customer-experience` | Area labels |

**The `Launch` milestone** holds only what must be true before Basalt is sold publicly.

- **An issue whose work partly shipped gets retitled to what is left.**
- **Labels go on at claim time**, when assigning yourself.

## Beta and publishing

| | Status |
| --- | --- |
| Website | Cloudflare Pages at `basaltfocus.com`. Preview with `python -m http.server 5500 -d Website`. |
| Downloads and updates | GitHub Releases (CDN storage before public launch, #166). |
| Repo | Public on the free plan to keep branch protection. |
| License server | Render free tier during beta (paid always-on instance at launch). |

Merging does **not** publish the site. `tools/publish_site.ps1` pushes the `site` branch only with `-BetaIsOver`.
