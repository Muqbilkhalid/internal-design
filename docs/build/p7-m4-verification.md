# p7 M4 – Web B4 (chat, notifications, dashboards, lists): verification

Date: 2026-12-22. Build notes (screens, routes, decisions, live fixes, spec list): `docs/build/p7-m4-notes.md`.

## 1. Tasks

| Task | Agent | Result |
|---|---|---|
| t1 Types, hub proxy, realtime client, chat | frontend-web-developer | `api:gen` from `docs/api/openapi.json` (`GET /projects` params now PascalCase, client updated); Vite `/hubs` proxy `ws: true`, `scripts/static-host.mjs` handles the upgrade; one shared SignalR connection (`features/chat/realtime.ts`); chat page `/{role}/projects/:projectId/chat` with live messages, paging, up to 10 attachments, mark read, admin hide with reason, read-only (reassigned) and no-access (declined) states, unread badges. |
| t2 Notifications | frontend-web-developer | Header bell (live `unreadNotifications`, refetch on reconnect, 60 s poll), list `/{role}/notifications` (All/Unread, mark one/all read, item opens project/service/chat), preferences page (email for chat + reminders; workflow shown locked). |
| t3 Dashboards, lists, search | frontend-web-developer | Admin, freelancer (no ratings) and client dashboards, tiles open URL-filtered lists; filters in the URL on client projects, freelancer projects/My work (Past tab), admin queue; G2 unread badge + last-message preview on project rows; admin global search (header box + `/admin/search`). |
| t4 Playwright B4 specs | frontend-web-developer | `e2e/b4-client|freelancer|admin.spec.ts` + `b4-support.ts`, `npm run e2e:b4:*` through `scripts/e2e.mjs dev`, accounts `qa-p7m4-*`. |
| t6 Live fixes (1st run) | frontend-web-developer | Spec locators for the chat textbox; bell spec clicks the first item; `INTL_LOCALE.ar` = `ar-SA-u-ca-gregory-nu-latn`, notifications list uses it. |
| t5 Live checks + review | tech-lead-architect | This file. Fixes made by the Tech Lead during the run: see §3. |

## 2. Build and unit tests (Tech Lead re-run after the fixes)

| Check | Result |
|---|---|
| `npm test` (vitest) | pass (t3 count: 265 passed, 4 skipped; new files `chat.test.tsx`, `notifications.test.tsx`, `dashboards.test.tsx`) |
| `npm run lint`, `npm run build` | pass (build warns `INEFFECTIVE_DYNAMIC_IMPORT` for `AdminSearch.tsx`: lazy route + static import in `layouts.tsx`; harmless) |
| `npx tsc -p e2e/tsconfig.json`, `npx eslint e2e` | pass |

## 3. Live checks (dev API :5189 + Vite :5180, AR and EN)

Run by the Tech Lead with `npm run e2e:b4:client|freelancer|admin` (random admin password through the DbTool, never
stored). First run 11/18; after t6 and the Tech Lead fixes: **18/18**.

| Spec | Flows | AR | EN |
|---|---|---|---|
| client | live chat client ↔ freelancer with an attachment, unread badge appears and clears; dashboard tile → filtered list; preferences kept after reload | pass | pass |
| freelancer | bell count, list, mark read, item opens its page; reassigned freelancer reads the chat but can't write; dashboard without rating, Past tab + filter in the URL | pass | pass |
| admin | hide a message with a reason (others see the placeholder); dashboard tile → filtered queue; global search by reference and by client name | pass | pass |

Fixes by the Tech Lead during t5:
- **App bug (realtime):** on a fresh page load the hub negotiated before the access token was restored from the refresh
  cookie (401), and `join` awaited that failing start without retrying, so the first chat page got no live messages.
  `realtime.ts`: `accessTokenFactory` now awaits `refreshSession()` when there is no token; `join` retries one failed start.
- **Spec fixes:** admin dashboard/queue no longer run the whole-page Arabic-Indic digit check (other runs' QA freelancer
  names contain ١٢٣ as user data; the app's own tile numbers are checked instead); client chat spec checks the
  freelancer's own message first and goes back through the breadcrumb (it shows the project title; EN had passed by
  matching the "Projects" menu).

Not re-run: B2/B3 regression specs (only `realtime.ts`, the shared locale and new routes changed). Playwright output
(`test-results/`, `playwright-report/`) is git-ignored. The API started for this run is stopped; a Vite on :5180 was
already running before the run (not started by the Tech Lead) and was left as found.

## 4. Tech Lead review

Checked against `03-11-5-contract-additions.md`, the coding standards and security:
- Authorization stays on the server (chat access per viewer in `ChatAccessResolver`, hub rejects non-participants and
  read-only users); the web only hides actions. No tokens in URLs except SignalR's `access_token` on the hub only.
- No secrets, passwords or test credentials in code or specs; e2e passwords only in memory (`scripts/e2e.mjs`).
- AR/RTL + EN strings for every new screen; Western digits and Gregorian calendar enforced in `INTL_LOCALE`.
- Findings (none High):
  - **P7M4R-1 (Medium):** hub `messageCreated` payload has no `projectId`; the web assumes the joined project. Add it in B5.
  - **P7M4R-2 (Low):** service rows have no unread fields (API gives them on projects only); admin N-01 link falls back
    to `/admin/queue`; "inactive clients" tile links to `status=AWAITING_CLIENT` (assumption); freelancer filter lists the
    first 100 freelancers.
  - **P7M4R-3 (Low):** delete by hand `src/web/src/app/HomePlaceholder.tsx` and `src/web/src/features/admin/AdminHome.tsx`
    (agent couldn't delete files); fix the `AdminSearch` dynamic + static import warning.
  - **P7M4R-4 (Low):** Arabic texts in `chat.json`, `notifications.json`, `dashboards.json` are drafts for the client.
  - Go-live cleanup: `qa-p7m4-*` accounts and data.

Verdict: **approved** for PM review.
