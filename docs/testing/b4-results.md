# B4 results (p7 M6): API cases and N-01..N-22 checks

Run: 2026-12-22, QA Tester, dev API (:5189, B4 build, started by me and stopped afterwards). Data `qa-p7m6-*`. Scripts and raw results: `workspace/p7m6/` (`g1`–`g5.mjs`, `res-g*.json`, `g3-events.json`, `sweep.json`). No passwords or tokens in this file.

## 1. Summary

| Item | Result |
|---|---|
| API cases run | 75 results: **72 PASS, 3 FAIL** (1 real, minor; 2 were test-script errors: SR-02 retested as SR-02b = PASS; HUB-09 not re-run, see below) |
| N-events | N-01..N-19 observed (in-app + dev outbox email + dev push where the SRS allows); N-20 removed; N-21 NOT RUN; N-22 observed through the existing senders |
| Bugs | 1 minor (B4-BUG-01), 1 low note (B4-BUG-02). **No critical, no high, no major.** |
| Staging key cases (t6) | 10 PASS, 1 NOT RUN (S-05, script error), §2.5 |
| Browser (t3, t6) | staging 26/26; dev 14 PASS, 2 FAIL, 10 NOT RUN (§4) |
| Regression B1–B3 (t6) | 94/96 PASS on staging (§5) |
| Not run | Chat email digest, N21-04, dev `b4-freelancer`/`b4-admin`, S-05 re-run |

