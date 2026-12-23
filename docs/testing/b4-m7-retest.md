# B4 M7 re-test (p7 M7 t5, 2026-12-23)

Staging API :5300, web :5301 (deployed in M7 t4). Dev API :5189 started with `workspace/p7m6/dev-start.mjs`, Vite :5180 already running. Test data prefix `qa-p7m7-` (script `workspace/p7m7/run.mjs`; accounts by role only). No passwords recorded.

## Result: 15 PASS, 2 FAIL, 1 PARTIAL

| ID | Check | Env | Result | Evidence |
|---|---|---|---|---|
| RT-01 | B4-BUG-01 empty message | staging | PASS | 400 `body_or_attachment_required`, `errors.body`; whitespace-only body also 400 |
| RT-02 | B4-BUG-02 search by email | staging | PASS | full email finds the client; upper-case email finds the freelancer; prefix finds the clients (checked by id in the `clients`/`freelancers` groups) |
| RT-02d | email from the middle of the address | staging | PASS | not matched as an email (no leading `%`) |
| RT-03 | S-05 chat attachment with `fileIds` | staging | PASS | upload 201, send 201 (1 attachment), freelancer opens 200, unrelated client 404 |
| RT-04 | `b4-live.spec.ts` (AR + EN) | staging | PASS | 4/4: chat and bell live over WebSocket, answered question read-only |
| RT-05 | B4-BUG-04 / B1-WEB-43 `/admin` at 360 px | staging | **FAIL** | `cross-cutting.spec.ts` AR and EN: page overflow 50 px (was 41). See below |
| RT-06 | B4-BUG-03 chat live on dev (`b4-client.spec.ts`) | dev | PASS | 6/6 (AR + EN): chat live with attachment, unread badge, dashboard, preferences |
| RT-07 | `b4-admin.spec.ts` | dev | PASS | all admin checks pass (AR + EN) |
| RT-08 | `b4-freelancer.spec.ts` | dev | **PARTIAL** | reassigned read-only and dashboard/filters pass; the bell test FAILS (AR + EN) |
| RT-09 | Digest, N-21 | – | cited | backend tests in `P7NotificationsApiTests` (see `docs/build/p7-m7-backend.md`), 444/444 green; not re-run |

## Failures

**RT-05 B4-BUG-04 / B1-WEB-43 still fails (reopen).** Steps: sign in as admin at 360 px, open `/admin` (AR or EN). Probe result: the overflow does not come from the dashboard but from the **header** (`src/app/layouts.tsx` line 31, `<div className="flex items-center gap-2">`). Since B4 it holds the admin search box + language switch + bell + Account + Sign out in one non-wrapping row (right edge 410 px in EN, -41 px in AR). The tables are inside `overflow-x-auto` wrappers and the nav is scrollable, so they are fine. Suggested fix: let the header wrap (`flex-wrap` on the `<header>` and the button row) or move the search box to its own row below `sm`. Not changed by QA.

**RT-08 freelancer bell on dev.** Steps: `npm run e2e:dev -- b4-freelancer.spec.ts --project en`. A new freelancer is assigned a service by an admin; the test expects `bell-badge` within 15 s, then after one reload. Actual: no badge (the page shows "1 Offers to answer" but the bell link has no count). Checked by API on dev: the notification N-02 exists 1.4 s after assignment and `unread-count` is 1, so the backend is fine. The same flow passes on staging (`b4-live`, RT-04). The chat-live part of B4-BUG-03 is fixed on dev (RT-06); this bell failure on dev is **not diagnosed** (not reproduced on the release build). Next step for the web developer: check the bell's initial count request/hub subscription in dev (StrictMode) for the freelancer layout after a reload.

## Not run
- Manual cross-browser and real-device checks (client), as before.
