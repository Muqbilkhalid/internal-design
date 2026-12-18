# Developer handoff: web (all roles) and Flutter client app

| | |
|---|---|
| Version | 0.1 |
| Date | 2026-12-18 |
| Phase / task | P1 · M5 · t4 |
| Inputs | `flows.md` (§2 routes, §4 actions, §5 traceability), the four `wireframes-*.md`, `design-system.md`, architecture §11 API contract, `analysis/models/use-cases.md` |

How to use: find your screen ID (AU, CW, CM, FW, AW, SH, DLG) in part 1, then read its states (part 2) and the actions
for the statuses it shows (part 3). Layout details, tokens and components are in `design-system.md` and the wireframes.
Anything not confirmed is marked **[ASSUMPTION]**.

## Contents

| Part | Covers |
|---|---|
| [01-screen-map.md](handoff/01-screen-map.md) | Screen → web route → Flutter page → API endpoints, for every screen and dialog; contract gaps marked ⚠ |
| [02-states.md](handoff/02-states.md) | Empty / loading / error states; 400, 401, 403, 404, 409 `status_changed`, 422, 426, 429 and offline handling |
| [03-actions-per-status.md](handoff/03-actions-per-status.md) | `allowedActions` name → transition → button and dialog; actions per status and role |
| [04-uc-coverage.md](handoff/04-uc-coverage.md) | UC-01..UC-25 × client web / client mobile / freelancer web / admin web, with AR + EN status |
| [05-gaps-and-questions.md](handoff/05-gaps-and-questions.md) | Contract gaps G1..G14; open client questions Q-UX-1..5 and Q-DS-1..8 with recommendations |

## Rules that apply to every screen
1. Buttons come from `allowedActions`; the server decides, the UI never re-implements transitions.
2. Send `version` with every action; on 409 `status_changed` show the banner, reload, keep typed text.
3. Web and Flutter share token and component names; direction is logical (start/end), RTL by default in Arabic, language is a user setting, not in the URL.
4. Freelancer views never show contacts (DA-03) or any rating (OQ-5); the client never sees other freelancers' declines.
5. Touch targets ≥ 44 px (web 24 px minimum on desktop), contrast and focus rules: `design-system/04-8-accessibility.md`.
6. Assets: icons are Lucide names listed in the design system; illustrations for empty states are still to be exported to `assets/`.

Artifacts: not published for this task (hand-off is a file document). Figma: not connected.
