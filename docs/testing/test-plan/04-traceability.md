# 04 Traceability matrix

Levels: **U** unit, **I** integration (native PostgreSQL), **A** API black box, **W** web end-to-end, **M** mobile
(widget/integration test or manual checklist), **X** manual/exploratory. Build = first build milestone in which the
requirement can be tested (build-plan §2); later builds re-run it as regression. "B0" rows marked *smoke* have a case
in `b0-smoke-cases.md`. Case ids (TC-n) are added in `test-cases.md` as each build starts.

## 1. Functional requirements

| FR | Subject | Levels | Build |
|---|---|---|---|
| FR-01 | Email + password sign-up/sign-in, verification | U I A W M | B0 (sign-in, *smoke*), B1 (verification) |
| FR-02 | Mobile + OTP | U I A W M | B1 |
| FR-03 | Google and Apple sign-in | I A M X | B1 |
| FR-04 | One person, one account, linking | U I A | B1 |
| FR-05 | Self sign-up always Client (BR-01) | I A | B0 (*smoke*, client register), B1 |
| FR-06 | Admin creates freelancer/admin, invitation | I A W | B1 |
| FR-07 | Password reset | I A W | B1 |
| FR-08 | Admin second factor | I A W | B1 |
| FR-09 | Roles loaded at sign-in, checked on every call | U I A | B0 (*smoke* 403) |
| FR-10 | Account deletion, refused in active states | I A W M | B1 |
| FR-11 | Interface language AR/EN, default Arabic | U W M | B0 (*smoke*), B1 (stored) |
| FR-12 | Admin creates freelancer | I A W | B1 |
| FR-13 | Edit roles/services, deactivate (BR-22) | I A W | B1 |
| FR-14 | Admin manages admins | I A W | B1 |
| FR-15 | Admin views/deactivates clients | I A W | B0 (list, *smoke*), B1 |
| FR-16 | Deactivated users cannot sign in | I A | B1 |
| FR-17 | Freelancer list, filters, resend invitation | I A W | B1 |
| FR-18 | Catalog starts with 16 services | I A | B0 (*smoke*) |
| FR-19 | Admin adds/edits service | U I A W | B1 |
| FR-20 | Stop/reactivate service | I A W | B1 |
| FR-21 | Admin manages lookups | I A W | B1 |
| FR-22 | Project fields (wizard) | U I A W M | B2 |
| FR-23 | Mandatory fields to submit | U A W M | B2 |
| FR-24 | Draft, delete, purge notice | I A W | B2 |
| FR-25 | Unique references (project, service) | U I | B2 |
| FR-26 | Edit until first IN_PROGRESS | I A W | B2 |
| FR-27 | Add service to ACTIVE project | I A W | B2 |
| FR-28 | Client project page | W M X | B2 |
| FR-29 | Design only / implementation only / both | A W | B2 |
| FR-30 | Design link or own files (Yes) | U I A W | B2 |
| FR-31 | Optional design link | U A | B2 |
| FR-32 | One design per implementation, many per design | I A | B2 |
| FR-33 | Per-service tracking | I A | B2 |
| FR-34 | Note per service | A W | B2 |
| FR-35 | Admin queue, oldest first | I A W | B2 |
| FR-36 | Assign to eligible freelancer (BR-04, DA-05) | U I A W | B2 |
| FR-37 | Offer view, accept/decline with reason | I A W | B2 |
| FR-38 | Candidate info for assignment | A W | B2 |
| FR-39 | Reassign with reason (BR-27) | I A W | B2 |
| FR-40 | No expiry, 48 h reminder | I (clock) | B2 (rule), B4 (reminder) |
| FR-41 | Information request/reply on service page | I A W | B3 |
| FR-42 | Deliverables: files and links by round | I A W | B3 |
| FR-43 | Deliver a round | U I A W | B3 |
| FR-44 | Accept or request revision | U I A W M | B3 |
| FR-45 | 3 revision rounds in total | U I A | B3 |
| FR-46 | Extra rounds granted, logged (AUD-07) | I A W | B3 |
| FR-47 | Deliverables not deletable after delivery | I A | B3 |
| FR-48 | WAITING_FOR_DESIGN, not assignable | U I A | B3 |
| FR-49 | Automatic hand-over offer to same freelancer | U I A | B3 |
| FR-50 | Double acceptance, no rating on approval card | I A W M | B3 |
| FR-51 | Decline → SUBMITTED | I A | B3 |
| FR-52 | Several implementations, batch approval | I A W M | B3 |
| FR-53 | One chat per project, participants | I A W | B4 |
| FR-54 | Messages, attachments, admin hides | I A W | B4 |
| FR-55 | Unread counters | I A W M | B4 |
| FR-56 | Near real-time (SignalR) | I W M X | B4 |
| FR-57 | Notifications: in-app, email, push | I A X | B4 |
| FR-58 | Notification list, mark read, links | A W M | B4 |
| FR-59 | Turn off email for chat/reminders | I A | B4 |
| FR-60 | Notification language per recipient | I | B4 |
| FR-61 | Rate 1–5 + comment on COMPLETED | I A W M | B3 |
| FR-62 | One rating, immutable | I A | B3 |
| FR-63 | Ratings admin-only (DA-06) | I A W | B3 |
| FR-64 | Admin hides review comment | I A W | B3 |
| FR-65 | Role-filtered lists, search, filters | I A W M | B4 |
| FR-66 | History timeline per service | I A W | B2 |
| FR-67 | Admin dashboard, global search | I A W | B4 |
| FR-68 | Freelancer dashboard, no ratings | A W | B4 |
| FR-69 | Whole UI in AR (RTL) and EN (LTR) | W M X | B0 (shells, *smoke*), B5 (full) |
| FR-70 | SAR, Gregorian, Western digits, Asia/Riyadh, +966 | U W M | B0 (digits), B2+ |
| FR-71 | AR/EN names for catalog and lookups, user text as typed | I A W | B0 (seed names), B1 |

