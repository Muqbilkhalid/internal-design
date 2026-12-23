# p7 M4 – Web notes (B4)

## Chat (t1)

**Types:** `src/web/openapi.json` was stale; it was replaced by `docs/api/openapi.json` and `npm run api:gen` run. The new spec
names the `GET /projects` query parameters in PascalCase (`Status`, `Q`, `Page`, `PageSize`, plus `Past`, `HasUnread`, `Sort`, ...);
`projectsApi.listProjects` and its test were adjusted (ASP.NET binds case-insensitively, so the wire stays compatible).

**Proxy:** Vite dev proxy `/hubs` with `ws: true`. `scripts/static-host.mjs` already proxied `/hubs` as plain HTTP; it now also handles the
WebSocket `upgrade` (raw socket pipe). `nginx.conf` already had `/hubs/` with Upgrade headers.

**Realtime client** (`features/chat/realtime.ts`, `@microsoft/signalr`): one shared connection, URL = API origin + `/hubs/realtime`, token from
`tokenStore` (`accessTokenFactory`), auto-reconnect `[0, 2, 5, 10, 30 s]`, rejoin of joined projects and a `reconnected` callback (the chat refetches the
newest page). Starts when the first listener subscribes, stops when the last one leaves, and on sign-out (`AuthContext.signOut`).
Tests use a no-op instance (`test/setup.ts`) or a fake hub (`setRealtime`).

**Screens / routes:** `/{client|freelancer|admin}/projects/:projectId/chat` (lazy, `features/chat/ChatPage.tsx`). Entry buttons with unread badge
(`ChatLink.tsx`): client project page, freelancer project page, admin service page (`?service=` keeps the way back).
`ChatPanel`: paged list (30, "load older" by `nextBefore`), live `messageCreated` / `messageHidden` (merged by id, so a live copy never doubles a sent message),
composer (text up to 4000, up to 10 files uploaded with purpose `CHAT_ATTACHMENT`, client-side type/size check, remove before send), attachment download
through `/files/{id}/url`, admin "Hide" dialog (reason 5–500), hidden placeholder (admins also see text and reason), mark read on load / live message,
`unreadChanged` feeds `useChatUnread` (total reusable by the bell in t2).

**States:** 404 (not a participant, declined freelancer) = "no access"; `canWrite=false` (reassigned freelancer) = no composer, explanation, no mark-read, hub join
refusal `chat_read_only` ignored; loading and error with retry. Strings: `locales/{ar,en}/chat.json` (+ error codes `chat_read_only`,
`body_or_attachment_required`, `file_not_available`), RTL through existing layout.

**Tests:** `src/test/chat.test.tsx` (16): rules, order, live add/hide, send without duplicate, empty refused, 10-file limit and ids, API error, older pages,
read-only, no-access, admin hide, hide button only for admins, Arabic. Whole suite 244 passed / 4 skipped; lint and build clean.

**Open points**
- The hub's `messageCreated/Hidden` payload has no `projectId`; the client assumes the one project it joined (one chat open at a time). Suggest adding `projectId` for the bell/inbox.
- Live behaviour against the dev API (WebSocket through Vite) and Playwright AR/EN flows are not run yet (no API started in this task).
- Chat link on freelancer work/offer pages and a chat inbox list come with t2+ (G2 fields).

## Notifications (t2)

**Code:** `src/web/src/features/notifications/` (`notificationsApi.ts`, `notificationLink.ts`, `useNotifications.ts`, `NotificationBell.tsx`, `NotificationsPage.tsx`, `PreferencesPage.tsx`); strings `locales/{ar,en}/notifications.json`; `realtime.ts` got the hub event `unreadNotifications {unread}`.

**Routes** (all roles): `/{role}/notifications` (list) and `/{role}/notifications/preferences`.

**Bell:** in the shared header (`AppLayout`), links to the list. Count from `GET /notifications/unread-count`, then hub event `unreadNotifications`; refetch on reconnect; 60 s poll as fallback (the Worker host cannot push, p7-m1 §3).

**List:** paged (20, "Load more"), All / Unread filter, mark one read, mark all read, empty and error + retry states, live reload on the hub event. Clicking an item marks it read and opens its page. The API `route` hint has no role prefix, so `notificationRoute` builds the web route from ids and role: service -> client `/client/projects/:p/services/:s`, freelancer `/freelancer/offers/:s` (hint `/offers/..`) or `/freelancer/work/:s`, admin `/admin/services/:s`; N-19 (chat) -> `/{role}/projects/:p/chat`; project only -> `/{role}/projects/:p` (admin: `/admin/queue`).

**Preferences:** `GET/PUT /me/notification-preferences`: switches for email on chat messages and reminders (PUT sends both categories, channel EMAIL); "workflow updates" shown locked (API rejects other categories). No push settings (mobile only).

**Tests:** `src/test/notifications.test.tsx` (7). Whole suite 251 passed / 4 skipped; lint and build clean.

**Open points:** live hub behaviour on the dev API and Playwright AR/EN checks not run. Notification texts come from the API in the user's language. Arabic UI strings are drafts for client approval.

## Dashboards, lists, search (t3)

