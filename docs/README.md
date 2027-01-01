# Docs index: Designer Service Requests

Every document, one line each. Read this first and open only what you need. Split documents are folders of
parts: open the contents page (the `.md` next to the folder) to pick a part, and edit the part.
Keep this index current when you add, rename, split or delete a document.

## Repository layout (monorepo, git.md §1)

The repo root is `C:\Users\khaled\Desktop\internal design\` (one Git repository):
- `src/api/docs/database-setup.md`: local DB roles, migration, seed, admin bootstrap (p2 M2 t2)
- `docs/build/p5-m3-notes.md`: p5 M3 web notes, section T1: B2 web foundation (API layer, error mapping, status badge, timeline, uploader), projects list, project wizard, decisions, what is left
- `docs/build/p5-m1-notes.md`: p5 M1 backend notes, section T1: B2 schema addition, project/service/reference/upload endpoints, scanner choice (DevStub default, ClamAV adapter), onboarding language, what is left for T2
- `docs/build/p6-m3-notes.md`: p6 M3 web notes (B3), section "Freelancer": types regenerated, ask, draft deliverables, deliver, site hand-over, read-only rounds, hand-over accept, decisions, what is left (p6 M3 t2); client part (t3); section "Admin + e2e": extra rounds, ratings list and hide comment, candidates average, Playwright B3 specs (p6 M3 t4)
- `docs/build/p6-m3-verification.md`: p6 M3 verification (B3 web): tasks, unit 228 pass, live Playwright B3 14/14 AR+EN per flow, B2 regression 18/18, open points (p6 M3 t5)
- `docs/build/p7-m1-verification.md`: p7 M1 verification (B4 backend): §1 chat (REST, SignalR hub `/hubs/realtime`), §2 notifications N-01..N-22 (in-app, email/push dev senders, device tokens, preferences, PM-accepted assumptions), §3 reminder/digest jobs and dispatcher host switch; tests 144/6/266 (p7 M1)
- `docs/build/p7-m4-notes.md`: p7 M4 web notes (B4), section "Chat": types, hub proxy, realtime client, chat screens, states, tests, open points (p7 M4 t1)
- `docs/build/p7-m7-verification.md`: p7 M7 verification (B4 fixes, review, demo): tasks t1–t6, staging re-tests (B4-BUG-01..04 pass, B4-BUG-05 dev-only open), smoke 41/0/10, how to check, open for B5, files to delete by hand (p7 M7 t6)
- `docs/build/p8-m1-verification.md`: p8 M1 verification: bell badge fix (live 4/4 dev + staging), leading-% search, Worker purge tests, production start-up guard, fake-clock digest test, openapi/web types, staging redeploy + smoke 41/0/10, files to delete by hand; task notes in `docs/build/p8-m1/t1-notes.md` … `t5-notes.md`
- `docs/build/p8-m7-verification.md`: p8 M7 TL go-live review (in progress): task list; §2 account & sign-in rules of 2026-12-27 as built (API contract changes for web/mobile, evidence: integration 334/334, smoke 41/0/10), harnesses still to adapt
- `docs/build/p8-m6-verification.md`: p8 M6 TL verification (t26): M6 criteria vs evidence (API integration 326/326, browser 118/118, mobile Android + iOS 27.3, real Google/Apple sign-in, UAT-01..17 none open), email auto-linking review (safe, audited), code changed, open items, delete-by-hand list
- `docs/build/p8-m5-verification.md`: p8 M5 verification: tasks t1–t6, tests 170/6/303, smoke 41/0/10, Worker on staging, cleanup trial, TL fixes (Redis key, ClamAV, uploads volume, CodePepper guard), open points (senders, S3)
- `docs/build/p9-m1-notes.md`: p9 M1 working notes per task (t1 SMTP email, t2/t2b FCM push + banner keys, t3 S3 storage, t4 storage copy, t5 guard, t8 app push texts: settings, live checks, test counts)
- `docs/build/p9-m2-verification.md`: p9 M2 verification (Msegat SMS OTP sender): scope, settings names, progress per task with test counts, open points
- `docs/build/p12-m1-verification.md`: p12 M1 verification (CI workflows on GitHub Actions, CR-4; TL t5): what was built, local results, TL review, CI-1..5, acceptance (first green run pending), push list, client steps, open items
  - `docs/build/p12-m1/01-api-validation.md`: API job dry run (unit 369, arch 6, integration 428) and fixes CI-1..CI-5
  - `docs/build/p12-m1/02-web-mobile-validation.md`: web job dry run (vitest 323 + 4 skipped) and Flutter static check
- `docs/build/p11-m1-verification.md`: p11 M1 verification (SMS settings in the DB + code lock rules, CR-2/CR-3): scope, task list t1–t7, progress per task, t5 drill log, DBA answers, t6 review + staging results, open points
- `docs/build/p13-m1-verification.md`: p13 M1 verification: t1 backend test-sender override, t2 web banner, t3 infra/runbook, t4 TL review + tests + staging smoke, acceptance vs CR-5, client push list + Google Cloud steps, t5 VPS redeploy + t6 client Google sign-in steps, open items
- `docs/build/p14-m1-verification.md`: p14 M1 verification: task status (t5 split into t8/t9/t10), § t5a Pixel_Test results and what's left
- `docs/testing/runs/mobile-p14.md`: p14 mobile device runs (t5a Pixel_Test auth/lock/smart_auth; t5b/t5c later)
- `docs/build/p14-m1/01-web-code-boxes.md`: p14 M1 t1 web code boxes: shared CodeInput, screens, behaviour, test counts, open points
- `docs/build/p14-m1/03-mobile-code-boxes.md`: p14 M1 t3 Flutter CodeBoxes widget, screens, Android SMS User Consent + iOS one-time-code, tests (flutter test 452/0), open points
- `docs/build/p14-m1/04-mobile-google.md`: p14 M1 t4 mobile Google plugin sign-out on every way out of the session (signOutExternal, never disconnect), tests (flutter test 457/0), open points
- `docs/build/p14-m1/02-web-google.md`: p14 M1 t2 web Google account chooser after sign-out: auto_select false, disableAutoSelect on every sign-out path, tests, manual check
- `docs/build/p11-m3-verification.md`: p11 M3 verification (QA + TL): task list t1–t9 incl. Mac tasks and C-1..C-5 mapping, fresh-DB drill, browser checks, live test SMS + change without restart, smoke, open points
  - `docs/build/p11-m3/01-acceptance-map.md`: every p11 acceptance criterion mapped to its API/unit/vitest/browser/live/Mac proof, gaps
- `docs/testing/p11-results.md`: p11 M3 browser checks on staging (AR + EN): results per check, settings before/after, `qa-p11m3-*` accounts
- `docs/build/p11-m2-verification.md`: p11 M2 verification (web SMS settings page, locked users + Unlock, sign-in lock messages; mobile code only): scope, accepted deviation, tasks t1–t5, progress, open points
- `docs/build/p9-m1-verification.md`: p9 M1 verification: acceptance vs evidence, test counts, pending Mac/client items, TL review (R-1..R-5), decisions D-1..D-5, provider settings the client must supply
- `docs/build/p8-m5/t1-backend.md`: p8 M5 t1 backend go-live settings: per-user rate limits (SEC-03), forwarded headers (SEC-04), DB pool cap + start-up guard (PERF-02), tests, smoke 41/0/10
- `docs/build/p8-m5/t2-containers.md`: p8 M5 t2 Worker Dockerfile, compose (api, worker, web), nginx security headers (SEC-10), `deploy-worker.ps1`, Worker log evidence on staging, images unbuilt, smoke 41/0/10
- `docs/build/p8-m4-verification.md`: p8 M4 verification: a11y audit + fixes, regression (browser 59×2, API 106, dotnet tests, smoke 41/0/10), M2 grant condition met, PERF-02 cause, k6 50/100 VUs, mobile checklist, open points
- `docs/build/p8-m3-verification.md`: p8 M3 verification: security (0 critical; SEC-02 high + PERF-01 fixed; open mediums with plan), load results vs NFR-06/07, client actions (k6 install, SEC-05); PERF-01 notes in `docs/build/p8-m3/t5-notes.md`
- `docs/build/p7-m6-verification.md`: p7 M6 verification (B4 QA): §1 staging backup/deploy/smoke 31/0/10 (SMK-06 now 54 tables); §2 results table; §3 bugs B4-BUG-01..04 for M7 (no critical/high); §4 not run; §5 state and how to check
- `docs/build/p7-m5-verification.md`: p7 M5 verification (B4 mobile, code only): files, endpoint-to-DTO table checked against openapi.json, push flag, decisions, open points; mobile checklist `docs/testing/b4-test-cases/03-mobile-checklist.md` (B4-MOB-01..21) (p7 M5 t1)
- `docs/build/p7-m4-verification.md`: p7 M4 verification (B4 web): tasks, unit tests/lint/build, live Playwright B4 18/18 AR+EN, Tech Lead fixes (realtime token race), review P7M4R-1..4, verdict approved (p7 M4 t5)
- `docs/build/p7-m2-verification.md`: p7 M2 verification (B4 backend): §1 dashboards (client, freelancer, admin), `GET /projects` filters and G2 chat fields, decisions; §2 admin global search, Q6 fix, frozen answers, rating summary, reply attachments, migration `B4SearchAndGuards`, timings on the DBA load data; tests 144/6/286; §3 Tech Lead review P7M2R-1..4 (p7 M2 t1 + t3)
- `docs/build/p6-m1-verification.md`: p6 M1 verification (B3 backend): transitions T-06..T-16 to tests table, new endpoints, test counts (131/6/178), dev + staging (backup, no schema change), smoke 28/0/10, openapi diff, decisions, open points (p6 M1 t1)
- `docs/build/p5-m6-verification.md`: p5 M6 verification (B2 sign-off): T1 backend fixes (P5M5-3/4/5, openapi enums), T2 web (B1-WEB-40 code, types, timeline kind bug), T3 scripts (whitespace format, deploy hang, SMK-70..72) + Tech Lead run (API 286/286, web 172/4, smoke staging 28/0/10), T4 QA re-test, T5 P5M6-1 fix, decisions (BR-27), open points
- `docs/build/p5-m5-verification.md`: p5 M5 verification (B2 QA): counts per suite (API 122/3/5, browser B2 18/18 dev + staging, B1 regression 127/128, smoke 25/0/10, API tests 285), bugs P5M5-1..7 (3 S2 fixed, 4 S4 open), changes, open points for M6
- `docs/build/p6-m4-verification.md`: p6 M4 verification (mobile B3, code only, not run): files, endpoint → Dart → DTO table (reply, deliveries, accept, request-revision, approve/decline hand-over, batch approve, rating), behaviour (allowedActions, `rated`, revisions left, site hand-over), tests, open points (url_launcher, Android queries) (p6 M4 t1)
- `docs/build/p6-m5-verification.md`: p6 M5 verification (B3 QA): tasks, API 121/122 after fixes, P6M2-8 confirmed, browser 110/110, tests 131/6/183, staging backup + deploy + smoke 28/0/10, bugs (BUG-01/03/04 fixed; BUG-02/05 Low + flaky b2-client:92 to M6), open points (dev API restart, qa-p6m5 data) (p6 M5 t4)
- `docs/build/p6-m6-verification.md`: p6 M6 verification (B3 TL): §1 fixes: BUG-02 rounds newest first, BUG-05 batch idempotency, flaky b2-client:92, case texts, API 122/122, tests green; §2 openapi/types + module removal; §3 staging backup, deploy, smoke 31/0/10 (SMK-73..75 B3); §4 review, demo, open points
- `docs/build/p6-m5-fixes.md`: p6 M5 backend fixes: root cause, fix, files and tests for B3-BUG-03 (500→409 on parallel actions), -04 (`rated` client-only), -01 (draft deliverable files hidden from the client) (p6 M5 t4)
- `docs/build/p5-m4-verification.md`: p5 M4 verification (mobile B2): §1 T1 onboarding variant A, pending-language save (`PATCH /me`), projects/services/files API layer with endpoint → Dart → openapi table; §2 T2 screens → routes → endpoints, rules (BR-28, cancel, submit, uploads), the two T1 assumptions checked in `src/api` (casing fix), contract-match table, tests (written, not run), open points (p5 M4 t1, t2)
- `docs/build/p5-m3-verification.md`: p5 M3 verification (web B2): routes per role, build and unit tests (171/4), Playwright specs `e2e/b2-*.spec.ts` (written, **live AR/EN run pending**: dev API was down), open points (p5 M3 t5)
- `docs/build/p5-m1-verification.md`: p5 M1 verification: B2 transitions to tests table (T-01..T-05, T-17..T-22, FR-27), authorization coverage, test counts (118/4/154), dev + staging migration, smoke 25/0/10, decisions, open points (p5 M1 t3)
- `docs/build/p3-m1-verification.md`: P3 M1 verification: DBA fixes, build, 133 tests, every auth flow on dev (sign-up, reset, OTP, MFA, cookie refresh, export, delete, 409/403/429), OpenAPI change, open points (p3 M1 t5)
- `docs/build/p3-m2-verification.md`: P3 M2 verification: 200 tests, 15 flows on the running dev API (admin MFA sign-in, catalog and lookups, freelancer invitation / accept / filters / resend, admin invite, client and freelancer deactivation and FR-16, audit log before/after, 403 and 401, P3M1-4 index and `v_freelancer_overview` in psql), open points (p3 M2 t3)
- `docs/build/p3-m4-verification.md`: P3 M4 verification: 37 live checks of the web flows on the dev API through the Vite proxy (EN + AR: sign-up, verify, sign-in, cookie refresh, language, export, delete, OTP, admin MFA, invitation, deactivate, audit), email-link fix, audit filter strings, frontend results, open points (p3 M4 t4)
- `docs/build/p3-m5-verification.md`: P3 M5 verification: Flutter client account screens (sign-up, verify email, email / OTP / Google / Apple sign-in, forgot password, profile + language, linked logins, delete account), hand-written API client, tests, assumptions, client run checklist, open points (p3 M5 t1; code only, not run)
- `docs/build/p3-m2-verification-flows.md`: masked transcript of the P3 M2 live flows (generated by the verification script; part of the document above)
- `docs/build/m2-verification.md`: M2 verification run: fresh DB, 16 services, sign-in 200 / wrong role 403, build and test results (p2 M2 t5)
- `docs/build/m4-verification.md`: M4 Flutter shell: files written, what could not be run here (no Flutter SDK), risks, the client's checklist (p2 M4 t3)
- `docs/build/b2-demo-script.md`: B2 client demo on local staging (about 25 min): client creates a project, admin assigns, freelancer declines/accepts, timelines per role (BR-27), what is not in B2
- `docs/build/b3-demo-script.md`: B3 client demo (AR/EN, about 25 min): deliver, revision, accept, hand-over, approval, completion, admin rating; last section = QA walk-through on staging 2026-12-22 (15/15 by API)
- `docs/build/b1-demo-script.md`: B1 client demo on local staging (about 23 min): codes from the dev outbox, client, account, admin, interactive API docs (Scalar `/scalar/v1`), what is not in B1
- `docs/build/p3-m7-onboarding.md`: P3 M7 t10, CM-01 Onboarding in the Flutter app (code only), web equivalent not needed, files, tests
- `docs/build/p3-m7-mobile-check.md`: P3 M7 t3, mobile check: no mfa/send use in the client app, sign-up 409 "email already used" message (AR + EN), files changed
- `docs/build/p3-m6-verification.md`: P3 M6 verification (B1 QA), growing file: §1 B0 smoke regression with B1 code on dev and staging (SMK-11/15/34 now run, admin MFA in the script, staging outbox finding, bugs P3M6-n) (p3 M6 t2)
- `docs/build/m6-verification.md`: M6 verification: `scripts/smoke.ps1` B0 smoke run on dev and local staging, result per SMK id, gaps (freelancer, mobile, browsers), script bugs fixed, how to re-run (p2 M6 t2). Run files: `docs/testing/smoke/<date>-<env>.md`
- `docs/build/m5-verification.md`: M5 verification run: dev one command, local staging migrate/deploy/health, staging sign-in (admin + client, AR/EN), backup + restore into a scratch DB, `check.ps1` results and open points (p2 M5 t4)
- `src/mobile/README.md`: Flutter client run guide: `flutter create`, cleartext dev settings, pub get / analyze / test, API on :5189, test passwords, done-when checklist (p2 M4)
- `src/api/` (.NET 10 API, p2 M2), `src/web/` (React + Vite, p2 M3), `src/mobile/` (Flutter client, p2 M4)
- `infra/cloud/` (cloud-only Docker files, never built yet, p2 M5)
- `scripts/`: [../scripts/README.md](../scripts/README.md): `build.ps1`, `test.ps1`, `check.ps1` replace CI until go-live; `dev.ps1`, `migrate.ps1`, `deploy-api.ps1`, `deploy-web.ps1`, `backup-db.ps1`, `restore-db.ps1` (no Docker, p2 M5; runbook in `docs/operations/environments.md`)
- `docs/` (this index)
- `.gitignore` (root + one per app), `.gitattributes`, `.editorconfig`: owned by the Tech Lead (git.md §7)

## docs/

- [artifacts.md](artifacts.md): Artifacts register (7 lines)

## docs/content/

- [content/catalog-descriptions-draft.md](content/catalog-descriptions-draft.md): DRAFT Arabic + English descriptions of the 16 catalog services, loaded by migration `20261221010000_CatalogDescriptionsDraft`, for the client's approval (p3 M7 t1)

## docs/analysis/

- [analysis/client-brief.md](analysis/client-brief.md): Client brief — full story (v2, 2026-12-17) (79 lines)
- [analysis/open-questions.md](analysis/open-questions.md): Open questions: Phase 1 (Interior Design & Fit-out Platform) (40 lines)
- [analysis/requirements-draft.md](analysis/requirements-draft.md): Requirements Draft (SRS-style) — Internal Designer Service Requests (289 lines)
- [analysis/srs-v1.0.md](analysis/srs-v1.0.md): **Current SRS v1.0**: Interior Design & Fit-out Platform, Phase 1 (split into 5 parts in `analysis/srs-v1.0/`: intro and roles, functional requirements, workflow and business rules, catalog / notifications / NFR, audit / glossary / §12 pending client decisions)
- [analysis/srs-v0.2.md](analysis/srs-v0.2.md): SRS v0.2, **superseded by v1.0** (split into 2 parts in `analysis/srs-v0.2/`)

## docs/analysis/models/

- [analysis/models/activity-project-lifecycle.md](analysis/models/activity-project-lifecycle.md): Activity: project lifecycle (creation → design → hand-over → implementation → rating) (91 lines)
- [analysis/models/class-diagram.md](analysis/models/class-diagram.md): Class diagram (high level), v1.0, consistent with ERD v1.1 (new)
- [analysis/models/dfd.md](analysis/models/dfd.md): Data flow diagrams level 0 and level 1, v1.0 (new)
- [analysis/models/request-state-draft.md](analysis/models/request-state-draft.md): Superseded stub (see service-state.md)
- [analysis/models/context-diagram.md](analysis/models/context-diagram.md): Context diagram: Interior Design & Fit-out Platform (Phase 1) (54 lines)
- [analysis/models/service-state.md](analysis/models/service-state.md): Project service lifecycle: state diagram (95 lines)
- [analysis/models/use-cases.md](analysis/models/use-cases.md): Use cases: Interior Design & Fit-out Platform (Phase 1) (239 lines)

## docs/architecture/

- [architecture/architecture.md](architecture/architecture.md): Solution architecture: Interior Design & Fit-out Platform, Phase 1 (split into 3 parts in `architecture/architecture/`; part 3 = §11.5 contract additions G1–G14 and §11.6 settled DRAFT / FR-27 rules, v1.1 2026-12-18; §11.5.5 B1 M1 deviations; §11.5.6 B1 M2 admin users / catalog / lookups / audit endpoints and error codes)
- [architecture/build-plan.md](architecture/build-plan.md): Build-phase plan (proposal) (55 lines)
- [architecture/coding-standards.md](architecture/coding-standards.md): Coding standards: Phase 1 (140 lines)
- [architecture/erd-review.md](architecture/erd-review.md): ERD review (Tech Lead) (51 lines)
- [architecture/git.md](architecture/git.md): Git rules v1.1: monorepo layout, branches, commits, PR checks via scripts, manual environments, .gitignore ownership (§7)
- [architecture/reviews/2026-12-22-b2.md](architecture/reviews/2026-12-22-b2.md): Tech Lead sign-off review of B2 (p5 M6 t5): evidence (API 286/286, web 172/4, smoke 28/0/10, B2 browser 18/18), authorization, BR-27 privacy, contract enums, scripts; minors R-1..R-7 (R-1, R-2 fixed); verdict **approved with minors**
- [architecture/reviews/2026-12-22-p6-m3.md](architecture/reviews/2026-12-22-p6-m3.md): Tech Lead review of p6 M3 (B3 web): contract, allowedActions, errors, link/file safety, i18n, tests; findings P6M3-1..5 (Low/Info); verdict **approved**
- [architecture/reviews/2026-12-22-p6-m1.md](architecture/reviews/2026-12-22-p6-m1.md): Tech Lead review of p6 M1 (B3 backend): authorization, ownership, ratings admin-only, R-3, Q1b, tests re-run 131/6/178; findings P6M1-1 (Medium, `rated` flag, fix at start of M3) to P6M1-5; verdict **approved**
- [architecture/reviews/2026-12-22-b3.md](architecture/reviews/2026-12-22-b3.md): Tech Lead review of all of B3 (p6): contract, authorization, workflow and idempotency, privacy, tests, release; findings B3R-1..5 (all Low/Info; the empty module folders still to delete); verdict **approved**
- [architecture/reviews/2026-12-23-b4.md](architecture/reviews/2026-12-23-b4.md): Tech Lead review of all of B4 (p7): contract, authorization, privacy, tests, M7 re-tests; findings B4R-1..6 (no High; B4-BUG-05 dev-only bell carried to B5); verdict **approved**
- [architecture/reviews/2026-12-27-b5.md](architecture/reviews/2026-12-27-b5.md): Tech Lead go-live review of B5 (p8 M7 t6): go-live gate item by item, M7 account rules, residual risks R-1..R-12, release notes 1.0; verdict **go-live ready apart from blockers B-1..B-12 and the t4 mobile re-run**
- [architecture/reviews/2026-12-28-r1-m1.md](architecture/reviews/2026-12-28-r1-m1.md): TL static review of the VPS package (p10 R1 m1 t4): checks run without Docker, findings R1M1-1..7, how the startup guard is handled (prelaunch vs production)
- [architecture/reviews/2026-12-22-p7-m1.md](architecture/reviews/2026-12-22-p7-m1.md): Tech Lead review of p7 M1 (chat, hub, notifications, jobs): authorization, DA-02, privacy, tests 144/6/266, staging smoke 31/0/10; findings P7M1R-1..5 (no High); verdict **approved**
- [architecture/reviews/2026-12-21-p5-m4.md](architecture/reviews/2026-12-21-p5-m4.md): Tech Lead review of p5 M4 mobile B2 (t3): 20 paths + PATCH /me checked against openapi, onboarding variant A, hidden offered freelancer, client cancel (cancel only), errors, no secrets; not compiled (no Flutter SDK); verdict **approved with minors**
- [architecture/reviews/2026-12-21-p5-m3.md](architecture/reviews/2026-12-21-p5-m3.md): Tech Lead review of p5 M3 web B2 (t6): 18/18 live AR/EN browser tests, unit 172/172, 3 fixes (404 on a reassigned offer, queue search hint, unit-test workers), privacy, decline reason, role routes, no secrets; verdict **approved with minors**
- [architecture/reviews/2026-12-21-p5-m1.md](architecture/reviews/2026-12-21-p5-m1.md): Tech Lead review of p5 M1 backend B2 (t4): tests 276/276, authorization, validation, EF only, history, hidden offered freelancer, client cancel; R-1 signing key fixed, minors R-2..R-6, verdict **approved with minors**
- [architecture/reviews/2026-12-21-b1.md](architecture/reviews/2026-12-21-b1.md): Tech Lead sign-off review of B1 (p3 M7 t6): evidence (tests, 128/128 browser checks, staging smoke), security checks, minors R-1..R-7, verdict **approved with minors**
- [architecture/reviews/2026-12-19-m4-flutter-shell.md](architecture/reviews/2026-12-19-m4-flutter-shell.md): Tech Lead review of the Flutter client shell (p2 M4 t4): static review only, findings and open points
- [architecture/risks.md](architecture/risks.md): Technical risk list (20 lines)
- [architecture/tech-stack.md](architecture/tech-stack.md): Tech stack decisions: Phase 1 (79 lines)

## docs/database/

- [database/dba-review.md](database/dba-review.md): DBA review of the database design (Phase 1) (split into 2 parts in `database/dba-review/`)
- [database/reviews/2026-12-22-p6-m2.md](database/reviews/2026-12-22-p6-m2.md): DBA review of the B3 database on `dsr_dev` (p6 M2 t1; no M1 migration): rounds, deliverables, ratings, questions, hand-over, grants, audit; EXPLAIN on 40k services / 94k deliverables / 9k ratings (rolled back); findings P6M2-1..8 (Medium: ratings list index, delivery round freeze trigger, rating insert check, `dsr_app` grants; one migration `B3Guards`); re-check (t3): P6M2-1..4, -7 closed on dev + staging (ratings list 4,048 to 8.7 ms), -5, -6 deferred to B4, -8 QA M5; verdict **approved**
- [database/reviews/2026-12-21-p5-m2.md](database/reviews/2026-12-21-p5-m2.md): DBA review of the B2 migration `B2ProjectsFoundation` and B2 indexes on `dsr_dev` (p5 M2 t1): EXPLAIN on 40k services / 120k history rows (rolled back), idempotency_keys, append-only history, grants, check constraints; findings P5M2-1..8 (3 Major: queue index, list index, idempotency purge); T3 re-check: **approved** (migrations identical on dev and staging, no open High or Major; Minor follow-ups: count without joins, search plan, Worker `Retention` connection)
- [database/reviews/2026-12-22-p7-m3.md](database/reviews/2026-12-22-p7-m3.md): DBA review of the B4 database (p7 M3 t1): chat/notification indexes, grants, retention, leftovers; 5 admin queries still 0.8-2.5 s at 40k services after VACUUM; findings P7M3-1..10 (4 Medium) and the fix spec for one migration (status counts, client-wait, workload tables, indexes, grants); verdict **not yet approved**
- [database/reviews/2026-12-29-p11-m1.md](database/reviews/2026-12-29-p11-m1.md): DBA review of the 4 p11 m1 migrations (SMS/security settings table, user lock columns, token max attempts, audit/refresh CHECKs): types, single row, ALTER cost, grants, Down, VPS grants check; findings P11-DB-1..10; verdict **approve with conditions**
- [database/reviews/2026-12-29-r1-m3.md](database/reviews/2026-12-29-r1-m3.md): DBA review of the VPS production database and backups (p10 R1 m3 t4): roles/grants/pool budget, backup completeness, restore drill gaps, retention vs SRS, M3-5 recommendation (EF migration + deploy check); findings R3M3-1..13 (1 High until the pCloud restore, 5 Medium); verdict **approve with conditions**
- [database/reviews/2026-12-23-p8-m2.md](database/reviews/2026-12-23-p8-m2.md): DBA review p8 M2 (B5): §1 admin/list/search queries at 81k services (all within target, no fix needed); §2 grants and roles (PUBLIC schema USAGE revoked, dsr_app default privileges SELECT-only, DELETE revoked on 17 tables; `infra/db/fix-grants-p8m2.sql`); §3 restore drill (dump 2.9 s, restore 7.7 s, counts/migrations/grants equal)
- [database/reviews/2026-12-20-b1.md](database/reviews/2026-12-20-b1.md): DBA review of the B1 database changes on `dsr_dev` (p3 M3 t1): consents append-only (Major B1-1), audit log, grants, freelancer overview plan, M2-2..M2-5 still fixed; findings B1-1..11 + R-1; Fixes (migration `ConsentsAppendOnly`) and Re-check: **approved with minors**
- [database/reviews/2026-12-19-p3-m1-migrations.md](database/reviews/2026-12-19-p3-m1-migrations.md): DBA review of the p3 M1 migrations on `dsr_dev` (p3 M1 t4): verdict approved with minors; M2-2..M2-5 confirmed fixed; findings P3M1-1..5
- [database/reviews/2026-12-18-m2-migration.md](database/reviews/2026-12-18-m2-migration.md): DBA review of the first migration on `dsr_dev` (p2 M2 t4): ownership, grants, triggers, indexes, locale; findings M2-1..9 (raw output in `inspect-2026-12-18.txt`)
- [database/erd.md](database/erd.md): Database design (ERD): Interior Design & Fit-out Platform, Phase 1 (v1.1, split into 10 parts in `database/erd/`; §3.6–§3.9 retention, outbox lease, Arabic search, composite FKs are in part 10)

## docs/design/

- [design/design-system.md](design/design-system.md): Design System: "Masar" UI kit (RTL-first, Arabic + English) (split into 4 parts in `design/design-system/`)
- [design/flows.md](design/flows.md): User flows and information architecture (Phase 1) (split into 3 parts in `design/flows/`)
- [design/handoff.md](design/handoff.md): Developer handoff: screen → route / Flutter page → API, states, actions per status, UC coverage matrix, contract gaps, open questions (split into 5 parts in `design/handoff/`)
- [design/tokens.json](design/tokens.json): (104 lines)
- [design/wireframes-mobile-client.md](design/wireframes-mobile-client.md): Wireframes: Flutter client app (clients only) (197 lines)
- [design/wireframes-web-admin.md](design/wireframes-web-admin.md): Wireframes: admin web app (170 lines)
- [design/wireframes-web-client.md](design/wireframes-web-client.md): Wireframes: client web app, auth and shared screens (372 lines)
- [design/wireframes-web-freelancer.md](design/wireframes-web-freelancer.md): Wireframes: freelancer web app (125 lines)

## docs/design/screens/

- [design/screens/index.html](design/screens/index.html): Index of all mockups (AR/EN links) and wireframes
- [design/screens/mobile-client-onboarding.html](design/screens/mobile-client-onboarding.html): Flutter client onboarding CM-01 (p4 M1), 3 slides, AR/EN, last-slide variants A (Create account + Sign in) / B (Start), notes vs Flutter strings; draft texts
- [design/screens/mobile-client-home.html](design/screens/mobile-client-home.html): Flutter client Home CM-02 in a phone frame, AR/EN toggle, states ok/empty/loading/error/offline
- [design/screens/mobile-client-project.html](design/screens/mobile-client-project.html): Flutter client Project page CM-05, AR/EN, states incl. ⋯ menu sheet
- [design/screens/mobile-client-delivery-review.html](design/screens/mobile-client-delivery-review.html): Flutter client Review delivery CM-08 + DLG-02 sheets, AR/EN, limit state
- [design/screens/web-admin-dashboard.html](design/screens/web-admin-dashboard.html)(design/screens/web-admin-dashboard.html): (153 lines)
- [design/screens/web-admin-queue.html](design/screens/web-admin-queue.html): (162 lines)
- [design/screens/web-client-delivery-review.html](design/screens/web-client-delivery-review.html): (146 lines)
- [design/screens/web-client-handover.html](design/screens/web-client-handover.html): (130 lines)
- [design/screens/web-client-project.html](design/screens/web-client-project.html): (185 lines)
- [design/screens/web-client-wizard.html](design/screens/web-client-wizard.html): (199 lines)
- [design/screens/web-freelancer-offer.html](design/screens/web-freelancer-offer.html): (145 lines)
- [design/screens/web-freelancer-workspace.html](design/screens/web-freelancer-workspace.html): (155 lines)

## docs/operations/

- [operations/ci.md](operations/ci.md): CI on GitHub Actions (p12): triggers, the 3 jobs, throw-away values, local equivalents, reading failures + artifacts, re-run, free-minutes budget, branch-protection settings for the client, failing-test acceptance check, what CI does not cover

- [operations/backup-restore.md](operations/backup-restore.md): Backup and restore runbook: RPO/RTO targets, what to back up (DB, uploads, roles), local backup, restore drill, real recovery, verify queries, cloud PITR/snapshots/Saudi region/quarterly drill (p8 M2); §9 production VPS; §10 migration rollback rules (after go-live = restore, NOT VALID CHECKs, fix-grants on a new server; p11)
- [operations/production-readiness.md](operations/production-readiness.md): Production readiness pack (cloud-agnostic, p8 M5): contents page and blockers; parts in `operations/production-readiness/`:
  - [01-config-secrets-checklist](operations/production-readiness/01-config-secrets-checklist.md): every production setting by app (names only), pool cap, forwarded headers, start-up guard, providers, compose-vs-code gaps
  - [02-deploy-rollback-runbook](operations/production-readiness/02-deploy-rollback-runbook.md): first deploy, later deploys, migrations with GRANTs, app and database rollback, go/no-go list
  - [03-monitoring-alerts](operations/production-readiness/03-monitoring-alerts.md): health endpoints, logs, metrics, alert thresholds, who gets alerts
  - [04-database-go-live](operations/production-readiness/04-database-go-live.md): roles, `fix-grants-p8m2.sql` + audit, roles copy, uploads backup at the DB's point in time, restore test
  - [05-go-live-cleanup](operations/production-readiness/05-go-live-cleanup.md): the `qa-*` go-live cleanup script (`infra/db/go-live-cleanup.sql`, `scripts/go-live-cleanup.ps1`): what is removed, how to run, trial counts
  - [06-store-legal-drafts](operations/production-readiness/06-store-legal-drafts.md): links to the store and legal drafts and the client's open points (t5)
  - [07-changes-since-m5](operations/production-readiness/07-changes-since-m5.md): changes since M5 for production: SMTP/FCM/S3 senders, refresh grace window, verified-email sign-up, 7-day purge, admin no-social, `ExternalAuth` ids, mobile release flags (p8 M7 t5)
  - [08-go-live-blockers](operations/production-readiness/08-go-live-blockers.md): go-live blocker list (owner, what, status), before-go-live list, done since M5 (p8 M7 t5)
- [operations/vps-runbook.md](operations/vps-runbook.md): VPS runbook (p10 R1; in use on the VPS since m1, updated through m4 step A): contents page; parts in `operations/vps-runbook/`:
  - [00-client-access-steps](operations/vps-runbook/00-client-access-steps.md): client copy-paste steps: team SSH key, own sudo user, `deploy` user, GitHub read-only deploy key, reporting done
  - [01-overview-and-first-install](operations/vps-runbook/01-overview-and-first-install.md): architecture diagram, `/opt/masar` layout, first install (bootstrap, `.env`, FCM key, first deploy, first admin), SSH tunnel
  - [02-config-and-modes](operations/vps-runbook/02-config-and-modes.md): `.env` groups and how to generate values, prelaunch vs production + startup guard, go-to-production checklist, changing a DB password, preview gate (§6)
  - [03-deploy-rollback-ops](operations/vps-runbook/03-deploy-rollback-ops.md): deploy, tags, rollback, forward-only migrations, health/status, logs, restart, disk/pruning, §6a free-space checks + uploads growth (R3M3-7), common failures
  - [04-move-server-and-next](operations/vps-runbook/04-move-server-and-next.md): move to a new server, what m2/m3/m4 add, what is not verified, risks
  - [06-client-pcloud-connect](operations/vps-runbook/06-client-pcloud-connect.md): client steps: pCloud token via `rclone authorize` on his own computer + `pcloud-connect.sh` (hidden input, root 600), save the backup key, first off-server test
  - [07-step-b-dns-tls](operations/vps-runbook/07-step-b-dns-tls.md): m4 step B (t7): Cloudflare DNS records for masar-tech.io (A, www CNAME, CAA, SPF, DMARC; DNS only, no AAAA/MX), settings to leave alone, step order, gate password, checks, B0 code changes, §7a move to design-app.masar-tech.io (DNS rounds, switch plan, WWW_REDIRECT), later mailbox SPF/DMARC/MX
  - [08-step-c-production-mode](operations/vps-runbook/08-step-c-production-mode.md): m4 step C (t8, prepared): guard list vs. VPS, client inputs (Gmail app password, Msegat registered sender, FCM key) via `provider-connect.sh`, blockers C-1..C-5, decisions D-1..D-4, switch order, no-data smoke, rollback
  - [05-host-hardening](operations/vps-runbook/05-host-hardening.md): m2 `harden.sh` (SSH keys only, nftables, fail2ban, security updates, swap, UTC, logs), safe SSH changes, health check + alerts, email hook, client steps
- [operations/store-listing.md](operations/store-listing.md): App Store + Google Play listing drafts AR/EN: name, descriptions, keywords, category, age rating, screenshot list, Apple privacy labels, Google data safety (p8 M5 t5, draft for the lawyer)
- [legal/privacy-policy-draft.md](legal/privacy-policy-draft.md): Privacy policy draft AR/EN (PDPL rights, retention, providers, cross-border), placeholders, for the client's lawyer
- [legal/terms-of-use-draft.md](legal/terms-of-use-draft.md): Terms of use draft AR/EN (accounts, workflow, no payments, content, liability), placeholders, for the client's lawyer
- [operations/environments.md](operations/environments.md): Environments (dev, local staging, future cloud), ports, secrets, deploy runbook, backup/restore + retention, Redis/S3 plan, cloud backup policy (p2 M5); §10 production settings; §11 SMS + code-lock settings in the DB, `Sms:TestSendPerHour`, DbTool `DSR_TARGET_DATABASE` (p11)

- [operations/auth-providers-setup.md](operations/auth-providers-setup.md): Client guide: Google/Firebase and Apple sign-in setup, config keys (`ExternalAuth:*`), future SMS/email providers (p3 M1)

## docs/api/

- [api/openapi.json](api/openapi.json): OpenAPI document of the API, regenerated by the integration test `OpenApiDocumentTests` (p3 M1 t3; updated in p3 M2 with the admin catalog, lookups, audit-log, freelancer, admin and client endpoints)

## docs/testing/

- [testing/b5-security.md](testing/b5-security.md): B5 security: OWASP ASVS L2 self-assessment of the API, dependency scan, findings SEC-xx (p8 M3 t1; §4 authorization/upload checks filled by QA t2)

- [testing/b5-performance.md](testing/b5-performance.md): B5 load test with k6 on staging (NFR-06/07): scripts `tests/load/`, profile, results, how to run (p8 M3; NFR-06 met with an interim Node runner after PERF-01 fixes: all p95 < 1.6 s at 100 users, 0% errors; §7 k6 on staging in p8 M4: 50 and 100 VUs, 0% errors, all thresholds met)
- [testing/test-plan.md](testing/test-plan.md): Phase 1 test plan (contents page, 5 parts in `testing/test-plan/`)
- [testing/test-plan/01-scope-and-levels.md](testing/test-plan/01-scope-and-levels.md): scope by SRS area, test levels, platforms, devices, browsers
- [testing/test-plan/02-environments-and-data.md](testing/test-plan/02-environments-and-data.md): dev / local staging / cloud later, run scripts, accounts, test data
- [testing/test-plan/03-entry-exit-severity.md](testing/test-plan/03-entry-exit-severity.md): entry/exit criteria B0..B5 + R1, severity S1–S4, priority, bug process
- [testing/test-plan/04-traceability.md](testing/test-plan/04-traceability.md): FR-01..FR-71, UC-01..UC-25, NFR/AUD → test level and build milestone
- [testing/test-plan/05-release-signoff.md](testing/test-plan/05-release-signoff.md): R1 QA sign-off checklist and report template
- [testing/playwright-howto.md](testing/playwright-howto.md): how to run the 32 B1 browser cases (64 tests, AR + EN) with Playwright: groups, env vars, dev/staging, results (p3 M7 t2)
- [testing/b1-browser-checks.md](testing/b1-browser-checks.md): results of the 32 B1 browser cases per environment and language (p3 M7 t8, t12). **Status: 128/128 pass** (dev + staging, ar + en); failures F-1..F-6 with cause and fix; bug P3M7-1 fixed. Runner: `npm run e2e:all:dev|staging` (`src/web/scripts/e2e-all.mjs`)
- [testing/b1-test-cases.md](testing/b1-test-cases.md): B1 test cases (accounts and catalog, FR-01..FR-21, BR-01, BR-22): contents page with conventions, QA prefix `qa-p3m6-`, outbox note, setup and clean-up (p3 M6 t1; 164 cases, not run yet)
- [testing/b1-test-cases/01-api-cases.md](testing/b1-test-cases/01-api-cases.md): B1-API-01..96 (auth, invitation, roles, deletion, freelancers, admins, clients, catalog, lookups, audit) + B0 regression re-run list incl. SMK-11/15/34
- [testing/b1-test-cases/02-web-cases.md](testing/b1-test-cases/02-web-cases.md): B1-WEB-01..44 in Arabic and English, each marked Browser or HTTP level
- [testing/b1-test-cases/03-mobile-checklist.md](testing/b1-test-cases/03-mobile-checklist.md): B1-MOB-01..24 manual checklist for the client, pointing to `src/mobile/README.md` §8 and §8b, with a result record
- [testing/b2-test-cases.md](testing/b2-test-cases.md): B2 test cases (projects and workflow core, FR-22..FR-35, T-01..T-05, T-17..T-22): contents page with conventions, QA prefix `qa-p5m5-`, admin MFA code from the dev outbox, clean-up; 206 cases, API + web run in p5 M5, mobile waits for the client (p5 M5 t1)
- [testing/b2-test-cases/01-api-cases.md](testing/b2-test-cases/01-api-cases.md): B2-API-01..44 (project draft CRUD, submit, services, FR-27, uploads and references, scanner)
- [testing/b2-test-cases/01b-api-cases-workflow.md](testing/b2-test-cases/01b-api-cases-workflow.md): B2-API-45..130 (admin queue, assign, accept, decline, hold, resume, reassign, cancel, unlink, history, hidden offered freelancer, concurrency, authorization matrix, validation, `PATCH /me`) + transition/route coverage map
- [testing/b2-test-cases/02-web-cases.md](testing/b2-test-cases/02-web-cases.md): B2-WEB-01..44 in Arabic and English, mapped to the nine flows of `e2e/b2-client|admin|freelancer.spec.ts` or marked manual / add
- [testing/b2-test-cases/03-mobile-checklist.md](testing/b2-test-cases/03-mobile-checklist.md): B2-MOB-01..32 manual checklist for the client's Mac (onboarding variant A, language saved, wizard, uploads, cancel, add service), pointing to `src/mobile/README.md` §8b and §8c, with a result record
- [testing/b2-results.md](testing/b2-results.md): B2 results (p5 M5): summary table, API cases on dev (122 pass, 3 fail S4, 5 blocked of 130), smoke staging 25/0/10, B2 browser checks 18/18 dev + staging (AR + EN), B1 regression 127/128, bugs P5M5-1..7 (S2s fixed)
- [testing/b2-results/01-api.md](testing/b2-results/01-api.md): per-id result and actual answer for B2-API-01..130 (dev)
- [testing/b3-test-cases.md](testing/b3-test-cases.md): B3 test cases (delivery and hand-over, T-06..T-16, extra rounds, ratings): contents page with conventions, QA prefix `qa-p6m5-`, run groups G1..G10, P6M2-8 audit SQL check, clean-up; 144 cases (p6 M5 t2a, not run yet)
- [testing/b3-test-cases/01-api-cases.md](testing/b3-test-cases/01-api-cases.md): B3-API-01..58 (ask/reply, deliveries, implementation delivery and accept, revisions and the limit, admin extra rounds)
- [testing/b3-test-cases/01b-api-cases-handover-rating.md](testing/b3-test-cases/01b-api-cases-handover-rating.md): B3-API-59..122 (WAITING_FOR_DESIGN release, auto hand-over offer, freelancer accept/decline, client approve/decline/batch, ratings, history, 409s, authorization matrix) + coverage
- [testing/b3-test-cases/03-mobile-checklist.md](testing/b3-test-cases/03-mobile-checklist.md): B3-MOB-01..22 manual checklist for the client's Mac (reply, deliveries and links, accept, revision, hand-over approve/decline/batch, no freelancer rating UI), pointing to `src/mobile/README.md` §8, with a result record
- [testing/b5-results.md](testing/b5-results.md): B5 M4 full regression: §1 summary (59 browser checks B1–B4 × AR/EN on staging, all pass), §2 per-check results, §3 bugs (none), §4 API regression 106/106 + dotnet tests, §5 M2 grant condition (all pass), §6 PERF-02 (cause: DB connection slots), §7 smoke 41/0/10, §8 a11y re-run
- [testing/uat/01-setup.md](testing/uat/01-setup.md): UAT setup on local staging: URLs, `uat-*` accounts (no passwords; local file `%LOCALAPPDATA%\dsr\uat\uat-accounts.md`), dev-outbox steps (admin MFA, codes, invitations), 3 demo projects, re-seed/reset with `scripts/uat-seed.ps1`, go-live cleanup (p8 M6 t1)
- [testing/uat/02-staging-checks.md](testing/uat/02-staging-checks.md): staging security-header checks and k6 with production rate limits: steps, expected results; NOT executed (HTTP/k6 commands refused), results empty (p8 M6 t2)
- [testing/uat/10-client-web.md](testing/uat/10-client-web.md): client web UAT scripts (AR/EN), contents + preparation; parts `10a-client-web-account.md` (UAT-CW-01..24), `10b-client-web-projects.md` (30..52), `10c-client-web-delivery-chat.md` (60..96), `10d-client-web-accessibility.md` (keyboard, 200% zoom, NVDA; 100..125) (p8 M6 t3)
- [testing/uat/11-client-mobile.md](testing/uat/11-client-mobile.md): client mobile UAT scripts (Android + iOS, AR/EN), UAT-CM-01..81 incl. VoiceOver/TalkBack and large text (p8 M6 t3)
- [testing/uat/40-automated-uat.md](testing/uat/40-automated-uat.md): the client's automated UAT report (final, 2026-12-27): "ready for client acceptance" summary, pass/fail per area (web per role, browser 118/118, API, smoke, k6, security, a11y), mobile on Android + iOS 27.3 all setups, real Google/Apple sign-in, bugs UAT-01..17 (none open), manual-only/moved items; acceptance basis for `uat-signoff.md` (p8 M6 t25)
- [testing/uat/41-automation-map.md](testing/uat/41-automation-map.md): map of every client web UAT step (10a–10d, CW-01..125) to its Playwright spec in `src/web/e2e/uat/`, or manual-only (t22)
- [testing/uat/30-dry-run.md](testing/uat/30-dry-run.md): QA dry run of the web UAT scripts on staging (AR/EN): admin 13, freelancer 12, client web 10a–10d run; wording changes; bugs UAT-01..10 (UAT-01/02/03/05/07/08/09 fixed and re-tested); §9 = final summary and what is left for the client's round (p8 M6 t8–t15)
- [testing/uat/README.md](testing/uat/README.md): UAT pack contents: how the client starts, order of scripts, links to every UAT file (p8 M6 t5)
- [testing/uat/20-bug-log.md](testing/uat/20-bug-log.md): UAT bug log template (UAT-xx, S1–S4, status, fix ref) with how-to and one example row (p8 M6 t5)
- [testing/uat/uat-signoff.md](testing/uat/uat-signoff.md): UAT sign-off for the client: scope, environment, results, bugs by severity, exit rule, known limits, go/no-go box, signatures (p8 M6 t5)
- [testing/uat/12-freelancer.md](testing/uat/12-freelancer.md): freelancer web UAT scripts (AR/EN), UAT-FW-01..60: invitation, offers accept/decline, delivery, revisions, hand-over, read-only after reassign, chat, notifications, dashboard, keyboard/200% zoom/NVDA (p8 M6 t4)
- [testing/uat/13-admin.md](testing/uat/13-admin.md): admin web UAT scripts (AR/EN), UAT-AW-01..70: MFA sign-in, users, catalog/lookups, queue, search, assign, hold/reassign/cancel/unlink, extra revisions, ratings, audit, dashboards, keyboard/zoom/NVDA (p8 M6 t4)
- [testing/b5-mobile-checklist.md](testing/b5-mobile-checklist.md): B1–B4 mobile checklists combined (99 checks, AR/EN, Android/iOS) in run order with a result grid, for the client's Mac (p8 M4); §5a–5b map every check to automation, manual-only or moved (p8 M6 t21)
- [testing/b5-mobile-mac.md](testing/b5-mobile-mac.md): client's Mac over SSH: environment, analyze/test 383/0, iOS simulator build + launch (screenshots `b5-mobile-mac-*.png`: onboarding, iPhone SE, large text, iPad), screen sizes §6a, staging over Tailscale, what the client can run from the checklist (p8 M6 t16)
- [testing/b5-a11y.md](testing/b5-a11y.md): B5 M4 WCAG 2.1 AA audit (axe + keyboard, AR/EN, 27 pages × 2): §2 page results, §3 findings A11Y-01..05 (3 serious: language switch name AR, unread dot aria-label, dialogs without focus handling), §4 keyboard checks KB-01..12, §6 fixes and re-run (all fixed, 0 violations)
- [testing/b4-results.md](testing/b4-results.md): B4 results (p7 M6): §2 API 75 results (72 pass) + §2.5 staging key cases 10/11; §3 N-01..N-22 evidence (N-21, opt-out pass; digest not run); §4 Browser staging 26/26, dev 14 pass/2 fail/10 not run; §5 B1–B3 regression 94/96; bugs B4-BUG-01..04 (no critical/high)
- [testing/b3-results.md](testing/b3-results.md): B3 results (p6 M5 t2): §API 122 cases G1–G10 (118 pass / 4 fail; after t4 fixes 121/122), P6M2-8 audit check (both rows confirmed), bugs B3-BUG-01..05 (01/03/04 fixed; 02, 05 Low open); §Browser 110/110 (B3 dev 14 + staging 14 AR+EN, B1 64, B2 18 regression on dev; flaky b2-client:92 noted) (p6 M5 t3)
- [testing/runs/README.md](testing/runs/README.md): `scripts/test-all.ps1` one-command test run (API, web, smoke, Playwright B1–B4 + UAT, k6 with `-K6`, mobile on the Mac): suites, switches, skips, secrets; reports `testing/runs/<yyyy-MM-dd-HHmm>.md` (p8 M6 t19)
- [testing/runs/2026-12-29-r1-m3-backups.md](testing/runs/2026-12-29-r1-m3-backups.md): p10 R1 m3 on the VPS: DB roles/grants (fix-grants applied), pool caps, backup install, nightly + pre-migrate backups, local restore drill timings, open M3-1..5
- [testing/runs/2027-01-02-p13-t5-vps.md](testing/runs/2027-01-02-p13-t5-vps.md): p13 M1 t5 VPS redeploy in prelaunch: pull 921e4e0, Google web client id in .env/bundle/API, harden + full deploy, test-sender switch off, 12 step-B checks, finding T5-1 (pending reboot)
- [testing/runs/2026-12-31-r1-m4a.md](testing/runs/2026-12-31-r1-m4a.md): p10 R1 m4 step A run log: A2 ProductionGrants migration (scratch drill, idempotency, tests), A1 DP keys, A3 free space, A5 Caddy preview gate, A4 auto-rollback drill, A6 step A review (fixes T4-1 crash-loop fast fail, T3-1 fail2ban ignore list, M4A-1 cleanup paging; left for B/C, risks, push list)
- [testing/runs/2026-12-28-r1-m2-hardening.md](testing/runs/2026-12-28-r1-m2-hardening.md): p10 R1 m2 on the VPS: pull + clean deploy (e454c0c), harden.sh runs (20 → 0 changes), hardening checklist with evidence (SSH, firewall + external scan, fail2ban, updates, swap, UTC, logs, alerts), reboot test, findings M2-1..4
- [testing/runs/2026-12-28-r1-m1-vps.md](testing/runs/2026-12-28-r1-m1-vps.md): p10 R1 m1 t5 on the VPS: access + host/sshd facts, fingerprints, GitHub deploy key, bash -n/shellcheck clean, compose config, image pulls, bootstrap ×2 idempotent; part 2 (clone, build, deploy, rollback) pending
- [testing/runs/2026-12-27-1805.md](testing/runs/2026-12-27-1805.md): p8 M7 t4 part 1, server-side regression after the sign-in rules (staging): 9 pass / 0 fail / 2 skip
- [testing/runs/mobile-2026-12-27-m7.md](testing/runs/mobile-2026-12-27-m7.md): p8 M7 t3 mobile run: verify-email gate + change email, analyze, flutter test 404/0, auth suite on Pixel_Test and iPhone 17 Pro
- [testing/b0-smoke-cases.md](testing/b0-smoke-cases.md): B0 smoke cases SMK-01..SMK-62 (API, web, mobile manual checklist), GAP list, for dev and staging

## docs/plan/

- [plan/client-actions.md](plan/client-actions.md): Everything the client must do: app id, Firebase/Google, Apple, Mac setup for mobile tests (SSH option), providers, content, cloud, stores, housekeeping; what can be automated
- [plan/phase-1-scope-draft.md](plan/phase-1-scope-draft.md): Phase 1 (first release) — scope draft for client agreement (93 lines)
- [plan/project-plan.md](plan/project-plan.md): Project plan: Interior Design & Fit-out Platform (58 lines)
- [plan/risks.md](plan/risks.md): Risk register (12 lines)

## docs/plan/minutes/

- [plan/minutes/2026-12-17.md](plan/minutes/2026-12-17.md): Minutes — 2026-12-17 — Project kick-off (145 lines)
- [plan/minutes/2026-12-21.md](plan/minutes/2026-12-21.md): Minutes — 2026-12-21 — B1 done, onboarding design approved (variant A), B2 proposed
- [plan/minutes/2026-12-22.md](plan/minutes/2026-12-22.md): Minutes — 2026-12-22 — B2 M4–M6 delivered, PM recommendations applied
- [plan/change-requests/CR-1.md](plan/change-requests/CR-1.md): CR-1 — real email/SMS/push providers + S3 storage before go-live (pending client)
- [plan/change-requests/CR-2.md](plan/change-requests/CR-2.md): CR-2 — admin SMS settings page (provider, sender, template, code length) → phase p11
- [plan/change-requests/CR-3.md](plan/change-requests/CR-3.md): CR-3 — 3 tries per email/SMS code, account locked after 3 failed codes, admin reactivates (questions to client)
- [plan/change-requests/CR-5.md](plan/change-requests/CR-5.md): CR-5 — production with the Msegat test sender (client's risk, explicit override) + Google sign-in on the website; email provider on masar-tech.io in step C
- [plan/change-requests/CR-6.md](plan/change-requests/CR-6.md): CR-6 — one box per code digit (web + mobile, 4 or 6), auto-submit, mobile SMS auto-fill, Google account picker after sign-out (phase p14)
- [plan/change-requests/CR-4.md](plan/change-requests/CR-4.md): CR-4 — CI on GitHub Actions (build + tests on every push, no auto-deploy) before go-live; approved 2026-12-31
- [plan/minutes/2026-12-23.md](plan/minutes/2026-12-23.md): Minutes — 2026-12-23 — B4 M7 delivered, B5 approved, client's answers on k6, browsers, pen-test, lawyer review, cloud timing