## 2. Use cases

| UC | Subject | Levels | Build | UC | Subject | Levels | Build |
|---|---|---|---|---|---|---|---|
| UC-01 | Sign up | A W M | B0/B1 | UC-14 | Release implementation after design | I A | B3 |
| UC-02 | Sign in | A W M | B0 (*smoke*)/B1 | UC-15 | Approve hand-over implementer | A W M | B3 |
| UC-03 | Profile / delete account | A W M | B1 | UC-16 | Hold / resume / cancel | I A W | B2 |
| UC-04 | Create and submit project | A W M | B2 | UC-17 | Chat | A W M | B4 |
| UC-05 | Choose services, link design | A W | B2 | UC-18 | Rate freelancer | A W M | B3 |
| UC-06 | Edit project / add / cancel service | A W | B2 | UC-19 | Manage freelancers | A W | B1 |
| UC-07 | Assign / reassign | A W | B2 | UC-20 | Manage catalog and lookups | A W | B1 |
| UC-08 | Respond to offer | A W | B2 | UC-21 | Manage admins and clients | A W | B1 |
| UC-09 | Ask client for information | A W | B3 | UC-22 | Track, dashboards | A W M | B2/B4 |
| UC-10 | Reply to information request | A W M | B3 | UC-23 | Receive notifications | I A X | B4 |
| UC-11 | Deliver work | A W | B3 | UC-24 | Send reminders | I (clock) | B4 |
| UC-12 | Review delivery | A W M | B3 | UC-25 | Record history | I A | B2 (all through B3) |
| UC-13 | Grant extra revision rounds | A W | B3 | | | | |

## 3. Non-functional requirements and audit

| Req | Levels | Build |
|---|---|---|
| NFR-01 one API for web and mobile | A | B0 |
| NFR-02 role and record-level authorization | I A (authorization matrix) | B0 (role), B2 (record level) |
| NFR-03 HTTPS, tokens, lockout, rate limit | A, security test | B0 (tokens, lockout), B5 (HTTPS in cloud) |
| NFR-04 OTP rules | I A | B1 |
| NFR-05 file checks, scan, signed links | I A X | B2 |
| NFR-06/07 performance, capacity | k6 | B5 |
| NFR-08 availability, backup, restore | X (drill) | B0 (restore run), B5 |
| NFR-09 platforms | X, manual checklist | B5 |
| NFR-10 localization | W M | B0 |
| NFR-11 accessibility | X (axe, screen reader) | B5 |
| NFR-12 table-driven workflow | U (architecture test) | B2 |
| NFR-13/14 PDPL, data residency | X (review) | B5 |
| NFR-15 identity/roles separation | I | B0 |
| NFR-16 store compliance | X, M | B5 |
| NFR-17 outbox, retries | I | B4 |
| NFR-18 optimistic concurrency | I | B2 |
| NFR-19 logs, correlation id, health | A (health *smoke*), X | B0 |
| NFR-20 API versioning (`/api/v1`) | A | B0 |
| NFR-21 / AUD-04 append-only history | I (UPDATE refused, SQLSTATE 42501) | B0 (*smoke* via `verify`) |
| NFR-22 retention | I | B1 (policies seeded in B0) |
| AUD-01..03, 05, 07 | I A | B2, B3 |
| AUD-06, AUD-08 | I A | B1 |