**Dashboards** (`features/dashboard/`, each role's home route): admin `/admin` (6 tiles, services by status, oldest submitted, offers > 48 h, revision-limit cases, workload with rating, unread, section cards), freelancer `/freelancer` (offers, active, waiting, completed, completed this month, unread, three lists; **no rating anywhere**), client `/client` (counters, projects by status, needs my action, drafts, to rate, unread). Every tile and chip links to a filtered list: `/admin/queue?status=..&reminderDue=true|revisionLimit=true|freelancer=<id>`, `/freelancer/work?tab=active&status=AWAITING_CLIENT`, `/client/projects?status=..&serviceStatus=A,B&unread=true`. `app/HomePlaceholder.tsx` and `features/admin/AdminHome.tsx` are now unused (I could not delete files): please delete by hand.

**Lists:** filters live in the URL (`features/lists/useUrlFilters.ts`, `FilterBar.tsx`): type, service, city, freelancer (admin; first 100 active), updated from/to, unread only (sorts by `-lastMessageAt`), revision limit, and a `serviceStatus` chip (from dashboards). Applied to the client project list, freelancer projects, freelancer My work and the admin queue. **Past tab:** freelancer projects (Current = `Past=false`, Past = `Past=true`) and My work (`tab=past` -> `GET /services?Past=true`), which closes the p6 M3 §4 gap. Project rows show the G2 `unreadMessages` badge and `lastMessagePreview` (service summaries have no G2 fields). `listProjects` and `ServiceFilters` got the new query parameters (dates sent as start/end of day, UTC).

**Admin search:** header box (admin only) -> `/admin/search?q=`; 2–100 characters checked before calling `GET /admin/search`; groups projects (-> `/admin/queue?q=<reference>`, there is no admin project page), services, clients, freelancers. Strings: `locales/{ar,en}/dashboards.json` plus Past-tab strings in `freelancer.json`; Arabic is a draft for client approval.

**Tests:** `src/test/dashboards.test.tsx` (14). Suite 265 passed / 4 skipped; `npm run lint` and `npm run build` clean (one Rolldown warning: AdminSearch is both lazy and in the layout).

**Open points:** live check on the dev API and Playwright AR/EN pass not run; the "inactive clients" tile links to `status=AWAITING_CLIENT` (assumption: no client list endpoint); the admin queue's acceptance of non-queue statuses is not verified; the freelancer filter lists only the first 100.

## Playwright (t4)

Files: `e2e/b4-support.ts` (texts from all locale files, `qa-p7m4-` accounts, `personPage` = second browser for another person, `eventually` = one reload allowed if a live update is slow), `e2e/b4-{client,freelancer,admin}.spec.ts`. Scripts: `npm run e2e:b4:client|freelancer|admin` (through `scripts/e2e.mjs dev`, admin password made in memory). Each spec runs in AR and EN. Written, **not run yet** (the Tech Lead runs them live); `tsc -p e2e/tsconfig.json` and `eslint e2e` pass.

| Spec | Covers |
|---|---|
| client: chat live | client sends text + PNG, freelancer's second browser sees it without reload and answers live; unread badge on the project page, cleared after reading |
| client: dashboard | tiles load, "Active projects" tile opens the list with `status=` in the URL, `unread=true` filter checked from the URL |
| client: preferences | switch toggled, "saved" message, kept after reload, workflow switch locked |
| freelancer: bell | badge after an assignment, list, mark one read, unread filter, item click opens its page, mark all read clears the badge |
| freelancer: reassigned | read-only text, earlier message visible, no composer after reassignment |
| freelancer: dashboard + Past | tiles, no rating/stars, tile opens My work; after completion the Past tab (`tab=past`), type filter in the URL and after reload; projects Past tab |
| admin: hide | short reason refused, then hidden; admin sees text + reason; client and freelancer see only the placeholder |
| admin: dashboard | tiles and sections, "Waiting for assignment" tile opens the queue, offers > 48 h tile -> `reminderDue=true` |
| admin: search | 1 character refused; by reference (header box) -> project row -> queue; by client name; no results |

To check on the first live run: test ids `chat-unread`, `bell-badge`, `chat-message`, `chat-file-input`; the header search box role; the queue accepting the tile URLs; reassign taking `freelancerId` + `reason`.

## Live fixes (t6)

First live B4 run: 11/18. Fixes:
1. Chat input (client AR+EN, reassigned freelancer): `getByLabel` matched the ul, form and textarea (strict mode). Specs now use `getByRole('textbox', { name, exact: true })`, also for the read-only count 0 check.
2. Freelancer bell: the app was right (li `data-unread`, dot, bold title, bell link `/{role}/notifications`; the empty url in the snapshot does not come from the code). The spec waited for an unread chat notice, but an offered freelancer has no chat access, so none exists. The spec now opens the first item.
3. Digits: B4 dates and numbers already used `INTL_LOCALE` and `formatNumber` (nu-latn); the notifications list had its own locale, now `INTL_LOCALE`. `INTL_LOCALE.ar` is `ar-SA-u-ca-gregory-nu-latn` (no Hijri, Latin digits). Open: no other source found in the code or locale files; if `expectCleanText` still fails on the admin dashboard, check server or seeded text (names, notice bodies) in the page snapshot.
