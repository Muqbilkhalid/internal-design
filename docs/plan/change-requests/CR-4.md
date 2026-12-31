# CR-4 — Continuous integration (CI) before go-live

| | |
|---|---|
| Raised | 2026-12-31, by the client ("why we don't add ci?") |
| Status | **Approved by the client 2026-12-31** ("yes as recommended"); phase proposed, waits for approval in 🚦 Phases |
| Changes | Decision of 2026-12-18 "CI/CD postponed until after go-live": **CI** comes now, **CD** (automatic deploys) still after go-live |

## What was asked
The client asked why the project has no CI.

## Background
On 2026-12-18 the client postponed CI/CD until after go-live, because no hosting had been chosen yet and every
deploy was meant to be done by hand with documented scripts. Now the code is on GitHub (private repo) and the
server is chosen (netcup VPS), so the original reason no longer holds.

## Recommendation (accepted)
CI only, no automatic deploys:
- On every push and pull request, GitHub Actions:
  - builds the API, then runs its unit, architecture and integration tests (PostgreSQL 17 service container)
  - runs the web typecheck, lint, vitest and build
  - runs Flutter analyze and the unit/widget tests on Linux
- Result: a ✅ or ❌ on every commit.
- Not included:
  - deploys (`deploy.sh` stays manual)
  - Mac or device tests, browser tests against staging and k6, which stay manual or local
- No secrets are needed: tests use throw-away settings, and the dev SMS/email senders only.

## Impact
| | |
|---|---|
| Scope | New small phase, one milestone (Tech Lead). No change to the product. |
| Time | About one working session. It runs while the team waits for the Mac and between p10 m4 steps. |
| Other milestones | None blocked. It runs one at a time with p10 m4 and p11 M3 (no parallel work). |
| Cost | GitHub Actions free minutes for private repos. Linux runners only; no macOS runners (10× minutes). |
| Risk | Integration tests may behave differently on Linux (paths, time zone, culture). These get fixed in the milestone. |

## Client decision
2026-12-31: **approved as recommended**.