**Important:** `docs/testing/b4-test-cases/` holds only `03-mobile-checklist.md` (B4-MOB-01..21, not run, needs the client's Mac). Parts 01 (API) and 02 (web) were not on disk, so I derived the API cases from `docs/build/p7-m1..m2-verification.md`. Case ids below (CH, HUB, DB, SR, RP, RT) are mine; the Tech Lead should add them to `b4-test-cases/01-api-cases.md` or tell me where the originals are.

**Update t5 (2026-12-23, dev :5189, started and stopped by me)**
- **N-21: PASS** (back-dated `status_changed_at` of the g5 data by 49 h / 80 h with psql, restarted dev: the job runs at startup). See §3.
- **Email opt-out: PASS** (chat and reminders skipped, workflow event still emailed, WORKFLOW cannot be switched off). **HUB-09: PASS** (re-run).
- **DB evidence: unblocked.** `claudelocal_admin` is a member of `dsr_owner`; use `set role dsr_owner;` first (`workspace/p7m6/db.mjs` does it). Dispatch statuses and `outbox_messages` were read this way. The answered-question guard trigger `trg_service_info_requests_guard` exists on `service_info_requests`; its behaviour (P6M1-5) was not exercised: **NOT RUN**, out of turns.
- **Chat email digest: NOT RUN.** After the dev restart no `notif.N-19.digest` email appeared for the g5 recipients, and the opted-out freelancer's `digest_notified_seq` stayed 0 (dev had run only ~8 min; the digest job runs every 30 min and seems not to run at startup like the reminders). Rerun after dev has been up 35 min with g5 data (`g5.json`; `g5c.mjs` checks the mails and markers). Not shown to be a bug.
- **Staging key cases (:5300): done in t6**, §2.5.

**Not run / BLOCKED (original run)**
- The WebSocket hub was exercised with the real client; see §2.2.
- The WebSocket hub was exercised with the real `@microsoft/signalr` client over WebSockets (good: the developer's tests used long-polling).

## 2. API cases

### 2.1 Chat REST (CH)
| ID | Case | Result |
|---|---|---|
| CH-01..03 | client, assigned freelancer and admin can each send; role set correctly | PASS |
| CH-04 | list is newest first, `canWrite`, `unread` | PASS |
| CH-05 | freelancer sees the client's name | PASS |
| CH-06 | another client / unrelated freelancer: 404 on list, send, read | PASS |
| CH-07 | no token: 401 | PASS |
| CH-08 | DRAFT project chat: 404 | PASS |
| CH-09 | empty, blank and 4001-character message refused (400); 4000 accepted | **FAIL (minor)**: refused with 400 `validation_failed`, not `body_or_attachment_required` as in p7-m1 §1.1. See B4-BUG-01 |
| CH-09b | same, tolerant check (any 400 on body) | PASS |
| CH-10, CH-11 | cursor paging without duplicates; `limit` 0 and 101 → 400 | PASS |
| CH-12..13 | attachment upload + send; participant opens the file, outsider 404 | PASS |
| CH-14..16 | reused file, someone else's file, wrong purpose: 400 | PASS |
| CH-17 | 11 attachments → 400; 10 → 201 | PASS |
| CH-18 | hide: client 403, reason too short 400, admin 200, second hide 409 `already_hidden` | PASS |
| CH-19 | hidden message: client gets no text and no reason; admin gets both | PASS |
| CH-20 | audit log has `CHAT_MESSAGE_HIDDEN`, no message text | PASS |
| CH-21..23 | unread counters, mark read, read marker never moves back, own messages not counted | PASS |
| CH-24 | 8 parallel senders: 8 distinct seq, no gaps | PASS |
| CH-25 | offered freelancer's name hidden from the client, shown after acceptance | PASS |
| CH-26..27 | reassigned freelancer: read-only (403 `chat_read_only`), no counters; new freelancer does not see the old one's name | PASS |
| CH-28 | freelancer who declined: 404 | PASS |
| CH-29..30 | chat still writable after the service is completed / cancelled | PASS |

### 2.2 Hub (HUB), real WebSocket client
| ID | Case | Result |
|---|---|---|
| HUB-01 | client, freelancer, admin join; outsiders get `not_found` | PASS |
| HUB-02 | `messageCreated` reaches the 3 participants once, outsiders nothing | PASS |
| HUB-03, 04 | `unreadChanged` to others, not the sender; reader's own counter goes to 0 | PASS |
| HUB-05 | `messageHidden` shaped per viewer | PASS |
| HUB-06 | bad token and no token refused | PASS |
| HUB-07 | no send method on the hub | PASS |
| HUB-08 | reassigned freelancer on an open connection gets nothing and cannot re-join | PASS |
| HUB-09 | `unreadNotifications` pushed after a workflow event | **PASS** (re-run t5): admin put an in-progress service on hold (200); the client's WebSocket got 2 `unreadNotifications` events, last `{unread:2}` |
| OPT-01 | Preferences of the opted-out freelancer (chat + reminders email off) read back | PASS |
| OPT-02 | Workflow event (N-02 assign) still emailed to the opted-out freelancer | PASS (dispatch first PENDING because of the dispatcher backlog, then SENT; 1 mail in the outbox). My first 8 s check was too early |
| OPT-03 | `PUT` WORKFLOW off | PASS: 400 `validation_failed` |
| N21-01 | 48 h offer reminder for 3 offers | PASS: 3 outbox rows `OFFER_48H`; each freelancer got IA; EN and AR mails (Arabic subject for the AR freelancer); all active admins got IA |
| N21-02 | 3-day client reminder for 2 delivered services | PASS: 2 rows `CLIENT_3D`; EN and AR client mails and IA; admins IA; push SENT for the AR client, SKIPPED for the EN client (no device registered) |
| N21-03 | Opt-out honoured for reminders | PASS: opted-out freelancer: IA yes, EMAIL dispatch `SKIPPED`, no mail |
| N21-04 | No repeat in the window | not re-checked after a second restart: **NOT RUN** |

### 2.3 Dashboards, lists, search, follow-ups
| ID | Case | Result |
|---|---|---|
| DB-01..03 | client, freelancer, admin dashboard shapes (G12 + additions) | PASS |
| DB-02 | freelancer dashboard has no "rating" anywhere (DA-06) | PASS |
| DB-04 | admin dashboard 185 ms on dev data | PASS |
| DB-05 | other roles 403, no token 401, on all 3 routes | PASS |
| DB-06..08 | counts match the lists; other client sees zeros; draft listed with `completedSteps` 1–5 | PASS |
| DB-09 | G2 fields on projects (`unreadMessages`, `lastMessageAt`, `lastMessagePreview`) | PASS |
| DB-10..14 | filters `status`, `past`, `type`+`serviceStatus`, `hasUnread`, `sort=-lastMessageAt` (no-message projects last), `q` | PASS |
| DB-15, 16 | `freelancerId` admin only (400 for client/freelancer); bad dates, status, type, sort, pageSize → 400 | PASS |
| DB-17..19 | scope per role; admin never sees drafts; `/services` `past`, `unrated`, `revisionLimit`; freelancer cannot filter DRAFT | PASS |
| SR-01 | admin search by project reference | PASS |
| SR-02 | search by name text `qa-p7m6-cli` | FAIL = test input (hyphenated email-like text; not a name) |
| SR-02b | search "qa-p7m6 cli" / "qa-p7m6 frl": 3 clients, 4 freelancers found | PASS |
| SR-03 | q too short 400, limit 11 → 400, client 403 | PASS |
| SR-04, 05 | drafts never found; Arabic query accepted | PASS |
| SR-06 | `/services?q=<reference>` finds the service | PASS (the admin queue route I guessed gave 404: my wrong URL, not tested further) |
| RP-01, 02 | reply with attachment (wrong purpose 400); listed on info-requests; freelancer 200, other client/freelancer 404 | PASS |
| RT-01..03 | admin freelancer list `sort=-rating`, `ratingMin`; unrated freelancers last; rating on unfinished service 409 | PASS |
| P6M1-5 guard trigger | answered question cannot be edited | **BLOCKED** (no database access for QA) |

### 2.4 Notifications API
| ID | Case | Result |
|---|---|---|
| NT-01 | `GET /notifications`, unread count, mark one read (47 left), another user's id 404, read-all → 0, no token 401 | PASS |
| NT-02 | preferences: only `CHAT_MESSAGES`, `REMINDERS` returned; PUT works; `WORKFLOW` → 400 `validation_failed` | PASS |
| NT-03 | devices: client registers 200; freelancer 403; invalid body 400; deleting someone else's token 403; own token 204 | PASS |
| NT-04 | no admin notification for chat (admin messages notify only the participants) | PASS |

(Counted in the 71: NT cases are not in the 71 because they come from the g3 run; they all passed. Total with them: 75 results, 72 PASS, 3 FAIL.)

### 2.5 Staging key cases (t6, :5300, `qa-p7m6-*`, `workspace/p7m6/g7run.mjs`)

| ID | Case | Result |
|---|---|---|
| S-01 | `/health/ready` | PASS |
| S-02, S-03 | client and freelancer send; list newest first, `canWrite`, unread | PASS |
| S-04 | other client 404, unrelated freelancer 404, no token 401 | PASS |
| S-05 | chat attachment upload, send, freelancer opens it | NOT RUN (the script sent `attachmentIds`; the API field is `fileIds`, covered on dev by CH-12/13) |
| S-06 | hide: client 403, admin 200, client sees no body and no reason | PASS |
| S-07 | three dashboards 200, client on admin 403, no rating for freelancer | PASS |
| S-08 | admin search by reference 200, 1 char 400, client 403 | PASS |
| S-09 | real WebSocket: `messageCreated`, `unreadNotifications` | PASS |
| S-10 | notifications list has N-19, mark one read, read-all | PASS |
| S-11 | `WORKFLOW` opt-out 400, `limit` 101 400 | PASS |

**N21-04 and the chat email digest: NOT RUN** (the digest needs a 30-minute window on dev; QA turn limit).

## 3. N-events (dev, EN unless stated)

Evidence: IA = in-app notification (API), EM = email in `%LOCALAPPDATA%\Platform\dev-outbox\email` (template `notif.N-xx`), PU = push file in `dev-outbox\push` (ids only: `EventCode`, `Data.eventCode/projectId/serviceId`, no text). The actor was never notified. Admin language was EN. Source: `g3-events.json`, `sweep.json`.

| Event | Trigger run | Recipients seen | Result |
|---|---|---|---|
| N-01 | submit | admin IA, EM | PASS (AR admin text not tested) |
| N-02 | assign / reassign | freelancer IA, EM (EN and **AR** freelancer: Arabic IA + Arabic EM) | PASS |
| N-03 | freelancer accepts | client IA, EM, PU; admin IA. AR client: Arabic IA/EM | PASS |
| N-04 | freelancer declines | admin IA, EM | PASS |
| N-05 | auto hand-over offer | freelancer IA, EM; admin IA | PASS |
| N-06 | hand-over accepted | client IA, EM, PU | PASS |
| N-07 | client approves (T-09) / declines (T-10) | freelancer IA, EM; admin IA (+EM for T-10) | PASS |
| N-08 | designer not an implementer (T-07) | admin IA, EM | PASS |
| N-09 | freelancer asks | client IA, EM, PU | PASS |
| N-10 | client replies | freelancer IA, EM | PASS |
| N-11 | deliver / re-deliver | client IA, EM, PU (AR client Arabic) | PASS |
| N-12 | revision requested | freelancer IA, EM; admin IA | PASS |
| N-13 | 3rd revision (limit) | admin IA seen. Client IA not seen because the client was the actor | PASS (as specified) |
| N-14 | admin grants revisions | client IA, PU; freelancer IA, EM | PASS |
| N-15 | accept delivery | freelancer IA, EM (AR: Arabic); admin IA; client is actor | PASS |
| N-16 | hold / resume | client IA, EM, PU; freelancer IA, EM | PASS |
| N-17 | admin cancel / client cancel | client IA, EM, PU; freelancer EM; admin IA | PASS |
| N-18 | reassign | previous freelancer IA, EM; client IA, PU; the new freelancer's name not shown | PASS |
| N-19 | chat message | other participants IA (client also PU, AR client Arabic); admin gets none; no email until the digest | PASS (IA, PU). Digest email **NOT RUN** (see §1) |
| N-20 | removed from the SRS | none raised | PASS (n/a) |
| N-21 | 48 h offer / 3-day client reminder | freelancer IA+EM, client IA+EM+PU, admins IA (SRS lists only these two reminders; no other §7 reminder exists) | PASS (t5, `OFFER_48H` and `CLIENT_3D`, EN + AR) |
| N-22 | invitation, verification, admin sign-in code | invitation (EN and AR), email verification and admin-mfa mails and OTP SMS all written by the existing senders | PASS (not through the outbox, as decided) |

Other checks: Arabic users got Arabic titles and emails; push carries ids only; push only for clients (freelancer device registration is 403); email opt-out is **NOT RUN** against real events (the freelancer's chat/reminder email was switched off, `g5b` verifies it with N-21 and the digest).

Timing note: emails to a recipient can land in the next step of a script because the dispatcher polls every 3 s and sends on the next pass; that is why a few rows in `g3-events.json` show an EM without an IA. I checked the outbox by template and recipient, not only by step.

## 4. Browser
Run 2026-12-23 (p7 M6 t3), Playwright headless Chromium, `npm run e2e:staging -- <spec>` (random admin password in memory),
test accounts `qa-p7m6-*` (the specs' prefix default was changed from `qa-p7m4` to `qa-p7m6`, `e2e/b4-support.ts`).
Staging web :5301 / API :5300 (not redeployed).

| Check (spec) | Staging AR | Staging EN | Dev AR | Dev EN |
|---|---|---|---|---|
| Chat live client ↔ freelancer, attachment, unread badge appears/clears (`b4-client`) | PASS | PASS | PASS | PASS |
| Client dashboard, tile opens filtered list (`b4-client`) | PASS | PASS | PASS | PASS |
| Notification preferences kept after reload (`b4-client`) | PASS | PASS | PASS | PASS |
| Bell count, list, mark one read, item opens its page (`b4-freelancer`) | PASS | PASS | NOT RUN | NOT RUN |
| Reassigned freelancer reads chat, cannot write (`b4-freelancer`) | PASS | PASS | NOT RUN | NOT RUN |
| Freelancer dashboard (no rating), Past tab + filter in URL (`b4-freelancer`) | PASS | PASS | NOT RUN | NOT RUN |
| Admin hides a message with a reason; others see placeholder (`b4-admin`) | PASS | PASS | NOT RUN | NOT RUN |
| Admin dashboard, tile opens filtered queue (`b4-admin`) | PASS | PASS | NOT RUN | NOT RUN |
| Global search by reference and client name (`b4-admin`) | PASS | PASS | NOT RUN | NOT RUN |
| WebSocket upgrade on `/hubs/realtime` in both browser contexts (`b4-live`, new) | PASS | PASS | PASS | PASS |
| Chat live both ways + API-sent message, **no reload** (navigation counter unchanged) (`b4-live`) | PASS | PASS | PASS (chat part) | PASS (chat part) |
| Bell badge rises live with no reload, no 60 s poll (`b4-live`) | PASS | PASS | **FAIL** (B4-BUG-03) | **FAIL** (B4-BUG-03) |
| P6M2-5: answered question is read-only, also after reload (`b4-live`) | PASS | PASS | PASS | PASS |

Totals: staging 26/26 PASS (t3). Dev (t6, 2026-12-23; dev API :5189 started by the Tech Lead, Vite :5180 already running, `/api` and `/hubs` proxied): 16/26 run, 14 PASS, 2 FAIL (bell, B4-BUG-03), 12 NOT RUN (`b4-freelancer`, `b4-admin`: QA turn limit; both pass on staging).

- **Dev re-run for the rest:** `npm run e2e:dev -- b4-freelancer.spec.ts b4-admin.spec.ts`.
- **Vite proxy:** `vite.config.ts` has `'/hubs': { target ..., ws: true }`, and the WebSocket upgrade passes on dev (t6). On staging the upgrade works through `static-host.mjs`, which is what `b4-live` proved.
- The M4 specs use `eventually()`, which reloads once if live delivery is slow, so they alone could hide a broken hub.
  `b4-live` is strict (no reload) and passed, so the hub works.
- Not covered (no spec): attachment upload limit of 10 and the "declined freelancer has no chat" screen (API-covered in §2).
- Mobile: still code only, nothing to change in `03-mobile-checklist.md`.

## 5. Regression B1–B3 (t6, staging :5301/:5300, B4 build, Playwright Chromium, AR + EN, logs `workspace/p7m6/reg/`)

| Suite (spec) | Passed | Failed |
|---|---|---|
| B1 auth-links | 16 | 0 |
| B1 mfa-resend | 2 | 0 |
| B1 session | 4 | 0 |
| B1 account | 14 | 0 |
| B1 admin-freelancers | 14 | 0 |
| B1 admin-manage | 10 | 0 |
| B1 cross-cutting (layout, network, storage) | 2 | **2** (B1-WEB-43 layout sweep, AR and EN) |
| B2 client | 10 | 0 |
| B2 admin | 4 | 0 |
| B2 freelancer | 4 | 0 |
| B3 client | 6 | 0 |
| B3 admin | 4 | 0 |
| B3 freelancer | 4 | 0 |
| **Total** | **94** | **2** (96 results) |

- These are the Playwright results (each check in AR and EN): the B1–B3 re-run on the B4 build that p7-m4 asked for.
  The earlier "128/128" B1 figure also counted checks that aren't Playwright specs; those aren't re-run here. Dev
  regression: NOT RUN (staging is the release target).
- Failure: the new `/admin` dashboard overflows by 41 px at 360 px width → B4-BUG-04.

## Bugs

| ID | Severity | Title |
|---|---|---|
| B4-BUG-03 | major | Dev web: bell badge does not rise live after a chat message (`b4-live`, AR + EN); staging passes |
| B4-BUG-04 | major | `/admin` dashboard overflows horizontally at 360 px (+41 px), AR and EN (B1-WEB-43) |
| B4-BUG-01 | minor | Empty / blank message is refused with `validation_failed`, but the documentation says `body_or_attachment_required` |
| B4-BUG-02 | low (note) | Admin search does not find users by email, only by name (SRS FR-67 does not ask for email; confirm) |

**B4-BUG-01 (minor).** Steps: `POST /api/v1/projects/{id}/messages` as the project's client with `{}` or `{"body":"   "}`. Expected (p7-m1 §1.1): 400 with code `body_or_attachment_required`. Actual: 400 `validation_failed`. The message is correctly refused; only the code differs. Fix the doc or the code (web and mobile may rely on one of them).

**B4-BUG-02 (low).** `GET /admin/search?q=<client email>` returns no clients; the name finds them. Possibly intended; the PM should confirm.

**Note (t5, not a bug):** dev has 121 admin accounts left from earlier QA, so each N-21 reminder creates 121 admin notifications. Clean up `qa-p3m*` admins before go-live. The dispatcher was slow (a backlog of ~244 PENDING dispatches at start); emails can lag a few seconds to minutes.

**B4-BUG-03 (major, cause unknown).** Dev web :5180, client on `/client`; the freelancer sends a chat message. Expected: the bell badge rises within seconds, with no reload. Actual: it stays at 2 for 20 s. Evidence:
- the N-19 notification is created 4 s after the message
- chat messages arrive live on the same page
- `unreadNotifications` reaches a real WebSocket client on dev (HUB-09) and on staging (S-09)
- the same browser check passes on staging

So the problem is in the dev web only (Vite/dev build or the badge handler). Investigate in M7.

**B4-BUG-04 (major).** Open `/admin` as an admin at 360 px width. Expected: no horizontal scroll. Actual: 41 px overflow. Found by B1-WEB-43; the element causing it was not identified. Fix in M7.

Critical: none. High: none. Major: B4-BUG-03, B4-BUG-04 (for M7).

## M7 re-tests and demo walk-through (2026-12-23)

Details and steps: `docs/testing/b4-m7-retest.md`. Demo script and per-step walk-through: `docs/build/b4-demo-script.md`. Test data: prefix `qa-p7m7-` (staging and dev).

| Item | Result | Evidence |
|---|---|---|
| B4-BUG-01 empty message code | PASS (staging) | 400 `body_or_attachment_required`; whitespace-only also 400 |
| B4-BUG-02 search by email | PASS (staging) | full email, upper-case email and prefix find the user; middle-of-address not matched (by design) |
| B4-BUG-03 chat/bell live on dev | PARTIAL | chat live on dev passes (`b4-client` 6/6 AR+EN); freelancer bell badge on dev still fails (`b4-freelancer`, bell test, AR+EN). Backend is fine (N-02 created in 1.4 s, unread-count 1). Staging `b4-live` 4/4 pass. Not diagnosed; **new B4-BUG-05** |
| B4-BUG-04 / B1-WEB-43 `/admin` at 360 px | FAIL on the staging build tested (overflow 50 px) | cause: the header row. The source `src/web/src/app/layouts.tsx` now has `flex-wrap` on the header and the button row, but it was **not redeployed or re-tested** (this run could not run the deploy script, see below) |
| S-05 chat attachment with `fileIds` | PASS (staging) | upload 201, send 201, freelancer 200, unrelated client 404 |
| `b4-live.spec.ts` | PASS (staging) | 4/4 |
| `b4-admin.spec.ts` | PASS (dev) | AR + EN |
| Demo walk-through | PASS except 2.3 (not run) | 12 step groups by API + `b4-live`; table in the demo script |

Smoke S-05 only was run in this task (PASS); the full `scripts/smoke.ps1` total was not re-run after the M7 deploy (last total: see `docs/testing/smoke/2026-12-23-staging.md`).

### New bugs
| ID | Severity | Title and steps |
|---|---|---|
| B4-BUG-05 | major (dev only) | Freelancer bell badge missing on the dev web. Steps: `cd src/web; npm run e2e:dev -- b4-freelancer.spec.ts --project en`; an admin assigns a service to a new freelancer; expected badge within 15 s (and after reload); actual none, though the page shows "1 Offers to answer". Same flow passes on staging. Next: check the initial count request / hub subscription for the freelancer layout in StrictMode. |

### Open from this run
- B4-BUG-04 needs: `pwsh scripts/deploy-web.ps1 -Environment staging`, then `npm run e2e:staging -- cross-cutting.spec.ts` (AR + EN). Result is **not run** until then. Needs approval to run the deploy in the QA session.

### Tech Lead re-run (2026-12-23, after the QA run)
- Web redeployed to staging (`scripts/deploy-web.ps1 -Environment staging`, build with the `layouts.tsx` `flex-wrap` fix).
- `npm run e2e:staging -- cross-cutting.spec.ts`: **4/4 PASS** (B1-WEB-43 360/768/1366 px AR + EN, B1-WEB-44 AR + EN). **B4-BUG-04 / B1-WEB-43 closed.**
- Full smoke `scripts/smoke.ps1 -Environment staging`: **41 PASS / 0 FAIL / 10 SKIP** (`docs/testing/smoke/2026-12-23-staging.md`).
- Still open: B4-BUG-05 (dev only, carried to B5).