## 4. B1 test case ids (p3 M6 t1, 2026-12-20)

Cases are in [../b1-test-cases.md](../b1-test-cases.md) (parts `b1-test-cases/01-api-cases.md`, `02-web-cases.md`,
`03-mobile-checklist.md`). `API-nn` = B1-API-nn, `WEB-nn` = B1-WEB-nn, `MOB-nn` = B1-MOB-nn. **IT** = verified by an existing
xUnit test. **B2** = part of the case can only run when B2 endpoints exist (listed in the last column). Status of all: not run.

| Req | API | Web | Mobile (manual, client) | Not runnable in B1 |
|---|---|---|---|---|
| FR-01 | 01-11 | 01, 03-06 | 02-09, 12, 13, 15 | none |
| FR-02 | 12-17 | 07-09 | 12, 16 | real SMS provider (dev sender only) |
| FR-03 | 18-22 (20, 21 IT) | 11-13 | 12, 14 | real Google/Apple tokens (client has no projects yet): API-22, WEB-12, MOB-14 |
| FR-04 | 08, 17, 23-25 (24 IT + psql) | 16 | 19 | link steps need provider IDs |
| FR-05 | 26-29 | 10 | 13 | none |
| FR-06 | 32-37 | 02, 23, 24 | none | none |
| FR-07 | 38-41 | 25 | 17 | none |
| FR-08 | 42-48 (46, 47 IT) | 24, 26, 27 | none | token without MFA (IT only) |
| FR-09 | 34, 47, 49-53 | 02, 06, 28, 29 | 06, 10 | none |
| FR-10 | 54-60 (59 IT) | 17-22 | 20 | 409 for 4 active states over HTTP: B2 (API-59, WEB-22, MOB-20) |
| FR-11 | 61-63 | 01, 14, 15 | 02, 03, 18 | none |
| FR-12 | 64-68 | 32, 33 | none | none |
| FR-13 | 69-72 | 34-36 | none | live BR-22: B2 (API-72, WEB-36) |
| FR-14 | 37, 73-76 | 38 | none | `last_active_admin` needs a one-admin scratch DB (API-75) |
| FR-15 | 77, 78 | 39 | none | none |
| FR-16 | 76, 78-80 | 30, 35, 39 | 22 | Google/Apple path by IT only |
| FR-17 | 81-85 | 31, 37 | none | rating filter only "no ratings" until B3 |
| FR-18 | 86 | 40 | none | none |
| FR-19 | 87-89 (89 IT) | 40 | none | type lock over HTTP: B2 (API-89) |
| FR-20 | 90, 91 | 40 | none | "not selectable in new project": B2 (API-91) |
| FR-21 | 92, 93 | 41 | none | none |
| BR-01 | 26-28, 30, 31 | 10, 33 | 10, 13 | none |
| BR-22 | 71 (IT), 72 | 36 | none | live HTTP check: B2 (API-72) |
| FR-71 (B1 part) | 68, 86, 92 | 40, 41 | none | none |
| NFR-04 OTP | 15, 16 | 08 | 16 | exact limits read from the SRS at execution |
| AUD-06, AUD-08, NFR-21/22 | 56, 94-96 | 42 | none | none |
| FR-69, FR-70 (B1 screens) | 12 | 14, 43 | 07, 23, 24 | other browsers and devices: `manual-checklist.md` |

Counts: 96 API, 44 web, 24 mobile = 164 cases. B0 regression re-run list: `01-api-cases.md` §13.
